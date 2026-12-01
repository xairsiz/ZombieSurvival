using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using static ZS.EditorTools.BuildKit;

namespace ZS.EditorTools.World
{
    /// <summary>
    /// What happened here: Capel Seion was the council's evacuation rest centre, and the buses never came. The queue
    /// for them is still along the road; the congregation barred the doors from the inside. Plus the street dressing,
    /// the northern checkpoint, loot, zombies, named zones, horde entry points, the bell and the local grade.
    /// </summary>
    public partial class RiversideRegion
    {
        // ------------------------------------------------------------------ the rest centre and the bus queue
        void BuildRestCentre()
        {
            var rc = BuildKit.Node(life, "RestCentre", Vector3.zero).transform;
            // the bus stop the evacuation was told to wait at, and the queue that formed along the pavement
            var stopSign = Sign("BusPickup", "CODI BWS - BUS PICK UP", new Color(0.9f, 0.88f, 0.82f), new Color(0.1f, 0.1f, 0.12f), 3f, true, "Evacuation buses 4pm - wait here");
            var sp = BuildKit.Node(rc, "BusSign", Vector3.zero).transform;
            sp.position = G(RoadX("Heol Fawr", 158f) - 5.4f, 158f, 0.19f); sp.rotation = Quaternion.Euler(0, 90, 0);
            Part(sp, "Post", Box(new Vector3(0.1f, 2.6f, 0.1f)), mats["galvanised"], new Vector3(0, 1.3f, 0));
            SignBoard(sp, new Vector3(0, 2.1f, 0.07f), 1.5f, 0.5f, stopSign, mats["galvanised"], 0.02f);
            // the queue stands on the west pavement from the bus sign back towards the chapel gate
            for (int i = 0; i < 40; i++)
            {
                float z = 155f - i * 1.1f + C.R(-0.3f, 0.3f);
                if (z < ChapelZ + 11f) break;
                var p = new Vector2(RoadX("Heol Fawr", z) - 4.9f + C.R(-0.35f, 0.35f), z);
                if (InDoorLane(p)) continue;
                int kind = C.Ri(0, 5);
                var y = G(p.x, p.y, 0.19f);
                if (kind <= 1) Suitcase(rc, y, C.R(0, 360), kind == 0);
                else if (kind == 2) Model("trashbag", rc, y, C.R(0, 360), 0.55f);
                else if (kind == 3) { var b = Model("wooden_crate_01", rc, y, C.R(0, 360), 0.4f); if (b && C.Chance(0.3f)) { Collide(b); Container(B, b, "lt_house", "Abandoned Box", 0, 2, null, 0.4f); } }
                else Suitcase(rc, y + Vector3.up * 0.25f, C.R(0, 360), false);
            }
            // the registration gazebo by the chapel gate: folding tables, clipboards, the lists
            var gz = BuildKit.Node(rc, "Gazebo", Vector3.zero).transform;
            gz.position = W(-19f, ChapelZ - 14f, 0f); gz.rotation = Quaternion.Euler(0, 90, 0);
            foreach (float x in new[] { -1.5f, 1.5f })
                foreach (float z in new[] { -1.5f, 1.5f })
                    Part(gz, "Leg", Box(new Vector3(0.05f, 2.2f, 0.05f)), mats["galvanised"], new Vector3(x, 1.1f, z));
            var canopy = new MB();
            canopy.Tri(new Vector3(-1.6f, 2.2f, -1.6f), new Vector3(1.6f, 2.2f, -1.6f), new Vector3(0, 2.9f, 0), Vector3.back);
            canopy.Tri(new Vector3(-1.6f, 2.2f, 1.6f), new Vector3(1.6f, 2.2f, 1.6f), new Vector3(0, 2.9f, 0), Vector3.forward);
            canopy.Tri(new Vector3(-1.6f, 2.2f, -1.6f), new Vector3(-1.6f, 2.2f, 1.6f), new Vector3(0, 2.9f, 0), Vector3.left);
            canopy.Tri(new Vector3(1.6f, 2.2f, -1.6f), new Vector3(1.6f, 2.2f, 1.6f), new Vector3(0, 2.9f, 0), Vector3.right);
            Emit(gz, "GazeboCanopy", canopy, Pbr("canvasBlue", "rough_linen", 2f, new Color(0.35f, 0.45f, 0.62f), 0.5f, 0.8f), Vector3.zero);
            var tb = Table(gz, new Vector3(0, 0, -0.6f), 0, new Vector3(1.8f, 0.74f, 0.7f), new Color(0.75f, 0.75f, 0.73f));
            LootPoint(B, tb.transform, new Vector3(0.4f, 0.8f, 0), "lt_clinic", 0.7f);
            Deco(tb.transform, "Paper", new Vector3(-0.4f, 0.79f, 0), new Vector3(0.32f, 0.01f, 0.24f), new Color(0.88f, 0.86f, 0.8f), 0.002f, new Vector3(0, 8, 0), 0f);
            Model("plastic_monobloc_chair_01", gz, gz.TransformPoint(new Vector3(0.3f, 0, -1.4f)), 160f, 0.8f, 1f, new Vector3(0, 0, 88));
            var notice = Sign("RestNotice", "CANOLFAN ORFFWYS", new Color(0.92f, 0.92f, 0.88f), new Color(0.12f, 0.2f, 0.5f), 1.6f, true, "Rest centre - register here - buses 4pm");
            var nb = BuildKit.Node(gz, "Notice", new Vector3(0, 1.2f, 1.62f)).transform;
            SignBoard(nb, Vector3.zero, 1.2f, 0.75f, notice, mats["whitePaint"], 0.02f);
            // relief boxes stacked against the chapel wall and the generator that keeps its windows lit
            for (int i = 0; i < 7; i++)
            {
                var bp = G(-17.2f, ChapelZ - 11f + (i % 4) * 0.7f, 0.17f + (i / 4) * 0.5f);
                var box = Solid(rc, "Cardboard", bp - C.origin + C.origin, new Vector3(0.6f, 0.48f, 0.55f), new Color(0.62f, 0.5f, 0.36f), 0.02f, new Vector3(0, C.R(-10, 10), 0));
                box.transform.position = bp + Vector3.up * 0.24f;
                if (i < 3) Container(B, box, "lt_clinic", "Relief Supplies", 1, 2, null, 0.25f);
            }
            var gen = BuildKit.Node(rc, "Generator", Vector3.zero).transform;
            gen.position = W(-40f, ChapelZ - 12f, 0f);
            Block(gen, "GeneratorBody", new Vector3(0, 0.45f, 0), new Vector3(1.4f, 0.9f, 0.8f), Plain("genYellow", new Color(0.72f, 0.55f, 0.12f), 0.4f));
            Part(gen, "Frame", Box(new Vector3(1.5f, 0.06f, 0.9f)), mats["ironDark"], new Vector3(0, 0.95f, 0));
            for (int i = 0; i < 3; i++) Block(gen, "Jerrycan", new Vector3(1.1f + i * 0.35f, 0.25f, 0.2f), new Vector3(0.18f, 0.48f, 0.34f), Plain("canRed", new Color(0.55f, 0.1f, 0.08f), 0.4f));
            Part(gen, "Cable", Box(new Vector3(0.05f, 0.05f, 8f)), mats["rubber"], new Vector3(-0.3f, 0.04f, 4.3f), default, false);
            // the dead: under blankets in a row by the side wall, waiting for a burial that never happened
            for (int i = 0; i < 7; i++)
                SheetBody(rc, G(-46f + i * 1.3f, ChapelZ + 14.2f, 0.02f), 0f, i % 3 == 0);
            // the emergency tents in the chapel field
            for (int i = 0; i < 4; i++)
                ShelterTent(rc, new Vector2(-30f - i * 8.5f, 172f + (i % 2) * 7f), C.R(-12f, 12f) + 90f, i);
            for (int i = 0; i < 5; i++) Props.Body(B, rc, G(C.R(-60f, -26f), C.R(160f, 196f)), C.R(0, 360));
            BloodTrail(rc, new Vector2(-20f, 175f), new Vector2(-12f, 150f), 9);
        }

