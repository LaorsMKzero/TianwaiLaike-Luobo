using System;
using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace TWLK
{
    [StaticConstructorOnStartup]
    internal static class TWLK_WeaponModificationUi
    {
        private static readonly Color WindowColor = new Color(0.021f, 0.042f, 0.054f, 1f);
        private static readonly Color PanelColor = new Color(0.035f, 0.061f, 0.075f, 0.985f);
        private static readonly Color RowColor = new Color(0.050f, 0.081f, 0.093f, 0.98f);
        private static readonly Color RowAltColor = new Color(0.040f, 0.068f, 0.081f, 0.98f);
        public static readonly Color AccentColor = new Color(0.16f, 0.86f, 0.96f, 1f);
        private static readonly Color AccentBrightColor = new Color(0.56f, 0.98f, 1f, 1f);
        private static readonly Color AccentDimColor = new Color(0.08f, 0.38f, 0.48f, 1f);
        public static readonly Color TextDimColor = new Color(0.60f, 0.73f, 0.78f, 1f);
        private static readonly Color LockedColor = new Color(0.86f, 0.30f, 0.27f, 1f);
        public static readonly Color PositiveColor = new Color(0.27f, 0.88f, 0.50f, 1f);
        public static readonly Color WarningColor = new Color(0.96f, 0.66f, 0.18f, 1f);
        private static readonly Texture2D Insignia =
            ContentFinder<Texture2D>.Get("UI/Icons/Xenotypes/TWLK_Xenotype_Tiantu", false);
        private static readonly Dictionary<Texture2D, Rect> PreviewTexCoords =
            new Dictionary<Texture2D, Rect>();
        private static readonly Dictionary<string, string> FormattedAttachmentDescriptions =
            new Dictionary<string, string>(StringComparer.Ordinal);

        public const float ColumnGap = 12f;
        public const float ContentMargin = 10f;
        public const float HeaderHeight = 50f;
        public const float TitleBandHeight = 108f;
        public const float MinWorkspaceHeight = 220f;
        public const float TabButtonHeight = 38f;
        public const float TabButtonStride = 45f;
        public const float OptionRowHeight = 58f;
        public const float OptionRowStride = 62f;
        public const float PresetPanelHeight = 64f;
        public const float CostPanelHeight = 38f;
        public const float ActionButtonHeight = 38f;
        public const float FooterGap = 8f;
        public const float WorkspaceFooterGap = 12f;
        public const float FooterBottomPadding = 4f;
        public const float FooterReserve =
            WorkspaceFooterGap + PresetPanelHeight + FooterGap +
            ActionButtonHeight + FooterBottomPadding;
        public const float StatRowHeight = 48f;
        public const float StatRowStride = 50f;
        private const float PreferredWindowWidth = 1450f;
        private const float PreferredWindowHeight = 800f;
        private const float WindowEdgeMargin = 20f;
        public const float ScrollbarWidth = 16f;

        private static readonly Texture2D GridTexture = CreateGridTexture();
        private static readonly Texture2D ScanTexture = CreateScanTexture();
        private static readonly Dictionary<LabelKey, string> LabelCache = new Dictionary<LabelKey, string>();
        private const int MaxPreviewCoordinateEntries = 128;
        private static readonly LinkedList<Texture2D> PreviewCoordinateOrder =
            new LinkedList<Texture2D>();
        private static readonly Dictionary<Texture2D, LinkedListNode<Texture2D>>
            PreviewCoordinateNodes =
            new Dictionary<Texture2D, LinkedListNode<Texture2D>>();

        public static Vector2 ResolveWindowSize()
        {
            return new Vector2(
                Mathf.Min(PreferredWindowWidth, Mathf.Max(1f, UI.screenWidth - WindowEdgeMargin)),
                Mathf.Min(PreferredWindowHeight, Mathf.Max(1f, UI.screenHeight - WindowEdgeMargin)));
        }

        private static Texture2D CreateGridTexture()
        {
            const int size = 128;
            Color32[] pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    byte alpha = x == 0 || y == 0 ? (byte)52
                        : x % 32 == 0 || y % 32 == 0 ? (byte)22 : (byte)0;
                    if ((x % 32 < 3 && y % 32 == 0) || (y % 32 < 3 && x % 32 == 0)) alpha = 64;
                    pixels[y * size + x] = new Color32(46, 184, 204, alpha);
                }
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.SetPixels32(pixels);
            texture.wrapMode = TextureWrapMode.Repeat;
            texture.filterMode = FilterMode.Point;
            texture.Apply(false, true);
            return texture;
        }

        private static Texture2D CreateScanTexture()
        {
            Color32[] pixels = new Color32[64];
            for (int y = 0; y < pixels.Length; y++)
                pixels[y] = new Color32(76, 242, 255, (byte)((63 - y) * (63 - y) * 42 / (63 * 63)));
            Texture2D texture = new Texture2D(1, 64, TextureFormat.RGBA32, false);
            texture.SetPixels32(pixels);
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.Apply(false, true);
            return texture;
        }

        public static void DrawGrid(Rect rect, float opacity = 1f)
        {
            if (Event.current.type != EventType.Repaint || rect.width <= 0f || rect.height <= 0f) return;
            GUI.color = new Color(1f, 1f, 1f, opacity);
            GUI.DrawTextureWithTexCoords(rect, GridTexture,
                new Rect(0f, 0f, rect.width / 128f, rect.height / 128f), true);
            GUI.color = Color.white;
        }

        public static void DrawScan(Rect rect, float opacity = 1f)
        {
            if (Event.current.type != EventType.Repaint || rect.height <= 0f || rect.width <= 0f) return;
            float travel = Mathf.Repeat(Time.realtimeSinceStartup * 32f, rect.height + 64f);
            float top = Mathf.Max(0f, travel - 64f);
            float bottom = Mathf.Min(rect.height, travel);
            if (bottom <= top) return;
            GUI.color = new Color(1f, 1f, 1f, opacity);
            GUI.DrawTextureWithTexCoords(new Rect(rect.x, rect.y + top, rect.width, bottom - top),
                ScanTexture, new Rect(0f, (travel - bottom) / 64f, 1f, (bottom - top) / 64f), true);
            if (travel < rect.height)
                Widgets.DrawBoxSolid(new Rect(rect.x, rect.y + travel, rect.width, 1f),
                    new Color(0.30f, 0.95f, 1f, opacity * 0.5f));
            GUI.color = Color.white;
        }

        public static void DrawWindowBackground(Rect rect)
        {
            if (Event.current.type != EventType.Repaint) return;
            Widgets.DrawBoxSolid(rect, WindowColor);
            DrawGrid(rect.ContractedBy(2f), 0.42f);
            DrawScan(rect.ContractedBy(2f), 0.32f);
            GUI.color = AccentDimColor;
            Widgets.DrawBox(rect, 1);
            DrawCorners(rect, AccentColor);
            GUI.color = Color.white;
        }

        public static void DrawPanel(Rect rect)
        {
            if (Event.current.type != EventType.Repaint) return;
            Widgets.DrawBoxSolid(rect, PanelColor);
            Widgets.DrawBoxSolid(new Rect(rect.x, rect.y, rect.width, 2f), AccentDimColor);
            GUI.color = new Color(AccentColor.r, AccentColor.g, AccentColor.b, 0.30f);
            Widgets.DrawBox(rect, 1);
            GUI.color = Color.white;
        }

        public static void ResolveWorkspace(
            Rect content, out Rect tabsRect, out Rect optionsRect,
            out Rect previewRect, out Rect statsRect)
        {
            tabsRect = new Rect(content.x, content.y + 60f, content.width, TabButtonHeight);
            float y = content.y + TitleBandHeight;
            float height = Mathf.Max(1f, content.yMax - y - FooterReserve);
            float available = Mathf.Max(3f, content.width - ColumnGap * 2f);
            float optionsWidth = Mathf.Min(310f, available * 0.27f);
            float statsWidth = Mathf.Min(330f, available * 0.30f);
            optionsRect = new Rect(content.x, y, optionsWidth, height);
            previewRect = new Rect(optionsRect.xMax + ColumnGap, y,
                available - optionsWidth - statsWidth, height);
            statsRect = new Rect(previewRect.xMax + ColumnGap, y, statsWidth, height);
        }

        public static Rect TabRect(Rect rect, int index, int count)
        {
            float width = (rect.width - 4f * (count - 1)) / count;
            return new Rect(rect.x + index * (width + 4f), rect.y, width, rect.height);
        }

        public static void Label(Rect rect, string text, Color color,
            GameFont font = GameFont.Small, TextAnchor anchor = TextAnchor.MiddleLeft)
        {
            if (rect.width <= 0f || rect.height <= 0f) return;
            Color previous = GUI.color;
            GameFont previousFont = Text.Font;
            TextAnchor previousAnchor = Text.Anchor;
            bool previousWrap = Text.WordWrap;
            Text.Font = font;
            Text.Anchor = anchor;
            Text.WordWrap = false;
            GUI.color = color;
            Widgets.Label(PixelRect(rect), FitLabel(text ?? string.Empty, rect.width, font));
            Text.WordWrap = previousWrap;
            Text.Anchor = previousAnchor;
            Text.Font = previousFont;
            GUI.color = previous;
        }

        public static Rect PixelRect(Rect rect)
        {
            float scale = Prefs.UIScale;
            float left = Mathf.Round(rect.x * scale) / scale;
            float top = Mathf.Round(rect.y * scale) / scale;
            return new Rect(left, top, Mathf.Round(rect.xMax * scale) / scale - left,
                Mathf.Round(rect.yMax * scale) / scale - top);
        }

        private readonly struct LabelKey : IEquatable<LabelKey>
        {
            private readonly string text;
            private readonly int width;
            private readonly GameFont font;
            public LabelKey(string text, float width, GameFont font)
            { this.text = text; this.width = Mathf.FloorToInt(width); this.font = font; }
            public bool Equals(LabelKey other) => width == other.width && font == other.font && text == other.text;
            public override bool Equals(object obj) => obj is LabelKey other && Equals(other);
            public override int GetHashCode() => (text.GetHashCode() * 397 ^ width) * 31 ^ (int)font;
        }

        private static string FitLabel(string text, float width, GameFont font)
        {
            LabelKey key = new LabelKey(text, width, font);
            if (LabelCache.TryGetValue(key, out string result)) return result;
            result = GenText.Truncate(text, width, null);
            if (LabelCache.Count >= 1024) LabelCache.Clear();
            LabelCache[key] = result;
            return result;
        }

        public static void DrawHeader(Rect rect, string title, string subtitle)
        {
            Widgets.DrawBoxSolid(new Rect(rect.x, rect.yMax - 1f, rect.width, 1f),
                new Color(0.25f, 0.78f, 0.82f, 0.42f));
            Widgets.DrawBoxSolid(new Rect(rect.x, rect.y + 10f, 3f, 18f), AccentColor);
            bool hasSubtitle = !subtitle.NullOrEmpty();
            Label(new Rect(rect.x + 12f, rect.y + 2f, rect.width - 20f,
                hasSubtitle ? 26f : rect.height - 4f), title, Color.white);
            if (hasSubtitle)
                Label(new Rect(rect.x + 12f, rect.y + 27f, rect.width - 20f, 24f),
                    subtitle, TextDimColor);
        }

        public static void DrawWorkbenchHeader(Rect rect, string weapon, string operatorName)
        {
            float inset = Insignia != null ? 48f : 10f;
            if (Insignia != null)
            {
                GUI.color = AccentColor;
                GUI.DrawTexture(new Rect(rect.x + 2f, rect.y + 5f, 36f, 36f), Insignia);
                GUI.color = Color.white;
            }
            float toolsWidth = rect.width >= 650f ? 220f : 0f;
            Label(new Rect(rect.x + inset, rect.y, rect.width - inset - toolsWidth, 32f),
                TWLK_Translation.Get("TWLK_Dialog_TiantuWeaponModification"), Color.white, GameFont.Medium);
            Label(new Rect(rect.x + inset, rect.y + 31f, rect.width - inset - toolsWidth, 24f),
                weapon, TextDimColor);
            if (toolsWidth > 0f)
                Label(new Rect(rect.xMax - toolsWidth, rect.y + 12f, toolsWidth, 26f),
                    operatorName, AccentColor, GameFont.Small, TextAnchor.MiddleRight);
            Widgets.DrawBoxSolid(new Rect(rect.x, rect.yMax, rect.width, 1f), AccentDimColor);
        }

        public static bool Button(Rect rect, string label, bool selected, bool enabled = true)
        {
            bool hovered = enabled && Mouse.IsOver(rect);
            Color fill = selected ? new Color(0.055f, 0.225f, 0.265f, 1f)
                : hovered ? new Color(0.070f, 0.145f, 0.165f, 1f)
                : new Color(0.043f, 0.076f, 0.090f, 0.98f);
            Widgets.DrawBoxSolid(rect, fill);
            if (selected)
                Widgets.DrawBoxSolid(new Rect(rect.x, rect.yMax - 2f, rect.width, 2f), AccentColor);
            else if (hovered)
            {
                GUI.color = AccentDimColor;
                Widgets.DrawBox(rect, 1);
                GUI.color = Color.white;
            }
            Rect textRect = rect.ContractedBy(7f, 0f);
            Label(textRect, label, enabled
                ? selected ? AccentBrightColor : Color.white : TextDimColor,
                GameFont.Small, TextAnchor.MiddleCenter);
            TooltipHandler.TipRegion(rect, label);
            return enabled && Widgets.ButtonInvisible(rect, true);
        }

        public static bool IconButton(Rect rect, Texture2D icon, string tooltip,
            bool enabled = true)
        {
            Widgets.DrawBoxSolid(rect, enabled && Mouse.IsOver(rect)
                ? new Color(0.075f, 0.285f, 0.325f, 1f) : RowColor);
            GUI.color = enabled ? Color.white : new Color(0.42f, 0.46f, 0.48f, 1f);
            GUI.DrawTexture(rect.ContractedBy(8f), icon, ScaleMode.ScaleToFit);
            GUI.color = Color.white;
            TooltipHandler.TipRegion(rect, tooltip);
            return enabled && Widgets.ButtonInvisible(rect, true);
        }

        internal static int PreviewDensity(string profile, string barrel, Rect rect, float zoom)
        {
            if (!TWLK_MuzzleAttachments.CanvasSize(profile, out int width, out int height))
                return TWLK_AttachmentResolution.Preview(profile, barrel);
            // Include headroom for transparent canvas margins and high-DPI UI.
            // 100% fit no longer composites the 400% texture on every click.
            float displayedPixels = Math.Max(rect.width, rect.height) * zoom * Math.Max(1f, Prefs.UIScale) * 1.5f;
            return Mathf.Clamp(Mathf.CeilToInt(displayedPixels / Math.Max(width, height)), 1, 4);
        }

        public static void DrawPreviewFrame(Rect rect, Texture2D preview, ref float zoom,
            ref Vector2 pan, ref bool dragging, string weaponLabel)
        {
            Label(new Rect(rect.x + 12f, rect.y + 2f, rect.width - 24f, 28f),
                TWLK_Translation.Get("TWLK_UI_Preview"), TextDimColor);
            Rect gridRect = new Rect(rect.x + 2f, rect.y + 34f,
                Mathf.Max(1f, rect.width - 4f), Mathf.Max(1f, rect.height - 80f));
            Event ev = Event.current;
            if (Mouse.IsOver(gridRect))
            {
                if (ev.type == EventType.ScrollWheel) { zoom = Mathf.Clamp(zoom - ev.delta.y * .1f, .6f, 4f); ev.Use(); }
                if (ev.type == EventType.MouseDown && ev.button == 0) { dragging = true; ev.Use(); }
            }
            if (dragging && ev.type == EventType.MouseDrag) { pan += ev.delta; ev.Use(); }
            if (ev.rawType == EventType.MouseUp) dragging = false;
            pan.x = Mathf.Clamp(pan.x, -gridRect.width * zoom * .45f, gridRect.width * zoom * .45f);
            pan.y = Mathf.Clamp(pan.y, -gridRect.height * zoom * .45f, gridRect.height * zoom * .45f);
            if (Event.current.type == EventType.Repaint)
                Widgets.DrawBoxSolid(gridRect, new Color(0.105f, 0.135f, 0.142f, 1f));
            DrawGrid(gridRect, 0.95f);
            DrawCorners(gridRect, AccentColor);

            if (preview != null && Event.current.type == EventType.Repaint)
            {
                // Clip only the enlarged image; preview controls remain outside the clip.
                GUI.BeginGroup(gridRect);
                Rect inner = new Rect(12f, 12f,
                    Mathf.Max(1f, gridRect.width - 24f), Mathf.Max(1f, gridRect.height - 24f));
                Rect texCoords = GetPreviewTexCoords(preview);
                float aspect = preview.width * texCoords.width /
                    Mathf.Max(0.001f, preview.height * texCoords.height);
                float width = Mathf.Min(inner.width, inner.height * aspect) * zoom;
                float height = width / aspect;
                Rect fitted = new Rect(inner.center.x - width / 2f + pan.x,
                    inner.center.y - height / 2f + pan.y, width, height);
                GUI.color = Color.white;
                GUI.DrawTextureWithTexCoords(fitted, preview, texCoords, true);
                GUI.EndGroup();
            }
            DrawScan(gridRect, 0.65f);
            Label(new Rect(rect.x + 10f, rect.yMax - 38f, rect.width - 176f, 30f),
                weaponLabel, TextDimColor);
            if (rect.width >= 200f)
            {
                float x = rect.xMax - 164f;
                if (IconButton(new Rect(x, rect.yMax - 38f, 30f, 30f), TexButton.Minus,
                    TWLK_Translation.Get("TWLK_UI_ZoomOut")))
                    zoom = Mathf.Max(0.6f, zoom - 0.2f);
                if (Button(new Rect(x + 34f, rect.yMax - 38f, 84f, 30f),
                    zoom.ToStringPercent("F0"), false)) { zoom = 1f; pan = Vector2.zero; }
                if (IconButton(new Rect(x + 122f, rect.yMax - 38f, 30f, 30f), TexButton.Plus,
                    TWLK_Translation.Get("TWLK_UI_ZoomIn")))
                    zoom = Mathf.Min(4f, zoom + 0.2f);
                TooltipHandler.TipRegion(new Rect(x + 34f, rect.yMax - 38f, 84f, 30f),
                    TWLK_Translation.Get("TWLK_UI_FitPreview"));
            }
        }

        public static void DrawCorners(Rect rect, Color color)
        {
            float length = Mathf.Min(16f, Mathf.Min(rect.width, rect.height) / 4f);
            GUI.color = color;
            Widgets.DrawLineHorizontal(rect.x, rect.y, length);
            Widgets.DrawLineHorizontal(rect.xMax - length, rect.y, length);
            Widgets.DrawLineHorizontal(rect.x, rect.yMax - 1f, length);
            Widgets.DrawLineHorizontal(rect.xMax - length, rect.yMax - 1f, length);
            Widgets.DrawLineVertical(rect.x, rect.y, length);
            Widgets.DrawLineVertical(rect.xMax - 1f, rect.y, length);
            Widgets.DrawLineVertical(rect.x, rect.yMax - length, length);
            Widgets.DrawLineVertical(rect.xMax - 1f, rect.yMax - length, length);
            GUI.color = Color.white;
        }

        public static void DrawCostPanel(Rect rect, string text, bool hasChange,
            bool unlocked, bool hasMaterials)
        {
            Color state = !hasChange ? TextDimColor : !unlocked ? LockedColor
                : hasMaterials ? PositiveColor : WarningColor;
            string status = TWLK_Translation.Get(!hasChange ? "TWLK_UI_Unchanged"
                : !unlocked ? "TWLK_Message_ModificationLocked"
                : hasMaterials ? "TWLK_UI_Ready" : "TWLK_UI_MaterialsMissing");
            Widgets.DrawBoxSolid(new Rect(rect.x, rect.y + 15f, 6f, 6f), state);
            Label(new Rect(rect.x + 14f, rect.y, rect.width - 20f, rect.height),
                status + "  /  " + text, state);
            TooltipHandler.TipRegion(rect, status + "\n" + text);
        }

        public static bool DrawActionButton(Rect rect, string label, bool enabled)
        {
            Widgets.DrawBoxSolid(rect, enabled
                ? Mouse.IsOver(rect) ? new Color(0.08f, 0.42f, 0.44f, 1f)
                    : new Color(0.055f, 0.31f, 0.34f, 1f)
                : RowColor);
            Label(rect.ContractedBy(8f, 0f), label, enabled ? Color.white : TextDimColor,
                GameFont.Small, TextAnchor.MiddleCenter);
            return enabled && Widgets.ButtonInvisible(rect, true);
        }

        public static void ResolveFooter(Rect content, Rect previewRect, Rect statsRect,
            out Rect presetRect, out Rect costRect, out Rect actionRect)
        {
            float actionWidth = Mathf.Min(180f, content.width * 0.23f);
            float y = content.yMax - FooterBottomPadding - ActionButtonHeight;
            actionRect = new Rect(content.xMax - actionWidth, y, actionWidth, ActionButtonHeight);
            costRect = new Rect(content.x, y,
                Mathf.Max(1f, content.width - actionWidth - 56f), CostPanelHeight);
            presetRect = new Rect(content.x, y - FooterGap - PresetPanelHeight,
                content.width, PresetPanelHeight);
        }

        public static void ReleasePreviewTexCoords(Texture2D preview)
        {
            if (preview != null)
            {
                PreviewTexCoords.Remove(preview);
                if (PreviewCoordinateNodes.TryGetValue(
                        preview,
                        out LinkedListNode<Texture2D> node))
                {
                    PreviewCoordinateOrder.Remove(node);
                    PreviewCoordinateNodes.Remove(preview);
                }
            }
        }

        public static void RegisterPreviewTexCoords(Texture2D preview, Color32[] pixels)
        {
            CachePreviewCoords(preview, CalculatePreviewTexCoords(pixels, preview.width, preview.height));
        }

        internal static Rect CalculatePreviewTexCoords(Color32[] pixels, int width, int height)
        {
            int minX = width, minY = height, maxX = -1, maxY = -1;
            // Dimensions are captured once; Texture.width/height are native calls in Unity.
            for (int y = 0; y < height; y++)
                for (int x = 0, row = y * width; x < width; x++)
                {
                    if (pixels[row + x].a <= 8) continue;
                    if (x < minX) minX = x;
                    if (y < minY) minY = y;
                    if (x > maxX) maxX = x;
                    if (y > maxY) maxY = y;
                }
            if (maxX < minX || maxY < minY) return new Rect(0f, 0f, 1f, 1f);
            float padX = Mathf.Max(1f, (maxX - minX + 1) * 0.025f);
            float padY = Mathf.Max(1f, (maxY - minY + 1) * 0.025f);
            return Rect.MinMaxRect(Mathf.Max(0f, minX - padX) / width,
                Mathf.Max(0f, minY - padY) / height,
                Mathf.Min(width, maxX + 1f + padX) / width,
                Mathf.Min(height, maxY + 1f + padY) / height);
        }

        internal static void CachePreviewCoords(Texture2D preview, Rect coords)
        {
            PreviewTexCoords[preview] = coords;
            if (PreviewCoordinateNodes.TryGetValue(preview, out LinkedListNode<Texture2D> node))
            {
                PreviewCoordinateOrder.Remove(node);
                PreviewCoordinateOrder.AddLast(node);
            }
            else PreviewCoordinateNodes[preview] = PreviewCoordinateOrder.AddLast(preview);
            TrimPreviewCoordinates();
        }

        internal static Rect GetPreviewTexCoords(Texture2D preview)
        {
            if (PreviewTexCoords.TryGetValue(preview, out Rect cached)) return cached;
            Rect result = new Rect(0f, 0f, 1f, 1f);
            try { result = CalculatePreviewTexCoords(preview.GetPixels32(), preview.width, preview.height); }
            catch { /* Non-readable external textures use their full bounds. */ }
            CachePreviewCoords(preview, result);
            return result;
        }

        private static void TrimPreviewCoordinates()
        {
            while (PreviewCoordinateOrder.Count > MaxPreviewCoordinateEntries)
            {
                LinkedListNode<Texture2D> oldestNode = PreviewCoordinateOrder.First;
                if (oldestNode == null)
                {
                    break;
                }

                Texture2D oldest = oldestNode.Value;
                PreviewCoordinateOrder.RemoveFirst();
                PreviewCoordinateNodes.Remove(oldest);
                PreviewTexCoords.Remove(oldest);
            }
        }

        public static bool DrawPresetPanel(Rect rect, ref string nameBuffer, int presetCount,
            out bool save, out bool load, out bool delete)
        {
            Widgets.DrawBoxSolid(new Rect(rect.x, rect.y, rect.width, 1f), AccentDimColor);
            float labelWidth = Mathf.Min(190f, rect.width * 0.25f);
            Label(new Rect(rect.x + 4f, rect.y + 4f, labelWidth - 12f, 26f),
                TWLK_Translation.Get("TWLK_Preset_Title"), Color.white);
            Label(new Rect(rect.x + 4f, rect.y + 32f, labelWidth - 12f, 26f),
                TWLK_Translation.Format("TWLK_Preset_Count", presetCount),
                TextDimColor);
            float buttonWidth = 34f;
            float toolsLeft = rect.xMax - 118f;
            Rect fieldRect = new Rect(rect.x + labelWidth, rect.y + 13f,
                Mathf.Max(1f, toolsLeft - 10f - rect.x - labelWidth), 32f);
            Text.Font = GameFont.Small;
            GUI.color = Color.white;
            nameBuffer = Widgets.TextField(fieldRect, nameBuffer ?? string.Empty, 80);
            TooltipHandler.TipRegion(fieldRect, TWLK_Translation.Get("TWLK_UI_PresetName"));
            save = IconButton(new Rect(toolsLeft, rect.y + 12f, buttonWidth, 34f),
                TexButton.Save, TWLK_Translation.Get("TWLK_Preset_Save"),
                !string.IsNullOrWhiteSpace(nameBuffer));
            load = IconButton(new Rect(toolsLeft + 40f, rect.y + 12f, buttonWidth, 34f),
                TexButton.Paste, TWLK_Translation.Get("TWLK_Preset_Load"), presetCount > 0);
            delete = IconButton(new Rect(toolsLeft + 80f, rect.y + 12f, buttonWidth, 34f),
                TexButton.Delete, TWLK_Translation.Get("TWLK_Preset_Delete"), presetCount > 0);
            return save || load || delete;
        }

        public static void DrawStatsRowBackground(Rect rect, int index)
        {
            Widgets.DrawBoxSolid(rect, Mouse.IsOver(rect)
                ? new Color(0.075f, 0.145f, 0.168f, 1f) : index % 2 == 0 ? RowColor : RowAltColor);
        }



        // 配件说明中的多个数值各占一行，窄列时不会挤成一串或把文本推出面板。
        // 翻译文本在运行期通常是稳定的，按原文缓存格式化结果避免每帧分配数组。
        public static string FormatAttachmentDescription(string description)
        {
            if (description.NullOrEmpty())
            {
                return description;
            }

            if (FormattedAttachmentDescriptions.TryGetValue(
                    description,
                    out string cached))
            {
                return cached;
            }

            string[] parts = description.Split(
                new[] { '\r', '\n', '，', ',', '；', ';' },
                StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length <= 1)
            {
                FormattedAttachmentDescriptions[description] = description;
                return description;
            }

            System.Text.StringBuilder builder =
                new System.Text.StringBuilder(description.Length + parts.Length);
            for (int i = 0; i < parts.Length; i++)
            {
                string part = parts[i].Trim();
                if (part.NullOrEmpty())
                {
                    continue;
                }

                if (builder.Length > 0)
                {
                    builder.Append('\n');
                }

                builder.Append(part);
            }

            string formatted = builder.ToString();
            FormattedAttachmentDescriptions[description] = formatted;
            return formatted;
        }
    }
}
