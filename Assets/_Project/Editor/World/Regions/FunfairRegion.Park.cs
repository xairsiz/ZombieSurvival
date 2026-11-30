using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEngine;

namespace ZS.EditorTools.World
{
    // The pleasure park around the rides: ground, fence and gates, arcades, stalls, kiosks, toilets, the showmen's
    // yard, the pier-gate crescendo, HordeEntry climb-in pockets, the outbreak's dressing, zones and spawners.
    public partial class FunfairRegion
    {
        const float ParkW = -165f, ParkE = 165f, ParkS = 17f, ParkN = 172f;

        // ================================================================ ground, fence, gates, toilets
        void BuildParkFrame()
        {
            var park = Node(front, "PleasurePark", Vector3.zero);
            for (float u = ParkW; u < ParkE; u += 30f)
            for (float v = ParkS; v < ParkN; v += 31f)
                fm.Box(new Vector3(u + 15f, -0.12f, v + 15.5f), new Vector3(30f, 0.3f, 31f), M("asphalt"));
            Col(park, new Vector3(0f, -0.12f, (ParkS + ParkN) * 0.5f), new Vector3(ParkE - ParkW, 0.3f, ParkN - ParkS));
            // the paved avenue from gate to gate and the plaza at its centre
            fm.Box(new Vector3(0f, -0.08f, (ParkS + ParkN) * 0.5f), new Vector3(12f, 0.3f, ParkN - ParkS), M("paving"));
            fm.Lathe(new Vector3(0f, 0f, 95f), new[] { new Vector2(15f, -0.1f), new Vector2(15f, 0.08f), new Vector2(0f, 0.08f) }, M("paving"), 32);
            fm.Emit(park, "ParkGround");

            // palisade fence: posts, rails and pales, gaps at the two gates
            var fence = Node(park, "Fence", Vector3.zero);
            void FenceRun(Vector3 a, Vector3 b)
            {
                float len = Vector3.Distance(a, b);
                if (len < 0.5f) return;
                var dir = (b - a) / len;
                for (float s = 0f; s <= len; s += 2.6f) fm.Box(a + dir * s + Vector3.up * 1.1f, new Vector3(0.1f, 2.2f, 0.1f), M("seaIron"));
                foreach (float y in new[] { 0.35f, 1.75f }) fm.Beam(a + Vector3.up * y, b + Vector3.up * y, 0.05f, 0.08f, M("seaIron"));
                for (float s = 0.15f; s < len; s += 0.32f)
                {
                    var p = a + dir * s;
                    fm.Box(p + Vector3.up * 1.0f, new Vector3(0.035f, 2.0f, 0.035f), Quaternion.LookRotation(dir), M("seaIron"));
                    fm.Box(p + Vector3.up * 2.05f, new Vector3(0.05f, 0.1f, 0.05f), Quaternion.Euler(0f, 45f, 0f), M("seaIron"));
                }
                Col(fence, (a + b) * 0.5f + Vector3.up * 1.1f, new Vector3(0.12f, 2.2f, len), Quaternion.LookRotation(dir));
            }
            FenceRun(new Vector3(ParkW, 0f, ParkS), new Vector3(-7f, 0f, ParkS));
            FenceRun(new Vector3(7f, 0f, ParkS), new Vector3(ParkE, 0f, ParkS));
            FenceRun(new Vector3(ParkE, 0f, ParkS), new Vector3(ParkE, 0f, ParkN));
            FenceRun(new Vector3(ParkE, 0f, ParkN), new Vector3(6f, 0f, ParkN));
            FenceRun(new Vector3(-6f, 0f, ParkN), new Vector3(ParkW, 0f, ParkN));
            FenceRun(new Vector3(ParkW, 0f, ParkN), new Vector3(ParkW, 0f, ParkS));
            fm.Emit(fence, "Palisade");

            MainGate(park);
            NorthGate(park);
            Toilets(park, new Vector3(150f, 0f, 30f));
        }

        void MainGate(Transform park)
        {
            var g = Node(park, "MainGate", new Vector3(0f, 0f, ParkS));
            foreach (float sx in new[] { -1f, 1f })
            {
                var c = new Vector3(sx * 8.5f, 0f, 0f);
                // art-deco pylons, stepped, with a ticket window each
                fm.Box(c + Vector3.up * 4.5f, new Vector3(3.4f, 9f, 3.4f), M("plasterPink"));
                fm.Box(c + Vector3.up * 9.6f, new Vector3(2.6f, 1.2f, 2.6f), M("plasterPink"));
                fm.Box(c + Vector3.up * 10.8f, new Vector3(1.6f, 1.2f, 1.6f), M("plaster"));
                fm.Box(c + new Vector3(0f, 1.5f, -1.72f), new Vector3(1.4f, 1.0f, 0.04f), M("windowLit"));
                fm.Box(c + new Vector3(0f, 0.95f, -1.9f), new Vector3(1.6f, 0.08f, 0.4f), M("timber"));
                for (float y = 3f; y < 9f; y += 1.5f) fm.Box(c + new Vector3(0f, y, -1.71f), new Vector3(3.42f, 0.08f, 0.03f), M("plaster"));
                // art-deco fluting up each face, a cream cap band and a dark plinth
                for (int k = -1; k <= 1; k++)
                {
                    fm.Box(c + new Vector3(k * 0.9f, 5.6f, -1.76f), new Vector3(0.22f, 6.4f, 0.12f), M("plaster"));
                    fm.Box(c + new Vector3(sx * 1.76f, 5.6f, k * 0.9f), new Vector3(0.12f, 6.4f, 0.22f), M("plaster"));
                }
                fm.Box(c + Vector3.up * 9.05f, new Vector3(3.6f, 0.3f, 3.6f), M("plaster"));
                fm.Box(c + Vector3.up * 0.35f, new Vector3(3.6f, 0.7f, 3.6f), M("granite"));
                BulbLine(glow, c + new Vector3(-1.75f, 0.5f, -1.75f), c + new Vector3(-1.75f, 8.9f, -1.75f), 0.3f, "bulbWarm");
                BulbLine(glow, c + new Vector3(1.75f, 0.5f, -1.75f), c + new Vector3(1.75f, 8.9f, -1.75f), 0.3f, "bulbWarm");
                BulbLine(glow, c + new Vector3(-0.85f, 11.45f, -0.85f), c + new Vector3(0.85f, 11.45f, -0.85f), 0.25f, "ledMagenta");
                Col(g, c + Vector3.up * 5.5f, new Vector3(3.4f, 11f, 3.4f));
                Loot(g, c + new Vector3(0f, 1f, 0.6f), "lt_store", 0.5f);
            }
            // the arch board and its sunburst of LEDs
            var b = new Vector3(0f, 8.6f, 0f);
            fm.Box(b, new Vector3(14f, 2.8f, 0.4f), M("plyRed"));
            fm.Box(b + new Vector3(0f, 0f, 0.25f), new Vector3(14.4f, 3.1f, 0.06f), M("gold"));   // the frame sits behind the board
            fm.Box(b + new Vector3(0f, 2.4f, 0f), new Vector3(9f, 2.2f, 0.3f), M("plyCream"));
            FunText.Bulbs(glow, "HEULWEN", b + new Vector3(0f, 0.45f, -0.3f), Vector3.right, Vector3.up, 1.5f, M("bulbWarm"), M("bulbDead"), rng);
            FunText.Neon(glow, "PLEASURE BEACH", b + new Vector3(0f, -0.95f, -0.3f), Vector3.right, Vector3.up, 0.55f, M("neonCyan"));
            FunText.Bulbs(glow, "HEULWEN", b + new Vector3(0f, 0.45f, 0.25f), Vector3.left, Vector3.up, 1.5f, M("bulbWarm"), M("bulbDead"), rng);
            for (int r = 0; r < 15; r++)
            {
                float a = Mathf.Lerp(8f, 172f, r / 14f) * Mathf.Deg2Rad;
                var o = b + new Vector3(0f, 1.4f, -0.22f);
                BulbLine(glow, o + new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * 1.2f, o + new Vector3(Mathf.Cos(a) * 4.4f, Mathf.Sin(a) * 2.8f, 0f), 0.4f, r % 2 == 0 ? "ledMagenta" : "bulbWarm", 0.06f);
            }
            Col(g, b + Vector3.up * 1f, new Vector3(14f, 5f, 0.5f));
            // turnstiles
            for (int t = 0; t < 6; t++)
            {
                var p = new Vector3(-5f + t * 2f, 0f, 0.5f);
                fm.Box(p + Vector3.up * 0.5f, new Vector3(0.35f, 1f, 0.8f), M("steelPlate"));
                for (int k = 0; k < 3; k++)
                {
                    float a = k * 120f * Mathf.Deg2Rad;
                    fm.Cyl(p + new Vector3(0.2f, 0.85f, 0f), p + new Vector3(0.2f + Mathf.Cos(a) * 0.55f, 0.85f + Mathf.Sin(a) * 0.3f, Mathf.Sin(a) * 0.4f), 0.025f, M("steelPlate"), 5);
                }
                Col(g, p + Vector3.up * 0.5f, new Vector3(0.35f, 1f, 0.8f));
            }
            fm.Emit(g, "Gate");
            glow.Emit(g, "GateLights", false);
            AddLight(g, new Vector3(0f, 6f, -4f), new Color(1f, 0.66f, 0.4f), 3f, 20f);
        }

        void NorthGate(Transform park)
        {
            var g = Node(park, "NorthGate", new Vector3(0f, 0f, ParkN));
            foreach (float sx in new[] { -1f, 1f })
            {
                fm.Box(new Vector3(sx * 7f, 3f, 0f), new Vector3(1.6f, 6f, 1.6f), M("plasterPink"));
                Col(g, new Vector3(sx * 7f, 3f, 0f), new Vector3(1.6f, 6f, 1.6f));
            }
            fm.Box(new Vector3(0f, 6.4f, 0f), new Vector3(15.6f, 1.4f, 0.3f), M("plyRed"));
            FunText.Bulbs(glow, "HEULWEN PLEASURE BEACH", new Vector3(0f, 6.4f, 0.2f), Vector3.left, Vector3.up, 0.6f, M("bulbWarm"), M("bulbDead"), rng, 0.12f);
            FunText.Bulbs(glow, "HEULWEN PLEASURE BEACH", new Vector3(0f, 6.4f, -0.2f), Vector3.right, Vector3.up, 0.6f, M("bulbWarm"), M("bulbDead"), rng, 0.12f);
            Col(g, new Vector3(0f, 6.4f, 0f), new Vector3(15.6f, 1.4f, 0.3f));
            fm.Emit(g, "Gate");
            glow.Emit(g, "GateLights", false);
        }

