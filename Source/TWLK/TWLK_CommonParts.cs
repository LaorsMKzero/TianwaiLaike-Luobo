using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using Part = TWLK.TWLK_MilitiaPDW.Part;

namespace TWLK
{
    // New author-supplied library. Never reuse retired IDs or their texture names.
    internal static class TWLK_CommonParts
    {
        internal const int JobVersion = 0x20000000;
        internal const string ArtFolder = "CommonParts20260919";
        internal static readonly string[] Grips = { null, "TWLK_CommonGrip_1", "TWLK_CommonGrip_2", "TWLK_CommonGrip_3", "TWLK_CommonGrip_4", "TWLK_CommonGrip_5" };
        internal static readonly string[] TopLasers = { null, "TWLK_CommonLaser_1", "TWLK_CommonLaser_2", "TWLK_CommonLaser_5", "TWLK_CommonLaser_3", "TWLK_CommonLaser_4" };
        internal static readonly string[] SideLasers = { null, "TWLK_CommonLaser_1_Side", "TWLK_CommonLaser_2_Side", "TWLK_CommonLaser_5_Side", "TWLK_CommonLaser_3_Side", "TWLK_CommonLaser_4_Side" };
        // Stable wire order: changing this would reinterpret queued modification jobs.
        internal static readonly string[] Lasers = { null, "TWLK_CommonLaser_1", "TWLK_CommonLaser_2", "TWLK_CommonLaser_3", "TWLK_CommonLaser_4", "TWLK_CommonLaser_5", "TWLK_CommonLaser_1_Side", "TWLK_CommonLaser_2_Side", "TWLK_CommonLaser_3_Side", "TWLK_CommonLaser_4_Side", "TWLK_CommonLaser_5_Side" };
        private static readonly HashSet<string> GripProfiles = new HashSet<string> { "FreedomAdvancedRifle", "ExtremeRookieRifle", "ExtremeStandardRifle", "ExtremeAdvancedPDW", "VolunteerRookiePDW", "VolunteerAdvancedRifle", "FreedomStandardRifle", "MilitiaPDW", "MilitiaRifle", "MilitiaRifle2", "A55", "BattleRifle", "AK55", "CombatMG", "Autocannon" };
        private static readonly HashSet<string> LaserProfiles = new HashSet<string> { "ExtremeRookiePDW", "ExtremeRookieRifle", "ExtremeStandardRifle", "ExtremeAdvancedPDW", "VolunteerRookieRifle", "VolunteerStandardRifle", "VolunteerAdvancedRifle", "FreedomRookiePDW", "FreedomRookieRifle", "FreedomStandardPDW", "FreedomStandardRifle", "FreedomAdvancedPDW", "FreedomAdvancedRifle", "MilitiaPDW", "MilitiaRifle", "MilitiaRifle2", "A55", "BattleRifle", "AK55", "CombatMG", "Autocannon" };
        private static readonly Dictionary<string, Part> Parts = new Dictionary<string, Part>
        {
            // 握把影响开火前的暖机时间，不改变射击冷却。
            // 数值沿用原 1-5 级递进（0.98/0.96/0.94/0.92/0.90），但作用于暖机而非冷却：
            // 握把缩短的是举枪到位的时间，不是两次点射之间的档间节奏。
            ["TWLK_CommonGrip_1"] = new Part("new-parts/grip1", TWLK_ResearchUnlocks.BasicErgonomics, near: 0.96f, mid: 1.08f, far: 1.06f, warmup: 0.98f),
            ["TWLK_CommonGrip_2"] = new Part("new-parts/grip2", TWLK_ResearchUnlocks.MilitaryErgonomics, near: 0.98f, mid: 1.12f, far: 1.10f, warmup: 0.96f),
            ["TWLK_CommonGrip_3"] = new Part("new-parts/grip3", TWLK_ResearchUnlocks.AdvancedErgonomics, near: 1.00f, mid: 1.16f, far: 1.14f, warmup: 0.94f),
            ["TWLK_CommonGrip_4"] = new Part("new-parts/grip4", TWLK_ResearchUnlocks.AdvancedElectronics, near: 1.04f, mid: 1.20f, far: 1.18f, warmup: 0.92f),
            ["TWLK_CommonGrip_5"] = new Part("new-parts/grip5", TWLK_ResearchUnlocks.ExperimentalWeapons, near: 1.08f, mid: 1.25f, far: 1.22f, warmup: 0.90f),
            // 上装和侧装的战术镭射共用精度与暖机倍率。
            // 注意档位与 ID 编号的对应：3级=_5、4级=_3、5级=_4（2026-09-22 贴图对调后的既有映射，保持）。
            ["TWLK_CommonLaser_1"] = new Part("new-parts/laser1", TWLK_ResearchUnlocks.BasicSights, near: 1.05f, mid: 1.01f, far: 1f, warmup: 0.89f),
            ["TWLK_CommonLaser_2"] = new Part("new-parts/laser2", TWLK_ResearchUnlocks.MilitaryModular, near: 1.08f, mid: 1.02f, far: 1f, warmup: 0.87f),
            ["TWLK_CommonLaser_5"] = new Part("new-parts/laser5", TWLK_ResearchUnlocks.AdvancedWeaponParts, near: 1.1f, mid: 1.04f, far: 1.01f, warmup: 0.85f),
            ["TWLK_CommonLaser_3"] = new Part("new-parts/laser3", TWLK_ResearchUnlocks.AdvancedElectronics, near: 1.13f, mid: 1.06f, far: 1.03f, warmup: 0.79f),
            ["TWLK_CommonLaser_4"] = new Part("new-parts/laser4", TWLK_ResearchUnlocks.ExperimentalWeapons, near: 1.15f, mid: 1.07f, far: 1.05f, warmup: 0.72f),
            ["TWLK_CommonLaser_1_Side"] = new Part("new-parts/laser1-side", TWLK_ResearchUnlocks.BasicSights, near: 1.05f, mid: 1.01f, far: 1f, warmup: 0.89f),
            ["TWLK_CommonLaser_2_Side"] = new Part("new-parts/laser2-side", TWLK_ResearchUnlocks.MilitaryModular, near: 1.08f, mid: 1.02f, far: 1f, warmup: 0.87f),
            ["TWLK_CommonLaser_5_Side"] = new Part("new-parts/laser5-side", TWLK_ResearchUnlocks.AdvancedWeaponParts, near: 1.1f, mid: 1.04f, far: 1.01f, warmup: 0.85f),
            ["TWLK_CommonLaser_3_Side"] = new Part("new-parts/laser3-side", TWLK_ResearchUnlocks.AdvancedElectronics, near: 1.13f, mid: 1.06f, far: 1.03f, warmup: 0.79f),
            ["TWLK_CommonLaser_4_Side"] = new Part("new-parts/laser4-side", TWLK_ResearchUnlocks.ExperimentalWeapons, near: 1.15f, mid: 1.07f, far: 1.05f, warmup: 0.72f),
        };
        internal static bool TryGet(string id, out Part part)
        {
            part = null;
            if (TWLK_TacticalAttachments.IsPair(id)) return TWLK_TacticalAttachments.TryCombinedPart(id, out part);
            var extension = TWLK_ExtensionRegistry.Attachment(id);
            if (extension != null && (extension.slot == TWLK_BattleRifleAttachmentSlot.Grip || extension.slot == TWLK_BattleRifleAttachmentSlot.Special))
                return TWLK_ExtensionRegistry.TryPart(id, out part);
            return id != null && Parts.TryGetValue(id, out part);
        }
        internal static bool IsNew(string id) => TryGet(id, out _);
        internal static string Texture(string id) => TryGet(id, out var part) ? part.Texture : null;
        internal static string Thumbnail(string id) => Texture(id)?.Substring("new-parts/".Length);
        internal static bool IsLaser(string id) => TWLK_TacticalAttachments.IsPair(id) || !TWLK_RailKnifeMounts.IsKnife(id) &&
            (TWLK_ExtensionRegistry.IsSlot(id, TWLK_BattleRifleAttachmentSlot.Special) || Array.IndexOf(Lasers, id) > 0);
        internal static bool IsSideLaser(string id) => TWLK_ExtensionRegistry.Attachment(id)?.sideMount == true || Array.IndexOf(SideLasers, id) > 0;
        internal static string LaserForRail(string id, bool side)
        {
            var extension = TWLK_ExtensionRegistry.Attachment(id);
            if (extension != null)
            {
                var variant = TWLK_ExtensionRegistry.Attachment(extension.mountVariant);
                if (extension.sideMount == side) return id;
                return variant != null && variant.slot == TWLK_BattleRifleAttachmentSlot.Special && variant.sideMount == side
                    ? variant.defName : null;
            }
            int tier = Array.IndexOf(IsSideLaser(id) ? SideLasers : TopLasers, id);
            if (tier <= 0) return id;
            return (side ? SideLasers : TopLasers)[tier];
        }
        internal static string BaseLaserId(string id)
        {
            var extension = TWLK_ExtensionRegistry.Attachment(id);
            if (extension != null) return extension.sideMount ? extension.mountVariant ?? id : id;
            int tier = Array.IndexOf(SideLasers, id);
            return tier > 0 ? TopLasers[tier] : id;
        }
        internal static string[] OptionsFor(string profile, TWLK_BattleRifleAttachmentSlot slot) =>
            TWLK_ExtensionRegistry.AppendOptions(string.IsNullOrEmpty(profile) ? "BattleRifle" : profile, slot, BuiltInOptionsFor(profile, slot));

