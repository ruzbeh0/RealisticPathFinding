namespace RealisticPathFinding.Utils
{
    public static class WorkRouteBudgetPolicy
    {
#if RPF_WORK_ROUTE_TRIAL
        public const bool BuildEnabled=true;
#else
        public const bool BuildEnabled=false;
#endif
        // Search allowance only. This does not alter generalized route costs,
        // modes, physical speeds, job search, school/shopping or trip timing.
        public static float Apply(float nativeCost,bool workTrip)
        {
            if(!BuildEnabled||!workTrip||float.IsNaN(nativeCost)||float.IsInfinity(nativeCost)||nativeCost<=0)return nativeCost;
            double expanded=(double)nativeCost*2;
            return expanded>float.MaxValue?float.MaxValue:(float)expanded;
        }
    }
}
