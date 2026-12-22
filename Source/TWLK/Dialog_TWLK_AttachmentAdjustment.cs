using System;
using System.Linq;
using UnityEngine;
using Verse;

namespace TWLK
{
    public sealed class Dialog_TWLK_AttachmentAdjustment : Window
    {
        readonly string profile, barrel, special, sight, grip, muzzle, railKnife;
        readonly TWLK_AttachmentVisualAdjustment draft;
        readonly Func<TWLK_AttachmentVisualAdjustment, Texture2D> preview;
        readonly Action<TWLK_AttachmentVisualAdjustment> apply;
        readonly Func<TWLK_AdjustableAttachment, TWLK_AttachmentVisualAdjustment, TWLK_AttachmentDragPreview> dragPreviewFactory;
        readonly TWLK_AdjustableAttachment[] visible;
        TWLK_AdjustableAttachment slot;
        Texture2D texture;
        bool previewDirty = true;
        bool adjustingRail;
        bool hasPreviewCoords;
        TWLK_AttachmentDragPreview dragPreview;
        enum PointerAction { None, Pan, Part, Rail }
        PointerAction pointerAction;
        Vector2 pointerStart, panStart;
        int offsetStartX, offsetStartY, pointerControl;
        Rect dragImage;
        float zoom = 1f;
        Vector2 pan, scroll;
        Rect previewCoords;
        TWLK_RailChoice[] rails;
        TWLK_AdjustableAttachment railsSlot;
        bool railsResolved;

        public override Vector2 InitialSize => new Vector2(
            Mathf.Min(1120f, UI.screenWidth - 20f), Mathf.Min(720f, UI.screenHeight - 20f));

        public Dialog_TWLK_AttachmentAdjustment(string profile, TWLK_AttachmentVisualAdjustment current,
            Func<TWLK_AttachmentVisualAdjustment, Texture2D> preview,
            Action<TWLK_AttachmentVisualAdjustment> apply, string barrel = null, string special = null,
            string sight = null, string grip = null, string muzzle = null,
            Func<TWLK_AttachmentVisualAdjustment, bool> overlaps = null,
            Func<TWLK_AdjustableAttachment, TWLK_AttachmentVisualAdjustment, TWLK_AttachmentDragPreview> dragPreviewFactory = null, string railKnife = null)
        {
            this.profile = profile; this.barrel = barrel; this.special = special; this.railKnife = railKnife;
            this.sight = sight; this.grip = grip; this.muzzle = muzzle;
            this.preview = preview; this.apply = apply; this.dragPreviewFactory = dragPreviewFactory;
            draft = (current ?? new TWLK_AttachmentVisualAdjustment()).Clone();
            foreach (TWLK_AdjustableAttachment s in Enum.GetValues(typeof(TWLK_AdjustableAttachment)))
                if (!TWLK_AttachmentRailRules.Allowed(profile, s, draft.Rail(s), barrel, special))
                {
                    // Normalizing an obsolete rail must not discard the saved player's Y offset.
                    draft.SetRail(s, TWLK_AttachmentRailMetadata.Default(profile, s, barrel, special));
                }
            visible = ((TWLK_AdjustableAttachment[])Enum.GetValues(typeof(TWLK_AdjustableAttachment)))
                .Where(s => !string.IsNullOrEmpty(Part(s))).ToArray();
            if (visible.Length > 0) slot = visible[0];
            forcePause = true; absorbInputAroundWindow = true; doCloseX = true;
        }

        static string Tr(string key) => TWLK_Translation.Get("TWLK_Adjust_" + key);
        string Part(TWLK_AdjustableAttachment s) => s == TWLK_AdjustableAttachment.Sight ? sight
            : s == TWLK_AdjustableAttachment.Grip ? grip : s == TWLK_AdjustableAttachment.Laser ? TWLK_TacticalAttachments.Primary(special) : s == TWLK_AdjustableAttachment.SideLaser ? TWLK_TacticalAttachments.Secondary(special) : s == TWLK_AdjustableAttachment.Knife ? railKnife : muzzle;

