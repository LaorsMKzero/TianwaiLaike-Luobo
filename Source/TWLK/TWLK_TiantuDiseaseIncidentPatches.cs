using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace TWLK
{
    // Keep disease event eligibility consistent with the final health guard.
    // In particular, native mechanites are allowed by this precise classifier.
    public static class TWLK_TiantuDiseaseIncidentUtility
    {
        public static bool IsImmune(Pawn pawn, HediffDef disease)
        {
            return TWLK_TiantuImmunityUtility.IsTiantuPawn(pawn)
                && TWLK_TiantuImmunityUtility.IsToxicOrPoisonHediff(disease);
        }

        public static IEnumerable<Pawn> Eligible(IEnumerable<Pawn> pawns, HediffDef disease)
        {
            return pawns == null ? null : pawns.Where(pawn => !IsImmune(pawn, disease));
        }
    }

    [HarmonyPatch(typeof(IncidentWorker_Disease), "PotentialVictims")]
    public static class TWLK_Patch_Disease_PotentialVictims
    {
        public static void Postfix(IncidentWorker_Disease __instance, ref IEnumerable<Pawn> __result)
        {
            // Filter before ActualVictims.Take chooses its final victim slots.
            __result = TWLK_TiantuDiseaseIncidentUtility.Eligible(__result, __instance.def.diseaseIncident);
        }
    }

    [HarmonyPatch(typeof(IncidentWorker_Disease), nameof(IncidentWorker_Disease.ApplyToPawns))]
    public static class TWLK_Patch_Disease_ApplyToPawns
    {
        public static void Prefix(IncidentWorker_Disease __instance, ref IEnumerable<Pawn> pawns)
        {
            // Some callers pass a list directly. Native ApplyToPawns records a
            // victim and illness tale even when TryApply added no health state.
            pawns = TWLK_TiantuDiseaseIncidentUtility.Eligible(pawns, __instance.def.diseaseIncident);
        }
    }

    [HarmonyPatch(typeof(ImmunityHandler), nameof(ImmunityHandler.DiseaseContractChanceFactor),
        new Type[] { typeof(HediffDef), typeof(HediffDef), typeof(BodyPartRecord) },
        new ArgumentType[] { ArgumentType.Normal, ArgumentType.Out, ArgumentType.Normal })]
    public static class TWLK_Patch_ImmunityHandler_DiseaseContractChanceFactor
    {
        public static void Postfix(ImmunityHandler __instance, HediffDef diseaseDef, ref float __result)
        {
            // Also protects native non-incident infection probability callers.
            // Leave immunityCause untouched: this immunity is racial, not a
            // fictional protective Hediff to advertise in blocked letters.
            if (TWLK_TiantuDiseaseIncidentUtility.IsImmune(__instance.pawn, diseaseDef))
                __result = 0f;
        }
    }
}