        void Suitcase(Transform p, Vector3 pos, float yaw, bool upright)
        {
            var c = PaintTints[C.Ri(0, PaintTints.Length)];
            var s = Part(p, "Suitcase", Box(upright ? new Vector3(0.45f, 0.65f, 0.24f) : new Vector3(0.65f, 0.24f, 0.45f)), mats["paint" + PaintIndex(c)], pos + Vector3.up * (upright ? 0.33f : 0.12f), new Vector3(0, yaw, upright ? 0f : C.R(-4f, 4f)));
            Part(s.transform, "Handle", Box(new Vector3(0.14f, 0.04f, 0.03f)), mats["rubber"], upright ? new Vector3(0, 0.35f, 0) : new Vector3(0, 0, 0.24f), default, false);
        }

        void SheetBody(Transform p, Vector3 pos, float yaw, bool blood)
        {
            var n = BuildKit.Node(p, "CoveredBody", Vector3.zero).transform;
            n.position = pos; n.rotation = Quaternion.Euler(0, yaw + C.R(-8, 8), 0);
            var mb = new MB();
            // a lumpy blanket over a body: head, chest, legs, feet
            mb.Box(new Vector3(0, 0.12f, 0), new Vector3(0.62f, 0.22f, 1.75f));
            Emit(n, "Blanket", mb, Pbr("blanketGrey", "rough_linen", 0.8f, new Color(0.55f, 0.56f, 0.6f), 0.4f, 0.8f), Vector3.zero);
            Part(n, "Head", MeshFactory.Sphere, mats["blanketGrey"], new Vector3(0, 0.2f, 0.82f), default, true).transform.localScale = new Vector3(0.3f, 0.2f, 0.32f);
            Part(n, "Feet", MeshFactory.Sphere, mats["blanketGrey"], new Vector3(0, 0.22f, -0.86f), default, true).transform.localScale = new Vector3(0.34f, 0.22f, 0.16f);
            if (blood) Part(n, "BloodStain", Box(new Vector3(0.4f, 0.01f, 0.5f)), mats["bloodDry"], new Vector3(0.05f, 0.235f, 0.25f), default, false);
        }

