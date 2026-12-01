using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using UnityEngine;

namespace ZS
{
    /// <summary>
    /// The map audit (MAP009, ninth playtest items 17 and 18: "light poles in the middle of the road, I want the map
    /// bug-free, refined, ready to play"; "some textures glitch while walking"). Reads the loaded world, never the
    /// builders' data, so the same code runs in the editor tool (Zombie Survival/World/Map Audit, batch
    /// ZS.EditorTools.World.MapAuditTool.Batch) and in the PlayMode test (MapAuditTests).
    ///
    /// It counts and lists, with positions:
    /// - InCarriageway: anything standing on a carriageway (asphalt between the kerbs, a car park, a section's road)
    ///   between 0.15 and 3 m above it. Found from the vertical faces of every mesh, so merged meshes count too.
    ///   Markings, decals, manholes and drains are flat and never count.
    /// - BlocksCar: a collider standing on a carriageway in a car's band (0.25-1.9 m above the surface).
    /// - Floating / Buried: an outdoor object with no surface within 5 cm under its base, or sunk deep in the ground.
    /// - ZFight: two opaque surfaces of different meshes within 4 mm of each other at the same spot, a decal or
    ///   marking within 2 mm of what it lies on, or the same mesh drawn twice in the same place.
    /// - TerrainThroughRoad: the terrain within 3 cm of a road or pavement above it, or above it: the terrain's LOD
    ///   moves its surface by a few centimetres as you walk, so it shows through the road in patches that come and go.
    /// - ColliderNoMesh: a solid collider with no visible surface inside it (an invisible wall).
    /// - MeshNoCollider: a solid-looking upright surface between knee and head height, standing on the ground, with
    ///   no collider within 30 cm (a wall or post you walk through).
    /// Cases built on purpose (a roadblock, cones, parked wrecks) are listed apart as "deliberate" and not counted.
    /// </summary>
    public static class MapAudit
    {
        public enum Kind { InCarriageway, BlocksCar, Floating, Buried, ZFight, TerrainThroughRoad, ColliderNoMesh, MeshNoCollider }
        public static readonly int KindCount = System.Enum.GetValues(typeof(Kind)).Length;

        public struct Finding
        {
            public Kind kind;
            public string what;
            public Vector3 pos;
            public float value;
            public bool deliberate;
            public override string ToString() =>
                string.Format(CultureInfo.InvariantCulture, "{0,-18} ({1,8:0.0} {2,6:0.00} {3,8:0.0})  {4:0.000}  {5}{6}", kind, pos.x, pos.y, pos.z, value, what, deliberate ? "  [deliberate]" : "");
        }

        public sealed class Report
        {
            public readonly List<Finding> findings = new List<Finding>();
            public readonly StringBuilder notes = new StringBuilder();
            public int Count(Kind k) { int n = 0; foreach (var f in findings) if (f.kind == k && !f.deliberate) n++; return n; }
            public int Deliberate(Kind k) { int n = 0; foreach (var f in findings) if (f.kind == k && f.deliberate) n++; return n; }
            public IEnumerable<Finding> Of(Kind k) => findings.Where(f => f.kind == k);
            public string Summary()
            {
                var sb = new StringBuilder();
                for (int i = 0; i < KindCount; i++)
                    sb.Append($"{(Kind)i}={Count((Kind)i)}{(Deliberate((Kind)i) > 0 ? $" (+{Deliberate((Kind)i)} deliberate)" : "")}  ");
                return sb.ToString().TrimEnd();
            }
            public string Text(int maxPerKind = 3000)
            {
                var sb = new StringBuilder();
                sb.AppendLine("[MapAudit] " + Summary());
                sb.Append(notes);
                for (int i = 0; i < KindCount; i++)
                {
                    var k = (Kind)i;
                    var list = findings.Where(f => f.kind == k).OrderBy(f => f.deliberate).ThenBy(f => f.what, System.StringComparer.Ordinal).ToList();
                    sb.AppendLine($"== {k}: {Count(k)} (+{Deliberate(k)} deliberate)");
                    // by name first: what kind of object it is matters more than where
                    foreach (var g in list.GroupBy(f => Label(f.what) + (f.deliberate ? " [deliberate]" : "")).OrderByDescending(g => g.Count()).Take(60))
                        sb.AppendLine($"   {g.Count(),5} x {g.Key}");
                    foreach (var f in list.Take(maxPerKind)) sb.AppendLine("  " + f);
                    if (list.Count > maxPerKind) sb.AppendLine($"  ... {list.Count - maxPerKind} more");
                }
                return sb.ToString();
            }
        }

        /// <summary>The object's kind without its numbers and cell suffixes ("Road_SteelDark_12" -> "Road_SteelDark").</summary>
        public static string Label(string what)
        {
            int bar = what.IndexOf('|');
            string s = bar >= 0 ? what.Substring(0, bar).Trim() : what;
            int slash = s.LastIndexOf('/');
            string leaf = slash >= 0 ? s.Substring(slash + 1) : s;
            string parent = slash > 0 ? s.Substring(0, slash) : "";
            int ps = parent.LastIndexOf('/');
            parent = ps >= 0 ? parent.Substring(ps + 1) : parent;
            var t = new StringBuilder();
            foreach (char c in leaf) if (!char.IsDigit(c) && c != '(' && c != ')' && c != ' ') t.Append(c);
            var r = t.ToString().TrimEnd('_', '-');
            return (parent.Length > 0 ? StripDigits(parent) + "/" : "") + r;
        }
        static string StripDigits(string s) { var t = new StringBuilder(); foreach (char c in s) if (!char.IsDigit(c) && c != '(' && c != ')' && c != ' ') t.Append(c); return t.ToString().TrimEnd('_', '-'); }

        // ================================================================== surfaces
        public enum Cls { None, Carriageway, Pavement, Overlay, Vegetation, Water, Glass, Solid }

        struct Tri { public Vector3 a, b, c, n; }

        sealed class R
        {
            public Renderer r;
            public int id;
            public Mesh mesh;
            public Cls cls;
            public bool vehicle, readable, deliberate, building;
            public string path, mat;
            public Bounds b;
            public Transform root;         // the object it belongs to (LOD group, prefab root, or itself)
            public Dictionary<long, List<Tri>> grid;   // 4 m cells of the horizontal triangles, lazily
            public Dictionary<long, List<Tri>> gridAll;
        }

        const float Cell = 32f, TriCell = 4f;
        static long Key(int x, int z) => ((long)x << 32) ^ (uint)z;


        static List<R> rs;
        static Dictionary<long, List<R>> hash;
        static Dictionary<Renderer, R> byRenderer;
        static Terrain[] terrains;

