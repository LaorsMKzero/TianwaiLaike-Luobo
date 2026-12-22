using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.Sound;

namespace TWLK
{
    public enum TWLK_AutocannonAmmoType : byte
    {
        Aphe = 0,
        Apds = 1,
        He = 2
    }

    public enum TWLK_AutocannonFireMode : byte
    {
        Auto = 0,
        Precision = 1,
        // 压制档与模块化枪一致：跳过瞄准并在弹着点施加压制减益。
        Suppressive = 2
    }

    public enum TWLK_AutocannonAttachmentSlot : byte
    {
        Barrel = 0,
        Feed = 1,
        Sight = 2,
        Grip = 3,
        Special = 4,
        Muzzle = 5
    }

    public class CompProperties_TWLK_Autocannon : CompProperties
    {
        public int magazineCapacity = 10;
        public int defaultAmmo = 10;
        public float reloadTimeSeconds = 3f;
        public float idleReloadSeconds = 10f;
        public List<TWLK_AmmoDef> compatibleAmmoDefs;
        public TWLK_AmmoCaliberDef ammoCaliber;
        // Ammunition assigned to this weapon but awaiting its own weapon-specific projectile entry.
        public List<TWLK_AmmoDef> plannedAmmoDefs;

        public override IEnumerable<string> ConfigErrors(ThingDef parentDef)
        {
            foreach (string e in base.ConfigErrors(parentDef)) yield return e;
            foreach (string e in TWLK_AmmoValidation.WeaponErrors(parentDef, compatibleAmmoDefs, ammoCaliber)) yield return e;
        }

        public CompProperties_TWLK_Autocannon()
        {
            compClass = typeof(Comp_TWLK_Autocannon);
        }
    }

