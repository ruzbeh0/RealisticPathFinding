using Colossal.Collections;
using Colossal.Entities;
using Game;
using Game.Citizens;
using Game.City;
using Game.Common;
using Game.Creatures;
using Game.Economy;
using Game.Objects;
using Game.Prefabs;
using Game.Rendering;
using Game.Routes;
using Game.Simulation;
using Game.Vehicles;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine.Scripting;

namespace RealisticPathFinding.Systems
{
    /// <summary>
    /// One-to-one replacement for Game.Simulation.ResidentAISystem.Actions.
    /// Owns the queues for this frame, schedules the boarding + resident action consumers,
    /// and plays back ECB at EndFrame (like vanilla).
    /// </summary>
    //[UpdateInGroup(typeof(GameSimulationSystemGroup))]
    [BurstCompile]
    public partial class RPFResidentActionsSystem : GameSystemBase
    {
        // Queues provided by the producer (RPFResidentAISystem) each frame
        public NativeQueue<RPFResidentAISystem.Boarding> m_BoardingQueue;
        public NativeQueue<RPFResidentAISystem.ResidentAction> m_ActionQueue;

        // The producer writes its scheduling handle here; we combine with our own
        public JobHandle m_Dependency;
        public bool m_HasPendingBatch;

        // Systems used exactly like vanilla
        private EndFrameBarrier m_EndFrameBarrier;
        private Game.Objects.SearchSystem m_ObjectSearchSystem;
        private CityStatisticsSystem m_CityStatisticsSystem;
        private CitySystem m_CitySystem;
        private ServiceFeeSystem m_ServiceFeeSystem;
        private TransportUsageTrackSystem m_TransportUsageTrackSystem;

        // Same type-sets vanilla passes into the boarding job
        private ComponentTypeSet m_CurrentLaneTypes;
        private ComponentTypeSet m_CurrentLaneTypesRelative;

        [Preserve]
        protected override void OnCreate()
        {
            base.OnCreate();

            m_EndFrameBarrier = World.GetOrCreateSystemManaged<EndFrameBarrier>();
            m_ObjectSearchSystem = World.GetOrCreateSystemManaged<Game.Objects.SearchSystem>();
            m_CityStatisticsSystem = World.GetOrCreateSystemManaged<CityStatisticsSystem>();
            m_CitySystem = World.GetOrCreateSystemManaged<CitySystem>();
            m_ServiceFeeSystem = World.GetOrCreateSystemManaged<ServiceFeeSystem>();
            m_TransportUsageTrackSystem = base.World.GetOrCreateSystemManaged<TransportUsageTrackSystem>();

            m_CurrentLaneTypes = new ComponentTypeSet(new ComponentType[]
{
    ComponentType.ReadWrite<Moving>(),
    ComponentType.ReadWrite<TransformFrame>(),
    ComponentType.ReadWrite<InterpolatedTransform>(),
    ComponentType.ReadWrite<HumanNavigation>(),
    ComponentType.ReadWrite<HumanCurrentLane>(),
    ComponentType.ReadWrite<Blocker>()
});

            m_CurrentLaneTypesRelative = new ComponentTypeSet(new ComponentType[]
            {
    ComponentType.ReadWrite<Moving>(),
    ComponentType.ReadWrite<TransformFrame>(),
    ComponentType.ReadWrite<HumanNavigation>(),
    ComponentType.ReadWrite<HumanCurrentLane>(),
    ComponentType.ReadWrite<Blocker>()
            });

        }

