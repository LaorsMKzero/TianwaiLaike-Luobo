using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace TWLK
{
    // Display the real, research-gated modification catalog. These rows are
    // presentation data only: no proxy Defs, recipes or research are registered.
    internal static class TWLK_ResearchUnlockDisplay
    {
        internal sealed class UnlockRow
        {
            internal readonly string Id, Label, Description, Kind;
            internal readonly List<string> Profiles = new List<string>();
            internal string Research;
            internal string DisplayLabel, Tooltip;
            private float measuredWidth = -1f, measuredHeight;
            internal UnlockRow(string id, string label, string description, string kind)
            { Id = id; Label = label; Description = description; Kind = kind; }
            internal float Height(float width)
            {
                if (measuredWidth != width)
                { measuredWidth = width; measuredHeight = Mathf.Max(24f, Text.CalcHeight(DisplayLabel ?? Label, width)); }
                return measuredHeight;
            }
        }

        private static readonly List<UnlockRow> Empty = new List<UnlockRow>();
        private static readonly Dictionary<string, List<UnlockRow>> Rows = new Dictionary<string, List<UnlockRow>>(StringComparer.Ordinal);
        private static LoadedLanguage language;
        private static int thingCount = -1, attachmentCount = -1, ammoCount = -1;

        internal static IReadOnlyList<UnlockRow> For(ResearchProjectDef research)
        {
            if (research == null || !research.defName.StartsWith("TWLK_Research_", StringComparison.Ordinal)) return Empty;
            Ensure();
            return Rows.TryGetValue(research.defName, out var rows) ? rows : Empty;
        }

        private static void Ensure()
        {
            int things = DefDatabase<ThingDef>.AllDefsListForReading.Count;
            int attachments = DefDatabase<TWLK_AttachmentDef>.AllDefsListForReading.Count;
            int ammunition = DefDatabase<TWLK_AmmoDef>.AllDefsListForReading.Count;
            if (ReferenceEquals(language, LanguageDatabase.activeLanguage) && thingCount == things
                && attachmentCount == attachments && ammoCount == ammunition) return;
            language = LanguageDatabase.activeLanguage; thingCount = things;
            attachmentCount = attachments; ammoCount = ammunition;
            Rows.Clear();
            var byId = new Dictionary<string, UnlockRow>(StringComparer.Ordinal);
            foreach (ThingDef weapon in DefDatabase<ThingDef>.AllDefsListForReading)
            {
                string profile = null;
                if (weapon.comps != null)
                    foreach (CompProperties comp in weapon.comps)
                    {
                        if (comp is CompProperties_TWLK_Autocannon) { profile = "Autocannon"; break; }
                        if (comp is CompProperties_TWLK_SingleShotFireModes rifle && rifle.enableAttachments)
                        { profile = TWLK_WeaponAttachmentProfiles.Normalize(rifle.attachmentProfile); break; }
                        if (comp is CompProperties_TWLK_MeleeModular melee)
                        { profile = melee.attachmentProfile; break; }
                    }
                if (profile == null) continue;
                var barrels = TWLK_WeaponAttachmentProfiles.OptionsFor(profile, TWLK_BattleRifleAttachmentSlot.Barrel);
                var barrelCases = new List<string> { null };
                if (barrels != null) foreach (string barrel in barrels) if (barrel != null) barrelCases.Add(barrel);
                foreach (string barrel in barrelCases)
                    foreach (TWLK_BattleRifleAttachmentSlot slot in Enum.GetValues(typeof(TWLK_BattleRifleAttachmentSlot)))
                        foreach (string id in TWLK_WeaponAttachmentProfiles.OptionsFor(profile, slot, barrel) ?? Array.Empty<string>())
                        {
                            if (id == null) continue;
                            string research = TWLK_ResearchUnlocks.ResearchForAttachment(id);
                            if (string.IsNullOrEmpty(research) || !research.StartsWith("TWLK_Research_", StringComparison.Ordinal)) continue;
                            if (!byId.TryGetValue(id, out var row))
                            {
                                string label = TWLK_WeaponAttachmentProfiles.AttachmentLabel(profile, id);
                                string description = TWLK_WeaponAttachmentProfiles.AttachmentDescription(profile, id);
                                if (TWLK_ResearchProgression.TryPart(id, out var planned) && planned.FactionTechnologyPending)
                                    description += "\n" + TWLK_Translation.Get("TWLK_Research_FactionTechnologyPending");
                                row = new UnlockRow(id, label, description, "Attachment") { Research = research };
                                byId.Add(id, row); Add(research, row);
                            }
                            string weaponName = TWLK_WeaponAttachmentProfiles.DisplayName(profile);
                            if (!row.Profiles.Contains(weaponName)) row.Profiles.Add(weaponName);
                        }
            }
            var activeAmmo = new HashSet<TWLK_AmmoDef>();
            foreach (var caliber in DefDatabase<TWLK_AmmoCaliberDef>.AllDefsListForReading)
                if (!caliber.reservedForFuture && caliber.entries != null)
                    foreach (var entry in caliber.entries) if (entry?.ammo != null) activeAmmo.Add(entry.ammo);
            foreach (var ammo in DefDatabase<TWLK_AmmoDef>.AllDefsListForReading)
            {
                if (ammo.unlockResearch == null || !ammo.unlockResearch.defName.StartsWith("TWLK_Research_", StringComparison.Ordinal)) continue;
                string text = ammo.LabelCap;
                if (!activeAmmo.Contains(ammo)) text += " (" + TWLK_Translation.Get("TWLK_ResearchExtra_Reserved") + ")";
                Add(ammo.unlockResearch.defName, new UnlockRow(ammo.defName, text, ammo.description, "Ammo") { Research = ammo.unlockResearch.defName });
            }
            foreach (var rows in Rows.Values)
            {
                foreach (var row in rows)
                {
                    // Gun-specific magazines/barrels often share generic labels.
                    // Show their weapon name inline; shared accessories stay one row.
                    row.DisplayLabel = row.Kind == "Attachment" && row.Profiles.Count == 1
                        ? row.Profiles[0] + ": " + row.Label : row.Label;
                    row.Tooltip = row.Description ?? string.Empty;
                    if (row.Profiles.Count > 0) row.Tooltip += "\n\n" + TWLK_Translation.Get("TWLK_ResearchExtra_Weapons") + ": " + string.Join(", ", row.Profiles);
                }
                rows.Sort((a, b) => string.Compare(a.DisplayLabel, b.DisplayLabel, StringComparison.CurrentCulture));
            }
        }

        private static void Add(string research, UnlockRow row)
        {
            if (!Rows.TryGetValue(research, out var rows)) Rows.Add(research, rows = new List<UnlockRow>());
            rows.Add(row);
        }

        internal static float Draw(Rect rect, Rect visibleRect, ResearchProjectDef project, float originalHeight)
        {
            var rows = For(project);
            if (rows.Count == 0) return originalHeight;
            float y = rect.yMin + originalHeight + (originalHeight > 0f ? 10f : 0f);
            float width = Mathf.Max(1f, rect.width - 6f);
            string header = TWLK_Translation.Get("TWLK_ResearchExtra_Title");
            float height = Text.CalcHeight(header, width);
            Rect heading = new Rect(rect.x, y, width, height);
            if (visibleRect.Overlaps(heading)) Widgets.Label(heading, header);
            y += height + 4f;
            foreach (var row in rows)
            {
                height = row.Height(Mathf.Max(1f, width - 6f));
                Rect line = new Rect(rect.x + 6f, y, Mathf.Max(1f, width - 6f), height);
                if (visibleRect.Overlaps(line))
                {
                    Widgets.Label(line, row.DisplayLabel ?? row.Label);
                    if (!string.IsNullOrEmpty(row.Tooltip)) TooltipHandler.TipRegion(line, row.Tooltip);
                }
                y += height + 2f;
            }
            return y - rect.yMin;
        }
    }

    [HarmonyPatch(typeof(MainTabWindow_Research), "DrawUnlockableHyperlinks")]
    internal static class TWLK_ResearchUnlockDisplayPatch
    {
        // Native drawing advances its Rect argument. Preserve the original origin
        // so appended rows occupy exactly the height returned to the caller.
        private static void Prefix(Rect rect, out Rect __state) { __state = rect; }

        private static void Postfix(Rect __state, Rect visibleRect, ResearchProjectDef project, ref float __result)
        { __result = TWLK_ResearchUnlockDisplay.Draw(__state, visibleRect, project, __result); }
    }
}
