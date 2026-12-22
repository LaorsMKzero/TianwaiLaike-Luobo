using System;
using Verse;

namespace TWLK
{
    public enum TWLK_TiantuInitialAgeSource { Unknown, World, Factory, Manufactured, Converted, Historical, Unique }

    public static class TWLK_TiantuLifecycleGeneration
    {
        public const long YearTicks = 3600000L;
        public const int PendingVersion = 1;
        public static int BackgroundBonusYears(string name)
        {
            switch (name) {
                case "TWLK_BG01_CivilianFactory": return 200;
                case "TWLK_BG02_MilitaryLine":
                case "TWLK_BG03_EmergencyAssembly": return 100;
                default: return 0;
            }
        }
        public static bool IsBonusBackground(string name)
        {
            int years = BackgroundBonusYears(name);
            return years == 100 || years == 200;
        }
        public static bool HasExplicitAgeProfile(Pawn pawn)
        {
            var p = pawn?.TryGetComp<Comp_TWLK_Tiantu>()?.character;
            return p != null && (p.biologicalAge >= 0f || p.chronologicalAge >= 0f || !string.IsNullOrEmpty(p.storyIdentity));
        }
        private static bool Safe => Current.Game != null && Find.TickManager != null && UnityData.IsInMainThread
            && Current.ProgramState == ProgramState.Playing && Scribe.mode == LoadSaveMode.Inactive
            && !LongEventHandler.ShouldWaitForEvent;

        // Acceptance means that the final new-pawn plan was durably staged, not necessarily clock-committed.
        // Source/request/background values are copied while the invocation still owns them.
        public static bool InitializeNewFromSource(Pawn pawn, TWLK_TiantuInitialAgeSource source,
            long requestedRuntimeTicks = -1L, long requestedTotalTicks = -1L, int backgroundBonusYears = -1)
        {
            if (!TWLK_TiantuMechanicalAdult.IsTiantu(pawn) || pawn.ageTracker == null) return false;
            if (Scribe.mode == LoadSaveMode.Saving)
                throw new InvalidOperationException("Cannot stage a new-pawn lifecycle plan during an active save snapshot.");
            var c = pawn.TryGetComp<Comp_TWLK_Tiantu>();
            if (c == null || c.initialized || c.lifecycleVersion != 0) return false;
            if (c.lifecyclePendingNew) return c.lifecyclePendingVersion == PendingVersion;
            string background = pawn.story?.Childhood?.defName;
            if (backgroundBonusYears == -1) backgroundBonusYears = BackgroundBonusYears(background);
            if (backgroundBonusYears != 0 && backgroundBonusYears != 100 && backgroundBonusYears != 200)
                throw new ArgumentOutOfRangeException(nameof(backgroundBonusYears));
            if (source < TWLK_TiantuInitialAgeSource.Unknown || source > TWLK_TiantuInitialAgeSource.Unique)
                throw new ArgumentOutOfRangeException(nameof(source));
            if (requestedRuntimeTicks < -1L || requestedTotalTicks < -1L)
                throw new ArgumentOutOfRangeException("Requested age must be nonnegative or -1.");
            long originalRuntime, originalTotal;
            bool captured = TWLK_TiantuMechanicalAdult.TryPeekGenerationAge(pawn, out originalRuntime, out originalTotal);
            if (!captured) {
                // A native age tracker may already contain the adult compatibility proxy.
                // Retain the absence as a fact rather than importing an invented runtime25.
                originalRuntime = originalTotal = -1L;
            }
            bool fixedProfile = HasExplicitAgeProfile(pawn) || source == TWLK_TiantuInitialAgeSource.Unique;
            long runtime = requestedRuntimeTicks >= 0 ? requestedRuntimeTicks : originalRuntime;
            long total = requestedTotalTicks >= 0 ? requestedTotalTicks : originalTotal;
            if (fixedProfile) {
                var p = c.character;
                runtime = p?.biologicalAge >= 0f ? (long)(p.biologicalAge * YearTicks) : originalRuntime;
                total = p?.chronologicalAge >= 0f ? (long)(p.chronologicalAge * YearTicks) : originalTotal;
                backgroundBonusYears = 0;
            }
            else switch (source) {
                case TWLK_TiantuInitialAgeSource.World:
                    if (requestedRuntimeTicks < 0 && requestedTotalTicks < 0) {
                        runtime = Rand.RangeInclusive(5 * (int)YearTicks, 30 * (int)YearTicks); total = runtime;
                    }
                    break;
                case TWLK_TiantuInitialAgeSource.Factory:
                    runtime = Rand.RangeInclusive(0, 2 * (int)YearTicks); total = runtime; break;
                case TWLK_TiantuInitialAgeSource.Manufactured:
                case TWLK_TiantuInitialAgeSource.Converted:
                    runtime = total = 0; break;
            }
            long bonus = backgroundBonusYears * YearTicks;
            // New records cannot silently normalize an inconsistent explicit/captured request.
            if (runtime < 0 || total < runtime || total > long.MaxValue - TWLK_TiantuMechanicalAdult.AdultProxyTicks - bonus)
                throw new ArgumentOutOfRangeException("New-pawn age capture is missing, inconsistent or outside native chronology range.");
            c.lifecyclePendingSource = source;
            c.lifecyclePendingRequestedRuntimeTicks = requestedRuntimeTicks;
            c.lifecyclePendingRequestedTotalTicks = requestedTotalTicks;
            c.lifecyclePendingOriginalRuntimeTicks = originalRuntime;
            c.lifecyclePendingOriginalTotalTicks = originalTotal;
            c.lifecyclePendingBackground = background;
            c.lifecyclePendingBonusYears = backgroundBonusYears;
            c.lifecyclePendingRuntimeTicks = runtime + bonus;
            c.lifecyclePendingTotalTicks = total + bonus;
            c.lifecyclePendingVersion = PendingVersion;
            c.lifecyclePendingNew = true; // Publish only after complete validation and plan preparation.
            if (captured) TWLK_TiantuMechanicalAdult.TryConsumeGenerationAge(pawn, out originalRuntime, out originalTotal);
            TWLK_TiantuLifecycleClock.Register(pawn);
            return true;
        }

