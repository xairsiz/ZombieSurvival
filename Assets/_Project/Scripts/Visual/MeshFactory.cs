using System.Collections.Generic;
using UnityEngine;

namespace ZS
{
    /// <summary>
    /// Generates the soft, rounded placeholder meshes used everywhere (rounded boxes, cones, prisms, rocks).
    /// Meshes are cached by their parameters so identical parts share one mesh.
    /// </summary>
    public static class MeshFactory
    {
        static readonly Dictionary<string, Mesh> cache = new Dictionary<string, Mesh>();

        public static IEnumerable<Mesh> CachedMeshes => cache.Values;
        public static void ClearCache() => cache.Clear();

        static string Q(float v) => Mathf.RoundToInt(v * 1000f).ToString();

        static bool TryGet(string key, out Mesh m) => cache.TryGetValue(key, out m) && m != null;

        static Mesh Store(string key, Mesh m)
        {
            m.name = key;
            cache[key] = m;
            return m;
        }

        // ------------------------------------------------------------------ primitives from Unity
        public static Mesh Primitive(PrimitiveType type)
        {
            string key = "prim_" + type;
            if (TryGet(key, out var m)) return m;
            var go = GameObject.CreatePrimitive(type);
            m = go.GetComponent<MeshFilter>().sharedMesh;
            if (Application.isPlaying) Object.Destroy(go); else Object.DestroyImmediate(go);
            cache[key] = m; // built-in asset, don't rename
            return m;
        }

        public static Mesh Sphere => Primitive(PrimitiveType.Sphere);
        public static Mesh Capsule => Primitive(PrimitiveType.Capsule);
        public static Mesh Cylinder => Primitive(PrimitiveType.Cylinder);
        public static Mesh Quad => Primitive(PrimitiveType.Quad);

        // ------------------------------------------------------------------ rounded box
        /// <summary>
        /// Bevel steps used when a caller does not ask for a number. 2 (about 300 triangles a box) suits things seen up
        /// close: weapons, items, hands. The town is built with 1 (about 108): a house is made of hundreds of boxes and
        /// at 100 m+ the extra triangles are smaller than a pixel, which is the slowest thing a GPU can draw.
        /// </summary>
        public static int DefaultBevelSteps = 2;

        /// <summary>Box of the given size centered on the origin with smoothly rounded edges.</summary>
        public static Mesh RoundedBox(Vector3 size, float radius, int seg = -1)
        {
            if (seg < 1) seg = DefaultBevelSteps;
            size = new Vector3(Mathf.Max(0.002f, size.x), Mathf.Max(0.002f, size.y), Mathf.Max(0.002f, size.z));
            float maxR = Mathf.Min(size.x, Mathf.Min(size.y, size.z)) * 0.5f;
            radius = Mathf.Clamp(radius, 0.0005f, maxR * 0.999f);
            string key = $"rbox_{Q(size.x)}_{Q(size.y)}_{Q(size.z)}_{Q(radius)}_{seg}";
            if (TryGet(key, out var cached)) return cached;
            return Store(key, BuildRoundedBox(size, radius, seg));
        }

        static float[] AxisCoords(float h, float r, int seg)
        {
            var c = new float[(seg + 1) * 2];
            for (int i = 0; i <= seg; i++)
            {
                // uniform angular spacing across the bevel
                float a = Mathf.PI * 0.25f * (1f - (float)i / seg);
                float off = r - r * Mathf.Tan(a);
                c[i] = -h + off;
                c[c.Length - 1 - i] = h - off;
            }
            return c;
        }

