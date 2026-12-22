using System;
using System.Collections.Generic;
using UnityEngine;

namespace TWLK
{
    // Window-owned textures. Moving a layer changes its rectangle, never its pixels.
    public sealed partial class TWLK_AttachmentDragPreview : IDisposable
    {
        [ThreadStatic] internal static Capture Active;
        internal sealed class Sprite
        {
            internal TWLK_AdjustableAttachment Slot;
            internal bool IsRail, Behind, RenderOverRails;
            internal TWLK_AttachmentPixels.Layer Layer;
            internal TWLK_AttachmentPixels.Stamp Stamp;
            internal Rect Bounds;
            internal int X, Y;
            internal Texture2D Texture;
            internal Rect At(TWLK_AttachmentVisualAdjustment state)
            {
                Rect r = Bounds;
                r.x += (IsRail ? state.RailX(Slot) : state.X(Slot)) - X;
                r.y += (IsRail ? state.RailY(Slot) : state.Y(Slot)) - Y;
                return r;
            }
            internal bool Hit(Vector2 point, TWLK_AttachmentVisualAdjustment state)
            {
                Rect rect = At(state);
                if (!rect.Contains(point)) return false;
                int pixelWidth = IsRail ? Stamp.Bounds.width : Layer?.Width ?? 0;
                int pixelHeight = IsRail ? Stamp.Bounds.height : Layer?.Height ?? 0;
                int x = Mathf.FloorToInt((point.x - rect.x) * pixelWidth / rect.width);
                int y = pixelHeight - 1 - Mathf.FloorToInt((point.y - rect.y) * pixelHeight / rect.height);
                if (IsRail) return Stamp.Alpha(Stamp.Bounds.x + x, Stamp.Bounds.y + y) > 16;
                return Layer != null && x >= 0 && y >= 0 && x < Layer.Width && y < Layer.Height
                    && Layer.Pixels[y * Layer.Width + x].a > 16;
            }
            internal float HitDistance(Vector2 point, TWLK_AttachmentVisualAdjustment state, Vector2 tolerance)
            {
                if (tolerance.x <= 0f || tolerance.y <= 0f) return float.MaxValue;
                Rect rect = At(state);
                if (point.x < rect.xMin - tolerance.x || point.x > rect.xMax + tolerance.x ||
                    point.y < rect.yMin - tolerance.y || point.y > rect.yMax + tolerance.y) return float.MaxValue;
                int width = IsRail ? Stamp.Bounds.width : Layer?.Width ?? 0;
                int height = IsRail ? Stamp.Bounds.height : Layer?.Height ?? 0;
                if (width <= 0 || height <= 0) return float.MaxValue;
                float stepX = rect.width / width, stepY = rect.height / height;
                int left = Mathf.Max(0, Mathf.FloorToInt((point.x - tolerance.x - rect.x) / stepX));
                int right = Mathf.Min(width - 1, Mathf.CeilToInt((point.x + tolerance.x - rect.x) / stepX));
                int top = Mathf.Max(0, Mathf.FloorToInt((point.y - tolerance.y - rect.y) / stepY));
                int bottom = Mathf.Min(height - 1, Mathf.CeilToInt((point.y + tolerance.y - rect.y) / stepY));
                float nearest = float.MaxValue;
                for (int y = top; y <= bottom; y++) for (int x = left; x <= right; x++)
                {
                    int iy = height - 1 - y;
                    byte alpha = IsRail ? Stamp.Alpha(Stamp.Bounds.x + x, Stamp.Bounds.y + iy)
                        : Layer.Pixels[iy * width + x].a;
                    if (alpha <= 16) continue;
                    float dx = (rect.x + (x + .5f) * stepX - point.x) / tolerance.x;
                    float dy = (rect.y + (y + .5f) * stepY - point.y) / tolerance.y;
                    float distance = dx * dx + dy * dy;
                    if (distance <= 1f && distance < nearest) nearest = distance;
                }
                return nearest;
            }
        }
        internal sealed class Capture
        {
            internal string Profile, Barrel, Sight, Grip, Special, SideLaser, Muzzle;
            internal TWLK_AdjustableAttachment Selected;
            internal TWLK_AttachmentVisualAdjustment State;
            internal readonly List<Sprite> Sprites = new List<Sprite>();
            internal Texture2D Foreground;
            internal bool CpuOnly;internal Color32[] ForegroundPixels;internal int ForegroundWidth,ForegroundHeight;
            internal int ForegroundAfter;
            internal int CoreWidth, Height, Resolution = 1;
            internal string Id(TWLK_AdjustableAttachment s) => s == TWLK_AdjustableAttachment.Sight ? Sight
                : s == TWLK_AdjustableAttachment.Grip ? Grip : s == TWLK_AdjustableAttachment.Laser ? Special : s == TWLK_AdjustableAttachment.SideLaser ? SideLaser : Muzzle;
            internal readonly Dictionary<string, Sprite> WorkbenchFixedParts = new Dictionary<string, Sprite>();
        }
        internal Texture2D Body { get; private set; }
        internal Texture2D Part => part?.Texture;
        internal Texture2D Rail => rail?.Texture;
        internal Texture2D Foreground { get; private set; }
        internal bool PartBehindBody => part?.Behind == true;
        internal bool PartMovable => part != null && !part.Behind;
        readonly int resolution;
        internal int Width => Body == null ? 0 : Body.width / resolution;
        internal int Height => Body == null ? 0 : Body.height / resolution;
        internal Rect PreviewCoords { get; private set; }
        readonly List<Sprite> sprites;
        Sprite part, rail;
        readonly int foregroundAfter;
        internal Rect PartRect(TWLK_AttachmentVisualAdjustment state) => part == null ? new Rect() : part.At(state);
        internal Rect RailRect(TWLK_AttachmentVisualAdjustment state) => rail == null ? new Rect() : rail.At(state);
        internal bool HitPart(Vector2 point, TWLK_AttachmentVisualAdjustment state) => part?.Hit(point, state) == true;
        internal bool HitRail(Vector2 point, TWLK_AttachmentVisualAdjustment state) => rail?.Hit(point, state) == true;
        internal void Select(TWLK_AdjustableAttachment selected)
        {
            part = rail = null;
            foreach (Sprite sprite in sprites)
                if (sprite.Slot == selected)
                { if (sprite.IsRail) rail = sprite; else part = sprite; }
        }

