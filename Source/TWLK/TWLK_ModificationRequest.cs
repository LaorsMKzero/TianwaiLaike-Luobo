using System;
using System.Collections.Generic;
using System.Linq;
using Verse;
using Verse.AI;

namespace TWLK
{
    /// <summary>A saved modification draft. Slot IDs and attachment IDs never depend on menu order.</summary>
    public sealed class TWLK_ModificationRequest : IExposable
    {
        public const int CurrentVersion = 1;
        internal const int JobMarker = 0x40000000;
        private int version = CurrentVersion;
        private string profile;
        private Dictionary<string, string> slots = new Dictionary<string, string>(StringComparer.Ordinal);

        public int Version => version;
        public string Profile => profile;
        public IEnumerable<KeyValuePair<string, string>> Selections => new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(slots);

        public TWLK_ModificationRequest() { }

        public TWLK_ModificationRequest(string profile, IEnumerable<KeyValuePair<string, string>> selections)
        {
            this.profile = profile;
            if (selections == null) return;
            foreach (var item in selections)
            {
                if (string.IsNullOrEmpty(item.Key)) throw new ArgumentException("A modification slot requires a stable ID.");
                if (slots.ContainsKey(item.Key)) throw new ArgumentException("Duplicate modification slot: " + item.Key);
                slots.Add(item.Key, CanonicalSlot(item.Key, item.Value));
            }
        }

        private string CanonicalSlot(string slotId, string id) => slotId == "Barrel"
            ? TWLK_AttachmentSelection.CanonicalId(profile, TWLK_BattleRifleAttachmentSlot.Barrel, id)
            : slotId == "Feed" ? TWLK_AttachmentSelection.CanonicalId(profile, TWLK_BattleRifleAttachmentSlot.Feed, id)
            : TWLK_CommonAttachmentRemoval.CanonicalId(id);

        public string AttachmentFor(string slotId) => slots.TryGetValue(slotId, out string id) ? CanonicalSlot(slotId, id) : null;

        public TWLK_ModificationRequest Clone() => new TWLK_ModificationRequest(profile, slots) { version = this.version };

        internal bool NormalizeLegacyKnifeSlots()
        {
            if (!TWLK_RailKnifeMounts.IsKnife(AttachmentFor("Special"))) return false;
            slots["RailKnife"] = slots["Special"];
            slots["Special"] = null;
            return true;
        }

        public void BindTo(Job job, Thing weapon, TWLK_AttachmentVisualAdjustment visual = null)
        {
            if (job == null || weapon == null) throw new ArgumentNullException(job == null ? nameof(job) : nameof(weapon));
            if (version != CurrentVersion || string.IsNullOrEmpty(profile))
                throw new InvalidOperationException("Unsupported or incomplete modification request.");
            TWLK_AttachmentInstallState.SetRequest(job, weapon, this, visual);
        }

        public static bool TryRead(Job job, out TWLK_ModificationRequest request)
        {
            request = TWLK_AttachmentInstallState.RequestFor(job)?.Clone();
            return request != null;
        }

        public static TWLK_ModificationRequest ForRifle(string profile, TWLK_BattleRifleLoadout loadout)
        {
            if (loadout == null) throw new ArgumentNullException(nameof(loadout));
            return new TWLK_ModificationRequest(TWLK_WeaponAttachmentProfiles.Normalize(profile), new Dictionary<string, string>
            {
                ["Barrel"] = loadout.barrel, ["Feed"] = loadout.feed, ["Sight"] = loadout.sight,
                ["Grip"] = loadout.grip, ["Special"] = loadout.special, ["Muzzle"] = loadout.muzzle,
                ["RailKnife"] = loadout.railKnife, ["Stock"] = loadout.stock
            });
        }

        public static TWLK_ModificationRequest ForAutocannon(TWLK_AutocannonLoadout loadout)
        {
            if (loadout == null) throw new ArgumentNullException(nameof(loadout));
            return ForRifle("Autocannon", new TWLK_BattleRifleLoadout
            {
                barrel = loadout.barrel, feed = loadout.feed, sight = loadout.sight,
                grip = loadout.grip, special = loadout.special, muzzle = loadout.muzzle, railKnife = loadout.railKnife
            });
        }

        internal bool TryRifle(string expectedProfile, out TWLK_BattleRifleLoadout loadout)
        {
            loadout = null;
            if (version != CurrentVersion || !string.Equals(profile, expectedProfile, StringComparison.Ordinal)) return false;
            foreach (string key in new[] { "Barrel", "Feed", "Sight", "Grip", "Special", "Muzzle" })
                if (!slots.ContainsKey(key)) return false;
            foreach (string key in slots.Keys)
                if (key != "Barrel" && key != "Feed" && key != "Sight" && key != "Grip" && key != "Special" && key != "Muzzle" && key != "RailKnife" && key != "Stock")
                    return false; // A custom adapter must handle any additional slots explicitly.
            loadout = new TWLK_BattleRifleLoadout
            {
                barrel = AttachmentFor("Barrel"), feed = AttachmentFor("Feed"), sight = AttachmentFor("Sight"),
                grip = AttachmentFor("Grip"), special = AttachmentFor("Special"), muzzle = AttachmentFor("Muzzle"),
                railKnife = AttachmentFor("RailKnife"), stock = AttachmentFor("Stock")
            };
            if ((expectedProfile == "AK55" || expectedProfile == "VolunteerRookieRifle") && string.IsNullOrEmpty(loadout.barrel))
                loadout.barrel = TWLK_WeaponAttachmentProfiles.DefaultBarrel(expectedProfile);
            if (!TWLK_StockMount.Valid(expectedProfile, loadout.stock)) return false;
            TWLK_TacticalAttachments.NormalizeLegacy(ref loadout.special, ref loadout.railKnife);
            TWLK_CommonAttachmentRemoval.CleanDisabledSlots(expectedProfile, loadout);
            return true;
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref version, "version", CurrentVersion);
            Scribe_Values.Look(ref profile, "profile");
            Scribe_Collections.Look(ref slots, "slots", LookMode.Value, LookMode.Value);
            if (slots == null) slots = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string key in slots.Keys.ToArray())
                slots[key] = CanonicalSlot(key, slots[key]);
        }
    }
}
