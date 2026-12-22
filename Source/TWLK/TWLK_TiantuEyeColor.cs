using System;
using RimWorld;
using UnityEngine;
using Verse;

namespace TWLK
{
    // Legacy color entry points remain available for external layered FaceDefs.
    // Built-in complete eye styles retain their source colors and highlights.
    public static class TWLK_TiantuEyeColor
    {
        public static Color Sanitize(Color value)
        {
            if (float.IsNaN(value.r) || float.IsNaN(value.g) || float.IsNaN(value.b) ||
                float.IsInfinity(value.r) || float.IsInfinity(value.g) || float.IsInfinity(value.b)) return Color.white;
            return new Color(Mathf.Clamp01(value.r), Mathf.Clamp01(value.g), Mathf.Clamp01(value.b), 1f);
        }

        public static void Apply(Pawn pawn, Color value)
        {
            TWLK_TiantuFaceDef face = TWLK_TiantuOrdinaryFaceUtility.Face(pawn);
            if (TWLK_TiantuEyeStyles.Enabled(face) ||
                !TWLK_TiantuOrdinaryFaceUtility.SupportsLayeredFace(pawn) ||
                face?.separatedEyeColors != true) return;
            TWLK_TiantuOrdinaryFaceUtility.EnsureAppearance(pawn);
            Comp_TWLK_Tiantu state = pawn.GetComp<Comp_TWLK_Tiantu>();
            if (state == null) return;
            value = Sanitize(value);
            if (state.irisColor == value && state.pupilColor == Color.black) return;
            state.irisColor = value;
            state.pupilColor = Color.black;
            Dirty(pawn);
        }

        private static void Dirty(Pawn pawn)
        {
            pawn.Drawer?.renderer?.SetAllGraphicsDirty();
            PortraitsCache.SetDirty(pawn);
        }

    }
}
