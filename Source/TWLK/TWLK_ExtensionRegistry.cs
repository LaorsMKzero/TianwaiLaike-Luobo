using System;
using System.Collections.Generic;
using System.Linq;
using Verse;

namespace TWLK
{
    public static class TWLK_ExtensionRegistry
    {
        internal const string AttachmentToken = "@attachment:";
        internal const string ProfileToken = "@profile:";
        private static readonly object Gate = new object();
        private static int attachmentCount = -1, profileCount = -1;
        private static readonly Dictionary<string, TWLK_AttachmentDef> Attachments = new Dictionary<string, TWLK_AttachmentDef>(StringComparer.Ordinal);
        private static readonly Dictionary<string, TWLK_WeaponProfileDef> Profiles = new Dictionary<string, TWLK_WeaponProfileDef>(StringComparer.Ordinal);
        private static HashSet<string> UnavailableAttachments;
        private static readonly Dictionary<string, TWLK_MilitiaPDW.Part> Parts = new Dictionary<string, TWLK_MilitiaPDW.Part>(StringComparer.Ordinal);
        private static readonly TWLK_BudgetCache<string, string[]> SelectionOptionCache = new TWLK_BudgetCache<string, string[]>(512, 2L * 1024 * 1024, a => (a?.Length ?? 0) * 64L);
        private static readonly TWLK_BudgetCache<string, string[]> OptionCache = new TWLK_BudgetCache<string, string[]>(512, 2L * 1024 * 1024, a => (a?.Length ?? 0) * 64L);
        private static readonly TWLK_BudgetCache<string, TWLK_SourceImage> SourceCache =
            new TWLK_BudgetCache<string, TWLK_SourceImage>(512, 64L * 1024 * 1024, TWLK_BudgetCache<string, TWLK_SourceImage>.SourceBytes);
        private static readonly Dictionary<string, TWLK_AttachmentRailMetadata.Mount> MountCache =
            new Dictionary<string, TWLK_AttachmentRailMetadata.Mount>(StringComparer.Ordinal);

        private static readonly Dictionary<string, TWLK_AttachmentRailMetadata.Mount> BarrelMountCache =
            new Dictionary<string, TWLK_AttachmentRailMetadata.Mount>(StringComparer.Ordinal);

        private static void Ensure()
        {
            int a = DefDatabase<TWLK_AttachmentDef>.AllDefsListForReading.Count;
            int p = DefDatabase<TWLK_WeaponProfileDef>.AllDefsListForReading.Count;
            if (a == attachmentCount && p == profileCount) return;
            lock (Gate)
            {
                if (a == attachmentCount && p == profileCount) return;
                Attachments.Clear(); Profiles.Clear(); UnavailableAttachments = new HashSet<string>(StringComparer.Ordinal); Parts.Clear(); OptionCache.Clear(); SelectionOptionCache.Clear(); SourceCache.Clear(); MountCache.Clear(); BarrelMountCache.Clear();
                foreach (var def in DefDatabase<TWLK_WeaponProfileDef>.AllDefsListForReading)
                {
                    if (def == null) continue;
                    string[] errors = def.ConfigErrors().ToArray();
                    if (errors.Length > 0)
                    { Log.Error("[TWLK] Invalid weapon profile " + def.modContentPack?.PackageId + "/" + def.defName + ": " + string.Join("; ", errors)); continue; }
                    Profiles[def.defName] = def;
                }
                foreach (var def in DefDatabase<TWLK_AttachmentDef>.AllDefsListForReading)
                {
                    if (def == null) continue;
                    string[] errors = def.ConfigErrors().Concat(def.profiles?.Where(id => !TWLK_WeaponAttachmentProfiles.IsBuiltInProfile(id) && !Profiles.ContainsKey(id))
                        .Select(id => "Unavailable valid profile: " + id) ?? Enumerable.Empty<string>()).ToArray();
                    if (errors.Length > 0)
                    { UnavailableAttachments.Add(def.defName); Log.Error("[TWLK] Invalid attachment " + def.modContentPack?.PackageId + "/" + def.defName + ": " + string.Join("; ", errors)); continue; }
                    Attachments[def.defName] = def;
                    Parts[def.defName] = def.effects.AsPart(AttachmentToken + def.defName, def.unlockResearch?.defName);
                }
                attachmentCount = a; profileCount = p;
            }
        }

