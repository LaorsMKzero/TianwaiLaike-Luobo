using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace TWLK
{
    // This comp is an item-info marker, deliberately limited to this one outfit.
    public sealed class CompProperties_TacticalJKFinalDodge : CompProperties
    {
        public CompProperties_TacticalJKFinalDodge()
        {
            compClass = typeof(CompTacticalJKFinalDodge);
        }
    }

    public sealed class CompTacticalJKFinalDodge : ThingComp
    {
        public override IEnumerable<StatDrawEntry> SpecialDisplayStats()
        {
            if (parent?.def?.defName != TWLK_TacticalJKFinalDodge.DefName) yield break;
            yield return new StatDrawEntry(
                StatCategoryDefOf.EquippedStatOffsets,
                TWLK_Translation.Get("TWLK_TacticalJK_FinalDodgeLabel"),
                TWLK_TacticalJKFinalDodge.Bonus.ToStringByStyle(
                    ToStringStyle.PercentZero, ToStringNumberSense.Offset),
                TWLK_Translation.Get("TWLK_TacticalJK_FinalDodgeDescription"),
                4100);
        }
    }

    public static class TWLK_TacticalJKFinalDodge
    {
        public const string DefName = "TWLK_Apparel_TacticalJK";
        public const float Bonus = 0.15f;

        public static bool IsWorn(StatRequest request)
        {
            if (!(request.Thing is Pawn pawn) || pawn.apparel == null) return false;
            foreach (Apparel apparel in pawn.apparel.WornApparel)
            {
                if (apparel?.def?.defName == DefName) return true;
            }
            return false;
        }

        // Apply only after the native melee-dodge score has become a probability.
        public static float AddFinalBonus(float probability)
        {
            return Mathf.Clamp01(probability + Bonus);
        }
    }

    [HarmonyPatch(typeof(StatWorker), nameof(StatWorker.FinalizeValue))]
    internal static class TWLK_TacticalJKFinalDodgeValue
    {
        static void Postfix(StatDef ___stat, StatRequest req, ref float val, bool applyPostProcess)
        {
            if (!applyPostProcess || ___stat != StatDefOf.MeleeDodgeChance) return;
            if (TWLK_TacticalJKFinalDodge.IsWorn(req))
                val = TWLK_TacticalJKFinalDodge.AddFinalBonus(val);
        }
    }

    [HarmonyPatch(typeof(StatWorker), nameof(StatWorker.GetExplanationFinalizePart))]
    internal static class TWLK_TacticalJKFinalDodgeExplanation
    {
        static void Postfix(StatDef ___stat, StatRequest req, ref string __result)
        {
            if (___stat != StatDefOf.MeleeDodgeChance || !TWLK_TacticalJKFinalDodge.IsWorn(req)) return;
            // Keep the native final-value line last; it already receives the finalized value.
            __result = TWLK_Translation.Get("TWLK_TacticalJK_FinalDodgeSource") + "\n\n" + __result;
        }
    }
}
