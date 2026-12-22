using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using Verse;

namespace TWLK
{
    // Lifecycle dormancy is narrower than energy-consumption suspension.
    public static class TWLK_LifecycleEnergyBridge
    {
        private sealed class Owner { internal Game Game; }
        private static readonly ConditionalWeakTable<Pawn, Owner> owners = new ConditionalWeakTable<Pawn, Owner>();
        public const string ProviderKey = "TWLK.EnergyShutdown";
        private static readonly Func<Pawn, bool> provider = IsDormant;
        [ThreadStatic] private static bool installing;
        static TWLK_LifecycleEnergyBridge()
        {
            TWLK_EnergyRuntime.OperatingStateWillChange += BeforeChange;
            TWLK_EnergyRuntime.OperatingStateChanged += AfterChange;
        }
        private static bool Safe => Current.Game != null && Find.TickManager != null && UnityData.IsInMainThread
            && Scribe.mode == LoadSaveMode.Inactive && Current.ProgramState == ProgramState.Playing
            && !LongEventHandler.ShouldWaitForEvent;

        public static bool EnsureBound()
        {
            if (!Safe || installing) return false;
            if (TWLK_TiantuLifecycleClock.HasNamedDormancyProvider(ProviderKey, provider)) return true;
            installing = true;
            try
            {
                return TWLK_TiantuLifecycleClock.SetNamedDormancyProvider(ProviderKey, provider);
            }
            finally { installing = false; }
        }
        internal static void TrackOwner(Pawn pawn)
        {
            if (!TWLK_TiantuUtility.IsTiantuPawn(pawn) || Current.Game == null) return;
            owners.Remove(pawn);
            owners.Add(pawn, new Owner { Game = Current.Game });
        }
        private static bool Owns(Pawn pawn) => pawn != null && owners.TryGetValue(pawn, out Owner owner) && owner.Game == Current.Game;

        // Pure query: coma, carrying, transport and ordinary sleep alone do not
        // establish mechanical shutdown. Native Suspended is handled by the clock.
        public static bool IsDormant(Pawn pawn)
        {
            if (!TWLK_TiantuUtility.IsTiantuPawn(pawn)) return false;
            if (!Owns(pawn)) return true;
            if (TWLK_PowerCoreUtility.IsPowerCoreMissing(pawn)) return true;
            return TWLK_EnergyRuntime.GetShutdownReasons(pawn) != TWLK_ShutdownReason.None;
        }
        public static void BeforeChange(Pawn pawn)
        {
            if (!TWLK_TiantuUtility.IsTiantuPawn(pawn) || !EnsureBound() || !Owns(pawn)) return;
            TWLK_TiantuLifecycleClock.Settle(pawn);
        }
        public static void AfterChange(Pawn pawn)
        {
            if (!TWLK_TiantuUtility.IsTiantuPawn(pawn) || !Safe || !Owns(pawn)) return;
            TWLK_TiantuLifecycleClock.NotifyStateChanged(pawn);
        }
        internal static Exception Finish(Pawn pawn, Exception original)
        {
            try { AfterChange(pawn); }
            catch (Exception secondary)
            {
                if (original == null) return secondary;
                return new AggregateException("[TWLK] Lifecycle boundary failed during native exception unwind", original, secondary);
            }
            return original;
        }
    }

    [HarmonyPatch(typeof(TWLK_TiantuLifecycleClock), nameof(TWLK_TiantuLifecycleClock.Register))]
    public static class TWLK_LifecycleEnergyOwner
    {
        public static void Postfix(Pawn pawn) => TWLK_LifecycleEnergyBridge.TrackOwner(pawn);
    }
    [HarmonyPatch(typeof(TWLK_TiantuLifecycleClock), nameof(TWLK_TiantuLifecycleClock.InitializeNew))]
    public static class TWLK_LifecycleEnergyNew
    {
        public static void Prefix(Pawn pawn)
        {
            var state = pawn?.TryGetComp<Comp_TWLK_Tiantu>();
            if (state == null || state.initialized || state.lifecycleVersion != 0) return;
            TWLK_LifecycleEnergyBridge.TrackOwner(pawn);
            TWLK_LifecycleEnergyBridge.EnsureBound();
        }
    }
    [HarmonyPatch(typeof(TWLK_TiantuLifecycleClock), nameof(TWLK_TiantuLifecycleClock.EnsureMigrated))]
    public static class TWLK_LifecycleEnergyMigration
    {
        public static void Prefix(Pawn pawn) => TWLK_LifecycleEnergyBridge.EnsureBound();
    }
    [HarmonyPatch(typeof(TWLK_TiantuLifecycleGameComponent), nameof(TWLK_TiantuLifecycleGameComponent.GameComponentTick))]
    public static class TWLK_LifecycleEnergyBindTick
    {
        public static void Prefix() => TWLK_LifecycleEnergyBridge.EnsureBound();
    }
    [HarmonyPatch(typeof(Pawn_HealthTracker), nameof(Pawn_HealthTracker.CheckForStateChange))]
    public static class TWLK_LifecycleEnergyHealthChanged
    {
        public static void Prefix(Pawn_HealthTracker __instance) => TWLK_LifecycleEnergyBridge.BeforeChange(TWLK_TiantuImmunityUtility.GetPawnFromHealthTracker(__instance));
        public static Exception Finalizer(Pawn_HealthTracker __instance, Exception __exception) => TWLK_LifecycleEnergyBridge.Finish(TWLK_TiantuImmunityUtility.GetPawnFromHealthTracker(__instance), __exception);
    }
    [HarmonyPatch]
    public static class TWLK_LifecycleEnergyHolderChanged
    {
        public static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(ThingOwner), "NotifyAdded", new[] { typeof(Thing) });
            yield return AccessTools.Method(typeof(ThingOwner), "NotifyRemoved", new[] { typeof(Thing) });
        }
        public static void Prefix(Thing item) { if (item is Pawn pawn) TWLK_LifecycleEnergyBridge.BeforeChange(pawn); }
        public static Exception Finalizer(Thing item, Exception __exception) => item is Pawn pawn ? TWLK_LifecycleEnergyBridge.Finish(pawn, __exception) : __exception;
    }
}
