using System;
using System.Xml;
using HarmonyLib;
using Verse;

namespace TWLK
{
    // ThingDef names cannot end in a digit. Preserve references saved under the
    // original SG552 prototype names when loading items, projectiles and filters.
    [HarmonyPatch(typeof(BackCompatibility), nameof(BackCompatibility.BackCompatibleDefName),
        new Type[] { typeof(Type), typeof(string), typeof(bool), typeof(XmlNode) })]
    internal static class TWLK_ReservedWeaponDefCompatibility
    {
        private static void Postfix(Type defType, string defName, ref string __result)
        {
            if (defType != typeof(ThingDef) || __result != defName)
                return;

            if (defName == "TWLK_Reserved_Weapon_SG552")
                __result = "TWLK_Reserved_Weapon_SG552Rifle";
            else if (defName == "TWLK_Reserved_Bullet_SG552")
                __result = "TWLK_Reserved_Bullet_SG552Round";
        }
    }
}
