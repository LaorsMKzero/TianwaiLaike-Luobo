using System;
using System.Collections.Generic;
using Part = TWLK.TWLK_MilitiaPDW.Part;

namespace TWLK
{
    // XT7/9A47 establish barrel and magazine tradeoffs. Scale those tradeoffs
    // to each lighter weapon; rail accessories remain shared with the old guns.
    public static class TWLK_NewWeaponBalance
    {
        private static readonly Dictionary<string, Part> Parts = new Dictionary<string, Part>
        {
            // TA100: compact close-defense weapon, limited long-range conversion.
            ["MilitiaPDW_Standard"] = new Part("barrel-standard", TWLK_ResearchUnlocks.PersonalDefense),
            ["MilitiaPDW_Short"] = new Part("barrel-short", TWLK_ResearchUnlocks.BasicWeapons, near:1.14f, mid:.96f, far:.78f, range:-4, cooldown:.9f, penetration:.90f, speed:.94f, muzzlePixels:-28),
            ["MilitiaPDW_Long"] = new Part("barrel-long", TWLK_ResearchUnlocks.ModularParts, near:.88f, mid:1.06f, far:1.16f, range:7, cooldown:1.1f, penetration:1.12f, speed:1.06f, muzzlePixels:139),
            ["MilitiaPDW_Suppressed"] = new Part("barrel-suppressed", TWLK_ResearchUnlocks.MilitaryModular, near:1.04f, mid:1.05f, far:1.06f, range:3, cooldown:.97f, penetration:1.06f, muzzlePixels:240.1666667f),
            ["MilitiaPDW_Mag20"] = new Part("mag20", TWLK_ResearchUnlocks.BasicErgonomics, capacity:20, reload:1.0f, warmup:.9f),
            ["MilitiaPDW_Mag30"] = new Part("mag30", TWLK_ResearchUnlocks.PersonalDefense, capacity:30, reload:2f),
            ["MilitiaPDW_Mag40"] = new Part("mag40", TWLK_ResearchUnlocks.MilitaryErgonomics, capacity:40, reload:2.5f, warmup:1.1f),

            // A5-Znt: general-purpose bullpup, moderate handling/ballistics exchange.
            ["MilitiaRifle_Standard"] = new Part("barrel-standard", TWLK_ResearchUnlocks.BasicWeapons),
            ["MilitiaRifle_Short"] = new Part("barrel-short", TWLK_ResearchUnlocks.BasicWeapons, near:1.14f, mid:.96f, far:.78f, range:-6, cooldown:.9f, penetration:.90f, speed:.94f),
            ["MilitiaRifle_Long"] = new Part("barrel-long", TWLK_ResearchUnlocks.ModularParts, near:.88f, mid:1.08f, far:1.18f, range:10, cooldown:1.1f, penetration:1.16f, speed:1.08f),
            ["MilitiaRifle_Suppressed"] = new Part("barrel-suppressed", TWLK_ResearchUnlocks.MilitaryModular, near:1.04f, mid:1.05f, far:1.06f, range:3, cooldown:.97f, penetration:1.06f),
            ["MilitiaRifle_Mag20"] = new Part("mag20", TWLK_ResearchUnlocks.BasicErgonomics, capacity:20, reload:1.2f, warmup:.9f),
            ["MilitiaRifle_Mag30"] = new Part("mag30", TWLK_ResearchUnlocks.BasicWeapons, capacity:30, reload:2.4f),
            ["MilitiaRifle_Mag40"] = new Part("mag40", TWLK_ResearchUnlocks.MilitaryErgonomics, capacity:40, reload:3f, warmup:1.1f),

            // A74: longer barrel and supporting-fire role; drum has the longest reload.
            ["MilitiaRifle2_Standard"] = new Part("barrel-standard", TWLK_ResearchUnlocks.BasicWeapons),
            ["MilitiaRifle2_Short"] = new Part("barrel-short", TWLK_ResearchUnlocks.BasicWeapons, near:1.18f, mid:.95f, far:.74f, range:-8, cooldown:.9f, penetration:.86f, speed:.92f),
            ["MilitiaRifle2_Long"] = new Part("barrel-long", TWLK_ResearchUnlocks.ModularParts, near:.82f, mid:1.08f, far:1.22f, range:10, cooldown:1.1f, penetration:1.18f, speed:1.08f),
            ["MilitiaRifle2_Suppressed"] = new Part("barrel-suppressed", TWLK_ResearchUnlocks.MilitaryModular, near:1.04f, mid:1.05f, far:1.06f, range:3, cooldown:.97f, penetration:1.06f),
            ["MilitiaRifle2_Mag20"] = new Part("mag20", TWLK_ResearchUnlocks.BasicErgonomics, capacity:20, reload:1.3f, warmup:.9f),
            ["MilitiaRifle2_Mag30"] = new Part("mag30", TWLK_ResearchUnlocks.BasicWeapons, capacity:30, reload:2.6f),
            ["MilitiaRifle2_Mag40"] = new Part("mag40", TWLK_ResearchUnlocks.MilitaryErgonomics, capacity:100, reload:3.5f, warmup:1.1f),

            // Fixed-grip PDW: smaller barrel changes around its already compact layout.
            ["ExtremeRookiePDW_Standard"] = new Part("barrel-standard", TWLK_ResearchUnlocks.BasicWeapons),
            ["ExtremeRookiePDW_Short"] = new Part("barrel-short", TWLK_ResearchUnlocks.BasicWeapons, near:1.10f, mid:.97f, far:.82f, range:-4, cooldown:.9f, penetration:.92f, speed:.95f),
            ["ExtremeRookiePDW_Long"] = new Part("barrel-long", TWLK_ResearchUnlocks.ModularParts, near:.92f, mid:1.06f, far:1.14f, range:6, cooldown:1.1f, penetration:1.10f, speed:1.05f),
            ["ExtremeRookiePDW_Suppressed"] = new Part("barrel-suppressed", TWLK_ResearchUnlocks.MilitaryModular, near:1.04f, mid:1.05f, far:1.06f, range:3, cooldown:.97f, penetration:1.06f),
            ["ExtremeRookiePDW_Mag20"] = new Part("mag20", TWLK_ResearchUnlocks.BasicErgonomics, capacity:20, reload:1.05f, warmup:.9f),
            ["ExtremeRookiePDW_Mag30"] = new Part("mag30", TWLK_ResearchUnlocks.BasicWeapons, capacity:30, reload:2.1f),
            ["ExtremeRookiePDW_Mag40"] = new Part("mag40", TWLK_ResearchUnlocks.MilitaryErgonomics, capacity:40, reload:2.6f, warmup:1.1f),

            // Rookie bullpup rifle: compact medium-range rifle, below the old battle rifle.
            ["ExtremeRookieRifle_Standard"] = new Part("barrel-standard", TWLK_ResearchUnlocks.BasicWeapons),
            ["ExtremeRookieRifle_Short"] = new Part("barrel-short", TWLK_ResearchUnlocks.BasicWeapons, near:1.12f, mid:.96f, far:.78f, range:-6, cooldown:.9f, penetration:.90f, speed:.94f),
            ["ExtremeRookieRifle_Long"] = new Part("barrel-long", TWLK_ResearchUnlocks.ModularParts, near:.90f, mid:1.08f, far:1.18f, range:9, cooldown:1.1f, penetration:1.16f, speed:1.07f),
            ["ExtremeRookieRifle_Suppressed"] = new Part("barrel-suppressed", TWLK_ResearchUnlocks.MilitaryModular, near:1.04f, mid:1.05f, far:1.06f, range:3, cooldown:.97f, penetration:1.06f),
            ["ExtremeRookieRifle_Mag20"] = new Part("mag20", TWLK_ResearchUnlocks.BasicErgonomics, capacity:20, reload:1.2f, warmup:.9f),
            ["ExtremeRookieRifle_Mag30"] = new Part("mag30", TWLK_ResearchUnlocks.BasicWeapons, capacity:30, reload:2.4f),
            ["ExtremeRookieRifle_Mag40"] = new Part("mag40", TWLK_ResearchUnlocks.MilitaryErgonomics, capacity:40, reload:3.1f, warmup:1.1f)
        };

        public static void Apply(string profile, Dictionary<string, Part> destination)
        {
            string prefix = profile + "_";
            foreach (var entry in Parts)
                if (entry.Key.StartsWith(prefix, StringComparison.Ordinal))
                    destination["TWLK_" + entry.Key] = entry.Value;
        }
    }
}
