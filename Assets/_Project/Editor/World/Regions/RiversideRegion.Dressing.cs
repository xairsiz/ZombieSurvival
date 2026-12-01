using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using static ZS.EditorTools.BuildKit;

namespace ZS.EditorTools.World
{
    /// <summary>
    /// Polish pass (2026-11-30, after the lead's review of the high street photo): facade detail on every kit house
    /// and shop (curtained windows in recessed reveals, gutters, downpipes, dishes, posters), telegraph poles and
    /// wires, and dense street dressing: leaf litter and rubbish along the kerbs, puddles, bins, a crashed car behind
    /// police tape, a burnt-out car, furniture barricades, a bus shelter, bollards, bike racks, A-boards, trolleys,
    /// a pram, blood trails into doorways and covered bodies.
    /// </summary>
    public partial class RiversideRegion
    {
        readonly List<(string sign, Transform t)> shops = new List<(string, Transform)>();

        // ------------------------------------------------------------------ facades
        void DetailFacades()
        {
            MakeWindowMaterials();
            var posters = new[]
            {
                Sign("PosterMissing", "MISSING", new Color(0.88f, 0.86f, 0.8f), new Color(0.12f, 0.12f, 0.14f), 0.7f, false, "Gwen Pritchard, 8 - last seen Heol Fawr"),
                Sign("PosterEvac", "EVACUATION", new Color(0.92f, 0.9f, 0.3f), new Color(0.1f, 0.1f, 0.1f), 0.7f, true, "Capel Seion - buses 4pm - bring ID"),
                Sign("PosterWater", "BOIL WATER", new Color(0.85f, 0.88f, 0.92f), new Color(0.1f, 0.2f, 0.5f), 0.7f, true, "Berwi dwr - Dwr Cymru notice"),
                Sign("PosterChoir", "Noson Lawen", new Color(0.35f, 0.12f, 0.12f), new Color(0.92f, 0.85f, 0.6f), 0.7f, true, "Cor Meibion y Cwm - Capel Seion, Sadwrn 7pm"),
                Sign("PosterRugby", "RFC v CWMGARW", new Color(0.12f, 0.14f, 0.2f), new Color(0.95f, 0.95f, 0.9f), 0.7f, true, "Saturday 2.30 - Clwb Rygbi"),
            };
            int panes = 0, houses = 0;
            foreach (var kv in kitStyle)
            {
                var b = kv.Key; var st = kv.Value;
                if (!b) continue;
                bool terrace = b.name.StartsWith("Terrace"), shop = b.name.StartsWith("Shop_");
                var fur = b.Find("Furniture");
                var glass = new List<MeshRenderer>();
                foreach (var mr in b.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (fur && mr.transform.IsChildOf(fur)) continue;
                    if (mr.name != "Glass" || !mr.sharedMaterial || mr.sharedMaterial.shader.name != "ZS/Toon") continue;
                    glass.Add(mr);
                }
                foreach (var mr in glass)
                {
                    var mf = mr.GetComponent<MeshFilter>();
                    var size = mf.sharedMesh.bounds.size;
                    if (size.x < 0.3f || size.y < 0.3f) continue;
                    float hw = size.x * 0.5f, hh = size.y * 0.5f, z = size.z * 0.5f + 0.002f;
                    var pane = new MB();
                    pane.QuadUV(new Vector3(hw, -hh, z), new Vector3(hw, hh, z), new Vector3(-hw, hh, z), new Vector3(-hw, -hh, z),
                        new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0), Vector3.forward);
                    mf.sharedMesh = pane.Build("WindowPane");
                    mr.sharedMaterial = PickWindow();
                    mr.gameObject.name = "WindowPane";
                    // the reveal: jambs standing 14 cm proud of the glass, so the pane sits back in the wall
                    var p = mr.transform.parent; var lp = mr.transform.localPosition;
                    foreach (float s in new[] { -1f, 1f })
                        Part(p, "Jamb", Box(new Vector3(0.11f, size.y + 0.14f, 0.18f)), st.trim, lp + new Vector3(s * (hw + 0.055f), 0f, 0.07f));
                    for (int i = p.childCount - 1; i >= 0; i--)
                    {
                        var c = p.GetChild(i);
                        if (c.name == "Mullion" && Mathf.Abs(c.localPosition.x - lp.x) < 0.05f && Mathf.Abs(c.localPosition.y - lp.y) < 0.05f) Object.DestroyImmediate(c.gameObject);
                    }
                    panes++;
                }
                if (!terrace && !shop) continue;
                houses++;
                float w = terrace ? UrbanKit.TerraceWidth : UrbanKit.ShopWidth, d = terrace ? UrbanKit.TerraceDepth : UrbanKit.ShopDepth;
                float eave = terrace ? UrbanKit.FloorH * 2f - 0.02f : UrbanKit.FloorH * 2f + 0.43f;
                // rework 2: houses from the building kit (a "KitV2" marker) hang their own gutters, pipes and dishes
                bool kit = b.Find("KitV2") || b.Find("LOD0");      // the empty marker does not survive the prefab merge
                if (!kit)
                {
                    foreach (float side in new[] { 1f, -1f })
                        Part(b, "Gutter", Box(new Vector3(w + 0.04f, 0.11f, 0.13f)), mats["ironDark"], new Vector3(0f, eave, side * (d * 0.5f + 0.27f)), default, false);
                    var pipe = new MB();
                    pipe.Tube(new Vector3(w * 0.5f - 0.14f, 0.1f, d * 0.5f + 0.09f), 0.045f, 0.045f, eave - 0.15f, 8, false);
                    pipe.Box(new Vector3(w * 0.5f - 0.14f, eave - 0.06f, d * 0.5f + 0.18f), new Vector3(0.09f, 0.09f, 0.2f));
                    Emit(b, "Downpipe", pipe, mats["ironDark"], Vector3.zero, false);
                }
                if (terrace && C.rng.Next(100) < 24 && !kit)
                {
                    var dn = BuildKit.Node(b, "SatDish", new Vector3(-w * 0.5f + 0.75f, eave - 0.85f, d * 0.5f + 0.05f), C.R(-35f, 35f)).transform;
                    Part(dn, "Arm", Box(new Vector3(0.04f, 0.04f, 0.5f)), mats["galvanised"], new Vector3(0f, 0f, 0.25f), default, false);
                    Part(dn, "Dish", MeshFactory.Sphere, mats["whitePaint"], new Vector3(0f, 0.04f, 0.5f), new Vector3(-22f, 0f, 0f), false).transform.localScale = new Vector3(0.62f, 0.56f, 0.1f);
                }
                // posters and notices pasted on the strip of wall between door and window
                if (terrace && C.rng.Next(100) < 30)
                {
                    var f = b.Find("Facade");
                    if (f) SignBoard(f, new Vector3(-0.5f + C.R(-0.1f, 0.1f), C.R(1.35f, 1.7f), 0.035f), 0.42f, 0.6f, posters[C.rng.Next(posters.Length)], mats["paperWhite"], 0.005f)
                        .transform.localRotation = Quaternion.Euler(0f, 0f, C.R(-4f, 4f));
                }
            }
            Debug.Log($"[Riverside] facades: {panes} windows given panes and reveals, {houses} houses and shops given gutters and downpipes");
        }

