using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace TWLK
{
    public sealed class TWLK_WeaponLoadoutPreset : IExposable
    {
        public string weaponGroup;
        public string presetName;
        public string barrel;
        public string feed;
        public string sight;
        public string grip;
        public string special;
        public string railKnife;
        public string stock;
        public string muzzle;
        public TWLK_AttachmentVisualAdjustment visualAdjustment = new TWLK_AttachmentVisualAdjustment();

        public void ExposeData()
        {
            Scribe_Values.Look(ref weaponGroup, "weaponGroup");
            Scribe_Values.Look(ref presetName, "presetName");
            Scribe_Values.Look(ref barrel, "barrel");
            Scribe_Values.Look(ref feed, "feed");
            Scribe_Values.Look(ref sight, "sight");
            Scribe_Values.Look(ref grip, "grip");
            Scribe_Values.Look(ref special, "special");
            Scribe_Values.Look(ref stock, "stock");
            Scribe_Values.Look(ref railKnife, "railKnife");
            Scribe_Values.Look(ref muzzle, "muzzle");
            Scribe_Deep.Look(ref visualAdjustment, "visualAdjustment");
            if (visualAdjustment == null) visualAdjustment = new TWLK_AttachmentVisualAdjustment();
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                barrel = TWLK_AttachmentSelection.CanonicalId(weaponGroup, TWLK_BattleRifleAttachmentSlot.Barrel, barrel);
                feed = TWLK_AttachmentSelection.CanonicalId(weaponGroup, TWLK_BattleRifleAttachmentSlot.Feed, feed);
                if (!TWLK_StockMount.Valid(weaponGroup, stock)) stock = null;
                bool legacyKnife = TWLK_RailKnifeMounts.IsKnife(special);
                if (legacyKnife) visualAdjustment.MigrateLegacyKnife();
                TWLK_CommonAttachmentRemoval.NormalizeFieldAliases(ref sight, ref grip, ref special, ref muzzle);
                TWLK_TacticalAttachments.Clean(weaponGroup, ref special, ref railKnife);
                if (weaponGroup == "Autocannon")
                    muzzle = TWLK_NewMuzzleParts.Valid("Autocannon", barrel, muzzle);
                else
                    TWLK_CommonAttachmentRemoval.Clean(weaponGroup, ref barrel, ref sight, ref grip, ref special, ref muzzle);
                TWLK_CommonAttachmentRemoval.CleanDisabledSlots(weaponGroup, barrel, ref sight, ref grip, ref special, ref muzzle, ref railKnife);
            }
        }

        public void SetLoadout(
            string name,
            string nextBarrel,
            string nextFeed,
            string nextSight,
            string nextGrip,
            string nextSpecial, string nextMuzzle = null, TWLK_AttachmentVisualAdjustment nextVisual = null, string nextRailKnife = null)
        {
            presetName = name;
            barrel = TWLK_AttachmentSelection.CanonicalId(weaponGroup, TWLK_BattleRifleAttachmentSlot.Barrel, nextBarrel);
            feed = TWLK_AttachmentSelection.CanonicalId(weaponGroup, TWLK_BattleRifleAttachmentSlot.Feed, nextFeed);
            sight = nextSight;
            grip = nextGrip;
            special = nextSpecial;
            railKnife = nextRailKnife;
            stock = null;
            visualAdjustment.CopyFrom(nextVisual);
            if (TWLK_RailKnifeMounts.IsKnife(special)) visualAdjustment.MigrateLegacyKnife();
            TWLK_CommonAttachmentRemoval.NormalizeFieldAliases(ref sight, ref grip, ref special, ref nextMuzzle);
            TWLK_TacticalAttachments.Clean(weaponGroup, ref special, ref railKnife);
            muzzle = nextMuzzle;
            if (weaponGroup == "Autocannon")
            {
                sight = TWLK_CommonSights.Valid("Autocannon", sight);
                grip = TWLK_CommonParts.Valid("Autocannon", TWLK_BattleRifleAttachmentSlot.Grip, grip);
                special = TWLK_CommonParts.Valid("Autocannon", TWLK_BattleRifleAttachmentSlot.Special, special);
                muzzle = TWLK_NewMuzzleParts.Valid("Autocannon", barrel, muzzle);
            }
            else TWLK_CommonAttachmentRemoval.Clean(weaponGroup, ref barrel, ref sight, ref grip, ref special, ref muzzle);
            TWLK_CommonAttachmentRemoval.CleanDisabledSlots(weaponGroup, barrel, ref sight, ref grip, ref special, ref muzzle, ref railKnife);
        }
    }

    public static class TWLK_WeaponLoadoutPresetUtility
    {
        public static string AutocannonGroup => "Autocannon";

        public static string GroupForProfile(string profile)
        {
            return TWLK_WeaponAttachmentProfiles.Normalize(profile);
        }

        internal static void ApplyToDraft(
            string profile, TWLK_WeaponLoadoutPreset preset, TWLK_BattleRifleLoadout draft)
        {
            if (preset == null || draft == null) return;
            draft.barrel = TWLK_AttachmentSelection.CanonicalId(profile, TWLK_BattleRifleAttachmentSlot.Barrel, preset.barrel);
            draft.feed = TWLK_AttachmentSelection.CanonicalId(profile, TWLK_BattleRifleAttachmentSlot.Feed, preset.feed);
            draft.sight = TWLK_MilitiaPDW.CanonicalId(preset.sight);
            draft.grip = TWLK_MilitiaPDW.CanonicalId(preset.grip);
            draft.special = TWLK_MilitiaPDW.CanonicalId(preset.special);
            draft.muzzle = TWLK_MilitiaPDW.CanonicalId(preset.muzzle);
            draft.stock = preset.stock;
            draft.railKnife = TWLK_MilitiaPDW.CanonicalId(preset.railKnife);
            TWLK_WeaponAttachmentProfiles.MigrateSuppressor(profile, ref draft.barrel, ref draft.muzzle);
            // Validate the complete combination after copying every slot. A
            // tactical pair is a valid composite ID, not a single menu option.
            TWLK_ModificationValidation.NormalizeDraft(profile, draft);
        }

        internal static void ApplyToDraft(
            TWLK_WeaponLoadoutPreset preset, TWLK_AutocannonLoadout draft)
        {
            if (preset == null || draft == null) return;
            draft.barrel = preset.barrel;
            draft.feed = preset.feed;
            draft.sight = preset.sight;
            draft.grip = preset.grip;
            draft.special = preset.special;
            draft.muzzle = preset.muzzle;
            draft.railKnife = preset.railKnife;
            TWLK_ModificationValidation.NormalizeDraft(draft);
        }

        public static List<TWLK_WeaponLoadoutPreset> ForGroup(
            IEnumerable<TWLK_WeaponLoadoutPreset> presets,
            string group)
        {
            return presets?
                .Where(preset => preset != null &&
                    string.Equals(preset.weaponGroup, group, StringComparison.Ordinal))
                .OrderBy(preset => preset.presetName)
                .ToList() ?? new List<TWLK_WeaponLoadoutPreset>();
        }

        public static void OpenSelectionMenu(
            string weaponGroup,
            bool deleting,
            Action<TWLK_WeaponLoadoutPreset> action)
        {
            List<TWLK_WeaponLoadoutPreset> presets =
                Current.Game?.GetComponent<TWLK_GameComponent>()?
                    .GetWeaponLoadoutPresets(weaponGroup) ??
                new List<TWLK_WeaponLoadoutPreset>();
            List<FloatMenuOption> options = new List<FloatMenuOption>();
            foreach (TWLK_WeaponLoadoutPreset preset in presets)
            {
                TWLK_WeaponLoadoutPreset captured = preset;
                string label = deleting
                    ? TWLK_Translation.Format("TWLK_Preset_DeleteNamed", preset.presetName)
                    : preset.presetName;
                options.Add(new FloatMenuOption(label, () => action?.Invoke(captured)));
            }

            if (options.Count == 0)
            {
                options.Add(new FloatMenuOption(
                    TWLK_Translation.Get("TWLK_Preset_None"), null));
            }

            Find.WindowStack.Add(new FloatMenu(options));
        }
    }
}
