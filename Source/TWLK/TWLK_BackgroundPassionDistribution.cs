using RimWorld;
using Verse;

namespace TWLK
{
    internal static class TWLK_BackgroundPassionDistribution
    {
        // Called only inside the existing seven ordinary-profile guard, after
        // BackgroundPassionRestoration has restored explicit native/HAR passions.
        internal static void Apply(Pawn pawn)
        {
            if (pawn.story == null || pawn.skills == null) return;
            Apply(pawn, pawn.story.Childhood);
            Apply(pawn, pawn.story.Adulthood);
        }

        private static void Apply(Pawn pawn, BackstoryDef background)
        {
            if (background == null) return;
            foreach (string name in TWLK_BackgroundPassionPreferences.Skills(background.defName))
            {
                SkillDef def = DefDatabase<SkillDef>.GetNamedSilentFail(name);
                if (def == null) continue;
                SkillRecord skill = pawn.skills.GetSkill(def);
                Passion floor = (Passion)TWLK_OrdinaryRoleDistribution.BackgroundPassionFloor(
                    pawn.thingIDNumber, background.defName, name);
                if ((int)skill.passion < (int)floor) skill.passion = floor;
            }
        }
    }
}
