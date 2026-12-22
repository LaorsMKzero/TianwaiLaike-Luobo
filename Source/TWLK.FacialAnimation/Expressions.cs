using System;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace TWLK.FA
{
    internal enum FaceExpression { Neutral, Combat, Embarrassed, Silent, Unimpressed, Love, Pain, Happy, Sad, Sleeping, Playful, Tired }

    internal static class Expressions
    {
        internal static string Brow(FaceExpression expression)
        {
            switch (expression)
            {
                case FaceExpression.Combat: return "angled";
                case FaceExpression.Embarrassed: return "uneven";
                case FaceExpression.Silent:
                case FaceExpression.Unimpressed:
                case FaceExpression.Tired:
                case FaceExpression.Sleeping: return "flat";
                case FaceExpression.Pain:
                case FaceExpression.Sad: return "sad";
                case FaceExpression.Happy: return "happy";
                case FaceExpression.Love: return "tender";
                case FaceExpression.Playful: return "playful";
                default: return "normal";
            }
        }

        internal static string Mouth(FaceExpression expression, int age = 24)
        {
            switch (expression)
            {
                case FaceExpression.Embarrassed: return "awkward";
                case FaceExpression.Silent: return "silent";
                case FaceExpression.Unimpressed: return "unimpressed";
                case FaceExpression.Happy: return "smile";
                case FaceExpression.Love: return age % 210 < 120 ? "love" : "smile";
                case FaceExpression.Playful: return age % 180 < 90 ? "playful" : "smile";
                case FaceExpression.Tired: return "tired";
                case FaceExpression.Pain: return "pain";
                case FaceExpression.Sad: return "sad";
                default: return null; // Retain native speaking / breathing timing.
            }
        }

        internal static bool Closed(FaceExpression expression) => expression == FaceExpression.Pain || expression == FaceExpression.Sleeping;
        internal static bool Half(FaceExpression expression) => expression == FaceExpression.Unimpressed || expression == FaceExpression.Tired;
        internal static bool Soft(FaceExpression expression) => expression == FaceExpression.Happy || expression == FaceExpression.Love || expression == FaceExpression.Playful;
        internal static string Lid(FaceExpression expression) => Closed(expression) ? "close" : Half(expression) ? "half" : Soft(expression) ? "soft" : "normal";
        internal static string GazeFamily(FaceExpression expression) => expression == FaceExpression.Love ? "l" : Half(expression) ? "h" : Soft(expression) ? "s" : "g";
        internal static string Accent(FaceExpression expression) => expression == FaceExpression.Embarrassed ? "awkward"
            : expression == FaceExpression.Sad ? "sad" : Soft(expression) ? "warm" : "normal";
        internal static int VaporFrame(FaceExpression expression, int age)
        {
            if (expression != FaceExpression.Tired && expression != FaceExpression.Unimpressed) return -1;
            int phase = age % 240;
            return phase < 72 ? phase / 6 : -1;
        }

        internal static void Install(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(Pawn_InteractionsTracker), nameof(Pawn_InteractionsTracker.TryInteractWith)),
                postfix: new HarmonyMethod(typeof(Expressions), nameof(AfterInteraction)));
            harmony.Patch(AccessTools.Method(typeof(Pawn), nameof(Pawn.PostApplyDamage)),
                postfix: new HarmonyMethod(typeof(Expressions), nameof(AfterDamage)));
        }

        private static void AfterDamage(Pawn __instance, float totalDamageDealt)
        {
            if (totalDamageDealt > 0) __instance.GetComp<ExpressionComp>()?.NotifyPain();
        }

        private static void AfterInteraction(Pawn ___pawn, Pawn recipient, InteractionDef intDef, bool __result)
        {
            if (!__result) return;
            ExpressionComp initiator = ___pawn.GetComp<ExpressionComp>(), receiver = recipient.GetComp<ExpressionComp>();
            if (initiator == null && receiver == null) return;
            string name = intDef.defName;
            if (name == "RomanceAttempt" || name == "MarriageProposal")
            {
                bool rejected = ExpressionComp.RecentRejection(___pawn, 180);
                bool partnered = LovePartnerRelationUtility.LovePartnerRelationExists(___pawn, recipient);
                initiator?.NotifySocial(rejected || !partnered ? FaceExpression.Embarrassed : FaceExpression.Love, 420);
                receiver?.NotifySocial(rejected || !partnered ? FaceExpression.Silent : FaceExpression.Love, 300);
            }
            else if (name == "Insult" || name == "Slight")
            {
                initiator?.NotifySocial(FaceExpression.Silent, 240);
                receiver?.NotifySocial(FaceExpression.Unimpressed, 360);
            }
            else if (name == "Chitchat" || name == "DeepTalk" || name == "KindWords")
            {
                int duration = name == "Chitchat" ? 180 : 240;
                initiator?.NotifySocial(name == "Chitchat" && (___pawn.needs?.mood?.CurLevel ?? 0) >= .85f ? FaceExpression.Playful : FaceExpression.Happy, duration);
                receiver?.NotifySocial(FaceExpression.Happy, duration);
            }
        }
    }

    // Evaluate mutable jobs, health and memories on the game thread. Display
    // proxies only read this small cached state during parallel rendering.
    public sealed class ExpressionComp : ThingComp
    {
        private FaceExpression current, social;
        private int socialUntil = -1, painUntil = -1;
        private int socialCooldownUntil = -1;
        private bool tired, lowMood;
        private FaceExpression? preview;
        private int stateStarted, visualAge, previewAge = 24;
        internal bool NativePreview { get; private set; }
        // Held colonists do not tick. Read the explicit assembly holder here so
        // its closed-eye state also works immediately after loading a save.
        internal FaceExpression Current =>
            parent.ParentHolder is Comp_TWLK_TiantuAssemblyFacility chamber && ReferenceEquals(chamber.HeldPawn, parent)
                ? FaceExpression.Sleeping : preview ?? current;
        internal int VisualAge => preview.HasValue ? previewAge : visualAge;

        public override void PostSpawnSetup(bool respawningAfterLoad) => Refresh();
        public override void CompTick()
        {
            if (parent.IsHashIntervalTick(30)) Refresh();
            int age = Math.Max(0, (Find.TickManager?.TicksGame ?? 0) - stateStarted) / 6 * 6;
            if (age != visualAge)
            {
                bool changed = Expressions.Mouth(current, visualAge) != Expressions.Mouth(current, age)
                    || Expressions.VaporFrame(current, visualAge) != Expressions.VaporFrame(current, age)
                    || SubtleExpressions.SlowBlink(current, visualAge) != SubtleExpressions.SlowBlink(current, age);
                visualAge = age;
                if (changed) PortraitsCache.SetDirty((Pawn)parent);
            }
        }
        public override void CompTickRare() => Refresh();
        public override void PostExposeData()
        {
            Scribe_Values.Look(ref social, "twlkFaceSocial", FaceExpression.Neutral);
            Scribe_Values.Look(ref socialUntil, "twlkFaceSocialUntil", -1);
            Scribe_Values.Look(ref painUntil, "twlkFacePainUntil", -1);
            Scribe_Values.Look(ref socialCooldownUntil, "twlkFaceSocialCooldownUntil", -1);
        }

        internal void Refresh()
        {
            Pawn pawn = (Pawn)parent;
            FaceExpression next = Evaluate(pawn, Find.TickManager?.TicksGame ?? 0);
            if (current == next) return;
            current = next;
            stateStarted = Find.TickManager?.TicksGame ?? 0;
            visualAge = 0;
            if (pawn.Spawned) PortraitsCache.SetDirty(pawn);
        }

        internal void NotifyPain()
        {
            painUntil = (Find.TickManager?.TicksGame ?? 0) + 180;
            Refresh();
        }

        internal void NotifySocial(FaceExpression expression, int duration)
        {
            int tick = Find.TickManager?.TicksGame ?? 0;
            if (duration <= 0) return;
            // Repeated conversations must not turn into a permanent smile.
            // A negative event may interrupt a friendly response once; friendly
            // events cannot overwrite a still-active negative response.
            bool interruptFriendly = socialUntil > tick && SubtleExpressions.Friendly(social)
                && !SubtleExpressions.Friendly(expression);
            if (tick < socialCooldownUntil && !interruptFriendly) return;
            social = expression;
            socialUntil = tick + Math.Min(duration, 600);
            socialCooldownUntil = socialUntil + 900;
            Refresh();
        }

        private FaceExpression Evaluate(Pawn pawn, int tick)
        {
            if (pawn.Dead || !pawn.Awake()) return FaceExpression.Sleeping;
            if (painUntil > tick || pawn.Downed || (pawn.health?.hediffSet.PainTotal ?? 0) >= .22f) return FaceExpression.Pain;
            if (InCombat(pawn, tick)) return FaceExpression.Combat;
            if (socialUntil > tick) return social;
            string job = pawn.CurJobDef?.defName;
            bool context = SubtleExpressions.ContextWindow(pawn, tick);
            if (job == "Lovin") return context ? FaceExpression.Love : FaceExpression.Neutral;
            if (job == "Meditate" || job == "Pray") return context ? FaceExpression.Silent : FaceExpression.Neutral;
            if (context && RecentRejection(pawn, 900)) return FaceExpression.Embarrassed;
            var memories = pawn.needs?.mood?.thoughts?.memories?.Memories;
            if (memories != null)
                foreach (Thought_Memory memory in memories)
                    if (memory.def.defName == "GotSomeLovin" && memory.age < 900 && context) return FaceExpression.Love;
            if (context && (job == "VisitGrave" || RecentGrief(pawn))) return FaceExpression.Sad;
            float mood = pawn.needs?.mood?.CurLevel ?? .5f;
            float rest = pawn.needs?.rest?.CurLevel ?? 1f;
            tired = rest < .16f || tired && rest < .22f;
            lowMood = mood <= .28f || lowMood && mood < .32f;
            // A steady mood/rest value supplies a small occasional reaction,
            // not an all-day frown, drooping brow or smile. Hysteresis is kept
            // independently of the visible pulse to avoid threshold chatter.
            if (context && tired) return FaceExpression.Tired;
            if (context && lowMood) return FaceExpression.Sad;
            if (mood >= .7f && pawn.CurJobDef?.joyKind != null && SubtleExpressions.ContextWindow(pawn, tick, 90))
                return FaceExpression.Happy;
            return FaceExpression.Neutral;
        }

        internal static bool InCombat(Pawn pawn, int tick)
        {
            string job = pawn.CurJobDef?.defName;
            // Walking to a hunt and casting a beneficial ability are not combat.
            // Aim/recent hostile attacks below cover the actual hunting shots.
            if (job == "AttackMelee" || job == "AttackStatic" || job == "SocialFight"
                || (job == "UseVerbOnThing" && pawn.CurJob.verbToUse?.verbProps.violent == true))
                return pawn.CurJob.targetA.HasThing && !pawn.CurJob.targetA.Thing.Destroyed;
            LocalTargetInfo aim = pawn.TargetCurrentlyAimingAt;
            if (aim.HasThing && aim.Thing.HostileTo(pawn)) return true;
            return tick >= pawn.LastAttackTargetTick && tick - pawn.LastAttackTargetTick < 180
                && pawn.LastAttackedTarget.HasThing && pawn.LastAttackedTarget.Thing.HostileTo(pawn);
        }

        internal static bool RecentRejection(Pawn pawn, int duration)
        {
            var memories = pawn.needs?.mood?.thoughts?.memories?.Memories;
            if (memories == null) return false;
            foreach (Thought_Memory memory in memories)
                if (memory.age < duration && (memory.def.defName.StartsWith("RebuffedMyRomanceAttempt", StringComparison.Ordinal)
                    || memory.def.defName == "RejectedMyProposal")) return true;
            return false;
        }

        private static bool RecentGrief(Pawn pawn)
        {
            var memories = pawn.needs?.mood?.thoughts?.memories?.Memories;
            if (memories == null) return false;
            foreach (Thought_Memory memory in memories)
                if (memory.age < 2500 && (memory.def.defName == "MyFriendDied" || memory.def.defName == "MyLoverDied"
                    || memory.def.defName == "MyFianceDied" || memory.def.defName == "MyHusbandDied"
                    || memory.def.defName == "BondedAnimalDied")) return true;
            return false;
        }

        // Test previews never run in normal play and are never serialized.
        internal void SetPreview(FaceExpression? expression, bool native = false, int age = 24)
        {
            if (!GenCommandLine.CommandLineArgPassed("twlk-fa-validate")) throw new InvalidOperationException("Expression previews require the isolated validation launch.");
            preview = expression;
            previewAge = Math.Max(0, age);
            NativePreview = native;
            PortraitsCache.SetDirty((Pawn)parent);
        }
    }
}
