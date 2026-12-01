using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace ZS.EditorTools.World
{
    /// <summary>
    /// The flat layer of the street dressing (MAP008): leaves, paper, newspapers, posters and notices, blood, oil,
    /// cracks, tarmac patches, puddles, glass and tiny litter, drawn from two atlases that Tools/Blender/decal_atlas.py
    /// makes. Every decal is a quad fitted to the surface under it (a ray per corner) and a few centimetres above it;
    /// the quads of one 64 m cell and one material become a single mesh, so a whole street of litter costs a handful
    /// of draw calls. Decals never get colliders: they are not obstacles and don't touch the navmesh.
    /// </summary>
    public static class DecalKit
    {
        public const string SourceDir = "SourceAssets/Rework2/world/Decals";
        public const string ArtDir = "Assets/_Project/Art/Rework2/world/Decals";
        public const float Cell = 64f;

        public enum Layer { Cutout, Blood, Grime, Puddle, Wire }

        [Serializable] class CellRect { public string name; public float[] rect; }
        [Serializable] class Cells { public CellRect[] cutout; public CellRect[] stains; }

        static Dictionary<string, (Layer atlas, Rect uv)> cells;
        static readonly Dictionary<Layer, Material> mats = new Dictionary<Layer, Material>();
        static Material tapeMat;
        static readonly Dictionary<(Layer, Vector2Int), Batch> batches = new Dictionary<(Layer, Vector2Int), Batch>();
        public static int Quads, Dropped;

        class Batch
        {
            public readonly List<Vector3> v = new List<Vector3>();
            public readonly List<Vector3> n = new List<Vector3>();
            public readonly List<Vector2> uv = new List<Vector2>();
            public readonly List<int> t = new List<int>();
        }

        public static void Reset()
        {
            cells = null;
            mats.Clear();
            batches.Clear();
            tapeMat = null;
            Quads = Dropped = 0;
        }

        static Texture2D Tex(string file, bool alpha)
        {
            string to = $"{ArtDir}/{file}";
            string from = Path.Combine(SourceDir, file);
            if (!File.Exists(from)) return null;
            if (!File.Exists(to) || new FileInfo(from).Length != new FileInfo(to).Length || File.GetLastWriteTimeUtc(from) > File.GetLastWriteTimeUtc(to))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(to));
                File.Copy(from, to, true);
                AssetDatabase.ImportAsset(to, ImportAssetOptions.ForceSynchronousImport);
            }
            var ti = AssetImporter.GetAtPath(to) as TextureImporter;
            if (ti && (!ti.sRGBTexture || ti.alphaIsTransparency != alpha || ti.wrapMode != (file.StartsWith("PoliceTape") ? TextureWrapMode.Repeat : TextureWrapMode.Clamp)))
            {
                ti.sRGBTexture = true;
                ti.alphaSource = TextureImporterAlphaSource.FromInput;
                ti.alphaIsTransparency = alpha;
                ti.mipmapEnabled = true;
                // alpha-tested leaves and paper keep their coverage in the small mips instead of fading out
                ti.mipMapsPreserveCoverage = file.StartsWith("DressCutout");
                ti.alphaTestReferenceValue = 0.5f;
                ti.wrapMode = file.StartsWith("PoliceTape") ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
                ti.anisoLevel = 8;
                ti.textureCompression = TextureImporterCompression.CompressedHQ;
                ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(to);
        }

        static Dictionary<string, (Layer, Rect)> Load()
        {
            if (cells != null) return cells;
            cells = new Dictionary<string, (Layer, Rect)>();
            string path = Path.Combine(SourceDir, "cells.json");
            if (!File.Exists(path)) { Debug.LogError("[DecalKit] no cells.json: run Tools/Blender/decal_atlas.py"); return cells; }
            var c = JsonUtility.FromJson<Cells>(File.ReadAllText(path));
            foreach (var e in c.cutout) cells[e.name] = (Layer.Cutout, new Rect(e.rect[0], e.rect[1], e.rect[2], e.rect[3]));
            foreach (var e in c.stains)
            {
                var l = e.name.StartsWith("blood") || e.name.StartsWith("splatter") || e.name.StartsWith("drag") || e.name.StartsWith("smear") ? Layer.Blood
                      : e.name.StartsWith("puddle") ? Layer.Puddle : Layer.Grime;
                cells[e.name] = (l, new Rect(e.rect[0], e.rect[1], e.rect[2], e.rect[3]));
            }
            return cells;
        }

        public static bool Has(string cell) => Load().ContainsKey(cell);

        /// <summary>All cell names that start with a prefix ("leaf_", "blood_pool_"...).</summary>
        public static List<string> Family(string prefix)
        {
            var l = new List<string>();
            foreach (var k in Load().Keys) if (k.StartsWith(prefix)) l.Add(k);
            l.Sort(StringComparer.Ordinal);
            return l;
        }

        static Shader Lit => Shader.Find("Universal Render Pipeline/Lit");

        public static Material Mat(Layer l)
        {
            if (mats.TryGetValue(l, out var m) && m) return m;
            m = new Material(Lit) { name = "Dress_" + l, enableInstancing = true };
            var tex = l == Layer.Wire ? null : l == Layer.Cutout ? Tex("DressCutout.png", true) : Tex("DressStains.png", true);
            if (tex) m.SetTexture("_BaseMap", tex);
            m.SetFloat("_Metallic", 0f);
            switch (l)
            {
                case Layer.Wire:
                    // black PVC-sheathed drop wire
                    m.SetColor("_BaseColor", new Color(0.035f, 0.035f, 0.035f));
                    m.SetFloat("_Smoothness", 0.35f);
                    break;
                case Layer.Cutout:
                    m.SetFloat("_AlphaClip", 1f);
                    m.SetFloat("_Cutoff", 0.5f);
                    m.EnableKeyword("_ALPHATEST_ON");
                    m.SetOverrideTag("RenderType", "TransparentCutout");
                    m.renderQueue = (int)RenderQueue.AlphaTest + 10;
                    m.SetFloat("_Smoothness", 0.18f);
                    m.SetFloat("_Cull", 0f);
                    m.doubleSidedGI = true;
                    break;
                case Layer.Blood:
                    StreetKit.MakeTransparent(m);
                    m.SetFloat("_Smoothness", 0.62f);
                    m.renderQueue = (int)RenderQueue.Transparent - 40;
                    break;
                case Layer.Grime:
                    StreetKit.MakeTransparent(m);
                    m.SetFloat("_Smoothness", 0.2f);
                    m.renderQueue = (int)RenderQueue.Transparent - 50;
                    break;
                case Layer.Puddle:
                    // a still film of water: almost no colour of its own, it shows the sky and the lamps (build 6 had
                    // 0.35 grey at 85% and the puddles read as black holes in the tarmac at dusk)
                    StreetKit.MakeTransparent(m);
                    m.SetColor("_BaseColor", new Color(0.45f, 0.47f, 0.5f, 0.6f));
                    m.SetFloat("_Smoothness", 0.96f);
                    m.renderQueue = (int)RenderQueue.Transparent - 45;
                    break;
            }
            mats[l] = m;
            return m;
        }

        public static Material TapeMaterial()
        {
            if (tapeMat) return tapeMat;
            tapeMat = new Material(Lit) { name = "Dress_PoliceTape", enableInstancing = true };
            tapeMat.SetTexture("_BaseMap", Tex("PoliceTape.png", false));
            tapeMat.SetFloat("_Smoothness", 0.55f);
            tapeMat.SetFloat("_Cull", 0f);
            tapeMat.doubleSidedGI = true;
            return tapeMat;
        }

        /// <summary>A poster/notice face for the street kit's sign slots (bus-shelter advert).</summary>
        public static Texture2D SignTexture(string slot) =>
            slot == "SignPoster" ? Tex("DressCutout.png", true) : slot == "SignFace" ? Tex("Signs.png", true) : null;

        public static Rect SignRect(string cell) => Load().TryGetValue(cell, out var c) ? c.Item2 : new Rect(0, 0, 1, 1);

        // ------------------------------------------------------------------ adding quads
        /// <summary>
        /// A decal of the given cell centred at p on a surface with normal n, size w x h metres, turned by angle
        /// (degrees) about n. ground(x, z) returns the surface height for floor decals (null for walls: the quad is
        /// flat). lift keeps overlapping decals apart (cm). Returns false if the surface under it is too uneven.
        /// </summary>
        public static bool Add(string cell, Vector3 p, Vector3 n, float w, float h, float angle, Func<float, float, float> ground = null, float lift = 0.02f, float maxStep = 0.06f)
        {
            if (!Load().TryGetValue(cell, out var c)) { Dropped++; return false; }
            n = n.normalized;
            Vector3 t = Vector3.Cross(n, Mathf.Abs(n.y) > 0.9f ? Vector3.forward : Vector3.up).normalized;
            t = Quaternion.AngleAxis(angle, n) * t;
            Vector3 b = Vector3.Cross(n, t);
            var corners = new Vector3[4];
            var offs = new[] { (-0.5f, -0.5f), (0.5f, -0.5f), (0.5f, 0.5f), (-0.5f, 0.5f) };
            float lo = float.MaxValue, hi = float.MinValue;
            for (int k = 0; k < 4; k++)
            {
                var q = p + t * offs[k].Item1 * w + b * offs[k].Item2 * h;
                if (ground != null)
                {
                    q.y = ground(q.x, q.z);
                    lo = Mathf.Min(lo, q.y); hi = Mathf.Max(hi, q.y);
                }
                corners[k] = q + n * lift;
            }
            // a decal must not bridge a kerb or a step: it would float in the air on one side
            if (ground != null && hi - lo > maxStep + Mathf.Max(w, h) * 0.12f) { Dropped++; return false; }
            var key = (c.Item1, new Vector2Int(Mathf.FloorToInt(p.x / Cell), Mathf.FloorToInt(p.z / Cell)));
            if (!batches.TryGetValue(key, out var bt)) batches[key] = bt = new Batch();
            int s = bt.v.Count;
            Rect r = c.Item2;
            // the atlas cell's corners in the same order as the quad's corners
            var uvs = new[] { new Vector2(r.xMin, r.yMin), new Vector2(r.xMax, r.yMin), new Vector2(r.xMax, r.yMax), new Vector2(r.xMin, r.yMax) };
            Vector3 fn = ground != null ? Vector3.Cross(corners[3] - corners[0], corners[1] - corners[0]).normalized : n;
            if (Vector3.Dot(fn, n) < 0) fn = -fn;
            for (int k = 0; k < 4; k++) { bt.v.Add(corners[k]); bt.n.Add(fn); bt.uv.Add(uvs[k]); }
            // wound so the face looks along n. Unity draws a triangle (a, b, c) front-facing toward cross(b - a, c - a)
            // (checked on (0,0,0), (0,0,1), (1,0,0): cross is +Y and that triangle faces up). The first version had
            // the two cases swapped: the double-sided cutout decals showed, every blended one (blood, oil, patches,
            // puddles) was back-face culled and invisible.
            if (Vector3.Dot(Vector3.Cross(corners[1] - corners[0], corners[2] - corners[0]), n) > 0)
            { bt.t.Add(s); bt.t.Add(s + 1); bt.t.Add(s + 2); bt.t.Add(s); bt.t.Add(s + 2); bt.t.Add(s + 3); }
            else
            { bt.t.Add(s); bt.t.Add(s + 2); bt.t.Add(s + 1); bt.t.Add(s); bt.t.Add(s + 3); bt.t.Add(s + 2); }
            Quads++;
            return true;
        }

        /// <summary>
        /// An overhead wire from a to b hanging in a shallow catenary (sag in metres at the middle): a thin
        /// four-sided tube batched with the other wires of its cell. Telegraph drop wires give the street its
        /// broken skyline (research: "wires are a cheap skyline line").
        /// </summary>
        public static void Wire(Vector3 a, Vector3 b, float sag, float radius = 0.007f)
        {
            Vector3 mid = (a + b) * 0.5f;
            var key = (Layer.Wire, new Vector2Int(Mathf.FloorToInt(mid.x / Cell), Mathf.FloorToInt(mid.z / Cell)));
            if (!batches.TryGetValue(key, out var bt)) batches[key] = bt = new Batch();
            const int segs = 10;
            Vector3 dir = (b - a).normalized;
            Vector3 side = Vector3.Cross(dir, Vector3.up).normalized;
            if (side.sqrMagnitude < 0.01f) side = Vector3.right;
            Vector3 up = Vector3.Cross(side, dir).normalized;
            int s0 = bt.v.Count;
            for (int i = 0; i <= segs; i++)
            {
                float f = i / (float)segs;
                Vector3 p = Vector3.Lerp(a, b, f) + Vector3.down * sag * 4f * f * (1f - f);
                for (int k = 0; k < 4; k++)
                {
                    float ang = k * Mathf.PI * 0.5f;
                    Vector3 n = side * Mathf.Cos(ang) + up * Mathf.Sin(ang);
                    bt.v.Add(p + n * radius); bt.n.Add(n); bt.uv.Add(new Vector2(k / 4f, f));
                }
                if (i == 0) continue;
                int r0 = s0 + (i - 1) * 4, r1 = s0 + i * 4;
                for (int k = 0; k < 4; k++)
                {
                    int k2 = (k + 1) % 4;
                    bt.t.Add(r0 + k); bt.t.Add(r1 + k); bt.t.Add(r0 + k2);
                    bt.t.Add(r0 + k2); bt.t.Add(r1 + k); bt.t.Add(r1 + k2);
                }
            }
            Quads++;
        }

        /// <summary>A strip of police tape between two points, sagging a little, double-sided.</summary>
        public static GameObject Tape(Transform parent, Vector3 a, Vector3 b, float width = 0.075f)
        {
            int segs = 8;
            float len = Vector3.Distance(a, b);
            if (len < 0.3f) return null;
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            Vector3 side = Vector3.Cross((b - a).normalized, Vector3.up).normalized;
            // the tape twists a little as it hangs
            for (int i = 0; i <= segs; i++)
            {
                float f = i / (float)segs;
                Vector3 p = Vector3.Lerp(a, b, f) + Vector3.down * Mathf.Sin(f * Mathf.PI) * len * 0.04f;
                Vector3 up = Quaternion.AngleAxis(Mathf.Sin(f * 7f) * 25f, (b - a).normalized) * Vector3.up;
                v.Add(p - up * width * 0.5f); v.Add(p + up * width * 0.5f);
                uv.Add(new Vector2(f * len / 1.2f, 0)); uv.Add(new Vector2(f * len / 1.2f, 1));
                if (i > 0) { int s = (i - 1) * 2; t.Add(s); t.Add(s + 1); t.Add(s + 2); t.Add(s + 1); t.Add(s + 3); t.Add(s + 2); }
            }
            var m = new Mesh { name = "PoliceTape" };
            m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0);
            m.RecalculateNormals(); m.RecalculateBounds();
            var go = new GameObject("PoliceTape");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = m;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = TapeMaterial();
            mr.shadowCastingMode = ShadowCastingMode.Off;
            return go;
        }

        /// <summary>Turns every batch into one static mesh per cell and material, saved under the generated folder.</summary>
        public static int Flush(Transform parent, string meshAsset)
        {
            int made = 0;
            var meshes = new List<Mesh>();
            foreach (var kv in batches)
            {
                var bt = kv.Value;
                if (bt.v.Count == 0) continue;
                var (layer, cell) = kv.Key;
                var origin = new Vector3((cell.x + 0.5f) * Cell, 0f, (cell.y + 0.5f) * Cell);
                for (int i = 0; i < bt.v.Count; i++) bt.v[i] -= origin;
                var m = new Mesh { name = $"Dress_{layer}_{cell.x}_{cell.y}", indexFormat = bt.v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                m.SetVertices(bt.v); m.SetNormals(bt.n); m.SetUVs(0, bt.uv); m.SetTriangles(bt.t, 0);
                m.RecalculateBounds();
                m.RecalculateTangents();
                var go = new GameObject(m.name);
                go.transform.SetParent(parent, false);
                go.transform.position = origin;
                go.AddComponent<MeshFilter>().sharedMesh = m;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = Mat(layer);
                mr.shadowCastingMode = ShadowCastingMode.Off;
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
                meshes.Add(m);
                made++;
            }
            if (meshes.Count > 0)
            {
                PrototypeBuilder.EnsureFolder(Path.GetDirectoryName(meshAsset).Replace('\\', '/'));
                AssetDatabase.CreateAsset(meshes[0], meshAsset);
                for (int i = 1; i < meshes.Count; i++) AssetDatabase.AddObjectToAsset(meshes[i], meshes[0]);
            }
            batches.Clear();
            return made;
        }
    }
}
