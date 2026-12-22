// Explicit common-size bridge v1.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace TWLK
{
    public class CompProperties_TWLK_AutocannonWorkbench : CompProperties
    {
        public CompProperties_TWLK_AutocannonWorkbench()
        {
            compClass = typeof(Comp_TWLK_AutocannonWorkbench);
        }
    }

    public class Comp_TWLK_AutocannonWorkbench : ThingComp
    {
        public override IEnumerable<FloatMenuOption> CompFloatMenuOptions(Pawn pawn)
        {
            foreach (FloatMenuOption option in base.CompFloatMenuOptions(pawn))
            {
                yield return option;
            }

            Comp_TWLK_Autocannon cannon = pawn?.equipment?.Primary?
                .TryGetComp<Comp_TWLK_Autocannon>();
            if (cannon != null)
            {
                yield return new FloatMenuOption(
                    TWLK_Translation.Get("TWLK_FloatMenu_AutocannonModification"), () =>
                    Find.WindowStack.Add(
                        new Dialog_TWLK_AutocannonModification(pawn, parent, cannon)));
            }

            Comp_TWLK_SingleShotFireModes rifle = pawn?.equipment?.Primary?
                .TryGetComp<Comp_TWLK_SingleShotFireModes>();
            if (rifle != null && rifle.AttachmentsEnabled)
            {
                string label = TWLK_Translation.Format(
                    "TWLK_FloatMenu_RifleModification",
                    TWLK_WeaponAttachmentProfiles.DisplayName(rifle.AttachmentProfile));
                yield return new FloatMenuOption(label, () =>
                    Find.WindowStack.Add(
                        new Dialog_TWLK_BattleRifleModification(pawn, parent, rifle)));
            }
            var melee = pawn?.equipment?.Primary?.TryGetComp<Comp_TWLK_MeleeModular>();
            if (melee != null)
                yield return new FloatMenuOption(TWLK_Translation.Format("TWLK_FloatMenu_RifleModification", melee.parent.LabelCap),
                    () => Find.WindowStack.Add(new Dialog_TWLK_MeleeModification(pawn, parent, melee)));
        }
    }

    [DefOf]
    public static class TWLK_AttachmentJobDefOf
    {
        public static JobDef TWLK_InstallAutocannonAttachment;

        static TWLK_AttachmentJobDefOf()
        {
            DefOfHelper.EnsureInitializedInCtor(typeof(TWLK_AttachmentJobDefOf));
        }
    }

    public class JobDriver_TWLK_InstallAutocannonAttachment : JobDriver
    {
        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(job.targetA, job, 1, -1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
            this.FailOn(() => pawn.equipment?.Primary?
                .TryGetComp<Comp_TWLK_Autocannon>() == null ||
                (job.targetB.HasThing && pawn.equipment.Primary != job.targetB.Thing));

            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.InteractionCell);

            Toil install = Toils_General.Wait(180);
            install.WithProgressBarToilDelay(TargetIndex.A);
            yield return install;

            yield return Toils_General.Do(() =>
            {
                Comp_TWLK_Autocannon cannon = pawn.equipment?.Primary?
                    .TryGetComp<Comp_TWLK_Autocannon>();
                if (cannon == null || (job.targetB.HasThing && cannon.parent != job.targetB.Thing))
                {
                    EndJobWith(JobCondition.Incompletable);
                    return;
                }

                if (!TWLK_AttachmentInstallState.TryAutocannonLoadout(job, out var loadout) ||
                    !TWLK_ModificationValidation.IsValid(loadout))
                {
                    EndJobWith(JobCondition.Incompletable);
                    return;
                }
                TWLK_AttachmentEconomy.Cost cost = TWLK_AttachmentEconomy.CostForAutocannonChange(
                    cannon.barrelAttachment,
                    cannon.feedAttachment,
                    cannon.sightAttachment,
                    cannon.gripAttachment,
                    cannon.specialAttachment,
                    loadout.barrel,
                    loadout.feed,
                    loadout.sight,
                    loadout.grip,
                    loadout.special,
                    cannon.muzzleAttachment,
                    loadout.muzzle, cannon.railKnifeAttachment, loadout.railKnife);
                if (!TWLK_AttachmentEconomy.TryApplyWithMaterials(
                        pawn.Map, cost,
                        () => TWLK_AutocannonAttachmentUtility.ApplyLoadout(cannon, loadout),
                        out string failReason))
                {
                    if (!string.IsNullOrEmpty(failReason))
                    {
                        Messages.Message(
                            TWLK_Translation.Format("TWLK_Message_ModificationFailed", failReason),
                            cannon.parent,
                            MessageTypeDefOf.RejectInput,
                            historical: false);
                    }

                    EndJobWith(JobCondition.Incompletable);
                    return;
                }

                TWLK_AttachmentInstallState.Apply(job, cannon.visualAdjustment);
            });
        }
    }

    public static class TWLK_AutocannonAttachmentUtility
    {
        public const string DefaultBarrelDefName =
            Comp_TWLK_Autocannon.DefaultBarrelAttachment;
        public const string TenRoundMagazineDefName =
            Comp_TWLK_Autocannon.TenRoundMagazineAttachment;
        public const string LongBarrelDefName = "TWLK_AutocannonAttachment_LongBarrel";
        public const string ShortBarrelDefName = "TWLK_AutocannonAttachment_ShortBarrel";
        public const string RapidFireBarrelDefName = "TWLK_AutocannonAttachment_RapidFireBarrel";
        public const string FifteenRoundMagazineDefName =
            "TWLK_AutocannonAttachment_FifteenRoundMagazine";
        public const string TwentyRoundMagazineDefName =
            "TWLK_AutocannonAttachment_TwentyRoundMagazine";
        public const string ThirtyRoundMagazineDefName =
            "TWLK_AutocannonAttachment_ThirtyRoundMagazine";
        public const string FiftyRoundMagazineDefName =
            "TWLK_AutocannonAttachment_FiftyRoundMagazine";
        public const string QuickSightDefName = "TWLK_AutocannonAttachment_QuickSight";
        public const string QuickSightFireControlDefName =
            "TWLK_AutocannonAttachment_QuickSightFireControl";
        public const string HoloSightDefName = "TWLK_AutocannonAttachment_HoloSight";
        public const string PrismSightDefName = "TWLK_AutocannonAttachment_PrismSight";
        public const string AdvancedGripDefName = "TWLK_AutocannonAttachment_AdvancedGrip";
        public const string VerticalGripDefName = "TWLK_AutocannonAttachment_VerticalGrip";
        public const string AngledGripDefName = "TWLK_AutocannonAttachment_AngledGrip";
        public const string FireControlLaserDefName = "TWLK_AutocannonAttachment_FireControlLaser";
        public const string MultiLaserDefName = "TWLK_AutocannonAttachment_MultiLaser";

        // 旧常量保留兼容；解锁已改走 TWLK_ResearchUnlocks。
        public const string ResearchFactory = "TWLK_Research_BasicWeapons";
        public const string ResearchEntry = "TWLK_Research_BasicErgonomics";
        public const string ResearchAdvanced = "TWLK_Research_MilitaryWeapons";
        public const string ResearchTactical = "TWLK_Research_AdvancedWeapons";
        public const string ResearchCuttingEdge = "TWLK_Research_ExperimentalWeapons";

        // 列表顺序：低级→高级（按研究进度）
        public static readonly string[] BarrelOptions =
        {
            DefaultBarrelDefName,
            ShortBarrelDefName,
            LongBarrelDefName,
            RapidFireBarrelDefName
        };

        public static readonly string[] FeedOptions =
        {
            TenRoundMagazineDefName,
            FifteenRoundMagazineDefName,
            TwentyRoundMagazineDefName,
            ThirtyRoundMagazineDefName,
            FiftyRoundMagazineDefName
        };

        public static readonly string[] SightOptions =
        {
            null,
            HoloSightDefName,
            PrismSightDefName,
            QuickSightDefName,
            QuickSightFireControlDefName
        };

        public static readonly string[] GripOptions =
        {
            null,
            VerticalGripDefName,
            AngledGripDefName,
            AdvancedGripDefName
        };

        internal static string[] MuzzleOptions(string barrel) =>
            TWLK_NewMuzzleParts.OptionsFor("Autocannon", barrel);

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

        /// <summary>
        /// 配件解锁等级：1 原厂 2 入门 3 进阶 4 战术 5 先进；0=无配件。
        /// </summary>
        public static int AttachmentTier(string defName)
        {
            if (string.IsNullOrEmpty(defName))
            {
                return 0;
            }

            switch (defName)
            {
                case DefaultBarrelDefName:
                case TenRoundMagazineDefName:
                    return 1;
                case ShortBarrelDefName:
                case FifteenRoundMagazineDefName:
                case QuickSightDefName:
                case HoloSightDefName:
                case VerticalGripDefName:
                    return 2;
                case LongBarrelDefName:
                case TwentyRoundMagazineDefName:
                case PrismSightDefName:
                case AngledGripDefName:
                case FireControlLaserDefName:
                    return 3;
                case RapidFireBarrelDefName:
                case ThirtyRoundMagazineDefName:
                case QuickSightFireControlDefName:
                case AdvancedGripDefName:
                    return 4;
                case FiftyRoundMagazineDefName:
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
            Comp_TWLK_Autocannon cannon,
            TWLK_AutocannonLoadout loadout)
        {
            if (cannon == null || loadout == null)
            {
                return false;
            }

            if (!TWLK_ModificationValidation.IsValid(loadout)) return false;
            TWLK_CommonAttachmentRemoval.Clean(loadout);
            if (!TWLK_ResearchProgression.IsLoadoutPartAvailable("Autocannon", loadout.barrel) ||
                !TWLK_ResearchProgression.IsLoadoutPartAvailable("Autocannon", loadout.feed) ||
                !IsAttachmentUnlocked(loadout.sight) ||
                !IsAttachmentUnlocked(loadout.grip) ||
                !IsAttachmentUnlocked(loadout.railKnife) || !IsAttachmentUnlocked(loadout.special) ||
                !IsAttachmentUnlocked(loadout.muzzle))
            {
                Messages.Message(
                    TWLK_Translation.Get("TWLK_Message_ModificationLocked"),
                    cannon.parent,
                    MessageTypeDefOf.RejectInput,
                    historical: false);
                return false;
            }

            cannon.barrelAttachment = loadout.barrel;
            cannon.feedAttachment = loadout.feed;
            cannon.sightAttachment = loadout.sight;
            cannon.gripAttachment = loadout.grip;
            cannon.specialAttachment = loadout.special;
            cannon.railKnifeAttachment = loadout.railKnife;
            cannon.muzzleAttachment = loadout.muzzle;
            cannon.ammoCount = Mathf.Min(cannon.ammoCount, cannon.MagazineCapacity);
            Messages.Message(
                TWLK_Translation.Get("TWLK_Message_AutocannonModificationComplete"),
                cannon.parent,
                MessageTypeDefOf.TaskCompletion,
                historical: false);
            return true;
        }

        public static int EncodeLoadout(TWLK_AutocannonLoadout loadout)
        {
            TWLK_ModificationValidation.RequireLegacy("Autocannon", loadout.barrel, loadout.feed, loadout.sight, loadout.grip, loadout.special, loadout.muzzle);
            TWLK_CommonAttachmentRemoval.Clean(loadout);
            return TWLK_CommonParts.Encode(new TWLK_BattleRifleLoadout { barrel = loadout.barrel, feed = loadout.feed,
                sight = loadout.sight, grip = loadout.grip, special = loadout.special, railKnife = loadout.railKnife, muzzle = loadout.muzzle }, BarrelOptions, FeedOptions);
        }

        public static TWLK_AutocannonLoadout DecodeLoadout(int encoded)
        {
            if (TWLK_CommonParts.IsCurrentJob(encoded))
            {
                var current = TWLK_CommonParts.Decode(encoded, BarrelOptions, FeedOptions);
                var load = new TWLK_AutocannonLoadout { barrel = current.barrel, feed = current.feed, sight = current.sight, grip = current.grip, special = current.special, railKnife = current.railKnife, muzzle = current.muzzle };
                TWLK_CommonAttachmentRemoval.Clean(load);
                return load;
            }
            int barrel = encoded % BarrelOptions.Length;
            encoded /= BarrelOptions.Length;
            int feed = encoded % FeedOptions.Length;
            encoded /= FeedOptions.Length;
            int sight = encoded % SightOptions.Length;
            encoded /= SightOptions.Length;
            int grip = encoded % GripOptions.Length;
            int special = encoded / GripOptions.Length;
            return new TWLK_AutocannonLoadout
            {
                barrel = BarrelOptions[Mathf.Clamp(barrel, 0, BarrelOptions.Length - 1)],
                feed = FeedOptions[Mathf.Clamp(feed, 0, FeedOptions.Length - 1)],
                sight = null,
                grip = null,
                special = null
            };
        }

        public static int IndexOf(string[] options, string value)
        {
            int index = Array.IndexOf(options, value);
            return index >= 0 ? index : 0;
        }

        public static string AttachmentLabel(string defName)
        {
            if (TWLK_TacticalAttachments.TryPair(defName, out var top, out var side)) return AttachmentLabel(top) + " + " + AttachmentLabel(side);
            var extension = TWLK_ExtensionRegistry.Attachment(defName);
            if (extension != null) return extension.LabelCap;
            if (string.IsNullOrEmpty(defName))
            {
                return TWLK_Translation.Get("TWLK_None");
            }

            return TWLK_Translation.Get("TWLK_AttachmentLabel_" + defName);
        }

        public static string AttachmentDescription(string defName)
        {
            var extension = TWLK_ExtensionRegistry.Attachment(defName);
            if (extension != null) return extension.description ?? string.Empty;
            return string.IsNullOrEmpty(defName)
                ? TWLK_Translation.Get("TWLK_AttachmentDescription_None")
                : TWLK_Translation.Get("TWLK_AttachmentDescription_" + defName);
        }

        public static float RangeOffset(Comp_TWLK_Autocannon cannon)
        {
            return RangeOffset(cannon?.barrelAttachment, cannon?.specialAttachment, cannon?.muzzleAttachment);
        }

        public static float RangeOffset(string barrel, string special, string muzzle = null)
        {
            float offset = 0f;
            if (TWLK_ExtensionRegistry.TryPart(barrel, out var extensionBarrel)) offset += extensionBarrel.Range;
            if (TWLK_ExtensionRegistry.TryPart(special, out var extensionSpecial)) offset += extensionSpecial.Range;
            if (barrel == LongBarrelDefName)
            {
                offset += 18f;
            }
            else if (barrel == ShortBarrelDefName)
            {
                offset -= 18f;
            }
            else if (barrel == RapidFireBarrelDefName)
            {
                offset -= 10f;
            }

            if (special == FireControlLaserDefName)
            {
                offset += 5f;
            }

            if (TWLK_NewMuzzleParts.TryGet(muzzle, out var device)) offset += device.Range;
            return offset;
        }

        public static int MagazineCapacity(string feedAttachment, int defaultCapacity)
        {
            if (TWLK_ExtensionRegistry.TryPart(feedAttachment, out var extension) && extension.Capacity > 0) return extension.Capacity;
            switch (feedAttachment)
            {
                case FiftyRoundMagazineDefName:
                    return 50;
                case ThirtyRoundMagazineDefName:
                    return 30;
                case TwentyRoundMagazineDefName:
                    return 20;
                case FifteenRoundMagazineDefName:
                    return 15;
                default:
                    return defaultCapacity;
            }
        }

        // 连发冷却由枪管、枪口和握把决定；弹匣只影响有瞄准过程档位的暖机。
        public static float CooldownFactor(Comp_TWLK_Autocannon cannon)
        {
            return CooldownFactor(
                cannon?.barrelAttachment, cannon?.muzzleAttachment, cannon?.gripAttachment,
                cannon?.feedAttachment);
        }

        // 连发冷却只由枪管与消音器决定；握把影响开火前的暖机时间。
        public static float CooldownFactor(string barrel, string muzzle = null, string grip = null, string feed = null)
        {
            float factor = 1f;
            if (TWLK_ExtensionRegistry.TryPart(barrel, out var extensionBarrel)) factor *= extensionBarrel.Cooldown;
            if (barrel == LongBarrelDefName) factor = 1.18f;
            else if (barrel == ShortBarrelDefName) factor = 0.82f;
            else if (barrel == RapidFireBarrelDefName) factor = 0.67f;
            // 消音器是唯一保留射速收益的枪口配件；制退器／消焰器只提供精度。
            if (TWLK_NewMuzzleParts.TryGet(muzzle, out var device) && TWLK_NewMuzzleParts.IsSuppressor(muzzle))
                factor *= device.Cooldown;
            return factor;
        }

        // 机炮原厂 10 发为基准，扩容档瞄准暖机依次 ×1.1／1.15／1.2／1.25。
        public static float FeedWarmupFactor(string feed)
        {
            if (TWLK_ExtensionRegistry.TryPart(feed, out var extension)) return extension.Warmup;
            switch (feed)
            {
                case FifteenRoundMagazineDefName:
                    return 1.1f;
                case TwentyRoundMagazineDefName:
                    return 1.15f;
                case ThirtyRoundMagazineDefName:
                    return 1.2f;
                case FiftyRoundMagazineDefName:
                    return 1.25f;
                default:
                    return 1f;
            }
        }

        public static float ProjectileSpeedFactor(Comp_TWLK_Autocannon cannon)
        {
            float muzzle = TWLK_ExtensionRegistry.TryPart(cannon?.muzzleAttachment, TWLK_BattleRifleAttachmentSlot.Muzzle, out var part) ? part.Speed : 1f;
            return ProjectileSpeedFactor(cannon?.barrelAttachment) * muzzle;
        }

        public static float ProjectileSpeedFactor(string barrel)
        {
            if (TWLK_ExtensionRegistry.TryPart(barrel, out var extension)) return extension.Speed;
            if (barrel == LongBarrelDefName)
            {
                return 1.08f;
            }

            if (barrel == ShortBarrelDefName || barrel == RapidFireBarrelDefName)
            {
                return 0.94f;
            }

            return 1f;
        }

        public static float ArmorPenetrationFactor(Comp_TWLK_Autocannon cannon)
        {
            return ArmorPenetrationFactor(cannon?.barrelAttachment, cannon?.muzzleAttachment);
        }

        public static float ArmorPenetrationFactor(string barrel, string muzzle = null)
        {
            float factor = 1f;
            if (TWLK_ExtensionRegistry.TryPart(barrel, out var extension)) factor *= extension.Penetration;
            if (barrel == LongBarrelDefName) factor = 1.18f;
            else if (barrel == ShortBarrelDefName) factor = 0.82f;
            else if (barrel == RapidFireBarrelDefName) factor = 0.9f;
            if (TWLK_NewMuzzleParts.TryGet(muzzle, out var device)) factor *= device.Penetration;
            return factor;
        }

        public static float AccuracyFactor(Comp_TWLK_Autocannon cannon)
        {
            return AccuracyAtDistance(cannon, 20f);
        }

        public static float AccuracyAtDistance(Comp_TWLK_Autocannon cannon, float cells)
        {
            return AccuracyAtDistance(
                cannon?.barrelAttachment,
                cannon?.sightAttachment,
                cannon?.gripAttachment,
                cannon?.specialAttachment,
                cells,
                cannon?.muzzleAttachment);
        }

        public static float AccuracyAtDistance(
            string barrel, string sight, string grip, string special, float cells, string muzzle = null)
        {
            float near = 1f;
            float mid = 1f;
            float far = 1f;
            AccumulateBand(barrel, ref near, ref mid, ref far);
            AccumulateBand(sight, ref near, ref mid, ref far);
            AccumulateBand(grip, ref near, ref mid, ref far);
            AccumulateBand(special, ref near, ref mid, ref far);
            float existingAttachments = Mathf.Clamp(
                BlendBands(cells, near, mid, far) * TWLK_CommonParts.Accuracy(grip, cells) * TWLK_CommonParts.Accuracy(special, cells),
                0.25f, 1.5f);
            return existingAttachments * TWLK_CommonSights.Accuracy(sight, cells)
                * TWLK_NewMuzzleParts.Accuracy(muzzle, cells);
        }

        private static float BlendBands(float cells, float near, float mid, float far)
        {
            const float nearEnd = 12f;
            const float farStart = 28f;
            if (cells <= nearEnd)
            {
                return Mathf.Lerp(near, mid, (cells / nearEnd) * 0.35f);
            }

            if (cells >= farStart)
            {
                return far;
            }

            return Mathf.Lerp(mid, far, (cells - nearEnd) / (farStart - nearEnd));
        }

        private static void AccumulateBand(
            string defName, ref float near, ref float mid, ref float far)
        {
            if (TWLK_CommonAttachmentRemoval.IsRemoved(defName) || TWLK_CommonSights.IsNew(defName) || TWLK_CommonParts.IsNew(defName)) return;
            if (TWLK_ExtensionRegistry.TryPart(defName, out var extension))
            { near *= extension.Near; mid *= extension.Mid; far *= extension.Far; return; }
            if (string.IsNullOrEmpty(defName))
            {
                return;
            }

            switch (defName)
            {
                case ShortBarrelDefName:
                    near *= 1.18f;
                    mid *= 0.95f;
                    far *= 0.72f;
                    break;
                case LongBarrelDefName:
                    near *= 0.82f;
                    mid *= 1.08f;
                    far *= 1.22f;
                    break;
                case RapidFireBarrelDefName:
                    near *= 0.85f;
                    mid *= 0.75f;
                    far *= 0.69f;
                    break;
                case HoloSightDefName:
                    near *= 1.20f;
                    mid *= 1.08f;
                    far *= 1.05f;
                    break;
                case PrismSightDefName:
                    near *= 0.80f;
                    mid *= 1.15f;
                    far *= 1.18f;
                    break;
                case QuickSightDefName:
                    near *= 1.06f;
                    mid *= 1.06f;
                    far *= 1.06f;
                    break;
                case QuickSightFireControlDefName:
                    near *= 1.12f;
                    mid *= 1.14f;
                    far *= 1.16f;
                    break;
                case VerticalGripDefName:
                    near *= 1.00f;
                    mid *= 1.10f;
                    far *= 1.02f;
                    break;
                case AngledGripDefName:
                    near *= 1.18f;
                    mid *= 1.02f;
                    far *= 1.00f;
                    break;
                case AdvancedGripDefName:
                    near *= 1.05f;
                    mid *= 1.05f;
                    far *= 1.05f;
                    break;
                case MultiLaserDefName:
                    near *= 1.06f;
                    mid *= 1.06f;
                    far *= 1.06f;
                    break;
            }
        }

        public static float ReloadTimeSeconds(string feedAttachment, float defaultSeconds)
        {
            switch (feedAttachment)
            {
                case FiftyRoundMagazineDefName:
                    return 6f;
                case ThirtyRoundMagazineDefName:
                    return 4f;
                case TwentyRoundMagazineDefName:
                    return 3f;
                case FifteenRoundMagazineDefName:
                    return 2.5f;
                case TenRoundMagazineDefName:
                    return 2f;
                default:
                    return defaultSeconds;
            }
        }

        // 全自动连发与点射在开火前使用瞄具／握把／镭射／弹匣暖机；压制档在 Patch 侧保持固定暖机。
        // 机炮与步枪使用相同的配件暖机规则。
        public static float WarmupFactor(Comp_TWLK_Autocannon cannon)
        {
            return WarmupFactor(cannon?.sightAttachment, cannon?.specialAttachment, cannon?.gripAttachment)
                   * FeedWarmupFactor(cannon?.feedAttachment);
        }

        public static float WarmupFactor(string sight, string special, string grip)
            => TWLK_WeaponAttachmentProfiles.WarmupFactor(sight, special, grip);

    }

    public class TWLK_AutocannonLoadout
    {
        public string barrel;
        public string feed;
        public string sight;
        public string grip;
        public string special;
        public string railKnife;
        public string muzzle;
    }

    public partial class Dialog_TWLK_AutocannonModification : Window
    {
        private readonly Pawn pawn;
        private readonly Thing workbench;
        private readonly ThingDef weaponDef;
        private readonly Comp_TWLK_Autocannon cannon;
        private readonly CompProperties_TWLK_Autocannon cannonProps;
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
        private readonly List<TWLK_AutocannonAttachmentSlot> enabledSlots = new List<TWLK_AutocannonAttachmentSlot>();
        private readonly Dictionary<TWLK_AutocannonAttachmentSlot, string[]> slotOptions = new Dictionary<TWLK_AutocannonAttachmentSlot, string[]>();
        private Func<string, string> attachmentLabel;
        private Func<string, string> attachmentDescription;
        private readonly TWLK_AutocannonLoadout currentLoadout;
        private readonly TWLK_AutocannonLoadout loadout;
        private string presetNameBuffer = string.Empty;
        private readonly TWLK_AttachmentBrowser attachmentBrowser = new TWLK_AttachmentBrowser();
        // 面板档位 0=全自动 1=点射 2=压制，与 TWLK_AutocannonFireMode 数值一致。
        private int statMode;
        private bool compareInstalled = true;
        private float previewZoom = 1f;
        private Vector2 previewPan;
        private bool previewDragging;
        private Vector2 statsScrollPosition;
        private TWLK_AutocannonAttachmentSlot selectedSlot;
        private bool laserSideRail;
        private readonly TWLK_AttachmentVisualAdjustment visualDraft;

        // 此前硬编码 1450×760，逻辑宽度不足 1450 的屏幕上窗口会超出可视范围。
        // 下限取四列压缩后的最小可用宽度与工作区最小高度，保证布局不塌。
        public override Vector2 InitialSize => TWLK_WeaponModificationUi.ResolveWindowSize();

        public Dialog_TWLK_AutocannonModification(
            Pawn pawn,
            Thing workbench,
            Comp_TWLK_Autocannon cannon)
        {
            this.pawn = pawn;
            this.workbench = workbench;
            this.cannon = cannon;
            weaponDef = cannon.parent?.def;
            cannonProps = cannon.Props;
            stockStats = TWLK_ModStatsPreview.FromAutocannonLoadout(
                weaponDef, cannonProps, TWLK_ModStatsPreview.StockAutocannonLoadout(),
                cannon.fireMode);
            currentLoadout = new TWLK_AutocannonLoadout
            {
                barrel = cannon.barrelAttachment,
                feed = cannon.feedAttachment,
                sight = cannon.sightAttachment,
                grip = cannon.gripAttachment,
                special = cannon.specialAttachment,
                railKnife = cannon.railKnifeAttachment,
                muzzle = cannon.muzzleAttachment
            };
            loadout = new TWLK_AutocannonLoadout
            {
                barrel = cannon.barrelAttachment,
                feed = cannon.feedAttachment,
                sight = cannon.sightAttachment,
                grip = cannon.gripAttachment,
                special = cannon.specialAttachment,
                railKnife = cannon.railKnifeAttachment,
                muzzle = cannon.muzzleAttachment
            };
            laserSideRail = TWLK_CommonParts.IsSideLaser(loadout.special);
            statMode = TWLK_ModStatsPreview.DefaultStatMode(stockStats, (int)cannon.fireMode);
            visualDraft = cannon.visualAdjustment.Clone();
            foreach (TWLK_AutocannonAttachmentSlot slot in new[]
            {
                TWLK_AutocannonAttachmentSlot.Barrel, TWLK_AutocannonAttachmentSlot.Muzzle, TWLK_AutocannonAttachmentSlot.Feed, TWLK_AutocannonAttachmentSlot.Sight,
                TWLK_AutocannonAttachmentSlot.Grip, TWLK_AutocannonAttachmentSlot.Special
            })
            {

                enabledSlots.Add(slot);
                slotOptions[slot] = OptionsFor(slot);
            }
            attachmentLabel = TWLK_AutocannonAttachmentUtility.AttachmentLabel;
            attachmentDescription = TWLK_AutocannonAttachmentUtility.AttachmentDescription;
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
                TWLK_AutocannonAttachmentSlot slot = enabledSlots[i];
                string label = TWLK_Translation.Get("TWLK_AttachmentSlot_" + slot);
                if (TWLK_WeaponModificationUi.Button(
                    TWLK_WeaponModificationUi.TabRect(rect, i, enabledSlots.Count),
                    label, selectedSlot == slot) && selectedSlot != slot)
                {
                    selectedSlot = slot;
                    attachmentBrowser.ResetScroll();
                }
            }
        }

        private void DrawOptions(Rect rect)
        {
            string installed;
            switch (selectedSlot)
            {
                case TWLK_AutocannonAttachmentSlot.Muzzle: installed = currentLoadout.muzzle; break;
                case TWLK_AutocannonAttachmentSlot.Barrel: installed = currentLoadout.barrel; break;
                case TWLK_AutocannonAttachmentSlot.Feed: installed = currentLoadout.feed; break;
                case TWLK_AutocannonAttachmentSlot.Sight: installed = currentLoadout.sight; break;
                case TWLK_AutocannonAttachmentSlot.Grip: installed = currentLoadout.grip; break;
                default: installed = currentLoadout.special; break;
            }
            string[] options = OptionsFor(selectedSlot);
            if (selectedSlot == TWLK_AutocannonAttachmentSlot.Special)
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
                options = TWLK_CommonParts.OptionsForRail("Autocannon", loadout.barrel, laserSideRail);
                installed = TWLK_TacticalAttachments.ForRail(currentLoadout.special, currentLoadout.railKnife, laserSideRail);
            }
            attachmentBrowser.Draw(rect, SlotTitle(selectedSlot), options,
                SelectedAttachment(), installed,
                attachmentLabel,
                attachmentDescription,
                option => TWLK_ResearchProgression.IsLoadoutPartAvailable("Autocannon", option),
                TWLK_AutocannonAttachmentUtility.LockedReason,
                SetSelectedAttachment,
                selectedSlot == TWLK_AutocannonAttachmentSlot.Muzzle ? "Muzzle" : selectedSlot == TWLK_AutocannonAttachmentSlot.Sight ? "Sight" : null,
                id => TWLK_AttachmentThumbnails.For("Autocannon", id));
        }

        private void SetLaserRail(bool side)
        {
            if (laserSideRail == side) return;
            laserSideRail = side;
            // This button selects a browser, not a replacement attachment.
            attachmentBrowser.ResetScroll();
        }

        private void RefreshDraft()
        {
            // 模式进入 key：面板切档后数值必须跟着重算，否则显示与实际开火脱节。
            TWLK_LoadoutKey next = new TWLK_LoadoutKey(loadout.barrel, loadout.feed,
                loadout.sight, loadout.grip, loadout.special, (int)cannon.fireMode, muzzle: loadout.muzzle,
                visualKey: null, railKnife: loadout.railKnife);
            if (!draftResolved || !draftKey.Matches(next) || (Time.realtimeSinceStartup >= nextAvailabilityRefresh && cannon.parent.AllComps.OfType<ITWLK_WeaponEffectProvider>().Any()))
            {
                draftKey = next;
                draftResolved = true;
                draftStats = TWLK_ModStatsPreview.FromAutocannonLoadout(weaponDef, cannonProps, loadout, cannon.fireMode,
                    TWLK_WeaponEffects.EvaluatePreview(cannon.parent, TWLK_ModificationRequest.ForAutocannon(loadout), cannon.parent.GetComp<CompEquippable>()?.PrimaryVerb));
                installedStats = TWLK_ModStatsPreview.FromAutocannonLoadout(weaponDef, cannonProps, currentLoadout, cannon.fireMode,
                    TWLK_WeaponEffects.EvaluatePreview(cannon.parent, TWLK_ModificationRequest.ForAutocannon(currentLoadout), cannon.parent.GetComp<CompEquippable>()?.PrimaryVerb));
                stockStats = TWLK_ModStatsPreview.FromAutocannonLoadout(weaponDef, cannonProps, TWLK_ModStatsPreview.StockAutocannonLoadout(), cannon.fireMode,
                    TWLK_WeaponEffects.EvaluatePreview(cannon.parent, TWLK_ModificationRequest.ForAutocannon(TWLK_ModStatsPreview.StockAutocannonLoadout()), cannon.parent.GetComp<CompEquippable>()?.PrimaryVerb));
                draftCost = TWLK_AttachmentEconomy.CostForAutocannonChange(
                    currentLoadout.barrel, currentLoadout.feed, currentLoadout.sight,
                    currentLoadout.grip, currentLoadout.special,
                    loadout.barrel, loadout.feed, loadout.sight, loadout.grip, loadout.special,
                    currentLoadout.muzzle, loadout.muzzle, currentLoadout.railKnife, loadout.railKnife);
                costText = TWLK_AttachmentEconomy.FormatCost(draftCost);
                hasChange = !new TWLK_LoadoutKey(currentLoadout.barrel, currentLoadout.feed,
                    currentLoadout.sight, currentLoadout.grip, currentLoadout.special, (int)cannon.fireMode, muzzle: currentLoadout.muzzle,
                    visualKey: null, railKnife: currentLoadout.railKnife).Matches(next);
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
                    .GetWeaponLoadoutPresets(TWLK_WeaponLoadoutPresetUtility.AutocannonGroup).Count ?? 0;
            }
        }

        private bool AttachmentsUnlocked()
        {
            return TWLK_ResearchProgression.IsLoadoutPartAvailable("Autocannon", loadout.barrel) &&
                TWLK_ResearchProgression.IsLoadoutPartAvailable("Autocannon", loadout.feed) &&
                TWLK_AutocannonAttachmentUtility.IsAttachmentUnlocked(loadout.sight) &&
                TWLK_AutocannonAttachmentUtility.IsAttachmentUnlocked(loadout.grip) &&
                TWLK_AutocannonAttachmentUtility.IsAttachmentUnlocked(loadout.special) &&
                TWLK_AutocannonAttachmentUtility.IsAttachmentUnlocked(loadout.railKnife) &&
                TWLK_AutocannonAttachmentUtility.IsAttachmentUnlocked(loadout.muzzle);
        }

        private void DrawPreview(Rect rect)
        {
            // Texture composition is only needed after a loadout change, on a repaint.
            int density = TWLK_WeaponModificationUi.PreviewDensity("Autocannon", loadout.barrel, rect, previewZoom);
            if ((!previewResolved || draftPreview == null || previewDensity != density) && Event.current.type == EventType.Repaint)
            {
                draftPreview = TWLK_AutocannonAttachmentGraphics.PreviewTextureForDisplay(loadout, visualDraft, density);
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

            Current.Game?.GetComponent<TWLK_GameComponent>()?.SaveWeaponLoadoutPreset(
                presetGroup,
                presetNameBuffer,
                loadout.barrel,
                loadout.feed,
                loadout.sight,
                loadout.grip,
                loadout.special, loadout.muzzle, visualDraft, loadout.railKnife);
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

            TWLK_WeaponLoadoutPresetUtility.ApplyToDraft(preset, loadout);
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
                TWLK_WeaponLoadoutPresetUtility.AutocannonGroup,
                preset.presetName);
        }

        private string[] OptionsFor(TWLK_AutocannonAttachmentSlot slot)
        {
            return TWLK_AutocannonAttachmentUtility.UnlockedOptions(AllOptionsFor(slot));
        }

        private string[] AllOptionsFor(TWLK_AutocannonAttachmentSlot slot) =>
            TWLK_WeaponAttachmentProfiles.OptionsFor("Autocannon", (TWLK_BattleRifleAttachmentSlot)slot, loadout.barrel, loadout.grip, loadout.special);

        private void SetSelectedAttachment(string attachment)
        {
            switch (selectedSlot)
            {
                case TWLK_AutocannonAttachmentSlot.Muzzle:
                    loadout.muzzle = attachment;
                    break;
                case TWLK_AutocannonAttachmentSlot.Feed:
                    loadout.feed = attachment;
                    break;
                case TWLK_AutocannonAttachmentSlot.Sight:
                    loadout.sight = attachment;
                    break;
                case TWLK_AutocannonAttachmentSlot.Grip:
                    loadout.grip = attachment;
                    break;
                case TWLK_AutocannonAttachmentSlot.Special:
                    string oldTactical = loadout.special;
                    TWLK_TacticalAttachments.SelectForRail(ref loadout.special, ref loadout.railKnife, laserSideRail, attachment);
                    TWLK_TacticalAttachments.MigrateVisual(oldTactical, loadout.special, visualDraft);
                    break;
                default:
                    loadout.barrel = attachment;
                    if (TWLK_NewMuzzleParts.Valid("Autocannon", loadout.barrel, loadout.muzzle) == null)
                        loadout.muzzle = null;
                    break;
            }
            TWLK_ModificationValidation.NormalizeDraft(loadout);
        }

        private string SelectedAttachment()
        {
            switch (selectedSlot)
            {
                case TWLK_AutocannonAttachmentSlot.Muzzle:
                    return loadout.muzzle;
                case TWLK_AutocannonAttachmentSlot.Feed:
                    return loadout.feed;
                case TWLK_AutocannonAttachmentSlot.Sight:
                    return loadout.sight;
                case TWLK_AutocannonAttachmentSlot.Grip:
                    return loadout.grip;
                case TWLK_AutocannonAttachmentSlot.Special:
                    return TWLK_TacticalAttachments.ForRail(loadout.special, loadout.railKnife, laserSideRail);
                default:
                    return loadout.barrel;
            }
        }

        private static string SlotTitle(TWLK_AutocannonAttachmentSlot slot)
        {
            return TWLK_Translation.Format(
                "TWLK_AttachmentSlot_Title",
                TWLK_Translation.Get("TWLK_AttachmentSlot_" + slot));
        }
    }

    /// <summary>
    /// Composites every selected part into one 1024 canvas before RimWorld renders it.
    /// This gives attachments the exact same anchor, rotation and shoulder offset as the receiver.
    /// </summary>
    [StaticConstructorOnStartup]
    public static class TWLK_AutocannonAttachmentGraphics
    {
        private static readonly TWLK_WorldTextureCache Textures = new TWLK_WorldTextureCache("cannon|");
        private static readonly TWLK_BudgetCache<string, TWLK_SourceImage> Sources =
            new TWLK_BudgetCache<string, TWLK_SourceImage>(512, 64L * 1024 * 1024, TWLK_BudgetCache<string, TWLK_SourceImage>.SourceBytes);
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

        public static Graphic GraphicFor(Comp_TWLK_Autocannon cannon)
        {
            if (cannon == null || !UnityData.IsInMainThread)
            {
                return null;
            }

            bool drawingEquipment = TWLK_ModularWeaponGraphicContext.DrawingEquipment;
            string renderFeed = cannon.feedAttachment;
            int feedAlphaStep = drawingEquipment ? cannon.ReloadMagazineAlphaStep : 2;
            string reloadKey = feedAlphaStep == 2 ? string.Empty : "|reload-mag:" + feedAlphaStep;
            var memo = TWLK_WeaponGraphicMemo.For(cannon, new TWLK_LoadoutKey(
                cannon.barrelAttachment, renderFeed, cannon.sightAttachment,
                cannon.gripAttachment, cannon.specialAttachment, muzzle: cannon.muzzleAttachment,
                visualKey: cannon.visualAdjustment.Key + reloadKey, railKnife: cannon.railKnifeAttachment), null);
            Graphic remembered = drawingEquipment ? memo.Equipped : memo.Ground;
            if (remembered != null) return remembered;
            string key = (drawingEquipment ? "equipped|" : "ground|") + KeyFor(
                cannon.barrelAttachment,
                renderFeed,
                cannon.sightAttachment,
                cannon.gripAttachment,
                cannon.specialAttachment,
                cannon.muzzleAttachment, cannon.railKnifeAttachment) + "|" + cannon.visualAdjustment.Key;
            key += reloadKey;
            if (Graphics.TryGetValue(key, out Graphic graphic))
            {
                if (drawingEquipment) memo.Equipped = graphic; else memo.Ground = graphic;
                return graphic;
            }

            Texture2D combined = CombinedTexture(cannon,
                cannon.barrelAttachment,
                renderFeed,
                cannon.sightAttachment,
                cannon.gripAttachment,
                cannon.specialAttachment, cannon.muzzleAttachment, cannon.visualAdjustment,
                feedAlphaStep: feedAlphaStep, railKnife: cannon.railKnifeAttachment);
            if (combined == null)
            {
                return null;
            }

            float drawSize = drawingEquipment
                ? TWLK_AutocannonDraw.WeaponDrawSize
                : TWLK_AutocannonDraw.GroundWeaponDrawSize;
            // 用合成后纹理的实际纵横比设置 drawSize，消除枪口加装后的水平拉伸。
            // 旧做法：正方形 graphicSize + WidthFactor 硬编码 2f，与实际画布不匹配时拉伸。
            float texAspect = (float)combined.width / combined.height;
            Vector2 graphicSize = TWLK_AutocannonAuthorArt.HasCore(cannon.barrelAttachment)
                ? TWLK_AutocannonAuthorArt.GraphicSize(combined, drawSize)
                : new Vector2(drawSize * texAspect, drawSize);
            Shader shader = feedAlphaStep == 1
                ? ShaderDatabase.Transparent
                : ShaderDatabase.Cutout;
            graphic = TWLK_ResourceCaches.CreateGraphic(
                combined,
                shader,
                graphicSize,
                Color.white,
                Color.white);
            Graphics[key] = graphic;
            if (drawingEquipment) memo.Equipped = graphic; else memo.Ground = graphic;
            return graphic;
        }

        public static Texture2D PreviewTextureFor(TWLK_AutocannonLoadout loadout, TWLK_AttachmentVisualAdjustment visual = null)
            => PreviewTextureFor(loadout, visual, false);

        internal static Texture2D PreviewTextureFor(TWLK_AutocannonLoadout loadout,
            TWLK_AttachmentVisualAdjustment visual, bool cropPreview)
            => PreviewTextureForCore(loadout, visual, cropPreview, 0);

        internal static Texture2D PreviewTextureForDisplay(TWLK_AutocannonLoadout loadout,
            TWLK_AttachmentVisualAdjustment visual, int density)
            => PreviewTextureForCore(loadout, visual, true, Mathf.Clamp(density, 1, 4));

        internal static Texture2D PreviewTextureForCanvasDisplay(TWLK_AutocannonLoadout loadout,
            TWLK_AttachmentVisualAdjustment visual, int density)
            => PreviewTextureForCore(loadout, visual, false, Mathf.Clamp(density, 1, 4));

        private static Texture2D PreviewTextureForCore(TWLK_AutocannonLoadout loadout,
            TWLK_AttachmentVisualAdjustment visual, bool cropPreview, int density)
        {
            if (loadout == null || !UnityData.IsInMainThread)
            {
                return null;
            }

            int resolution = density > 0 ? density : TWLK_AttachmentResolution.Preview("Autocannon", loadout.barrel);
            string key = KeyFor(
                loadout.barrel,
                loadout.feed,
                loadout.sight,
                loadout.grip,
                loadout.special, loadout.muzzle, loadout.railKnife) + "|" + (visual?.Key ?? string.Empty) + (cropPreview ? "|crop" : "|canvas") + "|density:" + resolution;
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
                loadout.barrel,
                loadout.feed,
                loadout.sight,
                loadout.grip,
                loadout.special,
                loadout.muzzle,
                cachePreviewBounds: true, visual: visual, railKnife: loadout.railKnife, cropPreview: cropPreview);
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
            Comp_TWLK_Autocannon cannon, string barrel, string feed, string sight, string grip, string special, string muzzle,
            TWLK_AttachmentVisualAdjustment visual = null,
            Action<Color32[], int, int> beforeUpload = null,
            int feedAlphaStep = 2, string railKnife = null)
        {
            string key = KeyFor(barrel, feed, sight, grip, special, muzzle, railKnife) + "|" + (visual?.Key ?? string.Empty);
            if (feedAlphaStep < 2) key += "|reload-mag:" + feedAlphaStep;
            string cacheKey = "combined:" + key;
            if (Textures.TryGetValue(cacheKey, out Texture2D cached))
            {
                return cached;
            }

            Texture2D combined = CreateAdjustedTexture(
                barrel,
                feed,
                sight,
                grip,
                special,
                muzzle,
                cachePreviewBounds: false, visual: visual,
                beforeUpload: beforeUpload ?? (feedAlphaStep == 2 && TWLK_WeaponUiIcons.EagerWorldIcons
                    ? (Action<Color32[], int, int>)((pixels, width, height) =>
                        TWLK_WeaponUiIcons.RegisterFromWorld(cannon, pixels, width, height))
                    : null),
                feedAlphaStep: feedAlphaStep, railKnife: railKnife);
            if (combined != null)
            {
                Textures[cacheKey] = combined;
            }

            return combined;
        }

        internal static TWLK_AttachmentDragPreview CreateDragPreview(TWLK_AutocannonLoadout loadout,
            TWLK_AdjustableAttachment slot, TWLK_AttachmentVisualAdjustment visual)
        {
            using var resolutionScope = TWLK_AttachmentResolution.Enter((TWLK_WorkbenchSurface.Capturing ? TWLK_WorkbenchSurface.CaptureDensity : TWLK_AttachmentResolution.Preview("Autocannon", loadout.barrel)));
            return TWLK_AttachmentDragPreview.Build("Autocannon", loadout.barrel, loadout.sight, loadout.grip,
                loadout.special, loadout.muzzle, slot, visual,
                () => CreateAdjustedTexture(loadout.barrel, loadout.feed, loadout.sight, loadout.grip,
                    loadout.special, loadout.muzzle, true, visual, railKnife:loadout.railKnife), railKnife:loadout.railKnife);
        }

        private static Texture2D CreateCombinedTexture(string barrel,string feed,string sight,string grip,string special,string muzzle,bool cachePreviewBounds)
            => CreateAdjustedTexture(barrel,feed,sight,grip,special,muzzle,cachePreviewBounds,null);

        internal static bool TopAccessoriesOverlap(TWLK_AutocannonLoadout loadout, TWLK_AttachmentVisualAdjustment visual)
        {
            if (loadout == null || !TWLK_CommonSights.IsNew(loadout.sight)
                || !TWLK_CommonParts.IsNew(loadout.special) || TWLK_CommonParts.IsSideLaser(loadout.special)) return false;
            const string profile = "Autocannon";
            string barrel = loadout.barrel ?? TWLK_WeaponAttachmentProfiles.DefaultBarrel(profile);
            visual = visual ?? new TWLK_AttachmentVisualAdjustment();
            var core = TextureFor("receiver-optic", barrel);
            if (core == null) return false;
            var railA = TWLK_AttachmentPixels.Rail(profile, TWLK_AdjustableAttachment.Sight,
                visual.EffectiveRail(profile, TWLK_AdjustableAttachment.Sight, barrel, loadout.special),
                barrel, loadout.special, core.height, visual.RailX(TWLK_AdjustableAttachment.Sight), visual.RailY(TWLK_AdjustableAttachment.Sight));
            int ax = visual.EffectiveX(profile, TWLK_AdjustableAttachment.Sight, barrel, loadout.special)
                + TWLK_ExtensionRegistry.MountShiftX(profile, TWLK_AdjustableAttachment.Sight, barrel, false);
            var partA = TWLK_AttachmentPixels.Part(TextureFor(TextureFileName(loadout.sight), barrel),
                TWLK_AttachmentResolution.Pixels(ax), TWLK_AttachmentResolution.Pixels(
                    visual.EffectiveY(profile, TWLK_AdjustableAttachment.Sight, barrel, loadout.special)));
            var railB = TWLK_AttachmentPixels.Rail(profile, TWLK_AdjustableAttachment.Laser,
                visual.EffectiveRail(profile, TWLK_AdjustableAttachment.Laser, barrel, loadout.special),
                barrel, loadout.special, core.height, visual.RailX(TWLK_AdjustableAttachment.Laser), visual.RailY(TWLK_AdjustableAttachment.Laser));
            int bx = visual.EffectiveX(profile, TWLK_AdjustableAttachment.Laser, barrel, loadout.special)
                + TWLK_ExtensionRegistry.MountShiftX(profile, TWLK_AdjustableAttachment.Laser, barrel, false);
            var partB = TWLK_AttachmentPixels.Part(TextureFor(TextureFileName(loadout.special), barrel),
                TWLK_AttachmentResolution.Pixels(bx), TWLK_AttachmentResolution.Pixels(
                    visual.EffectiveY(profile, TWLK_AdjustableAttachment.Laser, barrel, loadout.special)));
            return TWLK_AutocannonAuthorArt.HasCore(barrel)
                ? TWLK_AutocannonAuthorArt.Overlap(railA, partA, railB, partB)
                : TWLK_AttachmentPixels.Overlap(railA, partA, railB, partB, core.width, core.height);
        }

        internal static Texture2D IconTextureFor(Comp_TWLK_Autocannon comp)
        {
            if (comp == null || !UnityData.IsInMainThread)
            {
                return null;
            }

            return CreateAdjustedTexture(
                comp.barrelAttachment,
                comp.feedAttachment,
                comp.sightAttachment,
                comp.gripAttachment,
                comp.specialAttachment,
                comp.muzzleAttachment,
                cachePreviewBounds: false,
                visual: comp.visualAdjustment,
                iconInstead: true, railKnife: comp.railKnifeAttachment);
        }

        // 预热用：出厂配置合成并上传，进图后台完成。2026-09-26 修正：出厂机炮实例
        // 的 barrel/feed 是字段初始值（DefaultBarrelAttachment／TenRoundMagazineAttachment），
        // 原先传全 null 的缓存键没有任何实例能命中，def 级预热等于白做。
        // 同一次合成顺带注册出厂图标（与 ForCannon 的键一致），消除选中后首个
        // verb 图标的独立全画布合成。
        internal static Texture2D StockTextureFor()
        {
            string barrel = Comp_TWLK_Autocannon.DefaultBarrelAttachment;
            string feed = Comp_TWLK_Autocannon.TenRoundMagazineAttachment;
            var visual = new TWLK_AttachmentVisualAdjustment();
            return CombinedTexture(null, barrel, feed, null, null, null, null, visual,
                (pixels, width, height) => TWLK_WeaponUiIcons.RegisterStockCannonIcon(
                    barrel, feed, visual, pixels, width, height));
        }

        private static Texture2D CreateAdjustedTexture(
            string barrel,
            string feed,
            string sight,
            string grip,
            string special,
            string muzzle,
            bool cachePreviewBounds,
            TWLK_AttachmentVisualAdjustment visual = null,
            bool iconInstead = false,
            Action<Color32[], int, int> beforeUpload = null,
            int feedAlphaStep = 2, string railKnife = null, bool cropPreview = false)
        {
            if (!UnityData.IsInMainThread)
            {
                return null;
            }

            barrel = barrel ?? TWLK_WeaponAttachmentProfiles.DefaultBarrel("Autocannon");
            bool authorCore = TWLK_AutocannonAuthorArt.HasCore(barrel);
            int resolution = TWLK_AttachmentResolution.Desired("Autocannon", barrel);
            if (authorCore && !cropPreview && TWLK_AttachmentResolution.Scale == 1 && resolution > 1)
                using (TWLK_AttachmentResolution.Enter(resolution))
                    return CreateAdjustedTexture(barrel, feed, sight, grip, special, muzzle,
                        cachePreviewBounds, visual, iconInstead, beforeUpload, feedAlphaStep, railKnife, cropPreview);
            // An omitted player state still needs the default rail's seating offset.
            TWLK_TacticalAttachments.NormalizeLegacy(ref special, ref railKnife);
            string sideLaser = TWLK_TacticalAttachments.Secondary(special);
            special = TWLK_TacticalAttachments.Primary(special);
            visual = visual ?? new TWLK_AttachmentVisualAdjustment();
            TWLK_SourceImage core = TextureFor(
                authorCore && !string.IsNullOrEmpty(sight) ? "receiver-optic" : "机炮本体", barrel);
            if (core == null)
            {
                return null;
            }

            using (var renderOrder = TWLK_AttachmentRenderOrder.Begin("Autocannon",barrel,sight,grip,TWLK_TacticalAttachments.CombineForRender(special,sideLaser),muzzle,visual))
            {
            TWLK_AttachmentDragPreview.BeginCanvas(core.width, core.height);
            Color32[] original = TWLK_AttachmentPixels.Rent(core.width * core.height);
            Color32[] pixels = original;
            int width = core.width, height = core.height;
            try
            {
            // 握把最底层，避免盖住机匣/弹匣/瞄具。
            if (!TWLK_CommonParts.IsNew(grip)) CompositeAttachment(pixels, grip, core.width, core.height, barrel: barrel);
            var modular = TWLK_ModularArt.Resolve("Autocannon",barrel,feed,visual,core);
            if(modular!=null) modular.Draw(pixels,core.width,core.height,Mathf.Clamp01(feedAlphaStep/2f));
            else
            {
            if (authorCore) CompositeAttachment(pixels, feed, core.width, core.height,
                Mathf.Clamp01(feedAlphaStep / 2f), barrel: barrel);
            CompositeAttachment(pixels, barrel, core.width, core.height, alphaMultiplier: 1f, barrel: barrel, withoutIron: !string.IsNullOrEmpty(sight));
            if (!authorCore) CompositeAttachment(pixels, feed, core.width, core.height,
                Mathf.Clamp01(feedAlphaStep / 2f), barrel: barrel);
            }
            if (!TWLK_CommonSights.IsNew(sight)) CompositeAttachment(pixels, sight, core.width, core.height, barrel: barrel);
            if (!TWLK_CommonParts.IsNew(special)) CompositeAttachment(pixels, special, core.width, core.height, barrel: barrel);
            // Socket parts stay behind the receiver; new clamps sit on the visible rail.
            if(modular==null) TWLK_AttachmentPixels.Composite(pixels, core.width, core.height, core);
            if(!string.IsNullOrEmpty(sight))TWLK_RailCompositor.Composite(pixels,core.width,core.height,"Autocannon",TWLK_AdjustableAttachment.Sight,visual?.EffectiveRail("Autocannon",TWLK_AdjustableAttachment.Sight,barrel,special)??TWLK_AttachmentRailMetadata.Default("Autocannon",TWLK_AdjustableAttachment.Sight,barrel,special),barrel,special,visual?.RailX(TWLK_AdjustableAttachment.Sight)??0,visual?.RailY(TWLK_AdjustableAttachment.Sight)??0);
            if(!string.IsNullOrEmpty(grip))TWLK_RailCompositor.Composite(pixels,core.width,core.height,"Autocannon",TWLK_AdjustableAttachment.Grip,visual?.EffectiveRail("Autocannon",TWLK_AdjustableAttachment.Grip,barrel,special)??TWLK_AttachmentRailMetadata.Default("Autocannon",TWLK_AdjustableAttachment.Grip,barrel,special),barrel,special,visual?.RailX(TWLK_AdjustableAttachment.Grip)??0,visual?.RailY(TWLK_AdjustableAttachment.Grip)??0);
            if(!string.IsNullOrEmpty(special))TWLK_RailCompositor.Composite(pixels,core.width,core.height,"Autocannon",TWLK_AdjustableAttachment.Laser,visual?.EffectiveRail("Autocannon",TWLK_AdjustableAttachment.Laser,barrel,special)??TWLK_AttachmentRailMetadata.Default("Autocannon",TWLK_AdjustableAttachment.Laser,barrel,special),barrel,special,visual?.RailX(TWLK_AdjustableAttachment.Laser)??0,visual?.RailY(TWLK_AdjustableAttachment.Laser)??0);
            if (TWLK_CommonSights.IsNew(sight)) CompositeFrontAttachment(pixels, sight, core.width, core.height, visual?.EffectiveY("Autocannon",TWLK_AdjustableAttachment.Sight,barrel,special)??0, visual?.EffectiveX("Autocannon",TWLK_AdjustableAttachment.Sight,barrel,special)??0, barrel: barrel);
            if (TWLK_CommonParts.IsNew(grip)) CompositeFrontAttachment(pixels, grip, core.width, core.height, visual?.EffectiveY("Autocannon",TWLK_AdjustableAttachment.Grip,barrel,special)??0, visual?.EffectiveX("Autocannon",TWLK_AdjustableAttachment.Grip,barrel,special)??0, barrel: barrel);
            if (TWLK_CommonParts.IsNew(special) && !TWLK_RailKnifeMounts.IsKnife(special)) CompositeFrontAttachment(pixels, special, core.width, core.height, visual?.EffectiveY("Autocannon",TWLK_AdjustableAttachment.Laser,barrel,special)??0, visual?.EffectiveX("Autocannon",TWLK_AdjustableAttachment.Laser,barrel,special)??0, barrel: barrel);
            TWLK_TacticalAttachments.CompositeSecondary(pixels, "Autocannon", barrel, sideLaser, visual, core.width, core.height);
            TWLK_MuzzleAttachments.CompositeAutocannon(ref pixels, ref width, height, barrel, muzzle, visual?.muzzleX ?? 0, visual?.muzzleY ?? 0);
            pixels = TWLK_RailKnifeMounts.CompositeKnife(pixels, "Autocannon", barrel, railKnife, visual, core.width, height, ref width);

            var barrelSource = modular!=null ? modular.Barrel : authorCore ? TWLK_ExtensionRegistry.Source("Autocannon",
                TWLK_ExtensionRegistry.AttachmentToken + barrel, barrel, !string.IsNullOrEmpty(sight)) : null;
            var feedSource = modular!=null ? modular.Feed : authorCore && TWLK_ExtensionRegistry.IsSlot(feed, TWLK_BattleRifleAttachmentSlot.Feed)
                ? TextureFor(TextureFileName(feed), barrel) : null;
            int feedPadding = authorCore ? TWLK_AutocannonAuthorArt.ContainFeed(
                ref pixels, ref width, ref height, feedSource, modular?.Body[1]??core, barrelSource,
                barrel, muzzle, original, Mathf.Clamp01(feedAlphaStep / 2f)) : 0;
            var authorBody = authorCore && renderOrder != null
                ? TWLK_AutocannonAuthorArt.CaptureBody(pixels, width, height, core, barrelSource,
                    barrel, muzzle, feedPadding) : null;
            if (modular!=null && authorBody!=null) authorBody.BodyRadius=1f;
            renderOrder?.Flush(pixels, width, height);
            if (cropPreview && TWLK_AttachmentDragPreview.Active == null && beforeUpload == null && authorBody == null)
                return TWLK_WeaponPreviewTexture.CreateOutlined(pixels, width, height, "Autocannon");
            int outlinePadding = authorBody != null
                ? TWLK_AutocannonAuthorArt.CompositeOutline(ref pixels, ref width, ref height, core, original, authorBody)
                : TWLK_VanillaTextureOutline.Composite(ref pixels, ref width, ref height, "Autocannon", original);
            outlinePadding += feedPadding;
            if (iconInstead)
            {
                return TWLK_WeaponUiIcons.CreateTexture(pixels, width, height);
            }
            beforeUpload?.Invoke(pixels, width, height);

            if (cropPreview && TWLK_AttachmentDragPreview.Active == null)
                return TWLK_WeaponPreviewTexture.Create(pixels, width, height, outlinePadding);

            Texture2D combined = new Texture2D(width, height, TextureFormat.RGBA32, false);
            // 合成缓冲可能来自 ≥ 长度的池块（消 LOH 分配）；块重载允许超长数组。
            combined.SetPixels32(0, 0, width, height, pixels);
            combined.filterMode = FilterMode.Bilinear;
            // 直接复用合成缓冲计算预览边界，上传后释放 CPU 副本。
            if (cachePreviewBounds)
                TWLK_WeaponModificationUi.RegisterPreviewTexCoords(combined, pixels);
            TWLK_VanillaTextureOutline.Register(combined, outlinePadding, width, height);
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
            string barrel, string feed, string sight, string grip, string special, string muzzle = null, string railKnife = null)
        {
            return TWLK_VanillaTextureOutline.CacheKey + "|" + (barrel ?? string.Empty) + "|" + (feed ?? string.Empty) + "|" +
                   (sight ?? string.Empty) + "|" + (grip ?? string.Empty) + "|" +
                   (special ?? string.Empty) + "|" + (muzzle ?? string.Empty) + "|knife:" + (railKnife ?? string.Empty);
        }

        internal static string TextureFileName(string attachmentDefName)
        {
            if (TWLK_ExtensionRegistry.Attachment(attachmentDefName) != null)
                return TWLK_ExtensionRegistry.AttachmentToken + attachmentDefName;
            if (TWLK_CommonAttachmentRemoval.IsRemoved(attachmentDefName)) return null;
            if (TWLK_CommonSights.IsNew(attachmentDefName)) return TWLK_CommonSights.Texture(attachmentDefName);
            if (TWLK_CommonParts.IsNew(attachmentDefName)) return TWLK_CommonParts.Texture(attachmentDefName);
            switch (attachmentDefName)
            {
                case TWLK_AutocannonAttachmentUtility.DefaultBarrelDefName:
                    return "机炮默认枪管";
                case TWLK_AutocannonAttachmentUtility.LongBarrelDefName:
                    return "机炮长炮管";
                case TWLK_AutocannonAttachmentUtility.ShortBarrelDefName:
                    return "机炮短炮管";
                case TWLK_AutocannonAttachmentUtility.RapidFireBarrelDefName:
                    return "机炮速射枪管";
                case TWLK_AutocannonAttachmentUtility.TenRoundMagazineDefName:
                    return "机炮10发弹匣";
                case TWLK_AutocannonAttachmentUtility.FifteenRoundMagazineDefName:
                    return "机炮15发弹匣";
                case TWLK_AutocannonAttachmentUtility.TwentyRoundMagazineDefName:
                    return "机炮20发弹匣";
                case TWLK_AutocannonAttachmentUtility.ThirtyRoundMagazineDefName:
                    return "机炮30发弹匣";
                case TWLK_AutocannonAttachmentUtility.FiftyRoundMagazineDefName:
                    return "机炮50发弹匣";
                case TWLK_AutocannonAttachmentUtility.QuickSightDefName:
                    return "机炮速瞄";
                case TWLK_AutocannonAttachmentUtility.QuickSightFireControlDefName:
                    return "机炮速瞄+火控";
                case TWLK_AutocannonAttachmentUtility.HoloSightDefName:
                    return "机炮全息瞄具";
                case TWLK_AutocannonAttachmentUtility.PrismSightDefName:
                    return "机炮棱镜瞄具";
                case TWLK_AutocannonAttachmentUtility.AdvancedGripDefName:
                    return "机炮高级握把";
                case TWLK_AutocannonAttachmentUtility.VerticalGripDefName:
                    return "机炮垂直握把";
                case TWLK_AutocannonAttachmentUtility.AngledGripDefName:
                    return "机炮斜角握把";
                case TWLK_AutocannonAttachmentUtility.FireControlLaserDefName:
                    return "机炮火控镭射";
                case TWLK_AutocannonAttachmentUtility.MultiLaserDefName:
                    return "机炮多功能镭射";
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

        // Preserve the existing six-parameter member for narrow Main merging.
        private static void CompositeAttachment(
            Color32[] target,
            string attachmentDefName,
            int width,
            int height,
            float alphaMultiplier = 1f, string barrel = null)
            => CompositeAttachment(target, attachmentDefName, width, height, alphaMultiplier, barrel, false);

        private static void CompositeAttachment(
            Color32[] target,
            string attachmentDefName,
            int width,
            int height,
            float alphaMultiplier, string barrel, bool withoutIron)
        {
            if (alphaMultiplier <= 0f) return;
            string fileName = TextureFileName(attachmentDefName);
            TWLK_SourceImage texture = fileName != null ? TextureFor(fileName, barrel, withoutIron) : null;
            if (LayerFitsCanvas(texture, width, height)
                || TWLK_AutocannonAuthorArt.AllowsOverflow(attachmentDefName, barrel) && TWLK_AutocannonAuthorArt.Usable(texture))
            {
                if (TWLK_AttachmentDragPreview.CapturePart(attachmentDefName, texture, 0, 0, behind: true)) return;
                TWLK_AttachmentPixels.Composite(
                    target, width, height, texture, alphaMultiplier: alphaMultiplier);
            }
        }

        private static void CompositeFrontAttachment(Color32[] pixels, string id, int width, int height, int downPixels = 0, int rightPixels = 0, string barrel = null)
        {
            if (id == null) return;
            if (TWLK_ExtensionRegistry.IsSlot(id, TWLK_BattleRifleAttachmentSlot.Sight) || TWLK_CommonSights.IsNew(id))
                rightPixels += TWLK_ExtensionRegistry.MountShiftX("Autocannon", TWLK_AdjustableAttachment.Sight, barrel, false);
            else if (TWLK_ExtensionRegistry.IsSlot(id, TWLK_BattleRifleAttachmentSlot.Grip) || Array.IndexOf(TWLK_CommonParts.Grips, id) > 0)
                rightPixels += TWLK_ExtensionRegistry.MountShiftX("Autocannon", TWLK_AdjustableAttachment.Grip, barrel, false);
            else if (TWLK_CommonParts.IsLaser(id))
                rightPixels += TWLK_ExtensionRegistry.MountShiftX("Autocannon", TWLK_AdjustableAttachment.Laser, barrel, TWLK_CommonParts.IsSideLaser(id));
            var layer = TextureFor(TextureFileName(id), barrel);
            if (!LayerFitsCanvas(layer, width, height)
                && !(TWLK_AutocannonAuthorArt.AllowsOverflow(id, barrel) && TWLK_AutocannonAuthorArt.Usable(layer))) return;
            rightPixels = TWLK_AttachmentResolution.Pixels(rightPixels);
            downPixels = TWLK_AttachmentResolution.Pixels(downPixels);
            if (TWLK_AttachmentDragPreview.CapturePart(id, layer, rightPixels, downPixels)) return;
            TWLK_AttachmentPixels.Composite(pixels, width, height, layer, downPixels, rightPixels, blend: true);
        }

        // 每次纹理 cache miss 都遍历一遍全部已加载 Mod 做 LINQ 匹配，
        // 而结果在整局游戏内不变，解析一次即可。
        private static ModContentPack ResolveModRoot()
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

        internal static TWLK_SourceImage TextureFor(string fileName)
            => TextureFor(fileName, null);

        internal static TWLK_SourceImage TextureFor(string fileName, string barrel, bool withoutIron = false)
        {
            barrel = barrel ?? TWLK_WeaponAttachmentProfiles.DefaultBarrel("Autocannon");
            if (fileName == "机炮本体" || fileName == "receiver" || fileName == "receiver-optic")
            {
                if (TWLK_AutocannonAuthorArt.HasCore(barrel))
                    return TWLK_ExtensionRegistry.BarrelCore("Autocannon", barrel, fileName == "receiver-optic");
                fileName = "机炮本体";
            }
            if (fileName != null && fileName.StartsWith("@", StringComparison.Ordinal))
                return TWLK_ExtensionRegistry.Source("Autocannon", fileName, barrel, withoutIron);
            if (fileName.NullOrEmpty())
            {
                return null;
            }

            if (Sources.TryGetValue(fileName, out TWLK_SourceImage source)) return TWLK_AttachmentResolution.For(source);

            string relativePath = Path.Combine(
                "Textures",
                "Things",
                "Item",
                "Equipment",
                "WeaponRanged",
                "Autocannon",
                fileName + ".png");
            ModContentPack mod = ResolveModRoot();
            string fullPath = mod != null ? Path.Combine(mod.RootDir, relativePath) : null;
            if (fullPath == null || !TWLK_PngSource.Exists(fullPath))
            {
                if (MissingTextureKeys.Add(fileName) && !warnedMissingRoot)
                {
                    warnedMissingRoot = true;
                    Log.Warning("[TWLK] 未找到机炮配件贴图：" + fileName);
                }

                return null;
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
                if (MissingTextureKeys.Add(fileName))
                {
                    Log.Warning("[TWLK] 读取机炮配件贴图失败：" + fileName + "\n" + ex);
                }
                return null;
            }

            if (TWLK_AttachmentLayerOffsets.TryGet("Autocannon/" + fileName, out int anchorX, out int anchorTop)
                && TWLK_CommonAttachmentWorldSize.DecodeCanvas("Autocannon", fileName, out int canvasWidth, out int canvasHeight))
                source = TWLK_PngSource.DecodedLayer(fullPath, decoded, ref decodedWidth, ref decodedHeight, anchorX, anchorTop, canvasWidth, canvasHeight);
            else source = TWLK_PngSource.DecodedLayer(fullPath, decoded, ref decodedWidth, ref decodedHeight);
            bool detailAnchor = TWLK_AttachmentLayerOffsets.TryGet("Autocannon/" + fileName, out int detailX, out int detailTop);
            bool detailCanvas = TWLK_CommonAttachmentWorldSize.DecodeCanvas("Autocannon", fileName, out int detailWidth, out int detailHeight);
            TWLK_AttachmentResolution.AttachOriginal(fullPath, source, decodedWidth, decodedHeight,
                detailAnchor ? detailX : 0, detailAnchor ? detailTop : 0,
                detailAnchor && detailCanvas ? detailWidth : decodedWidth,
                detailAnchor && detailCanvas ? detailHeight : decodedHeight);
            TWLK_AttachmentResolution.AttachDetail("Autocannon", fileName, fullPath, source);
            source = TWLK_SharedAttachmentSources.FixedWorldSize(fullPath, source);
            source = TWLK_CommonAttachmentWorldSize.Legacy("Autocannon", fileName, source);
            Sources[fileName] = source;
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
