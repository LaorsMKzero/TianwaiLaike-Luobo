using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace TWLK
{
    /// <summary>
    /// 内衣基础魅力在 XML equippedStatOffsets。
    /// 未穿【身体】/【外甲】时额外加成（只穿内衣或内衣+腿袜等）。
    /// </summary>
    public static class TWLK_TiantuUnderwearBeautyUtility
    {
        // The bare-body bonus brings total beauty to +1 instead of stacking on top of it.
        public const float ExtraBeautyWhenOuterBare = 0.5f;
        public const float SwimsuitExtraBeautyWhenOuterBare = 0.5f;

        private static readonly HashSet<string> UnderwearDefs = new HashSet<string>
        {
            "TWLK_Apparel_WhiteUnderwear",
            "TWLK_Apparel_BlackUnderwear",
            "TWLK_Apparel_Swimsuit"
        };

        public static bool IsWearingTiantuUnderwear(Pawn pawn)
        {
            if (pawn?.apparel?.WornApparel == null)
            {
                return false;
            }

            foreach (Apparel apparel in pawn.apparel.WornApparel)
            {
                if (apparel?.def != null && UnderwearDefs.Contains(apparel.def.defName))
                {
                    return true;
                }
            }

            return false;
        }

        public static bool HasOuterBodyClothing(Pawn pawn)
        {
            if (pawn?.apparel?.WornApparel == null)
            {
                return false;
            }

            foreach (Apparel apparel in pawn.apparel.WornApparel)
            {
                if (apparel?.def?.apparel?.layers == null)
                {
                    continue;
                }

                foreach (ApparelLayerDef layer in apparel.def.apparel.layers)
                {
                    if (layer == null)
                    {
                        continue;
                    }

                    if (layer.defName == "TWLK_TorsoClothing" ||
                        layer.defName == "TWLK_InnerArmor" ||
                        layer.defName == "TWLK_OuterArmor" ||
                        layer.defName == "Middle" ||
                        layer.defName == "Shell")
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        public static float GetExtraBeauty(Pawn pawn)
        {
            if (pawn == null || !TWLK_TiantuUtility.IsTiantuPawn(pawn))
            {
                return 0f;
            }

            if (!IsWearingTiantuUnderwear(pawn))
            {
                return 0f;
            }

            if (HasOuterBodyClothing(pawn))
            {
                return 0f;
            }

            foreach (Apparel apparel in pawn.apparel.WornApparel)
            {
                if (apparel?.def?.defName == "TWLK_Apparel_Swimsuit")
                {
                    return SwimsuitExtraBeautyWhenOuterBare;
                }
            }

            return ExtraBeautyWhenOuterBare;
        }
    }

    [HarmonyPatch(typeof(StatWorker), nameof(StatWorker.GetValueUnfinalized))]
    public static class TWLK_Patch_PawnBeauty_UnderwearBonus
    {
        public static void Postfix(StatRequest req, bool applyPostProcess, ref float __result, StatDef ___stat)
        {
            if (___stat != StatDefOf.PawnBeauty)
            {
                return;
            }

            if (!req.HasThing)
            {
                return;
            }

            Pawn pawn = req.Thing as Pawn;
            if (pawn == null)
            {
                return;
            }

            __result += TWLK_TiantuUnderwearBeautyUtility.GetExtraBeauty(pawn);
        }
    }
}
