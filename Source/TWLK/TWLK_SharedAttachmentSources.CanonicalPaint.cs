using System;
using System.IO;
using UnityEngine;

namespace TWLK
{
    internal static partial class TWLK_SharedAttachmentSources
    {
        // Read the existing full shared source, not an already stretched/clipped
        // virtual image. No PNG write and no further WorldScale/old normalization.
        internal static bool TryCanonicalPaint(string path, TWLK_CommonAttachmentPaintFrame.Route route,
            out TWLK_SourceImage source)
        {
            source = null;
            if (string.IsNullOrEmpty(path) || route == null || File.Exists(path)) return false;
            var p = Find(path);
            var model = route.Model;
            if (p == null || !path.Replace('\\', '/').EndsWith("/Textures/" + route.Key, StringComparison.OrdinalIgnoreCase)
                || p.Source.Width != model.Width || p.Source.Height != model.Height
                || !string.Equals(Path.GetFileNameWithoutExtension(p.Source.Path), model.Id, StringComparison.Ordinal)
                || !p.Source.Path.Replace('\\', '/').EndsWith("/" + model.Texture + ".png", StringComparison.OrdinalIgnoreCase)
                || p.Width != route.StoredWidth || p.Height != route.StoredHeight || p.Mirror != route.Mirror
                || p.Left != route.OldLeft || p.Top != route.OldTop || p.PaintWidth != route.OldWidth || p.PaintHeight != route.OldHeight
                || p.WorldScale != route.WorldScale || p.WorldAnchorX != route.WorldAnchorX || p.WorldAnchorY != route.WorldAnchorY
                || p.OffsetX != route.OffsetX) return false;
            Samples samples;
            try { samples = Original(p.Source); }
            catch (InvalidDataException) { return false; }
            catch (IOException) { return false; }
            source = CanonicalPlane(samples, route, 1);
            if (route.NativeDensity > 1) source.NativeResolution = CanonicalPlane(samples, route, route.NativeDensity);
            return true;
        }

        static TWLK_SourceImage CanonicalPlane(Samples samples, TWLK_CommonAttachmentPaintFrame.Route route, int q)
        {
            double paintLeft = route.Left * q, paintWidth = route.Width * q, paintHeight = route.Height * q;
            double paintBottom = (route.Frame.Height - route.Top - route.Height) * q;
            if (q < 1 || q > 4 || !FinitePaint(paintLeft) || !FinitePaint(paintBottom)
                || !FinitePaint(paintWidth) || !FinitePaint(paintHeight) || paintWidth <= 0d || paintHeight <= 0d
                || paintWidth > 32768d || paintHeight > 32768d || Math.Abs(paintLeft) > 131072d || Math.Abs(paintBottom) > 131072d)
                throw new InvalidDataException("Canonical paint exceeds the explicit sampled-frame bounds");
            int left = (int)Math.Floor(paintLeft), bottom = (int)Math.Floor(paintBottom);
            int width = (int)Math.Ceiling(paintLeft + paintWidth) - left;
            int height = (int)Math.Ceiling(paintBottom + paintHeight) - bottom;
            if (width <= 0 || height <= 0 || (long)width * height > 16L * 1024 * 1024)
                throw new InvalidDataException("Canonical paint exceeds the cropped-layer budget");
            var plane = samples.Levels[0];
            for (int i = 1; i < samples.Levels.Count; i++)
            {
                var next = samples.Levels[i];
                if (next.Width < paintWidth || next.Height < paintHeight) break;
                plane = next;
            }
            // Allocate only the paint rectangle. Full logical canvas and the old
            // virtual storage rectangle never clip source samples at this stage.
            var pixels = new Color32[checked(width * height)];
            for (int y = 0; y < height; y++) for (int x = 0; x < width; x++)
            {
                double x0 = Math.Max(left + x, paintLeft), x1 = Math.Min(left + x + 1d, paintLeft + paintWidth);
                double y0 = Math.Max(bottom + y, paintBottom), y1 = Math.Min(bottom + y + 1d, paintBottom + paintHeight);
                if (x1 <= x0 || y1 <= y0) continue;
                double coverage = (x1 - x0) * (y1 - y0);
                double sx = ((x0 + x1) * .5d - paintLeft) * plane.Width / paintWidth - .5d;
                double sy = ((y0 + y1) * .5d - paintBottom) * plane.Height / paintHeight - .5d;
                if (route.Mirror) sx = plane.Width - 1d - sx;
                int ix = (int)Math.Floor(sx), iy = (int)Math.Floor(sy);
                float fx = (float)(sx - ix), fy = (float)(sy - iy), red = 0f, green = 0f, blue = 0f, alpha = 0f;
                Add(At(plane, ix, iy), (1f - fx) * (1f - fy), ref red, ref green, ref blue, ref alpha);
                Add(At(plane, ix + 1, iy), fx * (1f - fy), ref red, ref green, ref blue, ref alpha);
                Add(At(plane, ix, iy + 1), (1f - fx) * fy, ref red, ref green, ref blue, ref alpha);
                Add(At(plane, ix + 1, iy + 1), fx * fy, ref red, ref green, ref blue, ref alpha);
                float weight = (float)coverage;
                pixels[y * width + x] = Color(red * weight, green * weight, blue * weight, alpha * weight);
            }
            int canvasWidth = checked(route.Frame.Width * q), canvasHeight = checked(route.Frame.Height * q);
            var result = new TWLK_SourceImage { width = canvasWidth, height = canvasHeight, PixelResolution = q,
                Layer = new TWLK_AttachmentPixels.Layer { X = left, Y = bottom, Width = width, Height = height,
                    SourceWidth = canvasWidth, SourceHeight = canvasHeight, Pixels = pixels } };
            // Register exactly the mapping used above. Each logical/native layer
            // gets its own frame once; later For/Resize propagates it as before.
            TWLK_AuthorWeaponContacts.RegisterPaint(result, route.Model.Id, route.Model.Width, route.Model.Height,
                (float)paintLeft, (float)paintBottom, (float)paintWidth, (float)paintHeight, route.Mirror, canonical:true);
            return result;
        }
        static bool FinitePaint(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
    }
}
