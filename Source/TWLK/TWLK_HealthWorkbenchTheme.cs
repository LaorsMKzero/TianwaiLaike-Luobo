using System;
using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace TWLK
{
    // Health-only adapter: the approved workbench owns fonts, palette and hex rendering.
    internal static class TWLK_HealthWorkbenchTheme
    {
        internal static readonly Color AccentColor = new Color(.62f, .77f, .85f);
        internal static readonly Color TextDimColor = TWLK_WorkbenchTheme.Ink;
        internal static readonly Color TextColor = new Color(.82f, .87f, .90f);
        private static readonly TWLK_WorkbenchHex SidebarHex = new TWLK_WorkbenchHex();
        private static readonly Dictionary<int, GUIStyle> Metrics = new Dictionary<int, GUIStyle>();
        private static readonly Dictionary<LabelKey, string> Fitted = new Dictionary<LabelKey, string>();

        internal static int Size(GameFont font) => font == GameFont.Medium ? 22 : font == GameFont.Tiny ? 15 : 18;
        internal static float LineHeight => 28f;
        private static GUIStyle Style(string text, GameFont font)
        {
            TWLK_WorkbenchTheme.EnsureFonts();
            bool han = false;
            for (int i = 0; i < (text?.Length ?? 0); i++) if (text[i] > 0x2e80) { han = true; break; }
            int key = (int)font * 2 + (han ? 1 : 0);
            if (!Metrics.TryGetValue(key, out GUIStyle style))
            {
                style = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(Size(font) * 1.55f),
                    fontStyle = FontStyle.Normal, wordWrap = false, clipping = TextClipping.Clip };
                if (TWLK_WorkbenchTheme.FontsLoaded) style.font = han ? TWLK_WorkbenchTheme.Han : TWLK_WorkbenchTheme.Latin;
                Metrics.Add(key, style);
            }
            return style;
        }
        internal static float Width(string text, GameFont font = GameFont.Small) => Style(text, font).CalcSize(new GUIContent(text ?? "")).x;
        private readonly struct LabelKey : IEquatable<LabelKey>
        {
            readonly string text; readonly int width; readonly GameFont font;
            internal LabelKey(string text, float width, GameFont font) { this.text = text; this.width = Mathf.FloorToInt(width); this.font = font; }
            public bool Equals(LabelKey other) => width == other.width && font == other.font && text == other.text;
            public override bool Equals(object other) => other is LabelKey key && Equals(key);
            public override int GetHashCode() => ((text?.GetHashCode() ?? 0) * 397 ^ width) * 31 ^ (int)font;
        }
        internal static void Label(Rect rect, string text, Color color, GameFont font = GameFont.Small, TextAnchor anchor = TextAnchor.MiddleLeft)
        {
            if (rect.width <= 0f || rect.height <= 0f || Event.current.type != EventType.Repaint) return;
            text = text ?? "";
            var key = new LabelKey(text, rect.width, font);
            if (!Fitted.TryGetValue(key, out string fitted))
            {
                fitted = TWLK_WorkbenchTheme.FitLabel(text, Mathf.Floor(rect.width), Size(font));
                if (Fitted.Count >= 1024) Fitted.Clear();
                Fitted.Add(key, fitted);
            }
            TWLK_WorkbenchTheme.Label(rect, fitted, color, Size(font), anchor);
            if (fitted != text && Mouse.IsOver(rect)) TooltipHandler.TipRegion(rect, text);
        }
        internal static void DrawWindowBackground(Rect rect) => SidebarHex.Draw(rect);
        internal static void DrawPanel(Rect rect)
        {
            if (Event.current.type != EventType.Repaint) return;
            Widgets.DrawBoxSolid(rect, TWLK_WorkbenchTheme.Panel);
            TWLK_WorkbenchTheme.Border(rect, TWLK_WorkbenchTheme.Line);
        }
        internal static bool Button(Rect rect, string label, bool selected, bool enabled = true)
        {
            TooltipHandler.TipRegion(rect, label);
            return TWLK_WorkbenchTheme.Button(rect, label, selected, enabled, 18);
        }
        internal static bool IconButton(Rect rect, Texture2D icon, string tooltip, bool enabled = true)
        {
            if (Event.current.type == EventType.Repaint)
            {
                DrawPanel(rect);
                Color old = GUI.color; GUI.color = enabled ? AccentColor : TWLK_WorkbenchTheme.Quiet;
                GUI.DrawTexture(rect.ContractedBy(7f), icon, ScaleMode.ScaleToFit); GUI.color = old;
                if (enabled && Mouse.IsOver(rect)) TWLK_WorkbenchTheme.Corners(rect);
            }
            TooltipHandler.TipRegion(rect, tooltip);
            return enabled && GUI.enabled && Widgets.ButtonInvisible(rect, true);
        }
        internal static void DrawHeader(Rect rect, string title, string subtitle)
        {
            Label(new Rect(rect.x, rect.y, rect.width, 34f), title, TextColor, GameFont.Medium);
            Label(new Rect(rect.x, rect.y + 36f, rect.width, 26f), subtitle, TextDimColor);
            if (Event.current.type == EventType.Repaint)
                Widgets.DrawBoxSolid(new Rect(rect.x, rect.yMax - 1f, rect.width, 1f), TWLK_WorkbenchTheme.Line);
        }
        internal static void DrawCorners(Rect rect, Color color) => TWLK_WorkbenchTheme.Corners(rect);
    }
}
