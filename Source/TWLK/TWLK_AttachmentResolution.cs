// Explicit common-size bridge v1.
using System;
using System.Collections.Generic;
using System.IO;
using System.Xml.Linq;
using UnityEngine;
using Verse;

namespace TWLK
{
    // Texture pixels can exceed author-canvas units. Persisted offsets, sockets,
    // draw sizes and public extension coordinates always stay in author units.
    internal static class TWLK_AttachmentResolution
    {
        [ThreadStatic] private static int active;
        internal static int Scale => Math.Max(1, active);
        internal static int Pixels(int units) => units * Scale;
        sealed class Resampled
        {
            internal TWLK_SourceImage Image;
            internal long Bytes;
        }
        static readonly TWLK_BudgetCache<(TWLK_SourceImage source, int scale), Resampled> Enlarged =
            new TWLK_BudgetCache<(TWLK_SourceImage source, int scale), Resampled>(192, 96L * 1024 * 1024, item => item.Bytes);

        sealed class Scope : IDisposable
        {
            readonly int before;
            internal Scope(int scale) { before = active; active = scale; }
            public void Dispose() { active = before; }
        }
        internal static IDisposable Enter(int scale) => new Scope(scale);
        static readonly Dictionary<string, int> ProfileDensities = new Dictionary<string, int>(StringComparer.Ordinal);
        internal static int Desired(string profile, string barrel)
        {
            int declared = Mathf.Clamp(TWLK_ExtensionRegistry.Visual(profile, barrel, barrel)?.textureResolution ?? 1, 1, 4);
            if (declared > 1 || string.IsNullOrEmpty(profile)) return declared;
            if (ProfileDensities.TryGetValue(profile, out int cachedDensity)) return cachedDensity;
            var pack = TWLK_ExtensionRegistry.WeaponProfile(profile)?.modContentPack
                ?? TWLK_BattleRifleAttachmentGraphics.ResolveModRoot();
            var catalog = pack == null ? null : Originals(Path.Combine(pack.RootDir, "Textures"));
            int result = catalog != null && catalog.Profiles.TryGetValue(profile, out int density) ? density : declared;
            ProfileDensities[profile] = result;
            return result;
        }

        // Preview-only density: small author canvases need enough pixels for the
        // 400% zoom. Large canvases already contain that detail. World textures
        // keep their existing density and all saved coordinates remain logical.
        internal static int Preview(string profile, string barrel)
        {
            if (!TWLK_MuzzleAttachments.CanvasSize(profile, out int width, out int height)) return Desired(profile, barrel);
            int scale = Math.Max(1, Math.Min(4, 4096 / Math.Max(width, height)));
            return Math.Max(Desired(profile, barrel), scale);
        }

        sealed class OriginalEntry
        {
            internal string Texture;
            internal int Density, RawWidth, RawHeight, X, Top, Width, Height;
        }
        sealed class OriginalCatalog
        {
            internal readonly Dictionary<string, OriginalEntry> Layers = new Dictionary<string, OriginalEntry>(StringComparer.OrdinalIgnoreCase);
            internal readonly Dictionary<string, int> Profiles = new Dictionary<string, int>(StringComparer.Ordinal);
        }
        static readonly Dictionary<string, OriginalCatalog> OriginalCatalogs = new Dictionary<string, OriginalCatalog>(StringComparer.OrdinalIgnoreCase);

        static OriginalCatalog Originals(string textureRoot)
        {
            if (OriginalCatalogs.TryGetValue(textureRoot, out var catalog)) return catalog;
            catalog = new OriginalCatalog();
            string path = Path.Combine(textureRoot, "Things", "Item", "Equipment", "WeaponRanged", "WeaponTextureDetail20261022.xml");
            if (File.Exists(path))
            {
                var root = XDocument.Load(path).Root;
                if ((int?)root?.Attribute("format") == 1)
                {
                    foreach (var row in root.Elements("profile"))
                        catalog.Profiles[(string)row.Attribute("key")] = Mathf.Clamp((int)row.Attribute("density"), 1, 4);
                    foreach (var row in root.Elements("layer"))
                    {
                        string key = (string)row.Attribute("key"), native = (string)row.Attribute("texture");
                        if (!TWLK_ContentAssets.IsContentPath(key) || !TWLK_ContentAssets.IsContentPath(native)) continue;
                        catalog.Layers[key] = new OriginalEntry {
                            Texture = native, Density = Mathf.Clamp((int)row.Attribute("density"), 2, 4),
                            RawWidth = (int)row.Attribute("rawWidth"), RawHeight = (int)row.Attribute("rawHeight"),
                            X = (int)row.Attribute("x"), Top = (int)row.Attribute("top"),
                            Width = (int)row.Attribute("width"), Height = (int)row.Attribute("height") };
                    }
                }
            }
            OriginalCatalogs[textureRoot] = catalog;
            return catalog;
        }

