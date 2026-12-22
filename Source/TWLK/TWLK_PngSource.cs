using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using System.Xml.Linq;
using UnityEngine;

namespace TWLK
{
    internal static class TWLK_PngSource
    {
        sealed class Crop
        {
            internal int SourceWidth, SourceHeight, X, Top, Width, Height;
        }
        static readonly Dictionary<string, Dictionary<string, Crop>> Crops =
            new Dictionary<string, Dictionary<string, Crop>>(StringComparer.OrdinalIgnoreCase);

        static Crop CropFor(string path)
        {
            string root = Path.GetDirectoryName(path);
            while (root != null && !string.Equals(Path.GetFileName(root), "Textures", StringComparison.OrdinalIgnoreCase))
                root = Path.GetDirectoryName(root);
            if (root == null) return null;
            if (!Crops.TryGetValue(root, out var entries))
            {
                entries = new Dictionary<string, Crop>(StringComparer.OrdinalIgnoreCase);
                string metadata = Path.Combine(root, "Things", "Item", "Equipment", "WeaponRanged", "WeaponLayerCrops20261022.xml");
                if (File.Exists(metadata))
                {
                    var document = XDocument.Load(metadata).Root;
                    if ((int?)document?.Attribute("format") != 1) throw new InvalidDataException("Unsupported weapon crop catalog");
                    foreach (var row in document.Elements("image"))
                    {
                        string key = (string)row.Attribute("key");
                        if (!TWLK_ContentAssets.IsContentPath(key)) throw new InvalidDataException("Invalid weapon crop path");
                        var crop = new Crop {
                            SourceWidth = (int)row.Attribute("sourceWidth"), SourceHeight = (int)row.Attribute("sourceHeight"),
                            X = (int)row.Attribute("x"), Top = (int)row.Attribute("top"),
                            Width = (int)row.Attribute("width"), Height = (int)row.Attribute("height") };
                        if (crop.SourceWidth <= 0 || crop.SourceHeight <= 0 || crop.X < 0 || crop.Top < 0
                            || crop.Width <= 0 || crop.Height <= 0
                            || (long)crop.X + crop.Width > (long)crop.SourceWidth + 3
                            || (long)crop.Top + crop.Height > (long)crop.SourceHeight + 3)
                            throw new InvalidDataException("Invalid weapon crop geometry: " + key);
                        entries.Add(key, crop);
                    }
                }
                Crops[root] = entries;
            }
            string relative = path.Substring(root.Length).TrimStart('\\', '/').Replace('\\', '/');
            return entries.TryGetValue(relative, out var result) ? result : null;
        }

        // Decode only stored pixels. Restore the original PNG's coordinate frame
        // before applying its existing declared anchor; no full empty array is made.
        // Width/height remain the original file dimensions for native-detail lookup.
        internal static TWLK_SourceImage DecodedLayer(string path, Color32[] pixels, ref int width, ref int height,
            int anchorX = 0, int anchorTop = 0, int canvasWidth = 0, int canvasHeight = 0)
        {
            var crop = CropFor(path);
            if (crop != null && (width != crop.Width || height != crop.Height))
                throw new InvalidDataException("Weapon crop PNG dimensions differ: " + path);
            var source = TWLK_AttachmentPixels.FromPixels(pixels, width, height);
            var layer = source.Layer;
            bool visible = layer.Width > 0 && layer.Height > 0;
            if (crop != null)
            {
                if (visible) { layer.X += crop.X; layer.Y += crop.SourceHeight - crop.Top - height; }
                width = crop.SourceWidth; height = crop.SourceHeight;
                source.width = layer.SourceWidth = width;
                source.height = layer.SourceHeight = height;
            }
            if (visible && canvasWidth > 0 && canvasHeight > 0 && (width != canvasWidth || height != canvasHeight))
            {
                layer.X += anchorX;
                layer.Y += canvasHeight - anchorTop - height;
            }
            TWLK_SharedAttachmentSources.RegisterAuthorPaint(path,source,width,height,anchorX,anchorTop,canvasWidth,canvasHeight);
            return source;
        }

        private static int Be32(byte[] b, int p) =>
            (b[p] << 24) | (b[p + 1] << 16) | (b[p + 2] << 8) | b[p + 3];

        internal static bool Exists(string path) => File.Exists(path) || TWLK_SharedAttachmentSources.Exists(path);

