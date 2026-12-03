using Game.Net;
using Game.Pathfind;
using Unity.Mathematics;

namespace RealisticPathFinding.Utils
{
    // Operates on a fresh native specification, never on an already-adjusted graph edge.
    internal struct LaneCostPolicy
    {
        internal float TurnSeconds, MinTurnDegrees, MaxTurnDegrees, UTurnDegrees, UTurnSeconds;
        internal float Collector, Local, VeryLocal;

        internal float Hierarchy(in CarLane lane)
        {
            if ((lane.m_Flags & CarLaneFlags.Highway) != 0) return 0f;
            return lane.m_SpeedLimit >= 16.7f ? Collector : lane.m_SpeedLimit >= 11.1f ? Local : VeryLocal;
        }

        internal float Turn(in Curve curve)
        {
            float3 incoming = math.normalizesafe(curve.m_Bezier.b - curve.m_Bezier.a);
            float3 outgoing = math.normalizesafe(curve.m_Bezier.d - curve.m_Bezier.c);
            if (math.lengthsq(incoming) == 0f || math.lengthsq(outgoing) == 0f) return 0f;
            float angle = math.degrees(math.acos(math.clamp(math.dot(incoming, outgoing), -1f, 1f)));
            float seconds = angle > MinTurnDegrees
                ? math.saturate((angle - MinTurnDegrees) / math.max(0.001f, MaxTurnDegrees - MinTurnDegrees)) * TurnSeconds : 0f;
            return seconds + (angle >= UTurnDegrees ? UTurnSeconds : 0f);
        }

        internal void Apply(ref PathSpecification specification, in CarLane lane, in Curve curve, float congestion)
        {
            // A car entity can also own a pure track/bicycle secondary specification.
            if ((specification.m_Methods & (PathMethod.Road | PathMethod.MediumRoad | PathMethod.Taxi)) == 0) return;
            specification.m_Costs.m_Value.y += Turn(in curve);
            specification.m_Density = ApplyDensity(specification.m_Density, in lane, congestion);
        }

        internal float ApplyDensity(float baseline, in CarLane lane, float congestion)
            => math.max(0f, baseline + Hierarchy(in lane) + congestion);

        internal static float StepDensity(float current, float desired)
            => current + math.clamp(desired - current, -0.08f, 0.08f);
    }

    internal static class LaneObservationPolicy
    {
        internal const uint SampleFrames = 64;

        // A transition can hide several fast lanes. Its whole polling interval
        // is not evidence of dwell on the previously observed lane.
        internal static bool Observe(ref float observedSeconds, uint frame, uint previousFrame,
            bool hasLane, bool sameLane, float minimumSeconds, out float sampleSeconds)
        {
            sampleSeconds = 0f;
            if (!hasLane || frame < previousFrame || frame - previousFrame > SampleFrames * 2) {
                observedSeconds = 0f; return false;
            }
            if (sameLane) { observedSeconds += (frame - previousFrame) / 60f; return false; }
            sampleSeconds = observedSeconds;
            observedSeconds = 0f;
            return sampleSeconds > 0f && sampleSeconds >= minimumSeconds;
        }
    }
}