        // ------------------------------------------------------------------ the street
        void BuildStreetDressing()
        {
            var sd = BuildKit.Node(life, "StreetDressing", Vector3.zero).transform;
            LeavesAndLitter(sd);
            Puddles(sd);
            TelegraphPoles(sd);
            float east = 3.7f + 0.15f + 1.9f, kerbE = 3.7f + 0.45f;
            // the crashed car: mounted the east pavement into a lamp post, police tape round it, glass on the road
            var crash = Car("wreck", G(kerbE + 0.9f, -138f, 0.2f), 152f);
            if (crash) crash.transform.rotation = Quaternion.Euler(0f, 152f, 0f) * Quaternion.Euler(-3f, 0f, 5f);
            var tapePts = new[] { new Vector2(1.5f, -144f), new Vector2(1.2f, -131f), new Vector2(6.2f, -130f), new Vector2(6.4f, -145f) };
            PoliceTape(sd, tapePts, true);
            for (int i = 0; i < 30; i++)
                Part(sd, "GlassBit", Box(new Vector3(C.R(0.03f, 0.09f), 0.005f, C.R(0.03f, 0.08f))), mats["glass"], G(C.R(1f, 4f), C.R(-141f, -134f), 0.062f), new Vector3(0, C.R(0, 180), 0), false);
            // the burnt-out car in the road with its scorch
            Car("burnt", G(-1.2f, -78f, 0.06f), 205f);
            Scorch(sd, new Vector2(-1.2f, -78f), 3.2f);
            // abandoned along the high street: askew, nose to kerb, one across the centre line
            foreach (var (x, z, yaw, kind) in new[] { (1.8f, 10f, 340f, "wreck"), (2.4f, -160f, 8f, "worn"), (-1.6f, -206f, 200f, "wreck"), (2.1f, -92f, 25f, "worn"), (-2.3f, -28f, 160f, "wreck"), (0.2f, 44f, 120f, "burnt"), (-2.4f, -118f, 175f, "worn") })
                Car(kind, G(x, z, 0.06f), yaw);
            // the pavements: clutter every few metres (bags, bins, boxes, a chair, a suitcase, a crate)
            foreach (float side in new[] { -1f, 1f })
                for (float z = HighStreetZ0 + 3f; z < HighStreetZ1 - 3f; z += 4.2f)
                {
                    if (C.rng.Next(100) > 72) continue;
                    var p = new Vector2(side * (3.85f + C.R(0.35f, 1.5f)), z + C.R(-1.2f, 1.2f));
                    if (InDoorLane(p, 0.7f) || InBuilding(p, 0.05f)) continue;
                    var y = G(p.x, p.y, 0.185f);
                    float yaw = C.R(0f, 360f);
                    switch (C.Ri(0, 9))
                    {
                        case 0: case 1:
                            for (int k = C.Ri(2, 5); k > 0; k--) Model("trashbag", sd, y + new Vector3(C.R(-0.5f, 0.5f), 0f, C.R(-0.6f, 0.6f)), C.R(0, 360), C.R(0.45f, 0.62f));
                            break;
                        case 2: WheelieBin(sd, y, yaw, true); for (int k = 0; k < 3; k++) Model("trashbag", sd, y + new Vector3(C.R(-0.8f, 0.8f), 0f, C.R(-0.8f, 0.8f)), C.R(0, 360), 0.5f); break;
                        case 3: WheelieBin(sd, y, side > 0 ? -90f : 90f, false); break;
                        case 4:
                            for (int k = 0; k < C.Ri(2, 5); k++)
                            {
                                float s = C.R(0.35f, 0.6f);
                                Solid(sd, "Cardboard", y + new Vector3(C.R(-0.4f, 0.4f), s * 0.5f + (k > 2 ? 0.45f : 0f), C.R(-0.4f, 0.4f)) - Vector3.zero, Vector3.one * s, new Color(0.6f, 0.48f, 0.34f), 0.02f, new Vector3(0f, C.R(0, 90), 0f));
                            }
                            break;
                        case 5: Suitcase(sd, y, yaw, C.Chance(0.5f)); break;
                        case 6: Model("painted_wooden_chair_01", sd, y, yaw, 0.9f, 1f, new Vector3(C.Chance(0.5f) ? 85f : 0f, 0f, 0f)); break;
                        case 7: { var cr = Model("wooden_crate_01", sd, y, yaw, 0.45f); Collide(cr); break; }
                        default: Model("old_tyre", sd, y, yaw); break;
                    }
                }
            // furniture barricades across the side streets
            FurnitureBarricade(sd, new Vector2(-14.5f, -120f), 90f, 9f);
            FurnitureBarricade(sd, new Vector2(-14.5f, 40f), 90f, 8.5f);
            // a bus shelter, bollards, bike racks, the phone box is already on the corner
            BusShelter(sd, new Vector2(east - 0.9f, -100f), -90f);
            foreach (var (x, z) in new[] { (-6.3f, -32f), (-6.3f, -29f), (-6.3f, -26f), (6.3f, -44f), (6.3f, -41f), (6.3f, 27f), (6.3f, 30f), (-6.3f, 34.5f), (-6.3f, 45.5f), (6.3f, 55.5f), (6.3f, 64.5f) })
                Bollard(sd, G(x + Mathf.Sign(x) * 0.0f, z, 0.185f));
            // outside the shops: A-boards, bike racks by the post office, trolleys by the corner shop
            string[] boards = { "OPEN|Agored", "SALE|Sêl", "Fresh bread|Bara ffres", "Lottery|Loteri", "Chips & peas|Sglodion", "Pies|Pasteiod" };
            int bi = 0;
            foreach (var (sign, t) in shops)
            {
                var p = t.TransformPoint(new Vector3(UrbanKit.ShopWidth * 0.5f - 1.3f, 0f, UrbanKit.ShopDepth * 0.5f + 1.1f));
                var lines = boards[bi++ % boards.Length].Split('|');
                ABoard(sd, p + Vector3.up * 0.185f, t.eulerAngles.y + C.R(-20f, 20f), lines[0], lines[1], bi);
                if (sign.Contains("Post"))
                    for (int k = 0; k < 3; k++) BikeRack(sd, t.TransformPoint(new Vector3(UrbanKit.ShopWidth * 0.5f + 0.9f + k * 1.0f, 0.185f, UrbanKit.ShopDepth * 0.5f + 1.4f)), t.eulerAngles.y + 90f);
                if (sign.Contains("Valley"))
                    for (int k = 0; k < 3; k++) Trolley(sd, t.TransformPoint(new Vector3(-1.2f + k * 0.9f, 0.185f, UrbanKit.ShopDepth * 0.5f + 1.6f + k * 0.3f)), t.eulerAngles.y + C.R(-30f, 30f), k == 2);
            }
            Trolley(sd, G(1.0f, -112f, 0.06f), 70f, true);
            Pram(sd, G(-5.2f, -60f, 0.185f), 30f, false);
            Pram(sd, G(RoadX("Heol Fawr", 140f) - 4.6f, 140f, 0.185f), 110f, true);
            // wheelie bins, upright and knocked over, with bags spilled round them
            for (int i = 0; i < 46; i++)
            {
                var r = roads[C.Ri(0, roads.Count)];
                if (r.pave <= 0f) continue;
                int seg = C.Ri(0, r.pts.Count - 1);
                var a = r.pts[seg]; var bpt = r.pts[seg + 1];
                var p0 = Vector2.Lerp(a, bpt, C.R(0.05f, 0.95f));
                var dir = (bpt - a).normalized; var nrm = new Vector2(dir.y, -dir.x) * (C.Chance(0.5f) ? 1f : -1f);
                var p = p0 + nrm * (r.width * 0.5f + 0.15f + r.pave - 0.45f);
                if (InDoorLane(p, 0.8f) || InBuilding(p, 0.05f)) continue;
                bool tipped = C.Chance(0.35f);
                float yaw = Mathf.Atan2(-nrm.x, -nrm.y) * Mathf.Rad2Deg + C.R(-15f, 15f);
                WheelieBin(sd, G(p.x, p.y, 0.185f), yaw, tipped);
                int bags = C.Ri(tipped ? 2 : 0, tipped ? 5 : 3);
                for (int k = 0; k < bags; k++) Model("trashbag", sd, G(p.x + C.R(-1.2f, 1.2f), p.y + C.R(-1.2f, 1.2f), 0.185f), C.R(0, 360), C.R(0.45f, 0.62f));
            }
            // blood trails from the street into open front doors, and bodies under sheets on the pavement
            int trails = 0;
            foreach (var (a, b) in doorLanes)
            {
                if (trails >= 6 || C.rng.Next(100) > 12) continue;
                var into = a + (a - b).normalized * 2.2f;
                BloodTrail(sd, b, into, 8);
                trails++;
            }
            foreach (var (x, z, yaw) in new[] { (-5f, -160f, 0f), (5.2f, -52f, 180f), (-5.3f, 10f, 10f), (4.9f, -196f, 170f), (-64.2f, -60f, 0f) })
                SheetBody(sd, G(x, z, 0.19f), yaw, C.Chance(0.6f));
        }

