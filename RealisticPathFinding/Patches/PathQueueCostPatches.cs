using Game.Pathfind;
using HarmonyLib;
using RealisticPathFinding.Systems;
using Unity.Jobs;

namespace RealisticPathFinding.Patches
{
    // These Enqueue entry points are managed calls made by LanesModifiedSystem
    // after it schedules native Burst producers; no interception inside Burst.
    [HarmonyPatch(typeof(PathfindQueueSystem), nameof(PathfindQueueSystem.Enqueue), new[] { typeof(CreateAction), typeof(JobHandle) })]
    internal static class ShapeCreateActionsPatch
    {
        private static void Prefix(PathfindQueueSystem __instance, CreateAction action, ref JobHandle dependencies)
        {
            if (Mod.m_Setting != null) __instance.World.GetExistingSystemManaged<CarTurnAndHierarchyBiasSystem>()?.Shape(action, ref dependencies);
        }
    }

    [HarmonyPatch(typeof(PathfindQueueSystem), nameof(PathfindQueueSystem.Enqueue), new[] { typeof(UpdateAction), typeof(JobHandle) })]
    internal static class ShapeUpdateActionsPatch
    {
        private static void Prefix(PathfindQueueSystem __instance, UpdateAction action, ref JobHandle dependencies)
        {
            if (Mod.m_Setting != null) __instance.World.GetExistingSystemManaged<CarTurnAndHierarchyBiasSystem>()?.Shape(action, ref dependencies);
        }
    }

    [HarmonyPatch(typeof(PathfindQueueSystem), nameof(PathfindQueueSystem.Enqueue), new[] { typeof(DensityAction), typeof(JobHandle) })]
    internal static class ShapeDensityActionsPatch
    {
        private static void Prefix(PathfindQueueSystem __instance, DensityAction action, ref JobHandle dependencies)
        {
            if (Mod.m_Setting != null) __instance.World.GetExistingSystemManaged<CarTurnAndHierarchyBiasSystem>()?.Shape(action, ref dependencies);
        }
    }
}
