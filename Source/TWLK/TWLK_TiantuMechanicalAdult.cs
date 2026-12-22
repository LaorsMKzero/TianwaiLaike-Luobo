using System;
using System.Globalization;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Verse;

namespace TWLK
{
    // Native age remains an adult compatibility value; actual machine history belongs to the clock.
    public static class TWLK_TiantuMechanicalAdult
    {
        public const long AdultProxyTicks = 25L * 3600000L;
        private sealed class RequestedAge { public long Runtime; public long Total; }
        private static readonly ConditionalWeakTable<Pawn, RequestedAge> requestedAges = new ConditionalWeakTable<Pawn, RequestedAge>();
        // The public setter calls RecalculateLifeStageIndex. HAR's adult-stage
        // patch can throw while resolving a race's backstory filters, and the
        // exception leaves the old value in place, so every age tick retries.
        // Tiantu has only one (adult) life stage; write the native field directly
        // and keep the adult-stage getter override in charge.
        private static readonly AccessTools.FieldRef<Pawn_AgeTracker, long> BiologicalTicks =
            AccessTools.FieldRefAccess<Pawn_AgeTracker, long>("ageBiologicalTicksInt");

        internal static void PrepareGeneratedAdult(Pawn pawn)
        {
            if (!IsTiantu(pawn) || pawn.ageTracker == null) return;
            long runtime = Math.Max(0L, pawn.ageTracker.AgeBiologicalTicks);
            long total = Math.Max(0L, pawn.ageTracker.AgeChronologicalTicks);
            // A retry on the same object must not replace the captured source age with our proxy.
            if (!requestedAges.TryGetValue(pawn, out RequestedAge previous))
                requestedAges.Add(pawn, new RequestedAge { Runtime = runtime, Total = total });
            else total = previous.Total;
            ApplyProxy(pawn, total);
        }

        public static bool TryPeekGenerationAge(Pawn pawn, out long runtimeTicks, out long totalTicks)
        {
            runtimeTicks = totalTicks = 0L;
            if (pawn == null || !requestedAges.TryGetValue(pawn, out RequestedAge requested)) return false;
            runtimeTicks = requested.Runtime;
            totalTicks = requested.Total;
            return true;
        }

        public static bool TryConsumeGenerationAge(Pawn pawn, out long runtimeTicks, out long totalTicks)
        {
            if (!TryPeekGenerationAge(pawn, out runtimeTicks, out totalTicks)) return false;
            requestedAges.Remove(pawn);
            return true;
        }

        public static bool IsTiantu(Pawn pawn) => pawn?.def?.defName == "TWLK_Tiantu";

        public static void ApplyProxy(Pawn pawn, long totalTicks)
        {
            if (!IsTiantu(pawn) || pawn.ageTracker == null) return;
            totalTicks = Math.Max(0L, totalTicks);
            Pawn_AgeTracker age = pawn.ageTracker;
            // A saved Human stage lock may reference an index removed by the adult-only race definition.
            bool invalidLock = age.lockedLifeStageIndex > 0;
            if (invalidLock) age.lockedLifeStageIndex = -1;
            if (age.AgeBiologicalTicks != AdultProxyTicks || invalidLock)
            {
                BiologicalTicks(age) = AdultProxyTicks;
                pawn.Notify_DisabledWorkTypesChanged();
            }
            // Only the compatibility offset saturates; the clock retains the exact actual history.
            long nativeChronology = totalTicks > long.MaxValue - AdultProxyTicks
                ? long.MaxValue : AdultProxyTicks + totalTicks;
            if (age.AgeChronologicalTicks != nativeChronology)
                age.AgeChronologicalTicks = nativeChronology;
        }