        void LeavesAndLitter(Transform parent)
        {
            var leaves = new MB(); var paper = new MB(); var cans = new MB();
            foreach (var r in roads)
            {
                if (!r.kerbs) continue;
                float hw = r.width * 0.5f;
                for (int i = 0; i + 1 < r.pts.Count; i++)
                {
                    var a = r.pts[i]; var b = r.pts[i + 1];
                    float len = (b - a).magnitude; var dir = (b - a) / len; var nrm = new Vector2(dir.y, -dir.x);
                    for (float s = 0f; s < len - 1f; s += 1.9f)
                    {
                        foreach (float side in new[] { -1f, 1f })
                        {
                            if (C.rng.Next(100) > 62) continue;
                            float l = C.R(1.0f, 2.8f), wid = C.R(0.25f, 0.7f);
                            var p0 = a + dir * s; var p1 = a + dir * Mathf.Min(s + l, len);
                            var probe = (p0 + p1) * 0.5f + nrm * side * hw;
                            bool junction = false;
                            foreach (var o in roads) if (o != r && PolyDist(probe, o.pts) < o.width * 0.5f + 0.5f) { junction = true; break; }
                            if (junction) continue;
                            float y0 = GroundAt(p0.x, p0.y) + r.lift + 0.012f, y1 = GroundAt(p1.x, p1.y) + r.lift + 0.012f;
                            var o0 = p0 + nrm * side * (hw - 0.02f); var o1 = p1 + nrm * side * (hw - 0.02f);
                            var i0 = p0 + nrm * side * (hw - wid * C.R(0.6f, 1f)); var i1 = p1 + nrm * side * (hw - wid);
                            leaves.Quad(new Vector3(o0.x, y0, o0.y), new Vector3(o1.x, y1, o1.y), new Vector3(i1.x, y1, i1.y), new Vector3(i0.x, y0, i0.y), Vector3.up);
                            // a crisp packet, a sheet of newspaper, a can
                            if (C.rng.Next(100) < 35)
                            {
                                var q = Vector2.Lerp(i0, o1, C.R(0f, 1f));
                                float y = GroundAt(q.x, q.y) + r.lift + 0.016f;
                                AddRotBox(paper, new Vector3(q.x, y, q.y), new Vector3(C.R(0.12f, 0.4f), 0.004f, C.R(0.1f, 0.3f)), Quaternion.Euler(0f, C.R(0f, 180f), 0f));
                            }
                            if (C.rng.Next(100) < 12)
                            {
                                var q = Vector2.Lerp(i0, o1, C.R(0f, 1f));
                                float y = GroundAt(q.x, q.y) + r.lift + 0.045f;
                                AddRotBox(cans, new Vector3(q.x, y, q.y), new Vector3(0.066f, 0.066f, 0.12f), Quaternion.Euler(0f, C.R(0f, 180f), 0f));
                            }
                        }
                    }
                }
            }
            Emit(parent, "LeafLitter", leaves, mats["leafLitter"], C.origin, false, false);
            Emit(parent, "Litter", paper, mats["paperWhite"], C.origin, false, false);
            Emit(parent, "Cans", cans, mats["canRed"], C.origin, false, false);
        }

