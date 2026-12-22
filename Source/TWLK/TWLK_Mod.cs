using System;
using System.Reflection;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace TWLK
{
    public enum TWLK_ArrivalCondition : byte
    {
        ColonyWealth,
        ScheduledTime
    }

    public sealed class TWLK_ModSettings : ModSettings
    {
        public const float DefaultWealthThreshold = 100000f;
        public const float DefaultTargetArrivalDay = 2.5f;
        // The latest randomized tick remains below Int32.MaxValue.
        public const float MaxTargetArrivalDay = 35000f;
        public const float DefaultWeaponVolume = 1f;
        public const bool DefaultSuppressionEnabled = true;
        public const bool DefaultDevMode = false;

        public TWLK_ArrivalCondition arrivalCondition =
            TWLK_ArrivalCondition.ColonyWealth;
        public float wealthThreshold = DefaultWealthThreshold;
        public float targetArrivalDay = DefaultTargetArrivalDay;
        public float weaponVolume = DefaultWeaponVolume;
        public bool suppressionEnabled = DefaultSuppressionEnabled;
        public bool devMode;
        public string researchEcology = string.Empty;
        public string recipeEcology = string.Empty;

        public override void ExposeData()
        {
            Scribe_Values.Look(
                ref arrivalCondition,
                "TWLK_arrivalCondition",
                TWLK_ArrivalCondition.ColonyWealth);
            Scribe_Values.Look(
                ref wealthThreshold,
                "TWLK_arrivalWealthThreshold",
                DefaultWealthThreshold);
            Scribe_Values.Look(
                ref targetArrivalDay,
                "TWLK_targetArrivalDay",
                DefaultTargetArrivalDay);
            Scribe_Values.Look(
                ref weaponVolume,
                "TWLK_weaponVolume",
                DefaultWeaponVolume);
            Scribe_Values.Look(
                ref suppressionEnabled,
                "TWLK_suppressionEnabled",
                DefaultSuppressionEnabled);
            Scribe_Values.Look(ref devMode, "TWLK_devMode", DefaultDevMode);
            Scribe_Values.Look(ref researchEcology, "TWLK_researchEcology", string.Empty);
            Scribe_Values.Look(ref recipeEcology, "TWLK_recipeEcology", string.Empty);

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                Normalize();
            }
        }

        public void Normalize()
        {
            arrivalCondition = NormalizeArrivalCondition(arrivalCondition);
            wealthThreshold = NormalizeWealthThreshold(wealthThreshold);
            targetArrivalDay = NormalizeTargetArrivalDay(targetArrivalDay);
            weaponVolume = NormalizeWeaponVolume(weaponVolume);
            researchEcology = researchEcology ?? string.Empty;
            recipeEcology = recipeEcology ?? string.Empty;
        }

        internal static TWLK_ArrivalCondition NormalizeArrivalCondition(TWLK_ArrivalCondition value)
        {
            return value == TWLK_ArrivalCondition.ColonyWealth ||
                   value == TWLK_ArrivalCondition.ScheduledTime
                ? value : TWLK_ArrivalCondition.ColonyWealth;
        }

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        internal static float NormalizeWealthThreshold(float value) =>
            IsFinite(value) ? Mathf.Max(0f, value) : DefaultWealthThreshold;

        internal static float NormalizeTargetArrivalDay(float value) =>
            IsFinite(value) ? Mathf.Clamp(value, 0.5f, MaxTargetArrivalDay) : DefaultTargetArrivalDay;

        internal static float NormalizeWeaponVolume(float value) =>
            IsFinite(value) ? Mathf.Clamp(value, 0.25f, 1.5f) : DefaultWeaponVolume;

        internal static void ResetValuesToDefaults(ref TWLK_ArrivalCondition condition,
            ref float wealth, ref float day, ref float volume, ref bool suppression, ref bool developer)
        {
            condition = TWLK_ArrivalCondition.ColonyWealth;
            wealth = DefaultWealthThreshold;
            day = DefaultTargetArrivalDay;
            volume = DefaultWeaponVolume;
            suppression = DefaultSuppressionEnabled;
            developer = DefaultDevMode;
        }

        public void ResetToDefaults()
        {
            ResetValuesToDefaults(ref arrivalCondition, ref wealthThreshold,
                ref targetArrivalDay, ref weaponVolume, ref suppressionEnabled, ref devMode);
            researchEcology = recipeEcology = string.Empty;
        }
    }

    public sealed class TWLK_Mod : Mod
    {
        public static TWLK_ModSettings Settings { get; private set; }

        private TWLK_ArrivalCondition draftArrivalCondition;
        private float draftWealthThreshold;
        private float draftTargetArrivalDay;
        private float draftWeaponVolume;
        private bool draftSuppressionEnabled;
        private string wealthThresholdBuffer;
        private string targetArrivalDayBuffer;
        private bool draftDevMode;
        private string draftResearchEcology, draftRecipeEcology;
        private Vector2 settingsScroll;
        private float settingsHeight = 940f;

        public TWLK_Mod(ModContentPack content) : base(content)
        {
            Settings = GetSettings<TWLK_ModSettings>();
            Settings.Normalize();
            ResetDraftFromSettings();
        }

        public static TWLK_ArrivalCondition ArrivalCondition =>
            TWLK_ModSettings.NormalizeArrivalCondition(
                Settings?.arrivalCondition ?? TWLK_ArrivalCondition.ColonyWealth);

        public static float ArrivalWealthThreshold =>
            TWLK_ModSettings.NormalizeWealthThreshold(Settings?.wealthThreshold ??
                TWLK_ModSettings.DefaultWealthThreshold);

        public static float TargetArrivalDay =>
            TWLK_ModSettings.NormalizeTargetArrivalDay(Settings?.targetArrivalDay ??
                TWLK_ModSettings.DefaultTargetArrivalDay);

        public static float WeaponVolume =>
            TWLK_ModSettings.NormalizeWeaponVolume(
                Settings?.weaponVolume ?? TWLK_ModSettings.DefaultWeaponVolume);

        public static bool DevMode => Settings?.devMode ?? TWLK_ModSettings.DefaultDevMode;

        public static bool SuppressionEnabled =>
            Settings?.suppressionEnabled ?? TWLK_ModSettings.DefaultSuppressionEnabled;

        public override string SettingsCategory()
        {
            return TWLK_Translation.Get("TWLK_Settings_Category");
        }

        public override void DoSettingsWindowContents(Rect inRect)
        {
            Listing_Standard listing = new Listing_Standard();
            Rect view = new Rect(0f, 0f, inRect.width - 20f, settingsHeight);
            Widgets.BeginScrollView(inRect, ref settingsScroll, view);
            listing.Begin(view);

            listing.Label(TWLK_Translation.Get("TWLK_Settings_ArrivalHeader"));
            if (listing.RadioButton(
                    TWLK_Translation.Get("TWLK_Settings_ArrivalWealth"),
                    draftArrivalCondition == TWLK_ArrivalCondition.ColonyWealth))
            {
                draftArrivalCondition = TWLK_ArrivalCondition.ColonyWealth;
            }
            if (listing.RadioButton(
                    TWLK_Translation.Get("TWLK_Settings_ArrivalTime"),
                    draftArrivalCondition == TWLK_ArrivalCondition.ScheduledTime))
            {
                draftArrivalCondition = TWLK_ArrivalCondition.ScheduledTime;
            }

            listing.TextFieldNumericLabeled(
                TWLK_Translation.Get("TWLK_Settings_WealthThreshold"),
                ref draftWealthThreshold,
                ref wealthThresholdBuffer,
                0f);
            listing.TextFieldNumericLabeled(
                TWLK_Translation.Get("TWLK_Settings_TargetDay"),
                ref draftTargetArrivalDay,
                ref targetArrivalDayBuffer,
                0.5f,
                TWLK_ModSettings.MaxTargetArrivalDay);
            listing.Label(TWLK_Translation.Get("TWLK_Settings_ArrivalNote"));
            listing.GapLine();

            draftWeaponVolume = listing.SliderLabeled(
                TWLK_Translation.Format(
                    "TWLK_Settings_WeaponVolume",
                    draftWeaponVolume.ToStringPercent("F0")),
                draftWeaponVolume,
                0.25f,
                1.5f,
                tooltip: TWLK_Translation.Get("TWLK_Settings_WeaponVolumeTip"));
            listing.Gap();
            if (listing.ButtonText(TWLK_Translation.Get(
                    draftSuppressionEnabled
                        ? "TWLK_Settings_SuppressionOn"
                        : "TWLK_Settings_SuppressionOff")))
            {
                draftSuppressionEnabled = !draftSuppressionEnabled;
            }
            listing.GapLine();
            listing.CheckboxLabeled(
                TWLK_Translation.Get("TWLK_Settings_DevMode"),
                ref draftDevMode,
                tooltip: TWLK_Translation.Get("TWLK_Settings_DevModeTip"));
            listing.Gap();
            listing.Label(TWLK_Translation.Get("TWLK_Settings_ResearchEcology"));
            listing.Label(TWLK_Translation.Get("TWLK_Settings_EcologyNote"));
            draftResearchEcology = Widgets.TextArea(listing.GetRect(100f), draftResearchEcology ?? string.Empty);
            listing.Gap();
            listing.Label(TWLK_Translation.Get("TWLK_Settings_RecipeEcology"));
            listing.Label(TWLK_Translation.Get("TWLK_Settings_EcologyNote"));
            draftRecipeEcology = Widgets.TextArea(listing.GetRect(100f), draftRecipeEcology ?? string.Empty);
            listing.Label(TWLK_Translation.Get("TWLK_Settings_EcologySyntax"));
            listing.Gap();

            if (listing.ButtonText(TWLK_Translation.Get("TWLK_Settings_Reset")))
            {
                TWLK_ModSettings.ResetValuesToDefaults(ref draftArrivalCondition,
                    ref draftWealthThreshold, ref draftTargetArrivalDay,
                    ref draftWeaponVolume, ref draftSuppressionEnabled, ref draftDevMode);
                draftResearchEcology = draftRecipeEcology = string.Empty;
                ResetInputBuffers();
            }
            settingsHeight = listing.CurHeight + 10f;
            listing.End();
            Widgets.EndScrollView();

            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
        }

        public override void WriteSettings()
        {
            Settings.arrivalCondition = draftArrivalCondition;
            Settings.wealthThreshold = draftWealthThreshold;
            Settings.targetArrivalDay = draftTargetArrivalDay;
            Settings.weaponVolume = draftWeaponVolume;
            Settings.suppressionEnabled = draftSuppressionEnabled;
            Settings.devMode = draftDevMode;
            Settings.researchEcology = draftResearchEcology;
            Settings.recipeEcology = draftRecipeEcology;
            Settings.Normalize();
            TWLK_DevEcology.Invalidate();
            ResetDraftFromSettings();
            base.WriteSettings();
        }

        private void ResetDraftFromSettings()
        {
            draftArrivalCondition = Settings.arrivalCondition;
            draftWealthThreshold = Settings.wealthThreshold;
            draftTargetArrivalDay = Settings.targetArrivalDay;
            draftWeaponVolume = Settings.weaponVolume;
            draftSuppressionEnabled = Settings.suppressionEnabled;
            draftDevMode = Settings.devMode;
            draftResearchEcology = Settings.researchEcology;
            draftRecipeEcology = Settings.recipeEcology;
            ResetInputBuffers();
        }

        private void ResetInputBuffers()
        {
            wealthThresholdBuffer = draftWealthThreshold.ToString("0.##");
            targetArrivalDayBuffer = draftTargetArrivalDay.ToString("0.##");
        }
    }

    /// <summary>
    /// 开发者模式仅作用于本包；科研范围同时覆盖原生完成调用的递归前置。
    /// </summary>
    [StaticConstructorOnStartup]
    public static class TWLK_DevModePatches
    {
        private const string PackageId = "laors.tianwailaike.luobo";
        [ThreadStatic] private static int researchUnlockDepth;
        private static bool researchScopeGuardReady;

        static TWLK_DevModePatches()
        {
            var harmony = new HarmonyLib.Harmony("twlk.devmode");
            MethodBase target = AccessTools.Method(
                typeof(RecipeDef), nameof(RecipeDef.PawnSatisfiesSkillRequirements));
            if (target == null)
            {
                Log.Error("[TWLK] 找不到 RecipeDef:PawnSatisfiesSkillRequirements，开发模式技能补丁未装载。");
            }
            else
            {
                harmony.Patch(target,
                    postfix: new HarmonyLib.HarmonyMethod(typeof(TWLK_DevModePatches), nameof(SatisfiesAll)));
            }

            MethodBase finish = AccessTools.Method(typeof(ResearchManager), nameof(ResearchManager.FinishProject),
                new[] { typeof(ResearchProjectDef), typeof(bool), typeof(Pawn), typeof(bool) });
            if (finish == null)
            {
                Log.Error("[TWLK] 找不到 ResearchManager:FinishProject，已停用开发模式自动科研以保护其它 Mod。");
                return;
            }

            try
            {
                harmony.Patch(finish,
                    prefix: new HarmonyLib.HarmonyMethod(typeof(TWLK_DevModePatches), nameof(LimitResearch)));
                researchScopeGuardReady = true;
            }
            catch (Exception ex)
            {
                Log.Error("[TWLK] 开发模式科研范围保护安装失败，已停用自动科研：" + ex);
            }
        }

        internal static bool IsOwned(Def def)
        {
            return string.Equals(def?.modContentPack?.PackageId, PackageId, StringComparison.OrdinalIgnoreCase);
        }

        internal static bool IsEligibleResearch(ResearchProjectDef project)
        {
            return TWLK_DevEcology.InResearch(project) &&
                (!IsOwned(project) || !TWLK_LegacyResearchCompatibility.IsRetired(project));
        }

        internal static void FinishResearch(ResearchManager manager, ResearchProjectDef project)
        {
            if (!TWLK_Mod.DevMode || !researchScopeGuardReady || manager == null ||
                !IsEligibleResearch(project) || project.IsFinished) return;
            researchUnlockDepth++;
            try
            {
                manager.FinishProject(project);
            }
            finally
            {
                researchUnlockDepth--;
            }
        }

        private static bool LimitResearch(ResearchProjectDef __0)
        {
            return researchUnlockDepth == 0 || IsEligibleResearch(__0);
        }

        private static void SatisfiesAll(RecipeDef __instance, ref bool __result)
        {
            if (TWLK_Mod.DevMode && TWLK_DevEcology.InRecipes(__instance)) __result = true;
        }
    }
}
