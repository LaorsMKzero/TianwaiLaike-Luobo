using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace TWLK
{
    // Eligibility is about the dead target, never the operator or all resurrection items.
    internal static class TWLK_CoreResurrectionPolicy
    {
        internal const string IneffectiveKey = "TWLK_CoreResurrectionIneffective";
        internal static bool Refuse(Pawn pawn)
        {
            return TWLK_TiantuUtility.IsTiantuPawn(pawn)
                && (TWLK_PersonalityCoreLifeUtility.IsTerminal(pawn)
                    || !TWLK_PersonalityCoreLifeUtility.HasPersonalityCore(pawn));
        }
        internal static bool InvalidSerumTarget(Thing item, Thing target)
        {
            return item?.TryGetComp<CompTargetEffect_Resurrect>() != null
                && target is Corpse corpse && Refuse(corpse.InnerPawn);
        }
        internal static void Feedback(Thing target)
        {
            Messages.Message(IneffectiveKey.Translate(), target, MessageTypeDefOf.RejectInput, historical: false);
        }
        internal static bool InvalidJob(JobDriver_Resurrect driver)
        {
            Job job = driver?.job;
            return job != null && InvalidSerumTarget(job.GetTarget(TargetIndex.B).Thing,
                job.GetTarget(TargetIndex.A).Thing);
        }

        [HarmonyPatch(typeof(ResurrectionUtility), nameof(ResurrectionUtility.TryResurrect),
            new[] { typeof(Pawn), typeof(ResurrectionParams) })]
        private static class Central
        {
            private static bool Prefix(Pawn pawn, ref bool __result)
            {
                if (!Refuse(pawn)) return true;
                __result = false;
                return false;
            }
        }
        [HarmonyPatch(typeof(CompTargetable_SingleCorpse), nameof(CompTargetable_SingleCorpse.ValidateTarget),
            new[] { typeof(LocalTargetInfo), typeof(bool) })]
        private static class SerumTarget
        {
            private static bool Prefix(CompTargetable_SingleCorpse __instance,
                LocalTargetInfo target, bool showMessages, ref bool __result)
            {
                if (!InvalidSerumTarget(__instance.parent, target.Thing)) return true;
                if (showMessages) Feedback(target.Thing);
                __result = false;
                return false;
            }
        }
        [HarmonyPatch(typeof(CompTargetEffect_Resurrect), nameof(CompTargetEffect_Resurrect.DoEffectOn),
            new[] { typeof(Pawn), typeof(Thing) })]
        private static class SerumOrder
        {
            private static bool Prefix(CompTargetEffect_Resurrect __instance, Thing target)
            {
                if (!InvalidSerumTarget(__instance.parent, target)) return true;
                Feedback(target);
                return false;
            }
        }
        [HarmonyPatch(typeof(JobDriver_Resurrect), nameof(JobDriver_Resurrect.TryMakePreToilReservations),
            new[] { typeof(bool) })]
        private static class SerumReservation
        {
            private static bool Prefix(JobDriver_Resurrect __instance, bool errorOnFailed, ref bool __result)
            {
                if (!InvalidJob(__instance)) return true;
                if (errorOnFailed) Feedback(__instance.job.GetTarget(TargetIndex.A).Thing);
                __result = false;
                return false;
            }
        }
        [HarmonyPatch(typeof(JobDriver_Resurrect), "Resurrect", new System.Type[0])]
        private static class SerumCompletion
        {
            private static bool Prefix(JobDriver_Resurrect __instance)
            {
                if (!InvalidJob(__instance)) return true;
                Feedback(__instance.job.GetTarget(TargetIndex.A).Thing);
                // Skip only this private completion before native Item.SplitOff(1).Destroy().
                // The native driver/toil finishes normally; no job, queue, carry, corpse or item edit.
                return false;
            }
        }
    }
}
