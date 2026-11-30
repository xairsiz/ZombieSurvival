using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace ZS.EditorTools.World
{
    /// <summary>
    /// Crymlyn Bog's toolkit: a mesh builder that writes boxes, tubes and blades straight into merged per-cell
    /// meshes (so a 1 km boardwalk is a few dozen renderers, not 20,000 objects), PBR materials made from the
    /// downloaded Poly Haven sets, and small helpers (colliders, signs, model props).
    /// </summary>
    public partial class BogRegion
    {
        const string Art = "Assets/_Project/Art/Remaster/bog";

        // ================================================================== mesh builder
        /// <summary>Geometry buffers keyed by material and map cell; Emit turns each into one renderer.</summary>
        sealed class Geo
        {
            public sealed class Buf
            {
                public readonly List<Vector3> v = new List<Vector3>();
                public readonly List<Vector3> n = new List<Vector3>();
                public readonly List<Vector2> uv = new List<Vector2>();
                public readonly List<Vector2> uv1 = new List<Vector2>();
                public readonly List<Color> c = new List<Color>();
                public readonly List<int> t = new List<int>();
            }

            readonly Dictionary<(string, int, int), Buf> bufs = new Dictionary<(string, int, int), Buf>();
            public readonly string name;
            public readonly float cell;
            public Vector3 anchor;            // the cell is chosen by this point (set before a group of primitives)
            public Color color = Color.white;  // vertex colour for the next primitives

            public Geo(string name, float cell) { this.name = name; this.cell = cell; }

            public Buf B(string mat)
            {
                var k = (mat, Mathf.FloorToInt(anchor.x / cell), Mathf.FloorToInt(anchor.z / cell));
                if (!bufs.TryGetValue(k, out var b)) bufs[k] = b = new Buf();
                return b;
            }

            /// <summary>Quad seen from the side its normal points to; u along "right", v along "up" (metres * uvMul).</summary>
            public void Face(string mat, Vector3 c, Vector3 nrm, Vector3 up, float hu, float hv, float uvMul, Vector2 uvOff)
            {
                var b = B(mat);
                Vector3 right = Vector3.Cross(nrm, up);
                int i = b.v.Count;
                b.v.Add(c - right * hu + up * hv); b.v.Add(c + right * hu + up * hv);
                b.v.Add(c + right * hu - up * hv); b.v.Add(c - right * hu - up * hv);
                for (int k = 0; k < 4; k++) { b.n.Add(nrm); b.c.Add(color); b.uv1.Add(Vector2.zero); }
                b.uv.Add(uvOff + new Vector2(0, hv * 2f) * uvMul); b.uv.Add(uvOff + new Vector2(hu * 2f, hv * 2f) * uvMul);
                b.uv.Add(uvOff + new Vector2(hu * 2f, 0) * uvMul); b.uv.Add(uvOff);
                b.t.Add(i); b.t.Add(i + 1); b.t.Add(i + 2);
                b.t.Add(i); b.t.Add(i + 2); b.t.Add(i + 3);
            }

            /// <summary>Box with per-face planar UVs in metres (no stretching, whatever its size).</summary>
            public void Box(string mat, Vector3 centre, Quaternion rot, Vector3 size, float uvMul = 1f, Vector2 uvOff = default, bool bottom = false)
            {
                Vector3 ex = rot * Vector3.right, ey = rot * Vector3.up, ez = rot * Vector3.forward;
                float hx = size.x * 0.5f, hy = size.y * 0.5f, hz = size.z * 0.5f;
                Face(mat, centre + ex * hx, ex, ey, hz, hy, uvMul, uvOff);
                Face(mat, centre - ex * hx, -ex, ey, hz, hy, uvMul, uvOff);
                Face(mat, centre + ez * hz, ez, ey, hx, hy, uvMul, uvOff);
                Face(mat, centre - ez * hz, -ez, ey, hx, hy, uvMul, uvOff);
                Face(mat, centre + ey * hy, ey, ez, hx, hz, uvMul, uvOff);
                if (bottom) Face(mat, centre - ey * hy, -ey, ez, hx, hz, uvMul, uvOff);
            }

            /// <summary>Box between two points (a beam, a rail, a plank), with a cross-section of w x h.</summary>
            public void Beam(string mat, Vector3 a, Vector3 b, float w, float h, float uvMul = 1f, float roll = 0f, Vector2 uvOff = default)
            {
                var d = b - a;
                float len = d.magnitude;
                if (len < 0.001f) return;
                var up = Mathf.Abs(Vector3.Dot(d / len, Vector3.up)) > 0.95f ? Vector3.forward : Vector3.up;
                var rot = Quaternion.LookRotation(d / len, up) * Quaternion.Euler(0, 0, roll);
                Box(mat, (a + b) * 0.5f, rot, new Vector3(w, h, len), uvMul, uvOff, true);
            }

            /// <summary>Tube through the points with a radius at each (bark, pipes, posts, cables). u wraps the tube.</summary>
            public void Tube(string mat, IList<Vector3> pts, IList<float> radii, int sides, float uvMul = 1f, bool capEnd = false, float vStart = 0f)
            {
                if (pts.Count < 2) return;
                var b = B(mat);
                Vector3 prevN = Vector3.zero;
                float vAcc = vStart;
                int start = b.v.Count;
                for (int i = 0; i < pts.Count; i++)
                {
                    Vector3 dir = i < pts.Count - 1 ? pts[i + 1] - pts[i] : pts[i] - pts[i - 1];
                    if (i > 0 && i < pts.Count - 1) dir = (pts[i + 1] - pts[i - 1]);
                    dir.Normalize();
                    // parallel transport of the ring's frame so the bark doesn't twist
                    Vector3 nA = i == 0 ? (Mathf.Abs(dir.y) < 0.9f ? Vector3.Cross(dir, Vector3.up).normalized : Vector3.Cross(dir, Vector3.right).normalized)
                                        : Vector3.ProjectOnPlane(prevN, dir).normalized;
                    if (nA.sqrMagnitude < 0.5f) nA = Vector3.Cross(dir, Vector3.up).normalized;
                    prevN = nA;
                    Vector3 nB = Vector3.Cross(dir, nA);
                    if (i > 0) vAcc += Vector3.Distance(pts[i], pts[i - 1]) * uvMul;
                    float r = radii[i];
                    float circ = Mathf.Max(0.05f, r * 2f * Mathf.PI);
                    for (int s = 0; s <= sides; s++)
                    {
                        float a = s / (float)sides * Mathf.PI * 2f;
                        Vector3 o = nA * Mathf.Cos(a) + nB * Mathf.Sin(a);
                        b.v.Add(pts[i] + o * r);
                        b.n.Add(o);
                        b.uv.Add(new Vector2(s / (float)sides * Mathf.Max(1f, Mathf.Round(circ * uvMul)), vAcc));
                        b.c.Add(color);
                        b.uv1.Add(Vector2.zero);
                    }
                }
                int ring = sides + 1;
                for (int i = 0; i < pts.Count - 1; i++)
                for (int s = 0; s < sides; s++)
                {
                    int a0 = start + i * ring + s, a1 = a0 + 1, b0 = a0 + ring, b1 = b0 + 1;
                    b.t.Add(a0); b.t.Add(a1); b.t.Add(b0);
                    b.t.Add(a1); b.t.Add(b1); b.t.Add(b0);
                }
                if (capEnd)
                {
                    Vector3 last = pts[pts.Count - 1], dir = (pts[pts.Count - 1] - pts[pts.Count - 2]).normalized;
                    int ci = b.v.Count;
                    b.v.Add(last); b.n.Add(dir); b.uv.Add(new Vector2(0.5f, vAcc)); b.c.Add(color); b.uv1.Add(Vector2.zero);
                    int lastRing = start + (pts.Count - 1) * ring;
                    for (int s = 0; s < sides; s++) { b.t.Add(ci); b.t.Add(lastRing + s); b.t.Add(lastRing + s + 1); }
                }
            }

            public void Cylinder(string mat, Vector3 a, Vector3 b, float r, int sides, float uvMul = 1f, bool caps = true)
            {
                Tube(mat, new[] { a, b }, new[] { r, r }, sides, uvMul, caps);
                if (caps) Tube(mat, new[] { a + (a - b).normalized * 0.001f, a }, new[] { 0.0001f, r }, sides, uvMul);
            }

            /// <summary>A flat disc / ring (tank roofs, helipad).</summary>
            public void Disc(string mat, Vector3 c, float r0, float r1, float y0, float y1, int sides, float uvMul)
            {
                var b = B(mat);
                int start = b.v.Count;
                for (int s = 0; s <= sides; s++)
                {
                    float a = s / (float)sides * Mathf.PI * 2f;
                    var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                    var p0 = c + d * r0 + Vector3.up * y0;
                    var p1 = c + d * r1 + Vector3.up * y1;
                    var nrm = Vector3.Cross(Vector3.Cross(Vector3.up, d), p1 - p0).normalized;
                    if (nrm.y < 0) nrm = -nrm;
                    b.v.Add(p0); b.v.Add(p1);
                    b.n.Add(nrm); b.n.Add(nrm);
                    b.uv.Add(new Vector2(p0.x - c.x, p0.z - c.z) * uvMul); b.uv.Add(new Vector2(p1.x - c.x, p1.z - c.z) * uvMul);
                    b.c.Add(color); b.c.Add(color); b.uv1.Add(Vector2.zero); b.uv1.Add(Vector2.zero);
                }
                for (int s = 0; s < sides; s++)
                {
                    int i0 = start + s * 2;
                    b.t.Add(i0); b.t.Add(i0 + 2); b.t.Add(i0 + 1);
                    b.t.Add(i0 + 2); b.t.Add(i0 + 3); b.t.Add(i0 + 1);
                }
            }

            /// <summary>Any four points (clockwise seen from the front), UVs given.</summary>
            public void Quad(string mat, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
            {
                var buf = B(mat);
                var nrm = Vector3.Cross(b - a, d - a).normalized;
                if (nrm.sqrMagnitude < 0.5f) nrm = Vector3.Cross(c - b, a - b).normalized;
                int i = buf.v.Count;
                buf.v.Add(a); buf.v.Add(b); buf.v.Add(c); buf.v.Add(d);
                buf.uv.Add(ua); buf.uv.Add(ub); buf.uv.Add(uc); buf.uv.Add(ud);
                for (int k = 0; k < 4; k++) { buf.n.Add(nrm); buf.c.Add(color); buf.uv1.Add(Vector2.zero); }
                buf.t.Add(i); buf.t.Add(i + 1); buf.t.Add(i + 2);
                buf.t.Add(i); buf.t.Add(i + 2); buf.t.Add(i + 3);
            }

            /// <summary>A ribbon between two edge lines (roads, paths following the ground). u across, v along, metres.</summary>
            public void Strip(string mat, IList<Vector3> left, IList<Vector3> right, float uvMul)
            {
                float v = 0f;
                for (int i = 0; i < left.Count - 1; i++)
                {
                    float len = Vector3.Distance((left[i] + right[i]) * 0.5f, (left[i + 1] + right[i + 1]) * 0.5f);
                    float w0 = Vector3.Distance(left[i], right[i]), w1 = Vector3.Distance(left[i + 1], right[i + 1]);
                    anchor = left[i];
                    Quad(mat, left[i + 1], right[i + 1], right[i], left[i],
                        new Vector2(0, v + len) * uvMul, new Vector2(w1, v + len) * uvMul, new Vector2(w0, v) * uvMul, new Vector2(0, v) * uvMul);
                    v += len;
                }
            }

            /// <summary>An outline (local xz, clockwise from above) extruded from y0 to y1 and placed by the matrix:
            /// gable ends, hulls, fins, wedges.</summary>
            public void Prism(string mat, IList<Vector2> outline, float y0, float y1, Matrix4x4 m, float uvMul = 1f, bool top = true, bool bottomFace = false)
            {
                int n = outline.Count;
                float u = 0f;
                for (int i = 0; i < n; i++)
                {
                    var p0 = outline[i]; var p1 = outline[(i + 1) % n];
                    float len = Vector2.Distance(p0, p1);
                    var a = m.MultiplyPoint3x4(new Vector3(p0.x, y1, p0.y));
                    var b = m.MultiplyPoint3x4(new Vector3(p1.x, y1, p1.y));
                    var c = m.MultiplyPoint3x4(new Vector3(p1.x, y0, p1.y));
                    var d = m.MultiplyPoint3x4(new Vector3(p0.x, y0, p0.y));
                    Quad(mat, b, a, d, c, new Vector2(u + len, y1) * uvMul, new Vector2(u, y1) * uvMul, new Vector2(u, y0) * uvMul, new Vector2(u + len, y0) * uvMul);
                    u += len;
                }
                if (top || bottomFace)
                {
                    var buf = B(mat);
                    foreach (bool up in new[] { true, false })
                    {
                        if (up && !top || !up && !bottomFace) continue;
                        float y = up ? y1 : y0;
                        int s = buf.v.Count;
                        var nrm = m.MultiplyVector(up ? Vector3.up : Vector3.down).normalized;
                        for (int i = 0; i < n; i++)
                        {
                            buf.v.Add(m.MultiplyPoint3x4(new Vector3(outline[i].x, y, outline[i].y)));
                            buf.n.Add(nrm); buf.uv.Add(outline[i] * uvMul); buf.c.Add(color); buf.uv1.Add(Vector2.zero);
                        }
                        for (int i = 1; i < n - 1; i++)
                        {
                            if (up) { buf.t.Add(s); buf.t.Add(s + i); buf.t.Add(s + i + 1); }
                            else { buf.t.Add(s); buf.t.Add(s + i + 1); buf.t.Add(s + i); }
                        }
                    }
                }
            }

            /// <summary>Tube whose cross-section is an ellipse (rx along the side axis, ry along the up axis).</summary>
            public void Loft(string mat, IList<Vector3> pts, IList<float> rx, IList<float> ry, Vector3 sideAxis, int sides, float uvMul = 1f)
            {
                var b = B(mat);
                int start = b.v.Count;
                float vAcc = 0f;
                for (int i = 0; i < pts.Count; i++)
                {
                    Vector3 dir = (i < pts.Count - 1 ? pts[i + 1] - pts[i] : pts[i] - pts[i - 1]).normalized;
                    Vector3 sx = Vector3.ProjectOnPlane(sideAxis, dir).normalized;
                    Vector3 sy = Vector3.Cross(dir, sx);
                    if (i > 0) vAcc += Vector3.Distance(pts[i], pts[i - 1]) * uvMul;
                    for (int s = 0; s <= sides; s++)
                    {
                        float a = s / (float)sides * Mathf.PI * 2f;
                        float ca = Mathf.Cos(a), sa = Mathf.Sin(a);
                        b.v.Add(pts[i] + sx * (ca * rx[i]) + sy * (sa * ry[i]));
                        b.n.Add((sx * (ca / Mathf.Max(0.01f, rx[i])) + sy * (sa / Mathf.Max(0.01f, ry[i]))).normalized);
                        b.uv.Add(new Vector2(s / (float)sides * Mathf.Max(1f, Mathf.Round((rx[i] + ry[i]) * Mathf.PI * uvMul)), vAcc));
                        b.c.Add(color); b.uv1.Add(Vector2.zero);
                    }
                }
                int ring = sides + 1;
                for (int i = 0; i < pts.Count - 1; i++)
                for (int s = 0; s < sides; s++)
                {
                    int a0 = start + i * ring + s, a1 = a0 + 1, b0 = a0 + ring, b1 = b0 + 1;
                    b.t.Add(a0); b.t.Add(a1); b.t.Add(b0);
                    b.t.Add(a1); b.t.Add(b1); b.t.Add(b0);
                }
            }

            /// <summary>Makes one renderer per (material, cell). cull = screen height below which it is hidden (0 = never).</summary>
            public List<GameObject> Emit(Transform parent, System.Func<string, Material> mats, bool shadows, float cull = 0f, bool tangents = true)
            {
                var made = new List<GameObject>();
                var holder = new GameObject(name).transform;
                holder.SetParent(parent, false);
                int i = 0;
                foreach (var kv in bufs)
                {
                    var b = kv.Value;
                    if (b.t.Count == 0) continue;
                    var mat = mats(kv.Key.Item1);
                    if (!mat) { Debug.LogError($"[Bog] no material '{kv.Key.Item1}' for {name}"); continue; }
                    // vertices relative to the cell's centre so bounds and LOD distances are local
                    var centre = new Vector3((kv.Key.Item2 + 0.5f) * cell, 0f, (kv.Key.Item3 + 0.5f) * cell);
                    var verts = new Vector3[b.v.Count];
                    float minY = float.MaxValue;
                    for (int k = 0; k < verts.Length; k++) minY = Mathf.Min(minY, b.v[k].y);
                    centre.y = minY;
                    for (int k = 0; k < verts.Length; k++) verts[k] = b.v[k] - centre;
                    var mesh = new Mesh { name = $"{name}_{kv.Key.Item1}_{i++}" };
                    if (verts.Length > 65000) mesh.indexFormat = IndexFormat.UInt32;
                    mesh.SetVertices(verts);
                    mesh.SetNormals(b.n);
                    mesh.SetUVs(0, b.uv);
                    mesh.SetUVs(1, b.uv1);
                    mesh.SetColors(b.c);
                    mesh.SetTriangles(b.t, 0);
                    mesh.RecalculateBounds();
                    if (tangents) mesh.RecalculateTangents();
                    var go = new GameObject(mesh.name);
                    go.transform.SetParent(holder, false);
                    go.transform.localPosition = centre;
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var mr = go.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = mat;
                    mr.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
                    GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.OccludeeStatic);
                    if (cull > 0f)
                    {
                        var lg = go.AddComponent<LODGroup>();
                        lg.SetLODs(new[] { new LOD(cull, new Renderer[] { mr }) });
                        lg.RecalculateBounds();
                    }
                    made.Add(go);
                }
                bufs.Clear();
                return made;
            }
        }

        // ================================================================== materials
        readonly Dictionary<string, Material> mats = new Dictionary<string, Material>();
        Material M(string key) => mats.TryGetValue(key, out var m) ? m : null;

        enum TexKind { Color, Normal, Linear }

        static Texture2D Tex(string path, TexKind kind, int maxSize = 2048)
        {
            if (!File.Exists(path)) return null;
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (!ti) { AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport); ti = AssetImporter.GetAtPath(path) as TextureImporter; }
            if (ti)
            {
                bool dirty = false;
                var type = kind == TexKind.Normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                if (ti.textureType != type) { ti.textureType = type; dirty = true; }
                bool srgb = kind == TexKind.Color;
                if (kind != TexKind.Normal && ti.sRGBTexture != srgb) { ti.sRGBTexture = srgb; dirty = true; }
                if (ti.maxTextureSize != maxSize) { ti.maxTextureSize = maxSize; dirty = true; }
                if (ti.wrapMode != TextureWrapMode.Repeat) { ti.wrapMode = TextureWrapMode.Repeat; dirty = true; }
                if (ti.anisoLevel != 4) { ti.anisoLevel = 4; dirty = true; }
                if (dirty) ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>
        /// Poly Haven's ARM map (R occlusion, G roughness, B metal) plus the height map, repacked once into the
        /// layout both URP Lit (R metal, A smoothness, G occlusion) and terrain mask maps (B height) read.
        /// </summary>
        static Texture2D PackedMask(string dir, string set, string res)
        {
            string outPath = $"{dir}/{set}_mask.png";
            if (!File.Exists(outPath))
            {
                string arm = $"{dir}/{set}_arm_{res}.jpg", disp = $"{dir}/{set}_disp_{res}.jpg";
                if (!File.Exists(arm)) return null;
                var a = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
                a.LoadImage(File.ReadAllBytes(arm));
                Texture2D d = null;
                if (File.Exists(disp)) { d = new Texture2D(2, 2, TextureFormat.RGBA32, false, true); d.LoadImage(File.ReadAllBytes(disp)); }
                int n = Mathf.Min(1024, a.width);
                var outT = new Texture2D(n, n, TextureFormat.RGBA32, false, true);
                var px = new Color32[n * n];
                var ap = a.GetPixels32();
                var dp = d ? d.GetPixels32() : null;
                for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    int sx = x * a.width / n, sy = y * a.height / n;
                    var s = ap[sy * a.width + sx];
                    byte h = 128;
                    if (dp != null) h = dp[(sy * d.height / a.height) * d.width + sx * d.width / a.width].r;
                    px[y * n + x] = new Color32(s.b, s.r, h, (byte)(255 - s.g));
                }
                outT.SetPixels32(px);
                File.WriteAllBytes(outPath, outT.EncodeToPNG());
                Object.DestroyImmediate(a); Object.DestroyImmediate(outT); if (d) Object.DestroyImmediate(d);
                AssetDatabase.ImportAsset(outPath, ImportAssetOptions.ForceSynchronousImport);
            }
            return Tex(outPath, TexKind.Linear, 1024);
        }

        /// <summary>
        /// A recoloured copy of a set's diffuse (saturation, tint, gain), made once next to it: some photo sets are
        /// the right material in the wrong colour (the gravel is orange quarry stone; Welsh path and ballast are grey).
        /// </summary>
        static Texture2D Recoloured(string set, string suffix, float sat, Color tint, float gain)
        {
            string dir = $"{Art}/Textures/{set}", outPath = $"{dir}/{set}_diff_{suffix}.png";
            if (!File.Exists(outPath))
            {
                var src = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                src.LoadImage(File.ReadAllBytes($"{dir}/{set}_diff_2k.jpg"));
                int n = Mathf.Min(1024, src.width);
                var dst = new Texture2D(n, n, TextureFormat.RGB24, false);
                var sp = src.GetPixels32();
                var dp = new Color32[n * n];
                for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    var s = (Color)sp[(y * src.height / n) * src.width + x * src.width / n];
                    float l = s.r * 0.3f + s.g * 0.59f + s.b * 0.11f;
                    var c = Color.Lerp(new Color(l, l, l), s, sat) * tint * gain;
                    dp[y * n + x] = new Color(Mathf.Clamp01(c.r), Mathf.Clamp01(c.g), Mathf.Clamp01(c.b), 1f);
                }
                dst.SetPixels32(dp);
                File.WriteAllBytes(outPath, dst.EncodeToPNG());
                Object.DestroyImmediate(src); Object.DestroyImmediate(dst);
                AssetDatabase.ImportAsset(outPath, ImportAssetOptions.ForceSynchronousImport);
            }
            return Tex(outPath, TexKind.Color, 1024);
        }

        /// <summary>A landmark or beacon material on ZS/BogSkyline (fog scaled down, optional HDR emission).</summary>
        Material Skyline(string key, string set, float tile, Color tint, float fogScale, Color emission = default)
        {
            var m = new Material(Shader.Find("ZS/BogSkyline")) { name = "Bog_" + key };
            if (set != null) { m.SetTexture("_BaseMap", Tex($"{Art}/Textures/{set}/{set}_diff_2k.jpg", TexKind.Color)); m.SetTextureScale("_BaseMap", Vector2.one / tile); }
            m.SetColor("_BaseColor", tint);
            m.SetColor("_EmissionColor", emission);
            m.SetFloat("_FogScale", fogScale);
            return SaveMat(m);
        }

        public static Shader LitShader => Shader.Find("Universal Render Pipeline/Lit");

        Material SaveMat(Material m)
        {
            PrototypeBuilder.EnsureFolder(ctx.genDir + "/Materials");
            m.enableInstancing = true;
            AssetDatabase.CreateAsset(m, $"{ctx.genDir}/Materials/{m.name}.mat");
            mats[m.name] = m;
            return m;
        }

        /// <summary>URP Lit from a downloaded set: tile = metres one texture repeat covers.</summary>
        Material LitSet(string key, string set, float tile, Color tint, float smooth = 1f, float normal = 1f, string res = "2k", Texture2D diffOverride = null)
        {
            string dir = $"{Art}/Textures/{set}";
            var m = new Material(LitShader) { name = "Bog_" + key };
            var diff = diffOverride ? diffOverride : Tex($"{dir}/{set}_diff_{res}.jpg", TexKind.Color);
            var nrm = Tex($"{dir}/{set}_nor_gl_{res}.jpg", TexKind.Normal);
            var mask = PackedMask(dir, set, res);
            if (!diff) Debug.LogError($"[Bog] texture set {set} missing in {dir}");
            m.SetTexture("_BaseMap", diff);
            m.SetColor("_BaseColor", tint);
            m.SetTextureScale("_BaseMap", Vector2.one / tile);
            if (nrm) { m.SetTexture("_BumpMap", nrm); m.SetFloat("_BumpScale", normal); m.EnableKeyword("_NORMALMAP"); }
            if (mask)
            {
                m.SetTexture("_MetallicGlossMap", mask); m.EnableKeyword("_METALLICSPECGLOSSMAP");
                m.SetTexture("_OcclusionMap", mask); m.EnableKeyword("_OCCLUSIONMAP"); m.SetFloat("_OcclusionStrength", 0.9f);
                m.SetFloat("_Smoothness", smooth);
            }
            else m.SetFloat("_Smoothness", 0.25f * smooth);
            return SaveMat(m);
        }

        /// <summary>Plain URP Lit colour (painted metal, glass, plastic) with no texture.</summary>
        Material LitColor(string key, Color c, float smooth, float metal = 0f, Color? emission = null)
        {
            var m = new Material(LitShader) { name = "Bog_" + key };
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_Metallic", metal);
            if (emission.HasValue)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emission.Value);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            return SaveMat(m);
        }

        /// <summary>A textured set re-tinted (painted versions of the same metal or wood).</summary>
        Material Variant(string key, string baseKey, Color tint, float smooth = -1f)
        {
            var m = new Material(Mat(baseKey)) { name = "Bog_" + key };
            m.SetColor("_BaseColor", tint);
            if (smooth >= 0f) m.SetFloat("_Smoothness", smooth);
            return SaveMat(m);
        }

        Material Mat(string key)
        {
            var m = M("Bog_" + key);
            if (!m) Debug.LogError("[Bog] material not defined: " + key);
            return m;
        }

        // ================================================================== small helpers
        Vector3 P(float lx, float lz, float up = 0f) => ctx.W(lx, lz, up);                                  // on the ground
        Vector3 L(float lx, float lz, float yOff) => new Vector3(ctx.origin.x + lx, ctx.origin.y + yOff, ctx.origin.z + lz); // at a pad-relative height
        float GroundOff(float lx, float lz) => ctx.groundY(ctx.origin.x + lx, ctx.origin.z + lz) - ctx.origin.y;

        GameObject Col(Transform parent, string name, Vector3 centre, Quaternion rot, Vector3 size, int layer = 0)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(centre, rot);
            go.layer = layer;
            go.AddComponent<BoxCollider>().size = size;
            return go;
        }

        GameObject Node(Transform parent, string name, Vector3 pos, float yaw = 0f)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0, yaw, 0));
            return go;
        }

        /// <summary>Block-letter sign text (BuildKit's glyphs), re-skinned with a plain lit paint so it sits in the PBR world.</summary>
        void SignText(Transform p, string text, Vector3 worldPos, float yaw, float size, Color color)
        {
            var holder = Node(p, "SignText", worldPos, 0f).transform;
            BuildKit.Text(ctx.build, holder, text, Vector3.zero, yaw, size, color);
            string key = "Paint_" + ColorUtility.ToHtmlStringRGB(color);
            var mat = M("Bog_" + key) ?? LitColor(key, color, 0.35f);
            // the glyphs come as one object per pixel run: merge them into one mesh per sign line
            var parts = new List<CombineInstance>();
            foreach (var mf in holder.GetComponentsInChildren<MeshFilter>())
                if (mf.sharedMesh) parts.Add(new CombineInstance { mesh = mf.sharedMesh, transform = holder.worldToLocalMatrix * mf.transform.localToWorldMatrix });
            var merged = new Mesh { name = "SignText_" + text };
            merged.CombineMeshes(parts.ToArray(), true, true);
            merged.RecalculateBounds();
            for (int i = holder.childCount - 1; i >= 0; i--) Object.DestroyImmediate(holder.GetChild(i).gameObject);
            holder.gameObject.AddComponent<MeshFilter>().sharedMesh = merged;
            var rend = holder.gameObject.AddComponent<MeshRenderer>();
            rend.sharedMaterial = mat;
            rend.shadowCastingMode = ShadowCastingMode.Off;
        }

        // ------------------------------------------------------------------ downloaded models (glTF via glTFast)
        readonly Dictionary<string, GameObject> modelCache = new Dictionary<string, GameObject>();

        GameObject Model(string id)
        {
            if (modelCache.TryGetValue(id, out var m)) return m;
            string path = $"{Art}/Models/{id}/{id}.gltf";
            m = File.Exists(path) ? AssetDatabase.LoadAssetAtPath<GameObject>(path) : null;
            if (!m) Debug.LogError($"[Bog] model {id} did not import ({path})");
            modelCache[id] = m;
            return m;
        }

        /// <summary>Places a downloaded model on the ground (or at y) with a box collider round it when solid.</summary>
        GameObject Prop(string id, Transform parent, Vector3 pos, float yaw, float scale = 1f, bool solid = true, Vector3? euler = null, string colliderName = null)
        {
            var src = Model(id);
            if (!src) return null;
            var go = (GameObject)Object.Instantiate(src, parent);
            go.name = colliderName ?? id;
            go.transform.SetPositionAndRotation(pos, euler.HasValue ? Quaternion.Euler(euler.Value) : Quaternion.Euler(0, yaw, 0));
            go.transform.localScale = Vector3.one * scale;
            foreach (var c in go.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
            if (solid)
            {
                var b = new Bounds();
                bool any = false;
                foreach (var r in go.GetComponentsInChildren<Renderer>())
                {
                    var lb = r.bounds;
                    if (!any) { b = lb; any = true; } else b.Encapsulate(lb);
                }
                if (any)
                {
                    var bc = go.AddComponent<BoxCollider>();
                    bc.center = go.transform.InverseTransformPoint(b.center);
                    var s = go.transform.InverseTransformVector(b.size);
                    bc.size = new Vector3(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z)) * 0.85f;
                }
            }
            foreach (var r in go.GetComponentsInChildren<Renderer>())
                if (r.bounds.size.magnitude < 1.2f) r.shadowCastingMode = ShadowCastingMode.Off;
            return go;
        }

        static float Hash(float x, float z)
        {
            unchecked
            {
                uint h = (uint)((int)(x * 73.13f) * 73856093 ^ (int)(z * 91.7f) * 19349663 ^ 0x5bd1e995);
                h = (h ^ (h >> 15)) * 2246822519u;
                return ((h ^ (h >> 13)) & 0xffffff) / (float)0xffffff;
            }
        }

        static float SegDist(Vector2 p, Vector2 a, Vector2 b, out float t)
        {
            var ab = b - a;
            float l2 = ab.sqrMagnitude;
            t = l2 < 1e-6f ? 0f : Mathf.Clamp01(Vector2.Dot(p - a, ab) / l2);
            return Vector2.Distance(p, a + ab * t);
        }

        static float PolyDist(Vector2 p, IList<Vector2> pts, out float along)
        {
            float best = float.MaxValue; along = 0f; float acc = 0f;
            for (int i = 0; i < pts.Count - 1; i++)
            {
                float d = SegDist(p, pts[i], pts[i + 1], out float t);
                float segLen = Vector2.Distance(pts[i], pts[i + 1]);
                if (d < best) { best = d; along = acc + t * segLen; }
                acc += segLen;
            }
            return best;
        }
    }
}
