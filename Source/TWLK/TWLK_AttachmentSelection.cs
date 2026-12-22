using System;
using System.Collections.Generic;
using Verse;

namespace TWLK
{
    // Presentation policy only. Parts, visuals, research, costs and the legacy
    // wire tables remain owned by their existing definitions.
    public sealed class TWLK_AttachmentSelectionDef : Def
    {
        public string profile;
        public TWLK_BattleRifleAttachmentSlot slot;
        // Null inherits the merged catalog; an explicit empty list hides it.
        public List<string> allowedIds;
        public List<string> retiredIds;
        public List<TWLK_AttachmentSelectionAlias> aliases;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (string.IsNullOrWhiteSpace(profile)) yield return "Selection requires a weapon profile.";
            if (!TWLK_AttachmentSelection.PrimarySlot(slot)) yield return "Selection supports only Barrel and Feed.";
            foreach (string error in IdErrors(allowedIds, "allowedIds")) yield return error;
            foreach (string error in IdErrors(retiredIds, "retiredIds")) yield return error;
            if (allowedIds != null) foreach (string id in allowedIds)
                if (id != TWLK_AttachmentSelection.LegacyId(id))
                    yield return "A selectable ID must retain its own canonical identity: " + id;
            if (allowedIds != null && retiredIds != null)
                foreach (string id in allowedIds)
                    if (retiredIds.Contains(id)) yield return "An ID cannot be both allowed and retired: " + id;
            var edges = new Dictionary<string, string>(StringComparer.Ordinal);
            if (aliases != null) foreach (var alias in aliases)
            {
                if (alias == null || string.IsNullOrWhiteSpace(alias.from) || string.IsNullOrWhiteSpace(alias.to))
                { yield return "An alias requires nonempty from/to IDs."; continue; }
                if (alias.from != alias.from.Trim() || alias.to != alias.to.Trim())
                    yield return "Alias IDs must not contain leading or trailing whitespace.";
                if (alias.from != TWLK_AttachmentSelection.LegacyId(alias.from))
                    yield return "Existing legacy aliases remain authoritative; use their canonical source: " + alias.from;
                if (allowedIds != null && allowedIds.Contains(alias.from))
                    yield return "A selectable ID cannot immediately migrate to a different identity: " + alias.from;
                if (allowedIds == null && (retiredIds == null || !retiredIds.Contains(alias.from)))
                    yield return "Without a whitelist, retire each alias source from the menu: " + alias.from;
                if (alias.from == alias.to || edges.ContainsKey(alias.from))
                { yield return "An alias source must be unique and different from its target: " + alias.from; continue; }
                edges.Add(alias.from, alias.to);
            }
            foreach (string start in edges.Keys)
            {
                string current = start;
                var visited = new HashSet<string>(StringComparer.Ordinal);
                while (edges.TryGetValue(current, out var next))
                {
                    if (!visited.Add(current)) { yield return "Selection alias cycle at " + start; break; }
                    current = TWLK_AttachmentSelection.LegacyId(next);
                }
            }
        }

