using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using Verse;

namespace TWLK.HealthUI
{
    // TWLK owns both pages, the portrait, layout, input and all health calculations.
    [StaticConstructorOnStartup]
    internal static class CardAccents
    {
        static readonly Type Host = typeof(TWLK_TiantuHealthVisualization);
        static readonly Color Sea = new Color32(105,228,211,255);
        static readonly Color Ice = new Color32(148,195,224,255);
        static readonly Color Amber = new Color32(255,194,103,255);
        static readonly Color Red = new Color32(255,123,114,255);
        static readonly Color Ink = new Color32(168,193,209,255);
        static readonly Color Heading = new Color(.82f,.87f,.90f);
        static readonly Color Empty = new Color32(40,64,79,255);
        static readonly Color Gap = new Color32(12,23,34,255);
        static readonly Action<Rect,string,Color,int,TextAnchor> Label;
        static readonly Func<string,float,int,string> Fit;
        static readonly Func<float,bool,Color> OriginalColor;
        static readonly Action<Rect,Color,bool,bool> OriginalCard;
        static readonly Texture2D Pulse, Charge, ModuleGlyphs;

        static CardAccents()
        {
            try
            {
                var theme = Host.Assembly.GetType("TWLK.TWLK_WorkbenchTheme", true);
                Label = Bind<Action<Rect,string,Color,int,TextAnchor>>(theme, "Label");
                Fit = Bind<Func<string,float,int,string>>(theme, "FitLabel");
                OriginalColor = Bind<Func<float,bool,Color>>(Host, "GetStatusTextColor");
                OriginalCard = Bind<Action<Rect,Color,bool,bool>>(Host, "DrawDiagnosticCard");
                Pulse = Load("pulse");
                Charge = Load("charge");
                ModuleGlyphs = Load("moduleGlyphs");
                var harmony = new Harmony("laors.tianwailaike.healthui");
                var cards = new HarmonyMethod(typeof(CardAccents), nameof(StyleCards));
                foreach (var method in new[] { "DrawCommandCard", "DrawCommandModules", "DrawStatusRow" })
                    harmony.Patch(AccessTools.Method(Host, method), transpiler: cards);
                harmony.Patch(AccessTools.Method(Host, "DrawCommandMetric"),
                    prefix: new HarmonyMethod(typeof(CardAccents), nameof(Metric)));
            }
            catch (Exception e)
            {
                Log.Warning("[TWLK.HealthUI] Could not apply all card styles: " + e.GetBaseException());
            }
        }

        static T Bind<T>(Type owner, string name) where T : Delegate =>
            (T)AccessTools.Method(owner, name).CreateDelegate(typeof(T));

        static Texture2D Load(string id)
        {
            using (var stream = typeof(CardAccents).Assembly.GetManifestResourceStream("Projection." + id + ".png"))
            using (var reader = new BinaryReader(stream ?? throw new FileNotFoundException(id)))
            {
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!tex.LoadImage(reader.ReadBytes((int)stream.Length), true))
                {
                    UnityEngine.Object.Destroy(tex);
                    throw new InvalidDataException(id);
                }
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Bilinear;
                return tex;
            }
        }

        // Redirect these calls inside the card renderers only. In particular
        // the portrait, connectors, repair efficiency and hover UI keep their palette.
        static IEnumerable<CodeInstruction> StyleCards(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            var before = new[] { "GetStatusTextColor", "DrawDiagnosticCard", "DrawSegmentedBar" };
            var after = new[] { nameof(CardColor), nameof(Background), nameof(CardBar) };
            var code = new List<CodeInstruction>(instructions);
            for (int i = 0; i < before.Length; i++)
            {
                var source = AccessTools.Method(Host, before[i]);
                var target = AccessTools.Method(typeof(CardAccents), after[i]);
                var site = code.FindAll(op => op.Calls(source));
                if (site.Count != 1)
                    throw new InvalidOperationException(__originalMethod.Name + " / " + before[i]);
                site[0].operand = target;
            }
            if (__originalMethod.Name == "DrawCommandCard")
                SpaceAboveBar(code);
            if (__originalMethod.Name == "DrawCommandModules")
                ReplaceModuleGauge(code);
            return code;
        }