        static string Lower(string s) => s == null ? "" : s.ToLowerInvariant();

        static bool Any(string s, params string[] keys) { foreach (var k in keys) if (s.Contains(k)) return true; return false; }

        /// <summary>What a renderer's surface is, from its material and object names.</summary>
        public static Cls Classify(Renderer r, out string mat)
        {
            var m = r.sharedMaterial;
            mat = m ? m.name.Replace(" (Instance)", "") : "";
            string mn = Lower(mat), gn = Lower(r.gameObject.name);
            string pn = r.transform.parent ? Lower(r.transform.parent.name) : "";
            if (m && m.renderQueue >= 2900) return Any(mn, "glass", "window") ? Cls.Glass : Cls.Overlay;
            if (Any(mn, "water", "sea_", "river") || Any(gn, "water_")) return Cls.Water;
            if (Any(mn, "glass")) return Cls.Glass;
            if (Any(mn, "dress_", "decal", "roadpaint", "road_paint", "marking", "puddle", "grime", "blood", "graffiti", "poster", "paint_line", "catseye", "cats_eye", "glow", "pool_")
                || Any(gn, "dress_", "decal", "roadpaint", "marking", "graffiti", "catseye", "markings", "_lines", "edgeline", "tgt_line", "def_line", "ctrl_line"))
                return Cls.Overlay;
            if (Any(mn, "leaf", "leaves", "foliage", "grass", "reed", "fern", "bracken", "bush", "shrub", "hedge", "twig", "ivy", "flower", "moss", "crown", "canopy", "birch", "willow", "alder", "conifer", "pine", "oak", "bark")
                || Any(gn, "reed", "tree", "grass", "bush", "shrub", "hedge", "ivy", "twig", "foliage", "forestchunk", "carr"))
                return Cls.Vegetation;
            if (mn.StartsWith("ground_") || gn.StartsWith("ground_") || Any(mn, "kerb", "pavement", "paving", "flag", "granite_tile", "footway") || Any(gn, "kerb", "pavement", "footway", "doorstep"))
                return Cls.Pavement;
            string anc = Ancestors(r.transform);
            if (Any(gn + " " + pn, "carpark", "car_park", "parkground", "yardground", "yard", "forecourt", "plaza", "square", "interchange", "lanes", "pitch", "apron", "quay")
                && Any(mn, "asphalt", "tarmac", "concrete", "toonvc")) return Cls.Pavement;
            bool roadName = gn.StartsWith("road_") || gn == "road" || pn == "roads" || pn.StartsWith("road_") || gn == "asphalt" || anc.Contains("/roads/") || anc.Contains("/streets/");
            if (Any(mn, "asphalt", "tarmac", "bitumen") || (roadName && !Any(mn, "concrete", "steel", "sign", "wood", "plank", "yellow", "white", "red", "kerb", "paint", "line", "metal", "brick", "stone", "rust", "grey", "dark", "pool", "glass", "lamp")))
                return Any(gn + " " + pn + anc, "roadclosed", "barrier", "bridge", "deck") ? Cls.Solid : Cls.Carriageway;
            return Cls.Solid;
        }

        /// <summary>"/world/roads/road_x/_combined/" for a renderer: every ancestor's name, lower case.</summary>
        static string Ancestors(Transform t)
        {
            var sb = new StringBuilder("/");
            var list = new List<string>();
            for (var p = t.parent; p; p = p.parent) list.Add(Lower(p.name));
            for (int i = list.Count - 1; i >= 0; i--) sb.Append(list[i]).Append('/');
            return sb.ToString();
        }

        static bool IsVehicle(Transform t)
        {
            var mr = t.GetComponent<Renderer>();
            if (mr && mr.sharedMaterial)
            {
                string m = Lower(mr.sharedMaterial.name);
                // the vehicles stream's car materials, merged into a section's props ("W_paint_Worn", "BusSingle_...")
                if (Any(m, "_wreck", "_burnt", "carpaint", "car_paint", "cockpit", "bussingle", "busdouble", "wagon_")) return true;
                if ((m.StartsWith("w_") || m.StartsWith("e_")) && Any(m, "_worn", "_good")) return true;
            }
            for (var p = t; p; p = p.parent)
            {
                if (p.gameObject.layer == Layers.Vehicle || p.GetComponent<Vehicle>()) return true;
                string n = Lower(p.name);
                if (n.StartsWith("car_") || n.StartsWith("car ") || n.StartsWith("wreck") || n.Contains("parkedcar") || n.Contains("writeoff") || n.Contains("write-off")
                    || n.StartsWith("van_") || n.StartsWith("bus_") || n.Contains("caravan") || n.StartsWith("veh_") || n.StartsWith("vehicle_") || n == "vehicles"
                    || n == "cars" || n.Contains("livingvan") || n.StartsWith("truck") || n.Contains("militarytruck") || n.Contains("fireengine") || n.Contains("policecar")) return true;
            }
            return false;
        }

        /// <summary>Things built to stand in a road on purpose: roadblocks, roadworks, cones, police lines.</summary>
        static bool IsDeliberate(string path)
        {
            string s = Lower(path);
            return Any(s, "roadblock", "roadwork", "cone", "barrier", "heras", "barricade", "sandbag", "policetape", "police_tape", "tape", "roadclosed", "diversion",
                "cordon", "checkpoint", "skip", "rubble", "burn", "debris", "litter", "bag", "luggage", "suitcase", "body", "corpse", "trolley", "wheelchair", "pallet",
                "tyre", "tire", "zombie", "loot", "spawn", "pump_hose", "chaptereight", "chapter_eight", "roadworks");
        }

        static Transform RootOf(Transform t)
        {
            Transform best = t;
            for (var p = t; p; p = p.parent)
            {
                if (p.GetComponent<LODGroup>()) { best = p; break; }
                string n = p.name;
                if (n == "Props" || n == "World" || n.StartsWith("Region_") || n == "Buildings" || n == "Roads" || n == "Dressing" || n == "Decals" || n == "Vegetation") break;
                // a group node (many children) is a container, not an object
                if (p != t && p.childCount > 12) break;
                best = p;
            }
            return best;
        }

        static string PathOf(Transform t, int depth = 4)
        {
            var parts = new List<string>();
            for (var p = t; p && parts.Count < depth; p = p.parent) parts.Add(p.name);
            parts.Reverse();
            return string.Join("/", parts);
        }