        void Move(int x, int y)
        {
            if (!adjustingRail && dragPreview != null && !dragPreview.PartMovable) return;
            ClampMove(ref x, ref y);
            if (x == (adjustingRail ? draft.RailX(slot) : draft.X(slot)) &&
                y == (adjustingRail ? draft.RailY(slot) : draft.Y(slot))) return;
            if (adjustingRail) draft.MoveRailWithPart(slot, x, y); else draft.Set(slot, x, y);
            // The selected part and its adapter are window-owned small sprites.
            // A position change moves rectangles, without rebuilding a gun texture.
            if (dragPreview == null) previewDirty = true;
        }

        void ClampMove(ref int x, ref int y)
        {
            TWLK_AttachmentRailMetadata.Clamp(profile, slot, barrel, special, ref x, ref y);
            if (dragPreview == null || texture == null) return;
            Rect bounds = dragPreview.PartRect(draft);
            if (adjustingRail)
            {
                Rect railBounds = dragPreview.RailRect(draft);
                bounds = Rect.MinMaxRect(Mathf.Min(bounds.xMin, railBounds.xMin),
                    Mathf.Min(bounds.yMin, railBounds.yMin), Mathf.Max(bounds.xMax, railBounds.xMax),
                    Mathf.Max(bounds.yMax, railBounds.yMax));
            }
            // DIY can span the full rendering canvas. Only keep the selected
            // part/rail inside that canvas so applying cannot silently crop it.
            int currentX = adjustingRail ? draft.RailX(slot) : draft.X(slot);
            int currentY = adjustingRail ? draft.RailY(slot) : draft.Y(slot);
            int minX = Mathf.CeilToInt(-bounds.xMin), maxX = Mathf.FloorToInt(dragPreview.Width - bounds.xMax);
            int minY = Mathf.CeilToInt(-bounds.yMin), maxY = Mathf.FloorToInt(dragPreview.Height - bounds.yMax);
            if (minX <= maxX) x = currentX + Mathf.Clamp(x - currentX, minX, maxX);
            if (minY <= maxY) y = currentY + Mathf.Clamp(y - currentY, minY, maxY);
        }

        void SelectSlot(TWLK_AdjustableAttachment selected, bool rail = false)
        {
            if (slot != selected)
            {
                slot = selected; scroll = Vector2.zero;
                if (dragPreview != null) dragPreview.Select(slot);
            }
            adjustingRail = rail && CanMoveRail();
        }

        bool CanMoveRail() => slot != TWLK_AdjustableAttachment.Muzzle &&
            draft.EffectiveRail(profile, slot, barrel, special) != TWLK_RailChoice.Native;

        void EnsurePreview()
        {
            if (!previewDirty && texture != null) return;
            TWLK_AttachmentDragPreview next = dragPreviewFactory?.Invoke(slot, draft);
            Texture2D nextTexture = next?.Body ?? preview?.Invoke(draft);
            var previous = dragPreview;
            dragPreview = next; texture = nextTexture; previewDirty = false;
            previous?.Dispose();
            if (!hasPreviewCoords && texture != null)
            {
                previewCoords = next != null ? next.PreviewCoords : TWLK_WeaponModificationUi.GetPreviewTexCoords(texture);
                hasPreviewCoords = true;
            }
        }

        public override void PostClose()
        {
            EndPointer();
            dragPreview?.Dispose(); dragPreview = null;
            base.PostClose();
        }

        void SelectRail(TWLK_RailChoice rail)
        {
            if (rail == draft.EffectiveRail(profile, slot, barrel, special)) return;
            draft.SetRail(slot, rail);
            TWLK_AttachmentRailRules.AutoFit(profile, slot, draft, barrel, special);
            previewDirty = true;
        }

        void ResetSlot(TWLK_AdjustableAttachment s)
        {
            draft.Reset(s);
            draft.SetRail(s, TWLK_AttachmentRailMetadata.Default(profile, s, barrel, special));
            previewDirty = true;
        }

