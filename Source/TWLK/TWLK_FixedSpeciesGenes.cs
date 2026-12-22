using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace TWLK
{
    // The list mirrors the race restriction, not the TWLK_ namespace as a whole:
    // unrelated mods and shared vanilla genes must not be captured by this policy.
    public static class TWLK_FixedSpeciesGenes
    {
        private static readonly HashSet<string> OwnedGenes = new HashSet<string>(StringComparer.Ordinal)
        {
            "TWLK_Gene_CoolWhiteSkin", "TWLK_Gene_TiantuPersonalityCore",
            "TWLK_Gene_BionicFrame", "TWLK_Gene_PowerCore",
            "TWLK_Gene_TiantuExternalStructure", "TWLK_Gene_CrystalSensorHorns",
            "TWLK_Gene_PowerCoreAutoRepairInterface", "TWLK_Gene_PainSimulationSystem",
            "TWLK_Gene_AbnormalImmunityStructure", "TWLK_Gene_MemoryFragmentEcho",
            "TWLK_Gene_TrustAnchorDependency", "TWLK_Gene_HighEnergyCore",
            "TWLK_Gene_HeatSensitiveCore", "TWLK_Gene_ReproductiveFunctionLocked"
        };

        public static bool IsOwnedGene(GeneDef def) => def != null && OwnedGenes.Contains(def.defName);
        public static bool IsTiantu(Pawn pawn) => TWLK_TiantuProfiles.Race(pawn) != null;
        public static bool IsInitializedTiantu(Pawn pawn) => IsTiantu(pawn) &&
            pawn.TryGetComp<Comp_TWLK_Tiantu>()?.initialized == true;
        public static bool IsOwnedXenotype(XenotypeDef def) => def != null &&
            (def.defName == "TWLK_Tiantu" || def.defName == "TWLK_TiantuXenotype");
    }

    // Prevent new direct additions to other races without touching shared vanilla genes.
    // Old Scribe references remain deserializable; a separate legacy-load migration
    // removes only recognized TWLK identity contamination from non-Tiantu pawns.
    [HarmonyPatch(typeof(Pawn_GeneTracker), nameof(Pawn_GeneTracker.AddGene),
        new Type[] { typeof(GeneDef), typeof(bool) })]
    internal static class TWLK_Patch_FixedSpecies_AddGene
    {
        private static bool Prefix(Pawn_GeneTracker __instance, GeneDef geneDef, ref Gene __result)
        {
            if (TWLK_FixedSpeciesGenes.IsOwnedGene(geneDef))
            {
                if (TWLK_FixedSpeciesGenes.IsTiantu(__instance.pawn)) return true;
            }
            else
            {
                // Allow shared genes unless they conflict with an actual fixed identity gene.
                if (!TWLK_FixedSpeciesGenes.IsInitializedTiantu(__instance.pawn) || geneDef == null)
                    return true;
                foreach (Gene existing in __instance.GenesListForReading)
                    if (TWLK_FixedSpeciesGenes.IsOwnedGene(existing.def) && geneDef.ConflictsWith(existing.def))
                    {
                        __result = null;
                        return false;
                    }
                return true;
            }
            __result = null;
            return false;
        }
    }

    [HarmonyPatch(typeof(Pawn_GeneTracker), nameof(Pawn_GeneTracker.SetXenotype))]
    internal static class TWLK_Patch_FixedSpecies_SetXenotype
    {
        private static bool Prefix(Pawn_GeneTracker __instance, XenotypeDef xenotype) =>
            TWLK_FixedSpeciesGenes.IsInitializedTiantu(__instance.pawn) ? false :
            !TWLK_FixedSpeciesGenes.IsOwnedXenotype(xenotype) || TWLK_FixedSpeciesGenes.IsTiantu(__instance.pawn);
    }

    [HarmonyPatch(typeof(Pawn_GeneTracker), nameof(Pawn_GeneTracker.RemoveGene))]
    internal static class TWLK_Patch_FixedSpecies_RemoveGene
    {
        private static bool Prefix(Pawn_GeneTracker __instance, Gene gene) =>
            !TWLK_FixedSpeciesGenes.IsInitializedTiantu(__instance.pawn) ||
            !TWLK_FixedSpeciesGenes.IsOwnedGene(gene?.def);
    }

    [HarmonyPatch(typeof(Pawn_GeneTracker), nameof(Pawn_GeneTracker.SetXenotypeDirect))]
    internal static class TWLK_Patch_FixedSpecies_SetXenotypeDirect
    {
        private static bool Prefix(Pawn_GeneTracker __instance, XenotypeDef xenotype) =>
            TWLK_FixedSpeciesGenes.IsInitializedTiantu(__instance.pawn) ? false :
            !TWLK_FixedSpeciesGenes.IsOwnedXenotype(xenotype) || TWLK_FixedSpeciesGenes.IsTiantu(__instance.pawn);
    }

    [HarmonyPatch(typeof(TraitSet), nameof(TraitSet.GainTrait))]
    internal static class TWLK_Patch_FixedSpecies_GainTrait
    {
        private static bool Prefix(Pawn ___pawn, Trait trait) =>
            trait?.def?.defName != "TWLK_BionicBody" || TWLK_FixedSpeciesGenes.IsTiantu(___pawn);
    }
}
