using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using Verse;

namespace TWLK
{
    // Pixel coordinates refer to the existing 1024px author canvas, with Y down.
    // One isotropic registration per direction applies to skin, every expression,
    // optical-loss variant and complete fallback. Hair/addons keep their anchors.
    public sealed class TWLK_FaceCanvasRegistration
    {
        public float scale = 1f;
        public float offsetX;
        public float offsetY;
        public TWLK_FaceSoftening softening;
    }

    public static class TWLK_OrdinaryFaceCanvas
    {
        private static readonly Dictionary<TWLK_TiantuFaceDef, Dictionary<GraphicMeshSet, GraphicMeshSet>> cache =
            new Dictionary<TWLK_TiantuFaceDef, Dictionary<GraphicMeshSet, GraphicMeshSet>>();

        public static GraphicMeshSet Meshes(Pawn pawn, GraphicMeshSet original)
        {
            var face = TWLK_TiantuOrdinaryFaceUtility.Face(pawn);
            if (face == null || original == null || pawn.Drawer.renderer.CurRotDrawMode == RotDrawMode.Dessicated ||
                (face.southRegistration == null && face.eastRegistration == null && face.northRegistration == null))
                return original;
            if (!cache.TryGetValue(face, out var sets))
                cache.Add(face, sets = new Dictionary<GraphicMeshSet, GraphicMeshSet>());
            if (sets.TryGetValue(original, out var result)) return result;
            result = new GraphicMeshSet(
                Register(original.MeshAt(Rot4.North), face.northRegistration, face.defName + " North", face.authoredFaceLayers),
                Register(original.MeshAt(Rot4.East), face.eastRegistration, face.defName + " East", face.authoredFaceLayers),
                Register(original.MeshAt(Rot4.South), face.southRegistration, face.defName + " South", face.authoredFaceLayers),
                Register(original.MeshAt(Rot4.West), face.eastRegistration, face.defName + " West", face.authoredFaceLayers));
            sets.Add(original, result);
            return result;
        }

        private static Mesh Register(Mesh original, TWLK_FaceCanvasRegistration registration, string name, bool clipTextureBounds)
        {
            if (registration == null) return original;
            Mesh result = registration.softening == null ? CopyMesh(original) :
                TWLK_FaceSoftening.Subdivide(original);
            result.name = "TWLK registered face " + name;
            Vector2[] uvs = result.uv;
            for (int i = 0; i < uvs.Length; i++)
            {
                // Inverse image registration; keep the original tilted head
                // surface, triangles and depth. Moving/scaling a child quad
                // instead can intersect the head or put facial layers on hair.
                // West already has mirrored UVs: do not mirror a second time.
                uvs[i] = new Vector2((uvs[i].x - registration.offsetX / 1024f) / registration.scale,
                    (uvs[i].y + registration.scale + registration.offsetY / 1024f - 1f) / registration.scale);
                if (registration.softening != null)
                {
                    var pixel = registration.softening.SourcePixel(new Vector2(uvs[i].x * 1024f, (1f - uvs[i].y) * 1024f));
                    uvs[i] = new Vector2(pixel.x / 1024f, 1f - pixel.y / 1024f);
                }
            }
            result.uv = uvs;
            var metadata = MeshPool.GetMetaData(original);
            MeshPool.EnsureMetaDataCached(result, metadata.size, metadata.flipped);
            // Registration expands UVs beyond [0,1]. At map distance the last
            // mip levels no longer have a transparent border, so Clamp can
            // stretch skin/eyes over the entire head quad. Bound the authored
            // surface itself while retaining both original triangle planes.
            if (clipTextureBounds)
            {
                Mesh bounded = TWLK_FaceTextureBounds.Clip(result);
                if (bounded != result) UnityEngine.Object.Destroy(result);
                result = bounded;
            }
            return result;
        }

        // Waylith 1.7's Object.Instantiate can return the original for a Mesh
        // without an engine clone factory. Never edit a shared head/hair mesh.
        public static Mesh CopyMesh(Mesh original)
        {
            var copy = new Mesh
            {
                name = original.name,
                vertices = (Vector3[])original.vertices.Clone(),
                uv = (Vector2[])original.uv.Clone(),
                triangles = (int[])original.triangles.Clone(),
                normals = (Vector3[])original.normals.Clone(),
                tangents = (Vector4[])original.tangents.Clone(),
                colors32 = (Color32[])original.colors32.Clone(),
                bounds = original.bounds
            };
            return copy;
        }
    }

    [HarmonyPatch(typeof(PawnRenderNode_Head), nameof(PawnRenderNode_Head.MeshSetFor))]
    public static class TWLK_OrdinaryHeadCanvas
    {
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(Pawn pawn, ref GraphicMeshSet __result)
        {
            __result = TWLK_OrdinaryFaceCanvas.Meshes(pawn, __result);
        }
    }
}
