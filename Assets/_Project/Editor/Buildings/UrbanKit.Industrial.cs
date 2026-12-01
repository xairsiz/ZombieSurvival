using System.Collections.Generic;
using UnityEngine;
using static ZS.EditorTools.BuildKit;
using static ZS.EditorTools.HouseKit;

namespace ZS.EditorTools
{
    /// <summary>
    /// Morriston's working buildings from the rework-2 kit: the fire station (brick appliance hall with open bays, sectional
    /// doors stuck part-way, a drill tower over the roof), the trading-estate units (blockwork dado, profiled steel cladding
    /// with real ribs, a shallow steel roof with rooflights, a roller shutter stuck a third of the way down) and the petrol
    /// station (kiosk shop with clear glazing, canopy with a branded fascia, pump islands with crash bollards, the price
    /// pole). Same footprints, openings, interiors and loot as the old boxes; invented names only.
    /// </summary>
    public static partial class UrbanKit
    {
        // ================================================================================== fire station
        static void FireStationKit(Transform root, BuildCtx ctx, float w, float d)
        {
            w = Mathf.Clamp(w, 12f, 40f); d = Mathf.Clamp(d, 10f, 30f);
            var rng = new System.Random(ctx.rng.Next());
            float h = 5.5f, hw = w * 0.5f, hd = d * 0.5f, t = 0.3f;
            float top = h + 0.1f, parapet = top + 0.9f;
            Color red = new Color(0.6f, 0.1f, 0.08f);
            var pal = new Palette
            {
                wallTag = "brick", wall = new Color(0.5f, 0.29f, 0.23f) * (0.92f + (float)rng.NextDouble() * 0.12f),
                dressTag = "kerb", dress = new Color(0.72f, 0.71f, 0.67f),
                joinery = new Color(0.84f, 0.84f, 0.82f), door = red,
            };
            var k = new Kit(root, pal, rng);
            Solid(root, "Foundation", new Vector3(0, -1.45f, 0), new Vector3(w, 3f, d), Concrete * 0.9f, 0.03f);

            // ---------------------------------------------------------------- front: the appliance bays (open: the way in)
            int bays = Mathf.Clamp(Mathf.FloorToInt(w / 5.5f), 2, 4);
            var front = Frame.Front(hd);
            var bayHoles = new List<Hole>();
            for (int i = 0; i < bays; i++) bayHoles.Add(new Hole(-hw + (i + 0.5f) * w / bays, 4.2f, 0f, 4.4f));
            Wall(k, Near, front, -hw, hw, -0.3f, parapet, t, pal.wallTag, pal.wall, bayHoles, true);
            Color doorCol = k.Chance(0.6f) ? red : new Color(0.82f, 0.82f, 0.8f);
            foreach (var b in bayHoles)
            {
                // a concrete lintel band over the bay, steel jambs with yellow and black guards at the foot
                k.Box(Near, "Lintel", "kerb", front.P(b.x, b.Top + 0.17f, 0.02f), new Vector3(b.w + 0.5f, 0.34f, 0.05f), pal.dress, front.q, false, 0f, 0.01f);
                foreach (float s in new[] { -1f, 1f })
                {
                    k.Box(Near, "Jamb", "metal", front.P(b.x + s * (b.w * 0.5f - 0.04f), b.h * 0.5f, -0.15f), new Vector3(0.08f, b.h, t - 0.02f), new Color(0.3f, 0.31f, 0.32f), front.q, false, 0f, 0.004f);
                    for (int j = 0; j < 4; j++)
                        k.Box(L0, "JambGuard", "paint", front.P(b.x + s * (b.w * 0.5f - 0.09f), 0.15f + j * 0.25f, -0.02f), new Vector3(0.18f, 0.25f, 0.06f),
                            j % 2 == 0 ? new Color(0.85f, 0.68f, 0.1f) : new Color(0.06f, 0.06f, 0.06f), front.q, false, 0f, 0.004f);
                }
                // the sectional door, stuck where the power went: fully up (a strip under the head), or part-way down
                // (always at least 2.5 m clear under it, so the bay stays the way in)
                float bottom = k.Chance(0.4f) ? b.Top - 0.35f : k.R(2.5f, 3.4f);
                int rows = Mathf.Max(1, Mathf.RoundToInt((b.Top - bottom) / 0.55f));
                float rh = (b.Top - bottom) / rows;
                for (int r = 0; r < rows; r++)
                    k.Box(Near, "BayDoor", "metal", front.P(b.x, bottom + rh * (r + 0.5f), -0.24f), new Vector3(b.w - 0.1f, rh - 0.025f, 0.05f), doorCol * (r % 2 == 0 ? 1f : 0.94f), front.q, r == 0, 0f, 0.006f);
                if (k.Chance(0.5f))
                    k.Box(L0, "DoorWindows", "none", front.P(b.x, bottom + rh * 0.5f, -0.21f), new Vector3(b.w - 0.9f, rh * 0.4f, 0.02f), new Color(0.06f, 0.07f, 0.08f), front.q, false, Glossy, 0f);
            }
            // fascia over the bays with the name, and a concrete string course under it
            k.Box(Near, "Fascia", "paint", front.P(0f, h + 0.3f, 0.06f), new Vector3(w - 0.6f, 0.75f, 0.12f), red, front.q, false, 0f, 0.012f);
            // the painted sign covers the whole fascia: a smaller panel on it read as a lighter patch (kit5)
            var signMat = SignPainter.Get("FIRE STATION", red, new Color(0.95f, 0.94f, 0.9f), (w - 0.6f) / 0.75f, SignPainter.Style.Box);
            var facade = root.Find("Facade");
            if (!facade) facade = Node(root, "Facade", new Vector3(0, 0, hd)).transform;
            SignPainter.Face(facade, "Text_Sign", new Vector3(0f, h + 0.3f, 0.125f), Quaternion.identity, w - 0.6f, 0.75f, signMat);
            k.Box(Near, "StringCourse", "kerb", front.P(0f, h - 0.15f, 0.03f), new Vector3(w + 0.04f, 0.12f, 0.06f), pal.dress, front.q, false, 0f, 0.01f);

            // ---------------------------------------------------------------- sides: a door, a ground window, high windows
            foreach (float sgn in new[] { -1f, 1f })
            {
                var side = Frame.Side(sgn * hw);
                // Side(-x): local x runs to +z; Side(+x): local x runs to -z
                float Lx(float z) => sgn < 0 ? z : -z;
                var sh = new List<Hole>();
                var high = new List<Hole>();
                for (float z = -hd + 3f; z < hd - 2.5f; z += 4f) high.Add(new Hole(Lx(z), 1.6f, 3.3f, 1.1f));
                Hole? door = null, low = null;
                if (sgn < 0) door = new Hole(Lx(hd - 3f), 1.0f, 0f, 2.15f);
                else low = new Hole(Lx(0f), 1.2f, 1.0f, 1.2f);             // the old shell's window, mid-way along
                sh.AddRange(high);
                if (door.HasValue) sh.Add(door.Value);
                if (low.HasValue) sh.Add(low.Value);
                Wall(k, Near, side, -hd + t, hd - t, -0.3f, parapet, t, pal.wallTag, pal.wall, sh, true);
                foreach (var hh in high) WindowIn(k, side, hh, k.Chance(0.25f) ? WinStyle.Broken : WinStyle.Upvc, t, 0.12f, true, "lintel", true);
                if (low.HasValue) WindowIn(k, side, low.Value, WinStyle.Upvc, t, 0.12f, true, "lintel", true);
                if (door.HasValue) FrontDoor(k, side, door.Value, t, true, "DoorPanel4", new Color(0.24f, 0.26f, 0.3f), "lintel", true);
            }
            // ---------------------------------------------------------------- back: the yard door
            var back = Frame.Back(-hd);
            var bd = new Hole(0f, 1.2f, 0f, 2.2f);
            var bw = new List<Hole> { bd };
            for (int i = 0; i < 2; i++) bw.Add(new Hole((i == 0 ? -1f : 1f) * w * 0.28f, 1.6f, 3.3f, 1.1f));
            Wall(k, Near, back, -hw, hw, -0.3f, parapet, t, pal.wallTag, pal.wall, bw, true);
            FrontDoor(k, back, bd, t, true, "DoorPanel4", new Color(0.24f, 0.26f, 0.3f), "lintel", true);
            for (int i = 1; i < bw.Count; i++) WindowIn(k, back, bw[i], WinStyle.Upvc, t, 0.12f, true, "lintel", true);
            k.Box(L2, "Body", pal.wallTag, new Vector3(0, (parapet - 0.3f) * 0.5f, 0), new Vector3(w, parapet + 0.3f, d), pal.wall, false, 0f, 0f);

            // ---------------------------------------------------------------- roof: flat, parapet copings, the drill tower
            k.Box(All, "Roof", "concrete", new Vector3(0, top + 0.05f, 0), new Vector3(w - t, 0.2f, d - t), new Color(0.3f, 0.3f, 0.3f), false, 0f, 0f);
            Copings(k, w, d, t, parapet, pal);
            k.Box(L0, "RoofPlant", "metal", new Vector3(-w * 0.2f, top + 0.5f, d * 0.1f), new Vector3(1.4f, 0.8f, 1.0f), new Color(0.6f, 0.62f, 0.63f), false, 0f, 0.02f);
            // the drill tower: four storeys of brick over the back corner, small windows, a flat top with a rail
            {
                float tx = hw - 2.0f, tz = -hd + 2.0f, ts = 3.4f, tTop = top + 7.5f;
                var tw = new Frame(new Vector3(tx, 0, tz), 0f);
                k.Box(Near, "Tower", pal.wallTag, new Vector3(tx, (top + tTop) * 0.5f, tz), new Vector3(ts, tTop - top, ts), pal.wall, false, 0f, 0.01f);
                k.Box(L2, "Tower", pal.wallTag, new Vector3(tx, (top + tTop) * 0.5f, tz), new Vector3(ts, tTop - top, ts), pal.wall, false, 0f, 0f);
                for (int fl = 0; fl < 3; fl++)
                    for (int f4 = 0; f4 < 4; f4++)
                    {
                        if ((fl + f4) % 2 == 1) continue;
                        var fr = new Frame(new Vector3(tx, 0, tz) + Quaternion.Euler(0, f4 * 90f, 0) * new Vector3(0, 0, ts * 0.5f), f4 * 90f);
                        // the tower is one solid box: the window is a dark pane on its face framed by brick piers 10 cm proud
                        float wy = top + 1.2f + fl * 2.2f;
                        k.Box(L0 | L1, "TowerWindow", "none", fr.P(0f, wy + 0.5f, 0.006f), new Vector3(0.7f, 1.0f, 0.012f), new Color(0.05f, 0.055f, 0.06f), fr.q, false, Glossy, 0f);
                        foreach (float s in new[] { -1f, 1f })
                            k.Box(L0, "TowerReveal", pal.wallTag, fr.P(s * 0.4f, wy + 0.5f, 0.05f), new Vector3(0.1f, 1.0f, 0.1f), pal.wall * 0.97f, fr.q, false, 0f, 0f);
                        k.Box(Near, "Sill", "kerb", fr.P(0f, wy - 0.04f, 0.07f), new Vector3(0.95f, 0.08f, 0.14f), pal.dress, fr.q, false, 0f, 0.01f);
                        k.Box(Near, "Lintel", "kerb", fr.P(0f, wy + 1.09f, 0.05f), new Vector3(0.95f, 0.18f, 0.1f), pal.dress, fr.q, false, 0f, 0.01f);
                    }
                k.Box(Near, "TowerCoping", "kerb", new Vector3(tx, tTop + 0.05f, tz), new Vector3(ts + 0.12f, 0.1f, ts + 0.12f), pal.dress, false, 0f, 0.01f);
                foreach (var (o, s) in new[] { (new Vector3(0, 0, ts * 0.5f - 0.05f), new Vector3(ts, 0.05f, 0.05f)), (new Vector3(0, 0, -ts * 0.5f + 0.05f), new Vector3(ts, 0.05f, 0.05f)),
                                               (new Vector3(ts * 0.5f - 0.05f, 0, 0), new Vector3(0.05f, 0.05f, ts)), (new Vector3(-ts * 0.5f + 0.05f, 0, 0), new Vector3(0.05f, 0.05f, ts)) })
                    k.Box(L0, "TowerRail", "metal", new Vector3(tx, tTop + 1.1f, tz) + o, s, new Color(0.08f, 0.08f, 0.08f), false, 0f, 0f);
                for (int i = 0; i < 4; i++)
                    k.Box(L0, "TowerRailPost", "metal", new Vector3(tx + (i % 2 == 0 ? -1f : 1f) * (ts * 0.5f - 0.05f), tTop + 0.6f, tz + (i < 2 ? -1f : 1f) * (ts * 0.5f - 0.05f)), new Vector3(0.05f, 1.0f, 0.05f), new Color(0.08f, 0.08f, 0.08f), false, 0f, 0f);
                // the hose-drying arm and a siren box on the tower's street side
                k.Box(L0, "HoseArm", "metal", new Vector3(tx - ts * 0.5f - 0.3f, tTop - 0.4f, tz), new Vector3(0.7f, 0.08f, 0.08f), new Color(0.2f, 0.2f, 0.2f), false, 0f, 0f);
                k.Box(L0, "Siren", "metal", new Vector3(tx, tTop - 0.9f, tz + ts * 0.5f + 0.12f), new Vector3(0.45f, 0.45f, 0.25f), new Color(0.75f, 0.75f, 0.72f), false, 0f, 0.02f);
            }
            Rainwater(k, front, -hw + 0.05f, -hw + 0.6f, parapet - 0.35f, -hw + 0.3f, 0.05f, true, false);
            k.Finish();

            // ---------------------------------------------------------------- inside (the old interior)
            Deco(root, "Floor", new Vector3(0, 0.07f, 0), new Vector3(w - 0.6f, 0.04f, d - 0.6f), new Color(0.5f, 0.5f, 0.48f), 0.01f, default, 0f);
            Deco(root, "Ceiling", new Vector3(0, h + 0.05f, 0), new Vector3(w - 0.6f, 0.1f, d - 0.6f), new Color(0.85f, 0.84f, 0.8f), 0.02f, default, 0f).layer = Layers.IgnoreRaycast;
            var fur = Furniture(root);
            for (int i = 0; i < 4; i++)
            {
                var locker = Cabinet(fur, new Vector3(-hw + 1f + i * 1.0f, 0.07f, -hd + 0.45f), 0, new Vector3(0.9f, 1.9f, 0.5f), new Color(0.7f, 0.15f, 0.12f));
                Container(ctx, locker, i % 2 == 0 ? "lt_clinic" : "lt_hardware", "Locker", 1, 2, null, 0.2f);
            }
            var bench = Table(fur, new Vector3(hw - 2.5f, 0.07f, -hd + 1f), 0, new Vector3(3f, 0.9f, 0.9f), Wood);
            Container(ctx, bench, "lt_hardware", "Workbench", 1, 3, null, 0.1f);
        }

