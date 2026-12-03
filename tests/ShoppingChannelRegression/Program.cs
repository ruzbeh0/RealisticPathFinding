using RealisticPathFinding.Utils;

int checks = 0;
void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
    checks++;
}

// A successful physical purchase is the only channel that starts a citizen
// journey. Failed purchases, online orders and weightless services do not.
foreach (bool virtualGood in new[] { false, true })
foreach (bool online in new[] { false, true })
foreach (bool success in new[] { false, true })
{
    int channel = (virtualGood ? 4 : 0) | (online ? 2 : 0) | (success ? 1 : 0);
    Check(ShoppingChannelPolicy.RequiresCitizenJourney(virtualGood, online, success) == (channel == 1),
        $"Journey eligibility for channel {channel}");
}

// Explicit settings are used here; these are not assertions about loaded
// prefab defaults or calibrated real-world online purchase shares.
Check(!ShoppingChannelPolicy.ChooseOnline(0f, 0f, 100_000, 1f, 0f),
    "Zero traffic reduction with unit scale preserves in-person purchasing");
Check(!ShoppingChannelPolicy.ChooseOnline(0.99999f, 0f, 100_000, 1f, 0f),
    "Zero traffic reduction does not randomly suppress a physical trip at unit scale");
Check(ShoppingChannelPolicy.ChooseOnline(0f, 0.001f, 100_000, 0f, 0f),
    "Zero in-person scale always selects online");
Check(!ShoppingChannelPolicy.ChooseOnline(0.1999f, 0.0005f, 100_000, 10f, 0f),
    "Draw immediately below a 20% in-person boundary remains physical");
Check(ShoppingChannelPolicy.ChooseOnline(0.2f, 0.0005f, 100_000, 10f, 0f),
    "Draw at the channel boundary selects online");
Check(ShoppingChannelPolicy.ChooseOnline(0.9f, 0.0005f, 100_000, 10f, 0f),
    "Draw above the channel boundary selects online");
Check(!ShoppingChannelPolicy.ChooseOnline(0.1f, 0.0005f, 100_000, 10f, 0f) &&
    ShoppingChannelPolicy.ChooseOnline(0.1f, 0.0005f, 1_000_000, 10f, 0f),
    "Population changes native channel selection for otherwise identical settings");
Check(!ShoppingChannelPolicy.ChooseOnline(0.15f, 0.0005f, 100_000, 10f, 0f) &&
    ShoppingChannelPolicy.ChooseOnline(0.15f, 0.0005f, 100_000, 10f, 10f),
    "Native in-person offset remains effective");
Check(!ShoppingChannelPolicy.ChooseOnline(0.99f, 0.0005f, 0, 2f, 0f),
    "Small-city denominator floor preserves native greater-than-one in-person likelihood");

Console.WriteLine($"PASS: {checks} purchase-channel checks using production policy and installed Unity mathematics; no sales/ECS jobs executed.");