        internal static string[] OptionsForRail(string profile, string barrel, bool side) =>
            TWLK_WeaponAttachmentProfiles.OptionsFor(profile, TWLK_BattleRifleAttachmentSlot.Special, barrel)
                .Where(id => id == null || IsSideLaser(id) == side).ToArray();

        private static string[] BuiltInOptionsFor(string profile, TWLK_BattleRifleAttachmentSlot slot)
        {
            profile = string.IsNullOrEmpty(profile) ? "BattleRifle" : profile;
            if (slot == TWLK_BattleRifleAttachmentSlot.Muzzle) return TWLK_NewMuzzleParts.OptionsFor(profile);
            bool extension = TWLK_ExtensionRegistry.WeaponProfile(profile)?.inheritCoreCatalog == true;
            if (slot == TWLK_BattleRifleAttachmentSlot.Grip && (GripProfiles.Contains(profile) || extension)) return Grips;
            if (slot == TWLK_BattleRifleAttachmentSlot.Special && (LaserProfiles.Contains(profile) || extension)) return Lasers;
            return TWLK_CommonAttachmentRemoval.EmptyOptions;
        }
        internal static string Valid(string profile, TWLK_BattleRifleAttachmentSlot slot, string id)
            => slot == TWLK_BattleRifleAttachmentSlot.Special && TWLK_TacticalAttachments.IsPair(id)
                ? TWLK_TacticalAttachments.CleanPair(profile, null, id)
                : Array.IndexOf(OptionsFor(profile, slot), id) >= 0 ? id : null;

