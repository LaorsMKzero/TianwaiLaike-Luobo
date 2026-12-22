using System;
using System.Collections.Generic;
using System.Linq;
using Verse;

namespace TWLK
{
    public static class TWLK_ContentDiagnostics
    {
        public static IEnumerable<string> AttachmentErrors(TWLK_AttachmentDef def)
        {
            if (def.profiles != null)
            {
                if (def.profiles.Distinct(StringComparer.Ordinal).Count() != def.profiles.Count) yield return "Duplicate attachment profiles.";
                foreach (string profile in def.profiles)
                    if (string.IsNullOrEmpty(profile) || !TWLK_WeaponAttachmentProfiles.IsBuiltInProfile(profile) &&
                        DefDatabase<TWLK_WeaponProfileDef>.GetNamedSilentFail(profile) == null)
                        yield return "Unknown weapon profile: " + profile;
            }
            if (def.visuals != null)
            {
                var keys = new HashSet<string>(StringComparer.Ordinal);
                foreach (var visual in def.visuals)
                {
                    if (visual == null) continue;
                    if (!keys.Add(visual.profile + "|" + visual.barrel)) yield return "Duplicate visual for profile/barrel: " + visual.profile + "/" + visual.barrel;
                    if (def.profiles?.Contains(visual.profile) != true) yield return "Visual references an unsupported profile: " + visual.profile;
                    var profile = string.IsNullOrEmpty(visual.profile) ? null : DefDatabase<TWLK_WeaponProfileDef>.GetNamedSilentFail(visual.profile);
                    if (profile == null && TWLK_MuzzleAttachments.BuiltInCanvasSize(visual.profile, out int width, out int height) &&
                        (visual.canvasWidth != width || visual.canvasHeight != height)) yield return "Visual canvas differs from built-in weapon canvas: " + visual.profile;
                    if (profile != null && (visual.canvasWidth != profile.canvasWidth || visual.canvasHeight != profile.canvasHeight))
                        yield return "Visual canvas differs from its weapon profile: " + visual.profile;
                    if (visual.canvasWidth % 4 != 0 || visual.canvasHeight % 4 != 0) yield return "Visual canvas dimensions must be divisible by four.";
                    if (visual.textureResolution < 1 || visual.textureResolution > 4) yield return "Texture resolution must be 1..4 pixels per author unit.";
                    if (float.IsNaN(visual.pixelScale) || float.IsInfinity(visual.pixelScale) || visual.pixelScale <= 0f
                        || float.IsNaN(visual.scaleAnchorX) || float.IsInfinity(visual.scaleAnchorX)
                        || float.IsNaN(visual.scaleAnchorTop) || float.IsInfinity(visual.scaleAnchorTop))
                        yield return "Visual resampling scale and anchor must be finite, with a positive scale.";
                    if (visual.clearX < 0 || visual.clearTop < 0 || visual.clearWidth < 0 || visual.clearHeight < 0 ||
                        visual.clearX + visual.clearWidth > visual.canvasWidth || visual.clearTop + visual.clearHeight > visual.canvasHeight)
                        if (!TWLK_AuthorWeaponArt.AllowsHorizontalOverflow(def, visual))
                            yield return "Native-device clear rectangle exceeds the declared canvas.";
                    foreach (string extra in new[] { visual.barrelCoreTexturePath, visual.barrelCoreTexturePathWithSight, visual.texturePathWithIronSights })
                        if (!string.IsNullOrEmpty(extra))
                        {
                            if (def.slot != TWLK_BattleRifleAttachmentSlot.Barrel)
                                yield return "Receiver and iron-sight variants require Barrel.";
                            if (!TWLK_ContentAssets.TryResolveTexture(def, extra, out _, visual.sourcePackageId))
                                yield return "Missing barrel receiver or iron-sight variant: " + extra;
                        }
                    if (string.IsNullOrEmpty(visual.barrelCoreTexturePath) != string.IsNullOrEmpty(visual.barrelCoreTexturePathWithSight))
                        yield return "Barrel receiver variants require both factory-iron and optic cores.";
                    if (!TWLK_ContentAssets.TryResolveTexture(def, visual.texturePath, out _, visual.sourcePackageId))
                        yield return "Missing texture in declared source package/version folder: " + visual.sourcePackageId + "/" + visual.texturePath;
                }
                if (!def.invisible && def.profiles != null)
                    foreach (string profile in def.profiles)
                    {
                        if (!def.visuals.Any(v => v?.profile == profile)) yield return "Missing visual for supported profile: " + profile;
                        else if (!def.visuals.Any(v => v?.profile == profile && string.IsNullOrEmpty(v.barrel)) &&
                            (def.barrels == null || def.barrels.Count == 0 || def.barrels.Any(b => !def.visuals.Any(v => v?.profile == profile && v.barrel == b))))
                            yield return "Barrel-specific visuals require a complete barrel whitelist: " + profile;
                    }
            }
            if (def.mountOverrides != null && def.mountOverrides.Count > 0)
            {
                if (def.slot != TWLK_BattleRifleAttachmentSlot.Barrel || def.profiles?.Count != 1)
                    yield return "Mount overrides require a Barrel attachment with exactly one profile.";
                foreach (string error in MountErrors(def.mountOverrides)) yield return error;
                foreach (var mount in def.mountOverrides)
                    if (mount != null && mount.slot != TWLK_AdjustableAttachment.Sight && mount.slot != TWLK_AdjustableAttachment.Grip
                        && mount.slot != TWLK_AdjustableAttachment.Laser && mount.slot != TWLK_AdjustableAttachment.SideLaser
                        && mount.slot != TWLK_AdjustableAttachment.Knife)
                        yield return "Barrel mount overrides support Sight, Grip, Laser, SideLaser or Knife.";
            }
            if (!string.IsNullOrEmpty(def.iconPath) && !TWLK_ContentAssets.TryResolveTexture(def, def.iconPath, out _))
                yield return "Missing attachment icon in owning package: " + def.iconPath;
            if (!string.IsNullOrEmpty(def.mountVariant))
            {
                var pair = DefDatabase<TWLK_AttachmentDef>.GetNamedSilentFail(def.mountVariant);
                if (def.slot != TWLK_BattleRifleAttachmentSlot.Special || pair?.slot != TWLK_BattleRifleAttachmentSlot.Special ||
                    pair.sideMount == def.sideMount || pair.mountVariant != def.defName)
                    yield return "Mount variants must form a reciprocal top/side Special attachment pair.";
            }
        }

