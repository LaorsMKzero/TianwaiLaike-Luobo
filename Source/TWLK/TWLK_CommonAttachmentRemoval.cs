using System;
using System.Collections.Generic;
using System.Linq;

namespace TWLK
{
    // Retired IDs are retained only to decode old saves/jobs without changing
    // the barrel and feed positions. They are no longer installable parts.
    internal static class TWLK_CommonAttachmentRemoval
    {
        internal static readonly string[] EmptyOptions = { null };
        // Same-art field variants collapsed by the author on 2026-10-19.
        // Keep the original base ID/parameters; migrate old saves, presets and requests.
        private static readonly Dictionary<string, string> FieldAliases = new[]
        {
            "Bipod", "Handstop", "Angledgrip", "Illuminator", "Rangefinder",
            "Holographic", "Microreflex", "Prism", "Thermal", "Scoutscope",
            "Linearcomp", "Blastshield", "Compactcan", "Meleesleeve", "Counterweight", "Guard"
        }.ToDictionary(name => "TWLK_Field_" + name + "_II", name => "TWLK_Field_" + name + "_I", StringComparer.Ordinal);

        // Preserve the old Def for saves, but retire its redundant selectable upgrade.
        internal static bool IsRetiredOption(string id) => id == "TWLK_FieldLoader_LeverRifle"
            || id == "TWLK_FreedomStandardRifle_Long" || id == "TWLK_FreedomStandardRifle_Suppressed";

        internal static string CanonicalId(string id) =>
            id == "TWLK_FieldLoader_LeverRifle" ? "TWLK_FieldFactory_LeverRifle_Feed" :
            id == "TWLK_FreedomStandardRifle_Long" || id == "TWLK_FreedomStandardRifle_Suppressed" ? "TWLK_FreedomStandardRifle_Standard" :
            id != null && FieldAliases.TryGetValue(id, out string canonical) ? canonical : id;

        internal static void NormalizeFieldAliases(ref string sight, ref string grip, ref string special, ref string muzzle)
        {
            sight = CanonicalId(sight); grip = CanonicalId(grip);
            special = CanonicalId(special); muzzle = CanonicalId(muzzle);
        }
        private static readonly HashSet<string> Suffixes = new HashSet<string>(StringComparer.Ordinal)
        {
            "AdvancedGrip", "Angled", "AngledGrip", "Corner", "CornerGrip", "FireControlLaser",
            "FireControlSight", "FireLaser", "FireQuick", "FireSight", "Holo", "HoloSight",
            "Laser", "MultiLaser", "Precision", "PrecisionSight", "Prism", "PrismSight",
            "Quick", "QuickSight", "QuickSightFireControl", "RedDot", "Reflex", "Suppressed",
            "Suppressor", "SuppressorBarrel", "TechGrip", "Vertical", "VerticalGrip"
        };
        internal static bool IsRemoved(string id) => TWLK_ExtensionRegistry.Attachment(id) == null && id != null && id.StartsWith("TWLK_", StringComparison.Ordinal)
            && Suffixes.Contains(id.Substring(id.LastIndexOf('_') + 1));

        internal static void RetireParts(Dictionary<string, TWLK_MilitiaPDW.Part> parts)
        {
            foreach (string id in parts.Keys.Where(IsRemoved).ToArray()) parts.Remove(id);
        }