        internal static bool HandleTick(Pawn pawn, Pawn_AgeTracker age, bool stageChange)
        {
            if (!IsTiantu(pawn) || pawn.TryGetComp<Comp_TWLK_Tiantu>()?.initialized != true) return true;
            // Invalid/future history must not fall through into native biological
            // ageing after migration was refused. Keep the original record intact.
            if (!TWLK_TiantuLifecycleClock.EnsureMigrated(pawn)) return false;
            ApplyProxy(pawn, TWLK_TiantuLifecycleClock.TotalTicks(pawn));
            // Native does this before age advancement. Preserve health-state and meditation-cache completion.
            if (stageChange) age.PostResolveLifeStageChange();
            return false;
        }

        internal static string Years(long ticks) => ((decimal)ticks / 3600000m).ToString("0.######", CultureInfo.CurrentCulture);
        internal static bool HasClock(Pawn pawn)
        {
            if (!IsTiantu(pawn)) return false;
            var c = pawn.TryGetComp<Comp_TWLK_Tiantu>();
            return c != null && (c.lifecycleVersion == TWLK_TiantuLifecycleClock.Version
                || (c.lifecyclePendingNew && c.lifecyclePendingVersion == 1));
        }
    }

    [HarmonyPatch(typeof(Pawn_AgeTracker), nameof(Pawn_AgeTracker.AgeTickInterval))]
    internal static class TWLK_MechanicalAdult_MapTick
    {
        private static bool Prefix(Pawn_AgeTracker __instance, Pawn ___pawn, bool ___lifeStageChange) =>
            TWLK_TiantuMechanicalAdult.HandleTick(___pawn, __instance, ___lifeStageChange);
    }

    [HarmonyPatch(typeof(Pawn_AgeTracker), nameof(Pawn_AgeTracker.AgeTickMothballed))]
    internal static class TWLK_MechanicalAdult_WorldTick
    {
        private static bool Prefix(Pawn_AgeTracker __instance, Pawn ___pawn, bool ___lifeStageChange) =>
            TWLK_TiantuMechanicalAdult.HandleTick(___pawn, __instance, ___lifeStageChange);
    }

    [HarmonyPatch(typeof(Pawn_AgeTracker), "BirthdayBiological")]
    internal static class TWLK_MechanicalAdult_Birthday
    {
        private static bool Prefix(Pawn ___pawn) => !TWLK_TiantuMechanicalAdult.IsTiantu(___pawn);
    }

    [HarmonyPatch(typeof(Pawn_AgeTracker), "get_CurLifeStageIndex")]
    internal static class TWLK_MechanicalAdult_Stage
    {
        private static bool Prefix(Pawn ___pawn, ref int __result)
        {
            if (!TWLK_TiantuMechanicalAdult.IsTiantu(___pawn)) return true;
            __result = 0;
            return false;
        }
    }

    [HarmonyPatch(typeof(Pawn_AgeTracker), "get_AgeNumberString")]
    internal static class TWLK_MechanicalAdult_Number
    {
        private static bool Prefix(Pawn ___pawn, ref string __result)
        {
            if (!TWLK_TiantuMechanicalAdult.HasClock(___pawn)) return true;
            __result = "TWLK_MachineAgeNumber".Translate(TWLK_TiantuMechanicalAdult.Years(TWLK_TiantuLifecycleClock.TotalTicks(___pawn)));
            return false;
        }
    }

    [HarmonyPatch(typeof(Pawn_AgeTracker), "get_AgeTooltipString")]
    internal static class TWLK_MechanicalAdult_Tooltip
    {
        private static bool Prefix(Pawn ___pawn, ref string __result)
        {
            if (!TWLK_TiantuMechanicalAdult.HasClock(___pawn)) return true;
            __result = string.Empty;
            return false;
        }
    }

    [HarmonyPatch(typeof(PawnGenerator), "GenerateRandomAge")]
    internal static class TWLK_MechanicalAdult_Generation
    {
        private static void Postfix(Pawn pawn) => TWLK_TiantuMechanicalAdult.PrepareGeneratedAdult(pawn);
    }
}
