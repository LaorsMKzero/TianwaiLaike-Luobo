using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace TWLK
{
    // Contact-fuzed HEAT: a single impact burst plus an equal-strength jet in
    // the next cell along the actual incoming heading. No penetration roll.
    internal static class TWLK_HEATImpactUtility
    {
        internal static IntVec3 RearCell(IntVec3 impact, Vector3 direction)
        {
            Vector3 unit = direction.Yto0().normalized;
            if (float.IsNaN(unit.x) || float.IsInfinity(unit.x) ||
                float.IsNaN(unit.z) || float.IsInfinity(unit.z) || unit.sqrMagnitude < 0.5f) return impact;
            return impact + new IntVec3(Mathf.RoundToInt(unit.x), 0, Mathf.RoundToInt(unit.z));
        }

        internal static void Detonate(Projectile shell, Thing hitThing, bool blockedByShield,
            Vector3 direction, Map map, IntVec3 impactCell)
        {
            if (shell?.def?.projectile == null || map == null || !impactCell.InBounds(map)) return;
            var victims = new List<Thing>();
            if (!blockedByShield)
            {
                Add(victims, hitThing);
                IntVec3 behind = RearCell(impactCell, direction);
                if (hitThing != null && behind != impactCell && behind.InBounds(map))
                    foreach (Thing thing in behind.GetThingList(map)) Add(victims, thing);
            }

            // Freeze both values before damage can destroy equipment/launcher.
            // Each victim receives one full-strength explosive hit; its own armor
            // remains authoritative. The native surrounding blast ignores these
            // exact Things even when they survive, occupy both cells, or die.
            int damage = shell.DamageAmount;
            float penetration = shell.ArmorPenetration;
            float angle = direction.Yto0().sqrMagnitude > 0.000001f ? direction.AngleFlat() : -1f;
            var ignored = new List<Thing>(victims);
            foreach (Thing thing in victims)
            {
                if (thing.Destroyed) continue;
                thing.TakeDamage(new DamageInfo(shell.DamageDef, damage, penetration, angle,
                    shell.Launcher, weapon: shell.EquipmentDef,
                    intendedTarget: shell.intendedTarget.Thing));
                Pawn pawn = thing as Pawn;
                if (pawn?.Corpse != null && !ignored.Contains(pawn.Corpse)) ignored.Add(pawn.Corpse);
            }
            TWLK_APHEBurstUtility.Detonate(shell, null, false, blockedByShield, false,
                direction, map, impactCell, ignored);
        }

        private static void Add(List<Thing> victims, Thing thing)
        {
            if (thing != null && !thing.Destroyed && (thing is Pawn || thing.def.useHitPoints)
                && !victims.Contains(thing)) victims.Add(thing);
        }
    }
}