        // Minimal interface for the background package. Call after the final Childhood
        // background is fixed and after InitializeNewFromSource staged the plan, but
        // before the first safe commit; calling after commit only verifies the
        // persisted idempotency key and never writes age. Explicit fixed profiles
        // (including Tusi Yuan 25/250 and Unique) own their age and accept no bonus.
        // Idempotency key: (lifecyclePendingBackground, lifecyclePendingBonusYears).
        // Persisted gate: lifecycleBackgroundAgeApplied / lifecycleNewAgeEligible.
        public static bool TryApplyBackgroundAgeOnce(Pawn pawn, string backgroundDefName)
        {
            if (Scribe.mode == LoadSaveMode.Saving) return false;
            if (pawn == null || !TWLK_TiantuMechanicalAdult.IsTiantu(pawn)) return false;
            int years = BackgroundBonusYears(backgroundDefName);
            if (years != 100 && years != 200) return false;
            string finalBackground = pawn.story?.Childhood?.defName;
            if (!string.IsNullOrEmpty(finalBackground) && finalBackground != backgroundDefName) return false;
            var c = pawn.TryGetComp<Comp_TWLK_Tiantu>();
            if (c == null) return false;
            bool fixedAge = HasExplicitAgeProfile(pawn)
                || (c.lifecyclePendingNew && c.lifecyclePendingSource == TWLK_TiantuInitialAgeSource.Unique);
            if (c.lifecyclePendingNew)
            {
                if (c.lifecyclePendingVersion != PendingVersion) return false;
                if (fixedAge) return true; // fixed profile wins; one-time no-op
                if (c.lifecycleVersion != 0 || c.lifecyclePendingClockStarted)
                    return c.lifecyclePendingBackground == backgroundDefName
                        && c.lifecyclePendingBonusYears == years;
                long delta = (long)(years - c.lifecyclePendingBonusYears) * YearTicks;
                long runtime = c.lifecyclePendingRuntimeTicks;
                long total = c.lifecyclePendingTotalTicks;
                if (delta < 0L && runtime < -delta) return false; // never subtract below zero
                long nextRuntime = runtime + delta;
                long nextTotal = total + delta;
                if (nextRuntime < 0L || nextTotal < nextRuntime
                    || nextTotal > long.MaxValue - TWLK_TiantuMechanicalAdult.AdultProxyTicks) return false;
                c.lifecyclePendingRuntimeTicks = nextRuntime;
                c.lifecyclePendingTotalTicks = nextTotal;
                c.lifecyclePendingBonusYears = years;
                c.lifecyclePendingBackground = backgroundDefName;
                return true;
            }
            if (fixedAge) return c.lifecycleBackgroundAgeApplied;
            if (c.lifecycleVersion == TWLK_TiantuLifecycleClock.Version && c.lifecycleNewAgeEligible)
            {
                if (c.lifecycleBackgroundAgeApplied) return true;
                return TWLK_TiantuLifecycleClock.ApplyBackgroundBonusOnce(pawn, years);
            }
            // Committed plan keeps its key after the eligibility gate closes.
            // An old migrated pawn has no key and therefore can never gain bonus years.
            return c.lifecycleBackgroundAgeApplied
                && c.lifecyclePendingBackground == backgroundDefName
                && c.lifecyclePendingBonusYears == years;
        }

