using System;
using System.Collections.Generic;
using UnityEngine;

namespace TWLK
{
    // Generated inputs are explicit, reviewed full logical frames. An empty
    // registration is inert. Neither author-gun transform nor stored PNG size
    // is a device scale. Called only while filling existing source caches.
    internal static partial class TWLK_CommonAttachmentWorldSize
    {
        internal sealed class Frame
        {
            internal int OldWidth, OldHeight, Width, Height;
            internal float Scale;
        }

        private static readonly Dictionary<string, Frame> Frames =
            new Dictionary<string, Frame>(StringComparer.Ordinal);

        static TWLK_CommonAttachmentWorldSize() { RegisterGenerated(); }
        static partial void RegisterGenerated();

        internal static void Register(string profile, int oldWidth, int oldHeight,
            int width, int height, float oldDrawX, float oldDrawY, float drawX, float drawY)
        {
            if (string.IsNullOrEmpty(profile) || oldWidth <= 0 || oldHeight <= 0 || width <= 0 || height <= 0
                || oldWidth > 32768 || oldHeight > 32768 || width > 32768 || height > 32768
                || (long)oldWidth * oldHeight > 16L * 1024 * 1024 || (long)width * height > 16L * 1024 * 1024
                || !Positive(oldDrawX) || !Positive(oldDrawY) || !Positive(drawX) || !Positive(drawY))
                throw new ArgumentException("A common-device frame needs finite full-canvas and equipped draw sizes");
            double sx = width / (double)oldWidth * oldDrawX / drawX;
            double sy = height / (double)oldHeight * oldDrawY / drawY;
            // Rounded Def decimals may differ slightly between axes. A material
            // mismatch requires a proportional frame decision, not x-only fit.
            float scale = (float)((sx + sy) * .5d);
            if (!Positive(scale) || Math.Abs(sx - sy) > Math.Max(sx, sy) * .00001d)
                throw new ArgumentException("Common-device mapping must preserve world aspect ratio");
            Frames.Add(profile, new Frame { OldWidth = oldWidth, OldHeight = oldHeight,
                Width = width, Height = height, Scale = scale });
        }

        private static bool Positive(float value) => value > 0f && !float.IsInfinity(value) && !float.IsNaN(value);

        private static bool LegacyPart(string file) => file != null
            && (file.StartsWith("new-sights/", StringComparison.Ordinal)
                || file.StartsWith("new-parts/", StringComparison.Ordinal));

        // Decode old anchors/detail against their original full frame, before
        // applying WorldScale and before remapping to the new author frame.
        internal static bool SourceCanvas(string profile, string file, out int width, out int height)
        {
            if (profile != null && LegacyPart(file) && Frames.TryGetValue(profile, out var frame))
            { width = frame.OldWidth; height = frame.OldHeight; return true; }
            width = height = 0; return false;
        }

        internal static bool DecodeCanvas(string profile, string file, out int width, out int height)
            => SourceCanvas(profile, file, out width, out height)
                || TWLK_MuzzleAttachments.CanvasSize(profile, out width, out height);

        internal static TWLK_SourceImage Legacy(string profile, string file, TWLK_SourceImage source)
        {
            if (profile == null || !LegacyPart(file) || source?.Layer == null
                || !Frames.TryGetValue(profile, out var frame)) return source;
            float modelScale = LegacyScales.TryGetValue(profile, out var parts) && parts.TryGetValue(file, out float value) ? value : 1f;
            return Remap(source, frame, frame.Scale * modelScale);
        }

        private static readonly Dictionary<string, Dictionary<string, float>> LegacyScales =
            new Dictionary<string, Dictionary<string, float>>(StringComparer.Ordinal);