        void ShelterTent(Transform p, Vector2 c, float yaw, int i)
        {
            var t = BuildKit.Node(p, "ShelterTent", Vector3.zero).transform;
            t.position = W(c.x, c.y, 0f); t.rotation = Quaternion.Euler(0, yaw, 0);
            var mb = new MB();
            float w = 3.2f, l = 4.4f, h = 2.1f;
            bool collapsed = i == 2;
            float hh = collapsed ? 0.7f : h;
            foreach (float s in new[] { -1f, 1f })
                mb.Quad(new Vector3(0, hh, -l * 0.5f), new Vector3(0, hh, l * 0.5f), new Vector3(s * w * 0.5f, 0.02f, l * 0.5f), new Vector3(s * w * 0.5f, 0.02f, -l * 0.5f), new Vector3(s, 1, 0));
            mb.Tri(new Vector3(-w * 0.5f, 0.02f, -l * 0.5f), new Vector3(w * 0.5f, 0.02f, -l * 0.5f), new Vector3(0, hh, -l * 0.5f), Vector3.back);
            var go = Emit(t, "TentCanvas", mb, Pbr("canvasOlive", "rough_linen", 1.6f, new Color(0.52f, 0.56f, 0.46f), 0.4f, 0.9f), Vector3.zero, true);
            _ = go;
            if (!collapsed)
            {
                Part(t, "Pole", Box(new Vector3(0.05f, h, 0.05f)), mats["galvanised"], new Vector3(0, h * 0.5f, l * 0.5f - 0.05f));
                var cot = Solid(t, "CampBed", new Vector3(0.5f, 0.3f, 0f), new Vector3(0.7f, 0.12f, 1.9f), new Color(0.3f, 0.36f, 0.28f), 0.02f);
                Container(B, cot, "lt_house", "Bedroll", 0, 1, null, 0.4f);
            }
        }

        void BloodTrail(Transform p, Vector2 a, Vector2 b, int n)
        {
            for (int i = 0; i < n; i++)
            {
                var q = Vector2.Lerp(a, b, i / (float)(n - 1)) + new Vector2(C.R(-0.4f, 0.4f), C.R(-0.4f, 0.4f));
                Part(p, "BloodSmear", Box(new Vector3(C.R(0.3f, 0.7f), 0.01f, C.R(0.4f, 1.1f))), i % 3 == 0 ? mats["blood"] : mats["bloodDry"], G(q.x, q.y, 0.2f), new Vector3(0, C.R(0, 180), 0), false);
            }
        }

