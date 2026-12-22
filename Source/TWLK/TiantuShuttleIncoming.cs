using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace TWLK
{
    // Keep the selected crash cell when the map changes during descent. The
    // skyfaller still uses the vanilla impact, dust, sound, and letter path.
    public sealed class TiantuShuttleIncoming : Skyfaller
    {
        protected override void HitRoof()
        {
            // A thick-rock roof collapses into impassable rock and deals lethal
            // crush damage to the skyfaller itself. Cut only the hull's path
            // first, then let vanilla handle any remaining thin roof.
            Map map = Map;
            if (map != null)
            {
                foreach (IntVec3 cell in this.OccupiedRect().Cells)
                {
                    if (!cell.InBounds(map)) continue;
                    RoofDef roof = cell.GetRoof(map);
                    if (roof != null && roof.isThickRoof)
                        map.roofGrid.SetRoof(cell, null);
                }
            }
            base.HitRoof();
        }

        protected override void SpawnThings()
        {
            Map map = Map;
            Thing wreck = innerContainer.FirstOrDefault();
            if (map != null && wreck != null)
            {
                CellRect footprint = GenAdj.OccupiedRect(Position, Rot4.North, wreck.def.size);
                if (footprint.Cells.All(cell => cell.InBounds(map)))
                {
                    var obstacles = new HashSet<Thing>();
                    foreach (IntVec3 cell in footprint.Cells)
                    {
                        // Thin roofs normally collapse 15 ticks before impact.
                        // Clear any remainder, including the extreme thick-roof
                        // fallback, so the wreck is not hidden underneath it.
                        if (cell.Roofed(map)) map.roofGrid.SetRoof(cell, null);
                        foreach (Thing thing in map.thingGrid.ThingsAt(cell))
                        {
                            if (thing != this &&
                                (thing is Building || thing is Frame || thing.def.IsBlueprint))
                                obstacles.Add(thing);
                        }
                    }
                    foreach (Thing obstacle in obstacles)
                    {
                        if (obstacle.Destroyed) continue;
                        obstacle.Destroy(obstacle.def.IsBlueprint
                            ? DestroyMode.Cancel : DestroyMode.KillFinalize);
                    }
                }
            }
            if (map != null && wreck != null &&
                innerContainer.TryDrop(wreck, Position, map, ThingPlaceMode.Direct,
                    out Thing placed, playDropSound: false))
            {
                PawnUtility.RecoverFromUnwalkablePositionOrKill(
                    placed.Position, map);
                return;
            }

            Log.Error("[TWLK] Direct Tiantu shuttle wreck placement failed; using vanilla placement fallback.");
            base.SpawnThings();
        }
    }
}
