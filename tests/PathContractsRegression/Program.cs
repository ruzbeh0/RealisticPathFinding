using System;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;

internal static class Program
{
    private static int Main(string[] args)
    {
        string managed = args.Length == 0 ? @"C:\Program Files (x86)\Steam\steamapps\common\Cities Skylines II\Cities2_Data\Managed" : args[0];
        AppDomain.CurrentDomain.AssemblyResolve += (_, request) =>
        {
            string path = Path.Combine(managed, new AssemblyName(request.Name).Name + ".dll");
            return File.Exists(path) ? Assembly.LoadFrom(path) : null;
        };
        return Run();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int Run()
    {
        int checks = 0;
        void Check(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
            checks++;
        }
        RealisticPathFinding.Utils.GameApiCompatibility.Validate();
        foreach (var type in new[] { typeof(RealisticPathFinding.Patches.Patch_GetCarDriveSpecification_Road),
            typeof(RealisticPathFinding.Patches.Patch_GetCarDriveSpecification_RoadWithTrack),
            typeof(RealisticPathFinding.Patches.Patch_GetTaxiDriveSpecification) })
            Check(RealisticPathFinding.Utils.GameApiCompatibility.ResolvePatchTarget(type).IsStatic,
                "Declared road/track/taxi patch resolves against installed game");

        var original = new Game.Pathfind.PathSpecification
        {
            m_Costs = new Game.Pathfind.PathfindCosts { m_Value = new Unity.Mathematics.float4(2, 3, 4, 5) },
            m_RestrictedVehicles = Game.Vehicles.CarTypes.PersonalCar | Game.Vehicles.CarTypes.DeliveryTruck,
            m_Rules = Game.Pathfind.RuleFlags.ForbidPrivateTraffic,
            m_Methods = Game.Pathfind.PathMethod.Taxi,
            m_AccessRequirement = 123,
            m_Flags = Game.Pathfind.EdgeFlags.Forward,
            m_Length = 82,
            m_MaxSpeed = 13,
            m_Density = 0.3f,
            m_BlockageStart = 10,
            m_BlockageEnd = 60,
            m_FlowOffset = 9
        };
        var lane = new Game.Net.CarLane { m_Flags = Game.Net.CarLaneFlags.PublicOnly };
        RealisticPathFinding.Mod.m_Setting = new RealisticPathFinding.Setting { nonbus_buslane_penalty_sec = 20 };
        var adjusted = original;
        RealisticPathFinding.Patches.BusLanePenaltyConfig.AddPenalty(ref adjusted, in lane);
        Check(adjusted.m_Costs.m_Value.x == 22 && adjusted.m_Costs.m_Value.y == 3 &&
            adjusted.m_Costs.m_Value.z == 4 && adjusted.m_Costs.m_Value.w == 5, "Penalty changes only behavior-time cost");
        Check(adjusted.m_RestrictedVehicles == original.m_RestrictedVehicles && adjusted.m_Rules == original.m_Rules,
            "New vehicle restrictions and native rules survive cost adjustment");
        Check(adjusted.m_AccessRequirement == original.m_AccessRequirement && adjusted.m_Methods == original.m_Methods &&
            adjusted.m_Flags == original.m_Flags, "Park/access requirements and path methods survive cost adjustment");
        Check(adjusted.m_Length == original.m_Length && adjusted.m_MaxSpeed == original.m_MaxSpeed &&
            adjusted.m_Density == original.m_Density && adjusted.m_FlowOffset == original.m_FlowOffset &&
            adjusted.m_BlockageStart == original.m_BlockageStart && adjusted.m_BlockageEnd == original.m_BlockageEnd,
            "Geometry, flow and closure fields survive cost adjustment");
        lane.m_Flags = 0;
        adjusted = original;
        RealisticPathFinding.Patches.BusLanePenaltyConfig.AddPenalty(ref adjusted, in lane);
        Check(adjusted.m_Costs.m_Value.x == original.m_Costs.m_Value.x, "Ordinary lane receives no bus-lane penalty");
        lane.m_Flags = Game.Net.CarLaneFlags.PublicOnly;
        RealisticPathFinding.Mod.m_Setting.nonbus_buslane_penalty_sec = -5;
        RealisticPathFinding.Patches.BusLanePenaltyConfig.AddPenalty(ref adjusted, in lane);
        Check(adjusted.m_Costs.m_Value.x == original.m_Costs.m_Value.x, "Disabled penalty cannot lower native cost");

        Time2WorkInterop.Configure(true);
        Time2Work.Time2WorkTimeSystem.timeReductionFactor = 0;
        Time2Work.Time2WorkTimeSystem.kTicksPerDay = 0;
        Check(Time2WorkInterop.GetFactor() == 1, "RT not initialized yet uses safe temporary factor");
        Time2Work.Time2WorkTimeSystem.timeReductionFactor = 3.5f;
        Check(Time2WorkInterop.GetFactor() == 3.5f, "Late RT initialization is visible without repeated type scans");
        Time2Work.Time2WorkTimeSystem.timeReductionFactor = 2;
        Check(Time2WorkInterop.GetFactor() == 2, "New city clock value replaces old cached value");
        Time2Work.Time2WorkTimeSystem.timeReductionFactor = float.NaN;
        Time2Work.Time2WorkTimeSystem.kTicksPerDay = Game.Simulation.TimeSystem.kTicksPerDay * 2;
        Check(Time2WorkInterop.GetFactor() == 2, "Invalid factor falls back to actual tick count");
        Time2WorkInterop.Configure(false);
        Check(Time2WorkInterop.GetFactor() == 1, "Disabled RT does not leak a loaded assembly clock value");
        Time2WorkInterop.Configure(true);
        Time2Work.Time2WorkTimeSystem.timeReductionFactor = float.PositiveInfinity;
        Time2Work.Time2WorkTimeSystem.kTicksPerDay = -1;
        Check(Time2WorkInterop.GetFactor() == 1, "Invalid clock data cannot produce nonfinite costs");
        Console.WriteLine($"PASS: {checks} installed-game patch, path-specification and clock-interop checks; no Unity world or Harmony installation.");
        return 0;
    }
}

namespace RealisticPathFinding
{
    internal static class Mod { internal static Setting m_Setting; }
    internal sealed class Setting { internal float nonbus_buslane_penalty_sec; }
}

namespace Time2Work
{
    internal static class Time2WorkTimeSystem
    {
        public static float timeReductionFactor;
        public static int kTicksPerDay;
    }
}
