using System;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace TWLK
{
    // Recheck the current anatomy before every toil, including the init actions
    // which start anesthesia and finish the recipe. No persistent state or
    // resource refund is introduced: anesthesia already used remains used.
    [HarmonyPatch(typeof(JobDriver_DoBill), "MakeNewToils")]
    public static class TWLK_MedicalBillGuard
    {
        public static void Postfix(JobDriver_DoBill __instance)
        {
            Register(__instance);
        }

        internal static void Register(JobDriver_DoBill driver)
        {
            Bill_Medical bill = driver?.job?.bill as Bill_Medical;
            string ignoredPart;
            if (bill == null || !TryGetExpectedPart(bill.recipe?.defName, out ignoredPart)) return;
            // SetupToils runs again on PostLoadInit and can also rebuild an
            // existing driver. The delegate target is a per-driver marker,
            // avoiding static strong references and duplicate registration.
            foreach (Func<JobCondition> condition in driver.globalFailConditions)
            {
                GuardState state = condition?.Target as GuardState;
                if (state != null && ReferenceEquals(state.Driver, driver)) return;
            }
            driver.AddEndCondition(new GuardState(driver).Check);
        }

        private sealed class GuardState
        {
            internal readonly JobDriver_DoBill Driver;
            internal GuardState(JobDriver_DoBill driver) { Driver = driver; }
            internal JobCondition Check() { return CheckCurrentBill(Driver); }
        }

        internal static bool TryGetExpectedPart(string recipeName, out string partName)
        {
            string ignoredHediff;
            return TryGetExpectedTarget(recipeName, out partName, out ignoredHediff);
        }

        internal static bool TryGetExpectedTarget(string recipeName, out string partName, out string hediffName)
        {
            switch (recipeName)
            {
                case "InstallBionicEye":
                    partName = "TWLK_TiantuOpticalSensor";
                    hediffName = "BionicEye";
                    return true;
                case "InstallBionicEar":
                    partName = "TWLK_TiantuRabbitEarSensor";
                    hediffName = "BionicEar";
                    return true;
                case "InstallBionicLeg":
                    partName = "TWLK_TiantuLegModule";
                    hediffName = "BionicLeg";
                    return true;
                case "InstallSimpleProstheticLeg":
                    partName = "TWLK_TiantuLegModule";
                    hediffName = "SimpleProstheticLeg";
                    return true;
                default:
                    partName = null;
                    hediffName = null;
                    return false;
            }
        }

        internal static JobCondition CheckCurrentBill(JobDriver_DoBill driver)
        {
            Bill_Medical bill = driver?.job?.bill as Bill_Medical;
            string expectedPart;
            string expectedHediff;
            if (bill == null || !TryGetExpectedTarget(bill.recipe?.defName, out expectedPart, out expectedHediff))
                return JobCondition.Ongoing;

            Thing target = driver.job.GetTarget(TargetIndex.A).Thing;
            Thing owner = bill.billStack?.billGiver as Thing;
            Pawn ownerPawn = owner as Pawn ?? (owner as Corpse)?.InnerPawn;
            Pawn targetPawn = target as Pawn ?? (target as Corpse)?.InnerPawn;
            bool ownerIsTiantu = TWLK_TiantuUtility.IsTiantuPawn(ownerPawn);
            bool targetIsTiantu = TWLK_TiantuUtility.IsTiantuPawn(targetPawn);

            // Normal Human operations are out of scope unless one end of the job
            // is Tiantu. This keeps the guard from changing Human-only surgery.
            if (!ownerIsTiantu && !targetIsTiantu) return JobCondition.Ongoing;

            try
            {
                // v3: an owner/target mismatch on either Tiantu end means the
                // job was retargeted or loaded inconsistent. v2 used owner
                // authority and let a Human-owned bill targeting a Tiantu pass
                // unchecked; cancel it before the next toil instead. This does
                // not filter normal Human bills (both ends Human returned above).
                if (owner == null || !ReferenceEquals(owner, target) || ownerPawn == null)
                    return JobCondition.Incompletable;

                // The recipe's worker and added Hediff must still be the exact
                // native installation this guard was written for. A third-party
                // or corrupted redirect (for example a Brain Hediff) is a wrong
                // anatomical mapping and must not consume resources here.
                if (!(bill.recipe.Worker is Recipe_InstallArtificialBodyPart) ||
                    bill.recipe.addsHediff?.defName != expectedHediff)
                    return JobCondition.Incompletable;

                // A stale part reference or detached bill must not turn into a
                // whole-body installation or consume the hauled implant.
                BodyPartRecord part = bill.Part;
                if (bill.deleted || ownerPawn.Dead || !bill.recipe.targetsBodyPart || part == null ||
                    part.def?.defName != expectedPart ||
                    !ownerPawn.RaceProps.body.AllParts.Contains(part))
                    return JobCondition.Incompletable;

                // Preserve native duplicate, ancestor AddedPart, parent-missing,
                // and unique-ingredient rules rather than duplicating them.
                return bill.CompletableEver ? JobCondition.Ongoing : JobCondition.Incompletable;
            }
            catch (Exception ex)
            {
                // Only a scoped Tiantu bill reaches this branch. A failed
                // eligibility query must not allow the next consuming toil.
                Log.Warning("[TWLK] Medical bill eligibility query failed; cancelling " +
                    bill.recipe.defName + " before the next toil: " + ex);
                return JobCondition.Incompletable;
            }
        }
    }
}
