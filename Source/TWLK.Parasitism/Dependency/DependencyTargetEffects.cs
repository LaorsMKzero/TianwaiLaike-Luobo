using System;
using HarmonyLib;
using RimWorld;
using Verse;

namespace TWLK.Parasitism
{
    public struct DependencyTargetContext
    {
        public Pawn actor, target;
        [ThreadStatic] public static DependencyTargetContext Current;
        public static bool Pair(Pawn actor, Pawn target)
        {
            var r = DependencyApi.Component?.Find(actor);
            return r?.host == target && target != null && DependencyRescue.ValidPair(r);
        }
    }
    [HarmonyPatch(typeof(StatExtension), nameof(StatExtension.GetStatValue))]
    public static class DependencyTargetStatPatch
    {
        public static void Postfix(Thing thing, StatDef stat, ref float __result)
        {
            // No scans, no stat-cache mutation, no global boost to unrelated patients.
            string name = stat.defName;
            if (name != "MedicalTendSpeed" && name != "MedicalOperationSpeed" &&
                name != "SocialImpact" &&
                name != "ConversionPower" && name != "NegotiationAbility") return;
            Pawn actor = thing as Pawn;
            if (actor == null) return;
            var context = DependencyTargetContext.Current;
            Pawn target = context.actor == actor ? context.target : actor.CurJob?.targetA.Pawn;
            if (name == "SocialImpact" && context.actor != actor) return;
            if (DependencyTargetContext.Pair(actor, target)) __result *= 2f;
        }
    }
    [HarmonyPatch(typeof(SurgeryOutcomeEffectDef), nameof(SurgeryOutcomeEffectDef.GetQuality))]
    public static class DependencyTargetSurgeryQualityPatch
    {
        public static void Postfix(Pawn surgeon, Pawn patient, ref float __result)
        { if (DependencyTargetContext.Pair(surgeon, patient)) __result *= 2f; }
    }
    [HarmonyPatch(typeof(Pawn_InteractionsTracker), nameof(Pawn_InteractionsTracker.AddInteractionThought))]
    public static class DependencyPositiveSocialPatch
    {
        public static void Prefix(Pawn pawn, Pawn otherPawn, ThoughtDef thoughtDef, out DependencyTargetContext __state)
        {
            __state = DependencyTargetContext.Current;
            var stage = thoughtDef.stages.NullOrEmpty() ? null : thoughtDef.stages[0];
            if (stage != null && (stage.baseMoodEffect > 0 || stage.baseOpinionOffset > 0) &&
                DependencyTargetContext.Pair(otherPawn, pawn))
                DependencyTargetContext.Current = new DependencyTargetContext { actor = otherPawn, target = pawn };
        }
        public static Exception Finalizer(Exception __exception, DependencyTargetContext __state)
        { DependencyTargetContext.Current = __state; return __exception; }
    }
    [HarmonyPatch(typeof(TendUtility), nameof(TendUtility.CalculateBaseTendQuality),
        new[] { typeof(Pawn), typeof(Pawn), typeof(float), typeof(float) })]
    public static class DependencyTargetTendQualityPatch
    {
        public static void Postfix(Pawn doctor, Pawn patient, ref float __result)
        { if (DependencyTargetContext.Pair(doctor, patient)) __result *= 2f; }
    }
    [HarmonyPatch(typeof(TendUtility), nameof(TendUtility.DoTend))]
    public static class DependencyTendContextPatch
    {
        public static void Prefix(Pawn doctor, Pawn patient, out DependencyTargetContext __state)
        {
            __state = DependencyTargetContext.Current;
            DependencyTargetContext.Current = new DependencyTargetContext { actor = doctor, target = patient };
        }
        public static Exception Finalizer(Exception __exception, DependencyTargetContext __state)
        { DependencyTargetContext.Current = __state; return __exception; }
    }
    [HarmonyPatch(typeof(HediffComp_TendDuration), nameof(HediffComp_TendDuration.CompTended))]
    public static class DependencyTargetTendCeilingPatch
    {
        public static void Prefix(ref float maxQuality)
        {
            var context = DependencyTargetContext.Current;
            if (DependencyTargetContext.Pair(context.actor, context.target)) maxQuality *= 2f;
        }
    }
}
