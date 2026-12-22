using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace TWLK
{
    // Approved cross-face mouth compositions. Tusi Yuan face assets and the
    // Tusi Yuan mouth option on other faces are full 256px canvases; older
    // 1024-space crops remain for the other face-specific mouth options.
    [StaticConstructorOnStartup]
    public static class TWLK_TiantuMouthStyles
    {
        public static readonly string[] Styles = { "ClearMoe02", "RoundJoy", "CalmBlade", "WrySmile", "LittleFang", "TusiYuan" };
        private const string Root = "Things/Pawn/Tiantu/MouthStyles/";
        private static readonly ConcurrentDictionary<TWLK_TiantuFaceDef, bool> available = new ConcurrentDictionary<TWLK_TiantuFaceDef, bool>();
        private static readonly Dictionary<(TWLK_TiantuFaceDef Face, string Style), Dictionary<GraphicMeshSet, GraphicMeshSet>> meshes = new Dictionary<(TWLK_TiantuFaceDef Face, string Style), Dictionary<GraphicMeshSet, GraphicMeshSet>>();

        static TWLK_TiantuMouthStyles()
        {
            foreach (string name in Styles) Enabled(DefDatabase<TWLK_TiantuFaceDef>.GetNamedSilentFail("TWLK_TiantuFace" + name));
        }

        public static string FaceName(TWLK_TiantuFaceDef face)
        {
            if (face == null) return null;
            foreach (string name in Styles)
                if (face.defName == "TWLK_TiantuFace" + name && face.faceTexPath == "Things/Pawn/Tiantu/Faces/" + name + "/Layers") return name;
            return null;
        }
        public static string Normalize(string style, TWLK_TiantuFaceDef face)
        {
            foreach (string name in Styles) if (name == style) return name;
            return FaceName(face) ?? Styles[0];
        }
        public static string Selected(Pawn pawn)
        {
            var comp = pawn?.GetComp<Comp_TWLK_Tiantu>();
            return Normalize(comp?.mouthStyle, comp?.face);
        }
        public static string Name(string style) => ("TWLK_MouthStyle_" + style).Translate();

        public static bool Enabled(TWLK_TiantuFaceDef face)
        {
            if (face == null) return false;
            if (available.TryGetValue(face, out bool ready)) return ready;
            string name = FaceName(face);
            if (name == null) { available.TryAdd(face, false); return false; }
            ready = true;
            foreach (string style in Styles)
            foreach (string frame in new[] { "normal", "happy", "combat", "pain", name == "TusiYuan" ? "sleep" : "closed", "talk" })
            foreach (string dir in new[] { "south", "east", "north", "west" })
            {
                bool fullCanvas = name == "TusiYuan" || style == "TusiYuan";
                int expectedWidth = fullCanvas ? 256 : 192;
                int expectedHeight = fullCanvas ? 256 : 96;
                var texture = ContentFinder<Texture2D>.Get(Root + name + "/" + style + "/" + frame + "_" + dir, false);
                if (texture == null || texture.width != expectedWidth || texture.height != expectedHeight) ready = false;
                else { texture.wrapMode = TextureWrapMode.Clamp; texture.filterMode = FilterMode.Trilinear; }
            }
            available.TryAdd(face, ready);
            if (!ready) Log.WarningOnce("[TWLK] Mouth style assets incomplete for " + face.defName + "; retaining its original mouth.", GenText.StableStringHash(face.defName) ^ 231061023);
            return ready;
        }

        public static string Prefix(Pawn pawn)
        {
            var face = TWLK_TiantuOrdinaryFaceUtility.Face(pawn);
            return Enabled(face) ? Root + FaceName(face) + "/" + Selected(pawn) + "/" : face?.faceTexPath + "/Mouth/";
        }

        // Separate salted avalanche hashes avoid correlations with the existing
        // face/body choices and do not consume the world's combat/event RNG.
        private static int Choice(int pawnId, uint salt, int count)
        {
            unchecked
            {
                uint x = (uint)pawnId ^ salt;
                x ^= x >> 16; x *= 0x7feb352d; x ^= x >> 15; x *= 0x846ca68b; x ^= x >> 16;
                return (int)(x % (uint)count);
            }
        }
        public static void InitializeNewAppearance(Pawn pawn)
        {
            var comp = pawn?.GetComp<Comp_TWLK_Tiantu>();
            if (comp == null || comp.initialized || !TWLK_TiantuOrdinaryFaceUtility.SupportsLayeredFace(pawn)) return;
            comp.mouthStyle = Normalize(comp.mouthStyle, comp.face);
            if (TWLK_TiantuProfiles.HasTusiYuanProfile(pawn)) return;
            if (Enabled(comp.face)) comp.mouthStyle = Styles[Choice(pawn.thingIDNumber, 0x4d6f7574, Styles.Length)];
            if (TWLK_TiantuEyeStyles.Enabled(comp.face)) comp.eyeStyle = TWLK_TiantuEyeStyles.Styles[Choice(pawn.thingIDNumber, 0x45796573, TWLK_TiantuEyeStyles.Styles.Length)];
        }

        public static void Apply(Pawn pawn, string style)
        {
            var comp = pawn?.GetComp<Comp_TWLK_Tiantu>();
            if (comp == null || !Enabled(comp.face)) return;
            comp.mouthStyle = Normalize(style, comp.face);
            pawn.Drawer?.renderer?.SetAllGraphicsDirty();
            PortraitsCache.SetDirty(pawn);
        }
        public static GraphicMeshSet Meshes(GraphicMeshSet original, TWLK_TiantuFaceDef face, string style)
        {
            if (original == null || !Enabled(face) || FaceName(face) == "TusiYuan" || style == "TusiYuan")
                return original;
            lock (meshes)
            {
                var key = (face, style);
                if (!meshes.TryGetValue(key, out var sets)) meshes.Add(key, sets = new Dictionary<GraphicMeshSet, GraphicMeshSet>());
                if (sets.TryGetValue(original, out var found)) return found;
                var result = new GraphicMeshSet(Crop(original.MeshAt(Rot4.North)), Crop(original.MeshAt(Rot4.East)), Crop(original.MeshAt(Rot4.South)), Crop(original.MeshAt(Rot4.West)));
                sets.Add(original, result);
                return result;
            }
        }
        private static Mesh Crop(Mesh original)
        {
            const float x = 432f, y = 480f, w = 192f, h = 96f;
            var result = TWLK_OrdinaryFaceCanvas.CopyMesh(original);
            var uv = result.uv;
            for (int i = 0; i < uv.Length; i++) uv[i] = new Vector2((uv[i].x * 1024f - x) / w, (uv[i].y * 1024f - (1024f - y - h)) / h);
            result.uv = uv;
            var meta = MeshPool.GetMetaData(original);
            MeshPool.EnsureMetaDataCached(result, meta.size, meta.flipped);
            var bounded = TWLK_FaceTextureBounds.Clip(result);
            if (bounded != result) UnityEngine.Object.Destroy(result);
            return bounded;
        }
    }
}
