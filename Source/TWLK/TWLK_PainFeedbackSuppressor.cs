using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace TWLK
{
    public static class TWLK_PainFeedbackSuppressor
    {
        public const string HediffName = "TWLK_PainFeedbackSuppressor";
        public const string ShutdownName = "TWLK_PainSimulationShutdown";
        public const string InstallationPartName = "TWLK_TiantuHeadModule";

        public static bool Active(Pawn pawn)
        {
            if (!TWLK_TiantuUtility.IsTiantuPawn(pawn) || pawn.Dead || pawn.Destroyed ||
                pawn.health?.hediffSet?.hediffs == null) return false;
            var hediffs = pawn.health.hediffSet.hediffs;
            for (int i = 0; i < hediffs.Count; i++)
            {
                Hediff h = hediffs[i];
                if (h.def?.defName == HediffName &&
                    h.Part?.def?.defName == InstallationPartName &&
                    !pawn.health.hediffSet.PartIsMissing(h.Part)) return true;
            }
            return false;
        }

        public static void RemoveShutdown(Pawn pawn)
        {
            if (pawn?.health?.hediffSet?.hediffs == null) return;
            foreach (Hediff hediff in pawn.health.hediffSet.hediffs
                .Where(h => h.def?.defName == ShutdownName).ToArray())
                pawn.health.RemoveHediff(hediff);
        }

        public static void EnforceEligibility(Pawn pawn)
        {
            if (!TWLK_TiantuUtility.IsTiantuPawn(pawn) ||
                pawn.health?.hediffSet?.hediffs == null) return;
            var hediffs = pawn.health.hediffSet.hediffs;
            for (int i = 0; i < hediffs.Count; i++)
            {
                if (hediffs[i].def?.defName != ShutdownName) continue;
                if (!Active(pawn)) RemoveShutdown(pawn);
                return;
            }
        }

        // This per-pawn saved marker is deliberately separate from the implant.
        // A later removal must never cause another free initial grant.
        public static bool TryInitialGrant(Pawn pawn, bool requireRegisteredIdentity)
        {
            if (pawn == null || pawn.Dead || pawn.Destroyed ||
                !TWLK_TiantuProfiles.HasTusiYuanProfile(pawn) ||
                (requireRegisteredIdentity && !TWLK_TiantuProfiles.IsTusiYuan(pawn))) return false;
            Comp_TWLK_Tiantu state = pawn.TryGetComp<Comp_TWLK_Tiantu>();
            if (state == null || state.painSuppressorInitialGrantDone) return false;
            if (Active(pawn))
            {
                state.painSuppressorInitialGrantDone = true;
                return true;
            }
            HediffDef def = DefDatabase<HediffDef>.GetNamedSilentFail(HediffName);
            BodyPartRecord part = pawn.health?.hediffSet?.GetNotMissingParts()
                .FirstOrDefault(p => p.def.defName == InstallationPartName);
            if (def == null || part == null) return false;
            pawn.health.AddHediff(def, part);
            if (!Active(pawn)) return false;
            state.painSuppressorInitialGrantDone = true;
            return true;
        }
    }

    public sealed class HediffCompProperties_TWLK_PainFeedbackSuppressor : HediffCompProperties
    {
        public HediffCompProperties_TWLK_PainFeedbackSuppressor()
        { compClass = typeof(HediffComp_TWLK_PainFeedbackSuppressor); }
    }

    public sealed class HediffComp_TWLK_PainFeedbackSuppressor : HediffComp
    {
        public override void CompPostPostRemoved()
        {
            base.CompPostPostRemoved();
            TWLK_PainFeedbackSuppressor.RemoveShutdown(parent?.pawn);
        }
    }

    // Health callbacks also cover losing an ancestor of the installation part.
    [HarmonyPatch(typeof(Pawn_HealthTracker), nameof(Pawn_HealthTracker.Notify_HediffChanged))]
    public static class TWLK_Patch_PainSuppressorHealthChanged
    {
        public static void Postfix(Pawn_HealthTracker __instance)
        {
            TWLK_PainFeedbackSuppressor.EnforceEligibility(
                TWLK_TiantuImmunityUtility.GetPawnFromHealthTracker(__instance));
        }
    }

    public sealed class GameComponent_TWLK_PainSuppressorMigration : GameComponent
    {
        private bool pendingLoadPass = true;

        public GameComponent_TWLK_PainSuppressorMigration(Game game) { }

        public override void GameComponentTick()
        {
            if (!pendingLoadPass) return;
            pendingLoadPass = false;
            Pawn unique = Current.Game?.GetComponent<TWLK_GameComponent>()?.tiantu;
            // All mutations occur on the first simulation tick, never while Scribe
            // is resolving pawn/health references on the loading thread.
            TWLK_PainFeedbackSuppressor.TryInitialGrant(unique, true);
            foreach (Pawn pawn in PawnsFinder.AllMapsWorldAndTemporary_AliveOrDead
                .Where(p => p != null && !p.Dead && !p.Destroyed).ToArray())
                TWLK_PainFeedbackSuppressor.EnforceEligibility(pawn);
            TWLK_PainFeedbackSuppressor.EnforceEligibility(unique);
        }
    }
}
