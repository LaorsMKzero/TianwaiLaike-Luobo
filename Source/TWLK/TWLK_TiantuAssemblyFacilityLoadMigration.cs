using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using Verse;

namespace TWLK
{
    // The marker is per building, including buildings inside a minified holder.
    // Old saves have no key and therefore load revision zero. New saves skip the
    // migration entirely. No production completion or pawn state is rewritten.
    [HarmonyPatch(typeof(Building_WorkTable), nameof(Building_WorkTable.ExposeData))]
    internal static class TWLK_AssemblyFootprintMarker
    {
        internal sealed class Revision { public int Value = 1; }
        private static readonly ConditionalWeakTable<Building_TWLK_TiantuAssemblyFacility, Revision> Revisions =
            new ConditionalWeakTable<Building_TWLK_TiantuAssemblyFacility, Revision>();
        internal static Revision GetRevision(Building_TWLK_TiantuAssemblyFacility facility) =>
            Revisions.GetValue(facility, _ => new Revision());
        private static void Postfix(Building_WorkTable __instance)
        {
            var facility = __instance as Building_TWLK_TiantuAssemblyFacility;
            if (facility == null) return;
            var revision = GetRevision(facility);
            if (Scribe.mode == LoadSaveMode.Saving) revision.Value = 1;
            Scribe_Values.Look(ref revision.Value, "TWLK_savedFootprintRevision", 0);
        }
    }

    [HarmonyPatch(typeof(Map), nameof(Map.FinalizeLoading))]
    internal static class TWLK_AssemblyFootprintLoadScope
    {
        [ThreadStatic] internal static Map CurrentMap;
        private static void Prefix(Map __instance, out Map __state)
        {
            __state = CurrentMap;
            CurrentMap = __instance;
        }
        private static Exception Finalizer(Exception __exception, Map __state)
        {
            CurrentMap = __state;
            return __exception;
        }
    }

    [HarmonyPatch(typeof(MapFileCompressor), nameof(MapFileCompressor.ThingsToSpawnAfterLoad))]
    internal static class TWLK_AssemblyFootprintMigration
    {
        private static readonly FieldInfo FullThings = AccessTools.Field(typeof(Map), "loadedFullThings");

        private static void Postfix(Map ___map, ref IEnumerable<Thing> __result)
        {
            if (___map != TWLK_AssemblyFootprintLoadScope.CurrentMap) return;
            var full = FullThings.GetValue(___map) as List<Thing>;
            if (full == null) throw new InvalidOperationException("[TWLK] Missing pending map load list.");
            var facilities = full.OfType<Building_TWLK_TiantuAssemblyFacility>()
                .Where(f => TWLK_AssemblyFootprintMarker.GetRevision(f).Value == 0 && f.def.size.x == 5 && f.def.size.z == 4)
                .ToList();
            if (facilities.Count == 0) return;

            // The compressor has already decoded these objects, but nothing has
            // spawned. Include compressed rocks/walls and all larger late-spawn
            // buildings before choosing any relocation or packed-item cell.
            var compressed = __result.ToList();
            __result = compressed;
            var pending = full.Concat(compressed).Where(t => t != null && !t.Destroyed).ToList();
            foreach (var facility in facilities)
            {
                if (facility.Spawned || facility.ParentHolder != null) continue;
                var blocked = BlockedCells(facility, pending, false);
                if (ClearFootprint(facility, facility.Position, ___map, blocked, false))
                {
                    TWLK_AssemblyFootprintMarker.GetRevision(facility).Value = 1;
                    continue;
                }

                IntVec3 origin = facility.Position;
                IntVec3 destination = FindCell(origin, ___map,
                    c => ClearFootprint(facility, c, ___map, blocked, true));
                if (destination.IsValid)
                {
                    facility.SetPositionDirect(destination);
                    TWLK_AssemblyFootprintMarker.GetRevision(facility).Value = 1;
                    Log.Message("[TWLK] Relocated expanded Tiantu assembly facility " + facility.ThingID +
                        " from " + origin + " to " + destination + " while loading.");
                    continue;
                }

                if (!facility.def.Minifiable || facility.def.minifiedDef == null)
                    throw new InvalidOperationException("[TWLK] Cannot safely preserve expanded assembly facility: minifiedDef missing.");
                var packedBlocked = BlockedCells(facility, pending, true);
                IntVec3 packedCell = FindCell(origin, ___map, c =>
                    !packedBlocked.Contains(c) && ___map.terrainGrid.TerrainAt(c).passability != Traversability.Impassable);
                if (!packedCell.IsValid)
                    throw new InvalidOperationException("[TWLK] No safe cell exists for the packed assembly facility; load stopped before spawning.");

                // MakeMinified holds this exact building. It does not call its
                // Destroy override, so paid pawn, bill stack and bound UFT survive.
                MinifiedThing packed = facility.MakeMinified();
                if (packed == null || packed.InnerThing != facility)
                    throw new InvalidOperationException("[TWLK] Could not pack the expanded assembly facility safely.");
                packed.SetPositionDirect(packedCell);
                int index = full.IndexOf(facility);
                if (index < 0) throw new InvalidOperationException("[TWLK] Assembly facility vanished from pending load list.");
                full[index] = packed;
                pending[pending.IndexOf(facility)] = packed;
                TWLK_AssemblyFootprintMarker.GetRevision(facility).Value = 1;
                Log.Message("[TWLK] Preserved expanded Tiantu assembly facility " + facility.ThingID +
                    " as the same building in a packed holder at " + packedCell + " while loading.");
            }
        }

