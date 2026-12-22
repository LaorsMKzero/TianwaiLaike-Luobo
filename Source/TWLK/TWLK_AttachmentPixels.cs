using System;
using System.Collections.Generic;
using UnityEngine;

namespace TWLK
{
    internal sealed class TWLK_SourceImage
    {
        internal int width, height;
        internal TWLK_AttachmentPixels.Layer Layer;
        internal int PixelResolution = 1;
        internal TWLK_SourceImage NativeResolution;
    }

    // Immutable cropped CPU layers. Source textures remain owned by the graphics
    // loaders; this cache neither destroys them nor changes their filtering.
    internal static class TWLK_AttachmentPixels
    {
        internal sealed class Layer
        {
            internal int X, Y, Width, Height, SourceWidth, SourceHeight;
            internal Color32[] Pixels;
            internal Color32 At(int x, int y) => x < X || y < Y || x >= X + Width || y >= Y + Height
                ? default(Color32) : Pixels[(y - Y) * Width + x - X];
        }
        sealed class Entry
        {
            internal Texture2D Source;
            internal Layer Layer;
            internal LinkedListNode<Entry> Node;
        }
        const long MaxBytes = 64L * 1024 * 1024;
        // The current library needs layers for 23 weapon profiles plus the shared
        // muzzle/sight/grip/laser folders; 192 entries evicted still-used layers.
        const int MaxEntries = 512;
        static readonly Dictionary<Texture2D, Entry> Cache = new Dictionary<Texture2D, Entry>();
        static readonly LinkedList<Entry> Order = new LinkedList<Entry>();
        static long bytes;
        // 裁剪图层的画布锚点（见 TWLK_AttachmentLayerOffsets）。表内坐标是 PIL
        // 左上原点、Y 向下的裁剪块左上角。For() 扫出的 Layer.X/Y 是 Unity 左下
        // 原点的局部框。X 直接相加；Y 必须先换成距画布底边的距离。
        static readonly Dictionary<Texture2D, (int x, int top, int canvasWidth, int canvasHeight)> CanvasAnchors =
            new Dictionary<Texture2D, (int x, int top, int canvasWidth, int canvasHeight)>();
        internal static void RegisterCanvasAnchor(Texture2D source, int x, int top, int canvasWidth, int canvasHeight)
        {
            if (source != null && canvasWidth > 0 && canvasHeight > 0)
                CanvasAnchors[source] = (x, top, canvasWidth, canvasHeight);
        }
        // Exact-length workspaces are returned only after texture upload. Keep a
        // small byte-bounded pool, not one full-size array for every weapon.
        // 2026-09-24：改为最小适配（≥ 所需长度即可复用）。精确匹配 + 80MB 上限时，
        // 大画布枪"机匣 + 加宽枪口"两块共 80.2MB 超限互相挤掉，每次合成都重新分配
        // 27-53MB LOH 数组，放大换枪顿卡。复用更大的缓冲时调用方必须用
        // SetPixels32(0,0,w,h,buf) 块重载上传（超长数组对块重载是合法的）。
        const long MaxBufferBytes = 160L * 1024 * 1024;
        const int MaxBuffers = 8;
        static readonly List<Color32[]> Buffers = new List<Color32[]>();
        static long bufferBytes;
        internal static Color32[] Rent(int length)
        {
            int best = -1;
            for (int i = Buffers.Count - 1; i >= 0; i--)
            {
                int len = Buffers[i].Length;
                if (len == length) { best = i; break; }
                if (len > length && (best < 0 || len < Buffers[best].Length)) best = i;
            }
            if (best >= 0)
            {
                Color32[] buffer = Buffers[best]; Buffers.RemoveAt(best);
                bufferBytes -= (long)buffer.Length * 4;
                Array.Clear(buffer, 0, length); return buffer;
            }
            return new Color32[length];
        }
        internal static void Return(Color32[] buffer)
        {
            if (buffer == null || buffer.LongLength * 4 > MaxBufferBytes) return;
            long size = buffer.LongLength * 4;
            while (Buffers.Count > 0 && (bufferBytes + size > MaxBufferBytes || Buffers.Count >= MaxBuffers))
            { bufferBytes -= Buffers[0].LongLength * 4; Buffers.RemoveAt(0); }
            Buffers.Add(buffer); bufferBytes += size;
        }