        // ------------------------------------------------------------------ the street: lamps, bins, cars, phone box, the welcome sign
        void BuildStreetLife()
        {
            var st = BuildKit.Node(life, "Street", Vector3.zero).transform;
            // LED street lamps (dead: no power down here) at 30 m along the village roads, on the kerb line at party walls
            foreach (var r in roads)
            {
                if (!r.kerbs || r.pave <= 0f) continue;
                float acc = 12f;
                for (int i = 0; i + 1 < r.pts.Count; i++)
                {
                    var a = r.pts[i]; var b = r.pts[i + 1];
                    float len = (b - a).magnitude; var dir = (b - a) / len; var nrm = new Vector2(dir.y, -dir.x);
                    for (float s = acc; s < len; s += 32f)
                    {
                        float side = ((int)(s / 32f) + i) % 2 == 0 ? 1f : -1f;
                        var p = a + dir * s + nrm * side * (r.width * 0.5f + 0.45f);
                        if (InDoorLane(p, 1.0f) || OnRoad(p, -0.3f, r) || InBuilding(p, 0.2f)) continue;
                        StreetLamp(st, p, Mathf.Atan2(-nrm.x * side, -nrm.y * side) * Mathf.Rad2Deg);
                    }
                    acc = Mathf.Max(0f, acc - len) % 32f;
                }
            }
            // wheelie bins and bin bags in front of the terraces, litter bins on the high street
            for (int i = 0; i < 70; i++)
            {
                var r = roads[C.Ri(0, roads.Count)];
                if (r.pave <= 0f) continue;
                var a = r.pts[0]; var b = r.pts[r.pts.Count - 1];
                var p0 = Vector2.Lerp(a, b, C.R(0.05f, 0.95f));
                var d = (b - a).normalized; var nrm = new Vector2(d.y, -d.x) * (C.Chance(0.5f) ? 1f : -1f);
                var p = p0 + nrm * (r.width * 0.5f + 0.15f + r.pave - 0.4f);
                if (InDoorLane(p, 0.9f) || InBuilding(p, 0.1f)) continue;
                if (C.Chance(0.5f)) Model("trashbag", st, G(p.x, p.y, 0.17f), C.R(0, 360), C.R(0.45f, 0.6f));
                else KitProp("BinBags", G(p.x, p.y, 0.17f), C.R(0, 360));
            }
            // a red phone box, a post box, utility cabinets
            KitProp("PhoneBox_K6", G(8.2f, -60f, 0.17f), -90f);
            KitProp("PostBox_Pillar", G(-7.2f, -95f, 0.17f), 90f);
            Model("utility_box_01", st, G(7.3f, -150f, 0.17f), -90f, 1.2f);
            Model("utility_box_01", st, G(-7.3f, 20f, 0.17f), 90f, 1.2f);
            Model("planter_box_01", st, G(-7f, -36f, 0.17f), 0f, 0.5f);
            Model("planter_box_01", st, G(-7f, -28f, 0.17f), 0f, 0.5f);
            // cars: parked along the kerbs, abandoned askew in the road, burnt out at the bridge
            var spots = new List<(Vector2 p, float yaw, string kind)>
            {
                (new Vector2(2.4f, -190f), 0f, "worn"), (new Vector2(-2.6f, -150f), 180f, "wreck"), (new Vector2(2.4f, -100f), 5f, "good"),
                (new Vector2(-1.0f, -60f), 150f, "wreck"), (new Vector2(2.5f, -20f), 0f, "worn"), (new Vector2(-2.6f, 30f), 180f, "good"),
                (new Vector2(30f, BridgeZ - 1.5f), 95f, "burnt"), (new Vector2(52f, BridgeZ + 1f), 260f, "wreck"), (new Vector2(160f, BridgeZ + 1.5f), 80f, "worn"),
                (new Vector2(180f, -150f), 0f, "wreck"), (new Vector2(200f, -152f), 90f, "good"), (new Vector2(-62f, -200f), 10f, "worn"),
                (new Vector2(-128f, -60f), 175f, "wreck"), (new Vector2(-60.6f, 0f), 180f, "good"), (new Vector2(-2f, -300f), 20f, "wreck"),
                (new Vector2(-12f, 205f), 200f, "wreck"), (new Vector2(-4f, 150f), 160f, "burnt"), (new Vector2(-192f, -40f), 0f, "worn"),
            };
            foreach (var (p, yaw, kind) in spots) Car(kind, W(p.x, p.y, 0.06f), yaw);
            // the welcome sign at the south entry (Welsh first, the newer rule)
            var wel = Sign("Welcome", "Croeso i Bont-yr-Alcan", new Color(0.12f, 0.3f, 0.18f), new Color(0.95f, 0.95f, 0.92f), 2.6f, true, "Welcome to Pont-yr-Alcan - Gyrrwch yn ofalus");
            var ws = BuildKit.Node(st, "WelcomeSign", Vector3.zero).transform;
            ws.position = W(7f, -350f, 0f); ws.rotation = Quaternion.Euler(0, 180, 0);
            foreach (float x in new[] { -1.1f, 1.1f }) Part(ws, "Post", Box(new Vector3(0.1f, 2.2f, 0.1f)), mats["galvanised"], new Vector3(x, 1.1f, 0));
            SignBoard(ws, new Vector3(0, 1.75f, 0.06f), 2.6f, 1.0f, wel, mats["galvanised"], 0.03f);
            // street sign plates at the junctions (Welsh over English)
            foreach (var (name, eng, x, z, yaw) in new[] { ("Stryd y Felin", "Mill Street", -6.5f, -126.5f, 90f), ("Heol Isaf", "Lower Road", -6.5f, -256.5f, 90f), ("Heol y Capel", "Chapel Road", -6.5f, 46.5f, 90f), ("Heol y Bont", "Bridge Road", 7f, 66.5f, -90f), ("Teras Alcan", "Tinplate Terrace", -55f, -114f, 0f), ("Heol y Bryn", "Hill Road", -186f, -114f, 0f) })
            {
                var m = Sign("St_" + name.Replace(" ", ""), name, new Color(0.93f, 0.93f, 0.9f), new Color(0.1f, 0.1f, 0.12f), 3.2f, true, eng);
                var sn = BuildKit.Node(st, "StreetSign", Vector3.zero).transform;
                sn.position = W(x, z, 0.17f); sn.rotation = Quaternion.Euler(0, yaw, 0);
                foreach (float px in new[] { -0.55f, 0.55f }) Part(sn, "Post", Box(new Vector3(0.06f, 1.2f, 0.06f)), mats["ironDark"], new Vector3(px, 0.6f, 0));
                SignBoard(sn, new Vector3(0, 0.95f, 0.04f), 1.3f, 0.4f, m, mats["ironDark"], 0.02f);
            }
            // graffiti on the high street and some bodies in the road
            for (int i = 0; i < 9; i++) Props.Body(B, st, G(C.R(-3f, 3f), C.R(-200f, 50f)), C.R(0, 360));
            BloodTrail(st, new Vector2(1f, -70f), new Vector2(-4.5f, -52f), 7);
            // south entry: a bus shelter with nobody waiting
            KitProp("Barricade_Planks", G(6.5f, -240f, 0f), 20f);
        }