        void Puddles(Transform parent)
        {
            var wet = new MB(); var pud = new MB();
            int n = 0;
            for (int i = 0; i < 400 && n < 60; i++)
            {
                var r = roads[C.Ri(0, roads.Count)];
                if (r.surface != "asphalt" && r.surface != "cobbles") continue;
                int seg = C.Ri(0, r.pts.Count - 1);
                var a = r.pts[seg]; var b = r.pts[seg + 1];
                var dir = (b - a).normalized; var nrm = new Vector2(dir.y, -dir.x);
                // puddles gather along the kerbs and in the wheel ruts
                float off = C.Chance(0.6f) ? (r.width * 0.5f - C.R(0.4f, 1.0f)) * (C.Chance(0.5f) ? 1f : -1f) : C.R(-1.5f, 1.5f);
                var c = Vector2.Lerp(a, b, C.R(0f, 1f)) + nrm * off;
                float y = GroundAt(c.x, c.y) + r.lift;
                float rad = C.R(0.5f, 1.8f), stretch = C.R(1.2f, 2.4f);
                // 12 and 18 mm over the road (4 and 7 mm sat within the road mesh's own height error and fought it:
                // map audit, ninth playtest item 17)
                Blob(wet, c, dir, rad * 1.35f, stretch, y + 0.012f, i * 3);
                Blob(pud, c, dir, rad, stretch, y + 0.018f, i * 3 + 1);
                n++;
            }
            Emit(parent, "WetPatches", wet, mats["wetPatch"], C.origin, false, false);
            Emit(parent, "Puddles", pud, mats["puddle"], C.origin, false, false);
        }

        void Blob(MB mb, Vector2 c, Vector2 along, float r, float stretch, float y, int seed)
        {
            const int seg = 12;
            var across = new Vector2(along.y, -along.x);
            var ctr = new Vector3(c.x, y, c.y);
            for (int i = 0; i < seg; i++)
            {
                float a0 = i / (float)seg * Mathf.PI * 2f, a1 = (i + 1) / (float)seg * Mathf.PI * 2f;
                float k0 = 0.75f + 0.5f * Mathf.PerlinNoise(seed * 1.7f, i * 0.9f), k1 = 0.75f + 0.5f * Mathf.PerlinNoise(seed * 1.7f, ((i + 1) % seg) * 0.9f);
                var d0 = (along * Mathf.Cos(a0) * stretch + across * Mathf.Sin(a0)) * r * k0;
                var d1 = (along * Mathf.Cos(a1) * stretch + across * Mathf.Sin(a1)) * r * k1;
                mb.Tri(ctr, ctr + new Vector3(d0.x, 0f, d0.y), ctr + new Vector3(d1.x, 0f, d1.y), Vector3.up);
            }
        }

