using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace TWLK
{
    [StaticConstructorOnStartup]
    [HarmonyPatch]
    public static partial class TWLK_TiantuHealthVisualization
    {
        private const float OriginalWidth = 630f;
        private const float ExpandedSidebarWidth = 1000f;
        private const float CollapsedHandleWidth = 30f;
        private const float ExpandedTabHeight = 940f;
        private const float MinimumTabHeight = 430f;
        private const float ScreenHorizontalMargin = 80f;
        private const float ScreenVerticalMargin = 180f;
        private const float MinimumScrollableContentWidth = 760f;
        // 三栏布局下立绘居中，两侧部位列各自的最小宽度，保证标签不过度截断。
        private const float MinSideColumnWidth = 190f;
        private const float FullContentAreaHeight = 900f;
        private const float ScrollbarWidth = 16f;

        // 状态分级阈值。此前在四个取色函数里各写一遍，任何调整都必须四处同步。
        private const float CriticalFractionThreshold = 0.35f;
        private const float DamagedFractionThreshold = 0.75f;

        private const float CardGap = 8f;
        private const float ModuleGap = 5f;
        private const float SectionGap = 8f;
        private const float ColumnGap = 8f;
        private const float SelfMaintenancePanelHeight = 118f;
        private const float MinCardHeight = 20f;
        private const float MinModuleHeight = 16f;

        internal static readonly FieldInfo SizeField =
            AccessTools.Field(typeof(InspectTabBase), "size");
        private static readonly PropertyInfo PaneTopYProperty =
            AccessTools.Property(typeof(InspectTabBase), "PaneTopY");

        internal sealed class TabSizeState { internal Vector2 Original, Assigned; }
        internal static readonly ConditionalWeakTable<ITab_Pawn_Health, TabSizeState> TabSizes =
            new ConditionalWeakTable<ITab_Pawn_Health, TabSizeState>();
        // FillTab 进行期间置位：健康卡宽度补丁只在这个窗口内介入。
        // DrawPawnHealthCard 若被其他入口调用（悬浮信息、第三方对话框）则完全不动。
        internal static bool TabDrawActive;
        internal static ITab_Pawn_Health ActiveTab;
        private static bool expanded = true;
        private static Vector2 sidebarScrollPosition;
        private static Vector2 moduleScrollPosition;
        private static bool showModules;
        private static bool damagedModulesOnly;
        private static BodyPartRecord hoveredCardPart;
        private static Vector2 hoveredCardAnchor;

        // expanded/滚动位置此前是纯全局状态：tab 已打开时切换选中角色不会重置，
        // 上一个角色的滚动位置会串到下一个角色身上。按角色记忆并在切换时归零。
        private static int lastSidebarPawnId = -1;

        // 身体树在运行期不变，但 FindParts 此前每帧被调用几十次，
        // 每次都做一遍 LINQ Where+ToList。按 BodyDef 缓存同名部位列表。
        private static readonly Dictionary<BodyDef, Dictionary<string, List<BodyPartRecord>>>
            PartsByBodyDef = new Dictionary<BodyDef, Dictionary<string, List<BodyPartRecord>>>();

        private static readonly List<BodyPartRecord> EmptyPartList = new List<BodyPartRecord>();

        // 缺失部位集合与其余诊断数据共用刷新窗口，见 EnsureMissingPartsCache。
        private static readonly HashSet<BodyPartRecord> MissingPartsCache =
            new HashSet<BodyPartRecord>();
        private static Pawn missingPartsCachePawn;

        // 健康页每次重绘都会访问同一批身体部位。以少量帧为窗口缓存，
        // 避免每帧重复遍历 HediffSet、构造模块列表和排序维修目标。
        private const float DisplayCacheSeconds = 0.2f;
        private static Pawn displayCachePawn;
        private static float nextDisplayCacheTime;
        private static readonly Dictionary<BodyPartRecord, PartStatus> PartStatusCache =
            new Dictionary<BodyPartRecord, PartStatus>();
        private static readonly Dictionary<BodyPartRecord, SubPartDisplay> SubPartTextCache =
            new Dictionary<BodyPartRecord, SubPartDisplay>();
        private static List<ModuleStatus> leftModulesCache;
        private static List<ModuleStatus> rightModulesCache;
        private static List<Hediff> orderedRepairTargetsCache;

        static TWLK_TiantuHealthVisualization()
        {
            // RimWorld 要求 Texture2D 静态资源在主线程启动阶段加载。
            EnsureTexturesLoaded();
        }

        private static readonly Color PanelColor = TWLK_WorkbenchTheme.Panel;
        private static readonly Color OutlineColor = TWLK_WorkbenchTheme.Line;
        private static readonly Color HealthyColor = TWLK_WorkbenchTheme.Good;
        private static readonly Color DamagedColor = new Color(.88f, .72f, .43f);
        private static readonly Color CriticalColor = TWLK_WorkbenchTheme.Bad;
        // 立绘遮罩用的“空缺”填充色，刻意压暗以表达部位缺失。
        private static readonly Color MissingColor = new Color(0.22f, 0.06f, 0.06f);
        // 同一个暗色用作文字会与卡片底色融在一起，文字与色标另用可读的亮色。
        private static readonly Color MissingTextColor = new Color(0.90f, 0.42f, 0.38f);
        private static readonly Color CardFill = TWLK_WorkbenchTheme.Panel;
        private static readonly Color CardHoverFill = new Color(.064f, .12f, .17f, 1f);
        private static readonly Color CardTopLight = new Color(0.22f, 0.72f, 0.78f, 0.20f);
        private static readonly Color CardBottomShade = new Color(0.01f, 0.018f, 0.024f, 0.62f);
        private static readonly Color GridColor = new Color(0.18f, 0.66f, 0.72f, 0.10f);

        private sealed class PortraitTextureSet
        {
            public Texture2D[] textures;
            public Rect coordinates = new Rect(0f, 0f, 1f, 1f);
            public bool coordinatesResolved;
            public MaskLayer[] layers;
        }

        private static readonly Dictionary<string, PortraitTextureSet> PortraitTextures =
            new Dictionary<string, PortraitTextureSet>();
        private static PortraitTextureSet activePortraitTextures;
        private static Texture2D healthPortrait => activePortraitTextures?.textures[0];
        private static Texture2D headMask => activePortraitTextures?.textures[1];
        private static Texture2D torsoMask => activePortraitTextures?.textures[2];
        private static Texture2D powerCoreMask => activePortraitTextures?.textures[3];
        private static Texture2D leftArmMask => activePortraitTextures?.textures[4];
        private static Texture2D rightArmMask => activePortraitTextures?.textures[5];
        private static Texture2D leftLegMask => activePortraitTextures?.textures[6];
        private static Texture2D rightLegMask => activePortraitTextures?.textures[7];

        private static readonly Dictionary<Texture2D, byte[]> MaskAlphaCache =
            new Dictionary<Texture2D, byte[]>();

        private static readonly Dictionary<Texture2D, Vector2Int> MaskSizeCache =
            new Dictionary<Texture2D, Vector2Int>();

        private static readonly Color ModuleHoverFillBoost = new Color(0.35f, 0.85f, 1f, 0.38f);

        // 立绘四周有大片透明留白，绘制时按 Alpha 包围盒裁掉，
        // 这样在同样的面板尺寸下角色可以画得更大。
        private const byte PortraitAlphaThreshold = 8;
        private static Rect portraitTexCoords
        {
            get => activePortraitTextures.coordinates;
            set => activePortraitTextures.coordinates = value;
        }
        private static bool portraitTexCoordsResolved
        {
            get => activePortraitTextures.coordinatesResolved;
            set => activePortraitTextures.coordinatesResolved = value;
        }

        public static IEnumerable<MethodBase> TargetMethods()
        {
            // 字符串方法名没有编译期校验：目标缺失时跳过该补丁而不是让 PatchAll
            // 整体失败、后续补丁全部失册。
            MethodBase fillTab = AccessTools.Method(typeof(ITab_Pawn_Health), "FillTab");
            if (fillTab == null)
            {
                Log.Error("[TWLK] 找不到 ITab_Pawn_Health:FillTab，健康页补丁未装载。");
                yield break;
            }

            yield return fillTab;
        }

        public static void ResetExpanded()
        {
            expanded = true;
            sidebarScrollPosition = Vector2.zero;
        }

        public static void Prefix(ITab_Pawn_Health __instance)
        {
            TabDrawActive = true;
            ActiveTab = __instance;
            ApplyTabSize(__instance);
        }

        // UpdateSize 必须在 TabRect 计算窗口裁切范围之前完成扩展。
        // FillTab 的调用保留给直接绘制该页的入口，两次应用不会重复叠加。
        internal static void ApplyTabSize(ITab_Pawn_Health tab)
        {
            Pawn pawn = GetSelectedPawn();
            if (SizeField == null)
            {
                return;
            }

            bool isTiantu = TWLK_TiantuUtility.IsTiantuPawn(pawn);
            Vector2 current = (Vector2)SizeField.GetValue(tab);
            TabSizes.TryGetValue(tab, out var state);
            if (!isTiantu)
            {
                // 他人可能只重设宽度（如 Nice Health Tab）。逐轴撤回本包仍在位的
                // 增量，既保留对方的新宽度，也不把天菟页高度遗留给普通角色。
                if (state != null)
                {
                    Vector2 restored = new Vector2(
                        Approximately(current.x, state.Assigned.x) ? state.Original.x : current.x,
                        Approximately(current.y, state.Assigned.y) ? state.Original.y : current.y);
                    if (!Approximately(current, restored)) SizeField.SetValue(tab, restored);
                }
                TabSizes.Remove(tab);
                return;
            }
            // 基线始终取"他人给出的尺寸"：Other mod（Compact Hediffs 等）在
            // 构造或 UpdateSize 阶段写入自己的增量；本包在其后、窗口布局之前合并。
            // 检测到当前值不等于本补丁上次写入的值，说明改动来自他人，重新取基线，
            // 再在基线之上叠加天菟侧栏——这样双方尺寸是叠加而非互相覆盖。
            if (state == null) { state = new TabSizeState { Original = current }; TabSizes.Add(tab, state); }
            else
            {
                // 对方只改一轴时，另一轴仍是本包赋值，不能误收为外部基线。
                if (!Approximately(current.x, state.Assigned.x)) state.Original.x = current.x;
                if (!Approximately(current.y, state.Assigned.y)) state.Original.y = current.y;
            }

            float baseWidth = Mathf.Max(1f, state.Original.x);
            float width = baseWidth;
            // RimWorld 已将 UI.screenWidth/Height 换算为当前 UI 缩放下的逻辑尺寸。
            float logicalScreenWidth = UI.screenWidth;
            float logicalScreenHeight = UI.screenHeight;
            float maxTabWidth = Mathf.Max(baseWidth, logicalScreenWidth - ScreenHorizontalMargin);
            float requestedSidebarWidth = expanded
                ? ExpandedSidebarWidth * SidebarDisplayScale
                : CollapsedHandleWidth;
            float sidebarWidth = Mathf.Clamp(
                maxTabWidth - baseWidth,
                CollapsedHandleWidth,
                requestedSidebarWidth);
            width += sidebarWidth;
            // 高度取"他人高度"与"屏幕可用高度"的较大者，不再用屏幕值直接覆盖：
            // 否则 Compact Hediffs 之类设置的额外高度会被静默抹掉。
            float desiredHeight = Mathf.Clamp(
                logicalScreenHeight - ScreenVerticalMargin,
                MinimumTabHeight,
                ExpandedTabHeight * SidebarDisplayScale);
            // 健康页底部锚定检视面板，不能只减屏幕边距：UI缩放后会向上越屏。
            // 为标题页签的30px及顶部10px留位；他人主动设置的更高高度仍保留。
            float paneTop = PaneTopYProperty != null
                ? (float)PaneTopYProperty.GetValue(tab, null)
                : logicalScreenHeight - 200f;
            desiredHeight = Mathf.Min(desiredHeight, Mathf.Max(1f, paneTop - 40f));
            float height = Mathf.Max(state.Original.y, desiredHeight);

            state.Assigned = new Vector2(width, height);
            SizeField.SetValue(tab, state.Assigned);
        }

        private static bool Approximately(float a, float b) => Mathf.Abs(a - b) < 0.01f;

        internal static bool Approximately(Vector2 a, Vector2 b)
            => Approximately(a.x, b.x) && Approximately(a.y, b.y);

        public static void Postfix(ITab_Pawn_Health __instance)
        {
            Pawn pawn = GetSelectedPawn();
            if (!TWLK_TiantuUtility.IsTiantuPawn(pawn) || SizeField == null)
            {
                return;
            }

            Vector2 size = (Vector2)SizeField.GetValue(__instance);
            float baseWidth = TabSizes.TryGetValue(__instance, out var state) ? state.Original.x : OriginalWidth;
            DrawScaledSidebar(new Rect(baseWidth, 0f, size.x - baseWidth, size.y), pawn);
        }


        // 原版 FillTab 抛异常时也要清 TabDrawActive，否则标记卡死后
        // 健康卡补丁会在其他调用点误介入。Finalizer 恒定运行并把异常原样抛回。
        public static Exception Finalizer(Exception __exception)
        {
            TabDrawActive = false;
            ActiveTab = null;
            return __exception;
        }

        private static Pawn GetSelectedPawn()
        {
            Thing thing = Find.Selector.SingleSelectedThing;
            if (thing is Pawn pawn)
            {
                return pawn;
            }

            return (thing as Corpse)?.InnerPawn;
        }

        private static void DrawSidebar(Rect rect, Pawn pawn)
        {
            EnsureTexturesLoaded(TWLK_TiantuProfiles.Appearance(pawn)?.healthTexturePrefix);
            EnsureDisplayCaches(pawn);

            // tab 已打开时切换选中角色不会触发 OnOpen，
            // 上一个角色的滚动位置会原样留给下一个角色。这里补上归零。
            int pawnId = pawn?.thingIDNumber ?? -1;
            if (pawnId != lastSidebarPawnId)
            {
                lastSidebarPawnId = pawnId;
                sidebarScrollPosition = Vector2.zero;
                moduleScrollPosition = Vector2.zero;
                hoveredCardPart = null;
            }

            Rect backgroundRect = new Rect(
                rect.x + 1f,
                rect.y + 1f,
                Mathf.Max(0f, rect.width - 2f),
                Mathf.Max(0f, rect.height - 2f));
            DrawHealthWindowBackground(backgroundRect);

            Rect toggleRect = new Rect(rect.x + 3f, rect.y + 8f, 24f, 28f);
            bool toggleClicked = TWLK_HealthWorkbenchTheme.Button(toggleRect,
                expanded ? ">" : "<", false);
            if (toggleClicked)
            {
                expanded = !expanded;
            }
            TooltipHandler.TipRegion(
                toggleRect,
                TWLK_Translation.Get(
                    expanded
                        ? "TWLK_Health_CollapseSidebar"
                        : "TWLK_Health_ExpandSidebar"));

            if (!expanded)
            {
                DrawSidebarFrame(rect);
                return;
            }

            Rect contentArea = new Rect(
                rect.x + 32f,
                rect.y + 8f,
                Mathf.Max(0f, rect.width - 42f),
                Mathf.Max(0f, rect.height - 16f));
            if (contentArea.width <= 0f || contentArea.height <= 0f)
            {
                DrawSidebarFrame(rect);
                return;
            }

            int extraRows = Math.Max(BodyCards(pawn, TWLK_HealthColumn.Left).Length, BodyCards(pawn, TWLK_HealthColumn.Right).Length);
            float contentHeight = FullContentAreaHeight + extraRows * 132f;
            bool verticalScroll = contentArea.height < contentHeight;
            float availableWidth = contentArea.width -
                (verticalScroll ? ScrollbarWidth : 0f);
            bool horizontalScroll =
                availableWidth < MinimumScrollableContentWidth;
            float availableHeight = contentArea.height -
                (horizontalScroll ? ScrollbarWidth : 0f);
            if (!verticalScroll && availableHeight < contentHeight)
            {
                verticalScroll = true;
                availableWidth = contentArea.width - ScrollbarWidth;
                horizontalScroll =
                    availableWidth < MinimumScrollableContentWidth;
                availableHeight = contentArea.height -
                    (horizontalScroll ? ScrollbarWidth : 0f);
            }

            HoverDetailRequest hover;
            if (verticalScroll || horizontalScroll)
            {
                Rect viewRect = new Rect(
                    0f,
                    0f,
                    Mathf.Max(MinimumScrollableContentWidth, availableWidth),
                    Mathf.Max(contentHeight, availableHeight));

                Widgets.BeginScrollView(
                    contentArea,
                    ref sidebarScrollPosition,
                    viewRect);
                hover = DrawSidebarContent(viewRect, pawn);
                Widgets.EndScrollView();

                // 滚动区内部是 view 坐标系，EndScrollView 之后回到窗口坐标系。
                // 悬停详情要在滚动区之外绘制才不会被 GUI 裁剪矩形切掉，
                // 因此这里把记录下来的鼠标位置换算回窗口坐标。
                if (hover.Active)
                {
                    hover = hover.WithMousePos(
                        hover.MousePos - sidebarScrollPosition + contentArea.position);
                }
            }
            else
            {
                sidebarScrollPosition = Vector2.zero;
                hover = DrawSidebarContent(contentArea, pawn);
            }

            DrawSidebarFrame(rect);

            // 详情框在整条侧栏范围内定位，不再受滚动视口裁剪。
            if (hover.Active)
            {
                DrawHoverPartDetail(rect.ContractedBy(4f), hover);
            }

            GUI.color = Color.white;
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
        }

        private static void DrawHealthWindowBackground(Rect rect)
        {
            if (rect.width <= 0f || rect.height <= 0f)
            {
                return;
            }

            // 与已通过的武器工作台共用蜂窝和扫描渲染，缓存仅随尺寸变化重建。
            TWLK_HealthWorkbenchTheme.DrawWindowBackground(rect);
        }

        private static void EnsureDisplayCaches(Pawn pawn)
        {
            if (displayCachePawn == pawn &&
                Time.realtimeSinceStartup < nextDisplayCacheTime)
            {
                return;
            }

            displayCachePawn = pawn;
            nextDisplayCacheTime = Time.realtimeSinceStartup + DisplayCacheSeconds;
            PartStatusCache.Clear();
            SubPartTextCache.Clear();
            leftModulesCache = null;
            rightModulesCache = null;
            orderedRepairTargetsCache = null;
            perfLeftBodyCards = perfRightBodyCards = null;
            perfDiagramLayers = null;
            perfVisibleHediffs.Clear();
            for (int i = 0; i < perfCards.Length; i++) if (perfCards[i] != null) { perfCards[i].Tooltip = null; perfCards[i].Expiry = -1f; }
            maintenanceDisplay = null;
            MissingPartsCache.Clear();
            missingPartsCachePawn = null;
        }

        private static HoverDetailRequest DrawSidebarContent(
            Rect contentArea,
            Pawn pawn)
        {
            return DrawCommandContent(contentArea, pawn);
        }

        private static void DrawSidebarFrame(Rect rect)
        {
            if (rect.width <= 0f || rect.height <= 0f)
            {
                return;
            }

            GUI.color = OutlineColor;
            Widgets.DrawLineHorizontal(rect.x, rect.y, rect.width);
            Widgets.DrawLineHorizontal(rect.x, rect.yMax - 1f, rect.width);
            Widgets.DrawLineVertical(rect.x, rect.y, rect.height);
            Widgets.DrawLineVertical(rect.xMax - 1f, rect.y, rect.height);
            GUI.color = Color.white;
        }

        private static void DrawSummaryMetric(Rect rect, string label, string value,
            float fraction, Color color)
        {
            TWLK_HealthWorkbenchTheme.DrawPanel(rect);
            Rect inner = rect.ContractedBy(10f, 5f);
            TWLK_HealthWorkbenchTheme.Label(new Rect(inner.x, inner.y, inner.width * .60f, 28f),
                label, TWLK_HealthWorkbenchTheme.TextDimColor);
            TWLK_HealthWorkbenchTheme.Label(new Rect(inner.x + inner.width * .60f, inner.y,
                inner.width * .40f, 32f), value, color, GameFont.Medium, TextAnchor.MiddleRight);
            DrawSegmentedBar(new Rect(inner.x, rect.yMax - 13f, inner.width, 5f), fraction, color, 12);
        }

        private static void DrawSegmentedBar(Rect rect, float fraction, Color color, int segmentCount)
        {
            if (rect.width <= 0f || rect.height <= 0f || Event.current.type != EventType.Repaint) return;
            Widgets.DrawBoxSolid(rect, new Color(.018f, .034f, .053f, 1f));
            Widgets.DrawBoxSolid(new Rect(rect.x, rect.y, rect.width * Mathf.Clamp01(fraction), rect.height), color);
            if (rect.height >= 5f)
                for (int i = 1; i < segmentCount; i++)
                    Widgets.DrawBoxSolid(new Rect(rect.x + rect.width * i / segmentCount, rect.y, 1f, rect.height), TWLK_WorkbenchTheme.Background);
        }

        private static void OpenDiagnosticReport(Pawn pawn)
        {
            Find.WindowStack.Add(new Dialog_TWLK_DiagnosticDetail(
                TWLK_Translation.Get("TWLK_UI_DiagnosticReport"), pawn.LabelShortCap,
                BuildDiagnosticReport(pawn)));
        }

        private static string BuildDiagnosticReport(Pawn pawn)
        {
            System.Text.StringBuilder report = new System.Text.StringBuilder();
            foreach (BodyPartRecord part in pawn.RaceProps.body.AllParts)
            {
                if (IsCoveredInDiagnosticReport(pawn, part)) continue;
                PartStatus status = GetPartStatus(pawn, part);
                if (!status.Missing && status.Current >= status.Maximum) continue;
                if (part.parent != null && IsPartOrAncestorMissing(pawn, part.parent)) continue;
                report.AppendLine(GetSidedPartLabel(pawn, part) + "  " +
                    (status.Missing ? TWLK_Translation.Get("TWLK_Health_Missing")
                        : status.Current + " / " + status.Maximum));
            }
            foreach (Hediff hediff in pawn.health.hediffSet.hediffs)
                if (hediff.Visible && !(hediff is Hediff_MissingPart))
                    report.AppendLine((hediff.Part == null ? string.Empty
                        : GetSidedPartLabel(pawn, hediff.Part) + "  /  ") + hediff.LabelCap);
            if (report.Length == 0)
                report.Append(TWLK_Translation.Get("TWLK_UI_NoAlerts"));
            return report.ToString();
        }

        private static void OpenRepairQueue(Pawn pawn, List<Hediff> targets)
        {
            System.Text.StringBuilder report = new System.Text.StringBuilder();
            Hediff_TWLK_PowerCoreAutoRepair controller = pawn.health.hediffSet.hediffs
                .OfType<Hediff_TWLK_PowerCoreAutoRepair>().FirstOrDefault(h => h.Part == null);
            Hediff currentTarget = controller?.GetDisplayedRepairTarget(targets);
            List<Hediff> displayTargets = new List<Hediff>(targets);
            if (currentTarget != null && displayTargets.Remove(currentTarget))
                displayTargets.Insert(0, currentTarget);
            for (int i = 0; i < displayTargets.Count; i++)
            {
                Hediff target = displayTargets[i];
                report.AppendLine((i + 1) + ". " + target.LabelCap +
                    (target.Part == null ? string.Empty : " / " + GetSidedPartLabel(pawn, target.Part)));
                report.AppendLine(TWLK_Translation.Format("TWLK_Repair_Remaining",
                    GetRepairTargetRemaining(pawn, target).ToString("0.##")));
                report.AppendLine();
            }
            if (report.Length == 0) report.Append(TWLK_Translation.Get("TWLK_Repair_TargetNone"));
            Find.WindowStack.Add(new Dialog_TWLK_DiagnosticDetail(
                TWLK_Translation.Get("TWLK_UI_RepairQueue"), pawn.LabelShortCap, report.ToString()));
        }

        private static void EnsureTexturesLoaded(string prefix = null)
        {
            if (prefix == null && activePortraitTextures != null) return;
            prefix = prefix ?? "UI/Tiantu/TiantuHealth";
            if (PortraitTextures.TryGetValue(prefix, out PortraitTextureSet cached))
            {
                activePortraitTextures = cached;
                return;
            }

            // Cache each appearance once, including failed loads and alpha bounds.
            activePortraitTextures = new PortraitTextureSet
            {
                textures = new[]
                {
                    LoadReadableTexture(prefix + "Portrait"),
                    LoadReadableTexture(prefix + "Mask_Head"),
                    LoadReadableTexture(prefix + "Mask_Torso"),
                    LoadReadableTexture(prefix + "Mask_PowerCore"),
                    LoadReadableTexture(prefix + "Mask_LeftArm"),
                    LoadReadableTexture(prefix + "Mask_RightArm"),
                    LoadReadableTexture(prefix + "Mask_LeftLeg"),
                    LoadReadableTexture(prefix + "Mask_RightLeg")
                }
            };
            PortraitTextures.Add(prefix, activePortraitTextures);
        }

        private static Texture2D LoadReadableTexture(string contentPath)
        {
            Texture2D loaded = null;
            try
            {
                string fullPath = FindTextureFullPath(contentPath);
                if (!fullPath.NullOrEmpty() && File.Exists(fullPath))
                {
                    byte[] bytes = File.ReadAllBytes(fullPath);
                    Texture2D tex = loaded = new Texture2D(2, 2, TextureFormat.ARGB32, false);
                    if (tex.LoadImage(bytes))
                    {
                        tex.name = contentPath;
                        tex.filterMode = FilterMode.Bilinear;
                        tex.wrapMode = TextureWrapMode.Clamp;
                        // 立绘与遮罩严格保留原始 Alpha，RGB 统一为白色。
                        // 透明像素的 RGB 可能保留导出前颜色，不能据此恢复 Alpha。
                        NormalizeMaskToWhite(tex);
                        CacheMaskAlpha(tex);
                        loaded = null; // Ownership transfers to the portrait cache.
                        return tex;
                    }


                }
            }
            catch (Exception ex)
            {
                Log.Warning("[TWLK] 加载健康立绘纹理失败: " + contentPath + "\n" + ex);
            }

            finally
            {
                if (loaded != null) UnityEngine.Object.Destroy(loaded);
            }

            // ContentFinder 纹理常为“黑 RGB + Alpha”，直接绘制会全黑。
            // 尽量复制成可读纹理并漂白；失败则退回原纹理。
            Texture2D fallback = ContentFinder<Texture2D>.Get(contentPath, true);
            Texture2D whitened = TryCloneAndWhiten(fallback, contentPath);
            if (whitened != null)
            {
                CacheMaskAlpha(whitened);
                return whitened;
            }

            return fallback;
        }

        private static string FindTextureFullPath(string contentPath)
        {
            string relative = Path.Combine("Textures", contentPath.Replace('/', Path.DirectorySeparatorChar) + ".png");

            try
            {
                foreach (ModContentPack pack in LoadedModManager.RunningModsListForReading)
                {
                    if (pack == null || pack.RootDir.NullOrEmpty())
                    {
                        continue;
                    }

                    bool matched =
                        (!pack.PackageId.NullOrEmpty() &&
                         (pack.PackageId.Equals("laors.tianwailaike.luobo", StringComparison.OrdinalIgnoreCase) ||
                         pack.PackageId.IndexOf("tianwailaike", StringComparison.OrdinalIgnoreCase) >= 0));

                    if (!matched)
                    {
                        continue;
                    }

                    string fullPath = Path.Combine(pack.RootDir, relative);
                    if (File.Exists(fullPath))
                    {
                        return fullPath;
                    }
                }
            }
            catch
            {
            }

            try
            {
                string assemblyDir = Path.GetDirectoryName(typeof(TWLK_TiantuHealthVisualization).Assembly.Location);
                if (!assemblyDir.NullOrEmpty())
                {
                    // Assemblies/ -> 模组根目录
                    string modRoot = Directory.GetParent(assemblyDir)?.FullName;
                    if (!modRoot.NullOrEmpty())
                    {
                        string fullPath = Path.Combine(modRoot, relative);
                        if (File.Exists(fullPath))
                        {
                            return fullPath;
                        }
                    }
                }
            }
            catch
            {
            }

            return null;
        }

        private static Texture2D TryCloneAndWhiten(Texture2D source, string contentPath)
        {
            if (source == null)
            {
                return null;
            }

            RenderTexture rt = null;
            RenderTexture previous = RenderTexture.active;
            Texture2D tex = null;
            try
            {
                rt = RenderTexture.GetTemporary(
                    source.width,
                    source.height,
                    0,
                    RenderTextureFormat.ARGB32);
                Graphics.Blit(source, rt);
                RenderTexture.active = rt;

                tex = new Texture2D(source.width, source.height, TextureFormat.ARGB32, false);
                tex.name = contentPath;
                tex.filterMode = FilterMode.Bilinear;
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.ReadPixels(new Rect(0f, 0f, source.width, source.height), 0, 0);
                tex.Apply(false, false);

                NormalizeMaskToWhite(tex);
                Texture2D result = tex;
                tex = null; // Transfer ownership only after successful normalization.
                return result;
            }
            catch (Exception ex)
            {
                Log.Warning("[TWLK] 漂白 ContentFinder 纹理失败: " + contentPath + "\n" + ex);
                return null;
            }
            finally
            {
                RenderTexture.active = previous;
                if (rt != null) RenderTexture.ReleaseTemporary(rt);
                if (tex != null) UnityEngine.Object.Destroy(tex);
            }
        }

        private static void NormalizeMaskToWhite(Texture2D tex)
        {
            if (tex == null)
            {
                return;
            }

            Color32[] pixels = tex.GetPixels32();
            for (int i = 0; i < pixels.Length; i++)
            {
                // PNG 的完全透明像素仍可能带有非零 RGB；轮廓只能由 Alpha 决定。
                byte alpha = pixels[i].a;
                pixels[i] = alpha > 0
                    ? new Color32(255, 255, 255, alpha)
                    : new Color32(0, 0, 0, 0);
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, false);
        }

        private static void CacheMaskAlpha(Texture2D tex)
        {
            if (tex == null || MaskAlphaCache.ContainsKey(tex))
            {
                return;
            }

            try
            {
                Color32[] pixels = tex.GetPixels32();
                byte[] alpha = new byte[pixels.Length];
                for (int i = 0; i < pixels.Length; i++)
                {
                    alpha[i] = pixels[i].a;
                }

                MaskAlphaCache[tex] = alpha;
                MaskSizeCache[tex] = new Vector2Int(tex.width, tex.height);
            }
            catch (Exception ex)
            {
                Log.Warning("[TWLK] 缓存遮罩 Alpha 失败: " + tex.name + "\n" + ex);
            }
        }

        /// <summary>
        /// 计算立绘非透明区域的归一化纹理坐标。立绘与全部遮罩分辨率一致，共用同一组坐标。
        /// </summary>
        private static Rect GetPortraitTexCoords()
        {
            if (portraitTexCoordsResolved)
            {
                return portraitTexCoords;
            }

            EnsureTexturesLoaded();
            portraitTexCoordsResolved = true;
            if (healthPortrait == null ||
                !MaskAlphaCache.TryGetValue(healthPortrait, out byte[] alpha) ||
                !MaskSizeCache.TryGetValue(healthPortrait, out Vector2Int size) ||
                alpha == null ||
                size.x <= 0 ||
                size.y <= 0 ||
                alpha.Length < size.x * size.y)
            {
                return portraitTexCoords;
            }

            int minX = size.x;
            int maxX = -1;
            int minY = size.y;
            int maxY = -1;
            for (int y = 0; y < size.y; y++)
            {
                int row = y * size.x;
                for (int x = 0; x < size.x; x++)
                {
                    if (alpha[row + x] <= PortraitAlphaThreshold)
                    {
                        continue;
                    }

                    if (x < minX)
                    {
                        minX = x;
                    }

                    if (x > maxX)
                    {
                        maxX = x;
                    }

                    if (y < minY)
                    {
                        minY = y;
                    }

                    if (y > maxY)
                    {
                        maxY = y;
                    }
                }
            }

            if (maxX < minX || maxY < minY)
            {
                return portraitTexCoords;
            }

            // 留出少量边距，避免抗锯齿边缘被裁掉。
            int padX = Mathf.Max(2, Mathf.RoundToInt(size.x * 0.01f));
            int padY = Mathf.Max(2, Mathf.RoundToInt(size.y * 0.01f));
            minX = Mathf.Max(0, minX - padX);
            maxX = Mathf.Min(size.x - 1, maxX + padX);
            minY = Mathf.Max(0, minY - padY);
            maxY = Mathf.Min(size.y - 1, maxY + padY);

            portraitTexCoords = new Rect(
                minX / (float)size.x,
                minY / (float)size.y,
                (maxX - minX + 1) / (float)size.x,
                (maxY - minY + 1) / (float)size.y);
            return portraitTexCoords;
        }

        private static float GetPortraitAspect()
        {
            EnsureTexturesLoaded();
            if (healthPortrait == null || healthPortrait.width <= 0 || healthPortrait.height <= 0)
            {
                return 0.5625f;
            }

            Rect coords = GetPortraitTexCoords();
            float width = healthPortrait.width * coords.width;
            float height = healthPortrait.height * coords.height;
            if (width <= 0f || height <= 0f)
            {
                return 0.5625f;
            }

            return width / height;
        }

        private static void DrawPortraitBackdrop(Rect rect)
        {
            if (rect.width <= 0f || rect.height <= 0f || Event.current.type != EventType.Repaint) return;
            // Keep the continuous page hex field visible behind the diagnostic drawing.
            TWLK_WorkbenchTheme.Border(rect, TWLK_WorkbenchTheme.Line);
            TWLK_WorkbenchTheme.Corners(rect);
        }

        private static Rect GetFittedPortraitRect(Rect outer, Texture2D tex)
        {
            if (tex == null || tex.width <= 0 || tex.height <= 0 || outer.width <= 0f || outer.height <= 0f)
            {
                return outer;
            }

            float texAspect = GetPortraitAspect();
            float outerAspect = outer.width / outer.height;
            if (texAspect > outerAspect)
            {
                float height = outer.width / texAspect;
                float y = outer.y + (outer.height - height) * 0.5f;
                return new Rect(outer.x, y, outer.width, height);
            }

            float width = outer.height * texAspect;
            float x = outer.x + (outer.width - width) * 0.5f;
            return new Rect(x, outer.y, width, outer.height);
        }

        private static HoverDetailRequest DrawBodyDiagram(Rect rect, Pawn pawn)
        {
            EnsureTexturesLoaded();
            Rect portraitRect = GetFittedPortraitRect(rect, healthPortrait);
            DrawPortraitBackdrop(rect);
            DrawCommandPortrait(portraitRect, pawn);
            GUI.color = Color.white;

            MaskLayer[] layers = PerfDiagramLayers(pawn);

            // 命中检测顺序与绘制顺序分开：绘制必须自底向上，
            // 命中要让小面积的内部部位优先于包住它们的大面积部位，
            // 因此动力核心最先、机体躯干作为兜底最后。
            int hoveredIndex = -1;
            for (int i = layers.Length - 1; i >= 7; i--)
                if (layers[i].Mask != null && IsMouseOverMask(portraitRect, layers[i].Mask)) { hoveredIndex = i; break; }
            for (int i = 0; hoveredIndex < 0 && i < MaskHitPriority.Length; i++)
            {
                int index = MaskHitPriority[i];
                if (layers[index].Mask != null && IsMouseOverMask(portraitRect, layers[index].Mask))
                {
                    hoveredIndex = index;
                    break;
                }
            }

            // 部位与状态在这一趟里算出并复用，避免悬停层被重复计算两次。
            BodyPartRecord hoveredPart = null;
            PartStatus hoveredStatus = default(PartStatus);
            for (int i = 0; i < layers.Length; i++)
            {
                BodyPartRecord part = FindPart(pawn, layers[i].PartDefName, layers[i].Occurrence);
                PartStatus status = GetPartStatus(pawn, part);
                DrawPortraitMask(portraitRect, layers[i], status,
                    hovered: i == hoveredIndex || (hoveredCardPart != null && part == hoveredCardPart) || (commandSelectedPart != null && part == commandSelectedPart));
                if (i == hoveredIndex)
                {
                    hoveredPart = part;
                    hoveredStatus = status;
                }
            }

            // The page-wide hex scan is drawn once behind the body and cards.
            if (hoveredIndex < 0) return HoverDetailRequest.None;
            if (Widgets.ButtonInvisible(portraitRect))
                OpenPartDetail(pawn, layers[hoveredIndex].Label, hoveredStatus, hoveredPart, null);
            return new HoverDetailRequest(
                true,
                pawn,
                layers[hoveredIndex].Label,
                hoveredPart,
                hoveredStatus,
                Event.current.mousePosition);
        }

        private static Pawn nativeDiagramPawn;
        private static HairDef nativeDiagramHair;
        private static Rect nativeDiagramCoordinates = new Rect(0f, 0f, 1f, 1f);
        private static readonly Rect[] OrdinaryPartRegions =
        {
            new Rect(0.38f, 0.37f, 0.24f, 0.13f), // Internal core before torso.
            new Rect(0.22f, 0.02f, 0.56f, 0.30f),
            new Rect(0.64f, 0.30f, 0.25f, 0.34f), // Pawn's left is screen-right.
            new Rect(0.11f, 0.30f, 0.25f, 0.34f),
            new Rect(0.50f, 0.59f, 0.29f, 0.41f),
            new Rect(0.21f, 0.59f, 0.29f, 0.41f),
            new Rect(0.32f, 0.30f, 0.36f, 0.34f)
        };
        private static readonly string[] OrdinaryPartNames =
        {
            "TWLK_TiantuPowerCore", "TWLK_TiantuHeadModule", "TWLK_TiantuArmModule", "TWLK_TiantuArmModule",
            "TWLK_TiantuLegModule", "TWLK_TiantuLegModule", "TWLK_TiantuChassis"
        };
        private static readonly int[] OrdinaryPartOccurrences = { 0, 0, 0, 1, 0, 1, 0 };
        private static readonly string[] OrdinaryPartLabelKeys =
        {
            "TWLK_BodyPart_PowerCore", "TWLK_BodyPart_Head", "TWLK_BodyPart_LeftArm",
            "TWLK_BodyPart_RightArm", "TWLK_BodyPart_LeftLeg", "TWLK_BodyPart_RightLeg", "TWLK_BodyPart_Torso"
        };

        private static IEnumerable<MaskLayer> ExtensionMasks(Pawn pawn, bool ordinary)
        {
            foreach (var def in TWLK_HealthExtensions.ModulesFor(pawn))
            {
                if (def.ordinaryPortraitMask != ordinary || string.IsNullOrEmpty(def.maskPath)) continue;
                var mask = TWLK_HealthExtensions.MaskFor(def);
                if (mask == null) continue;
                CacheMaskAlpha(mask);
                yield return new MaskLayer(def.LabelCap, def.part.defName, mask, def.occurrence);
            }
        }

        internal static void ForgetExtensionMask(Texture2D mask)
        { MaskAlphaCache.Remove(mask);MaskSizeCache.Remove(mask); perfDiagramLayers = null; }

        private static HoverDetailRequest DrawOrdinaryBodyDiagram(Rect rect, Pawn pawn)
        {
            DrawPortraitBackdrop(rect);
            RenderTexture portrait = PortraitsCache.Get(pawn, new Vector2(256f, 512f),
                Rot4.South, cameraZoom: 1f, supersample: false, compensateForUIScale: false,
                renderHeadgear: false, renderClothes: false);
            if (portrait == null) return HoverDetailRequest.None;
            if (Event.current.type == EventType.Repaint &&
                (nativeDiagramPawn != pawn || nativeDiagramHair != pawn.story?.hairDef))
            {
                nativeDiagramCoordinates = NativePortraitCoordinates(portrait);
                if (nativeDiagramCoordinates.width < 1f || nativeDiagramCoordinates.height < 1f)
                {
                    nativeDiagramPawn = pawn;
                    nativeDiagramHair = pawn.story?.hairDef;
                }
            }
            float aspect = portrait.width * nativeDiagramCoordinates.width /
                Mathf.Max(1f, portrait.height * nativeDiagramCoordinates.height);
            float width = Mathf.Min(rect.width, rect.height * aspect);
            float height = width / Mathf.Max(0.01f, aspect);
            Rect fitted = new Rect(rect.center.x - width / 2f, rect.center.y - height / 2f, width, height);
            if (Event.current.type == EventType.Repaint)
            {
                GUI.color = pawn.Dead ? new Color(0.65f, 0.65f, 0.65f) : Color.white;
                GUI.DrawTextureWithTexCoords(fitted, portrait, nativeDiagramCoordinates, true);
                GUI.color = Color.white;
            }
            foreach (var layer in ExtensionMasks(pawn, true))
            {
                var part = FindPart(pawn, layer.PartDefName, layer.Occurrence);
                if (part == null) continue;
                var status = GetPartStatus(pawn, part);
                bool hovered = IsMouseOverMask(fitted, layer.Mask, nativeDiagramCoordinates);
                DrawPortraitMask(fitted, layer, status, hovered, nativeDiagramCoordinates);
                if (hovered)
                {
                    if (Widgets.ButtonInvisible(fitted)) OpenPartDetail(pawn, layer.LabelKey, status, part, null);
                    return new HoverDetailRequest(true, pawn, layer.LabelKey, part, status, Event.current.mousePosition);
                }
            }
            for (int i = 0; i < OrdinaryPartRegions.Length; i++)
            {
                Rect region = OrdinaryPartRegions[i];
                Rect target = new Rect(fitted.x + region.x * fitted.width,
                    fitted.y + region.y * fitted.height, region.width * fitted.width,
                    region.height * fitted.height);
                if (!Mouse.IsOver(target)) continue;
                BodyPartRecord part = FindPart(pawn, OrdinaryPartNames[i], OrdinaryPartOccurrences[i]);
                if (part == null) continue;
                PartStatus status = GetPartStatus(pawn, part);
                Widgets.DrawBoxSolid(target, new Color(0.25f, 0.78f, 0.82f, 0.12f));
                string label = TWLK_Translation.Get(OrdinaryPartLabelKeys[i]);
                if (Widgets.ButtonInvisible(target)) OpenPartDetail(pawn, label, status, part, null);
                return new HoverDetailRequest(true, pawn, label, part, status, Event.current.mousePosition);
            }
            return HoverDetailRequest.None;
        }

        private static Rect NativePortraitCoordinates(RenderTexture portrait)
        {
            RenderTexture previous = RenderTexture.active;
            Texture2D readable = null;
            try
            {
                RenderTexture.active = portrait;
                readable = new Texture2D(portrait.width, portrait.height, TextureFormat.RGBA32, false);
                readable.ReadPixels(new Rect(0f, 0f, portrait.width, portrait.height), 0, 0);
                readable.Apply();
                Color32[] pixels = readable.GetPixels32();
                int minX = portrait.width, minY = portrait.height, maxX = -1, maxY = -1;
                for (int y = 0; y < portrait.height; y++)
                    for (int x = 0; x < portrait.width; x++)
                        if (pixels[y * portrait.width + x].a > PortraitAlphaThreshold)
                        {
                            minX = Mathf.Min(minX, x); maxX = Mathf.Max(maxX, x);
                            minY = Mathf.Min(minY, y); maxY = Mathf.Max(maxY, y);
                        }
                if (maxX < minX || maxY < minY) return new Rect(0f, 0f, 1f, 1f);
                minX = Mathf.Max(0, minX - 3); minY = Mathf.Max(0, minY - 3);
                maxX = Mathf.Min(portrait.width - 1, maxX + 3);
                maxY = Mathf.Min(portrait.height - 1, maxY + 3);
                return new Rect((float)minX / portrait.width, (float)minY / portrait.height,
                    (float)(maxX - minX + 1) / portrait.width, (float)(maxY - minY + 1) / portrait.height);
            }
            catch (Exception exception)
            {
                Log.WarningOnce("[TWLK] Ordinary health portrait bounds unavailable: " + exception.Message,
                    182613054);
                return new Rect(0f, 0f, 1f, 1f);
            }
            finally
            {
                RenderTexture.active = previous;
                if (readable != null) UnityEngine.Object.Destroy(readable);
            }
        }

        private static void DrawHoverPartDetail(Rect contentRect, HoverDetailRequest hover)
        {
            if (Event.current.type != EventType.Repaint) return;
            Text.Font = GameFont.Small;
            List<Hediff> hediffs = GetVisibleHediffsOnPart(hover.Pawn, hover.Part);
            float line = TWLK_HealthWorkbenchTheme.LineHeight;

            // 宽度此前固定 280：中文长条目会被截断，短条目又留大片空白。
            // 按实际内容实测宽度，再按可用空间收口。
            string statusText = hover.Status.Missing
                ? TWLK_Translation.Get("TWLK_Health_Missing")
                : hover.Status.Current + " / " + hover.Status.Maximum;
            float contentWidth = Mathf.Max(
                TWLK_HealthWorkbenchTheme.Width(hover.Label),
                TWLK_HealthWorkbenchTheme.Width(statusText));
            for (int i = 0; i < hediffs.Count; i++)
            {
                string lineText = TWLK_Translation.DefLabel(
                    hediffs[i].def?.defName, hediffs[i].LabelCap);
                if (hediffs[i] is Hediff_AddedPart ||
                    (hediffs[i].def != null && hediffs[i].def.countsAsAddedPartOrImplant))
                {
                    lineText += "  " + FormatAddedPartValue(hediffs[i]);
                }

                contentWidth = Mathf.Max(contentWidth, TWLK_HealthWorkbenchTheme.Width(lineText));
            }

            float maxWidth = Mathf.Max(160f, contentRect.width - 16f);
            float width = Mathf.Clamp(contentWidth + 20f, 160f, Mathf.Min(420f, maxWidth));
            float fullHeight = 12f + line * 2f + hediffs.Count * line + 12f;
            // 条目过多时按可用高度收口，避免详情框超出侧栏。
            float height = Mathf.Min(
                fullHeight,
                Mathf.Max(line * 2f + 24f, contentRect.height - 8f));

            // 高度收口后不能继续把全部 Hediff 逐行画出去，否则文字会越过
            // 详情框底部。预留一行省略标记，剩余项目通过卡片 tooltip 查看。
            int maxHediffLines = Mathf.Max(
                0,
                Mathf.FloorToInt((height - 24f - line * 2f) / line));
            int displayHediffCount = Mathf.Min(hediffs.Count, maxHediffLines);
            bool truncated = displayHediffCount < hediffs.Count;
            if (truncated && displayHediffCount > 0)
            {
                displayHediffCount--;
            }
            height = 12f + line * 2f +
                (displayHediffCount + (truncated ? 1 : 0)) * line + 12f;

            Vector2 mouse = hover.MousePos;
            // 默认显示在鼠标右上方，优先避开右侧列表和底部模块栏。
            Rect box = new Rect(mouse.x + 16f, mouse.y - height - 12f, width, height);

            if (box.xMax > contentRect.xMax - 4f)
            {
                box.x = mouse.x - width - 16f;
            }
            if (box.x < contentRect.x + 4f)
            {
                box.x = contentRect.x + 4f;
            }
            if (box.y < contentRect.y + 4f)
            {
                box.y = mouse.y + 16f;
            }
            if (box.yMax > contentRect.yMax - 4f)
            {
                box.y = contentRect.yMax - height - 4f;
            }
            if (box.y < contentRect.y + 4f)
            {
                box.y = contentRect.y + 4f;
            }

            // 深色底 + 更高不透明度，确保盖住下层 UI。
            Widgets.DrawBoxSolid(box, TWLK_WorkbenchTheme.Panel);
            GUI.color = TWLK_HealthWorkbenchTheme.AccentColor;
            Widgets.DrawBox(box, 2);
            GUI.color = Color.white;

            Text.Anchor = TextAnchor.UpperLeft;
            float y = box.y + 8f;

            GUI.color = Color.white;
            TWLK_HealthWorkbenchTheme.Label(new Rect(box.x + 8f, y, box.width - 16f, line), hover.Label, GUI.color);
            y += line;

            GUI.color = GetStatusTextColor(hover.Status.Fraction, hover.Status.Missing);
            TWLK_HealthWorkbenchTheme.Label(
                new Rect(box.x + 8f, y, box.width - 16f, line),
                hover.Status.Missing
                    ? TWLK_Translation.Get("TWLK_Health_Missing")
                    : hover.Status.Current + " / " + hover.Status.Maximum, GUI.color);
            y += line;

            for (int i = 0; i < displayHediffCount; i++)
            {
                Hediff hediff = hediffs[i];
                // 与原版健康页一致：附加部件用 LabelColor（浅蓝）。
                GUI.color = hediff.LabelColor;
                string lineText = TWLK_Translation.DefLabel(
                    hediff.def?.defName, hediff.LabelCap);
                if (hediff is Hediff_AddedPart ||
                    (hediff.def != null && hediff.def.countsAsAddedPartOrImplant))
                {
                    lineText += "  " + FormatAddedPartValue(hediff);
                }
                TWLK_HealthWorkbenchTheme.Label(
                    new Rect(box.x + 8f, y, box.width - 16f, line),
                    lineText, GUI.color);
                y += line;
            }

            if (truncated)
            {
                GUI.color = new Color(0.60f, 0.73f, 0.78f, 0.82f);
                TWLK_HealthWorkbenchTheme.Label(
                    new Rect(box.x + 8f, y, box.width - 16f, line),
                    "…", GUI.color);
                y += line;
            }

            GUI.color = Color.white;
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
        }

        private struct HoverDetailRequest
        {
            public static readonly HoverDetailRequest None = new HoverDetailRequest(false, null, null, null, default(PartStatus), Vector2.zero);

            public readonly bool Active;
            public readonly Pawn Pawn;
            public readonly string Label;
            public readonly BodyPartRecord Part;
            public readonly PartStatus Status;
            public readonly Vector2 MousePos;

            public HoverDetailRequest(
                bool active,
                Pawn pawn,
                string label,
                BodyPartRecord part,
                PartStatus status,
                Vector2 mousePos)
            {
                Active = active;
                Pawn = pawn;
                Label = label;
                Part = part;
                Status = status;
                MousePos = mousePos;
            }

            // 滚动区内记录的是 view 坐标，绘制时需要换算到窗口坐标。
            public HoverDetailRequest WithMousePos(Vector2 mousePos)
            {
                return new HoverDetailRequest(Active, Pawn, Label, Part, Status, mousePos);
            }
        }

        private static List<Hediff> GetVisibleHediffsOnPart(Pawn pawn, BodyPartRecord part)
        {
            EnsureDisplayCaches(pawn);
            if (part != null && perfVisibleHediffs.TryGetValue(part, out var existing)) return existing;
            List<Hediff> result = new List<Hediff>();
            if (pawn?.health?.hediffSet?.hediffs == null || part == null)
            {
                return result;
            }

            foreach (Hediff hediff in pawn.health.hediffSet.hediffs)
            {
                if (hediff == null || hediff.Part != part || !hediff.Visible)
                {
                    continue;
                }

                if (hediff is Hediff_MissingPart || hediff.def == HediffDefOf.MissingBodyPart)
                {
                    continue;
                }

                result.Add(hediff);
            }

            if (part != null) perfVisibleHediffs[part] = result;
            return result;
        }

        private static void DrawPortraitMask(
            Rect portraitRect,
            MaskLayer layer,
            PartStatus status,
            bool hovered, Rect? coordinates = null)
        {
            Texture2D mask = layer.Mask;
            if (mask == null || Event.current.type != EventType.Repaint)
            {
                return;
            }

            // 完好部位不需要再覆盖一层整幅 1080x1920 遮罩：底层立绘和部位卡片
            // 已表达“正常”状态。只在受损、缺失或悬停时绘制，避免健康角色打开
            // 页面时产生 7 次大纹理全屏混合。
            if (!hovered && !status.Missing &&
                status.Fraction >= 1f)
            {
                return;
            }

            Color overlay = GetMaskStatusColor(status.Fraction, status.Missing);
            if (status.Missing)
            {
                overlay.a = 0.96f;
            }
            else if (status.Fraction < CriticalFractionThreshold)
            {
                overlay.a = 0.82f;
            }
            else if (status.Fraction < DamagedFractionThreshold)
            {
                overlay.a = 0.66f;
            }
            else
            {
                overlay.a = 0.42f;
            }

            if (hovered && !status.Missing)
            {
                overlay.a = 0.98f;
            }

            Rect texCoords = coordinates ?? GetPortraitTexCoords();
            if (hovered)
            {
                float pulse = 0.38f + 0.16f *
                    (Mathf.Sin(Time.realtimeSinceStartup * 5.5f) * 0.5f + 0.5f);
                GUI.color = new Color(.62f, .77f, .85f, pulse);
                GUI.DrawTextureWithTexCoords(
                    new Rect(
                        portraitRect.x - 3f,
                        portraitRect.y - 3f,
                        portraitRect.width + 6f,
                        portraitRect.height + 6f),
                    mask,
                    texCoords,
                    true);
                GUI.color = new Color(.82f, .89f, .94f, pulse * 0.72f);
                GUI.DrawTextureWithTexCoords(
                    new Rect(
                        portraitRect.x - 1f,
                        portraitRect.y - 1f,
                        portraitRect.width + 2f,
                        portraitRect.height + 2f),
                    mask,
                    texCoords,
                    true);
            }

            GUI.color = overlay;
            GUI.DrawTextureWithTexCoords(portraitRect, mask, texCoords, true);

            if (hovered)
            {
                float fillPulse = 0.42f + 0.18f *
                    (Mathf.Sin(Time.realtimeSinceStartup * 5.5f) * 0.5f + 0.5f);
                GUI.color = new Color(
                    ModuleHoverFillBoost.r,
                    ModuleHoverFillBoost.g,
                    ModuleHoverFillBoost.b,
                    fillPulse);
                GUI.DrawTextureWithTexCoords(portraitRect, mask, texCoords, true);
            }

            GUI.color = Color.white;
        }

        private struct MaskLayer
        {
            public readonly string LabelKey;
            public readonly string PartDefName;
            public readonly Texture2D Mask;
            public readonly int Occurrence;

            public MaskLayer(string labelKey, string partDefName, Texture2D mask, int occurrence)
            {
                LabelKey = labelKey;
                PartDefName = partDefName;
                Mask = mask;
                Occurrence = occurrence;
            }

            public string Label => TWLK_Translation.Get(LabelKey);
        }

        // 遮罩层是纯静态数据，此前每帧重新构造数组并做 7 次翻译查询。
        // 纹理在 EnsureTexturesLoaded 之后才可用，因此延迟构建一次。
        private static MaskLayer[] maskLayers
        {
            get => activePortraitTextures.layers;
            set => activePortraitTextures.layers = value;
        }

        // 命中检测顺序（GetMaskLayers 的下标）：
        // 动力核心是躯干内部的小面积部位，必须先于躯干判定，否则永远点不到；
        // 机体躯干面积最大且包住其他部位，放在最后作为兜底。
        private static readonly int[] MaskHitPriority = { 6, 0, 2, 3, 4, 5, 1 };

        private static MaskLayer[] GetMaskLayers()
        {
            if (maskLayers != null)
            {
                return maskLayers;
            }

            EnsureTexturesLoaded();
            // 绘制顺序：底层 -> 上层。
            maskLayers = new[]
            {
                new MaskLayer("TWLK_BodyPart_Head", "TWLK_TiantuHeadModule", headMask, 0),
                new MaskLayer("TWLK_BodyPart_Torso", "TWLK_TiantuChassis", torsoMask, 0),
                new MaskLayer("TWLK_BodyPart_LeftArm", "TWLK_TiantuArmModule", leftArmMask, 0),
                new MaskLayer("TWLK_BodyPart_RightArm", "TWLK_TiantuArmModule", rightArmMask, 1),
                new MaskLayer("TWLK_BodyPart_LeftLeg", "TWLK_TiantuLegModule", leftLegMask, 0),
                new MaskLayer("TWLK_BodyPart_RightLeg", "TWLK_TiantuLegModule", rightLegMask, 1),
                new MaskLayer("TWLK_BodyPart_PowerCore", "TWLK_TiantuPowerCore", powerCoreMask, 0)
            };
            return maskLayers;
        }

        private static bool IsMouseOverMask(Rect portraitRect, Texture2D mask, Rect? coordinates = null)
        {
            if (mask == null || !Mouse.IsOver(portraitRect))
            {
                return false;
            }

            if (!MaskAlphaCache.ContainsKey(mask))
            {
                CacheMaskAlpha(mask);
            }

            if (!MaskAlphaCache.TryGetValue(mask, out byte[] alpha) ||
                !MaskSizeCache.TryGetValue(mask, out Vector2Int size) ||
                alpha == null ||
                size.x <= 0 ||
                size.y <= 0)
            {
                return false;
            }

            Vector2 mouse = Event.current.mousePosition;
            float u = (mouse.x - portraitRect.x) / portraitRect.width;
            float v = (mouse.y - portraitRect.y) / portraitRect.height;
            if (u < 0f || u > 1f || v < 0f || v > 1f)
            {
                return false;
            }

            // 立绘按 Alpha 包围盒裁剪后绘制，命中检测必须映射到同一段纹理坐标。
            Rect coords = coordinates ?? GetPortraitTexCoords();
            float texU = coords.x + u * coords.width;
            // GUI 坐标 y 向下，纹理坐标 y 向上。
            float texV = coords.y + (1f - v) * coords.height;
            int px = Mathf.Clamp(Mathf.FloorToInt(texU * size.x), 0, size.x - 1);
            int py = Mathf.Clamp(Mathf.FloorToInt(texV * size.y), 0, size.y - 1);
            int index = py * size.x + px;
            if (index < 0 || index >= alpha.Length)
            {
                return false;
            }

            return alpha[index] > 24;
        }

        private static readonly string[] LeftColumnLabelKeys =
        {
            "TWLK_BodyPart_Head",
            "TWLK_BodyPart_LeftArm",
            "TWLK_BodyPart_LeftLeg",
            "TWLK_BodyPart_PowerCore"
        };
        private static readonly string[] LeftColumnPartDefs =
        {
            "TWLK_TiantuHeadModule",
            "TWLK_TiantuArmModule",
            "TWLK_TiantuLegModule",
            "TWLK_TiantuPowerCore"
        };
        private static readonly int[] LeftColumnOccurrences = { 0, 0, 0, 0 };
        private static readonly string[] LeftColumnModuleDefs =
        {
            "TWLK_TiantuOpticalSensor",
            "TWLK_TiantuCoolingModule",
            "TWLK_TiantuSelfCheckCore"
        };

        private static readonly string[] RightColumnLabelKeys =
        {
            "TWLK_BodyPart_Torso",
            "TWLK_BodyPart_RightArm",
            "TWLK_BodyPart_RightLeg",
            null
        };
        private static readonly string[] RightColumnPartDefs =
        {
            "TWLK_TiantuChassis",
            "TWLK_TiantuArmModule",
            "TWLK_TiantuLegModule",
            null
        };
        private static readonly int[] RightColumnOccurrences = { 0, 1, 1, 0 };
        private static readonly string[] RightColumnModuleDefs =
        {
            "TWLK_TiantuRabbitEarSensor",
            "TWLK_TiantuEnergyInputModule",
            "TWLK_TiantuPurificationModule"
        };

        private struct ModuleStatus
        {
            public string Label;
            public List<BodyPartRecord> Parts;
            public int Current, Maximum;
            public float Fraction;
            public bool Missing;
            public string Value, Detail;
            public string DisplayValue, DisplayHealth;
        }

        private struct SubPartDisplay
        {
            public readonly string Text;
            public readonly bool AnyAbnormal;

            public SubPartDisplay(string text, bool anyAbnormal)
            {
                Text = text;
                AnyAbnormal = anyAbnormal;
            }
        }

        // 卡片内的附属部位。Occurrence 为 -1 表示把同名部位合并成一项统计。
        private struct SubPartSpec
        {
            public readonly string LabelKey;
            public readonly string PartDefName;
            public readonly int Occurrence;

            public SubPartSpec(string labelKey, string partDefName, int occurrence)
            {
                LabelKey = labelKey;
                PartDefName = partDefName;
                Occurrence = occurrence;
            }
        }

        // 附属部位挂在对应主卡片下，避免颈轴、肩轴、手、足、口部、
        // 天线与尾部这些能独立损毁的部位在侧栏完全不可见。
        // 内部头部接口（1 HP、coverage 0）是 HAR 兼容占位，保持隐藏。
        private static readonly SubPartSpec[][] LeftColumnSubParts =
        {
            new[]
            {
                new SubPartSpec("TWLK_SubPart_NeckJoint", "TWLK_TiantuNeckJoint", 0),
                new SubPartSpec("TWLK_SubPart_Oral", "TWLK_TiantuCommunicationUnit", 0)
            },
            new[]
            {
                new SubPartSpec("TWLK_SubPart_Shoulder", "TWLK_TiantuShoulderJoint", 0),
                new SubPartSpec("TWLK_SubPart_Hand", "TWLK_TiantuHandModule", 0)
            },
            new[]
            {
                new SubPartSpec("TWLK_SubPart_Foot", "TWLK_TiantuFootModule", 0)
            },
            new SubPartSpec[0]
        };

        private static readonly SubPartSpec[][] RightColumnSubParts =
        {
            new[]
            {
                new SubPartSpec("TWLK_SubPart_Antenna", "TWLK_TiantuLifeDetectionCrystalCluster", -1),
                new SubPartSpec("TWLK_SubPart_Tail", "TWLK_TiantuTailBalanceUnit", 0)
            },
            new[]
            {
                new SubPartSpec("TWLK_SubPart_Shoulder", "TWLK_TiantuShoulderJoint", 1),
                new SubPartSpec("TWLK_SubPart_Hand", "TWLK_TiantuHandModule", 1)
            },
            new[]
            {
                new SubPartSpec("TWLK_SubPart_Foot", "TWLK_TiantuFootModule", 1)
            },
            new SubPartSpec[0]
        };

        private static bool IsCoveredInDiagnosticReport(Pawn pawn, BodyPartRecord part)
        {
            // Use the same boundary as the part cards. An implant on the chassis
            // must not hide a genuinely missing arm, leg or head below it.
            for (BodyPartRecord root = part; root != null; root = root.parent)
            {
                string defName = root.def?.defName;
                if (defName != null && (Array.IndexOf(LeftColumnPartDefs, defName) >= 0 ||
                    Array.IndexOf(RightColumnPartDefs, defName) >= 0))
                {
                    return root != part && IsCoveredByAddedPart(pawn, part, root);
                }
            }
            return false;
        }

        // 装假肢时原版会移除被替代的子部位并留下 Hediff_MissingPart，
        // 这类“被覆盖”的部位不应显示为缺失（原版健康页同样不列出）。
        //
        // 注意不能直接用原版 HediffSet.AncestorHasDirectlyAddedParts：
        // 天菟躯干装有 TWLK_CompositeBionicShell（Hediff_TWLK_RemovableAddedPart
        // 继承自 Hediff_AddedPart），一路上溯会把躯干以下所有部位都判成被覆盖，
        // 连真正被打掉的部位也会被隐藏。因此向上查找必须止于本卡片的主部位：
        // 手向上查到手臂即停，颈轴向上查到头部即停。
        private static bool IsCoveredByAddedPart(
            Pawn pawn,
            BodyPartRecord part,
            BodyPartRecord rootPart)
        {
            if (pawn?.health?.hediffSet == null || part == null || rootPart == null)
            {
                return false;
            }

            BodyPartRecord current = part.parent;
            while (current != null)
            {
                if (pawn.health.hediffSet.GetDirectlyAddedPartFor(current) != null)
                {
                    return true;
                }

                if (current == rootPart)
                {
                    break;
                }

                current = current.parent;
            }

            return false;
        }

        // 把一张卡片的附属部位压成一行短文本，例如「颈轴 100%  口部 100%」。
        private static string BuildSubPartText(
            Pawn pawn,
            SubPartSpec[] specs,
            BodyPartRecord rootPart,
            out bool anyAbnormal)
        {
            anyAbnormal = false;
            if (specs == null || specs.Length == 0)
            {
                return string.Empty;
            }

            EnsureDisplayCaches(pawn);
            if (rootPart != null &&
                SubPartTextCache.TryGetValue(rootPart, out SubPartDisplay cached))
            {
                anyAbnormal = cached.AnyAbnormal;
                return cached.Text;
            }

            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            foreach (SubPartSpec spec in specs)
            {
                int current = 0;
                int maximum = 0;
                bool missing;

                if (spec.Occurrence < 0)
                {
                    List<BodyPartRecord> parts = FindParts(pawn, spec.PartDefName);
                    if (parts.Count == 0)
                    {
                        continue;
                    }

                    missing = true;
                    int counted = 0;
                    foreach (BodyPartRecord part in parts)
                    {
                        if (IsCoveredByAddedPart(pawn, part, rootPart))
                        {
                            continue;
                        }

                        PartStatus st = GetPartStatus(pawn, part);
                        current += st.Current;
                        maximum += st.Maximum;
                        missing &= st.Missing;
                        counted++;
                    }

                    // 同名部位全部被义体覆盖时整项省略。
                    if (counted == 0)
                    {
                        continue;
                    }
                }
                else
                {
                    BodyPartRecord part = FindPart(pawn, spec.PartDefName, spec.Occurrence);
                    if (part == null || IsCoveredByAddedPart(pawn, part, rootPart))
                    {
                        continue;
                    }

                    PartStatus st = GetPartStatus(pawn, part);
                    current = st.Current;
                    maximum = st.Maximum;
                    missing = st.Missing;
                }

                float fraction = maximum > 0 ? (float)current / maximum : 0f;
                if (missing || fraction < 0.999f)
                {
                    anyAbnormal = true;
                }

                if (sb.Length > 0)
                {
                    sb.Append("  ");
                }

                sb.Append(TWLK_Translation.Get(spec.LabelKey));
                sb.Append(' ');
                sb.Append(missing
                    ? TWLK_Translation.Get("TWLK_Health_Missing")
                    : fraction.ToStringPercent("F0"));
            }

            string result = sb.ToString();
            if (rootPart != null)
            {
                SubPartTextCache[rootPart] = new SubPartDisplay(result, anyAbnormal);
            }

            return result;
        }

        // 两列共用同一卡片高度，卡片行才能左右对齐。
        // 以卡片数较多的那一列为准，把列内剩余空白转成更高的卡片。
        // 卡片内需要容纳的固定开销：色条本身 + 其上下留白。
        private const float CardBarReserve = 8f;

        // 一张带附属行的卡片放得下所需的最小高度。
        // Tiny 行高来自字体资源、运行时才确定，这里实测而不写死。
        private static float GetCardContentNeed(bool withSubRow)
        {
            Text.Font = GameFont.Small;
            float lineHeight = TWLK_HealthWorkbenchTheme.LineHeight;
            if (!withSubRow)
            {
                return lineHeight * 2f;
            }

            Text.Font = GameFont.Small;
            float subLineHeight = TWLK_HealthWorkbenchTheme.LineHeight;
            Text.Font = GameFont.Small;
            return lineHeight * 2f + subLineHeight + 2f;
        }

        // 两列共用的一套尺寸。压缩与内容分级都在 ResolveColumnMetrics 里算一次，
        // DrawPartColumn 不再自行压缩，这是两列卡片能左右对齐的前提。
        private struct ColumnMetrics
        {
            public float CardHeight;
            public float ModuleHeight;
            // 卡片高度放得下附属部位行。
            public bool ShowSubRow;
            // 卡片高度放得下第二行「当前 / 上限」。
            // 放不下时只画标签与百分比，避免文字溢出卡片、与下一张重叠。
            public bool ShowSecondLine;
        }

        private static ColumnMetrics ResolveColumnMetrics(
            float columnHeight,
            int maxCardCount,
            int maxModuleCount)
        {
            Text.Font = GameFont.Small;
            float lineHeight = TWLK_HealthWorkbenchTheme.LineHeight;
            float needTwoLines = GetCardContentNeed(false);
            float needWithSub = GetCardContentNeed(true);

            // 自然高度按“两行主文字 + 附属行 + 色条”计，让附属行成为常态而非例外。
            float natural = needWithSub + CardBarReserve + 2f;
            float moduleHeight = Mathf.Max(24f, lineHeight + 4f);

            ColumnMetrics metrics = new ColumnMetrics
            {
                CardHeight = natural,
                ModuleHeight = moduleHeight,
                ShowSubRow = true,
                ShowSecondLine = true
            };

            if (maxCardCount <= 0)
            {
                return metrics;
            }

            float moduleBlock = maxModuleCount > 0
                ? maxModuleCount * moduleHeight +
                    Mathf.Max(0, maxModuleCount - 1) * ModuleGap + SectionGap
                : 0f;
            float forCards = columnHeight - moduleBlock -
                Mathf.Max(0, maxCardCount - 1) * CardGap;

            if (forCards > 0f)
            {
                metrics.CardHeight = Mathf.Min(forCards / maxCardCount, natural * 1.3f);
            }

            // 卡片高度不足时按内容分级降级，而不是让文字画到卡片外面。
            // 旧实现把下限压到 20f，而两行主文字需要约 44px，
            // 结果矮屏下文字会溢出卡片并与下一张卡片重叠。
            float barAndPad = CardBarReserve + 2f;
            metrics.ShowSubRow = metrics.CardHeight >= needWithSub + barAndPad;
            metrics.ShowSecondLine = metrics.CardHeight >= needTwoLines + barAndPad;

            // 单行也放不下时给出该字号下的绝对下限，保证标签本身完整可读。
            float absoluteMin = Mathf.Max(MinCardHeight, lineHeight + barAndPad);
            metrics.CardHeight = Mathf.Max(metrics.CardHeight, absoluteMin);

            // 模块行在卡片占位之后按剩余空间收缩，下限保证单行文字不被切。
            if (maxModuleCount > 0)
            {
                float usedByCards = maxCardCount * metrics.CardHeight +
                    Mathf.Max(0, maxCardCount - 1) * CardGap;
                float forModules = columnHeight - usedByCards - SectionGap -
                    Mathf.Max(0, maxModuleCount - 1) * ModuleGap;
                if (forModules > 0f)
                {
                    metrics.ModuleHeight = Mathf.Clamp(
                        forModules / maxModuleCount,
                        MinModuleHeight,
                        moduleHeight);
                }
                else
                {
                    metrics.ModuleHeight = MinModuleHeight;
                }
            }

            return metrics;
        }

        private static void DrawPartColumn(
            Rect rect,
            Pawn pawn,
            string[] labelKeys,
            string[] partDefs,
            int[] occurrences,
            List<ModuleStatus> modules,
            ColumnMetrics metrics,
            SubPartSpec[][] subParts)
        {
            if (rect.width <= 0f || rect.height <= 0f)
            {
                return;
            }

            Text.Font = GameFont.Small;
            float cardHeight = metrics.CardHeight;
            float moduleHeight = metrics.ModuleHeight;
            int cardCount = labelKeys != null ? labelKeys.Length : 0;
            int moduleCount = modules?.Count ?? 0;

            float modulesBlock = moduleCount > 0
                ? moduleCount * moduleHeight +
                    Mathf.Max(0, moduleCount - 1) * ModuleGap
                : 0f;

            float y = rect.y;
            for (int i = 0; i < cardCount; i++)
            {
                // 右列最后一行是与左列动力核心对齐的空槽，只占位，不绘制虚假的部位卡片。
                if (labelKeys[i].NullOrEmpty() || partDefs[i].NullOrEmpty())
                {
                    y += cardHeight + CardGap;
                    continue;
                }

                DrawStatusRow(
                    new Rect(rect.x, y, rect.width, cardHeight),
                    pawn,
                    TWLK_Translation.Get(labelKeys[i]),
                    partDefs[i],
                    occurrences[i],
                    subParts != null && i < subParts.Length ? subParts[i] : null,
                    metrics);
                y += cardHeight + CardGap;
            }

            if (moduleCount == 0)
            {
                GUI.color = Color.white;
                Text.Anchor = TextAnchor.UpperLeft;
                return;
            }

            // 模块块贴住列底，两列的模块区因此对齐成同一条基线。
            float moduleTop = Mathf.Max(y + 6f, rect.yMax - modulesBlock);
            GUI.color = new Color(OutlineColor.r, OutlineColor.g, OutlineColor.b, 0.30f);
            Widgets.DrawLineHorizontal(rect.x, moduleTop - 7f, rect.width);
            GUI.color = Color.white;

            for (int i = 0; i < moduleCount; i++)
            {
                DrawModuleRow(
                    new Rect(
                        rect.x,
                        moduleTop + i * (moduleHeight + ModuleGap),
                        rect.width,
                        moduleHeight),
                    modules[i]);
            }

            GUI.color = Color.white;
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
        }

        private static TWLK_HealthModuleDef[] BodyCards(Pawn pawn, TWLK_HealthColumn column)
        {
            EnsureDisplayCaches(pawn);
            var cached = column == TWLK_HealthColumn.Left ? perfLeftBodyCards : perfRightBodyCards;
            if (cached != null) return cached;
            var result = new List<TWLK_HealthModuleDef>();
            foreach (var definition in TWLK_HealthExtensions.ModulesFor(pawn))
                if (definition.kind == TWLK_HealthCardKind.BodyPart && definition.column == column &&
                    FindPart(pawn, definition.part.defName, definition.occurrence) != null) result.Add(definition);
            var cards = result.Count == 0 ? Array.Empty<TWLK_HealthModuleDef>() : result.ToArray();
            if (column == TWLK_HealthColumn.Left) perfLeftBodyCards = cards; else perfRightBodyCards = cards;
            return cards;
        }

        private static void DrawExtensionBodyCards(Rect rect, Pawn pawn, TWLK_HealthModuleDef[] cards, ColumnMetrics metrics)
        {
            for (int i = 0; i < cards.Length; i++)
                DrawStatusRow(new Rect(rect.x, rect.y + (i + 4) * (metrics.CardHeight + CardGap), rect.width, metrics.CardHeight),
                    pawn, cards[i].LabelCap, cards[i].part.defName, cards[i].occurrence, null, metrics);
        }

        private static List<ModuleStatus> CollectModuleStatuses(Pawn pawn, string[] moduleDefs)
        {
            EnsureDisplayCaches(pawn);
            bool cacheLeft = ReferenceEquals(moduleDefs, LeftColumnModuleDefs);
            bool cacheRight = ReferenceEquals(moduleDefs, RightColumnModuleDefs);
            if (cacheLeft && leftModulesCache != null)
            {
                return leftModulesCache;
            }

            if (cacheRight && rightModulesCache != null)
            {
                return rightModulesCache;
            }

            List<ModuleStatus> result = new List<ModuleStatus>();
            if (moduleDefs == null)
            {
                return result;
            }

            foreach (string defName in moduleDefs)
            {
                List<BodyPartRecord> parts = FindParts(pawn, defName);
                if (parts.Count == 0)
                {
                    continue;
                }

                int current = 0;
                int maximum = 0;
                bool allMissing = true;
                foreach (BodyPartRecord part in parts)
                {
                    PartStatus status = GetPartStatus(pawn, part);
                    current += status.Current;
                    maximum += status.Maximum;
                    allMissing &= status.Missing;
                }

                ModuleStatus module = new ModuleStatus();
                module.Label = TWLK_Translation.DefLabel(
                    parts[0].def.defName,
                    parts[0].def.label);
                module.Parts = parts;
                module.Current = current;
                module.Maximum = maximum;
                module.Fraction = maximum > 0 ? (float)current / maximum : 1f;
                module.Missing = allMissing;
                result.Add(module);
            }

            var column = cacheLeft ? TWLK_HealthColumn.Left : TWLK_HealthColumn.Right;
            foreach (var definition in TWLK_HealthExtensions.ModulesFor(pawn).Where(d => d.kind == TWLK_HealthCardKind.Module && d.column == column))
            {
                var reading = TWLK_HealthExtensions.Read(pawn, definition);
                if (reading == null) continue;
                result.Add(new ModuleStatus { Label = definition.LabelCap, Parts = TWLK_HealthExtensions.PartsFor(pawn, definition).ToList(),
                    Fraction = reading.Fraction, Missing = reading.Missing, Value = reading.Value, Detail = reading.Detail ?? definition.description ?? string.Empty });
            }
            for (int i = 0; i < result.Count; i++)
            {
                var module = result[i];
                module.DisplayValue = module.Value ?? (module.Missing ? TWLK_Translation.Get("TWLK_Health_Missing") : module.Fraction.ToStringPercent("F0"));
                module.DisplayHealth = module.Detail ?? (module.Current + " / " + module.Maximum + " HP");
                result[i] = module;
            }
            if (cacheLeft)
            {
                leftModulesCache = result;
            }
            else if (cacheRight)
            {
                rightModulesCache = result;
            }

            return result;
        }

        private static void DrawDiagnosticCard(Rect rect, Color statusColor, bool hovered, bool compact)
        {
            if (Event.current.type != EventType.Repaint) return;
            Widgets.DrawBoxSolid(rect, hovered ? CardHoverFill : CardFill);
            TWLK_WorkbenchTheme.Border(rect, hovered ? TWLK_HealthWorkbenchTheme.AccentColor : TWLK_WorkbenchTheme.Line);
            Widgets.DrawBoxSolid(new Rect(rect.x + 1f, rect.y + 1f, 2f, rect.height - 2f), statusColor);
            if (hovered) TWLK_WorkbenchTheme.Corners(rect);
        }

        private static void DrawSystemModules(Rect rect, Pawn pawn,
            List<ModuleStatus> left, List<ModuleStatus> right)
        {
            bool previousFilter = damagedModulesOnly;
            Rect filter = new Rect(rect.x, rect.y, rect.width, 28f);
            Text.Font = GameFont.Small;
            if (TWLK_HealthWorkbenchTheme.Button(filter, TWLK_Translation.Get("TWLK_UI_DamagedOnly"), damagedModulesOnly))
                damagedModulesOnly = !damagedModulesOnly;
            if (previousFilter != damagedModulesOnly) moduleScrollPosition = Vector2.zero;
            Rect viewport = new Rect(rect.x, rect.y + 36f, rect.width, rect.height - 36f);
            int columns = viewport.width >= 500f ? 2 : 1;
            float width = (viewport.width - ScrollbarWidth - (columns - 1) * 6f) / columns;
            int visibleCount = 0;
            foreach (ModuleStatus module in left)
                if (!damagedModulesOnly || module.Missing || module.Fraction < 1f) visibleCount++;
            foreach (ModuleStatus module in right)
                if (!damagedModulesOnly || module.Missing || module.Fraction < 1f) visibleCount++;
            float rowHeight = columns == 2 ? 86f : 66f;
            Widgets.BeginScrollView(viewport, ref moduleScrollPosition,
                new Rect(0f, 0f, viewport.width - ScrollbarWidth, Mathf.Max(viewport.height, Mathf.CeilToInt(visibleCount / (float)columns) * (rowHeight + 6f))));
            int visibleIndex = 0;
            for (int i = 0; i < left.Count + right.Count; i++)
            {
                ModuleStatus module = i < left.Count ? left[i] : right[i - left.Count];
                if (damagedModulesOnly && !module.Missing && module.Fraction >= 1f) continue;
                Rect row = new Rect((visibleIndex % columns) * (width + 6f),
                    (visibleIndex / columns) * (rowHeight + 6f), width, rowHeight);
                visibleIndex++;
                if (row.yMax < moduleScrollPosition.y || row.y > moduleScrollPosition.y + viewport.height) continue;
                Color color = GetStatusTextColor(module.Fraction, module.Missing);
                DrawDiagnosticCard(row, color, Mouse.IsOver(row), false);
                TWLK_HealthWorkbenchTheme.Label(new Rect(row.x + 12f, row.y + 3f, width - 100f, 28f),
                    module.Label, Color.white);
                TWLK_HealthWorkbenchTheme.Label(new Rect(row.xMax - 84f, row.y + 3f, 72f, 28f),
                    module.Value ?? (module.Missing ? TWLK_Translation.Get("TWLK_Health_Missing") : module.Fraction.ToStringPercent("F0")),
                    color, GameFont.Small, TextAnchor.MiddleRight);
                TWLK_HealthWorkbenchTheme.Label(new Rect(row.x + 12f, row.y + 29f, width - 24f, 26f),
                    module.Detail ?? (module.Current + " / " + module.Maximum + " HP"), TWLK_HealthWorkbenchTheme.TextDimColor);
                DrawSegmentedBar(new Rect(row.x + 12f, row.yMax - 7f, width - 24f, 4f), module.Fraction, color, 12);
                if (Widgets.ButtonInvisible(row))
                {
                    System.Text.StringBuilder detail = new System.Text.StringBuilder(module.Detail ?? string.Empty);
                    foreach (BodyPartRecord part in module.Parts)
                        detail.AppendLine(BuildPartCardTooltip(pawn, GetSidedPartLabel(pawn, part),
                            GetPartStatus(pawn, part), part, null));
                    Find.WindowStack.Add(new Dialog_TWLK_DiagnosticDetail(module.Label, pawn.LabelShortCap, detail.ToString()));
                }
            }
            if (visibleCount == 0)
                TWLK_HealthWorkbenchTheme.Label(new Rect(10f, 8f, width - 20f, 30f),
                    TWLK_Translation.Get("TWLK_UI_NoAlerts"), TWLK_HealthWorkbenchTheme.TextDimColor);
            Widgets.EndScrollView();
        }

        private static void DrawModuleRow(Rect rect, ModuleStatus module)
        {
            Color color = GetStatusTextColor(module.Fraction, module.Missing);
            bool hovered = Mouse.IsOver(rect);
            DrawDiagnosticCard(rect, color, hovered, compact: true);

            // 窄屏时列宽会压到下限，此时舍弃行首色点，把这段宽度让给标签。
            // 状态颜色仍由标签与数值本身的着色表达，信息不丢失。
            const float dot = 6f;
            bool showDot = rect.width >= 128f;
            if (showDot)
            {
                Widgets.DrawBoxSolid(
                    new Rect(rect.x + 10f, rect.y + (rect.height - dot) * 0.5f, dot, dot),
                    color);
                Widgets.DrawBoxSolid(
                    new Rect(rect.x + 11f, rect.y + (rect.height - dot) * 0.5f + 1f, dot - 2f, 1f),
                    new Color(0.85f, 1f, 1f, 0.65f));
            }

            string valueText = module.Value ?? (module.Missing
                ? TWLK_Translation.Get("TWLK_Health_Missing")
                : module.Fraction.ToStringPercent("F0"));

            // 百分比必须完整可见：先按实测文本宽度给数值留位并右对齐，
            // 剩下的空间才分给标签，长标签只截断标签自身。
            Text.Font = GameFont.Small;
            GUI.color = color;
            float valueWidth = Mathf.Min(
                TWLK_HealthWorkbenchTheme.Width(valueText) + 2f,
                Mathf.Max(0f, rect.width * 0.55f));
            Text.Anchor = TextAnchor.MiddleRight;
            TWLK_HealthWorkbenchTheme.Label(
                new Rect(rect.xMax - 5f - valueWidth, rect.y, valueWidth, rect.height),
                valueText, color, GameFont.Small, TextAnchor.MiddleRight);

            float labelX = rect.x + (showDot ? 22f : 8f);
            float labelWidth = Mathf.Max(0f, rect.xMax - 9f - valueWidth - labelX);
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = Color.white;
            TWLK_HealthWorkbenchTheme.Label(
                new Rect(labelX, rect.y, labelWidth, rect.height),
                module.Label, TWLK_HealthWorkbenchTheme.TextColor);
            GUI.color = Color.white;

            // 窄列时模块名会被截断，完整名称与占比只能靠悬停获得。
            if (hovered)
            {
                TooltipHandler.TipRegion(
                    rect,
                    new TipSignal(module.Label + "\n" + valueText, rect.GetHashCode()));
            }
        }
        private static void DrawStatusRow(
            Rect rect,
            Pawn pawn,
            string label,
            string partDefName,
            int occurrence,
            SubPartSpec[] subParts,
            ColumnMetrics metrics)
        {
            BodyPartRecord part = FindPart(pawn, partDefName, occurrence);
            PartStatus status = GetPartStatus(pawn, part);
            Color color = GetStatusColor(status.Fraction, status.Missing);
            Color textColor = GetStatusTextColor(status.Fraction, status.Missing);

            Text.Font = GameFont.Small;
            float lineHeight = TWLK_HealthWorkbenchTheme.LineHeight;
            Text.Font = GameFont.Small;
            float subLineHeight = TWLK_HealthWorkbenchTheme.LineHeight;
            Text.Font = GameFont.Small;
            // 三栏布局在空间不足时会压缩卡片高度，这里尊重调用方给定的高度。
            float height = rect.height > 1f ? rect.height : lineHeight * 2f + 8f;
            rect = new Rect(rect.x, rect.y, rect.width, height);

            bool hovered = Mouse.IsOver(rect);
            if (hovered)
            {
                hoveredCardPart = part;
                bool rightColumn = partDefName == "TWLK_TiantuChassis" || occurrence > 0;
                hoveredCardAnchor = new Vector2(rightColumn ? rect.x : rect.xMax, rect.center.y);
            }
            DrawDiagnosticCard(rect, textColor, hovered, compact: false);

            string valueText = status.Missing
                ? TWLK_Translation.Get("TWLK_Health_Missing")
                : status.Fraction.ToStringPercent("F0");

            const float padLeft = 12f;
            const float barHeight = 4f;
            float textLeft = rect.x + padLeft;
            float textRight = rect.xMax - 8f;
            float barTop = rect.yMax - 4f - barHeight;

            // 附属部位行与第二行「当前 / 上限」都按调用方算好的分级开关决定，
            // 两列共用同一套开关，避免一列显示、另一列省略造成基线错位。
            string subText = string.Empty;
            bool subAbnormal = false;
            if (metrics.ShowSubRow && subParts != null && subParts.Length > 0)
            {
                string subDetail = BuildSubPartText(pawn, subParts, part, out subAbnormal);
                if (!subDetail.NullOrEmpty())
                    subText = TWLK_Translation.Get(subAbnormal
                        ? "TWLK_UI_SubpartsFault" : "TWLK_UI_SubpartsNominal");
            }

            bool hasSub = !subText.NullOrEmpty();
            float mainLines = metrics.ShowSecondLine ? lineHeight * 2f : lineHeight;
            float textBlock = mainLines + (hasSub ? subLineHeight + 2f : 0f);
            // 文字块在色条以上的区域垂直居中，不贴顶留下大片空白。
            float textTop = rect.y +
                Mathf.Max(2f, (barTop - rect.y - textBlock) * 0.5f);

            // 数值按实测宽度预留并右对齐，标签只截断自身。
            float valueWidth = Mathf.Min(
                TWLK_HealthWorkbenchTheme.Width(valueText) + 2f,
                Mathf.Max(0f, rect.width * 0.55f));
            GUI.color = textColor;
            Text.Anchor = TextAnchor.UpperRight;
            TWLK_HealthWorkbenchTheme.Label(
                new Rect(textRight - valueWidth, textTop, valueWidth, lineHeight),
                valueText, textColor, GameFont.Small, TextAnchor.UpperRight);

            float labelWidth = Mathf.Max(0f, textRight - 4f - valueWidth - textLeft);
            GUI.color = Color.white;
            Text.Anchor = TextAnchor.UpperLeft;
            TWLK_HealthWorkbenchTheme.Label(
                new Rect(textLeft, textTop, labelWidth, lineHeight),
                label, Color.white, GameFont.Small, TextAnchor.UpperLeft);

            if (metrics.ShowSecondLine)
            {
                GUI.color = new Color(0.78f, 0.82f, 0.86f);
                TWLK_HealthWorkbenchTheme.Label(
                    new Rect(textLeft, textTop + lineHeight + 1f, textRight - textLeft, lineHeight),
                    status.Missing
                        ? "0 / " + status.Maximum
                        : status.Current + " / " + status.Maximum,
                    GUI.color, GameFont.Small, TextAnchor.UpperLeft);
            }

            if (hasSub)
            {
                Text.Font = GameFont.Small;
                Text.Anchor = TextAnchor.UpperLeft;
                // 附属部位全部完好时压暗，出现异常才提亮，扫一眼就能定位问题。
                GUI.color = subAbnormal
                    ? MissingTextColor
                    : new Color(0.55f, 0.62f, 0.66f);
                float subWidth = textRight - textLeft;
                TWLK_HealthWorkbenchTheme.Label(
                    new Rect(
                        textLeft,
                        textTop + mainLines + 1f,
                        subWidth,
                        subLineHeight),
                    subText, GUI.color, GameFont.Small, TextAnchor.UpperLeft);
                Text.Font = GameFont.Small;
            }

            GUI.color = Color.white;
            Rect bar = new Rect(textLeft, barTop, textRight - textLeft, barHeight);
            DrawSegmentedBar(
                bar,
                status.Missing ? 0f : status.Fraction,
                color,
                Mathf.Clamp(Mathf.RoundToInt(bar.width / 14f), 5, 12));

            if (Widgets.ButtonInvisible(rect))
            {
                OpenPartDetail(pawn, label, status, part, subParts);
            }
            if (hovered)
            {
                TooltipHandler.TipRegion(
                    rect,
                    new TipSignal(
                        BuildPartCardTooltip(pawn, label, status, part, subParts),
                        rect.GetHashCode()));
            }
        }

        private static void OpenPartDetail(Pawn pawn, string label, PartStatus status,
            BodyPartRecord part, SubPartSpec[] subParts)
        {
            commandSelectedPart = part;
            string detail = BuildPartCardTooltip(pawn, label, status, part, subParts);
            foreach (Hediff hediff in GetVisibleHediffsOnPart(pawn, part))
                detail += "\n\n" + hediff.LabelCap + "\n" + hediff.def.description;
            Find.WindowStack.Add(new Dialog_TWLK_DiagnosticDetail(label, pawn.LabelShortCap, detail));
        }

        // 部位卡片的完整信息：名称、HP、以及该卡片下所有附属部位的逐项状态。
        private static string BuildPartCardTooltip(
            Pawn pawn,
            string label,
            PartStatus status,
            BodyPartRecord part,
            SubPartSpec[] subParts)
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            sb.Append(label);
            sb.Append('\n');
            sb.Append(status.Missing
                ? TWLK_Translation.Get("TWLK_Health_Missing")
                : status.Current + " / " + status.Maximum +
                    "  (" + status.Fraction.ToStringPercent("F0") + ")");

            if (subParts != null && subParts.Length > 0)
            {
                string subText = BuildSubPartText(pawn, subParts, part, out bool _);
                if (!subText.NullOrEmpty())
                {
                    sb.Append('\n');
                    sb.Append(subText);
                }
            }

            List<Hediff> hediffs = GetVisibleHediffsOnPart(pawn, part);
            for (int i = 0; i < hediffs.Count; i++)
            {
                sb.Append('\n');
                sb.Append(TWLK_Translation.DefLabel(
                    hediffs[i].def?.defName, hediffs[i].LabelCap));
            }

            return sb.ToString();
        }

        private static string FormatAddedPartValue(Hediff hediff)
        {
            if (hediff == null)
            {
                return string.Empty;
            }

            if (hediff.Severity > 0f && hediff.def != null && hediff.def.maxSeverity > 0f &&
                hediff.def.maxSeverity < float.MaxValue * 0.5f)
            {
                return Mathf.RoundToInt(hediff.Severity) + " / " + Mathf.RoundToInt(hediff.def.maxSeverity);
            }

            return TWLK_Translation.Get("TWLK_Health_Installed");
        }

        private static List<Hediff> GetCachedOrderedRepairTargets(Pawn pawn)
        {
            EnsureDisplayCaches(pawn);
            if (orderedRepairTargetsCache == null)
            {
                orderedRepairTargetsCache =
                    TWLK_TiantuImmunityUtility.GetOrderedRepairTargets(pawn);
            }

            return orderedRepairTargetsCache;
        }

        private sealed class MaintenanceDisplay
        {
            internal List<Hediff> Targets;
            internal string Status, Queue, Efficiency, Target, Remaining;
            internal Color Color;
            internal float Fraction;
        }
        private static MaintenanceDisplay maintenanceDisplay;

        private static MaintenanceDisplay GetMaintenanceDisplay(Pawn pawn)
        {
            if (maintenanceDisplay != null) return maintenanceDisplay;
            List<Hediff> targets = GetCachedOrderedRepairTargets(pawn);
            Hediff_TWLK_PowerCoreAutoRepair controller = null;
            foreach (Hediff hediff in pawn.health.hediffSet.hediffs)
                if (hediff is Hediff_TWLK_PowerCoreAutoRepair repair && hediff.Part == null) { controller = repair; break; }
            Hediff target = controller?.GetDisplayedRepairTarget(targets) ?? targets.FirstOrDefault();
            bool coreMissing = TWLK_PowerCoreUtility.IsPowerCoreMissing(pawn);
            bool energy = TWLK_TiantuImmunityUtility.HasEnergyNeed(pawn) && pawn.needs.food.CurLevel > 0f;
            bool online = !pawn.Dead && controller != null && !coreMissing;
            float multiplier = TWLK_TiantuImmunityUtility.GetAutoRepairSpeedMultiplier(pawn);
            float efficiency = online && energy ? TWLK_TiantuImmunityUtility.GetAutoRepairEfficiencyPercent(pawn) : 0f;
            float perDay = online && energy ? TWLK_TiantuImmunityUtility.AutoRepairSeverityPerDay * multiplier : 0f;
            string key = !online ? coreMissing ? "TWLK_RepairStatus_OfflineCoreMissingShort" : "TWLK_RepairStatus_Offline"
                : !energy ? "TWLK_RepairStatus_Paused" : multiplier <= 0f ? "TWLK_RepairStatus_PausedLowEnergy"
                : target == null ? "TWLK_RepairStatus_StandbyShort" : "TWLK_RepairStatus_Running";
            return maintenanceDisplay = new MaintenanceDisplay {
                Targets = targets, Status = TWLK_Translation.Format("TWLK_Repair_StatusLabel", TWLK_Translation.Get(key)),
                Queue = TWLK_Translation.Format("TWLK_Repair_Queue", targets.Count) + "  >",
                Color = !online ? CriticalColor : !energy || multiplier <= 0f ? DamagedColor : HealthyColor,
                Fraction = efficiency,
                Efficiency = TWLK_Translation.Format("TWLK_Repair_CurrentEfficiency", efficiency.ToStringPercent("F1"), perDay.ToString("0.#")),
                Target = target == null ? TWLK_Translation.Get("TWLK_Repair_TargetNone") : TWLK_Translation.Format("TWLK_Repair_Target",
                    TWLK_Translation.DefLabel(target.def?.defName, target.LabelCap), target.Part == null ? string.Empty : " · " + GetSidedPartLabel(pawn, target.Part)),
                Remaining = target == null ? "—" : TWLK_Translation.Format("TWLK_Repair_Remaining", GetRepairTargetRemaining(pawn, target).ToString("0.##"))
            };
        }

        private static void DrawSelfMaintenancePanel(Rect rect, Pawn pawn)
        {
            if (rect.width <= 0f || rect.height < 96f || pawn?.health?.hediffSet == null) return;
            MaintenanceDisplay data = GetMaintenanceDisplay(pawn);
            TWLK_HealthWorkbenchTheme.DrawPanel(rect);
            Rect inner = rect.ContractedBy(10f, 6f);
            TWLK_HealthWorkbenchTheme.Label(new Rect(inner.x, inner.y, inner.width * .62f, 28f), data.Status, data.Color);
            Rect queue = new Rect(inner.x + inner.width * .62f, inner.y, inner.width * .38f, 28f);
            TWLK_HealthWorkbenchTheme.Label(queue, data.Queue, TWLK_HealthWorkbenchTheme.AccentColor, GameFont.Small, TextAnchor.MiddleRight);
            TooltipHandler.TipRegion(queue, TWLK_Translation.Get("TWLK_UI_RepairQueue"));
            if (Widgets.ButtonInvisible(queue)) OpenRepairQueue(pawn, data.Targets);
            TWLK_HealthWorkbenchTheme.Label(new Rect(inner.x, inner.y + 32f, inner.width, 26f), data.Efficiency, TWLK_HealthWorkbenchTheme.TextDimColor);
            DrawSegmentedBar(new Rect(inner.x, inner.y + 61f, inner.width, 3f), data.Fraction, data.Color, 12);
            Rect target = new Rect(inner.x, inner.y + 68f, inner.width * .66f, 26f);
            TWLK_HealthWorkbenchTheme.Label(target, data.Target, Color.white);
            TooltipHandler.TipRegion(target, data.Target);
            TWLK_HealthWorkbenchTheme.Label(new Rect(target.xMax, target.y, inner.width * .34f, 26f), data.Remaining,
                TWLK_HealthWorkbenchTheme.TextDimColor, GameFont.Small, TextAnchor.MiddleRight);
        }

        private static float GetRepairTargetRemaining(Pawn pawn, Hediff target)
        {
            return Mathf.Max(0f, target?.Severity ?? 0f);
        }

        private static BodyPartRecord FindPart(Pawn pawn, string defName, int occurrence)
        {
            List<BodyPartRecord> parts = FindParts(pawn, defName);
            return occurrence >= 0 && occurrence < parts.Count ? parts[occurrence] : null;
        }

        // 身体树是 Def 层的静态结构，同名部位列表在运行期不会变化。
        // 此前每次调用都做 LINQ Where+ToList，而单帧调用量在几十次量级
        // （每张卡片、每个遮罩层、每个附属部位、每个模块、每次侧别判定各一次）。
        private static List<BodyPartRecord> FindParts(Pawn pawn, string defName)
        {
            BodyDef body = pawn?.RaceProps?.body;
            if (body?.AllParts == null || defName.NullOrEmpty())
            {
                return EmptyPartList;
            }

            if (!PartsByBodyDef.TryGetValue(body, out Dictionary<string, List<BodyPartRecord>> byDefName))
            {
                byDefName = new Dictionary<string, List<BodyPartRecord>>();
                PartsByBodyDef[body] = byDefName;
            }

            if (byDefName.TryGetValue(defName, out List<BodyPartRecord> cached))
            {
                return cached;
            }

            List<BodyPartRecord> parts = new List<BodyPartRecord>();
            List<BodyPartRecord> all = body.AllParts;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i]?.def?.defName == defName)
                {
                    parts.Add(all[i]);
                }
            }

            byDefName[defName] = parts;
            return parts;
        }

        private static PartStatus GetPartStatus(Pawn pawn, BodyPartRecord part)
        {
            if (part == null || pawn?.health?.hediffSet == null)
            {
                return new PartStatus(0, 0, true);
            }

            EnsureDisplayCaches(pawn);
            if (PartStatusCache.TryGetValue(part, out PartStatus cached))
            {
                return cached;
            }

            int maximum = Mathf.RoundToInt(part.def.GetMaxHealth(pawn));
            bool missing = IsPartOrAncestorMissing(pawn, part);
            int current = missing ? 0 : Mathf.RoundToInt(pawn.health.hediffSet.GetPartHealth(part));
            if (!missing && pawn.health.hediffSet.GetDirectlyAddedPartFor(part) != null)
            {
                // 只忽略被义体接管后的残留 MissingPart，仍按原版规则扣除真实损伤。
                // 不移除/暂改 hediff，避免显示查询改变健康状态或缓存。
                current = GetInstalledPartHealth(pawn, part);
            }
            PartStatus result = new PartStatus(current, maximum, missing);
            PartStatusCache[part] = result;
            return result;
        }

        private static int GetInstalledPartHealth(Pawn pawn, BodyPartRecord part)
        {
            float health = part.def.GetMaxHealth(pawn);
            List<Hediff> hediffs = pawn.health.hediffSet.hediffs;
            for (int i = 0; i < hediffs.Count; i++)
            {
                if (hediffs[i].Part == part && hediffs[i] is Hediff_Injury injury)
                {
                    health = injury.destroysBodyParts
                        ? health - injury.Severity
                        : Mathf.Max(health - injury.Severity, 1f);
                }
            }
            health = Mathf.Max(health, 0f);
            if (!part.def.destroyableByDamage) health = Mathf.Max(health, 1f);
            return Mathf.RoundToInt(health);
        }

        // 缺失判定此前对每一级祖先都跑一遍 hediffs.Any(lambda)：
        // 复杂度 O(祖先深度 × hediff 数)，且每一级都要分配一个闭包。
        // 缺失集合在同一帧内不会变化，按「角色 + 帧号」缓存一次全量扫描结果。
        private static void EnsureMissingPartsCache(Pawn pawn)
        {
            EnsureDisplayCaches(pawn);
            if (missingPartsCachePawn == pawn)
            {
                return;
            }

            missingPartsCachePawn = pawn;
            MissingPartsCache.Clear();

            List<Hediff> hediffs = pawn?.health?.hediffSet?.hediffs;
            if (hediffs == null)
            {
                return;
            }

            for (int i = 0; i < hediffs.Count; i++)
            {
                Hediff hediff = hediffs[i];
                if (hediff?.Part == null)
                {
                    continue;
                }

                if (hediff is Hediff_MissingPart || hediff.def == HediffDefOf.MissingBodyPart)
                {
                    // 与 IsPartOrAncestorMissing 同口径：义体在位的部位不算缺失，
                    // 避免祖先链把被机械臂接管的胳膊带回缺失集合。
                    if (pawn.health.hediffSet.GetDirectlyAddedPartFor(hediff.Part) != null)
                    {
                        continue;
                    }

                    MissingPartsCache.Add(hediff.Part);
                }
            }
        }

        private static bool IsPartOrAncestorMissing(Pawn pawn, BodyPartRecord part)
        {
            if (pawn?.health?.hediffSet == null || part == null)
            {
                return true;
            }

            // 义体在位的部位不视为缺失：装机械臂后原装胳膊由义体接管，
            // 部分安装流程会在该部位残留 Hediff_MissingPart，
            // 若不豁免会把已替换的胳膊误报成"丢失"（原版健康页同样按义体渲染）。
            if (pawn.health.hediffSet.GetDirectlyAddedPartFor(part) != null)
            {
                return false;
            }

            EnsureMissingPartsCache(pawn);
            BodyPartRecord current = part;
            while (current != null)
            {
                if (MissingPartsCache.Contains(current))
                {
                    return true;
                }

                current = current.parent;
            }

            return pawn.health.hediffSet.PartIsMissing(part);
        }

        // 文字与色标专用：缺失/归零时返回可读亮色，其余与 GetStatusColor 一致。
        private static Color GetStatusTextColor(float fraction, bool missing)
        {
            if (missing || fraction <= 0f)
            {
                return MissingTextColor;
            }

            return GetStatusColor(fraction, false);
        }

        // 左右肢体共用同一个 BodyPartDef，DefLabel 按 defName 取翻译时会丢掉侧别。
        // 这里按部位在同名列表中的出现顺序补回“左侧/右侧”前缀（0 = 左，1 = 右）。
        private static string GetSidedPartLabel(Pawn pawn, BodyPartRecord part)
        {
            if (part?.def == null)
            {
                return string.Empty;
            }

            string label = TWLK_Translation.DefLabel(part.def.defName, part.LabelCap);
            List<BodyPartRecord> sameDef = FindParts(pawn, part.def.defName);
            if (sameDef.Count != 2)
            {
                return label;
            }

            int index = sameDef.IndexOf(part);
            if (index < 0)
            {
                return label;
            }

            return TWLK_Translation.Format(
                index == 0 ? "TWLK_BodyPart_SidedLeft" : "TWLK_BodyPart_SidedRight",
                label);
        }

        private static Color GetStatusColor(float fraction, bool missing)
        {
            if (missing || fraction <= 0f)
            {
                return MissingColor;
            }
            if (fraction < CriticalFractionThreshold)
            {
                return CriticalColor;
            }
            if (fraction < DamagedFractionThreshold)
            {
                return DamagedColor;
            }
            return HealthyColor;
        }

        private static Color GetMaskStatusColor(float fraction, bool missing)
        {
            if (missing || fraction <= 0f)
            {
                return new Color(0.48f, 0.06f, 0.06f);
            }
            if (fraction < CriticalFractionThreshold)
            {
                return CriticalColor;
            }
            if (fraction < DamagedFractionThreshold)
            {
                return DamagedColor;
            }
            return TWLK_HealthWorkbenchTheme.AccentColor;
        }

        private static Color GetPortraitStatusColor(float fraction, bool dead)
        {
            Color healthy = new Color(0.48f, 0.90f, 1.00f, 0.92f);
            Color damaged = new Color(1.00f, 0.76f, 0.20f, 0.92f);
            Color critical = new Color(1.00f, 0.28f, 0.18f, 0.92f);
            Color offline = new Color(0.82f, 0.16f, 0.12f, 0.92f);

            if (dead || fraction <= 0f)
            {
                return offline;
            }
            if (fraction < CriticalFractionThreshold)
            {
                return Color.Lerp(
                    offline,
                    critical,
                    Mathf.InverseLerp(0f, CriticalFractionThreshold, fraction));
            }
            if (fraction < DamagedFractionThreshold)
            {
                return Color.Lerp(
                    critical,
                    damaged,
                    Mathf.InverseLerp(
                        CriticalFractionThreshold,
                        DamagedFractionThreshold,
                        fraction));
            }
            return Color.Lerp(
                damaged,
                healthy,
                Mathf.InverseLerp(DamagedFractionThreshold, 1f, fraction));
        }

        // 只缩小原设计的显示比例；内部布局和全部绘制细节仍使用原1000×940画布。
        private const float SidebarDisplayScale = 0.6f;
        private static bool scaledSidebarDrawActive;

        private static void DrawScaledSidebar(Rect rect, Pawn pawn)
        {
            if (!expanded)
            {
                DrawSidebar(rect, pawn);
                return;
            }

            float scale = Mathf.Min(SidebarDisplayScale,
                Mathf.Min(rect.width / ExpandedSidebarWidth, rect.height / ExpandedTabHeight));
            if (scale <= 0f) return;
            Matrix4x4 originalMatrix = GUI.matrix;
            bool previousScaledDraw = scaledSidebarDrawActive;
            GUI.BeginGroup(rect);
            try
            {
                // 引擎随GUI矩阵同步换算鼠标坐标；不要再手工缩放Event，避免命中偏移。
                GUIUtility.ScaleAroundPivot(new Vector2(scale, scale), Vector2.zero);
                scaledSidebarDrawActive = true;
                DrawSidebar(new Rect(0f, 0f, ExpandedSidebarWidth, ExpandedTabHeight), pawn);
            }
            finally
            {
                scaledSidebarDrawActive = previousScaledDraw;
                GUI.matrix = originalMatrix;
                GUI.EndGroup();
            }
        }

        // Waylith的GUI局部坐标与实际绘图使用不同的组偏移顺序。
        // 只在本侧栏绘制期间修正全局屏幕查询，避免窗口遮挡判断误拒合法点击。
        // 原Unity后端不安装此补丁；不改变Event、窗口输入护栏或原绘图方法。
        [HarmonyPatch(typeof(UI), nameof(UI.GUIToScreenPoint))]
        private static class ScaledScreenPointPatch
        {
            private static bool Prepare()
            {
                return AccessTools.TypeByName("RimWorldWaylith.Imgui.ImGuiGuiBackend") != null;
            }

            private static bool Prefix(Vector2 guiPoint, ref Vector2 __result)
            {
                if (!scaledSidebarDrawActive) return true;
                Matrix4x4 matrix = GUI.matrix;
                Vector2 origin = GUIUtility.GUIToScreenPoint(Vector2.zero)
                    - new Vector2(matrix.m03, matrix.m13);
                __result = (Vector2)matrix.MultiplyPoint3x4(origin + guiPoint) / Prefs.UIScale;
                return false;
            }
        }


        private struct PartStatus
        {
            public readonly int Current;
            public readonly int Maximum;
            public readonly bool Missing;

            public float Fraction => Maximum > 0 ? (float)Current / Maximum : 0f;

            public PartStatus(int current, int maximum, bool missing)
            {
                Current = current;
                Maximum = maximum;
                Missing = missing;
            }
        }
    }

    [HarmonyPatch(typeof(HealthCardUtility), nameof(HealthCardUtility.DrawPawnHealthCard))]
    public static class TWLK_TiantuHealthCardWidthPatch
    {
        // 本包把 Health Tab 右侧撑出天菟侧栏后，原版健康卡必须限制在
        // "侧栏之前的宽度"（state.Original.x＝其他 mod 各自调整后的最终宽度），
        // 否则卡片会铺满整个 Tab、盖住侧栏。
        //
        // 同时原版 FillTab 把整个 size 直接传给卡片，Compact Hediffs 这类 mod 的
        // 等比缩放（GetAlteredMult＝自身基准 / size 实值）读的也是 size 字段。
        // 若让它们读到撑宽后的值（如 630→1530），左侧指标卡会被压到约 40% 宽。
        // 因此卡片绘制期间把 size.x 临时换回 Original.x，绘制结束（含异常路径）恢复：
        // 任何按 Tab 宽度做等比缩放的 mod 都会算回 1.0，布局回到它们自己的设计。
        // 非天菟（本包未写尺寸）时本补丁不做任何事。
        private static Vector2? savedSize;
        private static ITab_Pawn_Health savedTab;

        // Nice Health Tab 在自己的 Prefix 内绘制并返回 false。必须先限宽，
        // 否则本前缀可能被跳过，或对方已经按扩展后的整页宽度绘制完毕。
        [HarmonyPriority(Priority.First)]
        [HarmonyBefore("Andromeda.NiceHealthTab")]
        public static void Prefix(ref Rect outRect, Pawn pawn)
        {
            // 只在本包的 FillTab 绘制窗口内介入；其他调用点完全不动。
            if (!TWLK_TiantuHealthVisualization.TabDrawActive ||
                !TWLK_TiantuUtility.IsTiantuPawn(pawn) ||
                TWLK_TiantuHealthVisualization.SizeField == null)
            {
                return;
            }
            ITab_Pawn_Health tab = TWLK_TiantuHealthVisualization.ActiveTab;
            if (tab == null ||
                !TWLK_TiantuHealthVisualization.TabSizes.TryGetValue(tab, out var state))
            {
                return;
            }
            Vector2 current =
                (Vector2)TWLK_TiantuHealthVisualization.SizeField.GetValue(tab);
            // 当前 size 不是本包写入的值（他人正在接管）时不介入。
            if (!TWLK_TiantuHealthVisualization.Approximately(current, state.Assigned))
            {
                return;
            }
            float contentWidth = Mathf.Max(1f, state.Original.x);
            if (outRect.width <= contentWidth)
            {
                return;
            }
            outRect.width = contentWidth;
            savedSize = current;
            savedTab = tab;
            TWLK_TiantuHealthVisualization.SizeField.SetValue(
                tab, new Vector2(contentWidth, current.y));
        }

        // Finalizer 恒定运行：正常与异常路径都恢复 size，并把异常原样抛回。
        public static Exception Finalizer(Exception __exception)
        {
            if (savedSize.HasValue && savedTab != null &&
                TWLK_TiantuHealthVisualization.SizeField != null)
            {
                TWLK_TiantuHealthVisualization.SizeField.SetValue(savedTab, savedSize.Value);
            }
            savedSize = null;
            savedTab = null;
            return __exception;
        }
    }

    [HarmonyPatch(typeof(InspectTabBase), "UpdateSize")]
    public static class TWLK_TiantuHealthTabSizePatch
    {
        [HarmonyPriority(Priority.Last)]
        [HarmonyAfter("Andromeda.NiceHealthTab")]
        public static void Postfix(InspectTabBase __instance)
        {
            if (__instance is ITab_Pawn_Health tab)
                TWLK_TiantuHealthVisualization.ApplyTabSize(tab);
        }
    }

    [HarmonyPatch(typeof(InspectTabBase), nameof(InspectTabBase.OnOpen))]
    public static class TWLK_TiantuHealthTabOpenPatch
    {
        public static void Prefix(InspectTabBase __instance)
        {
            if (__instance is ITab_Pawn_Health)
            {
                TWLK_TiantuHealthVisualization.ResetExpanded();
            }
        }
    }
}
