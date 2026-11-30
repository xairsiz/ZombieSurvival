using System.Collections.Generic;
using UnityEngine;

namespace ZS.EditorTools
{
    /// <summary>Turns OSM highways into road meshes that follow the terrain (one GameObject per street).</summary>
    public class RoadBuilder
    {
        public class Road
        {
            public OsmData.Way way;
            public string kind, name;
            public float width;
            public List<Vector2> pts = new List<Vector2>();   // resampled every ~2m
            public List<float> profile = new List<float>();   // smoothed height along the road
            public bool major => kind == "primary" || kind == "secondary" || kind == "primary_link";
            public bool drivable => width >= 5f;
        }

        public readonly List<Road> roads = new List<Road>();
        readonly TerrainBuilder tb;
        /// <summary>Roads end this far from the centre: inside the border walls (508 m) and the terrain's edge (512 m).</summary>
        public const float Edge = MorristonBuilder.Limit + 12f;

        public RoadBuilder(TerrainBuilder terrain) { tb = terrain; }

        public static float WidthFor(string kind)
        {
            switch (kind)
            {
                case "primary": return 9.5f;
                case "secondary": return 8.5f;
                case "primary_link": return 6.5f;
                case "tertiary": return 7f;
                case "residential":
                case "unclassified": return 6f;
                case "service": return 3.8f;
                case "pedestrian": return 4.5f;
                case "footway":
                case "path":
                case "cycleway":
                case "steps": return 1.8f;
                default: return 0f;
            }
        }

        public void Collect(OsmData osm)
        {
            foreach (var w in osm.ways)
            {
                var kind = w.Tag("highway");
                if (kind == null) continue;
                float width = WidthFor(kind);
                if (width <= 0f || w.pts.Count < 2) continue;
                var dense = new List<Vector2>();
                for (int i = 0; i < w.pts.Count - 1; i++)
                {
                    Vector2 a = w.pts[i], b = w.pts[i + 1];
                    float len = Vector2.Distance(a, b);
                    int steps = Mathf.Max(1, Mathf.CeilToInt(len / 2f));
                    for (int s = 0; s < steps; s++) dense.Add(Vector2.Lerp(a, b, s / (float)steps));
                }
                dense.Add(w.pts[w.pts.Count - 1]);
                // Roads stop inside the map (MAP006). The OSM data reaches past the 1 km terrain: those roads ran on
                // over nothing, and in the fifth playtest a car followed one off the edge of the world. A way that
                // leaves and comes back becomes two roads.
                var run = new List<Vector2>();
                void Flush()
                {
                    if (run.Count >= 2)
                    {
                        var r = new Road { way = w, kind = kind, name = w.Name ?? kind, width = width };
                        r.pts.AddRange(run);
                        roads.Add(r);
                    }
                    run.Clear();
                }
                foreach (var p in dense)
                {
                    if (Mathf.Abs(p.x) <= Edge && Mathf.Abs(p.y) <= Edge) run.Add(p);
                    else Flush();
                }
                Flush();
            }
            // smoothed height profile from the natural terrain
            foreach (var r in roads)
            {
                var raw = new float[r.pts.Count];
                for (int i = 0; i < raw.Length; i++) raw[i] = tb.Height(r.pts[i].x, r.pts[i].y);
                for (int i = 0; i < raw.Length; i++)
                {
                    float s = 0; int c = 0;
                    for (int k = -6; k <= 6; k++)
                    {
                        int j = Mathf.Clamp(i + k, 0, raw.Length - 1);
                        s += raw[j]; c++;
                    }
                    r.profile.Add(s / c);
                }
            }
            // narrow roads first, so the big ones win where they cross
            roads.Sort((a, b) => a.width.CompareTo(b.width));
        }

        /// <summary>Distance to the nearest drivable road centerline and that road's half width.</summary>
        public float Nearest(Vector2 p, out Road road, out Vector2 closest, bool drivableOnly = true)
        {
            float best = float.MaxValue;
            road = null; closest = p;
            foreach (var r in roads)
            {
                if (drivableOnly && !r.drivable) continue;
                for (int i = 0; i < r.pts.Count - 1; i++)
                {
                    float d = OsmData.SegDist(p, r.pts[i], r.pts[i + 1], out float t);
                    if (d < best) { best = d; road = r; closest = Vector2.Lerp(r.pts[i], r.pts[i + 1], t); }
                }
            }
            return best;
        }

