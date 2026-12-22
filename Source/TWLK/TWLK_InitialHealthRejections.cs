using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace TWLK
{
    public enum TWLK_InitialHealthRejectionReason { None, BiologicalDisease, VacuumExposure, PsychicImplant }

    public sealed class TWLK_InitialHealthRejection : IExposable
    {
        public string defName;
        public TWLK_InitialHealthRejectionReason reason;
        public void ExposeData()
        {
            Scribe_Values.Look(ref defName, "condition");
            Scribe_Values.Look(ref reason, "reason", TWLK_InitialHealthRejectionReason.None);
        }
    }

    // A small report on the generated pawn, rather than messages for hidden
    // world generation. Selecting the pawn exposes it through its inspect text.
    public static class TWLK_InitialHealthRejections
    {
        public const int MaximumEntries = 16;

        public static bool TryGetReason(HediffDef def, out TWLK_InitialHealthRejectionReason reason)
        {
            reason = TWLK_InitialHealthRejectionReason.None;
            if (!TWLK_TiantuImmunityUtility.IsBlockedHediffForTiantu(def)) return false;
            if (TWLK_TiantuImmunityUtility.IsToxicOrPoisonHediff(def))
                reason = TWLK_InitialHealthRejectionReason.BiologicalDisease;
            else if (TWLK_TiantuImmunityUtility.IsVacuumOrSpaceExposureHediff(def))
                reason = TWLK_InitialHealthRejectionReason.VacuumExposure;
            else if (TWLK_TiantuImmunityUtility.IsPsychicWhisperOrPsychicHediff(def))
                reason = TWLK_InitialHealthRejectionReason.PsychicImplant;
            return reason != TWLK_InitialHealthRejectionReason.None;
        }

        public static void Record(Pawn pawn, HediffDef def)
        {
            if (!TWLK_TiantuUtility.IsTiantuPawn(pawn) || pawn.Dead || pawn.Destroyed ||
                Scribe.mode != LoadSaveMode.Inactive || string.IsNullOrEmpty(def?.defName) ||
                (!PawnGenerator.IsBeingGenerated(pawn) && !TWLK_TiantuGeneration.IsFreshlyConstructed(pawn))) return;
            Comp_TWLK_Tiantu state = pawn.TryGetComp<Comp_TWLK_Tiantu>();
            if (state == null || state.initialized || !TryGetReason(def, out var reason)) return;
            if (state.initialHealthRejections == null)
                state.initialHealthRejections = new List<TWLK_InitialHealthRejection>();
            var entries = state.initialHealthRejections;
            if (entries.Any(e => e?.defName == def.defName && e.reason == reason)) return;
            if (entries.Count >= MaximumEntries)
            {
                state.initialHealthRejectionOverflow |= 1 << (int)reason;
                return;
            }
            entries.Add(new TWLK_InitialHealthRejection { defName = def.defName, reason = reason });
        }

        public static void Normalize(Comp_TWLK_Tiantu state)
        {
            if (state == null) return;
            state.initialHealthRejectionOverflow &= 14;
            if (state.initialHealthRejections == null) return;
            var valid = new List<TWLK_InitialHealthRejection>();
            foreach (var entry in state.initialHealthRejections)
            {
                if (entry == null || string.IsNullOrEmpty(entry.defName) ||
                    !Enum.IsDefined(typeof(TWLK_InitialHealthRejectionReason), entry.reason) ||
                    entry.reason == TWLK_InitialHealthRejectionReason.None ||
                    valid.Any(e => e.defName == entry.defName && e.reason == entry.reason)) continue;
                valid.Add(entry);
                if (valid.Count == MaximumEntries) break;
            }
            state.initialHealthRejections = valid;
        }

        public static string GetReport(Pawn pawn)
        {
            if (!TWLK_TiantuUtility.IsTiantuPawn(pawn)) return null;
            var state = pawn.TryGetComp<Comp_TWLK_Tiantu>();
            var entries = state?.initialHealthRejections;
            if (state == null || (entries == null || entries.Count == 0) && state.initialHealthRejectionOverflow == 0) return null;
            var lines = new List<string>();
            foreach (var entry in entries ?? new List<TWLK_InitialHealthRejection>())
            {
                if (entry == null || string.IsNullOrEmpty(entry.defName)) continue;
                HediffDef def = DefDatabase<HediffDef>.GetNamedSilentFail(entry.defName);
                string label = def?.LabelCap ?? "TWLK_InitialHealthUnknown".Translate().ToString();
                string key = ReasonKey(entry.reason);
                if (key != null) lines.Add("TWLK_InitialHealthRejected".Translate(label, key.Translate()).ToString());
                if (lines.Count == MaximumEntries) break;
            }
            for (int i = 1; i <= 3; i++)
                if ((state.initialHealthRejectionOverflow & (1 << i)) != 0)
                    lines.Add("TWLK_InitialHealthMoreRejected".Translate(ReasonKey((TWLK_InitialHealthRejectionReason)i).Translate()).ToString());
            return lines.Count == 0 ? null : string.Join("\n", lines);
        }

        private static string ReasonKey(TWLK_InitialHealthRejectionReason reason)
        {
            switch (reason)
            {
                case TWLK_InitialHealthRejectionReason.BiologicalDisease: return "TWLK_InitialHealthDiseaseReason";
                case TWLK_InitialHealthRejectionReason.VacuumExposure: return "TWLK_InitialHealthVacuumReason";
                case TWLK_InitialHealthRejectionReason.PsychicImplant: return "TWLK_InitialHealthPsychicReason";
                default: return null;
            }
        }
    }

    [HarmonyPatch(typeof(Pawn_HealthTracker), nameof(Pawn_HealthTracker.AddHediff), new Type[]
        { typeof(Hediff), typeof(BodyPartRecord), typeof(DamageInfo?), typeof(DamageWorker.DamageResult) })]
    public static class TWLK_InitialHealthAddRejection
    {
        public static void Postfix(Pawn_HealthTracker __instance, Hediff hediff, bool __runOriginal)
        {
            if (!__runOriginal) TWLK_InitialHealthRejections.Record(
                TWLK_TiantuImmunityUtility.GetPawnFromHealthTracker(__instance), hediff?.def);
        }
    }

    [HarmonyPatch(typeof(HealthUtility), nameof(HealthUtility.AdjustSeverity))]
    public static class TWLK_InitialHealthSeverityRejection
    {
        public static void Postfix(Pawn pawn, HediffDef hdDef, float sevOffset, bool __runOriginal)
        {
            if (!__runOriginal && sevOffset > 0f) TWLK_InitialHealthRejections.Record(pawn, hdDef);
        }
    }
}