        // New parts use continuous control points matching the preview distances.
        // Existing barrel curves remain unchanged. Result is a relative accuracy multiplier.
        internal static float Accuracy(string id, float cells)
        {
            if (!TryGet(id, out var part)) return 1f;
            if (cells <= 6f) return part.Near;
            if (cells < 20f) return Mathf.Lerp(part.Near, part.Mid, (cells - 6f) / 14f);
            if (cells < 35f) return Mathf.Lerp(part.Mid, part.Far, (cells - 20f) / 15f);
            return part.Far;
        }

        // Explicit version and fixed-width fields prevent the expanded common slots
        // from changing the mixed-radix meaning of already queued legacy jobs.
        internal static int Encode(TWLK_BattleRifleLoadout load, string[] barrels, string[] feeds)
        {
            if (load.railKnife != null || TWLK_RailKnifeMounts.IsKnife(load.special) || TWLK_TacticalAttachments.IsPair(load.special))
                throw new InvalidOperationException("Rail knife loadouts require TWLK_ModificationRequest; legacy integer encoding cannot represent the independent slot.");
            if (barrels.Length > 16 || feeds.Length > 16) throw new InvalidOperationException("Attachment job field exhausted.");
            return TWLK_CommonSights.JobVersion | Index(barrels, load.barrel) | (Index(feeds, load.feed) << 4)
                | (Index(Grips, load.grip) << 8) | (Index(Lasers, load.special) << 12) | (Index(TWLK_NewMuzzleParts.All, load.muzzle) << 16)
                | TWLK_CommonSights.SightBits(load.sight);
        }
        internal static bool IsCurrentJob(int code) { int version = code & unchecked((int)0xF0000000); return version == TWLK_CommonSights.JobVersion || version == JobVersion || version == 0x10000000; }
        internal static string[] WithDefault(string[] options, string defaultId)
            => options.Length == 1 && options[0] == null && defaultId != null ? new[] { defaultId } : options;
        internal static TWLK_BattleRifleLoadout Decode(int code, string[] barrels, string[] feeds)
            => new TWLK_BattleRifleLoadout { barrel = At(barrels, code & 15), feed = At(feeds, (code >> 4) & 15),
                sight = (code & unchecked((int)0xF0000000)) == TWLK_CommonSights.JobVersion ? TWLK_CommonSights.DecodeSight(code) : null,
                grip = At(Grips, (code >> 8) & 15), special = At(Lasers, (code >> 12) & 15),
                muzzle = ((code & unchecked((int)0xF0000000)) == JobVersion || (code & unchecked((int)0xF0000000)) == TWLK_CommonSights.JobVersion) ? At(TWLK_NewMuzzleParts.All, (code >> 16) & 15) : null };
        private static int Index(string[] options, string id) => Math.Max(0, Array.IndexOf(options, id));
        private static string At(string[] options, int index) => options[index < options.Length ? index : 0];
    }
}
