using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace TWLK
{
    // The human-only surgery entries reach the Tiantu def through ParentName inheritance,
    // which runs after XML patching, so an XML removal can never prune them.
    //
    // The operations menu is built from ThingDef.AllRecipes (HealthCardUtility iterates
    // thingForMedBills.def.AllRecipes), and for recipes with targetsBodyPart=false the
    // menu does not call RecipeDef.AvailableOnNow at all. A guard on AvailableOnNow alone
    // therefore hides only the targeted half. Both entry points are filtered here.
    internal static class TWLK_TiantuHumanOnlyRecipes
    {
        internal static readonly HashSet<string> Names = new HashSet<string>(StringComparer.Ordinal)
        {
            "ExciseCarcinoma", "CureScaria", "CureBloodRot", "CureAbasia", "BlissLobotomy",
            "GhoulInfusion", "RemovePorcupineQuill", "Vasectomy", "ReverseVasectomy",
            "TubalLigation", "ExtractOvum", "ImplantIUD", "RemoveIUD", "TerminatePregnancy"
        };

        internal static bool IsHumanOnly(RecipeDef recipe) =>
            recipe?.defName != null && Names.Contains(recipe.defName);
    }

    // Hide the fourteen from the def-level recipe list the health card reads. This is
    // the only path that also covers recipes the menu adds without an availability
    // check (targetsBodyPart=false). Human and every other race are untouched.
    [HarmonyPatch(typeof(ThingDef), nameof(ThingDef.AllRecipes), MethodType.Getter)]
    internal static class TWLK_Patch_TiantuSurgeryMenuGuardAllRecipes
    {
        private static void Postfix(ThingDef __instance, ref List<RecipeDef> __result)
        {
            if (__result == null || __result.Count == 0) return;
            if (__instance?.defName != "TWLK_Tiantu") return;
            if (!__result.Any(TWLK_TiantuHumanOnlyRecipes.IsHumanOnly)) return;
            __result = __result.Where(recipe => !TWLK_TiantuHumanOnlyRecipes.IsHumanOnly(recipe)).ToList();
        }
    }

    // Defense in depth for callers that ask a single recipe directly (other mods' UIs,
    // bills, scripts). The AllRecipes filter above is what the native menu uses.
    [HarmonyPatch(typeof(RecipeDef), nameof(RecipeDef.AvailableOnNow), new[] { typeof(Thing), typeof(BodyPartRecord) })]
    internal static class TWLK_Patch_TiantuSurgeryMenuGuard
    {
        private static void Postfix(RecipeDef __instance, Thing thing, ref bool __result)
        {
            if (!__result) return;
            if (!TWLK_TiantuHumanOnlyRecipes.IsHumanOnly(__instance)) return;
            if (!TWLK_TiantuUtility.IsTiantuPawn(thing as Pawn)) return;
            __result = false;
        }
    }
}
