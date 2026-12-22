using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace TWLK
{
    public class ChoiceLetter_TiantuJoin : ChoiceLetter
    {
        public Pawn tiantu;
        public bool isFollowupQuestion;
        protected bool loadLegacyTiantuReference;

        public override void OpenLetter()
        {
            Texture2D portrait = Dialog_TiantuJoinPortrait.Portrait;
            if (portrait == null)
            {
                base.OpenLetter();
                return;
            }

            DiaNode node = new DiaNode(Text);
            node.options.AddRange(Choices);
            Find.WindowStack.Add(new Dialog_TiantuJoinPortrait(
                node, relatedFaction, radioMode, title, portrait));
        }

        public override IEnumerable<DiaOption> Choices
        {
            get
            {
                if (IsTiantuAvailable() && tiantu.Spawned && !tiantu.IsPrisoner && !tiantu.IsSlave)
                {
                    yield return new DiaOption(
                        TWLK_Translation.Get("TWLK_Choice_AcceptTiantu")
                    )
                    {
                        action = AcceptTiantu,
                        resolveTree = true
                    };
                }
                else
                {
                    yield return new DiaOption(
                        TWLK_Translation.Get("TWLK_Choice_AcceptTiantu")
                    )
                    {
                        disabled = true,
                        disabledReason =
                            TWLK_Translation.Get("TWLK_Choice_TiantuUnavailable"),
                        resolveTree = true
                    };
                }

                if (IsTiantuAvailable() && !tiantu.IsPrisoner && !tiantu.IsSlave &&
                    tiantu.Faction != Faction.OfPlayer)
                {
                    TWLK_GameComponent component =
                        Current.Game?.GetComponent<TWLK_GameComponent>();
                    if (!isFollowupQuestion &&
                        (component == null ||
                         !component.HasTiantuObservationBeenChosen()))
                    {
                        yield return new DiaOption(
                            TWLK_Translation.Get("TWLK_Choice_KeepTiantuWaiting"))
                        {
                            action = KeepTiantuWaiting,
                            resolveTree = true
                        };
                    }

                    yield return new DiaOption(
                        TWLK_Translation.Get("TWLK_Choice_RejectTiantu"))
                    {
                        action = RejectTiantu,
                        resolveTree = true
                    };
                }
            }
        }

        public override bool CanDismissWithRightClick
        {
            get
            {
                return IsDecisionFinished();
            }
        }

        private bool IsTiantuAvailable()
        {
            return tiantu != null &&
                   !tiantu.Destroyed &&
                   !tiantu.Dead;
        }

        private bool IsDecisionFinished()
        {
            return !IsTiantuAvailable() || tiantu.IsPrisoner || tiantu.IsSlave ||
                   tiantu.Faction == Faction.OfPlayer;
        }

        private void AcceptTiantu()
        {
            TWLK_GameComponent component =
                Current.Game?.GetComponent<TWLK_GameComponent>();

            if (!IsTiantuAvailable())
            {
                if (component != null &&
                    component.pendingTiantu == tiantu)
                {
                    component.pendingTiantu = null;
                }

                RemoveThisLetter();
                return;
            }

            // Captivity is handled by native recruitment or emancipation. A stale
            // invitation must not change faction while leaving prisoner/slave flags.
            if (!tiantu.Spawned || tiantu.IsPrisoner || tiantu.IsSlave) return;
            /*
             * 防止菟丝鹓在加入殖民地之前离开地图。
             */
            if (tiantu.mindState != null)
            {
                tiantu.mindState.exitMapAfterTick = -1;
            }

            /*
             * 菟丝鹓可能仍然属于事件创建的 Lord。
             * 在改变阵营之前先通知 Lord 移除她。
             */
            if (tiantu.Spawned)
            {
                Lord lord = tiantu.GetLord();

                if (lord != null)
                {
                    lord.Notify_PawnLost(
                        tiantu,
                        PawnLostCondition.ChangedFaction
                    );
                }
            }

            /*
             * 正式将菟丝鹓加入玩家阵营。
             *
             * 这里只改变阵营，不主动分配意识形态。
             * 她会保留当前的无信仰状态，之后可由正常的
             * 意识形态传播和转化机制改变信仰。
             */
            if (tiantu.Faction != Faction.OfPlayer)
            {
                tiantu.SetFaction(Faction.OfPlayer);
            }

            /*
             * 清除加入前的等待任务或事件任务，
             * 让玩家阵营的工作系统重新为她分配任务。
             */
            if (tiantu.jobs != null)
            {
                tiantu.jobs.StopAll();
            }

            if (tiantu.mindState != null)
            {
                tiantu.mindState.exitMapAfterTick = -1;
            }

            /*
             * 通过 GameComponent 的统一方法完成接纳登记。
             * 该方法会保留唯一菟丝鹓引用、清除等待引用，
             * 并刷新角色图形。
             */
            if (component != null)
            {
                component.MarkTiantuAccepted(tiantu);
            }

            Messages.Message(
                TWLK_Translation.Get("TWLK_Message_TiantuAccepted"),
                tiantu,
                MessageTypeDefOf.PositiveEvent
            );

            RemoveThisLetter();
        }

        private void KeepTiantuWaiting()
        {
            if (!IsTiantuAvailable())
            {
                ClearInvalidPendingTiantu();
                RemoveThisLetter();
                return;
            }

            if (tiantu.Faction == Faction.OfPlayer)
            {
                ClearInvalidPendingTiantu();
                RemoveThisLetter();
                return;
            }

            TWLK_GameComponent component =
                Current.Game?.GetComponent<TWLK_GameComponent>();

            /*
             * 使用统一注册方法保存菟丝鹓。
             * RegisterTiantu 会防止同一存档注册第二个菟丝鹓，
             * 并处理图形初始化。
             */
            if (component == null || !component.RegisterTiantu(tiantu)) return;
            component.ScheduleTiantuQuestion();
            component.ForcePendingTiantuWait();

            Messages.Message(
                TWLK_Translation.Get("TWLK_Message_TiantuWaiting"),
                tiantu,
                MessageTypeDefOf.NeutralEvent
            );

            /*
             * 这里故意不调用 RemoveThisLetter。
             *
             * resolveTree 只关闭当前信件对话框。
             * 信件本身继续保留，玩家之后仍然可以重新打开
             * 并接纳菟丝鹓。
             */
        }

        private void ClearInvalidPendingTiantu()
        {
            TWLK_GameComponent component =
                Current.Game?.GetComponent<TWLK_GameComponent>();

            if (component != null &&
                component.pendingTiantu == tiantu)
            {
                component.pendingTiantu = null;
            }
        }

        private void RemoveThisLetter()
        {
            if (Find.LetterStack != null)
            {
                Find.LetterStack.RemoveLetter(this);
            }
        }

        public static void RemoveLettersForPawn(Pawn pawn)
        {
            RemoveLettersForPawn(pawn, null);
        }

        internal static void RemoveLettersForPawn(Pawn pawn, ChoiceLetter_TiantuJoin retainedLetter)
        {
            if (pawn == null || Find.LetterStack == null)
            {
                return;
            }

            foreach (ChoiceLetter_TiantuJoin letter in
                Find.LetterStack.LettersListForReading
                    .OfType<ChoiceLetter_TiantuJoin>()
                    .Where(letter => letter.tiantu == pawn && letter != retainedLetter)
                    .ToList())
            {
                Find.LetterStack.RemoveLetter(letter);
            }
        }

        public static bool RemoveFinishedLetters()
        {
            if (Find.LetterStack == null)
            {
                return false;
            }

            List<ChoiceLetter_TiantuJoin> finishedLetters =
                Find.LetterStack.LettersListForReading
                    .OfType<ChoiceLetter_TiantuJoin>()
                    .Where(letter => letter.IsDecisionFinished())
                    .ToList();

            foreach (ChoiceLetter_TiantuJoin letter in finishedLetters)
            {
                Find.LetterStack.RemoveLetter(letter);
            }

            return finishedLetters.Count > 0;
        }

        public override void ExposeData()
        {
            base.ExposeData();

            Scribe_References.Look(
                ref tiantu,
                Scribe.mode != LoadSaveMode.Saving && loadLegacyTiantuReference
                    ? "TWLK_lonos" : "TWLK_tiantu"
            );

            Scribe_Values.Look(
                ref isFollowupQuestion,
                "TWLK_isFollowupQuestion",
                false);

        }

        private void RejectTiantu()
        {
            TWLK_GameComponent component =
                Current.Game?.GetComponent<TWLK_GameComponent>();
            if (component != null)
            {
                component.RejectTiantu(tiantu);
                return;
            }

            RemoveLettersForPawn(tiantu);
            TWLK_GameComponent.LeaveTiantu(tiantu);
        }
    }

    // Retained solely so active letters from pre-Tiantu saves can deserialize.
    public class ChoiceLetter_LonosJoin : ChoiceLetter_TiantuJoin
    {
        public override void ExposeData()
        {
            if (Scribe.mode == LoadSaveMode.LoadingVars)
                loadLegacyTiantuReference = Scribe.loader.curXmlParent["TWLK_tiantu"] == null &&
                    Scribe.loader.curXmlParent["TWLK_lonos"] != null;
            base.ExposeData();
        }
    }
}