        static void Collect()
        {
            rs = new List<R>();
            hash = new Dictionary<long, List<R>>();
            byRenderer = new Dictionary<Renderer, R>();
            terrains = Terrain.activeTerrains;
            var lod0 = new Dictionary<LODGroup, HashSet<Renderer>>();
            foreach (var mr in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (!mr.enabled || !mr.gameObject.activeInHierarchy) continue;
                int layer = mr.gameObject.layer;
                if (layer == Layers.Player || layer == Layers.Zombie || layer == Layers.Ragdoll || layer == 5 /* UI */) continue;
                var mf = mr.GetComponent<MeshFilter>();
                if (!mf || !mf.sharedMesh) continue;
                // the first-person rig, the menu and the sky never count
                if (mr.GetComponentInParent<Camera>()) continue;
                string n = mr.name;
                if (n.EndsWith("_LOD1") || n.EndsWith("_LOD2")) continue;   // judge an object by its near detail
                var lg = mr.GetComponentInParent<LODGroup>();
                if (lg)
                {
                    // only LOD0's renderers
                    if (!lod0.TryGetValue(lg, out var set))
                    {
                        var lods = lg.GetLODs();
                        lod0[lg] = set = lods.Length > 1 ? new HashSet<Renderer>(lods[0].renderers.Where(x => x)) : null;
                    }
                    if (set != null && !set.Contains(mr)) continue;
                }
                var e = new R { r = mr, id = rs.Count, mesh = mf.sharedMesh, b = mr.bounds };
                e.cls = Classify(mr, out e.mat);
                e.readable = e.mesh.isReadable;
                e.vehicle = IsVehicle(mr.transform);
                e.root = RootOf(mr.transform);
                e.path = PathOf(mr.transform);
                var full = PathOf(mr.transform, 12);
                e.deliberate = IsDeliberate(full);
                e.building = full.Contains("Buildings/");
                rs.Add(e);
                byRenderer[mr] = e;
                var b = e.b;
                int x0 = Mathf.FloorToInt(b.min.x / Cell), x1 = Mathf.FloorToInt(b.max.x / Cell), z0 = Mathf.FloorToInt(b.min.z / Cell), z1 = Mathf.FloorToInt(b.max.z / Cell);
                if ((x1 - x0 + 1) * (z1 - z0 + 1) > 4096) continue;   // the sea plane and sky: not a surface anything stands on
                for (int x = x0; x <= x1; x++)
                    for (int z = z0; z <= z1; z++)
                    {
                        long k = Key(x, z);
                        if (!hash.TryGetValue(k, out var l)) hash[k] = l = new List<R>();
                        l.Add(e);
                    }
            }
        }

        /// <summary>The renderer's triangles in world space (not cached: the world has millions).</summary>
        static List<Tri> Tris(R e)
        {
            var tris = new List<Tri>();
            if (!e.readable) return tris;
            var v = e.mesh.vertices;
            var m = e.r.localToWorldMatrix;
            var w = new Vector3[v.Length];
            for (int i = 0; i < v.Length; i++) w[i] = m.MultiplyPoint3x4(v[i]);
            for (int s = 0; s < e.mesh.subMeshCount; s++)
            {
                if (e.mesh.GetTopology(s) != MeshTopology.Triangles) continue;
                var t = e.mesh.GetTriangles(s);
                for (int i = 0; i + 2 < t.Length; i += 3)
                {
                    Vector3 a = w[t[i]], b = w[t[i + 1]], c = w[t[i + 2]];
                    var n = Vector3.Cross(b - a, c - a);
                    float l = n.magnitude;
                    if (l < 1e-6f) continue;
                    tris.Add(new Tri { a = a, b = b, c = c, n = n / l });
                }
            }
            return tris;
        }

        /// <summary>Cached grids are dropped when they pass this many triangles (the PC is shared; the first run paged
        /// at 10 GB).</summary>
        const long GridBudget = 4000000;
        static long cached;

        static void Spend(long n)
        {
            cached += n;
            if (cached <= GridBudget) return;
            foreach (var r in rs) { r.grid = null; r.gridAll = null; }
            cached = n;
        }

        static Dictionary<long, List<Tri>> Grid(R e, bool all)
        {
            var g = all ? e.gridAll : e.grid;
            if (g != null) return g;
            g = new Dictionary<long, List<Tri>>();
            foreach (var t in Tris(e))
            {
                if (!all && Mathf.Abs(t.n.y) < 0.5f) continue;
                float xmin = Mathf.Min(t.a.x, Mathf.Min(t.b.x, t.c.x)), xmax = Mathf.Max(t.a.x, Mathf.Max(t.b.x, t.c.x));
                float zmin = Mathf.Min(t.a.z, Mathf.Min(t.b.z, t.c.z)), zmax = Mathf.Max(t.a.z, Mathf.Max(t.b.z, t.c.z));
                int x0 = Mathf.FloorToInt(xmin / TriCell), x1 = Mathf.FloorToInt(xmax / TriCell), z0 = Mathf.FloorToInt(zmin / TriCell), z1 = Mathf.FloorToInt(zmax / TriCell);
                if ((x1 - x0 + 1) * (z1 - z0 + 1) > 2500) continue;
                for (int x = x0; x <= x1; x++)
                    for (int z = z0; z <= z1; z++)
                    {
                        long k = Key(x, z);
                        if (!g.TryGetValue(k, out var l)) g[k] = l = new List<Tri>();
                        l.Add(t);
                    }
            }
            long count = 0; foreach (var kv in g) count += kv.Value.Count;
            Spend(count);
            if (all) e.gridAll = g; else e.grid = g;
            return g;
        }

        /// <summary>Height of triangle t at (x, z), if (x, z) lies over it.</summary>
        static bool HeightOn(Tri t, float x, float z, out float y)
        {
            y = 0f;
            float d = (t.b.z - t.c.z) * (t.a.x - t.c.x) + (t.c.x - t.b.x) * (t.a.z - t.c.z);
            if (Mathf.Abs(d) < 1e-9f) return false;
            float l1 = ((t.b.z - t.c.z) * (x - t.c.x) + (t.c.x - t.b.x) * (z - t.c.z)) / d;
            float l2 = ((t.c.z - t.a.z) * (x - t.c.x) + (t.a.x - t.c.x) * (z - t.c.z)) / d;
            float l3 = 1f - l1 - l2;
            const float e = -1e-4f;
            if (l1 < e || l2 < e || l3 < e) return false;
            y = l1 * t.a.y + l2 * t.b.y + l3 * t.c.y;
            return true;
        }

        static float TerrainY(float x, float z, out bool has)
        {
            has = false;
            if (terrains == null) return float.NegativeInfinity;
            foreach (var t in terrains)
            {
                if (!t || !t.terrainData) continue;
                var p = t.transform.position; var s = t.terrainData.size;
                if (x < p.x || z < p.z || x > p.x + s.x || z > p.z + s.z) continue;
                has = true;
                return t.SampleHeight(new Vector3(x, 0f, z)) + p.y;
            }
            return float.NegativeInfinity;
        }