        private static IEnumerable<string> IdErrors(List<string> ids, string field)
        {
            if (ids == null) yield break;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (string id in ids)
                if (string.IsNullOrWhiteSpace(id) || id != id.Trim() || !seen.Add(id))
                    yield return field + " requires unique, nonempty, unpadded IDs.";
        }
    }

    public sealed class TWLK_AttachmentSelectionAlias
    {
        public string from, to;
    }

    public static class TWLK_AttachmentSelection
    {
        private sealed class Rule
        {
            internal readonly TWLK_AttachmentSelectionDef Def;
            internal readonly HashSet<string> Retired;
            internal readonly Dictionary<string, string> Aliases = new Dictionary<string, string>(StringComparer.Ordinal);
            internal Rule(TWLK_AttachmentSelectionDef def)
            {
                Def = def;
                Retired = new HashSet<string>(def.retiredIds ?? new List<string>(), StringComparer.Ordinal);
                if (def.aliases != null) foreach (var alias in def.aliases) Aliases.Add(alias.from, LegacyId(alias.to));
            }
        }

        private static int count = -1;
        private static readonly Dictionary<string, Rule[]> Rules = new Dictionary<string, Rule[]>(StringComparer.Ordinal);

        internal static bool PrimarySlot(TWLK_BattleRifleAttachmentSlot slot) =>
            slot == TWLK_BattleRifleAttachmentSlot.Barrel || slot == TWLK_BattleRifleAttachmentSlot.Feed;

        internal static string LegacyId(string id) =>
            TWLK_CommonAttachmentRemoval.CanonicalId(TWLK_MilitiaPDW.CanonicalId(id));

        private static void Ensure()
        {
            var defs = DefDatabase<TWLK_AttachmentSelectionDef>.AllDefsListForReading;
            if (count == defs.Count) return;
            Rules.Clear();
            var occupied = new HashSet<string>(StringComparer.Ordinal);
            foreach (var def in defs)
            {
                if (def == null) continue;
                bool valid = true;
                foreach (string error in def.ConfigErrors())
                { valid = false; Log.Error("[TWLK] Invalid selection " + def.defName + ": " + error); }
                if (!valid) continue;
                string profile = TWLK_WeaponAttachmentProfiles.Normalize(def.profile);
                int slotIndex = def.slot == TWLK_BattleRifleAttachmentSlot.Barrel ? 0 : 1;
                if (!Rules.TryGetValue(profile, out var slots)) Rules.Add(profile, slots = new Rule[2]);
                string key = profile + "|" + def.slot;
                if (!occupied.Add(key))
                {
                    slots[slotIndex] = null;
                    Log.Error("[TWLK] Duplicate selection rules for " + key + "; no rule is applied to that slot.");
                }
                else slots[slotIndex] = new Rule(def);
            }
            count = defs.Count;
        }

        private static Rule For(string profile, TWLK_BattleRifleAttachmentSlot slot)
        {
            if (!PrimarySlot(slot)) return null;
            Ensure();
            // Save/request access performs dictionary lookups without allocating
            // a fresh profile/slot key on every call.
            return Rules.TryGetValue(TWLK_WeaponAttachmentProfiles.Normalize(profile), out var slots)
                ? slots[slot == TWLK_BattleRifleAttachmentSlot.Barrel ? 0 : 1] : null;
        }

        // Use at save/request/preset/component boundaries, not in the old index
        // tables. New artwork IDs must not reuse an existing legacy alias.
        public static string CanonicalId(string profile, TWLK_BattleRifleAttachmentSlot slot, string id)
        {
            if (!PrimarySlot(slot)) return id;
            id = LegacyId(id);
            if (id == null) return null;
            var rule = For(profile, slot);
            if (rule == null) return id;
            string original = id;
            for (int remaining = rule.Aliases.Count; remaining > 0 && rule.Aliases.TryGetValue(id, out var next); remaining--)
                id = next;
            if (id != original)
            {
                var targets = TWLK_WeaponAttachmentProfiles.RetainedOptionsFor(profile, slot, null) ?? Array.Empty<string>();
                string factory = slot == TWLK_BattleRifleAttachmentSlot.Barrel
                    ? TWLK_WeaponAttachmentProfiles.DefaultBarrel(profile) : TWLK_WeaponAttachmentProfiles.DefaultFeed(profile);
                if (Array.IndexOf(targets, id) < 0 && id != factory)
                {
                    Log.WarningOnce("[TWLK] Selection alias target is unavailable; retaining saved ID " + original + ": " + id,
                        ("selection-alias|" + rule.Def.defName + "|" + original).GetHashCode());
                    return original;
                }
            }
            return id;
        }

        internal static bool HasMigration(string profile, string id) =>
            CanonicalId(profile, TWLK_BattleRifleAttachmentSlot.Barrel, id) != LegacyId(id) ||
            CanonicalId(profile, TWLK_BattleRifleAttachmentSlot.Feed, id) != LegacyId(id);

        // Called once the inherited and XML catalogs have both been merged.
        // A whitelist filters real supported entries; it never registers parts.
        internal static string[] FilterMerged(string profile, TWLK_BattleRifleAttachmentSlot slot, string[] merged)
        {
            var rule = For(profile, slot);
            if (rule == null) return merged;
            merged = merged ?? Array.Empty<string>();
            var result = new List<string>();
            if (rule.Def.allowedIds == null)
            {
                foreach (string id in merged)
                    if (id == null || !rule.Retired.Contains(id)) result.Add(id);
            }
            else
            {
                // A saved factory Standard can be absent from a noBarrel legacy
                // menu (NRF2000). An explicit whitelist may expose that identity.
                string factory = slot == TWLK_BattleRifleAttachmentSlot.Barrel
                    ? TWLK_WeaponAttachmentProfiles.DefaultBarrel(profile) : TWLK_WeaponAttachmentProfiles.DefaultFeed(profile);
                foreach (string id in rule.Def.allowedIds)
                {
                    if (rule.Retired.Contains(id)) continue;
                    if (Array.IndexOf(merged, id) >= 0 || id == factory) result.Add(id);
                    else Log.WarningOnce("[TWLK] Selection " + rule.Def.defName + " references an unavailable or unsupported ID: " + id,
                        ("selection|" + rule.Def.defName + "|" + id).GetHashCode());
                }
            }
            return result.ToArray();
        }

        // Compatibility means the part was valid before this presentation
        // filter. Hiding an item alone does not invalidate saved state or jobs.
        internal static bool ContainsRetained(string profile, TWLK_BattleRifleAttachmentSlot slot, string id, string barrel)
        {
            id = CanonicalId(profile, slot, id);
            barrel = CanonicalId(profile, TWLK_BattleRifleAttachmentSlot.Barrel, barrel);
            var options = TWLK_WeaponAttachmentProfiles.RetainedOptionsFor(profile, slot, barrel) ?? Array.Empty<string>();
            if (Array.IndexOf(options, id) >= 0) return true;
            return slot == TWLK_BattleRifleAttachmentSlot.Barrel && id == TWLK_WeaponAttachmentProfiles.DefaultBarrel(profile)
                || slot == TWLK_BattleRifleAttachmentSlot.Feed && id == TWLK_WeaponAttachmentProfiles.DefaultFeed(profile);
        }

        internal static void Migrate(string profile, TWLK_BattleRifleLoadout loadout)
        {
            if (loadout == null) return;
            loadout.barrel = CanonicalId(profile, TWLK_BattleRifleAttachmentSlot.Barrel, loadout.barrel);
            loadout.feed = CanonicalId(profile, TWLK_BattleRifleAttachmentSlot.Feed, loadout.feed);
        }

        internal static void Migrate(TWLK_AutocannonLoadout loadout)
        {
            if (loadout == null) return;
            loadout.barrel = CanonicalId("Autocannon", TWLK_BattleRifleAttachmentSlot.Barrel, loadout.barrel);
            loadout.feed = CanonicalId("Autocannon", TWLK_BattleRifleAttachmentSlot.Feed, loadout.feed);
        }
    }
}
