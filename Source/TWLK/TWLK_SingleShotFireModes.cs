using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace TWLK
{
    public enum TWLK_SingleShotFireMode : byte
    {
        Automatic,
        SemiAutomatic,
        // 压制：最快弹幕＋最低命中；弹着点附近敌人被短暂压制。
        Suppressive
    }

    public class CompProperties_TWLK_SingleShotFireModes : CompProperties
    {
        public int magazineCapacity = 20;
        public int defaultAmmo = 20;
        public float automaticCooldownFactor = 0.0877193f;
        public float semiAutomaticCooldownFactor = 0.36842105f;
        // 全自动连发档的档间冷却倍率（按枪可配）；负值=继承半自动冷却倍率。
        public float automaticBurstCooldownFactor = -1f;
        // 半自动单发命中倍率（按枪可配）。
        public float semiAutomaticAccuracyFactor = 1.5f;
        // 历史字段：原全自动/压制命中的推导基准，当前射击模式均不读取，
        // 仅为兼容旧 XML 与重生成流程保留。
        public float automaticAccuracyFactor = 0.75f;
        // 压制档冷却/命中倍率（按枪可配）；命中负值=默认距离曲线，
        // 冷却负值=继承 automaticCooldownFactor（原全自动名义射速）。
        public float suppressiveCooldownFactor = -1f;
        public float suppressiveAccuracyFactor = -1f;
        public float reloadTimeSeconds = 2.2f;
        // Opt-in tube loading: the existing saved reload tick is the next
        // cartridge deadline; ammoCount always counts completed cartridges.
        public bool reloadOneRoundAtATime;
        public float reloadRoundTimeSeconds = 0.5f;
        public float idleReloadSeconds = 20f;
        // 1) 持枪贴图：仅影响枪体绘制，绝不进入瞄准饼/枪焰/弹道。
        public Vector3 equipmentDrawOffset = new Vector3(0.08f, 0f, 0.2f);
        // Normalized author-canvas rear-grip center; negative keeps legacy positioning.
        public Vector2 equipmentGrip = new Vector2(-1f, -1f);
        // Desired grip position in the weapon's unrotated XZ plane, in cells.
        public Vector2 equipmentGripTarget = new Vector2(0f, -0.20f);
        public bool useDirectionalBodyOffsets;
        public Vector3 bodyOffset = Vector3.zero;
        public Vector3 bodyOffsetNorth = Vector3.zero;
        public Vector3 bodyOffsetSouth = Vector3.zero;
        public Vector3 bodyOffsetEast = Vector3.zero;
        public Vector3 bodyOffsetWest = Vector3.zero;
        // 旧字段：未开 useDirectionalBodyOffsets 时作为枪体朝向兼容偏移。
        public Vector3 aimPieOffset = Vector3.zero;
        public Vector3 aimPieOffsetNorth = Vector3.zero;
        public Vector3 aimPieOffsetSouth = Vector3.zero;
        public Vector3 aimPieOffsetEast = Vector3.zero;
        public Vector3 aimPieOffsetWest = Vector3.zero;
        // 2) 射击位置：瞄准饼、弹道出膛、弹壳共用；不读 bodyOffset。
        public Vector3 muzzlePositionOffset = Vector3.zero;
        public bool useDirectionalMuzzleOffsets;
        public Vector3 muzzlePositionOffsetNorth = Vector3.zero;
        public Vector3 muzzlePositionOffsetSouth = Vector3.zero;
        public Vector3 muzzlePositionOffsetEast = Vector3.zero;
        public Vector3 muzzlePositionOffsetWest = Vector3.zero;
        // 3) 枪焰位置：仅枪焰/ShotFlash；不读 bodyOffset，也不读射击偏移（可独立配）。
        public bool useDirectionalFlameOffsets;
        public Vector3 flamePositionOffset = new Vector3(float.NaN, 0f, 0f);
        public Vector3 flamePositionOffsetNorth = Vector3.zero;
        public Vector3 flamePositionOffsetSouth = Vector3.zero;
        public Vector3 flamePositionOffsetEast = Vector3.zero;
        public Vector3 flamePositionOffsetWest = Vector3.zero;
        public float aimPieMuzzleFactor = 0.55f;
        public float muzzleForwardOffset = 0.48f;
        // NaN=沿用射击枪口前移；负值=枪尾抛壳。
        public float casingForwardOffset = float.NaN;
        public SoundDef soundCast;
        public SoundDef soundCastSuppressed;
        // 完整改装武器开启；骨架可先关后开。
        public bool enableAttachments = false;
        // BattleRifle / A55 / AK55 / CombatMG
        public string attachmentProfile = "BattleRifle";
        // false = 仅半自动（如 AK55 狙击），不显示模式切换。
        public bool allowFireModeSwitch = true;
        // Two-mode burst weapons opt out of continuous suppressive fire.
        public bool allowSuppressiveFireMode = true;
        public TWLK_SingleShotFireMode defaultFireMode = TWLK_SingleShotFireMode.Automatic;
        // All Tiantu weapons open in suppressive fire unless the weapon opts out of
        // that mode; the per-weapon XML default only applies to opt-out weapons.
        public TWLK_SingleShotFireMode InitialFireMode => !allowSuppressiveFireMode
            ? (defaultFireMode == TWLK_SingleShotFireMode.Suppressive ? TWLK_SingleShotFireMode.Automatic : defaultFireMode)
            : TWLK_SingleShotFireMode.Suppressive;
        // 始终使用消音枪声（A55 固定消音管）。
        public bool forceSuppressedSound = false;
        // 无壳弹药可关；机炮级武器可切大口径弹壳。
        public bool throwCasing = true;
        public TWLK_CasingCaliber casingCaliber = TWLK_CasingCaliber.Small;
        public List<TWLK_AmmoDef> compatibleAmmoDefs;
        public TWLK_AmmoCaliberDef ammoCaliber;
        public bool basicAmmoAvailableInitially;

        public override IEnumerable<string> ConfigErrors(ThingDef parentDef)
        {
            foreach (string e in base.ConfigErrors(parentDef)) yield return e;
            foreach (string e in TWLK_AmmoValidation.WeaponErrors(parentDef, compatibleAmmoDefs, ammoCaliber)) yield return e;
            if (reloadOneRoundAtATime && (reloadRoundTimeSeconds <= 0f ||
                float.IsNaN(reloadRoundTimeSeconds) || float.IsInfinity(reloadRoundTimeSeconds)))
                yield return "[TWLK] Per-round reload time must be finite and positive: " + parentDef.defName;
            if (enableAttachments && !TWLK_WeaponAttachmentProfiles.IsKnownProfile(attachmentProfile)) yield return "[TWLK] Unknown attachment profile: " + attachmentProfile;
        }

        public CompProperties_TWLK_SingleShotFireModes()
        {
            compClass = typeof(Comp_TWLK_SingleShotFireModes);
        }

        // Opt-in, per-weapon runtime ownership of the previous main shot only.
        public bool interruptPreviousShotSound;
    }

    // Selects between two vanilla, one-projectile Verb_Shoot instances. The marker
    // verb classes contain no firing logic and are safe to reuse on future weapons.
    public class Comp_TWLK_SingleShotFireModes : ThingComp,
        ITWLK_FireModeWeapon, ITWLK_WeaponPresentation, ITWLK_WeaponCooldownModifier,
        ITWLK_ShotAmmoConsumer, ITWLK_EquippedWeaponTick,
        ITWLK_ReloadingAmmoWeapon, ITWLK_ProjectileProvider, ITWLK_ProjectileLaunchModifier,
        ITWLK_ModularWeaponStats, ITWLK_DistanceAccuracy, ITWLK_ArmorPenetrationModifier,
        ITWLK_DynamicWeaponGraphic, ITWLK_TargetPriorityWeapon
    {
        private TWLK_SingleShotFireMode fireMode = TWLK_SingleShotFireMode.Automatic;
        private int ammoCount = -1;
        private int reloadCompleteTick = -1;
        private int lastShotTick = -1;
        private TWLK_AmmoDef selectedAmmo;
        // False keeps the default close-range target preference; true favors dangerous targets.
        public bool prioritizeThreat = false;
        // One-time move of pre-fix saves (which stored the old Automatic/threat defaults)
        // onto the reviewed Suppressive/close-range opening state. Written after the
        // first load so a player's later choice is never overwritten again.
        private bool fireModeDefaultsMigrated;
        public string barrelAttachment;
        public string feedAttachment;
        public string sightAttachment;
        public TWLK_AttachmentVisualAdjustment visualAdjustment = new TWLK_AttachmentVisualAdjustment();
        public string gripAttachment;
        public string specialAttachment;
        public string railKnifeAttachment;
        public string stockAttachment;
        public string muzzleAttachment;

        private CompProperties_TWLK_SingleShotFireModes Props =>
            (CompProperties_TWLK_SingleShotFireModes)props;

        public int AmmoCount
        {
            get
            {
                CompleteReloadIfReady();
                return ammoCount;
            }
        }
        public bool AttachmentsEnabled => Props.enableAttachments;
        public string AttachmentProfile =>
            TWLK_WeaponAttachmentProfiles.Normalize(Props.attachmentProfile);
        public bool AllowFireModeSwitch => Props.allowFireModeSwitch;
        public bool AllowSuppressiveFireMode => AllowFireModeSwitch && Props.allowSuppressiveFireMode;
        // Capability, never the currently selected firing mode. Two-mode burst
        // weapons have no sustained automatic mode and keep their base cadence.
        internal static bool AllowsAttachmentCadence(CompProperties_TWLK_SingleShotFireModes props) =>
            props != null && props.allowFireModeSwitch && props.allowSuppressiveFireMode;
        internal bool AttachmentCadenceEnabled => AllowsAttachmentCadence(Props);

        internal static int CapacityForLoadout(CompProperties_TWLK_SingleShotFireModes props,
            string feed, string barrel)
        {
            int capacity = TWLK_WeaponAttachmentProfiles.MagazineCapacity(feed, props.magazineCapacity);
            if (TWLK_WeaponAttachmentProfiles.Normalize(props.attachmentProfile) == "TWLK_Field_LeverRifle")
            {
                if (barrel == "TWLK_FieldBarrel_LeverRifle_Short") capacity -= 3;
                else if (barrel == "TWLK_FieldBarrel_LeverRifle_Long") capacity += 5;
            }
            return Mathf.Max(1, capacity);
        }
        public TWLK_SingleShotFireMode CurrentFireMode => fireMode;
        public bool ThrowCasing => Props.throwCasing;
        public TWLK_CasingCaliber CasingCaliber => Props.casingCaliber;
        public int MagazineCapacity => Mathf.Max(1,
            AttachmentsEnabled
                ? CapacityForLoadout(Props, feedAttachment, barrelAttachment)
                : Props.magazineCapacity);
        public float ReloadTimeSeconds =>
            Props.reloadOneRoundAtATime ? Props.reloadRoundTimeSeconds :
            AttachmentsEnabled
                ? TWLK_WeaponAttachmentProfiles.ReloadTimeSeconds(
                    feedAttachment, Props.reloadTimeSeconds)
                : Props.reloadTimeSeconds;
        public bool IsReloading
        {
            get
            {
                CompleteReloadIfReady();
                return reloadCompleteTick >= 0;
            }
        }
        public TWLK_AmmoDef CurrentAmmo
        {
            get
            {
                EnsureSelectedAmmo();
                return selectedAmmo;
            }
        }
        public IEnumerable<TWLK_AmmoDef> AvailableAmmo =>
            Props.compatibleAmmoDefs?.Where(IsCompatible) ?? Enumerable.Empty<TWLK_AmmoDef>();
        public ThingDef ProjectileForAmmo(TWLK_AmmoDef ammo) =>
            Props.ammoCaliber?.ProjectileFor(ammo);

        ThingDef ITWLK_ProjectileProvider.CurrentProjectile =>
            Props.ammoCaliber?.ProjectileFor(CurrentAmmo);
        Vector3 ITWLK_WeaponPresentation.EquipmentDrawOffset => GunBodyOffset(WeaponWearer());
        IEnumerable<Gizmo> ITWLK_WeaponPresentation.EquippedGizmos => FireModeGizmos();
        float ITWLK_ProjectileLaunchModifier.ProjectileSpeedFactor =>
            AttachmentsEnabled
                ? TWLK_WeaponAttachmentProfiles.ProjectileSpeedFactor(barrelAttachment, muzzleAttachment)
                : 1f;
        float ITWLK_ModularWeaponStats.RangeOffset =>
            AttachmentsEnabled
                ? TWLK_WeaponAttachmentProfiles.RangeOffset(barrelAttachment, specialAttachment, muzzleAttachment)
                : 0f;
        float ITWLK_ModularWeaponStats.WarmupFactor =>
            AttachmentsEnabled && AttachmentCadenceEnabled
                ? TWLK_WeaponAttachmentProfiles.WarmupFactor(sightAttachment, specialAttachment, gripAttachment) *
                  TWLK_WeaponAttachmentProfiles.FeedWarmupFactor(AttachmentProfile, feedAttachment)
                : 1f;
        float ITWLK_ModularWeaponStats.CooldownFactor =>
            AttachmentsEnabled && AttachmentCadenceEnabled
                ? TWLK_WeaponAttachmentProfiles.CooldownFactor(
                    AttachmentProfile, barrelAttachment, gripAttachment, muzzleAttachment, feedAttachment)
                : 1f;
        float ITWLK_ModularWeaponStats.AccuracyFactor =>
            AttachmentsEnabled
                ? TWLK_WeaponAttachmentProfiles.AccuracyFactor(
                    barrelAttachment, sightAttachment, gripAttachment, specialAttachment, muzzleAttachment)
                : 1f;
        float ITWLK_DistanceAccuracy.AccuracyAtDistance(float cells) =>
            AttachmentsEnabled
                ? TWLK_WeaponAttachmentProfiles.AccuracyAtDistance(
                    barrelAttachment, sightAttachment, gripAttachment, specialAttachment, cells, muzzleAttachment)
                : 1f;

        // 全自动连发档的档间冷却倍率与弹数。冷却倍率未按枪配置时继承半自动档；
        // 弹数以武器 def 里全自动 verb 的 burstShotCount 为唯一来源，避免两处漂移。
        internal float AutomaticBurstCooldownFactor =>
            ResolvedAutomaticBurstCooldown(Props);

        internal static float ResolvedAutomaticBurstCooldown(
            CompProperties_TWLK_SingleShotFireModes props) =>
            Mathf.Max(0.01f, props.automaticBurstCooldownFactor < 0f
                ? props.semiAutomaticCooldownFactor
                : props.automaticBurstCooldownFactor);

        public int AutomaticBurstShotCount
        {
            get
            {
                List<VerbProperties> verbs = parent.def?.Verbs;
                if (verbs != null)
                {
                    for (int i = 0; i < verbs.Count; i++)
                    {
                        VerbProperties verb = verbs[i];
                        if (verb != null &&
                            verb.verbClass == typeof(Verb_TWLK_AutomaticSingleShot))
                        {
                            return Mathf.Max(1, verb.burstShotCount);
                        }
                    }
                }

                return 3;
            }
        }

        // 压制档/半自动档命中倍率。解析入口集中在这里，预览面板、
        // 悬停提示与开火补丁共用，防止多处默认值漂移。
        internal float SuppressiveCooldownFactor =>
            ResolvedSuppressiveCooldown(Props);
        internal float SuppressiveAccuracyFactor =>
            ResolvedSuppressiveAccuracy(Props);
        internal float SuppressiveAccuracyFactorAtDistance(float distance) =>
            ResolvedSuppressiveAccuracy(Props, distance);
        internal float SemiAutomaticAccuracyFactor =>
            ResolvedSemiAutomaticAccuracy(Props);

        internal static float ResolvedSuppressiveCooldown(
            CompProperties_TWLK_SingleShotFireModes props) =>
            Mathf.Max(0.01f, props.suppressiveCooldownFactor < 0f
                ? props.automaticCooldownFactor
                : props.suppressiveCooldownFactor);

        internal static float ResolvedSuppressiveAccuracy(
            CompProperties_TWLK_SingleShotFireModes props) =>
            ResolvedSuppressiveAccuracy(props, 40f);

        internal static float ResolvedSuppressiveAccuracy(
            CompProperties_TWLK_SingleShotFireModes props, float distance) =>
            TWLK_Suppression.AccuracyFactorAtDistance(
                distance, props?.suppressiveAccuracyFactor ?? -1f);

        internal static float ResolvedSemiAutomaticAccuracy(
            CompProperties_TWLK_SingleShotFireModes props) =>
            Mathf.Max(0.01f, props.semiAutomaticAccuracyFactor);
        float ITWLK_ArmorPenetrationModifier.ArmorPenetrationFactor =>
            AttachmentsEnabled
                ? TWLK_WeaponAttachmentProfiles.ArmorPenetrationFactor(barrelAttachment, muzzleAttachment)
                : 1f;
        Graphic ITWLK_DynamicWeaponGraphic.DynamicGraphic =>
            AttachmentsEnabled
                ? TWLK_BattleRifleAttachmentGraphics.GraphicFor(this)
                : null;
        bool ITWLK_TargetPriorityWeapon.PrioritizeThreat => prioritizeThreat;

        public override void Initialize(CompProperties props)
        {
            base.Initialize(props);
            // Fresh weapons open in the reviewed initial mode. On save loading this is
            // overwritten by the saved value in PostExposeData immediately afterwards.
            fireMode = Props.InitialFireMode;
            // A weapon created under this build already carries the reviewed defaults;
            // only saves written before the fix (no marker key) need the one-time move.
            fireModeDefaultsMigrated = true;
            EnsureDefaultFireMode();
            EnsureDefaultAttachments();
            if (ammoCount < 0)
            {
                ammoCount = Mathf.Clamp(Props.defaultAmmo, 0, MagazineCapacity);
            }

            EnsureSelectedAmmo();
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(
                ref fireMode,
                "TWLK_singleShotFireMode",
                Props != null ? Props.InitialFireMode : TWLK_SingleShotFireMode.Automatic);
            Scribe_Values.Look(ref ammoCount, "TWLK_fixedMagazineAmmo", -1);
            Scribe_Values.Look(ref reloadCompleteTick, "TWLK_fixedMagazineReloadTick", -1);
            Scribe_Values.Look(ref lastShotTick, "TWLK_fixedMagazineLastShotTick", -1);
            Scribe_Defs.Look(ref selectedAmmo, "TWLK_singleShotSelectedAmmo");
            // The nine previously released starters used this component's small
            // predecessor. Read its keys only when the modular keys are absent.
            if (Scribe.mode == LoadSaveMode.LoadingVars && Props.basicAmmoAvailableInitially &&
                Scribe.loader.curXmlParent["TWLK_fixedMagazineAmmo"] == null)
            {
                Scribe_Values.Look(ref ammoCount, "TWLK_starterAmmo", -1);
                Scribe_Values.Look(ref reloadCompleteTick, "TWLK_starterReloadTick", -1);
                Scribe_Values.Look(ref lastShotTick, "TWLK_starterLastShotTick", -1);
                Scribe_Defs.Look(ref selectedAmmo, "TWLK_starterAmmoType");
            }
            Scribe_Values.Look(ref prioritizeThreat, "TWLK_riflePrioritizeThreat", false);
            Scribe_Values.Look(ref fireModeDefaultsMigrated, "TWLK_fireModeDefaultsMigrated", false);
            if (Scribe.mode == LoadSaveMode.LoadingVars && !fireModeDefaultsMigrated)
            {
                // Pre-fix weapons stored the old defaults. Apply the reviewed opening
                // mode once, then persist the marker with the weapon.
                fireMode = Props != null ? Props.InitialFireMode : TWLK_SingleShotFireMode.Automatic;
                prioritizeThreat = false;
                fireModeDefaultsMigrated = true;
            }
            Scribe_Values.Look(ref barrelAttachment, "TWLK_rifleBarrelAttachment");
            Scribe_Values.Look(ref feedAttachment, "TWLK_rifleFeedAttachment");
            Scribe_Values.Look(ref sightAttachment, "TWLK_rifleSightAttachment");
            Scribe_Values.Look(ref gripAttachment, "TWLK_rifleGripAttachment");
            Scribe_Values.Look(ref specialAttachment, "TWLK_rifleSpecialAttachment");
            Scribe_Values.Look(ref stockAttachment, "TWLK_rifleStockAttachment");
            Scribe_Values.Look(ref railKnifeAttachment, "TWLK_rifleRailKnifeAttachment");
            Scribe_Values.Look(ref muzzleAttachment, "TWLK_rifleMuzzleAttachment");
            Scribe_Deep.Look(ref visualAdjustment, "TWLK_rifleVisualAdjustment");
            if (visualAdjustment == null) visualAdjustment = new TWLK_AttachmentVisualAdjustment();
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                EnsureDefaultFireMode();
                EnsureDefaultAttachments();
                if (ammoCount < 0)
                {
                    ammoCount = Mathf.Clamp(Props.defaultAmmo, 0, MagazineCapacity);
                }
                else
                {
                    ammoCount = Mathf.Clamp(ammoCount, 0, MagazineCapacity);
                }

                if (ammoCount >= MagazineCapacity)
                {
                    reloadCompleteTick = -1;
                }

                EnsureSelectedAmmo();
            }
        }

        // 检查页字符串：选中期间每帧调用，重建含六槽配件摘要的整段文本开销
        // 不小。状态没变（弹药/装填/档位/弹种/配件）时返回同一实例。
        private string _inspectCache;
        private int _iAmmo = -1;
        private int _iMag = -1;
        private bool _iReloading;
        private int _iTenths = -1;
        private int _iFireMode = -1;
        private TWLK_AmmoDef _iAmmoDef;
        private int _iLoadoutRev = -1;
        private string _iRailKnife;
        // 配件槽位改动计数：SetAttachment / EnsureDefaultAttachments 会改槽位。
        private int _loadoutRevision;

        public override string CompInspectStringExtra()
        {
            CompleteReloadIfReady();
            bool reloading = reloadCompleteTick >= 0;
            int tenths = reloading ? Mathf.RoundToInt(ReloadSecondsLeft * 10f) : 0;
            if (_inspectCache != null &&
                _iAmmo == ammoCount && _iMag == MagazineCapacity &&
                _iReloading == reloading && _iTenths == tenths &&
                _iFireMode == (int)fireMode && _iAmmoDef == selectedAmmo &&
                _iLoadoutRev == _loadoutRevision && _iRailKnife == railKnifeAttachment)
            {
                return _inspectCache;
            }

            _iAmmo = ammoCount;
            _iMag = MagazineCapacity;
            _iReloading = reloading;
            _iTenths = tenths;
            _iFireMode = (int)fireMode;
            _iAmmoDef = selectedAmmo;
            _iLoadoutRev = _loadoutRevision;
            _iRailKnife = railKnifeAttachment;

            string line = TWLK_Translation.Format(
                "TWLK_Inspect_Ammo", ammoCount, MagazineCapacity);
            if (IsReloading)
            {
                line += TWLK_Translation.Format(
                    "TWLK_Inspect_Reloading", ReloadSecondsLeft.ToString("0.0"));
            }

            string text = line + TWLK_Translation.Format(
                "TWLK_Inspect_RifleDetails",
                CurrentAmmo == null
                    ? TWLK_Translation.Get("TWLK_Ammo_None")
                    : TWLK_Translation.DefLabel(CurrentAmmo.defName, CurrentAmmo.LabelCap),
                FireModeLabel());
            if (AttachmentsEnabled)
            {
                text += TWLK_Translation.Format(
                    "TWLK_Inspect_Attachments", AttachmentInspectSummary());
            }

            _inspectCache = text;
            return text;
        }

        private string AttachmentInspectSummary()
        {
            string profile = AttachmentProfile;
            List<string> parts = new List<string>();
            if (!string.IsNullOrEmpty(stockAttachment)) AppendInspectSlot(parts, profile, TWLK_BattleRifleAttachmentSlot.Stock, TWLK_BattleRifleAttachmentUtility.SlotLabel(TWLK_BattleRifleAttachmentSlot.Stock));
            AppendInspectSlot(parts, profile, TWLK_BattleRifleAttachmentSlot.Muzzle,
                TWLK_BattleRifleAttachmentUtility.SlotLabel(TWLK_BattleRifleAttachmentSlot.Muzzle));
            AppendInspectSlot(parts, profile, TWLK_BattleRifleAttachmentSlot.Barrel,
                profile?.StartsWith("TWLK_Field_M1911",System.StringComparison.Ordinal)==true
                    ? TWLK_Translation.Get("TWLK_AttachmentSlot_Frame")
                    : TWLK_BattleRifleAttachmentUtility.SlotLabel(TWLK_BattleRifleAttachmentSlot.Barrel));
            AppendInspectSlot(parts, profile, TWLK_BattleRifleAttachmentSlot.Feed,
                TWLK_BattleRifleAttachmentUtility.SlotLabel(TWLK_BattleRifleAttachmentSlot.Feed));
            AppendInspectSlot(parts, profile, TWLK_BattleRifleAttachmentSlot.Sight,
                TWLK_BattleRifleAttachmentUtility.SlotLabel(TWLK_BattleRifleAttachmentSlot.Sight));
            AppendInspectSlot(parts, profile, TWLK_BattleRifleAttachmentSlot.Grip,
                TWLK_BattleRifleAttachmentUtility.SlotLabel(TWLK_BattleRifleAttachmentSlot.Grip));
            AppendInspectSlot(parts, profile, TWLK_BattleRifleAttachmentSlot.Special,
                TWLK_BattleRifleAttachmentUtility.SlotLabel(TWLK_BattleRifleAttachmentSlot.Special));
            return parts.Count == 0
                ? TWLK_Translation.Get("TWLK_None")
                : string.Join(" / ", parts.ToArray());
        }

        private void AppendInspectSlot(
            List<string> parts,
            string profile,
            TWLK_BattleRifleAttachmentSlot slot,
            string label)
        {
            if (!TWLK_WeaponAttachmentProfiles.SlotEnabled(profile, slot))
            {
                return;
            }

            parts.Add(label + " " + AttachmentStatus(slot));
        }

        public string AttachmentDefName(TWLK_BattleRifleAttachmentSlot slot)
        {
            switch (slot)
            {
                case TWLK_BattleRifleAttachmentSlot.Feed:
                    return feedAttachment;
                case TWLK_BattleRifleAttachmentSlot.Sight:
                    return sightAttachment;
                case TWLK_BattleRifleAttachmentSlot.Grip:
                    return gripAttachment;
                case TWLK_BattleRifleAttachmentSlot.Muzzle:
                    return muzzleAttachment;
                case TWLK_BattleRifleAttachmentSlot.Special:
                    return specialAttachment;
                case TWLK_BattleRifleAttachmentSlot.Stock: return stockAttachment;
                default:
                    return barrelAttachment;
            }
        }

        public void SetAttachment(TWLK_BattleRifleAttachmentSlot slot, string defName)
        {
            // A fixed weapon must also reject direct/API or stale-job setters.
            if (!AttachmentsEnabled)
            {
                EnsureDefaultAttachments();
                return;
            }
            NormalizeTacticalAttachments();
            string profile = AttachmentProfile;
            defName = TWLK_AttachmentSelection.PrimarySlot(slot)
                ? TWLK_AttachmentSelection.CanonicalId(profile, slot, defName)
                : TWLK_CommonAttachmentRemoval.CanonicalId(TWLK_MilitiaPDW.CanonicalId(defName));
            var extension = TWLK_ExtensionRegistry.WeaponProfile(profile);
            if (extension != null && !extension.enabledSlots.Contains(slot))
            {
                // A fixed factory structure is not an interchangeable slot.
                // Enforce the same policy for direct setters and saved jobs.
                EnsureDefaultAttachments();
                return;
            }
            switch (slot)
            {
                case TWLK_BattleRifleAttachmentSlot.Feed:
                    feedAttachment = string.IsNullOrEmpty(defName)
                        ? TWLK_AttachmentSelection.CanonicalId(profile, TWLK_BattleRifleAttachmentSlot.Feed, TWLK_WeaponAttachmentProfiles.DefaultFeed(profile))
                        : defName;
                    ammoCount = Mathf.Min(ammoCount, MagazineCapacity);
                    break;
                case TWLK_BattleRifleAttachmentSlot.Sight:
                    sightAttachment = defName;
                    break;
                case TWLK_BattleRifleAttachmentSlot.Grip:
                    gripAttachment = defName;
                    break;
                case TWLK_BattleRifleAttachmentSlot.Muzzle:
                    muzzleAttachment = defName;
                    break;
                case TWLK_BattleRifleAttachmentSlot.Stock:
                    if (!TWLK_StockMount.Valid(profile, defName)) return;
                    stockAttachment = defName;
                    break;
                case TWLK_BattleRifleAttachmentSlot.Special:
                    if (defName == TWLK_RailKnifeMelee.AttachmentId)
                        railKnifeAttachment = defName;
                    else
                        specialAttachment = defName;
                    break;
                default:
                    barrelAttachment = string.IsNullOrEmpty(defName)
                        ? TWLK_WeaponAttachmentProfiles.DefaultBarrel(profile)
                        : defName;
                    break;
            }
            if (!TWLK_StockMount.Valid(profile, stockAttachment)) stockAttachment = null;
            TWLK_CommonAttachmentRemoval.Clean(profile, ref barrelAttachment, ref sightAttachment, ref gripAttachment, ref specialAttachment, ref muzzleAttachment, ref railKnifeAttachment);
            // A shorter tube must not retain rounds beyond its new capacity;
            // fitting a longer tube does not create ammunition.
            ammoCount = Mathf.Min(ammoCount, MagazineCapacity);
            _loadoutRevision++;
        }

        private string AttachmentStatus(TWLK_BattleRifleAttachmentSlot slot)
        {
            string label = TWLK_WeaponAttachmentProfiles.AttachmentLabel(
                AttachmentProfile, AttachmentDefName(slot));
            if (slot == TWLK_BattleRifleAttachmentSlot.Special && !string.IsNullOrEmpty(railKnifeAttachment))
            {
                string knifeLabel = TWLK_WeaponAttachmentProfiles.AttachmentLabel(AttachmentProfile, railKnifeAttachment);
                return string.IsNullOrEmpty(specialAttachment) ? knifeLabel : label + " + " + knifeLabel;
            }
            return label;
        }

        private void NormalizeTacticalAttachments()
        {
            if (specialAttachment == TWLK_RailKnifeMelee.AttachmentId)
            {
                if (visualAdjustment == null) visualAdjustment = new TWLK_AttachmentVisualAdjustment();
                visualAdjustment.MigrateLegacyKnife();
            }
            TWLK_TacticalAttachments.NormalizeLegacy(ref specialAttachment, ref railKnifeAttachment);
        }

        private void EnsureDefaultFireMode()
        {
            // 仅半自动武器强制半自动；可切换武器读档后保留已存 fireMode。
            if (!AllowFireModeSwitch)
            {
                fireMode = TWLK_SingleShotFireMode.SemiAutomatic;
            }
            else if (!AllowSuppressiveFireMode && fireMode == TWLK_SingleShotFireMode.Suppressive)
                fireMode = TWLK_SingleShotFireMode.SemiAutomatic;
        }

        private void EnsureDefaultAttachments()
        {
            if (!AttachmentsEnabled)
            {
                // Removed optional fittings from older saves cannot retain their
                // stat/lighting/knife effects after a weapon becomes fixed.
                // Keep factory IDs for decoding; ammo/reload state is untouched.
                barrelAttachment = TWLK_WeaponAttachmentProfiles.DefaultBarrel(AttachmentProfile);
                feedAttachment = TWLK_WeaponAttachmentProfiles.DefaultFeed(AttachmentProfile);
                sightAttachment = gripAttachment = specialAttachment = null;
                muzzleAttachment = railKnifeAttachment = stockAttachment = null;
                visualAdjustment = new TWLK_AttachmentVisualAdjustment();
                _loadoutRevision++;
                return;
            }

            string profile = AttachmentProfile;
            NormalizeTacticalAttachments();
            barrelAttachment = TWLK_AttachmentSelection.CanonicalId(profile, TWLK_BattleRifleAttachmentSlot.Barrel, barrelAttachment);
            feedAttachment = TWLK_AttachmentSelection.CanonicalId(profile, TWLK_BattleRifleAttachmentSlot.Feed, feedAttachment);
            sightAttachment = TWLK_MilitiaPDW.CanonicalId(sightAttachment);
            gripAttachment = TWLK_MilitiaPDW.CanonicalId(gripAttachment);
            specialAttachment = TWLK_MilitiaPDW.CanonicalId(specialAttachment);
            if (!TWLK_StockMount.Valid(profile, stockAttachment)) stockAttachment = null;
            TWLK_CommonAttachmentRemoval.Clean(profile, ref barrelAttachment, ref sightAttachment, ref gripAttachment, ref specialAttachment, ref muzzleAttachment, ref railKnifeAttachment);
            var extension = TWLK_ExtensionRegistry.WeaponProfile(profile);
            if (string.IsNullOrEmpty(barrelAttachment) ||
                (extension != null && !extension.enabledSlots.Contains(TWLK_BattleRifleAttachmentSlot.Barrel)))
            {
                barrelAttachment = TWLK_WeaponAttachmentProfiles.DefaultBarrel(profile);
            }

            if (string.IsNullOrEmpty(feedAttachment) ||
                (extension != null && !extension.enabledSlots.Contains(TWLK_BattleRifleAttachmentSlot.Feed)))
            {
                feedAttachment = TWLK_WeaponAttachmentProfiles.DefaultFeed(profile);
            }
            barrelAttachment = TWLK_AttachmentSelection.CanonicalId(profile, TWLK_BattleRifleAttachmentSlot.Barrel, barrelAttachment);
            feedAttachment = TWLK_AttachmentSelection.CanonicalId(profile, TWLK_BattleRifleAttachmentSlot.Feed, feedAttachment);
            _loadoutRevision++;
        }

        void ITWLK_ShotAmmoConsumer.NotifySuccessfulShot()
        {
            if (Props.reloadOneRoundAtATime)
            {
                CompleteReloadIfReady();
                // An actual shot interrupts insertion without losing cartridges
                // whose deadlines have already elapsed.
                reloadCompleteTick = -1;
            }
            ammoCount = Mathf.Max(0, ammoCount - 1);
            lastShotTick = Find.TickManager?.TicksGame ?? lastShotTick;
            if (ammoCount == 0)
            {
                StartReload();
            }
        }

        bool ITWLK_ShotAmmoConsumer.HasAmmo
        {
            get
            {
                CompleteReloadIfReady();
                if (ammoCount == 0 && !IsReloading)
                {
                    StartReload();
                }

                return ammoCount > 0 && (Props.reloadOneRoundAtATime || !IsReloading);
            }
        }

        public bool TrySelectAmmo(TWLK_AmmoDef ammo)
        {
            CompleteReloadIfReady();
            if (IsReloading || ammo == CurrentAmmo || !IsCompatible(ammo))
            {
                return false;
            }

            selectedAmmo = ammo;
            ammoCount = 0;
            StartReload();
            return true;
        }

        void ITWLK_EquippedWeaponTick.NotifyEquippedTick(Pawn wearer)
        {
            if (Find.TickManager == null)
            {
                return;
            }

            int ticksGame = Find.TickManager.TicksGame;
            // Tube loading progresses on its actual 30-tick deadlines rather
            // than waiting for the ordinary one-second idle-reload scan.
            if (Props.reloadOneRoundAtATime && reloadCompleteTick >= 0)
                CompleteReloadIfReady();
            if ((ticksGame + parent.thingIDNumber) % 60 != 0)
            {
                return;
            }

            CompleteReloadIfReady();
            if (reloadCompleteTick >= 0 || ammoCount >= MagazineCapacity || lastShotTick < 0)
            {
                return;
            }

            int idleTicks = Mathf.Max(1, Mathf.RoundToInt(Props.idleReloadSeconds * 60f));
            if (ticksGame - lastShotTick >= idleTicks)
            {
                StartReload();
            }
        }

        private float ReloadSecondsLeft
        {
            get
            {
                if (!IsReloading || Find.TickManager == null)
                {
                    return 0f;
                }

                return Mathf.Max(0f, (reloadCompleteTick - Find.TickManager.TicksGame) / 60f);
            }
        }

        Vector3 ITWLK_WeaponPresentation.AimPieOffset(Thing shooter)
        {
            // 瞄准饼只读射击链，不读持枪贴图偏移。
            Vector3 offset = ShootBaseOffset(shooter);
            if (!(shooter is Pawn pawn))
            {
                return offset;
            }

            LocalTargetInfo focus = CurrentAimFocus(pawn);
            if (!focus.IsValid)
            {
                return offset;
            }

            Vector3 basePos = shooter.DrawPos + offset;
            Vector3 dir = focus.CenterVector3 - basePos;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.0001f)
            {
                return offset;
            }

            Vector3 anchor = AttachmentProfile == TWLK_MilitiaPDW.Profile ? basePos : pawn.DrawPos + GunBodyOffset(pawn);
            return Vector3.Lerp(anchor, MuzzleWorldPos(pawn, focus.CenterVector3),
                Mathf.Clamp01(Props.aimPieMuzzleFactor)) - pawn.DrawPos;
        }

        // 仅枪体贴图。
        public Vector3 GunBodyOffset(Thing shooter)
        {
            return Props.equipmentDrawOffset + BodyOffsetForFacing(shooter);
        }

        // 射击基准：瞄准饼/弹道/弹壳；不含 bodyOffset。
        public Vector3 ShootBaseOffset(Thing shooter)
        {
            return Props.equipmentDrawOffset + MuzzlePositionOffsetForFacing(shooter);
        }

        // 枪焰基准：仅火焰；不含 bodyOffset。未配 flame 时回退到射击基准。
        public Vector3 FlameBaseOffset(Thing shooter)
        {
            return Props.equipmentDrawOffset + FlamePositionOffsetForFacing(shooter);
        }

        private float MuzzleForwardOffset => Mathf.Max(0f, Props.muzzleForwardOffset +
            (AttachmentProfile == TWLK_MilitiaPDW.Profile
                ? TWLK_MilitiaPDW.MuzzleExtension(barrelAttachment, parent.def.graphicData.drawSize.x) : 0f));

        public Vector3 MuzzleWorldPos(Thing shooter, Vector3 targetCenter)
        {
            if (TWLK_WeaponMuzzleGeometry.TryWorldPosition(shooter as Pawn, parent, targetCenter,
                GunBodyOffset(shooter), false, out Vector3 muzzle)) return muzzle;
            if (AttachmentProfile == TWLK_MilitiaPDW.Profile && shooter is Pawn pawn)
                return TWLK_MilitiaPDW.MuzzleWorldPosition(pawn, parent, barrelAttachment, targetCenter, GunBodyOffset(pawn));
            return WorldPosAlongAim(
                shooter,
                targetCenter,
                ShootBaseOffset(shooter),
                MuzzleForwardOffset);
        }

        public Vector3 FlameWorldPos(Thing shooter, Vector3 targetCenter)
        {
            if (TWLK_WeaponMuzzleGeometry.TryWorldPosition(shooter as Pawn, parent, targetCenter,
                GunBodyOffset(shooter), false, out Vector3 muzzle)) return muzzle;
            if (AttachmentProfile == TWLK_MilitiaPDW.Profile && shooter is Pawn pawn)
                return TWLK_MilitiaPDW.MuzzleWorldPosition(pawn, parent, barrelAttachment, targetCenter, GunBodyOffset(pawn));
            return WorldPosAlongAim(
                shooter,
                targetCenter,
                FlameBaseOffset(shooter),
                MuzzleForwardOffset);
        }

        public Vector3 CasingWorldPos(Thing shooter, Vector3 targetCenter)
        {
            if (TWLK_WeaponMuzzleGeometry.TryWorldPosition(shooter as Pawn, parent, targetCenter,
                GunBodyOffset(shooter), true, out Vector3 casing)) return casing;
            float forward = float.IsNaN(Props.casingForwardOffset)
                ? Mathf.Max(0f, Props.muzzleForwardOffset)
                : Props.casingForwardOffset;
            return WorldPosAlongAim(shooter, targetCenter, ShootBaseOffset(shooter), forward);
        }

        private static Vector3 WorldPosAlongAim(
            Thing shooter, Vector3 targetCenter, Vector3 baseOffset, float forward)
        {
            if (shooter == null)
            {
                return Vector3.zero;
            }

            Vector3 basePos = shooter.DrawPos + baseOffset;
            Vector3 dir = targetCenter - basePos;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.0001f)
            {
                return basePos;
            }

            return basePos + dir.normalized * forward;
        }

        private Vector3 BodyOffsetForFacing(Thing shooter)
        {
            if (Props.useDirectionalBodyOffsets)
            {
                return FacingVector(
                    shooter,
                    Props.bodyOffset,
                    Props.bodyOffsetNorth,
                    Props.bodyOffsetSouth,
                    Props.bodyOffsetEast,
                    Props.bodyOffsetWest);
            }

            // 兼容旧 XML：aimPieOffset* 曾兼作枪体朝向。
            return FacingVector(
                shooter,
                Props.aimPieOffset,
                Props.aimPieOffsetNorth,
                Props.aimPieOffsetSouth,
                Props.aimPieOffsetEast,
                Props.aimPieOffsetWest);
        }

        private Vector3 MuzzlePositionOffsetForFacing(Thing shooter)
        {
            if (!Props.useDirectionalMuzzleOffsets)
            {
                return Props.muzzlePositionOffset;
            }

            return FacingVector(
                shooter,
                Props.muzzlePositionOffset,
                Props.muzzlePositionOffsetNorth,
                Props.muzzlePositionOffsetSouth,
                Props.muzzlePositionOffsetEast,
                Props.muzzlePositionOffsetWest);
        }

        private Vector3 FlamePositionOffsetForFacing(Thing shooter)
        {
            if (!Props.useDirectionalFlameOffsets)
            {
                if (float.IsNaN(Props.flamePositionOffset.x))
                {
                    return MuzzlePositionOffsetForFacing(shooter);
                }

                return Props.flamePositionOffset;
            }

            return FacingVector(
                shooter,
                float.IsNaN(Props.flamePositionOffset.x)
                    ? Props.muzzlePositionOffset
                    : Props.flamePositionOffset,
                Props.flamePositionOffsetNorth,
                Props.flamePositionOffsetSouth,
                Props.flamePositionOffsetEast,
                Props.flamePositionOffsetWest);
        }

        private static Vector3 FacingVector(
            Thing shooter,
            Vector3 fallback,
            Vector3 north,
            Vector3 south,
            Vector3 east,
            Vector3 west)
        {
            Rot4 facing = Rot4.South;
            if (shooter is Pawn pawn)
            {
                facing = pawn.Rotation;
            }

            if (facing == Rot4.North)
            {
                return north;
            }

            if (facing == Rot4.South)
            {
                return south;
            }

            if (facing == Rot4.East)
            {
                return east;
            }

            if (facing == Rot4.West)
            {
                return west;
            }

            return fallback;
        }

        public Vector3 FacingAimFineTune(Thing shooter)
        {
            return BodyOffsetForFacing(shooter);
        }

        private Pawn WeaponWearer()
        {
            return (parent?.ParentHolder as Pawn_EquipmentTracker)?.pawn;
        }

        private static LocalTargetInfo CurrentAimFocus(Pawn pawn)
        {
            if (pawn?.stances?.curStance is Stance_Busy busy && busy.focusTarg.IsValid)
            {
                return busy.focusTarg;
            }

            return LocalTargetInfo.Invalid;
        }

        public bool UsesSuppressedSound =>
            Props.forceSuppressedSound ||
            (AttachmentsEnabled &&
             TWLK_WeaponAttachmentProfiles.HasSuppressor(muzzleAttachment));

        public SoundDef ResolveShotSound(SoundDef fallback)
        {
            if (UsesSuppressedSound)
            {
                return Props.soundCastSuppressed
                    ?? DefDatabase<SoundDef>.GetNamedSilentFail(
                        "TWLK_Shot_BattleRifle_Suppressed")
                    ?? fallback;
            }

            return Props.soundCast
                ?? DefDatabase<SoundDef>.GetNamedSilentFail("TWLK_Shot_BattleRifle")
                ?? fallback;
        }

        void ITWLK_ProjectileLaunchModifier.AdjustLaunchOrigin(
            Projectile projectile,
            Thing launcher,
            ref Vector3 origin,
            LocalTargetInfo usedTarget,
            LocalTargetInfo intendedTarget)
        {
            if (launcher == null)
            {
                return;
            }

            LocalTargetInfo target = intendedTarget.IsValid ? intendedTarget : usedTarget;
            Vector3 targetCenter = target.IsValid
                ? target.CenterVector3
                : origin + Vector3.forward;
            // 各枪型自行解析发射坐标；民兵 PDW 与自身实际持枪变换对齐。
            origin = ClampToMap(
                MuzzleWorldPos(launcher, targetCenter),
                launcher.Map);
        }

        private static Vector3 ClampToMap(Vector3 pos, Map map)
        {
            if (map == null)
            {
                return pos;
            }

            float min = 0.1f;
            float maxX = map.Size.x - 0.1f;
            float maxZ = map.Size.z - 0.1f;
            pos.x = Mathf.Clamp(pos.x, min, maxX);
            pos.z = Mathf.Clamp(pos.z, min, maxZ);
            return pos;
        }

        bool ITWLK_FireModeWeapon.IsWeaponVerb(Verb verb)
        {
            return verb is Verb_TWLK_AutomaticSingleShot ||
                verb is Verb_TWLK_SemiAutomaticSingleShot ||
                verb is Verb_TWLK_SuppressiveSingleShot;
        }

        bool ITWLK_FireModeWeapon.IsActiveVerb(Verb verb)
        {
            if (!AllowFireModeSwitch)
            {
                // Keep legacy verb indices for saved jobs, but fixed weapons
                // with a semi-automatic verb must only activate that verb.
                if (verb is Verb_TWLK_SemiAutomaticSingleShot) return true;
                List<VerbProperties> declared = parent?.def?.Verbs;
                if (declared != null)
                    for (int i = 0; i < declared.Count; i++)
                        if (declared[i]?.verbClass == typeof(Verb_TWLK_SemiAutomaticSingleShot))
                            return false;
                // Older extension weapons without a semi verb retain their
                // previous fixed-mode fallback.
                return verb is Verb_TWLK_AutomaticSingleShot ||
                    verb is Verb_TWLK_SuppressiveSingleShot;
            }

            if (fireMode == TWLK_SingleShotFireMode.Suppressive)
            {
                return verb is Verb_TWLK_SuppressiveSingleShot;
            }

            return fireMode == TWLK_SingleShotFireMode.Automatic
                ? verb is Verb_TWLK_AutomaticSingleShot
                : verb is Verb_TWLK_SemiAutomaticSingleShot;
        }

        bool ITWLK_TargetPriorityWeapon.UsesTargetPriority(Verb currentVerb)
        {
            return currentVerb is Verb_TWLK_AutomaticSingleShot ||
                currentVerb is Verb_TWLK_SemiAutomaticSingleShot ||
                currentVerb is Verb_TWLK_SuppressiveSingleShot;
        }

        public void ToggleTargetPriority()
        {
            prioritizeThreat = !prioritizeThreat;
        }

        public string TargetPriorityLabel()
        {
            return TWLK_Translation.Get(
                prioritizeThreat ? "TWLK_TargetPriority_Threat" : "TWLK_TargetPriority_Close");
        }

        public string TargetPriorityDesc()
        {
            return TWLK_Translation.Get(
                prioritizeThreat
                    ? "TWLK_TargetPriority_RifleThreatDesc"
                    : "TWLK_TargetPriority_RifleCloseDesc");
        }

        float ITWLK_WeaponCooldownModifier.CooldownFactorFor(Verb ownerVerb)
        {
            if (ownerVerb is Verb_TWLK_AutomaticSingleShot)
            {
                return AutomaticBurstCooldownFactor;
            }

            if (ownerVerb is Verb_TWLK_SuppressiveSingleShot)
            {
                return SuppressiveCooldownFactor;
            }

            return ownerVerb is Verb_TWLK_SemiAutomaticSingleShot
                ? Mathf.Max(0.01f, Props.semiAutomaticCooldownFactor)
                : 1f;
        }

        // —— gizmo 复用：选中/征召期间 RimWorld 每帧都取 gizmo ——
        // 原实现每帧新建 4 个 Command 并格式化十几个字符串（含弹药悬停的完整
        // 弹道数据），选中一个持 mod 枪的小人每帧多出 ~2KB 垃圾。命令实例只建
        // 一次；每帧先比对状态戳，状态没变就零分配地返回同一组实例。
        private Command_TWLK_FireModeSelect _modeCmd;
        private Command_TWLK_AmmoSelect _ammoCmd;
        private TWLK_DisablableCommand _priorityCmd;
        private TWLK_DisablableCommand _reloadCmd;
        private List<Gizmo> _gizmoList;
        private int _stFireMode = -1;
        private bool _stReloading;
        private int _stReloadTenths = -1;
        private int _stAmmo = -1;
        private int _stMag = -1;
        private TWLK_AmmoDef _stAmmoDef;
        private bool _stPrioritize;
        private int _stLoadoutRev = -1;

        private IEnumerable<Gizmo> FireModeGizmos()
        {
            if (_gizmoList == null)
            {
                BuildGizmos();
            }

            RefreshGizmoState();
            return _gizmoList;
        }

        private void BuildGizmos()
        {
            _modeCmd = new Command_TWLK_FireModeSelect(BuildFireModeMenu)
            {
                defaultDesc = FireModeDescText(),
                icon = TexCommand.Attack,
                action = () =>
                {
                    fireMode = fireMode == TWLK_SingleShotFireMode.Automatic
                        ? TWLK_SingleShotFireMode.SemiAutomatic
                        : fireMode == TWLK_SingleShotFireMode.SemiAutomatic && AllowSuppressiveFireMode
                            ? TWLK_SingleShotFireMode.Suppressive
                            : TWLK_SingleShotFireMode.Automatic;
                    Messages.Message(
                        TWLK_Translation.Format(
                            "TWLK_Message_RifleFireModeChanged",
                            parent.LabelCap,
                            FireModeLabel()),
                        parent,
                        MessageTypeDefOf.TaskCompletion,
                        historical: false);
                }
            };

            _ammoCmd = new Command_TWLK_AmmoSelect(
                this,
                parent,
                TWLK_Translation.DefLabel(parent.def?.defName, parent.LabelCap));

            _priorityCmd = new TWLK_DisablableCommand
            {
                icon = TexCommand.Attack,
                action = () =>
                {
                    ToggleTargetPriority();
                    Messages.Message(
                        TWLK_Translation.Format(
                            "TWLK_Message_RifleTargetPriorityChanged",
                            TWLK_Translation.DefLabel(parent.def?.defName, parent.LabelCap),
                            TargetPriorityLabel()),
                        parent,
                        MessageTypeDefOf.TaskCompletion,
                        historical: false);
                }
            };

            _reloadCmd = new TWLK_DisablableCommand
            {
                defaultDesc = TWLK_Translation.Format(
                    Props.reloadOneRoundAtATime ? "TWLK_Command_RoundReloadDesc" : "TWLK_Command_RifleReloadDesc",
                    ReloadTimeSeconds.ToString("0.#"),
                    MagazineCapacity,
                    Props.idleReloadSeconds.ToString("0.#")),
                icon = TexCommand.DesirePower,
                action = () => { if (!TryInterruptReload()) StartReload(); }
            };

            _gizmoList = new List<Gizmo>(4);
            if (AllowFireModeSwitch)
            {
                _gizmoList.Add(_modeCmd);
            }

            _gizmoList.Add(_ammoCmd);
            _gizmoList.Add(_priorityCmd);
            _gizmoList.Add(_reloadCmd);
        }

        private void RefreshGizmoState()
        {
            CompleteReloadIfReady();
            bool reloading = reloadCompleteTick >= 0;
            int reloadTenths = reloading
                ? Mathf.RoundToInt(ReloadSecondsLeft * 10f)
                : 0;
            bool magFull = ammoCount >= MagazineCapacity;

            if (_stFireMode != (int)fireMode)
            {
                _stFireMode = (int)fireMode;
                _modeCmd.defaultLabel = TWLK_Translation.Format(
                    "TWLK_Command_FireModeLabel", FireModeLabel());
            }

            // Always refresh: the cached command objects survive re-drafting and save
            // loading, so a change-only refresh leaves an empty or stale label.
            {
                _stPrioritize = prioritizeThreat;
                _priorityCmd.defaultLabel = TargetPriorityLabel();
                _priorityCmd.defaultDesc = TargetPriorityDesc() +
                    "\n" + TWLK_Translation.Get("TWLK_TargetPriority_PlayerTargetNote");
            }

            if (_stLoadoutRev != _loadoutRevision)
            {
                // 换弹秒数随供弹配件变化，改装后刷新 reload 命令的描述。
                _stLoadoutRev = _loadoutRevision;
                _reloadCmd.defaultDesc = TWLK_Translation.Format(
                    Props.reloadOneRoundAtATime ? "TWLK_Command_RoundReloadDesc" : "TWLK_Command_RifleReloadDesc",
                    ReloadTimeSeconds.ToString("0.#"),
                    MagazineCapacity,
                    Props.idleReloadSeconds.ToString("0.#"));
            }

            if (_stAmmo != ammoCount || _stMag != MagazineCapacity)
            {
                _stAmmo = ammoCount;
                _stMag = MagazineCapacity;
                _ammoCmd.defaultLabel = TWLK_Translation.Format(
                    "TWLK_Command_AmmoLabel", ammoCount, MagazineCapacity);
            }

            if (_stAmmoDef != selectedAmmo)
            {
                _stAmmoDef = selectedAmmo;
                _ammoCmd.RefreshAmmoState();
            }

            if (_stReloading != reloading || _stReloadTenths != reloadTenths)
            {
                _stReloading = reloading;
                _stReloadTenths = reloadTenths;
                _reloadCmd.defaultLabel = reloading
                    ? (Props.reloadOneRoundAtATime ? TWLK_Translation.Get("CancelButton") + " · " : "") + TWLK_Translation.Format(
                        "TWLK_Command_Reloading", ReloadSecondsLeft.ToString("0.0"))
                    : TWLK_Translation.Format(
                        "TWLK_Command_Reload", ReloadTimeSeconds.ToString("0.#"));
            }

            // 每帧都写，但只是字段赋值；取值全部来自翻译缓存，无分配。
            // 注意不要走 Command.Disable——它会把原因逐次叠加。
            string reloadingReason = reloading
                ? TWLK_Translation.Get("TWLK_Disabled_Reloading")
                : null;
            _modeCmd.SetDisabledState(reloading, reloadingReason);
            _ammoCmd.SetDisabledState(reloading, reloadingReason);
            _priorityCmd.SetDisabledState(reloading, reloadingReason);
            _reloadCmd.SetDisabledState(
                (reloading && !Props.reloadOneRoundAtATime) || magFull,
                reloading && !Props.reloadOneRoundAtATime
                    ? reloadingReason
                    : magFull
                        ? TWLK_Translation.Get("TWLK_Disabled_MagazineFull")
                        : null);
        }

        private void StartReload()
        {
            CompleteReloadIfReady();
            if (reloadCompleteTick >= 0 || ammoCount >= MagazineCapacity ||
                Find.TickManager == null)
            {
                return;
            }

            int duration = Mathf.Max(1, Mathf.RoundToInt(ReloadTimeSeconds * 60f));
            reloadCompleteTick = Find.TickManager.TicksGame + duration;
        }

        public bool TryInterruptReload()
        {
            if (!Props.reloadOneRoundAtATime) return false;
            CompleteReloadIfReady();
            if (reloadCompleteTick < 0) return false;
            reloadCompleteTick = -1;
            // Manual cancellation receives the same idle grace as a shot.
            lastShotTick = Find.TickManager?.TicksGame ?? lastShotTick;
            return true;
        }

        private void CompleteReloadIfReady()
        {
            if (reloadCompleteTick < 0 || Find.TickManager == null ||
                Find.TickManager.TicksGame < reloadCompleteTick)
            {
                return;
            }

            if (Props.reloadOneRoundAtATime)
            {
                int interval = Mathf.Max(1, Mathf.RoundToInt(Props.reloadRoundTimeSeconds * 60f));
                // Catch up elapsed insertion deadlines after a sparse tick or
                // load, without granting a cartridge whose deadline is future.
                while (reloadCompleteTick >= 0 && Find.TickManager.TicksGame >= reloadCompleteTick)
                {
                    ammoCount = Mathf.Min(MagazineCapacity, ammoCount + 1);
                    reloadCompleteTick = ammoCount >= MagazineCapacity ? -1 : reloadCompleteTick + interval;
                }
                return;
            }

            ammoCount = MagazineCapacity;
            reloadCompleteTick = -1;
        }

        private bool IsCompatible(TWLK_AmmoDef ammo)
        {
            return ammo != null && Props.compatibleAmmoDefs != null &&
                Props.compatibleAmmoDefs.Contains(ammo) && (ammo.IsUnlocked ||
                    (Props.basicAmmoAvailableInitially && Props.compatibleAmmoDefs.FirstOrDefault() == ammo)) &&
                Props.ammoCaliber?.ProjectileFor(ammo) != null;
        }

        private void EnsureSelectedAmmo()
        {
            // RMG120 now has its own HE selector. Preserve the old launcher HE
            // selection and loaded state; shared autocannon HE remains untouched.
            if (parent.def?.defName == "TWLK_Reserved_Weapon_ArmorPiercingLauncher" &&
                selectedAmmo?.defName == "TWLK_Ammo_30mm_HE")
            {
                var launcherHE = DefDatabase<TWLK_AmmoDef>.GetNamedSilentFail(
                    "TWLK_Ammo_FieldHE");
                if (launcherHE != null && Props.compatibleAmmoDefs != null &&
                    Props.compatibleAmmoDefs.Contains(launcherHE) &&
                    Props.ammoCaliber?.ProjectileFor(launcherHE) != null)
                    selectedAmmo = launcherHE;
            }

            if (!IsCompatible(selectedAmmo))
            {
                selectedAmmo = Props.compatibleAmmoDefs?.FirstOrDefault(IsCompatible);
            }
        }

        private string FireModeLabel()
        {
            return FireModeName(fireMode);
        }

        private string FireModeName(TWLK_SingleShotFireMode mode)
        {
            switch (mode)
            {
                case TWLK_SingleShotFireMode.SemiAutomatic:
                    return TWLK_Translation.Get("TWLK_FireMode_SemiAutomatic");
                case TWLK_SingleShotFireMode.Suppressive:
                    return TWLK_Translation.Get("TWLK_FireMode_Suppressive");
                default:
                    return TWLK_Translation.Get("TWLK_FireMode_Automatic");
            }
        }

        // 悬停提示与右键菜单共用单档说明，倍率取当前值。
        // 显示顺序为半自动、全自动、压制。
        private string FireModeDescLine(TWLK_SingleShotFireMode mode)
        {
            switch (mode)
            {
                case TWLK_SingleShotFireMode.SemiAutomatic:
                    return TWLK_Translation.Format(
                        "TWLK_FireModeDesc_SemiAutomatic",
                        FireModeName(mode),
                        SemiAutomaticAccuracyFactor.ToString(
                            "0.0##", System.Globalization.CultureInfo.InvariantCulture));
                case TWLK_SingleShotFireMode.Suppressive:
                    return TWLK_Suppression.FireModeDescription(
                        FireModeName(mode), Props.suppressiveAccuracyFactor);
                default:
                    return TWLK_Translation.Format(
                        "TWLK_FireModeDesc_Automatic", FireModeName(mode));
            }
        }

        private string FireModeDescText()
        {
            return FireModeDescLine(TWLK_SingleShotFireMode.SemiAutomatic) +
                "\n" + FireModeDescLine(TWLK_SingleShotFireMode.Automatic) +
                (AllowSuppressiveFireMode ? "\n" + FireModeDescLine(TWLK_SingleShotFireMode.Suppressive) : "");
        }

        // 右键直接选档：与弹药选择同形态（当前档带后缀，悬停显示该档说明）。
        private IEnumerable<FloatMenuOption> BuildFireModeMenu()
        {
            foreach (TWLK_SingleShotFireMode mode in new[]
                     {
                         TWLK_SingleShotFireMode.Automatic,
                         TWLK_SingleShotFireMode.SemiAutomatic,
                         TWLK_SingleShotFireMode.Suppressive
                     })
            {
                if (mode == TWLK_SingleShotFireMode.Suppressive && !AllowSuppressiveFireMode) continue;
                TWLK_SingleShotFireMode choice = mode;
                string label = FireModeName(choice);
                if (choice == fireMode)
                {
                    label += TWLK_Translation.Get("TWLK_Ammo_CurrentSuffix");
                }

                string desc = FireModeDescLine(choice);
                FloatMenuOption option = new FloatMenuOption(
                    label,
                    () => SelectFireMode(choice),
                    (UnityEngine.Texture2D)null,
                    Color.white);
                option.tooltip = new TipSignal(desc);
                option.mouseoverGuiAction = rect => TooltipHandler.TipRegion(rect, desc);
                yield return option;
            }
        }

        private void SelectFireMode(TWLK_SingleShotFireMode mode)
        {
            if (!AllowFireModeSwitch || mode == fireMode ||
                (mode == TWLK_SingleShotFireMode.Suppressive && !AllowSuppressiveFireMode))
            {
                return;
            }

            fireMode = mode;
            Messages.Message(
                TWLK_Translation.Format(
                    "TWLK_Message_RifleFireModeChanged",
                    parent.LabelCap,
                    FireModeLabel()),
                parent,
                MessageTypeDefOf.TaskCompletion,
                historical: false);
        }
    }

    public class Verb_TWLK_AmmoConsumingSingleShot : Verb_Shoot
    {
        private ITWLK_ShotAmmoConsumer ammoConsumer;
        private ITWLK_ProjectileProvider projectileProvider;
        private Comp_TWLK_SingleShotFireModes rifleComp;
        private bool consumerResolved;

        // 与机炮一致：gizmo 按钮统一用内容保比的方形图标，避免合成贴图被拉伸。
        public override Texture2D UIIcon
        {
            get
            {
                if (EquipmentSource != null)
                {
                    Texture2D icon = TWLK_WeaponUiIcons.For(EquipmentSource);
                    if (icon != null) return icon;
                }
                return base.UIIcon;
            }
        }

        public override ThingDef Projectile
        {
            get
            {
                ResolveWeaponInterfaces();
                return projectileProvider?.CurrentProjectile ?? base.Projectile;
            }
        }

        protected override bool TryCastShot()
        {
            // 换装/编辑器替换武器后，旧 Verb 可能仍被 stance 调用；必须硬拒。
            if (!TWLK_WeaponSwapSafety.IsVerbEquipmentValid(this))
            {
                return false;
            }

            if (caster == null || caster.Destroyed || !caster.Spawned)
            {
                return false;
            }

            ResolveWeaponInterfaces();

            if (ammoConsumer != null && !ammoConsumer.HasAmmo)
            {
                return false;
            }

            // 原版外层负责播放一次枪声；射击上下文会在播放前替换动态消音采样。
            bool fired = base.TryCastShot();

            if (!fired)
            {
                return false;
            }

            if (rifleComp != null && caster?.Map != null)
            {
                Vector3 target = currentTarget.IsValid
                    ? currentTarget.CenterVector3
                    : caster.DrawPos + Vector3.forward;
                // 各枪型从 FlameWorldPos 解析枪焰；民兵 PDW 与其枪口绘制坐标共用映射。
                Vector3 flamePos = rifleComp.FlameWorldPos(caster, target);
                if (!rifleComp.UsesSuppressedSound)
                {
                    float flameScale = verbProps != null
                        ? Mathf.Max(0.8f, verbProps.muzzleFlashScale / 9f)
                        : 1f;
                    TWLK_MuzzleFx.ThrowMuzzleFlame(
                        caster.Map,
                        flamePos,
                        target - flamePos,
                        flameScale * TWLK_NewMuzzleParts.FlashFactor(rifleComp.muzzleAttachment),
                        (verbProps != null ? verbProps.muzzleFlashScale : 9f) * TWLK_NewMuzzleParts.FlashFactor(rifleComp.muzzleAttachment));
                }

                // Every successful firearm shot emits smoke, including suppressed fire.
                TWLK_MuzzleFx.ThrowMuzzleSmoke(caster.Map, flamePos, target - flamePos,
                    TWLK_NewMuzzleParts.SmokeFactor(rifleComp.muzzleAttachment, rifleComp.UsesSuppressedSound));
                // Flash hiders and suppressors also skip the generic vanilla ShotFlash.
                TWLK_MuzzleFx.MarkExplicitShotFlash();
            }

            ammoConsumer?.NotifySuccessfulShot();
            if (rifleComp != null && rifleComp.ThrowCasing && caster != null)
            {
                Vector3 target = currentTarget.IsValid
                    ? currentTarget.CenterVector3
                    : caster.DrawPos + Vector3.forward;
                Vector3 casingOrigin = rifleComp.CasingWorldPos(caster, target);
                TWLK_CasingUtility.Throw(
                    caster,
                    target,
                    casingOrigin,
                    rifleComp.CasingCaliber);
            }

            return true;
        }

        private void ResolveWeaponInterfaces()
        {
            ThingWithComps equipment = EquipmentSource;
            if (equipment == null || equipment.Destroyed)
            {
                ammoConsumer = null;
                projectileProvider = null;
                rifleComp = null;
                consumerResolved = false;
                return;
            }

            if (consumerResolved && rifleComp != null && rifleComp.parent == equipment)
            {
                return;
            }

            ammoConsumer = TWLK_ModularWeaponUtility
                .InterfaceFor<ITWLK_ShotAmmoConsumer>(equipment);
            projectileProvider = TWLK_ModularWeaponUtility
                .InterfaceFor<ITWLK_ProjectileProvider>(equipment);
            rifleComp = equipment.TryGetComp<Comp_TWLK_SingleShotFireModes>();
            consumerResolved = true;
        }
    }

    public class Verb_TWLK_AutomaticSingleShot : Verb_TWLK_AmmoConsumingSingleShot
    {
    }

    public class Verb_TWLK_SemiAutomaticSingleShot : Verb_TWLK_AmmoConsumingSingleShot
    {
        // 半自动单发命中倍率的代码默认值；组件字段 semiAutomaticAccuracyFactor 可按枪覆写。
        public const float DefaultAccuracyFactor = 1.5f;
    }

    public class Verb_TWLK_SuppressiveSingleShot : Verb_TWLK_AmmoConsumingSingleShot
    {
    }

    [DefOf]
    public static class TWLK_HediffDefOf
    {
        public static HediffDef TWLK_Suppressed;
    }

    // 压制减益：命中与瞄准变差、移动变慢。同一小人只保留一条，
    // 重复被压制只刷新剩余时间；时长由 TWLK_Suppression.DurationTicks 控制。
    public class Hediff_TWLK_Suppressed : HediffWithComps
    {
        public void Refresh()
        {
            ageTicks = 0;
        }

        public override void Tick()
        {
            if (!TWLK_Mod.SuppressionEnabled)
            {
                pawn?.health?.RemoveHediff(this);
                return;
            }

            base.Tick();
            if (ageTicks >= TWLK_Suppression.DurationTicks)
            {
                pawn?.health?.RemoveHediff(this);
            }
        }
    }

    public static class TWLK_Suppression
    {
        // 弹着点压制半径（格）与单次时长（tick）。持续射击时每次落点都会刷新。
        public const float RadiusCells = 3f;
        public const int DurationTicks = 300;
        // 保留远距默认值供旧调用兼容；实际射击、预览与提示共用距离曲线。
        public const float DefaultAccuracyFactor = 0.35f;
        public const float TouchAccuracyFactor = 1f;
        public const float ShortAccuracyFactor = 0.5f;
        public const float MediumAccuracyFactor = 0.45f;

        // 原版四档精度节点：3／12／25／40格，节点间线性过渡。
        // 显式配置的旧字段继续作为固定倍率；负值采用默认距离曲线。
        public static float AccuracyFactorAtDistance(float distance, float fixedFactor = -1f)
        {
            if (fixedFactor >= 0f)
                return Mathf.Max(0.01f, fixedFactor);
            if (distance <= 12f)
                return Mathf.Lerp(TouchAccuracyFactor, ShortAccuracyFactor,
                    Mathf.Clamp01((distance - 3f) / 9f));
            if (distance <= 25f)
                return Mathf.Lerp(ShortAccuracyFactor, MediumAccuracyFactor,
                    (distance - 12f) / 13f);
            if (distance <= 40f)
                return Mathf.Lerp(MediumAccuracyFactor, DefaultAccuracyFactor,
                    (distance - 25f) / 15f);
            return DefaultAccuracyFactor;
        }

        internal static string FireModeDescription(string modeName, float fixedFactor = -1f) =>
            TWLK_Translation.Format("TWLK_FireModeDesc_Suppressive", modeName,
                AccuracyFactorAtDistance(3f, fixedFactor).ToString("0.0##", System.Globalization.CultureInfo.InvariantCulture),
                AccuracyFactorAtDistance(12f, fixedFactor).ToString("0.0##", System.Globalization.CultureInfo.InvariantCulture),
                AccuracyFactorAtDistance(25f, fixedFactor).ToString("0.0##", System.Globalization.CultureInfo.InvariantCulture),
                AccuracyFactorAtDistance(40f, fixedFactor).ToString("0.0##", System.Globalization.CultureInfo.InvariantCulture));

        private static System.Func<IntVec3, bool> WallVisibilityCheck(IntVec3 blockedCell) =>
            cell => cell != blockedCell;

        public static void ApplyAround(IntVec3 center, IntVec3 visibilityOrigin,
            IntVec3 impactWall, Map map, Thing shooter)
        {
            if (!TWLK_Mod.SuppressionEnabled || map == null || shooter == null ||
                !center.InBounds(map) || !visibilityOrigin.InBounds(map))
            {
                return;
            }

            HediffDef def = TWLK_HediffDefOf.TWLK_Suppressed;
            if (def == null)
            {
                return;
            }

            // Preserve the blocking wall for this impact even if the bullet
            // destroys it before the postfix runs. Allocate only on wall hits.
            System.Func<IntVec3, bool> wallCheck = impactWall.IsValid
                ? WallVisibilityCheck(impactWall)
                : null;

            foreach (Thing thing in GenRadial.RadialDistinctThingsAround(
                center, map, RadiusCells, true))
            {
                if (thing is not Pawn pawn || pawn == shooter || pawn.Dead ||
                    pawn.health == null || pawn.health.Dead)
                {
                    continue;
                }

                // 只压制人形与机械体；动物不受火力压制。
                if (!pawn.RaceProps.Humanlike && !pawn.RaceProps.IsMechanoid)
                {
                    continue;
                }

                // Only hostile pawns can be suppressed. This also handles
                // neutral visitors and temporary hostility more accurately
                // than a same-faction comparison.
                if (!pawn.HostileTo(shooter))
                {
                    continue;
                }

                // A wall hit uses the last clear projectile cell as its LOS
                // origin; using the wall cell with skipFirstCell would allow
                // the effect to pass through the wall itself.
                if (!GenSight.LineOfSight(visibilityOrigin, pawn.Position, map,
                    skipFirstCell: true, validator: wallCheck))
                {
                    continue;
                }

                if (pawn.health.hediffSet.GetFirstHediffOfDef(def) is Hediff_TWLK_Suppressed existing)
                {
                    existing.Refresh();
                    continue;
                }

                Hediff hediff = HediffMaker.MakeHediff(def, pawn);
                pawn.health.AddHediff(hediff);
            }
        }
    }

    // 压制档弹着点：压制档发射的弹丸落点附近附加/刷新压制减益。
    // 使用发射时的档位快照，飞行中切档和存读档不会改变这枚弹丸的行为。
    [HarmonyPatch]
    public static class TWLK_Patch_Suppressive_Impact
    {
        public static IEnumerable<System.Reflection.MethodBase> TargetMethods()
        {
            foreach (var type in new[] { typeof(Projectile), typeof(Projectile_Explosive) })
            {
                var target = TWLK_PatchSafety.ResolveTarget("suppression-impact:" + type.Name, type, "Impact",
                    typeof(void), new[] { typeof(Thing), typeof(bool) }, declaredOnly: true);
                if (target != null) yield return target;
            }
        }
        // Impact 内部可能销毁弹丸，落点与地图先在 Prefix 快照。
        public readonly struct ImpactState
        {
            public readonly Map Map;
            public readonly IntVec3 Cell;
            public readonly IntVec3 VisibilityOrigin;
            public readonly IntVec3 ImpactWall;
            public ImpactState(Projectile projectile, Thing hitThing, UnityEngine.Vector3 shotOrigin)
            {
                Map = projectile.Map;
                Cell = projectile.Position;
                if (hitThing?.Spawned == true && hitThing.Map == Map)
                {
                    // For a multi-cell building, Thing.Position is its anchor,
                    // not necessarily the cell the projectile crossed. Clamp
                    // the last projectile cell to the occupied footprint to
                    // obtain the entry edge; normal landings already lie inside.
                    CellRect occupied = hitThing.OccupiedRect();
                    Cell = new IntVec3(
                        Mathf.Clamp(Cell.x, occupied.minX, occupied.maxX),
                        hitThing.Position.y,
                        Mathf.Clamp(Cell.z, occupied.minZ, occupied.maxZ));
                }
                VisibilityOrigin = Cell;
                ImpactWall = IntVec3.Invalid;
                if (Map == null || !Cell.InBounds(Map) ||
                    hitThing?.def?.Fillage != FillCategory.Full ||
                    Cell.CanBeSeenOverFast(Map))
                {
                    return;
                }
                ImpactWall = Cell;

                // Free interception can invoke Impact before Projectile updates
                // Position. Prefer that last clear cell for the shooter's side
                // of a wall; on a normal landing, use the adjacent approach cell.
                IntVec3 previous = projectile.Position;
                if (previous != Cell && previous.InBounds(Map) &&
                    previous.CanBeSeenOverFast(Map))
                {
                    VisibilityOrigin = previous;
                    return;
                }

                IntVec3 from = shotOrigin.ToIntVec3();
                IntVec3 approach = Cell + new IntVec3(
                    System.Math.Sign(from.x - Cell.x), 0,
                    System.Math.Sign(from.z - Cell.z));
                if (approach.InBounds(Map) && approach.CanBeSeenOverFast(Map))
                {
                    VisibilityOrigin = approach;
                }
                else
                {
                    VisibilityOrigin = IntVec3.Invalid;
                }
            }
        }

        public static void Prefix(Projectile __instance, Thing hitThing,
            UnityEngine.Vector3 ___origin, out ImpactState __state)
        {
            __state = new ImpactState(__instance, hitThing, ___origin);
        }

        public static void Postfix(Projectile __instance, ImpactState __state,
            Thing ___equipment, Thing ___launcher, bool blockedByShield)
        {
            // HEVT 破片每次命中都判定会带来无谓开销，压制只由主弹产生。
            if (__instance is Projectile_TWLK_HEVTFragment)
            {
                return;
            }

            var shot = TWLK_ProjectileShotState.Get(__instance, ___equipment);
            if (shot?.Suppressive != true || shot.SuppressionApplied)
            {
                return;
            }

            // Vanilla explosive projectiles detonate when intercepted by a
            // shield. A fully blocked ordinary projectile has no impact effect.
            if (blockedByShield && __instance is not Projectile_Explosive &&
                !(__instance is Projectile_TWLK_Penetrating penetrating && penetrating.HasRearExplosion))
            {
                return;
            }

            shot.SuppressionApplied = true;
            TWLK_Suppression.ApplyAround(
                __state.Cell,
                __state.VisibilityOrigin,
                __state.ImpactWall,
                __state.Map ?? __instance.MapHeld,
                ___launcher);
        }

    }
}
