using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace TWLK.Parasitism
{
    public static class DataLinkSurgery
    {
        public static bool IsRemoval(RecipeDef recipe) =>
            recipe?.removesHediff?.defName == DataLinkUtility.LinkDef;

        public static bool Blocked(Pawn surgeon, Pawn patient, RecipeDef recipe)
        {
            if (recipe?.defName == Recipe_StabilizePersonalityCore.DefName) return surgeon == patient;
            if (surgeon == null || patient == null || !IsRemoval(recipe)) return false;
            var record = DependencyApi.Component?.ForHost(patient);
            return record != null && record.Bound && record.tiantu == surgeon;
        }

        public static bool Blocked(Pawn surgeon, Bill bill) =>
            bill is Bill_Medical medical &&
            Blocked(surgeon, medical.GiverPawn, medical.recipe);
    }

    [HarmonyPatch(typeof(Bill_Medical), nameof(Bill_Medical.PawnAllowedToStartAnew))]
    public static class DataLinkSurgeryAssignmentPatch
    {
        public static void Postfix(Bill_Medical __instance, Pawn pawn, ref bool __result)
        {
            if (__result && DataLinkSurgery.Blocked(pawn, __instance)) __result = false;
        }
    }

    [HarmonyPatch(typeof(JobDriver_DoBill), nameof(JobDriver_DoBill.TryMakePreToilReservations))]
    public static class DataLinkSurgeryReservationPatch
    {
        public static bool Prefix(JobDriver_DoBill __instance, ref bool __result)
        {
            if (!DataLinkSurgery.Blocked(__instance.pawn, __instance.job?.bill)) return true;
            __result = false;
            return false;
        }
    }

    [HarmonyPatch(typeof(JobDriver_DoBill), "MakeNewToils")]
    public static class DataLinkSurgeryContinuationPatch
    {
        public static void Prefix(JobDriver_DoBill __instance)
        {
            // Rebuilt on load as well. Check only this operation, including a bond created mid-job.
            if (DataLinkSurgery.IsRemoval(__instance.job?.bill?.recipe) ||
                __instance.job?.bill?.recipe?.defName == Recipe_StabilizePersonalityCore.DefName)
                __instance.FailOn(() => DataLinkSurgery.Blocked(__instance.pawn, __instance.job?.bill));
        }
    }

    [HarmonyPatch(typeof(Bill_Medical), nameof(Bill_Medical.Notify_IterationCompleted))]
    public static class DataLinkSurgeryCompletionPatch
    {
        public static bool Prefix(Bill_Medical __instance, Pawn billDoer) =>
            !DataLinkSurgery.Blocked(billDoer, __instance);
    }

    [HarmonyPatch(typeof(Recipe_RemoveHediff), nameof(Recipe_RemoveHediff.ApplyOnPawn))]
    public static class DataLinkSurgeryExecutionPatch
    {
        public static bool Prefix(Pawn pawn, Pawn billDoer, RecipeDef ___recipe) =>
            !DataLinkSurgery.Blocked(billDoer, pawn, ___recipe);
    }
}
