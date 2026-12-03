using Unity.Mathematics;

namespace RealisticPathFinding.Utils
{
    // Leisure-only use of Divert.m_Data. Vanilla reserves bit 30 and the low
    // 20 bits for the dwell clock AFTER arrival. Bit 29 marks our approach clock.
    // No native job fields, lookups, collections or component layout are added.
    internal static class LeisureDiversionPolicy
    {
        internal const uint FrameMask = 0xFFFFF;
        internal const uint TravelStarted = 0x20000000;
        internal const uint DwellStarted = 0x40000000;

        internal static int BeginTravel(uint frame) => (int)(TravelStarted | (frame & FrameMask));

        internal static uint TimeoutFrames(float timeFactor, uint baseTicksPerDay)
        {
            if (!math.isfinite(timeFactor) || timeFactor <= 0f) timeFactor = 1f;
            // An incidental activity should not consume over two simulated hours
            // just trying to reach its nearby connected location. Stay well below
            // the packed clock's wrap interval, even for extreme time settings.
            return (uint)math.clamp(baseTicksPerDay * timeFactor / 12f, 16f, FrameMask / 4u);
        }

        internal static bool ObserveTravel(ref int data, uint frame, uint timeoutFrames)
        {
            uint packed = (uint)data;
            if ((packed & DwellStarted) != 0) return false; // Preserve vanilla dwell behavior.
            if ((packed & TravelStarted) == 0)
            {
                // Existing saves get a full grace interval; never invent an age.
                data = BeginTravel(frame);
                return false;
            }
            uint elapsed = (frame - (packed & FrameMask)) & FrameMask;
            return elapsed >= timeoutFrames;
        }
    }
}
