using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace TWLK.Parasitism
{
    public enum PersonalityOrigin { Complete, MassProduced }
    public enum DependencyAction { Establish, Comfort, Lucidity }

    // All time is simulation time. Never sample a deadline from a getter or on load.
    public static class DependencyRules
    {
        public const int Day = 60000;
        public const int Interval = 250;
        public const int MinimumDecay = 15 * Day;
        public const int MaximumDecay = 30 * Day;
        // Legacy constants remain API-compatible; dependency itself no longer alters consciousness.
        public const float CompleteConsciousness = 1f;
        public const float CompleteOther = 1.10f;
        public const float IncompleteConsciousness = 1f;
        public const float IncompleteOther = .65f;
        public const float HostConsciousness = 1f;
        // Native consciousness: (pain - .10) / .90 * .40 = .02 at .145 pain.
        public const float HostPain = .145f;
        public const float HostOther = .93f;
        public const int HostSeparationRecovery = 3 * Day;
        public const int HostAffectionOpinion = 50;
        public const int HostDislikeOpinion = -20;

        public static int SeparationStage(int ticks)
        {
            if (ticks >= 30 * Day) return 3;
            if (ticks >= 7 * Day) return 2;
            if (ticks >= 3 * Day) return 1;
            return ticks >= Day ? 0 : -1;
        }
        public static float SeparationFactor(int ticks)
        {
            switch (SeparationStage(ticks))
            {
                case 0: return .97f;
                case 1: return .95f;
                case 2: return .80f;
                case 3: return .50f;
                default: return 1f;
            }
        }
        public static bool Apart(DependencyRecord r) => r?.Bound == true && !Together(r.tiantu, r.host);
        public static float HostBurdenRemaining(DependencyRecord r) => Apart(r)
            ? Math.Max(0f, 1f - r.separatedTicks / (float)HostSeparationRecovery) : 1f;
        public static bool HostMissesTiantu(DependencyRecord r) => r?.Bound == true &&
            (Lovers(r.host, r.tiantu) || (r.host.relations?.OpinionOf(r.tiantu) ?? 0) >= HostAffectionOpinion);
        public static bool HostRelieved(DependencyRecord r) => r?.Bound == true && !HostMissesTiantu(r) &&
            (r.host.relations?.OpinionOf(r.tiantu) ?? 0) <= HostDislikeOpinion;

        public static int AdaptationStage(int exposure)
        {
            if (exposure >= 20 * Day) return 4;
            if (exposure >= 10 * Day) return 3;
            if (exposure >= 5 * Day) return 2;
            return exposure >= 2 * Day ? 1 : 0;
        }
        // The eligibility check is also used by support jobs. A bond may remain
        // recorded when a pawn changes status, but support must never grant its
        // effects to a prisoner, slave, enemy or otherwise uncontrolled pawn.
        public static bool EligibleSupportParticipant(Pawn pawn) => pawn != null &&
            !pawn.Dead && !pawn.Destroyed && pawn.Faction == Faction.OfPlayer &&
            pawn.IsColonistPlayerControlled && !pawn.IsPrisoner && !pawn.IsSlave;
        public static int DecayDelta(int delta, int now, int started, int elapsed) =>
            Math.Min(Math.Max(0, delta), Math.Max(0, now - started - elapsed));
        public static float ErodedConsciousness(int elapsed, int duration)
        {
            if (duration <= 0) return IncompleteConsciousness;
            if (elapsed >= duration) return .10f;
            // Daily discrete steps, including the last partial day, are deterministic.
            int days = Math.Max(0, elapsed) / Day;
            float progress = Math.Min(1f, days * (float)Day / duration);
            return Math.Max(.10f, 1f - .90f * progress);
        }
        public static bool Love(PawnRelationDef def) => def == PawnRelationDefOf.Lover ||
            def == PawnRelationDefOf.Fiance || def == PawnRelationDefOf.Spouse;
        public static bool Lovers(Pawn a, Pawn b)
        {
            if (a?.relations == null || b == null) return false;
            var relations = a.relations.DirectRelations;
            for (int i = 0; i < relations.Count; i++)
                if (relations[i].otherPawn == b && Love(relations[i].def)) return true;
            return false;
        }
        public static bool HasAnotherLover(Pawn host, Pawn tiantu)
        {
            var relations = host?.relations?.DirectRelations;
            if (relations == null) return false;
            for (int i = 0; i < relations.Count; i++)
                if (Love(relations[i].def) && relations[i].otherPawn != tiantu &&
                    relations[i].otherPawn != null && !relations[i].otherPawn.Dead) return true;
            return false;
        }
        public static bool AwakeInWorld(Pawn p) => p != null && !p.Dead && !p.Destroyed &&
            !p.Suspended && !p.InCryptosleep;
        public static bool Together(Pawn a, Pawn b)
        {
            if (a == null || b == null) return false;
            if (a.MapHeld != null) return a.MapHeld == b.MapHeld;
            var caravan = RimWorld.Planet.CaravanUtility.GetCaravan(a);
            return caravan != null && caravan == RimWorld.Planet.CaravanUtility.GetCaravan(b);
        }
    }

    public sealed class DependencyEvent : IExposable
    {
        public string kind, otherName;
        public int tick;
        public void ExposeData()
        {
            Scribe_Values.Look(ref kind, "kind");
            Scribe_Values.Look(ref otherName, "otherName");
            Scribe_Values.Look(ref tick, "tick");
        }
    }

    public sealed class DependencyRecord : IExposable
    {
        public Pawn tiantu, host, lostHost;
        public PersonalityOrigin origin;
        public int bondedTick, sharedTicks, decayStarted, decayElapsed, decayDuration, nextComfort, nextLucidity;
        public int transferReady, recoveryUntil, lastWarning, separatedTicks;
        public int rebindPauseStarted;
        // Lifetime budget and its current episode are separate. Rescue never refunds elapsed time.
        public int decayBudgetVersion = 1, stabilizationRemaining, stabilizationsUsed;
        public bool decayActive, decayWasHostDeath;
        public bool ruined, dependentDead;
        public bool rebindPaused;
        public bool dataLinkInitialized, autoRescue;
        public Thing rescueThreat;
        public int rescueAlarmUntil;
        [Unsaved] public int rescueJobId = -1, rescueJobUntil;
        // Retained for binaries compiled against the original record layout.
        [Unsaved] public int decayPreSettled;
        // Absolute game tick through which this episode has been accounted for.
        public int decayThrough = -1;
        public void ResetRescue()
        {
            autoRescue = false;
            rescueThreat = null;
            rescueAlarmUntil = rescueJobUntil = 0;
            rescueJobId = -1;
        }
        public float affinity;
        public List<DependencyEvent> history = new List<DependencyEvent>();
        public bool Bound => host != null && !host.Dead && !host.Destroyed;
        public bool Decaying => !ruined && !rebindPaused && decayActive &&
            origin == PersonalityOrigin.MassProduced && decayDuration > 0;
        public int Remaining => Math.Max(0, decayDuration - decayElapsed);
        public void Remember(string kind, Pawn other, int now)
        {
            if (history.Count == 8) history.RemoveAt(0);
            history.Add(new DependencyEvent { kind = kind, otherName = other?.LabelShort, tick = now });
        }
        public void ExposeData()
        {
            Scribe_References.Look(ref tiantu, "tiantu", true);
            Scribe_References.Look(ref host, "host");
            Scribe_References.Look(ref lostHost, "lostHost", true);
            Scribe_Values.Look(ref origin, "origin");
            Scribe_Values.Look(ref bondedTick, "bondedTick");
            Scribe_Values.Look(ref sharedTicks, "sharedTicks");
            Scribe_Values.Look(ref separatedTicks, "separatedTicks");
            Scribe_Values.Look(ref decayStarted, "decayStarted");
            Scribe_Values.Look(ref decayThrough, "decayThrough", -1);
            Scribe_Values.Look(ref decayElapsed, "decayElapsed");
            Scribe_Values.Look(ref decayDuration, "decayDuration");
            Scribe_Values.Look(ref decayBudgetVersion, "decayBudgetVersion");
            Scribe_Values.Look(ref decayActive, "decayActive");
            Scribe_Values.Look(ref decayWasHostDeath, "decayWasHostDeath");
            Scribe_Values.Look(ref stabilizationRemaining, "stabilizationRemaining");
            Scribe_Values.Look(ref stabilizationsUsed, "stabilizationsUsed");
            Scribe_Values.Look(ref rebindPaused, "rebindPaused");
            Scribe_Values.Look(ref rebindPauseStarted, "rebindPauseStarted");
            Scribe_Values.Look(ref nextComfort, "nextComfort");
            Scribe_Values.Look(ref nextLucidity, "nextLucidity");
            Scribe_Values.Look(ref transferReady, "transferReady");
            Scribe_Values.Look(ref recoveryUntil, "recoveryUntil");
            Scribe_Values.Look(ref lastWarning, "lastWarning");
            Scribe_Values.Look(ref ruined, "ruined");
            Scribe_Values.Look(ref dependentDead, "dependentDead");
            Scribe_Values.Look(ref dataLinkInitialized, "dataLinkInitialized");
            Scribe_Values.Look(ref autoRescue, "autoRescue");
            Scribe_References.Look(ref rescueThreat, "rescueThreat");
            Scribe_Values.Look(ref rescueAlarmUntil, "rescueAlarmUntil");
            Scribe_Values.Look(ref affinity, "affinity");
            Scribe_Collections.Look(ref history, "history", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (history == null) history = new List<DependencyEvent>();
                // Older saves retain only an active episode. Already cleared old budgets
                // cannot be reconstructed, so do not invent elapsed time or a random roll.
                if (decayBudgetVersion == 0)
                {
                    decayActive = decayDuration > 0 && !Bound;
                    decayWasHostDeath = decayActive && lostHost != null;
                    decayBudgetVersion = 1;
                }
                stabilizationRemaining = Math.Max(0, stabilizationRemaining);
                stabilizationsUsed = Math.Max(0, Math.Min(3, stabilizationsUsed));
            }
        }
    }

    public sealed class HostExperience : IExposable
    {
        public Pawn pawn;
        public int exposure, refusedUntil;
        public void ExposeData()
        {
            Scribe_References.Look(ref pawn, "pawn", true);
            Scribe_Values.Look(ref exposure, "exposure");
            Scribe_Values.Look(ref refusedUntil, "refusedUntil");
        }
    }

    public sealed class AssemblyOriginRecord : IExposable
    {
        public Thing facility;
        public PersonalityOrigin origin;
        public void ExposeData()
        {
            Scribe_References.Look(ref facility, "facility");
            Scribe_Values.Look(ref origin, "origin");
        }
    }

    // Optional alien-race integration, without a hard dependency on another mod.
    public sealed class DependencyHostPolicy : DefModExtension
    {
        public bool allowHost = true;
    }
}
