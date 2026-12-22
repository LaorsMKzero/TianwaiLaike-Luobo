using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;

namespace TWLK
{
    /// <summary>
    /// Per-weapon attachment catalogs for modular single-shot weapons.
    /// Battle rifle keeps legacy IDs; new guns use their own IDs + texture folders.
    /// </summary>
    public static class TWLK_WeaponAttachmentProfiles
    {
        public const string BattleRifle = "BattleRifle";
        public const string A55 = "A55";
        public const string AK55 = "AK55";
        public const string CombatMG = "CombatMG";
        public const string ExtremeRookiePDW = "ExtremeRookiePDW";
        public const string ExtremeRookieRifle = "ExtremeRookieRifle";

        // --- A55 ---
        public const string A55_Mag20 = "TWLK_A55Attachment_Mag20";
        public const string A55_Mag30 = "TWLK_A55Attachment_Mag30";
        public const string A55_RedDot = "TWLK_A55Attachment_RedDot";
        public const string A55_Holo = "TWLK_A55Attachment_Holo";
        public const string A55_Prism = "TWLK_A55Attachment_Prism";
        public const string A55_Quick = "TWLK_A55Attachment_Quick";
        public const string A55_FireQuick = "TWLK_A55Attachment_FireQuick";
        public const string A55_Precision = "TWLK_A55Attachment_Precision";
        public const string A55_VerticalGrip = "TWLK_A55Attachment_VerticalGrip";
        public const string A55_CornerGrip = "TWLK_A55Attachment_CornerGrip";
        public const string A55_TechGrip = "TWLK_A55Attachment_TechGrip";
        public const string A55_FireLaser = "TWLK_A55Attachment_FireLaser";
        public const string A55_MultiLaser = "TWLK_A55Attachment_MultiLaser";

        // --- AK55 ---
        public const string AK55_Holo = "TWLK_AK55Attachment_Holo";
        public const string AK55_Prism = "TWLK_AK55Attachment_Prism";
        public const string AK55_FireSight = "TWLK_AK55Attachment_FireSight";
        public const string AK55_Precision = "TWLK_AK55Attachment_Precision";
        public const string AK55_VerticalGrip = "TWLK_AK55Attachment_VerticalGrip";
        public const string AK55_CornerGrip = "TWLK_AK55Attachment_CornerGrip";
        public const string AK55_TechGrip = "TWLK_AK55Attachment_TechGrip";
        public const string AK55_FireLaser = "TWLK_AK55Attachment_FireLaser";
        public const string AK55_MultiLaser = "TWLK_AK55Attachment_MultiLaser";

        // --- 9P47 ---
        public const string MG_DefaultBarrel = "TWLK_MGAttachment_DefaultBarrel";
        public const string MG_LongBarrel = "TWLK_MGAttachment_LongBarrel";
        public const string MG_ShortBarrel = "TWLK_MGAttachment_ShortBarrel";
        public const string MG_Suppressor = "TWLK_MGAttachment_Suppressor";
        public const string MG_Holo = "TWLK_MGAttachment_Holo";
        public const string MG_Prism = "TWLK_MGAttachment_Prism";
        public const string MG_FireQuick = "TWLK_MGAttachment_FireQuick";
        public const string MG_Precision = "TWLK_MGAttachment_Precision";
        public const string MG_VerticalGrip = "TWLK_MGAttachment_VerticalGrip";
        public const string MG_CornerGrip = "TWLK_MGAttachment_CornerGrip";
        public const string MG_TechGrip = "TWLK_MGAttachment_TechGrip";
        public const string MG_FireLaser = "TWLK_MGAttachment_FireLaser";
        public const string MG_MultiLaser = "TWLK_MGAttachment_MultiLaser";
        // 弹箱：无贴图，仅改容量/装填。
        public const string MG_Box75 = "TWLK_MGAttachment_Box75";
        public const string MG_Box50 = "TWLK_MGAttachment_Box50";
        public const string MG_Box100 = "TWLK_MGAttachment_Box100";

        public static bool TryPart(string id, out TWLK_MilitiaPDW.Part part)
            => TWLK_ExtensionRegistry.TryPart(id, out part) || TWLK_NewMuzzleParts.TryGet(id, out part) || TWLK_CommonSights.TryGet(id, out part) || TWLK_CommonParts.TryGet(id, out part) || TWLK_MilitiaPDW.TryGet(id, out part) || TWLK_MilitiaRifles.TryGet(id, out part)
                || TWLK_ExtremeRookieAttachments.TryGet(id, out part)
                || TWLK_ExtremeServiceAttachments.TryGet(id, out part)
                || TWLK_FreedomAttachments.TryGet(id, out part)
                || TWLK_VolunteerAttachments.TryGet(id, out part);

        public static bool IsBuiltInProfile(string profile)
        {
            switch (profile)
            {
                case "BattleRifle": case "Autocannon": case "A55": case "AK55": case "CombatMG":
                case "MilitiaPDW": case "MilitiaRifle": case "MilitiaRifle2":
                case "ExtremeRookiePDW": case "ExtremeRookieRifle":
                case "ExtremeStandardPDW": case "ExtremeStandardRifle": case "ExtremeAdvancedPDW": case "ExtremeAdvancedRifle":
                case "FreedomRookiePDW": case "FreedomRookieRifle": case "FreedomStandardPDW": case "FreedomStandardRifle": case "FreedomAdvancedPDW": case "FreedomAdvancedRifle":
                case "VolunteerRookiePDW": case "VolunteerRookieRifle": case "VolunteerStandardRifle": case "VolunteerAdvancedRifle": return true;
                default: return false;
            }
        }
        public static bool IsKnownProfile(string profile) => IsBuiltInProfile(Normalize(profile)) || TWLK_ExtensionRegistry.WeaponProfile(profile) != null;