        internal static Layer For(Texture2D source)
        {
            if (source == null) return null;
            if (Cache.TryGetValue(source, out Entry entry))
            { Order.Remove(entry.Node); Order.AddLast(entry.Node); return entry.Layer; }
            Color32[] full = source.GetPixels32();
            int w = source.width, h = source.height, left = w, bottom = h, right = -1, top = -1;
            for (int y = 0; y < h; y++) for (int x = 0, row = y * w; x < w; x++)
                if (full[row + x].a != 0)
                { if (x < left) left = x; if (x > right) right = x; if (y < bottom) bottom = y; top = y; }
            var layer = new Layer { SourceWidth = w, SourceHeight = h };
            if (right >= left)
            {
                layer.X = left; layer.Y = bottom; layer.Width = right - left + 1; layer.Height = top - bottom + 1;
                // 裁剪图层：局部框平移回原画布。表内 Y 是距顶边的距离。
                if (CanvasAnchors.TryGetValue(source, out var anchor)
                    && (w != anchor.canvasWidth || h != anchor.canvasHeight))
                {
                    layer.X += anchor.x;
                    layer.Y += anchor.canvasHeight - anchor.top - h;
                }
                layer.Pixels = new Color32[layer.Width * layer.Height];
                for (int y = 0; y < layer.Height; y++)
                    Array.Copy(full, (bottom + y) * w + left, layer.Pixels, y * layer.Width, layer.Width);
            }
            else layer.Pixels = Array.Empty<Color32>();
            long size = layer.Pixels.LongLength * 4;
            if (size > MaxBytes) return layer;
            while (Order.Count > 0 && (bytes + size > MaxBytes || Cache.Count >= MaxEntries))
            {
                Entry old = Order.First.Value; Order.RemoveFirst(); Cache.Remove(old.Source);
                bytes -= old.Layer.Pixels.LongLength * 4;
            }
            entry = new Entry { Source = source, Layer = layer }; entry.Node = Order.AddLast(entry);
            Cache.Add(source, entry); bytes += size;
            return layer;
        }

        internal static Layer For(TWLK_SourceImage source) => source?.Layer;

        internal static TWLK_SourceImage FromPixels(Color32[] full, int w, int h,
            int anchorX = 0, int anchorTop = 0, int canvasWidth = 0, int canvasHeight = 0)
        {
            int left = w, bottom = h, right = -1, top = -1;
            for (int y = 0; y < h; y++) for (int x = 0, row = y * w; x < w; x++)
                if (full[row + x].a != 0)
                { if (x < left) left = x; if (x > right) right = x; if (y < bottom) bottom = y; top = y; }
            var layer = new Layer { SourceWidth = w, SourceHeight = h };
            if (right >= left)
            {
                layer.X = left; layer.Y = bottom; layer.Width = right - left + 1; layer.Height = top - bottom + 1;
                if (canvasWidth > 0 && canvasHeight > 0 && (w != canvasWidth || h != canvasHeight))
                { layer.X += anchorX; layer.Y += canvasHeight - anchorTop - h; }
                layer.Pixels = new Color32[layer.Width * layer.Height];
                for (int y = 0; y < layer.Height; y++)
                    Array.Copy(full, (bottom + y) * w + left, layer.Pixels, y * layer.Width, layer.Width);
            }
            else layer.Pixels = Array.Empty<Color32>();
            return new TWLK_SourceImage { width = w, height = h, Layer = layer };
        }