        // Retain original samples alongside the unchanged logical layer. Local
        // crop offsets are relative to the PNG, while the caller owns its current
        // barrel-specific anchor and canvas. No old registration table is replayed.
        internal static void AttachOriginal(string path, TWLK_SourceImage source,
            int rawWidth, int rawHeight, int anchorX, int anchorTop, int canvasWidth, int canvasHeight)
        {
            if (source?.Layer == null || source.NativeResolution != null) return;
            string textureRoot = Path.GetDirectoryName(path);
            while (textureRoot != null && !string.Equals(Path.GetFileName(textureRoot), "Textures", StringComparison.OrdinalIgnoreCase))
                textureRoot = Path.GetDirectoryName(textureRoot);
            if (textureRoot == null) return;
            string key = path.Substring(textureRoot.Length).TrimStart('\\', '/').Replace('\\', '/');
            var catalog = Originals(textureRoot);
            if (!catalog.Layers.TryGetValue(key, out var entry) || entry.RawWidth != rawWidth || entry.RawHeight != rawHeight) return;
            string nativePath = Path.Combine(textureRoot, entry.Texture.Replace('/', Path.DirectorySeparatorChar));
            if (!TWLK_PngSource.TryLoad(nativePath, out int width, out int height, out var pixels)
                || width != entry.Width || height != entry.Height) return;
            int density = entry.Density;
            if (canvasWidth <= 0 || canvasHeight <= 0) { canvasWidth = rawWidth; canvasHeight = rawHeight; }
            if (rawWidth == canvasWidth && rawHeight == canvasHeight) { anchorX = 0; anchorTop = 0; }
            var native = TWLK_AttachmentPixels.FromPixels(pixels, width, height,
                anchorX * density + entry.X, anchorTop * density + entry.Top,
                canvasWidth * density, canvasHeight * density);
            native.width = source.width * density;
            native.height = source.height * density;
            native.PixelResolution = density;
            source.NativeResolution = native;
        }

        sealed class DetailMount
        {
            internal int X, Top, Width, Height, LogicalWidth, LogicalHeight;
        }
        static readonly Dictionary<string, Dictionary<string, DetailMount>> DetailMounts =
            new Dictionary<string, Dictionary<string, DetailMount>>(StringComparer.OrdinalIgnoreCase);

        static DetailMount Detail(string path, string key)
        {
            if (!DetailMounts.TryGetValue(path, out var entries))
            {
                entries = new Dictionary<string, DetailMount>(StringComparer.Ordinal);
                if (File.Exists(path))
                {
                    var root = XDocument.Load(path).Root;
                    if ((int?)root?.Attribute("density") == 4)
                        foreach (var row in root.Elements("layer")) entries[(string)row.Attribute("key")] = new DetailMount {
                            X = (int)row.Attribute("x"), Top = (int)row.Attribute("top"),
                            Width = (int)row.Attribute("width"), Height = (int)row.Attribute("height"),
                            LogicalWidth = (int)row.Attribute("logicalWidth"), LogicalHeight = (int)row.Attribute("logicalHeight") };
                }
                DetailMounts[path] = entries;
            }
            return entries.TryGetValue(key, out var mount) ? mount : null;
        }

        internal static void AttachDetail(string folder, string file, string legacyPath, TWLK_SourceImage source)
        {
            if (source == null || file == null || !file.StartsWith("new-parts/laser", StringComparison.Ordinal)) return;
            string directory = Path.GetDirectoryName(Path.GetDirectoryName(legacyPath));
            string path = Path.Combine(directory, "new-parts-hd", Path.GetFileName(legacyPath));
            if (!TWLK_PngSource.Exists(path) || !TWLK_CommonAttachmentWorldSize.DecodeCanvas(folder, file, out int width, out int height)) return;
            var mount = Detail(Path.Combine(Path.GetDirectoryName(directory), "CommonLaserDetail20261022.xml"), folder + "/" + file);
            if (mount == null || mount.LogicalWidth != source.width || mount.LogicalHeight != source.height) return;
            if (!TWLK_PngSource.TryLoad(path, out int w, out int h, out Color32[] pixels)) return;
            // Cropped native-pixel mounts keep the original canvas registration
            // without loading hundreds of large transparent field canvases.
            if (w != mount.Width || h != mount.Height) return;
            var native = TWLK_AttachmentPixels.FromPixels(pixels, w, h, mount.X, mount.Top, width * 4, height * 4);
            native.width = source.width * 4;
            native.height = source.height * 4;
            native.PixelResolution = 4;
            source.NativeResolution = native;
        }

