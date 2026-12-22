// Explicit common-size bridge v1.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace TWLK
{
    public enum TWLK_BattleRifleAttachmentSlot : byte
    {
        Barrel,
        Feed,
        Sight,
        Grip,
        Special,
        Muzzle,
        // Appended so previously stored ordinal IDs keep their meaning.
        Stock
    }

    public static class TWLK_BattleRifleAttachmentUtility
    {
        public const string DefaultBarrelDefName = "TWLK_RifleAttachment_DefaultBarrel";
        public const string LongBarrelDefName = "TWLK_RifleAttachment_LongBarrel";
        public const string UltraShortBarrelDefName = "TWLK_RifleAttachment_UltraShortBarrel";
        public const string SuppressorBarrelDefName = "TWLK_RifleAttachment_SuppressorBarrel";

        public const string Mag20DefName = "TWLK_RifleAttachment_Mag20";
        public const string Mag30DefName = "TWLK_RifleAttachment_Mag30";
        public const string Mag40DefName = "TWLK_RifleAttachment_Mag40";

        public const string HoloSightDefName = "TWLK_RifleAttachment_HoloSight";
        public const string PrecisionSightDefName = "TWLK_RifleAttachment_PrecisionSight";
        public const string PrismSightDefName = "TWLK_RifleAttachment_PrismSight";
        public const string FireControlSightDefName = "TWLK_RifleAttachment_FireControlSight";

        public const string VerticalGripDefName = "TWLK_RifleAttachment_VerticalGrip";
        public const string AngledGripDefName = "TWLK_RifleAttachment_AngledGrip";
        public const string AdvancedGripDefName = "TWLK_RifleAttachment_AdvancedGrip";

        public const string FireControlLaserDefName = "TWLK_RifleAttachment_FireControlLaser";
        public const string MultiLaserDefName = "TWLK_RifleAttachment_MultiLaser";

        // 旧常量保留兼容；解锁已改走 TWLK_ResearchUnlocks。
        public const string ResearchFactory = "TWLK_Research_BasicWeapons";
        public const string ResearchEntry = "TWLK_Research_BasicErgonomics";
        public const string ResearchAdvanced = "TWLK_Research_MilitaryWeapons";
        public const string ResearchTactical = "TWLK_Research_AdvancedWeapons";
        public const string ResearchCuttingEdge = "TWLK_Research_ExperimentalWeapons";

        public static readonly string[] BarrelOptions =
        {
            DefaultBarrelDefName,
            UltraShortBarrelDefName,
            LongBarrelDefName,
            SuppressorBarrelDefName
        };

        public static readonly string[] FeedOptions =
        {
            Mag20DefName,
            Mag30DefName,
            Mag40DefName
        };

        public static readonly string[] SightOptions =
        {
            null,
            HoloSightDefName,
            PrismSightDefName,
            PrecisionSightDefName,
            FireControlSightDefName
        };

        public static readonly string[] GripOptions =
        {
            null,
            VerticalGripDefName,
            AngledGripDefName,
            AdvancedGripDefName
        };

        public static readonly string[] SpecialOptions =
        {
            null,
            FireControlLaserDefName,
            MultiLaserDefName
        };

        public static bool IsResearchFinished(string researchDefName)
        {
            if (string.IsNullOrEmpty(researchDefName))
            {
                return true;
            }

            ResearchProjectDef research =
                DefDatabase<ResearchProjectDef>.GetNamedSilentFail(researchDefName);
            return research == null || research.IsFinished;
        }

        public static int AttachmentTier(string defName)
        {
            if (string.IsNullOrEmpty(defName))
            {
                return 0;
            }

            switch (defName)
            {
                case DefaultBarrelDefName:
                case Mag20DefName:
                    return 1;
                case UltraShortBarrelDefName:
                case HoloSightDefName:
                case VerticalGripDefName:
                    return 2;
                case LongBarrelDefName:
                case Mag30DefName:
                case PrecisionSightDefName:
                case PrismSightDefName:
                case AngledGripDefName:
                case FireControlLaserDefName:
                    return 3;
                case SuppressorBarrelDefName:
                case AdvancedGripDefName:
                case Mag40DefName:
                    return 4;
                // 火控瞄具为顶级瞄具
                case FireControlSightDefName:
                case MultiLaserDefName:
                    return 5;
                default:
                    return 5;
            }
        }

        public static string ResearchForTier(int tier)
        {
            switch (tier)
            {
                case 1:
                    return ResearchFactory;
                case 2:
                    return ResearchEntry;
                case 3:
                    return ResearchAdvanced;
                case 4:
                    return ResearchTactical;
                case 5:
                    return ResearchCuttingEdge;
                default:
                    return null;
            }
        }

        public static bool IsAttachmentUnlocked(string defName)
        {
            return TWLK_ResearchUnlocks.IsAttachmentUnlocked(defName);
        }

        public static string LockedReason(string defName)
        {
            return TWLK_ResearchUnlocks.LockedReason(defName);
        }

        public static string[] OptionsFor(TWLK_BattleRifleAttachmentSlot slot)
        {
            switch (slot)
            {
                case TWLK_BattleRifleAttachmentSlot.Feed:
                    return FeedOptions;
                case TWLK_BattleRifleAttachmentSlot.Sight:
                    return SightOptions;
                case TWLK_BattleRifleAttachmentSlot.Grip:
                    return GripOptions;
                case TWLK_BattleRifleAttachmentSlot.Special:
                    return SpecialOptions;
                case TWLK_BattleRifleAttachmentSlot.Stock:
                    return Array.Empty<string>();
                default:
                    return BarrelOptions;
            }
        }

        public static string SlotLabel(TWLK_BattleRifleAttachmentSlot slot)
        {
            return TWLK_Translation.Get("TWLK_AttachmentSlot_" + slot);
        }

        public static string AttachmentLabel(string defName)
        {
            if (string.IsNullOrEmpty(defName))
            {
                return TWLK_Translation.Get("TWLK_None");
            }

            return TWLK_Translation.Get("TWLK_AttachmentLabel_" + defName);
        }

        public static string AttachmentDescription(string defName)
        {
            return string.IsNullOrEmpty(defName)
                ? TWLK_Translation.Get("TWLK_AttachmentDescription_None")
                : TWLK_Translation.Get("TWLK_AttachmentDescription_" + defName);
        }

        public static int MagazineCapacity(string feedAttachment, int defaultCapacity)
        {
            switch (feedAttachment)
            {
                case Mag40DefName:
                    return 40;
                case Mag30DefName:
                    return 30;
                case Mag20DefName:
                    return 20;
                default:
                    return defaultCapacity;
            }
        }

        public static float ReloadTimeSeconds(string feedAttachment, float defaultSeconds)
        {
            switch (feedAttachment)
            {
                case Mag40DefName:
                    return 3.5f;
                case Mag30DefName:
                    return 2.8f;
                case Mag20DefName:
                    return 2.2f;
                default:
                    return defaultSeconds;
            }
        }

        public static float RangeOffset(Comp_TWLK_SingleShotFireModes rifle)
        {
            return TWLK_WeaponAttachmentProfiles.RangeOffset(
                rifle?.barrelAttachment, rifle?.specialAttachment, rifle?.muzzleAttachment);
        }

        public static float WarmupFactor(Comp_TWLK_SingleShotFireModes rifle)
        {
            return TWLK_WeaponAttachmentProfiles.WarmupFactor(
                rifle?.sightAttachment, rifle?.specialAttachment, rifle?.gripAttachment) *
                TWLK_WeaponAttachmentProfiles.FeedWarmupFactor(
                    rifle?.AttachmentProfile, rifle?.feedAttachment);
        }

        public static float CooldownFactor(Comp_TWLK_SingleShotFireModes rifle)
        {
            return TWLK_WeaponAttachmentProfiles.CooldownFactor(
                rifle?.AttachmentProfile, rifle?.barrelAttachment, rifle?.gripAttachment,
                rifle?.muzzleAttachment, rifle?.feedAttachment);
        }

        public static float AccuracyFactor(Comp_TWLK_SingleShotFireModes rifle)
        {
            return TWLK_WeaponAttachmentProfiles.AccuracyFactor(
                rifle?.barrelAttachment,
                rifle?.sightAttachment,
                rifle?.gripAttachment,
                rifle?.specialAttachment, rifle?.muzzleAttachment);
        }

        public static float ProjectileSpeedFactor(Comp_TWLK_SingleShotFireModes rifle)
        {
            return TWLK_WeaponAttachmentProfiles.ProjectileSpeedFactor(rifle?.barrelAttachment, rifle?.muzzleAttachment);
        }

        public static bool HasSuppressor(Comp_TWLK_SingleShotFireModes rifle)
        {
            return TWLK_WeaponAttachmentProfiles.HasSuppressor(rifle?.muzzleAttachment);
        }

        public static string NextOption(string[] options, string current)
        {
            if (options == null || options.Length == 0)
            {
                return current;
            }

            int index = Array.IndexOf(options, current);
            if (index < 0)
            {
                index = 0;
            }

            return options[(index + 1) % options.Length];
        }

        public static string[] UnlockedOptions(string[] allOptions)
        {
            if (allOptions == null || allOptions.Length == 0)
            {
                return Array.Empty<string>();
            }

            List<string> list = new List<string>(allOptions.Length);
            for (int i = 0; i < allOptions.Length; i++)
            {
                if (IsAttachmentUnlocked(allOptions[i]))
                {
                    list.Add(allOptions[i]);
                }
            }

            return list.ToArray();
        }

        public static bool ApplyLoadout(
            Comp_TWLK_SingleShotFireModes rifle,
            TWLK_BattleRifleLoadout loadout)
        {
            if (rifle == null || !rifle.AttachmentsEnabled || loadout == null)
            {
                return false;
            }

            if (!TWLK_ModificationValidation.IsValid(rifle.AttachmentProfile, loadout)) return false;
            TWLK_CommonAttachmentRemoval.Clean(rifle.AttachmentProfile, loadout);
            if (!IsAttachmentUnlocked(loadout.muzzle) || !TWLK_ResearchProgression.IsLoadoutPartAvailable(rifle.AttachmentProfile, loadout.barrel) ||
                !TWLK_ResearchProgression.IsLoadoutPartAvailable(rifle.AttachmentProfile, loadout.feed) ||
                !IsAttachmentUnlocked(loadout.sight) ||
                !IsAttachmentUnlocked(loadout.grip) ||
                !IsAttachmentUnlocked(loadout.stock) || !IsAttachmentUnlocked(loadout.railKnife) || !IsAttachmentUnlocked(loadout.special))
            {
                Messages.Message(
                    TWLK_Translation.Get("TWLK_Message_ModificationLocked"),
                    rifle.parent,
                    MessageTypeDefOf.RejectInput,
                    historical: false);
                return false;
            }

            rifle.specialAttachment = loadout.special;
            rifle.railKnifeAttachment = loadout.railKnife;
            rifle.SetAttachment(TWLK_BattleRifleAttachmentSlot.Stock, loadout.stock);
            rifle.SetAttachment(TWLK_BattleRifleAttachmentSlot.Barrel, loadout.barrel);
            rifle.SetAttachment(TWLK_BattleRifleAttachmentSlot.Feed, loadout.feed);
            rifle.SetAttachment(TWLK_BattleRifleAttachmentSlot.Sight, loadout.sight);
            rifle.SetAttachment(TWLK_BattleRifleAttachmentSlot.Grip, loadout.grip);
            rifle.SetAttachment(TWLK_BattleRifleAttachmentSlot.Special, loadout.special);
            rifle.SetAttachment(TWLK_BattleRifleAttachmentSlot.Muzzle, loadout.muzzle);
            Messages.Message(
                TWLK_Translation.Format(
                    "TWLK_Message_ModificationComplete",
                    TWLK_WeaponAttachmentProfiles.DisplayName(rifle.AttachmentProfile)),
                rifle.parent,
                MessageTypeDefOf.TaskCompletion,
                historical: false);
            return true;
        }

        public static int EncodeLoadout(string profile, TWLK_BattleRifleLoadout loadout)
        {
            if (loadout.stock != null) throw new InvalidOperationException("Use a modification request for stocks.");
            TWLK_ModificationValidation.RequireLegacy(profile, loadout.barrel, loadout.feed, loadout.sight, loadout.grip, loadout.special, loadout.muzzle);
            TWLK_CommonAttachmentRemoval.Clean(profile, loadout);
            profile = TWLK_WeaponAttachmentProfiles.Normalize(profile);
            string[] barrels = SafeOptions(profile, TWLK_BattleRifleAttachmentSlot.Barrel);
            string[] feeds = SafeOptions(profile, TWLK_BattleRifleAttachmentSlot.Feed);
            return TWLK_CommonParts.Encode(loadout,
                TWLK_CommonParts.WithDefault(barrels, TWLK_WeaponAttachmentProfiles.DefaultBarrel(profile)),
                TWLK_CommonParts.WithDefault(feeds, TWLK_WeaponAttachmentProfiles.DefaultFeed(profile)));
        }

        public static TWLK_BattleRifleLoadout DecodeLoadout(string profile, int encoded)
        {
            profile = TWLK_WeaponAttachmentProfiles.Normalize(profile);
            string[] barrels = SafeOptions(profile, TWLK_BattleRifleAttachmentSlot.Barrel);
            // Legacy integer slot zero used the old Standard art, now named Short.
            // Keep its saved appearance; new requests use explicit string IDs.
            if (profile == "A55") barrels = new[] { "TWLK_AuthorArt_A55_Standard" };
            if (profile == "VolunteerRookieRifle") barrels = new[] { "TWLK_VolunteerRookieRifle_Standard" };
            string[] feeds = SafeOptions(profile, TWLK_BattleRifleAttachmentSlot.Feed);
            if (TWLK_CommonParts.IsCurrentJob(encoded))
            {
                var current = TWLK_CommonParts.Decode(encoded,
                    TWLK_CommonParts.WithDefault(barrels, TWLK_WeaponAttachmentProfiles.DefaultBarrel(profile)),
                    TWLK_CommonParts.WithDefault(feeds, TWLK_WeaponAttachmentProfiles.DefaultFeed(profile)));
                TWLK_CommonAttachmentRemoval.Clean(profile, current);
                return current;
            }
            string[] sights = SafeOptions(profile, TWLK_BattleRifleAttachmentSlot.Sight);
            string[] grips = SafeOptions(profile, TWLK_BattleRifleAttachmentSlot.Grip);
            string[] specials = SafeOptions(profile, TWLK_BattleRifleAttachmentSlot.Special);
            int barrel = encoded % barrels.Length;
            encoded /= barrels.Length;
            int feed = encoded % feeds.Length;
            encoded /= feeds.Length;
            int sight = encoded % sights.Length;
            encoded /= sights.Length;
            int grip = encoded % grips.Length;
            encoded /= grips.Length;
            int special = encoded % specials.Length;
            string[] muzzles = TWLK_WeaponAttachmentProfiles.OptionsFor(profile, TWLK_BattleRifleAttachmentSlot.Muzzle);
            int muzzle = encoded / specials.Length;
            var loadout = new TWLK_BattleRifleLoadout
            {
                muzzle = muzzles[Mathf.Clamp(muzzle, 0, muzzles.Length - 1)],
                barrel = barrels[Mathf.Clamp(barrel, 0, barrels.Length - 1)],
                feed = feeds[Mathf.Clamp(feed, 0, feeds.Length - 1)],
                sight = TWLK_MilitiaPDW.CanonicalId(sights[Mathf.Clamp(sight, 0, sights.Length - 1)]),
                grip = TWLK_MilitiaPDW.CanonicalId(grips[Mathf.Clamp(grip, 0, grips.Length - 1)]),
                special = TWLK_MilitiaPDW.CanonicalId(specials[Mathf.Clamp(special, 0, specials.Length - 1)])
            };
            TWLK_CommonAttachmentRemoval.Clean(profile, loadout);
            return loadout;
        }

        public static int IndexOf(string[] options, string value)
        {
            int index = Array.IndexOf(options, value);
            return index >= 0 ? index : 0;
        }

        private static string[] SafeOptions(string profile, TWLK_BattleRifleAttachmentSlot slot)
        {
            string[] options = TWLK_MilitiaPDW.EncodingOptionsFor(profile, slot)
                ?? TWLK_WeaponAttachmentProfiles.LegacyOptionsFor(profile, slot);
            if (options == null || options.Length == 0)
            {
                return new string[] { null };
            }

            return options;
        }
    }

    public class TWLK_BattleRifleLoadout
    {
        public string barrel;
        public string feed;
        public string sight;
        public string grip;
        public string special;
        public string railKnife;
        public string muzzle;
        public string stock;
    }

    public class JobDriver_TWLK_InstallBattleRifleAttachment : JobDriver
    {
        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(job.targetA, job, 1, -1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
            this.FailOn(() =>
            {
                Comp_TWLK_SingleShotFireModes c = pawn.equipment?.Primary?
                    .TryGetComp<Comp_TWLK_SingleShotFireModes>();
                return c == null || !c.AttachmentsEnabled ||
                    (job.targetB.HasThing && pawn.equipment.Primary != job.targetB.Thing);
            });

            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.InteractionCell);

            Toil install = Toils_General.Wait(180);
            install.WithProgressBarToilDelay(TargetIndex.A);
            yield return install;

            yield return Toils_General.Do(() =>
            {
                Comp_TWLK_SingleShotFireModes rifle = pawn.equipment?.Primary?
                    .TryGetComp<Comp_TWLK_SingleShotFireModes>();
                if (rifle == null || !rifle.AttachmentsEnabled ||
                    (job.targetB.HasThing && rifle.parent != job.targetB.Thing))
                {
                    EndJobWith(JobCondition.Incompletable);
                    return;
                }

                if (!TWLK_AttachmentInstallState.TryRifleLoadout(job, rifle.AttachmentProfile, out var loadout) ||
                    !TWLK_ModificationValidation.IsValid(rifle.AttachmentProfile, loadout))
                {
                    EndJobWith(JobCondition.Incompletable);
                    return;
                }
                if (new[] { loadout.barrel, loadout.feed, loadout.sight, loadout.grip, loadout.special, loadout.muzzle, loadout.railKnife, loadout.stock }
                    .Any(id => !TWLK_ResearchProgression.IsLoadoutPartAvailable(rifle.AttachmentProfile, id)))
                {
                    EndJobWith(JobCondition.Incompletable);
                    return;
                }
                TWLK_AttachmentEconomy.Cost cost = TWLK_AttachmentEconomy.CostForRifleChange(
                    rifle.barrelAttachment,
                    rifle.feedAttachment,
                    rifle.sightAttachment,
                    rifle.gripAttachment,
                    rifle.specialAttachment,
                    loadout.barrel,
                    loadout.feed,
                    loadout.sight,
                    loadout.grip,
                    loadout.special, rifle.muzzleAttachment, loadout.muzzle, rifle.railKnifeAttachment, loadout.railKnife);
                TWLK_AttachmentEconomy.AccumulateSlotChange(ref cost, rifle.stockAttachment, loadout.stock);
                if (!TWLK_AttachmentEconomy.TryApplyWithMaterials(
                        pawn.Map, cost,
                        () => TWLK_BattleRifleAttachmentUtility.ApplyLoadout(rifle, loadout),
                        out string failReason))
                {
                    if (!string.IsNullOrEmpty(failReason))
                    {
                        Messages.Message(
                            TWLK_Translation.Format("TWLK_Message_ModificationFailed", failReason),
                            rifle.parent,
                            MessageTypeDefOf.RejectInput,
                            historical: false);
                    }

                    EndJobWith(JobCondition.Incompletable);
                    return;
                }

                TWLK_AttachmentInstallState.Apply(job, rifle.visualAdjustment);
            });
        }
    }

    public partial class Dialog_TWLK_BattleRifleModification : Window
    {
        private readonly Pawn pawn;
        private readonly Thing workbench;
        private readonly Comp_TWLK_SingleShotFireModes rifle;
        private readonly string profile;
        private readonly ThingDef weaponDef;
        private readonly CompProperties_TWLK_SingleShotFireModes rifleProps;
        private TWLK_WeaponStatSnapshot stockStats;
        private TWLK_WeaponStatSnapshot installedStats;
        private TWLK_WeaponStatSnapshot draftStats;
        private TWLK_LoadoutKey draftKey;
        private bool draftResolved;
        private Texture2D draftPreview;
        private bool previewResolved;
        private int previewDensity;
        private TWLK_AttachmentEconomy.Cost draftCost;
        private string costText;
        private bool hasChange, unlocked, hasMaterials;
        private float nextAvailabilityRefresh;
        private int presetCount;
        private readonly List<TWLK_BattleRifleAttachmentSlot> enabledSlots = new List<TWLK_BattleRifleAttachmentSlot>();
        private readonly Dictionary<TWLK_BattleRifleAttachmentSlot, string[]> slotOptions = new Dictionary<TWLK_BattleRifleAttachmentSlot, string[]>();
        private readonly HashSet<TWLK_BattleRifleAttachmentSlot> factorySlots = new HashSet<TWLK_BattleRifleAttachmentSlot>();
        private Func<string, string> attachmentLabel;
        private Func<string, string> attachmentDescription;
        private readonly TWLK_BattleRifleLoadout currentLoadout;
        private readonly TWLK_BattleRifleLoadout loadout;
        private string presetNameBuffer = string.Empty;
        private readonly TWLK_AttachmentBrowser attachmentBrowser = new TWLK_AttachmentBrowser();
        // 面板档位 0=全自动 1=半自动 2=压制，与武器枚举值一一对应。
        private int statMode;
        private bool compareInstalled = true;
        private float previewZoom = 1f;
        private Vector2 previewPan;
        private bool previewDragging;
        private Vector2 statsScrollPosition;
        private TWLK_BattleRifleAttachmentSlot selectedSlot;
        private bool laserSideRail;
        private readonly TWLK_AttachmentVisualAdjustment visualDraft;

        // 此前硬编码 1450×760，逻辑宽度不足 1450 的屏幕上窗口会超出可视范围。
        // 下限取四列压缩后的最小可用宽度与工作区最小高度，保证布局不塌。
        public override Vector2 InitialSize => TWLK_WeaponModificationUi.ResolveWindowSize();

        public Dialog_TWLK_BattleRifleModification(
            Pawn pawn,
            Thing workbench,
            Comp_TWLK_SingleShotFireModes rifle)
        {
            this.pawn = pawn;
            this.workbench = workbench;
            this.rifle = rifle;
            profile = rifle.AttachmentProfile;
            weaponDef = rifle.parent?.def;
            rifleProps = rifle.props as CompProperties_TWLK_SingleShotFireModes;
            stockStats = TWLK_ModStatsPreview.FromRifleLoadout(
                weaponDef,
                rifleProps,
                TWLK_ModStatsPreview.StockRifleLoadout(profile),
                rifle.CurrentFireMode);
            statMode = TWLK_ModStatsPreview.DefaultStatMode(stockStats, (int)rifle.CurrentFireMode);
            currentLoadout = new TWLK_BattleRifleLoadout
            {
                barrel = rifle.barrelAttachment,
                feed = rifle.feedAttachment,
                sight = rifle.sightAttachment,
                grip = rifle.gripAttachment,
                special = rifle.specialAttachment,
                railKnife = rifle.railKnifeAttachment,
                muzzle = rifle.muzzleAttachment,
                stock = rifle.stockAttachment
            };
            loadout = new TWLK_BattleRifleLoadout
            {
                barrel = rifle.barrelAttachment,
                feed = rifle.feedAttachment,
                sight = rifle.sightAttachment,
                grip = rifle.gripAttachment,
                special = rifle.specialAttachment,
                railKnife = rifle.railKnifeAttachment,
                muzzle = rifle.muzzleAttachment,
                stock = rifle.stockAttachment
            };
            laserSideRail = TWLK_CommonParts.IsSideLaser(loadout.special);
            visualDraft = rifle.visualAdjustment.Clone();
            selectedSlot = TWLK_BattleRifleAttachmentSlot.Barrel;
            foreach (TWLK_BattleRifleAttachmentSlot slot in new[]
            {
                TWLK_BattleRifleAttachmentSlot.Barrel, TWLK_BattleRifleAttachmentSlot.Muzzle, TWLK_BattleRifleAttachmentSlot.Feed, TWLK_BattleRifleAttachmentSlot.Sight,
                TWLK_BattleRifleAttachmentSlot.Grip, TWLK_BattleRifleAttachmentSlot.Special,
                TWLK_BattleRifleAttachmentSlot.Stock
            })
            {
                enabledSlots.Add(slot);
                if (slot == TWLK_BattleRifleAttachmentSlot.Muzzle || TWLK_WeaponAttachmentProfiles.SlotEnabled(profile, slot))
                    slotOptions[slot] = AllOptionsFor(slot);
                else
                {
                    // Presentation only: keep the installed factory identity,
                    // without adding a removable part to the real catalog.
                    factorySlots.Add(slot);
                    slotOptions[slot] = new[] { InstalledAttachment(slot) };
                }
            }
            attachmentLabel = option => factorySlots.Contains(selectedSlot)
                ? FactoryAttachmentLabel(selectedSlot)
                : TWLK_WeaponAttachmentProfiles.AttachmentLabel(profile, option);
            attachmentDescription = option => factorySlots.Contains(selectedSlot)
                ? TWLK_Translation.Get("TWLK_AttachmentFactory_Description_" + selectedSlot)
                : TWLK_WeaponAttachmentProfiles.AttachmentDescription(profile, option);
            forcePause = true;
            absorbInputAroundWindow = true;
            doCloseX = true;
        }

        public override void DoWindowContents(Rect inRect)
        {
            if (workbenchView == null) workbenchView = CreateWorkbench();
            workbenchView.Draw(inRect);
        }

        private void DrawTabs(Rect rect)
        {
            for (int i = 0; i < enabledSlots.Count; i++)
            {
                TWLK_BattleRifleAttachmentSlot slot = enabledSlots[i];
                string label = TWLK_BattleRifleAttachmentUtility.SlotLabel(slot);
                if (TWLK_WeaponModificationUi.Button(
                    TWLK_WeaponModificationUi.TabRect(rect, i, enabledSlots.Count),
                    label, selectedSlot == slot) && selectedSlot != slot)
                {
                    selectedSlot = slot;
                    attachmentBrowser.ResetScroll();
                }
            }
        }

        private string FactoryAttachmentLabel(TWLK_BattleRifleAttachmentSlot slot)
        {
            string key = "TWLK_AttachmentFactory_" + slot;
            return slot == TWLK_BattleRifleAttachmentSlot.Feed
                ? TWLK_Translation.Format(key, rifle.MagazineCapacity)
                : TWLK_Translation.Get(key);
        }



        private string InstalledAttachment(TWLK_BattleRifleAttachmentSlot slot)
        {
            switch (slot)
            {
                case TWLK_BattleRifleAttachmentSlot.Barrel: return currentLoadout.barrel;
                case TWLK_BattleRifleAttachmentSlot.Feed: return currentLoadout.feed;
                case TWLK_BattleRifleAttachmentSlot.Muzzle: return currentLoadout.muzzle;
                case TWLK_BattleRifleAttachmentSlot.Sight: return currentLoadout.sight;
                case TWLK_BattleRifleAttachmentSlot.Grip: return currentLoadout.grip;
                case TWLK_BattleRifleAttachmentSlot.Stock: return currentLoadout.stock;
                default: return TWLK_TacticalAttachments.ForRail(currentLoadout.special, currentLoadout.railKnife, laserSideRail);
            }
        }

        private void DrawOptions(Rect rect)
        {
            string[] options = factorySlots.Contains(selectedSlot) ? slotOptions[selectedSlot] : AllOptionsFor(selectedSlot);
            if (selectedSlot == TWLK_BattleRifleAttachmentSlot.Muzzle)
                options = TWLK_NewMuzzleParts.OptionsFor(profile, loadout.barrel, loadout.grip, loadout.special);
            if (selectedSlot == TWLK_BattleRifleAttachmentSlot.Special &&
                !factorySlots.Contains(selectedSlot))
            {
                Rect labelRect = new Rect(rect.x + 12f, rect.y + 8f, rect.width - 24f, 22f);
                TWLK_WeaponModificationUi.Label(labelRect,
                    TWLK_Translation.Get("TWLK_LaserMount_Label"), Color.white);
                float buttonY = labelRect.yMax + 3f;
                float buttonWidth = (rect.width - 30f) * 0.5f;
                if (TWLK_WeaponModificationUi.Button(new Rect(rect.x + 12f, buttonY, buttonWidth, 30f),
                    TWLK_Translation.Get("TWLK_LaserMount_Top"), !laserSideRail))
                    SetLaserRail(false);
                if (TWLK_WeaponModificationUi.Button(new Rect(rect.x + 18f + buttonWidth, buttonY, buttonWidth, 30f),
                    TWLK_Translation.Get("TWLK_LaserMount_Side"), laserSideRail))
                    SetLaserRail(true);
                rect.yMin = buttonY + 38f;
                options = TWLK_CommonParts.OptionsForRail(profile, loadout.barrel, laserSideRail);
            }
            attachmentBrowser.Draw(rect, SlotTitle(selectedSlot), options,
                SelectedAttachment(), InstalledAttachment(selectedSlot),
                attachmentLabel,
                attachmentDescription,
                option => factorySlots.Contains(selectedSlot) || TWLK_ResearchProgression.IsLoadoutPartAvailable(profile, option),
                TWLK_BattleRifleAttachmentUtility.LockedReason,
                SetSelectedAttachment,
                selectedSlot == TWLK_BattleRifleAttachmentSlot.Muzzle ? "Muzzle" : selectedSlot == TWLK_BattleRifleAttachmentSlot.Sight ? "Sight" : null,
                id => TWLK_AttachmentThumbnails.For(profile, id));
        }

        private void SetLaserRail(bool side)
        {
            if (laserSideRail == side) return;
            laserSideRail = side;
            // This button selects a browser, not a replacement attachment.
            loadout.muzzle = TWLK_NewMuzzleParts.Valid(profile, loadout.barrel, loadout.grip, loadout.special, loadout.muzzle);
            attachmentBrowser.ResetScroll();
        }

        private void RefreshDraft()
        {
            TWLK_LoadoutKey next = new TWLK_LoadoutKey(loadout.barrel, loadout.feed,
                loadout.sight, loadout.grip, loadout.special, (int)rifle.CurrentFireMode, loadout.muzzle,
                visualKey: null, railKnife: loadout.railKnife, stock: loadout.stock);
            if (!draftResolved || !draftKey.Matches(next) || (Time.realtimeSinceStartup >= nextAvailabilityRefresh && rifle.parent.AllComps.OfType<ITWLK_WeaponEffectProvider>().Any()))
            {
                draftKey = next;
                draftResolved = true;
                draftStats = TWLK_ModStatsPreview.FromRifleLoadout(weaponDef, rifleProps, loadout, rifle.CurrentFireMode,
                    TWLK_WeaponEffects.EvaluatePreview(rifle.parent, TWLK_ModificationRequest.ForRifle(profile, loadout), rifle.parent.GetComp<CompEquippable>()?.PrimaryVerb));
                installedStats = TWLK_ModStatsPreview.FromRifleLoadout(weaponDef, rifleProps, currentLoadout, rifle.CurrentFireMode,
                    TWLK_WeaponEffects.EvaluatePreview(rifle.parent, TWLK_ModificationRequest.ForRifle(profile, currentLoadout), rifle.parent.GetComp<CompEquippable>()?.PrimaryVerb));
                stockStats = TWLK_ModStatsPreview.FromRifleLoadout(weaponDef, rifleProps, TWLK_ModStatsPreview.StockRifleLoadout(profile), rifle.CurrentFireMode,
                    TWLK_WeaponEffects.EvaluatePreview(rifle.parent, TWLK_ModificationRequest.ForRifle(profile, TWLK_ModStatsPreview.StockRifleLoadout(profile)), rifle.parent.GetComp<CompEquippable>()?.PrimaryVerb));
                draftCost = TWLK_AttachmentEconomy.CostForRifleChange(
                    currentLoadout.barrel, currentLoadout.feed, currentLoadout.sight,
                    currentLoadout.grip, currentLoadout.special,
                    loadout.barrel, loadout.feed, loadout.sight, loadout.grip, loadout.special, currentLoadout.muzzle, loadout.muzzle, currentLoadout.railKnife, loadout.railKnife);
                TWLK_AttachmentEconomy.AccumulateSlotChange(ref draftCost, currentLoadout.stock, loadout.stock);
                costText = TWLK_AttachmentEconomy.FormatCost(draftCost);
                hasChange = !new TWLK_LoadoutKey(currentLoadout.barrel, currentLoadout.feed,
                    currentLoadout.sight, currentLoadout.grip, currentLoadout.special, (int)rifle.CurrentFireMode, currentLoadout.muzzle,
                    visualKey: null, railKnife: currentLoadout.railKnife, stock: currentLoadout.stock).Matches(next);
                previewResolved = false;
                draftPreview = null;
                nextAvailabilityRefresh = 0f;
            }
            if (Time.realtimeSinceStartup >= nextAvailabilityRefresh)
            {
                nextAvailabilityRefresh = Time.realtimeSinceStartup + 0.5f;
                unlocked = AttachmentsUnlocked();
                hasMaterials = pawn.Map != null &&
                    TWLK_AttachmentEconomy.HasMaterials(pawn.Map, draftCost, out _);
                presetCount = Current.Game?.GetComponent<TWLK_GameComponent>()?
                    .GetWeaponLoadoutPresets(TWLK_WeaponLoadoutPresetUtility.GroupForProfile(profile)).Count ?? 0;
            }
        }

        private bool AttachmentsUnlocked()
        {
            return TWLK_ResearchProgression.IsLoadoutPartAvailable(profile, loadout.barrel) &&
                TWLK_ResearchProgression.IsLoadoutPartAvailable(profile, loadout.feed) &&
                TWLK_BattleRifleAttachmentUtility.IsAttachmentUnlocked(loadout.sight) &&
                TWLK_BattleRifleAttachmentUtility.IsAttachmentUnlocked(loadout.grip) &&
                TWLK_BattleRifleAttachmentUtility.IsAttachmentUnlocked(loadout.special) &&
                TWLK_BattleRifleAttachmentUtility.IsAttachmentUnlocked(loadout.stock) &&
                TWLK_BattleRifleAttachmentUtility.IsAttachmentUnlocked(loadout.railKnife) &&
                TWLK_BattleRifleAttachmentUtility.IsAttachmentUnlocked(loadout.muzzle);
        }

        private void DrawPreview(Rect rect)
        {
            // Texture composition is only needed after a loadout change, on a repaint.
            int density = TWLK_WeaponModificationUi.PreviewDensity(profile, loadout.barrel, rect, previewZoom);
            if ((!previewResolved || draftPreview == null || previewDensity != density) && Event.current.type == EventType.Repaint)
            {
                draftPreview = TWLK_BattleRifleAttachmentGraphics.PreviewTextureForDisplay(profile, loadout, visualDraft, density);
                previewDensity = density;
                previewResolved = true;
            }
            TWLK_WeaponModificationUi.DrawPreviewFrame(rect, draftPreview, ref previewZoom,
                ref previewPan, ref previewDragging,
                weaponDef?.LabelCap ?? string.Empty);
        }

        private void SavePreset(string presetGroup)
        {
            if (presetNameBuffer.NullOrEmpty())
            {
                Messages.Message(
                    TWLK_Translation.Get("TWLK_Preset_EmptyName"),
                    MessageTypeDefOf.RejectInput,
                    historical: false);
                return;
            }

            Current.Game?.GetComponent<TWLK_GameComponent>()?.SaveWeaponLoadoutPresetWithStock(
                presetGroup,
                presetNameBuffer,
                loadout.barrel,
                loadout.feed,
                loadout.sight,
                loadout.grip,
                loadout.special, loadout.muzzle, visualDraft, loadout.railKnife, loadout.stock);
            Messages.Message(
                TWLK_Translation.Format("TWLK_Preset_Saved", presetNameBuffer.Trim()),
                MessageTypeDefOf.TaskCompletion,
                historical: false);
            presetNameBuffer = string.Empty;
            nextAvailabilityRefresh = 0f;
        }

        private void ApplyPreset(TWLK_WeaponLoadoutPreset preset)
        {
            if (preset == null)
            {
                return;
            }

            TWLK_WeaponLoadoutPresetUtility.ApplyToDraft(profile, preset, loadout);
            visualDraft.CopyFrom(preset.visualAdjustment);
            laserSideRail = TWLK_CommonParts.IsSideLaser(loadout.special);
            Messages.Message(
                TWLK_Translation.Format("TWLK_Preset_Loaded", preset.presetName),
                MessageTypeDefOf.TaskCompletion,
                historical: false);
        }

        private void DeletePreset(TWLK_WeaponLoadoutPreset preset)
        {
            nextAvailabilityRefresh = 0f;
            if (preset == null)
            {
                return;
            }

            Current.Game?.GetComponent<TWLK_GameComponent>()?.DeleteWeaponLoadoutPreset(
                TWLK_WeaponLoadoutPresetUtility.GroupForProfile(profile),
                preset.presetName);
        }

        private string[] AllOptionsFor(TWLK_BattleRifleAttachmentSlot slot)
        {
            return TWLK_WeaponAttachmentProfiles.OptionsFor(profile, slot, loadout.barrel);
        }

        private void SetSelectedAttachment(string attachment)
        {
            if (factorySlots.Contains(selectedSlot)) return;
            switch (selectedSlot)
            {
                case TWLK_BattleRifleAttachmentSlot.Feed:
                    loadout.feed = attachment;
                    break;
                case TWLK_BattleRifleAttachmentSlot.Sight:
                    loadout.sight = attachment;
                    break;
                case TWLK_BattleRifleAttachmentSlot.Grip:
                    loadout.grip = attachment;
                    break;
                case TWLK_BattleRifleAttachmentSlot.Muzzle:
                    loadout.muzzle = attachment;
                    break;
                case TWLK_BattleRifleAttachmentSlot.Stock:
                    loadout.stock = attachment;
                    break;
                case TWLK_BattleRifleAttachmentSlot.Special:
                    string oldTactical = loadout.special;
                    TWLK_TacticalAttachments.SelectForRail(ref loadout.special, ref loadout.railKnife, laserSideRail, attachment);
                    TWLK_TacticalAttachments.MigrateVisual(oldTactical, loadout.special, visualDraft);
                    break;
                default:
                    loadout.barrel = attachment;
                    break;
            }
            TWLK_ModificationValidation.NormalizeDraft(profile, loadout);
        }

        private string SelectedAttachment()
        {
            switch (selectedSlot)
            {
                case TWLK_BattleRifleAttachmentSlot.Feed:
                    return loadout.feed;
                case TWLK_BattleRifleAttachmentSlot.Sight:
                    return loadout.sight;
                case TWLK_BattleRifleAttachmentSlot.Grip:
                    return loadout.grip;
                case TWLK_BattleRifleAttachmentSlot.Muzzle:
                    return loadout.muzzle;
                case TWLK_BattleRifleAttachmentSlot.Stock:
                    return loadout.stock;
                case TWLK_BattleRifleAttachmentSlot.Special:
                    return TWLK_TacticalAttachments.ForRail(loadout.special, loadout.railKnife, laserSideRail);
                default:
                    return loadout.barrel;
            }
        }

        private static string SlotTitle(TWLK_BattleRifleAttachmentSlot slot)
        {
            return TWLK_Translation.Format(
                "TWLK_AttachmentSlot_Title",
                TWLK_BattleRifleAttachmentUtility.SlotLabel(slot));
        }
    }

    [DefOf]
    public static class TWLK_BattleRifleJobDefOf
    {
        public static JobDef TWLK_InstallBattleRifleAttachment;

        static TWLK_BattleRifleJobDefOf()
        {
            DefOfHelper.EnsureInitializedInCtor(typeof(TWLK_BattleRifleJobDefOf));
        }
    }

    [StaticConstructorOnStartup]
    public static class TWLK_BattleRifleAttachmentGraphics
    {
        private static readonly TWLK_WorldTextureCache Textures = new TWLK_WorldTextureCache("rifle|");
        private static readonly TWLK_BudgetCache<string, TWLK_SourceImage> Sources =
            new TWLK_BudgetCache<string, TWLK_SourceImage>(512, 96L * 1024 * 1024, TWLK_BudgetCache<string, TWLK_SourceImage>.SourceBytes);
        private static readonly TWLK_WeakGraphicIndex Graphics = new TWLK_WeakGraphicIndex();
        private static readonly Dictionary<string, Texture2D> PreviewTextures =
            new Dictionary<string, Texture2D>();
        private static readonly LinkedList<string> PreviewTextureOrder =
            new LinkedList<string>();
        private static readonly Dictionary<string, LinkedListNode<string>>
            PreviewTextureNodes =
            new Dictionary<string, LinkedListNode<string>>();
        private const int MaxPreviewTextures = 24;
        private const long MaxPreviewBytes = 96L * 1024 * 1024;
        private static long previewTextureBytes;
        private static readonly HashSet<string> MissingTextureKeys =
            new HashSet<string>();
        private static bool warnedMissingRoot;
        // 模组内容包每次纹理 cache miss 都做一次 LINQ 查找，缓存到静态字段。
        private static ModContentPack cachedModRoot;
        private static bool modRootResolved;

        public static Graphic GraphicFor(Comp_TWLK_SingleShotFireModes rifle)
        {
            if (rifle == null || !UnityData.IsInMainThread)
            {
                return null;
            }

            string profile = rifle.AttachmentProfile;
            if (!TWLK_WeaponAttachmentProfiles.IsKnownProfile(profile)) return null;
            bool drawingEquipment = TWLK_ModularWeaponGraphicContext.DrawingEquipment;
            var memo = TWLK_WeaponGraphicMemo.For(rifle, new TWLK_LoadoutKey(
                rifle.barrelAttachment, rifle.feedAttachment, rifle.sightAttachment,
                rifle.gripAttachment, rifle.specialAttachment, muzzle: rifle.muzzleAttachment, visualKey: rifle.visualAdjustment.Key, railKnife: rifle.railKnifeAttachment, stock: rifle.stockAttachment), profile);
            Graphic remembered = drawingEquipment ? memo.Equipped : memo.Ground;
            if (remembered != null) return remembered;
            string key = (drawingEquipment ? "equipped|" : "ground|") + KeyFor(
                profile,
                rifle.barrelAttachment,
                rifle.feedAttachment,
                rifle.sightAttachment,
                rifle.gripAttachment,
                rifle.specialAttachment, rifle.muzzleAttachment, rifle.railKnifeAttachment) + "|stock:" + rifle.stockAttachment + "|" + rifle.visualAdjustment.Key;
            if (Graphics.TryGetValue(key, out Graphic graphic))
            {
                if (drawingEquipment) memo.Equipped = graphic; else memo.Ground = graphic;
                return graphic;
            }

            Texture2D combined = CombinedTexture(rifle,
                profile,
                rifle.barrelAttachment,
                rifle.feedAttachment,
                rifle.sightAttachment,
                rifle.gripAttachment,
                rifle.specialAttachment, rifle.muzzleAttachment, rifle.visualAdjustment, railKnife: rifle.railKnifeAttachment);
            if (combined == null)
            {
                return null;
            }

            Vector2 drawSize = drawingEquipment
                ? rifle.parent?.def?.graphicData?.drawSize ?? Vector2.one
                : TWLK_ModularWeaponGraphicContext.GroundDrawSizeFor(rifle.parent?.def);
            if (!TWLK_AuthorRifleOverflow.HasLayout(combined))
                drawSize.x *= Mathf.Max(TWLK_MuzzleAttachments.WidthFactor(profile, rifle.muzzleAttachment),
                    Mathf.Max(TWLK_RailKnifeMounts.IsKnife(rifle.railKnifeAttachment) ? 2f : 1f,
                        TWLK_BarrelCanvas.WidthFactor(profile, rifle.barrelAttachment, rifle.muzzleAttachment)));
            graphic = TWLK_ResourceCaches.CreateGraphic(
                combined,
                ShaderDatabase.Cutout,
                drawSize,
                Color.white,
                Color.white);
            Graphics[key] = graphic;
            if (drawingEquipment) memo.Equipped = graphic; else memo.Ground = graphic;
            return graphic;
        }

        public static Texture2D PreviewTextureFor(
            string profile, TWLK_BattleRifleLoadout loadout, TWLK_AttachmentVisualAdjustment visual = null)
            => PreviewTextureFor(profile, loadout, visual, false);

        internal static Texture2D PreviewTextureFor(string profile, TWLK_BattleRifleLoadout loadout,
            TWLK_AttachmentVisualAdjustment visual, bool cropPreview)
            => PreviewTextureForCore(profile, loadout, visual, cropPreview, 0);

        internal static Texture2D PreviewTextureForDisplay(string profile, TWLK_BattleRifleLoadout loadout,
            TWLK_AttachmentVisualAdjustment visual, int density)
            => PreviewTextureForCore(profile, loadout, visual, true, Mathf.Clamp(density, 1, 4));

        internal static Texture2D PreviewTextureForCanvasDisplay(string profile,TWLK_BattleRifleLoadout loadout,TWLK_AttachmentVisualAdjustment visual,int density)
            => PreviewTextureForCore(profile,loadout,visual,false,Mathf.Clamp(density,1,4));

        private static Texture2D PreviewTextureForCore(string profile, TWLK_BattleRifleLoadout loadout,
            TWLK_AttachmentVisualAdjustment visual, bool cropPreview, int density)
        {
            if (loadout == null || !UnityData.IsInMainThread)
            {
                return null;
            }

            profile = TWLK_WeaponAttachmentProfiles.Normalize(profile);
            if (!TWLK_WeaponAttachmentProfiles.IsKnownProfile(profile)) return null;
            int resolution = density > 0 ? density : TWLK_AttachmentResolution.Preview(profile, loadout.barrel);
            string key = KeyFor(
                profile,
                loadout.barrel,
                loadout.feed,
                loadout.sight,
                loadout.grip,
                loadout.special, loadout.muzzle, loadout.railKnife) + "|stock:" + loadout.stock + "|" + (visual?.Key ?? string.Empty) + (cropPreview ? "|crop" : "|canvas") + "|density:" + resolution;
            if (PreviewTextures.TryGetValue(key, out Texture2D cached) && cached != null)
            {
                TouchPreviewTexture(key);
                return cached;
            }

            // 预览独立缓存，合成时记录 Alpha 边界；不保留可读 CPU 副本。
            // 世界 Graphic 的组合纹理不再因为预览而保留 CPU 副本，
            // 也不会在预览缓存淘汰时被误 Destroy。
            using var resolutionScope = TWLK_AttachmentResolution.Enter(resolution);
            Texture2D preview = CreateAdjustedTexture(
                profile,
                loadout.barrel,
                loadout.feed,
                loadout.sight,
                loadout.grip,
                loadout.special,
                loadout.muzzle,
                cachePreviewBounds: true, visual: TWLK_StockMount.Render(visual, loadout.stock), railKnife: loadout.railKnife, cropPreview: cropPreview);
            if (preview != null)
            {
                PreviewTextures[key] = preview;
                previewTextureBytes += (long)preview.width * preview.height * 4;
                TouchPreviewTexture(key);
                TrimPreviewTextures();
            }

            return preview;
        }

        private static Texture2D CombinedTexture(
            Comp_TWLK_SingleShotFireModes rifle, string profile,
            string barrel, string feed, string sight, string grip, string special, string muzzle,
            TWLK_AttachmentVisualAdjustment visual = null,
            Action<Color32[], int, int> beforeUpload = null, string railKnife = null)
        {
            string key = "combined:" + KeyFor(profile, barrel, feed, sight, grip, special, muzzle, railKnife) + "|stock:" + rifle?.stockAttachment + "|" + (visual?.Key ?? string.Empty);
            if (Textures.TryGetValue(key, out Texture2D cached))
            {
                return cached;
            }

            Texture2D combined = CreateAdjustedTexture(
                profile,
                barrel,
                feed,
                sight,
                grip,
                special,
                muzzle,
                cachePreviewBounds: false, visual: TWLK_StockMount.Render(visual, rifle?.stockAttachment),
                beforeUpload: beforeUpload ?? (TWLK_WeaponUiIcons.EagerWorldIcons
                    ? (Action<Color32[], int, int>)((pixels, width, height) =>
                        TWLK_WeaponUiIcons.RegisterFromWorld(rifle, pixels, width, height))
                    : null), railKnife: railKnife);
            if (combined != null)
            {
                Textures[key] = combined;
            }

            return combined;
        }

        internal static Texture2D IconTextureFor(Comp_TWLK_SingleShotFireModes rifle)
        {
            return CreateAdjustedTexture(rifle.AttachmentProfile,
                rifle.barrelAttachment, rifle.feedAttachment, rifle.sightAttachment,
                rifle.gripAttachment, rifle.specialAttachment, rifle.muzzleAttachment, false, forIcon: true, visual: TWLK_StockMount.Render(rifle.visualAdjustment, rifle.stockAttachment), railKnife: rifle.railKnifeAttachment);
        }

        // 预热用：按 profile 出厂配置合成并上传，进图后台完成，消除"首次拿到该枪"
        // 的合成+上传顿卡。2026-09-26 修正：出厂实例经 EnsureDefaultAttachments 会把
        // barrel/feed 填成 DefaultBarrel/DefaultFeed（仅 AK55 为 null），缓存键必须用
        // 同样的槽位值——原先传全 null，实例永远查不到，def 级预热等于白做。
        // 同一次合成顺带注册出厂图标（与实例 RifleKey 一致），消除选中后首个
        // verb 图标的独立全画布合成（实测 ~72ms）。
        internal static Texture2D StockTextureFor(string profile)
        {
            profile = TWLK_WeaponAttachmentProfiles.Normalize(profile);
            string barrel = TWLK_WeaponAttachmentProfiles.DefaultBarrel(profile);
            string feed = TWLK_WeaponAttachmentProfiles.DefaultFeed(profile);
            var visual = new TWLK_AttachmentVisualAdjustment();
            return CombinedTexture(null, profile, barrel, feed, null, null, null, null, visual,
                (pixels, width, height) => TWLK_WeaponUiIcons.RegisterStockRifleIcon(
                    profile, barrel, feed, visual, pixels, width, height));
        }

        internal static TWLK_AttachmentDragPreview CreateDragPreview(string profile, TWLK_BattleRifleLoadout loadout,
            TWLK_AdjustableAttachment slot, TWLK_AttachmentVisualAdjustment visual)
        {
            using var resolutionScope = TWLK_AttachmentResolution.Enter((TWLK_WorkbenchSurface.Capturing ? TWLK_WorkbenchSurface.CaptureDensity : TWLK_AttachmentResolution.Preview(profile, loadout.barrel)));
            return TWLK_AttachmentDragPreview.Build(profile, loadout.barrel, loadout.sight, loadout.grip,
                loadout.special, loadout.muzzle, slot, visual,
                () => CreateAdjustedTexture(profile, loadout.barrel, loadout.feed, loadout.sight, loadout.grip,
                    loadout.special, loadout.muzzle, true, visual: TWLK_StockMount.Render(visual, loadout.stock), railKnife: loadout.railKnife), railKnife:loadout.railKnife);
        }

        private static Texture2D CreateCombinedTexture(string profile,string barrel,string feed,string sight,string grip,string special,string muzzle,bool cachePreviewBounds,bool forIcon=false)
            => CreateAdjustedTexture(profile,barrel,feed,sight,grip,special,muzzle,cachePreviewBounds,forIcon,null);

        internal static bool TopAccessoriesOverlap(string profile,TWLK_BattleRifleLoadout loadout,TWLK_AttachmentVisualAdjustment visual)
        {
            if(loadout==null||!TWLK_CommonSights.IsNew(loadout.sight)||!TWLK_CommonParts.IsNew(loadout.special)||TWLK_CommonParts.IsSideLaser(loadout.special))return false;
            profile=TWLK_WeaponAttachmentProfiles.Normalize(profile);visual=visual??new TWLK_AttachmentVisualAdjustment();var core=TextureFor(profile,TWLK_WeaponAttachmentProfiles.CoreTextureFile(profile));if(core==null)return false;
            var railA=TWLK_AttachmentPixels.Rail(profile,TWLK_AdjustableAttachment.Sight,visual.EffectiveRail(profile,TWLK_AdjustableAttachment.Sight,loadout.barrel,loadout.special),loadout.barrel,loadout.special,core.height,visual.RailX(TWLK_AdjustableAttachment.Sight),visual.RailY(TWLK_AdjustableAttachment.Sight));
            var partA=TWLK_AttachmentPixels.Part(TextureFor(profile,TextureFileName(profile,loadout.sight),loadout.barrel),visual.EffectiveX(profile,TWLK_AdjustableAttachment.Sight,loadout.barrel,loadout.special)+TWLK_ExtensionRegistry.MountShiftX(profile,TWLK_AdjustableAttachment.Sight,loadout.barrel,false),visual.EffectiveY(profile,TWLK_AdjustableAttachment.Sight,loadout.barrel,loadout.special));
            int lx=visual.EffectiveX(profile,TWLK_AdjustableAttachment.Laser,loadout.barrel,loadout.special),ly=visual.EffectiveY(profile,TWLK_AdjustableAttachment.Laser,loadout.barrel,loadout.special);if(profile==TWLK_WeaponAttachmentProfiles.BattleRifle){if(loadout.barrel==TWLK_BattleRifleAttachmentUtility.UltraShortBarrelDefName)lx-=75;else if(loadout.barrel==TWLK_BattleRifleAttachmentUtility.LongBarrelDefName){lx+=60;ly--;}}
            var railB=TWLK_AttachmentPixels.Rail(profile,TWLK_AdjustableAttachment.Laser,visual.EffectiveRail(profile,TWLK_AdjustableAttachment.Laser,loadout.barrel,loadout.special),loadout.barrel,loadout.special,core.height,visual.RailX(TWLK_AdjustableAttachment.Laser)+(lx-visual.EffectiveX(profile,TWLK_AdjustableAttachment.Laser,loadout.barrel,loadout.special)),visual.RailY(TWLK_AdjustableAttachment.Laser));
            var partB=TWLK_AttachmentPixels.Part(TextureFor(profile,TextureFileName(profile,loadout.special),loadout.barrel),lx+TWLK_ExtensionRegistry.MountShiftX(profile,TWLK_AdjustableAttachment.Laser,loadout.barrel,false),ly);
            return TWLK_AttachmentPixels.Overlap(railA,partA,railB,partB,core.width,core.height);
        }

        internal static Texture2D CreateAdjustedTexture(
            string profile,
            string barrel,
            string feed,
            string sight,
            string grip,
            string special,
            string muzzle,
            bool cachePreviewBounds,
            bool forIcon = false,
            TWLK_AttachmentVisualAdjustment visual = null,
            Action<Color32[], int, int> beforeUpload = null, string railKnife = null, bool cropPreview = false)
        {
            if (!UnityData.IsInMainThread)
            {
                return null;
            }

            profile = TWLK_WeaponAttachmentProfiles.Normalize(profile);
            if (profile == "AK55" && string.IsNullOrEmpty(barrel)) barrel = "TWLK_AuthorArt_AK55_Standard";
            int resolution = TWLK_AttachmentResolution.Desired(profile, barrel);
            if (!cropPreview && TWLK_AttachmentResolution.Scale == 1 && resolution > 1)
                using (TWLK_AttachmentResolution.Enter(resolution))
                    return CreateAdjustedTexture(profile, barrel, feed, sight, grip, special, muzzle,
                        cachePreviewBounds, forIcon, visual, beforeUpload, railKnife, cropPreview);
            // A null state still means zero player offset; metadata auto-fit must
            // therefore run for ordinary world and icon renders as well.
            TWLK_TacticalAttachments.NormalizeLegacy(ref special, ref railKnife);
            string sideLaser = TWLK_TacticalAttachments.Secondary(special);
            special = TWLK_TacticalAttachments.Primary(special);
            visual = visual ?? new TWLK_AttachmentVisualAdjustment();
            int laserBaseX = visual.EffectiveX(profile,TWLK_AdjustableAttachment.Laser,barrel,special);
            int laserBaseY = visual.EffectiveY(profile,TWLK_AdjustableAttachment.Laser,barrel,special);
            if (profile == TWLK_WeaponAttachmentProfiles.BattleRifle && TWLK_CommonParts.IsNew(special) && !TWLK_CommonParts.IsSideLaser(special))
            {
                if (barrel == TWLK_BattleRifleAttachmentUtility.UltraShortBarrelDefName) laserBaseX -= 75;
                else if (barrel == TWLK_BattleRifleAttachmentUtility.LongBarrelDefName) { laserBaseX += 60; laserBaseY -= 1; }
            }
            bool militia = profile == TWLK_MilitiaPDW.Profile || TWLK_MilitiaRifles.For(profile) != null
                || TWLK_ExtremeRookieAttachments.For(profile) != null
                || TWLK_ExtremeServiceAttachments.For(profile) != null
                || TWLK_VolunteerAttachments.For(profile) != null
                || TWLK_FreedomAttachments.For(profile) != null
                || TWLK_ExtensionRegistry.WeaponProfile(profile)?.socketPartsBehindReceiver == true;
            // Optional optic core hides separated factory iron sights; removing the optic restores the factory core.
            var customProfile = TWLK_ExtensionRegistry.WeaponProfile(profile);
            bool replaceCore = customProfile == null && TWLK_ExtensionRegistry.HasBarrelCore(profile, barrel);
            TWLK_SourceImage core = replaceCore ? TWLK_ExtensionRegistry.BarrelCore(profile, barrel, !string.IsNullOrEmpty(sight))
                : TextureFor(profile, customProfile != null && !string.IsNullOrEmpty(sight) && !string.IsNullOrEmpty(customProfile.coreTexturePathWithSight)
                ? TWLK_ExtensionRegistry.ProfileToken + profile + "|optic" : TWLK_FactionMagazines.IsFactionProfile(profile) && !string.IsNullOrEmpty(sight)
                ? "receiver-optic" : TWLK_WeaponAttachmentProfiles.CoreTextureFile(profile), barrel);
            if (core == null)
            {
                return null;
            }

            var modular = TWLK_ModularArt.Resolve(profile, barrel, feed, visual, core);
            var authorOverflow = modular == null
                ? TWLK_AuthorRifleOverflow.Begin(profile, barrel, feed, muzzle, !string.IsNullOrEmpty(sight), core)
                : new TWLK_AuthorRifleOverflow.Assembly(profile, barrel, null, muzzle,
                    new TWLK_SourceImage { width = core.width, height = core.height }, null, null) { Modular = modular };

            using (var renderOrder = TWLK_AttachmentRenderOrder.Begin(profile,barrel,sight,grip,TWLK_TacticalAttachments.CombineForRender(special,sideLaser),muzzle,visual))
            {
            TWLK_AttachmentDragPreview.BeginCanvas(core.width, core.height);
            Color32[] original = TWLK_AttachmentPixels.Rent(core.width * core.height);
            Color32[] pixels = original;
            try
            {
            if (modular != null || militia || TWLK_AuthorWeaponArt.Target(profile))
            {
                if (modular != null) modular.Draw(pixels,core.width,core.height);
                else
                {
                // Socket parts behind the receiver; rail-mounted parts in front.
                CompositeAttachment(pixels, profile, feed, core.width, core.height, barrel: barrel);
                CompositeAttachment(pixels, profile, barrel, core.width, core.height, barrel: barrel, withoutIron: !string.IsNullOrEmpty(sight));
                TWLK_AttachmentPixels.Composite(pixels, core.width, core.height, core);
                }
                TWLK_MuzzleAttachments.RemoveNativeDevice(pixels, profile, barrel, muzzle, core.width, core.height);
                if(!string.IsNullOrEmpty(sight))TWLK_RailCompositor.Composite(pixels,core.width,core.height,profile,TWLK_AdjustableAttachment.Sight,visual?.EffectiveRail(profile,TWLK_AdjustableAttachment.Sight,barrel,special)??TWLK_AttachmentRailMetadata.Default(profile,TWLK_AdjustableAttachment.Sight,barrel,special),barrel,special,visual?.RailX(TWLK_AdjustableAttachment.Sight)??0,visual?.RailY(TWLK_AdjustableAttachment.Sight)??0);
                if(!string.IsNullOrEmpty(grip))TWLK_RailCompositor.Composite(pixels,core.width,core.height,profile,TWLK_AdjustableAttachment.Grip,visual?.EffectiveRail(profile,TWLK_AdjustableAttachment.Grip,barrel,special)??TWLK_AttachmentRailMetadata.Default(profile,TWLK_AdjustableAttachment.Grip,barrel,special),barrel,special,visual?.RailX(TWLK_AdjustableAttachment.Grip)??0,visual?.RailY(TWLK_AdjustableAttachment.Grip)??0);
                if(!string.IsNullOrEmpty(special))TWLK_RailCompositor.Composite(pixels,core.width,core.height,profile,TWLK_AdjustableAttachment.Laser,visual?.EffectiveRail(profile,TWLK_AdjustableAttachment.Laser,barrel,special)??TWLK_AttachmentRailMetadata.Default(profile,TWLK_AdjustableAttachment.Laser,barrel,special),barrel,special,visual?.RailX(TWLK_AdjustableAttachment.Laser)??0,visual?.RailY(TWLK_AdjustableAttachment.Laser)??0);
                CompositeFrontAttachment(pixels, profile, sight, core.width, core.height, visual?.EffectiveY(profile,TWLK_AdjustableAttachment.Sight,barrel,special)??0, visual?.EffectiveX(profile,TWLK_AdjustableAttachment.Sight,barrel,special)??0, barrel: barrel);
                CompositeFrontAttachment(pixels, profile, grip, core.width, core.height, visual?.EffectiveY(profile,TWLK_AdjustableAttachment.Grip,barrel,special)??0, visual?.EffectiveX(profile,TWLK_AdjustableAttachment.Grip,barrel,special)??0, barrel: barrel);
                if (!TWLK_RailKnifeMounts.IsKnife(special)) CompositeFrontAttachment(pixels, profile, special, core.width, core.height, visual?.EffectiveY(profile,TWLK_AdjustableAttachment.Laser,barrel,special)??0, visual?.EffectiveX(profile,TWLK_AdjustableAttachment.Laser,barrel,special)??0, barrel: barrel);
            }
            else
            {
            if (!TWLK_CommonParts.IsNew(grip)) CompositeAttachment(pixels, profile, grip, core.width, core.height, barrel: barrel);
            CompositeAttachment(pixels, profile, barrel, core.width, core.height, barrel: barrel);
            CompositeAttachment(pixels, profile, feed, core.width, core.height, barrel: barrel);
            if (!TWLK_CommonSights.IsNew(sight)) CompositeAttachment(pixels, profile, sight, core.width, core.height, barrel: barrel);
            if (!TWLK_CommonParts.IsNew(special)) CompositeAttachment(pixels, profile, special, core.width, core.height, barrel: barrel);
            TWLK_AttachmentPixels.Composite(pixels, core.width, core.height, core);
                TWLK_MuzzleAttachments.RemoveNativeDevice(pixels, profile, barrel, muzzle, core.width, core.height);
            if(!string.IsNullOrEmpty(sight))TWLK_RailCompositor.Composite(pixels,core.width,core.height,profile,TWLK_AdjustableAttachment.Sight,visual?.EffectiveRail(profile,TWLK_AdjustableAttachment.Sight,barrel,special)??TWLK_AttachmentRailMetadata.Default(profile,TWLK_AdjustableAttachment.Sight,barrel,special),barrel,special,visual?.RailX(TWLK_AdjustableAttachment.Sight)??0,visual?.RailY(TWLK_AdjustableAttachment.Sight)??0);
            if(!string.IsNullOrEmpty(grip))TWLK_RailCompositor.Composite(pixels,core.width,core.height,profile,TWLK_AdjustableAttachment.Grip,visual?.EffectiveRail(profile,TWLK_AdjustableAttachment.Grip,barrel,special)??TWLK_AttachmentRailMetadata.Default(profile,TWLK_AdjustableAttachment.Grip,barrel,special),barrel,special,visual?.RailX(TWLK_AdjustableAttachment.Grip)??0,visual?.RailY(TWLK_AdjustableAttachment.Grip)??0);
            if(!string.IsNullOrEmpty(special))TWLK_RailCompositor.Composite(pixels,core.width,core.height,profile,TWLK_AdjustableAttachment.Laser,visual.EffectiveRail(profile,TWLK_AdjustableAttachment.Laser,barrel,special),barrel,special,visual.RailX(TWLK_AdjustableAttachment.Laser)+(laserBaseX-visual.EffectiveX(profile,TWLK_AdjustableAttachment.Laser,barrel,special)),visual.RailY(TWLK_AdjustableAttachment.Laser));
            if (TWLK_CommonParts.IsNew(grip))
            {
                // Barrel-specific grip metadata already includes the XT7 surface
                // delta. Do not add the former 0/9/1 px compensation again.
                int gripDown = 0;
                CompositeFrontAttachment(pixels, profile, grip, core.width, core.height, gripDown+(visual?.EffectiveY(profile,TWLK_AdjustableAttachment.Grip,barrel,special)??0), visual?.EffectiveX(profile,TWLK_AdjustableAttachment.Grip,barrel,special)??0, barrel: barrel);
            }
            if (TWLK_CommonSights.IsNew(sight)) CompositeFrontAttachment(pixels, profile, sight, core.width, core.height, visual?.EffectiveY(profile,TWLK_AdjustableAttachment.Sight,barrel,special)??0, visual?.EffectiveX(profile,TWLK_AdjustableAttachment.Sight,barrel,special)??0, barrel: barrel);
            if (TWLK_CommonParts.IsNew(special) && !TWLK_RailKnifeMounts.IsKnife(special))
            {
                CompositeFrontAttachment(pixels, profile, special, core.width, core.height, laserBaseY, laserBaseX, barrel: barrel);
            }
            }

            TWLK_TacticalAttachments.CompositeSecondary(pixels, profile, barrel, sideLaser, visual, core.width, core.height);
            int width = core.width;
            pixels = TWLK_MuzzleAttachments.Composite(pixels, profile, barrel, muzzle, ref width, core.height, visual?.muzzleX??0, visual?.muzzleY??0);
            // New full-body assemblies restore core/barrel/feed together below.
            // The nine original author profiles retain their v3 barrel pass.
            if (authorOverflow == null)
                pixels = TWLK_BarrelCanvas.CompositeOverflow(pixels, profile, barrel,
                    muzzle, visual?.muzzleX??0, visual?.muzzleY??0,
                    !string.IsNullOrEmpty(sight), core.width, core.height, ref width);
            pixels = TWLK_RailKnifeMounts.CompositeKnife(pixels, profile, barrel, railKnife, visual, core.width, core.height, ref width);
            int height = core.height;
            int assemblyPadding = authorOverflow?.Contain(ref pixels, ref width, ref height, original) ?? 0;
            TWLK_AuthorAttachmentOutline.Mask authorBody = null;
            if (authorOverflow != null && renderOrder != null)
                authorBody = authorOverflow.CaptureBody(pixels, width, height);
            else if (TWLK_AuthorWeaponArt.Target(profile) && renderOrder != null)
            {
                string factoryFeed = TWLK_WeaponAttachmentProfiles.DefaultFeed(profile);
                var barrelSource = TWLK_ExtensionRegistry.Source(profile,
                    TWLK_ExtensionRegistry.AttachmentToken + barrel, barrel, !string.IsNullOrEmpty(sight));
                authorBody = TWLK_AuthorAttachmentOutline.Capture(pixels, width, height, core, barrelSource,
                    string.IsNullOrEmpty(feed) || feed == factoryFeed
                        || profile == "TWLK_Field_SG552Rifle" && feed == "TWLK_FieldLoader_SG552Rifle");
                authorBody.BodyRadius=TWLK_AuthorWeaponArt.BodyRadius(profile,barrel);
            }
            renderOrder?.Flush(pixels,width,height);
            int feedPadding = authorOverflow == null
                ? TWLK_AuthorWeaponArt.ContainFeed(ref pixels,ref width,ref height,profile,barrel,feed,core.width,original) : 0;
            if(feedPadding>0&&authorBody!=null){authorBody.Left+=feedPadding;authorBody.Bottom+=feedPadding;}
            if (cropPreview && TWLK_AttachmentDragPreview.Active == null && beforeUpload == null && authorBody == null)
                return TWLK_WeaponPreviewTexture.CreateOutlined(pixels, width, height, profile);
            int outlinePadding = authorOverflow != null
                ? authorOverflow.Outline(ref pixels, ref width, ref height, original, authorBody)
                : authorBody != null
                    ? TWLK_AuthorAttachmentOutline.Composite(ref pixels, ref width, ref height, profile, original, authorBody)
                    : TWLK_VanillaTextureOutline.Composite(ref pixels, ref width, ref height, profile, original);
            outlinePadding += feedPadding + assemblyPadding;
            if (forIcon) return TWLK_WeaponUiIcons.CreateTexture(pixels, width, height);
            beforeUpload?.Invoke(pixels, width, height);

            if (cropPreview && TWLK_AttachmentDragPreview.Active == null)
                return authorOverflow != null ? authorOverflow.CreatePreview(pixels, width, height)
                    : TWLK_WeaponPreviewTexture.Create(pixels, width, height, outlinePadding);

            Texture2D combined = new Texture2D(width, height, TextureFormat.RGBA32, false);
            // 合成缓冲可能来自 ≥ 长度的池块（消 LOH 分配）；块重载允许超长数组。
            combined.SetPixels32(0, 0, width, height, pixels);
            combined.filterMode = FilterMode.Bilinear;
            // 直接复用合成缓冲计算预览边界，上传后释放 CPU 副本。
            if (cachePreviewBounds)
                TWLK_WeaponModificationUi.RegisterPreviewTexCoords(combined, pixels);
            if (authorOverflow != null) authorOverflow.Register(combined, width, height);
            else TWLK_VanillaTextureOutline.Register(combined, outlinePadding, width, height);
            combined.Apply(false, !TWLK_WorkbenchSurface.Capturing && TWLK_AttachmentDragPreview.Active==null);
            return combined;
            }
            finally
            {
                TWLK_AttachmentPixels.Return(original);
                if (!ReferenceEquals(original, pixels)) TWLK_AttachmentPixels.Return(pixels);
            }
            }
        }

        private static string KeyFor(
            string profile,
            string barrel, string feed, string sight, string grip, string special, string muzzle, string railKnife = null)
        {
            return TWLK_VanillaTextureOutline.CacheKey + "|" + (profile ?? string.Empty) + "|" +
                   (barrel ?? string.Empty) + "|" + (feed ?? string.Empty) + "|" +
                   (sight ?? string.Empty) + "|" + (grip ?? string.Empty) + "|" +
                   (special ?? string.Empty) + "|" + (muzzle ?? string.Empty) + "|knife:" + (railKnife ?? string.Empty);
        }

        internal static string TextureFileName(string profile, string attachmentDefName)
        {
            if (TWLK_CommonAttachmentRemoval.IsRemoved(attachmentDefName)) return null;
            string mapped = TWLK_WeaponAttachmentProfiles.TextureFileName(
                profile, attachmentDefName);
            if (mapped != null)
            {
                return mapped;
            }

            switch (attachmentDefName)
            {
                case TWLK_BattleRifleAttachmentUtility.DefaultBarrelDefName:
                    return "标准枪管";
                case TWLK_BattleRifleAttachmentUtility.LongBarrelDefName:
                    return "长枪管";
                case TWLK_BattleRifleAttachmentUtility.UltraShortBarrelDefName:
                    return "超短枪管";
                case TWLK_BattleRifleAttachmentUtility.SuppressorBarrelDefName:
                    return "消音枪管";
                case TWLK_BattleRifleAttachmentUtility.Mag20DefName:
                    return "20发弹匣";
                case TWLK_BattleRifleAttachmentUtility.Mag30DefName:
                    return "30发弹匣";
                case TWLK_BattleRifleAttachmentUtility.Mag40DefName:
                    return "40发弹匣";
                case TWLK_BattleRifleAttachmentUtility.HoloSightDefName:
                    return "全息瞄具";
                case TWLK_BattleRifleAttachmentUtility.PrecisionSightDefName:
                    return "精准瞄具";
                case TWLK_BattleRifleAttachmentUtility.PrismSightDefName:
                    return "棱镜瞄具";
                case TWLK_BattleRifleAttachmentUtility.FireControlSightDefName:
                    return "火控瞄具";
                case TWLK_BattleRifleAttachmentUtility.VerticalGripDefName:
                    return "垂直握把";
                case TWLK_BattleRifleAttachmentUtility.AngledGripDefName:
                    return "斜角握把";
                case TWLK_BattleRifleAttachmentUtility.AdvancedGripDefName:
                    return "高级握把";
                case TWLK_BattleRifleAttachmentUtility.FireControlLaserDefName:
                    return "火控镭射";
                case TWLK_BattleRifleAttachmentUtility.MultiLaserDefName:
                    return "多功能镭射";
                default:
                    return null;
            }
        }

        // 图层可以是整幅画布，也可以是按内容裁剪的一块（裁剪块的画布原点由
        // TWLK_AttachmentLayerOffsets 提供，For() 已把坐标平移回画布空间）。
        // 裁剪块只要整体落在画布内就接受；越界或未注册锚点的裁剪块拒绝。
        private static bool LayerFitsCanvas(TWLK_SourceImage texture, int width, int height)
        {
            if (texture == null) return false;
            if (texture.width == width && texture.height == height) return true;
            var layer = TWLK_AttachmentPixels.For(texture);
            return layer != null && layer.Width > 0 && layer.Height > 0
                && layer.X >= 0 && layer.Y >= 0
                && layer.X + layer.Width <= width && layer.Y + layer.Height <= height;
        }

        // Keep clipped structural recovery and normal composition on the same offset.
        internal static int StructuralDownPixels(string profile, string attachmentDefName)
            => TWLK_AttachmentResolution.Pixels(profile == "FreedomAdvancedRifle"
                && attachmentDefName == "TWLK_FreedomAdvancedRifle_MagHighCapacity" ? -108 : 0);

        private static void CompositeAttachment(
            Color32[] target,
            string profile,
            string attachmentDefName,
            int width,
            int height, string barrel = null, bool withoutIron = false)
        {
            string fileName = TextureFileName(profile, attachmentDefName);
            // XT1900's front blade is authored inside its detachable barrel
            // layer. Other faction iron sights belong to receiver-optic.
            if (withoutIron && (profile == "VolunteerRookiePDW" || profile == "VolunteerRookieRifle")
                && fileName != null && fileName.StartsWith("barrel-", StringComparison.Ordinal))
                fileName += "-optic";
            TWLK_SourceImage texture = TWLK_ExtensionRegistry.Attachment(attachmentDefName) != null
                ? TWLK_ExtensionRegistry.Source(profile, fileName, barrel, withoutIron) : fileName != null ? TextureFor(profile, fileName, TWLK_CommonAttachmentPaintFrame.RenderBarrel(profile,barrel)) : null;
            if (LayerFitsCanvas(texture, width, height)
                || (TWLK_AuthorRifleOverflow.Uses(profile, barrel) && TWLK_AuthorRifleOverflow.Usable(texture)))
            {
                // XR9000's complete drum keeps its authored insertion tower. Seat
                // that tower inside the fixed well without changing the PNG or
                // moving its collar/shell through the receiver. Applies equally
                // to normal composition and the live layered drag preview.
                int downPixels = StructuralDownPixels(profile, attachmentDefName);
                if (TWLK_AttachmentDragPreview.CapturePart(attachmentDefName, texture, 0, downPixels, behind: true)) return;
                TWLK_AttachmentPixels.Composite(target, width, height, texture, downPixels);
            }
        }

        private static void CompositeFrontAttachment(Color32[] pixels, string profile, string id, int width, int height, int downPixels = 0, int rightPixels = 0, string barrel = null)
        {
            if (id == null) return;
            if (TWLK_ExtensionRegistry.Attachment(id)?.slot == TWLK_BattleRifleAttachmentSlot.Sight || TWLK_CommonSights.IsNew(id))
                rightPixels += TWLK_ExtensionRegistry.MountShiftX(profile, TWLK_AdjustableAttachment.Sight, barrel, false);
            else if (TWLK_ExtensionRegistry.Attachment(id)?.slot == TWLK_BattleRifleAttachmentSlot.Grip || Array.IndexOf(TWLK_CommonParts.Grips, id) > 0)
                rightPixels += TWLK_ExtensionRegistry.MountShiftX(profile, TWLK_AdjustableAttachment.Grip, barrel, false);
            else if (TWLK_CommonParts.IsLaser(id))
                rightPixels += TWLK_ExtensionRegistry.MountShiftX(profile, TWLK_AdjustableAttachment.Laser, barrel, TWLK_CommonParts.IsSideLaser(id));
            rightPixels = TWLK_AttachmentResolution.Pixels(rightPixels);
            downPixels = TWLK_AttachmentResolution.Pixels(downPixels);
            var layer = TWLK_ExtensionRegistry.Attachment(id) != null
                ? TWLK_ExtensionRegistry.Source(profile, TWLK_ExtensionRegistry.AttachmentToken + id, barrel)
                : TextureFor(profile, TextureFileName(profile, id), TWLK_CommonAttachmentPaintFrame.RenderBarrel(profile,barrel));
            if (!LayerFitsCanvas(layer, width, height)) return;
            if (TWLK_AttachmentDragPreview.CapturePart(id, layer, rightPixels, downPixels)) return;
            TWLK_AttachmentPixels.Composite(pixels, width, height, layer, downPixels, rightPixels, blend: true);
        }

        // 每次纹理 cache miss 都遍历一遍全部已加载 Mod 做 LINQ 匹配，
        // 而结果在整局游戏内不变，解析一次即可。
        internal static ModContentPack ResolveModRoot()
        {
            if (modRootResolved)
            {
                return cachedModRoot;
            }

            modRootResolved = true;
            cachedModRoot = LoadedModManager.RunningModsListForReading
                .FirstOrDefault(pack => pack != null &&
                    !pack.RootDir.NullOrEmpty() &&
                    !pack.PackageId.NullOrEmpty() &&
                    pack.PackageId.Equals(
                        "laors.tianwailaike.luobo",
                        StringComparison.OrdinalIgnoreCase));
            return cachedModRoot;
        }

        internal static TWLK_SourceImage TextureFor(string profile, string fileName, string barrel = null)
        {
            if (TWLK_AuthorWeaponArt.Target(profile) &&
                (fileName == "receiver" || fileName == "receiver-optic" || fileName == "A55本体" || fileName == "AK55本体"))
            {
                string resolvedBarrel = barrel ?? TWLK_WeaponAttachmentProfiles.DefaultBarrel(profile);
                if (profile == "AK55" && string.IsNullOrEmpty(resolvedBarrel))
                    return TWLK_AuthorWeaponArt.AK55Factory();
                if (TWLK_ExtensionRegistry.HasBarrelCore(profile, resolvedBarrel))
                    return TWLK_ExtensionRegistry.BarrelCore(profile, resolvedBarrel, fileName == "receiver-optic");
            }
            // Tactical pairs and drag helpers share this entry point. Both
            // cannon tokens and legacy files carry the same current barrel.
            if (profile == "Autocannon")
                return TWLK_AutocannonAttachmentGraphics.TextureFor(fileName, barrel);
            if (fileName != null && fileName.StartsWith("@", StringComparison.Ordinal))
                return TWLK_ExtensionRegistry.Source(profile, fileName, barrel);
            if (profile.NullOrEmpty() || fileName.NullOrEmpty())
            {
                return null;
            }

            string cacheKey = profile + ":" + fileName + TWLK_CommonAttachmentPaintFrame.CacheSuffix(profile,fileName,barrel);
            if (Sources.TryGetValue(cacheKey, out TWLK_SourceImage source)) return TWLK_AttachmentResolution.For(source);

            string sourceFile = TWLK_SightOrientation.SourceFile(profile, fileName);
            string relativePath = Path.Combine(
                "Textures",
                "Things",
                "Item",
                "Equipment",
                "WeaponRanged",
                TWLK_WeaponAttachmentProfiles.TextureFolder(profile),
                sourceFile + ".png");
            ModContentPack mod = ResolveModRoot();
            string fullPath = mod != null ? Path.Combine(mod.RootDir, relativePath) : null;
            if (fullPath == null || !TWLK_PngSource.Exists(fullPath))
            {
                if (MissingTextureKeys.Add(cacheKey) && !warnedMissingRoot)
                {
                    warnedMissingRoot = true;
                    Log.Warning("[TWLK] 未找到配件贴图：" + profile + "/" + fileName);
                }

                return null;
            }

            if (TWLK_CommonAttachmentPaintFrame.TryLegacy(profile,sourceFile,fullPath,barrel,out source))
            {
                Sources[cacheKey] = source;
                return TWLK_AttachmentResolution.For(source);
            }

            Color32[] decoded; int decodedWidth, decodedHeight;
            try
            {
                if (!TWLK_PngSource.TryLoad(fullPath, out decodedWidth, out decodedHeight, out decoded))
                {
                    var fallback = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    if (!fallback.LoadImage(File.ReadAllBytes(fullPath))) { UnityEngine.Object.Destroy(fallback); return null; }
                    decodedWidth = fallback.width; decodedHeight = fallback.height; decoded = fallback.GetPixels32();
                    UnityEngine.Object.Destroy(fallback);
                }
            }
            catch (Exception ex)
            {
                if (MissingTextureKeys.Add(cacheKey))
                {
                    Log.Warning("[TWLK] 读取配件贴图失败：" + profile + "/" + fileName + "\n" + ex);
                }
                return null;
            }

            string folder = TWLK_WeaponAttachmentProfiles.TextureFolder(profile);
            if (TWLK_AttachmentLayerOffsets.TryGet(folder + "/" + sourceFile, out int anchorX, out int anchorTop)
                && TWLK_CommonAttachmentWorldSize.DecodeCanvas(folder, sourceFile, out int canvasWidth, out int canvasHeight))
                source = TWLK_PngSource.DecodedLayer(fullPath, decoded, ref decodedWidth, ref decodedHeight, anchorX, anchorTop, canvasWidth, canvasHeight);
            else source = TWLK_PngSource.DecodedLayer(fullPath, decoded, ref decodedWidth, ref decodedHeight);
            bool detailAnchor = TWLK_AttachmentLayerOffsets.TryGet(folder + "/" + sourceFile, out int detailX, out int detailTop);
            bool detailCanvas = TWLK_CommonAttachmentWorldSize.DecodeCanvas(folder, sourceFile, out int detailWidth, out int detailHeight);
            TWLK_AttachmentResolution.AttachOriginal(fullPath, source, decodedWidth, decodedHeight,
                detailAnchor ? detailX : 0, detailAnchor ? detailTop : 0,
                detailAnchor && detailCanvas ? detailWidth : decodedWidth,
                detailAnchor && detailCanvas ? detailHeight : decodedHeight);
            source = TWLK_AttachmentResampling.Legacy(profile, fileName, source);
            TWLK_AttachmentResolution.AttachDetail(folder, sourceFile, fullPath, source);
            source = TWLK_SharedAttachmentSources.FixedWorldSize(fullPath, source);
            source = TWLK_AuthorWeaponArt.FullCanvas(profile, fileName, source);
            source = TWLK_CommonAttachmentWorldSize.Legacy(profile, sourceFile, source);
            Sources[cacheKey] = source;
            return TWLK_AttachmentResolution.For(source);
        }

        private static void TrimPreviewTextures()
        {
            while (PreviewTextureOrder.Count > 1 && (PreviewTextureOrder.Count > MaxPreviewTextures || previewTextureBytes > MaxPreviewBytes))
            {
                LinkedListNode<string> oldestNode = PreviewTextureOrder.First;
                if (oldestNode == null)
                {
                    break;
                }

                string oldestKey = oldestNode.Value;
                PreviewTextureOrder.RemoveFirst();
                PreviewTextureNodes.Remove(oldestKey);
                if (!PreviewTextures.TryGetValue(oldestKey, out Texture2D texture))
                {
                    continue;
                }

                PreviewTextures.Remove(oldestKey);
                previewTextureBytes -= (long)texture.width * texture.height * 4;
                TWLK_WeaponModificationUi.ReleasePreviewTexCoords(texture);
                UnityEngine.Object.Destroy(texture);
            }
        }

        private static void TouchPreviewTexture(string key)
        {
            if (PreviewTextureNodes.TryGetValue(
                    key,
                    out LinkedListNode<string> existing))
            {
                PreviewTextureOrder.Remove(existing);
                PreviewTextureOrder.AddLast(existing);
                return;
            }

            PreviewTextureNodes[key] = PreviewTextureOrder.AddLast(key);
        }

    }
}
