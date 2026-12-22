using System;
using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace TWLK
{
    public static partial class TWLK_TiantuHealthVisualization
    {
        private sealed class CommandShape
        {
            internal Texture2D Source, Outline;
            internal Rect UV;
            internal Vector2 Anchor;
            internal bool Valid;
        }
        private static readonly CommandShape[] commandShapes = new CommandShape[8];
        private static readonly Rect[] commandCards = new Rect[7];
        private static readonly Vector2[] commandAnchors = new Vector2[7];
        private static readonly bool[] commandAnchorValid = new bool[7];
        private static readonly int[] commandTextureIndices = TextureIndices();
        private static readonly int[] commandLeftOrder = LeftOrder();
        private static readonly string[] commandIndices = { "01", "02", "04", "05", "06", "07", "03" };
        private static PortraitTextureSet commandTextureSet;
        private static Rect commandPortraitRect;
        private static BodyPartRecord commandSelectedPart;
        private static int commandPawn = -1;
        private static int commandGeometryBuilds;
        private static int commandModuleIndex, commandDetailIndex = -1, commandDetailPawn = -1;
        private static float commandDetailExpiry = -1f, commandDetailWidth = -1f, commandDetailHeight;
        private static string commandModuleDetail = "";
        private static Vector2 commandDetailScroll;
        private static readonly Color commandLine = new Color(.38f, .61f, .73f, .72f);
        private static readonly Color commandFaint = new Color(.24f, .45f, .58f, .25f);
        private static readonly Vector2[] commandCircle = CirclePoints();
        private static TWLK_HealthModuleDef[] perfLeftBodyCards, perfRightBodyCards;
        private static MaskLayer[] perfDiagramLayers;
        private static PortraitTextureSet perfDiagramTextureSet;
        private static readonly Dictionary<BodyPartRecord, List<Hediff>> perfVisibleHediffs = new Dictionary<BodyPartRecord, List<Hediff>>();
        private sealed class PerfCard
        {
            internal int Current = -1, Maximum = -1; internal bool Missing, SubAbnormal;
            internal float Fraction = -1, Expiry = -1;
            internal string Value, Health, State, Tooltip;
        }
        private static readonly PerfCard[] perfCards = new PerfCard[7];
        private static string perfRecentDamage, perfModuleSummary;
        private static int perfHits = -1, perfSevere = -1, perfModuleCount = -1, perfModuleDamaged = -1;
        private static object perfLanguage;
        private static float perfHealth = -1f, perfEnergy = -1f;
        private static string perfHealthText, perfEnergyText;
        private static int perfCircleBytes;
        private static readonly Dictionary<long, Texture2D> perfCircles = new Dictionary<long, Texture2D>();

        private static MaskLayer[] PerfDiagramLayers(Pawn pawn)
        {
            EnsureDisplayCaches(pawn);
            if (perfDiagramLayers != null && ReferenceEquals(perfDiagramTextureSet, activePortraitTextures)) return perfDiagramLayers;
            List<MaskLayer> combined = null;
            foreach (var layer in ExtensionMasks(pawn, false))
            {
                if (combined == null) combined = new List<MaskLayer>(GetMaskLayers());
                combined.Add(layer);
            }
            perfDiagramTextureSet = activePortraitTextures;
            return perfDiagramLayers = combined == null ? GetMaskLayers() : combined.ToArray();
        }
        private static void PerfFullCircle(Vector2 center, float radius, Color color)
        {
            // Retain a smooth one-pixel circle, replacing 64 individual line submissions.
            int density = Mathf.Clamp(Mathf.CeilToInt(Prefs.UIScale * 2f), 1, 8);
            int size = Mathf.Max(8, Mathf.CeilToInt((radius * 2f + 4f) * density));
            long key = ((long)density << 32) | (uint)size;
            if (!perfCircles.TryGetValue(key, out var texture))
            {
                if (perfCircles.Count >= 32 || perfCircleBytes + size * size * 4 > 2 * 1024 * 1024)
                { foreach (var cached in perfCircles.Values) UnityEngine.Object.Destroy(cached); perfCircles.Clear(); perfCircleBytes = 0; }
                var pixels = new Color32[size * size];
                float middle = size * .5f, r = middle - 2f * density;
                for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
                {
                    float dx = x + .5f - middle, dy = y + .5f - middle;
                    float distance = Mathf.Abs(Mathf.Sqrt(dx * dx + dy * dy) - r);
                    byte alpha = (byte)(Mathf.Clamp01((density * .5f + .5f) - distance) * 255f);
                    pixels[y * size + x] = new Color32(255, 255, 255, alpha);
                }
                texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "TWLK health ring", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                texture.SetPixels32(pixels); texture.Apply(false, true); perfCircles.Add(key, texture); perfCircleBytes += size * size * 4;
            }
            Color old = GUI.color; GUI.color = color;
            GUI.DrawTexture(new Rect(center.x - radius - 2f, center.y - radius - 2f, radius * 2f + 4f, radius * 2f + 4f), texture);
            GUI.color = old;
        }
        private static PerfCard PerfCardText(int index, Pawn pawn, BodyPartRecord part, PartStatus status, SubPartSpec[] sub)
        {
            var text = perfCards[index] ?? (perfCards[index] = new PerfCard());
            if (text.Expiry != nextDisplayCacheTime)
            {
                bool abnormal = false;
                if (sub != null) BuildSubPartText(pawn, sub, part, out abnormal);
                text.SubAbnormal = abnormal;
                text.State = sub == null ? "HP" : TWLK_Translation.Get(abnormal ? "TWLK_UI_SubpartsFault" : "TWLK_UI_SubpartsNominal");
                text.Expiry = nextDisplayCacheTime;
            }
            if (text.Current != status.Current || text.Maximum != status.Maximum || text.Fraction != status.Fraction || text.Missing != status.Missing)
            {
                text.Current = status.Current; text.Maximum = status.Maximum; text.Fraction = status.Fraction; text.Missing = status.Missing;
                text.Value = status.Missing ? TWLK_Translation.Get("TWLK_Health_Missing") : status.Fraction.ToStringPercent("F0");
                text.Health = status.Current + " / " + status.Maximum;
            }
            return text;
        }


        private static int[] TextureIndices()
        {
            var indices = new int[7]; indices[0] = 1; indices[1] = 2; indices[2] = 4;
            indices[3] = 5; indices[4] = 6; indices[5] = 7; indices[6] = 3; return indices;
        }
        private static int[] LeftOrder()
        {
            var indices = new int[4]; indices[0] = 0; indices[1] = 6; indices[2] = 2; indices[3] = 4; return indices;
        }

        private static Vector2[] CirclePoints()
        {
            var points = new Vector2[65];
            for (int i = 0; i < points.Length; i++)
            { float a = i * Mathf.PI * 2f / 64f; points[i] = new Vector2(Mathf.Cos(a), Mathf.Sin(a)); }
            return points;
        }

        private static void EnsureCommandShapes()
        {
            if (ReferenceEquals(commandTextureSet, activePortraitTextures) && commandShapes[0] != null) return;
            for (int i = 0; i < commandShapes.Length; i++)
            {
                if (commandShapes[i]?.Outline != null) UnityEngine.Object.Destroy(commandShapes[i].Outline);
                commandShapes[i] = null;
            }
            commandTextureSet = activePortraitTextures;
            if (activePortraitTextures?.textures == null) return;
            for (int i = 0; i < commandShapes.Length; i++) commandShapes[i] = BuildCommandShape(activePortraitTextures.textures[i]);
            commandGeometryBuilds++;
        }

        private static CommandShape BuildCommandShape(Texture2D texture)
        {
            var shape = new CommandShape { Source = texture };
            if (texture == null) return shape;
            CacheMaskAlpha(texture);
            if (!MaskAlphaCache.TryGetValue(texture, out byte[] alpha) || !MaskSizeCache.TryGetValue(texture, out Vector2Int size)) return shape;
            int w = size.x, h = size.y, minX = w, minY = h, maxX = -1, maxY = -1;
            long sumX = 0, sumY = 0, count = 0;
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                if (alpha[y * w + x] <= 24) continue;
                minX = Math.Min(minX, x); minY = Math.Min(minY, y); maxX = Math.Max(maxX, x); maxY = Math.Max(maxY, y);
                sumX += x; sumY += y; count++;
            }
            if (count == 0) return shape;
            float targetX = (float)sumX / count, targetY = (float)sumY / count, best = float.MaxValue;
            int anchorX = minX, anchorY = minY;
            for (int y = minY; y <= maxY; y++) for (int x = minX; x <= maxX; x++)
            {
                if (alpha[y * w + x] <= 24) continue;
                float distance = (x - targetX) * (x - targetX) + (y - targetY) * (y - targetY);
                if (distance < best) { best = distance; anchorX = x; anchorY = y; }
            }
            minX = Math.Max(0, minX - 4); minY = Math.Max(0, minY - 4);
            maxX = Math.Min(w - 1, maxX + 4); maxY = Math.Min(h - 1, maxY + 4);
            int width = maxX - minX + 1, height = maxY - minY + 1;
            var pixels = new Color32[width * height];
            for (int y = minY; y <= maxY; y++) for (int x = minX; x <= maxX; x++)
            {
                int a = alpha[y * w + x]; if (a == 0) continue;
                int low = Math.Min(Math.Min(alpha[y * w + Math.Max(0, x - 3)], alpha[y * w + Math.Min(w - 1, x + 3)]),
                    Math.Min(alpha[Math.Max(0, y - 3) * w + x], alpha[Math.Min(h - 1, y + 3) * w + x]));
                pixels[(y - minY) * width + x - minX] = new Color32(255, 255, 255, (byte)Math.Min(255, Math.Max(0, a - low) * 2));
            }
            shape.UV = new Rect((float)minX / w, (float)minY / h, (float)width / w, (float)height / h);
            shape.Anchor = new Vector2((anchorX + .5f) / w, (anchorY + .5f) / h);
            shape.Outline = new Texture2D(width, height, TextureFormat.RGBA32, false) { name = "TWLK health contour", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            shape.Outline.SetPixels32(pixels); shape.Outline.Apply(false, true); shape.Valid = true;
            return shape;
        }

        private static Vector2 ProjectCommandPoint(Rect image, Vector2 uv)
        {
            Rect coords = GetPortraitTexCoords();
            return new Vector2(image.x + (uv.x - coords.x) / coords.width * image.width,
                image.y + (coords.yMax - uv.y) / coords.height * image.height);
        }
        private static Rect ProjectCommandShape(Rect image, Rect uv)
        {
            Vector2 upper = ProjectCommandPoint(image, new Vector2(uv.x, uv.yMax));
            Vector2 lower = ProjectCommandPoint(image, new Vector2(uv.xMax, uv.y));
            return new Rect(upper.x, upper.y, lower.x - upper.x, lower.y - upper.y);
        }
        private static void CommandArc(Vector2 center, float radius, Color color, float fraction = 1f, int offset = 0)
        {
            if (fraction >= 1f) { PerfFullCircle(center, radius, color); return; }
            int segments = Mathf.Clamp(Mathf.RoundToInt(64f * fraction), 0, 64);
            for (int i = 0; i < segments; i++)
                Widgets.DrawLine(center + commandCircle[(i + offset) % 64] * radius,
                    center + commandCircle[(i + 1 + offset) % 64] * radius, color, 1f);
        }

        private static HoverDetailRequest DrawCommandContent(Rect area, Pawn pawn)
        {
            Rect content = area.ContractedBy(6f);
            if (!ReferenceEquals(perfLanguage, LanguageDatabase.activeLanguage))
            {
                perfLanguage = LanguageDatabase.activeLanguage; perfRecentDamage = perfModuleSummary = null;
                perfHealthText = perfEnergyText = null;
                for (int i = 0; i < perfCards.Length; i++) perfCards[i] = null;
            }

            if (commandPawn != pawn.thingIDNumber) { commandPawn = pawn.thingIDNumber; commandSelectedPart = null; commandModuleIndex = 0; commandDetailScroll = Vector2.zero; }
            EnsureCommandShapes();
            float metricWidth = Mathf.Clamp(content.width * .175f, 126f, 168f);
            float metricX = content.xMax - 40f - metricWidth * 2f - 8f;
            TWLK_HealthWorkbenchTheme.Label(new Rect(content.x + 10f, content.y, metricX - content.x - 20f, 34f),
                TWLK_Translation.Get("TWLK_UI_Diagnostics"), TWLK_HealthWorkbenchTheme.TextColor, GameFont.Medium);
            int hits = 0, severe = 0;
            pawn.TryGetComp<Comp_TWLK_Tiantu>()?.GetRecentDamageCounts(out hits, out severe);
            var damageRect = new Rect(content.x + 10f, content.y + 34f, metricX - content.x - 20f, 24f);
            if (perfRecentDamage == null || perfHits != hits || perfSevere != severe)
            { perfHits = hits; perfSevere = severe; perfRecentDamage = TWLK_Translation.Format("TWLK_UI_RecentDamage", hits, severe); }
            TWLK_HealthWorkbenchTheme.Label(damageRect, perfRecentDamage, TWLK_WorkbenchTheme.Ink, GameFont.Tiny);
            TooltipHandler.TipRegion(damageRect, TWLK_Translation.Get("TWLK_UI_RecentDamageTip"));
            if (Event.current.type == EventType.Repaint) Widgets.DrawBoxSolid(new Rect(content.x, content.y + 3f, 3f, 50f), TWLK_HealthWorkbenchTheme.AccentColor);
            float health = pawn.health?.summaryHealth?.SummaryHealthPercent ?? 0;
            bool hasEnergy = TWLK_TiantuImmunityUtility.HasEnergyNeed(pawn);
            float energy = hasEnergy ? pawn.needs.food.CurLevelPercentage : 0;
            if (perfHealthText == null || perfHealth != health) { perfHealth = health; perfHealthText = health.ToStringPercent("F0"); }
            if (perfEnergyText == null || perfEnergy != energy) { perfEnergy = energy; perfEnergyText = energy.ToStringPercent("F0"); }
            DrawCommandMetric(new Rect(metricX, content.y, metricWidth, 58f), TWLK_Translation.Get("TWLK_Health_Health"), perfHealthText, health, GetStatusTextColor(health, pawn.Dead));
            DrawCommandMetric(new Rect(metricX + metricWidth + 8f, content.y, metricWidth, 58f), TWLK_Translation.Get("TWLK_UI_Energy"), hasEnergy ? perfEnergyText : "—", energy, energy <= .2f ? CriticalColor : energy < .5f ? DamagedColor : HealthyColor);
            if (TWLK_HealthWorkbenchTheme.IconButton(new Rect(content.xMax - 32f, content.y, 32f, 32f), TexButton.OpenStatsReport, TWLK_Translation.Get("TWLK_UI_DiagnosticReport"))) OpenDiagnosticReport(pawn);
            Rect modes = new Rect(content.x, content.y + 70f, content.width, 32f);
            float buttonWidth = Mathf.Clamp(content.width * .21f, 146f, 202f);
            if (TWLK_HealthWorkbenchTheme.Button(new Rect(modes.x, modes.y, buttonWidth, 32f), TWLK_Translation.Get("TWLK_UI_BodyStructure"), !showModules)) showModules = false;
            if (TWLK_HealthWorkbenchTheme.Button(new Rect(modes.x + buttonWidth + 6f, modes.y, buttonWidth, 32f), TWLK_Translation.Get("TWLK_UI_SystemModules"), showModules)) showModules = true;
            var left = CollectModuleStatuses(pawn, LeftColumnModuleDefs); var right = CollectModuleStatuses(pawn, RightColumnModuleDefs);
            int count = left.Count + right.Count, damaged = 0;
            foreach (var module in left) if (module.Missing || module.Fraction < 1f) damaged++;
            foreach (var module in right) if (module.Missing || module.Fraction < 1f) damaged++;
            if (perfModuleSummary == null || perfModuleCount != count || perfModuleDamaged != damaged)
            { perfModuleCount = count; perfModuleDamaged = damaged; perfModuleSummary = TWLK_Translation.Get("TWLK_UI_SystemModules") + "  /  " + TWLK_Translation.Format("TWLK_UI_ModulesOnline", count - damaged, count); }
            TWLK_HealthWorkbenchTheme.Label(new Rect(modes.x + buttonWidth * 2f + 24f, modes.y, modes.width - buttonWidth * 2f - 24f, 32f),
                perfModuleSummary,
                damaged > 0 ? DamagedColor : TWLK_WorkbenchTheme.Ink, GameFont.Small, TextAnchor.MiddleRight);
            var extraLeft = BodyCards(pawn, TWLK_HealthColumn.Left); var extraRight = BodyCards(pawn, TWLK_HealthColumn.Right);
            int extraRows = Math.Max(extraLeft.Length, extraRight.Length);
            float extraHeight = extraRows * 132f;
            Rect stage = new Rect(content.x, content.y + 112f, content.width, content.height - 112f - SelfMaintenancePanelHeight - 10f - extraHeight);
            hoveredCardPart = null;
            HoverDetailRequest hover;
            if (showModules) hover = DrawCommandModules(stage, pawn, left, right);
            else hover = DrawCommandStage(stage, pawn);
            if (extraRows > 0)
            {
                var metrics = new ColumnMetrics { CardHeight = 120f, ModuleHeight = 0, ShowSecondLine = true, ShowSubRow = false };
                float width = (content.width - 12f) / 2f;
                for (int i = 0; i < extraRows; i++)
                {
                    if (i < extraLeft.Length) DrawStatusRow(new Rect(content.x, stage.yMax + 8f + i * 132f, width, 120f), pawn, extraLeft[i].LabelCap, extraLeft[i].part.defName, extraLeft[i].occurrence, null, metrics);
                    if (i < extraRight.Length) DrawStatusRow(new Rect(content.x + width + 12f, stage.yMax + 8f + i * 132f, width, 120f), pawn, extraRight[i].LabelCap, extraRight[i].part.defName, extraRight[i].occurrence, null, metrics);
                }
            }
            DrawSelfMaintenancePanel(new Rect(content.x, stage.yMax + extraHeight + 10f, content.width, SelfMaintenancePanelHeight), pawn);
            return hover;
        }

        private static void DrawCommandMetric(Rect rect, string label, string value, float fraction, Color color)
        {
            TWLK_HealthWorkbenchTheme.DrawPanel(rect);
            TWLK_HealthWorkbenchTheme.Label(new Rect(rect.x + 10f, rect.y + 3f, rect.width - 20f, 23f), label, TWLK_WorkbenchTheme.Ink, GameFont.Tiny);
            TWLK_HealthWorkbenchTheme.Label(new Rect(rect.x + 10f, rect.y + 22f, rect.width - 20f, 29f), value, color, GameFont.Medium, TextAnchor.MiddleRight);
            DrawSegmentedBar(new Rect(rect.x + 10f, rect.yMax - 5f, rect.width - 20f, 3f), fraction, color, 10);
        }

        private static HoverDetailRequest DrawCommandStage(Rect stage, Pawn pawn)
        {
            float cardWidth = Mathf.Clamp(stage.width * .29f, 248f, 274f), cardHeight = 126f;
            float sideGap = Mathf.Clamp(stage.width * .025f, 18f, 24f);
            Rect portraitArea = new Rect(stage.x + cardWidth + sideGap, stage.y + 8f,
                stage.width - (cardWidth + sideGap) * 2f, stage.height - 24f);
            commandPortraitRect = GetFittedPortraitRect(portraitArea, healthPortrait);
            MaskLayer[] layers = GetMaskLayers();
            for (int i = 0; i < 7; i++)
            {
                bool left = i == 0 || i == 2 || i == 4 || i == 6;
                float position = i == 0 ? .02f : i == 6 ? .28f : i == 2 ? .51f : i == 4 || i == 5 ? .82f : i == 1 ? .13f : .48f;
                commandCards[i] = new Rect(left ? stage.x : stage.xMax - cardWidth,
                    stage.y + 8f + position * (stage.height - cardHeight - 16f), cardWidth, cardHeight);
                CommandShape shape = commandShapes[commandTextureIndices[i]];
                commandAnchorValid[i] = shape != null && shape.Valid;
                commandAnchors[i] = commandAnchorValid[i] ? ProjectCommandPoint(commandPortraitRect, shape.Anchor) : Vector2.zero;
            }
            for (int row = 1; row < commandLeftOrder.Length; row++)
            {
                int current = commandLeftOrder[row], previous = commandLeftOrder[row - 1];
                Rect card = commandCards[current]; card.y = Mathf.Max(card.y, commandCards[previous].yMax + 12f); commandCards[current] = card;
            }
            hoveredCardPart = null;
            for (int i = 0; i < 7; i++) if (Mouse.IsOver(commandCards[i])) hoveredCardPart = FindPart(pawn, layers[i].PartDefName, layers[i].Occurrence);
            DrawCommandStageFrame(stage, portraitArea);
            HoverDetailRequest hover = DrawBodyDiagram(portraitArea, pawn);
            for (int i = 0; i < 7; i++)
            {
                var part = FindPart(pawn, layers[i].PartDefName, layers[i].Occurrence);
                var status = GetPartStatus(pawn, part);
                bool focus = part != null && (part == hoveredCardPart || part == commandSelectedPart || hover.Active && hover.Part == part);
                Color color = GetStatusTextColor(status.Fraction, status.Missing);
                DrawCommandConnector(commandCards[i], commandAnchors[i], commandAnchorValid[i], color, focus, commandIndices[i]);
            }
            for (int i = 0; i < 7; i++)
            {
                var part = FindPart(pawn, layers[i].PartDefName, layers[i].Occurrence); var status = GetPartStatus(pawn, part);
                SubPartSpec[] sub = i == 0 ? LeftColumnSubParts[0] : i == 1 ? RightColumnSubParts[0] : i == 2 ? LeftColumnSubParts[1] : i == 3 ? RightColumnSubParts[1] : i == 4 ? LeftColumnSubParts[2] : i == 5 ? RightColumnSubParts[2] : null;
                DrawCommandCard(commandCards[i], pawn, layers[i].Label, part, status, sub, commandShapes[commandTextureIndices[i]], commandIndices[i], hover.Active && hover.Part == part, i);
            }
            Rect report = new Rect(stage.x, stage.yMax - 40f, cardWidth, 32f);
            if (TWLK_HealthWorkbenchTheme.Button(report, TWLK_Translation.Get("TWLK_UI_DiagnosticReport"), false)) OpenDiagnosticReport(pawn);
            Rect repairs = new Rect(stage.xMax - cardWidth, stage.yMax - 40f, cardWidth, 32f);
            if (TWLK_HealthWorkbenchTheme.Button(repairs, TWLK_Translation.Get("TWLK_UI_RepairQueue"), false)) OpenRepairQueue(pawn, GetCachedOrderedRepairTargets(pawn));
            return hover;
        }

        private static void DrawCommandStageFrame(Rect stage, Rect portrait)
        {
            if (Event.current.type != EventType.Repaint) return;
            TWLK_WorkbenchTheme.Border(stage, new Color(.22f, .39f, .50f, .40f));
            Color c = commandFaint;
            for (int i = 0; i <= 20; i++)
            {
                float y = portrait.y + portrait.height * i / 20f, length = i % 5 == 0 ? 13f : 5f;
                Widgets.DrawLine(new Vector2(portrait.x - 10f, y), new Vector2(portrait.x - 10f + length, y), c, 1f);
                Widgets.DrawLine(new Vector2(portrait.xMax + 10f - length, y), new Vector2(portrait.xMax + 10f, y), c, 1f);
            }
            Widgets.DrawLine(new Vector2(portrait.center.x, portrait.y - 3f), new Vector2(portrait.center.x, portrait.yMax + 3f), new Color(.29f, .53f, .65f, .12f), 1f);
            TWLK_WorkbenchTheme.Corners(stage.ContractedBy(2f));
        }

        private static void DrawCommandPortrait(Rect portrait, Pawn pawn)
        {
            EnsureCommandShapes();
            if (Event.current.type != EventType.Repaint || healthPortrait == null) return;
            Color old = GUI.color;
            GUI.color = pawn.Dead ? new Color(.27f, .33f, .38f, .28f) : new Color(.40f, .69f, .84f, .24f);
            GUI.DrawTextureWithTexCoords(portrait, healthPortrait, GetPortraitTexCoords(), true);
            for (int i = 0; i < commandShapes.Length; i++)
            {
                CommandShape shape = commandShapes[i]; if (shape?.Outline == null) continue;
                GUI.color = i == 0 ? new Color(.66f, .86f, .94f, .85f) : new Color(.42f, .70f, .84f, .50f);
                GUI.DrawTexture(ProjectCommandShape(portrait, shape.UV), shape.Outline);
            }
            Rect coords = GetPortraitTexCoords();
            float front = Mathf.Repeat(Time.realtimeSinceStartup * 42f, portrait.height + 90f) - 45f;
            float low = Mathf.Max(0f, front - 25f), high = Mathf.Min(portrait.height, front + 25f);
            if (high > low)
            {
                GUI.color = new Color(.50f, .84f, 1f, .26f);
                GUI.DrawTextureWithTexCoords(new Rect(portrait.x, portrait.y + low, portrait.width, high - low), healthPortrait,
                    new Rect(coords.x, coords.yMax - high / portrait.height * coords.height, coords.width, (high - low) / portrait.height * coords.height), true);
            }
            GUI.color = Color.white;
            if (commandShapes[3]?.Valid == true)
            {
                Vector2 center = ProjectCommandPoint(portrait, commandShapes[3].Anchor);
                float radius = Mathf.Clamp(portrait.width * .11f, 23f, 42f);
                var core = FindPart(pawn, "TWLK_TiantuPowerCore", 0); var status = GetPartStatus(pawn, core);
                Color coreColor = GetStatusTextColor(status.Fraction, status.Missing);
                CommandArc(center, radius, new Color(coreColor.r, coreColor.g, coreColor.b, .25f));
                CommandArc(center, radius + 5f, new Color(.53f, .77f, .87f, .55f), .25f, (int)(Time.realtimeSinceStartup * 5f) % 64);
                CommandArc(center, radius + 10f, new Color(.36f, .57f, .71f, .35f), .66f, 12);
                for (int i = 0; i < 8; i++)
                    Widgets.DrawLine(center + commandCircle[i * 8] * (radius + 13f), center + commandCircle[i * 8] * (radius + 17f), commandLine, 1f);
            }
            GUI.color = old;
        }

        private static void DrawCommandConnector(Rect card, Vector2 target, bool valid, Color status, bool focus, string index)
        {
            if (!valid || Event.current.type != EventType.Repaint) return;
            bool left = card.center.x < target.x;
            Vector2 start = new Vector2(left ? card.xMax : card.x, card.center.y);
            Vector2 elbow = new Vector2(start.x + (left ? 20f : -20f), start.y);
            Color color = focus ? TWLK_HealthWorkbenchTheme.AccentColor : commandLine;
            if (status == MissingTextColor || status == CriticalColor || status == DamagedColor) color = new Color(status.r, status.g, status.b, .85f);
            Widgets.DrawLine(start, elbow, color, focus ? 2.5f : 2f);
            Widgets.DrawLine(elbow, target, color, focus ? 2.5f : 2f);
            Widgets.DrawBoxSolid(new Rect(start.x - 2f, start.y - 2f, 4f, 4f), color);
            CommandArc(target, focus ? 7f : 5f, color);
            if (focus)
            {
                float travel = Mathf.Repeat(Time.realtimeSinceStartup * .7f, 1f);
                Vector2 signal = Vector2.Lerp(elbow, target, travel);
                Widgets.DrawBoxSolid(new Rect(signal.x - 2f, signal.y - 2f, 4f, 4f), color);
                TWLK_WorkbenchTheme.Corners(new Rect(target.x - 13f, target.y - 13f, 26f, 26f));
            }
            Widgets.DrawBoxSolid(new Rect(target.x - 1.5f, target.y - 1.5f, 3f, 3f), status);
            TWLK_WorkbenchTheme.Label(new Rect(target.x + 8f, target.y - 16f, 30f, 20f), index, color, 10);
        }

        private static void DrawCommandCard(Rect rect, Pawn pawn, string label, BodyPartRecord part, PartStatus status, SubPartSpec[] sub, CommandShape shape, string index, bool bodyHover, int cardIndex)
        {
            bool hovered = Mouse.IsOver(rect), focus = hovered || bodyHover || part != null && commandSelectedPart == part;
            Color color = GetStatusTextColor(status.Fraction, status.Missing);
            DrawDiagnosticCard(rect, color, focus, false);
            TWLK_HealthWorkbenchTheme.Label(new Rect(rect.x + 10f, rect.y + 4f, rect.width - 48f, 28f), label, TWLK_HealthWorkbenchTheme.TextColor);
            TWLK_WorkbenchTheme.Label(new Rect(rect.xMax - 34f, rect.y + 6f, 24f, 24f), index, TWLK_WorkbenchTheme.Quiet, 12, TextAnchor.MiddleRight);
            Rect thumb = new Rect(rect.x + 12f, rect.y + 35f, 88f, 62f);
            if (Event.current.type == EventType.Repaint && shape?.Valid == true)
            {
                float scale = Mathf.Min(thumb.width / (shape.UV.width * shape.Source.width), thumb.height / (shape.UV.height * shape.Source.height));
                float width = shape.UV.width * shape.Source.width * scale, height = shape.UV.height * shape.Source.height * scale;
                Rect fitted = new Rect(thumb.center.x - width / 2f, thumb.center.y - height / 2f, width, height);
                var old = GUI.color; GUI.color = new Color(color.r, color.g, color.b, .28f);
                GUI.DrawTextureWithTexCoords(fitted, shape.Source, shape.UV, true); GUI.color = color; GUI.DrawTexture(fitted, shape.Outline); GUI.color = old;
            }
            var text = PerfCardText(cardIndex, pawn, part, status, sub);
            TWLK_HealthWorkbenchTheme.Label(new Rect(rect.x + 108f, rect.y + 34f, rect.width - 120f, 36f), text.Value, color, GameFont.Medium, TextAnchor.MiddleRight);
            TWLK_HealthWorkbenchTheme.Label(new Rect(rect.x + 108f, rect.y + 69f, rect.width - 120f, 27f), text.Health, TWLK_WorkbenchTheme.Ink, GameFont.Tiny, TextAnchor.MiddleRight);
            TWLK_HealthWorkbenchTheme.Label(new Rect(rect.x + 10f, rect.yMax - 29f, rect.width - 20f, 23f), text.State, text.SubAbnormal ? MissingTextColor : TWLK_WorkbenchTheme.Quiet, GameFont.Tiny);
            DrawSegmentedBar(new Rect(rect.x + 10f, rect.yMax - 5f, rect.width - 20f, 3f), status.Fraction, color, 12);
            if (hovered)
            {
                if (text.Tooltip == null) text.Tooltip = BuildPartCardTooltip(pawn, label, status, part, sub);
                TooltipHandler.TipRegion(rect, text.Tooltip);
            }
            if (Widgets.ButtonInvisible(rect, true)) { commandSelectedPart = part; OpenPartDetail(pawn, label, status, part, sub); }
        }

        private static HoverDetailRequest DrawCommandModules(Rect stage, Pawn pawn, List<ModuleStatus> left, List<ModuleStatus> right)
        {
            float portraitWidth = Mathf.Clamp(stage.width * .32f, 238f, 304f);
            Rect portrait = new Rect(stage.x + 8f, stage.y + 8f, portraitWidth - 16f, stage.height - 24f);
            Rect deck = new Rect(stage.x + portraitWidth + 20f, stage.y, stage.width - portraitWidth - 20f, stage.height);
            if (TWLK_HealthWorkbenchTheme.Button(new Rect(deck.x, deck.y, deck.width, 32f), TWLK_Translation.Get("TWLK_UI_DamagedOnly"), damagedModulesOnly))
            { damagedModulesOnly = !damagedModulesOnly; moduleScrollPosition = Vector2.zero; }
            int count = left.Count + right.Count, visible = 0, first = -1;
            for (int i = 0; i < count; i++)
            {
                var module = i < left.Count ? left[i] : right[i - left.Count];
                if (damagedModulesOnly && !module.Missing && module.Fraction >= 1f) continue;
                if (first < 0) first = i; visible++;
            }
            if (commandModuleIndex >= count) commandModuleIndex = Math.Max(0, first);
            if (damagedModulesOnly && commandModuleIndex < count)
            {
                var current = commandModuleIndex < left.Count ? left[commandModuleIndex] : right[commandModuleIndex - left.Count];
                if (!current.Missing && current.Fraction >= 1f) commandModuleIndex = Math.Max(0, first);
            }
            int columns = deck.width >= 420f ? 2 : 1;
            float width = (deck.width - ScrollbarWidth - (columns - 1) * 8f) / columns;
            float cardHeight = 108f;
            Rect viewport = new Rect(deck.x, deck.y + 42f, deck.width, Mathf.Min(366f, stage.height * .57f));
            Widgets.BeginScrollView(viewport, ref moduleScrollPosition,
                new Rect(0, 0, deck.width - ScrollbarWidth, Mathf.Max(viewport.height, Mathf.CeilToInt(visible / (float)columns) * (cardHeight + 8f))));
            int rowIndex = 0;
            for (int i = 0; i < count; i++)
            {
                var module = i < left.Count ? left[i] : right[i - left.Count];
                if (damagedModulesOnly && !module.Missing && module.Fraction >= 1f) continue;
                Rect card = new Rect((rowIndex % columns) * (width + 8f), (rowIndex / columns) * (cardHeight + 8f), width, cardHeight); rowIndex++;
                if (card.yMax < moduleScrollPosition.y || card.y > moduleScrollPosition.y + viewport.height) continue;
                bool hovered = Mouse.IsOver(card);
                if (hovered) commandModuleIndex = i;
                Color color = GetStatusTextColor(module.Fraction, module.Missing);
                DrawDiagnosticCard(card, color, hovered || commandModuleIndex == i, false);
                TWLK_HealthWorkbenchTheme.Label(new Rect(card.x + 12f, card.y + 5f, width - 24f, 27f), module.Label, TWLK_HealthWorkbenchTheme.TextColor);
                if (Event.current.type == EventType.Repaint)
                {
                    Vector2 center = new Vector2(card.x + 31f, card.y + 64f);
                    CommandArc(center, 17f, commandFaint);
                    CommandArc(center, 17f, color, module.Fraction);
                    Widgets.DrawBoxSolid(new Rect(center.x - 2f, center.y - 2f, 4f, 4f), color);
                }
                string value = module.DisplayValue;
                TWLK_HealthWorkbenchTheme.Label(new Rect(card.x + 60f, card.y + 35f, width - 72f, 32f), value, color, GameFont.Medium, TextAnchor.MiddleRight);
                TWLK_HealthWorkbenchTheme.Label(new Rect(card.x + 60f, card.y + 69f, width - 72f, 25f), module.DisplayHealth, TWLK_WorkbenchTheme.Ink, GameFont.Tiny, TextAnchor.MiddleRight);
                DrawSegmentedBar(new Rect(card.x + 12f, card.yMax - 5f, width - 24f, 3f), module.Fraction, color, 10);
                if (Widgets.ButtonInvisible(card, true))
                {
                    UpdateCommandModuleDetail(pawn, module, i);
                    Find.WindowStack.Add(new Dialog_TWLK_DiagnosticDetail(module.Label, pawn.LabelShortCap, commandModuleDetail));
                }
            }
            if (visible == 0) TWLK_HealthWorkbenchTheme.Label(new Rect(8f, 10f, deck.width - 30f, 32f), TWLK_Translation.Get("TWLK_UI_NoAlerts"), TWLK_WorkbenchTheme.Ink);
            Widgets.EndScrollView();
            Rect detail = new Rect(deck.x, viewport.yMax + 12f, deck.width, stage.yMax - viewport.yMax - 12f);
            TWLK_HealthWorkbenchTheme.DrawPanel(detail);
            if (visible > 0 && commandModuleIndex < count)
            {
                var selected = commandModuleIndex < left.Count ? left[commandModuleIndex] : right[commandModuleIndex - left.Count];
                UpdateCommandModuleDetail(pawn, selected, commandModuleIndex);
                TWLK_HealthWorkbenchTheme.Label(new Rect(detail.x + 14f, detail.y + 8f, detail.width - 28f, 30f), selected.Label, TWLK_HealthWorkbenchTheme.TextColor);
                Rect text = new Rect(detail.x + 14f, detail.y + 44f, detail.width - 28f, Mathf.Max(1f, detail.height - 56f));
                float textWidth = text.width - ScrollbarWidth;
                if (commandDetailWidth != textWidth)
                { commandDetailWidth = textWidth; commandDetailHeight = TWLK_WorkbenchTheme.ParagraphHeight(commandModuleDetail, textWidth, 16); }
                Widgets.BeginScrollView(text, ref commandDetailScroll, new Rect(0, 0, textWidth, Mathf.Max(text.height, commandDetailHeight)));
                TWLK_WorkbenchTheme.Paragraph(new Rect(0, 0, textWidth, commandDetailHeight), commandModuleDetail, TWLK_WorkbenchTheme.Ink, 16);
                Widgets.EndScrollView();
            }
            else TWLK_HealthWorkbenchTheme.Label(detail.ContractedBy(14f), TWLK_Translation.Get("TWLK_UI_NoAlerts"), TWLK_WorkbenchTheme.Ink);
            DrawCommandStageFrame(new Rect(stage.x, stage.y, portraitWidth, stage.height), portrait);
            return DrawBodyDiagram(portrait, pawn);
        }

        private static void UpdateCommandModuleDetail(Pawn pawn, ModuleStatus module, int index)
        {
            if (commandDetailPawn == pawn.thingIDNumber && commandDetailIndex == index && commandDetailExpiry == nextDisplayCacheTime) return;
            if (commandDetailPawn != pawn.thingIDNumber || commandDetailIndex != index) commandDetailScroll = Vector2.zero;
            commandDetailPawn = pawn.thingIDNumber; commandDetailIndex = index; commandDetailExpiry = nextDisplayCacheTime;
            var builder = new System.Text.StringBuilder(module.Detail ?? string.Empty);
            foreach (BodyPartRecord part in module.Parts)
            {
                if (builder.Length > 0) builder.AppendLine().AppendLine();
                builder.Append(BuildPartCardTooltip(pawn, GetSidedPartLabel(pawn, part), GetPartStatus(pawn, part), part, null));
            }
            if (builder.Length == 0) builder.Append(module.Value ?? (module.Current + " / " + module.Maximum + " HP"));
            string updated = builder.ToString();
            if (updated != commandModuleDetail) { commandModuleDetail = updated; commandDetailWidth = -1f; }
        }
    }
}