        void StreetLamp(Transform p, Vector2 at, float yaw)
        {
            // rework 2 (MAP008): the street kit's LED column; its arm reaches along +Z like this one's
            var kit = StreetKit.Has("LampColumn") ? StreetKit.Place(p, "LampColumn", Vector3.zero, 0f, "StreetLamp") : null;
            if (kit) { kit.transform.SetPositionAndRotation(W(at.x, at.y, 0.17f), Quaternion.Euler(0, yaw, 0)); return; }
            var n = BuildKit.Node(p, "StreetLamp", Vector3.zero).transform;
            n.position = W(at.x, at.y, 0.17f); n.rotation = Quaternion.Euler(0, yaw, 0);
            var col = new MB(); col.Tube(Vector3.zero, 0.09f, 0.06f, 6f, 10, true);
            Emit(n, "Column", col, mats["galvanised"], Vector3.zero, false);
            Part(n, "Arm", Box(new Vector3(0.06f, 0.06f, 1.1f)), mats["galvanised"], new Vector3(0, 5.95f, 0.5f), new Vector3(-6, 0, 0));
            Part(n, "LedHead", Box(new Vector3(0.28f, 0.08f, 0.55f)), mats["ironDark"], new Vector3(0, 5.9f, 1.05f));
            Part(n, "Lens", Box(new Vector3(0.22f, 0.01f, 0.45f)), Plain("ledLens", new Color(0.55f, 0.57f, 0.6f), 0.85f), new Vector3(0, 5.855f, 1.05f), default, false);
            n.gameObject.AddComponent<CapsuleCollider>().height = 6f;
            var cc = n.GetComponent<CapsuleCollider>(); cc.radius = 0.12f; cc.center = new Vector3(0, 3f, 0);
        }

        // ------------------------------------------------------------------ the dead end north: the army checkpoint
        void BuildNorthBarricade()
        {
            var nb = BuildKit.Node(life, "NorthCheckpoint", Vector3.zero).transform;
            float z = 338f;
            float x = -22f;
            for (int i = -2; i <= 2; i++) KitProp("Barrier_Jersey", W(x + i * 2.15f, z, 0.05f), C.R(-4, 4));
            KitProp("Sign_RoadClosed", W(x + 2f, z - 3f, 0.05f), 180f);
            KitProp("Sandbag_Wall", W(x - 7f, z + 1.5f, 0f), 90f);
            KitProp("Sandbag_Wall", W(x + 7.5f, z + 1.5f, 0f), 90f);
            KitProp("Razor_Wire", W(x - 3f, z + 2.5f, 0f), 0f);
            KitProp("Razor_Wire", W(x + 3f, z + 2.5f, 0f), 0f);
            var fc = Sign("FforddArGau", "FFORDD AR GAU", new Color(0.85f, 0.1f, 0.08f), new Color(0.96f, 0.96f, 0.94f), 2.4f, true, "ROAD CLOSED - MILITARY CORDON");
            var fs = BuildKit.Node(nb, "CordonSign", Vector3.zero).transform; fs.position = W(x - 1.5f, z - 1.2f, 1.1f); fs.rotation = Quaternion.Euler(0, 180, 0);
            SignBoard(fs, Vector3.zero, 1.6f, 0.66f, fc, mats["whitePaint"], 0.03f);
            Car("wreck", W(x + 1.5f, z + 9f, 0.06f), 70f);
            Car("burnt", W(x - 2.5f, z + 15f, 0.06f), 200f);
            Car("worn", W(x + 5f, z - 8f, 0.06f), 30f);   // the police prefab drew magenta in the sandbox (vehicles stream's material)
            var crate = Model("wooden_crate_01", nb, W(x - 6f, z - 2f), 15f, 0.55f);
            Collide(crate); if (crate) Container(B, crate, "lt_military", "Army Crate", 1, 3, null, 0.15f);
            LootPoint(B, nb, nb.InverseTransformPoint(W(x + 6f, z - 3f, 0.1f)), "lt_military", 0.6f);
            for (int i = 0; i < 4; i++) Props.Body(B, nb, W(x + C.R(-8f, 8f), z - C.R(2f, 12f)), C.R(0, 360));
            // the road beyond: a fallen tree across it and the valley closing in
            Tree("Oak", W(-24f, 392f, -0.2f));
            KitProp("Rubble_Pile", W(-24f, 396f, 0f), 0f);
        }

        // ------------------------------------------------------------------ loot, zombies, zones, horde entries, the bell
        void AddZone(string name, Vector2 c, float radius, int priority, string flavor)
        {
            var go = new GameObject("Region_" + name);
            go.transform.SetParent(B.regions, false);
            go.transform.position = W(c.x, c.y);
            var r = go.AddComponent<RegionZone>();
            r.regionName = name; r.radius = radius; r.priority = priority; r.flavor = flavor;
            MorristonBuilder.Regions.Add(r);
        }

        ZombieSpawner AddSpawner(string name, Vector2 c, float radius, int max)
        {
            var go = new GameObject("ZombieSpawner_" + name);
            go.transform.SetParent(B.spawners, false);
            go.transform.position = W(c.x, c.y);
            var s = go.AddComponent<ZombieSpawner>();
            s.radius = radius; s.maxAlive = max;
            s.walkerWeight = 1f; s.runnerWeight = 0.05f; s.bruteWeight = 0.06f;
            s.soldierWeight = 0f; s.policeWeight = 0f; s.firefighterWeight = 0f;
            return s;
        }

