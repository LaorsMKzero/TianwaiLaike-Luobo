using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace TWLK
{
    public static class TWLK_TiantuThoughtUtility
    {
        public const string TiantuRaceDefName = "TWLK_Tiantu";
        public const string TiantuPawnKindDefName = "TWLK_Tiantu";
        public const string TiantuBodyDefName = "TWLK_TiantuMechanicalBody";

        public const string PainShutdownHediffDefName = "TWLK_PainSimulationShutdown";
        public const string PowerCoreAutoRepairHediffDefName = "TWLK_PowerCoreAutoRepair";

        private static readonly Dictionary<string, MemeDef> memeCache =
            new Dictionary<string, MemeDef>();

        public static bool IsTiantuPawn(Pawn pawn)
        {
            return TWLK_TiantuUtility.IsTiantuPawn(pawn);
        }
        public static bool IsTiantu(Pawn pawn)
        {
            return IsTiantuPawn(pawn);
        }

        public static bool IsHumanlikePawn(Pawn pawn)
        {
            return pawn != null &&
                   pawn.RaceProps != null &&
                   pawn.RaceProps.Humanlike;
        }

        public static bool IsColonistOrPrisonerOfColony(Pawn pawn)
        {
            if (pawn == null)
            {
                return false;
            }

            return pawn.IsColonist || pawn.IsPrisonerOfColony;
        }

        public static bool HasMeme(Pawn pawn, string memeDefName)
{
    if (!ModsConfig.IdeologyActive)
    {
        return false;
    }

    if (pawn == null || pawn.Ideo == null)
    {
        return false;
    }

    if (string.IsNullOrEmpty(memeDefName))
    {
        return false;
    }

    // Meme 不会在运行期增删，按 defName 缓存（含 null）避免每次字符串查库。
    if (!memeCache.TryGetValue(memeDefName, out MemeDef meme))
    {
        meme = DefDatabase<MemeDef>.GetNamedSilentFail(memeDefName);
        memeCache[memeDefName] = meme;
    }

    if (meme == null)
    {
        return false;
    }

    return pawn.Ideo.memes != null && pawn.Ideo.memes.Contains(meme);
}
        public static bool IsTranshumanist(Pawn pawn)
        {
            return HasMeme(pawn, "Transhumanist");
        }

        public static bool IsBodyPuristOrNaturePrimacy(Pawn pawn)
        {
            return HasMeme(pawn, "FleshPurity") || HasMeme(pawn, "NaturePrimacy");
        }

        public static bool IsPsychologicallyNude(Pawn pawn)
        {
            if (pawn == null || pawn.apparel == null)
            {
                return false;
            }

            return pawn.apparel.PsychologicallyNude;
        }

        public static bool TiantuIsStable(Pawn tiantu)
        {
            if (!IsTiantuPawn(tiantu))
            {
                return false;
            }

            if (tiantu.Dead || tiantu.Downed)
            {
                return false;
            }

            if (tiantu.needs == null ||
                tiantu.needs.mood == null ||
                tiantu.needs.mood.CurLevel < 0.55f)
            {
                return false;
            }

            if (tiantu.health == null ||
                tiantu.health.summaryHealth == null ||
                tiantu.health.summaryHealth.SummaryHealthPercent < 0.75f)
            {
                return false;
            }

            return true;
        }

        public static bool TiantuIsUnstable(Pawn tiantu)
        {
            if (!IsTiantuPawn(tiantu))
            {
                return false;
            }

            if (tiantu.Dead)
            {
                return false;
            }

            if (tiantu.needs != null &&
                tiantu.needs.mood != null &&
                tiantu.needs.mood.CurLevel < 0.25f)
            {
                return true;
            }

            if (tiantu.Downed)
            {
                return true;
            }

            if (tiantu.health != null &&
                tiantu.health.summaryHealth != null &&
                tiantu.health.summaryHealth.SummaryHealthPercent < 0.45f)
            {
                return true;
            }

            return false;
        }

        public static bool IsNearPawn(Pawn observer, Pawn target, float radius)
        {
            if (observer == null || target == null)
            {
                return false;
            }

            if (observer.Map == null ||
                target.Map == null ||
                observer.Map != target.Map)
            {
                return false;
            }

            if (!observer.Spawned || !target.Spawned)
            {
                return false;
            }

            return observer.Position.InHorDistOf(target.Position, radius);
        }

        public static Pawn FindNearbyTiantu(Pawn pawn, float radius, bool stableRequired = false, bool unstableRequired = false)
        {
            if (pawn == null || pawn.Map == null || !pawn.Spawned)
            {
                return null;
            }

            // 原版对每个小人遍历全部情境思绪 def，所以这几个 worker 对地图上每个
            // 小人都会跑（每人每 150 tick）。先用原版的每派系索引做一次廉价预筛：
            // 本派系里根本没有菟丝鹓时，下面的循环不可能命中，直接返回，
            // 省掉整轮 AllPawnsSpawned 扫描——这是最常见的情况。
            if (!FactionHasTiantu(pawn))
            {
                return null;
            }

            // 本派系确实有菟丝鹓时保持原来的遍历顺序（AllPawnsSpawned）：
            // ThoughtWorker_UnsettledByTiantuMachineBody 会拿返回者算关系意见值，
            // 换成按派系列表遍历会改变“先遇到谁”。这里只把派系比较提到最前面，
            // 一次引用比较就能挡掉大多数候选，过滤条件与顺序都未变。
            IReadOnlyList<Pawn> all = pawn.Map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < all.Count; i++)
            {
                Pawn other = all[i];
                if (other == pawn)
                {
                    continue;
                }

                if (other.Faction != pawn.Faction)
                {
                    continue;
                }

                if (!IsTiantuPawn(other))
                {
                    continue;
                }

                if (!IsNearPawn(pawn, other, radius))
                {
                    continue;
                }

                if (stableRequired && !TiantuIsStable(other))
                {
                    continue;
                }

                if (unstableRequired && !TiantuIsUnstable(other))
                {
                    continue;
                }

                return other;
            }

            return null;
        }

        // 只用来判断“该派系有没有菟丝鹓”，不决定返回哪一个。
        private static bool FactionHasTiantu(Pawn pawn)
        {
            if (pawn.Faction == null)
            {
                // 无派系小人只能匹配同样无派系的目标，退回原路径。
                return true;
            }

            IReadOnlyList<Pawn> sameFaction = pawn.Map.mapPawns.SpawnedPawnsInFaction(pawn.Faction);
            if (sameFaction == null)
            {
                return false;
            }

            for (int i = 0; i < sameFaction.Count; i++)
            {
                if (IsTiantuPawn(sameFaction[i]))
                {
                    return true;
                }
            }

            return false;
        }

        public static void TryGiveMemory(Pawn pawn, string thoughtDefName, Pawn otherPawn = null)
        {
            if (pawn == null ||
                pawn.needs == null ||
                pawn.needs.mood == null ||
                pawn.needs.mood.thoughts == null ||
                pawn.needs.mood.thoughts.memories == null)
            {
                return;
            }

            ThoughtDef thoughtDef = DefDatabase<ThoughtDef>.GetNamedSilentFail(thoughtDefName);
            if (thoughtDef == null)
            {
                return;
            }

            try
            {
                pawn.needs.mood.thoughts.memories.TryGainMemory(thoughtDef, otherPawn);
            }
            catch (Exception ex)
            {
                Log.Warning("[TWLK] TryGiveMemory failed: " + thoughtDefName + " / " + ex.Message);
            }
        }

        public static void TryAddPainShutdown(Pawn pawn)
        {
            if (!TWLK_TiantuImmunityUtility.ShouldHavePainShutdown(pawn))
            {
                return;
            }

            if (pawn.health == null || pawn.health.hediffSet == null)
            {
                return;
            }

            HediffDef hediffDef = DefDatabase<HediffDef>.GetNamedSilentFail(PainShutdownHediffDefName);
            if (hediffDef == null)
            {
                return;
            }

            if (pawn.health.hediffSet.HasHediff(hediffDef))
            {
                return;
            }

            try
            {
                Hediff hediff = HediffMaker.MakeHediff(hediffDef, pawn);
                pawn.health.AddHediff(hediff);
            }
            catch (Exception ex)
            {
                Log.Warning("[TWLK] TryAddPainShutdown failed: " + ex.Message);
            }
        }

        public static void TryAddPowerCoreAutoRepairStatus(Pawn pawn)
        {
            if (!IsTiantuPawn(pawn))
            {
                return;
            }

            if (pawn.health == null || pawn.health.hediffSet == null)
            {
                return;
            }

            HediffDef hediffDef = DefDatabase<HediffDef>.GetNamedSilentFail(PowerCoreAutoRepairHediffDefName);
            if (hediffDef == null)
            {
                return;
            }

            try
            {
                var matches = pawn.health.hediffSet.hediffs
                    .Where(hediff => hediff?.def == hediffDef)
                    .ToList();
                Hediff_TWLK_PowerCoreAutoRepair canonical = matches
                    .OfType<Hediff_TWLK_PowerCoreAutoRepair>()
                    .FirstOrDefault(hediff => hediff.Part == null);

                if (canonical == null)
                {
                    for (int i = matches.Count - 1; i >= 0; i--)
                    {
                        pawn.health.RemoveHediff(matches[i]);
                    }

                    canonical = HediffMaker.MakeHediff(hediffDef, pawn)
                        as Hediff_TWLK_PowerCoreAutoRepair;
                    if (canonical != null)
                    {
                        pawn.health.AddHediff(canonical);
                    }
                }

                foreach (Hediff duplicate in pawn.health.hediffSet.hediffs
                    .Where(hediff => hediff?.def == hediffDef && hediff != canonical)
                    .ToList())
                {
                    pawn.health.RemoveHediff(duplicate);
                }
            }
            catch (Exception ex)
            {
                Log.Warning("[TWLK] TryAddPowerCoreAutoRepairStatus failed: " + ex.Message);
            }
        }

        public static bool HasLivingSpouseOnSameMap(Pawn pawn)
        {
            if (pawn == null || pawn.Map == null || pawn.relations == null)
            {
                return false;
            }

            foreach (DirectPawnRelation relation in pawn.relations.DirectRelations)
            {
                if (relation == null || relation.def == null)
                {
                    continue;
                }

                if (relation.def != PawnRelationDefOf.Spouse)
                {
                    continue;
                }

                Pawn otherPawn = relation.otherPawn;
                if (otherPawn == null || otherPawn.Dead)
                {
                    continue;
                }

                if (otherPawn.Map == pawn.Map)
                {
                    return true;
                }
            }

            return false;
        }

        public static bool HasDeadSpouse(Pawn pawn)
        {
            if (pawn == null || pawn.relations == null)
            {
                return false;
            }

            foreach (DirectPawnRelation relation in pawn.relations.DirectRelations)
            {
                if (relation == null || relation.def == null)
                {
                    continue;
                }

                if (relation.def != PawnRelationDefOf.Spouse)
                {
                    continue;
                }

                Pawn otherPawn = relation.otherPawn;
                if (otherPawn != null && otherPawn.Dead)
                {
                    return true;
                }
            }

            return false;
        }
    }


    public class ThoughtWorker_TiantuStablePersonalityCore : ThoughtWorker
    {
        protected override ThoughtState CurrentStateInternal(Pawn pawn)
        {
            if (!TWLK_TiantuThoughtUtility.IsTiantuPawn(pawn))
            {
                return ThoughtState.Inactive;
            }

            return ThoughtState.ActiveAtStage(0);
        }
    }


    public class ThoughtWorker_TiantuHomewearComfort : ThoughtWorker
    {
        protected override ThoughtState CurrentStateInternal(Pawn pawn)
        {
            if (!TWLK_TiantuThoughtUtility.IsTiantuPawn(pawn) || pawn?.apparel?.WornApparel == null)
            {
                return ThoughtState.Inactive;
            }

            foreach (Apparel apparel in pawn.apparel.WornApparel)
            {
                if (apparel?.def?.defName == "TWLK_Apparel_Homewear")
                {
                    return ThoughtState.ActiveAtStage(0);
                }
            }

            return ThoughtState.Inactive;
        }
    }


    public class ThoughtWorker_TiantuBodyDamaged : ThoughtWorker
    {
        protected override ThoughtState CurrentStateInternal(Pawn pawn)
        {
            if (!TWLK_TiantuThoughtUtility.IsTiantuPawn(pawn))
            {
                return ThoughtState.Inactive;
            }

            if (pawn.health == null || pawn.health.summaryHealth == null)
            {
                return ThoughtState.Inactive;
            }

            float healthPercent = pawn.health.summaryHealth.SummaryHealthPercent;

            if (healthPercent < 0.35f)
            {
                return ThoughtState.ActiveAtStage(2);
            }

            if (healthPercent < 0.65f)
            {
                return ThoughtState.ActiveAtStage(1);
            }

            if (healthPercent < 0.90f)
            {
                return ThoughtState.ActiveAtStage(0);
            }

            return ThoughtState.Inactive;
        }
    }


    public class ThoughtWorker_TiantuHeatStress : ThoughtWorker
    {
        protected override ThoughtState CurrentStateInternal(Pawn pawn)
        {
            if (!TWLK_TiantuThoughtUtility.IsTiantuPawn(pawn))
            {
                return ThoughtState.Inactive;
            }

            if (!pawn.Spawned)
            {
                return ThoughtState.Inactive;
            }

            float temperature = pawn.AmbientTemperature;

            if (temperature >= 60f)
            {
                return ThoughtState.ActiveAtStage(1);
            }

            if (temperature >= 45f)
            {
                return ThoughtState.ActiveAtStage(0);
            }

            return ThoughtState.Inactive;
        }
    }


    public class ThoughtWorker_TiantuLowEnergy : ThoughtWorker
    {
        protected override ThoughtState CurrentStateInternal(Pawn pawn)
        {
            if (!TWLK_TiantuThoughtUtility.IsTiantuPawn(pawn))
            {
                return ThoughtState.Inactive;
            }

            if (pawn.needs == null || pawn.needs.food == null)
            {
                return ThoughtState.Inactive;
            }

            float energyPercent = pawn.needs.food.CurLevelPercentage;

            if (energyPercent < 0.10f)
            {
                return ThoughtState.ActiveAtStage(1);
            }

            if (energyPercent < 0.25f)
            {
                return ThoughtState.ActiveAtStage(0);
            }

            return ThoughtState.Inactive;
        }
    }


    public class ThoughtWorker_TrustAnchorNearby : ThoughtWorker
    {
        protected override ThoughtState CurrentStateInternal(Pawn pawn)
        {
            return TWLK_TrustAnchorUtility.IsAccompanied(pawn)
                ? ThoughtState.ActiveAtStage(0) : ThoughtState.Inactive;
        }
    }

    public class ThoughtWorker_TrustAnchorSeparated : ThoughtWorker
    {
        protected override ThoughtState CurrentStateInternal(Pawn pawn)
        {
            return TWLK_TrustAnchorUtility.IsSeparated(pawn)
                ? ThoughtState.ActiveAtStage(0) : ThoughtState.Inactive;
        }
    }


    public class ThoughtWorker_MemoryFragmentEcho : ThoughtWorker
    {
        private const int DefaultMemoryFragmentStageCount = 20;

        protected override ThoughtState CurrentStateInternal(Pawn pawn)
        {
            if (!TWLK_TiantuProfiles.IsTusiYuan(pawn))
            {
                return ThoughtState.Inactive;
            }

            if (pawn == null || pawn.Dead || pawn.Destroyed)
            {
                return ThoughtState.Inactive;
            }

            int stageCount = GetAvailableStageCount();
            if (stageCount <= 0)
            {
                return ThoughtState.Inactive;
            }

            TWLK_MemoryFragmentEchoComponent component = Current.Game?.GetComponent<TWLK_MemoryFragmentEchoComponent>();
            if (component == null)
            {
                return ThoughtState.ActiveAtStage(0);
            }

            int stage = component.GetCurrentMemoryFragmentStage(pawn, stageCount);

            if (stage < 0)
            {
                stage = 0;
            }

            if (stage >= stageCount)
            {
                stage = stageCount - 1;
            }

            return ThoughtState.ActiveAtStage(stage);
        }

        private int GetAvailableStageCount()
        {
            if (def == null || def.stages == null || def.stages.Count <= 0)
            {
                return DefaultMemoryFragmentStageCount;
            }

            return Math.Min(DefaultMemoryFragmentStageCount, def.stages.Count);
        }
    }


    public class TWLK_MemoryFragmentEchoComponent : GameComponent
    {
        private const int DefaultMemoryFragmentStageCount = 20;
        private const int RefreshHour = 6;
        private const int CheckIntervalTicks = 250;

        private int currentStageIndex = -1;
        private int lastRefreshDay = -1;
        private int nextCheckTick = 0;

        public TWLK_MemoryFragmentEchoComponent(Game game)
        {
        }

        public override void GameComponentTick()
        {
            base.GameComponentTick();

            if (Find.TickManager == null)
            {
                return;
            }

            int ticksGame = Find.TickManager.TicksGame;

            if (ticksGame < nextCheckTick)
            {
                return;
            }

            nextCheckTick = ticksGame + CheckIntervalTicks;

            Pawn storyPawn = Current.Game?.GetComponent<TWLK_GameComponent>()?.tiantu;
            TryRefreshAtSixAM(storyPawn, DefaultMemoryFragmentStageCount);
        }

        public override void ExposeData()
        {
            base.ExposeData();

            Scribe_Values.Look(ref currentStageIndex, "TWLK_memoryFragmentEcho_currentStageIndex", -1);
            Scribe_Values.Look(ref lastRefreshDay, "TWLK_memoryFragmentEcho_lastRefreshDay", -1);
            Scribe_Values.Look(ref nextCheckTick, "TWLK_memoryFragmentEcho_nextCheckTick", 0);
        }

        public int GetCurrentMemoryFragmentStage(Pawn pawn, int stageCount)
        {
            if (stageCount <= 0)
            {
                stageCount = DefaultMemoryFragmentStageCount;
            }

            if (currentStageIndex < 0 || currentStageIndex >= stageCount)
            {
                ForceRefreshMemoryFragment("初始化记忆碎片回响", stageCount);
            }

            TryRefreshAtSixAM(pawn, stageCount);

            if (currentStageIndex < 0)
            {
                currentStageIndex = 0;
            }

            if (currentStageIndex >= stageCount)
            {
                currentStageIndex = stageCount - 1;
            }

            return currentStageIndex;
        }

        private void TryRefreshAtSixAM(Pawn pawn, int stageCount)
        {
            if (!TWLK_TiantuProfiles.IsTusiYuan(pawn) || pawn.Dead || !pawn.Spawned) return;

            if (stageCount <= 0)
            {
                stageCount = DefaultMemoryFragmentStageCount;
            }

            Map map = GetBestMapForTime(pawn);
            if (map == null)
            {
                return;
            }

            int hour;
            int day;

            try
            {
                hour = GenLocalDate.HourOfDay(map);
                day = GenLocalDate.DayOfYear(map);
            }
            catch
            {
                return;
            }

            if (hour < RefreshHour)
            {
                return;
            }

            if (lastRefreshDay == day)
            {
                return;
            }

            ForceRefreshMemoryFragment("每日早上6点刷新", stageCount);

            lastRefreshDay = day;
        }

        private void ForceRefreshMemoryFragment(string reason, int stageCount)
        {
            if (stageCount <= 0)
            {
                stageCount = DefaultMemoryFragmentStageCount;
            }

            int oldStageIndex = currentStageIndex;

            currentStageIndex = Rand.Range(0, stageCount);

            if (stageCount > 1 && currentStageIndex == oldStageIndex)
            {
                currentStageIndex = (currentStageIndex + Rand.Range(1, stageCount)) % stageCount;
            }

        }

        private static Map GetBestMapForTime(Pawn pawn)
        {
            if (pawn != null && pawn.Map != null)
            {
                return pawn.Map;
            }

            if (Find.CurrentMap != null)
            {
                return Find.CurrentMap;
            }

            if (Find.Maps != null)
            {
                for (int i = 0; i < Find.Maps.Count; i++)
                {
                    Map map = Find.Maps[i];
                    if (map != null)
                    {
                        return map;
                    }
                }
            }

            return null;
        }

    }


    public class ThoughtWorker_SelfAwarenessStable : ThoughtWorker
    {
        protected override ThoughtState CurrentStateInternal(Pawn pawn)
        {
            if (!TWLK_TiantuThoughtUtility.IsTiantuPawn(pawn))
            {
                return ThoughtState.Inactive;
            }

            if (pawn.health == null || pawn.health.capacities == null)
            {
                return ThoughtState.Inactive;
            }

            float consciousness = pawn.health.capacities.GetLevel(PawnCapacityDefOf.Consciousness);

            if (consciousness >= 1.10f)
            {
                return ThoughtState.ActiveAtStage(0);
            }

            return ThoughtState.Inactive;
        }
    }


    public class ThoughtWorker_SelfAwarenessDisordered : ThoughtWorker
    {
        protected override ThoughtState CurrentStateInternal(Pawn pawn)
        {
            if (!TWLK_TiantuThoughtUtility.IsTiantuPawn(pawn))
            {
                return ThoughtState.Inactive;
            }

            if (pawn.health == null || pawn.health.capacities == null)
            {
                return ThoughtState.Inactive;
            }

            float consciousness = pawn.health.capacities.GetLevel(PawnCapacityDefOf.Consciousness);

            if (consciousness < 0.80f)
            {
                return ThoughtState.ActiveAtStage(0);
            }

            return ThoughtState.Inactive;
        }
    }
}
