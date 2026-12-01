using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace ZS.EditorTools.World
{
    /// <summary>Crymlyn Bog: everything people built here, from the reserve centre to the refinery's flare stack.</summary>
    public partial class BogRegion
    {
        // ==================================================================== local-frame helpers
        static Matrix4x4 Frame(Vector3 at, float yaw, float pitch = 0f, float roll = 0f) => Matrix4x4.TRS(at, Quaternion.Euler(pitch, yaw, roll), Vector3.one);

        void LBox(Geo g, string mat, Matrix4x4 m, Vector3 c, Vector3 size, Vector3 euler = default, float uvMul = 1f, bool bottom = false)
        {
            var w = m.MultiplyPoint3x4(c);
            g.anchor = w;
            g.Box(mat, w, m.rotation * Quaternion.Euler(euler), size, uvMul, new Vector2(c.x + c.z, c.y), bottom);
        }

        GameObject LCol(Matrix4x4 m, string name, Vector3 c, Vector3 size, Vector3 euler = default, int layer = 0)
            => Col(colliders, name, m.MultiplyPoint3x4(c), m.rotation * Quaternion.Euler(euler), size, layer);

        void LBeam(Geo g, string mat, Matrix4x4 m, Vector3 a, Vector3 b, float w, float h, float uvMul = 1f)
        {
            var wa = m.MultiplyPoint3x4(a);
            g.anchor = wa;
            g.Beam(mat, wa, m.MultiplyPoint3x4(b), w, h, uvMul);
        }

        void LTube(Geo g, string mat, Matrix4x4 m, Vector3 a, Vector3 b, float r, int sides = 8, bool caps = true)
        {
            var wa = m.MultiplyPoint3x4(a);
            g.anchor = wa;
            g.Cylinder(mat, wa, m.MultiplyPoint3x4(b), r, sides, 1f, caps);
        }

        /// <summary>A wall from a to b (local, at floor level) with openings (x = centre along the wall, y = width,
        /// z = height, w = sill), timber frames round each opening, a collider per solid piece.</summary>
        void LWall(Geo g, string mat, Matrix4x4 m, Vector3 a, Vector3 b, float h, float t, IList<Vector4> ops, string colName, string frameMat = "PlanksWet", bool grime = false)
        {
            var d = b - a; d.y = 0f;
            float len = d.magnitude;
            var dir = d / len;
            var rot = Quaternion.LookRotation(dir);
            var outward = Vector3.Cross(dir, Vector3.up);   // walls run clockwise seen from above: the outside is on the left
            var list = new List<Vector4>(ops ?? new Vector4[0]);
            list.Sort((p, q) => p.x.CompareTo(q.x));
            void Piece(float s0, float s1, float y0, float y1)
            {
                if (s1 - s0 < 0.02f || y1 - y0 < 0.02f) return;
                var c = a + dir * ((s0 + s1) * 0.5f) + Vector3.up * ((y0 + y1) * 0.5f);
                var size = new Vector3(t, y1 - y0, s1 - s0);
                var w = m.MultiplyPoint3x4(c);
                g.anchor = w;
                g.Box(mat, w, m.rotation * rot, size, 1f, new Vector2(s0, y0), false);
                Col(colliders, colName, w, m.rotation * rot, size);
                if (grime)
                {
                    // the weathering overlay on the outside face: u in metres / 3 along the wall, v = height / wall height
                    Vector3 Pt(float s, float y) => m.MultiplyPoint3x4(a + dir * s + Vector3.up * y + outward * (t * 0.5f + 0.012f));
                    g.Quad("Grime", Pt(s1, y1), Pt(s0, y1), Pt(s0, y0), Pt(s1, y0),
                        new Vector2(s1 / 3f, y1 / h), new Vector2(s0 / 3f, y1 / h), new Vector2(s0 / 3f, y0 / h), new Vector2(s1 / 3f, y0 / h));
                }
            }
            float cur = 0f;
            foreach (var o in list)
            {
                float s0 = Mathf.Clamp(o.x - o.y * 0.5f, 0f, len), s1 = Mathf.Clamp(o.x + o.y * 0.5f, 0f, len);
                if (o.w <= 0f) AuditDoor(m, a + dir * o.x, outward, o.y, o.z, t);   // MAP010: the audit checks every doorway
                Piece(cur, s0, 0f, h);
                if (o.w > 0f) Piece(s0, s1, 0f, o.w);
                Piece(s0, s1, o.w + o.z, h);
                cur = s1;
                if (frameMat != null)
                {
                    var mid = a + dir * o.x;
                    float fw = 0.08f, fd = t + 0.06f;
                    LBox(g, frameMat, m, mid + Vector3.up * (o.w + o.z + fw * 0.5f), new Vector3(fd, fw, o.y + fw * 2f), rot.eulerAngles);
                    LBox(g, frameMat, m, mid - dir * (o.y * 0.5f + fw * 0.5f) + Vector3.up * (o.w + o.z * 0.5f), new Vector3(fd, o.z, fw), rot.eulerAngles);
                    LBox(g, frameMat, m, mid + dir * (o.y * 0.5f + fw * 0.5f) + Vector3.up * (o.w + o.z * 0.5f), new Vector3(fd, o.z, fw), rot.eulerAngles);
                    if (o.w > 0f) LBox(g, frameMat, m, mid + Vector3.up * (o.w - 0.03f), new Vector3(fd + 0.08f, 0.06f, o.y + 0.16f), rot.eulerAngles);
                }
            }
            Piece(cur, len, 0f, h);
        }

        /// <summary>A gable roof over a w (x) by d (z) box, ridge along local z, eaves at y.</summary>
        void LGable(Geo g, string roof, string gableMat, Matrix4x4 m, float w, float d, float y, float rise, float over = 0.45f)
        {
            float half = w * 0.5f, slope = Mathf.Sqrt(half * half + rise * rise), ang = Mathf.Atan2(rise, half) * Mathf.Rad2Deg;
            foreach (int s in new[] { -1, 1 })
            {
                var c = new Vector3(s * half * 0.5f, y + rise * 0.5f + 0.09f, 0f);
                LBox(g, roof, m, c, new Vector3(slope + over, 0.1f, d + over * 2f), new Vector3(0f, 0f, -s * ang), 1f, true);
                LCol(m, "Roof", c, new Vector3(slope + over, 0.12f, d + over * 2f), new Vector3(0f, 0f, -s * ang), Layers.IgnoreRaycast);
            }
            LBox(g, "SteelDark", m, new Vector3(0f, y + rise + 0.12f, 0f), new Vector3(0.28f, 0.12f, d + over * 2f + 0.05f));
            foreach (int s in new[] { -1, 1 })
            {
                // gable triangles: an outline in the x-y plane (local z turned up), extruded a wall's thickness along z
                var gm = m * Matrix4x4.TRS(new Vector3(0f, y, s * d * 0.5f), Quaternion.Euler(-90f, 0f, 0f), Vector3.one);
                g.anchor = gm.MultiplyPoint3x4(Vector3.zero);
                g.Prism(gableMat, new[] { new Vector2(-half, 0f), new Vector2(0f, rise), new Vector2(half, 0f) }, -0.1f, 0.1f, gm, 1f, true, true);
            }
        }

        void Shadows(IEnumerable<GameObject> gos, bool on) { foreach (var go in gos) go.GetComponent<MeshRenderer>().shadowCastingMode = on ? ShadowCastingMode.On : ShadowCastingMode.Off; }

        Light PointLight(string name, Vector3 pos, Color c, float intensity, float range, bool shadows = false)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            go.transform.position = pos;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point; l.color = c; l.intensity = intensity; l.range = range;
            l.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            return l;
        }

        /// <summary>A sign board on two posts: panel colour, then one or two lines of block letters.</summary>
        void SignBoard(Geo g, Vector2 at, float yaw, float w, float h, float height, string panel, string line1, string line2, Color ink, float letter = 0.22f)
        {
            // roadside furniture keeps the verge clear of the asphalt (ninth playtest item 18); say so in the build log
            if (!ClearOfRoad(at, w * 0.5f)) Debug.LogError($"[Bog] sign '{line1}' at {at} stands within {RoadHalf + RoadVerge + w * 0.5f:0.0} m of the road's centre line");
            var m = Frame(P(at.x, at.y), yaw);
            foreach (int s in new[] { -1, 1 }) LBox(g, "PlanksWet", m, new Vector3(s * (w * 0.5f - 0.1f), (height + h) * 0.5f - 0.2f, 0.06f), new Vector3(0.1f, height + h + 0.4f, 0.1f));
            LBox(g, panel, m, new Vector3(0f, height + h * 0.5f, 0f), new Vector3(w, h, 0.05f));
            LBox(g, "SteelDark", m, new Vector3(0f, height + h * 0.5f, 0.035f), new Vector3(w - 0.04f, h - 0.04f, 0.02f));
            float y1 = line2 == null ? height + h * 0.5f : height + h * 0.68f;
            SignText(props, line1, m.MultiplyPoint3x4(new Vector3(0f, y1, -0.04f)), yaw, letter, ink);
            if (line2 != null) SignText(props, line2, m.MultiplyPoint3x4(new Vector3(0f, height + h * 0.3f, -0.04f)), yaw, letter * 0.8f, ink);
            Col(colliders, "SignPole", m.MultiplyPoint3x4(new Vector3(0f, height * 0.5f, 0.06f)), m.rotation, new Vector3(w, height, 0.12f));
        }

        // ==================================================================== road and car park
        void BuildRoadAndCarPark()
        {
            var g = new Geo("Road", 64f);
            // the road: asphalt following the ground, a worn white edge line
            var left = new List<Vector3>(); var right = new List<Vector3>();
            var edgeL = new List<Vector3>(); var edgeR = new List<Vector3>();
            for (int i = 0; i < Road.Length - 1; i++)
            {
                var a = Road[i]; var b = Road[i + 1];
                float len = Vector2.Distance(a, b);
                int n = Mathf.CeilToInt(len / 4f);
                var dir = (b - a) / len; var nrm = new Vector2(-dir.y, dir.x);
                for (int k = (i == 0 ? 0 : 1); k <= n; k++)
                {
                    var p = Vector2.Lerp(a, b, k / (float)n);
                    left.Add(P(p.x + nrm.x * 3.5f, p.y + nrm.y * 3.5f, 0.05f)); right.Add(P(p.x - nrm.x * 3.5f, p.y - nrm.y * 3.5f, 0.05f));
                    edgeL.Add(P(p.x + nrm.x * 3.2f, p.y + nrm.y * 3.2f, 0.06f)); edgeR.Add(P(p.x + nrm.x * 3.05f, p.y + nrm.y * 3.05f, 0.06f));
                }
            }
            g.Strip("Asphalt", left, right, 1f);
            g.Strip("SignWhite", edgeL, edgeR, 1f);
            // the car park: tarmac with worn bay lines, timber bollards round it
            var cp = CarPark;
            var corners = new List<Vector3>(); var corners2 = new List<Vector3>();
            for (float z = cp.yMin; z <= cp.yMax + 0.01f; z += 4f) { corners.Add(L(cp.xMin, z, GroundOff(cp.xMin, z) + 0.05f)); corners2.Add(L(cp.xMax, z, GroundOff(cp.xMax, z) + 0.05f)); }
            g.Strip("Asphalt", corners, corners2, 1f);
            for (int i = 0; i < 9; i++)
            {
                float z = cp.yMin + 6f + i * 2.6f;
                foreach (float x in new[] { cp.xMin + 2.5f, cp.xMax - 7.5f })
                    if (Hash(x, z) > 0.25f) { var c = L(x + 2.5f, z, GroundOff(x + 2.5f, z) + 0.065f); g.anchor = c; g.Box("SignWhite", c, Quaternion.identity, new Vector3(5f, 0.01f, 0.1f)); }
            }
            for (float x = cp.xMin; x <= cp.xMax; x += 2.2f)
                foreach (float z in new[] { cp.yMin, cp.yMax })
                {
                    if (z == cp.yMin && x > cp.xMin + 14f && x < cp.xMin + 26f) continue;   // the path south to the towpath
                    // on the verge half a metre outside the tarmac (they stood on its edge: map audit, item 18)
                    var c = P(x, z + (z == cp.yMin ? -0.5f : 0.5f), 0.45f); g.anchor = c; g.Box("PlanksWet", c, Quaternion.Euler(0f, Hash(x, z) * 8f, 0f), new Vector3(0.16f, 0.9f, 0.16f));
                    Col(colliders, "Bollard_post", c, Quaternion.identity, new Vector3(0.16f, 0.9f, 0.16f));
                }
            // height barrier at the car park entrance (yellow and black), square to the road's last stretch, its posts
            // on the verges RoadVerge (0.8 m) clear of the 7 m asphalt; posts and bar are solid (they had no collider)
            var rd = (Road[Road.Length - 1] - Road[Road.Length - 2]).normalized;
            var hbAt = Road[Road.Length - 1] - rd * 1.5f;
            var hb = Frame(P(hbAt.x, hbAt.y), Mathf.Atan2(rd.x, rd.y) * Mathf.Rad2Deg);
            float hx = RoadHalf + RoadVerge;
            foreach (int s in new[] { -1, 1 })
            {
                LBox(g, "SteelDark", hb, new Vector3(s * hx, 1.2f, 0f), new Vector3(0.18f, 2.4f, 0.18f));
                Col(colliders, "HeightBarrier_post", hb.MultiplyPoint3x4(new Vector3(s * hx, 1.2f, 0f)), hb.rotation, new Vector3(0.18f, 2.4f, 0.18f));
            }
            int bars = Mathf.CeilToInt(hx * 2f / 0.9f);
            // hazard yellow, not the yellow-tinted tread plate: in build11's photo the bar read as a dark gantry
            for (int i = 0; i < bars; i++) LBox(g, i % 2 == 0 ? "SignYellow" : "SteelDark", hb,new Vector3(-hx + (i + 0.5f) * (hx * 2f / bars), 2.3f, 0f), new Vector3(hx * 2f / bars, 0.2f, 0.16f));
            Col(colliders, "HeightBarrier_bar", hb.MultiplyPoint3x4(new Vector3(0f, 2.3f, 0f)), hb.rotation, new Vector3(hx * 2f, 0.2f, 0.16f));
            // dead lamp posts down the road, every 32 m on the north verge, the arm out over the road. (Ninth playtest
            // item 18: they were placed at a fixed z = 6 while the road bends from z = 0 to z = 8 towards the car park,
            // so the fourth stood 0.6 m from the centre line. Spots now come from the road's own line.)
            foreach (var (at, toRoad) in RoadSide(20f, 32f, RoadHalf + RoadVerge + 0.4f, 6f))
            {
                if (!ClearOfRoad(at, 0.1f)) continue;   // on the A48 where it overlaps the access road

                float yaw = Mathf.Atan2(toRoad.x, toRoad.y) * Mathf.Rad2Deg;
                var lm = Frame(P(at.x, at.y), yaw);
                LTube(g, "SteelDark", lm, Vector3.zero, new Vector3(0f, 6.5f, 0f), 0.08f, 8);
                LBeam(g, "SteelDark", lm, new Vector3(0f, 6.4f, 0f), new Vector3(0f, 6.6f, 1.3f), 0.08f, 0.08f);
                LBox(g, "SteelDark", lm, new Vector3(0f, 6.55f, 1.5f), new Vector3(0.3f, 0.15f, 0.6f));
                Col(colliders, "LampPole", P(at.x, at.y, 3.2f), Quaternion.identity, new Vector3(0.2f, 6.5f, 0.2f));
            }
            // the reserve's welcome board at the turn-in
            SignBoard(g, new Vector2(-312f, 13f), 180f, 3.6f, 1.6f, 1.0f, "SignGreen", "CORS CRYMLYN", "NATURE RESERVE", new Color(0.85f, 0.84f, 0.78f), 0.26f);
            SignBoard(g, new Vector2(-300f, -6f), 0f, 2.2f, 1.1f, 1.1f, "SignYellow", "STAY ON THE", "BOARDWALK", new Color(0.08f, 0.08f, 0.08f), 0.2f);
            var made = g.Emit(root, Mat, true);
            foreach (var go in made)
                if (go.name.Contains("Asphalt"))
                {
                    var mr = go.GetComponent<MeshRenderer>();
                    Debug.Log($"[Bog] road check: {go.name} -> {mr.sharedMaterial.name} ({(mr.sharedMaterial.GetTexture("_BaseMap") ? mr.sharedMaterial.GetTexture("_BaseMap").name : "no texture")})");
                    break;
                }

            // a police roadblock someone drove round, and the cars that didn't make it
            // It closes the south lane and its third block lies knocked onto the verge: the north lane stays open (3 m),
            // because this is the only road into the bog and the player drives in (until rework 3 it closed the road).
            var block = Node(props, "Roadblock", Vector3.zero).transform;
            for (int i = 0; i < 2; i++) Prop("concrete_road_barrier_02", block, P(-352f + i * 0.6f, -2.6f + i * 2f), 90f + Hash(i, 3f) * 10f, 1f, true, null, "Barrier_concrete");
            Prop("concrete_road_barrier_02", block, P(-349.5f, -5.6f), 128f, 1f, true, null, "Barrier_concrete");
            PlaceCars();
            KeepOut(new Vector2(-352f, 0f), 6f);
        }

        /// <summary>Abandoned cars from the vehicles stream's baked prefabs, when they exist (the world build bakes them
        /// with Morriston). In the sandbox they are absent and the spots stay empty.</summary>
        void PlaceCars()
        {
            var spots = new[] { (new Vector2(-283f, 2f), 12f), (new Vector2(-269f, 24f), 95f), (new Vector2(-330f, 1.5f), 75f), (new Vector2(-385f, -1.2f), 96f) };
            var guids = AssetDatabase.FindAssets("t:Prefab", new[] { PrefabBaker.PrefabDir + "/Props/Cars" });
            var cars = new List<GameObject>();
            foreach (var gd in guids)
            {
                var p = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(gd));
                bool ok = p;
                if (ok) foreach (var mf in p.GetComponentsInChildren<MeshFilter>(true)) if (!mf.sharedMesh) { ok = false; break; }
                // the sandbox has no generated car materials (they live in the full build's Generated folder)
                if (ok) foreach (var rend in p.GetComponentsInChildren<Renderer>(true))
                    foreach (var mat in rend.sharedMaterials)
                        if (!mat || !mat.shader || mat.shader.name.Contains("InternalError")) { ok = false; break; }
                if (ok && p.GetComponentsInChildren<MeshFilter>(true).Length > 0) cars.Add(p);
            }
            cars.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            int placed = 0;
            for (int i = 0; i < spots.Length; i++)
            {
                var marker = Node(gameplay, "CarSpot", P(spots[i].Item1.x, spots[i].Item1.y), spots[i].Item2);
                KeepOut(spots[i].Item1, 3f);
                if (cars.Count == 0) continue;
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(cars[(i * 7 + 3) % cars.Count], props);
                inst.transform.SetPositionAndRotation(marker.transform.position + Vector3.up * 0.06f, marker.transform.rotation);
                placed++;
            }
            Debug.Log($"[Bog] cars: {placed} placed from {cars.Count} baked prefabs ({spots.Length} CarSpot markers)");
        }

        // ==================================================================== the reserve centre (safehouse)
        void BuildReserveCentre()
        {
            var g = new Geo("ReserveCentre", 64f);
            float F = Deck;
            var m = Frame(L(Centre.x, Centre.y, 0f), 0f);
            const float W = 12f, D = 20f, H = 3.2f;
            float hw = W * 0.5f, hd = D * 0.5f;
            // concrete plinth and floor
            LBox(g, "Concrete", m, new Vector3(0f, (F - 0.6f) * 0.5f, 0f), new Vector3(W + 0.4f, F + 0.6f, D + 0.4f));
            LCol(m, "Foundation", new Vector3(0f, (F - 0.6f) * 0.5f, 0f), new Vector3(W + 0.4f, F + 0.6f, D + 0.4f));
            LBox(g, "Planks", m, new Vector3(0f, F + 0.02f, 0f), new Vector3(W - 0.3f, 0.04f, D - 0.3f));
            // steps up to the front door
            for (int i = 0; i < 4; i++) { var c = new Vector3(-hw - 0.5f - i * 0.32f, F - 0.12f - i * 0.24f, 0f); LBox(g, "Concrete", m, c, new Vector3(0.6f, 0.24f, 2.6f)); LCol(m, "Step", c, new Vector3(0.6f, 0.24f, 2.6f)); }
            var fm = m * Matrix4x4.Translate(new Vector3(0f, F, 0f));
            auditLabel = "ReserveCentre";
            HutMaterials();
            AuditBuilding("ReserveCentre", "ReserveCentre", fm, Vector3.zero, new Vector3(W + 0.2f, H, D));
            // walls (MAP010, ninth playtest: a display board hung across the front door, the office partition stood in the
            // middle of the veranda door, planks floated off the east wall and inside its big window, shelves stood in
            // front of the windows). Every opening is listed once here and everything placed on a wall is checked against
            // this list. West front (local -x): door, two boarded windows. East over the fen: the veranda door north of
            // the office partition, three hall windows (one boarded, two glazed). North: one glazed window.
            const float T = 0.2f, fw = 0.08f;                    // wall thickness, LWall's frame width
            float partZ = -hd + 6f;                              // the office partition's centre line (z = -4)
            const float frontDoorW = 1.3f, eastDoorZ = -2.6f;    // the veranda door stands 0.8 m clear of the partition
            var eastWin = new[] { 0.8f, 4.4f, 8.0f };            // hall windows on the east wall (centre z), 2.2 x 1.5 m, sill 0.9
            LWall(g, "Siding", fm, new Vector3(-hw, 0, -hd), new Vector3(-hw, 0, hd), H, T, new[] { new Vector4(hd, frontDoorW, 2.2f, 0f), new Vector4(4f, 1.6f, 1.2f, 1.0f), new Vector4(16f, 1.6f, 1.2f, 1.0f) }, "Wall_board", "PlanksWet", true);
            LWall(g, "Siding", fm, new Vector3(hw, 0, hd), new Vector3(hw, 0, -hd), H, T, new[] { new Vector4(hd - eastDoorZ, 1.0f, 2.1f, 0f), new Vector4(hd - eastWin[0], 2.2f, 1.5f, 0.9f), new Vector4(hd - eastWin[1], 2.2f, 1.5f, 0.9f), new Vector4(hd - eastWin[2], 2.2f, 1.5f, 0.9f) }, "Wall_board", "PlanksWet", true);
            LWall(g, "Siding", fm, new Vector3(-hw + 0.1f, 0, hd - 0.1f), new Vector3(hw - 0.1f, 0, hd - 0.1f), H, T, new[] { new Vector4(6f, 2f, 1.2f, 1.0f) }, "Wall_board", "PlanksWet", true);
            LWall(g, "Siding", fm, new Vector3(hw - 0.1f, 0, -hd + 0.1f), new Vector3(-hw + 0.1f, 0, -hd + 0.1f), H, T, null, "Wall_board", "PlanksWet", true);
            // office partition at the south end, wall to wall (it stopped 10 cm short of both), with its own door
            LWall(g, "Siding", fm, new Vector3(-hw + 0.1f, 0, partZ), new Vector3(hw - 0.1f, 0, partZ), H, 0.12f, new[] { new Vector4(8.3f, 0.95f, 2.1f, 0f) }, "Wall_board");
            // the ceiling boards had no underside (LBox leaves the bottom face out): from the hall you looked up past
            // them into the dark roof, and the light fitting under them hung in the air
            LBox(g, "Planks", fm, new Vector3(0f, H + 0.05f, 0f), new Vector3(W - 0.2f, 0.08f, D - 0.2f), default, 1f, true);
            LGable(g, "CorrugatedDark", "Siding", fm, W, D, H, 2.3f, 0.6f);
            // Boards over a window are nailed to its frame: they span the opening plus both jamb trims exactly, their back
            // face on the trims' front face (wall face + 3 cm), tilted at most 3 degrees so both ends stay on the jambs.
            void BoardUp(float wallX, float sgn, float zc, float width, float sill, float height, int planks, int seed)
            {
                float len = width + fw * 2f, x = wallX + sgn * (T * 0.5f + 0.03f + 0.02f);
                for (int i = 0; i < planks; i++)
                {
                    float y = sill + 0.14f + i * (height - 0.28f) / Mathf.Max(1, planks - 1);
                    float tilt = (Hash(seed, i) - 0.5f) * 6f;
                    LBox(g, "Planks", fm, new Vector3(x, y, zc), new Vector3(0.04f, 0.2f, len), new Vector3(tilt, 0f, 0f));
                }
            }
            BoardUp(-hw, -1f, -6f, 1.6f, 1.0f, 1.2f, 4, 1);
            BoardUp(-hw, -1f, 6f, 1.6f, 1.0f, 1.2f, 4, 2);
            BoardUp(hw, 1f, eastWin[0], 2.2f, 0.9f, 1.5f, 3, 3);
            // glass in the other hall windows and the north window, set in the wall's middle plane, the size of the opening
            // (a bare pane that size read as one more flat grey panel in the first photos: each gets a timber mullion and
            // transom across it, so it reads as a four-light window)
            foreach (float z in new[] { eastWin[1], eastWin[2] })
            {
                LBox(g, "Glass", fm, new Vector3(hw, 0.9f + 0.75f, z), new Vector3(0.02f, 1.5f, 2.2f));
                LBox(g, "PlanksWet", fm, new Vector3(hw, 0.9f + 0.75f, z), new Vector3(0.07f, 1.5f, 0.06f));
                LBox(g, "PlanksWet", fm, new Vector3(hw, 0.9f + 0.95f, z), new Vector3(0.07f, 0.06f, 2.2f));
            }
            LBox(g, "Glass", fm, new Vector3(-hw + 0.1f + 6f, 1.6f, hd - 0.1f), new Vector3(2f, 1.2f, 0.02f));
            LBox(g, "PlanksWet", fm, new Vector3(-hw + 0.1f + 6f, 1.6f, hd - 0.1f), new Vector3(0.06f, 1.2f, 0.07f));
            LBox(g, "PlanksWet", fm, new Vector3(-hw + 0.1f + 6f, 1.75f, hd - 0.1f), new Vector3(2f, 0.06f, 0.07f));
            // the front door: a ledged leaf hung on the north jamb, swung 95 degrees into the hall beside the opening
            {
                // hinged against the jamb trim's inner face (x = -hw + T/2 + 0.03), its edge on the trim
                float a = 95f * Mathf.Deg2Rad, lw = frontDoorW - 0.1f;
                var hinge = new Vector3(-hw + T * 0.5f + 0.03f + 0.005f, 0f, frontDoorW * 0.5f + 0.045f);
                var dir = new Vector3(Mathf.Sin(a), 0f, -Mathf.Cos(a));
                LBox(g, "PlanksWet", fm, hinge + dir * (lw * 0.5f) + Vector3.up * 1.07f, new Vector3(0.05f, 2.12f, lw), new Vector3(0f, Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg, 0f));
            }
            // a chalk cross for a safe room, drawn on the boards (it stood 1.5 cm off them)
            LBox(g, "SignWhite", fm, new Vector3(-hw - T * 0.5f - 0.004f, 1.6f, -1.3f), new Vector3(0.008f, 0.5f, 0.05f), new Vector3(45f, 0f, 0f));
            LBox(g, "SignWhite", fm, new Vector3(-hw - T * 0.5f - 0.004f, 1.6f, -1.3f), new Vector3(0.008f, 0.5f, 0.05f), new Vector3(-45f, 0f, 0f));
            // inside: reception counter, two pinboards, benches, shelves against the partition, the office
            LBox(g, "Planks", fm, new Vector3(-2f, 0.5f, 7.5f), new Vector3(4.5f, 1.0f, 0.7f)); LCol(fm, "Counter", new Vector3(-2f, 0.5f, 7.5f), new Vector3(4.5f, 1.0f, 0.7f));
            LBox(g, "PlanksWet", fm, new Vector3(-2f, 1.02f, 7.5f), new Vector3(4.6f, 0.05f, 0.8f));
            Prop("wooden_lantern_01", props, fm.MultiplyPoint3x4(new Vector3(-3.7f, 1.045f, 7.4f)), 160f, 1f, false);
            // The pinboards: hessian over a timber frame, a painted header with the board's name, notices pinned on.
            // They hang between the door and the windows (door edge +-0.68 m with its trim, windows from +-5.12 m).
            foreach (var (zc, title, seed) in new[] { (-3.1f, "WILDLIFE SIGHTINGS", 5), (3.1f, "RESERVE NOTICES", 6) })
            {
                float bx = -hw + T * 0.5f;                       // the wall's inner face
                const float bw = 1.7f, bh = 1.0f, by = 1.05f;
                LBox(g, "Hessian", fm, new Vector3(bx + 0.015f, by + bh * 0.5f, zc), new Vector3(0.03f, bh, bw));
                foreach (int s in new[] { -1, 1 })
                {
                    LBox(g, "PlanksWet", fm, new Vector3(bx + 0.025f, by + bh * 0.5f, zc + s * (bw * 0.5f + 0.025f)), new Vector3(0.05f, bh + 0.1f, 0.05f));
                    LBox(g, "PlanksWet", fm, new Vector3(bx + 0.025f, by + 0.5f * bh + s * (bh * 0.5f + 0.025f), zc), new Vector3(0.05f, 0.05f, bw));
                }
                LBox(g, "PlanksWet", fm, new Vector3(bx + 0.02f, by + bh + 0.2f, zc), new Vector3(0.04f, 0.22f, bw + 0.1f));
                SignText(props, title, fm.MultiplyPoint3x4(new Vector3(bx + 0.044f, by + bh + 0.2f, zc)), -90f, 0.075f, new Color(0.86f, 0.84f, 0.76f));
                // A4 and A5 notices, a few yellowed, one red "keep the door shut", each pinned flat on the hessian
                for (int k = 0; k < 7; k++)
                {
                    float u = (Hash(seed, k) - 0.5f) * (bw - 0.35f), v = by + 0.2f + Hash(k, seed) * (bh - 0.42f);
                    bool a5 = Hash(seed * 3, k) > 0.6f;
                    string paper = k == 3 && seed == 6 ? "SignRed" : (Hash(k * 7, seed) > 0.75f ? "SignYellow" : "SignWhite");
                    LBox(g, paper, fm, new Vector3(bx + 0.031f, v, zc + u), new Vector3(0.002f, a5 ? 0.21f : 0.297f, a5 ? 0.148f : 0.21f), new Vector3((Hash(k, k + seed) - 0.5f) * 10f, 0f, 0f));
                }
            }
            foreach (float z in new[] { 1f, 3.5f })
            {
                LBox(g, "Planks", fm, new Vector3(2.5f, 0.45f, z), new Vector3(2.2f, 0.06f, 0.45f));
                foreach (int s in new[] { -1, 1 }) LBox(g, "PlanksWet", fm, new Vector3(2.5f + s * 0.95f, 0.22f, z), new Vector3(0.08f, 0.44f, 0.4f));
            }
            // steel shelving against the partition's hall side (it stood in front of the east windows)
            foreach (float x in new[] { -4.4f, -1.7f })
            {
                var sm = fm * Matrix4x4.TRS(new Vector3(x, 0f, partZ + 0.06f + 0.025f), Quaternion.identity, Vector3.one);
                LBox(g, "SteelDark", sm, new Vector3(0f, 0.95f, 0f), new Vector3(1.8f, 1.9f, 0.05f));
                foreach (int s in new[] { -1, 1 }) LBox(g, "SteelDark", sm, new Vector3(s * 0.88f, 0.95f, 0.24f), new Vector3(0.04f, 1.9f, 0.45f));
                for (int k = 0; k < 4; k++) LBox(g, "Steel", sm, new Vector3(0f, 0.15f + k * 0.55f, 0.245f), new Vector3(1.72f, 0.04f, 0.44f));
                LCol(sm, "Shelf_metal", new Vector3(0f, 0.95f, 0.24f), new Vector3(1.8f, 1.9f, 0.5f));
                Loot(sm.MultiplyPoint3x4(new Vector3(0f, 0.72f, 0.24f)), "lt_store", 0.6f);
                Loot(sm.MultiplyPoint3x4(new Vector3(0.4f, 1.27f, 0.24f)), "lt_camp", 0.5f);
            }
            // what the last people here carried in: a generator, gas and fuel by the partition, out of every doorway
            Prop("portable_generator", props, fm.MultiplyPoint3x4(new Vector3(0.6f, 0.01f, partZ + 0.55f)), 8f, 1f, true, null, "Generator");
            Prop("propane_tank", props, fm.MultiplyPoint3x4(new Vector3(4.3f, 0.01f, partZ + 0.35f)), 30f, 1f, true, null, "Gas_bottle");
            Prop("metal_jerrycan_green", props, fm.MultiplyPoint3x4(new Vector3(4.85f, 0.01f, partZ + 0.3f)), 95f, 1f, true);
            Prop("barrel_03", props, fm.MultiplyPoint3x4(new Vector3(-5.35f, 0.01f, 8.9f)), 0f, 1f, true, null, "Barrel");
            // the office: camp bed (canvas, not a flat colour), crates of supplies, a table with the radio, the lantern
            LBox(g, "Canvas", fm, new Vector3(-3.6f, 0.42f, -7.6f), new Vector3(0.8f, 0.12f, 1.95f));
            foreach (int s in new[] { -1, 1 }) LBox(g, "SteelDark", fm, new Vector3(-3.6f, 0.18f, -7.6f + s * 0.9f), new Vector3(0.8f, 0.36f, 0.05f));
            LCol(fm, "Bed", new Vector3(-3.6f, 0.25f, -7.6f), new Vector3(0.8f, 0.5f, 1.95f));
            LBox(g, "Planks", fm, new Vector3(2.8f, 0.76f, -8.2f), new Vector3(1.6f, 0.05f, 0.8f));
            foreach (int sx in new[] { -1, 1 }) foreach (int sz in new[] { -1, 1 }) LBox(g, "PlanksWet", fm, new Vector3(2.8f + sx * 0.7f, 0.37f, -8.2f + sz * 0.32f), new Vector3(0.05f, 0.74f, 0.05f));
            LCol(fm, "Table", new Vector3(2.8f, 0.4f, -8.2f), new Vector3(1.6f, 0.8f, 0.8f));
            LBox(g, "SteelDark", fm, new Vector3(2.6f, 0.785f + 0.13f, -8.2f), new Vector3(0.45f, 0.26f, 0.25f));
            Prop("wooden_lantern_01", props, fm.MultiplyPoint3x4(new Vector3(3.2f, 0.79f, -8.1f)), 20f, 1f, false);
            var crate = Prop("old_military_crate", props, fm.MultiplyPoint3x4(new Vector3(-1f, 0.01f, -8.6f)), 5f, 1f, true, null, "Crate_supplies");
            if (crate) BuildKit.Container(ctx.build, crate, "lt_camp", "Supply Crate", 1, 3, null, 0.1f);
            Prop("metal_jerrycan_green", props, fm.MultiplyPoint3x4(new Vector3(0.3f, 0.01f, -8.7f)), 80f, 1f, true);
            Loot(fm.MultiplyPoint3x4(new Vector3(2.8f, 0.8f, -8.0f)), "lt_clinic", 0.8f);
            Loot(fm.MultiplyPoint3x4(new Vector3(-2f, 1.06f, 7.5f)), "lt_kitchen", 0.7f);
            // the player wakes in the office, facing the door to the hall
            var spawn = Node(gameplay, "SafehouseSpawn_Bog", fm.MultiplyPoint3x4(new Vector3(-1.5f, 0.05f, -7.2f)), 0f);
            spawn.AddComponent<SpawnMarker>();
            // warm practicals (2800 K): the hall light and the office lantern
            PointLight("ReserveCentre_Light", fm.MultiplyPoint3x4(new Vector3(0f, H - 0.3f, 2f)), new Color(1f, 0.72f, 0.45f), 2.2f, 11f, true);
            PointLight("ReserveCentre_Lantern", fm.MultiplyPoint3x4(new Vector3(3.2f, 1.2f, -8.1f)), new Color(1f, 0.62f, 0.32f), 1.4f, 6f);
            // the fitting hung 10 cm under the ceiling boards (their underside is at H + 0.01): now fixed to them
            LBox(g, "Lamp", fm, new Vector3(0f, H + 0.01f - 0.03f, 2f), new Vector3(1.2f, 0.06f, 0.25f));

            // the veranda over the fen, where the spine boardwalk starts
            var vm = Frame(L(Centre.x + hw + 3.5f, Centre.y, 0f), 0f);
            LBox(g, "Planks", vm, new Vector3(0f, F, 0f), new Vector3(7f, 0.06f, 24f));
            LCol(vm, "Boardwalk_plank", new Vector3(0f, F - 0.05f, 0f), new Vector3(7f, 0.16f, 24f));
            for (float z = -11.5f; z <= 11.6f; z += 2.3f)
            {
                foreach (float x in new[] { -3.3f, 0f, 3.3f })
                {
                    float gy = GroundOff(Centre.x + hw + 3.5f + x, Centre.y + z);
                    LBox(g, "PlanksWet", vm, new Vector3(x, (F + gy - 0.6f) * 0.5f, z), new Vector3(0.16f, F - gy + 0.6f, 0.16f));
                }
                if (Mathf.Abs(z) > 1.5f) LBox(g, "PlanksWet", vm, new Vector3(3.4f, F + 0.5f, z), new Vector3(0.1f, 1.0f, 0.1f));
            }
            foreach (int s in new[] { -1, 1 })
            {
                LBox(g, "Planks", vm, new Vector3(3.4f, F + 1.0f, s * 6.8f), new Vector3(0.08f, 0.1f, 9.6f));
                LBox(g, "Planks", vm, new Vector3(3.4f, F + 0.55f, s * 6.8f), new Vector3(0.05f, 0.1f, 9.6f));
                LCol(vm, "Rail_fence", new Vector3(3.4f, F + 0.5f, s * 6.8f), new Vector3(0.1f, 1.0f, 9.6f));
            }
            Shadows(g.Emit(root, Mat, true), true);
            auditLabel = null;
            KeepOut(Centre, 14f);
            KeepOut(new Vector2(Centre.x + hw + 3.5f, Centre.y), 12f);
            Region("Reserve Centre safe room", Centre + new Vector2(0f, -7f), 4f, 6, "Chalk cross on the door. Somebody stocked it. Somebody didn't come back.");
        }

        // ==================================================================== boardwalks
        /// <summary>Deck height (pad offset) at a distance along a walk: level at <see cref="Deck"/>, ramps down where
        /// an end meets dry ground, a hump over the main drain, a sagging stretch on the north walk.</summary>
        float DeckAt(int walk, Vector2 p, float along, float total)
        {
            float y = Deck;
            var pts = Boardwalks[walk];
            foreach (bool end in new[] { false, true })
            {
                var e = end ? pts[pts.Length - 1] : pts[0];
                if (walk >= 6 && end) continue;           // the spurs end inside the hides
                if (walk == 0 && !end) continue;          // the spine starts on the veranda
                float gy = GroundOff(e.x, e.y);
                if (gy < FenWater + 0.3f) continue;
                float rampLen = Mathf.Clamp((Deck - gy) / 0.11f, 3f, 9f);
                float d = end ? total - along : along;
                if (d < rampLen) y = Mathf.Min(y, Mathf.Lerp(gy + 0.08f, Deck, d / rampLen));
            }
            if (walk == 2)
            {
                float dd = PolyDist(p, Drain, out _);
                y += 0.6f * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(9f, 3f, dd));
            }
            if (walk == 4)
            {
                // the north walk sags into the reeds where its posts rotted
                var c = new Vector2(-38f, 178f);
                y -= 0.75f * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(9f, 0f, Vector2.Distance(p, c)));
            }
            return y;
        }

        /// <summary>A collapsed stretch on the east walk: no deck, broken posts, planks in the water.</summary>
        static bool Collapsed(int walk, Vector2 p) => walk == 1 && Vector2.Distance(p, new Vector2(196f, -14.8f)) < 4.2f;

        void BuildBoardwalks()
        {
            var g = new Geo("Boardwalks", 48f);
            int planks = 0;
            for (int w = 0; w < Boardwalks.Length; w++)
            {
                var pts = Boardwalks[w];
                float total = 0f;
                for (int i = 0; i < pts.Length - 1; i++) total += Vector2.Distance(pts[i], pts[i + 1]);
                bool rails = w == 0 || w == 6 || w == 7;
                float acc = 0f;
                for (int i = 0; i < pts.Length - 1; i++)
                {
                    var a = pts[i]; var b = pts[i + 1];
                    float len = Vector2.Distance(a, b);
                    var dir2 = (b - a) / len;
                    var side2 = new Vector2(dir2.y, -dir2.x);
                    float yaw = Mathf.Atan2(dir2.x, dir2.y) * Mathf.Rad2Deg;
                    // planks across the walk every 16 cm, a few missing, each its own bit of the texture
                    for (float s = 0.08f; s < len; s += 0.16f)
                    {
                        var p = a + dir2 * s;
                        if (Collapsed(w, p)) continue;
                        float h0 = Hash(p.x * 3.1f, p.y * 1.7f);
                        if (h0 < 0.015f) continue;
                        float y = DeckAt(w, p, acc + s, total);
                        float y2 = DeckAt(w, p + dir2 * 0.2f, acc + s + 0.2f, total);
                        float pitch = -Mathf.Atan2(y2 - y, 0.2f) * Mathf.Rad2Deg;
                        var c = L(p.x, p.y, y + (h0 - 0.5f) * 0.012f);
                        g.anchor = c;
                        g.Box("Planks", c, Quaternion.Euler(pitch, yaw + (h0 - 0.5f) * 2.2f, 0f), new Vector3(1.85f, 0.045f, 0.145f), 1f, new Vector2(h0 * 7f, h0 * 13f));
                        planks++;
                    }
                    // joists, cross-heads and posts every 2.4 m; edge boards
                    for (float s = 0f; s < len; s += 2.4f)
                    {
                        float s1 = Mathf.Min(s + 2.4f, len);
                        var p0 = a + dir2 * s; var p1 = a + dir2 * s1;
                        bool broken = Collapsed(w, (p0 + p1) * 0.5f);
                        float y0 = DeckAt(w, p0, acc + s, total), y1 = DeckAt(w, p1, acc + s1, total);
                        foreach (int sd in new[] { -1, 1 })
                        {
                            var o = side2 * (0.72f * sd);
                            if (!broken)
                            {
                                g.anchor = L(p0.x, p0.y, y0);
                                g.Beam("PlanksWet", L(p0.x + o.x, p0.y + o.y, y0 - 0.14f), L(p1.x + o.x, p1.y + o.y, y1 - 0.14f), 0.08f, 0.2f);
                                var eo = side2 * (0.95f * sd);
                                g.Beam("PlanksWet", L(p0.x + eo.x, p0.y + eo.y, y0 + 0.05f), L(p1.x + eo.x, p1.y + eo.y, y1 + 0.05f), 0.05f, 0.1f);
                            }
                            // posts driven into the mud
                            var pp = p0 + side2 * (0.85f * sd);
                            float gy = GroundOff(pp.x, pp.y);
                            if (y0 - gy > 0.25f || broken)
                            {
                                float tilt = broken ? (Hash(pp.x, pp.y) - 0.5f) * 40f : (Hash(pp.x, pp.y) - 0.5f) * 3f;
                                float top = broken ? y0 - 0.4f - Hash(pp.y, pp.x) * 0.5f : y0 - 0.06f;
                                var pc = L(pp.x, pp.y, (top + gy - 0.7f) * 0.5f);
                                g.anchor = pc;
                                g.Box("PlanksWet", pc, Quaternion.Euler(tilt, yaw, tilt * 0.5f), new Vector3(0.13f, top - gy + 0.7f, 0.13f));
                            }
                        }
                        if (!broken && y0 - GroundOff(p0.x, p0.y) > 0.3f)
                        {
                            var hc = L(p0.x, p0.y, y0 - 0.3f);
                            g.anchor = hc;
                            g.Box("PlanksWet", hc, Quaternion.Euler(0f, yaw, 0f), new Vector3(1.9f, 0.14f, 0.1f));
                        }
                        // handrails on the spine and the hide spurs, the drain bridge's rails
                        bool bridge = w == 2 && PolyDist((p0 + p1) * 0.5f, Drain, out _) < 8f;
                        if ((rails || bridge) && !broken)
                        {
                            foreach (int sd in new[] { -1, 1 })
                            {
                                if (!bridge && w == 0 && sd < 0 && Hash(p0.x, sd) < 0.35f) continue;   // stretches of rail long gone
                                var o = side2 * (0.98f * sd);
                                var pc = L(p0.x + o.x, p0.y + o.y, y0 + 0.5f);
                                g.anchor = pc;
                                g.Box("PlanksWet", pc, Quaternion.Euler(0f, yaw, 0f), new Vector3(0.09f, 1.0f, 0.09f));
                                g.Beam("Planks", L(p0.x + o.x, p0.y + o.y, y0 + 1.0f), L(p1.x + o.x, p1.y + o.y, y1 + 1.0f), 0.09f, 0.07f);
                                g.Beam("Planks", L(p0.x + o.x, p0.y + o.y, y0 + 0.55f), L(p1.x + o.x, p1.y + o.y, y1 + 0.55f), 0.04f, 0.09f);
                                var cc = L((p0.x + p1.x) * 0.5f + o.x, (p0.y + p1.y) * 0.5f + o.y, (y0 + y1) * 0.5f + 0.55f);
                                Col(colliders, "Rail_fence", cc, Quaternion.Euler(-Mathf.Atan2(y1 - y0, s1 - s) * Mathf.Rad2Deg, yaw, 0f), new Vector3(0.1f, 1.1f, s1 - s));
                            }
                        }
                        // the walkable deck: one collider per 2.4 m
                        if (!broken)
                        {
                            var cc = L((p0.x + p1.x) * 0.5f, (p0.y + p1.y) * 0.5f, (y0 + y1) * 0.5f - 0.07f);
                            float pitch = -Mathf.Atan2(y1 - y0, s1 - s) * Mathf.Rad2Deg;
                            Col(colliders, "Boardwalk_plank", cc, Quaternion.Euler(pitch, yaw, 0f), new Vector3(1.95f, 0.14f, (s1 - s) + 0.05f));
                        }
                    }
                    acc += len;
                }
            }
            // the collapsed stretch: planks and a rail fallen into the water
            var cr = new System.Random(5);
            for (int i = 0; i < 14; i++)
            {
                var p = new Vector2(196f, -14.8f) + new Vector2((float)cr.NextDouble() * 8f - 4f, (float)cr.NextDouble() * 4f - 2f);
                var c = L(p.x, p.y, FenWater + (float)cr.NextDouble() * 0.12f);
                g.anchor = c;
                g.Box("PlanksWet", c, Quaternion.Euler((float)cr.NextDouble() * 30f - 15f, (float)cr.NextDouble() * 360f, (float)cr.NextDouble() * 30f - 15f), new Vector3(1.85f, 0.045f, 0.145f));
            }
            Shadows(g.Emit(root, Mat, true), true);
            Debug.Log($"[Bog] boardwalks: {planks} planks");
        }

        // ==================================================================== bird hides
        void BuildHides()
        {
            var g = new Geo("Hides", 64f);
            Hide(g, HideA, 0f, "HIDE A", false);
            Hide(g, HideB, -90f, "HIDE B", true);
            Shadows(g.Emit(root, Mat, true), true);
        }

        /// <summary>A timber hide on stilts: slot window to the front with its flaps propped open, bench, mono-pitch roof.
        /// The north hide is a safe room: chalk cross, a paraffin lamp (2200 K) and supplies.</summary>
        void Hide(Geo g, Vector2 at, float yaw, string name, bool safeRoom)
        {
            var m = Frame(L(at.x, at.y, Deck), yaw);
            const float W = 4.4f, D = 3.0f, H = 2.3f;
            LBox(g, "Planks", m, new Vector3(0f, 0f, 0f), new Vector3(W, 0.06f, D));
            LCol(m, "Boardwalk_plank", new Vector3(0f, -0.05f, 0f), new Vector3(W, 0.14f, D));
            foreach (int sx in new[] { -1, 1 })
                foreach (int sz in new[] { -1, 1 })
                {
                    var pw = m.MultiplyPoint3x4(new Vector3(sx * (W * 0.5f - 0.1f), 0f, sz * (D * 0.5f - 0.1f)));
                    float gy = ctx.groundY(pw.x, pw.z);
                    var pc = new Vector3(pw.x, (pw.y + gy - 0.7f) * 0.5f, pw.z);
                    g.anchor = pc;
                    g.Box("PlanksWet", pc, m.rotation, new Vector3(0.16f, pw.y - gy + 0.7f, 0.16f));
                }
            // front: the long viewing slot; back: the door
            auditLabel = name.Replace(" ", "");
            AuditBuilding("Hides", auditLabel, m, Vector3.zero, new Vector3(W + 0.12f, H, D + 0.12f));
            LWall(g, "Siding", m, new Vector3(-W * 0.5f, 0f, D * 0.5f), new Vector3(W * 0.5f, 0f, D * 0.5f), H, 0.12f, new[] { new Vector4(W * 0.5f, W - 0.8f, 0.42f, 1.05f) }, "Wall_board", "PlanksWet", true);
            LWall(g, "Siding", m, new Vector3(W * 0.5f, 0f, -D * 0.5f), new Vector3(-W * 0.5f, 0f, -D * 0.5f), H - 0.4f, 0.12f, new[] { new Vector4(W * 0.5f, 0.9f, 1.9f, 0f) }, "Wall_board", "PlanksWet", true);
            // The roof pitches from the front wall (H) down to the back wall (H - 0.4). It was tilted the other way
            // (+10 degrees about x drops +z): it floated 0.7 m over the back wall while the 2.1 m side walls stuck up
            // through it (MAP010). The side walls now stop at the back wall's height and a raking triangle of boarding
            // fills each side up to the roof line.
            LWall(g, "Siding", m, new Vector3(-W * 0.5f, 0f, -D * 0.5f), new Vector3(-W * 0.5f, 0f, D * 0.5f), H - 0.4f, 0.12f, null, "Wall_board", null, true);
            LWall(g, "Siding", m, new Vector3(W * 0.5f, 0f, D * 0.5f), new Vector3(W * 0.5f, 0f, -D * 0.5f), H - 0.4f, 0.12f, null, "Wall_board", null, true);
            foreach (int s in new[] { -1, 1 })
            {
                // prism outline in (z, y) of the hide, extruded across the wall's thickness along x
                var pm = m * Matrix4x4.TRS(new Vector3(s * W * 0.5f, 0f, 0f), Quaternion.LookRotation(Vector3.up, Vector3.right), Vector3.one);
                var tri = new[] { new Vector2(-D * 0.5f, H - 0.4f), new Vector2(D * 0.5f, H - 0.4f), new Vector2(D * 0.5f, H) };
                g.anchor = pm.MultiplyPoint3x4(Vector3.zero);
                g.Prism("Siding", tri, -0.06f, 0.06f, pm, 1f, true, true);
                g.Prism("Siding", new[] { tri[2], tri[1], tri[0] }, -0.06f, 0.06f, pm, 1f, true, true);
                LCol(m, "Wall_board", new Vector3(s * W * 0.5f, H - 0.3f, D * 0.25f), new Vector3(0.12f, 0.2f, D * 0.5f));   // inside the triangle
            }
            auditLabel = null;
            // flaps propped up over the slot, bench and shelf inside
            LBox(g, "PlanksWet", m, new Vector3(0f, 1.62f, D * 0.5f + 0.16f), new Vector3(W - 0.8f, 0.03f, 0.34f), new Vector3(-55f, 0f, 0f));
            LBox(g, "Planks", m, new Vector3(0f, 0.45f, D * 0.5f - 0.45f), new Vector3(W - 0.4f, 0.05f, 0.4f));
            // the bench seat stood on nothing (MAP010): two legs from the floor (top at 0.03) to under the seat
            foreach (int s in new[] { -1, 1 }) LBox(g, "PlanksWet", m, new Vector3(s * (W * 0.5f - 0.45f), 0.23f, D * 0.5f - 0.45f), new Vector3(0.08f, 0.4f, 0.34f));
            LBox(g, "Planks", m, new Vector3(0f, 1.0f, D * 0.5f - 0.18f), new Vector3(W - 0.5f, 0.04f, 0.28f));
            LCol(m, "Bench", new Vector3(0f, 0.23f, D * 0.5f - 0.45f), new Vector3(W - 0.4f, 0.46f, 0.4f));
            // roof sloping to the back, on both wall heads: rise 0.4 m over the 3 m depth, centre 0.1 m forward
            {
                float pitch = Mathf.Atan2(0.4f, D) * Mathf.Rad2Deg;
                var rc = new Vector3(0f, H - 0.2f + 0.1f * 0.4f / D + 0.03f, 0.1f);
                LBox(g, "CorrugatedDark", m, rc, new Vector3(W + 0.5f, 0.06f, D + 0.9f), new Vector3(-pitch, 0f, 0f), 1f, true);
                LCol(m, "Roof", rc, new Vector3(W + 0.5f, 0.1f, D + 0.9f), new Vector3(-pitch, 0f, 0f), Layers.IgnoreRaycast);
            }
            // block letters read from the node's -z side, which here is outside the back wall (yaw + 180 mirrored it)
            // painted on the boards: the letters (0.6 px deep) and the chalk cross stood 1.3-1.5 cm off the wall face (-D/2 - 0.06)
            SignText(props, name, m.MultiplyPoint3x4(new Vector3(-1.2f, 1.6f, -D * 0.5f - 0.06f - 0.007f)), yaw, 0.16f, new Color(0.82f, 0.8f, 0.72f));
            Loot(m.MultiplyPoint3x4(new Vector3(-1.2f, 1.03f, D * 0.5f - 0.18f)), "lt_camp", 0.6f);
            Loot(m.MultiplyPoint3x4(new Vector3(1.0f, 0.5f, D * 0.5f - 0.45f)), "lt_house", 0.5f);
            if (safeRoom)
            {
                LBox(g, "SignWhite", m, new Vector3(0.9f, 1.4f, -D * 0.5f - 0.064f), new Vector3(0.05f, 0.45f, 0.008f), new Vector3(0f, 0f, 45f));
                LBox(g, "SignWhite", m, new Vector3(0.9f, 1.4f, -D * 0.5f - 0.064f), new Vector3(0.05f, 0.45f, 0.008f), new Vector3(0f, 0f, -45f));
                Prop("wooden_lantern_01", props, m.MultiplyPoint3x4(new Vector3(1.5f, 1.02f, D * 0.5f - 0.18f)), yaw, 1f, false);
                PointLight("Hide_ParaffinLamp", m.MultiplyPoint3x4(new Vector3(1.5f, 1.4f, D * 0.5f - 0.3f)), new Color(1f, 0.55f, 0.25f), 1.1f, 5f);
                var crate = Prop("wooden_crate_01", props, m.MultiplyPoint3x4(new Vector3(-1.4f, 0.02f, -0.6f)), yaw + 10f, 0.8f, true, null, "Crate_supplies");
                if (crate) BuildKit.Container(ctx.build, crate, "lt_camp", "Supply Crate", 1, 2, null, 0.15f);
                Region(name == "HIDE B" ? "North Hide safe room" : "Hide safe room", at, 3f, 6, "Chalk cross, a lamp, a tin of beans. Keep the flaps down.");
            }
            KeepOut(at, 4.5f);
        }

        // ==================================================================== the canal
        void BuildCanal()
        {
            var g = new Geo("Canal", 48f);
            float top = Towpath, bed = -2.05f;
            // stone walls both sides, coping on top, ladders now and then
            for (float x = -CanalEnd; x < CanalEnd; x += 12f)
            {
                float x1 = Mathf.Min(x + 12f, CanalEnd);
                foreach (int s in new[] { -1, 1 })
                {
                    bool inLock = x1 > LockX0 && x < LockX1;
                    float zf = CanalZ + s * (CanalHalf + 0.3f);
                    float wallTop = s > 0 ? top : 0.6f;
                    var c = L((x + x1) * 0.5f, zf, (wallTop + bed) * 0.5f);
                    g.anchor = c;
                    g.Box("Stone", c, Quaternion.identity, new Vector3(x1 - x, wallTop - bed, 0.6f), 1f, new Vector2(x, bed));
                    var cc = L((x + x1) * 0.5f, zf, wallTop + 0.06f);
                    g.Box("ConcreteMoss", cc, Quaternion.identity, new Vector3(x1 - x, 0.14f, 0.75f), 1f, new Vector2(x, 0f));
                    Col(colliders, "CanalWall", c, Quaternion.identity, new Vector3(x1 - x, wallTop - bed, 0.6f));
                    if (inLock) continue;
                    if (Hash(x, s) < 0.12f)
                    {
                        // a rusty ladder out of the water: also where the drowned climb out
                        for (int r = 0; r < 7; r++)
                        {
                            var rc = L(x + 6f, CanalZ + s * (CanalHalf - 0.05f), CanalWater - 0.8f + r * 0.28f);
                            g.Box("Rust", rc, Quaternion.identity, new Vector3(0.45f, 0.03f, 0.03f));
                        }
                        foreach (int k in new[] { -1, 1 }) g.Beam("Rust", L(x + 6f + k * 0.22f, CanalZ + s * (CanalHalf - 0.05f), CanalWater - 0.9f), L(x + 6f + k * 0.22f, CanalZ + s * (CanalHalf - 0.05f), wallTop + 0.4f), 0.04f, 0.04f);
                        HordeEntry(new Vector2(x + 6f, CanalZ + s * (CanalHalf - 1.2f)), CanalWater - 0.9f, new Vector2(x + 6f, CanalZ + s * (CanalHalf + 2.5f)), "canal ladder");
                    }
                    if (s > 0 && Hash(x * 1.3f, 7f) < 0.3f)
                    {
                        // mooring bollard on the towpath
                        var bc = L(x + 3f, CanalZ + CanalHalf + 1.1f, top + 0.3f);
                        g.anchor = bc;
                        g.Cylinder("SteelDark", bc - Vector3.up * 0.3f, bc + Vector3.up * 0.25f, 0.14f, 8);
                    }
                }
            }
            // headwalls with culvert grilles at both ends
            foreach (int s in new[] { -1, 1 })
            {
                var hc = L(s * (CanalEnd + 0.3f), CanalZ, (top + bed) * 0.5f);
                g.anchor = hc;
                g.Box("Stone", hc, Quaternion.identity, new Vector3(0.6f, top - bed, CanalHalf * 2f + 1.2f));
                Col(colliders, "CanalWall", hc, Quaternion.identity, new Vector3(0.6f, top - bed, CanalHalf * 2f + 1.2f));
                for (int i = 0; i < 9; i++)
                    g.Beam("Rust", L(s * (CanalEnd - 0.05f), CanalZ - 1.6f + i * 0.4f, bed + 0.2f), L(s * (CanalEnd - 0.05f), CanalZ - 1.6f + i * 0.4f, CanalWater + 0.5f), 0.05f, 0.05f);
                var arch = L(s * (CanalEnd - 0.1f), CanalZ, CanalWater + 0.1f);
                g.Box("Black", arch, Quaternion.identity, new Vector3(0.05f, 1.6f, 3.6f));
            }
            BuildLock(g);
            Shadows(g.Emit(root, Mat, true), true);

            // boats: two moored narrowboats, a sunk work barge across the cut, one gone down at the east end
            var bg = new Geo("Boats", 64f);
            Narrowboat(bg, new Vector2(-95f, CanalZ + CanalHalf - 1.2f), 90f, 20f, "BoatGreen", 0f, 0f, true);
            Narrowboat(bg, new Vector2(-32f, CanalZ + CanalHalf - 1.2f), 90f, 17f, "BoatRed", 0f, 0f, true);
            Narrowboat(bg, new Vector2(130f, CanalZ - 0.4f), 97f, 22f, "Rust", -0.55f, 7f, false, 4.2f);
            Narrowboat(bg, new Vector2(255f, CanalZ + CanalHalf - 1.4f), 88f, 18f, "BoatGreen", -0.75f, 16f, true);
            Shadows(bg.Emit(root, Mat, true), true);

            // the anglers' hut on the towpath, with its peg platforms
            var ag = new Geo("Anglers", 64f);
            var m = Frame(P(Anglers.x, Anglers.y, 0.1f), 180f);
            LBox(ag, "Concrete", m, new Vector3(0f, -0.05f, 0f), new Vector3(3.6f, 0.2f, 4.6f));
            LWall(ag, "Corrugated", m, new Vector3(-1.6f, 0f, 2.2f), new Vector3(1.6f, 0f, 2.2f), 2.3f, 0.06f, new[] { new Vector4(1.0f, 0.9f, 2.0f, 0f), new Vector4(2.4f, 0.8f, 0.6f, 1.1f) }, "Wall_shed", "PlanksWet", true);
            LWall(ag, "Corrugated", m, new Vector3(1.6f, 0f, -2.2f), new Vector3(-1.6f, 0f, -2.2f), 2.1f, 0.06f, null, "Wall_shed", null, true);
            LWall(ag, "Corrugated", m, new Vector3(-1.6f, 0f, -2.2f), new Vector3(-1.6f, 0f, 2.2f), 2.1f, 0.06f, null, "Wall_shed", null, true);
            LWall(ag, "Corrugated", m, new Vector3(1.6f, 0f, 2.2f), new Vector3(1.6f, 0f, -2.2f), 2.1f, 0.06f, null, "Wall_shed", null, true);
            LBox(ag, "CorrugatedDark", m, new Vector3(0f, 2.25f, 0f), new Vector3(3.9f, 0.05f, 5.0f), new Vector3(-6f, 0f, 0f), 1f, true);
            LCol(m, "Roof", new Vector3(0f, 2.25f, 0f), new Vector3(3.9f, 0.1f, 5.0f), new Vector3(-6f, 0f, 0f), Layers.IgnoreRaycast);
            LBox(ag, "Planks", m, new Vector3(0f, 0.75f, -1.7f), new Vector3(3f, 0.05f, 0.6f));
            LCol(m, "Table", new Vector3(0f, 0.4f, -1.7f), new Vector3(3f, 0.8f, 0.6f));
            for (int i = 0; i < 5; i++) LBeam(ag, "Black", m, new Vector3(-1.5f, 0.1f, -0.8f + i * 0.25f), new Vector3(-1.45f, 2.0f, -0.6f + i * 0.25f), 0.02f, 0.02f);
            LBox(ag, "SignWhite", m, new Vector3(-0.5f, 1.5f, 2.24f), new Vector3(1.4f, 0.45f, 0.02f));
            SignText(props, "ANGLERS", m.MultiplyPoint3x4(new Vector3(-0.5f, 1.5f, 2.28f)), 0f, 0.14f, new Color(0.08f, 0.08f, 0.08f));
            Loot(m.MultiplyPoint3x4(new Vector3(-0.6f, 0.8f, -1.7f)), "lt_camp", 0.7f);
            Loot(m.MultiplyPoint3x4(new Vector3(0.8f, 0.8f, -1.7f)), "lt_hardware", 0.6f);
            var tackle = Prop("metal_trash_can", props, m.MultiplyPoint3x4(new Vector3(1.1f, 0f, 0.3f)), 0f, 0.9f, true, null, "Bin_tackle");
            if (tackle) BuildKit.Container(ctx.build, tackle, "lt_camp", "Tackle Bin", 0, 2, null, 0.3f);
            foreach (float x in new[] { -178f, -146f, -118f })
            {
                var pm = Frame(L(x, CanalZ + CanalHalf + 0.6f, top + 0.05f), 0f);
                LBox(ag, "PlanksWet", pm, Vector3.zero, new Vector3(1.6f, 0.08f, 1.4f));
                foreach (int sx in new[] { -1, 1 }) LBox(ag, "PlanksWet", pm, new Vector3(sx * 0.7f, -0.9f, -0.6f), new Vector3(0.1f, 1.8f, 0.1f));
            }
            Shadows(ag.Emit(root, Mat, true), true);
            KeepOut(Anglers, 5f);
            Prop("lifebuoy", props, L(-60f, CanalZ + CanalHalf + 1.0f, top + 1.2f), 0f, 1f, false);
            Prop("lifebuoy", props, L(LockX1 + 4f, CanalZ + CanalHalf + 1.0f, top + 1.2f), 0f, 1f, false);
        }

        void BuildLock(Geo g)
        {
            float top = Towpath, floor = -2.7f;
            foreach (int s in new[] { -1, 1 })
            {
                var c = L((LockX0 + LockX1) * 0.5f, CanalZ + s * (LockHalf + 0.35f), (top + floor) * 0.5f);
                g.anchor = c;
                g.Box("Stone", c, Quaternion.identity, new Vector3(LockX1 - LockX0, top - floor, 0.7f), 1f, new Vector2(LockX0, floor));
                Col(colliders, "LockWall", c, Quaternion.identity, new Vector3(LockX1 - LockX0, top - floor, 0.7f));
                // the lock's sides: stone paving between the chamber and the canal walls
                var pc = L((LockX0 + LockX1) * 0.5f, CanalZ + s * (LockHalf + CanalHalf + 0.7f) * 0.5f, top + 0.02f);
                g.Box("ConcreteMoss", pc, Quaternion.identity, new Vector3(LockX1 - LockX0, 0.12f, CanalHalf - LockHalf + 0.1f));
                Col(colliders, "LockSide", pc - Vector3.up * 0.4f, Quaternion.identity, new Vector3(LockX1 - LockX0, 0.9f, CanalHalf - LockHalf + 0.1f));
                // ladder rungs down the chamber walls
                for (int r = 0; r < 10; r++) g.Box("Rust", L(40f, CanalZ + s * (LockHalf - 0.02f), floor + 0.3f + r * 0.3f), Quaternion.identity, new Vector3(0.45f, 0.03f, 0.04f));
            }
            HordeEntry(new Vector2(40f, CanalZ), LockWater - 0.6f, new Vector2(40f, CanalZ + CanalHalf + 2f), "lock chamber ladder");
            // two pairs of mitred gates, closed, with their balance beams out over the banks; a footbridge on the tail gates
            foreach (float gx in new[] { LockX0, LockX1 })
            {
                bool tail = gx == LockX1;
                foreach (int s in new[] { -1, 1 })
                {
                    var hinge = new Vector2(gx, CanalZ + s * LockHalf);
                    float ang = s * (tail ? 18f : -18f);
                    var gm = Frame(L(hinge.x, hinge.y, 0f), ang);
                    float leaf = LockHalf / Mathf.Cos(18f * Mathf.Deg2Rad);
                    LBox(g, "PlanksWet", gm, new Vector3(0f, (top + 0.35f + floor) * 0.5f, -s * leaf * 0.5f), new Vector3(0.35f, top + 0.35f - floor, leaf));
                    LCol(gm, "LockGate_plank", new Vector3(0f, (top + 0.35f + floor) * 0.5f, -s * leaf * 0.5f), new Vector3(0.35f, top + 0.35f - floor, leaf));
                    for (int k = 0; k < 4; k++) LBox(g, "Rust", gm, new Vector3(0.19f, floor + 0.6f + k * 0.8f, -s * leaf * 0.5f), new Vector3(0.03f, 0.08f, leaf));
                    // balance beam: out over the bank
                    var bm = Frame(L(hinge.x, hinge.y + s * 0.2f, top + 0.9f), 0f);
                    LBox(g, "PlanksWet", bm, new Vector3((tail ? 1f : -1f) * 3.2f, 0f, 0f), new Vector3(6.4f, 0.35f, 0.32f));
                    LBox(g, "Rust", bm, new Vector3(0f, 0.3f, 0f), new Vector3(0.3f, 0.5f, 0.3f));
                }
                if (tail)
                {
                    var fb = L(gx + 0.55f, CanalZ, top + 0.42f);
                    g.anchor = fb;
                    g.Box("Planks", fb, Quaternion.identity, new Vector3(0.9f, 0.06f, LockHalf * 2f + 1.6f));
                    Col(colliders, "Boardwalk_plank", fb - Vector3.up * 0.04f, Quaternion.identity, new Vector3(0.9f, 0.12f, LockHalf * 2f + 1.6f));
                    g.Beam("Rust", L(gx + 1.0f, CanalZ - LockHalf - 0.8f, top + 1.4f), L(gx + 1.0f, CanalZ + LockHalf + 0.8f, top + 1.4f), 0.05f, 0.05f);
                    for (float z = -LockHalf - 0.8f; z <= LockHalf + 0.81f; z += 1.6f) g.Beam("Rust", L(gx + 1.0f, CanalZ + z, top + 0.42f), L(gx + 1.0f, CanalZ + z, top + 1.42f), 0.05f, 0.05f);
                }
                // paddle gear
                foreach (int s in new[] { -1, 1 })
                {
                    var pg = L(gx + (tail ? 2.2f : -2.2f), CanalZ + s * (LockHalf + 1.4f), top + 0.45f);
                    g.anchor = pg;
                    g.Box("Rust", pg, Quaternion.identity, new Vector3(0.4f, 0.9f, 0.35f));
                    g.Cylinder("SteelDark", pg + Vector3.up * 0.45f, pg + Vector3.up * 1.1f, 0.05f, 6);
                }
            }
            // the drained chamber's mud floor, with a body face down in it
            var mf = L((LockX0 + LockX1) * 0.5f, CanalZ, floor + 0.02f);
            g.anchor = mf;
            g.Box("MudGeo", mf, Quaternion.identity, new Vector3(LockX1 - LockX0, 0.04f, LockHalf * 2f));
            Corpse(L(36f, CanalZ + 0.6f, floor + 0.1f), 30f);
            KeepOut(new Vector2((LockX0 + LockX1) * 0.5f, CanalZ), 22f);
        }

        /// <summary>A steel narrowboat (or a wider work barge): pointed bow, cabin with a window band, roof clutter.
        /// sink = how far below its waterline it has settled, roll = list in degrees.</summary>
        void Narrowboat(Geo g, Vector2 at, float yaw, float len, string paint, float sink, float roll, bool cabin, float beam = 2.08f)
        {
            float wl = CanalWater + sink;
            var m = Frame(L(at.x, at.y, wl), yaw, 0f, roll);
            float hb = beam * 0.5f, half = len * 0.5f;
            var hull = new[] { new Vector2(-hb, -half), new Vector2(-hb, half - 3.2f), new Vector2(-hb * 0.55f, half - 1.0f), new Vector2(0f, half), new Vector2(hb * 0.55f, half - 1.0f), new Vector2(hb, half - 3.2f), new Vector2(hb, -half) };
            g.anchor = m.MultiplyPoint3x4(Vector3.zero);
            g.Prism("SteelDark", hull, -0.7f, 0.25f, m, 1f, true);
            g.Prism("Rust", hull, 0.25f, 0.42f, m, 1f, false);
            LBox(g, "Rubber", m, new Vector3(0f, 0.2f, half + 0.05f), new Vector3(0.35f, 0.3f, 0.3f));
            if (cabin)
            {
                float c0 = -half + 1.6f, c1 = half - 4.2f;
                LBox(g, paint, m, new Vector3(0f, 0.42f + 0.55f, (c0 + c1) * 0.5f), new Vector3(beam - 0.14f, 1.1f, c1 - c0));
                LBox(g, "BoatCream", m, new Vector3(0f, 0.42f + 1.12f, (c0 + c1) * 0.5f), new Vector3(beam - 0.04f, 0.06f, c1 - c0 + 0.1f));
                for (float z = c0 + 1.2f; z < c1 - 1f; z += 1.6f)
                    foreach (int s in new[] { -1, 1 }) LBox(g, "Glass", m, new Vector3(s * (hb - 0.06f), 1.1f, z), new Vector3(0.03f, 0.38f, 0.55f));
                for (int i = 0; i < 3; i++) LBox(g, "PlanksWet", m, new Vector3(-0.3f + i * 0.3f, 1.62f, (c0 + c1) * 0.5f + 1.5f), new Vector3(0.22f, 0.04f, 3.2f), new Vector3(0f, (i - 1) * 4f, 0f));
                LTube(g, "SteelDark", m, new Vector3(0.5f, 1.55f, c1 - 1.2f), new Vector3(0.5f, 2.05f, c1 - 1.2f), 0.07f, 8);
                LBeam(g, "SteelDark", m, new Vector3(0f, 0.7f, -half), new Vector3(0f, 0.95f, -half - 1.2f), 0.05f, 0.05f);
                for (int i = 0; i < 4; i++) LTube(g, "Rubber", m, new Vector3(hb + 0.08f, 0.15f, -half + 3f + i * (len - 6f) / 3f), new Vector3(hb + 0.08f, 0.45f, -half + 3f + i * (len - 6f) / 3f), 0.2f, 8);
                Loot(m.MultiplyPoint3x4(new Vector3(0f, 0.5f, half - 2.4f)), Hash(at.x, 2f) < 0.5f ? "lt_kitchen" : "lt_house", 0.6f);
            }
            else
            {
                // the work barge: open hold half full of water and rubbish
                LBox(g, "Rust", m, new Vector3(0f, 0.15f, 0f), new Vector3(beam - 0.4f, 0.05f, len - 3.6f));
                for (int i = 0; i < 3; i++) LBox(g, "Rust", m, new Vector3(0f, 0.5f, -half + 4f + i * 6f), new Vector3(beam, 0.12f, 0.25f));
            }
            LCol(m, "Boat_container", new Vector3(0f, 0.4f, 0f), new Vector3(beam, cabin ? 2.2f : 1.4f, len));
            KeepOut(at, half + 1f);
        }

        // ==================================================================== the pumping station (crescendo)
        /// <summary>
        /// Gors land-drainage pumping station. Its electric drive is dead; the flood pump runs off a vehicle: back the
        /// tractor (or your own car) onto the hook-up bay, couple the drive, and the pump starts - loud, with the siren
        /// on the roof - while the sump's water falls (the timer). The objects are named Crescendo_* for the
        /// integration pass's CrescendoEvent; no runtime script is added here.
        /// </summary>
        void BuildPumpHouse()
        {
            var g = new Geo("PumpHouse", 64f);
            var c = PumpHouse;
            var m = Frame(L(c.x, c.y, 0.15f), 0f);
            const float W = 16f, D = 10f, H = 6.5f;
            float hw = W * 0.5f, hd = D * 0.5f;
            LBox(g, "Concrete", m, new Vector3(0f, -0.3f, 0f), new Vector3(W + 6f, 0.6f, D + 6f));
            LCol(m, "Foundation", new Vector3(0f, -0.3f, 0f), new Vector3(W + 6f, 0.6f, D + 6f));
            // north: roller door half up; east: the personnel door; high windows all round
            LWall(g, "Brick", m, new Vector3(-hw, 0, hd), new Vector3(hw, 0, hd), H, 0.35f, new[] { new Vector4(6f, 4f, 2.6f, 0f), new Vector4(12.5f, 1.6f, 1.4f, 3.6f) }, "Wall_brick", "Concrete", true);
            LWall(g, "Brick", m, new Vector3(hw, 0, -hd), new Vector3(-hw, 0, -hd), H, 0.35f, new[] { new Vector4(3f, 1.6f, 1.4f, 3.6f), new Vector4(8f, 1.6f, 1.4f, 3.6f), new Vector4(13f, 1.6f, 1.4f, 3.6f) }, "Wall_brick", "Concrete", true);
            LWall(g, "Brick", m, new Vector3(hw - 0.17f, 0, hd - 0.2f), new Vector3(hw - 0.17f, 0, -hd + 0.2f), H, 0.35f, new[] { new Vector4(3f, 1.0f, 2.1f, 0f), new Vector4(7f, 1.4f, 1.4f, 3.6f) }, "Wall_brick", "Concrete", true);
            LWall(g, "Brick", m, new Vector3(-hw + 0.17f, 0, -hd + 0.2f), new Vector3(-hw + 0.17f, 0, hd - 0.2f), H, 0.35f, new[] { new Vector4(5f, 1.4f, 1.4f, 3.6f) }, "Wall_brick", "Concrete", true);
            LBox(g, "Rust", m, new Vector3(-hw + 6f, 3.9f, hd + 0.05f), new Vector3(4f, 2.6f, 0.08f));
            LBox(g, "SteelDark", m, new Vector3(-hw + 6f, 5.3f, hd + 0.25f), new Vector3(4.4f, 0.5f, 0.5f));
            for (int i = 0; i < 6; i++) LBox(g, "Glass", m, new Vector3(-hw + 3f + i * 2.4f, 4.3f, (i % 2 == 0 ? -1 : 1) * (hd + 0.2f)), new Vector3(0.6f, 0.5f, 0.02f), new Vector3(0f, 0f, i * 23f));
            LGable(g, "CorrugatedDark", "Brick", Frame(L(c.x, c.y, 0.15f), 90f), D, W, H, 2.4f, 0.5f);
            LBox(g, "Concrete", m, new Vector3(0f, H + 0.05f, 0f), new Vector3(W - 0.4f, 0.1f, D - 0.4f));
            // inside: two pumps on the sump, a gantry beam, the control panel, the drive shaft from the hook-up bay
            foreach (float x in new[] { -3f, 2.5f })
            {
                LTube(g, "TankDark", m, new Vector3(x, 0f, -1f), new Vector3(x, 2.2f, -1f), 0.85f, 16);
                LTube(g, "Rust", m, new Vector3(x, 2.2f, -1f), new Vector3(x, 3.1f, -1f), 0.55f, 12);
                LTube(g, "Rust", m, new Vector3(x, 1.3f, -1.6f), new Vector3(x, 1.3f, -hd - 1.5f), 0.42f, 12);
                LCol(m, "Pump_engine", new Vector3(x, 1.5f, -1f), new Vector3(1.7f, 3.1f, 1.7f));
            }
            LBeam(g, "SteelDark", m, new Vector3(-hw + 0.3f, 5.6f, 0f), new Vector3(hw - 0.3f, 5.6f, 0f), 0.3f, 0.5f);
            var panel = new Vector3(-hw + 0.6f, 1.1f, 1.5f);
            LBox(g, "SteelDark", m, panel, new Vector3(0.6f, 2.2f, 3.2f));
            for (int i = 0; i < 6; i++) LBox(g, i == 2 ? "RedLamp" : "Steel", m, panel + new Vector3(0.31f, 0.5f - (i / 3) * 0.6f, -0.8f + (i % 3) * 0.8f), new Vector3(0.03f, 0.18f, 0.18f));
            LCol(m, "Panel_container", panel, new Vector3(0.6f, 2.2f, 3.2f));
            // the drive: a shaft from the pump gearbox out through the east wall to a coupling on the hook-up bay
            LTube(g, "Rust", m, new Vector3(2.5f, 2.6f, -1f), new Vector3(hw + 3.2f, 0.75f, -1f), 0.09f, 8);
            LBox(g, "Yellow", m, new Vector3(hw + 3.3f, 0.6f, -1f), new Vector3(0.6f, 0.6f, 0.6f));
            LBox(g, "SteelDark", m, new Vector3(hw + 3.7f, 0.75f, -1f), new Vector3(0.25f, 0.3f, 0.3f));
            // the hook-up bay: yellow hatched pad, wheel stops, a sign
            var bay = Frame(L(c.x + hw + 7f, c.y - 1f, 0.16f), 90f);
            for (int i = 0; i < 7; i++) LBox(g, i % 2 == 0 ? "SignYellow" : "Black", bay, new Vector3(0f, 0.01f, -3f + i * 1.0f), new Vector3(3.2f, 0.02f, 0.9f), new Vector3(0f, 35f, 0f));
            foreach (int s in new[] { -1, 1 }) { LBox(g, "SignYellow", bay, new Vector3(s * 1.0f, 0.1f, 3.4f), new Vector3(0.5f, 0.2f, 0.25f)); LCol(bay, "WheelStop", new Vector3(s * 1.0f, 0.1f, 3.4f), new Vector3(0.5f, 0.2f, 0.25f)); }
            SignBoard(g, new Vector2(c.x + hw + 3.6f, c.y + 3.5f), 90f, 2.4f, 1.2f, 1.0f, "SignYellow", "PUMP DRIVE", "REVERSE VEHICLE HERE", new Color(0.08f, 0.08f, 0.08f), 0.2f);
            var cres = Node(gameplay, "Crescendo_FloodPump", L(c.x, c.y, 1f), 0f).transform;
            var hook = Node(cres, "HookupSpot", L(c.x + hw + 7f, c.y - 1f, 0.2f), -90f);     // the vehicle's rear axle goes here, facing east (away from the wall)
            hook.AddComponent<BoxCollider>().isTrigger = true;
            hook.GetComponent<BoxCollider>().size = new Vector3(3.2f, 2.5f, 6.5f);
            hook.layer = Layers.IgnoreRaycast;
            Node(cres, "Coupling", L(c.x + hw + 3.7f, c.y - 1f, 0.9f), 90f);
            Node(cres, "ControlPanel", m.MultiplyPoint3x4(panel), 90f);
            Node(cres, "SumpWaterTimer", L(c.x - 6f, c.y + 11f, FenWater), 0f);                // the sump's water falls while the pump runs
            // the siren on its mast at the north-east corner, with a beacon
            var mast = Frame(L(c.x + hw + 1.2f, c.y + hd + 1.2f, 0.15f), 0f);
            LTube(g, "SteelDark", mast, Vector3.zero, new Vector3(0f, 10.5f, 0f), 0.12f, 8);
            LTube(g, "Steel", mast, new Vector3(-0.1f, 10.2f, 0f), new Vector3(0.7f, 10.2f, 0f), 0.22f, 10);
            LTube(g, "Steel", mast, new Vector3(0.1f, 10.2f, 0f), new Vector3(-0.7f, 10.2f, 0f), 0.22f, 10);
            LBox(g, "RedLamp", mast, new Vector3(0f, 10.75f, 0f), new Vector3(0.2f, 0.25f, 0.2f));
            Col(colliders, "SirenPole", mast.MultiplyPoint3x4(new Vector3(0f, 5f, 0f)), Quaternion.identity, new Vector3(0.3f, 10f, 0.3f));
            var siren = Node(cres, "Siren", mast.MultiplyPoint3x4(new Vector3(0f, 10.2f, 0f)), 0f);
            var src = siren.AddComponent<AudioSource>();
            src.playOnAwake = false; src.loop = true; src.spatialBlend = 1f; src.maxDistance = 450f; src.rolloffMode = AudioRolloffMode.Linear;
            // outfalls into the canal and the intake screen on the drain
            foreach (float x in new[] { -3f, 2.5f })
            {
                var of = L(c.x + x, CanalZ + CanalHalf + 0.05f, CanalWater + 0.35f);
                g.anchor = of;
                g.Cylinder("ConcreteMoss", of + Vector3.forward * 0.5f, of - Vector3.forward * 0.3f, 0.55f, 12);
                g.Box("Black", of - Vector3.forward * 0.31f, Quaternion.identity, new Vector3(0.75f, 0.75f, 0.02f));
            }
            var intake = L(Drain[Drain.Length - 1].x, Drain[Drain.Length - 1].y + 0.5f, -0.6f);
            g.anchor = intake;
            g.Box("ConcreteMoss", intake + Vector3.up * 0.3f, Quaternion.Euler(0f, 30f, 0f), new Vector3(6f, 2.2f, 0.6f));
            for (int i = 0; i < 12; i++) g.Beam("Rust", intake + Quaternion.Euler(0f, 30f, 0f) * new Vector3(-2.2f + i * 0.4f, -0.7f, -0.4f), intake + Quaternion.Euler(0f, 30f, 0f) * new Vector3(-2.2f + i * 0.4f, 0.9f, -0.9f), 0.05f, 0.05f);
            HordeEntry(new Vector2(Drain[Drain.Length - 1].x - 2f, Drain[Drain.Length - 1].y - 2f), -1.3f, new Vector2(c.x - 4f, c.y + 9f), "pump-house intake");
            // palisade fence round the compound, the gate open to the drain walk
            Palisade(g, new Vector2(c.x - 14f, c.y - 10f), new Vector2(c.x + 16f, c.y - 10f));
            Palisade(g, new Vector2(c.x + 16f, c.y - 10f), new Vector2(c.x + 16f, c.y + 17f));
            Palisade(g, new Vector2(c.x - 14f, c.y + 17f), new Vector2(c.x - 14f, c.y - 10f));
            Palisade(g, new Vector2(c.x + 16f, c.y + 17f), new Vector2(c.x + 1f, c.y + 17f));
            Palisade(g, new Vector2(c.x - 4f, c.y + 17f), new Vector2(c.x - 14f, c.y + 17f));
            // the yard: transformer box, generator, diesel, drums; the sodium lamp over the door
            Prop("utility_box_01", props, L(c.x - 11f, c.y + 6f, 0.15f), 90f, 1.3f, true, null, "Utility_container");
            var gen = Prop("portable_generator", props, L(c.x + 3f, c.y + 8.5f, 0.15f), 20f, 1f, true, null, "Generator_engine");
            Prop("propane_tank", props, L(c.x - 10f, c.y - 7f, 0.15f), 0f, 1f, true, null, "Tank_container");
            for (int i = 0; i < 5; i++) Prop("barrel_03", props, L(c.x + 11f + (i % 3) * 0.75f, c.y + 12f + (i / 3) * 0.8f, 0.15f), i * 40f, 1f, true, null, "Barrel_drum");
            Prop("security_light", props, m.MultiplyPoint3x4(new Vector3(-hw + 6f, 5.7f, hd + 0.3f)), 0f, 1.2f, false);
            PointLight("PumpHouse_Sodium", m.MultiplyPoint3x4(new Vector3(-hw + 6f, 5.4f, hd + 1.2f)), new Color(1f, 0.62f, 0.3f), 2.4f, 18f);
            Loot(m.MultiplyPoint3x4(new Vector3(5.5f, 0.05f, 3.5f)), "lt_hardware", 0.75f);
            Loot(m.MultiplyPoint3x4(new Vector3(-5.5f, 0.05f, 3.2f)), "lt_garage", 0.65f);
            var toolbox = Prop("wooden_crate_01", props, m.MultiplyPoint3x4(new Vector3(6.4f, 0f, -3.4f)), 10f, 1f, true, null, "Crate_tools");
            if (toolbox) BuildKit.Container(ctx.build, toolbox, "lt_hardware", "Tool Crate", 1, 3, null, 0.15f);
            Shadows(g.Emit(root, Mat, true), true);
            Tractor(new Vector2(c.x + hw + 12f, c.y + 8f), 200f);
            KeepOut(c, 20f);
            KeepOut(new Vector2(c.x + hw + 9f, c.y), 9f);
        }

        void Palisade(Geo g, Vector2 a, Vector2 b)
        {
            float len = Vector2.Distance(a, b);
            var dir = (b - a) / len;
            float yaw = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;
            for (float s = 0.06f; s < len; s += 0.14f)
            {
                var p = a + dir * s;
                float gy = GroundOff(p.x, p.y);
                var c = L(p.x, p.y, Mathf.Max(gy, FenWater) + 1.15f);
                g.anchor = c;
                g.Box("SteelDark", c, Quaternion.Euler(0f, yaw, 0f), new Vector3(0.07f, 2.4f, 0.025f));
            }
            foreach (float y in new[] { 0.4f, 2.0f })
                g.Beam("SteelDark", L(a.x, a.y, GroundOff(a.x, a.y) + y), L(b.x, b.y, GroundOff(b.x, b.y) + y), 0.05f, 0.06f);
            var mid = (a + b) * 0.5f;
            Col(colliders, "Fence_rail", L(mid.x, mid.y, GroundOff(mid.x, mid.y) + 1.2f), Quaternion.Euler(0f, yaw, 0f), new Vector3(0.12f, 2.4f, len));
        }

        /// <summary>A farm tractor left by the pumping station: the crescendo's intended engine.</summary>
        void Tractor(Vector2 at, float yaw)
        {
            var g = new Geo("Tractor", 64f);
            var m = Frame(P(at.x, at.y), yaw);
            LBox(g, "BoatRed", m, new Vector3(0f, 1.05f, 0.9f), new Vector3(0.9f, 0.8f, 2.4f));          // bonnet
            LBox(g, "SteelDark", m, new Vector3(0f, 0.7f, 0.4f), new Vector3(0.7f, 0.5f, 3.2f));          // chassis
            LBox(g, "BoatRed", m, new Vector3(0f, 1.0f, -0.9f), new Vector3(1.3f, 0.5f, 1.2f));          // rear body
            foreach (int s in new[] { -1, 1 })
            {
                LTube(g, "Rubber", m, new Vector3(s * 0.75f, 0.82f, -0.9f), new Vector3(s * 1.25f, 0.82f, -0.9f), 0.82f, 20);
                LTube(g, "Yellow", m, new Vector3(s * 0.74f, 0.82f, -0.9f), new Vector3(s * 0.76f, 0.82f, -0.9f), 0.5f, 16, true);
                LTube(g, "Rubber", m, new Vector3(s * 0.55f, 0.48f, 1.6f), new Vector3(s * 0.88f, 0.48f, 1.6f), 0.48f, 16);
                LTube(g, "Yellow", m, new Vector3(s * 0.54f, 0.48f, 1.6f), new Vector3(s * 0.56f, 0.48f, 1.6f), 0.3f, 12, true);
                LBox(g, "BoatRed", m, new Vector3(s * 1.0f, 1.66f, -0.9f), new Vector3(0.55f, 0.06f, 1.3f));   // mudguards
            }
            // the cab: corner posts, roof, glass
            foreach (int sx in new[] { -1, 1 }) foreach (int sz in new[] { -1, 1 }) LBox(g, "SteelDark", m, new Vector3(sx * 0.6f, 2.0f, -0.9f + sz * 0.55f), new Vector3(0.06f, 1.6f, 0.06f));
            LBox(g, "BoatRed", m, new Vector3(0f, 2.82f, -0.9f), new Vector3(1.4f, 0.08f, 1.35f));
            LBox(g, "Glass", m, new Vector3(0f, 2.0f, -0.33f), new Vector3(1.15f, 1.3f, 0.02f));
            LTube(g, "SteelDark", m, new Vector3(0.3f, 1.4f, 1.7f), new Vector3(0.3f, 2.5f, 1.7f), 0.05f, 6);
            LBox(g, "SteelDark", m, new Vector3(0f, 0.75f, -1.75f), new Vector3(0.5f, 0.2f, 0.35f));   // the PTO at the back
            Shadows(g.Emit(root, Mat, true), true);
            LCol(m, "Tractor_engine", new Vector3(0f, 1.3f, 0.2f), new Vector3(2.5f, 2.6f, 4.4f));
            Node(gameplay, "Crescendo_FloodPump_Tractor", P(at.x, at.y), yaw);
            KeepOut(at, 4f);
        }

        // ==================================================================== the refinery edge
        void BuildRefinery()
        {
            var g = new Geo("Refinery", 64f);
            // the boundary fence: chain-link on steel posts with barbed wire, a gate where the east walk arrives
            Fence(g, new Vector2(252f, -244f), new Vector2(252f, -16f));
            Fence(g, new Vector2(252f, -8f), new Vector2(252f, 318f));
            Fence(g, new Vector2(252f, -244f), new Vector2(378f, -244f));
            Fence(g, new Vector2(252f, 318f), new Vector2(378f, 318f));
            var gate = Frame(P(252f, -8f), 0f);
            LBox(g, "ChainLink", gate, new Vector3(-0.2f, 1.3f, 3.2f), new Vector3(0.03f, 2.4f, 6f), new Vector3(0f, -60f, 0f));
            // the service road
            var l = new List<Vector3>(); var r = new List<Vector3>();
            for (float z = -244f; z <= 318f; z += 8f) { l.Add(P(268.5f, z, 0.04f)); r.Add(P(275.5f, z, 0.04f)); }
            g.Strip("Concrete", l, r, 1f);
            // storage tanks in their bunds
            var tanks = new (Vector2 c, float r, float h, string paint)[]
            {
                (new Vector2(322f, -170f), 15f, 15f, "TankPaint"), (new Vector2(322f, -86f), 15f, 15f, "TankPaint"), (new Vector2(330f, 4f), 13f, 13f, "TankDark"),
                (new Vector2(330f, 86f), 13f, 13f, "TankPaint"), (new Vector2(300f, 168f), 6f, 10f, "TankDark"), (new Vector2(326f, 168f), 6f, 10f, "TankPaint"), (new Vector2(352f, 168f), 6f, 10f, "TankDark"),
            };
            foreach (var t in tanks) Tank(g, t.c, t.r, t.h, t.paint);
            // the pipe rack down the road, branches to the tanks
            PipeRack(g, tanks);
            // control hut by the gate
            var hm = Frame(P(284f, -26f, 0.1f), 90f);
            LBox(g, "Concrete", hm, new Vector3(0f, 1.6f, 0f), new Vector3(8f, 3.2f, 5.6f));
            LBox(g, "Black", hm, new Vector3(0f, 1.05f, -2.81f), new Vector3(1.0f, 2.1f, 0.02f));
            LBox(g, "Glass", hm, new Vector3(2.4f, 1.8f, -2.81f), new Vector3(1.8f, 0.9f, 0.02f));
            LBox(g, "SteelDark", hm, new Vector3(0f, 3.25f, 0f), new Vector3(8.4f, 0.12f, 6f));
            LCol(hm, "Wall_concrete", new Vector3(0f, 1.6f, 0f), new Vector3(8f, 3.2f, 5.6f));
            Loot(hm.MultiplyPoint3x4(new Vector3(-1.2f, 0.05f, -3.6f)), "lt_gas", 0.7f);
            Loot(hm.MultiplyPoint3x4(new Vector3(1.2f, 0.05f, -3.8f)), "lt_hardware", 0.6f);
            for (int i = 0; i < 9; i++) Prop("barrel_03", props, P(290f + (i % 4) * 0.8f, -40f - (i / 4) * 0.85f, 0.1f), i * 37f, 1f, true, null, "Barrel_drum");
            Prop("metal_jerrycan_green", props, P(288f, -38f, 0.1f), 30f, 1f, true);
            SignBoard(g, new Vector2(255f, -20f), 90f, 2.6f, 1.3f, 1.1f, "SignRed", "DANGER", "HIGHLY FLAMMABLE", new Color(0.88f, 0.86f, 0.8f), 0.24f);
            SignBoard(g, new Vector2(255f, -4f), 90f, 2.2f, 1.0f, 1.2f, "SignYellow", "NO ENTRY", "PERYGL", new Color(0.08f, 0.08f, 0.08f), 0.2f);
            // the distillation column and the flare stack: the bog's landmarks
            Column(g, new Vector2(300f, 256f));
            FlareStack(g, new Vector2(342f, 300f));
            Shadows(g.Emit(root, Mat, true), true);
            KeepOut(new Vector2(320f, 40f), 0f);
            HordeEntry(new Vector2(256f, -120f), 0.1f, new Vector2(246f, -120f), "refinery fence");
            HordeEntry(new Vector2(256f, 120f), 0.1f, new Vector2(246f, 122f), "refinery fence");
        }

        void Fence(Geo g, Vector2 a, Vector2 b)
        {
            float len = Vector2.Distance(a, b);
            var dir = (b - a) / len;
            float yaw = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;
            var side = new Vector2(dir.y, -dir.x);
            int n = Mathf.CeilToInt(len / 3f);
            for (int i = 0; i <= n; i++)
            {
                var p = Vector2.Lerp(a, b, i / (float)n);
                float gy = Mathf.Max(GroundOff(p.x, p.y), FenWater);
                var pc = L(p.x, p.y, gy + 1.3f);
                g.anchor = pc;
                g.Box("SteelDark", pc, Quaternion.Euler(0f, yaw, 0f), new Vector3(0.07f, 2.9f, 0.07f));
                var arm0 = L(p.x, p.y, gy + 2.7f); var arm1 = L(p.x + side.x * 0.45f, p.y + side.y * 0.45f, gy + 3.1f);
                g.Beam("SteelDark", arm0, arm1, 0.04f, 0.04f);
                if (i == n) break;
                var q = Vector2.Lerp(a, b, (i + 1) / (float)n);
                float gq = Mathf.Max(GroundOff(q.x, q.y), FenWater);
                var mid = (p + q) * 0.5f;
                var cc = L(mid.x, mid.y, (gy + gq) * 0.5f + 1.3f);
                g.anchor = cc;
                g.Box("ChainLink", cc, Quaternion.Euler(0f, yaw, 0f), new Vector3(0.02f, 2.45f, Vector2.Distance(p, q)), 1f, new Vector2(i * 3f, 0f));
                for (int k = 0; k < 3; k++)
                {
                    float o = 0.15f + k * 0.15f, yy = 2.8f + k * 0.12f;
                    g.Beam("SteelDark", L(p.x + side.x * o, p.y + side.y * o, gy + yy), L(q.x + side.x * o, q.y + side.y * o, gq + yy), 0.015f, 0.015f);
                }
            }
            var m2 = (a + b) * 0.5f;
            Col(colliders, "Fence_rail", L(m2.x, m2.y, 1.5f), Quaternion.Euler(0f, yaw, 0f), new Vector3(0.1f, 3f, len));
        }

        void Tank(Geo g, Vector2 c, float r, float h, string paint)
        {
            var b = P(c.x, c.y, 0f);
            g.anchor = b;
            int sides = Mathf.Clamp(Mathf.RoundToInt(r * 3.2f), 20, 48);
            g.Tube(paint, new[] { b - Vector3.up * 0.3f, b + Vector3.up * h }, new[] { r, r }, sides, 0.5f);
            g.Disc("TankDark", b + Vector3.up * h, r + 0.15f, 0.8f, 0f, r * 0.16f, sides, 0.5f);
            g.Disc("Rust", b + Vector3.up * (h - 0.05f), r - 0.1f, r + 0.4f, 0f, 0f, sides, 0.5f);
            // top railing
            var ring = new List<Vector3>(); var rr = new List<float>();
            for (int i = 0; i <= sides; i++) { float a = i / (float)sides * Mathf.PI * 2f; ring.Add(b + new Vector3(Mathf.Cos(a) * (r + 0.3f), h + 1.05f, Mathf.Sin(a) * (r + 0.3f))); rr.Add(0.03f); }
            g.Tube("Steel", ring, rr, 4, 1f);
            for (int i = 0; i < sides; i += 2) { float a = i / (float)sides * Mathf.PI * 2f; g.Beam("Steel", b + new Vector3(Mathf.Cos(a) * (r + 0.3f), h, Mathf.Sin(a) * (r + 0.3f)), b + new Vector3(Mathf.Cos(a) * (r + 0.3f), h + 1.05f, Mathf.Sin(a) * (r + 0.3f)), 0.04f, 0.04f); }
            // a stair winding up the shell
            int steps = Mathf.RoundToInt(h / 0.22f);
            var rail = new List<Vector3>(); var rails = new List<float>();
            for (int i = 0; i < steps; i++)
            {
                float a = Mathf.PI * 1.2f + i / (float)steps * Mathf.PI * 0.55f;
                var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                var sc = b + d * (r + 0.55f) + Vector3.up * (i * h / steps);
                g.Box("SteelDark", sc, Quaternion.LookRotation(Vector3.Cross(Vector3.up, d)), new Vector3(0.9f, 0.04f, 0.28f));
                rail.Add(sc + d * 0.45f + Vector3.up * 1.0f); rails.Add(0.025f);
            }
            g.Tube("Steel", rail, rails, 4, 1f);
            // the bund: a low concrete wall round the tank
            float bd = r + 6f;
            foreach (var (o, s) in new[] { (new Vector3(0f, 0f, bd), new Vector3(bd * 2f, 1.3f, 0.3f)), (new Vector3(0f, 0f, -bd), new Vector3(bd * 2f, 1.3f, 0.3f)), (new Vector3(bd, 0f, 0f), new Vector3(0.3f, 1.3f, bd * 2f)), (new Vector3(-bd, 0f, 0f), new Vector3(0.3f, 1.3f, bd * 2f)) })
            {
                var wc = b + o + Vector3.up * 0.5f;
                g.anchor = wc;
                g.Box("ConcreteMoss", wc, Quaternion.identity, s, 1f, new Vector2(o.x + o.z, 0f));
                Col(colliders, "Wall_bund", wc, Quaternion.identity, s);
            }
            // the shell as an octagon of colliders
            for (int i = 0; i < 4; i++) Col(colliders, "Tank_container", b + Vector3.up * h * 0.5f, Quaternion.Euler(0f, i * 22.5f, 0f), new Vector3(r * 1.84f, h, r * 0.76f));
            for (int i = 0; i < 4; i++) Col(colliders, "Tank_container", b + Vector3.up * h * 0.5f, Quaternion.Euler(0f, 90f + i * 22.5f, 0f), new Vector3(r * 1.84f, h, r * 0.76f));
            KeepOut(c, r + 7f);
        }

        void PipeRack(Geo g, (Vector2 c, float r, float h, string paint)[] tanks)
        {
            const float x0 = 260f, x1 = 265f;
            for (float z = -230f; z <= 300f; z += 6f)
            {
                foreach (float x in new[] { x0, x1 })
                {
                    var b = P(x, z, 0f);
                    g.anchor = b;
                    g.Box("Rust", b + Vector3.up * 3.3f, Quaternion.identity, new Vector3(0.25f, 6.6f, 0.25f));
                    Col(colliders, "Pole_rack", b + Vector3.up * 3.3f, Quaternion.identity, new Vector3(0.25f, 6.6f, 0.25f));
                }
                foreach (float y in new[] { 4.4f, 6.5f }) g.Beam("Rust", P(x0, z, y), P(x1, z, y), 0.22f, 0.3f);
            }
            var pipes = new (float x, float y, float r, string mat)[]
            {
                (260.6f, 4.75f, 0.32f, "TankDark"), (261.5f, 4.7f, 0.22f, "Rust"), (262.3f, 4.68f, 0.18f, "Yellow"), (263.1f, 4.75f, 0.3f, "Steel"), (264.1f, 4.7f, 0.2f, "Rust"),
                (261f, 6.85f, 0.25f, "TankPaint"), (262.6f, 6.8f, 0.16f, "Yellow"), (264f, 6.9f, 0.35f, "Rust"),
            };
            foreach (var p in pipes)
                for (float z = -232f; z < 302f; z += 24f)
                {
                    float z1 = Mathf.Min(z + 24f, 302f);
                    var a = P(p.x, z, 0f); a.y = ctx.origin.y + p.y;
                    var b = P(p.x, z1, 0f); b.y = ctx.origin.y + p.y;
                    g.anchor = a;
                    g.Cylinder(p.mat, a, b, p.r, 10, 1f, false);
                }
            foreach (var t in tanks)
            {
                var a = L(264.5f, t.c.y, 4.6f);
                var bend = L(264.5f, t.c.y, 0.9f);
                var end = L(t.c.x - t.r - 0.1f, t.c.y, 0.9f);
                g.anchor = a;
                g.Tube("Rust", new[] { a, bend, end }, new[] { 0.2f, 0.2f, 0.2f }, 8, 1f);
                for (float x = 270f; x < t.c.x - t.r; x += 5f) { var s = L(x, t.c.y, 0.45f); g.Box("Concrete", s, Quaternion.identity, new Vector3(0.4f, 0.9f, 0.6f)); }
            }
        }

        void Column(Geo g, Vector2 at)
        {
            var b = P(at.x, at.y, 0f);
            g.anchor = b;
            g.Tube("SkylinePaint", new[] { b, b + Vector3.up * 3f }, new[] { 2.6f, 2.6f }, 24, 0.5f);
            g.Tube("SkylinePaint", new[] { b + Vector3.up * 3f, b + Vector3.up * 44f, b + Vector3.up * 45.5f, b + Vector3.up * 46.2f }, new[] { 2.2f, 2.2f, 1.6f, 0.3f }, 24, 0.5f);
            g.Box("AviationRed", b + Vector3.up * 46.5f, Quaternion.identity, new Vector3(0.45f, 0.45f, 0.45f));
            for (float y = 9f; y < 44f; y += 9f)
            {
                g.Disc("SteelDark", b + Vector3.up * y, 2.2f, 3.4f, 0f, 0f, 24, 1f);
                var ring = new List<Vector3>(); var rr = new List<float>();
                for (int i = 0; i <= 24; i++) { float a = i / 24f * Mathf.PI * 2f; ring.Add(b + new Vector3(Mathf.Cos(a) * 3.35f, y + 1.05f, Mathf.Sin(a) * 3.35f)); rr.Add(0.03f); }
                g.Tube("Steel", ring, rr, 4, 1f);
            }
            for (int i = 0; i < 2; i++) g.Beam("SteelDark", b + new Vector3(2.5f, 0f, -0.25f + i * 0.5f), b + new Vector3(2.5f, 44f, -0.25f + i * 0.5f), 0.05f, 0.05f);
            g.Cylinder("Rust", b + new Vector3(0f, 40f, 0f), b + new Vector3(-9f, 40f, 0f), 0.4f, 10);
            g.Tube("Rust", new[] { b + new Vector3(-9f, 40f, 0f), b + new Vector3(-12f, 38f, 0f), b + new Vector3(-12f, 0.3f, 0f) }, new[] { 0.4f, 0.4f, 0.4f }, 10, 1f);
            Col(colliders, "Tank_container", b + Vector3.up * 23f, Quaternion.identity, new Vector3(4.4f, 46f, 4.4f));
            KeepOut(at, 8f);
        }

        /// <summary>The flare stack: a 76 m three-legged derrick round a riser, still burning off gas. The bog's beacon:
        /// an emissive flame that blooms, one big flickering 1800 K light, an aviation lamp.</summary>
        void FlareStack(Geo g, Vector2 at)
        {
            var b = P(at.x, at.y, 0f);
            const float H = 76f;
            var legs = new Vector3[3];
            for (int i = 0; i < 3; i++) { float a = i / 3f * Mathf.PI * 2f + 0.3f; legs[i] = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)); }
            Vector3 Leg(int i, float y) => b + legs[i] * Mathf.Lerp(7.5f, 1.3f, y / (H - 4f)) + Vector3.up * y;
            for (int i = 0; i < 3; i++)
            {
                g.anchor = Leg(i, 0f);
                g.Tube("SkylineDark", new[] { Leg(i, 0f), Leg(i, H - 4f) }, new[] { 0.32f, 0.2f }, 8, 1f);
                g.Box("Concrete", Leg(i, 0f) + Vector3.up * 0.3f, Quaternion.identity, new Vector3(1.6f, 1.2f, 1.6f));
                Col(colliders, "Pole_flare", Leg(i, 0f) + Vector3.up * 3f, Quaternion.identity, new Vector3(0.8f, 6f, 0.8f));
                for (float y = 0f; y < H - 8f; y += 8f)
                {
                    int j = (i + 1) % 3;
                    g.anchor = Leg(i, y);
                    g.Beam("SkylineDark", Leg(i, y), Leg(j, y + 8f), 0.12f, 0.12f);
                    g.Beam("SkylineDark", Leg(j, y), Leg(i, y + 8f), 0.12f, 0.12f);
                    g.Beam("SkylineDark", Leg(i, y + 8f), Leg(j, y + 8f), 0.14f, 0.14f);
                }
            }
            g.anchor = b;
            g.Tube("SkylineDark", new[] { b, b + Vector3.up * (H + 1f) }, new[] { 0.6f, 0.5f }, 12, 1f);
            g.Tube("SkylineDark", new[] { b + Vector3.up * (H + 1f), b + Vector3.up * (H + 2.2f) }, new[] { 0.75f, 0.7f }, 12, 1f, true);
            for (float y = 20f; y < H; y += 25f) g.Disc("SkylineDark", b + Vector3.up * y, 0.6f, 2.4f, 0f, 0f, 12, 1f);
            // the flame: nested emissive teardrops on the beacon material (fog scaled to 0.1), leaning with the wind,
            // big enough to read as a flame from the far side of the fen
            var f0 = b + Vector3.up * (H + 2.2f);
            var lean = new Vector3(1.6f, 0f, 0.8f);
            g.Tube("Beacon", new[] { f0, f0 + Vector3.up * 2f + lean * 0.2f, f0 + Vector3.up * 4.5f + lean * 0.5f, f0 + Vector3.up * 8f + lean, f0 + Vector3.up * 10.5f + lean * 1.5f }, new[] { 0.7f, 1.8f, 1.6f, 0.9f, 0.05f }, 12, 1f);
            g.Tube("Beacon", new[] { f0 + Vector3.up * 2.5f + lean * 0.4f, f0 + Vector3.up * 6f + lean * 1.2f, f0 + Vector3.up * 13f + lean * 2.6f }, new[] { 1.3f, 1.0f, 0.05f }, 10, 1f);
            g.Tube("Beacon", new[] { f0 + Vector3.up * 1f - lean * 0.2f, f0 + Vector3.up * 3.5f + lean * 0.1f, f0 + Vector3.up * 7f + lean * 0.4f }, new[] { 0.9f, 0.8f, 0.05f }, 8, 1f);
            // aviation warning lamps: the stack top and half way up
            foreach (var (y, s) in new[] { (H + 0.4f, 0.55f), (H * 0.5f, 0.45f) })
            {
                var lp = b + Vector3.up * y + legs[0] * Mathf.Lerp(7.5f, 1.3f, y / (H - 4f)) * (y > H - 4f ? 0f : 1f) + (y > H - 4f ? Vector3.right * 0.8f : Vector3.zero);
                g.anchor = lp;
                g.Box("AviationRed", lp, Quaternion.identity, new Vector3(s, s, s));
            }
            PointLight("FlareStack_AviationLamp", b + Vector3.up * (H + 0.6f) + Vector3.right * 1.2f, new Color(1f, 0.08f, 0.04f), 3f, 14f);
            var fl = PointLight("FlareStack_Fire", f0 + Vector3.up * 5f, new Color(1f, 0.49f, 0.08f), 12f, 130f);
            fl.gameObject.name = "FlareStack_Fire (1800 K, flicker in the integration pass)";
            KeepOut(at, 9f);
        }

        // ==================================================================== pylons
        void BuildPylons()
        {
            var g = new Geo("Pylons", 64f);
            var attach = new List<Vector3[]>();
            for (int i = 0; i < Pylons.Length; i++)
            {
                var p = Pylons[i];
                var dir = (i < Pylons.Length - 1 ? Pylons[i + 1] - p : p - Pylons[i - 1]).normalized;
                float yaw = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;
                // the fourth tower leans: its footings slid into the peat
                var m = Frame(P(p.x, p.y, -0.2f), yaw, 0f, i == 3 ? 7f : 0f);
                attach.Add(Pylon(g, m));
                Col(colliders, "Pylon_pole", P(p.x, p.y, 4f), Quaternion.Euler(0f, yaw, 0f), new Vector3(7f, 8f, 7f));
                KeepOut(p, 7f);
                if (i == 1 || i == 4) SignBoard(g, p + new Vector2(dir.y, -dir.x) * 4.6f, yaw + 90f, 0.9f, 0.6f, 1.2f, "SignWhite", "DANGER", "OF DEATH", new Color(0.55f, 0.08f, 0.06f), 0.11f);
            }
            // conductors: heavy sag between towers, low enough to feel
            for (int i = 0; i < attach.Count - 1; i++)
                for (int k = 0; k < attach[i].Length; k++)
                {
                    var a = attach[i][k]; var b = attach[i + 1][k];
                    var pts = new List<Vector3>(); var rr = new List<float>();
                    for (int s = 0; s <= 24; s++)
                    {
                        float t = s / 24f;
                        pts.Add(Vector3.Lerp(a, b, t) + Vector3.down * (k == attach[i].Length - 1 ? 5f : 7.5f) * 4f * t * (1f - t));
                        rr.Add(k == attach[i].Length - 1 ? 0.018f : 0.028f);
                    }
                    g.anchor = (a + b) * 0.5f;
                    g.Tube("SteelDark", pts, rr, 4, 1f);
                }
            Shadows(g.Emit(root, Mat, true, 0.004f), true);
        }

        /// <summary>A lattice suspension tower (44 m) in its own frame; returns the six conductor points and the earth wire.</summary>
        Vector3[] Pylon(Geo g, Matrix4x4 m)
        {
            float[] levels = { 0f, 6f, 12f, 18f, 24f, 27f, 33f, 39f, 44f };
            float Half(float y) => y <= 27f ? Mathf.Lerp(4.2f, 1.25f, y / 27f) : Mathf.Lerp(1.25f, 0.7f, (y - 27f) / 17f);
            Vector3 Corner(int c, float y) { float h = Half(y); return new Vector3((c == 0 || c == 3) ? -h : h, y, (c < 2) ? -h : h); }
            for (int li = 0; li < levels.Length - 1; li++)
            {
                float y0 = levels[li], y1 = levels[li + 1];
                for (int c = 0; c < 4; c++)
                {
                    int n = (c + 1) % 4;
                    LBeam(g, "PylonSteel", m, Corner(c, y0), Corner(c, y1), 0.2f, 0.2f);
                    LBeam(g, "PylonSteel", m, Corner(c, y1), Corner(n, y1), 0.1f, 0.1f);
                    LBeam(g, "PylonSteel", m, Corner(c, y0), Corner(n, y1), 0.07f, 0.07f);
                    LBeam(g, "PylonSteel", m, Corner(n, y0), Corner(c, y1), 0.07f, 0.07f);
                }
            }
            foreach (int c in new[] { 0, 1, 2, 3 }) LBox(g, "Concrete", m, Corner(c, 0f) + Vector3.up * 0.2f, new Vector3(1.4f, 0.9f, 1.4f));
            var pts = new List<Vector3>();
            float[] arms = { 27f, 33f, 39f };
            float[] reach = { 6.2f, 7.2f, 5.8f };
            for (int a = 0; a < 3; a++)
                foreach (int s in new[] { -1, 1 })
                {
                    float y = arms[a], h = Half(y);
                    var tip = new Vector3(s * (h + reach[a]), y, 0f);
                    LBeam(g, "PylonSteel", m, new Vector3(s * h, y, -h), tip, 0.12f, 0.12f);
                    LBeam(g, "PylonSteel", m, new Vector3(s * h, y, h), tip, 0.12f, 0.12f);
                    LBeam(g, "PylonSteel", m, new Vector3(s * Half(y + 3f), y + 3f, 0f), tip, 0.08f, 0.08f);
                    // insulator string
                    LTube(g, "SteelDark", m, tip, tip - Vector3.up * 2.6f, 0.13f, 8, false);
                    pts.Add(m.MultiplyPoint3x4(tip - Vector3.up * 2.7f));
                }
            LBeam(g, "PylonSteel", m, new Vector3(0f, 44f, -0.7f), new Vector3(0f, 46f, 0f), 0.1f, 0.1f);
            LBeam(g, "PylonSteel", m, new Vector3(0f, 44f, 0.7f), new Vector3(0f, 46f, 0f), 0.1f, 0.1f);
            pts.Add(m.MultiplyPoint3x4(new Vector3(0f, 46f, 0f)));
            return pts.ToArray();
        }

        // ==================================================================== the railway
        float RailY(float x)
        {
            if (Mathf.Abs(x - BridgeX) < 12.5f) return ctx.origin.y + 5.2f;
            return ctx.groundY(ctx.origin.x + x, ctx.origin.z + RailZ);
        }

        void BuildRailway()
        {
            var g = new Geo("Railway", 48f);
            const float x0 = -372f, x1 = 372f;
            foreach (int track in new[] { -1, 1 })
            {
                float tz = RailZ + track * 2.05f;
                for (float x = x0; x < x1; x += 12f)
                {
                    float xe = Mathf.Min(x + 12f, x1);
                    float y0 = RailY(x), y1 = RailY(xe);
                    // ballast shoulder (one bed per track), sleepers, rails
                    var bc = new Vector3(ctx.origin.x + (x + xe) * 0.5f, (y0 + y1) * 0.5f + 0.1f, ctx.origin.z + tz);
                    g.anchor = bc;
                    g.Box("Ballast", bc, Quaternion.Euler(0f, 0f, Mathf.Atan2(y1 - y0, xe - x) * Mathf.Rad2Deg), new Vector3(xe - x + 0.02f, 0.4f, 3.6f), 1f, new Vector2(x, track));
                    for (float s = x + 0.35f; s < xe; s += 0.7f)
                    {
                        float sy = Mathf.Lerp(y0, y1, (s - x) / (xe - x)) + 0.33f;
                        g.Box("Concrete", new Vector3(ctx.origin.x + s, sy, ctx.origin.z + tz), Quaternion.Euler(0f, Hash(s, tz) * 2f - 1f, 0f), new Vector3(0.26f, 0.14f, 2.5f));
                    }
                    foreach (int rs in new[] { -1, 1 })
                        g.Beam("Rust", new Vector3(ctx.origin.x + x, y0 + 0.47f, ctx.origin.z + tz + rs * 0.72f), new Vector3(ctx.origin.x + xe, y1 + 0.47f, ctx.origin.z + tz + rs * 0.72f), 0.07f, 0.15f);
                }
            }
            // the bridge over the main drain: two plate girders on stone abutments
            float deck = ctx.origin.y + 5.2f;
            foreach (int s in new[] { -1, 1 })
            {
                var gc = new Vector3(ctx.origin.x + BridgeX, deck - 0.45f, ctx.origin.z + RailZ + s * 4.3f);
                g.anchor = gc;
                g.Box("Rust", gc, Quaternion.identity, new Vector3(26f, 1.7f, 0.45f), 1f, default, true);
                for (int k = 0; k < 9; k++) g.Box("SteelDark", gc + new Vector3(-12f + k * 3f, 0f, -s * 0.25f), Quaternion.identity, new Vector3(0.12f, 1.6f, 0.08f));
                var ab = new Vector3(ctx.origin.x + BridgeX + s * 13.2f, 0f, ctx.origin.z + RailZ);
                float abBase = ctx.groundY(ab.x, ab.z) - 2f;
                ab.y = (deck + abBase) * 0.5f - 0.2f;
                g.Box("Stone", ab, Quaternion.identity, new Vector3(2.2f, deck - abBase - 0.4f, 22f), 1f, default, false);
                Col(colliders, "Abutment", ab, Quaternion.identity, new Vector3(2.2f, deck - abBase - 0.4f, 22f));
            }
            var dc = new Vector3(ctx.origin.x + BridgeX, deck - 0.9f, ctx.origin.z + RailZ);
            g.anchor = dc;
            g.Box("SteelDark", dc, Quaternion.identity, new Vector3(25f, 0.3f, 8.2f), 1f, default, true);
            Col(colliders, "Bridge_rail", dc + Vector3.up * 0.9f, Quaternion.identity, new Vector3(25f, 0.4f, 8.2f));
            for (int k = 0; k < 6; k++) g.Box("SteelDark", dc + new Vector3(-11f + k * 4.4f, -0.4f, 0f), Quaternion.identity, new Vector3(0.3f, 0.5f, 8.4f));
            HordeEntry(new Vector2(BridgeX + 6f, RailZ + 10f), 0.2f, new Vector2(BridgeX - 6f, RailZ - 14f), "railway culvert");
            HordeEntry(new Vector2(90f, RailZ + 3f), 5.4f, new Vector2(92f, RailZ - 14f), "embankment top");
            HordeEntry(new Vector2(-150f, RailZ + 3f), 5.4f, new Vector2(-148f, RailZ - 14f), "embankment top");

            // the freight that stopped: tank wagons on the north line, one rolled down into the fen
            for (int i = 0; i < 6; i++)
            {
                float x = 70f + i * 15f;
                Wagon(g, Frame(new Vector3(ctx.origin.x + x, RailY(x) + 0.47f, ctx.origin.z + RailZ + 2.05f), 90f));
            }
            var fallen = new Vector3(ctx.origin.x + 172f, 0f, ctx.origin.z + RailZ - 11f);
            fallen.y = ctx.groundY(fallen.x, fallen.z) - 0.6f;
            Wagon(g, Frame(fallen, 78f, 4f, 96f));
            var tilt = new Vector3(ctx.origin.x + 158f, 0f, ctx.origin.z + RailZ - 4.5f);
            tilt.y = RailY(158f) - 1.2f;
            Wagon(g, Frame(tilt, 86f, 0f, 24f));
            Shadows(g.Emit(root, Mat, true, 0.008f), true);
            Loot(new Vector3(ctx.origin.x + 128f, RailY(128f) + 0.5f, ctx.origin.z + RailZ - 0.4f), "lt_hardware", 0.5f);
            KeepOut(new Vector2(172f, RailZ - 11f), 9f);
        }

        void Wagon(Geo g, Matrix4x4 m)
        {
            LBox(g, "SteelDark", m, new Vector3(0f, 0.95f, 0f), new Vector3(2.5f, 0.35f, 12.6f));
            foreach (int s in new[] { -1, 1 })
            {
                LBox(g, "SteelDark", m, new Vector3(0f, 0.55f, s * 4.4f), new Vector3(2.2f, 0.45f, 2.6f));
                foreach (int a in new[] { -1, 1 }) foreach (int w in new[] { -1, 1 })
                    LTube(g, "Rust", m, new Vector3(w * 0.72f - w * 0.05f, 0.46f, s * 4.4f + a * 0.9f), new Vector3(w * 0.72f + w * 0.08f, 0.46f, s * 4.4f + a * 0.9f), 0.45f, 12);
                LBox(g, "Yellow", m, new Vector3(0f, 0.95f, s * 6.35f), new Vector3(2.6f, 0.3f, 0.1f));
            }
            var pts = new List<Vector3>(); var rr = new List<float>();
            float[] prof = { 0.4f, 1.05f, 1.32f, 1.38f, 1.38f, 1.32f, 1.05f, 0.4f };
            float[] zs = { -5.95f, -5.8f, -5.45f, -4.8f, 4.8f, 5.45f, 5.8f, 5.95f };
            for (int i = 0; i < prof.Length; i++) { pts.Add(m.MultiplyPoint3x4(new Vector3(0f, 2.55f, zs[i]))); rr.Add(prof[i]); }
            g.anchor = pts[0];
            g.Tube("TankDark", pts, rr, 20, 0.5f);
            LTube(g, "Rust", m, new Vector3(0f, 3.9f, 0f), new Vector3(0f, 4.2f, 0f), 0.42f, 12);
            LBox(g, "Rust", m, new Vector3(0f, 4.0f, 0f), new Vector3(0.7f, 0.04f, 11f));
            LBox(g, "SignYellow", m, new Vector3(1.39f, 2.5f, -3f), new Vector3(0.02f, 0.5f, 0.7f));
            LBox(g, "SignRed", m, new Vector3(1.39f, 2.5f, 3f), new Vector3(0.02f, 0.55f, 0.55f), new Vector3(45f, 0f, 0f));
            var cm = m.MultiplyPoint3x4(new Vector3(0f, 2.2f, 0f));
            Col(colliders, "Tank_container", cm, m.rotation, new Vector3(2.8f, 3.4f, 12.6f));
        }

        // ==================================================================== the evacuation that failed
        void BuildEvacuation()
        {
            var g = new Geo("Evacuation", 64f);
            var c = EvacIsland + new Vector2(8f, 2f);
            float gy = GroundOff(c.x, c.y);
            // steel landing mat with a painted H
            var pm = Frame(L(c.x, c.y, gy + 0.04f), 12f);
            for (int ix = -3; ix < 3; ix++)
                for (int iz = -3; iz < 3; iz++)
                    LBox(g, "SteelDark", pm, new Vector3(ix * 3f + 1.5f, 0f, iz * 3f + 1.5f), new Vector3(2.96f, 0.06f, 2.96f), new Vector3(Hash(ix, iz) * 1.2f - 0.6f, 0f, Hash(iz, ix) * 1.2f - 0.6f));
            LBox(g, "SignYellow", pm, new Vector3(-2f, 0.05f, 0f), new Vector3(0.7f, 0.02f, 6f));
            LBox(g, "SignYellow", pm, new Vector3(2f, 0.05f, 0f), new Vector3(0.7f, 0.02f, 6f));
            LBox(g, "SignYellow", pm, new Vector3(0f, 0.05f, 0f), new Vector3(3.3f, 0.02f, 0.7f));
            LCol(pm, "Floor_mat", new Vector3(0f, -0.05f, 0f), new Vector3(18f, 0.2f, 18f));
            // a ring of sandbags, half kicked down
            var r = new System.Random(31);
            for (int i = 0; i < 70; i++)
            {
                float a = i / 70f * Mathf.PI * 2f;
                if (a > 1.2f && a < 1.9f) continue;                  // the way in from the boardwalk
                for (int layer = 0; layer < 3; layer++)
                {
                    if (layer > 0 && r.NextDouble() < 0.3 + layer * 0.15) continue;
                    var p = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 13f;
                    var sc = L(p.x, p.y, GroundOff(p.x, p.y) + 0.13f + layer * 0.24f);
                    g.anchor = sc;
                    g.Box("Canvas", sc, Quaternion.Euler((float)r.NextDouble() * 8f - 4f, -a * Mathf.Rad2Deg + 90f + (float)r.NextDouble() * 10f, (float)r.NextDouble() * 6f - 3f), new Vector3(0.62f, 0.24f, 0.34f));
                }
            }
            // two ridge tents, a field dressing station and a stores tent
            Tent(g, c + new Vector2(-14f, -8f), 20f, true);
            Tent(g, c + new Vector2(-12f, 9f), -10f, false);
            // floodlight mast, dead, with the generator that ran dry
            var fm = Frame(P(c.x + 10f, c.y - 9f), 0f);
            LTube(g, "SteelDark", fm, Vector3.zero, new Vector3(0f, 7f, 0f), 0.1f, 8);
            for (int k = 0; k < 4; k++) LBox(g, "SteelDark", fm, new Vector3(-0.6f + k * 0.4f, 7.1f, 0f), new Vector3(0.35f, 0.3f, 0.2f), new Vector3(25f, 0f, 0f));
            Prop("portable_generator", props, P(c.x + 11.5f, c.y - 8f, 0.02f), 60f, 1f, true, null, "Generator_engine");
            // stores, signs, the radio table
            var crate = Prop("old_military_crate", props, P(c.x - 9f, c.y + 13f, 0.02f), 30f, 1f, true, null, "Crate_military");
            if (crate) BuildKit.Container(ctx.build, crate, "lt_military", "Ammo Crate", 1, 2, null, 0.2f);
            Prop("old_military_crate", props, P(c.x - 8f, c.y + 14.2f, 0.02f), 75f, 1f, true, null, "Crate_military");
            Prop("wooden_crate_01", props, P(c.x - 10.2f, c.y + 12f, 0.02f), 12f, 1f, true, null, "Crate_wood");
            Prop("metal_jerrycan_green", props, P(c.x - 7f, c.y + 12.5f, 0.02f), 40f, 1f, true);
            SignBoard(g, new Vector2(EvacIsland.x - 24f, EvacIsland.y - 7f), 90f, 3.2f, 1.4f, 1.0f, "SignWhite", "EVACUATION POINT", "PWYNT GWACAU", new Color(0.1f, 0.12f, 0.1f), 0.2f);
            // body bags laid out in rows by people who meant to come back for them
            for (int i = 0; i < 10; i++)
            {
                var bp = c + new Vector2(2f + (i % 5) * 1.0f, 11f + (i / 5) * 2.4f);
                BodyBag(g, P(bp.x, bp.y, 0.12f), 90f + (float)r.NextDouble() * 10f - 5f);
            }
            Loot(P(c.x + 1f, c.y - 2f, 0.1f), "lt_military", 0.55f);
            Corpse(P(c.x + 4f, c.y + 3f), 140f, ZombieVariant.Soldier);
            Corpse(P(c.x - 6f, c.y - 4f), 20f, ZombieVariant.Soldier);
            Corpse(P(c.x + 9f, c.y + 6f), 260f);
            // a red flare still burning out by the landing mat
            var flare = P(c.x - 4f, c.y - 6.5f, 0.06f);
            g.anchor = flare;
            g.Cylinder("RedLamp", flare, flare + new Vector3(0.25f, 0.03f, 0.05f), 0.03f, 6);
            PointLight("Evac_Flare", flare + Vector3.up * 0.3f, new Color(1f, 0.15f, 0.08f), 2.2f, 9f);
            Shadows(g.Emit(root, Mat, true), true);
            KeepOut(c, 15f);
            KeepOut(EvacIsland + new Vector2(-14f, -6f), 5f);
        }

        void Tent(Geo g, Vector2 at, float yaw, bool medical)
        {
            float gy = GroundOff(at.x, at.y);
            var m = Frame(L(at.x, at.y, gy), yaw);
            const float W = 4.4f, D = 6f, H = 2.7f;
            // the two pitched sides and the closed back
            foreach (int s in new[] { -1, 1 })
            {
                float ang = Mathf.Atan2(H, W * 0.5f) * Mathf.Rad2Deg;
                float slope = Mathf.Sqrt(W * W * 0.25f + H * H);
                LBox(g, "Canvas", m, new Vector3(s * W * 0.25f, H * 0.5f, 0f), new Vector3(slope, 0.03f, D), new Vector3(0f, 0f, -s * ang), 1f, true);
            }
            var back = m * Matrix4x4.TRS(new Vector3(0f, 0f, -D * 0.5f), Quaternion.Euler(-90f, 0f, 0f), Vector3.one);
            g.anchor = back.MultiplyPoint3x4(Vector3.zero);
            g.Prism("Canvas", new[] { new Vector2(-W * 0.5f, 0f), new Vector2(0f, H), new Vector2(W * 0.5f, 0f) }, -0.02f, 0.02f, back, 1f, true, true);
            LBox(g, "SteelDark", m, new Vector3(0f, H - 0.05f, 0f), new Vector3(0.06f, 0.06f, D + 0.4f));
            // a flap rolled up at the front, camp beds inside
            LTube(g, "Canvas", m, new Vector3(-W * 0.45f, 0.25f, D * 0.5f), new Vector3(0f, H - 0.1f, D * 0.5f), 0.12f, 8);
            foreach (int s in new[] { -1, 1 })
            {
                LBox(g, medical ? "Cloth" : "Canvas", m, new Vector3(s * 1.1f, 0.42f, -0.5f), new Vector3(0.75f, 0.1f, 1.9f));
                LBox(g, "SteelDark", m, new Vector3(s * 1.1f, 0.2f, -0.5f), new Vector3(0.7f, 0.4f, 0.04f));
            }
            LCol(m, "Tent_cloth", new Vector3(-W * 0.45f, 1f, 0f), new Vector3(0.1f, 2f, D));
            LCol(m, "Tent_cloth", new Vector3(W * 0.45f, 1f, 0f), new Vector3(0.1f, 2f, D));
            LCol(m, "Tent_cloth", new Vector3(0f, 1f, -D * 0.5f), new Vector3(W, 2f, 0.1f));
            LCol(m, "Roof", new Vector3(0f, H - 0.2f, 0f), new Vector3(W * 0.5f, 0.1f, D), default, Layers.IgnoreRaycast);
            if (medical)
            {
                LBox(g, "SignRed", m, new Vector3(0f, H * 0.62f, -D * 0.5f - 0.03f), new Vector3(0.24f, 0.8f, 0.01f));
                LBox(g, "SignRed", m, new Vector3(0f, H * 0.62f, -D * 0.5f - 0.03f), new Vector3(0.8f, 0.24f, 0.01f));
            }
            Loot(m.MultiplyPoint3x4(new Vector3(-1.1f, 0.5f, -0.4f)), medical ? "lt_clinic" : "lt_military", 0.7f);
            Loot(m.MultiplyPoint3x4(new Vector3(1.1f, 0.5f, -0.8f)), medical ? "lt_clinic" : "lt_camp", 0.6f);
        }

        void BodyBag(Geo g, Vector3 at, float yaw)
        {
            var m = Frame(at, yaw);
            var pts = new List<Vector3>(); var rr = new List<float>();
            float[] zs = { -0.95f, -0.85f, -0.5f, -0.1f, 0.35f, 0.6f, 0.75f, 0.9f, 0.97f };
            float[] rs = { 0.05f, 0.13f, 0.17f, 0.2f, 0.23f, 0.18f, 0.15f, 0.12f, 0.04f };
            for (int i = 0; i < zs.Length; i++) { pts.Add(m.MultiplyPoint3x4(new Vector3(0f, 0f, zs[i]))); rr.Add(rs[i]); }
            g.anchor = at;
            g.Tube("BodyBag", pts, rr, 8, 1f);
            LBox(g, "Yellow", m, new Vector3(0f, 0.2f, 0.4f), new Vector3(0.12f, 0.02f, 0.08f));
        }

        // ==================================================================== signs, bodies in the water, horde entries
        void BuildSignsAndDressing()
        {
            var g = new Geo("Signs", 64f);
            var ink = new Color(0.08f, 0.08f, 0.08f);
            SignBoard(g, new Vector2(-206f, 35.5f), 90f, 1.8f, 0.9f, Deck + 0.9f, "SignYellow", "DEEP WATER", "DWR DWFN", ink, 0.17f);
            SignBoard(g, new Vector2(-122f, -9.5f), 0f, 1.8f, 0.9f, Deck + 0.9f, "SignYellow", "SOFT MUD", "CADWCH AR Y LLWYBR", ink, 0.15f);
            SignBoard(g, new Vector2(48f, -228f), 180f, 2.0f, 0.9f, 1.0f, "SignYellow", "DANGER", "DEEP LOCK", ink, 0.17f);
            SignBoard(g, new Vector2(-24f, 304f), 180f, 2.0f, 0.9f, 1.0f, "SignRed", "NO ACCESS", "TO RAILWAY", new Color(0.88f, 0.86f, 0.8f), 0.17f);
            SignBoard(g, new Vector2(160f, -21f), 0f, 1.8f, 0.9f, Deck + 0.9f, "SignYellow", "DANGER", "BOARDWALK CLOSED", ink, 0.15f);
            SignBoard(g, new Vector2(98f, 118f), 30f, 1.8f, 0.9f, Deck + 0.9f, "SignWhite", "EVAC", "THIS WAY", new Color(0.55f, 0.08f, 0.06f), 0.17f);
            Shadows(g.Emit(root, Mat, true), false);

            // the drowned: bodies face down among the reeds, and real ones the game drops when you come near
            var bodies = new[] { new Vector2(-100f, 18f), new Vector2(-60f, 3f), new Vector2(-138f, 30f), new Vector2(40f, -80f), new Vector2(150f, 25f), new Vector2(-70f, 238f), new Vector2(118f, 160f), new Vector2(15f, -150f) };
            var bg = new Geo("Drowned", 64f);
            for (int i = 0; i < bodies.Length; i++)
            {
                var b = bodies[i];
                if (GroundOff(b.x, b.y) < FenWater - 0.15f) Drowned(bg, L(b.x, b.y, FenWater - 0.06f), Hash(b.x, b.y) * 360f, i);
                else Corpse(P(b.x, b.y), Hash(b.y, b.x) * 360f);
            }
            Shadows(bg.Emit(root, Mat, false), false);
            foreach (var b in new[] { new Vector2(-150f, 4f), new Vector2(-40f, 4f), new Vector2(60f, 14f), new Vector2(26f, -110f), new Vector2(-38f, 196f), new Vector2(150f, -60f) })
                Corpse(P(b.x, b.y), Hash(b.x, 3f) * 360f, ZombieVariant.Walker);
            // tyres and drums dumped in the water over the years
            var junk = Node(props, "Junk", Vector3.zero).transform;
            foreach (var j in new[] { new Vector2(-180f, 40f), new Vector2(-90f, 70f), new Vector2(180f, 30f), new Vector2(230f, -40f), new Vector2(-30f, -170f), new Vector2(-160f, -200f) })
            {
                if (Blocked(j, 1f)) continue;
                Prop(Hash(j.x, j.y) < 0.5f ? "old_tyre" : "barrel_03", junk, L(j.x, j.y, FenWater - 0.25f), Hash(j.y, j.x) * 360f, 1f, false, new Vector3(Hash(j.x, 1f) * 50f - 25f, Hash(j.y, 2f) * 360f, Hash(j.x, j.y) * 60f - 30f));
            }
            // where the boardwalks cross open water, the dead climb up out of the reeds
            HordeEntry(new Vector2(-150f, -9f), FenWater - 0.3f, new Vector2(-150f, -3.5f), "boardwalk edge", Deck);
            HordeEntry(new Vector2(-60f, -14f), FenWater - 0.3f, new Vector2(-60f, -7.5f), "boardwalk edge", Deck);
            HordeEntry(new Vector2(100f, 2f), FenWater - 0.3f, new Vector2(102f, 5f), "boardwalk edge", Deck);
            HordeEntry(new Vector2(16f, -96f), FenWater - 0.3f, new Vector2(20f, -96f), "boardwalk edge", Deck);
            HordeEntry(new Vector2(-24f, 135f), FenWater - 0.3f, new Vector2(-20f, 135f), "boardwalk edge", Deck);
            HordeEntry(new Vector2(160f, -98f), FenWater - 0.3f, new Vector2(153f, -98f), "boardwalk edge", Deck);
            HordeEntry(new Vector2(-268f, -40f), 0f, new Vector2(-262f, -30f), "car-park hedge");
        }

        /// <summary>A body floating face down: back, head and limbs just breaking the black water.</summary>
        void Drowned(Geo g, Vector3 at, float yaw, int seed)
        {
            var m = Frame(at, yaw, 0f, (Hash(seed, 1f) - 0.5f) * 20f);
            string cloth = seed % 3 == 0 ? "BodyBag" : seed % 3 == 1 ? "Cloth" : "Olive";
            var torso = new List<Vector3> { m.MultiplyPoint3x4(new Vector3(0f, 0f, -0.35f)), m.MultiplyPoint3x4(new Vector3(0f, 0.04f, 0f)), m.MultiplyPoint3x4(new Vector3(0f, 0.02f, 0.3f)) };
            g.anchor = at;
            g.Loft(cloth, torso, new[] { 0.17f, 0.21f, 0.2f }, new[] { 0.1f, 0.13f, 0.1f }, m.MultiplyVector(Vector3.right), 10, 1f);
            g.Tube("Rubber", new[] { m.MultiplyPoint3x4(new Vector3(0f, 0f, 0.38f)), m.MultiplyPoint3x4(new Vector3(0f, -0.02f, 0.55f)) }, new[] { 0.1f, 0.08f }, 8, 1f, true);
            foreach (int s in new[] { -1, 1 })
            {
                g.Tube(cloth, new[] { m.MultiplyPoint3x4(new Vector3(s * 0.2f, 0f, 0.25f)), m.MultiplyPoint3x4(new Vector3(s * 0.45f, -0.04f, 0.45f)), m.MultiplyPoint3x4(new Vector3(s * 0.55f, -0.1f, 0.7f)) }, new[] { 0.06f, 0.05f, 0.04f }, 6, 1f, true);
                g.Tube(seed % 2 == 0 ? "Black" : "SteelDark", new[] { m.MultiplyPoint3x4(new Vector3(s * 0.1f, -0.03f, -0.35f)), m.MultiplyPoint3x4(new Vector3(s * 0.16f, -0.08f, -0.8f)), m.MultiplyPoint3x4(new Vector3(s * 0.18f, -0.12f, -1.1f)) }, new[] { 0.08f, 0.065f, 0.05f }, 6, 1f, true);
            }
        }

        /// <summary>
        /// A climb-in pocket for rushes (research WR4): an off-mesh spot the director can spawn into, joined to the
        /// walkable mesh by a NavMeshLink, so the dead appear climbing out of the canal, over the boardwalk's edge or
        /// down the embankment instead of popping out of nothing.
        /// </summary>
        void HordeEntry(Vector2 pocket, float pocketY, Vector2 landing, string kind, float landingY = float.NaN)
        {
            var go = Node(gameplay, "HordeEntry_" + kind.Replace(' ', '_'), L(pocket.x, pocket.y, pocketY), 0f);
            float ly = float.IsNaN(landingY) ? GroundOff(landing.x, landing.y) : landingY;
            var end = L(landing.x, landing.y, ly);
            go.transform.rotation = Quaternion.LookRotation(new Vector3(end.x - go.transform.position.x, 0f, end.z - go.transform.position.z).normalized + Vector3.forward * 1e-4f);
            var link = go.AddComponent<Unity.AI.Navigation.NavMeshLink>();
            link.startPoint = Vector3.zero;
            link.endPoint = go.transform.InverseTransformPoint(end);
            link.width = 1f;
            link.bidirectional = false;
            link.autoUpdate = false;
            Node(go.transform, "Landing", end, 0f);
        }

        // ==================================================================== small story beats (research WR2)
        /// <summary>
        /// A small point of interest every 150-250 m along the walks: the warden's quad that tried the boardwalk, a body
        /// with its torch still burning, the collapsed bird-ringing net, a fisherman's abandoned camp, a Land Rover
        /// stuck to the axles, a car drowned in a pool, a railway signal, more warnings.
        /// </summary>
        void BuildStoryBeats()
        {
            var g = new Geo("StoryBeats", 64f);
            var ink = new Color(0.08f, 0.08f, 0.08f);

            // the warden's quad bike: tried to ride the east walk, went off the edge and over into the reeds
            {
                var at = new Vector2(152f, -21.5f);
                var m = Frame(L(at.x, at.y, FenWater + 0.25f), 75f, 8f, 105f);
                LBox(g, "Olive", m, new Vector3(0f, 0.55f, 0f), new Vector3(0.9f, 0.35f, 1.6f));
                LBox(g, "Black", m, new Vector3(0f, 0.8f, -0.2f), new Vector3(0.45f, 0.14f, 0.75f));
                LBox(g, "Olive", m, new Vector3(0f, 0.85f, 0.45f), new Vector3(0.5f, 0.25f, 0.4f));
                LBeam(g, "SteelDark", m, new Vector3(-0.4f, 1.05f, 0.55f), new Vector3(0.4f, 1.05f, 0.55f), 0.04f, 0.04f);
                foreach (float z in new[] { -0.75f, 0.85f }) LBox(g, "SteelDark", m, new Vector3(0f, 0.85f, z), new Vector3(1.0f, 0.04f, 0.45f));
                foreach (int s in new[] { -1, 1 }) foreach (float z in new[] { -0.6f, 0.65f })
                    LTube(g, "Rubber", m, new Vector3(s * 0.5f, 0.3f, z), new Vector3(s * 0.75f, 0.3f, z), 0.3f, 14);
                LCol(m, "Quad_engine", new Vector3(0f, 0.55f, 0f), new Vector3(1.3f, 0.9f, 1.9f));
                Loot(L(150f, -17.5f, Deck + 0.1f), "lt_hardware", 0.6f);
                KeepOut(at, 3f);
            }

            // a body on the south walk, face down, its torch still lit along the planks
            {
                var p = new Vector2(27f, -116f);
                Drowned(g, L(p.x, p.y, Deck + 0.13f), 195f, 2);
                var torchAt = L(p.x + 0.7f, p.y - 1.1f, Deck + 0.06f);
                var tm = Frame(torchAt, 160f, 0f, 90f);
                LTube(g, "SteelDark", tm, new Vector3(0f, -0.11f, 0f), new Vector3(0f, 0.11f, 0f), 0.025f, 10);
                LTube(g, "TorchLens", tm, new Vector3(0f, 0.11f, 0f), new Vector3(0f, 0.115f, 0f), 0.034f, 10);
                var lgo = new GameObject("Torch_Spot");
                lgo.transform.SetParent(root, false);
                lgo.transform.position = torchAt + Quaternion.Euler(0f, 160f, 0f) * Vector3.forward * 0.15f;
                lgo.transform.rotation = Quaternion.Euler(4f, 160f, 0f);
                var sl = lgo.AddComponent<Light>();
                sl.type = LightType.Spot; sl.spotAngle = 38f; sl.innerSpotAngle = 14f; sl.range = 14f; sl.intensity = 4f;
                sl.color = new Color(1f, 0.92f, 0.78f); sl.shadows = LightShadows.None;
                Loot(L(p.x - 0.6f, p.y + 0.8f, Deck + 0.08f), "lt_police", 0.5f);
                Corpse(L(p.x + 3f, p.y - 9f, FenWater + 0.05f), 40f);
            }

            // the bird-ringing station: mist net poles down, the net slumped into the reeds
            {
                var p = new Vector2(-31f, 138f);
                var m = Frame(P(p.x, p.y), 20f);
                LTube(g, "Steel", m, new Vector3(-6f, -0.3f, 0f), new Vector3(-6f, 2.8f, 0f), 0.025f, 6);
                LTube(g, "Steel", m, new Vector3(0f, -0.3f, 0f), new Vector3(0.6f, 2.5f, 0.2f), 0.025f, 6);
                LTube(g, "Steel", m, new Vector3(5f, 0.05f, 0.4f), new Vector3(8f, 0.15f, 1.6f), 0.025f, 6);   // fallen
                g.anchor = m.MultiplyPoint3x4(Vector3.zero);
                g.Quad("MistNet", m.MultiplyPoint3x4(new Vector3(-6f, 2.7f, 0f)), m.MultiplyPoint3x4(new Vector3(0.6f, 2.4f, 0.2f)), m.MultiplyPoint3x4(new Vector3(0.4f, 0.3f, 0.6f)), m.MultiplyPoint3x4(new Vector3(-6f, 0.4f, 0.1f)),
                    new Vector2(0f, 2.4f), new Vector2(6.6f, 2.4f), new Vector2(6.6f, 0f), new Vector2(0f, 0f));
                g.Quad("MistNet", m.MultiplyPoint3x4(new Vector3(0.6f, 2.4f, 0.2f)), m.MultiplyPoint3x4(new Vector3(7.8f, 0.3f, 1.5f)), m.MultiplyPoint3x4(new Vector3(6f, 0.05f, 0.2f)), m.MultiplyPoint3x4(new Vector3(0.4f, 0.3f, 0.6f)),
                    new Vector2(0f, 2.4f), new Vector2(7f, 2.4f), new Vector2(7f, 0f), new Vector2(0f, 0f));
                // the ringers' folding table with bird bags, a ring box and a clipboard
                var tm = Frame(P(p.x + 3f, p.y - 4f), -15f);
                LBox(g, "Planks", tm, new Vector3(0f, 0.74f, 0f), new Vector3(1.2f, 0.04f, 0.6f));
                foreach (int sx in new[] { -1, 1 }) LBeam(g, "Steel", tm, new Vector3(sx * 0.5f, 0f, -0.25f), new Vector3(sx * 0.5f, 0.72f, 0.25f), 0.03f, 0.03f);
                for (int i = 0; i < 4; i++) LBox(g, "Cloth", tm, new Vector3(-0.4f + i * 0.25f, 0.82f, 0.05f), new Vector3(0.18f, 0.14f, 0.24f), new Vector3(0f, i * 23f, 8f));
                LBox(g, "SignGreen", tm, new Vector3(0.35f, 0.79f, -0.12f), new Vector3(0.25f, 0.08f, 0.18f));
                LCol(tm, "Table", new Vector3(0f, 0.38f, 0f), new Vector3(1.2f, 0.76f, 0.6f));
                Loot(tm.MultiplyPoint3x4(new Vector3(-0.2f, 0.8f, 0f)), "lt_camp", 0.6f);
                KeepOut(p, 6f);
            }

            // a fisherman's camp on the island by the drain walk: brolly shelter, rods still out, chair, stove
            {
                var p = new Vector2(196f, -118f);
                var m = Frame(P(p.x, p.y), 250f);
                var c = m.MultiplyPoint3x4(Vector3.zero);
                g.anchor = c;
                g.Disc("Canvas", c + Vector3.up * 1.05f, 1.9f, 0.08f, 0f, 0.95f, 16, 1f);
                for (int i = 0; i < 10; i++)
                {
                    float a = (0.15f + i / 10f * 0.7f) * Mathf.PI * 2f;
                    var e = c + new Vector3(Mathf.Cos(a) * 1.85f, 0f, Mathf.Sin(a) * 1.85f);
                    g.Beam("Canvas", e + Vector3.up * 1.05f, e + Vector3.up * 0.02f + (e - c).normalized * 0.15f, 1.2f, 0.02f);
                }
                LTube(g, "SteelDark", m, Vector3.zero, new Vector3(0f, 2.05f, 0f), 0.025f, 6);
                LTube(g, "Cloth", m, new Vector3(-0.8f, 0.15f, -0.4f), new Vector3(0.9f, 0.15f, -0.2f), 0.22f, 10, true);   // sleeping bag
                foreach (int k in new[] { -1, 0, 1 })
                {
                    // rods on their pod, pointing at the water
                    LBeam(g, "Black", m, new Vector3(k * 0.35f, 0.35f, 2.6f), new Vector3(k * 0.6f, 1.6f, 6.2f), 0.025f, 0.025f);
                    LTube(g, "SteelDark", m, new Vector3(k * 0.35f, 0.4f, 2.7f), new Vector3(k * 0.35f, 0.4f, 2.8f), 0.05f, 8);
                }
                LBeam(g, "SteelDark", m, new Vector3(-0.5f, 0.3f, 2.6f), new Vector3(0.5f, 0.3f, 2.6f), 0.03f, 0.03f);
                var ch = new Vector3(1.6f, 0f, 1.6f);
                LBox(g, "Olive", m, ch + new Vector3(0f, 0.42f, 0f), new Vector3(0.55f, 0.06f, 0.5f));
                LBox(g, "Olive", m, ch + new Vector3(0f, 0.75f, -0.26f), new Vector3(0.55f, 0.6f, 0.06f), new Vector3(-12f, 0f, 0f));
                foreach (int sx in new[] { -1, 1 }) LBeam(g, "SteelDark", m, ch + new Vector3(sx * 0.25f, 0f, 0.25f), ch + new Vector3(sx * 0.25f, 0.42f, -0.25f), 0.02f, 0.02f);
                LBox(g, "SignWhite", m, new Vector3(-1.4f, 0.22f, 1.7f), new Vector3(0.6f, 0.42f, 0.38f));      // cool box
                LTube(g, "SteelDark", m, new Vector3(0.4f, 0f, 2.0f), new Vector3(0.4f, 0.12f, 2.0f), 0.12f, 10);
                LTube(g, "Steel", m, new Vector3(0.4f, 0.12f, 2.0f), new Vector3(0.4f, 0.3f, 2.0f), 0.09f, 10);   // kettle on the stove
                var lant = Prop("wooden_lantern_01", props, m.MultiplyPoint3x4(new Vector3(-1.2f, 0.44f, 1.7f)), 30f, 1f, false);
                LCol(m, "Tent_cloth", new Vector3(0f, 0.5f, 0f), new Vector3(3.4f, 1f, 3.4f));
                Loot(m.MultiplyPoint3x4(new Vector3(-1.4f, 0.48f, 1.7f)), "lt_kitchen", 0.7f);
                Loot(m.MultiplyPoint3x4(new Vector3(0.2f, 0.1f, -0.6f)), "lt_camp", 0.7f);
                KeepOut(p, 6f);
            }

            // a Land Rover bogged to the axles at the fen's edge, both doors open: they ran
            {
                var p = new Vector2(-206f, -158f);
                float gy = GroundOff(p.x, p.y);
                var m = Frame(L(p.x, p.y, gy - 0.38f), 62f, -5f, 7f);
                LBox(g, "Olive", m, new Vector3(0f, 0.95f, 0.2f), new Vector3(1.8f, 0.75f, 4.0f));
                LBox(g, "Olive", m, new Vector3(0f, 1.25f, 1.55f), new Vector3(1.75f, 0.12f, 1.3f));            // bonnet
                LBox(g, "Olive", m, new Vector3(0f, 1.75f, -0.6f), new Vector3(1.75f, 0.85f, 2.4f));            // cab and back
                LBox(g, "SignWhite", m, new Vector3(0f, 2.21f, -0.6f), new Vector3(1.78f, 0.06f, 2.42f));        // white roof
                LBox(g, "Glass", m, new Vector3(0f, 1.75f, 0.62f), new Vector3(1.5f, 0.6f, 0.03f), new Vector3(-8f, 0f, 0f));
                foreach (int s in new[] { -1, 1 })
                {
                    LBox(g, "Glass", m, new Vector3(s * 0.885f, 1.8f, -1.2f), new Vector3(0.02f, 0.45f, 1.2f));
                    // the front doors hang open
                    var hinge = new Vector3(s * 0.9f, 1.25f, 0.55f);
                    var dm = m * Matrix4x4.TRS(hinge, Quaternion.Euler(0f, s * 65f, 0f), Vector3.one);
                    LBox(g, "Olive", dm, new Vector3(0f, 0f, -0.48f), new Vector3(0.06f, 1.05f, 0.95f));
                    LBox(g, "Glass", dm, new Vector3(s * 0.035f, 0.35f, -0.48f), new Vector3(0.02f, 0.4f, 0.8f));
                    foreach (float z in new[] { -1.25f, 1.45f }) LTube(g, "Rubber", m, new Vector3(s * 0.72f, 0.4f, z), new Vector3(s * 1.0f, 0.4f, z), 0.4f, 16);
                }
                LTube(g, "Rubber", m, new Vector3(0f, 1.32f, 1.4f), new Vector3(0f, 1.52f, 1.4f), 0.38f, 16, true);   // spare on the bonnet
                LBox(g, "SteelDark", m, new Vector3(0f, 0.7f, 2.25f), new Vector3(1.9f, 0.18f, 0.12f));
                LCol(m, "Truck_container", new Vector3(0f, 1.2f, 0.2f), new Vector3(1.9f, 1.9f, 4.2f));
                Loot(m.MultiplyPoint3x4(new Vector3(0f, 1.0f, -1.6f)), "lt_car", 0.75f);
                Loot(L(p.x + 3f, p.y + 2f, gy + 0.05f), "lt_camp", 0.5f);
                KeepOut(p, 4f);
            }

            // a hatchback drowned in the south pool, roof and glass just above the black water
            {
                var p = new Vector2(-52f, -128f);
                var m = Frame(L(p.x, p.y, FenWater - 0.85f), 130f, 6f, -4f);
                LBox(g, "CarPaint", m, new Vector3(0f, 0.55f, 0f), new Vector3(1.75f, 0.7f, 4.1f));
                LBox(g, "CarPaint", m, new Vector3(0f, 1.2f, -0.3f), new Vector3(1.6f, 0.62f, 2.3f));
                LBox(g, "Glass", m, new Vector3(0f, 1.2f, 0.86f), new Vector3(1.45f, 0.5f, 0.03f), new Vector3(-30f, 0f, 0f));
                foreach (int s in new[] { -1, 1 }) LBox(g, "Glass", m, new Vector3(s * 0.805f, 1.22f, -0.3f), new Vector3(0.02f, 0.4f, 2.0f));
                LCol(m, "Car_container", new Vector3(0f, 0.8f, 0f), new Vector3(1.8f, 1.6f, 4.1f));
                Corpse(L(p.x + 2.5f, p.y - 1f, FenWater - 0.4f), 90f);
                KeepOut(p, 4f);
            }

            // a railway signal and its relay cabinet on the embankment, dark
            {
                var sm = Frame(new Vector3(ctx.origin.x - 180f, RailY(-180f) + 0.2f, ctx.origin.z + RailZ - 4.2f), 90f);
                LTube(g, "SteelDark", sm, Vector3.zero, new Vector3(0f, 5.5f, 0f), 0.1f, 8);
                LBox(g, "Black", sm, new Vector3(0f, 5.2f, 0.12f), new Vector3(0.5f, 1.2f, 0.25f));
                for (int i = 0; i < 3; i++) LTube(g, "Glass", sm, new Vector3(0f, 4.8f + i * 0.35f, 0.25f), new Vector3(0f, 4.8f + i * 0.35f, 0.3f), 0.09f, 10);
                LBox(g, "Steel", sm, new Vector3(0f, 0.75f, 1.6f), new Vector3(1.2f, 1.5f, 0.7f));
                LCol(sm, "Pole_signal", new Vector3(0f, 2.75f, 0f), new Vector3(0.3f, 5.5f, 0.3f));
                LCol(sm, "Cabinet_metal", new Vector3(0f, 0.75f, 1.6f), new Vector3(1.2f, 1.5f, 0.7f));
            }

            // more warnings, where people would have needed them
            SignBoard(g, new Vector2(14f, -82f), 180f, 1.8f, 0.9f, Deck + 0.9f, "SignYellow", "DEEP WATER", "DWR DWFN", ink, 0.17f);
            SignBoard(g, new Vector2(137f, -36f), 165f, 1.8f, 0.9f, Deck + 0.9f, "SignYellow", "SOFT MUD", "MWD MEDDAL", ink, 0.17f);
            SignBoard(g, new Vector2(-205f, -246.5f), 180f, 1.8f, 0.9f, 1.1f, "SignRed", "NO SWIMMING", "DIM NOFIO", new Color(0.88f, 0.86f, 0.8f), 0.15f);
            SignBoard(g, new Vector2(268f, -205f), 270f, 2.0f, 1.0f, 1.1f, "SignYellow", "HIGH PRESSURE", "GAS MAIN", ink, 0.17f);
            SignBoard(g, new Vector2(-150f, 322f), 0f, 2.0f, 0.9f, 1.0f, "SignRed", "DANGER", "LIVE RAILWAY", new Color(0.88f, 0.86f, 0.8f), 0.16f);
            Shadows(g.Emit(root, Mat, true), true);
        }

        void BuildHordeEntries()
        {
            int n = 0;
            foreach (Transform t in gameplay) if (t.name.StartsWith("HordeEntry_")) n++;
            Debug.Log($"[Bog] {n} HordeEntry climb-in pockets");
        }
    }
}
