using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Xml.Linq;
using UnityEngine;

namespace TWLK
{
    // One physical image per model/view. Per-weapon records describe only its
    // pixel coordinate frame. Fixed model dimensions are applied at the logical
    // source boundary, around the existing clamp; saved offsets stay in pixels.
    internal static partial class TWLK_SharedAttachmentSources
    {
        sealed class Source
        {
            internal string Path;
            internal int Width, Height;
        }
        sealed class Placement
        {
            internal Source Source;
            internal int Width, Height;
            internal float Left, Top, PaintWidth, PaintHeight;
            internal float WorldScale = 1f, WorldAnchorX, WorldAnchorY;
            internal int OffsetX;
            internal bool Mirror;
        }
        sealed class Catalog
        {
            internal readonly Dictionary<string, Placement> Images =
                new Dictionary<string, Placement>(StringComparer.OrdinalIgnoreCase);
        }
        sealed class Plane
        {
            internal int Width, Height;
            internal Color32[] Pixels;
        }
        sealed class Samples
        {
            internal readonly List<Plane> Levels = new List<Plane>();
            internal long Bytes;
        }
        static readonly Dictionary<string, Catalog> Catalogs =
            new Dictionary<string, Catalog>(StringComparer.OrdinalIgnoreCase);
        static readonly TWLK_BudgetCache<string, Samples> Sources =
            new TWLK_BudgetCache<string, Samples>(128, 64L * 1024 * 1024, value => value.Bytes);

        // Def.ConfigErrors runs in parallel on 1.7. Publish each catalog once;
        // all readers enter here, so a partially built catalog is never visible.
        [MethodImpl(MethodImplOptions.Synchronized)]
        static Placement Find(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            string root = Path.GetDirectoryName(path);
            while (root != null && !string.Equals(Path.GetFileName(root), "Textures", StringComparison.OrdinalIgnoreCase))
                root = Path.GetDirectoryName(root);
            if (root == null) return null;
            if (!Catalogs.TryGetValue(root, out var catalog))
            {
                catalog = new Catalog();
                string metadata = Path.Combine(root, "Things", "Item", "Equipment", "WeaponRanged", "SharedAttachmentSources20261022.xml");
                if (File.Exists(metadata))
                {
                    var document = XDocument.Load(metadata).Root;
                    if ((int?)document?.Attribute("format") != 1)
                        throw new InvalidDataException("Unsupported shared attachment catalog");
                    var sources = new Dictionary<string, Source>(StringComparer.Ordinal);
                    foreach (var row in document.Elements("source"))
                    {
                        string key = (string)row.Attribute("id"), texture = (string)row.Attribute("texture");
                        int width = (int)row.Attribute("width"), height = (int)row.Attribute("height");
                        if (string.IsNullOrEmpty(key) || !TWLK_ContentAssets.IsContentPath(texture)
                            || width <= 0 || height <= 0 || width > 1024 || height > 1024)
                            throw new InvalidDataException("Invalid shared attachment source");
                        sources.Add(key, new Source { Path = Path.Combine(root, texture.Replace('/', Path.DirectorySeparatorChar)), Width = width, Height = height });
                    }
                    foreach (var row in document.Elements("image"))
                    {
                        string key = (string)row.Attribute("key"), id = (string)row.Attribute("source");
                        if (!TWLK_ContentAssets.IsContentPath(key) || id == null || !sources.TryGetValue(id, out var source))
                            throw new InvalidDataException("Invalid shared attachment image");
                        var placement = new Placement {
                            Source = source, Width = (int)row.Attribute("width"), Height = (int)row.Attribute("height"),
                            Left = (float)row.Attribute("left"), Top = (float)row.Attribute("top"),
                            PaintWidth = (float)row.Attribute("paintWidth"), PaintHeight = (float)row.Attribute("paintHeight"),
                            Mirror = (bool?)row.Attribute("mirror") ?? false,
                            WorldScale = (float?)row.Attribute("worldScale") ?? 1f,
                            WorldAnchorX = (float?)row.Attribute("worldAnchorX") ?? 0f,
                            WorldAnchorY = (float?)row.Attribute("worldAnchorY") ?? 0f,
                            OffsetX = (int?)row.Attribute("offsetX") ?? 0 };
                        if (placement.Width <= 0 || placement.Height <= 0 || placement.PaintWidth <= 0 || placement.PaintHeight <= 0
                            || float.IsNaN(placement.Left) || float.IsNaN(placement.Top) || float.IsNaN(placement.PaintWidth) || float.IsNaN(placement.PaintHeight)
                            || float.IsInfinity(placement.Left) || float.IsInfinity(placement.Top) || float.IsInfinity(placement.PaintWidth) || float.IsInfinity(placement.PaintHeight)
                            || float.IsNaN(placement.WorldScale) || float.IsInfinity(placement.WorldScale) || placement.WorldScale <= 0f
                            || float.IsNaN(placement.WorldAnchorX) || float.IsInfinity(placement.WorldAnchorX)
                            || float.IsNaN(placement.WorldAnchorY) || float.IsInfinity(placement.WorldAnchorY)
                            || (long)placement.Width * placement.Height > 64L * 1024 * 1024)
                            throw new InvalidDataException("Invalid shared attachment placement");
                        catalog.Images.Add(key, placement);
                    }
                }
                Catalogs.Add(root, catalog);
            }
            string relative = path.Substring(root.Length).TrimStart('\\', '/').Replace('\\', '/');
            return catalog.Images.TryGetValue(relative, out var value) ? value : null;
        }

