using Game.Pathfind;
using Unity.Mathematics;

namespace RealisticPathFinding.Utils
{
    internal static class PathfindCostUtils
    {
        internal const float DefaultEpsilon = 1e-4f;

        internal static bool AlmostEqual(float a, float b, float epsilon = DefaultEpsilon)
        {
            return math.abs(a - b) < epsilon;
        }

        internal static bool AlmostEqual(PathfindCosts a, PathfindCosts b, float epsilon = DefaultEpsilon)
        {
            float4 d = math.abs(a.m_Value - b.m_Value);
            return d.x < epsilon && d.y < epsilon && d.z < epsilon && d.w < epsilon;
        }

        internal static float RestoreOwned(float current, float baseline, float appliedFactor)
            => AlmostEqual(current, baseline * appliedFactor) ? baseline : current;

        internal static PathfindCosts RestoreOwned(PathfindCosts current, PathfindCosts baseline, float appliedFactor)
        {
            // Ownership is checked per channel, preserving any new native/mode
            // or other-mod value rather than restoring an entire stale struct.
            current.m_Value = math.select(current.m_Value, baseline.m_Value,
                math.abs(current.m_Value - baseline.m_Value * appliedFactor) < DefaultEpsilon);
            return current;
        }
    }
}
