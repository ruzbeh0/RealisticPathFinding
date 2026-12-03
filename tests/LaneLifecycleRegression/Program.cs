using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using Colossal.Mathematics;
using Game.Net;
using Game.Pathfind;
using RealisticPathFinding.Utils;
using Unity.Mathematics;

internal static class Program
{
    static int Main(string[] args)
    {
        if (args.Length != 2) throw new ArgumentException("Supply installed Managed directory and fresh RPF DLL.");
        AppDomain.CurrentDomain.AssemblyResolve += (_, request) => {
            string path = Path.Combine(args[0], new AssemblyName(request.Name).Name + ".dll");
            return File.Exists(path) ? Assembly.LoadFrom(path) : null;
        };
        return Run(args[1]);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static int Run(string dll)
    {
        int checks = 0;
        void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); checks++; }
        bool Near(float a, float b) => Math.Abs(a - b) < 0.0001f;
        var policy = new LaneCostPolicy { TurnSeconds = 3, MinTurnDegrees = 20, MaxTurnDegrees = 100,
            UTurnDegrees = 150, UTurnSeconds = 5, Collector = 0.05f, Local = 0.1f, VeryLocal = 0.15f };
        var car = new CarLane { m_SpeedLimit = 12 };
        var curve = new Curve { m_Bezier = new Bezier4x3(new float3(0,0,0), new float3(1,0,0), new float3(1,0,1), new float3(1,0,2)) };
        var native = new PathSpecification { m_Methods = PathMethod.Road, m_Costs = new PathfindCosts { m_Value = new float4(2,3,4,5) },
            m_Density = 0.2f, m_Length = 10, m_MaxSpeed = 12, m_AccessRequirement = 123, m_BlockageEnd = 72,
            m_Rules = RuleFlags.ForbidPrivateTraffic, m_RestrictedVehicles = Game.Vehicles.CarTypes.DeliveryTruck,
            m_Flags = EdgeFlags.Forward, m_FlowOffset = 10 };
        Check(Near(policy.Hierarchy(in car), 0.1f), "Live car-lane speed classifies ordinary local road without RoadData on lane prefab");
        car.m_SpeedLimit = 20; Check(Near(policy.Hierarchy(in car), 0.05f), "Collector classification uses live lane speed");
        car.m_SpeedLimit = 5; Check(Near(policy.Hierarchy(in car), 0.15f), "Very local classification uses live lane speed");
        car.m_Flags = CarLaneFlags.Highway; Check(policy.Hierarchy(in car) == 0, "Native highway flag exempts hierarchy bias");
        car.m_Flags = 0; car.m_SpeedLimit = 12;
        var adjusted = native; policy.Apply(ref adjusted, in car, in curve, 0.08f);
        Check(Near(adjusted.m_Costs.m_Value.y, 5.625f), "90 degree turn adjusts only behavior cost by configured angle penalty");
        Check(adjusted.m_Costs.m_Value.x == 2 && adjusted.m_Costs.m_Value.z == 4 && adjusted.m_Costs.m_Value.w == 5,
            "Physical travel time and other cost channels remain native");
        Check(Near(adjusted.m_Density, 0.38f), "Hierarchy and measured congestion add once to fresh native density");
        Check(adjusted.m_RestrictedVehicles == native.m_RestrictedVehicles && adjusted.m_Rules == native.m_Rules &&
            adjusted.m_AccessRequirement == native.m_AccessRequirement && adjusted.m_BlockageEnd == native.m_BlockageEnd,
            "Vehicle restrictions, policies, gate access and closures survive shaping");
        Check(adjusted.m_Methods == native.m_Methods && adjusted.m_Length == native.m_Length && adjusted.m_MaxSpeed == native.m_MaxSpeed &&
            adjusted.m_Flags == native.m_Flags && adjusted.m_FlowOffset == native.m_FlowOffset, "Other graph specification fields remain native");
        foreach (var method in new[] { PathMethod.Pedestrian, PathMethod.Track, PathMethod.Bicycle, PathMethod.PublicTransportDay }) {
            var other = native; other.m_Methods = method; var before = other;
            policy.Apply(ref other, in car, in curve, 0.4f);
            Check(other.m_Costs.m_Value.Equals(before.m_Costs.m_Value) && other.m_Density == before.m_Density,
                "Car turn and hierarchy settings do not change unsupported path modes: " + method);
        }
        // Native regeneration starts from a new specification. No historic per-lane
        // delta or factor can pollute a recreated/reused owner or a new worker graph.
        var rebuilt = native; policy.Apply(ref rebuilt, in car, in curve, 0.08f);
        Check(rebuilt.m_Costs.m_Value.Equals(adjusted.m_Costs.m_Value) && rebuilt.m_Density == adjusted.m_Density,
            "Rebuilt native action receives one fresh override rather than stacking prior graph changes");
        var neutral = policy; neutral.TurnSeconds = neutral.UTurnSeconds = neutral.Collector = neutral.Local = neutral.VeryLocal = 0;
        var restored = native; neutral.Apply(ref restored, in car, in curve, 0);
        Check(restored.m_Costs.m_Value.Equals(native.m_Costs.m_Value) && restored.m_Density == native.m_Density,
            "Disabled overrides regenerate the native baseline without stale per-lane subtraction");
        var degenerate = new Curve(); Check(policy.Turn(in degenerate) == 0, "Degenerate geometry cannot create nonfinite turn costs");
        Check(Near(LaneCostPolicy.StepDensity(0,0.5f),0.08f) && Near(LaneCostPolicy.StepDensity(0.08f,0.5f),0.16f),
            "Density smoothing remembers the applied step and converges rather than recording an unapplied target");
        Check(policy.ApplyDensity(0.1f,in car,-10f) == 0, "Mode preference cannot produce negative graph density");
        Check(PathfindCostUtils.RestoreOwned(4,2,2) == 2, "Owned prefab value restores before discarding its transient baseline");
        Check(PathfindCostUtils.RestoreOwned(7,2,2) == 7, "New native/mode baseline survives preload instead of being replaced by stale original");
        var restoredChannels = PathfindCostUtils.RestoreOwned(new PathfindCosts { m_Value = new float4(4,99,8,10) },
            new PathfindCosts { m_Value = new float4(2,3,4,5) },2);
        Check(restoredChannels.m_Value.Equals(new float4(2,99,4,5)), "Prefab cleanup restores only channels still owned by the applied factor");
        Check(PathfindCostUtils.RestoreOwned(7,2,2) * 1.5f == 10.5f, "Recapturing a new7-unit mode baseline applies new1.5factor without old-city compounding");

