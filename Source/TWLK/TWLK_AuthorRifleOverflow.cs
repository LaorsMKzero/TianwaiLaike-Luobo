using System;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace TWLK
{
    // Only the newly registered complete rifle assemblies use this bridge.
    // It owns no source pixels and never changes a source layer or saved offset.
    internal static class TWLK_AuthorRifleOverflow
    {
        sealed class Layout
        {
            internal int CoreWidth, CoreHeight, Width, Height, Left, Bottom;
        }

        static readonly ConditionalWeakTable<Texture, Layout> layouts =
            new ConditionalWeakTable<Texture, Layout>();

        internal static bool Uses(string profile, string barrel)
        {
            if (profile == null || profile == "Autocannon"
                || TWLK_AuthorWeaponArt.For(profile, barrel) == null
                || !TWLK_ExtensionRegistry.HasBarrelCore(profile, barrel)) return false;
            // These nine profiles retain the v3 composition/padding route.
            switch (profile)
            {
                case "ExtremeStandardPDW":
                case "ExtremeRookieRifle":
                case "VolunteerRookieRifle":
                case "VolunteerRookiePDW":
                case "AK55":
                case "TWLK_Field_SG552Rifle":
                case "ExtremeAdvancedPDW":
                case "FreedomStandardRifle":
                case "A55": return false;
                default: return true;
            }
        }

        internal static bool Usable(TWLK_SourceImage source)
        {
            var layer = source?.Layer;
            return layer != null && layer.Width > 0 && layer.Height > 0
                && layer.Pixels != null
                && (long)layer.Width * layer.Height <= layer.Pixels.LongLength;
        }

        // Resolve the same structural source as CompositeAttachment, including
        // its selected optic variant. Do not recover the iron-sight source later.
        static TWLK_SourceImage Source(string profile, string id, string barrel, bool withoutIron)
        {
            string file = TWLK_BattleRifleAttachmentGraphics.TextureFileName(profile, id);
            if (file == null) return null;
            if (withoutIron && (profile == "VolunteerRookiePDW" || profile == "VolunteerRookieRifle")
                && file != null && file.StartsWith("barrel-", StringComparison.Ordinal)) file += "-optic";
            return TWLK_ExtensionRegistry.Attachment(id) != null
                ? TWLK_ExtensionRegistry.Source(profile, file, barrel, withoutIron)
                : file != null ? TWLK_BattleRifleAttachmentGraphics.TextureFor(profile, file) : null;
        }

        internal static Assembly Begin(string profile, string barrel, string feed,
            string muzzle, bool withoutIron, TWLK_SourceImage core)
        {
            if (!Uses(profile, barrel) || core == null || core.width <= 0 || core.height <= 0) return null;
            return new Assembly(profile, barrel, feed, muzzle, core,
                Source(profile, barrel, barrel, withoutIron), Source(profile, feed, barrel, false));
        }

        internal sealed class Assembly
        {
            readonly string profile, barrel, feed, muzzle;
            readonly TWLK_SourceImage core, barrelSource, feedSource;
            internal TWLK_ModularArt.Plan Modular;
            bool prepared;
            int verticalPadding;

            internal Assembly(string profile, string barrel, string feed, string muzzle,
                TWLK_SourceImage core, TWLK_SourceImage barrelSource, TWLK_SourceImage feedSource)
            {
                this.profile = profile; this.barrel = barrel; this.feed = feed; this.muzzle = muzzle;
                this.core = core; this.barrelSource = barrelSource; this.feedSource = feedSource;
            }

            // Called once before RenderOrder.Flush. Muzzle/knife may have already
            // widened the canvas: add only the still missing symmetric margin.
            internal int Contain(ref Color32[] pixels, ref int width, ref int height,
                Color32[] original, float feedAlphaMultiplier = 1f)
            {
                if (prepared) return 0;
                prepared = true;
                int shift = (width - core.width) / 2;
                int bottomShift = (height - core.height) / 2;
                int pad = 0;
                var feedLayer = Usable(feedSource) ? feedSource.Layer : null;
                int feedDown = TWLK_BattleRifleAttachmentGraphics.StructuralDownPixels(profile, feed);
                RectInt feedBounds = LayerBounds(feedLayer);
                if (feedLayer != null) feedBounds.y -= feedDown;
                var barrelLayer = Usable(barrelSource) ? barrelSource.Layer : null;
                var coreLayer = Usable(core) ? core.Layer : null;
                IncludeLayer(ref pad, coreLayer, shift, bottomShift, width, height);
                IncludeLayer(ref pad, barrelLayer, shift, bottomShift, width, height);
                Include(ref pad, feedBounds.x + shift, feedBounds.y + bottomShift,
                    feedBounds.width, feedBounds.height, width, height);
                RectInt extra = new RectInt();
                if (Modular != null)
                {
                    foreach (var image in Modular.Body)
                        extra=Union(extra,LayerBounds(image.Layer));
                    extra=Union(extra,LayerBounds(Modular.Feed?.Layer));
                    Include(ref pad,extra.x+shift,extra.y+bottomShift,extra.width,extra.height,width,height);
                }
                var capture = TWLK_AttachmentDragPreview.Active;
                if (capture != null && capture.Profile == profile)
                    foreach (var sprite in capture.Sprites)
                    {
                        int left = Mathf.FloorToInt(sprite.Bounds.xMin) + shift;
                        int right = Mathf.CeilToInt(sprite.Bounds.xMax) + shift;
                        int bottom = core.height - Mathf.CeilToInt(sprite.Bounds.yMax) + bottomShift;
                        int top = core.height - Mathf.FloorToInt(sprite.Bounds.yMin) + bottomShift;
                        Include(ref pad, left, bottom, right - left, top - bottom, width, height);
                    }
                int oldWidth = width, oldHeight = height;
                int outputWidth = checked(width + 2 * pad), outputHeight = checked(height + 2 * pad);
                Color32[] output = pixels;
                if (pad > 0)
                {
                    output = TWLK_AttachmentPixels.Rent(checked(outputWidth * outputHeight));
                    for (int y = 0; y < oldHeight; y++)
                        Array.Copy(pixels, y * oldWidth, output, (y + pad) * outputWidth + pad, oldWidth);
                }

                RectInt bounds = Union(LayerBounds(coreLayer), Union(LayerBounds(barrelLayer), feedBounds));
                bounds=Union(bounds,extra);
                var removed = TWLK_MuzzleAttachments.ReplacementDeviceBand(profile, barrel, muzzle);
                feedAlphaMultiplier = Mathf.Clamp01(feedAlphaMultiplier);
                bool feedSelected = SelectedBehind(capture, feedLayer);
                bool barrelSelected = SelectedBehind(capture, barrelLayer);
                // The original canvas is already assembled. Recover its clipped
                // samples only, in exactly feed -> barrel -> core order. Starting
                // from blank pixels avoids adding filtered edge coverage twice.
                for (int y = bounds.yMin; y < bounds.yMax; y++)
                    for (int x = bounds.xMin; x < bounds.xMax; x++)
                    {
                        if (x >= 0 && x < core.width && y >= 0 && y < core.height)
                        { x = core.width - 1; continue; }
                        // Fixed sockets normally are not selectable drag sprites.
                        // Honor an existing behind-layer capture if one is added;
                        // do not paint that selected sprite into Body as well.
                        if (Removed(removed, x, y)) continue;
                        Color32 color = feedSelected ? default(Color32) : feedLayer?.At(x, y + feedDown) ?? default(Color32);
                        if (feedAlphaMultiplier < 1f)
                            color.a = (byte)Mathf.RoundToInt(color.a * feedAlphaMultiplier);
                        color = StructuralOver(barrelSelected ? default(Color32)
                            : barrelLayer?.At(x, y) ?? default(Color32), color);
                        color = StructuralOver(coreLayer?.At(x, y) ?? default(Color32), color);
                        if (Modular != null)
                        {
                            Color32 mag=Modular.Feed?.Layer.At(x,y)??default;
                            color=Modular.FrontFeed?default:mag;
                            foreach(var image in Modular.Body)color=StructuralOver(image.Layer.At(x,y),color);
                            if(Modular.FrontFeed)color=StructuralOver(mag,color);
                        }
                        int index = checked((y + bottomShift + pad) * outputWidth + x + shift + pad);
                        output[index] = Behind(color, output[index]);
                    }

                // CPU RenderOrder uses top-origin rectangles before the outline.
                // Live drag owns the same translation in its existing constructor.
                if (pad > 0 && capture != null && capture.Profile == profile && capture.CpuOnly)
                    foreach (var sprite in capture.Sprites) sprite.Bounds.y += pad;
                if (!ReferenceEquals(output, pixels) && !ReferenceEquals(pixels, original))
                    TWLK_AttachmentPixels.Return(pixels);
                pixels = output; width = outputWidth; height = outputHeight;
                verticalPadding = bottomShift + pad;
                return pad;
            }

            bool Removed(TWLK_AttachmentVisual band, int x, int y)
            {
                if (band == null) return false;
                int q = TWLK_AttachmentResolution.Scale, top = core.height - 1 - y;
                return x >= band.clearX * q && top >= band.clearTop * q
                    && top < (band.clearTop + band.clearHeight) * q;
            }

            internal TWLK_AuthorAttachmentOutline.Mask CaptureBody(Color32[] pixels, int width, int height)
            {
                string factoryFeed = TWLK_WeaponAttachmentProfiles.DefaultFeed(profile);
                var mask = TWLK_AuthorAttachmentOutline.Capture(pixels, width, height,
                    Shifted(core, verticalPadding), Shifted(barrelSource, verticalPadding),
                    string.IsNullOrEmpty(feed) || feed == factoryFeed);
                mask.BodyRadius = Modular != null ? 1f : TWLK_AuthorWeaponArt.BodyRadius(profile, barrel);
                return mask;
            }

            internal int Outline(ref Color32[] pixels, ref int width, ref int height,
                Color32[] original, TWLK_AuthorAttachmentOutline.Mask body)
            {
                if (body == null || TWLK_AttachmentDragPreview.Active != null) return 0;
                // core dimensions already include the selected sampling density.
                // Padding, crop bounds and PNG storage size never set ink width.
                float radius = TWLK_VanillaTextureOutline.ReferencePixels
                    * Math.Max(core.width, core.height) / 1024f;
                var ink = TWLK_AuthorAttachmentOutline.ApplyPixels(pixels, width, height, radius, body, out int pad);
                if (ReferenceEquals(ink, pixels)) return 0;
                if (!ReferenceEquals(pixels, original)) TWLK_AttachmentPixels.Return(pixels);
                pixels = ink; width = checked(width + 2 * pad); height = checked(height + 2 * pad);
                return pad;
            }

            internal void Register(Texture2D texture, int width, int height)
            {
                layouts.Add(texture, new Layout {
                    CoreWidth = core.width, CoreHeight = core.height, Width = width, Height = height,
                    Left = (width - core.width) / 2, Bottom = (height - core.height) / 2
                });
            }

            internal Texture2D CreatePreview(Color32[] pixels, int width, int height)
                => TWLK_WeaponPreviewTexture.Create(pixels, width, height, 0,
                    -(width - core.width) / 2, -(height - core.height) / 2, core.width, core.height);
        }

        static TWLK_SourceImage Shifted(TWLK_SourceImage source, int bottom)
        {
            if (source == null || source.Layer == null || bottom == 0) return source;
            var l = source.Layer;
            return new TWLK_SourceImage { width = source.width, height = source.height,
                PixelResolution = source.PixelResolution, Layer = new TWLK_AttachmentPixels.Layer {
                    X = l.X, Y = l.Y + bottom, Width = l.Width, Height = l.Height,
                    SourceWidth = l.SourceWidth, SourceHeight = l.SourceHeight, Pixels = l.Pixels
                } };
        }

        static RectInt LayerBounds(TWLK_AttachmentPixels.Layer layer) => layer == null
            ? new RectInt() : new RectInt(layer.X, layer.Y, layer.Width, layer.Height);

        static bool SelectedBehind(TWLK_AttachmentDragPreview.Capture capture, TWLK_AttachmentPixels.Layer layer)
        {
            if (capture == null || capture.CpuOnly || layer == null) return false;
            foreach (var sprite in capture.Sprites)
                if (sprite.Behind && sprite.Slot == capture.Selected && ReferenceEquals(sprite.Layer, layer)) return true;
            return false;
        }

        static RectInt Union(RectInt a, RectInt b)
        {
            if (a.width <= 0 || a.height <= 0) return b;
            if (b.width <= 0 || b.height <= 0) return a;
            int left = Math.Min(a.xMin, b.xMin), bottom = Math.Min(a.yMin, b.yMin);
            return new RectInt(left, bottom, Math.Max(a.xMax, b.xMax) - left, Math.Max(a.yMax, b.yMax) - bottom);
        }

        static void IncludeLayer(ref int pad, TWLK_AttachmentPixels.Layer layer,
            int shift, int bottomShift, int width, int height)
        {
            if (layer != null)
                Include(ref pad, layer.X + shift, layer.Y + bottomShift,
                    layer.Width, layer.Height, width, height);
        }

        static void Include(ref int pad, int left, int bottom, int width, int height,
            int canvasWidth, int canvasHeight)
        {
            if (width <= 0 || height <= 0) return;
            pad = Math.Max(pad, Math.Max(Math.Max(-left, checked(left + width - canvasWidth)),
                Math.Max(-bottom, checked(bottom + height - canvasHeight))));
        }

        static Color32 StructuralOver(Color32 front, Color32 back)
        {
            if (front.a == 0) return back;
            if (front.a == 255 || back.a == 0) return front;
            float a = front.a / 255f, b = Math.Min(back.a, 255 - front.a) / 255f, total = a + b;
            return new Color32((byte)Mathf.RoundToInt((front.r * a + back.r * b) / total),
                (byte)Mathf.RoundToInt((front.g * a + back.g * b) / total),
                (byte)Mathf.RoundToInt((front.b * a + back.b * b) / total), (byte)Mathf.RoundToInt(total * 255f));
        }

        static Color32 Behind(Color32 back, Color32 front)
        {
            if (back.a == 0 || front.a == 255) return front;
            if (front.a == 0) return back;
            float a = front.a / 255f, b = (1f - a) * back.a / 255f, total = a + b;
            return new Color32((byte)Mathf.RoundToInt((front.r * a + back.r * b) / total),
                (byte)Mathf.RoundToInt((front.g * a + back.g * b) / total),
                (byte)Mathf.RoundToInt((front.b * a + back.b * b) / total), (byte)Mathf.RoundToInt(total * 255f));
        }

        internal static bool HasLayout(Texture texture) => texture != null && layouts.TryGetValue(texture, out _);

        internal static bool TryDrawSize(Texture texture, Vector2 size, out Vector2 result)
        {
            result = size;
            if (texture == null || !layouts.TryGetValue(texture, out var l)) return false;
            result = new Vector2(size.x * l.Width / l.CoreWidth, size.y * l.Height / l.CoreHeight);
            return true;
        }

        internal static bool TryCanvasSourceRect(Texture texture, Rect rect, out Rect result)
        {
            result = rect;
            if (texture == null || !layouts.TryGetValue(texture, out var l)) return false;
            result = new Rect(rect.x + rect.width * l.Left / l.Width,
                rect.y + rect.height * l.Bottom / l.Height,
                rect.width * l.CoreWidth / l.Width, rect.height * l.CoreHeight / l.Height);
            return true;
        }

        internal static bool TryDrawRect(Texture texture, Rect rect, out Rect result)
        {
            result = rect;
            if (texture == null || !layouts.TryGetValue(texture, out var l)) return false;
            float sx = rect.width / l.CoreWidth, sy = rect.height / l.CoreHeight;
            result = new Rect(rect.x - l.Left * sx,
                rect.y - (l.Height - l.CoreHeight - l.Bottom) * sy, l.Width * sx, l.Height * sy);
            return true;
        }
    }
}
