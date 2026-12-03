using Colossal.Serialization.Entities;
using Game;
using Game.Pathfind;
using Game.Prefabs;
using RealisticPathFinding.Utils;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace RealisticPathFinding.Systems
{
    public struct PedWalkCostOrig : IComponentData { public PathfindCosts Walk; public float AppliedFactor; }

    // Native lane creation/rebuild reads the current prefab cost. Existing lanes
    // receive a native Updated pass after a change, rather than a second live
    // multiplication on a single worker graph and a stale per-lane ratio cache.
    public sealed partial class PedestrianWalkCostFactorSystem : GameSystemBase
    {
        private EntityQuery _prefabs;
        private Setting _settings;
        private float _lastFactor;
        private bool _lastDisabled, _initialized;

        protected override void OnCreate()
        {
            base.OnCreate();
            _prefabs = GetEntityQuery(ComponentType.ReadWrite<PathfindPedestrianData>());
            RequireForUpdate(_prefabs);
            _settings = Mod.m_Setting;
            if (_settings != null) _settings.onSettingsApplied += OnSettingsApplied;
        }

        protected override void OnGamePreload(Purpose purpose, GameMode mode)
        {
            using (var entities = _prefabs.ToEntityArray(Allocator.Temp))
                foreach (var entity in entities) {
                    if (!EntityManager.HasComponent<PedWalkCostOrig>(entity)) continue;
                    var original = EntityManager.GetComponentData<PedWalkCostOrig>(entity);
                    var data = EntityManager.GetComponentData<PathfindPedestrianData>(entity);
                    data.m_WalkingCost.m_Value.x = PathfindCostUtils.RestoreOwned(data.m_WalkingCost.m_Value.x,
                        original.Walk.m_Value.x, original.AppliedFactor);
                    EntityManager.SetComponentData(entity, data);
                    EntityManager.RemoveComponent<PedWalkCostOrig>(entity);
                }
            Enabled = true;
            _initialized = false;
            base.OnGamePreload(purpose, mode);
        }

        private void OnSettingsApplied(Game.Settings.Setting setting)
        {
            float factor = math.clamp(Mod.m_Setting?.ped_walk_time_factor ?? 1f, 0.1f, 50f);
            bool disabled = Mod.m_Setting?.disable_ped_cost == true;
            if (!_initialized || !PathfindCostUtils.AlmostEqual(factor, _lastFactor) || disabled != _lastDisabled) Enabled = true;
        }

        protected override void OnDestroy()
        {
            if (_settings != null) _settings.onSettingsApplied -= OnSettingsApplied;
            base.OnDestroy();
        }

        protected override void OnUpdate()
        {
            if (SimulationGuard.IsGameLoading() || Mod.m_Setting == null) return;
            _lastFactor = math.clamp(Mod.m_Setting.ped_walk_time_factor, 0.1f, 50f);
            _lastDisabled = Mod.m_Setting.disable_ped_cost;
            _initialized = true;
            float factor = _lastDisabled ? 1f : _lastFactor;
            bool baseline = PathfindCostUtils.AlmostEqual(factor, 1f);
            bool changed = false;
            using (var entities = _prefabs.ToEntityArray(Allocator.Temp))
                foreach (var entity in entities) {
                    var data = EntityManager.GetComponentData<PathfindPedestrianData>(entity);
                    bool hasOriginal = EntityManager.HasComponent<PedWalkCostOrig>(entity);
                    if (!hasOriginal && baseline) continue;
                    var original = hasOriginal ? EntityManager.GetComponentData<PedWalkCostOrig>(entity)
                        : new PedWalkCostOrig { Walk = data.m_WalkingCost };
                    original.AppliedFactor = factor;
                    if (!hasOriginal) EntityManager.AddComponentData(entity, original);
                    else EntityManager.SetComponentData(entity, original);
                    var walk = original.Walk;
                    walk.m_Value.x *= factor;
                    if (PathfindCostUtils.AlmostEqual(data.m_WalkingCost, walk)) continue;
                    data.m_WalkingCost = walk;
                    EntityManager.SetComponentData(entity, data);
                    changed = true;
                }
            if (changed) World.GetExistingSystemManaged<CarTurnAndHierarchyBiasSystem>()?.RequestRefresh(false, true);
            Enabled = false;
        }
    }
}
