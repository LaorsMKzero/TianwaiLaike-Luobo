using System;
using HarmonyLib;
using RimWorld;
using Verse;

namespace TWLK.Parasitism
{
    // Native price calculations ask for capacities independently, but capacity
    // workers also read cached consciousness and pain. Keep those nested reads
    // in the same uncached price scope, without touching live health caches.
    internal sealed class DependencyTradeScope : IDisposable
    {
        [ThreadStatic] private static DependencyTradeScope active;
        private readonly Pawn pawn;
        private readonly bool carryOnly;
        private readonly DependencyTradeScope previous;
        internal DependencyTradeScope(Pawn pawn, bool carryOnly=false) { this.pawn=pawn; this.carryOnly=carryOnly; previous=active; active=this; }
        internal static bool Contains(Pawn pawn)
        {
            if (pawn == null) return false;
            for (var scope=active;scope!=null;scope=scope.previous) if (scope.pawn==pawn) return true;
            return false;
        }
        internal static bool ForTrade(Pawn pawn)
        {
            for(var scope=active;scope!=null;scope=scope.previous) if(scope.pawn==pawn&&!scope.carryOnly)return true;
            return false;
        }
        internal static bool ExcludesStage(Pawn pawn, string defName)
        {
            for(var scope=active;scope!=null;scope=scope.previous)
                if(scope.pawn==pawn&&(!scope.carryOnly||defName=="TWLK_Dep_HostState"))return true;
            return false;
        }
        public void Dispose() { if (active==this) active=previous; }
    }

    // Carrying capacity is explicitly outside dependency's scope even though the
    // native human stat reads Manipulation. Keep other injuries and decay intact.
    [HarmonyPatch(typeof(StatWorker), nameof(StatWorker.GetValueUnfinalized))]
    internal static class DependencyCarryCapacityScope
    {
        private static void Prefix(StatDef ___stat, StatRequest req, out DependencyTradeScope __state)
        { __state=___stat==StatDefOf.CarryingCapacity&&req.Thing is Pawn pawn ? new DependencyTradeScope(pawn,true) : null; }
        private static Exception Finalizer(Exception __exception, DependencyTradeScope __state)
        { __state?.Dispose();return __exception; }
    }

    [HarmonyPatch(typeof(PawnCapacityUtility), nameof(PawnCapacityUtility.CalculateCapacityLevel))]
    internal static class DependencyTradeCapacityScope
    {
        private static void Prefix(HediffSet diffSet, bool forTradePrice, out DependencyTradeScope __state)
        { __state=forTradePrice && diffSet?.pawn!=null ? new DependencyTradeScope(diffSet.pawn) : null; }
        private static Exception Finalizer(Exception __exception, DependencyTradeScope __state)
        { __state?.Dispose(); return __exception; }
    }

    [HarmonyPatch(typeof(PawnCapacitiesHandler), nameof(PawnCapacitiesHandler.GetLevel))]
    internal static class DependencyTradeNestedCapacity
    {
        private static bool Prefix(Pawn ___pawn, PawnCapacityDef capacity, ref float __result)
        {
            if (!DependencyTradeScope.Contains(___pawn)) return true;
            __result=___pawn.Dead ? 0f : PawnCapacityUtility.CalculateCapacityLevel(___pawn.health.hediffSet, capacity, null, DependencyTradeScope.ForTrade(___pawn));
            return false;
        }
    }

    [HarmonyPatch(typeof(HediffSet), nameof(HediffSet.PainTotal), MethodType.Getter)]
    internal static class DependencyTradePain
    {
        private static readonly Func<HediffSet,float> Calculate = AccessTools.MethodDelegate<Func<HediffSet,float>>(
            AccessTools.Method(typeof(HediffSet), "CalculatePain"));
        private static bool Prefix(HediffSet __instance, ref float __result)
        {
            if (!DependencyTradeScope.Contains(__instance.pawn)) return true;
            __result=Calculate(__instance);
            return false;
        }
    }

    // The native dialog checks live Talking/Hearing before displaying its price
    // warning. Use the same isolated price scope here, so dependency alone does
    // not claim to impair prices. Real injuries still use the native calculation.
    [HarmonyPatch(typeof(Dialog_Trade), nameof(Dialog_Trade.PostOpen))]
    internal static class DependencyTradeDialogScope
    {
        private static void Prefix(out DependencyTradeScope __state)
        {
            Pawn pawn = TradeSession.playerNegotiator;
            var component = DependencyApi.Component;
            bool affected = pawn != null && component != null &&
                (component.Find(pawn) != null || component.ForHost(pawn) != null);
            __state = affected ? new DependencyTradeScope(pawn) : null;
        }
        private static Exception Finalizer(Exception __exception, DependencyTradeScope __state)
        { __state?.Dispose(); return __exception; }
    }
}