        void Scorch(Transform parent, Vector2 c, float r)
        {
            var mb = new MB();
            Blob(mb, c, Vector2.up, r, 1.4f, GroundAt(c.x, c.y) + 0.067f, 991);
            Emit(parent, "Scorch", mb, mats["scorch"], C.origin, false, false);
        }

        void PoliceTape(Transform parent, Vector2[] pts, bool closed)
        {
            var tapeMat = Sign("PoliceTape", "POLICE LINE - DO NOT CROSS", new Color(0.9f, 0.9f, 0.88f), new Color(0.1f, 0.2f, 0.6f), 6f, false);
            var mb = new MB();
            int n = closed ? pts.Length : pts.Length - 1;
            for (int i = 0; i < pts.Length; i++) Bollard(parent, G(pts[i].x, pts[i].y, 0.06f));
            for (int i = 0; i < n; i++)
            {
                var a = pts[i]; var b = pts[(i + 1) % pts.Length];
                float ya = GroundAt(a.x, a.y) + 0.95f, yb = GroundAt(b.x, b.y) + 0.95f;
                float len = (b - a).magnitude;
                var pa = new Vector3(a.x, ya, a.y); var pb = new Vector3(b.x, yb, b.y); var mid = (pa + pb) * 0.5f + Vector3.down * 0.12f;
                // two halves sagging to the middle, both sides textured
                foreach (var (p0, p1, u0, u1) in new[] { (pa, mid, 0f, len * 0.5f / 1.6f), (mid, pb, len * 0.5f / 1.6f, len / 1.6f) })
                {
                    var nrm = Vector3.Cross(p1 - p0, Vector3.up).normalized;
                    mb.QuadUV(p0 - Vector3.up * 0.04f, p0 + Vector3.up * 0.04f, p1 + Vector3.up * 0.04f, p1 - Vector3.up * 0.04f, new Vector2(u0, 0), new Vector2(u0, 1), new Vector2(u1, 1), new Vector2(u1, 0), nrm);
                    mb.QuadUV(p0 - Vector3.up * 0.04f, p0 + Vector3.up * 0.04f, p1 + Vector3.up * 0.04f, p1 - Vector3.up * 0.04f, new Vector2(u0, 0), new Vector2(u0, 1), new Vector2(u1, 1), new Vector2(u1, 0), -nrm);
                }
            }
            Emit(parent, "PoliceTape", mb, tapeMat, C.origin, false, false);
        }

        void Bollard(Transform parent, Vector3 pos)
        {
            // rework 2 (MAP008): the street kit's cast-iron bollard (no random draw, so nothing after it moves)
            var kit = StreetKit.Has("BollardCannon") ? StreetKit.Place(parent, "BollardCannon", Vector3.zero, 0f, "Bollard") : null;
            if (kit) { kit.transform.position = pos; return; }
            var mb = new MB();
            mb.Tube(Vector3.zero, 0.11f, 0.09f, 0.85f, 10, false);
            mb.Tube(new Vector3(0f, 0.85f, 0f), 0.11f, 0.05f, 0.12f, 10, true);
            var go = Emit(parent, "Bollard", mb, mats["ironDark"], pos, false);
            var cc = go.AddComponent<CapsuleCollider>(); cc.radius = 0.12f; cc.height = 1f; cc.center = new Vector3(0f, 0.5f, 0f);
        }

        void WheelieBin(Transform parent, Vector3 pos, float yaw, bool tipped)
        {
            // rework 2 (MAP008): the street kit's wheelie bin in the same three colours; the colour draw is kept, so
            // the random stream after it is unchanged
            int colour = C.rng.Next(3);
            var kitName = new[] { "WheelieBin_Green", "WheelieBin", "WheelieBin_Blue" }[colour];
            var kit = StreetKit.Has(kitName) ? StreetKit.Place(parent, kitName, Vector3.zero, 0f, "WheelieBin", tipped ? "none" : null) : null;
            if (kit)
            {
                kit.transform.position = pos + (tipped ? Vector3.up * 0.32f : Vector3.zero);
                kit.transform.rotation = Quaternion.Euler(0f, yaw, 0f) * (tipped ? Quaternion.Euler(-88f, 0f, 0f) : Quaternion.identity);
                return;
            }
            var n = BuildKit.Node(parent, "WheelieBin", Vector3.zero).transform;
            n.position = pos; n.rotation = Quaternion.Euler(0f, yaw, 0f) * (tipped ? Quaternion.Euler(-88f, 0f, 0f) : Quaternion.identity);
            if (tipped) n.position += Vector3.up * 0.32f;
            var col = new[] { "binGreen", "binBlack", "binBlue" }[colour];
            var body = new MB();
            body.Box(new Vector3(0f, 0.52f, 0f), new Vector3(0.58f, 0.96f, 0.7f));
            Emit(n, "BinBody", body, mats[col], Vector3.zero, false);
            Part(n, "Lid", Box(new Vector3(0.62f, 0.05f, 0.76f)), mats[col], new Vector3(0f, 1.02f, 0.02f), tipped ? new Vector3(-50f, 0f, 0f) : default, false);
            foreach (float s in new[] { -0.24f, 0.24f }) Part(n, "Wheel", MeshFactory.Sphere, mats["rubber"], new Vector3(s, 0.1f, -0.33f), default, false).transform.localScale = new Vector3(0.06f, 0.2f, 0.2f);
            var bc = n.gameObject.AddComponent<BoxCollider>(); bc.center = new Vector3(0f, 0.52f, 0f); bc.size = new Vector3(0.58f, 1.0f, 0.72f);
        }

