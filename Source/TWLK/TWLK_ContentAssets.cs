// Explicit common-size bridge v1.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Verse;

namespace TWLK
{
    /// <summary>Reads content from its declaring package and active load folders.</summary>
    public static class TWLK_ContentAssets
    {
        private static readonly HashSet<string> Missing = new HashSet<string>(StringComparer.Ordinal);

        public static bool IsContentPath(string path) => !string.IsNullOrEmpty(path) &&
            !Path.IsPathRooted(path) && !path.Contains(":") &&
            !path.Replace('\\', '/').Split('/').Any(p => p == ".." || p.Length == 0);

        public static bool TryResolveTexture(Def owner, string contentPath, out string fullPath, string sourcePackageId = null)
        {
            fullPath = null;
            if (!IsContentPath(contentPath)) return false;
            ModContentPack pack = string.IsNullOrEmpty(sourcePackageId) ? owner?.modContentPack
                : LoadedModManager.RunningModsListForReading.FirstOrDefault(m =>
                    string.Equals(m.PackageId, sourcePackageId, StringComparison.OrdinalIgnoreCase));
            if (pack == null || string.IsNullOrEmpty(pack.RootDir)) return false;
            string relative = Path.Combine("Textures", contentPath.Replace('/', Path.DirectorySeparatorChar));
            if (!relative.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) relative += ".png";
            var folders = pack.foldersToLoadDescendingOrder;
            if (folders != null)
                foreach (string folder in folders)
                {
                    string root = Path.IsPathRooted(folder) ? folder : Path.Combine(pack.RootDir, folder);
                    string candidate = Path.Combine(root, relative);
                    if (TWLK_PngSource.Exists(candidate)) { fullPath = candidate; return true; }
                }
            if (folders == null || folders.Count == 0)
            {
                string fallback = Path.Combine(pack.RootDir, relative);
                if (TWLK_PngSource.Exists(fallback)) { fullPath = fallback; return true; }
            }
            return false;
        }

        internal static TWLK_SourceImage Load(Def owner, TWLK_AttachmentVisual visual, string textureOverride = null)
            => LoadForBarrel(owner,visual,textureOverride,null);

        internal static TWLK_SourceImage LoadForBarrel(Def owner, TWLK_AttachmentVisual visual, string textureOverride, string renderedBarrel)
        {
            if (visual == null) return null;
            if (!TryResolveTexture(owner, textureOverride ?? visual.texturePath, out string path, visual.sourcePackageId))
            {
                string key = (owner?.modContentPack?.PackageId ?? "?") + "|" + owner?.defName + "|" + visual.texturePath;
                if (Missing.Add(key)) Log.Warning("[TWLK] Missing extension texture: " + key);
                return null;
            }
            if (TWLK_CommonAttachmentPaintFrame.TryExtension(owner?.defName,owner?.modContentPack?.PackageId,visual,
                textureOverride ?? visual.texturePath,path,renderedBarrel,out var canonical)) return canonical;
            if (!TWLK_PngSource.TryLoad(path, out int width, out int height, out var pixels))
            {
                if (Missing.Add(path)) Log.Warning("[TWLK] Invalid extension PNG " + owner?.modContentPack?.PackageId + "/" + owner?.defName + ": " + visual.texturePath);
                return null;
            }
            int resolution = UnityEngine.Mathf.Clamp(visual.textureResolution, 1, 4);
            var source = TWLK_PngSource.DecodedLayer(path, pixels, ref width, ref height, visual.anchorX * resolution, visual.anchorTop * resolution,
                visual.canvasWidth * resolution, visual.canvasHeight * resolution);
            source.width = visual.canvasWidth * resolution;
            source.height = visual.canvasHeight * resolution;
            if (resolution == 1)
                TWLK_AttachmentResolution.AttachOriginal(path, source, width, height,
                    visual.anchorX, visual.anchorTop, visual.canvasWidth, visual.canvasHeight);
            if (visual.pixelScale != 1f)
                source = TWLK_AttachmentResampling.Around(source, visual.pixelScale,
                    visual.scaleAnchorX * resolution, visual.scaleAnchorTop * resolution);
            if (resolution != 1) source = TWLK_AttachmentResolution.Logical(source, resolution);
            source = TWLK_SharedAttachmentSources.FixedWorldSize(path, source);
            return TWLK_CommonAttachmentWorldSize.Extension(owner?.defName, visual, textureOverride ?? visual.texturePath, source);
        }
    }
}
