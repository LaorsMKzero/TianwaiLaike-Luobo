using System;
using System.Collections.Generic;
using UnityEngine;
using Part = TWLK.TWLK_MilitiaPDW.Part;

namespace TWLK
{
    internal static class TWLK_NewMuzzleParts
    {
        internal const string ArtFolder = "CommonMuzzles20260920";
        internal static readonly string[] All = BuildOptions();
        private static readonly Dictionary<string, Part> Parts = BuildParts();
        private static readonly HashSet<string> Profiles = new HashSet<string>
        {
            "BattleRifle", "AK55", "CombatMG", "MilitiaPDW", "MilitiaRifle", "MilitiaRifle2",
            "ExtremeRookiePDW", "ExtremeRookieRifle", "ExtremeStandardPDW", "ExtremeStandardRifle",
            "ExtremeAdvancedPDW", "ExtremeAdvancedRifle", "VolunteerRookiePDW", "VolunteerStandardRifle",
            "VolunteerAdvancedRifle", "FreedomRookiePDW", "FreedomStandardPDW", "FreedomStandardRifle"
        };
        private static string[] BuildOptions()
        {
            var ids = new List<string> { null };
            foreach (string kind in new[] { "Brake", "Flash", "Suppressor" })
                for (int level = 1; level <= 4; level++) ids.Add("TWLK_Muzzle_" + kind + "_" + level);
            return ids.ToArray();
        }
        private static Dictionary<string, Part> BuildParts()
        {
            var parts = new Dictionary<string, Part>();
            string[] research = { TWLK_ResearchUnlocks.ModularParts, TWLK_ResearchUnlocks.MilitaryModular,
                TWLK_ResearchUnlocks.AdvancedWeaponParts, TWLK_ResearchUnlocks.ExperimentalWeapons };
            // 制退器和消焰器分别按距离设置精度倍率。
            // 消音器的四档射速加成为 +3／+5／+7／+10%。
            float[] brakeNear = { .75f, .82f, .91f, .95f }, brakeMid = { .95f, .99f, 1.02f, 1.07f },
                brakeFar = { 1.15f, 1.19f, 1.23f, 1.25f },
                flashNear = { 1.05f, 1.08f, 1.12f, 1.20f }, flashMid = { 1.02f, 1.03f, 1.05f, 1.07f },
                flashFar = { 1.01f, 1.02f, 1.04f, 1.06f },
                suppressAll = { 1.03f, 1.05f, 1.07f, 1.10f },
                suppressClose = { .94f, .97f, 1f, 1.04f };
            float[] brakeCooldown = { 1.1f, 1.09f, 1.07f, 1.02f }, flashCooldown = { 1.1f, 1.09f, 1.07f, 1.02f },
                suppressSpeedBonus = { .03f, .05f, .07f, .10f };
            for (int i = 0; i < 4; i++)
            {
                int level = i + 1;
                parts["TWLK_Muzzle_Brake_" + level] = new Part("brake" + level, research[i],
                    near: brakeNear[i], mid: brakeMid[i], far: brakeFar[i], cooldown: brakeCooldown[i]);
                parts["TWLK_Muzzle_Flash_" + level] = new Part("flash" + level, research[i],
                    near: flashNear[i], mid: flashMid[i], far: flashFar[i], cooldown: flashCooldown[i]);
                parts["TWLK_Muzzle_Suppressor_" + level] = new Part("suppressor" + level, research[i],
                    near: suppressAll[i] * suppressClose[i], mid: suppressAll[i], far: suppressAll[i],
                    range: level, cooldown: 1f / (1f + suppressSpeedBonus[i]), penetration: 1f + .03f * level);
            }
            return parts;
        }
        internal static bool TryGet(string id, out Part part)
        {
            part = null;
            if (TWLK_ExtensionRegistry.TryPart(id, TWLK_BattleRifleAttachmentSlot.Muzzle, out part)) return true;
            return id != null && Parts.TryGetValue(id, out part);
        }
        internal static bool IsNew(string id) => TryGet(id, out _);
        internal static string[] OptionsFor(string profile) => TWLK_ExtensionRegistry.AppendOptions(
            TWLK_WeaponAttachmentProfiles.Normalize(profile), TWLK_BattleRifleAttachmentSlot.Muzzle,
            (Profiles.Contains(TWLK_WeaponAttachmentProfiles.Normalize(profile)) || TWLK_FieldCommonMuzzles.Supports(profile))
                ? All : profile == "Autocannon" ? AutocannonOptions : TWLK_CommonAttachmentRemoval.EmptyOptions);
        // The rapid-fire tube is thicker than the shared socket and stays bare.
        // Levels 2-4 are offered on the other three barrels.
        private static readonly string[] AutocannonOptions =
        {
            null,
            "TWLK_Muzzle_Brake_2", "TWLK_Muzzle_Brake_3", "TWLK_Muzzle_Brake_4",
            "TWLK_Muzzle_Flash_2", "TWLK_Muzzle_Flash_3", "TWLK_Muzzle_Flash_4",
            "TWLK_Muzzle_Suppressor_2", "TWLK_Muzzle_Suppressor_3", "TWLK_Muzzle_Suppressor_4"
        };
        internal static string Valid(string profile, string id) => Array.IndexOf(OptionsFor(profile), id) >= 0 ? id : null;
        internal static string[] OptionsFor(string profile, string barrel, string grip = null, string special = null)
        {
            // Mount geometry is corrected in the art; incidental alpha overlap must
            // never remove a model or clear the player's selection on a slot change.
            if (profile == "Autocannon" && barrel == TWLK_AutocannonAttachmentUtility.RapidFireBarrelDefName)
                return TWLK_CommonAttachmentRemoval.EmptyOptions;
            return TWLK_ExtensionRegistry.AppendOptions(profile, TWLK_BattleRifleAttachmentSlot.Muzzle,
                profile == "Autocannon" ? AutocannonOptions :
                    (Profiles.Contains(TWLK_WeaponAttachmentProfiles.Normalize(profile)) || TWLK_FieldCommonMuzzles.Supports(profile)) ? All : TWLK_CommonAttachmentRemoval.EmptyOptions, barrel);
        }
        internal static string Valid(string profile, string barrel, string id) => Array.IndexOf(OptionsFor(profile, barrel), id) >= 0 ? id : null;
        internal static string Valid(string profile, string barrel, string grip, string special, string id)
            => Array.IndexOf(OptionsFor(profile, barrel, grip, special), id) >= 0 ? id : null;
        internal static int Category(string id) => TWLK_ExtensionRegistry.Attachment(id)?.category ??
            (id != null && id.Contains("_Flash_") ? 1 : IsSuppressor(id) ? 2 : 0);
        internal static bool IsSuppressor(string id) => TWLK_ExtensionRegistry.Attachment(id)?.suppressor ??
            (IsNew(id) && id.Contains("_Suppressor_"));
        internal static string Texture(string id) => TryGet(id, out var part) ? part.Texture : null;
        internal static float Accuracy(string id, float cells)
        {
            if (!TryGet(id, out var part)) return 1f;
            if (cells <= 6f) return part.Near;
            if (cells < 20f) return Mathf.Lerp(part.Near, part.Mid, (cells - 6f) / 14f);
            if (cells < 35f) return Mathf.Lerp(part.Mid, part.Far, (cells - 20f) / 15f);
            return part.Far;
        }
        // Author rule: flash hiders and suppressors remove both flame and bright core.
        internal static float FlashFactor(string id) => IsSuppressor(id) || (IsNew(id) && Category(id) == 1)
            ? 0f : TWLK_ExtensionRegistry.Attachment(id)?.muzzleFlashFactor ?? 1f;
        // All muzzle devices use the ordinary smoke volume, including integral suppressors.
        internal static float SmokeFactor(string id, bool suppressedBarrel = false) => 1f;
    }
}