        void FurnitureBarricade(Transform parent, Vector2 c, float yaw, float len)
        {
            var n = BuildKit.Node(parent, "Barricade", Vector3.zero).transform;
            n.position = W(c.x, c.y, 0.06f); n.rotation = Quaternion.Euler(0f, yaw, 0f);
            float x = -len * 0.5f;
            int k = 0;
            while (x < len * 0.5f - 0.8f)
            {
                switch (k++ % 5)
                {
                    case 0: Couch(n, new Vector3(x + 1.0f, 0f, C.R(-0.2f, 0.2f)), C.R(-15f, 15f), UrbanKit.Renders[C.rng.Next(UrbanKit.Renders.Length)] * 0.7f); x += 2.1f; break;
                    case 1:
                    {
                        var wr = Solid(n, "Wardrobe", new Vector3(x + 0.6f, 0.3f, 0f), new Vector3(1.2f, 0.6f, 1.9f), DarkWood, 0.02f, new Vector3(0f, C.R(-10f, 10f), 0f));
                        Container(B, wr, "lt_house", "Wardrobe", 0, 2, null, 0.4f);
                        x += 1.3f; break;
                    }
                    case 2: Table(n, new Vector3(x + 0.6f, 0.82f, 0f), C.R(0f, 30f), new Vector3(1.2f, 0.75f, 0.8f), Wood).transform.localRotation = Quaternion.Euler(180f, C.R(0f, 30f), 0f); x += 1.3f; break;
                    case 3: Deco(n, "Mattress", new Vector3(x + 0.5f, 0.9f, -0.3f), new Vector3(1.4f, 0.2f, 1.95f), new Color(0.72f, 0.7f, 0.62f), 0.06f, new Vector3(0f, 90f, 72f)); x += 0.9f; break;
                    default:
                        for (int p = 0; p < 4; p++) Deco(n, "Board", new Vector3(x + 0.5f, 0.3f + p * 0.32f, 0.35f), new Vector3(1.8f, 0.16f, 0.03f), UrbanKit.Boards * C.R(0.85f, 1.1f), 0.01f, new Vector3(0f, 0f, C.R(-12f, 12f)));
                        x += 1.0f; break;
                }
            }
            var bc = n.gameObject.AddComponent<BoxCollider>(); bc.center = new Vector3(0f, 0.8f, 0f); bc.size = new Vector3(len, 1.6f, 1.6f);
        }

        void BusShelter(Transform parent, Vector2 c, float yaw)
        {
            var n = BuildKit.Node(parent, "BusShelter", Vector3.zero).transform;
            n.position = G(c.x, c.y, 0.185f); n.rotation = Quaternion.Euler(0f, yaw, 0f);
            // rework 2 (MAP008): the street kit's glass shelter (its back is on -Z, open to +Z, as this one was)
            if (StreetKit.Has("BusShelter") && StreetKit.Place(n, "BusShelter", Vector3.zero, 0f, "Kit_BusShelter"))
            {
                for (int i = 0; i < 18; i++) Part(n, "GlassBit", Box(new Vector3(C.R(0.03f, 0.1f), 0.005f, C.R(0.03f, 0.08f))), mats["glass"], new Vector3(1.6f + C.R(-0.5f, 0.6f), 0.004f, C.R(-0.6f, 0.6f)), new Vector3(0, C.R(0, 180), 0), false);
                var tt2 = Sign("Timetable", "BWS / BUS 21A", new Color(0.9f, 0.9f, 0.86f), new Color(0.1f, 0.12f, 0.2f), 0.8f, true, "Treforys - Abertawe - every 30 min");
                SignBoard(n, new Vector3(0.9f, 1.5f, -0.64f), 0.5f, 0.62f, tt2, mats["galvanised"], 0.01f);
                var poster2 = Sign("PosterEvac", "EVACUATION", new Color(0.92f, 0.9f, 0.3f), new Color(0.1f, 0.1f, 0.1f), 0.7f, true, "Capel Seion - buses 4pm - bring ID");
                SignBoard(n, new Vector3(-0.6f, 1.4f, -0.64f), 0.42f, 0.6f, poster2, mats["paperWhite"], 0.005f);
                return;
            }
            var frame = new MB();
            foreach (float x in new[] { -1.6f, 1.6f }) foreach (float z in new[] { -0.65f, 0.65f }) frame.Box(new Vector3(x, 1.2f, z), new Vector3(0.07f, 2.4f, 0.07f));
            frame.Box(new Vector3(0f, 2.42f, 0f), new Vector3(3.4f, 0.08f, 1.5f));
            frame.Box(new Vector3(0f, 0.48f, -0.45f), new Vector3(2.6f, 0.05f, 0.32f));
            Emit(n, "ShelterFrame", frame, mats["galvanised"], Vector3.zero, true);
            var panes = new MB();
            panes.Box(new Vector3(0f, 1.3f, -0.66f), new Vector3(3.15f, 1.9f, 0.02f));
            panes.Box(new Vector3(-1.6f, 1.3f, 0f), new Vector3(0.02f, 1.9f, 1.25f));
            Emit(n, "ShelterGlass", panes, mats["glass"], Vector3.zero, false);
            // one side pane smashed: glass on the pavement
            for (int i = 0; i < 18; i++) Part(n, "GlassBit", Box(new Vector3(C.R(0.03f, 0.1f), 0.005f, C.R(0.03f, 0.08f))), mats["glass"], new Vector3(1.6f + C.R(-0.5f, 0.6f), 0.004f, C.R(-0.6f, 0.6f)), new Vector3(0, C.R(0, 180), 0), false);
            var tt = Sign("Timetable", "BWS / BUS 21A", new Color(0.9f, 0.9f, 0.86f), new Color(0.1f, 0.12f, 0.2f), 0.8f, true, "Treforys - Abertawe - every 30 min");
            SignBoard(n, new Vector3(0.9f, 1.5f, -0.64f), 0.5f, 0.62f, tt, mats["galvanised"], 0.01f);
            var poster = Sign("PosterEvac", "EVACUATION", new Color(0.92f, 0.9f, 0.3f), new Color(0.1f, 0.1f, 0.1f), 0.7f, true, "Capel Seion - buses 4pm - bring ID");
            SignBoard(n, new Vector3(-0.6f, 1.4f, -0.64f), 0.42f, 0.6f, poster, mats["paperWhite"], 0.005f);
        }

