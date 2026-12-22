using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace TWLK
{
    // Keep retired Def objects resolvable for native save dictionaries. Only their
    // selection and research-window visibility are retired; progress is untouched.
    internal static class TWLK_LegacyResearchCompatibility
    {
        internal static bool IsRetired(ResearchProjectDef project)
        {
            return project != null && TWLK_ResearchProgression.IsRetired(project.defName);
        }

        internal static IEnumerable<MethodBase> Target(Type type, string name, Type resultType, params Type[] args)
        {
            MethodInfo method = AccessTools.Method(type, name, args);
            if (method != null && method.ReturnType == resultType)
            {
                yield return method;
            }
            else
            {
                Log.Warning("[TWLK] Retired research compatibility target unavailable: " + type.FullName + "." + name);
            }
        }
    }

    [HarmonyPatch]
    internal static class TWLK_LegacyResearchVisibleProjects
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            return TWLK_LegacyResearchCompatibility.Target(typeof(MainTabWindow_Research),
                "get_VisibleResearchProjects", typeof(List<ResearchProjectDef>), Type.EmptyTypes);
        }

        private static void Postfix(ref List<ResearchProjectDef> __result)
        {
            if (__result != null && __result.Any(TWLK_LegacyResearchCompatibility.IsRetired))
                __result = __result.Where(project => !TWLK_LegacyResearchCompatibility.IsRetired(project)).ToList();
        }
    }

    [HarmonyPatch]
    internal static class TWLK_LegacyResearchCannotStart
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            return TWLK_LegacyResearchCompatibility.Target(typeof(ResearchProjectDef),
                "get_CanStartNow", typeof(bool), Type.EmptyTypes);
        }

        private static void Postfix(ResearchProjectDef __instance, ref bool __result)
        {
            if (TWLK_LegacyResearchCompatibility.IsRetired(__instance)) __result = false;
        }
    }

    [HarmonyPatch]
    internal static class TWLK_LegacyResearchCannotSelect
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            return TWLK_LegacyResearchCompatibility.Target(typeof(MainTabWindow_Research),
                "Select", typeof(void), typeof(ResearchProjectDef));
        }

        private static bool Prefix(ResearchProjectDef __0)
        {
            return !TWLK_LegacyResearchCompatibility.IsRetired(__0);
        }
    }

    [HarmonyPatch]
    internal static class TWLK_LegacyResearchCannotSetCurrent
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            return TWLK_LegacyResearchCompatibility.Target(typeof(ResearchManager),
                "SetCurrentProject", typeof(void), typeof(ResearchProjectDef));
        }

        private static bool Prefix(ResearchProjectDef __0)
        {
            return !TWLK_LegacyResearchCompatibility.IsRetired(__0);
        }
    }

    [HarmonyPatch]
    internal static class TWLK_LegacyResearchClearLoadedCurrent
    {
        private static readonly FieldInfo CurrentProjectField = AccessTools.Field(typeof(ResearchManager), "currentProj");
        private static readonly FieldInfo ProgressField = AccessTools.Field(typeof(ResearchManager), "progress");

        private static IEnumerable<MethodBase> TargetMethods()
        {
            return TWLK_LegacyResearchCompatibility.Target(typeof(ResearchManager),
                "ExposeData", typeof(void), Type.EmptyTypes);
        }

        private static void Postfix(ResearchManager __instance)
        {
            if (Scribe.mode != LoadSaveMode.PostLoadInit) return;
            ResearchProjectDef project = CurrentProjectField?.GetValue(__instance) as ResearchProjectDef;
            if (TWLK_LegacyResearchCompatibility.IsRetired(project))
                CurrentProjectField.SetValue(__instance, null);
            PreserveTrainingProgress(__instance);
            PreserveMergedOpticsProgress(__instance);
        }

        private static void PreserveMergedOpticsProgress(ResearchManager manager)
        {
            var progress = ProgressField?.GetValue(manager) as Dictionary<ResearchProjectDef, float>;
            var old = DefDatabase<ResearchProjectDef>.GetNamedSilentFail("TWLK_Research_AdvancedElectronics");
            var merged = DefDatabase<ResearchProjectDef>.GetNamedSilentFail("TWLK_Research_ExperimentalOptics");
            if (progress == null || old == null || merged == null || old.baseCost <= 0f ||
                !progress.TryGetValue(old, out float invested) || invested <= 0f) return;
            // The two final optics tiers now share one project. Preserve the
            // old tier-four completion fraction, keeping stronger tier-five progress.
            float preserved = Math.Min(1f, invested / old.baseCost) * merged.baseCost;
            if (!progress.TryGetValue(merged, out float current) || current < preserved)
                progress[merged] = preserved;
        }

        private static void PreserveTrainingProgress(ResearchManager manager)
        {
            // The retired basic-ammo project also unlocked training rounds.
            // Carry that existing investment to its surviving non-lethal ammunition project;
            // never erase legacy progress or lower newer training progress.
            var progress = ProgressField?.GetValue(manager) as Dictionary<ResearchProjectDef, float>;
            ResearchProjectDef basic = DefDatabase<ResearchProjectDef>.GetNamedSilentFail("TWLK_Research_Ammo_FMJ");
            ResearchProjectDef training = DefDatabase<ResearchProjectDef>.GetNamedSilentFail("TWLK_Research_Ammo_Training");
            if (progress == null || basic == null || training == null ||
                !progress.TryGetValue(basic, out float oldProgress) || oldProgress <= 0f) return;
            float preserved = Math.Min(oldProgress, training.baseCost);
            if (!progress.TryGetValue(training, out float current) || current < preserved)
                progress[training] = preserved;
        }
    }
}
