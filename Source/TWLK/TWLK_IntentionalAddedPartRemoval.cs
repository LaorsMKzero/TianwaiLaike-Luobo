using System;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace TWLK
{
    [HarmonyPatch(typeof(Pawn_HealthTracker), nameof(Pawn_HealthTracker.RemoveHediff))]
    public static class TWLK_Patch_IntentionalAddedPartRemoval
    {
        public struct RemovalState
        {
            public Pawn pawn;
            public BodyPartRecord part;
            public HediffDef removedDef;
            public Hediff removedHediff;
            public bool intentional;
        }

        public static void Prefix(
            Pawn_HealthTracker __instance,
            Hediff hediff,
            out RemovalState __state)
        {
            __state = new RemovalState();

            Pawn pawn =
                TWLK_TiantuImmunityUtility.GetPawnFromHealthTracker(__instance);
            if (MissingPartAdditionContext.IsActive ||
                !TWLK_TiantuUtility.IsTiantuPawn(pawn) ||
                pawn.Dead ||
                hediff?.Part == null ||
                !TWLK_TiantuImmunityUtility.IsRemovableTiantuAddedPart(hediff.def))
            {
                return;
            }

            __state.pawn = pawn;
            __state.part = hediff.Part;
            __state.removedDef = hediff.def;
            __state.removedHediff = hediff;
            __state.intentional = true;
        }

        public static void Postfix(RemovalState __state)
        {
            if (!__state.intentional)
            {
                return;
            }

            Pawn pawn = __state.pawn;
            BodyPartRecord part = __state.part;
            if (pawn?.health?.hediffSet == null ||
                pawn.health.hediffSet.hediffs.Contains(__state.removedHediff) ||
                pawn.health.hediffSet.hediffs.Any(hediff =>
                    hediff?.Part == part && hediff.def == __state.removedDef))
            {
                return;
            }

            try
            {
                bool hasMissing = pawn.health.hediffSet.hediffs.Any(hediff =>
                    hediff?.Part == part &&
                    (hediff is Hediff_MissingPart ||
                     hediff.def == HediffDefOf.MissingBodyPart));
                if (!hasMissing)
                {
                    Hediff missing = HediffMaker.MakeHediff(
                        HediffDefOf.MissingBodyPart,
                        pawn,
                        part);
                    pawn.health.AddHediff(missing, part);
                }

            }
            catch (Exception exception)
            {
                Log.Warning(
                    "[TWLK] Failed to confirm intentional AddedPart removal: " +
                    exception);
            }
        }
    }
}