        internal static void Clean(string profile, ref string barrel, ref string sight,
            ref string grip, ref string special, ref string muzzle)
        {
            NormalizeFieldAliases(ref sight, ref grip, ref special, ref muzzle);
            barrel = TWLK_AttachmentSelection.CanonicalId(profile, TWLK_BattleRifleAttachmentSlot.Barrel, barrel);
            if (profile == "AK55" && string.IsNullOrEmpty(barrel)) barrel = TWLK_WeaponAttachmentProfiles.DefaultBarrel(profile);
            if (IsRemoved(barrel)) barrel = TWLK_WeaponAttachmentProfiles.DefaultBarrel(profile);
            CleanDisabledSlots(profile, barrel, ref sight, ref grip, ref special, ref muzzle);
            sight = TWLK_CommonSights.Valid(profile, sight);
            grip = TWLK_CommonParts.Valid(profile, TWLK_BattleRifleAttachmentSlot.Grip, grip);
            special = TWLK_CommonParts.Valid(profile, TWLK_BattleRifleAttachmentSlot.Special, special);
            muzzle = TWLK_NewMuzzleParts.Valid(profile, barrel, grip, special, muzzle);
        }
        internal static void Clean(string profile, ref string barrel, ref string sight,
            ref string grip, ref string special, ref string muzzle, ref string railKnife)
        {
            TWLK_TacticalAttachments.NormalizeLegacy(ref special, ref railKnife);
            Clean(profile, ref barrel, ref sight, ref grip, ref special, ref muzzle);
            TWLK_TacticalAttachments.Clean(profile, ref special, ref railKnife);
            CleanDisabledSlots(profile, barrel, ref sight, ref grip, ref special, ref muzzle, ref railKnife);
        }
        internal static void Clean(string profile, TWLK_BattleRifleLoadout loadout)
        {
            TWLK_AttachmentSelection.Migrate(profile, loadout);
            Clean(profile, ref loadout.barrel, ref loadout.sight, ref loadout.grip, ref loadout.special, ref loadout.muzzle, ref loadout.railKnife);
        }
        internal static void Clean(TWLK_AutocannonLoadout loadout)
        {
            TWLK_AttachmentSelection.Migrate(loadout);
            NormalizeFieldAliases(ref loadout.sight, ref loadout.grip, ref loadout.special, ref loadout.muzzle);
            loadout.sight = TWLK_CommonSights.Valid("Autocannon", loadout.sight);
            loadout.muzzle = TWLK_NewMuzzleParts.Valid("Autocannon", loadout.barrel, loadout.muzzle);
            loadout.grip = TWLK_CommonParts.Valid("Autocannon", TWLK_BattleRifleAttachmentSlot.Grip, loadout.grip);
            TWLK_TacticalAttachments.Clean("Autocannon", ref loadout.special, ref loadout.railKnife);
            CleanDisabledSlots("Autocannon", loadout.barrel, ref loadout.sight, ref loadout.grip, ref loadout.special, ref loadout.muzzle, ref loadout.railKnife);
        }

        // Barrel slot policy helpers; appended to preserve existing generated member names.
        internal static void CleanDisabledSlots(string profile, string barrel, ref string sight,
            ref string grip, ref string special, ref string muzzle)
        {
            string effectiveBarrel = string.IsNullOrEmpty(barrel)
                ? TWLK_WeaponAttachmentProfiles.DefaultBarrel(profile) : barrel;
            var sites = TWLK_ExtensionRegistry.DisabledSlotsFor(profile, effectiveBarrel);
            if (sites == null || sites.Count == 0) return;
            if (sites.Contains(TWLK_AdjustableAttachment.Sight)) sight = null;
            if (sites.Contains(TWLK_AdjustableAttachment.Grip)) grip = null;
            if (sites.Contains(TWLK_AdjustableAttachment.Muzzle)) muzzle = null;
            bool topDisabled = sites.Contains(TWLK_AdjustableAttachment.Laser);
            bool sideDisabled = sites.Contains(TWLK_AdjustableAttachment.SideLaser);
            if (topDisabled || sideDisabled)
            {
                if (TWLK_TacticalAttachments.TryPair(special, out var top, out var side))
                {
                    if (topDisabled) top = null;
                    if (sideDisabled) side = null;
                    special = TWLK_TacticalAttachments.CombineForRender(top, side);
                }
                else if (TWLK_ExtensionRegistry.AttachmentDisabled(profile, TWLK_BattleRifleAttachmentSlot.Special, special, effectiveBarrel))
                    special = null;
            }
            else if (sites.Contains(TWLK_AdjustableAttachment.Knife) && TWLK_RailKnifeMounts.IsKnife(special))
                special = null;
        }

        internal static void CleanDisabledSlots(string profile, string barrel, ref string sight,
            ref string grip, ref string special, ref string muzzle, ref string railKnife)
        {
            CleanDisabledSlots(profile, barrel, ref sight, ref grip, ref special, ref muzzle);
            string effectiveBarrel = string.IsNullOrEmpty(barrel)
                ? TWLK_WeaponAttachmentProfiles.DefaultBarrel(profile) : barrel;
            if (TWLK_ExtensionRegistry.SlotDisabled(profile, TWLK_AdjustableAttachment.Knife, effectiveBarrel)) railKnife = null;
        }

        internal static void CleanDisabledSlots(string profile, TWLK_BattleRifleLoadout loadout)
        {
            if (loadout != null) CleanDisabledSlots(profile, loadout.barrel, ref loadout.sight,
                ref loadout.grip, ref loadout.special, ref loadout.muzzle, ref loadout.railKnife);
        }
    }
}
