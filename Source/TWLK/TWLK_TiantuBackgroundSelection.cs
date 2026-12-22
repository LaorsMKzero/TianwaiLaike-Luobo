using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace TWLK
{
    public sealed class TWLK_TiantuBackgroundWeightsDef : Def
    {
        public List<TWLK_TiantuBackgroundWeight> entries = new List<TWLK_TiantuBackgroundWeight>();
        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            var seen = new HashSet<BackstoryDef>();
            foreach (var entry in entries)
            {
                if (entry.backstory == null) yield return defName + ": missing backstory.";
                else if (!seen.Add(entry.backstory)) yield return defName + ": duplicate " + entry.backstory.defName;
                if (entry.ordinary < 0f || entry.freedom < 0f || entry.volunteer < 0f || entry.extreme < 0f)
                    yield return defName + ": negative background weight.";
            }
        }
    }

    public sealed class TWLK_TiantuBackgroundWeight
    {
        public BackstoryDef backstory;
        public float ordinary = 1f;
        public float freedom = 1f;
        public float volunteer = 1f;
        public float extreme = 1f;
        public float ForFaction(string faction)
        {
            if (faction == "TWLK_FreedomFaction") return freedom;
            if (faction == "TWLK_VolunteerFaction") return volunteer;
            if (faction == "TWLK_ExtremeFaction") return extreme;
            return ordinary;
        }
    }

    public static class TWLK_TiantuBackgroundSelection
    {
        public const string OrdinaryCategory = "TWLK_TiantuHistoryOrdinary";
        public const string VolunteerCategory = "TWLK_TiantuHistoryVolunteerOnly";
        private static readonly HashSet<string> OrdinaryProfiles = new HashSet<string>
        {
            "TWLK_TiantuColonistCharacter", "TWLK_TiantuRecruitCharacter", "TWLK_TiantuRegularCharacter",
            "TWLK_TiantuEliteCharacter", "TWLK_TiantuTechnicianCharacter", "TWLK_TiantuMerchantCharacter",
            "TWLK_TiantuLeaderCharacter"
        };
        public sealed class Scope
        {
            public Scope previous;
            public string faction;
            public TWLK_TiantuBackgroundWeightsDef policy;
        }
        [ThreadStatic] public static Scope Current;

        public static bool IsOrdinaryNewPawn(Pawn pawn)
        {
            if (pawn?.def?.defName != "TWLK_Tiantu" || pawn.story == null) return false;
            var state = pawn.TryGetComp<Comp_TWLK_Tiantu>();
            if (state == null || state.initialized) return false;
            var character = pawn.kindDef?.GetModExtension<TWLK_TiantuPawnKindExtension>()?.character;
            return character != null && OrdinaryProfiles.Contains(character.defName)
                && string.IsNullOrEmpty(character.storyIdentity)
                && character.childhood == null && character.adulthood == null;
        }

        private static List<string> Copy(List<string> source)
        {
            return source == null ? null : new List<string>(source);
        }
        private static List<string> Include(List<string> source, bool volunteer)
        {
            if (source == null) return null; // Null is the native unrestricted category condition.
            var result = new List<string>(source);
            if (!result.Contains(OrdinaryCategory)) result.Add(OrdinaryCategory);
            if (volunteer && !result.Contains(VolunteerCategory)) result.Add(VolunteerCategory);
            return result;
        }
        public static List<BackstoryCategoryFilter> Filters(List<BackstoryCategoryFilter> source, bool volunteer)
        {
            // Never mutate global FactionDef/PawnKindDef filter objects or their lists.
            if (source == null || source.Count == 0)
                source = new List<BackstoryCategoryFilter> { new BackstoryCategoryFilter { categories = new List<string> { "TWLK_TiantuWorld" } } };
            return source.Where(filter => filter != null).Select(filter =>
            {
                var exclude = Copy(filter.exclude) ?? new List<string>();
                if (!volunteer && !exclude.Contains(VolunteerCategory)) exclude.Add(VolunteerCategory);
                return new BackstoryCategoryFilter
                {
                    categories = Include(filter.categories, volunteer),
                    categoriesChildhood = filter.categoriesChildhood.NullOrEmpty() ? Copy(filter.categoriesChildhood) : Include(filter.categoriesChildhood, volunteer),
                    categoriesAdulthood = filter.categoriesAdulthood.NullOrEmpty() ? Copy(filter.categoriesAdulthood) : Include(filter.categoriesAdulthood, volunteer),
                    exclude = exclude,
                    excludeChildhood = Copy(filter.excludeChildhood),
                    excludeAdulthood = Copy(filter.excludeAdulthood),
                    commonality = filter.commonality
                };
            }).ToList();
        }
        public static float Multiplier(BackstoryDef story, Scope scope)
        {
            if (scope?.policy == null || story == null) return 1f;
            if (story.defName == "TWLK_BG06_EmbassyEvacuee" && scope.faction != "TWLK_VolunteerFaction") return 0f;
            var entry = scope.policy.entries.FirstOrDefault(item => item.backstory == story);
            return entry == null ? 1f : entry.ForFaction(scope.faction);
        }
    }

    // Native method and HAR's filtering remain in place; only eligibility categories and scalar weight are extended.
    [HarmonyPatch(typeof(PawnBioAndNameGenerator), nameof(PawnBioAndNameGenerator.FillBackstorySlotShuffled))]
    public static class TWLK_Patch_OrdinaryBackgroundWeights
    {
        public static void Prefix(Pawn pawn, ref List<BackstoryCategoryFilter> backstoryCategories,
            out TWLK_TiantuBackgroundSelection.Scope __state)
        {
            // Every nested call (including Human/non-target calls) masks an outer Tiantu context.
            __state = new TWLK_TiantuBackgroundSelection.Scope { previous = TWLK_TiantuBackgroundSelection.Current };
            TWLK_TiantuBackgroundSelection.Current = null;
            if (!TWLK_TiantuBackgroundSelection.IsOrdinaryNewPawn(pawn)) return;
            __state.faction = pawn.Faction?.def?.defName; // factionType may be a random fallback for factionless requests.
            __state.policy = DefDatabase<TWLK_TiantuBackgroundWeightsDef>.GetNamedSilentFail("TWLK_TiantuOrdinaryBackgroundWeights");
            if (__state.policy == null) return;
            backstoryCategories = TWLK_TiantuBackgroundSelection.Filters(backstoryCategories, __state.faction == "TWLK_VolunteerFaction");
            TWLK_TiantuBackgroundSelection.Current = __state;
        }
        public static void Postfix(Pawn pawn, BackstorySlot slot, TWLK_TiantuBackgroundSelection.Scope __state)
        {
            // Harmony may skip our stateful prefix when an earlier prefix cancels
            // the original. Postfixes still run, so derive eligibility from the
            // pawn rather than relying on __state having been initialized.
            if (!TWLK_TiantuBackgroundSelection.IsOrdinaryNewPawn(pawn)
                || pawn.Faction?.def?.defName == "TWLK_VolunteerFaction") return;
            var selected = slot == BackstorySlot.Childhood ? pawn.story.Childhood : pawn.story.Adulthood;
            if (selected?.defName != "TWLK_BG06_EmbassyEvacuee") return;
            // Native failure fallback ignores categories/weights and draws from ALL backstories.
            // Repair that one prohibited result before GenerateSkills. These existing non-alien,
            // unrestricted native backgrounds are always safe; malformed missing prerequisites fail generation.
            string safeName = slot == BackstorySlot.Childhood ? "TWLK_Child_TiantuCommunity" : "TWLK_Adult_TiantuGuard";
            var safe = DefDatabase<BackstoryDef>.GetNamedSilentFail(safeName);
            if (safe == null || safe.slot != slot)
                throw new InvalidOperationException("TWLK background policy is missing safe fallback " + safeName);
            if (slot == BackstorySlot.Childhood) pawn.story.Childhood = safe;
            else pawn.story.Adulthood = safe;
        }
        public static Exception Finalizer(Exception __exception, TWLK_TiantuBackgroundSelection.Scope __state)
        {
            if (__state != null) TWLK_TiantuBackgroundSelection.Current = __state.previous;
            return __exception;
        }
    }

    [HarmonyPatch(typeof(PawnBioAndNameGenerator), "BackstorySelectionWeight")]
    public static class TWLK_Patch_OrdinaryBackgroundWeightScalar
    {
        public static void Postfix(BackstoryDef bs, ref float __result)
        {
            __result *= TWLK_TiantuBackgroundSelection.Multiplier(bs, TWLK_TiantuBackgroundSelection.Current);
        }
    }
}
