using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace ZS.EditorTools.World
{
    /// <summary>
    /// The funfair's mesh accumulator (remaster 2026-11-30): many primitives become ONE mesh with a submesh per
    /// material, so a whole ride is one renderer. UVs are in metres, taken from the position in the mesh's own space,
    /// so neighbouring faces line up and a material's tiling is "metres per texture repeat". Every vertex has a
    /// tangent, so the PBR normal maps work. Faces are oriented from their intended normal, never by hand.
    /// </summary>
    public sealed class FunMesh
    {
        readonly List<Vector3> pos = new List<Vector3>();
        readonly List<Vector3> nrm = new List<Vector3>();
        readonly List<Vector4> tan = new List<Vector4>();
        readonly List<Vector2> uv = new List<Vector2>();
        readonly List<Material> mats = new List<Material>();
        readonly List<List<int>> subs = new List<List<int>>();
        readonly Stack<Matrix4x4> stack = new Stack<Matrix4x4>();
        public Matrix4x4 M = Matrix4x4.identity;
        public int Count => pos.Count;

        public void Push(Vector3 p, Quaternion r) { stack.Push(M); M = M * Matrix4x4.TRS(p, r, Vector3.one); }
        public void Pop() { M = stack.Pop(); }

        public void Clear()
        {
            pos.Clear(); nrm.Clear(); tan.Clear(); uv.Clear(); mats.Clear(); subs.Clear(); stack.Clear();
            M = Matrix4x4.identity;
        }

        List<int> Sub(Material m)
        {
            int i = mats.IndexOf(m);
            if (i < 0) { mats.Add(m); subs.Add(new List<int>()); i = mats.Count - 1; }
            return subs[i];
        }

        int Vert(Vector3 p, Vector3 n, Vector3 u, Vector2 tex)
        {
            pos.Add(M.MultiplyPoint3x4(p));
            nrm.Add(M.MultiplyVector(n).normalized);
            Vector3 t = M.MultiplyVector(u).normalized;
            tan.Add(new Vector4(t.x, t.y, t.z, 1f));
            uv.Add(tex);
            return pos.Count - 1;
        }

        void Tri(List<int> s, int a, int b, int c)
        {
            Vector3 fn = Vector3.Cross(pos[b] - pos[a], pos[c] - pos[a]);
            if (Vector3.Dot(fn, nrm[a] + nrm[b] + nrm[c]) >= 0f) { s.Add(a); s.Add(b); s.Add(c); }
            else { s.Add(a); s.Add(c); s.Add(b); }
        }

        void Quad(List<int> s, int a, int b, int c, int d)
        {
            Vector3 fn = Vector3.Cross(pos[b] - pos[a], pos[c] - pos[a]);
            if (fn.sqrMagnitude < 1e-12f) fn = Vector3.Cross(pos[c] - pos[a], pos[d] - pos[a]);
            if (Vector3.Dot(fn, nrm[a] + nrm[b] + nrm[c] + nrm[d]) >= 0f) { s.Add(a); s.Add(b); s.Add(c); s.Add(a); s.Add(c); s.Add(d); }
            else { s.Add(a); s.Add(c); s.Add(b); s.Add(a); s.Add(d); s.Add(c); }
        }

        // ------------------------------------------------------------------ flat faces
        /// <summary>Flat rectangle: centre, normal, an in-plane axis and half sizes along it and across it.</summary>
        public void Face(Vector3 c, Vector3 n, Vector3 u, float hu, float hv, Material m)
        {
            n = n.normalized; u = u.normalized;
            Vector3 v = Vector3.Cross(n, u);
            Vector3 wu = M.MultiplyVector(u).normalized, wv = M.MultiplyVector(v).normalized;
            var s = Sub(m);
            int a = Corner(c - u * hu - v * hv, n, u, wu, wv), b = Corner(c + u * hu - v * hv, n, u, wu, wv);
            int cc = Corner(c + u * hu + v * hv, n, u, wu, wv), d = Corner(c - u * hu + v * hv, n, u, wu, wv);
            Quad(s, a, b, cc, d);
        }

        int Corner(Vector3 p, Vector3 n, Vector3 u, Vector3 wu, Vector3 wv)
        {
            Vector3 wp = M.MultiplyPoint3x4(p);
            return Vert(p, n, u, new Vector2(Vector3.Dot(wp, wu), Vector3.Dot(wp, wv)));
        }

        /// <summary>Any flat quad from four corners (in order round the edge); faces the side given by want.</summary>
        public void Quad4(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 want, Material m)
        {
            Vector3 n = Vector3.Cross(p1 - p0, p2 - p0).normalized;
            if (Vector3.Dot(n, want) < 0f) n = -n;
            if (n.sqrMagnitude < 0.5f) n = want.normalized;
            Vector3 u = (p1 - p0).normalized;
            u = Vector3.ProjectOnPlane(u, n).normalized;
            if (u.sqrMagnitude < 0.5f) u = Vector3.ProjectOnPlane(Vector3.right, n).normalized;
            Vector3 wu = M.MultiplyVector(u).normalized, wv = M.MultiplyVector(Vector3.Cross(n, u)).normalized;
            var s = Sub(m);
            Quad(s, Corner(p0, n, u, wu, wv), Corner(p1, n, u, wu, wv), Corner(p2, n, u, wu, wv), Corner(p3, n, u, wu, wv));
        }

        /// <summary>A quad of a ground sheet with per-corner normals; UVs planar on x/z (in this mesh's space).</summary>
        public void GroundQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 na, Vector3 nb, Vector3 nc, Vector3 nd, Material m)
        {
            var s = Sub(m);
            Quad(s, GV(a, na), GV(b, nb), GV(c, nc), GV(d, nd));
        }

        int GV(Vector3 p, Vector3 n)
        {
            Vector3 wp = M.MultiplyPoint3x4(p);
            // tangent +x and bitangent cross(n, t) = -z for an upward normal, so v runs along -z
            return Vert(p, n, Vector3.right, new Vector2(wp.x, -wp.z));
        }

        public void Box(Vector3 c, Vector3 size, Material m) => Box(c, size, Quaternion.identity, m);

        public void Box(Vector3 c, Vector3 size, Quaternion r, Material m, bool bottom = true)
        {
            Push(c, r);
            Vector3 h = size * 0.5f;
            Face(new Vector3(h.x, 0, 0), Vector3.right, Vector3.back, h.z, h.y, m);
            Face(new Vector3(-h.x, 0, 0), Vector3.left, Vector3.forward, h.z, h.y, m);
            Face(new Vector3(0, 0, h.z), Vector3.forward, Vector3.right, h.x, h.y, m);
            Face(new Vector3(0, 0, -h.z), Vector3.back, Vector3.left, h.x, h.y, m);
            Face(new Vector3(0, h.y, 0), Vector3.up, Vector3.right, h.x, h.z, m);
            if (bottom) Face(new Vector3(0, -h.y, 0), Vector3.down, Vector3.right, h.x, h.z, m);
            Pop();
        }

        /// <summary>A beam of cross-section w x h from a to b (its "up" leans toward the hint).</summary>
        public void Beam(Vector3 a, Vector3 b, float w, float h, Material m, Vector3 upHint)
        {
            Vector3 d = b - a; float len = d.magnitude;
            if (len < 1e-4f) return;
            Vector3 f = d / len;
            Vector3 up = upHint.sqrMagnitude < 1e-6f ? Vector3.up : upHint.normalized;
            if (Mathf.Abs(Vector3.Dot(f, up)) > 0.99f) up = Mathf.Abs(f.z) < 0.9f ? Vector3.forward : Vector3.right;
            Box((a + b) * 0.5f, new Vector3(w, h, len), Quaternion.LookRotation(f, up), m);
        }

        public void Beam(Vector3 a, Vector3 b, float w, float h, Material m) => Beam(a, b, w, h, m, Vector3.up);

        // ------------------------------------------------------------------ round things
        /// <summary>Cylinder (or cone when r2 differs) from a to b with smooth sides.</summary>
        public void Cyl(Vector3 a, Vector3 b, float r, Material m, int seg = 10, bool caps = true, float r2 = -1f)
        {
            Vector3 d = b - a; float len = d.magnitude;
            if (len < 1e-4f) return;
            if (r2 < 0f) r2 = r;
            Push(a, Quaternion.FromToRotation(Vector3.up, d / len));
            var s = Sub(m);
            int start = Count;
            float rr = Mathf.Max(r, r2);
            for (int i = 0; i <= seg; i++)
            {
                float ang = i * Mathf.PI * 2f / seg;
                var nn = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                var u = new Vector3(Mathf.Sin(ang), 0f, -Mathf.Cos(ang));
                Vector3 n2 = (nn * len + Vector3.up * (r - r2)).normalized;
                float arc = -ang * rr;
                Vert(nn * r, n2, u, new Vector2(arc, 0f));
                Vert(nn * r2 + Vector3.up * len, n2, u, new Vector2(arc, len));
            }
            for (int i = 0; i < seg; i++)
            {
                int b0 = start + i * 2;
                Quad(s, b0, b0 + 2, b0 + 3, b0 + 1);
            }
            if (caps)
            {
                Cap(s, 0f, r, Vector3.down, seg);
                if (r2 > 0.0005f) Cap(s, len, r2, Vector3.up, seg);
            }
            Pop();
        }

        void Cap(List<int> s, float y, float r, Vector3 n, int seg)
        {
            int c = Vert(new Vector3(0, y, 0), n, Vector3.right, Vector2.zero);
            int first = Count;
            for (int i = 0; i <= seg; i++)
            {
                float ang = i * Mathf.PI * 2f / seg;
                var p = new Vector3(Mathf.Cos(ang) * r, y, Mathf.Sin(ang) * r);
                Vert(p, n, Vector3.right, new Vector2(p.x, p.z));
            }
            for (int i = 0; i < seg; i++) Tri(s, c, first + i, first + i + 1);
        }

        /// <summary>Smooth round tube through the points (a closed loop when loop is set).</summary>
        public void Tube(IList<Vector3> path, float r, Material m, int seg = 8, bool loop = false)
        {
            int n = path.Count;
            if (n < 2) return;
            var s = Sub(m);
            Vector3 t0 = (path[1] - path[0]).normalized;
            Vector3 nAxis = Vector3.Cross(t0, Mathf.Abs(t0.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            int start = Count;
            float along = 0f;
            int rings = loop ? n + 1 : n;
            for (int k = 0; k < rings; k++)
            {
                int i = k % n;
                Vector3 T;
                if (loop) T = (path[(i + 1) % n] - path[(i - 1 + n) % n]).normalized;
                else if (i == 0) T = (path[1] - path[0]).normalized;
                else if (i == n - 1) T = (path[n - 1] - path[n - 2]).normalized;
                else T = (path[i + 1] - path[i - 1]).normalized;
                if (T.sqrMagnitude < 1e-8f) T = t0;
                var proj = Vector3.ProjectOnPlane(nAxis, T);
                if (proj.sqrMagnitude < 1e-6f) proj = Vector3.Cross(T, Vector3.up);
                if (proj.sqrMagnitude < 1e-6f) proj = Vector3.Cross(T, Vector3.right);
                nAxis = proj.normalized;
                Vector3 B = Vector3.Cross(T, nAxis);
                if (k > 0) along += Vector3.Distance(path[i], path[(k - 1) % n]);
                for (int j = 0; j <= seg; j++)
                {
                    float ang = j * Mathf.PI * 2f / seg;
                    Vector3 rn = nAxis * Mathf.Cos(ang) + B * Mathf.Sin(ang);
                    Vert(path[i] + rn * r, rn, T, new Vector2(along, -ang * r));
                }
            }
            int cols = seg + 1;
            for (int k = 0; k < rings - 1; k++)
            for (int j = 0; j < seg; j++)
            {
                int a = start + k * cols + j;
                Quad(s, a, a + 1, a + cols + 1, a + cols);
            }
        }

        /// <summary>Revolves a profile (x = radius, y = height, listed bottom to top) round local Y at c.</summary>
        public void Lathe(Vector3 c, IList<Vector2> prof, Material m, int seg = 24, float a0 = 0f, float a1 = 360f)
        {
            var s = Sub(m);
            for (int j = 0; j < prof.Count - 1; j++)
            {
                Vector2 p0 = prof[j], p1 = prof[j + 1];
                Vector2 dir = p1 - p0;
                float plen = dir.magnitude;
                if (plen < 1e-5f) continue;
                Vector2 n2 = new Vector2(dir.y, -dir.x) / plen;
                int start = Count;
                for (int i = 0; i <= seg; i++)
                {
                    float ang = Mathf.Lerp(a0, a1, i / (float)seg) * Mathf.Deg2Rad;
                    float ca = Mathf.Cos(ang), sa = Mathf.Sin(ang);
                    var n = new Vector3(n2.x * ca, n2.y, n2.x * sa);
                    var u = new Vector3(sa, 0f, -ca);
                    float rr = Mathf.Max(p0.x, p1.x, 0.05f);
                    Vert(c + new Vector3(p0.x * ca, p0.y, p0.x * sa), n, u, new Vector2(-ang * rr, 0f));
                    Vert(c + new Vector3(p1.x * ca, p1.y, p1.x * sa), n, u, new Vector2(-ang * rr, plen));
                }
                for (int i = 0; i < seg; i++)
                {
                    int b0 = start + i * 2;
                    Quad(s, b0, b0 + 2, b0 + 3, b0 + 1);
                }
            }
        }

        /// <summary>Low-poly ellipsoid (balloons, globes, heads, coconuts).</summary>
        public void Sphere(Vector3 c, Vector3 radii, Material m, int seg = 10, int rings = 6)
        {
            var s = Sub(m);
            int start = Count;
            for (int k = 0; k <= rings; k++)
            {
                float lat = Mathf.PI * k / rings - Mathf.PI * 0.5f;
                for (int i = 0; i <= seg; i++)
                {
                    float lon = Mathf.PI * 2f * i / seg;
                    var dir = new Vector3(Mathf.Cos(lat) * Mathf.Cos(lon), Mathf.Sin(lat), Mathf.Cos(lat) * Mathf.Sin(lon));
                    var p = Vector3.Scale(dir, radii);
                    Vert(c + p, new Vector3(dir.x / Mathf.Max(radii.x, 1e-4f), dir.y / Mathf.Max(radii.y, 1e-4f), dir.z / Mathf.Max(radii.z, 1e-4f)).normalized,
                         new Vector3(Mathf.Sin(lon), 0f, -Mathf.Cos(lon)), new Vector2(-lon * radii.x, lat * radii.y));
                }
            }
            int cols = seg + 1;
            for (int k = 0; k < rings; k++)
            for (int i = 0; i < seg; i++)
            {
                int a = start + k * cols + i;
                Quad(s, a, a + 1, a + cols + 1, a + cols);
            }
        }

        static readonly Vector3[] Oct = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
        static readonly int[] OctF = { 0, 2, 4, 4, 2, 1, 1, 2, 5, 5, 2, 0, 0, 4, 3, 4, 1, 3, 1, 5, 3, 5, 0, 3 };

        /// <summary>A light bulb: an octahedron is enough once bloom has had its say.</summary>
        public void Bulb(Vector3 p, float r, Material m)
        {
            var s = Sub(m);
            int b = Count;
            for (int i = 0; i < 6; i++) Vert(p + Oct[i] * r, Oct[i], i < 2 ? Vector3.forward : Vector3.right, Vector2.zero);
            for (int i = 0; i < 24; i += 3) Tri(s, b + OctF[i], b + OctF[i + 1], b + OctF[i + 2]);
        }

        /// <summary>A rough rock: a noisy, squashed sphere.</summary>
        public void Rock(Vector3 c, Vector3 radii, int seed, Material m)
        {
            var s = Sub(m);
            int start = Count;
            const int seg = 9, rings = 6;
            var rng = new System.Random(seed);
            float[] bump = new float[(rings + 1) * (seg + 1)];
            for (int i = 0; i < bump.Length; i++) bump[i] = 0.78f + (float)rng.NextDouble() * 0.38f;
            for (int k = 0; k <= rings; k++)
            for (int i = 0; i <= seg; i++)
            {
                float lat = Mathf.PI * k / rings - Mathf.PI * 0.5f, lon = Mathf.PI * 2f * i / seg;
                var dir = new Vector3(Mathf.Cos(lat) * Mathf.Cos(lon), Mathf.Sin(lat), Mathf.Cos(lat) * Mathf.Sin(lon));
                float b = bump[k * (seg + 1) + (i % seg)];
                if (k == 0 || k == rings) b = 0.9f;
                var p = Vector3.Scale(dir * b, radii);
                Vert(c + p, dir, new Vector3(Mathf.Sin(lon), 0f, -Mathf.Cos(lon)), new Vector2(-lon * radii.x, lat * radii.y));
            }
            int cols = seg + 1;
            for (int k = 0; k < rings; k++)
            for (int i = 0; i < seg; i++)
            {
                int a = start + k * cols + i;
                Quad(s, a, a + 1, a + cols + 1, a + cols);
            }
            // faceted: rebuild normals from the faces later (RecalculateNormals on emit would smooth everything)
        }

        // ------------------------------------------------------------------ output
        public GameObject Emit(Transform parent, string name, bool shadows = true, bool isStatic = true)
        {
            if (pos.Count == 0) { Clear(); return null; }
            var mesh = new Mesh { name = name, indexFormat = pos.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(pos);
            mesh.SetNormals(nrm);
            mesh.SetTangents(tan);
            mesh.SetUVs(0, uv);
            int used = 0;
            for (int i = 0; i < subs.Count; i++) if (subs[i].Count > 0) used++;
            mesh.subMeshCount = used;
            var outMats = new List<Material>();
            int si = 0;
            for (int i = 0; i < subs.Count; i++)
            {
                if (subs[i].Count == 0) continue;
                mesh.SetTriangles(subs[i], si++, false);
                outMats.Add(mats[i]);
            }
            mesh.RecalculateBounds();
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = outMats.ToArray();
            mr.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            if (isStatic) GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
            Clear();
            return go;
        }
    }

    /// <summary>
    /// PBR materials for the funfair: URP Lit with Poly Haven texture sets (diffuse, OpenGL normal, AO/rough/metal).
    /// The AO/rough/metal map is repacked once into URP's mask layout (R metal, G occlusion, A smoothness). A colour
    /// given with a texture is the AVERAGE albedo wanted: the tint is worked out per channel from the texture's own
    /// average, so one grey plate texture can carry red, cream or teal paint and stay inside the PBR albedo range.
    /// </summary>
    public static class FunMat
    {
        public const string Art = "Assets/_Project/Art/Remaster/funfair";

        public struct Spec
        {
            public string tex; public bool hasCol; public Color col; public float tile, smooth, metal, normal;
            public bool metalMap; public Color emis; public float emisK; public bool clip; public bool hasTex;
        }

        static readonly Dictionary<string, Material> cache = new Dictionary<string, Material>();
        static readonly Dictionary<string, Color> avg = new Dictionary<string, Color>();
        static readonly Dictionary<string, Spec> specs = new Dictionary<string, Spec>();
        public static int Missing;

        static Spec T(string tex, float tile, float smooth = 1f, float normal = 1f, bool metalMap = false)
            => new Spec { tex = tex, hasTex = true, tile = tile, smooth = smooth, normal = normal, metalMap = metalMap, metal = 0f };
        static Spec TC(string tex, Color col, float tile, float smooth = 1f, float normal = 1f, bool metalMap = false)
        { var s = T(tex, tile, smooth, normal, metalMap); s.hasCol = true; s.col = col; return s; }
        static Spec Plain(Color col, float smooth, float metal = 0f) => new Spec { hasCol = true, col = col, smooth = smooth, metal = metal, tile = 1f, normal = 1f };
        static Spec Glow(Color col, float k) => new Spec { hasCol = true, col = col * 0.6f, smooth = 0.7f, emis = col, emisK = k, tile = 1f, normal = 1f };
        /// <summary>Large glowing panels (screens, lit windows): a dark albedo so the light, not the paint, reads.</summary>
        static Spec Screen(Color col, float k) => new Spec { hasCol = true, col = col * 0.2f, smooth = 0.9f, emis = col, emisK = k, tile = 1f, normal = 1f };

        static void Define()
        {
            if (specs.Count > 0) return;
            // ground
            // salt-spray wetness 0.6 (art bible): the ground's smoothness multipliers carry the neon highlights
            specs["sand"] = TC("coast_sand_01", new Color(0.62f, 0.56f, 0.45f), 3f, 1.0f);
            specs["wetsand"] = TC("damp_beach_sand", new Color(0.36f, 0.33f, 0.28f), 3f, 2.0f);
            specs["paving"] = TC("patterned_paving", new Color(0.5f, 0.48f, 0.46f), 3f, 1.8f);
            specs["asphalt"] = TC("worn_asphalt", new Color(0.24f, 0.24f, 0.25f), 4f, 2.0f);
            specs["concrete"] = TC("rough_concrete", new Color(0.54f, 0.53f, 0.5f), 3f, 1.4f);
            specs["seawall"] = TC("rough_concrete", new Color(0.42f, 0.41f, 0.39f), 2.5f, 1.6f, 1.4f);
            specs["deck"] = TC("wood_floor_deck", new Color(0.38f, 0.31f, 0.24f), 2.5f, 1.15f);   // 1.7 mirrored the sky white
            specs["planks"] = TC("weathered_brown_planks", new Color(0.4f, 0.32f, 0.24f), 2.5f, 1.3f);
            specs["timber"] = TC("weathered_brown_planks", new Color(0.48f, 0.4f, 0.31f), 2f, 0.85f);
            specs["groyne"] = TC("weathered_brown_planks", new Color(0.26f, 0.21f, 0.16f), 2f, 1.2f, 1.4f);
            specs["floor"] = TC("concrete_floor_worn_001", new Color(0.46f, 0.45f, 0.43f), 3f, 1.1f);
            specs["granite"] = TC("granite_tile", new Color(0.5f, 0.5f, 0.5f), 2f, 1f);
            specs["rock"] = TC("coast_land_rocks_01", new Color(0.26f, 0.25f, 0.24f), 2.2f, 1.1f, 1.5f);
            // paint on steel: one neutral plate texture carries every colour
            // art bible "Last Light on the Prom": the rides' red and cream (#C8243A / #EDE6DA, white paint capped at 220)
            // are the only saturated paints; everything else is drained seaside pastel
            Color red = new Color(0.784f, 0.141f, 0.227f), cream = new Color(0.86f, 0.83f, 0.78f);
            // painted steel carries the rusty-paint texture (chipped paint, rust in the seams); the first photos had
            // it on metal_plate, which is diamond chequer plate and printed a tread pattern on every ride
            const string P = "rusty_painted_metal";
            specs["paintRed"] = TC(P, red, 2.5f, 1.3f, 0.7f);
            specs["paintCream"] = TC(P, cream, 2.5f, 1.2f, 0.7f);
            specs["paintWhite"] = TC(P, new Color(0.8f, 0.8f, 0.77f), 2.5f, 1.2f, 0.7f);
            specs["paintYellow"] = TC(P, new Color(0.62f, 0.5f, 0.24f), 2.5f, 1.2f, 0.7f);
            specs["paintBlue"] = TC(P, new Color(0.18f, 0.22f, 0.32f), 2.5f, 1.2f, 0.7f);
            specs["paintTeal"] = TC(P, new Color(0.22f, 0.36f, 0.37f), 2.5f, 1.2f, 0.7f);
            specs["paintGreen"] = TC(P, new Color(0.22f, 0.29f, 0.23f), 2.5f, 1.2f, 0.7f);
            specs["paintPurple"] = TC(P, new Color(0.3f, 0.22f, 0.32f), 2.5f, 1.2f, 0.7f);
            specs["paintPink"] = TC(P, new Color(0.62f, 0.24f, 0.42f), 2.5f, 1.3f, 0.7f);
            specs["paintBlack"] = TC(P, new Color(0.17f, 0.17f, 0.18f), 2.5f, 1.2f, 0.7f);
            specs["paintOrange"] = TC(P, new Color(0.56f, 0.34f, 0.18f), 2.5f, 1.2f, 0.7f);
            specs["rideSteel"] = TC("rusty_painted_metal", new Color(0.74f, 0.72f, 0.68f), 2f, 0.9f);
            specs["seaIron"] = TC("green_metal_rust", new Color(0.16f, 0.33f, 0.3f), 1.5f, 0.9f);
            specs["rust"] = T("rusty_metal_02", 1.5f, 1f, 1f, true);
            specs["steelPlate"] = TC("metal_plate", new Color(0.5f, 0.5f, 0.5f), 1.5f, 1f, 1f, true);
            specs["chrome"] = Plain(new Color(0.78f, 0.78f, 0.8f), 0.88f, 1f);
            specs["gold"] = Plain(new Color(0.86f, 0.64f, 0.28f), 0.62f, 1f);
            specs["brass"] = Plain(new Color(0.8f, 0.62f, 0.3f), 0.72f, 1f);
            specs["mirror"] = Plain(new Color(0.85f, 0.83f, 0.78f), 0.95f, 1f);
            // walls, boards, fabric
            specs["plaster"] = TC("painted_plaster_wall", new Color(0.8f, 0.78f, 0.73f), 3f, 1.0f);
            specs["plasterBlue"] = TC("painted_plaster_wall", new Color(0.46f, 0.54f, 0.62f), 3f, 1.0f);
            specs["plasterPink"] = TC("painted_plaster_wall", new Color(0.74f, 0.58f, 0.6f), 3f, 1.0f);
            specs["plasterMint"] = TC("painted_plaster_wall", new Color(0.6f, 0.7f, 0.64f), 3f, 1.0f);
            specs["plasterYellow"] = TC("painted_plaster_wall", new Color(0.78f, 0.7f, 0.5f), 3f, 1.0f);
            specs["plasterDark"] = TC("painted_plaster_wall", new Color(0.2f, 0.19f, 0.21f), 3f, 1.0f);
            specs["brick"] = TC("red_brick_03", new Color(0.44f, 0.27f, 0.21f), 2f, 1.2f);
            specs["corrugated"] = TC("corrugated_iron", new Color(0.42f, 0.42f, 0.42f), 2f, 1.2f, 1f, true);
            specs["corrugatedPaint"] = TC("corrugated_iron", new Color(0.3f, 0.35f, 0.38f), 2f, 1.2f);
            specs["shutter"] = TC("painted_metal_shutter", new Color(0.5f, 0.5f, 0.48f), 2.5f, 1.1f);
            specs["carpet"] = TC("dirty_carpet", new Color(0.28f, 0.16f, 0.24f), 1.1f, 0.5f);
            specs["ply"] = TC("plywood", new Color(0.6f, 0.5f, 0.38f), 2.4f, 1.0f);
            specs["plyBlack"] = TC("plywood", new Color(0.17f, 0.16f, 0.18f), 2.4f, 1.0f);
            specs["plyPurple"] = TC("plywood", new Color(0.27f, 0.2f, 0.3f), 2.4f, 1.0f);
            specs["plyGreen"] = TC("plywood", new Color(0.24f, 0.3f, 0.25f), 2.4f, 1.0f);
            specs["plyRed"] = TC("plywood", new Color(0.62f, 0.13f, 0.18f), 2.4f, 1.0f);
            specs["plyBlue"] = TC("plywood", new Color(0.2f, 0.24f, 0.34f), 2.4f, 1.0f);
            specs["plyCream"] = TC("plywood", new Color(0.82f, 0.78f, 0.7f), 2.4f, 1.0f);
            specs["plyYellow"] = TC("plywood", new Color(0.66f, 0.54f, 0.3f), 2.4f, 1.0f);
            specs["paintedPlanks"] = T("distressed_painted_planks", 2.4f, 1.0f);
            specs["canvasRed"] = TC("painted_plaster_wall", red, 1.5f, 0.35f, 0.5f);
            specs["canvasWhite"] = TC("painted_plaster_wall", cream, 1.5f, 0.35f, 0.5f);
            specs["canvasYellow"] = TC("painted_plaster_wall", new Color(0.66f, 0.56f, 0.32f), 1.5f, 0.35f, 0.5f);
            specs["canvasBlue"] = TC("painted_plaster_wall", new Color(0.22f, 0.27f, 0.38f), 1.5f, 0.35f, 0.5f);
            specs["canvasGreen"] = TC("painted_plaster_wall", new Color(0.25f, 0.32f, 0.26f), 1.5f, 0.35f, 0.5f);
            specs["canvasPurple"] = TC("painted_plaster_wall", new Color(0.3f, 0.22f, 0.33f), 1.5f, 0.35f, 0.5f);
            // flat finishes (dielectrics no darker than 40 sRGB)
            specs["glass"] = Plain(new Color(0.16f, 0.18f, 0.2f), 0.94f);
            specs["rubber"] = Plain(new Color(0.16f, 0.16f, 0.16f), 0.35f);
            specs["dark"] = Plain(new Color(0.16f, 0.16f, 0.17f), 0.2f);
            specs["lineWhite"] = TC("rough_concrete", new Color(0.78f, 0.78f, 0.74f), 2f, 0.6f);
            specs["lineYellow"] = TC("rough_concrete", new Color(0.82f, 0.62f, 0.1f), 2f, 0.6f);
            specs["water"] = Plain(new Color(0.05f, 0.11f, 0.13f), 0.92f);
            specs["duckWater"] = Plain(new Color(0.05f, 0.25f, 0.45f), 0.9f);
            specs["paper"] = Plain(new Color(0.8f, 0.78f, 0.72f), 0.25f);
            specs["cupRed"] = Plain(new Color(0.7f, 0.1f, 0.08f), 0.45f);
            specs["canTin"] = Plain(new Color(0.7f, 0.7f, 0.72f), 0.7f, 1f);
            specs["seaweed"] = Plain(new Color(0.12f, 0.1f, 0.05f), 0.7f);
            specs["fur"] = Plain(new Color(0.55f, 0.36f, 0.2f), 0.1f);
            specs["furPink"] = Plain(new Color(0.85f, 0.45f, 0.62f), 0.1f);
            specs["furBlue"] = Plain(new Color(0.3f, 0.5f, 0.85f), 0.1f);
            specs["coconut"] = Plain(new Color(0.3f, 0.2f, 0.11f), 0.2f);
            specs["balloonRed"] = Plain(new Color(0.75f, 0.06f, 0.08f), 0.85f);
            specs["balloonBlue"] = Plain(new Color(0.1f, 0.3f, 0.8f), 0.85f);
            specs["balloonYellow"] = Plain(new Color(0.9f, 0.75f, 0.1f), 0.85f);
            specs["balloonSilver"] = Plain(new Color(0.8f, 0.8f, 0.85f), 0.9f, 1f);
            specs["string"] = Plain(new Color(0.75f, 0.75f, 0.72f), 0.2f);
            specs["tapeYellow"] = Plain(new Color(0.8f, 0.66f, 0.12f), 0.6f);   // police tape: hazard yellow is an allowed accent
            // blood is the only strong red in the world: fresh #6A0E0E (smoothness 0.65), dried #3B1A12 (0.3)
            specs["blood"] = new Spec { hasCol = true, col = new Color(0.416f, 0.055f, 0.055f), smooth = 0.65f, tile = 1f, normal = 1f, clip = true };
            specs["bloodDry"] = new Spec { hasCol = true, col = new Color(0.231f, 0.102f, 0.071f), smooth = 0.3f, tile = 1f, normal = 1f, clip = true };
            specs["scorch"] = new Spec { hasCol = true, col = new Color(0.16f, 0.15f, 0.14f), smooth = 0.1f, tile = 1f, normal = 1f, clip = true };
            // light (art bible): bulb chains 2700 K at +2 EV, LED chases magenta #FF2E88 and cyan #22D3EE at +3..+4 EV,
            // light boxes +1.5..+2 EV, the prom's sodium at 2000 K. Only emission above 1.0 blooms.
            Color k2700 = new Color(1f, 0.655f, 0.341f), magenta = new Color(1f, 0.18f, 0.533f), cyan = new Color(0.133f, 0.827f, 0.933f);
            // first photos: at 11-12x the LED and neon hues clipped to white under the tonemapper; at ~5x they keep
            // their colour and still bloom
            specs["bulbWarm"] = Glow(k2700, 4f);
            specs["bulbWhite"] = Glow(new Color(1f, 0.72f, 0.48f), 3.6f);
            specs["bulbRed"] = Glow(new Color(1f, 0.3f, 0.25f), 4f);
            specs["bulbAmber"] = Glow(new Color(1f, 0.55f, 0.2f), 4f);
            specs["bulbDead"] = Plain(new Color(0.3f, 0.28f, 0.25f), 0.85f);
            specs["ledMagenta"] = Glow(magenta, 2.8f);   // 5x still read pinkish white on the wheel's spokes
            specs["ledCyan"] = Glow(cyan, 2.8f);
            specs["neonPink"] = Glow(magenta, 3.6f);
            specs["neonCyan"] = Glow(cyan, 3.6f);
            specs["screenBlue"] = Screen(new Color(0.35f, 0.5f, 1f), 1.4f);
            specs["screenOrange"] = Screen(new Color(1f, 0.45f, 0.15f), 1.4f);
            specs["screenPurple"] = Screen(new Color(0.8f, 0.3f, 1f), 1.4f);
            specs["lampGlobe"] = Glow(new Color(1f, 0.537f, 0.055f), 2.6f);   // 4.5 read as a pale disc, not sodium
            specs["puddle"] = new Spec { hasCol = true, col = new Color(0.17f, 0.18f, 0.2f), smooth = 0.97f, tile = 1f, normal = 1f, clip = true };
            specs["lampDead"] = Plain(new Color(0.55f, 0.52f, 0.46f), 0.9f);
            specs["led4000"] = Glow(new Color(1f, 0.808f, 0.651f), 5f);
            specs["work5000"] = Glow(new Color(1f, 0.894f, 0.808f), 6f);
            specs["beacon"] = Glow(new Color(1f, 0.5f, 0.1f), 8f);
            specs["windowLit"] = Screen(k2700, 0.7f);
            specs["panelLight"] = Glow(new Color(0.9f, 0.93f, 1f), 4f);
            specs["emberRed"] = Glow(new Color(1f, 0.1f, 0.06f), 3f);
        }

        public static void Reset() { cache.Clear(); Missing = 0; }

        /// <summary>The material with that key (logs an error and returns magenta-free grey for an unknown key).</summary>
        public static Material Get(string key)
        {
            if (cache.TryGetValue(key, out var m) && m) return m;
            Define();
            if (!specs.TryGetValue(key, out var s)) { Debug.LogError("[Funfair] unknown material key " + key); s = Plain(Color.gray, 0.5f); }
            m = Make(key, s);
            cache[key] = m;
            return m;
        }

        static Shader LitShader => Shader.Find("Universal Render Pipeline/Lit");

        static string FindTex(string folder, string kind)
        {
            if (!Directory.Exists(folder)) return null;
            foreach (var f in Directory.GetFiles(folder, "*.jpg"))
            {
                string n = Path.GetFileName(f);
                if (n.Contains("_" + kind + "_")) return folder.Replace('\\', '/') + "/" + n;
            }
            return null;
        }

        static Texture2D LoadTex(string path, bool normal, bool linear)
        {
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null)
            {
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                ti = AssetImporter.GetAtPath(path) as TextureImporter;
            }
            if (ti != null)
            {
                bool dirty = false;
                if (normal && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; dirty = true; }
                if (linear && ti.sRGBTexture) { ti.sRGBTexture = false; dirty = true; }
                if (ti.anisoLevel < 4) { ti.anisoLevel = 6; dirty = true; }
                if (dirty) ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>AO/rough/metal (Poly Haven "arm") repacked for URP: R metal, G occlusion, A smoothness.</summary>
        static Texture2D Mask(string armPath, bool metalMap)
        {
            string outPath = armPath.Replace("_arm_", metalMap ? "_maskm_" : "_mask_").Replace(".jpg", ".png");
            if (!File.Exists(outPath))
            {
                var src = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
                src.LoadImage(File.ReadAllBytes(armPath));
                var px = src.GetPixels32();
                for (int i = 0; i < px.Length; i++)
                {
                    var c = px[i];
                    px[i] = new Color32(metalMap ? c.b : (byte)0, c.r, 0, (byte)(255 - c.g));
                }
                var dst = new Texture2D(src.width, src.height, TextureFormat.RGBA32, false, true);
                dst.SetPixels32(px);
                dst.Apply();
                File.WriteAllBytes(outPath, dst.EncodeToPNG());
                Object.DestroyImmediate(src);
                Object.DestroyImmediate(dst);
                AssetDatabase.ImportAsset(outPath, ImportAssetOptions.ForceSynchronousImport);
            }
            return LoadTex(outPath, false, true);
        }

        static float[] srgbLut;

        /// <summary>Average linear colour of an image file (every 7th pixel).</summary>
        static Color AvgLinear(string path)
        {
            if (avg.TryGetValue(path, out var c)) return c;
            if (srgbLut == null)
            {
                srgbLut = new float[256];
                for (int i = 0; i < 256; i++) srgbLut[i] = Mathf.GammaToLinearSpace(i / 255f);
            }
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false, false);
            t.LoadImage(File.ReadAllBytes(path));
            var px = t.GetPixels32();
            double r = 0, g = 0, b = 0; int n = 0;
            for (int i = 0; i < px.Length; i += 7) { r += srgbLut[px[i].r]; g += srgbLut[px[i].g]; b += srgbLut[px[i].b]; n++; }
            Object.DestroyImmediate(t);
            c = n > 0 ? new Color((float)(r / n), (float)(g / n), (float)(b / n)) : Color.gray;
            avg[path] = c;
            return c;
        }

        static Material Make(string key, Spec s)
        {
            var m = new Material(LitShader) { name = "FF_" + key, enableInstancing = true };
            Color tint = s.hasCol ? s.col : Color.white;
            if (s.hasTex)
            {
                string folder = $"{Art}/Textures/{s.tex}";
                string diff = FindTex(folder, "diff");
                if (diff == null) { Missing++; Debug.LogError($"[Funfair] texture set missing: {s.tex} (material {key})"); }
                else
                {
                    m.SetTexture("_BaseMap", LoadTex(diff, false, false));
                    if (s.hasCol)
                    {
                        Color a = AvgLinear(diff), w = s.col.linear;
                        tint = new Color(Mathf.Min(4f, w.r / Mathf.Max(0.01f, a.r)), Mathf.Min(4f, w.g / Mathf.Max(0.01f, a.g)), Mathf.Min(4f, w.b / Mathf.Max(0.01f, a.b))).gamma;
                    }
                    string nor = FindTex(folder, "nor_gl");
                    if (nor != null)
                    {
                        m.SetTexture("_BumpMap", LoadTex(nor, true, false));
                        m.SetFloat("_BumpScale", s.normal);
                        m.EnableKeyword("_NORMALMAP");
                    }
                    string arm = FindTex(folder, "arm");
                    if (arm != null)
                    {
                        var mk = Mask(arm, s.metalMap);
                        m.SetTexture("_MetallicGlossMap", mk);
                        m.EnableKeyword("_METALLICSPECGLOSSMAP");
                        m.SetFloat("_SmoothnessTextureChannel", 0f);
                        m.SetTexture("_OcclusionMap", mk);
                        m.EnableKeyword("_OCCLUSIONMAP");
                        m.SetFloat("_OcclusionStrength", 1f);
                    }
                    float sc = 1f / Mathf.Max(0.05f, s.tile);
                    m.SetTextureScale("_BaseMap", new Vector2(sc, sc));
                }
            }
            m.SetColor("_BaseColor", tint);
            m.SetFloat("_Smoothness", s.smooth);
            m.SetFloat("_Metallic", s.metal);
            if (s.emisK > 0f)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", (s.emis.linear * s.emisK).gamma);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            if (s.clip)
            {
                m.SetTexture("_BaseMap", BloodTexture());
                m.SetFloat("_AlphaClip", 1f);
                m.SetFloat("_Cutoff", 0.42f);
                m.EnableKeyword("_ALPHATEST_ON");
                m.renderQueue = (int)RenderQueue.AlphaTest;
                m.SetOverrideTag("RenderType", "TransparentCutout");
            }
            return m;
        }

        /// <summary>A procedural splat (white RGB, irregular alpha) the blood materials tint; made once as a PNG.</summary>
        static Texture2D BloodTexture()
        {
            string dir = Art + "/Textures/fx", path = dir + "/blood_splat.png";
            if (!File.Exists(path))
            {
                Directory.CreateDirectory(dir);
                const int N = 256;
                var rng = new System.Random(77);
                var blobs = new List<Vector3>();
                blobs.Add(new Vector3(0.5f, 0.5f, 0.26f));
                for (int i = 0; i < 26; i++)
                {
                    float a = (float)rng.NextDouble() * Mathf.PI * 2f, d = 0.1f + (float)rng.NextDouble() * 0.32f;
                    blobs.Add(new Vector3(0.5f + Mathf.Cos(a) * d, 0.5f + Mathf.Sin(a) * d, 0.015f + (float)rng.NextDouble() * (0.12f - d * 0.2f)));
                }
                var tex = new Texture2D(N, N, TextureFormat.RGBA32, true, false);
                var px = new Color32[N * N];
                for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float fx = x / (float)N, fy = y / (float)N, f = 0f;
                    foreach (var b in blobs)
                    {
                        float dx = fx - b.x, dy = fy - b.y;
                        f += b.z * b.z / (dx * dx + dy * dy + 1e-4f);
                    }
                    float wob = Mathf.PerlinNoise(fx * 18f, fy * 18f) * 0.5f + 0.75f;
                    float a = Mathf.Clamp01((f * wob - 0.9f) * 2.2f);
                    byte shade = (byte)(200 + 55 * Mathf.PerlinNoise(fx * 40f + 3f, fy * 40f));
                    px[y * N + x] = new Color32(shade, shade, shade, (byte)(a * 255));
                }
                tex.SetPixels32(px);
                tex.Apply();
                File.WriteAllBytes(path, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                var ti = AssetImporter.GetAtPath(path) as TextureImporter;
                if (ti != null) { ti.alphaIsTransparency = true; ti.wrapMode = TextureWrapMode.Clamp; ti.SaveAndReimport(); }
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // ------------------------------------------------------------------ downloaded models (Poly Haven FBX)
        static readonly Dictionary<string, GameObject> models = new Dictionary<string, GameObject>();

        static GameObject ModelAsset(string id)
        {
            if (models.TryGetValue(id, out var g) && g) return g;
            string folder = $"{Art}/Models/{id}";
            string fbx = Directory.Exists(folder) ? Directory.GetFiles(folder, "*.fbx").Length > 0 ? Directory.GetFiles(folder, "*.fbx")[0].Replace('\\', '/') : null : null;
            if (fbx == null) { Debug.LogError("[Funfair] model missing: " + id); models[id] = null; return null; }
            var mi = AssetImporter.GetAtPath(fbx) as ModelImporter;
            if (mi == null) { AssetDatabase.ImportAsset(fbx, ImportAssetOptions.ForceSynchronousImport); mi = AssetImporter.GetAtPath(fbx) as ModelImporter; }
            if (mi != null && (mi.materialImportMode != ModelImporterMaterialImportMode.None || !mi.bakeAxisConversion || mi.importAnimation))
            {
                mi.materialImportMode = ModelImporterMaterialImportMode.None;
                mi.bakeAxisConversion = true;
                mi.importAnimation = false; mi.importCameras = false; mi.importLights = false;
                mi.SaveAndReimport();
            }
            g = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
            models[id] = g;
            return g;
        }

        static Material ModelMaterial(string id)
        {
            string key = "model_" + id;
            if (cache.TryGetValue(key, out var m) && m) return m;
            string folder = $"{Art}/Models/{id}";
            m = new Material(LitShader) { name = "FF_" + id, enableInstancing = true };
            string diff = FindTex(folder, "diff"), nor = FindTex(folder, "nor_gl"), arm = FindTex(folder, "arm");
            if (diff != null) m.SetTexture("_BaseMap", LoadTex(diff, false, false));
            if (nor != null) { m.SetTexture("_BumpMap", LoadTex(nor, true, false)); m.EnableKeyword("_NORMALMAP"); }
            if (arm != null)
            {
                var mk = Mask(arm, true);
                m.SetTexture("_MetallicGlossMap", mk); m.EnableKeyword("_METALLICSPECGLOSSMAP");
                m.SetTexture("_OcclusionMap", mk); m.EnableKeyword("_OCCLUSIONMAP");
            }
            m.SetFloat("_Smoothness", 1f);
            m.SetColor("_BaseColor", Color.white);
            cache[key] = m;
            return m;
        }

        /// <summary>
        /// Places a Poly Haven model (CC0) with its own PBR material, a box collider and a cull distance.
        /// Returns null (and logs) when the model is missing.
        /// </summary>
        public static GameObject Model(string id, Transform parent, Vector3 localPos, float yaw, float scale = 1f, bool collider = true, float cull = 0.012f)
        {
            var asset = ModelAsset(id);
            if (!asset) return null;
            var go = (GameObject)Object.Instantiate(asset);
            go.name = id;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f) * go.transform.localRotation;
            go.transform.localScale = go.transform.localScale * scale;
            var mat = ModelMaterial(id);
            var rs = go.GetComponentsInChildren<MeshRenderer>(true);
            foreach (var r in rs)
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++) mats[i] = mat;
                r.sharedMaterials = mats;
            }
            foreach (var t in go.GetComponentsInChildren<Transform>(true))
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
            if (collider && rs.Length > 0)
            {
                var b = rs[0].bounds;
                foreach (var r in rs) b.Encapsulate(r.bounds);
                var bc = go.AddComponent<BoxCollider>();
                bc.center = go.transform.InverseTransformPoint(b.center);
                var sz = go.transform.InverseTransformVector(b.size);
                bc.size = new Vector3(Mathf.Max(0.05f, Mathf.Abs(sz.x)), Mathf.Max(0.05f, Mathf.Abs(sz.y)), Mathf.Max(0.05f, Mathf.Abs(sz.z)));
            }
            if (cull > 0f) PrefabBaker.AddCull(go, cull);
            return go;
        }
    }

    /// <summary>Signs made of bulbs or neon tube, on the 5x7 pixel font the map's block letters use.</summary>
    public static class FunText
    {
        static readonly Dictionary<char, string[]> G = new Dictionary<char, string[]>
        {
            ['A'] = new[] { ".###.", "#...#", "#...#", "#####", "#...#", "#...#", "#...#" },
            ['B'] = new[] { "####.", "#...#", "#...#", "####.", "#...#", "#...#", "####." },
            ['C'] = new[] { ".###.", "#...#", "#....", "#....", "#....", "#...#", ".###." },
            ['D'] = new[] { "####.", "#...#", "#...#", "#...#", "#...#", "#...#", "####." },
            ['E'] = new[] { "#####", "#....", "#....", "####.", "#....", "#....", "#####" },
            ['F'] = new[] { "#####", "#....", "#....", "####.", "#....", "#....", "#...." },
            ['G'] = new[] { ".###.", "#...#", "#....", "#.###", "#...#", "#...#", ".####" },
            ['H'] = new[] { "#...#", "#...#", "#...#", "#####", "#...#", "#...#", "#...#" },
            ['I'] = new[] { ".###.", "..#..", "..#..", "..#..", "..#..", "..#..", ".###." },
            ['J'] = new[] { "..###", "...#.", "...#.", "...#.", "...#.", "#..#.", ".##.." },
            ['K'] = new[] { "#...#", "#..#.", "#.#..", "##...", "#.#..", "#..#.", "#...#" },
            ['L'] = new[] { "#....", "#....", "#....", "#....", "#....", "#....", "#####" },
            ['M'] = new[] { "#...#", "##.##", "#.#.#", "#.#.#", "#...#", "#...#", "#...#" },
            ['N'] = new[] { "#...#", "#...#", "##..#", "#.#.#", "#..##", "#...#", "#...#" },
            ['O'] = new[] { ".###.", "#...#", "#...#", "#...#", "#...#", "#...#", ".###." },
            ['P'] = new[] { "####.", "#...#", "#...#", "####.", "#....", "#....", "#...." },
            ['Q'] = new[] { ".###.", "#...#", "#...#", "#...#", "#.#.#", "#..#.", ".##.#" },
            ['R'] = new[] { "####.", "#...#", "#...#", "####.", "#.#..", "#..#.", "#...#" },
            ['S'] = new[] { ".####", "#....", "#....", ".###.", "....#", "....#", "####." },
            ['T'] = new[] { "#####", "..#..", "..#..", "..#..", "..#..", "..#..", "..#.." },
            ['U'] = new[] { "#...#", "#...#", "#...#", "#...#", "#...#", "#...#", ".###." },
            ['V'] = new[] { "#...#", "#...#", "#...#", "#...#", "#...#", ".#.#.", "..#.." },
            ['W'] = new[] { "#...#", "#...#", "#...#", "#.#.#", "#.#.#", "#.#.#", ".#.#." },
            ['X'] = new[] { "#...#", "#...#", ".#.#.", "..#..", ".#.#.", "#...#", "#...#" },
            ['Y'] = new[] { "#...#", "#...#", ".#.#.", "..#..", "..#..", "..#..", "..#.." },
            ['Z'] = new[] { "#####", "....#", "...#.", "..#..", ".#...", "#....", "#####" },
            ['0'] = new[] { ".###.", "#...#", "#..##", "#.#.#", "##..#", "#...#", ".###." },
            ['1'] = new[] { "..#..", ".##..", "..#..", "..#..", "..#..", "..#..", ".###." },
            ['2'] = new[] { ".###.", "#...#", "....#", "...#.", "..#..", ".#...", "#####" },
            ['3'] = new[] { "####.", "....#", "....#", ".###.", "....#", "....#", "####." },
            ['4'] = new[] { "...#.", "..##.", ".#.#.", "#..#.", "#####", "...#.", "...#." },
            ['5'] = new[] { "#####", "#....", "####.", "....#", "....#", "#...#", ".###." },
            ['6'] = new[] { ".###.", "#....", "#....", "####.", "#...#", "#...#", ".###." },
            ['7'] = new[] { "#####", "....#", "...#.", "..#..", ".#...", ".#...", ".#..." },
            ['8'] = new[] { ".###.", "#...#", "#...#", ".###.", "#...#", "#...#", ".###." },
            ['9'] = new[] { ".###.", "#...#", "#...#", ".####", "....#", "....#", ".###." },
            ['&'] = new[] { ".##..", "#..#.", "#.#..", ".#...", "#.#.#", "#..#.", ".##.#" },
            ['-'] = new[] { ".....", ".....", ".....", ".###.", ".....", ".....", "....." },
            ['!'] = new[] { "..#..", "..#..", "..#..", "..#..", "..#..", ".....", "..#.." },
            ['\''] = new[] { "..#..", "..#..", ".#...", ".....", ".....", ".....", "....." },
            ['.'] = new[] { ".....", ".....", ".....", ".....", ".....", ".....", "..#.." },
            [' '] = new[] { ".....", ".....", ".....", ".....", ".....", ".....", "....." },
        };

        /// <summary>Width of a line of text of the given height (letters advance 6 pixels).</summary>
        public static float Width(string text, float height) => (text.Length * 6f - 1f) * height / 7f;

        /// <summary>
        /// Bulb letters. origin = centre of the line; right = reading direction; up = letter up. The sign faces
        /// Cross(right, up)'s opposite: a viewer standing on the side of Cross(up, right) reads it left to right.
        /// </summary>
        public static void Bulbs(FunMesh glow, string text, Vector3 origin, Vector3 right, Vector3 up, float height, Material bulb, Material dead = null, System.Random rng = null, float deadChance = 0.06f)
        {
            float px = height / 7f;
            float x0 = -Width(text, height) * 0.5f;
            for (int ci = 0; ci < text.Length; ci++)
            {
                if (!G.TryGetValue(char.ToUpperInvariant(text[ci]), out var rows) || rows == null) continue;
                for (int r = 0; r < 7; r++)
                for (int c = 0; c < 5; c++)
                {
                    if (rows[r][c] != '#') continue;
                    Vector3 p = origin + right * (x0 + (ci * 6 + c + 0.5f) * px) + up * ((3f - r) * px);
                    bool off = dead != null && rng != null && rng.NextDouble() < deadChance;
                    glow.Bulb(p, px * 0.3f, off ? dead : bulb);
                }
            }
        }

        /// <summary>Neon tube letters: the lit pixels joined to their neighbours by thin glowing tubes.</summary>
        public static void Neon(FunMesh glow, string text, Vector3 origin, Vector3 right, Vector3 up, float height, Material neon, float tube = -1f)
        {
            float px = height / 7f;
            if (tube < 0f) tube = px * 0.16f;
            float x0 = -Width(text, height) * 0.5f;
            for (int ci = 0; ci < text.Length; ci++)
            {
                if (!G.TryGetValue(char.ToUpperInvariant(text[ci]), out var rows) || rows == null) continue;
                bool On(int r, int c) => r >= 0 && r < 7 && c >= 0 && c < 5 && rows[r][c] == '#';
                Vector3 P(int r, int c) => origin + right * (x0 + (ci * 6 + c + 0.5f) * px) + up * ((3f - r) * px);
                for (int r = 0; r < 7; r++)
                for (int c = 0; c < 5; c++)
                {
                    if (!On(r, c)) continue;
                    bool any = false;
                    if (On(r, c + 1)) { glow.Cyl(P(r, c), P(r, c + 1), tube, neon, 5, false); any = true; }
                    if (On(r + 1, c)) { glow.Cyl(P(r, c), P(r + 1, c), tube, neon, 5, false); any = true; }
                    if (On(r + 1, c + 1) && !On(r, c + 1) && !On(r + 1, c)) { glow.Cyl(P(r, c), P(r + 1, c + 1), tube, neon, 5, false); any = true; }
                    if (On(r + 1, c - 1) && !On(r, c - 1) && !On(r + 1, c)) { glow.Cyl(P(r, c), P(r + 1, c - 1), tube, neon, 5, false); any = true; }
                    if (!any && !On(r - 1, c) && !On(r, c - 1) && !On(r - 1, c - 1) && !On(r - 1, c + 1)) glow.Bulb(P(r, c), tube * 1.6f, neon);
                }
            }
        }
    }
}