        public static TWLK_AttachmentDef Attachment(string id)
        { Ensure(); id = TWLK_CommonAttachmentRemoval.CanonicalId(id); return id != null && Attachments.TryGetValue(id, out var def) ? def : null; }

        public static TWLK_WeaponProfileDef WeaponProfile(string id)
        { Ensure(); return id != null && Profiles.TryGetValue(id, out var def) ? def : null; }

        public static IReadOnlyList<string> Options(string profile, TWLK_BattleRifleAttachmentSlot slot, string barrel = null)
            => Array.AsReadOnly(TWLK_WeaponAttachmentProfiles.OptionsFor(profile, slot, barrel));

        internal static bool TryPart(string id, out TWLK_MilitiaPDW.Part part)
        { Ensure(); id = TWLK_CommonAttachmentRemoval.CanonicalId(id); part = null; return id != null && Parts.TryGetValue(id, out part); }

        internal static bool TryPart(string id, TWLK_BattleRifleAttachmentSlot slot, out TWLK_MilitiaPDW.Part part)
        { part = null; return Attachment(id)?.slot == slot && TryPart(id, out part); }

        internal static bool IsSlot(string id, TWLK_BattleRifleAttachmentSlot slot) => Attachment(id)?.slot == slot;

        internal static bool Supports(string id, string profile, TWLK_BattleRifleAttachmentSlot slot, string barrel = null)
        {
            var def = Attachment(id);
            var allowed = slot == TWLK_BattleRifleAttachmentSlot.Sight ? WeaponProfile(profile)?.allowedSightIds : null;
            return def != null && def.slot == slot && def.Supports(profile, barrel)
                && !AttachmentDisabled(profile, slot, id, barrel)
                && (allowed == null || allowed.Contains(TWLK_CommonAttachmentRemoval.CanonicalId(id)));
        }

        internal static string[] AppendOptions(string profile, TWLK_BattleRifleAttachmentSlot slot, string[] defaults, string barrel = null)
        {
            Ensure();
            if (CatalogSlotDisabled(profile, slot, barrel)) return TWLK_CommonAttachmentRemoval.EmptyOptions;
            if (Attachments.Count == 0 && Profiles.Count == 0) return SelectionOptions(profile, slot, barrel, defaults);
            string key = profile + "|" + slot + "|" + (barrel ?? "");
            if (OptionCache.TryGetValue(key, out var cached)) return SelectionOptions(profile, slot, barrel, cached);
            var customProfile = WeaponProfile(profile);
            if (customProfile != null)
            {
                if (!customProfile.enabledSlots.Contains(slot)) return new[] { (string)null };
                string original = slot == TWLK_BattleRifleAttachmentSlot.Barrel ? customProfile.defaultBarrel
                    : slot == TWLK_BattleRifleAttachmentSlot.Feed ? customProfile.defaultFeed : null;
                if (slot == TWLK_BattleRifleAttachmentSlot.Barrel || slot == TWLK_BattleRifleAttachmentSlot.Feed || !customProfile.inheritCoreCatalog)
                    defaults = new[] { original };
            }
            var extra = Attachments.Values.Where(d => d.slot == slot && d.Supports(profile, barrel)
                && !TWLK_CommonAttachmentRemoval.IsRetiredOption(d.defName))
                .OrderBy(d => d.sortOrder).ThenBy(d => d.defName, StringComparer.Ordinal).Select(d => d.defName);
            var list = new List<string>((defaults == null || defaults.Length == 0 ? new[] { (string)null } : defaults).Where(id =>
                id == null || !Attachments.TryGetValue(id, out var d) || (d.slot == slot && d.Supports(profile, barrel))));
            for (int i = list.Count - 1; i >= 0; i--)
                if (list[i] != null && UnavailableAttachments.Contains(list[i])) list.RemoveAt(i);
            foreach (string id in extra) if (!list.Contains(id)) list.Add(id);
            if (slot == TWLK_BattleRifleAttachmentSlot.Barrel)
            {
                for (int i = list.Count - 1; i >= 0; i--)
                    if (TWLK_CommonAttachmentRemoval.IsRetiredOption(list[i]) || (profile == "A55" || profile == "AK55") && list[i] == null)
                        list.RemoveAt(i);
            }
            bool rookieBarrels=false;
            if(profile=="VolunteerRookieRifle"&&slot==TWLK_BattleRifleAttachmentSlot.Barrel)
                for(int i=0;i<list.Count;i++)if(list[i]!=null&&Attachments.ContainsKey(list[i])){rookieBarrels=true;break;}
            if(rookieBarrels)
            {
                for(int i=list.Count-1;i>=0;i--)if(list[i]==null)list.RemoveAt(i);
                string original=TWLK_WeaponAttachmentProfiles.DefaultBarrel(profile);
                if(!list.Contains(original))list.Insert(0,original);
            }
            // Category describes distance, not physical size. Small pistols use
            // an explicit allowlist that also covers appended extension sights.
            if (slot == TWLK_BattleRifleAttachmentSlot.Sight && customProfile?.allowedSightIds != null)
                list.RemoveAll(id => id != null && !customProfile.allowedSightIds.Contains(id));
            if (slot == TWLK_BattleRifleAttachmentSlot.Special && barrel != null)
                for (int i = list.Count - 1; i >= 0; i--)
                    if (list[i] != null && AttachmentDisabled(profile, slot, list[i], barrel)) list.RemoveAt(i);
            cached = list.ToArray();
            OptionCache[key] = cached; return SelectionOptions(profile, slot, barrel, cached);
        }

