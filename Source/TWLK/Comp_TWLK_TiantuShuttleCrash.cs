using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;

namespace TWLK
{
    public sealed class CompProperties_TWLK_TiantuShuttleCrash : CompProperties
    {
        public CompProperties_TWLK_TiantuShuttleCrash() { compClass = typeof(Comp_TWLK_TiantuShuttleCrash); }
    }

    public sealed class Comp_TWLK_TiantuShuttleCrash : ThingComp, IThingHolder
    {
        private ThingOwner<Pawn> occupant;
        private bool rescued;
        public bool HasRescued => rescued;
        public Pawn StoredPawn => occupant == null || occupant.Count == 0 ? null : occupant[0];
        public override void Initialize(CompProperties props)
        {
            base.Initialize(props);
            occupant = new ThingOwner<Pawn>(this, oneStackOnly: true);
        }
        public ThingOwner GetDirectlyHeldThings() => occupant;
        public void GetChildHolders(List<IThingHolder> outChildren) =>
            ThingOwnerUtility.AppendThingHoldersFromThings(outChildren, occupant);

        public bool StorePawn(Pawn pawn) => pawn != null && !rescued && StoredPawn == null &&
            occupant.TryAdd(pawn, canMergeWithExistingStacks: false);

        public Pawn RescuePawnOnce(Pawn rescuer)
        {
            if (!parent.Spawned || rescuer == null || !rescuer.IsColonistPlayerControlled ||
                rescuer.Downed || rescuer.Map != parent.Map ||
                !rescuer.CanReachImmediate(parent, PathEndMode.Touch)) return null;
            return ReleaseOccupant(parent.Map, parent.Position, requireSpawnedParent: true);
        }

        private Pawn ReleaseOccupant(Map map, IntVec3 position, bool requireSpawnedParent)
        {
            if (rescued || StoredPawn == null || map == null ||
                (requireSpawnedParent && !parent.Spawned)) return null;
            Pawn pawn = StoredPawn;
            var component = Current.Game?.GetComponent<TWLK_GameComponent>();
            if (component == null || component.tiantu != pawn) return null;
            try
            {
                occupant.TryDrop(pawn, position, map, ThingPlaceMode.Near, out Pawn released,
                    nearPlaceValidator: cell => cell.Standable(map) &&
                        (!parent.Spawned || !parent.OccupiedRect().Contains(cell)));
            }
            catch (Exception exception)
            {
                Log.Error("[TWLK] Failed to release shuttle occupant: " + exception);
                // Spawn/holder callbacks can throw after removing the pawn from
                // this owner. Inspect the committed ownership below, not just
                // TryDrop's return value, before deciding whether to retry.
            }

            if (occupant.Contains(pawn)) return null;
            if (!pawn.Spawned && pawn.ParentHolder == null && !pawn.IsWorldPawn() &&
                !pawn.Dead && !pawn.Destroyed)
            {
                try
                {
                    occupant.TryAdd(pawn, canMergeWithExistingStacks: false);
                }
                catch (Exception exception)
                {
                    Log.Error("[TWLK] Failed to restore unspawned shuttle occupant: " + exception);
                }
                // TryAdd's notification may also throw after committing the
                // add. A restored occupant must remain searchable next time.
                if (occupant.Contains(pawn)) return null;
                if (!pawn.Spawned && pawn.ParentHolder == null && !pawn.IsWorldPawn() &&
                    !pawn.Dead && !pawn.Destroyed)
                {
                    // Keep an otherwise ownerless pawn deep-saved even when
                    // both placement and restoring the original owner failed.
                    Find.WorldPawns.PassToWorld(pawn, PawnDiscardDecideMode.KeepForever);
                }
            }

            return CompleteRelease(pawn, component);
        }

        private Pawn CompleteRelease(Pawn pawn, TWLK_GameComponent component)
        {
            rescued = true;
            try
            {
                // The component persists recovery intent before doing work,
                // and retries it even if a later callback throws. A foreign
                // holder may have taken the pawn: queue, but never reclaim it.
                if (!pawn.Dead && !pawn.Destroyed) component.BeginRescuedTiantuDecision(pawn);
            }
            catch (Exception exception)
            {
                Log.Error("[TWLK] Released shuttle occupant but could not open join letter: " + exception);
            }
            return pawn;
        }

