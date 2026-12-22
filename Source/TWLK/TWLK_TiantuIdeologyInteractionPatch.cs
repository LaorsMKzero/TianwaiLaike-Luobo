using HarmonyLib;
using RimWorld;
using Verse;

namespace TWLK
{
    // 天菟无意识形态：禁止对其发起「转化信仰」互动。
    // 用 RandomSelectionWeight 权重归零，避免 TryInteractRandomly 选中后再失败刷红字。
    // TryInteractWith 仅作硬拦（手动/其它路径），返回 false 属预期，不额外打日志。
    [HarmonyPatch(typeof(InteractionWorker_ConvertIdeoAttempt), "RandomSelectionWeight")]
    public static class TWLK_TiantuConvertIdeoWeightPatch
    {
        public static void Postfix(Pawn recipient, ref float __result)
        {
            if (__result <= 0f || !TWLK_TiantuUtility.IsTiantuPawn(recipient))
            {
                return;
            }

            // 无 Ideo 时不可转化；有 Ideo 也按设计不接受原版转化。
            __result = 0f;
        }
    }

    [HarmonyPatch(typeof(Pawn_InteractionsTracker), "TryInteractWith")]
    public static class TWLK_TiantuIdeologyInteractionPatch
    {
        public static bool Prefix(Pawn recipient, InteractionDef intDef)
        {
            if (intDef != InteractionDefOf.ConvertIdeoAttempt ||
                !TWLK_TiantuUtility.IsTiantuPawn(recipient))
            {
                return true;
            }

            return false;
        }
    }
}
