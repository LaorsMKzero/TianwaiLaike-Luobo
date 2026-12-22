using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using HARAnimate;
using HARAnimate.Animation;
using RimWorld;
using Verse;
using Verse.AI;

namespace TWLK.HARAnimateCompat
{
    // The framework cache does not include pose or appearance. Keep its refresh
    // interval for our five nodes, but invalidate immediately when those change.
    [StaticConstructorOnStartup]
    public static class TiantuAnimationCache
    {
        private static readonly ConditionalWeakTable<Pawn, PawnCache> Caches =
            new ConditionalWeakTable<Pawn, PawnCache>();

        static TiantuAnimationCache()
        {
            var method = AccessTools.Method(typeof(AnimatorCache), nameof(AnimatorCache.Get),
                new[] { typeof(Pawn), typeof(PawnDrawParms), typeof(int), typeof(string), typeof(int) });
            if (method == null) throw new MissingMethodException("HARAnimate.AnimatorCache.Get");
            new Harmony("laors.tianwailaike.luobo.haranimate.pose-cache").Patch(method,
                prefix: new HarmonyMethod(typeof(TiantuAnimationCache), nameof(Prefix)));
        }

        private static bool Prefix(Pawn pawn, PawnDrawParms parms, int addonId,
            string label, int tick, ref BodyAddonTransform __result)
        {
            if (pawn?.def?.defName != "TWLK_Tiantu" || !OwnLabel(label)) return true;
            var pose = new Pose
            {
                Facing = parms.facing,
                Portrait = parms.Portrait,
                Inactive = pawn.Dead || pawn.Destroyed || pawn.Downed || !pawn.Awake(),
                Appearance = pawn.TryGetComp<Comp_TWLK_Tiantu>()?.earAppearance,
                Head = pawn.story?.headType,
                Stage = pawn.ageTracker?.CurLifeStage,
                Refresh = Math.Max(1, HARAnimateSettings.CacheRefreshTick),
            };
            var cache = Caches.GetValue(pawn, _ => new PawnCache());
            var key = new NodeKey { Id = addonId, Label = label };
            lock (cache.Entries)
            {
                int slot = tick / pose.Refresh;
                Entry entry;
                if (!cache.Entries.TryGetValue(key, out entry))
                {
                    // Graphics rebuilds produce new node ids. Bound stale nodes
                    // without retaining the pawn or render tree globally.
                    if (cache.Entries.Count >= 64) cache.Entries.Clear();
                    entry = new Entry();
                    cache.Entries.Add(key, entry);
                }
                if (!entry.Initialized || entry.Slot != slot || !entry.Pose.Equals(pose))
                {
                    entry.Value = pose.Inactive || pose.Portrait
                        ? BodyAddonTransform.Identity
                        : AnimatorSystem.Evaluate(pawn, parms, label, tick);
                    entry.Slot = slot;
                    entry.Pose = pose;
                    entry.Initialized = true;
                }
                __result = entry.Value;
            }
            return false;
        }

        private static bool OwnLabel(string label)
        {
            switch (label)
            {
                case "TiantuRabbitEarLeftFrontBack":
                case "TiantuRabbitEarRightFrontBack":
                case "TiantuRabbitEarLeftSide":
                case "TiantuRabbitEarRightSide":
                case "TiantuRabbitTail": return true;
                default: return false;
            }
        }

        private sealed class PawnCache
        {
            public readonly Dictionary<NodeKey, Entry> Entries = new Dictionary<NodeKey, Entry>();
        }

        private sealed class Entry
        {
            public bool Initialized;
            public int Slot;
            public Pose Pose;
            public BodyAddonTransform Value;
        }

        private struct NodeKey : IEquatable<NodeKey>
        {
            public int Id;
            public string Label;
            public bool Equals(NodeKey other) => Id == other.Id && Label == other.Label;
            public override bool Equals(object obj) => obj is NodeKey && Equals((NodeKey)obj);
            public override int GetHashCode() => unchecked(Id * 397 ^ Label.GetHashCode());
        }

        private struct Pose : IEquatable<Pose>
        {
            public Rot4 Facing;
            public bool Portrait;
            public bool Inactive;
            public object Appearance;
            public object Head;
            public object Stage;
            public int Refresh;

            public bool Equals(Pose other) => Facing == other.Facing && Portrait == other.Portrait &&
                Inactive == other.Inactive && ReferenceEquals(Appearance, other.Appearance) &&
                ReferenceEquals(Head, other.Head) && ReferenceEquals(Stage, other.Stage) &&
                Refresh == other.Refresh;
        }
    }
}
