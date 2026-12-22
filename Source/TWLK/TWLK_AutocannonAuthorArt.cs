using System;
using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace TWLK
{
    // Optional on one approved cannon Barrel Def. This is a multiplier of the
    // existing 10/1024 exterior radius, never a weapon or accessory scale.
    public sealed class TWLK_AutocannonArtSettings : DefModExtension
    {
        public float bodyRadius = 1f;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (float.IsNaN(bodyRadius) || float.IsInfinity(bodyRadius) || bodyRadius < 0f || bodyRadius > 1f)
                yield return "Cannon bodyRadius must be a finite multiplier from zero to one.";
        }
    }

    // Cannon-only bridge. Artwork, catalog identities and installation geometry
    // stay in the reviewed Barrel/Feed visuals; the older author-art list is not
    // extended or used as an exemption for this new assembly.
    internal static class TWLK_AutocannonAuthorArt
    {
        internal const string Profile = "Autocannon";

        internal static bool HasCore(string barrel) =>
            TWLK_ExtensionRegistry.HasBarrelCore(Profile,
                barrel ?? TWLK_WeaponAttachmentProfiles.DefaultBarrel(Profile));

        internal static bool Usable(TWLK_SourceImage source)
        {
            var layer = source?.Layer;
            return layer != null && layer.Width > 0 && layer.Height > 0
                && layer.Pixels != null
                && (long)layer.Width * layer.Height <= layer.Pixels.LongLength;
        }

        internal static bool AllowsOverflow(string id, string barrel)
        {
            var def = TWLK_ExtensionRegistry.Attachment(id);
            return def != null && HasCore(barrel) && def.Supports(Profile, barrel);
        }

        internal static float BodyRadius(string barrel)
        {
            var def = TWLK_ExtensionRegistry.Attachment(
                barrel ?? TWLK_WeaponAttachmentProfiles.DefaultBarrel(Profile));
            float radius = def?.GetModExtension<TWLK_AutocannonArtSettings>()?.bodyRadius ?? 1f;
            // The existing outline workspace reserves the full accessory radius.
            // Invalid metadata must not silently suppress the cannon body ink.
            return float.IsNaN(radius) || float.IsInfinity(radius) || radius < 0f || radius > 1f
                ? 1f : radius;
        }

        // Symmetric padding preserves the original canvas centre. Only samples
        // clipped by the initial core canvas are restored, in their assembly
        // order, before the captured rails/accessories are painted.
        internal static int ContainFeed(ref Color32[] pixels, ref int width, ref int height,
            TWLK_SourceImage feed, TWLK_SourceImage core, TWLK_SourceImage barrelSource,
            string barrel, string muzzle, Color32[] original, float alphaMultiplier)
        {
            int coreWidth = core.width, coreHeight = core.height;
            int shift = (width - coreWidth) / 2;
            int pad = 0;
            var layer = Usable(feed) ? feed.Layer : null;
            IncludeLayer(ref pad, layer, shift, width, height);
            IncludeLayer(ref pad, core.Layer, shift, width, height);
            IncludeLayer(ref pad, barrelSource?.Layer, shift, width, height);

            var capture = TWLK_AttachmentDragPreview.Active;
            if (capture != null && capture.Profile == Profile)
                foreach (var sprite in capture.Sprites)
                {
                    int left = Mathf.FloorToInt(sprite.Bounds.xMin) + shift;
                    int right = Mathf.CeilToInt(sprite.Bounds.xMax) + shift;
                    int bottom = coreHeight - Mathf.CeilToInt(sprite.Bounds.yMax);
                    int top = coreHeight - Mathf.FloorToInt(sprite.Bounds.yMin);
                    Include(ref pad, left, bottom, right - left, top - bottom, width, height);
                }
            int oldWidth = width, oldHeight = height;
            int outputWidth = checked(width + 2 * pad), outputHeight = checked(height + 2 * pad);
            var output = pixels;
            if (pad > 0)
            {
                output = TWLK_AttachmentPixels.Rent(checked(outputWidth * outputHeight));
                for (int y = 0; y < oldHeight; y++)
                    Array.Copy(pixels, y * oldWidth, output, (y + pad) * outputWidth + pad, oldWidth);
            }

            alphaMultiplier = Mathf.Clamp01(alphaMultiplier);
            RectInt bounds = Bounds(LayerBounds(layer),
                Bounds(LayerBounds(barrelSource?.Layer), LayerBounds(core.Layer)));
            var removed = TWLK_MuzzleAttachments.ReplacementDeviceBand(Profile, barrel, muzzle);
            if (bounds.xMin < 0 || bounds.yMin < 0 || bounds.xMax > coreWidth || bounds.yMax > coreHeight)
                for (int y = bounds.yMin; y < bounds.yMax; y++) for (int x = bounds.xMin; x < bounds.xMax; x++)
                {
                    if (x >= 0 && x < coreWidth && y >= 0 && y < coreHeight) continue;
                    if (Removed(removed, x, y, coreHeight)) continue;
                    Color32 color = layer?.At(x, y) ?? default(Color32);
                    color.a = (byte)Mathf.RoundToInt(color.a * alphaMultiplier);
                    color = StructuralOver(barrelSource?.Layer?.At(x, y) ?? default(Color32), color);
                    color = StructuralOver(core.Layer?.At(x, y) ?? default(Color32), color);
                    int index = (y + pad) * outputWidth + x + shift + pad;
                    output[index] = Behind(color, output[index]);
                }

            // RenderOrder paints top-origin rectangles before the final outline.
            // Live drag previews translate their own rectangles in their existing
            // constructor, so only the ordinary CPU capture is shifted here.
            if (capture != null && capture.Profile == Profile && capture.CpuOnly)
                foreach (var sprite in capture.Sprites) sprite.Bounds.y += pad;

            if (!ReferenceEquals(output, pixels) && !ReferenceEquals(pixels, original))
                TWLK_AttachmentPixels.Return(pixels);
            pixels = output;
            width = outputWidth;
            height = outputHeight;
            return pad;
        }

        private static void IncludeLayer(ref int pad, TWLK_AttachmentPixels.Layer layer,
            int shift, int width, int height)
        {
            if (layer != null)
                Include(ref pad, layer.X + shift, layer.Y, layer.Width, layer.Height, width, height);
        }

        private static RectInt LayerBounds(TWLK_AttachmentPixels.Layer layer) => layer == null
            ? new RectInt() : new RectInt(layer.X, layer.Y, layer.Width, layer.Height);

        private static bool Removed(TWLK_AttachmentVisual band, int x, int y, int height)
        {
            if (band == null) return false;
            int q = TWLK_AttachmentResolution.Scale, top = height - 1 - y;
            return x >= band.clearX * q && top >= band.clearTop * q
                && top < (band.clearTop + band.clearHeight) * q;
        }

        private static Color32 StructuralOver(Color32 front, Color32 back)
        {
            if (front.a == 0) return back;
            if (front.a == 255 || back.a == 0) return front;
            float a = front.a / 255f, b = Math.Min(back.a, 255 - front.a) / 255f, total = a + b;
            return new Color32((byte)Mathf.RoundToInt((front.r * a + back.r * b) / total),
                (byte)Mathf.RoundToInt((front.g * a + back.g * b) / total),
                (byte)Mathf.RoundToInt((front.b * a + back.b * b) / total),
                (byte)Mathf.RoundToInt(total * 255f));
        }

        internal static TWLK_AuthorAttachmentOutline.Mask CaptureBody(Color32[] pixels, int width, int height,
            TWLK_SourceImage core, TWLK_SourceImage barrelSource, string barrel, string muzzle, int verticalPadding)
        {
            RectInt bounds = Bounds(LayerBounds(core.Layer), LayerBounds(barrelSource?.Layer));
            var mask = new TWLK_AuthorAttachmentOutline.Mask {
                Left = bounds.x + (width - core.width) / 2, Bottom = bounds.y + verticalPadding,
                Width = bounds.width, Height = bounds.height, Pixels = new bool[checked(bounds.width * bounds.height)],
                BodyRadius = BodyRadius(barrel)
            };
            var removed = TWLK_MuzzleAttachments.ReplacementDeviceBand(Profile, barrel, muzzle);
            for (int y = 0; y < mask.Height; y++) for (int x = 0; x < mask.Width; x++)
            {
                int sx = bounds.x + x, sy = bounds.y + y, tx = mask.Left + x, ty = mask.Bottom + y;
                if (tx < 0 || tx >= width || ty < 0 || ty >= height || Removed(removed, sx, sy, core.height)) continue;
                bool authored = (core.Layer?.At(sx, sy).a ?? 0) >= 128
                    || (barrelSource?.Layer?.At(sx, sy).a ?? 0) >= 128;
                mask.Pixels[y * mask.Width + x] = authored && pixels[ty * width + tx].a >= 128;
            }
            return mask;
        }

        private static void Include(ref int pad, int left, int bottom, int width, int height,
            int canvasWidth, int canvasHeight)
        {
            if (width <= 0 || height <= 0) return;
            pad = Math.Max(pad, Math.Max(Math.Max(-left, left + width - canvasWidth),
                Math.Max(-bottom, bottom + height - canvasHeight)));
        }

        private static Color32 Behind(Color32 back, Color32 front)
        {
            if (back.a == 0 || front.a == 255) return front;
            if (front.a == 0) return back;
            float a = front.a / 255f, b = (1f - a) * back.a / 255f, total = a + b;
            return new Color32((byte)Mathf.RoundToInt((front.r * a + back.r * b) / total),
                (byte)Mathf.RoundToInt((front.g * a + back.g * b) / total),
                (byte)Mathf.RoundToInt((front.b * a + back.b * b) / total),
                (byte)Mathf.RoundToInt(total * 255f));
        }

        // The shared overlap routine clips to a zero-origin rectangle. Translate
        // the intersecting stamp bounds so approved over-canvas optics are checked
        // as well; immutable source layers and installation coordinates stay put.
        internal static bool Overlap(TWLK_AttachmentPixels.Stamp railA, TWLK_AttachmentPixels.Stamp partA,
            TWLK_AttachmentPixels.Stamp railB, TWLK_AttachmentPixels.Stamp partB)
        {
            RectInt a = Bounds(railA.Bounds, partA.Bounds), b = Bounds(railB.Bounds, partB.Bounds);
            int left = Math.Max(a.xMin, b.xMin), right = Math.Min(a.xMax, b.xMax);
            int bottom = Math.Max(a.yMin, b.yMin), top = Math.Min(a.yMax, b.yMax);
            if (right <= left || top <= bottom) return false;
            railA.Left -= left; railA.Bottom -= bottom;
            partA.Left -= left; partA.Bottom -= bottom;
            railB.Left -= left; railB.Bottom -= bottom;
            partB.Left -= left; partB.Bottom -= bottom;
            return TWLK_AttachmentPixels.Overlap(railA, partA, railB, partB, right - left, top - bottom);
        }

        private static RectInt Bounds(RectInt a, RectInt b)
        {
            if (a.width <= 0 || a.height <= 0) return b;
            if (b.width <= 0 || b.height <= 0) return a;
            int left = Math.Min(a.xMin, b.xMin), bottom = Math.Min(a.yMin, b.yMin);
            return new RectInt(left, bottom, Math.Max(a.xMax, b.xMax) - left, Math.Max(a.yMax, b.yMax) - bottom);
        }

        internal static int CompositeOutline(ref Color32[] pixels, ref int width, ref int height,
            TWLK_SourceImage core, Color32[] original, TWLK_AuthorAttachmentOutline.Mask body)
        {
            if (body == null || TWLK_AttachmentDragPreview.Active != null) return 0;
            // The core already uses the active sample density. Neither feed
            // containment nor a small cropped PNG may change the reference width.
            float radius = TWLK_VanillaTextureOutline.ReferencePixels
                * Math.Max(core.width, core.height) / 1024f;
            var ink = TWLK_AuthorAttachmentOutline.ApplyPixels(pixels, width, height, radius, body, out int pad);
            if (ReferenceEquals(ink, pixels)) return 0;
            if (!ReferenceEquals(pixels, original)) TWLK_AttachmentPixels.Return(pixels);
            pixels = ink;
            width += 2 * pad;
            height += 2 * pad;
            return pad;
        }

        internal static Vector2 GraphicSize(Texture2D texture, float drawSize)
        {
            // ResourceCaches adds the registered padding to this base size once.
            // Deriving aspect from the padded texture would compensate twice.
            Rect canvas = TWLK_VanillaTextureOutline.CanvasSourceRect(texture,
                new Rect(0f, 0f, texture.width, texture.height));
            return new Vector2(drawSize * canvas.width / canvas.height, drawSize);
        }
    }
}