        static Mesh BuildRoundedBox(Vector3 size, float r, int seg)
        {
            Vector3 h = size * 0.5f;
            Vector3 inner = h - Vector3.one * r;
            float[][] coords = { AxisCoords(h.x, r, seg), AxisCoords(h.y, r, seg), AxisCoords(h.z, r, seg) };
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();

            // (normal axis, sign, u axis, v axis) chosen so Cross(U,V) == N
            int[,] faces = { { 0, 1, 1, 2 }, { 0, -1, 2, 1 }, { 1, 1, 2, 0 }, { 1, -1, 0, 2 }, { 2, 1, 0, 1 }, { 2, -1, 1, 0 } };
            for (int f = 0; f < 6; f++)
            {
                int na = faces[f, 0], sign = faces[f, 1], ua = faces[f, 2], va = faces[f, 3];
                float[] cu = coords[ua], cv = coords[va];
                int start = verts.Count;
                for (int iv = 0; iv < cv.Length; iv++)
                for (int iu = 0; iu < cu.Length; iu++)
                {
                    Vector3 p = Vector3.zero;
                    p[na] = h[na] * sign;
                    p[ua] = cu[iu];
                    p[va] = cv[iv];
                    Vector3 c = new Vector3(Mathf.Clamp(p.x, -inner.x, inner.x), Mathf.Clamp(p.y, -inner.y, inner.y), Mathf.Clamp(p.z, -inner.z, inner.z));
                    Vector3 d = p - c;
                    Vector3 n = d.sqrMagnitude > 1e-12f ? d.normalized : AxisVec(na) * sign;
                    verts.Add(c + n * r);
                    norms.Add(n);
                    uvs.Add(new Vector2(p[ua], p[va]));
                }
                int cols = cu.Length;
                for (int iv = 0; iv < cv.Length - 1; iv++)
                for (int iu = 0; iu < cols - 1; iu++)
                {
                    int p00 = start + iv * cols + iu;
                    int p10 = p00 + 1;       // +U
                    int p01 = p00 + cols;    // +V
                    int p11 = p01 + 1;
                    tris.Add(p00); tris.Add(p10); tris.Add(p11);
                    tris.Add(p00); tris.Add(p11); tris.Add(p01);
                }
            }

            var mesh = new Mesh();
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        static Vector3 AxisVec(int a) => a == 0 ? Vector3.right : a == 1 ? Vector3.up : Vector3.forward;

        // ------------------------------------------------------------------ cone (base at y=0, tip at y=height)
        public static Mesh Cone(float radius, float height, int seg = 10)
        {
            string key = $"cone_{Q(radius)}_{Q(height)}_{seg}";
            if (TryGet(key, out var m)) return m;
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var tris = new List<int>();
            float slope = radius / height;
            for (int i = 0; i <= seg; i++)
            {
                float a = i / (float)seg * Mathf.PI * 2f;
                Vector3 dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                Vector3 n = new Vector3(dir.x, slope, dir.z).normalized;
                verts.Add(dir * radius); norms.Add(n);
                verts.Add(new Vector3(0, height, 0)); norms.Add(n);
            }
            for (int i = 0; i < seg; i++)
            {
                int b = i * 2;
                tris.Add(b); tris.Add(b + 1); tris.Add(b + 2);
            }
            int center = verts.Count;
            verts.Add(Vector3.zero); norms.Add(Vector3.down);
            for (int i = 0; i <= seg; i++)
            {
                float a = i / (float)seg * Mathf.PI * 2f;
                verts.Add(new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * radius); norms.Add(Vector3.down);
            }
            for (int i = 0; i < seg; i++) { tris.Add(center); tris.Add(center + 1 + i); tris.Add(center + 2 + i); }
            m = new Mesh();
            m.SetVertices(verts); m.SetNormals(norms); m.SetTriangles(tris, 0); m.RecalculateBounds();
            return Store(key, m);
        }

        // ------------------------------------------------------------------ triangular prism (gables, tents)
        /// <summary>Triangle cross-section in XY (base on y=0, apex at y=height), extruded along Z.</summary>
        public static Mesh Prism(float width, float height, float depth)
        {
            string key = $"prism_{Q(width)}_{Q(height)}_{Q(depth)}";
            if (TryGet(key, out var m)) return m;
            float w = width * 0.5f, d = depth * 0.5f;
            Vector3 a = new Vector3(-w, 0, 0), b = new Vector3(w, 0, 0), c = new Vector3(0, height, 0);
            var verts = new List<Vector3>();
            var tris = new List<int>();
            void Tri(Vector3 p0, Vector3 p1, Vector3 p2) { int s = verts.Count; verts.Add(p0); verts.Add(p1); verts.Add(p2); tris.Add(s); tris.Add(s + 1); tris.Add(s + 2); }
            void Quad(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3) { Tri(p0, p1, p2); Tri(p0, p2, p3); }
            Vector3 zf = new Vector3(0, 0, d), zb = new Vector3(0, 0, -d);
            Tri(a + zb, c + zb, b + zb);         // back (-Z)
            Tri(a + zf, b + zf, c + zf);         // front (+Z)
            Quad(a + zb, a + zf, c + zf, c + zb); // left slope
            Quad(b + zb, c + zb, c + zf, b + zf); // right slope
            Quad(a + zb, b + zb, b + zf, a + zf); // bottom
            m = new Mesh();
            m.SetVertices(verts); m.SetTriangles(tris, 0);
            m.RecalculateNormals(); m.RecalculateBounds();
            return Store(key, m);
        }

        // ------------------------------------------------------------------ lumpy rock / blob (icosphere + noise)
        public static Mesh Blob(int seed, float lumpiness = 0.25f, int subdivisions = 2)
        {
            string key = $"blob_{seed}_{Q(lumpiness)}_{subdivisions}";
            if (TryGet(key, out var m)) return m;
            var verts = new List<Vector3>();
            var tris = new List<int>();
            float t = (1f + Mathf.Sqrt(5f)) / 2f;
            verts.AddRange(new[]
            {
                new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0),
                new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t),
                new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1)
            });
            for (int i = 0; i < verts.Count; i++) verts[i] = verts[i].normalized;
            tris.AddRange(new[]
            {
                0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
                3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1
            });
            var mid = new Dictionary<long, int>();
            int Mid(int i0, int i1)
            {
                long k = i0 < i1 ? ((long)i0 << 32) + i1 : ((long)i1 << 32) + i0;
                if (mid.TryGetValue(k, out int idx)) return idx;
                verts.Add(((verts[i0] + verts[i1]) * 0.5f).normalized);
                mid[k] = verts.Count - 1;
                return verts.Count - 1;
            }
            for (int s = 0; s < subdivisions; s++)
            {
                var nt = new List<int>();
                for (int i = 0; i < tris.Count; i += 3)
                {
                    int a = tris[i], b = tris[i + 1], c = tris[i + 2];
                    int ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                    nt.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
                }
                tris = nt;
            }
            var rng = new System.Random(seed);
            float ox = (float)rng.NextDouble() * 100f, oy = (float)rng.NextDouble() * 100f;
            for (int i = 0; i < verts.Count; i++)
            {
                Vector3 v = verts[i];
                float n = Mathf.PerlinNoise(v.x * 1.3f + ox, v.z * 1.3f + v.y * 0.7f + oy);
                verts[i] = v * (1f + (n - 0.5f) * 2f * lumpiness) * 0.5f;
            }
            m = new Mesh();
            m.SetVertices(verts); m.SetTriangles(tris, 0);
            m.RecalculateNormals(); m.RecalculateBounds();
            return Store(key, m);
        }
    }
}
