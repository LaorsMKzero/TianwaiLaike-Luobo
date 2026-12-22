using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace TWLK
{
    // This policy blocks biological transfer operations, not shared colour/personality
    // GeneDefs used by the existing species generation and appearance paths.
    public static class TWLK_FixedSpeciesGeneOperations
    {
        public const string RejectionKey = "TWLK_FixedSpeciesGeneOperationRejected";

        public static bool BlocksRecipient(Pawn pawn)
        {
            return TWLK_FixedSpeciesGenes.IsTiantu(pawn);
        }

        public static bool IsProtectedPayload(IEnumerable<GeneDef> genes)
        {
            return genes != null && genes.Any(TWLK_FixedSpeciesGenes.IsOwnedGene);
        }

        public static bool BlocksImplant(Pawn pawn, Xenogerm xenogerm)
        {
            return IsProtectedPayload(xenogerm?.GeneSet?.GenesListForReading)
                || (BlocksRecipient(pawn) && !TWLK_SharedPersonalGenePolicy.Allows(pawn, xenogerm?.GeneSet?.GenesListForReading));
        }

        public static bool BlocksTransfer(Pawn donor, Pawn recipient)
        {
            return BlocksRecipient(donor) || BlocksRecipient(recipient)
                || IsProtectedPayload(donor?.genes?.Xenogenes?.Select(g => g.def));
        }

        public static bool BlocksExtraction(Pawn pawn)
        {
            return BlocksRecipient(pawn)
                || IsProtectedPayload(pawn?.genes?.GenesListForReading?.Select(g => g.def));
        }

        public static bool BlocksBill(Bill bill)
        {
            return bill is Bill_Medical medical && bill.recipe?.Worker is Recipe_ImplantXenogerm
                && BlocksImplant(GiverPawn(medical), bill.xenogerm);
        }

        internal static Pawn GiverPawn(Bill_Medical bill)
        {
            object giver = bill?.billStack?.billGiver;
            return giver is Corpse corpse ? corpse.InnerPawn : giver as Pawn;
        }

        public static void Reject(Pawn pawn)
        {
            Messages.Message(RejectionKey.Translate(), pawn, MessageTypeDefOf.RejectInput, false);
        }

        internal static void GuardRecipeToil(Toil toil)
        {
            // The guard precedes CalculateIngredients, initial anaesthetic consumption,
            // and the final ConsumeIngredients. ApplyOnPawn alone is too late.
            Action original = toil.initAction;
            toil.initAction = delegate
            {
                if (BlocksBill(toil.actor?.CurJob?.bill))
                {
                    Reject(GiverPawn(toil.actor.CurJob.bill as Bill_Medical));
                    toil.actor.jobs.EndCurrentJob(JobCondition.Incompletable);
                    return;
                }
                original?.Invoke();
            };
            toil.AddEndCondition(() => BlocksBill(toil.actor?.CurJob?.bill)
                ? JobCondition.Incompletable : JobCondition.Ongoing);
        }
    }

    [HarmonyPatch(typeof(Recipe_ImplantXenogerm), nameof(Recipe_ImplantXenogerm.AvailableOnNow))]
    internal static class TWLK_FixedSpeciesImplantRecipeAvailability
    {
        static void Postfix(Thing thing, ref bool __result)
        {
            // Native availability only asks whether any visible xenogerm exists.
            // Require at least one pack that this actual recipient may implant, so
            // qualification matches the bill, menu, click and effect guards for
            // Tiantu and foreign races alike instead of offering an operation every
            // later path rejects.
            Pawn pawn = thing as Pawn;
            if (!__result || pawn == null) return;
            __result = pawn.Map != null && pawn.Map.listerThings.ThingsOfDef(ThingDefOf.Xenogerm)
                .OfType<Xenogerm>().Any(x => !x.IsForbidden(pawn) && !x.Position.Fogged(pawn.Map) &&
                    !TWLK_FixedSpeciesGeneOperations.BlocksImplant(pawn, x));
        }
    }

    [HarmonyPatch(typeof(Recipe_ImplantXenogerm), nameof(Recipe_ImplantXenogerm.ApplyOnPawn))]
    internal static class TWLK_FixedSpeciesImplantRecipeEffect
    {
        static bool Prefix(Pawn pawn, Bill bill)
        {
            if (!TWLK_FixedSpeciesGeneOperations.BlocksImplant(pawn, bill?.xenogerm)) return true;
            TWLK_FixedSpeciesGeneOperations.Reject(pawn);
            return false;
        }
    }

    [HarmonyPatch(typeof(Bill_Medical), nameof(Bill_Medical.ShouldDoNow))]
    internal static class TWLK_FixedSpeciesImplantBillEligibility
    {
        static bool Prefix(Bill_Medical __instance, ref bool __result)
        {
            if (!TWLK_FixedSpeciesGeneOperations.BlocksBill(__instance)) return true;
            __result = false;
            return false;
        }
    }

    [HarmonyPatch(typeof(Bill_Medical), nameof(Bill_Medical.PawnAllowedToStartAnew))]
    internal static class TWLK_FixedSpeciesImplantBillStart
    {
        static bool Prefix(Bill_Medical __instance, ref bool __result)
        {
            if (!TWLK_FixedSpeciesGeneOperations.BlocksBill(__instance)) return true;
            __result = false;
            return false;
        }
    }

    [HarmonyPatch(typeof(Toils_Recipe), nameof(Toils_Recipe.DoRecipeWork))]
    internal static class TWLK_FixedSpeciesImplantWorkGuard
    {
        static void Postfix(Toil __result) => TWLK_FixedSpeciesGeneOperations.GuardRecipeToil(__result);
    }

    [HarmonyPatch(typeof(Toils_Recipe), nameof(Toils_Recipe.FinishRecipeAndStartStoringProduct))]
    internal static class TWLK_FixedSpeciesImplantConsumptionGuard
    {
        static void Postfix(Toil __result) => TWLK_FixedSpeciesGeneOperations.GuardRecipeToil(__result);
    }

    [HarmonyPatch(typeof(Xenogerm), nameof(Xenogerm.SetTargetPawn))]
    internal static class TWLK_FixedSpeciesImplantSelection
    {
        static bool Prefix(Xenogerm __instance, Pawn newTarget)
        {
            if (TWLK_FixedSpeciesGeneOperations.BlocksImplant(newTarget, __instance))
            {
                TWLK_FixedSpeciesGeneOperations.Reject(newTarget);
                return false;
            }
            if (!TWLK_FixedSpeciesGenes.IsTiantu(newTarget)) return true;
            TWLK_SharedPersonalGenePolicy.SelectTarget(__instance, newTarget);
            return false;
        }
    }

    [HarmonyPatch(typeof(Xenogerm), nameof(Xenogerm.ValidateTarget))]
    internal static class TWLK_FixedSpeciesImplantTarget
    {
        static bool Prefix(Xenogerm __instance, LocalTargetInfo target, bool showMessages, ref bool __result)
        {
            if (!TWLK_FixedSpeciesGeneOperations.BlocksImplant(target.Pawn, __instance)) return true;
            if (showMessages) TWLK_FixedSpeciesGeneOperations.Reject(target.Pawn);
            __result = false;
            return false;
        }
    }

    [HarmonyPatch(typeof(Xenogerm), nameof(Xenogerm.GetFloatMenuOptions))]
    internal static class TWLK_FixedSpeciesImplantMenu
    {
        static void Postfix(Xenogerm __instance, Pawn selPawn, ref IEnumerable<FloatMenuOption> __result)
        {
            if (ModsConfig.BiotechActive && selPawn?.genes != null &&
                TWLK_FixedSpeciesGeneOperations.BlocksImplant(selPawn, __instance))
                __result = ReplaceNativeImplantOption(__result, __instance, selPawn);
        }

        // Identify the native implantation callback itself. Other mods may add,
        // reorder or append options; no option is selected merely by its position.
        private static IEnumerable<FloatMenuOption> ReplaceNativeImplantOption(
            IEnumerable<FloatMenuOption> options, Xenogerm xenogerm, Pawn pawn)
        {
            bool found = false;
            string label = "OrderImplantationIntoPawn".Translate(pawn.Named("PAWN")) + " (" + xenogerm.xenotypeName + ")";
            foreach (FloatMenuOption option in options)
            {
                if (option.Label == label && IsNativeCallback(option.action, xenogerm, pawn))
                {
                    found = true;
                    yield return new FloatMenuOption(TWLK_FixedSpeciesGeneOperations.RejectionKey.Translate(), null);
                }
                else yield return option;
            }
            // A replaced native iterator or a later game version must not lose
            // unrelated choices. SetTargetPawn remains the decisive click guard.
            if (!found)
                yield return new FloatMenuOption(TWLK_FixedSpeciesGeneOperations.RejectionKey.Translate(), null);
        }

        private static bool IsNativeCallback(Action action, Xenogerm xenogerm, Pawn pawn)
        {
            Type owner = action?.Method.DeclaringType;
            if (owner == null || owner.Assembly != typeof(Xenogerm).Assembly ||
                !owner.FullName.StartsWith(typeof(Xenogerm).FullName + "+", StringComparison.Ordinal) || action.Target == null) return false;
            bool holdsXenogerm = false, holdsPawn = false;
            foreach (FieldInfo field in action.Target.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                if (field.IsStatic) continue;
                object value = field.GetValue(action.Target);
                if (ReferenceEquals(value, xenogerm)) holdsXenogerm = true;
                if (ReferenceEquals(value, pawn)) holdsPawn = true;
            }
            return holdsXenogerm && holdsPawn;
        }
    }

    [HarmonyPatch(typeof(GeneUtility), nameof(GeneUtility.ImplantXenogermItem))]
    internal static class TWLK_FixedSpeciesImplantDirect
    {
        static bool Prefix(Pawn pawn, Xenogerm xenogerm)
        {
            if (TWLK_FixedSpeciesGeneOperations.BlocksImplant(pawn, xenogerm))
            {
                TWLK_FixedSpeciesGeneOperations.Reject(pawn);
                return false;
            }
            if (!TWLK_FixedSpeciesGenes.IsTiantu(pawn)) return true;
            if (ModLister.CheckBiotech("personal-expression implantation"))
                TWLK_SharedPersonalGenePolicy.Implant(pawn, xenogerm);
            return false;
        }
    }

    [HarmonyPatch(typeof(Building_GeneExtractor), nameof(Building_GeneExtractor.CanAcceptPawn))]
    internal static class TWLK_FixedSpeciesExtractorEligibility
    {
        static bool Prefix(Pawn pawn, ref AcceptanceReport __result)
        {
            if (!TWLK_FixedSpeciesGeneOperations.BlocksExtraction(pawn)) return true;
            __result = TWLK_FixedSpeciesGeneOperations.RejectionKey.Translate().ToString();
            return false;
        }
    }

    [HarmonyPatch(typeof(Building_GeneExtractor), "Finish")]
    internal static class TWLK_FixedSpeciesExtractorLoadedJob
    {
        static bool Prefix(Building_GeneExtractor __instance)
        {
            Pawn contained = AccessTools.Property(typeof(Building_GeneExtractor), "ContainedPawn").GetValue(__instance) as Pawn;
            if (!TWLK_FixedSpeciesGeneOperations.BlocksExtraction(contained)) return true;
            // Old saves may already contain a protected pawn. Eject safely before
            // creating a pack or applying extraction shock; do not destroy the pawn.
            AccessTools.Method(typeof(Building_GeneExtractor), "Cancel").Invoke(__instance, null);
            TWLK_FixedSpeciesGeneOperations.Reject(contained);
            return false;
        }
    }

    [HarmonyPatch(typeof(GeneUtility), nameof(GeneUtility.ExtractXenogerm))]
    internal static class TWLK_FixedSpeciesExtractionDirect
    {
        static bool Prefix(Pawn pawn) => !TWLK_FixedSpeciesGeneOperations.BlocksExtraction(pawn);
    }

    [HarmonyPatch(typeof(GeneUtility), nameof(GeneUtility.ReimplantXenogerm))]
    internal static class TWLK_FixedSpeciesTransferDirect
    {
        static bool Prefix(Pawn caster, Pawn recipient)
        {
            if (!TWLK_FixedSpeciesGeneOperations.BlocksTransfer(caster, recipient)) return true;
            TWLK_FixedSpeciesGeneOperations.Reject(recipient);
            return false;
        }
    }

    [HarmonyPatch(typeof(CompAbilityEffect_ReimplantXenogerm), nameof(CompAbilityEffect_ReimplantXenogerm.Valid))]
    internal static class TWLK_FixedSpeciesTransferAbilityTarget
    {
        static bool Prefix(CompAbilityEffect_ReimplantXenogerm __instance, LocalTargetInfo target, bool throwMessages, ref bool __result)
        {
            if (!TWLK_FixedSpeciesGeneOperations.BlocksTransfer(__instance.parent.pawn, target.Pawn)) return true;
            if (throwMessages) TWLK_FixedSpeciesGeneOperations.Reject(target.Pawn);
            __result = false;
            return false;
        }
    }

    [HarmonyPatch(typeof(CompAbilityEffect_ReimplantXenogerm), nameof(CompAbilityEffect_ReimplantXenogerm.Apply))]
    internal static class TWLK_FixedSpeciesTransferAbilityEffect
    {
        static bool Prefix(CompAbilityEffect_ReimplantXenogerm __instance, LocalTargetInfo target)
            => !TWLK_FixedSpeciesGeneOperations.BlocksTransfer(__instance.parent.pawn, target.Pawn);
    }

    [HarmonyPatch(typeof(Ability), nameof(Ability.Activate), new[] { typeof(LocalTargetInfo), typeof(LocalTargetInfo) })]
    internal static class TWLK_FixedSpeciesTransferAbilityConsumption
    {
        static bool Prefix(Ability __instance, LocalTargetInfo target, ref bool __result)
        {
            if (!__instance.EffectComps.Any(c => c is CompAbilityEffect_ReimplantXenogerm)
                || !TWLK_FixedSpeciesGeneOperations.BlocksTransfer(__instance.pawn, target.Pawn)) return true;
            // Ability.Activate invokes PreActivate (charges/cooldowns) before Apply.
            TWLK_FixedSpeciesGeneOperations.Reject(target.Pawn);
            __result = false;
            return false;
        }
    }

    [HarmonyPatch(typeof(GeneUtility), nameof(GeneUtility.GiveReimplantJob))]
    internal static class TWLK_FixedSpeciesTransferOrder
    {
        static bool Prefix(Pawn pawn, Pawn targPawn)
        {
            if (!TWLK_FixedSpeciesGeneOperations.BlocksTransfer(targPawn, pawn)) return true;
            TWLK_FixedSpeciesGeneOperations.Reject(pawn);
            return false;
        }
    }

    [HarmonyPatch(typeof(JobDriver_AbsorbXenogerm), "MakeNewToils")]
    internal static class TWLK_FixedSpeciesTransferLoadedJob
    {
        static IEnumerable<Toil> Postfix(IEnumerable<Toil> __result, JobDriver_AbsorbXenogerm __instance)
        {
            foreach (Toil toil in __result)
            {
                Action original = toil.initAction;
                toil.initAction = delegate
                {
                    if (TWLK_FixedSpeciesGeneOperations.BlocksTransfer(__instance.Target, __instance.pawn))
                    {
                        TWLK_FixedSpeciesGeneOperations.Reject(__instance.pawn);
                        __instance.pawn.jobs.EndCurrentJob(JobCondition.Incompletable);
                        return;
                    }
                    original?.Invoke();
                };
                toil.AddEndCondition(() => TWLK_FixedSpeciesGeneOperations.BlocksTransfer(__instance.Target, __instance.pawn)
                    ? JobCondition.Incompletable : JobCondition.Ongoing);
                yield return toil;
            }
        }
    }
}