        internal static TWLK_SourceImage For(TWLK_SourceImage source)
        {
            TWLK_AuthorWeaponContacts.EnsureNativePaint(source);
            if (source == null || Scale == 1) return source;
            if (source.NativeResolution?.PixelResolution == Scale) return source.NativeResolution;
            var key = (source, Scale);
            if (Enlarged.TryGetValue(key, out var cached)) return cached.Image;
            // Resample the retained native artwork, never a discarded-detail
            // logical copy (including native x4 art on existing x3 barrels).
            var native = source.NativeResolution ?? source;
            var result = Resize(native, Scale / (float)native.PixelResolution);
            // Count the retained source array as well as the derived samples;
            // the cache key must not keep an unbudgeted native layer alive.
            result.NativeResolution = native;
            long bytes = TWLK_BudgetCache<TWLK_SourceImage, TWLK_SourceImage>.SourceBytes(result);
            if (!ReferenceEquals(source.Layer.Pixels, native.Layer.Pixels))
                bytes += source.Layer.Pixels.LongLength * 4;
            Enlarged[key] = new Resampled { Image = result, Bytes = bytes };
            return result;
        }

        internal static TWLK_SourceImage Logical(TWLK_SourceImage native, int scale)
        {
            native.PixelResolution = scale;
            var result = Resize(native, 1f / scale);
            result.NativeResolution = native;
            return result;
        }

        // Premultiplied interpolation avoids white/black fringes at transparent
        // edges. Integer reductions average covered samples instead of choosing
        // four distant source pixels from an entire downsampled detail.
        internal static TWLK_SourceImage Resize(TWLK_SourceImage source, float factor)
        {
            var a = source.Layer;
            int left = Mathf.FloorToInt(a.X * factor), bottom = Mathf.FloorToInt(a.Y * factor);
            int width = Mathf.CeilToInt((a.X + a.Width) * factor) - left;
            int height = Mathf.CeilToInt((a.Y + a.Height) * factor) - bottom;
            var pixels = new Color32[Math.Max(0, width * height)];
            int samples = factor < 1f ? Mathf.RoundToInt(1f / factor) : 1;
            for (int y = 0; y < height; y++) for (int x = 0; x < width; x++)
            {
                float red = 0, green = 0, blue = 0, alpha = 0;
                if (samples > 1)
                {
                    int sx = Mathf.RoundToInt((left + x) / factor), sy = Mathf.RoundToInt((bottom + y) / factor);
                    for (int iy = 0; iy < samples; iy++) for (int ix = 0; ix < samples; ix++)
                        Add(a.At(sx + ix, sy + iy), 1f / (samples * samples), ref red, ref green, ref blue, ref alpha);
                }
                else
                {
                    float sx = (left + x + .5f) / factor - .5f, sy = (bottom + y + .5f) / factor - .5f;
                    int ix = Mathf.FloorToInt(sx), iy = Mathf.FloorToInt(sy);
                    float fx = sx - ix, fy = sy - iy;
                    Add(a.At(ix, iy), (1-fx)*(1-fy), ref red, ref green, ref blue, ref alpha);
                    Add(a.At(ix+1, iy), fx*(1-fy), ref red, ref green, ref blue, ref alpha);
                    Add(a.At(ix, iy+1), (1-fx)*fy, ref red, ref green, ref blue, ref alpha);
                    Add(a.At(ix+1, iy+1), fx*fy, ref red, ref green, ref blue, ref alpha);
                }
                if (alpha > 0f) pixels[y * width + x] = new Color32(Byte(red / alpha), Byte(green / alpha), Byte(blue / alpha), Byte(alpha));
            }
            var result = new TWLK_SourceImage {
                width = Mathf.RoundToInt(source.width * factor), height = Mathf.RoundToInt(source.height * factor),
                PixelResolution = Math.Max(1, Mathf.RoundToInt(source.PixelResolution * factor)),
                Layer = new TWLK_AttachmentPixels.Layer { X = left, Y = bottom, Width = width, Height = height,
                    SourceWidth = Mathf.RoundToInt(a.SourceWidth * factor), SourceHeight = Mathf.RoundToInt(a.SourceHeight * factor), Pixels = pixels }
            };
            TWLK_AuthorWeaponContacts.TransformPaint(source,result,factor);
            return result;
        }
        static byte Byte(float value) => (byte)Mathf.Clamp(Mathf.RoundToInt(value), 0, 255);
        static void Add(Color32 c, float weight, ref float r, ref float g, ref float b, ref float a)
        { float w = c.a * weight; r += c.r*w; g += c.g*w; b += c.b*w; a += w; }
    }
}