        /// <summary>
        /// The highest surface at (x, z) not above yMax: any renderer's upward face (overlays, vegetation, water and
        /// glass skipped; the excluded object's own renderers skipped) or the terrain. cls says what it is.
        /// </summary>
        static float Top(float x, float z, float yMax, Transform exclude, out Cls cls, out R who, bool useTerrain = true)
        {
            float best = float.NegativeInfinity; cls = Cls.None; who = null;
            if (useTerrain)
            {
                float ty = TerrainY(x, z, out bool has);
                if (has && ty <= yMax) { best = ty; cls = Cls.None; }
            }
            if (!hash.TryGetValue(Key(Mathf.FloorToInt(x / Cell), Mathf.FloorToInt(z / Cell)), out var list)) return best;
            foreach (var e in list)
            {
                if (e.cls == Cls.Overlay || e.cls == Cls.Vegetation || e.cls == Cls.Water || e.cls == Cls.Glass) continue;
                var b = e.b;
                if (x < b.min.x || x > b.max.x || z < b.min.z || z > b.max.z || b.min.y > yMax || b.max.y <= best) continue;
                // an object's own parts are not its ground, but a road or pavement merged under the same holder (a
                // section's "Road" node holds its asphalt and its lamp posts) always is
                if (exclude && e.cls != Cls.Carriageway && e.cls != Cls.Pavement && e.r.transform.IsChildOf(exclude)) continue;
                if (!e.readable)
                {
                    // an unreadable model (an imported prop): its bounds' top stands in for its surface
                    if (e.vehicle) continue;
                    if (b.max.y <= yMax && b.max.y > best && x > b.min.x + b.extents.x * 0.3f && x < b.max.x - b.extents.x * 0.3f && z > b.min.z + b.extents.z * 0.3f && z < b.max.z - b.extents.z * 0.3f)
                    { best = b.max.y; cls = e.cls; who = e; }
                    continue;
                }
                if (!Grid(e, false).TryGetValue(Key(Mathf.FloorToInt(x / TriCell), Mathf.FloorToInt(z / TriCell)), out var tl)) continue;
                foreach (var t in tl)
                {
                    if (t.n.y < 0.5f) continue;
                    if (HeightOn(t, x, z, out float y) && y <= yMax && y > best) { best = y; cls = e.cls; who = e; }
                }
            }
            return best;
        }

        // ================================================================== the audit
        /// <summary>Which checks to run: the roads alone take a minute or two, the whole audit several.</summary>
        [System.Flags] public enum Pass { Roads = 1, Floating = 2, ZFight = 4, Colliders = 8, All = 15 }

        public static Report Run(float zfightStep = 1f) => Run(Pass.All, zfightStep);

        public static Report Run(Pass passes, float zfightStep = 1f)
        {
            var rep = new Report();
            var t0 = Time.realtimeSinceStartup;
            Physics.SyncTransforms();
            Collect();
            var census = rs.GroupBy(e => e.cls).Select(g => $"{g.Key} {g.Count()}");
            rep.notes.AppendLine($"renderers: {rs.Count} ({string.Join(", ", census)}), unreadable {rs.Count(e => !e.readable)}, terrains {terrains.Length}");
            foreach (var g in rs.Where(e => e.cls == Cls.Carriageway).GroupBy(e => e.mat + " @ " + Label(e.path)).OrderByDescending(g => g.Count()).Take(30))
                rep.notes.AppendLine($"   carriageway: {g.Count(),4} x {g.Key}");
            // spatial order, so the cached grids of neighbours are reused before the budget drops them
            rs.Sort((a, b) =>
            {
                int ax = Mathf.FloorToInt(a.b.center.x / 128f), bx = Mathf.FloorToInt(b.b.center.x / 128f);
                if (ax != bx) return ax.CompareTo(bx);
                return Mathf.FloorToInt(a.b.center.z / 128f).CompareTo(Mathf.FloorToInt(b.b.center.z / 128f));
            });
            cached = 0;
            BuildCarGrid();
            Debug.Log($"[MapAudit] collected {rs.Count} renderers in {Time.realtimeSinceStartup - t0:0.0}s");
            if ((passes & Pass.Roads) != 0) Carriageway(rep);
            { var msg = $"carriageway pass {Time.realtimeSinceStartup - t0:0.0}s, {rep.findings.Count} findings"; rep.notes.AppendLine(msg); Debug.Log("[MapAudit] " + msg); }
            if ((passes & Pass.Floating) != 0) FloatingAndBuried(rep);
            { var msg = $"floating pass {Time.realtimeSinceStartup - t0:0.0}s, {rep.findings.Count} findings"; rep.notes.AppendLine(msg); Debug.Log("[MapAudit] " + msg); }
            if ((passes & Pass.ZFight) != 0) ZFight(rep, zfightStep);
            { var msg = $"z-fight pass {Time.realtimeSinceStartup - t0:0.0}s, {rep.findings.Count} findings"; rep.notes.AppendLine(msg); Debug.Log("[MapAudit] " + msg); }
            if ((passes & Pass.Colliders) != 0) Colliders(rep);
            { var msg = $"collider pass {Time.realtimeSinceStartup - t0:0.0}s, {rep.findings.Count} findings"; rep.notes.AppendLine(msg); Debug.Log("[MapAudit] " + msg); }
            rs = null; hash = null; byRenderer = null; carGrid = null;
            return rep;
        }

        static string Where(R e, Vector3 p) => e.path + " | " + e.mat;

