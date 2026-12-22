using System;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace TWLK
{
    // Keep native preview samples, but upload/cache only their occupied rectangle.
    // The layout maps this storage rectangle back to the original author canvas.
    internal static class TWLK_WeaponPreviewTexture
    {
        private sealed class Layout
        {
            internal int X, Y, Width, Height, CanvasWidth, CanvasHeight, Pad;
        }
        private static readonly ConditionalWeakTable<Texture, Layout> layouts =
            new ConditionalWeakTable<Texture, Layout>();

        internal static Texture2D CreateOutlined(Color32[] source, int width, int height, string profile)
        {
            int left = width, right = -1, bottom = height, top = -1;
            for (int y = 0; y < height; y++)
                for (int x = 0, row = y * width; x < width; x++)
                    if (source[row + x].a != 0)
                    { left = Math.Min(left, x); right = Math.Max(right, x); bottom = Math.Min(bottom, y); top = Math.Max(top, y); }
            if (right < left) return Create(source, width, height, 0);
            int marginX = (int)Math.Ceiling((right - left + 1) * .025f) + 2;
            int marginY = (int)Math.Ceiling((top - bottom + 1) * .025f) + 2;
            left = Math.Max(0, left - marginX); right = Math.Min(width - 1, right + marginX);
            bottom = Math.Max(0, bottom - marginY); top = Math.Min(height - 1, top + marginY);
            int w = right - left + 1, h = top - bottom + 1;
            var cropped = TWLK_AttachmentPixels.Rent(w * h);
            Color32[] outlined = null;
            try
            {
                for (int y = 0; y < h; y++) Array.Copy(source, (y + bottom) * width + left, cropped, y * w, w);
                if (!TWLK_MuzzleAttachments.CanvasSize(profile, out int cw, out int ch))
                { cw = width / TWLK_AttachmentResolution.Scale; ch = height / TWLK_AttachmentResolution.Scale; }
                float radius = TWLK_VanillaTextureOutline.ReferencePixels * Math.Max(cw, ch) / 1024f * TWLK_AttachmentResolution.Scale;
                outlined = TWLK_VanillaTextureOutline.ApplyPixels(cropped, w, h,
                    TWLK_AuthorWeaponArt.Target(profile) ? 0f : radius, out int pad);
                return Create(outlined, w + 2 * pad, h + 2 * pad, pad, left, bottom, width, height);
            }
            finally
            {
                TWLK_AttachmentPixels.Return(cropped);
                if (outlined != null && !ReferenceEquals(outlined, cropped)) TWLK_AttachmentPixels.Return(outlined);
            }
        }

        internal static Texture2D Create(Color32[] pixels, int width, int height, int pad,
            int offsetX = 0, int offsetY = 0, int canvasWidth = 0, int canvasHeight = 0)
        {
            Rect coords = TWLK_WeaponModificationUi.CalculatePreviewTexCoords(pixels, width, height);
            // Include the old UI's exact 2.5% fitting margin and every nonzero
            // alpha sample, plus a transparent texel for bilinear filtering.
            int left = Mathf.FloorToInt(coords.xMin * width), right = Mathf.CeilToInt(coords.xMax * width);
            int bottom = Mathf.FloorToInt(coords.yMin * height), top = Mathf.CeilToInt(coords.yMax * height);
            for (int y = 0; y < height; y++)
                for (int x = 0, row = y * width; x < width; x++)
                    if (pixels[row + x].a != 0)
                    {
                        left = Math.Min(left, x - 1); right = Math.Max(right, x + 2);
                        bottom = Math.Min(bottom, y - 1); top = Math.Max(top, y + 2);
                    }
            left = Math.Max(0, left); bottom = Math.Max(0, bottom);
            right = Math.Min(width, right); top = Math.Min(height, top);
            int croppedWidth = right - left, croppedHeight = top - bottom;
            Color32[] cropped = TWLK_AttachmentPixels.Rent(croppedWidth * croppedHeight);
            try
            {
                for (int y = 0; y < croppedHeight; y++)
                    Array.Copy(pixels, (y + bottom) * width + left, cropped, y * croppedWidth, croppedWidth);
                var texture = new Texture2D(croppedWidth, croppedHeight, TextureFormat.RGBA32, false)
                { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                texture.SetPixels32(0, 0, croppedWidth, croppedHeight, cropped);
                TWLK_WeaponModificationUi.CachePreviewCoords(texture, Rect.MinMaxRect(
                    (coords.xMin * width - left) / croppedWidth, (coords.yMin * height - bottom) / croppedHeight,
                    (coords.xMax * width - left) / croppedWidth, (coords.yMax * height - bottom) / croppedHeight));
                layouts.Add(texture, new Layout { X = left + offsetX, Y = bottom + offsetY, Width = croppedWidth, Height = croppedHeight,
                    CanvasWidth = canvasWidth > 0 ? canvasWidth : width - 2 * pad,
                    CanvasHeight = canvasHeight > 0 ? canvasHeight : height - 2 * pad, Pad = pad });
                texture.Apply(false, true);
                return texture;
            }
            finally { TWLK_AttachmentPixels.Return(cropped); }
        }

        internal static bool TryDrawRect(Texture texture, Rect canvas, out Rect rect)
        {
            rect = canvas;
            if (texture == null || !layouts.TryGetValue(texture, out var layout)) return false;
            float sx = canvas.width / layout.CanvasWidth, sy = canvas.height / layout.CanvasHeight;
            rect = new Rect(canvas.x + (layout.X - layout.Pad) * sx,
                canvas.y + (layout.CanvasHeight + layout.Pad - layout.Y - layout.Height) * sy,
                layout.Width * sx, layout.Height * sy);
            return true;
        }
    }
}