        void Toilets(Transform park, Vector3 p)
        {
            var t = Node(park, "Toilets", p, 180f);
            var walls = Node(t, "Walls", Vector3.zero);
            Wall(fm, walls, new Vector3(-5f, 0f, -3f), new Vector3(5f, 0f, -3f), 3.2f, 0.25f, M("brick"), new Vector4(2.5f, 1.2f, 2.2f, 0f), new Vector4(7.5f, 1.2f, 2.2f, 0f));
            Wall(fm, walls, new Vector3(5f, 0f, 3f), new Vector3(-5f, 0f, 3f), 3.2f, 0.25f, M("brick"));
            Wall(fm, walls, new Vector3(-5f, 0f, 3f), new Vector3(-5f, 0f, -3f), 3.2f, 0.25f, M("brick"));
            Wall(fm, walls, new Vector3(5f, 0f, -3f), new Vector3(5f, 0f, 3f), 3.2f, 0.25f, M("brick"));
            Wall(fm, walls, new Vector3(0f, 0f, -3f), new Vector3(0f, 0f, 3f), 3.2f, 0.15f, M("plasterMint"));
            fm.Box(new Vector3(0f, 3.35f, 0f), new Vector3(10.6f, 0.3f, 6.6f), M("concrete"));
            fm.Box(new Vector3(0f, 0.04f, 0f), new Vector3(9.6f, 0.08f, 5.6f), M("floor"));
            for (int i = 0; i < 3; i++)
            foreach (float sx in new[] { -1f, 1f })
            {
                float x = sx * (1.2f + i * 1.2f);
                fm.Box(new Vector3(x - 0.6f * sx, 1.0f, 1.6f), new Vector3(0.05f, 2f, 2.6f), M("plasterMint"));
                fm.Box(new Vector3(x, 0.25f, 2.4f), new Vector3(0.45f, 0.45f, 0.6f), M("paintWhite"));
            }
            fm.Box(new Vector3(0f, 3.0f, -3.15f), new Vector3(5f, 0.5f, 0.06f), M("plyCream"));
            FunText.Bulbs(glow, "TOILEDAU TOILETS", new Vector3(0f, 3.0f, -3.2f), Vector3.right, Vector3.up, 0.3f, M("bulbWarm"), M("bulbDead"), rng, 0.2f);
            fm.Emit(t, "Toilets");
            glow.Emit(t, "Sign", false);
            Col(t, new Vector3(0f, 3.35f, 0f), new Vector3(10.6f, 0.3f, 6.6f));
            Loot(t, new Vector3(-2.5f, 0.1f, 0.5f), "lt_house", 0.5f);
            Loot(t, new Vector3(2.5f, 0.1f, 0.5f), "lt_clinic", 0.35f);
        }

        // ================================================================ dressing between the rides
        /// <summary>
        /// The first photos showed the park as islands of rides on dark asphalt. Fairs are crowded with small
        /// things: festoon poles along the avenue, lamp standards, benches and bins, a kiddie ride, a high striker,
        /// more side stalls and food.
        /// </summary>
        void BuildParkDressing()
        {
            var d = Node(front, "ParkDressing", Vector3.zero);
            // festoon poles both sides of the avenue, bulb strings along and zig-zagging across
            Vector3? prevL = null, prevR = null;
            for (float v = ParkS + 8f; v < ParkN - 4f; v += 15f)
            {
                var pl = new Vector3(-7.2f, 0f, v); var pr = new Vector3(7.2f, 0f, v);
                foreach (var p in new[] { pl, pr })
                {
                    fm.Cyl(p, p + Vector3.up * 5.2f, 0.07f, M("paintCream"), 8, true, 0.05f);
                    fm.Box(p + Vector3.up * 0.4f, new Vector3(0.3f, 0.8f, 0.3f), M("paintRed"));
                    Col(d, p + Vector3.up * 2.6f, new Vector3(0.2f, 5.2f, 0.2f));
                }
                var tl = pl + Vector3.up * 5.1f; var tr = pr + Vector3.up * 5.1f;
                Festoon(tl, tr, 0.7f, 0.45f);
                if (prevL.HasValue) { Festoon(prevL.Value, tl, 0.9f, 0.5f); Festoon(prevR.Value, tr, 0.9f, 0.5f); Festoon(prevL.Value, tr, 1.1f, 0.55f); }
                prevL = tl; prevR = tr;
                glow.Bulb(tl + Vector3.up * 0.15f, 0.09f, M("ledMagenta"));
                glow.Bulb(tr + Vector3.up * 0.15f, 0.09f, M("ledCyan"));
            }
            // lamp standards round the rides (2700 K globes, a few dead)
            var lamps = new[] { (-40f, 70f), (-90f, 70f), (-100f, 120f), (-40f, 125f), (20f, 75f), (65f, 30f), (120f, 70f), (75f, 75f), (110f, 120f), (155f, 120f), (-125f, 30f), (-30f, 30f), (60f, 112f), (-140f, 80f), (140f, 45f), (30f, 160f) };
            foreach (var (u, v) in lamps)
            {
                var p = new Vector3(u, 0f, v);
                Lamp(fm, glow, p, R(0f, 90f), 4.2f, Chance(0.75f));
                Col(d, p + Vector3.up * 2.1f, new Vector3(0.25f, 4.2f, 0.25f));
            }
            // benches facing the avenue, bins beside them
            for (int k = 0; k < 6; k++)
            foreach (float sx in new[] { -1f, 1f })
            {
                float v = 40f + k * 22f;
                FunMat.Model("painted_wooden_bench", d, new Vector3(sx * 9.4f, 0f, v), sx < 0 ? 90f : -90f);
                if (k % 2 == 0)
                {
                    Props.LitterBin(ctx.build, d, new Vector3(sx * 9.2f, 0f, v + 1.8f), Chance(0.3f));
                    MeshCombiner.CombineExcluding(d.GetChild(d.childCount - 1), null);
                }
            }
            fm.Emit(d, "Poles");                       // flush before any sub-node emits
            glow.Emit(d, "FestoonsAndLamps", false);
            // the teacups: a kiddie ride of spinning cups under a little striped canopy
            var tc = Node(d, "Teacups", new Vector3(78f, 0f, 92f));
            fm.Lathe(Vector3.zero, new[] { new Vector2(6.2f, 0f), new Vector2(6.2f, 0.4f), new Vector2(0f, 0.4f) }, M("plyCream"), 28);
            string[] cupCols = { "paintPink", "paintTeal", "paintCream", "paintRed", "paintBlue", "paintYellow" };
            for (int k = 0; k < 6; k++)
            {
                float a = k * Mathf.PI / 3f;
                var c = new Vector3(Mathf.Cos(a) * 3.9f, 0.4f, Mathf.Sin(a) * 3.9f);
                fm.Lathe(c, new[] { new Vector2(0.55f, 0f), new Vector2(0.95f, 0.25f), new Vector2(1.05f, 0.85f), new Vector2(0.95f, 0.85f), new Vector2(0.85f, 0.35f), new Vector2(0f, 0.3f) }, M(cupCols[k]), 14);
                fm.Cyl(c + Vector3.up * 0.3f, c + Vector3.up * 0.75f, 0.06f, M("chrome"), 6);
                fm.Cyl(c + Vector3.up * 0.75f, c + Vector3.up * 0.8f, 0.3f, M("chrome"), 10);
                Col(tc, c + Vector3.up * 0.45f, new Vector3(1.9f, 0.9f, 1.9f));
            }
            for (int k = 0; k < 6; k++)
            {
                float a = (k + 0.5f) * Mathf.PI / 3f;
                fm.Cyl(new Vector3(Mathf.Cos(a) * 6f, 0.4f, Mathf.Sin(a) * 6f), new Vector3(Mathf.Cos(a) * 6f, 3.4f, Mathf.Sin(a) * 6f), 0.08f, M("paintCream"), 6);
            }
            for (int s = 0; s < 12; s++)
                fm.Lathe(Vector3.zero, new[] { new Vector2(6.6f, 3.4f), new Vector2(0f, 5.2f) }, M(s % 2 == 0 ? "canvasRed" : "canvasWhite"), 2, s * 30f, s * 30f + 30f);
            for (int i = 0; i < 48; i++) { float a = i * Mathf.PI * 2f / 48f; glow.Bulb(new Vector3(Mathf.Cos(a) * 6.65f, 3.36f, Mathf.Sin(a) * 6.65f), 0.05f, M(i % 4 == 0 ? "ledCyan" : "bulbWarm")); }
            Col(tc, new Vector3(0f, 0.2f, 0f), new Vector3(12.4f, 0.4f, 8.8f));
            Col(tc, new Vector3(0f, 0.2f, 0f), new Vector3(8.8f, 0.4f, 12.4f));
            fm.Emit(tc, "Teacups");
            glow.Emit(tc, "TeacupLights", false);
            // a high striker: hammer, puck track and the bell
            var hsk = Node(d, "HighStriker", new Vector3(-26f, 0f, 58f), 90f);
            fm.Box(new Vector3(0f, 0.15f, 0f), new Vector3(1.4f, 0.3f, 1.4f), M("plyRed"));
            fm.Box(new Vector3(0f, 3.6f, -0.4f), new Vector3(0.5f, 7f, 0.12f), M("plyCream"));
            fm.Cyl(new Vector3(0f, 0.3f, -0.3f), new Vector3(0f, 7f, -0.3f), 0.025f, M("steelPlate"), 5);
            fm.Sphere(new Vector3(0f, 7.25f, -0.3f), new Vector3(0.25f, 0.18f, 0.25f), M("brass"), 10, 5);
            for (int k = 0; k < 12; k++) glow.Box(new Vector3(0f, 1.0f + k * 0.5f, -0.33f), new Vector3(0.36f, 0.12f, 0.02f), M(k > 8 ? "ledMagenta" : "bulbWarm"));
            fm.Beam(new Vector3(0.8f, 0.05f, 0.6f), new Vector3(0.2f, 0.05f, 1.6f), 0.05f, 0.05f, M("timber"));
            fm.Box(new Vector3(0.15f, 0.12f, 1.7f), new Vector3(0.35f, 0.2f, 0.2f), M("rust"));
            fm.Emit(hsk, "Striker");
            glow.Emit(hsk, "StrikerLights", false);
            Col(hsk, new Vector3(0f, 3.5f, -0.4f), new Vector3(0.6f, 7f, 0.3f));
            // more side stalls and food on the empty ground
            Stall(d, new Vector3(-128f, 0f, 42f), 90f, "HOOPLA", 3);
            Stall(d, new Vector3(128f, 0f, 72f), -90f, "COCONUT SHY", 1);
            Stall(d, new Vector3(-122f, 0f, 104f), 0f, "SHOOTING", 2);
            Stall(d, new Vector3(-36f, 0f, 92f), -90f, "HOOK A DUCK", 0);
            Kiosk(d, new Vector3(66f, 0f, 114f), 180f, "HOT DOGS");
            Kiosk(d, new Vector3(-62f, 0f, 146f), 90f, "CANDY FLOSS");
            Kiosk(d, new Vector3(110f, 0f, 22f), 0f, "ICE CREAM");
        }

