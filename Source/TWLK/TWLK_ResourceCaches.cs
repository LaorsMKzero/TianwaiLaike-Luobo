using System;
using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace TWLK
{
    // CPU-only entries. Eviction drops our reference; no consumer-owned resource is destroyed.
    internal sealed class TWLK_BudgetCache<TKey, TValue>
    {
        private sealed class Entry { internal TKey Key; internal TValue Value; internal long Weight; internal LinkedListNode<Entry> Node; }
        private readonly Dictionary<TKey, Entry> entries = new Dictionary<TKey, Entry>();
        private readonly LinkedList<Entry> order = new LinkedList<Entry>();
        private readonly int maxEntries;
        private readonly long maxBytes;
        private readonly Func<TValue, long> weight;
        internal int Count => entries.Count;
        internal long Bytes { get; private set; }
        internal TWLK_BudgetCache(int maxEntries, long maxBytes, Func<TValue, long> weight)
        { this.maxEntries = maxEntries; this.maxBytes = maxBytes; this.weight = weight; }
        internal bool TryGetValue(TKey key, out TValue value)
        {
            if (!entries.TryGetValue(key, out var entry)) { value = default; return false; }
            order.Remove(entry.Node);order.AddLast(entry.Node);value = entry.Value;return true;
        }
        internal TValue this[TKey key]
        {
            set
            {
                if (entries.TryGetValue(key, out var old)) { Bytes -= old.Weight;order.Remove(old.Node);entries.Remove(key); }
                var entry = new Entry { Key = key, Value = value, Weight = weight(value) };
                entry.Node = order.AddLast(entry);entries[key] = entry;Bytes += entry.Weight;
                while (order.Count > maxEntries || Bytes > maxBytes)
                { var first = order.First.Value;Bytes -= first.Weight;entries.Remove(first.Key);order.RemoveFirst(); }
            }
        }
        internal void Clear() { entries.Clear();order.Clear();Bytes = 0; }
        internal static long SourceBytes(TWLK_SourceImage source) =>
            ((long)(source?.Layer?.Pixels?.Length ?? 0) + (source?.NativeResolution?.Layer?.Pixels?.Length ?? 0)) * 4;
    }

    internal sealed class TWLK_WeakGraphicIndex
    {
        private readonly TWLK_BudgetCache<string, System.WeakReference<Graphic>> entries =
            new TWLK_BudgetCache<string, System.WeakReference<Graphic>>(512, long.MaxValue, _ => 0);
        internal bool TryGetValue(string key, out Graphic graphic)
        { graphic = null;return entries.TryGetValue(key, out var weak) && weak.TryGetTarget(out graphic); }
        internal Graphic this[string key] { set => entries[key] = new System.WeakReference<Graphic>(value); }
    }

    internal sealed class TWLK_WorldTextureCache
    {
        private readonly string prefix;
        internal TWLK_WorldTextureCache(string prefix) { this.prefix = prefix; }
        internal bool TryGetValue(string key, out Texture2D texture) => TWLK_ResourceCaches.WorldGet(prefix + key, out texture);
        internal Texture2D this[string key] { set => TWLK_ResourceCaches.WorldAdd(prefix + key, value); }
    }

    public readonly struct TWLK_ResourceSnapshot
    {
        public readonly int WorldTextureCount, PinnedTextureCount;
        public readonly long WorldTextureBytes, WorldBudgetBytes;
        internal TWLK_ResourceSnapshot(int count, int pinned, long bytes, long budget)
        { WorldTextureCount = count; PinnedTextureCount = pinned; WorldTextureBytes = bytes; WorldBudgetBytes = budget; }
    }

    public static class TWLK_ResourceCaches
    {
        public const long WorldBudgetBytes = 256L * 1024 * 1024;
        public const int MaxWorldTextures = 128;
        private sealed class WorldEntry
        {
            internal string Key;
            internal Texture2D Texture;
            internal long Bytes;
            internal int Frame;
            internal readonly List<System.WeakReference<Graphic>> Users = new List<System.WeakReference<Graphic>>();
            internal readonly List<Material> Materials = new List<Material>();
        }
        private static readonly Dictionary<string, WorldEntry> World = new Dictionary<string, WorldEntry>(StringComparer.Ordinal);
        private static readonly Dictionary<Texture2D, WorldEntry> ByTexture = new Dictionary<Texture2D, WorldEntry>();
        private static long bytes;
        private const int WorldTrimRetryFrames = 30;
        private static bool attemptedWorldTrim;
        private static int lastWorldTrimFrame;
        private static readonly List<WorldEntry> trimCandidates = new List<WorldEntry>();
        private static readonly Comparison<WorldEntry> oldestWorldEntryFirst = (a, b) => a.Frame.CompareTo(b.Frame);
        private static bool Pinned(WorldEntry entry)
        {
            for (int i = entry.Users.Count - 1; i >= 0; i--)
                if (entry.Users[i].TryGetTarget(out _)) return true;
                else entry.Users.RemoveAt(i);
            return false;
        }
        internal static bool WorldGet(string key, out Texture2D texture)
        {
            TrimUnusedWorldResources();
            if (World.TryGetValue(key, out var entry) && entry.Texture != null)
            { texture = entry.Texture;entry.Frame = Time.frameCount;return true; }
            texture = null;return false;
        }
        internal static void WorldAdd(string key, Texture2D texture)
        {
            if (texture == null || World.ContainsKey(key)) return;
            var entry = new WorldEntry { Key = key, Texture = texture, Frame = Time.frameCount, Bytes = (long)texture.width * texture.height * 4 };
            World[key] = entry;ByTexture[texture] = entry;bytes += entry.Bytes;TrimUnusedWorldResources();
        }
        internal static Graphic CreateGraphic(Texture2D texture, Shader shader, Vector2 size, Color color, Color colorTwo)
        {
            var graphic = new OwnedGraphic(texture, shader, size, color, colorTwo);
            if (ByTexture.TryGetValue(texture, out var entry))
            { entry.Users.Add(new System.WeakReference<Graphic>(graphic));entry.Materials.Add(graphic.MatSingle); }
            return graphic;
        }
        // No GraphicDatabase or MatPool entries: native resources can be released only after all CLR Graphic references disappear.
        private sealed class OwnedGraphic : Graphic_Single
        {
            private readonly Texture2D texture;
            private readonly Vector2 originalSize;
            internal OwnedGraphic(Texture2D texture, Shader shader, Vector2 size, Color primary, Color secondary)
            {
                this.texture = texture;originalSize = size;drawSize = TWLK_VanillaTextureOutline.DrawSize(texture, size);color = primary;colorTwo = secondary;path = texture.name;
                mat = new Material(shader) { mainTexture = texture, color = primary, name = "TWLK owned weapon material" };
                if (mat.HasProperty("_ColorTwo")) mat.SetColor("_ColorTwo", secondary);
            }
            public override Graphic GetColoredVersion(Shader shader, Color primary, Color secondary) =>
                CreateGraphic(texture, shader, originalSize, primary, secondary);
        }
        public static TWLK_ResourceSnapshot Snapshot()
        {
            int pinned = 0;foreach (var entry in World.Values) if (Pinned(entry)) pinned++;
            return new TWLK_ResourceSnapshot(World.Count, pinned, bytes, WorldBudgetBytes);
        }
        public static void TrimUnusedWorldResources()
        {
            if (!UnityData.IsInMainThread || World.Count <= MaxWorldTextures && bytes <= WorldBudgetBytes) return;
            int frame = Time.frameCount;
            long elapsed = (long)frame - lastWorldTrimFrame;
            // Graphic liveness can change only after GC. Rechecking every lookup
            // cannot help an all-pinned cache; retry after a short frame cooldown.
            // New entries also observe this bound, while retaining the 32-frame
            // construction grace below. A frame-counter reset permits a retry.
            if (attemptedWorldTrim && elapsed >= 0 && elapsed < WorldTrimRetryFrames) return;
            attemptedWorldTrim = true;
            lastWorldTrimFrame = frame;
            try
            {
                trimCandidates.AddRange(World.Values);
                trimCandidates.Sort(oldestWorldEntryFirst);
                foreach (var entry in trimCandidates)
                {
                    if (World.Count <= MaxWorldTextures && bytes <= WorldBudgetBytes) break;
                    // A short construction grace protects stock prewarm and the texture before its Graphic is attached.
                    if (frame - entry.Frame < 32 || Pinned(entry)) continue;
                    World.Remove(entry.Key);ByTexture.Remove(entry.Texture);bytes -= entry.Bytes;
                    foreach (var material in entry.Materials) if (material != null) UnityEngine.Object.Destroy(material);
                    if (entry.Texture != null) UnityEngine.Object.Destroy(entry.Texture);
                }
            }
            finally { trimCandidates.Clear(); }
        }
    }
}
