using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using Verse;

namespace TWLK.FA
{
    [StaticConstructorOnStartup]
    internal static class Artwork
    {
        internal const string Prefix = "TWLK_FA/";
        // palettes/textures 的写入（Prepare）与读取（WithSkin）都可能
        // 发生在并行渲染阶段，用并发字典避免惰性填充期间的并发读写损坏。
        private static readonly ConcurrentDictionary<string, Texture2D> textures = new ConcurrentDictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, Color32[]> layers = new Dictionary<string, Color32[]>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, Color32[]> heads = new Dictionary<string, Color32[]>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, Color32[]> backgrounds = new Dictionary<string, Color32[]>(StringComparer.OrdinalIgnoreCase);
        private static readonly ConcurrentDictionary<string, Dictionary<string, Graphic>> palettes = new ConcurrentDictionary<string, Dictionary<string, Graphic>>();
        internal const int CropWidth = 256, CropHeight = 128;
        internal static readonly Graphic[,] Gazes = new Graphic[5, 5];
        internal static readonly Graphic[,] HalfGazes = new Graphic[5, 5], LoveGazes = new Graphic[5, 5], SoftGazes = new Graphic[5, 5];
        private static readonly Dictionary<string, Graphic> named = new Dictionary<string, Graphic>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, Graphic> ownedByPath = new Dictionary<string, Graphic>(StringComparer.OrdinalIgnoreCase);
        // 每帧热路径（脸层 GetGraphic）用两层字典免拼接查询；named 的整路径索引
        // 只在加载期与低频路径使用。
        private static readonly Dictionary<string, Dictionary<string, Graphic>> namedByLayer =
            new Dictionary<string, Dictionary<string, Graphic>>(StringComparer.OrdinalIgnoreCase);
        internal static readonly string[] VaporNames = Enumerable.Range(0, 12).Select(i => "f" + i.ToString("00")).ToArray();
        internal static Graphic Sclera, HalfSclera, SoftSclera, ClosedLid, HalfLid, SoftLid;
        internal static bool Ready { get; private set; }

