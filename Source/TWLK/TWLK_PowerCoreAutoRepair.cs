using System.Collections.Generic;
using System.Linq;
using Verse;

namespace TWLK
{
    /// <summary>
    /// 动力核心自维护状态。只有拥有该 Hediff 的天菟会调度修复；
    /// 实际修复规则统一由 TWLK_TiantuImmunityUtility 处理。
    /// </summary>
    public class Hediff_TWLK_PowerCoreAutoRepair : HediffWithComps
    {
        private Hediff lockedRepairTarget;

        internal Hediff GetDisplayedRepairTarget(List<Hediff> orderedTargets)
        {
            if (lockedRepairTarget != null && orderedTargets.Contains(lockedRepairTarget))
            {
                return lockedRepairTarget;
            }

            return orderedTargets.FirstOrDefault();
        }

        internal Hediff GetOrAssignRepairTarget(List<Hediff> orderedTargets)
        {
            if (lockedRepairTarget != null && orderedTargets.Contains(lockedRepairTarget))
            {
                return lockedRepairTarget;
            }

            lockedRepairTarget = orderedTargets.FirstOrDefault();
            return lockedRepairTarget;
        }

        internal void ClearRepairTarget(Hediff target)
        {
            if (target == null || lockedRepairTarget == target)
            {
                lockedRepairTarget = null;
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(
                ref lockedRepairTarget,
                "TWLK_lockedAutoRepairTarget");
            if (Scribe.mode == LoadSaveMode.PostLoadInit &&
                !TWLK_TiantuImmunityUtility.IsRepairableHediff(pawn, lockedRepairTarget))
            {
                lockedRepairTarget = null;
            }
        }

        public override string TipStringExtra
        {
            get
            {
                string baseTip = base.TipStringExtra;
                if (pawn?.health?.hediffSet == null)
                {
                    return baseTip;
                }

                float energyPercent = TWLK_TiantuImmunityUtility.GetEnergyPercent(pawn);
                float repairPerDay =
                    TWLK_TiantuImmunityUtility.AutoRepairSeverityPerDay *
                    TWLK_TiantuImmunityUtility.GetAutoRepairSpeedMultiplier(pawn);
                bool powerCoreMissing = TWLK_PowerCoreUtility.IsPowerCoreMissing(pawn);

                List<Hediff> targets =
                    TWLK_TiantuImmunityUtility.GetOrderedRepairTargets(pawn);
                Hediff target = GetDisplayedRepairTarget(targets);
                bool hasEnergy =
                    TWLK_TiantuImmunityUtility.HasEnergyNeed(pawn) &&
                    pawn.needs.food.CurLevel > 0f;
                bool lowEnergyPaused =
                    hasEnergy &&
                    !powerCoreMissing &&
                    TWLK_TiantuImmunityUtility.GetAutoRepairSpeedMultiplier(pawn) <= 0f;
                if (!hasEnergy || powerCoreMissing || lowEnergyPaused)
                {
                    repairPerDay = 0f;
                }
                float repairEfficiency = !hasEnergy || powerCoreMissing || lowEnergyPaused
                    ? 0f
                    : TWLK_TiantuImmunityUtility.GetAutoRepairEfficiencyPercent(pawn);
                string status = powerCoreMissing
                    ? TWLK_Translation.Get("TWLK_RepairStatus_OfflineCoreMissing")
                    : !hasEnergy
                    ? TWLK_Translation.Get("TWLK_RepairStatus_PausedNoEnergy")
                    : lowEnergyPaused
                    ? TWLK_Translation.Get("TWLK_RepairStatus_PausedLowEnergy")
                    : target == null
                        ? TWLK_Translation.Get("TWLK_RepairStatus_Standby")
                        : TWLK_Translation.Get("TWLK_RepairStatus_Running");

                string details = TWLK_Translation.Format(
                    "TWLK_Repair_Tip",
                    status,
                    (energyPercent * 100f).ToString("0"),
                    repairEfficiency.ToStringPercent("F1"),
                    repairPerDay.ToString("0.#"));

                if (target != null)
                {
                    details += TWLK_Translation.Format(
                        "TWLK_Repair_LockedTarget",
                        TWLK_Translation.DefLabel(target.def?.defName, target.LabelCap));
                }

                return string.IsNullOrEmpty(baseTip)
                    ? details
                    : baseTip + "\n" + details;
            }
        }

        public override void Tick()
        {
            base.Tick();

            if (pawn != null &&
                pawn.IsHashIntervalTick(TWLK_TiantuImmunityUtility.AutoRepairIntervalTicks))
            {
                TWLK_PowerCoreUtility.SynchronizePowerCoreShutdown(pawn);
                TWLK_TiantuImmunityUtility.TryAutoRepairBody(pawn, this);
            }
        }
    }
}