        internal static TWLK_AttachmentDragPreview Build(string profile, string barrel, string sight, string grip,
            string special, string muzzle, TWLK_AdjustableAttachment selected, TWLK_AttachmentVisualAdjustment state,
            Func<Texture2D> render, string railKnife = null)
        {
            var capture = new Capture { Profile = profile, Barrel = barrel, Sight = sight, Grip = grip,
                Special = TWLK_TacticalAttachments.Primary(special), SideLaser = TWLK_TacticalAttachments.Secondary(special), Muzzle = muzzle, Selected = selected, State = state };
            var previous = Active;
            try
            {
                Active = capture;
                Texture2D body = render();
                if (body == null) return null;
                return new TWLK_AttachmentDragPreview(body, capture);
            }
            finally { Active = previous; }
        }
        TWLK_AttachmentDragPreview(Texture2D body, Capture capture)
        {
            Body = body; Foreground = capture.Foreground; foregroundAfter = capture.ForegroundAfter; sprites = capture.Sprites;
            resolution = capture.Resolution;
            int padding = (body.width - capture.CoreWidth) / 2;
            int verticalPadding=(body.height-capture.Height)/2;
            if(verticalPadding>0)foreach(var fixedPart in capture.WorkbenchFixedParts.Values)fixedPart.Bounds.y+=verticalPadding;
            if (TWLK_WorkbenchSurface.Capturing && WorkbenchNativeMuzzle(capture.Profile, capture.Barrel, out var muzzle))
            {
                workbenchMuzzle = new Vector2((muzzle.x * capture.CoreWidth / 1024f + padding) / resolution,
                    (muzzle.y * capture.Height / 1024f+verticalPadding) / resolution);
                hasWorkbenchMuzzle = true;
            }
            foreach (var item in capture.WorkbenchFixedParts)
                if (WorkbenchVisibleAnchor(body, item.Value, padding, resolution, item.Key == capture.Barrel, out var anchor)) workbenchFixedAnchors[item.Key] = anchor;
            // Invisible factory barrels can be integral to the receiver art.
            // Anchor them to a real opaque barrel pixel near the native muzzle.
            if(TWLK_WorkbenchSurface.Capturing && !workbenchFixedAnchors.ContainsKey(capture.Barrel ?? "") &&
                TWLK_ExtensionRegistry.Attachment(capture.Barrel)?.invisible == true && hasWorkbenchMuzzle)
            {
                float desiredX=workbenchMuzzle.x*resolution-capture.CoreWidth*.08f;
                float desiredY=body.height-workbenchMuzzle.y*resolution;
                float best=float.MaxValue;Vector2 point=Vector2.zero;bool found=false;
                int radius=Mathf.Max(4,capture.CoreWidth/8);
                for(int y=Mathf.Max(0,(int)desiredY-radius);y<Mathf.Min(body.height,desiredY+radius);y++)
                for(int x=Mathf.Max(0,(int)desiredX-radius);x<Mathf.Min(body.width,desiredX+radius);x++)
                {
                    if(body.GetPixel(x,y).a<.8f)continue;
                    float d=(x-desiredX)*(x-desiredX)+(y-desiredY)*(y-desiredY);
                    if(d<best){best=d;point=new Vector2((x+.5f)/resolution,(body.height-y-.5f)/resolution);found=true;}
                }
                if(found)workbenchFixedAnchors[capture.Barrel]=point;
            }
            Rect content = TWLK_WeaponModificationUi.GetPreviewTexCoords(body);
            float minX = content.xMin * body.width, maxX = content.xMax * body.width;
            float minY = (1f - content.yMax) * body.height, maxY = (1f - content.yMin) * body.height;
            foreach (Sprite sprite in sprites)
            {
                if (TWLK_WorkbenchSurface.Capturing && !sprite.IsRail && sprite.Layer.Width > 0 && sprite.Layer.Height > 0)
                {
                    Vector2 anchor = WorkbenchOpaquePoint(sprite.Layer);
                    if (anchor.x >= 0) workbenchPartAnchors[sprite.Slot] = new Vector2(anchor.x / sprite.Layer.Width, anchor.y / sprite.Layer.Height);
                }
                sprite.Bounds.x += padding;
                sprite.Bounds.y += verticalPadding;
                minX = Mathf.Min(minX, sprite.Bounds.xMin); maxX = Mathf.Max(maxX, sprite.Bounds.xMax);
                minY = Mathf.Min(minY, sprite.Bounds.yMin); maxY = Mathf.Max(maxY, sprite.Bounds.yMax);
                if (!sprite.Behind || sprite.Slot == capture.Selected) sprite.Texture = MakeTexture(sprite);
                if(sprite.Behind&&sprites.Exists(item=>item.IsRail&&item.Bounds.Overlaps(sprite.Bounds)))
                {
                    int left=Mathf.RoundToInt(sprite.Bounds.x),top=Mathf.RoundToInt(sprite.Bounds.y);
                    var visible=new Color32[sprite.Layer.Pixels.Length];bool any=false;
                    for(int y=0;y<sprite.Layer.Height;y++)for(int x=0;x<sprite.Layer.Width;x++)
                    {
                        int tx=left+x,ty=body.height-top-sprite.Layer.Height+y;
                        if(tx<0||tx>=body.width||ty<0||ty>=body.height)continue;
                        Color32 source=sprite.Layer.Pixels[y*sprite.Layer.Width+x];
                        if(TWLK_AttachmentRenderOrder.Visible(source,body.GetPixel(tx,ty))){visible[y*sprite.Layer.Width+x]=source;any=true;}
                    }
                    if(any){if(sprite.Texture!=null)UnityEngine.Object.Destroy(sprite.Texture);sprite.Texture=new Texture2D(sprite.Layer.Width,sprite.Layer.Height,TextureFormat.RGBA32,false);sprite.Texture.SetPixels32(visible);sprite.Texture.Apply(false,!TWLK_WorkbenchSurface.Capturing);sprite.RenderOverRails=true;}
                }
                sprite.Bounds = new Rect(sprite.Bounds.x / resolution, sprite.Bounds.y / resolution,
                    sprite.Bounds.width / resolution, sprite.Bounds.height / resolution);
                if (sprite.Slot == capture.Selected)
                { if (sprite.IsRail) rail = sprite; else part = sprite; }
            }
            PreviewCoords = Rect.MinMaxRect(Mathf.Max(0f, minX) / body.width, 1f - Mathf.Min(body.height, maxY) / body.height,
                Mathf.Min(body.width, maxX) / body.width, 1f - Mathf.Max(0f, minY) / body.height);
        }
        internal bool TryHit(Vector2 point, TWLK_AttachmentVisualAdjustment state,
            out TWLK_AdjustableAttachment slot, out bool isRail)
            => TryHit(point, state, out slot, out isRail, Vector2.zero);

