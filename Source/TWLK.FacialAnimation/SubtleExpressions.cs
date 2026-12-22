using UnityEngine;
using Verse;

namespace TWLK.FA
{
    // Recombine each selected face's existing, approved features. No shared
    // human/legacy textures, new palette or texture work runs in the draw path.
    internal static class SubtleExpressions
    {
        internal static bool Friendly(FaceExpression expression) => expression == FaceExpression.Happy
            || expression == FaceExpression.Playful || expression == FaceExpression.Love;

        internal static string Frame(FaceExpression expression, string layer)
        {
            switch (expression)
            {
                case FaceExpression.Combat: return "combat";
                case FaceExpression.Pain: return "pain";
                case FaceExpression.Sleeping: return "sleep";
                case FaceExpression.Happy:
                case FaceExpression.Playful:
                case FaceExpression.Love: return "happy";
                // A troubled brow with closed lips, rather than the open pain
                // mouth, makes sadness and embarrassment restrained reactions.
                case FaceExpression.Sad: return layer == "Brow" ? "pain" : "combat";
                case FaceExpression.Embarrassed: return layer == "Brow" ? "pain" : "normal";
                case FaceExpression.Unimpressed: return layer == "Brow" ? "combat" : "normal";
                case FaceExpression.Tired:
                case FaceExpression.Silent: return layer == "Brow" ? "sleep" : "normal";
                default: return "normal";
            }
        }

        // A single slow blink during the brief tired reaction; no repeated eye
        // squeezing or new permanent closed/half-open face. FA still owns its
        // normal blink schedule outside this small window.
        internal static bool SlowBlink(FaceExpression expression, int age) =>
            expression == FaceExpression.Tired && age >= 54 && age < 78;

        internal static Vector3 Gaze(FaceExpression expression, Vector3 native)
        {
            switch (expression)
            {
                case FaceExpression.Sad:
                case FaceExpression.Tired:
                case FaceExpression.Silent: native.z -= .003f; break;
                case FaceExpression.Embarrassed: native.x += .003f; native.z -= .0025f; break;
                case FaceExpression.Unimpressed: native.x -= .0025f; break;
            }
            return new Vector3(Mathf.Clamp(native.x, -.006f, .006f), 0f, Mathf.Clamp(native.z, -.006f, .006f));
        }

        internal static Vector3 FeatureOffset(FaceExpression expression, string layer, Vector3 native)
        {
            // These critical frames keep their exact authored registration.
            if (expression == FaceExpression.Pain || expression == FaceExpression.Sleeping) return Vector3.zero;
            if (layer == "Mouth")
                return new Vector3(0f, 0f, Mathf.Clamp(native.z * .2f, -.0006f, .0006f));
            if (layer != "Brow") return Vector3.zero;
            float pose = expression == FaceExpression.Tired ? -.002f
                : expression == FaceExpression.Embarrassed ? .0015f
                : expression == FaceExpression.Silent ? -.0008f : 0f;
            return new Vector3(Mathf.Clamp(native.x * .2f, -.0008f, .0008f), 0f,
                Mathf.Clamp(native.z * .2f + pose, -.003f, .002f));
        }

        // One shared, individual phase for persistent contexts prevents their
        // Absolute tick/ID preserves phase across saves without touching Rand.
        internal static bool ContextWindow(Pawn pawn, int tick, int duration = 120)
        {
            uint phase = (uint)Gen.HashCombineInt(pawn.thingIDNumber, 63187) % 900u;
            return ((long)tick + phase) % 900L < duration;
        }
    }
}
