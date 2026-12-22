using System;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace TWLK
{
    // Tiantu apparel is a fixed mechanical uniform: the material must never tint it.
    // Stuffed apparel otherwise inherits the stuff colour, so the same garment
    // changed colour when rebuilt from a different material.
    //
    // Apparel overrides Thing.DrawColor and does not call base on the normal path,
    // so the getter that the renderer and GraphicData.GraphicColoredFor actually
    // reach is Apparel.DrawColor, not Thing.DrawColor.
    [HarmonyPatch(typeof(Apparel), nameof(Apparel.DrawColor), MethodType.Getter)]
    internal static class TWLK_Patch_TiantuApparelColorLock
    {
        private static void Postfix(Apparel __instance, ref Color __result)
        {
            if (__instance?.def == null) return;
            if (!__instance.def.defName.StartsWith("TWLK_", StringComparison.Ordinal)) return;
            __result = Color.white;
        }
    }
}
