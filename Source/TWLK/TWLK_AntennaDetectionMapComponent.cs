using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace TWLK
{
    // Ephemeral sensor returns. Never serializes hidden targets or changes FogGrid.
    public sealed class TWLK_AntennaDetectionMapComponent : MapComponent
    {
        public const int ScanIntervalTicks = 250;
        public const int DetectionRange = 40;
        public const int RegionWidth = 8;
        public const float ScanEnergyCost = 0.001f;

        private sealed class Scan
        {
            public int tick;
            public IntVec3 origin;
            public readonly List<List<IntVec3>> regions = new List<List<IntVec3>>();
        }

        private readonly Dictionary<Pawn, Scan> scans = new Dictionary<Pawn, Scan>();
        private readonly List<Pawn> stale = new List<Pawn>();
        private readonly HashSet<IntVec3> drawnRegions = new HashSet<IntVec3>();
        private static readonly Color SignalColor = new Color(1f, 0.75f, 0.15f, 0.65f);

        public TWLK_AntennaDetectionMapComponent(Map map) : base(map) { }

        private bool Eligible(Pawn pawn)
        {
            return pawn != null && pawn.Spawned && pawn.Map == map && !pawn.Dead &&
                pawn.Faction == Faction.OfPlayer && pawn.Drafted && TWLK_AntennaAccess.CanDetect(pawn);
        }

        public override void MapComponentTick()
        {
            stale.Clear();
            foreach (KeyValuePair<Pawn, Scan> entry in scans)
                if (!Eligible(entry.Key)) stale.Add(entry.Key);
            for (int i = 0; i < stale.Count; i++) scans.Remove(stale[i]);

            IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < pawns.Count; i++)
            {
                Pawn scanner = pawns[i];
                if (!scanner.IsHashIntervalTick(ScanIntervalTicks) || !Eligible(scanner)) continue;
                scans.Remove(scanner);
                // A successful payment commits this pulse. TrySpend refuses any payment that
                // would itself suspend the scanner, so the result is never paid for and then
                // discarded at the energy boundary; display still requires live eligibility.
                if (!TWLK_AntennaAccess.TrySpend(scanner, ScanEnergyCost)) continue;
                Scan scan = new Scan { tick = Find.TickManager.TicksGame, origin = scanner.Position };
                HashSet<IntVec3> visited = new HashSet<IntVec3>();
                for (int j = 0; j < pawns.Count; j++)
                {
                    Pawn target = pawns[j];
                    if (target == scanner || target.Dead || !target.HostileTo(scanner) ||
                        !target.Position.Fogged(map) ||
                        (target.Position - scanner.Position).LengthHorizontalSquared > DetectionRange * DetectionRange)
                        continue;
                    int minX, minZ, maxX, maxZ;
                    if (!TWLK_AntennaDetectionGeometry.TryRegion(target.Position.x, target.Position.z,
                        map.Size.x, map.Size.z, RegionWidth, out minX, out minZ, out maxX, out maxZ)) continue;
                    IntVec3 key = new IntVec3(minX, 0, minZ);
                    if (!visited.Add(key)) continue;
                    List<IntVec3> cells = new List<IntVec3>((maxX - minX + 1) * (maxZ - minZ + 1));
                    for (int x = minX; x <= maxX; x++)
                        for (int z = minZ; z <= maxZ; z++) cells.Add(new IntVec3(x, 0, z));
                    scan.regions.Add(cells);
                }
                scans[scanner] = scan;
            }
        }

        public override void MapComponentDraw()
        {
            if (Find.CurrentMap != map || Find.Selector == null || Find.TickManager == null) return;
            int now = Find.TickManager.TicksGame;
            drawnRegions.Clear();
            foreach (KeyValuePair<Pawn, Scan> entry in scans)
            {
                Pawn pawn = entry.Key;
                Scan scan = entry.Value;
                // Range and state invalidation is checked while paused as well as while ticking.
                if (!Find.Selector.IsSelected(pawn) || !Eligible(pawn) || now < scan.tick ||
                    now - scan.tick >= ScanIntervalTicks ||
                    (pawn.Position - scan.origin).LengthHorizontalSquared > 4) continue;
                for (int i = 0; i < scan.regions.Count; i++)
                    if (drawnRegions.Add(scan.regions[i][0])) GenDraw.DrawFieldEdges(scan.regions[i], SignalColor);
            }
        }

        public override void FinalizeInit() { scans.Clear(); }
        public override void MapRemoved() { scans.Clear(); stale.Clear(); }
    }
}
