using HarmonyLib;
using RimWorld;
using Verse;

namespace TWLK
{
    // Tiantu death rule requested by the author on 2026-10-28:
    // the personality core is the only fatal component. Losing the power core
    // stays the existing repairable shutdown state (0.01 consciousness), and
    // destroying the chassis, cooling module, limbs or accumulating injuries
    // leaves the pawn alive but downed. Explicit Pawn.Kill calls are unchanged.
    [HarmonyPatch(typeof(Pawn_HealthTracker), nameof(Pawn_HealthTracker.ShouldBeDead))]
    public static class TWLK_Patch_DualCoreLife
    {
        public static void Postfix(Pawn_HealthTracker __instance, ref bool __result)
        {
            if (!__result) return;

            Pawn pawn = TWLK_TiantuImmunityUtility.GetPawnFromHealthTracker(__instance);
            if (!TWLK_DualCoreLifeUtility.IsLiveTiantu(pawn)) return;
            if (pawn.Dead) return;
            if (TWLK_PersonalityCoreLifeUtility.IsTerminal(pawn)) return;
            if (TWLK_PersonalityCoreLifeUtility.HasPersonalityCore(pawn))
            {
                __result = false;
            }
        }
    }

    // A destroyed chassis no longer kills, so it must still stop the pawn from
    // walking around as a torso-less body. The condition is derived from health
    // state, not a new saved flag, so Scribe round-trips need no migration.
    [HarmonyPatch(typeof(Pawn_HealthTracker), nameof(Pawn_HealthTracker.ShouldBeDowned))]
    public static class TWLK_Patch_DualCoreDowned
    {
        public static void Postfix(Pawn_HealthTracker __instance, ref bool __result)
        {
            if (__result) return;

            Pawn pawn = TWLK_TiantuImmunityUtility.GetPawnFromHealthTracker(__instance);
            if (!TWLK_DualCoreLifeUtility.IsLiveTiantu(pawn)) return;
            if (pawn.Dead) return;

            BodyPartRecord chassis = pawn.RaceProps?.body?.corePart;
            if (chassis == null) return;
            if (PawnCapacityUtility.CalculatePartEfficiency(pawn.health.hediffSet, chassis) <= 0.0001f)
            {
                __result = true;
            }
        }
    }

    internal static class TWLK_DualCoreLifeUtility
    {
        internal static bool IsLiveTiantu(Pawn pawn)
        {
            if (!TWLK_TiantuUtility.IsTiantuPawn(pawn)) return false;
            if (Scribe.mode != LoadSaveMode.Inactive || !UnityData.IsInMainThread) return false;
            Comp_TWLK_Tiantu state = pawn.TryGetComp<Comp_TWLK_Tiantu>();
            return state != null && state.initialized;
        }
    }
}