        [Preserve]
        protected override void OnUpdate()
        {
            // A loading/settings guard can skip the producer. Never consume or
            // dispose the previous frame's already scheduled queues twice.
            if (!m_HasPendingBatch) return;
            m_HasPendingBatch = false;
            // 1) Combine producer deps (from RPFResidentAISystem) with our own
            var dep = JobHandle.CombineDependencies(Dependency, m_Dependency);

            // 2) Fetch moving search tree and service writers ONCE and capture their JobHandles
            var searchTree = m_ObjectSearchSystem.GetMovingSearchTree(false, out JobHandle treeWriter);
            var statsPW = m_CityStatisticsSystem.GetStatisticsEventQueue(out JobHandle statsWriter).AsParallelWriter();
            var feeQueue = m_ServiceFeeSystem.GetFeeQueue(out JobHandle feeWriter);
            var transQueue = m_TransportUsageTrackSystem.GetQueue(out JobHandle transWriter);

            // These containers must remain valid for the entire boarding job. A large
            // boarding backlog can span more than four frames, so Temp/TempJob is unsafe.
            var freeSpaceMap = new NativeParallelHashMap<Entity, int3>(20, Allocator.Persistent);
            var addedThisFrame = new NativeParallelHashSet<Entity>(1024, Allocator.Persistent);

            // 3) Build BoardingJob with ALL lookups it needs (you already wired these in previous step)
            var boardingJob = new RPFResidentAISystem.BoardingJob
            {
                m_Unspawneds = GetComponentLookup<Unspawned>(true),
                m_Bicycles = GetComponentLookup<Bicycle>(true),
                m_PlaybackLayers = GetBufferLookup<PlaybackLayer>(false),

                m_Citizens = GetComponentLookup<Game.Citizens.Citizen>(false),
                m_Transforms = GetComponentLookup<Game.Objects.Transform>(true),
                m_PrefabRefData = GetComponentLookup<Game.Prefabs.PrefabRef>(true),
                m_ObjectGeometryData = GetComponentLookup<Game.Prefabs.ObjectGeometryData>(true),

                m_TaxiData = GetComponentLookup<Game.Prefabs.TaxiData>(true),
                m_PublicTransportVehicleData = GetComponentLookup<Game.Prefabs.PublicTransportVehicleData>(true),
                m_PrefabPersonalCarData = GetComponentLookup<Game.Prefabs.PersonalCarData>(true),

                m_GroupCreatures = GetBufferLookup<Game.Creatures.GroupCreature>(true),
                m_VehicleLayouts = GetBufferLookup<Game.Vehicles.LayoutElement>(true),
                m_ActivityLocations = GetBufferLookup<Game.Prefabs.ActivityLocationElement>(true),

                m_Residents = GetComponentLookup<Game.Creatures.Resident>(false),
                m_Creatures = GetComponentLookup<Game.Creatures.Creature>(false),
                m_Taxis = GetComponentLookup<Game.Vehicles.Taxi>(false),
                m_PublicTransports = GetComponentLookup<Game.Vehicles.PublicTransport>(false),
                m_WaitingPassengers = GetComponentLookup<Game.Routes.WaitingPassengers>(false),

                m_Queues = GetBufferLookup<Queue>(false),
                m_Passengers = GetBufferLookup<Game.Vehicles.Passenger>(false),
                m_LaneObjects = GetBufferLookup<Game.Net.LaneObject>(false),

                m_Resources = GetBufferLookup<Game.Economy.Resources>(false),
                m_PlayerMoney = GetComponentLookup<PlayerMoney>(false),

                m_City = m_CitySystem.City,

                m_CurrentLaneTypes = m_CurrentLaneTypes,
                m_CurrentLaneTypesRelative = m_CurrentLaneTypesRelative,
                m_HumanCurrentLanes = GetComponentLookup<HumanCurrentLane>(true),
                m_BoardingQueue = m_BoardingQueue,
                m_SearchTree = searchTree,
                m_TransportUsageQueue = transQueue,

                // ECB plays back at EndFrame like vanilla
                m_CommandBuffer = m_EndFrameBarrier.CreateCommandBuffer(),
                m_StatisticsEventQueue = statsPW,
                m_FeeQueue = feeQueue,
                m_Targets = GetComponentLookup<Game.Common.Target>(true),
                m_Connecteds = GetComponentLookup<Connected>(true),
                m_Owners = GetComponentLookup<Owner>(true),
                m_OutsideConnections = GetComponentLookup<Game.Objects.OutsideConnection>(true),
                m_AddedThisFrame = addedThisFrame,
                m_FreeSpaceMap = freeSpaceMap
            };

            // 4) Combine the producer dep with the three writer deps (tree/stats/fee)
            var boardingDeps = JobUtils.CombineDependencies(dep, treeWriter, statsWriter, feeWriter, transWriter);
            var boardingHandle = boardingJob.Schedule(boardingDeps);
            var freeSpaceDisposeHandle = freeSpaceMap.Dispose(boardingHandle);
            var addedThisFrameDisposeHandle = addedThisFrame.Dispose(boardingHandle);

            // 5) Resident action (mail) job (small; same fields as vanilla)
            var actionJob = new RPFResidentAISystem.ResidentActionJob
            {
                m_PrefabRefData = GetComponentLookup<Game.Prefabs.PrefabRef>(true),
                m_PrefabMailBoxData = GetComponentLookup<Game.Prefabs.MailBoxData>(true),
                m_HouseholdNeedData = GetComponentLookup<Game.Citizens.HouseholdNeed>(false),
                m_MailBoxData = GetComponentLookup<Game.Routes.MailBox>(false),
                m_MailSenderData = GetComponentLookup<Game.Citizens.MailSender>(false),
                m_ActionQueue = m_ActionQueue,
                m_CommandBuffer = m_EndFrameBarrier.CreateCommandBuffer()
            };
            var actionHandle = actionJob.Schedule(dep);

            // 6) Dispose per-frame queues (vanilla pattern)
            var boardingQueueDisposeHandle = m_BoardingQueue.Dispose(boardingHandle);
            var actionQueueDisposeHandle = m_ActionQueue.Dispose(actionHandle);

            // 7) Register writers + ECB playback at EndFrame (vanilla pattern)
            m_CityStatisticsSystem.AddWriter(boardingHandle);
            m_TransportUsageTrackSystem.AddQueueWriter(boardingHandle);
            m_ObjectSearchSystem.AddMovingSearchTreeWriter(boardingHandle);
            m_ServiceFeeSystem.AddQueueWriter(boardingHandle);

            m_EndFrameBarrier.AddJobHandleForProducer(boardingHandle);
            m_EndFrameBarrier.AddJobHandleForProducer(actionHandle);

            // 8) Publish combined dependency
            Dependency = JobHandle.CombineDependencies(JobHandle.CombineDependencies(
                freeSpaceDisposeHandle,
                addedThisFrameDisposeHandle,
                actionHandle), JobHandle.CombineDependencies(boardingQueueDisposeHandle, actionQueueDisposeHandle));


        }

        [Preserve]
        protected override void OnDestroy()
        {
            Dependency.Complete();
            m_Dependency.Complete();
            if (m_HasPendingBatch)
            {
                if (m_BoardingQueue.IsCreated) m_BoardingQueue.Dispose();
                if (m_ActionQueue.IsCreated) m_ActionQueue.Dispose();
                m_HasPendingBatch = false;
            }
            base.OnDestroy();
        }

        [Preserve] public RPFResidentActionsSystem() { }
    }
}