        internal static void Composite(Color32[] target, int width, int height, Texture2D texture,
            int down = 0, int right = 0, bool blend = false)
        {
            Layer layer = For(texture); if (layer == null) return;
            int left = Math.Max(0, layer.X + right), endX = Math.Min(width, layer.X + right + layer.Width);
            int bottom = Math.Max(0, layer.Y - down), endY = Math.Min(height, layer.Y - down + layer.Height);
            for (int y = bottom; y < endY; y++)
            {
                int src = (y + down - layer.Y) * layer.Width + left - right - layer.X;
                int dst = y * width + left;
                for (int x = left; x < endX; x++, src++, dst++)
                {
                    Color32 s = layer.Pixels[src]; if (s.a == 0) continue;
                    Color32 d = target[dst];
                    if (s.a == 255 || d.a == 0) { target[dst] = s; continue; }
                    // Structural masks partition a single opaque weapon. Their
                    // separately filtered edges carry coverage, not translucency:
                    // a faint receiver sample must never erase a solid barrel or
                    // magazine already in the buffer. Keep foreground ownership
                    // when coverage overlaps; add complementary edge coverage.
                    float a = s.a / 255f, back = blend ? (1f - a) * d.a / 255f
                        : Math.Min(d.a, 255 - s.a) / 255f, total = a + back;
                    target[dst] = new Color32((byte)Mathf.RoundToInt((s.r * a + d.r * back) / total),
                        (byte)Mathf.RoundToInt((s.g * a + d.g * back) / total),
                        (byte)Mathf.RoundToInt((s.b * a + d.b * back) / total), (byte)Mathf.RoundToInt(total * 255));
                }
            }
        }
        internal static void Composite(Color32[] target, int width, int height, TWLK_SourceImage texture,
            int down = 0, int right = 0, bool blend = false, float alphaMultiplier = 1f)
        {
            Layer layer = For(texture); if (layer == null) return;
            CompositeLayer(target, width, height, layer, down, right, blend, alphaMultiplier);
        }
        private static void CompositeLayer(Color32[] target, int width, int height, Layer layer,
            int down, int right, bool blend, float alphaMultiplier)
        {
            int left = Math.Max(0, layer.X + right), endX = Math.Min(width, layer.X + right + layer.Width);
            int bottom = Math.Max(0, layer.Y - down), endY = Math.Min(height, layer.Y - down + layer.Height);
            for (int y = bottom; y < endY; y++)
            {
                int src = (y + down - layer.Y) * layer.Width + left - right - layer.X, dst = y * width + left;
                for (int x = left; x < endX; x++, src++, dst++)
                {
                    Color32 s = layer.Pixels[src];
                    if (alphaMultiplier < 1f)
                        s.a = (byte)Mathf.RoundToInt(s.a * alphaMultiplier);
                    if (s.a == 0) continue;
                    Color32 d = target[dst];
                    if (s.a == 255 || d.a == 0) { target[dst] = s; continue; }
                    // Explicitly translucent preview parts retain source-over.
                    // Opaque structural layers preserve partition coverage just
                    // like the Texture2D overload above.
                    float a = s.a / 255f, back = blend || alphaMultiplier < 1f
                        ? (1f - a) * d.a / 255f : Math.Min(d.a, 255 - s.a) / 255f, total = a + back;
                    target[dst] = new Color32((byte)Mathf.RoundToInt((s.r * a + d.r * back) / total),
                        (byte)Mathf.RoundToInt((s.g * a + d.g * back) / total),
                        (byte)Mathf.RoundToInt((s.b * a + d.b * back) / total), (byte)Mathf.RoundToInt(total * 255));
                }
            }
        }

