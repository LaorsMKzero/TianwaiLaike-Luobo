using System;
using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace TWLK.FA
{
    internal static class FaceMeshes
    {
        private static readonly Dictionary<Vector2, GraphicMeshSet> cache = new Dictionary<Vector2, GraphicMeshSet>();

        internal static GraphicMeshSet For(Vector2 headSize)
        {
            if (cache.TryGetValue(headSize, out GraphicMeshSet result)) return result;
            GraphicMeshSet head = MeshPool.GetMeshSetForSize(headSize.x, headSize.y);
            result = new GraphicMeshSet(Crop(head.MeshAt(Rot4.South), headSize, false),
                Crop(head.MeshAt(Rot4.West), headSize, true));
            cache.Add(headSize, result);
            return result;
        }

        private struct Vertex
        {
            internal Vector3 position;
            internal Vector2 uv;
            internal Vertex(Vector3 position, Vector2 uv) { this.position = position; this.uv = uv; }
        }

        private static Mesh Crop(Mesh source, Vector2 headSize, bool flipped)
        {
            // Native pawn quads have a fixed, nonplanar back lift independent
            // of width/height. Creating a smaller native quad keeps that lift
            // and intersects the head at the lower eyes. Clip BOTH original
            // triangles, retaining their shared diagonal and interpolated Y.
            // Scaling four corner heights alone would lose the diagonal kink.
            Vector3[] sourceVertices = source.vertices;
            Vector2[] sourceUvs = source.uv;
            int[] sourceTriangles = source.triangles;
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            float left = headSize.x * (384f / 1024f - .5f);
            float right = headSize.x * (640f / 1024f - .5f);
            float bottom = headSize.y * (.5f - 544f / 1024f);
            float top = headSize.y * (.5f - 416f / 1024f);
            for (int i = 0; i < sourceTriangles.Length; i += 3)
            {
                var polygon = new List<Vertex>();
                for (int corner = 0; corner < 3; corner++)
                {
                    int index = sourceTriangles[i + corner];
                    polygon.Add(new Vertex(sourceVertices[index], sourceUvs[index]));
                }
                polygon = Clip(polygon, 0, left, true);
                polygon = Clip(polygon, 0, right, false);
                polygon = Clip(polygon, 2, bottom, true);
                polygon = Clip(polygon, 2, top, false);
                int start = vertices.Count;
                foreach (Vertex vertex in polygon)
                {
                    Vector3 position = vertex.position;
                    // Display.GetOffset restores this crop center in world Z.
                    position.z -= headSize.y * (32f / 1024f);
                    vertices.Add(position);
                    uvs.Add(new Vector2((vertex.uv.x - 384f / 1024f) * 4f,
                        (vertex.uv.y - 480f / 1024f) * 8f));
                }
                for (int corner = 1; corner + 1 < polygon.Count; corner++)
                {
                    triangles.Add(start);
                    triangles.Add(start + corner);
                    triangles.Add(start + corner + 1);
                }
            }
            var mesh = new Mesh { name = "TWLK cropped head surface", vertices = vertices.ToArray(), uv = uvs.ToArray() };
            mesh.SetTriangles(triangles.ToArray(), 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            MeshPool.EnsureMetaDataCached(mesh, new Vector2(right - left, top - bottom), flipped);
            return mesh;
        }

        private static List<Vertex> Clip(List<Vertex> polygon, int axis, float boundary, bool keepAbove)
        {
            var result = new List<Vertex>();
            if (polygon.Count == 0) return result;
            Vertex previous = polygon[polygon.Count - 1];
            float previousDistance = (previous.position[axis] - boundary) * (keepAbove ? 1 : -1);
            foreach (Vertex current in polygon)
            {
                float distance = (current.position[axis] - boundary) * (keepAbove ? 1 : -1);
                if ((distance >= 0) != (previousDistance >= 0))
                {
                    float t = previousDistance / (previousDistance - distance);
                    result.Add(new Vertex(Vector3.LerpUnclamped(previous.position, current.position, t),
                        Vector2.LerpUnclamped(previous.uv, current.uv, t)));
                }
                if (distance >= 0) result.Add(current);
                previous = current;
                previousDistance = distance;
            }
            return result;
        }
    }
}
