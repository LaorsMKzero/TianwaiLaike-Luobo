using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using UnityEngine;
using Verse;

namespace TWLK
{
    public enum TWLK_HealthColumn { Left, Right }
    public enum TWLK_HealthCardKind { Module, BodyPart }

    public sealed class TWLK_HealthReading
    {
        public float Fraction { get; }
        public bool Missing { get; }
        public string Value { get; }
        public string Detail { get; }
        public TWLK_HealthReading(float fraction, string value, string detail = null, bool missing = false)
        {
            if (float.IsNaN(fraction) || float.IsInfinity(fraction)) throw new ArgumentException("Health fraction must be finite.");
            Fraction = Mathf.Clamp01(fraction); Value = value; Detail = detail; Missing = missing;
        }
    }

    /// <summary>Providers are shared per Def and must not retain a pawn, mutate health or draw UI.</summary>
    public interface ITWLK_HealthStatusProvider
    {
        TWLK_HealthReading Read(Pawn pawn, TWLK_HealthModuleDef definition, IReadOnlyList<BodyPartRecord> parts);
    }

    public sealed class TWLK_HealthModuleDef : Def
    {
        public int apiVersion = TWLK_ExtensionApi.Version;
        public TWLK_HealthCardKind kind;
        public TWLK_HealthColumn column;
        public BodyPartDef part;
        public int occurrence = -1;
        public List<ThingDef> races;
        public List<string> appearancePrefixes;
        public int sortOrder;
        public Type providerClass;
        public string maskPath;
        public string sourcePackageId;
        public bool ordinaryPortraitMask;
        private ITWLK_HealthStatusProvider provider;

        internal ITWLK_HealthStatusProvider Provider => providerClass == null ? null :
            provider ?? (provider = (ITWLK_HealthStatusProvider)Activator.CreateInstance(providerClass));

