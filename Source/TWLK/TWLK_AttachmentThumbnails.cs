using System;
using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace TWLK
{
    internal static class TWLK_AttachmentThumbnails
    {
        private const int MaxCacheEntries = 256;
        private sealed class Entry
        {
            internal string Key;
            internal Texture2D Texture;
            internal Rect Content;
            internal LinkedListNode<Entry> Node;
        }
        private static readonly Dictionary<string, Entry> Cache =
            new Dictionary<string, Entry>(StringComparer.Ordinal);
        private static readonly LinkedList<Entry> Order = new LinkedList<Entry>();

        internal static int SightCategory(string id)
        {
            var extension = TWLK_ExtensionRegistry.Attachment(id);
            if (extension != null) return extension.category;
            if (id == null) return 0;
            if (id.Contains("_Medium_")) return 1;
            if (id.Contains("_Long_")) return 2;
            if (id.Contains("_Close_")) return 0;
            if (id.IndexOf("Fire", StringComparison.OrdinalIgnoreCase) >= 0 || id.Contains("Precision")) return 2;
            if (id.Contains("Prism") || id.Contains("Quick")) return 1;
            return 0;
        }

        internal static Texture2D For(string profile, string id)
        {
            return ForWithContent(profile, id, out _);
        }

        internal static Texture2D ForWithContent(string profile, string id, out Rect content)
        {
            return ForWorkbench(profile, id, false, out content);
        }

        internal static Texture2D ForWorkbench(string profile, string id, bool structure, out Rect content)
        {
            content = new Rect(0f, 0f, 1f, 1f);
            if (id == null || !UnityData.IsInMainThread) return null;
            var extension = TWLK_ExtensionRegistry.Attachment(id);
            bool muzzle = extension == null && TWLK_NewMuzzleParts.IsNew(id);
            bool sight = extension == null && TWLK_CommonSights.IsNew(id);
            bool common = extension == null && TWLK_CommonParts.IsNew(id);
            string key = (muzzle ? TWLK_NewMuzzleParts.ArtFolder : sight ? TWLK_CommonSights.ArtFolder : common ? TWLK_CommonParts.ArtFolder : profile) + "|" + id;
            if (structure) key += "|structure";
            if (Cache.TryGetValue(key, out Entry cached))
            {
                Touch(cached);
                content = cached.Content;
                return cached.Texture;
            }
            string file = profile == "Autocannon" ? TWLK_AutocannonAttachmentGraphics.TextureFileName(id)
                : TWLK_WeaponAttachmentProfiles.HasSuppressor(id) ? "muzzle-suppressor"
                : TWLK_BattleRifleAttachmentGraphics.TextureFileName(profile, id);
            TWLK_SourceImage source = extension != null
                ? TWLK_ContentAssets.Load(extension, !string.IsNullOrEmpty(extension.iconPath)
                    ? new TWLK_AttachmentVisual { profile = profile, texturePath = extension.iconPath }
                    : TWLK_ExtensionRegistry.Visual(profile, id) ?? extension.visuals.Find(v => v.profile == profile))
                : muzzle
                ? TWLK_BattleRifleAttachmentGraphics.TextureFor(TWLK_NewMuzzleParts.ArtFolder, TWLK_NewMuzzleParts.Texture(id))
                : sight
                ? TWLK_BattleRifleAttachmentGraphics.TextureFor(TWLK_CommonSights.ArtFolder, TWLK_CommonSights.Thumbnail(id))
                : common
                ? TWLK_BattleRifleAttachmentGraphics.TextureFor(TWLK_CommonParts.ArtFolder, TWLK_CommonParts.Thumbnail(id))
                : file == null ? null : profile == "Autocannon"
                ? TWLK_AutocannonAttachmentGraphics.TextureFor(file)
                : TWLK_BattleRifleAttachmentGraphics.TextureFor(profile, file);
            if (source == null && profile == TWLK_WeaponAttachmentProfiles.CombatMG &&
                (id == TWLK_WeaponAttachmentProfiles.MG_Box75 || id == TWLK_WeaponAttachmentProfiles.MG_Box50 || id == TWLK_WeaponAttachmentProfiles.MG_Box100))
                source = IntegralFeedThumbnail();
            if (extension == null && profile == "Autocannon" &&
                id == TWLK_AutocannonAttachmentUtility.RapidFireBarrelDefName)
                source = RapidBarrelThumbnail(source);
            Texture2D result = source == null ? null : Create(source, structure, out content);
            Store(key,result,content);
            return result;
        }

        private static void Store(string key,Texture2D result,Rect content)
        {
            Entry entry = new Entry { Key = key, Texture = result, Content = content };
            entry.Node = Order.AddLast(entry);
            Cache[key] = entry;
            while (Order.Count > MaxCacheEntries)
            {
                Entry oldest = Order.First.Value;
                Order.RemoveFirst();
                Cache.Remove(oldest.Key);
                if (oldest.Texture != null) UnityEngine.Object.Destroy(oldest.Texture);
            }
        }

        private static TWLK_SourceImage RapidBarrelThumbnail(TWLK_SourceImage source)
        {
            // This legacy layer retains faint stray samples across its author
            // canvas. Frame only the visible barrel for the cached UI image;
            // world layers, their pixels and saved coordinates stay untouched.
            source = source?.NativeResolution ?? source;
            var layer = source?.Layer;
            if (layer == null || layer.Width == 0 || layer.Height == 0) return source;
            int left = layer.Width, bottom = layer.Height, right = -1, top = -1;
            for (int y = 0; y < layer.Height; y++)
                for (int x = 0; x < layer.Width; x++)
                    if (layer.Pixels[y * layer.Width + x].a >= 128)
                    {
                        left = Math.Min(left, x); right = Math.Max(right, x);
                        bottom = Math.Min(bottom, y); top = Math.Max(top, y);
                    }
            if (right < left) return source;
            int margin = 2 * Math.Max(1, source.PixelResolution);
            left = Math.Max(0, left - margin); right = Math.Min(layer.Width - 1, right + margin);
            bottom = Math.Max(0, bottom - margin); top = Math.Min(layer.Height - 1, top + margin);
            int width = right - left + 1, height = top - bottom + 1;
            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
                Array.Copy(layer.Pixels, (bottom + y) * layer.Width + left, pixels, y * width, width);
            return new TWLK_SourceImage {
                width = width, height = height, PixelResolution = source.PixelResolution,
                Layer = new TWLK_AttachmentPixels.Layer {
                    Width = width, Height = height, SourceWidth = width, SourceHeight = height, Pixels = pixels }
            };
        }

        private static TWLK_SourceImage IntegralFeedThumbnail()
        {
            // The authored box is integral to the receiver image. Reuse its
            // existing pixels for a UI thumbnail without changing world art.
            var source = TWLK_BattleRifleAttachmentGraphics.TextureFor(TWLK_WeaponAttachmentProfiles.CombatMG,
                TWLK_WeaponAttachmentProfiles.CoreTextureFile(TWLK_WeaponAttachmentProfiles.CombatMG));
            if (source == null) return null;
            source = source.NativeResolution ?? source;
            var layer = source.Layer;
            int left = Mathf.RoundToInt(layer.Width * .33f), right = Mathf.RoundToInt(layer.Width * .50f);
            int top = Mathf.RoundToInt(layer.Height * .38f), bottom = Mathf.RoundToInt(layer.Height * .96f);
            int width = right-left, height = bottom-top;
            if (width <= 0 || height <= 0) return null;
            var pixels = new Color32[width * height];
            for(int y=0;y<height;y++)
                Array.Copy(layer.Pixels,(layer.Height-bottom+y)*layer.Width+left,pixels,y*width,width);
            return new TWLK_SourceImage { width=width,height=height,PixelResolution=source.PixelResolution,
                Layer=new TWLK_AttachmentPixels.Layer { Width=width,Height=height,SourceWidth=width,SourceHeight=height,Pixels=pixels } };
        }

        private static void Touch(Entry entry)
        {
            Order.Remove(entry.Node);
            Order.AddLast(entry.Node);
        }

        private static Texture2D Create(TWLK_SourceImage source, bool structure, out Rect content)
        {
            content = new Rect(0f, 0f, 1f, 1f);
            // Menu icons need the retained authored samples too. The world
            // source and its saved canvas coordinates stay untouched.
            source = source.NativeResolution ?? source;
            TWLK_AttachmentPixels.Layer layer = TWLK_AttachmentPixels.For(source);
            if (layer.Width == 0) return null;
            int width = layer.Width, height = layer.Height;
            int side = Mathf.CeilToInt(Mathf.Max(width, height) * 1.12f) + 4 * Mathf.Max(1, source.PixelResolution);
            var square = new Color32[side * side];
            int left = (side - width) / 2, bottom = (side - height) / 2;
            for (int y = 0; y < height; y++)
                Array.Copy(layer.Pixels, y * width, square, (bottom + y) * side + left, width);
            // Keep the cropped layer bounds as UV metadata. Round outward and
            // retain a thumbnail pixel for bilinear sampling; no GPU readback.
            float iconSide = TWLK_WeaponUiIcons.ThumbnailSize, scale = iconSide / side;
            float xMin = Mathf.Max(0f, Mathf.Floor(left * scale) - 1f);
            float yMin = Mathf.Max(0f, Mathf.Floor(bottom * scale) - 1f);
            float xMax = Mathf.Min(iconSide, Mathf.Ceil((left + width) * scale) + 1f);
            float yMax = Mathf.Min(iconSide, Mathf.Ceil((bottom + height) * scale) + 1f);
            content = Rect.MinMaxRect(xMin / iconSide, yMin / iconSide, xMax / iconSide, yMax / iconSide);
            // Small isolated sleeves can touch all four source edges. Supply real
            // transparent margins so GPU clamp sampling cannot stretch those edges.
            return TWLK_WeaponUiIcons.CreateWorkbenchThumbnailTexture(square, side, side, structure);
        }

        internal static Texture2D FactoryStock(string profile, bool structure, out Rect content)
        {
            string file = TWLK_ModularArt.ThumbnailPath(profile,null,null,true);
            return ModularThumbnail(file,structure,out content);
        }

        private static Texture2D ModularThumbnail(string file, bool structure, out Rect content)
        {
            content = new Rect(0f,0f,1f,1f);
            if (file == null || !UnityData.IsInMainThread) return null;
            string key = (structure ? "structure|" : "appearance|") + file;
            if (Cache.TryGetValue(key,out var cached))
            {
                Touch(cached);
                content=cached.Content;
                return cached.Texture;
            }
            if (!TWLK_PngSource.TryLoad(file,out int width,out int height,out var pixels)) return null;
            var source = TWLK_AttachmentPixels.FromPixels(pixels,width,height);
            var result = Create(source,structure,out content);
            Store(key,result,content);
            return result;
        }

        // Workbench primary-slot cards use the same selected layer as the gun.
        // Existing callers retain their generic icon/fallback behavior.
        internal static Texture2D ForWorkbench(string profile, string id, bool structure,
            string barrel, bool withoutIron, out Rect content)
        {
            content = new Rect(0f, 0f, 1f, 1f);
            if (id == null || !UnityData.IsInMainThread) return null;
            var attachment = TWLK_ExtensionRegistry.Attachment(id);
            if (attachment == null || attachment.slot == TWLK_BattleRifleAttachmentSlot.Barrel ||
                attachment.slot == TWLK_BattleRifleAttachmentSlot.Feed)
            {
                string file=TWLK_ModularArt.ThumbnailPath(profile,barrel,id,false);
                if (file!=null) return ModularThumbnail(file,structure,out content);
            }
            if (attachment == null || (attachment.slot != TWLK_BattleRifleAttachmentSlot.Barrel
                && attachment.slot != TWLK_BattleRifleAttachmentSlot.Feed))
                return ForWorkbench(profile, id, structure, out content);
            string renderedBarrel = attachment.slot == TWLK_BattleRifleAttachmentSlot.Barrel ? id : barrel;
            if (TWLK_AuthorWeaponArt.For(profile, renderedBarrel) == null)
                return ForWorkbench(profile, id, structure, out content);
            // An integral feed has no detachable image. Never guess a crop or
            // replace a missing exact visual with another barrel's first entry.
            if (attachment.invisible) return null;
            string key = "workbench-layer|" + profile + "|" + id + "|" + renderedBarrel
                + (withoutIron ? "|optic" : "|iron") + (structure ? "|structure" : "|appearance");
            if (Cache.TryGetValue(key, out Entry cached))
            {
                Touch(cached);
                content = cached.Content;
                return cached.Texture;
            }
            var source = TWLK_ExtensionRegistry.Source(profile,
                TWLK_ExtensionRegistry.AttachmentToken + id, renderedBarrel, withoutIron);
            Texture2D result = source == null ? null : Create(source, structure, out content);
            Store(key,result,content);
            return result;
        }

    }
}