        void ABoard(Transform parent, Vector3 pos, float yaw, string line, string welsh, int seed)
        {
            var n = BuildKit.Node(parent, "ABoard", Vector3.zero).transform;
            n.position = pos; n.rotation = Quaternion.Euler(0f, yaw, 0f);
            var m = Sign("ABoard" + seed % 6, line, new Color(0.13f, 0.15f, 0.14f), new Color(0.88f, 0.87f, 0.82f), 0.6f, true, welsh);
            foreach (float s in new[] { -1f, 1f })
            {
                var leaf = BuildKit.Node(n, "Leaf", new Vector3(0f, 0.48f, s * 0.17f), s > 0 ? 0f : 180f).transform;
                leaf.localRotation *= Quaternion.Euler(s > 0 ? -12f : -12f, 0f, 0f);
                SignBoard(leaf, Vector3.zero, 0.58f, 0.9f, m, mats["planks"], 0.03f);
            }
            if (C.Chance(0.3f)) n.rotation = Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(0f, 0f, 84f);
        }

        void BikeRack(Transform parent, Vector3 pos, float yaw)
        {
            var n = BuildKit.Node(parent, "BikeRack", Vector3.zero).transform;
            n.position = pos; n.rotation = Quaternion.Euler(0f, yaw, 0f);
            var mb = new MB();
            foreach (float x in new[] { -0.35f, 0.35f }) mb.Tube(new Vector3(x, 0f, 0f), 0.024f, 0.024f, 0.75f, 8, false);
            mb.Box(new Vector3(0f, 0.76f, 0f), new Vector3(0.75f, 0.048f, 0.048f));
            Emit(n, "Stand", mb, mats["galvanised"], Vector3.zero, false);
        }

        void Trolley(Transform parent, Vector3 pos, float yaw, bool tipped)
        {
            var n = BuildKit.Node(parent, "Trolley", Vector3.zero).transform;
            n.position = pos + (tipped ? Vector3.up * 0.3f : Vector3.zero);
            n.rotation = Quaternion.Euler(0f, yaw, 0f) * (tipped ? Quaternion.Euler(0f, 0f, 88f) : Quaternion.identity);
            var mb = new MB();
            for (int i = 0; i <= 6; i++) { mb.Box(new Vector3(0f, 0.6f + i * 0.06f, -0.45f + i * 0.0f), new Vector3(0.55f, 0.012f, 0.012f)); }
            for (int i = 0; i <= 8; i++) { float z = -0.45f + i * 0.11f; foreach (float s in new[] { -0.27f, 0.27f }) mb.Box(new Vector3(s, 0.78f, z), new Vector3(0.012f, 0.36f, 0.012f)); mb.Box(new Vector3(0f, 0.6f, z), new Vector3(0.55f, 0.012f, 0.012f)); }
            foreach (float s in new[] { -0.27f, 0.27f }) { mb.Box(new Vector3(s, 0.96f, 0f), new Vector3(0.02f, 0.02f, 0.92f)); mb.Box(new Vector3(s, 0.3f, 0.05f), new Vector3(0.02f, 0.6f, 0.02f)); }
            mb.Box(new Vector3(0f, 1.0f, -0.55f), new Vector3(0.55f, 0.03f, 0.03f));
            mb.Box(new Vector3(0f, 0.12f, 0.05f), new Vector3(0.5f, 0.02f, 0.8f));
            Emit(n, "TrolleyFrame", mb, mats["galvanised"], Vector3.zero, false);
            foreach (float x in new[] { -0.23f, 0.23f }) foreach (float z in new[] { -0.3f, 0.42f })
                Part(n, "Wheel", MeshFactory.Sphere, mats["rubber"], new Vector3(x, 0.06f, z), default, false).transform.localScale = new Vector3(0.03f, 0.11f, 0.11f);
        }