        private static HashSet<IntVec3> BlockedCells(Thing facility, List<Thing> pending, bool packing)
        {
            var result = new HashSet<IntVec3>();
            foreach (Thing other in pending)
            {
                if (other == facility) continue;
                bool solid = other.def.category == ThingCategory.Building || other.def.category == ThingCategory.Item;
                bool blocks = other is Pawn || solid && (packing ||
                    GenSpawn.SpawningWipes(facility.def, other.def) ||
                    GenSpawn.SpawningWipes(other.def, facility.def));
                if (blocks)
                    foreach (IntVec3 cell in other.OccupiedRect()) result.Add(cell);
            }
            return result;
        }

        private static bool ClearFootprint(Building facility, IntVec3 center, Map map,
            HashSet<IntVec3> blocked, bool checkInteraction)
        {
            CellRect rect = GenAdj.OccupiedRect(center, facility.Rotation, facility.def.size);
            if (!rect.InBounds(map)) return false;
            foreach (IntVec3 cell in rect)
            {
                if (blocked.Contains(cell)) return false;
                // Existing unconflicted locations retain their original terrain;
                // new locations must support the building, not merely be empty.
                if (checkInteraction)
                {
                    TerrainDef terrain = map.terrainGrid.TerrainAt(cell);
                    if (terrain.passability == Traversability.Impassable ||
                        (facility.def.terrainAffordanceNeeded != null &&
                         !terrain.affordances.Contains(facility.def.terrainAffordanceNeeded))) return false;
                }
            }
            if (!checkInteraction) return true;
            IntVec3 interaction = ThingUtility.InteractionCellWhenAt(facility.def, center, facility.Rotation, map);
            return interaction.InBounds(map) && !rect.Contains(interaction) && !blocked.Contains(interaction) &&
                map.terrainGrid.TerrainAt(interaction).passability != Traversability.Impassable;
        }

        private static IntVec3 FindCell(IntVec3 origin, Map map, Predicate<IntVec3> valid)
        {
            // Rare, one-time legacy migration. Use map cells rather than pathing:
            // path/region grids have not yet been reconstructed during this hook.
            foreach (IntVec3 cell in map.AllCells.OrderBy(c => (c - origin).LengthHorizontalSquared))
                if (valid(cell)) return cell;
            return IntVec3.Invalid;
        }
    }
}