        // ================================================================ amusement arcades
        void BuildArcades()
        {
            Arcade(-195f, "DRAGONS DEN", "AMUSEMENTS", "neonPink", "neonCyan", "plasterMint");
            Arcade(195f, "GOLDEN SANDS", "AMUSEMENTS", "neonCyan", "neonPink", "plasterYellow");
        }

        void Arcade(float u, string title, string sub, string neonA, string neonB, string wall)
        {
            var a = Node(front, "Arcade_" + title.Replace(" ", ""), new Vector3(u, 0f, 18f));
            const float hw = 18f, d = 22f, h = 6.5f;
            var walls = Node(a, "Walls", Vector3.zero);
            // open front of four bays (z = 0), solid sides and back with a back door
            Wall(fm, walls, new Vector3(-hw, 0f, d), new Vector3(-hw, 0f, 0f), h, 0.3f, M(wall));
            Wall(fm, walls, new Vector3(hw, 0f, 0f), new Vector3(hw, 0f, d), h, 0.3f, M(wall));
            Wall(fm, walls, new Vector3(hw, 0f, d), new Vector3(-hw, 0f, d), h, 0.3f, M(wall), new Vector4(26f, 1.2f, 2.2f, 0f));
            for (int p = 0; p <= 4; p++)
            {
                float x = -hw + p * 9f;
                fm.Box(new Vector3(x, h * 0.5f, 0.2f), new Vector3(1f, h, 0.6f), M(wall));
                Col(a, new Vector3(x, h * 0.5f, 0.2f), new Vector3(1f, h, 0.6f));
            }
            // shutters: one bay shut, one half down, the rest open with the glass smashed out
            fm.Box(new Vector3(-hw + 4.5f, 3.3f, 0.1f), new Vector3(8f, 4.2f, 0.08f), M("shutter"));
            Col(a, new Vector3(-hw + 4.5f, 2.1f, 0.1f), new Vector3(8f, 4.2f, 0.1f));
            fm.Box(new Vector3(hw - 13.5f, 4.6f, 0.1f), new Vector3(8f, 1.8f, 0.08f), M("shutter"));
            for (int s = 0; s < 4; s++) fm.Box(new Vector3(-hw + 4.5f + s * 9f, 5.85f, 0.35f), new Vector3(8.2f, 0.7f, 0.7f), M("steelPlate"));
            // the frontage: a tall stepped art-deco fascia with the name in tube and an LED border
            fm.Box(new Vector3(0f, h + 1.6f, 0.15f), new Vector3(hw * 2f + 0.6f, 3.2f, 0.4f), M(wall));
            fm.Box(new Vector3(0f, h + 3.8f, 0.15f), new Vector3(16f, 1.4f, 0.4f), M(wall));
            fm.Box(new Vector3(0f, h + 4.9f, 0.15f), new Vector3(7f, 0.9f, 0.4f), M(wall));
            FunText.Neon(glow, title, new Vector3(0f, h + 1.9f, -0.12f), Vector3.right, Vector3.up, 1.9f, M(neonA));
            FunText.Neon(glow, sub, new Vector3(0f, h + 3.75f, -0.12f), Vector3.right, Vector3.up, 0.75f, M(neonB));
            BulbLine(glow, new Vector3(-hw - 0.2f, h + 3.15f, -0.1f), new Vector3(hw + 0.2f, h + 3.15f, -0.1f), 0.32f, "bulbWarm");
            BulbLine(glow, new Vector3(-hw - 0.2f, h + 0.05f, -0.1f), new Vector3(hw + 0.2f, h + 0.05f, -0.1f), 0.32f, "bulbWarm");
            BulbLine(glow, new Vector3(-8f, h + 4.45f, -0.1f), new Vector3(8f, h + 4.45f, -0.1f), 0.32f, neonB == "neonPink" ? "ledMagenta" : "ledCyan");
            fm.Box(new Vector3(0f, h + 0.15f, d * 0.5f), new Vector3(hw * 2f + 0.4f, 0.3f, d + 0.4f), M("corrugatedPaint"));
            Col(a, new Vector3(0f, h + 0.15f, d * 0.5f), new Vector3(hw * 2f + 0.4f, 0.3f, d + 0.4f));
            Col(a, new Vector3(0f, h + 2.5f, 0.15f), new Vector3(hw * 2f + 0.6f, 5f, 0.4f));
            // inside: carpet, a dark ceiling with light panels, neon strips round the walls
            fm.Box(new Vector3(0f, 0.04f, d * 0.5f), new Vector3(hw * 2f - 0.4f, 0.08f, d - 0.4f), M("carpet"));
            fm.Box(new Vector3(0f, h - 0.1f, d * 0.5f), new Vector3(hw * 2f - 0.4f, 0.1f, d - 0.4f), M("plasterDark"));
            for (int i = 0; i < 4; i++)
            for (int j = 0; j < 3; j++)
            {
                if ((i + j) % 3 == 1) continue;   // dead tubes
                glow.Box(new Vector3(-12f + i * 8f, h - 0.17f, 4f + j * 7f), new Vector3(2.4f, 0.04f, 0.5f), M("panelLight"));
            }
            foreach (float sx in new[] { -1f, 1f }) fm.Cyl(new Vector3(sx * (hw - 0.25f), h - 0.6f, 1f), new Vector3(sx * (hw - 0.25f), h - 0.6f, d - 0.5f), 0.03f, M(sx < 0 ? neonA : neonB), 5, false);
            // fruit machines along the side walls
            string[] screens = { "screenPurple", "screenBlue", "screenOrange" };
            foreach (float sx in new[] { -1f, 1f })
                for (float z = 2f; z < d - 2f; z += 0.85f)
                {
                    var p = new Vector3(sx * (hw - 0.7f), 0f, z);
                    bool tipped = Chance(0.08f);
                    if (tipped)
                    {
                        fm.Box(p + new Vector3(-sx * 1.2f, 0.32f, 0f), new Vector3(1.9f, 0.62f, 0.75f), M("paintBlack"));
                        continue;
                    }
                    fm.Box(p + Vector3.up * 0.95f, new Vector3(0.62f, 1.9f, 0.75f), M(Chance(0.5f) ? "paintBlack" : "paintRed"));
                    if (Chance(0.85f)) glow.Box(p + new Vector3(-sx * 0.32f, 1.25f, 0f), new Vector3(0.02f, 0.5f, 0.55f), M(screens[Ri(0, 3)]));
                    glow.Box(p + new Vector3(-sx * 0.32f, 1.82f, 0f), new Vector3(0.02f, 0.18f, 0.6f), M(Chance(0.5f) ? "ledMagenta" : "ledCyan"));
                    Col(a, p + Vector3.up * 0.95f, new Vector3(0.62f, 1.9f, 0.75f));
                }
            // penny falls islands in the middle
            for (int k = 0; k < 3; k++)
            foreach (float zz in new[] { 6f, 13f })
            {
                var c = new Vector3(-10f + k * 10f, 0f, zz);
                fm.Box(c + Vector3.up * 0.55f, new Vector3(4.4f, 1.1f, 2.6f), M("paintCream"));
                fm.Box(c + Vector3.up * 1.5f, new Vector3(4.2f, 0.8f, 2.4f), M("glass"));
                fm.Box(c + Vector3.up * 2.15f, new Vector3(4.4f, 0.5f, 2.6f), M("paintRed"));
                glow.Box(c + new Vector3(0f, 2.15f, -1.31f), new Vector3(3.8f, 0.3f, 0.02f), M("screenOrange"));
                glow.Box(c + new Vector3(0f, 2.15f, 1.31f), new Vector3(3.8f, 0.3f, 0.02f), M("screenOrange"));
                for (int q = 0; q < 14; q++) fm.Cyl(c + new Vector3(R(-1.9f, 1.9f), 1.16f, R(-1.1f, 1.1f)), c + new Vector3(0f, 0.004f, 0f) + new Vector3(R(-1.9f, 1.9f), 1.17f, R(-1.1f, 1.1f)), 0.012f, M("gold"), 6);
                Col(a, c + Vector3.up * 1.2f, new Vector3(4.4f, 2.4f, 2.6f));
            }
            // claw cranes by the door, the change booth at the back, the prize counter
            for (int k = 0; k < 3; k++)
            {
                var c = new Vector3(hw - 12f + k * 1.3f, 0f, 2.2f);
                fm.Box(c + Vector3.up * 0.45f, new Vector3(1.15f, 0.9f, 1.1f), M("paintPink"));
                fm.Box(c + Vector3.up * 1.55f, new Vector3(1.1f, 1.3f, 1.05f), M("glass"));
                for (int q = 0; q < 5; q++) fm.Sphere(c + new Vector3(R(-0.35f, 0.35f), 1.0f, R(-0.35f, 0.35f)), Vector3.one * 0.16f, M(Pick(new[] { "fur", "furPink", "furBlue" })), 6, 4);
                glow.Box(c + Vector3.up * 2.35f, new Vector3(1.15f, 0.3f, 1.1f), M("neonCyan"));
                Col(a, c + Vector3.up * 1.2f, new Vector3(1.15f, 2.4f, 1.1f));
            }
            fm.Emit(a, "ArcadeShell");   // before the booth: Emit flushes everything gathered so far
            glow.Emit(a, "ArcadeNeon", false);
            var cb = Node(a, "ChangeBooth", new Vector3(0f, 0f, d - 3.2f));
            fm.Box(new Vector3(0f, 0.55f, 0f), new Vector3(3.4f, 1.1f, 2.2f), M("paintCream"));
            fm.Box(new Vector3(0f, 1.7f, -1.05f), new Vector3(3.4f, 1.2f, 0.04f), M("glass"));
            fm.Box(new Vector3(0f, 2.6f, 0f), new Vector3(3.6f, 0.5f, 2.4f), M("paintRed"));
            FunText.Bulbs(glow, "CHANGE", new Vector3(0f, 2.6f, -1.25f), Vector3.right, Vector3.up, 0.38f, M("bulbWarm"));
            fm.Emit(cb, "Booth"); glow.Emit(cb, "Sign", false);
            var cbc = Col(cb, new Vector3(0f, 0.55f, 0f), new Vector3(3.4f, 1.1f, 2.2f), 0f, "ChangeCounter");
            BuildKit.Container(ctx.build, cbc, "lt_store", "Change Booth", 1, 3, null, 0.15f);
            fm.Box(new Vector3(-hw + 6f, 0.55f, d - 1.2f), new Vector3(8f, 1.1f, 0.8f), M("plyCream"));
            for (int q = 0; q < 26; q++) fm.Sphere(new Vector3(-hw + 2.3f + q * 0.29f, 1.9f + (q % 3) * 0.45f, d - 0.5f), Vector3.one * 0.18f, M(Pick(new[] { "fur", "furPink", "furBlue" })), 6, 4);
            Col(a, new Vector3(-hw + 6f, 0.55f, d - 1.2f), new Vector3(8f, 1.1f, 0.8f));
            // coins spilled across the carpet
            for (int q = 0; q < 90; q++)
            {
                var p = new Vector3(R(-hw + 2f, hw - 2f), 0.085f, R(1f, d - 2f));
                fm.Cyl(p, p + Vector3.up * 0.004f, 0.012f, M("gold"), 6);
            }
            fm.Emit(a, "Arcade");
            glow.Emit(a, "ArcadeLights", false);
            AddLight(a, new Vector3(-8f, h - 1f, d * 0.5f), new Color(0.9f, 0.55f, 1f), 4.5f, 17f);
            AddLight(a, new Vector3(9f, h - 1f, d * 0.5f), new Color(0.6f, 0.9f, 1f), 4.5f, 17f);
            Loot(a, new Vector3(-hw + 6f, 1.15f, d - 1.2f), "lt_store", 0.6f);
            Loot(a, new Vector3(hw - 2f, 0.1f, d - 2f), "lt_house", 0.5f);
            Loot(a, new Vector3(4f, 0.1f, 9.5f), "lt_kitchen", 0.45f);
        }

