using System;
using System.Collections.Generic;
using UnityEngine;
using Part = TWLK.TWLK_MilitiaPDW.Part;

namespace TWLK
{
    // Independent parts and padded author canvases. The fixed PDW grip is never
    // offered as a slot; the rifle's iron sights do not exclude optical sights.
    public static class TWLK_ExtremeRookieAttachments
    {
        public sealed class Catalog
        {
            public readonly string Profile;
            public readonly Dictionary<string, Part> Parts = new Dictionary<string, Part>();
            private readonly string[][] options = new string[5][];
            public string Id(string suffix) => "TWLK_" + Profile + "_" + suffix;
            public Catalog(string profile, bool fixedGrip)
            {
                Profile = profile;
                for (int slot = 0; slot < options.Length; slot++)
                {
                    if (slot == (int)TWLK_BattleRifleAttachmentSlot.Grip && fixedGrip)
                    { options[slot] = Array.Empty<string>(); continue; }
                    string[] original = TWLK_MilitiaPDW.OptionsFor((TWLK_BattleRifleAttachmentSlot)slot);
                    options[slot] = new string[original.Length];
                    for (int i = 0; i < original.Length; i++)
                    {
                        if (original[i] == null) continue;
                        string id = Id(original[i].Substring("TWLK_MilitiaPDW_".Length));
                        options[slot][i] = id;
                        TWLK_MilitiaPDW.TryGet(original[i], out Part part);
                        Parts[id] = part;
                    }
                }
                TWLK_NewWeaponBalance.Apply(profile, Parts);
                TWLK_FactionMagazines.CompleteFourTiers(profile, options, Parts);
                TWLK_CommonAttachmentRemoval.RetireParts(Parts);
            }
            public string[] OptionsFor(TWLK_BattleRifleAttachmentSlot slot)
                => (int)slot >= 0 && (int)slot < options.Length ? options[(int)slot] : Array.Empty<string>();
        }
        private static readonly Catalog PDW = new Catalog(TWLK_WeaponAttachmentProfiles.ExtremeRookiePDW, true);
        private static readonly Catalog Rifle = new Catalog(TWLK_WeaponAttachmentProfiles.ExtremeRookieRifle, false);
        public static Catalog For(string profile) => profile == PDW.Profile ? PDW : profile == Rifle.Profile ? Rifle : null;
        public static bool TryGet(string id, out Part part)
        {
            part = null;
            if (TWLK_CommonAttachmentRemoval.IsRemoved(id)) return false;
            return id != null && (PDW.Parts.TryGetValue(id, out part) || Rifle.Parts.TryGetValue(id, out part));
        }
        public static bool TryCanvasPoint(string profile, string barrel, bool casing, out Vector2 point)
        {
            point = Vector2.zero;
            Catalog catalog = For(profile);
            if (catalog == null) return false;
            bool pdw = catalog == PDW;
            Vector2 source = casing ? (pdw ? new Vector2(472,238) : new Vector2(490,204))
                : (pdw ? new Vector2(1427,240) : new Vector2(1642,248));
            if (!casing)
            {
                if (barrel == catalog.Id("Short")) source.x = pdw ? 1307 : 1522;
                else if (barrel == catalog.Id("Long")) source.x = pdw ? 1607 : 1822;
                else if (barrel == catalog.Id("Suppressed")) source.x = pdw ? 1579 : 1764;
            }
            // 256 horizontal and 192 vertical transparent pixels on each side;
            // drawSize compensates exactly, keeping the stock art in place.
            Vector2 canvas = pdw ? new Vector2(2044,1088) : new Vector2(2179,1008);
            point = new Vector2((source.x+256)/canvas.x*1024, (source.y+192)/canvas.y*1024);
            return true;
        }
    }
}