        public static string Normalize(string profile)
        {
            if (string.IsNullOrEmpty(profile))
            {
                return BattleRifle;
            }

            return profile;
        }

        public static string DisplayName(string profile)
        {
            var extension = TWLK_ExtensionRegistry.WeaponProfile(profile);
            if (extension != null) return extension.LabelCap;
            return TWLK_Translation.Get("TWLK_Profile_" + Normalize(profile));
        }

        public static string TextureFolder(string profile)
        {
            if (TWLK_ExtensionRegistry.WeaponProfile(profile) != null) return profile;
            if (profile == "CommonRails20260920" || profile == TWLK_CommonSights.ArtFolder || profile == TWLK_CommonParts.ArtFolder || profile == TWLK_NewMuzzleParts.ArtFolder) return profile;
            if (TWLK_FreedomAttachments.For(profile) != null) return profile;
            if (TWLK_VolunteerAttachments.For(profile) != null) return profile;
            if (TWLK_ExtremeServiceAttachments.For(profile) != null) return profile;
            if (TWLK_ExtremeRookieAttachments.For(profile) != null) return profile;
            if (TWLK_MilitiaRifles.For(profile) != null) return profile;
            if (profile == TWLK_MilitiaPDW.Profile) return TWLK_MilitiaPDW.Profile;
            switch (Normalize(profile))
            {
                case A55:
                    return "A55";
                case AK55:
                    return "AK55";
                case CombatMG:
                    return "CombatMG";
                default:
                    return "BattleRifle";
            }
        }

        public static string CoreTextureFile(string profile)
        {
            if (TWLK_ExtensionRegistry.WeaponProfile(profile) != null) return TWLK_ExtensionRegistry.ProfileToken + profile;
            if (TWLK_FreedomAttachments.For(profile) != null) return "receiver";
            if (TWLK_VolunteerAttachments.For(profile) != null) return "receiver";
            if (TWLK_ExtremeServiceAttachments.For(profile) != null) return "receiver";
            if (TWLK_ExtremeRookieAttachments.For(profile) != null) return "receiver";
            if (TWLK_MilitiaRifles.For(profile) != null) return "receiver";
            if (profile == TWLK_MilitiaPDW.Profile) return "receiver";
            switch (Normalize(profile))
            {
                case A55:
                    return "A55本体";
                case AK55:
                    return "AK55本体";
                case CombatMG:
                    return "格斗机枪本体";
                default:
                    return "战斗步枪本体";
            }
        }

        public static string DefaultBarrel(string profile)
        {
            if (profile == A55) return TWLK_AuthorWeaponArt.A55Standard;
            if (profile == "Autocannon") return TWLK_AutocannonAttachmentUtility.DefaultBarrelDefName;
            var extension = TWLK_ExtensionRegistry.WeaponProfile(profile);
            if (extension != null) return extension.defaultBarrel;
            if (TWLK_FreedomAttachments.For(profile) is TWLK_FreedomAttachments.Catalog freedom) return freedom.Id("Standard");
            if (TWLK_VolunteerAttachments.For(profile) is TWLK_VolunteerAttachments.Catalog volunteer) return volunteer.Id("Standard");
            if (TWLK_ExtremeServiceAttachments.For(profile) is TWLK_ExtremeServiceAttachments.Catalog service) return service.Id("Standard");
            if (TWLK_ExtremeRookieAttachments.For(profile) is TWLK_ExtremeRookieAttachments.Catalog rookie) return rookie.Id("Standard");
            if (TWLK_MilitiaRifles.For(profile) is TWLK_MilitiaRifles.Catalog catalog) return catalog.Id("Standard");
            if (profile == TWLK_MilitiaPDW.Profile) return TWLK_MilitiaPDW.Standard;
            switch (Normalize(profile))
            {
                case CombatMG:
                    return MG_DefaultBarrel;
                case AK55:
                    return "TWLK_AuthorArt_AK55_Standard";
                default:
                    return TWLK_BattleRifleAttachmentUtility.DefaultBarrelDefName;
            }
        }

        public static string DefaultFeed(string profile)
        {
            if (profile == "Autocannon") return TWLK_AutocannonAttachmentUtility.TenRoundMagazineDefName;
            var extension = TWLK_ExtensionRegistry.WeaponProfile(profile);
            if (extension != null) return extension.defaultFeed;
            if (TWLK_FreedomAttachments.For(profile) is TWLK_FreedomAttachments.Catalog freedom) return freedom.StockFeed;
            if (TWLK_VolunteerAttachments.For(profile) is TWLK_VolunteerAttachments.Catalog volunteer) return volunteer.StockFeed;
            if (TWLK_ExtremeServiceAttachments.For(profile) is TWLK_ExtremeServiceAttachments.Catalog service) return service.StockFeed;
            if (TWLK_ExtremeRookieAttachments.For(profile) is TWLK_ExtremeRookieAttachments.Catalog rookie) return rookie.Id("Mag30");
            if (TWLK_MilitiaRifles.For(profile) is TWLK_MilitiaRifles.Catalog catalog) return catalog.Id("Mag30");
            if (profile == TWLK_MilitiaPDW.Profile) return TWLK_MilitiaPDW.Mag30;
            switch (Normalize(profile))
            {
                case A55:
                    return A55_Mag20;
                case CombatMG:
                    return MG_Box75;
                case AK55:
                    return null;
                default:
                    return TWLK_BattleRifleAttachmentUtility.Mag20DefName;
            }
        }