        internal static bool TryLoad(string path, out int width, out int height, out Color32[] pixels)
        {
            width = height = 0; pixels = null;
            try
            {
                if (TWLK_SharedAttachmentSources.TryLoad(path, out width, out height, out pixels)) return true;
                byte[] file = File.ReadAllBytes(path);
                if (file.Length < 33 || file[0] != 137 || file[1] != 80 || file[2] != 78 || file[3] != 71) return false;
                width = Be32(file, 16); height = Be32(file, 20);
                if (width <= 0 || height <= 0 || file[24] != 8 || file[25] != 6 || file[28] != 0) return false;
                using (var idat = new MemoryStream())
                {
                    int p = 8;
                    while (p + 12 <= file.Length)
                    {
                        int length = Be32(file, p); p += 4;
                        string type = System.Text.Encoding.ASCII.GetString(file, p, 4); p += 4;
                        if (length < 0 || p + length + 4 > file.Length) return false;
                        if (type == "IDAT") idat.Write(file, p, length);
                        p += length + 4;
                        if (type == "IEND") break;
                    }
                    byte[] zlib = idat.ToArray();
                    if (zlib.Length < 6) return false;
                    int stride = checked(width * 4), expected = checked((stride + 1) * height);
                    byte[] raw = new byte[expected];
                    using (var compressed = new MemoryStream(zlib, 2, zlib.Length - 6, false))
                    using (var inflate = new DeflateStream(compressed, CompressionMode.Decompress))
                    {
                        int read = 0;
                        while (read < raw.Length)
                        {
                            int n = inflate.Read(raw, read, raw.Length - read);
                            if (n == 0) break;
                            read += n;
                        }
                        if (read != raw.Length) return false;
                    }
                    pixels = DecodeRows(raw, width, height, stride);
                    RestoreStoredSize(path, ref width, ref height, ref pixels);
                    return true;
                }
            }
            catch { width = height = 0; pixels = null; return false; }
        }

        private static Color32[] DecodeRows(byte[] raw, int width, int height, int stride)
        {
            byte[] prior = new byte[stride], row = new byte[stride];
            var result = new Color32[width * height];
            int source = 0;
            for (int y = 0; y < height; y++)
            {
                int filter = raw[source++];
                for (int x = 0; x < stride; x++)
                {
                    int encoded = raw[source++];
                    int left = x >= 4 ? row[x - 4] : 0;
                    int up = prior[x];
                    int upperLeft = x >= 4 ? prior[x - 4] : 0;
                    int value;
                    switch (filter)
                    {
                        case 0: value = encoded; break;
                        case 1: value = encoded + left; break;
                        case 2: value = encoded + up; break;
                        case 3: value = encoded + ((left + up) >> 1); break;
                        case 4: value = encoded + Paeth(left, up, upperLeft); break;
                        default: throw new InvalidDataException("Unsupported PNG filter " + filter);
                    }
                    row[x] = (byte)value;
                }
                int target = (height - 1 - y) * width;
                for (int x = 0, s = 0; x < width; x++, s += 4)
                    result[target + x] = new Color32(row[s], row[s + 1], row[s + 2], row[s + 3]);
                byte[] swap = prior; prior = row; row = swap;
            }
            return result;
        }

        // Disk size is independent of the established authoring coordinate frame.
        // Resampling is performed only during a source-cache miss. Existing crop,
        // original-detail, attachment and saved-offset coordinates remain intact.
        sealed class StoredSize
        {
            internal int Width, Height, SourceWidth, SourceHeight, X, Top, CropWidth, CropHeight;
        }
        static readonly Dictionary<string, Dictionary<string, StoredSize>> StoredSizes =
            new Dictionary<string, Dictionary<string, StoredSize>>(StringComparer.OrdinalIgnoreCase);

