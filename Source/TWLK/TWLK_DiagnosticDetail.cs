using UnityEngine;
using Verse;

namespace TWLK
{
    internal sealed class Dialog_TWLK_DiagnosticDetail : Window
    {
        private readonly string title;
        private readonly string subject;
        private readonly string detail;
        private Vector2 scroll;
        private readonly TWLK_WorkbenchHex background = new TWLK_WorkbenchHex();
        private float measuredWidth = -1f, measuredHeight;

        protected override float Margin => 0f;

        public override Vector2 InitialSize => new Vector2(
            Mathf.Min(680f, UI.screenWidth - 40f), Mathf.Min(600f, UI.screenHeight - 40f));

        public Dialog_TWLK_DiagnosticDetail(string title, string subject, string detail)
        {
            this.title = title;
            this.subject = subject;
            this.detail = detail;
            forcePause = true;
            absorbInputAroundWindow = true;
            doCloseX = false;
            doWindowBackground = false;
        }

        public override void PostClose() { background.Dispose(); base.PostClose(); }

        public override void DoWindowContents(Rect inRect)
        {
            background.Draw(inRect);
            TWLK_WorkbenchTheme.Border(inRect, TWLK_WorkbenchTheme.Line);
            Rect content = inRect.ContractedBy(22f);
            TWLK_HealthWorkbenchTheme.DrawHeader(
                new Rect(content.x, content.y, content.width - 42f, 68f), title, subject);
            if (TWLK_HealthWorkbenchTheme.Button(new Rect(content.xMax - 32f, content.y, 32f, 32f), "×", false))
            { Close(); return; }
            Rect viewport = new Rect(content.x, content.y + 80f, content.width,
                Mathf.Max(1f, content.height - 132f));
            Text.Font = GameFont.Small;
            float width = Mathf.Max(1f, viewport.width - 18f);
            if (measuredWidth != width)
            {
                measuredWidth = width;
                measuredHeight = TWLK_WorkbenchTheme.ParagraphHeight(detail, width, 14);
            }
            float height = Mathf.Max(viewport.height, measuredHeight);
            Widgets.BeginScrollView(viewport, ref scroll, new Rect(0f, 0f, width, height));
            TWLK_WorkbenchTheme.Paragraph(new Rect(0f, 0f, width, height), detail, TWLK_HealthWorkbenchTheme.TextColor, 14);
            Widgets.EndScrollView();
            if (TWLK_HealthWorkbenchTheme.Button(
                new Rect(content.xMax - 110f, content.yMax - 36f, 110f, 36f),
                "Close".Translate(), false)) Close();
        }
    }
}
