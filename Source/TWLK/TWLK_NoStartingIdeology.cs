using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace TWLK
{
    /// <summary>
    /// 天菟初始无信仰补丁。
    ///
    /// 目标：
    /// 1. 天菟生成时清空随机信仰。
    /// 2. 天菟未真正生成到地图前，阻止游戏随机给她分配信仰。
    /// 3. 天菟已经在地图上后，允许正常游戏流程改变信仰。
    /// </summary>
    public static class TWLK_TiantuIdeologyUtility
    {
        private static readonly AccessTools.FieldRef<Pawn_IdeoTracker, Pawn> IdeoTrackerPawnField =
            AccessTools.FieldRefAccess<Pawn_IdeoTracker, Pawn>("pawn");

        public static bool ShouldHandleIdeology(Pawn pawn)
        {
            if (pawn == null || pawn.TryGetComp<Comp_TWLK_Tiantu>()?.initialized == true)
            {
                return false;
            }

            if (!ModsConfig.IdeologyActive)
            {
                return false;
            }

            if (!TWLK_TiantuUtility.IsTiantuPawn(pawn))
            {
                return false;
            }

            return true;
        }

        public static void ClearIdeology(Pawn pawn)
        {
            if (!ShouldHandleIdeology(pawn))
            {
                return;
            }

            if (pawn.ideo == null)
            {
                return;
            }

            try
            {
                pawn.ideo.SetIdeo(null);
                return;
            }
            catch (Exception setIdeoException)
            {
                Log.Warning("[TWLK] SetIdeo(null) failed for " + pawn.LabelShortCap + "; using compatibility fallback. " + setIdeoException.Message);
            }

            try
            {
                object tracker = pawn.ideo;
                Type trackerType = tracker.GetType();

                /*
                 * Pawn_IdeoTracker 内部字段通常是：
                 * private Ideo ideo;
                 * private float certainty;
                 *
                 * 不同 RimWorld 小版本或 Mod 环境可能有细微差异，
                 * 所以这里全部用反射兼容处理。
                 */

                FieldInfo ideoField = AccessTools.Field(trackerType, "ideo");
                if (ideoField != null)
                {
                    ideoField.SetValue(tracker, null);
                }

                FieldInfo certaintyField = AccessTools.Field(trackerType, "certainty");
                if (certaintyField != null)
                {
                    certaintyField.SetValue(tracker, 0f);
                }

                FieldInfo certaintyIntField = AccessTools.Field(trackerType, "certaintyInt");
                if (certaintyIntField != null)
                {
                    certaintyIntField.SetValue(tracker, 0f);
                }

                FieldInfo lastCertaintyChangeTickField = AccessTools.Field(trackerType, "lastCertaintyChangeTick");
                if (lastCertaintyChangeTickField != null)
                {
                    int ticks = 0;
                    if (Find.TickManager != null)
                    {
                        ticks = Find.TickManager.TicksGame;
                    }

                    lastCertaintyChangeTickField.SetValue(tracker, ticks);
                }
            }
            catch (Exception ex)
            {
                string pawnLabel = pawn != null ? pawn.LabelShortCap : "null";
                Log.Warning("[TWLK] Failed to clear Tiantu ideology for pawn " + pawnLabel + ": " + ex);
            }
        }

        public static Pawn GetPawnFromIdeoTracker(object tracker)
        {
            Pawn_IdeoTracker ideoTracker = tracker as Pawn_IdeoTracker;
            if (ideoTracker == null)
            {
                return null;
            }

            try
            {
                return IdeoTrackerPawnField(ideoTracker);
            }
            catch
            {
                return null;
            }
        }

        public static bool IsPawnActuallyInGame(Pawn pawn)
        {
            if (pawn == null)
            {
                return false;
            }

            /*
             * pawn.Spawned == true：
             * 已经实际出现在地图格子上。
             *
             * pawn.MapHeld != null：
             * 有些情况 Pawn 可能在容器、床、运输舱、加载状态中，
             * 不一定 Spawned，但已经属于地图流程。
             *
             * 这里保守一点：
             * 只要已经和地图有关，就认为是游戏内流程，允许信仰变化。
             */
            if (pawn.Spawned)
            {
                return true;
            }

            if (pawn.MapHeld != null)
            {
                return true;
            }

            return false;
        }
    }


    /// <summary>
    /// Pawn 生成完成后清理天菟信仰。
    /// 覆盖 PawnGenerator.GeneratePawn 的所有返回 Pawn 的重载。
    /// </summary>
    [HarmonyPatch]
    public static class TWLK_NoStartingIdeology_PawnGeneratorPatch
    {
        public static IEnumerable<MethodBase> TargetMethods()
        {
            return AccessTools
                .GetDeclaredMethods(typeof(PawnGenerator))
                .Where(method => method.Name == nameof(PawnGenerator.GeneratePawn))
                .Where(method => method.ReturnType == typeof(Pawn));
        }

        public static void Postfix(Pawn __result)
        {
            if (__result == null)
            {
                return;
            }

            if (!TWLK_TiantuIdeologyUtility.ShouldHandleIdeology(__result))
            {
                return;
            }

            TWLK_TiantuIdeologyUtility.ClearIdeology(__result);
        }
    }


    /// <summary>
    /// 拦截 Pawn_IdeoTracker.SetIdeo(Ideo ideo)。
    ///
    /// 关键修正：
    /// Prefix 参数使用 Ideo __0，而不是 Ideo newIdeo。
    /// 因为原版方法参数名叫 ideo，不叫 newIdeo。
    /// 用 __0 可以避免 Harmony 因参数名不匹配而报错。
    /// </summary>
    [HarmonyPatch]
    public static class TWLK_NoStartingIdeology_SetIdeoPatch
    {
        public static IEnumerable<MethodBase> TargetMethods()
        {
            Type trackerType = typeof(Pawn_IdeoTracker);

            MethodInfo method = AccessTools
                .GetDeclaredMethods(trackerType)
                .FirstOrDefault(m =>
                    m.Name == "SetIdeo" &&
                    m.GetParameters().Length == 1 &&
                    m.GetParameters()[0].ParameterType == typeof(Ideo));

            // 目标缺失时跳过该补丁而不是让 PatchAll 整体失败。
            if (method == null)
            {
                Log.Error("[TWLK] 找不到 Pawn_IdeoTracker:SetIdeo(Ideo)，初始意识形态拦截补丁未装载。");
                yield break;
            }

            yield return method;
        }

        public static bool Prefix(object __instance, Ideo __0)
        {
            if (!ModsConfig.IdeologyActive)
            {
                return true;
            }

            /*
             * __0 就是 SetIdeo 的第一个参数，也就是原版的 ideo。
             *
             * 如果 __0 == null，说明是在清空信仰。
             * 清空操作必须允许。
             */
            if (__0 == null)
            {
                return true;
            }

            Pawn pawn = TWLK_TiantuIdeologyUtility.GetPawnFromIdeoTracker(__instance);
            if (pawn == null)
            {
                return true;
            }

            if (!TWLK_TiantuIdeologyUtility.ShouldHandleIdeology(pawn))
            {
                return true;
            }

            /*
             * 已经进入地图或游戏流程后，允许正常信仰改变。
             * 这样游戏内转化、事件、仪式等不会被永久阻止。
             */
            if (TWLK_TiantuIdeologyUtility.IsPawnActuallyInGame(pawn))
            {
                return true;
            }

            /*
             * 未进入地图前，通常是生成器随机分配信仰。
             * 对天菟阻止这个过程。
             */
            TWLK_TiantuIdeologyUtility.ClearIdeology(pawn);
            return false;
        }
    }
}
