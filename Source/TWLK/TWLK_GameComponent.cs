using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace TWLK
{
    public class TWLK_GameComponent : GameComponent
    {
        private const int TicksPerDay = 60000;

        private const int RetryIntervalTicks = 250;
        private const int TiantuWaitCheckIntervalTicks = 60;
        private const int TiantuDecisionTimeoutTicks = TicksPerDay * 2;
        private const int NoonTickOffset = TicksPerDay / 2;

        // 当前存档是否已经成功触发过菟丝鹓空投。
        public bool tiantuDropPodArrived;

        // 当前存档生成的唯一菟丝鹓。
        // 即使她已经加入玩家阵营，也继续保存这个引用。
        public Pawn tiantu;

        // 菟丝鹓尚未加入玩家阵营时的等待引用。
        public Pawn pendingTiantu;

        public Thing tiantuShuttle;
        private bool tiantuDecisionStarted;
        private bool tiantuInitialLetterPending;
        private int nextTiantuInitialLetterTryTick = -1;
        private bool recoverLegacyInitialLetterAfterLoad;
        private bool tiantuRescueDecisionPending;
        private int nextTiantuRescueDecisionTryTick;
        private Pawn tiantuLeavePending;
        private int nextTiantuLeaveTryTick;
        private bool loadLegacyTiantuReference;
        private bool loadLegacyPendingTiantuReference;

        // Even a dead/destroyed reference proves this unique event has a history.
        internal bool HasTiantuArrivalHistory => tiantuDropPodArrived ||
            tiantuDecisionStarted || tiantu != null || pendingTiantu != null;

        // 下一次尝试触发空投事件的游戏 tick。
        private int nextTryTick = -1;

        // 保存当前空投计划使用的 Mod 设置，设置变更后立即重新判断。
        private int appliedArrivalCondition = -1;
        private float appliedWealthThreshold = -1f;
        private float appliedTargetArrivalDay = -1f;

        // 下一次检查菟丝鹓等待状态的游戏 tick。
        private int nextTiantuWaitCheckTick;

        // 初始信件发出两天后的最终离开期限。
        private int tiantuDecisionDeadlineTick = -1;

        // 暂时观察后下一游戏日中午的第二封询问信。
        private int nextTiantuQuestionTick = -1;
        private bool tiantuQuestionSent;
        private bool tiantuObservationChosen;

        // 读档后是否需要在主线程刷新菟丝鹓图形。
        private bool refreshTiantuGraphicsAfterLoad;
        private int nextGraphicsEnsureTick;
        private int nextCasingRecountTick;
        private int nextCasingSweepTick;
        private int nextDecalStageTick;
        private int nextDevResearchUnlockTick;
        private int nextDevResearchAuditTick;
        private ResearchManager devResearchManager;
        private int devResearchDefCount = -1;
        private bool devResearchSweepComplete;
        private int devResearchEcologyRevision = -1;

        // 读档后在主线程清理无法恢复目标的旧选择信件。
        private bool cleanupTiantuDecisionAfterLoad;

        // 已处理的“天菟-配偶死亡事件”，防止死亡记忆过期后被 TickRare 重新刷新。
        private List<string> trustAnchorDeathHandledKeys = new List<string>();
        private TWLK_DailyMemoryLedger treatedAsToolDays = new TWLK_DailyMemoryLedger();
        private List<TWLK_WeaponLoadoutPreset> weaponLoadoutPresets =
            new List<TWLK_WeaponLoadoutPreset>();

        public TWLK_GameComponent(Game game)
        {
            TWLK_CasingUtility.ClearSessionCaches();
            TWLK_PersonalityCoreLifeUtility.ClearPendingDeaths();
            TWLK_TiantuImmunityUtility.ClearSessionCaches();
            TWLK_EnergyNeedUtility.ClearFullFeedPawns();
            TWLK_WeaponSustainedSound.StopAll();
        }

        internal bool TryRecordTreatedAsToolDay(Pawn pawn, int currentTick) =>
            treatedAsToolDays.TryRecord(pawn, currentTick);

        public override void GameComponentUpdate()
        {
            base.GameComponentUpdate();
            TWLK_PersonalityCoreLifeUtility.ProcessPendingDeaths();
            TWLK_WeaponSustainedSound.Update();
        }

        public override void GameComponentTick()
        {
            base.GameComponentTick();

            CleanupFinishedTiantuDecision();
            RecoverRescuedTiantuDecision();
            ReconcileTiantuReferences();
            RecoverLegacyInitialTiantuLetter();

            /*
             * ExposeData/PostLoadInit 可能运行在异步加载线程。
             * 读档后的图形刷新必须延迟到这里，在游戏主线程执行。
             */
            if (refreshTiantuGraphicsAfterLoad)
            {
                refreshTiantuGraphicsAfterLoad = false;
                /*
                 * Game.FinalizeInit and the Facial Animation bridge have
                 * already restored the saved components and prepared their
                 * palettes.  Re-marking every renderer dirty here rebuilds
                 * the full render tree on the first playable tick and can
                 * stall the first movement command.  Loading did not change
                 * the pawn's appearance, so only finish lazy initialization.
                 */
                EnsureTrackedTiantuGraphicsInitialized();
                nextGraphicsEnsureTick = (Find.TickManager?.TicksGame ?? 0) + 250;
            }
            else if (Find.TickManager != null &&
                     Find.TickManager.TicksGame >= nextGraphicsEnsureTick)
            {
                /*
                 * 平时只补全缺失的渲染树，不主动清除图形。
                 */
                EnsureTrackedTiantuGraphicsInitialized();
                nextGraphicsEnsureTick = Find.TickManager.TicksGame + 250;
            }

            TickPendingTiantuLeave();
            TickPendingTiantuWait();
            TickTiantuDecisionEvents();

            // 弹壳存活计数兜底重算（约每 30 秒）：地图卸载等路径不走 Destroy。
            if (Find.TickManager != null &&
                Find.TickManager.TicksGame >= nextCasingRecountTick)
            {
                nextCasingRecountTick = Find.TickManager.TicksGame + 1800;
                TWLK_CasingUtility.Recount();
            }

            // 弹壳超员周期扫（每秒一次）：火力停止后残留的超额弹壳也能进入淡出。
            if (Find.TickManager != null &&
                Find.TickManager.TicksGame >= nextCasingSweepTick)
            {
                nextCasingSweepTick = Find.TickManager.TicksGame + 60;
                TWLK_CasingUtility.FadeOldestIfOver();
            }

            // 每秒合并有退役弹壳的格子／口径，每批升一档；不记录地面实际弹壳数。
            if (Find.TickManager != null &&
                Find.TickManager.TicksGame >= nextDecalStageTick)
            {
                nextDecalStageTick = Find.TickManager.TicksGame + 60;
                TWLK_CasingUtility.CasingTick();
            }

            TickDevResearchUnlock();

            if (tiantuDropPodArrived)
            {
                return;
            }

            if (Find.TickManager == null)
            {
                return;
            }

            int ticksGame = Find.TickManager.TicksGame;

            ApplyArrivalSettingsIfChanged(ticksGame);

            if (nextTryTick < 0)
            {
                ScheduleNextArrivalCheck(ticksGame);
            }

            if (ticksGame < nextTryTick)
            {
                return;
            }

            if (TWLK_Mod.ArrivalCondition == TWLK_ArrivalCondition.ColonyWealth &&
                TotalPlayerColonyWealth() < TWLK_Mod.ArrivalWealthThreshold)
            {
                nextTryTick = ticksGame + RetryIntervalTicks;
                return;
            }

            nextTryTick = ticksGame + RetryIntervalTicks;

            List<Map> homeMaps = Find.Maps?
                .Where(candidate => candidate != null && candidate.IsPlayerHome)
                .ToList() ?? new List<Map>();
            Map preferredMap = Find.AnyPlayerHomeMap;
            if (preferredMap != null && homeMaps.Remove(preferredMap))
                homeMaps.Insert(0, preferredMap);

            if (homeMaps.Count == 0)
            {
                return;
            }

            IncidentDef incidentDef =
                DefDatabase<IncidentDef>.GetNamedSilentFail(
                    "TWLK_TiantuDropPodArrival"
                );

            if (incidentDef == null)
            {
                Log.ErrorOnce(
                    "[TWLK] 找不到 IncidentDef：" +
                    "TWLK_TiantuDropPodArrival。" +
                    "请检查 Defs/IncidentDefs/" +
                    "TWLK_IncidentDefs.xml。", 196240782
                );

                return;
            }

            foreach (Map map in homeMaps)
            {
                IncidentParms parms = StorytellerUtility.DefaultParmsNow(
                    incidentDef.category, map);
                parms.target = map;
                if (!incidentDef.Worker.TryExecute(parms)) continue;

                // RegisterTiantuCrashed already marks the unique arrival;
                // keep the outer guard for the normal incident lifecycle.
                tiantuDropPodArrived = true;
                break;
            }
        }

        private void TickDevResearchUnlock()
        {
            if (!TWLK_Mod.DevMode)
            {
                devResearchSweepComplete = false;
                nextDevResearchUnlockTick = 0;
                return;
            }
            if (Find.TickManager == null) return;
            int currentTick = Find.TickManager.TicksGame;
            if (currentTick < nextDevResearchUnlockTick) return;
            nextDevResearchUnlockTick = currentTick + 300;
            ResearchManager manager = Find.ResearchManager;
            if (manager == null) return;
            int count = DefDatabase<ResearchProjectDef>.DefCount;
            int ecologyRevision = TWLK_DevEcology.Revision;
            if (devResearchEcologyRevision != ecologyRevision) devResearchSweepComplete = false;
            devResearchEcologyRevision = ecologyRevision;
            if (devResearchSweepComplete && manager == devResearchManager &&
                count == devResearchDefCount && currentTick < nextDevResearchAuditTick) return;

            devResearchManager = manager;
            devResearchDefCount = count;
            devResearchSweepComplete = false;
            foreach (ResearchProjectDef project in DefDatabase<ResearchProjectDef>.AllDefs)
                if (TWLK_DevModePatches.IsEligibleResearch(project) && !project.IsFinished)
                    TWLK_DevModePatches.FinishResearch(manager, project);
            devResearchSweepComplete = true;
            // Recheck once per game day for externally reset research. Enabling,
            // loading a game, changing manager or adding defs invalidates the cache.
            nextDevResearchAuditTick = currentTick + TicksPerDay;
        }

        public void UpdateTrustAnchorDeathMemory(Pawn pawn)
        {
            TWLK_TrustAnchorUtility.Component?.Reconcile(pawn);
        }

        public bool HasGeneratedTiantu()
        {
            ReconcileTiantuReferences();

            if (tiantuDropPodArrived)
            {
                return true;
            }

            return IsValidTiantu(tiantu) ||
                   IsValidTiantu(pendingTiantu);
        }

        public List<TWLK_WeaponLoadoutPreset> GetWeaponLoadoutPresets(string weaponGroup)
        {
            return TWLK_WeaponLoadoutPresetUtility.ForGroup(
                weaponLoadoutPresets,
                weaponGroup);
        }

        public void SaveWeaponLoadoutPreset(
            string weaponGroup,
            string presetName,
            string barrel,
            string feed,
            string sight,
            string grip,
            string special, string muzzle = null, TWLK_AttachmentVisualAdjustment visualAdjustment = null,
            string railKnife = null)
            => SaveWeaponLoadoutPresetWithStock(weaponGroup, presetName, barrel, feed, sight, grip, special, muzzle, visualAdjustment, railKnife, null);

        internal void SaveWeaponLoadoutPresetWithStock(
            string weaponGroup,
            string presetName,
            string barrel,
            string feed,
            string sight,
            string grip,
            string special, string muzzle = null, TWLK_AttachmentVisualAdjustment visualAdjustment = null,
            string railKnife = null, string stock = null)
        {
            if (string.IsNullOrWhiteSpace(weaponGroup) ||
                string.IsNullOrWhiteSpace(presetName))
            {
                return;
            }

            presetName = presetName.Trim();
            TWLK_WeaponLoadoutPreset preset = weaponLoadoutPresets.FirstOrDefault(
                candidate => candidate != null &&
                    string.Equals(candidate.weaponGroup, weaponGroup, StringComparison.Ordinal) &&
                    string.Equals(candidate.presetName, presetName, StringComparison.OrdinalIgnoreCase));
            if (preset == null)
            {
                preset = new TWLK_WeaponLoadoutPreset
                {
                    weaponGroup = weaponGroup
                };
                weaponLoadoutPresets.Add(preset);
            }

            preset.SetLoadout(presetName, barrel, feed, sight, grip, special, muzzle, visualAdjustment, railKnife);
            preset.stock = TWLK_StockMount.Valid(weaponGroup, stock) ? stock : null;
        }

        public void DeleteWeaponLoadoutPreset(string weaponGroup, string presetName)
        {
            weaponLoadoutPresets.RemoveAll(preset =>
                preset != null &&
                string.Equals(preset.weaponGroup, weaponGroup, StringComparison.Ordinal) &&
                string.Equals(preset.presetName, presetName, StringComparison.OrdinalIgnoreCase));
        }

        public bool RegisterTiantu(Pawn pawn)
        {
            return RegisterTiantu(pawn, startDecisionDeadline: true);
        }

        private bool RegisterTiantu(Pawn pawn, bool startDecisionDeadline)
        {
            if (!IsValidTiantu(pawn) || !TWLK_TiantuProfiles.HasTusiYuanProfile(pawn))
            {
                return false;
            }

            /*
             * 已经保存了另一个有效菟丝鹓时，不允许覆盖引用。
             * 这可以防止同一个存档出现第二个菟丝鹓。
             * 失效引用（死亡/销毁的遗留档）不算数：必须允许新 pawn 接管，
             * 否则到达重试会每 250 tick 无限生成/销毁并刷红字。
             */
            if (IsValidTiantu(tiantu) && tiantu != pawn)
            {
                Log.Error(
                    "[TWLK] 尝试在同一存档注册第二个菟丝鹓，" +
                    "已阻止覆盖原有引用。"
                );

                return false;
            }

            if (tiantu != null && tiantu != pawn)
            {
                Log.Warning("[TWLK] 原菟丝鹓引用已失效，由新生成的菟丝鹓接管引用。");
            }

            tiantu = pawn;
            tiantuDropPodArrived = true;
            if (tiantuDecisionStarted)
            {
                return true;
            }
            tiantuDecisionStarted = true;
            if (startDecisionDeadline && Find.TickManager != null && tiantuDecisionDeadlineTick < 0)
            {
                tiantuDecisionDeadlineTick =
                    Find.TickManager.TicksGame + TiantuDecisionTimeoutTicks;
            }

            if (pawn.Faction == Faction.OfPlayer)
            {
                pendingTiantu = null;
            }
            else
            {
                pendingTiantu = pawn;
            }

            /*
             * RegisterTiantu 应由事件 Worker 在游戏主线程调用。
             */
            RefreshTiantuGraphics(pawn);
            return true;
        }

        public bool RegisterTiantuCrashed(Pawn pawn, Thing shuttle = null)
        {
            if (!IsValidTiantu(pawn) || !TWLK_TiantuProfiles.HasTusiYuanProfile(pawn)) return false;
            if (HasTiantuArrivalHistory) return false;
            tiantu = pawn;
            tiantuShuttle = shuttle;
            tiantuDropPodArrived = true;
            pendingTiantu = null;
            tiantuDecisionDeadlineTick = -1;
            return true;
        }

        public bool BeginRescuedTiantuDecision(Pawn pawn)
        {
            if (pawn != tiantu || !IsValidTiantu(pawn) || pawn.Faction == Faction.OfPlayer ||
                pawn.IsPrisoner || pawn.IsSlave || tiantuLeavePending == pawn ||
                (tiantuDecisionStarted && pendingTiantu != pawn)) return false;
            // Commit the release intent before invoking registration or callbacks.
            // A carried pawn can be registered when it is placed back on a map.
            if (!tiantuRescueDecisionPending && !tiantuDecisionStarted)
            {
                tiantuRescueDecisionPending = true;
                nextTiantuRescueDecisionTryTick = Find.TickManager?.TicksGame ?? 0;
            }
            RecoverRescuedTiantuDecision();
            return true;
        }

        private void RecoverRescuedTiantuDecision()
        {
            QueueUnstartedReleasedTiantuDecision();
            if (!tiantuRescueDecisionPending || Find.TickManager == null) return;
            if (!IsValidTiantu(tiantu) || tiantu.Faction == Faction.OfPlayer ||
                tiantu.IsPrisoner || tiantu.IsSlave || tiantuLeavePending == tiantu ||
                (tiantuDecisionStarted && pendingTiantu != tiantu))
            {
                tiantuRescueDecisionPending = false;
                return;
            }
            int currentTick = Find.TickManager.TicksGame;
            if (currentTick < nextTiantuRescueDecisionTryTick) return;
            nextTiantuRescueDecisionTryTick = currentTick + RetryIntervalTicks;
            if (!tiantu.Spawned) return;
            try
            {
                if (!tiantuDecisionStarted && !RegisterTiantu(tiantu, startDecisionDeadline: false)) return;
                if (pendingTiantu != tiantu) return;
                tiantuInitialLetterPending = true;
                nextTiantuInitialLetterTryTick = currentTick;
                tiantuRescueDecisionPending = false;
                TrySendInitialTiantuJoinLetter();
            }
            catch (Exception exception)
            {
                Log.ErrorOnce("[TWLK] Retrying released shuttle passenger registration: " + exception,
                    196240783);
            }
        }

        private void QueueUnstartedReleasedTiantuDecision()
        {
            // Pure state repair also used before PostLoadInit reconciliation.
            // Do not revive an observed, expired, rejected or captive visitor.
            if (tiantuRescueDecisionPending || tiantuDecisionStarted || pendingTiantu != null ||
                tiantuLeavePending != null || tiantuDecisionDeadlineTick >= 0 ||
                nextTiantuQuestionTick >= 0 || tiantuQuestionSent || tiantuObservationChosen ||
                !IsValidTiantu(tiantu) || tiantu.Faction == Faction.OfPlayer ||
                tiantu.IsPrisoner || tiantu.IsSlave ||
                tiantuShuttle?.TryGetComp<Comp_TWLK_TiantuShuttleCrash>()?.HasRescued != true) return;
            tiantuRescueDecisionPending = true;
            nextTiantuRescueDecisionTryTick = 0;
        }

        private void ClearInitialTiantuLetterRetry()
        {
            tiantuInitialLetterPending = false;
            nextTiantuInitialLetterTryTick = -1;
        }

        private void RecoverLegacyInitialTiantuLetter()
        {
            if (!recoverLegacyInitialLetterAfterLoad || Find.LetterStack == null ||
                Find.TickManager == null) return;
            recoverLegacyInitialLetterAfterLoad = false;
            // Old failed sends already started a deadline. Repair only that
            // live invitation, preserving its deadline and all terminal results.
            if (!IsValidTiantu(pendingTiantu) || !pendingTiantu.Spawned ||
                pendingTiantu.IsPrisoner || pendingTiantu.IsSlave ||
                pendingTiantu.Faction == Faction.OfPlayer || !tiantuDecisionStarted ||
                tiantuDecisionDeadlineTick <= Find.TickManager.TicksGame ||
                HasTiantuObservationBeenChosen() ||
                Find.LetterStack.LettersListForReading.OfType<ChoiceLetter_TiantuJoin>()
                    .Any(letter => letter.tiantu == pendingTiantu)) return;
            tiantuInitialLetterPending = true;
            nextTiantuInitialLetterTryTick = Find.TickManager.TicksGame;
        }

        private void TrySendInitialTiantuJoinLetter()
        {
            if (!tiantuInitialLetterPending || Find.TickManager == null) return;
            if (!IsValidTiantu(pendingTiantu) || pendingTiantu.IsPrisoner ||
                pendingTiantu.IsSlave || pendingTiantu.Faction == Faction.OfPlayer ||
                HasTiantuObservationBeenChosen())
            {
                ClearInitialTiantuLetterRetry();
                return;
            }
            int currentTick = Find.TickManager.TicksGame;
            if (tiantuDecisionDeadlineTick >= 0 && currentTick >= tiantuDecisionDeadlineTick)
            {
                ClearInitialTiantuLetterRetry();
                return;
            }
            if (currentTick < nextTiantuInitialLetterTryTick) return;
            nextTiantuInitialLetterTryTick = currentTick + RetryIntervalTicks;
            if (!pendingTiantu.Spawned || Find.LetterStack == null) return;

            try
            {
                ChoiceLetter_TiantuJoin existing = Find.LetterStack.LettersListForReading
                    .OfType<ChoiceLetter_TiantuJoin>()
                    .FirstOrDefault(letter => letter.tiantu == pendingTiantu);
                if (existing != null)
                {
                    CompleteInitialTiantuLetter(currentTick, existing.isFollowupQuestion);
                    return;
                }
                LetterDef letterDef = DefDatabase<LetterDef>.GetNamedSilentFail("TWLK_TiantuJoinLetter");
                if (letterDef == null) throw new InvalidOperationException("Missing TWLK_TiantuJoinLetter");
                var letter = LetterMaker.MakeLetter(
                    TWLK_Translation.Get("TWLK_Letter_TiantuArrivalTitle"),
                    TWLK_Translation.Get("TWLK_Letter_TiantuArrivalText"),
                    letterDef, pendingTiantu) as ChoiceLetter_TiantuJoin;
                if (letter == null) throw new InvalidOperationException("Invalid Tiantu join letter class");
                letter.tiantu = pendingTiantu;
                Find.LetterStack.ReceiveLetter(letter);
                if (!Find.LetterStack.LettersListForReading.Contains(letter))
                    throw new InvalidOperationException("Tiantu join letter was not received");
                CompleteInitialTiantuLetter(currentTick, followupAlreadySent: false);
            }
            catch (Exception exception)
            {
                // A third-party callback can throw after vanilla has inserted
                // the letter. Commit that delivery rather than duplicating it.
                ChoiceLetter_TiantuJoin delivered = Find.LetterStack?.LettersListForReading
                    .OfType<ChoiceLetter_TiantuJoin>()
                    .FirstOrDefault(letter => letter.tiantu == pendingTiantu);
                if (delivered != null)
                    CompleteInitialTiantuLetter(currentTick, delivered.isFollowupQuestion);
                else
                    Log.Error("[TWLK] 初始加入信发送失败，将在250 tick后重试：" + exception);
            }
        }

        private void CompleteInitialTiantuLetter(int currentTick, bool followupAlreadySent)
        {
            ClearInitialTiantuLetterRetry();
            if (!followupAlreadySent && tiantuDecisionDeadlineTick < 0)
                tiantuDecisionDeadlineTick = currentTick + TiantuDecisionTimeoutTicks;
        }

        public void MarkTiantuAccepted(Pawn pawn)
        {
            // 与 RegisterTiantu 同一谓词口径：只有“有效且不同”的菟丝鹓才拒绝，
            // 失效引用允许接管。
            if (!TWLK_TiantuProfiles.HasTusiYuanProfile(pawn) ||
                (IsValidTiantu(tiantu) && tiantu != pawn)) return;

            if (IsValidTiantu(pawn))
            {
                if (!IsValidTiantu(tiantu) || tiantu == pawn)
                {
                    tiantu = pawn;
                }

                /*
                 * 接纳按钮在游戏主线程执行，可以安全刷新图形。
                 */
                RefreshTiantuGraphics(pawn);
            }

            tiantuDropPodArrived = true;
            tiantuDecisionStarted = true;
            ClearInitialTiantuLetterRetry();
            tiantuDecisionDeadlineTick = -1;
            nextTiantuQuestionTick = -1;

            if (pendingTiantu == pawn ||
                !IsValidTiantu(pendingTiantu))
            {
                pendingTiantu = null;
            }
        }

        /*
         * 在完成菟丝鹓的身体、Hediff、基因、头发、服装或装备
         * 修改之后，可以从其他 TWLK 代码调用此方法。
         *
         * 必须从 RimWorld 游戏主线程调用。
         */
        public static void RefreshTiantuGraphics(Pawn pawn)
        {
            if (!IsValidTiantu(pawn))
            {
                return;
            }

            try
            {
                if (pawn.Drawer == null ||
                    pawn.Drawer.renderer == null)
                {
                    return;
                }

                PawnRenderer renderer = pawn.Drawer.renderer;

                renderer.SetAllGraphicsDirty();

                PortraitsCache.SetDirty(pawn);
            }
            catch (Exception exception)
            {
                Log.Error(
                    "[TWLK] 刷新菟丝鹓图形时发生异常：" +
                    exception
                );
            }
        }

        /*
         * 这里只确保图形已初始化，不调用 SetAllGraphicsDirty。
         * 只能从 RimWorld 游戏主线程调用。
         */
        private static void EnsureTiantuGraphicsInitialized(
            Pawn pawn
        )
        {
            if (!IsValidTiantu(pawn))
            {
                return;
            }

            try
            {
                if (pawn.Drawer == null ||
                    pawn.Drawer.renderer == null)
                {
                    return;
                }

                pawn.Drawer.renderer.EnsureGraphicsInitialized();
            }
            catch (Exception exception)
            {
                Log.ErrorOnce(
                    "[TWLK] 初始化菟丝鹓渲染树时发生异常：" +
                    exception,
                    196240781
                );
            }
        }

        private void ApplyArrivalSettingsIfChanged(int ticksGame)
        {
            int arrivalCondition = (int)TWLK_Mod.ArrivalCondition;
            float wealthThreshold = TWLK_Mod.ArrivalWealthThreshold;
            float targetArrivalDay = TWLK_Mod.TargetArrivalDay;
            bool sameCondition = appliedArrivalCondition == arrivalCondition;
            bool sameActiveValue =
                TWLK_Mod.ArrivalCondition == TWLK_ArrivalCondition.ColonyWealth
                    ? Mathf.Approximately(appliedWealthThreshold, wealthThreshold)
                    : Mathf.Approximately(appliedTargetArrivalDay, targetArrivalDay);
            if (sameCondition && sameActiveValue)
            {
                return;
            }

            appliedArrivalCondition = arrivalCondition;
            appliedWealthThreshold = wealthThreshold;
            appliedTargetArrivalDay = targetArrivalDay;
            ScheduleNextArrivalCheck(ticksGame);
        }

        private void ScheduleNextArrivalCheck(int ticksGame)
        {
            if (TWLK_Mod.ArrivalCondition == TWLK_ArrivalCondition.ColonyWealth)
            {
                nextTryTick = ticksGame;
                return;
            }

            float targetDay = TWLK_Mod.TargetArrivalDay;
            // Settings enforce a finite representable range. Use double for the
            // multiplication so float rounding cannot overflow at the upper end.
            int minimumTick = (int)Math.Max(0d,
                Math.Round(((double)targetDay - 0.5d) * TicksPerDay));
            int maximumTick = (int)Math.Max(minimumTick,
                Math.Round(((double)targetDay + 0.5d) * TicksPerDay));
            if (ticksGame >= maximumTick)
            {
                nextTryTick = ticksGame;
                return;
            }

            nextTryTick = Rand.RangeInclusive(
                Mathf.Max(ticksGame, minimumTick),
                maximumTick);
        }

        private static float TotalPlayerColonyWealth()
        {
            if (Find.Maps == null)
            {
                return 0f;
            }

            float total = 0f;
            foreach (Map map in Find.Maps)
            {
                if (map != null && map.IsPlayerHome)
                {
                    total += map.wealthWatcher?.WealthTotal ?? 0f;
                }
            }

            return total;
        }

        private void EnsureTrackedTiantuGraphicsInitialized()
        {
            if (IsValidTiantu(tiantu))
            {
                EnsureTiantuGraphicsInitialized(tiantu);
            }

            if (IsValidTiantu(pendingTiantu) &&
                pendingTiantu != tiantu)
            {
                EnsureTiantuGraphicsInitialized(pendingTiantu);
            }
        }

        /*
         * 此方法可能从 ExposeData/PostLoadInit 调用。
         * 因此这里只整理引用和布尔状态，不能加载纹理、
         * 初始化渲染树或刷新肖像。
         */
        private void ReconcileTiantuReferences()
        {
            /*
             * 兼容旧存档：旧版本只保存了 pendingTiantu，
             * 没有单独保存 tiantu。
             */
            if (!IsValidTiantu(tiantu) &&
                IsValidTiantu(pendingTiantu))
            {
                tiantu = pendingTiantu;
            }
            QueueUnstartedReleasedTiantuDecision();

            /*
             * 只要存档中已经存在菟丝鹓引用，就视为空投已经发生，
             * 防止旧存档读档后再次生成。
             */
            if (HasTiantuArrivalHistory)
            {
                tiantuDropPodArrived = true;
            }

            // Preserve a pre-shuttle save's existing decision or terminal result.
            if (pendingTiantu != null ||
                (tiantu != null && !tiantuRescueDecisionPending &&
                 !(tiantu.ParentHolder is Comp_TWLK_TiantuShuttleCrash)))
                tiantuDecisionStarted = true;

            if (!IsValidTiantu(pendingTiantu))
            {
                pendingTiantu = null;
                return;
            }

            /*
             * 已经加入玩家阵营时，不再把她视为等待中的菟丝鹓。
             * 图形维护由 GameComponentTick 处理。
             */
            if (pendingTiantu.Faction == Faction.OfPlayer)
            {
                if (!IsValidTiantu(tiantu))
                {
                    tiantu = pendingTiantu;
                }

                pendingTiantu = null;
            }
        }

        private void CleanupFinishedTiantuDecision()
        {
            bool removedFinishedLetters = false;
            if (cleanupTiantuDecisionAfterLoad)
            {
                cleanupTiantuDecisionAfterLoad = false;
                removedFinishedLetters =
                    ChoiceLetter_TiantuJoin.RemoveFinishedLetters();
            }

            Pawn decisionPawn = pendingTiantu;

            if (IsValidTiantu(decisionPawn))
            {
                if (decisionPawn.Faction != Faction.OfPlayer)
                {
                    return;
                }

                ChoiceLetter_TiantuJoin.RemoveLettersForPawn(decisionPawn);
                if (!IsValidTiantu(tiantu))
                {
                    tiantu = decisionPawn;
                }
            }
            else if (decisionPawn != null)
            {
                ChoiceLetter_TiantuJoin.RemoveLettersForPawn(decisionPawn);
            }
            else
            {
                bool hasPendingDecisionState =
                    tiantuDecisionDeadlineTick >= 0 ||
                    nextTiantuQuestionTick >= 0 || tiantuInitialLetterPending;
                if (hasPendingDecisionState)
                {
                    removedFinishedLetters |=
                        ChoiceLetter_TiantuJoin.RemoveFinishedLetters();
                }

                if (!hasPendingDecisionState && !removedFinishedLetters)
                {
                    return;
                }
            }

            pendingTiantu = null;
            ClearInitialTiantuLetterRetry();
            tiantuDecisionDeadlineTick = -1;
            nextTiantuQuestionTick = -1;
            tiantuQuestionSent = true;
            tiantuObservationChosen = true;
            tiantuDropPodArrived = true;
        }

        private void TickPendingTiantuWait()
        {
            if (pendingTiantu == null ||
                Find.TickManager == null)
            {
                return;
            }

            int ticksGame = Find.TickManager.TicksGame;

            if (ticksGame < nextTiantuWaitCheckTick)
            {
                return;
            }

            nextTiantuWaitCheckTick =
                ticksGame + TiantuWaitCheckIntervalTicks;

            ForcePendingTiantuWait();
        }

        internal void ForcePendingTiantuWait()
        {
            Pawn pawn = pendingTiantu;

            if (!IsValidTiantu(pawn))
            {
                pendingTiantu = null;
                return;
            }

            if (pawn.Faction == Faction.OfPlayer)
            {
                if (!IsValidTiantu(tiantu))
                {
                    tiantu = pawn;
                }

                RefreshTiantuGraphics(pawn);
                pendingTiantu = null;
                return;
            }

            // 被俘虏/监禁、倒地或精神崩溃时不强加等待 Lord：StopAll 会打断押送/
            // 招募/送饭，与监狱系统冲突（站桩软锁温床）；倒地与精神崩溃等其自行恢复。
            if (pawn.IsPrisoner || pawn.IsSlave || pawn.Downed || pawn.InMentalState)
            {
                return;
            }

            if (pawn.mindState != null)
            {
                pawn.mindState.exitMapAfterTick = -1;
            }

            /*
             * 菟丝鹓还在空投仓内时通常没有 Spawned。
             * 等她落地后再设置等待任务。
             */
            if (!pawn.Spawned)
            {
                EnsureTiantuGraphicsInitialized(pawn);
                return;
            }

            EnsureTiantuGraphicsInitialized(pawn);

            Lord lord = pawn.GetLord();
            if (lord?.LordJob is LordJob_VisitColony)
            {
                // LordJob_VisitColony 图内自带“危险温度/无法到达地图边缘 → 离图”
                // 转换且 LordJob 类型不变——当前 toil 已在离图子图时必须重建，
                // 否则她会悄悄走出地图，deadline 仍误发“被无视”的信。
                if (!(lord.CurLordToil is LordToil_ExitMap))
                {
                    return;
                }
            }

            if (lord != null)
            {
                lord.Notify_PawnLost(pawn, PawnLostCondition.ChangedFaction);
            }

            pawn.jobs?.StopAll();
            LordMaker.MakeNewLord(
                null,
                new LordJob_VisitColony(null, pawn.Position, 999999),
                pawn.Map,
                new Pawn[] { pawn });
        }

        public void ScheduleTiantuQuestion()
        {
            if (Find.TickManager == null ||
                tiantuQuestionSent ||
                tiantuObservationChosen ||
                nextTiantuQuestionTick >= 0)
            {
                return;
            }

            tiantuObservationChosen = true;
            ClearInitialTiantuLetterRetry();
            int currentTick = Find.TickManager.TicksGame;
            nextTiantuQuestionTick =
                ((currentTick / TicksPerDay) + 1) * TicksPerDay + NoonTickOffset;

            // 观察不会重置初始信件的最终期限，避免通过重复观察续时。
        }

        private void TickTiantuDecisionEvents()
        {
            if (Find.TickManager == null || !IsValidTiantu(pendingTiantu))
            {
                return;
            }

            // Native captivity and recruitment take ownership of this visitor.
            // End her voluntary invitation without forced escape or wardening interruptions.
            if (pendingTiantu.IsPrisoner || pendingTiantu.IsSlave)
            {
                ChoiceLetter_TiantuJoin.RemoveLettersForPawn(pendingTiantu);
                pendingTiantu = null;
                ClearInitialTiantuLetterRetry();
                tiantuDecisionDeadlineTick = -1;
                nextTiantuQuestionTick = -1;
                tiantuQuestionSent = true;
                tiantuObservationChosen = true;
                return;
            }
            int currentTick = Find.TickManager.TicksGame;
            TrySendInitialTiantuJoinLetter();
            // 决定期最后一 tick 与询问 tick 重合时必须跳过询问：否则信刚发出
            // 就被下面的 deadline 分支撤回，玩家只看到"被无视"却从未见过询问信。
            if (!tiantuQuestionSent &&
                nextTiantuQuestionTick >= 0 &&
                currentTick >= nextTiantuQuestionTick &&
                (tiantuDecisionDeadlineTick < 0 ||
                 currentTick < tiantuDecisionDeadlineTick))
            {
                // Set the retry deadline before callbacks can throw.
                nextTiantuQuestionTick = currentTick + RetryIntervalTicks;
                if (SendTiantuQuestionLetter())
                {
                    tiantuQuestionSent = true;
                    nextTiantuQuestionTick = -1;
                }
                else
                {
                    // 发送失败（缺 LetterDef / 信件类型不符等配置问题）：退避重试，
                    // 不置位 tiantuQuestionSent，避免询问环节被静默吞掉。
                    Log.ErrorOnce("[TWLK] 询问信发送失败，将在稍后重试。", 196240784);
                }
            }

            if (tiantuDecisionDeadlineTick >= 0 &&
                currentTick >= tiantuDecisionDeadlineTick)
            {
                Pawn leavingPawn = pendingTiantu;
                ChoiceLetter_TiantuJoin.RemoveLettersForPawn(pendingTiantu);
                QueueTiantuLeave(pendingTiantu);
                pendingTiantu = null;
                ClearInitialTiantuLetterRetry();
                tiantuDecisionDeadlineTick = -1;
                nextTiantuQuestionTick = -1;
                tiantuQuestionSent = true;
                SendTiantuIgnoredLetter(leavingPawn);
            }
        }

        private bool SendTiantuQuestionLetter()
        {
            Pawn pawn = pendingTiantu;
            if (!IsValidTiantu(pawn) || Find.LetterStack == null) return false;
            try
            {
                ChoiceLetter_TiantuJoin letter = FindTiantuQuestionLetter(pawn);
                if (letter == null)
                {
                    LetterDef letterDef = DefDatabase<LetterDef>.GetNamedSilentFail("TWLK_TiantuJoinLetter");
                    if (letterDef == null) throw new InvalidOperationException("Missing TWLK_TiantuJoinLetter");
                    letter = LetterMaker.MakeLetter(
                        TWLK_Translation.Get("TWLK_Letter_TiantuQuestionTitle"),
                        TWLK_Translation.Get("TWLK_Letter_TiantuQuestionText"),
                        letterDef, pawn) as ChoiceLetter_TiantuJoin;
                    if (letter == null) throw new InvalidOperationException("Invalid Tiantu join letter class");
                    letter.tiantu = pawn;
                    letter.isFollowupQuestion = true;
                    Find.LetterStack.ReceiveLetter(letter);
                    if (!Find.LetterStack.LettersListForReading.Contains(letter))
                        throw new InvalidOperationException("Tiantu question letter was not received");
                }
                // Keep the old invitation until its replacement is confirmed.
                ChoiceLetter_TiantuJoin.RemoveLettersForPawn(pawn, letter);
                return true;
            }
            catch (Exception exception)
            {
                ChoiceLetter_TiantuJoin delivered = FindTiantuQuestionLetter(pawn);
                if (delivered != null)
                {
                    ChoiceLetter_TiantuJoin.RemoveLettersForPawn(pawn, delivered);
                    return true;
                }
                Log.ErrorOnce("[TWLK] Could not deliver Tiantu question letter: " + exception, 196240785);
                return false;
            }
        }

        private static ChoiceLetter_TiantuJoin FindTiantuQuestionLetter(Pawn pawn) =>
            Find.LetterStack?.LettersListForReading.OfType<ChoiceLetter_TiantuJoin>()
                .FirstOrDefault(letter => letter.tiantu == pawn && letter.isFollowupQuestion);

        public void RejectTiantu(Pawn pawn)
        {
            if (pawn == null)
            {
                return;
            }

            ChoiceLetter_TiantuJoin.RemoveLettersForPawn(pawn);
            QueueTiantuLeave(pawn);
            if (pendingTiantu == pawn)
            {
                pendingTiantu = null;
            }

            tiantuDecisionDeadlineTick = -1;
            ClearInitialTiantuLetterRetry();
            nextTiantuQuestionTick = -1;
            tiantuQuestionSent = true;
            tiantuObservationChosen = true;
            tiantuDropPodArrived = true;
        }

        public bool HasTiantuObservationBeenChosen()
        {
            return tiantuObservationChosen ||
                   nextTiantuQuestionTick >= 0 ||
                   tiantuQuestionSent;
        }

        private static void SendTiantuIgnoredLetter(Pawn pawn)
        {
            if (Find.LetterStack == null)
            {
                return;
            }

            Find.LetterStack.ReceiveLetter(
                TWLK_Translation.Get("TWLK_Letter_TiantuLeftTitle"),
                TWLK_Translation.Get("TWLK_Letter_TiantuIgnoredText"),
                LetterDefOf.NeutralEvent,
                pawn);
        }

        internal static void LeaveTiantu(Pawn pawn)
        {
            Current.Game?.GetComponent<TWLK_GameComponent>()?.QueueTiantuLeave(pawn);
        }

        private void QueueTiantuLeave(Pawn pawn)
        {
            if (!IsValidTiantu(pawn) || pawn.Faction == Faction.OfPlayer ||
                pawn.IsPrisoner || pawn.IsSlave) return;
            tiantuRescueDecisionPending = false;
            tiantuLeavePending = pawn;
            nextTiantuLeaveTryTick = Find.TickManager?.TicksGame ?? 0;
            TickPendingTiantuLeave();
        }

        private void TickPendingTiantuLeave()
        {
            Pawn pawn = tiantuLeavePending;
            if (pawn == null || Find.TickManager == null) return;
            if (!IsValidTiantu(pawn) || pawn.Faction == Faction.OfPlayer ||
                pawn.IsPrisoner || pawn.IsSlave)
            {
                tiantuLeavePending = null;
                return;
            }
            int currentTick = Find.TickManager.TicksGame;
            if (currentTick < nextTiantuLeaveTryTick) return;
            nextTiantuLeaveTryTick = currentTick + RetryIntervalTicks;
            if (!pawn.Spawned || pawn.Map == null) return;
            try
            {
                StartTiantuLeave(pawn);
                tiantuLeavePending = null;
            }
            catch (Exception exception)
            {
                Log.ErrorOnce("[TWLK] Retrying Tiantu departure: " + exception, 196240786);
            }
        }

        private static void StartTiantuLeave(Pawn pawn)
        {
            Lord lord = pawn.GetLord();
            if (lord?.LordJob is LordJob_ExitMapBest) return;
            if (lord != null)
            {
                lord.Notify_PawnLost(pawn, PawnLostCondition.ChangedFaction);
            }

            pawn.jobs?.StopAll();
            LordMaker.MakeNewLord(
                null,
                new LordJob_ExitMapBest(LocomotionUrgency.Walk, false, true),
                pawn.Map,
                new Pawn[] { pawn });
        }


        private static bool IsValidTiantu(Pawn pawn)
        {
            return pawn != null &&
                   !pawn.Destroyed &&
                   !pawn.Dead;
        }

        public override void ExposeData()
        {
            base.ExposeData();

            if (Scribe.mode == LoadSaveMode.LoadingVars)
                recoverLegacyInitialLetterAfterLoad =
                    Scribe.loader.curXmlParent["TWLK_tiantuInitialLetterPending"] == null;

            bool loadLegacyArrival =
                Scribe.mode == LoadSaveMode.LoadingVars &&
                Scribe.loader.curXmlParent["TWLK_tiantuDropPodArrived"] == null &&
                Scribe.loader.curXmlParent["TWLK_lonosDropPodArrived"] != null;
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                loadLegacyTiantuReference = Scribe.loader.curXmlParent["TWLK_tiantu"] == null &&
                    Scribe.loader.curXmlParent["TWLK_lonos"] != null;
                loadLegacyPendingTiantuReference = Scribe.loader.curXmlParent["TWLK_pendingTiantu"] == null &&
                    Scribe.loader.curXmlParent["TWLK_pendingLonos"] != null;
            }
            bool loadLegacyWaitCheckTick =
                Scribe.mode == LoadSaveMode.LoadingVars &&
                Scribe.loader.curXmlParent["TWLK_nextTiantuWaitCheckTick"] == null &&
                Scribe.loader.curXmlParent["TWLK_nextLonosWaitCheckTick"] != null;

            Scribe_Values.Look(
                ref tiantuDropPodArrived,
                "TWLK_tiantuDropPodArrived",
                false
            );

            Scribe_References.Look(
                ref tiantu,
                Scribe.mode != LoadSaveMode.Saving && loadLegacyTiantuReference
                    ? "TWLK_lonos" : "TWLK_tiantu"
            );

            Scribe_References.Look(
                ref pendingTiantu,
                Scribe.mode != LoadSaveMode.Saving && loadLegacyPendingTiantuReference
                    ? "TWLK_pendingLonos" : "TWLK_pendingTiantu"
            );

            Scribe_References.Look(ref tiantuShuttle, "TWLK_tiantuShuttle");
            Scribe_Values.Look(ref tiantuRescueDecisionPending, "TWLK_tiantuRescueDecisionPending", false);
            Scribe_Values.Look(ref nextTiantuRescueDecisionTryTick, "TWLK_nextTiantuRescueDecisionTryTick", 0);
            Scribe_References.Look(ref tiantuLeavePending, "TWLK_tiantuLeavePending");
            Scribe_Values.Look(ref nextTiantuLeaveTryTick, "TWLK_nextTiantuLeaveTryTick", 0);
            Scribe_Values.Look(ref tiantuDecisionStarted, "TWLK_tiantuDecisionStarted", false);
            Scribe_Values.Look(ref tiantuInitialLetterPending, "TWLK_tiantuInitialLetterPending", false, forceSave: true);
            Scribe_Values.Look(ref nextTiantuInitialLetterTryTick, "TWLK_nextTiantuInitialLetterTryTick", -1);

            Scribe_Values.Look(
                ref nextTryTick,
                "TWLK_nextTryTick",
                -1
            );

            Scribe_Values.Look(
                ref appliedArrivalCondition,
                "TWLK_appliedArrivalCondition",
                -1);
            Scribe_Values.Look(
                ref appliedWealthThreshold,
                "TWLK_appliedWealthThreshold",
                -1f);
            Scribe_Values.Look(
                ref appliedTargetArrivalDay,
                "TWLK_appliedTargetArrivalDay",
                -1f);

            Scribe_Values.Look(
                ref nextTiantuWaitCheckTick,
                "TWLK_nextTiantuWaitCheckTick",
                0
            );

            Scribe_Values.Look(
                ref tiantuDecisionDeadlineTick,
                "TWLK_tiantuDecisionDeadlineTick",
                -1);

            Scribe_Values.Look(
                ref nextTiantuQuestionTick,
                "TWLK_nextTiantuQuestionTick",
                -1);

            Scribe_Values.Look(
                ref tiantuQuestionSent,
                "TWLK_tiantuQuestionSent",
                false);

            Scribe_Values.Look(
                ref tiantuObservationChosen,
                "TWLK_tiantuObservationChosen",
                false);

            Scribe_Collections.Look(
                ref trustAnchorDeathHandledKeys,
                "TWLK_trustAnchorDeathHandledKeys",
                LookMode.Value
            );

            Scribe_Deep.Look(ref treatedAsToolDays, "TWLK_treatedAsToolDays");
            if (Scribe.mode == LoadSaveMode.PostLoadInit && treatedAsToolDays == null)
                treatedAsToolDays = new TWLK_DailyMemoryLedger();

            Scribe_Collections.Look(
                ref weaponLoadoutPresets,
                "TWLK_weaponLoadoutPresets",
                LookMode.Deep
            );

            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                if (loadLegacyArrival)
                {
                    Scribe_Values.Look(
                        ref tiantuDropPodArrived,
                        "TWLK_lonosDropPodArrived",
                        false
                    );
                }

                if (loadLegacyWaitCheckTick)
                {
                    Scribe_Values.Look(
                        ref nextTiantuWaitCheckTick,
                        "TWLK_nextLonosWaitCheckTick",
                        0
                    );
                }
            }

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (appliedArrivalCondition < 0 &&
                    nextTryTick >= 0 &&
                    TWLK_Mod.ArrivalCondition ==
                        TWLK_ArrivalCondition.ScheduledTime &&
                    Mathf.Approximately(
                        TWLK_Mod.TargetArrivalDay,
                        TWLK_ModSettings.DefaultTargetArrivalDay) &&
                    Mathf.Approximately(
                        TWLK_Mod.ArrivalWealthThreshold,
                        TWLK_ModSettings.DefaultWealthThreshold))
                {
                    // Old saves already contain the original random 2-3 day plan.
                    appliedArrivalCondition = (int)TWLK_Mod.ArrivalCondition;
                    appliedWealthThreshold = TWLK_Mod.ArrivalWealthThreshold;
                    appliedTargetArrivalDay = TWLK_Mod.TargetArrivalDay;
                }

                /*
                 * PostLoadInit 可能在 RimWorld 的异步加载线程中执行。
                 * 这里只整理存档引用，不调用图形、纹理或肖像方法。
                 */
                ReconcileTiantuReferences();

                /*
                 * 让读档后的第一个 GameComponentTick
                 * 在主线程立即完成等待状态与图形检查。
                 */
                nextTiantuWaitCheckTick = 0;
                cleanupTiantuDecisionAfterLoad = true;
                refreshTiantuGraphicsAfterLoad = true;
                trustAnchorDeathHandledKeys = trustAnchorDeathHandledKeys?
                    .Where(key => !string.IsNullOrEmpty(key))
                    .Distinct()
                    .ToList() ?? new List<string>();
                weaponLoadoutPresets = weaponLoadoutPresets?
                    .Where(preset => preset != null &&
                                     !string.IsNullOrWhiteSpace(preset.weaponGroup) &&
                                     !string.IsNullOrWhiteSpace(preset.presetName))
                    .GroupBy(preset => preset.weaponGroup + "|" + preset.presetName,
                        StringComparer.OrdinalIgnoreCase)
                    .Select(group => group.First())
                    .ToList() ?? new List<TWLK_WeaponLoadoutPreset>();
            }
        }
    }
}
