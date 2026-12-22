using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace TWLK
{
    public static class TWLK_TiantuVisualUtility
    {
        private static readonly MethodInfo OverwriteColorChannel = AccessTools.Method(
            "AlienRace.AlienPartGenerator+AlienComp:OverwriteColorChannel");
        private static readonly Type AlienCompType = OverwriteColorChannel?.DeclaringType;
        private static bool warnedMissingOverwriteColorChannel;

        // 本方法在读档 PostLoadInit 与 pawn 生成路径上被调用，任何异常都会中断
        // 存档加载或事件生成，因此 HAR 通道只做可选增强：反射缺失（HAR API
        // 变更）或目标 pawn 没有 AlienComp（非标准生成路径）时跳过通道覆写，
        // 始终写入原版颜色。
        public static void ApplyInitialColors(Pawn pawn, TWLK_TiantuAppearanceDef appearance, bool preserveHair = false)
        {
            if (pawn?.story == null || appearance == null)
            {
                return;
            }

            // HAR caches colors before the final race genes and character profile are applied.
            Color skinColor = appearance.randomSkinColor
                ? pawn.genes?.GetMelaninGene()?.skinColorBase ?? appearance.skinColor
                : appearance.skinColor;
            bool restoreHair = !preserveHair || TWLK_TiantuColorPolicy.TryGetBaseHairColor(pawn, out _);
            Color hairColor = preserveHair && TWLK_TiantuColorPolicy.TryGetBaseHairColor(pawn, out Color savedHair)
                ? savedHair
                : TWLK_TiantuAppearanceChoice.InitialHairColor(pawn, appearance);

            if (AlienCompType == null)
            {
                if (!warnedMissingOverwriteColorChannel)
                {
                    warnedMissingOverwriteColorChannel = true;
                    Log.Warning(
                        "[TWLK] 找不到 HAR 的 OverwriteColorChannel，" +
                        "跳过颜色通道覆写，仅写入原版颜色。");
                }
            }
            else
            {
                ThingComp alien = null;
                for (int i = 0; i < pawn.AllComps.Count; i++)
                {
                    ThingComp comp = pawn.AllComps[i];
                    if (AlienCompType.IsInstanceOfType(comp))
                    {
                        alien = comp;
                        break;
                    }
                }

                if (alien == null)
                {
                    if (TWLK_TiantuUtility.DebugLogging)
                    {
                        Log.Warning(
                            "[TWLK] pawn 没有 HAR AlienComp，跳过颜色通道覆写。pawn=" +
                            pawn.LabelShort);
                    }
                }
                else
                {
                    try
                    {
                        OverwriteColorChannel.Invoke(alien, new object[] { "skinBase", skinColor, null });
                        OverwriteColorChannel.Invoke(alien, new object[] { "skin", skinColor, null });
                        if (restoreHair) OverwriteColorChannel.Invoke(alien, new object[] { "hair", hairColor, null });
                    }
                    catch (Exception ex)
                    {
                        if (TWLK_TiantuUtility.DebugLogging)
                        {
                            Log.Warning(
                                "[TWLK] HAR 颜色通道覆写失败。pawn=" +
                                pawn.LabelShort +
                                "\n" +
                                ex);
                        }
                    }
                }
            }

            pawn.story.SkinColorBase = skinColor;
            pawn.story.skinColorOverride = null;
            if (restoreHair) pawn.story.HairColor = hairColor;
        }

        public static void EnsureTiantuVisualData(Pawn pawn)
        {
            if (pawn == null || pawn.story == null)
            {
                return;
            }

            if (!TWLK_TiantuUtility.IsTiantuPawn(pawn))
            {
                return;
            }

            EnsureBodyType(pawn);
            EnsureHeadType(pawn);
            EnsureHairDef(pawn);
            TWLK_FacialAnimationCompat.EnsureComponents(pawn);

            try
            {
                pawn.Drawer?.renderer?.SetAllGraphicsDirty();
            }
            catch (Exception ex)
            {
                if (TWLK_TiantuUtility.DebugLogging)
                {
                    Log.Warning(
                        "[TWLK] 刷新天菟图像失败。pawn=" +
                        pawn.LabelShort +
                        "\n" +
                        ex
                    );
                }
            }
        }

        private static void EnsureBodyType(Pawn pawn)
        {
            if (pawn?.story == null || pawn.story.bodyType != null)
            {
                return;
            }

            BodyTypeDef bodyTypeDef =
                TWLK_TiantuProfiles.Appearance(pawn)?.bodyType ??
                DefDatabase<BodyTypeDef>.GetNamedSilentFail("Female") ??
                DefDatabase<BodyTypeDef>.GetNamedSilentFail("Thin") ??
                DefDatabase<BodyTypeDef>.AllDefsListForReading
                    .FirstOrDefault(def => def != null);

            if (bodyTypeDef != null)
            {
                pawn.story.bodyType = bodyTypeDef;
            }
            else
            {
                Log.Warning("[TWLK] 找不到可用的 BodyTypeDef。");
            }
        }

        private static void EnsureHeadType(Pawn pawn)
        {
            if (pawn?.story == null || pawn.story.headType != null)
            {
                return;
            }

            HeadTypeDef headTypeDef =
                TWLK_TiantuProfiles.Appearance(pawn)?.headType ??
                DefDatabase<HeadTypeDef>.GetNamedSilentFail("Female_AverageNormal") ??
                DefDatabase<HeadTypeDef>.GetNamedSilentFail("Female_NarrowNormal") ??
                DefDatabase<HeadTypeDef>.GetNamedSilentFail("Female_AverageWide") ??
                DefDatabase<HeadTypeDef>.GetNamedSilentFail("Female_NarrowPointy") ??
                DefDatabase<HeadTypeDef>.AllDefsListForReading
                    .FirstOrDefault(def => def != null);

            if (headTypeDef != null)
            {
                pawn.story.headType = headTypeDef;
            }
            else
            {
                Log.Warning("[TWLK] 找不到可用的 HeadTypeDef。");
            }
        }

        private static void EnsureHairDef(Pawn pawn)
        {
            HairDef current = pawn?.story == null ? null : pawn.story.hairDef;
            if (current != null && TWLK_TiantuHairUtility.CanUseHair(pawn, current))
            {
                return;
            }

            // 只允许天菟发型；不再回退到原版发型。
            HairDef hairDef =
                TWLK_TiantuProfiles.Appearance(pawn)?.hair ??
                TWLK_TiantuHairUtility.FirstTiantuHair();

            if (hairDef != null)
            {
                pawn.story.hairDef = hairDef;
            }
            else
            {
                Log.Warning("[TWLK] 找不到可用的 HairDef。");
            }
        }
    }
}
