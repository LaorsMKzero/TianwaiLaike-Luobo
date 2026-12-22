using System;
using HarmonyLib;
using RimWorld;
using Verse;

namespace TWLK
{
    // These conditions affect only the original stat factors. Gene identity and
    // individual linked render nodes remain present when a component is lost.
    public sealed class ConditionalStatAffecter_TWLK_HardwarePresent : ConditionalStatAffecter
    {
        public string hardware;

        // Part health is defined in terms of Pawn.HealthScale, and HealthScale is
        // itself a stat: any mod with a HealthScale postfix that reads stats will
        // call straight back into Applies. Without this guard the chain
        // Applies -> HasPart -> GetPartHealth -> HealthScale -> (that mod) ->
        // GetStatValue -> Applies never ends and overflows the stack during load.
        // The nested evaluation runs with the factor disabled and then unwinds,
        // so the outer call still sees a real part health value.
        [ThreadStatic] private static bool evaluating;

        public override string Label => ("TWLK_HardwareGene_" + hardware).Translate();

        public override bool Applies(StatRequest req)
        {
            Pawn pawn = req.Thing as Pawn;
            if (!TWLK_FixedSpeciesGenes.IsTiantu(pawn) || pawn.health?.hediffSet == null)
                return false;
            if (evaluating) return false;
            evaluating = true;
            try
            {
                switch (hardware)
                {
                    case "PowerCore":
                        return HasPart(pawn, "TWLK_TiantuPowerCore");
                    case "Antenna":
                        return HasPart(pawn, "TWLK_TiantuLifeDetectionCrystalCluster");
                    case "ExternalStructure":
                        return HasPart(pawn, "TWLK_TiantuRabbitEarSensor") ||
                            HasPart(pawn, "TWLK_TiantuTailBalanceUnit");
                    default:
                        return false;
                }
            }
            finally
            {
                evaluating = false;
            }
        }

        private static bool HasPart(Pawn pawn, string defName)
        {
            var parts = pawn.RaceProps?.body?.AllParts;
            if (parts == null) return false;
            for (int i = 0; i < parts.Count; i++)
                if (parts[i].def?.defName == defName &&
                    !pawn.health.hediffSet.PartIsMissing(parts[i]) &&
                    pawn.health.hediffSet.GetPartHealth(parts[i]) > 0f) return true;
            return false;
        }
    }

    // Native health mutation paths call DirtyCache after rebuilding their missing
    // part cache. StatWorker's optional temporary cache is a separate cache and
    // otherwise can retain a factor after a component is removed or restored.
    [HarmonyPatch(typeof(HediffSet), nameof(HediffSet.DirtyCache))]
    internal static class TWLK_Patch_HardwareGeneStatCache
    {
        private static readonly string[] AffectedStats =
        {
            "WorkSpeedGlobal", "ImmunityGainSpeed", "InjuryHealingFactor",
            "ResearchSpeed", "MedicalTendQuality", "SocialImpact"
        };

        private static void Postfix(HediffSet __instance)
        {
            Pawn pawn = __instance?.pawn;
            if (!TWLK_FixedSpeciesGenes.IsTiantu(pawn)) return;
            for (int i = 0; i < AffectedStats.Length; i++)
                DefDatabase<StatDef>.GetNamedSilentFail(AffectedStats[i])?.Worker.ClearCacheForThing(pawn);
        }
    }
}
