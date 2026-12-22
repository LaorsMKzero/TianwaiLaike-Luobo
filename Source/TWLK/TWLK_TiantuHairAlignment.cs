using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using Verse;

namespace TWLK
{
    // Values affect only this HairDef's selected views. The Head parent keeps
    // its existing scale and the face, ears and antennae keep their transforms.
    public sealed class TWLK_TiantuHairAlignment : DefModExtension
    {
        public Vector2 sideScale = Vector2.one;
        public Vector2 sideOffset = Vector2.zero;
        public Vector2 northOffset = Vector2.zero;

        public override IEnumerable<string> ConfigErrors()
        {
            if (!Finite(sideScale.x) || !Finite(sideScale.y) ||
                sideScale.x <= 0f || sideScale.y <= 0f)
            {
                yield return "TWLK hair sideScale must contain finite positive values.";
            }

            if (!Finite(sideOffset.x) || !Finite(sideOffset.y))
            {
                yield return "TWLK hair sideOffset must contain finite values.";
            }

            if (!Finite(northOffset.x) || !Finite(northOffset.y))
            {
                yield return "TWLK hair northOffset must contain finite values.";
            }
        }

        private static bool Finite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }

    internal static class TWLK_TiantuHairAlignmentUtility
    {
        internal static TWLK_TiantuHairAlignment For(PawnRenderNode node, PawnDrawParms parms)
        {
            // These workers also run for unrelated nodes. Reject them before
            // looking up race or HairDef extensions.
            if ((!parms.facing.IsHorizontal && parms.facing != Rot4.North) ||
                !(node is PawnRenderNode_Hair) ||
                !TWLK_TiantuUtility.IsTiantuPawn(parms.pawn))
            {
                return null;
            }

            return parms.pawn.story?.hairDef?.GetModExtension<TWLK_TiantuHairAlignment>();
        }
    }

    [HarmonyPatch(typeof(PawnRenderNodeWorker), nameof(PawnRenderNodeWorker.ScaleFor))]
    public static class TWLK_Patch_TiantuHairAlignmentScale
    {
        public static void Postfix(PawnRenderNode node, PawnDrawParms parms, ref Vector3 __result)
        {
            TWLK_TiantuHairAlignment alignment = TWLK_TiantuHairAlignmentUtility.For(node, parms);
            if (alignment == null || !parms.facing.IsHorizontal)
            {
                return;
            }

            __result.x *= alignment.sideScale.x;
            __result.z *= alignment.sideScale.y;
        }
    }

    [HarmonyPatch(typeof(PawnRenderNodeWorker), nameof(PawnRenderNodeWorker.OffsetFor))]
    public static class TWLK_Patch_TiantuHairAlignmentOffset
    {
        public static void Postfix(PawnRenderNode node, PawnDrawParms parms, ref Vector3 __result)
        {
            TWLK_TiantuHairAlignment alignment = TWLK_TiantuHairAlignmentUtility.For(node, parms);
            if (alignment == null)
            {
                return;
            }

            // East and West share mirrored art, so forward shifts mirror too.
            Vector2 offset = parms.facing == Rot4.North ? alignment.northOffset : alignment.sideOffset;
            __result.x += parms.facing == Rot4.West ? -offset.x : offset.x;
            __result.z += offset.y;
        }
    }
}