        /// <summary>Concrete copings round a flat roof's parapet.</summary>
        static void Copings(Kit k, float w, float d, float t, float parapet, Palette pal)
        {
            float hw = w * 0.5f, hd = d * 0.5f;
            foreach (var (c, s) in new[] { (new Vector3(0, parapet + 0.04f, hd - t * 0.5f), new Vector3(w + 0.06f, 0.08f, t + 0.08f)), (new Vector3(0, parapet + 0.04f, -hd + t * 0.5f), new Vector3(w + 0.06f, 0.08f, t + 0.08f)),
                                           (new Vector3(hw - t * 0.5f, parapet + 0.04f, 0), new Vector3(t + 0.08f, 0.08f, d)), (new Vector3(-hw + t * 0.5f, parapet + 0.04f, 0), new Vector3(t + 0.08f, 0.08f, d)) })
                k.Box(Near, "Coping", "kerb", c, s, pal.dress, false, 0f, 0.01f);
        }

        // ================================================================================== trading-estate unit
        static void WarehouseKit(Transform root, BuildCtx ctx, float w, float d, string unitName, Color cladding)
        {
            var rng = new System.Random(ctx.rng.Next());
            float h = 6.2f, hw = w * 0.5f, hd = d * 0.5f, t = 0.3f, dado = 2.3f;
            float pitch = 7f, rise = hw * Mathf.Tan(pitch * Mathf.Deg2Rad);
            Color clad = cladding, trim = Color.Lerp(cladding, new Color(0.12f, 0.13f, 0.14f), 0.45f);
            var pal = new Palette
            {
                wallTag = "concretewall", wall = new Color(0.6f, 0.6f, 0.58f),
                dressTag = "metal", dress = trim, joinery = new Color(0.3f, 0.32f, 0.34f), door = new Color(0.22f, 0.27f, 0.34f),
            };
            var k = new Kit(root, pal, rng);
            Solid(root, "Foundation", new Vector3(0, -1.45f, 0), new Vector3(w, 3f, d), Concrete * 0.9f, 0.03f);

            // the old shell's openings: the loading door and a personnel door in front, a door at the back
            var front = Frame.Front(hd);
            var roller = new Hole(-hw + w * 0.36f, 4.4f, 0f, 4.3f);
            var pdoor = new Hole(-hw + w * 0.82f, 1.2f, 0f, 2.2f);
            var back = Frame.Back(-hd);
            var bdoor = new Hole(-(hw - w * 0.2f), 1.2f, 0f, 2.2f);     // Back frame: local x = -world x
            var fh = new List<Hole> { roller, pdoor };
            var bh = new List<Hole> { bdoor };

            // blockwork dado to 2.3 m, profiled steel cladding over it, a flashing at the joint
            foreach (var (fr, holes, len) in new[] { (front, fh, w), (back, bh, w) })
            {
                float half = len * 0.5f;
                Wall(k, Near, fr, -half, half, -0.3f, dado, t, "concretewall", pal.wall, holes, true, "Blockwork");
                Wall(k, Near, fr, -half, half, dado, h, t, "metal", clad, holes, true, "Cladding");
                // the gable over the eaves
                Slab(k, Near, "GableCladding", "metal", new[] { fr.P(-half, h - 0.01f, 0f), fr.P(0f, h + rise, 0f), fr.P(half, h - 0.01f, 0f) }, fr.q * new Vector3(0, 0, -t), clad);
                // the flashing stops at a door taller than the dado (kit5: it ran across the loading door at 2.3 m)
                float fx = -half - 0.02f;
                var cuts = new List<Hole>(holes);
                cuts.Sort((p, q) => p.x.CompareTo(q.x));
                foreach (var hl in cuts)
                {
                    if (hl.Top <= dado + 0.08f) continue;
                    float a = hl.x - hl.w * 0.5f - 0.1f;
                    if (a - fx > 0.05f) k.Box(Near, "Flashing", "metal", fr.P((fx + a) * 0.5f, dado + 0.03f, 0.03f), new Vector3(a - fx, 0.07f, 0.07f), trim, fr.q, false, 0f, 0.005f);
                    fx = hl.x + hl.w * 0.5f + 0.1f;
                }
                if (half + 0.02f - fx > 0.05f) k.Box(Near, "Flashing", "metal", fr.P((fx + half + 0.02f) * 0.5f, dado + 0.03f, 0.03f), new Vector3(half + 0.02f - fx, 0.07f, 0.07f), trim, fr.q, false, 0f, 0.005f);
                Ribs(k, fr, -half, half, dado, h, rise, holes, clad);
                // verge flashings up the gable
                foreach (float s in new[] { -1f, 1f })
                {
                    var a = fr.P(s * (half + 0.05f), h, 0.02f); var b = fr.P(0f, h + rise + 0.03f, 0.02f);
                    k.Box(Near, "Verge", "metal", (a + b) * 0.5f, new Vector3(0.08f, 0.16f, (b - a).magnitude), trim, Quaternion.LookRotation(b - a, Vector3.up), false, 0f, 0.004f);
                }
            }
            foreach (float sgn in new[] { -1f, 1f })
            {
                var side = Frame.Side(sgn * hw);
                var none = new List<Hole>();
                Wall(k, Near, side, -hd + t, hd - t, -0.3f, dado, t, "concretewall", pal.wall, none, true, "Blockwork");
                Wall(k, Near, side, -hd + t, hd - t, dado, h, t, "metal", clad, none, true, "Cladding");
                k.Box(Near, "Flashing", "metal", side.P(0f, dado + 0.03f, 0.03f), new Vector3(d + 0.04f, 0.07f, 0.07f), trim, side.q, false, 0f, 0.005f);
                Ribs(k, side, -hd + 0.05f, hd - 0.05f, dado, h, 0f, none, clad);
                // the eaves gutter (a steel box) and square downpipes at both ends
                k.Box(Near, "Gutter", "metal", new Vector3(sgn * (hw + 0.13f), h - 0.12f, 0f), new Vector3(0.22f, 0.2f, d + 0.3f), trim, false, 0f, 0.006f);
                foreach (float e in new[] { -1f, 1f })
                    k.Box(Near, "Downpipe", "metal", new Vector3(sgn * (hw + 0.07f), (h - 0.15f) * 0.5f + 0.05f, e * (hd - 0.45f)), new Vector3(0.1f, h - 0.15f, 0.1f), trim, false, 0f, 0.004f);
            }
            // corner flashings
            foreach (float sx in new[] { -1f, 1f })
                foreach (float sz in new[] { -1f, 1f })
                    k.Box(Near, "CornerFlashing", "metal", new Vector3(sx * (hw + 0.01f), (dado + h) * 0.5f, sz * (hd + 0.01f)), new Vector3(0.16f, h - dado, 0.16f), trim, false, 0f, 0.004f);

            // the loading door: a roller shutter stuck a third of the way down under its coil box; the personnel doors
            k.Piece(L0 | L1, "Shutter", front.P(roller.x, roller.Top, -0.12f), front.q, new Vector3(roller.w + 0.1f, 1.45f, 1f));
            k.Piece(L0 | L1, "ShutterBox", front.P(roller.x, roller.Top + 0.02f, 0.0f), front.q, new Vector3(roller.w + 0.3f, 1f, 1f));
            foreach (float s in new[] { -1f, 1f })
            {
                k.Box(Near, "Guide", "metal", front.P(roller.x + s * (roller.w * 0.5f + 0.04f), roller.Top * 0.5f, 0.04f), new Vector3(0.08f, roller.Top, 0.08f), trim, front.q, false, 0f, 0.004f);
                // yellow and black guard posts each side of the loading door
                k.Cyl(Near, "Bollard", "paint", front.P(roller.x + s * (roller.w * 0.5f + 0.45f), 0.55f, 0.55f), 0.09f, 1.1f, new Color(0.85f, 0.66f, 0.1f), Quaternion.identity);
            }
            FrontDoor(k, front, pdoor, t, true, "DoorPanel4", pal.door, "none", true);
            FrontDoor(k, back, bdoor, t, true, "DoorPanel4", pal.door, "none", true);
            // the unit's board
            k.Box(Near, "SignBoard", "paint", front.P(hw - 3.2f, h - 0.9f, 0.08f), new Vector3(4.6f, 0.95f, 0.08f), new Color(0.15f, 0.24f, 0.38f), front.q, false, 0f, 0.01f);
            var facade = root.Find("Facade");
            if (!facade) facade = Node(root, "Facade", new Vector3(0, 0, hd)).transform;
            var sm = SignPainter.Get(unitName, new Color(0.15f, 0.24f, 0.38f), new Color(0.94f, 0.93f, 0.9f), 4.4f / 0.8f, SignPainter.Style.Box, "TO LET");
            SignPainter.Face(facade, "Text_Sign", new Vector3(hw - 3.2f, h - 0.9f, 0.125f), Quaternion.identity, 4.4f, 0.8f, sm);
            // far version
            k.Box(L2, "Body", "metal", new Vector3(0, (h - 0.3f) * 0.5f, 0), new Vector3(w, h + 0.3f, d), clad, false, 0f, 0f);
            Slab(k, L2, "Gable", "metal", new[] { new Vector3(-hw, h, hd), new Vector3(0, h + rise, hd), new Vector3(hw, h, hd) }, new Vector3(0, 0, -d), clad);

            // ---------------------------------------------------------------- the roof: steel sheet, rooflights, ridge
            float slope = hw / Mathf.Cos(pitch * Mathf.Deg2Rad) + 0.3f;
            foreach (float s in new[] { -1f, 1f })
            {
                var down = new Vector3(s * Mathf.Cos(pitch * Mathf.Deg2Rad), -Mathf.Sin(pitch * Mathf.Deg2Rad), 0f);
                var up = new Vector3(s * Mathf.Sin(pitch * Mathf.Deg2Rad), Mathf.Cos(pitch * Mathf.Deg2Rad), 0f);
                var ridgeP = new Vector3(0f, h + rise + 0.02f, 0f);
                var rot = Quaternion.Euler(0, 0, -s * pitch);
                k.Box(All, "RoofSheet", "metal", ridgeP + down * (slope * 0.5f) + up * 0.05f, new Vector3(slope, 0.1f, d + 0.4f), new Color(0.44f, 0.46f, 0.47f), rot, false, 0f, 0.004f);
                int n = Mathf.Max(2, Mathf.FloorToInt(d / 6f));
                for (int i = 0; i < n; i++)
                    k.Box(L0 | L1, "Rooflight", "none", ridgeP + down * (slope * 0.4f) + up * 0.105f + new Vector3(0, 0, (i + 0.5f) * d / n - hd), new Vector3(1.1f, 0.012f, 2.4f),
                        new Color(0.62f, 0.64f, 0.6f), rot, false, 0.5f, 0f);
            }
            k.Box(Near, "RidgeCap", "metal", new Vector3(0, h + rise + 0.13f, 0), new Vector3(0.5f, 0.06f, d + 0.4f), trim, false, 0f, 0.004f);
            k.Finish();

            // ---------------------------------------------------------------- inside (the old interior)
            Deco(root, "Floor", new Vector3(0, 0.07f, 0), new Vector3(w - 0.6f, 0.04f, d - 0.6f), new Color(0.52f, 0.52f, 0.5f), 0.01f, default, 0f);
            var walls = Node(root, "Walls", new Vector3(0, 0.05f, 0)).transform;
            var f = facade;
            Tag(f, new Vector3(hw - 3.2f, 1.6f, 0.05f), ctx, 3.2f);
            var fur = Furniture(root);
            int rowsN = Mathf.Clamp(Mathf.FloorToInt((w - 6f) / 3.4f), 1, 4);
            for (int i = 0; i < rowsN; i++)
            {
                float x = hw - 2.2f - i * 3.4f;
                Shelf(fur, new Vector3(x, 0.07f, -1.5f), 90, Mathf.Min(d - 9f, 9f), new Color(0.3f, 0.4f, 0.55f), ctx, "lt_hardware", 0.5f);
            }
            for (int i = 0; i < 6; i++)
            {
                var c = Props.Crate(ctx, fur, new Vector3(-hw + 1.4f + (i % 3) * 1.0f, 0.07f + (i / 3) * 0.82f, hd - 3.2f - (i % 2) * 0.2f), ctx.R(-10f, 10f), Boards * ctx.R(0.8f, 1.05f), 0.8f);
                if (i < 3) Container(ctx, c, i == 0 ? "lt_military" : "lt_hardware", "Crate", 1, 2, null, 0.3f);
            }
            float ox = -hw + 4.6f, oz = -hd + 4.4f;
            Wall(walls, new Vector3(-hw + t, 0, oz), new Vector3(ox, 0, oz), 2.6f, 0.12f, White * 0.9f, new List<Opening> { Opening.Window(2.4f, 1.6f, 1.0f, 1.0f) }, Concrete);
            Wall(walls, new Vector3(ox, 0, oz), new Vector3(ox, 0, -hd + t), 2.6f, 0.12f, White * 0.9f, new List<Opening> { Opening.Door(1.4f, 1.0f, 2.05f) }, Concrete);
            Deco(root, "Ceiling", new Vector3((-hw + ox) * 0.5f, 2.7f, (oz - hd) * 0.5f), new Vector3(ox + hw, 0.1f, oz + hd), White * 0.85f, 0.01f, default, 0f);
            StaffRoom(fur, ctx, "lt_hardware", -hw + t, ox - 0.1f, -hd + t, oz - 0.08f, true);
            Debris(fur, new Vector3(1f, 0.1f, hd - 5f), ctx, 6);
        }

