// V2 baseline, with current faction attachment research separated from future weapon manufacture.
// Do not regenerate from the historical v2 proposal without retaining this mapping.
using System;
using System.Collections.Generic;
namespace TWLK
{
    public static class TWLK_ResearchProgression
    {
        public sealed class Part
        {
            public readonly string Research, Platform;
            public readonly int MaterialTier;
            public readonly bool FactionTechnologyPending;
            public Part(string research, string platform, int tier, bool pending)
            { Research=research; Platform=platform; MaterialTier=tier; FactionTechnologyPending=pending; }
        }
        private static readonly Dictionary<string, Part> Parts = new Dictionary<string, Part>(StringComparer.Ordinal)
        {
            { "TWLK_A55Attachment_Mag20", new Part("TWLK_Research_AdvancedWeapons", null, 0, false) },
            { "TWLK_AutocannonAttachment_DefaultBarrel", new Part("TWLK_Research_AutocannonWeapons", null, 0, false) },
            { "TWLK_AutocannonAttachment_TenRoundMagazine", new Part("TWLK_Research_AutocannonWeapons", null, 0, false) },
            { "TWLK_RifleAttachment_DefaultBarrel", new Part("TWLK_Research_MilitaryWeapons", null, 0, false) },
            { "TWLK_RifleAttachment_Mag20", new Part("TWLK_Research_MilitaryWeapons", null, 0, false) },
            { "TWLK_MGAttachment_DefaultBarrel", new Part("TWLK_Research_HeavyMilitaryWeapons", null, 0, false) },
            { "TWLK_MGAttachment_Box75", new Part("TWLK_Research_HeavyMilitaryWeapons", null, 0, false) },
            { "TWLK_ExtremeRookiePDW_Short", new Part("TWLK_Research_ModularParts", null, 0, false) },
            { "TWLK_ExtremeRookiePDW_Standard", new Part("TWLK_Research_ModularParts", null, 0, false) },
            { "TWLK_ExtremeRookiePDW_Mag30", new Part("TWLK_Research_ModularParts", null, 0, false) },
            { "TWLK_ExtremeRookieRifle_Short", new Part("TWLK_Research_ModularParts", null, 0, false) },
            { "TWLK_ExtremeRookieRifle_Standard", new Part("TWLK_Research_ModularParts", null, 0, false) },
            { "TWLK_ExtremeRookieRifle_Mag30", new Part("TWLK_Research_ModularParts", null, 0, false) },
            { "TWLK_FreedomRookiePDW_Standard", new Part("TWLK_Research_ModularParts", null, 0, false) },
            { "TWLK_FreedomRookiePDW_Mag30", new Part("TWLK_Research_ModularParts", null, 0, false) },
            { "TWLK_FreedomRookieRifle_Mag30", new Part("TWLK_Research_ModularParts", null, 0, false) },
            { "TWLK_MilitiaPDW_Short", new Part("TWLK_Research_ModularParts", "TWLK_Research_MilitiaWeapons", 0, false) },
            { "TWLK_MilitiaRifle_Short", new Part("TWLK_Research_ModularParts", "TWLK_Research_MilitiaWeapons", 0, false) },
            { "TWLK_MilitiaRifle_Standard", new Part("TWLK_Research_MilitiaWeapons", null, 0, false) },
            { "TWLK_MilitiaRifle_Mag30", new Part("TWLK_Research_MilitiaWeapons", null, 0, false) },
            { "TWLK_MilitiaRifle2_Short", new Part("TWLK_Research_ModularParts", "TWLK_Research_MilitiaWeapons", 0, false) },
            { "TWLK_MilitiaRifle2_Standard", new Part("TWLK_Research_MilitiaWeapons", null, 0, false) },
            { "TWLK_MilitiaRifle2_Mag30", new Part("TWLK_Research_MilitiaWeapons", null, 0, false) },
            { "TWLK_VolunteerRookiePDW_Standard", new Part("TWLK_Research_ModularParts", null, 0, false) },
            { "TWLK_VolunteerRookiePDW_Mag30", new Part("TWLK_Research_ModularParts", null, 0, false) },
            { "TWLK_VolunteerRookieRifle_Mag50", new Part("TWLK_Research_ModularParts", null, 0, false) },
            { "TWLK_CommonGrip_1", new Part("TWLK_Research_BasicSights", null, 0, false) },
            { "TWLK_MLOKRailKnife", new Part("TWLK_Research_BasicSights", null, 0, false) },
            { "TWLK_ExtremeRookiePDW_Mag20", new Part("TWLK_Research_ModularParts", null, 0, false) },
            { "TWLK_ExtremeRookieRifle_Mag20", new Part("TWLK_Research_ModularParts", null, 0, false) },
            { "TWLK_MilitiaPDW_Mag20", new Part("TWLK_Research_ModularParts", "TWLK_Research_MilitiaWeapons", 0, false) },
            { "TWLK_MilitiaRifle_Mag20", new Part("TWLK_Research_ModularParts", "TWLK_Research_MilitiaWeapons", 0, false) },
            { "TWLK_MilitiaRifle2_Mag20", new Part("TWLK_Research_ModularParts", "TWLK_Research_MilitiaWeapons", 0, false) },
            { "TWLK_MilitiaPDW_Standard", new Part("TWLK_Research_MilitiaWeapons", null, 0, false) },
            { "TWLK_MilitiaPDW_Mag30", new Part("TWLK_Research_MilitiaWeapons", null, 0, false) },
            { "TWLK_Muzzle_Brake_1", new Part("TWLK_Research_ModularParts", null, 0, false) },
            { "TWLK_Muzzle_Flash_1", new Part("TWLK_Research_ModularParts", null, 0, false) },
            { "TWLK_Muzzle_Suppressor_1", new Part("TWLK_Research_ModularParts", null, 0, false) },
            { "TWLK_AutocannonAttachment_ShortBarrel", new Part("TWLK_Research_ModularParts", "TWLK_Research_AutocannonWeapons", 0, false) },
            { "TWLK_RifleAttachment_UltraShortBarrel", new Part("TWLK_Research_ModularParts", "TWLK_Research_MilitaryWeapons", 0, false) },
            { "TWLK_MGAttachment_ShortBarrel", new Part("TWLK_Research_ModularParts", "TWLK_Research_HeavyMilitaryWeapons", 0, false) },
            { "TWLK_ExtremeRookiePDW_Long", new Part("TWLK_Research_ModularParts", null, 0, false) },
            { "TWLK_ExtremeRookieRifle_Long", new Part("TWLK_Research_ModularParts", null, 0, false) },
            { "TWLK_MilitiaPDW_Long", new Part("TWLK_Research_ModularParts", "TWLK_Research_MilitiaWeapons", 0, false) },
            { "TWLK_MilitiaRifle_Long", new Part("TWLK_Research_ModularParts", "TWLK_Research_MilitiaWeapons", 0, false) },
            { "TWLK_MilitiaRifle2_Long", new Part("TWLK_Research_ModularParts", "TWLK_Research_MilitiaWeapons", 0, false) },
            { "TWLK_CommonSight_Close_1", new Part("TWLK_Research_BasicSights", null, 0, false) },
            { "TWLK_CommonSight_Long_1", new Part("TWLK_Research_BasicSights", null, 0, false) },
            { "TWLK_CommonSight_Medium_1", new Part("TWLK_Research_BasicSights", null, 0, false) },
            { "TWLK_CommonLaser_1", new Part("TWLK_Research_BasicSights", null, 0, false) },
            { "TWLK_CommonLaser_1_Side", new Part("TWLK_Research_BasicSights", null, 0, false) },
            { "TWLK_ExtremeAdvancedPDW_Standard", new Part("TWLK_Research_MilitaryModular", null, 1, false) },
            { "TWLK_ExtremeAdvancedPDW_FeedStock", new Part("TWLK_Research_MilitaryModular", null, 1, false) },
            { "TWLK_ExtremeAdvancedRifle_Standard", new Part("TWLK_Research_MilitaryModular", null, 1, false) },
            { "TWLK_ExtremeAdvancedRifle_Mag20", new Part("TWLK_Research_MilitaryModular", null, 1, false) },
            { "TWLK_ExtremeStandardPDW_Standard", new Part("TWLK_Research_MilitaryModular", null, 1, false) },
            { "TWLK_ExtremeStandardPDW_FeedStock", new Part("TWLK_Research_MilitaryModular", null, 1, false) },
            { "TWLK_ExtremeStandardRifle_Standard", new Part("TWLK_Research_MilitaryModular", null, 1, false) },
            { "TWLK_ExtremeStandardRifle_Mag20", new Part("TWLK_Research_MilitaryModular", null, 1, false) },
            { "TWLK_FreedomStandardPDW_Standard", new Part("TWLK_Research_MilitaryModular", null, 1, false) },
            { "TWLK_FreedomStandardPDW_Mag40", new Part("TWLK_Research_MilitaryModular", null, 1, false) },
            { "TWLK_FreedomStandardRifle_Standard", new Part("TWLK_Research_MilitaryModular", null, 1, false) },
            { "TWLK_FreedomStandardRifle_Mag30", new Part("TWLK_Research_MilitaryModular", null, 1, false) },
            { "TWLK_VolunteerStandardRifle_Standard", new Part("TWLK_Research_MilitaryModular", null, 1, false) },
            { "TWLK_VolunteerStandardRifle_Mag30", new Part("TWLK_Research_MilitaryModular", null, 1, false) },
            { "TWLK_CommonGrip_2", new Part("TWLK_Research_MilitaryOptics", null, 1, false) },
            { "TWLK_AutocannonAttachment_FifteenRoundMagazine", new Part("TWLK_Research_MilitaryModular", "TWLK_Research_AutocannonWeapons", 1, false) },
            { "TWLK_RifleAttachment_Mag30", new Part("TWLK_Research_MilitaryModular", "TWLK_Research_MilitaryWeapons", 1, false) },
            { "TWLK_ExtremeAdvancedRifle_Mag10", new Part("TWLK_Research_MilitaryModular", null, 1, false) },
            { "TWLK_ExtremeRookiePDW_Mag40", new Part("TWLK_Research_MilitaryModular", null, 1, false) },
            { "TWLK_ExtremeRookieRifle_Mag40", new Part("TWLK_Research_MilitaryModular", null, 1, false) },
            { "TWLK_ExtremeStandardRifle_Mag10", new Part("TWLK_Research_MilitaryModular", null, 1, false) },
            { "TWLK_FreedomAdvancedRifle_Mag20", new Part("TWLK_Research_MilitaryModular", null, 1, false) },
            { "TWLK_FreedomRookiePDW_Mag20", new Part("TWLK_Research_MilitaryModular", null, 1, false) },
            { "TWLK_FreedomRookieRifle_Mag20", new Part("TWLK_Research_MilitaryModular", null, 1, false) },
            { "TWLK_FreedomStandardPDW_Mag25", new Part("TWLK_Research_MilitaryModular", null, 1, false) },
            { "TWLK_FreedomStandardRifle_Mag20", new Part("TWLK_Research_MilitaryModular", null, 1, false) },
            { "TWLK_MilitiaPDW_Mag40", new Part("TWLK_Research_MilitaryModular", "TWLK_Research_MilitiaWeapons", 1, false) },
            { "TWLK_MilitiaRifle_Mag40", new Part("TWLK_Research_MilitaryModular", "TWLK_Research_MilitiaWeapons", 1, false) },
            { "TWLK_MilitiaRifle2_Mag40", new Part("TWLK_Research_MilitaryModular", "TWLK_Research_MilitiaWeapons", 1, false) },
            { "TWLK_VolunteerAdvancedRifle_Mag20", new Part("TWLK_Research_MilitaryModular", null, 1, false) },
            { "TWLK_VolunteerRookiePDW_Mag20", new Part("TWLK_Research_MilitaryModular", null, 1, false) },
            { "TWLK_VolunteerRookieRifle_Mag30", new Part("TWLK_Research_MilitaryModular", null, 1, false) },
            { "TWLK_VolunteerStandardRifle_Mag20", new Part("TWLK_Research_MilitaryModular", null, 1, false) },
            { "TWLK_CommonSight_Close_2", new Part("TWLK_Research_MilitaryOptics", null, 1, false) },
            { "TWLK_CommonSight_Long_2", new Part("TWLK_Research_MilitaryOptics", null, 1, false) },
            { "TWLK_CommonSight_Medium_2", new Part("TWLK_Research_MilitaryOptics", null, 1, false) },
            { "TWLK_CommonLaser_2", new Part("TWLK_Research_MilitaryOptics", null, 1, false) },
            { "TWLK_CommonLaser_2_Side", new Part("TWLK_Research_MilitaryOptics", null, 1, false) },
            { "TWLK_Muzzle_Brake_2", new Part("TWLK_Research_MilitaryModular", null, 1, false) },
            { "TWLK_Muzzle_Flash_2", new Part("TWLK_Research_MilitaryModular", null, 1, false) },
            { "TWLK_Muzzle_Suppressor_2", new Part("TWLK_Research_MilitaryModular", null, 1, false) },
            { "TWLK_AutocannonAttachment_LongBarrel", new Part("TWLK_Research_MilitaryModular", "TWLK_Research_AutocannonWeapons", 1, false) },
            { "TWLK_RifleAttachment_LongBarrel", new Part("TWLK_Research_MilitaryModular", "TWLK_Research_MilitaryWeapons", 1, false) },
            { "TWLK_MGAttachment_LongBarrel", new Part("TWLK_Research_MilitaryModular", "TWLK_Research_HeavyMilitaryWeapons", 1, false) },
            { "TWLK_ExtremeAdvancedPDW_Short", new Part("TWLK_Research_MilitaryModular", null, 1, false) },
            { "TWLK_ExtremeAdvancedRifle_Short", new Part("TWLK_Research_MilitaryModular", null, 1, false) },
            { "TWLK_ExtremeStandardPDW_Short", new Part("TWLK_Research_MilitaryModular", null, 1, false) },
            { "TWLK_ExtremeStandardRifle_Short", new Part("TWLK_Research_MilitaryModular", null, 1, false) },
            { "TWLK_FreedomAdvancedRifle_Short", new Part("TWLK_Research_MilitaryModular", null, 1, false) },
            { "TWLK_FreedomRookiePDW_Short", new Part("TWLK_Research_MilitaryModular", null, 1, false) },
            { "TWLK_FreedomStandardPDW_Short", new Part("TWLK_Research_MilitaryModular", null, 1, false) },
            { "TWLK_FreedomStandardRifle_Short", new Part("TWLK_Research_MilitaryModular", null, 1, false) },
            { "TWLK_VolunteerAdvancedRifle_Short", new Part("TWLK_Research_MilitaryModular", null, 1, false) },
            { "TWLK_VolunteerRookiePDW_Short", new Part("TWLK_Research_MilitaryModular", null, 1, false) },
            { "TWLK_VolunteerStandardRifle_Short", new Part("TWLK_Research_MilitaryModular", null, 1, false) },
            { "TWLK_CommonGrip_3", new Part("TWLK_Research_AdvancedWeaponParts", null, 3, false) },
            { "TWLK_AutocannonAttachment_TwentyRoundMagazine", new Part("TWLK_Research_AdvancedModular", "TWLK_Research_AutocannonWeapons", 3, false) },
            { "TWLK_RifleAttachment_Mag40", new Part("TWLK_Research_AdvancedModular", "TWLK_Research_MilitaryWeapons", 3, false) },
            { "TWLK_MGAttachment_Box50", new Part("TWLK_Research_AdvancedModular", "TWLK_Research_HeavyMilitaryWeapons", 3, false) },
            { "TWLK_ExtremeAdvancedRifle_Mag30", new Part("TWLK_Research_AdvancedModular", null, 3, false) },
            { "TWLK_ExtremeStandardRifle_Mag30", new Part("TWLK_Research_AdvancedModular", null, 3, false) },
            { "TWLK_FreedomAdvancedRifle_Mag40", new Part("TWLK_Research_AdvancedModular", null, 3, false) },
            { "TWLK_FreedomRookiePDW_Mag50", new Part("TWLK_Research_AdvancedModular", null, 3, false) },
            { "TWLK_FreedomRookieRifle_Mag40", new Part("TWLK_Research_AdvancedModular", null, 3, false) },
            { "TWLK_FreedomStandardPDW_Mag55", new Part("TWLK_Research_AdvancedModular", null, 3, false) },
            { "TWLK_FreedomStandardRifle_Mag40", new Part("TWLK_Research_AdvancedModular", null, 3, false) },
            { "TWLK_VolunteerAdvancedRifle_Mag40", new Part("TWLK_Research_AdvancedModular", null, 3, false) },
            { "TWLK_VolunteerRookiePDW_Mag40", new Part("TWLK_Research_AdvancedModular", null, 3, false) },
            { "TWLK_VolunteerRookieRifle_Mag75", new Part("TWLK_Research_AdvancedModular", null, 3, false) },
            { "TWLK_VolunteerStandardRifle_Mag40", new Part("TWLK_Research_AdvancedModular", null, 3, false) },
            { "TWLK_CommonSight_Close_3", new Part("TWLK_Research_AdvancedWeaponParts", null, 3, false) },
            { "TWLK_CommonSight_Long_3", new Part("TWLK_Research_AdvancedWeaponParts", null, 3, false) },
            { "TWLK_CommonSight_Medium_3", new Part("TWLK_Research_AdvancedWeaponParts", null, 3, false) },
            { "TWLK_CommonLaser_5", new Part("TWLK_Research_AdvancedWeaponParts", null, 3, false) },
            { "TWLK_CommonLaser_5_Side", new Part("TWLK_Research_AdvancedWeaponParts", null, 3, false) },
            { "TWLK_Muzzle_Brake_3", new Part("TWLK_Research_AdvancedModular", null, 3, false) },
            { "TWLK_Muzzle_Flash_3", new Part("TWLK_Research_AdvancedModular", null, 3, false) },
            { "TWLK_Muzzle_Suppressor_3", new Part("TWLK_Research_AdvancedModular", null, 3, false) },
            { "TWLK_ExtremeAdvancedPDW_Long", new Part("TWLK_Research_AdvancedModular", null, 3, false) },
            { "TWLK_ExtremeAdvancedRifle_Long", new Part("TWLK_Research_AdvancedModular", null, 3, false) },
            { "TWLK_ExtremeStandardPDW_Long", new Part("TWLK_Research_AdvancedModular", null, 3, false) },
            { "TWLK_ExtremeStandardRifle_Long", new Part("TWLK_Research_AdvancedModular", null, 3, false) },
            { "TWLK_FreedomAdvancedRifle_Long", new Part("TWLK_Research_AdvancedModular", null, 3, false) },
            { "TWLK_FreedomRookiePDW_Long", new Part("TWLK_Research_AdvancedModular", null, 3, false) },
            { "TWLK_FreedomStandardPDW_Long", new Part("TWLK_Research_AdvancedModular", null, 3, false) },
            { "TWLK_FreedomStandardRifle_Long", new Part("TWLK_Research_AdvancedModular", null, 3, false) },
            { "TWLK_VolunteerAdvancedRifle_Long", new Part("TWLK_Research_AdvancedModular", null, 3, false) },
            { "TWLK_VolunteerRookiePDW_Long", new Part("TWLK_Research_AdvancedModular", null, 3, false) },
            { "TWLK_VolunteerStandardRifle_Long", new Part("TWLK_Research_AdvancedModular", null, 3, false) },
            { "TWLK_FreedomAdvancedRifle_Standard", new Part("TWLK_Research_ExperimentalWeapons", null, 4, false) },
            { "TWLK_FreedomAdvancedRifle_Mag30", new Part("TWLK_Research_ExperimentalWeapons", null, 4, false) },
            { "TWLK_VolunteerAdvancedRifle_Standard", new Part("TWLK_Research_ExperimentalWeapons", null, 4, false) },
            { "TWLK_VolunteerAdvancedRifle_Mag30", new Part("TWLK_Research_ExperimentalWeapons", null, 4, false) },
            { "TWLK_A55Attachment_Mag30", new Part("TWLK_Research_ExperimentalWeapons", "TWLK_Research_AdvancedWeapons", 4, false) },
            { "TWLK_AutocannonAttachment_RapidFireBarrel", new Part("TWLK_Research_ExperimentalWeapons", "TWLK_Research_AutocannonWeapons", 4, false) },
            { "TWLK_AutocannonAttachment_ThirtyRoundMagazine", new Part("TWLK_Research_ExperimentalWeapons", "TWLK_Research_AutocannonWeapons", 4, false) },
            { "TWLK_MGAttachment_Box100", new Part("TWLK_Research_ExperimentalWeapons", "TWLK_Research_HeavyMilitaryWeapons", 4, false) },
            { "TWLK_CommonSight_Close_4", new Part("TWLK_Research_ExperimentalOptics", null, 4, false) },
            { "TWLK_CommonSight_Long_4", new Part("TWLK_Research_ExperimentalOptics", null, 4, false) },
            { "TWLK_CommonSight_Medium_4", new Part("TWLK_Research_ExperimentalOptics", null, 4, false) },
            { "TWLK_CommonGrip_4", new Part("TWLK_Research_ExperimentalOptics", null, 4, false) },
            { "TWLK_CommonLaser_3", new Part("TWLK_Research_ExperimentalOptics", null, 4, false) },
            { "TWLK_CommonLaser_3_Side", new Part("TWLK_Research_ExperimentalOptics", null, 4, false) },
            { "TWLK_CommonSight_Close_5", new Part("TWLK_Research_ExperimentalOptics", null, 5, false) },
            { "TWLK_CommonSight_Long_5", new Part("TWLK_Research_ExperimentalOptics", null, 5, false) },
            { "TWLK_CommonSight_Medium_5", new Part("TWLK_Research_ExperimentalOptics", null, 5, false) },
            { "TWLK_CommonGrip_5", new Part("TWLK_Research_ExperimentalOptics", null, 5, false) },
            { "TWLK_CommonLaser_4", new Part("TWLK_Research_ExperimentalOptics", null, 5, false) },
            { "TWLK_CommonLaser_4_Side", new Part("TWLK_Research_ExperimentalOptics", null, 5, false) },
            { "TWLK_Muzzle_Brake_4", new Part("TWLK_Research_ExperimentalWeapons", null, 5, false) },
            { "TWLK_Muzzle_Flash_4", new Part("TWLK_Research_ExperimentalWeapons", null, 5, false) },
            { "TWLK_Muzzle_Suppressor_4", new Part("TWLK_Research_ExperimentalWeapons", null, 5, false) },
            { "TWLK_AutocannonAttachment_FiftyRoundMagazine", new Part("TWLK_Research_ExperimentalWeapons", "TWLK_Research_AutocannonWeapons", 5, false) },
        };
        private static readonly HashSet<string> Retired = new HashSet<string>(StringComparer.Ordinal)
        {
            "TWLK_Research_BasicWeapons",
            "TWLK_Research_BasicErgonomics",
            "TWLK_Research_PersonalDefense",
            "TWLK_Research_MilitaryErgonomics",
            "TWLK_Research_AdvancedErgonomics",
            "TWLK_Research_ExtremeWeapons",
            "TWLK_Research_VolunteerWeapons",
            "TWLK_Research_FreedomWeapons",
            "TWLK_Research_Ammo_FMJ",
            "TWLK_Research_Ammo_AP",
            "TWLK_Research_Ammo_HardCoreAP",
            "TWLK_Research_Ammo_Shot",
            "TWLK_Research_Ammo_HEAT",
            "TWLK_Research_Ammo_HESH",
            "TWLK_Research_AdvancedElectronics",

        };
        public static bool IsRetired(string id) => id != null && Retired.Contains(id);
        private static readonly Part FactionHighCapacityPlan = new Part("TWLK_Research_AdvancedModular", null, 3, false);
        public static bool TryPart(string id, out Part part)
        {
            part=null;
            if (id != null && Parts.TryGetValue(id, out part)) return true;
            if (TWLK_FactionMagazines.IsHighCapacityId(id))
            {
                part = FactionHighCapacityPlan;
                return true;
            }
            return false;
        }
        // Existing guns retain their installed/factory structure, including restoration.
        // Attachment research unlocks upgrades independently of future faction weapon manufacture.
        public static bool IsLoadoutPartAvailable(string profile, string id)
        {
            if (string.IsNullOrEmpty(id)) return true;
            return id == TWLK_WeaponAttachmentProfiles.DefaultBarrel(profile)
                || id == TWLK_WeaponAttachmentProfiles.DefaultFeed(profile)
                || TWLK_ResearchUnlocks.IsAttachmentUnlocked(id);
        }
    }
}