        // ================================================================ stalls and kiosks
        void BuildStallsAndKiosks()
        {
            var st = Node(front, "Stalls", Vector3.zero);
            Stall(st, new Vector3(-13f, 0f, 32f), 90f, "HOOK A DUCK", 0);
            Stall(st, new Vector3(-13f, 0f, 47f), 90f, "COCONUT SHY", 1);
            Stall(st, new Vector3(-13f, 0f, 62f), 90f, "SHOOTING", 2);
            Stall(st, new Vector3(13f, 0f, 32f), -90f, "HOOPLA", 3);
            Stall(st, new Vector3(13f, 0f, 70f), -90f, "TIN CAN ALLEY", 3);
            Stall(st, new Vector3(-13f, 0f, 124f), 90f, "HOOK A DUCK", 0);
            Stall(st, new Vector3(13f, 0f, 120f), -90f, "SHOOTING", 2);
            Stall(st, new Vector3(-95f, 0f, 66f), 0f, "COCONUT SHY", 1);
            var ks = Node(front, "Kiosks", Vector3.zero);
            Kiosk(ks, new Vector3(-24f, 0f, 108f), 90f, "CHIPS");
            Kiosk(ks, new Vector3(24f, 0f, 104f), -90f, "DOUGHNUTS");
            Kiosk(ks, new Vector3(-110f, 0f, 78f), 0f, "CANDY FLOSS");
            Kiosk(ks, new Vector3(60f, PromTop, 12.5f), 180f, "ICE CREAM");
            Kiosk(ks, new Vector3(-130f, PromTop, 12.5f), 180f, "CHIPS");
            Kiosk(ks, new Vector3(270f, PromTop, 12.5f), 180f, "HOT DOGS");
            Kiosk(ks, new Vector3(-330f + 18f, PromTop, 12.5f), 180f, "TEAS");
            FunMat.Model("portable_generator", ks, new Vector3(-26.5f, 0f, 112f), 30f);
            // a burger van on its side by the waltzer, still smoking
            var van = CarPrefab("wreck");
            var vanPrefab = CarPrefab("burnt");
            if (vanPrefab)
            {
                var v = PlaceCar(ks, "burnt", 116f, 80f, 70f);
                if (v)
                {
                    v.transform.rotation = v.transform.rotation * Quaternion.Euler(0f, 0f, 90f);
                    v.transform.position += Vector3.up * 0.9f;
                }
                Props.Smoke(ctx.build, ks, L(116f, 80f, 0.5f));
            }
            _ = van;
        }

        void Stall(Transform parent, Vector3 p, float yaw, string title, int kind)
        {
            var s = Node(parent, "Stall_" + title.Replace(" ", ""), p, yaw);
            const float w = 5.2f, d = 3.6f;
            // frame: counter at the front (-z), back and side walls, sloping striped canopy, fascia with the name
            fm.Box(new Vector3(0f, 0.55f, -d * 0.5f), new Vector3(w, 1.1f, 0.5f), M("plyRed"));
            fm.Box(new Vector3(0f, 1.13f, -d * 0.5f), new Vector3(w + 0.1f, 0.06f, 0.65f), M("timber"));
            fm.Box(new Vector3(0f, 1.6f, d * 0.5f), new Vector3(w, 3.2f, 0.1f), M(kind == 2 ? "plyBlack" : "canvasWhite"));
            foreach (float sx in new[] { -1f, 1f })
            {
                fm.Box(new Vector3(sx * w * 0.5f, 1.6f, 0f), new Vector3(0.1f, 3.2f, d), M("canvasRed"));
                fm.Box(new Vector3(sx * w * 0.5f, 1.6f, -d * 0.5f), new Vector3(0.14f, 3.2f, 0.14f), M("paintCream"));
            }
            Col(s, new Vector3(0f, 0.55f, -d * 0.5f), new Vector3(w, 1.1f, 0.5f));
            Col(s, new Vector3(0f, 1.6f, d * 0.5f), new Vector3(w, 3.2f, 0.1f));
            Col(s, new Vector3(-w * 0.5f, 1.6f, 0f), new Vector3(0.1f, 3.2f, d));
            Col(s, new Vector3(w * 0.5f, 1.6f, 0f), new Vector3(0.1f, 3.2f, d));
            for (float x = -w * 0.5f; x < w * 0.5f - 0.01f; x += 0.65f)
            {
                float x1 = Mathf.Min(w * 0.5f, x + 0.65f);
                var mat = M(Mathf.RoundToInt((x + w * 0.5f) / 0.65f) % 2 == 0 ? "canvasRed" : "canvasWhite");
                fm.Quad4(new Vector3(x, 3.3f, d * 0.5f + 0.1f), new Vector3(x1, 3.3f, d * 0.5f + 0.1f), new Vector3(x1, 2.75f, -d * 0.5f - 0.9f), new Vector3(x, 2.75f, -d * 0.5f - 0.9f), new Vector3(0f, 1f, -0.3f), mat);
                fm.Quad4(new Vector3(x, 3.28f, d * 0.5f + 0.1f), new Vector3(x, 2.73f, -d * 0.5f - 0.9f), new Vector3(x1, 2.73f, -d * 0.5f - 0.9f), new Vector3(x1, 3.28f, d * 0.5f + 0.1f), new Vector3(0f, -1f, 0.3f), mat);
                fm.Box(new Vector3((x + x1) * 0.5f, 2.6f, -d * 0.5f - 0.9f), new Vector3(0.5f, 0.3f, 0.02f), mat);
            }
            var fz = -d * 0.5f - 0.95f;
            fm.Box(new Vector3(0f, 3.25f, fz), new Vector3(w + 0.2f, 0.75f, 0.08f), M("plyCream"));
            FunText.Bulbs(glow, title, new Vector3(0f, 3.25f, fz - 0.06f), Vector3.right, Vector3.up, Mathf.Min(0.48f, (w - 0.3f) / (title.Length * 6f - 1f) * 7f), M("bulbWarm"), M("bulbDead"), rng);
            BulbLine(glow, new Vector3(-w * 0.5f, 2.72f, -d * 0.5f - 0.9f), new Vector3(w * 0.5f, 2.72f, -d * 0.5f - 0.9f), 0.3f, Chance(0.5f) ? "ledMagenta" : "ledCyan", 0.04f);
            // the game itself
            if (kind == 0)
            {
                fm.Box(new Vector3(0f, 0.5f, 0f), new Vector3(w - 0.8f, 0.9f, 1.4f), M("paintCream"));
                fm.Box(new Vector3(0f, 0.92f, 0f), new Vector3(w - 1.0f, 0.04f, 1.2f), M("duckWater"));
                for (int k = 0; k < 9; k++) FunMat.Model("rubber_duck_toy", s, new Vector3(-1.8f + k * 0.45f, 0.94f, R(-0.4f, 0.4f)), R(0f, 360f), 1.6f, false, 0.03f);
                for (int k = 0; k < 4; k++) fm.Cyl(new Vector3(-1.5f + k * 0.4f, 1.12f, -d * 0.5f), new Vector3(-1.3f + k * 0.4f, 2.4f, -d * 0.5f + 0.6f), 0.012f, M("timber"), 4);
            }
            else if (kind == 1)
            {
                for (int k = 0; k < 5; k++)
                {
                    var q = new Vector3(-2f + k, 0f, 0.6f);
                    fm.Cyl(q, q + Vector3.up * 1.35f, 0.03f, M("timber"), 6);
                    fm.Cyl(q + Vector3.up * 1.35f, q + Vector3.up * 1.42f, 0.09f, M("timber"), 8, true, 0.12f);
                    if (k != 2) fm.Sphere(q + Vector3.up * 1.55f, new Vector3(0.11f, 0.12f, 0.11f), M("coconut"), 8, 5);
                }
                for (int k = 0; k < 6; k++) fm.Sphere(new Vector3(R(-2f, 2f), 0.08f, R(-1f, 0.9f)), Vector3.one * 0.11f, M("coconut"), 6, 4);
                fm.Cyl(new Vector3(1.8f, 1.15f, -d * 0.5f), new Vector3(1.8f, 1.45f, -d * 0.5f), 0.16f, M("paintRed"), 8, true, 0.2f);
            }
            else if (kind == 2)
            {
                for (int k = 0; k < 4; k++)
                {
                    var q = new Vector3(-1.8f + k * 1.2f, 1.18f, -d * 0.5f - 0.05f);
                    fm.Beam(q + new Vector3(0f, 0f, 0.25f), q + new Vector3(0.05f, 0.02f, -0.65f), 0.05f, 0.05f, M("paintBlack"));
                    fm.Beam(q + new Vector3(0f, -0.04f, 0.25f), q + new Vector3(0f, -0.06f, 0.55f), 0.06f, 0.12f, M("timber"));
                }
                for (int row = 0; row < 3; row++)
                    for (int k = 0; k < 8; k++)
                    {
                        var q = new Vector3(-2.2f + k * 0.62f + row * 0.2f, 1.5f + row * 0.55f, d * 0.5f - 0.12f);
                        if (row == 0) fm.Box(q, new Vector3(0.32f, 0.24f, 0.03f), M("paintYellow"));
                        else fm.Cyl(q + Vector3.forward * 0.02f, q - Vector3.forward * 0.02f, 0.15f, M(row == 1 ? "paintRed" : "paintCream"), 10);
                    }
            }
            else
            {
                for (int row = 0; row < 3; row++)
                    for (int k = 0; k < 6; k++)
                        fm.Box(new Vector3(-1.8f + k * 0.72f, 0.4f + row * 0.32f, 0.3f + row * 0.45f), new Vector3(0.5f, 0.3f, 0.4f), M(Pick(new[] { "plyCream", "plyRed", "plyBlue", "paintTeal" })));
            }
            // prizes hanging under the canopy
            for (int k = 0; k < 7; k++)
            {
                var q = new Vector3(-2.2f + k * 0.73f, 2.35f, -d * 0.5f - 0.3f);
                fm.Cyl(q + Vector3.up * 0.4f, q + Vector3.up * 0.15f, 0.005f, M("string"), 3, false);
                fm.Sphere(q, new Vector3(0.17f, 0.2f, 0.14f), M(Pick(new[] { "fur", "furPink", "furBlue" })), 6, 4);
                fm.Sphere(q + Vector3.up * 0.22f, Vector3.one * 0.11f, M(Pick(new[] { "fur", "furPink", "furBlue" })), 6, 4);
            }
            fm.Emit(s, "Stall");
            glow.Emit(s, "StallLights", false);
            var counter = Col(s, new Vector3(0f, 0.6f, 0.9f), new Vector3(1.2f, 0.4f, 0.6f), 0f, "PrizeBox");
            BuildKit.Container(ctx.build, counter, "lt_store", "Prize Box", 0, 2, null, 0.35f);
        }

