using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using RimWorld;
using Verse;

namespace TWLK
{
    // One causal cleanup per actual old PsychicHarmonizer removal. No tick hook,
    // thought-Def sweep, global static recipient cache, or private-field writes.
    internal sealed class TWLK_HarmonizerMigrationMemories
    {
        private readonly Hediff[] sources;
        private readonly List<Recipient> recipients;
        private TWLK_HarmonizerMigrationMemories(Hediff[] sources, List<Recipient> recipients)
        { this.sources = sources; this.recipients = recipients; }

        internal static TWLK_HarmonizerMigrationMemories Prepare(Hediff[] removing)
        {
            Hediff[] sources = removing.Where(h => h != null && ReferenceEquals(h.def, HediffDefOf.PsychicHarmonizer)).ToArray();
            if (sources.Length == 0) return null; // No recipient/map/world enumeration.
            ValidateNativeApi();
            var recipients = CaptureRecipients(sources);
            return new TWLK_HarmonizerMigrationMemories(sources, recipients);
        }

        private static void ValidateNativeApi()
        {
            Type thought = typeof(Thought_PsychicHarmonizer);
            Assembly native = typeof(Hediff).Assembly;
            FieldInfo source = thought.GetField("harmonizer", BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
            PropertyInfo memories = typeof(MemoryThoughtHandler).GetProperty("Memories", BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
            MethodInfo remove = typeof(MemoryThoughtHandler).GetMethod("RemoveMemory", BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly,
                null, new[] { typeof(Thought_Memory) }, null);
            if (thought.Assembly != native || typeof(MemoryThoughtHandler).Assembly != native
                || source == null || source.FieldType != typeof(Hediff) || source.IsStatic
                || memories == null || memories.PropertyType != typeof(List<Thought_Memory>) || memories.GetGetMethod() == null
                || remove == null || remove.ReturnType != typeof(void) || remove.IsStatic || remove.IsVirtual)
                throw new MissingMemberException("Native exact-source harmonizer memory API changed; no migration mutation performed.");
        }

        internal void RemoveBeforeSourcesRemoved()
        {
            if (sources.Any(h => !(h.pawn?.health?.hediffSet?.hediffs.Any(existing => ReferenceEquals(existing, h)) ?? false)))
                throw new InvalidOperationException("Exact harmonizer source missing before memory-first cleanup.");
            foreach (Recipient recipient in recipients) recipient.Remove(sources);
            foreach (Recipient recipient in recipients) recipient.Verify();
            VerifyNoReferences(sources);
            if (sources.Any(h => !(h.pawn?.health?.hediffSet?.hediffs.Any(existing => ReferenceEquals(existing, h)) ?? false)))
                throw new InvalidOperationException("Compatibility callback removed a source during memory-first cleanup; persistent failure retained.");
        }

        // Called in finally even if native RemoveHediff removed the source from
        // its list and then threw in PostRemoved/CheckForStateChange. Still-
        // registered sources do not require absence during an incomplete step.
        internal void RemoveAfterSourcesRemoved()
        {
            Hediff[] released = sources.Where(h => !(h.pawn?.health?.hediffSet?.hediffs.Any(existing => ReferenceEquals(existing, h)) ?? false)).ToArray();
            if (released.Length == 0) return;
            for (int pass = 0; pass < 2; pass++)
            {
                List<Recipient> residual = CaptureRecipients(released);
                if (residual.Count == 0) break;
                foreach (Recipient recipient in residual) recipient.Remove(released);
                foreach (Recipient recipient in residual) recipient.VerifyIgnoringReferences(released);
            }
            VerifyNoReferences(released);
            foreach (Recipient recipient in recipients) recipient.Verify();
        }

        internal void VerifyComplete()
        {
            if (sources.Any(h => h.pawn?.health?.hediffSet?.hediffs.Any(existing => ReferenceEquals(existing, h)) ?? true))
                throw new InvalidOperationException("Harmonizer source remains after completed removal step.");
            foreach (Recipient recipient in recipients) recipient.Verify();
            VerifyNoReferences(sources);
        }

        private static List<Recipient> CaptureRecipients(Hediff[] exactSources)
        {
            var result = new List<Recipient>();
            foreach (Pawn pawn in PawnsFinder.AllMapsWorldAndTemporary_AliveOrDead.Distinct())
            {
                MemoryThoughtHandler handler = pawn?.needs?.mood?.thoughts?.memories;
                if (handler == null) continue;
                Thought_PsychicHarmonizer[] targets = handler.Memories.OfType<Thought_PsychicHarmonizer>()
                    .Where(t => exactSources.Any(source => ReferenceEquals(source, t.harmonizer))).ToArray();
                if (targets.Length == 0) continue;
                if (targets.Any(t => t.GetType() != typeof(Thought_PsychicHarmonizer)))
                    throw new InvalidOperationException("Unreviewed exact-source harmonizer memory class; persistent failure retained.");
                result.Add(new Recipient(pawn, handler, targets));
            }
            return result;
        }

        private static void VerifyNoReferences(Hediff[] exactSources)
        {
            foreach (Pawn pawn in PawnsFinder.AllMapsWorldAndTemporary_AliveOrDead.Distinct())
            {
                MemoryThoughtHandler handler = pawn?.needs?.mood?.thoughts?.memories;
                if (handler != null && handler.Memories.OfType<Thought_PsychicHarmonizer>()
                    .Any(memory => exactSources.Any(source => ReferenceEquals(source, memory.harmonizer))))
                    throw new InvalidOperationException("Exact removed harmonizer source still referenced; persistent failure retained. pawn=" + pawn.ThingID);
            }
        }

        private sealed class Fields
        {
            private readonly object owner;
            private readonly Dictionary<FieldInfo, object> values = new Dictionary<FieldInfo, object>();
            internal Fields(object owner)
            {
                this.owner = owner;
                for (Type t = owner.GetType(); t != null && t != typeof(object); t = t.BaseType)
                    foreach (FieldInfo f in t.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly))
                        values.Add(f, f.GetValue(owner));
            }
            internal bool Unchanged() => values.All(p => p.Key.FieldType.IsValueType || p.Key.FieldType == typeof(string)
                ? Equals(p.Value, p.Key.GetValue(owner)) : ReferenceEquals(p.Value, p.Key.GetValue(owner)));
        }

        private sealed class Recipient
        {
            private readonly Pawn pawn;
            private readonly MemoryThoughtHandler handler;
            private readonly Thought_PsychicHarmonizer[] targets;
            private readonly Thought_Memory[] remaining;
            private readonly Fields[] fields;
            private readonly Need[] needs;
            private readonly float[] levels;
            private readonly float? focus, entropy;
            internal Recipient(Pawn pawn, MemoryThoughtHandler handler, Thought_PsychicHarmonizer[] targets)
            {
                this.pawn = pawn; this.handler = handler; this.targets = targets;
                remaining = handler.Memories.Where(t => !targets.Any(target => ReferenceEquals(target, t))).ToArray();
                fields = remaining.Select(t => new Fields(t)).ToArray();
                needs = pawn.needs.AllNeeds.ToArray(); levels = needs.Select(n => n.CurLevel).ToArray();
                focus = pawn.psychicEntropy?.CurrentPsyfocus; entropy = pawn.psychicEntropy?.EntropyValue;
            }
            internal void Remove(Hediff[] sources)
            {
                foreach (Thought_PsychicHarmonizer target in targets)
                {
                    if (!sources.Any(source => ReferenceEquals(source, target.harmonizer)))
                        throw new InvalidOperationException("Causal harmonizer memory/source changed after preflight; no broad thought purge allowed.");
                    // Native/compatibility callbacks may already have removed this exact
                    // instance. Skip it idempotently; preserved others stay strict.
                    if (handler.Memories.Any(memory => ReferenceEquals(memory, target)))
                        handler.RemoveMemory(target); // Actual native per-instance API.
                }
            }
            internal void Verify() => VerifyCore(handler.Memories.ToArray());
            internal void VerifyIgnoringReferences(Hediff[] exactSources) => VerifyCore(handler.Memories
                .Where(t => !(t is Thought_PsychicHarmonizer h && exactSources.Any(source => ReferenceEquals(source, h.harmonizer)))).ToArray());
            private void VerifyCore(Thought_Memory[] actual)
            {
                if (!ReferenceEquals(pawn.needs?.mood?.thoughts?.memories, handler)
                    || actual.Length != remaining.Length || actual.Where((memory, index) => !ReferenceEquals(memory, remaining[index])).Any() || fields.Any(f => !f.Unchanged())
                    || pawn.needs.AllNeeds.Count != needs.Length || pawn.needs.AllNeeds.Where((need, index) => !ReferenceEquals(need, needs[index])).Any() || needs.Where((n, i) => n.CurLevel != levels[i]).Any()
                    || pawn.psychicEntropy?.CurrentPsyfocus != focus || pawn.psychicEntropy?.EntropyValue != entropy)
                    throw new InvalidOperationException("Harmonizer cleanup changed unrelated memories/age/needs/psychic resources; migration marker not advanced.");
            }
        }
    }
}
