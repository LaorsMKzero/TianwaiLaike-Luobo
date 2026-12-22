using HarmonyLib;
using RimWorld;
using Verse;

namespace TWLK
{
    // This assembly owns the presentation filters. Saved object identities are unchanged.
    [StaticConstructorOnStartup]
    internal static class Ts911Catalog
    {
        internal const string Legacy = "TWLK_Reserved_Weapon_M1911Silver";
        internal const string Current = "TWLK_Reserved_Weapon_M1911Dark";
        internal const string LegacyRecipe = "TWLK_MakeStarter_M1911Silver";
        private const string Name = "Ts911";

        static Ts911Catalog()
        {
            const string owner = "laors.tianwailaike.catalog15";
            var harmony = new Harmony(owner);
            try
            {
                var old = DefDatabase<ThingDef>.GetNamed(Legacy);
                var now = DefDatabase<ThingDef>.GetNamed(Current);
                var order = DefDatabase<RecipeDef>.GetNamed(LegacyRecipe);
                if (old == null || now == null || order?.products == null ||
                    order.products.Count != 1 || order.products[0].thingDef != now)
                    throw new System.InvalidOperationException("Missing or inconsistent catalog definitions");
                harmony.PatchAll(typeof(Ts911Catalog).Assembly);
                RefreshLabels();
                ThingSetMakerUtility.allGeneratableItems?.RemoveAll(d => d == old);
                Log.Message("[TWLK.Catalog15] Ts911 catalog active. Saved definitions retained.");
            }
            catch (System.Exception e)
            {
                harmony.UnpatchAll(owner);
                Log.Error("[TWLK.Catalog15] Cannot activate catalog: " + e);
            }
        }

        internal static void RefreshLabels()
        {
            foreach (string variant in new[] { "Dark", "Silver" })
            {
                SetName(DefDatabase<ThingDef>.GetNamedSilentFail(
                    variant == "Dark" ? Current : Legacy));
                SetName(DefDatabase<TWLK_WeaponProfileDef>.GetNamedSilentFail("TWLK_Field_M1911" + variant));
                var recipe = DefDatabase<RecipeDef>.GetNamedSilentFail("TWLK_MakeStarter_M1911" + variant);
                if (recipe != null)
                {
                    recipe.label = Normalize(recipe.label);
                    recipe.description = Normalize(recipe.description);
                    recipe.jobString = Normalize(recipe.jobString);
                    recipe.ClearCachedData();
                }
                foreach (string key in new[] { "TWLK_FieldBarrel_M1911" + variant + "_Short",
                                               "TWLK_FieldBarrel_M1911" + variant + "_Long",
                                               "TWLK_FieldMagazine_M1911" + variant + "_Long" })
                {
                    var entry = DefDatabase<TWLK_AttachmentDef>.GetNamedSilentFail(key);
                    if (entry == null) continue;
                    entry.label = Normalize(entry.label);
                    entry.ClearCachedData();
                }
            }
        }

        private static void SetName(Def def)
        {
            if (def == null) return;
            def.label = Name;
            def.ClearCachedData();
        }

        internal static string Normalize(string text)
        {
            if (text == null || !text.Contains("Ts911MINI")) return text;
            return text.Replace("Ts911MINI (black)", Name).Replace("Ts911MINI (silver)", Name)
                .Replace("Ts911MINI black", Name).Replace("Ts911MINI silver", Name)
                .Replace("Ts911MINI 黑色", Name).Replace("Ts911MINI 银色", Name).Replace("Ts911MINI 銀色", Name)
                .Replace("Ts911MINI黑", Name).Replace("Ts911MINI银", Name).Replace("Ts911MINI銀", Name);
        }
    }

    // The native add-bill menu checks this after AvailableNow. Keep the saved recipe and recipeUsers.
    [HarmonyPatch(typeof(RecipeDef), nameof(RecipeDef.AvailableOnNow), new[] { typeof(Thing), typeof(BodyPartRecord) })]
    internal static class Ts911BillOption
    {
        private static void Postfix(RecipeDef __instance, ref bool __result)
        {
            if (__result && __instance.defName == Ts911Catalog.LegacyRecipe) __result = false;
        }
    }

