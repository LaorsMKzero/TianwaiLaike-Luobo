using RimWorld;
using Verse;

namespace TWLK
{
    /// <summary>
    /// 普通人对菟丝鹓/天菟的社交评价：
    /// “仿生天菟”
    /// </summary>
    public class ThoughtWorker_Social_TiantuBionicPresence : ThoughtWorker
{
    protected override ThoughtState CurrentSocialStateInternal(Pawn observer, Pawn target)
    {
        if (observer == null || target == null)
        {
            return ThoughtState.Inactive;
        }

        if (observer == target)
        {
            return ThoughtState.Inactive;
        }

        if (!TWLK_TiantuThoughtUtility.IsHumanlikePawn(observer))
        {
            return ThoughtState.Inactive;
        }

        if (!TWLK_TiantuThoughtUtility.IsHumanlikePawn(target))
        {
            return ThoughtState.Inactive;
        }

        if (!TWLK_TiantuThoughtUtility.IsTiantuPawn(target))
        {
            return ThoughtState.Inactive;
        }

        // 天菟自己不对另一个天菟触发这个评价。
        if (TWLK_TiantuThoughtUtility.IsTiantuPawn(observer))
        {
            return ThoughtState.Inactive;
        }

        // 特殊意识形态走专属社交评价，避免和普通评价叠加。
        if (TWLK_TiantuThoughtUtility.IsTranshumanist(observer))
        {
            return ThoughtState.Inactive;
        }

        if (TWLK_TiantuThoughtUtility.IsBodyPuristOrNaturePrimacy(observer))
        {
            return ThoughtState.Inactive;
        }

        return ThoughtState.ActiveDefault;
    }
}


    /// <summary>
    /// 超人类主义者对菟丝鹓的正面社交评价。
    /// </summary>
    public class ThoughtWorker_Social_TranshumanistAdmiresTiantu : ThoughtWorker
    {
        protected override ThoughtState CurrentSocialStateInternal(Pawn observer, Pawn target)
        {
            if (observer == null || target == null)
            {
                return ThoughtState.Inactive;
            }

            if (observer == target)
            {
                return ThoughtState.Inactive;
            }

            if (!TWLK_TiantuThoughtUtility.IsHumanlikePawn(observer))
            {
                return ThoughtState.Inactive;
            }

            if (!TWLK_TiantuThoughtUtility.IsHumanlikePawn(target))
            {
                return ThoughtState.Inactive;
            }

            if (!TWLK_TiantuThoughtUtility.IsTiantuPawn(target))
            {
                return ThoughtState.Inactive;
            }

            if (TWLK_TiantuThoughtUtility.IsTiantuPawn(observer))
            {
                return ThoughtState.Inactive;
            }

            if (!TWLK_TiantuThoughtUtility.IsTranshumanist(observer))
            {
                return ThoughtState.Inactive;
            }

            return ThoughtState.ActiveDefault;
        }
    }


    /// <summary>
    /// 肉体纯净/自然至上者对菟丝鹓的负面社交评价。
    /// </summary>
    public class ThoughtWorker_Social_BodyPuristDislikesTiantu : ThoughtWorker
    {
        protected override ThoughtState CurrentSocialStateInternal(Pawn observer, Pawn target)
        {
            if (observer == null || target == null)
            {
                return ThoughtState.Inactive;
            }

            if (observer == target)
            {
                return ThoughtState.Inactive;
            }

            if (!TWLK_TiantuThoughtUtility.IsHumanlikePawn(observer))
            {
                return ThoughtState.Inactive;
            }

            if (!TWLK_TiantuThoughtUtility.IsHumanlikePawn(target))
            {
                return ThoughtState.Inactive;
            }

            if (!TWLK_TiantuThoughtUtility.IsTiantuPawn(target))
            {
                return ThoughtState.Inactive;
            }

            if (TWLK_TiantuThoughtUtility.IsTiantuPawn(observer))
            {
                return ThoughtState.Inactive;
            }

            if (!TWLK_TiantuThoughtUtility.IsBodyPuristOrNaturePrimacy(observer))
            {
                return ThoughtState.Inactive;
            }

            return ThoughtState.ActiveDefault;
        }
    }


    /// <summary>
    /// 菟丝鹓对殖民者的社交评价：
    /// 她会略微信任同阵营的人。
    /// </summary>
    public class ThoughtWorker_Social_TiantuTrustsColonyMember : ThoughtWorker
    {
        protected override ThoughtState CurrentSocialStateInternal(Pawn observer, Pawn target)
        {
            if (observer == null || target == null)
            {
                return ThoughtState.Inactive;
            }

            if (observer == target)
            {
                return ThoughtState.Inactive;
            }

            // observer 是评价者。这里要求评价者是菟丝鹓/天菟。
            if (!TWLK_TiantuThoughtUtility.IsTiantuPawn(observer))
            {
                return ThoughtState.Inactive;
            }

            if (!TWLK_TiantuThoughtUtility.IsHumanlikePawn(target))
            {
                return ThoughtState.Inactive;
            }

            if (target.Faction == null || observer.Faction == null)
            {
                return ThoughtState.Inactive;
            }

            if (target.Faction != observer.Faction)
            {
                return ThoughtState.Inactive;
            }

            return ThoughtState.ActiveDefault;
        }
    }
}
