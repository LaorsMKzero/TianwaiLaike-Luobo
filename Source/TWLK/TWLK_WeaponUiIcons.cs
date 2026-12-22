using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using Verse;

namespace TWLK
{
    [HarmonyPatch]
    public static class TWLK_Patch_ColonyGroupsWeaponIcons
    {
        private static MethodInfo target;

        [HarmonyPrepare]
        public static bool Prepare()
        {
            var type = AccessTools.TypeByName("TacticalGroups.TacticalGroups_ColonistBarColonistDrawer");
            target = type == null ? null : AccessTools.Method(type,
                "DrawColonistsBarWeaponIcon", new[] { typeof(Rect), typeof(Thing), typeof(float) });
            return target != null;
        }

        // Colony Groups bypasses Widgets.ThingIcon and stretches the world
        // texture into a square beneath the portrait. Use our existing composed
        // UI icon so its attachment silhouette retains the authored proportions.
        public static IEnumerable<MethodBase> TargetMethods()
        {
            if (target != null) yield return target;
        }

        public static bool Prefix(Rect rect, Thing thingWeapon, float alpha)
        {
            if (!TWLK_WeaponUiIcons.Supports(thingWeapon?.def)) return true;
            Texture2D icon = TWLK_WeaponUiIcons.For(thingWeapon);
            if (icon == null) return true;
            Color previous = GUI.color;
            Color tint = thingWeapon.DrawColor;
            try
            {
                GUI.color = new Color(tint.r, tint.g, tint.b, alpha);
                GUI.DrawTexture(rect, icon, ScaleMode.ScaleToFit);
            }
            finally { GUI.color = previous; }
            return false;
        }
    }

    [HarmonyPatch(typeof(Widgets), "ThingIconWorker")]
    public static class TWLK_Patch_WeaponUiIconProportions
    {
        // RimWorld 1.6 signature:
        // ThingIconWorker(Rect, ThingDef, Texture, float resolvedIconAngle, float scale, Rot4? rot, Material, float)
        // The extra Rot4? parameter was missing before, so this patch never applied and the
        // vanilla code kept stretching the dedicated icons to the world drawSize proportions.

        static bool Prefix(Rect rect, ThingDef thingDef, Texture resolvedIcon,
            float resolvedIconAngle, float scale, Rot4? rot, Material mat, float alpha)
        {
            if (TWLK_WeaponUiIcons.IsDynamicIcon(resolvedIcon))
            {
                Widgets.DrawTextureFitted(rect, resolvedIcon, scale,
                    new Vector2(resolvedIcon.width, resolvedIcon.height),
                    new Rect(0f, 0f, 1f, 1f), resolvedIconAngle, mat, alpha);
                return false;
            }
            if (thingDef == null || resolvedIcon == null || resolvedIcon == BaseContent.BadTex
                || resolvedIcon != thingDef.uiIcon || thingDef.uiIconPath.NullOrEmpty())
            {
                return true;
            }

            switch (thingDef.defName)
            {
                case "TWLK_Gun_FreedomRookiePDW":
                case "TWLK_Gun_FreedomRookieRifle":
                case "TWLK_Gun_FreedomStandardPDW":
                case "TWLK_Gun_FreedomStandardRifle":
                case "TWLK_Gun_FreedomAdvancedPDW":
                case "TWLK_Gun_FreedomAdvancedRifle":
                case "TWLK_Gun_VolunteerRookiePDW":
                case "TWLK_Gun_VolunteerRookieRifle":
                case "TWLK_Gun_VolunteerStandardRifle":
                case "TWLK_Gun_VolunteerAdvancedRifle":
                case "TWLK_Gun_MilitiaPDW":
                case "TWLK_Gun_MilitiaRifle":
                case "TWLK_Gun_MilitiaRifleII":
                case "TWLK_Gun_ExtremeRookiePDW":
                case "TWLK_Gun_ExtremeRookieRifle":
                case "TWLK_Gun_ExtremeStandardPDW":
                case "TWLK_Gun_ExtremeStandardRifle":
                case "TWLK_Gun_ExtremeAdvancedPDW":
                case "TWLK_Gun_ExtremeAdvancedRifle":
                    // RimWorld 1.6 otherwise stretches dedicated icons to the world drawSize.
                    Widgets.DrawTextureFitted(rect, resolvedIcon, scale,
                        new Vector2(resolvedIcon.width, resolvedIcon.height),
                        new Rect(0f, 0f, 1f, 1f), resolvedIconAngle, mat, alpha);
                    return false;
                default:
                    return true;
            }
        }
    }
}
