using RealisticPathFinding.Utils;

int checks = 0;
void Check(bool pass, string name)
{
    if (!pass) throw new Exception(name);
    checks++;
}
bool Near(float a, float b) => Math.Abs(a - b) < 0.00001f;
float Walk(float distance, float ramp = 800f) => ResidentRoutePreferencePolicy.LongWalkSpeedMultiplier(distance, 600f, ramp, 0.6f);
float Bike(float distance, float ramp = 2000f) => ResidentRoutePreferencePolicy.GetBikeDistanceMult(distance, 200f, 0.5f, 4000f, ramp, 0.4f);
Check(Near(Walk(0), 1), "Zero-length walk has no long-distance aversion");
Check(Near(Walk(599), 1) && Near(Walk(600), 1), "Walking comfort boundary retains native estimated speed");
Check(Near(Walk(1000), 0.8f), "Walking preference changes smoothly within the configured ramp");
Check(Near(Walk(1400), 0.6f) && Near(Walk(100000), 0.6f), "Long-walk aversion stops at configured floor");
Check(Near(Walk(600, 0), 1) && Near(Walk(601, 0), 0.6f), "Zero walking ramp remains finite and bounded");
float previous = 1f;
for (int distance = 0; distance <= 10000; distance += 25)
{
    float current = Walk(distance);
    if (current > previous + 0.00001f || current < 0.59999f || !float.IsFinite(current))
        throw new Exception("Walking aversion must remain monotonic, finite and within configured bounds");
    previous = current;
}
checks++;
Check(Near(Bike(0), 1), "Zero-length bicycle path is neutral");
Check(Near(Bike(100), 0.75f), "Short bicycle journeys retain existing convenience penalty");
Check(Near(Bike(200), 1) && Near(Bike(1000), 1), "Ordinary bicycle journeys remain neutral");
Check(Near(Bike(4000), 1), "Long bicycle comfort boundary is continuous");
Check(Near(Bike(5000), 0.7f), "Long bicycle preference follows configured ramp");
Check(Near(Bike(6000), 0.4f) && Near(Bike(100000), 0.4f), "Long bicycle penalty stops at configured floor");
Check(Near(Bike(5000, 0), 1), "Disabled long bicycle ramp preserves neutral estimate");
Check(Near(ResidentRoutePreferencePolicy.LongWalkSpeedMultiplier(100000, 600, 800, 1), 1), "Neutral walk setting restores native estimate");
Check(Near(ResidentRoutePreferencePolicy.GetBikeDistanceMult(100000, 200, 1, 4000, 2000, 1), 1), "Neutral bike settings restore native estimate");
Console.WriteLine($"PASS: {checks} resident route-preference checks using production helpers and installed Unity mathematics; no Unity world/jobs.");
