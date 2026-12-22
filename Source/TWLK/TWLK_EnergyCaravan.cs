using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace TWLK
{
    public static class TWLK_EnergyCaravanUtility
    {
        private static readonly MethodInfo WantsMethod = AccessTools.Method(typeof(Caravan_CarryTracker), "WantsToBeCarried");
        public static bool RequiresCarrying(Pawn pawn) => TWLK_TiantuUtility.IsTiantuPawn(pawn)
            && (TWLK_EnergyRuntime.GetShutdownReasons(pawn) != TWLK_ShutdownReason.None || !pawn.health.capacities.CanBeAwake);
        private static bool Wants(Caravan caravan, Pawn pawn) => (bool)WantsMethod.Invoke(caravan.carryTracker, new object[] { pawn });
        public static bool CanCareFor(Pawn other, Pawn patient) => other != patient && !other.Dead
            && other.RaceProps.Humanlike && !other.Downed && !other.InMentalState
            && other.health.capacities.CanBeAwake && other.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation)
            && TWLK_EnergyRuntime.GetShutdownReasons(other) == TWLK_ShutdownReason.None;

        public static bool HasUncarriedShutdown(Caravan caravan)
        {
            if (!caravan.PawnsListForReading.Any(RequiresCarrying)) return false;
            // Simulate the native allocation order, including other patients who may use a carrier first.
            int carriers = caravan.PawnsListForReading.Count(p => p.RaceProps.Humanlike && !p.Downed && !p.InMentalState
                && p.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation) && !Wants(caravan, p));
            foreach (Pawn pawn in caravan.PawnsListForReading)
            {
                if (!Wants(caravan, pawn)) continue;
                if (carriers > 0) carriers--;
                else if (RequiresCarrying(pawn)) return true;
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(Caravan_CarryTracker), "WantsToBeCarried")]
    public static class TWLK_EnergyCaravanCarryPatch
    {
        public static void Postfix(Pawn p, ref bool __result)
        {
            if (TWLK_EnergyCaravanUtility.RequiresCarrying(p)) __result = true;
        }
    }

    [HarmonyPatch(typeof(Caravan), nameof(Caravan.CantMove), MethodType.Getter)]
    public static class TWLK_EnergyCaravanMovePatch
    {
        public static void Postfix(Caravan __instance, ref bool __result)
        {
            if (!__result && TWLK_EnergyCaravanUtility.HasUncarriedShutdown(__instance)) __result = true;
        }
    }

    [HarmonyPatch(typeof(Caravan_NeedsTracker), "TrySatisfyFoodNeed")]
    public static class TWLK_EnergyCaravanFeedPatch
    {
        public const int FeedIntervalTicks = 500;
        public static bool Prefix(Caravan_NeedsTracker __instance, Pawn pawn, Need_Food food)
        {
            if (!TWLK_TiantuUtility.IsTiantuPawn(pawn)) return true;
            Caravan caravan = __instance.caravan;
            if (pawn.Dead || food == null || caravan == null) return false;
            TWLK_EnergyRuntime.Synchronize(pawn);
            // No human malnutrition clock; keep the vanilla diagnostic timestamp current.
            food.lastNonStarvingTick = Find.TickManager.TicksGame;
            if (!TWLK_EnergyNeedUtility.UpdateFullFeedLatch(pawn, food.CurLevelPercentage)) return false;
            bool needsCare = TWLK_EnergyRuntime.GetShutdownReasons(pawn) != TWLK_ShutdownReason.None
                || !pawn.health.capacities.CanBeAwake;
            if (needsCare && !caravan.PawnsListForReading.Any(p => TWLK_EnergyCaravanUtility.CanCareFor(p, pawn))) return false;
            TWLK_EnergyState state = Current.Game?.GetComponent<TWLK_EnergyGameComponent>()?.Ensure(pawn);
            if (state == null || (state.lastFeedTick >= 0 && Find.TickManager.TicksGame - state.lastFeedTick < FeedIntervalTicks)) return false;
            state.lastFeedTick = Find.TickManager.TicksGame;
            if (!needsCare && VirtualPlantsUtility.CanEatVirtualPlantsNow(pawn))
            {
                VirtualPlantsUtility.EatVirtualPlants(pawn);
                return false;
            }
            // Preserve native food selection, restrictions, thoughts and ingestion side effects.
            if (!CaravanInventoryUtility.TryGetBestFood(caravan, pawn, out Thing meal, out Pawn owner)) return false;
            food.CurLevel += meal.Ingested(pawn, food.NutritionWanted);
            if (meal.Destroyed)
            {
                if (owner != null) { owner.inventory.innerContainer.Remove(meal); caravan.RecacheInventory(); }
                if (!caravan.notifiedOutOfFood && !CaravanInventoryUtility.TryGetBestFood(caravan, pawn, out meal, out owner))
                {
                    Messages.Message("MessageCaravanRanOutOfFood".Translate(caravan.LabelCap), caravan, MessageTypeDefOf.ThreatBig);
                    caravan.notifiedOutOfFood = true;
                }
            }
            return false;
        }
    }
}
