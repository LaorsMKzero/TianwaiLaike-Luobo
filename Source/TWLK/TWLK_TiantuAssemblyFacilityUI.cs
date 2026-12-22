using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Ui = TWLK.TWLK_AssemblyWorkbenchTheme;

namespace TWLK
{
    public partial class Building_TWLK_TiantuAssemblyFacility
    {
        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (var g in base.GetGizmos()) yield return g;
            yield return new Command_Action { defaultLabel = "TWLK_ProcessOpen".Translate(),
                icon = ContentFinder<Texture2D>.Get("Things/Building/TiantuAssemblyFacility/Icon"),
                action = () => Find.WindowStack.Add(new Dialog_TWLK_AssemblyFacility(this)) };
        }
    }
    public sealed class ITab_TWLK_AssemblyFacility : ITab
    {
        private readonly TWLK_WorkbenchHex background = new TWLK_WorkbenchHex();
        public ITab_TWLK_AssemblyFacility() { size = new Vector2(380, 230); labelKey = "TWLK_ProcessTab"; }
        protected override void FillTab()
        {
            var facility = SelThing as Building_TWLK_TiantuAssemblyFacility; if (facility == null) return;
            background.Draw(new Rect(0, 0, size.x, size.y));
            Ui.DrawHeader(new Rect(18, 18, 344, 42), facility.LabelCap, string.Empty);
            Ui.Label(new Rect(18, 72, 344, 32), TWLK_AssemblyUI.State(facility.Assembly), Ui.AccentColor);
            Ui.Label(new Rect(18, 108, 344, 28), (facility.Assembly.PowerOn ? "TWLK_ProcessPowered" : "TWLK_ProcessNoPower").Translate(), Ui.TextDimColor);
            if (Ui.Button(new Rect(18, 164, 344, 44), "TWLK_ProcessOpen".Translate(), false))
                Find.WindowStack.Add(new Dialog_TWLK_AssemblyFacility(facility));
        }
    }
    internal static class TWLK_AssemblyUI
    {
        public static string State(Comp_TWLK_TiantuAssemblyFacility c) =>
            (c.IsRebindProject && c.Stage == TiantuAssemblyStage.Running ? "TWLK_ProcessRebindRunning" : "TWLK_ProcessState" + c.Stage).Translate();
    }
    public sealed class Dialog_TWLK_AssemblyFacility : Window
    {
        public readonly Building_TWLK_TiantuAssemblyFacility Facility;
        private Comp_TWLK_TiantuAssemblyFacility Process => Facility.Assembly;
        private Vector2 detailsScroll;
        public override Vector2 InitialSize => new Vector2(Mathf.Min(1240, UI.screenWidth - 20), Mathf.Min(880, UI.screenHeight - 20));
        public Dialog_TWLK_AssemblyFacility(Building_TWLK_TiantuAssemblyFacility facility)
        { Facility = facility; doCloseX = true; absorbInputAroundWindow = true; closeOnClickedOutside = false; }
        public override void DoWindowContents(Rect r)
        {
            if (Facility.Destroyed || !Facility.Spawned) { Close(); return; }
            var c = Process; bool locked = c.IsActive || c.Stage == TiantuAssemblyStage.Completed;
            background.Draw(r);
            Rect content = r.ContractedBy(10);
            Ui.DrawHeader(new Rect(content.x, content.y, content.width, 44), string.Empty, string.Empty);
            Ui.Label(new Rect(content.x + 12, content.y, content.width - 180, 40), Facility.LabelCap, Color.white, GameFont.Medium);
            Ui.Label(new Rect(content.xMax - 150, content.y, 140, 40), (c.PowerOn ? "TWLK_ProcessPowered" : "TWLK_ProcessNoPower").Translate(), c.PowerOn ? Ui.AccentColor : Ui.WarningColor, GameFont.Small, TextAnchor.MiddleRight);
            Rect tabs = new Rect(content.x, content.y + 60, content.width, 44);
            Rect materialRoute = Ui.TabRect(tabs, 0, 3);
            if (Ui.Button(materialRoute, "TWLK_ProcessMaterial".Translate(),
                c.RouteSelected && c.Route == TiantuAssemblyRoute.Material && !c.IsRebindProject,
                c.Stage == TiantuAssemblyStage.Idle))
            {
                if (c.IsRebindProject) c.SetRebindRequested(false);
                else c.SelectRoute(TiantuAssemblyRoute.Material);
            }
            Rect rebindRoute = Ui.TabRect(tabs, 1, 3);
            if (Ui.Button(rebindRoute, "TWLK_ProcessRebind".Translate(), c.Route == TiantuAssemblyRoute.Material && c.IsRebindProject, c.Stage == TiantuAssemblyStage.Idle))
            {
                if (!c.RouteSelected || c.Route != TiantuAssemblyRoute.Material) c.SelectRoute(TiantuAssemblyRoute.Material);
                c.SetRebindRequested(!c.IsRebindProject);
            }
            Rect humanRoute = Ui.TabRect(tabs, 2, 3);
            RouteCard(humanRoute, TiantuAssemblyRoute.Human, c.Stage != TiantuAssemblyStage.Idle);
            Ui.Paragraph(new Rect(humanRoute.x, tabs.yMax + 5, humanRoute.width, 48),
                "<b>" + "TWLK_ProcessHumanFatalWarning".Translate() + "</b>",
                new Color(1f, .2f, .2f));
            float leftWidth = Mathf.Min(470, content.width * .43f);
            Rect details = new Rect(content.x, content.y + 164, leftWidth, content.height - 234);
            Ui.DrawPanel(details);
            Rect detailView = new Rect(0, 0, details.width - 40, detailsHeight);
            Widgets.BeginScrollView(details.ContractedBy(12), ref detailsScroll, detailView);
            float x = 0, y = 0, w = detailView.width;
            Ui.DrawHeader(new Rect(x, y, w, 36), "TWLK_ProcessConfiguration".Translate(), string.Empty); y += 42;
            Ui.Label(new Rect(x, y, w, 28), c.RouteSelected ? "TWLK_ProcessWork".Translate().ToString() : "TWLK_ProcessChooseRoute".Translate().ToString(), Ui.TextDimColor);
            y += 40;
            if (c.RouteSelected && c.Route == TiantuAssemblyRoute.Material)
            {
                if (!c.IsRebindProject)
                {
                    bool chooseCore = c.Stage == TiantuAssemblyStage.Idle;
                    if (Ui.Button(new Rect(x, y, (w - 8) / 2, 36), "TWLK_ProcessCompleteCore".Translate(), c.SelectedCoreDef == "TWLK_TiantuPersonalityMatrix", chooseCore)) c.SetCoreChoice(false);
                    if (Ui.Button(new Rect(x + (w + 8) / 2, y, (w - 8) / 2, 36), "TWLK_ProcessMassCore".Translate(), c.SelectedCoreDef == "TWLK_TiantuDataMatrixCore", chooseCore)) c.SetCoreChoice(true);
                    y += 46;
                    if (Ui.Button(new Rect(x, y, w, 36), "TWLK_ProcessBind".Translate(), c.IsBindingProject, !locked)) c.SetBindingRequested(!c.IsBindingProject);
                    y += 46;
                }
            }
            if (c.RouteSelected && c.IsRebindProject)
            {
                string name = c.Output?.LabelShortCap ?? c.SelectedRebindPawn?.LabelShortCap ?? "TWLK_ProcessNoRebindPawn".Translate().ToString();
                Ui.Label(new Rect(x, y, w, 32), "TWLK_ProcessRebindPawn".Translate(name), Ui.TextDimColor); y += 38;
                if (Ui.Button(new Rect(x, y, (w - 8) / 2, 36), "TWLK_ProcessChooseRebindPawn".Translate(), false, !locked && c.IsCollecting && c.Output == null)) PickRebindPawn();
                if (Ui.Button(new Rect(x + (w + 8) / 2, y, (w - 8) / 2, 36), "TWLK_ProcessEjectRebindPawn".Translate(), false, !locked && c.Output != null)) c.EjectRebindPawnForUi();
                y += 46;
            }
            if (c.RouteSelected && (c.Route == TiantuAssemblyRoute.Human || c.IsBindingProject))
            {
                bool host = c.IsBindingProject;
                string name = c.Donor?.LabelShortCap ?? c.SelectedDonor?.LabelShortCap ?? (host ? "TWLK_ProcessNoHost" : "TWLK_ProcessNoDonor").Translate();
                Ui.Label(new Rect(x, y, w, 32), (host ? "TWLK_ProcessHost" : "TWLK_ProcessDonor").Translate(name), Ui.TextDimColor); y += 38;
                if (Ui.Button(new Rect(x, y, (w - 8) / 2, 36), (host ? "TWLK_ProcessChooseHost" : "TWLK_ProcessChooseDonor").Translate(), false, !locked && c.IsCollecting && c.Donor == null)) PickDonor();
                if (Ui.Button(new Rect(x + (w + 8) / 2, y, (w - 8) / 2, 36), (host ? "TWLK_ProcessEjectHost" : "TWLK_ProcessEject").Translate(), false, !locked && c.Donor != null)) c.EjectDonor();
                y += 46;
            }
            if (!c.IsRebindProject)
            { Ui.DrawHeader(new Rect(x, y, w, 28), "TWLK_ProcessIngredients".Translate(), string.Empty); y += 34; }
            foreach (var req in c.Requirements)
            {
                bool core = req.MatrixCore; int stored = core && string.IsNullOrEmpty(c.SelectedCoreDef) ? c.Stored(DefDatabase<ThingDef>.GetNamed("TWLK_TiantuPersonalityMatrix")) + c.Stored(DefDatabase<ThingDef>.GetNamed("TWLK_TiantuDataMatrixCore")) : c.Stored(req.Def);
                bool paid = c.IsActive || c.Stage == TiantuAssemblyStage.Completed;
                Widgets.ThingIcon(new Rect(x, y, 28, 28), req.Def);
                float countWidth = Mathf.Min(132f, w * .36f);
                Ui.Label(new Rect(x + 36, y, w - 44 - countWidth, 30), core && string.IsNullOrEmpty(c.SelectedCoreDef) ? "TWLK_ProcessMatrixEither".Translate().ToString() : req.Def.LabelCap.ToString(), Color.white);
                Ui.Label(new Rect(x + w - countWidth, y, countWidth, 30), paid ? "TWLK_ProcessPaid".Translate().ToString() : stored + " / " + req.Count, paid || stored >= req.Count ? Ui.AccentColor : Ui.TextDimColor, GameFont.Small, TextAnchor.MiddleRight);
                y += 40;
            }
            y += 12; bool custom = c.UseCustomAppearance;
            if (!c.IsRebindProject && Ui.Button(new Rect(x, y, w, 34), "TWLK_ProcessCustomize".Translate(), custom, !locked))
            {
                custom = !custom;
                c.UseCustomAppearance = custom;
            }
            y += 38;
            if (custom && !c.IsRebindProject && Ui.Button(new Rect(x, y, w, 34), "TWLK_ProcessAppearance".Translate(), false, !locked)) Find.WindowStack.Add(new Dialog_TWLK_AssemblyAppearance(c));
            detailsHeight = y + (custom && !c.IsRebindProject ? 44f : 4f);
            Widgets.EndScrollView();
            Rect preview = new Rect(details.xMax + 12, details.y, content.xMax - details.xMax - 12, details.height);
            DrawPreview(preview, c);
            float bottom = content.yMax - 44;
            if (c.IsActive)
            {
                string pauseKey = c.IsRebindProject
                    ? (c.Stage == TiantuAssemblyStage.Paused ? "TWLK_ProcessRebindResume" : "TWLK_ProcessRebindPause")
                    : (c.Stage == TiantuAssemblyStage.Paused ? "TWLK_ProcessResume" : "TWLK_ProcessPause");
                if (c.Route == TiantuAssemblyRoute.Material && Ui.Button(new Rect(content.x, bottom, 172, 38), pauseKey.Translate(), false)) c.TogglePause();
                if (c.IsBindingProject && !c.BindingCommitted && c.Donor == null)
                    Ui.Label(new Rect(content.x + 190, bottom, content.width - 400, 38), "TWLK_ProcessHostMissing".Translate(), Ui.WarningColor);
                if (Ui.Button(new Rect(content.xMax - 186, bottom, 186, 38), "TWLK_ProcessAbort".Translate(), false)) ConfirmAbort();
            }
            else if (c.Stage != TiantuAssemblyStage.Completed)
            {
                if (c.Stage == TiantuAssemblyStage.Idle)
                { if (Ui.DrawActionButton(new Rect(content.xMax - 186, bottom, 186, 38), (c.IsRebindProject ? "TWLK_ProcessRebindPrepare" : "TWLK_ProcessPrepare").Translate(), c.RouteSelected && (c.IsRebindProject || c.AppearancePlanValid))) c.Configure(c.Route, c.UseCustomAppearance); }
                else
                {
                    string reason = c.StartBlockedReason();
                    if (Ui.DrawActionButton(new Rect(content.xMax - 186, bottom, 186, 38), "TWLK_ProcessStart".Translate(), reason == null))
                        RequestStart();
                    if (reason != null) Ui.Label(new Rect(content.x + 190, bottom, content.width - 400, 38), reason, Ui.TextDimColor);
                    if (Ui.Button(new Rect(content.x, bottom, 172, 38), "CancelButton".Translate(), false)) c.ForceAbort();
                }
            }
        }
        private void RouteCard(Rect r, TiantuAssemblyRoute route, bool locked)
        {
            var c = Process;
            if (Ui.Button(r, (route == TiantuAssemblyRoute.Material ? "TWLK_ProcessMaterial" : "TWLK_ProcessHuman").Translate(),
                c.RouteSelected && c.Route == route && !(route == TiantuAssemblyRoute.Material && c.IsRebindProject), !locked)) c.SelectRoute(route);
        }
        private void PickDonor()
        {
            var options = Facility.Map.mapPawns.FreeColonistsSpawned.Where(Process.CanSelectDonor).OrderBy(p => p.LabelShortCap).Select(p =>
                new FloatMenuOption(p.LabelShortCap + (p.Downed ? "TWLK_ProcessDowned".Translate() : ""), () =>
                { if (!Process.OrderDonorEntry(p)) Messages.Message((Process.IsBindingProject ? "TWLK_ProcessHostUnavailable" : "TWLK_ProcessDonorUnavailable").Translate(), MessageTypeDefOf.RejectInput, false); })).ToList();
            if (options.Count == 0) options.Add(new FloatMenuOption((Process.IsBindingProject ? "TWLK_ProcessHostUnavailable" : "TWLK_ProcessNoEligibleDonor").Translate(), null));
            Find.WindowStack.Add(new FloatMenu(options));
        }
        private void PickRebindPawn()
        {
            var options = Facility.Map.mapPawns.AllPawnsSpawned.Where(Process.CanSelectRebindPawn).OrderBy(p => p.LabelShortCap).Select(p =>
                new FloatMenuOption(p.LabelShortCap + (p.Downed ? "TWLK_ProcessDowned".Translate() : ""), () =>
                { if (!Process.OrderRebindEntry(p)) Messages.Message("TWLK_ProcessRebindPawnUnavailable".Translate(), MessageTypeDefOf.RejectInput, false); })).ToList();
            if (options.Count == 0) options.Add(new FloatMenuOption("TWLK_ProcessNoEligibleRebindPawn".Translate(), null));
            Find.WindowStack.Add(new FloatMenu(options));
        }
        private void ConfirmAbort()
        {
            string key = Process.IsRebindProject ? "TWLK_ProcessAbortRebindWarning" :
                Process.Route == TiantuAssemblyRoute.Human ? "TWLK_ProcessAbortHumanWarning" : "TWLK_ProcessAbortMaterialWarning";
            Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(key.Translate(), () => Process.ForceAbort(), destructive: true));
        }
        private void DrawPreview(Rect rect, Comp_TWLK_TiantuAssemblyFacility c)
        {
            TWLK_WorkbenchTheme.Border(rect, TWLK_WorkbenchTheme.Line);
            Ui.DrawHeader(new Rect(rect.x + 18, rect.y + 12, rect.width - 36, 36), "TWLK_UI_Preview".Translate(), string.Empty);
            Rect diagram = new Rect(rect.x + 22, rect.y + 66, rect.width - 44, Mathf.Max(60, rect.height - 184));
            Ui.DrawCorners(diagram, Ui.AccentColor);
            var old = GUI.color; GUI.color = Color.white;
            GUI.DrawTexture(diagram.ContractedBy(14), ContentFinder<Texture2D>.Get("Things/Building/TiantuAssemblyFacility/Icon"), ScaleMode.ScaleToFit, true);
            GUI.color = old;
            Rect status = new Rect(rect.x + 18, rect.yMax - 96, rect.width - 36, 78);
            Ui.DrawPanel(status);
            Ui.Label(new Rect(status.x + 14, status.y + 8, status.width - 100, 28), TWLK_AssemblyUI.State(c), Ui.AccentColor);
            Ui.Label(new Rect(status.xMax - 90, status.y + 8, 76, 28), c.Progress.ToStringPercent(), Ui.AccentColor, GameFont.Small, TextAnchor.MiddleRight);
            Rect bar = new Rect(status.x + 14, status.y + 49, status.width - 28, 10);
            Widgets.DrawBoxSolid(bar, TWLK_WorkbenchTheme.Background);
            Widgets.DrawBoxSolid(new Rect(bar.x, bar.y, bar.width * c.Progress, bar.height), Ui.AccentColor);
            for (int i = 1; i < 20; i++) Widgets.DrawBoxSolid(new Rect(bar.x + bar.width * i / 20, bar.y, 2, bar.height), TWLK_WorkbenchTheme.Panel);
        }
        private void RequestStart()
        {
            var c = Process;
            if (startConfirmation != null && Find.WindowStack.Windows.Contains(startConfirmation) || c.StartBlockedReason() != null) return;
            string warning = c.IsBindingProject ? "TWLK_ProcessBindingWarning".Translate().ToString() :
                c.Route == TiantuAssemblyRoute.Human ? "TWLK_ProcessStartWarning".Translate(c.Donor.LabelShortCap).ToString() : null;
            if (warning == null) { c.StartProcess(); return; }
            var donor = c.Donor; var output = c.Output; var route = c.Route;
            bool binding = c.IsBindingProject, rebind = c.IsRebindProject;
            var confirmation = Dialog_MessageBox.CreateConfirmation(warning, () => {
                if (!Facility.Destroyed && Facility.Spawned && c.Donor == donor && c.Output == output &&
                    c.Route == route && c.IsBindingProject == binding && c.IsRebindProject == rebind)
                    c.StartProcess();
            }, destructive: true);
            startConfirmation = confirmation;
            Find.WindowStack.Add(confirmation);
        }
        public override void PostClose() { background.Dispose(); base.PostClose(); }
        private float detailsHeight = 650f;
        private readonly TWLK_WorkbenchHex background = new TWLK_WorkbenchHex();
        private Dialog_MessageBox startConfirmation;
    }
    // The manufacturing windows share the accepted workbench palette and font renderer.
    // Background textures belong to each window, so stacked windows never rebuild one another's cache.
    internal static class TWLK_AssemblyWorkbenchTheme
    {
        internal static readonly Color AccentColor = TWLK_HealthWorkbenchTheme.AccentColor;
        internal static readonly Color TextDimColor = TWLK_WorkbenchTheme.Ink;
        internal static readonly Color WarningColor = TWLK_WorkbenchTheme.Bad;
        internal static void Label(Rect r, string text, Color color, GameFont font = GameFont.Small, TextAnchor anchor = TextAnchor.MiddleLeft)
            => TWLK_HealthWorkbenchTheme.Label(r, text, color, font, anchor);
        internal static void Paragraph(Rect r, string text, Color color) => TWLK_WorkbenchTheme.Paragraph(r, text, color, 12);
        internal static void DrawPanel(Rect r) => TWLK_HealthWorkbenchTheme.DrawPanel(r);
        internal static void DrawCorners(Rect r, Color color) => TWLK_WorkbenchTheme.Corners(r);
        internal static void DrawHeader(Rect r, string title, string subtitle)
        {
            Label(r, title, TWLK_HealthWorkbenchTheme.TextColor, GameFont.Medium);
            if (Event.current.type == EventType.Repaint) Widgets.DrawBoxSolid(new Rect(r.x, r.yMax - 1, r.width, 1), TWLK_WorkbenchTheme.Line);
        }
        internal static Rect TabRect(Rect r, int i, int count) => new Rect(r.x + i * (r.width + 8) / count, r.y, (r.width - (count - 1) * 8) / count, r.height);
        internal static bool Button(Rect r, string label, bool selected, bool enabled = true)
        {
            if (Event.current.type == EventType.Repaint)
            {
                Widgets.DrawBoxSolid(r, selected ? new Color(.064f, .12f, .17f) : TWLK_WorkbenchTheme.Panel);
                TWLK_WorkbenchTheme.Border(r, selected ? AccentColor : TWLK_WorkbenchTheme.Line);
                Label(r.ContractedBy(6, 0), label, enabled ? (selected ? TWLK_HealthWorkbenchTheme.TextColor : TWLK_WorkbenchTheme.Ink) : TWLK_WorkbenchTheme.Quiet, GameFont.Small, TextAnchor.MiddleCenter);
                if (enabled && Mouse.IsOver(r)) TWLK_WorkbenchTheme.Corners(r);
            }
            TooltipHandler.TipRegion(r, label);
            return enabled && GUI.enabled && Widgets.ButtonInvisible(r, true);
        }
        internal static bool DrawActionButton(Rect r, string label, bool enabled) => Button(r, label, true, enabled);
    }
}
