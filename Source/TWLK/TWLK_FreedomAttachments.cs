using System;
using System.Collections.Generic;
using UnityEngine;
using Part = TWLK.TWLK_MilitiaPDW.Part;

namespace TWLK
{
    public static partial class TWLK_FreedomAttachments
    {
        public sealed class Catalog
        {
            public readonly string Profile, StockFeed;
            public readonly Dictionary<string, Part> Parts = new Dictionary<string, Part>();
            private readonly string[][] options = new string[5][];
            public string Id(string suffix) => "TWLK_" + Profile + "_" + suffix;

            public Catalog(string profile, bool fixedGrip, bool fixedFeed, bool laserRail,
                int capacity, float reload, bool heavy, bool fixedSight, int small, int large, bool variants, string research, bool noBarrel = false, bool defaultSuppressed = false)
            {
                Profile = profile;
                StockFeed = Id("Mag" + capacity);
                options[0] = noBarrel ? Array.Empty<string>() : profile == "FreedomAdvancedRifle" ? new[] { Id("Standard"), Id("Short"), Id("Long") } : new[] { Id("Standard"), Id("Short"), Id("Long"), Id("Suppressed") };
                // Keep the saved factory ID selectable when extension barrels are appended.
                if (noBarrel && profile == "FreedomAdvancedPDW") options[0] = new[] { Id("Standard") };
                options[1] = fixedFeed ? Array.Empty<string>() : !variants ? new[] { StockFeed } : new[] { StockFeed, Id("Mag" + small), Id("Mag" + large) };
                for (int slot = 2; slot < options.Length; slot++)
                {
                    if ((slot == 2 && fixedSight) || (slot == 3 && fixedGrip) || (slot == 4 && !laserRail))
                    { options[slot] = Array.Empty<string>(); continue; }
                    string[] source = TWLK_MilitiaPDW.OptionsFor((TWLK_BattleRifleAttachmentSlot)slot);
                    options[slot] = new string[source.Length];
                    for (int i = 0; i < source.Length; i++)
                    {
                        if (source[i] == null) continue;
                        string id = Id(source[i].Substring("TWLK_MilitiaPDW_".Length));
                        options[slot][i] = id;
                        TWLK_MilitiaPDW.TryGet(source[i], out Part part);
                        Parts.Add(id, part);
                    }
                }
                Parts[Id("Standard")] = defaultSuppressed
                    ? new Part("barrel-suppressed", TWLK_ResearchUnlocks.MilitaryWeapons)
                    : new Part("barrel-standard", research);
                if (!noBarrel)
                {
                Parts[Id("Short")] = new Part("barrel-short", TWLK_ResearchUnlocks.MilitaryModular,
                    near: heavy ? 1.12f : 1.08f, mid: .97f, far: heavy ? .82f : .86f,
                    range: heavy ? -6 : -4, cooldown: .9f,
                    penetration: .92f, speed: .95f);
                Parts[Id("Long")] = new Part("barrel-long", TWLK_ResearchUnlocks.AdvancedWeaponParts,
                    near: heavy ? .89f : .93f, mid: 1.07f, far: heavy ? 1.16f : 1.12f,
                    range: heavy ? 8 : 5, cooldown: 1.1f,
                    penetration: heavy ? 1.14f : 1.10f, speed: 1.06f);
                if (profile != "FreedomAdvancedRifle")
                {
                Parts[Id("Suppressed")] = new Part("barrel-suppressed", TWLK_ResearchUnlocks.MilitaryModular,
                    near: 1.04f, mid: 1.05f, far: 1.06f, range: 3, cooldown: .97f, penetration: 1.06f);
                }
                }
                Parts[StockFeed] = new Part(fixedFeed ? null : "mag" + capacity, research,
                    capacity: capacity, reload: reload);
                if (variants)
                {
                    Parts[Id("Mag" + small)] = new Part("mag" + small, TWLK_ResearchUnlocks.MilitaryErgonomics,
                        capacity: small, reload: TWLK_MilitiaPDW.ShortMagazineReload(small), warmup: .9f);
                    Parts[Id("Mag" + large)] = new Part("mag" + large, TWLK_ResearchUnlocks.AdvancedErgonomics,
                        capacity: large, reload: reload + .7f, warmup: 1.1f);
                }
                TWLK_FactionMagazines.CompleteFourTiers(profile, options, Parts);
                TWLK_CommonAttachmentRemoval.RetireParts(Parts);
            }

            public string[] OptionsFor(TWLK_BattleRifleAttachmentSlot slot)
                => (int)slot >= 0 && (int)slot < options.Length ? options[(int)slot] : Array.Empty<string>();
        }

        private static readonly Catalog[] Catalogs = {
            new Catalog("FreedomRookiePDW", true, false, true, 30, 2.2f, false, true, 20, 50, true, TWLK_ResearchUnlocks.BasicWeapons, false, false),
            new Catalog("FreedomRookieRifle", true, false, true, 30, 2.6f, true, false, 20, 40, true, TWLK_ResearchUnlocks.BasicWeapons, true, false),
            new Catalog("FreedomStandardPDW", true, false, true, 40, 2.3f, false, false, 25, 55, true, TWLK_ResearchUnlocks.MilitaryWeapons, false, false),
            new Catalog("FreedomStandardRifle", false, false, true, 30, 2.5f, true, false, 20, 40, true, TWLK_ResearchUnlocks.MilitaryWeapons, false, false),
            new Catalog("FreedomAdvancedPDW", true, true, true, 60, 2.1f, false, false, 60, 60, false, TWLK_ResearchUnlocks.AdvancedWeapons, true, false),
            new Catalog("FreedomAdvancedRifle", true, false, true, 30, 2.4f, true, false, 20, 40, true, TWLK_ResearchUnlocks.AdvancedWeapons, false, false),
        };
        public static Catalog For(string profile)
        {
            foreach (var catalog in Catalogs) if (catalog.Profile == profile) return catalog;
            return null;
        }

        public static bool TryGet(string id, out Part part)
        {
            part = null;
            if (TWLK_CommonAttachmentRemoval.IsRemoved(id)) return false;
            if (id == null) return false;
            foreach (var catalog in Catalogs) if (catalog.Parts.TryGetValue(id, out part)) return true;
            return false;
        }

        public static bool TryCanvasPoint(string profile, string barrel, bool casing, out Vector2 point)
        {
            point = Vector2.zero;
            if (!Geometry.TryGetValue(profile, out Vector2[] coordinates)) return false;
            int index = casing ? 4 : barrel == "TWLK_" + profile + "_Short" ? 1
                : barrel == "TWLK_" + profile + "_Long" ? 2
                : barrel == "TWLK_" + profile + "_Suppressed" ? 3 : 0;
            point = coordinates[index];
            return true;
        }
    }
}
