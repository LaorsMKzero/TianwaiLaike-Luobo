using System;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;
using Verse;

namespace TWLK
{
    // Optional player-selected multipliers. Missing data keeps the authored palette.
    // Stored on the existing Tiantu comp through its Scribe callback; no race-wide defaults change.
    public sealed class TWLK_TiantuCosmeticColors : IExposable
    {
        public Color skin = Color.white, eyes = Color.white, brows = Color.white;
        public Color ears = Color.white, tail = Color.white, antenna = Color.white;
        public void ExposeData()
        {
            Scribe_Values.Look(ref skin, "skin", Color.white);
            Scribe_Values.Look(ref eyes, "eyes", Color.white);
            Scribe_Values.Look(ref brows, "brows", Color.white);
            Scribe_Values.Look(ref ears, "ears", Color.white);
            Scribe_Values.Look(ref tail, "tail", Color.white);
            Scribe_Values.Look(ref antenna, "antenna", Color.white);
            if (Scribe.mode == LoadSaveMode.PostLoadInit) Sanitize();
        }
        public TWLK_TiantuCosmeticColors Copy() => (TWLK_TiantuCosmeticColors)MemberwiseClone();
        public void Sanitize()
        {
            skin = TWLK_TiantuEyeColor.Sanitize(skin); eyes = TWLK_TiantuEyeColor.Sanitize(eyes);
            brows = TWLK_TiantuEyeColor.Sanitize(brows); ears = TWLK_TiantuEyeColor.Sanitize(ears);
            tail = TWLK_TiantuEyeColor.Sanitize(tail); antenna = TWLK_TiantuEyeColor.Sanitize(antenna);
        }
    }

    public static class TWLK_TiantuCosmetics
    {
        internal static readonly int ImmediateTint = Shader.PropertyToID("_TWLK_CustomCosmeticTint");
        private sealed class Slot { public Slot() { } internal TWLK_TiantuCosmeticColors colors; }
        private static readonly ConditionalWeakTable<Comp_TWLK_Tiantu, Slot> colors =
            new ConditionalWeakTable<Comp_TWLK_Tiantu, Slot>();
        public static TWLK_TiantuCosmeticColors Get(Pawn pawn)
        {
            var comp = pawn?.TryGetComp<Comp_TWLK_Tiantu>();
            return comp != null && colors.TryGetValue(comp, out Slot slot) ? slot.colors : null;
        }
        public static void Set(Pawn pawn, TWLK_TiantuCosmeticColors selection)
        {
            if (!TWLK_TiantuUtility.IsTiantuPawn(pawn) || selection == null) return;
            selection = selection.Copy(); selection.Sanitize();
            colors.GetOrCreateValue(pawn.GetComp<Comp_TWLK_Tiantu>()).colors = selection;
        }
        internal static void Expose(Comp_TWLK_Tiantu comp)
        {
            colors.TryGetValue(comp, out Slot slot);
            TWLK_TiantuCosmeticColors value = slot?.colors;
            Scribe_Deep.Look(ref value, "TWLK_customCosmeticColors");
            if (value != null) colors.GetOrCreateValue(comp).colors = value;
        }
        // No textures/materials are generated, and no cache grows with slider movement.
        internal static void Apply(PawnRenderNode node, Material material, PawnDrawParms parms, MaterialPropertyBlock block)
        {
            if (block == null || material == null || parms.Statue || parms.rotDrawMode != RotDrawMode.Fresh) return;
            var selection = Get(parms.pawn);
            if (selection == null || !TWLK_TiantuUtility.IsTiantuPawn(parms.pawn)) return;
            string label = node.Props?.debugLabel;
            Color tint;
            if (node is PawnRenderNode_Body || node is PawnRenderNode_Head ||
                label == "TWLK Ordinary FA Head" || label == "TWLK Ordinary Lid" ||
                label == "TWLK Ordinary FA Lid" || label == "TWLK Ordinary Mouth" ||
                label == "TWLK Ordinary FA Mouth" || label?.StartsWith("TWLK Ordinary Left") == true ||
                label?.StartsWith("TWLK Ordinary Right") == true) tint = selection.skin;
            else if (label?.Contains("RabbitEar") == true) tint = selection.ears;
            else if (label == "TiantuRabbitTail") tint = selection.tail;
            else if (label?.Contains("CrystalHorn") == true) tint = selection.antenna;
            else if (label == "TWLK Ordinary Pupil" || label == "TWLK Ordinary Iris" ||
                label == "TWLK Ordinary FA Pupil" || label == "TWLK Ordinary FA Iris") tint = selection.eyes;
            else if (label == "TWLK Ordinary Brow" || label == "TWLK Ordinary FA Brow") tint = selection.brows;
            else return;
            block.SetColor(ShaderPropertyIDs.Color, parms.tint * material.color * tint);
            if (parms.DrawNow && tint != Color.white) block.SetFloat(ImmediateTint, 1f);
        }
    }

    [HarmonyPatch(typeof(Comp_TWLK_Tiantu), nameof(Comp_TWLK_Tiantu.PostExposeData))]
    public static class TWLK_Patch_CosmeticColorSave
    {
        public static void Postfix(Comp_TWLK_Tiantu __instance) => TWLK_TiantuCosmetics.Expose(__instance);
    }
    [HarmonyPatch(typeof(PawnRenderNodeWorker), nameof(PawnRenderNodeWorker.GetMaterialPropertyBlock))]
    public static class TWLK_Patch_CosmeticColorDraw
    {
        public static void Postfix(PawnRenderNode node, Material material, PawnDrawParms parms, MaterialPropertyBlock __result) =>
            TWLK_TiantuCosmetics.Apply(node, material, parms, __result);
    }
    // Vanilla immediate drawing ignores property blocks (portraits and chamber previews).
    // Scope the multiplier to this one synchronous draw; always restore shared material.
    [HarmonyPatch(typeof(GenDraw), nameof(GenDraw.DrawMeshNowOrLater),
        new[] { typeof(Mesh), typeof(Matrix4x4), typeof(Material), typeof(bool), typeof(MaterialPropertyBlock) })]
    public static class TWLK_Patch_CosmeticColorImmediate
    {
        public static void Prefix(Material mat, bool drawNow, MaterialPropertyBlock properties, out Color? __state)
        {
            __state = null;
            if (!drawNow || mat == null || properties == null ||
                properties.GetFloat(TWLK_TiantuCosmetics.ImmediateTint) != 1f) return;
            __state = mat.color;
            mat.color = properties.GetColor(ShaderPropertyIDs.Color);
        }
        public static void Finalizer(Material mat, Color? __state)
        {
            if (__state.HasValue && mat != null) mat.color = __state.Value;
        }
    }
}
