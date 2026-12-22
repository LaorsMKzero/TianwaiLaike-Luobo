using RimWorld;
using UnityEngine;
using Verse;

namespace TWLK
{
    // A fuse placement decision, not a second damage application. Calling the
    // native armor worker here would wear apparel before the real blast arrives.
    internal static class TWLK_APHEFuseUtility
    {
        internal static bool CanPenetrate(Projectile shell, Thing target)
        {
            if (shell == null || target == null || target.Destroyed || shell.DamageAmount <= 0)
                return false;
            if (!(target is Pawn pawn))
                return target.def.useHitPoints && target.HitPoints > 0;
            if (pawn.Dead || pawn.health?.hediffSet == null) return false;

            // Native Bullet contact-part weighting, without adding an injury.
            // Blast fragments later choose their own parts and settle real armor.
            BodyPartRecord part = pawn.health.hediffSet.GetRandomNotMissingPart(
                DamageDefOf.Bullet, BodyPartHeight.Undefined, BodyPartDepth.Undefined);
            if (part == null) return false;
            float chance = FullPenetrationChance(pawn, part, TWLK_DirectImpact.ArmorPenetration(shell));
            return chance >= 1f || (chance > 0f && Rand.Chance(chance));
        }

        internal static float FullPenetrationChance(Pawn pawn, BodyPartRecord part, float penetration)
        {
            if (pawn == null || part == null || float.IsNaN(penetration) || float.IsInfinity(penetration))
                return 0f;
            // Full passage in native sharp armor requires passing every layer:
            // P(full) = 1 - clamp01(armor - AP). Tiantu apparel is one combined
            // layer in the real armor worker, so the fuse must use that same sum.
            float chance;
            float combinedArmor;
            if (TWLK_Patch_CombinedApparelArmor.TryCollectCombinedApparel(
                    pawn, part, StatDefOf.ArmorRating_Sharp,
                    out combinedArmor, out _))
            {
                chance = LayerChance(combinedArmor, penetration);
            }
            else
            {
                chance = 1f;
                var worn = pawn.apparel?.WornApparel;
                if (worn != null)
                    for (int i = worn.Count - 1; i >= 0 && chance > 0f; i--)
                        if (worn[i].def.apparel.CoversBodyPart(part))
                            chance *= LayerChance(worn[i].GetStatValue(StatDefOf.ArmorRating_Sharp), penetration);
            }

            chance *= LayerChance(pawn.GetStatValue(StatDefOf.ArmorRating_Sharp), penetration);
            return chance;
        }

        private static float LayerChance(float armor, float penetration)
        {
            return float.IsNaN(armor) || float.IsInfinity(armor)
                ? 0f : 1f - Mathf.Clamp01(armor - penetration);
        }
    }
}
