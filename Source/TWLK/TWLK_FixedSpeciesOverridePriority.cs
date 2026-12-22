using System;
using System.Collections.Generic;
using System.Collections;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace TWLK
{
    // Fixed species definitions have precedence over biological overwrite state.
    // This changes override links, not gene membership or native Active age/mutant gates.
    public static class TWLK_FixedSpeciesOverridePriority
    {
        public static bool MayOverride(Gene gene, Gene overriding)
        {
            if (Scribe.mode != LoadSaveMode.Inactive || gene == null || TWLK_FixedSpeciesOverrideLoadState.IsPending(gene.pawn) || !TWLK_FixedSpeciesGenes.IsInitializedTiantu(gene.pawn) ||
                !TWLK_FixedSpeciesGenes.IsOwnedGene(gene.def) || overriding == null) return true;
            // Native duplicate entries may exist in old saves. Permit one copy to
            // suppress another of the same fixed definition, never a foreign gene.
            return overriding != gene && overriding.def == gene.def &&
                TWLK_FixedSpeciesGenes.IsOwnedGene(overriding.def);
        }

        public static bool Repair(Pawn_GeneTracker tracker)
        {
            Pawn pawn = tracker?.pawn;
            if (!TWLK_FixedSpeciesGenes.IsInitializedTiantu(pawn)) return false;
            List<Gene> genes = tracker.GenesListForReading;
            Dictionary<GeneDef, Gene> canonical = new Dictionary<GeneDef, Gene>();
            bool changed = false;
            for (int i = 0; i < genes.Count; i++)
            {
                Gene gene = genes[i];
                if (!TWLK_FixedSpeciesGenes.IsOwnedGene(gene?.def)) continue;
                if (!canonical.TryGetValue(gene.def, out Gene first))
                {
                    canonical.Add(gene.def, gene);
                    if (gene.overriddenByGene != null) { gene.OverrideBy(null); changed = true; }
                }
                else if (gene.overriddenByGene != first)
                {
                    gene.OverrideBy(first);
                    changed = true;
                }
            }
            foreach (KeyValuePair<GeneDef, Gene> fixedGene in canonical)
            {
                for (int i = 0; i < genes.Count; i++)
                {
                    Gene other = genes[i];
                    if (other?.def == null || TWLK_FixedSpeciesGenes.IsOwnedGene(other.def) ||
                        !fixedGene.Key.ConflictsWith(other.def)) continue;
                    if (other.overriddenByGene != fixedGene.Value)
                    {
                        other.OverrideBy(fixedGene.Value);
                        changed = true;
                    }
                }
            }
            // SkinColor is inherited from Core GeneSkinColorMelanin; merely fixing
            // Active would leave a color already assigned by the old xenogene behind.
            foreach (KeyValuePair<GeneDef, Gene> fixedGene in canonical)
            {
                if (!fixedGene.Key.skinColorBase.HasValue || !fixedGene.Value.Active || pawn.story == null) continue;
                var expectedColor = TWLK_TiantuColorPolicy.LockedAppearance(pawn)?.skinColor ?? fixedGene.Key.skinColorBase.Value;
                if (SkinColorBaseField != null && !Equals(SkinColorBaseField.GetValue(pawn.story), expectedColor))
                {
                    pawn.story.SkinColorBase = expectedColor;
                    changed = true;
                }
            }
            if (changed) Refresh(pawn, tracker);
            return changed;
        }

        private static void AddStats(HashSet<StatDef> result, List<StatModifier> values)
        {
            if (values == null) return;
            foreach (StatModifier value in values) if (value?.stat != null) result.Add(value.stat);
        }

        private static readonly FieldInfo SkinColorBaseField = AccessTools.Field(typeof(Pawn_StoryTracker), "skinColorBase");
        private static readonly MethodInfo RecacheNeeds = AccessTools.Method(typeof(Pawn_GeneTracker), "RecacheNeeds");

        private static void Refresh(Pawn pawn, Pawn_GeneTracker tracker)
        {
            // Do not call Notify_GenesChanged: it can reroll colors/head/body and
            // replays unrelated appearance assignment. Use only cache invalidation.
            RecacheNeeds?.Invoke(tracker, null);
            pawn.story?.traits?.RecalculateSuppression();
            pawn.needs?.AddOrRemoveNeedsAsAppropriate();
            pawn.health?.hediffSet?.DirtyCache();
            pawn.skills?.DirtyAptitudes();
            pawn.Notify_DisabledWorkTypesChanged();
            HashSet<StatDef> stats = new HashSet<StatDef>();
            foreach (Gene gene in tracker.GenesListForReading)
            {
                AddStats(stats, gene.def.statFactors);
                AddStats(stats, gene.def.statOffsets);
                if (gene.def.conditionalStatAffecters != null)
                    foreach (ConditionalStatAffecter affecter in gene.def.conditionalStatAffecters)
                    { AddStats(stats, affecter.statFactors); AddStats(stats, affecter.statOffsets); }
            }
            foreach (StatDef stat in stats) stat.Worker.ClearCacheForThing(pawn);
            foreach (string field in new[] { "cachedDamageFactors", "cachedAddictionChanceFactors" })
                (AccessTools.Field(typeof(Pawn_GeneTracker), field)?.GetValue(tracker) as IDictionary)?.Clear();
            foreach (string field in new[] { "cachedGenesAffectAge", "cachedHasCustomXenotype", "cachedCustomXenotype",
                "cachedTattoosVisible", "cachedWaterCellCost" })
                AccessTools.Field(typeof(Pawn_GeneTracker), field)?.SetValue(tracker, null);
            AccessTools.Field(typeof(Pawn_GeneTracker), "hasCachedWaterCost")?.SetValue(tracker, false);
            pawn.Drawer?.renderer?.SetAllGraphicsDirty();
        }
    }

    [HarmonyPatch(typeof(Gene), nameof(Gene.OverrideBy))]
    internal static class TWLK_Patch_FixedSpecies_OverrideEntry
    {
        private static bool Prefix(Gene __instance, Gene overriddenBy) =>
            TWLK_FixedSpeciesOverridePriority.MayOverride(__instance, overriddenBy);
    }

    [HarmonyPatch(typeof(Pawn_GeneTracker), "CheckForOverrides")]
    internal static class TWLK_Patch_FixedSpecies_OverridePriority
    {
        private static void Postfix(Pawn_GeneTracker __instance)
        {
            // Never interpret unresolved Scribe links as a gameplay conflict.
            if (Scribe.mode == LoadSaveMode.Inactive && !TWLK_FixedSpeciesOverrideLoadState.IsPending(__instance.pawn))
                TWLK_FixedSpeciesOverridePriority.Repair(__instance);
        }
    }

    // Native appearance handling can select an old xenogene after CheckForOverrides.
    // Run once after that native method completes, never in its internal loops.
    [HarmonyPatch(typeof(Pawn_GeneTracker), "Notify_GenesChanged")]
    internal static class TWLK_Patch_FixedSpecies_OverrideAppearanceFinished
    {
        private static void Postfix(Pawn_GeneTracker __instance)
        {
            if (Scribe.mode == LoadSaveMode.Inactive && !TWLK_FixedSpeciesOverrideLoadState.IsPending(__instance.pawn))
                TWLK_FixedSpeciesOverridePriority.Repair(__instance);
        }
    }
    // A load-scoped set is drained only after maps and Game.FinalizeInit complete.
    // Init/ForceStop clear it, so failed and same-process replacement loads cannot
    // leave callbacks holding or mutating a pawn from the previous load.
    internal static class TWLK_FixedSpeciesOverrideLoadState
    {
        private static readonly HashSet<Pawn> pending = new HashSet<Pawn>();
        private static Game owner;
        internal static bool IsPending(Pawn pawn) => pawn != null && pending.Contains(pawn);
        internal static void Add(Pawn pawn)
        {
            if (pending.Count == 0) owner = Current.Game;
            pending.Add(pawn);
        }
        internal static void Clear() { pending.Clear(); owner = null; }
        internal static void Finish(Game game)
        {
            Pawn[] pawns = new Pawn[pending.Count];
            pending.CopyTo(pawns);
            Game expected = owner;
            Clear();
            if (Scribe.mode != LoadSaveMode.Inactive || expected == null || expected != game || expected != Current.Game) return;
            foreach (Pawn pawn in pawns) TWLK_FixedSpeciesOverridePriority.Repair(pawn?.genes);
        }
    }

    [HarmonyPatch(typeof(Pawn), nameof(Pawn.ExposeData))]
    internal static class TWLK_Patch_FixedSpecies_OverrideLoad
    {
        private static void Postfix(Pawn __instance)
        {
            if (Scribe.mode == LoadSaveMode.PostLoadInit && TWLK_FixedSpeciesGenes.IsTiantu(__instance))
                TWLK_FixedSpeciesOverrideLoadState.Add(__instance);
        }
    }

    [HarmonyPatch(typeof(Game), nameof(Game.FinalizeInit))]
    internal static class TWLK_Patch_FixedSpecies_OverrideLoadFinished
    {
        private static void Postfix(Game __instance) => TWLK_FixedSpeciesOverrideLoadState.Finish(__instance);
    }

    [HarmonyPatch(typeof(ScribeLoader), nameof(ScribeLoader.InitLoading))]
    internal static class TWLK_Patch_FixedSpecies_OverrideLoadStarted
    {
        private static void Prefix() => TWLK_FixedSpeciesOverrideLoadState.Clear();
    }

    [HarmonyPatch(typeof(ScribeLoader), nameof(ScribeLoader.ForceStop))]
    internal static class TWLK_Patch_FixedSpecies_OverrideLoadStopped
    {
        private static void Prefix() => TWLK_FixedSpeciesOverrideLoadState.Clear();
    }
    [HarmonyPatch(typeof(TWLK_TiantuProfiles), nameof(TWLK_TiantuProfiles.InitializeNewPawn), new[] { typeof(Pawn), typeof(TWLK_TiantuGenerationOrigin) })]
    internal static class TWLK_Patch_FixedSpecies_OverrideInitialized
    {
        private static void Postfix(Pawn pawn)
        {
            if (Scribe.mode == LoadSaveMode.Inactive && !TWLK_FixedSpeciesOverrideLoadState.IsPending(pawn))
                TWLK_FixedSpeciesOverridePriority.Repair(pawn?.genes);
        }
    }
}