        internal struct Stamp
        {
            internal Layer Layer;
            internal int Left, Bottom, Width, Height;
            internal bool Flip, Scaled;
            internal RectInt Bounds
            {
                get
                {
                    if (Layer == null || Layer.Width == 0) return new RectInt();
                    return Scaled ? new RectInt(Left, Bottom, Width, Height)
                        : new RectInt(Left + Layer.X, Bottom + Layer.Y, Layer.Width, Layer.Height);
                }
            }
            internal byte Alpha(int x, int y)
            {
                if (Layer == null) return 0;
                x -= Left; y -= Bottom;
                if (Scaled)
                {
                    if (x < 0 || y < 0 || x >= Width || y >= Height) return 0;
                    x = Mathf.Clamp(Mathf.FloorToInt(x * Layer.SourceWidth / (float)Width), 0, Layer.SourceWidth - 1);
                    y = Mathf.Clamp(Mathf.FloorToInt(y * Layer.SourceHeight / (float)Height), 0, Layer.SourceHeight - 1);
                    if (Flip) y = Layer.SourceHeight - 1 - y;
                }
                return Layer.At(x, y).a;
            }
        }
        internal static Stamp Part(Texture2D texture, int right, int down)
            => new Stamp { Layer = For(texture), Left = right, Bottom = -down };
        internal static Stamp Part(TWLK_SourceImage texture, int right, int down)
            => new Stamp { Layer = For(texture), Left = right, Bottom = -down };
        internal static Stamp Rail(string profile, TWLK_AdjustableAttachment slot, TWLK_RailChoice rail,
            string barrel, string special, int canvasHeight, int right, int down)
        {
            if (rail == TWLK_RailChoice.Native || (slot == TWLK_AdjustableAttachment.Laser
                && TWLK_CommonParts.IsSideLaser(special) && TWLK_AttachmentRailMetadata.HasNative(profile, slot, barrel, special))) return default(Stamp);
            if (!TWLK_AttachmentRailMetadata.Placement(profile, slot, rail, barrel, special,
                out int x, out int y, out int w, out int h, out bool flip) || w <= 0 || h <= 0) return default(Stamp);
            int scale = TWLK_AttachmentResolution.Scale;
            x *= scale; y *= scale; w *= scale; h *= scale; right *= scale; down *= scale;
            string file = rail == TWLK_RailChoice.Rail1 ? "rail1" : rail == TWLK_RailChoice.Rail5 ? "rail5" : rail == TWLK_RailChoice.Rail2 ? "rail2" : "rail4";
            return new Stamp { Layer = For(TWLK_BattleRifleAttachmentGraphics.TextureFor("CommonRails20260920", file)),
                Left = x + right, Bottom = canvasHeight - y - down - h, Width = w, Height = h, Flip = flip, Scaled = true };
        }
        static RectInt Union(RectInt a, RectInt b)
        {
            if (a.width == 0 || a.height == 0) return b;
            if (b.width == 0 || b.height == 0) return a;
            int x = Math.Min(a.xMin, b.xMin), y = Math.Min(a.yMin, b.yMin);
            return new RectInt(x, y, Math.Max(a.xMax, b.xMax) - x, Math.Max(a.yMax, b.yMax) - y);
        }
        static byte Alpha(Stamp rail, Stamp part, int x, int y)
        {
            byte back = rail.Alpha(x, y), front = part.Alpha(x, y);
            if (front == 0) return back;
            if (front == 255 || back == 0) return front;
            float a = front / 255f, b = (1f - a) * back / 255f;
            return (byte)Mathf.RoundToInt((a + b) * 255);
        }
        internal static bool Overlap(Stamp railA, Stamp partA, Stamp railB, Stamp partB, int width, int height)
        {
            RectInt a = Union(railA.Bounds, partA.Bounds), b = Union(railB.Bounds, partB.Bounds);
            int left = Math.Max(0, Math.Max(a.xMin, b.xMin)), right = Math.Min(width, Math.Min(a.xMax, b.xMax));
            int bottom = Math.Max(0, Math.Max(a.yMin, b.yMin)), top = Math.Min(height, Math.Min(a.yMax, b.yMax));
            for (int y = bottom; y < top; y++) for (int x = left; x < right; x++)
                if (Alpha(railA, partA, x, y) > 16 && Alpha(railB, partB, x, y) > 16) return true;
            return false;
        }
    }
}
