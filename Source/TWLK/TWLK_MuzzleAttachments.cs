using System;
using System.Collections.Generic;
using UnityEngine;
namespace TWLK
{
    internal static partial class TWLK_MuzzleAttachments
    {
        internal static string BarrelKind(string barrel)
        {
            var extension = TWLK_ExtensionRegistry.Attachment(barrel);
            if (extension != null) return extension.barrelKind;
            if (barrel != null && barrel.IndexOf("Short", StringComparison.Ordinal) >= 0) return "Short";
            if (barrel != null && barrel.IndexOf("Long", StringComparison.Ordinal) >= 0) return "Long";
            return "Standard";
        }
        // Whole-gun Barrel visuals retain the built-in canvas and shared device
        // size, but may place their native tip at a different socket.
        internal static TWLK_AttachmentVisual ReplacementDeviceBand(string profile, string barrel, string muzzle)
        {
            if (string.IsNullOrEmpty(muzzle) || (TWLK_ExtensionRegistry.WeaponProfile(profile) != null
                && !TWLK_AuthorWeaponArt.Target(profile)) || !TWLK_ExtensionRegistry.HasBarrelCore(profile, barrel)) return null;
            var visual = TWLK_ExtensionRegistry.Visual(profile, barrel, barrel);
            if (string.IsNullOrEmpty(visual?.barrelCoreTexturePath) || visual.clearWidth <= 0 || visual.clearHeight <= 0
                || (!Mounts.ContainsKey(profile + "|" + BarrelKind(barrel))
                    && TWLK_ExtensionRegistry.Visual(profile, muzzle, barrel) == null)
                || TWLK_NewMuzzleParts.Valid(profile, barrel, muzzle) == null) return null;
            return visual;
        }
        internal static Vector2Int ReplacementDeviceShift(string profile, string barrel, string muzzle)
        {
            var visual = ReplacementDeviceBand(profile, barrel, muzzle);
            if (visual == null) return Vector2Int.zero;
            var device = TWLK_ExtensionRegistry.Visual(profile, muzzle, barrel);
            if (device != null && profile != "A55" && profile != "ExtremeAdvancedPDW" && profile != "FreedomStandardRifle")
            {
                var source = TWLK_ExtensionRegistry.Source(profile, TWLK_ExtensionRegistry.AttachmentToken + muzzle, barrel);
                if (source?.Layer != null)
                    return new Vector2Int(visual.clearX - Mathf.RoundToInt(source.Layer.X / (float)TWLK_AttachmentResolution.Scale + 1f),
                        Mathf.RoundToInt(visual.muzzleY - device.muzzleY));
            }
            if (Mounts.TryGetValue(profile + "|" + BarrelKind(barrel), out var mount))
                return new Vector2Int(visual.clearX - Mathf.RoundToInt(mount.x),
                    Mathf.RoundToInt(visual.muzzleY - mount.y));
            return Vector2Int.zero;
        }
        private static bool Placement(string profile, string barrel, string muzzle, out Vector4 mount, out Vector2 size)
        {
            mount = Vector4.zero; size = Vector2.zero;
            return TWLK_NewMuzzleParts.Valid(profile, barrel, muzzle) != null
                && Mounts.TryGetValue(profile + "|" + BarrelKind(barrel), out mount)
                && Sizes.TryGetValue(profile + "|" + BarrelKind(barrel) + "|" + muzzle, out size);
        }
        internal static bool TryPoint(string profile, string barrel, string muzzle, out Vector2 point)
        {
            point = Vector2.zero;
            var extension = TWLK_ExtensionRegistry.Visual(profile, muzzle, barrel);
            if (extension != null && extension.muzzleX >= 0f && extension.muzzleY >= 0f)
            {
                var shift = ReplacementDeviceShift(profile, barrel, muzzle);
                point = new Vector2((extension.muzzleX + shift.x) / extension.canvasWidth * 1024f,
                    (extension.muzzleY + shift.y) / extension.canvasHeight * 1024f);
                return true;
            }
            extension = TWLK_ExtensionRegistry.Visual(profile, barrel, barrel);
            if (extension != null && string.IsNullOrEmpty(muzzle) && extension.muzzleX >= 0f && extension.muzzleY >= 0f)
            {
                point = new Vector2(extension.muzzleX / extension.canvasWidth * 1024f, extension.muzzleY / extension.canvasHeight * 1024f);
                return true;
            }
            if (profile == "Autocannon") return AutocannonPoint(barrel, muzzle, out point);
            if (!Placement(profile, barrel, muzzle, out var mount, out var size)) return false;
            var canvas = Canvas[profile];
            var placement = Placements[profile + "|" + BarrelKind(barrel) + "|" + muzzle];
            var deviceShift = ReplacementDeviceShift(profile, barrel, muzzle);
            point = new Vector2((placement.z + deviceShift.x) / canvas.x * 1024f,
                (placement.w + deviceShift.y) / canvas.y * 1024f);
            return true;
        }
        // 瞄具／握把／镭射裁剪层的画布。枪口几何表不含机炮与 A55，这两把与旧五枪同为 1024。
        // 固定前端平台没有枪口几何，尺寸来自当前4像素对齐后的完整机匣层。
        // 这些尺寸也服务于裁剪瞄具／镭射，不能因平台没有可选枪口而省略。
        internal static bool CanvasSize(string profile, out int width, out int height)
        {
            if(TWLK_AuthorWeaponArt.CanvasSize(profile,out width,out height))return true;
            var extension = TWLK_ExtensionRegistry.WeaponProfile(profile);
            if (extension != null) { width = extension.canvasWidth; height = extension.canvasHeight; return true; }
            return BuiltInCanvasSize(profile, out width, out height);
        }
        internal static bool BuiltInCanvasSize(string profile, out int width, out int height)
        {
            if (string.IsNullOrEmpty(profile)) { width = height = 0;return false; }
            if (profile == "Autocannon" || profile == "A55")
            {
                width = 1024; height = 1024; return true;
            }
            if (profile == "FreedomAdvancedRifle")
            {
                width = 2088; height = 1184; return true;
            }
            if (profile == "FreedomAdvancedPDW")
            {
                width = 2100; height = 1184; return true;
            }
            if (profile == "VolunteerRookieRifle")
            {
                width = 2064; height = 1184; return true;
            }
            if (profile == "FreedomRookieRifle")
            {
                width = 2112; height = 1184; return true;
            }
            if (Canvas.TryGetValue(profile, out Vector2 canvas))
            {
                width = Mathf.RoundToInt(canvas.x); height = Mathf.RoundToInt(canvas.y); return true;
            }
            width = 0; height = 0; return false;
        }
        internal static Vector2 AdjustPoint(string profile, Vector2 point, int rightPixels, int downPixels)
        {
            var extension = TWLK_ExtensionRegistry.WeaponProfile(profile);
            if (extension != null) return point + new Vector2(rightPixels / (float)extension.canvasWidth * 1024f, downPixels / (float)extension.canvasHeight * 1024f);
            if (profile == "Autocannon") return point + new Vector2(rightPixels, downPixels);
            if (!Canvas.TryGetValue(profile, out var canvas)) return point;
            return point + new Vector2(rightPixels / canvas.x * 1024f, downPixels / canvas.y * 1024f);
        }
        // Per-barrel sleeve socket on the stable tube, just before the original
        // tip/device. Short ends at 813, standard device starts at 851, long at 932.
        private static int AutocannonSocket(string barrel)
        {
            if (barrel != null && barrel.IndexOf("Short", StringComparison.Ordinal) >= 0) return 800;
            if (barrel != null && barrel.IndexOf("Long", StringComparison.Ordinal) >= 0) return 932;
            return 851;
        }
        // insertion (sleeve overlap) and sprite width, from the level 2-4 export.
        private static readonly Dictionary<string, Vector2Int> AutocannonDevice =
            new Dictionary<string, Vector2Int>
        {
            ["TWLK_Muzzle_Brake_2"] = new Vector2Int(2, 60),
            ["TWLK_Muzzle_Flash_2"] = new Vector2Int(2, 58),
            ["TWLK_Muzzle_Suppressor_2"] = new Vector2Int(6, 159),
            ["TWLK_Muzzle_Brake_3"] = new Vector2Int(4, 92),
            ["TWLK_Muzzle_Flash_3"] = new Vector2Int(2, 50),
            ["TWLK_Muzzle_Suppressor_3"] = new Vector2Int(5, 130),
            ["TWLK_Muzzle_Brake_4"] = new Vector2Int(3, 88),
            ["TWLK_Muzzle_Flash_4"] = new Vector2Int(2, 52),
            ["TWLK_Muzzle_Suppressor_4"] = new Vector2Int(8, 201)
        };
        private const float AutocannonBore = 528.5f;
        private static readonly Dictionary<string, float> AutocannonSocketTops = new Dictionary<string, float>();
        private static float AutocannonSocketTop(string muzzle, TWLK_SourceImage source)
        {
            if (AutocannonSocketTops.TryGetValue(muzzle, out float top))
                return top * source.PixelResolution;
            var samples = source.NativeResolution ?? source;
            var layer = samples.Layer;
            // Use the rear sleeve cross-section, not the padded sprite centre.
            // Some flash hiders have an asymmetric front and transparent padding.
            double sum = 0; int columns = 0;
            int first = Mathf.Max(0, Mathf.FloorToInt(layer.Width * .04f));
            int last = Mathf.Max(first + 1, Mathf.CeilToInt(layer.Width * .10f));
            for (int x = first; x < Math.Min(layer.Width, last); x++)
            {
                int bottom = layer.Height, upper = -1;
                for (int y = 0; y < layer.Height; y++)
                    if (layer.Pixels[y * layer.Width + x].a >= 128)
                    { bottom = Math.Min(bottom, y); upper = Math.Max(upper, y); }
                if (upper < bottom) continue;
                sum += samples.height - (layer.Y + (bottom + upper + 1) * .5f); columns++;
            }
            top = (columns > 0 ? (float)(sum / columns) : samples.height * .5f) / samples.PixelResolution;
            AutocannonSocketTops[muzzle] = top;
            return top * source.PixelResolution;
        }
        private static bool AutocannonPoint(string barrel, string muzzle, out Vector2 point)
        {
            point = Vector2.zero;
            if (TWLK_NewMuzzleParts.Valid("Autocannon", barrel, muzzle) == null
                || !AutocannonDevice.TryGetValue(muzzle, out var device)) return false;
            int left = AutocannonSocket(barrel) - device.x;
            point = new Vector2(left + device.y - 1, AutocannonBore);
            return true;
        }
        internal static void CompositeAutocannon(ref Color32[] pixels, ref int width, int height,
            string barrel, string muzzle, int rightPixels, int downPixels)
        {
            // A reviewed new cannon visual owns its current-barrel socket.
            // Reuse the extension path; do not apply the old 1024-canvas neck.
            if (TWLK_AutocannonAuthorArt.HasCore(barrel))
            {
                if (TWLK_ExtensionRegistry.Visual("Autocannon", muzzle, barrel) != null)
                    pixels = Composite(pixels, "Autocannon", barrel, muzzle, ref width, height, rightPixels, downPixels);
                return;
            }
            if (TWLK_ExtensionRegistry.Attachment(muzzle) != null)
            {
                pixels = CompositeExtension(pixels, "Autocannon", barrel, muzzle, ref width, height, rightPixels, downPixels);
                return;
            }
            if (!AutocannonPoint(barrel, muzzle, out _)) return;
            if (!AutocannonDevice.TryGetValue(muzzle, out var device)) return;
            int socket = TWLK_AttachmentResolution.Pixels(AutocannonSocket(barrel));
            int left0 = socket - TWLK_AttachmentResolution.Pixels(device.x);
            // Long barrel + suppressor overruns the 1024 author canvas. Expand both
            // sides like the rifle path so the sleeve can sit on each barrel's own tip.
            int oldWidth = width, pad = width / 2;
            int newWidth = width + 2 * pad;
            var output = TWLK_AttachmentPixels.Rent(newWidth * height);
            for (int y = 0; y < height; y++)
                Array.Copy(pixels, y * oldWidth, output, y * newWidth + pad, oldWidth);
            // Caller owns the previous buffer lifetime (original/pixels pair).
            pixels = output;
            width = newWidth;
            int cut = pad + socket;
            // Original tip/device sits in the 22px tube band.
            const int bandTop = 518, bandBottom = 540;
            int top = Math.Max(0, TWLK_AttachmentResolution.Pixels(bandTop)), bottom = Math.Min(height, TWLK_AttachmentResolution.Pixels(bandBottom));
            for (int y = top; y < bottom; y++)
                Array.Clear(pixels, (height - 1 - y) * width + cut, width - cut);
            var texture = TWLK_AutocannonAttachmentGraphics.TextureFor(
                "new-muzzles/" + TWLK_NewMuzzleParts.Texture(muzzle), barrel);
            var layer = texture == null ? null : TWLK_AttachmentPixels.For(texture);
            if (layer == null || layer.Width == 0) return;
            int left = pad + left0 + TWLK_AttachmentResolution.Pixels(rightPixels);
            int spriteTop = Mathf.RoundToInt(AutocannonBore * TWLK_AttachmentResolution.Scale - AutocannonSocketTop(muzzle, texture)) + TWLK_AttachmentResolution.Pixels(downPixels);
            int bottomRow = height - spriteTop - texture.height;
            bool dragCapture = TWLK_AttachmentDragPreview.CapturePart(muzzle, texture, left - pad,
                spriteTop + texture.height - height);
            if (!dragCapture) for (int y = 0; y < layer.Height; y++)
            {
                int ty = bottomRow + layer.Y + y;
                if (ty < 0 || ty >= height) continue;
                int sourceRow = y * layer.Width, targetRow = ty * width;
                for (int x = 0; x < layer.Width; x++)
                {
                    Color32 src = layer.Pixels[sourceRow + x];
                    if (src.a == 0) continue;
                    int tx = left + layer.X + x;
                    if (tx < 0 || tx >= width) continue;
                    int index = targetRow + tx; Color32 dst = pixels[index];
                    if (src.a == 255 || dst.a == 0) { pixels[index] = src; continue; }
                    float a = src.a / 255f, b = (1f - a) * dst.a / 255f, total = a + b;
                    pixels[index] = new Color32((byte)Mathf.RoundToInt((src.r * a + dst.r * b) / total),
                        (byte)Mathf.RoundToInt((src.g * a + dst.g * b) / total),
                        (byte)Mathf.RoundToInt((src.b * a + dst.b * b) / total), (byte)Mathf.RoundToInt(total * 255));
                }
            }
        }
        private static Color32[] CompositeExtension(Color32[] original, string profile, string barrel, string muzzle,
            ref int width, int height, int rightPixels, int downPixels)
        {
            var source = TWLK_ExtensionRegistry.Source(profile, TWLK_ExtensionRegistry.AttachmentToken + muzzle, barrel);
            if (source == null) return original;
            rightPixels = TWLK_AttachmentResolution.Pixels(rightPixels);
            downPixels = TWLK_AttachmentResolution.Pixels(downPixels);
            RemoveNativeDevice(original, profile, barrel, muzzle, width, height);
            ConnectForwardExtension(original, profile, barrel, muzzle, width, height);
            int oldWidth = width;
            width *= TWLK_FieldCommonMuzzles.Supports(profile) && Array.IndexOf(TWLK_NewMuzzleParts.All, muzzle) > 0
                ? TWLK_FieldCommonMuzzles.WidthFactor(profile, muzzle) : 2;
            int pad = (width - oldWidth) / 2;
            var result = TWLK_AttachmentPixels.Rent(width * height);
            for (int y = 0; y < height; y++) Array.Copy(original, y * oldWidth, result, y * width + pad, oldWidth);
            if (TWLK_AttachmentDragPreview.CapturePart(muzzle, source, rightPixels, downPixels)) return result;
            TWLK_AttachmentPixels.Composite(result, width, height, source, downPixels, pad + rightPixels, blend: true);
            // Preserve the recessed fore-end lip. New field devices butt onto
            // the barrel ahead of retained weapon pixels, without body overlap.
            if (profile == "ExtremeStandardPDW" && !TWLK_AuthorWeaponArt.Target(profile) && BarrelKind(barrel) != "Long")
            {
                var visual = TWLK_ExtensionRegistry.Visual(profile, muzzle, barrel);
                int scale = TWLK_AttachmentResolution.Scale;
                if (visual != null) for (int y = 0; y < height; y++)
                {
                    int top = height - 1 - y;
                    if (top >= visual.clearTop * scale && top < (visual.clearTop + visual.clearHeight) * scale) continue;
                    for (int x = Math.Max(0, visual.clearX * scale); x < oldWidth; x++)
                    {
                        Color32 pixel = original[y * oldWidth + x];
                        if (pixel.a != 0) result[y * width + pad + x] = pixel;
                    }
                }
            }
            return result;
        }