        /// <summary>Profiled steel sheeting: vertical ribs every 0.3 m on the near level, stopped by openings, up the gable.</summary>
        static void Ribs(Kit k, Frame f, float x0, float x1, float y0, float y1, float rise, List<Hole> holes, Color col)
        {
            float half = (x1 - x0) * 0.5f, mid = (x0 + x1) * 0.5f;
            for (float x = x0 + 0.15f; x < x1 - 0.1f; x += 0.3f)
            {
                float bottom = y0;
                foreach (var hl in holes)
                    if (Mathf.Abs(x - hl.x) < hl.w * 0.5f + 0.05f) bottom = Mathf.Max(bottom, hl.Top + 0.02f);
                float top = y1 + (rise > 0f ? rise * (1f - Mathf.Abs(x - mid) / half) - 0.05f : -0.02f);
                if (top - bottom < 0.1f) continue;
                k.Box(L0, "Rib", "metal", f.P(x, (bottom + top) * 0.5f, 0.017f), new Vector3(0.07f, top - bottom, 0.035f), col * 1.04f, f.q, false, 0f, 0f);
            }
        }

        // ================================================================================== petrol station
        static void PetrolStationKit(Transform root, BuildCtx ctx)
        {
            var rng = new System.Random(ctx.rng.Next());
            Color brand = new Color(0.1f, 0.42f, 0.3f), white = new Color(0.86f, 0.86f, 0.84f);
            const string Brand = "VALLEY FUELS";

            // ---------------------------------------------------------------- the kiosk shop (its own kit and detail levels)
            float kw = 10f, kd = 6.5f, kh = 3.3f, t = 0.22f;
            var kiosk = Node(root, "Kiosk", new Vector3(0, 0, -PetrolDepth * 0.5f + kd * 0.5f + 0.5f)).transform;
            Solid(kiosk, "Foundation", new Vector3(0, -1.45f, 0), new Vector3(kw, 3f, kd), Concrete * 0.9f, 0.03f);
            var pal = new Palette
            {
                wallTag = "brick", wall = new Color(0.52f, 0.33f, 0.27f), dressTag = "kerb", dress = new Color(0.72f, 0.71f, 0.67f),
                joinery = new Color(0.55f, 0.57f, 0.58f), door = new Color(0.5f, 0.52f, 0.54f),
            };
            var k = new Kit(kiosk, pal, rng);
            float khw = kw * 0.5f, khd = kd * 0.5f, ktop = kh + 0.1f, kpar = ktop + 0.6f;
            var kf = Frame.Front(khd);
            var door = new Hole(0f, 1.8f, 0f, 2.4f);
            var winL = new Hole(-kw * 0.32f, 2.4f, 0.7f, 1.7f);
            var winR = new Hole(kw * 0.32f, 2.4f, 0.7f, 1.7f);
            Wall(k, Near, kf, -khw, khw, -0.3f, kpar, t, pal.wallTag, pal.wall, new List<Hole> { door, winL, winR }, true);
            foreach (var wn in new[] { winL, winR })
            {
                // aluminium shop glazing: you see the shelves
                WindowIn(k, kf, wn, k.Chance(0.3f) ? WinStyle.Broken : WinStyle.Upvc, t, 0.1f, true, "none", false, Clear, new Color(0.55f, 0.57f, 0.58f));
            }
            FrontDoor(k, kf, door, t, true, "DoorShop", pal.door, "none", false);
            // the fascia band in the brand colour with the name, a white stripe under it
            k.Box(Near, "Fascia", "paint", kf.P(0f, kh - 0.1f, 0.1f), new Vector3(kw + 0.1f, 0.8f, 0.2f), brand, kf.q, false, 0f, 0.012f);
            k.Box(Near, "FasciaStripe", "paint", kf.P(0f, kh - 0.55f, 0.1f), new Vector3(kw + 0.1f, 0.1f, 0.2f), white, kf.q, false, 0f, 0.006f);
            var kFacade = Node(kiosk, "Facade", new Vector3(0, 0, khd)).transform;
            var shopSign = SignPainter.Get("SHOP", brand, new Color(0.95f, 0.94f, 0.9f), (kw + 0.1f) / 0.8f, SignPainter.Style.Box, "OPEN 24 HOURS");
            SignPainter.Face(kFacade, "Text_Sign", new Vector3(0f, kh - 0.1f, 0.205f), Quaternion.identity, kw + 0.1f, 0.8f, shopSign);
            // a cash machine in the wall right of the door, an ice chest and a bin by the door
            k.Box(Near, "ATM", "metal", kf.P(1.6f, 1.25f, 0.06f), new Vector3(0.62f, 0.9f, 0.14f), new Color(0.3f, 0.32f, 0.34f), kf.q, false, 0f, 0.01f);
            k.Box(L0, "ATMScreen", "none", kf.P(1.6f, 1.42f, 0.135f), new Vector3(0.3f, 0.22f, 0.01f), new Color(0.04f, 0.05f, 0.05f), kf.q, false, Glossy, 0f);
            k.Box(Near, "IceChest", "paint", kf.P(-1.6f, 0.5f, 0.55f), new Vector3(1.3f, 1.0f, 0.7f), new Color(0.82f, 0.84f, 0.86f), kf.q, false, 0f, 0.03f);
            k.Collider("IceChestCollider", kf.P(-1.6f, 0.5f, 0.55f), new Vector3(1.3f, 1.0f, 0.7f), kf.q);
            // sides and back: brick, a high window each side, the back door (clear of the cooler and the motoring shelf)
            foreach (float sgn in new[] { -1f, 1f })
            {
                var side = Frame.Side(sgn * khw);
                var sw = new Hole(0f, 1.2f, 1.5f, 0.8f);
                Wall(k, Near, side, -khd + t, khd - t, -0.3f, kpar, t, pal.wallTag, pal.wall, new List<Hole> { sw }, true);
                WindowIn(k, side, sw, WinStyle.Upvc, t, 0.1f, true, "lintel", true);
            }
            var kb = Frame.Back(-khd);
            var kbd = new Hole(-3.8f, 1.0f, 0f, 2.05f);                 // world x +3.8
            Wall(k, Near, kb, -khw, khw, -0.3f, kpar, t, pal.wallTag, pal.wall, new List<Hole> { kbd }, true);
            FrontDoor(k, kb, kbd, t, true, "DoorPanel4", new Color(0.25f, 0.27f, 0.3f), "lintel", true);
            k.Box(All, "Roof", "concrete", new Vector3(0, ktop + 0.05f, 0), new Vector3(kw - t, 0.2f, kd - t), new Color(0.3f, 0.3f, 0.3f), false, 0f, 0f);
            Copings(k, kw, kd, t, kpar, pal);
            k.Box(L2, "Body", pal.wallTag, new Vector3(0, (kpar - 0.3f) * 0.5f, 0), new Vector3(kw, kpar + 0.3f, kd), pal.wall, false, 0f, 0f);
            Rainwater(k, kb, khw - 0.6f, khw - 0.05f, kpar - 0.3f, khw - 0.3f, 0.05f, true, false);
            k.Finish();
            Deco(kiosk, "Floor", new Vector3(0, 0.07f, 0), new Vector3(kw - 0.5f, 0.04f, kd - 0.5f), new Color(0.6f, 0.6f, 0.58f), 0.01f, default, 0f);
            Deco(kiosk, "Ceiling", new Vector3(0, kh + 0.05f, 0), new Vector3(kw - 0.5f, 0.1f, kd - 0.5f), new Color(0.88f, 0.87f, 0.84f), 0.02f, default, 0f).layer = Layers.IgnoreRaycast;
            var fur = Furniture(root);
            float kz = kiosk.localPosition.z;
            Shelf(fur, new Vector3(-1.8f, 0.07f, kz + 0.2f), 0, 3.6f, new Color(0.8f, 0.8f, 0.78f), ctx, "lt_gas", 0.6f);
            Counter(fur, new Vector3(3.3f, 0.07f, kz + 1.2f), -90, 2.4f, brand * 0.9f, new Color(0.3f, 0.3f, 0.32f), ctx, "lt_gas", "Counter");
            var cooler = Cabinet(fur, new Vector3(-2.6f, 0.07f, kz - kd * 0.5f + 0.6f), 0, new Vector3(2.6f, 1.9f, 0.7f), new Color(0.7f, 0.82f, 0.9f));
            Container(ctx, cooler, "lt_gas", "Drinks Cooler", 1, 3, null, 0.15f);
            var parts = Cabinet(fur, new Vector3(1.4f, 0.07f, kz - kd * 0.5f + 0.5f), 0, new Vector3(1.6f, 1.9f, 0.5f), Metal);
            Container(ctx, parts, "lt_garage", "Motoring Shelf", 1, 2, null, 0.2f);

            // ---------------------------------------------------------------- the canopy (its own kit; drawn only)
            float cz = 3.2f;
            var canopy = Node(root, "Forecourt", new Vector3(0, 0, cz)).transform;
            var ck = new Kit(canopy, pal, rng);
            float cw = 15.5f, cd = 9.4f, cy = 4.85f;
            // deck, a fascia band all round (brand, white stripe), soffit light panels (dead)
            ck.Box(All, "CanopyDeck", "metal", new Vector3(0, cy + 0.2f, 0), new Vector3(cw - 0.2f, 0.12f, cd - 0.2f), new Color(0.5f, 0.52f, 0.53f), false, 0f, 0f);
            foreach (var (c, s) in new[] { (new Vector3(0, cy, cd * 0.5f), new Vector3(cw, 0.9f, 0.12f)), (new Vector3(0, cy, -cd * 0.5f), new Vector3(cw, 0.9f, 0.12f)),
                                           (new Vector3(cw * 0.5f, cy, 0), new Vector3(0.12f, 0.9f, cd)), (new Vector3(-cw * 0.5f, cy, 0), new Vector3(0.12f, 0.9f, cd)) })
            {
                ck.Box(All, "CanopyFascia", "paint", c, s, brand, false, 0f, 0.01f);
                // a white stripe 1 cm proud of both faces of the band
                ck.Box(Near, "CanopyStripe", "paint", c + new Vector3(0, -0.3f, 0), new Vector3(s.x + 0.02f, 0.1f, s.z + 0.02f), white, false, 0f, 0f);
            }
            ck.Box(Near, "Soffit", "plaster", new Vector3(0, cy - 0.42f, 0), new Vector3(cw - 0.24f, 0.04f, cd - 0.24f), white * 0.95f, false, 0f, 0f);
            for (int ix = -2; ix <= 2; ix++)
                for (int iz = -1; iz <= 1; iz += 2)
                    if (!(rng.NextDouble() < 0.15))
                        ck.Box(L0, "SoffitLight", "none", new Vector3(ix * 2.9f, cy - 0.445f, iz * 2.2f), new Vector3(1.2f, 0.02f, 0.6f), new Color(0.55f, 0.57f, 0.58f), false, 0.6f, 0f);
            // pillars clad in white panels with a brand band, a concrete plinth each
            foreach (var x in new[] { -6.2f, 6.2f })
                foreach (var z in new[] { -3.2f, 3.2f })
                {
                    ck.Box(Near, "Pillar", "paint", new Vector3(x, 2.25f, z), new Vector3(0.5f, 4.1f, 0.5f), white, false, 0f, 0.02f);
                    ck.Box(Near, "PillarBand", "paint", new Vector3(x, 3.2f, z), new Vector3(0.52f, 0.5f, 0.52f), brand, false, 0f, 0.01f);
                    ck.Box(Near, "PillarPlinth", "kerb", new Vector3(x, 0.15f, z), new Vector3(0.7f, 0.3f, 0.7f), pal.dress, false, 0f, 0.02f);
                    ck.Box(L2, "Pillar", "paint", new Vector3(x, 2.25f, z), new Vector3(0.5f, 4.5f, 0.5f), white, false, 0f, 0f);
                    ck.Collider("PillarCollider", new Vector3(x, 2.3f, z), new Vector3(0.5f, 4.6f, 0.5f));
                }
            ck.Finish();
            // the canopy is a roof over the forecourt, not something to stand on or to catch rays (as the old one)
            foreach (var tr in canopy.GetComponentsInChildren<Transform>(true))
                if (tr.GetComponent<Renderer>()) tr.gameObject.layer = Layers.IgnoreRaycast;
            var cFacade = Node(canopy, "Facade", Vector3.zero).transform;
            // the name over the full length of the front and back bands, above the white stripe
            var cm = SignPainter.Get(Brand, brand, new Color(0.96f, 0.95f, 0.92f), cw / 0.62f, SignPainter.Style.Box);
            SignPainter.Face(cFacade, "Text_Sign", new Vector3(0, cy + 0.12f, cd * 0.5f + 0.065f), Quaternion.identity, cw, 0.62f, cm);
            SignPainter.Face(cFacade, "Text_Sign", new Vector3(0, cy + 0.12f, -cd * 0.5f - 0.065f), Quaternion.Euler(0, 180, 0), cw, 0.62f, cm);

            // ---------------------------------------------------------------- pump islands (searchable pumps, as before)
            int n = 0;
            foreach (var x in new[] { -3.3f, 3.3f })
            {
                Solid(canopy, "Island", new Vector3(x, 0.1f, 0), new Vector3(1.2f, 0.22f, 5.2f), Concrete, 0.04f);
                // crash bollards at both ends of the island, yellow and black
                foreach (var z in new[] { -2.45f, 2.45f })
                {
                    ModelBuilder.Cyl(canopy, "Bollard", new Vector3(x, 0.75f, z), 0.08f, 1.1f, new Color(0.85f, 0.66f, 0.1f));
                    ModelBuilder.Cyl(canopy, "BollardBand", new Vector3(x, 1.05f, z), 0.085f, 0.14f, new Color(0.06f, 0.06f, 0.06f));
                }
                foreach (var z in new[] { -1.3f, 1.3f })
                {
                    var pump = Node(canopy, "PetrolPump", new Vector3(x, 0.2f, z)).transform;
                    Solid(pump, "PumpBody", new Vector3(0, 0.85f, 0), new Vector3(0.75f, 1.7f, 0.5f), white, 0.04f);
                    Deco(pump, "PumpBase", new Vector3(0, 0.12f, 0), new Vector3(0.8f, 0.24f, 0.55f), new Color(0.25f, 0.26f, 0.27f), 0.02f);
                    Deco(pump, "PumpHead", new Vector3(0, 1.82f, 0), new Vector3(0.8f, 0.3f, 0.56f), brand, 0.03f);
                    foreach (float s in new[] { -1f, 1f })
                    {
                        // both faces: a display, a keypad, two holstered nozzles and their hoses
                        Deco(pump, "Screen", new Vector3(s * 0.38f, 1.38f, 0), new Vector3(0.02f, 0.26f, 0.36f), new Color(0.06f, 0.08f, 0.08f), 0.005f, default, 0f, 0.6f);
                        Deco(pump, "Keypad", new Vector3(s * 0.38f, 1.08f, 0.12f), new Vector3(0.02f, 0.14f, 0.1f), new Color(0.2f, 0.2f, 0.21f), 0.004f);
                        foreach (float zz in new[] { -0.14f, 0.14f })
                        {
                            Deco(pump, "Holster", new Vector3(s * 0.4f, 0.82f, zz), new Vector3(0.06f, 0.12f, 0.1f), new Color(0.15f, 0.15f, 0.16f), 0.008f);
                            Deco(pump, "Nozzle", new Vector3(s * 0.45f, 0.86f, zz), new Vector3(0.05f, 0.2f, 0.05f), zz < 0 ? new Color(0.1f, 0.45f, 0.18f) : new Color(0.08f, 0.08f, 0.08f), 0.01f, new Vector3(0, 0, s * 20f));
                            ModelBuilder.Cyl(pump, "Hose", new Vector3(s * 0.43f, 1.2f, zz), 0.018f, 0.75f, new Color(0.05f, 0.05f, 0.05f));
                        }
                    }
                    if (n++ % 2 == 0) Container(ctx, pump.gameObject, "lt_gas", "Petrol Pump", 0, 1, null, 0.35f);
                }
            }

            // ---------------------------------------------------------------- the price pole by the road
            var pole = Node(root, "PriceSign", new Vector3(-PetrolWidth * 0.5f + 1.2f, 0, PetrolDepth * 0.5f - 1.2f)).transform;
            Solid(pole, "Pole", new Vector3(0, 3f, 0), new Vector3(0.3f, 6f, 0.3f), Metal, 0.04f);
            Deco(pole, "PoleBase", new Vector3(0, 0.3f, 0), new Vector3(0.6f, 0.6f, 0.6f), Concrete, 0.03f);
            Deco(pole, "SignBoard", new Vector3(0, 6.2f, 0), new Vector3(2.4f, 1.9f, 0.28f), brand, 0.06f).layer = Layers.IgnoreRaycast;
            var pm = SignPainter.Get(Brand, brand, new Color(0.96f, 0.95f, 0.92f), 2.2f / 1.7f, SignPainter.Style.Board, "UNLEADED 142.9  DIESEL 151.9");
            var f1 = SignPainter.Face(pole, "Text_Price", new Vector3(0, 6.2f, 0.145f), Quaternion.identity, 2.2f, 1.7f, pm);
            var f2 = SignPainter.Face(pole, "Text_Price", new Vector3(0, 6.2f, -0.145f), Quaternion.Euler(0, 180, 0), 2.2f, 1.7f, pm);
            f1.layer = Layers.IgnoreRaycast; f2.layer = Layers.IgnoreRaycast;
        }

