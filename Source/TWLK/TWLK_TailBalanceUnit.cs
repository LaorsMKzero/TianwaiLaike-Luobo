using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace TWLK
{
    [HarmonyPatch(typeof(PawnCapacityUtility), nameof(PawnCapacityUtility.CalculateCapacityLevel))]
    public static class TWLK_Patch_TailBalanceUnitCapacity
    {
        private const string PartDefName = "TWLK_TiantuTailBalanceUnit";
        private const float MissingTailFactor = 0.90f;

        // 同 TWLK_Patch_LifeDetectionCrystalClusterCapacity：部件记录按 BodyDef 缓存。
        private static readonly Dictionary<BodyDef, List<BodyPartRecord>> tailPartsCache =
            new Dictionary<BodyDef, List<BodyPartRecord>>();
        private static readonly List<BodyPartRecord> EmptyParts = new List<BodyPartRecord>();

        public static void Postfix(
            HediffSet diffSet,
            PawnCapacityDef capacity,
            ref float __result)
        {
            Pawn pawn = diffSet?.pawn;
            if (!TWLK_TiantuUtility.IsTiantuPawn(pawn) ||
                capacity != PawnCapacityDefOf.Moving)
            {
                return;
            }

            List<BodyPartRecord> tails = TailParts(pawn.RaceProps?.body);
            for (int i = 0; i < tails.Count; i++)
            {
                if (diffSet.PartIsMissing(tails[i]))
                {
                    __result *= MissingTailFactor;
                    return;
                }
            }
        }

        private static List<BodyPartRecord> TailParts(BodyDef body)
        {
            if (body == null)
            {
                return EmptyParts;
            }

            if (tailPartsCache.TryGetValue(body, out List<BodyPartRecord> cached))
            {
                return cached;
            }

            List<BodyPartRecord> allParts = body.AllParts;
            List<BodyPartRecord> found = new List<BodyPartRecord>();
            for (int i = 0; i < allParts.Count; i++)
            {
                if (allParts[i]?.def?.defName == PartDefName)
                {
                    found.Add(allParts[i]);
                }
            }

            tailPartsCache[body] = found;
            return found;
        }

        // 启动期预热：tailPartsCache 在容量计算路径上惰性填充，
        // 首次填充必须在主线程完成（见 TWLK_Startup）。
        internal static void Warmup()
        {
            foreach (BodyDef body in DefDatabase<BodyDef>.AllDefsListForReading)
            {
                TailParts(body);
            }
        }
    }
}
