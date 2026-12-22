using System;
using System.Collections.Generic;

namespace TWLK
{
    // First-three source-cache boundary only. This owns sampled paint frames;
    // it never changes gun transforms, mounts, rails or persisted adjustments.
    internal static partial class TWLK_CommonAttachmentPaintFrame
    {
        internal sealed class Model
        {
            internal readonly string Id, Texture;
            internal readonly int Width, Height;
            internal readonly double WorldWidth, WorldHeight;
            internal Model(string id, string texture, int width, int height, double worldWidth)
            {
                Id = id; Texture = texture; Width = width; Height = height;
                WorldWidth = worldWidth; WorldHeight = worldWidth * height / width;
            }
        }
        internal sealed class Frame
        {
            internal readonly int Width, Height;
            internal readonly double DrawX, DrawY;
            internal Frame(int width, int height, double drawX, double drawY)
            { Width = width; Height = height; DrawX = drawX; DrawY = drawY; }
        }
        internal sealed class Route
        {
            internal readonly Model Model;
            internal readonly string Key;
            internal readonly Frame Frame;
            internal readonly TWLK_AdjustableAttachment Slot;
            internal readonly int StoredWidth, StoredHeight, OffsetX, NativeDensity;
            internal readonly float OldLeft, OldTop, OldWidth, OldHeight, WorldScale, WorldAnchorX, WorldAnchorY;
            internal readonly bool Mirror;
            // Current paint top-left after existing compensations. It is not a
            // gun mount/contact estimate. New dimensions extend from this point.
            internal readonly double Left, Top;
            internal double Width => Model.WorldWidth * Frame.Width / Frame.DrawX;
            internal double Height => Model.WorldHeight * Frame.Height / Frame.DrawY;
            internal Route(Model model, Frame frame, string key, TWLK_AdjustableAttachment slot,
                int storedWidth, int storedHeight, float oldLeft, float oldTop, float oldWidth, float oldHeight,
                float worldScale, float worldAnchorX, float worldAnchorY, int offsetX, bool mirror,
                double left, double top, int nativeDensity)
            {
                Model = model; Frame = frame; Key = key; Slot = slot; StoredWidth = storedWidth; StoredHeight = storedHeight;
                OldLeft = oldLeft; OldTop = oldTop; OldWidth = oldWidth; OldHeight = oldHeight;
                WorldScale = worldScale; WorldAnchorX = worldAnchorX; WorldAnchorY = worldAnchorY;
                OffsetX = offsetX; Mirror = mirror; Left = left; Top = top; NativeDensity = nativeDensity;
            }
        }
        sealed class ExtensionRoute
        {
            internal readonly Route Route;
            internal readonly int AnchorX, AnchorTop;
            internal ExtensionRoute(Route route, int anchorX, int anchorTop)
            { Route = route; AnchorX = anchorX; AnchorTop = anchorTop; }
        }
        readonly struct RouteKey : IEquatable<RouteKey>
        {
            readonly string profile, owner, file;
            internal RouteKey(string profile, string owner, string file)
            { this.profile = profile; this.owner = owner; this.file = file; }
            public bool Equals(RouteKey other) => profile == other.profile && owner == other.owner && file == other.file;
            public override bool Equals(object other) => other is RouteKey key && Equals(key);
            public override int GetHashCode()
            { unchecked { return ((profile?.GetHashCode() ?? 0) * 397 ^ (owner?.GetHashCode() ?? 0)) * 397 ^ (file?.GetHashCode() ?? 0); } }
        }
        static readonly Dictionary<RouteKey, Route> LegacyRoutes = new Dictionary<RouteKey, Route>();
        static readonly Dictionary<RouteKey, ExtensionRoute> ExtensionRoutes = new Dictionary<RouteKey, ExtensionRoute>();
        static TWLK_CommonAttachmentPaintFrame() { RegisterGenerated(); }
        static partial void RegisterGenerated();

