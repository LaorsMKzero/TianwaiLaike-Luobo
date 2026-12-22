using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace TWLK
{
    public static class TWLK_TiantuPurityUtility
    {
        public static void ApplyGenes(Pawn pawn, TWLK_TiantuRaceExtension race,
            TWLK_TiantuCharacterDef character, TWLK_TiantuAppearanceDef appearance)
        {
            if (pawn.genes == null || race.xenotype == null) return;

            HashSet<GeneDef> genes = new HashSet<GeneDef>(race.xenotype.genes);
            if (character != null) genes.UnionWith(character.additionalGenes);
            if (appearance != null)
            {
                foreach (TWLK_TiantuGeneReplacement replacement in appearance.geneReplacements)
                {
                    genes.Remove(replacement.original);
                    genes.Add(replacement.replacement);
                }
            }

            if (appearance?.randomSkinColor == true)
            {
                genes.RemoveWhere(gene => gene.skinColorBase.HasValue);
                genes.Add(PawnSkinColors.RandomSkinColorGene(pawn));
            }
            if (appearance?.randomHairColor == true)
            {
                genes.RemoveWhere(gene => gene.hairColorOverride.HasValue);
                UnityEngine.Color skin = genes.FirstOrDefault(gene => gene.skinColorBase.HasValue)
                    ?.skinColorBase ?? appearance.skinColor;
                pawn.story.SkinColorBase = skin;
                GeneDef hair = PawnHairColors.RandomHairColorGeneFor(pawn);
                if (hair != null) genes.Add(hair);
            }

            pawn.genes.SetXenotype(race.xenotype);
            foreach (Gene gene in pawn.genes.GenesListForReading.ToList())
                if (!genes.Contains(gene.def)) pawn.genes.RemoveGene(gene);
            foreach (GeneDef gene in genes)
                if (!pawn.genes.GenesListForReading.Any(existing => existing.def == gene))
                    pawn.genes.AddGene(gene, false);
        }
    }
}