        // ================================================================================== shipping container
        /// <summary>
        /// A 20 ft container from the kit: corrugated walls (real ribs), corner castings, top and bottom rails, cross members
        /// under the floor, the doors at the +Z end (one swung open, the other shut with its locking bars). Same size
        /// (6 x 2.5 x 2.6 m, they stack at 2.62 m), colliders and loot as the old one (Buildings.ShippingContainer).
        /// </summary>
        public static void ShippingContainerKit(Transform root, BuildCtx ctx, Color c, bool withLoot)
        {
            var rng = new System.Random(ctx.rng.Next());
            float L = 6f, W = 2.5f, H = 2.6f, hl = L * 0.5f, hw = W * 0.5f;
            var pal = new Palette { wallTag = "metal", wall = c, dressTag = "metal", dress = c * 0.8f, joinery = c, door = c };
            var k = new Kit(root, pal, rng);
            Color dark = new Color(0.12f, 0.12f, 0.12f), rail = c * 0.82f;
            // the old box's colliders: floor, roof (ignores raycasts, as before), both sides, the back
            k.Collider("FloorCollider", new Vector3(0, 0.05f, 0), new Vector3(W, 0.1f, L));
            k.Collider("SideLCollider", new Vector3(-hw, H * 0.5f, 0), new Vector3(0.08f, H, L));
            k.Collider("SideRCollider", new Vector3(hw, H * 0.5f, 0), new Vector3(0.08f, H, L));
            k.Collider("BackCollider", new Vector3(0, H * 0.5f, -hl), new Vector3(W, H, 0.08f));
            var roofCol = new GameObject("RoofCollider");
            roofCol.transform.SetParent(root, false);
            roofCol.transform.localPosition = new Vector3(0, H, 0);
            roofCol.AddComponent<BoxCollider>().size = new Vector3(W, 0.1f, L);
            roofCol.layer = Layers.IgnoreRaycast;
            // the shell inside the ribs, the roof, the plank floor
            foreach (float s in new[] { -1f, 1f })
                k.Box(Near, "Panel", "metal", new Vector3(s * (hw - 0.04f), H * 0.5f, 0), new Vector3(0.03f, H - 0.3f, L - 0.3f), c * 0.96f, false, 0f, 0f);
            k.Box(Near, "Panel", "metal", new Vector3(0, H * 0.5f, -hl + 0.04f), new Vector3(W - 0.3f, H - 0.3f, 0.03f), c * 0.96f, false, 0f, 0f);
            k.Box(Near, "Roof", "metal", new Vector3(0, H - 0.03f, 0), new Vector3(W - 0.1f, 0.04f, L - 0.1f), c * 0.92f, false, 0f, 0f);
            k.Box(Near, "Floor", "planks", new Vector3(0, 0.12f, 0), new Vector3(W - 0.2f, 0.04f, L - 0.2f), new Color(0.42f, 0.33f, 0.24f), false, 0f, 0f);
            // corrugations: ribs on the sides and the back every 0.28 m, pressed panels on the roof
            for (float z = -hl + 0.3f; z < hl - 0.2f; z += 0.28f)
                foreach (float s in new[] { -1f, 1f })
                    k.Box(L0, "Rib", "metal", new Vector3(s * (hw - 0.02f), H * 0.5f, z), new Vector3(0.05f, H - 0.32f, 0.13f), c, false, 0f, 0f);
            for (float x = -hw + 0.3f; x < hw - 0.2f; x += 0.28f)
                k.Box(L0, "Rib", "metal", new Vector3(x, H * 0.5f, -hl + 0.02f), new Vector3(0.13f, H - 0.32f, 0.05f), c, false, 0f, 0f);
            for (float z = -hl + 0.4f; z < hl - 0.3f; z += 0.5f)
                k.Box(L0, "RoofDent", "metal", new Vector3(0, H - 0.005f, z), new Vector3(W - 0.2f, 0.02f, 0.22f), c * 0.95f, false, 0f, 0f);
            // the frame: corner posts, castings, top and bottom rails, cross members under the floor
            foreach (float sx in new[] { -1f, 1f })
                foreach (float sz in new[] { -1f, 1f })
                {
                    k.Box(Near, "CornerPost", "metal", new Vector3(sx * (hw - 0.07f), H * 0.5f, sz * (hl - 0.07f)), new Vector3(0.15f, H - 0.3f, 0.15f), rail, false, 0f, 0.004f);
                    foreach (float y in new[] { 0.08f, H - 0.08f })
                        k.Box(Near, "Casting", "metal", new Vector3(sx * (hw - 0.09f), y, sz * (hl - 0.09f)), new Vector3(0.18f, 0.16f, 0.18f), dark, false, 0f, 0.006f);
                }
            foreach (float s in new[] { -1f, 1f })
                foreach (float y in new[] { 0.1f, H - 0.08f })
                {
                    float rh = y < 1f ? 0.2f : 0.16f;
                    k.Box(Near, "Rail", "metal", new Vector3(s * (hw - 0.06f), y, 0), new Vector3(0.12f, rh, L - 0.36f), rail, false, 0f, 0.004f);
                    k.Box(Near, "Rail", "metal", new Vector3(0, y, s * (hl - 0.06f)), new Vector3(W - 0.36f, rh, 0.12f), rail, false, 0f, 0.004f);
                }
            for (float z = -hl + 0.5f; z < hl - 0.3f; z += 0.6f)
                k.Box(L0, "CrossMember", "metal", new Vector3(0, 0.05f, z), new Vector3(W - 0.3f, 0.1f, 0.08f), dark, false, 0f, 0f);
            // the doors at +Z: the right leaf shut with two locking bars, the left swung open against the side
            float dw = (W - 0.3f) * 0.5f;
            k.Box(Near, "DoorShut", "metal", new Vector3(dw * 0.5f, H * 0.5f, hl - 0.04f), new Vector3(dw - 0.02f, H - 0.3f, 0.05f), c * 0.93f, false, 0f, 0.004f);
            for (int i = 0; i < 2; i++)
            {
                float bx = dw * (0.25f + i * 0.5f);
                k.Cyl(L0, "LockBar", "metal", new Vector3(bx, H * 0.5f, hl + 0.02f), 0.018f, H - 0.35f, dark, Quaternion.identity);
                k.Box(L0, "LockHandle", "metal", new Vector3(bx + 0.08f, 1.15f, hl + 0.04f), new Vector3(0.18f, 0.03f, 0.03f), dark, false, 0f, 0f);
            }
            var hinge = new Vector3(-hw + 0.15f, 0, hl);
            var drot = Quaternion.Euler(0, -100f, 0);
            var dc = hinge + drot * new Vector3(dw * 0.5f, H * 0.5f, 0.03f);
            k.Box(Near, "DoorOpen", "metal", dc, new Vector3(dw - 0.02f, H - 0.3f, 0.05f), c * 0.9f, drot, false, 0f, 0.004f);
            k.Collider("DoorOpenCollider", dc, new Vector3(dw, H - 0.3f, 0.06f), drot);
            // far version
            k.Box(L2, "Body", "metal", new Vector3(0, H * 0.5f, 0), new Vector3(W, H, L), c, false, 0f, 0f);
            k.Finish(0.25f, 0.06f, 0.006f);
            if (withLoot)
            {
                var crate = Props.Crate(ctx, root, new Vector3(0.4f, 0.1f, -L * 0.5f + 0.8f), 10, DarkOlive, 0.8f);
                Container(ctx, crate, "lt_military", "Military Crate", 1, 3, new Vector3(0, 0.6f, 0.8f), 0.1f);
                LootPoint(ctx, root, new Vector3(-0.5f, 0.15f, 0.5f), "lt_military", 0.55f);
            }
        }
    }
}
