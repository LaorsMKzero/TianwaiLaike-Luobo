using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace TWLK
{
    // The caller owns the fuse decision and the shell's final destruction.
    // HEAT still supplies its explicitly settled victims for blast deduplication.
    internal static class TWLK_APHEBurstUtility
    {
        internal static void Detonate(Projectile shell, Thing hitThing, bool fullyPenetrated,
            bool blockedByShield, bool directHitDamaged, Vector3 direction, Map map, IntVec3 impactCell,
            List<Thing> additionallyIgnored = null)
        {
            if (shell?.def?.projectile == null || map == null || !impactCell.InBounds(map)) return;

            ProjectileProperties properties = shell.def.projectile;
            IntVec3 center = impactCell;
            Vector3 horizontal = new Vector3(direction.x, 0f, direction.z);
            bool validDirection = !float.IsNaN(horizontal.x) && !float.IsInfinity(horizontal.x)
                && !float.IsNaN(horizontal.z) && !float.IsInfinity(horizontal.z)
                && horizontal.sqrMagnitude > 0.000001f;

            // Current 1.6 reference and 1.7 native Projectile_Explosive both explode
            // on blockedByShield; neither has an explodeOnShieldBlock Def field.
            // A blocked shot stays at its interception cell, never behind the shield.
            if (fullyPenetrated && !blockedByShield && hitThing != null && validDirection)
            {
                IntVec3 targetCell = hitThing.Position;
                Vector3 unit = horizontal.normalized;
                IntVec3 step = new IntVec3(Mathf.RoundToInt(unit.x), 0, Mathf.RoundToInt(unit.z));
                IntVec3 behind = targetCell + step;
                if (targetCell.InBounds(map) && behind.InBounds(map))
                {
                    // Small APHE radii cannot cover a diagonal rear cell plus
                    // the original victim (distance sqrt(2)). Keep one native
                    // blast at contact instead of losing the direct target or
                    // enlarging the radius/forcing damage through obstructions.
                    CellRect occupied = hitThing.OccupiedRect();
                    IntVec3 nearest = new IntVec3(
                        Mathf.Clamp(behind.x, occupied.minX, occupied.maxX), behind.y,
                        Mathf.Clamp(behind.z, occupied.minZ, occupied.maxZ));
                    if (nearest.DistanceTo(behind) <= properties.explosionRadius)
                        center = behind;
                }
            }

            // A direct native hit already settled damage on this exact Thing.
            // Do not count it again when the same shell creates its burst.
            List<Thing> ignoredThings = directHitDamaged && hitThing != null
                ? new List<Thing> { hitThing } : null;

            if (additionallyIgnored != null)
            {
                if (ignoredThings == null) ignoredThings = new List<Thing>();
                foreach (Thing thing in additionallyIgnored)
                    if (!ignoredThings.Contains(thing)) ignoredThings.Add(thing);
            }

            if (properties.explosionEffect != null)
            {
                Effecter effecter = properties.explosionEffect.Spawn();
                if (properties.explosionEffectLifetimeTicks != 0)
                    map.effecterMaintainer.AddEffecterToMaintain(effecter, center, properties.explosionEffectLifetimeTicks);
                else
                {
                    TargetInfo target = new TargetInfo(center, map);
                    effecter.Trigger(target, target);
                    effecter.Cleanup();
                }
            }

            // Keep the native explosive's attribution, launch-snapshot damage/AP,
            // optional spawn fields, sound, falloff, propagation and effects.
            GenExplosion.DoExplosion(
                center, map, properties.explosionRadius, shell.DamageDef, shell.Launcher,
                damAmount: shell.DamageAmount,
                armorPenetration: shell.ArmorPenetration,
                explosionSound: properties.soundExplode,
                weapon: shell.EquipmentDef,
                projectile: shell.def,
                intendedTarget: shell.intendedTarget.Thing,
                postExplosionSpawnThingDef: properties.postExplosionSpawnThingDef
                    ?? (properties.explosionSpawnsSingleFilth ? null : properties.filth),
                postExplosionSpawnChance: properties.postExplosionSpawnChance,
                postExplosionSpawnThingCount: properties.postExplosionSpawnThingCount,
                postExplosionGasType: properties.postExplosionGasType,
                applyDamageToExplosionCellsNeighbors: properties.applyDamageToExplosionCellsNeighbors,
                preExplosionSpawnThingDef: properties.preExplosionSpawnThingDef,
                preExplosionSpawnChance: properties.preExplosionSpawnChance,
                preExplosionSpawnThingCount: properties.preExplosionSpawnThingCount,
                chanceToStartFire: properties.explosionChanceToStartFire,
                damageFalloff: properties.explosionDamageFalloff,
                direction: validDirection ? (float?)horizontal.AngleFlat() : null,
                ignoredThings: ignoredThings,
                doVisualEffects: properties.doExplosionVFX,
                propagationSpeed: shell.DamageDef.expolosionPropagationSpeed,
                postExplosionSpawnThingDefWater: properties.postExplosionSpawnThingDefWater,
                screenShakeFactor: properties.screenShakeFactor,
                postExplosionSpawnSingleThingDef: properties.postExplosionSpawnSingleThingDef,
                preExplosionSpawnSingleThingDef: properties.preExplosionSpawnSingleThingDef);

            if (properties.explosionSpawnsSingleFilth && properties.filth != null
                && properties.filthCount.TrueMax > 0 && Rand.Chance(properties.filthChance)
                && !center.Filled(map))
                FilthMaker.TryMakeFilth(center, map, properties.filth, properties.filthCount.RandomInRange);
        }
    }
}