        internal static void Load(Harmony harmony)
        {
            string folder = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(typeof(Artwork).Assembly.Location), "..", "RawTextures"));
            foreach (string file in Directory.GetFiles(Path.Combine(folder, "TWLK_FA"), "*.png", SearchOption.AllDirectories))
            {
                string key = file.Substring(folder.Length + 1).Replace('\\', '/');
                key = key.Substring(0, key.Length - 4);
                var texture = new Texture2D(2, 2, TextureFormat.RGBA32, true);
                if (!ImageConversion.LoadImage(texture, File.ReadAllBytes(file), false)) throw new InvalidDataException(file);
                bool isHead = key.StartsWith(Prefix + "Head/", StringComparison.OrdinalIgnoreCase);
                Color32[] source = texture.GetPixels32();
                ValidateInput(key, texture.width, texture.height, source, isHead);
                if (isHead) heads[key.EndsWith("_south", StringComparison.OrdinalIgnoreCase) ? "south"
                    : key.EndsWith("_east", StringComparison.OrdinalIgnoreCase) ? "east" : "north"] = Crop(source);
                else
                {
                    if (texture.width == 1024)
                    {
                        Color32[] cropped = Crop(source);
                        UnityEngine.Object.Destroy(texture);
                        texture = new Texture2D(CropWidth, CropHeight, TextureFormat.RGBA32, true);
                        texture.SetPixels32(cropped);
                        source = cropped;
                    }
                    layers.Add(key, source);
                }
                texture.name = key;
                texture.wrapMode = TextureWrapMode.Clamp;
                texture.filterMode = FilterMode.Trilinear;
                texture.anisoLevel = 2;
                BuildMipmaps(texture);
                texture.Apply(false, true);
                textures.TryAdd(key, texture);
            }
            Validate();
            foreach (string key in layers.Keys.Where(UsesSkin)) backgrounds.Add(key, BackgroundFor(key));
            // 2026-11-05: 1.7 运行时对引用类型泛型实例共享同一份实现，patch
            // ContentFinder<Texture2D>.Get 会让 ContentFinder<AudioClip>.Get 也走
            // Texture2D 分支，导致全局音效解析失败（所有 SoundDef 报 "Clip not found"）。
            // FA 纹理已由 OwnedFaceGraphic 直接读取内存缓存，这里不再注册前缀。
            for (int y = 0; y < 5; y++)
            for (int x = 0; x < 5; x++)
            {
                Gazes[x, y] = GraphicAt("Gaze/Unisex/g" + x + y);
                HalfGazes[x, y] = GraphicAt("Gaze/Unisex/h" + x + y);
                LoveGazes[x, y] = GraphicAt("Gaze/Unisex/l" + x + y);
                SoftGazes[x, y] = GraphicAt("Gaze/Unisex/s" + x + y);
            }
            foreach (string path in layers.Keys.Select(key => key.Substring(Prefix.Length, key.LastIndexOf('_') - Prefix.Length)).Distinct())
            {
                Graphic graphic = GraphicAt(path);
                named.Add(path, graphic);
                ownedByPath.Add(Prefix + path, graphic);
            }
            foreach (var entry in named)
            {
                // path 形如 "Mouth/Unisex/normal"；按 (层, 状态) 建免拼接索引。
                int separator = entry.Key.IndexOf('/');
                int unisex = entry.Key.IndexOf("/Unisex/", StringComparison.OrdinalIgnoreCase);
                if (separator <= 0 || unisex < 0) continue;
                string layer = entry.Key.Substring(0, separator);
                string state = entry.Key.Substring(unisex + "/Unisex/".Length);
                if (!namedByLayer.TryGetValue(layer, out var byState))
                    namedByLayer[layer] = byState = new Dictionary<string, Graphic>(StringComparer.OrdinalIgnoreCase);
                byState[state] = entry.Value;
            }
            Sclera = GraphicAt("Sclera/Unisex/normal");
            HalfSclera = GraphicAt("Sclera/Unisex/half");
            SoftSclera = GraphicAt("Sclera/Unisex/soft");
            ClosedLid = GraphicAt("Lid/Unisex/close");
            HalfLid = GraphicAt("Lid/Unisex/half");
            SoftLid = GraphicAt("Lid/Unisex/soft");
            Ready = true;
            Log.Message("[TWLK/FA] Loaded " + textures.Count + " owned RGBA textures; author contour preserved, silver features independent of skin, alpha-weighted mipmaps.");
        }

        // All facial strokes fit the author canvas rectangle (384,416,256,128).
        // Unity pixel rows start at the bottom, so the first stored row is 480.
        private static Color32[] Crop(Color32[] source)
        {
            var result = new Color32[CropWidth * CropHeight];
            for (int y = 0; y < CropHeight; y++) Array.Copy(source, (480 + y) * 1024 + 384, result, y * CropWidth, CropWidth);
            return result;
        }

        private static void ValidateInput(string key, int width, int height, Color32[] source, bool isHead)
        {
            bool gaze = key.StartsWith(Prefix + "Gaze/", StringComparison.OrdinalIgnoreCase);
            if (width != (gaze ? CropWidth : 1024) || height != (gaze ? CropHeight : 1024))
                throw new InvalidDataException("Incorrect author canvas dimensions: " + key);
            if (isHead || gaze) return;
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                if (source[y * width + x].a > 0 && (x < 384 || x >= 640 || y < 480 || y >= 608))
                    throw new InvalidDataException("Facial stroke would be lost outside the fixed crop: " + key);
        }

        private static Color32[] BackgroundFor(string key)
        {
            string direction = key.EndsWith("_south", StringComparison.OrdinalIgnoreCase) ? "south" : "east";
            return (Color32[])heads[direction].Clone();
        }

        private static string PaletteKey(Pawn pawn, out Color skin, out bool recolor)
        {
            Color32 color = pawn.story.SkinColor;
            skin = color;
            recolor = ShaderUtility.GetSkinShader(pawn) == ShaderDatabase.CutoutSkin;
            return color.r.ToString("X2") + color.g.ToString("X2") + color.b.ToString("X2") + (recolor ? "R" : "C");
        }

        internal static void Prepare(Pawn pawn)
        {
            string paletteKey = PaletteKey(pawn, out Color skin, out bool recolor);
            if (palettes.ContainsKey(paletteKey)) return;
            string prefix = Prefix + "Tint/" + paletteKey + "/";
            foreach (var entry in layers.Where(entry => UsesSkin(entry.Key)))
            {
                Color32[] tinted = TintLayer(entry.Value, backgrounds[entry.Key], skin, recolor);
                ExtendColor(tinted, CropWidth, CropHeight);
                var texture = new Texture2D(CropWidth, CropHeight, TextureFormat.RGBA32, true)
                {
                    name = entry.Key, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 2
                };
                texture.SetPixels32(tinted);
                BuildMipmaps(texture);
                texture.Apply(false, true);
                // 并发准备同一调色板时后到者败：丢弃重复纹理避免泄漏。
                if (!textures.TryAdd(prefix + entry.Key.Substring(Prefix.Length), texture))
                {
                    UnityEngine.Object.Destroy(texture);
                }
            }
            var graphics = new Dictionary<string, Graphic>(StringComparer.OrdinalIgnoreCase);
            foreach (string path in layers.Keys.Where(UsesSkin).Select(key => key.Substring(0, key.LastIndexOf('_'))).Distinct())
            {
                Graphic graphic = GraphicDatabase.Get<OwnedFaceGraphic>(prefix + path.Substring(Prefix.Length), ShaderDatabase.Transparent, Vector2.one, Color.white);
                // 贴图查找失败时 Init 只回 BadMat 占位不抛异常：跳过让它不进调色板，
                // WithSkin 未命中即回退原贴图，嘴部保持原色而不是渲染出错误材质。
                if (graphic == null || graphic.MatSingle == BaseContent.BadMat) continue;
                graphics.Add(path, graphic);
            }
            palettes.TryAdd(paletteKey, graphics);
        }

        // FA's controllers construct their own Graphic_Multi instances. In 1.7
        // that internal texture load can bypass our ContentFinder prefix and
        // bind the full 1024 canvas from disk to a cropped 256x128 face mesh.
        // Resolve the original path to the prebuilt owned graphic before drawing;
        // preserve null and unrelated paths, and keep the full head untouched.
        internal static Graphic ResolveOwned(Graphic source) =>
            source?.path != null && ownedByPath.TryGetValue(source.path, out Graphic owned) ? owned : source;

        internal static Graphic WithHair(Pawn pawn, Graphic source)
        {
            if (pawn?.story == null || source?.path == null ||
                !source.path.StartsWith(Prefix + "Brow/", StringComparison.Ordinal)) return source;
            Color hair = pawn.story.HairColor;
            return source.color == hair ? source : source.GetColoredVersion(source.Shader, hair, source.colorTwo);
        }

        internal static Graphic WithSkin(Pawn pawn, Graphic source)
        {
            if (source == null || source.path == null || !UsesSkin(source.path)) return source;
            // 每帧热路径：按 pawn 记忆调色板键，肤色不变时不再拼 3 段 ToString。
            // 着色器判定保持每帧读取，着色器切换（如基因变化）仍即时生效。
            PaletteCache cache = paletteCaches.GetOrCreateValue(pawn);
            Color32 color = pawn.story.SkinColor;
            bool recolor = ShaderUtility.GetSkinShader(pawn) == ShaderDatabase.CutoutSkin;
            if (!cache.ready || cache.color.r != color.r || cache.color.g != color.g
                || cache.color.b != color.b || cache.recolor != recolor)
            {
                cache.color = color;
                cache.recolor = recolor;
                cache.ready = true;
                cache.key = color.r.ToString("X2") + color.g.ToString("X2") + color.b.ToString("X2") + (recolor ? "R" : "C");
            }
            return palettes.TryGetValue(cache.key, out Dictionary<string, Graphic> graphics) && graphics.TryGetValue(source.path, out Graphic graphic) ? graphic : source;
        }

        private sealed class PaletteCache
        {
            internal bool ready;
            internal Color32 color;
            internal bool recolor;
            internal string key;
        }

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Pawn, PaletteCache> paletteCaches =
            new System.Runtime.CompilerServices.ConditionalWeakTable<Pawn, PaletteCache>();

        // Extracted original lips retain skin-relative restoration. Painted
        // expression mouths, rose hearts, accents, silver features and author
        // sclera colors use their own palettes. Preserve the sclera's painted
        // warmth and shadow. Lighting still comes from the game shader.
        private static bool UsesSkin(string path) => path.StartsWith(Prefix + "Mouth/", StringComparison.OrdinalIgnoreCase)
            && !path.StartsWith(Prefix + "Mouth/Unisex/playful", StringComparison.OrdinalIgnoreCase)
            && !path.StartsWith(Prefix + "Mouth/Unisex/happy", StringComparison.OrdinalIgnoreCase)
            && !path.StartsWith(Prefix + "Mouth/Unisex/love", StringComparison.OrdinalIgnoreCase)
            && !path.StartsWith(Prefix + "Mouth/Unisex/tired", StringComparison.OrdinalIgnoreCase);

        internal static Graphic Named(string layer, string state) => named[layer + "/Unisex/" + state];

        // 每帧路径版本：state 须是编译期常量字符串（Expressions 的返回值都是），
        // 查找零分配。找不到时返回 false，调用方回退原生层。
        internal static bool TryNamed(string layer, string state, out Graphic graphic)
        {
            if (namedByLayer.TryGetValue(layer, out var byState) &&
                byState.TryGetValue(state, out graphic))
            {
                return true;
            }

            graphic = null;
            return false;
        }

        // 9/24 预生成的吐雾帧名（f00..f11）；越界返回 null 让调用方回退原生层。
        internal static string VaporName(int frame) =>
            frame >= 0 && frame < VaporNames.Length ? VaporNames[frame] : null;

        private static Color Shade(Color source, Color skin, bool recolor)
        {
            // The game's CutoutSkin fragment program adds this warm shadow term
            // after skin tint. Apply it to the composed source, not to each alpha
            // fragment independently, so fine strokes retain their original coverage.
            float warm = recolor ? Mathf.Min(source.r * (1 - source.r), 0.11f) : 0;
            return new Color(source.r * skin.r + warm, source.g * skin.g, source.b * skin.b, 1);
        }

        private static Color32[] TintLayer(Color32[] source, Color32[] background, Color skin, bool recolor)
        {
            var result = new Color32[source.Length];
            for (int i = 0; i < source.Length; i++)
            {
                Color f = source[i], b = background[i];
                if (source[i].a == 0) continue;
                Color under = Shade(b, skin, recolor), target = Shade(Color.Lerp(b, f, f.a), skin, recolor);
                // Very faint residuals can require extreme straight RGB after
                // inversion. A modest coverage floor keeps bilinear samples
                // stable while preserving the same composited source color.
                float alpha = Mathf.Max(f.a, 0.25f);
                for (int c = 0; c < 3; c++)
                {
                    float delta = target[c] - under[c];
                    float available = delta > 0 ? 1 - under[c] : under[c];
                    if (available > 0) alpha = Mathf.Max(alpha, Mathf.Abs(delta) / available);
                }
                alpha = Mathf.Ceil(Mathf.Clamp01(alpha) * 255) / 255f;
                Color color = (target - under * (1 - alpha)) / alpha;
                color.a = alpha;
                result[i] = color;
            }
            return result;
        }

        private static Graphic GraphicAt(string path) => GraphicDatabase.Get<OwnedFaceGraphic>(Prefix + path, ShaderDatabase.Transparent, Vector2.one, Color.white);

        internal static Texture2D OwnedTexture(string path) =>
            path != null && textures.TryGetValue(path, out Texture2D texture) ? texture : null;

        private static void Validate()
        {
            Require("Head/Unisex/normal_north", 1024, 1024);
            var states = new Dictionary<string, string[]>
            {
                { "Head", new[] { "normal" } }, { "Eye", new[] { "normal" } },
                { "Lid", new[] { "normal", "close", "half", "soft" } }, { "Sclera", new[] { "normal", "close", "half", "soft" } },
                { "Brow", new[] { "normal", "flat", "angled", "s-shaped", "happy", "sad", "uneven", "tender", "playful" } },
                { "Mouth", new[] { "normal", "open", "smile", "sad", "silent", "awkward", "unimpressed", "pain", "happy", "love", "playful", "tired" } },
                { "Accent", new[] { "normal", "warm", "awkward", "sad" } },
                { "Vapor", Enumerable.Range(0, 12).Select(i => "f" + i.ToString("00")).ToArray() }, { "None", new[] { "normal" } }
            };
            foreach (string direction in new[] { "south", "east" })
            {
                foreach (var layer in states)
                    foreach (string state in layer.Value) Require(layer.Key + "/Unisex/" + state + "_" + direction,
                        layer.Key == "Head" ? 1024 : CropWidth, layer.Key == "Head" ? 1024 : CropHeight);
                foreach (string family in new[] { "g", "h", "l", "s" })
                for (int y = 0; y < 5; y++)
                for (int x = 0; x < 5; x++) Require("Gaze/Unisex/" + family + x + y + "_" + direction, 256, 128);
            }
        }

        private static void Require(string path, int width, int height)
        {
            if (!textures.TryGetValue(Prefix + path, out Texture2D texture) || texture.width != width || texture.height != height)
                throw new InvalidDataException("Missing or incorrectly sized FA artwork: " + path);
        }

        // Straight-alpha RGB is weighted by coverage before reduction, then extended into empty texels.
        internal static void BuildMipmaps(Texture2D texture)
        {
            int width = texture.width, height = texture.height;
            Color32[] previous = texture.GetPixels32(0);
            for (int level = 1; level < texture.mipmapCount; level++)
            {
                int nw = Math.Max(1, width / 2), nh = Math.Max(1, height / 2);
                Color32[] pixels = new Color32[nw * nh];
                for (int y = 0; y < nh; y++)
                for (int x = 0; x < nw; x++)
                {
                    int a = 0, r = 0, g = 0, b = 0, count = 0;
                    for (int oy = 0; oy < 2 && y * 2 + oy < height; oy++)
                    for (int ox = 0; ox < 2 && x * 2 + ox < width; ox++)
                    {
                        Color32 p = previous[(y * 2 + oy) * width + x * 2 + ox];
                        a += p.a; r += p.r * p.a; g += p.g * p.a; b += p.b * p.a; count++;
                    }
                    if (a > 0) pixels[y * nw + x] = new Color32((byte)(r / a), (byte)(g / a), (byte)(b / a), (byte)((a + count / 2) / count));
                }
                ExtendColor(pixels, nw, nh);
                // 1.7's UnityStubs removed SetPixels32(Color32[], mipLevel).
                // The region overload remains available in both 1.6 and 1.7
                // and writes the same alpha-weighted, color-extended mip data.
                var mipColors = new Color[pixels.Length];
                for (int i = 0; i < pixels.Length; i++) mipColors[i] = pixels[i];
                texture.SetPixels(0, 0, nw, nh, mipColors, level);
                previous = pixels; width = nw; height = nh;
            }
        }

        private static void ExtendColor(Color32[] pixels, int width, int height)
        {
            bool[] filled = new bool[pixels.Length];
            for (int i = 0; i < pixels.Length; i++) filled[i] = pixels[i].a > 0;
            for (int pass = 0; pass < 3; pass++)
            {
                var next = (bool[])filled.Clone();
                var source = (Color32[])pixels.Clone();
                for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    int i = y * width + x;
                    if (filled[i]) continue;
                    int n = x > 0 && filled[i - 1] ? i - 1 : x + 1 < width && filled[i + 1] ? i + 1
                        : y > 0 && filled[i - width] ? i - width : y + 1 < height && filled[i + width] ? i + width : -1;
                    if (n < 0) continue;
                    pixels[i] = new Color32(source[n].r, source[n].g, source[n].b, 0);
                    next[i] = true;
                }
                filled = next;
            }
        }
    }
}
