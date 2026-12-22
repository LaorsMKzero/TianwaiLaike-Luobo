using RimWorld;
using Verse;

namespace TWLK
{
    /// <summary>
    /// Direction- and ear-style-aware render depth for the Tiantu rabbit ears.
    /// Drooping ears: the authored default Tiantu ear (TusiYuanRabbitEar art, used by
    /// 菟丝鹓 and the TWLK_TiantuAddonDefault pool entry) plus LopLong/LopShort. From the
    /// front and the back they stay behind hair and own headgear; from the side they
    /// render above both. Upright ears (StraightTall/StraightRound/FoldTip/FoldHalf): above
    /// hair and own headgear except from the back, where hair covers them.
    /// RimWorld 1.7 Humanlike reference layers: hair 62, own headgear 70..78.
    /// </summary>
    public sealed class TWLK_TiantuEarRenderWorker : PawnRenderNodeWorker_FlipWhenCrawling
    {
        private const float LayerBehindHairAndGear = 61f;
        private const float LayerAboveHairAndGear = 80f;

        public override float LayerFor(PawnRenderNode node, PawnDrawParms parms)
        {
            float? layer = EarLayer(node, parms);
            return layer.HasValue ? layer.Value + node.debugLayerOffset : base.LayerFor(node, parms);
        }

        private static float? EarLayer(PawnRenderNode node, PawnDrawParms parms)
        {
            string label = node.Props?.debugLabel;
            if (label == null || !label.Contains("TiantuRabbitEar")) return null;
            // The side view keeps every ear above hair and headgear; drooping ears only
            // drop behind them from the front and the back.
            if (label.Contains("Side")) return LayerAboveHairAndGear;
            Rot4 facing = parms.facing;
            if (facing == Rot4.North) return LayerBehindHairAndGear;
            if (facing == Rot4.South && IsDroopingEar(node.tree?.pawn)) return LayerBehindHairAndGear;
            return LayerAboveHairAndGear;
        }

        private static bool IsDroopingEar(Pawn pawn)
        {
            // No appearance (TusiYuan/菟丝鹓 profile) and TWLK_TiantuAddonDefault both use
            // the authored default ear art, which is a drooping ear. Only the four
            // upright/folded variants keep the top-most front/side depth.
            string defName = pawn?.TryGetComp<Comp_TWLK_Tiantu>()?.earAppearance?.defName;
            if (string.IsNullOrEmpty(defName)) return true;
            return !defName.Contains("StraightTall") && !defName.Contains("StraightRound")
                && !defName.Contains("FoldTip") && !defName.Contains("FoldHalf");
        }
    }
}