        // Only replace the two gauge arcs and their centre dot. Reuse the
        // current card's locals so that scrolling and filtering keep their identity.
        static void ReplaceModuleGauge(List<CodeInstruction> code)
        {
            var arc = AccessTools.Method(Host, "CommandArc");
            var dot = AccessTools.Method(typeof(Widgets), nameof(Widgets.DrawBoxSolid), new[] { typeof(Rect), typeof(Color) });
            var status = AccessTools.Inner(Host, "ModuleStatus");
            int first = code.FindIndex(op => op.Calls(arc));
            int last = code.FindLastIndex(op => op.Calls(arc));
            int end = code.FindIndex(op => op.Calls(dot));
            int start = first - 5;
            var parts = AccessTools.Field(status, "Parts");
            var detail = AccessTools.Field(status, "Detail");
            if (start < 1 || last <= first || end <= last || end != code.FindLastIndex(op => op.Calls(dot)) ||
                code.FindAll(op => op.Calls(arc)).Count != 2 ||
                parts?.FieldType != typeof(List<BodyPartRecord>) || detail?.FieldType != typeof(string) ||
                !Equals(code[start-1].operand, AccessTools.Constructor(typeof(Vector2), new[] { typeof(float), typeof(float) })) ||
                !code[start].IsLdloc() || !code[last-4].IsLdloc() || !code[last-3].IsLdloc() ||
                !code[last-2].LoadsField(AccessTools.Field(status, "Fraction")) ||
                !Equals(code[start].operand, code[last-6].operand) ||
                !Equals(code[last-4].operand, code[end-1].operand) ||
                code.GetRange(start, end-start+1).Exists(op => op.labels.Count != 0 || op.blocks.Count != 0))
            {
                Log.Warning("[TWLK.HealthUI] Unknown module layout, keeping the original gauge.");
                return;
            }
            var module = code[last-3];
            var drawing = new[] {
                code[start], code[last-4], module, new CodeInstruction(OpCodes.Ldfld, parts),
                module.Clone(), new CodeInstruction(OpCodes.Ldfld, detail),
                new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(CardAccents), nameof(DrawModuleGlyph)))
            };
            code.RemoveRange(start, end-start+1);
            code.InsertRange(start, drawing);
        }

        static void DrawModuleGlyph(Vector2 center, Color color, List<BodyPartRecord> parts, string detail)
        {
            // Extension cards can share a body part with a built-in module.
            string id = detail == null && parts != null && parts.Count > 0 ? parts[0].def.defName : null;
            int slot = id switch
            {
                "TWLK_TiantuOpticalSensor" => 0,
                "TWLK_TiantuCoolingModule" => 1,
                "TWLK_TiantuSelfCheckCore" => 2,
                "TWLK_TiantuRabbitEarSensor" => 3,
                "TWLK_TiantuEnergyInputModule" => 4,
                "TWLK_TiantuPurificationModule" => 5,
                _ => 6
            };
            var previous = GUI.color;
            try
            {
                GUI.color = color;
                var rect = new Rect(center.x - 20f, center.y - 28f, 56f, 56f);
                GUI.DrawTextureWithTexCoords(rect, ModuleGlyphs, new Rect(slot / 7f, 0, 1f / 7f, 1), true);
            }
            finally { GUI.color = previous; }
        }

        // The original 3-unit line left no gap below the status text at 60% scale.
        // Match the two rectangles by their neighbouring dimensions. Leave other
        // layouts alone if a later TWLK revision changes either rectangle.
        static void SpaceAboveBar(List<CodeInstruction> code)
        {
            int thumb = -1, caption = -1;
            var yMax = AccessTools.PropertyGetter(typeof(Rect), nameof(Rect.yMax));
            for (int i = 1; i + 1 < code.Count; i++)
            {
                if (code[i].opcode != OpCodes.Ldc_R4) continue;
                if ((float)code[i].operand == 62f && code[i-1].opcode == OpCodes.Ldc_R4 &&
                    (float)code[i-1].operand == 88f) thumb = i;
                if ((float)code[i].operand == 29f && code[i-1].Calls(yMax) &&
                    code[i+1].opcode == OpCodes.Sub) caption = i;
            }
            if (thumb < 0 || caption < 0) return;
            code[thumb].operand = 56f;
            code[caption].operand = 34f;
        }

        static Color CardColor(float fraction, bool missing)
        {
            if (missing || fraction < .35f) return Red;
            return fraction < 1f ? Amber : OriginalColor(fraction, false);
        }

        static void Background(Rect r, Color color, bool focused, bool compact)
        {
            OriginalCard(r, color, focused, compact);
            if (Event.current.type != EventType.Repaint || (color != Amber && color != Red)) return;
            // Applied before the text and thumbnail. Keep the native focus corners.
            Widgets.DrawBoxSolid(r.ContractedBy(2f), new Color(color.r, color.g, color.b, focused ? .18f : .115f));
            var previous = GUI.color;
            try
            {
                GUI.color = color;
                Widgets.DrawBox(r.ContractedBy(1f), 2);
            }
            finally { GUI.color = previous; }
        }

        static void CardBar(Rect bar, float fraction, Color color, int segments)
        {
            if (Event.current.type != EventType.Repaint) return;
            float bottom = bar.yMax;
            bar.height = 5f;
            bar.y = bottom - bar.height;
            Track(bar, fraction, color == Red || color == Amber ? color :
                fraction < 1f ? CardColor(fraction, false) : Sea, segments);
        }

        static void Track(Rect r, float fraction, Color color, int segments)
        {
            Widgets.DrawBoxSolid(r, Empty);
            float fill = r.width * Mathf.Clamp01(fraction);
            if (fill > 0f) Widgets.DrawBoxSolid(new Rect(r.x, r.y, fill, r.height), color);
            float pitch = (r.width + 2f) / segments;
            for (int i = 1; i < segments; i++)
                Widgets.DrawBoxSolid(new Rect(r.x + pitch * i - 2f, r.y, 2f, r.height), Gap);
        }

        // Keep the report button and use the same two columns as the original header.
        static bool Metric(Rect rect, string label, string value, float fraction, Color __4)
        {
            if (Event.current.type != EventType.Repaint) return false;
            bool energy = label == TWLK_Translation.Get("TWLK_UI_Energy");
            var r = new Rect(rect.x, rect.y - 7f, rect.width, 73f);
            var color = energy
                ? (value == "—" ? Ink : fraction <= .2f ? Red : fraction < .5f ? Amber : Ice)
                : __4 == OriginalColor(0, true) ? Red : CardColor(fraction, false);

            Background(r, color, false, false);
            var previous = GUI.color;
            try
            {
                GUI.color = color;
                GUI.DrawTexture(new Rect(r.x + 10, r.y + 30, 29, 29), energy ? Charge : Pulse);
            }
            finally { GUI.color = previous; }
            var title = new Rect(r.x + 10, r.y + 3, r.width - 20, 26);
            int size = TitleSize(energy ? 1 : 0, label, (int)title.width);
            Label(title, label, Heading, size, TextAnchor.MiddleLeft);
            Label(new Rect(r.x + 42, r.y + 26, r.width - 52, 36), value, color, 22, TextAnchor.MiddleRight);
            Track(new Rect(r.x + 10, r.yMax - 9, r.width - 20, 5), fraction,
                !energy && fraction >= 1f && color != Red ? Sea : color, 10);
            if (energy) TooltipHandler.TipRegion(r, TWLK_Translation.Get("TWLK_UI_EnergyTip"));
            return false;
        }

        static readonly (string text, int width, int size)[] Titles = new (string, int, int)[2];
        static int TitleSize(int slot, string text, int width)
        {
            var saved = Titles[slot];
            if (saved.text == text && saved.width == width) return saved.size;
            int size = 18;
            while (size > 11 && Fit(text, width, size) != text) size--;
            Titles[slot] = (text, width, size);
            return size;
        }
    }
}