        // Read-only semantic frame; no source pixels, size or metadata change.
        internal static void RegisterAuthorPaint(string path,TWLK_SourceImage source,int width,int height,
            int anchorX,int anchorTop,int canvasWidth,int canvasHeight)
        {
            if(!TWLK_AuthorWeaponContacts.TargetSource(path)||source?.Layer==null||File.Exists(path))return;
            var p=Find(path);if(p==null||width!=p.Width||height!=p.Height)return;
            bool anchored=canvasWidth>0&&canvasHeight>0&&(width!=canvasWidth||height!=canvasHeight);
            float left=(anchored?anchorX:0)+p.Left;
            float bottom=(anchored?canvasHeight-anchorTop-height:0)+height-p.Top-p.PaintHeight;
            TWLK_AuthorWeaponContacts.RegisterPaint(source,Path.GetFileNameWithoutExtension(p.Source.Path),
                p.Source.Width,p.Source.Height,left,bottom,p.PaintWidth,p.PaintHeight,p.Mirror);
        }

        internal static bool Exists(string path)
        {
            var placement = Find(path);
            return placement != null && File.Exists(placement.Source.Path);
        }

        internal static TWLK_SourceImage FixedWorldSize(string path, TWLK_SourceImage source)
        {
            var placement = Find(path);
            if (source == null || placement == null) return source;
            // Cropped legacy files retain their stored height, while Layer uses
            // full-canvas coordinates. Keep the clamp in that same coordinate frame.
            var fitted = TWLK_AttachmentResampling.Around(source, placement.WorldScale,
                placement.WorldAnchorX, source.height - placement.WorldAnchorY);
            return placement.OffsetX == 0 ? fitted : Offset(fitted, placement.OffsetX);
        }

        static TWLK_SourceImage Offset(TWLK_SourceImage source, int right)
        {
            var old = source.Layer;
            var result = new TWLK_SourceImage { width = source.width, height = source.height,
                PixelResolution = source.PixelResolution,
                Layer = new TWLK_AttachmentPixels.Layer { X = old.X + right * source.PixelResolution,
                    Y = old.Y, Width = old.Width, Height = old.Height, Pixels = old.Pixels,
                    SourceWidth = old.SourceWidth, SourceHeight = old.SourceHeight } };
            if (source.NativeResolution != null) result.NativeResolution = Offset(source.NativeResolution, right);
            TWLK_AuthorWeaponContacts.TransformPaint(source,result,1f,right:right*source.PixelResolution);
            return result;
        }

