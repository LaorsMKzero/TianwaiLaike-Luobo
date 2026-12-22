using System;
using System.Collections.Concurrent;
using UnityEngine;
using Verse;

namespace TWLK
{
    // These are complete authored eye pictures. Apertures are prepared offline;
    // rendering only chooses cached graphics, never paints or generates textures.
    [StaticConstructorOnStartup]
    public static class TWLK_TiantuEyeStyles
    {
        public const string Default = "01";
        public static readonly string[] Styles = { "01", "02", "03", "04", "05", "06", "07", "08", "09", "10", "11" };
        private const string Root = "Things/Pawn/Tiantu/EyeStyles/";
        private static readonly string[] Faces = { "ClearMoe02", "RoundJoy", "CalmBlade", "WrySmile", "LittleFang" };
        private static readonly ConcurrentDictionary<TWLK_TiantuFaceDef, bool> available =
            new ConcurrentDictionary<TWLK_TiantuFaceDef, bool>();
        private static readonly ConcurrentDictionary<string, Graphic> graphics =
            new ConcurrentDictionary<string, Graphic>(StringComparer.Ordinal);

        static TWLK_TiantuEyeStyles()
        {
            // ContentFinder and sampler configuration belong to the load thread,
            // before a parallel pawn renderer can ask for a face's mesh/graphics.
            foreach (string name in Faces)
                Enabled(DefDatabase<TWLK_TiantuFaceDef>.GetNamedSilentFail("TWLK_TiantuFace" + name));
        }

        public static string Normalize(string id)
        {
            // Fixed small set; no allocation or RNG during render cache checks.
            if (id != null && id.Length == 2 &&
                (id[0] == '0' && id[1] >= '1' && id[1] <= '9' || id == "10" || id == "11")) return id;
            return Default;
        }
        public static string Name(string id) => ("TWLK_EyeStyle_" + Normalize(id)).Translate();
        public static Texture2D Texture(string id) => ContentFinder<Texture2D>.Get(Root + "Masters/" + Normalize(id), false);

        private static string FaceName(TWLK_TiantuFaceDef face)
        {
            if (face == null || !face.separatedEyeColors) return null;
            foreach (string name in Faces)
                if (face.defName == "TWLK_TiantuFace" + name &&
                    face.faceTexPath == "Things/Pawn/Tiantu/Faces/" + name + "/Layers") return name;
            return null;
        }

        private static bool ReadyTexture(string faceName, Texture2D texture)
        {
            if (texture == null) return false;
            bool quality = faceName == "ClearMoe02" && texture.width == 512 && texture.height == 256;
            if (!quality && (texture.width != 256 || texture.height != 128)) return false;
            texture.wrapMode = TextureWrapMode.Clamp;
            // Load/cache construction only: no per-frame texture processing.
            if (quality) texture.filterMode = FilterMode.Trilinear;
            return true;
        }

        public static bool Enabled(TWLK_TiantuFaceDef face)
        {
            if (face == null) return false;
            if (available.TryGetValue(face, out bool ready)) return ready;
            string name = FaceName(face);
            if (name == null) { available.TryAdd(face, false); return false; }
            ready = true;
            foreach (string id in Styles)
            foreach (string variant in new[] { "", "LeftOnly/", "RightOnly/" })
            foreach (string direction in new[] { "south", "east", "north", "west" })
            {
                Texture2D texture = ContentFinder<Texture2D>.Get(Root + name + "/" + id + "/" + variant + "normal_" + direction, false);
                ready &= ReadyTexture(name, texture);
            }
            available.TryAdd(face, ready);
            if (!ready) Log.WarningOnce("[TWLK] Complete eye style assets are incomplete for " + face.defName +
                "; preserving its previous layered face.", GenText.StableStringHash(face.defName) ^ 196101623);
            return ready;
        }

        public static Graphic Graphic(TWLK_TiantuFaceDef face, string style, int eyeMask)
        {
            if (eyeMask == 0 || !Enabled(face)) return null;
            string path = Root + FaceName(face) + "/" + Normalize(style) + "/" +
                TWLK_TiantuOrdinaryFaceUtility.EyeVariant(eyeMask) + "normal";
            return graphics.GetOrAdd(path, value =>
            {
                Graphic graphic = GraphicDatabase.Get<Graphic_Multi>(value,
                    TWLK_TiantuOrdinaryFaceUtility.LayerShader(face, "Pupil"), Vector2.one, Color.white);
                foreach (Rot4 rotation in Rot4.AllRotations) graphic.MatAt(rotation);
                return graphic;
            });
        }

        // Prebaked positions keep the visible aperture fixed on the head.
        // Frame selection is constant work; no texture editing or allocation occurs
        // in the animation worker. The full authored image moves inside its mask.
        public static int GazeIndex(Vector3 offset)
        {
            int x = offset.x < -.002f ? 0 : offset.x > .002f ? 2 : 1;
            int z = offset.z < -.002f ? 0 : offset.z > .002f ? 2 : 1;
            return z * 3 + x;
        }

        public static Graphic Graphic(TWLK_TiantuFaceDef face, string style, int eyeMask, int gazeIndex)
        {
            if (gazeIndex < 0 || gazeIndex > 8 || gazeIndex == 4) return Graphic(face, style, eyeMask);
            if (eyeMask == 0 || !Enabled(face)) return null;
            string path = Root + FaceName(face) + "/" + Normalize(style) + "/Gaze/" + gazeIndex + "/" +
                TWLK_TiantuOrdinaryFaceUtility.EyeVariant(eyeMask) + "normal";
            if (graphics.TryGetValue(path, out Graphic found)) return found;
            bool ready = true;
            foreach (string direction in new[] { "south", "east", "north", "west" })
            {
                Texture2D texture = ContentFinder<Texture2D>.Get(path + "_" + direction, false);
                ready &= ReadyTexture(FaceName(face), texture);
            }
            if (!ready)
            {
                // Asset failure retains the selected intact eye at its safe center.
                Graphic center = Graphic(face, style, eyeMask);
                graphics.TryAdd(path, center);
                Log.WarningOnce("[TWLK] Eye gaze aperture unavailable; using the selected centered eye: " + path,
                    GenText.StableStringHash(path) ^ 196101624);
                return center;
            }
            return graphics.GetOrAdd(path, value =>
            {
                Graphic graphic = GraphicDatabase.Get<Graphic_Multi>(value,
                    TWLK_TiantuOrdinaryFaceUtility.LayerShader(face, "Pupil"), Vector2.one, Color.white);
                foreach (Rot4 rotation in Rot4.AllRotations) graphic.MatAt(rotation);
                return graphic;
            });
        }

        // Same registered head geometry and transparent clamp border as the lids.
        // Only UVs map the prepared (384,416,256,128) eye aperture on the canvas.
        public static GraphicMeshSet Meshes(GraphicMeshSet original) => TWLK_TiantuLashes.Meshes(original);
    }
}
