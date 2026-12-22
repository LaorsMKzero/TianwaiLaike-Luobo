using System;

namespace TWLK
{
    internal static class TWLK_BackgroundPassionPreferences
    {
        internal static string[] Skills(string background)
        {
            switch (background)
            {
                case "TWLK_BG01_CivilianFactory": return new[] { "Social", "Cooking", "Plants" };
                case "TWLK_BG02_MilitaryLine": return new[] { "Shooting", "Melee", "Medicine" };
                case "TWLK_BG03_EmergencyAssembly": return new[] { "Shooting", "Medicine" };
                case "TWLK_BG06_EmbassyEvacuee": return new[] { "Social", "Crafting" };
                case "TWLK_BG08_RebelRescuer": return new[] { "Medicine", "Construction" };
                case "TWLK_BG09_SupplyDispatcher": return new[] { "Social", "Intellectual" };
                case "TWLK_BG10_FieldMedic": return new[] { "Medicine", "Crafting" };
                case "TWLK_BG11_IndependentResearcher": return new[] { "Intellectual", "Crafting" };
                case "TWLK_BG12_AgriculturalMaintainer": return new[] { "Plants", "Construction" };
                case "TWLK_BG13_RetiredGuard": return new[] { "Shooting", "Crafting" };
                case "TWLK_BG14_CommandDeserter": return new[] { "Shooting", "Social" };
                case "TWLK_BG15_RuinSearcher": return new[] { "Mining", "Intellectual" };
                case "TWLK_BG16_CommunityCoordinator": return new[] { "Social", "Cooking" };
                default: return Array.Empty<string>();
            }
        }
    }
}