        public static IEnumerable<string> ProfileErrors(TWLK_WeaponProfileDef def)
        {
            if (TWLK_WeaponAttachmentProfiles.IsBuiltInProfile(def.defName)) yield return "Profile ID collides with a built-in profile.";
            if (def.canvasWidth % 4 != 0 || def.canvasHeight % 4 != 0) yield return "Profile canvas dimensions must be divisible by four.";
            if (!TWLK_ContentAssets.TryResolveTexture(def, def.coreTexturePath, out _, def.sourcePackageId)) yield return "Missing profile receiver texture.";
            if (!string.IsNullOrEmpty(def.coreTexturePathWithSight) && !TWLK_ContentAssets.TryResolveTexture(def, def.coreTexturePathWithSight, out _, def.sourcePackageId))
                yield return "Missing profile receiver texture for optics.";
            foreach (var item in new[] { new { Id = def.defaultBarrel, Slot = TWLK_BattleRifleAttachmentSlot.Barrel },
                new { Id = def.defaultFeed, Slot = TWLK_BattleRifleAttachmentSlot.Feed } })
            {
                if (string.IsNullOrEmpty(item.Id)) continue;
                var part = DefDatabase<TWLK_AttachmentDef>.GetNamedSilentFail(item.Id);
                if (part?.slot != item.Slot || !part.Supports(def.defName) || part.ConfigErrors().Any()) yield return "Invalid default " + item.Slot + ": " + item.Id;
            }
            if (def.enabledSlots != null && (def.enabledSlots.Any(s => !Enum.IsDefined(typeof(TWLK_BattleRifleAttachmentSlot), s)) ||
                def.enabledSlots.Distinct().Count() != def.enabledSlots.Count)) yield return "Invalid or duplicate enabled slots.";
            if (def.allowedSightIds != null)
            {
                if (def.allowedSightIds.Distinct().Count() != def.allowedSightIds.Count)
                    yield return "Duplicate sight allowlist ID.";
                foreach (string id in def.allowedSightIds)
                {
                    var sight = string.IsNullOrEmpty(id) ? null : DefDatabase<TWLK_AttachmentDef>.GetNamedSilentFail(id);
                    if (string.IsNullOrEmpty(id) || (!TWLK_CommonSights.All.Contains(id)
                        && (sight?.slot != TWLK_BattleRifleAttachmentSlot.Sight || !sight.Supports(def.defName) || sight.ConfigErrors().Any())))
                        yield return "Invalid sight allowlist ID: " + id;
                }
            }
            foreach (string error in MountErrors(def.mounts, false)) yield return error;
        }

        internal static IEnumerable<string> MountErrors(List<TWLK_WeaponMount> mounts, bool validateBounds = true)
        {
            var seen = new HashSet<string>();
            foreach (var mount in mounts ?? new List<TWLK_WeaponMount>())
            {
                if (mount == null)
                {
                    if (validateBounds) yield return "Invalid weapon mount bounds.";
                    continue;
                }
                if (validateBounds && (mount.minX > mount.maxX || mount.minY > mount.maxY))
                    yield return "Invalid weapon mount bounds.";
                if (!seen.Add(mount.slot + "|" + mount.side + "|" + mount.barrelKind)) yield return "Duplicate weapon mount.";
                var allowed = (mount.allowed ?? "").Split('|');
                if (allowed.Any(r => !Enum.TryParse(r, out TWLK_RailChoice c) || !Enum.IsDefined(typeof(TWLK_RailChoice), c)) ||
                    !allowed.Contains(mount.defaultRail.ToString()) || !mount.native && allowed.Contains("Native")) yield return "Invalid mount rail permissions/default.";
                if (mount.rails != null && (mount.rails.Any(r => r == null || r.width <= 0 || r.height <= 0 ||
                    !Enum.IsDefined(typeof(TWLK_RailChoice), r.rail)) || mount.rails.GroupBy(r => r?.rail).Any(g => g.Count() > 1) ||
                    mount.rails.Select(r => r?.flip).Distinct().Count() > 1)) yield return "Invalid, duplicate or inconsistent rail geometry.";
            }
        }
    }
}
