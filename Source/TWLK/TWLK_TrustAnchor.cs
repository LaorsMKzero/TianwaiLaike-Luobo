using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace TWLK
{
    public static class TWLK_TrustAnchorUtility
    {
        internal static TWLK_TrustAnchorComponent Component => Current.Game?.GetComponent<TWLK_TrustAnchorComponent>();
        /// <summary>Read-only anchor query for MH03 and other mods. Returns null until the
        /// component has run its first reconciliation scan (first GameComponentTick after
        /// a new game or load) and returns null when the pawn has no anchor. Callers must
        /// tolerate null; this is not an error state.</summary>
        public static Pawn GetAnchor(Pawn pawn) => Component?.GetAnchor(pawn);
        public static bool IsSeparationSuppressed(Pawn pawn) => pawn != null &&
            (pawn.InCryptosleep || pawn.Suspended || IsCarried(pawn));
        internal static bool IsCarried(Pawn pawn)
        {
            for (IThingHolder holder = pawn?.ParentHolder; holder != null; holder = holder.ParentHolder)
                if (holder is Pawn_CarryTracker) return true;
            return false;
        }
        public static bool IsAccompanied(Pawn pawn)
        {
            Pawn anchor = GetAnchor(pawn);
            Map map = pawn?.MapHeld;
            return anchor != null && !anchor.Dead && !anchor.Destroyed && map != null &&
                !IsCarried(anchor) && map == anchor.MapHeld;
        }
        public static bool IsSeparated(Pawn pawn) => pawn != null && !pawn.Dead &&
            GetAnchor(pawn) != null && !IsSeparationSuppressed(pawn) && !IsAccompanied(pawn);
        internal static bool IsLove(PawnRelationDef def) => def == PawnRelationDefOf.Lover ||
            def == PawnRelationDefOf.Fiance || def == PawnRelationDefOf.Spouse;
        internal static bool IsFormerLove(PawnRelationDef def) => def == PawnRelationDefOf.ExLover ||
            def == PawnRelationDefOf.ExSpouse;
    }

    public class TWLK_TrustAnchorRecord : IExposable
    {
        public Pawn pawn;
        public Pawn anchor;
        public bool initialized;
        // This is the last confirmed relationship set, not a list of replacement hosts.
        public List<Pawn> knownPartners = new List<Pawn>();
        public Pawn lossSource;
        public string lossKind;
        public int lossTick;
        public int lossSerial;
        public bool lossPending;
        public bool clearPending;
        public void ExposeData()
        {
            Scribe_References.Look(ref pawn, "pawn");
            Scribe_References.Look(ref anchor, "anchor", true);
            Scribe_Values.Look(ref initialized, "initialized");
            Scribe_Collections.Look(ref knownPartners, "knownPartners", LookMode.Reference);
            Scribe_References.Look(ref lossSource, "lossSource", true);
            Scribe_Values.Look(ref lossKind, "lossKind");
            Scribe_Values.Look(ref lossTick, "lossTick");
            Scribe_Values.Look(ref lossSerial, "lossSerial");
            Scribe_Values.Look(ref lossPending, "lossPending");
            Scribe_Values.Look(ref clearPending, "clearPending");
        }
    }

    public class TWLK_TrustAnchorPendingRemoval : IExposable
    {
        public Pawn pawn;
        public Pawn otherPawn;
        public int tick;
        public void ExposeData()
        {
            Scribe_References.Look(ref pawn, "pawn");
            Scribe_References.Look(ref otherPawn, "otherPawn", true);
            Scribe_Values.Look(ref tick, "tick");
        }
    }

    public class TWLK_TrustAnchorComponent : GameComponent
    {
        private List<TWLK_TrustAnchorRecord> records = new List<TWLK_TrustAnchorRecord>();
        private List<TWLK_TrustAnchorPendingRemoval> pending = new List<TWLK_TrustAnchorPendingRemoval>();
        private bool scanPending = true;
        public TWLK_TrustAnchorComponent(Game game) { }
        private static int Now => Find.TickManager?.TicksGame ?? 0;
        public Pawn GetAnchor(Pawn pawn) => records?.FirstOrDefault(r => r?.pawn == pawn)?.anchor;
        private static bool Eligible(Pawn pawn) => TWLK_TiantuUtility.IsTiantuPawn(pawn) &&
            !pawn.Dead && pawn.relations != null;
        private static bool HasLove(Pawn pawn, Pawn other) => pawn?.relations?.DirectRelations.Any(r =>
            r != null && r.otherPawn == other && TWLK_TrustAnchorUtility.IsLove(r.def)) == true;
        private static List<Pawn> Partners(Pawn pawn, Pawn currentDeath = null) => pawn.relations.DirectRelations
            .Where(r => r != null && TWLK_TrustAnchorUtility.IsLove(r.def) && r.otherPawn != null &&
                !r.otherPawn.Destroyed && (!r.otherPawn.Dead || r.otherPawn == currentDeath))
            .OrderByDescending(r => r.def == PawnRelationDefOf.Spouse ? 2 : r.def == PawnRelationDefOf.Fiance ? 1 : 0)
            .ThenBy(r => r.otherPawn.thingIDNumber).Select(r => r.otherPawn).Distinct().ToList();
        private TWLK_TrustAnchorRecord Record(Pawn pawn)
        {
            TWLK_TrustAnchorRecord record = records.FirstOrDefault(r => r?.pawn == pawn);
            if (record == null) { record = new TWLK_TrustAnchorRecord { pawn = pawn }; records.Add(record); }
            if (record.knownPartners == null) record.knownPartners = new List<Pawn>();
            return record;
        }
        private void Initialize(TWLK_TrustAnchorRecord record, Pawn currentDeath = null)
        {
            if (record.initialized)
            {
                // Also fill the relationship snapshot for older records which predate v2.
                foreach (Pawn partner in Partners(record.pawn))
                    if (!record.knownPartners.Contains(partner)) record.knownPartners.Add(partner);
                return;
            }
            List<Pawn> partners = Partners(record.pawn, currentDeath);
            record.knownPartners = partners;
            record.anchor = partners.FirstOrDefault();
            record.initialized = true;
            // An old relationship is not evidence of when an old penalty arose.
            // Initial migration never clears memories or invents historical loss events.
        }
        public override void ExposeData()
        {
            Scribe_Collections.Look(ref records, "TWLK_trustAnchorRecords", LookMode.Deep);
            // Deep records avoid mixed Reference/Value dictionary work-list lifetime issues.
            Scribe_Collections.Look(ref pending, "TWLK_trustAnchorPendingV2", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                records = records?.Where(r => r?.pawn != null).ToList() ?? new List<TWLK_TrustAnchorRecord>();
                foreach (TWLK_TrustAnchorRecord record in records)
                    record.knownPartners = record.knownPartners?.Where(p => p != null).Distinct().ToList() ?? new List<Pawn>();
                pending = pending?.Where(p => p?.pawn != null && p.otherPawn != null).ToList() ?? new List<TWLK_TrustAnchorPendingRemoval>();
                scanPending = true;
            }
        }
        public override void GameComponentTick()
        {
            if (scanPending)
            {
                scanPending = false;
                foreach (Pawn pawn in PawnsFinder.AllMapsWorldAndTemporary_AliveOrDead.Distinct().ToList()) Reconcile(pawn);
            }
            foreach (TWLK_TrustAnchorPendingRemoval removal in pending.Where(p => p.tick < Now).ToList())
            {
                pending.Remove(removal);
                if (!Eligible(removal.pawn)) continue;
                TWLK_TrustAnchorRecord record = Record(removal.pawn);
                if (!HasLove(removal.pawn, removal.otherPawn))
                {
                    record.knownPartners.Remove(removal.otherPawn);
                    if (record.anchor == removal.otherPawn)
                        Lose(record, removal.otherPawn, removal.otherPawn.Dead ? "TWLK_TrustAnchorDead" : "TWLK_TrustAnchorBreakup", removal.tick);
                }
                Reconcile(removal.pawn);
            }
            // Retry deferred work even off-map, without recreating an already applied event.
            foreach (TWLK_TrustAnchorRecord record in records.ToList())
                if (record.lossPending || record.clearPending || Now % 250 == 0) Reconcile(record.pawn);
        }
        internal void PrepareRelationshipChange(Pawn pawn)
        {
            if (Scribe.mode != LoadSaveMode.Inactive || !Eligible(pawn)) return;
            Initialize(Record(pawn));
        }
        // Retained for the v2/v3 check harnesses and any package that used the old
        // internal helper. It is no longer used by the AddDirectRelation postfix.
        internal bool IsKnownPartner(Pawn pawn, Pawn other)
        {
            if (Scribe.mode != LoadSaveMode.Inactive || !Eligible(pawn)) return true;
            PrepareRelationshipChange(pawn);
            return Record(pawn).knownPartners.Contains(other) || HasLove(pawn, other);
        }
        // v4 / C1(P2): the relationship-add postfix must not depend on prefix-captured
        // __state. A higher-priority third-party prefix can commit a real Lover/Fiance/
        // Spouse relation and return false; Harmony then skips our prefix but still runs
        // our postfix. Rebuild the pre-event "known partners" snapshot here, excluding
        // the partner that was just committed by AddDirectRelation. An existing second
        // partner stays "known" and can never replace a living anchor.
        internal bool PrepareAddedPartner(Pawn pawn, Pawn other)
        {
            if (Scribe.mode != LoadSaveMode.Inactive || !Eligible(pawn)) return true;
            TWLK_TrustAnchorRecord record = Record(pawn);
            if (!record.initialized)
            {
                record.knownPartners = Partners(pawn).Where(p => p != other).ToList();
                record.anchor = record.knownPartners.FirstOrDefault();
                record.initialized = true;
            }
            return record.knownPartners.Contains(other);
        }
        internal void RelationshipAdded(Pawn pawn, Pawn other, bool wasKnown)
        {
            if (Scribe.mode != LoadSaveMode.Inactive || !Eligible(pawn) || other == null ||
                other.Dead || other.Destroyed || !HasLove(pawn, other)) return;
            TWLK_TrustAnchorRecord record = Record(pawn);
            Initialize(record);
            if (!record.knownPartners.Contains(other)) record.knownPartners.Add(other);
            // Never substitute another partner while the original anchor still survives.
            // An actual new relationship with a different person can settle a real old
            // breakup immediately, even while its deferred removal still awaits a tick.
            if (!wasKnown && record.anchor != null && record.anchor != other &&
                (record.anchor.Dead || record.anchor.Destroyed || !HasLove(pawn, record.anchor)))
            {
                Pawn old = record.anchor;
                int eventTick = pending.Where(p => p.pawn == pawn && p.otherPawn == old)
                    .Select(p => p.tick).DefaultIfEmpty(Now).Min();
                Lose(record, old, old.Dead ? "TWLK_TrustAnchorDead" : "TWLK_TrustAnchorBreakup", eventTick);
            }
            Reconcile(pawn);
            if (record.anchor == null && !wasKnown)
            {
                record.anchor = other;
                record.lossPending = false;
                record.clearPending = true;
            }
            ProcessMemories(record);
        }
        internal void Queue(Pawn pawn, Pawn other)
        {
            if (Scribe.mode != LoadSaveMode.Inactive || !Eligible(pawn) || other == null) return;
            if (!pending.Any(p => p.pawn == pawn && p.otherPawn == other))
                pending.Add(new TWLK_TrustAnchorPendingRemoval { pawn = pawn, otherPawn = other, tick = Now });
        }
        internal void RelationshipEnded(Pawn pawn, Pawn other)
        {
            if (Scribe.mode != LoadSaveMode.Inactive || !Eligible(pawn) || other == null || HasLove(pawn, other)) return;
            TWLK_TrustAnchorRecord record = Record(pawn);
            Initialize(record);
            record.knownPartners.Remove(other);
            if (record.anchor == other)
            {
                int eventTick = pending.Where(p => p.pawn == pawn && p.otherPawn == other)
                    .Select(p => p.tick).DefaultIfEmpty(Now).Min();
                Lose(record, other, other.Dead ? "TWLK_TrustAnchorDead" : "TWLK_TrustAnchorBreakup", eventTick);
            }
            // ExLover/ExSpouse is explicit evidence of an ended relationship, unlike
            // the temporary Remove Lover/Fiance operation during marriage upgrades.
            pending.RemoveAll(p => p.pawn == pawn && p.otherPawn == other);
            ProcessMemories(record);
        }
        internal void Reconcile(Pawn pawn, bool relationshipAdded = false)
        {
            if (Scribe.mode != LoadSaveMode.Inactive || !Eligible(pawn)) return;
            TWLK_TrustAnchorRecord record = Record(pawn);
            Initialize(record);
            // The compatibility bool no longer grants permission to bind an arbitrary candidate.
            // A post-load scan runs before the removal queue. Keep waiting even if
            // its saved tick is older than Now: only that queue may consume the
            // removal and preserve its original event tick instead of using Now.
            bool waiting = pending.Any(p => p.pawn == pawn);
            if (!waiting && record.anchor != null &&
                (record.anchor.Dead || record.anchor.Destroyed || !HasLove(pawn, record.anchor)))
                Lose(record, record.anchor, record.anchor.Dead ? "TWLK_TrustAnchorDead" : "TWLK_TrustAnchorBreakup");
            ProcessMemories(record);
        }
        private void Lose(TWLK_TrustAnchorRecord record, Pawn source, string kind, int eventTick = -1)
        {
            if (record.anchor != source) return;
            record.anchor = null;
            record.lossSource = source;
            record.lossKind = kind;
            record.lossTick = eventTick < 0 ? Now : eventTick;
            record.lossSerial++;
            record.lossPending = true;
            ProcessMemories(record);
        }
        internal List<Pawn> CaptureDeath(Pawn dying)
        {
            var owners = new List<Pawn>();
            if (Scribe.mode != LoadSaveMode.Inactive || dying == null || dying.Dead) return owners;
            IEnumerable<Pawn> related = dying.relations?.DirectRelations.Where(r => r != null &&
                TWLK_TrustAnchorUtility.IsLove(r.def)).Select(r => r.otherPawn) ?? Enumerable.Empty<Pawn>();
            foreach (Pawn pawn in related.Concat(records.Where(r => r.anchor == dying).Select(r => r.pawn)).Distinct().ToList())
            {
                if (!Eligible(pawn)) continue;
                TWLK_TrustAnchorRecord record = Record(pawn);
                Initialize(record);
                if (record.anchor == dying) owners.Add(pawn);
            }
            return owners;
        }
        internal void NotifyDeath(Pawn dead, List<Pawn> captured = null)
        {
            if (Scribe.mode != LoadSaveMode.Inactive || dead == null || !dead.Dead) return;
            List<Pawn> owners = captured ?? new List<Pawn>();
            // Explicit real-time death notification can supply a previously unobserved owner.
            // Normal migration scans never take this route or include a dead candidate.
            if (captured == null && dead.relations != null)
                foreach (Pawn owner in dead.relations.DirectRelations.Where(r => r != null &&
                    TWLK_TrustAnchorUtility.IsLove(r.def)).Select(r => r.otherPawn).ToList())
                {
                    if (!Eligible(owner)) continue;
                    TWLK_TrustAnchorRecord record = Record(owner);
                    Initialize(record, dead);
                    if (record.anchor == dead) owners.Add(owner);
                }
            foreach (Pawn owner in owners.Concat(records.Where(r => r.anchor == dead).Select(r => r.pawn)).Distinct().ToList())
            {
                if (!Eligible(owner)) continue;
                TWLK_TrustAnchorRecord record = Record(owner);
                if (record.anchor == dead) Lose(record, dead, "TWLK_TrustAnchorDead");
            }
        }
        private static void ProcessMemories(TWLK_TrustAnchorRecord record)
        {
            MemoryThoughtHandler memories = record.pawn?.needs?.mood?.thoughts?.memories;
            if (memories == null) return;
            if (record.clearPending)
            {
                foreach (Thought_Memory memory in memories.Memories.Where(m => m?.def != null &&
                    (m.def.defName == "TWLK_TrustAnchorDead" || m.def.defName == "TWLK_TrustAnchorBreakup")).ToList())
                    memories.RemoveMemory(memory);
                record.clearPending = false;
            }
            if (!record.lossPending) return;
            int elapsed = Math.Max(0, Now - record.lossTick);
            int duration = (record.lossKind == "TWLK_TrustAnchorDead" ? 30 : 15) * 60000;
            if (elapsed >= duration) { record.lossPending = false; return; }
            // Only a saved, unapplied real event may replace the age/source of an old
            // penalty. Ordinary reconciliation never enters this block again once
            // lossPending is consumed, so neither retries nor loads renew the event.
            Thought_Memory existing = memories.Memories.FirstOrDefault(m => m?.def?.defName == record.lossKind);
            if (existing != null)
            {
                existing.age = elapsed;
                existing.otherPawn = record.lossSource;
                record.lossPending = false;
                return;
            }
            ThoughtDef def = DefDatabase<ThoughtDef>.GetNamedSilentFail(record.lossKind);
            if (def == null) return;
            Thought_Memory thought = ThoughtMaker.MakeThought(def) as Thought_Memory;
            if (thought == null) return;
            thought.age = elapsed;
            memories.TryGainMemory(thought, record.lossSource);
            if (memories.Memories.Contains(thought)) record.lossPending = false;
        }
    }

    [HarmonyPatch(typeof(Pawn_RelationsTracker), "AddDirectRelation")]
    public static class TWLK_TrustAnchorRelationAdded
    {
        private static readonly System.Reflection.FieldInfo PawnField = AccessTools.Field(typeof(Pawn_RelationsTracker), "pawn");
        // v4 / C1(P2) fix: no Prefix and no __state. Harmony still runs this postfix
        // when a higher-priority prefix commits the relation and returns false; the
        // pre-event known-partner snapshot is rebuilt inside the component instead.
        public static void Postfix(Pawn_RelationsTracker __instance, PawnRelationDef def, Pawn otherPawn)
        {
            TWLK_TrustAnchorComponent component = TWLK_TrustAnchorUtility.Component;
            if (component == null) return;
            Pawn pawn = PawnField.GetValue(__instance) as Pawn;
            if (TWLK_TrustAnchorUtility.IsFormerLove(def))
            {
                if (pawn?.relations?.DirectRelations.Any(r => r.def == def && r.otherPawn == otherPawn) == true)
                {
                    component.RelationshipEnded(pawn, otherPawn);
                    component.RelationshipEnded(otherPawn, pawn);
                }
                return;
            }
            if (!TWLK_TrustAnchorUtility.IsLove(def)) return;
            bool wasKnown = component.PrepareAddedPartner(pawn, otherPawn);
            bool otherWasKnown = component.PrepareAddedPartner(otherPawn, pawn);
            component.RelationshipAdded(pawn, otherPawn, wasKnown);
            component.RelationshipAdded(otherPawn, pawn, otherWasKnown);
        }
    }
    [HarmonyPatch(typeof(Pawn_RelationsTracker), "TryRemoveDirectRelation")]
    public static class TWLK_TrustAnchorRelationRemoved
    {
        private static readonly System.Reflection.FieldInfo PawnField = AccessTools.Field(typeof(Pawn_RelationsTracker), "pawn");
        public static void Prefix(Pawn_RelationsTracker __instance, PawnRelationDef def, Pawn otherPawn)
        {
            if (!TWLK_TrustAnchorUtility.IsLove(def)) return;
            TWLK_TrustAnchorUtility.Component?.PrepareRelationshipChange(PawnField.GetValue(__instance) as Pawn);
            TWLK_TrustAnchorUtility.Component?.PrepareRelationshipChange(otherPawn);
        }
        public static void Postfix(Pawn_RelationsTracker __instance, PawnRelationDef def, Pawn otherPawn, bool __result)
        {
            if (!__result || !TWLK_TrustAnchorUtility.IsLove(def)) return;
            TWLK_TrustAnchorUtility.Component?.Queue(PawnField.GetValue(__instance) as Pawn, otherPawn);
            TWLK_TrustAnchorUtility.Component?.Queue(otherPawn, PawnField.GetValue(__instance) as Pawn);
        }
    }
    [HarmonyPatch(typeof(Pawn), "Kill")]
    public static class TWLK_TrustAnchorPawnKilled
    {
        public static void Prefix(Pawn __instance, out List<Pawn> __state)
        { __state = TWLK_TrustAnchorUtility.Component?.CaptureDeath(__instance); }
        public static void Postfix(Pawn __instance, List<Pawn> __state)
        {
            if (__instance != null && __instance.Dead) TWLK_TrustAnchorUtility.Component?.NotifyDeath(__instance, __state);
        }
    }
}
