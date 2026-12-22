using System;
using HarmonyLib;
using Verse;

namespace TWLK
{
    // HF07 C missing-head latch: native AddHediff(MissingBodyPart, head module)
    // registers the missing part but does not always reach the existing
    // Notify_HediffChanged/RemoveHediff terminal paths. This postfix runs after
    // the native add, so PartIsMissing(core.Part) is already true, and asks the
    // existing permanent-loss latch to record the terminal state in the same
    // frame. It never clears the terminal flag, never restores the head and
    // never manufactures a replacement core.
    [HarmonyPatch(typeof(Pawn_HealthTracker), nameof(Pawn_HealthTracker.AddHediff), new Type[]
    {
        typeof(Hediff),
        typeof(BodyPartRecord),
        typeof(DamageInfo?),
        typeof(DamageWorker.DamageResult)
    })]
    public static class TWLK_Patch_HF07_CoreMissingHeadLatch
    {
        public static void Postfix(Pawn_HealthTracker __instance, Hediff hediff)
        {
            Pawn pawn = TWLK_TiantuImmunityUtility.GetPawnFromHealthTracker(__instance);
            if (!TWLK_TiantuUtility.IsTiantuPawn(pawn)) return;
            if (!(hediff is Hediff_MissingPart)) return;
            BodyPartRecord part = hediff.Part;
            if (part?.def == null || part.def.defName != "TWLK_TiantuHeadModule") return;
            TWLK_PersonalityCoreLifeUtility.QueueDeathIfPersonalityCoreMissing(pawn);
        }
    }
}
