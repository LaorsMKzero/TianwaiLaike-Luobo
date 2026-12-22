using HarmonyLib;
using RimWorld;
using Verse;

namespace TWLK
{
    [HarmonyPatch(typeof(PawnRenderNodeWorker), nameof(PawnRenderNodeWorker.CanDrawNow))]
    internal static class TWLK_StealthSuitTailVisibility
    {
        private static void Postfix(PawnRenderNode node, PawnDrawParms parms, ref bool __result)
        {
            if (!__result || node?.Props?.debugLabel != "TiantuRabbitTail") return;
            Pawn pawn = parms.pawn;
            if (!TWLK_TiantuUtility.IsTiantuPawn(pawn) || pawn.apparel == null) return;
            foreach (Apparel apparel in pawn.apparel.WornApparel)
            {
                if (apparel.def.defName != CompApparelFinalDodgeBonus.SuitDefName) continue;
                __result = false;
                return;
            }
        }
    }
}
