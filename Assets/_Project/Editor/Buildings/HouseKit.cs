using System.Collections.Generic;
using UnityEngine;

namespace ZS.EditorTools
{
    /// <summary>
    /// The building kit (rework 2, MAP007): walls with real depth (thick walls, recessed windows and doors, projecting
    /// sills, lintels, plinths), slate roofs with thickness, ridge tiles and chimney stacks with pots, cast-iron gutters
    /// and downpipes, and the Blender-made joinery from <see cref="KitMeshes"/>. Everything is built as parts named
    /// "Name#surface" (see DetailRules.TagLayer) so the mesh merge gives each part its photo surface (stone, render,
    /// slate, painted wood...) in the world shader, and each building gets three detail levels:
    ///  - LOD0 (near): everything;
    ///  - LOD1 (street distance): the same massing, simpler joinery, no small fittings;
    ///  - LOD2 (far): a box, a roof and dark window panels.
    /// Colliders come only from the parts the caller marks solid (in LOD0).
    /// Every building faces +Z (front door on the +Z side), origin = ground level at the footprint centre.
    /// </summary>
    public static partial class HouseKit
    {
        public const int L0 = 1, L1 = 2, L2 = 4, Near = L0 | L1, All = L0 | L1 | L2;
        public const float Glossy = 0.9f;

        /// <summary>A local frame on a building: origin, rotation. Local x runs along a wall, y up, z out of the wall.</summary>
        public struct Frame
        {
            public Vector3 o;
            public Quaternion q;
            public Frame(Vector3 origin, float yaw) { o = origin; q = Quaternion.Euler(0, yaw, 0); }
            public Frame(Vector3 origin, Quaternion rot) { o = origin; q = rot; }
            public Vector3 P(float x, float y, float z) => o + q * new Vector3(x, y, z);
            public Vector3 P(Vector3 v) => o + q * v;
            public Quaternion R(Vector3 euler) => q * Quaternion.Euler(euler);
            public static Frame Front(float z) => new Frame(new Vector3(0, 0, z), 0f);
            public static Frame Back(float z) => new Frame(new Vector3(0, 0, z), 180f);
            public static Frame Side(float x) => new Frame(new Vector3(x, 0, 0), x > 0 ? 90f : -90f);
        }

        /// <summary>An opening in a wall: centre along the wall, width, sill height (bottom), height.</summary>
        public struct Hole
        {
            public float x, w, sill, h;
            public Hole(float x, float w, float sill, float h) { this.x = x; this.w = w; this.sill = sill; this.h = h; }
            public float Top => sill + h;
        }

        // ================================================================================== palette
        /// <summary>Colours and surfaces of one building.</summary>
        public sealed class Palette
        {
            public string wallTag = "render"; public Color wall = new Color(0.62f, 0.6f, 0.55f);
            public string dressTag = "kerb"; public Color dress = new Color(0.72f, 0.7f, 0.66f);   // sills, lintels, copings
            public string plinthTag = "plaster"; public Color plinth = new Color(0.1f, 0.1f, 0.1f);
            public string stackTag = "brick"; public Color stack = new Color(0.5f, 0.3f, 0.24f);
            public Color slate = new Color(0.33f, 0.35f, 0.38f);
            public Color ridge = new Color(0.42f, 0.24f, 0.18f);
            public Color joinery = new Color(0.86f, 0.85f, 0.8f);     // window paint
            public Color door = new Color(0.2f, 0.28f, 0.42f);
            public Color iron = new Color(0.07f, 0.07f, 0.075f);       // rainwater goods, railings
            public Color glass = new Color(0.035f, 0.04f, 0.045f);

            public (string tag, Color c, float spec) Surface(string surface, Color? paint = null)
            {
                switch (surface)
                {
                    case "paint": return ("paint", paint ?? joinery, 0f);
                    case "glass": return ("none", glass, Glossy);
                    case "metal": return ("metal", iron, 0f);
                    case "iron": return ("metal", iron * 0.9f, 0f);
                    case "brass": return ("none", new Color(0.46f, 0.36f, 0.16f), Glossy);
                    case "upvc": return ("plaster", new Color(0.86f, 0.86f, 0.84f), 0f);
                    case "plastic": return ("plaster", new Color(0.8f, 0.8f, 0.78f), 0f);
                    case "alu": return ("none", new Color(0.5f, 0.52f, 0.54f), Glossy);
                    case "stone": return (dressTag, dress, 0f);
                    case "terracotta": return ("plaster", new Color(0.5f, 0.27f, 0.18f), 0f);
                    case "ridge": return ("plaster", ridge, 0f);
                    case "lead": return ("slate", slate * 0.95f, 0f);       // the steeple's cladding
                    case "planks": return ("planks", new Color(0.55f, 0.45f, 0.33f), 0f);
                    case "dark": return ("none", new Color(0.025f, 0.022f, 0.02f), 0f);
                    default: return ("none", Color.gray, 0f);
                }
            }
        }

        // ================================================================================== the target: three detail levels
        public sealed class Kit
        {
            public readonly Transform root, l0, l1, l2;
            public readonly Palette pal;
            public readonly System.Random rng;

            public Kit(Transform root, Palette pal, System.Random rng)
            {
                this.root = root; this.pal = pal; this.rng = rng;
                l0 = Level(root, "LOD0"); l1 = Level(root, "LOD1"); l2 = Level(root, "LOD2");
                // marks a kit-built building (region builders that dress the old kit leave these alone)
                if (!root.Find("KitV2")) new GameObject("KitV2").transform.SetParent(root, false);
            }

            static Transform Level(Transform root, string n)
            {
                var t = root.Find(n);
                if (t) return t;
                t = new GameObject(n).transform;
                t.SetParent(root, false);
                return t;
            }

            public float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            public bool Chance(float p) => rng.NextDouble() < p;
            public T Pick<T>(IList<T> l) => l[rng.Next(l.Count)];

            IEnumerable<Transform> Targets(int lv)
            {
                if ((lv & L0) != 0) yield return l0;
                if ((lv & L1) != 0) yield return l1;
                if ((lv & L2) != 0) yield return l2;
            }

