using Colossal.Serialization.Entities;
using Game;
using Game.Common;
using Game.Net;
using Game.Pathfind;
using Game.Prefabs;
using Game.Tools;
using RealisticPathFinding.Utils;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using CarLane = Game.Net.CarLane;

namespace RealisticPathFinding.Systems
{
    // Shapes fresh native actions before the queue distributes them to every worker graph.
    // No per-edge baseline map and no writes to one rotating NativePathfindData copy.
    public sealed partial class CarTurnAndHierarchyBiasSystem : GameSystemBase
    {
        private EntityQuery _carLanes, _pedestrianLanes, _actionReaders;
        private bool _carRefresh = true, _pedestrianRefresh = true;
        private Setting _settings;
        private LaneCostPolicy _lastPolicy;

        protected override void OnCreate()
        {
            base.OnCreate();
            _carLanes = GetEntityQuery(new EntityQueryDesc {
                All = new[] { ComponentType.ReadOnly<Lane>(), ComponentType.ReadOnly<CarLane>(), ComponentType.ReadOnly<PrefabRef>() },
                None = new[] { ComponentType.Exclude<Updated>(), ComponentType.Exclude<Deleted>(), ComponentType.Exclude<Temp>() }
            });
            _pedestrianLanes = GetEntityQuery(new EntityQueryDesc {
                All = new[] { ComponentType.ReadOnly<Lane>(), ComponentType.ReadOnly<Game.Net.PedestrianLane>(), ComponentType.ReadOnly<PrefabRef>() },
                None = new[] { ComponentType.Exclude<Updated>(), ComponentType.Exclude<Deleted>(), ComponentType.Exclude<Temp>() }
            });
            // This query supplies type-level ECS read fences even when no lane
            // currently has timing state. Shape() runs outside our OnUpdate.
            _actionReaders = GetEntityQuery(ComponentType.ReadOnly<CarLane>(),
                ComponentType.ReadOnly<Curve>(), ComponentType.ReadOnly<CarEdgeTiming>());
            _settings = Mod.m_Setting;
            if (_settings != null) _settings.onSettingsApplied += OnSettingsApplied;
            _lastPolicy = ReadPolicy();
        }

        private void OnSettingsApplied(Game.Settings.Setting setting)
        {
            var policy = ReadPolicy();
            if (!policy.Equals(_lastPolicy)) { _lastPolicy = policy; RequestRefresh(true, false); }
        }

        internal void RequestRefresh(bool cars, bool pedestrians)
        {
            _carRefresh |= cars;
            _pedestrianRefresh |= pedestrians;
            Enabled = true;
        }

        protected override void OnGamePreload(Purpose purpose, GameMode mode)
        {
            Dependency.Complete();
            RequestRefresh(true, true);
            base.OnGamePreload(purpose, mode);
        }

        protected override void OnDestroy()
        {
            Dependency.Complete();
            if (_settings != null) _settings.onSettingsApplied -= OnSettingsApplied;
            base.OnDestroy();
        }

        protected override void OnUpdate()
        {
            if (SimulationGuard.IsGameLoading() || Mod.m_Setting == null) return;
            // Rebuild only once after a settings/load change. Ordinary native lane edits
            // flow through the enqueue adapter without any additional population scan.
            if (_carRefresh) EntityManager.AddComponent<Updated>(_carLanes);
            if (_pedestrianRefresh) EntityManager.AddComponent<Updated>(_pedestrianLanes);
            _carRefresh = _pedestrianRefresh = false;
            Enabled = false;
        }

        private static LaneCostPolicy ReadPolicy()
        {
            var s = Mod.m_Setting;
            float min = s?.min_turn_agle_deg ?? 20f, max = s?.max_turn_agle_deg ?? 100f;
            return new LaneCostPolicy {
                TurnSeconds = math.max(0f, s?.base_turn_penalty ?? 3f),
                MinTurnDegrees = math.min(min, max), MaxTurnDegrees = math.max(min, max),
                UTurnDegrees = s?.uturn_threshold_deg ?? 150f,
                UTurnSeconds = math.max(0f, s?.uturn_sec_penalty ?? 0f),
                Collector = s?.collector_bias ?? 0.05f, Local = s?.local_bias ?? 0.10f,
                VeryLocal = s?.alleyway_bias ?? 0.15f
            };
        }