        public override void DoWindowContents(Rect r)
        {
            TWLK_WeaponModificationUi.DrawWindowBackground(r);
            Rect content = r.ContractedBy(14f);
            TWLK_WeaponModificationUi.DrawHeader(new Rect(content.x, content.y, content.width - 20f, 58f),
                Tr("Title"), TWLK_WeaponAttachmentProfiles.DisplayName(profile));
            float footerY = content.yMax - 38f;
            if (visible.Length == 0)
            {
                Widgets.Label(new Rect(content.x + 16f, content.y + 90f, content.width - 32f, 100f), Tr("NoParts"));
                if (TWLK_WeaponModificationUi.Button(new Rect(content.xMax - 116f, footerY, 116f, 38f), Tr("Cancel"), false)) Close();
                return;
            }
            Rect tabs = new Rect(content.x, content.y + 68f, content.width, 36f);
            for (int i = 0; i < visible.Length; i++)
                if (TWLK_WeaponModificationUi.Button(TWLK_WeaponModificationUi.TabRect(tabs, i, visible.Length),
                    Tr("Slot_" + visible[i]), slot == visible[i]))
                { SelectSlot(visible[i]); }

            float top = tabs.yMax + 12f;
            float height = Mathf.Max(60f, footerY - top - 12f);
            Rect left = new Rect(content.x, top, Mathf.Min(306f, content.width * .35f), height);
            Rect view = new Rect(left.xMax + 12f, top, content.xMax - left.xMax - 12f, height);
            DrawControls(left);
            if (Event.current.type == EventType.Repaint) EnsurePreview();
            DrawPreview(view);
            if (TWLK_WeaponModificationUi.Button(new Rect(content.xMax - 246f, footerY, 116f, 38f), Tr("Cancel"), false)) Close();
            if (TWLK_WeaponModificationUi.DrawActionButton(new Rect(content.xMax - 120f, footerY, 120f, 38f), Tr("Apply"), true))
            { apply?.Invoke(draft.Clone()); Close(); }
        }

        void DrawControls(Rect rect)
        {
            TWLK_WeaponModificationUi.DrawPanel(rect);
            Rect outer = rect.ContractedBy(12f);
            // Allowed rails only change with the selected slot; building this list
            // with LINQ every frame allocated and re-evaluated the same table.
            if (!railsResolved || railsSlot != slot)
            {
                railsSlot = slot;
                railsResolved = true;
                TWLK_RailChoice defaultRail = TWLK_AttachmentRailMetadata.Default(profile, slot, barrel, special);
                rails = ((TWLK_RailChoice[])Enum.GetValues(typeof(TWLK_RailChoice)))
                    .Where(r => TWLK_AttachmentRailRules.Allowed(profile, slot, r, barrel, special))
                    .OrderBy(r => r == defaultRail ? 0 : 1).ToArray();
            }
            float contentHeight = 354f + (slot == TWLK_AdjustableAttachment.Muzzle ? 0f : rails.Length * 34f);
            bool needsScroll = outer.height < contentHeight;
            Rect inner = new Rect(0f, 0f, outer.width - (needsScroll ? 18f : 0f), Mathf.Max(outer.height, contentHeight));
            Widgets.BeginScrollView(outer, ref scroll, inner);
            float w = inner.width;
            bool canMoveRail = CanMoveRail();
            if (!canMoveRail) adjustingRail = false;
            if (TWLK_WeaponModificationUi.Button(new Rect(0f,57f,w/2f-3f,30f),Tr("TargetPart"),!adjustingRail)) adjustingRail=false;
            if (TWLK_WeaponModificationUi.Button(new Rect(w/2f+3f,57f,w/2f-3f,30f),Tr("TargetRail"),adjustingRail,canMoveRail)) adjustingRail=true;

            TWLK_WeaponModificationUi.Label(new Rect(0f, 0f, w, 23f), Tr("Editing"), TWLK_WeaponModificationUi.TextDimColor);
            string partLabel = TWLK_WeaponAttachmentProfiles.AttachmentLabel(profile, Part(slot));
            TWLK_WeaponModificationUi.Label(new Rect(0f, 25f, w, 28f), partLabel, TWLK_WeaponModificationUi.AccentColor);
            TooltipHandler.TipRegion(new Rect(0f, 25f, w, 28f), partLabel);
            DrawAxis(new Rect(0f, 100f, w, 64f), true);
            DrawAxis(new Rect(0f, 170f, w, 64f), false);
            float y = 240f;
            TWLK_WeaponModificationUi.Label(new Rect(0f, y, w, 26f), Tr(slot == TWLK_AdjustableAttachment.Muzzle ? "DirectMount" : "RailTitle"), TWLK_WeaponModificationUi.TextDimColor);
            y += 30f;
            if (slot != TWLK_AdjustableAttachment.Muzzle)
            {
                foreach (var rail in rails)
                {
                    if (TWLK_WeaponModificationUi.Button(new Rect(0f, y, w, 30f), Tr("Rail_" + rail),
                        draft.EffectiveRail(profile, slot, barrel, special) == rail)) SelectRail(rail);
                    y += 34f;
                }
            }
            y += 12f;
            if (TWLK_WeaponModificationUi.Button(new Rect(0f, y, w, 32f), Tr("ResetSlot"), false)) ResetSlot(slot);
            if (TWLK_WeaponModificationUi.Button(new Rect(0f, y + 38f, w, 32f), Tr("ResetAll"), false))
                foreach (TWLK_AdjustableAttachment s in Enum.GetValues(typeof(TWLK_AdjustableAttachment))) ResetSlot(s);
            Widgets.EndScrollView();
        }

