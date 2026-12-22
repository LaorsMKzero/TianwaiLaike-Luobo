using HarmonyLib;
using RimWorld;
using Verse;

namespace TWLK
{
    // Keep vanilla patient eligibility, reservations, and ingestion; only align the
    // food-need threshold with the existing persistent 60% -> 99% energy latch.
    [HarmonyPatch(typeof(FeedPatientUtility), nameof(FeedPatientUtility.IsHungry))]
    public static class TWLK_EnergyPatientFeedThresholdPatch
    {
        public static void Postfix(Pawn p, ref bool __result)
        {
            if (!TWLK_TiantuUtility.IsTiantuPawn(p) || p.needs?.food == null)
                return;
            __result = TWLK_EnergyNeedUtility.UpdateFullFeedLatch(p, p.needs.food.CurLevelPercentage);
        }
    }
}
