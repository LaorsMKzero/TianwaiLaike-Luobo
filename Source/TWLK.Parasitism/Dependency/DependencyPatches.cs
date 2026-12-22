using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace TWLK.Parasitism
{
    [StaticConstructorOnStartup]
    public static class DependencyBootstrap
    {
        public const string HarmonyId = "Luobo.TianwaiLaike.Dependency";
        static DependencyBootstrap()
        {
            TWLK_AssemblyHostBinding.HostBlockedReason = host => {
                var component = DependencyApi.Component;
                return component == null ? "TWLK_Dep_Invalid" : component.AssemblyHostBlockedReason(host);
            };
            TWLK_AssemblyHostBinding.RebindEligible = pawn =>
                DependencyApi.Component?.AssemblyRebindEligible(pawn) == true;
            TWLK_AssemblyHostBinding.BeginRebind = pawn =>
                DependencyApi.Component?.BeginAssemblyRebind(pawn) == true;
            TWLK_AssemblyHostBinding.RebindPaused = pawn =>
                DependencyApi.Component?.IsAssemblyRebindPaused(pawn) == true;
            TWLK_AssemblyHostBinding.CancelRebind = pawn =>
                DependencyApi.Component?.CancelAssemblyRebind(pawn);
            TWLK_AssemblyHostBinding.Bind = (tiantu, host) =>
                DependencyApi.Component?.BindAssembly(tiantu, host) == true;
            TWLK_AssemblyHostBinding.IsBoundPair = (tiantu, host) => {
                var component = DependencyApi.Component;
                var record = component?.Find(tiantu);
                return tiantu != null && !tiantu.Dead && !tiantu.Destroyed && record != null &&
                    record.Bound && record.host == host && component.ForHost(host) == record;
            };
            new Harmony(HarmonyId).PatchAll(typeof(DependencyBootstrap).Assembly);
        }
    }

    [HarmonyPatch(typeof(Pawn), nameof(Pawn.SpawnSetup))]
    public static class DependencySpawnPatch
    {
        public static void Postfix(Pawn __instance)
        {
            DependencyComponent component = DependencyApi.Component;
            if (component == null || __instance == null) return;
            DependencyRecord host = component.ForHost(__instance);
            if (host != null) { component.Sync(host); return; }
            if (TWLK_TiantuUtility.IsTiantuPawn(__instance)) component.Register(__instance);
        }
    }

    [HarmonyPatch(typeof(Pawn), nameof(Pawn.Kill))]
    public static class DependencyDeathPatch
    {
        public static void Postfix(Pawn __instance)
        {
            if (__instance.Dead) DependencyApi.Component?.NotifyDeath(__instance);
        }
    }

    // Observe completed transfers, including direct transfers that skip TryAcceptThing.
    // Rebinding has its own pre-admission check and cancellation boundary.
    [HarmonyPatch(typeof(ThingOwner), "NotifyAdded", new[] { typeof(Thing) })]
    internal static class DependencySuspensionEntry
    {
        internal static bool Pauses(ThingOwner holder) =>
            Scribe.mode == LoadSaveMode.Inactive && Current.ProgramState == ProgramState.Playing &&
            !(holder.Owner is Comp_TWLK_TiantuAssemblyFacility) &&
            (holder.Owner is Building_CryptosleepCasket ||
             holder.Owner is ISuspendableThingHolder other && other.IsContentsSuspended);

        private static void Postfix(ThingOwner __instance, Thing item)
        {
            if (item is Pawn pawn && Pauses(__instance) && pawn.ParentHolder == __instance.Owner)
                DependencyApi.Component?.NotifyPawnSuspended(pawn);
        }
    }

    [HarmonyPatch(typeof(ThingOwner), "NotifyRemoved", new[] { typeof(Thing) })]
    internal static class DependencySuspensionExit
    {
        private static void Postfix(ThingOwner __instance, Thing item)
        {
            if (item is Pawn pawn && DependencySuspensionEntry.Pauses(__instance))
                DependencyApi.Component?.NotifyPawnResumed(pawn);
        }
    }

    [HarmonyPatch(typeof(Comp_TWLK_TiantuAssemblyFacility), nameof(Comp_TWLK_TiantuAssemblyFacility.StartProcess))]
    public static class DependencyAssemblyStartPatch
    {
        public static void Prefix(Comp_TWLK_TiantuAssemblyFacility __instance, out PersonalityOrigin __state)
        {
            __state = PersonalityOrigin.Complete;
            if (__instance.Route != TiantuAssemblyRoute.Material || __instance.StartBlockedReason() != null) return;
            ThingOwner owner = __instance.GetDirectlyHeldThings();
            // Match the original transaction's actual first eligible ingredient, including
            // mixed legacy escrow. Capture before consumption; do not change that transaction.
            for (int i = 0; i < owner.Count; i++)
            {
                if (!string.IsNullOrEmpty(__instance.SelectedCoreDef) &&
                    owner[i].def.defName != __instance.SelectedCoreDef) continue;
                if (owner[i].def.defName == "TWLK_TiantuPersonalityMatrix") return;
                if (owner[i].def.defName == "TWLK_TiantuDataMatrixCore")
                { __state = PersonalityOrigin.MassProduced; return; }
            }
        }
        public static void Postfix(Comp_TWLK_TiantuAssemblyFacility __instance, bool __result, PersonalityOrigin __state)
        {
            if (__result) DependencyApi.Component?.RememberAssembly(__instance.parent, __state);
        }
    }

    [HarmonyPatch]
    public static class DependencyAssemblyOutputPatch
    {
        public static MethodBase TargetMethod() => AccessTools.Method(typeof(Comp_TWLK_TiantuAssemblyFacility), "CreateMaterialPawn");
        public static void Postfix(Comp_TWLK_TiantuAssemblyFacility __instance, Pawn __result)
        {
            var c = DependencyApi.Component;
            if (__result != null && c != null) c.AssignOrigin(__result, c.AssemblyOrigin(__instance.parent));
        }
    }

    [HarmonyPatch(typeof(TWLK_TiantuAssemblyConversion), nameof(TWLK_TiantuAssemblyConversion.Prepare))]
    public static class DependencyConversionPatch
    {
        public static void Postfix(Pawn __result) => DependencyApi.Component?.AssignOrigin(__result, PersonalityOrigin.Complete);
    }

    public static class DependencyGizmoPatch
    {
        public static IEnumerable<Gizmo> Postfix(IEnumerable<Gizmo> __result, Pawn __instance)
        {
            if (__result != null)
                foreach (Gizmo gizmo in __result) yield return gizmo;
            // Retain the public entry point without adding the retired dossier command.
        }
    }
}
