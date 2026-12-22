using System.Collections.Generic;
using HarmonyLib;
using Verse;

namespace TWLK
{
    public static class TWLK_PersonalityCoreLifeUtility
    {
        public const string PersonalityCoreHediffDefName =
            "TWLK_AutonomousPersonalityCore";

        private static readonly HashSet<Pawn> PendingDeaths =
            new HashSet<Pawn>();
        private static Game pendingGame;

        public static bool HasPersonalityCore(Pawn pawn)
        {
            if (pawn?.health?.hediffSet?.hediffs == null)
            {
                return false;
            }

            foreach (Hediff hediff in pawn.health.hediffSet.hediffs)
            {
                if (IsValidCore(pawn, hediff))
                {
                    return true;
                }
            }

            return false;
        }

        internal static bool IsValidCore(Pawn pawn, Hediff core)
        {
            return core?.def != null && ReferenceEquals(core.def, DefDatabase<HediffDef>.GetNamedSilentFail(PersonalityCoreHediffDefName))
                && ReferenceEquals(core.pawn, pawn) && core.Part != null
                && core.Part.def?.defName == "TWLK_TiantuHeadModule"
                && pawn.RaceProps.body.AllParts.Contains(core.Part)
                && pawn.health.hediffSet.hediffs.Contains(core)
                && !pawn.health.hediffSet.PartIsMissing(core.Part);
        }

        internal static bool IsTerminal(Pawn pawn) =>
            pawn?.TryGetComp<Comp_TWLK_Tiantu>()?.personalityCoreLost == true;

        internal static void LatchLoss(Pawn pawn)
        {
            if (!TWLK_TiantuUtility.IsTiantuPawn(pawn)) return;
            if (Scribe.mode != LoadSaveMode.Inactive || !UnityData.IsInMainThread)
            {
                TWLK_CoreLifeLoadValidation.Register(pawn);
                return;
            }
            Comp_TWLK_Tiantu state = pawn.TryGetComp<Comp_TWLK_Tiantu>();
            if (state == null || !state.initialized) return;
            state.personalityCoreLost = true;
            if (!pawn.Dead && !pawn.Destroyed)
            {
                lock (PendingDeaths)
                {
                    if (pendingGame != Current.Game) { PendingDeaths.Clear(); pendingGame = Current.Game; }
                    PendingDeaths.Add(pawn);
                }
            }
        }

        public static void QueueDeathIfPersonalityCoreMissing(Pawn pawn)
        {
            if (!TWLK_TiantuUtility.IsTiantuPawn(pawn)) return;
            if (Scribe.mode != LoadSaveMode.Inactive || !UnityData.IsInMainThread)
            {
                TWLK_CoreLifeLoadValidation.Register(pawn);
                return;
            }
            Comp_TWLK_Tiantu state = pawn.TryGetComp<Comp_TWLK_Tiantu>();
            if (state == null || !state.initialized) return;
            if (state.personalityCoreLost || !HasPersonalityCore(pawn)) LatchLoss(pawn);
        }

        public static void ProcessPendingDeaths()
        {
            if (!UnityData.IsInMainThread || Scribe.mode != LoadSaveMode.Inactive
                || Current.ProgramState != ProgramState.Playing) return;
            TWLK_CoreLifeLoadValidation.Drain();
            Pawn[] pending;
            lock (PendingDeaths)
            {
                if (pendingGame != Current.Game) { PendingDeaths.Clear(); pendingGame = Current.Game; }
                if (PendingDeaths.Count == 0) return;
                pending = new Pawn[PendingDeaths.Count];
                PendingDeaths.CopyTo(pending);
                PendingDeaths.Clear();
            }

            foreach (Pawn pawn in pending)
            {
                if (pawn == null ||
                    pawn.Dead ||
                    pawn.Destroyed || !TWLK_TiantuUtility.IsTiantuPawn(pawn) ||
                    !IsTerminal(pawn))
                {
                    continue;
                }

                pawn.Kill(null, null);
            }
        }

        public static void ClearPendingDeaths()
        {
            lock (PendingDeaths) { PendingDeaths.Clear(); pendingGame = null; }
            TWLK_CoreLifeLoadValidation.Clear();
        }
    }

    public sealed class TWLK_HediffCompProperties_PersonalityCoreLife :
        HediffCompProperties
    {
        public TWLK_HediffCompProperties_PersonalityCoreLife()
        {
            compClass = typeof(TWLK_HediffComp_PersonalityCoreLife);
        }
    }

    public sealed class TWLK_HediffComp_PersonalityCoreLife : HediffComp
    {
        public override void CompPostPostRemoved()
        {
            base.CompPostPostRemoved();
            TWLK_PersonalityCoreLifeUtility.QueueDeathIfPersonalityCoreMissing(
                parent?.pawn);
        }
    }

    [HarmonyPatch(
        typeof(Pawn_HealthTracker),
        nameof(Pawn_HealthTracker.Notify_HediffChanged))]
    public static class TWLK_Patch_PersonalityCoreHealthChanged
    {
        public static void Postfix(
            Pawn_HealthTracker __instance,
            Hediff hediff)
        {
            TWLK_PersonalityCoreLifeUtility.QueueDeathIfPersonalityCoreMissing(
                TWLK_TiantuImmunityUtility.GetPawnFromHealthTracker(__instance));
        }
    }
}

namespace TWLK
{
    // Finalizer runs on both successful removal and exception unwind. Preserve native exception.
    [HarmonyPatch(typeof(Pawn_HealthTracker), nameof(Pawn_HealthTracker.RemoveHediff))]
    public static class TWLK_Patch_PersonalityCoreRemoved
    {
        public static void Prefix(Hediff hediff, out Hediff __state)
        {
            __state = null;
            if (Scribe.mode != LoadSaveMode.Inactive || !UnityData.IsInMainThread)
            {
                TWLK_CoreLifeLoadValidation.Register(hediff?.pawn);
                return;
            }
            __state = hediff?.pawn != null && TWLK_TiantuUtility.IsTiantuPawn(hediff.pawn)
                && TWLK_PersonalityCoreLifeUtility.IsValidCore(hediff.pawn, hediff) ? hediff : null;
        }
        public static System.Exception Finalizer(System.Exception __exception, Hediff __state)
        {
            if (Scribe.mode != LoadSaveMode.Inactive || !UnityData.IsInMainThread)
            {
                TWLK_CoreLifeLoadValidation.Register(__state?.pawn);
                return __exception;
            }
            try
            {
                if (__state != null && !__state.pawn.health.hediffSet.hediffs.Contains(__state))
                    TWLK_PersonalityCoreLifeUtility.LatchLoss(__state.pawn);
            }
            catch (System.Exception secondary)
            {
                if (__exception == null) throw;
                // Both failures are explicit; the original native exception remains the first inner exception.
                return new System.AggregateException("[TWLK] Core removal native failure plus terminal-latch failure", __exception, secondary);
            }
            return __exception;
        }
    }
}