        // Generated activation remains false until the primary integrates the
        // companion contact bindings. Numeric target selection is independent.
        internal static bool Enabled { get; private set; }
        static void SetEnabled(bool value) { Enabled = value; }
        static void AddLegacy(string profile, string file, Route route)
            => LegacyRoutes.Add(new RouteKey(profile, null, file), route);
        static void AddExtension(string profile, string owner, string texture, Route route, int x, int top)
            => ExtensionRoutes.Add(new RouteKey(profile, owner, texture), new ExtensionRoute(route, x, top));

        internal static bool ExactBarrel(string profile, string barrel)
        {
            if (profile == "MilitiaRifle2") return barrel == "TWLK_MilitiaRifle2_Standard"
                || barrel == "TWLK_MilitiaRifle2_Short" || barrel == "TWLK_MilitiaRifle2_Long";
            if (profile == "FreedomAdvancedPDW") return barrel == "TWLK_FreedomAdvancedPDW_Standard"
                || barrel == "TWLK_UniqueBarrel_TXII_Compact" || barrel == "TWLK_UniqueBarrel_TXII_Cooled";
            if (profile == "CombatMG") return barrel == "TWLK_MGAttachment_DefaultBarrel"
                || barrel == "TWLK_MGAttachment_ShortBarrel" || barrel == "TWLK_MGAttachment_LongBarrel";
            return false;
        }
        static bool LegacyFile(string file) => file != null
            && (file.StartsWith("new-sights/", StringComparison.Ordinal) || file.StartsWith("new-parts/", StringComparison.Ordinal));

        // These callers previously omitted the barrel. Forward it only for an
        // enabled exact first-three case; other profiles keep the old argument.
        internal static string RenderBarrel(string profile, string barrel)
            => Enabled && ExactBarrel(profile, barrel) ? barrel : null;

        // The old cache is profile/file-wide. Separate the nine explicit new
        // barrel IDs so unknown retained selections cannot receive a new layer.
        internal static string CacheSuffix(string profile, string file, string barrel)
            => Enabled && LegacyFile(file) && ExactBarrel(profile, barrel) ? ":paint-frame-v1:" + barrel : string.Empty;

        internal static bool TryLegacy(string profile, string file, string path, string barrel, out TWLK_SourceImage source)
        {
            source = null;
            if (!Enabled || !LegacyFile(file) || !ExactBarrel(profile, barrel)
                || !LegacyRoutes.TryGetValue(new RouteKey(profile, null, file), out var route)
                || TWLK_ExtensionRegistry.SlotDisabled(profile, route.Slot, barrel)) return false;
            if (!TWLK_MuzzleAttachments.CanvasSize(profile, out int width, out int height)
                || width != route.Frame.Width || height != route.Frame.Height) return false;
            return TWLK_SharedAttachmentSources.TryCanonicalPaint(path, route, out source);
        }

        internal static bool TryExtension(string owner, string ownerPackage, TWLK_AttachmentVisual visual,
            string texture, string path, string renderedBarrel, out TWLK_SourceImage source)
        {
            source = null;
            if (!Enabled || visual == null || !ExactBarrel(visual.profile, renderedBarrel)
                || !string.Equals(ownerPackage, "laors.tianwailaike.luobo", StringComparison.OrdinalIgnoreCase)
                || !ExtensionRoutes.TryGetValue(new RouteKey(visual.profile, owner, texture), out var entry)) return false;
            var route = entry.Route;
            // These 29 exact visuals currently declare q=1/pixelScale=1 and no
            // source-package/barrel override. A changed visual takes its old path.
            if (visual.canvasWidth != route.Frame.Width || visual.canvasHeight != route.Frame.Height
                || visual.anchorX != entry.AnchorX || visual.anchorTop != entry.AnchorTop
                || visual.textureResolution != 1 || visual.pixelScale != 1f
                || visual.scaleAnchorX != 0f || visual.scaleAnchorTop != 0f
                || !string.IsNullOrEmpty(visual.sourcePackageId) || !string.IsNullOrEmpty(visual.barrel)
                || TWLK_ExtensionRegistry.SlotDisabled(visual.profile, route.Slot, renderedBarrel)) return false;
            return TWLK_SharedAttachmentSources.TryCanonicalPaint(path, route, out source);
        }
    }
}
