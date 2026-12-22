using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace TWLK
{
    public sealed class JobDriver_TWLK_SearchTiantuShuttle : JobDriver
    {
        private const int SearchTicks = 600;
        private Comp_TWLK_TiantuShuttleCrash Crash => job.targetA.Thing?.TryGetComp<Comp_TWLK_TiantuShuttleCrash>();

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(job.targetA, job, 1, -1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedOrNull(TargetIndex.A);
            this.FailOn(() => !pawn.IsColonistPlayerControlled || pawn.Downed);
            this.FailOn(() => Crash == null || Crash.HasRescued || Crash.StoredPawn == null);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            Toil search = Toils_General.Wait(SearchTicks);
            search.WithProgressBarToilDelay(TargetIndex.A);
            yield return search;
            yield return Toils_General.Do(delegate
            {
                if (Crash?.RescuePawnOnce(pawn) == null)
                    EndJobWith(JobCondition.Incompletable);
            });
        }
    }
}