        private static void ConnectForwardExtension(Color32[] pixels, string profile, string barrel,
            string muzzle, int width, int height)
        {
            // The short/standard recessed barrel ends behind the fore-end lip.
            // Reuse an intact section of this gun's existing long barrel as the
            // forward adapter. No stretched pixel strip or accessory scaling.
            if (profile != "ExtremeStandardPDW" || TWLK_AuthorWeaponArt.Target(profile) || BarrelKind(barrel) == "Long" ||
                !(muzzle.StartsWith("TWLK_Field_Linearcomp_", StringComparison.Ordinal) ||
                  muzzle.StartsWith("TWLK_Field_Blastshield_", StringComparison.Ordinal) ||
                  muzzle.StartsWith("TWLK_Field_Compactcan_", StringComparison.Ordinal))) return;
            var visual = TWLK_ExtensionRegistry.Visual(profile, muzzle, barrel);
            if (visual == null || visual.clearX < 2) return;
            var tube = TWLK_AttachmentPixels.For(TWLK_BattleRifleAttachmentGraphics.TextureFor(profile, "barrel-long"));
            if (tube == null) return;
            int scale = TWLK_AttachmentResolution.Scale;
            int left = visual.clearX * scale, right = Math.Min(width, visual.anchorX * scale);
            for (int top = Math.Max(0, visual.clearTop * scale); top < Math.Min(height, (visual.clearTop + visual.clearHeight) * scale); top++)
            {
                int row = (height - 1 - top) * width;
                for (int x = left; x < right; x++)
                    if (pixels[row + x].a == 0) pixels[row + x] = tube.At(x, height - 1 - top);
            }
        }

