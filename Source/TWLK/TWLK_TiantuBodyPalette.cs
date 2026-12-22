using HarmonyLib;
using UnityEngine;
using Verse;

namespace TWLK
{
    // The body is a complete painted surface, like the current authored face.
    // Reusing the skin-tint shader gives its warm shadows a different palette
    // from the face. Keep normal Cutout lighting and the texture's own RGB.
    [HarmonyPatch(typeof(PawnRenderNode_Body), nameof(PawnRenderNode_Body.GraphicFor))]
    public static class TWLK_Patch_AuthoredTiantuBodyPalette
    {
        // Run after the ordinary-body selector has resolved the official path.
        [HarmonyPriority(int.MinValue)]
        public static void Postfix(Pawn pawn, ref Graphic __result)
        {
            if (TWLK_TiantuProfiles.Race(pawn) == null || __result == null || pawn.Dead ||
                pawn.Drawer.renderer.CurRotDrawMode != RotDrawMode.Fresh ||
                __result.path != "Things/Pawn/Tiantu/Bodies/TusiYuanBody" ||
                __result.Shader != ShaderDatabase.CutoutSkin)
                return;

            // GetColoredVersion retains the graphic path, geometry/draw size
            // and secondary color. Other bodies and special skin shaders keep
            // their existing behavior, as do corpses and dessicated graphics.
            __result = __result.GetColoredVersion(ShaderDatabase.Cutout, Color.white, __result.colorTwo);
        }
    }
}
