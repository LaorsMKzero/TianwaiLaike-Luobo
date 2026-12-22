using System;
using UnityEngine;

namespace TWLK
{
    // Runs once on a source-cache miss. Original PNGs and cached source layers are
    // immutable; every consumer (world, icon, preview, hit tests) sees this layer.
    internal static class TWLK_AttachmentResampling
    {
        internal static TWLK_SourceImage Around(TWLK_SourceImage source, float scale, float anchorX, float anchorTop)
        {
            if (source?.Layer == null || source.Layer.Width == 0 || scale == 1f) return source;
            if (float.IsNaN(scale) || float.IsInfinity(scale) || scale <= 0f)
                throw new ArgumentOutOfRangeException(nameof(scale));
            var old = source.Layer;
            float anchorY = source.height - anchorTop;
            int left = (int)Math.Floor(anchorX + (old.X - anchorX) * scale);
            int bottom = (int)Math.Floor(anchorY + (old.Y - anchorY) * scale);
            int width = (int)Math.Ceiling(anchorX + (old.X + old.Width - anchorX) * scale) - left;
            int height = (int)Math.Ceiling(anchorY + (old.Y + old.Height - anchorY) * scale) - bottom;
            var layer = new TWLK_AttachmentPixels.Layer { X = left, Y = bottom, Width = width, Height = height,
                SourceWidth = source.width, SourceHeight = source.height, Pixels = new Color32[checked(width * height)] };
            for (int y = 0; y < height; y++) for (int x = 0; x < width; x++)
            {
                float sx = anchorX + (left + x + .5f - anchorX) / scale - .5f;
                float sy = anchorY + (bottom + y + .5f - anchorY) / scale - .5f;
                int ix = (int)Math.Floor(sx), iy = (int)Math.Floor(sy);
                float fx = sx - ix, fy = sy - iy, a = 0f, r = 0f, g = 0f, b = 0f;
                Add(old.At(ix, iy), (1f - fx) * (1f - fy), ref a, ref r, ref g, ref b);
                Add(old.At(ix + 1, iy), fx * (1f - fy), ref a, ref r, ref g, ref b);
                Add(old.At(ix, iy + 1), (1f - fx) * fy, ref a, ref r, ref g, ref b);
                Add(old.At(ix + 1, iy + 1), fx * fy, ref a, ref r, ref g, ref b);
                if (a > 0f) layer.Pixels[y * width + x] = new Color32(Byte(r / a), Byte(g / a), Byte(b / a), Byte(a));
            }
            var result = new TWLK_SourceImage { width = source.width, height = source.height, Layer = layer, PixelResolution = source.PixelResolution };
            if (source.NativeResolution != null)
            {
                var native = source.NativeResolution;
                int density = native.PixelResolution;
                var plane = new TWLK_SourceImage { width = source.width * density, height = source.height * density,
                    Layer = native.Layer, PixelResolution = density };
                result.NativeResolution = Around(plane, scale, anchorX * density, anchorTop * density);
            }
            TWLK_AuthorWeaponContacts.TransformPaint(source,result,scale,anchorX,anchorY);
            return result;
        }
        private static void Add(Color32 p, float weight, ref float a, ref float r, ref float g, ref float b)
        {
            float alpha = p.a * weight; a += alpha; r += p.r * alpha; g += p.g * alpha; b += p.b * alpha;
        }
        private static byte Byte(float value) => (byte)Math.Max(0, Math.Min(255, (int)Math.Round(value)));

        internal static TWLK_SourceImage Legacy(string profile, string file, TWLK_SourceImage source)
        {
            // 2T73 permits Sight only; its built-in optics share this attachment plane.
            if (profile != "TWLK_Field_TopFedHeavyRifle" || file == null || !file.StartsWith("new-sights/", StringComparison.Ordinal))
                return source;
            source.width = 1152; source.height = 632;
            var result = Around(source, 1.2163194444f, 461f, 312f);
            // The fixed forward handle obstructs the former rear sight line.
            // Seat the adapter on its real upper flat, keeping the handle intact.
            result.Layer.X += 117;
            result.Layer.Y += 34;
            if (result.NativeResolution != null)
            {
                int density = result.NativeResolution.PixelResolution;
                result.NativeResolution.Layer.X += 117 * density;
                result.NativeResolution.Layer.Y += 34 * density;
            }
            return result;
        }
    }
}
