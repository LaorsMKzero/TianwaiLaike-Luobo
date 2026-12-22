using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace TWLK
{
    public static class TWLK_ExtensionApi
    {
        public const int Version = 1;
    }

    public sealed class TWLK_AttachmentEffects
    {
        public float near = 1f, mid = 1f, far = 1f;
        public float range, cooldown = 1f, warmup = 1f, penetration = 1f, speed = 1f;
        public int capacity;
        public float reloadSeconds, muzzlePixels;

        internal TWLK_MilitiaPDW.Part AsPart(string texture, string research) =>
            new TWLK_MilitiaPDW.Part(texture, research, near, mid, far, range,
                cooldown, warmup, penetration, speed, capacity, reloadSeconds, muzzlePixels);

        internal IEnumerable<string> Errors()
        {
            foreach (float f in new[] { near, mid, far, cooldown, warmup, penetration, speed })
                if (float.IsNaN(f) || float.IsInfinity(f) || f <= 0f) yield return "Attachment multipliers must be finite and positive.";
            if (float.IsNaN(range) || float.IsInfinity(range) || float.IsNaN(muzzlePixels) || float.IsInfinity(muzzlePixels))
                yield return "Attachment offsets must be finite.";
            if (capacity < 0 || reloadSeconds < 0 || float.IsNaN(reloadSeconds) || float.IsInfinity(reloadSeconds))
                yield return "Attachment capacity and reload time must be nonnegative.";
        }

        internal IEnumerable<string> SlotErrors(TWLK_BattleRifleAttachmentSlot slot)
        {
            bool front = slot == TWLK_BattleRifleAttachmentSlot.Barrel || slot == TWLK_BattleRifleAttachmentSlot.Muzzle;
            if (!front && (penetration != 1 || speed != 1)) yield return "Penetration and speed effects require Barrel or Muzzle.";
            if (capacity != 0 || reloadSeconds != 0)
                if (slot != TWLK_BattleRifleAttachmentSlot.Feed) yield return "Capacity and reloadSeconds effects require Feed.";
            if (warmup != 1 && slot != TWLK_BattleRifleAttachmentSlot.Feed && slot != TWLK_BattleRifleAttachmentSlot.Sight && slot != TWLK_BattleRifleAttachmentSlot.Special && slot != TWLK_BattleRifleAttachmentSlot.Grip)
                yield return "Warmup effects require Feed, Sight, Grip or Special.";
            if (cooldown != 1 && !front) yield return "Cooldown effects require Barrel or a suppressor Muzzle.";
            if (range != 0 && !front && slot != TWLK_BattleRifleAttachmentSlot.Special && slot != TWLK_BattleRifleAttachmentSlot.Sight)
                yield return "Range effects require Barrel, Muzzle, Sight or Special.";
            if (slot == TWLK_BattleRifleAttachmentSlot.Feed && (near != 1 || mid != 1 || far != 1)) yield return "Feed does not provide accuracy effects.";
            if (muzzlePixels != 0) yield return "Extension muzzle position must be declared on visuals with muzzleX/muzzleY.";
        }
    }

    /// <summary>A cropped PNG layer placed in its original, unscaled weapon canvas.</summary>
    public sealed class TWLK_AttachmentVisual
    {
        public string profile;
        public string barrel;
        public string texturePath;
        public string sourcePackageId;
        // Optional barrel-only variants. Fixed receiver layers retain their
        // original pixels; the complete front assembly owns its iron sight.
        public string barrelCoreTexturePath, barrelCoreTexturePathWithSight;
        public string texturePathWithIronSights;
        public int anchorX, anchorTop;
        public int canvasWidth = 1024, canvasHeight = 1024;
        public int textureResolution = 1;
        public float muzzleX = -1f, muzzleY = -1f;
        public int clearX, clearTop, clearWidth, clearHeight;
        // Optional deterministic resampling inside the unchanged author canvas.
        // Fixed-world-size optics use the inverse of a weapon-only scale change.
        public float pixelScale = 1f;
        public float scaleAnchorX, scaleAnchorTop;
    }

    public sealed class TWLK_AttachmentDef : Def
    {
        public int apiVersion = TWLK_ExtensionApi.Version;
        public TWLK_BattleRifleAttachmentSlot slot;
        public List<string> profiles = new List<string>();
        public List<string> barrels;
        public ResearchProjectDef unlockResearch;
        public bool requiresResearch;
        public TWLK_AttachmentEffects effects = new TWLK_AttachmentEffects();
        public List<ThingDefCountClass> costList;
        public int materialTier = -1;
        public int sortOrder;
        public int category;
        public bool sideMount, suppressor, invisible;
        public float muzzleFlashFactor = 1f;
        public float meleeDamage = 1f, meleeCooldown = 1f, meleePenetration = 1f;
        public float nightAccuracy = 1f, nightMaxRange;
        public string mountVariant;
        public string barrelKind = "Standard";
        public List<TWLK_WeaponMount> mountOverrides;
        public string iconPath;
        public List<TWLK_AttachmentVisual> visuals = new List<TWLK_AttachmentVisual>();

        public bool Supports(string profile, string barrel = null) => profiles != null &&
            profiles.Contains(profile) && (barrels == null || barrels.Count == 0 || barrel == null || barrels.Contains(barrel));

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string e in base.ConfigErrors()) yield return e;
            if (apiVersion != TWLK_ExtensionApi.Version) yield return "Unsupported attachment API version: " + apiVersion;
            if (defName != null && defName.StartsWith("TWLK_", StringComparison.Ordinal) &&
                !string.Equals(modContentPack?.PackageId, "laors.tianwailaike.luobo", StringComparison.OrdinalIgnoreCase))
                yield return "The TWLK_ attachment ID namespace is reserved for the core package; use your package's own prefix.";
            foreach (string e in TWLK_ContentDiagnostics.AttachmentErrors(this)) yield return e;
            if (profiles == null || profiles.Count == 0) yield return "Attachment requires at least one weapon profile.";
            if (requiresResearch && unlockResearch == null) yield return "Attachment requires a resolved unlockResearch reference.";
            if (effects == null) yield return "Attachment requires effects.";
            else
            {
                foreach (string e in effects.Errors()) yield return e;
                foreach (string e in effects.SlotErrors(slot)) yield return e;
                if (slot == TWLK_BattleRifleAttachmentSlot.Muzzle && !suppressor && effects.cooldown != 1f)
                    yield return "Only suppressor Muzzle attachments provide a cooldown effect.";
            }
            if (costList == null && (materialTier < 0 || materialTier > 5))
                yield return "Declare costList (an empty list explicitly means free), or materialTier 0..5.";
            if (costList != null)
                foreach (var cost in costList)
                    if (cost == null || cost.thingDef == null || cost.count <= 0) yield return "Invalid attachment material.";
            if (category < 0 || category > 2) yield return "Attachment category must be 0..2.";
            foreach (float value in new[] { muzzleFlashFactor, meleeDamage, meleeCooldown, meleePenetration, nightAccuracy })
                if (float.IsNaN(value) || float.IsInfinity(value) || value <= 0f)
                    yield return "Attachment visual/melee factors must be finite and positive.";
            if (float.IsNaN(nightMaxRange) || float.IsInfinity(nightMaxRange) || nightMaxRange < 0f)
                yield return "Attachment night range must be finite and nonnegative.";
            if (!Enum.IsDefined(typeof(TWLK_BattleRifleAttachmentSlot), slot) || DisabledSlotError() != null)
                yield return DisabledSlotError() ?? "Unsupported attachment slot.";
            if (!invisible && (visuals == null || visuals.Count == 0)) yield return "Visible attachment requires a PNG visual.";
            if (visuals != null)
                foreach (var v in visuals)
                {
                    if (v == null || string.IsNullOrEmpty(v.profile) || !TWLK_ContentAssets.IsContentPath(v.texturePath))
                        yield return "Invalid attachment visual profile or texture path.";
                    else if (v.canvasWidth <= 0 || v.canvasHeight <= 0)
                        yield return "Attachment visual canvas must be positive.";
                }
        }

        // Barrel-only physical installation sites; absent/empty preserves the catalog.
        public List<TWLK_AdjustableAttachment> disabledSlots;
        // Barrel slot policy helpers; appended to preserve existing generated member names.
        internal string DisabledSlotError()
        {
            if (disabledSlots == null || disabledSlots.Count == 0) return null;
            if (slot != TWLK_BattleRifleAttachmentSlot.Barrel)
                return "disabledSlots is supported only on Barrel attachments.";
            for (int i = 0; i < disabledSlots.Count; i++)
                if (!Enum.IsDefined(typeof(TWLK_AdjustableAttachment), disabledSlots[i]))
                    return "Unsupported disabled installation site.";
            return null;
        }
    }

    public sealed class TWLK_WeaponMount
    {
        public TWLK_AdjustableAttachment slot;
        public bool side;
        public string barrelKind = "*";
        public bool native = true;
        public string allowed = "Native";
        public TWLK_RailChoice defaultRail = TWLK_RailChoice.Native;
        public int autoY, minX = -128, maxX = 128, minY = -128, maxY = 128;
        public List<TWLK_RailPlacement> rails = new List<TWLK_RailPlacement>();
    }

    public sealed class TWLK_RailPlacement
    {
        public TWLK_RailChoice rail;
        public int left, top, width, height, autoY;
        public bool flip;
    }

    public sealed class TWLK_WeaponProfileDef : Def
    {
        public int apiVersion = TWLK_ExtensionApi.Version;
        public string coreTexturePath;
        public string coreTexturePathWithSight;
        public string sourcePackageId;
        public int canvasWidth = 1024, canvasHeight = 1024;
        // Pixel coordinates on the declared author canvas, top-left origin.
        public float muzzleX = -1f, muzzleY = -1f, casingX = -1f, casingY = -1f;
        public string defaultBarrel, defaultFeed;
        public bool inheritCoreCatalog;
        public int commonSightMaxCategory = 2;
        // Optional final sight allowlist, after inherited and extension catalogs
        // merge. Null keeps the existing catalog; factory/no optic remains valid.
        public List<string> allowedSightIds;
        public bool socketPartsBehindReceiver = true;
        public List<TWLK_BattleRifleAttachmentSlot> enabledSlots = new List<TWLK_BattleRifleAttachmentSlot>();
        public List<TWLK_WeaponMount> mounts = new List<TWLK_WeaponMount>();

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string e in base.ConfigErrors()) yield return e;
            if (apiVersion != TWLK_ExtensionApi.Version) yield return "Unsupported weapon profile API version: " + apiVersion;
            foreach (string e in TWLK_ContentDiagnostics.ProfileErrors(this)) yield return e;
            if (!TWLK_ContentAssets.IsContentPath(coreTexturePath)) yield return "Weapon profile requires a relative core texture path.";
            if (canvasWidth <= 0 || canvasHeight <= 0) yield return "Weapon profile canvas must be positive.";
            if (enabledSlots == null || enabledSlots.Count == 0) yield return "Weapon profile requires enabled slots.";
            if (mounts != null)
                foreach (var mount in mounts)
                    if (mount == null || mount.minX > mount.maxX || mount.minY > mount.maxY)
                        yield return "Invalid weapon mount bounds.";
        }
    }
}