        // ------------------------------------------------------------------ 1. the carriageway
        static void Carriageway(Report rep)
        {
            var seen = new HashSet<string>();
            foreach (var e in rs)
            {
                if (e.vehicle || e.cls == Cls.Carriageway || e.cls == Cls.Pavement || e.cls == Cls.Overlay || e.cls == Cls.Water) continue;
                if (e.b.size.y < 0.15f) continue;
                // building shells stand on footprints the builders keep off the streets; their tens of thousands of
                // faces per house cost minutes here (the collider pass still sees a building in the road)
                if (e.building && e.readable && e.mesh.vertexCount > 4000) continue;
                if (Ancestors(e.r.transform).Contains("/furniture/")) continue;
                // only near a carriageway
                if (!NearCarriageway(e.b)) continue;
                var samples = new List<Vector3>();
                if (e.readable)
                {
                    foreach (var t in Tris(e))
                    {
                        if (Mathf.Abs(t.n.y) > 0.35f) continue;
                        if (!carGrid.ContainsKey(Key(Mathf.FloorToInt(t.a.x / TriCell), Mathf.FloorToInt(t.a.z / TriCell)))
                            && !carGrid.ContainsKey(Key(Mathf.FloorToInt(t.b.x / TriCell), Mathf.FloorToInt(t.b.z / TriCell)))
                            && !carGrid.ContainsKey(Key(Mathf.FloorToInt(t.c.x / TriCell), Mathf.FloorToInt(t.c.z / TriCell)))) continue;
                        // 5 cm behind the face, inside the object: a wall whose face stands exactly on the asphalt's
                        // edge (a bridge parapet over its own deck) is beside the road; a post in the road is in it
                        var back = new Vector3(-t.n.x, 0f, -t.n.z);
                        back = back.sqrMagnitude > 1e-6f ? back.normalized * 0.05f : Vector3.zero;
                        samples.Add((t.a + t.b + t.c) / 3f + back);
                        samples.Add(t.a + back); samples.Add(t.b + back); samples.Add(t.c + back);
                    }
                }
                else
                {
                    var b = e.b;
                    var o = e.root.position;
                    bool inside = o.x >= b.min.x && o.x <= b.max.x && o.z >= b.min.z && o.z <= b.max.z;
                    Vector3 c0 = inside ? new Vector3(o.x, b.min.y, o.z) : new Vector3(b.center.x, b.min.y, b.center.z);
                    float rad = Mathf.Min(b.extents.x, b.extents.z) * 0.5f;
                    for (int i = 0; i < 5; i++)
                    {
                        float fx = i == 0 ? 0f : (i & 1) == 0 ? -rad : rad, fz = i == 0 ? 0f : i < 3 ? -rad : rad;
                        for (float hy = 0.2f; hy < Mathf.Min(2.1f, b.size.y); hy += 0.5f)
                            samples.Add(new Vector3(c0.x + fx, b.min.y + hy, c0.z + fz));
                    }
                }
                foreach (var s in samples)
                {
                    // over a carriageway, in the band a walker or a car would hit (overhead arms, bars and bridges
                    // above 2.1 m are clear)
                    if (!CarY(s.x, s.z, s.y + 0.02f, out float cy)) continue;
                    if (s.y - cy < 0.15f || s.y - cy > 2.1f) continue;
                    // one finding per object and 3 m cell
                    string key = e.id + ":" + Mathf.FloorToInt(s.x / 3f) + ":" + Mathf.FloorToInt(s.z / 3f);
                    if (seen.Contains(key)) continue;
                    // and the carriageway is the surface right under it (not a pavement or a deck over the road)
                    float top = Top(s.x, s.z, s.y + 0.02f, e.root, out var cls, out _);
                    if (cls != Cls.Carriageway) continue;
                    float h = s.y - top;
                    if (h < 0.15f || h > 2.1f) continue;
                    seen.Add(key);
                    rep.findings.Add(new Finding { kind = Kind.InCarriageway, what = Where(e, s), pos = new Vector3(s.x, top, s.z), value = h, deliberate = e.deliberate });
                }
            }
            // colliders in a car's way
            var cseen = new HashSet<string>();
            foreach (var c in Object.FindObjectsByType<Collider>(FindObjectsSortMode.None))
            {
                if (!c.enabled || c.isTrigger || !c.gameObject.activeInHierarchy || c is TerrainCollider) continue;
                if ((Layers.WorldMask & (1 << c.gameObject.layer)) == 0 || IsVehicle(c.transform)) continue;
                var b = c.bounds;
                if (b.size.y < 0.25f || !NearCarriageway(b)) continue;
                // a road's own collider, a kerb's and a pavement's never count
                var mr = c.GetComponent<MeshRenderer>();
                if (mr && byRenderer.TryGetValue(mr, out var own) && (own.cls == Cls.Carriageway || own.cls == Cls.Pavement)) continue;
                string ln = Lower(c.name);
                if (Any(ln, "road", "kerb", "pavement", "ground", "terrain", "deck", "bridge", "carpark", "car_park", "ramp", "floor", "boardwalk")) continue;
                var root = RootOf(c.transform);
                string path = PathOf(c.transform, 5);
                bool deliberate = IsDeliberate(PathOf(c.transform, 8));
                for (int i = 0; i < 5; i++)
                {
                    float fx = i == 0 ? 0f : (i & 1) == 0 ? -0.7f : 0.7f, fz = i == 0 ? 0f : i < 3 ? -0.7f : 0.7f;
                    var p = new Vector3(b.center.x + fx * b.extents.x, b.min.y, b.center.z + fz * b.extents.z);
                    if (c is BoxCollider bx)
                    {
                        var lp = bx.transform.TransformPoint(bx.center + Vector3.Scale(bx.size * 0.5f, new Vector3(fx, -1f, fz)));
                        p = new Vector3(lp.x, b.min.y, lp.z);
                    }
                    if (!CarY(p.x, p.z, b.min.y + 0.3f, out _)) continue;
                    float top = Top(p.x, p.z, b.min.y + 0.3f, root, out var cls, out _);
                    if (cls != Cls.Carriageway) continue;
                    // the car's band: 0.25 m (a bumper) to 1.9 m (a van's roof) above the surface
                    if (b.max.y < top + 0.25f || b.min.y > top + 1.9f) continue;
                    string key = c.GetHashCode().ToString();
                    if (!cseen.Add(key)) break;
                    rep.findings.Add(new Finding { kind = Kind.BlocksCar, what = path + " | " + c.GetType().Name + $" {b.size.x:0.0}x{b.size.y:0.0}x{b.size.z:0.0}", pos = new Vector3(p.x, top, p.z), value = b.max.y - top, deliberate = deliberate });
                    break;
                }
            }
        }

        static Dictionary<long, List<Tri>> carGrid;

        static void BuildCarGrid()
        {
            carGrid = new Dictionary<long, List<Tri>>();
            foreach (var e in rs)
            {
                if (e.cls != Cls.Carriageway || !e.readable) continue;
                foreach (var kv in Grid(e, false))
                {
                    if (!carGrid.TryGetValue(kv.Key, out var l)) carGrid[kv.Key] = l = new List<Tri>();
                    l.AddRange(kv.Value);
                }
            }
        }

        /// <summary>The highest carriageway surface at (x, z) not above yMax.</summary>
        static bool CarY(float x, float z, float yMax, out float y)
        {
            y = float.NegativeInfinity;
            if (!carGrid.TryGetValue(Key(Mathf.FloorToInt(x / TriCell), Mathf.FloorToInt(z / TriCell)), out var l)) return false;
            foreach (var t in l) if (t.n.y >= 0.5f && HeightOn(t, x, z, out float h) && h <= yMax && h > y) y = h;
            return !float.IsNegativeInfinity(y);
        }

