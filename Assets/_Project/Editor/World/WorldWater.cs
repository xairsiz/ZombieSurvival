using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ZS.EditorTools.World
{
    /// <summary>
    /// The River Tawe and Swansea Bay. The river comes in over the world's north edge east of the riverside village,
    /// runs down Morriston's east side (between the town and the bog), past the city's east edge and out into the bay
    /// south of the city. It stays outside every section's pad, so the world shapes all of it. The sea fills the south:
    /// below the funfair, the bay below the city and the docks' quay.
    /// </summary>
    public static class WorldWater
    {
        public const float HalfWidth = 17f, Depth = 1.35f;

        // Through the riverside tile the Tawe is the riverside section's own river (RiversideRegion.RiverX, local x ~86,
        // water at pad -1.3 above its weir and -2.4 below). The world follows the same line so the two are one river:
        // it carves and draws water only outside the pads (the section draws its own), joins the section's river at its
        // north and south pad edges, then turns east between the village and Morriston and runs down Morriston's east side.
        static float RiversideRiverX(float lz) => 86f + 18f * Mathf.Sin((lz + 100f) / 170f) + 7f * Mathf.Sin(lz / 63f);
        const float RiversideUp = 12f - 1.3f, RiversideDown = 12f - 2.4f, RiversideWeirZ = 10f;

        /// <summary>River centre line north to south (world x,z) with the water level at each control point.</summary>
        static List<Vector3> Controls()
        {
            var c = new List<Vector3>();
            for (float lz = 600f; lz >= -420f; lz -= 30f)
                c.Add(new Vector3(RiversideRiverX(lz), 1024f + lz, lz > RiversideWeirZ ? RiversideUp : RiversideDown));
            foreach (var p in new[]
            {
                new Vector3(72f, 590f, 9.4f), new Vector3(112f, 579f, 9.0f), new Vector3(200f, 577f, 7.8f), new Vector3(320f, 578f, 6.0f),
                new Vector3(430f, 571f, 4.2f), new Vector3(505f, 551f, 2.7f), new Vector3(540f, 515f, 2.0f), new Vector3(556f, 470f, 1.6f),
                new Vector3(559f, 250f, 1.35f), new Vector3(555f, 0f, 1.15f), new Vector3(558f, -250f, 1.0f), new Vector3(552f, -460f, 0.9f),
                new Vector3(528f, -580f, 0.8f), new Vector3(492f, -700f, 0.65f), new Vector3(472f, -900f, 0.45f), new Vector3(474f, -1150f, 0.25f),
                new Vector3(470f, -1420f, 0.05f), new Vector3(468f, -1700f, 0f),
            }) c.Add(p);
            return c;
        }

        public static readonly List<Vector2> Line = new List<Vector2>();
        static readonly List<float> water = new List<float>();
        static Material waterMat;

        public static void Layout()
        {
            Line.Clear(); water.Clear();
            var ctrl = Controls();
            for (int i = 0; i < ctrl.Count - 1; i++)
            {
                Vector3 c0 = ctrl[Mathf.Max(0, i - 1)], c1 = ctrl[i], c2 = ctrl[i + 1], c3 = ctrl[Mathf.Min(ctrl.Count - 1, i + 2)];
                Vector2 p0 = new Vector2(c0.x, c0.y), p1 = new Vector2(c1.x, c1.y), p2 = new Vector2(c2.x, c2.y), p3 = new Vector2(c3.x, c3.y);
                int steps = Mathf.Max(2, Mathf.CeilToInt(Vector2.Distance(p1, p2) / 4f));
                for (int s = 0; s < steps; s++)
                {
                    float t = s / (float)steps, t2 = t * t, t3 = t2 * t;
                    Line.Add(0.5f * (2f * p1 + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3));
                    water.Add(Mathf.Lerp(c1.z, c2.z, t));
                }
            }
            var last = ctrl[ctrl.Count - 1];
            Line.Add(new Vector2(last.x, last.y)); water.Add(last.z);
        }

        /// <summary>Distance from a point to the river's centre line and the water level there.</summary>
        public static float RiverDistance(Vector2 p, out float level)
        {
            float best = float.MaxValue; level = 0f;
            for (int i = 0; i < Line.Count - 1; i++)
            {
                if ((Line[i] - p).sqrMagnitude > 3600f && (Line[i + 1] - p).sqrMagnitude > 3600f) continue;
                float d = OsmData.SegDist(p, Line[i], Line[i + 1], out float t);
                if (d < best) { best = d; level = Mathf.Lerp(water[i], water[i + 1], t); }
            }
            if (best == float.MaxValue)
                for (int i = 0; i < Line.Count - 1; i++)
                {
                    float d = OsmData.SegDist(p, Line[i], Line[i + 1], out float t);
                    if (d < best) { best = d; level = Mathf.Lerp(water[i], water[i + 1], t); }
                }
            return best;
        }

        /// <summary>Cuts the river bed and its banks into the terrain (only ever lowers it).</summary>
        public static void Carve()
        {
            const float reach = HalfWidth + 45f;
            for (int i = 0; i < Line.Count - 1; i++)
            {
                Vector2 a = Line[i], b = Line[i + 1];
                float wa = water[i], wb = water[i + 1];
                var r = new Rect(Mathf.Min(a.x, b.x) - reach, Mathf.Min(a.y, b.y) - reach, Mathf.Abs(a.x - b.x) + reach * 2f, Mathf.Abs(a.y - b.y) + reach * 2f);
                WorldTerrain.Lower(r, p =>
                {
                    float d = OsmData.SegDist(p, a, b, out float t);
                    float w = Mathf.Lerp(wa, wb, t);
                    float wob = (Mathf.PerlinNoise(p.x * 0.05f, p.y * 0.05f) - 0.5f) * 3f;     // banks are not ruler-straight
                    float hw = HalfWidth + wob;
                    if (d < hw) return w - 0.15f - Depth * (1f - (d / hw) * (d / hw));
                    return w - 0.15f + (d - hw) * 0.42f;
                });
            }
        }

        /// <summary>Mud on the banks, gravel at the water's edge, sand where the river meets the bay.</summary>
        public static void Paint()
        {
            for (int i = 0; i < Line.Count - 1; i += 2)
            {
                Vector2 a = Line[i], b = Line[Mathf.Min(Line.Count - 1, i + 2)];
                const float reach = HalfWidth + 14f;
                var r = new Rect(Mathf.Min(a.x, b.x) - reach, Mathf.Min(a.y, b.y) - reach, Mathf.Abs(a.x - b.x) + reach * 2f, Mathf.Abs(a.y - b.y) + reach * 2f);
                WorldTerrain.Paint(r, WorldTerrain.L.Mud, p =>
                {
                    float d = OsmData.SegDist(p, a, b, out _);
                    return d < HalfWidth + 4f ? 1f : d < reach ? (1f - (d - HalfWidth - 4f) / 10f) * Mathf.PerlinNoise(p.x * 0.2f, p.y * 0.2f) : 0f;
                });
                WorldTerrain.Paint(r, WorldTerrain.L.Gravel, p =>
                {
                    float d = OsmData.SegDist(p, a, b, out _);
                    return d > HalfWidth - 3f && d < HalfWidth + 1.5f && Mathf.PerlinNoise(p.x * 0.13f + 7f, p.y * 0.13f) > 0.45f ? 0.7f : 0f;
                });
            }
        }

        // ------------------------------------------------------------------ surfaces
        public static void Build(Transform parent, string genDir)
        {
            var mat = WaterMaterial(genDir);
            var root = new GameObject("Water").transform;
            root.SetParent(parent, false);
            // the river as a ribbon, in pieces of ~150 m so the far ones cull; none inside a section's pad (the
            // riverside draws its own water there, and the two meet at its pad edges)
            int start = 0;
            bool Outside(int k) => !WorldTerrain.InPad(Line[k].x, Line[k].y, -0.5f);
            while (start < Line.Count - 1)
            {
                if (!Outside(start) || !Outside(start + 1)) { start++; continue; }
                int end = start + 1;
                while (end < Line.Count - 1 && end - start < 38 && Outside(end + 1)) end++;
                var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
                for (int i = start; i <= end; i++)
                {
                    Vector2 d = (Line[Mathf.Min(Line.Count - 1, i + 1)] - Line[Mathf.Max(0, i - 1)]).normalized, n = new Vector2(-d.y, d.x);
                    float hw = HalfWidth + 4f;
                    // the ribbon ends a little above the sea where they overlap, so the two never fight
                    float y = water[i] + (Line[i].y < -1400f ? 0.03f : 0f);
                    foreach (float s in new[] { -1f, 1f })
                    {
                        var p = Line[i] + n * hw * s;
                        v.Add(new Vector3(p.x, y, p.y)); uv.Add(p / 24f);
                    }
                    if (i == start) continue;
                    // wound clockwise seen from above, so the surface faces up (the first build drew it face down)
                    int b0 = (i - start - 1) * 2, b1 = (i - start) * 2;
                    t.Add(b0); t.Add(b0 + 1); t.Add(b1); t.Add(b0 + 1); t.Add(b1 + 1); t.Add(b1);
                }
                Surface(root, "River Tawe", v, uv, t, mat);
                start = end;
            }
            // the sea: 250 m cells over the bay and out to the horizon, skipping cells well inland
            {
                var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
                const float cell = 125f;          // 250 m cells left a staircase where the sea met the far hills
                for (float z = -7000f; z < -250f; z += cell)
                for (float x = -7000f; x < 7000f; x += cell)
                {
                    bool any = false;
                    for (int c = 0; c < 4 && !any; c++)
                    {
                        float cx = x + (c % 2) * cell, cz = z + (c / 2) * cell;
                        any = WorldTerrain.Inland(cx, cz) < 140f || (cx > WorldTerrain.QuayX0 - 200f && cz < WorldTerrain.QuayZ + 150f) || cz < -1700f;
                    }
                    if (!any) continue;
                    int s = v.Count;
                    v.Add(new Vector3(x, 0f, z)); v.Add(new Vector3(x + cell, 0f, z)); v.Add(new Vector3(x, 0f, z + cell)); v.Add(new Vector3(x + cell, 0f, z + cell));
                    foreach (var q in new[] { new Vector2(x, z), new Vector2(x + cell, z), new Vector2(x, z + cell), new Vector2(x + cell, z + cell) }) uv.Add(q / 36f);
                    t.Add(s); t.Add(s + 2); t.Add(s + 1); t.Add(s + 1); t.Add(s + 2); t.Add(s + 3);
                }
                Surface(root, "Swansea Bay", v, uv, t, mat);
            }
        }

        static void Surface(Transform root, string name, List<Vector3> v, List<Vector2> uv, List<int> t, Material mat)
        {
            if (v.Count == 0) return;
            var m = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0);
            m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds();
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            go.layer = Layers.IgnoreRaycast;           // bullets, feet and the navmesh go through to the bed
            go.AddComponent<MeshFilter>().sharedMesh = m;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = true;
            go.AddComponent<WaterSurface>();
        }

        /// <summary>
        /// Murky British water: URP Lit, dark green-brown, wet-smooth, with a generated tiling ripple normal map that
        /// WaterSurface scrolls at runtime. Opaque: the Tawe and the bay are not see-through.
        /// </summary>
        public static Material WaterMaterial(string genDir)
        {
            if (waterMat) return waterMat;
            const string dir = "Assets/_Project/Art/Remaster/world/Water", path = dir + "/WaterNormal_v2.png";
            PrototypeBuilder.EnsureFolder(dir);
            if (!File.Exists(path)) File.WriteAllBytes(path, RippleNormals(512));
            AssetDatabase.ImportAsset(path);
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            if (ti && ti.textureType != TextureImporterType.NormalMap)
            {
                ti.textureType = TextureImporterType.NormalMap;
                ti.wrapMode = TextureWrapMode.Repeat;
                ti.SaveAndReimport();
            }
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "WorldWater", enableInstancing = true };
            // murky green-brown and a little less glossy: the first pass read as bright blue cartoon water
            m.SetColor("_BaseColor", new Color(0.055f, 0.07f, 0.06f));
            m.SetFloat("_Smoothness", 0.8f);
            m.SetFloat("_Metallic", 0f);
            m.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(path));
            m.SetFloat("_BumpScale", 0.22f);     // 0.55 read as a glittering checkerboard on the open sea
            m.EnableKeyword("_NORMALMAP");
            m.SetFloat("_EnvironmentReflections", 1f);
            m.SetFloat("_SpecularHighlights", 1f);
            PrototypeBuilder.EnsureFolder(genDir + "/World");
            AssetDatabase.CreateAsset(m, genDir + "/World/WorldWater.mat");
            waterMat = m;
            return m;
        }

        /// <summary>A tiling ripple normal map from a few dozen sine waves with whole-number wave vectors.</summary>
        static byte[] RippleNormals(int N)
        {
            var rng = new System.Random(4242);
            var waves = new List<(float kx, float ky, float amp, float ph)>();
            // finer ripples (wave numbers up to 22 per tile): the first map's big blobs looked like puddles
            for (int i = 0; i < 40; i++)
            {
                int kx = rng.Next(-22, 23), ky = rng.Next(-22, 23);
                if (kx == 0 && ky == 0) ky = 3;
                float k = Mathf.Sqrt(kx * kx + ky * ky);
                waves.Add((kx, ky, 1f / Mathf.Pow(k, 1.6f), (float)rng.NextDouble() * Mathf.PI * 2f));
            }
            var tex = new Texture2D(N, N, TextureFormat.RGB24, false, true);
            var px = new Color32[N * N];
            for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float dx = 0f, dy = 0f;
                foreach (var w in waves)
                {
                    float a = 2f * Mathf.PI * (w.kx * x + w.ky * y) / N + w.ph;
                    float c = Mathf.Cos(a) * w.amp * 2f * Mathf.PI / N * 22f;
                    dx += c * w.kx; dy += c * w.ky;
                }
                var n = new Vector3(-dx, -dy, 1f).normalized;
                px[y * N + x] = new Color32((byte)(n.x * 127.5f + 127.5f), (byte)(n.y * 127.5f + 127.5f), (byte)(n.z * 127.5f + 127.5f), 255);
            }
            tex.SetPixels32(px);
            tex.Apply();
            var bytes = tex.EncodeToPNG();
            Object.DestroyImmediate(tex);
            return bytes;
        }
    }
}
