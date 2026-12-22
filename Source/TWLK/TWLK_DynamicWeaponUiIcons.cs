using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace TWLK
{
    internal static class TWLK_WeaponUiIcons
    {
        private const int MaxIcons = 128;
        private const int IconSize = 256;
        // 预热期间临时置 true：世界合成的像素顺带注册 256² 图标，
        // 一份合成同时喂世界贴图与图标，避免图标路径再合成一次。
        internal static bool EagerWorldIcons = false;
        private sealed class CachedIcon
        {
            internal string Key;
            internal Texture2D Texture;
            internal LinkedListNode<CachedIcon> Node;
        }
        private static readonly Dictionary<string, CachedIcon> Icons = new Dictionary<string, CachedIcon>();
        private static readonly Dictionary<Texture, CachedIcon> ByTexture = new Dictionary<Texture, CachedIcon>();
        private static readonly LinkedList<CachedIcon> Order = new LinkedList<CachedIcon>();

        internal static bool Supports(ThingDef def) => def != null && def.IsWeapon
            && (def.GetCompProperties<CompProperties_TWLK_SingleShotFireModes>()?.enableAttachments == true
                || def.GetCompProperties<CompProperties_TWLK_Autocannon>() != null
                || def.GetCompProperties<CompProperties_TWLK_MeleeModular>() != null
                || TWLK_VanillaTextureOutline.IsStaticWeapon(def));

        internal static bool IsDynamicIcon(Texture texture) => texture != null && ByTexture.ContainsKey(texture);

        internal static Texture2D For(Thing thing)
        {
            if (!UnityData.IsInMainThread || !Supports(thing?.def)) return null;
            if (TWLK_VanillaTextureOutline.IsStaticWeapon(thing.def)) return TWLK_VanillaTextureOutline.StaticIcon(thing.def);
            var weapon = thing as ThingWithComps;
            var melee = weapon?.GetComp<Comp_TWLK_MeleeModular>();
            if (melee != null)
            {
                string meleeKey = "melee|" + melee.Key;
                if (Icons.TryGetValue(meleeKey, out var cachedMelee)) { Touch(cachedMelee); return cachedMelee.Texture; }
                var meleeIcon = melee.CreateIcon();
                return meleeIcon == null ? null : Add(meleeKey, meleeIcon).Texture;
            }
            var cannon = weapon?.GetComp<Comp_TWLK_Autocannon>();
            if (cannon != null) return ForCannon(cannon);
            var rifle = weapon?.GetComp<Comp_TWLK_SingleShotFireModes>();
            if (rifle == null || !rifle.AttachmentsEnabled) return null;
            var memo = TWLK_WeaponGraphicMemo.For(rifle, new TWLK_LoadoutKey(
                rifle.barrelAttachment, rifle.feedAttachment, rifle.sightAttachment,
                rifle.gripAttachment, rifle.specialAttachment, muzzle: rifle.muzzleAttachment, visualKey: rifle.visualAdjustment.Key, railKnife: rifle.railKnifeAttachment, stock: rifle.stockAttachment), rifle.AttachmentProfile);
            if (memo.Icon != null && ByTexture.TryGetValue(memo.Icon, out CachedIcon remembered))
            {
                Touch(remembered);
                return memo.Icon;
            }
            string key = RifleKey(rifle);
            if (!Icons.TryGetValue(key, out CachedIcon entry))
            {
                Texture2D icon = TWLK_BattleRifleAttachmentGraphics.IconTextureFor(rifle);
                if (icon == null) return null;
                entry = Add(key, icon);
            }
            else Touch(entry);
            memo.Icon = entry.Texture;
            return entry.Texture;
        }

        // 机炮加枪口后合成画布是 2048×1024；原版图标链把整张贴图拉伸塞进方形
        // gizmo 按钮会把枪压扁。统一走内容保比的 256² 方形图标。
        private static Texture2D ForCannon(Comp_TWLK_Autocannon cannon)
        {
            // 与步枪同款 memo 短路：六个槽位 + 视觉键按字段比对（不拼键字符串），
            // 命中即零分配返回；gizmo/装备栏在选中期间每帧多次取图标。
            var memo = CannonMemo(cannon);
            if (memo.Icon != null && ByTexture.TryGetValue(memo.Icon, out CachedIcon remembered))
            {
                Touch(remembered);
                return memo.Icon;
            }
            string key = CannonKey(cannon);
            if (Icons.TryGetValue(key, out CachedIcon entry))
            {
                Touch(entry);
                memo.Icon = entry.Texture;
                return entry.Texture;
            }
            Texture2D icon = TWLK_AutocannonAttachmentGraphics.IconTextureFor(cannon);
            if (icon == null) return null;
            entry = Add(key, icon);
            memo.Icon = entry.Texture;
            return entry.Texture;
        }

        // 机炮没有附件 profile 段；LoadoutKey 的 fireMode 传默认值 0（图标与档位无关）。
        private static TWLK_WeaponGraphicMemo.Entry CannonMemo(Comp_TWLK_Autocannon cannon) =>
            TWLK_WeaponGraphicMemo.For(cannon, new TWLK_LoadoutKey(
                cannon.barrelAttachment, cannon.feedAttachment, cannon.sightAttachment,
                cannon.gripAttachment, cannon.specialAttachment, muzzle: cannon.muzzleAttachment,
                visualKey: cannon.visualAdjustment.Key, railKnife: cannon.railKnifeAttachment), null);

        internal static void RegisterFromWorld(Comp_TWLK_SingleShotFireModes rifle, Color32[] pixels, int width, int height)
        {
            if (rifle == null) return;
            string key = RifleKey(rifle);
            if (Icons.TryGetValue(key, out CachedIcon existing))
            {
                TWLK_WeaponGraphicMemo.For(rifle, new TWLK_LoadoutKey(
                    rifle.barrelAttachment, rifle.feedAttachment, rifle.sightAttachment,
                    rifle.gripAttachment, rifle.specialAttachment, muzzle: rifle.muzzleAttachment,
                    visualKey: rifle.visualAdjustment.Key, railKnife: rifle.railKnifeAttachment, stock: rifle.stockAttachment), rifle.AttachmentProfile).Icon = existing.Texture;
                return;
            }
            CachedIcon entry = Add(key, CreateTexture(pixels, width, height));
            TWLK_WeaponGraphicMemo.For(rifle, new TWLK_LoadoutKey(
                rifle.barrelAttachment, rifle.feedAttachment, rifle.sightAttachment,
                rifle.gripAttachment, rifle.specialAttachment, muzzle: rifle.muzzleAttachment,
                visualKey: rifle.visualAdjustment.Key, railKnife: rifle.railKnifeAttachment, stock: rifle.stockAttachment), rifle.AttachmentProfile).Icon = entry.Texture;
        }

        internal static void RegisterFromWorld(Comp_TWLK_Autocannon cannon, Color32[] pixels, int width, int height)
        {
            if (cannon == null) return;
            string key = CannonKey(cannon);
            if (Icons.TryGetValue(key, out CachedIcon existing))
            {
                CannonMemo(cannon).Icon = existing.Texture;
                return;
            }
            CachedIcon entry = Add(key, CreateTexture(pixels, width, height));
            CannonMemo(cannon).Icon = entry.Texture;
        }

        // def 级预热的出厂图标注册：键必须与 For()/ForCannon() 对"出厂配置实例"
        // 算出的键完全一致（sight/grip/special/muzzle 均为空、默认视觉），
        // 否则实例首取图标时仍会独立全画布合成一次。
        internal static void RegisterStockRifleIcon(string profile, string barrel, string feed,
            TWLK_AttachmentVisualAdjustment visual, Color32[] pixels, int width, int height)
        {
            string key = string.Join("|", profile,
                barrel ?? string.Empty, feed ?? string.Empty,
                string.Empty, string.Empty, string.Empty, string.Empty, visual.Key + "|knife:") + TWLK_VanillaTextureOutline.CacheKey;
            if (!Icons.ContainsKey(key)) Add(key, CreateTexture(pixels, width, height));
        }

        internal static void RegisterStockCannonIcon(string barrel, string feed,
            TWLK_AttachmentVisualAdjustment visual, Color32[] pixels, int width, int height)
        {
            // CannonKey 是 7 段（barrel, feed, sight, grip, special, muzzle, visualKey）。
            string key = string.Join("|", "cannon",
                barrel ?? string.Empty, feed ?? string.Empty,
                string.Empty, string.Empty, string.Empty, string.Empty, visual.Key + "|knife:") + TWLK_VanillaTextureOutline.CacheKey;
            if (!Icons.ContainsKey(key)) Add(key, CreateTexture(pixels, width, height));
        }

        private static string RifleKey(Comp_TWLK_SingleShotFireModes rifle) => string.Join("|",
            rifle.AttachmentProfile, rifle.barrelAttachment, rifle.feedAttachment, rifle.sightAttachment,
            rifle.gripAttachment, rifle.specialAttachment, rifle.muzzleAttachment, rifle.visualAdjustment.Key + "|knife:" + rifle.railKnifeAttachment + "|stock:" + rifle.stockAttachment) + TWLK_VanillaTextureOutline.CacheKey;

        private static string CannonKey(Comp_TWLK_Autocannon cannon) => "cannon|" + string.Join("|",
            cannon.barrelAttachment, cannon.feedAttachment, cannon.sightAttachment, cannon.gripAttachment,
            cannon.specialAttachment, cannon.muzzleAttachment, cannon.visualAdjustment.Key + "|knife:" + cannon.railKnifeAttachment) + TWLK_VanillaTextureOutline.CacheKey;

        private static CachedIcon Add(string key, Texture2D icon)
        {
            icon.name = "TWLK loadout icon " + key;
            CachedIcon entry = new CachedIcon { Key = key, Texture = icon };
            entry.Node = Order.AddLast(entry);
            Icons.Add(key, entry);
            ByTexture.Add(icon, entry);
            while (Order.Count > MaxIcons)
            {
                CachedIcon oldest = Order.First.Value;
                Order.RemoveFirst();
                Icons.Remove(oldest.Key);
                ByTexture.Remove(oldest.Texture);
                UnityEngine.Object.Destroy(oldest.Texture);
            }
            return entry;
        }

        private static void Touch(CachedIcon entry)
        {
            Order.Remove(entry.Node);
            Order.AddLast(entry.Node);
        }

        internal static Texture2D CreateTexture(Color32[] pixels, int width, int height)
        {
            // The world and UI share their layer composition. Only transparent space
            // is cropped, then the weapon is fitted into a square for direct menus.
            // CPU bilinear downscale: avoids the full-canvas GPU upload + ReadPixels
            // stall that the old RenderTexture blit path needed for every cold icon.
            Rect bounds = TWLK_WeaponModificationUi.CalculatePreviewTexCoords(pixels, width, height);
            // 内容贴到源画布边时 CalculatePreviewTexCoords 的 2.5% 边距会被截断，
            // 采样方形再外扩并把画布外采样视为透明，保证图标四周始终有呼吸边距。
            float side = Mathf.Max(bounds.width * width, bounds.height * height) * 1.05f + 2f;
            float srcPxX = (bounds.center.x - side / (2f * width)) * width;
            float srcPxY = (bounds.center.y - side / (2f * height)) * height;
            float srcW = side;
            float srcH = side;

            var iconData = new Color32[IconSize * IconSize];
            for (int iy = 0; iy < IconSize; iy++)
            {
                float v = (iy + 0.5f) / IconSize;
                float sy = srcPxY + v * srcH;
                int y0 = Mathf.Clamp((int)sy, 0, height - 1);
                int y1 = Mathf.Min(y0 + 1, height - 1);
                float fy = Mathf.Clamp01(sy - y0);
                float invFy = 1f - fy;
                int row0 = y0 * width;
                int row1 = y1 * width;
                for (int ix = 0; ix < IconSize; ix++)
                {
                    float u = (ix + 0.5f) / IconSize;
                    float sx = srcPxX + u * srcW;
                    if (sx < 0f || sy < 0f || sx >= width || sy >= height)
                    {
                        iconData[iy * IconSize + ix] = default;
                        continue;
                    }
                    int x0 = Mathf.Clamp((int)sx, 0, width - 1);
                    int x1 = Mathf.Min(x0 + 1, width - 1);
                    float fx = Mathf.Clamp01(sx - x0);
                    float invFx = 1f - fx;

                    Color32 c00 = pixels[row0 + x0];
                    Color32 c01 = pixels[row0 + x1];
                    Color32 c10 = pixels[row1 + x0];
                    Color32 c11 = pixels[row1 + x1];

                    iconData[iy * IconSize + ix] = new Color32(
                        (byte)(c00.r * invFx * invFy + c01.r * fx * invFy + c10.r * invFx * fy + c11.r * fx * fy),
                        (byte)(c00.g * invFx * invFy + c01.g * fx * invFy + c10.g * invFx * fy + c11.g * fx * fy),
                        (byte)(c00.b * invFx * invFy + c01.b * fx * invFy + c10.b * invFx * fy + c11.b * fx * fy),
                        (byte)(c00.a * invFx * invFy + c01.a * fx * invFy + c10.a * invFx * fy + c11.a * fx * fy));
                }
            }

            var icon = new Texture2D(IconSize, IconSize, TextureFormat.RGBA32, false)
                { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            icon.SetPixels32(iconData);
            icon.Apply(false, true);
            return icon;
        }

        internal const int ThumbnailSize = 128;

        // List thumbnails are displayed at 56 px. Building them on the CPU avoids
        // the RenderTexture blit and ReadPixels stall that the 256 px icon path needs.
        internal static Texture2D CreateThumbnailTexture(Color32[] pixels, int width, int height)
        {
            return CreateWorkbenchThumbnailTexture(pixels, width, height, false);
        }

        internal static Texture2D CreateWorkbenchThumbnailTexture(Color32[] pixels, int width, int height, bool structure)
        {
            if (pixels == null || width <= 0 || height <= 0)
            {
                return null;
            }

            const int side = ThumbnailSize;
            float scale = Mathf.Min((float)side / width, (float)side / height);
            int targetWidth = Mathf.Max(1, Mathf.RoundToInt(width * scale));
            int targetHeight = Mathf.Max(1, Mathf.RoundToInt(height * scale));
            int offsetX = (side - targetWidth) / 2;
            int offsetY = (side - targetHeight) / 2;
            Color32[] square = new Color32[side * side];
            for (int y = 0; y < targetHeight; y++)
            {
                int sourceY0 = y * height / targetHeight;
                int sourceY1 = Mathf.Max(sourceY0 + 1, (y + 1) * height / targetHeight);
                for (int x = 0; x < targetWidth; x++)
                {
                    int sourceX0 = x * width / targetWidth;
                    int sourceX1 = Mathf.Max(sourceX0 + 1, (x + 1) * width / targetWidth);
                    int r = 0, g = 0, b = 0, a = 0, samples = 0;
                    for (int sy = sourceY0; sy < sourceY1; sy++)
                    {
                        int row = sy * width;
                        for (int sx = sourceX0; sx < sourceX1; sx++)
                        {
                            Color32 p = pixels[row + sx];
                            samples++;
                            if (p.a == 0) continue;
                            r += p.r * p.a;
                            g += p.g * p.a;
                            b += p.b * p.a;
                            a += p.a;
                        }
                    }

                    if (a == 0)
                    {
                        continue;
                    }

                    square[(offsetY + y) * side + offsetX + x] = new Color32(
                        (byte)(r / a), (byte)(g / a), (byte)(b / a),
                        (byte)Mathf.Clamp(a / samples, 0, 255));
                }
            }

            if (structure) return TWLK_WorkbenchSurface.CreateStructureTexture(square, side, side);
            Texture2D texture = new Texture2D(side, side, TextureFormat.RGBA32, false)
                { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            texture.SetPixels32(square);
            texture.Apply(false, true);
            return texture;
        }
    }

    [HarmonyPatch]
    public static class TWLK_Patch_WeaponInstanceUiIcon
    {
        static MethodBase TargetMethod() => AccessTools.Method(typeof(Widgets), nameof(Widgets.GetIconFor),
            new[] { typeof(Thing), typeof(Vector2), typeof(Rot4?), typeof(bool),
                typeof(float).MakeByRefType(), typeof(float).MakeByRefType(),
                typeof(Vector2).MakeByRefType(), typeof(Color).MakeByRefType(), typeof(Material).MakeByRefType() });

        static bool Prefix(Thing thing, ref float scale, ref float angle, ref Vector2 iconProportions,
            ref Color color, ref Material material, ref Texture __result)
        {
            thing = thing?.GetInnerIfMinified();
            if (!TWLK_WeaponUiIcons.Supports(thing?.def)
                || thing.UIIconOverride != null || thing.StyleDef?.UIIcon != null)
            {
                return true;
            }
            Texture2D icon = TWLK_WeaponUiIcons.For(thing);
            if (icon == null)
            {
                return true;
            }
            scale = 1f;
            angle = thing.def.uiIconAngle;
            iconProportions = Vector2.one;
            color = Color.white;
            material = null;
            __result = icon;
            return false;
        }
    }
}