        void Kiosk(Transform parent, Vector3 p, float yaw, string title)
        {
            var k = Node(parent, "Kiosk_" + title.Replace(" ", ""), p, yaw);
            const float w = 3.4f, d = 2.6f, h = 2.7f;
            fm.Box(new Vector3(0f, 0.5f, 0f), new Vector3(w, 1f, d), M("plyCream"));
            fm.Box(new Vector3(0f, 2.3f, 0f), new Vector3(w, 0.8f, d), M("plyCream"));
            fm.Box(new Vector3(0f, 1.45f, d * 0.5f - 0.05f), new Vector3(w, 1.1f, 0.1f), M("plyCream"));
            foreach (float sx in new[] { -1f, 1f }) fm.Box(new Vector3(sx * (w * 0.5f - 0.05f), 1.45f, 0f), new Vector3(0.1f, 1.1f, d), M("plyCream"));
            fm.Box(new Vector3(0f, 1.45f, 0.1f), new Vector3(w - 0.25f, 1.05f, d - 0.3f), M("dark"));
            fm.Box(new Vector3(0f, 1.04f, -d * 0.5f - 0.15f), new Vector3(w + 0.1f, 0.06f, 0.4f), M("timber"));
            fm.Box(new Vector3(0f, 1.75f, -d * 0.5f + 0.02f), new Vector3(w - 0.2f, 0.5f, 0.04f), M("shutter"));
            fm.Box(new Vector3(0f, h + 0.1f, -0.2f), new Vector3(w + 0.5f, 0.15f, d + 1f), M("paintRed"));
            fm.Box(new Vector3(0f, h + 0.6f, -d * 0.5f - 0.45f), new Vector3(w + 0.3f, 0.8f, 0.12f), M("plyRed"));
            FunText.Neon(glow, title, new Vector3(0f, h + 0.6f, -d * 0.5f - 0.53f), Vector3.right, Vector3.up, Mathf.Min(0.5f, (w + 0.1f) / (title.Length * 6f - 1f) * 7f), M(title.Length % 2 == 0 ? "neonPink" : "neonCyan"));
            glow.Box(new Vector3(-0.9f, 2.25f, -d * 0.5f - 0.02f), new Vector3(1.1f, 0.6f, 0.02f), M("screenOrange"));
            fm.Emit(k, "Kiosk");
            glow.Emit(k, "KioskLights", false);
            var counter = Col(k, new Vector3(0f, 0.9f, 0f), new Vector3(w, 1.8f, d), 0f, "KioskCounter");
            BuildKit.Container(ctx.build, counter, "lt_kitchen", "Kiosk Counter", 1, 2, null, 0.25f);
            Col(k, new Vector3(0f, 2.3f, 0f), new Vector3(w, 0.8f, d));
        }

        // ================================================================ the pier-gate run (marquee crescendo)
        /// <summary>
        /// The pier is shut by a motorised security shutter. Opening it is loud (motor, klaxon, a beacon) and wakes
        /// the seafront; the run is 300 m of boardwalk under pressure from the pier ladders, to the carnies' stash in
        /// the pavilion at the end. The runtime (a CrescendoEvent preset) is the integration pass's: this builds the
        /// gate, the switch, the reward cache and names them.
        /// </summary>
        void BuildPierGate()
        {
            var g = Node(front, "CRESCENDO_PierGate", new Vector3(0f, DeckTop, -7f));
            // portal frame and drum housing
            foreach (float sx in new[] { -1f, 1f })
            {
                fm.Box(new Vector3(sx * 5.25f, 2.4f, 0f), new Vector3(0.35f, 4.8f, 0.45f), M("steelPlate"));
                Col(g, new Vector3(sx * 5.25f, 2.4f, 0f), new Vector3(0.35f, 4.8f, 0.45f));
            }
            fm.Box(new Vector3(0f, 5.05f, 0f), new Vector3(11f, 0.9f, 0.9f), M("steelPlate"));
            fm.Box(new Vector3(0f, 5.05f, 0.46f), new Vector3(10.6f, 0.6f, 0.02f), M("paintYellow"));
            for (float x = -5f; x < 5f; x += 0.8f) fm.Box(new Vector3(x + 0.2f, 5.05f, 0.48f), new Vector3(0.35f, 0.6f, 0.02f), Quaternion.Euler(0f, 0f, 45f), M("paintBlack"));
            // control post on the shore side: key switch, a big green button, the beacon and a klaxon
            var post = new Vector3(6.4f, 0f, 1.6f);
            fm.Box(post + Vector3.up * 0.7f, new Vector3(0.2f, 1.4f, 0.2f), M("steelPlate"));
            fm.Box(post + Vector3.up * 1.4f, new Vector3(0.6f, 0.8f, 0.35f), M("paintYellow"));
            fm.Cyl(post + new Vector3(0f, 1.5f, 0.17f), post + new Vector3(0f, 1.5f, 0.24f), 0.08f, M("paintGreen"), 10);
            fm.Cyl(post + new Vector3(0.18f, 1.25f, 0.17f), post + new Vector3(0.18f, 1.25f, 0.22f), 0.05f, M("paintRed"), 8);
            fm.Cyl(new Vector3(5.25f, 5.5f, 0f), new Vector3(5.25f, 5.9f, 0f), 0.18f, M("paintBlack"), 8);
            fm.Lathe(new Vector3(-5.25f, 5.6f, 0.4f), new[] { new Vector2(0.1f, 0f), new Vector2(0.35f, 0.6f) }, M("paintBlack"), 10);
            fm.Sphere(new Vector3(5.25f, 6.05f, 0f), new Vector3(0.155f, 0.175f, 0.155f), M("paintOrange"), 8, 5);
            // the beacon's lit state is its own object: the event switches it on while it runs
            var beacon = Node(g, "Beacon", Vector3.zero);
            var bm = new FunMesh();
            bm.Sphere(new Vector3(5.25f, 6.05f, 0f), new Vector3(0.17f, 0.19f, 0.17f), M("beacon"), 8, 5);
            bm.Emit(beacon, "BeaconGlow", false, false);
            AddLight(beacon, new Vector3(5.25f, 6.1f, 0.5f), new Color(1f, 0.5f, 0.15f), 3f, 14f);
            beacon.gameObject.SetActive(false);
            // the signs: closed (bilingual), and a survivor's chalk board pointing at the stash
            fm.Box(new Vector3(-2.6f, 2.3f, 0.12f), new Vector3(2.4f, 1.2f, 0.04f), M("paintWhite"));
            FunText.Bulbs(glow, "AR GAU", new Vector3(-2.6f, 2.55f, 0.16f), Vector3.left, Vector3.up, 0.32f, M("emberRed"));
            FunText.Bulbs(glow, "CLOSED", new Vector3(-2.6f, 2.05f, 0.16f), Vector3.left, Vector3.up, 0.32f, M("emberRed"));
            var chalk = Node(g, "ChalkBoard", new Vector3(-6.8f, 0f, 2.2f), 200f);
            var cb = new FunMesh();
            cb.Box(new Vector3(0f, 1.2f, 0f), new Vector3(1.4f, 1.0f, 0.06f), M("plyBlack"));
            cb.Beam(new Vector3(-0.6f, 0f, 0.3f), new Vector3(-0.6f, 1.7f, 0f), 0.05f, 0.05f, M("timber"));
            cb.Beam(new Vector3(0.6f, 0f, 0.3f), new Vector3(0.6f, 1.7f, 0f), 0.05f, 0.05f, M("timber"));
            cb.Emit(chalk, "Board");
            BuildKit.Text(ctx.build, chalk, "STASH AT END", new Vector3(0f, 1.45f, -0.05f), 0f, 0.14f, new Color(0.85f, 0.84f, 0.8f));
            BuildKit.Text(ctx.build, chalk, "GATE IS LOUD", new Vector3(0f, 1.2f, -0.05f), 0f, 0.14f, new Color(0.85f, 0.84f, 0.8f));
            BuildKit.Text(ctx.build, chalk, "RUN", new Vector3(0f, 0.92f, -0.05f), 0f, 0.2f, new Color(0.85f, 0.84f, 0.8f));
            MeshCombiner.CombineExcluding(chalk, null);   // the block letters are one renderer per pixel run
            fm.Emit(g, "GateFrame");
            glow.Emit(g, "GateLights", false);
            // the shutter itself: its own object so the event can roll it up (and switch its collider off)
            var shutter = Node(g, "Shutter", Vector3.zero);
            fm.Box(new Vector3(0f, 2.3f, 0f), new Vector3(10.2f, 4.6f, 0.08f), M("shutter"));
            fm.Box(new Vector3(0f, 0.06f, 0f), new Vector3(10.2f, 0.12f, 0.14f), M("steelPlate"));
            fm.Emit(shutter, "ShutterCurtain", true, false);
            // The NavMesh is baked through the gate (the shutter is left out of the bake) and a carving obstacle
            // closes it until the event switches the obstacle off with the blocker's collider.
            shutter.gameObject.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
            var block = Col(g, new Vector3(0f, 2.3f, 0f), new Vector3(10.2f, 4.6f, 0.2f), 0f, "ShutterBlock");
            var obstacle = block.AddComponent<UnityEngine.AI.NavMeshObstacle>();
            obstacle.shape = UnityEngine.AI.NavMeshObstacleShape.Box;
            obstacle.size = new Vector3(10.2f, 4.6f, 0.4f);
            obstacle.carving = true;
            block.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
            var sw = Node(g, "Switch", post + Vector3.up * 1.4f);
            var swc = sw.gameObject.AddComponent<BoxCollider>();
            swc.size = new Vector3(0.7f, 0.9f, 0.5f);
            sw.gameObject.layer = Layers.Interactable;
            var ev = sw.gameObject.AddComponent<CrescendoEvent>();
            ev.eventName = "Pier Gate Run";
            ev.prompt = "Open the pier gate (it will be loud)";
            ev.holdTime = 1.5f;
            ev.root = g;
            ev.openPart = "Shutter";
            ev.openOffset = new Vector3(0f, 4.5f, 0f);
            ev.openSeconds = 7f;
            ev.blockerName = "ShutterBlock";
            ev.beaconName = "Beacon";
            ev.noiseRadius = 260f;
            ev.noiseSeconds = 90f;
            // Heras panels so the gate can't be walked round on the prom side
            PropImporter.Place(g, "Fence_Heras", new Vector3(-7.4f, -DeckTop, 3.6f), 90f);
            PropImporter.Place(g, "Fence_Heras", new Vector3(7.6f, -DeckTop, 3.9f), 90f);
            // the run's goal: the stash in the pavilion's back room
            var pv = front.Find("HeulwenPier/PierPavilion");
            if (pv)
            {
                var stash = Node(pv, "CrescendoCache_CarniesStash", new Vector3(7.5f, 0f, -5.6f));
                for (int k = 0; k < 5; k++)
                    FunMat.Model("wooden_crate_01", stash, new Vector3(-1.6f + (k % 3) * 0.9f, (k / 3) * 0.6f, R(-0.2f, 0.2f)), R(-10f, 10f), 1f, true, 0.02f);
                var cs = new FunMesh();
                for (int k = 0; k < 3; k++) cs.Box(new Vector3(1.2f, 0.3f + k * 0.42f, 0.5f), new Vector3(0.9f, 0.4f, 0.6f), M("plyRed"));
                for (int k = 0; k < 4; k++) cs.Cyl(new Vector3(0.6f + k * 0.45f, 0f, -0.9f), new Vector3(0.6f + k * 0.45f, 0.55f, -0.9f), 0.17f, M("paintRed"), 10);
                cs.Box(new Vector3(0f, 1.1f, 1.4f), new Vector3(3.4f, 2.2f, 0.05f), M("steelPlate"));
                cs.Emit(stash, "Stash");
                var cage = Col(stash, new Vector3(1.2f, 0.65f, 0.5f), new Vector3(0.9f, 1.3f, 0.6f), 0f, "SupplyCrates");
                BuildKit.Container(ctx.build, cage, "lt_military", "Carnies' Stash", 2, 4, null, 0f);
                Loot(stash, new Vector3(-1.2f, 1.25f, 0f), "lt_gas", 0.9f);
                Loot(stash, new Vector3(0f, 0.65f, 0.1f), "lt_clinic", 0.9f);
                Loot(stash, new Vector3(-0.4f, 1.25f, 0f), "lt_military", 0.8f);
            }
            else Debug.LogError("[Funfair] the pier pavilion is missing: no crescendo cache");
        }

