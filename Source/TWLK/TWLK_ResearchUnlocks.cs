using RimWorld;
using Verse;

namespace TWLK
{
    /// <summary>
    /// 新研究树：配件按研究节点直接解锁（不再用旧 1~5 配件链）。
    /// </summary>
    public static class TWLK_ResearchUnlocks
    {
        public const string BasicWeapons = "TWLK_Research_BasicWeapons";
        public const string BasicErgonomics = "TWLK_Research_BasicErgonomics";
        public const string PersonalDefense = "TWLK_Research_PersonalDefense";
        public const string ModularParts = "TWLK_Research_ModularParts";
        public const string BasicSights = "TWLK_Research_BasicSights";
        public const string MilitaryWeapons = "TWLK_Research_MilitaryWeapons";
        public const string MilitaryErgonomics = "TWLK_Research_MilitaryErgonomics";
        public const string MilitaryModular = "TWLK_Research_MilitaryModular";
        public const string HeavyMilitaryWeapons = "TWLK_Research_HeavyMilitaryWeapons";
        public const string AdvancedErgonomics = "TWLK_Research_AdvancedErgonomics";
        public const string AdvancedWeaponParts = "TWLK_Research_AdvancedWeaponParts";
        public const string AdvancedWeapons = "TWLK_Research_AdvancedWeapons";
        public const string AdvancedModular = "TWLK_Research_AdvancedModular";
        public const string AdvancedElectronics = "TWLK_Research_AdvancedElectronics";
        public const string ExperimentalWeapons = "TWLK_Research_ExperimentalWeapons";
        public const string MilitiaWeapons = "TWLK_Research_MilitiaWeapons";
        public const string ExtremeWeapons = "TWLK_Research_ExtremeWeapons";
        public const string VolunteerWeapons = "TWLK_Research_VolunteerWeapons";
        public const string FreedomWeapons = "TWLK_Research_FreedomWeapons";

        public static bool IsResearchFinished(string researchDefName)
        {
            if (string.IsNullOrEmpty(researchDefName))
            {
                return true;
            }

            ResearchProjectDef research =
                DefDatabase<ResearchProjectDef>.GetNamedSilentFail(researchDefName);
            if (research == null)
            {
                Log.WarningOnce("[TWLK] Missing research reference: " + researchDefName, researchDefName.GetHashCode());
                return false;
            }
            return research.IsFinished;
        }

        public static string LabelForResearch(string researchDefName)
        {
            if (string.IsNullOrEmpty(researchDefName))
            {
                return TWLK_Translation.Get("TWLK_Research_Unknown");
            }

            ResearchProjectDef research =
                DefDatabase<ResearchProjectDef>.GetNamedSilentFail(researchDefName);
            return research == null
                ? researchDefName
                : TWLK_Translation.DefLabel(research.defName, research.label);
        }

