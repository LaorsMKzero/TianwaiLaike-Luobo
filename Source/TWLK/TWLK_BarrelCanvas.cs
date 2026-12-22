using System;
using UnityEngine;
namespace TWLK
{
    // A long approved gun may extend beyond its logical author canvas. Keep the
    // grip/ppc and all attachment coordinates unchanged; only pad the texture,
    // exactly like the existing muzzle/knife compositor.
    internal static class TWLK_BarrelCanvas
    {
        static TWLK_SourceImage Source(string profile, string barrel, bool withoutIron)
        {
            var visual = TWLK_ExtensionRegistry.Visual(profile, barrel, barrel);
            if (string.IsNullOrEmpty(visual?.barrelCoreTexturePath)) return null;
            return TWLK_ExtensionRegistry.Source(profile,
                TWLK_ExtensionRegistry.AttachmentToken + barrel, barrel, withoutIron);
        }
        internal static bool HasOverflow(string profile, string barrel)
        {
            var source = Source(profile, barrel, false);
            var layer = source?.Layer;
            return layer != null && layer.Width > 0 &&
                (layer.X < 0 || layer.X + layer.Width > source.width);
        }
        internal static float WidthFactor(string profile, string barrel, string muzzle)
        {
            var source = Source(profile, barrel, false);
            if (!HasOverflow(profile, barrel)) return 1f;
            int extent = Math.Max(-source.Layer.X,
                source.Layer.X + source.Layer.Width - source.width);
            var device = TWLK_ExtensionRegistry.Source(profile,
                TWLK_ExtensionRegistry.AttachmentToken + muzzle, barrel)?.Layer;
            if (device != null)
            {
                int shift = TWLK_AttachmentResolution.Pixels(
                    TWLK_MuzzleAttachments.ReplacementDeviceShift(profile, barrel, muzzle).x);
                extent = Math.Max(extent, Math.Max(-device.X - shift, device.X + shift + device.Width - source.width));
            }
            return Math.Max(2, (int)Math.Ceiling((source.width + 2d * extent) / source.width));
        }
        internal static Color32[] CompositeOverflow(Color32[] pixels, string profile,
            string barrel, string muzzle, int muzzleRight, int muzzleDown,
            bool withoutIron, int coreWidth, int height, ref int width)
        {
            var deviceShift = TWLK_MuzzleAttachments.ReplacementDeviceShift(profile, barrel, muzzle);
            muzzleRight += deviceShift.x;
            muzzleDown += deviceShift.y;
            var nativeBand = TWLK_MuzzleAttachments.ReplacementDeviceBand(profile, barrel, muzzle);
            int resolution = TWLK_AttachmentResolution.Scale;
            muzzleRight = TWLK_AttachmentResolution.Pixels(muzzleRight);
            muzzleDown = TWLK_AttachmentResolution.Pixels(muzzleDown);
            var layer = Source(profile, barrel, withoutIron)?.Layer;
            if (layer == null || layer.Width == 0 ||
                (layer.X >= 0 && layer.X + layer.Width <= coreWidth)) return pixels;
            int oldWidth = width, oldPad = (width - coreWidth) / 2;
            int requiredWidth = Math.Max(width, Mathf.RoundToInt(coreWidth * WidthFactor(profile, barrel, muzzle)));
            if (width < requiredWidth)
            {
                int expandedWidth = requiredWidth;
                var expanded = TWLK_AttachmentPixels.Rent(expandedWidth * height);
                for (int y = 0; y < height; y++)
                    Array.Copy(pixels, y * width, expanded,
                        y * expandedWidth + (expandedWidth-width) / 2, width);
                pixels = expanded;
                width = expandedWidth;
            }
            int pad = (width - coreWidth) / 2;
            for (int sy = 0; sy < layer.Height; sy++)
            {
                int y = layer.Y + sy;
                if (y < 0 || y >= height) continue;
                for (int sx = 0; sx < layer.Width; sx++)
                {
                    int x = layer.X + sx;
                    if (x >= 0 && x < coreWidth) continue;
                    // Native-device removal extends through its forward band,
                    // including approved gun pixels beyond the author canvas.
                    int top = height - 1 - y;
                    if (nativeBand != null && x >= nativeBand.clearX * resolution
                        && top >= nativeBand.clearTop * resolution
                        && top < (nativeBand.clearTop + nativeBand.clearHeight) * resolution) continue;
                    int tx = x + pad;
                    if (tx < 0 || tx >= width) continue;
                    var under = layer.Pixels[sy * layer.Width + sx];
                    if (under.a == 0) continue;
                    int i = y * width + tx;
                    var front = pixels[i];
                    // Overflow remains behind the already composed muzzle/rail.
                    if (front.a == 255) continue;
                    float a = front.a / 255f, b = (1f - a) * under.a / 255f;
                    float total = a + b;
                    pixels[i] = new Color32(
                        (byte)Mathf.RoundToInt((front.r*a+under.r*b)/total),
                        (byte)Mathf.RoundToInt((front.g*a+under.g*b)/total),
                        (byte)Mathf.RoundToInt((front.b*a+under.b*b)/total),
                        (byte)Mathf.RoundToInt(total*255f));
                }
            }
            // The existing muzzle pass has a two-canvas limit. Restore only its
            // pixels beyond that old range into the larger canvas. Existing edge
            // pixels must not be blended a second time. In the drag window this
            // device is an independent sprite, so its body pass stays empty.
            if (width > oldWidth && TWLK_AttachmentDragPreview.Active == null)
            {
                var device = TWLK_ExtensionRegistry.Source(profile,
                    TWLK_ExtensionRegistry.AttachmentToken + muzzle, barrel)?.Layer;
                if (device != null) for (int sy = 0; sy < device.Height; sy++)
                {
                    int y = device.Y + sy - muzzleDown;
                    if (y < 0 || y >= height) continue;
                    for (int sx = 0; sx < device.Width; sx++)
                    {
                        int x = device.X + sx + muzzleRight;
                        if (x >= -oldPad && x < coreWidth + oldPad) continue;
                        int tx = x + pad;
                        if (tx < 0 || tx >= width) continue;
                        var front = device.Pixels[sy * device.Width + sx];
                        if (front.a == 0) continue;
                        int i = y * width + tx; var under = pixels[i];
                        if (front.a == 255 || under.a == 0) { pixels[i] = front; continue; }
                        float a = front.a / 255f, b = (1f-a) * under.a / 255f, total = a+b;
                        pixels[i] = new Color32((byte)Mathf.RoundToInt((front.r*a+under.r*b)/total),
                            (byte)Mathf.RoundToInt((front.g*a+under.g*b)/total),
                            (byte)Mathf.RoundToInt((front.b*a+under.b*b)/total),
                            (byte)Mathf.RoundToInt(total*255f));
                    }
                }
            }
            return pixels;
        }
    }
}
