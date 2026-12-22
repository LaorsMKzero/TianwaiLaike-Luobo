using System;
using System.Collections.Generic;
using UnityEngine;

namespace TWLK
{
    // Separate from laser stations: a bayonet seats at the foremost usable
    // side-rail segment, without moving the laser or changing shared canvases.
    internal static partial class TWLK_RailKnifeMounts
    {
        internal const string DefName = "TWLK_MLOKRailKnife";
        private readonly struct MountKey : IEquatable<MountKey>
        {
            private readonly string profile, kind;
            internal MountKey(string profile, string kind) { this.profile = profile; this.kind = kind; }
            public bool Equals(MountKey other) => profile == other.profile && kind == other.kind;
            public override bool Equals(object obj) => obj is MountKey other && Equals(other);
            public override int GetHashCode() => ((profile?.GetHashCode() ?? 0) * 397) ^ (kind?.GetHashCode() ?? 0);
        }
        private static readonly Dictionary<MountKey, TWLK_AttachmentRailMetadata.Mount> Data = new Dictionary<MountKey, TWLK_AttachmentRailMetadata.Mount>();
        static TWLK_RailKnifeMounts() { RegisterGenerated(); RegisterFieldGenerated(); }
        static partial void RegisterGenerated();
        static partial void RegisterFieldGenerated();
        internal static bool IsKnife(string special) => special == DefName;

        private static void Add(string profile, string kind, int left, int top, int width, int height,
            bool native, int minX, int maxX, int minY, int maxY, int attachmentDown = 0)
        {
            var mount = new TWLK_AttachmentRailMetadata.Mount
            {
                native = native, allowed = native ? "Native" : "Rail2",
                allowedMask = 1u << (int)(native ? TWLK_RailChoice.Native : TWLK_RailChoice.Rail2),
                defaultRail = native ? TWLK_RailChoice.Native : TWLK_RailChoice.Rail2,
                railX = left + width / 2, railY = top, railWidth = width,
                minX = minX, maxX = maxX, minY = minY, maxY = maxY,
                fit2 = attachmentDown, fitNative = attachmentDown
            };
            mount.geometry[TWLK_RailChoice.Rail2] = new Vector4(left, top, width, height);
            Data[new MountKey(profile, kind)] = mount;
        }

        internal static TWLK_AttachmentRailMetadata.Mount For(string profile, string kind, string special,
            TWLK_AttachmentRailMetadata.Mount originalMount)
        {
            if (!IsKnife(special)) return originalMount;
            var extension = TWLK_ExtensionRegistry.Mount(profile, TWLK_AdjustableAttachment.Knife, kind, true);
            if (extension != null) return extension;
            if (Data.TryGetValue(new MountKey(profile, kind), out var mount)
                || Data.TryGetValue(new MountKey(profile, "*"), out mount)) return mount;
            return originalMount;
        }

        internal static Color32[] CompositeKnife(Color32[] pixels, string profile, string barrel,
            string special, TWLK_AttachmentVisualAdjustment visual, int coreWidth, int height, ref int width)
        {
            if (!IsKnife(special)) return pixels;
            var layer = TWLK_ExtensionRegistry.Source(profile, TWLK_ExtensionRegistry.AttachmentToken + DefName, barrel);
            if (layer == null) return pixels;
            if (width == coreWidth)
            {
                int paddedWidth = coreWidth + 2 * (coreWidth / 2);
                var expanded = TWLK_AttachmentPixels.Rent(paddedWidth * height);
                for (int y = 0; y < height; y++)
                    Array.Copy(pixels, y * width, expanded, y * paddedWidth + coreWidth / 2, width);
                // The caller owns both its original and final pooled buffers.
                pixels = expanded;
                width = paddedWidth;
            }
            int railRight = visual?.knifeRailX ?? 0;
            if (TWLK_AttachmentDragPreview.Active == null) railRight += (width - coreWidth) / (2 * TWLK_AttachmentResolution.Scale);
            TWLK_RailCompositor.Composite(pixels, width, height, profile, TWLK_AdjustableAttachment.Knife,
                visual?.EffectiveRail(profile, TWLK_AdjustableAttachment.Knife, barrel, special)
                    ?? TWLK_AttachmentRailMetadata.Default(profile, TWLK_AdjustableAttachment.Knife, barrel, special),
                barrel, special, railRight, visual?.knifeRailY ?? 0);
            int right = (width - coreWidth) / 2 + TWLK_AttachmentResolution.Pixels((visual?.knifeX ?? 0) + TWLK_ExtensionRegistry.MountShiftX(profile, TWLK_AdjustableAttachment.Knife, barrel, true));
            int down = TWLK_AttachmentResolution.Pixels(visual?.EffectiveY(profile, TWLK_AdjustableAttachment.Knife, barrel, special) ?? 0);
            if (TWLK_AttachmentDragPreview.CapturePart(special, layer, right - (width - coreWidth) / 2, down)) return pixels;
            TWLK_AttachmentPixels.Composite(pixels, width, height, layer, down, right, blend: true);
            return pixels;
        }
    }
}