        // Called from managed native Enqueue, after its Burst producer was scheduled.
        // These entry points run outside our OnUpdate: explicitly publish their
        // ECS read fence through EntityQuery.AddDependency. Native action buffers
        // carry the same writer handle, preserving asynchronous producer lifetime.
        internal void Shape(CreateAction action, ref JobHandle dependencies)
        {
            var handle = new ShapeCreates {
                Actions = action.m_CreateData, Policy = ReadPolicy(),
                Cars = GetComponentLookup<CarLane>(true), Curves = GetComponentLookup<Curve>(true),
                Timings = GetComponentLookup<CarEdgeTiming>(true)
            }.Schedule(JobHandle.CombineDependencies(dependencies, Dependency, _actionReaders.GetDependency()));
            _actionReaders.AddDependency(handle);
            dependencies = Dependency = handle;
        }

        internal void Shape(UpdateAction action, ref JobHandle dependencies)
        {
            var handle = new ShapeUpdates {
                Actions = action.m_UpdateData, Policy = ReadPolicy(),
                Cars = GetComponentLookup<CarLane>(true), Curves = GetComponentLookup<Curve>(true),
                Timings = GetComponentLookup<CarEdgeTiming>(true)
            }.Schedule(JobHandle.CombineDependencies(dependencies, Dependency, _actionReaders.GetDependency()));
            _actionReaders.AddDependency(handle);
            dependencies = Dependency = handle;
        }

        internal void Shape(DensityAction action, ref JobHandle dependencies)
        {
            var handle = new ShapeDensities {
                Actions = action.m_DensityData, Policy = ReadPolicy(),
                Cars = GetComponentLookup<CarLane>(true), Timings = GetComponentLookup<CarEdgeTiming>(true)
            }.Schedule(JobHandle.CombineDependencies(dependencies, Dependency, _actionReaders.GetDependency()));
            _actionReaders.AddDependency(handle);
            dependencies = Dependency = handle;
        }

        [BurstCompile]
        private struct ShapeCreates : IJob
        {
            public NativeArray<CreateActionData> Actions;
            public LaneCostPolicy Policy;
            [ReadOnly] public ComponentLookup<CarLane> Cars;
            [ReadOnly] public ComponentLookup<Curve> Curves;
            [ReadOnly] public ComponentLookup<CarEdgeTiming> Timings;
            public void Execute()
            {
                for (int i = 0; i < Actions.Length; i++) {
                    var value = Actions[i];
                    if (!Cars.HasComponent(value.m_Owner) || !Curves.HasComponent(value.m_Owner)) continue;
                    var car = Cars[value.m_Owner]; var curve = Curves[value.m_Owner];
                    float congestion = Timings.HasComponent(value.m_Owner) ? Timings[value.m_Owner].DensityAdd : 0f;
                    Policy.Apply(ref value.m_Specification, in car, in curve, congestion);
                    Policy.Apply(ref value.m_SecondarySpecification, in car, in curve, congestion);
                    Actions[i] = value;
                }
            }
        }

        [BurstCompile]
        private struct ShapeUpdates : IJob
        {
            public NativeArray<UpdateActionData> Actions;
            public LaneCostPolicy Policy;
            [ReadOnly] public ComponentLookup<CarLane> Cars;
            [ReadOnly] public ComponentLookup<Curve> Curves;
            [ReadOnly] public ComponentLookup<CarEdgeTiming> Timings;
            public void Execute()
            {
                for (int i = 0; i < Actions.Length; i++) {
                    var value = Actions[i];
                    if (!Cars.HasComponent(value.m_Owner) || !Curves.HasComponent(value.m_Owner)) continue;
                    var car = Cars[value.m_Owner]; var curve = Curves[value.m_Owner];
                    float congestion = Timings.HasComponent(value.m_Owner) ? Timings[value.m_Owner].DensityAdd : 0f;
                    Policy.Apply(ref value.m_Specification, in car, in curve, congestion);
                    Policy.Apply(ref value.m_SecondarySpecification, in car, in curve, congestion);
                    Actions[i] = value;
                }
            }
        }

        [BurstCompile]
        private struct ShapeDensities : IJob
        {
            public NativeQueue<DensityActionData> Actions;
            public LaneCostPolicy Policy;
            [ReadOnly] public ComponentLookup<CarLane> Cars;
            [ReadOnly] public ComponentLookup<CarEdgeTiming> Timings;
            public void Execute()
            {
                // Process exactly the incoming count: transformed entries go back to
                // the borrowed queue and native SetDensityJob retains its ownership.
                int count = Actions.Count;
                for (int i = 0; i < count; i++) {
                    var value = Actions.Dequeue();
                    if (Cars.HasComponent(value.m_Owner)) {
                        var car = Cars[value.m_Owner];
                        float congestion = Timings.HasComponent(value.m_Owner) ? Timings[value.m_Owner].DensityAdd : 0f;
                        value.m_Density = Policy.ApplyDensity(value.m_Density, in car, congestion);
                    }
                    Actions.Enqueue(value);
                }
            }
        }
    }
}
