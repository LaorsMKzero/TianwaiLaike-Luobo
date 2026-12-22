using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Diagnostics;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace TWLK
{
    // V1 deliberately covers the demonstrated old psychic-state defect only.
    // Old diseases/vacuum effects need a separately tested migration revision.
    public static partial class TWLK_TiantuHealthMigration
    {
        public const int CurrentVersion = 2;
        private sealed class Pending
        {
            internal readonly object Gate = new object();
            internal readonly Dictionary<Pawn, long> Due = new Dictionary<Pawn, long>();
            internal readonly HashSet<Pawn> Failed = new HashSet<Pawn>();
            internal int Frame = int.MinValue;
            internal int AttemptsThisFrame;
            internal bool LoadReferenceBarrierDone;
            internal readonly HashSet<Pawn> SafetyErrors = new HashSet<Pawn>();
        }
        private static readonly ConditionalWeakTable<Game, Pending> PendingByGame =
            new ConditionalWeakTable<Game, Pending>();

        public static void Register(Pawn pawn)
        {
            Game game = Current.Game;
            if (game == null || !TWLK_TiantuPsychicPolicy.IsTiantu(pawn) || pawn.Dead || pawn.Destroyed) return;
            var comp = pawn.TryGetComp<Comp_TWLK_Tiantu>();
            if (comp == null || comp.healthPolicyMigrationFailed || comp.healthPolicyMigrationVersion >= CurrentVersion) return;
            Pending pending = PendingByGame.GetValue(game, _ => new Pending());
            lock (pending.Gate)
                if (!pending.Failed.Contains(pawn) && !pending.Due.ContainsKey(pawn))
                    pending.Due.Add(pawn, Stopwatch.GetTimestamp());
        }

        internal static void Drain(Game game)
        {
            if (game != Current.Game || !UnityData.IsInMainThread || Scribe.mode != LoadSaveMode.Inactive
                || Current.ProgramState != ProgramState.Playing || LongEventHandler.ShouldWaitForEvent) return;
            if (!PendingByGame.TryGetValue(game, out Pending pending)) return;
            Pawn[] batch;
            lock (pending.Gate)
            {
                int frame = UnityEngine.Time.frameCount;
                if (pending.Frame != frame) { pending.Frame = frame; pending.AttemptsThisFrame = 0; }
                int allowance = 8 - pending.AttemptsThisFrame;
                if (allowance <= 0) return;
                long now = Stopwatch.GetTimestamp();
                batch = pending.Due.Where(pair => pair.Value <= now).Take(allowance).Select(pair => pair.Key).ToArray();
                pending.AttemptsThisFrame += batch.Length;
                foreach (Pawn p in batch) pending.Due.Remove(p);
            }
            foreach (Pawn pawn in batch)
            {
                try
                {
                    bool applied = TryApply(pawn);
                    var state = pawn?.TryGetComp<Comp_TWLK_Tiantu>();
                    if (!applied && pawn != null && !pawn.Dead && !pawn.Destroyed && state != null
                        && !state.healthPolicyMigrationFailed && state.healthPolicyMigrationVersion < CurrentVersion)
                    {
                        // Monotonic wall-time cooldown also works while paused.
                        // Only the pending set is revisited, never all pawns.
                        lock (pending.Gate)
                            pending.Due[pawn] = Stopwatch.GetTimestamp() + Math.Max(1L, Stopwatch.Frequency / 2);
                    }
                }
                catch (Exception ex)
                {
                    lock (pending.Gate) pending.Failed.Add(pawn);
                    Log.Error("[TWLK] Health migration exception; current version=" + pawn?.TryGetComp<Comp_TWLK_Tiantu>()?.healthPolicyMigrationVersion +
                        " persistentBlocked=" + pawn?.TryGetComp<Comp_TWLK_Tiantu>()?.healthPolicyMigrationFailed + " pawn=" + pawn?.ThingID + " " + ex);
                }
            }
        }

        private static bool Forbidden(Ability ability) =>
            ability != null && TWLK_TiantuPsychicPolicy.IsVanillaPsycast(ability.def);

        private static bool ForbiddenVerb(Verb verb, HashSet<Verb> known) => verb != null
            && (known.Contains(verb) || (verb is Verb_CastAbility cast && Forbidden(cast.Ability)));

        private static bool RefersToTarget(Job job, HashSet<Verb> verbs) => job != null
            && (Forbidden(job.ability) || ForbiddenVerb(job.verbToUse, verbs));

        private static FieldInfo ExactField(string name, Type valueType)
        {
            FieldInfo field = AccessTools.DeclaredField(typeof(Pawn_PsychicEntropyTracker), name);
            if (field == null || field.FieldType != valueType || field.IsStatic)
                throw new MissingFieldException("Psychic cache field changed: " + name);
            return field;
        }

        // Real game/fixture entry, never an initializer or a general health purge.
        // False means deferred or already complete, not successful new migration.
        public static bool TryApply(Pawn pawn)
        {
            if (!UnityData.IsInMainThread || Scribe.mode != LoadSaveMode.Inactive)
                throw new InvalidOperationException("Health migration requires the main thread after Scribe.");
            if (!TWLK_TiantuPsychicPolicy.IsTiantu(pawn) || pawn.Dead || pawn.Destroyed) return false;
            var state = pawn.TryGetComp<Comp_TWLK_Tiantu>();
            if (state == null || state.healthPolicyMigrationFailed || state.healthPolicyMigrationVersion >= CurrentVersion) return false;
            if (state.healthPolicyMigrationVersion < 1 && !TryApplyV1(pawn)) return false;
            // V1 commits before V2 takes an entirely fresh preservation snapshot.
            // A V2 failure leaves the successful V1 marker and diagnostics intact.
            return Revision2.Apply(pawn);
        }

        private static bool TryApplyV1(Pawn pawn)
        {
            if (!UnityData.IsInMainThread || Scribe.mode != LoadSaveMode.Inactive)
                throw new InvalidOperationException("Health migration requires the main thread after Scribe.");
            if (!TWLK_TiantuPsychicPolicy.IsTiantu(pawn) || pawn.Dead || pawn.Destroyed) return false;
            Comp_TWLK_Tiantu state = pawn.TryGetComp<Comp_TWLK_Tiantu>();
            if (state == null || state.healthPolicyMigrationFailed || state.healthPolicyMigrationVersion >= 1) return false;
            if (pawn.health?.hediffSet == null || pawn.abilities == null || pawn.needs == null) return false;

            Hediff[] removeHealth = pawn.health.hediffSet.hediffs
                .Where(h => TWLK_TiantuPsychicPolicy.IsForbiddenImplant(h.def)).ToArray();
            Ability[] removeAbilities = pawn.abilities.abilities.Where(Forbidden).ToArray();
            // Include an orphaned official job's verb even if its ability is no
            // longer in the permanent tracker. No name/jobDef guesses.
            Job current = pawn.CurJob;
            Job[] queued = pawn.jobs?.jobQueue?.Select(q => q.job).Where(j => j != null).ToArray()
                ?? new Job[0];
            var verbs = new HashSet<Verb>(removeAbilities.Select(a => a.verb));
            foreach (Job job in queued.Concat(new[] { current }))
                if (job?.ability != null && Forbidden(job.ability)) verbs.Add(job.ability.verb);
            Job[] cancelQueued = queued.Where(j => RefersToTarget(j, verbs)).ToArray();
            bool cancelCurrent = RefersToTarget(current, verbs);
            bool cancelStance = pawn.stances?.curStance is Stance_Busy originalBusy
                && ForbiddenVerb(originalBusy.verb, verbs);

            // Unspawned cleanup is deferred. Exact execution guards protect
            // its saved driver/stance until a safe native spawn is available.
            if (!pawn.Spawned && (cancelCurrent || cancelQueued.Length != 0 || cancelStance)) return false;

            FieldInfo cachedLink = null, cachedLinkTick = null, cachedSensitivityTick = null;
            if (pawn.psychicEntropy != null && removeHealth.Length != 0)
            {
                // Validate every private cache target before the first mutation.
                cachedLink = ExactField("psylinkCached", typeof(Hediff_Psylink));
                cachedLinkTick = ExactField("psylinkCachedForTick", typeof(int));
                cachedSensitivityTick = ExactField("psychicSensitivityCachedTick", typeof(int));
            }
            Hediff[] preserveHealth = pawn.health.hediffSet.hediffs.Except(removeHealth).ToArray();
            var severities = preserveHealth.ToDictionary(h => h, h => h.Severity);
            var parts = preserveHealth.ToDictionary(h => h, h => h.Part);
            Ability[] preserveAbilities = pawn.abilities.abilities.Except(removeAbilities).ToArray();
            Job[] preserveQueued = queued.Except(cancelQueued).ToArray();
            float? energy = pawn.needs.food?.CurLevel;

            // Validate source-specific derived memory API before any job/health mutation.
            var harmonizerMemories = TWLK_HarmonizerMigrationMemories.Prepare(removeHealth);

            // All pure preflight and legal deferral paths above completed.
            // Once mutation begins, failure is persistent across saving/reload.
            state.healthPolicyMigrationFailed = true;
            Exception primaryFailure = null;
            try
            {
                harmonizerMemories?.RemoveBeforeSourcesRemoved();
                if (!ClearForbiddenReferences(pawn, verbs))
                    throw new InvalidOperationException("Migration became unsafe after mutation began; persistent failure flag retained.");

                foreach (Hediff hediff in removeHealth)
                    if (pawn.health.hediffSet.hediffs.Contains(hediff)) pawn.health.RemoveHediff(hediff);
                foreach (Ability ability in removeAbilities)
                    if (pawn.abilities.abilities.Contains(ability)) pawn.abilities.RemoveAbility(ability.def);
                pawn.abilities.Notify_TemporaryAbilitiesChanged();
                if (cachedLink != null)
                {
                    cachedLink.SetValue(pawn.psychicEntropy, null);
                    cachedLinkTick.SetValue(pawn.psychicEntropy, int.MinValue);
                    cachedSensitivityTick.SetValue(pawn.psychicEntropy, int.MinValue);
                    StatDefOf.PsychicSensitivity.Worker.ClearCacheForThing(pawn);
                }

                if (pawn.health.hediffSet.hediffs.Any(h => TWLK_TiantuPsychicPolicy.IsForbiddenImplant(h.def))
                    || pawn.abilities.abilities.Any(Forbidden)
                    || RefersToTarget(pawn.CurJob, verbs)
                    || (pawn.jobs?.jobQueue?.Any(q => RefersToTarget(q.job, verbs)) ?? false)
                    || (pawn.stances?.curStance is Stance_Busy remaining && ForbiddenVerb(remaining.verb, verbs)))
                    throw new InvalidOperationException("Forbidden psychic object/reference remains.");
                if (preserveHealth.Any(h => !pawn.health.hediffSet.hediffs.Contains(h)
                        || h.Part != parts[h] || h.Severity != severities[h])
                    || preserveAbilities.Any(a => !pawn.abilities.abilities.Contains(a))
                    || !(pawn.jobs?.jobQueue?.Select(q => q.job).SequenceEqual(preserveQueued)
                        ?? preserveQueued.Length == 0)
                    || (!cancelCurrent && pawn.CurJob != current)
                    || pawn.needs.food?.CurLevel != energy)
                    throw new InvalidOperationException("Preserved health/ability/job/energy state changed; marker not advanced.");
            }
            catch (Exception ex) { primaryFailure = ex; throw; }
            finally
            {
                try { harmonizerMemories?.RemoveAfterSourcesRemoved(); }
                catch (Exception cleanupFailure)
                {
                    if (primaryFailure != null)
                        throw new AggregateException("Migration and final exact-source cleanup failed; persistent failure flag retained.", primaryFailure, cleanupFailure);
                    throw;
                }
            }
            harmonizerMemories?.VerifyComplete();
            state.healthPolicyMigrationVersion = 1;
            state.healthPolicyMigrationFailed = false;
            Log.Message("[TWLK] Health migration v1 completed pawn=" + pawn.ThingID +
                " forbiddenHediffs=" + removeHealth.Length + " officialAbilities=" + removeAbilities.Length +
                " canceledCasts=" + (cancelQueued.Length + (cancelCurrent ? 1 : 0)) + " refunds=0");
            return true;
        }

        private static class Revision2
        {
            private sealed class Shape
            {
                internal readonly string HediffClass;
                internal readonly string[] Props;
                internal Shape(string h, params string[] p) { HediffClass = h; Props = p; }
            }
            // Exact current native XML inheritance, pinned in native-shapes.json.
            // No isInfection/isBad/tendable/name-fragment migration selector.
            private static readonly Dictionary<string, Shape> Shapes = CreateShapes();
            private sealed class Resolved
            {
                internal HediffDef Def;
                internal Shape Shape;
            }

            private static Dictionary<string, Shape> CreateShapes()
            {
                return new Dictionary<string, Shape>(StringComparer.Ordinal)
                {
                    { "GutWorms", new Shape("HediffWithComps","HediffCompProperties_TendDuration") },
                    { "MuscleParasites", new Shape("HediffWithComps","HediffCompProperties_TendDuration") },
                    { "WoundInfection", new Shape("HediffWithComps","HediffCompProperties_TendDuration","HediffCompProperties_Immunizable","HediffCompProperties_Discoverable") },
                    { "Flu", new Shape("HediffWithComps","HediffCompProperties_TendDuration","HediffCompProperties_Immunizable") },
                    { "Animal_Flu", new Shape("HediffWithComps","HediffCompProperties_TendDuration","HediffCompProperties_Immunizable") },
                    { "Plague", new Shape("HediffWithComps","HediffCompProperties_TendDuration","HediffCompProperties_Immunizable") },
                    { "Animal_Plague", new Shape("HediffWithComps","HediffCompProperties_TendDuration","HediffCompProperties_Immunizable") },
                    { "Malaria", new Shape("HediffWithComps","HediffCompProperties_TendDuration","HediffCompProperties_Immunizable") },
                    { "SleepingSickness", new Shape("HediffWithComps","HediffCompProperties_TendDuration","HediffCompProperties_Immunizable") },
                    { "ScariaInfection", new Shape("HediffWithComps","HediffCompProperties_TendDuration","HediffCompProperties_Immunizable","HediffCompProperties_Discoverable","HediffCompProperties_GiveHediff") },
                    { "FoodPoisoning", new Shape("HediffWithComps","HediffCompProperties_SeverityPerDay") },
                    { "LungRotExposure", new Shape("Hediff_RotStinkExposure","HediffCompProperties_SeverityFromGas","HediffCompProperties_GiveHediffLungRot","HediffCompProperties_SurgeryInspectable") },
                    { "LungRot", new Shape("HediffWithComps","HediffCompProperties_SeverityPerDay","HediffCompProperties_TendDuration","HediffCompProperties_Disappears") },
                    { "BadBack", new Shape("HediffWithComps") },
                    { "Frail", new Shape("HediffWithComps") },
                    { "Cataract", new Shape("HediffWithComps") },
                    { "HearingLoss", new Shape("HediffWithComps") },
                    { "Dementia", new Shape("HediffWithComps","HediffCompProperties_SkillDecay") },
                    { "Alzheimers", new Shape("HediffWithComps","HediffCompProperties_Immunizable") },
                    { "Asthma", new Shape("HediffWithComps","HediffCompProperties_Immunizable","HediffCompProperties_TendDuration") },
                    { "HeartArteryBlockage", new Shape("HediffWithComps","HediffCompProperties_Immunizable") },
                    { "Carcinoma", new Shape("HediffWithComps","HediffCompProperties_TendDuration","HediffCompProperties_GrowthMode") },
                    { "OrganDecay", new Shape("HediffWithComps","HediffCompProperties_DestroyOrgan","HediffCompProperties_SeverityPerDay") },
                    { "HeartAttack", new Shape("Hediff_HeartAttack") },
                    { "Cirrhosis", new Shape("HediffWithComps") },
                    { "BloodRot", new Shape("HediffWithComps","HediffCompProperties_SeverityPerDay","HediffCompProperties_TendDuration","HediffCompProperties_Disappears") },
                    { "Abasia", new Shape("HediffWithComps","HediffCompProperties_ChanceToRemove","HediffCompProperties_Disappears") },
                    { "VacuumExposure", new Shape("HediffWithComps","HediffCompProperties_VacuumExposure") },
                    { "VacuumBurn", new Shape("Hediff_Injury","HediffCompProperties_TendDuration") },
                };
            }

            private static Type NativeType(string name)
            {
                Assembly native = typeof(Hediff).Assembly;
                Type t = native.GetType("Verse." + name, false) ?? native.GetType("RimWorld." + name, false);
                if (t == null) throw new TypeLoadException("Migration v2 native type missing: " + name);
                return t;
            }
            private static void ValidateShape(Hediff h, Shape expected)
            {
                string owner = h.def.modContentPack?.PackageId;
                bool nativeOwner = string.Equals(owner, "ludeon.rimworld", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(owner, "ludeon.rimworld.odyssey", StringComparison.OrdinalIgnoreCase);
                Type expectedClass = NativeType(expected.HediffClass);
                if (!nativeOwner || h.GetType() != expectedClass || h.def.hediffClass != expectedClass)
                    throw new InvalidOperationException("Migration v2 unexpected registered target class/owner: " + h.def.defName + " owner=" + owner + " class=" + h.GetType().FullName);
                // Native base PostRemoved reconciles needs/abilities/aptitudes.
                // None of the pinned29 definitions declares these effects; a
                // patch adding them changes removal semantics, not just a label.
                if (h.def.chemicalNeed != null || (h.def.abilities?.Count ?? 0) != 0 || (h.def.aptitudes?.Count ?? 0) != 0
                    || (h.def.stages?.Any(s => (s.disablesNeeds?.Count ?? 0) != 0 || (s.enablesNeeds?.Count ?? 0) != 0) ?? false))
                    throw new InvalidOperationException("Migration v2 unreviewed native target removal need/ability/aptitude effects: " + h.def.defName);
                var definitionProps = h.def.comps ?? new List<HediffCompProperties>();
                var instanceComps = (h as HediffWithComps)?.comps ?? new List<HediffComp>();
                if (definitionProps.Count != expected.Props.Length || instanceComps.Count != expected.Props.Length)
                    throw new InvalidOperationException("Migration v2 target comp-count changed: " + h.def.defName);
                for (int i = 0; i < expected.Props.Length; i++)
                {
                    Type propsType = NativeType(expected.Props[i]);
                    var originalProps = (HediffCompProperties)Activator.CreateInstance(propsType);
                    Type compType = originalProps.compClass;
                    if (definitionProps[i].GetType() != propsType || definitionProps[i].compClass != compType
                        || instanceComps[i].GetType() != compType || instanceComps[i].props?.GetType() != propsType
                        || instanceComps[i].props.compClass != compType || compType?.Assembly != typeof(Hediff).Assembly)
                        throw new InvalidOperationException("Migration v2 unexpected native comp callback shape: " + h.def.defName + " index=" + i + " actual=" + instanceComps[i].GetType().FullName);
                    if (definitionProps[i] is HediffCompProperties_Disappears disappear
                        && (!disappear.leaveFreshWounds || !disappear.messageOnDisappear.NullOrEmpty()
                            || !disappear.letterTextOnDisappear.NullOrEmpty() || !disappear.letterLabelOnDisappear.NullOrEmpty()))
                        throw new InvalidOperationException("Migration v2 unreviewed Disappears removal side effects: " + h.def.defName);
                }
            }
            private sealed class FieldSnapshot
            {
                private readonly object owner;
                private readonly Dictionary<FieldInfo, object> values = new Dictionary<FieldInfo, object>();
                internal FieldSnapshot(object obj)
                {
                    owner = obj;
                    for (Type t = obj.GetType(); t != null && t != typeof(object); t = t.BaseType)
                        foreach (FieldInfo f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                            values.Add(f, f.GetValue(obj));
                }
                internal bool Matches()
                {
                    return values.All(pair => pair.Key.FieldType.IsValueType || pair.Key.FieldType == typeof(string)
                        ? Equals(pair.Value, pair.Key.GetValue(owner))
                        : ReferenceEquals(pair.Value, pair.Key.GetValue(owner)));
                }
            }
            private sealed class ItemSnapshot
            {
                internal readonly Thing Item;
                private readonly int count;
                private readonly bool destroyed, spawned;
                private readonly IThingHolder owner;
                private readonly Map map;
                private readonly IntVec3 position;
                internal ItemSnapshot(Thing t)
                {
                    Item = t; count = t.stackCount; destroyed = t.Destroyed; spawned = t.Spawned;
                    owner = t.ParentHolder; map = t.Map; position = t.Position;
                }
                internal bool Matches() => Item.stackCount == count && Item.Destroyed == destroyed
                    && Item.Spawned == spawned && ReferenceEquals(Item.ParentHolder, owner)
                    && ReferenceEquals(Item.Map, map) && Item.Position == position;
            }
            private sealed class Preservation
            {
                private readonly Pawn pawn;
                private readonly Hediff[] health;
                private readonly Dictionary<Hediff, BodyPartRecord> parts;
                private readonly Dictionary<Hediff, float> severities;
                private readonly List<FieldSnapshot> mechaniteFields = new List<FieldSnapshot>();
                private readonly ImmunityRecord[] immunities;
                private readonly List<FieldSnapshot> immunityFields;
                private readonly Need[] needs;
                private readonly float[] needLevels;
                private readonly Ability[] permanentAbilities, allAbilities;
                private readonly Job current;
                private readonly Job[] queued;
                private readonly List<FieldSnapshot> jobFields;
                private readonly float? focus, entropy;
                private readonly Thing[] pawnItems, mapItems;
                private readonly List<ItemSnapshot> items;

                internal Preservation(Pawn p, Hediff[] targets)
                {
                    pawn = p;
                    health = p.health.hediffSet.hediffs.Except(targets).ToArray();
                    parts = health.ToDictionary(h => h, h => h.Part);
                    severities = health.ToDictionary(h => h, h => h.Severity);
                    foreach (Hediff h in health.Where(h => h.def.defName == "FibrousMechanites" || h.def.defName == "SensoryMechanites"))
                    {
                        foreach (HediffComp comp in (h as HediffWithComps)?.comps ?? new List<HediffComp>())
                            mechaniteFields.Add(new FieldSnapshot(comp));
                    }
                    immunities = p.health.immunity.ImmunityListForReading.ToArray();
                    immunityFields = immunities.Select(i => new FieldSnapshot(i)).ToList();
                    needs = p.needs.AllNeeds.ToArray(); needLevels = needs.Select(n => n.CurLevel).ToArray();
                    focus = p.psychicEntropy?.CurrentPsyfocus; entropy = p.psychicEntropy?.EntropyValue;
                    permanentAbilities = p.abilities.abilities.ToArray();
                    allAbilities = p.abilities.AllAbilitiesForReading.ToArray();
                    current = p.CurJob;
                    queued = p.jobs?.jobQueue?.Select(q => q.job).ToArray() ?? new Job[0];
                    jobFields = queued.Concat(new[] { current }).Where(j => j != null).Distinct().Select(j => new FieldSnapshot(j)).ToList();
                    pawnItems = PawnItems(p);
                    mapItems = MapItems(p.Map);
                    items = pawnItems.Concat(mapItems).Distinct().Select(t => new ItemSnapshot(t)).ToList();
                }
                private static Thing[] PawnItems(Pawn p)
                {
                    var result = new List<Thing>();
                    if (p.inventory != null) result.AddRange(p.inventory.innerContainer);
                    if (p.equipment != null) result.AddRange(p.equipment.AllEquipmentListForReading);
                    if (p.apparel != null) result.AddRange(p.apparel.WornApparel);
                    if (p.carryTracker?.CarriedThing != null) result.Add(p.carryTracker.CarriedThing);
                    return result.ToArray();
                }
                private static Thing[] MapItems(Map map) => map == null ? new Thing[0]
                    : map.listerThings.AllThings.Where(t => t.def.category == ThingCategory.Item).ToArray();
                internal void Verify(Hediff[] removed)
                {
                    var actual = pawn.health.hediffSet.hediffs;
                    if (removed.Any(actual.Contains) || actual.Count != health.Length || health.Any(h => !actual.Contains(h) || h.Part != parts[h] || h.Severity != severities[h]))
                        throw new InvalidOperationException("Migration v2 non-target Hediff identity/Part/severity changed, target remains or callback added health state.");
                    if (mechaniteFields.Any(s => !s.Matches()) || !pawn.health.immunity.ImmunityListForReading.SequenceEqual(immunities) || immunityFields.Any(s => !s.Matches()))
                        throw new InvalidOperationException("Migration v2 preserved native mechanite comp/tend/disappear/immunity progress changed.");
                    if (!pawn.needs.AllNeeds.SequenceEqual(needs) || needs.Where((n, i) => n.CurLevel != needLevels[i]).Any()
                        || pawn.psychicEntropy?.CurrentPsyfocus != focus || pawn.psychicEntropy?.EntropyValue != entropy)
                        throw new InvalidOperationException("Migration v2 preserved needs/energy/focus/entropy changed.");
                    if (!pawn.abilities.abilities.SequenceEqual(permanentAbilities) || !pawn.abilities.AllAbilitiesForReading.SequenceEqual(allAbilities))
                        throw new InvalidOperationException("Migration v2 preserved permanent/temporary ability objects changed.");
                    if (!ReferenceEquals(pawn.CurJob, current) || !(pawn.jobs?.jobQueue?.Select(q => q.job).SequenceEqual(queued) ?? queued.Length == 0) || jobFields.Any(s => !s.Matches()))
                        throw new InvalidOperationException("Migration v2 preserved current/queued job object, ID, target or fields changed.");
                    if (!PawnItems(pawn).SequenceEqual(pawnItems) || !MapItems(pawn.Map).SequenceEqual(mapItems) || items.Any(s => !s.Matches()))
                        throw new InvalidOperationException("Migration v2 item identity/count/owner/position changed or an unapproved refund item appeared.");
                }
            }
            internal static bool Apply(Pawn pawn)
            {
                if (pawn.Dead || pawn.Destroyed || pawn.health?.hediffSet == null || pawn.health.immunity == null || pawn.abilities == null || pawn.needs == null) return false;
                Comp_TWLK_Tiantu state = pawn.TryGetComp<Comp_TWLK_Tiantu>();
                if (state == null || state.healthPolicyMigrationFailed || state.healthPolicyMigrationVersion != 1) return false;
                var resolved = Shapes.Select(pair => new Resolved { Def = DefDatabase<HediffDef>.GetNamedSilentFail(pair.Key), Shape = pair.Value }).Where(x => x.Def != null).ToArray();
                Hediff[] targets = pawn.health.hediffSet.hediffs.Where(h => resolved.Any(x => ReferenceEquals(h.def, x.Def))).ToArray();
                // Validate every target before the first removal; unfamiliar native
                // or mod-injected removal callbacks fail-stop at version1.
                foreach (Hediff h in targets) ValidateShape(h, resolved.First(x => ReferenceEquals(h.def, x.Def)).Shape);
                if (targets.Length == 0)
                {
                    // No native removal/callback runs: do not scan map items or
                    // build preservation snapshots for an ordinary new pawn.
                    state.healthPolicyMigrationFailed = true;
                    state.healthPolicyMigrationVersion = 2;
                    state.healthPolicyMigrationFailed = false;
                    Log.Message("[TWLK] Health migration v2 completed pawn=" + pawn.ThingID + " exactNativeDiseaseOrVacuum=0; no mutation/snapshot/map scan");
                    return true;
                }
                // A native incapacity transition can drop a carried item; defer
                // before any mutation until the real owner has put it down.
                if (targets.Length != 0 && pawn.carryTracker?.CarriedThing != null) return false;
                var preserve = new Preservation(pawn, targets);
                state.healthPolicyMigrationFailed = true;
                foreach (Hediff h in targets)
                    if (pawn.health.hediffSet.hediffs.Contains(h)) pawn.health.RemoveHediff(h);
                preserve.Verify(targets);
                state.healthPolicyMigrationVersion = 2;
                state.healthPolicyMigrationFailed = false;
                Log.Message("[TWLK] Health migration v2 completed pawn=" + pawn.ThingID + " exactNativeDiseaseOrVacuum=" + targets.Length + " refunds=0; no initialization/part restore");
                return true;
            }
        }

    }

    public sealed class TWLK_HealthMigrationGameComponent : GameComponent
    {
        private readonly Game owner;
        public TWLK_HealthMigrationGameComponent(Game game) { owner = game; }
        public override void FinalizeInit() => LongEventHandler.ExecuteWhenFinished(() =>
            TWLK_TiantuHealthMigration.LoadReferenceBarrier(owner));
        public override void LoadedGame() => LongEventHandler.ExecuteWhenFinished(() =>
            TWLK_TiantuHealthMigration.LoadReferenceBarrier(owner));
        // O(1) empty pending lookup, never a pawn/map/world scan or per-pawn tick.
        // Handles paused games and objects registered after finalization.
        public override void GameComponentUpdate() => TWLK_TiantuHealthMigration.Drain(owner);
    }

    [HarmonyPatch(typeof(Pawn_HealthTracker), nameof(Pawn_HealthTracker.Notify_Resurrected))]
    public static class TWLK_HealthMigrationResurrectionRegistration
    {
        public static void Postfix(Pawn_HealthTracker __instance) => TWLK_TiantuHealthMigration.Register(
            TWLK_TiantuImmunityUtility.GetPawnFromHealthTracker(__instance));
    }
}