        // Preserve the original AppendOptions signature and its raw cached
        // catalog. Existing method references and legacy decoder tables survive.
        internal static string[] AppendRetainedOptions(string profile, TWLK_BattleRifleAttachmentSlot slot, string[] defaults, string barrel = null)
        {
            if (!TWLK_AttachmentSelection.PrimarySlot(slot)) return AppendOptions(profile, slot, defaults, barrel);
            Ensure();
            if (Attachments.Count == 0 && Profiles.Count == 0) return defaults;
            string key = profile + "|" + slot + "|" + (barrel ?? "");
            if (OptionCache.TryGetValue(key, out var cached)) return cached;
            var visible = AppendOptions(profile, slot, defaults, barrel);
            return OptionCache.TryGetValue(key, out cached) ? cached : visible;
        }

        private static string[] SelectionOptions(string profile, TWLK_BattleRifleAttachmentSlot slot, string barrel, string[] merged)
        {
            if (!TWLK_AttachmentSelection.PrimarySlot(slot)) return merged;
            string key = profile + "|" + slot + "|" + (barrel ?? "") + "|"
                + DefDatabase<TWLK_AttachmentSelectionDef>.AllDefsListForReading.Count;
            if (SelectionOptionCache.TryGetValue(key, out var cached)) return cached;
            cached = TWLK_AttachmentSelection.FilterMerged(profile, slot, merged);
            SelectionOptionCache[key] = cached; return cached;
        }

        internal static TWLK_AttachmentVisual Visual(string profile, string id, string barrel = null)
        {
            var def = Attachment(id);
            if (def?.visuals == null) return TWLK_FieldCommonMuzzles.Visual(profile, id, barrel);
            return def.visuals.FirstOrDefault(v => v.profile == profile && v.barrel == barrel && barrel != null)
                ?? def.visuals.FirstOrDefault(v => v.profile == profile && string.IsNullOrEmpty(v.barrel));
        }

        // Built-in receivers opt in explicitly; old profile-core resolution is unchanged.
        internal static bool HasBarrelCore(string profile, string barrel)
            => IsSlot(barrel, TWLK_BattleRifleAttachmentSlot.Barrel)
                && Supports(barrel, profile, TWLK_BattleRifleAttachmentSlot.Barrel, barrel)
                && !string.IsNullOrEmpty(Visual(profile, barrel, barrel)?.barrelCoreTexturePath);