            /// <summary>A chamfered box part on the given levels (root-local position and rotation); solid = a collider on the
            /// LOD0 copy (or on the first level drawn).</summary>
            public GameObject Box(int lv, string name, string tag, Vector3 c, Vector3 size, Color col, Quaternion rot, bool solid = false, float spec = 0f, float bevel = 0.012f)
            {
                GameObject first = null;
                foreach (var t in Targets(lv))
                {
                    // chamfered on the near level only (a bevelled box is 108 triangles, a plain one 12): at 30 m and
                    // beyond a 1 cm chamfer is under a pixel
                    GameObject go;
                    if (t == l0 && bevel > 0f) go = ModelBuilder.Box(t, name + "#" + tag, c, size, col, rot.eulerAngles, bevel, 1f, spec);
                    else go = ModelBuilder.Part(t, name + "#" + tag, PlainBox(size), MaterialLibrary.Toon(col, 1f, spec), c, rot.eulerAngles, Vector3.one);
                    if (!first)
                    {
                        first = go;
                        if (solid) { var bc = go.AddComponent<BoxCollider>(); bc.size = size; }
                    }
                }
                return first;
            }

            public GameObject Box(int lv, string name, string tag, Vector3 c, Vector3 size, Color col, bool solid = false, float spec = 0f, float bevel = 0.012f)
                => Box(lv, name, tag, c, size, col, Quaternion.identity, solid, spec, bevel);

            /// <summary>A see-through pane (shop windows) on the given levels: transparent, glossy, casts no shadow.</summary>
            public void Glass(int lv, string name, Vector3 c, Vector3 size, Quaternion rot)
            {
                foreach (var t in Targets(lv))
                    ModelBuilder.Part(t, name + "#none", PlainBox(size), ClearGlass(), c, rot.eulerAngles, Vector3.one, false);
            }

            /// <summary>A cylinder part (axis along local Y of rot) on the given levels.</summary>
            public void Cyl(int lv, string name, string tag, Vector3 c, float radius, float length, Color col, Quaternion rot, float spec = 0f)
            {
                foreach (var t in Targets(lv))
                    ModelBuilder.Part(t, name + "#" + tag, MeshFactory.Cylinder, MaterialLibrary.Toon(col, 1f, spec), c, rot.eulerAngles, new Vector3(radius * 2f, length * 0.5f, radius * 2f));
            }

            /// <summary>An invisible collider box under the building (for solid volumes drawn by several parts).</summary>
            public void Collider(string name, Vector3 c, Vector3 size, Quaternion? rot = null)
            {
                var go = new GameObject(name);
                go.transform.SetParent(root, false);
                go.transform.localPosition = c;
                go.transform.localRotation = rot ?? Quaternion.identity;
                go.AddComponent<BoxCollider>().size = size;
            }

            /// <summary>A Blender kit piece (all its surfaces) on the given levels. paint overrides the joinery colour;
            /// tagOverride replaces the surface tag of the "stone" parts.</summary>
            public void Piece(int lv, string piece, Vector3 pos, Quaternion rot, Vector3 scale, Color? paint = null, Color? glass = null, string stoneTag = null, Color? stone = null)
            {
                var parts = KitMeshes.Parts(piece);
                foreach (var t in Targets(lv))
                    foreach (var (surface, mesh) in parts)
                    {
                        var (tag, c, spec) = pal.Surface(surface, paint);
                        if (surface == "glass" && glass.HasValue && glass.Value.a < 0.99f)
                        {
                            // see-through glass (shop windows, rooms you can walk into): its own transparent material
                            var g = ModelBuilder.Part(t, piece + "_glass#none", mesh, ClearGlass(), pos, rot.eulerAngles, scale, false);
                            continue;
                        }
                        if (surface == "glass" && glass.HasValue) c = glass.Value;
                        if (surface == "stone") { if (stoneTag != null) tag = stoneTag; if (stone.HasValue) c = stone.Value; }
                        var go = ModelBuilder.Part(t, piece + "#" + tag, mesh, MaterialLibrary.Toon(c, 1f, spec), pos, rot.eulerAngles, scale);
                        go.name = piece + "_" + surface + "#" + tag;
                    }
            }

            /// <summary>Merges each detail level into a few meshes and ties them together in a LOD group.</summary>
            public void Finish(float lod0 = 0.2f, float lod1 = 0.055f, float cull = 0.004f)
            {
                // every part gets UVs in metres before the merge, and the merged meshes are drawn from them (_LayerMapping 2):
                // brick courses and slate rows follow the building at any rotation and run down the roof slope (lead: the
                // world-space triplanar ran them diagonally across every building not square to the world)
                var temp = new List<Mesh>();
                MetricUVs(root, l0, temp); MetricUVs(root, l1, temp); MetricUVs(root, l2, temp);
                MeshCombiner.CombineExcluding(l0, null);
                MeshCombiner.CombineExcluding(l1, null);
                MeshCombiner.CombineExcluding(l2, null);
                foreach (var m in temp) if (m) Object.DestroyImmediate(m);
                UseMeshUVs(l0); UseMeshUVs(l1); UseMeshUVs(l2);
                var lods = new List<LOD>();
                var r0 = l0.GetComponentsInChildren<Renderer>(true);
                var r1 = l1.GetComponentsInChildren<Renderer>(true);
                var r2 = l2.GetComponentsInChildren<Renderer>(true);
                if (r0.Length > 0) lods.Add(new LOD(lod0, r0));
                if (r1.Length > 0) lods.Add(new LOD(lod1, r1));
                if (r2.Length > 0) lods.Add(new LOD(cull, r2));
                if (lods.Count == 0) return;
                var lg = root.GetComponent<LODGroup>();
                if (!lg) lg = root.gameObject.AddComponent<LODGroup>();
                // rework 3 (item 17): the switches popped (fadeMode None) and read as textures glitching while walking;
                // the levels now cross-fade (ZS/Toon has the LOD_FADE_CROSSFADE variant, URP's cross-fade is on)
                lg.fadeMode = LODFadeMode.CrossFade;
                lg.animateCrossFading = true;
                lg.SetLODs(lods.ToArray());
                lg.RecalculateBounds();
            }
        }

