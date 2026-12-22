using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;

namespace TWLK
{
    public sealed class IncidentWorker_TiantuDropPodArrival : IncidentWorker
    {
        private enum RoofTier { Open, Thin, Thick }

        protected override bool CanFireNowSub(IncidentParms parms)
        {
            Map map = parms.target as Map;
            return map != null && map.IsPlayerHome &&
                !(Current.Game?.GetComponent<TWLK_GameComponent>()?.HasTiantuArrivalHistory ?? false);
        }

        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            Map map = parms.target as Map;
            var component = Current.Game?.GetComponent<TWLK_GameComponent>();
            if (map == null || !map.IsPlayerHome || component == null || component.HasTiantuArrivalHistory)
                return false;
            var pawnKind = DefDatabase<PawnKindDef>.GetNamedSilentFail("TWLK_Tiantu");
            var wreckDef = DefDatabase<ThingDef>.GetNamedSilentFail("TWLK_TiantuCrashedShuttle");
            var incomingDef = DefDatabase<ThingDef>.GetNamedSilentFail("TWLK_TiantuShuttleIncoming");
            if (pawnKind == null || wreckDef == null || incomingDef == null) return false;

            Pawn pawn = null;
            Thing wreck = null;
            Skyfaller incoming = null;
            try
            {
                if (!TryFindCrashCell(map, wreckDef, out IntVec3 crashCell)) return false;
                pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(pawnKind, forceGenerateNewPawn: true));
                TWLK_TiantuProfiles.InitializeNewPawn(pawn);
                EquipArrivalLoadout(pawn);
                pawn.SetFaction(null);
                wreck = ThingMaker.MakeThing(wreckDef);
                var crash = wreck.TryGetComp<Comp_TWLK_TiantuShuttleCrash>();
                if (crash == null || !crash.StorePawn(pawn)) throw new InvalidOperationException("Missing shuttle occupant container");
                incoming = SkyfallerMaker.MakeSkyfaller(incomingDef, wreck);
                incoming.impactLetter = LetterMaker.MakeLetter(
                    TWLK_Translation.Get("TWLK_ShuttleCrashTitle"),
                    TWLK_Translation.Get("TWLK_ShuttleCrashText"), LetterDefOf.NeutralEvent, new LookTargets(wreck));
                GenSpawn.Spawn(incoming, crashCell, map);
                if (!component.RegisterTiantuCrashed(pawn, wreck)) throw new InvalidOperationException("Duplicate shuttle arrival");
                return true;
            }
            catch (Exception exception)
            {
                if (incoming != null && !incoming.Destroyed) incoming.Destroy();
                else if (wreck != null && !wreck.Destroyed) wreck.Destroy();
                if (pawn != null && !pawn.Destroyed) pawn.Destroy();
                // Group by exception type and throw site, not changing pawn IDs
                // or other message values. Keep the first full diagnostic.
                string failureGroup = "TWLK.TiantuShuttleCreation|" +
                    exception.GetType().FullName + "|" + exception.TargetSite;
                Log.ErrorOnce("[TWLK] Failed to create crashed Tiantu shuttle: " + exception,
                    GenText.StableStringHash(failureGroup));
                return false;
            }
        }

        private static void EquipArrivalLoadout(Pawn pawn)
        {
            // Apply after profile initialization, which clears starting apparel.
            pawn.apparel.Wear((Apparel)MakeArrivalEquipment("TWLK_Apparel_WorkUniform"),
                dropReplacedApparel: false);
            pawn.apparel.Wear((Apparel)MakeArrivalEquipment("TWLK_Apparel_WhiteThighHighs"),
                dropReplacedApparel: false);
            // A newly made carbine retains only its factory barrel and feed.
            pawn.equipment.AddEquipment(MakeArrivalEquipment("TWLK_Reserved_Weapon_PistolCarbineKit"));
        }

        private static ThingWithComps MakeArrivalEquipment(string defName)
        {
            ThingDef def = DefDatabase<ThingDef>.GetNamed(defName);
            var equipment = (ThingWithComps)ThingMaker.MakeThing(def, GenStuff.DefaultStuffFor(def));
            equipment.TryGetComp<CompQuality>()?.SetQuality(QualityCategory.Normal, ArtGenerationContext.Outsider);
            return equipment;
        }

        private static bool TryFindCrashCell(Map map, ThingDef wreckDef, out IntVec3 result)
        {
            result = IntVec3.Invalid;
            List<Pawn> colonists = null;
            List<IntVec3> edgeCells = CellRect.WholeMap(map).ContractedBy(7).EdgeCells.ToList();
            edgeCells.Shuffle();
            if (TryFindCandidate(map, wreckDef, edgeCells, RoofTier.Open,
                requireClear: true, requireReach: true, avoidPawns: true, ref colonists, out result)) return true;

            // Once the preferred edge fails, search the entire map during this
            // same incident attempt. An obstructed open site outranks any roofed
            // site; the incoming shuttle clears buildings when it actually hits.
            List<IntVec3> allCells = CellRect.WholeMap(map).Cells.ToList();
            allCells.Shuffle();
            if (TryFindFallback(map, wreckDef, allCells, RoofTier.Open,
                ref colonists, out result)) return true;
            if (TryFindFallback(map, wreckDef, allCells, RoofTier.Thin,
                ref colonists, out result)) return true;
            // Extreme all-roof maps: only after open and thin-roof sites fail,
            // permit a thick-roof crash rather than retrying the incident.
            if (TryFindFallback(map, wreckDef, allCells, RoofTier.Thick,
                ref colonists, out result)) return true;

            // Avoid occupied cells across every roof tier before considering a
            // pawn-occupied landing. This is only for maps with no safe hull.
            return TryFindCandidate(map, wreckDef, allCells, RoofTier.Open,
                       requireClear: false, requireReach: false, avoidPawns: false,
                       ref colonists, out result) ||
                   TryFindCandidate(map, wreckDef, allCells, RoofTier.Thin,
                       requireClear: false, requireReach: false, avoidPawns: false,
                       ref colonists, out result) ||
                   TryFindCandidate(map, wreckDef, allCells, RoofTier.Thick,
                       requireClear: false, requireReach: false, avoidPawns: false,
                       ref colonists, out result);
        }

        private static bool TryFindFallback(Map map, ThingDef wreckDef,
            List<IntVec3> candidates, RoofTier roofTier, ref List<Pawn> colonists,
            out IntVec3 result)
        {
            // Prefer open, reachable ground; then permit obstacles so the event
            // does not silently wait 250 ticks merely because the edge is full.
            return TryFindCandidate(map, wreckDef, candidates, roofTier,
                       requireClear: true, requireReach: true, avoidPawns: true, ref colonists, out result) ||
                   TryFindCandidate(map, wreckDef, candidates, roofTier,
                       requireClear: true, requireReach: false, avoidPawns: true, ref colonists, out result) ||
                   TryFindCandidate(map, wreckDef, candidates, roofTier,
                       requireClear: false, requireReach: false, avoidPawns: true, ref colonists, out result);
        }

        private static bool TryFindCandidate(Map map, ThingDef wreckDef,
            List<IntVec3> candidates, RoofTier roofTier, bool requireClear,
            bool requireReach, bool avoidPawns, ref List<Pawn> colonists, out IntVec3 result)
        {
            result = IntVec3.Invalid;
            if (requireReach)
            {
                // Only this synchronous search owns the snapshot. Dynamic map
                // state is never cached across incident attempts or game ticks.
                if (colonists == null)
                    colonists = new List<Pawn>(map.mapPawns.FreeColonistsSpawned);
                if (colonists.Count == 0) return false;
            }
            for (int index = 0; index < candidates.Count; index++)
            {
                IntVec3 cell = candidates[index];
                CellRect footprint = GenAdj.OccupiedRect(cell, Rot4.North, wreckDef.size);
                if (!CanLandOnRoofAndTerrain(map, footprint, roofTier)) continue;
                if (requireClear && !HasClearSurroundings(map, footprint, roofTier)) continue;
                if (avoidPawns && HasPawnInFootprint(map, footprint)) continue;
                if (requireReach && !AnyColonistCanReach(colonists, cell)) continue;
                result = cell;
                return true;
            }
            return false;
        }

        private static bool HasClearSurroundings(Map map, CellRect footprint, RoofTier roofTier)
        {
            foreach (IntVec3 cell in footprint.ExpandedBy(1).Cells)
            {
                if (!cell.InBounds(map) || !cell.Standable(map) || cell.GetEdifice(map) != null ||
                    cell.GetFirstPawn(map) != null || cell.GetTerrain(map).IsWater ||
                    !RoofAllowed(cell.GetRoof(map), roofTier)) return false;
            }
            return true;
        }

        private static bool HasPawnInFootprint(Map map, CellRect footprint)
        {
            foreach (IntVec3 cell in footprint.Cells)
                if (cell.GetFirstPawn(map) != null) return true;
            return false;
        }

        private static bool AnyColonistCanReach(List<Pawn> colonists, IntVec3 cell)
        {
            for (int index = 0; index < colonists.Count; index++)
                if (colonists[index].CanReach(cell, PathEndMode.OnCell, Danger.Deadly)) return true;
            return false;
        }

        private static bool CanLandOnRoofAndTerrain(Map map, CellRect footprint,
            RoofTier roofTier)
        {
            bool hasRequestedRoof = false;
            foreach (IntVec3 cell in footprint.Cells)
            {
                if (!cell.InBounds(map) || cell.GetTerrain(map).IsWater) return false;
                RoofDef roof = cell.GetRoof(map);
                if (!RoofAllowed(roof, roofTier)) return false;
                hasRequestedRoof |= roof != null &&
                    (roofTier != RoofTier.Thick || roof.isThickRoof);
            }
            return roofTier == RoofTier.Open || hasRequestedRoof;
        }

        private static bool RoofAllowed(RoofDef roof, RoofTier roofTier) =>
            roof == null || roofTier == RoofTier.Thick ||
            (roofTier == RoofTier.Thin && !roof.isThickRoof);
    }
}
