using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace TWLK.Parasitism
{
    public static class CorpseDataLinkUtility
    {
        public static DesignationDef Designation => DefDatabase<DesignationDef>.GetNamed("TWLK_ExtractDataLink");
        public static bool CanExtract(Corpse corpse, Pawn worker = null)
        {
            Pawn host = corpse?.InnerPawn;
            if (corpse == null || !corpse.Spawned || corpse.Destroyed || host?.Dead != true) return false;
            var link = DataLinkUtility.Get(host);
            if (link?.Part == null || host.health.hediffSet.PartIsMissing(link.Part)) return false;
            if (worker == null) return true;
            if (link.linkedTiantu == null && DependencyApi.Component?.Find(worker)?.lostHost == host) return false;
            return worker != link.linkedTiantu && worker.Spawned && worker.Map == corpse.Map &&
                !worker.Dead && !worker.Downed && !worker.InMentalState && worker.IsColonistPlayerControlled &&
                !worker.WorkTypeIsDisabled(WorkTypeDefOf.Doctor) &&
                worker.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation);
        }
        public static bool TryExtract(Corpse corpse, Pawn worker)
        {
            if (worker == null || !CanExtract(corpse, worker) || !worker.Position.AdjacentTo8WayOrInside(corpse.Position))
                return false;
            Pawn host = corpse.InnerPawn;
            var link = DataLinkUtility.Get(host);
            host.health.RemoveHediff(link);
            if (host.health.hediffSet.hediffs.Contains(link)) return false;
            DependencyApi.Component?.NotifyDataLinkRemoved(host, link);
            var designation = corpse.Map.designationManager.DesignationOn(corpse, Designation);
            if (designation != null) corpse.Map.designationManager.RemoveDesignation(designation);
            return true;
        }
    }

    [HarmonyPatch(typeof(Corpse), nameof(Corpse.GetGizmos))]
    public static class CorpseDataLinkGizmoPatch
    {
        public static IEnumerable<Gizmo> Postfix(IEnumerable<Gizmo> __result, Corpse __instance)
        {
            foreach (var gizmo in __result) yield return gizmo;
            if (!CorpseDataLinkUtility.CanExtract(__instance)) yield break;
            var designation = __instance.Map.designationManager.DesignationOn(__instance, CorpseDataLinkUtility.Designation);
            if (designation != null)
            {
                yield return new Command_Action
                {
                    defaultLabel = "Cancel".Translate(),
                    icon = ContentFinder<Texture2D>.Get("UI/Designators/Cancel"),
                    action = () => __instance.Map?.designationManager.RemoveDesignation(designation)
                };
                yield break;
            }
            var recipe = DefDatabase<RecipeDef>.GetNamed("TWLK_Dep_RemoveDataLink");
            yield return new Command_Action
            {
                defaultLabel = recipe.LabelCap,
                defaultDesc = recipe.description,
                icon = ContentFinder<Texture2D>.Get("UI/Designators/Deconstruct"),
                action = () =>
                {
                    if (CorpseDataLinkUtility.CanExtract(__instance) &&
                        __instance.Map.designationManager.DesignationOn(__instance, CorpseDataLinkUtility.Designation) == null)
                        __instance.Map.designationManager.AddDesignation(new Designation(__instance, CorpseDataLinkUtility.Designation));
                }
            };
        }
    }

    public sealed class WorkGiver_ExtractDataLink : WorkGiver_Scanner
    {
        public override PathEndMode PathEndMode => PathEndMode.Touch;
        public override IEnumerable<Thing> PotentialWorkThingsGlobal(Pawn pawn)
        {
            foreach (var designation in pawn.Map.designationManager.SpawnedDesignationsOfDef(CorpseDataLinkUtility.Designation))
                yield return designation.target.Thing;
        }
        public override bool HasJobOnThing(Pawn pawn, Thing t, bool forced = false) =>
            t is Corpse corpse && CorpseDataLinkUtility.CanExtract(corpse, pawn) &&
            pawn.Map.designationManager.DesignationOn(corpse, CorpseDataLinkUtility.Designation) != null &&
            !corpse.IsForbidden(pawn) && pawn.CanReserveAndReach(corpse, PathEndMode.Touch, Danger.Some);
        public override Job JobOnThing(Pawn pawn, Thing t, bool forced = false) =>
            HasJobOnThing(pawn, t, forced) ? JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("TWLK_ExtractDataLink"), t) : null;
    }

    public sealed class JobDriver_ExtractDataLink : JobDriver
    {
        private Hediff_DataLink extractionLink;
        private Corpse Corpse => job.targetA.Thing as Corpse;
        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref extractionLink, "extractionLink");
        }
        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            if (!CorpseDataLinkUtility.CanExtract(Corpse, pawn)) return false;
            var current = DataLinkUtility.Get(Corpse.InnerPawn);
            if (extractionLink != null && extractionLink != current) return false;
            extractionLink = current;
            return pawn.Reserve(Corpse, job, 1, -1, null, errorOnFailed);
        }
        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
            this.FailOn(() => !CorpseDataLinkUtility.CanExtract(Corpse, pawn) ||
                DataLinkUtility.Get(Corpse.InnerPawn) != extractionLink ||
                Corpse.Map.designationManager.DesignationOn(Corpse, CorpseDataLinkUtility.Designation) == null);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            var work = Toils_General.Wait(600, TargetIndex.A);
            work.WithProgressBarToilDelay(TargetIndex.A);
            work.handlingFacing = true;
            yield return work;
            yield return Toils_General.Do(() =>
            {
                if (!CorpseDataLinkUtility.TryExtract(Corpse, pawn)) EndJobWith(JobCondition.Incompletable);
            });
        }
    }
}
