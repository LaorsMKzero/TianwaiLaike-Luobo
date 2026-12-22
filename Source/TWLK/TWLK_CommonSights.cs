using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Part = TWLK.TWLK_MilitiaPDW.Part;

namespace TWLK
{
    // Author-supplied 2026-09-20 sight library. IDs and art are independent of
    // the retired common attachments so old-save cleanup cannot remove them.
    internal static class TWLK_CommonSights
    {
        internal const int JobVersion = 0x30000000;
        internal const string ArtFolder = "CommonSights20260920";
        internal static readonly string[] All = {
            null,
            "TWLK_CommonSight_Close_1", "TWLK_CommonSight_Close_2", "TWLK_CommonSight_Close_3", "TWLK_CommonSight_Close_4", "TWLK_CommonSight_Close_5",
            "TWLK_CommonSight_Medium_1", "TWLK_CommonSight_Medium_2", "TWLK_CommonSight_Medium_3", "TWLK_CommonSight_Medium_4", "TWLK_CommonSight_Medium_5",
            "TWLK_CommonSight_Long_1", "TWLK_CommonSight_Long_2", "TWLK_CommonSight_Long_3", "TWLK_CommonSight_Long_4", "TWLK_CommonSight_Long_5"
        };

        // All current modular weapons had a sight category before the retired
        // generic library was removed. Native/fixed optics remain in receiver art.
        private static readonly HashSet<string> Profiles = new HashSet<string> {
            "ExtremeRookiePDW", "ExtremeRookieRifle", "ExtremeStandardPDW", "ExtremeStandardRifle", "ExtremeAdvancedPDW", "ExtremeAdvancedRifle",
            "VolunteerRookiePDW", "VolunteerRookieRifle", "VolunteerStandardRifle", "VolunteerAdvancedRifle",
            "FreedomRookieRifle", "FreedomStandardPDW", "FreedomStandardRifle", "FreedomAdvancedPDW", "FreedomAdvancedRifle",
            "MilitiaPDW", "MilitiaRifle", "MilitiaRifle2", "A55", "BattleRifle", "AK55", "CombatMG", "Autocannon"
        };

        private static readonly Dictionary<string, Part> Parts = new Dictionary<string, Part> {
            // 近距型精度高、暖机短，中远距型暖机时间随倍率上升。
            ["TWLK_CommonSight_Close_1"] = P("near1", 1, 1.05f, 1.03f, 1.02f, .85f),
            ["TWLK_CommonSight_Close_2"] = P("near2", 2, 1.07f, 1.04f, 1.03f, .80f),
            ["TWLK_CommonSight_Close_3"] = P("near3", 3, 1.09f, 1.07f, 1.05f, .70f),
            ["TWLK_CommonSight_Close_4"] = P("near4", 4, 1.14f, 1.10f, 1.08f, .67f),
            ["TWLK_CommonSight_Close_5"] = P("near5", 5, 1.20f, 1.15f, 1.12f, .65f),
            ["TWLK_CommonSight_Medium_1"] = P("mid1", 1, .91f, 1.20f, 1.15f, 1.25f),
            ["TWLK_CommonSight_Medium_2"] = P("mid2", 2, .94f, 1.25f, 1.17f, 1.20f),
            ["TWLK_CommonSight_Medium_3"] = P("mid3", 3, .98f, 1.30f, 1.20f, 1.15f),
            ["TWLK_CommonSight_Medium_4"] = P("mid4", 4, 1.01f, 1.40f, 1.30f, 1.05f),
            ["TWLK_CommonSight_Medium_5"] = P("mid5", 5, 1.07f, 1.45f, 1.38f, 1.02f),
            ["TWLK_CommonSight_Long_1"] = P("far1", 1, .50f, 1.30f, 1.10f, 1.70f),
            ["TWLK_CommonSight_Long_2"] = P("far2", 2, .58f, 1.35f, 1.20f, 1.62f),
            ["TWLK_CommonSight_Long_3"] = P("far3", 3, .65f, 1.39f, 1.38f, 1.55f),
            ["TWLK_CommonSight_Long_4"] = P("far4", 4, .75f, 1.45f, 1.52f, 1.35f),
            ["TWLK_CommonSight_Long_5"] = P("far5", 5, .84f, 1.55f, 1.62f, 1.15f)
        };

        private static Part P(string texture, int tier, float near, float mid, float far, float warmup) =>
            new Part("new-sights/" + texture, Research(tier), near: near, mid: mid, far: far,
                warmup: warmup);
        private static string Research(int tier) => tier == 1 ? TWLK_ResearchUnlocks.BasicSights
            : tier == 2 ? TWLK_ResearchUnlocks.MilitaryModular
            : tier == 3 ? TWLK_ResearchUnlocks.AdvancedWeaponParts
            : tier == 4 ? TWLK_ResearchUnlocks.AdvancedElectronics
            : TWLK_ResearchUnlocks.ExperimentalWeapons;

        internal static bool TryGet(string id, out Part part) { part = null; return
            TWLK_ExtensionRegistry.TryPart(id, TWLK_BattleRifleAttachmentSlot.Sight, out part) || (id != null && Parts.TryGetValue(id, out part)); }
        internal static bool IsNew(string id) => TryGet(id, out _);
        // Bind both views to the same reviewed model identity. Current installed
        // layers and shared icons use mid5 for the green medium optic and far5
        // for the white long optic; do not swap only one side of this contract.
        private static string ModelFile(string id) => id == "TWLK_CommonSight_Medium_5" ? "mid5"
            : id == "TWLK_CommonSight_Long_5" ? "far5" : null;
        internal static string Texture(string id) => ModelFile(id) is string model ? "new-sights/" + model
            : TryGet(id, out var p) ? p.Texture : null;
        internal static string Thumbnail(string id) => ModelFile(id)
            ?? Texture(id)?.Substring("new-sights/".Length);
        internal static string[] OptionsFor(string profile) => TWLK_ExtensionRegistry.AppendOptions(
            string.IsNullOrEmpty(profile) ? "BattleRifle" : profile, TWLK_BattleRifleAttachmentSlot.Sight,
            Profiles.Contains(string.IsNullOrEmpty(profile) ? "BattleRifle" : profile) ? All :
                TWLK_ExtensionRegistry.WeaponProfile(profile)?.inheritCoreCatalog == true
                ? All.Where(id => id == null || TWLK_AttachmentThumbnails.SightCategory(id) <= TWLK_ExtensionRegistry.WeaponProfile(profile).commonSightMaxCategory).ToArray()
                : TWLK_CommonAttachmentRemoval.EmptyOptions);
        internal static string Valid(string profile, string id) => Array.IndexOf(OptionsFor(profile), id) >= 0 ? id : null;
        internal static float Accuracy(string id, float cells)
        {
            if (!TryGet(id, out var p)) return 1f;
            if (cells <= 6f) return p.Near;
            if (cells < 20f) return Mathf.Lerp(p.Near, p.Mid, (cells - 6f) / 14f);
            if (cells < 35f) return Mathf.Lerp(p.Mid, p.Far, (cells - 20f) / 15f);
            return p.Far;
        }
        private static int Index(string id) => Math.Max(0, Array.IndexOf(All, id));
        internal static int SightBits(string id) => Index(id) << 20;
        internal static string DecodeSight(int code) { int i = (code >> 20) & 15; return All[i < All.Length ? i : 0]; }
    }
}
