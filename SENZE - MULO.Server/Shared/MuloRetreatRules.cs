namespace Senze.Mulo
{
    internal static class MuloRetreatRules
    {
        public static bool HasWithdrawn(float distance, bool screened)
        {
            return distance >= 10f || (screened && distance >= 3f);
        }
        public static bool ShouldStart(bool requested, bool retreating, bool counterfirePending, bool hit, bool screened)
        {
            return requested && !retreating && !counterfirePending && (hit || !screened);
        }
    }
}