        // ================================================================================== surfaces from the meshes' own UVs
        /// <summary>
        /// Gives every ZS/Toon part under a detail level UVs in metres (copies of the shared meshes, destroyed after the
        /// merge): boxes, slabs and prisms project each face onto its own plane in the building's space (u along the face,
        /// v up it or up the slope), so courses run on across neighbouring parts and round corners; the Blender pieces
        /// keep their box-projected metre UVs, scaled by how far the piece was stretched; cylinders are unrolled.
        /// </summary>
        static void MetricUVs(Transform root, Transform level, List<Mesh> temp)
        {
            var toRoot = root.worldToLocalMatrix;
            var rs = root.lossyScale;
            foreach (var mf in level.GetComponentsInChildren<MeshFilter>(true))
            {
                var src = mf.sharedMesh;
                var mr = mf.GetComponent<MeshRenderer>();
                var mat = mr ? mr.sharedMaterial : null;
                if (!src || !mat || !mat.shader || mat.shader.name != "ZS/Toon") continue;
                if (mat.HasProperty("_BaseMap") && mat.GetTexture("_BaseMap")) continue;     // textured parts keep their UVs
                var v = src.vertices; var n = src.normals; var uv = src.uv;
                if (n == null || n.Length != v.Length) continue;
                bool piece = src.name.Contains("__"), cyl = src.name == "Cylinder";
                bool hasUv = uv != null && uv.Length == v.Length;
                var M = toRoot * mf.transform.localToWorldMatrix;
                var ls = mf.transform.lossyScale;
                var s = new Vector3(Mathf.Abs(ls.x / rs.x), Mathf.Abs(ls.y / rs.y), Mathf.Abs(ls.z / rs.z));
                var outUv = new Vector2[v.Length];
                for (int i = 0; i < v.Length; i++)
                {
                    if (piece && hasUv)
                    {
                        // house_kit.py's box_uv: a face along Blender X (Unity X) uses (Y, Z) = Unity (z, y), along Blender
                        // Y (Unity Z) uses (X, Z) = Unity (x, y), a level face uses (X, Y) = Unity (x, z)
                        var ln = n[i];
                        float ax = Mathf.Abs(ln.x), ay = Mathf.Abs(ln.y), az = Mathf.Abs(ln.z);
                        var f = ax >= ay && ax >= az ? new Vector2(s.z, s.y) : az >= ay ? new Vector2(s.x, s.y) : new Vector2(s.x, s.z);
                        outUv[i] = Vector2.Scale(uv[i], f);
                    }
                    else if (cyl && hasUv)
                    {
                        // Unity's cylinder: 2 units long, radius 0.5; u round the side, v along it; the caps planar over the diameter
                        outUv[i] = Mathf.Abs(n[i].y) > 0.9f ? uv[i] * s.x : new Vector2(uv[i].x * Mathf.PI * s.x, uv[i].y * 2f * s.y);
                    }
                    else outUv[i] = FaceUV(M.MultiplyPoint3x4(v[i]), M.MultiplyVector(n[i]).normalized);
                }
                var m = Object.Instantiate(src);
                m.name = src.name;
                m.uv = outUv;
                mf.sharedMesh = m;
                temp.Add(m);
            }
        }

        /// <summary>UVs in metres for a point on a flat face (building space): u along the face, v up it (or up the slope).</summary>
        public static Vector2 FaceUV(Vector3 p, Vector3 n)
        {
            if (Mathf.Abs(n.y) > 0.97f) return new Vector2(p.x, p.z);
            var t = Vector3.Cross(Vector3.up, n).normalized;
            var b = Vector3.Cross(n, t);
            return new Vector2(Vector3.Dot(p, t), Vector3.Dot(p, b));
        }

        static readonly Dictionary<Material, Material> uvTwins = new Dictionary<Material, Material>();
        static readonly int LayerMappingId = Shader.PropertyToID("_LayerMapping");
        static bool loggedMapping;

        /// <summary>
        /// The merged meshes draw their surface layers from UV0 (the art stream's ZS/Toon _LayerMapping 2: UV0 in metres
        /// with tangent-space normals) on twins of the merge's vertex-colour materials, and get tangents for it.
        /// </summary>
        static void UseMeshUVs(Transform level)
        {
            foreach (var mr in level.GetComponentsInChildren<MeshRenderer>(true))
            {
                var mats = mr.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = mats[i];
                    if (!m || !m.shader || m.shader.name != "ZS/Toon" || !m.HasProperty("_UseVertexColor") || m.GetFloat("_UseVertexColor") < 0.5f) continue;
                    if (!uvTwins.TryGetValue(m, out var tw) || !tw)
                    {
                        tw = new Material(m) { name = m.name + "_UV", enableInstancing = true };
                        tw.SetFloat(LayerMappingId, 2f);
                        uvTwins[m] = tw;
                        if (!loggedMapping)
                        {
                            loggedMapping = true;
                            // HasProperty is true for any value set on the material: ask the shader itself
                            bool inShader = tw.shader.FindPropertyIndex("_LayerMapping") >= 0;
                            Debug.Log($"[Kit] kit surfaces from mesh UVs: _LayerMapping = 2 {(inShader ? "(used by this ZS/Toon)" : "(stored; this ZS/Toon has no _LayerMapping yet, so it draws world triplanar until the art stream's shader is merged)")}");
                        }
                    }
                    // the merge fills its twins' layer arrays lazily: keep this one in step
                    foreach (var tex in new[] { "_DetailArray", "_DetailNormalArray", "_GrimeMap" })
                        if (m.HasProperty(tex) && tw.GetTexture(tex) != m.GetTexture(tex)) tw.SetTexture(tex, m.GetTexture(tex));
                    foreach (var fl in new[] { "_HasDetail", "_HasDetailNormal" })
                        if (m.HasProperty(fl)) tw.SetFloat(fl, m.GetFloat(fl));
                    mats[i] = tw;
                    changed = true;
                }
                if (!changed) continue;
                mr.sharedMaterials = mats;
                var mf = mr.GetComponent<MeshFilter>();
                if (mf && mf.sharedMesh) mf.sharedMesh.RecalculateTangents();
            }
        }

        /// <summary>The see-through glass colour marker for <see cref="Kit.Piece"/> (alpha below 1 = clear glass).</summary>
        public static readonly Color Clear = new Color(0f, 0f, 0f, 0f);
        static Material clearGlass;

        /// <summary>
        /// Clear glass: URP Lit, transparent and premultiplied, so the sky's reflection stays at full strength while the
        /// room behind shows through (the opaque dark glass of the first shops read as flat black voids: lead review).
        /// </summary>
        public static Material ClearGlass()
        {
            if (clearGlass) return clearGlass;
            var sh = Shader.Find("Universal Render Pipeline/Lit");
            var m = new Material(sh) { name = "Kit_ClearGlass", enableInstancing = true };
            m.SetColor("_BaseColor", new Color(0.08f, 0.1f, 0.11f, 0.32f));
            m.SetFloat("_Smoothness", 0.93f);
            m.SetFloat("_Metallic", 0f);
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 1f);
            m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.One);
            m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
            m.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.EnableKeyword("_ALPHAPREMULTIPLY_ON");
            m.SetOverrideTag("RenderType", "Transparent");
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            m.SetShaderPassEnabled("ShadowCaster", false);
            m.SetShaderPassEnabled("DepthOnly", false);
            clearGlass = m;
            return m;
        }