        internal static string[] LegacyOptionsFor(string profile, TWLK_BattleRifleAttachmentSlot slot)
        {
            if (TWLK_FreedomAttachments.For(profile) is TWLK_FreedomAttachments.Catalog freedom) return freedom.OptionsFor(slot);
            if (TWLK_VolunteerAttachments.For(profile) is TWLK_VolunteerAttachments.Catalog volunteer) return volunteer.OptionsFor(slot);
            if (TWLK_ExtremeServiceAttachments.For(profile) is TWLK_ExtremeServiceAttachments.Catalog service) return service.OptionsFor(slot);
            if (TWLK_ExtremeRookieAttachments.For(profile) is TWLK_ExtremeRookieAttachments.Catalog rookie) return rookie.OptionsFor(slot);
            if (TWLK_MilitiaRifles.For(profile) is TWLK_MilitiaRifles.Catalog catalog) return catalog.OptionsFor(slot);
            if (profile == TWLK_MilitiaPDW.Profile) return TWLK_MilitiaPDW.OptionsFor(slot);
            switch (Normalize(profile))
            {
                case A55:
                    return A55Options(slot);
                case AK55:
                    return AK55Options(slot);
                case CombatMG:
                    return MGOptions(slot);
                default:
                    return TWLK_BattleRifleAttachmentUtility.OptionsFor(slot);
            }
        }

        private static readonly Dictionary<string, string[]> VisibleOptions = new Dictionary<string, string[]>();
        public static string[] OptionsFor(string profile, TWLK_BattleRifleAttachmentSlot slot) =>
            TWLK_ExtensionRegistry.AppendOptions(Normalize(profile), slot, LegacyVisibleOptionsFor(profile, slot));

        private static string[] LegacyVisibleOptionsFor(string profile, TWLK_BattleRifleAttachmentSlot slot)
        {
            if (slot == TWLK_BattleRifleAttachmentSlot.Stock) return TWLK_StockMount.FactoryOnly;
            if (!IsBuiltInProfile(Normalize(profile)))
            {
                var extension = TWLK_ExtensionRegistry.WeaponProfile(profile);
                if (extension?.inheritCoreCatalog == true)
                {
                    if (slot == TWLK_BattleRifleAttachmentSlot.Sight) return TWLK_CommonSights.OptionsFor(profile);
                    if (slot == TWLK_BattleRifleAttachmentSlot.Grip) return TWLK_CommonParts.Grips;
                    if (slot == TWLK_BattleRifleAttachmentSlot.Special) return TWLK_CommonParts.Lasers;
                }
                return new[] { (string)null };
            }
            if (profile == "Autocannon" && slot == TWLK_BattleRifleAttachmentSlot.Barrel) return TWLK_AutocannonAttachmentUtility.BarrelOptions;
            if (profile == "Autocannon" && slot == TWLK_BattleRifleAttachmentSlot.Feed) return TWLK_AutocannonAttachmentUtility.FeedOptions;
            if (slot == TWLK_BattleRifleAttachmentSlot.Sight) return TWLK_CommonSights.OptionsFor(profile);
            if (slot != TWLK_BattleRifleAttachmentSlot.Barrel && slot != TWLK_BattleRifleAttachmentSlot.Feed)
                return TWLK_CommonParts.OptionsFor(profile, slot);
            if (slot == TWLK_BattleRifleAttachmentSlot.Feed) return LegacyOptionsFor(profile, slot);
            string key = Normalize(profile) + "|" + slot;
            if (!VisibleOptions.TryGetValue(key, out string[] options))
            {
                var barrels = LegacyOptionsFor(profile, TWLK_BattleRifleAttachmentSlot.Barrel) ?? Array.Empty<string>();
                options = barrels.Where(id => !TWLK_CommonAttachmentRemoval.IsRemoved(id)).ToArray();
                VisibleOptions[key] = options;
            }
            return options;
        }

        public static string[] OptionsFor(string profile, TWLK_BattleRifleAttachmentSlot slot, string barrel, string grip = null, string special = null)
            => slot == TWLK_BattleRifleAttachmentSlot.Muzzle ? TWLK_NewMuzzleParts.OptionsFor(profile, barrel, grip, special)
                : TWLK_ExtensionRegistry.AppendOptions(Normalize(profile), slot, LegacyVisibleOptionsFor(profile, slot), barrel);

        // Compatibility catalog retains every previously valid entry,
        // including IDs hidden by the new menu presentation policy.
        internal static string[] RetainedOptionsFor(string profile, TWLK_BattleRifleAttachmentSlot slot, string barrel)
            => TWLK_ExtensionRegistry.AppendRetainedOptions(Normalize(profile), slot, LegacyVisibleOptionsFor(profile, slot), barrel);

        internal static void MigrateSuppressor(string profile, ref string barrel, ref string muzzle)
        {
            barrel = TWLK_AttachmentSelection.CanonicalId(profile, TWLK_BattleRifleAttachmentSlot.Barrel, barrel);
            if (TWLK_CommonAttachmentRemoval.IsRemoved(barrel)) barrel = DefaultBarrel(profile);
            muzzle = TWLK_NewMuzzleParts.Valid(profile, barrel, muzzle);
        }