        void DrawAxis(Rect rect, bool horizontal)
        {
            TWLK_WeaponModificationUi.Label(new Rect(rect.x, rect.y, rect.width, 26f),
                Tr(horizontal ? "AxisX" : "AxisY"), TWLK_WeaponModificationUi.TextDimColor);
            float cell = (rect.width - 16f) / 5f;
            int currentX = adjustingRail ? draft.RailX(slot) : draft.X(slot);
            int currentY = adjustingRail ? draft.RailY(slot) : draft.Y(slot);
            int value = horizontal ? currentX : currentY;
            for (int i = 0; i < 5; i++)
            {
                Rect button = new Rect(rect.x + i * (cell + 4f), rect.y + 30f, cell, 34f);
                if (i == 2)
                {
                    TWLK_WeaponModificationUi.Label(button, value.ToString("+0;-0;0"), Color.white, GameFont.Small, TextAnchor.MiddleCenter);
                    continue;
                }
                int delta = i == 0 ? -5 : i == 1 ? -1 : i == 3 ? 1 : 5;
                int x = currentX + (horizontal ? delta : 0), y = currentY + (horizontal ? 0 : delta);
                ClampMove(ref x, ref y);
                if (TWLK_WeaponModificationUi.Button(button, delta.ToString("+0;-0"), false,
                    (adjustingRail || dragPreview == null || dragPreview.PartMovable) &&
                    (x != currentX || y != currentY))) Move(x, y);
            }
        }

        internal static Vector2 CanvasPoint(Rect image, Vector2 point, int width, int height) => new Vector2(
            (point.x - image.x) * width / image.width, (point.y - image.y) * height / image.height);

        internal static Rect ProjectRect(Rect image, Rect pixels, int width, int height) => new Rect(
            image.x + pixels.x * image.width / width, image.y + pixels.y * image.height / height,
            pixels.width * image.width / width, pixels.height * image.height / height);

        internal static Vector2 DragDelta(Rect image, Vector2 start, Vector2 current, int width, int height) => new Vector2(
            Mathf.RoundToInt((current.x - start.x) * width / image.width),
            Mathf.RoundToInt((current.y - start.y) * height / image.height));

        Rect ImageRect(Rect grid)
        {
            float aspect = texture.width * previewCoords.width / Mathf.Max(.001f, texture.height * previewCoords.height);
            float width = Mathf.Min(grid.width - 32f, (grid.height - 32f) * aspect) * zoom;
            float height = width / aspect;
            float fullWidth = width / previewCoords.width, fullHeight = height / previewCoords.height;
            return new Rect((grid.width - width) / 2f + pan.x - previewCoords.x * fullWidth,
                (grid.height - height) / 2f + pan.y - (1f - previewCoords.yMax) * fullHeight, fullWidth, fullHeight);
        }

        static Rect RailHandle(Rect rail) => new Rect(rail.center.x - 11f, rail.yMax + 5f, 22f, 22f);

        void EndPointer()
        {
            if (pointerAction != PointerAction.None && GUIUtility.hotControl == pointerControl) GUIUtility.hotControl = 0;
            pointerAction = PointerAction.None;
        }

        void ZoomAt(float next, Vector2 anchor)
        {
            next = Mathf.Clamp(next, .6f, 4f);
            pan = anchor - (anchor - pan) * (next / zoom);
            zoom = next;
        }