        static readonly Dictionary<Vector3, Mesh> plainBoxes = new Dictionary<Vector3, Mesh>();

        /// <summary>A plain 12-triangle box centred on the origin (cached by size; meshes are merged, so they are never saved).</summary>
        public static Mesh PlainBox(Vector3 s)
        {
            var key = new Vector3(Mathf.Round(s.x * 1000f), Mathf.Round(s.y * 1000f), Mathf.Round(s.z * 1000f));
            if (plainBoxes.TryGetValue(key, out var m) && m) return m;
            var h = s * 0.5f;
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var tr = new List<int>();
            void Face(Vector3 nrm, Vector3 u, Vector3 w)
            {
                // four corners c + (+-u) + (+-w) with Cross(u, w) == nrm, wound so the face looks along nrm
                var c = Vector3.Scale(nrm, h);
                var uu = Vector3.Scale(u, h); var ww = Vector3.Scale(w, h);
                int b = v.Count;
                v.Add(c - uu - ww); v.Add(c + uu - ww); v.Add(c + uu + ww); v.Add(c - uu + ww);
                for (int i = 0; i < 4; i++) n.Add(nrm);
                uv.Add(new Vector2(0, 0)); uv.Add(new Vector2(1, 0)); uv.Add(new Vector2(1, 1)); uv.Add(new Vector2(0, 1));
                tr.Add(b); tr.Add(b + 1); tr.Add(b + 2); tr.Add(b); tr.Add(b + 2); tr.Add(b + 3);   // Cross(p1 - p0, p2 - p0) = nrm: Unity's front side (as MeshFactory.RoundedBox)
            }
            Face(Vector3.right, Vector3.up, Vector3.forward); Face(Vector3.left, Vector3.forward, Vector3.up);
            Face(Vector3.up, Vector3.forward, Vector3.right); Face(Vector3.down, Vector3.right, Vector3.forward);
            Face(Vector3.forward, Vector3.right, Vector3.up); Face(Vector3.back, Vector3.up, Vector3.right);
            m = new Mesh { name = "PlainBox" };
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(tr, 0); m.RecalculateBounds();
            plainBoxes[key] = m;
            return m;
        }

        // ================================================================================== walls
        /// <summary>
        /// A wall in frame f: outer face on the frame's z = 0 plane, thickness t behind it (-z), from x0 to x1 and y0 to y1,
        /// with rectangular openings. The piers, the sill walls and the walls over each opening are separate boxes, so every
        /// opening has real reveals the wall's thickness deep.
        /// </summary>
        public static void Wall(Kit k, int lv, Frame f, float x0, float x1, float y0, float y1, float t, string tag, Color col, List<Hole> holes, bool solid, string name = "Wall")
        {
            holes = holes ?? new List<Hole>();
            void Piece(float a0, float a1, float b0, float b1)
            {
                if (a1 - a0 < 0.01f || b1 - b0 < 0.01f) return;
                // self-check: no piece of wall may cover an opening (it happened: every window of the first street)
                foreach (var h in holes)
                {
                    float ox = Mathf.Min(a1, h.x + h.w * 0.5f) - Mathf.Max(a0, h.x - h.w * 0.5f);
                    float oy = Mathf.Min(b1, h.Top) - Mathf.Max(b0, h.sill);
                    if (ox > 0.02f && oy > 0.02f) Debug.LogError($"[Kit] {k.root.name}: a {name} piece covers an opening at x {h.x:0.00}, sill {h.sill:0.00}");
                }
                k.Box(lv, name, tag, f.P((a0 + a1) * 0.5f, (b0 + b1) * 0.5f, -t * 0.5f), new Vector3(a1 - a0, b1 - b0, t), col, f.q, solid, 0f, 0f);
            }
            // openings that overlap across x share a column (a door with a window over it): the first version cut each
            // opening as a full-height column of its own, so a stacked window walled its door up again (and the door's
            // column walled the window up): every window of the first kit street was solid wall
            var cols = new List<(float a, float b, List<Hole> hs)>();
            foreach (var h in holes)
            {
                float a = Mathf.Max(x0, h.x - h.w * 0.5f), b = Mathf.Min(x1, h.x + h.w * 0.5f);
                if (b - a < 0.01f) continue;
                var merged = (a, b, hs: new List<Hole> { h });
                for (int i = cols.Count - 1; i >= 0; i--)
                    if (cols[i].a < merged.b - 0.001f && cols[i].b > merged.a + 0.001f)
                    {
                        merged = (Mathf.Min(merged.a, cols[i].a), Mathf.Max(merged.b, cols[i].b), merged.hs);
                        merged.hs.AddRange(cols[i].hs);
                        cols.RemoveAt(i);
                    }
                cols.Add(merged);
            }
            cols.Sort((p, q) => p.a.CompareTo(q.a));
            float cur = x0;
            foreach (var (a, b, hs) in cols)
            {
                Piece(cur, a, y0, y1);
                // openings whose heights overlap sit side by side in one band (two upper windows over one wide shop
                // window): the band is filled between and round them. Cut one by one, the sliver beside the first
                // window walled up the second (Jobcentre and housing office upper floors, found by the self-check)
                hs.Sort((p, q) => p.sill.CompareTo(q.sill));
                var bands = new List<(float s, float top, List<Hole> hs)>();
                foreach (var h in hs)
                {
                    float s = Mathf.Clamp(h.sill, y0, y1), top = Mathf.Clamp(h.Top, y0, y1);
                    int last = bands.Count - 1;
                    if (last >= 0 && s < bands[last].top - 0.001f)
                    {
                        bands[last].hs.Add(h);
                        bands[last] = (bands[last].s, Mathf.Max(bands[last].top, top), bands[last].hs);
                    }
                    else bands.Add((s, top, new List<Hole> { h }));
                }
                float y = y0;
                foreach (var (bs, bt, bh) in bands)
                {
                    Piece(a, b, y, bs);                // the wall under this band (and between stacked bands)
                    bh.Sort((p, q) => p.x.CompareTo(q.x));
                    float xc = a;
                    foreach (var h in bh)
                    {
                        float ha = Mathf.Max(xc, h.x - h.w * 0.5f), hb = Mathf.Min(b, h.x + h.w * 0.5f);
                        float s = Mathf.Clamp(h.sill, y0, y1), top = Mathf.Clamp(h.Top, y0, y1);
                        Piece(xc, ha, bs, bt);         // between openings
                        Piece(ha, hb, bs, s);          // under a shorter opening in the band
                        Piece(ha, hb, top, bt);        // over it
                        xc = Mathf.Max(xc, hb);
                    }
                    Piece(xc, b, bs, bt);
                    y = Mathf.Max(y, bt);
                }
                Piece(a, b, y, y1);
                cur = b;
            }
            Piece(cur, x1, y0, y1);
        }

