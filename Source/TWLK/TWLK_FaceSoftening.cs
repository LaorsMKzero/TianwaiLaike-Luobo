using System.Collections.Generic;
using UnityEngine;

namespace TWLK
{
    // Shared by skin, fixed eye folds, animation layers and complete fallback.
    // Coordinates are on each face's existing 1024px source, before registration.
    public sealed class TWLK_FaceSoftening
    {
        public float cheekWidth = .18f;
        public float cheekCenterX = 512f;
        public float chinLift = 16f;
        public float chinCenterX = 512f;
        // Widen the lower-jaw transition without changing central chin height.
        public float chinRadiusX = 85f;
        public float eyeScaleX = 1.16f;
        public float eyeScaleY = 1.30f;
        public List<Vector2> eyeCenters = new List<Vector2>();

        private static float Smooth(float low, float high, float value) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(low, high, value));

        private Vector2 Round(Vector2 p)
        {
            float x = p.x + (p.x - cheekCenterX) * cheekWidth * Smooth(450f, 550f, p.y);
            float center = (p.x - chinCenterX) / chinRadiusX;
            float y = p.y - chinLift * Smooth(550f, 625f, p.y) * Mathf.Exp(-center * center);
            return new Vector2(x, y);
        }

        public Vector2 SourcePixel(Vector2 displayed)
        {
            // Invert the gentle cheek/chin deformation; the contraction is
            // bounded well below one for the authored profiles.
            Vector2 p = displayed;
            for (int i = 0; i < 8; i++) p = displayed - (Round(p) - p);
            Vector2 shift = Vector2.zero;
            foreach (Vector2 center in eyeCenters)
            {
                Vector2 d = p - center;
                float radius = Mathf.Sqrt(d.x * d.x / (62f * 62f) + d.y * d.y / (48f * 48f));
                float weight = 1f - Smooth(.45f, 1f, radius);
                shift.x += d.x * (1f - 1f / eyeScaleX) * weight;
                shift.y += d.y * (1f - 1f / eyeScaleY) * weight;
            }
            return p - shift;
        }

        private struct Vertex
        {
            internal Vector3 position;
            internal Vector2 uv;
            internal Vertex(Vector3 p, Vector2 t) { position = p; uv = t; }
        }

        // Split each ORIGINAL triangle at a small UV grid around the head.
        // Interpolate its positions, including Y, so the native diagonal/back
        // lift remains exact. All layers get the identical cached surface.
        internal static Mesh Subdivide(Mesh source)
        {
            Vector3[] positions = source.vertices;
            Vector2[] sourceUvs = source.uv;
            int[] indices = source.triangles;
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            var lookup = new Dictionary<Vector2Int, int>();
            var cuts = new List<float> { 0f, 320f / 1024f };
            for (int p = 352; p <= 672; p += 8) cuts.Add(p / 1024f);
            cuts.Add(704f / 1024f); cuts.Add(1f);
            for (int t = 0; t < indices.Length; t += 3)
            for (int x = 0; x + 1 < cuts.Count; x++)
            for (int y = 0; y + 1 < cuts.Count; y++)
            {
                var polygon = new List<Vertex>();
                for (int c = 0; c < 3; c++)
                {
                    int k = indices[t + c];
                    polygon.Add(new Vertex(positions[k], sourceUvs[k]));
                }
                polygon = Clip(polygon, 0, cuts[x], true);
                polygon = Clip(polygon, 0, cuts[x + 1], false);
                polygon = Clip(polygon, 1, cuts[y], true);
                polygon = Clip(polygon, 1, cuts[y + 1], false);
                if (polygon.Count < 3) continue;
                var corners = new List<int>();
                foreach (Vertex v in polygon)
                {
                    var key = new Vector2Int(Mathf.RoundToInt(v.uv.x * 1000000f), Mathf.RoundToInt(v.uv.y * 1000000f));
                    if (!lookup.TryGetValue(key, out int index))
                    {
                        index = vertices.Count; lookup.Add(key, index);
                        vertices.Add(v.position); uvs.Add(v.uv);
                    }
                    if (corners.Count == 0 || corners[corners.Count - 1] != index) corners.Add(index);
                }
                for (int c = 1; c + 1 < corners.Count; c++)
                {
                    if (corners[0] == corners[c] || corners[c] == corners[c + 1] || corners[0] == corners[c + 1]) continue;
                    triangles.Add(corners[0]); triangles.Add(corners[c]); triangles.Add(corners[c + 1]);
                }
            }
            var mesh = new Mesh { vertices = vertices.ToArray(), uv = uvs.ToArray() };
            mesh.SetTriangles(triangles.ToArray(), 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            return mesh;
        }

        private static List<Vertex> Clip(List<Vertex> polygon, int axis, float edge, bool above)
        {
            var result = new List<Vertex>();
            if (polygon.Count == 0) return result;
            Vertex previous = polygon[polygon.Count - 1];
            float previousDistance = (previous.uv[axis] - edge) * (above ? 1f : -1f);
            foreach (Vertex current in polygon)
            {
                float distance = (current.uv[axis] - edge) * (above ? 1f : -1f);
                if ((distance >= 0f) != (previousDistance >= 0f))
                {
                    float t = previousDistance / (previousDistance - distance);
                    result.Add(new Vertex(Vector3.LerpUnclamped(previous.position, current.position, t),
                        Vector2.LerpUnclamped(previous.uv, current.uv, t)));
                }
                if (distance >= 0f) result.Add(current);
                previous = current; previousDistance = distance;
            }
            return result;
        }
    }
}