        private bool CanSearch(Pawn pawn) => parent.Spawned && !rescued && StoredPawn != null &&
            pawn != null && pawn.IsColonistPlayerControlled && !pawn.Downed &&
            pawn.CanReserveAndReach(parent, PathEndMode.Touch, Danger.Deadly);

        private void OrderSearch(Pawn pawn) => pawn.jobs.TryTakeOrderedJob(
            JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("TWLK_SearchTiantuShuttle"), parent));

        public override IEnumerable<FloatMenuOption> CompFloatMenuOptions(Pawn pawn)
        {
            foreach (var option in base.CompFloatMenuOptions(pawn)) yield return option;
            if (rescued || StoredPawn == null || !pawn.IsColonistPlayerControlled) yield break;
            string label = TWLK_Translation.Get("TWLK_SearchShuttle");
            yield return CanSearch(pawn) ? new FloatMenuOption(label, () => OrderSearch(pawn)) :
                new FloatMenuOption(label + " (" + "NoPath".Translate() + ")", null);
        }

        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            foreach (var gizmo in base.CompGetGizmosExtra()) yield return gizmo;
            if (!parent.Spawned || rescued || StoredPawn == null) yield break;
            yield return new Command_Action
            {
                defaultLabel = TWLK_Translation.Get("TWLK_SearchShuttle"),
                defaultDesc = TWLK_Translation.Get("TWLK_SearchShuttleDesc"),
                icon = TexCommand.HoldOpen,
                action = () =>
                {
                    var options = parent.Map.mapPawns.FreeColonistsSpawned.Where(CanSearch)
                        .Select(p => new FloatMenuOption(p.LabelShortCap, () => OrderSearch(p))).ToList();
                    if (options.Count == 0) options.Add(new FloatMenuOption("NoPath".Translate(), null));
                    Find.WindowStack.Add(new FloatMenu(options));
                }
            };
        }

        public override string CompInspectStringExtra() => TWLK_Translation.Get(
            rescued ? "TWLK_ShuttleEmpty" : "TWLK_ShuttleSealed");

        public override void PostDestroy(DestroyMode mode, Map previousMap)
        {
            base.PostDestroy(mode, previousMap);
            if (StoredPawn == null) return;
            Pawn pawn = StoredPawn;
            var component = Current.Game?.GetComponent<TWLK_GameComponent>();
            if (component?.tiantu == pawn)
            {
                // PostDestroy runs after the wreck leaves the map, so allow the
                // final rescue attempt to drop the occupant without a spawned parent.
                if (ReleaseOccupant(previousMap, parent.Position, requireSpawnedParent: false) != null ||
                    pawn.Spawned) return;
                // A callback may transfer the passenger while this wreck is
                // being destroyed. Only relinquish our own surviving occupant.
                if (!occupant.Contains(pawn))
                {
                    CompleteRelease(pawn, component);
                    return;
                }
                try
                {
                    occupant.Remove(pawn);
                }
                catch (Exception exception)
                {
                    Log.Error("[TWLK] Shuttle occupant removal notification failed during destruction: " + exception);
                }
                if (occupant.Contains(pawn)) return;
                rescued = true;
                if (!pawn.Spawned && pawn.ParentHolder == null && !pawn.IsWorldPawn() &&
                    !pawn.Dead && !pawn.Destroyed)
                    Find.WorldPawns.PassToWorld(pawn, PawnDiscardDecideMode.KeepForever);
                CompleteRelease(pawn, component);
            }
            else occupant.ClearAndDestroyContents();
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Deep.Look(ref occupant, "TWLK_occupant", this);
            Scribe_Values.Look(ref rescued, "TWLK_rescued", false);
            if (Scribe.mode == LoadSaveMode.PostLoadInit && occupant == null)
                occupant = new ThingOwner<Pawn>(this, oneStackOnly: true);
        }
    }
}