        // ================================================================================== windows
        static readonly (string key, float w, float h)[] WindowBases = { ("G", 0.95f, 1.55f), ("F", 0.95f, 1.35f), ("S", 0.75f, 1.05f), ("W", 1.25f, 1.5f), ("N", 0.55f, 1.5f) };

        public static string NearestBase(float w, float h)
        {
            string best = "G"; float bd = float.MaxValue;
            foreach (var (key, bw, bh) in WindowBases)
            {
                float d = Mathf.Abs(Mathf.Log(w / bw)) + Mathf.Abs(Mathf.Log(h / bh));
                if (d < bd) { bd = d; best = key; }
            }
            return best;
        }

        public static Vector3 BaseScale(string key, float w, float h)
        {
            foreach (var (k, bw, bh) in WindowBases) if (k == key) return new Vector3(w / bw, h / bh, 1f);
            return Vector3.one;
        }

        public enum WinStyle { Sash22, Sash11, Sash66, Upvc, Broken, Boarded, Empty }

        /// <summary>
        /// Fills an opening with a window: the unit set back <paramref name="recess"/> from the wall face, a stone sill
        /// projecting in front, a lintel or a painted surround, and a dark backing at the wall's inner face so a broken
        /// pane shows darkness. Boarded windows get boards over the face.
        /// </summary>
        public static void WindowIn(Kit k, Frame f, Hole h, WinStyle style, float wallT, float recess = 0.16f, bool sill = true, string head = "lintel", bool backing = true, Color? glass = null, Color? paint = null)
        {
            string b = NearestBase(h.w, h.h);
            var sc = BaseScale(b, h.w, h.h);
            var pos = f.P(h.x, h.sill, -recess);
            // broken panes keep a few glossy remnants: lighter than a dark pane, so they read as glass and not as black wedges
            Color g = glass ?? (style == WinStyle.Broken ? new Color(0.24f, 0.26f, 0.27f) : GlassTone(k));
            string near = style == WinStyle.Upvc ? "WinUpvc_" : style == WinStyle.Sash11 ? "WinSash11_" : style == WinStyle.Sash66 ? "WinSash66_" : style == WinStyle.Broken ? "WinBroken_" : "WinSash22_";
            string far = style == WinStyle.Upvc ? "WinUpvc_" : style == WinStyle.Sash11 ? "WinSash11_" : "WinSash22_";
            if (style != WinStyle.Empty)
            {
                k.Piece(L0, near + b, pos, f.q, sc, paint, g);
                k.Piece(L1, far + b + "_lod1", pos, f.q, sc, paint, g);
            }
            if (style == WinStyle.Boarded)
            {
                var bp = f.P(h.x, h.sill, 0f);
                k.Piece(L0 | L1, $"Boards{k.rng.Next(2)}_{b}", bp, f.q, sc);
            }
            if (backing)
                k.Box(L0 | L1, "Void", "none", f.P(h.x, h.sill + h.h * 0.5f, -wallT + 0.03f), new Vector3(h.w + 0.02f, h.h + 0.02f, 0.02f), new Color(0.02f, 0.02f, 0.02f), f.q);
            // far: a dark recessed panel
            k.Box(L2, "Glass", "none", f.P(h.x, h.sill + h.h * 0.5f, -0.06f), new Vector3(h.w, h.h, 0.04f), new Color(0.04f, 0.045f, 0.05f), f.q, false, 0f, 0f);
            if (sill)
            {
                float sw = h.w + 0.18f;
                // its top stands 12 mm above the cut in the wall, so the two faces never fight
                k.Box(Near, "Sill", k.pal.dressTag, f.P(h.x, h.sill - 0.033f, -recess * 0.5f + 0.025f), new Vector3(sw, 0.09f, recess + 0.05f), k.pal.dress, f.q, false, 0f, 0.014f);
                k.Box(L2, "Sill", k.pal.dressTag, f.P(h.x, h.sill - 0.04f, 0.03f), new Vector3(sw, 0.08f, 0.06f), k.pal.dress, f.q, false, 0f, 0.004f);
            }
            Head(k, f, h, head);
        }