        internal static float WidthFactor(string profile, string muzzle)
        {
            if (TWLK_FieldCommonMuzzles.Supports(profile) && Array.IndexOf(TWLK_NewMuzzleParts.All, muzzle) > 0)
                return TWLK_FieldCommonMuzzles.WidthFactor(profile, muzzle);
            var extension = TWLK_ExtensionRegistry.Attachment(muzzle);
            if (extension != null) return extension.visuals?.Exists(v => v?.profile == profile) == true ? 2f : 1f;
            if (profile == "Autocannon")
                return TWLK_NewMuzzleParts.Valid("Autocannon", muzzle) != null ? 2f : 1f;
            if (TWLK_NewMuzzleParts.Valid(profile, muzzle) == null || !Canvas.TryGetValue(profile, out var canvas)) return 1f;
            return (canvas.x + 2 * ((int)canvas.x / 2)) / canvas.x;
        }
        internal static Color32[] Composite(Color32[] original, string profile, string barrel,
            string muzzle, ref int width, int height, int rightPixels = 0, int downPixels = 0)
        {
            var deviceShift = ReplacementDeviceShift(profile, barrel, muzzle);
            rightPixels += deviceShift.x;
            downPixels += deviceShift.y;
            if (TWLK_ExtensionRegistry.Visual(profile, muzzle, barrel) != null)
                return CompositeExtension(original, profile, barrel, muzzle, ref width, height, rightPixels, downPixels);
            if (!Placement(profile, barrel, muzzle, out var mount, out var size)) return original;
            var texture = TWLK_BattleRifleAttachmentGraphics.TextureFor(profile, "new-muzzles/" + BarrelKind(barrel) + "/" + TWLK_NewMuzzleParts.Texture(muzzle));
            if (texture == null) return original;
            // Cached cropped CPU layer: a per-composite GetPixels32 readback was
            // one of the largest costs of every preview/icon refresh.
            var layer = TWLK_AttachmentPixels.For(texture);
            if (layer == null || layer.Width == 0) return original;
            int oldWidth = width, pad = width / 2;
            width += 2 * pad;
            var output = TWLK_AttachmentPixels.Rent(width * height);
            for (int y = 0; y < height; y++)
            {
                Array.Copy(original, y * oldWidth, output, y * width + pad, oldWidth);
            }
            var placement = Placements[profile + "|" + BarrelKind(barrel) + "|" + muzzle];
            int left = pad + TWLK_AttachmentResolution.Pixels(Mathf.RoundToInt(placement.x) + rightPixels);
            int top = TWLK_AttachmentResolution.Pixels(Mathf.RoundToInt(placement.y) + downPixels);
            int textureHeight = texture.height;
            int bottom = height - top - textureHeight;
            bool dragCapture = TWLK_AttachmentDragPreview.CapturePart(muzzle, texture, left - pad, top + textureHeight - height);
            if (!dragCapture) for (int y = 0; y < layer.Height; y++)
            {
                int ty = bottom + layer.Y + y;
                if (ty < 0 || ty >= height) continue;
                int sourceRow = y * layer.Width, targetRow = ty * width;
                for (int x = 0; x < layer.Width; x++)
                {
                    Color32 src = layer.Pixels[sourceRow + x];
                    if (src.a == 0) continue;
                    int tx = left + layer.X + x;
                    if (tx < 0 || tx >= width) continue;
                    int index = targetRow + tx; Color32 dst = output[index];
                    if (src.a == 255 || dst.a == 0) { output[index] = src; continue; }
                    float a = src.a / 255f, b = (1f - a) * dst.a / 255f, total = a + b;
                    output[index] = new Color32((byte)Mathf.RoundToInt((src.r*a+dst.r*b)/total),
                        (byte)Mathf.RoundToInt((src.g*a+dst.g*b)/total), (byte)Mathf.RoundToInt((src.b*a+dst.b*b)/total), (byte)Mathf.RoundToInt(total*255));
                }
            }
            // The standard PDW's muzzle is recessed above the original fore-end.
            // That intact foreground lip occludes the inserted device, preserving
            // its real depth without erasing the housing or hiding any option.
            if (profile == "ExtremeStandardPDW" && !TWLK_AuthorWeaponArt.Target(profile) && BarrelKind(barrel) != "Long")
            {
                int foregroundBottom = height - TWLK_AttachmentResolution.Pixels(Mathf.RoundToInt(mount.w));
                int foregroundTop = height - TWLK_AttachmentResolution.Pixels(Mathf.RoundToInt(mount.z));
                if (dragCapture) TWLK_AttachmentDragPreview.CaptureForeground(original, oldWidth, width, height,
                    pad, TWLK_AttachmentResolution.Pixels(Mathf.RoundToInt(placement.x)), foregroundBottom, foregroundTop);
                for (int y = 0; y < height; y++)
                {
                    if (y >= foregroundBottom && y < foregroundTop) continue;
                    for (int x = Math.Max(0, TWLK_AttachmentResolution.Pixels(Mathf.RoundToInt(placement.x))); x < oldWidth; x++)
                    {
                        Color32 src = original[y * oldWidth + x];
                        if (src.a == 0) continue;
                        int index = y * width + pad + x;
                        Color32 dst = output[index];
                        float a = src.a / 255f, b = (1f - a) * dst.a / 255f, total = a + b;
                        output[index] = new Color32((byte)Mathf.RoundToInt((src.r*a+dst.r*b)/total),
                            (byte)Mathf.RoundToInt((src.g*a+dst.g*b)/total), (byte)Mathf.RoundToInt((src.b*a+dst.b*b)/total), (byte)Mathf.RoundToInt(total*255));
                    }
                }
            }
            return output;
        }
        internal static void RemoveNativeDevice(Color32[] pixels, string profile, string barrel, string muzzle, int width, int height)
        {
            var replacement = ReplacementDeviceBand(profile, barrel, muzzle);
            if (replacement != null)
            {
                int scale = TWLK_AttachmentResolution.Scale;
                int left = Math.Max(0, Math.Min(width, replacement.clearX * scale));
                for (int top = Math.Max(0, replacement.clearTop * scale);
                    top < Math.Min(height, (replacement.clearTop + replacement.clearHeight) * scale); top++)
                    Array.Clear(pixels, (height - 1 - top) * width + left, width - left);
                return;
            }
            var extension = TWLK_ExtensionRegistry.Visual(profile, muzzle, barrel);
            if (extension != null)
            {
                int scale = TWLK_AttachmentResolution.Scale;
                for (int top = Math.Max(0, extension.clearTop * scale); top < Math.Min(height, (extension.clearTop + extension.clearHeight) * scale); top++)
                {
                    int left = Math.Max(0, extension.clearX * scale), right = Math.Min(width, (extension.clearX + extension.clearWidth) * scale);
                    // RsG50's front-sight block projects ahead of the original
                    // separation plane. Retain the real barrel stub up to the
                    // forward connector instead of clearing a gap behind it.
                    if (profile == "TWLK_Field_SG552Rifle" &&
                        (muzzle.StartsWith("TWLK_Field_Linearcomp_", StringComparison.Ordinal) ||
                         muzzle.StartsWith("TWLK_Field_Blastshield_", StringComparison.Ordinal) ||
                         muzzle.StartsWith("TWLK_Field_Compactcan_", StringComparison.Ordinal)))
                        left = Math.Max(left, Math.Min(width, extension.anchorX * scale));
                    if (right > left) Array.Clear(pixels, (height - 1 - top) * width + left, right - left);
                }
                return;
            }
            if (!Placement(profile, barrel, muzzle, out var mount, out _)) return;
            int cut = Math.Max(0, Math.Min(width, TWLK_AttachmentResolution.Pixels(Mathf.RoundToInt(mount.x))));
            for (int topY = Math.Max(0, TWLK_AttachmentResolution.Pixels(Mathf.RoundToInt(mount.z))); topY < Math.Min(height, TWLK_AttachmentResolution.Pixels(Mathf.RoundToInt(mount.w))); topY++)
                Array.Clear(pixels, (height-1-topY)*width+cut, width-cut);
        }
    }
}