        void Pram(Transform parent, Vector3 pos, float yaw, bool tipped)
        {
            var n = BuildKit.Node(parent, "Pram", Vector3.zero).transform;
            n.position = pos + (tipped ? Vector3.up * 0.25f : Vector3.zero);
            n.rotation = Quaternion.Euler(0f, yaw, 0f) * (tipped ? Quaternion.Euler(0f, 0f, 85f) : Quaternion.identity);
            Part(n, "Body", Box(new Vector3(0.45f, 0.32f, 0.8f)), mats["binBlue"], new Vector3(0f, 0.62f, 0f));
            var hood = new MB(); hood.Tube(Vector3.zero, 0.24f, 0.24f, 0.45f, 12, false);
            var hg = Emit(n, "Hood", hood, mats["binBlack"], new Vector3(-0.225f, 0.78f, 0.25f), false);
            hg.transform.localRotation = Quaternion.Euler(0f, 0f, -90f);
            Part(n, "Handle", Box(new Vector3(0.45f, 0.03f, 0.03f)), mats["ironDark"], new Vector3(0f, 1.05f, -0.55f), default, false);
            foreach (float s in new[] { -0.2f, 0.2f }) Part(n, "Bar", Box(new Vector3(0.025f, 0.6f, 0.025f)), mats["ironDark"], new Vector3(s, 0.78f, -0.45f), new Vector3(-28f, 0f, 0f), false);
            foreach (float x in new[] { -0.24f, 0.24f }) foreach (float z in new[] { -0.3f, 0.3f })
                Part(n, "Wheel", MeshFactory.Sphere, mats["rubber"], new Vector3(x, 0.16f, z), default, false).transform.localScale = new Vector3(0.04f, 0.3f, 0.3f);
        }

        /// <summary>Wooden telegraph poles every ~40 m along the terraced streets, two sagging wires between them and a
        /// drop wire to every few houses.</summary>
        void TelegraphPoles(Transform parent)
        {
            var poles = new MB(); var wires = new MB();
            void Wire(Vector3 a, Vector3 b, float sag)
            {
                Vector3 prev = a;
                for (int i = 1; i <= 6; i++)
                {
                    float t = i / 6f;
                    var p = Vector3.Lerp(a, b, t) + Vector3.down * sag * 4f * t * (1f - t);
                    var d = p - prev;
                    AddRotBox(wires, (p + prev) * 0.5f, new Vector3(0.014f, 0.014f, d.magnitude + 0.01f), Quaternion.LookRotation(d));
                    prev = p;
                }
            }
            foreach (var name in new[] { "Teras Alcan", "Teras Gwyn", "Heol y Bryn", "Heol Fawr" })
            {
                var r = roads.Find(o => o.name == name);
                if (r == null) continue;
                var a = r.pts[0]; var b = r.pts[r.pts.Count - 1];
                if (name == "Heol Fawr") b = new Vector2(0f, 30f);
                var dir = (b - a).normalized; var nrm = new Vector2(dir.y, -dir.x);
                float len = (b - a).magnitude;
                Vector3? last = null;
                int k = 0;
                for (float s = 8f; s < len; s += 38f)
                {
                    var p = a + dir * s + nrm * (r.width * 0.5f + 0.35f);
                    if (OnRoad(p, -0.4f, r) || InDoorLane(p, 1.0f)) { p += dir * 3f; }
                    float y = GroundAt(p.x, p.y) + r.lift + 0.13f;
                    poles.Tube(new Vector3(p.x, y, p.y), 0.14f, 0.1f, 8.2f, 8, true);
                    poles.Box(new Vector3(p.x, y + 7.7f, p.y), new Vector3(Mathf.Abs(nrm.x) * 1.2f + 0.1f, 0.1f, Mathf.Abs(nrm.y) * 1.2f + 0.1f));
                    var top = new Vector3(p.x, y + 7.7f, p.y);
                    if (last.HasValue)
                    {
                        foreach (float o in new[] { -0.45f, 0.45f }) Wire(last.Value + new Vector3(nrm.x, 0f, nrm.y) * o, top + new Vector3(nrm.x, 0f, nrm.y) * o, 0.55f);
                    }
                    // drop wires across the street to the houses opposite
                    if (k++ % 2 == 0)
                    {
                        var house = p - nrm * (r.width + r.pave * 2f + 1.4f);
                        Wire(top, new Vector3(house.x, GroundAt(house.x, house.y) + 5.2f, house.y), 0.35f);
                    }
                    last = top;
                }
            }
            Emit(parent, "TelegraphPoles", poles, mats["planks"], C.origin, true);
            Emit(parent, "Wires", wires, mats["ironDark"], C.origin, false, false);
        }

        // ------------------------------------------------------------------ fewer renderers: static wrecks and kit props merge with the cells
        void MergeStaticKit()
        {
            int merged = 0;
            foreach (var holder in new[] { cars, kitProps })
            {
                var list = new List<Transform>();
                foreach (Transform t in holder) list.Add(t);
                foreach (var t in list)
                {
                    if (t.GetComponentInChildren<ZS.Vehicle>(true)) continue;
                    if (PrefabUtility.IsPartOfPrefabInstance(t.gameObject))
                        PrefabUtility.UnpackPrefabInstance(PrefabUtility.GetOutermostPrefabInstanceRoot(t.gameObject), PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                    foreach (var lg in t.GetComponentsInChildren<LODGroup>(true))
                    {
                        var lods = lg.GetLODs();
                        var keep = new HashSet<Renderer>(lods.Length > 0 ? lods[0].renderers : new Renderer[0]);
                        for (int i = 1; i < lods.Length; i++)
                            foreach (var r in lods[i].renderers)
                                if (r && !keep.Contains(r)) Object.DestroyImmediate(r.gameObject);
                        Object.DestroyImmediate(lg);
                    }
                    t.SetParent(life, true);
                    merged++;
                }
            }
            Debug.Log($"[Riverside] {merged} static wrecks and kit props merged into the cells");
        }
    }
}