        internal static void RegisterLegacyPart(string profile, string file, float scale)
        {
            if (profile == null || !LegacyPart(file) || !Positive(scale) || !Frames.ContainsKey(profile))
                throw new ArgumentException("Invalid exact legacy common model normalization");
            if (!LegacyScales.TryGetValue(profile, out var parts))
                LegacyScales.Add(profile, parts = new Dictionary<string, float>(StringComparer.Ordinal));
            parts.Add(file, scale);
        }

        // Extension visuals already own pixelScale, sampling density and a
        // logical frame. This extra route is registered per exact texture path;
        // complete gun/core/feed artwork is never matched by directory alone.
        private readonly struct ExtensionKey : IEquatable<ExtensionKey>
        {
            private readonly string Profile, Owner, Texture;
            private readonly int Width, Height, Resolution;
            private readonly float PixelScale;
            internal ExtensionKey(string profile, string owner, string texture, int width, int height, int resolution, float pixelScale)
            { Profile = profile; Owner = owner; Texture = texture; Width = width; Height = height; Resolution = resolution; PixelScale = pixelScale; }
            public bool Equals(ExtensionKey other) => Profile == other.Profile && Owner == other.Owner && Texture == other.Texture
                && Width == other.Width && Height == other.Height && Resolution == other.Resolution && PixelScale == other.PixelScale;
            public override bool Equals(object other) => other is ExtensionKey key && Equals(key);
            public override int GetHashCode()
            {
                unchecked {
                    int hash = Profile.GetHashCode();
                    hash = hash * 397 ^ Owner.GetHashCode();
                    hash = hash * 397 ^ Texture.GetHashCode();
                    hash = hash * 397 ^ Width;
                    hash = hash * 397 ^ Height;
                    hash = hash * 397 ^ Resolution;
                    return hash * 397 ^ PixelScale.GetHashCode();
                }
            }
        }
        private static readonly Dictionary<ExtensionKey, float> ExtensionScales = new Dictionary<ExtensionKey, float>();

        internal static void RegisterExtension(string profile, string owner, string texture,
            int width, int height, int resolution, float pixelScale, float extraScale)
        {
            if (string.IsNullOrEmpty(profile) || string.IsNullOrEmpty(owner) || string.IsNullOrEmpty(texture)
                || width <= 0 || height <= 0 || resolution < 1 || resolution > 4 || !Positive(pixelScale) || !Positive(extraScale)
                || !Frames.ContainsKey(profile)) throw new ArgumentException("Invalid explicit common-device extension route");
            ExtensionScales.Add(new ExtensionKey(profile, owner, texture, width, height, resolution, pixelScale), extraScale);
        }

        internal static TWLK_SourceImage Extension(string owner, TWLK_AttachmentVisual visual, string texture, TWLK_SourceImage source)
        {
            if (ExtensionScales.Count == 0 || owner == null || visual?.profile == null || texture == null || source?.Layer == null
                || !Frames.TryGetValue(visual.profile, out var frame)
                || !ExtensionScales.TryGetValue(new ExtensionKey(visual.profile, owner, texture, visual.canvasWidth,
                    visual.canvasHeight, Mathf.Clamp(visual.textureResolution, 1, 4), visual.pixelScale), out float scale)) return source;
            return Remap(source, frame, scale);
        }

        private static TWLK_SourceImage Remap(TWLK_SourceImage source, Frame frame, float scale)
        {
            // Around retains the existing native samples and PixelResolution.
            // Zero is the lower-left origin; no gun transform is applied here.
            var fitted = TWLK_AttachmentResampling.Around(source, scale, 0f, source.height);
            return Canvas(fitted, frame.Width, frame.Height);
        }