        /// <summary>Flattens the terrain across every road and paints pavements along drivable ones.</summary>
        public void Carve()
        {
            foreach (var r in roads)
            {
                float half = r.width * 0.5f;
                float pave = r.drivable ? 2.6f : 0.3f;
                for (int i = 0; i < r.pts.Count - 1; i++)
                {
                    Vector2 a = r.pts[i], b = r.pts[i + 1];
                    float ha = r.profile[i], hb = r.profile[i + 1];
                    float reach = half + pave + 5f;
                    var bounds = new Rect(Mathf.Min(a.x, b.x) - reach, Mathf.Min(a.y, b.y) - reach, Mathf.Abs(a.x - b.x) + reach * 2, Mathf.Abs(a.y - b.y) + reach * 2);
                    tb.Modify(bounds, p =>
                    {
                        float d = OsmData.SegDist(p, a, b, out float t);
                        float target = Mathf.Lerp(ha, hb, t) - 0.04f;
                        float w = d <= half + pave ? 1f : 1f - Mathf.SmoothStep(0f, 1f, (d - half - pave) / 5f);
                        if (d > reach) w = 0f;
                        return (target, w);
                    });
                    if (r.drivable)
                        tb.Paint(bounds, TerrainBuilder.Layer.Pavement, p =>
                        {
                            float d = OsmData.SegDist(p, a, b, out _);
                            return d <= half + pave ? 1f : 0f;
                        });
                    else
                    {
                        // back lanes / car-park aisles get gritty gravel, footpaths dirt; never paint over paved ground
                        var layer = r.kind == "service" ? TerrainBuilder.Layer.Rubble : TerrainBuilder.Layer.Dirt;
                        float edge = half + 0.4f;
                        tb.Paint(bounds, layer, p => OsmData.SegDist(p, a, b, out _) <= edge && tb.Weight(p, TerrainBuilder.Layer.Pavement) < 0.5f ? 0.8f : 0f);
                    }
                }
            }
        }

        // ------------------------------------------------------------------ meshes
        public void BuildMeshes(Transform parent, Material asphalt, Material kerb, Material whiteLine, Material yellowLine)
        {
            foreach (var r in roads)
            {
                if (!r.drivable && r.kind != "pedestrian") continue;
                var go = new GameObject($"Road - {r.name}");
                go.transform.SetParent(parent, false);
                go.isStatic = true;
                var mesh = BuildStrip(r, out var lineMesh);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterials = new[] { r.kind == "pedestrian" ? kerb : asphalt, kerb };
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                if (lineMesh != null)
                {
                    var lines = new GameObject("Markings");
                    lines.transform.SetParent(go.transform, false);
                    lines.AddComponent<MeshFilter>().sharedMesh = lineMesh;
                    var lr = lines.AddComponent<MeshRenderer>();
                    lr.sharedMaterials = new[] { whiteLine, yellowLine };
                    lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    lines.isStatic = true;
                }
            }
        }

