using System;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using Verse;

namespace TWLK
{
    public enum TWLK_TiantuGenerationOrigin { Unknown, World, Factory, Rescue, Conversion, Starting, Unique }

    // A ticket belongs to exactly one immediate GeneratePawn call. It is consumed
    // before native generation starts, so nested relation generation cannot inherit it.
    public static class TWLK_TiantuGeneration
    {
        private sealed class Ticket
        {
            internal TWLK_TiantuGenerationOrigin Origin;
            internal bool Consumed;
            internal PawnKindDef Kind;
        }
        [ThreadStatic] private static Ticket pending;
        [ThreadStatic] private static Invocation current;
        private static readonly ConditionalWeakTable<Pawn, object> newlyConstructed = new ConditionalWeakTable<Pawn, object>();

        internal static bool IsFreshlyConstructed(Pawn pawn) => pawn != null && newlyConstructed.TryGetValue(pawn, out _);
        internal static void MarkConstructed(Pawn pawn)
        {
            if (pawn != null) newlyConstructed.GetValue(pawn, _ => new object());
        }

        public sealed class Invocation
        {
            internal Invocation Previous;
            internal TWLK_TiantuGenerationOrigin Origin;
            internal long RequestedBiologicalTicks;
            internal long RequestedChronologicalTicks;
            internal BodyTypeDef RequestedBodyType;
            internal HairDef RequestedHair;
            internal UnityEngine.Color? RequestedHairColor;
        }

        public static TWLK_TiantuGenerationOrigin CurrentOrigin => current?.Origin ?? TWLK_TiantuGenerationOrigin.Unknown;
        // -1 means not explicitly requested; zero is a real, authored value.
        // These are captured before native generation can fill default ages.
        public static long CurrentRequestedBiologicalTicks => current?.RequestedBiologicalTicks ?? -1L;
        public static long CurrentRequestedChronologicalTicks => current?.RequestedChronologicalTicks ?? -1L;

        public static BodyTypeDef CurrentRequestedBodyType => current?.RequestedBodyType;
        public static HairDef CurrentRequestedHair => current?.RequestedHair;
        public static UnityEngine.Color? CurrentRequestedHairColor => current?.RequestedHairColor;

        private static long RequestedTicks(float? years)
        {
            if (!years.HasValue) return -1L;
            float ticks = years.Value * 3600000f;
            return ticks >= 0f && ticks < long.MaxValue ? (long)ticks : -1L;
        }

        public static Pawn GeneratePawn(PawnGenerationRequest request, TWLK_TiantuGenerationOrigin origin)
        {
            Ticket previous = pending;
            pending = new Ticket { Origin = origin, Kind = request.KindDef };
            try { return PawnGenerator.GeneratePawn(request); }
            finally { pending = previous; }
        }

        internal static Invocation Enter(PawnGenerationRequest request)
        {
            var frame = new Invocation
            {
                Previous = current, Origin = Consume(request),
                RequestedBiologicalTicks = RequestedTicks(request.FixedBiologicalAge),
                RequestedChronologicalTicks = RequestedTicks(request.FixedChronologicalAge),
                RequestedBodyType = request.ForceBodyType,
                RequestedHair = request.KindDef?.forcedHair,
                RequestedHairColor = request.KindDef?.forcedHairColor
            };
            current = frame;
            return frame;
        }

        internal static void Exit(Invocation frame)
        {
            if (frame != null) current = frame.Previous;
        }

        private static TWLK_TiantuGenerationOrigin Consume(PawnGenerationRequest request)
        {
            if (TWLK_TiantuProfiles.Race(request.KindDef?.race) == null)
                return TWLK_TiantuGenerationOrigin.Unknown;
            if (pending != null && !pending.Consumed && pending.Kind == request.KindDef)
            {
                pending.Consumed = true;
                return pending.Origin;
            }
            if (request.Context == PawnGenerationContext.NonPlayer) return TWLK_TiantuGenerationOrigin.World;
            if (request.Context == PawnGenerationContext.PlayerStarter) return TWLK_TiantuGenerationOrigin.Starting;
            return TWLK_TiantuGenerationOrigin.Unknown;
        }

        internal static void GrantInitialSuppressor(Pawn pawn, TWLK_TiantuGenerationOrigin origin)
        {
            var state = pawn.TryGetComp<Comp_TWLK_Tiantu>();
            if (state == null || state.painSuppressorInitialGrantDone) return;
            if (TWLK_TiantuProfiles.HasTusiYuanProfile(pawn))
            {
                TWLK_PainFeedbackSuppressor.TryInitialGrant(pawn, false);
                return;
            }
            // Every new ordinary pawn receives the marker, including the 90%
            // without an implant. Removal/load can therefore never reroll it.
            state.painSuppressorInitialGrantDone = true;
            if (origin != TWLK_TiantuGenerationOrigin.World) return;
            uint hash = unchecked((uint)pawn.thingIDNumber ^ 0x5061696eu);
            hash ^= hash >> 16; hash = unchecked(hash * 0x7feb352du);
            hash ^= hash >> 15; hash = unchecked(hash * 0x846ca68bu); hash ^= hash >> 16;
            if (hash % 10 != 0 || TWLK_PainFeedbackSuppressor.Active(pawn)) return;
            HediffDef def = DefDatabase<HediffDef>.GetNamedSilentFail(TWLK_PainFeedbackSuppressor.HediffName);
            BodyPartRecord head = pawn.health?.hediffSet?.GetNotMissingParts()
                .FirstOrDefault(p => p.def.defName == TWLK_PainFeedbackSuppressor.InstallationPartName);
            if (def != null && head != null) pawn.health.AddHediff(def, head);
        }
    }

    // Redressed/reused world pawns never enter this native method. The outer
    // GeneratePawn method is not evidence that its result was newly constructed.
    [HarmonyPatch(typeof(PawnGenerator), "GenerateNewPawnInternal")]
    public static class TWLK_Patch_TiantuGenerateNewPawn
    {
        public const string SavingRejectionMessage = "[TWLK] A new Tiantu cannot be generated while saving. Retry generation after saving has finished.";

        // This native method is reached only for genuinely new pawns, before
        // TryGenerateNewPawnInternal calls ThingMaker.MakeThing. Reused world
        // pawns take the separate RedressPawn branch and remain unaffected.
        [HarmonyPriority(Priority.First)]
        public static void Prefix(ref PawnGenerationRequest __0)
        {
            if (Scribe.mode == LoadSaveMode.Saving &&
                __0.KindDef?.race?.GetModExtension<TWLK_TiantuRaceExtension>() != null)
                throw new InvalidOperationException(SavingRejectionMessage);
        }

        public static void Postfix(Pawn __result)
        {
            TWLK_TiantuGeneration.MarkConstructed(__result);
            TWLK_TiantuProfiles.InitializeNewPawn(__result, TWLK_TiantuGeneration.CurrentOrigin);
        }
    }
}