        /// <summary>
        /// 返回解锁该配件所需研究；null=无配件/始终可用。
        /// </summary>
        public static string ResearchForAttachment(string defName)
        {
            if (TWLK_ResearchProgression.TryPart(defName, out var planned)) return planned.Research;
            var extension = TWLK_ExtensionRegistry.Attachment(defName);
            if (extension != null) return extension.unlockResearch?.defName;
            if (TWLK_WeaponAttachmentProfiles.TryPart(defName, out var part)) return part.Research;
            if (string.IsNullOrEmpty(defName))
            {
                return null;
            }

            switch (defName)
            {
                // ----- 默认枪管 / 默认供弹（基础武器）-----
                case TWLK_BattleRifleAttachmentUtility.DefaultBarrelDefName:
                case TWLK_BattleRifleAttachmentUtility.Mag20DefName:
                case TWLK_AutocannonAttachmentUtility.DefaultBarrelDefName:
                case TWLK_AutocannonAttachmentUtility.TenRoundMagazineDefName:
                case TWLK_WeaponAttachmentProfiles.A55_Mag20:
                case TWLK_WeaponAttachmentProfiles.MG_DefaultBarrel:
                case TWLK_WeaponAttachmentProfiles.MG_Box75:
                    return BasicWeapons;

                // ----- 垂直握把 -----
                case TWLK_BattleRifleAttachmentUtility.VerticalGripDefName:
                case TWLK_AutocannonAttachmentUtility.VerticalGripDefName:
                case TWLK_WeaponAttachmentProfiles.A55_VerticalGrip:
                case TWLK_WeaponAttachmentProfiles.AK55_VerticalGrip:
                case TWLK_WeaponAttachmentProfiles.MG_VerticalGrip:
                    return BasicErgonomics;

                // ----- 短枪管 -----
                case TWLK_BattleRifleAttachmentUtility.UltraShortBarrelDefName:
                case TWLK_AutocannonAttachmentUtility.ShortBarrelDefName:
                case TWLK_WeaponAttachmentProfiles.MG_ShortBarrel:
                    return ModularParts;

                // ----- 全息 / 棱镜 -----
                case TWLK_BattleRifleAttachmentUtility.HoloSightDefName:
                case TWLK_BattleRifleAttachmentUtility.PrismSightDefName:
                case TWLK_AutocannonAttachmentUtility.HoloSightDefName:
                case TWLK_AutocannonAttachmentUtility.PrismSightDefName:
                case TWLK_WeaponAttachmentProfiles.A55_Holo:
                case TWLK_WeaponAttachmentProfiles.A55_Prism:
                case TWLK_WeaponAttachmentProfiles.AK55_Holo:
                case TWLK_WeaponAttachmentProfiles.AK55_Prism:
                case TWLK_WeaponAttachmentProfiles.MG_Holo:
                case TWLK_WeaponAttachmentProfiles.MG_Prism:
                    return BasicSights;

                // ----- 军用人机：30 匣 / 机炮 15 -----
                case TWLK_BattleRifleAttachmentUtility.Mag30DefName:
                case TWLK_AutocannonAttachmentUtility.FifteenRoundMagazineDefName:
                    return MilitaryErgonomics;

                // ----- 长枪管 -----
                case TWLK_BattleRifleAttachmentUtility.LongBarrelDefName:
                case TWLK_AutocannonAttachmentUtility.LongBarrelDefName:
                case TWLK_WeaponAttachmentProfiles.MG_LongBarrel:
                    return MilitaryModular;

                // ----- 先进人机：40 匣 / 机炮 20 / 拐角 / 机枪快匣 -----
                case TWLK_BattleRifleAttachmentUtility.Mag40DefName:
                case TWLK_AutocannonAttachmentUtility.TwentyRoundMagazineDefName:
                case TWLK_BattleRifleAttachmentUtility.AngledGripDefName:
                case TWLK_AutocannonAttachmentUtility.AngledGripDefName:
                case TWLK_WeaponAttachmentProfiles.A55_CornerGrip:
                case TWLK_WeaponAttachmentProfiles.AK55_CornerGrip:
                case TWLK_WeaponAttachmentProfiles.MG_CornerGrip:
                case TWLK_WeaponAttachmentProfiles.MG_Box50:
                    return AdvancedErgonomics;

                // ----- 先进武器配件：速瞄 / 火控镭射 -----
                case TWLK_AutocannonAttachmentUtility.QuickSightDefName:
                case TWLK_WeaponAttachmentProfiles.A55_Quick:
                case TWLK_BattleRifleAttachmentUtility.FireControlLaserDefName:
                case TWLK_AutocannonAttachmentUtility.FireControlLaserDefName:
                case TWLK_WeaponAttachmentProfiles.A55_FireLaser:
                case TWLK_WeaponAttachmentProfiles.AK55_FireLaser:
                case TWLK_WeaponAttachmentProfiles.MG_FireLaser:
                    return AdvancedWeaponParts;

                // ----- 先进模块：消音 / 速射 / 机炮 30 / A55 30 / 机枪 100 -----
                case TWLK_BattleRifleAttachmentUtility.SuppressorBarrelDefName:
                case TWLK_WeaponAttachmentProfiles.MG_Suppressor:
                case TWLK_AutocannonAttachmentUtility.RapidFireBarrelDefName:
                case TWLK_AutocannonAttachmentUtility.ThirtyRoundMagazineDefName:
                case TWLK_WeaponAttachmentProfiles.A55_Mag30:
                case TWLK_WeaponAttachmentProfiles.MG_Box100:
                    return AdvancedModular;

                // ----- 先进电子：科技握把 / 精准瞄具 -----
                case TWLK_BattleRifleAttachmentUtility.AdvancedGripDefName:
                case TWLK_AutocannonAttachmentUtility.AdvancedGripDefName:
                case TWLK_WeaponAttachmentProfiles.A55_TechGrip:
                case TWLK_WeaponAttachmentProfiles.AK55_TechGrip:
                case TWLK_WeaponAttachmentProfiles.MG_TechGrip:
                case TWLK_BattleRifleAttachmentUtility.PrecisionSightDefName:
                case TWLK_WeaponAttachmentProfiles.A55_Precision:
                case TWLK_WeaponAttachmentProfiles.AK55_Precision:
                case TWLK_WeaponAttachmentProfiles.MG_Precision:
                    return AdvancedElectronics;

                // ----- 实验：火控瞄具 / 多功能镭射 / 机炮 50 / 其余未列 -----
                case TWLK_BattleRifleAttachmentUtility.FireControlSightDefName:
                case TWLK_AutocannonAttachmentUtility.QuickSightFireControlDefName:
                case TWLK_WeaponAttachmentProfiles.A55_FireQuick:
                case TWLK_WeaponAttachmentProfiles.AK55_FireSight:
                case TWLK_WeaponAttachmentProfiles.MG_FireQuick:
                case TWLK_BattleRifleAttachmentUtility.MultiLaserDefName:
                case TWLK_AutocannonAttachmentUtility.MultiLaserDefName:
                case TWLK_WeaponAttachmentProfiles.A55_MultiLaser:
                case TWLK_WeaponAttachmentProfiles.AK55_MultiLaser:
                case TWLK_WeaponAttachmentProfiles.MG_MultiLaser:
                case TWLK_AutocannonAttachmentUtility.FiftyRoundMagazineDefName:
                case TWLK_WeaponAttachmentProfiles.A55_RedDot:
                    return ExperimentalWeapons;

                default:
                    return ExperimentalWeapons;
            }
        }

