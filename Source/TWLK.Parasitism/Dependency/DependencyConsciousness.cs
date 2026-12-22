using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace TWLK.Parasitism
{
    // Apply each whitelisted capacity once, after native injury, gene, cap and rounding.
    // Work/combat stats inherit those capacities through their own native formulas.
    [HarmonyPatch(typeof(PawnCapacityUtility), nameof(PawnCapacityUtility.CalculateCapacityLevel))]
    internal static class DependencyCapacityPatch
    {
        internal static bool Affected(PawnCapacityDef capacity) =>
            capacity == PawnCapacityDefOf.Moving || capacity == PawnCapacityDefOf.Manipulation ||
            capacity == PawnCapacityDefOf.Talking || capacity == PawnCapacityDefOf.Sight ||
            capacity == PawnCapacityDefOf.Hearing;

        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(HediffSet diffSet, PawnCapacityDef capacity, bool forTradePrice,
            List<PawnCapacityUtility.CapacityImpactor> impactors, ref float __result)
        {
            if (forTradePrice || DependencyTradeScope.Contains(diffSet?.pawn) || !Affected(capacity) || diffSet == null) return;
            for (int i = 0; i < diffSet.hediffs.Count; i++)
            {
                var state = diffSet.hediffs[i] as Hediff_Dependency;
                if (state == null || state.OtherFactor == 1f) continue;
                __result *= state.OtherFactor;
                if (impactors != null) impactors.Add(new DependencyCapacityImpactor {
                    hediff = state, factor = state.OtherFactor
                });
            }
        }

        private sealed class DependencyCapacityImpactor : PawnCapacityUtility.CapacityImpactorHediff
        {
            internal float factor;
            public override string Readable(Pawn pawn) => hediff.LabelCap + ": ×" + factor.ToString("0.##");
        }
    }
}