        public static bool SlotEnabled(string profile, TWLK_BattleRifleAttachmentSlot slot)
        {
            string[] options = OptionsFor(profile, slot);
            if (options == null || options.Length == 0)
            {
                return false;
            }

            // Only null = no real attachment choices.
            if (options.Length == 1 && string.IsNullOrEmpty(options[0]))
            {
                return false;
            }

            return true;
        }

        public static string AttachmentLabel(string profile, string defName)
        {
            if (TWLK_TacticalAttachments.TryPair(defName, out var top, out var side)) return AttachmentLabel(profile, top) + " + " + AttachmentLabel(profile, side);
            var extension = TWLK_ExtensionRegistry.Attachment(defName);
            if (extension != null) return extension.LabelCap;
            if (string.IsNullOrEmpty(defName))
            {
                return TWLK_Translation.Get("TWLK_None");
            }

            return TWLK_Translation.Get("TWLK_AttachmentLabel_" + defName);
        }

        public static string AttachmentDescription(string profile, string defName)
        {
            var extension = TWLK_ExtensionRegistry.Attachment(defName);
            if (extension != null) return extension.description ?? string.Empty;
            if (string.IsNullOrEmpty(defName))
            {
                return TWLK_Translation.Get("TWLK_AttachmentDescription_None");
            }

            return TWLK_Translation.Get("TWLK_AttachmentDescription_" + defName);
        }

        public static string TextureFileName(string profile, string attachmentDefName)
        {
            if (TWLK_ExtensionRegistry.Attachment(attachmentDefName) != null)
                return TWLK_ExtensionRegistry.AttachmentToken + attachmentDefName;
            if (TWLK_CommonAttachmentRemoval.IsRemoved(attachmentDefName)) return null;
            if (TWLK_CommonSights.IsNew(attachmentDefName)) return TWLK_CommonSights.Texture(attachmentDefName);
            if (TWLK_CommonParts.IsNew(attachmentDefName)) return TWLK_CommonParts.Texture(attachmentDefName);
            if (TWLK_FreedomAttachments.For(profile) is TWLK_FreedomAttachments.Catalog freedom)
                return attachmentDefName != null && freedom.Parts.TryGetValue(attachmentDefName, out var freedomPart) ? freedomPart.Texture : null;
            if (TWLK_VolunteerAttachments.For(profile) is TWLK_VolunteerAttachments.Catalog volunteer)
                return attachmentDefName != null && volunteer.Parts.TryGetValue(attachmentDefName, out var volunteerPart) ? volunteerPart.Texture : null;
            if (TWLK_ExtremeServiceAttachments.For(profile) is TWLK_ExtremeServiceAttachments.Catalog service)
                return attachmentDefName != null && service.Parts.TryGetValue(attachmentDefName, out var servicePart) ? servicePart.Texture : null;
            if (TWLK_ExtremeRookieAttachments.For(profile) is TWLK_ExtremeRookieAttachments.Catalog rookie)
                return attachmentDefName != null && rookie.Parts.TryGetValue(attachmentDefName, out var rookiePart) ? rookiePart.Texture : null;
            attachmentDefName = TWLK_MilitiaPDW.CanonicalId(attachmentDefName);
            if (TWLK_MilitiaRifles.For(profile) is TWLK_MilitiaRifles.Catalog catalog)
                return attachmentDefName != null && catalog.Parts.TryGetValue(attachmentDefName, out var riflePart) ? riflePart.Texture : null;
            if (profile == TWLK_MilitiaPDW.Profile)
                return TWLK_MilitiaPDW.TryGet(attachmentDefName, out var part) ? part.Texture : null;
            if (string.IsNullOrEmpty(attachmentDefName))
            {
                return null;
            }

            switch (attachmentDefName)
            {
                case A55_Mag20:
                    return "A55 20发弹匣";
                case A55_Mag30:
                    return "A55 30发弹匣";
                case A55_RedDot:
                    return "A55 红点";
                case A55_Holo:
                    return "A55 全息";
                case A55_Prism:
                    return "A55棱镜瞄具";
                case A55_Quick:
                    return "A55 速瞄";
                case A55_FireQuick:
                    return "A55 火控速瞄";
                case A55_Precision:
                    return "A55 精准瞄具";
                case A55_VerticalGrip:
                    return "A55 垂直握把";
                case A55_CornerGrip:
                    return "A55 拐角握把";
                case A55_TechGrip:
                    return "A55 科技握把";
                case A55_FireLaser:
                    return "A55 火控镭射";
                case A55_MultiLaser:
                    return "A55 多功能镭射";
                case AK55_Holo:
                    return "AK55全息";
                case AK55_Prism:
                    return "AK55棱镜瞄具";
                case AK55_FireSight:
                    return "AK55火控瞄具";
                case AK55_Precision:
                    return "AK55高精瞄具";
                case AK55_VerticalGrip:
                    return "AK55垂直握把";
                case AK55_CornerGrip:
                    return "AK55拐角握把";
                case AK55_TechGrip:
                    return "AK55 科技握把";
                case AK55_FireLaser:
                    return "AK55火控镭射";
                case AK55_MultiLaser:
                    return "AK55多功能镭射";
                case MG_DefaultBarrel:
                    return "机枪标准枪管";
                case MG_LongBarrel:
                    return "机枪长枪管";
                case MG_ShortBarrel:
                    return "机枪短枪管";
                case MG_Suppressor:
                    return "机枪消音枪管";
                case MG_Holo:
                    return "格斗机枪全息";
                case MG_Prism:
                    return "格斗机枪棱镜瞄具";
                case MG_FireQuick:
                    return "格斗机枪火控速瞄";
                case MG_Precision:
                    return "格斗机枪高精度瞄具";
                case MG_VerticalGrip:
                    return "格斗机枪垂直握把";
                case MG_CornerGrip:
                    return "格斗机枪拐角握把";
                case MG_TechGrip:
                    return "格斗机枪科技握把";
                case MG_FireLaser:
                    return "格斗机枪火控镭射";
                case MG_MultiLaser:
                    return "格斗机枪多功能镭射";
                default:
                    // Battle rifle texture names are handled in the graphics class.
                    return null;
            }
        }