        static Samples Original(Source source)
        {
            if (Sources.TryGetValue(source.Path, out var cached)) return cached;
            if (!TWLK_PngSource.TryLoad(source.Path, out int width, out int height, out var pixels)
                || (width != source.Width && width != ((source.Width+3)&~3))
                || (height != source.Height && height != ((source.Height+3)&~3)))
                throw new InvalidDataException("Shared attachment PNG dimensions differ: " + source.Path);
            // Four-pixel storage padding lives at the right and bottom only.
            // Restore the catalog frame before applying any shared mount coordinates.
            if (width != source.Width || height != source.Height)
            {
                var logical = new Color32[source.Width * source.Height];
                for (int y=0;y<source.Height;y++)
                    Array.Copy(pixels,(height-source.Height+y)*width,logical,y*source.Width,source.Width);
                pixels=logical; width=source.Width; height=source.Height;
            }
            var samples = new Samples();
            var plane = new Plane { Width = width, Height = height, Pixels = pixels };
            samples.Levels.Add(plane); samples.Bytes = pixels.LongLength * 4;
            // Shared mip levels avoid aliasing and repeated large reductions when
            // the same art is sampled onto different weapons' author canvases.
            while (plane.Width > 1 || plane.Height > 1)
            {
                var next = new Plane { Width = Math.Max(1, (plane.Width + 1) / 2), Height = Math.Max(1, (plane.Height + 1) / 2) };
                next.Pixels = new Color32[next.Width * next.Height];
                for (int y = 0; y < next.Height; y++) for (int x = 0; x < next.Width; x++)
                {
                    float red = 0, green = 0, blue = 0, alpha = 0;
                    for (int iy = 0; iy < 2; iy++) for (int ix = 0; ix < 2; ix++)
                        Add(At(plane, x * 2 + ix, y * 2 + iy), .25f, ref red, ref green, ref blue, ref alpha);
                    next.Pixels[y * next.Width + x] = Color(red, green, blue, alpha);
                }
                samples.Levels.Add(next); samples.Bytes += next.Pixels.LongLength * 4; plane = next;
            }
            Sources[source.Path] = samples;
            return samples;
        }

        // Called only on an existing source/composite-cache miss, never per frame.
        // A real physical override keeps priority over the built-in virtual path.
        internal static bool TryLoad(string path, out int width, out int height, out Color32[] pixels)
        {
            width = height = 0; pixels = null;
            if (File.Exists(path)) return false;
            var placement = Find(path);
            if (placement == null) return false;
            var samples = Original(placement.Source);
            var plane = samples.Levels[0];
            for (int i = 1; i < samples.Levels.Count; i++)
            {
                var next = samples.Levels[i];
                if (next.Width < placement.PaintWidth || next.Height < placement.PaintHeight) break;
                plane = next;
            }
            width = placement.Width; height = placement.Height;
            pixels = new Color32[checked(width * height)];
            float bottom = height - placement.Top - placement.PaintHeight;
            int left = Math.Max(0, (int)Math.Floor(placement.Left)), right = Math.Min(width, (int)Math.Ceiling(placement.Left + placement.PaintWidth));
            int start = Math.Max(0, (int)Math.Floor(bottom)), end = Math.Min(height, (int)Math.Ceiling(bottom + placement.PaintHeight));
            for (int y = start; y < end; y++) for (int x = left; x < right; x++)
            {
                float sx = (x - placement.Left + .5f) * plane.Width / placement.PaintWidth - .5f;
                float sy = (y - bottom + .5f) * plane.Height / placement.PaintHeight - .5f;
                if (placement.Mirror) sx = plane.Width - 1 - sx;
                int ix = (int)Math.Floor(sx), iy = (int)Math.Floor(sy);
                float fx = sx - ix, fy = sy - iy, red = 0, green = 0, blue = 0, alpha = 0;
                Add(At(plane, ix, iy), (1-fx)*(1-fy), ref red, ref green, ref blue, ref alpha);
                Add(At(plane, ix+1, iy), fx*(1-fy), ref red, ref green, ref blue, ref alpha);
                Add(At(plane, ix, iy+1), (1-fx)*fy, ref red, ref green, ref blue, ref alpha);
                Add(At(plane, ix+1, iy+1), fx*fy, ref red, ref green, ref blue, ref alpha);
                pixels[y * width + x] = Color(red, green, blue, alpha);
            }
            return true;
        }
        static Color32 At(Plane plane, int x, int y)
            => plane.Pixels[Math.Max(0, Math.Min(plane.Height-1, y))*plane.Width + Math.Max(0, Math.Min(plane.Width-1, x))];
        static void Add(Color32 color, float weight, ref float red, ref float green, ref float blue, ref float alpha)
        { float a = color.a * weight; alpha += a; red += color.r*a; green += color.g*a; blue += color.b*a; }
        static byte Byte(float value) => (byte)Math.Max(0, Math.Min(255, (int)Math.Round(value)));
        static Color32 Color(float red, float green, float blue, float alpha)
            => alpha < 4f ? default(Color32) : new Color32(Byte(red/alpha), Byte(green/alpha), Byte(blue/alpha), Byte(alpha));
    }
}
