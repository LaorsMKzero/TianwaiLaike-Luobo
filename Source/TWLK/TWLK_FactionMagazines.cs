using System;
using System.Collections.Generic;
using Part = TWLK.TWLK_MilitiaPDW.Part;

namespace TWLK
{
    // Four feed roles for detachable faction platforms. Existing IDs/order are
    // retained for saved loadouts and queued jobs; the fourth role is appended.
    internal static class TWLK_FactionMagazines
    {
        internal const string HighSuffix = "_MagHighCapacity";
        private static readonly Dictionary<string, int> HighCapacities = new Dictionary<string, int>
        {
            ["ExtremeRookiePDW"] = 60, ["ExtremeRookieRifle"] = 60,
            ["ExtremeStandardRifle"] = 60, ["ExtremeAdvancedRifle"] = 60,
            ["VolunteerRookiePDW"] = 60, ["VolunteerRookieRifle"] = 100,
            ["VolunteerStandardRifle"] = 60, ["VolunteerAdvancedRifle"] = 75,
            ["FreedomRookiePDW"] = 60, ["FreedomRookieRifle"] = 60,
            ["FreedomStandardPDW"] = 80, ["FreedomStandardRifle"] = 60,
            ["FreedomAdvancedRifle"] = 60
        };

        internal static bool IsFactionProfile(string profile) => profile != null &&
            (HighCapacities.ContainsKey(profile) || profile == "ExtremeStandardPDW"
                || profile == "ExtremeAdvancedPDW" || profile == "FreedomAdvancedPDW");

        internal static bool IsHighCapacityId(string id)
        {
            if (id == null || !id.StartsWith("TWLK_", StringComparison.Ordinal)
                || !id.EndsWith(HighSuffix, StringComparison.Ordinal)) return false;
            string profile = id.Substring(5, id.Length - 5 - HighSuffix.Length);
            return HighCapacities.ContainsKey(profile);
        }

        internal static void CompleteFourTiers(string profile, string[][] options, Dictionary<string, Part> parts)
        {
            if (!HighCapacities.TryGetValue(profile, out int capacity)) return;
            string[] feeds = options[(int)TWLK_BattleRifleAttachmentSlot.Feed];
            if (feeds == null || feeds.Length != 3 || !parts.TryGetValue(feeds[0], out Part factory))
                throw new InvalidOperationException("Expected three existing feed roles for " + profile);
            string id = "TWLK_" + profile + HighSuffix;
            string[] expanded = new string[feeds.Length + 1];
            Array.Copy(feeds, expanded, feeds.Length); expanded[feeds.Length] = id;
            options[(int)TWLK_BattleRifleAttachmentSlot.Feed] = expanded;
            parts[id] = new Part("mag-highcapacity", TWLK_ResearchUnlocks.AdvancedModular,
                capacity: capacity, reload: factory.Reload + 1.4f, warmup: 1.2f);
        }
    }
}
