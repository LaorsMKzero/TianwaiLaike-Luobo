using System.Collections.Generic;
using System;
using System.Linq.Expressions;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace TWLK
{
    public static class TWLK_TiantuColorPolicy
    {
        private static readonly FieldInfo baseHairColor = AccessTools.Field(typeof(Pawn_StoryTracker), "hairColor");

        // The public getter includes corpse/mutant display transforms. Never use
        // it to persist a dye or repair a HAR base-color channel.
        public static bool TryGetBaseHairColor(Pawn pawn, out Color color)
        {
            color = Color.white;
            if (pawn?.story == null) return false;
            try
            {
                if (baseHairColor?.FieldType == typeof(Color))
                {
                    color = (Color)baseHairColor.GetValue(pawn.story);
                    return true;
                }
            }
            catch (Exception ex)
            {
                Log.WarningOnce("[TWLK] Cannot read saved hair base color; retaining existing channels. " + ex.GetType().Name, 168023901);
                return false;
            }
            Log.WarningOnce("[TWLK] Pawn_StoryTracker.hairColor field unavailable; retaining existing channels instead of saving a transformed display color.", 168023902);
            return false;
        }

        public static void RestoreBaseHairColor(Pawn pawn, Color color)
        {
            if (LockedAppearance(pawn) == null || !TryGetBaseHairColor(pawn, out Color current) || current == color) return;
            // RenderCache already dirties its tree. Restore storage directly so
            // its temporary preview cannot recursively dirty the portrait cache.
            try { baseHairColor.SetValue(pawn.story, color); }
            catch (Exception ex)
            {
                Log.WarningOnce("[TWLK] Cannot restore portrait hair snapshot. " + ex.GetType().Name, 168023904);
                return;
            }
            TWLK_Patch_LinkedHairColorRefresh.Synchronize(pawn);
        }

        public static TWLK_TiantuAppearanceDef LockedAppearance(Pawn pawn)
        {
            if (!TWLK_TiantuUtility.IsTiantuPawn(pawn)) return null;
            // Skin retains the authored default palette. Hair and iris are
            // separately editable; the pupil/highlight remain fixed artwork.
            return TWLK_TiantuProfiles.HasTusiYuanProfile(pawn)
                ? TWLK_TiantuProfiles.Appearance(pawn)
                : TWLK_TiantuProfiles.Race(pawn)?.defaultAppearance;
        }

        public static void RestoreEyeColors(Pawn pawn)
        {
            if (!TWLK_TiantuOrdinaryFaceUtility.SupportsLayeredFace(pawn)) return;
            Comp_TWLK_Tiantu state = pawn.TryGetComp<Comp_TWLK_Tiantu>();
            TWLK_TiantuAppearanceDef appearance = LockedAppearance(pawn);
            if (state?.face == null || appearance == null) return;
            // Retain a player's saved iris dye. Only malformed values and the
            // fixed pupil channel are repaired; refresh/load never rerolls eyes.
            state.irisColor = TWLK_TiantuEyeColor.Sanitize(state.irisColor);
            state.pupilColor = Color.black;
        }

        public static bool DrawColorControls(Pawn pawn, Rect rect)
        {
            if (LockedAppearance(pawn) == null) return true;
            Widgets.Label(new Rect(rect.x, rect.y, rect.width, 46f), "TWLK_EyeStyle_SkinFixed".Translate());
            return false;
        }
    }

    [HarmonyPatch(typeof(TWLK_TiantuOrdinaryFaceUtility), nameof(TWLK_TiantuOrdinaryFaceUtility.EnsureAppearance))]
    public static class TWLK_Patch_FixedAppearanceEyeColors
    {
        public static void Postfix(Pawn pawn)
        {
            TWLK_TiantuColorPolicy.RestoreEyeColors(pawn);
        }
    }

    [HarmonyPatch(typeof(Comp_TWLK_OrdinaryFace), nameof(Comp_TWLK_OrdinaryFace.Refresh))]
    public static class TWLK_Patch_FixedAppearanceEyeRefresh
    {
        public static void Prefix(Comp_TWLK_OrdinaryFace __instance)
        {
            Pawn pawn = __instance.parent as Pawn;
            if (!TWLK_TiantuOrdinaryFaceUtility.SupportsLayeredFace(pawn)) return;
            Comp_TWLK_Tiantu state = pawn.TryGetComp<Comp_TWLK_Tiantu>();
            if (state?.face == null ||
                (state.irisColor == TWLK_TiantuEyeColor.Sanitize(state.irisColor) && state.pupilColor == Color.black)) return;
            TWLK_TiantuColorPolicy.RestoreEyeColors(pawn);
            pawn.Drawer?.renderer?.SetAllGraphicsDirty();
            PortraitsCache.SetDirty(pawn);
        }
    }

    [HarmonyPatch]
    public static class TWLK_Patch_FixedAppearanceColorGetters
    {
        public static IEnumerable<MethodBase> TargetMethods()
        {
            // 字符串字面量反射没有编译期校验：目标缺失时跳过该补丁，避免
            // PatchAll 整体失败、后续补丁全部失册。
            MethodInfo skinColor = AccessTools.PropertyGetter(typeof(Pawn_StoryTracker), "SkinColor");
            MethodInfo skinColorBase = AccessTools.PropertyGetter(typeof(Pawn_StoryTracker), "SkinColorBase");
            if (skinColor != null) yield return skinColor;
            if (skinColorBase != null) yield return skinColorBase;
        }

        public static bool Prefix(Pawn ___pawn, MethodBase __originalMethod, ref Color __result)
        {
            TWLK_TiantuAppearanceDef appearance = TWLK_TiantuColorPolicy.LockedAppearance(___pawn);
            if (appearance == null) return true;
            __result = appearance.skinColor;
            return false;
        }
    }

    [HarmonyPatch]
    public static class TWLK_Patch_FixedAppearanceColorSetters
    {
        public static IEnumerable<MethodBase> TargetMethods()
        {
            MethodInfo skinColorBase = AccessTools.PropertySetter(typeof(Pawn_StoryTracker), "SkinColorBase");
            if (skinColorBase != null) yield return skinColorBase;
        }

        public static void Prefix(Pawn ___pawn, MethodBase __originalMethod, ref Color __0)
        {
            TWLK_TiantuAppearanceDef appearance = TWLK_TiantuColorPolicy.LockedAppearance(___pawn);
            if (appearance != null)
                __0 = appearance.skinColor;
        }
    }

    // All four hair-linked parts cache graphics. Rebuild them together after a
    // story/editor/HAR hair change rather than leaving old brow frames behind.
    [HarmonyPatch(typeof(Pawn_StoryTracker), "set_HairColor")]
    public static class TWLK_Patch_LinkedHairColorRefresh
    {
        [ThreadStatic] private static bool synchronizing;
        private static readonly MethodInfo overwrite = AccessTools.Method(
            "AlienRace.AlienPartGenerator+AlienComp:OverwriteColorChannel");
        public static void Postfix(Pawn ___pawn)
        {
            if (TWLK_TiantuColorPolicy.LockedAppearance(___pawn) == null || synchronizing) return;
            Synchronize(___pawn);
            ___pawn.Drawer?.renderer?.SetAllGraphicsDirty();
            PortraitsCache.SetDirty(___pawn);
        }

        internal static void Synchronize(Pawn ___pawn)
        {
            if (TWLK_TiantuColorPolicy.LockedAppearance(___pawn) == null || synchronizing) return;
            try
            {
                synchronizing = true;
                if (overwrite != null && TWLK_TiantuColorPolicy.TryGetBaseHairColor(___pawn, out Color baseColor))
                    foreach (ThingComp comp in ___pawn.AllComps)
                        if (overwrite.DeclaringType.IsInstanceOfType(comp))
                        {
                            overwrite.Invoke(comp, new object[] { "hair", baseColor, Color.clear });
                            break;
                        }
            }
            catch (Exception ex)
            {
                Log.WarningOnce("[TWLK] HAR hair synchronization failed; original hair edit retained. " + ex.GetType().Name, 168023903);
            }
            finally { synchronizing = false; }
        }
    }

    // HAR UpdateColors reads a display getter and feeds it back into storage.
    // Limit raw reads to its current pawn and call scope; ordinary rendering
    // still receives vanilla corpse/mutant color transforms.
    [HarmonyPatch]
    public static class TWLK_Patch_HarHairBaseReadback
    {
        [ThreadStatic] private static List<Pawn> scopes;
        public static IEnumerable<MethodBase> TargetMethods()
        {
            MethodInfo target = AccessTools.Method("AlienRace.AlienPartGenerator+AlienComp:UpdateColors");
            if (target != null) yield return target;
        }
        public static void Prefix(ThingComp __instance, out int __state)
        {
            __state = scopes?.Count ?? 0;
            Pawn pawn = __instance.parent as Pawn;
            if (TWLK_TiantuColorPolicy.LockedAppearance(pawn) != null)
            {
                if (scopes == null) scopes = new List<Pawn>();
                scopes.Add(pawn);
            }
        }
        public static Exception Finalizer(Exception __exception, int __state)
        {
            if (scopes != null && scopes.Count > __state) scopes.RemoveRange(__state, scopes.Count - __state);
            return __exception;
        }
        public static bool IsReadingBase(Pawn pawn) => scopes != null && scopes.Count > 0 && scopes[scopes.Count - 1] == pawn;
    }

    [HarmonyPatch(typeof(Pawn_StoryTracker), "get_HairColor")]
    public static class TWLK_Patch_HarScopedBaseHairGetter
    {
        public static bool Prefix(Pawn ___pawn, ref Color __result)
        {
            if (!TWLK_Patch_HarHairBaseReadback.IsReadingBase(___pawn) ||
                !TWLK_TiantuColorPolicy.TryGetBaseHairColor(___pawn, out Color color)) return true;
            __result = color;
            return false;
        }
    }

    [HarmonyPatch(typeof(PawnRenderer), "RenderCache")]
    public static class TWLK_Patch_PreviewHairBaseSnapshot
    {
        private static readonly FieldInfo pawnField = AccessTools.Field(typeof(PawnRenderer), "pawn");
        public sealed class Snapshot { internal Pawn pawn; internal Color color; }
        public static void Prefix(PawnRenderer __instance, Color? overrideHairColor, out Snapshot __state)
        {
            __state = null;
            if (!overrideHairColor.HasValue || pawnField?.FieldType != typeof(Pawn)) return;
            Pawn pawn = pawnField.GetValue(__instance) as Pawn;
            if (TWLK_TiantuColorPolicy.LockedAppearance(pawn) != null &&
                TWLK_TiantuColorPolicy.TryGetBaseHairColor(pawn, out Color color))
                __state = new Snapshot { pawn = pawn, color = color };
        }
        public static Exception Finalizer(Exception __exception, Snapshot __state)
        {
            if (__state != null) TWLK_TiantuColorPolicy.RestoreBaseHairColor(__state.pawn, __state.color);
            return __exception;
        }
    }

    [HarmonyPatch(typeof(Pawn_StoryTracker), "get_SkinColorOverriden")]
    public static class TWLK_Patch_FixedAppearanceSkinShader
    {
        public static void Postfix(Pawn ___pawn, ref bool __result)
        {
            if (TWLK_TiantuColorPolicy.LockedAppearance(___pawn) != null) __result = false;
        }
    }

    [HarmonyPatch]
    public static class TWLK_Patch_FixedAppearanceHarChannelReads
    {
        private static Action<object, Color> setColors;

        public static IEnumerable<MethodBase> TargetMethods()
        {
            MethodInfo getChannel = AccessTools.Method(
                "AlienRace.AlienPartGenerator+AlienComp:GetChannel");
            if (getChannel == null) yield break;
            // HAR returns its own reference tuple, not System.ValueTuple. Build
            // typed field assignments once, with no HAR dependency or reflection
            // on the render path. Mutating it also repairs the stored channel.
            Type tuple = getChannel.ReturnType;
            FieldInfo first = AccessTools.Field(tuple, "first");
            FieldInfo second = AccessTools.Field(tuple, "second");
            if (tuple.IsValueType || first?.FieldType != typeof(Color) || second?.FieldType != typeof(Color))
            {
                Log.Error("[TWLK] HAR GetChannel tuple changed; fixed color read patch unavailable.");
                yield break;
            }
            var result = Expression.Parameter(typeof(object), "result");
            var color = Expression.Parameter(typeof(Color), "color");
            var typed = Expression.Convert(result, tuple);
            setColors = Expression.Lambda<Action<object, Color>>(Expression.Block(
                Expression.Assign(Expression.Field(typed, first), color),
                Expression.Assign(Expression.Field(typed, second), Expression.Constant(Color.clear)),
                Expression.Empty()), result, color).Compile();
            yield return getChannel;
        }

        public static void Postfix(ThingComp __instance, string __0, object __result)
        {
            if (__result == null || (__0 != "skin" && __0 != "skinBase" && __0 != "hair")) return;
            TWLK_TiantuAppearanceDef appearance = TWLK_TiantuColorPolicy.LockedAppearance(__instance.parent as Pawn);
            if (appearance == null) return;
            if (__0 == "hair")
            {
                if (TWLK_TiantuColorPolicy.TryGetBaseHairColor(__instance.parent as Pawn, out Color hair)) setColors(__result, hair);
            }
            else setColors(__result, appearance.skinColor);
        }
    }

    [HarmonyPatch]
    public static class TWLK_Patch_FixedAppearanceHarChannels
    {
        public static IEnumerable<MethodBase> TargetMethods()
        {
            MethodBase overwrite = AccessTools.Method(
                "AlienRace.AlienPartGenerator+AlienComp:OverwriteColorChannel");
            if (overwrite == null)
            {
                Log.Error(
                    "[TWLK] 找不到 HAR 的 OverwriteColorChannel，" +
                    "外观颜色通道锁定补丁未装载（HAR 版本变更？）。");
                yield break;
            }

            yield return overwrite;
        }

        public static void Prefix(ThingComp __instance, string __0, ref Color? __1, ref Color? __2)
        {
            TWLK_TiantuAppearanceDef appearance =
                TWLK_TiantuColorPolicy.LockedAppearance(__instance.parent as Pawn);
            if (appearance == null) return;
            if (__0 == "skin" || __0 == "skinBase") __1 = appearance.skinColor;
            else if (__0 == "hair")
            {
                Pawn pawn = (Pawn)__instance.parent;
                bool hasBase = TWLK_TiantuColorPolicy.TryGetBaseHairColor(pawn, out Color hair);
                if (__1.HasValue && (!hasBase || hair != __1.Value)) pawn.story.HairColor = __1.Value;
                if (TWLK_TiantuColorPolicy.TryGetBaseHairColor(pawn, out hair)) __1 = hair;
            }
            else return;
            // These authored textures have no secondary dye channel.
            __2 = Color.clear;
        }
    }

    [HarmonyPatch(typeof(Dialog_StylingStation), "DrawHairColors")]
    public static class TWLK_Patch_FixedAppearanceHairControls
    {
        public static bool Prefix(Pawn ___pawn, Rect rect)
        {
            return true; // Vanilla hair swatches remain available; skin palettes stay locked.
        }
    }

    [HarmonyPatch(typeof(Dialog_StylingStation), "get_AllSkinColors")]
    public static class TWLK_Patch_FixedAppearanceSkinPalette
    {
        public static void Postfix(Pawn ___pawn, ref List<Color> __result)
        {
            TWLK_TiantuAppearanceDef appearance = TWLK_TiantuColorPolicy.LockedAppearance(___pawn);
            if (appearance != null) __result = new List<Color> { appearance.skinColor };
        }
    }

    [HarmonyPatch]
    public static class TWLK_Patch_FixedAppearanceHarControls
    {
        public static IEnumerable<MethodBase> TargetMethods()
        {
            MethodBase drawTab = AccessTools.Method("AlienRace.StylingStation:DoChannelInfo");
            if (drawTab == null)
            {
                Log.Error(
                    "[TWLK] 找不到 HAR 的 StylingStation:DoChannelInfo，" +
                    "造型站颜色页锁定补丁未装载（HAR 版本变更？）。");
                yield break;
            }

            yield return drawTab;
        }

        public static bool Prefix(Pawn ___pawn, Rect __0, object __1)
        {
            if (TWLK_TiantuColorPolicy.LockedAppearance(___pawn) == null) return true;
            string channel = AccessTools.Field(__1.GetType(), "name")?.GetValue(__1) as string;
            if (channel == "hair") return true;
            return TWLK_TiantuColorPolicy.DrawColorControls(___pawn, __0);
        }
    }
}
