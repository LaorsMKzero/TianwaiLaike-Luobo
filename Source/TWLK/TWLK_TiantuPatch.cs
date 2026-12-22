using System;
using System.Collections.Generic;
using HarmonyLib;
using Verse;

namespace TWLK
{
    [StaticConstructorOnStartup]
    public static class TWLK_Startup
    {
        static TWLK_Startup()
        {
            Harmony harmony = new Harmony("TWLK.Tiantu");
            TWLK_PatchSafety.Run("optional-fa", () => TWLK_FacialAnimationCompat.InstallPatches(harmony));
            TWLK_PatchSafety.ApplyClasses(harmony, typeof(TWLK_Startup).Assembly);
            TWLK_PatchSafety.Run("carrying-capacity", () => TWLK_TiantuCarryingCapacityUtility.ApplyPatch(harmony));
            TWLK_PatchSafety.Run("no-rot", () => TWLK_NoRotForTiantu.ApplyPatches(harmony));
            TWLK_PatchSafety.Run("legacy-thing-filter", () => TWLK_LegacyThingFilterCompat.ApplyPatch(harmony));

            // 预热 def 级缓存：这些缓存挂在并行渲染/容量计算路径上惰性填充，
            // 启动期在主线程一次性填满，避免运行期并发读写 Dictionary。
            TWLK_PatchSafety.Run("profile-cache", TWLK_TiantuProfiles.Warmup);
            TWLK_PatchSafety.Run("head-cache", TWLK_HediffSet_HasHead_Patch.Warmup);
            TWLK_PatchSafety.Run("tail-cache", TWLK_Patch_TailBalanceUnitCapacity.Warmup);
            TWLK_PatchSafety.Run("antenna-cache", TWLK_Patch_LifeDetectionCrystalClusterCapacity.Warmup);

            TWLK_PatchSafety.Run("finalize-audit", () => TWLK_PatchSafety.InstallLoadAudit(harmony));
            TWLK_PatchSafety.Run("audit-capture", () => TWLK_PatchSafety.CaptureOwned(harmony));
            TWLK_PatchSafety.Run("startup-audit", () => TWLK_PatchSafety.Verify(false));
            Log.Message("[TWLK] Patch registration completed with per-feature status; inspect [TWLK] errors for degraded features.");
        }
    }

    [HarmonyPatch(typeof(PawnGenerator), nameof(PawnGenerator.GeneratePawn),
        new Type[] { typeof(PawnGenerationRequest) })]
    [HarmonyPriority(Priority.Low)]
    public static class TWLK_Patch_PawnGenerator_GeneratePawn
    {
        [HarmonyPriority(Priority.First)]
        public static void Prefix(PawnGenerationRequest __0, out TWLK_TiantuGeneration.Invocation __state)
        {
            __state = TWLK_TiantuGeneration.Enter(__0);
        }

        public static Exception Finalizer(Exception __exception, TWLK_TiantuGeneration.Invocation __state)
        {
            TWLK_TiantuGeneration.Exit(__state);
            return __exception;
        }

        public static void Postfix(Pawn __result)
        {
            TWLK_TiantuStyleUtility.EnforceStyle(__result);
        }
    }

    // 天菟的“头”是 TWLK_TiantuHeadModule 模块，原版 HasHead 认不出它，
    // 于是把 false 存进 cachedHasHead 并一直返回它。结果本 postfix 每次访问
    // 都要自己重算一遍，而 HasHead 在渲染路径上每个被绘制小人每帧都读
    // （PawnRenderer.DefaultRenderFlagsNow ← ParallelGetPreRenderResults ← RenderPawnAt），
    // 还有 PawnRenderNode_Head.GraphicFor、RenderPortrait 等调用点。
    // 原写法 GetNotMissingParts().Any(...) 每次分配一个迭代器状态机并遍历全身部件。
    // 现行写法：头部部件记录只由 BodyDef 决定，按 def 缓存后逐个问 PartIsMissing
    // （纯 for 循环、零分配），与原写法语义等价——原版 GetNotMissingParts 的过滤条件
    // 就是 !PartIsMissing(part)。
    [HarmonyPatch(typeof(HediffSet), "get_HasHead")]
    public static class TWLK_HediffSet_HasHead_Patch
    {
        private static readonly Dictionary<BodyDef, List<BodyPartRecord>> headPartsCache =
            new Dictionary<BodyDef, List<BodyPartRecord>>();

        public static void Postfix(HediffSet __instance, ref bool __result)
        {
            if (__result || !TWLK_TiantuUtility.IsTiantuPawn(__instance?.pawn))
            {
                return;
            }

            List<BodyPartRecord> headParts = HeadParts(__instance.pawn.RaceProps?.body);
            for (int i = 0; i < headParts.Count; i++)
            {
                if (!__instance.PartIsMissing(headParts[i]))
                {
                    __result = true;
                    return;
                }
            }
        }

        private static List<BodyPartRecord> HeadParts(BodyDef body)
        {
            if (body == null)
            {
                return EmptyParts;
            }

            if (headPartsCache.TryGetValue(body, out List<BodyPartRecord> cached))
            {
                return cached;
            }

            List<BodyPartRecord> allParts = body.AllParts;
            List<BodyPartRecord> found = new List<BodyPartRecord>();
            for (int i = 0; i < allParts.Count; i++)
            {
                if (allParts[i]?.def?.defName == TWLK_TiantuUtility.HeadModulePartDefName)
                {
                    found.Add(allParts[i]);
                }
            }

            headPartsCache[body] = found;
            return found;
        }

        private static readonly List<BodyPartRecord> EmptyParts = new List<BodyPartRecord>();

        // 启动期预热：headPartsCache 在并行渲染路径上惰性填充，
        // 首次填充必须在主线程完成（见 TWLK_Startup）。
        internal static void Warmup()
        {
            foreach (BodyDef body in DefDatabase<BodyDef>.AllDefsListForReading)
            {
                HeadParts(body);
            }
        }
    }

    public static class TWLK_TiantuUtility
    {
        public static bool DebugLogging = false;
        public const string TiantuRaceDefName = "TWLK_Tiantu";
        public const string TiantuPawnKindDefName = "TWLK_Tiantu";
        public const string TiantuBodyDefName = "TWLK_TiantuMechanicalBody";
        public const string HeadModulePartDefName = "TWLK_TiantuHeadModule";

        public static bool IsTiantuPawn(Pawn pawn)
        {
            return TWLK_TiantuProfiles.Race(pawn) != null;
        }
    }
}
