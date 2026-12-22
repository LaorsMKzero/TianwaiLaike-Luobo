using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace TWLK
{
    /// <summary>
    /// 天菟在以下两类互动中获得记忆：
    /// 被别人救治 = 被保护（救治含治疗与从倒地救起）；被别人夸奖 = 受善待。
    /// 记忆的接收方都是天菟本人，被保护那条是 Thought_MemorySocial，
    /// 必须把施救者作为 otherPawn 传进去（她记住的是具体那个人）。
    /// </summary>
    internal static class TWLK_TiantuMoodTriggers
    {
        internal const string ProtectedThought = "TWLK_Thought_ProtectedByTiantu";
        internal const string TreatedKindlyThought = "TWLK_TreatedKindly";

        // 已有"同一施救者"的这条记忆就不再叠加：一次治疗会按 hediff 逐条调用
        // DoTend，不加这道闸会把一次救治刷成满层。被保护是社交记忆，按
        // (def, otherPawn) 分实例——换个人救就再记一条，def 的 stackLimit 封顶。
        internal static void GiveProtected(Pawn tiantu, Pawn rescuer)
        {
            if (!CanReceive(tiantu, rescuer))
            {
                return;
            }

            ThoughtDef def = DefDatabase<ThoughtDef>.GetNamedSilentFail(ProtectedThought);
            if (def != null && HasMemoryFrom(tiantu, def, rescuer))
            {
                return;
            }

            TWLK_TiantuThoughtUtility.TryGiveMemory(tiantu, ProtectedThought, rescuer);
        }

        // 每次 KindWords 都是独立互动，不会像 DoTend 一样对同一事件多次回调。
        // “受善待”按事件叠加，由 Def 的 stackLimit 限制为最多 5 层。
        internal static void GiveTreatedKindly(Pawn tiantu, Pawn other)
        {
            if (!CanReceive(tiantu, other))
            {
                return;
            }

            TWLK_TiantuThoughtUtility.TryGiveMemory(tiantu, TreatedKindlyThought);
        }

        private static bool HasMemoryFrom(Pawn tiantu, ThoughtDef def, Pawn otherPawn)
        {
            List<Thought_Memory> memories = tiantu.needs.mood.thoughts.memories.Memories;
            for (int i = 0; i < memories.Count; i++)
            {
                if (memories[i].def == def && memories[i].otherPawn == otherPawn)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool CanReceive(Pawn tiantu, Pawn other)
        {
            if (other == null || other == tiantu || other.Dead)
            {
                return false;
            }

            if (tiantu?.needs?.mood?.thoughts?.memories == null)
            {
                return false;
            }

            return TWLK_TiantuUtility.IsTiantuPawn(tiantu);
        }
    }

    /// <summary>被治疗：原版每次治疗结算都走 TendUtility.DoTend(doctor, patient, medicine)。</summary>
    [HarmonyPatch(typeof(TendUtility), nameof(TendUtility.DoTend))]
    public static class TWLK_Patch_TiantuTended
    {
        public static void Postfix(Pawn doctor, Pawn patient)
        {
            TWLK_TiantuMoodTriggers.GiveProtected(patient, doctor);
        }
    }

    /// <summary>
    /// 被救起：原版把倒地小人抱上床走 RestUtility.TuckIntoBed；
    /// 参数 takee=被救者、taker=救人者、rescued=本次是否属于救援（普通放床不算）。
    /// </summary>
    [HarmonyPatch(typeof(RestUtility), "TuckIntoBed")]
    public static class TWLK_Patch_TiantuRescued
    {
        public static void Postfix(Pawn takee, Pawn taker, bool rescued)
        {
            if (!rescued)
            {
                return;
            }

            TWLK_TiantuMoodTriggers.GiveProtected(takee, taker);
        }
    }

    /// <summary>被夸奖：原版社交互动 KindWords（1.6 的 InteractionDefOf 没有这个字段，按 defName 取）。天菟是接收方时给「受善待」。</summary>
    [HarmonyPatch(typeof(Pawn_InteractionsTracker), "TryInteractWith")]
    public static class TWLK_Patch_TiantuPraised
    {
        private static readonly Func<Pawn_InteractionsTracker, Pawn> TrackerPawn =
            TWLK_PatchSafety.FieldGetter<Pawn_InteractionsTracker, Pawn>("pawn");

        private static InteractionDef kindWords;
        private static bool kindWordsResolved;

        private static InteractionDef KindWords()
        {
            if (!kindWordsResolved)
            {
                kindWords = DefDatabase<InteractionDef>.GetNamedSilentFail("KindWords");
                kindWordsResolved = true;
            }

            return kindWords;
        }

        public static void Postfix(
            Pawn_InteractionsTracker __instance,
            Pawn recipient,
            InteractionDef intDef,
            ref bool __result)
        {
            if (!__result || intDef == null || intDef != KindWords() ||
                __instance == null || recipient == null)
            {
                return;
            }

            if (TrackerPawn == null)
            {
                Log.WarningOnce("[TWLK] KindWords owner unavailable; cannot safely attribute the protective mood event.", 168024102);
                return;
            }
            TWLK_TiantuMoodTriggers.GiveTreatedKindly(recipient, TrackerPawn(__instance));
        }
    }
}
