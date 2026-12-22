using RimWorld;
using UnityEngine;
using Verse;

namespace TWLK
{
    // Reserve the right side of Tusi Yuan's choice letter for her full-body art.
    // The regular DiaNode and DiaOption path still owns every choice/action.
    public sealed class Dialog_TiantuJoinPortrait : Dialog_NodeTreeWithFactionInfo
    {
        private const string PortraitPath = "UI/Tiantu/TusiYuanDialoguePortrait";
        private const float ColumnWidth = 210f;
        private const float ColumnGap = 12f;

        // The supplied 1616x2880 PNG has transparent horizontal margins.
        // Crop them only while drawing, preserving the original runtime PNG.
        private static readonly Rect PortraitUvs = new Rect(
            338f / 1616f, 129f / 2880f, 944f / 1616f, 2649f / 2880f);

        private static Texture2D cachedPortrait;
        private static bool portraitLoaded;
        private readonly Texture2D portrait;

        public static Texture2D Portrait
        {
            get
            {
                if (!portraitLoaded)
                {
                    cachedPortrait = ContentFinder<Texture2D>.Get(PortraitPath, false);
                    portraitLoaded = true;
                }
                return cachedPortrait;
            }
        }

        public Dialog_TiantuJoinPortrait(DiaNode root, Faction faction,
            bool radioMode, string title, Texture2D portrait)
            : base(root, faction, false, radioMode, title)
        {
            this.portrait = portrait;
        }

        public override void DoWindowContents(Rect inRect)
        {
            float columnWidth = Mathf.Min(ColumnWidth, inRect.width * 0.36f);
            float textWidth = inRect.width - columnWidth - ColumnGap;
            if (portrait == null || textWidth < 240f)
            {
                base.DoWindowContents(inRect);
                return;
            }

            Rect textRect = new Rect(inRect.x, inRect.y, textWidth, inRect.height);
            base.DoWindowContents(textRect);

            if (Event.current.type != EventType.Repaint) return;

            Rect column = new Rect(textRect.xMax + ColumnGap, inRect.y + 4f,
                columnWidth, inRect.height - 8f);
            float cropAspect = (portrait.width * PortraitUvs.width) /
                (portrait.height * PortraitUvs.height);
            float height = column.height;
            float width = Mathf.Min(column.width, height * cropAspect);
            height = width / cropAspect;
            Rect imageRect = new Rect(
                column.x + (column.width - width) * 0.5f,
                column.yMax - height, width, height);

            Color oldColor = GUI.color;
            GUI.color = Color.white;
            GUI.DrawTextureWithTexCoords(imageRect, portrait, PortraitUvs, true);
            GUI.color = oldColor;
        }
    }
}
