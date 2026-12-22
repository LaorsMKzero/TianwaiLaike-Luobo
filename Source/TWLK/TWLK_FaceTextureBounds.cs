using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace TWLK
{
    // Clip each existing triangle in UV space. Interpolating all attributes
    // preserves the head's tilted surface and diagonal, including west UVs.
    internal static class TWLK_FaceTextureBounds
    {
        private struct Vertex
        {
            public Vector3 position, normal;
            public Vector2 uv;
            public Vector4 tangent;
            public Color color;
            public static Vertex Between(Vertex a, Vertex b, float t) => new Vertex {
                position = Vector3.LerpUnclamped(a.position, b.position, t),
                normal = Vector3.LerpUnclamped(a.normal, b.normal, t),
                uv = Vector2.LerpUnclamped(a.uv, b.uv, t),
                tangent = Vector4.LerpUnclamped(a.tangent, b.tangent, t),
                color = Color.LerpUnclamped(a.color, b.color, t)
            };
        }
        internal static Mesh Clip(Mesh source)
        {
            var positions = source.vertices; var uv = source.uv;
            bool outside = false;
            foreach (var p in uv) if (p.x < 0f || p.x > 1f || p.y < 0f || p.y > 1f) { outside = true; break; }
            if (!outside) return source;
            var normals = source.normals; var tangents = source.tangents; var colors = source.colors32;
            var indices = source.triangles;
            var output = new List<Vertex>(); var triangles = new List<int>();
            for (int i = 0; i < indices.Length; i += 3)
            {
                var polygon = new List<Vertex>(3);
                for (int c = 0; c < 3; c++)
                {
                    int index = indices[i + c];
                    polygon.Add(new Vertex { position = positions[index], uv = uv[index],
                        normal = normals.Length == positions.Length ? normals[index] : Vector3.up,
                        tangent = tangents.Length == positions.Length ? tangents[index] : Vector4.zero,
                        color = colors.Length == positions.Length ? (Color)colors[index] : Color.white });
                }
                polygon = Plane(polygon, 0, 0f, true);
                polygon = Plane(polygon, 0, 1f, false);
                polygon = Plane(polygon, 1, 0f, true);
                polygon = Plane(polygon, 1, 1f, false);
                int start = output.Count;
                output.AddRange(polygon);
                for (int c = 1; c + 1 < polygon.Count; c++)
                { triangles.Add(start); triangles.Add(start + c); triangles.Add(start + c + 1); }
            }
            var pOut = new Vector3[output.Count]; var uvOut = new Vector2[output.Count];
            var nOut = new Vector3[output.Count]; var tOut = new Vector4[output.Count]; var cOut = new Color32[output.Count];
            for (int i = 0; i < output.Count; i++)
            {
                var v = output[i]; pOut[i] = v.position; uvOut[i] = v.uv;
                nOut[i] = v.normal; tOut[i] = v.tangent; cOut[i] = v.color;
            }
            var result = new Mesh { name = source.name + " texture bounds", vertices = pOut, uv = uvOut, triangles = triangles.ToArray() };
            if (normals.Length == positions.Length) result.normals = nOut;
            if (tangents.Length == positions.Length) result.tangents = tOut;
            if (colors.Length == positions.Length) result.colors32 = cOut;
            result.RecalculateBounds();
            var meta = MeshPool.GetMetaData(source);
            MeshPool.EnsureMetaDataCached(result, meta.size, meta.flipped);
            return result;
        }
        private static List<Vertex> Plane(List<Vertex> polygon, int axis, float boundary, bool keepAbove)
        {
            var result = new List<Vertex>();
            if (polygon.Count == 0) return result;
            Vertex previous = polygon[polygon.Count - 1];
            float previousDistance = (previous.uv[axis] - boundary) * (keepAbove ? 1f : -1f);
            foreach (var current in polygon)
            {
                float distance = (current.uv[axis] - boundary) * (keepAbove ? 1f : -1f);
                if ((distance >= 0f) != (previousDistance >= 0f))
                {
                    var crossing = Vertex.Between(previous, current, previousDistance / (previousDistance - distance));
                    crossing.uv[axis] = boundary;
                    result.Add(crossing);
                }
                if (distance >= 0f) result.Add(current);
                previous = current; previousDistance = distance;
            }
            return result;
        }
    }
}
