using HarmonyLib;
using UnityEngine;
using Verse;

namespace TWLK.FrontClearance
{
    // Correct only the map's stationary south-facing sprite. The base mod
    // owns the pose checks and its original correction for all other views.
    [StaticConstructorOnStartup]
    internal static class FrontClearance
    {
        static FrontClearance()
        {
            var target = AccessTools.Method(typeof(ConventionalGripFix.TWLK_ConventionalGripFix),
                nameof(ConventionalGripFix.TWLK_ConventionalGripFix.TryStandingOffset));
            new Harmony("laors.tianwailaike.front-clearance").Patch(target,
                postfix: new HarmonyMethod(typeof(FrontClearance), nameof(Adjust)));
        }

        private static void Adjust(bool __result, Thing weapon, Rot4 facing, ref Vector3 offset)
        {
            if (!__result || facing != Rot4.South || weapon?.def?.defName != "TWLK_Gun_30mmAutocannon")
                return;
            var style = weapon.TryGetComp<Comp_TWLK_Autocannon>();
            if (style?.sightAttachment != "TWLK_CommonSight_Long_5")
                return;
            if (style.barrelAttachment == "TWLK_AutocannonAttachment_ShortBarrel")
                offset.z -= 0.16f;
            else if (style.barrelAttachment == "TWLK_AutocannonAttachment_RapidFireBarrel")
                offset.z -= 0.10f;
        }
    }
}