        // ================================================================ showmen's yard (the carnies)
        void BuildShowmensYard()
        {
            var y = Node(front, "ShowmensYard", Vector3.zero);
            for (float u = -262f; u < -172f; u += 30f)
            for (float v = 60f; v < 170f; v += 37f)
                fm.Box(new Vector3(u + 15f, -0.12f, v + 18.5f), new Vector3(30f, 0.3f, 37f), M("asphalt"));
            fm.Emit(y, "YardGround");
            Col(y, new Vector3(-217f, -0.12f, 115f), new Vector3(90f, 0.3f, 111f));
            // living vans: chrome-trimmed showmen's caravans
            var vans = new[] { (-245f, 80f, 90f), (-245f, 98f, 90f), (-245f, 120f, 92f), (-200f, 150f, 0f), (-224f, 152f, 4f) };
            int i = 0;
            foreach (var (u, v, yaw) in vans)
            {
                var n = Node(y, "LivingVan", new Vector3(u, 0f, v), yaw);
                LivingVan(fm, i++);
                fm.Emit(n, "Van");
                Col(n, new Vector3(0f, 1.9f, 0f), new Vector3(10f, 3.2f, 2.6f));
                Loot(n, new Vector3(1f, 0.1f, -1.8f), "lt_house", 0.6f);
            }
            // generator lorry and the generator hut with its 5000 K work light
            var gen = Node(y, "GeneratorHut", new Vector3(-190f, 0f, 95f), 20f);
            fm.Box(new Vector3(0f, 1.4f, 0f), new Vector3(5f, 2.8f, 3.5f), M("corrugated"));
            fm.Box(new Vector3(0f, 2.9f, 0f), new Vector3(5.4f, 0.2f, 3.9f), M("corrugatedPaint"));
            fm.Box(new Vector3(0f, 1.2f, -1.76f), new Vector3(1.6f, 2.2f, 0.04f), M("dark"));
            fm.Cyl(new Vector3(2f, 2.9f, 0.8f), new Vector3(2f, 4.4f, 0.8f), 0.12f, M("rust"), 8);
            fm.Box(new Vector3(1.5f, 2.7f, -1.9f), new Vector3(0.4f, 0.25f, 0.2f), M("steelPlate"));
            glow.Box(new Vector3(1.5f, 2.62f, -1.98f), new Vector3(0.32f, 0.12f, 0.02f), M("work5000"));
            fm.Box(new Vector3(-7f, 1.7f, 0f), new Vector3(2.4f, 2.6f, 7.5f), M("paintRed"));
            fm.Box(new Vector3(-7f, 1.4f, 4.6f), new Vector3(2.4f, 2.2f, 1.8f), M("paintCream"));
            foreach (float z in new[] { -2.5f, 2.5f, 4.6f })
            foreach (float sx in new[] { -1.25f, 1.25f })
                fm.Cyl(new Vector3(-7f + sx, 0.5f, z), new Vector3(-7f + sx * 1.15f, 0.5f, z), 0.5f, M("rubber"), 12);
            fm.Emit(gen, "Hut");
            glow.Emit(gen, "WorkLight", false);
            Col(gen, new Vector3(0f, 1.4f, 0f), new Vector3(5f, 2.8f, 3.5f));
            Col(gen, new Vector3(-7f, 1.7f, 1f), new Vector3(2.4f, 3.2f, 9.5f));
            FunMat.Model("portable_generator", gen, new Vector3(2.6f, 0f, -2.6f), -20f);
            FunMat.Model("power_box_01", gen, new Vector3(-2.8f, 0f, -2.2f), 0f);
            AddLight(gen, new Vector3(1.5f, 2.5f, -2.3f), new Color(1f, 0.9f, 0.82f), 6f, 22f, true, 75f, new Vector3(0f, -0.6f, -1f));
            Loot(gen, new Vector3(0.5f, 0.1f, 0.3f), "lt_gas", 0.8f);
            Loot(gen, new Vector3(-1.5f, 0.1f, 0.8f), "lt_garage", 0.6f);
            // fuel drums and firework crates: what the carnies trade in
            var dress = Node(y, "Stock", new Vector3(-205f, 0f, 118f));
            for (int k = 0; k < 9; k++) fm.Cyl(new Vector3((k % 3) * 0.65f, 0f, (k / 3) * 0.65f), new Vector3((k % 3) * 0.65f, 0.9f, (k / 3) * 0.65f), 0.29f, M(k % 2 == 0 ? "paintRed" : "rust"), 12);
            for (int k = 0; k < 6; k++) fm.Box(new Vector3(3f + (k % 3) * 0.8f, 0.25f + (k / 3) * 0.5f, 0.5f), new Vector3(0.7f, 0.48f, 0.5f), Quaternion.Euler(0f, R(-6f, 6f), 0f), M("plyRed"));
            fm.Emit(dress, "Stock");
            Col(dress, new Vector3(0.65f, 0.45f, 0.65f), new Vector3(2f, 0.9f, 2f));
            Col(dress, new Vector3(3.8f, 0.5f, 0.5f), new Vector3(2.4f, 1f, 0.6f));
            Loot(dress, new Vector3(3.8f, 1.05f, 0.5f), "lt_hardware", 0.7f);
            Loot(dress, new Vector3(0.6f, 0.95f, 0.6f), "lt_gas", 0.7f);
            for (int k = 0; k < 6; k++) PropImporter.Place(y, "Fence_Heras", new Vector3(-264f, 0f, 70f + k * 3.4f + 20f), 90f);
        }

