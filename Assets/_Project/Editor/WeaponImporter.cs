using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ZS.EditorTools
{
    /// <summary>
    /// Turns the downloaded CC0 weapon models (glTF via glTFast) into WeaponModel prefabs that follow the
    /// procedural convention: origin = right-hand grip, +Z = barrel, +Y = up (melee: +Y = along the handle).
    /// Every model is flattened into vertex-coloured meshes on the project's toon material (palette textures are
    /// sampled into the vertex colours), split into moving parts (magazine, slide, pump) and given anchors.
    /// Placement is written in normalized coordinates of the model's bounds so it can be tuned from the
    /// probe renders (Logs/Shots/weapons): x 0 = left .. 1 = right, y 0 = bottom .. 1 = top, z 0 = back .. 1 = front.
    /// </summary>
    public static class WeaponImporter
    {
        const string SourceRoot = "SourceAssets/Models";
        const string ArtDir = "Assets/_Project/Art/Weapons";
        static string ShotDir => Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs/Shots/weapons"));

        public struct Part
        {
            public string role;   // "Mag", "Slide", "Pump"
            public string match;  // "node:<renderer name>", "bone:<bone name>" or null for the box
            public Vector3 min, max; // normalized box (used when match is null, or to restrict a match)
            public Part(string role, string match) { this.role = role; this.match = match; min = Vector3.zero; max = Vector3.one; }
            public Part(string role, Vector3 min, Vector3 max) { this.role = role; match = null; this.min = min; this.max = max; }
        }

        public class Spec
        {
            public WeaponModelKind kind;
            public string file;
            public bool melee;
            public Vector3 euler;           // extra rotation after the automatic axis sort (flips)
            public float length;            // metres along +Z (guns) / +Y (melee)
            public float widthScale = 1f;   // stylised models are sometimes too thin for first person
            public Vector3 grip;            // normalized point that becomes the origin
            public Vector3? muzzle, sight, leftHand, sightMount, head;
            public Part[] parts = new Part[0];
            public float spec = 0.3f;
            public Vector3? hipOffset, hipEuler;
            public float? adsDistance;
            public Color tint = Color.white;
            /// <summary>Lifts near-black colours so the toon shading still shows form (0..1, in gamma space).</summary>
            public float lift = 0.12f;
            /// <summary>Repaints the triangles inside normalized boxes (e.g. a stainless slide).</summary>
            public Recolor[] recolor = new Recolor[0];
            /// <summary>Keep the model's own textured materials (glTFast's PBR shader) instead of flattening it into
            /// vertex colours: the realistic Sketchfab models. Melee only: oriented and gripped from the mesh itself.</summary>
            public bool pbr;
        }

        public struct Recolor
        {
            public Vector3 min, max; public Color color; public float maxLuma;
            public Recolor(Vector3 min, Vector3 max, Color color, float maxLuma = 1f) { this.min = min; this.max = max; this.color = color; this.maxLuma = maxLuma; }
        }

        // ------------------------------------------------------------------ the weapon table
        public static readonly Spec[] Specs =
        {
            // AK: Pichuliru's rigged "Rifle Assault (East)"; the magazine and bolt are bones, so they come off cleanly
            new Spec { kind = WeaponModelKind.AK47, file = "PichuliruAK/rifle_assault_east.glb", euler = new Vector3(0, 180, 0), length = 0.9f,
                grip = new Vector3(0.5f, 0.55f, 0.34f), muzzle = new Vector3(0.5f, 0.755f, 1f), sight = new Vector3(0.5f, 1f, 0.36f),
                sightMount = new Vector3(0.5f, 0.95f, 0.45f), leftHand = new Vector3(0.5f, 0.6f, 0.72f), spec = 0.35f,
                parts = new[] { new Part("Mag", "bone:Magazine"), new Part("Slide", "bone:Bolt") } },
            // Deagle: Rafael's model has the slide ("top") as its own piece
            new Spec { kind = WeaponModelKind.Deagle, file = "RafaelDeagle/deagle.glb", euler = new Vector3(0, 180, 0), length = 0.27f,
                grip = new Vector3(0.5f, 0.47f, 0.23f), muzzle = new Vector3(0.5f, 0.8f, 1f), sight = new Vector3(0.5f, 0.97f, 0.3f),
                sightMount = new Vector3(0.5f, 0.95f, 0.5f), leftHand = new Vector3(0f, 0.4f, 0.25f), spec = 0.55f, lift = 0.2f,
                parts = new[] { new Part("Slide", "node:top"), new Part("Mag", Vector3.zero, new Vector3(1f, 0.09f, 0.42f)) } },
            new Spec { kind = WeaponModelKind.Glock, file = "CreativeTrioWeapons/weapons/Glock.glb", euler = new Vector3(0, 180, 0), length = 0.19f, widthScale = 1.25f,
                grip = new Vector3(0.5f, 0.56f, 0.24f), muzzle = new Vector3(0.5f, 0.84f, 1f), sight = new Vector3(0.5f, 1f, 0.12f),
                sightMount = new Vector3(0.5f, 0.97f, 0.45f), leftHand = new Vector3(0f, 0.45f, 0.26f), spec = 0.3f,
                parts = new[] { new Part("Slide", new Vector3(0f, 0.79f, 0f), new Vector3(1f, 1.01f, 1.01f)), new Part("Mag", Vector3.zero, new Vector3(1f, 0.1f, 0.45f)) } },
            // .357 revolver: CreativeTrio's revolver; the cylinder swings out to reload and turns one chamber per shot
            new Spec { kind = WeaponModelKind.Revolver, file = "CreativeTrioWeapons/weapons/Revolver.glb", euler = new Vector3(0, 180, 0), length = 0.28f, widthScale = 1.15f,
                grip = new Vector3(0.5f, 0.45f, 0.12f), muzzle = new Vector3(0.5f, 0.85f, 1f), sight = new Vector3(0.5f, 1f, 0.3f),
                sightMount = new Vector3(0.5f, 0.97f, 0.42f), leftHand = new Vector3(0f, 0.4f, 0.14f), spec = 0.55f,
                parts = new[] { new Part("Cylinder", new Vector3(0f, 0.66f, 0.29f), new Vector3(1f, 0.92f, 0.45f)) { match = "piece" } } },
            new Spec { kind = WeaponModelKind.Uzi, file = "CreativeTrioWeapons/weapons/Submachine Gun.glb", euler = new Vector3(0, 180, 0), length = 0.48f,
                grip = new Vector3(0.5f, 0.52f, 0.395f), muzzle = new Vector3(0.5f, 0.8f, 1f), sight = new Vector3(0.5f, 1f, 0.33f),
                sightMount = new Vector3(0.5f, 0.95f, 0.45f), leftHand = new Vector3(0.5f, 0.66f, 0.82f), spec = 0.3f,
                adsDistance = 0.14f, // the folding stock sits right behind the eye
                parts = new[] { new Part("Mag", new Vector3(0f, 0f, 0.53f), new Vector3(1f, 0.6f, 0.77f)) } },
            new Spec { kind = WeaponModelKind.PumpShotgun, file = "CreativeTrioWeapons/weapons/Shotgun.glb", euler = new Vector3(0, 180, 0), length = 1f,
                grip = new Vector3(0.5f, 0.52f, 0.28f), muzzle = new Vector3(0.5f, 0.82f, 1f), sight = new Vector3(0.5f, 1.06f, 0.32f),
                sightMount = new Vector3(0.5f, 0.97f, 0.4f), leftHand = new Vector3(0.5f, 0.5f, 0.7f), spec = 0.25f,
                parts = new[] { new Part("Pump", new Vector3(0f, 0.45f, 0.59f), new Vector3(1f, 0.86f, 0.81f)) } },
            // Rework 2, melee stream (WPN008; eighth playtest: "the machete looks like a flat beige stick"): the bat,
            // crowbar, machete and torch are textured CC0 models from Poly Haven (SourceAssets/Rework2/melee, packed to
            // GLB by Tools/Blender/melee_gltf2glb.py; Credits/melee.md), through the textured path the wrench uses.
            // The bat's nails mod no longer shows on the model (the CreativeTrio bat carried the nails).
            // rework 3: held in both hands, the grip point (the right hand's middle) 15.5 cm up from the knob so the
            // left hand, a hand's width under it, rests on the knob instead of hanging off the end
            new Spec { kind = WeaponModelKind.BaseballBat, file = "SourceAssets/Rework2/melee/baseball_bat/baseball_bat.glb", melee = true, pbr = true, length = 0.86f,
                grip = new Vector3(0.5f, 0.18f, 0.5f) },
            // the wrench: holgcool's 18-inch pipe wrench (Sketchfab, CC BY), textured; the stylised CreativeTrio wrench read
            // as a flat grey toy next to the real guns (sixth playtest)
            // held on the taped part of the handle (17-48% from its end in the photos)
            new Spec { kind = WeaponModelKind.Wrench, file = "SourceAssets/Sketchfab/holgcool_PipeWrench.glb", melee = true, pbr = true, length = 0.45f,
                grip = new Vector3(0.5f, 0.25f, 0.5f) },
            new Spec { kind = WeaponModelKind.Crowbar, file = "SourceAssets/Rework2/melee/crowbar_01/crowbar_01.glb", melee = true, pbr = true, length = 0.6f,
                grip = new Vector3(0.5f, 0.16f, 0.5f) },
            // the head finder (the wider end goes up) picks the flared pommel over the narrow blade tip: turned back over
            new Spec { kind = WeaponModelKind.Machete, file = "SourceAssets/Rework2/melee/machete/machete.glb", melee = true, pbr = true, length = 0.62f,
                euler = new Vector3(0, 0, 180), grip = new Vector3(0.5f, 0.12f, 0.5f) },
            new Spec { kind = WeaponModelKind.Flashlight, file = "SourceAssets/Rework2/melee/small_plastic_torch/small_plastic_torch.glb", melee = true, pbr = true, length = 0.23f,
                grip = new Vector3(0.5f, 0.38f, 0.5f) },
        };

        /// <summary>Other models in the packs, shown in the probe for comparison.</summary>
        static readonly (string file, bool melee)[] Candidates =
        {
            ("QuaterniusZombieKit/kit/Smg.glb", false),
            ("QuaterniusZombieKit/kit/Shotgun.glb", false),
            ("QuaterniusZombieKit/kit/Rifle.glb", false),
            ("CreativeTrioWeapons/weapons/Rifle.glb", false),
            ("CreativeTrioWeapons/weapons/Rifle-yyW7pc4MG0.glb", false),
        };

        public static Spec SpecFor(WeaponModelKind k) => Specs.FirstOrDefault(s => s.kind == k);
        public static bool Available(Spec s) => s != null && File.Exists(SourcePath(s.file));

        // ------------------------------------------------------------------ import
        /// <summary>A file under SourceAssets/Models, or a path from the project root (SourceAssets/Sketchfab/...).</summary>
        static string SourcePath(string file) => file.StartsWith("SourceAssets/") ? file : Path.Combine(SourceRoot, file);

        static string AssetPathFor(string file)
        {
            string name = Path.GetFileNameWithoutExtension(file).Replace(' ', '_');
            string pack = file.StartsWith("SourceAssets/") ? Path.GetFileName(Path.GetDirectoryName(file)) : file.Split('/')[0];
            return $"{ArtDir}/{pack}_{name}.glb";
        }

        static GameObject ImportSource(string file)
        {
            string src = SourcePath(file);
            if (!File.Exists(src)) return null;
            PrototypeBuilder.EnsureFolder(ArtDir);
            string to = AssetPathFor(file);
            // copied again when the source is newer (melee stream: the melee GLBs were re-packed with lifted colour
            // maps and the old copies stayed in Assets)
            if (!File.Exists(to) || File.GetLastWriteTimeUtc(src) > File.GetLastWriteTimeUtc(to))
            { File.Copy(src, to, true); AssetDatabase.ImportAsset(to, ImportAssetOptions.ForceSynchronousImport); }
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(to);
            if (!go) Debug.LogWarning("[Weapons] glTFast did not import " + to);
            return go;
        }

        // ------------------------------------------------------------------ flattening
        /// <summary>All triangles of a model in one space, with linear vertex colours and a source tag per triangle.</summary>
        class Soup
        {
            public readonly List<Vector3> v = new List<Vector3>();
            public readonly List<Vector3> n = new List<Vector3>();
            public readonly List<Color> c = new List<Color>();
            public readonly List<int> tri = new List<int>();
            public readonly List<string> node = new List<string>(); // renderer name per triangle
            public readonly List<string> bone = new List<string>(); // dominant bone per triangle (skinned)

            public Bounds Bounds()
            {
                var b = new Bounds(v[0], Vector3.zero);
                foreach (var p in v) b.Encapsulate(p);
                return b;
            }

            public void Transform(Matrix4x4 m)
            {
                for (int i = 0; i < v.Count; i++) { v[i] = m.MultiplyPoint3x4(v[i]); n[i] = m.MultiplyVector(n[i]).normalized; }
            }

            /// <summary>
            /// Per triangle: true when it belongs to a small loose piece (not the biggest connected piece by surface area)
            /// whose centre sits above the given normalized height (nails driven into a bat, but not the grip tape).
            /// </summary>
            public bool[] MinorPieces(Bounds b, float minY)
            {
                var parent = Enumerable.Range(0, v.Count).ToArray();
                int Find(int a) { while (parent[a] != a) { parent[a] = parent[parent[a]]; a = parent[a]; } return a; }
                void Union(int a, int c) { a = Find(a); c = Find(c); if (a != c) parent[a] = c; }
                for (int t = 0; t < tri.Count; t += 3) { Union(tri[t], tri[t + 1]); Union(tri[t + 1], tri[t + 2]); }
                var byPos = new Dictionary<Vector3Int, int>();
                for (int i = 0; i < v.Count; i++)
                {
                    var key = Vector3Int.RoundToInt(v[i] * 10000f);
                    if (byPos.TryGetValue(key, out int o)) Union(i, o); else byPos[key] = i;
                }
                var area = new Dictionary<int, float>(); var centre = new Dictionary<int, Vector3>(); var cnt = new Dictionary<int, int>();
                for (int t = 0; t < tri.Count; t += 3)
                {
                    int r = Find(tri[t]);
                    Vector3 a = v[tri[t]], c1 = v[tri[t + 1]], c2 = v[tri[t + 2]];
                    area[r] = (area.TryGetValue(r, out var s) ? s : 0f) + Vector3.Cross(c1 - a, c2 - a).magnitude * 0.5f;
                    centre[r] = (centre.TryGetValue(r, out var cc) ? cc : Vector3.zero) + (a + c1 + c2) / 3f;
                    cnt[r] = (cnt.TryGetValue(r, out int n0) ? n0 : 0) + 1;
                }
                int biggest = area.OrderByDescending(kv => kv.Value).First().Key;
                var result = new bool[tri.Count / 3];
                for (int t = 0; t < result.Length; t++)
                {
                    int r = Find(tri[t * 3]);
                    if (r == biggest) continue;
                    var ctr = centre[r] / cnt[r];
                    result[t] = (ctr.y - b.min.y) / Mathf.Max(1e-6f, b.size.y) > minY;
                }
                return result;
            }

            /// <summary>Per triangle: the centre of the connected piece it belongs to (to lift out a whole part, e.g. a revolver cylinder).</summary>
            public Vector3[] PieceCentres()
            {
                var parent = Enumerable.Range(0, v.Count).ToArray();
                int Find(int a) { while (parent[a] != a) { parent[a] = parent[parent[a]]; a = parent[a]; } return a; }
                void Union(int a, int c) { a = Find(a); c = Find(c); if (a != c) parent[a] = c; }
                for (int t = 0; t < tri.Count; t += 3) { Union(tri[t], tri[t + 1]); Union(tri[t + 1], tri[t + 2]); }
                var byPos = new Dictionary<Vector3Int, int>();
                for (int i = 0; i < v.Count; i++)
                {
                    var key = Vector3Int.RoundToInt(v[i] * 10000f);
                    if (byPos.TryGetValue(key, out int o)) Union(i, o); else byPos[key] = i;
                }
                var sum = new Dictionary<int, Vector3>(); var cnt = new Dictionary<int, int>();
                for (int i = 0; i < v.Count; i++)
                {
                    int r = Find(i);
                    sum[r] = (sum.TryGetValue(r, out var q) ? q : Vector3.zero) + v[i];
                    cnt[r] = (cnt.TryGetValue(r, out int c) ? c : 0) + 1;
                }
                var result = new Vector3[tri.Count / 3];
                for (int t = 0; t < result.Length; t++) { int r = Find(tri[t * 3]); result[t] = sum[r] / cnt[r]; }
                return result;
            }

            /// <summary>Per triangle: how far the centre of its connected piece sits from the Y axis (finds nails sticking out of a bat).</summary>
            public float[] ComponentRadial()
            {
                var parent = Enumerable.Range(0, v.Count).ToArray();
                int Find(int a) { while (parent[a] != a) { parent[a] = parent[parent[a]]; a = parent[a]; } return a; }
                void Union(int a, int b) { a = Find(a); b = Find(b); if (a != b) parent[a] = b; }
                for (int t = 0; t < tri.Count; t += 3) { Union(tri[t], tri[t + 1]); Union(tri[t + 1], tri[t + 2]); }
                var byPos = new Dictionary<Vector3Int, int>();
                for (int i = 0; i < v.Count; i++)
                {
                    var key = Vector3Int.RoundToInt(v[i] * 10000f);
                    if (byPos.TryGetValue(key, out int o)) Union(i, o); else byPos[key] = i;
                }
                var sum = new Dictionary<int, Vector3>(); var cnt = new Dictionary<int, int>();
                for (int i = 0; i < v.Count; i++)
                {
                    int r = Find(i);
                    sum[r] = (sum.TryGetValue(r, out var s) ? s : Vector3.zero) + v[i];
                    cnt[r] = (cnt.TryGetValue(r, out int c) ? c : 0) + 1;
                }
                var radial = new float[tri.Count / 3];
                for (int t = 0; t < radial.Length; t++)
                {
                    int r = Find(tri[t * 3]);
                    var centre = sum[r] / cnt[r];
                    radial[t] = new Vector2(centre.x, centre.z).magnitude;
                }
                return radial;
            }
        }

        static readonly Dictionary<Texture, Texture2D> readable = new Dictionary<Texture, Texture2D>();

        internal static Texture2D Readable(Texture src)
        {
            if (readable.TryGetValue(src, out var t) && t) return t;
            var rt = RenderTexture.GetTemporary(src.width, src.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(src, rt);
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            t = new Texture2D(src.width, src.height, TextureFormat.RGBA32, false, false);
            t.ReadPixels(new Rect(0, 0, src.width, src.height), 0, 0);
            t.Apply();
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            readable[src] = t;
            return t;
        }

        internal static Color BaseColor(Material m)
        {
            if (!m) return Color.gray;
            foreach (var p in new[] { "baseColorFactor", "_BaseColor", "_Color" })
                if (m.HasProperty(p)) return m.GetColor(p);
            return Color.white;
        }

        internal static Texture BaseTexture(Material m)
        {
            if (!m) return null;
            foreach (var p in new[] { "baseColorTexture", "_BaseMap", "_MainTex" })
                if (m.HasProperty(p) && m.GetTexture(p)) return m.GetTexture(p);
            return null;
        }

        static Soup Flatten(GameObject inst)
        {
            var s = new Soup();
            var toRoot = inst.transform.worldToLocalMatrix;
            foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
            {
                Mesh mesh = null;
                if (r is MeshRenderer) mesh = r.GetComponent<MeshFilter>() ? r.GetComponent<MeshFilter>().sharedMesh : null;
                else if (r is SkinnedMeshRenderer smr)
                {
                    mesh = smr.sharedMesh; // rest pose: skinned result == mesh in renderer space
                    if (mesh)
                    {
                        // sanity check that the bones really sit in their bind pose
                        var baked = new Mesh();
                        smr.BakeMesh(baked, true);
                        Debug.Log($"[Weapons] {inst.name}/{r.name}: shared bounds {mesh.bounds.size}, baked bounds {baked.bounds.size}, bones {smr.bones.Length}");
                        Object.DestroyImmediate(baked);
                    }
                }
                if (!mesh) continue;
                var m = toRoot * r.transform.localToWorldMatrix;
                var verts = mesh.vertices;
                var norms = mesh.normals;
                var uvs = mesh.uv;
                string[] vertBone = null;
                if (r is SkinnedMeshRenderer sk && sk.bones != null && sk.bones.Length > 0)
                {
                    var bw = mesh.boneWeights;
                    if (bw.Length == verts.Length)
                    {
                        vertBone = new string[verts.Length];
                        for (int i = 0; i < bw.Length; i++)
                        {
                            int bi = bw[i].boneIndex0;
                            vertBone[i] = bi >= 0 && bi < sk.bones.Length && sk.bones[bi] ? sk.bones[bi].name : "";
                        }
                    }
                }
                var mats = r.sharedMaterials;
                for (int sub = 0; sub < mesh.subMeshCount; sub++)
                {
                    var mat = mats.Length > 0 ? mats[Mathf.Min(sub, mats.Length - 1)] : null;
                    Color factor = BaseColor(mat);
                    var tex = BaseTexture(mat);
                    var rtex = tex ? Readable(tex) : null;
                    var map = new Dictionary<int, int>();
                    var idx = mesh.GetTriangles(sub);
                    for (int i = 0; i < idx.Length; i++)
                    {
                        int o = idx[i];
                        if (!map.TryGetValue(o, out int ni))
                        {
                            ni = s.v.Count;
                            map[o] = ni;
                            s.v.Add(m.MultiplyPoint3x4(verts[o]));
                            s.n.Add(norms.Length == verts.Length ? m.MultiplyVector(norms[o]).normalized : Vector3.up);
                            Color c = factor;
                            if (rtex && uvs.Length == verts.Length)
                            {
                                var uv = uvs[o];
                                int px = Mathf.FloorToInt(Mathf.Repeat(uv.x, 1f) * rtex.width);
                                int py = Mathf.FloorToInt(Mathf.Repeat(uv.y, 1f) * rtex.height);
                                c *= rtex.GetPixel(Mathf.Clamp(px, 0, rtex.width - 1), Mathf.Clamp(py, 0, rtex.height - 1));
                            }
                            c = c.linear;
                            c.a = 1f;
                            s.c.Add(c);
                        }
                        s.tri.Add(ni);
                        if (i % 3 == 2)
                        {
                            s.node.Add(r.name);
                            string b = "";
                            if (vertBone != null)
                            {
                                // the bone most of the triangle's vertices follow
                                string b0 = vertBone[idx[i - 2]], b1 = vertBone[idx[i - 1]], b2 = vertBone[idx[i]];
                                b = b1 == b2 ? b1 : b0;
                            }
                            s.bone.Add(b);
                        }
                    }
                }
            }
            return s;
        }

        /// <summary>Rotation that sorts the model's axes: guns smallest→X, middle→Y, longest→Z; melee smallest→X, middle→Z, longest→Y.</summary>
        static Matrix4x4 AxisSort(Bounds b, bool melee)
        {
            var size = b.size;
            var order = new[] { 0, 1, 2 }.OrderBy(i => size[i]).ToArray(); // small, mid, large
            var target = new int[3];
            target[order[0]] = 0;
            target[order[1]] = melee ? 2 : 1;
            target[order[2]] = melee ? 1 : 2;
            var m = Matrix4x4.zero;
            for (int src = 0; src < 3; src++) m[target[src], src] = 1f;
            m[3, 3] = 1f;
            if (m.determinant < 0f) m[0, order[0]] = -1f; // keep it a rotation (never mirror the model)
            return m;
        }

        static Vector3 Denorm(Bounds b, Vector3 n) => b.min + Vector3.Scale(n, b.size);
        static Vector3 Norm(Bounds b, Vector3 p) => new Vector3(
            b.size.x > 1e-6f ? (p.x - b.min.x) / b.size.x : 0.5f,
            b.size.y > 1e-6f ? (p.y - b.min.y) / b.size.y : 0.5f,
            b.size.z > 1e-6f ? (p.z - b.min.z) / b.size.z : 0.5f);

        /// <summary>Loads, flattens and orients a model; returns the soup in metres with the grip at the origin, plus its bounds.</summary>
        static Soup Prepare(string file, bool melee, Vector3 euler, float length, Vector3 grip, out Bounds bounds)
        {
            bounds = default;
            var src = ImportSource(file);
            if (!src) return null;
            var inst = (GameObject)Object.Instantiate(src);
            var soup = Flatten(inst);
            Object.DestroyImmediate(inst);
            if (soup.v.Count == 0) return null;
            soup.Transform(Matrix4x4.Rotate(Quaternion.Euler(euler)) * AxisSort(soup.Bounds(), melee));
            var b = soup.Bounds();
            float len = melee ? b.size.y : b.size.z;
            float k = length > 0f && len > 1e-6f ? length / len : 1f;
            var origin = Denorm(b, grip);
            soup.Transform(Matrix4x4.Scale(Vector3.one * k) * Matrix4x4.Translate(-origin));
            bounds = soup.Bounds();
            return soup;
        }

        // ------------------------------------------------------------------ parts
        static bool InBox(Soup s, int t, Bounds b, Vector3 min, Vector3 max)
        {
            var c = (s.v[s.tri[t * 3]] + s.v[s.tri[t * 3 + 1]] + s.v[s.tri[t * 3 + 2]]) / 3f;
            var n = Norm(b, c);
            return n.x >= min.x && n.y >= min.y && n.z >= min.z && n.x <= max.x && n.y <= max.y && n.z <= max.z;
        }

        static bool InPart(Soup s, int t, Part p, Bounds b, float[] radial, bool[] minor, Vector3[] pieces)
        {
            if (p.match == "piece")
            {
                // whole connected pieces whose centre lies in the box
                if (pieces == null) return false;
                var n = Norm(b, pieces[t]);
                return n.x >= p.min.x && n.y >= p.min.y && n.z >= p.min.z && n.x <= p.max.x && n.y <= p.max.y && n.z <= p.max.z;
            }
            if (!InBox(s, t, b, p.min, p.max)) return false;
            if (string.IsNullOrEmpty(p.match)) return true;
            if (p.match.StartsWith("node:")) return s.node[t] == p.match.Substring(5);
            if (p.match.StartsWith("bone:")) return s.bone[t] == p.match.Substring(5);
            if (p.match.StartsWith("offaxis:")) return radial != null && radial[t] > float.Parse(p.match.Substring(8), System.Globalization.CultureInfo.InvariantCulture);
            if (p.match.StartsWith("minor:")) return minor != null && minor[t];
            return false;
        }

        /// <summary>Lift near-black and apply the repaint boxes (colours are linear in the soup).</summary>
        static void Repaint(Soup s, Spec spec, Bounds b)
        {
            for (int i = 0; i < s.c.Count; i++)
            {
                var g = s.c[i].gamma;
                g.r += spec.lift * (1f - g.r); g.g += spec.lift * (1f - g.g); g.b += spec.lift * (1f - g.b);
                var l = g.linear; l.a = 1f;
                s.c[i] = l;
            }
            foreach (var rc in spec.recolor)
                for (int t = 0; t < s.tri.Count / 3; t++)
                {
                    if (!InBox(s, t, b, rc.min, rc.max)) continue;
                    for (int k = 0; k < 3; k++)
                    {
                        int vi = s.tri[t * 3 + k];
                        var g = s.c[vi].gamma;
                        if (g.r * 0.3f + g.g * 0.59f + g.b * 0.11f > rc.maxLuma) continue;
                        var l = rc.color.linear; l.a = 1f;
                        s.c[vi] = l;
                    }
                }
        }

        /// <summary>Mesh of the given triangles, with vertices relative to pivot.</summary>
        static Mesh MakeMesh(Soup s, List<int> tris, Vector3 pivot, string name, Color mul)
        {
            var map = new Dictionary<int, int>();
            var v = new List<Vector3>(); var n = new List<Vector3>(); var c = new List<Color>(); var idx = new List<int>();
            foreach (int t in tris)
                for (int k = 0; k < 3; k++)
                {
                    int o = s.tri[t * 3 + k];
                    if (!map.TryGetValue(o, out int ni))
                    {
                        ni = v.Count; map[o] = ni;
                        v.Add(s.v[o] - pivot); n.Add(s.n[o]); c.Add(s.c[o] * mul);
                    }
                    idx.Add(ni);
                }
            var mesh = new Mesh { name = name };
            if (v.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetColors(c); mesh.SetTriangles(idx, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        static readonly Dictionary<int, Material> materials = new Dictionary<int, Material>();

        static Material WeaponMaterial(float spec)
        {
            int key = Mathf.RoundToInt(spec * 100);
            if (materials.TryGetValue(key, out var m) && m) return m;
            m = new Material(MaterialLibrary.VertexColorToon(1f)) { name = $"WeaponVC_s{key}" };
            m.SetFloat(MaterialLibrary.SpecId, spec);
            m.SetFloat(MaterialLibrary.RimId, 0.12f);
            materials[key] = m;
            return m;
        }

        static Transform Node(Transform p, string n, Vector3 pos) => ModelBuilder.Node(p, n, pos).transform;

        // ------------------------------------------------------------------ prefab build
        /// <summary>Weapon model from the imported mesh, or null when the source file is missing (procedural fallback).</summary>
        public static WeaponModel TryBuild(WeaponDefinition def, bool highlightParts = false)
        {
            var spec = def ? SpecFor(def.model) : null;
            if (!Available(spec)) return null;
            if (spec.pbr) return BuildTextured(def, spec);
            var soup = Prepare(spec.file, spec.melee, spec.euler, spec.length, spec.grip, out var b);
            if (soup == null) return null;

            // placement defaults come from the procedural model (hip pose, ADS distance, one-handed...)
            var proc = WeaponModelFactory.Build(def);
            var root = new GameObject(def.displayName);
            var m = root.AddComponent<WeaponModel>();
            m.kind = def.model;
            m.hipOffset = spec.hipOffset ?? proc.hipOffset;
            m.hipEuler = spec.hipEuler ?? proc.hipEuler;
            m.adsDistance = spec.adsDistance ?? proc.adsDistance;
            m.oneHanded = proc.oneHanded;
            Object.DestroyImmediate(proc.gameObject);
            var t = root.transform;
            var mat = WeaponMaterial(spec.spec);

            if (!Mathf.Approximately(spec.widthScale, 1f)) { soup.Transform(Matrix4x4.Scale(new Vector3(spec.widthScale, 1f, 1f))); b = soup.Bounds(); }
            Repaint(soup, spec, b);

            // split the moving parts off the body
            int triCount = soup.tri.Count / 3;
            var radial = spec.parts.Any(p => p.match != null && p.match.StartsWith("offaxis:")) ? soup.ComponentRadial() : null;
            var minorPart = spec.parts.FirstOrDefault(p => p.match != null && p.match.StartsWith("minor:"));
            var pieces = spec.parts.Any(p => p.match == "piece") ? soup.PieceCentres() : null;
            var minor = minorPart.match != null ? soup.MinorPieces(b, float.Parse(minorPart.match.Substring(6), System.Globalization.CultureInfo.InvariantCulture)) : null;
            var owner = new int[triCount];
            for (int i = 0; i < triCount; i++) owner[i] = -1;
            for (int p = 0; p < spec.parts.Length; p++)
                for (int i = 0; i < triCount; i++)
                    if (owner[i] < 0 && InPart(soup, i, spec.parts[p], b, radial, minor, pieces)) owner[i] = p;

            var body = Enumerable.Range(0, triCount).Where(i => owner[i] < 0).ToList();
            var bodyGo = ModelBuilder.Part(t, "Body", MakeMesh(soup, body, Vector3.zero, def.id + "_body", Color.white * spec.tint), mat, Vector3.zero, Vector3.zero, Vector3.one);
            for (int p = 0; p < spec.parts.Length; p++)
            {
                var tris = Enumerable.Range(0, triCount).Where(i => owner[i] == p).ToList();
                if (tris.Count == 0) { Debug.LogWarning($"[Weapons] {def.id}: part {spec.parts[p].role} matched nothing"); continue; }
                // pivot: top centre of the part (where a magazine meets the gun)
                var pb = new Bounds(soup.v[soup.tri[tris[0] * 3]], Vector3.zero);
                foreach (int tr in tris) for (int k = 0; k < 3; k++) pb.Encapsulate(soup.v[soup.tri[tr * 3 + k]]);
                var pivot = spec.parts[p].role == "Cylinder" ? pb.center : new Vector3(pb.center.x, pb.max.y, pb.center.z);
                var pivotT = Node(t, spec.parts[p].role, pivot);
                Color mul = highlightParts ? new Color(1f, 0.35f, 1f) : Color.white;
                ModelBuilder.Part(pivotT, spec.parts[p].role + "Mesh", MakeMesh(soup, tris, pivot, $"{def.id}_{spec.parts[p].role.ToLowerInvariant()}", mul * spec.tint), mat, Vector3.zero, Vector3.zero, Vector3.one);
                switch (spec.parts[p].role)
                {
                    case "Mag":
                    {
                        m.mag = pivotT;
                        // under the lowest point of the magazine (curved AK magazines lean forward)
                        Vector3 low = Vector3.zero; int nLow = 0;
                        foreach (int tr in tris) for (int k = 0; k < 3; k++) { var q = soup.v[soup.tri[tr * 3 + k]]; if (q.y < pb.min.y + 0.012f) { low += q; nLow++; } }
                        low = nLow > 0 ? low / nLow : new Vector3(pb.center.x, pb.min.y, pb.center.z);
                        m.magBottom = new Vector3(0f, pb.min.y - pivot.y, low.z - pivot.z);
                        break;
                    }
                    case "Slide": m.slide = pivotT; break;
                    case "Pump": m.pump = pivotT; break;
                    case "Cylinder": m.cylinder = pivotT; break;
                    case "Nails": m.nails = pivotT; pivotT.gameObject.SetActive(false); break; // shown by the nails mod
                }
            }

            // anchors
            Vector3 P(Vector3? n, Vector3 fallback) => Denorm(b, n ?? fallback);
            if (spec.melee)
            {
                m.headMount = Node(t, "HeadMount", P(spec.head, new Vector3(0.5f, 0.85f, 0.5f)));
                m.gripMount = Node(t, "GripMount", Vector3.zero);
                m.leftHand = Node(t, "LeftHand", P(spec.leftHand, new Vector3(0.5f, 0.02f, 0.5f)));
            }
            else
            {
                m.muzzle = Node(t, "Muzzle", P(spec.muzzle, new Vector3(0.5f, 0.8f, 1f)));
                m.muzzleMount = Node(t, "MuzzleMount", m.muzzle.localPosition);
                m.sight = Node(t, "Sight", P(spec.sight, new Vector3(0.5f, 1f, 0.3f)));
                m.sightMount = Node(t, "SightMount", P(spec.sightMount, new Vector3(0.5f, 0.95f, 0.45f)));
                var lh = P(spec.leftHand, new Vector3(0.3f, 0.5f, 0.65f));
                m.leftHand = m.pump ? Node(m.pump, "LeftHand", lh - m.pump.localPosition) : Node(t, "LeftHand", lh);
            }
            m.attachments = Node(t, "Attachments", Vector3.zero);
            m.CacheRest();
            return m;
        }

        /// <summary>
        /// A melee weapon kept as its own textured model (glTFast's PBR materials, nothing flattened). Oriented from the
        /// mesh: the longest axis is the handle (+Y) with the end of the widest cross-section (the head) at the top, the
        /// side the head reaches out to (a wrench's jaw) facing +Z, as thin as it gets across X; scaled to the real
        /// length; the grip (the handle's own middle at grip.y, not the bounds' middle, which the jaw pulls aside) at
        /// the origin.
        /// </summary>
        static WeaponModel BuildTextured(WeaponDefinition def, Spec spec)
        {
            var src = ImportSource(spec.file);
            if (!src) return null;
            var proc = WeaponModelFactory.Build(def);
            var root = new GameObject(def.displayName);
            var m = root.AddComponent<WeaponModel>();
            m.kind = def.model;
            m.hipOffset = spec.hipOffset ?? proc.hipOffset;
            m.hipEuler = spec.hipEuler ?? proc.hipEuler;
            m.adsDistance = spec.adsDistance ?? proc.adsDistance;
            m.oneHanded = proc.oneHanded;
            Object.DestroyImmediate(proc.gameObject);
            var t = root.transform;
            var model = (GameObject)Object.Instantiate(src, t, false);
            model.name = "Body";
            var pivot = model.transform;

            List<Vector3> Verts()
            {
                var pts = new List<Vector3>();
                foreach (var mf in model.GetComponentsInChildren<MeshFilter>(true))
                    if (mf.sharedMesh) foreach (var v in mf.sharedMesh.vertices) pts.Add(t.InverseTransformPoint(mf.transform.TransformPoint(v)));
                return pts;
            }
            Bounds Box(List<Vector3> pts) { var bb = new Bounds(pts[0], Vector3.zero); foreach (var q in pts) bb.Encapsulate(q); return bb; }
            float N(Bounds bb, Vector3 q) => (q.y - bb.min.y) / Mathf.Max(1e-6f, bb.size.y);

            var p0 = Verts();
            if (p0.Count == 0) { Debug.LogError($"[Weapons] {def.id}: {spec.file} has no meshes"); Object.DestroyImmediate(root); return null; }
            pivot.localRotation = AxisSort(Box(p0), true).rotation * pivot.localRotation;
            var p1 = Verts(); var b1 = Box(p1);
            float Wide(float lo, float hi)
            {
                var sel = p1.Where(q => N(b1, q) >= lo && N(b1, q) <= hi).ToList();
                return sel.Count == 0 ? 0f : sel.Max(q => q.z) - sel.Min(q => q.z);
            }
            if (Wide(0f, 0.2f) > Wide(0.8f, 1f)) { pivot.localRotation = Quaternion.Euler(0f, 0f, 180f) * pivot.localRotation; p1 = Verts(); b1 = Box(p1); }
            var head = p1.Where(q => N(b1, q) > 0.8f).ToList();
            var shaft = p1.Where(q => N(b1, q) > 0.2f && N(b1, q) < 0.6f).ToList();
            float shaftZ = shaft.Count > 0 ? shaft.Average(q => q.z) : b1.center.z;
            float reachPlus = head.Max(q => q.z) - shaftZ, reachMinus = shaftZ - head.Min(q => q.z);
            if (reachMinus > reachPlus) pivot.localRotation = Quaternion.Euler(0f, 180f, 0f) * pivot.localRotation;
            if (spec.euler != Vector3.zero) pivot.localRotation = Quaternion.Euler(spec.euler) * pivot.localRotation;

            var b2 = Box(Verts());
            float k = spec.length > 0f ? spec.length / Mathf.Max(1e-4f, b2.size.y) : 1f;
            pivot.localScale *= k;
            var p3 = Verts(); var b3 = Box(p3);
            float gy = b3.min.y + spec.grip.y * b3.size.y;
            var band = p3.Where(q => Mathf.Abs(q.y - gy) < b3.size.y * 0.04f).ToList();
            Vector3 grip = band.Count > 0
                ? new Vector3((band.Min(q => q.x) + band.Max(q => q.x)) * 0.5f, gy, (band.Min(q => q.z) + band.Max(q => q.z)) * 0.5f)
                : Denorm(b3, spec.grip);
            pivot.localPosition -= grip;
            var b = Box(Verts());
            foreach (var r in model.GetComponentsInChildren<Renderer>(true)) { r.shadowCastingMode = ShadowCastingMode.On; r.receiveShadows = true; }

            m.headMount = Node(t, "HeadMount", Denorm(b, spec.head ?? new Vector3(0.5f, 0.85f, 0.5f)));
            m.gripMount = Node(t, "GripMount", Vector3.zero);
            m.leftHand = Node(t, "LeftHand", Denorm(b, spec.leftHand ?? new Vector3(0.5f, 0.02f, 0.5f)));
            m.attachments = Node(t, "Attachments", Vector3.zero);
            m.CacheRest();
            Debug.Log($"[Weapons] {def.id}: textured {spec.file}, {b.size.y:0.00} m long (scaled x{k:0.000}), {b.size.z:0.00} m deep, {b.size.x:0.00} m thick; " +
                      $"head reach {Mathf.Max(reachPlus, reachMinus) * k * 100f:0.0} cm to +Z; grip at {b.min.y:0.00}..{b.max.y:0.00} m along the handle");
            return m;
        }

        // ------------------------------------------------------------------ probe (batch: -executeMethod ZS.EditorTools.WeaponImporter.BatchProbe)
        public static void BatchProbe()
        {
            try { Probe(System.Environment.GetCommandLineArgs().Contains("-raw")); EditorApplication.Exit(0); }
            catch (System.Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        }

        [MenuItem("Zombie Survival/Weapons/Probe Weapon Models", priority = 80)]
        static void MenuProbe() => Probe(false);

        /// <summary>Renders the weapon models to Logs/Shots/weapons. raw: also every model as imported, including unused candidates.</summary>
        public static void Probe(bool raw)
        {
            Directory.CreateDirectory(ShotDir);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            MaterialLibrary.ClearCache();
            var lightGo = new GameObject("Sun");
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.2f;
            lightGo.transform.rotation = Quaternion.Euler(35f, -60f, 0f);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.55f, 0.55f, 0.6f);

            var db = ItemCatalogBuilder.Build(false).db; // makes sure newly added weapons exist
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var cubeMesh = cube.GetComponent<MeshFilter>().sharedMesh;
            Object.DestroyImmediate(cube);

            // 1) raw orientation of every model (specs + candidates), normalized to fit a cell
            if (raw) RawSheets(cubeMesh);

            // 2) the finished weapon models with their anchors, side on, at true size; then first person at the hip and aimed
            if (db)
            {
                var sides = new List<Texture2D>();
                var views = new List<Texture2D>();
                var skin = new Color(0.86f, 0.66f, 0.52f);
                foreach (var w in db.Weapons)
                {
                    var wm = TryBuild(w, true);
                    if (!wm) continue;
                    if (wm.nails) wm.nails.gameObject.SetActive(true);
                    var b = new Bounds(Vector3.zero, Vector3.zero);
                    foreach (var r in wm.GetComponentsInChildren<Renderer>()) b.Encapsulate(r.bounds);
                    float extent = Mathf.Max(b.size.y, b.size.z / 1.6f) * 0.5f + 0.03f;
                    var marks = new GameObject("marks").transform;
                    Grid(marks, b, cubeMesh, 0);
                    Mark(marks, "Origin", Vector3.zero, new Color(1f, 0.85f, 0.1f));
                    if (wm.muzzle) Mark(marks, "M", wm.muzzle.position, Color.red);
                    if (wm.sight) Mark(marks, "S", wm.sight.position, Color.green);
                    if (wm.sightMount) Mark(marks, "SM", wm.sightMount.position, new Color(0.2f, 0.8f, 0.8f));
                    if (wm.leftHand) Mark(marks, "LH", wm.leftHand.position, new Color(0.2f, 0.4f, 1f));
                    if (wm.headMount) Mark(marks, "H", wm.headMount.position, Color.red);
                    if (wm.mag) Mark(marks, "MB", wm.mag.TransformPoint(wm.magBottom), new Color(1f, 0.4f, 0f));
                    if (wm.cylinder) Mark(marks, "CY", wm.cylinder.position, new Color(1f, 0.4f, 0f));
                    sides.Add(Render(b.center, Vector3.left, Vector3.up, extent, 0f, 800, 500));
                    Object.DestroyImmediate(marks.gameObject);

                    // first person: hands as skin blobs at the grip and the left-hand anchor
                    var camPos = new Vector3(0f, 50f, 0f);
                    var holder = new GameObject("vm").transform;
                    holder.position = camPos;
                    wm.transform.SetParent(holder, false);
                    wm.transform.localPosition = wm.hipOffset;
                    wm.transform.localRotation = Quaternion.Euler(wm.hipEuler);
                    if (wm.nails) wm.nails.gameObject.SetActive(false);
                    var handR = ModelBuilder.Sphere(wm.transform, "handR", Vector3.zero, new Vector3(0.05f, 0.09f, 0.07f), skin);
                    GameObject handL = null;
                    if (wm.leftHand && !wm.oneHanded) handL = ModelBuilder.Sphere(wm.leftHand, "handL", Vector3.zero, new Vector3(0.06f, 0.05f, 0.08f), skin);
                    views.Add(Render(camPos, Vector3.forward, Vector3.up, 0f, 70f, 640, 360));
                    if (w.IsFirearm && wm.sight)
                    {
                        wm.transform.localRotation = Quaternion.identity;
                        wm.transform.localPosition = Vector3.zero;
                        var sightLocal = wm.transform.InverseTransformPoint(wm.sight.position);
                        wm.transform.localPosition = new Vector3(0, 0, wm.adsDistance) - sightLocal;
                        views.Add(Render(camPos, Vector3.forward, Vector3.up, 0f, w.adsFov, 640, 360));
                    }
                    else views.Add(new Texture2D(640, 360, TextureFormat.RGB24, false));
                    Object.DestroyImmediate(holder.gameObject);
                    Debug.Log($"[Weapons] {w.id}: size {b.size}, hip {wm.hipOffset}, ads {wm.adsDistance}");
                }
                SaveSheet("sheet_models", sides, 2);
                SaveSheet("sheet_viewmodels", views, 4);
            }
            Debug.Log("[Weapons] probe done → " + ShotDir);
        }

        /// <summary>Every model as imported (specs and candidates), normalized to fit a cell, side and top views with a 10% grid.</summary>
        static void RawSheets(Mesh cubeMesh)
        {
            var entries = Specs.Select(s => (label: s.kind.ToString(), s.file, s.melee, s.euler)).ToList();
            entries.AddRange(Candidates.Select(c => (label: Path.GetFileNameWithoutExtension(c.file), c.file, c.melee, Vector3.zero)));
            var rootA = new GameObject("Raw").transform;
            int cols = 4;
            for (int i = 0; i < entries.Count; i++)
            {
                var e = entries[i];
                var soup = Prepare(e.file, e.melee, e.euler, 0f, new Vector3(0.5f, 0.5f, 0.5f), out var b);
                if (soup == null) { Debug.LogWarning("[Weapons] probe: missing " + e.file); continue; }
                float k = 1f / Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
                soup.Transform(Matrix4x4.Scale(Vector3.one * k));
                b = soup.Bounds();
                var mesh = MakeMesh(soup, Enumerable.Range(0, soup.tri.Count / 3).ToList(), Vector3.zero, e.label, Color.white);
                for (int view = 0; view < 2; view++)
                {
                    // side copies in a Y/Z grid (seen from +X); top copies far away in an X/Z grid (seen from +Y)
                    var cell = new GameObject(e.label + (view == 0 ? "_side" : "_top")).transform;
                    cell.SetParent(rootA, false);
                    cell.localPosition = view == 0
                        ? new Vector3(0f, -(i / cols) * 1.35f, (i % cols) * 1.35f)
                        : new Vector3(100f + (i / cols) * 1.35f, 0f, (i % cols) * 1.35f);
                    ModelBuilder.Part(cell, "Mesh", mesh, WeaponMaterial(0.3f), Vector3.zero, Vector3.zero, Vector3.one);
                    Grid(cell, b, cubeMesh, view);
                    ModelBuilder.Glow(cell, "+Z", new Vector3(0, 0, b.max.z + 0.06f), Vector3.one * 0.05f, new Color(0.1f, 0.3f, 1f));
                    ModelBuilder.Glow(cell, "+Y", new Vector3(0, b.max.y + 0.06f, 0), Vector3.one * 0.05f, new Color(0.1f, 0.9f, 0.2f));
                    ModelBuilder.Glow(cell, "+X", new Vector3(b.max.x + 0.06f, 0, 0), Vector3.one * 0.05f, new Color(1f, 0.15f, 0.1f));
                }
                Debug.Log($"[Weapons] probe {i} {e.label}: {soup.tri.Count / 3} tris, oriented size {b.size}");
            }
            int rows = (entries.Count + cols - 1) / cols;
            var center = new Vector3(0f, -(rows - 1) * 1.35f * 0.5f, (cols - 1) * 1.35f * 0.5f);
            Ortho("probe_side", center, Vector3.left, Vector3.up, rows * 1.35f * 0.5f + 0.2f, 1800, Mathf.RoundToInt(1800f * rows / cols));
            var topCenter = new Vector3(100f + (rows - 1) * 1.35f * 0.5f, 0f, center.z);
            Ortho("probe_top", topCenter, Vector3.down, Vector3.left, rows * 1.35f * 0.5f + 0.2f, 1800, Mathf.RoundToInt(1800f * rows / cols));
            Object.DestroyImmediate(rootA.gameObject);
        }

        static void SaveSheet(string name, List<Texture2D> tiles, int cols) => SaveSheetTo(Path.Combine(ShotDir, name + ".png"), tiles, cols);

        /// <summary>Tiles the textures into one PNG (and destroys them).</summary>
        internal static void SaveSheetTo(string path, List<Texture2D> tiles, int cols)
        {
            if (tiles.Count == 0) return;
            int tw = tiles[0].width, th = tiles[0].height, rows = (tiles.Count + cols - 1) / cols;
            var sheet = new Texture2D(tw * cols, th * rows, TextureFormat.RGB24, false);
            var fill = Enumerable.Repeat(new Color32(30, 30, 34, 255), sheet.width * sheet.height).ToArray();
            sheet.SetPixels32(fill);
            for (int i = 0; i < tiles.Count; i++)
            {
                var px = tiles[i].GetPixels32();
                int x = (i % cols) * tw, y = (rows - 1 - i / cols) * th;
                // 2 px gutter so tiles read as separate pictures
                for (int r = 2; r < th - 2; r++)
                    for (int c = 2; c < tw - 2; c++)
                        sheet.SetPixel(x + c, y + r, px[r * tw + c]);
                Object.DestroyImmediate(tiles[i]);
            }
            sheet.Apply();
            File.WriteAllBytes(path, sheet.EncodeToPNG());
            Object.DestroyImmediate(sheet);
        }

        static void Mark(Transform t, string name, Vector3 world, Color c)
        {
            var g = ModelBuilder.Glow(t, name, Vector3.zero, Vector3.one * 0.01f, c);
            g.transform.position = world + Vector3.right * 0.06f;
        }

        /// <summary>Lines every 10% of the bounds behind the model (side view: Z/Y plane; top view: Z/X plane under it).</summary>
        static void Grid(Transform parent, Bounds b, Mesh cube, int plane)
        {
            float th = Mathf.Max(b.size.y, b.size.z) * 0.004f;
            for (int i = 0; i <= 10; i++)
            {
                float f = i / 10f;
                var col = i % 5 == 0 ? new Color(0.95f, 0.95f, 0.95f) : new Color(0.62f, 0.62f, 0.66f);
                float w = i % 5 == 0 ? th * 1.8f : th;
                // side plane (behind the model as seen from +X)
                if (plane == 0)
                {
                    float xb = b.min.x - 0.02f;
                    ModelBuilder.Glow(parent, "gz", new Vector3(xb, b.center.y, b.min.z + f * b.size.z), new Vector3(0.001f, b.size.y, w), col, cube);
                    ModelBuilder.Glow(parent, "gy", new Vector3(xb, b.min.y + f * b.size.y, b.center.z), new Vector3(0.001f, w, b.size.z), col, cube);
                }
                else
                {
                    // top plane (under the model as seen from +Y)
                    float yb = b.min.y - 0.02f;
                    ModelBuilder.Glow(parent, "tz", new Vector3(b.center.x, yb, b.min.z + f * b.size.z), new Vector3(b.size.x, 0.001f, w), col, cube);
                    ModelBuilder.Glow(parent, "tx", new Vector3(b.min.x + f * b.size.x, yb, b.center.z), new Vector3(w, 0.001f, b.size.z), col, cube);
                }
            }
        }

        static void Ortho(string name, Vector3 center, Vector3 viewDir, Vector3 up, float halfHeight, int w, int h)
        {
            var tex = Render(center, viewDir, up, halfHeight, 0f, w, h);
            File.WriteAllBytes(Path.Combine(ShotDir, name + ".png"), tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }

        /// <summary>Orthographic (fov 0: camera backed off 10 m) or perspective (camera at pos) render to a texture.</summary>
        internal static Texture2D Render(Vector3 pos, Vector3 viewDir, Vector3 up, float halfHeight, float fov, int w, int h)
        {
            var go = new GameObject("ProbeCam");
            var cam = go.AddComponent<Camera>();
            go.transform.position = fov > 0f ? pos : pos - viewDir * 10f;
            go.transform.rotation = Quaternion.LookRotation(viewDir, up);
            cam.orthographic = fov <= 0f;
            cam.orthographicSize = halfHeight;
            if (fov > 0f) cam.fieldOfView = fov;
            cam.nearClipPlane = 0.01f;
            cam.farClipPlane = 30f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.36f, 0.38f, 0.42f);
            var data = go.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = false;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
            cam.targetTexture = rt;
            cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            cam.targetTexture = null;
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(go);
            return tex;
        }
    }
}
