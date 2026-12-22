using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace TWLK
{
    public static class TWLK_TiantuAssemblyConversion
    {
        [ThreadStatic] private static bool capturingQueries;
        private static readonly AccessTools.FieldRef<Pawn_RelationsTracker, HashSet<Pawn>> Incoming =
            AccessTools.FieldRefAccess<Pawn_RelationsTracker, HashSet<Pawn>>("pawnsWithDirectRelationsWithMe");
        private static readonly AccessTools.FieldRef<Pawn_RelationsTracker, bool> FamilyCached =
            AccessTools.FieldRefAccess<Pawn_RelationsTracker, bool>("familyByBloodIsCached");
        private static readonly AccessTools.FieldRef<Pawn_RelationsTracker, HashSet<Pawn>> Family =
            AccessTools.FieldRefAccess<Pawn_RelationsTracker, HashSet<Pawn>>("cachedFamilyByBlood");
        internal static readonly AccessTools.FieldRef<Pawn_RelationsTracker, Pawn> RelationOwner =
            AccessTools.FieldRefAccess<Pawn_RelationsTracker, Pawn>("pawn");

        internal static GameComponent_TWLK_ConversionRegistry Registry =>
            Current.Game.GetComponent<GameComponent_TWLK_ConversionRegistry>();

        public static bool SupportsDonor(Pawn donor) => donor != null && !donor.Destroyed &&
            !donor.Dead && donor.Faction == Faction.OfPlayer && donor.IsColonist &&
            donor.RaceProps?.Humanlike == true && donor.RaceProps.corpseDef != null &&
            SourceHead(donor) != null;

        // Caller must immediately put this output in its persisted ThingOwner.
        // Preparation never touches the donor, its possessions or social graph.
        public static Pawn Prepare(Pawn donor)
        {
            if (donor == null || donor.Destroyed || donor.Dead || donor.Faction != Faction.OfPlayer ||
                donor.RaceProps?.Humanlike != true || !donor.IsColonist)
                throw new InvalidOperationException("Conversion requires a living player humanlike colonist.");
            if (!SupportsDonor(donor))
                throw new InvalidOperationException("Conversion donor has no supported corpse/head.");
            ConversionRecord prior = Registry.FindDonor(donor);
            if (prior?.output != null && !prior.output.Destroyed) return prior.output;
            // Resolve definitions before creating any irreversible state.
            DefDatabase<ThoughtDef>.GetNamed("TWLK_UnfamiliarFamiliar");
            DefDatabase<ThoughtDef>.GetNamed("TWLK_WhoAmI");
            Pawn output = null;
            try
            {
                var kind = DefDatabase<PawnKindDef>.GetNamed("TWLK_TiantuColonist");
                output = TWLK_TiantuGeneration.GeneratePawn(new PawnGenerationRequest(kind, faction: null,
                    forceGenerateNewPawn: true, canGeneratePawnRelations: false,
                    allowAddictions: false, forceNoGear: true), TWLK_TiantuGenerationOrigin.Conversion);
                output.SetFaction(Faction.OfPlayer);
                TWLK_TiantuProfiles.InitializeNewPawn(output);
                output.relations.ClearAllRelations();
                output.needs?.mood?.thoughts.memories.Memories.Clear();
                string name = donor.Name?.ToStringShort ?? donor.LabelShort;
                name = name.Trim().Trim('“', '”', '"', '「', '」', '『', '』');
                output.Name = new NameSingle("“" + name + "”");
                Registry.records.Add(new ConversionRecord { donor = donor, output = output });
                return output;
            }
            catch
            {
                if (output != null && !output.Destroyed) output.Destroy(DestroyMode.Vanish);
                throw;
            }
        }

        // Caller retains both pawns in its owner until this returns. Repeated
        // calls use the same prepared output; thoughts are never renewed/stacked.
        public static void Commit(Pawn donor, Pawn output, Map map, IntVec3 dropCell)
        {
            ConversionRecord record = Registry.FindOutput(output);
            if (record == null) throw new InvalidOperationException("Output was not prepared by Tiantu conversion.");
            if (record.completed) return;
            // Recover only from this output's persisted death transaction. A
            // missing live donor must never silently select another colonist.
            Pawn corpseDonor = record.sourceCorpse?.InnerPawn;
            if ((record.donor != null && corpseDonor != null && record.donor != corpseDonor) ||
                (donor != null && record.donor != null && record.donor != donor) ||
                (donor != null && corpseDonor != null && corpseDonor != donor))
                throw new InvalidOperationException("Conversion donor does not match prepared output.");
            if (donor == null && record.donorDeathStarted && record.socialTransferCommitted)
                donor = record.donor ?? corpseDonor;
            if (donor == null || (record.donor == null && corpseDonor == null))
                throw new InvalidOperationException("Conversion donor does not match prepared output.");
            if (output == null || output.Destroyed || output.Dead || output.holdingOwner == null)
                throw new InvalidOperationException("Prepared output must be alive in a persisted holder before commit.");
            if (map == null || !dropCell.InBounds(map))
                throw new InvalidOperationException("Conversion requires a valid map and equipment drop cell.");
            if (donor.Dead && !record.donorDeathStarted)
                throw new InvalidOperationException("A dead donor cannot begin conversion commit.");

            if (!record.socialTransferCommitted)
            {
                // Explicit-map owner drops work even when donor is held, not spawned.
                // A failed partial drop leaves remaining items on the living donor;
                // retry therefore cannot destroy or duplicate failed possessions.
                if (!donor.Destroyed)
                {
                    DropOwned(donor.apparel?.GetDirectlyHeldThings(), map, dropCell);
                    DropOwned(donor.equipment?.GetDirectlyHeldThings(), map, dropCell);
                    DropOwned(donor.inventory?.GetDirectlyHeldThings(), map, dropCell);
                    DropOwned(donor.carryTracker?.innerContainer, map, dropCell);
                }

                var all = PawnsFinder.AllMapsWorldAndTemporary_AliveOrDead
                    .Concat(new[] { donor, output }).Where(p => p != null).Distinct().ToList();
                if (!record.incomingCaptured)
                {
                    foreach (Pawn observer in all.Where(p => p != donor && p != output && !p.Dead &&
                        !p.Destroyed && p.IsColonist && p.Faction == Faction.OfPlayer && p.relations != null))
                        foreach (PawnRelationDef relation in observer.GetRelations(donor).ToList())
                            if (!record.incomingEdges.Any(e => e.other == observer && e.relation == relation))
                                record.incomingEdges.Add(new ConversionRelationEdge { other = observer, relation = relation });
                    record.incomingCaptured = true;
                }
                // Drop/generated output never inherits donor's outgoing relationships.
                output.relations.DirectRelations.Clear();
                output.relations.VirtualRelations.Clear();
                foreach (Pawn observer in all)
                {
                    if (observer == donor || observer == output || observer.relations == null) continue;
                    bool preserve = !observer.Dead && !observer.Destroyed && observer.IsColonist &&
                        observer.Faction == Faction.OfPlayer;
                    List<DirectPawnRelation> relations = observer.relations.DirectRelations;
                    for (int i = relations.Count - 1; i >= 0; --i)
                    {
                        DirectPawnRelation relation = relations[i];
                        if (relation.otherPawn != donor) continue;
                        if (preserve)
                        {
                            if (!record.incomingEdges.Any(e => e.other == observer && e.relation == relation.def))
                                record.incomingEdges.Add(new ConversionRelationEdge { other = observer, relation = relation.def });
                            // Preserve the original relation type and start tick, but
                            // deliberately do not invoke reflexive AddDirectRelation.
                            if (relations.Any(r => r != relation && r.def == relation.def && r.otherPawn == output))
                                relations.RemoveAt(i);
                            else relation.otherPawn = output;
                        }
                        else relations.RemoveAt(i);
                    }
                    if (!preserve) continue;
                    var memories = observer.needs?.mood?.thoughts.memories;
                    if (memories != null)
                        foreach (Thought_Memory memory in memories.Memories)
                            if (memory.otherPawn == donor) memory.otherPawn = output;
                    GiveMemoryOnce(observer, "TWLK_UnfamiliarFamiliar", output);
                }
                donor.relations?.DirectRelations.Clear();
                donor.relations?.VirtualRelations.Clear();
                RefreshGraph(all);
                if (!record.queriesCaptured)
                {
                    // Capture the exact old graph's inferred output-side relations.
                    // E.g. another colonist retaining Parent(output) would otherwise
                    // make output recognize that colonist as Child despite no own
                    // direct relation. Do not mask arbitrary future social relations.
                    capturingQueries = true;
                    try
                    {
                        foreach (Pawn other in all.Where(p => p != donor && p != output && p.relations != null))
                            foreach (PawnRelationDef relation in output.GetRelations(other).ToList())
                                record.oldOutgoingQueries.Add(new ConversionRelationEdge { other = other, relation = relation });
                        record.queriesCaptured = true;
                    }
                    finally { capturingQueries = false; }
                }
                GiveMemoryOnce(output, "TWLK_WhoAmI", null);

                record.socialTransferCommitted = true;
            }

            // The old person really dies. Its native corpse is persisted before
            // removing the head or attempting any placement outside the chamber.
            RetainHeadlessSourceCorpse(record, donor, output.holdingOwner);
            record.donor = null;
            record.completed = true;
            TryEjectPendingCorpses(output.ParentHolder as Comp_TWLK_TiantuAssemblyFacility);
        }

        private static BodyPartRecord SourceHead(Pawn donor)
        {
            var body = donor?.RaceProps?.body;
            if (body == null) return null;
            BodyPartRecord head = body.AllParts.FirstOrDefault(p => p.def == BodyPartDefOf.Head);
            if (head != null) return head;
            // Humanlike races normally share Head. Support a custom head name
            // when its brain/consciousness source still has a distinct parent.
            BodyPartRecord brain = body.AllParts.FirstOrDefault(p =>
                p.def.tags.Contains(BodyPartTagDefOf.ConsciousnessSource));
            return brain?.parent != body.corePart ? brain?.parent : null;
        }

        private static void RetainHeadlessSourceCorpse(ConversionRecord record, Pawn donor, ThingOwner owner)
        {
            if (owner == null) throw new InvalidOperationException("Missing persisted conversion contents.");
            Corpse corpse = record.sourceCorpse;
            if (corpse == null)
            {
                if (!record.donorDeathStarted)
                {
                    if (donor.RaceProps.corpseDef == null || SourceHead(donor) == null)
                        throw new InvalidOperationException("Conversion donor has no supported corpse/head.");
                    if (donor.Spawned || donor.holdingOwner != owner)
                        throw new InvalidOperationException("Conversion donor must remain in its assembly owner until death.");
                    // Kill on an unspawned, detached pawn takes vanilla's detached
                    // MakeCorpse branch. It cannot spawn into the machine or
                    // destroy a corpse merely because every nearby exit is blocked.
                    owner.Remove(donor);
                    record.donorDeathStarted = true;
                    try { donor.Kill(null); }
                    finally
                    {
                        corpse = donor.Corpse;
                        if (corpse == null && donor.Dead) corpse = donor.MakeCorpse(null, null);
                        if (corpse != null && !corpse.Destroyed)
                        {
                            record.sourceCorpse = corpse;
                            if (corpse.holdingOwner != owner && !owner.TryAddOrTransfer(corpse, false))
                                throw new InvalidOperationException("Could not retain the source corpse in assembly contents.");
                        }
                        else if (!donor.Dead && !donor.Destroyed)
                        {
                            // A kill hook failed before death. Restore the exact
                            // living source so a later attempt remains safe.
                            record.donorDeathStarted = false;
                            if (!owner.TryAddOrTransfer(donor, false))
                                throw new InvalidOperationException("Could not restore conversion source after interrupted death.");
                        }
                    }
                }
                else
                {
                    // Re-entry after death never calls Kill again. Recover the
                    // native corpse; only a kill hook that stopped before corpse
                    // creation needs MakeCorpse on that already-dead same pawn.
                    corpse = donor.Corpse;
                    if (corpse == null && donor.Dead) corpse = donor.MakeCorpse(null, null);
                    if (corpse != null && !corpse.Destroyed)
                    {
                        record.sourceCorpse = corpse;
                        if (corpse.holdingOwner != owner && !corpse.Spawned && !owner.TryAddOrTransfer(corpse, false))
                            throw new InvalidOperationException("Could not recover the existing source corpse.");
                    }
                }
            }
            corpse = record.sourceCorpse;
            if (corpse == null || corpse.Destroyed || corpse.InnerPawn != donor || !donor.Dead)
                throw new InvalidOperationException("Conversion has not retained the original donor corpse.");
            BodyPartRecord headPart = SourceHead(donor);
            if (headPart == null) throw new InvalidOperationException("Conversion source corpse has no head part.");
            if (!donor.health.hediffSet.PartIsMissing(headPart))
            {
                var missing = (Hediff_MissingPart)HediffMaker.MakeHediff(HediffDefOf.MissingBodyPart, donor, headPart);
                missing.IsFresh = true;
                donor.health.AddHediff(missing);
                donor.Drawer.renderer.SetAllGraphicsDirty();
            }
            if (!donor.health.hediffSet.PartIsMissing(headPart))
                throw new InvalidOperationException("Source corpse head removal did not commit.");
        }

        internal static bool IsConversionCorpse(Thing thing)
        {
            Corpse corpse = thing as Corpse;
            if (corpse == null || Current.Game == null) return false;
            return Registry.records.Any(r => r.sourceCorpse == corpse);
        }

        internal static void TryEjectPendingCorpses(Comp_TWLK_TiantuAssemblyFacility chamber)
        {
            if (chamber?.parent == null || !chamber.parent.Spawned) return;
            Map map = chamber.parent.Map;
            ThingOwner owner = chamber.GetDirectlyHeldThings();
            if (owner == null || owner.Count == 0) return;
            var corpses = owner.OfType<Corpse>().Where(c => Registry.records.Any(r =>
                r.sourceCorpse == c && r.completed)).ToList();
            if (corpses.Count == 0) return;
            IntVec3 preferred = chamber.parent.Position + new IntVec3(1, 0, -2);
            var footprint = chamber.parent.OccupiedRect();
            var cells = new[] { preferred }.Concat(footprint.ExpandedBy(1).EdgeCells
                .OrderBy(c => c.DistanceToSquared(preferred))).Distinct();
            foreach (Corpse corpse in corpses)
                foreach (IntVec3 cell in cells)
                    if (cell.InBounds(map) && !footprint.Contains(cell) && cell.Standable(map) &&
                        owner.TryDrop(corpse, cell, map, ThingPlaceMode.Direct, out Thing dropped))
                    {
                        if (dropped == corpse && corpse.Spawned) corpse.SetForbidden(false, false);
                        break;
                    }
        }

        private static void DropOwned(ThingOwner owner, Map map, IntVec3 cell)
        {
            if (owner == null) return;
            for (int i = owner.Count - 1; i >= 0; --i)
            {
                Thing item = owner[i];
                if (!owner.TryDrop(item, cell, map, ThingPlaceMode.Near, out Thing dropped))
                    throw new InvalidOperationException("Could not safely drop donor possession " + item.ThingID);
            }
        }

        private static void GiveMemoryOnce(Pawn pawn, string defName, Pawn other)
        {
            var handler = pawn.needs?.mood?.thoughts.memories;
            if (handler == null) return;
            ThoughtDef def = DefDatabase<ThoughtDef>.GetNamed(defName);
            if (handler.Memories.Any(m => m.def == def && m.otherPawn == other)) return;
            Thought_Memory memory = (Thought_Memory)ThoughtMaker.MakeThought(def);
            memory.pawn = pawn;
            memory.otherPawn = other;
            // These are explicit conversion effects for every colonist, including
            // normally thought-restricted personalities. Avoid TryGainMemory's
            // optional rejection/stacking/renewal semantics.
            handler.Memories.Add(memory);
            pawn.needs.mood.thoughts.situational.Notify_SituationalThoughtsDirty();
        }

        internal static void RefreshGraph(IEnumerable<Pawn> source)
        {
            var all = source.Where(p => p?.relations != null).Distinct().ToList();
            // Rebuild inverse lookup caches; these are indexes, not reciprocal
            // DirectRelations, so the new person's own relation list stays empty.
            foreach (Pawn pawn in all)
            {
                Incoming(pawn.relations).Clear();
                FamilyCached(pawn.relations) = false;
                Family(pawn.relations).Clear();
            }
            foreach (Pawn pawn in all)
                foreach (DirectPawnRelation relation in pawn.relations.DirectRelations)
                    if (relation.otherPawn?.relations != null) Incoming(relation.otherPawn.relations).Add(pawn);
            foreach (Pawn pawn in all)
                pawn.needs?.mood?.thoughts.situational.Notify_SituationalThoughtsDirty();
        }

        internal static void NotifyOneWayRemoval(Pawn owner, Pawn target)
        {
            if (!owner.relations.DirectRelations.Any(r => r.otherPawn == target))
                Incoming(target.relations).Remove(owner);
            FamilyCached(owner.relations) = FamilyCached(target.relations) = false;
            Family(owner.relations).Clear();
            Family(target.relations).Clear();
            owner.needs?.mood?.thoughts.situational.Notify_SituationalThoughtsDirty();
            target.needs?.mood?.thoughts.situational.Notify_SituationalThoughtsDirty();
        }

        internal static bool HideOldOutgoing(Pawn me, Pawn other, PawnRelationDef relation)
        {
            if (capturingQueries || Current.Game == null || me?.relations == null || other == null || relation == null)
                return false;
            ConversionRecord record = Registry.FindOutput(me);
            if (record == null || !record.queriesCaptured) return false;
            var direct = me.relations.DirectRelations;
            for (int i = 0; i < direct.Count; i++)
                if (direct[i].otherPawn == other && direct[i].def == relation) return false;
            for (int i = 0; i < record.oldOutgoingQueries.Count; i++)
                if (record.oldOutgoingQueries[i].other == other && record.oldOutgoingQueries[i].relation == relation) return true;
            return false;
        }

        internal static bool RememberedIncoming(Pawn me, Pawn other, PawnRelationDef relation)
        {
            if (Current.Game == null || me == null || other == null || relation == null) return false;
            var record = Registry.FindOutput(other);
            if (record == null) return false;
            for (int i = 0; i < record.incomingEdges.Count; i++)
                if (record.incomingEdges[i].other == me && record.incomingEdges[i].relation == relation) return true;
            return false;
        }

        internal static bool HideOldFamilyPawn(Pawn me, Pawn other)
        {
            if (capturingQueries || Current.Game == null || me?.relations == null || other == null) return false;
            var record = Registry.FindOutput(me);
            if (record == null || !record.queriesCaptured) return false;
            var direct = me.relations.DirectRelations;
            for (int i = 0; i < direct.Count; i++)
                if (direct[i].otherPawn == other && direct[i].def?.familyByBloodRelation == true) return false;
            for (int i = 0; i < record.oldOutgoingQueries.Count; i++)
            {
                var edge = record.oldOutgoingQueries[i];
                if (edge.other == other && edge.relation != null && edge.relation.familyByBloodRelation) return true;
            }
            return false;
        }

        internal static IEnumerable<PawnRelationDef> DirectedQuery(Pawn me, Pawn other,
            IEnumerable<PawnRelationDef> original)
        {
            var found = new HashSet<PawnRelationDef>();
            foreach (PawnRelationDef relation in original)
                if (!HideOldOutgoing(me, other, relation) && found.Add(relation)) yield return relation;
            if (Current.Game == null || me == null || other == null) yield break;
            var record = Registry.FindOutput(other);
            if (record == null) yield break;
            foreach (var edge in record.incomingEdges)
                if (edge.other == me && edge.relation != null && !HideOldOutgoing(me, other, edge.relation) &&
                    found.Add(edge.relation)) yield return edge.relation;
        }
    }

    public sealed class ConversionRelationEdge : IExposable
    {
        public Pawn other;
        public PawnRelationDef relation;
        public void ExposeData()
        {
            Scribe_References.Look(ref other, "other", saveDestroyedThings: true);
            Scribe_Defs.Look(ref relation, "relation");
        }
    }

    public sealed class ConversionRecord : IExposable
    {
        public Pawn donor;
        public Pawn output;
        public bool completed;
        public bool socialTransferCommitted;
        public bool donorDeathStarted;
        public Corpse sourceCorpse;
        public bool queriesCaptured;
        public bool incomingCaptured;
        public List<ConversionRelationEdge> incomingEdges = new List<ConversionRelationEdge>();
        public List<ConversionRelationEdge> oldOutgoingQueries = new List<ConversionRelationEdge>();
        public void ExposeData()
        {
            Scribe_References.Look(ref donor, "donor", saveDestroyedThings: true);
            if (Scribe.mode == LoadSaveMode.Saving && output?.Destroyed == true) output = null;
            Scribe_References.Look(ref output, "output");
            Scribe_Values.Look(ref completed, "completed", false);
            Scribe_Values.Look(ref socialTransferCommitted, "socialTransferCommitted", false);
            Scribe_Values.Look(ref donorDeathStarted, "donorDeathStarted", false);
            if (Scribe.mode == LoadSaveMode.Saving && sourceCorpse?.Destroyed == true) sourceCorpse = null;
            Scribe_References.Look(ref sourceCorpse, "sourceCorpse");
            Scribe_Values.Look(ref queriesCaptured, "queriesCaptured", false);
            Scribe_Values.Look(ref incomingCaptured, "incomingCaptured", false);
            Scribe_Collections.Look(ref incomingEdges, "incomingEdges", LookMode.Deep);
            Scribe_Collections.Look(ref oldOutgoingQueries, "oldOutgoingQueries", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (incomingEdges == null) incomingEdges = new List<ConversionRelationEdge>();
                if (oldOutgoingQueries == null) oldOutgoingQueries = new List<ConversionRelationEdge>();
                incomingEdges.RemoveAll(e => e == null || e.other == null || e.relation == null);
                oldOutgoingQueries.RemoveAll(e => e == null || e.other == null || e.relation == null);
            }
        }
    }

    public sealed class GameComponent_TWLK_ConversionRegistry : GameComponent
    {
        internal List<ConversionRecord> records = new List<ConversionRecord>();
        public GameComponent_TWLK_ConversionRegistry(Game game) { }
        internal ConversionRecord FindDonor(Pawn donor)
        {
            for (int i = 0; i < records.Count; i++)
                if (records[i].donor == donor) return records[i];
            return null;
        }
        internal ConversionRecord FindOutput(Pawn output)
        {
            for (int i = 0; i < records.Count; i++)
                if (records[i].output == output) return records[i];
            return null;
        }
        public override void ExposeData()
        {
            Scribe_Collections.Look(ref records, "TWLK_conversionRecords", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (records == null) records = new List<ConversionRecord>();
                // A corpse can still await its own exit after its new Tiantu has
                // left or been removed. Keep that pending output independent of
                // the new person's lifetime, until it leaves the facility.
                records.RemoveAll(r => r == null || ((r.output == null || r.output.Destroyed) &&
                    !(r.sourceCorpse != null && !r.sourceCorpse.Destroyed &&
                      r.sourceCorpse.ParentHolder is Comp_TWLK_TiantuAssemblyFacility)));
            }
        }
    }

    // Vanilla assumes reflexive relations have an opposite DirectPawnRelation and
    // dereferences it. Only marked conversion outputs with a genuinely missing
    // reciprocal use this path; ordinary two-way relationships stay vanilla.
    [HarmonyPatch(typeof(Pawn_RelationsTracker), nameof(Pawn_RelationsTracker.TryRemoveDirectRelation))]
    internal static class TWLK_ConversionOneWayRelationRemoval
    {
        private static void Postfix(Pawn_RelationsTracker __instance, PawnRelationDef def, Pawn otherPawn,
            bool __result)
        {
            if (!__result || Current.Game == null || otherPawn == null) return;
            var record = TWLK_TiantuAssemblyConversion.Registry.FindOutput(otherPawn);
            if (record == null) return;
            Pawn owner = TWLK_TiantuAssemblyConversion.RelationOwner(__instance);
            record.incomingEdges.RemoveAll(e => e.other == owner && e.relation == def);
        }

        private static bool Prefix(Pawn_RelationsTracker __instance, PawnRelationDef def, Pawn otherPawn,
            ref bool __result)
        {
            if (def == null || !def.reflexive || otherPawn?.relations == null || Current.Game == null ||
                TWLK_TiantuAssemblyConversion.Registry.FindOutput(otherPawn) == null) return true;
            Pawn owner = TWLK_TiantuAssemblyConversion.RelationOwner(__instance);
            if (otherPawn.relations.DirectRelationExists(def, owner)) return true;
            DirectPawnRelation relation = __instance.GetDirectRelation(def, otherPawn);
            if (relation == null) { __result = false; return false; }
            def.Worker.OnRelationRemoved(owner, otherPawn);
            __instance.DirectRelations.Remove(relation);
            TWLK_TiantuAssemblyConversion.NotifyOneWayRemoval(owner, otherPawn);
            __result = true;
            return false;
        }
    }

    [HarmonyPatch(typeof(PawnRelationUtility), nameof(PawnRelationUtility.GetRelations))]
    internal static class TWLK_ConversionOutgoingRelationQuery
    {
        private static void Postfix(Pawn me, Pawn other, ref IEnumerable<PawnRelationDef> __result)
        {
            if (Current.Game == null) return;
            var registry = TWLK_TiantuAssemblyConversion.Registry;
            if (registry.records.Count == 0 ||
                (registry.FindOutput(me) == null && registry.FindOutput(other) == null)) return;
            __result = TWLK_TiantuAssemblyConversion.DirectedQuery(me, other, __result);
        }
    }

    // Direct callers also use individual Worker.InRelation (Child is a concrete
    // example). Patch actual vanilla overrides in addition to the common query.
    [HarmonyPatch]
    internal static class TWLK_ConversionOutgoingRelationWorkerQuery
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            return typeof(PawnRelationWorker).Assembly.GetTypes()
                .Where(t => typeof(PawnRelationWorker).IsAssignableFrom(t))
                .SelectMany(t => t.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
                .Where(m => !m.IsAbstract && m.Name == nameof(PawnRelationWorker.InRelation) && m.ReturnType == typeof(bool) &&
                    m.GetParameters().Length == 2 && m.GetParameters().All(p => p.ParameterType == typeof(Pawn)))
                .Cast<MethodBase>();
        }
        private static bool Prefix(PawnRelationWorker __instance, Pawn __0, Pawn __1, ref bool __result)
        {
            if (!TWLK_TiantuAssemblyConversion.HideOldOutgoing(__0, __1, __instance.def)) return true;
            __result = false;
            return false;
        }
        private static void Postfix(PawnRelationWorker __instance, Pawn __0, Pawn __1, ref bool __result)
        {
            if (TWLK_TiantuAssemblyConversion.HideOldOutgoing(__0, __1, __instance.def)) __result = false;
            else if (TWLK_TiantuAssemblyConversion.RememberedIncoming(__0, __1, __instance.def)) __result = true;
        }
    }

    [HarmonyPatch]
    internal static class TWLK_ConversionOutgoingFamilyEnumeration
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.PropertyGetter(typeof(Pawn_RelationsTracker), "Children");
            yield return AccessTools.PropertyGetter(typeof(Pawn_RelationsTracker), "FamilyByBlood");
        }
        private static void Postfix(Pawn_RelationsTracker __instance, MethodBase __originalMethod, ref IEnumerable<Pawn> __result)
        {
            if (Current.Game == null) return;
            var registry = TWLK_TiantuAssemblyConversion.Registry;
            if (registry == null || registry.records.Count == 0) return;
            Pawn owner = TWLK_TiantuAssemblyConversion.RelationOwner(__instance);
            bool children = __originalMethod.Name == "get_Children";
            bool needsFiltering = registry.FindOutput(owner)?.queriesCaptured == true;
            bool hasIncoming = false;
            for (int i = 0; i < registry.records.Count && !hasIncoming; i++)
            {
                var record = registry.records[i];
                if (record.output == null || record.output.Destroyed) continue;
                for (int j = 0; j < record.incomingEdges.Count; j++)
                {
                    var edge = record.incomingEdges[j];
                    if (edge.other == owner && edge.relation != null &&
                        (children ? edge.relation == PawnRelationDefOf.Child : edge.relation.familyByBloodRelation))
                    { hasIncoming = true; break; }
                }
            }
            if (!needsFiltering && !hasIncoming) return;
            __result = FilterFamily(registry, owner, children, hasIncoming, __result);
        }

        private static IEnumerable<Pawn> FilterFamily(GameComponent_TWLK_ConversionRegistry registry,
            Pawn owner, bool children, bool hasIncoming, IEnumerable<Pawn> original)
        {
            IEnumerable<Pawn> incoming = Enumerable.Empty<Pawn>();
            if (hasIncoming)
                incoming = registry.records.Where(r => r.output != null && !r.output.Destroyed &&
                    r.incomingEdges.Any(e => e.other == owner && e.relation != null &&
                        (children ? e.relation == PawnRelationDefOf.Child : e.relation.familyByBloodRelation))).Select(r => r.output);
            return original.Concat(incoming).Where(p => !TWLK_TiantuAssemblyConversion.HideOldFamilyPawn(owner, p)).Distinct();
        }
    }

    [HarmonyPatch(typeof(Pawn_RelationsTracker), "get_RelatedToAnyoneOrAnyoneRelatedToMe")]
    internal static class TWLK_ConversionIncomingRelationIndex
    {
        private static void Postfix(Pawn_RelationsTracker __instance, ref bool __result)
        {
            if (__result || Current.Game == null || TWLK_TiantuAssemblyConversion.Registry == null) return;
            var records = TWLK_TiantuAssemblyConversion.Registry.records;
            if (records.Count == 0) return;
            Pawn owner = TWLK_TiantuAssemblyConversion.RelationOwner(__instance);
            for (int i = 0; i < records.Count; i++)
            {
                var record = records[i];
                if (record.output == null || record.output.Destroyed) continue;
                for (int j = 0; j < record.incomingEdges.Count; j++)
                    if (record.incomingEdges[j].other == owner) { __result = true; return; }
            }
        }
    }
}