        /// <summary>Does the box reach over any carriageway triangle's 4 m cell? (The road meshes' own bounds span
        /// whole towns, so they can't tell; the first run spent 6 minutes on renderers nowhere near a road.)</summary>
        static bool NearCarriageway(Bounds b)
        {
            int x0 = Mathf.FloorToInt(b.min.x / TriCell), x1 = Mathf.FloorToInt(b.max.x / TriCell), z0 = Mathf.FloorToInt(b.min.z / TriCell), z1 = Mathf.FloorToInt(b.max.z / TriCell);
            if ((long)(x1 - x0 + 1) * (z1 - z0 + 1) > 4096) return false;   // a whole merged block: judged by its faces elsewhere
            for (int x = x0; x <= x1; x++)
                for (int z = z0; z <= z1; z++)
                    if (carGrid.ContainsKey(Key(x, z))) return true;
            return false;
        }

        // ------------------------------------------------------------------ 2. floating and buried
        static void FloatingAndBuried(Report rep)
        {
            var roots = new Dictionary<Transform, Bounds>();
            foreach (var e in rs)
            {
                if (e.vehicle || e.cls == Cls.Carriageway || e.cls == Cls.Pavement || e.cls == Cls.Water || e.cls == Cls.Glass) continue;
                // merged meshes (a whole cell of one material) are judged by their faces, not as one object
                if (e.root == e.r.transform && e.readable && e.mesh.vertexCount > 3000) continue;
                if (e.root.GetComponentInParent<Rigidbody>()) continue;          // physics props settle themselves
                if (roots.TryGetValue(e.root, out var b)) { b.Encapsulate(e.b); roots[e.root] = b; }
                else roots[e.root] = e.b;
            }
            foreach (var kv in roots)
            {
                var root = kv.Key; var b = kv.Value;
                string ln = Lower(PathOf(root, 6));
                // hung by design: wires, tape, lamps' heads, signs and plates on walls, bunting, washing, hanging baskets,
                // the funfair's rides, boats on water, birds
                if (Any(ln, "wire", "tape", "cable", "bunting", "washing", "basket", "plate", "fascia", "shopsign", "sign_wall", "poster", "graffiti", "flag", "banner",
                    "light", "lamp_head", "lantern", "gull", "bird", "boat", "buoy", "ride", "wheel", "swing", "chair", "gondola", "cloud", "smoke", "fog", "rain",
                    "window", "door", "gutter", "pipe_wall", "awning", "canopy", "balcony", "roof", "chimney", "aerial", "dish", "alarm", "cctv", "satellite")) continue;
                if (b.size.y > 25f || b.size.x > 40f || b.size.z > 40f) continue;
                string anc = Ancestors(root) + Lower(root.name);
                if (Any(anc, "furniture", "interior", "/buildings/", "/landmarks/", "/terraces/", "/shops/", "text_", "/px")) continue;
                float baseY = b.min.y;
                // indoors (a roof above): rooms belong to the buildings stream's checks
                if (Physics.Raycast(new Vector3(b.center.x, b.max.y + 0.2f, b.center.z), Vector3.up, 30f, Layers.WorldMask, QueryTriggerInteraction.Ignore)) continue;
                float minGap = float.PositiveInfinity, sunk = float.PositiveInfinity;
                int samples = 0;
                // round the object's foot: its origin when that is inside its box (a lamp's post, a tree's trunk), else
                // its box's middle, within 0.6 m. The first audit sampled the box, which for a lamp reaches out over
                // the kerb and for a tree out under its crown, and called them floating.
                var org = root.position;
                bool foot = org.x >= b.min.x && org.x <= b.max.x && org.z >= b.min.z && org.z <= b.max.z;
                float cx = foot ? org.x : b.center.x, cz = foot ? org.z : b.center.z;
                float rad = Mathf.Min(0.6f, Mathf.Min(b.extents.x, b.extents.z) * 0.6f);
                for (int i = 0; i < 5; i++)
                {
                    float fx = i == 0 ? 0f : (i & 1) == 0 ? -1f : 1f, fz = i == 0 ? 0f : i < 3 ? -1f : 1f;
                    float x = cx + fx * rad, z = cz + fz * rad;
                    float under = Top(x, z, baseY + 0.25f, root, out _, out _);
                    // a surface the object stands on may have only a collider (a boardwalk's planks under a merged deck)
                    if (Physics.Raycast(new Vector3(x, baseY + 0.25f, z), Vector3.down, out var hit, 6f, Layers.WorldMask, QueryTriggerInteraction.Ignore) && !hit.collider.transform.IsChildOf(root))
                        under = Mathf.Max(under, hit.point.y);
                    if (float.IsNegativeInfinity(under)) continue;
                    samples++;
                    minGap = Mathf.Min(minGap, baseY - under);
                    float over = Top(x, z, baseY + Mathf.Min(b.size.y * 0.9f, 2f), root, out var ocls, out _);
                    sunk = Mathf.Min(sunk, over - baseY);
                }
                if (samples == 0) continue;
                string what = PathOf(root, 4);
                bool deliberate = IsDeliberate(PathOf(root, 8)) && Any(ln, "zombie", "loot", "spawn");
                float limit = Mathf.Max(0.3f, b.size.y * 0.4f);
                if (sunk > limit && sunk < 50f)
                    rep.findings.Add(new Finding { kind = Kind.Buried, what = what, pos = new Vector3(b.center.x, baseY, b.center.z), value = sunk, deliberate = deliberate });
                else if (minGap > 0.05f && minGap < 50f)
                    rep.findings.Add(new Finding { kind = Kind.Floating, what = what, pos = new Vector3(b.center.x, baseY, b.center.z), value = minGap, deliberate = deliberate });
            }
        }