        public bool AppliesTo(Pawn pawn) => pawn != null &&
            (races == null || races.Count == 0 || races.Contains(pawn.def)) &&
            (appearancePrefixes == null || appearancePrefixes.Count == 0 ||
                appearancePrefixes.Contains(TWLK_TiantuProfiles.Appearance(pawn)?.healthTexturePrefix));

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string e in base.ConfigErrors()) yield return e;
            if (apiVersion != TWLK_ExtensionApi.Version) yield return "Unsupported health module API version: " + apiVersion;
            if (!Enum.IsDefined(typeof(TWLK_HealthCardKind), kind) || !Enum.IsDefined(typeof(TWLK_HealthColumn), column))
                yield return "Unsupported health card kind or column.";
            if (part == null && providerClass == null) yield return "Health module requires a body part or a status provider.";
            if (kind == TWLK_HealthCardKind.BodyPart && (part == null || occurrence < 0 || providerClass != null))
                yield return "BodyPart cards require one occurrence and use native health; custom readings belong to Module cards.";
            if (occurrence < -1) yield return "Health occurrence must be -1 (all) or nonnegative.";
            if (providerClass != null && (!typeof(ITWLK_HealthStatusProvider).IsAssignableFrom(providerClass) ||
                providerClass.IsAbstract || providerClass.GetConstructor(Type.EmptyTypes) == null))
                yield return "Health provider must implement ITWLK_HealthStatusProvider with a public parameterless constructor.";
            if (!string.IsNullOrEmpty(maskPath) && (!TWLK_ContentAssets.IsContentPath(maskPath) || part == null || occurrence < 0))
                yield return "Mask requires a relative texture path and one body part occurrence.";
        }
    }

    public static class TWLK_HealthExtensions
    {
        private static int count = -1;
        private static TWLK_HealthModuleDef[] definitions = Array.Empty<TWLK_HealthModuleDef>();
        private sealed class MaskEntry { internal Texture2D Texture; internal long Bytes; internal int Frame; }
        private sealed class PawnModules { internal int Count = -1; internal string Appearance; internal TWLK_HealthModuleDef[] Definitions; }
        private static readonly Dictionary<TWLK_HealthModuleDef, MaskEntry> Masks = new Dictionary<TWLK_HealthModuleDef, MaskEntry>();
        private static readonly ConditionalWeakTable<Pawn, PawnModules> ByPawn = new ConditionalWeakTable<Pawn, PawnModules>();
        private static long maskBytes;
        private static void Ensure()
        {
            int current = DefDatabase<TWLK_HealthModuleDef>.AllDefsListForReading.Count;
            if (current == count) return;
            var result = new List<TWLK_HealthModuleDef>();
            foreach (var def in DefDatabase<TWLK_HealthModuleDef>.AllDefsListForReading)
            {
                string[] errors = def.ConfigErrors().ToArray();
                if (errors.Length > 0) Log.Error("[TWLK] Invalid health module " + def.modContentPack?.PackageId + "/" + def.defName + ": " + string.Join("; ", errors));
                else result.Add(def);
            }
            definitions = result.OrderBy(d => d.sortOrder).ThenBy(d => d.defName, StringComparer.Ordinal).ToArray();count = current;
        }

        public static IEnumerable<TWLK_HealthModuleDef> ModulesFor(Pawn pawn)
        {
            Ensure();if (pawn == null || definitions.Length == 0) return Array.Empty<TWLK_HealthModuleDef>();
            var cached = ByPawn.GetOrCreateValue(pawn);string appearance = TWLK_TiantuProfiles.Appearance(pawn)?.healthTexturePrefix;
            if (cached.Count != count || cached.Appearance != appearance)
            { cached.Definitions = definitions.Where(d => d.AppliesTo(pawn)).ToArray();cached.Count = count;cached.Appearance = appearance; }
            return Array.AsReadOnly(cached.Definitions);
        }

        public static IReadOnlyList<BodyPartRecord> PartsFor(Pawn pawn, TWLK_HealthModuleDef def)
        {
            var parts = pawn?.RaceProps?.body?.AllParts?.Where(p => p.def == def?.part).ToArray() ?? Array.Empty<BodyPartRecord>();
            return Array.AsReadOnly(def?.occurrence >= 0 ? parts.Skip(def.occurrence).Take(1).ToArray() : parts);
        }

        public static TWLK_HealthReading Read(Pawn pawn, TWLK_HealthModuleDef def)
        {
            if (def == null || !def.AppliesTo(pawn)) return null;
            var parts = PartsFor(pawn, def);
            try
            {
                if (def.Provider != null) return def.Provider.Read(pawn, def, parts);
                if (parts.Count == 0) return null;
                float current = 0, maximum = 0;bool missing = true;
                foreach (var part in parts)
                {
                    bool absent = pawn.health.hediffSet.PartIsMissing(part);
                    current += absent ? 0 : pawn.health.hediffSet.GetPartHealth(part);
                    maximum += part.def.GetMaxHealth(pawn);missing &= absent;
                }
                return new TWLK_HealthReading(maximum > 0 ? current / maximum : 1,
                    missing ? TWLK_Translation.Get("TWLK_Health_Missing") : (current / Mathf.Max(1, maximum)).ToStringPercent("F0"),
                    Mathf.RoundToInt(current) + " / " + Mathf.RoundToInt(maximum) + " HP", missing);
            }
            catch (Exception e)
            {
                Log.WarningOnce("[TWLK] Health provider failed " + def.modContentPack?.PackageId + "/" + def.defName + ": " + e.Message,
                    Gen.HashCombineInt(11984101, def.shortHash));
                return null;
            }
        }

        internal static Texture2D MaskFor(TWLK_HealthModuleDef def)
        {
            if (string.IsNullOrEmpty(def.maskPath) || !UnityData.IsInMainThread) return null;
            if (Masks.TryGetValue(def, out var cached)) { cached.Frame = Time.frameCount;return cached.Texture; }
            Texture2D result = null;
            Texture2D loaded = null;
            try
            {
                if (!TWLK_ContentAssets.TryResolveTexture(def, def.maskPath, out var path, def.sourcePackageId))
                    throw new ArgumentException("Missing mask " + def.maskPath);
                loaded = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!loaded.LoadImage(System.IO.File.ReadAllBytes(path))) throw new ArgumentException("Invalid PNG");
                var pixels = loaded.GetPixels32();
                for (int i = 0; i < pixels.Length; i++) pixels[i] = new Color32(255, 255, 255, pixels[i].a);
                loaded.SetPixels32(pixels);loaded.Apply();loaded.wrapMode = TextureWrapMode.Clamp;
                result = loaded;loaded = null;
            }
            catch (Exception e) { Log.Warning("[TWLK] Health mask failed " + def.modContentPack?.PackageId + "/" + def.defName + ": " + e.Message); }
            finally { if (loaded != null) UnityEngine.Object.Destroy(loaded); }
            long bytes = result == null ? 0 : (long)result.width * result.height * 4;
            Masks[def] = new MaskEntry { Texture = result, Bytes = bytes, Frame = Time.frameCount };maskBytes += bytes;
            if (Masks.Count > 32 || maskBytes > 64L * 1024 * 1024)
                foreach (var pair in Masks.OrderBy(p => p.Value.Frame).ToArray())
                {
                    if (Masks.Count <= 32 && maskBytes <= 64L * 1024 * 1024) break;
                    if (Time.frameCount - pair.Value.Frame < 2) continue; // Masks from the current draw remain valid.
                    Masks.Remove(pair.Key);maskBytes -= pair.Value.Bytes;
                    if (pair.Value.Texture != null)
                    { TWLK_TiantuHealthVisualization.ForgetExtensionMask(pair.Value.Texture);UnityEngine.Object.Destroy(pair.Value.Texture); }
                }
            return result;
        }
    }
}
