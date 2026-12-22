using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace TWLK
{
    // Machine history is authoritative; native age is only an adult compatibility proxy.
    public static class TWLK_TiantuLifecycleClock
    {
        public const int Version = 2;
        public const long TicksPerYear = 3600000L;
        private static Comp_TWLK_Tiantu State(Pawn pawn) =>
            TWLK_TiantuUtility.IsTiantuPawn(pawn) ? pawn.TryGetComp<Comp_TWLK_Tiantu>() : null;
        private static int Now => Find.TickManager.TicksGame;
        private static bool Safe => Current.Game != null && Find.TickManager != null
            && UnityData.IsInMainThread && Scribe.mode == LoadSaveMode.Inactive
            && Current.ProgramState == ProgramState.Playing && !LongEventHandler.ShouldWaitForEvent;

        // Future energy integration calls SetManualDormant/NotifyStateChanged at the transition.
        // Do not use !Spawned or ParentHolder as a dormancy test: walking caravans operate.
        private static bool Operating(Pawn pawn, Comp_TWLK_Tiantu c) =>
            !pawn.Dead && !pawn.Suspended && !c.lifecycleManualDormant
            && !(Current.Game?.GetComponent<TWLK_TiantuLifecycleGameComponent>()?.AdditionalDormant(pawn) ?? false);

        // Pure query, per current Game; null removes the optional adapter. Replacing an
        // adapter settles the old interval first and samples the new mode in the same tick.
        // Providers must not mutate pawns, tick counters or call this clock recursively.
        public static bool SetAdditionalDormancyProvider(Func<Pawn, bool> provider)
        {
            if (!Safe) return false;
            var component = Current.Game.GetComponent<TWLK_TiantuLifecycleGameComponent>();
            if (component == null) return false;
            if (component.IsEvaluatingProviders) return false;
            component.ReplaceProvider(TWLK_TiantuLifecycleGameComponent.LegacyProviderKey, provider);
            return true;
        }

        // Independently owned adapters compose by key. Null removes only this key.
        public static bool SetNamedDormancyProvider(string key, Func<Pawn, bool> provider)
        {
            if (!Safe || string.IsNullOrWhiteSpace(key)
                || key == TWLK_TiantuLifecycleGameComponent.LegacyProviderKey) return false;
            var component = Current.Game.GetComponent<TWLK_TiantuLifecycleGameComponent>();
            if (component == null || component.IsEvaluatingProviders) return false;
            component.ReplaceProvider(key, provider);
            return true;
        }

        public static bool HasNamedDormancyProvider(string key, Func<Pawn, bool> provider)
        {
            if (string.IsNullOrWhiteSpace(key) || provider == null || Current.Game == null) return false;
            return Current.Game.GetComponent<TWLK_TiantuLifecycleGameComponent>()?.HasProvider(key, provider) == true;
        }
        internal static long Add(long value, long delta) =>
            delta > long.MaxValue - value ? long.MaxValue : value + delta;
        private static long SinceFactory(Comp_TWLK_Tiantu c)
        {
            long now = Find.TickManager?.TicksGame ?? c.lifecycleLastGameTick;
            if (now < c.lifecycleFactoryTick) return 0L;
            return c.lifecycleFactoryTick < 0 && now > long.MaxValue + c.lifecycleFactoryTick
                ? long.MaxValue : now - c.lifecycleFactoryTick;
        }

        public static bool InitializeNew(Pawn pawn, long runtimeTicks, long totalTicks)
        {
            var c = State(pawn);
            if (c == null || c.lifecycleVersion != 0 || runtimeTicks < 0 || totalTicks < runtimeTicks
                || Current.Game == null || Find.TickManager == null || Scribe.mode != LoadSaveMode.Inactive) return false;
            c.lifecycleFactoryTick = (long)Now - totalTicks;
            c.lifecycleNewAgeEligible = true;
            c.lifecycleBackgroundAgeApplied = false;
            c.lifecycleVersion = Version;
            Register(pawn);
            TWLK_TiantuMechanicalAdult.ApplyProxy(pawn, totalTicks);
            return true;
        }

        // Must precede the first proxy write. No initialization, healing or profile replay here.
        public static bool EnsureMigrated(Pawn pawn)
        {
            var c = State(pawn);
            if (c == null || !c.initialized || pawn.ageTracker == null || !Safe) return false;
            // A new pawn prepared outside a live Game stores its source ages.
            // Never interpret the temporary adult proxy as legacy real history.
            if (c.lifecyclePendingNew) return TWLK_TiantuLifecycleGeneration.TryCommitPending(pawn);
            if (c.lifecycleVersion == Version) return true;
            if (c.lifecycleVersion != 0 && c.lifecycleVersion != 1) return false;
            long total = c.lifecycleVersion == 1 ? c.lifecycleTotalTicks
                : pawn.ageTracker.AgeChronologicalTicks;
            if (total < 0L) return false;
            if (c.lifecycleVersion == 1)
                total = Add(total, Math.Max(0L, (long)Now - c.lifecycleLastGameTick));
            c.lifecycleFactoryTick = (long)Now - total;
            c.lifecycleRuntimeTicks = c.lifecycleTotalTicks = 0L;
            c.lifecycleLastGameTick = 0;
            c.lifecycleWasOperating = c.lifecycleManualDormant = false;
            c.lifecycleNewAgeEligible = false;
            c.lifecycleBackgroundAgeApplied = true;
            c.lifecycleVersion = Version;
            return true;
        }
        private static bool Valid(Comp_TWLK_Tiantu c) => c.lifecycleVersion == Version;

        // Binary compatibility for extensions built against the former split clock.
        // There is now one age, including all shutdown, suspension and dead time.
        public static bool HasInconsistentHistory(Pawn pawn) => false;
        public static long RuntimeTicks(Pawn pawn) => TotalTicks(pawn);
        public static long DormantTicks(Pawn pawn) => 0L;
        public static long TotalTicks(Pawn pawn)
        {
            var c = State(pawn);
            if (c != null && c.lifecyclePendingNew && c.lifecyclePendingVersion == 1)
                return c.lifecyclePendingTotalTicks;
            if (c != null && c.lifecycleVersion == Version) return SinceFactory(c);
            if (c != null && c.lifecycleVersion == 1)
                return Add(c.lifecycleTotalTicks, Math.Max(0L, (long)(Find.TickManager?.TicksGame ?? c.lifecycleLastGameTick) - c.lifecycleLastGameTick));
            return Math.Max(0L, pawn?.ageTracker?.AgeChronologicalTicks ?? 0L);
        }
        public static bool Settle(Pawn pawn) => EnsureMigrated(pawn);
        public static void SetManualDormant(Pawn pawn, bool dormant) => EnsureMigrated(pawn);
        public static void NotifyStateChanged(Pawn pawn) => EnsureMigrated(pawn);

        public static bool ApplyBackgroundBonusOnce(Pawn pawn, int years)
        {
            var c = State(pawn);
            if (c == null || c.lifecycleVersion != Version || !Valid(c) || !c.lifecycleNewAgeEligible
                || c.lifecycleBackgroundAgeApplied || (years != 0 && years != 100 && years != 200)) return false;
            // Every explicit fixed profile owns its age, including the author's 25/250 record.
            bool fixedAge = c.character != null && (c.character.biologicalAge >= 0f
                || c.character.chronologicalAge >= 0f || !string.IsNullOrEmpty(c.character.storyIdentity));
            long bonus = fixedAge ? 0L : years * TicksPerYear;
            long age = TotalTicks(pawn);
            c.lifecycleFactoryTick = (long)Now - Add(age, bonus);
            c.lifecycleBackgroundAgeApplied = true;
            c.lifecycleNewAgeEligible = false;
            TWLK_TiantuMechanicalAdult.ApplyProxy(pawn, TotalTicks(pawn));
            return true;
        }
        // PostLoadInit only records object identity; migration occurs at a safe live boundary.
        // PostLoadInit runs before this Comp's later Scribe fields (initialized, pending)
        // have been read in the same ExposeData pass, so a non-zero lifecycleVersion is
        // a saved identity and must be accepted without initialized. Only an unversioned
        // unfinished object or an explicit new-initialization failure is rejected.
        public static void Register(Pawn pawn)
        {
            var c = State(pawn);
            if (c == null || Current.Game == null) return;
            if (!c.initialized && !c.lifecyclePendingNew && c.lifecycleVersion == 0) return;
            if (!c.initialized && c.lifecycleNewInitializationFailed) return;
            Current.Game.GetComponent<TWLK_TiantuLifecycleGameComponent>()?.Register(pawn);
        }
        internal static void BeforeSave(Pawn pawn)
        {
            // A paused old game may be saved before its first live tick.
            // Version one already contains an absolute origin (last - total).
            var c = State(pawn);
            if (c == null || c.lifecyclePendingNew || c.lifecycleVersion == Version ||
                (c.lifecycleVersion != 0 && c.lifecycleVersion != 1) || pawn.ageTracker == null) return;
            long total = c.lifecycleVersion == 1 ? c.lifecycleTotalTicks : pawn.ageTracker.AgeChronologicalTicks;
            if (total < 0L) return;
            c.lifecycleFactoryTick = (long)(c.lifecycleVersion == 1 ? c.lifecycleLastGameTick : Now) - total;
            c.lifecycleRuntimeTicks = c.lifecycleTotalTicks = 0L;
            c.lifecycleLastGameTick = 0;
            c.lifecycleVersion = Version;
            c.lifecycleNewAgeEligible = false;
            c.lifecycleBackgroundAgeApplied = true;
        }
    }

    public sealed class TWLK_TiantuLifecycleGameComponent : GameComponent
    {
        private readonly Game owner;
        private readonly HashSet<Pawn> active = new HashSet<Pawn>();
        private readonly HashSet<Pawn> pending = new HashSet<Pawn>();
        private readonly List<Pawn> remove = new List<Pawn>();
        private bool initialWorldDiscoveryDone;
        internal const string LegacyProviderKey = "TWLK.LegacyAdditionalDormancy";
        private readonly Dictionary<string, Func<Pawn, bool>> dormancyProviders = new Dictionary<string, Func<Pawn, bool>>(StringComparer.Ordinal);
        private readonly HashSet<string> providerErrorsReported = new HashSet<string>(StringComparer.Ordinal);
        internal bool IsEvaluatingProviders { get; private set; }
        internal bool HasProvider(string key, Func<Pawn, bool> provider) =>
            dormancyProviders.TryGetValue(key, out Func<Pawn, bool> installed) && installed == provider;
        internal bool AdditionalDormant(Pawn pawn)
        {
            bool dormant = false;
            IsEvaluatingProviders = true;
            try
            {
                foreach (var entry in dormancyProviders)
                {
                    try { dormant |= entry.Value(pawn); }
                    catch (Exception ex)
                    {
                        dormant = true;
                        if (providerErrorsReported.Add(entry.Key))
                            Log.Error("[TWLK] Lifecycle dormancy provider '" + entry.Key + "' failed; operation counting suspended until provider succeeds or is removed. " + ex);
                    }
                }
                return dormant;
            }
            finally { IsEvaluatingProviders = false; }
        }
        internal void ReplaceProvider(string key, Func<Pawn, bool> provider)
        {
            if (provider == null ? !dormancyProviders.ContainsKey(key) : HasProvider(key, provider)) return;
            var snapshot = new HashSet<Pawn>(active);
            lock (pending) foreach (Pawn pawn in pending) snapshot.Add(pawn);
            foreach (Pawn pawn in snapshot)
                if (pawn != null && !pawn.Destroyed) TWLK_TiantuLifecycleClock.Settle(pawn);
            if (provider == null) dormancyProviders.Remove(key);
            else dormancyProviders[key] = provider;
            providerErrorsReported.Remove(key);
            foreach (Pawn pawn in snapshot)
                if (pawn != null && !pawn.Destroyed) TWLK_TiantuLifecycleClock.NotifyStateChanged(pawn);
        }
        public TWLK_TiantuLifecycleGameComponent(Game game) { owner = game; }
        internal void Register(Pawn pawn) { lock (pending) pending.Add(pawn); }
        public override void GameComponentTick()
        {
            if (Current.Game != owner || !UnityData.IsInMainThread || Scribe.mode != LoadSaveMode.Inactive
                || Current.ProgramState != ProgramState.Playing || LongEventHandler.ShouldWaitForEvent) return;
            // One discovery after the Game's World exists catches prepared pawns
            // inserted before a live Game could own their registration. Subsequent
            // normal world arrivals are registered by the narrow AddPawn hook.
            if (!initialWorldDiscoveryDone && Find.World?.worldPawns != null)
            {
                foreach (Pawn pawn in Find.World.worldPawns.AllPawnsAliveOrDead)
                    TWLK_TiantuLifecycleClock.Register(pawn);
                initialWorldDiscoveryDone = true;
            }
            lock (pending) { foreach (Pawn pawn in pending) active.Add(pawn); pending.Clear(); }
            foreach (Pawn pawn in active)
                if (pawn == null || pawn.Destroyed || TWLK_TiantuLifecycleClock.EnsureMigrated(pawn)) remove.Add(pawn);
            foreach (Pawn pawn in remove) active.Remove(pawn);
            remove.Clear();
        }
    }
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.SpawnSetup))]
    internal static class TWLK_LifecycleClockSpawn
    {
        private static void Postfix(Pawn __instance) => TWLK_TiantuLifecycleClock.Register(__instance);
    }
    // Caravans, cryptosleep caskets, carrying and transporters all add the pawn
    // through a native ThingOwner, not through SpawnSetup or WorldPawns.AddPawn.
    // Register is additive/deduplicated; a pending plan may therefore be committed
    // even when a pawn was generated outside a live Game and placed into a holder.
    [HarmonyPatch]
    internal static class TWLK_LifecycleClockHolderArrival
    {
        public static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(ThingOwner), "NotifyAdded", new[] { typeof(Thing) });
        }
        public static void Postfix(Thing item)
        {
            if (item is Pawn pawn) TWLK_TiantuLifecycleClock.Register(pawn);
        }
    }
    [HarmonyPatch(typeof(WorldPawns), "AddPawn")]
    internal static class TWLK_LifecycleClockWorldArrival
    {
        private static void Postfix(WorldPawns __instance, Pawn p)
        {
            if (Current.Game != null && ReferenceEquals(Find.World?.worldPawns, __instance))
                TWLK_TiantuLifecycleClock.Register(p);
        }
    }
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.Kill))]
    internal static class TWLK_LifecycleClockDeath
    {
        private static void Prefix(Pawn __instance) => TWLK_TiantuLifecycleClock.Settle(__instance);
        private static void Postfix(Pawn __instance) => TWLK_TiantuLifecycleClock.NotifyStateChanged(__instance);
    }
    [HarmonyPatch(typeof(ResurrectionUtility), nameof(ResurrectionUtility.TryResurrect))]
    internal static class TWLK_LifecycleClockResurrection
    {
        private static void Postfix(Pawn pawn)
        {
            TWLK_TiantuLifecycleClock.NotifyStateChanged(pawn);
            TWLK_TiantuLifecycleClock.Register(pawn);
        }
    }
}