        public static int AttachmentTier(string defName)
        {
            if (TWLK_ResearchProgression.TryPart(defName, out var planned)) return planned.MaterialTier;
            if (TryPart(defName, out var part))
                return TWLK_AttachmentEconomy.TierForResearch(part.Research);
            if (string.IsNullOrEmpty(defName))
            {
                return 0;
            }

            switch (defName)
            {
                case A55_Mag20:
                case MG_DefaultBarrel:
                case MG_Box75:
                    return 1;
                case A55_RedDot:
                case A55_VerticalGrip:
                case AK55_Holo:
                case AK55_VerticalGrip:
                case MG_ShortBarrel:
                case MG_Holo:
                case MG_VerticalGrip:
                case MG_Box50:
                    return 2;
                case A55_Mag30:
                case A55_Holo:
                case A55_Prism:
                case A55_Quick:
                case A55_CornerGrip:
                case A55_FireLaser:
                case AK55_Prism:
                case AK55_CornerGrip:
                case AK55_FireLaser:
                case MG_LongBarrel:
                case MG_Prism:
                case MG_CornerGrip:
                case MG_FireLaser:
                    return 3;
                case A55_Precision:
                case A55_TechGrip:
                case AK55_Precision:
                case AK55_TechGrip:
                case MG_Suppressor:
                case MG_Precision:
                case MG_TechGrip:
                case MG_Box100:
                    return 4;
                // 火控速瞄为顶级瞄具
                case A55_FireQuick:
                case AK55_FireSight:
                case MG_FireQuick:
                case A55_MultiLaser:
                case AK55_MultiLaser:
                case MG_MultiLaser:
                    return 5;
                default:
                    return TWLK_BattleRifleAttachmentUtility.AttachmentTier(defName);
            }
        }

        public static int MagazineCapacity(string feedAttachment, int defaultCapacity)
        {
            if (TryPart(feedAttachment, out var part) && part.Capacity > 0) return part.Capacity;
            switch (feedAttachment)
            {
                case A55_Mag30:
                    return 30;
                case A55_Mag20:
                    return 20;
                case MG_Box75:
                    return 75;
                case MG_Box50:
                    return 50;
                case MG_Box100:
                    return 100;
                default:
                    return TWLK_BattleRifleAttachmentUtility.MagazineCapacity(
                        feedAttachment, defaultCapacity);
            }
        }

        public static float ReloadTimeSeconds(string feedAttachment, float defaultSeconds)
        {
            if (TryPart(feedAttachment, out var part) && part.Reload > 0) return part.Reload;
            switch (feedAttachment)
            {
                case A55_Mag30:
                    return 2.6f;
                case A55_Mag20:
                    return 2.0f;
                case MG_Box75:
                    return 6f;
                case MG_Box50:
                    return 3f;
                case MG_Box100:
                    return 10f;
                default:
                    return TWLK_BattleRifleAttachmentUtility.ReloadTimeSeconds(
                        feedAttachment, defaultSeconds);
            }
        }

        // 距离带：近 0–12 / 中 12–28 / 远 28+（格），中段对近远线性插值。
        public const float DistNearEnd = 12f;
        public const float DistFarStart = 28f;

        public static float RangeOffset(string barrel, string special = null, string muzzle = null)
        {
            if (TWLK_CommonAttachmentRemoval.IsRemoved(barrel)) barrel = null;
            muzzle = TWLK_NewMuzzleParts.IsNew(muzzle) ? muzzle : null;
            if (TWLK_CommonAttachmentRemoval.IsRemoved(special)) special = null;
            if (muzzle != null) return RangeOffset(barrel, special) + RangeOffset(muzzle);
            if (TryPart(barrel, out var part))
                return part.Range + (TryPart(special, out var accessory) ? accessory.Range : 0f);
            float offset = 0f;
            switch (barrel)
            {
                case MG_LongBarrel:
                    offset += 12f;
                    break;
                case MG_ShortBarrel:
                    offset -= 15f;
                    break;
                case MG_Suppressor:
                    offset += 3f;
                    break;
                case TWLK_BattleRifleAttachmentUtility.LongBarrelDefName:
                    offset += 14f;
                    break;
                case TWLK_BattleRifleAttachmentUtility.UltraShortBarrelDefName:
                    offset -= 16f;
                    break;
                case TWLK_BattleRifleAttachmentUtility.SuppressorBarrelDefName:
                    offset += 3f;
                    break;
            }

            // 火控镭射：加射程，不改精度。
            if (TWLK_ExtensionRegistry.TryPart(special, out var extensionSpecial)) offset += extensionSpecial.Range;
            if (special == A55_FireLaser ||
                special == AK55_FireLaser ||
                special == MG_FireLaser ||
                special == TWLK_BattleRifleAttachmentUtility.FireControlLaserDefName)
            {
                offset += 5f;
            }

            return offset;
        }

