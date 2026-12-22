using System;
using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace TWLK
{
    internal sealed class TWLK_AttachmentBrowser
    {
        private sealed class Entry
        {
            public string Id, Label, Description, Tip, LockedReason;
            public bool Unlocked;
            public float Height, Top, LabelHeight;
        }
        private string search = string.Empty;
        private bool unlockedOnly;
        private Vector2 scroll;
        private Vector2 detailScroll;
        private readonly List<Entry> entries = new List<Entry>();
        private readonly List<Entry> visible = new List<Entry>();
        private string[] cachedOptions;
        private float nextResearchCheck;
        private float layoutWidth = -1f;
        private bool filterDirty = true;
        private string categoryKind;
        private int category;
        private readonly Dictionary<string, int> categories = new Dictionary<string, int>();
        private Func<string, int> categoryFor;
        private Func<string, Texture2D> thumbnailFor;
        private string detailText;
        private float detailWidth = -1f;
        private float detailHeight;
        private readonly string installedText = TWLK_Translation.Get("TWLK_UI_Installed");
        private readonly string pendingText = TWLK_Translation.Get("TWLK_UI_Draft");
        private readonly string availableText = TWLK_Translation.Get("TWLK_UI_Available");
        private readonly string lockedText = TWLK_Translation.Get("TWLK_UI_Locked");

        public void ResetScroll()
        {
            scroll = Vector2.zero;
            detailScroll = Vector2.zero;
        }

        private void RefreshEntries(string[] options, Func<string, string> label,
            Func<string, string> description, Func<string, bool> unlocked, Func<string, string> lockedReason)
        {
            if (!ReferenceEquals(cachedOptions, options))
            {
                cachedOptions = options;
                entries.Clear();
                if (options != null)
                    foreach (string option in options)
                    {
                        string name = label(option);
                        string desc = description(option);
                        entries.Add(new Entry { Id = option, Label = name,
                            Description = TWLK_WeaponModificationUi.FormatAttachmentDescription(desc),
                            Tip = name + "\n" + desc });
                    }
                SortTieredEntries();
                filterDirty = true;
                nextResearchCheck = 0f;
            }
            if (Time.realtimeSinceStartup < nextResearchCheck) return;
            nextResearchCheck = Time.realtimeSinceStartup + 0.5f;
            foreach (Entry entry in entries)
            {
                bool available = unlocked(entry.Id);
                if (entry.Unlocked != available) filterDirty = true;
                entry.Unlocked = available;
                entry.LockedReason = available ? string.Empty : lockedReason(entry.Id);
            }
        }

        private void SortTieredEntries()
        {
            var indices = new List<int>();
            for (int i = 0; i < entries.Count; i++)
                if (TryDisplayTier(entries[i].Id, out _, out _)) indices.Add(i);
            for (int i = 1; i < indices.Count; i++)
            {
                Entry current = entries[indices[i]];
                TryDisplayTier(current.Id, out _, out float tier);
                int j = i - 1;
                while (j >= 0)
                {
                    TryDisplayTier(entries[indices[j]].Id, out _, out float previous);
                    if (previous <= tier) break;
                    entries[indices[j + 1]] = entries[indices[j]]; j--;
                }
                entries[indices[j + 1]] = current;
            }
        }

        private static bool TryDisplayTier(string id, out string family, out float tier)
        {
            family = null;
            tier = 0;
            if (string.IsNullOrEmpty(id)) return false;
            // Explicit display roles, independent of stable IDs, material tiers
            // and serialized option arrays. Micro reflex bridges levels 1 and 2.
            switch (id)
            {
                case "TWLK_Field_Microreflex_I": family = "TWLK_CommonSight_Close"; tier = 1.5f; return true;
                case "TWLK_Field_Prism_I": family = "TWLK_CommonSight_Medium"; tier = 2; return true;
                case "TWLK_Field_Scoutscope_I": family = "TWLK_CommonSight_Long"; tier = 3; return true;
                case "TWLK_Field_Thermal_I": family = "TWLK_CommonSight_Long"; tier = 4; return true;
                case "TWLK_Field_Illuminator_I": family = "TWLK_CommonGrip"; tier = 1; return true;
                case "TWLK_Field_Handstop_I": family = "TWLK_CommonGrip"; tier = 3; return true;
                case "TWLK_Field_Angledgrip_I": family = "TWLK_CommonGrip"; tier = 5; return true;
                case "TWLK_Field_Rangefinder_I": family = "TWLK_CommonLaser"; tier = 5; return true;
            }
            // Laser IDs are historical identities, not levels: _5 is level 3, _3 is 4, _4 is 5.
            // Reuse the rail conversion's existing level order without changing serialized arrays.
            tier = Array.IndexOf(TWLK_CommonParts.TopLasers, id);
            if (tier > 0) { family = "TWLK_CommonLaser"; return true; }
            tier = Array.IndexOf(TWLK_CommonParts.SideLasers, id);
            if (tier > 0) { family = "TWLK_CommonLaser_Side"; return true; }

            bool sideLaser = id.StartsWith("TWLK_CommonLaser_", StringComparison.Ordinal)
                && id.EndsWith("_Side", StringComparison.Ordinal);
            string levelId = sideLaser ? id.Substring(0, id.Length - "_Side".Length) : id;
            int separator = levelId.LastIndexOf('_');
            if (separator < 0 || !int.TryParse(levelId.Substring(separator + 1), out int level) || level <= 0)
                return false;
            tier = level;
            family = levelId.Substring(0, separator) + (sideLaser ? "_Side" : string.Empty);
            // These libraries explicitly use the numeric suffix as their displayed level.
            // Capacity/model numbers in other attachment IDs must not become inferred levels.
            return family == "TWLK_CommonLaser" || family == "TWLK_CommonLaser_Side"
                || family == "TWLK_CommonGrip" || family == "TWLK_CommonSight_Close"
                || family == "TWLK_CommonSight_Medium" || family == "TWLK_CommonSight_Long"
                || family == "TWLK_Muzzle_Brake" || family == "TWLK_Muzzle_Flash"
                || family == "TWLK_Muzzle_Suppressor";
        }

        private void ResolveRows(float width)
        {
            if (!filterDirty && Mathf.Approximately(layoutWidth, width)) return;
            layoutWidth = width;
            visible.Clear();
            string query = search.Trim();
            Text.Font = GameFont.Small;
            float y = 0f;
            foreach (Entry entry in entries)
            {
                if (categoryFor != null && category > 0 && entry.Id != null && categoryFor(entry.Id) != category - 1) continue;
                if (unlockedOnly && !entry.Unlocked) continue;
                if (query.Length > 0 && entry.Label.IndexOf(query, StringComparison.CurrentCultureIgnoreCase) < 0) continue;
                entry.LabelHeight = Mathf.Max(26f, Text.CalcHeight(entry.Label, Mathf.Max(1f, width - 86f)) + 2f);
                entry.Height = Mathf.Max(64f, entry.LabelHeight + 30f);
                entry.Top = y;
                y += entry.Height + 4f;
                visible.Add(entry);
            }
            filterDirty = false;
        }

        public void Draw(Rect rect, string title, string[] options, string selected,
            string installed, Func<string, string> label, Func<string, string> description,
            Func<string, bool> unlocked, Func<string, string> lockedReason, Action<string> select,
            string group = null, Func<string, Texture2D> thumbnail = null)
        {
            if (categoryKind != group)
            {
                categoryKind = group;
                category = group != null && categories.TryGetValue(group, out int remembered) ? remembered : 0;
                filterDirty = true;
                ResetScroll();
            }
            categoryFor = group == "Muzzle" ? TWLK_NewMuzzleParts.Category
                : group == "Sight" ? TWLK_AttachmentThumbnails.SightCategory : (Func<string, int>)null;
            thumbnailFor = thumbnail;
            RefreshEntries(options, label, description, unlocked, lockedReason);
            Rect inner = rect.ContractedBy(10f);
            TWLK_WeaponModificationUi.DrawHeader(new Rect(inner.x, inner.y, inner.width, 36f), title, null);
            float categoryHeight = group == null ? 0f : 36f;
            if (group != null)
            {
                float buttonWidth = (inner.width - 12f) / 4f;
                for (int i = 0; i < 4; i++)
                    if (TWLK_WeaponModificationUi.Button(new Rect(inner.x + i * (buttonWidth + 4f), inner.y + 42f, buttonWidth, 30f),
                        i == 0 ? TWLK_WorkbenchTheme.Tr("AllParts") : TWLK_Translation.Get("TWLK_AttachmentCategory_" + group + (i - 1)), category == i))
                    { category = i; categories[group] = i; filterDirty = true; ResetScroll(); }
            }
            Rect searchRect = new Rect(inner.x, inner.y + 44f + categoryHeight, inner.width, 30f);
            Text.Font = GameFont.Small;
            GUI.SetNextControlName("TWLK_AttachmentSearch");
            string nextSearch = Widgets.TextField(searchRect, search, 60);
            TooltipHandler.TipRegion(searchRect, TWLK_Translation.Get("TWLK_UI_SearchAttachments"));
            if (nextSearch.NullOrEmpty() && GUI.GetNameOfFocusedControl() != "TWLK_AttachmentSearch")
                TWLK_WeaponModificationUi.Label(searchRect.ContractedBy(6f, 0f),
                    TWLK_Translation.Get("TWLK_UI_SearchAttachments"), TWLK_WeaponModificationUi.TextDimColor);
            if (nextSearch != search)
            {
                search = nextSearch;
                filterDirty = true;
                ResetScroll();
            }
            bool previousFilter = unlockedOnly;
            Widgets.CheckboxLabeled(new Rect(inner.x, inner.y + 80f + categoryHeight, inner.width, 26f),
                TWLK_Translation.Get("TWLK_UI_UnlockedOnly"), ref unlockedOnly);
            if (previousFilter != unlockedOnly) { filterDirty = true; ResetScroll(); }

            float remaining = Mathf.Max(1f, inner.height - 116f - categoryHeight);
            float descriptionHeight = remaining >= 200f ? Mathf.Min(152f, remaining * 0.34f) : 0f;
            Rect listRect = new Rect(inner.x, inner.y + 114f + categoryHeight, inner.width,
                Mathf.Max(1f, remaining - descriptionHeight - (descriptionHeight > 0f ? 12f : 0f)));
            float viewWidth = Mathf.Max(1f, listRect.width - TWLK_WeaponModificationUi.ScrollbarWidth);
            ResolveRows(viewWidth);
            float contentHeight = visible.Count == 0 ? 28f
                : visible[visible.Count - 1].Top + visible[visible.Count - 1].Height;
            Widgets.BeginScrollView(listRect, ref scroll, new Rect(0f, 0f, viewWidth, contentHeight + (group == "Muzzle" ? 36f : 0f)));
            foreach (Entry entry in visible)
            {
                if (entry.Top + entry.Height < scroll.y || entry.Top > scroll.y + listRect.height) continue;
                Rect row = new Rect(0f, entry.Top, viewWidth, entry.Height);
                bool active = entry.Id == selected;
                if (TWLK_WeaponModificationUi.Button(row, string.Empty, active, entry.Unlocked))
                {
                    // Research is rechecked on input, even if the display cache is still fresh.
                    if (unlocked(entry.Id)) { select(entry.Id); selected = entry.Id; detailScroll = Vector2.zero; }
                }
                Texture2D thumb = Event.current.type == EventType.Repaint ? thumbnailFor?.Invoke(entry.Id) : null;
                if (thumb != null) GUI.DrawTexture(new Rect(row.x + 6f, row.y + (row.height - 56f) * .5f, 56f, 56f), thumb, ScaleMode.ScaleToFit);
                GUI.color = entry.Unlocked ? Color.white : TWLK_WeaponModificationUi.TextDimColor;
                Text.Font = GameFont.Small;
                Text.Anchor = TextAnchor.UpperLeft;
                Widgets.Label(TWLK_WeaponModificationUi.PixelRect(new Rect(row.x + 72f, row.y + 2f,
                    row.width - 80f, entry.LabelHeight)), entry.Label);
                GUI.color = Color.white;
                string state = !entry.Unlocked ? lockedText : entry.Id == installed ? installedText
                    : active ? pendingText : availableText;
                TWLK_WeaponModificationUi.Label(new Rect(row.x + 72f, row.y + entry.LabelHeight + 2f,
                    row.width - 80f, 26f), state, !entry.Unlocked ? TWLK_WeaponModificationUi.WarningColor
                    : active ? TWLK_WeaponModificationUi.AccentColor : TWLK_WeaponModificationUi.TextDimColor);
                if (Mouse.IsOver(row))
                    TooltipHandler.TipRegion(row, entry.Tip + (entry.Unlocked ? string.Empty : "\n" + entry.LockedReason));
            }
            if (visible.Count == 0 || (group == "Muzzle" && visible.TrueForAll(e => e.Id == null)))
                TWLK_WeaponModificationUi.Label(new Rect(4f, visible.Count > 0 ? contentHeight + 4f : 0f, viewWidth - 8f, 28f),
                    TWLK_Translation.Get(group == "Muzzle" && search.NullOrEmpty() ? "TWLK_UI_EmptyCategory" : "TWLK_UI_NoMatches"), TWLK_WeaponModificationUi.TextDimColor);
            Widgets.EndScrollView();

            if (descriptionHeight <= 0f) return;
            Entry chosen = null;
            foreach (Entry entry in entries)
                if (entry.Id == selected) { chosen = entry; break; }
            if (chosen == null) return;
            Rect detail = new Rect(inner.x, inner.yMax - descriptionHeight, inner.width, descriptionHeight);
            Widgets.DrawBoxSolid(new Rect(detail.x, detail.y, detail.width, 1f), TWLK_WeaponModificationUi.AccentColor);
            TWLK_WeaponModificationUi.Label(new Rect(detail.x, detail.y + 2f, detail.width, 28f),
                TWLK_Translation.Get("TWLK_UI_AttachmentDetails"), TWLK_WeaponModificationUi.AccentColor);
            string text = chosen.Description;
            if (!chosen.Unlocked) text += "\n" + chosen.LockedReason;
            Rect detailView = new Rect(detail.x, detail.y + 34f, detail.width, detail.height - 34f);
            float textWidth = Mathf.Max(1f, detail.width - TWLK_WeaponModificationUi.ScrollbarWidth);
            Text.Font = GameFont.Small;
            if (detailText != text || !Mathf.Approximately(detailWidth, textWidth))
            {
                detailText = text;
                detailWidth = textWidth;
                detailHeight = Text.CalcHeight(text, textWidth) + 4f;
            }
            Widgets.BeginScrollView(detailView, ref detailScroll,
                new Rect(0f, 0f, textWidth, Mathf.Max(detailView.height, detailHeight)));
            GUI.color = TWLK_WeaponModificationUi.TextDimColor;
            Widgets.Label(new Rect(0f, 0f, textWidth, detailHeight), text);
            GUI.color = Color.white;
            Widgets.EndScrollView();
        }
        // Keep the workbench grid on the same display-tier mapping as the legacy browser.
        internal static string[] OrderForDisplay(string[] options)
        {
            var result = (string[])(options ?? new string[0]).Clone();
            var indices = new List<int>();
            for (int i = 0; i < result.Length; i++)
                if (TryDisplayTier(result[i], out _, out _)) indices.Add(i);
            // Rank every category together, retaining source order for equal
            // tiers and original positions for factory/empty/unranked entries.
            for (int i = 1; i < indices.Count; i++)
            {
                string current = result[indices[i]];
                TryDisplayTier(current, out _, out float tier);
                int j = i - 1;
                while (j >= 0)
                {
                    TryDisplayTier(result[indices[j]], out _, out float previous);
                    if (previous <= tier) break;
                    result[indices[j + 1]] = result[indices[j]]; j--;
                }
                result[indices[j + 1]] = current;
            }
            return result;
        }

    }
}