        float dwell = 0;
        Check(!LaneObservationPolicy.Observe(ref dwell,64,0,true,false,0.2f,out _), "Fast transition with no stable observation cannot emit a fabricated lane traversal");
        Check(!LaneObservationPolicy.Observe(ref dwell,128,64,true,true,0.2f,out _) && Near(dwell,64f/60f),
            "Consecutive same-lane observations accumulate their known dwell interval");
        Check(LaneObservationPolicy.Observe(ref dwell,192,128,true,false,0.2f,out float observation) && Near(observation,64f/60f) && dwell == 0,
            "Transition emits only prior observed dwell, excluding its ambiguous crossing interval");
        dwell = 4;
        Check(!LaneObservationPolicy.Observe(ref dwell,4096,0,true,false,0.2f,out _) && dwell == 0,
            "Long polling gap cannot label a short lane as a68-second traversal");
        dwell = 4;
        Check(!LaneObservationPolicy.Observe(ref dwell,0,512,true,true,0.2f,out _) && dwell == 0,
            "Frame rewind clears timing instead of carrying another session's dwell");
        dwell = 4;
        Check(!LaneObservationPolicy.Observe(ref dwell,64,0,false,false,0.2f,out _) && dwell == 0,
            "Unknown lane clears observation rather than attributing off-network time");