        /// <summary>What goes over an opening: a stone lintel, a brick soldier arch, a painted render surround, or nothing.</summary>
        public static void Head(Kit k, Frame f, Hole h, string head)
        {
            switch (head)
            {
                case "lintel":
                    // 8 mm lower than the head of the opening, so its underside reads in the reveal without fighting it
                    k.Box(Near, "Lintel", k.pal.dressTag, f.P(h.x, h.Top + 0.092f, -0.06f), new Vector3(h.w + 0.26f, 0.2f, 0.14f), k.pal.dress, f.q, false, 0f, 0.012f);
                    break;
                case "brick":
                    // a shallow segmental arch of headers, read as a soldier course with a keystone-like centre brick
                    k.Box(Near, "BrickArch", "brick", f.P(h.x, h.Top + 0.112f, -0.06f), new Vector3(h.w + 0.2f, 0.24f, 0.135f), new Color(0.5f, 0.27f, 0.2f), f.q, false, 0f, 0.008f);
                    foreach (float s in new[] { -1f, 1f })
                        for (int i = 0; i < Mathf.FloorToInt(h.h / 0.3f); i++)
                            k.Box(L0, "BrickJamb", "brick", f.P(h.x + s * (h.w * 0.5f + (i % 2 == 0 ? 0.11f : 0.06f)), h.sill + 0.15f + i * 0.3f, -0.06f),
                                new Vector3(i % 2 == 0 ? 0.22f : 0.12f, 0.29f, 0.13f), new Color(0.5f, 0.27f, 0.2f), f.q, false, 0f, 0.006f);
                    break;
                case "surround":
                    // a painted band round the opening, standing 15 mm proud of the render (rendered terraces)
                    foreach (float s in new[] { -1f, 1f })
                        k.Box(Near, "Surround", "plaster", f.P(h.x + s * (h.w * 0.5f + 0.06f), h.sill + h.h * 0.5f + 0.04f, 0.008f), new Vector3(0.12f, h.h + 0.08f, 0.03f), k.pal.dress, f.q, false, 0f, 0.006f);
                    k.Box(Near, "Surround", "plaster", f.P(h.x, h.Top + 0.1f, 0.008f), new Vector3(h.w + 0.24f, 0.16f, 0.03f), k.pal.dress, f.q, false, 0f, 0.006f);
                    break;
            }
        }

        // what is behind the (opaque, glossy) glass: dark rooms, net curtains, drawn curtains, blinds. The first street was
        // all near-black and read as holes
        static readonly Color[] GlassTones =
        {
            new Color(0.06f, 0.065f, 0.07f), new Color(0.08f, 0.085f, 0.09f), new Color(0.05f, 0.055f, 0.06f),
            new Color(0.34f, 0.34f, 0.32f),   // net curtains
            new Color(0.4f, 0.39f, 0.36f),
            new Color(0.3f, 0.3f, 0.29f),
            new Color(0.2f, 0.08f, 0.07f),    // red curtains drawn
            new Color(0.1f, 0.12f, 0.18f),    // blue curtains
            new Color(0.26f, 0.22f, 0.14f),   // a blind
            new Color(0.17f, 0.2f, 0.14f),    // green curtains
        };

        public static Color GlassTone(Kit k) => GlassTones[k.rng.Next(GlassTones.Length)];

        // ================================================================================== doors
        /// <summary>A front door in an opening: lining and fanlight, the leaf set back in the reveal (closed), standing open
        /// against the hall wall or gone (open), a lintel over it and a stone step.</summary>
        /// <returns>True when an open doorway still has its leaf (hanging open), so the caller adds no kicked-in door.</returns>
        public static bool FrontDoor(Kit k, Frame f, Hole h, float wallT, bool open, string leaf, Color doorCol, string head = "lintel", bool step = true)
        {
            bool hung = false;
            bool wide = h.w > 1.2f;
            string frame = wide ? "DoorFrame135" : "DoorFrame100";
            float fs = h.w / (wide ? 1.35f : 1.0f);
            var fpos = f.P(h.x, 0f, -0.06f);
            k.Piece(L0, frame, fpos, f.q, new Vector3(fs, h.h / 2.525f, 1f), null);
            k.Piece(L1, frame + "_lod1", fpos, f.q, new Vector3(fs, h.h / 2.525f, 1f), null);
            if (!open)
            {
                var lp = f.P(h.x, 0f, -0.13f);
                k.Piece(L0, leaf, lp, f.q, Vector3.one, doorCol);
                k.Piece(L1, leaf + "_lod1", lp, f.q, Vector3.one, doorCol);
                k.Box(L0 | L1, "Void", "none", f.P(h.x, h.h * 0.5f, -wallT + 0.03f), new Vector3(h.w, h.h, 0.02f), new Color(0.02f, 0.02f, 0.02f), f.q);
            }
            else if (k.Chance(0.5f))
            {
                // hanging open against the hall wall
                var hinge = f.P(h.x - h.w * 0.5f + 0.06f, 0f, -wallT - 0.02f);
                var rot = f.q * Quaternion.Euler(0, -96f, 0);
                k.Piece(L0, leaf, hinge + rot * new Vector3(-0.43f, 0, 0), rot, Vector3.one, doorCol);
                hung = true;
            }
            k.Box(L2, "Door", "paint", f.P(h.x, 1.05f, -0.12f), new Vector3(h.w - 0.1f, 2.1f, 0.05f), doorCol, f.q, false, 0f, 0.002f);
            Head(k, f, h, head);
            if (step)
            {
                k.Box(L0 | L1, "Step", k.pal.dressTag, f.P(h.x, -0.06f, 0.16f), new Vector3(h.w + 0.3f, 0.2f, 0.36f), k.pal.dress, f.q, false, 0f, 0.02f);
                k.Collider("StepCollider", f.P(h.x, -0.06f, 0.16f), new Vector3(h.w + 0.3f, 0.2f, 0.36f), f.q);
            }
            return hung;
        }