        void LivingVan(FunMesh m, int seed)
        {
            string band = seed % 2 == 0 ? "paintTeal" : "paintRed";
            m.Box(new Vector3(0f, 0.55f, 0f), new Vector3(9.4f, 0.4f, 2.3f), M("rust"));
            m.Box(new Vector3(0f, 1.95f, 0f), new Vector3(9.6f, 2.5f, 2.5f), M("paintCream"));
            m.Box(new Vector3(0f, 1.15f, 0f), new Vector3(9.62f, 0.5f, 2.52f), M(band));
            m.Lathe(new Vector3(0f, 3.2f, 0f), new[] { new Vector2(1.25f, 0f), new Vector2(0.9f, 0.25f), new Vector2(0f, 0.32f) }, M("paintCream"), 12, 0f, 180f);
            m.Box(new Vector3(0f, 3.25f, 0f), new Vector3(9.6f, 0.15f, 2.3f), M("paintCream"));
            foreach (float z in new[] { -1.27f, 1.27f })
            {
                m.Box(new Vector3(0f, 1.42f, z), new Vector3(9.62f, 0.04f, 0.02f), M("chrome"));
                m.Box(new Vector3(0f, 2.75f, z), new Vector3(9.62f, 0.04f, 0.02f), M("chrome"));
                for (int w = 0; w < 3; w++) m.Box(new Vector3(-3f + w * 3f, 2.15f, z), new Vector3(1.6f, 0.8f, 0.03f), M(w == 1 && seed % 3 != 0 ? "windowLit" : "glass"));
            }
            m.Box(new Vector3(2.4f, 1.7f, -1.27f), new Vector3(0.8f, 1.9f, 0.04f), M("paintBlack"));
            m.Beam(new Vector3(4.8f, 0.6f, -0.6f), new Vector3(6.2f, 0.5f, 0f), 0.08f, 0.1f, M("rust"));
            m.Beam(new Vector3(4.8f, 0.6f, 0.6f), new Vector3(6.2f, 0.5f, 0f), 0.08f, 0.1f, M("rust"));
            foreach (float x in new[] { -1.2f, 0.2f })
            foreach (float z in new[] { -1.15f, 1.15f })
                m.Cyl(new Vector3(x, 0.42f, z), new Vector3(x, 0.42f, z * 1.2f), 0.4f, M("rubber"), 12);
            for (int s = 0; s < 3; s++) m.Box(new Vector3(2.4f, 0.15f + s * 0.25f, -1.6f - (2 - s) * 0.25f), new Vector3(0.9f, 0.08f, 0.3f), M("steelPlate"));
        }

        // ================================================================ HordeEntry climb-in pockets
        int hordeEntries;

        /// <summary>
        /// A climb-in pocket for rush zombies (second-pass plan WR4): an off-mesh start where they appear and a
        /// one-way NavMeshLink onto the walkable mesh. Positions are frame-local (x, y, z = along, up, inland).
        /// </summary>
        void HordeEntry(Transform parent, string kind, Vector3 pocket, Vector3 land, float width = 1.2f)
        {
            var go = new GameObject("HordeEntry_" + kind);
            go.transform.SetParent(parent, false);
            go.transform.position = front.TransformPoint(pocket);
            go.transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(front.TransformDirection(land - pocket), Vector3.up).normalized + Vector3.forward * 1e-4f, Vector3.up);
            var link = go.AddComponent<NavMeshLink>();
            link.startPoint = Vector3.zero;
            link.endPoint = go.transform.InverseTransformPoint(front.TransformPoint(land));
            link.width = width;
            link.bidirectional = false;
            link.autoUpdate = false;
            hordeEntries++;
        }

        void BuildHordeEntries()
        {
            var he = Node(root, "HordeEntries", Vector3.zero);
            // pier ladders: out of the sea or off the sand, up the iron legs and over the rail (the run's pressure)
            var ladders = Node(front, "PierLadders", Vector3.zero);
            for (float v = -20f; v > -262f; v -= 30f)
                foreach (float sx in new[] { -1f, 1f })
                {
                    float x = sx * (PierHalf + 0.15f);
                    if (Mathf.Abs(v + 66f) < 8f || Mathf.Abs(v + 146f) < 8f) x = sx * (PierHalf + 5.15f);
                    float g = Mathf.Max(GY(x, v), WorldLayout.SeaLevel - front.position.y);
                    fm.Cyl(new Vector3(x - 0.25f, g - 0.5f, v), new Vector3(x - 0.25f, DeckTop + 1.1f, v), 0.025f, M("rust"), 5);
                    fm.Cyl(new Vector3(x + 0.25f, g - 0.5f, v), new Vector3(x + 0.25f, DeckTop + 1.1f, v), 0.025f, M("rust"), 5);
                    for (float y = g; y < DeckTop; y += 0.35f) fm.Cyl(new Vector3(x - 0.25f, y, v), new Vector3(x + 0.25f, y, v), 0.015f, M("rust"), 4);
                    HordeEntry(he, "PierLadder", new Vector3(x + sx * 0.4f, g, v), new Vector3(x - sx * 1.4f, DeckTop, v), 0.8f);
                }
            fm.Emit(ladders, "Ladders");
            // the sea wall: the tide side of the promenade, all along
            for (float u = PromW + 30f; u < PromE - 10f; u += 55f)
                if (Mathf.Abs(u) > 12f) HordeEntry(he, "SeaWall", new Vector3(u, GY(u, -4f), -4f), new Vector3(u, PromTop, 1.5f), 2f);
            // over the park fence from the car park and the showmen's yard
            for (float u = ParkW + 15f; u < ParkE; u += 40f)
                if (Mathf.Abs(u) > 10f) HordeEntry(he, "ParkFence", new Vector3(u, 0f, ParkN + 2.5f), new Vector3(u, 0f, ParkN - 2f), 1.5f);
            for (float v = ParkS + 20f; v < ParkN; v += 40f)
            {
                HordeEntry(he, "ParkFence", new Vector3(ParkW - 2.5f, 0f, v), new Vector3(ParkW + 2f, 0f, v), 1.5f);
                HordeEntry(he, "ParkFence", new Vector3(ParkE + 2.5f, 0f, v), new Vector3(ParkE - 2f, 0f, v), 1.5f);
            }
            // back doors of the arcades and the ghost train, the caravan lanes
            HordeEntry(he, "BackDoor", new Vector3(-195f + 8f, 0f, 18f + 24f), new Vector3(-195f + 8f, 0f, 18f + 19f), 1f);
            HordeEntry(he, "BackDoor", new Vector3(195f + 8f, 0f, 18f + 24f), new Vector3(195f + 8f, 0f, 18f + 19f), 1f);
            HordeEntry(he, "BackDoor", new Vector3(-128f - 24f, 0f, 142f), new Vector3(-128f - 19f, 0f, 142f), 1f);
            for (float u = -360f; u < -170f; u += 60f) HordeEntry(he, "CaravanLane", new Vector3(u, 0f, 382f), new Vector3(u, 0f, 375f), 2f);
            Debug.Log($"[Funfair] {hordeEntries} HordeEntry pockets");
        }

