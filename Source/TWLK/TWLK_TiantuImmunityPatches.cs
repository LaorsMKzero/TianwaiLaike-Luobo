using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace TWLK
{
    // Future scrapped-part Hediffs opt into this contract. The state must be
    // removed by replacement surgery, never reduced by ordinary maintenance.
    public sealed class TWLK_ScrappedPartExtension : DefModExtension { }

    public static class TWLK_TiantuImmunityUtility
    {
        // =========================================================
        // 自修复参数
        // =========================================================

        // 维修档位的基础单位：1.6 HP/天。
        // 各能源档位通过倍率换算为 160、100、50、20、5 或 0 HP/天。
        public const float AutoRepairSeverityPerDay = 1.6f;
        public const float MaximumAutoRepairSpeedMultiplier = 100f;

        // 自修复结算间隔。
        //
        // 动力核心每 120 ticks 结算一次，由自修复状态 Hediff 调度。
        //
        // 注意：
        // 这里只改变“显示/结算频率”，不改变总维修速度。
        public const int AutoRepairIntervalTicks = 120;

        // 每修复 1 HP 消耗多少“绝对能源”。
        //
        // 这里不是百分比扣除，不乘以 MaxLevel。
        //
        // 校准依据（能源上限 3、最高档维修 160 HP/天）：
        //   每天维修能耗 = EnergyCostPerRepairHp × 实际维修 HP/天
        //   最高档为 160 × EnergyCostPerRepairHp
        //
        // 旧值 0.02 在最高档为 3.2 能源/天，已经超过能源上限 3，
        // 再叠加基础饥饿（baseHungerRate 0.8，约 1.3 能源/天），
        // 只要身上有可修目标就必然把能源抽干，天菟会一直处于低能量并饿死。
        //
        // 0.00625 在最高档 160 HP/天时为 1.0 能源/天，加基础饥饿约 1.3
        // 能源/天，低于能源上限 3，正常进食即可维持最高档维修。
        public const float EnergyCostPerRepairHp = 0.00625f;

        // 自维护每天最多允许消耗的能源，占能源上限的比例。
        //
        // 这是与具体数值无关的安全网：即使以后调高
        // AutoRepairSeverityPerDay 或速度倍率，维修也不会再把能源抽干。
        public const float MaxDailyRepairEnergyFraction = 0.35f;

        private static readonly Func<Pawn_HealthTracker, Pawn> HealthTrackerPawnField =
            TWLK_PatchSafety.FieldGetter<Pawn_HealthTracker, Pawn>("pawn", tracker => tracker.hediffSet?.pawn);

        // 分类结果只由加载后不变的 Def 元数据决定，故按 def 缓存即可。
        // 这些分类器跑在高频血条钩子上：Hediff.get_Label（健康页每帧每 hediff、
        // LabelCap、TickInterval）、Pawn_HealthTracker.AddHediff、
        // HealthUtility.AdjustSeverity。原先每次调用都要 ToLowerInvariant 出一个新串
        // 再扫最多 25 个子串，现在退化成一次整型比较的字典查找。
        private static readonly Dictionary<HediffDef, bool> toxicOrPoisonCache =
            new Dictionary<HediffDef, bool>();
        private static readonly Dictionary<HediffDef, bool> vacuumHediffCache =
            new Dictionary<HediffDef, bool>();
        private static readonly Dictionary<HediffDef, bool> psychicHediffCache =
            new Dictionary<HediffDef, bool>();
        private static readonly Dictionary<HediffDef, bool> blockedHediffCache =
            new Dictionary<HediffDef, bool>();
        private static readonly Dictionary<HediffDef, bool> repairableFailureCache =
            new Dictionary<HediffDef, bool>();
        private static readonly Dictionary<HediffDef, bool> scrappedPartCache =
            new Dictionary<HediffDef, bool>();
        private static readonly Dictionary<DamageDef, bool> vacuumDamageCache =
            new Dictionary<DamageDef, bool>();
        private static readonly Dictionary<DamageDef, bool> empDamageCache =
            new Dictionary<DamageDef, bool>();

        private static readonly Dictionary<int, int> lastAutoRepairIntervalByPawnId = new Dictionary<int, int>();

        public static void ClearSessionCaches()
        {
            lastAutoRepairIntervalByPawnId.Clear();
        }

        public static bool IsTiantuPawn(Pawn pawn)
        {
            return TWLK_TiantuUtility.IsTiantuPawn(pawn);
        }

        public static bool IsRemovableTiantuAddedPart(HediffDef hediffDef)
        {
            switch (hediffDef?.defName)
            {
                case "TWLK_BionicPowerArm":
                case "TWLK_BionicPowerHand":
                case "TWLK_BionicPowerLeg":
                case "TWLK_BionicPowerFoot":
                    return true;

                default:
                    return false;
            }
        }

        public static bool IsToxicOrPoisonHediff(HediffDef def)
        {
            if (def == null)
            {
                return false;
            }

            if (toxicOrPoisonCache.TryGetValue(def, out bool cached))
            {
                return cached;
            }

            // Keep this public entry point for compatibility; it now classifies
            // biological disease, not arbitrary poison/gas/name fragments.
            // Native mechanites are the explicit infection exception. Native
            // toxin states stay allowed so ToxicResistance can reduce, rather
            // than completely erase, their normal accumulation.
            string name = def.defName;
            bool mechanites = name == "FibrousMechanites" || name == "SensoryMechanites";

            // v3 HF08 fix: vanilla Scaria is an infectious biological disease
            // whose HediffDef does not carry isInfection=true and whose name was
            // absent from the 17-name exact list. Classify it by its actual
            // effect type, not by a new name fragment. ScariaInfection is
            // already covered by isInfection; the two native mechanites remain
            // the only deliberate infection exceptions.
            bool scariaDisease = def.hediffClass == typeof(Hediff_Scaria);

            bool result = !mechanites && (def.isInfection
                || scariaDisease
                || name == "FoodPoisoning"
                || name == "LungRotExposure"
                || name == "LungRot"
                || name == "BadBack"
                || name == "Frail"
                || name == "Cataract"
                || name == "HearingLoss"
                || name == "Dementia"
                || name == "Alzheimers"
                || name == "Asthma"
                || name == "HeartArteryBlockage"
                || name == "Carcinoma"
                || name == "OrganDecay"
                || name == "HeartAttack"
                || name == "Cirrhosis"
                || name == "BloodRot"
                || name == "Abasia");

            toxicOrPoisonCache[def] = result;
            return result;
        }

        public static bool IsVacuumOrSpaceExposureHediff(HediffDef def)
        {
            if (def == null)
            {
                return false;
            }

            if (vacuumHediffCache.TryGetValue(def, out bool cached))
            {
                return cached;
            }

            // Match actual registered vanilla Def identities, never name fragments.
            bool result = ReferenceEquals(def, DefDatabase<HediffDef>.GetNamedSilentFail("VacuumExposure"))
                || ReferenceEquals(def, DefDatabase<HediffDef>.GetNamedSilentFail("VacuumBurn"));

            vacuumHediffCache[def] = result;
            return result;
        }

        public static bool IsPsychicWhisperOrPsychicHediff(HediffDef def)
        {
            if (def == null)
            {
                return false;
            }

            if (psychicHediffCache.TryGetValue(def, out bool cached))
            {
                return cached;
            }

            bool result = TWLK_TiantuPsychicPolicy.IsForbiddenImplant(def);

            psychicHediffCache[def] = result;
            return result;
        }

        public static bool IsBlockedHediffForTiantu(HediffDef def)
        {
            if (def == null)
            {
                return false;
            }

            if (blockedHediffCache.TryGetValue(def, out bool cached))
            {
                return cached;
            }

            bool result = IsToxicOrPoisonHediff(def)
                   || IsVacuumOrSpaceExposureHediff(def)
                   || IsPsychicWhisperOrPsychicHediff(def);

            blockedHediffCache[def] = result;
            return result;
        }

        public static bool IsVacuumOrSpaceExposureDamage(DamageDef def)
        {
            if (def == null)
            {
                return false;
            }

            if (vacuumDamageCache.TryGetValue(def, out bool cached))
            {
                return cached;
            }

            // Odyssey vacuum burns are a precise DamageDef -> injury path.
            bool result = ReferenceEquals(def, DefDatabase<DamageDef>.GetNamedSilentFail("VacuumBurn"));

            vacuumDamageCache[def] = result;
            return result;
        }

        public static bool IsEmpDamage(DamageDef def)
        {
            if (def == null)
            {
                return false;
            }

            if (empDamageCache.TryGetValue(def, out bool cached))
            {
                return cached;
            }

            bool result = ContainsAny(SafeLower(def.defName), "emp");

            empDamageCache[def] = result;
            return result;
        }

        private static string SafeLower(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return string.Empty;
            }

            return value.ToLowerInvariant();
        }

        private static bool ContainsAny(string source, params string[] keys)
        {
            if (string.IsNullOrEmpty(source))
            {
                return false;
            }

            for (int i = 0; i < keys.Length; i++)
            {
                string key = keys[i];
                if (!string.IsNullOrEmpty(key) && source.Contains(key.ToLowerInvariant()))
                {
                    return true;
                }
            }

            return false;
        }

        public static Pawn GetPawnFromHealthTracker(Pawn_HealthTracker tracker)
        {
            if (tracker == null)
            {
                return null;
            }

            try
            {
                return HealthTrackerPawnField != null ? HealthTrackerPawnField(tracker) : tracker.hediffSet?.pawn;
            }
            catch (Exception exception)
            {
                Log.WarningOnce("[TWLK] Health owner read failed; using HediffSet owner: " + exception.GetType().Name, 168024101);
                return tracker.hediffSet?.pawn;
            }
        }

        public static Pawn GetPawnFromNeed(Need need)
        {
            return TWLK_EnergyNeedUtility.GetPawnFromNeed(need);
        }

        public static Pawn GetPawnFromHediff(Hediff hediff)
        {
            if (hediff == null)
            {
                return null;
            }

            try
            {
                return hediff.pawn;
            }
            catch
            {
                return null;
            }
        }

        public static bool ShouldHavePainShutdown(Pawn pawn)
        {
            if (!TWLK_PainFeedbackSuppressor.Active(pawn))
            {
                return false;
            }

            if (pawn.health == null || pawn.health.summaryHealth == null)
            {
                return false;
            }

            float healthPercent = pawn.health.summaryHealth.SummaryHealthPercent;

            return healthPercent < 0.65f;
        }

        public static bool HasBadUseCondition(Pawn pawn)
        {
            if (!IsTiantuPawn(pawn))
            {
                return false;
            }

            if (pawn.needs != null)
            {
                if (pawn.needs.food != null && pawn.needs.food.CurLevelPercentage < 0.20f)
                {
                    return true;
                }

                if (pawn.needs.rest != null && pawn.needs.rest.CurLevelPercentage < 0.20f)
                {
                    return true;
                }

                if (pawn.needs.joy != null && pawn.needs.joy.CurLevelPercentage < 0.20f)
                {
                    return true;
                }
            }

            if (pawn.IsPrisoner)
            {
                return true;
            }

            if (pawn.IsSlave)
            {
                return true;
            }

            return false;
        }

        public static void TryGiveTreatedAsToolOncePerDay(Pawn pawn)
        {
            if (!HasBadUseCondition(pawn))
            {
                return;
            }

            var game = Current.Game?.GetComponent<TWLK_GameComponent>();
            if (game == null || !game.TryRecordTreatedAsToolDay(pawn, Find.TickManager.TicksGame)) return;
            TWLK_TiantuThoughtUtility.TryGiveMemory(pawn, "TWLK_TreatedAsToolMemory");
        }

        // =========================================================
        // 动力核心自维护逻辑
        // =========================================================

        public static bool HasEnergyNeed(Pawn pawn)
        {
            return pawn != null &&
                   pawn.needs != null &&
                   pawn.needs.food != null;
        }

        public static float GetEnergyPercent(Pawn pawn)
        {
            if (!HasEnergyNeed(pawn))
            {
                return 0f;
            }

            return pawn.needs.food.CurLevelPercentage;
        }

        public static float GetAutoRepairSpeedMultiplier(Pawn pawn)
        {
            float energyPercent = GetEnergyPercent(pawn);

            // 能源 >70%：160 HP/天。
            if (energyPercent > 0.70f)
            {
                return 100f;
            }

            // 能源 >50% 且 <=70%：100 HP/天。
            if (energyPercent > 0.50f)
            {
                return 62.5f;
            }

            // 能源 >30% 且 <=50%：50 HP/天。
            if (energyPercent > 0.30f)
            {
                return 31.25f;
            }

            // 能源 >20% 且 <=30%：20 HP/天。
            if (energyPercent > 0.20f)
            {
                return 12.5f;
            }

            // 能源 >10% 且 <=20%：5 HP/天。
            if (energyPercent > 0.10f)
            {
                return 3.125f;
            }

            // 能源 <=10%：停止维护。
            return 0f;
        }

        public static bool ShouldAutoRepairThisInterval(Pawn pawn)
        {
            if (pawn == null)
            {
                return false;
            }

            int pawnId = pawn.thingIDNumber;
            int currentInterval = Find.TickManager.TicksGame / AutoRepairIntervalTicks;

            if (lastAutoRepairIntervalByPawnId.TryGetValue(pawnId, out int lastInterval))
            {
                if (lastInterval == currentInterval)
                {
                    return false;
                }
            }

            lastAutoRepairIntervalByPawnId[pawnId] = currentInterval;
            return true;
        }

        public static float GetRepairAmountThisInterval(Pawn pawn)
        {
            float multiplier = GetAutoRepairSpeedMultiplier(pawn);

            // 每次修复量 = 每天基础修复量 × 倍率 × 当前结算间隔 / 每天ticks。
            // 总维修速度不变，只是显示更平滑。
            return AutoRepairSeverityPerDay * multiplier * AutoRepairIntervalTicks / GenDate.TicksPerDay;
        }

        public static float GetAutoRepairEfficiencyPercent(Pawn pawn)
        {
            float maximumRepairPerDay =
                AutoRepairSeverityPerDay * MaximumAutoRepairSpeedMultiplier;
            if (maximumRepairPerDay <= 0f)
            {
                return 0f;
            }

            float repairPerDay =
                AutoRepairSeverityPerDay * GetAutoRepairSpeedMultiplier(pawn);
            return Math.Min(1f, Math.Max(0f, repairPerDay / maximumRepairPerDay));
        }

        public static float GetAffordableRepairHpByCurrentEnergy(Pawn pawn)
        {
            if (!HasEnergyNeed(pawn))
            {
                return 0f;
            }

            Need_Food energyNeed = pawn.needs.food;

            if (energyNeed.CurLevel <= 0f)
            {
                return 0f;
            }

            // 约束 1：不能花掉当前没有的能源。
            float affordableByCurrentEnergy =
                energyNeed.CurLevel / EnergyCostPerRepairHp;

            // 约束 2：本结算间隔的维修能耗不得超过“每天预算”折算到该间隔的份额。
            //
            // 这样即使速度倍率或基础修复速度被调高，
            // 自维护也不会再把能源抽干导致天菟饿死。
            float dailyEnergyBudget =
                energyNeed.MaxLevel * MaxDailyRepairEnergyFraction;
            float intervalEnergyBudget =
                dailyEnergyBudget * AutoRepairIntervalTicks / GenDate.TicksPerDay;
            float affordableByDailyBudget =
                intervalEnergyBudget / EnergyCostPerRepairHp;

            return Math.Min(affordableByCurrentEnergy, affordableByDailyBudget);
        }

        public static void ConsumeEnergyForRepair(Pawn pawn, float repairedHp)
        {
            if (pawn == null || repairedHp <= 0f)
            {
                return;
            }

            if (!HasEnergyNeed(pawn))
            {
                return;
            }

            Need_Food energyNeed = pawn.needs.food;

            float energyCost = EnergyCostPerRepairHp * repairedHp;

            if (energyCost <= 0f)
            {
                return;
            }

            energyNeed.CurLevel = Math.Max(0f, energyNeed.CurLevel - energyCost);
        }

        public static bool IsRepairableFailureHediff(Hediff hediff)
        {
            HediffDef def = hediff?.def;
            if (def == null || IsScrappedPartState(hediff))
            {
                return false;
            }

            if (repairableFailureCache.TryGetValue(def, out bool cached))
            {
                return cached;
            }

            bool result = false;
            string defName = SafeLower(def.defName);

            // Only explicitly namespaced TWLK mechanical failures are eligible.
            if (defName.StartsWith("twlk_"))
            {
                // 兼容自定义“衰竭/报废/故障/损坏”类 Hediff。
                result = ContainsAny(defName,
                           "failure",
                           "failed",
                           "broken",
                           "breakdown",
                           "malfunction",
                           "scrap",
                           "scrapped",
                           "disabled",
                           "damaged",
                           "collapse");
            }

            repairableFailureCache[def] = result;
            return result;
        }
        public static bool IsRepairableHediff(Pawn pawn, Hediff hediff)
        {
            if (pawn?.health?.hediffSet == null || hediff?.def == null)
            {
                return false;
            }

            // A scrapped part is a replacement-only state, not a repairable
            // failure. The exact extension is the contract for future FL04;
            // retain a conservative guard for legacy TWLK scrap-named states.
            if (IsScrappedPartState(hediff))
            {
                return false;
            }

            // Maintenance requires an existing part, including its ancestors.
            if (hediff is Hediff_MissingPart ||
                hediff.def == HediffDefOf.MissingBodyPart ||
                (hediff.Part != null && pawn.health.hediffSet.PartIsMissing(hediff.Part)))
            {
                return false;
            }

            // 普通伤口、刺伤、割伤、压伤、瘀伤、烧伤、裂伤、疤痕、永久伤。
            // 不再排除 IsPermanent()，所以旧伤疤也能修。
            if (hediff is Hediff_Injury injury)
            {
                return injury.Severity > 0f;
            }

            // 自定义衰竭/报废/故障类状态。
            if (IsRepairableFailureHediff(hediff))
            {
                return hediff.Severity > 0f;
            }

            return false;
        }

        public static bool IsScrappedPartState(Hediff hediff)
        {
            HediffDef def = hediff?.def;
            if (def == null) return false;
            if (scrappedPartCache.TryGetValue(def, out bool cached)) return cached;
            string name = SafeLower(def.defName);
            bool result = def.GetModExtension<TWLK_ScrappedPartExtension>() != null ||
                (name.StartsWith("twlk_") && name.Contains("scrap"));
            scrappedPartCache[def] = result;
            return result;
        }

        public static bool IsPartOrChildOfPart(BodyPartRecord maybeChild, BodyPartRecord maybeParent)
        {
            if (maybeChild == null || maybeParent == null)
            {
                return false;
            }

            BodyPartRecord cur = maybeChild;

            while (cur != null)
            {
                if (cur == maybeParent)
                {
                    return true;
                }

                cur = cur.parent;
            }

            return false;
        }

        public static float GetRepairPriorityScore(Hediff hediff)
        {
            if (hediff == null)
            {
                return 0f;
            }

            // 急性伤口最优先，让当前损伤立即呈现可见修复。
            if (hediff is Hediff_Injury injury)
            {
                float score = injury.Severity;

                if (injury.IsPermanent())
                {
                    score += 10000f;
                }
                else
                {
                    score += 100000f;
                }

                return score;
            }

            // 报废/衰竭类状态。
            if (IsRepairableFailureHediff(hediff))
            {
                return 5000f + hediff.Severity;
            }

            return hediff.Severity;
        }

        public static List<Hediff> GetOrderedRepairTargets(Pawn pawn)
        {
            if (pawn?.health?.hediffSet == null)
            {
                return new List<Hediff>();
            }

            // 动力核心被击毁后整套维护系统断电。
            if (TWLK_PowerCoreUtility.IsPowerCoreMissing(pawn))
            {
                return new List<Hediff>();
            }

            return pawn.health.hediffSet.hediffs
                .Where(hediff => IsRepairableHediff(pawn, hediff))
                .OrderByDescending(GetRepairPriorityScore)
                .ToList();
        }

        public static float TryRepairOneHediff(Pawn pawn, Hediff hediff, float availableRepairAmount)
        {
            if (availableRepairAmount <= 0f || !IsRepairableHediff(pawn, hediff))
            {
                return 0f;
            }

            // =====================================================
            // 普通伤口、永久伤、疤痕
            // =====================================================
            if (hediff is Hediff_Injury injury)
            {
                if (injury.Severity <= 0f)
                {
                    return 0f;
                }

                float repairThisInjury = Math.Min(injury.Severity, availableRepairAmount);

                if (repairThisInjury <= 0f)
                {
                    return 0f;
                }

                if (injury.Severity <= repairThisInjury + 0.001f)
                {
                    pawn.health.RemoveHediff(injury);
                }
                else
                {
                    injury.Severity -= repairThisInjury;
                    pawn.health.Notify_HediffChanged(injury);
                }

                return repairThisInjury;
            }

            // =====================================================
            // 衰竭/报废/故障/损坏类状态
            // =====================================================
            if (IsRepairableFailureHediff(hediff))
            {
                if (hediff.Severity <= 0f)
                {
                    return 0f;
                }

                float repairThisHediff = Math.Min(hediff.Severity, availableRepairAmount);

                if (repairThisHediff <= 0f)
                {
                    return 0f;
                }

                if (hediff.Severity <= repairThisHediff + 0.001f)
                {
                    pawn.health.RemoveHediff(hediff);
                }
                else
                {
                    hediff.Severity -= repairThisHediff;
                    pawn.health.Notify_HediffChanged(hediff);
                }

                return repairThisHediff;
            }

            return 0f;
        }

        public static void TryAutoRepairBody(
            Pawn pawn,
            Hediff_TWLK_PowerCoreAutoRepair controller)
        {
            if (!IsTiantuPawn(pawn) || controller == null)
            {
                return;
            }

            if (pawn.Dead || pawn.health == null || pawn.health.hediffSet == null)
            {
                return;
            }

            if (TWLK_PowerCoreUtility.IsPowerCoreMissing(pawn))
            {
                controller.ClearRepairTarget(null);
                return;
            }

            if (!ShouldAutoRepairThisInterval(pawn))
            {
                return;
            }

            // 没有能源需求或能源耗尽时不修复，避免兼容异常下免费维修。
            if (!HasEnergyNeed(pawn) || pawn.needs.food.CurLevel <= 0f)
            {
                return;
            }

            List<Hediff> repairableHediffs = GetOrderedRepairTargets(pawn);

            if (repairableHediffs.Count <= 0)
            {
                controller.ClearRepairTarget(null);
                return;
            }

            float remainingRepairAmount = GetRepairAmountThisInterval(pawn);

            float affordableRepairHp = GetAffordableRepairHpByCurrentEnergy(pawn);
            remainingRepairAmount = Math.Min(remainingRepairAmount, affordableRepairHp);

            if (remainingRepairAmount <= 0f)
            {
                return;
            }

            float actuallyRepaired = 0f;

            try
            {
                while (remainingRepairAmount > 0f)
                {
                    repairableHediffs = GetOrderedRepairTargets(pawn);
                    Hediff target = controller.GetOrAssignRepairTarget(repairableHediffs);
                    if (target == null)
                    {
                        break;
                    }

                    float repairedThisHediff =
                        TryRepairOneHediff(pawn, target, remainingRepairAmount);

                    if (repairedThisHediff <= 0f)
                    {
                        controller.ClearRepairTarget(target);
                        if (!GetOrderedRepairTargets(pawn).Contains(target))
                        {
                            continue;
                        }

                        break;
                    }

                    actuallyRepaired += repairedThisHediff;
                    remainingRepairAmount -= repairedThisHediff;

                    if (!GetOrderedRepairTargets(pawn).Contains(target))
                    {
                        controller.ClearRepairTarget(target);
                        continue;
                    }

                    // The locked target remains repairable, so it receives the
                    // entire next interval instead of competing by severity.
                    break;
                }

            }
            catch (Exception ex)
            {
                Log.Warning("[TWLK] Auto repair failed for " + pawn.LabelShort + ": " + ex.Message);
            }
            finally
            {
                ConsumeEnergyForRepair(pawn, actuallyRepaired);
            }
        }
    }

    // =========================================================
    // 阻止添加中毒、真空暴露、心灵低语类 Hediff
    // =========================================================
    [HarmonyPatch(typeof(Pawn_HealthTracker), nameof(Pawn_HealthTracker.AddHediff), new Type[]
    {
        typeof(Hediff),
        typeof(BodyPartRecord),
        typeof(DamageInfo?),
        typeof(DamageWorker.DamageResult)
    })]
    public static class TWLK_Patch_PawnHealthTracker_AddHediff
    {
        public static bool Prefix(Pawn_HealthTracker __instance, Hediff hediff)
        {
            Pawn pawn = TWLK_TiantuImmunityUtility.GetPawnFromHealthTracker(__instance);

            if (!TWLK_TiantuImmunityUtility.IsTiantuPawn(pawn))
            {
                return true;
            }

            if (hediff == null || hediff.def == null)
            {
                return true;
            }

            if (TWLK_TiantuImmunityUtility.IsBlockedHediffForTiantu(hediff.def))
            {
                return false;
            }

            return true;
        }

        public static void Postfix(Pawn_HealthTracker __instance)
        {
            Pawn pawn =
                TWLK_TiantuImmunityUtility.GetPawnFromHealthTracker(__instance);
            if (TWLK_TiantuImmunityUtility.IsTiantuPawn(pawn))
            {
                TWLK_PowerCoreUtility.SynchronizePowerCoreShutdown(pawn);
            }

        }
    }


    // =========================================================
    // 阻止毒性、污染、心灵、真空类 Hediff 通过 AdjustSeverity 增加
    // =========================================================
    [HarmonyPatch(typeof(HealthUtility), nameof(HealthUtility.AdjustSeverity))]
    public static class TWLK_Patch_HealthUtility_AdjustSeverity
    {
        public static bool Prefix(Pawn pawn, HediffDef hdDef, float sevOffset)
        {
            if (!TWLK_TiantuImmunityUtility.IsTiantuPawn(pawn))
            {
                return true;
            }

            if (hdDef == null)
            {
                return true;
            }

            if (sevOffset <= 0f)
            {
                return true;
            }

            if (TWLK_TiantuImmunityUtility.IsBlockedHediffForTiantu(hdDef))
            {
                return false;
            }

            return true;
        }
    }


    // =========================================================
    // 真空灼烧/太空失压免疫，EMP触发人格核心震荡
    // =========================================================
    [HarmonyPatch]
    public static class TWLK_Patch_PawnHealthTracker_PreApplyDamage
    {
        public static IEnumerable<MethodBase> TargetMethods()
        {
            // 字符串方法名没有编译期校验：目标缺失时跳过该补丁而不是让 PatchAll
            // 整体失败、后续补丁全部失册。
            MethodBase preApplyDamage = AccessTools.Method(typeof(Pawn_HealthTracker), "PreApplyDamage");
            if (preApplyDamage == null)
            {
                Log.Error("[TWLK] 找不到 Pawn_HealthTracker:PreApplyDamage，EMP/真空伤害免疫补丁未装载。");
                yield break;
            }

            yield return preApplyDamage;
        }

        public static bool Prefix(Pawn_HealthTracker __instance, ref DamageInfo dinfo, ref bool absorbed)
        {
            Pawn pawn = TWLK_TiantuImmunityUtility.GetPawnFromHealthTracker(__instance);

            if (!TWLK_TiantuImmunityUtility.IsTiantuPawn(pawn))
            {
                return true;
            }

            DamageDef damageDef = dinfo.Def;

            if (TWLK_TiantuImmunityUtility.IsEmpDamage(damageDef))
            {
                TWLK_TiantuThoughtUtility.TryGiveMemory(pawn, "TWLK_PersonalityCoreShocked");
                return true;
            }

            if (TWLK_TiantuImmunityUtility.IsVacuumOrSpaceExposureDamage(damageDef))
            {
                absorbed = true;
                return false;
            }

            return true;
        }
    }


    // =========================================================
    // 把天菟缺失部件的“衰竭”显示替换成“报废”
    // =========================================================
    [HarmonyPatch(typeof(Hediff), "get_Label")]
    public static class TWLK_Patch_Hediff_Label
    {
        public static void Postfix(Hediff __instance, ref string __result)
        {
            if (__instance == null || string.IsNullOrEmpty(__result))
            {
                return;
            }

            Pawn pawn = TWLK_TiantuImmunityUtility.GetPawnFromHediff(__instance);

            if (!TWLK_TiantuImmunityUtility.IsTiantuPawn(pawn))
            {
                return;
            }

            if (TWLK_TiantuImmunityUtility.IsScrappedPartState(__instance))
            {
                __result = TWLK_Translation.Get("TWLK_Hediff_Scrapped");
            }
        }
    }


    // =========================================================
    // 低频安全逻辑：
    // 1. 严重受损后止痛
    // 2. 伴侣死亡心情
    // 3. 被视为工具，一天一次
    // 动力核心自维护由全身 Hediff 调度，不在这里执行。
    // =========================================================
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.TickRare))]
    public static class TWLK_Patch_Pawn_TickRare
    {
        public static void Postfix(Pawn __instance)
        {
            Pawn pawn = __instance;

            if (!TWLK_TiantuImmunityUtility.IsTiantuPawn(pawn))
            {
                return;
            }

            if (pawn.Dead)
            {
                return;
            }

            try
            {
                // 机体严重受损后，2小时止痛。
                TWLK_PainFeedbackSuppressor.EnforceEligibility(pawn);
                if (TWLK_TiantuImmunityUtility.ShouldHavePainShutdown(pawn))
                {
                    TWLK_TiantuThoughtUtility.TryAddPainShutdown(pawn);
                }

                // 确保旧存档或其他生成路径中的天菟拥有自修复调度状态。
                TWLK_TiantuThoughtUtility.TryAddPowerCoreAutoRepairStatus(pawn);

                // 缺娱乐、缺休息、缺食物、被奴役、被监禁时：
                // 一天最多获得一次“被视为工具”，持续一天，可叠5层。
                TWLK_TiantuImmunityUtility.TryGiveTreatedAsToolOncePerDay(pawn);

                // 伴侣死亡后只处理一次；事件状态由 GameComponent 存档，记忆可自然过期。
                Current.Game?.GetComponent<TWLK_GameComponent>()?
                    .UpdateTrustAnchorDeathMemory(pawn);
            }
            catch (Exception ex)
            {
                Log.Warning("[TWLK] TickRare patch failed for " + pawn.LabelShort + ": " + ex.Message);
            }
        }
    }

}
