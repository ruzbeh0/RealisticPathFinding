using Colossal.Serialization.Entities;
using Game;
using Game.Common;
using Game.Net;
using Game.Pathfind;
using Game.Simulation;
using Game.Tools;
using Game.Vehicles;
using RealisticPathFinding.Utils;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace RealisticPathFinding.Systems
{
    public struct CarCongestionConfig : IComponentData
    {
        public float Alpha, UpdateThresholdSec, MaxSlowdownRatio, MaxDensityAdd, MinFreeflowMps, MinSampleEmitSec;
    }

    // Runtime-only state lives on its owner, so deleted lanes/cars reclaim it.
    public struct CarEdgeTiming : IComponentData
    {
        public float FreeflowSec, EwmaSec, DensityAdd;
    }

    public struct LaneSampleState : IComponentData
    {
        public Entity Lane;
        public float ElapsedSec;
        public uint LastFrame;
    }

    public sealed partial class CarCongestionEwmaSystem : GameSystemBase
    {
        private EntityQuery _carsWithLaneQ, _carsMissingStateQ;
        private SimulationSystem _simulation;
        private NativeQueue<Sample> _samples;
        private NativeParallelHashMap<Entity, Aggregate> _aggregate;
        public float CarModeWeight;
        private struct Sample { public Entity Lane; public float Seconds; }
        private struct Aggregate { public float Sum; public int Count; }

        protected override void OnCreate()
        {
            base.OnCreate();
            _simulation = World.GetOrCreateSystemManaged<SimulationSystem>();
            _carsMissingStateQ = GetEntityQuery(new EntityQueryDesc {
                All = new[] { ComponentType.ReadOnly<CarCurrentLane>() },
                None = new[] { ComponentType.Exclude<LaneSampleState>(), ComponentType.Exclude<Deleted>(), ComponentType.Exclude<Temp>() }
            });
            _carsWithLaneQ = GetEntityQuery(new EntityQueryDesc {
                All = new[] { ComponentType.ReadWrite<LaneSampleState>(), ComponentType.ReadOnly<CarCurrentLane>() },
                None = new[] { ComponentType.Exclude<Deleted>(), ComponentType.Exclude<Temp>() }
            });
            _samples = new NativeQueue<Sample>(Allocator.Persistent);
            _aggregate = new NativeParallelHashMap<Entity, Aggregate>(4096, Allocator.Persistent);
            // The missing-state query is independently sufficient to bootstrap.
            RequireAnyForUpdate(_carsMissingStateQ, _carsWithLaneQ);
        }

        protected override void OnGamePreload(Purpose purpose, GameMode mode)
        {
            Dependency.Complete();
            _samples.Clear(); _aggregate.Clear();
            base.OnGamePreload(purpose, mode);
        }

        protected override void OnDestroy()
        {
            Dependency.Complete();
            if (_samples.IsCreated) _samples.Dispose();
            if (_aggregate.IsCreated) _aggregate.Dispose();
            base.OnDestroy();
        }

        // Bounded Burst sampling at about one simulation second; elapsed time is
        // based on frame deltas, not the one-frame DeltaTime of a throttled pass.
        public override int GetUpdateInterval(SystemUpdatePhase phase) => (int)LaneObservationPolicy.SampleFrames;

        protected override void OnUpdate()
        {
            if (SimulationGuard.IsGameLoading() || Mod.m_Setting == null) return;
            uint frame = _simulation.frameIndex;
            // One batched structural change; the Burst sampler initializes fresh
            // zero-valued states without a main-thread loop over the car population.
            EntityManager.AddComponent<LaneSampleState>(_carsMissingStateQ);
            var s = Mod.m_Setting;
            var sampleJob = new SampleJob { Frame = frame, MinSeconds = math.max(0f, s.cong_min_sample_sec), Out = _samples.AsParallelWriter() };
            Dependency = sampleJob.ScheduleParallel(_carsWithLaneQ, Dependency);
            Dependency.Complete();
            _aggregate.Clear();
            while (_samples.TryDequeue(out var sample)) {
                _aggregate.TryGetValue(sample.Lane, out var aggregate);
                aggregate.Sum += sample.Seconds; aggregate.Count++;
                _aggregate[sample.Lane] = aggregate;
            }
            if (_aggregate.Count() == 0) return;
            CarModeWeight = math.max(0f, s.car_mode_weight);
            var updates = new DensityAction(Allocator.Persistent);
            bool transferred = false;
            try {
                using (var lanes = _aggregate.GetKeyArray(Allocator.Temp))
                    foreach (var lane in lanes) {
                        if (!EntityManager.Exists(lane) || !EntityManager.HasComponent<CarLane>(lane) ||
                            !EntityManager.HasComponent<Curve>(lane) || EntityManager.HasComponent<Deleted>(lane) || EntityManager.HasComponent<Temp>(lane)) continue;
                        var carLane = EntityManager.GetComponentData<CarLane>(lane);
                        var curve = EntityManager.GetComponentData<Curve>(lane);
                        float freeflow = math.max(0.01f, curve.m_Length / math.max(math.max(0.01f, s.cong_min_ff_mps), carLane.m_SpeedLimit));
                        bool hadState = EntityManager.HasComponent<CarEdgeTiming>(lane);
                        var timing = hadState ? EntityManager.GetComponentData<CarEdgeTiming>(lane) : new CarEdgeTiming { EwmaSec = freeflow };
                        // Rebase geometry/speed when native lane properties change.
                        if (math.abs(timing.FreeflowSec - freeflow) > 0.01f) timing.EwmaSec = freeflow;
                        timing.FreeflowSec = freeflow;
                        var aggregate = _aggregate[lane];
                        float mean = aggregate.Sum / math.max(1, aggregate.Count);
                        float alpha = math.clamp(s.cong_alpha, 0f, 1f) * (mean < timing.EwmaSec ? 0.7f : 1f);
                        // Keep small observations in the EWMA even when they do
                        // not yet justify a graph update; otherwise the threshold
                        // permanently discards repeated small congestion samples.
                        timing.EwmaSec = math.lerp(timing.EwmaSec, mean, alpha);
                        float maximumRatio = math.max(1f, s.cong_max_ratio);
                        float ratio = math.clamp(timing.EwmaSec / freeflow + CarModeWeight - 1f, 0f, maximumRatio);
                        float desiredDensity = math.clamp(ratio - 1f, -maximumRatio, math.max(0f, s.cong_max_density));
                        float applied = math.abs((desiredDensity - timing.DensityAdd) * freeflow) >= math.max(0f, s.cong_min_push_sec)
                            ? LaneCostPolicy.StepDensity(timing.DensityAdd, desiredDensity) : timing.DensityAdd;
                        bool changed = math.abs(applied - timing.DensityAdd) >= 0.0001f;
                        timing.DensityAdd = applied;
                        if (hadState) EntityManager.SetComponentData(lane, timing); else EntityManager.AddComponentData(lane, timing);
                        if (!changed) continue;
                        // Supply the native raw density; the managed queue adapter adds
                        // hierarchy + current measured congestion once for every worker.
                        float density = 0.01f;
                        if (EntityManager.HasComponent<Owner>(lane)) {
                            Entity owner = EntityManager.GetComponentData<Owner>(lane).m_Owner;
                            if (EntityManager.HasComponent<Density>(owner)) density = math.max(density, EntityManager.GetComponentData<Density>(owner).m_Density);
                        }
                        updates.m_DensityData.Enqueue(new DensityActionData { m_Owner = lane, m_Density = math.sqrt(density) });
                    }
                if (updates.m_DensityData.Count > 0) {
                    World.GetOrCreateSystemManaged<PathfindQueueSystem>().Enqueue(updates, Dependency);
                    transferred = true;
                }
            }
            finally { if (!transferred) updates.Dispose(); }
        }

        [BurstCompile]
        private partial struct SampleJob : IJobEntity
        {
            public uint Frame;
            public float MinSeconds;
            [WriteOnly] public NativeQueue<Sample>.ParallelWriter Out;
            private void Execute(ref LaneSampleState state, in CarCurrentLane car)
            {
                if (state.LastFrame == 0 && state.Lane == Entity.Null) {
                    state.LastFrame = Frame; state.Lane = car.m_Lane; state.ElapsedSec = 0f; return;
                }
                bool emit = LaneObservationPolicy.Observe(ref state.ElapsedSec, Frame, state.LastFrame,
                    car.m_Lane != Entity.Null, car.m_Lane == state.Lane, MinSeconds, out float observed);
                state.LastFrame = Frame;
                if (emit && state.Lane != Entity.Null) Out.Enqueue(new Sample { Lane = state.Lane, Seconds = observed });
                state.Lane = car.m_Lane;
            }
        }
    }
}
