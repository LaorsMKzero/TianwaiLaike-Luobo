using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace TWLK
{
    // Ink is generated once after composition, never baked into author PNGs or
    // applied separately to sockets. Padding preserves all original world units.
    [StaticConstructorOnStartup]
    internal static class TWLK_VanillaTextureOutline
    {
        internal const float ReferencePixels = 10f;
        internal static string CacheKey => "|ink10";
        sealed class Padding { internal int X, Width, Height; }
        static readonly ConditionalWeakTable<Texture, Padding> padding = new ConditionalWeakTable<Texture, Padding>();
        static readonly Dictionary<ThingDef, Texture2D> staticTextures = new Dictionary<ThingDef, Texture2D>();
        static readonly Dictionary<ThingDef, Texture2D> staticIcons = new Dictionary<ThingDef, Texture2D>();
        static readonly Dictionary<Graphic, Graphic> staticGraphics = new Dictionary<Graphic, Graphic>();

        // A single bounded, exclusive workspace. The transform is entirely CPU
        // work; concurrent/reentrant calls borrow their own workspace instead.
        sealed class Workspace
        {
            internal bool[] Outside = Array.Empty<bool>();
            internal int[] Queue = Array.Empty<int>(), V = Array.Empty<int>();
            internal float[] Distance = Array.Empty<float>(), F = Array.Empty<float>(), D = Array.Empty<float>();
            internal double[] Z = Array.Empty<double>();
            internal long Bytes => (long)Outside.Length * 9 + (long)F.Length * 20 + 8;
            internal void Ensure(int count, int longest)
            {
                if (Outside.Length < count)
                { Outside = new bool[count]; Queue = new int[count]; Distance = new float[count]; }
                else Array.Clear(Outside, 0, count);
                if (F.Length < longest)
                { F = new float[longest]; D = new float[longest]; V = new int[longest]; Z = new double[longest + 1]; }
            }
        }
        static Workspace spareWorkspace;

        static TWLK_VanillaTextureOutline() { UpdateStaticIcons(); }

        internal static int Composite(ref Color32[] pixels, ref int width, ref int height,
            string profile, Color32[] original)
        {
            // These replacement guns already carry the author's complete ink
            // outline. Keep it once in world, icons and workbench previews.
            if (TWLK_AuthorWeaponArt.Target(profile)) return 0;
            // The drag capture owns raw layers for hit testing. Its visible image
            // is rendered separately from the full, outlined assembly.
            if (TWLK_AttachmentDragPreview.Active != null) return 0;
            if (!TWLK_MuzzleAttachments.CanvasSize(profile, out int cw, out int ch))
            { cw = width / TWLK_AttachmentResolution.Scale; ch = height / TWLK_AttachmentResolution.Scale; }
            float radius = ReferencePixels * Math.Max(cw, ch) / 1024f * TWLK_AttachmentResolution.Scale;
            var ink = ApplyPixels(pixels, width, height, radius, out int pad);
            if (ReferenceEquals(ink, pixels)) return 0;
            if (!ReferenceEquals(pixels, original)) TWLK_AttachmentPixels.Return(pixels);
            pixels = ink; width += pad * 2; height += pad * 2;
            return pad;
        }

        internal static void Register(Texture2D texture, int pad, int width, int height)
        { if (pad > 0) padding.Add(texture, new Padding { X = pad, Width = width - pad * 2, Height = height - pad * 2 }); }

        internal static Vector2 DrawSize(Texture texture, Vector2 size)
        {
            if (TWLK_AuthorRifleOverflow.TryDrawSize(texture, size, out var overflowSize)) return overflowSize;
            if (texture != null && padding.TryGetValue(texture, out var p))
            { size.x *= (p.Width + p.X * 2f) / p.Width; size.y *= (p.Height + p.X * 2f) / p.Height; }
            return size;
        }

        internal static Rect CanvasSourceRect(Texture texture,Rect rect)
        {
            if (TWLK_AuthorRifleOverflow.TryCanvasSourceRect(texture, rect, out var sourceRect)) return sourceRect;
            if(texture!=null&&padding.TryGetValue(texture,out var p)){
                float dx=rect.width*p.X/(p.Width+p.X*2f),dy=rect.height*p.X/(p.Height+p.X*2f);
                rect=new Rect(rect.x+dx,rect.y+dy,rect.width-dx*2,rect.height-dy*2);
            }
            return rect;
        }

        internal static Rect DrawRect(Texture texture, Rect rect)
        {
            if (TWLK_WeaponPreviewTexture.TryDrawRect(texture, rect, out Rect cropped)) return cropped;
            if (TWLK_AuthorRifleOverflow.TryDrawRect(texture, rect, out var overflowRect)) return overflowRect;
            if (texture != null && padding.TryGetValue(texture, out var p))
            { float dx = rect.width * p.X / p.Width, dy = rect.height * p.X / p.Height;
              rect = new Rect(rect.x - dx, rect.y - dy, rect.width + dx * 2, rect.height + dy * 2); }
            return rect;
        }

        // Exterior flood fill protects enclosed holes. A separable exact squared
        // Euclidean transform gives the same circular 10px reference as the
        // approved study, in linear time rather than a radius-squared stencil.
        internal static Color32[] ApplyPixels(Color32[] source, int width, int height, float radius, out int pad)
        {
            pad = 0;
            int left = width, right = -1, bottom = height, top = -1;
            for (int y = 0; y < height; y++) for (int x = 0; x < width; x++)
                if (source[y * width + x].a >= 128)
                { left = Math.Min(left, x); right = Math.Max(right, x); bottom = Math.Min(bottom, y); top = Math.Max(top, y); }
            if (right < left || radius <= 0) return source;
            pad = (int)Math.Ceiling(radius + 1);
            int ow = width + 2 * pad, oh = height + 2 * pad;
            var output = TWLK_AttachmentPixels.Rent(ow * oh);
            for (int y = 0; y < height; y++) Array.Copy(source, y * width, output, (y + pad) * ow + pad, width);
            int rw = right - left + 1 + pad * 2, rh = top - bottom + 1 + pad * 2;
            int count = rw * rh, longest = Math.Max(rw, rh);
            var workspace = System.Threading.Interlocked.Exchange(ref spareWorkspace, null) ?? new Workspace();
            try
            {
            workspace.Ensure(count, longest);
            var outside = workspace.Outside;
            var queue = workspace.Queue;
            int head = 0, tail = 0;
            Action<int> visit = i => {
                if (!outside[i] && output[(i / rw + bottom) * ow + i % rw + left].a < 128)
                { outside[i] = true; queue[tail++] = i; }
            };
            for (int x = 0; x < rw; x++) { visit(x); visit((rh - 1) * rw + x); }
            for (int y = 1; y < rh - 1; y++) { visit(y * rw); visit(y * rw + rw - 1); }
            while (head < tail)
            {
                int i = queue[head++], x = i % rw, y = i / rw;
                if (x > 0) visit(i - 1); if (x + 1 < rw) visit(i + 1);
                if (y > 0) visit(i - rw); if (y + 1 < rh) visit(i + rw);
            }
            const float inf = 1e20f;
            var distance = workspace.Distance;
            for (int i = 0; i < count; i++) distance[i] = outside[i] ? inf : 0f;
            var f = workspace.F; var d = workspace.D;
            var v = workspace.V; var z = workspace.Z;
            for (int y = 0; y < rh; y++)
            { Array.Copy(distance, y * rw, f, 0, rw); Transform(f, d, rw, v, z); Array.Copy(d, 0, distance, y * rw, rw); }
            for (int x = 0; x < rw; x++)
            {
                for (int y = 0; y < rh; y++) f[y] = distance[y * rw + x];
                Transform(f, d, rh, v, z);
                for (int y = 0; y < rh; y++)
                {
                    if (!outside[y * rw + x]) continue;
                    double coverage = Math.Min(1d, radius + .5d - Math.Sqrt(d[y]));
                    if (coverage <= 0) continue;
                    int i = (y + bottom) * ow + x + left;
                    var c = output[i]; double alpha = c.a / 255d;
                    double result = alpha + coverage * (1d - alpha), factor = alpha / result;
                    output[i] = new Color32((byte)Math.Round(c.r * factor), (byte)Math.Round(c.g * factor),
                        (byte)Math.Round(c.b * factor), (byte)Math.Round(result * 255d));
                }
            }
            return output;
            }
            finally
            {
                if (workspace.Bytes <= 64L * 1024 * 1024)
                    System.Threading.Interlocked.CompareExchange(ref spareWorkspace, workspace, null);
            }
        }

        static void Transform(float[] f, float[] d, int n, int[] v, double[] z)
        {
            int k = -1;
            for (int q = 0; q < n; q++)
            {
                if (f[q] >= 1e19f) continue;
                double s = double.NegativeInfinity;
                while (k >= 0)
                {
                    int p = v[k]; s = ((double)f[q] + (double)q * q - f[p] - (double)p * p) / (2d * (q - p));
                    if (s > z[k]) break; k--;
                }
                k++; v[k] = q; z[k] = k == 0 ? double.NegativeInfinity : s; z[k + 1] = double.PositiveInfinity;
            }
            if (k < 0) { for (int q = 0; q < n; q++) d[q] = 1e20f; return; }
            int envelope = 0;
            for (int q = 0; q < n; q++)
            { while (z[envelope + 1] < q) envelope++; int p = v[envelope]; d[q] = (q - p) * (float)(q - p) + f[p]; }
        }

        internal static bool IsStaticWeapon(ThingDef def) => def?.IsWeapon == true
            && def.modContentPack == TWLK_BattleRifleAttachmentGraphics.ResolveModRoot()
            && def.GetCompProperties<CompProperties_TWLK_SingleShotFireModes>()?.enableAttachments != true
            && def.GetCompProperties<CompProperties_TWLK_Autocannon>() == null
            && def.GetCompProperties<CompProperties_TWLK_MeleeModular>() == null;

        static Texture2D StaticTexture(ThingDef def)
        {
            if (staticTextures.TryGetValue(def, out var cached)) return cached;
            string path = def.graphicData?.texPath;
            if (path == null || !TWLK_ContentAssets.TryResolveTexture(def, path, out string file)
                || !TWLK_PngSource.TryLoad(file, out int width, out int height, out var source)) return null;
            var ink = ApplyPixels(source, width, height, ReferencePixels * Math.Max(width, height) / 1024f, out int pad);
            int w = width + pad * 2, h = height + pad * 2;
            var texture = new Texture2D(w, h, TextureFormat.RGBA32, false)
            { name = "TWLK exterior " + def.defName, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            texture.SetPixels32(0, 0, w, h, ink);
            staticIcons[def] = TWLK_WeaponUiIcons.CreateTexture(ink, w, h);
            texture.Apply(false, true); Register(texture, pad, w, h);
            if (!ReferenceEquals(ink, source)) TWLK_AttachmentPixels.Return(ink);
            staticTextures[def] = texture; return texture;
        }

        internal static Graphic StaticGraphic(ThingDef def, Graphic original)
        {
            if (original == null || !IsStaticWeapon(def)) return original;
            if (staticGraphics.TryGetValue(original, out var cached)) return cached;
            var texture = StaticTexture(def); if (texture == null) return original;
            var graphic = TWLK_ResourceCaches.CreateGraphic(texture, original.Shader, original.drawSize, original.color, original.colorTwo);
            staticGraphics[original] = graphic; return graphic;
        }

        internal static Texture2D StaticIcon(ThingDef def)
        {
            if (!IsStaticWeapon(def)) return null;
            StaticTexture(def); return staticIcons.TryGetValue(def, out var icon) ? icon : null;
        }

        static void UpdateStaticIcons()
        {
            foreach (var def in DefDatabase<ThingDef>.AllDefsListForReading)
            {
                if (!IsStaticWeapon(def)) continue;
                var icon = StaticIcon(def); if (icon != null) def.uiIcon = icon;
            }
        }


    }

    [HarmonyPatch(typeof(Thing), "get_Graphic")]
    internal static class TWLK_StaticWeaponExteriorOutline
    {
        [HarmonyPriority(int.MinValue)]
        static void Postfix(Thing __instance, ref Graphic __result)
        {
            if (__instance?.def?.IsWeapon == true)
                __result = TWLK_VanillaTextureOutline.StaticGraphic(__instance.def, __result);
        }
    }
}
