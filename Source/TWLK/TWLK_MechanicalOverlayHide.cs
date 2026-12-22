using System;
using HarmonyLib;
using RimWorld;
using Verse;

namespace TWLK
{
    /// <summary>
    /// 装备复合型仿生机壳时隐藏基因机械覆盖层；拆除后恢复。
    /// </summary>
    public static class TWLK_MechanicalOverlayHide
    {
        public const string OverlayDebugLabel = "TiantuMechanicalOverlay";
        public const string CompositeShellDefName = "TWLK_CompositeBionicShell";
        public const string LegacyShellDefName = "TWLK_BionicShell";

        private sealed class ShellCache
        {
            internal bool ready;
            internal bool value;
            internal int hediffCount;
        }

        // CanDrawNow 每帧每覆盖层节点调用；按 pawn 缓存扫描结果。
        // hediff 数变化即重扫；生壳增删的两个 postfix 会额外显式失效。
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Pawn, ShellCache>
            shellCaches = new System.Runtime.CompilerServices.ConditionalWeakTable<Pawn, ShellCache>();

        public static bool HasShellCovering(Pawn pawn)
        {
            if (pawn?.health?.hediffSet?.hediffs == null)
            {
                return false;
            }

            var hediffs = pawn.health.hediffSet.hediffs;
            ShellCache cache = shellCaches.GetOrCreateValue(pawn);
            if (cache.ready && cache.hediffCount == hediffs.Count)
            {
                return cache.value;
            }

            bool has = false;
            for (int i = 0; i < hediffs.Count; i++)
            {
                Hediff hediff = hediffs[i];
                if (hediff?.def == null)
                {
                    continue;
                }

                string name = hediff.def.defName;
                if (name == CompositeShellDefName || name == LegacyShellDefName)
                {
                    has = true;
                    break;
                }
            }

            cache.value = has;
            cache.hediffCount = hediffs.Count;
            cache.ready = true;
            return has;
        }

        internal static void InvalidateShellCache(Pawn pawn)
        {
            if (pawn != null && shellCaches.TryGetValue(pawn, out ShellCache cache))
            {
                cache.ready = false;
            }
        }

        public static bool IsMechanicalOverlayNode(PawnRenderNode node)
        {
            if (node?.Props == null)
            {
                return false;
            }

            return node.Props.debugLabel == OverlayDebugLabel;
        }

        public static void NotifyGraphicsDirty(Pawn pawn)
        {
            if (pawn?.Drawer?.renderer == null)
            {
                return;
            }

            try
            {
                pawn.Drawer.renderer.SetAllGraphicsDirty();
            }
            catch
            {
            }
        }
    }

    /// <summary>
    /// 基因机械覆盖层绘制：有仿生机壳时不画。
    /// </summary>
    public class PawnRenderNodeWorker_TWLK_MechanicalOverlay : PawnRenderNodeWorker_AttachmentBody
    {
        public override bool CanDrawNow(PawnRenderNode node, PawnDrawParms parms)
        {
            if (!base.CanDrawNow(node, parms))
            {
                return false;
            }

            Pawn pawn = parms.pawn;
            if (pawn == null)
            {
                return true;
            }

            return !TWLK_MechanicalOverlayHide.HasShellCovering(pawn);
        }
    }

    [HarmonyPatch(typeof(Pawn_HealthTracker))]
    [HarmonyPatch(nameof(Pawn_HealthTracker.AddHediff), new Type[]
    {
        typeof(Hediff),
        typeof(BodyPartRecord),
        typeof(DamageInfo?),
        typeof(DamageWorker.DamageResult)
    })]
    public static class TWLK_Patch_ShellAdd_RefreshGraphics
    {
        public static void Postfix(Pawn_HealthTracker __instance, Hediff hediff)
        {
            if (hediff?.def == null)
            {
                return;
            }

            string name = hediff.def.defName;
            if (name != TWLK_MechanicalOverlayHide.CompositeShellDefName &&
                name != TWLK_MechanicalOverlayHide.LegacyShellDefName)
            {
                return;
            }

            TWLK_MechanicalOverlayHide.InvalidateShellCache(
                TWLK_TiantuImmunityUtility.GetPawnFromHealthTracker(__instance));
            TWLK_MechanicalOverlayHide.NotifyGraphicsDirty(
                TWLK_TiantuImmunityUtility.GetPawnFromHealthTracker(__instance));
        }
    }

    [HarmonyPatch(typeof(Pawn_HealthTracker), nameof(Pawn_HealthTracker.RemoveHediff))]
    public static class TWLK_Patch_ShellRemove_RefreshGraphics
    {
        public static void Postfix(Pawn_HealthTracker __instance, Hediff hediff)
        {
            if (hediff?.def == null)
            {
                return;
            }

            string name = hediff.def.defName;
            if (name != TWLK_MechanicalOverlayHide.CompositeShellDefName &&
                name != TWLK_MechanicalOverlayHide.LegacyShellDefName)
            {
                return;
            }

            TWLK_MechanicalOverlayHide.InvalidateShellCache(
                TWLK_TiantuImmunityUtility.GetPawnFromHealthTracker(__instance));
            TWLK_MechanicalOverlayHide.NotifyGraphicsDirty(
                TWLK_TiantuImmunityUtility.GetPawnFromHealthTracker(__instance));
        }
    }
}