        private static TWLK_SourceImage Canvas(TWLK_SourceImage source, int width, int height)
        {
            int q = Math.Max(1, source.PixelResolution);
            var layer = source.Layer;
            var result = new TWLK_SourceImage {
                width = checked(width * q), height = checked(height * q), PixelResolution = q,
                Layer = new TWLK_AttachmentPixels.Layer {
                    X = layer.X, Y = layer.Y, Width = layer.Width, Height = layer.Height,
                    SourceWidth = checked(width * q), SourceHeight = checked(height * q), Pixels = layer.Pixels
                }
            };
            if (source.NativeResolution != null)
                result.NativeResolution = Canvas(source.NativeResolution, width, height);
            // This wrapper changes the canvas only. Preserve the paint/contact
            // frame after Around has applied its own transform; native wrappers
            // pass through this same call through the recursion above.
            TWLK_AuthorWeaponContacts.TransformPaint(source,result,1f);
            return result;
        }

        private readonly struct RailKey : IEquatable<RailKey>
        {
            private readonly string Profile, Barrel;
            private readonly TWLK_AdjustableAttachment Slot;
            private readonly TWLK_RailChoice Rail;
            internal RailKey(string profile, string barrel, TWLK_AdjustableAttachment slot, TWLK_RailChoice rail)
            { Profile = profile; Barrel = barrel; Slot = slot; Rail = rail; }
            public bool Equals(RailKey other) => Profile == other.Profile && Barrel == other.Barrel && Slot == other.Slot && Rail == other.Rail;
            public override bool Equals(object other) => other is RailKey key && Equals(key);
            public override int GetHashCode()
            { unchecked { return ((Profile.GetHashCode() * 397 ^ Barrel.GetHashCode()) * 397 ^ (int)Slot) * 397 ^ (int)Rail; } }
        }
        private sealed class RailSize { internal int Width, Height; internal float AnchorX, AnchorY; }
        private static readonly Dictionary<RailKey, RailSize> Rails = new Dictionary<RailKey, RailSize>();

        // Width/height are FINAL effective logical units. The caller must account
        // for legacy .6/.5/.35 once before registration. In particular A74 72x25
        // is already effective; this code never applies SupportScale again.
        internal static void RegisterRail(string profile, string barrel, TWLK_AdjustableAttachment slot,
            TWLK_RailChoice rail, int width, int height, float anchorX, float anchorY)
        {
            if (string.IsNullOrEmpty(profile) || string.IsNullOrEmpty(barrel) || rail == TWLK_RailChoice.Native
                || width <= 0 || height <= 0 || float.IsNaN(anchorX) || float.IsNaN(anchorY)
                || anchorX < 0f || anchorX > 1f || anchorY < 0f || anchorY > 1f)
                throw new ArgumentException("Rail size needs an exact barrel, effective dimensions and explicit fixed point");
            Rails.Add(new RailKey(profile, barrel, slot, rail),
                new RailSize { Width = width, Height = height, AnchorX = anchorX, AnchorY = anchorY });
        }

        internal static bool Rail(string profile, string barrel, TWLK_AdjustableAttachment slot, TWLK_RailChoice rail, string special,
            ref int x, ref int y, ref int width, ref int height)
        {
            if (Rails.Count == 0 || profile == null) return false;
            // Match AuthorWeaponArt.For's existing null-barrel fallback without
            // rewriting a saved barrel field or creating a wildcard entry.
            barrel = barrel ?? TWLK_WeaponAttachmentProfiles.DefaultBarrel(profile);
            // Preserve the saved Laser slot; only the geometry lookup uses the
            // actual upper/side view, as AttachmentRailMetadata.Get already does.
            if (slot == TWLK_AdjustableAttachment.Laser
                && TWLK_CommonParts.IsSideLaser(TWLK_TacticalAttachments.Primary(special)))
                slot = TWLK_AdjustableAttachment.SideLaser;
            if (barrel == null || !Rails.TryGetValue(new RailKey(profile, barrel, slot, rail), out var size)) return false;
            x += Mathf.RoundToInt((width - size.Width) * size.AnchorX);
            y += Mathf.RoundToInt((height - size.Height) * size.AnchorY);
            width = size.Width; height = size.Height;
            return true;
        }
    }
}