        const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        Assembly mod = Assembly.LoadFrom(Path.GetFullPath(dll));
        Type graph = mod.GetType("RealisticPathFinding.Systems.CarTurnAndHierarchyBiasSystem", true);
        Type queue = typeof(PathfindQueueSystem);
        foreach (var pair in new[] { (typeof(CreateAction),"ShapeCreateActionsPatch"), (typeof(UpdateAction),"ShapeUpdateActionsPatch"), (typeof(DensityAction),"ShapeDensityActionsPatch") }) {
            var enqueue = queue.GetMethod("Enqueue", new[] { pair.Item1, typeof(Unity.Jobs.JobHandle) });
            Check(enqueue != null && !enqueue.IsStatic && enqueue.ReturnType == typeof(void), "Actual native managed enqueue contract resolves: " + pair.Item1.Name);
            var patch = mod.GetType("RealisticPathFinding.Patches." + pair.Item2, true).GetMethod("Prefix",all);
            Check(patch.GetParameters().Any(p => p.ParameterType == typeof(Unity.Jobs.JobHandle).MakeByRefType()),
                "Adapter forwards its writer dependency to native action lifetime: " + pair.Item1.Name);
            Check(Il.Read(patch).Any(i => i.Member is MethodInfo m && m.Name == "Shape" && m.DeclaringType == graph),
                "Compiled patch delegates shaping through the owned ECS system: " + pair.Item1.Name);
            var shape = graph.GetMethod("Shape",all,null,new[] { pair.Item1,typeof(Unity.Jobs.JobHandle).MakeByRefType() },null);
            var shapeCode = Il.Read(shape);
            Check(shapeCode.Any(i => i.Member is MethodInfo m && m.DeclaringType == typeof(Unity.Entities.EntityQuery) && m.Name == "GetDependency") &&
                shapeCode.Any(i => i.Member is MethodInfo m && m.DeclaringType == typeof(Unity.Entities.EntityQuery) && m.Name == "AddDependency"),
                "External action shaping explicitly publishes ECS read fences while owned system is disabled: " + pair.Item1.Name);
        }
        var lanesUpdate = Il.Read(typeof(LanesModifiedSystem).GetMethod("OnUpdate",all));
        foreach (Type action in new[] { typeof(CreateAction),typeof(UpdateAction) })
            Check(lanesUpdate.Any(i => i.Member is MethodInfo m && m.DeclaringType == queue && m.Name == "Enqueue" &&
                m.GetParameters().Length == 2 && m.GetParameters()[0].ParameterType == action),
                "Installed LanesModified calls managed enqueue outside its Burst producer: " + action.Name);
        var schedule = Il.Read(queue.GetMethod("ScheduleModificationJob",all));
        Check(schedule.Any(i => i.Member is FieldInfo f && f.Name == "m_WorkerData") && schedule.Any(i => i.Member is MethodInfo m && m.Name == "SetPathfindData"),
            "Native modification scheduling applies an action to all worker graph data");
        Check(!graph.GetFields(all).Any(f => f.FieldType.Name.StartsWith("NativeParallelHashMap")),
            "Graph override system retains no stale per-lane graph baseline map across city loads");
        foreach (string systemName in new[] { "PedestrianWalkCostFactorSystem", "PedestrianCrosswalkCostFactorSystem", "CarPrefabTurnCostFactorSystem" }) {
            var onPreload = Il.Read(mod.GetType("RealisticPathFinding.Systems." + systemName,true).GetMethod("OnGamePreload",all));
            Check(onPreload.Any(i => i.Member is MethodInfo m && m.Name == "RestoreOwned") &&
                onPreload.Any(i => i.Member is MethodInfo m && m.Name == "RemoveComponent"),
                "Prefab reload cleanup restores owned fields and retires transient original for recapture: " + systemName);
        }
        var bicycle = mod.GetType("RealisticPathFinding.Systems.BicycleOwnerLimiterSystem",true);
        var bicycleCreate = Il.Read(bicycle.GetMethod("OnCreate",all));
        Check(bicycleCreate.Any(i => i.Member is FieldInfo f && f.Name == "Options") &&
            bicycleCreate.Any(i => i.Int32 == (int)Unity.Entities.EntityQueryOptions.IgnoreComponentEnabledState),
            "Actual compiled bicycle query includes entirely disabled owner chunks for 0-to-100 recovery");
        var congestionCreate = Il.Read(mod.GetType("RealisticPathFinding.Systems.CarCongestionEwmaSystem",true).GetMethod("OnCreate",all));
        Check(congestionCreate.Any(i => i.Member is MethodInfo m && m.Name == "RequireAnyForUpdate") &&
            !congestionCreate.Any(i => i.Member is MethodInfo m && m.Name == "RequireForUpdate"),
            "Actual sampler can start from cars missing state instead of requiring initialized cars");
        Console.WriteLine($"PASS: {checks} production lane-cost policy and actual compiled/native lifecycle contracts; no Unity world, jobs or Harmony installation.");
        return 0;
    }
}