        // ================================================================================== roof
        /// <summary>
        /// A dual-pitched slate roof over x0..x1, front eaves line at zf, back eaves line at zb, both at height eaveY,
        /// pitch in degrees. The slabs rest on the wall tops and overhang by <paramref name="overhang"/>; the gable
        /// triangles at both ends are filled with the wall surface. Returns the ridge height.
        /// </summary>
        public static float GableRoof(Kit k, float x0, float x1, float zf, float zb, float eaveY, float pitch, float overhang, string gableTag, Color gableCol, bool ridgeTiles = true, float verge = 0f)
        {
            float span = zf - zb, half = span * 0.5f, zr = (zf + zb) * 0.5f;
            float tan = Mathf.Tan(pitch * Mathf.Deg2Rad), rise = half * tan;
            float ridgeY = eaveY + rise;
            float slope = half / Mathf.Cos(pitch * Mathf.Deg2Rad);
            float thick = 0.11f, len = x1 - x0 + verge * 2f;
            foreach (float s in new[] { 1f, -1f })
            {
                // down-slope direction from the ridge towards the eaves on this side
                var down = new Vector3(0, -Mathf.Sin(pitch * Mathf.Deg2Rad), s * Mathf.Cos(pitch * Mathf.Deg2Rad));
                var nrm = new Vector3(0, Mathf.Cos(pitch * Mathf.Deg2Rad), s * Mathf.Sin(pitch * Mathf.Deg2Rad));
                float l = slope + overhang + 0.02f;
                var c = new Vector3((x0 + x1) * 0.5f, ridgeY, zr) + down * (l * 0.5f - 0.02f) + nrm * (thick * 0.5f);
                var rot = Quaternion.Euler(s * pitch, 0, 0);
                k.Box(Near, "Roof", "slate", c, new Vector3(len, thick, l), k.pal.slate, rot, false, 0f, 0.01f);
                k.Box(L2, "Roof", "slate", c, new Vector3(len, thick, l), k.pal.slate, rot, false, 0f, 0.002f);
            }
            // gable fills (hidden between neighbours in a terrace, seen at the ends of a row)
            foreach (float gx in new[] { x0, x1 })
            {
                var go = ModelBuilder.Prism(k.l0, "Gable#" + gableTag, new Vector3(gx - Mathf.Sign(gx - (x0 + x1) * 0.5f) * 0.15f, eaveY - 0.01f, zr), span, rise + 0.02f, 0.3f, gableCol, new Vector3(0, 90, 0));
                go.transform.SetParent(k.l0, true);
                var g1 = Object.Instantiate(go, k.l1); g1.name = go.name;
                var g2 = Object.Instantiate(go, k.l2); g2.name = go.name;
            }
            if (ridgeTiles)
            {
                int n = Mathf.Max(1, Mathf.RoundToInt(len / 0.45f));
                float tl = len / n;
                for (int i = 0; i < n; i++)
                    k.Piece(L0, "RidgeTile", new Vector3(x0 - verge + tl * (i + 0.5f), ridgeY + thick / Mathf.Cos(pitch * Mathf.Deg2Rad) - 0.03f, zr), Quaternion.identity, new Vector3(tl / 0.45f, 1f, 1f));
                k.Box(L1, "Ridge", "plaster", new Vector3((x0 + x1) * 0.5f, ridgeY + thick + 0.02f, zr), new Vector3(len, 0.12f, 0.24f), k.pal.ridge, false, 0f, 0.03f);
            }
            return ridgeY;
        }

        /// <summary>A lean-to roof against a wall: high edge at zHigh (height yHigh), falling to the eaves at zLow.</summary>
        public static void LeanTo(Kit k, float x0, float x1, float zHigh, float yHigh, float zLow, float yLow, float overhang)
        {
            float dz = zLow - zHigh, dy = yLow - yHigh;
            float run = Mathf.Sqrt(dz * dz + dy * dy) + overhang;
            float ang = Mathf.Atan2(-dy, Mathf.Abs(dz)) * Mathf.Rad2Deg;
            float s = Mathf.Sign(dz);
            var dir = new Vector3(0, dy, dz).normalized;
            var nrm = new Vector3(0, Mathf.Abs(dz), -dy * s).normalized;
            var c = new Vector3((x0 + x1) * 0.5f, yHigh, zHigh) + dir * (run * 0.5f) + nrm * 0.055f;
            var rot = Quaternion.Euler(s * ang, 0, 0);
            k.Box(All, "Roof", "slate", c, new Vector3(x1 - x0, 0.11f, run), k.pal.slate, rot, false, 0f, 0.01f);
            // lead flashing where it meets the wall
            k.Box(L0, "Flashing", "metal", new Vector3((x0 + x1) * 0.5f, yHigh + 0.12f, zHigh + s * 0.03f), new Vector3(x1 - x0, 0.2f, 0.035f), new Color(0.3f, 0.32f, 0.34f), false, 0f, 0.004f);
        }

