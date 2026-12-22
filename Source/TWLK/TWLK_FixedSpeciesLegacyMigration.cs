using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace TWLK
{
    // Only old foreign-race contamination is migrated. Identity definitions and old
    // items stay loadable; an actual Tiantu is never reinitialized by this migration.
    public static class TWLK_FixedSpeciesLegacyMigration
    {
        private static readonly Dictionary<Pawn, Game> Pending = new Dictionary<Pawn, Game>();
        private static readonly FieldInfo HairColor = AccessTools.Field(typeof(Pawn_StoryTracker), "hairColor");
        private static readonly FieldInfo SkinColorBase = AccessTools.Field(typeof(Pawn_StoryTracker), "skinColorBase");

        internal static void BeginLoad() => Pending.Clear();

        internal static void Collect(Pawn pawn)
        {
            if (Scribe.mode == LoadSaveMode.PostLoadInit && pawn != null && Current.Game != null &&
                !TWLK_FixedSpeciesGenes.IsTiantu(pawn))
                Pending[pawn] = Current.Game;
        }

        internal static void CompleteLoad(Game game)
        {
            // Remove before processing: a failed native notification cannot leave
            // stale pawns queued for another game or poison a same-process reload.
            var entries = Pending.Where(entry => ReferenceEquals(entry.Value, game)).Select(entry => entry.Key).ToArray();
            Pending.Clear();
            foreach (Pawn pawn in entries)
            {
                try { Migrate(pawn); }
                catch (Exception error)
                {
                    Log.Error("[TWLK] Foreign identity migration failed for pawn ID " + pawn.thingIDNumber +
                        "; any unremoved contamination remains eligible on the next load. " + error);
                }
            }
        }

        // Public for a native fixture to exercise the same migration after loading.
        // Idempotence is derived from actual contents, not a save flag that could
        // prevent a later independently introduced contamination from being fixed.
        public static bool Migrate(Pawn pawn)
        {
            if (pawn == null || TWLK_FixedSpeciesGenes.IsTiantu(pawn)) return false;
            var genes = pawn.genes?.GenesListForReading.Where(g => TWLK_FixedSpeciesGenes.IsOwnedGene(g.def)).ToArray()
                ?? new Gene[0];
            var traits = pawn.story?.traits?.allTraits.Where(t => IsContaminatedTrait(t)).ToArray() ?? new Trait[0];
            bool resetIdentity = TWLK_FixedSpeciesGenes.IsOwnedXenotype(pawn.genes?.Xenotype);
            if (genes.Length == 0 && traits.Length == 0 && !resetIdentity) return false;

            // Current project identity GeneDefs use vanilla Gene. A third-party
            // subclass may mutate health/equipment in PostRemove; do not guess how
            // to reverse it under a promise of preserving the pawn's personal data.
            if (genes.Any(g => g.GetType() != typeof(Gene)))
            {
                Log.Warning("[TWLK] Foreign identity migration retained pawn ID " + pawn.thingIDNumber +
                    ": an identity gene has a third-party Gene subclass; explicit compatibility is required.");
                return false;
            }
            if (pawn.story != null && (HairColor == null || SkinColorBase == null))
                throw new MissingFieldException("Pawn_StoryTracker raw colour fields required for lossless migration");

            var skillState = pawn.skills?.skills.Select(s => new SkillState(s)).ToArray() ?? new SkillState[0];
            object hair = pawn.story == null ? null : HairColor.GetValue(pawn.story);
            object skin = pawn.story == null ? null : SkinColorBase.GetValue(pawn.story);
            var skinOverride = pawn.story?.skinColorOverride;
            var retainedAbilityObjects = RetainedAbilityObjects(pawn, genes, traits);
            if (HasAmbiguousDirectAbility(pawn, genes, traits, retainedAbilityObjects))
            {
                Log.Warning("[TWLK] Foreign identity migration retained pawn ID " + pawn.thingIDNumber +
                    ": a modified identity definition grants a direct-tracker ability with unrecorded provenance; explicit compatibility is required.");
                return false;
            }
            try
            {
                // Remove contaminated trait objects, including orphan sourceGene
                // references and suppressed traits. Detach first: RemoveTrait's
                // native implementation otherwise also removes its source Gene,
                // which might be a legitimate shared gene on an old polluted save.
                foreach (Trait trait in traits)
                {
                    Gene source = trait.sourceGene, suppressor = trait.suppressedByGene;
                    bool suppressed = trait.suppressedByTrait;
                    trait.sourceGene = null;
                    trait.suppressedByGene = null;
                    trait.suppressedByTrait = false;
                    try { pawn.story.traits.RemoveTrait(trait, unsuppressConflicts: true); }
                    finally
                    {
                        if (pawn.story.traits.allTraits.Contains(trait))
                        {
                            trait.sourceGene = source;
                            trait.suppressedByGene = suppressor;
                            trait.suppressedByTrait = suppressed;
                        }
                    }
                }
                foreach (Gene gene in genes) pawn.genes.RemoveGene(gene);
                if (resetIdentity)
                {
                    pawn.genes.SetXenotypeDirect(XenotypeDefOf.Baseliner);
                    // Direct changes only identity metadata and leaves iconDef.
                    // Clear it only after replacing this old owned identity.
                    if (pawn.genes.Xenotype == XenotypeDefOf.Baseliner) pawn.genes.iconDef = null;
                }
                pawn.story?.traits?.RecalculateSuppression();
                return true;
            }
            finally
            {
                // Native removal can alter passions and colours. Preserve personal
                // saved values using raw fields: getters can roll a new skin gene
                // or return a corpse-tinted hair colour, neither belongs in migration.
                foreach (SkillState state in skillState) state.Restore();
                if (pawn.story != null)
                {
                    HairColor.SetValue(pawn.story, hair);
                    SkinColorBase.SetValue(pawn.story, skin);
                    pawn.story.skinColorOverride = skinOverride;
                }
                if (pawn.abilities != null)
                {
                    foreach (Ability ability in retainedAbilityObjects)
                    {
                        pawn.abilities.abilities.RemoveAll(a => a.def == ability.def && !ReferenceEquals(a, ability));
                        if (!pawn.abilities.abilities.Contains(ability)) pawn.abilities.abilities.Add(ability);
                    }
                    pawn.abilities.Notify_TemporaryAbilitiesChanged();
                }
                pawn.skills?.DirtyAptitudes();
            }
        }

        private static bool IsContaminatedTrait(Trait trait) => trait != null &&
            (trait.def?.defName == "TWLK_BionicBody" || TWLK_FixedSpeciesGenes.IsOwnedGene(trait.sourceGene?.def));

        private static bool HasAmbiguousDirectAbility(Pawn pawn, Gene[] genes, Trait[] traits, Ability[] retained)
        {
            if (pawn.abilities == null) return false;
            var removedDefinitions = new HashSet<AbilityDef>();
            foreach (Gene gene in genes)
                if (gene.def.abilities != null) removedDefinitions.UnionWith(gene.def.abilities);
            foreach (Trait trait in traits)
                if (trait.CurrentData.abilities != null) removedDefinitions.UnionWith(trait.CurrentData.abilities);
            return pawn.abilities.abilities.Any(a => removedDefinitions.Contains(a.def) && !retained.Contains(a));
        }

        private static Ability[] RetainedAbilityObjects(Pawn pawn, Gene[] removedGenes, Trait[] removedTraits)
        {
            if (pawn.abilities == null) return new Ability[0];
            var removedGeneSet = new HashSet<Gene>(removedGenes);
            var removedTraitSet = new HashSet<Trait>(removedTraits);
            var retainedDefinitions = new HashSet<AbilityDef>();
            if (pawn.genes != null)
                foreach (Gene gene in pawn.genes.GenesListForReading)
                    if (!removedGeneSet.Contains(gene) && gene.def.abilities != null)
                        retainedDefinitions.UnionWith(gene.def.abilities);
            if (pawn.story?.traits != null)
                foreach (Trait trait in pawn.story.traits.allTraits)
                    if (!removedTraitSet.Contains(trait) && trait.CurrentData.abilities != null)
                        retainedDefinitions.UnionWith(trait.CurrentData.abilities);
            // Keep the original Ability object (and charges/cooldown), not a fresh
            // GainAbility instance, when native removal clears a shared definition.
            return pawn.abilities.abilities.Where(a => retainedDefinitions.Contains(a.def)).ToArray();
        }

        private sealed class SkillState
        {
            private readonly SkillRecord skill;
            private readonly int level;
            private readonly Passion passion;
            private readonly float xp, midnight;
            internal SkillState(SkillRecord skill)
            {
                this.skill = skill; level = skill.levelInt; passion = skill.passion;
                xp = skill.xpSinceLastLevel; midnight = skill.xpSinceMidnight;
            }
            internal void Restore()
            {
                skill.levelInt = level; skill.passion = passion;
                skill.xpSinceLastLevel = xp; skill.xpSinceMidnight = midnight;
            }
        }
    }

    [HarmonyPatch(typeof(ScribeLoader), nameof(ScribeLoader.InitLoading))]
    internal static class TWLK_Patch_ForeignIdentityBeginLoad
    {
        private static void Prefix() => TWLK_FixedSpeciesLegacyMigration.BeginLoad();
    }
    [HarmonyPatch(typeof(ScribeLoader), nameof(ScribeLoader.ForceStop))]
    internal static class TWLK_Patch_ForeignIdentityAbortLoad
    {
        private static void Prefix() => TWLK_FixedSpeciesLegacyMigration.BeginLoad();
    }
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.ExposeData))]
    internal static class TWLK_Patch_ForeignIdentityCollect
    {
        private static void Postfix(Pawn __instance) => TWLK_FixedSpeciesLegacyMigration.Collect(__instance);
    }
    [HarmonyPatch(typeof(Game), nameof(Game.FinalizeInit))]
    internal static class TWLK_Patch_ForeignIdentityCompleteLoad
    {
        private static void Postfix(Game __instance) => TWLK_FixedSpeciesLegacyMigration.CompleteLoad(__instance);
    }
}
