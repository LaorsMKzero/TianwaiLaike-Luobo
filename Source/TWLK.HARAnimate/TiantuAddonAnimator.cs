using HARAnimate.Animation;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace TWLK.HARAnimateCompat
{
    // Loaded only from the IfModActive compatibility folder. No changes to
    // global random state, graphics, body-part visibility or saved appearance.
    public sealed class TiantuAddonAnimator : IBodyAddonAnimator
    {
        public bool tail;
        public bool left;
        public bool Enabled => true;

        public BodyAddonTransform Evaluate(Pawn pawn, PawnDrawParms parms, bool rightFlip, int tick, int seed)
        {
            if (pawn == null || pawn.Dead || pawn.Downed || !pawn.Awake() || parms.Portrait)
                return BodyAddonTransform.Identity;
            int salt = tail ? 541 : left ? 137 : 389;
            float phase = Unit(seed, 7) * Mathf.PI * 2f;
            float breathing = Mathf.Sin(tick * .024f + phase);
            float flick = Flick(seed ^ salt, tick, tail ? 480 : 360, tail ? 88 : 64);
            if (tail)
            {
                // A short rabbit tail compresses slightly and twitches; it
                // does not use the long-tail sweep from the framework example.
                float angle = (breathing * .6f + flick * 2.4f) *
                    (parms.facing == Rot4.West ? -1f : 1f);
                Vector2 scale = new Vector2(1f + flick * .012f, 1f + breathing * .018f + flick * .02f);
                Vector2 pixel = parms.facing.IsHorizontal ? new Vector2(515f, 507f) : new Vector2(510f, 504f);
                return Around(pixel, new Vector2(1.5f, 1.5f), parms.facing, angle, scale);
            }

            var appearance = pawn.TryGetComp<Comp_TWLK_Tiantu>()?.earAppearance;
            string style = appearance?.defName;
            bool original = appearance == null || string.IsNullOrEmpty(appearance.earLeftTexPath);
            bool lop = original || style.EndsWith("LopLong") || style.EndsWith("LopShort");
            bool folded = !lop && (style.EndsWith("FoldTip") || style.EndsWith("FoldHalf"));
            float strength = lop ? .65f : folded ? .85f : 1f;
            float sign = parms.facing.IsHorizontal ? (parms.facing == Rot4.West ? -1f : 1f) :
                ((left ? 1f : -1f) * (parms.facing == Rot4.North ? -1f : 1f));
            float earAngle = sign * strength * (breathing * .65f + flick * 2.1f);
            Vector2 anchor;
            if (original)
                anchor = parms.facing.IsHorizontal ? new Vector2(488f, 350f) :
                    parms.facing == Rot4.South ? new Vector2(left ? 535f : 489f, 310f) :
                    new Vector2(left ? 490f : 535f, 355f);
            else if (parms.facing.IsHorizontal)
                anchor = new Vector2(488f, lop ? 390f : 370f);
            else
            {
                bool screenRight = left == (parms.facing == Rot4.South);
                anchor = new Vector2(screenRight ? 586f : 440f,
                    lop ? (parms.facing == Rot4.South ? 330f : 390f) : 365f);
            }
            Vector2 meshSize = pawn.story.headType.hairMeshSize;
            if (pawn.ageTracker.CurLifeStage.headSizeFactor.HasValue)
                meshSize *= pawn.ageTracker.CurLifeStage.headSizeFactor.Value;
            return Around(anchor, meshSize, parms.facing, earAngle, Vector2.one);
        }

        // Root is measured on the existing 1024px canvas. West mirrors East's
        // UVs. The Head parent's scale is applied later by the render tree.
        public static BodyAddonTransform Around(Vector2 pixel, Vector2 mesh, Rot4 facing, float angle, Vector2 scale)
        {
            Vector3 root = new Vector3((pixel.x / 1024f - .5f) * mesh.x, 0f,
                (.5f - pixel.y / 1024f) * mesh.y);
            if (facing == Rot4.West) root.x = -root.x;
            Vector3 rotated = Quaternion.AngleAxis(angle, Vector3.up) *
                new Vector3(root.x * scale.x, 0f, root.z * scale.y);
            return new BodyAddonTransform { Offset = root - rotated, Angle = angle, Scale = scale };
        }

        // Hashing is deterministic per pawn/ear and never consumes Verse.Rand.
        private static float Unit(int seed, int window)
        {
            unchecked
            {
                uint v = (uint)seed ^ ((uint)window * 747796405u);
                v = (v ^ (v >> 16)) * 2246822519u;
                v = (v ^ (v >> 13)) * 3266489917u;
                return ((v ^ (v >> 16)) & 0xffffff) / 16777216f;
            }
        }

        private static float Flick(int seed, int tick, int window, int duration)
        {
            int shifted = tick + (int)(Unit(seed, 1) * window);
            int index = shifted / window;
            if (Unit(seed, index + 31) >= .48f) return 0f;
            int start = (int)(Unit(seed, index + 91) * (window - duration));
            float t = (shifted % window - start) / (float)duration;
            if (t <= 0f || t >= 1f) return 0f;
            float envelope = Mathf.Sin(t * Mathf.PI);
            return Mathf.Sin(t * Mathf.PI * 4f) * envelope * envelope;
        }
    }
}
