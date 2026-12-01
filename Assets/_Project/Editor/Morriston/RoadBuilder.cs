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
        // rework 2 (MAP008): a real kerb (125 mm upstand, 150 mm granite top, research W5) and a raised pavement
        // (concrete flags on the shopping streets, bitmac footway on the terraces, block paving on the odd street)
        // instead of the old sloped kerb strip and the painted terrain under it
        public const float KerbUp = 0.125f, KerbTop = 0.15f, PaveWidth = 2.72f;
        Dictionary<Vector2Int, List<(Road r, int i)>> segGrid;

        void IndexSegments()
        {
            segGrid = new Dictionary<Vector2Int, List<(Road, int)>>();
            foreach (var r in roads)
            {
                if (!r.drivable) continue;
                for (int i = 0; i < r.pts.Count - 1; i++)
                {
                    var c = (r.pts[i] + r.pts[i + 1]) * 0.5f;
                    var k = new Vector2Int(Mathf.FloorToInt(c.x / 20f), Mathf.FloorToInt(c.y / 20f));
                    if (!segGrid.TryGetValue(k, out var l)) segGrid[k] = l = new List<(Road, int)>();
                    l.Add((r, i));
                }
            }
        }

        /// <summary>True if p lies on any drivable street's carriageway (between its kerbs, plus a margin). Street
        /// furniture checks every street, not only the one it was placed from (ninth playtest item 18).</summary>
        public bool OnAnyCarriageway(Vector2 p, float margin) => segGrid != null && OnOtherCarriageway(p, null, margin);

        /// <summary>True if p lies on another drivable road's carriageway (plus a margin): pavements and kerbs stop there.</summary>
        bool OnOtherCarriageway(Vector2 p, Road self, float margin)
        {
            var k0 = new Vector2Int(Mathf.FloorToInt(p.x / 20f), Mathf.FloorToInt(p.y / 20f));
            for (int dx = -1; dx <= 1; dx++)
            for (int dy = -1; dy <= 1; dy++)
            {
                if (!segGrid.TryGetValue(new Vector2Int(k0.x + dx, k0.y + dy), out var l)) continue;
                foreach (var (r, i) in l)
                    if (r != self && OsmData.SegDist(p, r.pts[i], r.pts[i + 1], out _) < r.width * 0.5f + margin) return true;
            }
            return false;
        }

        public void BuildMeshes(Transform parent, Material asphalt, Material kerb, Material whiteLine, Material yellowLine)
        {
            IndexSegments();
            AssignTiers();
            var kerbStone = World.GroundKit.Get("granite_tile", 1.2f, new Color(0.86f, 0.86f, 0.84f), 0.8f);
            var flags = World.GroundKit.Get("concrete_pavement", 2.4f, new Color(0.9f, 0.9f, 0.88f));
            // footway bitmac is finer and paler than the carriageway (and read as a black slab at 1.08 in the first shots)
            var bitmac = World.GroundKit.Get("asphalt_03", 2.0f, new Color(1.32f, 1.31f, 1.28f));
            var blocks = World.GroundKit.Get("brick_pavement_02", 1.6f);
            int pavements = 0, cut = 0;
            foreach (var r in roads)
            {
                if (!r.drivable && r.kind != "pedestrian") continue;
                var go = new GameObject($"Road - {r.name}");
                go.transform.SetParent(parent, false);
                go.isStatic = true;
                var mesh = BuildStrip(r, out var lineMesh);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterials = new[] { r.kind == "pedestrian" ? kerb : asphalt, r.drivable ? kerbStone : kerb };
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                if (r.drivable)
                {
                    var pm = BuildPavement(r, ref cut);
                    if (pm != null)
                    {
                        var pg = new GameObject("Pavement");
                        pg.transform.SetParent(go.transform, false);
                        pg.isStatic = true;
                        pg.AddComponent<MeshFilter>().sharedMesh = pm;
                        var pr = pg.AddComponent<MeshRenderer>();
                        bool shops = r.name == "Woodfield Street" || r.name == "Sway Road" || r.name == "Clase Road" || r.major;
                        // a few residential streets were block-paved in a 2000s scheme; most keep their bitmac
                        int h = Mathf.Abs((r.name ?? "").GetHashCode()) % 7;
                        pr.sharedMaterials = new[] { shops ? flags : h == 0 ? blocks : bitmac, kerbStone };
                        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                        pavements++;
                    }
                }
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
            Debug.Log($"[Roads] {pavements} raised pavements with granite kerbs; {cut} pavement points stopped at junction mouths (dropped kerbs)");
        }

        float RoadY(Road r, int i, Vector2 p, float yOff) => Mathf.Max(tb.Height(p.x, p.y), r.profile[i] - 0.05f) + yOff;

        float YOff(Road r) => 0.05f + (r.major ? 0.03f : 0f) + r.width * 0.001f + Tier(r);

        // Streets that meet overlap at the junction. Two of the same kind and width lay their asphalt at exactly the
        // same height there, with different UVs: the cracks and patches flickered between the two as you walked (map
        // audit, ninth playtest item 17). Each street gets a tier, 0-3, that differs from every street it touches,
        // and lies 6 mm per tier higher; a 6-18 mm step under a junction can't be seen, a fight can.
        readonly Dictionary<Road, int> tiers = new Dictionary<Road, int>();
        float Tier(Road r) => tiers.TryGetValue(r, out int t) ? t * 0.006f : 0f;

        void AssignTiers()
        {
            tiers.Clear();
            foreach (var r in roads)
            {
                if (!r.drivable) continue;
                var used = new HashSet<int>();
                foreach (var o in roads)
                {
                    if (o == r || !o.drivable || !tiers.TryGetValue(o, out int ot)) continue;
                    if (Touch(r, o)) used.Add(ot);
                }
                int t = 0;
                while (used.Contains(t) && t < 3) t++;
                tiers[r] = t;
            }
        }

        static bool Touch(Road a, Road b)
        {
            float lim = (a.width + b.width) * 0.5f + 1f;
            for (int i = 0; i < a.pts.Count; i += 2)
                for (int j = 0; j < b.pts.Count - 1; j++)
                {
                    if ((a.pts[i] - b.pts[j]).sqrMagnitude > (lim + 6f) * (lim + 6f)) continue;
                    if (OsmData.SegDist(a.pts[i], b.pts[j], b.pts[j + 1], out _) < lim) return true;
                }
            return false;
        }

        /// <summary>
        /// The pavement either side: from the back of the kerb to the building line, at kerb height with a 1.5%
        /// fall to the road, and a skirt into the ground at its back edge. Stops (and the kerb drops) where it would
        /// cross another street's carriageway.
        /// </summary>
        Mesh BuildPavement(Road r, ref int cut)
        {
            float half = r.width * 0.5f;
            int n = r.pts.Count;
            float yOff = YOff(r);
            var v = new List<Vector3>();
            var uv = new List<Vector2>();
            var top = new List<int>();
            var skirt = new List<int>();
            for (int side = -1; side <= 1; side += 2)
            {
                float dist = 0f;
                int prevBase = -1;
                bool prevOk = false;
                for (int i = 0; i < n; i++)
                {
                    if (i > 0) dist += Vector2.Distance(r.pts[i], r.pts[i - 1]);
                    Vector2 d = i == 0 ? r.pts[1] - r.pts[0] : i == n - 1 ? r.pts[n - 1] - r.pts[n - 2] : (r.pts[i + 1] - r.pts[i - 1]);
                    d = d.sqrMagnitude < 1e-6f ? Vector2.up : d.normalized;
                    Vector2 nrm = new Vector2(-d.y, d.x) * side;
                    Vector2 pin = r.pts[i] + nrm * (half + KerbTop), pout = r.pts[i] + nrm * (half + KerbTop + PaveWidth);
                    bool ok = !OnOtherCarriageway(pin, r, 0.3f) && !OnOtherCarriageway(pout, r, 0.3f) && !OnOtherCarriageway(r.pts[i] + nrm * (half + 1.4f), r, 0.3f);
                    if (!ok) cut++;
                    float y0 = RoadY(r, i, r.pts[i] + nrm * half, yOff) + KerbUp;
                    int b = v.Count;
                    v.Add(new Vector3(pin.x, y0, pin.y));
                    v.Add(new Vector3(pout.x, y0 + PaveWidth * 0.015f, pout.y));
                    // the skirt has its own vertices so its normals don't bend the pavement's edge
                    v.Add(new Vector3(pout.x, y0 + PaveWidth * 0.015f, pout.y));
                    v.Add(new Vector3(pout.x, y0 - 0.45f, pout.y));
                    uv.Add(new Vector2(side * (half + KerbTop), dist));
                    uv.Add(new Vector2(side * (half + KerbTop + PaveWidth), dist));
                    uv.Add(new Vector2(0f, dist));
                    uv.Add(new Vector2(0.45f, dist));
                    if (i > 0 && ok && prevOk)
                    {
                        void Quad(List<int> t, int a, int bb, int c, int dd)
                        {
                            // clockwise seen from above = facing up on either side of the road; the same order makes
                            // the skirt face away from the road (worked through for a road heading +Z; a rotation
                            // keeps the winding)
                            if (side > 0) { t.Add(a); t.Add(bb); t.Add(c); t.Add(bb); t.Add(dd); t.Add(c); }
                            else { t.Add(a); t.Add(c); t.Add(bb); t.Add(bb); t.Add(c); t.Add(dd); }
                        }
                        Quad(top, prevBase, prevBase + 1, b, b + 1);
                        Quad(skirt, prevBase + 2, prevBase + 3, b + 2, b + 3);
                    }
                    prevBase = b;
                    prevOk = ok;
                }
            }
            if (top.Count == 0) return null;
            var m = new Mesh { name = "Pavement_" + r.name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32, subMeshCount = 2 };
            m.SetVertices(v);
            m.SetUVs(0, uv);
            m.SetTriangles(top, 0);
            m.SetTriangles(skirt, 1);
            m.RecalculateNormals();
            m.RecalculateBounds();
            m.RecalculateTangents();
            return m;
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
            float yOff = YOff(r);
            Vector2 Normal(int i)
            {
                Vector2 d = i == 0 ? r.pts[1] - r.pts[0] : i == n - 1 ? r.pts[n - 1] - r.pts[n - 2] : (r.pts[i + 1] - r.pts[i - 1]);
                d = d.sqrMagnitude < 1e-6f ? Vector2.up : d.normalized;
                return new Vector2(-d.y, d.x);
            }
            // cross section, left to right: kerb back | kerb top front | (vertical kerb face) | road edge ... road edge |
            // kerb face | kerb top front | kerb back. A drivable road gets a real kerb (125 mm upstand, 150 mm top);
            // where it meets another street's carriageway the kerb drops to the road (a junction mouth).
            bool real = r.drivable && segGrid != null;
            float up = real ? KerbUp : 0.12f;
            float[] xs = real ? new[] { -half - KerbTop, -half - 0.012f, -half, half, half + 0.012f, half + KerbTop }
                              : new[] { -half - 0.28f, -half - 0.28f, -half, half, half + 0.28f, half + 0.28f };
            float[] ys = { up, up, 0f, 0f, up, up };
            for (int i = 0; i < n; i++)
            {
                if (i > 0) dist += Vector2.Distance(r.pts[i], r.pts[i - 1]);
                Vector2 nrm = Normal(i);
                bool dropL = real && OnOtherCarriageway(r.pts[i] - nrm * (half + 0.6f), r, 0.3f);
                bool dropR = real && OnOtherCarriageway(r.pts[i] + nrm * (half + 0.6f), r, 0.3f);
                for (int k = 0; k < 6; k++)
                {
                    Vector2 p = r.pts[i] + nrm * xs[k];
                    // the kerb sits on the road's edge height, so its upstand is the same all the way along
                    Vector2 edge = r.pts[i] + nrm * (k < 3 ? -half : half);
                    float h = tb.Height(edge.x, edge.y);
                    bool drop = k < 3 ? dropL : dropR;
                    float y = Mathf.Max(h, r.profile[i] - 0.05f) + yOff + (drop ? Mathf.Min(ys[k], 0.015f) : ys[k]);
                    verts.Add(new Vector3(p.x, y, p.y));
                    // UVs in metres: the asphalt is triplanar (ZS/Toon) and ignores them, the granite kerb uses them
                    uvs.Add(new Vector2(xs[k], dist));
                }
                if (i == 0) continue;
                int b0 = (i - 1) * 6, b1 = i * 6;
                // a,b = previous cross-section; c,d = next one (winding chosen so faces point up)
                void Quad(List<int> t, int a, int b, int c, int d) { t.Add(a); t.Add(b); t.Add(c); t.Add(b); t.Add(d); t.Add(c); }
                Quad(kerbTris, b0 + 0, b0 + 1, b1 + 0, b1 + 1);
                Quad(kerbTris, b0 + 1, b0 + 2, b1 + 1, b1 + 2);
                Quad(roadTris, b0 + 2, b0 + 3, b1 + 2, b1 + 3);
                Quad(kerbTris, b0 + 3, b0 + 4, b1 + 3, b1 + 4);
                Quad(kerbTris, b0 + 4, b0 + 5, b1 + 4, b1 + 5);
            }
            var m = new Mesh { name = "Road_" + r.name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32, subMeshCount = 2 };
            m.SetVertices(verts);
            m.SetUVs(0, uvs);
            m.SetTriangles(roadTris, 0);
            m.SetTriangles(kerbTris, 1);
            m.RecalculateNormals();
            m.RecalculateBounds();

            // markings to the DfT Traffic Signs Manual ch. 5 (research W5): centre line 2 m mark, 4 m gap, 100 mm
            // (diagram 1008), turning into the warning line (4 m mark, 2 m gap, 1004) for the last 20 m before a
            // junction; none on the narrow terraced streets (a residential street here is 6 m, real ones 4.8-5.5 m);
            // double yellow lines 75 mm wide on the main roads
            lineMesh = null;
            if (r.width >= 6.5f)
            {
                float total = 0f;
                for (int i = 1; i < n; i++) total += Vector2.Distance(r.pts[i], r.pts[i - 1]);
                float acc = 0f;
                for (int i = 1; i < n; i++)
                {
                    float seg = Vector2.Distance(r.pts[i], r.pts[i - 1]);
                    float mid = acc + seg * 0.5f;
                    acc += seg;
                    bool warning = mid < 20f || total - mid < 20f;
                    bool dash = warning ? (mid % 6f) < 4f : (mid % 6f) < 2f;
                    Vector2 nrm = Normal(i), pnrm = Normal(i - 1);
                    if (dash) AddLine(lv, white, r, i, 0f, 0.05f, nrm, pnrm, yOff);
                    if (r.major)
                    {
                        AddLine(lv, yellow, r, i, -half + 0.2f, 0.0375f, nrm, pnrm, yOff);
                        AddLine(lv, yellow, r, i, -half + 0.35f, 0.0375f, nrm, pnrm, yOff);
                        AddLine(lv, yellow, r, i, half - 0.2f, 0.0375f, nrm, pnrm, yOff);
                        AddLine(lv, yellow, r, i, half - 0.35f, 0.0375f, nrm, pnrm, yOff);
                    }
                }
                if (lv.Count > 0)
                {
                    lineMesh = new Mesh { name = "Lines_" + r.name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32, subMeshCount = 2 };
                    lineMesh.SetVertices(lv);
                    // planar UVs in metres for the worn-paint texture (GroundKit.RoadPaint)
                    var luv = new List<Vector2>(lv.Count);
                    foreach (var v in lv) luv.Add(new Vector2(v.x, v.z));
                    lineMesh.SetUVs(0, luv);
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