        public static bool IsAttachmentUnlocked(string defName)
        {
            if (TWLK_TacticalAttachments.TryPair(defName, out var top, out var side))
                return IsAttachmentUnlocked(top) && IsAttachmentUnlocked(side);
            if (TWLK_ResearchProgression.TryPart(defName, out var planned))
                return !planned.FactionTechnologyPending && IsResearchFinished(planned.Research)
                    && IsResearchFinished(planned.Platform);
            var extension = TWLK_ExtensionRegistry.Attachment(defName);
            if (extension != null) return extension.unlockResearch == null || extension.unlockResearch.IsFinished;
            if (TWLK_CommonAttachmentRemoval.IsRemoved(defName)) return false;
            return IsResearchFinished(ResearchForAttachment(defName));
        }

        public static string LockedReason(string defName)
        {
            if (TWLK_TacticalAttachments.TryPair(defName, out var top, out var side))
                return LockedReason(IsAttachmentUnlocked(top) ? side : top);
            if (TWLK_ResearchProgression.TryPart(defName, out var planned))
            {
                if (planned.FactionTechnologyPending)
                    return TWLK_Translation.Get("TWLK_Research_FactionTechnologyPending");
                if (!IsResearchFinished(planned.Platform))
                    return TWLK_Translation.Format("TWLK_Research_Required", LabelForResearch(planned.Platform));
            }
            string researchName = ResearchForAttachment(defName);
            return TWLK_Translation.Format(
                "TWLK_Research_Required", LabelForResearch(researchName));
        }
    }
}