        void HandlePointer(Rect grid, Rect image)
        {
            Event ev = Event.current;
            if (pointerAction != PointerAction.None && GUIUtility.hotControl != pointerControl) EndPointer();
            int control = GUIUtility.GetControlID(FocusType.Passive);
            Vector2 mouse = ev.mousePosition - grid.position;
            if (grid.Contains(ev.mousePosition))
            {
                if (ev.type == EventType.ScrollWheel && pointerAction == PointerAction.None)
                { ZoomAt(zoom - ev.delta.y * .1f, mouse - grid.size / 2f); ev.Use(); }
                if (ev.type == EventType.KeyDown && pointerAction == PointerAction.None)
                {
                    int dx = ev.keyCode == KeyCode.LeftArrow ? -1 : ev.keyCode == KeyCode.RightArrow ? 1 : 0;
                    int dy = ev.keyCode == KeyCode.UpArrow ? -1 : ev.keyCode == KeyCode.DownArrow ? 1 : 0;
                    if (dx != 0 || dy != 0)
                    {
                        int step = ev.shift ? 5 : 1;
                        Move((adjustingRail ? draft.RailX(slot) : draft.X(slot)) + dx * step,
                            (adjustingRail ? draft.RailY(slot) : draft.Y(slot)) + dy * step);
                        ev.Use();
                    }
                }
                if (ev.type == EventType.MouseDown && ev.button <= 2 && GUIUtility.hotControl == 0)
                {
                    pointerAction = PointerAction.Pan;
                    if (ev.button == 0 && dragPreview != null)
                    {
                        Vector2 point = CanvasPoint(image, mouse, dragPreview.Width, dragPreview.Height);
                        Rect railRect = ProjectRect(image, dragPreview.RailRect(draft), dragPreview.Width, dragPreview.Height);
                        bool selectedRail = CanMoveRail() && dragPreview.Rail != null && RailHandle(railRect).Contains(mouse);
                        TWLK_AdjustableAttachment hitSlot;
                        bool hitRail;
                        if (selectedRail) { hitSlot = slot; hitRail = true; }
                        else if (!dragPreview.TryHit(point, draft, out hitSlot, out hitRail,
                            new Vector2(12f * dragPreview.Width / image.width, 12f * dragPreview.Height / image.height)))
                        { hitSlot = slot; hitRail = false; point = new Vector2(float.NaN, float.NaN); }
                        if (selectedRail || !float.IsNaN(point.x))
                        {
                            SelectSlot(hitSlot, hitRail);
                            if (adjustingRail || dragPreview.PartMovable)
                                pointerAction = adjustingRail ? PointerAction.Rail : PointerAction.Part;
                        }
                    }
                    pointerStart = mouse; panStart = pan; dragImage = image;
                    offsetStartX = adjustingRail ? draft.RailX(slot) : draft.X(slot);
                    offsetStartY = adjustingRail ? draft.RailY(slot) : draft.Y(slot);
                    pointerControl = control; GUIUtility.hotControl = control;
                    GUIUtility.keyboardControl = 0;
                    ev.Use();
                }
            }
            if (pointerAction != PointerAction.None && GUIUtility.hotControl == pointerControl && ev.type == EventType.MouseDrag)
            {
                if (pointerAction == PointerAction.Pan) pan = panStart + mouse - pointerStart;
                else
                {
                    Vector2 delta = DragDelta(dragImage, pointerStart, mouse, dragPreview.Width, dragPreview.Height);
                    Move(offsetStartX + (int)delta.x, offsetStartY + (int)delta.y);
                }
                ev.Use();
            }
            if (pointerAction != PointerAction.None && GUIUtility.hotControl == pointerControl && ev.rawType == EventType.MouseUp)
            { EndPointer(); if (ev.type != EventType.Used) ev.Use(); }
        }

        static void Outline(Rect rect, Color color, bool active)
        {
            if (rect.width <= 0f || rect.height <= 0f) return;
            var previous = GUI.color;
            GUI.color = new Color(color.r, color.g, color.b, active ? .95f : .45f);
            Widgets.DrawBox(rect.ExpandedBy(3f), active ? 2 : 1);
            GUI.color = previous;
        }

        void DrawSelection(Rect image)
        {
            if (dragPreview == null) return;
            Color railColor = new Color(1f, .65f, .25f);
            Outline(ProjectRect(image, dragPreview.PartRect(draft), dragPreview.Width, dragPreview.Height),
                TWLK_WeaponModificationUi.AccentColor, !adjustingRail);
            if (CanMoveRail() && dragPreview.Rail != null)
            {
                Rect rail = ProjectRect(image, dragPreview.RailRect(draft), dragPreview.Width, dragPreview.Height);
                Outline(rail, railColor, adjustingRail);
                Rect handle = RailHandle(rail);
                Widgets.DrawBoxSolid(handle, railColor);
                Widgets.DrawBoxSolid(new Rect(handle.center.x - 4f, handle.center.y - 1f, 8f, 2f), Color.black);
                Widgets.DrawBoxSolid(new Rect(handle.center.x - 1f, handle.center.y - 4f, 2f, 8f), Color.black);
            }
        }

