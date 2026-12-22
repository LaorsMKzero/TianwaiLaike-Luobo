using System.Collections.Generic;
using System.Globalization;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace TWLK
{
    public sealed class CompProperties_ApparelFinalDodgeBonus : CompProperties
    {
        public float bonus = 0.5f;
        public CompProperties_ApparelFinalDodgeBonus()
        {
            compClass = typeof(CompApparelFinalDodgeBonus);
        }
    }

    public sealed class CompApparelFinalDodgeBonus : ThingComp
    {
        public const string SuitDefName = "TWLK_Apparel_StealthTacticalSuit";
        public float Bonus
        {
            get
            {
                if (parent?.def?.defName != SuitDefName) return 0f;
                float value = ((CompProperties_ApparelFinalDodgeBonus)props).bonus;
                return float.IsNaN(value) || float.IsInfinity(value) ? 0f : Mathf.Clamp01(value);
            }
        }

        public override IEnumerable<StatDrawEntry> SpecialDisplayStats()
        {
            if (Bonus <= 0f) yield break;
            yield return new StatDrawEntry(StatCategoryDefOf.EquippedStatOffsets,
                TWLK_Translation.Get("TWLK_StealthSuit_DodgeBonusLabel"),
                Bonus.ToStringByStyle(ToStringStyle.PercentZero, ToStringNumberSense.Offset),
                TWLK_Translation.Format("TWLK_StealthSuit_DodgeBonusDescription",
                    (Bonus * 100f).ToString("0.##", CultureInfo.InvariantCulture)), 4100);
        }

        internal static CompApparelFinalDodgeBonus WornBonus(StatRequest req)
        {
            if (!(req.Thing is Pawn pawn) || pawn.apparel == null) return null;
            foreach (Apparel apparel in pawn.apparel.WornApparel)
            {
                if (apparel.def.defName != SuitDefName) continue;
                var comp = apparel.TryGetComp<CompApparelFinalDodgeBonus>();
                if (comp != null && comp.Bonus > 0f) return comp;
            }
            return null;
        }

        // Kept pure so CPU-only verification can test boundary arithmetic directly.
        internal static float AddFinalBonus(float original, float bonus) =>
            Mathf.Clamp01(original + bonus);
    }

    [HarmonyPatch(typeof(StatWorker), nameof(StatWorker.FinalizeValue))]
    internal static class TWLK_ApparelFinalDodgeValue
    {
        static void Postfix(StatDef ___stat, StatRequest req, ref float val, bool applyPostProcess)
        {
            if (!applyPostProcess || ___stat != StatDefOf.MeleeDodgeChance) return;
            var comp = CompApparelFinalDodgeBonus.WornBonus(req);
            if (comp != null) val = CompApparelFinalDodgeBonus.AddFinalBonus(val, comp.Bonus);
        }
    }

    [HarmonyPatch(typeof(StatWorker), nameof(StatWorker.GetExplanationFinalizePart))]
    internal static class TWLK_ApparelFinalDodgeExplanation
    {
        static void Postfix(StatDef ___stat, StatRequest req, ref string __result)
        {
            if (___stat != StatDefOf.MeleeDodgeChance) return;
            var comp = CompApparelFinalDodgeBonus.WornBonus(req);
            if (comp == null) return;
            string source = TWLK_Translation.Format("TWLK_StealthSuit_DodgeBonusSource",
                comp.parent.LabelCap.ToString(),
                comp.Bonus.ToStringByStyle(ToStringStyle.PercentZero, ToStringNumberSense.Offset));
            // Prepend the source so the original final-value line remains last.
            __result = source + "\n\n" + __result;
        }
    }
}