        /// <summary>
        /// A chimney stack standing on the roof at (x, z) from baseY (inside the roof) to topY: oversailing brick courses,
        /// a cement flaunching and clay pots. Optional TV aerial clamped to it.
        /// </summary>
        public static void Chimney(Kit k, float x, float z, float baseY, float topY, float wx, float wz, int pots, bool aerial)
        {
            string tag = k.pal.stackTag; var col = k.pal.stack;
            float h = topY - baseY;
            k.Box(All, "Stack", tag, new Vector3(x, baseY + h * 0.5f, z), new Vector3(wx, h, wz), col, false, 0f, 0.015f);
            k.Box(Near, "Oversail", tag, new Vector3(x, topY - 0.28f, z), new Vector3(wx + 0.1f, 0.08f, wz + 0.1f), col * 0.95f, false, 0f, 0.008f);
            k.Box(Near, "Oversail", tag, new Vector3(x, topY - 0.16f, z), new Vector3(wx + 0.16f, 0.08f, wz + 0.16f), col * 0.95f, false, 0f, 0.008f);
            k.Box(Near, "Flaunching", "kerb", new Vector3(x, topY + 0.03f, z), new Vector3(wx - 0.02f, 0.07f, wz - 0.04f), new Color(0.55f, 0.54f, 0.5f), false, 0f, 0.02f);
            var kinds = new[] { "a", "b", "c" };
            string kind = kinds[k.rng.Next(3)];
            for (int i = 0; i < pots; i++)
            {
                float px = x - wx * 0.5f + wx * (i + 0.5f) / pots;
                if (pots > 1 && k.Chance(0.12f)) continue;          // a pot gone
                string kk = k.Chance(0.7f) ? kind : kinds[k.rng.Next(3)];
                var pp = new Vector3(px, topY + 0.06f, z);
                var rot = Quaternion.Euler(k.R(-2f, 2f), k.R(0, 360), k.R(-2f, 2f));
                k.Piece(L0, "Pot_" + kk, pp, rot, Vector3.one);
                k.Piece(L1, "Pot_" + kk + "_lod1", pp, rot, Vector3.one);
            }
            if (aerial)
                k.Piece(L0, "Aerial", new Vector3(x + wx * 0.5f + 0.03f, topY - 0.6f, z), Quaternion.Euler(0, k.R(60, 120), 0), Vector3.one);
        }

        // ================================================================================== free-form slabs
        /// <summary>
        /// A closed slab from a convex polygon (root-local points, any orientation): the polygon, a copy pushed back
        /// along its normal by thick, and the edges. Bay-window roofs, lean-to gable fills, hipped pieces.
        /// </summary>
        public static void Slab(Kit k, int lv, string name, string tag, Vector3[] poly, float thick, Color col, float spec = 0f)
            => Slab(k, lv, name, tag, poly, Vector3.down * thick, col, spec);

        /// <summary>The same with an explicit extrusion (root-local): the polygon is copied to poly + extrude. The first
        /// version pushed it back along the polygon's winding normal, which pointed out of the wall for every mirrored
        /// spandrel and pediment piece.</summary>
        public static void Slab(Kit k, int lv, string name, string tag, Vector3[] poly, Vector3 extrude, Color col, float spec = 0f)
        {
            var verts = new List<Vector3>(); var tris = new List<int>();
            int m = poly.Length;
            var back = new Vector3[m];
            for (int i = 0; i < m; i++) back[i] = poly[i] + extrude;
            var centre = Vector3.zero;
            foreach (var p in poly) centre += p;
            centre = centre / m + extrude * 0.5f;
            // each face is turned so its winding faces away from the slab's centre (no guessing about handedness)
            void Face(params Vector3[] p)
            {
                var fc = Vector3.zero; foreach (var q in p) fc += q; fc /= p.Length;
                var fn = Vector3.Cross(p[1] - p[0], p[2] - p[0]);
                if (Vector3.Dot(fn, fc - centre) < 0f) System.Array.Reverse(p);
                int s = verts.Count;
                verts.AddRange(p);
                for (int i = 1; i < p.Length - 1; i++) { tris.Add(s); tris.Add(s + i); tris.Add(s + i + 1); }
            }
            Face((Vector3[])poly.Clone());
            Face(back);
            for (int i = 0; i < m; i++)
            {
                int j = (i + 1) % m;
                Face(poly[i], poly[j], back[j], back[i]);
            }
            var mesh = new Mesh { name = name };
            mesh.SetVertices(verts); mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            foreach (var t in new[] { (L0, k.l0), (L1, k.l1), (L2, k.l2) })
                if ((lv & t.Item1) != 0)
                    ModelBuilder.Part(t.Item2, name + "#" + tag, mesh, MaterialLibrary.Toon(col, 1f, spec), Vector3.zero, Vector3.zero, Vector3.one);
        }

        // ================================================================================== rainwater
        /// <summary>
        /// Gutter along a wall in frame f from x0 to x1 hanging under the eaves (top at topY), on brackets, and a downpipe at
        /// pipeX down to the ground (with brackets and a shoe). pipeX outside x0..x1 = no pipe.
        /// </summary>
        public static void Rainwater(Kit k, Frame f, float x0, float x1, float topY, float pipeX, float groundY = 0.05f, bool hopper = false, bool brackets = true)
        {
            float len = x1 - x0;
            // the gutter piece runs 1 m along its own +x (Blender's), which the import mirrors: measure where it lands
            var gb = KitMeshes.BoundsOf("Gutter");
            bool runsNeg = gb.center.x < 0f;
            float startX = runsNeg ? x1 : x0;
            var gp = f.P(startX, topY, 0.035f);
            var sc = new Vector3(len, 1f, 1f);
            k.Piece(L0, "Gutter", gp, f.q, sc);
            k.Piece(L1, "Gutter_lod1", gp, f.q, sc);
            int nb = Mathf.Max(2, Mathf.RoundToInt(len / 1.1f) + 1);
            if (brackets)
                for (int i = 0; i < nb; i++)
                    k.Piece(L0, "GutterBracket", f.P(x0 + 0.1f + (len - 0.2f) * i / (nb - 1), topY, 0.035f), f.q, Vector3.one);
            if (pipeX < x0 || pipeX > x1) return;
            float pipeZ = 0.075f;
            float top = topY - 0.1f;
            float bottom = groundY + 0.22f;
            if (hopper)
            {
                k.Piece(L0, "Hopper", f.P(pipeX, top - 0.25f, 0f), f.q, Vector3.one);
                top -= 0.25f;
            }
            k.Piece(L0, "Downpipe", f.P(pipeX, bottom, pipeZ), f.q, new Vector3(1, top - bottom, 1));
            k.Piece(L1, "Downpipe_lod1", f.P(pipeX, bottom, pipeZ), f.q, new Vector3(1, top - bottom, 1));
            for (float y = bottom + 0.4f; y < top - 0.2f; y += 1.8f)
                k.Piece(L0, "PipeBracket", f.P(pipeX, y, pipeZ), f.q, Vector3.one);
            k.Piece(L0, "PipeShoe", f.P(pipeX, bottom, pipeZ), f.q, Vector3.one);
        }
    }
}
