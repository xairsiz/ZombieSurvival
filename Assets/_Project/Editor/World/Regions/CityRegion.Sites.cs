using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace ZS.EditorTools.World
{
    /// <summary>The set pieces round the shopping centre: Tawe Interchange (the crescendo: sealing it), Mariners Car Park,
    /// Owain Square and the Harbourlight Hotel, the collapsed checkpoint, the night's incidents and the street furniture.</summary>
    public partial class CityRegion
    {
        // light colours from the art bible's Kelvin table (RGB swatches)
        static readonly Color K1900 = new Color(1f, 0.5f, 0.03f), K2000 = new Color(1f, 0.54f, 0.055f), K2700 = new Color(1f, 0.655f, 0.34f),
            K4000 = new Color(1f, 0.81f, 0.65f), K5000 = new Color(1f, 0.894f, 0.808f), UkBlue = new Color(0.184f, 0.42f, 1f), ExitGreen = new Color(0.12f, 0.75f, 0.35f);

        Transform vehiclesRoot, hordeRoot;

        // ================================================================== vehicles
        GameObject PlaceCar(string prefab, Vector3 pos, float yaw, Transform parent = null, Vector3? tilt = null)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/_Project/Prefabs/Props/Cars/{prefab}.prefab");
            if (!asset) { Debug.LogError("[City] car prefab missing: " + prefab); return null; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(asset);
            go.transform.SetParent(parent ? parent : Vehicles, true);
            go.transform.position = pos + Vector3.up * 0.04f;
            go.transform.rotation = Quaternion.Euler(tilt ?? Vector3.zero) * Quaternion.Euler(0f, yaw, 0f);
            var v = go.GetComponent<Vehicle>();
            if (v)
            {
                bool broken = v.partsNeeded > 0;
                v.partsNeeded = broken ? Ri(1, 4) : 0;
                v.condition = broken ? R(0.3f, 0.6f) : R(0.6f, 0.95f);
                v.fuel = broken ? (Chance(0.5f) ? 0f : R(0.05f, 0.25f)) : R(0.1f, 0.45f);
                PrefabUtility.RecordPrefabInstancePropertyModifications(v);
            }
            return go;
        }

        Transform Vehicles { get { if (!vehiclesRoot) vehiclesRoot = Node(root, "Vehicles"); return vehiclesRoot; } }

        // the E39 and W212 that still run carry a headlight Light each: those stay out of the city's light budget. The van and
        // police-car prefabs render magenta in a fresh checkout (their materials live in the uncommitted Generated folder).
        static readonly string[] Wrecks = { "Car_W123_3_Wreck", "Car_W124_3_Wreck", "Car_E39_3_Wreck", "Car_W212_3_Wreck", "Car_W123_Wreck", "Car_W124_Wreck" };
        static readonly string[] Worn = { "Car_W123_1_Worn", "Car_W124_2_Worn", "Car_W123_2_Worn", "Car_W124_4_Worn" };
        static readonly string[] Burnt = { "Car_Burnt_E39", "Car_Burnt_W123", "Car_Burnt_W124", "Car_Burnt_W212" };
        static readonly string[] Good = { "Car_W124_1_Good" };

        /// <summary>A procedural emergency or service vehicle in its own mesh batch; returns its root.</summary>
        Transform Truck(string kind, Vector3 pos, float yaw, Vector3? tilt = null, bool strobes = true)
        {
            var b = new MeshBatch(pos, Matrix4x4.identity);
            b.M = Matrix4x4.TRS(pos, Quaternion.Euler(tilt ?? Vector3.zero) * Quaternion.Euler(0f, yaw, 0f), Vector3.one);
            Color body; float len, wid = 2.4f, hgt;
            switch (kind)
            {
                case "ambulance": body = new Color(0.86f, 0.84f, 0.2f); len = 6.8f; hgt = 2.9f; break;
                case "fire": body = new Color(0.62f, 0.07f, 0.06f); len = 8.2f; hgt = 3.2f; wid = 2.5f; break;
                case "police": body = new Color(0.82f, 0.82f, 0.8f); len = 6f; hgt = 2.6f; break;
                case "army": body = new Color(0.27f, 0.3f, 0.2f); len = 7.6f; hgt = 3.3f; wid = 2.5f; break;
                case "bus": body = new Color(0.82f, 0.82f, 0.78f); len = 12f; hgt = 3.1f; wid = 2.55f; break;
                case "decker": body = new Color(0.62f, 0.09f, 0.08f); len = 10.6f; hgt = 4.4f; wid = 2.55f; break;
                default: body = Color.gray; len = 6f; hgt = 2.6f; break;
            }
            var paint = CityKit.Paint(body, 0.72f);
            var tyre = CityKit.Paint(new Color(0.16f, 0.16f, 0.16f), 0.35f);
            var rim = CityKit.Paint(new Color(0.62f, 0.62f, 0.62f), 0.5f, 1f);
            var glass = darkGlass;
            float hl = len * 0.5f, hw = wid * 0.5f, floor = 0.55f;
            bool cabOver = kind == "fire" || kind == "army" || kind == "bus" || kind == "decker";
            // chassis and body
            b.Box(dark, new Vector3(0f, 0.55f, 0f), new Vector3(wid - 0.3f, 0.4f, len - 0.6f));
            if (kind == "army")
            {
                b.Solid(paint, new Vector3(0f, 1.75f, hl - 1.2f), new Vector3(wid, 2f, 2.2f));                          // cab
                b.Quad(glass, new Vector3(0f, 2.15f, hl - 0.09f), Vector3.forward, Vector3.up, wid - 0.4f, 0.8f);
                var canvas = CityKit.Mat("carpet", new Color(0.55f, 0.6f, 0.42f));
                b.Solid(paint, new Vector3(0f, 1.2f, -1.2f), new Vector3(wid, 0.5f, len - 2.6f));                      // bed
                b.Box(canvas, new Vector3(0f, 2.35f, -1.2f), new Vector3(wid - 0.05f, 1.8f, len - 2.6f));              // tilt cover
                for (int i = 0; i < 4; i++) b.Box(dark, new Vector3(0f, 3.27f, -1.2f - (len - 2.6f) * 0.5f + 0.2f + i * (len - 3f) / 3f), new Vector3(wid + 0.02f, 0.06f, 0.08f));
            }
            else
            {
                b.Solid(paint, new Vector3(0f, (floor + hgt) * 0.5f + 0.15f, cabOver ? 0f : -0.4f), new Vector3(wid, hgt - floor + 0.3f, cabOver ? len : len - 0.8f));
                if (!cabOver)
                {
                    // van nose and bonnet
                    b.Solid(paint, new Vector3(0f, 1.05f, hl - 0.45f), new Vector3(wid - 0.1f, 1.1f, 0.9f));
                    b.Quad(glass, new Vector3(0f, 2.0f, hl - 0.75f), Vector3.forward, Vector3.up, wid - 0.3f, 0.95f);
                }
                else b.Quad(glass, new Vector3(0f, floor + (hgt - floor) * 0.62f, hl + 0.01f), Vector3.forward, Vector3.up, wid - 0.3f, (hgt - floor) * (kind == "decker" ? 0.32f : 0.5f));
                // side windows
                float wy = kind == "decker" ? 1.9f : floor + (hgt - floor) * 0.62f;
                float wh = kind == "bus" || kind == "decker" ? 1.0f : 0.7f;
                for (int s = -1; s <= 1; s += 2)
                {
                    if (kind == "bus" || kind == "decker")
                    {
                        b.Quad(glass, new Vector3(s * (hw + 0.01f), wy, -0.3f), new Vector3(s, 0, 0), Vector3.up, len - 2.8f, wh);
                        if (kind == "decker") b.Quad(glass, new Vector3(s * (hw + 0.01f), 3.5f, 0f), new Vector3(s, 0, 0), Vector3.up, len - 1.2f, 0.9f);
                    }
                    else b.Quad(glass, new Vector3(s * (hw + 0.01f), 2.0f, hl - 1.5f), new Vector3(s, 0, 0), Vector3.up, 1.1f, 0.7f);
                }
                if (kind == "decker") b.Quad(glass, new Vector3(0f, 3.5f, hl + 0.01f), Vector3.forward, Vector3.up, wid - 0.3f, 0.9f);
            }
            // liveries
            if (kind == "ambulance" || kind == "police")
            {
                // UK high-visibility Battenburg: two rows of alternating blocks along each side
                var c1 = kind == "ambulance" ? CityKit.Paint(new Color(0.12f, 0.42f, 0.2f), 0.6f) : CityKit.Paint(new Color(0.12f, 0.2f, 0.55f), 0.6f);
                var c2 = CityKit.Paint(new Color(0.86f, 0.8f, 0.1f), 0.6f);
                for (int s = -1; s <= 1; s += 2)
                    for (int i = 0; i < 9; i++)
                        for (int r = 0; r < 2; r++)
                            b.Box(((i + r) % 2 == 0) ? c1 : c2, new Vector3(s * (hw + 0.015f), 0.95f + r * 0.45f, -hl + 0.6f + i * 0.62f), new Vector3(0.02f, 0.45f, 0.62f));
                CityKit.Text(signs, kind == "ambulance" ? "AMBULANCE" : "POLICE", b.P(new Vector3(0f, 1.6f, -hl - 0.42f)), b.D(Vector3.back), 0.28f, new Color(0.12f, 0.15f, 0.3f));
            }
            if (kind == "fire")
            {
                var stripe = CityKit.Paint(new Color(0.85f, 0.82f, 0.7f), 0.6f);
                for (int s = -1; s <= 1; s += 2) b.Box(stripe, new Vector3(s * (hw + 0.01f), 1.35f, 0f), new Vector3(0.02f, 0.18f, len - 0.4f));
                var shutter = CityKit.Mat("shutter");
                for (int s = -1; s <= 1; s += 2) for (int i = 0; i < 3; i++) b.Box(shutter, new Vector3(s * (hw + 0.01f), 2.1f, -2.6f + i * 1.7f), new Vector3(0.02f, 1.3f, 1.5f));
                // ladder on the roof
                var alu = CityKit.Paint(new Color(0.75f, 0.75f, 0.76f), 0.5f, 1f);
                for (int s = -1; s <= 1; s += 2) b.Box(alu, new Vector3(s * 0.35f, hgt + 0.5f, -0.6f), new Vector3(0.08f, 0.1f, len - 1.2f));
                for (float z = -hl + 1f; z < hl - 1.2f; z += 0.4f) b.Box(alu, new Vector3(0f, hgt + 0.5f, z), new Vector3(0.7f, 0.04f, 0.04f));
                CityKit.Text(signs, "FIRE & RESCUE", b.P(new Vector3(hw + 0.03f, 2.75f, 1f)), b.D(Vector3.right), 0.25f, new Color(0.9f, 0.85f, 0.7f));
            }
            if (kind == "bus" || kind == "decker")
            {
                var skirt = CityKit.Paint(kind == "bus" ? new Color(0.1f, 0.38f, 0.42f) : new Color(0.75f, 0.72f, 0.6f), 0.7f);
                for (int s = -1; s <= 1; s += 2) b.Box(skirt, new Vector3(s * (hw + 0.012f), 1.05f, 0f), new Vector3(0.02f, 0.7f, len - 0.3f));
                b.Box(CityKit.Paint(new Color(0.18f, 0.18f, 0.19f), 0.5f), new Vector3(0f, hgt - 0.25f, hl + 0.02f), new Vector3(wid - 0.4f, 0.35f, 0.04f));
                CityKit.Text(signs, Pick(new[] { "NOT IN SERVICE", "EVACUATION", "4 MORRISTON", "PRIVATE" }), b.P(new Vector3(0f, hgt - 0.25f, hl + 0.06f)), b.D(Vector3.forward), 0.2f, new Color(1f, 0.6f, 0.12f));
                CityKit.Text(signs, "BAE BUS", b.P(new Vector3(hw + 0.03f, 1.05f, -2f)), b.D(Vector3.right), 0.35f, new Color(0.95f, 0.93f, 0.88f));
            }
            // wheels
            float wr = kind == "bus" || kind == "decker" || kind == "fire" || kind == "army" ? 0.52f : 0.38f;
            foreach (float z in new[] { hl - (cabOver ? 1.6f : 1.1f), -hl + 1.4f })
                for (int s = -1; s <= 1; s += 2)
                {
                    b.Cyl(tyre, new Vector3(s * (hw - 0.22f), wr, z), new Vector3(s * (hw + 0.02f), wr, z), wr, 16);
                    b.Cyl(rim, new Vector3(s * (hw + 0.02f), wr, z), new Vector3(s * (hw + 0.03f), wr, z), wr * 0.55f, 12);
                }
            // lights: dead headlamps, rear lamps
            b.Box(CityKit.Paint(new Color(0.7f, 0.7f, 0.68f), 0.9f), new Vector3(-hw + 0.3f, 0.9f, hl + 0.02f), new Vector3(0.35f, 0.18f, 0.04f));
            b.Box(CityKit.Paint(new Color(0.7f, 0.7f, 0.68f), 0.9f), new Vector3(hw - 0.3f, 0.9f, hl + 0.02f), new Vector3(0.35f, 0.18f, 0.04f));
            var t = b.Flush(Vehicles, "Vehicle_" + kind);
            t.position = pos;
            // blue beacons: two halves that blink in turn, one real light that double-flashes (+4 EV, no shadows)
            if (strobes && (kind == "ambulance" || kind == "police" || kind == "fire"))
            {
                var on = CityKit.Glow(UkBlue, 16f);
                float by = (kind == "fire" ? hgt + 0.2f : hgt + 0.12f);
                var bar = new GameObject("LightBar").transform;
                bar.SetParent(t, false);
                bar.position = b.P(new Vector3(0f, by, hl - (cabOver ? 0.4f : 1.2f)));
                bar.rotation = b.R;
                var mbA = new MeshBatch(bar.position, Matrix4x4.identity); mbA.M = Matrix4x4.TRS(bar.position, b.R, Vector3.one);
                mbA.Box(on, new Vector3(-0.45f, 0f, 0f), new Vector3(0.55f, 0.14f, 0.25f));
                var a = mbA.Flush(bar, "BeaconA");
                var mbB = new MeshBatch(bar.position, Matrix4x4.identity); mbB.M = Matrix4x4.TRS(bar.position, b.R, Vector3.one);
                mbB.Box(on, new Vector3(0.45f, 0f, 0f), new Vector3(0.55f, 0.14f, 0.25f));
                var bb = mbB.Flush(bar, "BeaconB");
                var housing = new MeshBatch(bar.position, Matrix4x4.identity); housing.M = Matrix4x4.TRS(bar.position, b.R, Vector3.one);
                housing.Box(dark, new Vector3(0f, -0.1f, 0f), new Vector3(1.5f, 0.08f, 0.3f));
                housing.Flush(bar, "Housing");
                Light l = null;
                if (strobeLights < 5)
                {
                    l = CityKit.Point(bar, bar.position + Vector3.up * 0.3f, UkBlue, 22f, 30f, false, "StrobeLight");
                    strobeLights++;
                }
                CityKit.Strobe(bar.gameObject, l, "BeaconA", "BeaconB", 0.7f, (strobeLights % 2) * 0.5f + 0.01f);
            }
            return t;
        }
        int strobeLights;

        // ================================================================== Tawe Interchange: the crescendo
        void BuildBusStation()
        {
            var b = Batch(-100f, -80f);
            var st = Node(root, "TaweInterchange");
            float x0 = -186f, x1 = -16f, z0 = -146f, z1 = -18f;
            // apron: concrete bays, a tarmac turning area
            b.Solid(CityKit.Mat("concretePave", new Color(0.78f, 0.78f, 0.78f)), new Vector3((x0 + x1) * 0.5f, 0f, (z0 + z1) * 0.5f), new Vector3(x1 - x0, 0.36f, z1 - z0));
            b.Box(asphalt, new Vector3((x0 + x1) * 0.5f, 0.185f, -95f), new Vector3(x1 - x0 - 2f, 0.02f, 70f));
            // ---- the concourse along the north side: glass to the bays, brick to Cambrian Way
            float cz0 = -40f, cz1 = z1, ch = 5f;
            var brick = CityKit.Mat("brick2");
            var panel = CityKit.Mat("concrete");
            // north wall onto Cambrian Way, with the street doors' opening (x -105..-95) the seal shutters
            b.Solid(brick, new Vector3((x0 - 105f) * 0.5f, ch * 0.5f, cz1 - 0.2f), new Vector3(-105f - x0, ch, 0.4f));
            b.Solid(brick, new Vector3((-95f + x1) * 0.5f, ch * 0.5f, cz1 - 0.2f), new Vector3(x1 + 95f, ch, 0.4f));
            b.Solid(brick, new Vector3(-100f, (3.6f + ch) * 0.5f, cz1 - 0.2f), new Vector3(10f, ch - 3.6f, 0.4f));
            CityKit.Text(signs, "TAWE INTERCHANGE  CYFNEWIDFA TAWE", L(-140f, 4.4f, cz1 + 0.05f), Vector3.forward, 0.38f, new Color(0.92f, 0.9f, 0.85f));
            b.Box(panel, new Vector3((x0 + x1) * 0.5f, ch + 0.4f, (cz0 + cz1) * 0.5f), new Vector3(x1 - x0 + 0.6f, 0.8f, cz1 - cz0 + 0.6f));   // roof slab
            b.Box(CityKit.Mat("ceiling"), new Vector3((x0 + x1) * 0.5f, ch - 0.02f, (cz0 + cz1) * 0.5f), new Vector3(x1 - x0, 0.05f, cz1 - cz0), null, true, false);
            b.Solid(panel, new Vector3(x0 + 0.2f, ch * 0.5f, (cz0 + cz1) * 0.5f), new Vector3(0.4f, ch, cz1 - cz0));
            b.Solid(panel, new Vector3(x1 - 0.2f, ch * 0.5f, (cz0 + cz1) * 0.5f), new Vector3(0.4f, ch, cz1 - cz0));
            b.Box(CityKit.Mat("terrazzo", new Color(0.8f, 0.82f, 0.8f)), new Vector3((x0 + x1) * 0.5f, 0.19f, (cz0 + cz1) * 0.5f), new Vector3(x1 - x0 - 1f, 0.02f, cz1 - cz0 - 1f));
            // glass front onto the bays, with doors every 12 m
            var glassF = CityKit.Glass(new Color(0.55f, 0.65f, 0.68f), 0.24f);
            for (float x = x0 + 1f; x < x1 - 1f; x += 3f)
            {
                bool door = Mathf.Repeat(x - x0, 12f) < 3f;
                if (!door) { b.Box(glassF, new Vector3(x + 1.5f, ch * 0.5f, cz0), new Vector3(3f, ch, 0.03f)); b.Col(new Vector3(x + 1.5f, ch * 0.5f, cz0), new Vector3(3f, ch, 0.2f)); }
                b.Box(rail, new Vector3(x, ch * 0.5f, cz0), new Vector3(0.12f, ch, 0.15f));
            }
            // ticket office, cafe counter, rows of seats, the dead departures board
            b.Solid(CityKit.Paint(new Color(0.24f, 0.32f, 0.38f), 0.5f), new Vector3(-150f, 0.6f, -26f), new Vector3(10f, 1.1f, 1.2f));
            b.Box(glassF, new Vector3(-150f, 2.2f, -26f), new Vector3(10f, 2f, 0.03f));
            CityKit.Text(signs, "TICKETS  TOCYNNAU", L(-150f, 3.8f, -26.8f), Vector3.back, 0.35f, new Color(0.92f, 0.9f, 0.85f));
            b.Solid(CityKit.Mat("wood"), new Vector3(-40f, 0.6f, -27f), new Vector3(8f, 1.1f, 1f));
            CityKit.Text(signs, "CAFFI", L(-40f, 3.4f, -27.6f), Vector3.back, 0.45f, new Color(0.95f, 0.85f, 0.6f));
            var seat = CityKit.Paint(new Color(0.2f, 0.36f, 0.45f), 0.55f);
            for (int r = 0; r < 4; r++)
                for (int k = 0; k < 3; k++)
                    b.Solid(seat, new Vector3(-125f + k * 12f + r * 0.2f, 0.45f, -31f - r * 2f), new Vector3(6f, 0.5f, 0.55f));
            b.Box(dark, new Vector3(-95f, 3.4f, -38.7f), new Vector3(6f, 1.3f, 0.2f));
            b.Quad(CityKit.Glow(K2000, 1.4f), new Vector3(-95f, 3.4f, -38.85f), Vector3.back, Vector3.up, 5.6f, 1.0f);
            CityKit.Text(signs, "ALL SERVICES CANCELLED", L(-95f, 3.55f, -38.92f), Vector3.back, 0.22f, new Color(0.15f, 0.05f, 0.0f));
            // exit signs and two failing bulkheads (5000 K)
            var exitMat = CityKit.Glow(ExitGreen, 2.2f);
            foreach (float x in new[] { -170f, -100f, -30f }) b.Box(exitMat, new Vector3(x, ch - 0.4f, cz0 + 0.3f), new Vector3(0.7f, 0.25f, 0.05f));
            var bulk = CityKit.Point(lightsRoot, L(-120f, ch - 0.5f, -30f), K5000, 12f, 10f, false, "InterchangeBulkhead");
            CityKit.Flicker(bulk, 0.95f, 0.35f, 41);

            // ---- the canopy over the bays and the sawtooth stands
            float cy = 6.2f;
            b.Box(CityKit.Paint(new Color(0.72f, 0.74f, 0.76f), 0.55f), new Vector3((x0 + x1) * 0.5f, cy, -50f), new Vector3(x1 - x0 - 4f, 0.35f, 20f));
            b.Box(CityKit.Glass(new Color(0.7f, 0.75f, 0.78f), 0.4f), new Vector3((x0 + x1) * 0.5f, cy + 0.25f, -50f), new Vector3(x1 - x0 - 4f, 0.05f, 20f));
            for (float x = x0 + 8f; x < x1 - 4f; x += 14f)
            {
                b.Cyl(CityKit.Paint(new Color(0.55f, 0.58f, 0.6f), 0.5f, 1f), new Vector3(x, 0.18f, -46f), new Vector3(x, cy, -46f), 0.22f, 12);
                b.Col(new Vector3(x, cy * 0.5f, -46f), new Vector3(0.44f, cy, 0.44f));
            }
            b.Solid(kerb, new Vector3((x0 + x1) * 0.5f, 0.32f, -43f), new Vector3(x1 - x0 - 2f, 0.3f, 6f));     // passenger island
            for (int bay = 0; bay < 10; bay++)
            {
                float bx = x0 + 10f + bay * 15.5f;
                CityKit.Text(signs, ((char)('A' + bay)).ToString(), L(bx, 2.6f, -45.9f), Vector3.back, 0.6f, new Color(0.95f, 0.85f, 0.15f));
                b.Box(yellowPaint, new Vector3(bx, 0.2f, -52f), new Vector3(0.15f, 0.02f, 12f));
            }
            // queue barriers from the evacuation, luggage, the buses that never left
            for (int q = 0; q < 6; q++)
            {
                var p = new Vector3(-150f + q * 9f, 0.48f, -43f);
                b.Box(steel, p + new Vector3(0f, 0.5f, 0f), new Vector3(3.5f, 0.05f, 0.05f));
                b.Box(steel, p + new Vector3(-1.7f, 0.25f, 0f), new Vector3(0.05f, 0.9f, 0.05f));
            }
            for (int i = 0; i < 9; i++) CityKit.Prop(st, "vintage_suitcase", L(-160f + i * 11f + R(-2f, 2f), 0.47f, -43f + R(-2f, 2f)), R(0f, 360f), 1f, true, Chance(0.4f) ? new Vector3(0f, 0f, 90f) : (Vector3?)null);
            Truck("bus", L(-150f, 0.18f, -56f), 0f, null, false);
            Truck("bus", L(-104f, 0.18f, -57f), 4f, null, false);
            Truck("decker", L(-62f, 0.18f, -78f), 128f, new Vector3(0f, 0f, 3f), false);
            CityKit.Fire(fxRoot, L(-60f, 1.2f, -80f), 1.4f, true, 1.2f, 5);
            var poster = CityKit.Decal("posterY", CityKit.FxTex("paper"), new Color(0.96f, 0.86f, 0.3f), 0.25f);
            for (int i = 0; i < 6; i++)
            {
                var p = new Vector3(-176f + i * 27f, 1.8f, cz0 - 0.04f);
                b.Quad(poster, p, Vector3.back, Vector3.up, 0.7f, 1f);
                CityKit.Text(signs, "EVACUATION POINT", L(p.x, 2.05f, cz0 - 0.07f), Vector3.back, 0.075f, new Color(0.06f, 0.05f, 0.05f));
                CityKit.Text(signs, "BRING ID  ONE BAG ONLY", L(p.x, 1.75f, cz0 - 0.07f), Vector3.back, 0.05f, new Color(0.06f, 0.05f, 0.05f));
            }
            var trail = CityKit.Decal("trail", CityKit.FxTex("trail"), Color.white, 0.7f);
            for (int i = 0; i < 6; i++) b.Quad(trail, new Vector3(-120f + i * 6.5f, 0.2f, -62f - i * 1.5f), Vector3.up, new Vector3(1f, 0f, -0.25f), 1.1f, 7f);
            for (int i = 0; i < 3; i++) BodyUnderSheet(b, new Vector3(-140f + i * 30f, 0.18f, -66f + i * 4f), R(0f, 180f));

            // ---- the perimeter: a 3 m wall with steel palisade above, and the four openings the seal closes
            var palisade = CityKit.Paint(new Color(0.2f, 0.27f, 0.22f), 0.45f);
            var wallMat = CityKit.Mat("concrete", new Color(0.72f, 0.7f, 0.66f));
            void Perimeter(Vector3 a, Vector3 c, (float t0, float t1)[] gaps)
            {
                Vector3 d = c - a; float len = d.magnitude; Vector3 dir = d / len;
                var rot = Quaternion.LookRotation(dir);
                float cur = 0f;
                var cuts = new List<(float, float)>(gaps ?? new (float, float)[0]);
                cuts.Add((len, len));
                foreach (var (g0, g1) in cuts)
                {
                    if (g0 - cur > 0.1f)
                    {
                        var m = a + dir * ((cur + g0) * 0.5f);
                        b.Solid(wallMat, m + Vector3.up * 1.5f, new Vector3(0.35f, 3f, g0 - cur), rot);
                        for (float s = cur + 0.15f; s < g0; s += 0.22f)
                            b.Box(palisade, a + dir * s + Vector3.up * 3.6f, new Vector3(0.06f, 1.2f, 0.07f), rot);
                        b.Box(palisade, m + Vector3.up * 3.4f, new Vector3(0.05f, 0.08f, g0 - cur), rot);
                        b.Box(palisade, m + Vector3.up * 3.95f, new Vector3(0.05f, 0.08f, g0 - cur), rot);
                    }
                    cur = g1;
                }
            }
            Perimeter(new Vector3(x0, 0.18f, z0), new Vector3(x0, 0.18f, cz0), new[] { (24f, 40f) });       // west: the Mansel Road gate z -122..-106
            Perimeter(new Vector3(x0, 0.18f, z0), new Vector3(x1, 0.18f, z0), new[] { (76f, 92f) });         // south: the Picton Street gate x -110..-94
            Perimeter(new Vector3(x1, 0.18f, z0), new Vector3(x1, 0.18f, cz0), new[] { (66f, 72f) });        // east: the High Street pedestrian gate z -80..-74
            // ---- the crescendo: CRESCENDO_BusStation, laid out for the integration pass's generic CrescendoEvent (hold E on
            // "Switch", "Shutter" slides down SealDrop metres over N seconds, "ShutterBlock" and "Beacon" are toggled, noise)
            var cres = Node(st, "CRESCENDO_BusStation");
            cres.position = L(-100f, 0.2f, -80f);
            var shutterRoot = Node(cres, "Shutter");        // all four gate panels, raised; lowering this one object seals the station
            var blockRoot = Node(cres, "ShutterBlock");     // the closed gates' collision and navmesh carving (inactive while open)
            var beaconRoot = Node(cres, "Beacon");          // amber beacons and their light (off until the seal is thrown)
            SealGate(cres, shutterRoot, blockRoot, beaconRoot, "West", new Vector3(x0, 0.18f, -114f), Vector3.right, 16f);
            SealGate(cres, shutterRoot, blockRoot, beaconRoot, "South", new Vector3(-102f, 0.18f, z0), Vector3.forward, 16f);
            SealGate(cres, shutterRoot, blockRoot, beaconRoot, "East", new Vector3(x1, 0.18f, -77f), Vector3.left, 6f);
            // the concourse's street doors onto Cambrian Way: a gate frame in front of the opening
            SealGate(cres, shutterRoot, blockRoot, beaconRoot, "North", new Vector3(-100f, 0.18f, cz1 + 0.6f), Vector3.back, 10.4f);
            var beaconLight = CityKit.Point(beaconRoot, L(-100f, 4.2f, -60f), new Color(1f, 0.55f, 0.1f), 60f, 120f, false, "BeaconLight");
            CityKit.Flicker(beaconLight, 0.9f, 2.5f, 7);
            blockRoot.gameObject.SetActive(false);
            beaconRoot.gameObject.SetActive(false);
            // the switch: a yellow control box, a key switch and a red mushroom button by the ticket hall doors
            var panelPos = new Vector3(-92f, 0.18f, -38f);
            b.Box(CityKit.Paint(new Color(0.85f, 0.68f, 0.1f), 0.5f), panelPos + new Vector3(0f, 1.2f, -0.3f), new Vector3(0.8f, 1.1f, 0.35f));
            b.Box(CityKit.Glow(new Color(1f, 0.08f, 0.04f), 3f), panelPos + new Vector3(0f, 1.3f, -0.5f), new Vector3(0.14f, 0.14f, 0.08f));
            b.Box(CityKit.Glow(new Color(1f, 0.55f, 0.1f), 6f), panelPos + new Vector3(0f, 2.3f, -0.25f), new Vector3(0.18f, 0.18f, 0.18f));
            var sw = Node(cres, "Switch");
            sw.position = L(panelPos.x, 1.38f, panelPos.z - 0.3f);
            sw.gameObject.AddComponent<BoxCollider>().size = new Vector3(0.8f, 1.1f, 0.35f);
            CityKit.Text(signs, "SHUTTER CONTROL", L(panelPos.x, 1.9f, panelPos.z - 0.5f), Vector3.back, 0.08f, new Color(0.08f, 0.06f, 0.04f));

            // the safe room after the seal: the holdouts' corner of the concourse
            var safe = Node(st, "SafeZone_BusStation");
            safe.position = L(-170f, 0.2f, -30f);
            for (int i = 0; i < 3; i++)
                b.Solid(CityKit.Paint(new Color(0.3f, 0.34f, 0.26f), 0.2f), new Vector3(-178f + i * 2.4f, 0.48f, -24.5f), new Vector3(0.8f, 0.3f, 2f));
            for (int i = 0; i < 4; i++)
            {
                var crate = new GameObject("SupplyCrate");
                crate.transform.SetParent(safe, false);
                crate.transform.position = L(-168f + i * 1.3f, 0.2f, -24f);
                b.Solid(CityKit.Mat("planks", new Color(0.7f, 0.75f, 0.6f)), new Vector3(-168f + i * 1.3f, 0.6f, -24f), new Vector3(1.1f, 0.8f, 0.8f));
                BuildKit.Container(bc, crate, i % 2 == 0 ? "lt_military" : "lt_kitchen", "Supply Crate", 1, 2, null, 0.2f).GetComponent<BoxCollider>().center = new Vector3(0f, 0.4f, 0f);
            }
            ChalkCross(b, new Vector3(-176f, 1.6f, cz1 - 0.42f), Vector3.back);
            var lantern = CityKit.Point(lightsRoot, L(-172f, 1.4f, -27f), K2700, 9f, 7f, false, "HoldoutLantern");
            b.Box(CityKit.Glow(K2700, 4f), new Vector3(-172f, 1.0f, -27f), new Vector3(0.18f, 0.25f, 0.18f));
            Loot(st, L(-174f, 0.25f, -28f), "lt_police", 0.8f);
            Loot(st, L(-160f, 0.25f, -30f), "lt_clinic", 0.7f);
            Loot(st, L(-120f, 0.25f, -34f), "lt_store", 0.6f);
            b.Flush(st, "Interchange");
            // the two wall gaps a horde climbs in through while the shutters come down
            HordeEntry("wallTop", L(x0 - 1.5f, 0.2f, -70f), L(x0 + 3f, 0.2f, -70f));
            HordeEntry("wallTop", L(-60f, 0.2f, z0 - 1.5f), L(-60f, 0.2f, z0 + 3f));
            HordeEntry("wallTop", L(x1 + 1.5f, 0.2f, -120f), L(x1 - 3f, 0.2f, -120f));
        }

        /// <summary>How far the gate panels drop when the seal is thrown (all four gates share it, so one "Shutter" move closes them).</summary>
        public const float SealDrop = 4.2f;

        /// <summary>
        /// One vertical-lift security gate: a steel guide frame twice the opening's height (static), the corrugated panel
        /// hanging raised in it with its own collider (under "Shutter"), the closed gate's blocker (under "ShutterBlock")
        /// and an amber beacon on each post (under "Beacon").
        /// </summary>
        void SealGate(Transform cres, Transform shutterRoot, Transform blockRoot, Transform beaconRoot, string name, Vector3 centre, Vector3 inward, float width)
        {
            float h = SealDrop;
            var pos = L(centre.x, centre.y, centre.z);
            var rot = Quaternion.LookRotation(inward);
            MeshBatch Local() { var mb = new MeshBatch(pos, Matrix4x4.identity); mb.M = Matrix4x4.TRS(pos, rot, Vector3.one); return mb; }
            // the frame: guide posts, a head beam with hazard stripes, the light the beacons will throw
            var f = Local();
            foreach (int s in new[] { -1, 1 }) f.Solid(steel, new Vector3(s * (width * 0.5f + 0.22f), h + 0.3f, 0f), new Vector3(0.4f, h * 2f + 0.6f, 0.4f));
            f.Box(CityKit.Paint(new Color(0.38f, 0.4f, 0.42f), 0.45f), new Vector3(0f, h * 2f + 0.45f, 0f), new Vector3(width + 0.9f, 0.5f, 0.5f));
            for (int k = 0; k < Mathf.RoundToInt(width / 0.8f); k++)
                f.Box(k % 2 == 0 ? yellowPaint : dark, new Vector3(-width * 0.5f + 0.4f + k * 0.8f, h * 2f + 0.45f, -0.26f), new Vector3(0.8f, 0.3f, 0.02f));
            var frame = f.Flush(cres, "Frame_" + name);
            CityKit.Text(signs, "KEEP CLEAR", pos + rot * new Vector3(0f, 1.6f, -0.24f), -inward, 0.16f, new Color(0.08f, 0.07f, 0.05f));
            // the panel, hanging raised: bottom edge just above the opening
            var p = Local();
            p.Box(CityKit.Mat("shutter"), new Vector3(0f, h + 0.15f + h * 0.5f, 0f), new Vector3(width, h, 0.06f));
            p.Box(steel, new Vector3(0f, h + 0.15f, 0f), new Vector3(width, 0.1f, 0.12f));
            p.Col(new Vector3(0f, h + 0.15f + h * 0.5f, 0f), new Vector3(width, h, 0.2f));
            p.Flush(shutterRoot, name);
            // the closed gate's blocker: collision plus a carving obstacle so the horde paths round a sealed station
            var blk = new GameObject(name);
            blk.transform.SetParent(blockRoot, false);
            blk.transform.SetPositionAndRotation(pos + Vector3.up * (h * 0.5f + 0.15f), rot);
            blk.AddComponent<BoxCollider>().size = new Vector3(width, h, 0.3f);
            var obs = blk.AddComponent<UnityEngine.AI.NavMeshObstacle>();
            obs.carving = true; obs.size = new Vector3(width, h, 0.4f);
            // the beacons
            var bb = Local();
            foreach (int s in new[] { -1, 1 })
                bb.Cyl(CityKit.Glow(new Color(1f, 0.55f, 0.08f), 8f), new Vector3(s * (width * 0.5f + 0.22f), h * 2f + 0.6f, 0f), new Vector3(s * (width * 0.5f + 0.22f), h * 2f + 0.95f, 0f), 0.13f, 10);
            bb.Quad(CityKit.LightPool(new Color(1f, 0.55f, 0.1f), 0.55f), new Vector3(0f, 0.05f, 2.5f), Vector3.up, Vector3.forward, width + 6f, 8f);
            bb.Flush(beaconRoot, name);
        }

        void ChalkCross(MeshBatch b, Vector3 p, Vector3 normal)
        {
            // the survivors' own safe-room mark: a white chalk cross in a circle, not a coloured door
            var chalk = CityKit.Paint(new Color(0.86f, 0.85f, 0.8f), 0.1f);
            var rot = Quaternion.LookRotation(normal);
            b.Box(chalk, p, new Vector3(0.9f, 0.08f, 0.01f), rot * Quaternion.Euler(0f, 0f, 45f));
            b.Box(chalk, p, new Vector3(0.9f, 0.08f, 0.01f), rot * Quaternion.Euler(0f, 0f, -45f));
            for (int k = 0; k < 12; k++)
            {
                float a = k * 30f;
                b.Box(chalk, p + rot * (Quaternion.Euler(0f, 0f, a) * new Vector3(0.55f, 0f, 0f)), new Vector3(0.06f, 0.3f, 0.01f), rot * Quaternion.Euler(0f, 0f, a));
            }
        }

        // ================================================================== Mariners Car Park (the horde's sleep site)
        void BuildCarPark()
        {
            var b = Batch(172f, 80f);
            var cp = Node(root, "MarinersCarPark");
            float x0 = 140f, x1 = 204f, z0 = 40f, z1 = 120f, lh = 3.2f;
            var deck = CityKit.Mat("concreteFloor", new Color(0.8f, 0.8f, 0.8f));
            var conc = CityKit.Mat("concrete", new Color(0.72f, 0.71f, 0.68f));
            b.Solid(deck, new Vector3((x0 + x1) * 0.5f, 0.0f, (z0 + z1) * 0.5f), new Vector3(x1 - x0, 0.36f, z1 - z0));
            for (int lv = 1; lv <= 3; lv++)
            {
                float y = lv * lh;
                b.Solid(deck, new Vector3((x0 + 195f) * 0.5f, y - 0.15f, (z0 + z1) * 0.5f), new Vector3(195f - x0, 0.3f, z1 - z0));
                // landings at each end of the ramp strip
                b.Solid(deck, new Vector3(199.5f, y - 0.15f, lv % 2 == 1 ? 116f : 44f), new Vector3(9f, 0.3f, 8f));
                // parapets: precast panels with a gap below the rail
                foreach (var (c, s) in new[] { (new Vector3((x0 + x1) * 0.5f, y + 0.5f, z0 + 0.15f), new Vector3(x1 - x0, 1f, 0.3f)), (new Vector3((x0 + x1) * 0.5f, y + 0.5f, z1 - 0.15f), new Vector3(x1 - x0, 1f, 0.3f)),
                                               (new Vector3(x0 + 0.15f, y + 0.5f, (z0 + z1) * 0.5f), new Vector3(0.3f, 1f, z1 - z0)), (new Vector3(x1 - 0.15f, y + 0.5f, (z0 + z1) * 0.5f), new Vector3(0.3f, 1f, z1 - z0)) })
                {
                    if (lv == 2 && c.z > 100f && c.x > 150f && c.x < 200f && s.x > 10f) continue;   // the north parapet on level 2 is broken through
                    b.Solid(conc, c, s);
                }
                if (lv == 2)
                {
                    // the broken run of parapet, with a car nose-down through it
                    b.Solid(conc, new Vector3(150f, y + 0.5f, z1 - 0.15f), new Vector3(20f, 1f, 0.3f));
                    b.Solid(conc, new Vector3(194f, y + 0.5f, z1 - 0.15f), new Vector3(20f, 1f, 0.3f));
                    for (int k = 0; k < 6; k++) b.Box(conc, new Vector3(172f + R(-4f, 4f), 0.4f, z1 + R(0.5f, 3f)), new Vector3(R(0.4f, 1.2f), R(0.3f, 0.6f), R(0.4f, 1f)), Quaternion.Euler(R(0, 40), R(0, 90), R(0, 40)));
                }
            }
            // ramps: scissor ramps up the east strip
            for (int lv = 0; lv < 3; lv++)
            {
                float ya = lv * lh, yb = (lv + 1) * lh;
                bool north = lv % 2 == 0;
                float za = north ? 48f : 112f, zb = north ? 112f : 48f;
                float run = Mathf.Abs(zb - za), rise = yb - ya;
                float ang = Mathf.Atan2(rise, run) * Mathf.Rad2Deg;
                var rot = Quaternion.Euler(north ? -ang : ang, 0f, 0f);
                b.Solid(deck, new Vector3(199.5f, (ya + yb) * 0.5f - 0.15f, (za + zb) * 0.5f), new Vector3(8f, 0.3f, Mathf.Sqrt(run * run + rise * rise)), rot);
            }
            // columns
            for (float x = x0 + 4f; x < 195f; x += 9f)
                for (float z = z0 + 14f; z < z1; z += 16f)
                {
                    b.Solid(conc, new Vector3(x, lh * 1.5f, z), new Vector3(0.6f, lh * 3f, 0.6f));
                }
            // bay lines, level signs, a stair tower in the south-west corner
            for (int lv = 0; lv <= 3; lv++)
                for (float x = x0 + 3f; x < 190f; x += 2.6f)
                    foreach (float z in new[] { 46f, 113f })
                        b.Box(linePaint, new Vector3(x, lv * lh + 0.17f + (lv == 0 ? 0.02f : 0f), z), new Vector3(0.1f, 0.02f, 5f));
            b.Solid(conc, new Vector3(x0 - 3f, 7f, z0 + 3f), new Vector3(6f, 14f, 6f));
            // a few deck lights still on the car park's own supply: fittings under each slab and the pool they throw
            var fitting = CityKit.Glow(new Color(0.85f, 0.95f, 1f), 3f);
            for (int lv = 0; lv < 3; lv++)
                foreach (var (fx, fz) in new[] { (152f, 62f), (176f, 94f), (186f, 54f) })
                {
                    if ((lv + (int)fx) % 3 == 0) continue;
                    b.Box(fitting, new Vector3(fx, (lv + 1) * lh - 0.35f, fz), new Vector3(1.3f, 0.06f, 0.2f));
                    b.Quad(CityKit.LightPool(new Color(0.8f, 0.9f, 1f), 0.45f), new Vector3(fx, lv * lh + (lv == 0 ? 0.2f : 0.02f), fz), Vector3.up, Vector3.forward, 9f, 9f);
                }
            CityKit.Text(signs, "MARINERS CAR PARK", L(x0 - 0.3f, 11f, 80f), Vector3.left, 1.1f, new Color(0.92f, 0.9f, 0.85f));
            CityKit.Text(signs, "P", L(x0 - 0.3f, 8.5f, 80f), Vector3.left, 2f, new Color(0.2f, 0.4f, 0.9f));
            b.Flush(cp, "CarPark");
            // cars on every deck, nobody came back for them
            for (int lv = 0; lv <= 3; lv++)
                for (int k = 0; k < (lv == 3 ? 2 : 3); k++)
                {
                    float x = x0 + 5f + k * 10.4f + R(-1f, 1f);
                    bool northRow = Chance(0.5f);
                    PlaceCar(Chance(0.25f) ? Pick(Burnt) : Chance(0.6f) ? Pick(Wrecks) : Pick(Worn), L(x, lv * lh + (lv == 0 ? 0.18f : 0.0f), northRow ? 113f : 46f), northRow ? 180f + R(-6f, 6f) : R(-6f, 6f), cp);
                }
            PlaceCar("Car_W124_3_Wreck", L(172f, 2 * lh - 0.6f, z1 + 1.2f), 0f, cp, new Vector3(38f, 0f, 6f));
            CityKit.Fire(fxRoot, L(160f, 3.4f, 52f), 0.9f, false, 1f, 9);
            var sleep = Node(cp, "HordeSleepSite");
            sleep.position = L(170f, 3.2f, 80f);
            Loot(cp, L(150f, 3.3f, 80f), "lt_car", 0.6f);
            Loot(cp, L(185f, 6.5f, 70f), "lt_car", 0.6f);
            Loot(cp, L(160f, 9.7f, 95f), "lt_military", 0.4f);
        }

        // ================================================================== Owain Square and the Harbourlight Hotel
        void BuildSquareAndHotel()
        {
            var b = Batch(0f, -270f);
            var sq = Node(root, "OwainSquare");
            float x0 = -124f, x1 = 124f, z0 = -372f, z1 = -165.5f;
            Slab(b, x0, z0, x1, z1, plaza);
            b.ResetFrame();
            // buildings round the square: a row on each side facing in, a row along the back
            Strip(b, -364f, -172f, -104f, 2, 14f, 1f, true);
            Strip(b, -364f, -172f, 104f, 3, 14f, 1f, true);
            b.ResetFrame();
            // the fountain: still running, and red
            var stone = CityKit.Mat("stone", new Color(0.78f, 0.76f, 0.72f));
            b.Cyl(stone, new Vector3(0f, 0.15f, -232f), new Vector3(0f, 0.75f, -232f), 7f, 40);
            b.Col(new Vector3(0f, 0.45f, -232f), new Vector3(12f, 0.6f, 12f));
            b.Cyl(CityKit.Paint(new Color(0.22f, 0.07f, 0.06f), 0.96f), new Vector3(0f, 0.6f, -232f), new Vector3(0f, 0.68f, -232f), 6.6f, 40);
            b.Cyl(stone, new Vector3(0f, 0.6f, -232f), new Vector3(0f, 2.4f, -232f), 0.7f, 20);
            b.Cyl(stone, new Vector3(0f, 2.3f, -232f), new Vector3(0f, 2.6f, -232f), 2.2f, 28);
            // the castle wall: a ruined curtain wall and a drum tower on the west side
            var castle = CityKit.Mat("stone", new Color(0.62f, 0.62f, 0.6f));
            for (int i = 0; i < 12; i++)
            {
                float z = -198f - i * 5f;
                float h = 6f + Mathf.PerlinNoise(i * 0.7f, 2f) * 3f - (i > 9 ? 3f : 0f);
                b.Solid(castle, new Vector3(-86f, h * 0.5f, z), new Vector3(2.4f, h, 5.05f));
                if (i % 2 == 0) b.Box(castle, new Vector3(-86f, h + 0.5f, z - 1.2f), new Vector3(2.4f, 1f, 1.6f));
            }
            b.Cyl(castle, new Vector3(-86f, 0.15f, -263f), new Vector3(-86f, 11f, -263f), 4.2f, 24);
            b.Col(new Vector3(-86f, 5.5f, -263f), new Vector3(8f, 11f, 8f));
            // the evacuation assembly point: tents, stretchers, body bags under sheets, barriers
            var canvas = CityKit.Mat("carpet", new Color(0.5f, 0.58f, 0.45f));
            for (int i = 0; i < 3; i++)
            {
                var p = new Vector3(40f + i * 13f, 0.15f, -215f);
                b.Solid(canvas, p + new Vector3(0f, 1.4f, 0f), new Vector3(8f, 2.8f, 6f));
                b.Box(canvas, p + new Vector3(0f, 3.05f, 0f), new Vector3(8.2f, 0.5f, 4f));
                b.Quad(CityKit.Paint(new Color(0.75f, 0.12f, 0.1f), 0.3f), p + new Vector3(0f, 2.1f, -3.02f), Vector3.back, Vector3.up, 1.2f, 1.2f);
            }
            for (int i = 0; i < 8; i++) BodyUnderSheet(b, new Vector3(36f + (i % 4) * 3f, 0.15f, -226f - (i / 4) * 3f), 90f + R(-8f, 8f));
            CityKit.Text(signs, "ASSEMBLY POINT  MAN YMGYNNULL", L(53f, 3.6f, -211.9f), Vector3.forward, 0.32f, new Color(0.92f, 0.9f, 0.86f));
            Loot(sq, L(41f, 0.2f, -217f), "lt_clinic", 0.8f);
            Loot(sq, L(54f, 0.2f, -217f), "lt_clinic", 0.7f);
            Loot(sq, L(67f, 0.2f, -217f), "lt_military", 0.6f);
            b.Flush(sq, "Square");
            Truck("ambulance", L(-20f, 0.15f, -205f), 160f);
            Truck("fire", L(25f, 0.15f, -292f), 75f);
            PlaceCar(Pick(Burnt), L(-30f, 0.15f, -280f), 40f);
            BuildHotel();
        }

        void BuildHotel()
        {
            var ht = Node(root, "Landmark_HarbourlightHotel");
            var b = Batch(0f, -322f);
            var podium = CityKit.Mat("stone", new Color(0.86f, 0.84f, 0.8f));
            var clad = CityKit.Mat("concrete", new Color(0.62f, 0.63f, 0.64f));
            float px0 = -22f, px1 = 22f, pz0 = -337f, pz1 = -307f, ph = 6f;
            float tx0 = -15f, tx1 = 15f, tz0 = -332f, tz1 = -312f, st = 3.2f;
            const int floors = 26;
            float top = ph + floors * st;
            // ---- podium: lobby and bar behind a glass front onto the square
            b.Box(CityKit.Mat("terrazzo", new Color(0.92f, 0.9f, 0.86f)), new Vector3(0f, 0.17f, (pz0 + pz1) * 0.5f), new Vector3(px1 - px0, 0.04f, pz1 - pz0));
            b.Solid(podium, new Vector3(px0 + 0.2f, ph * 0.5f, (pz0 + pz1) * 0.5f), new Vector3(0.4f, ph, pz1 - pz0));
            b.Solid(podium, new Vector3(px1 - 0.2f, ph * 0.5f, (pz0 + pz1) * 0.5f), new Vector3(0.4f, ph, pz1 - pz0));
            b.Solid(podium, new Vector3(0f, ph * 0.5f, pz0 + 0.2f), new Vector3(px1 - px0, ph, 0.4f));
            var gl = CityKit.Glass(new Color(0.5f, 0.55f, 0.55f), 0.25f);
            for (float x = px0 + 1f; x < px1 - 1f; x += 3f)
            {
                bool door = Mathf.Abs(x + 1.5f) < 3f;
                if (!door && !(Chance(0.3f))) { b.Box(gl, new Vector3(x + 1.5f, ph * 0.5f, pz1 - 0.2f), new Vector3(3f, ph, 0.03f)); b.Col(new Vector3(x + 1.5f, ph * 0.5f, pz1 - 0.2f), new Vector3(3f, ph, 0.2f)); }
                b.Box(rail, new Vector3(x, ph * 0.5f, pz1 - 0.2f), new Vector3(0.15f, ph, 0.18f));
            }
            // podium roof round the tower (the tower's own floors stand inside it)
            b.Solid(podium, new Vector3(0f, ph + 0.4f, (tz1 + pz1 + 0.2f) * 0.5f), new Vector3(px1 - px0 + 0.4f, 0.8f, pz1 + 0.2f - tz1));
            b.Solid(podium, new Vector3(0f, ph + 0.4f, (pz0 - 0.2f + tz0) * 0.5f), new Vector3(px1 - px0 + 0.4f, 0.8f, tz0 - pz0 + 0.2f));
            b.Solid(podium, new Vector3((px0 - 0.2f + tx0) * 0.5f, ph + 0.4f, (tz0 + tz1) * 0.5f), new Vector3(tx0 - px0 + 0.2f, 0.8f, tz1 - tz0));
            b.Solid(podium, new Vector3((tx1 + px1 + 0.2f) * 0.5f, ph + 0.4f, (tz0 + tz1) * 0.5f), new Vector3(px1 + 0.2f - tx1, 0.8f, tz1 - tz0));
            b.Box(CityKit.Mat("ceiling"), new Vector3((px0 + 0.4f + 9f) * 0.5f, ph - 0.2f, (pz0 + pz1) * 0.5f), new Vector3(9f - px0 - 0.4f, 0.04f, pz1 - pz0 - 0.8f), null, true, false);
            b.Box(CityKit.Mat("ceiling"), new Vector3((15f + px1 - 0.4f) * 0.5f, ph - 0.2f, (pz0 + pz1) * 0.5f), new Vector3(px1 - 0.4f - 15f, 0.04f, pz1 - pz0 - 0.8f), null, true, false);
            // the entrance canopy and the hotel's name
            b.Box(rail, new Vector3(0f, 4.2f, pz1 + 2.5f), new Vector3(12f, 0.3f, 5f));
            foreach (int s in new[] { -1, 1 }) b.Solid(rail, new Vector3(s * 5.6f, 2.1f, pz1 + 4.6f), new Vector3(0.2f, 4.2f, 0.2f));
            CityKit.Text(signs, "HARBOURLIGHT HOTEL", L(0f, 4.75f, pz1 + 5.02f), Vector3.forward, 0.45f, new Color(0.95f, 0.88f, 0.7f));
            // lobby: reception, sofas, the bar along the east wall
            b.Solid(CityKit.Mat("wood", new Color(0.55f, 0.42f, 0.32f)), new Vector3(-10f, 0.65f, -330f), new Vector3(8f, 1.1f, 1.2f));
            b.Box(CityKit.Mat("stone", new Color(0.3f, 0.3f, 0.32f)), new Vector3(-10f, 1.24f, -330f), new Vector3(8.3f, 0.06f, 1.4f));
            CityKit.Text(signs, "RECEPTION  DERBYNFA", L(-10f, 3.8f, pz0 + 0.42f), Vector3.forward, 0.32f, new Color(0.85f, 0.75f, 0.5f));
            CityKit.Prop(ht, "Sofa_01", L(-8f, 0.19f, -318f), 180f);
            CityKit.Prop(ht, "Sofa_01", L(-12f, 0.19f, -322f), 90f, 1f, true, new Vector3(0f, 0f, 85f));
            CityKit.Prop(ht, "ArmChair_01", L(-5f, 0.19f, -321f), 230f);
            CityKit.Prop(ht, "ArmChair_01", L(-14f, 0.19f, -316f), 140f);
            b.Solid(CityKit.Mat("wood", new Color(0.4f, 0.28f, 0.2f)), new Vector3(17.5f, 0.6f, -322f), new Vector3(1.2f, 1.1f, 14f));     // bar counter
            b.Box(CityKit.Mat("stone", new Color(0.22f, 0.22f, 0.24f)), new Vector3(17.5f, 1.18f, -322f), new Vector3(1.4f, 0.06f, 14.2f));
            b.Box(CityKit.Mat("wood", new Color(0.35f, 0.25f, 0.18f)), new Vector3(21f, 1.8f, -322f), new Vector3(0.5f, 2.6f, 13f));     // back bar
            b.Quad(CityKit.Glow(new Color(1f, 0.6f, 0.3f), 1.3f), new Vector3(20.74f, 2f, -322f), Vector3.left, Vector3.up, 12f, 1.6f);
            for (int i = 0; i < 18; i++) b.Box(CityKit.Glass(Pick(new[] { new Color(0.3f, 0.5f, 0.25f), new Color(0.6f, 0.35f, 0.12f), new Color(0.7f, 0.7f, 0.72f) }), 0.6f, 0.9f), new Vector3(20.6f, 2.3f + (i % 2) * 0.55f, -328f + i * 0.7f), new Vector3(0.08f, 0.3f, 0.08f));
            for (int i = 0; i < 6; i++) CityKit.Prop(ht, "bar_chair_round_01", L(16.2f, 0.19f, -327f + i * 2f), R(0f, 360f), 1f, true, Chance(0.3f) ? new Vector3(80f, 0f, 0f) : (Vector3?)null);
            CityKit.Text(signs, "THE LIGHTHOUSE BAR", L(21.15f, 3.6f, -322f), Vector3.left, 0.35f, new Color(0.95f, 0.8f, 0.55f));
            for (int i = 0; i < 4; i++) CityKit.Prop(ht, "vintage_suitcase", L(-4f + i * 1.1f, 0.19f, -326f + R(-1f, 1f)), R(0f, 360f));
            Loot(ht, L(-10f, 1.3f, -330f), "lt_store", 0.7f);
            Loot(ht, L(17.5f, 1.25f, -320f), "lt_kitchen", 0.7f);
            Loot(ht, L(19.5f, 0.25f, -326f), "lt_kitchen", 0.6f);
            // sprinkler water on the floor, a fallen ceiling
            var puddle = CityKit.Decal("puddle", CityKit.FxTex("puddle"), Color.white, 0.97f);
            for (int i = 0; i < 5; i++) b.Quad(puddle, new Vector3(R(-18f, 14f), 0.2f, R(-334f, -310f)), Vector3.up, Vector3.forward, R(2f, 4f), R(2f, 4f));
            for (int i = 0; i < 8; i++) b.Box(CityKit.Mat("ceiling"), new Vector3(R(-16f, 12f), 0.22f, R(-332f, -312f)), new Vector3(0.6f, 0.03f, 0.6f), Quaternion.Euler(R(-8f, 8f), R(0, 90), R(-8f, 8f)));
            CityKit.Point(lightsRoot, L(-6f, 4.5f, -320f), K5000, 16f, 12f, false, "LobbyEmergency");
            

            // ---- the stair core at the east end, ground to the second floor
            float cx0 = 9f, landX = 13.5f;
            StairFlight(b, new Vector3(cx0 + 0.2f, 0.19f, -330.6f), new Vector3(landX, ph * 0.5f + 0.1f, -330.6f), 2.2f);
            b.Solid(clad, new Vector3(14.25f, ph * 0.5f - 0.05f, -329f), new Vector3(1.5f, 0.3f, 5.2f));
            StairFlight(b, new Vector3(landX, ph * 0.5f + 0.1f, -327.6f), new Vector3(cx0 + 0.2f, ph + 0.15f, -327.6f), 2.2f);
            StairFlight(b, new Vector3(cx0 + 0.2f, ph + 0.15f, -330.6f), new Vector3(landX, ph + st * 0.5f + 0.1f, -330.6f), 2.2f);
            b.Solid(clad, new Vector3(14.25f, ph + st * 0.5f - 0.05f, -329f), new Vector3(1.5f, 0.3f, 5.2f));
            StairFlight(b, new Vector3(landX, ph + st * 0.5f + 0.1f, -327.6f), new Vector3(cx0 + 0.2f, ph + st + 0.15f, -327.6f), 2.2f);
            b.Solid(clad, new Vector3(12f, 3f, -329f), new Vector3(3f, 6f, 0.2f));    // the stair's spine wall between the flights

            // ---- floors 1 and 2: a corridor between rooms, doors kicked in
            for (int f = 0; f < 2; f++)
            {
                float y = ph + f * st;
                b.Solid(clad, new Vector3(-3f, y - 0.0f, (tz0 + tz1) * 0.5f), new Vector3(24f, 0.3f, tz1 - tz0));    // floor slab (the stair core stays open)
                // (the carpet set stayed black under the emergency lights in the third build's photos: worn boards instead)
                b.Box(CityKit.Mat("wood", new Color(0.7f, 0.5f, 0.42f)), new Vector3(-3f, y + 0.16f, -322f), new Vector3(24f, 0.02f, 2.2f));
                b.Box(CityKit.Mat("wood"), new Vector3(-3f, y + 0.16f, -317f), new Vector3(24f, 0.02f, 7.6f));
                b.Box(CityKit.Mat("wood"), new Vector3(-3f, y + 0.16f, -327f), new Vector3(24f, 0.02f, 7.6f));
                b.Box(CityKit.Mat("ceiling"), new Vector3(0f, y + st - 0.17f, (tz0 + tz1) * 0.5f), new Vector3(tx1 - tx0, 0.04f, tz1 - tz0), null, true, false);
                var wp = CityKit.Mat("wallpaper", new Color(0.85f, 0.8f, 0.7f));
                for (float x = tx0; x < 9f; x += 4.8f)
                {
                    foreach (int side in new[] { -1, 1 })
                    {
                        float wz = -322f + side * 1.1f;
                        // corridor wall with a doorway into each room
                        b.Solid(wp, new Vector3(x + 1.6f, y + st * 0.5f, wz), new Vector3(3.2f, st, 0.15f));
                        b.Solid(wp, new Vector3(x + 4.5f, y + st * 0.5f, wz), new Vector3(0.6f, st, 0.15f));
                        b.Solid(wp, new Vector3(x + 3.7f, y + 2.6f, wz), new Vector3(1f, st - 2.4f, 0.15f));
                        b.Box(CityKit.Mat("wood", new Color(0.5f, 0.38f, 0.28f)), new Vector3(x + 3.7f + 0.3f, y + 1.2f, wz + side * 0.5f), new Vector3(0.9f, 2.1f, 0.05f), Quaternion.Euler(0f, side * 70f, 0f));
                        // party wall between rooms
                        b.Solid(wp, new Vector3(x, y + st * 0.5f, -322f + side * 5.5f), new Vector3(0.15f, st, 8.6f));
                        // the room: a bed, a wardrobe, the bathroom pod
                        float rz = -322f + side * 5.5f;
                        b.Solid(CityKit.Paint(new Color(0.8f, 0.78f, 0.72f), 0.2f), new Vector3(x + 2.4f, y + 0.45f, rz + side * 1.2f), new Vector3(1.8f, 0.5f, 2.1f));
                        b.Box(CityKit.Paint(Pick(new[] { new Color(0.5f, 0.2f, 0.2f), new Color(0.3f, 0.35f, 0.45f), new Color(0.55f, 0.5f, 0.4f) }), 0.15f), new Vector3(x + 2.4f, y + 0.75f, rz + side * 1.4f), new Vector3(1.85f, 0.1f, 1.6f));
                        b.Solid(CityKit.Mat("tilesWhite"), new Vector3(x + 1.2f, y + 1.2f, -322f + side * 2.8f), new Vector3(2.2f, 2.4f, 2.4f));
                        if (Chance(0.5f)) Loot(ht, L(x + 3.5f, y + 0.2f, rz), Chance(0.5f) ? "lt_house" : "lt_clinic", 0.55f);
                        if (Chance(0.3f)) BodyUnderSheet(b, new Vector3(x + 2.4f, y + 0.16f, -322f), 90f);
                    }
                }
                // a fire door at each end, emergency lighting
                b.Box(CityKit.Glow(ExitGreen, 2f), new Vector3(-14.3f, y + 2.6f, -322f), new Vector3(0.05f, 0.22f, 0.6f));
            }
            CityKit.Point(lightsRoot, L(-4f, ph + st - 0.6f, -322f), K5000, 14f, 8f, false, "HotelCorridorEmergency");

            // ---- the tower: 26 floors of glass and cladding, a solid core above the second floor
            float t3 = ph + 2f * st;
            b.Box(clad, new Vector3(0f, (t3 + top) * 0.5f, (tz0 + tz1) * 0.5f), new Vector3(tx1 - tx0 - 0.6f, top - t3, tz1 - tz0 - 0.6f), null, false, false);
            b.Col(new Vector3(0f, (t3 + top) * 0.5f, (tz0 + tz1) * 0.5f), new Vector3(tx1 - tx0, top - t3, tz1 - tz0));
            // floors 1-2 outer walls with windows
            for (int f = 0; f < 2; f++)
            {
                float y = ph + f * st;
                TowerFloor(b, y, st, tx0, tx1, tz0, tz1, clad, false, true);
            }
            for (int f = 2; f < floors; f++)
            {
                float y = ph + f * st;
                bool burning = f >= 13 && f <= 19;
                TowerFloor(b, y, st, tx0, tx1, tz0, tz1, clad, burning, false);
            }
            // the crown: a plant storey, the name facing the city, an aircraft warning lamp
            b.Box(clad, new Vector3(0f, top + 2f, (tz0 + tz1) * 0.5f), new Vector3(tx1 - tx0 + 0.4f, 4f, tz1 - tz0 + 0.4f));
            b.Box(CityKit.Glow(new Color(1f, 0.05f, 0.03f), 8f), new Vector3(0f, top + 4.6f, (tz0 + tz1) * 0.5f), new Vector3(0.5f, 0.5f, 0.5f));
            b.Cyl(steel, new Vector3(0f, top + 4f, (tz0 + tz1) * 0.5f), new Vector3(0f, top + 4.4f, (tz0 + tz1) * 0.5f), 0.1f, 6);
            CityKit.Text(signs, "HARBOURLIGHT", L(0f, top + 2f, tz1 + 0.25f), Vector3.forward, 2.3f, new Color(0.85f, 0.55f, 0.25f), "Sign_Harbourlight_North");
            var soot = CityKit.Decal("soot", CityKit.FxTex("soot"), Color.white, 0.1f);
            for (int s = 0; s < 4; s++)
                for (int k = 0; k < 3; k++)
                {
                    // soot climbing the facade above the burning floors
                    float y = ph + 20f * st + k * 3f;
                    if (s == 0) b.Quad(soot, new Vector3(-10f + k * 9f, y, tz1 + 0.12f), Vector3.forward, Vector3.up, 9f, 12f);
                    if (s == 1) b.Quad(soot, new Vector3(-10f + k * 9f, y, tz0 - 0.12f), Vector3.back, Vector3.up, 9f, 12f);
                    if (s == 2 && k < 2) b.Quad(soot, new Vector3(tx1 + 0.12f, y, -327f + k * 9f), Vector3.right, Vector3.up, 9f, 12f);
                    if (s == 3 && k < 2) b.Quad(soot, new Vector3(tx0 - 0.12f, y, -327f + k * 9f), Vector3.left, Vector3.up, 9f, 12f);
                }
            // fire light spilling over the cladding round the burning floors (additive glow cards, one per face)
            {
                var glowMat = CityKit.LightPool(new Color(1f, 0.42f, 0.1f), 0.75f);
                float gy = ph + 16f * st, gh = 32f;
                b.Quad(glowMat, new Vector3(0f, gy, tz1 + 0.2f), Vector3.forward, Vector3.up, 40f, gh);
                b.Quad(glowMat, new Vector3(0f, gy, tz0 - 0.2f), Vector3.back, Vector3.up, 40f, gh);
                b.Quad(glowMat, new Vector3(tx1 + 0.2f, gy, -322f), Vector3.right, Vector3.up, 30f, gh);
                b.Quad(glowMat, new Vector3(tx0 - 0.2f, gy, -322f), Vector3.left, Vector3.up, 30f, gh);
                // and the orange the fire throws on the square below
                b.Quad(CityKit.LightPool(new Color(1f, 0.45f, 0.12f), 0.35f), new Vector3(0f, 0.2f, -275f), Vector3.up, Vector3.forward, 120f, 70f);
            }
            var tower = b.Flush(ht, "Tower");
            // flames out of the burning floors, four big fire lights high on the tower (the section's key light), the plume
            for (int k = 0; k < 4; k++)
            {
                float y = ph + (14 + k * 1.7f) * st;
                Vector3 pos; float yaw; Vector3 box;
                switch (k)
                {
                    case 0: pos = L(-4f, y, tz1 + 0.6f); yaw = 0f; box = new Vector3(18f, 0f, 1f); break;
                    case 1: pos = L(tx1 + 0.6f, y, -322f); yaw = 90f; box = new Vector3(12f, 0f, 1f); break;
                    case 2: pos = L(3f, y, tz0 - 0.6f); yaw = 0f; box = new Vector3(18f, 0f, 1f); break;
                    default: pos = L(tx0 - 0.6f, y, -322f); yaw = 90f; box = new Vector3(12f, 0f, 1f); break;
                }
                CityKit.Fire(fxRoot, pos, 4.5f, false, 0f, 100 + k, box, yaw);
            }
            foreach (var (lx, ly, lz) in new[] { (0f, 0.55f, tz1 + 6f), (tx1 + 6f, 0.62f, -322f), (0f, 0.7f, tz0 - 6f), (tx0 - 6f, 0.5f, -322f) })
            {
                var l = CityKit.Point(lightsRoot, L(lx, ph + floors * st * ly, lz), K1900, 200f, 2600f, lx == 0f && lz > tz1, "TowerFireLight");
                CityKit.Flicker(l, 0.4f, 0.8f, (int)(lx * 7 + lz));
            }
            CityKit.SmokePlume(fxRoot, L(0f, top + 4f, -322f), 2.6f);
            CityKit.SmokePlume(fxRoot, L(-6f, ph + 19f * st, tz1 + 2f), 1.6f);
            Loot(ht, L(12f, ph + 0.3f, -318f), "lt_store", 0.5f);
        }

        /// <summary>One storey of the tower's facade: glass bands between cladding, some windows burning, some blown out.</summary>
        void TowerFloor(MeshBatch b, float y, float st, float x0, float x1, float z0, float z1, Material clad, bool burning, bool open)
        {
            float sill = 0.9f, wh = 1.9f;
            // spandrel band and the band over the windows
            foreach (var (c, s) in new[] { (new Vector3((x0 + x1) * 0.5f, y + sill * 0.5f, z1 - 0.15f), new Vector3(x1 - x0, sill, 0.3f)), (new Vector3((x0 + x1) * 0.5f, y + sill * 0.5f, z0 + 0.15f), new Vector3(x1 - x0, sill, 0.3f)),
                                           (new Vector3(x0 + 0.15f, y + sill * 0.5f, (z0 + z1) * 0.5f), new Vector3(0.3f, sill, z1 - z0)), (new Vector3(x1 - 0.15f, y + sill * 0.5f, (z0 + z1) * 0.5f), new Vector3(0.3f, sill, z1 - z0)) })
            {
                if (open) b.Solid(clad, c, s); else b.Box(clad, c, s);
                var up = c + Vector3.up * (sill * 0.5f + wh + (st - sill - wh) * 0.5f);
                var us = new Vector3(s.x, st - sill - wh, s.z);
                if (open) b.Solid(clad, up, us); else b.Box(clad, up, us);
            }
            // windows: 2 m bays with mullions
            // deep orange, not yellow-white: at 6x the 1900 K swatch went through the tonemapper as cream
            var fire = CityKit.Glow(new Color(1f, 0.32f, 0.04f), 5.5f);
            var fireDim = CityKit.Glow(new Color(0.9f, 0.2f, 0.03f), 2.8f);
            float yc = y + sill + wh * 0.5f;
            void Bay(Vector3 c, Vector3 n, float w)
            {
                Material m;
                if (burning) m = Chance(0.7f) ? fire : Chance(0.5f) ? fireDim : brokenGlass;
                else m = Chance(0.12f) ? brokenGlass : Chance(0.06f) ? CityKit.Glow(K2700, 1.2f) : darkGlass;
                b.Quad(m, c, n, Vector3.up, w - 0.12f, wh);
                b.Box(metalDark, c - n * 0.02f + Vector3.right * 0f, new Vector3(Mathf.Abs(n.x) > 0.5f ? 0.1f : 0.1f, wh, Mathf.Abs(n.x) > 0.5f ? 0.1f : 0.1f));
            }
            for (float x = x0 + 1f; x < x1 - 0.5f; x += 2f)
            {
                Bay(new Vector3(x, yc, z1 - 0.1f), Vector3.forward, 2f);
                Bay(new Vector3(x, yc, z0 + 0.1f), Vector3.back, 2f);
                if (open) { b.Col(new Vector3(x, yc, z1 - 0.15f), new Vector3(2f, wh, 0.2f)); b.Col(new Vector3(x, yc, z0 + 0.15f), new Vector3(2f, wh, 0.2f)); }
            }
            for (float z = z0 + 1f; z < z1 - 0.5f; z += 2f)
            {
                Bay(new Vector3(x1 - 0.1f, yc, z), Vector3.right, 2f);
                Bay(new Vector3(x0 + 0.1f, yc, z), Vector3.left, 2f);
                if (open) { b.Col(new Vector3(x1 - 0.15f, yc, z), new Vector3(0.2f, wh, 2f)); b.Col(new Vector3(x0 + 0.15f, yc, z), new Vector3(0.2f, wh, 2f)); }
            }
            // a slab edge between storeys, read from a distance as the tower's horizontal lines
            b.Box(CityKit.Mat("concrete", new Color(0.5f, 0.5f, 0.5f)), new Vector3((x0 + x1) * 0.5f, y + 0.05f, (z0 + z1) * 0.5f), new Vector3(x1 - x0 + 0.3f, 0.12f, z1 - z0 + 0.3f), null, false, false);
        }

        /// <summary>A straight flight of steps from a to b (b higher), with a ramp collider under it.</summary>
        void StairFlight(MeshBatch b, Vector3 a, Vector3 c, float width)
        {
            var stepMat = CityKit.Mat("concreteFloor", new Color(0.75f, 0.75f, 0.75f));
            float rise = c.y - a.y;
            int n = Mathf.Max(2, Mathf.RoundToInt(rise / 0.18f));
            Vector3 run = new Vector3(c.x - a.x, 0f, c.z - a.z);
            for (int i = 0; i < n; i++)
            {
                float t0 = i / (float)n, t1 = (i + 1) / (float)n;
                var p = a + run * ((t0 + t1) * 0.5f);
                float h = rise * t1;
                b.Box(stepMat, new Vector3(p.x, a.y + h * 0.5f, p.z), Mathf.Abs(run.x) > Mathf.Abs(run.z) ? new Vector3(run.magnitude / n + 0.01f, h, width) : new Vector3(width, h, run.magnitude / n + 0.01f));
            }
            float len = Mathf.Sqrt(run.sqrMagnitude + rise * rise);
            var dir = new Vector3(run.x, rise, run.z).normalized;
            var rot = Quaternion.LookRotation(dir, Vector3.Cross(Vector3.Cross(dir, Vector3.up), dir));
            b.Col((a + c) * 0.5f, new Vector3(width, 0.15f, len), rot);
        }

        // ================================================================== the checkpoint on High Street (north)
        void BuildCheckpoint()
        {
            var cp = Node(root, "CambrianWayCheckpoint");
            var b = Batch(0f, 262f);
            float zc = 262f;
            // a chicane of jersey barriers and sandbag walls across High Street, Heras fencing on the pavements
            for (int i = 0; i < 5; i++)
            {
                float x = -6f + i * 3f;
                if (i == 2) continue;   // the gap the crowd broke through
                BlenderProp(cp, "Barrier_Jersey", L(x, 0.03f, zc + 6f), 0f);
            }
            for (int i = 0; i < 4; i++) BlenderProp(cp, "Barrier_Jersey", L(-4.5f + i * 3f, 0.03f, zc - 6f), i == 3 ? 35f : 0f);
            // (the army took the cleared plot on the west side of the street: Reserve(-60, 232, -6, 292) in BuildStreets)
            foreach (float x in new[] { -7.6f, 7.6f }) for (int k = 0; k < 3; k++) BlenderProp(cp, "Sandbag_Wall", L(x, 0.15f, zc - 4f + k * 2.4f), 90f);
            for (int k = 0; k < 6; k++)
            {
                if (k != 2 && k != 3) BlenderProp(cp, "Fence_Heras", L(9.6f, 0.15f, zc - 9f + k * 3.5f), 90f);
                BlenderProp(cp, "Fence_Heras", L(-40f + k * 3.5f, 0.15f, zc + 22f), 0f);
            }
            BlenderProp(cp, "Fence_Heras", L(8.5f, 0.15f, zc - 1f), 0f, new Vector3(0f, 0f, 85f));     // pushed flat
            BlenderProp(cp, "Razor_Wire", L(-8.5f, 0.15f, zc + 12f), 90f);
            BlenderProp(cp, "Razor_Wire", L(8.5f, 0.15f, zc + 12f), 90f);
            for (int i = 0; i < 6; i++) BlenderProp(cp, "Traffic_Cone", L(R(-7f, 7f), 0.03f, zc + R(8f, 14f)), R(0f, 360f), Chance(0.4f) ? new Vector3(90f, 0f, 0f) : (Vector3?)null);
            BlenderProp(cp, "Sign_RoadClosed", L(-3f, 0.03f, zc + 15f), 180f);
            // the army's vehicles: one across the road, one on its side
            Truck("army", L(5f, 0.03f, zc + 2f), 100f);
            Truck("army", L(-24f, 1.2f, zc - 14f), 20f, new Vector3(0f, 0f, 82f));
            CityKit.Fire(fxRoot, L(-24f, 0.8f, zc - 14f), 1.2f, false, 1.2f, 31);
            // command tent, floodlight towers, a scaffold watchtower, ammo crates
            var canvas = CityKit.Mat("carpet", new Color(0.45f, 0.5f, 0.36f));
            b.Solid(canvas, new Vector3(-30f, 1.65f, zc + 2f), new Vector3(5f, 3f, 8f));
            b.Box(canvas, new Vector3(-30f, 3.35f, zc + 2f), new Vector3(3.5f, 0.5f, 8.2f));
            b.Solid(canvas, new Vector3(-42f, 1.65f, zc + 8f), new Vector3(6f, 3f, 5f));
            b.Box(canvas, new Vector3(-42f, 3.35f, zc + 8f), new Vector3(6.2f, 0.5f, 3.5f));
            foreach (var (x, z, yaw) in new[] { (-14f, zc + 10f, 200f), (8.6f, zc - 10f, 20f) })
            {
                var pole = new Vector3(x, 0.15f, z);
                b.Cyl(steel, pole, pole + Vector3.up * 6f, 0.09f, 8);
                for (int s = 0; s < 3; s++)
                {
                    float a = s * 120f * Mathf.Deg2Rad;
                    b.Cyl(steel, pole + Vector3.up * 2.5f, pole + new Vector3(Mathf.Cos(a) * 1.4f, 0f, Mathf.Sin(a) * 1.4f), 0.04f, 6, false);
                }
                CityKit.Prop(cp, "flood_lights", L(x, 6f, z), yaw, 1f, false);
                b.Box(CityKit.Glow(K5000, 9f), new Vector3(x, 6.2f, z) + Quaternion.Euler(0, yaw, 0) * new Vector3(0f, 0f, 0.25f), new Vector3(0.9f, 0.5f, 0.05f));
            }
            CityKit.Spot(lightsRoot, L(-14f, 6.3f, zc + 10f), L(0f, 0f, zc - 6f), K5000, 70f, 70f, 900f, true);
            b.Quad(CityKit.LightPool(K5000, 0.5f), new Vector3(-4f, 0.06f, zc), Vector3.up, Vector3.forward, 22f, 26f);
            var tower = new Vector3(-16f, 0.15f, zc - 8f);
            for (int k = 0; k < 4; k++)
            {
                var o = new Vector3((k % 2) * 2.4f - 1.2f, 0f, (k / 2) * 2.4f - 1.2f);
                b.Cyl(steel, tower + o, tower + o + Vector3.up * 5f, 0.05f, 6);
            }
            b.Solid(CityKit.Mat("planks"), tower + new Vector3(0f, 5f, 0f), new Vector3(3f, 0.12f, 3f));
            BlenderProp(cp, "Sandbag_Wall", L(-16f, 5.1f, zc - 6.8f), 0f);
            for (int i = 0; i < 4; i++)
            {
                var crate = new GameObject("AmmoCrate");
                crate.transform.SetParent(cp, false);
                crate.transform.position = L(-38f + i * 1.1f, 0.15f, zc - 3f);
                b.Solid(CityKit.Paint(new Color(0.28f, 0.31f, 0.22f), 0.35f), new Vector3(-38f + i * 1.1f, 0.45f, zc - 3f), new Vector3(0.9f, 0.6f, 0.6f));
                BuildKit.Container(bc, crate, "lt_military", "Ammo Crate", 1, 2, null, 0.25f).GetComponent<BoxCollider>().center = new Vector3(0f, 0.3f, 0f);
            }
            // the sign that explains it
            b.Solid(CityKit.Paint(new Color(0.8f, 0.78f, 0.72f), 0.3f), new Vector3(-6f, 1.6f, zc + 9f), new Vector3(4f, 1.6f, 0.08f));
            b.Box(steel, new Vector3(-7.8f, 0.8f, zc + 9.05f), new Vector3(0.08f, 1.6f, 0.08f));
            b.Box(steel, new Vector3(-4.2f, 0.8f, zc + 9.05f), new Vector3(0.08f, 1.6f, 0.08f));
            CityKit.Text(signs, "MILITARY CHECKPOINT", L(-6f, 2.1f, zc + 9.06f), Vector3.forward, 0.26f, new Color(0.6f, 0.06f, 0.05f));
            CityKit.Text(signs, "ALL CIVILIANS WILL BE SCREENED", L(-6f, 1.65f, zc + 9.06f), Vector3.forward, 0.14f, new Color(0.08f, 0.08f, 0.08f));
            CityKit.Text(signs, "NO ENTRY BEYOND THIS POINT", L(-6f, 1.3f, zc + 9.06f), Vector3.forward, 0.14f, new Color(0.08f, 0.08f, 0.08f));
            var blood = CityKit.Decal("blood", CityKit.FxTex("blood"), Color.white, 0.75f);
            for (int i = 0; i < 12; i++) b.Quad(blood, new Vector3(R(-10f, 10f), 0.06f, zc + R(-10f, 10f)), Vector3.up, Quaternion.Euler(0, R(0, 360), 0) * Vector3.forward, R(1f, 2.6f), R(1f, 2.6f));
            for (int i = 0; i < 5; i++) BodyUnderSheet(b, new Vector3(-36f + i * 1.2f, 0.15f, zc - 12f), 0f);
            Loot(cp, L(-30f, 0.2f, zc + 2f), "lt_military", 0.8f);
            Loot(cp, L(-29f, 0.2f, zc + 4f), "lt_police", 0.6f);
            Loot(cp, L(-16f, 5.3f, zc - 8f), "lt_military", 0.7f);
            b.Flush(cp, "Checkpoint");
        }

        /// <summary>One of the Blender street props (Props/Prop_*.fbx), re-surfaced with the city's materials.</summary>
        void BlenderProp(Transform parent, string name, Vector3 pos, float yaw, Vector3? tilt = null)
        {
            var holder = new GameObject(name).transform;
            holder.SetParent(parent, false);
            holder.position = pos;
            holder.rotation = Quaternion.Euler(tilt ?? Vector3.zero);
            if (!PropImporter.Place(holder, name, Vector3.zero, yaw)) { Debug.LogError("[City] Blender prop missing: " + name); return; }
            foreach (var r in holder.GetComponentsInChildren<Renderer>(true))
            {
                var ms = r.sharedMaterials;
                for (int i = 0; i < ms.Length; i++)
                {
                    string slot = ms[i] ? ms[i].name.Replace("Prop_", "") : "";
                    ms[i] = slot switch
                    {
                        "Concrete" => CityKit.Mat("concrete", new Color(0.8f, 0.8f, 0.78f)),
                        "Sandbag" => CityKit.Mat("carpet", new Color(0.72f, 0.64f, 0.48f)),
                        "Metal" or "Wire" or "Nail" => steel,
                        "MetalPaint" => CityKit.Paint(new Color(0.2f, 0.3f, 0.22f), 0.5f),
                        "Wood" or "WoodDark" => CityKit.Mat("planks"),
                        "PlasticRed" or "SignRed" => CityKit.Paint(new Color(0.62f, 0.1f, 0.06f), 0.55f),
                        "PlasticWhite" or "SignWhite" => CityKit.Paint(new Color(0.82f, 0.82f, 0.8f), 0.55f),
                        "PlasticBlack" or "Rubber" => dark,
                        "BinBag" => CityKit.Paint(new Color(0.16f, 0.16f, 0.17f), 0.75f),
                        "Hazard" => yellowPaint,
                        "Brick" => CityKit.Mat("brick"),
                        "Rubble" => CityKit.Mat("gravel"),
                        _ => ms[i],
                    };
                }
                r.sharedMaterials = ms;
            }
        }

        // ================================================================== the night's incidents
        void BuildIncidents()
        {
            // police cordon across Cambrian Way, west of High Street
            Truck("police", L(-48f, 0.03f, -4.5f), 70f);
            Truck("police", L(-58f, 0.03f, 5f), 130f);
            PlaceCar(Pick(Wrecks), L(-40f, 0.03f, 6f), 250f);
            var inc = Node(root, "Incidents");
            for (int i = 0; i < 6; i++) BlenderProp(inc, "Barrier_Police", L(-62f + i * 2.4f, 0.03f, -8f + i * 0.3f), 90f + R(-10f, 10f));
            // fire crews in front of a burning terrace on Cambrian Way's north side
            Truck("fire", L(78f, 0.03f, 6f), 95f);
            Truck("fire", L(98f, 0.03f, 4.5f), 260f);
            var hose = CityKit.Paint(new Color(0.75f, 0.72f, 0.6f), 0.4f);
            var hb = Batch(88f, 10f);
            for (int k = 0; k < 3; k++)
            {
                Vector3 prev = new Vector3(80f, 0.1f, 6f - k);
                for (int s = 1; s < 8; s++)
                {
                    var p = new Vector3(80f + s * 2.2f, 0.1f, 6f - k + Mathf.Sin(s * 1.3f + k) * 1.5f + s * 0.8f);
                    hb.Cyl(hose, prev, p, 0.05f, 6, false);
                    prev = p;
                }
            }
            hb.Flush(inc, "Hoses");
            // ambulances piled up at the High Street / Gower Street junction
            Truck("ambulance", L(-4f, 0.03f, 160f), 200f);
            Truck("ambulance", L(6f, 0.03f, 176f), 340f, new Vector3(0f, 0f, 4f));
            PlaceCar(Pick(Wrecks), L(-1f, 0.03f, 167f), 75f);
            CityKit.Prop(inc, "wheelchair_01", L(-9f, 0.15f, 158f), 30f, 1f, true, new Vector3(0f, 0f, 80f));
            // a bus slewed across Picton Street
            Truck("bus", L(-60f, 0.03f, -160f), 62f, null, false);
            PlaceCar(Pick(Burnt), L(-52f, 0.03f, -164f), 140f);
            CityKit.Fire(fxRoot, L(-52f, 0.8f, -164f), 1f, false, 1f, 61);
            // abandoned and burnt cars along every street
            int cars = 0;
            foreach (var r in EW)
                for (float x = r.x0 + 25f; x < r.x1 - 20f; x += R(85f, 140f))
                {
                    if (NearNS(x, 4f) || Mathf.Abs(x) < 120f && Mathf.Abs(r.z) < 1f) continue;
                    float lane = (Chance(0.5f) ? 1f : -1f) * (r.w * 0.5f - 1.6f);
                    bool burnt = Chance(0.15f);
                    PlaceCar(burnt ? Pick(Burnt) : Chance(0.12f) ? Pick(Good) : Chance(0.5f) ? Pick(Worn) : Pick(Wrecks), L(x, 0.03f, r.z + lane), (lane > 0 ? 90f : 270f) + R(-18f, 18f));
                    if (burnt && Chance(0.6f)) CityKit.Fire(fxRoot, L(x, 0.7f, r.z + lane), 0.8f, false, 0.9f, cars);
                    cars++;
                }
            foreach (var r in NS)
                for (float z = r.z0 + 25f; z < r.z1 - 20f; z += R(80f, 130f))
                {
                    if (NearEW(z, 4f) || Mathf.Abs(r.x) < 1f && z > 220f && z < 310f) continue;
                    float lane = (Chance(0.5f) ? 1f : -1f) * (r.w * 0.5f - 1.6f);
                    bool burnt = Chance(0.15f);
                    PlaceCar(burnt ? Pick(Burnt) : Chance(0.12f) ? Pick(Good) : Chance(0.5f) ? Pick(Worn) : Pick(Wrecks), L(r.x + lane, 0.03f, z), (lane > 0 ? 180f : 0f) + R(-18f, 18f));
                    cars++;
                }
            Debug.Log($"[City] {cars} street cars placed");
        }

        // ================================================================== street furniture, puddles, posters, horde entries
        void BuildStreetDressing()
        {
            var b = Batch(0f, 0f);
            var poleMat = CityKit.Paint(new Color(0.42f, 0.43f, 0.44f), 0.45f, 1f);
            var ledOn = CityKit.Glow(K4000, 5f);
            var sodiumOn = CityKit.Glow(K2000, 5f);
            var headOff = CityKit.Paint(new Color(0.5f, 0.5f, 0.48f), 0.6f);
            var puddle = CityKit.Decal("puddle", CityKit.FxTex("puddle"), Color.white, 0.97f);
            var trash = CityKit.Decal("paper", CityKit.FxTex("paper"), new Color(0.75f, 0.74f, 0.7f), 0.2f);
            int realLamps = 0;
            Physics.SyncTransforms();   // the blocks' colliders exist now: lamp washes find the facade behind them
            var washLed = CityKit.LightPool(K4000, 0.55f);
            var washSodium = CityKit.LightPool(K2000, 0.65f);
            void Lamp(Vector3 foot, Vector3 toRoad, bool sodium)
            {
                bool main = Mathf.Abs(foot.x) < 20f || Mathf.Abs(foot.z) < 20f || Mathf.Abs(foot.z - 170f) < 15f;
                bool on = sodium ? Chance(0.55f) : Chance(main ? 0.55f : 0.35f);
                b.Cyl(poleMat, foot, foot + Vector3.up * 8f, 0.09f, 8);
                var head = foot + Vector3.up * 8f + toRoad * 1.2f;
                b.Cyl(poleMat, foot + Vector3.up * 7.9f, head, 0.06f, 6, false);
                b.Box(on ? (sodium ? sodiumOn : ledOn) : headOff, head - Vector3.up * 0.05f + toRoad * 0.2f, new Vector3(0.35f, 0.08f, 0.35f));
                b.Box(poleMat, head + Vector3.up * 0.05f + toRoad * 0.2f, new Vector3(0.4f, 0.1f, 0.6f), Quaternion.LookRotation(toRoad));
                b.Col(foot + Vector3.up * 4f, new Vector3(0.2f, 8f, 0.2f));
                if (on)
                {
                    // the pool of light it throws on the wet carriageway and the pavement, and the wash on the facade behind
                    var pool = CityKit.LightPool(sodium ? K2000 : K4000, sodium ? 1.05f : 0.95f);
                    b.Quad(pool, new Vector3(head.x + toRoad.x * 1.5f, 0.05f, head.z + toRoad.z * 1.5f), Vector3.up, Vector3.forward, 15f, 15f);
                    b.Quad(pool, new Vector3(foot.x, 0.17f, foot.z), Vector3.up, Vector3.forward, 8f, 8f);
                    var from = L(foot.x, 3f, foot.z);
                    if (Physics.Raycast(from, -toRoad, out var hit, 7f, 1 << 0, QueryTriggerInteraction.Ignore) && Mathf.Abs(hit.normal.y) < 0.2f)
                    {
                        var wp = hit.point - O + hit.normal * 0.06f;
                        b.Quad(sodium ? washSodium : washLed, new Vector3(wp.x, 3.2f - G + O.y, wp.z), hit.normal, Vector3.up, 11f, 7f);
                    }
                }
                if (on && realLamps < 4 && Chance(main ? 0.45f : 0.15f))
                {
                    CityKit.Spot(lightsRoot, L(head.x, head.y - 0.2f, head.z), L(head.x + toRoad.x * 3f, 0f, head.z + toRoad.z * 3f), sodium ? K2000 : K4000, 28f, 115f, 90f, false);
                    realLamps++;
                }
            }
            foreach (var r in EW)
                for (int s = -1; s <= 1; s += 2)
                    for (float x = r.x0 + 10f; x < r.x1 - 5f; x += 32f)
                    {
                        if (NearNS(x, 2f)) continue;
                        float z = r.z + s * (r.w * 0.5f + 0.6f);
                        Lamp(new Vector3(x + (s > 0 ? 16f : 0f), 0.15f, z), new Vector3(0f, 0f, -s), r.w > 15f);
                        // puddles along the gutter, litter on the pavement
                        for (int k = 0; k < 2; k++)
                            b.Quad(puddle, new Vector3(x + R(0f, 30f), 0.045f, r.z + s * (r.w * 0.5f - R(0.4f, 1.4f))), Vector3.up, Vector3.right, R(1.5f, 3.5f), R(1f, 2f));
                        if (Chance(0.6f)) b.Quad(trash, new Vector3(x + R(0f, 30f), 0.165f, r.z + s * (r.w * 0.5f + R(1f, 3.5f))), Vector3.up, Quaternion.Euler(0, R(0, 360), 0) * Vector3.forward, 0.35f, 0.45f);
                    }
            foreach (var r in NS)
                for (int s = -1; s <= 1; s += 2)
                    for (float z = r.z0 + 10f; z < r.z1 - 5f; z += 32f)
                    {
                        if (NearEW(z, 2f)) continue;
                        float x = r.x + s * (r.w * 0.5f + 0.6f);
                        Lamp(new Vector3(x, 0.15f, z + (s > 0 ? 16f : 0f)), new Vector3(-s, 0f, 0f), false);
                        for (int k = 0; k < 2; k++)
                            b.Quad(puddle, new Vector3(r.x + s * (r.w * 0.5f - R(0.4f, 1.4f)), 0.045f, z + R(0f, 30f)), Vector3.up, Vector3.forward, R(1f, 2f), R(1.5f, 3.5f));
                    }
            // puddles in the middle of the junctions, where the camber dips
            for (int i = 0; i < 40; i++) b.Quad(puddle, new Vector3(R(-370f, 370f), 0.045f, R(-370f, 370f)), Vector3.up, Quaternion.Euler(0, R(0, 360), 0) * Vector3.forward, R(1.5f, 4f), R(1.5f, 4f));
            // bus stops on High Street and Cambrian Way, phone and post boxes, bins and bollards
            var glassS = CityKit.Glass(new Color(0.6f, 0.68f, 0.7f), 0.3f);
            foreach (var (x, z, yaw) in new[] { (-9.5f, 120f, 90f), (9.5f, 60f, 270f), (-120f, 12f, 180f), (130f, -12f, 0f), (-300f, -12f, 0f) })
            {
                b.Frame(L(x, 0.15f, z), yaw);
                b.Box(poleMat, new Vector3(0f, 2.5f, 0f), new Vector3(4f, 0.1f, 1.6f));
                foreach (float px in new[] { -1.9f, 1.9f }) b.Solid(poleMat, new Vector3(px, 1.25f, 0.7f), new Vector3(0.08f, 2.5f, 0.08f));
                b.Box(glassS, new Vector3(0f, 1.3f, 0.75f), new Vector3(3.8f, 2.2f, 0.02f));
                if (Chance(0.5f)) b.Box(glassS, new Vector3(-1.9f, 1.3f, 0.1f), new Vector3(0.02f, 2.2f, 1.2f));
                b.Box(CityKit.Glow(K4000, 1.2f), new Vector3(1.4f, 1.4f, 0.72f), new Vector3(0.9f, 1.6f, 0.05f));
                b.Solid(poleMat, new Vector3(0f, 0.45f, 0.4f), new Vector3(2.6f, 0.06f, 0.4f));
                b.ResetFrame();
            }
            foreach (var (x, z) in new[] { (-9f, 40f), (9f, -150f), (-222.5f, 140f) }) BlenderProp(props, "PhoneBox_K6", L(x, 0.15f, z), 90f);
            BlenderProp(props, "PostBox_Pillar", L(-9f, 0.15f, 52f), 90f);
            for (int i = 0; i < 30; i++)
            {
                var rd = NS[Ri(0, NS.Length)];
                float z = R(rd.z0 + 10f, rd.z1 - 10f);
                if (NearEW(z, 3f)) continue;
                CityKit.Prop(props, Chance(0.5f) ? "metal_trash_can" : "trashbag", L(rd.x + (Chance(0.5f) ? 1f : -1f) * (rd.w * 0.5f + 1.2f), 0.15f, z), R(0f, 360f), 1f, Chance(0.5f));
            }
            for (int i = 0; i < 16; i++)
            {
                var rd = EW[Ri(0, EW.Length)];
                float x = R(-300f, 300f);
                if (NearNS(x, 3f)) continue;
                BlenderProp(props, "BinBags", L(x, 0.15f, rd.z + (Chance(0.5f) ? 1f : -1f) * (rd.w * 0.5f + 1.4f)), R(0f, 360f));
            }
            // traffic lights at the main junctions, stuck on amber
            var amber = CityKit.Glow(new Color(1f, 0.6f, 0.08f), 5f);
            foreach (var (x, z) in new[] { (8f, 12f), (-8f, -12f), (-222f, 12f), (222f, -12f), (8f, 178f) })
            {
                var foot = new Vector3(x, 0.15f, z);
                b.Cyl(poleMat, foot, foot + Vector3.up * 3.4f, 0.07f, 8);
                b.Box(dark, foot + Vector3.up * 3.9f, new Vector3(0.35f, 1.05f, 0.3f));
                b.Box(amber, foot + new Vector3(0f, 3.9f, 0.16f), new Vector3(0.2f, 0.2f, 0.02f));
                b.Box(amber, foot + new Vector3(0f, 3.9f, -0.16f), new Vector3(0.2f, 0.2f, 0.02f));
            }
            DressStreets(b);
            // street name plates at the junctions, Welsh first (the 2016 rule for new signs)
            var plate = CityKit.Paint(new Color(0.86f, 0.86f, 0.84f), 0.5f);
            var welsh = new Dictionary<string, string>
            {
                { "Gower Street", "STRYD GWYR" }, { "Cambrian Way", "FFORDD CAMBRIA" }, { "Picton Street", "STRYD PICTON" },
                { "Mansel Road", "HEOL MANSEL" }, { "High Street", "STRYD FAWR" }, { "Tawe Road", "HEOL TAWE" },
            };
            foreach (var ns in NS)
                foreach (var ew in EW)
                {
                    if (ew.z < ns.z0 || ew.z > ns.z1) continue;
                    if (ns.name != "High Street" && ew.name != "Cambrian Way") continue;   // each plate is two text renderers
                    float px = ns.x + ns.w * 0.5f + 1.2f, pz = ew.z + ew.w * 0.5f + 1.2f;
                    void Plate(Vector3 c, Vector3 facing, string english)
                    {
                        var side = Vector3.Cross(Vector3.up, facing).normalized;
                        b.Box(plate, c + Vector3.up * 1.15f, new Vector3(Mathf.Abs(side.x) * 2.2f + 0.05f, 0.5f, Mathf.Abs(side.z) * 2.2f + 0.05f));
                        foreach (int s in new[] { -1, 1 }) b.Box(dark, c + side * s * 1f + Vector3.up * 0.45f, new Vector3(0.06f, 0.9f, 0.06f));
                        CityKit.Text(signs, welsh[english], L(c.x, 1.25f, c.z) + facing * 0.04f, facing, 0.13f, new Color(0.08f, 0.08f, 0.1f));
                        CityKit.Text(signs, english.ToUpperInvariant(), L(c.x, 1.04f, c.z) + facing * 0.04f, facing, 0.13f, new Color(0.08f, 0.08f, 0.1f));
                    }
                    Plate(new Vector3(px + 2f, 0.15f, pz), Vector3.back, ew.name);
                    Plate(new Vector3(px, 0.15f, pz + 2f), Vector3.left, ns.name);
                }
            b.Flush(root, "StreetFurniture");

            // horde entries (WR4): the mall yard fence, the car park's ramps; the looted shops add their own
            HordeEntry("fence", L(140f, 0.2f, -156f), L(140f, 0.2f, -150f));
            HordeEntry("fence", L(88f, 0.2f, -156f), L(88f, 0.2f, -150f));
            HordeEntry("ramp", L(199.5f, 0.2f, 44f), L(199.5f, 0.2f, 36f));
            HordeEntry("stairTower", L(137f, 0.2f, 47f), L(137f, 0.2f, 52f));
        }

        /// <summary>
        /// The night's debris along every pavement, all in the street batch (no extra renderers): tipped wheelie bins and
        /// bin bags, rubble and plank barricades, police tape between cones, bodies under sheets with drag trails,
        /// evacuation leaflets, broken glass. Plus the crash at the top of High Street the Cambrian Way view looks down.
        /// </summary>
        void DressStreets(MeshBatch b)
        {
            b.ResetFrame();
            var binGreen = CityKit.Paint(new Color(0.2f, 0.3f, 0.22f), 0.45f);
            var binLid = CityKit.Paint(new Color(0.17f, 0.17f, 0.18f), 0.5f);
            var bag = CityKit.Paint(new Color(0.17f, 0.17f, 0.18f), 0.8f);
            var cone = CityKit.Paint(new Color(0.85f, 0.32f, 0.05f), 0.5f);
            var white = CityKit.Paint(new Color(0.84f, 0.84f, 0.82f), 0.5f);
            var tapeBlue = CityKit.Paint(new Color(0.16f, 0.26f, 0.62f), 0.55f);
            var brick = CityKit.Mat("brick2");
            var conc = CityKit.Mat("concrete");
            var planks = CityKit.Mat("planks");
            var leaflet = CityKit.Decal("leaflet", CityKit.FxTex("paper"), new Color(0.96f, 0.86f, 0.3f), 0.2f);
            var paper = CityKit.Decal("paper", CityKit.FxTex("paper"), new Color(0.75f, 0.74f, 0.7f), 0.2f);
            var blood = CityKit.Decal("blood", CityKit.FxTex("blood"), Color.white, 0.75f);
            var trail = CityKit.Decal("trail", CityKit.FxTex("trail"), Color.white, 0.7f);
            var shard = CityKit.Glass(new Color(0.7f, 0.8f, 0.82f), 0.45f);
            Quaternion Yaw(float y) => Quaternion.Euler(0f, y, 0f);
            void Tape(Vector3 a, Vector3 c)
            {
                // two cones and a sagging run of blue-and-white police tape between them
                foreach (var p in new[] { a, c })
                {
                    b.Cyl(cone, p, p + Vector3.up * 0.7f, 0.17f, 10);
                    b.Cyl(white, p + Vector3.up * 0.38f, p + Vector3.up * 0.5f, 0.12f, 10, false);
                }
                var d = c - a; float len = new Vector3(d.x, 0f, d.z).magnitude;
                var rot = Quaternion.LookRotation(new Vector3(d.x, 0f, d.z));
                int segs = Mathf.Max(2, Mathf.RoundToInt(len / 0.6f));
                for (int i = 0; i < segs; i++)
                {
                    float t = (i + 0.5f) / segs, sag = Mathf.Sin(t * Mathf.PI) * 0.18f;
                    b.Box(i % 2 == 0 ? tapeBlue : white, Vector3.Lerp(a, c, t) + Vector3.up * (0.66f - sag), new Vector3(0.01f, 0.06f, len / segs + 0.01f), rot);
                }
            }
            void Cluster(Vector3 kerb, Vector3 toWall, int kind)
            {
                var pv = kerb + toWall * R(0.8f, 2.6f);
                switch (kind)
                {
                    case 0:   // a wheelie bin on its side, its bags split across the pavement
                    {
                        float y = R(0f, 360f);
                        b.Box(binGreen, pv + Vector3.up * 0.35f, new Vector3(0.6f, 0.7f, 1.05f), Yaw(y) * Quaternion.Euler(0f, 0f, 90f));
                        b.Box(binLid, pv + Yaw(y) * new Vector3(0.45f, 0.05f, 0f) + Vector3.up * 0.06f, new Vector3(0.62f, 0.05f, 0.7f), Yaw(y + 25f));
                        for (int i = 0; i < 4; i++) b.Box(bag, pv + new Vector3(R(-1.2f, 1.2f), 0.2f, R(-1.2f, 1.2f)), new Vector3(R(0.45f, 0.7f), R(0.3f, 0.45f), R(0.45f, 0.7f)), Yaw(R(0, 90)) * Quaternion.Euler(R(-12, 12), 0f, R(-12, 12)));
                        for (int i = 0; i < 3; i++) b.Quad(paper, pv + new Vector3(R(-2f, 2f), 0.025f, R(-2f, 2f)), Vector3.up, Yaw(R(0, 360)) * Vector3.forward, 0.35f, 0.45f);
                        break;
                    }
                    case 1:   // a heap of brick and block and a plank barricade somebody started
                    {
                        for (int i = 0; i < 7; i++)
                            b.Box(Chance(0.5f) ? brick : conc, pv + new Vector3(R(-1f, 1f), R(0.08f, 0.35f), R(-1f, 1f)), new Vector3(R(0.25f, 0.6f), R(0.15f, 0.3f), R(0.2f, 0.45f)), Quaternion.Euler(R(-30, 30), R(0, 180), R(-30, 30)));
                        for (int i = 0; i < 3; i++)
                            b.Box(planks, pv + toWall * 1.1f + Vector3.up * (0.3f + i * 0.35f), new Vector3(0.04f, 0.18f, 2.4f), Quaternion.LookRotation(Vector3.Cross(Vector3.up, toWall)) * Quaternion.Euler(0f, 0f, R(-14f, 14f)));
                        break;
                    }
                    case 2:   // police tape across the pavement
                        Tape(kerb + toWall * 0.4f + Vector3.up * 0.0f, kerb + toWall * 4.0f);
                        break;
                    case 3:   // a body under a sheet and the trail that led to it
                    {
                        float y = R(0f, 360f);
                        BodyUnderSheet(b, pv, y);
                        b.Quad(trail, pv + Yaw(y) * new Vector3(0f, 0.022f, -4.5f), Vector3.up, Yaw(y) * Vector3.forward, 1f, 7f);
                        break;
                    }
                    case 4:   // the evacuation leaflets the army dropped, all over the road
                    {
                        var along = Vector3.Cross(Vector3.up, toWall);
                        for (int i = 0; i < 9; i++)
                        {
                            bool road = Chance(0.6f);
                            var lp = kerb + along * R(-4f, 4f) + (road ? -toWall * R(0.5f, 3f) : toWall * R(0.2f, 3.5f));
                            lp.y = road ? 0.045f : 0.165f;
                            b.Quad(leaflet, lp, Vector3.up, Yaw(R(0, 360)) * Vector3.forward, 0.21f, 0.3f);
                        }
                        break;
                    }
                    default:  // glass from a smashed window, and blood
                        for (int i = 0; i < 12; i++) b.Box(shard, pv + toWall * 1.2f + new Vector3(R(-1.5f, 1.5f), 0.02f, R(-1.5f, 1.5f)), new Vector3(R(0.05f, 0.3f), 0.01f, R(0.05f, 0.25f)), Yaw(R(0, 180)));
                        b.Quad(blood, pv + Vector3.up * 0.022f, Vector3.up, Yaw(R(0, 360)) * Vector3.forward, R(1f, 2f), R(1f, 2f));
                        break;
                }
            }
            int clusters = 0;
            foreach (var r in EW)
                for (int s = -1; s <= 1; s += 2)
                    for (float x = r.x0 + 20f; x < r.x1 - 20f; x += R(28f, 50f))
                    {
                        if (NearNS(x, 3f)) continue;
                        Cluster(new Vector3(x, 0.15f, r.z + s * (r.w * 0.5f + 0.4f)), new Vector3(0f, 0f, s), Ri(0, 6));
                        clusters++;
                    }
            foreach (var r in NS)
                for (int s = -1; s <= 1; s += 2)
                    for (float z = r.z0 + 20f; z < r.z1 - 20f; z += R(28f, 50f))
                    {
                        if (NearEW(z, 3f)) continue;
                        Cluster(new Vector3(r.x + s * (r.w * 0.5f + 0.4f), 0.15f, z), new Vector3(s, 0f, 0f), Ri(0, 6));
                        clusters++;
                    }
            // the crash at the top of High Street, under the Cambrian Way view: a cordon, a collision, a burnt-out car
            Tape(new Vector3(-6.5f, 0.03f, -15.5f), new Vector3(6.5f, 0.03f, -16.5f));
            for (int i = 0; i < 10; i++) b.Quad(leaflet, new Vector3(R(-6f, 6f), 0.045f, R(-40f, -14f)), Vector3.up, Yaw(R(0, 360)) * Vector3.forward, 0.21f, 0.3f);
            BodyUnderSheet(b, new Vector3(1.5f, 0.03f, -23f), 80f);
            b.Quad(blood, new Vector3(-1f, 0.045f, -30f), Vector3.up, Vector3.forward, 2.2f, 2.2f);
            for (int i = 0; i < 16; i++) b.Box(shard, new Vector3(R(-3f, 3f), 0.045f, R(-34f, -27f)), new Vector3(R(0.05f, 0.3f), 0.01f, R(0.05f, 0.25f)), Yaw(R(0, 180)));
            PlaceCar("Car_W124_3_Wreck", L(-2.6f, 0.03f, -29f), 28f);
            PlaceCar("Car_W123_3_Wreck", L(2.2f, 0.03f, -33.5f), 214f);
            PlaceCar("Car_Burnt_W212", L(3.6f, 0.03f, -64f), 172f);
            CityKit.Fire(fxRoot, L(3.6f, 0.7f, -64f), 1.1f, false, 1f, 201);
            Truck("police", L(-3.8f, 0.03f, -20.5f), 100f);
            Debug.Log($"[City] {clusters} debris clusters on the pavements");
        }

        void HordeEntry(string kind, Vector3 pocket, Vector3 street)
        {
            if (!hordeRoot) hordeRoot = Node(root, "HordeEntries");
            var go = new GameObject("HordeEntry_" + kind);
            go.transform.SetParent(hordeRoot, false);
            go.transform.position = pocket;
            var link = go.AddComponent<Unity.AI.Navigation.NavMeshLink>();
            link.startPoint = Vector3.zero;
            link.endPoint = go.transform.InverseTransformPoint(street);
            link.width = 1.2f;
            link.bidirectional = false;
            hordeEntries++;
        }
        int hordeEntries;
    }
}