    public class Comp_TWLK_Autocannon : ThingComp, ITWLK_ReloadingAmmoWeapon,
        ITWLK_EquippedWeaponTick, ITWLK_ModularWeaponStats, ITWLK_DistanceAccuracy,
        ITWLK_ArmorPenetrationModifier, ITWLK_DynamicWeaponGraphic,
        ITWLK_FireModeWeapon, ITWLK_TargetPriorityWeapon,
        ITWLK_ProjectileLaunchModifier, ITWLK_WeaponPresentation
    {
        public const string DefaultBarrelAttachment = "TWLK_AutocannonAttachment_DefaultBarrel";
        public const string TenRoundMagazineAttachment = "TWLK_AutocannonAttachment_TenRoundMagazine";

        public CompProperties_TWLK_Autocannon Props => (CompProperties_TWLK_Autocannon)props;

        public int ammoCount;
        // Kept only to migrate the ammunition selected in older saves.
        private TWLK_AutocannonAmmoType legacyAmmoType = TWLK_AutocannonAmmoType.Aphe;
        public TWLK_AmmoDef selectedAmmo;
        // All Tiantu weapons open in suppressive fire with close-range target priority.
        public TWLK_AutocannonFireMode fireMode = TWLK_AutocannonFireMode.Suppressive;
        // False keeps the default close-range target preference; true favors dangerous targets.
        public bool prioritizeThreat = false;
        // One-time move of pre-fix saves onto the reviewed Suppressive/close-range
        // opening state. Written after the first load so a later choice is kept.
        private bool defaultsMigrated;
        public string barrelAttachment = DefaultBarrelAttachment;
        public string feedAttachment = TenRoundMagazineAttachment;
        public string sightAttachment;
        public TWLK_AttachmentVisualAdjustment visualAdjustment = new TWLK_AttachmentVisualAdjustment();
        public string gripAttachment;
        public string specialAttachment;
        public string railKnifeAttachment;
        public string muzzleAttachment;
        public int reloadTicksLeft;
        public int lastShotTick = -999999;
        private bool wasDrafted;

        // 全自动连发档的弹数：以 def 里全自动 verb 的 burstShotCount 为唯一来源，
        // 悬停提示用它显示 "瞄准后连发 N 发"。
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
                            verb.verbClass == typeof(Verb_TWLK_Autocannon) &&
                            verb.warmupTime < 1f)
                        {
                            return Mathf.Max(1, verb.burstShotCount);
                        }
                    }
                }

                return 3;
            }
        }

        public int MagazineCapacity =>
            TWLK_AutocannonAttachmentUtility.MagazineCapacity(feedAttachment, Props.magazineCapacity);
        public int AmmoCount => ammoCount;
        public float ReloadTimeSeconds =>
            TWLK_AutocannonAttachmentUtility.ReloadTimeSeconds(
                feedAttachment,
                Props.reloadTimeSeconds);
        public int ReloadTicksTotal => Mathf.Max(1, Mathf.RoundToInt(ReloadTimeSeconds * 60f));
        public int IdleReloadTicks => Mathf.Max(1, Mathf.RoundToInt(Props.idleReloadSeconds * 60f));
        public bool IsReloading => reloadTicksLeft > 0;
        /// <summary>Quantized magazine opacity for the equipment reload animation (0-2).</summary>
        public int ReloadMagazineAlphaStep
        {
            get
            {
                if (!IsReloading) return 2;
                int total = Mathf.Max(1, ReloadTicksTotal);
                float progress = 1f - reloadTicksLeft / (float)total;
                // Reach, pull the magazine free, hold it out of view, then seat it again.
                if (progress < 0.14f || progress >= 0.78f) return 2;
                if (progress < 0.30f)
                    return Mathf.Clamp(Mathf.RoundToInt((0.30f - progress) / 0.16f * 2f), 0, 2);
                if (progress < 0.62f) return 0;
                return Mathf.Clamp(Mathf.RoundToInt((progress - 0.62f) / 0.16f * 2f), 0, 2);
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

        private TWLK_AmmoDef DefaultAmmo => Props.compatibleAmmoDefs?
            .FirstOrDefault(IsCompatible);
        public bool HasAvailableAmmo => DefaultAmmo != null;
        public IEnumerable<TWLK_AmmoDef> AvailableAmmo => Props.compatibleAmmoDefs?
            .Where(IsCompatible) ?? Enumerable.Empty<TWLK_AmmoDef>();

        public override void Initialize(CompProperties props)
        {
            base.Initialize(props);
            // Fresh weapons open in the reviewed initial mode. On save loading this is
            // overwritten by the saved value in PostExposeData immediately afterwards.
            fireMode = TWLK_AutocannonFireMode.Suppressive;
            prioritizeThreat = false;
            defaultsMigrated = true;
            barrelAttachment = TWLK_AttachmentSelection.CanonicalId("Autocannon", TWLK_BattleRifleAttachmentSlot.Barrel, barrelAttachment);
            feedAttachment = TWLK_AttachmentSelection.CanonicalId("Autocannon", TWLK_BattleRifleAttachmentSlot.Feed, feedAttachment);
            if (ammoCount <= 0 && reloadTicksLeft <= 0)
            {
                ammoCount = Mathf.Clamp(Props.defaultAmmo, 0, MagazineCapacity);
            }

            EnsureSelectedAmmo();
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref ammoCount, "TWLK_autocannonAmmo", Props.defaultAmmo);
            Scribe_Defs.Look(ref selectedAmmo, "TWLK_selectedAmmo");
            Scribe_Values.Look(ref legacyAmmoType, "TWLK_autocannonAmmoType", TWLK_AutocannonAmmoType.Aphe);
            Scribe_Values.Look(ref fireMode, "TWLK_autocannonFireMode", TWLK_AutocannonFireMode.Suppressive);
            Scribe_Values.Look(ref prioritizeThreat, "TWLK_autocannonPrioritizeThreat", false);
            Scribe_Values.Look(ref defaultsMigrated, "TWLK_autocannonDefaultsMigrated", false);
            if (Scribe.mode == LoadSaveMode.LoadingVars && !defaultsMigrated)
            {
                // Pre-fix autocannons stored Auto/threat priority. Apply the reviewed
                // opening state once, then persist the marker with the weapon.
                fireMode = TWLK_AutocannonFireMode.Suppressive;
                prioritizeThreat = false;
                defaultsMigrated = true;
            }
            Scribe_Values.Look(
                ref barrelAttachment,
                "TWLK_autocannonBarrelAttachment",
                DefaultBarrelAttachment);
            Scribe_Values.Look(
                ref feedAttachment,
                "TWLK_autocannonFeedAttachment",
                TenRoundMagazineAttachment);
            Scribe_Values.Look(ref sightAttachment, "TWLK_autocannonSightAttachment");
            Scribe_Values.Look(ref gripAttachment, "TWLK_autocannonGripAttachment");
            Scribe_Values.Look(ref specialAttachment, "TWLK_autocannonSpecialAttachment");
            Scribe_Values.Look(ref railKnifeAttachment, "TWLK_autocannonRailKnifeAttachment");
            Scribe_Values.Look(ref muzzleAttachment, "TWLK_autocannonMuzzleAttachment");
            Scribe_Deep.Look(ref visualAdjustment, "TWLK_autocannonVisualAdjustment");
            if (visualAdjustment == null) visualAdjustment = new TWLK_AttachmentVisualAdjustment();
            Scribe_Values.Look(ref reloadTicksLeft, "TWLK_autocannonReloadTicks", 0);
            Scribe_Values.Look(ref lastShotTick, "TWLK_autocannonLastShotTick", -999999);
            Scribe_Values.Look(ref wasDrafted, "TWLK_autocannonWasDrafted", false);

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                barrelAttachment = TWLK_AttachmentSelection.CanonicalId("Autocannon", TWLK_BattleRifleAttachmentSlot.Barrel, barrelAttachment);
                feedAttachment = TWLK_AttachmentSelection.CanonicalId("Autocannon", TWLK_BattleRifleAttachmentSlot.Feed, feedAttachment);
                TWLK_CommonAttachmentRemoval.NormalizeFieldAliases(ref sightAttachment, ref gripAttachment, ref specialAttachment, ref muzzleAttachment);
                if (specialAttachment == TWLK_RailKnifeMelee.AttachmentId)
                    visualAdjustment.MigrateLegacyKnife();
                TWLK_TacticalAttachments.NormalizeLegacy(ref specialAttachment, ref railKnifeAttachment);
                sightAttachment = TWLK_CommonSights.Valid("Autocannon", sightAttachment);
                gripAttachment = TWLK_CommonParts.Valid("Autocannon", TWLK_BattleRifleAttachmentSlot.Grip, gripAttachment);
                TWLK_TacticalAttachments.Clean("Autocannon", ref specialAttachment, ref railKnifeAttachment);
                muzzleAttachment = TWLK_NewMuzzleParts.Valid("Autocannon", barrelAttachment, muzzleAttachment);
                EnsureSelectedAmmo();
            }
        }

        public override void CompTick()
        {
            base.CompTick();

            if (reloadTicksLeft > 0)
            {
                reloadTicksLeft--;
                if (reloadTicksLeft <= 0)
                {
                    ammoCount = MagazineCapacity;
                    reloadTicksLeft = 0;
                }
            }

            // 装备物通常不 Tick；由持有者 Pawn.Tick 补丁驱动自动换弹。
            if (parent.Spawned)
            {
                TryAutoReloadLogic(GetWearer(parent));
            }
        }

        public void NotifyHolderTick(Pawn wearer)
        {
            if (reloadTicksLeft > 0)
            {
                reloadTicksLeft--;
                if (reloadTicksLeft <= 0)
                {
                    ammoCount = MagazineCapacity;
                    reloadTicksLeft = 0;
                }
            }

            TryAutoReloadLogic(wearer);
        }

        public void NotifyEquippedTick(Pawn wearer)
        {
            NotifyHolderTick(wearer);
            TWLK_Patch_Autocannon_PawnTick.TryAntiAirTargeting(wearer, this);
        }

        float ITWLK_ModularWeaponStats.RangeOffset =>
            TWLK_AutocannonAttachmentUtility.RangeOffset(this);
        float ITWLK_ModularWeaponStats.WarmupFactor =>
            TWLK_AutocannonAttachmentUtility.WarmupFactor(this);
        float ITWLK_ModularWeaponStats.CooldownFactor =>
            TWLK_AutocannonAttachmentUtility.CooldownFactor(this);
        float ITWLK_ModularWeaponStats.AccuracyFactor =>
            TWLK_AutocannonAttachmentUtility.AccuracyFactor(this);
        float ITWLK_DistanceAccuracy.AccuracyAtDistance(float cells) =>
            TWLK_AutocannonAttachmentUtility.AccuracyAtDistance(this, cells);
        float ITWLK_ArmorPenetrationModifier.ArmorPenetrationFactor =>
            TWLK_AutocannonAttachmentUtility.ArmorPenetrationFactor(this);
        Graphic ITWLK_DynamicWeaponGraphic.DynamicGraphic =>
            TWLK_AutocannonAttachmentGraphics.GraphicFor(this);
        bool ITWLK_TargetPriorityWeapon.PrioritizeThreat => prioritizeThreat;

        float ITWLK_ProjectileLaunchModifier.ProjectileSpeedFactor =>
            TWLK_AutocannonAttachmentUtility.ProjectileSpeedFactor(this);
        Vector3 ITWLK_WeaponPresentation.EquipmentDrawOffset
        {
            get
            {
                Pawn wearer = GetWearer(parent);
                Rot4 facing = wearer != null ? wearer.Rotation : Rot4.South;
                bool aiming = wearer != null && TWLK_AutocannonDraw.IsAimingOrFiring(wearer);
                // 仅枪体贴图，不读射击/枪焰偏移。
                Vector3 offset = TWLK_AutocannonDraw.BodyOffsetForFacing(facing, aiming);
                if (IsReloading)
                {
                    offset += TWLK_AutocannonDraw.ReloadRockOffsetForFacing(
                        facing, reloadTicksLeft, ReloadTicksTotal);
                }

                return offset;
            }
        }
        IEnumerable<Gizmo> ITWLK_WeaponPresentation.EquippedGizmos =>
            GetAutocannonGizmos(GetWearer(parent));

        Vector3 ITWLK_WeaponPresentation.AimPieOffset(Thing shooter)
        {
            // 仅瞄准饼/射击基准，不读枪体贴图偏移。
            return TWLK_AutocannonDraw.ShootOffsetForThing(shooter);
        }

        bool ITWLK_FireModeWeapon.IsWeaponVerb(Verb verb)
        {
            return verb is Verb_TWLK_Autocannon;
        }

        bool ITWLK_FireModeWeapon.IsActiveVerb(Verb verb)
        {
            if (fireMode == TWLK_AutocannonFireMode.Suppressive)
            {
                return verb is Verb_TWLK_AutocannonSuppressive;
            }

            // 全自动与点射共用 Verb_TWLK_Autocannon，靠暖机时间区分；压制档是它的子类，
            // 必须排除，否则压制 verb（同为低暖机）会被误判成全自动。
            Verb_TWLK_Autocannon cannonVerb = verb as Verb_TWLK_Autocannon;
            if (cannonVerb == null || cannonVerb is Verb_TWLK_AutocannonSuppressive)
            {
                return false;
            }

            return cannonVerb.IsAutoMode == (fireMode == TWLK_AutocannonFireMode.Auto);
        }

        bool ITWLK_TargetPriorityWeapon.UsesTargetPriority(Verb currentVerb)
        {
            return currentVerb is Verb_TWLK_Autocannon &&
                CurrentAmmo?.defName != "TWLK_Ammo_ProximityHE";
        }

        void ITWLK_ProjectileLaunchModifier.AdjustLaunchOrigin(
            Projectile projectile,
            Thing launcher,
            ref Vector3 origin,
            LocalTargetInfo usedTarget,
            LocalTargetInfo intendedTarget)
        {
            if (projectile is Projectile_TWLK_HEVTFragment || launcher == null)
            {
                return;
            }

            if (TWLK_Patch_Autocannon_ProjectileLaunch.SuppressMuzzleOffset)
            {
                if (launcher.Map != null)
                {
                    origin = TWLK_AutocannonDraw.ClampToMap(launcher.DrawPos, launcher.Map);
                }

                return;
            }

            LocalTargetInfo target = intendedTarget.IsValid ? intendedTarget : usedTarget;
            Vector3 targetCenter = target.IsValid ? target.CenterVector3 : origin + Vector3.forward;
            origin = TWLK_AutocannonDraw.MuzzleOrigin(launcher, targetCenter);
            if (launcher.Map != null)
            {
                origin = TWLK_AutocannonDraw.ClampToMap(origin, launcher.Map);
            }
        }

        private void TryAutoReloadLogic(Pawn wearer)
        {
            if (wearer == null || wearer.Dead || !wearer.Spawned)
            {
                wasDrafted = false;
                return;
            }

            bool drafted = wearer.Drafted;

            // 解散征召：后台开始换弹，不抢占当前 Job，避免小人原地罚站。
            if (wasDrafted && !drafted)
            {
                TryBeginAutoReload(wearer, forceJob: false);
            }

            wasDrafted = drafted;

            if (IsReloading || ammoCount >= MagazineCapacity)
            {
                return;
            }

            // 弹匣空了：自动换弹
            if (ammoCount < AmmoCostPerShot())
            {
                TryBeginAutoReload(wearer, forceJob: true);
                return;
            }

            // 10 秒内未开火：自动换弹（仅在不满时）
            if (Find.TickManager != null &&
                lastShotTick > -999999 &&
                Find.TickManager.TicksGame - lastShotTick >= IdleReloadTicks)
            {
                TryBeginAutoReload(wearer, forceJob: !drafted);
            }
        }

        private void TryBeginAutoReload(Pawn wearer, bool forceJob)
        {
            if (!CanStartReload())
            {
                return;
            }

            // Automatic reload must keep an active movement order, including the
            // first Goto tick before its path starts and an empty magazine.
            if (wearer?.pather?.Moving == true || wearer?.CurJobDef == JobDefOf.Goto)
            {
                StartReload();
                return;
            }

            // Stationary automatic reloads may still use a Job to show progress.
            if (forceJob &&
                wearer != null &&
                wearer.jobs != null &&
                !wearer.Downed &&
                (wearer.CurJobDef == null ||
                 wearer.CurJobDef != TWLK_JobDefOf.TWLK_ReloadAutocannon))
            {
                // 战斗征召且还有余弹时，仅静默计时换弹，避免打断移动射击
                if (wearer.Drafted && ammoCount >= AmmoCostPerShot())
                {
                    StartReload();
                    return;
                }

                Job job = JobMaker.MakeJob(TWLK_JobDefOf.TWLK_ReloadAutocannon, parent);
                job.playerForced = false;
                if (wearer.jobs.TryTakeOrderedJob(job, JobTag.Misc))
                {
                    return;
                }
            }

            StartReload();
        }

        public int AmmoCostPerShot()
        {
            return 1;
        }

        public bool HasAmmoForNextShot()
        {
            return !IsReloading && ammoCount >= AmmoCostPerShot();
        }

        public bool TryConsumeAmmo()
        {
            if (IsReloading)
            {
                return false;
            }

            int cost = AmmoCostPerShot();
            if (ammoCount < cost)
            {
                return false;
            }

            ammoCount -= cost;
            if (Find.TickManager != null)
            {
                lastShotTick = Find.TickManager.TicksGame;
            }

            return true;
        }

        public void CycleAmmoType()
        {
            List<TWLK_AmmoDef> available = AvailableAmmo.ToList();
            if (available == null || available.Count == 0)
            {
                return;
            }

            int index = available.IndexOf(CurrentAmmo);
            TrySelectAmmo(available[(index + 1 + available.Count) % available.Count]);
        }

        public bool TrySelectAmmo(TWLK_AmmoDef ammo)
        {
            if (IsReloading || ammo == CurrentAmmo || !IsCompatible(ammo))
            {
                return false;
            }

            selectedAmmo = ammo;
            StartReload(force: true);
            return true;
        }

        private bool IsCompatible(TWLK_AmmoDef ammo)
        {
            return ammo != null && Props.compatibleAmmoDefs != null &&
                Props.compatibleAmmoDefs.Contains(ammo) && ammo.IsUnlocked &&
                Props.ammoCaliber?.ProjectileFor(ammo) != null;
        }

        private void EnsureSelectedAmmo()
        {
            if (IsCompatible(selectedAmmo))
            {
                return;
            }

            if (selectedAmmo == null)
            {
                selectedAmmo = LegacyAmmoDef();
            }

            if (!IsCompatible(selectedAmmo))
            {
                selectedAmmo = Props.compatibleAmmoDefs?
                    .FirstOrDefault(IsCompatible);
            }
        }

        private TWLK_AmmoDef LegacyAmmoDef()
        {
            string defName;
            switch (legacyAmmoType)
            {
                case TWLK_AutocannonAmmoType.Apds:
                    defName = "TWLK_Ammo_30mm_APDS";
                    break;
                case TWLK_AutocannonAmmoType.He:
                    defName = "TWLK_Ammo_30mm_HE";
                    break;
                default:
                    defName = "TWLK_Ammo_30mm_APHE";
                    break;
            }

            return DefDatabase<TWLK_AmmoDef>.GetNamedSilentFail(defName);
        }

        public void CycleFireMode()
        {
            fireMode = fireMode == TWLK_AutocannonFireMode.Auto
                ? TWLK_AutocannonFireMode.Precision
                : fireMode == TWLK_AutocannonFireMode.Precision
                    ? TWLK_AutocannonFireMode.Suppressive
                    : TWLK_AutocannonFireMode.Auto;
        }

        public void ToggleTargetPriority()
        {
            prioritizeThreat = !prioritizeThreat;
        }

        public bool CanStartReload(bool force = false)
        {
            return !IsReloading && (force || ammoCount < MagazineCapacity);
        }

        public void StartReload(bool force = false)
        {
            if (!CanStartReload(force))
            {
                return;
            }

            reloadTicksLeft = ReloadTicksTotal;
        }

        public void FinishReloadImmediate()
        {
            reloadTicksLeft = 0;
            ammoCount = MagazineCapacity;
        }

        public ThingDef CurrentProjectileDef()
        {
            EnsureSelectedAmmo();
            return Props.ammoCaliber?.ProjectileFor(CurrentAmmo) ??
                ThingDef.Named("TWLK_Bullet_30mm_APHE");
        }

        public ThingDef ProjectileForAmmo(TWLK_AmmoDef ammo) =>
            Props.ammoCaliber?.ProjectileFor(ammo);

        public string AmmoTypeLabel()
        {
            EnsureSelectedAmmo();
            return CurrentAmmo == null
                ? TWLK_Translation.Get("TWLK_Ammo_DefaultAPHE")
                : TWLK_Translation.DefLabel(CurrentAmmo.defName, CurrentAmmo.LabelCap);
        }

        public string AmmoTypeDesc()
        {
            EnsureSelectedAmmo();
            return CurrentAmmo == null
                ? TWLK_Translation.Get("TWLK_Ammo_NoAvailableType")
                : TWLK_Translation.DefDescription(CurrentAmmo.defName, CurrentAmmo.description);
        }

        public Texture2D AmmoTypeIcon()
        {
            EnsureSelectedAmmo();
            return CurrentAmmo?.Icon ?? TexCommand.DesirePower;
        }

        public string FireModeLabel()
        {
            return FireModeName(fireMode);
        }

        private string FireModeName(TWLK_AutocannonFireMode mode)
        {
            switch (mode)
            {
                case TWLK_AutocannonFireMode.Precision:
                    return TWLK_Translation.Get("TWLK_FireMode_Precision");
                case TWLK_AutocannonFireMode.Suppressive:
                    return TWLK_Translation.Get("TWLK_FireMode_Suppressive");
                default:
                    return TWLK_Translation.Get("TWLK_FireMode_Automatic");
            }
        }

        // 悬停提示和右键菜单共用模块化枪的翻译键，倍率取当前值。
        // 显示顺序为点射（半自动）、全自动、压制。
        private string FireModeDescLine(TWLK_AutocannonFireMode mode)
        {
            switch (mode)
            {
                case TWLK_AutocannonFireMode.Precision:
                    return TWLK_Translation.Format(
                        "TWLK_FireModeDesc_SemiAutomatic",
                        FireModeName(mode),
                        Verb_TWLK_Autocannon.PrecisionAccuracyFactor.ToString(
                            "0.0##", System.Globalization.CultureInfo.InvariantCulture));
                case TWLK_AutocannonFireMode.Suppressive:
                    return TWLK_Suppression.FireModeDescription(FireModeName(mode));
                default:
                    return TWLK_Translation.Format(
                        "TWLK_FireModeDesc_Automatic", FireModeName(mode));
            }
        }

        private string FireModeDescText()
        {
            return FireModeDescLine(TWLK_AutocannonFireMode.Precision) +
                "\n" + FireModeDescLine(TWLK_AutocannonFireMode.Auto) +
                "\n" + FireModeDescLine(TWLK_AutocannonFireMode.Suppressive);
        }

        // 右键直接选档：与弹药选择同形态（当前档带后缀，悬停显示该档说明）。
        private IEnumerable<FloatMenuOption> BuildFireModeMenu()
        {
            foreach (TWLK_AutocannonFireMode mode in new[]
                     {
                         TWLK_AutocannonFireMode.Auto,
                         TWLK_AutocannonFireMode.Precision,
                         TWLK_AutocannonFireMode.Suppressive
                     })
            {
                TWLK_AutocannonFireMode choice = mode;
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

        private void SelectFireMode(TWLK_AutocannonFireMode mode)
        {
            if (mode == fireMode)
            {
                return;
            }

            fireMode = mode;
            Messages.Message(
                TWLK_Translation.Format(
                    "TWLK_Message_AutocannonFireModeChanged", FireModeLabel()),
                parent,
                MessageTypeDefOf.TaskCompletion,
                historical: false);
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
                    ? "TWLK_TargetPriority_ThreatDesc"
                    : "TWLK_TargetPriority_CloseDesc");
        }

        public string AttachmentLabel(TWLK_AutocannonAttachmentSlot slot)
        {
            switch (slot)
            {
                case TWLK_AutocannonAttachmentSlot.Feed:
                    return TWLK_Translation.Get("TWLK_AttachmentSlot_Feed");
                case TWLK_AutocannonAttachmentSlot.Sight:
                    return TWLK_Translation.Get("TWLK_AttachmentSlot_Sight");
                case TWLK_AutocannonAttachmentSlot.Grip:
                    return TWLK_Translation.Get("TWLK_AttachmentSlot_Grip");
                case TWLK_AutocannonAttachmentSlot.Special:
                    return TWLK_Translation.Get("TWLK_AttachmentSlot_Special");
                default:
                    return TWLK_Translation.Get("TWLK_AttachmentSlot_Barrel");
            }
        }

        public string AttachmentDefName(TWLK_AutocannonAttachmentSlot slot)
        {
            switch (slot)
            {
                case TWLK_AutocannonAttachmentSlot.Muzzle:
                    return muzzleAttachment;
                case TWLK_AutocannonAttachmentSlot.Feed:
                    return feedAttachment;
                case TWLK_AutocannonAttachmentSlot.Sight:
                    return sightAttachment;
                case TWLK_AutocannonAttachmentSlot.Grip:
                    return gripAttachment;
                case TWLK_AutocannonAttachmentSlot.Special:
                    return specialAttachment;
                default:
                    return barrelAttachment;
            }
        }

        // 检查页字符串：选中期间每帧调用，重建含六槽配件摘要的整段文本开销
        // 不小。状态没变（弹药/弹匣/装填/档位/弹种/配件槽）时返回同一实例。
        private string _inspectCache;
        private int _iAmmo = -1;
        private int _iMag = -1;
        private bool _iReloading;
        private int _iTenths = -1;
        private int _iFireMode = -1;
        private TWLK_AmmoDef _iAmmoDef;
        private string _iBarrel, _iFeed, _iSight, _iGrip, _iSpecial, _iMuzzle, _iRailKnife;

        public override string CompInspectStringExtra()
        {
            bool reloading = IsReloading;
            int tenths = reloading ? Mathf.RoundToInt(reloadTicksLeft / 6f) : 0;
            if (_inspectCache != null &&
                _iAmmo == ammoCount && _iMag == MagazineCapacity &&
                _iReloading == reloading && _iTenths == tenths &&
                _iFireMode == (int)fireMode && _iAmmoDef == CurrentAmmo &&
                _iBarrel == barrelAttachment && _iFeed == feedAttachment &&
                _iSight == sightAttachment && _iGrip == gripAttachment &&
                _iSpecial == specialAttachment && _iMuzzle == muzzleAttachment && _iRailKnife == railKnifeAttachment)
            {
                return _inspectCache;
            }

            _iAmmo = ammoCount;
            _iMag = MagazineCapacity;
            _iReloading = reloading;
            _iTenths = tenths;
            _iFireMode = (int)fireMode;
            _iAmmoDef = CurrentAmmo;
            _iBarrel = barrelAttachment;
            _iFeed = feedAttachment;
            _iSight = sightAttachment;
            _iGrip = gripAttachment;
            _iSpecial = specialAttachment;
            _iRailKnife = railKnifeAttachment;
            _iMuzzle = muzzleAttachment;

            string line = TWLK_Translation.Format(
                "TWLK_Inspect_Ammo", ammoCount, MagazineCapacity);
            if (IsReloading)
            {
                float sec = reloadTicksLeft / 60f;
                line += TWLK_Translation.Format(
                    "TWLK_Inspect_Reloading", sec.ToString("0.0"));
            }

            _inspectCache = line + TWLK_Translation.Format(
                "TWLK_Inspect_AutocannonDetails",
                AmmoTypeLabel(),
                AmmoCostPerShot(),
                FireModeLabel(),
                AttachmentStatus(TWLK_AutocannonAttachmentSlot.Barrel),
                AttachmentStatus(TWLK_AutocannonAttachmentSlot.Feed),
                AttachmentStatus(TWLK_AutocannonAttachmentSlot.Sight),
                AttachmentStatus(TWLK_AutocannonAttachmentSlot.Grip),
                AttachmentStatus(TWLK_AutocannonAttachmentSlot.Special),
                AttachmentStatus(TWLK_AutocannonAttachmentSlot.Muzzle));
            return _inspectCache;
        }

        private string AttachmentStatus(TWLK_AutocannonAttachmentSlot slot)
        {
            string attachment = AttachmentDefName(slot);
            if (slot == TWLK_AutocannonAttachmentSlot.Special && !string.IsNullOrEmpty(railKnifeAttachment))
            {
                string knifeLabel = TWLK_AutocannonAttachmentUtility.AttachmentLabel(railKnifeAttachment);
                return string.IsNullOrEmpty(attachment) ? knifeLabel :
                    TWLK_AutocannonAttachmentUtility.AttachmentLabel(attachment) + " + " + knifeLabel;
            }
            if (string.IsNullOrEmpty(attachment))
            {
                return TWLK_Translation.Get("TWLK_None");
            }

            return TWLK_AutocannonAttachmentUtility.AttachmentLabel(attachment);
        }

        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            foreach (Gizmo g in base.CompGetGizmosExtra())
            {
                yield return g;
            }

            foreach (Gizmo g in GetAutocannonGizmos(null))
            {
                yield return g;
            }
        }

        public IEnumerable<Gizmo> GetAutocannonGizmos(Pawn wearer)
        {
            // 选中期间每帧取 gizmo：命令实例只建一次，每帧按状态戳刷新可变字段。
            // 两个调用点传入的 wearer 都等价于 GetWearer(parent)（装备态=持枪小人，
            // 地面态=null），因此点击时实时取，不影响复用。
            if (_gizmoList == null)
            {
                BuildGizmos();
            }

            RefreshGizmoState();
            return _gizmoList;
        }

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
        private bool _stHevt;
        private bool _stPrioritize;

        private void BuildGizmos()
        {
            _modeCmd = new Command_TWLK_FireModeSelect(BuildFireModeMenu)
            {
                defaultDesc = FireModeDescText(),
                icon = TexCommand.Attack,
                action = () =>
                {
                    CycleFireMode();
                    Messages.Message(
                        TWLK_Translation.Format(
                            "TWLK_Message_AutocannonFireModeChanged", FireModeLabel()),
                        parent,
                        MessageTypeDefOf.TaskCompletion,
                        historical: false);
                }
            };

            _ammoCmd = new Command_TWLK_AmmoSelect(
                this,
                parent,
                TWLK_Translation.Get("TWLK_Weapon_Autocannon"));

            _priorityCmd = new TWLK_DisablableCommand
            {
                icon = TexCommand.Attack,
                action = () =>
                {
                    if (CurrentAmmo?.defName == "TWLK_Ammo_ProximityHE") return;
                    ToggleTargetPriority();
                    Messages.Message(
                        TWLK_Translation.Format(
                            "TWLK_Message_AutocannonTargetPriorityChanged", TargetPriorityLabel()),
                        parent,
                        MessageTypeDefOf.TaskCompletion,
                        historical: false);
                }
            };

            _reloadCmd = new TWLK_DisablableCommand
            {
                icon = TexCommand.DesirePower,
                action = () =>
                {
                    Pawn reloadWearer = GetWearer(parent);
                    if (reloadWearer != null && reloadWearer.Spawned && !reloadWearer.Dead)
                    {
                        Job job = JobMaker.MakeJob(TWLK_JobDefOf.TWLK_ReloadAutocannon, parent);
                        job.playerForced = true;
                        reloadWearer.jobs.TryTakeOrderedJob(job, JobTag.Misc);
                    }
                    else
                    {
                        StartReload();
                    }
                }
            };

            _gizmoList = new List<Gizmo>(4)
            {
                _modeCmd,
                _ammoCmd,
                _priorityCmd,
                _reloadCmd
            };
        }

        private void RefreshGizmoState()
        {
            bool reloading = IsReloading;
            int reloadTenths = reloading ? Mathf.RoundToInt(reloadTicksLeft / 6f) : 0;
            bool magFull = ammoCount >= MagazineCapacity;
            bool isHevt = CurrentAmmo?.defName == "TWLK_Ammo_ProximityHE";

            if (_stFireMode != (int)fireMode)
            {
                _stFireMode = (int)fireMode;
                _modeCmd.defaultLabel = TWLK_Translation.Format(
                    "TWLK_Command_FireModeLabel", FireModeLabel());
            }

            // Always refresh: the cached command objects survive re-drafting and save
            // loading, so a change-only refresh leaves an empty or stale label.
            {
                _stHevt = isHevt;
                _stPrioritize = prioritizeThreat;
                _priorityCmd.defaultLabel = isHevt
                    ? TWLK_Translation.Get("TWLK_TargetPriority_AntiAir")
                    : TargetPriorityLabel();
                _priorityCmd.defaultDesc = isHevt
                    ? TWLK_Translation.Get("TWLK_TargetPriority_AntiAirDesc")
                    : TargetPriorityDesc();
            }

            if (_stAmmo != ammoCount || _stMag != MagazineCapacity)
            {
                _stAmmo = ammoCount;
                _stMag = MagazineCapacity;
                _ammoCmd.defaultLabel = TWLK_Translation.Format(
                    "TWLK_Command_AmmoLabel", ammoCount, MagazineCapacity);
                _reloadCmd.defaultDesc = TWLK_Translation.Format(
                    "TWLK_Command_AutocannonReloadDesc",
                    ReloadTimeSeconds.ToString("0.#"), MagazineCapacity);
            }

            if (_stAmmoDef != CurrentAmmo)
            {
                // 弹种变化同步 gizmo 图标与悬停弹道数据（与步枪同一状态戳方案）。
                _stAmmoDef = CurrentAmmo;
                _ammoCmd.RefreshAmmoState();
            }

            if (_stReloading != reloading || _stReloadTenths != reloadTenths)
            {
                _stReloading = reloading;
                _stReloadTenths = reloadTenths;
                _reloadCmd.defaultLabel = reloading
                    ? TWLK_Translation.Format(
                        "TWLK_Command_Reloading", (reloadTicksLeft / 60f).ToString("0.0"))
                    : TWLK_Translation.Format(
                        "TWLK_Command_Reload", ReloadTimeSeconds.ToString("0.#"));
            }

            // 每帧整体覆写禁用态（Command.Disable 会叠加原因，不能用于复用实例）。
            Pawn wearer = GetWearer(parent);
            string reloadingReason = reloading
                ? TWLK_Translation.Get("TWLK_Disabled_Reloading")
                : null;
            _modeCmd.SetDisabledState(reloading, reloadingReason);
            _ammoCmd.SetDisabledState(reloading, reloadingReason);
            _priorityCmd.SetDisabledState(
                isHevt,
                isHevt
                    ? TWLK_Translation.Get("TWLK_Disabled_AntiAirActive")
                    : null);
            _reloadCmd.SetDisabledState(
                reloading || magFull || (wearer != null && wearer.Downed),
                reloading
                    ? reloadingReason
                    : magFull
                        ? TWLK_Translation.Get("TWLK_Disabled_MagazineFull")
                        : wearer != null && wearer.Downed
                            ? TWLK_Translation.Get("TWLK_Disabled_CannotAct")
                            : null);
        }

        public static Pawn GetWearer(ThingWithComps thing)
        {
            if (thing?.ParentHolder is Pawn_EquipmentTracker tracker)
            {
                return tracker.pawn;
            }

            return null;
        }
    }

    [DefOf]
    public static class TWLK_JobDefOf
    {
        public static JobDef TWLK_ReloadAutocannon;

        static TWLK_JobDefOf()
        {
            DefOfHelper.EnsureInitializedInCtor(typeof(TWLK_JobDefOf));
        }
    }

    public class JobDriver_TWLK_ReloadAutocannon : JobDriver
    {
        private Comp_TWLK_Autocannon Mag =>
            job.targetA.Thing != null
                ? job.targetA.Thing.TryGetComp<Comp_TWLK_Autocannon>()
                : null;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return true;
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOn(() => Mag == null);
            this.FailOn(() => Mag != null && !Mag.CanStartReload() && !Mag.IsReloading);

            Toil start = ToilMaker.MakeToil("StartReload");
            start.initAction = () =>
            {
                Comp_TWLK_Autocannon mag = Mag;
                if (mag == null)
                {
                    EndJobWith(JobCondition.Incompletable);
                    return;
                }

                if (!mag.IsReloading)
                {
                    mag.StartReload();
                }

                pawn.pather.StopDead();
            };
            start.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return start;

            Toil wait = ToilMaker.MakeToil("WaitReload");
            wait.tickAction = () =>
            {
                Comp_TWLK_Autocannon mag = Mag;
                if (mag == null)
                {
                    EndJobWith(JobCondition.Incompletable);
                    return;
                }

                if (!mag.IsReloading)
                {
                    ReadyForNextToil();
                }
            };
            wait.defaultCompleteMode = ToilCompleteMode.Never;
            wait.WithProgressBar(
                TargetIndex.A,
                () =>
                {
                    Comp_TWLK_Autocannon mag = Mag;
                    if (mag == null || mag.ReloadTicksTotal <= 0)
                    {
                        return 1f;
                    }

                    return 1f - (mag.reloadTicksLeft / (float)mag.ReloadTicksTotal);
                });
            yield return wait;

            Toil done = ToilMaker.MakeToil("ReloadDone");
            done.initAction = () =>
            {
                Comp_TWLK_Autocannon mag = Mag;
                if (mag != null && mag.ammoCount < mag.MagazineCapacity)
                {
                    mag.FinishReloadImmediate();
                }
            };
            done.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return done;
        }
    }

    public class Verb_TWLK_Autocannon : Verb_Shoot
    {
        // 混合弹种包含非爆炸弹，不能用 forcedMissRadius 调整精度。
        // 点射档采用模块化枪半自动档的命中倍率，全自动档保持基础值。
        public const float PrecisionAccuracyFactor = 1.5f;
        // 霰弹单独使用弹丸散布，不叠加全自动的整枪命中率惩罚。
        public const int CanisterPelletCount = 20;
        public const float CanisterSpreadAngleDegrees = 3.5f;
        public const float CanisterMinSpreadRadius = 0.25f;
        public const float CanisterMaxSpreadRadius = 3.5f;

        private Comp_TWLK_Autocannon Magazine =>
            EquipmentSource != null
                ? EquipmentSource.TryGetComp<Comp_TWLK_Autocannon>()
                : null;

        // 攻击按钮图标走 Verb.UIIcon；合成画布装枪口后是 2048×1024，
        // 整张贴图塞进方形按钮会压扁，改送内容保比的方形图标。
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

        // 全自动（三连发）暖机 0.3 秒、点射 1.8 秒，故阈值取 1 秒；压制档另用类型判定。
        public bool IsAutoMode =>
            verbProps != null &&
            verbProps.warmupTime < 1f;

        public override ThingDef Projectile
        {
            get
            {
                Comp_TWLK_Autocannon mag = Magazine;
                if (mag != null)
                {
                    return mag.CurrentProjectileDef();
                }

                return base.Projectile;
            }
        }

        public bool IsHevtAmmo =>
            Magazine?.CurrentAmmo?.defName == "TWLK_Ammo_ProximityHE";

        // 对地 = EffectiveRange；防空索敌/拦截 = 2 倍（不写进 EffectiveRange，避免打地也翻倍）。
        public const float HevtAntiAirRangeFactor = 2f;

        public float GroundEffectiveRange => EffectiveRange;

        public float AntiAirEffectiveRange => EffectiveRange * HevtAntiAirRangeFactor;

        // 防空施法全程绕开地形 LOS（TryStartCastOn 预热期间也会反复查射击线）。
        // 授权绑定“本次施法”而非持久标志：TryStartCastOn 内部校验发生在姿态创建
        // 之前，用同步窗口标志覆盖；姿态期靠 Stance_Busy 引用比对——姿态一旦以
        // 任何方式结束（打完/被打断/换枪/倒地）旁路立即失效，不再依赖任何清零
        // 点，防空瞄准被打断后不会把穿墙/双倍射程留给后续对地射击。连发的第
        // 2—N 发不带姿态（与旧 finally 在第 1 发后清标志的既定语义一致），
        // 回退到 IsAntiAirTarget(currentTarget) 判定。
        private bool antiAirCastPending;
        private Stance_Busy antiAirStance;

        public bool AntiAirLosBypass =>
            antiAirCastPending ||
            (antiAirStance != null && CasterPawn?.stances?.curStance == antiAirStance);

        internal void BeginAntiAirAuthorization()
        {
            antiAirCastPending = true;
        }

        internal void EndAntiAirAuthorization(Pawn pawn, bool bindStance)
        {
            antiAirCastPending = false;
            antiAirStance = bindStance
                ? pawn?.stances?.curStance as Stance_Busy
                : null;
        }

        private void ClearAntiAirAuthorization()
        {
            antiAirCastPending = false;
            antiAirStance = null;
        }

        private static bool IsAntiAirTarget(LocalTargetInfo target)
        {
            return target.HasThing && target.Thing is Projectile;
        }

        private bool ShouldBypassTerrainForTarget(LocalTargetInfo targ)
        {
            return IsHevtAmmo && (AntiAirLosBypass || IsAntiAirTarget(targ));
        }

        public override bool ValidateTarget(LocalTargetInfo target, bool showMessages = true)
        {
            if (IsHevtAmmo && ShouldBypassTerrainForTarget(target))
            {
                // 防空不依赖对地视线；目标可以是空中弹体或预测格。
                if (!target.IsValid)
                {
                    return false;
                }

                if (CasterIsPawn && !CasterPawn.Drafted && target.Thing is Projectile)
                {
                    return true;
                }

                return true;
            }

            if (target.Thing is Projectile)
            {
                return false;
            }

            return base.ValidateTarget(target, showMessages);
        }

        public override bool CanHitTarget(LocalTargetInfo targ)
        {
            if (ShouldBypassTerrainForTarget(targ))
            {
                return CanHitTargetFrom(caster.Position, targ);
            }

            return base.CanHitTarget(targ);
        }

        public override bool CanHitTargetFrom(IntVec3 root, LocalTargetInfo targ)
        {
            if (IsHevtAmmo && ShouldBypassTerrainForTarget(targ))
            {
                if (!targ.IsValid || caster?.Map == null)
                {
                    return false;
                }

                // 防空锁弹体：用弹体实时坐标算距离，不用落点 Position（常隔山）。
                if (IsAntiAirTarget(targ) && targ.Thing is Projectile airThreat && !airThreat.Destroyed)
                {
                    Vector3 airPos = airThreat.ExactPosition;
                    float airDist = (airPos - root.ToVector3Shifted()).Yto0().MagnitudeHorizontal();
                    return airDist <= AntiAirEffectiveRange + 0.1f && airDist >= verbProps.minRange;
                }

                IntVec3 cell = targ.Cell;
                if (!cell.InBounds(caster.Map))
                {
                    return false;
                }

                float dist = root.DistanceTo(cell);
                // 防空施法中 lead 格也按防空射程，且不查 LOS。
                float maxRange = AntiAirLosBypass ? AntiAirEffectiveRange : GroundEffectiveRange;
                return dist <= maxRange + 0.1f && dist >= verbProps.minRange;
            }

            return base.CanHitTargetFrom(root, targ);
        }

        // 禁止用 Available 表达空弹：狩猎/换装中主 Verb 突然不可用会 native 闪退。
        // 空弹与换弹只在 TryCastShot 拦截。
        public override bool Available()
        {
            return base.Available();
        }

        protected override bool TryCastShot()
        {
            if (!TWLK_WeaponSwapSafety.IsVerbEquipmentValid(this))
            {
                return false;
            }

            Comp_TWLK_Autocannon mag = Magazine;
            if (mag != null && !mag.TryConsumeAmmo())
            {
                if (CasterIsPawn && CasterPawn.Faction == Faction.OfPlayer)
                {
                    Messages.Message(
                        TWLK_Translation.Get(
                            mag.IsReloading
                                ? "TWLK_Message_AutocannonReloading"
                                : "TWLK_Message_AutocannonNoAmmo"),
                        CasterPawn,
                        MessageTypeDefOf.RejectInput,
                        historical: false);
                }

                return false;
            }

            // 普通弹由外层 TryCastNextBurstShot 统一生成原版 ShotFlash；这里只负责发射与烟。
            bool fired;
            bool hevtPath = false;
            if (mag?.CurrentAmmo?.defName == "TWLK_Ammo_ProximityHE")
            {
                bool antiAirShot = AntiAirLosBypass || IsAntiAirTarget(currentTarget);
                hevtPath = antiAirShot;
                fired = antiAirShot
                    ? TryCastHevtAntiAirShot()
                    : base.TryCastShot();
            }
            else
            {
                if (mag?.CurrentAmmo?.defName == "TWLK_Ammo_Shot")
                {
                    LocalTargetInfo originalTarget = currentTarget;
                    fired = false;
                    float spreadRadius = CanisterSpreadRadius(originalTarget);
                    for (int i = 0; i < CanisterPelletCount; i++)
                    {
                        // 保留一枚中心弹，其余弹丸在目标周围形成圆形、距离相关的散布。
                        currentTarget = i == 0
                            ? originalTarget
                            : new LocalTargetInfo(CanisterPelletCell(originalTarget.Cell, spreadRadius));
                        fired |= base.TryCastShot();
                    }

                    currentTarget = originalTarget;
                }
                else
                {
                    fired = base.TryCastShot();
                }
            }

            if (fired)
            {
                Vector3 target = currentTarget.CenterVector3;
                Vector3 flamePos = TWLK_AutocannonDraw.FlameOrigin(caster, target);
                if (caster?.Map != null)
                {
                    float flash = TWLK_NewMuzzleParts.FlashFactor(mag?.muzzleAttachment);
                    float flameScale = (verbProps != null
                        ? Mathf.Max(0.8f, verbProps.muzzleFlashScale / 9f)
                        : 1.4f) * flash;
                    TWLK_MuzzleFx.ThrowMuzzleFlame(
                        caster.Map,
                        flamePos,
                        target - flamePos,
                        flameScale,
                        (verbProps != null ? verbProps.muzzleFlashScale : 12.6f) * flash);
                    TWLK_MuzzleFx.MarkExplicitShotFlash();

                    if (!hevtPath)
                    {
                        TWLK_MuzzleFx.ThrowMuzzleSmoke(
                            caster.Map, flamePos, target - flamePos,
                            2.4f * TWLK_NewMuzzleParts.SmokeFactor(mag?.muzzleAttachment));
                    }
                }

                TWLK_CasingUtility.Throw(
                    caster,
                    target,
                    TWLK_AutocannonDraw.CasingOrigin(caster, target),
                    TWLK_CasingCaliber.Large);
            }

            return fired;
        }

        private float CanisterSpreadRadius(LocalTargetInfo target)
        {
            float distance = caster != null
                ? caster.Position.DistanceTo(target.Cell)
                : 0f;
            float angle = CanisterSpreadAngleDegrees * Mathf.Deg2Rad;
            return Mathf.Clamp(
                distance * Mathf.Tan(angle),
                CanisterMinSpreadRadius,
                CanisterMaxSpreadRadius);
        }

        private IntVec3 CanisterPelletCell(IntVec3 center, float spreadRadius)
        {
            float angle = Rand.Range(0f, Mathf.PI * 2f);
            // 线性半径让更多弹丸留在中心，避免圆形散布边缘过度稀疏。
            float radius = Rand.Value * spreadRadius;
            IntVec3 cell = center + new IntVec3(
                Mathf.RoundToInt(Mathf.Cos(angle) * radius),
                0,
                Mathf.RoundToInt(Mathf.Sin(angle) * radius));
            Map map = caster?.Map;
            return map == null
                ? cell
                : new IntVec3(
                    Mathf.Clamp(cell.x, 0, map.Size.x - 1),
                    0,
                    Mathf.Clamp(cell.z, 0, map.Size.z - 1));
        }

        /// <summary>
        /// 防空专用发射：不走 ShotReport 散布，不检查对地 LOS，
        /// 发射瞬间按威胁实时位置重算 lead。
        /// </summary>
        private bool TryCastHevtAntiAirShot()
        {
            if (currentTarget.HasThing && currentTarget.Thing.Destroyed)
            {
                ClearAntiAirAuthorization();
                return false;
            }

            Map map = caster?.Map;
            if (map == null || Projectile == null)
            {
                ClearAntiAirAuthorization();
                return false;
            }

            // 防空出膛点用角色中心，避免枪口偏移穿进墙体导致“隔墙打不出去”。
            Vector3 origin = caster.DrawPos;
            origin.y = 0f;
            LocalTargetInfo shootTarget = currentTarget;
            const bool antiAirShot = true;
            float rangeLimit = AntiAirEffectiveRange;

            // 若还锁着敌弹，开火瞬间重算提前点（用防空射程，不对地翻倍）。
            if (currentTarget.Thing is Projectile threat && !threat.Destroyed)
            {
                IntVec3 leadCell = TWLK_Patch_Autocannon_PawnTick.ComputeLeadCell(
                    caster as Pawn, threat, rangeLimit, out _);
                if (leadCell.IsValid)
                {
                    shootTarget = new LocalTargetInfo(leadCell);
                }
                else
                {
                    Vector3 air = threat.ExactPosition;
                    IntVec3 airCell = air.ToIntVec3();
                    shootTarget = airCell.InBounds(map)
                        ? new LocalTargetInfo(airCell)
                        : new LocalTargetInfo(threat.Position);
                }
            }

            if (!shootTarget.IsValid || !shootTarget.Cell.InBounds(map))
            {
                ClearAntiAirAuthorization();
                return false;
            }

            float dist = caster.Position.DistanceTo(shootTarget.Cell);
            if (dist > rangeLimit + 0.1f || dist < verbProps.minRange)
            {
                ClearAntiAirAuthorization();
                return false;
            }

            ThingDef projDef = Projectile;
            // 从持枪格生成；Launch 时防空禁用枪口前移，保证起点在可站立格。
            TWLK_Patch_Autocannon_ProjectileLaunch.SuppressMuzzleOffset = antiAirShot;
            Projectile proj;
            try
            {
                proj = (Projectile)GenSpawn.Spawn(projDef, caster.Position, map);
                proj.Launch(
                    caster,
                    origin,
                    shootTarget,
                    shootTarget,
                    ProjectileHitFlags.IntendedTarget,
                    preventFriendlyFire: true,
                    equipment: EquipmentSource,
                    targetCoverDef: null);
            }
            finally
            {
                TWLK_Patch_Autocannon_ProjectileLaunch.SuppressMuzzleOffset = false;
                ClearAntiAirAuthorization();
            }

            // HEVT 由外层统一生成项目枪焰；这里补加大口径前喷烟（枪焰链）。
            Vector3 flamePos = TWLK_AutocannonDraw.FlameOrigin(
                caster, shootTarget.CenterVector3);
            Vector3 aimDir = shootTarget.CenterVector3 - flamePos;
            TWLK_MuzzleFx.ThrowMuzzleSmoke(map, flamePos, aimDir,
                2.4f * TWLK_NewMuzzleParts.SmokeFactor(EquipmentSource?.TryGetComp<Comp_TWLK_Autocannon>()?.muzzleAttachment));

            return true;
        }

    }

    // 压制档：无瞄准连射＋弹着点压制减益。全自动与压制档暖机同为 1 tick，
    // 无法用暖机时间区分，故压制档使用独立子类。
    public class Verb_TWLK_AutocannonSuppressive : Verb_TWLK_Autocannon
    {
        // 远距值保留作兼容；实际命中倍率走共享的 AccuracyFactorAtDistance。
        public const float SuppressiveAccuracyFactor = 0.35f;
    }

    /// <summary>
    /// 机炮绘制：持枪贴图 / 射击点 / 枪焰 三套独立偏移，改一处不连带其他。
    /// </summary>
    public static class TWLK_AutocannonDraw
    {
        public const float WeaponScale = 0.7f;
        public const float WeaponDrawSize = 2.4f * WeaponScale;
        public const float GroundWeaponDrawSize = 2.11f;

        public const float MuzzleForward = 1.8f * WeaponScale;
        public const float CasingForward = -0.3f * WeaponScale;
        public static readonly Vector3 MuzzlePositionOffset = new Vector3(0f, 0f, -0.025f);

        public static Vector3 ReloadRockOffsetForFacing(Rot4 facing, int ticksLeft, int totalTicks)
        {
            float progress = Mathf.Clamp01(1f - ticksLeft / (float)Mathf.Max(1, totalTicks));
            float envelope = Mathf.Sin(progress * Mathf.PI);
            float phase = progress * Mathf.PI * 6f;
            float sideways = Mathf.Sin(phase) * 0.035f * envelope;
            float depth = Mathf.Cos(phase) * 0.022f * envelope;
            if (facing == Rot4.West) sideways = -sideways;
            return new Vector3(sideways, 0f, depth);
        }

        public static bool IsAutocannon(Thing eq)
        {
            return eq?.def != null && eq.def.defName == "TWLK_Gun_30mmAutocannon";
        }

        public static bool HoldingAutocannon(Thing shooter)
        {
            Pawn p = shooter as Pawn;
            if (p?.equipment?.Primary == null)
            {
                return false;
            }

            return IsAutocannon(p.equipment.Primary);
        }

        public static bool IsAimingOrFiring(Pawn pawn)
        {
            if (pawn?.stances?.curStance == null)
            {
                return false;
            }

            return pawn.stances.curStance is Stance_Busy;
        }

        // 1) 仅枪体贴图（站姿 / 射击持枪）。
        public static Vector3 BodyOffsetForFacing(Rot4 facing, bool aiming)
        {
            if (!aiming)
            {
                if (facing == Rot4.East)
                {
                    return new Vector3(0.056f, 0.014f, 0.084f);
                }

                if (facing == Rot4.West)
                {
                    return new Vector3(-0.056f, 0.014f, 0.056f);
                }

                if (facing == Rot4.North)
                {
                    return new Vector3(0.154f, 0.014f, 0.084f);
                }

                return new Vector3(0.154f, 0.014f, 0.084f);
            }

            if (facing == Rot4.East)
            {
                return new Vector3(0.119f, 0.014f, 0.178f);
            }

            if (facing == Rot4.West)
            {
                return new Vector3(-0.084f, 0.014f, 0.164f);
            }

            if (facing == Rot4.North)
            {
                // 射击向上：枪体贴图略偏右 → 向左收。
                return new Vector3(0.20f, 0.014f, 0.126f);
            }

            // 射击向下：枪体贴图略偏左 → 向右收。
            return new Vector3(0.12f, 0.014f, 0.112f);
        }

        // 2) 射击位置：瞄准饼 / 弹道 / 弹壳。
        public static Vector3 ShootOffsetForFacing(Rot4 facing)
        {
            if (facing == Rot4.East)
            {
                return new Vector3(0.119f, 0.014f, 0.178f);
            }

            if (facing == Rot4.West)
            {
                return new Vector3(-0.084f, 0.014f, 0.164f);
            }

            if (facing == Rot4.North)
            {
                return new Vector3(0.25f, 0.014f, 0.126f);
            }

            return new Vector3(0.085f, 0.014f, 0.112f);
        }

        // 3) 枪焰：默认与射击同值，可单独改。
        public static Vector3 FlameOffsetForFacing(Rot4 facing)
        {
            return ShootOffsetForFacing(facing);
        }

        public static Vector3 OffsetForFacing(Rot4 facing, bool aiming, bool fx = false)
        {
            // 兼容旧调用：fx=true 走射击/枪焰链，否则走枪体。
            return fx ? ShootOffsetForFacing(facing) : BodyOffsetForFacing(facing, aiming);
        }

        public static Vector3 OffsetForThing(Thing t, bool aiming, bool fx = false)
        {
            Rot4 facing = Rot4.South;
            if (t is Pawn p)
            {
                facing = p.Rotation;
            }

            return OffsetForFacing(facing, aiming, fx);
        }

        public static Vector3 ShootOffsetForThing(Thing t)
        {
            Rot4 facing = Rot4.South;
            if (t is Pawn p)
            {
                facing = p.Rotation;
            }

            return ShootOffsetForFacing(facing);
        }

        public static Vector3 FlameOffsetForThing(Thing t)
        {
            Rot4 facing = Rot4.South;
            if (t is Pawn p)
            {
                facing = p.Rotation;
            }

            return FlameOffsetForFacing(facing);
        }

        public static Vector3 AlongAim(Thing shooter, Vector3 targetCenter, float forward)
        {
            Vector3 basePos = shooter.DrawPos + ShootOffsetForThing(shooter);
            Vector3 dir = targetCenter - basePos;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.0001f)
            {
                return ClampToMap(basePos, shooter.Map);
            }

            Vector3 offset = forward >= 0f ? MuzzlePositionOffset : Vector3.zero;
            return ClampToMap(basePos + offset + dir.normalized * forward, shooter.Map);
        }

        public static Vector3 FlameOrigin(Thing shooter, Vector3 targetCenter)
        {
            if (TryGeometry(shooter, targetCenter, false, out Vector3 muzzle)) return muzzle;
            Vector3 basePos = shooter.DrawPos + FlameOffsetForThing(shooter);
            Vector3 dir = targetCenter - basePos;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.0001f)
            {
                return ClampToMap(basePos, shooter.Map);
            }

            return ClampToMap(
                basePos + MuzzlePositionOffset + dir.normalized * MuzzleForward,
                shooter.Map);
        }

        // 防止枪口偏移把弹道起点推出地图外 → ThingsListAt 越界红字
        public static Vector3 ClampToMap(Vector3 pos, Map map)
        {
            if (map == null)
            {
                return pos;
            }

            // 留 0.1 边距，避免刚好踩在边界格外侧
            float min = 0.1f;
            float maxX = map.Size.x - 0.1f;
            float maxZ = map.Size.z - 0.1f;
            pos.x = Mathf.Clamp(pos.x, min, maxX);
            pos.z = Mathf.Clamp(pos.z, min, maxZ);
            return pos;
        }

        public static Vector3 MuzzleOrigin(Thing shooter, Vector3 targetCenter)
        {
            if (TryGeometry(shooter, targetCenter, false, out Vector3 muzzle)) return muzzle;
            return AlongAim(shooter, targetCenter, MuzzleForward);
        }

        public static Vector3 CasingOrigin(Thing shooter, Vector3 targetCenter)
        {
            if (TryGeometry(shooter, targetCenter, true, out Vector3 casing)) return casing;
            return AlongAim(shooter, targetCenter, CasingForward);
        }

        private static bool TryGeometry(Thing shooter, Vector3 targetCenter, bool casing, out Vector3 result)
        {
            var pawn = shooter as Pawn;
            if (TWLK_WeaponMuzzleGeometry.TryWorldPosition(pawn, pawn?.equipment?.Primary, targetCenter,
                BodyOffsetForFacing(pawn?.Rotation ?? Rot4.South, true), casing, out result))
            {
                result = ClampToMap(result, shooter.Map);
                return true;
            }
            return false;
        }
    }

    // 1.6：TryFindShootLineFromTo 非虚；防空索敌时强制给出跨地形射击线。
    [HarmonyPatch(typeof(Verb), nameof(Verb.TryFindShootLineFromTo))]
    public static class TWLK_Patch_Autocannon_AntiAirShootLine
    {
        public static bool Prefix(
            Verb __instance,
            IntVec3 root,
            LocalTargetInfo targ,
            ref ShootLine resultingLine,
            bool ignoreRange,
            ref bool __result)
        {
            Verb_TWLK_Autocannon verb = __instance as Verb_TWLK_Autocannon;
            if (verb == null || !verb.IsHevtAmmo)
            {
                return true;
            }

            if (!verb.AntiAirLosBypass && !(targ.HasThing && targ.Thing is Projectile))
            {
                return true;
            }

            Map map = verb.caster?.Map;
            if (map == null || !targ.IsValid)
            {
                __result = false;
                resultingLine = default(ShootLine);
                return false;
            }

            IntVec3 dest = targ.Cell;
            if (targ.Thing is Projectile airThreat && !airThreat.Destroyed)
            {
                IntVec3 airCell = airThreat.ExactPosition.ToIntVec3();
                if (airCell.InBounds(map))
                {
                    dest = airCell;
                }
            }

            if (!dest.InBounds(map))
            {
                __result = false;
                resultingLine = default(ShootLine);
                return false;
            }

            if (!ignoreRange)
            {
                float dist = root.DistanceTo(dest);
                if (dist > verb.AntiAirEffectiveRange + 0.1f ||
                    dist < verb.verbProps.minRange)
                {
                    __result = false;
                    resultingLine = default(ShootLine);
                    return false;
                }
            }

            resultingLine = new ShootLine(root, dest);
            __result = true;
            return false;
        }
    }

    // Shared launch patch reads this context while HEVT is firing overhead.
    public static class TWLK_Patch_Autocannon_ProjectileLaunch
    {
        // 防空越顶弹禁用枪口前移，避免 origin 落入墙体/山体单元格。
        public static bool SuppressMuzzleOffset;
    }

    public static class TWLK_Patch_Autocannon_ShotContext
    {
        [ThreadStatic]
        public static Verb ActiveVerb;

        [ThreadStatic]
        public static bool MainSoundResolved;

        [ThreadStatic]
        public static bool SuppressVanillaShotFlash;

        public static void Clear()
        {
            ActiveVerb = null;
            MainSoundResolved = false;
            SuppressVanillaShotFlash = false;
        }

        public static bool ShouldSuppressVanillaShotFlash(FleckDef fleckDef)
        {
            if (!SuppressVanillaShotFlash || fleckDef == null)
            {
                return false;
            }

            string defName = fleckDef.defName ?? string.Empty;
            bool isShotFlash = fleckDef == FleckDefOf.ShotFlash ||
                defName.Equals("ShotFlash", StringComparison.OrdinalIgnoreCase);
            if (!isShotFlash)
            {
                return false;
            }

            SuppressVanillaShotFlash = false;
            return true;
        }
    }

    [HarmonyPatch(
        typeof(SoundStarter),
        nameof(SoundStarter.PlayOneShot),
        typeof(SoundDef),
        typeof(SoundInfo))]
    public static class TWLK_Patch_ModularWeapon_DynamicShotSound
    {
        public static bool Prefix(ref SoundDef soundDef, ref SoundInfo info)
        {
            Verb activeVerb = TWLK_Patch_Autocannon_ShotContext.ActiveVerb;
            bool isTwlKWeapon =
                activeVerb is Verb_TWLK_AmmoConsumingSingleShot ||
                activeVerb is Verb_TWLK_Autocannon;
            bool isMainSound = soundDef != null &&
                soundDef == activeVerb?.verbProps?.soundCast;
            bool isTailSound = soundDef != null &&
                soundDef == activeVerb?.verbProps?.soundCastTail;
            if (!isTwlKWeapon || (!isMainSound && !isTailSound))
            {
                return true;
            }

            // Automatic fire is represented by one looping sustainer per weapon;
            // suppress the per-shot one-shot while that sustainer owns the sound.
            if (TWLK_WeaponSustainedSound.IsActive(activeVerb))
            {
                return false;
            }

            if (activeVerb is Verb_TWLK_AmmoConsumingSingleShot &&
                isMainSound && !TWLK_Patch_Autocannon_ShotContext.MainSoundResolved)
            {
                Comp_TWLK_SingleShotFireModes rifle = activeVerb.EquipmentSource?
                    .TryGetComp<Comp_TWLK_SingleShotFireModes>();
                if (rifle != null)
                {
                    soundDef = rifle.ResolveShotSound(soundDef);
                }
                // Resolve the main sound once, but keep the burst context
                // alive until TryCastNextBurstShot returns so soundCastTail
                // receives the same volume treatment.  Unrelated sounds do
                // not match either soundDef and therefore remain untouched.
                TWLK_Patch_Autocannon_ShotContext.MainSoundResolved = true;
            }

            info.volumeFactor *= TWLK_Mod.WeaponVolume;
            return true;
        }
    }

    // 原版在自定义 TryCastShot 返回后才创建 ShotFlash；上下文必须覆盖整个外层调用。
    [HarmonyPatch(typeof(Verb), "TryCastNextBurstShot")]
    public static class TWLK_Patch_ModularWeapon_ShotFlashContext
    {
        public static void Prefix(Verb __instance)
        {
            TWLK_Patch_Autocannon_ShotContext.Clear();

            if (!(__instance is Verb_TWLK_AmmoConsumingSingleShot) &&
                !(__instance is Verb_TWLK_Autocannon))
            {
                return;
            }

            TWLK_Patch_Autocannon_ShotContext.ActiveVerb = __instance;
            // Start (or refresh) the weapon's looping sustainer before the
            // native per-shot sound is requested, so that request is suppressed
            // and never consumes one of the 32 world one-shot sources.
            TWLK_WeaponSustainedSound.MarkShot(__instance);
        }

        public static void Postfix()
        {
            TWLK_Patch_Autocannon_ShotContext.Clear();
        }

        public static Exception Finalizer(Exception __exception)
        {
            TWLK_Patch_Autocannon_ShotContext.Clear();
            return __exception;
        }
    }

    [HarmonyPatch(typeof(FleckMaker), nameof(FleckMaker.Static), typeof(Vector3), typeof(Map), typeof(FleckDef), typeof(float))]
    public static class TWLK_Patch_ModularWeapon_SuppressVanillaMuzzleFlash
    {
        public static bool Prefix(FleckDef fleckDef)
        {
            return !TWLK_Patch_Autocannon_ShotContext
                .ShouldSuppressVanillaShotFlash(fleckDef);
        }
    }

    [HarmonyPatch(typeof(FleckMaker), nameof(FleckMaker.Static), typeof(IntVec3), typeof(Map), typeof(FleckDef), typeof(float))]
    public static class TWLK_Patch_ModularWeapon_SuppressVanillaMuzzleFlashCell
    {
        public static bool Prefix(FleckDef fleckDef)
        {
            return !TWLK_Patch_Autocannon_ShotContext
                .ShouldSuppressVanillaShotFlash(fleckDef);
        }
    }

    /// <summary>
    /// 装备中的武器默认不 Tick；挂在持有者 Pawn.Tick 上驱动换弹计时与自动换弹。
    /// </summary>
    public static class TWLK_Patch_Autocannon_PawnTick
    {
        private sealed class ProjTrack
        {
            public Vector3 lastPos;
            public int lastTick;
            public Vector3 velCellsPerTick;
            public bool hasVel;
        }

        // 弱键缓存：键（弹体）被销毁并回收后，条目连同速度样本自动消失，
        // 不再需要按期清扫，也不会把已销毁弹体钉在内存里。
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Projectile, ProjTrack>
            ProjTracks =
            new System.Runtime.CompilerServices.ConditionalWeakTable<Projectile, ProjTrack>();
        // CWT 无索引器；用非捕获的静态回调做 upsert，避免每次分配委托。
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Projectile, ProjTrack>.CreateValueCallback
            CreateProjTrack = _ => new ProjTrack();

        // 搜索可每 5 Tick；开火节流略放宽。
        private const int AntiAirScanInterval = 5;
        private const int AntiAirFireInterval = 10;
        private const float MaxInterceptTicks = 240f;
        // 允许横穿/略偏后的 lead（交叉弹道常见），只挡明显身后解。
        private const float MinLeadForwardDot = -0.35f;
        // 求解时把 HEVT 速度略估慢，lead 更靠前，配合 5 格近炸提高相遇率。
        private const float LeadSpeedBias = 0.88f;
        // 开火前预热补偿（全自动约 0.12s≈7tick；点射另加）。
        private const float BaseAimDelayTicks = 8f;

        internal static void TryAntiAirTargeting(Pawn pawn, Comp_TWLK_Autocannon mag)
        {
            if (mag.CurrentAmmo?.defName != "TWLK_Ammo_ProximityHE")
            {
                return;
            }

            if (!pawn.Drafted)
            {
                return;
            }

            if (mag.IsReloading || mag.ammoCount <= 0)
            {
                return;
            }

            if (pawn.stances?.curStance is Stance_Busy)
            {
                return;
            }

            int ticksNow = Find.TickManager.TicksGame;
            if (ticksNow % AntiAirScanInterval != 0)
            {
                return;
            }

            Projectile target = FindNearestEnemyProjectile(
                pawn, out IntVec3 targetCell, out float interceptTicks);
            if (target == null || !targetCell.IsValid)
            {
                return;
            }

            if (ticksNow % AntiAirFireInterval != 0)
            {
                return;
            }

            Verb verb = pawn.equipment?.Primary?.TryGetComp<CompEquippable>()?
                .PrimaryVerb;
            if (verb is Verb_TWLK_Autocannon v &&
                v.Available() &&
                !v.IsMeleeAttack)
            {
                // 锁弹体 Thing，开火瞬间再算 lead；格子只做 fallback。
                LocalTargetInfo aim = target != null && !target.Destroyed
                    ? new LocalTargetInfo(target)
                    : new LocalTargetInfo(targetCell);
                // surpriseAttack=false, canHitNonTargetPawns=false, preventFriendlyFire=true
                bool started = false;
                v.BeginAntiAirAuthorization();
                try
                {
                    started = v.TryStartCastOn(aim, false, false, true);
                    if (!started)
                    {
                        // 弹体目标被原版拒绝时，用 lead 格再试一次（仍带防空 LOS 绕过）。
                        if (targetCell.IsValid)
                        {
                            started = v.TryStartCastOn(
                                new LocalTargetInfo(targetCell), false, false, true);
                        }
                    }
                }
                finally
                {
                    // 授权随施法姿态存续：姿态以任何方式结束后旁路自动失效。
                    v.EndAntiAirAuthorization(pawn, started);
                }
            }
        }

        public static IntVec3 ComputeLeadCell(
            Pawn pawn,
            Projectile threat,
            float maxRange,
            out float interceptTicks)
        {
            interceptTicks = 0f;
            if (pawn?.Map == null || threat == null || threat.Destroyed)
            {
                return IntVec3.Invalid;
            }

            UpdateTrack(threat, Find.TickManager.TicksGame);
            Vector3 shooterPos = pawn.DrawPos;
            shooterPos.y = 0f;
            Vector3 currentPos = threat.ExactPosition;
            currentPos.y = 0f;

            float hevtSpeed = GetHevtSpeedCellsPerTick(pawn) * LeadSpeedBias;
            float aimDelay = BaseAimDelayTicks;
            Verb verb = pawn.CurrentEffectiveVerb;
            if (verb != null)
            {
                // Lead must use the effective aim time, including the fitted magazine.
                aimDelay = Mathf.Max(aimDelay, verb.WarmupTime * 60f);
            }

            IntVec3 aimCell = currentPos.ToIntVec3();
            if (ProjTracks.TryGetValue(threat, out ProjTrack track) && track.hasVel)
            {
                // 先把威胁位置外推到“子弹出膛”时刻，再解拦截。
                Vector3 futurePos = currentPos + track.velCellsPerTick * aimDelay;
                futurePos.y = 0f;
                if (TrySolveInterceptTime(
                        shooterPos,
                        futurePos,
                        track.velCellsPerTick,
                        hevtSpeed,
                        out interceptTicks))
                {
                    // 总提前 = 预热外推 + 飞行时间
                    Vector3 lead = currentPos +
                        track.velCellsPerTick * (aimDelay + interceptTicks);
                    lead.y = 0f;
                    if (IsValidLeadPoint(pawn.Map, shooterPos, currentPos, lead, maxRange))
                    {
                        aimCell = lead.ToIntVec3();
                    }
                    else
                    {
                        // 激进回退：沿速度方向推一段固定提前，而不是退回当前格。
                        float fallbackTicks = Mathf.Clamp(
                            (currentPos - shooterPos).magnitude / Mathf.Max(0.2f, hevtSpeed),
                            8f,
                            90f);
                        Vector3 fallback = currentPos + track.velCellsPerTick * fallbackTicks;
                        fallback.y = 0f;
                        if (IsValidLeadPoint(
                                pawn.Map, shooterPos, currentPos, fallback, maxRange))
                        {
                            aimCell = fallback.ToIntVec3();
                            interceptTicks = fallbackTicks;
                        }
                    }
                }
                else
                {
                    float fallbackTicks = Mathf.Clamp(
                        (currentPos - shooterPos).magnitude / Mathf.Max(0.2f, hevtSpeed),
                        8f,
                        90f);
                    Vector3 fallback = currentPos + track.velCellsPerTick * fallbackTicks;
                    fallback.y = 0f;
                    if (IsValidLeadPoint(pawn.Map, shooterPos, currentPos, fallback, maxRange))
                    {
                        aimCell = fallback.ToIntVec3();
                        interceptTicks = fallbackTicks;
                    }
                }
            }

            return aimCell.InBounds(pawn.Map) ? aimCell : IntVec3.Invalid;
        }

        private static ThingDef hevtBulletDef;
        private static bool hevtBulletDefResolved;

        private static float GetHevtSpeedCellsPerTick(Pawn pawn)
        {
            // RimWorld：def.projectile.speed 约等于 100 * 格/Tick。
            // 本方法在防空索敌里按弹体逐个调用，def 只查一次。
            if (!hevtBulletDefResolved)
            {
                hevtBulletDef = DefDatabase<ThingDef>.GetNamedSilentFail("TWLK_Bullet_30mm_HEVT");
                hevtBulletDefResolved = true;
            }

            float speed = hevtBulletDef?.projectile?.speed ?? 170f;
            Verb verb = pawn?.CurrentEffectiveVerb;
            if (verb is Verb_TWLK_Autocannon av && av.Projectile?.projectile != null)
            {
                speed = av.Projectile.projectile.speed;
            }

            Comp_TWLK_Autocannon cannon = pawn?.equipment?.Primary?
                .TryGetComp<Comp_TWLK_Autocannon>();
            speed *= TWLK_AutocannonAttachmentUtility.ProjectileSpeedFactor(cannon);
            speed *= TWLK_WeaponEffects.Evaluate(cannon?.parent, verb).ProjectileSpeed;
            return Mathf.Max(0.2f, speed / 100f);
        }

        private static bool TrySolveInterceptTime(
            Vector3 shooterPos,
            Vector3 targetPos,
            Vector3 targetVelCellsPerTick,
            float projectileSpeedCellsPerTick,
            out float interceptTicks)
        {
            interceptTicks = 0f;
            Vector3 p = targetPos - shooterPos;
            p.y = 0f;
            Vector3 v = targetVelCellsPerTick;
            v.y = 0f;
            float s = projectileSpeedCellsPerTick;
            float sSq = s * s;

            // |P + V t| = s t  →  (V·V - s²)t² + 2(P·V)t + P·P = 0
            float a = v.sqrMagnitude - sSq;
            float b = 2f * Vector3.Dot(p, v);
            float c = p.sqrMagnitude;

            float bestT = -1f;
            if (Mathf.Abs(a) < 1e-5f)
            {
                if (Mathf.Abs(b) < 1e-5f)
                {
                    return false;
                }

                float tLinear = -c / b;
                if (tLinear > 0f && tLinear <= MaxInterceptTicks)
                {
                    bestT = tLinear;
                }
            }
            else
            {
                float disc = b * b - 4f * a * c;
                if (disc < 0f)
                {
                    return false;
                }

                float sqrtDisc = Mathf.Sqrt(disc);
                float t1 = (-b + sqrtDisc) / (2f * a);
                float t2 = (-b - sqrtDisc) / (2f * a);
                if (t1 > 0.05f && t1 <= MaxInterceptTicks)
                {
                    bestT = t1;
                }

                if (t2 > 0.05f && t2 <= MaxInterceptTicks && (bestT < 0f || t2 < bestT))
                {
                    bestT = t2;
                }
            }

            if (bestT < 0f)
            {
                return false;
            }

            interceptTicks = bestT;
            return true;
        }

        private static bool IsValidLeadPoint(
            Map map,
            Vector3 shooterPos,
            Vector3 currentTargetPos,
            Vector3 leadPos,
            float maxRange)
        {
            IntVec3 leadCell = leadPos.ToIntVec3();
            if (!leadCell.InBounds(map))
            {
                return false;
            }

            Vector3 toLead = leadPos - shooterPos;
            toLead.y = 0f;
            float leadDist = toLead.magnitude;
            if (leadDist < 0.5f || leadDist > maxRange + 2f)
            {
                return false;
            }

            Vector3 toCurrent = currentTargetPos - shooterPos;
            toCurrent.y = 0f;
            if (toCurrent.sqrMagnitude < 0.01f)
            {
                return true;
            }

            float forwardDot = Vector3.Dot(toLead.normalized, toCurrent.normalized);
            return forwardDot >= MinLeadForwardDot;
        }

        private static void UpdateTrack(Projectile other, int ticksNow)
        {
            Vector3 currentPos = other.ExactPosition;
            currentPos.y = 0f;
            ProjTrack track;
            bool hasTrack = ProjTracks.TryGetValue(other, out track);
            if (!hasTrack)
            {
                track = ProjTracks.GetValue(other, CreateProjTrack);
                track.lastPos = currentPos;
                track.lastTick = ticksNow;
                return;
            }

            int dt = ticksNow - track.lastTick;
            if (dt <= 0)
            {
                return;
            }

            Vector3 sampleVel = (currentPos - track.lastPos) / dt;
            sampleVel.y = 0f;
            if (track.hasVel)
            {
                // 更快跟上真实速度，减少“保守滞后”。
                track.velCellsPerTick = Vector3.Lerp(
                    track.velCellsPerTick, sampleVel, 0.72f);
            }
            else
            {
                track.velCellsPerTick = sampleVel;
                track.hasVel = sampleVel.sqrMagnitude > 1e-6f;
            }

            track.lastPos = currentPos;
            track.lastTick = ticksNow;
        }

        private static Projectile FindNearestEnemyProjectile(
            Pawn pawn, out IntVec3 targetCell, out float interceptTicks)
        {
            targetCell = IntVec3.Invalid;
            interceptTicks = 0f;
            if (pawn.Map == null)
            {
                return null;
            }

            int ticksNow = Find.TickManager?.TicksGame ?? 0;

            // 防空索敌专用双倍射程；EffectiveRange 本身保持对地值。
            float groundRange = pawn.CurrentEffectiveVerb?.EffectiveRange ?? 80f;
            float maxRange = groundRange * Verb_TWLK_Autocannon.HevtAntiAirRangeFactor;
            float maxRangeSq = maxRange * maxRange;
            Vector3 shooterPos = pawn.DrawPos;
            shooterPos.y = 0f;

            Projectile best = null;
            IntVec3 bestTarget = IntVec3.Invalid;
            float bestScore = float.MaxValue;
            float bestIntercept = 0f;

            List<Thing> projectiles = pawn.Map.listerThings.ThingsInGroup(
                ThingRequestGroup.Projectile);
            for (int i = 0; i < projectiles.Count; i++)
            {
                Projectile other = projectiles[i] as Projectile;
                if (other == null || other.Destroyed)
                {
                    continue;
                }

                if (!TWLK_AntiAirUtility.IsHostileProjectileTo(other, pawn))
                {
                    continue;
                }

                if (!TWLK_AntiAirUtility.IsHeavyProjectile(other))
                {
                    continue;
                }

                Vector3 currentPos = other.ExactPosition;
                currentPos.y = 0f;
                Vector3 delta = currentPos - shooterPos;
                delta.y = 0f;
                float sqrDist = delta.sqrMagnitude;
                if (sqrDist > maxRangeSq || sqrDist < 0.25f)
                {
                    continue;
                }

                UpdateTrack(other, ticksNow);
                IntVec3 aimCell = ComputeLeadCell(pawn, other, maxRange, out float tInt);
                if (!aimCell.IsValid)
                {
                    continue;
                }

                // 优先打更近、更早相遇的威胁。
                float score = Mathf.Sqrt(sqrDist) + tInt * 0.35f;
                if (score < bestScore)
                {
                    bestScore = score;
                    best = other;
                    bestTarget = aimCell;
                    bestIntercept = tInt;
                }
            }

            targetCell = bestTarget;
            interceptTicks = bestIntercept;
            return best;
        }
    }

    /// <summary>
    /// 原版自动索敌通常按目标威胁评分。近战优先改为全射程内最近的有效目标；
    /// 威胁优先保留原版评分，但会在近战目标进入预警范围时切换到更近的目标自保。
    /// 仅影响 AI 自动索敌，不改写玩家手动指定的射击目标。
    /// </summary>
    [HarmonyPatch(typeof(AttackTargetFinder), nameof(AttackTargetFinder.BestAttackTarget))]
    public static class TWLK_Patch_ModularWeapon_CloseTargetPriority
    {
        // 10 格约为近战威胁的预警距离，避免敌人已经冲到面前才开始转火。
        private const float EmergencyTargetRange = 10f;
        private const float NearestSearchPrecision = 0.5f;
        private const int NearestTargetCacheTicks = 30;

        [ThreadStatic]
        private static bool selectingCloseTarget;

        private sealed class CachedTarget
        {
            public IAttackTarget target;
            public int expiresAtTick;
            // 仅 EmergencyTargetCache 使用：记录结果对应的查询半径，
            // 查询形态变化（如换更短射程的 verb）时作废重算。
            public float queryMaxDist = -1f;
        }

        // 弱键缓存：键是 Pawn，键被回收后条目连同它持有的 target 引用一起释放。
        // 原来用 Dictionary<Pawn, CachedTarget> 时，条目只在“搜索没找到目标”时才被移除，
        // 于是死亡/销毁/离场的小人会永久占住一条（值里的 IAttackTarget 还会连带钉住
        // 被瞄准的 Pawn/Thing）。存活小人的行为不变：条目仍在，30 tick 过期语义不变。
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Pawn, CachedTarget>
            NearestTargetCache =
            new System.Runtime.CompilerServices.ConditionalWeakTable<Pawn, CachedTarget>();
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Pawn, CachedTarget>.CreateValueCallback
            CreateCachedTarget = _ => new CachedTarget();
        // 威胁优先路径（默认档）此前没有缓存：每次原版索敌 postfix 都会跑一次
        // 10 格内最近目标二分（≈4-5 次原版全目标扫描，含 LOS），征召小人每 30 tick
        // 的自动索敌、打猎扫描都被放大同样的倍数。与"最近目标"路径同款：
        // 按 pawn 缓存 30 tick，查询形态（emergencyMaxDist）变化时重算并覆盖。
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Pawn, CachedTarget>
            EmergencyTargetCache =
            new System.Runtime.CompilerServices.ConditionalWeakTable<Pawn, CachedTarget>();
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Pawn, CachedTarget>.CreateValueCallback
            CreateEmergencyTarget = _ => new CachedTarget();

        public static void Postfix(
            IAttackTargetSearcher searcher,
            TargetScanFlags flags,
            Predicate<Thing> validator,
            float minDist,
            float maxDist,
            IntVec3 locus,
            float maxTravelRadiusFromLocus,
            bool canBashDoors,
            bool canTakeTargetsCloserThanEffectiveMinRange,
            bool canBashFences,
            bool onlyRanged,
            ref IAttackTarget __result)
        {
            if (selectingCloseTarget ||
                !UsesModularTargetPriority(searcher, out ITWLK_TargetPriorityWeapon weapon))
            {
                return;
            }

            ApplyTargetPriority(
                weapon.PrioritizeThreat, searcher, flags, validator, minDist, maxDist, locus,
                maxTravelRadiusFromLocus, canBashDoors,
                canTakeTargetsCloserThanEffectiveMinRange, canBashFences, onlyRanged,
                ref __result);
        }

        public static void ApplyTargetPriority(
            bool prioritizeThreat,
            IAttackTargetSearcher searcher,
            TargetScanFlags flags,
            Predicate<Thing> validator,
            float minDist,
            float maxDist,
            IntVec3 locus,
            float maxTravelRadiusFromLocus,
            bool canBashDoors,
            bool canTakeTargetsCloserThanEffectiveMinRange,
            bool canBashFences,
            bool onlyRanged,
            ref IAttackTarget result)
        {
            if (selectingCloseTarget)
            {
                return;
            }

            selectingCloseTarget = true;
            try
            {
                if (!prioritizeThreat)
                {
                    IAttackTarget nearestTarget = CachedNearestTarget(
                        searcher, flags, validator, minDist, maxDist, locus,
                        maxTravelRadiusFromLocus, canBashDoors,
                        canTakeTargetsCloserThanEffectiveMinRange, canBashFences, onlyRanged);
                    if (nearestTarget != null)
                    {
                        result = nearestTarget;
                    }
                }
                else
                {
                    float emergencyMaxDist = maxDist > 0f
                        ? Mathf.Min(maxDist, EmergencyTargetRange)
                        : EmergencyTargetRange;
                    IAttackTarget emergencyTarget = CachedEmergencyTarget(
                        searcher, flags, validator, minDist, emergencyMaxDist, locus,
                        maxTravelRadiusFromLocus, canBashDoors,
                        canTakeTargetsCloserThanEffectiveMinRange, canBashFences, onlyRanged);
                    float emergencyDistance = TargetDistance(searcher, emergencyTarget);
                    float selectedDistance = TargetDistance(searcher, result);
                    if (emergencyTarget != null &&
                        (result == null ||
                         selectedDistance > emergencyMaxDist ||
                         emergencyDistance + 1.5f < selectedDistance))
                    {
                        result = emergencyTarget;
                    }
                }
            }
            finally
            {
                selectingCloseTarget = false;
            }
        }

        private static IAttackTarget CachedNearestTarget(
            IAttackTargetSearcher searcher,
            TargetScanFlags flags,
            Predicate<Thing> validator,
            float minDist,
            float maxDist,
            IntVec3 locus,
            float maxTravelRadiusFromLocus,
            bool canBashDoors,
            bool canTakeTargetsCloserThanEffectiveMinRange,
            bool canBashFences,
            bool onlyRanged)
        {
            Pawn pawn = searcher as Pawn;
            int ticksGame = Find.TickManager?.TicksGame ?? 0;
            if (pawn != null &&
                NearestTargetCache.TryGetValue(pawn, out CachedTarget cached) &&
                cached.expiresAtTick > ticksGame &&
                IsUsableCachedTarget(cached.target, pawn, validator, minDist, maxDist))
            {
                return cached.target;
            }

            IAttackTarget nearest = FindNearestTarget(
                searcher, flags, validator, minDist, maxDist, locus,
                maxTravelRadiusFromLocus, canBashDoors,
                canTakeTargetsCloserThanEffectiveMinRange, canBashFences, onlyRanged);
            if (pawn != null)
            {
                if (nearest == null)
                {
                    NearestTargetCache.Remove(pawn);
                }
                else
                {
                    CachedTarget entry = NearestTargetCache.GetValue(pawn, CreateCachedTarget);
                    entry.target = nearest;
                    entry.expiresAtTick = ticksGame + NearestTargetCacheTicks;
                }
            }

            return nearest;
        }

        // 与 CachedNearestTarget 同构：命中条件是 30 tick 内且目标仍通过
        // IsUsableCachedTarget（存活、派系、validator、距离窗口）。
        private static IAttackTarget CachedEmergencyTarget(
            IAttackTargetSearcher searcher,
            TargetScanFlags flags,
            Predicate<Thing> validator,
            float minDist,
            float emergencyMaxDist,
            IntVec3 locus,
            float maxTravelRadiusFromLocus,
            bool canBashDoors,
            bool canTakeTargetsCloserThanEffectiveMinRange,
            bool canBashFences,
            bool onlyRanged)
        {
            Pawn pawn = searcher as Pawn;
            int ticksGame = Find.TickManager?.TicksGame ?? 0;
            if (pawn != null &&
                EmergencyTargetCache.TryGetValue(pawn, out CachedTarget cached) &&
                cached.expiresAtTick > ticksGame &&
                cached.queryMaxDist == emergencyMaxDist &&
                IsUsableCachedTarget(cached.target, pawn, validator, minDist, emergencyMaxDist))
            {
                return cached.target;
            }

            IAttackTarget nearest = FindNearestTarget(
                searcher, flags, validator, minDist, emergencyMaxDist, locus,
                maxTravelRadiusFromLocus, canBashDoors,
                canTakeTargetsCloserThanEffectiveMinRange, canBashFences, onlyRanged);
            if (pawn != null)
            {
                if (nearest == null)
                {
                    // 与 CachedNearestTarget 同语义：空结果不缓存，下次调用继续扫
                    // （候选为空的原版扫描本身很便宜，且新敌人进场要能立即被感知）。
                    EmergencyTargetCache.Remove(pawn);
                }
                else
                {
                    CachedTarget entry = EmergencyTargetCache.GetValue(pawn, CreateEmergencyTarget);
                    entry.target = nearest;
                    entry.expiresAtTick = ticksGame + NearestTargetCacheTicks;
                    entry.queryMaxDist = emergencyMaxDist;
                }
            }

            return nearest;
        }

        private static bool IsUsableCachedTarget(
            IAttackTarget target,
            Pawn searcher,
            Predicate<Thing> validator,
            float minDist,
            float maxDist)
        {
            Thing thing = target?.Thing;
            if (thing == null || thing.Destroyed || !thing.Spawned ||
                thing.Map != searcher.Map || target.ThreatDisabled(searcher))
            {
                return false;
            }

            if (validator != null && !validator(thing))
            {
                return false;
            }

            float distance = searcher.Position.DistanceTo(thing.Position);
            return distance >= minDist && (maxDist <= 0f || distance <= maxDist);
        }

        private static IAttackTarget FindNearestTarget(
            IAttackTargetSearcher searcher,
            TargetScanFlags flags,
            Predicate<Thing> validator,
            float minDist,
            float maxDist,
            IntVec3 locus,
            float maxTravelRadiusFromLocus,
            bool canBashDoors,
            bool canTakeTargetsCloserThanEffectiveMinRange,
            bool canBashFences,
            bool onlyRanged)
        {
            float upperBound = maxDist > 0f
                ? maxDist
                : Mathf.Max(minDist, searcher.CurrentEffectiveVerb?.EffectiveRange ?? 0f);
            if (upperBound <= 0f || upperBound < minDist)
            {
                return null;
            }

            IAttackTarget best = FindBestTargetWithin(
                searcher, flags, validator, minDist, upperBound, locus,
                maxTravelRadiusFromLocus, canBashDoors,
                canTakeTargetsCloserThanEffectiveMinRange, canBashFences, onlyRanged);
            if (best == null)
            {
                return null;
            }

            // Repeatedly halve the valid radius. The last successful result is the nearest
            // target the original finder considers attackable, so all vanilla validity checks remain intact.
            float low = minDist;
            float high = upperBound;
            while (high - low > NearestSearchPrecision)
            {
                float middle = (low + high) * 0.5f;
                IAttackTarget closer = FindBestTargetWithin(
                    searcher, flags, validator, minDist, middle, locus,
                    maxTravelRadiusFromLocus, canBashDoors,
                    canTakeTargetsCloserThanEffectiveMinRange, canBashFences, onlyRanged);
                if (closer == null)
                {
                    low = middle;
                }
                else
                {
                    best = closer;
                    high = middle;
                }
            }

            return best;
        }

        private static IAttackTarget FindBestTargetWithin(
            IAttackTargetSearcher searcher,
            TargetScanFlags flags,
            Predicate<Thing> validator,
            float minDist,
            float maxDist,
            IntVec3 locus,
            float maxTravelRadiusFromLocus,
            bool canBashDoors,
            bool canTakeTargetsCloserThanEffectiveMinRange,
            bool canBashFences,
            bool onlyRanged)
        {
            if (maxDist < minDist)
            {
                return null;
            }

            return AttackTargetFinder.BestAttackTarget(
                searcher, flags, validator, minDist, maxDist, locus,
                maxTravelRadiusFromLocus, canBashDoors,
                canTakeTargetsCloserThanEffectiveMinRange, canBashFences, onlyRanged);
        }

        private static float TargetDistance(
            IAttackTargetSearcher searcher,
            IAttackTarget target)
        {
            Pawn pawn = searcher as Pawn;
            Thing thing = target?.Thing;
            return pawn != null && thing != null
                ? pawn.Position.DistanceTo(thing.Position)
                : float.MaxValue;
        }

        private static bool UsesModularTargetPriority(
            IAttackTargetSearcher searcher,
            out ITWLK_TargetPriorityWeapon weapon)
        {
            weapon = null;
            Pawn pawn = searcher as Pawn;
            ThingWithComps primary = pawn?.equipment?.Primary;
            weapon = TWLK_ModularWeaponUtility
                .InterfaceFor<ITWLK_TargetPriorityWeapon>(primary);
            return weapon != null && weapon.UsesTargetPriority(searcher.CurrentEffectiveVerb);
        }
    }

    /// <summary>
    /// 原版非战斗动作会隐藏主武器；换弹时强制仍显示机炮。
    /// </summary>
    [HarmonyPatch(typeof(PawnRenderUtility), nameof(PawnRenderUtility.CarryWeaponOpenly))]
    public static class TWLK_Patch_Autocannon_CarryWhileReload
    {
        public static void Postfix(Pawn pawn, ref bool __result)
        {
            if (__result || pawn == null || pawn.Dead || pawn.equipment?.Primary == null)
            {
                return;
            }

            Comp_TWLK_Autocannon mag = pawn.equipment.Primary.TryGetComp<Comp_TWLK_Autocannon>();
            if (mag == null)
            {
                return;
            }

            if (mag.IsReloading ||
                pawn.CurJobDef == TWLK_JobDefOf.TWLK_ReloadAutocannon)
            {
                __result = true;
            }
        }
    }
}