        Mesh BuildStrip(Road r, out Mesh lineMesh)
        {
            float half = r.width * 0.5f;
            int n = r.pts.Count;
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var roadTris = new List<int>();
            var kerbTris = new List<int>();
            var lv = new List<Vector3>();
            var white = new List<int>();
            var yellow = new List<int>();
            float dist = 0f;
            float yOff = 0.05f + (r.major ? 0.03f : 0f) + r.width * 0.001f;
            Vector2 Normal(int i)
            {
                Vector2 d = i == 0 ? r.pts[1] - r.pts[0] : i == n - 1 ? r.pts[n - 1] - r.pts[n - 2] : (r.pts[i + 1] - r.pts[i - 1]);
                d = d.sqrMagnitude < 1e-6f ? Vector2.up : d.normalized;
                return new Vector2(-d.y, d.x);
            }
            // cross section: kerbL(-half-0.25) | road(-half..half) | kerbR
            float[] xs = { -half - 0.28f, -half, half, half + 0.28f };
            float[] ys = { 0.12f, 0f, 0f, 0.12f };
            for (int i = 0; i < n; i++)
            {
                if (i > 0) dist += Vector2.Distance(r.pts[i], r.pts[i - 1]);
                Vector2 nrm = Normal(i);
                for (int k = 0; k < 4; k++)
                {
                    Vector2 p = r.pts[i] + nrm * xs[k];
                    float h = tb.Height(p.x, p.y);
                    float y = Mathf.Max(h, r.profile[i] - 0.05f) + yOff + ys[k];
                    verts.Add(new Vector3(p.x, y, p.y));
                    uvs.Add(new Vector2((xs[k] + half) / r.width, dist / 6f));
                }
                if (i == 0) continue;
                int b0 = (i - 1) * 4, b1 = i * 4;
                // a,b = previous cross-section; c,d = next one (winding chosen so faces point up)
                void Quad(List<int> t, int a, int b, int c, int d) { t.Add(a); t.Add(b); t.Add(c); t.Add(b); t.Add(d); t.Add(c); }
                Quad(kerbTris, b0 + 0, b0 + 1, b1 + 0, b1 + 1);
                Quad(roadTris, b0 + 1, b0 + 2, b1 + 1, b1 + 2);
                Quad(kerbTris, b0 + 2, b0 + 3, b1 + 2, b1 + 3);
            }
            var m = new Mesh { name = "Road_" + r.name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32, subMeshCount = 2 };
            m.SetVertices(verts);
            m.SetUVs(0, uvs);
            m.SetTriangles(roadTris, 0);
            m.SetTriangles(kerbTris, 1);
            m.RecalculateNormals();
            m.RecalculateBounds();

            // markings: UK white dashed centre line + double yellow lines on main roads
            lineMesh = null;
            if (r.width >= 6f)
            {
                float acc = 0f;
                for (int i = 1; i < n; i++)
                {
                    acc += Vector2.Distance(r.pts[i], r.pts[i - 1]);
                    bool dash = (acc % 9f) < 4f;
                    Vector2 nrm = Normal(i), pnrm = Normal(i - 1);
                    if (dash) AddLine(lv, white, r, i, 0f, 0.07f, nrm, pnrm, yOff);
                    if (r.major)
                    {
                        AddLine(lv, yellow, r, i, -half + 0.25f, 0.05f, nrm, pnrm, yOff);
                        AddLine(lv, yellow, r, i, -half + 0.4f, 0.05f, nrm, pnrm, yOff);
                        AddLine(lv, yellow, r, i, half - 0.25f, 0.05f, nrm, pnrm, yOff);
                        AddLine(lv, yellow, r, i, half - 0.4f, 0.05f, nrm, pnrm, yOff);
                    }
                }
                if (lv.Count > 0)
                {
                    lineMesh = new Mesh { name = "Lines_" + r.name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32, subMeshCount = 2 };
                    lineMesh.SetVertices(lv);
                    lineMesh.SetTriangles(white, 0);
                    lineMesh.SetTriangles(yellow, 1);
                    lineMesh.RecalculateNormals();
                    lineMesh.RecalculateBounds();
                }
            }
            return m;
        }

        void AddLine(List<Vector3> v, List<int> t, Road r, int i, float offset, float halfW, Vector2 nrm, Vector2 pnrm, float yOff)
        {
            Vector2 a = r.pts[i - 1] + pnrm * offset, b = r.pts[i] + nrm * offset;
            float ya = Mathf.Max(tb.Height(a.x, a.y), r.profile[i - 1] - 0.05f) + yOff + 0.012f;
            float yb = Mathf.Max(tb.Height(b.x, b.y), r.profile[i] - 0.05f) + yOff + 0.012f;
            int s = v.Count;
            v.Add(new Vector3(a.x - pnrm.x * halfW, ya, a.y - pnrm.y * halfW));
            v.Add(new Vector3(a.x + pnrm.x * halfW, ya, a.y + pnrm.y * halfW));
            v.Add(new Vector3(b.x - nrm.x * halfW, yb, b.y - nrm.y * halfW));
            v.Add(new Vector3(b.x + nrm.x * halfW, yb, b.y + nrm.y * halfW));
            t.Add(s); t.Add(s + 1); t.Add(s + 2); t.Add(s + 1); t.Add(s + 3); t.Add(s + 2);
        }
    }
}