        // ------------------------------------------------------------------ 3. z-fighting
        static void ZFight(Report rep, float step)
        {
            var seen = new HashSet<string>();
            // the same mesh drawn twice in the same place
            var dup = new Dictionary<string, R>();
            foreach (var e in rs)
            {
                if (e.cls == Cls.Vegetation) continue;
                var m = e.r.localToWorldMatrix;
                string k = e.mesh.GetHashCode() + string.Format(CultureInfo.InvariantCulture, ":{0:0.00},{1:0.00},{2:0.00},{3:0.00},{4:0.00},{5:0.00}", m.m03, m.m13, m.m23, m.m00, m.m02, m.m11);
                if (dup.TryGetValue(k, out var other) && other.r != e.r)
                    rep.findings.Add(new Finding { kind = Kind.ZFight, what = "duplicate " + e.path + " = " + other.path, pos = e.b.center, value = 0f });
                else dup[k] = e;
            }
            // surfaces that lie on each other: every upward face of the ground-level surfaces, sampled every step metres
            foreach (var e in rs)
            {
                if (!e.readable || e.vehicle || e.cls == Cls.Vegetation || e.cls == Cls.Glass) continue;
                bool ground = e.cls == Cls.Carriageway || e.cls == Cls.Pavement || e.cls == Cls.Overlay || e.cls == Cls.Water;
                // other solids: only flat-ish surfaces near the ground (floors, decks, platforms, car parks)
                if (!ground && e.b.size.y > 2.5f && e.mesh.vertexCount > 20000) continue;
                foreach (var t in Tris(e))
                {
                    if (t.n.y < 0.7f) continue;
                    foreach (var p in SamplesOn(t, step))
                    {
                        if (!ground)
                        {
                            // floors, decks and platforms at ground level only (roofs and upper floors are the buildings stream's)
                            float gy = TerrainY(p.x, p.z, out bool gh);
                            if (!gh || p.y - gy > 1f) continue;
                        }
                        // the terrain under a road or pavement: closer than 3 cm (or above it) shows through as the
                        // terrain's LOD moves while you walk
                        if (ground && e.cls != Cls.Overlay && e.cls != Cls.Water)
                        {
                            float ty = TerrainY(p.x, p.z, out bool has);
                            float relief = 0f;
                            if (has && p.y - ty < 0.03f && p.y - ty > -0.6f)
                            {
                                float lo = ty, hi = ty;
                                foreach (var o in new[] { new Vector2(1.5f, 0f), new Vector2(-1.5f, 0f), new Vector2(0f, 1.5f), new Vector2(0f, -1.5f) })
                                {
                                    float h2 = TerrainY(p.x + o.x, p.z + o.y, out _);
                                    lo = Mathf.Min(lo, h2); hi = Mathf.Max(hi, h2);
                                }
                                relief = hi - lo;
                            }
                            if (has && p.y - ty < 0.03f && p.y - ty > -0.6f && (p.y - ty < 0.002f || relief > p.y - ty))
                            {
                                string key = "T" + e.id + ":" + Mathf.FloorToInt(p.x / 8f) + ":" + Mathf.FloorToInt(p.z / 8f);
                                if (seen.Add(key))
                                    rep.findings.Add(new Finding { kind = Kind.TerrainThroughRoad, what = Where(e, p), pos = p, value = p.y - ty });
                            }
                        }
                        // another mesh's upward face at the same height
                        if (!hash.TryGetValue(Key(Mathf.FloorToInt(p.x / Cell), Mathf.FloorToInt(p.z / Cell)), out var list)) continue;
                        foreach (var o in list)
                        {
                            if (o == e || !o.readable || o.vehicle || o.cls == Cls.Vegetation || o.cls == Cls.Glass) continue;
                            // a model's own parts (a suitcase's clasp on its lid) are its author's business, and two
                            // building shells against each other are the buildings stream's (MAP010)
                            if (o.root == e.root && e.root != e.r.transform) continue;
                            if (o.building && e.building) continue;
                            if (e.cls == Cls.Overlay && o.cls == Cls.Overlay) continue;   // decals over decals blend
                            var b = o.b;
                            if (p.x < b.min.x || p.x > b.max.x || p.z < b.min.z || p.z > b.max.z || p.y < b.min.y - 0.01f || p.y > b.max.y + 0.01f) continue;
                            // each pair once
                            if (o.id < e.id && e.cls != Cls.Overlay && o.cls != Cls.Overlay) continue;
                            if (!Grid(o, false).TryGetValue(Key(Mathf.FloorToInt(p.x / TriCell), Mathf.FloorToInt(p.z / TriCell)), out var tl)) continue;
                            float lim = e.cls == Cls.Overlay || o.cls == Cls.Overlay ? 0.002f : 0.004f;
                            foreach (var ot in tl)
                            {
                                if (ot.n.y < 0.7f || Vector3.Dot(ot.n, t.n) < 0.95f) continue;
                                // two solids crossing at an angle meet along a line, which is not a fight: only parallel
                                // faces (within 1.8 degrees) fight over an area; an overlay may follow its ground more loosely
                                if (e.cls != Cls.Overlay && o.cls != Cls.Overlay && Vector3.Dot(ot.n, t.n) < 0.9995f) continue;
                                if (!HeightOn(ot, p.x, p.z, out float y)) continue;
                                float d = p.y - y;
                                // an overlay lies above what it covers; below it, it's hidden, not flickering
                                bool fight = e.cls == Cls.Overlay ? d > -0.0005f && d < lim : o.cls == Cls.Overlay ? -d > -0.0005f && -d < lim : Mathf.Abs(d) < lim;
                                if (!fight) continue;
                                string key = "Z" + e.id + ":" + o.id + ":" + Mathf.FloorToInt(p.x / 8f) + ":" + Mathf.FloorToInt(p.z / 8f);
                                if (seen.Add(key))
                                    rep.findings.Add(new Finding { kind = Kind.ZFight, what = Where(e, p) + "  vs  " + o.path + " | " + o.mat, pos = p, value = d });
                                break;
                            }
                        }
                    }
                }
            }
        }

        static IEnumerable<Vector3> SamplesOn(Tri t, float step)
        {
            float area = Vector3.Cross(t.b - t.a, t.c - t.a).magnitude * 0.5f;
            int n = Mathf.Clamp(Mathf.CeilToInt(Mathf.Sqrt(area) / step), 1, 40);
            for (int i = 0; i < n; i++)
                for (int j = 0; j < n - i; j++)
                {
                    float u = (i + 0.33f) / n, v = (j + 0.33f) / n;
                    if (u + v > 1f) continue;
                    yield return t.a + (t.b - t.a) * u + (t.c - t.a) * v;
                }
        }