        internal static TWLK_SourceImage BarrelCore(string profile, string barrel, bool withSight)
        {
            if (!HasBarrelCore(profile, barrel)) return null;
            string key = "barrel-core|" + profile + "|" + barrel + "|" + withSight;
            if (SourceCache.TryGetValue(key, out var cached)) return TWLK_AttachmentResolution.For(cached);
            var visual = Visual(profile, barrel, barrel);
            string path = withSight && !string.IsNullOrEmpty(visual.barrelCoreTexturePathWithSight)
                ? visual.barrelCoreTexturePathWithSight : visual.barrelCoreTexturePath;
            var source = TWLK_ContentAssets.Load(Attachment(barrel), new TWLK_AttachmentVisual
            {
                profile = profile, texturePath = path, sourcePackageId = visual.sourcePackageId,
                canvasWidth = visual.canvasWidth, canvasHeight = visual.canvasHeight,
                textureResolution = visual.textureResolution
            });
            if (source != null) SourceCache[key] = source;
            return TWLK_AttachmentResolution.For(source);
        }

        internal static TWLK_SourceImage Source(string profile, string token, string barrel = null, bool withoutIron = false)
        {
            Ensure();
            string key = profile + "|" + token + "|" + (barrel ?? "") + "|" + withoutIron;
            if (SourceCache.TryGetValue(key, out var source)) return TWLK_AttachmentResolution.For(source);
            if (token.StartsWith(AttachmentToken, StringComparison.Ordinal))
            {
                string id = token.Substring(AttachmentToken.Length);
                var attachment = Attachment(id);
                var visual = Visual(profile, id, barrel);
                source = TWLK_ContentAssets.LoadForBarrel(attachment, visual,
                    !withoutIron && attachment?.slot == TWLK_BattleRifleAttachmentSlot.Barrel
                        && !string.IsNullOrEmpty(visual?.texturePathWithIronSights)
                        ? visual.texturePathWithIronSights : null, barrel);
            }
            else if (token.StartsWith(ProfileToken, StringComparison.Ordinal))
            {
                var def = WeaponProfile(profile);
                if (def != null)
                {
                    bool optic = token.EndsWith("|optic", StringComparison.Ordinal);
                    var front = Visual(profile, barrel, barrel);
                    string replacement = optic ? front?.barrelCoreTexturePathWithSight : front?.barrelCoreTexturePath;
                    bool replace = !string.IsNullOrEmpty(replacement);
                    source = TWLK_ContentAssets.Load(replace ? (Def)Attachment(barrel) : def, new TWLK_AttachmentVisual
                    {
                        profile = profile, texturePath = replace ? replacement
                            : optic ? def.coreTexturePathWithSight : def.coreTexturePath,
                        sourcePackageId = replace ? front.sourcePackageId : def.sourcePackageId,
                        canvasWidth = def.canvasWidth, canvasHeight = def.canvasHeight,
                        textureResolution = replace ? front.textureResolution : 1
                    });
                }
            }
            if (source != null) SourceCache[key] = source;
            return TWLK_AttachmentResolution.For(source);
        }