        internal bool TryHit(Vector2 point, TWLK_AttachmentVisualAdjustment state,
            out TWLK_AdjustableAttachment slot, out bool isRail, Vector2 tolerance)
        {
            if (point.x < 0f || point.y < 0f || point.x >= Width || point.y >= Height)
            { slot = default(TWLK_AdjustableAttachment); isRail = false; return false; }
            // Parts take priority over their supporting rail. Last painted wins.
            for (int i = sprites.Count - 1; i >= 0; i--)
                if (!sprites[i].IsRail && sprites[i].Hit(point, state))
                { slot = sprites[i].Slot; isRail = false; return true; }
            // A fixed screen-space margin makes thin lasers, grips and muzzle
            // sleeves as easy to acquire as a large optic. Use distance to real
            // painted pixels, not the empty corners of a padded source canvas.
            Sprite nearest = null; float best = float.MaxValue;
            for (int i = sprites.Count - 1; i >= 0; i--)
                if (!sprites[i].IsRail)
                {
                    float distance = sprites[i].HitDistance(point, state, tolerance);
                    if (distance < best) { best = distance; nearest = sprites[i]; }
                }
            if (nearest != null) { slot = nearest.Slot; isRail = false; return true; }
            for (int i = sprites.Count - 1; i >= 0; i--)
                if (sprites[i].IsRail && sprites[i].Hit(point, state))
                { slot = sprites[i].Slot; isRail = true; return true; }
            for (int i = sprites.Count - 1; i >= 0; i--)
                if (sprites[i].IsRail)
                {
                    float distance = sprites[i].HitDistance(point, state, tolerance);
                    if (distance < best) { best = distance; nearest = sprites[i]; }
                }
            if (nearest != null) { slot = nearest.Slot; isRail = true; return true; }
            slot = default(TWLK_AdjustableAttachment); isRail = false; return false;
        }
        // The body is drawn by the caller. All front layers retain the compositor's
        // original order, including rails below parts and the late bayonet pass.
        internal void DrawLayers(Rect image, TWLK_AttachmentVisualAdjustment state)
        { DrawWorkbenchLayers(image,state,texture=>texture); }
        internal static bool CapturePart(string id, TWLK_SourceImage source, int right, int down, bool behind = false)
        {
            Capture c = Active;
            if (c == null || string.IsNullOrEmpty(id) || source?.Layer == null) return false;
            TWLK_AdjustableAttachment slot;
            if (TWLK_RailKnifeMounts.IsKnife(id)) slot = TWLK_AdjustableAttachment.Knife;
            else if (id == c.Sight) slot = TWLK_AdjustableAttachment.Sight;
            else if (id == c.Grip) slot = TWLK_AdjustableAttachment.Grip;
            else if (id == c.Special) slot = TWLK_AdjustableAttachment.Laser;
            else if (id == c.SideLaser) slot = TWLK_AdjustableAttachment.SideLaser;
            else if (id == c.Muzzle) slot = TWLK_AdjustableAttachment.Muzzle;
            else
            {
                if (TWLK_WorkbenchSurface.Capturing && source.Layer.Width > 0 && source.Layer.Height > 0)
                {
                    var fixedLayer = source.Layer;
                    c.WorkbenchFixedParts[id] = new Sprite { Layer = fixedLayer,
                        Bounds = new Rect(fixedLayer.X + right, c.Height - (fixedLayer.Y - down + fixedLayer.Height), fixedLayer.Width, fixedLayer.Height) };
                }
                return false;
            }
            // Consume stale disabled parts; never return to legacy composition.
            var physical9A47=slot==TWLK_AdjustableAttachment.Laser&&TWLK_CommonParts.IsSideLaser(id)?TWLK_AdjustableAttachment.SideLaser:slot;
            if(TWLK_AuthorWeaponContacts.Disabled9A47(c.Profile,physical9A47,c.Barrel) || TWLK_AuthorWeaponContacts.DisabledAuthor(c.Profile,physical9A47,c.Barrel))return true;
            if (!behind && (TWLK_AuthorWeaponArt.Target(c.Profile)||TWLK_AuthorWeaponContacts.Target(c.Profile)||TWLK_AuthorWeaponContacts.Target9A47(c.Profile,c.Barrel)))
                TWLK_AuthorWeaponArt.PlacePart(c,id,slot,source,ref right,ref down);
            var layer = source.Layer;
            c.Sprites.Add(new Sprite { Slot = slot, Layer = layer, Behind = behind,
                Bounds = new Rect(layer.X + right, c.Height - (layer.Y - down + layer.Height), layer.Width, layer.Height),
                X = c.State.X(slot), Y = c.State.Y(slot) });
            return !behind || slot == c.Selected;
        }
        internal static bool CaptureRail(string profile, TWLK_AdjustableAttachment slot, TWLK_RailChoice rail,
            string barrel, string special, int height, int right, int down)
        {
            Capture c = Active;
            if (c == null) return false;
            if(c!=null){
                var physical9A47=slot==TWLK_AdjustableAttachment.Laser&&TWLK_CommonParts.IsSideLaser(TWLK_TacticalAttachments.Primary(special))?TWLK_AdjustableAttachment.SideLaser:slot;
                if(TWLK_AuthorWeaponContacts.Disabled9A47(profile,physical9A47,barrel) || TWLK_AuthorWeaponContacts.DisabledAuthor(profile,physical9A47,barrel))return true;
            }
            var stamp = TWLK_AttachmentPixels.Rail(profile, slot, rail, barrel, special, height, right, down);
            var bounds = stamp.Bounds;
            if (bounds.width > 0 && bounds.height > 0)
                c.Sprites.Add(new Sprite { Slot = slot, IsRail = true, Stamp = stamp,
                    Bounds = new Rect(bounds.x, height - bounds.yMax, bounds.width, bounds.height),
                    X = c.State.RailX(slot), Y = c.State.RailY(slot) });
            return true;
        }
        internal static void BeginCanvas(int width, int height)
        { if (Active != null) { Active.CoreWidth = width; Active.Height = height; Active.Resolution = TWLK_AttachmentResolution.Scale; } }
        internal static void CaptureForeground(Color32[] original, int oldWidth, int width, int height,
            int padding, int left, int excludeBottom, int excludeTop)
        {
            if (Active == null) return;
            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
            {
                if (y >= excludeBottom && y < excludeTop) continue;
                for (int x = Math.Max(0, left); x < oldWidth; x++)
                    pixels[y * width + padding + x] = original[y * oldWidth + x];
            }
            if(Active.CpuOnly){Active.ForegroundPixels=pixels;Active.ForegroundWidth=width;Active.ForegroundHeight=height;Active.ForegroundAfter=Active.Sprites.Count;return;}
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            texture.SetPixels32(0, 0, width, height, pixels); texture.filterMode = FilterMode.Bilinear;
            texture.Apply(false, !TWLK_WorkbenchSurface.Capturing); Active.Foreground = texture; Active.ForegroundAfter = Active.Sprites.Count;
        }
        internal static Texture2D MakeTexture(Sprite sprite)
        {
            int width = Mathf.RoundToInt(sprite.Bounds.width), height = Mathf.RoundToInt(sprite.Bounds.height);
            if (width <= 0 || height <= 0) return null;
            Color32[] pixels;
            if (sprite.IsRail)
            {
                pixels = new Color32[width * height];
                var stamp = sprite.Stamp;
                for (int y = 0; y < height; y++) for (int x = 0; x < width; x++)
                {
                    int sx = Mathf.Clamp(Mathf.FloorToInt(x * stamp.Layer.SourceWidth / (float)width), 0, stamp.Layer.SourceWidth - 1);
                    int sy = Mathf.Clamp(Mathf.FloorToInt(y * stamp.Layer.SourceHeight / (float)height), 0, stamp.Layer.SourceHeight - 1);
                    if (stamp.Flip) sy = stamp.Layer.SourceHeight - 1 - sy;
                    pixels[y * width + x] = stamp.Layer.At(sx, sy);
                }
            }
            else pixels = sprite.Layer.Pixels;
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            texture.SetPixels32(0, 0, width, height, pixels); texture.filterMode = FilterMode.Bilinear;
            texture.Apply(false, !TWLK_WorkbenchSurface.Capturing); return texture;
        }
        public void Dispose()
        {
            if (Body != null) { TWLK_WeaponModificationUi.ReleasePreviewTexCoords(Body); UnityEngine.Object.Destroy(Body); Body = null; }
            foreach (Sprite sprite in sprites) if (sprite.Texture != null) { UnityEngine.Object.Destroy(sprite.Texture); sprite.Texture = null; }
            if (Foreground != null) { UnityEngine.Object.Destroy(Foreground); Foreground = null; }
        }
    }
}
