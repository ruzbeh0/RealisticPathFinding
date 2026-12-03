using Unity.Mathematics;

namespace RealisticPathFinding.Utils
{
    // Native 1.6.5 purchase-channel rules, kept separate from RPF route costs.
    internal static class ShoppingChannelPolicy
    {
        internal static bool ChooseOnline(float draw, float trafficReduction, int population,
            float inPersonScale, float inPersonOffset)
        {
            float populationFactor = math.sqrt(trafficReduction * population);
            float inPersonChance = inPersonScale /
                math.max(1f, populationFactor * (populationFactor + inPersonOffset));
            return draw >= inPersonChance;
        }

        internal static bool RequiresCitizenJourney(bool virtualGood, bool onlineShopping, bool purchased)
            => !virtualGood && !onlineShopping && purchased;
    }
}
