using HarmonyLib;
using Verse;

namespace TWLK
{
    [HarmonyPatch(typeof(PawnRenderNodeWorker), nameof(PawnRenderNodeWorker.ScaleFor))]
    public static class TWLK_Patch_TiantuHeadScale
    {
        private const float HeadScale = 0.95f;

        public static void Postfix(
            PawnRenderNode node,
            PawnDrawParms parms,
            ref UnityEngine.Vector3 __result)
        {
            // 先比 tagDef 再查种族：本 postfix 对全游戏每个渲染节点每帧触发，
            // 非 Head 节点直接退出，避免每个节点都付一次 GetModExtension 扫描。
            if (node?.Props?.tagDef?.defName != "Head" ||
                !TWLK_TiantuUtility.IsTiantuPawn(parms.pawn))
            {
                return;
            }

            // The Head node is the parent of hair, head attachments and ApparelHead.
            __result.x *= HeadScale;
            __result.z *= HeadScale;
        }
    }
}
