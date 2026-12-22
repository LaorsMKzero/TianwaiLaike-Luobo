using System;
using System.Collections.Generic;
using UnityEngine;
using Part = TWLK.TWLK_MilitiaPDW.Part;

namespace TWLK
{
    // Separate IDs and fixed canvases for the two author-supplied militia rifles.
    public static class TWLK_MilitiaRifles
    {
        public const string Rifle = "MilitiaRifle";
        public const string Rifle2 = "MilitiaRifle2";
        public sealed class Catalog
        {
            public readonly string Profile;
            public readonly Dictionary<string, Part> Parts = new Dictionary<string, Part>();
            readonly string[][] options = new string[5][];
            public string Id(string suffix) => "TWLK_" + Profile + "_" + suffix;
            public Catalog(string profile)
            {
                Profile = profile;
                // Shared rail accessories retain the PDW's research/stat behavior.
                for (int slot = 0; slot < 5; slot++)
                {
                    string[] source = TWLK_MilitiaPDW.OptionsFor((TWLK_BattleRifleAttachmentSlot)slot);
                    options[slot] = new string[source.Length];
                    for (int i = 0; i < source.Length; i++)
                    {
                        if (source[i] == null) continue;
                        string id = Id(source[i].Substring("TWLK_MilitiaPDW_".Length));
                        options[slot][i] = id;
                        TWLK_MilitiaPDW.TryGet(source[i], out Part original);
                        Parts[id] = original;
                    }
                }
                TWLK_NewWeaponBalance.Apply(profile, Parts);
                TWLK_CommonAttachmentRemoval.RetireParts(Parts);
            }
            public string[] OptionsFor(TWLK_BattleRifleAttachmentSlot slot)
                => (int)slot >= 0 && (int)slot < options.Length ? options[(int)slot] : Array.Empty<string>();
        }
        static readonly Catalog First = new Catalog(Rifle);
        static readonly Catalog Second = new Catalog(Rifle2);
        public static Catalog For(string profile) => profile == Rifle ? First : profile == Rifle2 ? Second : null;
        public static bool TryGet(string id, out Part part)
        {
            part = null;
            if (TWLK_CommonAttachmentRemoval.IsRemoved(id)) return false;
            id = TWLK_MilitiaPDW.CanonicalId(id);
            return id != null && (First.Parts.TryGetValue(id, out part) || Second.Parts.TryGetValue(id, out part));
        }
        // Measured on the exported canvases. Casing stays at the receiver.
        public static bool TryCanvasPoint(string profile, string barrel, bool casing, out Vector2 point)
        {
            point = Vector2.zero;
            Catalog catalog = For(profile);
            if (catalog == null) return false;
            if (casing) { point = new Vector2(436,509); return true; }
            float x = profile == Rifle ? 823 : 859;
            if (barrel == catalog.Id("Short")) x = profile == Rifle ? 787 : 773;
            else if (barrel == catalog.Id("Long")) x = profile == Rifle ? 939 : 933;
            else if (barrel == catalog.Id("Suppressed")) x = profile == Rifle ? 934 : 911;
            point = new Vector2(x,512);
            return true;
        }
    }
}
