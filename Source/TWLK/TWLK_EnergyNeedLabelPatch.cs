using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace TWLK
{
    /// <summary>
    /// 天菟/菟丝鹓使用原版 Need_Food 作为“能量”条。
    ///
    /// 安全原则：
    /// 不要在 MaxLevel、CurLevelPercentage、GetTipString 等 getter/显示链里写 CurLevel。
    /// 否则可能触发 CurLevel -> MaxLevel -> CurLevel 的递归，导致游戏卡死或崩溃。
    /// </summary>
    public static class TWLK_EnergyNeedUtility
    {
        public const float TiantuEnergyMax = 3f;
        public const float FullFeedStartThreshold = 0.60f;
        public const float FullFeedStopThreshold = 0.99f;

        // 续食闩锁。
        // 原版用同一个比较控制开始和停止进食，天菟能量上限为 3、
        // 一份餐食填不满，必须额外记录“正在补满”状态才能形成迟滞。
        // RaceProperties 是种族共享对象、getter 里拿不到 pawn，
        // 所以状态记在这里，由 GetPriority 消费。
        // 只存 thingIDNumber，避免持有已销毁 Pawn 的引用。
        private static readonly HashSet<int> FullFeedPawnIds = new HashSet<int>();

        public static void ClearFullFeedPawns()
        {
            FullFeedPawnIds.Clear();
        }

        public static bool UpdateFullFeedLatch(Pawn pawn, float levelPercentage)
        {
            if (pawn == null)
            {
                return false;
            }

            int id = pawn.thingIDNumber;

            if (levelPercentage < FullFeedStartThreshold)
            {
                FullFeedPawnIds.Add(id);
                return true;
            }

            if (levelPercentage >= FullFeedStopThreshold)
            {
                FullFeedPawnIds.Remove(id);
                return false;
            }

            return FullFeedPawnIds.Contains(id);
        }

        private static readonly AccessTools.FieldRef<Need, Pawn> NeedPawnField =
            AccessTools.FieldRefAccess<Need, Pawn>("pawn");
        private static readonly AccessTools.FieldRef<Pawn_NeedsTracker, Pawn> NeedsTrackerPawnField =
            AccessTools.FieldRefAccess<Pawn_NeedsTracker, Pawn>("pawn");

        public static bool IsTiantuFoodNeed(Need need)
        {
            if (need == null)
            {
                return false;
            }

            if (!(need is Need_Food))
            {
                return false;
            }

            Pawn pawn = GetPawnFromNeed(need);
            if (pawn == null)
            {
                return false;
            }

            return TWLK_TiantuUtility.IsTiantuPawn(pawn);
        }

        public static bool IsTiantuFoodNeed(Need_Food need)
        {
            return IsTiantuFoodNeed((Need)need);
        }

        public static Pawn GetPawnFromNeed(Need need)
        {
            if (need == null)
            {
                return null;
            }

            try
            {
                return NeedPawnField(need);
            }
            catch
            {
                return null;
            }
        }

        public static Pawn GetPawnFromNeedsTracker(Pawn_NeedsTracker tracker)
        {
            if (tracker == null)
            {
                return null;
            }

            try
            {
                return NeedsTrackerPawnField(tracker);
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// 只能在非 getter 场景调用。
        /// 例如 NeedInterval、SetInitialLevels、事件生成完成后。
        /// 不要在 MaxLevel/CulLevelPercentage/GetTipString 里调用。
        /// </summary>
        public static void ClampTiantuEnergySafe(Need_Food foodNeed)
        {
            if (foodNeed == null)
            {
                return;
            }

            if (!IsTiantuFoodNeed(foodNeed))
            {
                return;
            }

            try
            {
                float cur = foodNeed.CurLevel;

                if (cur > TiantuEnergyMax)
                {
                    foodNeed.CurLevel = TiantuEnergyMax;
                }
                else if (cur < 0f)
                {
                    foodNeed.CurLevel = 0f;
                }
            }
            catch (Exception ex)
            {
                Log.Warning("[TWLK] 修正菟丝鹓能量值失败：" + ex.Message);
            }
        }

        public static string MakeEnergyTipString(Need_Food foodNeed)
        {
            float cur = 0f;

            if (foodNeed != null)
            {
                try
                {
                    cur = foodNeed.CurLevel;
                }
                catch
                {
                    cur = 0f;
                }
            }

            if (cur > TiantuEnergyMax)
            {
                cur = TiantuEnergyMax;
            }

            if (cur < 0f)
            {
                cur = 0f;
            }

            float percent = TiantuEnergyMax > 0f ? cur / TiantuEnergyMax : 0f;

            if (percent < 0f)
            {
                percent = 0f;
            }

            if (percent > 1f)
            {
                percent = 1f;
            }

            return TWLK_Translation.Format(
                "TWLK_Energy_Tip",
                percent.ToStringPercent("F0"),
                cur.ToString("0.##"),
                TiantuEnergyMax.ToString("0.##"));
        }
    }


    // =========================================================
    // 续食：低于 60% 开始进食，并持续到接近满能量为止。
    //
    // 原版 GetPriority 用同一个比较控制开始和停止：
    //   CurLevelPercentage < RaceProps.FoodLevelPercentageWantEat -> 9.5，否则 0。
    // 天菟能量上限为 3，一份餐食不足以填满，所以补上迟滞。
    // 这里只在原版各道闸门都放行时补优先级，不改食物选择和进食结算。
    // =========================================================
    [HarmonyPatch(typeof(JobGiver_GetFood), "GetPriority")]
    public static class TWLK_EnergyFoodPriorityPatch
    {
        // 字符串字段名没有编译期校验：字段改名时反射失败要降级而不是让类型
        // 初始化在 PatchAll 期间抛异常、后续补丁全部失册。
        private static readonly AccessTools.FieldRef<JobGiver_GetFood, HungerCategory>
            MinCategoryField =
            SafeFieldRef<JobGiver_GetFood, HungerCategory>("minCategory");
        private static readonly AccessTools.FieldRef<JobGiver_GetFood, float>
            MaxLevelPercentageField =
            SafeFieldRef<JobGiver_GetFood, float>("maxLevelPercentage");

        private static AccessTools.FieldRef<T, F> SafeFieldRef<T, F>(string name)
        {
            try
            {
                return AccessTools.FieldRefAccess<T, F>(name);
            }
            catch (Exception ex)
            {
                Log.Error(
                    "[TWLK] 反射 JobGiver_GetFood 字段 " + name +
                    " 失败，续食优先级补丁降级。\n" + ex);
                return null;
            }
        }

        public static void Postfix(JobGiver_GetFood __instance, Pawn pawn, ref float __result)
        {
            if (!TWLK_TiantuUtility.IsTiantuPawn(pawn))
            {
                return;
            }

            Need_Food food = pawn.needs?.food;
            if (food == null)
            {
                return;
            }

            float percentage = food.CurLevelPercentage;
            bool fullFeeding =
                TWLK_EnergyNeedUtility.UpdateFullFeedLatch(pawn, percentage);

            // 原版已放行时无需干预；闩锁状态在上面已经更新。
            if (__result > 0f || !fullFeeding)
            {
                return;
            }

            // 卧床伤员和囚犯应由他人喂食，保持原版分工。
            if (food.CurCategory < HungerCategory.Starving &&
                FoodUtility.ShouldBeFedBySomeone(pawn))
            {
                return;
            }

            // 尊重该节点自身的闸门，例如精神状态子树的 0.05 上限。
            // 反射降级（字段缺失）时不加优先级，保持原版行为。
            if (MinCategoryField == null || MaxLevelPercentageField == null ||
                food.CurCategory < MinCategoryField(__instance) ||
                percentage > MaxLevelPercentageField(__instance))
            {
                return;
            }

            __result = 9.5f;
        }
    }

    [HarmonyPatch(
        typeof(RaceProperties),
        nameof(RaceProperties.FoodLevelPercentageWantEat),
        MethodType.Getter)]
    public static class TWLK_EnergyFoodThresholdPatch
    {
        public static void Postfix(RaceProperties __instance, ref float __result)
        {
            if (__instance?.body?.defName == TWLK_TiantuUtility.TiantuBodyDefName)
            {
                __result = TWLK_EnergyNeedUtility.FullFeedStartThreshold;
            }
        }
    }

    // =========================================================
    // 标签：饮食 -> 能量
    // =========================================================
    [HarmonyPatch]
    public static class TWLK_EnergyNeedLabelPatch
    {
        public static MethodBase TargetMethod()
        {
            return AccessTools.PropertyGetter(typeof(Need), nameof(Need.LabelCap));
        }

        public static void Postfix(Need __instance, ref string __result)
        {
            if (!TWLK_EnergyNeedUtility.IsTiantuFoodNeed(__instance))
            {
                return;
            }

            __result = TWLK_Translation.Get("TWLK_Energy_Label");
        }
    }


    // =========================================================
    // 最大值：强制 3
    //
    // 注意：
    // 这里绝对不要调用 ClampTiantuEnergySafe。
    // getter 里写 CurLevel 容易递归卡死。
    // =========================================================
    [HarmonyPatch]
    public static class TWLK_EnergyNeedMaxLevelPatch
    {
        public static IEnumerable<MethodBase> TargetMethods()
        {
            MethodInfo needMaxLevel = AccessTools.PropertyGetter(typeof(Need), nameof(Need.MaxLevel));
            if (needMaxLevel != null)
            {
                yield return needMaxLevel;
            }

            MethodInfo foodMaxLevel = AccessTools.PropertyGetter(typeof(Need_Food), nameof(Need_Food.MaxLevel));
            if (foodMaxLevel != null && foodMaxLevel != needMaxLevel)
            {
                yield return foodMaxLevel;
            }
        }

        public static void Postfix(Need __instance, ref float __result)
        {
            if (!TWLK_EnergyNeedUtility.IsTiantuFoodNeed(__instance))
            {
                return;
            }

            __result = TWLK_EnergyNeedUtility.TiantuEnergyMax;
        }
    }


    // =========================================================
    // 当前百分比：强制按 3 计算
    //
    // 注意：
    // 这里也不要写 CurLevel。
    // =========================================================
    [HarmonyPatch]
    public static class TWLK_EnergyNeedCurLevelPercentagePatch
    {
        public static MethodBase TargetMethod()
        {
            return AccessTools.PropertyGetter(typeof(Need), nameof(Need.CurLevelPercentage));
        }

        public static void Postfix(Need __instance, ref float __result)
        {
            if (!TWLK_EnergyNeedUtility.IsTiantuFoodNeed(__instance))
            {
                return;
            }

            Need_Food foodNeed = __instance as Need_Food;
            if (foodNeed == null)
            {
                return;
            }

            float cur;

            try
            {
                cur = foodNeed.CurLevel;
            }
            catch
            {
                return;
            }

            if (cur < 0f)
            {
                cur = 0f;
            }

            if (cur > TWLK_EnergyNeedUtility.TiantuEnergyMax)
            {
                cur = TWLK_EnergyNeedUtility.TiantuEnergyMax;
            }

            __result = cur / TWLK_EnergyNeedUtility.TiantuEnergyMax;

            if (__result < 0f)
            {
                __result = 0f;
            }

            if (__result > 1f)
            {
                __result = 1f;
            }
        }
    }


    // =========================================================
    // Tooltip：改成能量说明
    //
    // 只读 CurLevel，不写 CurLevel。
    // =========================================================
    [HarmonyPatch]
    public static class TWLK_EnergyNeedTooltipPatch
    {
        public static IEnumerable<MethodBase> TargetMethods()
        {
            MethodInfo needTip = AccessTools.Method(typeof(Need), nameof(Need.GetTipString));
            if (needTip != null)
            {
                yield return needTip;
            }

            MethodInfo foodTip = AccessTools.Method(typeof(Need_Food), nameof(Need_Food.GetTipString));
            if (foodTip != null && foodTip != needTip)
            {
                yield return foodTip;
            }
        }

        public static void Postfix(Need __instance, ref string __result)
        {
            if (!TWLK_EnergyNeedUtility.IsTiantuFoodNeed(__instance))
            {
                return;
            }

            Need_Food foodNeed = __instance as Need_Food;
            if (foodNeed == null)
            {
                return;
            }

            __result = TWLK_EnergyNeedUtility.MakeEnergyTipString(foodNeed);
        }
    }


    // =========================================================
    // Need_Food 定期更新时，把当前能量压回 0~3。
    //
    // 这里不是 getter，安全。
    // =========================================================
    [HarmonyPatch(typeof(Need_Food), nameof(Need_Food.NeedInterval))]
    public static class TWLK_EnergyNeedClampPatch
    {
        public static void Postfix(Need_Food __instance)
        {
            TWLK_EnergyNeedUtility.ClampTiantuEnergySafe(__instance);
        }
    }


    // =========================================================
    // 初始生成时，直接设为满能量 3。
    //
    // 这里不是 getter，安全。
    // =========================================================
    [HarmonyPatch(typeof(Pawn_NeedsTracker), nameof(Pawn_NeedsTracker.SetInitialLevels))]
    public static class TWLK_EnergyInitialLevelPatch
    {
        public static void Postfix(Pawn_NeedsTracker __instance)
        {
            if (__instance == null)
            {
                return;
            }

            Pawn pawn = TWLK_EnergyNeedUtility.GetPawnFromNeedsTracker(__instance);
            if (pawn == null)
            {
                return;
            }

            if (!TWLK_TiantuUtility.IsTiantuPawn(pawn))
            {
                return;
            }

            if (pawn.needs == null || pawn.needs.food == null)
            {
                return;
            }

            try
            {
                pawn.needs.food.CurLevel = TWLK_EnergyNeedUtility.TiantuEnergyMax;
            }
            catch (Exception ex)
            {
                Log.Warning("[TWLK] 初始化菟丝鹓能量失败：" + ex.Message);
            }
        }
    }
}
