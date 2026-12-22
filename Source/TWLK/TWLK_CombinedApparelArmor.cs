using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace TWLK
{
    // The native worker rolls every worn apparel layer separately. Tiantu gear
    // uses one combined apparel layer per hit body part, while the pawn's own
    // ArmorRating remains a separate native-style layer afterward.
    [HarmonyPatch(typeof(ArmorUtility), nameof(ArmorUtility.GetPostArmorDamage))]
    internal static class TWLK_Patch_CombinedApparelArmor
    {
        private const float MaxCombinedArmor = ArmorUtility.MaxArmorRating;

        // Let impact observers capture the incoming hit before this prefix can
        // skip the native worker; Harmony skips later stateful prefixes.
        [HarmonyPriority(Priority.Last)]
        private static bool Prefix(
            Pawn pawn,
            float amount,
            float armorPenetration,
            BodyPartRecord part,
            ref DamageDef damageDef,
            out bool deflectedByMetalArmor,
            out bool diminishedByMetalArmor,
            ref float __result)
        {
            deflectedByMetalArmor = false;
            diminishedByMetalArmor = false;
            __result = amount;

            // Leave invalid or non-armor calls to the native implementation.
            if (pawn == null || part == null || amount <= 0f || float.IsNaN(amount) ||
                float.IsInfinity(amount) || float.IsNaN(armorPenetration) ||
                !TWLK_TiantuUtility.IsTiantuPawn(pawn) || damageDef?.armorCategory == null)
            {
                return true;
            }

            StatDef armorRatingStat = damageDef.armorCategory.armorRatingStat;
            if (armorRatingStat == null) return true;

            float combinedArmor;
            bool combinedMetal;
            if (!TryCollectCombinedApparel(
                pawn, part, armorRatingStat, amount, damageDef,
                out combinedArmor, out combinedMetal))
                return true;

            // A combined layer has one durability event per covering item,
            // followed by one armor roll for the merged rating.
            float before = amount;
            ApplyOneArmorLayer(ref amount, armorPenetration, combinedArmor, ref damageDef);
            if (amount < 0.001f)
            {
                deflectedByMetalArmor = combinedMetal;
                __result = 0f;
                return false;
            }
            if (amount < before && combinedMetal) diminishedByMetalArmor = true;

            // Preserve the native pawn-stat layer. The stat was selected before
            // a sharp hit can be converted to blunt, matching ArmorUtility.
            float beforePawnArmor = amount;
            ApplyOneArmorLayer(ref amount, armorPenetration,
                pawn.GetStatValue(armorRatingStat), ref damageDef);
            if (amount < 0.001f)
            {
                deflectedByMetalArmor = pawn.RaceProps.IsMechanoid;
                __result = 0f;
                return false;
            }
            if (amount < beforePawnArmor && pawn.RaceProps.IsMechanoid) diminishedByMetalArmor = true;

            __result = amount;
            return false;
        }

        // Shared collector used by the real armor path and APHE's fuse
        // prediction so both paths see the same Tiantu apparel layer. The real
        // hit overload preserves native apparel wear; prediction stays read-only.
        internal static bool TryCollectCombinedApparel(
            Pawn pawn,
            BodyPartRecord part,
            StatDef armorRatingStat,
            out float combinedArmor,
            out bool combinedMetal)
        {
            return TryCollectCombinedApparel(pawn, part, armorRatingStat,
                false, 0f, null, out combinedArmor, out combinedMetal);
        }

        private static bool TryCollectCombinedApparel(
            Pawn pawn,
            BodyPartRecord part,
            StatDef armorRatingStat,
            float wearAmount,
            DamageDef wearDamageDef,
            out float combinedArmor,
            out bool combinedMetal)
        {
            return TryCollectCombinedApparel(pawn, part, armorRatingStat,
                true, wearAmount, wearDamageDef, out combinedArmor, out combinedMetal);
        }

        private static bool TryCollectCombinedApparel(
            Pawn pawn,
            BodyPartRecord part,
            StatDef armorRatingStat,
            bool applyDurabilityDamage,
            float wearAmount,
            DamageDef wearDamageDef,
            out float combinedArmor,
            out bool combinedMetal)
        {
            combinedArmor = 0f;
            combinedMetal = false;

            if (pawn == null || part == null || armorRatingStat == null ||
                !TWLK_TiantuUtility.IsTiantuPawn(pawn))
                return false;

            List<Apparel> worn = pawn.apparel?.WornApparel;
            if (worn == null || worn.Count == 0) return false;

            bool found = false;
            // Match ArmorUtility's reverse traversal and collect only gear that
            // actually covers the hit part.
            for (int i = worn.Count - 1; i >= 0; i--)
            {
                Apparel apparel = worn[i];
                if (apparel == null || !apparel.def.apparel.CoversBodyPart(part)) continue;

                if (!found)
                {
                    found = true;
                }

                float armor = apparel.GetStatValue(armorRatingStat);
                if (float.IsNaN(armor)) armor = 0f;
                if (float.IsPositiveInfinity(armor)) armor = MaxCombinedArmor;
                combinedArmor += Mathf.Max(armor, 0f);
                combinedMetal |= apparel.def.apparel.useDeflectMetalEffect ||
                    (apparel.Stuff != null && apparel.Stuff.IsMetal);

                // The native worker applies wear to each covering apparel
                // before its armor roll. Keep that count and damage amount; the
                // merged layer below performs only one armor roll.
                if (applyDurabilityDamage)
                {
                    float apparelWear = GenMath.RoundRandom(wearAmount * 0.25f);
                    apparel.TakeDamage(new DamageInfo(wearDamageDef, apparelWear));
                }
            }

            if (!found) return false;
            combinedArmor = Mathf.Clamp(combinedArmor, 0f, MaxCombinedArmor);
            return true;
        }

        private static void ApplyOneArmorLayer(
            ref float damage,
            float armorPenetration,
            float armorRating,
            ref DamageDef damageDef)
        {
            // Do not let a malformed StatValue turn the damage result into NaN.
            if (float.IsNaN(armorRating)) armorRating = 0f;
            float effectiveArmor = Mathf.Max(armorRating - armorPenetration, 0f);
            float roll = Rand.Value;
            float halfThreshold = effectiveArmor * 0.5f;

            if (roll < halfThreshold)
            {
                damage = 0f;
            }
            else if (roll < effectiveArmor)
            {
                damage = GenMath.RoundRandom(damage / 2f);
                if (damageDef.armorCategory == DamageArmorCategoryDefOf.Sharp)
                    damageDef = DamageDefOf.Blunt;
            }
        }
    }
}
