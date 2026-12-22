using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace TWLK
{
    // Explicitly reviewed vanilla personal-expression genes. This is not a
    // category or prefix grant: an unknown gene remains unavailable to this route.
    public static class TWLK_SharedPersonalGenePolicy
    {
        private static readonly HashSet<string> Hair = new HashSet<string>(StringComparer.Ordinal)
        {
            "Hair_SnowWhite", "Hair_InkBlack", "Hair_Gray", "Hair_DarkBlack",
            "Hair_MidBlack", "Hair_DarkReddish", "Hair_DarkSaturatedReddish", "Hair_DarkBrown",
            "Hair_ReddishBrown", "Hair_SandyBlonde", "Hair_Blonde", "Hair_Pink",
            "Hair_LightPurple", "Hair_LightBlue", "Hair_LightTeal", "Hair_LightGreen",
            "Hair_LightOrange", "Hair_BrightRed"
        };
        private static readonly HashSet<string> Personality = new HashSet<string>(StringComparer.Ordinal)
        {
            "KindInstinct", "Mood_Depressive", "Mood_Pessimist", "Mood_Optimist", "Mood_Sanguine",
            "Aggression_DeadCalm", "Aggression_Aggressive", "Aggression_HyperAggressive"
        };
        private static readonly HashSet<string> Metadata = new HashSet<string>(StringComparer.Ordinal)
        {
            "labelShortAdj", "customEffectDescriptions", "iconPath", "displayCategory", "displayOrderInCategory",
            "biostatCpx", "biostatMet", "selectionWeight", "canGenerateInGeneSet", "symbolPack",
            "marketValueFactor", "selectionWeightFactorDarkSkin", "selectionWeightCultist"
        };
        private static readonly GeneDef Neutral = new GeneDef();
        private static readonly FieldInfo[] Fields = typeof(GeneDef).GetFields(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);

        public static bool IsAllowedGene(GeneDef def)
        {
            if (def == null || (!Hair.Contains(def.defName) && !Personality.Contains(def.defName))) return false;
            if (def.geneClass != typeof(Gene) || def.biostatArc != 0 || !HasExpectedExclusions(def)) return false;
            foreach (FieldInfo field in Fields)
            {
                if (Metadata.Contains(field.Name) || field.Name == "exclusionTags") continue;
                if (Hair.Contains(def.defName) &&
                    (field.Name == "hairColorOverride" || field.Name == "randomBrightnessFactor" ||
                     field.Name == "endogeneCategory" || field.Name == "passOnDirectly")) continue;
                if (def.defName == "KindInstinct" && field.Name == "forcedTraits")
                {
                    if (def.forcedTraits == null || def.forcedTraits.Count != 1 ||
                        def.forcedTraits[0].def?.defName != "Kind" || def.forcedTraits[0].degree != 0) return false;
                    continue;
                }
                if (def.defName.StartsWith("Aggression_", StringComparison.Ordinal) &&
                    (field.Name == "socialFightChanceFactor" || field.Name == "aggroMentalBreakSelectionChanceFactor" ||
                     field.Name == "prisonBreakMTBFactor")) continue;
                object value = field.GetValue(def);
                object neutral = field.GetValue(Neutral);
                if (value is ICollection collection && collection.Count == 0 && neutral == null) continue;
                if (!Equals(value, neutral)) return false;
            }
            return !Hair.Contains(def.defName) || (def.hairColorOverride.HasValue && def.endogeneCategory == EndogeneCategory.HairColor);
        }

        private static bool HasExpectedExclusions(GeneDef def)
        {
            string[] expected;
            if (Hair.Contains(def.defName)) expected = new[] { "HairColor" };
            else if (def.defName.StartsWith("Mood_", StringComparison.Ordinal)) expected = new[] { "Mood" };
            else if (def.defName == "Aggression_DeadCalm") expected = new[] { "Aggression" };
            else if (def.defName.StartsWith("Aggression_", StringComparison.Ordinal)) expected = new[] { "Aggression", "Aggressive" };
            else expected = new string[0];
            return def.exclusionTags == null ? expected.Length == 0 :
                def.exclusionTags.Count == expected.Length && new HashSet<string>(def.exclusionTags, StringComparer.Ordinal).SetEquals(expected);
        }

        public static bool Allows(Pawn pawn, IEnumerable<GeneDef> genes)
        {
            if (!TWLK_FixedSpeciesGenes.IsTiantu(pawn) || pawn.genes == null || genes == null) return false;
            List<GeneDef> payload = genes.ToList();
            if (payload.Count == 0 || payload.Any(g => !IsAllowedGene(g))) return false;
            for (int i = 0; i < payload.Count; i++)
            {
                if (pawn.genes.GenesListForReading.Any(g => TWLK_FixedSpeciesGenes.IsOwnedGene(g.def) && payload[i].ConflictsWith(g.def))) return false;
                for (int j = i + 1; j < payload.Count; j++)
                    if (payload[i] == payload[j] || payload[i].ConflictsWith(payload[j])) return false;
            }
            return true;
        }

        public static IEnumerable<GeneDefWithType> ProjectedGenes(Pawn pawn, IEnumerable<GeneDef> payload)
        {
            foreach (Gene gene in pawn.genes.Endogenes) yield return new GeneDefWithType(gene.def, false);
            foreach (Gene gene in pawn.genes.Xenogenes)
                if (!IsAllowedGene(gene.def)) yield return new GeneDefWithType(gene.def, true);
            foreach (GeneDef gene in payload) yield return new GeneDefWithType(gene, true);
        }

        public static void SelectTarget(Xenogerm xenogerm, Pawn pawn)
        {
            FieldInfo targetField = AccessTools.Field(typeof(Xenogerm), "targetPawn");
            MethodInfo letter = AccessTools.Method(typeof(Xenogerm), "SendImplantationLetter", new[] { typeof(Pawn) });
            if (targetField?.FieldType != typeof(Pawn) || letter == null || letter.ReturnType != typeof(void))
            {
                Log.Error("[TWLK] Shared personal gene target unavailable: exact native Xenogerm members not found.");
                TWLK_FixedSpeciesGeneOperations.Reject(pawn);
                return;
            }
            Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation("TWLK_SharedPersonalGeneConfirmation".Translate(), delegate
            {
                // Confirmation windows may stay open across health, ownership or
                // payload changes. Check again before changing either target's bill.
                if (xenogerm == null || xenogerm.Destroyed || pawn == null || pawn.Destroyed ||
                    TWLK_FixedSpeciesGeneOperations.BlocksImplant(pawn, xenogerm) ||
                    !xenogerm.ValidateTarget(pawn, true))
                {
                    TWLK_FixedSpeciesGeneOperations.Reject(pawn);
                    return;
                }
                Pawn previousTarget;
                try { previousTarget = targetField.GetValue(xenogerm) as Pawn; }
                catch (Exception exception)
                {
                    Log.Error("[TWLK] Shared personal gene target read failed: " + exception);
                    TWLK_FixedSpeciesGeneOperations.Reject(pawn);
                    return;
                }
                Bill previous = previousTarget?.BillStack?.Bills?.FirstOrDefault(b => b.xenogerm == xenogerm);
                Bill created = HealthCardUtility.CreateSurgeryBill(pawn, RecipeDefOf.ImplantXenogerm, null);
                if (created == null) { TWLK_FixedSpeciesGeneOperations.Reject(pawn); return; }
                created.xenogerm = xenogerm;
                if (previous != null) previousTarget.BillStack.Delete(previous);
                targetField.SetValue(xenogerm, pawn);
                try { letter.Invoke(xenogerm, new object[] { pawn }); }
                catch (Exception exception)
                {
                    // The valid bill remains queued; reporting a missing advisory
                    // letter must not pretend that its scheduling was rolled back.
                    Log.Error("[TWLK] Shared personal gene bill queued but native advisory letter failed: " + exception);
                }
            }, destructive: true));
        }

        public static void Implant(Pawn pawn, Xenogerm xenogerm)
        {
            // Qualifications have already been checked before every native consuming
            // stage. Preserve all fixed/unknown genes and the species identity;
            // only replace the previous personal-expression xenogenes.
            foreach (Gene gene in pawn.genes.Xenogenes.Where(g => IsAllowedGene(g.def)).ToList())
                pawn.genes.RemoveGene(gene);
            foreach (GeneDef def in xenogerm.GeneSet.GenesListForReading)
                pawn.genes.AddGene(def, true);
            GeneUtility.UpdateXenogermReplication(pawn);
        }
    }

    [HarmonyPatch(typeof(GeneUtility), nameof(GeneUtility.MetabolismAfterImplanting))]
    internal static class TWLK_SharedPersonalGeneMetabolism
    {
        private static bool Prefix(Pawn pawn, GeneSet geneSet, ref int __result)
        {
            if (!TWLK_SharedPersonalGenePolicy.Allows(pawn, geneSet?.GenesListForReading)) return true;
            __result = TWLK_SharedPersonalGenePolicy.ProjectedGenes(pawn, geneSet.GenesListForReading)
                .ToList().NonOverriddenGenes().Sum(g => g.biostatMet);
            return false;
        }
    }
}