        // 有瞄准过程的档位使用瞄具倍率；压制档在Patch 侧保持固定暖机。
        // 瞄具、握把、战术镭射各自独立影响暖机时间。
        // 旧实现只在装到瞄具时才顺带读特殊槽，导致不装瞄具的枪丢掉镭射与握把收益。
        public static float WarmupFactor(string sight, string special)
            => WarmupFactor(sight, special, null);

        public static float WarmupFactor(string sight, string special, string grip)
        {
            float factor = SightWarmupFactor(sight) * SpecialWarmupFactor(special) * GripWarmupFactor(grip);
            return factor;
        }

        // 握把 2026-10-15 起只缩短开火前摇，不再改变射击冷却（射速只由枪管与消音器决定）。
        private static float GripWarmupFactor(string grip)
        {
            if (TWLK_CommonAttachmentRemoval.IsRemoved(grip)) return 1f;
            return TryPart(grip, out var part) ? part.Warmup : 1f;
        }

        // 战术镭射 2026-10-15 起正式接入（此前数值已登记但入口只读瞄具）。
        private static float SpecialWarmupFactor(string special)
        {
            if (TWLK_CommonAttachmentRemoval.IsRemoved(special)) return 1f;
            return TryPart(special, out var part) ? part.Warmup : 1f;
        }

        private static float SightWarmupFactor(string sight)
        {
            if (TWLK_CommonAttachmentRemoval.IsRemoved(sight)) return 1f;
            if (TryPart(sight, out var part)) return part.Warmup;
            switch (sight)
            {
                case A55_RedDot:
                case A55_Holo:
                case AK55_Holo:
                case MG_Holo:
                case TWLK_BattleRifleAttachmentUtility.HoloSightDefName:
                    return 0.92f;
                case A55_Quick:
                case A55_FireQuick:
                case AK55_FireSight:
                case MG_FireQuick:
                case TWLK_BattleRifleAttachmentUtility.FireControlSightDefName:
                    return 0.9f;
                default:
                    return 1f;
            }
        }

        // 发射后的冷却只由枪管与消音器决定。
        // 握把、弹匣、镭射、瞄具一律不参与：它们只影响开火前摇，不改变两次点射之间的档间节奏。
        public static float CooldownFactor(string barrel, string grip, string muzzle = null, string feed = null)
            => CooldownFactor(null, barrel, grip, muzzle, feed);

        public static float CooldownFactor(
            string profile, string barrel, string grip, string muzzle = null, string feed = null)
        {
            if (TWLK_CommonAttachmentRemoval.IsRemoved(barrel)) barrel = null;
            muzzle = TWLK_NewMuzzleParts.IsNew(muzzle) ? muzzle : null;
            float factor = 1f;
            // 消音器是唯一保留射速收益的枪口配件；制退器与消焰器 2026-10-15 起只提供精度。
            if (muzzle != null && TryPart(muzzle, out var muzzlePart))
                factor *= MuzzleCooldownFactor(muzzle, muzzlePart);
            if (TryPart(barrel, out var barrelPart)) factor *= barrelPart.Cooldown;
            else
            {
                switch (barrel)
                {
                    case MG_LongBarrel:
                    case TWLK_BattleRifleAttachmentUtility.LongBarrelDefName:
                        factor *= 1.1f;
                        break;
                    case MG_ShortBarrel:
                    case TWLK_BattleRifleAttachmentUtility.UltraShortBarrelDefName:
                        factor *= 0.9f;
                        break;
                    case MG_Suppressor:
                    case TWLK_BattleRifleAttachmentUtility.SuppressorBarrelDefName:
                        factor *= 0.97f;
                        break;
                }
            }

            return factor;
        }

        // 枪口配件中只有消音器影响冷却；制退器和消焰器的倍率恒为 1。
        private static float MuzzleCooldownFactor(string muzzle, TWLK_MilitiaPDW.Part part)
            => TWLK_NewMuzzleParts.IsSuppressor(muzzle) ? part.Cooldown : 1f;

        // 弹匣瞄准暖机：原厂容量不变；短匣 ×0.9；扩容档 ×1.1／1.15／1.2…
        // 新枪弹匣写在 Part.Warmup；旧 4 枪共用 DefName，必须按枪判断档位。
        public static float FeedWarmupFactor(string profile, string feed)
        {
            if (TWLK_CommonAttachmentRemoval.IsRemoved(feed)) feed = null;
            if (string.IsNullOrEmpty(feed)) return 1f;
            if (TryPart(feed, out var part)) return part.Warmup;
            switch (feed)
            {
                // XT7：原厂 20 发。
                case TWLK_BattleRifleAttachmentUtility.Mag20DefName:
                    return IsAk55(profile) ? 1.1f : IsA55(profile) ? 0.9f : 1f;
                case TWLK_BattleRifleAttachmentUtility.Mag30DefName:
                    return IsAk55(profile) ? 1.15f : 1.1f;
                case TWLK_BattleRifleAttachmentUtility.Mag40DefName:
                    return IsAk55(profile) ? 1.2f : 1.15f;
                case A55_Mag20:
                    return 0.9f;
                case A55_Mag30:
                    return 1.1f;
                case MG_Box50:
                    return 0.9f;
                case MG_Box75:
                    return 1f;
                case MG_Box100:
                    return 1.1f;
                default:
                    return 1f;
            }
        }

