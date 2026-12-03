using System;
using System.Reflection;
using Game.Citizens;
using Game.Companies;
using Game.Pathfind;
using Game.Simulation;
using HarmonyLib;
using RealisticPathFinding.Patches;
using Unity.Entities;

namespace RealisticPathFinding.Utils
{
    internal static class GameApiCompatibility
    {
        // Resolve the actual declarative Harmony signatures before replacing
        // any vanilla system. A compiled DLL alone cannot catch an old overload.
        internal static void Validate()
        {
            ResolvePatchTarget(typeof(Patch_GetCarDriveSpecification_Road));
            ResolvePatchTarget(typeof(Patch_GetCarDriveSpecification_RoadWithTrack));
            ResolvePatchTarget(typeof(Patch_GetTaxiDriveSpecification));
            foreach (var actionType in new[] { typeof(CreateAction), typeof(UpdateAction), typeof(DensityAction) })
            {
                var enqueue = AccessTools.DeclaredMethod(typeof(PathfindQueueSystem), "Enqueue", new[] { actionType, typeof(Unity.Jobs.JobHandle) });
                if (enqueue == null || enqueue.IsStatic || enqueue.ReturnType != typeof(void))
                    throw new MissingMethodException(typeof(PathfindQueueSystem).FullName, "Enqueue(" + actionType.Name + ", JobHandle)");
            }
            if (AccessTools.DeclaredMethod(typeof(TransportLineSystem), "OnUpdate", Type.EmptyTypes) == null)
                throw new MissingMethodException(typeof(TransportLineSystem).FullName, "OnUpdate()");
            RequireField(typeof(LeisureSeekerCooldown), "m_EndFrame", typeof(uint));
            RequireField(typeof(PathSpecification), "m_RestrictedVehicles", typeof(Game.Vehicles.CarTypes));
            if (!typeof(IEnableableComponent).IsAssignableFrom(typeof(CurrentVisit)) ||
                !typeof(IComponentData).IsAssignableFrom(typeof(OnlineShopping)))
                throw new MissingMemberException("Current visitor and online-shopping protocols are required.");
        }

        internal static MethodInfo ResolvePatchTarget(Type patchType)
        {
            var declarations = patchType.GetCustomAttributes(typeof(HarmonyPatch), false);
            foreach (HarmonyPatch declaration in declarations)
            {
                var info = declaration.info;
                if (info.declaringType == null || info.methodName == null || info.argumentTypes == null) continue;
                var method = AccessTools.DeclaredMethod(info.declaringType, info.methodName, info.argumentTypes);
                if (method == null || method.ReturnType != typeof(PathSpecification))
                    throw new MissingMethodException(info.declaringType.FullName, info.methodName);
                return method;
            }
            throw new MissingMemberException(patchType.FullName, "Fully specified Harmony target");
        }

        private static void RequireField(Type type, string name, Type fieldType)
        {
            if (AccessTools.Field(type, name)?.FieldType != fieldType)
                throw new MissingFieldException(type.FullName, name);
        }
    }
}