        void DrawPreview(Rect rect)
        {
            TWLK_WeaponModificationUi.DrawPanel(rect);
            TWLK_WeaponModificationUi.Label(new Rect(rect.x + 12f, rect.y + 4f, rect.width - 200f, 30f), Tr("Preview"), Color.white);
            float x = rect.xMax - 178f;
            if (TWLK_WeaponModificationUi.Button(new Rect(x, rect.y + 4f, 32f, 30f), "−", false)) ZoomAt(zoom - .2f, Vector2.zero);
            if (TWLK_WeaponModificationUi.Button(new Rect(x + 36f, rect.y + 4f, 86f, 30f), zoom.ToStringPercent("F0"), false))
            { zoom = 1f; pan = Vector2.zero; }
            TooltipHandler.TipRegion(new Rect(x + 36f, rect.y + 4f, 86f, 30f), Tr("FitHint"));
            if (TWLK_WeaponModificationUi.Button(new Rect(x + 126f, rect.y + 4f, 32f, 30f), "+", false)) ZoomAt(zoom + .2f, Vector2.zero);
            Rect grid = new Rect(rect.x + 8f, rect.y + 40f, rect.width - 16f, Mathf.Max(20f, rect.height - 48f));
            if (texture == null) return;
            HandlePointer(grid, ImageRect(grid));
            pan.x = Mathf.Clamp(pan.x, -grid.width * zoom * .65f, grid.width * zoom * .65f);
            pan.y = Mathf.Clamp(pan.y, -grid.height * zoom * .65f, grid.height * zoom * .65f);
            if (Event.current.type != EventType.Repaint) return;
            Widgets.DrawBoxSolid(grid, new Color(.08f, .105f, .12f));
            TWLK_WeaponModificationUi.DrawGrid(grid, .45f);
            TWLK_WeaponModificationUi.DrawCorners(grid, TWLK_WeaponModificationUi.AccentColor);
            Rect image = ImageRect(grid);
            GUI.BeginGroup(grid);
            Color previous = GUI.color;
            GUI.color = Color.white;
            // Use the captured layers while the pointer moves. Rebuild the exact
            // assembled exterior only once the user releases the selected part.
            if (dragPreview != null && preview != null &&
                pointerAction != PointerAction.Part && pointerAction != PointerAction.Rail)
            {
                string key = draft.Key + TWLK_VanillaTextureOutline.CacheKey;
                if (outlinedPreview == null || outlinedPreviewKey != key)
                { outlinedPreview = preview(draft); outlinedPreviewKey = key; }
                if (outlinedPreview != null) GUI.DrawTexture(TWLK_VanillaTextureOutline.DrawRect(outlinedPreview, image), outlinedPreview);
            }
            else
            {
            if (dragPreview?.PartBehindBody == true && dragPreview.Part != null)
                GUI.DrawTexture(ProjectRect(image, dragPreview.PartRect(draft), dragPreview.Width, dragPreview.Height), dragPreview.Part);
            float padU = 256f / (dragPreview?.Width ?? texture.width), padV = 256f / (dragPreview?.Height ?? texture.height);
            Rect uv = Rect.MinMaxRect(Mathf.Max(0f, previewCoords.x - padU), Mathf.Max(0f, previewCoords.y - padV),
                Mathf.Min(1f, previewCoords.xMax + padU), Mathf.Min(1f, previewCoords.yMax + padV));
            Rect uvScreen = new Rect(image.x + uv.x * image.width, image.y + (1f - uv.yMax) * image.height,
                uv.width * image.width, uv.height * image.height);
            GUI.DrawTextureWithTexCoords(uvScreen, texture, uv, true);
            dragPreview?.DrawLayers(image, draft);
            }
            DrawSelection(image);
            GUI.color = previous;
            GUI.EndGroup();
        }
        // Declared after the existing members to retain their compiler-generated
        // lambda identities; only DrawPreview's behavior changes.
        Texture2D outlinedPreview;
        string outlinedPreviewKey;
    }
}
