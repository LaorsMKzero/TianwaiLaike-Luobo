using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace TWLK
{
    [Flags]
    public enum TWLK_ShutdownReason { None = 0, Manual = 1, LowEnergy = 2, ZeroEnergy = 4, MissingPowerCore = 8 }

    public sealed class TWLK_EnergyState : IExposable
    {
        public Pawn pawn;
        public bool manual, lowEnergy, forcedLowEnergy, zeroArmed, feedLatch;
        public int lastNeedTick = -1;
        public int lastFeedTick = -1;
        public void ExposeData()
        {
            Scribe_References.Look(ref pawn, "pawn");
            Scribe_Values.Look(ref manual, "manual");
            Scribe_Values.Look(ref lowEnergy, "lowEnergy");
            Scribe_Values.Look(ref forcedLowEnergy, "forcedLowEnergy");
            Scribe_Values.Look(ref zeroArmed, "zeroArmed");
            Scribe_Values.Look(ref feedLatch, "feedLatch");
            Scribe_Values.Look(ref lastNeedTick, "lastNeedTick", -1);
            Scribe_Values.Look(ref lastFeedTick, "lastFeedTick", -1);
        }
    }

    public sealed class TWLK_EnergyGameComponent : GameComponent
    {
        private List<TWLK_EnergyState> states = new List<TWLK_EnergyState>();
        public TWLK_EnergyGameComponent(Game game) { }
        internal TWLK_EnergyState FindState(Pawn pawn) => states?.FirstOrDefault(s => s.pawn == pawn);
        internal TWLK_EnergyState Ensure(Pawn pawn)
        {
            TWLK_EnergyState state = FindState(pawn);
            if (state != null) return state;
            state = new TWLK_EnergyState {
                pawn = pawn,
                manual = pawn.health?.hediffSet?.hediffs.Any(h => h.def.defName == "TWLK_EnergyShutdown") == true,
                zeroArmed = pawn.needs?.food?.CurLevel > 0f
            };
            states.Add(state);
            return state;
        }
        public override void ExposeData()
        {
            base.ExposeData();
            if (Scribe.mode == LoadSaveMode.Saving)
                // WorldPawns and flying gravships deep-save live pawns without a
                // ThingOwner. Preserve those states, but discard unowned temporary
                // pawns that cannot supply a saved reference target.
                states.RemoveAll(s => s?.pawn == null || s.pawn.Destroyed || s.pawn.Dead ||
                    (!s.pawn.Spawned && s.pawn.ParentHolder == null &&
                     Find.World?.worldPawns?.Contains(s.pawn) != true &&
                     Current.Game?.Gravship?.ContainsPawn(s.pawn) != true));
            Scribe_Collections.Look(ref states, "TWLK_energyStates", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (states == null) states = new List<TWLK_EnergyState>();
                states.RemoveAll(s => s?.pawn == null || s.pawn.Destroyed || s.pawn.Dead);
            }
        }
        public override void FinalizeInit()
        {
            base.FinalizeInit();
            // Native AllMaps includes pawns in map holders; the world list includes
            // world pawns and the current gravship. World-object holders additionally
            // cover caravans, travelling transporters and nested off-map containers.
            var pawns = new HashSet<Pawn>(PawnsFinder.AllMapsWorldAndTemporary_Alive);
            if (Find.WorldObjects != null)
            {
                var contents = new List<Thing>();
                foreach (WorldObject obj in Find.WorldObjects.AllWorldObjects)
                    if (obj is IThingHolder holder)
                    {
                        ThingOwnerUtility.GetAllThingsRecursively(holder, contents);
                        foreach (Thing thing in contents) if (thing is Pawn pawn) pawns.Add(pawn);
                    }
            }
            foreach (Pawn pawn in pawns)
            {
                if (pawn == null || pawn.Dead || pawn.Destroyed || !TWLK_TiantuUtility.IsTiantuPawn(pawn)
                    || pawn.needs?.food == null) continue;
                // Never reinitialize an existing record, including manual/forced starts.
                Ensure(pawn);
                TWLK_EnergyRuntime.Synchronize(pawn);
            }
        }

        public override void GameComponentTick()
        {
            if (Find.TickManager.TicksGame % 60 != 0) return;
            states.RemoveAll(s => s?.pawn == null || s.pawn.Destroyed);
            foreach (TWLK_EnergyState state in states.ToArray())
                if (state.pawn != null && !state.pawn.Destroyed && !state.pawn.Dead)
                    TWLK_EnergyRuntime.Synchronize(state.pawn);
        }
    }

    public static class TWLK_EnergyRuntime
    {
        public const float RestartThreshold = 0.05f;
        private const string ShutdownDefName = "TWLK_EnergyShutdown";
        private static readonly HashSet<Pawn> InitializingPawns = new HashSet<Pawn>();
        public static event Action<Pawn> OperatingStateWillChange;
        public static event Action<Pawn> OperatingStateChanged;
        // Transitions run on the main thread; counts are scoped by pawn and removed
        // in finally, so nested setters or health synchronization emit one pair.
        private static readonly Dictionary<Pawn, int> TransitionDepth = new Dictionary<Pawn, int>();
        private static void RaiseStateEvent(Action<Pawn> handlers, Pawn pawn)
        {
            if (handlers == null) return;
            foreach (Action<Pawn> handler in handlers.GetInvocationList())
            {
                try { handler(pawn); }
                catch (Exception ex) { Log.Error("[TWLK] Energy state listener failed: " + ex); }
            }
        }
        public static void NotifyOperatingStateWillChange(Pawn pawn)
        {
            if (TWLK_TiantuUtility.IsTiantuPawn(pawn)) RaiseStateEvent(OperatingStateWillChange, pawn);
        }
        internal static bool BeginTransition(Pawn pawn)
        {
            if (!TWLK_TiantuUtility.IsTiantuPawn(pawn) || Current.Game == null ||
                Scribe.mode != LoadSaveMode.Inactive || !UnityData.IsInMainThread) return false;
            TransitionDepth.TryGetValue(pawn, out int depth);
            TransitionDepth[pawn] = depth + 1;
            if (depth == 0) NotifyOperatingStateWillChange(pawn);
            return true;
        }
        internal static void EndTransition(Pawn pawn, bool entered)
        {
            if (!entered || pawn == null || !TransitionDepth.TryGetValue(pawn, out int depth)) return;
            if (depth > 1) { TransitionDepth[pawn] = depth - 1; return; }
            TransitionDepth.Remove(pawn);
            RaiseStateEvent(OperatingStateChanged, pawn);
        }
        internal static void BeforeEnergyChange(Need need)
        {
            Pawn pawn = TWLK_EnergyNeedUtility.GetPawnFromNeed(need);
            if (!(need is Need_Food) || !Eligible(pawn) || Scribe.mode != LoadSaveMode.Inactive || !UnityData.IsInMainThread) return;
            TWLK_EnergyState state = Component?.Ensure(pawn);
            if (state != null && need.CurLevel > 0f) state.zeroArmed = true;
        }
        private static TWLK_EnergyGameComponent Component => Current.Game?.GetComponent<TWLK_EnergyGameComponent>();
        private static bool Eligible(Pawn pawn) => TWLK_TiantuUtility.IsTiantuPawn(pawn) && pawn.needs?.food != null;
        private static TWLK_EnergyState State(Pawn pawn) => Component?.FindState(pawn);

        // Read-only: safe for lifecycle accounting and UI; no state creation or health mutation.
        public static TWLK_ShutdownReason GetShutdownReasons(Pawn pawn)
        {
            if (!TWLK_TiantuUtility.IsTiantuPawn(pawn)) return TWLK_ShutdownReason.None;
            TWLK_EnergyState state = State(pawn);
            Need_Food food = pawn.needs?.food;
            TWLK_ShutdownReason result = TWLK_ShutdownReason.None;
            if (state?.manual == true) result |= TWLK_ShutdownReason.Manual;
            if (state?.lowEnergy == true || (food != null && food.CurLevelPercentage < RestartThreshold && state?.forcedLowEnergy != true))
                result |= TWLK_ShutdownReason.LowEnergy;
            if (food != null && food.CurLevel <= 0f) result |= TWLK_ShutdownReason.ZeroEnergy;
            if (TWLK_PowerCoreUtility.IsPowerCoreMissing(pawn)) result |= TWLK_ShutdownReason.MissingPowerCore;
            return result;
        }

        public static bool IsTransportSuspended(Pawn pawn)
        {
            if (pawn?.Suspended == true) return true;
            if (pawn?.GetCaravan()?.carryTracker?.IsCarried(pawn) == true) return true;
            // Explicit native holder types, never use !Spawned as a sleep/transport proxy.
            IThingHolder holder = pawn?.ParentHolder;
            for (int depth = 0; holder != null && depth < 32; depth++, holder = holder.ParentHolder)
            {
                if (holder is Pawn_CarryTracker || holder is Building_CryptosleepCasket)
                    return true;
                string name = holder.GetType().FullName;
                if (name == "RimWorld.CompTransporter" || name == "RimWorld.ActiveTransporter"
                    || name == "RimWorld.DropPodIncoming" || name == "RimWorld.ActiveTransporterInfo"
                    || name == "RimWorld.Planet.TravellingTransporters")
                    return true;
            }
            return false;
        }

        public static bool IsEnergyConsumptionSuspended(Pawn pawn)
        {
            if (!TWLK_TiantuUtility.IsTiantuPawn(pawn)) return false;
            return pawn.Dead || GetShutdownReasons(pawn) != TWLK_ShutdownReason.None || IsTransportSuspended(pawn)
                || (pawn.health?.capacities != null && !pawn.health.capacities.CanBeAwake);
        }

        public static bool TryConsumeEnergy(Pawn pawn, float amount)
        {
            if (!Eligible(pawn) || float.IsNaN(amount) || float.IsInfinity(amount) || amount < 0f
                || Scribe.mode != LoadSaveMode.Inactive || !UnityData.IsInMainThread
                || IsEnergyConsumptionSuspended(pawn) || pawn.needs.food.CurLevel < amount) return false;
            if (amount > 0f) pawn.needs.food.CurLevel -= amount;
            return true;
        }

        public static bool TrySetManualShutdown(Pawn pawn, bool shutdown)
        {
            if (!Eligible(pawn) || pawn.Dead || Scribe.mode != LoadSaveMode.Inactive || !UnityData.IsInMainThread) return false;
            TWLK_EnergyState state = Component?.Ensure(pawn);
            if (state == null) return false;
            bool entered = BeginTransition(pawn);
            try
            {
                state.manual = shutdown;
                if (shutdown) state.forcedLowEnergy = false;
                Synchronize(pawn);
                return true;
            }
            finally { EndTransition(pawn, entered); }
        }

        public static bool TryForceStart(Pawn pawn)
        {
            if (!Eligible(pawn) || pawn.Dead || pawn.needs.food.CurLevel <= 0f || TWLK_PowerCoreUtility.IsPowerCoreMissing(pawn)
                || Scribe.mode != LoadSaveMode.Inactive || !UnityData.IsInMainThread) return false;
            TWLK_EnergyState state = Component?.Ensure(pawn);
            if (state == null) return false;
            bool entered = BeginTransition(pawn);
            try
            {
                state.manual = false;
                state.lowEnergy = false;
                state.forcedLowEnergy = pawn.needs.food.CurLevelPercentage < RestartThreshold;
                Synchronize(pawn);
                return true;
            }
            finally { EndTransition(pawn, entered); }
        }

        // Generation/rescue setup only: deliberately does not represent an exhaustion event.
        // Must be invoked on the main thread after the native food need has been created.
        public static bool TryInitializeEnergy(Pawn pawn, float absoluteEnergy)
        {
            if (!Eligible(pawn) || pawn.Dead || Scribe.mode != LoadSaveMode.Inactive || !UnityData.IsInMainThread
                || float.IsNaN(absoluteEnergy) || float.IsInfinity(absoluteEnergy) || absoluteEnergy < 0f) return false;
            TWLK_EnergyState state = Component?.Ensure(pawn);
            if (state == null) return false;
            if (!InitializingPawns.Add(pawn)) return false;
            bool entered = BeginTransition(pawn);
            try
            {
                pawn.needs.food.CurLevel = Math.Min(pawn.needs.food.MaxLevel, absoluteEnergy);
                state.zeroArmed = pawn.needs.food.CurLevel > 0f;
                state.forcedLowEnergy = false;
                state.lowEnergy = pawn.needs.food.CurLevelPercentage < RestartThreshold;
                Synchronize(pawn);
                return true;
            }
            finally { InitializingPawns.Remove(pawn); EndTransition(pawn, entered); }
        }

        public static void Synchronize(Pawn pawn)
        {
            if (!Eligible(pawn) || pawn.Dead || Scribe.mode != LoadSaveMode.Inactive || !UnityData.IsInMainThread) return;
            TWLK_EnergyState state = Component?.Ensure(pawn);
            if (state == null) return;
            // Old saves may contain the former human starvation consequence.
            foreach (Hediff malnutrition in pawn.health.hediffSet.hediffs.Where(h => h.def == HediffDefOf.Malnutrition).ToArray())
                pawn.health.RemoveHediff(malnutrition);
            float percent = pawn.needs.food.CurLevelPercentage;
            bool nextLow = percent < RestartThreshold && !state.forcedLowEnergy;
            if (pawn.needs.food.CurLevel <= 0f) nextLow = true;
            bool changesState = nextLow != state.lowEnergy ||
                (state.forcedLowEnergy && (percent >= RestartThreshold || pawn.needs.food.CurLevel <= 0f));
            bool entered = changesState && BeginTransition(pawn);
            try
            {
                if (percent >= RestartThreshold) { state.lowEnergy = false; state.forcedLowEnergy = false; }
                else if (!state.forcedLowEnergy) state.lowEnergy = true;
                if (pawn.needs.food.CurLevel <= 0f) { state.lowEnergy = true; state.forcedLowEnergy = false; }
                HediffDef def = DefDatabase<HediffDef>.GetNamedSilentFail(ShutdownDefName);
                if (def == null) return;
                Hediff existing = pawn.health.hediffSet.GetFirstHediffOfDef(def);
                bool shut = (GetShutdownReasons(pawn) & ~TWLK_ShutdownReason.MissingPowerCore) != TWLK_ShutdownReason.None;
                if (shut && existing == null) pawn.health.AddHediff(def);
                else if (!shut && existing != null) pawn.health.RemoveHediff(existing);
            }
            finally { EndTransition(pawn, entered); }
        }

        internal static void EnergyChanged(Need need, float before)
        {
            Pawn pawn = TWLK_EnergyNeedUtility.GetPawnFromNeed(need);
            if (!Eligible(pawn) || !(need is Need_Food) || Scribe.mode != LoadSaveMode.Inactive || !UnityData.IsInMainThread) return;
            TWLK_EnergyState state = Component?.Ensure(pawn);
            if (state == null) return;
            float after = need.CurLevel;
            if (InitializingPawns.Contains(pawn)) return;
            if (after > 0f) state.zeroArmed = true;
            else if (before > 0f && state.zeroArmed)
            {
                // Consume before mutating health, including reentrant callbacks; serialized through save/load.
                state.zeroArmed = false;
                if (!pawn.Dead && Rand.Chance(0.10f)) AddLightCoreDamage(pawn);
            }
            Synchronize(pawn);
        }

        private static void AddLightCoreDamage(Pawn pawn)
        {
            if (!TWLK_PersonalityCoreLifeUtility.HasPersonalityCore(pawn)) return;
            Hediff core = pawn.health.hediffSet.hediffs.FirstOrDefault(h => h.def.defName == TWLK_PersonalityCoreLifeUtility.PersonalityCoreHediffDefName);
            HediffDef def = DefDatabase<HediffDef>.GetNamedSilentFail("TWLK_PersonalityCoreLightDamageFailure");
            if (core?.Part == null || def == null) return;
            // A repairable failure, not body-part destruction or replacement of core identity.
            Hediff damage = pawn.health.hediffSet.GetFirstHediffOfDef(def);
            if (damage == null) { damage = HediffMaker.MakeHediff(def, pawn, core.Part); damage.Severity = 1f; pawn.health.AddHediff(damage); }
        }
    }

    [HarmonyPatch(typeof(Need), nameof(Need.CurLevel), MethodType.Setter)]
    public static class TWLK_EnergyChangePatch
    {
        public struct TransitionState { public float before; public Pawn pawn; public bool entered; }
        public static void Prefix(Need __instance, out TransitionState __state)
        {
            __state = new TransitionState { before = __instance.CurLevel };
            if (__instance is Need_Food)
            {
                __state.pawn = TWLK_EnergyNeedUtility.GetPawnFromNeed(__instance);
                __state.entered = TWLK_EnergyRuntime.BeginTransition(__state.pawn);
            }
            TWLK_EnergyRuntime.BeforeEnergyChange(__instance);
        }
        public static void Postfix(Need __instance, TransitionState __state)
        {
            TWLK_EnergyRuntime.EnergyChanged(__instance, __state.before);
        }
        public static Exception Finalizer(Exception __exception, TransitionState __state)
        {
            TWLK_EnergyRuntime.EndTransition(__state.pawn, __state.entered);
            return __exception;
        }
    }

    [HarmonyPatch(typeof(Need_Food), nameof(Need_Food.NeedInterval))]
    public static class TWLK_EnergyIntervalPatch
    {
        public static bool Prefix(Need_Food __instance)
        {
            if (!TWLK_EnergyNeedUtility.IsTiantuFoodNeed(__instance)) return true;
            Pawn pawn = TWLK_EnergyNeedUtility.GetPawnFromNeed(__instance);
            TWLK_EnergyRuntime.Synchronize(pawn);
            TWLK_EnergyState state = Current.Game?.GetComponent<TWLK_EnergyGameComponent>()?.Ensure(pawn);
            int tick = Find.TickManager.TicksGame;
            if (state != null)
            {
                if (state.lastNeedTick == tick) return false;
                state.lastNeedTick = tick;
            }
            return !TWLK_EnergyRuntime.IsEnergyConsumptionSuspended(pawn);
        }
    }

    [HarmonyPatch(typeof(TWLK_TiantuImmunityUtility), nameof(TWLK_TiantuImmunityUtility.TryAutoRepairBody))]
    public static class TWLK_EnergyRepairPausePatch
    {
        public static bool Prefix(Pawn pawn) => !TWLK_EnergyRuntime.IsEnergyConsumptionSuspended(pawn);
    }

    [HarmonyPatch(typeof(TWLK_EnergyNeedUtility), nameof(TWLK_EnergyNeedUtility.UpdateFullFeedLatch))]
    public static class TWLK_EnergyPersistentFeedPatch
    {
        public static bool Prefix(Pawn pawn, float levelPercentage, ref bool __result)
        {
            if (!TWLK_TiantuUtility.IsTiantuPawn(pawn) || Scribe.mode != LoadSaveMode.Inactive) return true;
            TWLK_EnergyState state = Current.Game?.GetComponent<TWLK_EnergyGameComponent>()?.Ensure(pawn);
            if (state == null) return true;
            if (levelPercentage < TWLK_EnergyNeedUtility.FullFeedStartThreshold) state.feedLatch = true;
            else if (levelPercentage >= TWLK_EnergyNeedUtility.FullFeedStopThreshold) state.feedLatch = false;
            __result = state.feedLatch;
            return false;
        }
    }

    [HarmonyPatch(typeof(HealthUtility), nameof(HealthUtility.AdjustSeverity))]
    public static class TWLK_EnergyNoMalnutritionPatch
    {
        public static bool Prefix(Pawn pawn, HediffDef hdDef) => hdDef != HediffDefOf.Malnutrition || !TWLK_TiantuUtility.IsTiantuPawn(pawn);
    }

    [HarmonyPatch(typeof(Pawn_HealthTracker), nameof(Pawn_HealthTracker.AddHediff), new Type[] { typeof(Hediff), typeof(BodyPartRecord), typeof(DamageInfo?), typeof(DamageWorker.DamageResult) })]
    public static class TWLK_EnergyNoDirectMalnutritionPatch
    {
        public static bool Prefix(Pawn_HealthTracker __instance, Hediff hediff) => hediff?.def != HediffDefOf.Malnutrition
            || !TWLK_TiantuUtility.IsTiantuPawn(TWLK_TiantuImmunityUtility.GetPawnFromHealthTracker(__instance));
    }

    [HarmonyPatch(typeof(Pawn), nameof(Pawn.GetGizmos))]
    public static class TWLK_EnergyGizmosPatch
    {
        public static IEnumerable<Gizmo> Postfix(IEnumerable<Gizmo> __result, Pawn __instance)
        {
            foreach (Gizmo gizmo in __result) yield return gizmo;
            if (!TWLK_TiantuUtility.IsTiantuPawn(__instance) || __instance.Faction != Faction.OfPlayer || __instance.Dead) yield break;
            bool off = TWLK_EnergyRuntime.GetShutdownReasons(__instance) != TWLK_ShutdownReason.None;
            Command_Action action = new Command_Action {
                icon = TexCommand.DesirePower,
                defaultLabel = off ? "TWLK_Energy_Start".Translate() : "TWLK_Energy_Stop".Translate(),
                defaultDesc = off ? "TWLK_Energy_StartDesc".Translate() : "TWLK_Energy_StopDesc".Translate(),
                action = () => { if (off) TWLK_EnergyRuntime.TryForceStart(__instance); else TWLK_EnergyRuntime.TrySetManualShutdown(__instance, true); }
            };
            if (off && (__instance.needs?.food?.CurLevel <= 0f || TWLK_PowerCoreUtility.IsPowerCoreMissing(__instance)))
                action.Disable("TWLK_Energy_StartUnavailable".Translate());
            yield return action;
        }
    }
}