    [HarmonyPatch(typeof(ThingSetMakerUtility), nameof(ThingSetMakerUtility.CanGenerate), new[] { typeof(ThingDef) })]
    internal static class Ts911RandomPool
    {
        private static void Postfix(ThingDef __0, ref bool __result)
        {
            if (__result && __0?.defName == Ts911Catalog.Legacy) __result = false;
        }
    }

    // Only the two scenario templates that request new items. Never touch Thing.ExposeData.
    [HarmonyPatch(typeof(ScenPart_ThingCount), nameof(ScenPart_ThingCount.ExposeData))]
    internal static class Ts911ScenarioTemplate
    {
        private static void Postfix(ScenPart_ThingCount __instance, ref ThingDef ___thingDef)
        {
            if (Scribe.mode != LoadSaveMode.LoadingVars || ___thingDef?.defName != Ts911Catalog.Legacy) return;
            if (__instance.GetType() == typeof(ScenPart_StartingThing_Defined) ||
                __instance.GetType() == typeof(ScenPart_ScatterThings))
                ___thingDef = DefDatabase<ThingDef>.GetNamedSilentFail(Ts911Catalog.Current) ?? ___thingDef;
        }
    }

    [HarmonyPatch(typeof(Listing_TreeThingFilter), "Visible", new[] { typeof(ThingDef) })]
    internal static class Ts911FilterRow
    {
        private static void Postfix(ThingDef __0, ref bool __result)
        {
            if (__result && __0?.defName == Ts911Catalog.Legacy) __result = false;
        }
    }

    [HarmonyPatch(typeof(LoadedLanguage), nameof(LoadedLanguage.InjectIntoData_AfterImpliedDefs))]
    internal static class Ts911LabelsAfterReload
    {
        private static void Postfix() => Ts911Catalog.RefreshLabels();
    }

    // Only a user toggle of this row changes the legacy choice. Never edit a filter on load.
    [HarmonyPatch(typeof(Listing_TreeThingFilter), "DoThingDef", new[] { typeof(ThingDef), typeof(int), typeof(Map) })]
    internal static class UnifiedFilter
    {
        private static void Prefix(ThingDef __0, ThingFilter ___filter, out bool __state)
        {
            __state = __0?.defName == Ts911Catalog.Current && ___filter.Allows(__0);
        }

        private static void Postfix(ThingDef __0, ThingFilter ___filter, ThingFilter ___parentFilter, bool __state)
        {
            if (__0?.defName != Ts911Catalog.Current || __state == ___filter.Allows(__0)) return;
            var previous = DefDatabase<ThingDef>.GetNamedSilentFail(Ts911Catalog.Legacy);
            if (previous != null && (___parentFilter == null || ___parentFilter.Allows(previous)))
                ___filter.SetAllow(previous, !__state);
        }
    }

    // Exclude only the legacy-specific rows. Shared unlocks keep their other profile names.
    [HarmonyPatch]
    internal static class ResearchRows
    {
        private static System.Reflection.FieldInfo id;
        private static System.Reflection.MethodBase TargetMethod()
        {
            var host = typeof(TWLK_WeaponProfileDef).Assembly.GetType("TWLK.TWLK_ResearchUnlockDisplay", true);
            var row = AccessTools.Inner(host, "UnlockRow");
            id = AccessTools.Field(row, "Id") ?? throw new System.MissingFieldException("UnlockRow.Id");
            return AccessTools.DeclaredMethod(host, "Add", new[] {typeof(string), row});
        }
        private static bool Prefix(object __1)
        {
            string key = id.GetValue(__1) as string;
            return key != "TWLK_FieldBarrel_M1911Silver_Short" && key != "TWLK_FieldBarrel_M1911Silver_Long"
                && key != "TWLK_FieldMagazine_M1911Silver_Long" && key != "TWLK_FieldLoader_M1911Silver"
                && key != "TWLK_FieldFactory_M1911Silver_Barrel" && key != "TWLK_FieldFactory_M1911Silver_Feed";
        }
    }
}