        void Gameplay()
        {
            // named places (flavour lines are the UI stream's to polish)
            AddZone("Pont-yr-Alcan", Vector2.zero, 470f, 0, "A chapel, a bridge and a tinplate works. The chapel doors are barred from the inside.");
            AddZone("Heol Fawr", new Vector2(0f, -80f), 140f, 1, "The high street. The chip shop's fryers went cold weeks ago.");
            AddZone("Capel Seion", new Vector2(-28f, ChapelZ), 32f, 3, "The rest centre. They waited for the buses here.");
            AddZone("The Bus Queue", new Vector2(-9f, 112f), 26f, 2, "Suitcases in a line. Nobody came to collect them.");
            AddZone("Yr Hen Bont", new Vector2(RiverX(BridgeZ), BridgeZ), 40f, 3, "The old bridge. Everything crossing the Tawe comes this way.");
            AddZone("Cored y Tawe", new Vector2(RiverX(WeirZ), WeirZ), 30f, 3, "The weir. Loud enough to hide your footsteps.");
            AddZone("Parc yr Afon", new Vector2(40f, -20f), 45f, 2, "Swings still moving in the wind.");
            AddZone("Teras Alcan", new Vector2(-62f, -150f), 120f, 1, "Tinplate Terrace. Built for the works, two up, two down.");
            AddZone("Teras Gwyn", new Vector2(-128f, -130f), 110f, 1, "Back lanes and yard walls. Mind the gates.");
            AddZone("Heol y Bryn", new Vector2(-195f, -70f), 110f, 1, "The top row. You can see the whole valley from the back bedrooms.");
            AddZone("Rhandiroedd", new Vector2(35f, -293f), 55f, 2, "The allotments. Someone was still growing leeks.");
            AddZone("Pont Droed", new Vector2(RiverX(FootbridgeZ), FootbridgeZ), 30f, 3, "The footbridge. On foot only.");
            AddZone("Pont-yr-Alcan RFC", new Vector2(190f, -200f), 80f, 2, "The club. The last home game was cancelled.");
            AddZone("Gwaith Alcan", new Vector2(205f, 240f), 95f, 2, "The tinplate works. Roofless since the eighties, and something lives in it now.");
            AddZone("Llwybr y Cwm", new Vector2(RailX, -150f), 300f, 1, "The old railway, now the cycle path. High ground, long sightlines.");
            AddZone("Y Draphont", new Vector2(RailX, CwmZ), 50f, 3, "The viaduct. A long way down.");
            AddZone("Y Chwarel", new Vector2(-365f, -210f), 60f, 2, "The quarry. They sleep up here in the day.");
            AddZone("The Cordon", new Vector2(-22f, 338f), 40f, 3, "The army closed the valley road. Then the army left.");
            AddZone("Y Mans", new Vector2(-24f, 224f), 12f, 5, "The minister's house. Barred, lit, quiet. Safe, for now.");

            // zombies: wherever there are houses, plus the places with a story
            for (float x = -220f; x <= 60f; x += 90f)
            for (float z = -320f; z <= 60f; z += 90f)
            {
                int n = 0;
                foreach (var r in buildingsPlaced) if ((r.center - new Vector2(x, z)).sqrMagnitude < 60f * 60f) n++;
                if (n < 6) continue;
                AddSpawner("Terraces", new Vector2(x, z), 45f, Mathf.Clamp(n / 5, 3, 7));
            }
            AddSpawner("HighStreet", new Vector2(0f, -60f), 40f, 8);
            var evac = AddSpawner("RestCentre_Evacuees", new Vector2(-26f, 140f), 30f, 9);
            evac.walkerWeight = 1.4f; evac.crawlerWeight = 0.2f;           // the evacuees: ordinary people in coats, with luggage
            var grave = AddSpawner("Graveyard", new Vector2(-52f, 110f), 22f, 4); grave.crawlerWeight = 0.4f;
            var works = AddSpawner("Works", new Vector2(200f, 240f), 50f, 7); works.bruteWeight = 0.3f;
            var rugby = AddSpawner("RugbyClub", new Vector2(190f, -200f), 45f, 6); rugby.runnerWeight = 0.35f;   // the players were fit
            var allot = AddSpawner("Allotments", new Vector2(35f, -295f), 30f, 3); allot.walkerWeight = 1f;
            var cordon = AddSpawner("Cordon", new Vector2(-22f, 330f), 25f, 5); cordon.soldierWeight = 1.2f;
            var quarry = AddSpawner("Quarry_HordeSleep", new Vector2(-365f, -210f), 40f, 10); quarry.houndWeight = 0.25f;
            var woods = AddSpawner("Woods", new Vector2(300f, 60f), 60f, 3); woods.houndWeight = 0.6f;
            AddSpawner("Bridge", new Vector2(110f, BridgeZ), 30f, 4);

            // outdoor loot
            foreach (var (x, z, table) in new[] { (-9f, 118f, "lt_house"), (-9f, 104f, "lt_clinic"), (40f, -30f, "lt_house"), (190f, -160f, "lt_kitchen"),
                (RailX + 2f, -260f, "lt_camp"), (RailX + 2f, 200f, "lt_camp"), (-360f, -215f, "lt_hardware"), (230f, 290f, "lt_hardware"),
                (150f, 240f, "lt_garage"), (30f, -270f, "lt_farm"), (-30f, -150f, "lt_house"), (-30f, 10f, "lt_house") })
                LootPoint(B, B.loot, B.loot.InverseTransformPoint(W(x, z, 0.12f)), table, 0.6f);

            // horde entry points: back-lane gates, yard walls, the river walls, the works' openings (WR4; the runtime follows)
            var he = BuildKit.Node(root, "HordeEntries", Vector3.zero).transform;
            void Entry(string kind, Vector2 p, Vector2 toward)
            {
                var go = BuildKit.Node(he, "HordeEntry_" + kind, Vector3.zero);
                go.transform.position = W(p.x, p.y, 0.1f);
                var d = toward - p;
                go.transform.rotation = Quaternion.LookRotation(new Vector3(d.x, 0, d.y));
            }
            for (float z = -200f; z < 30f; z += 45f) { Entry("YardWall", new Vector2(-30f, z), new Vector2(-30f, z + 5f)); }
            foreach (float z in new[] { -120f, -40f, 120f, 180f }) Entry("RiverWall", new Vector2(RiverX(z) - RiverHalf + 1f, z), new Vector2(RiverX(z) - RiverHalf - 4f, z));
            foreach (var p in new[] { new Vector2(167f, 210f), new Vector2(185f, 245f), new Vector2(232f, 196f) }) Entry("RuinOpening", p, new Vector2(200f, 175f));
            Entry("Culvert", new Vector2(RiverX(-230f) + RiverHalf, -230f), new Vector2(150f, -230f));
            Entry("GraveyardWall", new Vector2(-78f, 100f), new Vector2(-60f, 100f));
            Entry("AllotmentFence", new Vector2(57f, -300f), new Vector2(40f, -300f));

            // the crescendo: the bell rope in the tower porch
            if (bellRope)
            {
                var bell = bellRope.gameObject.AddComponent<ZS.ChapelBell>();
                bell.bell = bellPivot;
                bell.noiseRadius = 180f;
                var bc = bellRope.gameObject.AddComponent<BoxCollider>();
                bc.center = new Vector3(0, 1.8f, 0); bc.size = new Vector3(0.5f, 1.4f, 0.5f);
                bellRope.gameObject.layer = ZS.Layers.Interactable;
            }
        }