        // Default authored layer anchors remain immutable. A barrel-specific
        // rail station moves its mounted part by the same horizontal delta.
        internal static int MountShiftX(string profile, TWLK_AdjustableAttachment slot, string barrel, bool side)
        {
            var actualSlot = slot == TWLK_AdjustableAttachment.Laser && side ? TWLK_AdjustableAttachment.SideLaser : slot;
            var replacement = BarrelMount(profile, actualSlot, barrel, side);
            if (replacement != null)
            {
                string special = actualSlot == TWLK_AdjustableAttachment.Knife ? TWLK_RailKnifeMounts.DefName
                    : side ? TWLK_CommonParts.SideLasers[1] : null;
                var original = TWLK_AttachmentRailMetadata.LegacyMount(profile, actualSlot,
                    TWLK_WeaponAttachmentProfiles.DefaultBarrel(profile), special);
                int delta = original == null ? 0 : StationX(replacement) - StationX(original);
                return TWLK_AuthorWeaponArt.MountX(profile, actualSlot, barrel, side, delta);
            }
            // Legacy add-ons already bake their barrel-specific anchors. Only
            // the explicit replacement-core contract opts into station shifts.
            if (string.IsNullOrEmpty(Visual(profile, barrel, barrel)?.barrelCoreTexturePath)) return 0;
            string kind = TWLK_MuzzleAttachments.BarrelKind(barrel);
            var mounts = WeaponProfile(profile)?.mounts;
            var before = mounts?.FirstOrDefault(m => m.slot == slot && m.side == side && m.barrelKind == "*");
            var after = mounts?.FirstOrDefault(m => m.slot == slot && m.side == side && m.barrelKind == kind);
            if (before == null || after == null || after.rails == null) return 0;
            // Native rails do not draw a separate rail sprite; the first
            // authored adapter still records the same installation station.
            var a = before.rails?.FirstOrDefault(r => r.rail == before.defaultRail)
                ?? before.rails?.FirstOrDefault();
            var b = a == null ? null : after.rails.FirstOrDefault(r => r.rail == a.rail);
            return a == null || b == null ? 0 : b.left - a.left;
        }

        private static int StationX(TWLK_AttachmentRailMetadata.Mount mount)
        {
            if (mount.defaultRail == TWLK_RailChoice.Native)
                return mount.geometry.TryGetValue(TWLK_RailChoice.Native, out var native)
                    ? (int)native.x + (int)native.z / 2 : mount.railX;
            return mount.geometry.TryGetValue(mount.defaultRail, out var rail) ? (int)rail.x : mount.railX - mount.railWidth / 2;
        }

        internal static TWLK_AttachmentRailMetadata.Mount BarrelMount(string profile, TWLK_AdjustableAttachment actualSlot, string barrel, bool side)
        {
            Ensure();
            if (SlotDisabled(profile, actualSlot, barrel)) return null;
            string key = profile + "|" + actualSlot + "|" + barrel + "|" + side;
            if (BarrelMountCache.TryGetValue(key, out var cached)) return cached;
            var def = Attachment(barrel);
            if (def?.slot != TWLK_BattleRifleAttachmentSlot.Barrel || def.profiles?.Count != 1 || !def.Supports(profile, barrel)) return null;
            string kind = TWLK_MuzzleAttachments.BarrelKind(barrel);
            var data = def.mountOverrides?.FirstOrDefault(m => m.slot == actualSlot && m.side == side && m.barrelKind == kind)
                ?? def.mountOverrides?.FirstOrDefault(m => m.slot == actualSlot && m.side == side && m.barrelKind == "*");
            var result = data == null ? null : BuildMount(data);
            if (result != null)
            {
                var station = data.rails?.FirstOrDefault(r => r.rail == data.defaultRail) ?? data.rails?.FirstOrDefault();
                if (station != null)
                {
                    result.railX = station.left + station.width / 2;
                    result.railY = station.top;
                    result.railWidth = station.width;
                }
            }
            BarrelMountCache[key] = result;
            return result;
        }

        internal static TWLK_AttachmentRailMetadata.Mount Mount(string profile, TWLK_AdjustableAttachment slot, string kind, bool side)
        {
            var def = WeaponProfile(profile);
            if (def?.mounts == null) return null;
            string key = profile + "|" + slot + "|" + kind + "|" + side;
            if (MountCache.TryGetValue(key, out var cached)) return cached;
            var data = def.mounts.FirstOrDefault(m => m.slot == slot && m.side == side && m.barrelKind == kind)
                ?? def.mounts.FirstOrDefault(m => m.slot == slot && m.side == side && m.barrelKind == "*");
            if (data == null) return null;
            var result = BuildMount(data);
            MountCache[key] = result; return result;
        }

