using System;
using System.Collections.Generic;
using System.Reflection;
using RimWorld;
using Verse;

namespace TWLK
{
    // Author-declared additional operating years for one ordinary backstory.
    // This is data only. The lifecycle package stays the single age implementation;
    // nothing here writes pawn age, ticks, skills or saved state.
    public sealed class TWLK_TiantuBackgroundAgeExtension : DefModExtension
    {
        public int additionalOperatingYears;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (additionalOperatingYears != 0 && additionalOperatingYears != 100 && additionalOperatingYears != 200)
                yield return "Background additionalOperatingYears must be 0, 100 or 200.";
        }
    }

    // Read-only cross-package audit. The lifecycle helper owns the mapping
    // (TWLK_TiantuLifecycleGeneration.BackgroundBonusYears) and reads only
    // pawn.story.Childhood; this class only reports when the author data in
    // BackstoryDefs and that implementation disagree, or when a declared
    // background is not in the Childhood slot and therefore could never fire.
    [StaticConstructorOnStartup]
    public static class TWLK_TiantuBackgroundAgeContract
    {
        public const int Version = 1;
        public const string LifecycleTypeName = "TWLK.TWLK_TiantuLifecycleGeneration";
        private static readonly MethodInfo Mapping = FindMapping();
        private static readonly bool audited = AuditOnce();

        public static bool LifecyclePresent => Mapping != null;
        public static bool Audited => audited;

        public static int DeclaredYears(BackstoryDef story)
        {
            TWLK_TiantuBackgroundAgeExtension extension =
                story?.GetModExtension<TWLK_TiantuBackgroundAgeExtension>();
            return extension?.additionalOperatingYears ?? 0;
        }

        public static int ImplementedYears(string defName)
        {
            return Mapping == null ? -1 : (int)Mapping.Invoke(null, new object[] { defName });
        }

        // Empty list means the declared data and the lifecycle implementation agree.
        // A missing lifecycle type is reported as a problem, but the caller decides
        // whether that is a warning (background-only build) or an error (integration).
        public static List<string> Verify()
        {
            var problems = new List<string>();
            if (Mapping == null)
            {
                problems.Add("lifecycle type " + LifecycleTypeName
                    + " is not present in this assembly; declared background ages cannot be enforced here.");
                return problems;
            }
            foreach (BackstoryDef story in DefDatabase<BackstoryDef>.AllDefs)
            {
                if (story == null) continue;
                int declared = DeclaredYears(story);
                int implemented = ImplementedYears(story.defName);
                if (declared != 0)
                {
                    if (story.slot != BackstorySlot.Childhood)
                        problems.Add(story.defName + ": declared " + declared
                            + " operating years but slot is " + story.slot
                            + "; the lifecycle only reads the final Childhood.");
                    if (implemented != declared)
                        problems.Add(story.defName + ": declared " + declared
                            + " operating years but lifecycle implements " + implemented + ".");
                }
                else if (implemented != 0)
                {
                    problems.Add(story.defName + ": no declared operating years but lifecycle implements "
                        + implemented + ".");
                }
            }
            return problems;
        }

        private static MethodInfo FindMapping()
        {
            Type type = typeof(TWLK_TiantuBackgroundAgeContract).Assembly
                .GetType(LifecycleTypeName, false);
            return type?.GetMethod("BackgroundBonusYears", BindingFlags.Public | BindingFlags.Static,
                null, new[] { typeof(string) }, null);
        }

        private static bool AuditOnce()
        {
            try
            {
                List<string> problems = Verify();
                if (problems.Count == 0) return true;
                if (!LifecyclePresent)
                {
                    Log.Warning("[TWLK] Background age contract: " + problems[0]);
                    return false;
                }
                foreach (string problem in problems)
                    Log.Error("[TWLK] Background age contract mismatch: " + problem);
            }
            catch (Exception exception)
            {
                Log.Error("[TWLK] Background age contract audit failed: " + exception);
            }
            return false;
        }
    }
}