        private static bool IsA55(string profile) => profile == "A55";
        private static bool IsAk55(string profile) => profile == "AK55";

        public static float ArmorPenetrationFactor(string barrel, string muzzle = null)
        {
            if (TWLK_CommonAttachmentRemoval.IsRemoved(barrel)) barrel = null;
            muzzle = TWLK_NewMuzzleParts.IsNew(muzzle) ? muzzle : null;
            if (muzzle != null) return ArmorPenetrationFactor(barrel) * ArmorPenetrationFactor(muzzle);
            if (TryPart(barrel, out var part)) return part.Penetration;
            switch (barrel)
            {
                case MG_LongBarrel:
                case TWLK_BattleRifleAttachmentUtility.LongBarrelDefName:
                    return 1.18f;
                case MG_ShortBarrel:
                case TWLK_BattleRifleAttachmentUtility.UltraShortBarrelDefName:
                    return 0.82f;
                case MG_Suppressor:
                case TWLK_BattleRifleAttachmentUtility.SuppressorBarrelDefName:
                    return 1.06f;
                default:
                    return 1f;
            }
        }

        // 旧接口兼容：用中距系数。
        public static float AccuracyFactor(string barrel, string sight, string grip, string special, string muzzle = null)
        {
            return AccuracyAtDistance(barrel, sight, grip, special, 20f, muzzle);
        }

        public static float AccuracyAtDistance(
            string barrel, string sight, string grip, string special, float cells, string muzzle = null)
        {
            float near = 1f;
            float mid = 1f;
            float far = 1f;
            AccumulateDistanceBand(barrel, ref near, ref mid, ref far);
            AccumulateDistanceBand(muzzle, ref near, ref mid, ref far);
            AccumulateDistanceBand(sight, ref near, ref mid, ref far);
            AccumulateDistanceBand(grip, ref near, ref mid, ref far);
            AccumulateDistanceBand(special, ref near, ref mid, ref far);

            float blended = BlendDistanceBands(cells, near, mid, far);
            float existingAttachments = Mathf.Clamp(
                blended * TWLK_CommonParts.Accuracy(grip, cells) * TWLK_CommonParts.Accuracy(special, cells),
                0.25f, 1.5f);
            // Sights and muzzles are independent optical/muzzle stages. Applying
            // them after the legacy barrel/grip/laser cap preserves visible tier
            // differences even when the earlier attachments already reach 1.5.
            return existingAttachments * TWLK_CommonSights.Accuracy(sight, cells)
                * TWLK_NewMuzzleParts.Accuracy(muzzle, cells);
        }

        private static float BlendDistanceBands(float cells, float near, float mid, float far)
        {
            if (cells <= DistNearEnd)
            {
                float t = cells / DistNearEnd;
                return Mathf.Lerp(near, mid, t * 0.35f);
            }

            if (cells >= DistFarStart)
            {
                return far;
            }

            float u = (cells - DistNearEnd) / (DistFarStart - DistNearEnd);
            return Mathf.Lerp(mid, far, u);
        }

        private static void AccumulateDistanceBand(
            string defName, ref float near, ref float mid, ref float far)
        {
            if (TWLK_CommonAttachmentRemoval.IsRemoved(defName) || TWLK_CommonSights.IsNew(defName) || TWLK_CommonParts.IsNew(defName) || TWLK_NewMuzzleParts.IsNew(defName)) return;
            if (TryPart(defName, out var part))
            {
                near *= part.Near; mid *= part.Mid; far *= part.Far;
                return;
            }
            if (string.IsNullOrEmpty(defName))
            {
                return;
            }

            switch (defName)
            {
                // --- 枪管 ---
                // 优势区间必须看得出来：短管只强在近距；标准管均衡；长管中距最强、
                // 远距高于任何其他枪管但低于自己的中距。修改系数前请重新核算各距离区间。
                case MG_ShortBarrel:
                case TWLK_BattleRifleAttachmentUtility.UltraShortBarrelDefName:
                    near *= 1.22f;
                    mid *= 0.92f;
                    far *= 0.66f;
                    break;
                case MG_LongBarrel:
                case TWLK_BattleRifleAttachmentUtility.LongBarrelDefName:
                    near *= 0.86f;
                    mid *= 1.12f;
                    far *= 1.10f;
                    break;
                case MG_Suppressor:
                case TWLK_BattleRifleAttachmentUtility.SuppressorBarrelDefName:
                    near *= 1.04f;
                    mid *= 1.05f;
                    far *= 1.06f;
                    break;

                // --- 瞄具 ---
                case A55_RedDot:
                case A55_Holo:
                case AK55_Holo:
                case MG_Holo:
                case TWLK_BattleRifleAttachmentUtility.HoloSightDefName:
                    near *= 1.20f;
                    mid *= 1.08f;
                    far *= 1.05f;
                    break;
                case A55_Prism:
                case AK55_Prism:
                case MG_Prism:
                case TWLK_BattleRifleAttachmentUtility.PrismSightDefName:
                    near *= 0.80f;
                    mid *= 1.15f;
                    far *= 1.18f;
                    break;
                // 高精度：中远向，整体不超过火控速瞄
                case A55_Precision:
                case AK55_Precision:
                case MG_Precision:
                case TWLK_BattleRifleAttachmentUtility.PrecisionSightDefName:
                    near *= 1.04f;
                    mid *= 1.10f;
                    far *= 1.14f;
                    break;
                // 速瞄：全距小幅
                case A55_Quick:
                    near *= 1.06f;
                    mid *= 1.06f;
                    far *= 1.06f;
                    break;
                // 火控速瞄 / 火控瞄具：全距中幅（最高级瞄具）
                case A55_FireQuick:
                case AK55_FireSight:
                case MG_FireQuick:
                case TWLK_BattleRifleAttachmentUtility.FireControlSightDefName:
                    near *= 1.12f;
                    mid *= 1.14f;
                    far *= 1.16f;
                    break;

                // --- 握把 ---
                case A55_VerticalGrip:
                case AK55_VerticalGrip:
                case MG_VerticalGrip:
                case TWLK_BattleRifleAttachmentUtility.VerticalGripDefName:
                    near *= 1.00f;
                    mid *= 1.10f;
                    far *= 1.02f;
                    break;
                case A55_CornerGrip:
                case AK55_CornerGrip:
                case MG_CornerGrip:
                case TWLK_BattleRifleAttachmentUtility.AngledGripDefName:
                    near *= 1.18f;
                    mid *= 1.02f;
                    far *= 1.00f;
                    break;
                case A55_TechGrip:
                case AK55_TechGrip:
                case MG_TechGrip:
                case TWLK_BattleRifleAttachmentUtility.AdvancedGripDefName:
                    near *= 1.05f;
                    mid *= 1.05f;
                    far *= 1.05f;
                    break;

                // --- 特殊：火控镭射只加射程；多功能镭射加精度 ---
                case A55_MultiLaser:
                case AK55_MultiLaser:
                case MG_MultiLaser:
                case TWLK_BattleRifleAttachmentUtility.MultiLaserDefName:
                    near *= 1.06f;
                    mid *= 1.06f;
                    far *= 1.06f;
                    break;
            }
        }