        // ================================================================ the outbreak: litter, balloons, blood, bodies, barricades
        void BuildOutbreak()
        {
            var ob = Node(front, "Outbreak", Vector3.zero);
            // litter on every walkable surface the crowd used
            var areas = new[] { (ParkW + 2f, ParkE - 2f, ParkS + 2f, ParkN - 2f, 0.04f, 1400), (PromW, PromE, 0.5f, 15.5f, PromTop, 700), (-4.5f, 4.5f, -262f, -2f, DeckTop, 260), (-120f, 120f, 178f, 244f, 0.03f, 300) };
            string[] litter = { "paper", "paper", "cupRed", "canTin", "paper" };
            foreach (var (u0, u1, v0, v1, top, count) in areas)
            {
                for (int k = 0; k < count; k++)
                {
                    float u = R(u0, u1), v = R(v0, v1);
                    var p = new Vector3(u, top + 0.012f, v);
                    var rot = Quaternion.Euler(0f, R(0f, 360f), 0f);
                    int kind = Ri(0, litter.Length);
                    var mat = M(litter[kind]);
                    if (kind == 2) fm.Cyl(p, p + rot * new Vector3(0.11f, 0f, 0f), 0.04f, mat, 6, true, 0.03f);
                    else if (kind == 3) fm.Cyl(p + Vector3.up * 0.02f, p + Vector3.up * 0.02f + rot * new Vector3(0.12f, 0f, 0f), 0.033f, mat, 6);
                    else if (Chance(0.5f)) fm.Box(p + Vector3.up * 0.02f, new Vector3(0.16f, 0.05f, 0.11f), rot, mat);
                    else fm.Box(p, new Vector3(0.21f, 0.004f, 0.3f), rot * Quaternion.Euler(R(-4f, 4f), 0f, R(-4f, 4f)), mat);
                }
                fm.Emit(ob, "Litter", false);
            }
            // balloons: tied to railings and stall posts, and a seller's bunch let go on the prom
            string[] balloons = { "balloonRed", "balloonRed", "balloonSilver", "balloonBlue", "balloonYellow" };
            void Balloon(Vector3 anchor, float len)
            {
                var top = anchor + new Vector3(R(-0.4f, 0.4f), len, R(-0.4f, 0.4f));
                fm.Cyl(anchor, top, 0.004f, M("string"), 3, false);
                fm.Sphere(top + Vector3.up * 0.24f, new Vector3(0.2f, 0.26f, 0.2f), M(Pick(balloons)), 8, 6);
            }
            for (int k = 0; k < 30; k++) Balloon(new Vector3(R(PromW + 10f, PromE - 10f), 1.2f, -2.55f), R(0.6f, 1.6f));
            for (int k = 0; k < 18; k++) Balloon(new Vector3(-5.5f + R(-0.4f, 0.4f), 2.4f, 18.5f), R(1.0f, 2.2f));
            var seller = new Vector3(-40f, PromTop, 6f);
            fm.Cyl(seller, seller + Vector3.up * 1.4f, 0.03f, M("timber"), 5);
            for (int k = 0; k < 16; k++) Balloon(seller + Vector3.up * 1.4f, R(0.8f, 1.8f));
            fm.Emit(ob, "Balloons", false);
            // the crush at the main gate: barricades the stewards dragged across, bins on their sides, bodies
            var gate = Node(ob, "GateCrush", new Vector3(0f, PromTop, 12f));
            PropImporter.Place(gate, "Barrier_Police", new Vector3(-4f, 0f, 0f), 8f);
            PropImporter.Place(gate, "Barrier_Police", new Vector3(-1f, 0f, 1.5f), -12f);
            PropImporter.Place(gate, "Barrier_Police", new Vector3(3.5f, 0f, 0.4f), 80f);
            PropImporter.Place(gate, "Barricade_Planks", new Vector3(6.5f, -PromTop, 4.2f), 4f);
            PropImporter.Place(gate, "Barricade_Planks", new Vector3(-6.2f, -PromTop, 4.4f), -6f);
            PropImporter.Place(gate, "BinBags", new Vector3(-8f, 0f, -2f), 30f);
            // the failed cordon at the car park entrance
            var cordon = Node(ob, "PoliceCordon", new Vector3(0f, 0f, 248f));
            PlaceCar(cordon, "police", 6f, 247f, 75f);
            PlaceCar(cordon, "police", -7f, 249f, -100f);
            PropImporter.Place(cordon, "Barrier_Jersey", new Vector3(-3f, 0f, -2f), 0f);
            PropImporter.Place(cordon, "Barrier_Jersey", new Vector3(2.5f, 0f, -2.4f), 10f);
            PropImporter.Place(cordon, "Sign_RoadClosed", new Vector3(0f, 0f, 3f), 180f);
            for (int k = 0; k < 7; k++)
            {
                var c = new Vector3(R(-9f, 9f), 0f, R(-4f, 4f));
                if (PropImporter.Place(cordon, "Traffic_Cone", c, R(0f, 360f)) && Chance(0.4f))
                {
                    var cone = cordon.GetChild(cordon.childCount - 1);
                    cone.localRotation *= Quaternion.Euler(90f, 0f, 0f);
                    cone.localPosition += Vector3.up * 0.14f;
                }
            }
            Loot(cordon, new Vector3(3f, 0.1f, 1f), "lt_police", 0.8f);
            Loot(cordon, new Vector3(-4f, 0.1f, -1f), "lt_police", 0.6f);
            // bodies where the story is: under the wheel, at the gate, along the prom, the pier, the beach, the arcades
            var bodies = new List<Vector3>
            {
                L(-62f, 96f, 0.75f), L(-74f, 92f, 0.05f), L(-3f, 20f, 0.05f), L(2f, 14f, PromTop), L(-5f, 13f, PromTop),
                L(-150f, 6f, PromTop), L(80f, 9f, PromTop), L(220f, 4f, PromTop), new Vector3(1.5f, DeckTop, -40f), new Vector3(-2f, DeckTop, -122f),
                new Vector3(3f, DeckTop, -250f), L(-120f, -14f, 0.05f), L(60f, -22f, 0.05f), L(-210f, 30f, 0.1f), L(190f, 28f, 0.1f),
                L(40f, 38f, 0.75f), L(100f, 60f, 1.1f), L(-60f, 30f, 0.35f), L(4f, 200f, 0.05f), L(-30f, 214f, 0.05f), L(-205f, 100f, 0.05f), L(130f, 92f, 0.05f),
            };
            foreach (var b in bodies) Props.Body(ctx.build, ob, b, R(0f, 360f));
            // blood: pools by the bodies, trails toward doors, smears on the prom and the pier
            foreach (var b in bodies)
                for (int k = 0; k < 2; k++)
                {
                    var p = b + new Vector3(R(-1.2f, 1.2f), 0.015f, R(-1.2f, 1.2f));
                    float s = R(0.8f, 2.2f);
                    fm.Face(p, Vector3.up, Quaternion.Euler(0f, R(0f, 360f), 0f) * Vector3.right, s * 0.5f, s * 0.42f, M(Chance(0.5f) ? "blood" : "bloodDry"));
                }
            void Trail(Vector3 a, Vector3 b2)
            {
                float len = Vector3.Distance(a, b2);
                for (float t = 0f; t < len; t += R(0.5f, 1.2f))
                {
                    var p = Vector3.Lerp(a, b2, t / len) + new Vector3(R(-0.3f, 0.3f), 0.016f, R(-0.3f, 0.3f));
                    float s = R(0.2f, 0.6f);
                    fm.Face(p, Vector3.up, Quaternion.Euler(0f, R(0f, 360f), 0f) * Vector3.right, s, s * 0.6f, M("bloodDry"));
                }
            }
            Trail(L(-150f, 6f, PromTop), L(-194f, 17f, PromTop));
            Trail(L(2f, 14f, PromTop), L(0f, 1f, PromTop));
            Trail(new Vector3(1.5f, DeckTop, -40f), new Vector3(-1f, DeckTop, -100f));
            Trail(L(-262f, 6f, PromTop), L(-240f, 2f, PromTop));
            Trail(L(40f, 30f, 0.05f), L(20f, 60f, 0.05f));
            for (int k = 0; k < 40; k++)
            {
                var p = new Vector3(R(PromW, PromE), PromTop + 0.014f, R(1f, 15f));
                float s = R(0.4f, 1.6f);
                fm.Face(p, Vector3.up, Quaternion.Euler(0f, R(0f, 360f), 0f) * Vector3.right, s, s * 0.5f, M(Chance(0.3f) ? "blood" : "bloodDry"));
            }
            // scorch under the burger van
            fm.Face(L(116f, 80f, 0.045f), Vector3.up, Vector3.right, 4f, 3f, M("scorch"));
            // puddles: wet British weather, and the only thing on the ground that carries the lights
            var puddleAreas = new[] { (ParkW + 4f, ParkE - 4f, ParkS + 4f, ParkN - 4f, 0.035f, 70), (PromW, PromE, 1f, 15f, PromTop + 0.002f, 40), (-120f, 120f, 180f, 242f, 0.035f, 30) };
            foreach (var (u0, u1, v0, v1, top, count) in puddleAreas)
                for (int k = 0; k < count; k++)
                {
                    float s = R(1.2f, 4.5f);
                    fm.Face(new Vector3(R(u0, u1), top, R(v0, v1)), Vector3.up, Quaternion.Euler(0f, R(0f, 360f), 0f) * Vector3.right, s, s * R(0.4f, 0.8f), M("puddle"));
                }
            fm.Emit(ob, "Blood", false);
            // lost pushchairs and dropped prizes
            for (int k = 0; k < 6; k++) Pushchair(fm, new Vector3(R(-120f, 120f), 0.04f, R(20f, 160f)), R(0f, 360f), Chance(0.5f));
            for (int k = 0; k < 25; k++)
            {
                var p = new Vector3(R(-150f, 150f), 0.1f, R(20f, 165f));
                var mat = M(Pick(new[] { "fur", "furPink", "furBlue" }));
                fm.Sphere(p, new Vector3(0.18f, 0.12f, 0.22f), mat, 6, 4);
                fm.Sphere(p + new Vector3(0f, 0.1f, 0.22f), Vector3.one * 0.12f, mat, 6, 4);
            }
            fm.Emit(ob, "Dropped", true);
            // smoke from a car burning in the car park
            Props.Smoke(ctx.build, ob, L(-60f, 222f, 0.5f));
        }

        // ================================================================ zones and spawners
        void BuildGameplay()
        {
            Region("Heulwen Pleasure Beach", 0f, 95f, 115f, 1, "Last ride of the season. Every ride was running when it started.");
            Region("The Promenade", 0f, 8f, 330f, 0, "Railings, lamps and a long way to run.");
            Region("Heulwen Pier", 0f, -140f, 150f, 2, "The gate is loud. The end is three hundred metres out to sea.");
            Region("Pier Pavilion", 0f, -284f, 22f, 3, "Tea dance on Sundays. Somebody stocked the back room.");
            Region("The Sands", -150f, -35f, 220f, 1, "The tide's coming in. So are they.");
            Region("Olwyn Fawr", -70f, 100f, 26f, 3, "The big wheel stopped with people at the top.");
            Region("Y Ddraig", 90f, 146f, 42f, 3, "The Dragon. The train never came back down the lift hill.");
            Region("Ty Ysbryd Ghost Train", -128f, 142f, 26f, 3, "Always dark in there. That's where they sleep now.");
            Region("Dragon's Den Amusements", -195f, 29f, 20f, 4, "The machines are still singing. Go in slow.");
            Region("Golden Sands Amusements", 195f, 29f, 20f, 4, "Two-pence falls, still pushing. Nobody's playing.");
            Region("Lifeguard Station", -262f, 12f, 9f, 5, "Bandages, a radio, a door. It'll do.");
            Region("Showmen's Yard", -217f, 115f, 55f, 2, "The families who ran the fair. Fuel and fireworks, if they'll trade.");
            Region("Seafront Car Park", 0f, 210f, 125f, 2, "The police shut the car park at six. It didn't hold.");
            Region("Heulwen Holiday Park", -268f, 323f, 120f, 2, "Two hundred caravans, every one of them full.");

            // the bank-holiday crowd: lots of them, fresh (fresher means faster)
            Spawner(-60f, 60f, 35f, 12, 0.2f); Spawner(60f, 60f, 35f, 12, 0.2f); Spawner(0f, 120f, 25f, 10, 0.2f);
            Spawner(-70f, 125f, 30f, 10, 0.2f); Spawner(85f, 145f, 35f, 10, 0.2f); Spawner(130f, 92f, 25f, 8, 0.2f); Spawner(-125f, 80f, 25f, 8, 0.2f);
            Spawner(-300f, 8f, 40f, 6); Spawner(-150f, 8f, 40f, 8, 0.15f); Spawner(120f, 8f, 40f, 8, 0.15f); Spawner(320f, 8f, 40f, 6);
            Spawner(0f, -80f, 14f, 4); Spawner(0f, -190f, 14f, 4); Spawner(0f, -284f, 14f, 8);
            var b1 = Spawner(-200f, -25f, 45f, 6); b1.crawlerWeight = 0.35f;
            var b2 = Spawner(150f, -25f, 45f, 6); b2.crawlerWeight = 0.35f;
            Spawner(-195f, 29f, 14f, 8, 0.15f); Spawner(195f, 29f, 14f, 8, 0.15f);
            var cp = Spawner(0f, 210f, 55f, 12); cp.policeWeight = 0.45f;
            var cv = Spawner(-268f, 323f, 70f, 12); cv.houndWeight = 0.12f;
            var sy = Spawner(-217f, 115f, 40f, 8); sy.bruteWeight = 0.22f;
            // the ghost-train shed is the roaming horde's sleep site
            var gt = Spawner(-128f, 142f, 16f, 14, 0.05f); gt.blindWeight = 0.5f;
        }
    }
}