        // ------------------------------------------------------------------ 4. colliders and meshes
        static void Colliders(Report rep)
        {
            // a solid collider with nothing drawn in it
            foreach (var c in Object.FindObjectsByType<Collider>(FindObjectsSortMode.None))
            {
                if (!c.enabled || c.isTrigger || !c.gameObject.activeInHierarchy || c is TerrainCollider || c is MeshCollider) continue;
                if ((Layers.WorldMask & (1 << c.gameObject.layer)) == 0 || IsVehicle(c.transform)) continue;
                var b = c.bounds;
                if (b.size.y < 0.3f) continue;
                string ln = Lower(PathOf(c.transform, 6));
                // buildings and their rooms are the buildings stream's (MAP010 checks them); they were also most of this
                // pass's time
                if (PathOf(c.transform, 12).Contains("Buildings/")) continue;
                // the map's edge walls and blockers are invisible on purpose; doors' open-state colliders sit in the frame
                if (Any(ln, "edge", "border", "boundary", "invisible", "blocker", "mapwall", "keepout", "dooropen", "trigger", "zone", "water", "sea")) continue;
                if (VisibleIn(b, c.transform)) continue;
                rep.findings.Add(new Finding { kind = Kind.ColliderNoMesh, what = PathOf(c.transform, 5) + " | " + c.GetType().Name + $" {b.size.x:0.0}x{b.size.y:0.0}x{b.size.z:0.0}", pos = b.center, value = b.size.y });
            }
            // an upright surface at body height, standing on the ground, with no collider near it
            var seen = new HashSet<string>();
            foreach (var e in rs)
            {
                if (e.vehicle || e.cls != Cls.Solid) continue;
                if (e.b.size.y < 0.5f) continue;
                if (e.building) continue;   // the buildings stream's own checks
                string ln = Lower(e.path + " " + e.mat);
                if (Any(ln, "wire", "tape", "cable", "bunting", "rope", "chain_", "net", "flag", "banner", "poster", "sign_face", "text", "glass", "light", "flare", "smoke", "steam", "rain", "cloud", "sky", "pylon", "mast")) continue;
                IEnumerable<Vector3> pts;
                if (e.readable)
                {
                    if (e.mesh.vertexCount > 60000) continue;
                    pts = Tris(e).Where(t => Mathf.Abs(t.n.y) < 0.3f).Select(t => (t.a + t.b + t.c) / 3f);
                }
                else pts = new[] { e.b.center };
                foreach (var p in pts)
                {
                    string key = e.id + ":" + Mathf.FloorToInt(p.x / 4f) + ":" + Mathf.FloorToInt(p.z / 4f);
                    if (seen.Contains(key)) continue;
                    float g = Top(p.x, p.z, p.y - 0.3f, e.root, out _, out _);
                    float h = p.y - g;
                    if (h < 0.4f || h > 1.8f) continue;
                    if (Physics.CheckSphere(p, 0.3f, Layers.WorldMask, QueryTriggerInteraction.Ignore)) { seen.Add(key); continue; }
                    // indoors is the buildings stream's (their own checks); a roof above means indoors
                    if (Physics.Raycast(p + Vector3.up * 0.2f, Vector3.up, 30f, Layers.WorldMask, QueryTriggerInteraction.Ignore)) { seen.Add(key); continue; }
                    seen.Add(key);
                    rep.findings.Add(new Finding { kind = Kind.MeshNoCollider, what = Where(e, p), pos = p, value = h, deliberate = e.deliberate });
                }
            }
        }

        /// <summary>Is any visible surface inside the box (a collider's bounds, shrunk a little)?</summary>
        static bool VisibleIn(Bounds box, Transform owner)
        {
            // the collider's box grown by 2 cm: a solid that matches its collider has its faces ON the box (the first
            // version shrank the box and called every tight-fitting bollard invisible); the ground under it never counts
            var inner = new Bounds(box.center, box.size + Vector3.one * 0.04f);
            float floor = box.min.y + 0.05f;
            bool Shows(Tri t) => !(Mathf.Abs(t.n.y) > 0.9f && Mathf.Max(t.a.y, Mathf.Max(t.b.y, t.c.y)) < floor) && TriBox(t, inner);
            if (!hash.TryGetValue(Key(Mathf.FloorToInt(box.center.x / Cell), Mathf.FloorToInt(box.center.z / Cell)), out var list)) return false;
            foreach (var e in list)
            {
                if (e.cls == Cls.Water || e.cls == Cls.Carriageway || e.cls == Cls.Pavement || e.cls == Cls.Overlay || !e.b.Intersects(inner)) continue;
                if (!e.readable) return true;   // an imported model whose bounds reach in: trust it
                if (e.mesh.vertexCount > 60000) return true;
                if (e.mesh.vertexCount < 3000)
                {
                    foreach (var t in Tris(e)) if (Shows(t)) return true;
                    continue;
                }
                var g = Grid(e, true);
                int x0 = Mathf.FloorToInt(inner.min.x / TriCell), x1 = Mathf.FloorToInt(inner.max.x / TriCell), z0 = Mathf.FloorToInt(inner.min.z / TriCell), z1 = Mathf.FloorToInt(inner.max.z / TriCell);
                for (int x = x0; x <= x1; x++)
                    for (int z = z0; z <= z1; z++)
                        if (g.TryGetValue(Key(x, z), out var tl))
                            foreach (var t in tl)
                                if (Shows(t)) return true;
            }
            return false;
        }

        /// <summary>Triangle-box overlap (separating axes).</summary>
        static bool TriBox(Tri t, Bounds box)
        {
            Vector3 c = box.center, h = box.extents;
            Vector3 v0 = t.a - c, v1 = t.b - c, v2 = t.c - c;
            if (Mathf.Max(v0.x, Mathf.Max(v1.x, v2.x)) < -h.x || Mathf.Min(v0.x, Mathf.Min(v1.x, v2.x)) > h.x) return false;
            if (Mathf.Max(v0.y, Mathf.Max(v1.y, v2.y)) < -h.y || Mathf.Min(v0.y, Mathf.Min(v1.y, v2.y)) > h.y) return false;
            if (Mathf.Max(v0.z, Mathf.Max(v1.z, v2.z)) < -h.z || Mathf.Min(v0.z, Mathf.Min(v1.z, v2.z)) > h.z) return false;
            var n = t.n;
            float r = h.x * Mathf.Abs(n.x) + h.y * Mathf.Abs(n.y) + h.z * Mathf.Abs(n.z);
            float s = Vector3.Dot(n, v0);
            if (Mathf.Abs(s) > r) return false;
            Vector3[] e = { v1 - v0, v2 - v1, v0 - v2 };
            Vector3[] ax = { Vector3.right, Vector3.up, Vector3.forward };
            foreach (var ed in e)
                foreach (var a in ax)
                {
                    var axis = Vector3.Cross(a, ed);
                    if (axis.sqrMagnitude < 1e-10f) continue;
                    float p0 = Vector3.Dot(v0, axis), p1 = Vector3.Dot(v1, axis), p2 = Vector3.Dot(v2, axis);
                    float rr = h.x * Mathf.Abs(axis.x) + h.y * Mathf.Abs(axis.y) + h.z * Mathf.Abs(axis.z);
                    if (Mathf.Min(p0, Mathf.Min(p1, p2)) > rr || Mathf.Max(p0, Mathf.Max(p1, p2)) < -rr) return false;
                }
            return true;
        }
    }
}