        public static float ProjectileSpeedFactor(string barrel, string muzzle = null)
        {
            if (TWLK_CommonAttachmentRemoval.IsRemoved(barrel)) barrel = null;
            muzzle = TWLK_NewMuzzleParts.IsNew(muzzle) ? muzzle : null;
            if (muzzle != null) return ProjectileSpeedFactor(barrel) * ProjectileSpeedFactor(muzzle);
            if (TryPart(barrel, out var part)) return part.Speed;
            switch (barrel)
            {
                case MG_LongBarrel:
                case TWLK_BattleRifleAttachmentUtility.LongBarrelDefName:
                    return 1.08f;
                case MG_ShortBarrel:
                case TWLK_BattleRifleAttachmentUtility.UltraShortBarrelDefName:
                    return 0.94f;
                default:
                    return 1f;
            }
        }

        public static bool HasSuppressor(string barrel)
        {
            // Integral suppressors are separately represented by forceSuppressedSound.
            return TWLK_NewMuzzleParts.IsSuppressor(barrel);
        }

        private static string[] A55Options(TWLK_BattleRifleAttachmentSlot slot)
        {
            switch (slot)
            {
                case TWLK_BattleRifleAttachmentSlot.Feed:
                    return new[] { A55_Mag20, A55_Mag30 };
                case TWLK_BattleRifleAttachmentSlot.Sight:
                    // 低→高：红点(实验) / 全息·棱镜 / 速瞄 / 精准 / 火控速瞄
                    return new[]
                    {
                        null, A55_Holo, A55_Prism, A55_Quick,
                        A55_Precision, A55_FireQuick, A55_RedDot
                    };
                case TWLK_BattleRifleAttachmentSlot.Grip:
                    return new[] { null, A55_VerticalGrip, A55_CornerGrip, A55_TechGrip };
                case TWLK_BattleRifleAttachmentSlot.Special:
                    return new[] { null, A55_FireLaser, A55_MultiLaser };
                default:
                    return Array.Empty<string>();
            }
        }

        private static string[] AK55Options(TWLK_BattleRifleAttachmentSlot slot)
        {
            switch (slot)
            {
                case TWLK_BattleRifleAttachmentSlot.Sight:
                    return new[] { null, AK55_Holo, AK55_Prism, AK55_Precision, AK55_FireSight };
                case TWLK_BattleRifleAttachmentSlot.Grip:
                    return new[] { null, AK55_VerticalGrip, AK55_CornerGrip, AK55_TechGrip };
                case TWLK_BattleRifleAttachmentSlot.Special:
                    return new[] { null, AK55_FireLaser, AK55_MultiLaser };
                default:
                    return Array.Empty<string>();
            }
        }

        private static string[] MGOptions(TWLK_BattleRifleAttachmentSlot slot)
        {
            switch (slot)
            {
                case TWLK_BattleRifleAttachmentSlot.Barrel:
                    return new[] { MG_DefaultBarrel, MG_ShortBarrel, MG_LongBarrel, MG_Suppressor };
                case TWLK_BattleRifleAttachmentSlot.Feed:
                    // 默认75 → 快匣50 → 大匣100
                    return new[] { MG_Box75, MG_Box50, MG_Box100 };
                case TWLK_BattleRifleAttachmentSlot.Sight:
                    return new[] { null, MG_Holo, MG_Prism, MG_Precision, MG_FireQuick };
                case TWLK_BattleRifleAttachmentSlot.Grip:
                    return new[] { null, MG_VerticalGrip, MG_CornerGrip, MG_TechGrip };
                case TWLK_BattleRifleAttachmentSlot.Special:
                    return new[] { null, MG_FireLaser, MG_MultiLaser };
                default:
                    return Array.Empty<string>();
            }
        }
    }
}