        // ------------------------------------------------------------------ the local grade: "Chapel at Golden Hour"
        void Grade()
        {
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            UnityEditor.AssetDatabase.CreateAsset(profile, C.genDir + "/RiversideGrade.asset");
            var wb = profile.Add<WhiteBalance>(true); wb.temperature.Override(10f); wb.tint.Override(-2f);
            var ca = profile.Add<ColorAdjustments>(true); ca.contrast.Override(12f); ca.saturation.Override(-4f); ca.postExposure.Override(0.3f);
            var split = profile.Add<SplitToning>(true);
            split.shadows.Override(new Color(0x3B / 255f, 0x4A / 255f, 0x63 / 255f)); split.highlights.Override(new Color(1f, 0xC9 / 255f, 0x8A / 255f)); split.balance.Override(15f);
            var bloom = profile.Add<Bloom>(true); bloom.intensity.Override(0.25f); bloom.threshold.Override(1.0f);
            // shadows go cool, not black (art bible A2): lift the darks so a shaded facade under a bright sky keeps its
            // stone, and nudge them towards the riverside's blue shadow colour
            var smh = profile.Add<ShadowsMidtonesHighlights>(true);
            // (art stream, rework 2: +0.3 read milky, the whole section washed out; +0.05 keeps the cool tint)
            smh.shadows.Override(new Vector4(0.97f, 1f, 1.06f, 0.05f));
            smh.midtones.Override(new Vector4(1f, 1f, 1f, 0.06f));
            smh.shadowsStart.Override(0f); smh.shadowsEnd.Override(0.32f);
            var lgg = profile.Add<LiftGammaGain>(true); lgg.lift.Override(new Vector4(1f, 1f, 1.02f, 0.035f)); lgg.gamma.Override(new Vector4(1f, 1f, 1f, 0.05f));
            var grain = profile.Add<FilmGrain>(true); grain.intensity.Override(0.15f);
            foreach (var c in profile.components) UnityEditor.AssetDatabase.AddObjectToAsset(c, profile);
            UnityEditor.EditorUtility.SetDirty(profile);
            var go = new GameObject("RiversideGrade");
            go.transform.SetParent(root, false);
            go.transform.position = C.origin + Vector3.up * 40f;
            var box = go.AddComponent<BoxCollider>();
            box.isTrigger = true; box.size = new Vector3(WorldLayout.Tile - 60f, 240f, WorldLayout.Tile - 60f);
            go.layer = ZS.Layers.IgnoreRaycast;
            var vol = go.AddComponent<Volume>();
            vol.isGlobal = false; vol.blendDistance = 90f; vol.priority = 10f; vol.sharedProfile = profile;
            SandboxAtmosphere();
        }

