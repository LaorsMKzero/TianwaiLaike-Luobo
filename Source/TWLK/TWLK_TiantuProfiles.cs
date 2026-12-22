using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace TWLK
{
    // Different salts keep new hairstyle, face and color choices independent.
    // No game RNG is consumed; stored choices and hair dye never reroll on load.
    internal static class TWLK_TiantuAppearanceChoice
    {
        public static int Index(int pawnId, uint salt, int count)
        {
            uint x = (uint)pawnId ^ salt;
            x ^= x >> 16;
            x = unchecked(x * 0x7feb352du);
            x ^= x >> 15;
            x = unchecked(x * 0x846ca68bu);
            x ^= x >> 16;
            return (int)(x % (uint)count);
        }

        public static Color InitialHairColor(Pawn pawn, TWLK_TiantuAppearanceDef appearance)
        {
            if (!TWLK_TiantuProfiles.HasTusiYuanProfile(pawn) && appearance.hairColorChoices?.Count > 0)
                return appearance.hairColorChoices[Index(pawn.thingIDNumber, 0x436f6c72u, appearance.hairColorChoices.Count)];
            return appearance.randomHairColor
                ? pawn.genes?.GetHairColorGene()?.hairColorOverride ?? appearance.hairColor
                : appearance.hairColor;
        }
    }

    public sealed class TWLK_TiantuRaceExtension : DefModExtension
    {
        public XenotypeDef xenotype;
        public TWLK_TiantuLoadoutDef coreLoadout;
        public TWLK_TiantuAppearanceDef defaultAppearance;
        public List<TWLK_TiantuTrait> inherentTraits = new List<TWLK_TiantuTrait>();

        public override IEnumerable<string> ConfigErrors()
        {
            if (xenotype == null) yield return "Tiantu race requires a xenotype.";
            if (coreLoadout == null) yield return "Tiantu race requires a core loadout.";
            if (defaultAppearance == null) yield return "Tiantu race requires a default appearance.";
        }
    }

    public sealed class TWLK_TiantuPawnKindExtension : DefModExtension
    {
        public TWLK_TiantuLoadoutDef loadout;
        public TWLK_TiantuCharacterDef character;
        public TWLK_TiantuAppearanceDef appearance;
        public bool developmentOnly;
    }

    public sealed class TWLK_TiantuModule
    {
        public HediffDef hediff;
        public BodyPartDef part;
        public int count = 1;
    }

    public sealed class TWLK_TiantuLoadoutDef : Def
    {
        public List<TWLK_TiantuModule> modules = new List<TWLK_TiantuModule>();

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            foreach (TWLK_TiantuModule module in modules)
                if (module.hediff == null || module.count < 1 ||
                    (module.part == null && module.count != 1))
                    yield return defName + ": invalid starting module.";
        }
    }

    public sealed class TWLK_TiantuGeneReplacement
    {
        public GeneDef original;
        public GeneDef replacement;
    }

    public sealed class TWLK_TiantuAppearanceDef : Def
    {
        public BodyTypeDef bodyType;
        public HeadTypeDef headType;
        public HairDef hair;
        public List<HairDef> hairChoices = new List<HairDef>();
        public List<TWLK_TiantuBodyAppearanceDef> bodyChoices = new List<TWLK_TiantuBodyAppearanceDef>();
        public List<TWLK_TiantuAddonAppearanceDef> addonChoices = new List<TWLK_TiantuAddonAppearanceDef>();
        public List<TWLK_TiantuAddonAppearanceDef> earChoices = new List<TWLK_TiantuAddonAppearanceDef>();
        public List<TWLK_TiantuAddonAppearanceDef> tailChoices = new List<TWLK_TiantuAddonAppearanceDef>();
        public List<TWLK_TiantuAddonAppearanceDef> antennaChoices = new List<TWLK_TiantuAddonAppearanceDef>();
        public List<TWLK_TiantuFaceDef> faceChoices = new List<TWLK_TiantuFaceDef>();
        public List<Color> irisColorChoices = new List<Color>();
        public List<Color> pupilColorChoices = new List<Color>();
        public Color skinColor = Color.white;
        public Color hairColor = Color.white;
        public bool randomSkinColor;
        public bool randomHairColor;
        // Locks the initial palette/randomization contract and default skin/eyes;
        // manual linked hair dye is controlled separately by TiantuColorPolicy.
        public bool lockColors;
        public string healthTexturePrefix = "UI/Tiantu/TiantuHealth";
        public List<TWLK_TiantuGeneReplacement> geneReplacements =
            new List<TWLK_TiantuGeneReplacement>();

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (bodyType == null || headType == null || hair == null)
                yield return defName + ": body, head and hair definitions are required.";
            if (string.IsNullOrEmpty(healthTexturePrefix))
                yield return defName + ": health texture prefix is required.";
            if (lockColors && (randomSkinColor || randomHairColor))
                yield return defName + ": locked initial palettes cannot use vanilla skin or hair gene randomization.";
            if (hairChoices != null && hairChoices.Any(choice =>
                choice == null || !TWLK_TiantuHairUtility.IsTiantuHair(choice)))
                yield return defName + ": hairstyle choices must reference Tiantu hair definitions.";
            if (bodyChoices != null && bodyChoices.Any(choice => choice == null))
                yield return defName + ": invalid body appearance choice.";
            if (addonChoices != null && addonChoices.Any(choice => choice == null))
                yield return defName + ": invalid accessory appearance choice.";
            if ((earChoices != null && earChoices.Any(choice => choice == null)) ||
                (tailChoices != null && tailChoices.Any(choice => choice == null)) ||
                (antennaChoices != null && antennaChoices.Any(choice => choice == null)))
                yield return defName + ": invalid ear, tail or antenna appearance choice.";
            if (faceChoices != null && faceChoices.Any(choice => choice == null))
                yield return defName + ": invalid face appearance choice.";
            if (hairColorChoices != null && hairColorChoices.Any(color =>
                !(color.r >= 0f && color.r <= 1f && color.g >= 0f && color.g <= 1f &&
                  color.b >= 0f && color.b <= 1f && color.a == 1f)))
                yield return defName + ": initial hair colors must be finite opaque RGB colors in [0,1].";
            foreach (TWLK_TiantuGeneReplacement replacement in geneReplacements)
                if (replacement.original == null || replacement.replacement == null)
                    yield return defName + ": invalid appearance gene replacement.";
        }
        // Authored initial colors; independent of vanilla hair genes and later player dye.
        public List<Color> hairColorChoices = new List<Color>();
    }

    public sealed class TWLK_TiantuTrait
    {
        public TraitDef def;
        public int degree;
    }

    public sealed class TWLK_TiantuSkill
    {
        public SkillDef def;
        public int level;
        public Passion passion;
        // Optional ordinary-role distributions; omitted fields preserve legacy behavior.
        public int maximumTrainingLevel = -1;
        public float minorPassionChance = -1f;
        public float majorPassionChance = -1f;
    }

    public sealed class TWLK_TiantuCharacterDef : Def
    {
        public string storyIdentity;
        public string firstNameKey;
        public string nicknameKey;
        public string lastNameKey;
        public float biologicalAge = -1f;
        public float chronologicalAge = -1f;
        public BackstoryDef childhood;
        public BackstoryDef adulthood;
        public bool replaceTraits;
        public bool clearStartingApparel;
        public List<TWLK_TiantuTrait> traits = new List<TWLK_TiantuTrait>();
        public List<TWLK_TiantuSkill> skills = new List<TWLK_TiantuSkill>();
        public List<GeneDef> additionalGenes = new List<GeneDef>();

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            foreach (TWLK_TiantuTrait trait in traits)
                if (trait.def == null || !trait.def.degreeDatas.Any(data => data.degree == trait.degree))
                    yield return defName + ": invalid character trait.";
            foreach (TWLK_TiantuSkill skill in skills)
                if (skill.def == null || skill.level < 0 || skill.level > 20)
                    yield return defName + ": invalid character skill.";
            foreach (TWLK_TiantuSkill skill in skills)
            {
                if (skill.maximumTrainingLevel != -1
                    && (skill.maximumTrainingLevel < skill.level || skill.maximumTrainingLevel > 20))
                    yield return defName + ": invalid ordinary role training range.";
                bool configured = skill.minorPassionChance != -1f || skill.majorPassionChance != -1f;
                if (configured && (!(skill.minorPassionChance >= 0f) || !(skill.majorPassionChance >= 0f)
                    || skill.minorPassionChance + skill.majorPassionChance > 1f))
                    yield return defName + ": invalid ordinary role passion probabilities.";
            }
            if (biologicalAge >= 0f && chronologicalAge >= 0f && chronologicalAge < biologicalAge)
                yield return defName + ": chronological age is below biological age.";
        }
    }

    public sealed class CompProperties_TWLK_Tiantu : CompProperties
    {
        public CompProperties_TWLK_Tiantu()
        {
            compClass = typeof(Comp_TWLK_Tiantu);
        }
    }

    public sealed class Comp_TWLK_Tiantu : ThingComp
    {
        public bool initialized;
        public TWLK_TiantuGenerationOrigin generationOrigin;
        public int generationPolicyVersion;
        public List<TWLK_InitialHealthRejection> initialHealthRejections;
        public int initialHealthRejectionOverflow;
        public bool personalityCoreLost;
        public int healthPolicyMigrationVersion;
        public bool healthPolicyMigrationFailed;
        public int lifecycleVersion;
        public long lifecycleFactoryTick;
        public long lifecycleRuntimeTicks;
        public long lifecycleTotalTicks;
        public int lifecycleLastGameTick;
        public bool lifecycleWasOperating;
        public bool lifecycleManualDormant;
        public bool lifecycleNewAgeEligible;
        public bool lifecycleBackgroundAgeApplied;
        public bool lifecycleNewInitializationFailed;
        public bool lifecyclePendingNew;
        public bool lifecyclePendingClockStarted;
        public int lifecyclePendingVersion;
        public int lifecyclePendingBonusYears;
        public TWLK_TiantuInitialAgeSource lifecyclePendingSource;
        public long lifecyclePendingRequestedRuntimeTicks = -1L;
        public long lifecyclePendingRequestedTotalTicks = -1L;
        public long lifecyclePendingOriginalRuntimeTicks;
        public long lifecyclePendingOriginalTotalTicks;
        public long lifecyclePendingRuntimeTicks;
        public long lifecyclePendingTotalTicks;
        public string lifecyclePendingBackground;
        public bool painSuppressorInitialGrantDone;
        public TWLK_TiantuCharacterDef character;
        public TWLK_TiantuAppearanceDef appearance;
        public TWLK_TiantuLoadoutDef initialLoadout;
        public TWLK_TiantuBodyAppearanceDef bodyAppearance;
        public TWLK_TiantuAddonAppearanceDef addonAppearance;
        public TWLK_TiantuAddonAppearanceDef earAppearance;
        public TWLK_TiantuAddonAppearanceDef tailAppearance;
        public TWLK_TiantuAddonAppearanceDef antennaAppearance;
        public TWLK_TiantuFaceDef face;
        public Color irisColor = Color.white;
        public Color pupilColor = Color.black;
        public string eyeStyle = TWLK_TiantuEyeStyles.Default;
        public string mouthStyle;
        public const float SevereDamageThreshold = 20f;
        private List<int> recentDamageTicks = new List<int>();
        private List<int> recentSevereDamageTicks = new List<int>();
        private int damageHistoryPrunedTick = int.MinValue;

        public override void PostPostApplyDamage(DamageInfo dinfo, float totalDamageDealt)
        {
            base.PostPostApplyDamage(dinfo, totalDamageDealt);
            if (!(totalDamageDealt > 0f) || !(parent is Pawn pawn)
                || pawn.def?.defName != TWLK_TiantuUtility.TiantuRaceDefName
                || Current.Game == null || Find.TickManager == null) return;
            int now = Find.TickManager.TicksGame;
            PruneDamageHistory(now);
            recentDamageTicks.Add(now);
            if (totalDamageDealt >= SevereDamageThreshold) recentSevereDamageTicks.Add(now);
        }

        public void GetRecentDamageCounts(out int damageCount, out int severeDamageCount)
        {
            damageCount = severeDamageCount = 0;
            if (Current.Game == null || Find.TickManager == null) return;
            PruneDamageHistory(Find.TickManager.TicksGame);
            damageCount = recentDamageTicks.Count;
            severeDamageCount = recentSevereDamageTicks.Count;
        }

        private void PruneDamageHistory(int now)
        {
            if (damageHistoryPrunedTick == now) return;
            PruneDamageTicks(recentDamageTicks, now);
            PruneDamageTicks(recentSevereDamageTicks, now);
            damageHistoryPrunedTick = now;
        }

        private static void PruneDamageTicks(List<int> ticks, int now)
        {
            int kept = 0;
            for (int i = 0; i < ticks.Count; i++)
            {
                int tick = ticks[i];
                // Rolling (now - 24h, now], retaining multiple hits in one tick.
                if (tick >= 0 && tick <= now && now - tick < GenDate.TicksPerDay)
                    ticks[kept++] = tick;
            }
            if (kept < ticks.Count) ticks.RemoveRange(kept, ticks.Count - kept);
        }

        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            TWLK_TiantuHealthMigration.Register((Pawn)parent);
        }

        public override List<PawnRenderNode> CompRenderNodes()
        {
            var nodes = TWLK_TiantuOrdinaryBodyUtility.CreateLimbNodes((Pawn)parent);
            return nodes;
        }

        public override string CompInspectStringExtra()
        {
            string inherited = base.CompInspectStringExtra();
            string report = TWLK_InitialHealthRejections.GetReport((Pawn)parent);
            return string.IsNullOrEmpty(inherited) ? report :
                string.IsNullOrEmpty(report) ? inherited : inherited + "\n" + report;
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            if (Scribe.mode == LoadSaveMode.Saving) TWLK_TiantuLifecycleClock.BeforeSave((Pawn)parent);
            Scribe_Values.Look(ref lifecycleVersion, "TWLK_lifecycleVersion", 0);
            Scribe_Values.Look(ref lifecycleFactoryTick, "TWLK_factoryTick", 0L);
            // Version-one fields are read for a one-way migration, never written again.
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                Scribe_Values.Look(ref lifecycleRuntimeTicks, "TWLK_runtimeTicks", 0L);
                Scribe_Values.Look(ref lifecycleTotalTicks, "TWLK_totalHistoryTicks", 0L);
                Scribe_Values.Look(ref lifecycleLastGameTick, "TWLK_historyLastGameTick", 0);
            }
            Scribe_Values.Look(ref lifecycleNewAgeEligible, "TWLK_newAgeEligible", false);
            Scribe_Values.Look(ref lifecycleBackgroundAgeApplied, "TWLK_backgroundAgeApplied", false);
            if (Scribe.mode == LoadSaveMode.PostLoadInit) TWLK_TiantuLifecycleClock.Register((Pawn)parent);
            Scribe_Values.Look(ref lifecycleNewInitializationFailed, "TWLK_lifecycleNewInitializationFailed", false);
            Scribe_Values.Look(ref lifecyclePendingNew, "TWLK_lifecyclePendingNew", false);
            if (Scribe.mode != LoadSaveMode.Saving || lifecyclePendingNew)
            {
            Scribe_Values.Look(ref lifecyclePendingClockStarted, "TWLK_lifecyclePendingClockStarted", false);
            Scribe_Values.Look(ref lifecyclePendingVersion, "TWLK_lifecyclePendingVersion", 0);
            Scribe_Values.Look(ref lifecyclePendingBonusYears, "TWLK_lifecyclePendingBonusYears", 0);
            Scribe_Values.Look(ref lifecyclePendingSource, "TWLK_lifecyclePendingSource", TWLK_TiantuInitialAgeSource.Unknown);
            Scribe_Values.Look(ref lifecyclePendingRequestedRuntimeTicks, "TWLK_lifecyclePendingRequestedRuntimeTicks", -1L);
            Scribe_Values.Look(ref lifecyclePendingRequestedTotalTicks, "TWLK_lifecyclePendingRequestedTotalTicks", -1L);
            Scribe_Values.Look(ref lifecyclePendingOriginalRuntimeTicks, "TWLK_lifecyclePendingOriginalRuntimeTicks", 0L);
            Scribe_Values.Look(ref lifecyclePendingOriginalTotalTicks, "TWLK_lifecyclePendingOriginalTotalTicks", 0L);
            Scribe_Values.Look(ref lifecyclePendingRuntimeTicks, "TWLK_lifecyclePendingRuntimeTicks", 0L);
            Scribe_Values.Look(ref lifecyclePendingTotalTicks, "TWLK_lifecyclePendingTotalTicks", 0L);
            Scribe_Values.Look(ref lifecyclePendingBackground, "TWLK_lifecyclePendingBackground");
            }
            // Loading an existing pawn must never repeat its initial assembly.
            Scribe_Values.Look(ref initialized, "TWLK_generationInitialized", true);
            Scribe_Values.Look(ref generationOrigin, "TWLK_generationOrigin", TWLK_TiantuGenerationOrigin.Unknown);
            Scribe_Values.Look(ref generationPolicyVersion, "TWLK_generationPolicyVersion", 0);
            Scribe_Collections.Look(ref initialHealthRejections, "TWLK_initialHealthRejections", LookMode.Deep);
            Scribe_Values.Look(ref initialHealthRejectionOverflow, "TWLK_initialHealthRejectionOverflow", 0);
            if (Scribe.mode == LoadSaveMode.PostLoadInit) TWLK_InitialHealthRejections.Normalize(this);
            Scribe_Values.Look(ref personalityCoreLost, "TWLK_personalityCoreLost", false);
            if (Scribe.mode == LoadSaveMode.PostLoadInit) TWLK_CoreLifeLoadValidation.Register((Pawn)parent);
            Scribe_Values.Look(ref healthPolicyMigrationVersion, "TWLK_healthPolicyMigrationVersion", 0);
            Scribe_Values.Look(ref healthPolicyMigrationFailed, "TWLK_healthPolicyMigrationFailed", false);
            if (Scribe.mode == LoadSaveMode.PostLoadInit) TWLK_TiantuHealthMigration.Register((Pawn)parent);
            Scribe_Values.Look(ref painSuppressorInitialGrantDone, "TWLK_painSuppressorInitialGrantDone", false);
            Scribe_Defs.Look(ref character, "TWLK_characterProfile");
            Scribe_Defs.Look(ref appearance, "TWLK_appearanceProfile");
            Scribe_Defs.Look(ref initialLoadout, "TWLK_initialLoadout");
            Scribe_Defs.Look(ref bodyAppearance, "TWLK_bodyAppearance");
            Scribe_Defs.Look(ref addonAppearance, "TWLK_addonAppearance");
            Scribe_Defs.Look(ref earAppearance, "TWLK_earAppearance");
            Scribe_Defs.Look(ref tailAppearance, "TWLK_tailAppearance");
            Scribe_Defs.Look(ref antennaAppearance, "TWLK_antennaAppearance");
            Scribe_Defs.Look(ref face, "TWLK_faceAppearance");
            Scribe_Values.Look(ref irisColor, "TWLK_irisColor", Color.white);
            Scribe_Values.Look(ref pupilColor, "TWLK_pupilColor", Color.black);
            Scribe_Values.Look(ref eyeStyle, "TWLK_eyeStyle", TWLK_TiantuEyeStyles.Default);
            Scribe_Values.Look(ref mouthStyle, "TWLK_mouthStyle");
            if (Scribe.mode == LoadSaveMode.Saving && Current.Game != null && Find.TickManager != null)
                PruneDamageHistory(Find.TickManager.TicksGame);
            Scribe_Collections.Look(ref recentDamageTicks, "TWLK_recentDamageTicks", LookMode.Value);
            Scribe_Collections.Look(ref recentSevereDamageTicks, "TWLK_recentSevereDamageTicks", LookMode.Value);
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                recentDamageTicks = recentDamageTicks ?? new List<int>();
                recentSevereDamageTicks = recentSevereDamageTicks ?? new List<int>();
                damageHistoryPrunedTick = int.MinValue;
                // Do not prune during loading: the saved game clock may not
                // have been restored yet. First live query/hit/save does it.
            }
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
                eyeStyle = TWLK_TiantuEyeStyles.Normalize(eyeStyle);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                Pawn pawn = (Pawn)parent;
                TWLK_TiantuOrdinaryBodyUtility.EnsureAppearance(pawn);
                TWLK_TiantuOrdinaryFaceUtility.EnsureAppearance(pawn);
                mouthStyle = TWLK_TiantuMouthStyles.Normalize(mouthStyle, face);
                TWLK_TiantuAppearanceDef locked = TWLK_TiantuColorPolicy.LockedAppearance(pawn);
                if (locked != null) TWLK_TiantuVisualUtility.ApplyInitialColors(pawn, locked, preserveHair: true);
            }
        }
    }

    public static class TWLK_TiantuProfiles
    {
        public const string TusiYuanIdentity = "TusiYuan";

        // 种族扩展只由 ThingDef 决定，而 ThingDef 在 def 加载后不再变化，
        // 所以按 def 缓存（含 null）即可，不需要失效。
        // Def.GetHashCode 返回缓存的 defNameHash、Equals 比 int，
        // 因此这里是 O(1) 的整型比较，替掉每次调用重扫 modExtensions。
        // 本方法是全 Mod 热路径的公共因子（每帧渲染的 ScaleFor、Need 的
        // MaxLevel/CurLevelPercentage getter、Hediff.get_Label、容量计算等）。
        private static readonly Dictionary<ThingDef, TWLK_TiantuRaceExtension> raceCache =
            new Dictionary<ThingDef, TWLK_TiantuRaceExtension>();

        public static TWLK_TiantuRaceExtension Race(Pawn pawn)
        {
            return Race(pawn?.def);
        }

        public static TWLK_TiantuRaceExtension Race(ThingDef def)
        {
            if (def == null)
            {
                return null;
            }

            if (raceCache.TryGetValue(def, out TWLK_TiantuRaceExtension cached))
            {
                return cached;
            }

            TWLK_TiantuRaceExtension race = def.GetModExtension<TWLK_TiantuRaceExtension>();
            raceCache[def] = race;
            return race;
        }

        // 启动期预热：raceCache 在并行渲染路径（ScaleFor 等）上惰性填充，
        // 首次填充必须在主线程完成，避免并发读写 Dictionary（见 TWLK_Startup）。
        internal static void Warmup()
        {
            foreach (ThingDef def in DefDatabase<ThingDef>.AllDefsListForReading)
            {
                Race(def);
            }
        }

        public static TWLK_TiantuCharacterDef Character(Pawn pawn)
        {
            return pawn?.TryGetComp<Comp_TWLK_Tiantu>()?.character ??
                pawn?.kindDef?.GetModExtension<TWLK_TiantuPawnKindExtension>()?.character;
        }

        public static TWLK_TiantuAppearanceDef Appearance(Pawn pawn)
        {
            return pawn?.TryGetComp<Comp_TWLK_Tiantu>()?.appearance ??
                pawn?.kindDef?.GetModExtension<TWLK_TiantuPawnKindExtension>()?.appearance ??
                Race(pawn)?.defaultAppearance;
        }

        public static bool HasTusiYuanProfile(Pawn pawn)
        {
            return Race(pawn) != null && Character(pawn)?.storyIdentity == TusiYuanIdentity;
        }

        public static bool IsTusiYuan(Pawn pawn)
        {
            return pawn != null &&
                Current.Game?.GetComponent<TWLK_GameComponent>()?.tiantu == pawn;
        }

        public static void InitializeNewPawn(Pawn pawn) => InitializeNewPawn(pawn, TWLK_TiantuGenerationOrigin.Unknown);

        public static void InitializeNewPawn(Pawn pawn, TWLK_TiantuGenerationOrigin origin)
        {
            TWLK_TiantuRaceExtension race = Race(pawn);
            if (!TWLK_TiantuGeneration.IsFreshlyConstructed(pawn)) return;
            if (race == null || pawn.Dead || pawn.Destroyed) return;

            Comp_TWLK_Tiantu state = pawn.TryGetComp<Comp_TWLK_Tiantu>();
            if (state == null)
                throw new InvalidOperationException("Tiantu race is missing Comp_TWLK_Tiantu.");
            if (state.initialized) return;
            if (Scribe.mode == LoadSaveMode.Saving)
                throw new InvalidOperationException("Tiantu generation cannot modify a pawn during an active save snapshot.");
            if (state.lifecycleNewInitializationFailed)
                throw new InvalidOperationException("Tiantu new-pawn personal initialization was interrupted; do not replay this partial pawn.");
            // Persisted barrier: any later exception preserves evidence and prevents personal-data replay.
            state.lifecycleNewInitializationFailed = true;

            TWLK_TiantuPawnKindExtension profile =
                pawn.kindDef.GetModExtension<TWLK_TiantuPawnKindExtension>();
            state.character = profile?.character;
            state.appearance = profile?.appearance ?? race.defaultAppearance;
            state.initialLoadout = profile?.loadout;
            bool factory = origin == TWLK_TiantuGenerationOrigin.Factory || origin == TWLK_TiantuGenerationOrigin.Conversion;
            bool fixedCharacter = HasTusiYuanProfile(pawn);

            // Actual operating history is recorded by the source-aware lifecycle.
            if (!HasTusiYuanProfile(pawn)) pawn.gender = Gender.Female;

            TWLK_TiantuPurityUtility.ApplyGenes(pawn, race, state.character, state.appearance);
            TWLK_BackgroundPassionRestoration.Apply(pawn);
            ApplyCharacter(pawn, state.character);
            // Unsafe game/load phases stage exact age/source/background data for a safe retry.
            if (!TWLK_LifecycleGenerationBridge.InitializeNew(pawn))
                throw new InvalidOperationException("Tiantu new-pawn lifecycle plan was rejected; request must be discarded.");
            foreach (TWLK_TiantuTrait trait in race.inherentTraits) ApplyTrait(pawn, trait);
            if (factory || fixedCharacter) ClearFactoryHealth(pawn, race.coreLoadout);
            else ClearBlockedInitialHealth(pawn);
            InstallLoadout(pawn, race.coreLoadout, !factory && !fixedCharacter);
            if (!factory || fixedCharacter) InstallLoadout(pawn, state.initialLoadout, true);
            ApplyAppearance(pawn, state.appearance);
            TWLK_TiantuGenerationAppearance.ApplyExplicitNew(pawn);
            TWLK_TiantuOrdinaryBodyUtility.EnsureAppearance(pawn);
            TWLK_TiantuOrdinaryFaceUtility.EnsureAppearance(pawn);
            TWLK_TiantuMouthStyles.InitializeNewAppearance(pawn);
            TWLK_TiantuIdeologyUtility.ClearIdeology(pawn);
            if (factory || fixedCharacter) pawn.needs?.SetInitialLevels();
            if (pawn.playerSettings != null)
                pawn.playerSettings.hostilityResponse = HostilityResponseMode.Attack;

            state.generationOrigin = origin;
            state.generationPolicyVersion = 1;
            TWLK_TiantuGeneration.GrantInitialSuppressor(pawn, origin);
            TWLK_TiantuVisualUtility.EnsureTiantuVisualData(pawn);
            state.initialized = true;
            state.lifecycleNewInitializationFailed = false;
            TWLK_TiantuLifecycleClock.Register(pawn);
            TWLK_TiantuLifecycleGeneration.TryCommitPending(pawn);
        }

        private static void ApplyCharacter(Pawn pawn, TWLK_TiantuCharacterDef character)
        {
            if (character == null) return;
            if (!string.IsNullOrEmpty(character.nicknameKey))
            {
                pawn.Name = string.IsNullOrEmpty(character.firstNameKey)
                    ? (Name)new NameSingle(TWLK_Translation.Get(character.nicknameKey))
                    : new NameTriple(TWLK_Translation.Get(character.firstNameKey),
                        TWLK_Translation.Get(character.nicknameKey),
                        TWLK_Translation.Get(character.lastNameKey));
            }
            if (pawn.ageTracker != null)
            {
                if (character.biologicalAge >= 0f)
                    pawn.ageTracker.AgeBiologicalTicks = (long)(character.biologicalAge * 3600000L);
                if (character.chronologicalAge >= 0f)
                    pawn.ageTracker.AgeChronologicalTicks = (long)(character.chronologicalAge * 3600000L);
            }
            if (pawn.story != null)
            {
                if (character.childhood != null) pawn.story.Childhood = character.childhood;
                if (character.adulthood != null) pawn.story.Adulthood = character.adulthood;
                if (character.replaceTraits)
                    foreach (Trait trait in pawn.story.traits.allTraits.ToList())
                        pawn.story.traits.RemoveTrait(trait);
            }
            foreach (TWLK_TiantuTrait trait in character.traits) ApplyTrait(pawn, trait);
            if (pawn.skills != null)
            {
                // Only the existing ordinary world roles are training floors.
                // Named/fixed profiles (including Tusi Yuan and development units)
                // and unknown extension profiles retain their authored exact values.
                bool trainingFloor = string.IsNullOrEmpty(character.storyIdentity)
                    && (character.defName == "TWLK_TiantuColonistCharacter"
                    || character.defName == "TWLK_TiantuRecruitCharacter"
                    || character.defName == "TWLK_TiantuRegularCharacter"
                    || character.defName == "TWLK_TiantuEliteCharacter"
                    || character.defName == "TWLK_TiantuTechnicianCharacter"
                    || character.defName == "TWLK_TiantuMerchantCharacter"
                    || character.defName == "TWLK_TiantuLeaderCharacter");
                if (trainingFloor) TWLK_BackgroundPassionDistribution.Apply(pawn);
                foreach (TWLK_TiantuSkill entry in character.skills)
                {
                    SkillRecord skill = pawn.skills.GetSkill(entry.def);
                    if (trainingFloor)
                    {
                        // Level includes aptitude, while GetLevel(false) may hide
                        // stored skill when disabled. Compare the native base value
                        // to avoid double-counting genes or lowering disabled skills.
                        int floor = TWLK_OrdinaryRoleDistribution.TrainingFloor(pawn.thingIDNumber,
                            character.defName, entry.def.defName, entry.level, entry.maximumTrainingLevel);
                        Passion passion = (Passion)TWLK_OrdinaryRoleDistribution.PassionFloor(
                            pawn.thingIDNumber, character.defName, entry.def.defName,
                            (int)entry.passion, entry.minorPassionChance, entry.majorPassionChance);
                        if (skill.levelInt < floor) skill.Level = floor;
                        if ((int)skill.passion < (int)passion) skill.passion = passion;
                    }
                    else
                    {
                        skill.Level = entry.level;
                        skill.passion = entry.passion;
                    }
                }
            }
            if (character.clearStartingApparel && pawn.apparel != null)
            {
                foreach (Apparel apparel in pawn.apparel.WornApparel.ToList())
                {
                    pawn.apparel.Remove(apparel);
                    apparel.Destroy();
                }
            }
        }

        private static void ApplyTrait(Pawn pawn, TWLK_TiantuTrait entry)
        {
            if (pawn.story?.traits == null || entry.def == null) return;
            if (pawn.story.traits.HasTrait(entry.def, entry.degree)) return;
            foreach (Trait existing in pawn.story.traits.allTraits
                .Where(trait => trait.def == entry.def).ToList())
                pawn.story.traits.RemoveTrait(existing);
            pawn.story.traits.GainTrait(new Trait(entry.def, entry.degree, true), true);
        }

        // Factory and conversion explicitly request a newly assembled healthy body.
        // This broad reset is never used for world, rescue, starting or unknown requests.
        private static void ClearFactoryHealth(Pawn pawn, TWLK_TiantuLoadoutDef native)
        {
            if (pawn.health?.hediffSet == null) return;
            foreach (Hediff_MissingPart missing in pawn.health.hediffSet.GetMissingPartsCommonAncestors().ToList())
                pawn.health.RestorePart(missing.Part);
            var keep = new HashSet<HediffDef>(native.modules.Select(m => m.hediff));
            foreach (Hediff hediff in pawn.health.hediffSet.hediffs.Where(h => !keep.Contains(h.def)).ToList())
                pawn.health.RemoveHediff(hediff);
        }

        private static void ClearBlockedInitialHealth(Pawn pawn)
        {
            if (pawn.health?.hediffSet == null) return;
            foreach (Hediff hediff in pawn.health.hediffSet.hediffs
                .Where(h => TWLK_TiantuImmunityUtility.IsBlockedHediffForTiantu(h.def)).ToList())
            {
                TWLK_InitialHealthRejections.Record(pawn, hediff.def);
                pawn.health.RemoveHediff(hediff);
            }
        }

        private static void InstallLoadout(Pawn pawn, TWLK_TiantuLoadoutDef loadout, bool preserveDamage)
        {
            if (loadout == null || pawn.health?.hediffSet == null) return;
            foreach (TWLK_TiantuModule module in loadout.modules)
            {
                if (module.part == null)
                {
                    if (!pawn.health.hediffSet.hediffs.Any(h => h.def == module.hediff && h.Part == null))
                        pawn.health.AddHediff(module.hediff);
                    continue;
                }
                List<BodyPartRecord> parts = pawn.health.hediffSet.GetNotMissingParts()
                    .Where(part => part.def == module.part).Take(module.count).ToList();
                if (!preserveDamage && parts.Count != module.count)
                    throw new InvalidOperationException(loadout.defName + ": missing part " + module.part.defName);
                foreach (BodyPartRecord part in parts)
                    if (!pawn.health.hediffSet.hediffs.Any(h => h.Part == part &&
                        (h.def == module.hediff || (preserveDamage && h.def.addedPartProps != null
                            && module.hediff.defName != "TWLK_AutonomousPersonalityCore"))))
                        pawn.health.AddHediff(module.hediff, part);
            }
        }

        private static void ApplyAppearance(Pawn pawn, TWLK_TiantuAppearanceDef appearance)
        {
            if (pawn.story == null || appearance == null) return;
            pawn.story.bodyType = appearance.bodyType;
            pawn.story.headType = appearance.headType;
            HairDef selectedHair = appearance.hair;
            // Ordinary Tiantu use a stable per-pawn choice from the authored
            // pool. The chosen HairDef is stored by the vanilla story tracker,
            // so reloads and style enforcement never redraw a new hairstyle.
            if (appearance.hairChoices != null && appearance.hairChoices.Count > 0 &&
                Character(pawn)?.storyIdentity != TusiYuanIdentity)
            {
                int index = TWLK_TiantuAppearanceChoice.Index(pawn.thingIDNumber, 0x48616972u, appearance.hairChoices.Count);
                selectedHair = appearance.hairChoices[index] ?? selectedHair;
            }
            pawn.story.hairDef = selectedHair;

            TWLK_TiantuVisualUtility.ApplyInitialColors(pawn, appearance);
        }
    }
}
