using System;
using System.Linq;

namespace TWLK
{
    public static class TWLK_ModificationValidation
    {
        public static void NormalizeDraft(string profile, TWLK_BattleRifleLoadout loadout)
        {
            if (loadout == null) return;
            TWLK_AttachmentSelection.Migrate(profile, loadout);
            if (!TWLK_StockMount.Valid(profile, loadout.stock)) loadout.stock = null;
            TWLK_CommonAttachmentRemoval.NormalizeFieldAliases(ref loadout.sight, ref loadout.grip, ref loadout.special, ref loadout.muzzle);
            TWLK_TacticalAttachments.NormalizeLegacy(ref loadout.special, ref loadout.railKnife);
            loadout.barrel = Choice(profile, TWLK_BattleRifleAttachmentSlot.Barrel, loadout.barrel, loadout);
            TWLK_CommonAttachmentRemoval.CleanDisabledSlots(profile, loadout);
            loadout.feed = Choice(profile, TWLK_BattleRifleAttachmentSlot.Feed, loadout.feed, loadout);
            loadout.sight = Choice(profile, TWLK_BattleRifleAttachmentSlot.Sight, loadout.sight, loadout);
            loadout.grip = Choice(profile, TWLK_BattleRifleAttachmentSlot.Grip, loadout.grip, loadout);
            loadout.special = Choice(profile, TWLK_BattleRifleAttachmentSlot.Special, loadout.special, loadout);
            loadout.muzzle = Choice(profile, TWLK_BattleRifleAttachmentSlot.Muzzle, loadout.muzzle, loadout);
            TWLK_TacticalAttachments.Clean(profile, ref loadout.special, ref loadout.railKnife);
            TWLK_CommonAttachmentRemoval.CleanDisabledSlots(profile, loadout);
        }

        public static void NormalizeDraft(TWLK_AutocannonLoadout loadout)
        {
            if (loadout == null) return;
            var rifle = new TWLK_BattleRifleLoadout { barrel = loadout.barrel, feed = loadout.feed,
                sight = loadout.sight, grip = loadout.grip, special = loadout.special, muzzle = loadout.muzzle, railKnife = loadout.railKnife };
            NormalizeDraft("Autocannon", rifle);
            loadout.barrel = rifle.barrel; loadout.feed = rifle.feed; loadout.sight = rifle.sight;
            loadout.grip = rifle.grip; loadout.special = rifle.special; loadout.muzzle = rifle.muzzle;
            loadout.railKnife = rifle.railKnife;
        }

        private static string Choice(string profile, TWLK_BattleRifleAttachmentSlot slot, string id, TWLK_BattleRifleLoadout loadout)
        {
            if (TWLK_AttachmentSelection.PrimarySlot(slot))
            {
                id = TWLK_AttachmentSelection.CanonicalId(profile, slot, id);
                if (TWLK_AttachmentSelection.ContainsRetained(profile, slot, id, loadout.barrel)) return id;
            }
            if (slot == TWLK_BattleRifleAttachmentSlot.Special && TWLK_TacticalAttachments.IsPair(id))
                return TWLK_TacticalAttachments.CleanPair(profile, loadout.barrel, id);
            var choices = TWLK_WeaponAttachmentProfiles.OptionsFor(profile, slot, loadout.barrel, loadout.grip, loadout.special);
            return Array.IndexOf(choices, id) >= 0 || FixedDefault(profile, slot, id, choices) ? id : choices.FirstOrDefault();
        }

        internal static void RequireLegacy(string profile, params string[] ids)
        {
            if (TWLK_ExtensionRegistry.WeaponProfile(profile) != null || ids.Any(id => TWLK_ExtensionRegistry.Attachment(id) != null || TWLK_TacticalAttachments.IsPair(id) || TWLK_AttachmentSelection.HasMigration(profile, id)))
                throw new InvalidOperationException("Extension loadouts require TWLK_ModificationRequest; legacy integer encoding cannot represent extension IDs.");
        }
        public static bool IsValid(string profile, TWLK_BattleRifleLoadout loadout)
        {
            if (loadout == null || !TWLK_WeaponAttachmentProfiles.IsKnownProfile(profile)) return false;
            string barrel = TWLK_AttachmentSelection.CanonicalId(profile, TWLK_BattleRifleAttachmentSlot.Barrel, loadout.barrel);
            string feed = TWLK_AttachmentSelection.CanonicalId(profile, TWLK_BattleRifleAttachmentSlot.Feed, loadout.feed);
            return TWLK_StockMount.Valid(profile, loadout.stock) &&
                Contains(profile, TWLK_BattleRifleAttachmentSlot.Barrel, barrel, barrel) &&
                Contains(profile, TWLK_BattleRifleAttachmentSlot.Feed, feed, barrel) &&
                Contains(profile, TWLK_BattleRifleAttachmentSlot.Sight, loadout.sight, barrel) &&
                Contains(profile, TWLK_BattleRifleAttachmentSlot.Grip, loadout.grip, barrel) &&
                TWLK_TacticalAttachments.PairValid(profile, barrel, loadout.special, loadout.railKnife) &&
                Array.IndexOf(TWLK_WeaponAttachmentProfiles.OptionsFor(profile, TWLK_BattleRifleAttachmentSlot.Muzzle,
                    barrel, loadout.grip, loadout.special), loadout.muzzle) >= 0;
        }

        public static bool IsValid(TWLK_AutocannonLoadout loadout) => loadout != null && IsValid("Autocannon",
            new TWLK_BattleRifleLoadout { barrel = loadout.barrel, feed = loadout.feed, sight = loadout.sight,
                grip = loadout.grip, special = loadout.special, muzzle = loadout.muzzle, railKnife = loadout.railKnife });

        private static bool Contains(string profile, TWLK_BattleRifleAttachmentSlot slot, string id, string barrel)
        {
            if (TWLK_AttachmentSelection.PrimarySlot(slot))
                return TWLK_AttachmentSelection.ContainsRetained(profile, slot, id, barrel);
            var choices = TWLK_WeaponAttachmentProfiles.OptionsFor(profile, slot, barrel);
            return Array.IndexOf(choices, id) >= 0 || FixedDefault(profile, slot, id, choices);
        }

        // A fixed structure may retain its canonical saved ID while exposing no
        // interchangeable parts. Preserve that ID without opening another slot.
        private static bool FixedDefault(string profile, TWLK_BattleRifleAttachmentSlot slot, string id, string[] choices) =>
            choices.Length == 1 && choices[0] == null &&
            ((slot == TWLK_BattleRifleAttachmentSlot.Barrel && id == TWLK_WeaponAttachmentProfiles.DefaultBarrel(profile)) ||
             (slot == TWLK_BattleRifleAttachmentSlot.Feed && id == TWLK_WeaponAttachmentProfiles.DefaultFeed(profile)));
    }
}