        private static TWLK_AttachmentRailMetadata.Mount BuildMount(TWLK_WeaponMount data)
        {
            var result = new TWLK_AttachmentRailMetadata.Mount { native = data.native, allowed = data.allowed,
                defaultRail = data.defaultRail, fitNative = data.autoY, minX = data.minX, maxX = data.maxX, minY = data.minY, maxY = data.maxY };
            result.allowedMask = 0;
            foreach (string choice in (data.allowed ?? "").Split('|'))
                if (Enum.TryParse(choice, out TWLK_RailChoice rail)) result.allowedMask |= 1u << (int)rail;
            if (data.rails != null) foreach (var rail in data.rails)
            {
                result.geometry[rail.rail] = new UnityEngine.Vector4(rail.left, rail.top, rail.width, rail.height);
                result.flip = rail.flip;
                if (rail.rail == TWLK_RailChoice.Rail1) result.fit1 = rail.autoY;
                else if (rail.rail == TWLK_RailChoice.Rail5) result.fit5 = rail.autoY;
                else if (rail.rail == TWLK_RailChoice.Rail2) result.fit2 = rail.autoY;
                else if (rail.rail == TWLK_RailChoice.Rail4) result.fit4 = rail.autoY;
            }
            return result;
        }

        // Barrel slot policy helpers; appended to preserve existing generated member names.
        // A null barrel denotes the profile-wide catalog, as in existing APIs.
        // Callers operating on an instance supply its effective barrel identity.
        public static bool SlotDisabled(string profile, TWLK_AdjustableAttachment slot, string barrel = null)
        {
            if(TWLK_AuthorWeaponContacts.Disabled9A47(profile,slot,barrel))return true;
            if(TWLK_AuthorWeaponContacts.DisabledAuthor(profile,slot,barrel))return true;
            var sites = DisabledSlotsFor(profile, barrel);
            return sites != null && sites.Contains(slot);
        }

        internal static bool CatalogSlotDisabled(string profile, TWLK_BattleRifleAttachmentSlot slot, string barrel)
        {
            switch (slot)
            {
                case TWLK_BattleRifleAttachmentSlot.Sight: return SlotDisabled(profile, TWLK_AdjustableAttachment.Sight, barrel);
                case TWLK_BattleRifleAttachmentSlot.Grip: return SlotDisabled(profile, TWLK_AdjustableAttachment.Grip, barrel);
                case TWLK_BattleRifleAttachmentSlot.Muzzle: return SlotDisabled(profile, TWLK_AdjustableAttachment.Muzzle, barrel);
                case TWLK_BattleRifleAttachmentSlot.Special:
                    return SlotDisabled(profile, TWLK_AdjustableAttachment.Laser, barrel)
                        && SlotDisabled(profile, TWLK_AdjustableAttachment.SideLaser, barrel)
                        && SlotDisabled(profile, TWLK_AdjustableAttachment.Knife, barrel);
                default: return false;
            }
        }

        internal static bool AttachmentDisabled(string profile, TWLK_BattleRifleAttachmentSlot slot, string id, string barrel)
        {
            if (slot != TWLK_BattleRifleAttachmentSlot.Special) return CatalogSlotDisabled(profile, slot, barrel);
            if (id == null) return false;
            var physical = TWLK_RailKnifeMounts.IsKnife(id) ? TWLK_AdjustableAttachment.Knife
                : TWLK_CommonParts.IsSideLaser(id) ? TWLK_AdjustableAttachment.SideLaser : TWLK_AdjustableAttachment.Laser;
            return SlotDisabled(profile, physical, barrel);
        }

        internal static List<TWLK_AdjustableAttachment> DisabledSlotsFor(string profile, string barrel)
        {
            if (string.IsNullOrEmpty(barrel)) return null;
            profile = TWLK_WeaponAttachmentProfiles.Normalize(profile);
            barrel = TWLK_CommonAttachmentRemoval.CanonicalId(barrel);
            var def = Attachment(barrel);
            return def != null && def.slot == TWLK_BattleRifleAttachmentSlot.Barrel && def.Supports(profile, barrel)
                ? def.disabledSlots : null;
        }
    }
}
