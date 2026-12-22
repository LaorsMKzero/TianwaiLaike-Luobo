using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using Verse;

namespace TWLK
{
    [HarmonyPatch(typeof(PawnCapacityUtility), nameof(PawnCapacityUtility.CalculateCapacityLevel))]
    public static class TWLK_Patch_LifeDetectionCrystalClusterCapacity
    {
        private const string PartDefName = "TWLK_TiantuLifeDetectionCrystalCluster";
        private const float PenaltyPerMissingCluster = 0.10f;

        // 部件记录只由 BodyDef 决定：缓存后不必每次容量计算都遍历全身比字符串。
        private static readonly Dictionary<BodyDef, List<BodyPartRecord>> clusterPartsCache =
            new Dictionary<BodyDef, List<BodyPartRecord>>();
        private static readonly List<BodyPartRecord> EmptyParts = new List<BodyPartRecord>();

        public static void Postfix(
            HediffSet diffSet,
            PawnCapacityDef capacity,
            ref float __result)
        {
            Pawn pawn = diffSet?.pawn;
            if (!TWLK_TiantuUtility.IsTiantuPawn(pawn) ||
                (capacity != PawnCapacityDefOf.Sight &&
                 capacity != PawnCapacityDefOf.Hearing))
            {
                return;
            }

            List<BodyPartRecord> clusters = ClusterParts(pawn.RaceProps?.body);
            int missingClusters = 0;
            for (int i = 0; i < clusters.Count; i++)
            {
                if (diffSet.PartIsMissing(clusters[i]))
                {
                    missingClusters++;
                }
            }

            if (missingClusters > 0)
            {
                __result *= 1f - PenaltyPerMissingCluster * missingClusters;
            }
        }

        private static List<BodyPartRecord> ClusterParts(BodyDef body)
        {
            if (body == null)
            {
                return EmptyParts;
            }

            if (clusterPartsCache.TryGetValue(body, out List<BodyPartRecord> cached))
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

            clusterPartsCache[body] = found;
            return found;
        }

        // 启动期预热：clusterPartsCache 在容量计算路径上惰性填充，
        // 首次填充必须在主线程完成（见 TWLK_Startup）。
        internal static void Warmup()
        {
            foreach (BodyDef body in DefDatabase<BodyDef>.AllDefsListForReading)
            {
                ClusterParts(body);
            }
        }

        /// <summary>
        /// 探测晶角是否还有至少一个在位——「大量静默信号」思绪靠它判定失去角后不再受影响。
        /// 与上面的容量补丁共用同一份按 BodyDef 缓存的部件记录。
        /// </summary>
        internal static bool HasAnyCluster(Pawn pawn)
        {
            HediffSet diffSet = pawn?.health?.hediffSet;
            if (diffSet == null)
            {
                return false;
            }

            List<BodyPartRecord> clusters = ClusterParts(pawn.RaceProps?.body);
            for (int i = 0; i < clusters.Count; i++)
            {
                if (!diffSet.PartIsMissing(clusters[i]))
                {
                    return true;
                }
            }

            return false;
        }
    }

    [HarmonyPatch(typeof(PawnWoundDrawer), "WriteCache")]
    public static class TWLK_Patch_LifeDetectionCrystalClusterWoundGraphics
    {
        private const string PartDefName = "TWLK_TiantuLifeDetectionCrystalCluster";

        public static bool SuppressWoundGraphic(Hediff hediff)
        {
            return hediff?.Part?.def?.defName == PartDefName;
        }

        public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            // Do not mutate a partial candidate. Zero or multiple matches must
            // return the complete original IL, not a guessed filtering point.
            var original = new List<CodeInstruction>(instructions);
            var codes = original.ConvertAll(code => new CodeInstruction(code));
            MethodInfo partGetter = AccessTools.PropertyGetter(typeof(Hediff), nameof(Hediff.Part));
            MethodInfo filter = AccessTools.Method(typeof(TWLK_Patch_LifeDetectionCrystalClusterWoundGraphics), nameof(SuppressWoundGraphic));
            var matches = new List<int>();
            if (partGetter != null && filter != null)
                for (int i = 0; i + 4 < codes.Count; i++)
                {
                    MethodInfo method = codes[i].operand as MethodInfo;
                    int local = LocalIndex(codes[i + 1], true);
                    if (method == null || method.Name != "get_Item" || method.ReturnType != typeof(Hediff) ||
                        local < 0 || LocalIndex(codes[i + 2], false) != local || !partGetter.Equals(codes[i + 3].operand) ||
                        (codes[i + 4].opcode != OpCodes.Brfalse && codes[i + 4].opcode != OpCodes.Brfalse_S)) continue;
                    matches.Add(i);
                }
            if (matches.Count != 1)
            {
                TWLK_PatchSafety.Degraded("antenna-wound-filter", "IL match count=" + matches.Count + "; retaining all original wound drawing (no health data changed)");
                return original;
            }
            int index = matches[0];
            // Copy the existing valid ldloc instruction: short-form stloc_0 has
            // no operand and must never become ldloc.s(null).
            var read = new CodeInstruction(codes[index + 2]);
            codes[index + 2].labels.Clear();
            codes[index + 2].blocks.Clear();
            codes.InsertRange(index + 2, new[] { read, new CodeInstruction(OpCodes.Call, filter),
                new CodeInstruction(OpCodes.Brtrue, codes[index + 4].operand) });
            TWLK_PatchSafety.Supported("antenna-wound-filter", "exactly one typed local/part branch; original labels and exception blocks preserved");
            return codes;
        }

        private static int LocalIndex(CodeInstruction code, bool store)
        {
            OpCode op = code.opcode;
            if (op == (store ? OpCodes.Stloc_0 : OpCodes.Ldloc_0)) return 0;
            if (op == (store ? OpCodes.Stloc_1 : OpCodes.Ldloc_1)) return 1;
            if (op == (store ? OpCodes.Stloc_2 : OpCodes.Ldloc_2)) return 2;
            if (op == (store ? OpCodes.Stloc_3 : OpCodes.Ldloc_3)) return 3;
            if (op != (store ? OpCodes.Stloc : OpCodes.Ldloc) && op != (store ? OpCodes.Stloc_S : OpCodes.Ldloc_S)) return -1;
            if (code.operand is LocalBuilder local) return local.LocalIndex;
            if (code.operand is LocalVariableInfo variable) return variable.LocalIndex;
            if (code.operand is byte small) return small;
            if (code.operand is int index) return index;
            return -1;
        }
    }
}
