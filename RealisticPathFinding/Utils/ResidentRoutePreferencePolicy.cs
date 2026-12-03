using Unity.Mathematics;

namespace RealisticPathFinding.Utils
{
    // The existing RPF resident route preferences, shared with the standalone
    // regression harness. These affect route estimation, not movement speed.
    internal static class ResidentRoutePreferencePolicy
    {
        internal static float LongWalkSpeedMultiplier(float distance, float comfort, float ramp, float minimum)
        {
            float t = math.saturate((distance - comfort) / math.max(1f, ramp));
            t = t * t * (3f - 2f * t);
            return math.lerp(1f, minimum, t);
        }

        internal static float GetBikeDistanceMult(float distance, float shortComfort, float shortMinimum,
            float longComfort, float longRamp, float longMinimum)
        {
            if (distance <= 0f) return 1f;
            if (distance < shortComfort && shortComfort > 1f)
                return math.lerp(shortMinimum, 1f, math.saturate(distance / shortComfort));
            if (distance > longComfort && longRamp > 0f)
                return math.lerp(1f, longMinimum, math.saturate((distance - longComfort) / longRamp));
            return 1f;
        }
    }
}
