using RealisticPathFinding.Utils;

int checks = 0;
void Check(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); checks++; }
const uint day = 262144;
uint duration = LeisureDiversionPolicy.TimeoutFrames(4.5f, day);
Check(duration == 98304, "Two hours follow the actual RT 4.5x day length");
Check(LeisureDiversionPolicy.TimeoutFrames(1, day) == day / 12, "Standalone RPF uses the native day length");
foreach (float value in new[] { 0, -1, float.NaN, float.PositiveInfinity, float.NegativeInfinity })
    Check(LeisureDiversionPolicy.TimeoutFrames(value, day) == day / 12, "Invalid clock factors use the native fallback");
Check(LeisureDiversionPolicy.TimeoutFrames(float.MaxValue, day) == LeisureDiversionPolicy.FrameMask / 4,
    "Extreme clock scaling remains below packed-clock wrap");
Check(LeisureDiversionPolicy.TimeoutFrames(.000001f, day) == 16, "Very short clocks retain a nonzero update interval");
foreach (uint start in new[] { 0u, 1u, LeisureDiversionPolicy.FrameMask - 20, uint.MaxValue - 20 })
{
    int data = LeisureDiversionPolicy.BeginTravel(start);
    Check((uint)data == (LeisureDiversionPolicy.TravelStarted | (start & LeisureDiversionPolicy.FrameMask)),
        "Approach clock starts with its own flag and the native low timestamp bits");
    Check(!LeisureDiversionPolicy.ObserveTravel(ref data, start, duration), "Fresh approach is allowed");
    Check(!LeisureDiversionPolicy.ObserveTravel(ref data, unchecked(start + duration - 1), duration),
        "The full grace interval is preserved across timestamp and uint wraps");
    Check(LeisureDiversionPolicy.ObserveTravel(ref data, unchecked(start + duration), duration),
        "Unreached approach expires exactly at the deadline across both wraps");
}
foreach (int legacy in new[] { 0, 1234 })
{
    int data = legacy;
    Check(!LeisureDiversionPolicy.ObserveTravel(ref data, 500000, duration), "Saved untracked approaches get a fresh grace period");
    Check(!LeisureDiversionPolicy.ObserveTravel(ref data, 500000 + duration - 1, duration) &&
        LeisureDiversionPolicy.ObserveTravel(ref data, 500000 + duration, duration), "Saved actors use the same bounded approach rule");
}
int dwell = (int)(LeisureDiversionPolicy.DwellStarted | 123u), originalDwell = dwell;
Check(!LeisureDiversionPolicy.ObserveTravel(ref dwell, 123 + 4 * duration, duration) && dwell == originalDwell,
    "Already arrived native dwell state is neither rearmed nor cancelled");
int both = (int)(LeisureDiversionPolicy.DwellStarted | LeisureDiversionPolicy.TravelStarted | 123u);
Check(!LeisureDiversionPolicy.ObserveTravel(ref both, 123 + duration, duration), "Native arrival takes precedence over approach tracking");
int looping = 0, hits = 0; uint firstExpiry = 0;
for (uint tick = 0; tick <= 3 * duration; tick += 16)
    if (LeisureDiversionPolicy.ObserveTravel(ref looping, tick, duration)) { hits++; if (hits == 1) firstExpiry = tick; }
Check(firstExpiry == duration && hits > 0, "A continuously circling traveler cannot miss the timeout on the actual update grid");
int arrived = LeisureDiversionPolicy.BeginTravel(0);
for (uint tick = 0; tick <= 3 * duration; tick += 16)
{
    if (tick == duration / 2) arrived = (int)(LeisureDiversionPolicy.DwellStarted | tick);
    if (LeisureDiversionPolicy.ObserveTravel(ref arrived, tick, duration)) throw new InvalidOperationException("Approach rule cancelled an arrived activity");
}
checks++;
Console.WriteLine($"PASS {checks} production leisure approach timeout, RT/native clock scaling, save migration, arrival protection and wrap/grid checks. No game/world/jobs executed.");
