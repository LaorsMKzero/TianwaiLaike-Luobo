using System;
using System.Reflection;
using System.Text;
using HarmonyLib;
using RimWorld;
using Verse;

namespace TWLK
{
    public static class TWLK_TiantuCarryingCapacityUtility
    {
        public const float BaseCarryingCapacity = 120f;
        public const float PowerLimbCarryingBonus = 5f;

        // GetValue 是所有属性求值的公共路径，postfix 里的反射调用换成
        // Harmony 编译期字段访问委托，避免每次 FieldInfo.GetValue 的固定开销。
        // 字段缺失时保持旧代码的静默回退（postfix 直接早退），不能让静态初始化崩溃。
        private static readonly AccessTools.FieldRef<StatWorker, StatDef> StatFieldRef = InitStatFieldRef();

        private static AccessTools.FieldRef<StatWorker, StatDef> InitStatFieldRef()
        {
            FieldInfo field = AccessTools.Field(typeof(StatWorker), "stat");
            return field == null ? null : AccessTools.FieldRefAccess<StatWorker, StatDef>(field);
        }

        public static void ApplyPatch(Harmony harmony)
        {
            MethodInfo target = AccessTools.Method(
                typeof(StatWorker),
                nameof(StatWorker.GetValue),
                new Type[] { typeof(StatRequest), typeof(bool) }
            );

            if (target == null)
            {
                Log.Error("[TWLK] 找不到 StatWorker.GetValue，无法加载天菟负重补丁。");
                return;
            }

            harmony.Patch(
                target,
                postfix: new HarmonyMethod(
                    typeof(TWLK_TiantuCarryingCapacityUtility),
                    nameof(ApplyFinalCarryingCapacity)
                )
            );

            MethodInfo capacityTarget = AccessTools.Method(
                typeof(MassUtility),
                nameof(MassUtility.Capacity),
                new Type[] { typeof(Pawn), typeof(StringBuilder) }
            );

            if (capacityTarget == null)
            {
                Log.Error("[TWLK] 找不到 MassUtility.Capacity，无法加载天菟实际负重补丁。");
                return;
            }

            harmony.Patch(
                capacityTarget,
                prefix: new HarmonyMethod(
                    typeof(TWLK_TiantuCarryingCapacityUtility),
                    nameof(ApplyMassCapacity)
                )
            );

            Log.Message("[TWLK] 天菟负重补丁已注册到 MassUtility.Capacity。");
        }

        public static float GetCarryingCapacity(Pawn pawn)
        {
            float result = BaseCarryingCapacity;

            if (pawn?.health?.hediffSet?.hediffs != null)
            {
                foreach (Hediff hediff in pawn.health.hediffSet.hediffs)
                {
                    string defName = hediff?.def?.defName;
                    if (defName == "TWLK_BionicPowerArm" ||
                        defName == "TWLK_BionicPowerLeg")
                    {
                        result += PowerLimbCarryingBonus;
                    }

                    if (defName == "TWLK_ReinforcedTiantuSkeleton" &&
                        hediff.CurStage?.statOffsets != null)
                    {
                        foreach (StatModifier modifier in hediff.CurStage.statOffsets)
                        {
                            if (modifier?.stat == StatDefOf.CarryingCapacity)
                            {
                                result += modifier.value;
                            }
                        }
                    }
                }
            }

            if (pawn?.apparel?.WornApparel != null)
            {
                foreach (Apparel apparel in pawn.apparel.WornApparel)
                {
                    if (apparel?.def?.equippedStatOffsets == null)
                    {
                        continue;
                    }

                    foreach (StatModifier modifier in apparel.def.equippedStatOffsets)
                    {
                        if (modifier?.stat == StatDefOf.CarryingCapacity)
                        {
                            result += modifier.value;
                        }
                    }
                }
            }

            return result;
        }

        public static void ApplyFinalCarryingCapacity(
            StatWorker __instance,
            StatRequest req,
            ref float __result)
        {
            if (__instance == null || StatFieldRef == null || !req.HasThing)
            {
                return;
            }

            StatDef stat = StatFieldRef(__instance);
            if (stat != StatDefOf.CarryingCapacity)
            {
                return;
            }

            Pawn pawn = req.Thing as Pawn;
            if (!TWLK_TiantuUtility.IsTiantuPawn(pawn))
            {
                return;
            }

            __result = TWLK_TiantuCarryingCapacityUtility.GetCarryingCapacity(pawn);
        }

        public static bool ApplyMassCapacity(
            Pawn p,
            StringBuilder explanation,
            ref float __result)
        {
            if (!TWLK_TiantuUtility.IsTiantuPawn(p))
            {
                return true;
            }

            __result = GetCarryingCapacity(p);

            if (explanation != null)
            {
                if (explanation.Length > 0)
                {
                    explanation.AppendLine();
                }

                explanation.Append("  - " + p.LabelShortCap + ": " + __result.ToStringMassOffset());
            }

            return false;
        }
    }
}
