using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace TWLK
{
    // =========================================================
    // 天菟种裸体：+1
    // =========================================================
    public class ThoughtWorker_TiantuNakedExcited : ThoughtWorker
    {
        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            if (!TWLK_TiantuThoughtUtility.IsTiantuPawn(p))
            {
                return ThoughtState.Inactive;
            }

            if (!TWLK_TiantuThoughtUtility.IsPsychologicallyNude(p))
            {
                return ThoughtState.Inactive;
            }

            return ThoughtState.ActiveDefault;
        }
    }


    // =========================================================
    // 超人类主义者欣赏附近的天菟种
    // 普通心情，不是社交评价
    // =========================================================
    public class ThoughtWorker_TranshumanistAdmiresTiantu : ThoughtWorker
    {
        private const float Radius = 12f;

        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            if (!TWLK_TiantuThoughtUtility.IsHumanlikePawn(p))
            {
                return ThoughtState.Inactive;
            }

            if (TWLK_TiantuThoughtUtility.IsTiantuPawn(p))
            {
                return ThoughtState.Inactive;
            }

            if (!TWLK_TiantuThoughtUtility.IsTranshumanist(p))
            {
                return ThoughtState.Inactive;
            }

            if (TWLK_TiantuThoughtUtility.IsBodyPuristOrNaturePrimacy(p))
            {
                return ThoughtState.Inactive;
            }

            Pawn tiantu = TWLK_TiantuThoughtUtility.FindNearbyTiantu(p, Radius);
            if (tiantu == null)
            {
                return ThoughtState.Inactive;
            }

            return ThoughtState.ActiveDefault;
        }
    }


    // =========================================================
    // 肉体纯净 / 自然至上者厌恶附近的天菟种
    // 普通心情，不是社交评价
    // =========================================================
    public class ThoughtWorker_BodyPuristDislikesTiantu : ThoughtWorker
    {
        private const float Radius = 12f;

        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            if (!TWLK_TiantuThoughtUtility.IsHumanlikePawn(p))
            {
                return ThoughtState.Inactive;
            }

            if (TWLK_TiantuThoughtUtility.IsTiantuPawn(p))
            {
                return ThoughtState.Inactive;
            }

            if (!TWLK_TiantuThoughtUtility.IsBodyPuristOrNaturePrimacy(p))
            {
                return ThoughtState.Inactive;
            }

            Pawn tiantu = TWLK_TiantuThoughtUtility.FindNearbyTiantu(p, Radius);
            if (tiantu == null)
            {
                return ThoughtState.Inactive;
            }

            return ThoughtState.ActiveDefault;
        }
    }


    // =========================================================
    // 普通人对附近天菟种机械身体的不安
    // 普通心情，不是社交评价
    // =========================================================
    public class ThoughtWorker_UnsettledByTiantuMachineBody : ThoughtWorker
    {
        private const float Radius = 12f;

        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            if (!TWLK_TiantuThoughtUtility.IsHumanlikePawn(p))
            {
                return ThoughtState.Inactive;
            }

            if (TWLK_TiantuThoughtUtility.IsTiantuPawn(p))
            {
                return ThoughtState.Inactive;
            }

            // 超人类主义者不触发普通不安
            if (TWLK_TiantuThoughtUtility.IsTranshumanist(p))
            {
                return ThoughtState.Inactive;
            }

            // 肉体纯净 / 自然至上者走更强烈的厌恶
            if (TWLK_TiantuThoughtUtility.IsBodyPuristOrNaturePrimacy(p))
            {
                return ThoughtState.Inactive;
            }

            Pawn tiantu = TWLK_TiantuThoughtUtility.FindNearbyTiantu(p, Radius);
            if (tiantu == null)
            {
                return ThoughtState.Inactive;
            }

            // 关系很好就不再不安
            if (p.relations != null)
            {
                int opinion = p.relations.OpinionOf(tiantu);
                if (opinion >= 20)
                {
                    return ThoughtState.Inactive;
                }
            }

            return ThoughtState.ActiveDefault;
        }
    }


    // =========================================================
    // 被稳定信号安抚：附近有状态稳定的天菟种
    // =========================================================
    public class ThoughtWorker_CalmedByTiantuStableSignal : ThoughtWorker
    {
        private const float Radius = 10f;

        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            if (!TWLK_TiantuThoughtUtility.IsHumanlikePawn(p))
            {
                return ThoughtState.Inactive;
            }

            if (TWLK_TiantuThoughtUtility.IsTiantuPawn(p))
            {
                return ThoughtState.Inactive;
            }

            Pawn tiantu = TWLK_TiantuThoughtUtility.FindNearbyTiantu(p, Radius, stableRequired: true);
            if (tiantu == null)
            {
                return ThoughtState.Inactive;
            }

            return ThoughtState.ActiveDefault;
        }
    }


    // =========================================================
    // 信号噪声令人焦躁：附近有不稳定的天菟种
    // =========================================================
    public class ThoughtWorker_IrritatedByTiantuSignalNoise : ThoughtWorker
    {
        private const float Radius = 10f;

        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            if (!TWLK_TiantuThoughtUtility.IsHumanlikePawn(p))
            {
                return ThoughtState.Inactive;
            }

            if (TWLK_TiantuThoughtUtility.IsTiantuPawn(p))
            {
                return ThoughtState.Inactive;
            }

            Pawn tiantu = TWLK_TiantuThoughtUtility.FindNearbyTiantu(p, Radius, unstableRequired: true);
            if (tiantu == null)
            {
                return ThoughtState.Inactive;
            }

            return ThoughtState.ActiveDefault;
        }
    }
}
