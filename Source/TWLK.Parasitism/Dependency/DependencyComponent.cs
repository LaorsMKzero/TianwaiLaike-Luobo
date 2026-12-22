using System;
using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace TWLK.Parasitism
{
    public static class DependencyApi
    {
        public static DependencyComponent Component => Current.Game?.GetComponent<DependencyComponent>();
        public static Pawn GetHost(Pawn pawn) => Component?.Find(pawn)?.host;
        public static Pawn GetDependent(Pawn pawn) => Component?.ForHost(pawn)?.tiantu;
        public static PersonalityOrigin Origin(Pawn pawn) => Component?.Find(pawn)?.origin ?? PersonalityOrigin.Complete;
        public static bool IsHost(Pawn pawn) => Component?.ForHost(pawn)?.Bound == true;
        public static bool IsDecaying(Pawn pawn) => Component?.Find(pawn)?.Decaying == true;
        public static bool TryEstablish(Pawn tiantu, Pawn host) => Component?.Establish(tiantu, host) == true;
        public static bool TrySever(Pawn participant) => Component?.Sever(participant) == true;
    }

    public sealed class DependencyComponent : GameComponent
    {
        private List<DependencyRecord> records = new List<DependencyRecord>();
        private List<HostExperience> hosts = new List<HostExperience>();
        private List<AssemblyOriginRecord> assemblies = new List<AssemblyOriginRecord>();
        private readonly Dictionary<Pawn, DependencyRecord> byTiantu = new Dictionary<Pawn, DependencyRecord>();
        private readonly Dictionary<Pawn, DependencyRecord> byHost = new Dictionary<Pawn, DependencyRecord>();
        private readonly Dictionary<Pawn, HostExperience> experience = new Dictionary<Pawn, HostExperience>();
        private bool initialized;
        private int lastTick = -1;
        public DependencyComponent(Game game) { }
        public static int Now => Verse.Find.TickManager?.TicksGame ?? 0;
        public DependencyRecord Find(Pawn pawn) => pawn != null && byTiantu.TryGetValue(pawn, out var r) ? r : null;
        public DependencyRecord ForHost(Pawn pawn) => pawn != null && byHost.TryGetValue(pawn, out var r) ? r : null;
        public HostExperience Experience(Pawn host, bool create = false)
        {
            if (host == null) return null;
            if (experience.TryGetValue(host, out var e)) return e;
            if (!create) return null;
            e = new HostExperience { pawn = host };
            hosts.Add(e); experience.Add(host, e);
            return e;
        }
        public DependencyRecord Register(Pawn pawn, PersonalityOrigin origin = PersonalityOrigin.Complete)
        {
            if (pawn == null || pawn.Destroyed || !TWLK_TiantuUtility.IsTiantuPawn(pawn)) return null;
            var r = Find(pawn);
            if (r != null)
            {
                if (r.dependentDead && !pawn.Dead)
                {
                    r.dependentDead = false;
                    r.decayThrough = Now;
                    Sync(r);
                }
                return r;
            }
            r = new DependencyRecord { tiantu = pawn, origin = origin };
            records.Add(r); byTiantu.Add(pawn, r);
            Sync(r);
            return r;
        }
        public void AssignOrigin(Pawn pawn, PersonalityOrigin origin)
        {
            var r = Register(pawn, origin);
            if (r == null || r.origin == origin) return;
            // Only the assembly output hook calls this, before the output leaves its holder.
            // Existing colonists are never classified by guessing their appearance or name.
            r.origin = origin;
            Sync(r);
        }
        public bool IsCore(Pawn pawn) => Find(pawn) != null;
        public void RememberAssembly(Thing facility, PersonalityOrigin origin)
        {
            for (int i = 0; i < assemblies.Count; i++)
                if (assemblies[i].facility == facility) { assemblies[i].origin = origin; return; }
            assemblies.Add(new AssemblyOriginRecord { facility = facility, origin = origin });
        }
        public PersonalityOrigin AssemblyOrigin(Thing facility)
        {
            for (int i = 0; i < assemblies.Count; i++)
                if (assemblies[i].facility == facility) return assemblies[i].origin;
            return PersonalityOrigin.Complete;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref records, "TWLK_dependencyRecords", LookMode.Deep);
            Scribe_Collections.Look(ref hosts, "TWLK_dependencyHostExperience", LookMode.Deep);
            Scribe_Collections.Look(ref assemblies, "TWLK_dependencyAssemblyOrigins", LookMode.Deep);
            Scribe_Values.Look(ref lastTick, "TWLK_dependencyLastTick", -1);
            if (Scribe.mode != LoadSaveMode.PostLoadInit) return;
            records = records ?? new List<DependencyRecord>();
            hosts = hosts ?? new List<HostExperience>();
            assemblies = assemblies ?? new List<AssemblyOriginRecord>();
            Rebuild(); initialized = false;
        }
        public override void FinalizeInit()
        {
            base.FinalizeInit();
            if (lastTick < 0 || lastTick > Now || Now - lastTick > DependencyRules.Interval)
                lastTick = Now;
            // Retired support effects must disappear even when a save opens paused.
            // Include former hosts and dead recorded participants, not just current bonds.
            var pawns = new HashSet<Pawn>(PawnsFinder.AllMapsWorldAndTemporary_Alive);
            foreach (var r in records)
            {
                if (r == null) continue;
                pawns.Add(r.tiantu); pawns.Add(r.host); pawns.Add(r.lostHost);
            }
            foreach (var h in hosts) pawns.Add(h?.pawn);
            foreach (Pawn p in pawns) RetireSupport(p);
            // Older death handling could leave a former host's burden on the
            // corpse or resurrected pawn. Keep every currently indexed bond.
            foreach (var h in hosts)
            {
                DataLinkUtility.ClampHostLossMemories(h?.pawn);
                if (h?.pawn != null && ForHost(h.pawn) == null)
                    SetState(h.pawn, "TWLK_Dep_HostState", false, 1f, 1f);
            }
            MigrateLinkOwners();
            // Replace saved pre-design factors before a paused game's first health-page query.
            foreach (var r in records)
            {
                // Older saves have no trustworthy timestamp for the incomplete interval.
                if (r.decayThrough < 0 || r.decayThrough > Now || r.rebindPaused || r.dependentDead)
                    r.decayThrough = Now;
                if (!r.Bound) r.ResetRescue();
                Sync(r);
            }
        }
        private void MigrateLinkOwners()
        {
            var candidates = new Dictionary<Pawn, DependencyRecord>();
            var ambiguous = new HashSet<Pawn>();
            foreach (var r in records)
            {
                Pawn host = r.host ?? r.lostHost;
                if (host == null || r.tiantu == null) continue;
                if (candidates.ContainsKey(host)) ambiguous.Add(host);
                else candidates.Add(host, r);
            }
            foreach (var pair in candidates)
            {
                if (ambiguous.Contains(pair.Key)) continue;
                var link = DataLinkUtility.Get(pair.Key);
                if (link != null && link.linkedTiantu == null) link.linkedTiantu = pair.Value.tiantu;
            }
        }
        private static void RetireSupport(Pawn p)
        {
            if (p == null) return;
            var hediffs = p.health?.hediffSet?.hediffs;
            if (hediffs != null)
                for (int i = hediffs.Count - 1; i >= 0; i--)
                {
                    string name = hediffs[i].def.defName;
                    if (name == "TWLK_Dep_Lucidity" || name == "TWLK_Dep_Overdraw" || name == "TWLK_Dep_Grounded")
                        p.health.RemoveHediff(hediffs[i]);
                }
            var memories = p.needs?.mood?.thoughts?.memories;
            if (memories != null)
                foreach (string name in new[] { "TWLK_Dep_Comforted", "TWLK_Dep_Reciprocity" })
                {
                    ThoughtDef def = DefDatabase<ThoughtDef>.GetNamedSilentFail(name);
                    if (def != null) memories.RemoveMemoriesOfDef(def);
                }
            string job = p.CurJobDef?.defName;
            if (job == "TWLK_Dep_EstablishJob" || job == "TWLK_Dep_ComfortJob" || job == "TWLK_Dep_LucidityJob")
                p.jobs.EndCurrentJob(JobCondition.Incompletable, false);
        }
        private void Rebuild()
        {
            byTiantu.Clear(); byHost.Clear(); experience.Clear();
            var possibleOrphanHosts = new HashSet<Pawn>();
            for (int i = records.Count - 1; i >= 0; i--)
            {
                var r = records[i];
                if (r?.tiantu == null || (r.tiantu.Destroyed && !r.tiantu.Dead) || byTiantu.ContainsKey(r.tiantu))
                {
                    if (r?.host != null) possibleOrphanHosts.Add(r.host);
                    records.RemoveAt(i); continue;
                }
                byTiantu.Add(r.tiantu, r);
                if (r.host != null)
                {
                    if (byHost.ContainsKey(r.host)) r.host = null;
                    else byHost.Add(r.host, r);
                }
                r.decayElapsed = Math.Max(0, r.decayElapsed);
                r.separatedTicks = Math.Max(0, Math.Min(30 * DependencyRules.Day, r.separatedTicks));
                r.affinity = Math.Max(0, Math.Min(1, r.affinity));
            }
            for (int i = hosts.Count - 1; i >= 0; i--)
            {
                var e = hosts[i];
                if (e?.pawn == null || (e.pawn.Destroyed && !e.pawn.Dead) || experience.ContainsKey(e.pawn))
                { hosts.RemoveAt(i); continue; }
                experience.Add(e.pawn, e);
            }
            // A malformed save can resolve the host reference but lose the
            // dependent reference. Reconcile only after all valid host indices
            // are rebuilt so a separate valid bond keeps its own hediff.
            foreach (Pawn orphanHost in possibleOrphanHosts)
            {
                if (orphanHost == null || orphanHost.Destroyed || byHost.ContainsKey(orphanHost)) continue;
                SetState(orphanHost, "TWLK_Dep_HostState", false, 1f, 1f);
                Dirty(orphanHost);
            }
            foreach (var r in records)
                if (r.rebindPaused && !HeldForRebinding(r)) CancelAssemblyRebind(r.tiantu);
        }
        private void Initialize()
        {
            initialized = true;
            // One migration scan per game/load; all steady-state work is over registered records.
            foreach (Pawn p in PawnsFinder.AllMapsWorldAndTemporary_Alive)
                if (TWLK_TiantuUtility.IsTiantuPawn(p)) Register(p);
            for (int i = 0; i < records.Count; i++)
            {
                var r = records[i];
                // Only migrate bonds predating data links; a removed link is never regenerated.
                if (r.Bound && !r.dataLinkInitialized)
                {
                    r.dataLinkInitialized = true;
                    if (!DataLinkUtility.Install(r.host)) NotifyDataLinkLost(r.host);
                    else DataLinkUtility.Get(r.host).linkedTiantu = r.tiantu;
                }
                Sync(r);
            }
        }
        public override void GameComponentTick()
        {
            if (!initialized) Initialize();
            if (Now % 60 == 0)
                for (int i = 0; i < records.Count; i++) DependencyRescue.TryRespond(records[i]);
            if (Now % DependencyRules.Interval != 0) return;
            int delta = lastTick < 0 || Now < lastTick ? 0 : Now - lastTick;
            lastTick = Now;
            TickRecords(delta);
        }
        // Also used by the isolated integration probe; never advances the global game clock.
        public void TickRecords(int delta)
        {
            delta = Math.Max(0, delta);
            for (int i = records.Count - 1; i >= 0; i--)
            {
                var r = records[i];
                Pawn p = r.tiantu;
                if (p == null) { ForgetHost(r); records.RemoveAt(i); continue; }
                if (r.rebindPaused && !HeldForRebinding(r)) CancelAssemblyRebind(p);
                if (p.Dead) { if (!r.dependentDead) DependentDied(r); continue; }
                if (p.Destroyed) { ForgetHost(r); byTiantu.Remove(p); records.RemoveAt(i); continue; }
                if (r.host != null && (r.host.Dead || r.host.Destroyed)) HostDied(r);
                if (r.Bound && r.dataLinkInitialized && !DataLinkUtility.Intact(r.host))
                    NotifyDataLinkLost(r.host);
                int previousSeparation = r.separatedTicks;
                if (!DependencyRules.Apart(r)) r.separatedTicks = 0;
                else if (DependencyRules.AwakeInWorld(p) && DependencyRules.AwakeInWorld(r.host))
                    r.separatedTicks = (int)Math.Min(30L * DependencyRules.Day,
                        (long)r.separatedTicks + Math.Min(delta, Math.Max(0, Now - r.bondedTick)));
                if (DependencyRules.SeparationStage(previousSeparation) != DependencyRules.SeparationStage(r.separatedTicks) ||
                    (previousSeparation == 0) != (r.separatedTicks == 0) ||
                    (previousSeparation < DependencyRules.HostSeparationRecovery && r.separatedTicks >= DependencyRules.HostSeparationRecovery))
                { Dirty(p); Dirty(r.host); }
                bool awake = DependencyRules.AwakeInWorld(p);
                if (!awake)
                {
                    if (r.decayActive) r.decayThrough = Now;
                    // Finish an already expired episode outside the holder's transfer callback.
                    if (r.Decaying && r.Remaining == 0) Ruin(r);
                    continue;
                }
                if (r.Bound)
                {
                    int boundDelta = Math.Min(delta, Math.Max(0, Now - r.bondedTick));
                    if (DependencyRules.AwakeInWorld(r.host))
                    {
                        var e = Experience(r.host, true);
                        e.exposure = Math.Min(60 * DependencyRules.Day, e.exposure + Math.Min(boundDelta, 60 * DependencyRules.Day));
                        if (DependencyRules.Together(p, r.host))
                        {
                            r.sharedTicks = Math.Min(100 * DependencyRules.Day, r.sharedTicks + Math.Min(boundDelta, 100 * DependencyRules.Day));
                            float change = DependencyRules.HasAnotherLover(r.host, p) ? -.06f : .035f;
                            r.affinity = Math.Max(0f, Math.Min(1f, r.affinity + change * boundDelta / DependencyRules.Day));
                        }
                    }
                }
                if (r.Decaying)
                {
                    AdvanceDecay(r);
                    if (r.Remaining == 0) Ruin(r);
                    else if (r.Remaining <= 3 * DependencyRules.Day && r.lastWarning == 0)
                    {
                        r.lastWarning = 1;
                        Letter("TWLK_Dep_Urgent", r.decayWasHostDeath ? "TWLK_Dep_UrgentDeathBody" :
                            "TWLK_Dep_UrgentBody", p, LetterDefOf.ThreatSmall);
                    }
                }
                Sync(r);
            }
            for (int i = assemblies.Count - 1; i >= 0; i--)
                if (assemblies[i].facility == null || assemblies[i].facility.Destroyed) assemblies.RemoveAt(i);
        }
        // Legacy API is intentionally non-operative: new bonds originate in the assembly facility.
        public string Blocked(Pawn p, Pawn host, bool physical = true) => "TWLK_Dep_UseAssemblyMachine";
        public bool Establish(Pawn p, Pawn host) => false;

        private string AssemblyHostEligibility(Pawn host)
        {
            if (host == null || host.Dead || host.Destroyed || host.health?.hediffSet == null)
                return "TWLK_Dep_Invalid";
            if (TWLK_TiantuUtility.IsTiantuPawn(host) || host.RaceProps?.Humanlike != true ||
                host.DevelopmentalStage != DevelopmentalStage.Adult ||
                host.def.GetModExtension<DependencyHostPolicy>()?.allowHost == false)
                return "TWLK_Dep_Unsuitable";
            if (host.health.hediffSet.GetBrain() == null) return "TWLK_Link_NoBrain";
            return null;
        }
        public string AssemblyHostBlockedReason(Pawn host)
        {
            string reason = AssemblyHostEligibility(host);
            if (reason != null) return reason;
            if (ForHost(host) != null) return "TWLK_Dep_Occupied";
            if (DataLinkUtility.Get(host) != null) return "TWLK_Link_RemoveFirst";
            if (Experience(host)?.refusedUntil > Now) return "TWLK_Dep_Recovery";
            return null;
        }
        public bool AssemblyRebindEligible(Pawn pawn)
        {
            var r = Find(pawn);
            return r != null && r.tiantu == pawn && !r.ruined && !r.dependentDead && r.host == null &&
                r.transferReady <= Now && (r.decayDuration == 0 || r.Remaining > 0) &&
                !pawn.Dead && !pawn.Destroyed && pawn.Faction == Faction.OfPlayer && pawn.IsFreeColonist &&
                TWLK_PersonalityCoreLifeUtility.HasPersonalityCore(pawn) &&
                pawn.GetComp<Comp_TWLK_Tiantu>()?.personalityCoreLost != true;
        }
        public bool BeginAssemblyRebind(Pawn pawn)
        {
            var r = Find(pawn);
            SettlePendingDecay(r);
            if (r == null || !AssemblyRebindEligible(pawn) || !HeldForRebinding(r)) return false;
            if (r.rebindPaused) return true;
            r.rebindPaused = true;
            r.rebindPauseStarted = Now;
            try { Sync(r); Dirty(pawn); return true; }
            catch
            {
                r.rebindPaused = false;
                r.rebindPauseStarted = 0;
                throw;
            }
        }
        private static bool HeldForRebinding(DependencyRecord r)
        {
            var chamber = r.tiantu?.ParentHolder as Comp_TWLK_TiantuAssemblyFacility;
            return chamber != null && chamber.IsRebindProject && chamber.Output == r.tiantu &&
                chamber.GetDirectlyHeldThings().Contains(r.tiantu);
        }
        public void CancelAssemblyRebind(Pawn pawn)
        {
            var r = Find(pawn);
            if (r == null || !r.rebindPaused) return;
            // This boundary also covers multiple entries in the same update interval.
            r.decayThrough = Now;
            r.rebindPaused = false;
            r.rebindPauseStarted = 0;
            Sync(r); Dirty(pawn);
        }
        public bool IsAssemblyRebindPaused(Pawn pawn) => Find(pawn)?.rebindPaused == true;

        // Cryptosleep changes ownership before the next regular component tick. Record
        // both boundaries immediately so time spent inside the casket is never charged.
        internal void NotifyPawnSuspended(Pawn pawn)
        {
            var r = Find(pawn);
            if (r?.Decaying != true || pawn.Dead || pawn.Destroyed) return;
            AdvanceDecay(r);
            if (r.Remaining > 0) Sync(r);
        }

        internal void NotifyPawnResumed(Pawn pawn)
        {
            var r = Find(pawn);
            if (r?.decayActive == true) r.decayThrough = Now;
        }
        // The facility owns physical admission, reservations and process timing.
        // Both pawns can still be held inside its persisted owner at this point.
        public bool BindAssembly(Pawn p, Pawn host)
        {
            if (p == null || p.Dead || p.Destroyed || p == host ||
                !TWLK_TiantuUtility.IsTiantuPawn(p) || p.Faction != Faction.OfPlayer ||
                !p.IsFreeColonist || p.IsPrisoner || p.IsSlave ||
                AssemblyHostEligibility(host) != null) return false;
            var r = Find(p);
            SettlePendingDecay(r);
            if (r?.ruined == true || p.GetComp<Comp_TWLK_Tiantu>()?.personalityCoreLost == true ||
                !TWLK_PersonalityCoreLifeUtility.HasPersonalityCore(p)) return false;
            if (r != null && r.decayDuration > 0 && r.Remaining <= 0) return false;
            // A retained output may revisit completion after a save or a blocked exit.
            // Do not refresh recovery, memories, affinity or paralysis on that path.
            if (r?.host == host && ForHost(host) == r)
                return !r.dataLinkInitialized || DataLinkUtility.Intact(host);
            if (r != null && r.transferReady > Now) return false;
            if (r?.Bound == true || ForHost(host) != null || Experience(host)?.refusedUntil > Now) return false;
            if (DataLinkUtility.Get(host) != null) return false;
            HediffDef paralysis = DefDatabase<HediffDef>.GetNamedSilentFail("TWLK_Dep_BindingParalysis");
            if (paralysis == null) return false;
            Hediff existingRecovery = host.health.hediffSet.GetFirstHediffOfDef(paralysis);
            Hediff recovery = existingRecovery ?? HediffMaker.MakeHediff(paralysis, host);
            if (existingRecovery == null && host.health.WouldDieAfterAddingHediff(recovery)) return false;
            r = r ?? Register(p);
            if (r == null) return false;
            if (r.host != null)
            {
                if (!r.host.Dead && !r.host.Destroyed) return false;
                HostDied(r);
            }
            Hediff_DataLink installed = null;
            bool committed = false;
            try
            {
                if (!DataLinkUtility.Install(host)) return false;
                installed = DataLinkUtility.Get(host);
                installed.linkedTiantu = p;
                if (existingRecovery == null) host.health.AddHediff(recovery);
                var duration = recovery?.TryGetComp<HediffComp_Disappears>();
                if (duration != null) duration.ticksToDisappear = 2 * DependencyRules.Day;
                if (host.Dead || host.Destroyed) return false;
                byHost.Add(host, r); r.host = host;
                r.dataLinkInitialized = true;
                committed = true;
            }
            finally
            {
                if (!committed)
                {
                    DataLinkUtility.RollbackInstallation(host, installed);
                    if (existingRecovery == null && host.health.hediffSet.hediffs.Contains(recovery))
                        host.health.RemoveHediff(recovery);
                }
            }
            bool rescued = r.origin == PersonalityOrigin.MassProduced && r.decayActive;
            bool lastDays = rescued && r.decayWasHostDeath && InLastRescueDays(r);
            r.ResetRescue();
            r.bondedTick = Now; r.sharedTicks = 0; r.separatedTicks = 0; r.affinity = .15f;
            r.decayActive = false; r.decayWasHostDeath = false; r.lastWarning = 0; r.lostHost = null;
            r.rebindPaused = false; r.rebindPauseStarted = 0;
            r.transferReady = Now + DependencyRules.Day;
            if (rescued) ApplyRescueThoughts(r, host, lastDays);
            Experience(host, true);
            r.Remember(rescued ? "Rescued" : "Established", host, Now);
            Sync(r); Dirty(p); Dirty(host);
            return true;
        }
        private static bool InLastRescueDays(DependencyRecord r) =>
            r.Remaining > 0 && r.Remaining <= 3 * DependencyRules.Day;
        internal bool CheckRebindDeadline(Pawn pawn)
        {
            var r = Find(pawn);
            SettlePendingDecay(r);
            return AssemblyRebindEligible(pawn);
        }
        private void SettlePendingDecay(DependencyRecord r)
        {
            if (r?.Decaying != true || !DependencyRules.AwakeInWorld(r.tiantu)) return;
            AdvanceDecay(r);
            if (r.Remaining == 0) Ruin(r);
        }
        private static int PendingDecay(DependencyRecord r, int now) =>
            r.decayThrough < 0 ? 0 : Math.Max(0, now - Math.Max(r.decayThrough, r.decayStarted));

        private static void AdvanceDecay(DependencyRecord r)
        {
            int now = Now;
            int effective = PendingDecay(r, now);
            r.decayThrough = now;
            int protectedTicks = Math.Min(effective, r.stabilizationRemaining);
            r.stabilizationRemaining -= protectedTicks;
            r.decayElapsed = (int)Math.Min(r.decayDuration, (long)r.decayElapsed + effective - protectedTicks);
        }
        private void StartDecay(DependencyRecord r, bool hostDied)
        {
            if (r.origin != PersonalityOrigin.MassProduced || r.ruined) return;
            if (r.decayDuration <= 0)
                r.decayDuration = Rand.RangeInclusive(DependencyRules.MinimumDecay, DependencyRules.MaximumDecay);
            r.decayActive = true; r.decayWasHostDeath = hostDied;
            r.decayStarted = r.decayThrough = Now; r.lastWarning = 0;
            Letter("TWLK_Dep_Decay", hostDied ? "TWLK_Dep_DecayDeathBody" :
                "TWLK_Dep_DecayBody", r.tiantu, LetterDefOf.ThreatSmall);
        }
        public bool CanStabilize(Pawn pawn)
        {
            var r = Find(pawn);
            if (r?.Decaying != true || !DependencyRules.AwakeInWorld(pawn) ||
                r.stabilizationsUsed >= 3 || !TWLK_PersonalityCoreLifeUtility.HasPersonalityCore(pawn)) return false;
            // Availability checks run while opening the medical bill. They must be
            // observational: only actual completion settles the pending interval.
            int pending = PendingDecay(r, Now);
            return pending >= r.stabilizationRemaining && pending - r.stabilizationRemaining < r.Remaining;
        }
        public bool Stabilize(Pawn pawn, Pawn doctor)
        {
            if (doctor == null || doctor == pawn || doctor.Dead || doctor.Destroyed || pawn == null) return false;
            var r = Find(pawn);
            SettlePendingDecay(r);
            if (!CanStabilize(pawn)) return false;
            r.stabilizationRemaining = (3 - r.stabilizationsUsed) * DependencyRules.Day;
            r.stabilizationsUsed++;
            r.Remember("CoreStabilized", doctor, Now);
            Sync(r); Dirty(pawn);
            return true;
        }
        private static void ApplyRescueThoughts(DependencyRecord r, Pawn other, bool lastDays)
        {
            if (!lastDays) return;
            r.recoveryUntil = Now + 3 * DependencyRules.Day;
            Memory(r.tiantu, "TWLK_Dep_Saved", other);
        }
        // Called only after the corpse extraction operation successfully removes this exact implant.
        public bool NotifyDataLinkRemoved(Pawn host, Hediff_DataLink link)
        {
            if (host == null || !host.Dead || link?.linkedTiantu == null || link.pawn != host ||
                host.health?.hediffSet?.hediffs.Contains(link) != false) return false;
            var r = Find(link.linkedTiantu);
            SettlePendingDecay(r);
            if (r == null || r.host != null || r.lostHost != host ||
                r.origin != PersonalityOrigin.MassProduced || !r.decayActive || !r.decayWasHostDeath || r.Remaining <= 0 ||
                r.ruined || r.dependentDead || r.tiantu.Dead || r.tiantu.Destroyed ||
                r.tiantu.GetComp<Comp_TWLK_Tiantu>()?.personalityCoreLost == true ||
                !TWLK_PersonalityCoreLifeUtility.HasPersonalityCore(r.tiantu)) return false;
            bool lastDays = InLastRescueDays(r);
            r.decayActive = false; r.decayWasHostDeath = false; r.lastWarning = 0;
            r.lostHost = null;
            r.ResetRescue();
            ApplyRescueThoughts(r, host, lastDays);
            r.Remember("LinkRemovedRescue", host, Now);
            Sync(r); Dirty(r.tiantu);
            return true;
        }
        public bool Sever(Pawn participant)
        {
            // Active separation is a removal operation, never a button or legacy API action.
            return false;
        }
        public void NotifyDataLinkLost(Pawn host)
        {
            var r = ForHost(host);
            if (r == null || r.host != host) return;
            if (host.Dead || host.Destroyed) { HostDied(r); return; }
            Pawn tiantu = r.tiantu;
            int hostOpinion = host.relations?.OpinionOf(tiantu) ?? 0;
            int tiantuOpinion = tiantu?.relations?.OpinionOf(host) ?? 0;
            ForgetHost(r);
            r.transferReady = Now + DependencyRules.Day;
            r.Remember("LinkLost", host, Now);
            DataLinkUtility.LossMemory(host, tiantu, hostOpinion, isHost: true);
            DataLinkUtility.LossMemory(tiantu, host, tiantuOpinion);
            DataLinkUtility.Paralyze(tiantu);
            r.lostHost = null;
            StartDecay(r, false);
            Sync(r); Dirty(tiantu); Dirty(host);
        }
        private void Release(DependencyRecord r, bool memories)
        {
            Pawn old = r.host;
            ForgetHost(r);
            if (!memories || old == null) return;
            Memory(r.tiantu, r.origin == PersonalityOrigin.Complete ? "TWLK_Dep_Severed" : "TWLK_Dep_Abandoned", old);
            Memory(old, "TWLK_Dep_Relief", r.tiantu);
        }
        private void ForgetHost(DependencyRecord r)
        {
            if (r.host == null) return;
            Pawn old = r.host;
            r.ResetRescue();
            byHost.Remove(old); r.host = null; r.separatedTicks = 0;
            SetState(old, "TWLK_Dep_HostState", false, 1f, 1f);
            Dirty(old);
            // Leave a destroyed implant in place until its removal operation.
            if (old.Dead || r.dependentDead || r.tiantu == null || r.tiantu.Dead || r.tiantu.Destroyed)
            {
                var abandoned = DataLinkUtility.Get(old);
                if (abandoned != null && !abandoned.Broken) abandoned.Absorb(abandoned.Durability);
            }
        }
        public void NotifyDeath(Pawn pawn)
        {
            var asHost = ForHost(pawn); if (asHost != null) HostDied(asHost);
            var asDependent = Find(pawn); if (asDependent != null) DependentDied(asDependent);
        }
        private void HostDied(DependencyRecord r)
        {
            Pawn dead = r.host;
            if (dead == null) return;
            ForgetHost(r);
            r.lostHost = dead;
            r.transferReady = 0;
            r.rebindPaused = false; r.rebindPauseStarted = 0;
            r.Remember("HostDied", dead, Now);
            DeathMemory(r.tiantu, dead, "TWLK_Dep_HostLost");
            StartDecay(r, true);
            Sync(r); Dirty(r.tiantu);
        }
        private void DependentDied(DependencyRecord r)
        {
            if (r == null || r.dependentDead) return;
            CancelAssemblyRebind(r.tiantu);
            Pawn old = r.host;
            if (old != null)
            {
                ForgetHost(r);
                DeathMemory(old, r.tiantu, "TWLK_Dep_DependantLost");
                r.Remember("DependentDied", old, Now); Dirty(old);
            }
            // Keep core origin on the Pawn's record while it is dead so a later
            // successful resurrection cannot register it as a complete core.
            r.dependentDead = true;
        }
        private void Ruin(DependencyRecord r)
        {
            if (r.ruined) return;
            r.ruined = true; r.Remember("CoreRuined", r.lostHost, Now);
            SetState(r.tiantu, "TWLK_Dep_CoreRuin", true, 1, 1);
            // Reuse the main mod's permanent core-loss boundary, including resurrection guards.
            var comp = r.tiantu.GetComp<Comp_TWLK_Tiantu>();
            if (comp != null) comp.personalityCoreLost = true;
            if (!r.tiantu.Dead && !r.tiantu.Destroyed) r.tiantu.Kill(null);
        }
        // Preserve signatures for old callers; both support actions are retired.
        public bool Comfort(Pawn host) => false;
        public bool Lucidity(Pawn tiantu) => false;
        public bool CanSupport(DependencyRecord r) => false;
        public void Sync(DependencyRecord r)
        {
            if (r?.tiantu == null || r.tiantu.Destroyed || r.tiantu.Dead) return;
            bool incomplete = r.origin == PersonalityOrigin.MassProduced;
            bool active = r.Bound || incomplete;
            float consciousness = incomplete && r.decayActive
                ? DependencyRules.ErodedConsciousness(r.decayElapsed, r.decayDuration) : 1f;
            float other = incomplete ? (r.Bound ? 1f : DependencyRules.IncompleteOther) :
                (r.Bound ? DependencyRules.CompleteOther : 1f);
            if (r.Decaying) consciousness = DependencyRules.ErodedConsciousness(r.decayElapsed, r.decayDuration);
            float separation = DependencyRules.Apart(r) ? DependencyRules.SeparationFactor(r.separatedTicks) : 1f;
            other *= separation;
            SetState(r.tiantu, "TWLK_Dep_SelfState", active, consciousness, other);
            if (r.Bound)
            {
                float burden = DependencyRules.HostBurdenRemaining(r);
                SetState(r.host, "TWLK_Dep_HostState", true,
                    1f - (1f - DependencyRules.HostConsciousness) * burden,
                    1f - (1f - DependencyRules.HostOther) * burden);
            }
        }
        internal static void SetState(Pawn p, string name, bool active, float consciousness, float other)
        {
            if (p?.health?.hediffSet == null || (p.Destroyed && active)) return;
            HediffDef def = DefDatabase<HediffDef>.GetNamedSilentFail(name);
            if (def == null) return;
            Hediff existing = p.health.hediffSet.GetFirstHediffOfDef(def);
            if (!active) { if (existing != null) p.health.RemoveHediff(existing); return; }
            if (existing == null) existing = p.health.AddHediff(def);
            if (existing is Hediff_Dependency state) state.SetFactors(consciousness, other);
        }
        private static void DeathMemory(Pawn survivor, Pawn deceased, string grief)
        {
            if (survivor == null || survivor.Dead || survivor.Destroyed || deceased == null) return;
            int opinion = survivor.relations?.OpinionOf(deceased) ?? 0;
            if (DependencyRules.Lovers(survivor, deceased) || opinion > 0)
                Memory(survivor, grief, deceased);
            else if (opinion < 0)
                Memory(survivor, "TWLK_Dep_Relief", deceased);
        }
        internal static void Memory(Pawn p, string defName, Pawn other)
        {
            var memories = p?.needs?.mood?.thoughts?.memories;
            ThoughtDef def = DefDatabase<ThoughtDef>.GetNamedSilentFail(defName);
            if (memories != null && def != null) memories.TryGainMemory(def, other);
        }
        internal static void Dirty(Pawn p) => p?.needs?.mood?.thoughts?.situational?.Notify_SituationalThoughtsDirty();
        private static void Letter(string title, string body, Pawn p, LetterDef def)
        {
            if (p?.Faction != Faction.OfPlayer) return;
            Verse.Find.LetterStack.ReceiveLetter(title.Translate(), body.Translate(p.LabelShortCap), def, p);
        }
    }
}