        static StoredSize StoredSizeFor(string path)
        {
            string root = Path.GetDirectoryName(path);
            while (root != null && !string.Equals(Path.GetFileName(root), "Textures", StringComparison.OrdinalIgnoreCase))
                root = Path.GetDirectoryName(root);
            if (root == null) return null;
            if (!StoredSizes.TryGetValue(root, out var entries))
            {
                entries = new Dictionary<string, StoredSize>(StringComparer.OrdinalIgnoreCase);
                string metadata = Path.Combine(root, "Things", "Item", "Equipment", "WeaponRanged", "WeaponStoredSizes20261022.xml");
                if (File.Exists(metadata))
                {
                    var document = XDocument.Load(metadata).Root;
                    int? format = (int?)document?.Attribute("format");
                    if (format != 1 && format != 2) throw new InvalidDataException("Unsupported stored weapon size catalog");
                    foreach (var row in document.Elements("image"))
                    {
                        string key = (string)row.Attribute("key");
                        var value = new StoredSize { Width = (int)row.Attribute("width"), Height = (int)row.Attribute("height"),
                            SourceWidth = (int)row.Attribute("sourceWidth"), SourceHeight = (int)row.Attribute("sourceHeight"),
                            X = (int?)row.Attribute("x") ?? 0, Top = (int?)row.Attribute("top") ?? 0,
                            CropWidth = (int?)row.Attribute("cropWidth") ?? (int)row.Attribute("sourceWidth"),
                            CropHeight = (int?)row.Attribute("cropHeight") ?? (int)row.Attribute("sourceHeight") };
                        if (!TWLK_ContentAssets.IsContentPath(key) || value.Width <= 0 || value.Height <= 0
                            || value.Width > 1024 || value.Height > 1024 || value.SourceWidth <= 0 || value.SourceHeight <= 0
                            || (long)value.SourceWidth * value.SourceHeight > 16L * 1024 * 1024
                            || value.X < 0 || value.Top < 0 || value.CropWidth <= 0 || value.CropHeight <= 0
                            || (long)value.X + value.CropWidth > value.SourceWidth
                            || (long)value.Top + value.CropHeight > value.SourceHeight)
                            throw new InvalidDataException("Invalid stored weapon size: " + key);
                        entries.Add(key, value);
                    }
                }
                StoredSizes.Add(root, entries);
            }
            string relative = path.Substring(root.Length).TrimStart('\\', '/').Replace('\\', '/');
            return entries.TryGetValue(relative, out var result) ? result : null;
        }

        static void RestoreStoredSize(string path, ref int width, ref int height, ref Color32[] pixels)
        {
            var size = StoredSizeFor(path);
            if (size == null || (width == size.SourceWidth && height == size.SourceHeight)) return;
            if (width != size.Width || height != size.Height)
                throw new InvalidDataException("Stored weapon PNG dimensions differ: " + path);
            int w = size.CropWidth, h = size.CropHeight;
            var restored = new Color32[checked(size.SourceWidth * size.SourceHeight)];
            int bottom = size.SourceHeight - size.Top - h;
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                float sx = (x + .5f) * width / w - .5f, sy = (y + .5f) * height / h - .5f;
                int ix = (int)Math.Floor(sx), iy = (int)Math.Floor(sy);
                float fx = sx - ix, fy = sy - iy, a = 0f, r = 0f, g = 0f, b = 0f;
                StoredSample(pixels,width,height,ix,iy,(1-fx)*(1-fy),ref a,ref r,ref g,ref b);
                StoredSample(pixels,width,height,ix+1,iy,fx*(1-fy),ref a,ref r,ref g,ref b);
                StoredSample(pixels,width,height,ix,iy+1,(1-fx)*fy,ref a,ref r,ref g,ref b);
                StoredSample(pixels,width,height,ix+1,iy+1,fx*fy,ref a,ref r,ref g,ref b);
                if (a > 0f) restored[(bottom+y)*size.SourceWidth+size.X+x] = new Color32(StoredByte(r/a),StoredByte(g/a),StoredByte(b/a),StoredByte(a));
            }
            width=size.SourceWidth; height=size.SourceHeight; pixels=restored;
        }
        static void StoredSample(Color32[] pixels,int width,int height,int x,int y,float weight,
            ref float a,ref float r,ref float g,ref float b)
        {
            var p=pixels[Math.Max(0,Math.Min(height-1,y))*width+Math.Max(0,Math.Min(width-1,x))];
            float alpha=p.a*weight; a+=alpha; r+=p.r*alpha; g+=p.g*alpha; b+=p.b*alpha;
        }
        static byte StoredByte(float value) => (byte)Math.Max(0,Math.Min(255,(int)Math.Round(value)));

        private static int Paeth(int a, int b, int c)
        {
            int p = a + b - c, pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
            return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
        }
    }
}
