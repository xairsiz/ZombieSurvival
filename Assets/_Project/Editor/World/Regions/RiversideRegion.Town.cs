using System.Collections.Generic;
using UnityEngine;
using static ZS.EditorTools.BuildKit;

namespace ZS.EditorTools.World
{
    /// <summary>Roads, the high street, the terraces, the chapel, the pub and the manse (safehouse).</summary>
    public partial class RiversideRegion
    {
        // ------------------------------------------------------------------ roads
        sealed class Road
        {
            public string name; public List<Vector2> pts; public float width, pave, lift; public string surface = "asphalt";
            public bool kerbs = true, centreLine, yellow;
        }
        readonly List<Road> roads = new List<Road>();
        readonly List<Rect> buildingsPlaced = new List<Rect>();
        readonly List<(Vector2 a, Vector2 b)> doorLanes = new List<(Vector2, Vector2)>();

        static List<Vector2> P(params float[] xz)
        {
            var l = new List<Vector2>();
            for (int i = 0; i + 1 < xz.Length; i += 2) l.Add(new Vector2(xz[i], xz[i + 1]));
            return l;
        }

        static float SegDist(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a; float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude));
            return (a + ab * t - p).magnitude;
        }

        static float PolyDist(Vector2 p, List<Vector2> pts)
        {
            float d = float.MaxValue;
            for (int i = 0; i + 1 < pts.Count; i++) d = Mathf.Min(d, SegDist(p, pts[i], pts[i + 1]));
            return d;
        }

        /// <summary>True when p is on any road's carriageway or pavement (other than skip).</summary>
        bool OnRoad(Vector2 p, float margin = 0f, Road skip = null)
        {
            foreach (var r in roads)
                if (r != skip && PolyDist(p, r.pts) < r.width * 0.5f + r.pave + (r.kerbs ? 0.15f : 0f) + margin) return true;
            // and the open world's roads that cross this tile (the dual carriageway runs along its south edge): the
            // forest and the valley trees stood on it (map audit, ninth playtest item 18)
            if (WorldRoads.Roads.Count > 0 && WorldRoads.OnRoad(new Vector2(p.x + C.origin.x, p.y + C.origin.z), margin + 0.5f)) return true;
            return false;
        }

        void BuildRoads()
        {
            roads.Clear();
            void Add(string name, List<Vector2> pts, float w, float pave, bool line = false, bool yellow = false, string surface = "asphalt", bool kerbs = true, float lift = 0.05f)
                => roads.Add(new Road { name = name, pts = pts, width = w, pave = pave, centreLine = line, yellow = yellow, surface = surface, kerbs = kerbs, lift = lift });
            Add("Main_South", P(0, -380, 0, -330, -1, -290, 0, -262), 7.4f, 0f, true);
            Add("Heol Fawr", P(0, -262, 0, HighStreetZ1 + 2f, -1.5f, 120, -6, 190, -9, 232), 7.4f, 1.9f, true, true, lift: 0.055f);
            Add("Main_North", P(-9, 232, -15, 260, -20, 300, -22, 345, -24, 398), 7.0f, 0f, true);
            Add("Heol y Bont", P(5.6f, BridgeZ, 40, BridgeZ, 66, BridgeZ), 6.4f, 1.6f, lift: 0.045f);
            Add("Heol y Gwaith", P(146, BridgeZ, 170, BridgeZ + 0.5f, 190, BridgeZ + 1f), 6.4f, 0f, lift: 0.045f);
            Add("East Road", P(190, -150, 190, BridgeZ - 3f, 192, 110, 198, 148), 6f, 0f, lift: 0.04f);
            Add("Heol Isaf", P(-5, -250, -128, -250), 6f, 1.6f, lift: 0.045f);
            Add("Stryd y Felin", P(-5, -120, -195, -120), 6f, 1.6f, lift: 0.045f);
            Add("Heol y Capel", P(-5, 40, -128, 40), 6f, 1.6f, lift: 0.045f);
            Add("Teras Alcan", P(-62, -336, -62, 37), 6f, 1.6f, lift: 0.04f);
            Add("Teras Gwyn", P(-128, -305, -128, 43), 6f, 1.6f, lift: 0.04f);
            Add("Heol y Bryn", P(-192, -214, -192, 62), 5.4f, 1.4f, lift: 0.04f);
            Add("Allotment Lane", P(4, -292, 34, -292), 3.6f, 0f, surface: "gravel", kerbs: false, lift: 0.03f);
            Add("Quarry Track", P(-195, -200, -262, -204, -338, -210), 3.4f, 0f, surface: "gravel", kerbs: false, lift: 0.04f);
            Add("Clubhouse Yard", P(170, -150, 212, -150), 14f, 0f, surface: "asphalt", kerbs: false, lift: 0.035f);
            Add("Works Yard", P(200, 150, 205, 185), 9f, 0f, surface: "cobbles", kerbs: false, lift: 0.035f);

            var parent = BuildKit.Node(statics, "Roads", Vector3.zero).transform;
            foreach (var r in roads) RoadMesh(parent, r);
            // chapel forecourt and the pavement strip in front of the park
            var fc = new MB();
            Flat(fc, -19.2f, ChapelZ - 10f, RoadX("Heol Fawr", ChapelZ) - 5.8f, ChapelZ + 10f, 0.17f);
            Emit(parent, "ChapelForecourt", fc, mats["flags"], C.origin, true);
        }

        void Flat(MB mb, float x0, float z0, float x1, float z1, float y)
        {
            var a = L(x0, GroundAt((x0 + x1) * 0.5f, (z0 + z1) * 0.5f) + y, z0) - C.origin;
            float yy = a.y;
            mb.Quad(new Vector3(x0, yy, z0), new Vector3(x1, yy, z0), new Vector3(x1, yy, z1), new Vector3(x0, yy, z1), Vector3.up);
        }

        void RoadMesh(Transform parent, Road r)
        {
            // resample every 1.5 m
            var s = new List<Vector2>();
            for (int i = 0; i + 1 < r.pts.Count; i++)
            {
                var a = r.pts[i]; var b = r.pts[i + 1];
                int n = Mathf.Max(1, Mathf.CeilToInt((b - a).magnitude / 1.5f));
                for (int k = 0; k < n; k++) s.Add(Vector2.Lerp(a, b, k / (float)n));
            }
            s.Add(r.pts[r.pts.Count - 1]);
            var surf = new MB(); var kerb = new MB(); var pave = new MB(); var paint = new MB(); var yellow = new MB();
            float hw = r.width * 0.5f;
            float Y(Vector2 p) => GroundAt(p.x, p.y) + r.lift;
            Vector2 Side(int i)
            {
                var d = s[Mathf.Min(i + 1, s.Count - 1)] - s[Mathf.Max(i - 1, 0)];
                d.Normalize();
                return new Vector2(d.y, -d.x);   // right of travel
            }
            Vector3 V(Vector2 p, float y) => new Vector3(p.x, y, p.y);
            float dist = 0f;
            for (int i = 0; i + 1 < s.Count; i++)
            {
                var p0 = s[i]; var p1 = s[i + 1];
                var n0 = Side(i); var n1 = Side(i + 1);
                float y0 = Y(p0), y1 = Y(p1);
                surf.Quad(V(p0 - n0 * hw, y0), V(p0 + n0 * hw, y0), V(p1 + n1 * hw, y1), V(p1 - n1 * hw, y1), Vector3.up);
                float seg = (p1 - p0).magnitude;
                var mid = (p0 + p1) * 0.5f;
                bool junction = false;
                foreach (var o in roads) if (o != r && PolyDist(mid, o.pts) < o.width * 0.5f + o.pave + 1.5f) { junction = true; break; }
                if (r.centreLine && !junction && (dist % 9f) < 4f)
                    paint.Quad(V(p0 - n0 * 0.06f, y0 + 0.012f), V(p0 + n0 * 0.06f, y0 + 0.012f), V(p1 + n1 * 0.06f, y1 + 0.012f), V(p1 - n1 * 0.06f, y1 + 0.012f), Vector3.up);
                dist += seg;
                if (!r.kerbs) continue;
                foreach (float side in new[] { -1f, 1f })
                {
                    // gap where another road joins
                    var probe = mid + (n0 + n1) * 0.5f * side * (hw + 0.6f);
                    bool gap = false;
                    foreach (var o in roads) if (o != r && PolyDist(probe, o.pts) < o.width * 0.5f + 0.1f) { gap = true; break; }
                    if (gap) continue;
                    float kIn = hw, kOut = hw + 0.15f, top = 0.13f;
                    var a0 = p0 + n0 * side * kIn; var a1 = p1 + n1 * side * kIn; var b0 = p0 + n0 * side * kOut; var b1 = p1 + n1 * side * kOut;
                    kerb.Quad(V(a0, y0 - 0.02f), V(a1, y1 - 0.02f), V(a1, y1 + top), V(a0, y0 + top), new Vector3(-n0.x * side, 0, -n0.y * side));
                    kerb.Quad(V(a0, y0 + top), V(a1, y1 + top), V(b1, y1 + top), V(b0, y0 + top), Vector3.up);
                    if (r.yellow && !junction)
                        foreach (float off in new[] { 0.22f, 0.42f })
                        {
                            var c0 = p0 + n0 * side * (hw - off); var c1 = p1 + n1 * side * (hw - off);
                            var d0 = p0 + n0 * side * (hw - off - 0.09f); var d1 = p1 + n1 * side * (hw - off - 0.09f);
                            yellow.Quad(V(c0, y0 + 0.012f), V(c1, y1 + 0.012f), V(d1, y1 + 0.012f), V(d0, y0 + 0.012f), Vector3.up);
                        }
                    if (r.pave <= 0f)
                    {
                        // rural: the kerb's outer face only
                        kerb.Quad(V(b0, y0 - 0.1f), V(b1, y1 - 0.1f), V(b1, y1 + top), V(b0, y0 + top), new Vector3(n0.x * side, 0, n0.y * side));
                        continue;
                    }
                    var e0 = p0 + n0 * side * (kOut + r.pave); var e1 = p1 + n1 * side * (kOut + r.pave);
                    pave.Quad(V(b0, y0 + top), V(b1, y1 + top), V(e1, y1 + top), V(e0, y0 + top), Vector3.up);
                    pave.Quad(V(e0, y0 - 0.15f), V(e1, y1 - 0.15f), V(e1, y1 + top), V(e0, y0 + top), new Vector3(n0.x * side, 0, n0.y * side));
                }
            }
            var node = BuildKit.Node(parent, "Road_" + r.name, Vector3.zero).transform;
            Emit(node, "Surface", surf, mats[r.surface], C.origin, true);
            Emit(node, "Kerb", kerb, mats["kerb"], C.origin, true);
            Emit(node, "Pavement", pave, mats["paving"], C.origin, true);
            Emit(node, "Lines", paint, mats["whitePaint"], C.origin, false, false);
            Emit(node, "Yellow", yellow, mats["yellowPaint"], C.origin, false, false);
        }

        // ------------------------------------------------------------------ kit buildings and their surfaces
        sealed class KitStyle
        {
            public Material wall, trim, stack, roof, facade;
            public float facadeZ = float.MaxValue;   // building-space z beyond which walls take the facade material
            public bool litWindows;                  // glass glows warm (the chapel: its generator still runs)
        }
        readonly Dictionary<Transform, KitStyle> kitStyle = new Dictionary<Transform, KitStyle>();

        KitStyle RandomStyle(bool rendered)
        {
            var st = new KitStyle { roof = mats["slate"] };
            int r = C.rng.Next(100);
            st.wall = rendered ? mats["render" + C.rng.Next(RenderTints.Length)] : (r < 70 ? mats["stone"] : mats["stoneDark"]);
            int t = C.rng.Next(100);
            st.trim = t < 45 ? mats["trimWhite"] : t < 70 ? mats["trimCream"] : t < 85 ? mats["trimBlack"] : mats["trimStone"];
            st.stack = C.rng.Next(100) < 55 ? mats["brickRed"] : mats["stone"];
            return st;
        }

        Transform KitRoot(string name, Vector2 c, float yaw, float w, float d, Transform parent = null)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent ?? town, false);
            go.transform.position = W(c.x, c.y, 0.14f);
            go.transform.rotation = Quaternion.Euler(0, yaw, 0);
            // footprint (axis-aligned bounds of the rotated rectangle)
            float rad = yaw * Mathf.Deg2Rad;
            float ex = Mathf.Abs(Mathf.Cos(rad)) * w * 0.5f + Mathf.Abs(Mathf.Sin(rad)) * d * 0.5f;
            float ez = Mathf.Abs(Mathf.Sin(rad)) * w * 0.5f + Mathf.Abs(Mathf.Cos(rad)) * d * 0.5f;
            buildingsPlaced.Add(new Rect(c.x - ex, c.y - ez, ex * 2f, ez * 2f));
            return go.transform;
        }

        /// <summary>Records the lane from a front door (building-local x on the +Z face) to the kerb, kept clear of props.</summary>
        void DoorLane(Transform b, float doorX, float frontZ)
        {
            var a = b.TransformPoint(new Vector3(doorX, 0, frontZ)); var e = b.TransformPoint(new Vector3(doorX, 0, frontZ + 3.5f));
            doorLanes.Add((new Vector2(a.x - C.origin.x, a.z - C.origin.z), new Vector2(e.x - C.origin.x, e.z - C.origin.z)));
            // MAP010 (buildings stream): the building audit checks the doorways of the buildings you can go into
            if (b.name.StartsWith("Terrace_Open") || b.name.StartsWith("Shop_") || b.name.Contains("Safehouse"))
                ZS.BuildingAudit.MarkDoor(b, new Vector3(doorX, 0f, frontZ - 0.175f), Quaternion.identity, 1.1f, 2.1f, 0.35f, b.name);
        }

        bool InDoorLane(Vector2 p, float r = 1.1f)
        {
            foreach (var (a, b) in doorLanes) if (SegDist(p, a, b) < r) return true;
            return false;
        }

        bool InBuilding(Vector2 p, float margin = 0.5f)
        {
            foreach (var r in buildingsPlaced) if (p.x > r.xMin - margin && p.x < r.xMax + margin && p.y > r.yMin - margin && p.y < r.yMax + margin) return true;
            return false;
        }

        static readonly Color ToonWall = new Color(0.6f, 0.58f, 0.55f), ToonTrim = new Color(0.9f, 0.88f, 0.82f);
        int openCount;

        /// <summary>A Welsh terraced house (UrbanKit), front facing yaw; c = footprint centre.</summary>
        Transform Terrace(Vector2 c, float yaw, bool open, bool rendered, int facade)
        {
            var t = KitRoot(open ? "Terrace_Open" : "Terrace", c, yaw, UrbanKit.TerraceWidth, UrbanKit.TerraceDepth);
            int style = open ? (openCount++ % UrbanKit.InteriorStyles) : 0;
            UrbanKit.TerraceHouse(t, B, ToonWall, ToonTrim, open, false, style, facade);
            kitStyle[t] = RandomStyle(rendered);
            DoorLane(t, -UrbanKit.TerraceWidth * 0.5f + 1.05f, UrbanKit.TerraceDepth * 0.5f);
            return t;
        }

        Transform Shop(Vector2 c, float yaw, string sign, string welsh, string loot, Color paint, string kind)
        {
            var t = KitRoot("Shop_" + sign, c, yaw, UrbanKit.ShopWidth, UrbanKit.ShopDepth);
            // the kit lays out the shop floor by kind (BUTCHER/TAKEAWAY = food counter, BARBER = chairs, else shelves)
            UrbanKit.ShopUnit(t, B, new UrbanKit.ShopType(kind, loot, paint), ToonWall, ToonTrim);
            var st = RandomStyle(C.rng.Next(100) < 70);   // most shop fronts are painted render
            kitStyle[t] = st;
            shops.Add((sign, t));
            // replace the block-letter fascia with a painted sign
            var f = t.Find("Facade");
            if (f)
            {
                for (int i = f.childCount - 1; i >= 0; i--) if (f.GetChild(i).name.StartsWith("Text_")) Object.DestroyImmediate(f.GetChild(i).gameObject);
                float h1 = UrbanKit.FloorH + 0.45f;
                string key = new string(System.Array.FindAll(sign.ToCharArray(), char.IsLetterOrDigit));
                var mat = Sign(key, sign, paint, new Color(0.93f, 0.88f, 0.72f), (UrbanKit.ShopWidth - 0.4f) / 0.56f, true, welsh);
                SignBoard(f, new Vector3(0, h1 - 0.25f, 0.17f), UrbanKit.ShopWidth - 0.4f, 0.56f, mat, mats["paint" + PaintIndex(paint)]);
            }
            DoorLane(t, -UrbanKit.ShopWidth * 0.5f + 1.1f, UrbanKit.ShopDepth * 0.5f);
            return t;
        }

        int PaintIndex(Color c)
        {
            int best = 0; float bd = float.MaxValue;
            for (int i = 0; i < PaintTints.Length; i++)
            {
                float d = ((Vector4)(PaintTints[i] - c)).sqrMagnitude;
                if (d < bd) { bd = d; best = i; }
            }
            return best;
        }

        // ------------------------------------------------------------------ the high street
        Transform pub, bank, safehouseRoot;
        Vector3 pubCam, pubTarget;
        Vector3 PubCam() => pubCam; Vector3 PubTarget() => pubTarget;

        /// <summary>Fills one side of a street with a row of units. side = +1 east/north side, -1 west/south side.</summary>
        void Row(float lineX, float z0, float z1, bool westSide, string[] plan, bool alongZ = true)
        {
            float z = z0;
            int i = 0;
            while (z < z1 - 3f)
            {
                string u = plan[i % plan.Length];
                i++;
                float width = u.StartsWith("S:") ? UrbanKit.ShopWidth : u == "PUB" ? 13f : u == "BANK" ? 9f : UrbanKit.TerraceWidth;
                if (z + width > z1 + 0.5f) break;
                float zc = z + width * 0.5f;
                float depth = u.StartsWith("S:") ? UrbanKit.ShopDepth : u == "PUB" ? 11f : u == "BANK" ? 11f : UrbanKit.TerraceDepth;
                float sx = westSide ? -1f : 1f;
                float cx = lineX + sx * depth * 0.5f;
                float yaw = westSide ? 90f : -90f;
                var c = alongZ ? new Vector2(cx, zc) : new Vector2(zc, cx);
                if (!alongZ) yaw = westSide ? 0f : 180f;
                if (u.StartsWith("S:"))
                {
                    // S:sign|loot|paint|welsh line|kit kind
                    var parts = u.Substring(2).Split('|');
                    string welsh = parts.Length > 3 && parts[3].Length > 0 ? parts[3] : null;
                    Shop(c, yaw, parts[0], welsh, parts[1], PaintTints[int.Parse(parts[2])], parts.Length > 4 ? parts[4] : "NEWSAGENT");
                }
                else if (u == "PUB") pub = Pub(c, yaw);
                else if (u == "BANK") bank = Bank(c, yaw);
                else Terrace(c, yaw, u == "TO", C.rng.Next(100) < 40, C.rng.Next(3));
                z += width;
            }
        }

        void BuildHighStreet()
        {
            float front = 3.7f + 0.15f + 1.9f + 0.05f;
            // west side, south to north (shops in 'S:sign|loot|paint|welsh')
            Log("high street: west row 1");
            Row(-front, HighStreetZ0, -125.5f, true, new[] { "T", "T", "TO", "T", "T", "T", "TO", "T", "T", "T", "TO", "T", "T", "T", "S:Valley Stores|lt_store|0|Siop y Cwm - open 7 till late|NEWSAGENT" });
            Log("high street: west row 2");
            Row(-front, -114.5f, 34.5f, true, new[] { "S:Pritchard & Son|lt_kitchen|1|Cigydd - Family Butchers|BUTCHER", "S:Post Office|lt_store|1|Swyddfa'r Post|NEWSAGENT", "T", "TO", "PUB", "T", "T", "TO", "T", "T", "T", "TO", "T", "T", "T", "T", "T", "T", "T", "T", "T", "T" });
            // east side: shops on the river side, the park gap, the corner by the bridge
            Log("high street: east row 1");
            Row(front, HighStreetZ0, -45f, false, new[] { "T", "T", "TO", "T", "T", "S:Tawe Fish Bar|lt_kitchen|5|Pysgod a Sglodion|TAKEAWAY", "BANK", "S:Fferyllfa Chemist|lt_clinic|0|Pharmacy|CHEMIST", "T", "TO", "T", "T", "S:Siswrn Hair|lt_house|2|Ladies and Gents|BARBER", "T", "T", "T", "TO", "T", "T", "T", "T", "T", "T", "T", "T", "T" });
            Log("high street: east row 2");
            Row(front, 28f, 54f, false, new[] { "T", "TO", "T", "T" });
            Log("high street done");
        }

        // the bank: a stone-fronted classical box, closed and shuttered long before all this
        Transform Bank(Vector2 c, float yaw)
        {
            float w = 9f, d = 11f, h = 6.4f;
            var t = KitRoot("Bank", c, yaw, w, d);
            var front = new List<Opening> { Opening.Door(w * 0.5f, 1.6f, 2.6f), Opening.Window(2f, 1.4f, 2.2f, 0.9f), Opening.Window(w - 2f, 1.4f, 2.2f, 0.9f) };
            Shell(t, w, d, h, ToonWall, front, new List<Opening> { Opening.Door(w * 0.7f, 1.2f) }, new List<Opening>(), new List<Opening>(), ToonTrim, new Color(0.45f, 0.4f, 0.36f), 0.35f);
            var st = new KitStyle { wall = mats["stoneDark"], trim = mats["trimStone"], stack = mats["stone"], roof = mats["slate"], facade = mats["trimStone"], facadeZ = d * 0.5f - 0.5f };
            kitStyle[t] = st;
            Roof(t, w, d, h, 2.2f, 0.3f, mats["slate"], mats["stoneDark"], mats["stoneDark"], false);
            var f = BuildKit.Node(t, "Facade", new Vector3(0, 0, d * 0.5f)).transform;
            for (int i = 0; i < 4; i++) Deco(f, "Pilaster", new Vector3(-w * 0.5f + 0.5f + i * (w - 1f) / 3f, h * 0.5f, 0.12f), new Vector3(0.5f, h, 0.24f), ToonTrim, 0.02f);
            Deco(f, "Cornice", new Vector3(0, h - 0.2f, 0.2f), new Vector3(w + 0.4f, 0.45f, 0.4f), ToonTrim, 0.03f);
            var sign = Sign("Bank", "CAMBRIAN & TAWE BANK", new Color(0.12f, 0.16f, 0.22f), new Color(0.85f, 0.75f, 0.45f), 7f / 0.5f, false);
            SignBoard(f, new Vector3(0, h - 1.0f, 0.3f), 7f, 0.5f, sign, mats["trimBlack"]);
            // steel shutters on every opening and a notice on the door
            foreach (var o in front)
            {
                float x = -w * 0.5f + o.center;
                Part(f, "Shutter", Box(new Vector3(o.width + 0.2f, o.height + 0.1f, 0.05f)), mats["galvanised"], new Vector3(x, o.sill + o.height * 0.5f, 0.06f));
                for (int k = 0; k < Mathf.RoundToInt(o.height / 0.12f); k++)
                    Part(f, "ShutterRib", Box(new Vector3(o.width + 0.2f, 0.02f, 0.03f)), mats["ironDark"], new Vector3(x, o.sill + 0.06f + k * 0.12f, 0.1f), default, false);
            }
            var notice = Sign("BankClosed", "BRANCH CLOSED", new Color(0.92f, 0.92f, 0.9f), new Color(0.15f, 0.15f, 0.2f), 1.6f, false, "This branch has now closed. Nearest branch: Morriston");
            SignBoard(f, new Vector3(0, 1.5f, 0.14f), 0.8f, 0.5f, notice, mats["whitePaint"], 0.01f);
            UrbanKit.Furniture(t);
            var fur = UrbanKit.Furniture(t);
            Counter(fur, new Vector3(0, 0.07f, -1.2f), 0, 6f, new Color(0.35f, 0.26f, 0.18f), new Color(0.2f, 0.2f, 0.22f), B, "lt_store", "Teller's Drawer");
            var safe = Cabinet(fur, new Vector3(w * 0.5f - 1f, 0.07f, -d * 0.5f + 0.6f), 0, new Vector3(1.2f, 1.6f, 0.9f), new Color(0.22f, 0.24f, 0.26f));
            var sc = Container(B, safe, "lt_store", "Bank Vault Safe", 2, 3, null, 0.05f);
            sc.searchTime = 6f; sc.weaponPartsChance = 0.4f;
            DoorLane(t, 0f, d * 0.5f);
            return t;
        }

        // ------------------------------------------------------------------ the pub
        Transform Pub(Vector2 c, float yaw)
        {
            float w = 13f, d = 11f, h = 3.5f;
            var t = KitRoot("Pub_TinplatersArms", c, yaw, w, d);
            var front = new List<Opening> { Opening.Door(w * 0.5f, 1.4f, 2.4f), Opening.Window(2.6f, 2.2f, 1.6f, 0.8f), Opening.Window(w - 2.6f, 2.2f, 1.6f, 0.8f) };
            var back = new List<Opening> { Opening.Door(w * 0.25f, 1.3f) };
            var side = new List<Opening> { Opening.Window(d * 0.5f, 1.2f, 1.3f, 1f) };
            Shell(t, w, d, h, ToonWall, front, back, side, new List<Opening>(side), ToonTrim, new Color(0.4f, 0.3f, 0.22f), 0.3f);
            Solid(t, "UpperFloor", new Vector3(0, h + 0.1f + 1.45f, 0), new Vector3(w, 2.9f, d), ToonWall, 0.03f);
            kitStyle[t] = new KitStyle { wall = mats["render0"], trim = mats["trimBlack"], stack = mats["stone"], roof = mats["slate"] };
            Roof(t, w, d, h + 3.05f, 2.6f, 0.35f, mats["slate"], mats["render0"], mats["render0"], false);
            foreach (float sx in new[] { -1f, 1f })
                Part(t, "Stack", Box(new Vector3(0.9f, 2.4f, 0.9f)), mats["stone"], new Vector3(sx * (w * 0.5f - 0.6f), h + 3.05f + 2.4f, 0f));
            var f = BuildKit.Node(t, "Facade", new Vector3(0, 0, d * 0.5f)).transform;
            // upper windows, black-painted surrounds
            foreach (float x in new[] { -4.2f, 0f, 4.2f })
            {
                Part(f, "Glass", Box(new Vector3(1.1f, 1.3f, 0.05f)), mats["glass"], new Vector3(x, h + 1.6f, 0.02f));
                Part(f, "Sill", Box(new Vector3(1.4f, 0.1f, 0.18f)), mats["trimBlack"], new Vector3(x, h + 0.9f, 0.06f));
                Part(f, "Lintel", Box(new Vector3(1.4f, 0.14f, 0.1f)), mats["trimBlack"], new Vector3(x, h + 2.32f, 0.04f));
            }
            var fascia = Sign("Pub", "The Tinplaters' Arms", new Color(0.1f, 0.1f, 0.11f), new Color(0.88f, 0.76f, 0.45f), 11f / 0.6f, true, "Tafarn y Tunwyr");
            SignBoard(f, new Vector3(0, h + 0.25f, 0.16f), 11f, 0.6f, fascia, mats["trimBlack"]);
            // hanging sign on an iron bracket
            var br = BuildKit.Node(f, "HangingSign", new Vector3(-w * 0.5f + 0.6f, h + 0.9f, 0.1f)).transform;
            Part(br, "Bracket", Box(new Vector3(0.06f, 0.06f, 1.2f)), mats["ironDark"], new Vector3(0, 0.55f, 0.6f));
            var hs = Sign("PubHanging", "Tinplaters' Arms", new Color(0.22f, 0.3f, 0.24f), new Color(0.9f, 0.82f, 0.55f), 1.25f, true);
            var hang = BuildKit.Node(br, "Board", new Vector3(0, -0.05f, 0.85f), 90f).transform;
            SignBoard(hang, Vector3.zero, 0.9f, 0.75f, hs, mats["paint0"], 0.05f);
            var hang2 = BuildKit.Node(br, "Board2", new Vector3(0, -0.05f, 0.85f), -90f).transform;
            SignBoard(hang2, new Vector3(0, 0, 0.06f), 0.9f, 0.75f, hs, mats["paint0"], 0.01f);

            // inside: the bar, stools, tables, the dartboard, barrels, a fire; someone kept a candle going
            var fur = UrbanKit.Furniture(t);
            Counter(fur, new Vector3(-1.5f, 0.07f, -2.2f), 0, 6.5f, new Color(0.32f, 0.2f, 0.12f), new Color(0.25f, 0.16f, 0.1f), B, "lt_kitchen", "Behind the Bar");
            Solid(fur, "BackBar", new Vector3(-1.5f, 1.0f, -d * 0.5f + 0.5f), new Vector3(6.5f, 2f, 0.45f), new Color(0.3f, 0.2f, 0.12f), 0.02f);
            for (int i = 0; i < 12; i++)
                ModelBuilder.Cyl(fur, "CleanBottle", new Vector3(-4.4f + i * 0.5f, 2.2f, -d * 0.5f + 0.55f), 0.04f, 0.3f, i % 3 == 0 ? new Color(0.2f, 0.35f, 0.2f) : new Color(0.45f, 0.3f, 0.15f), default, 0.5f, 0.8f);
            for (int i = 0; i < 4; i++)
            {
                var stool = Model("bar_chair_round_01", fur, t.TransformPoint(new Vector3(-4f + i * 1.5f, 0.07f, -1.2f)), C.R(0, 360), 0.78f);
                if (i == 2 && stool) stool.transform.rotation = Quaternion.Euler(85, yaw, 0);
            }
            for (int i = 0; i < 3; i++)
            {
                var tp = new Vector3(-4f + i * 3.6f, 0.07f, 2.6f);
                var tb = Model("round_wooden_table_02", fur, t.TransformPoint(tp), C.R(0, 90), 0.74f);
                Collide(tb);
                if (tb) LootPoint(B, tb.transform, new Vector3(0, 0.76f / tb.transform.localScale.y, 0), "lt_kitchen", 0.45f);
                for (int k = 0; k < 3; k++)
                {
                    float a = k * 120f + C.R(-20, 20);
                    var cp = tp + new Vector3(Mathf.Cos(a * Mathf.Deg2Rad), 0, Mathf.Sin(a * Mathf.Deg2Rad)) * 0.9f;
                    Model("painted_wooden_chair_01", fur, t.TransformPoint(cp), yaw - a - 90f, 0.9f);
                }
            }
            Model("dartboard", fur, t.TransformPoint(new Vector3(w * 0.5f - 0.32f, 1.73f, 1.5f)), yaw - 90f, 0.46f, 1f, null);
            for (int i = 0; i < 3; i++) Model("wine_barrel_01", fur, t.TransformPoint(new Vector3(w * 0.5f - 0.7f, 0.07f, -3.6f + i * 0.9f)), yaw + C.R(0, 40), 0.9f);
            Solid(fur, "Fireplace", new Vector3(-w * 0.5f + 0.55f, 0.75f, 1.8f), new Vector3(0.8f, 1.5f, 1.8f), new Color(0.45f, 0.43f, 0.4f), 0.02f);
            var cand = BuildKit.Node(t, "CandleLight", new Vector3(-1.5f, 1.45f, -2.0f)).transform;
            ModelBuilder.Cyl(cand, "CleanCandle", new Vector3(0, -0.4f, 0), 0.03f, 0.16f, new Color(0.9f, 0.86f, 0.75f));
            Part(cand, "Flame", MeshFactory.Sphere, mats["bulbWarm"], new Vector3(0, -0.29f, 0), default, false).transform.localScale = new Vector3(0.025f, 0.05f, 0.025f);
            var l = cand.gameObject.AddComponent<Light>();
            l.type = LightType.Point; l.color = new Color(1f, 0.72f, 0.42f); l.range = 7f; l.intensity = 1.6f; l.shadows = LightShadows.None;
            LootPoint(B, t, new Vector3(2.5f, 0.12f, -0.5f), "lt_kitchen", 0.5f);
            var cellar = Cabinet(fur, new Vector3(w * 0.5f - 0.6f, 0.07f, -d * 0.5f + 0.6f), -90, new Vector3(1.2f, 1.9f, 0.6f), new Color(0.3f, 0.22f, 0.15f));
            Container(B, cellar, "lt_store", "Cellar Store", 1, 3, null, 0.2f);
            pubCam = t.TransformPoint(new Vector3(4.6f, 1.65f, 3.9f)); pubTarget = t.TransformPoint(new Vector3(-2.5f, 1.0f, -2.6f));
            DoorLane(t, 0f, d * 0.5f);
            return t;
        }

        // ------------------------------------------------------------------ terraced streets
        void BuildTerraces()
        {
            float off = 3f + 0.15f + 1.6f + 0.05f;
            string[] plan = { "T", "T", "T", "TO", "T", "T", "T", "T", "TO", "T", "T" };
            // Teras Alcan (x = -62), both sides, gaps at the cross streets
            foreach (var (z0, z1) in new[] { (-330f, -255.5f), (-244.5f, -125.5f), (-114.5f, 34.5f) })
            {
                Row(-62f - off, z0, z1, true, plan);
                Row(-62f + off, z0, z1, false, plan);
            }
            foreach (var (z0, z1) in new[] { (-300f, -255.5f), (-244.5f, -125.5f), (-114.5f, 34.5f) })
            {
                Row(-128f - off, z0, z1, true, plan);
                Row(-128f + off, z0, z1, false, plan);
            }
            // Heol y Bryn: one row, looking east over the valley, backs to the hill
            float offB = 2.7f + 0.15f + 1.4f + 0.05f;
            foreach (var (z0, z1) in new[] { (-208f, -125.5f), (-114.5f, 58f) })
                Row(-192f - offB, z0, z1, true, new[] { "T", "T", "TO", "T", "T", "T" });
            // a row along the south side of Stryd y Felin's west end and the north side of Heol Isaf (end terraces)
            Row(-250f - 3f - 0.15f - 1.6f - 0.05f, -114f, -76f, true, new[] { "T", "T", "TO", "T" }, false);
            // back lanes (gwli) behind the high street: a strip of cobbles and the yard walls
            var lanes = new MB();
            foreach (var (x, z0, z1) in new[] { (-30f, -212f, -126f), (-30f, -113f, 33f) })
            {
                Flat(lanes, x - 1.6f, z0, x + 1.6f, z1, 0.03f);
                var wallMb = new MB();
                for (float z = z0; z < z1; z += 5.4f)
                {
                    float zz = Mathf.Min(z + 5.4f, z1);
                    float y = GroundAt(x, z);
                    foreach (float sx in new[] { -1.8f, 1.8f })
                        if (C.rng.Next(100) < 88) wallMb.Box(new Vector3(x + sx, y + 0.9f, (z + zz) * 0.5f), new Vector3(0.3f, 1.8f, zz - z - (C.rng.Next(100) < 25 ? 1.1f : 0f)));
                }
                Emit(town, "YardWalls", wallMb, mats["stone"], C.origin, true);
            }
            Emit(town, "BackLanes", lanes, mats["cobbles"], C.origin, true);
        }

        // ------------------------------------------------------------------ roofs (own mesh, metre UVs)
        /// <summary>Gable roof over a w x d box at height h: ridge along local x when alongX, else along z.
        /// Slate slopes, gable triangles in the wall materials, a ridge cap.</summary>
        void Roof(Transform t, float w, float d, float h, float rise, float overhang, Material roof, Material gableA, Material gableB, bool ridgeAlongZ)
        {
            var slopes = new MB(); var ga = new MB(); var gb = new MB(); var ridge = new MB();
            float L = ridgeAlongZ ? d : w, S = ridgeAlongZ ? w : d;   // ridge length, span
            float hs = S * 0.5f, hl = L * 0.5f + overhang * 0.6f;
            Vector3 M(float along, float across, float y) => ridgeAlongZ ? new Vector3(across, y, along) : new Vector3(along, y, across);
            float drop = overhang * rise / hs;
            foreach (float s in new[] { -1f, 1f })
            {
                var top0 = M(-hl, 0, h + rise + 0.12f); var top1 = M(hl, 0, h + rise + 0.12f);
                var low0 = M(-hl, s * (hs + overhang), h - drop + 0.12f); var low1 = M(hl, s * (hs + overhang), h - drop + 0.12f);
                var up = ridgeAlongZ ? new Vector3(s * rise, hs, 0).normalized : new Vector3(0, hs, s * rise).normalized;
                slopes.Quad(top0, top1, low1, low0, up);
                // underside (eaves seen from the street)
                slopes.Quad(top0 - Vector3.up * 0.14f, top1 - Vector3.up * 0.14f, low1 - Vector3.up * 0.14f, low0 - Vector3.up * 0.14f, -up);
                // fascia edge
                slopes.Quad(low0, low1, low1 - Vector3.up * 0.16f, low0 - Vector3.up * 0.16f, ridgeAlongZ ? new Vector3(s, 0, 0) : new Vector3(0, 0, s));
            }
            foreach (float e in new[] { -1f, 1f })
            {
                var mb = e < 0 ? ga : gb;
                float along = e * L * 0.5f;
                var dir = ridgeAlongZ ? new Vector3(0, 0, e) : new Vector3(e, 0, 0);
                mb.Tri(M(along, -hs, h), M(along, hs, h), M(along, 0, h + rise), dir);
                // verge (the slate edge over the gable)
                foreach (float s in new[] { -1f, 1f })
                    slopes.Quad(M(e * hl, 0, h + rise + 0.12f), M(e * hl, s * (hs + overhang), h - drop + 0.12f), M(e * hl, s * (hs + overhang), h - drop - 0.04f), M(e * hl, 0, h + rise - 0.04f), dir);
            }
            ridge.Box(M(0, 0, h + rise + 0.18f), ridgeAlongZ ? new Vector3(0.32f, 0.16f, L + overhang * 1.2f) : new Vector3(L + overhang * 1.2f, 0.16f, 0.32f));
            Emit(t, "RoofSlates", slopes, roof, Vector3.zero).layer = ZS.Layers.IgnoreRaycast;
            Emit(t, "GableA", ga, gableA, Vector3.zero);
            Emit(t, "GableB", gb, gableB, Vector3.zero);
            Emit(t, "RidgeCap", ridge, mats["slateDark"], Vector3.zero).layer = ZS.Layers.IgnoreRaycast;
        }

        // ------------------------------------------------------------------ Capel Seion
        Transform chapel, bellRope, bellPivot;

        /// <summary>
        /// Capel Seion: a plain valley chapel of grey rubble Pennant stone with yellow-brick dressings round tall
        /// round-headed windows, and a squat square tower in front with a low slate pyramid: deliberately unlike
        /// Morriston's tall-spired, columned Tabernacle. It became the council's evacuation rest centre; the buses never
        /// came, and the congregation barred the tower door from the inside. The vestry door at the back is open.
        /// </summary>
        void BuildChapel()
        {
            float w = 13f, d = 21f, h = 7.2f, hw = w * 0.5f, hd = d * 0.5f;
            const float facadeX = -19f;
            var t = KitRoot("Capel_Seion", new Vector2(facadeX - hd, ChapelZ), 90f, w, d);
            chapel = t;
            var front = new List<Opening> { Opening.Door(hw, 1.6f, 2.8f),
                new Opening(2.4f, 1.3f, 2.0f, 1.0f, true), new Opening(w - 2.4f, 1.3f, 2.0f, 1.0f, true),
                new Opening(2.4f, 1.2f, 2.3f, 4.0f, true), new Opening(w - 2.4f, 1.2f, 2.3f, 4.0f, true) };
            var side = new List<Opening>();
            for (float s = 2.6f; s < d - 2f; s += 4f) side.Add(new Opening(s, 1.4f, 3.4f, 1.5f, true));
            Shell(t, w, d, h, ToonWall, front, new List<Opening> { Opening.Door(w - 2.2f, 1.2f, 2.3f) }, side, new List<Opening>(side), ToonTrim, new Color(0.42f, 0.3f, 0.2f), 0.55f);
            kitStyle[t] = new KitStyle { wall = mats["stone"], trim = mats["brickYellow"], stack = mats["stone"], roof = mats["slate"], litWindows = true };
            Roof(t, w, d, h + 0.1f, 4.6f, 0.35f, mats["slate"], mats["stone"], mats["stone"], true);
            var f = BuildKit.Node(t, "Facade", new Vector3(0, 0, hd)).transform;
            // yellow-brick round heads and lit glass in every window (the generator still runs: the beacon at dusk)
            foreach (var o in front)
            {
                if (!o.window) continue;
                float x = -hw + o.center;
                ArchHead(f, new Vector3(x, o.sill + o.height, 0f), o.width, mats["glassLit"], mats["brickYellow"]);
                Part(f, "Glass", Box(new Vector3(o.width, o.height, 0.04f)), mats["glassLit"], new Vector3(x, o.sill + o.height * 0.5f, -0.28f), default, false);
            }
            foreach (float zz in new[] { -1f, 1f })
                foreach (var o in side)
                {
                    float z = zz > 0 ? (hd - 0.55f - o.center) : (-hd + 0.55f + o.center);
                    var sn = BuildKit.Node(t, "SideArch", new Vector3(zz * hw, 0, z), zz * 90f).transform;
                    ArchHead(sn, new Vector3(0, o.sill + o.height, 0f), o.width, mats["glassLit"], mats["brickYellow"]);
                    bool broken = C.Chance(0.2f);
                    if (!broken) Part(sn, "Glass", Box(new Vector3(o.width, o.height, 0.04f)), mats["glassLit"], new Vector3(0, o.sill + o.height * 0.5f, -0.28f), default, false);
                }
            // the tower: 4.8 m square, 14 m to the eaves, a low pyramid; the belfry has louvred openings
            float tw = 4.8f, th = 14f, thw = tw * 0.5f;
            var tower = BuildKit.Node(t, "Tower", new Vector3(0, 0, hd + thw - 0.3f)).transform;
            var tWalls = BuildKit.Node(tower, "Walls", new Vector3(0, 0.05f, 0)).transform;
            float tt = 0.6f;
            var tf = new List<Opening> { Opening.Door(thw, 1.4f, 2.6f), new Opening(thw, 1.1f, 2.4f, 10.0f, true), new Opening(thw, 0.4f, 1.2f, 5.2f, true) };
            var tb = new List<Opening> { Opening.Door(thw, 1.6f, 2.7f), new Opening(thw, 1.1f, 2.4f, 10.0f, true) };
            var ts = new List<Opening> { new Opening(thw - tt, 1.1f, 2.4f, 10.0f, true), new Opening(thw - tt, 0.4f, 1.2f, 5.2f, true) };
            Wall(tWalls, new Vector3(-thw, 0, thw - tt / 2), new Vector3(thw, 0, thw - tt / 2), th, tt, ToonWall, tf, ToonTrim);
            Wall(tWalls, new Vector3(thw, 0, -thw + tt / 2), new Vector3(-thw, 0, -thw + tt / 2), th, tt, ToonWall, tb, ToonTrim);
            Wall(tWalls, new Vector3(-thw + tt / 2, 0, -thw + tt), new Vector3(-thw + tt / 2, 0, thw - tt), th, tt, ToonWall, new List<Opening>(ts), ToonTrim);
            Wall(tWalls, new Vector3(thw - tt / 2, 0, thw - tt), new Vector3(thw - tt / 2, 0, -thw + tt), th, tt, ToonWall, new List<Opening>(ts), ToonTrim);
            Block(tower, "TowerFloor", new Vector3(0, 0.04f, 0), new Vector3(tw - 0.4f, 0.08f, tw - 0.4f), mats["flags"]);
            Part(tower, "StringCourse", Box(new Vector3(tw + 0.25f, 0.28f, tw + 0.25f)), mats["brickYellow"], new Vector3(0, 9.6f, 0));
            Part(tower, "Cornice", Box(new Vector3(tw + 0.4f, 0.35f, tw + 0.4f)), mats["trimStone"], new Vector3(0, th + 0.15f, 0));
            var pyr = new MB();
            var apex = new Vector3(0, th + 0.3f + 2.2f, 0);
            float e = thw + 0.35f;
            pyr.Tri(new Vector3(-e, th + 0.3f, e), new Vector3(e, th + 0.3f, e), apex, new Vector3(0, 1, 1));
            pyr.Tri(new Vector3(e, th + 0.3f, -e), new Vector3(-e, th + 0.3f, -e), apex, new Vector3(0, 1, -1));
            pyr.Tri(new Vector3(-e, th + 0.3f, -e), new Vector3(-e, th + 0.3f, e), apex, new Vector3(-1, 1, 0));
            pyr.Tri(new Vector3(e, th + 0.3f, e), new Vector3(e, th + 0.3f, -e), apex, new Vector3(1, 1, 0));
            Emit(tower, "RoofSlates", pyr, mats["slate"], Vector3.zero).layer = ZS.Layers.IgnoreRaycast;
            Part(tower, "Finial", Box(new Vector3(0.05f, 1.4f, 0.05f)), mats["ironDark"], apex + Vector3.up * 0.7f, default, false);
            Part(tower, "Vane", Box(new Vector3(0.9f, 0.25f, 0.02f)), mats["ironDark"], apex + Vector3.up * 1.2f, new Vector3(0, 30, 0), false);
            // louvres in the belfry openings
            foreach (var (pos, yaw) in new[] { (new Vector3(0, 0, thw), 0f), (new Vector3(0, 0, -thw), 0f), (new Vector3(thw, 0, 0), 90f), (new Vector3(-thw, 0, 0), 90f) })
                for (int i = 0; i < 4; i++)
                    Part(tower, "Board", Box(new Vector3(1.05f, 0.05f, 0.32f)), mats["planks"], pos * 0.92f + new Vector3(0, 10.45f + i * 0.55f, 0), new Vector3(35f, yaw, 0), false);
            Log("chapel: before its sign");
            var tablet = Sign("Seion", "CAPEL SEION", new Color(0.2f, 0.21f, 0.22f), new Color(0.88f, 0.84f, 0.66f), 2.4f / 0.9f, true, "1868");
            SignBoard(tower, new Vector3(0, 3.6f, thw + 0.04f), 2.4f, 0.9f, tablet, mats["trimStone"], 0.08f);
            ArchHead(tower, new Vector3(0, 2.65f, thw), 1.4f, mats["paint2"], mats["brickYellow"]);
            // the tower door, barred from the inside: shut leaves, planks nailed across behind them, nothing gets through
            Part(tower, "Door", Box(new Vector3(1.4f, 2.6f, 0.08f)), mats["paint2"], new Vector3(0, 1.35f, thw - 0.32f));
            for (int i = 0; i < 4; i++)
                Part(tower, "Board", Box(new Vector3(1.9f, 0.18f, 0.04f)), mats["planks"], new Vector3(0, 0.6f + i * 0.55f, thw - 0.42f), new Vector3(0, 0, C.R(-9f, 9f)));
            var bar = BuildKit.Node(tower, "BarredDoor", new Vector3(0, 1.4f, thw - 0.35f)).AddComponent<BoxCollider>();
            bar.size = new Vector3(1.6f, 2.8f, 0.3f);
            Block(tower, "Step", new Vector3(0, -0.05f, thw + 0.6f), new Vector3(2.2f, 0.3f, 1.0f), mats["trimStone"]);
            // the bell, and the rope that comes down to the tower floor: the crescendo
            bellPivot = BuildKit.Node(tower, "BellPivot", new Vector3(0, 12.3f, 0)).transform;
            var bell = new MB();
            bell.Tube(new Vector3(0, -1.0f, 0), 0.55f, 0.32f, 0.78f, 22, false);
            bell.Tube(new Vector3(0, -0.22f, 0), 0.32f, 0.12f, 0.2f, 16, true);
            Emit(bellPivot, "Bell", bell, mats["bronze"], Vector3.zero);
            Part(bellPivot, "Yoke", Box(new Vector3(1.6f, 0.14f, 0.18f)), mats["planks"], new Vector3(0, 0.02f, 0));
            Part(tower, "BellFrame", Box(new Vector3(3.6f, 0.25f, 0.25f)), mats["planks"], new Vector3(0, 12.35f, 0));
            bellRope = BuildKit.Node(tower, "BellRope", new Vector3(0.9f, 0f, -0.6f)).transform;
            Part(bellRope, "Rope", Box(new Vector3(0.035f, 9.6f, 0.035f)), mats["planks"], new Vector3(0, 6.6f, 0), default, false);
            Part(bellRope, "Sally", Box(new Vector3(0.09f, 0.6f, 0.09f)), mats["paint1"], new Vector3(0, 1.9f, 0), default, false);
            kitStyle[tower] = new KitStyle { wall = mats["stone"], trim = mats["brickYellow"], stack = mats["stone"], roof = mats["slate"], litWindows = true };
            // forecourt railings on a low stone wall, gate open
            var rail = BuildKit.Node(town, "ChapelRailings", Vector3.zero).transform;
            float rx(float z) => RoadX("Heol Fawr", z) - 6.9f;
            for (float z = ChapelZ - 10f; z <= ChapelZ + 10f; z += 0.4f)
            {
                if (Mathf.Abs(z - ChapelZ) < 1.6f) continue;
                Part(rail, "Rail", Box(new Vector3(0.03f, 1.1f, 0.03f)), mats["ironDark"], G(rx(z), z, 0.95f), default, false);
            }
            foreach (var (z0, z1) in new[] { (ChapelZ - 10f, ChapelZ - 1.6f), (ChapelZ + 1.6f, ChapelZ + 10f) })
            {
                float zc = (z0 + z1) * 0.5f;
                Block(rail, "GardenWall", G(rx(zc), zc, 0.3f), new Vector3(0.4f, 0.6f, z1 - z0), mats["stoneDark"]);
                Part(rail, "RailTop", Box(new Vector3(0.05f, 0.05f, z1 - z0)), mats["ironDark"], G(rx(zc), zc, 1.5f), default, false);
            }
            // inside: the rest centre. Pews pushed to the walls, camp beds in rows, relief boxes, notices, the dead covered
            var fur = UrbanKit.Furniture(t);
            for (int r = 0; r < 8; r++)
                foreach (float sx in new[] { -1f, 1f })
                    Solid(fur, "Pew", new Vector3(sx * (hw - 0.75f), 0.3f, hd - 3.2f - r * 1.9f), new Vector3(0.6f, 0.5f, 1.6f), new Color(0.32f, 0.22f, 0.14f), 0.02f);
            int cots = 0;
            for (int r = 0; r < 5; r++)
                for (int c = 0; c < 3; c++)
                {
                    var cp = new Vector3(-2.6f + c * 2.6f, 0.07f, hd - 4f - r * 2.9f);
                    var cot = Solid(fur, "CampBed", cp + new Vector3(0, 0.3f, 0), new Vector3(0.72f, 0.1f, 1.9f), new Color(0.3f, 0.36f, 0.3f), 0.02f, new Vector3(0, C.R(-6f, 6f), 0));
                    foreach (float lx in new[] { -0.3f, 0.3f }) foreach (float lz in new[] { -0.85f, 0.85f })
                        Deco(cot.transform, "Leg", new Vector3(lx, -0.17f, lz), new Vector3(0.03f, 0.3f, 0.03f), new Color(0.45f, 0.46f, 0.47f), 0.01f);
                    if (cots++ % 3 == 0) Deco(cot.transform, "Blanket", new Vector3(0, 0.07f, 0.2f), new Vector3(0.74f, 0.04f, 1.2f), new Color(0.42f, 0.18f, 0.16f), 0.01f);
                    if (cots % 5 == 2) Container(B, cot, "lt_house", "Camp Bed Bag", 0, 2, null, 0.4f);
                    if (cots % 7 == 3) SheetBody(fur, t.TransformPoint(cp + new Vector3(0, 0.36f, 0)), t.eulerAngles.y, false);
                }
            for (int i = 0; i < 6; i++)
            {
                var box = Solid(fur, "Cardboard", new Vector3(-hw + 1.0f + (i % 3) * 0.65f, 0.31f + (i / 3) * 0.5f, -hd + 1.2f), new Vector3(0.6f, 0.48f, 0.55f), new Color(0.62f, 0.5f, 0.36f), 0.02f, new Vector3(0, C.R(-8, 8), 0));
                if (i < 3) Container(B, box, "lt_clinic", "Relief Supplies", 1, 2, null, 0.2f);
            }
            var urnTable = Table(fur, new Vector3(hw - 1.4f, 0.07f, -hd + 1.4f), 0, new Vector3(1.8f, 0.76f, 0.7f), new Color(0.72f, 0.72f, 0.7f));
            ModelBuilder.Cyl(urnTable.transform, "CleanUrn", new Vector3(-0.4f, 1.0f, 0), 0.16f, 0.45f, new Color(0.7f, 0.7f, 0.72f), default, 1f, 0.6f);
            LootPoint(B, urnTable.transform, new Vector3(0.4f, 0.82f, 0), "lt_kitchen", 0.6f);
            Solid(fur, "Pulpit", new Vector3(0, 1.1f, -hd + 1.3f), new Vector3(2.2f, 2.2f, 1.2f), new Color(0.3f, 0.2f, 0.12f), 0.03f);
            var notes = Sign("Notices", "BWS 4PM", new Color(0.86f, 0.84f, 0.78f), new Color(0.12f, 0.12f, 0.2f), 1.5f, false, "Names on the list - wait for your name - Duw a'n helpo");
            SignBoard(fur, new Vector3(0, 2.0f, -hd + 0.62f), 1.8f, 1.2f, notes, mats["planks"], 0.03f).transform.localRotation = Quaternion.identity;
            var vestry = Cabinet(fur, new Vector3(-hw + 1f, 0.07f, -hd + 2.4f), 90, new Vector3(1.4f, 1.9f, 0.55f), new Color(0.3f, 0.2f, 0.12f));
            Container(B, vestry, "lt_clinic", "Vestry Cupboard", 1, 3, null, 0.1f);
            for (int i = 0; i < 2; i++)
            {
                var lp = BuildKit.Node(t, "ChapelLight", new Vector3(0, 5.6f, hd * 0.45f - i * hd * 0.9f)).transform;
                Part(lp, "Bulb", MeshFactory.Sphere, mats["bulbWarm"], Vector3.zero, default, false).transform.localScale = Vector3.one * 0.22f;
                var l = lp.gameObject.AddComponent<Light>();
                l.type = LightType.Point; l.color = new Color(1f, 0.74f, 0.47f); l.range = 13f; l.intensity = 1.8f; l.shadows = LightShadows.None;
            }
            DoorLane(t, w * 0.5f - 2.2f, -hd);
        }

        /// <summary>x of a road's centre line at a given z (for roads that run north-south).</summary>
        float RoadX(string name, float z)
        {
            var r = roads.Find(o => o.name == name);
            if (r == null) return 0f;
            for (int i = 0; i + 1 < r.pts.Count; i++)
            {
                var a = r.pts[i]; var b = r.pts[i + 1];
                if ((z - a.y) * (z - b.y) <= 0f && Mathf.Abs(b.y - a.y) > 1e-4f) return Mathf.Lerp(a.x, b.x, (z - a.y) / (b.y - a.y));
            }
            return z < r.pts[0].y ? r.pts[0].x : r.pts[r.pts.Count - 1].x;
        }

        /// <summary>The graveyard round the chapel: slate headstones in rows, a few chest tombs and kerbed graves, a wall.</summary>
        void BuildGraveyard()
        {
            var gy = BuildKit.Node(town, "Graveyard", Vector3.zero).transform;
            var slate = new MB(); var stone = new MB(); var wall = new MB();
            float x0 = -82f, x1 = -14f, z0 = 54f, z1 = 150f;
            for (float x = x0 + 2f; x < x1 - 1f; x += 2.3f)
                for (float z = z0 + 2f; z < z1 - 1f; z += 2.9f)
                {
                    float px = x + C.R(-0.25f, 0.25f), pz = z + C.R(-0.2f, 0.2f);
                    if (px > -44f && pz > ChapelZ - 10f && pz < ChapelZ + 10f) continue;           // the chapel and its paths
                    if (px > -24f) continue;                                                          // the forecourt
                    if (Mathf.Abs(pz - ChapelZ) < 1.4f || C.Chance(0.22f)) continue;                  // the centre path, gaps
                    float y = GroundAt(px, pz);
                    float lean = C.R(-9f, 9f);
                    int kind = C.Ri(0, 10);
                    var c = new Vector3(px, y, pz);
                    if (kind < 7)
                    {
                        float hgt = C.R(0.7f, 1.15f), wid = C.R(0.5f, 0.75f);
                        var q = Quaternion.Euler(lean, 0, C.R(-4f, 4f));
                        AddRotBox(slate, c + q * new Vector3(0, hgt * 0.5f - 0.1f, 0), new Vector3(wid, hgt, 0.07f), q);
                    }
                    else if (kind < 9)
                    {
                        stone.Box(c + new Vector3(0, 0.08f, 0.9f), new Vector3(0.9f, 0.16f, 1.9f));
                        stone.Box(c + new Vector3(0, 0.45f, -0.05f), new Vector3(0.8f, 0.9f, 0.14f));
                    }
                    else
                    {
                        stone.Box(c + new Vector3(0, 0.35f, 0.9f), new Vector3(1.0f, 0.7f, 2.0f));
                        stone.Box(c + new Vector3(0, 0.74f, 0.9f), new Vector3(1.15f, 0.08f, 2.15f));
                    }
                }
            // boundary wall with a gate on Heol y Capel and one from the forecourt
            void WallRun(Vector2 a, Vector2 b)
            {
                float len = (b - a).magnitude; var d = (b - a) / len;
                for (float s = 0; s < len; s += 2f)
                {
                    var p = a + d * (s + 1f);
                    if (Mathf.Abs(p.x + 40f) < 1.6f && Mathf.Abs(p.y - z0) < 0.5f) continue;
                    float y = GroundAt(p.x, p.y);
                    wall.Box(new Vector3(p.x, y + 0.6f, p.y), new Vector3(Mathf.Abs(d.x) > 0.5f ? 2.02f : 0.45f, 1.2f, Mathf.Abs(d.x) > 0.5f ? 0.45f : 2.02f));
                }
            }
            WallRun(new Vector2(x0, z0), new Vector2(-24f, z0)); WallRun(new Vector2(x0, z1), new Vector2(-24f, z1));
            WallRun(new Vector2(x0, z0), new Vector2(x0, z1));
            Emit(gy, "Headstones", slate, mats["stoneDark"], C.origin, true);
            Emit(gy, "Tombs", stone, mats["trimStone"], C.origin, true);
            Emit(gy, "GraveyardWall", wall, mats["stone"], C.origin, true);
        }

        static void AddRotBox(MB mb, Vector3 c, Vector3 size, Quaternion q)
        {
            var tmp = new MB();
            tmp.Box(Vector3.zero, size);
            int s = mb.v.Count;
            for (int i = 0; i < tmp.v.Count; i++) { mb.v.Add(c + q * tmp.v[i]); mb.n.Add(q * tmp.n[i]); mb.uv.Add(tmp.uv[i]); }
            foreach (var t in tmp.t) mb.t.Add(s + t);
        }

        /// <summary>Semicircular head over an opening: a half-disc infill and a moulded ring.</summary>
        void ArchHead(Transform p, Vector3 springCentre, float width, Material infill, Material ring)
        {
            float r = width * 0.5f;
            springCentre += Vector3.forward * 0.03f;   // off the wall face (no z-fighting)
            var fill = new MB(); var ringMb = new MB();
            const int seg = 12;
            for (int i = 0; i < seg; i++)
            {
                float a0 = Mathf.PI * i / seg, a1 = Mathf.PI * (i + 1) / seg;
                var p0 = new Vector3(Mathf.Cos(a0) * r, Mathf.Sin(a0) * r, 0); var p1 = new Vector3(Mathf.Cos(a1) * r, Mathf.Sin(a1) * r, 0);
                fill.Tri(springCentre, springCentre + p0, springCentre + p1, Vector3.forward);
                var q0 = p0 * ((r + 0.22f) / r); var q1 = p1 * ((r + 0.22f) / r);
                var o = Vector3.forward * 0.1f;
                ringMb.Quad(springCentre + p0 + o, springCentre + p1 + o, springCentre + q1 + o, springCentre + q0 + o, Vector3.forward);
                ringMb.Quad(springCentre + q0, springCentre + q1, springCentre + q1 + o, springCentre + q0 + o, (q0 + q1).normalized);
            }
            Emit(p, "ArchFill", fill, infill, Vector3.zero);
            Emit(p, "ArchRing", ringMb, ring, Vector3.zero);
        }

        // ------------------------------------------------------------------ Y Mans (the minister's house): the safehouse
        Vector3 safeCam, safeTarget;
        Vector3 SafeCam() => safeCam; Vector3 SafeTarget() => safeTarget;

        void BuildManse()
        {
            float w = 9.6f, d = 8.4f, h = 3.0f, hw = w * 0.5f, hd = d * 0.5f;
            var t = KitRoot("Y_Mans_Safehouse", new Vector2(-24f, 224f), 90f, w, d);
            safehouseRoot = t;
            var front = new List<Opening> { Opening.Door(hw, 1.2f, 2.3f), Opening.Window(2.1f, 1.4f, 1.5f, 0.9f), Opening.Window(w - 2.1f, 1.4f, 1.5f, 0.9f) };
            var back = new List<Opening> { Opening.Window(2.4f, 1.1f, 1.1f, 1.1f), Opening.Door(w - 2.4f, 1.1f, 2.2f) };
            var side = new List<Opening> { Opening.Window(d * 0.5f, 1.1f, 1.2f, 1f) };
            Shell(t, w, d, h, ToonWall, front, back, side, new List<Opening>(side), ToonTrim, new Color(0.42f, 0.3f, 0.2f), 0.3f);
            Solid(t, "UpperFloor", new Vector3(0, h + 0.1f + 1.4f, 0), new Vector3(w, 2.8f, d), ToonWall, 0.03f);
            kitStyle[t] = new KitStyle { wall = mats["stoneDark"], trim = mats["trimCream"], stack = mats["stone"], roof = mats["slate"] };
            Roof(t, w, d, h + 2.95f, 2.4f, 0.4f, mats["slate"], mats["stoneDark"], mats["stoneDark"], false);
            foreach (float sx in new[] { -1f, 1f })
            {
                Part(t, "Stack", Box(new Vector3(0.8f, 2.2f, 1.0f)), mats["stone"], new Vector3(sx * (hw - 0.4f), h + 2.95f + 2.2f, 0));
                foreach (float z in new[] { -0.2f, 0.2f }) Part(t, "Pot", MeshFactory.Cylinder, mats["terracotta"], new Vector3(sx * (hw - 0.4f), h + 2.95f + 3.45f, z)).transform.localScale = new Vector3(0.22f, 0.2f, 0.22f);
            }
            var f = BuildKit.Node(t, "Facade", new Vector3(0, 0, hd)).transform;
            foreach (float x in new[] { -2.7f, 2.7f })
            {
                Part(f, "Glass", Box(new Vector3(1.2f, 1.4f, 0.05f)), mats["glass"], new Vector3(x, h + 1.6f, 0.02f));
                Part(f, "Sill", Box(new Vector3(1.5f, 0.12f, 0.2f)), mats["trimCream"], new Vector3(x, h + 0.85f, 0.07f));
                Part(f, "Lintel", Box(new Vector3(1.5f, 0.2f, 0.12f)), mats["trimCream"], new Vector3(x, h + 2.4f, 0.05f));
            }
            var plate = Sign("Mans", "Y Mans", new Color(0.18f, 0.18f, 0.2f), new Color(0.88f, 0.84f, 0.7f), 2f, true);
            SignBoard(f, new Vector3(1.4f, 1.9f, 0.08f), 0.6f, 0.3f, plate, mats["trimBlack"], 0.02f);
            // the door stands half open; sandbags and boards inside; a lantern burns on the table
            // MAP010: the leaf stood 65 degrees open across the doorway (hinged on the outer face line); it now hangs on the
            // inner corner of the right jamb (x 0.6, z -0.3), swung 95 degrees along the hall wall, clear of the opening
            Part(f, "Door", Box(new Vector3(1.1f, 2.2f, 0.07f)), mats["paint0"], new Vector3(0.635f + 0.55f * 0.087f, 1.15f, -0.3f - 0.55f * 0.996f), new Vector3(0, -85, 0));
            Block(f, "Step", new Vector3(0, -0.05f, 0.4f), new Vector3(2f, 0.3f, 0.8f), mats["trimStone"]);
            // the garden wall and gate piers onto the road
            var gw = new MB();
            gw.Box(new Vector3(-hw - 0.2f + 3.2f * 0.5f, 0.45f, hd + 4.4f), new Vector3(3.6f, 0.9f, 0.35f));
            gw.Box(new Vector3(hw + 0.2f - 3.2f * 0.5f, 0.45f, hd + 4.4f), new Vector3(3.6f, 0.9f, 0.35f));
            Emit(t, "GardenWallFront", gw, mats["stone"], Vector3.zero, true);
            UrbanKit.Furniture(t);
            SafehouseDressing(t, w, d);
            DoorLane(t, 0, hd);
        }

        void SafehouseDressing(Transform t, float w, float d)
        {
            var fur = UrbanKit.Furniture(t);
            float hw = w * 0.5f, hd = d * 0.5f;
            foreach (float x in new[] { -hw + 2.1f, hw - 2.1f })
                for (int i = 0; i < 4; i++)
                    Deco(t, "Board", new Vector3(x, 1.05f + i * 0.4f, hd - 0.32f), new Vector3(1.6f, 0.18f, 0.03f), UrbanKit.Boards * C.R(0.85f, 1.1f), 0.01f, new Vector3(0, 0, C.R(-6f, 6f)));
            for (int i = 0; i < 6; i++)
                Deco(fur, "Sandbag", new Vector3(-1.5f + (i % 3) * 0.55f, 0.2f + (i / 3) * 0.24f, hd - 1.0f), new Vector3(0.55f, 0.24f, 0.32f), new Color(0.6f, 0.55f, 0.42f), 0.1f, new Vector3(0, C.R(-8f, 8f), 0));
            Deco(fur, "Mattress", new Vector3(hw - 1.1f, 0.2f, -hd + 1.4f), new Vector3(1.0f, 0.2f, 1.95f), new Color(0.74f, 0.72f, 0.64f), 0.08f, new Vector3(0, 90, 0));
            Deco(fur, "SleepingBag", new Vector3(hw - 1.1f, 0.34f, -hd + 1.6f), new Vector3(0.8f, 0.12f, 1.5f), new Color(0.2f, 0.32f, 0.36f), 0.06f, new Vector3(0, 86, 0));
            var tb = Table(fur, new Vector3(-hw + 1.4f, 0.07f, -0.6f), 90, new Vector3(1.4f, 0.76f, 0.8f), new Color(0.4f, 0.28f, 0.18f));
            LootPoint(B, tb.transform, new Vector3(-0.3f, 0.82f, 0), "lt_house", 0.8f);
            Deco(tb.transform, "Radio", new Vector3(0.35f, 0.9f, 0.05f), new Vector3(0.3f, 0.18f, 0.12f), new Color(0.2f, 0.2f, 0.22f), 0.02f, new Vector3(0, 15, 0));
            Deco(tb.transform, "Paper", new Vector3(0f, 0.8f, -0.1f), new Vector3(0.3f, 0.005f, 0.21f), new Color(0.9f, 0.88f, 0.8f), 0.002f, new Vector3(0, -12, 0), 0f);
            var lamp = BuildKit.Node(tb.transform, "Lantern", new Vector3(0, 1.02f, 0.2f)).transform;
            ModelBuilder.Cyl(lamp, "CleanLanternBase", new Vector3(0, -0.12f, 0), 0.07f, 0.1f, new Color(0.15f, 0.3f, 0.2f), default, 1f, 0.4f);
            Part(lamp, "LanternGlow", MeshFactory.Sphere, mats["bulbWarm"], Vector3.zero, default, false).transform.localScale = new Vector3(0.11f, 0.15f, 0.11f);
            lamp.gameObject.layer = ZS.Layers.IgnoreRaycast;
            var l = lamp.gameObject.AddComponent<Light>();
            l.type = LightType.Point; l.color = new Color(1f, 0.76f, 0.48f); l.range = 8f; l.intensity = 2.4f; l.shadows = LightShadows.Soft;
            Chair(fur, new Vector3(-hw + 2.2f, 0.07f, -0.6f), -90, new Color(0.4f, 0.28f, 0.18f));
            var crate = Solid(fur, "Crate", new Vector3(hw - 0.62f, 0.45f, 0.4f), new Vector3(0.9f, 0.75f, 0.7f), new Color(0.36f, 0.4f, 0.28f), 0.04f);
            Container(B, crate, "lt_clinic", "Supply Crate", 1, 3, null, 0.05f);
            var cab = Cabinet(fur, new Vector3(0.5f, 0.07f, -hd + 0.45f), 0, new Vector3(1.6f, 1.9f, 0.5f), new Color(0.4f, 0.28f, 0.18f));
            Container(B, cab, "lt_kitchen", "Larder", 1, 3, null, 0.1f);
            for (int i = 0; i < 3; i++)
                ModelBuilder.Cyl(fur, "CleanWaterDrum", new Vector3(-hw + 0.6f + i * 0.5f, 0.42f, -hd + 0.5f), 0.22f, 0.7f, new Color(0.2f, 0.4f, 0.62f), default, 1f, 0.3f);
            // MAP010: on the side wall's inner face (-hw + 0.3); it stood 2.25 cm off it
            var map = BuildKit.Node(t, "MapBoard", new Vector3(-hw + 0.3f + 0.0075f, 1.55f, 1.6f), 90).transform;
            // MAP010: a printed, marked-up map instead of a flat cream box
            Deco(map, "MapBacking", Vector3.zero, new Vector3(1.36f, 0.96f, 0.015f), new Color(0.24f, 0.17f, 0.11f), 0.005f, default, 0f);
            SignPainter.Face(map, "MapFace", new Vector3(0f, 0f, 0.0085f), Quaternion.identity, 1.3f, 0.9f, SignPainter.Map("CWMTAWE", 11, 1.3f / 0.9f));
            for (int i = 0; i < 5; i++)
                Deco(map, "Paper", new Vector3(C.R(-0.5f, 0.5f), C.R(-0.3f, 0.3f), 0.012f), new Vector3(0.09f, 0.09f, 0.004f), new Color(0.7f, 0.12f, 0.1f), 0.03f, default, 0f);
            BuildKit.Node(t, "Safehouse_riverside", new Vector3(0f, 0.12f, 0.8f), 0f).AddComponent<SpawnMarker>();
            if (GraffitiKit.Ready) { var fc = t.Find("Facade"); GraffitiKit.Tag(fc, new Vector3(-2.6f, 1.6f, 0.06f), 0.8f, B, GraffitiKit.Safe, 1.2f); }
            safeCam = t.TransformPoint(new Vector3(hw - 1.0f, 1.65f, hd - 1.2f)); safeTarget = t.TransformPoint(new Vector3(-hw + 1.2f, 0.9f, -1.2f));
        }
    }
}
