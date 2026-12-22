using System;
using System.Collections.Concurrent;
using UnityEngine;
using Verse;

namespace TWLK
{
    // Hair, tail and ordinary brows already consume story.HairColor. Ears use
    // the same color with the authored fixed-pink/metal region excluded by the
    // vanilla complex-cutout red mask. No CPU per-dye texture is generated.
    public static class TWLK_TiantuLinkedHair
    {
        private const string OriginalEarRoot = "Things/Pawn/Tiantu/Ears/";
        private const string LinkedEarRoot = "Things/Pawn/Tiantu/EarLinkedColor/";
        private static readonly ConcurrentDictionary<string, bool> available = new ConcurrentDictionary<string, bool>(StringComparer.Ordinal);
        public static Graphic EarGraphic(Pawn pawn, string originalPath, Graphic fallback)
        {
            if (!TWLK_TiantuUtility.IsTiantuPawn(pawn) || pawn.story == null ||
                originalPath == null || !originalPath.StartsWith(OriginalEarRoot, StringComparison.Ordinal)) return fallback;
            string path = LinkedEarRoot + originalPath.Substring(OriginalEarRoot.Length);
            if (!available.TryGetValue(path, out bool ready))
            {
                ready = ContentFinder<Texture2D>.Get(path + "_south", false) != null &&
                    ContentFinder<Texture2D>.Get(path + "_southm", false) != null &&
                    ContentFinder<Texture2D>.Get(path + "_eastm", false) != null &&
                    ContentFinder<Texture2D>.Get(path + "_northm", false) != null;
                available.TryAdd(path, ready);
                if (!ready) Log.WarningOnce("[TWLK] Linked ear assets missing; retaining original graphic: " + originalPath,
                    GenText.StableStringHash(path));
            }
            if (!ready) return fallback;
            return GraphicDatabase.Get<Graphic_Multi>(path, ShaderDatabase.CutoutComplex,
                fallback?.drawSize ?? Vector2.one, pawn.story.HairColor, Color.white);
        }
    }

}