        /// <summary>
        /// The art bible's "Chapel at Golden Hour" preset (sun at 3200 K, low from the west along the valley, warm haze
        /// about 450 m, trilight ambient). Fog, sun and ambient are global and belong to the graphics stream's section
        /// atmosphere, so this is applied only in the region sandbox, for photos judged under the intended light.
        /// </summary>
        void SandboxAtmosphere()
        {
            if (!GameObject.Find("SandboxTerrain")) return;
            // the screenshot camera's volume mask is Default only, and the grade volume sits on Ignore Raycast (so its
            // big trigger never reaches the navmesh bake or a raycast): in the sandbox, put it where the camera sees it
            var grade = root.Find("RiversideGrade");
            if (grade) grade.gameObject.layer = ZS.Layers.Default;
            RenderSettings.fogColor = Color.Lerp(new Color(0xC9 / 255f, 0xA9 / 255f, 0x82 / 255f), new Color(0x9A / 255f, 0xA3 / 255f, 0xA8 / 255f), 0.4f) * 0.9f;
            RenderSettings.fogDensity = 0.0038f;
            RenderSettings.ambientSkyColor = new Color(0x7D / 255f, 0x8F / 255f, 0xA8 / 255f);
            RenderSettings.ambientEquatorColor = new Color(0x8A / 255f, 0x7B / 255f, 0x62 / 255f);
            RenderSettings.ambientGroundColor = new Color(0x2E / 255f, 0x2A / 255f, 0x22 / 255f);
            var sun = RenderSettings.sun;
            if (sun)
            {
                sun.color = new Color(1f, 0.78f, 0.55f);
                sun.intensity = 1.7f;
                sun.transform.rotation = Quaternion.Euler(14f, 75f, 0f);   // low, from the west-south-west, shining up the valley
            }
        }

        // ------------------------------------------------------------------ the surface pass over everything built from the kit
        void RetextureKitParts(Transform top)
        {
            int changed = 0;
            foreach (var kv in kitStyle)
            {
                var b = kv.Key; var st = kv.Value;
                if (!b) continue;
                var fur = b.Find("Furniture");
                foreach (var mr in b.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (fur && mr.transform.IsChildOf(fur)) continue;
                    var m = mr.sharedMaterial;
                    if (!m || !m.shader || m.shader.name != "ZS/Toon") continue;
                    var mf = mr.GetComponent<MeshFilter>();
                    if (!mf || !mf.sharedMesh) continue;
                    string n = mr.name.ToLowerInvariant();
                    Color toon = m.GetColor("_BaseColor");
                    Material pick = null; bool project = false;
                    if (n.StartsWith("text_") || n.StartsWith("px") || n.StartsWith("spray") || n.StartsWith("graffiti")) continue;
                    if (n == "glass" || n == "shard") pick = st.litWindows ? mats["glassLit"] : mats["glass"];
                    else if (n.Contains("roofslab")) pick = st.roof;
                    else if (n == "ridge") pick = mats["slateDark"];
                    else if (n == "gable" || n == "shell" || n == "upperfloor" || n == "wall" || n == "baywall")
                    {
                        var lc = b.InverseTransformPoint(mr.bounds.center);
                        pick = st.facade != null && lc.z > st.facadeZ ? st.facade : st.wall; project = true;
                    }
                    else if (n == "foundation" || n == "step" || n == "gardenwall") { pick = mats["stoneDark"]; project = true; }
                    else if (n == "sill" || n == "lintel" || n == "trim" || n == "doorframe" || n == "band" || n == "cornertrim" || n == "quoin" || n == "bracket" || n == "mullion" || n == "bayframe" || n == "pilaster" || n == "cornice") { pick = st.trim; project = true; }
                    else if (n == "stack") { pick = st.stack; project = true; }
                    else if (n == "pot") pick = mats["terracotta"];
                    else if (n == "door" || n == "brokendoor" || n == "fascia") pick = mats["paint" + PaintIndex(toon)];
                    else if (n == "board") pick = mats["planks"];
                    else if (n == "brickdado") { pick = mats["brickRed"]; project = true; }
                    else if (n == "awning") pick = mats["canvas"];
                    else if (n == "knob") pick = mats["bronze"];
                    else if (n == "ceiling") pick = mats["trimWhite"];
                    if (!pick) continue;
                    mr.sharedMaterial = pick;
                    if (project) mf.sharedMesh = Projected(mf.sharedMesh, mr.transform, b);
                    changed++;
                }
            }
            Debug.Log($"[Riverside] kit surface pass: {changed} parts given PBR materials");
        }

        /// <summary>Copy of a mesh with UVs projected in the building's own space (by the dominant normal axis), so
        /// neighbouring wall pieces continue the same stone courses instead of each starting the texture again.</summary>
        static Mesh Projected(Mesh src, Transform part, Transform building)
        {
            var m = Object.Instantiate(src);
            var v = m.vertices; var n = m.normals; var uv = new Vector2[v.Length];
            var toB = building.worldToLocalMatrix * part.localToWorldMatrix;
            for (int i = 0; i < v.Length; i++)
            {
                var p = toB.MultiplyPoint3x4(v[i]);
                var q = i < n.Length ? toB.MultiplyVector(n[i]) : Vector3.up;
                float ax = Mathf.Abs(q.x), ay = Mathf.Abs(q.y), az = Mathf.Abs(q.z);
                uv[i] = ax >= ay && ax >= az ? new Vector2(p.z, p.y) : ay >= az ? new Vector2(p.x, p.z) : new Vector2(p.x, p.y);
            }
            m.uv = uv;
            return m;
        }
    }
}