        // Final-childhood reconciliation. The background package may fix the final
        // Childhood after InitializeNewFromSource staged the plan; before the first
        // live commit recompute the declared bonus from the final Childhood and
        // adjust the staged plan by delta only. After commit the persisted gates
        // make this a no-op; repeated calls, reloads and repeated loads never stack.
        // Callers that fix the Childhood after the first commit must call
        // TryApplyBackgroundAgeOnce before that commit; see HANDOFF interface note.
        public static bool ReconcileBackgroundAge(Pawn pawn)
        {
            if (Scribe.mode == LoadSaveMode.Saving) return false;
            if (pawn == null || !TWLK_TiantuMechanicalAdult.IsTiantu(pawn)) return false;
            var c = pawn.TryGetComp<Comp_TWLK_Tiantu>();
            if (c == null) return false;
            string finalBackground = pawn.story?.Childhood?.defName;
            int finalYears = BackgroundBonusYears(finalBackground);
            if (c.lifecyclePendingNew)
            {
                if (c.lifecycleVersion != 0 || c.lifecyclePendingClockStarted)
                    return c.lifecyclePendingBonusYears == finalYears;
                if (HasExplicitAgeProfile(pawn) || c.lifecyclePendingSource == TWLK_TiantuInitialAgeSource.Unique)
                    return c.lifecyclePendingBonusYears == 0;
                int staged = c.lifecyclePendingBonusYears;
                if (staged == finalYears) return true;
                long delta = (long)(finalYears - staged) * YearTicks;
                long runtime = c.lifecyclePendingRuntimeTicks;
                long total = c.lifecyclePendingTotalTicks;
                if (delta < 0L && runtime < -delta) return false;
                long nextRuntime = runtime + delta;
                long nextTotal = total + delta;
                if (nextRuntime < 0L || nextTotal < nextRuntime
                    || nextTotal > long.MaxValue - TWLK_TiantuMechanicalAdult.AdultProxyTicks) return false;
                c.lifecyclePendingRuntimeTicks = nextRuntime;
                c.lifecyclePendingTotalTicks = nextTotal;
                c.lifecyclePendingBonusYears = finalYears;
                c.lifecyclePendingBackground = finalBackground;
                return true;
            }
            if (c.lifecycleVersion == TWLK_TiantuLifecycleClock.Version && c.lifecycleNewAgeEligible)
            {
                if (c.lifecycleBackgroundAgeApplied) return true;
                if (finalYears == 0) return true;
                return TWLK_TiantuLifecycleClock.ApplyBackgroundBonusOnce(pawn, finalYears);
            }
            return c.lifecycleBackgroundAgeApplied;
        }

        // Safe retries consume the persisted plan only; they never replay profiles/genes/health or draw RNG.
        public static bool TryCommitPending(Pawn pawn)
        {
            var c = pawn?.TryGetComp<Comp_TWLK_Tiantu>();
            if (!TWLK_TiantuMechanicalAdult.IsTiantu(pawn) || c == null || !c.initialized || c.lifecycleNewInitializationFailed || !c.lifecyclePendingNew
                || c.lifecyclePendingVersion != PendingVersion || !Safe) return false;
            ReconcileBackgroundAge(pawn);
            if (c.lifecyclePendingRuntimeTicks < 0 || c.lifecyclePendingTotalTicks < c.lifecyclePendingRuntimeTicks
                || c.lifecyclePendingTotalTicks > long.MaxValue - TWLK_TiantuMechanicalAdult.AdultProxyTicks) return false;
            if (c.lifecycleVersion == 0) {
                c.lifecyclePendingClockStarted = true;
                if (!TWLK_TiantuLifecycleClock.InitializeNew(pawn, c.lifecyclePendingRuntimeTicks, c.lifecyclePendingTotalTicks)) return false;
            }
            else if (c.lifecycleVersion != TWLK_TiantuLifecycleClock.Version || !c.lifecyclePendingClockStarted) return false;
            // The age bonus is already part of the plan; zero closes the normal new-pawn bonus gate.
            if (!c.lifecycleBackgroundAgeApplied && !TWLK_TiantuLifecycleClock.ApplyBackgroundBonusOnce(pawn, 0)) return false;
            c.lifecyclePendingNew = false;
            return true;
        }
    }
}
