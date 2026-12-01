using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace ZS.EditorTools.World
{
    /// <summary>A connecting road of the open world: a 2 m polyline, its height profile and which samples are bridge.</summary>
    public sealed class WRoad
    {
        public string name;
        public float width;
        public bool dual;                 // dual carriageway: two two-lane carriageways and a central reservation
        public bool major = true;
        public float yOff;
        public bool kerbs;                // town roads keep Morriston's kerbs; country roads get a low edge strip
        public readonly List<Vector2> pts = new List<Vector2>();
        public readonly List<float> prof = new List<float>();
        public readonly List<bool> bridge = new List<bool>();
        public float startH = float.NaN, endH = float.NaN;
        public Transform root;

        public float Half => width * 0.5f;
        public Vector2 Dir(int i)
        {
            int n = pts.Count;
            Vector2 d = i <= 0 ? pts[1] - pts[0] : i >= n - 1 ? pts[n - 1] - pts[n - 2] : pts[i + 1] - pts[i - 1];
            return d.sqrMagnitude < 1e-6f ? Vector2.up : d.normalized;
        }
        public Vector2 Normal(int i) { var d = Dir(i); return new Vector2(-d.y, d.x); }
        public float Length { get { float s = 0f; for (int i = 1; i < pts.Count; i++) s += Vector2.Distance(pts[i], pts[i - 1]); return s; } }
        /// <summary>Road surface height at sample i (what the mesh is built at).</summary>
        public float SurfaceY(int i) => bridge[i] ? prof[i] + yOff : Mathf.Max(WorldTerrain.Height(pts[i].x, pts[i].y), prof[i] - 0.05f) + yOff;
    }

    /// <summary>
    /// The world's connecting roads: A-roads from Morriston's main streets to every section's edge entry, the dual
    /// carriageway across the north with its roundabout, the river road to the docks. Profiles are smoothed from the
    /// ground, bridged over the Tawe, carved into the terrain, and meshed with the same materials and detail textures
    /// as Morriston's streets so the two read as one network.
    /// </summary>
    public static class WorldRoads
    {
        public static readonly List<WRoad> Roads = new List<WRoad>();
        public static Vector2 Roundabout = new Vector2(16f, 540f);
        /// <summary>World roads run this far into a section's pad: the outer 40 m are the world's, and the sections start
        /// their streets at local +-380 (funfair 382, riverside 380), so the two overlap by a metre or two.</summary>
        public const float In = 39f;
        public const float RoundaboutR = 21f, RoundaboutIsland = 10.5f;
        public static float RoundaboutY;
        /// <summary>Road ends in Morriston that the world continues (their cordons are lifted).</summary>
        public static readonly List<Vector2> ContinuedEnds = new List<Vector2>();

        // ------------------------------------------------------------------ layout
        /// <summary>Finds the end of a Morriston road at the edge of its terrain (by name, else the nearest drivable end).</summary>
        static RoadBuilder.Road MorristonEnd(string name, Vector2 near, out Vector2 end, out Vector2 dir)
        {
            RoadBuilder.Road best = null; end = near; dir = Vector2.up; float bd = float.MaxValue;
            var rb = MorristonBuilder.Roads;
            if (rb != null)
                foreach (var r in rb.roads)
                {
                    if (!r.drivable || r.pts.Count < 3) continue;
                    foreach (bool atEnd in new[] { false, true })
                    {
                        var e = atEnd ? r.pts[r.pts.Count - 1] : r.pts[0];
                        if (Mathf.Max(Mathf.Abs(e.x), Mathf.Abs(e.y)) < RoadBuilder.Edge - 4f) continue;
                        float d = (e - near).magnitude + (name != null && r.name == name ? 0f : 60f);
                        if (d < bd)
                        {
                            bd = d; best = r; end = e;
                            var prev = atEnd ? r.pts[r.pts.Count - 2] : r.pts[1];
                            dir = (e - prev).normalized;
                        }
                    }
                }
            return best;
        }

        static WRoad FromMorriston(string label, string osmName, Vector2 near, float fallbackWidth, params Vector2[] ctrl)
        {
            var mr = MorristonEnd(osmName, near, out var end, out var dir);
            var road = new WRoad { name = label, width = mr != null ? Mathf.Max(7f, mr.width) : fallbackWidth, major = mr == null || mr.major };
            road.yOff = 0.05f + (road.major ? 0.03f : 0f) + road.width * 0.001f;
            // the first metres carry straight on along Morriston's last segment, so the two meshes meet edge to edge
            float room = ctrl.Length > 0 ? Vector2.Distance(end, ctrl[0]) : 100f;
            var cps = new List<Vector2> { end, end + dir * Mathf.Min(10f, room * 0.35f) };
            if (room > 60f) cps.Add(end + dir * 24f);
            cps.AddRange(ctrl);
            Spline(road, cps);
            if (mr != null)
            {
                int k = mr.pts[mr.pts.Count - 1] == end ? mr.profile.Count - 1 : 0;
                road.startH = mr.profile[k];
                ContinuedEnds.Add(end);
            }
            road.kerbs = false;
            return road;
        }

        static WRoad Plain(string label, float width, bool dual, params Vector2[] ctrl)
        {
            var road = new WRoad { name = label, width = width, dual = dual };
            road.yOff = 0.08f + width * 0.001f;
            Spline(road, new List<Vector2>(ctrl));
            return road;
        }

        /// <summary>Catmull-Rom through the control points, resampled every 2 m.</summary>
        static void Spline(WRoad r, List<Vector2> c)
        {
            var fine = new List<Vector2>();
            for (int i = 0; i < c.Count - 1; i++)
            {
                Vector2 p0 = c[Mathf.Max(0, i - 1)], p1 = c[i], p2 = c[i + 1], p3 = c[Mathf.Min(c.Count - 1, i + 2)];
                int steps = Mathf.Max(2, Mathf.CeilToInt(Vector2.Distance(p1, p2) / 0.5f));
                for (int s = 0; s < steps; s++)
                {
                    float t = s / (float)steps, t2 = t * t, t3 = t2 * t;
                    fine.Add(0.5f * (2f * p1 + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3));
                }
            }
            fine.Add(c[c.Count - 1]);
            r.pts.Clear();
            r.pts.Add(fine[0]);
            float acc = 0f;
            for (int i = 1; i < fine.Count; i++)
            {
                acc += Vector2.Distance(fine[i], fine[i - 1]);
                if (acc >= 2f || i == fine.Count - 1) { r.pts.Add(fine[i]); acc = 0f; }
            }
        }

        /// <summary>The road network. Section entries sit at the middle of each pad edge that faces a neighbour.</summary>
        public static void Layout()
        {
            Roads.Clear(); ContinuedEnds.Clear();
            float P = WorldTerrain.PadHalf;
            var riv = WorldLayout.Centres["riverside"]; var bog = WorldLayout.Centres["bog"];
            var city = WorldLayout.Centres["city"]; var fun = WorldLayout.Centres["funfair"];
            // north: Pentrepoeth Road up to the roundabout on the dual carriageway, then on into the riverside village
            var n1 = FromMorriston("A4067 Pentrepoeth Road", "Pentrepoeth Road", new Vector2(30f, 512f), 9.5f, Roundabout + new Vector2(0f, -RoundaboutR + 1f));
            n1.endH = float.NaN;
            Roads.Add(n1);
            var n2 = Plain("A4067 Cwm Tawe Road", 9f, false, Roundabout + new Vector2(0f, RoundaboutR - 1f), new Vector2(8f, riv.y - P - 12f), new Vector2(riv.x, riv.y - P + 12f), new Vector2(riv.x, riv.y - P + In));
            n2.endH = WorldLayout.PadHeight["riverside"];
            Roads.Add(n2);
            // east: the main road out of Morriston Cross over the Tawe bridge into the bog
            var e1 = FromMorriston("A48 Llansamlet Road", null, new Vector2(512f, 5f), 9.5f, new Vector2(560f, 3f), new Vector2(bog.x - P - 6f, bog.y), new Vector2(bog.x - P + In, bog.y));
            e1.endH = WorldLayout.PadHeight["bog"];
            Roads.Add(e1);
            // south: Martin Street down into the city
            var s1 = FromMorriston("A4067 Martin Street", "Martin Street", new Vector2(110f, -512f), 8.5f, new Vector2(40f, -575f), new Vector2(city.x, city.y + P + 14f), new Vector2(city.x, city.y + P - In));
            s1.endH = WorldLayout.PadHeight["city"];
            Roads.Add(s1);
            // west: Caemawr Road over the wooded hills and down to the seafront funfair
            var w1 = FromMorriston("B4489 Heol y Bryniau", "Caemawr Road", new Vector2(-512f, -45f), 7.5f,
                new Vector2(-600f, -70f), new Vector2(-700f, -95f), new Vector2(-800f, -170f), new Vector2(-880f, -290f), new Vector2(-950f, -400f),
                new Vector2(-1010f, -480f), new Vector2(fun.x, fun.y + P + 14f), new Vector2(fun.x, fun.y + P - In));
            w1.endH = WorldLayout.PadHeight["funfair"];
            Roads.Add(w1);
            // the seafront link between the funfair's east entry and the city's west entry
            var sf = Plain("A4067 Ffordd y Môr", 9f, false, new Vector2(fun.x + P - In, fun.y), new Vector2(fun.x + P + 30f, fun.y + 4f), new Vector2(city.x - P - 30f, city.y + 4f), new Vector2(city.x - P + In, city.y));
            sf.startH = WorldLayout.PadHeight["funfair"]; sf.endH = WorldLayout.PadHeight["city"];
            Roads.Add(sf);
            // the dual carriageway across the north, through the roundabout and over the Tawe
            var dw = Plain("A48(T) Ffordd Morgannwg West", 18.2f, true, new Vector2(-1526f, 698f), new Vector2(-1250f, 660f), new Vector2(-900f, 600f), new Vector2(-560f, 566f),
                new Vector2(-260f, 550f), Roundabout + new Vector2(-RoundaboutR + 1f, 0f));
            dw.major = true;
            Roads.Add(dw);
            // east of the roundabout it runs between Morriston and the river, then crosses the Tawe on the motorway bridge
            var de = Plain("A48(T) Ffordd Morgannwg East", 18.2f, true, Roundabout + new Vector2(RoundaboutR - 1f, 0f), new Vector2(200f, 536f), new Vector2(420f, 534f),
                new Vector2(540f, 540f), new Vector2(650f, 578f), new Vector2(820f, 620f), new Vector2(1150f, 680f), new Vector2(1526f, 718f));
            Roads.Add(de);
            // the river road down the Tawe's east bank to the docks
            var rr = Plain("Heol Glan-yr-Afon", 7f, false, new Vector2(596f, -4f), new Vector2(594f, -150f), new Vector2(596f, -380f), new Vector2(612f, -520f),
                new Vector2(640f, -700f), new Vector2(700f, -860f), new Vector2(820f, -980f), new Vector2(1000f, -1040f), new Vector2(1250f, -1060f));
            Roads.Add(rr);
            // the farm lane off the dual carriageway, and the quarry's haul road
            Roads.Add(Plain("Lôn Pant-y-Fedwen", 5.2f, false, new Vector2(840f, 640f), new Vector2(860f, 720f), new Vector2(880f, 820f), WorldTerrain.FarmYard + new Vector2(-10f, -40f)));
            Roads.Add(Plain("Heol y Chwarel", 6f, false, WorldTerrain.FarmYard + new Vector2(40f, 0f), new Vector2(1010f, 960f), new Vector2(1060f, 1010f),
                WorldTerrain.Quarry + new Vector2(-200f, -170f), WorldTerrain.Quarry + new Vector2(-80f, -70f), WorldTerrain.Quarry + new Vector2(-30f, -30f)));
            // the forestry track up to the plantation on the moor
            Roads.Add(Plain("Lôn y Goedwig", 4.6f, false, new Vector2(-1082f, 648f), new Vector2(-1100f, 760f), new Vector2(-1160f, 880f), new Vector2(-1170f, 985f)));
            foreach (var r in Roads)
                for (int i = 0; i < r.pts.Count; i++) { r.prof.Add(0f); r.bridge.Add(false); }
        }

        // ------------------------------------------------------------------ profiles and carving
        public static void Profiles()
        {
            foreach (var r in Roads)
            {
                int n = r.pts.Count;
                var raw = new float[n];
                for (int i = 0; i < n; i++)
                {
                    var p = r.pts[i];
                    raw[i] = WorldTerrain.GroundBeforeRoads(p.x, p.y);
                    float d = WorldWater.RiverDistance(p, out float water);
                    r.bridge[i] = d < WorldWater.HalfWidth + 9f;
                    if (r.bridge[i]) raw[i] = Mathf.Max(raw[i], water + 4.4f);
                    if (WorldTerrain.AtSea(p.x, p.y)) raw[i] = Mathf.Max(raw[i], 1.5f);
                }
                int win = r.dual ? 30 : 12;
                var sm = Smooth(raw, win);
                sm = Smooth(sm, win / 2);
                for (int i = 0; i < n; i++) if (r.bridge[i]) sm[i] = Mathf.Max(sm[i], raw[i]);
                sm = Smooth(sm, 4);
                for (int i = 0; i < n; i++) if (r.bridge[i]) sm[i] = Mathf.Max(sm[i], raw[i] - 0.2f);
                // pinned ends: Morriston's own road height at the joint, the pad height at a section's entry
                float dist = 0f;
                for (int i = 0; i < n; i++)
                {
                    if (i > 0) dist += Vector2.Distance(r.pts[i], r.pts[i - 1]);
                    if (!float.IsNaN(r.startH)) sm[i] = Mathf.Lerp(r.startH, sm[i], WorldTerrain.S01(dist / 36f));
                }
                dist = 0f;
                for (int i = n - 1; i >= 0; i--)
                {
                    if (i < n - 1) dist += Vector2.Distance(r.pts[i], r.pts[i + 1]);
                    if (!float.IsNaN(r.endH)) sm[i] = Mathf.Lerp(r.endH, sm[i], WorldTerrain.S01((dist - In) / 36f));
                }
                for (int i = 0; i < n; i++) r.prof[i] = sm[i];
            }
            // the roundabout sits at the dual carriageway's height where the arms meet
            RoundaboutY = (Roads.First(r => r.name.EndsWith("West")).prof.Last() + Roads.First(r => r.name.EndsWith("East")).prof[0]) * 0.5f;
            foreach (var r in Roads)
            {
                float d0 = Vector2.Distance(r.pts[0], Roundabout), d1 = Vector2.Distance(r.pts[r.pts.Count - 1], Roundabout);
                if (d0 > RoundaboutR + 4f && d1 > RoundaboutR + 4f) continue;
                float dist = 0f;
                if (d0 <= RoundaboutR + 4f)
                    for (int i = 0; i < r.pts.Count; i++) { if (i > 0) dist += Vector2.Distance(r.pts[i], r.pts[i - 1]); r.prof[i] = Mathf.Lerp(RoundaboutY, r.prof[i], WorldTerrain.S01(dist / 45f)); }
                dist = 0f;
                if (d1 <= RoundaboutR + 4f)
                    for (int i = r.pts.Count - 1; i >= 0; i--) { if (i < r.pts.Count - 1) dist += Vector2.Distance(r.pts[i], r.pts[i + 1]); r.prof[i] = Mathf.Lerp(RoundaboutY, r.prof[i], WorldTerrain.S01(dist / 45f)); }
            }
        }

        static float[] Smooth(float[] a, int k)
        {
            var o = new float[a.Length];
            for (int i = 0; i < a.Length; i++)
            {
                float s = 0f; int c = 0;
                for (int j = -k; j <= k; j++) { s += a[Mathf.Clamp(i + j, 0, a.Length - 1)]; c++; }
                o[i] = s / c;
            }
            return o;
        }

        /// <summary>Cuts and fills the terrain to every road (not under bridge decks), and paints verges.</summary>
        public static void Carve()
        {
            foreach (var r in Roads)
            {
                float half = r.Half, shoulder = r.dual ? 3.5f : 2.2f, fall = r.dual ? 14f : 9f;
                for (int i = 0; i < r.pts.Count - 1; i++)
                {
                    if (r.bridge[i] && r.bridge[i + 1]) continue;
                    Vector2 a = r.pts[i], b = r.pts[i + 1];
                    float ha = r.prof[i], hb = r.prof[i + 1];
                    float reach = half + shoulder + fall;
                    var bounds = new Rect(Mathf.Min(a.x, b.x) - reach, Mathf.Min(a.y, b.y) - reach, Mathf.Abs(a.x - b.x) + reach * 2f, Mathf.Abs(a.y - b.y) + reach * 2f);
                    WorldTerrain.Modify(bounds, p =>
                    {
                        float d = OsmData.SegDist(p, a, b, out float t);
                        if (d > reach) return (0f, 0f);
                        float target = Mathf.Lerp(ha, hb, t) - 0.04f;
                        float w = d <= half + shoulder ? 1f : 1f - WorldTerrain.S01((d - half - shoulder) / fall);
                        return (target, w);
                    });
                }
            }
            // the roundabout: a level disc
            WorldTerrain.Modify(new Rect(Roundabout.x - 50f, Roundabout.y - 50f, 100f, 100f), p =>
            {
                float d = Vector2.Distance(p, Roundabout);
                float target = RoundaboutY - 0.04f + (d < RoundaboutIsland - 1f ? 0.25f : 0f);
                return (target, d <= RoundaboutR + 3f ? 1f : 1f - WorldTerrain.S01((d - RoundaboutR - 3f) / 14f));
            });
        }

        public static void PaintVerges()
        {
            foreach (var r in Roads)
            {
                float half = r.Half;
                for (int i = 0; i < r.pts.Count - 1; i++)
                {
                    Vector2 a = r.pts[i], b = r.pts[i + 1];
                    float reach = half + 4f;
                    var bounds = new Rect(Mathf.Min(a.x, b.x) - reach, Mathf.Min(a.y, b.y) - reach, Mathf.Abs(a.x - b.x) + reach * 2f, Mathf.Abs(a.y - b.y) + reach * 2f);
                    // gravel and mud right at the road's edge, where tyres and rain wore the grass away
                    WorldTerrain.Paint(bounds, WorldTerrain.L.Gravel, p => { float d = OsmData.SegDist(p, a, b, out _); return d < half + 0.9f ? 0.9f : 0f; });
                    WorldTerrain.Paint(bounds, WorldTerrain.L.Mud, p => { float d = OsmData.SegDist(p, a, b, out _); return d >= half + 0.9f && d < half + 2.2f ? 0.35f * Mathf.PerlinNoise(p.x * 0.3f, p.y * 0.3f) : 0f; });
                }
            }
            WorldTerrain.Paint(new Rect(Roundabout.x - 30f, Roundabout.y - 30f, 60f, 60f), WorldTerrain.L.Grass, p => Vector2.Distance(p, Roundabout) < RoundaboutIsland - 0.5f ? 1f : 0f);
        }

        /// <summary>Nearest road sample to a point (any world road).</summary>
        public static float Nearest(Vector2 p, out WRoad road, out int index)
        {
            road = null; index = 0; float best = float.MaxValue;
            foreach (var r in Roads)
                for (int i = 0; i < r.pts.Count; i += 2)
                {
                    float d = (r.pts[i] - p).sqrMagnitude;
                    if (d < best) { best = d; road = r; index = i; }
                }
            return Mathf.Sqrt(best);
        }

        /// <summary>True if the point is on or right beside any world road (or the roundabout).</summary>
        public static bool OnRoad(Vector2 p, float margin)
        {
            if (Vector2.Distance(p, Roundabout) < RoundaboutR + margin) return true;
            foreach (var r in Roads)
            {
                float lim = r.Half + margin;
                for (int i = 0; i < r.pts.Count - 1; i++)
                {
                    if ((r.pts[i] - p).sqrMagnitude > (lim + 4f) * (lim + 4f)) continue;
                    if (OsmData.SegDist(p, r.pts[i], r.pts[i + 1], out _) < lim) return true;
                }
            }
            return false;
        }

        // ------------------------------------------------------------------ meshes
        public static void BuildMeshes(Transform roadsRoot, Transform structures)
        {
            var asphalt = MaterialLibrary.Toon(new Color(0.36f, 0.355f, 0.35f), 0f);
            var kerb = MaterialLibrary.Toon(new Color(0.55f, 0.55f, 0.52f), 0f);
            var white = MaterialLibrary.Toon(new Color(0.85f, 0.85f, 0.82f), 0f);
            var yellow = MaterialLibrary.Toon(new Color(0.85f, 0.72f, 0.2f), 0f);
            var stud = MaterialLibrary.Toon(new Color(0.95f, 0.92f, 0.8f), 0f, 0.6f, 0.35f);
            var temp = new GameObject("WorldRoadsTemp").transform;
            foreach (var r in Roads)
            {
                var go = new GameObject("Road - " + r.name);
                go.transform.SetParent(temp, false);
                go.isStatic = true;
                r.root = go.transform;
                var mesh = r.dual ? DualStrip(r) : SingleStrip(r);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterials = new[] { asphalt, kerb };
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                var lines = Markings(r);
                if (lines != null)
                {
                    var lg = new GameObject("Markings");
                    lg.transform.SetParent(go.transform, false);
                    lg.AddComponent<MeshFilter>().sharedMesh = lines;
                    var lr = lg.AddComponent<MeshRenderer>();
                    lr.sharedMaterials = new[] { white, yellow };
                    lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
                CatsEyes(r, go.transform, stud);
            }
            BuildRoundabout(temp, asphalt, kerb, white);
            MeshCombiner.Context = "Roads";
            MeshCombiner.CombineEachChild(temp);
            MeshCombiner.Context = "Buildings";
            foreach (var mf in temp.GetComponentsInChildren<MeshFilter>())
                if (mf.sharedMesh && !mf.GetComponent<Collider>() && mf.sharedMesh.vertexCount > 0) mf.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
            while (temp.childCount > 0) temp.GetChild(0).SetParent(roadsRoot, true);
            UnityEngine.Object.DestroyImmediate(temp.gameObject);
            Bridges(structures);
            Physics.SyncTransforms();
        }

        static Mesh SingleStrip(WRoad r)
        {
            float h = r.Half;
            // edge strip | carriageway | edge strip
            float[] xs = { -h - 0.3f, -h, h, h + 0.3f };
            float[] ys = { 0.07f, 0f, 0f, 0.07f };
            int[] sub = { 1, 0, 1 };
            return Strip(r, xs, ys, sub, "Road_" + r.name);
        }

        static Mesh DualStrip(WRoad r)
        {
            float h = r.Half;
            // verge strip | carriageway | central reservation (raised concrete) | carriageway | verge strip
            float[] xs = { -h - 0.35f, -h, -1.2f, -1.2f, 1.2f, 1.2f, h, h + 0.35f };
            float[] ys = { 0.08f, 0f, 0f, 0.14f, 0.14f, 0f, 0f, 0.08f };
            int[] sub = { 1, 0, 1, 1, 1, 0, 1 };
            return Strip(r, xs, ys, sub, "Road_" + r.name);
        }

        static Mesh Strip(WRoad r, float[] xs, float[] ys, int[] sub, string name)
        {
            int n = r.pts.Count, k = xs.Length;
            var verts = new List<Vector3>(n * k);
            var uvs = new List<Vector2>(n * k);
            var t0 = new List<int>(); var t1 = new List<int>();
            float dist = 0f;
            for (int i = 0; i < n; i++)
            {
                if (i > 0) dist += Vector2.Distance(r.pts[i], r.pts[i - 1]);
                Vector2 nrm = r.Normal(i);
                for (int j = 0; j < k; j++)
                {
                    Vector2 p = r.pts[i] + nrm * xs[j];
                    float y = r.bridge[i] ? r.prof[i] : Mathf.Max(WorldTerrain.Height(p.x, p.y), r.prof[i] - 0.05f);
                    verts.Add(new Vector3(p.x, y + r.yOff + ys[j], p.y));
                    uvs.Add(new Vector2((xs[j] + r.Half) / r.width, dist / 6f));
                }
                if (i == 0) continue;
                int b0 = (i - 1) * k, b1 = i * k;
                for (int j = 0; j < k - 1; j++)
                {
                    var t = sub[j] == 0 ? t0 : t1;
                    t.Add(b0 + j); t.Add(b0 + j + 1); t.Add(b1 + j);
                    t.Add(b0 + j + 1); t.Add(b1 + j + 1); t.Add(b1 + j);
                }
            }
            var m = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32, subMeshCount = 2 };
            m.SetVertices(verts); m.SetUVs(0, uvs);
            m.SetTriangles(t0, 0); m.SetTriangles(t1, 1);
            m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }

        /// <summary>UK markings: dashed centre line, solid edge lines; lane lines on the dual carriageway.</summary>
        static Mesh Markings(WRoad r)
        {
            var v = new List<Vector3>(); var white = new List<int>(); var yellow = new List<int>();
            float acc = 0f, h = r.Half;
            for (int i = 1; i < r.pts.Count; i++)
            {
                acc += Vector2.Distance(r.pts[i], r.pts[i - 1]);
                bool dash = (acc % 9f) < 4f;
                if (r.dual)
                {
                    foreach (float s in new[] { -1f, 1f })
                    {
                        if (dash) Line(v, white, r, i, s * (1.2f + 0.3f + 3.65f), 0.06f);
                        Line(v, white, r, i, s * (1.2f + 0.35f), 0.08f);          // hard edge by the reservation
                        Line(v, white, r, i, s * (h - 0.45f), 0.1f);              // edge line
                    }
                }
                else
                {
                    if (dash) Line(v, white, r, i, 0f, 0.07f);
                    Line(v, white, r, i, -h + 0.35f, 0.06f);
                    Line(v, white, r, i, h - 0.35f, 0.06f);
                }
            }
            if (v.Count == 0) return null;
            var m = new Mesh { name = "Lines_" + r.name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32, subMeshCount = 2 };
            m.SetVertices(v); m.SetTriangles(white, 0); m.SetTriangles(yellow, 1);
            m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }

        static void Line(List<Vector3> v, List<int> t, WRoad r, int i, float off, float halfW)
        {
            Vector2 pn = r.Normal(i - 1), nn = r.Normal(i);
            Vector2 a = r.pts[i - 1] + pn * off, b = r.pts[i] + nn * off;
            float ya = (r.bridge[i - 1] ? r.prof[i - 1] : Mathf.Max(WorldTerrain.Height(a.x, a.y), r.prof[i - 1] - 0.05f)) + r.yOff + 0.012f;
            float yb = (r.bridge[i] ? r.prof[i] : Mathf.Max(WorldTerrain.Height(b.x, b.y), r.prof[i] - 0.05f)) + r.yOff + 0.012f;
            int s = v.Count;
            v.Add(new Vector3(a.x - pn.x * halfW, ya, a.y - pn.y * halfW));
            v.Add(new Vector3(a.x + pn.x * halfW, ya, a.y + pn.y * halfW));
            v.Add(new Vector3(b.x - nn.x * halfW, yb, b.y - nn.y * halfW));
            v.Add(new Vector3(b.x + nn.x * halfW, yb, b.y + nn.y * halfW));
            t.Add(s); t.Add(s + 2); t.Add(s + 1); t.Add(s + 1); t.Add(s + 2); t.Add(s + 3);
        }

        /// <summary>Cat's eyes: small reflective studs down the centre line every 18 m (lane lines on the dual carriageway).</summary>
        static void CatsEyes(WRoad r, Transform parent, Material mat)
        {
            if (r.width < 7f) return;
            var holder = new GameObject("CatsEyes").transform;
            holder.SetParent(parent, false);
            float acc = 0f;
            for (int i = 1; i < r.pts.Count; i++)
            {
                acc += Vector2.Distance(r.pts[i], r.pts[i - 1]);
                if (acc % 18f >= 2f) continue;
                var nrm = r.Normal(i);
                foreach (float off in r.dual ? new[] { -1.2f - 0.3f - 3.65f, 1.2f + 0.3f + 3.65f } : new[] { 0f })
                {
                    Vector2 p = r.pts[i] + nrm * off + r.Dir(i) * 6.5f;
                    float y = r.SurfaceY(i) + 0.012f;
                    ModelBuilder.Box(holder, "CatsEye", new Vector3(p.x, y + 0.012f, p.y), new Vector3(0.11f, 0.025f, 0.16f), mat, new Vector3(0f, Mathf.Atan2(r.Dir(i).x, r.Dir(i).y) * Mathf.Rad2Deg, 0f), 0.006f);
                }
            }
        }

        static void BuildRoundabout(Transform parent, Material asphalt, Material kerb, Material white)
        {
            // the ring as a closed road around the island
            var ring = new WRoad { name = "Cylchfan Cwm Tawe", width = RoundaboutR - RoundaboutIsland, yOff = 0.11f };
            float mid = (RoundaboutR + RoundaboutIsland) * 0.5f;
            for (int i = 0; i <= 72; i++)
            {
                float a = i / 72f * Mathf.PI * 2f;
                ring.pts.Add(Roundabout + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * mid);
                ring.prof.Add(RoundaboutY); ring.bridge.Add(false);
            }
            var go = new GameObject("Road - " + ring.name);
            go.transform.SetParent(parent, false);
            go.isStatic = true;
            float h = ring.Half;
            // inner kerb (island side) raised, outer edge flush
            go.AddComponent<MeshFilter>().sharedMesh = Strip(ring, new[] { -h - 0.3f, -h, h, h + 0.05f }, new[] { 0.16f, 0f, 0f, 0.02f }, new[] { 1, 0, 1 }, "Road_Roundabout");
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = new[] { asphalt, kerb };
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Roads.Add(ring);
        }

        // ------------------------------------------------------------------ bridges
        /// <summary>Concrete decks, parapets and piers wherever a road crosses the river.</summary>
        static void Bridges(Transform parent)
        {
            var concrete = new Color(0.58f, 0.57f, 0.54f);
            foreach (var r in Roads)
            {
                int i0 = -1;
                for (int i = 0; i <= r.pts.Count; i++)
                {
                    bool b = i < r.pts.Count && r.bridge[i];
                    if (b && i0 < 0) i0 = i;
                    if (!b && i0 >= 0)
                    {
                        int a = Mathf.Max(0, i0 - 3), z = Mathf.Min(r.pts.Count - 1, i + 2);
                        var root = new GameObject("Bridge - " + r.name).transform;
                        root.SetParent(parent, false);
                        Deck(r, a, z, root, concrete);
                        WorldBuilder.Combine(root);
                        i0 = -1;
                    }
                }
            }
        }

        static void Deck(WRoad r, int a, int z, Transform root, Color concrete)
        {
            // the deck reaches past the road's edge strips (0.3 m, 0.35 m on the dual carriageway) so the parapets stand
            // on the deck beside the road, not on its edge (map audit: 72 parapet pieces stood on the road mesh)
            float h = r.Half + (r.dual ? 0.35f : 0.3f) + 0.55f;
            // deck slab under the road: sides and soffit, 1.1 m deep
            var v = new List<Vector3>(); var t = new List<int>();
            for (int i = a; i <= z; i++)
            {
                Vector2 nrm = r.Normal(i);
                float y = r.SurfaceY(i) - 0.02f;
                Vector2 L = r.pts[i] - nrm * h, R = r.pts[i] + nrm * h;
                v.Add(new Vector3(L.x, y, L.y)); v.Add(new Vector3(L.x, y - 1.1f, L.y));
                v.Add(new Vector3(R.x, y - 1.1f, R.y)); v.Add(new Vector3(R.x, y, R.y));
                if (i == a) continue;
                int p = (i - a - 1) * 4, q = (i - a) * 4;
                for (int s = 0; s < 3; s++)
                {
                    t.Add(p + s); t.Add(q + s); t.Add(p + s + 1);
                    t.Add(p + s + 1); t.Add(q + s); t.Add(q + s + 1);
                }
            }
            var mesh = new Mesh { name = "BridgeDeck", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(v); mesh.SetTriangles(t, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            var deck = new GameObject("Foundation_Deck");
            deck.transform.SetParent(root, false);
            deck.AddComponent<MeshFilter>().sharedMesh = mesh;
            deck.AddComponent<MeshRenderer>().sharedMaterial = MaterialLibrary.Toon(concrete, 0f);
            // parapets: a 1.05 m concrete wall on each side, in 4 m pieces that follow the deck
            foreach (float side in new[] { -1f, 1f })
                for (int i = a; i < z; i += 2)
                {
                    int j = Mathf.Min(z, i + 2);
                    Vector2 p0 = r.pts[i] + r.Normal(i) * side * (h - 0.25f), p1 = r.pts[j] + r.Normal(j) * side * (h - 0.25f);
                    float y0 = r.SurfaceY(i), y1 = r.SurfaceY(j);
                    Vector3 c = new Vector3((p0.x + p1.x) * 0.5f, (y0 + y1) * 0.5f + 0.5f, (p0.y + p1.y) * 0.5f);
                    float len = Vector2.Distance(p0, p1) + 0.05f;
                    float yaw = Mathf.Atan2(p1.x - p0.x, p1.y - p0.y) * Mathf.Rad2Deg, pitch = -Mathf.Atan2(y1 - y0, len) * Mathf.Rad2Deg;
                    BuildKit.Solid(root, "Parapet", c, new Vector3(0.45f, 1.05f, len), concrete, 0.03f, new Vector3(pitch, yaw, 0f), 0f);
                }
            // piers where the river bed is well below the deck
            for (int i = a + 3; i < z - 2; i += 9)
            {
                Vector2 p = r.pts[i];
                float top = r.SurfaceY(i) - 1.1f, ground = WorldTerrain.Height(p.x, p.y);
                if (top - ground < 1.5f) continue;
                float yaw = Mathf.Atan2(r.Dir(i).x, r.Dir(i).y) * Mathf.Rad2Deg + 90f;
                BuildKit.Solid(root, "Pillar", new Vector3(p.x, (top + ground) * 0.5f - 0.5f, p.y), new Vector3(1.4f, top - ground + 1f, h * 2f - 1.5f), concrete * 0.92f, 0.05f, new Vector3(0f, yaw, 0f), 0f);
            }
        }
    }
}
