using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace TWLK
{
    public static class TWLK_TiantuTattooSet
    {
        private static readonly HashSet<string> names = new HashSet<string>(StringComparer.Ordinal)
        {
            "TWLK_Tattoo_Abdomen01", "TWLK_Tattoo_Abdomen02", "TWLK_Tattoo_Abdomen03",
            "TWLK_Tattoo_Abdomen04", "TWLK_Tattoo_Abdomen05", "TWLK_Tattoo_Abdomen06",
            "TWLK_Tattoo_Abdomen07", "TWLK_Tattoo_Abdomen08", "TWLK_Tattoo_Abdomen09",
            "TWLK_Tattoo_Abdomen10", "TWLK_Tattoo_Abdomen11", "TWLK_Tattoo_Abdomen12",
            "TWLK_Tattoo_Abdomen13"
        };

        public static bool Own(TattooDef tattoo) => tattoo != null && names.Contains(tattoo.defName);
        public static bool Neutral(TattooDef tattoo) => tattoo == TattooDefOf.NoTattoo_Face || tattoo == TattooDefOf.NoTattoo_Body;
        public static bool Allows(Pawn pawn, TattooDef tattoo)
        {
            if (pawn == null || tattoo == null || Neutral(tattoo)) return true;
            return TWLK_TiantuUtility.IsTiantuPawn(pawn)
                ? tattoo.tattooType == TattooType.Body && Own(tattoo)
                : !Own(tattoo);
        }

        public static TattooDef Filter(Pawn pawn, TattooDef tattoo, TattooType slot)
        {
            if (pawn == null) return tattoo;
            if (TWLK_TiantuUtility.IsTiantuPawn(pawn))
                return slot == TattooType.Body && tattoo?.tattooType == TattooType.Body && Own(tattoo)
                    ? tattoo : slot == TattooType.Body ? TattooDefOf.NoTattoo_Body : TattooDefOf.NoTattoo_Face;
            return Own(tattoo) ? slot == TattooType.Body ? TattooDefOf.NoTattoo_Body : TattooDefOf.NoTattoo_Face : tattoo;
        }

        public static void Enforce(Pawn pawn)
        {
            if (!ModsConfig.IdeologyActive || pawn?.style == null) return;
            var style = pawn.style;
            bool changed = false;
            var face = Filter(pawn, style.FaceTattoo, TattooType.Face);
            var body = Filter(pawn, style.BodyTattoo, TattooType.Body);
            if (style.FaceTattoo != face) { style.FaceTattoo = face; changed = true; }
            if (style.BodyTattoo != body) { style.BodyTattoo = body; changed = true; }
            if (style.nextFaceTattooDef != null &&
                (style.nextFaceTattooDef.tattooType != TattooType.Face || !Allows(pawn, style.nextFaceTattooDef)))
                style.nextFaceTattooDef = null;
            if (style.nextBodyTatooDef != null &&
                (style.nextBodyTatooDef.tattooType != TattooType.Body || !Allows(pawn, style.nextBodyTatooDef)))
                style.nextBodyTatooDef = null;
            if (changed && pawn.Spawned) pawn.Drawer?.renderer?.SetAllGraphicsDirty();
        }
    }

    [HarmonyPatch(typeof(TWLK_TiantuStyleUtility), nameof(TWLK_TiantuStyleUtility.CanUseStyle))]
    public static class TWLK_Patch_TattooSetPermission
    {
        [HarmonyPriority(int.MinValue)]
        public static void Postfix(Pawn pawn, StyleItemDef style, ref bool __result)
        { if (style is TattooDef tattoo && !TWLK_TiantuTattooSet.Allows(pawn, tattoo)) __result = false; }
    }

    [HarmonyPatch(typeof(TWLK_TiantuStyleUtility), nameof(TWLK_TiantuStyleUtility.AllowedTattoo))]
    public static class TWLK_Patch_TattooSetSetter
    {
        [HarmonyPriority(int.MinValue)]
        public static void Postfix(Pawn pawn, TattooType type, ref TattooDef __result)
        { __result = TWLK_TiantuTattooSet.Filter(pawn, __result, type); }
    }

    [HarmonyPatch(typeof(TWLK_TiantuStyleUtility), nameof(TWLK_TiantuStyleUtility.EnforceStyle))]
    public static class TWLK_Patch_TattooSetLifecycle
    {
        public static void Postfix(Pawn pawn) => TWLK_TiantuTattooSet.Enforce(pawn);
    }

    // Use the actual Tiantu body UV and authored colors; the vanilla human mask
    // and skin tint would shift/crop the small-abdomen marks or recolor them.
    [HarmonyPatch(typeof(TattooDef), nameof(TattooDef.GraphicFor))]
    public static class TWLK_Patch_TattooSetGraphic
    {
        public static bool Prefix(TattooDef __instance, Pawn pawn, ref Graphic __result)
        {
            if (!TWLK_TiantuTattooSet.Own(__instance)) return true;
            __result = TWLK_TiantuUtility.IsTiantuPawn(pawn)
                ? GraphicDatabase.Get<Graphic_Multi>(__instance.texPath, ShaderDatabase.Cutout, Vector2.one, Color.white)
                : null;
            return false;
        }
    }
}
