using System;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace TWLK
{
    public static class TWLK_NoRotForTiantu
    {
        public static void ApplyPatches(Harmony harmony)
        {
            if (harmony == null)
            {
                Log.Error("[TWLK] 无法加载菟丝鹓尸体防腐补丁：Harmony 实例为空。");
                return;
            }

            // 1.7 routes both interval and rare ticking through this exact
            // core. Patch it once so alternate scheduling cannot bypass rot.
            bool protectedTick = PatchDeclaredPrefixIfExists(harmony, typeof(CompRottable),
                "TickInterval", nameof(SkipRotForTiantuCorpse), typeof(int));
            if (!protectedTick)
            {
                bool interval = PatchDeclaredPrefixIfExists(harmony, typeof(CompRottable),
                    "CompTickInterval", nameof(SkipRotForTiantuCorpse), typeof(int));
                bool rare = PatchDeclaredPrefixIfExists(harmony, typeof(CompRottable),
                    "CompTickRare", nameof(SkipRotForTiantuCorpse));
                bool longer = PatchDeclaredPrefixIfExists(harmony, typeof(CompRottable),
                    "CompTickLong", nameof(SkipRotForTiantuCorpse));
                protectedTick = interval || rare || longer;
            }
            if (!protectedTick)
                throw new MissingMethodException("No supported CompRottable rot ticking entry; Tiantu corpse protection is unavailable, not silently assumed.");
            PatchDeclaredPostfixIfExists(harmony, typeof(CompRottable),
                "CompInspectStringExtra", nameof(HideRotInspectStringForTiantuCorpse));
        }

        private static bool PatchDeclaredPrefixIfExists(Harmony harmony, Type targetType,
            string targetMethodName, string prefixMethodName, params Type[] parameters)
        {
            MethodInfo target = TWLK_PatchSafety.ExactMethod(targetType, targetMethodName, typeof(void), parameters);
            if (target == null) return false;
            MethodInfo prefix = AccessTools.Method(typeof(TWLK_NoRotForTiantu), prefixMethodName);
            if (prefix == null) throw new MissingMethodException(typeof(TWLK_NoRotForTiantu).FullName, prefixMethodName);
            harmony.Patch(target, prefix: new HarmonyMethod(prefix));
            Log.Message("[TWLK] Corpse rot protection entry: " + target);
            return true;
        }

        private static void PatchDeclaredPostfixIfExists(
            Harmony harmony,
            Type targetType,
            string targetMethodName,
            string postfixMethodName)
        {
            MethodInfo targetMethod =
                TWLK_PatchSafety.ExactMethod(targetType, targetMethodName, typeof(string), Type.EmptyTypes);

            if (targetMethod == null)
            {
                return;
            }

            MethodInfo postfixMethod =
                AccessTools.Method(typeof(TWLK_NoRotForTiantu), postfixMethodName);

            if (postfixMethod == null)
            {
                Log.Error(
                    "[TWLK] 未找到 Postfix 方法: " +
                    typeof(TWLK_NoRotForTiantu).FullName + "." + postfixMethodName
                );
                return;
            }

            harmony.Patch(
                targetMethod,
                postfix: new HarmonyMethod(postfixMethod)
            );
        }

        public static bool SkipRotForTiantuCorpse(CompRottable __instance)
        {
            if (__instance == null || !IsTiantuCorpse(__instance.parent))
            {
                return true;
            }

            __instance.RotProgress = 0f;
            return false;
        }

        public static void HideRotInspectStringForTiantuCorpse(
            CompRottable __instance,
            ref string __result)
        {
            if (__instance == null || !IsTiantuCorpse(__instance.parent))
            {
                return;
            }

            __instance.RotProgress = 0f;
            __result = string.Empty;
        }

        private static bool IsTiantuCorpse(Thing thing)
        {
            Corpse corpse = thing as Corpse;

            if (corpse == null || corpse.InnerPawn == null)
            {
                return false;
            }

            return TWLK_TiantuUtility.IsTiantuPawn(corpse.InnerPawn);
        }
    }
}
