using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace TWLK.Parasitism
{
    public sealed class JobDriver_Dependency : JobDriver
    {
        private Pawn Other => job.targetA.Pawn;
        private DependencyComponent Component => DependencyApi.Component;
        public override bool TryMakePreToilReservations(bool errorOnFailed) => false;
        protected override IEnumerable<Toil> MakeNewToils()
        {
            // All three historical interactions are retired. Keep the old toil layout
            // so a saved driver can deserialize its current toil index safely.
            this.FailOn(() => true);
            this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
            this.FailOn(() => Other == null || Other.Dead || pawn.Dead || Other.InMentalState ||
                pawn.InMentalState || pawn.Faction != Faction.OfPlayer || Other.Faction != Faction.OfPlayer ||
                (job.def.defName != "TWLK_Dep_EstablishJob" &&
                    (!DependencyRules.EligibleSupportParticipant(pawn) || !DependencyRules.EligibleSupportParticipant(Other))) ||
                Component == null);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            Toil wait = Toils_General.Wait(job.def.defName == "TWLK_Dep_EstablishJob" ? 1200 : 600, TargetIndex.A);
            wait.FailOnCannotTouch(TargetIndex.A, PathEndMode.Touch);
            wait.WithProgressBarToilDelay(TargetIndex.A);
            yield return wait;
            yield return Toils_General.Do(() => {
                bool result;
                if (job.def.defName == "TWLK_Dep_EstablishJob") result = Component.Establish(pawn, Other);
                else if (job.def.defName == "TWLK_Dep_ComfortJob") result = Component.ForHost(pawn)?.tiantu == Other && Component.Comfort(pawn);
                else result = Component.Find(pawn)?.host == Other && Component.Lucidity(pawn);
                if (!result)
                {
                    Messages.Message("TWLK_Dep_InteractionFailed".Translate(), pawn, MessageTypeDefOf.RejectInput, false);
                    EndJobWith(JobCondition.Incompletable);
                }
            });
        }
    }

    public sealed class Dialog_Dependency : Window
    {
        public override Vector2 InitialSize => new Vector2(820, Mathf.Min(840, UI.screenHeight - 40));
        public Dialog_Dependency(Pawn pawn)
        {
            doCloseX = true;
        }
        public override void DoWindowContents(Rect inRect)
        {
            // Kept as a compatibility shell; the dossier and all of its actions are retired.
            Close();
        }
    }
}
