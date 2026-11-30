using System.Collections.Generic;
using UnityEngine;

namespace ZS.EditorTools.World
{
    // The rides: all procedural, each one renderer for its structure plus one for its lights. They are lit (the
    // showmen's generators still run) but stopped. Parts that would turn are separate "Rotor_*" children with their
    // pivot on the axis, so a later script can turn them.
    public partial class FunfairRegion
    {
        // ================================================================ Olwyn Fawr, the big wheel (landmark)
        void BuildBigWheel()
        {
            const float Rr = 27f, H = 31f, rimZ = 1.9f;
            var wheel = Node(front, "OlwynFawr_BigWheel", L(-70f, 100f));
            var steel = M("paintCream"); var red = M("paintRed");
            // ---- A-frames: two lattice legs a side, tied and braced
            float footX = 13.5f, footZ = 7.5f, bearZ = 2.9f;
            foreach (float sz in new[] { -1f, 1f })
            {
                var top = new Vector3(0f, H, sz * bearZ);
                foreach (float sx in new[] { -1f, 1f })
                {
                    var foot = new Vector3(sx * footX, 0f, sz * footZ);
                    var off = new Vector3(0f, 0f, 0.45f);
                    fm.Beam(foot - off, top - off, 0.3f, 0.3f, steel);
                    fm.Beam(foot + off, top + off, 0.3f, 0.3f, steel);
                    float len = Vector3.Distance(foot, top);
                    int n = Mathf.FloorToInt(len / 1.6f);
                    for (int i = 0; i < n; i++)
                    {
                        Vector3 a = Vector3.Lerp(foot, top, i / (float)n), b = Vector3.Lerp(foot, top, (i + 1) / (float)n);
                        fm.Beam(a + (i % 2 == 0 ? -off : off), b + (i % 2 == 0 ? off : -off), 0.1f, 0.1f, steel);
                        fm.Beam(a - off, a + off, 0.12f, 0.12f, steel);
                    }
                    for (int i = 1; i < n; i++) glow.Bulb(Vector3.Lerp(foot, top, i / (float)n) + new Vector3(sx * 0.2f, 0f, 0f) - off * sz * 1.2f, 0.06f, M(i % 2 == 0 ? "bulbWarm" : "ledMagenta"));
                    fm.Box(foot + Vector3.up * 0.4f, new Vector3(2.2f, 0.8f, 2.2f), M("concrete"));
                    var dir = (top - foot).normalized;
                    Col(wheel, (foot + top) * 0.5f, new Vector3(0.9f, len, 1.2f), Quaternion.FromToRotation(Vector3.up, dir));
                }
                // ties across the A at three heights, with crossed diagonals between them
                float[] ys = { 0.6f, 10f, 20f };
                for (int k = 0; k < ys.Length; k++)
                {
                    float t = ys[k] / H;
                    var l = Vector3.Lerp(new Vector3(-footX, 0f, sz * footZ), top, t);
                    var r = Vector3.Lerp(new Vector3(footX, 0f, sz * footZ), top, t);
                    fm.Beam(l, r, 0.22f, 0.22f, steel);
                    if (k > 0)
                    {
                        float tp = ys[k - 1] / H;
                        var lp = Vector3.Lerp(new Vector3(-footX, 0f, sz * footZ), top, tp);
                        var rp = Vector3.Lerp(new Vector3(footX, 0f, sz * footZ), top, tp);
                        fm.Beam(lp, r, 0.1f, 0.1f, steel); fm.Beam(rp, l, 0.1f, 0.1f, steel);
                    }
                }
                fm.Cyl(top + new Vector3(0f, 0f, -0.6f * sz), top + new Vector3(0f, 0f, 0.5f * sz), 0.9f, red, 12);
            }
            // struts front to back
            foreach (float sx in new[] { -1f, 1f })
            foreach (float y in new[] { 10f, 20f })
            {
                float t = y / H;
                fm.Beam(Vector3.Lerp(new Vector3(sx * footX, 0f, -footZ), new Vector3(0f, H, -bearZ), t), Vector3.Lerp(new Vector3(sx * footX, 0f, footZ), new Vector3(0f, H, bearZ), t), 0.16f, 0.16f, steel);
            }
            fm.Cyl(new Vector3(0f, H, -bearZ - 0.6f), new Vector3(0f, H, bearZ + 0.6f), 0.45f, M("steelPlate"), 10);
            // loading platform, steps, the ticket box and the name board facing the sea
            fm.Box(new Vector3(0f, 0.35f, 0f), new Vector3(16f, 0.7f, 7f), M("steelPlate"));
            for (int s = 0; s < 3; s++) fm.Box(new Vector3(0f, 0.12f + s * 0.12f, -3.9f - s * -0.3f + 0.0f - 0.6f + s * 0.0f), new Vector3(5f, 0.24f + s * 0.24f, 0.6f), M("steelPlate"));
            Railing(fm, new Vector3(-8f, 0.7f, -3.5f), new Vector3(-2.6f, 0.7f, -3.5f), 1f, red, 1.4f, false);
            Railing(fm, new Vector3(2.6f, 0.7f, -3.5f), new Vector3(8f, 0.7f, -3.5f), 1f, red, 1.4f, false);
            Railing(fm, new Vector3(-8f, 0.7f, 3.5f), new Vector3(8f, 0.7f, 3.5f), 1f, red, 1.4f, false);
            var board = new Vector3(0f, 2.6f, -9.4f);
            fm.Box(board, new Vector3(13f, 2.2f, 0.25f), M("plyRed"));
            fm.Box(board + new Vector3(0f, 0f, 0.15f), new Vector3(13.4f, 2.6f, 0.06f), M("gold"));
            foreach (float sx in new[] { -6f, 6f }) fm.Box(new Vector3(sx, 0.9f, -9.4f), new Vector3(0.3f, 1.8f, 0.3f), steel);
            FunText.Bulbs(glow, "OLWYN FAWR", board + new Vector3(0f, 0.25f, -0.15f), Vector3.right, Vector3.up, 1.1f, M("bulbWarm"), M("bulbDead"), rng);
            BulbLine(glow, board + new Vector3(-6.4f, -0.95f, -0.15f), board + new Vector3(6.4f, -0.95f, -0.15f), 0.35f, "ledCyan", 0.05f);
            BulbLine(glow, board + new Vector3(-6.4f, 1.05f, -0.15f), board + new Vector3(6.4f, 1.05f, -0.15f), 0.35f, "ledCyan", 0.05f);
            var booth = new Vector3(-10.5f, 0f, -5f);
            fm.Box(booth + Vector3.up * 1.3f, new Vector3(2.2f, 2.6f, 2f), M("plyCream"));
            fm.Box(booth + new Vector3(0f, 1.5f, -1.01f), new Vector3(1.4f, 0.8f, 0.03f), M("windowLit"));
            fm.Box(booth + Vector3.up * 2.7f, new Vector3(2.6f, 0.2f, 2.4f), red);
            Col(wheel, booth + Vector3.up * 1.3f, new Vector3(2.2f, 2.6f, 2f));
            Col(wheel, new Vector3(0f, 0.35f, 0f), new Vector3(16f, 0.7f, 7f));
            Col(wheel, board, new Vector3(13f, 2.2f, 0.3f));
            Loot(wheel, booth + new Vector3(0.3f, 0.1f, 0.2f), "lt_store", 0.55f);
            // the gondola that came down
            fm.Push(new Vector3(5.5f, 0.75f, 1.0f), Quaternion.Euler(8f, 30f, 72f));
            Gondola(fm, Vector3.zero, red, true);
            fm.Pop();
            Col(wheel, new Vector3(5.5f, 1.6f, 1.0f), new Vector3(2.6f, 2.0f, 2.8f), Quaternion.Euler(0f, 30f, 0f));
            fm.Emit(wheel, "WheelStructure");
            glow.Emit(wheel, "WheelLights", false);

            // ---- the rotor: rims, spokes, truss, hub, gondolas, the LED chase
            var rotor = Node(wheel, "Rotor_BigWheel", new Vector3(0f, H, 0f));
            rotors.Add(rotor);
            const int spokes = 36;
            foreach (float z in new[] { -rimZ, rimZ })
            {
                var rim = new List<Vector3>(); var inner = new List<Vector3>();
                for (int i = 0; i < 96; i++)
                {
                    float a = i * Mathf.PI * 2f / 96f;
                    rim.Add(new Vector3(Mathf.Cos(a) * Rr, Mathf.Sin(a) * Rr, z));
                    inner.Add(new Vector3(Mathf.Cos(a) * Rr * 0.62f, Mathf.Sin(a) * Rr * 0.62f, z));
                }
                fm.Tube(rim, 0.28f, steel, 8, true);
                fm.Tube(inner, 0.15f, steel, 6, true);
                for (int k = 0; k < spokes; k++)
                {
                    float a = k * Mathf.PI * 2f / spokes, a2 = (k + 0.5f) * Mathf.PI * 2f / spokes;
                    var dir = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                    fm.Cyl(new Vector3(0f, 0f, z * 1.15f) + dir * 1.8f, new Vector3(dir.x * Rr, dir.y * Rr, z), 0.07f, steel, 5, false);
                    fm.Cyl(new Vector3(dir.x * Rr * 0.62f, dir.y * Rr * 0.62f, z), new Vector3(Mathf.Cos(a2) * Rr, Mathf.Sin(a2) * Rr, z), 0.06f, steel, 5, false);
                    fm.Cyl(new Vector3(Mathf.Cos(a2) * Rr, Mathf.Sin(a2) * Rr, z), new Vector3(Mathf.Cos(a + Mathf.PI * 2f / spokes) * Rr * 0.62f, Mathf.Sin(a + Mathf.PI * 2f / spokes) * Rr * 0.62f, z), 0.06f, steel, 5, false);
                    // the LED chase, frozen mid-run: three spokes magenta, three cyan, every fourth LED dark
                    string led = (k / 3) % 2 == 0 ? "ledMagenta" : "ledCyan";
                    float zl = z + Mathf.Sign(z) * 0.12f;
                    int b = 0;
                    for (float r = 3f; r < Rr - 0.8f; r += 1.1f, b++)
                    {
                        if ((b + k) % 4 == 3) continue;
                        glow.Bulb(new Vector3(dir.x * r, dir.y * r, zl - Mathf.Sign(z) * (r / Rr) * 0.75f * 0f), 0.08f, M(Chance(0.03f) ? "bulbDead" : led));
                    }
                }
                for (int i = 0; i < 190; i++)
                {
                    float a = i * Mathf.PI * 2f / 190f;
                    glow.Bulb(new Vector3(Mathf.Cos(a) * (Rr + 0.32f), Mathf.Sin(a) * (Rr + 0.32f), z), 0.08f, M(Chance(0.04f) ? "bulbDead" : "bulbWarm"));
                }
            }
            for (int k = 0; k < spokes; k++)
            {
                float a = k * Mathf.PI * 2f / spokes;
                var p = new Vector3(Mathf.Cos(a) * Rr, Mathf.Sin(a) * Rr, 0f);
                fm.Cyl(p + Vector3.back * rimZ, p + Vector3.forward * rimZ, 0.09f, steel, 5, false);
            }
            fm.Cyl(new Vector3(0f, 0f, -2.4f), new Vector3(0f, 0f, 2.4f), 1.7f, red, 16);
            foreach (float z in new[] { -2.4f, 2.4f })
            {
                fm.Cyl(new Vector3(0f, 0f, z), new Vector3(0f, 0f, z + Mathf.Sign(z) * 0.15f), 2.1f, steel, 16);
                for (int i = 0; i < 24; i++)
                {
                    float a = i * Mathf.PI * 2f / 24f;
                    glow.Bulb(new Vector3(Mathf.Cos(a) * 1.95f, Mathf.Sin(a) * 1.95f, z + Mathf.Sign(z) * 0.2f), 0.09f, M(i % 2 == 0 ? "ledMagenta" : "bulbWarm"));
                }
            }
            // gondolas hang from the cross members; one hangs askew with its door open
            string[] cabin = { "paintRed", "paintCream" };
            for (int g = 0; g < 24; g++)
            {
                float a = (g * 15f + 7.5f) * Mathf.Deg2Rad;
                var p = new Vector3(Mathf.Cos(a) * Rr, Mathf.Sin(a) * Rr, 0f);
                bool askew = g == 5;
                fm.Push(p, Quaternion.Euler(0f, 0f, askew ? 24f : 0f));
                fm.Cyl(Vector3.zero, Vector3.down * 0.8f, 0.05f, steel, 5);
                Gondola(fm, Vector3.down * 2.1f, M(cabin[g % 2]), askew);
                fm.Pop();
                glow.Box(p + new Vector3(0f, -1.25f, 0f), new Vector3(1.6f, 0.05f, 2.2f), M("bulbWarm"));
            }
            fm.Emit(rotor, "WheelRotor", true, false);
            glow.Emit(rotor, "WheelChase", false, false);
            // the lowest gondola is reachable from the platform
            Col(rotor, new Vector3(0f, -Rr - 2.1f, 0f), new Vector3(2f, 2f, 2.6f));
            AddLight(wheel, new Vector3(0f, 4f, -4f), new Color(1f, 0.45f, 0.75f), 3.5f, 26f);
            Loot(wheel, new Vector3(-2f, 0.75f, 1.5f), "lt_house", 0.5f);
        }

        /// <summary>One gondola, centred at c: painted lower body, glazed upper half, roof with a little dome.</summary>
        void Gondola(FunMesh m, Vector3 c, Material body, bool doorOpen)
        {
            m.Box(c + new Vector3(0f, -0.45f, 0f), new Vector3(1.9f, 1.1f, 2.5f), body);
            m.Box(c + new Vector3(0f, 0.45f, 0f), new Vector3(1.85f, 0.75f, 2.45f), M("glass"));
            foreach (float x in new[] { -0.93f, 0.93f })
            foreach (float z in new[] { -1.22f, 0f, 1.22f })
                m.Box(c + new Vector3(x, 0.45f, z), new Vector3(0.06f, 0.78f, 0.08f), M("chrome"));
            m.Box(c + new Vector3(0f, 0.9f, 0f), new Vector3(2.1f, 0.16f, 2.7f), body);
            m.Lathe(c + new Vector3(0f, 0.98f, 0f), new[] { new Vector2(0.8f, 0f), new Vector2(0.6f, 0.25f), new Vector2(0f, 0.35f) }, M("paintRed"), 10);
            if (doorOpen) m.Box(c + new Vector3(1.4f, -0.1f, 0.7f), new Vector3(0.05f, 1.6f, 0.9f), Quaternion.Euler(0f, 60f, 0f), body);
        }

        // ================================================================ the gallopers (carousel)
        void BuildCarousel()
        {
            var car = Node(front, "Gallopers_Carousel", L(40f, 50f));
            var red = M("paintRed"); var cream = M("paintCream"); var gold = M("gold");
            // steps (static)
            fm.Lathe(Vector3.zero, new[] { new Vector2(9.6f, 0f), new Vector2(9.6f, 0.36f), new Vector2(9.15f, 0.36f), new Vector2(9.15f, 0.72f), new Vector2(8.95f, 0.72f) }, M("planks"), 32);
            fm.Lathe(Vector3.zero, new[] { new Vector2(9.62f, 0.05f), new Vector2(9.62f, 0.3f) }, red, 32);
            Col(car, new Vector3(0f, 0.18f, 0f), new Vector3(19f, 0.36f, 13.6f));
            Col(car, new Vector3(0f, 0.18f, 0f), new Vector3(13.6f, 0.36f, 19f));
            Col(car, new Vector3(0f, 0.36f, 0f), new Vector3(17f, 0.72f, 12.6f));
            Col(car, new Vector3(0f, 0.36f, 0f), new Vector3(12.6f, 0.72f, 17f));
            fm.Emit(car, "CarouselBase");
            var sign = Node(car, "Sign", new Vector3(0f, 0f, -11.5f));
            fm.Box(new Vector3(0f, 2.4f, 0f), new Vector3(7.5f, 1.2f, 0.2f), M("plyRed"));
            foreach (float sx in new[] { -3.4f, 3.4f }) fm.Box(new Vector3(sx, 1.0f, 0f), new Vector3(0.18f, 2f, 0.18f), gold);
            FunText.Bulbs(glow, "GALLOPERS", new Vector3(0f, 2.4f, -0.12f), Vector3.right, Vector3.up, 0.75f, M("bulbWarm"), M("bulbDead"), rng);
            fm.Emit(sign, "Board"); glow.Emit(sign, "Bulbs", false);
            Col(sign, new Vector3(0f, 1.5f, 0f), new Vector3(7.5f, 3f, 0.3f));

            // the turning part
            var rot = Node(car, "Rotor_Carousel", Vector3.zero);
            rotors.Add(rot);
            fm.Lathe(new Vector3(0f, 0.72f, 0f), new[] { new Vector2(8.9f, 0f), new Vector2(8.9f, 0.12f), new Vector2(0f, 0.12f) }, M("deck"), 32);
            // centre drum with mirror panels
            fm.Cyl(new Vector3(0f, 0.84f, 0f), new Vector3(0f, 5.6f, 0f), 2.2f, cream, 16);
            for (int i = 0; i < 12; i++)
            {
                float a = i * 30f;
                var q = Quaternion.Euler(0f, -a, 0f);
                var c = q * new Vector3(2.22f, 3.2f, 0f);
                fm.Box(c, new Vector3(0.04f, 1.6f, 0.9f), q, M("mirror"));
                fm.Box(c, new Vector3(0.03f, 1.8f, 1.05f), q, gold);
            }
            // canopy: red and cream stripes, rounding boards, a finial
            for (int s = 0; s < 24; s++)
            {
                float a0 = s * 15f, a1 = a0 + 15f;
                var mat = M(s % 2 == 0 ? "canvasRed" : "canvasWhite");
                fm.Lathe(new Vector3(0f, 0f, 0f), new[] { new Vector2(9.7f, 5.7f), new Vector2(6.5f, 6.9f), new Vector2(2.6f, 7.9f), new Vector2(0.5f, 8.4f), new Vector2(0f, 8.45f) }, mat, 2, a0, a1);
                fm.Lathe(new Vector3(0f, 0f, 0f), new[] { new Vector2(0f, 6.6f), new Vector2(2.4f, 6.4f), new Vector2(9.5f, 5.6f) }, M(s % 2 == 0 ? "plyCream" : "plyRed"), 2, a0, a1);
                fm.Lathe(new Vector3(0f, 0f, 0f), new[] { new Vector2(9.75f, 4.6f), new Vector2(9.75f, 5.7f) }, M(s % 2 == 0 ? "plyRed" : "plyCream"), 2, a0, a1);
            }
            var ringTop = new List<Vector3>(); var ringBot = new List<Vector3>();
            for (int i = 0; i < 64; i++)
            {
                float a = i * Mathf.PI * 2f / 64f;
                ringTop.Add(new Vector3(Mathf.Cos(a) * 9.8f, 5.72f, Mathf.Sin(a) * 9.8f));
                ringBot.Add(new Vector3(Mathf.Cos(a) * 9.8f, 4.58f, Mathf.Sin(a) * 9.8f));
            }
            fm.Tube(ringTop, 0.06f, gold, 5, true);
            fm.Tube(ringBot, 0.06f, gold, 5, true);
            fm.Cyl(new Vector3(0f, 8.4f, 0f), new Vector3(0f, 9.4f, 0f), 0.08f, gold, 6);
            fm.Sphere(new Vector3(0f, 9.5f, 0f), Vector3.one * 0.22f, gold, 8, 5);
            for (int i = 0; i < 120; i++)
            {
                float a = i * Mathf.PI * 2f / 120f;
                glow.Bulb(new Vector3(Mathf.Cos(a) * 9.86f, 5.35f, Mathf.Sin(a) * 9.86f), 0.06f, M(Chance(0.04f) ? "bulbDead" : "bulbWarm"));
                glow.Bulb(new Vector3(Mathf.Cos(a) * 9.86f, 4.88f, Mathf.Sin(a) * 9.86f), 0.06f, M(i % 3 == 0 ? "ledMagenta" : "bulbWarm"));
            }
            for (int l = 0; l < 16; l++)
            {
                float a = l * Mathf.PI * 2f / 16f;
                for (float r = 2.8f; r < 9.3f; r += 0.8f)
                    glow.Bulb(new Vector3(Mathf.Cos(a) * r, 6.5f - (r - 2.4f) * (0.8f / 7.1f) - 0.08f, Mathf.Sin(a) * r), 0.05f, M("bulbWarm"));
            }
            // three rings of horses on brass poles, frozen at different heights
            float[] radii = { 4.2f, 5.8f, 7.4f };
            int[] counts = { 12, 16, 20 };
            for (int ring = 0; ring < 3; ring++)
            for (int i = 0; i < counts[ring]; i++)
            {
                float a = (i + ring * 0.5f) * Mathf.PI * 2f / counts[ring];
                float r = radii[ring];
                var p = new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
                float topY = 6.5f - (r - 2.4f) * (0.8f / 7.1f);
                fm.Cyl(p + Vector3.up * 0.84f, p + Vector3.up * topY, 0.035f, M("brass"), 6, false);
                if (ring == 2 && (i == 3 || i == 11)) continue;           // two horses broke off: they lie on the boards
                float y = 1.55f + 0.45f * Mathf.Sin(i * 1.7f + ring);
                var tangent = new Vector3(-Mathf.Sin(a), 0f, Mathf.Cos(a));
                Horse(fm, p + Vector3.up * y, Quaternion.LookRotation(tangent, Vector3.up), i + ring * 7);
            }
            Horse(fm, new Vector3(3.6f, 1.15f, -7.2f), Quaternion.Euler(0f, 40f, 90f), 3);
            Horse(fm, new Vector3(-6.8f, 1.15f, 2.2f), Quaternion.Euler(0f, 150f, -88f), 9);
            fm.Emit(rot, "Carousel", true, false);
            glow.Emit(rot, "CarouselLights", false, false);
            Col(rot, new Vector3(0f, 3.2f, 0f), new Vector3(4f, 4.8f, 4f));
            AddLight(car, new Vector3(0f, 5.2f, 0f), new Color(1f, 0.7f, 0.42f), 1.6f, 14f);
        }

        /// <summary>A galloper: painted horse with a coloured saddle, gilded mane and tail, legs mid-stride.</summary>
        void Horse(FunMesh m, Vector3 p, Quaternion r, int seed)
        {
            string[] coats = { "paintCream", "paintWhite", "paintCream", "plyCream" };
            string[] saddles = { "paintRed", "paintTeal", "paintPurple", "paintRed", "paintBlue" };
            var coat = M(coats[seed % coats.Length]);
            m.Push(p, r);
            m.Sphere(new Vector3(0f, 0f, 0f), new Vector3(0.26f, 0.3f, 0.72f), coat, 10, 6);
            m.Beam(new Vector3(0f, 0.12f, 0.55f), new Vector3(0f, 0.62f, 0.85f), 0.2f, 0.3f, coat);
            m.Box(new Vector3(0f, 0.68f, 1.02f), new Vector3(0.2f, 0.24f, 0.46f), Quaternion.Euler(28f, 0f, 0f), coat);
            m.Beam(new Vector3(0f, 0.3f, 0.6f), new Vector3(0f, 0.8f, 0.82f), 0.06f, 0.12f, M("gold"));
            m.Box(new Vector3(0f, 0.26f, -0.05f), new Vector3(0.56f, 0.12f, 0.6f), M(saddles[seed % saddles.Length]));
            m.Beam(new Vector3(0f, 0.12f, -0.62f), new Vector3(0f, -0.4f, -0.95f), 0.08f, 0.12f, M("gold"));
            m.Beam(new Vector3(0.13f, -0.15f, 0.45f), new Vector3(0.13f, -0.35f, 0.95f), 0.08f, 0.09f, coat);
            m.Beam(new Vector3(-0.13f, -0.15f, 0.45f), new Vector3(-0.13f, -0.55f, 0.7f), 0.08f, 0.09f, coat);
            m.Beam(new Vector3(0.13f, -0.15f, -0.45f), new Vector3(0.13f, -0.6f, -0.85f), 0.08f, 0.09f, coat);
            m.Beam(new Vector3(-0.13f, -0.15f, -0.45f), new Vector3(-0.13f, -0.5f, -1.0f), 0.08f, 0.09f, coat);
            m.Pop();
        }

        // ================================================================ the waltzer
        void BuildWaltzer()
        {
            var wz = Node(front, "Waltzer", L(100f, 48f));
            var purple = M("paintPurple");
            fm.Lathe(Vector3.zero, new[] { new Vector2(11.8f, 0f), new Vector2(11.8f, 1.0f), new Vector2(11.2f, 1.0f) }, M("steelPlate"), 36);
            fm.Lathe(Vector3.zero, new[] { new Vector2(11.82f, 0.1f), new Vector2(11.82f, 0.9f) }, M("plyBlack"), 36);
            Col(wz, new Vector3(0f, 0.5f, 0f), new Vector3(23.6f, 1f, 16.6f));
            Col(wz, new Vector3(0f, 0.5f, 0f), new Vector3(16.6f, 1f, 23.6f));
            for (int s = 0; s < 4; s++) fm.Box(new Vector3(0f, 0.13f + s * 0.25f, -12.2f - (3 - s) * 0.3f), new Vector3(4f, 0.25f, 0.3f), M("steelPlate"));
            // columns, canopy (static)
            for (int i = 0; i < 10; i++)
            {
                float a = i * Mathf.PI * 2f / 10f;
                var p = new Vector3(Mathf.Cos(a) * 11.5f, 1f, Mathf.Sin(a) * 11.5f);
                if (p.z < -9f && Mathf.Abs(p.x) < 3f) continue;
                fm.Cyl(p, p + Vector3.up * 5.3f, 0.16f, purple, 8);
                Col(wz, p + Vector3.up * 2.6f, new Vector3(0.35f, 5.3f, 0.35f));
            }
            for (int s = 0; s < 24; s++)
            {
                float a0 = s * 15f, a1 = a0 + 15f;
                fm.Lathe(Vector3.zero, new[] { new Vector2(12.4f, 6.4f), new Vector2(7f, 7.7f), new Vector2(2f, 8.7f), new Vector2(0f, 8.8f) }, M(s % 2 == 0 ? "canvasRed" : "canvasWhite"), 2, a0, a1);
                fm.Lathe(Vector3.zero, new[] { new Vector2(12.45f, 5.4f), new Vector2(12.45f, 6.4f) }, M("plyPurple"), 2, a0, a1);
                fm.Lathe(Vector3.zero, new[] { new Vector2(0f, 7.9f), new Vector2(12.3f, 6.3f) }, M("plyBlack"), 2, a0, a1);
            }
            for (int i = 0; i < 140; i++)
            {
                float a = i * Mathf.PI * 2f / 140f;
                glow.Bulb(new Vector3(Mathf.Cos(a) * 12.52f, 6.15f, Mathf.Sin(a) * 12.52f), 0.06f, M(i % 2 == 0 ? "ledMagenta" : "ledCyan"));
                glow.Bulb(new Vector3(Mathf.Cos(a) * 12.52f, 5.65f, Mathf.Sin(a) * 12.52f), 0.06f, M(Chance(0.05f) ? "bulbDead" : "bulbWarm"));
            }
            // the backflash: the painted board behind the ride, with the name in tube
            var bf = new Vector3(0f, 0f, 13.6f);
            fm.Box(bf + new Vector3(0f, 4.6f, 0f), new Vector3(26f, 7.2f, 0.3f), M("plyPurple"));
            fm.Box(bf + new Vector3(0f, 8.6f, 0f), new Vector3(14f, 1.4f, 0.3f), M("plyPurple"));
            for (int k = -5; k <= 5; k++)
            {
                var c = bf + new Vector3(k * 2.4f, 2f, -0.18f);
                fm.Box(c, new Vector3(1.9f, 1.4f, 0.04f), M(k % 2 == 0 ? "plyCream" : "plyRed"));
            }
            FunText.Neon(glow, "WALTZER", bf + new Vector3(0f, 5.6f, -0.25f), Vector3.right, Vector3.up, 2.6f, M("neonPink"));
            FunText.Neon(glow, "FASTER FASTER", bf + new Vector3(0f, 3.4f, -0.25f), Vector3.right, Vector3.up, 0.8f, M("neonCyan"));
            for (int r = 0; r < 14; r++)
            {
                float a = Mathf.Lerp(10f, 170f, r / 13f) * Mathf.Deg2Rad;
                BulbLine(glow, bf + new Vector3(0f, 8.4f, -0.2f) + new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * 0.8f, bf + new Vector3(0f, 8.4f, -0.2f) + new Vector3(Mathf.Cos(a), Mathf.Sin(a) * 0.7f, 0f) * 6.5f, 0.45f, r % 2 == 0 ? "bulbWarm" : "ledMagenta", 0.06f);
            }
            BulbLine(glow, bf + new Vector3(-13f, 8.25f, -0.2f), bf + new Vector3(13f, 8.25f, -0.2f), 0.4f, "ledCyan");
            BulbLine(glow, bf + new Vector3(-13f, 1.0f, -0.2f), bf + new Vector3(13f, 1.0f, -0.2f), 0.4f, "ledCyan");
            Col(wz, bf + new Vector3(0f, 4.6f, 0.2f), new Vector3(26f, 9f, 0.6f));
            // operator's box with the microphone that called "scream if you want to go faster"
            var ob = new Vector3(-13.5f, 0f, -5f);
            fm.Box(ob + Vector3.up * 1.4f, new Vector3(2.4f, 2.8f, 2.2f), M("plyPurple"));
            fm.Box(ob + new Vector3(1.21f, 1.7f, 0f), new Vector3(0.03f, 1f, 1.6f), M("windowLit"));
            fm.Box(ob + Vector3.up * 2.9f, new Vector3(2.8f, 0.2f, 2.6f), M("paintBlack"));
            foreach (float z in new[] { -1.6f, 1.6f })
            {
                fm.Cyl(ob + new Vector3(0.8f, 2.9f, z), ob + new Vector3(0.8f, 4.2f, z), 0.05f, M("steelPlate"), 6);
                fm.Box(ob + new Vector3(0.8f, 4.5f, z), new Vector3(0.7f, 0.9f, 0.6f), M("paintBlack"));
            }
            Col(wz, ob + Vector3.up * 1.4f, new Vector3(2.4f, 2.8f, 2.2f));
            Loot(wz, ob + new Vector3(0f, 0.1f, 1.6f), "lt_store", 0.5f);
            fm.Emit(wz, "WaltzerStructure");
            glow.Emit(wz, "WaltzerLights", false);

            // the platform and the cars turn
            var rot = Node(wz, "Rotor_Waltzer", Vector3.zero);
            rotors.Add(rot);
            fm.Lathe(new Vector3(0f, 1f, 0f), new[] { new Vector2(11.1f, 0f), new Vector2(11.1f, 0.08f), new Vector2(2f, 0.08f) }, M("steelPlate"), 36);
            fm.Cyl(new Vector3(0f, 1f, 0f), new Vector3(0f, 4.2f, 0f), 1.6f, M("paintCream"), 12);
            fm.Lathe(new Vector3(0f, 4.2f, 0f), new[] { new Vector2(1.9f, 0f), new Vector2(0.4f, 3.4f), new Vector2(0f, 3.6f) }, M("paintRed"), 12);
            string[] cols = { "paintRed", "paintCream", "paintRed", "paintBlue", "paintRed", "paintCream", "paintTeal" };
            for (int c = 0; c < 7; c++)
            {
                float a = c * Mathf.PI * 2f / 7f;
                var p = new Vector3(Mathf.Cos(a) * 7.2f, 1.08f, Mathf.Sin(a) * 7.2f);
                float spin = c * 47f + (c == 2 ? 0f : 0f);
                fm.Cyl(p, p + Vector3.up * 0.1f, 1.8f, M("plyBlack"), 14);
                fm.Push(p + Vector3.up * 0.1f, Quaternion.Euler(c == 4 ? 14f : 0f, spin, 0f));
                var body = M(cols[c]);
                fm.Lathe(Vector3.zero, new[] { new Vector2(0.9f, 0f), new Vector2(1.35f, 0.35f), new Vector2(1.38f, 1.05f), new Vector2(1.46f, 1.12f) }, body, 16, 0f, 270f);
                fm.Lathe(Vector3.zero, new[] { new Vector2(1.25f, 1.1f), new Vector2(1.22f, 0.5f), new Vector2(0f, 0.45f) }, M("paintBlack"), 16, 0f, 270f);
                var lip = new List<Vector3>();
                for (int i = 0; i <= 27; i++) { float b = i * 10f * Mathf.Deg2Rad; lip.Add(new Vector3(Mathf.Cos(b) * 1.46f, 1.15f, Mathf.Sin(b) * 1.46f)); }
                fm.Tube(lip, 0.05f, M("chrome"), 5);
                fm.Box(new Vector3(-0.35f, 0.7f, 0.35f), new Vector3(1.2f, 0.5f, 1.2f), Quaternion.Euler(0f, 45f, 0f), M("canvasRed"));
                fm.Pop();
            }
            fm.Emit(rot, "WaltzerRotor", true, false);
            Col(rot, new Vector3(0f, 2.6f, 0f), new Vector3(3.2f, 3.2f, 3.2f));
            for (int c = 0; c < 7; c++)
            {
                float a = c * Mathf.PI * 2f / 7f;
                Col(rot, new Vector3(Mathf.Cos(a) * 7.2f, 1.7f, Mathf.Sin(a) * 7.2f), new Vector3(2.6f, 1.2f, 2.6f));
            }
            AddLight(wz, new Vector3(0f, 5.5f, 0f), new Color(1f, 0.3f, 0.65f), 3.5f, 18f);
        }

        // ================================================================ dodgems
        void BuildDodgems()
        {
            var dg = Node(front, "Dodgems", L(-60f, 42f));
            const float hx = 13f, hz = 8f;
            fm.Box(new Vector3(0f, 0.15f, 0f), new Vector3(hx * 2f, 0.3f, hz * 2f), M("steelPlate"));
            fm.Box(new Vector3(0f, 0.12f, 0f), new Vector3(hx * 2f + 3.2f, 0.24f, hz * 2f + 3.2f), M("planks"));
            Col(dg, new Vector3(0f, 0.15f, 0f), new Vector3(hx * 2f + 3.2f, 0.3f, hz * 2f + 3.2f));
            // rubber bumper all round, a gap on the avenue side
            fm.Box(new Vector3(0f, 0.55f, hz), new Vector3(hx * 2f, 0.5f, 0.3f), M("rubber"));
            fm.Box(new Vector3(0f, 0.55f, -hz), new Vector3(hx * 2f, 0.5f, 0.3f), M("rubber"));
            fm.Box(new Vector3(-hx, 0.55f, 0f), new Vector3(0.3f, 0.5f, hz * 2f), M("rubber"));
            fm.Box(new Vector3(hx, 0.55f, -hz * 0.5f - 1f), new Vector3(0.3f, 0.5f, hz - 2f), M("rubber"));
            fm.Box(new Vector3(hx, 0.55f, hz * 0.5f + 1f), new Vector3(0.3f, 0.5f, hz - 2f), M("rubber"));
            Col(dg, new Vector3(0f, 0.55f, hz), new Vector3(hx * 2f, 0.5f, 0.3f));
            Col(dg, new Vector3(0f, 0.55f, -hz), new Vector3(hx * 2f, 0.5f, 0.3f));
            Col(dg, new Vector3(-hx, 0.55f, 0f), new Vector3(0.3f, 0.5f, hz * 2f));
            // columns, the contact grid, the roof
            for (float x = -hx - 1.2f; x <= hx + 1.3f; x += (hx * 2f + 2.4f) / 6f)
            foreach (float z in new[] { -hz - 1.2f, hz + 1.2f })
            {
                fm.Box(new Vector3(x, 2.5f, z), new Vector3(0.28f, 4.6f, 0.28f), M("paintCream"));
                Col(dg, new Vector3(x, 2.5f, z), new Vector3(0.3f, 4.6f, 0.3f));
            }
            fm.Box(new Vector3(0f, 4.45f, 0f), new Vector3(hx * 2f + 2.6f, 0.06f, hz * 2f + 2.6f), M("paintBlack"));
            for (float x = -hx; x <= hx; x += 0.8f) fm.Box(new Vector3(x, 4.38f, 0f), new Vector3(0.03f, 0.06f, hz * 2f), M("steelPlate"));
            for (float z = -hz; z <= hz; z += 0.8f) fm.Box(new Vector3(0f, 4.36f, z), new Vector3(hx * 2f, 0.06f, 0.03f), M("steelPlate"));
            float eave = 4.8f, ridge = 7.0f, ex = hx + 1.6f, ez = hz + 1.8f;
            for (float x = -ex; x < ex - 0.01f; x += 2f)
            {
                var mat = M(Mathf.RoundToInt((x + ex) / 2f) % 2 == 0 ? "canvasRed" : "canvasWhite");
                float x1 = Mathf.Min(ex, x + 2f);
                fm.Quad4(new Vector3(x, eave, -ez), new Vector3(x1, eave, -ez), new Vector3(x1, ridge, 0f), new Vector3(x, ridge, 0f), new Vector3(0f, 1f, -1f), mat);
                fm.Quad4(new Vector3(x, eave, ez), new Vector3(x, ridge, 0f), new Vector3(x1, ridge, 0f), new Vector3(x1, eave, ez), new Vector3(0f, 1f, 1f), mat);
                fm.Quad4(new Vector3(x, eave - 0.02f, -ez), new Vector3(x, ridge - 0.02f, 0f), new Vector3(x1, ridge - 0.02f, 0f), new Vector3(x1, eave - 0.02f, -ez), new Vector3(0f, -1f, 1f), mat);
                fm.Quad4(new Vector3(x, eave - 0.02f, ez), new Vector3(x1, eave - 0.02f, ez), new Vector3(x1, ridge - 0.02f, 0f), new Vector3(x, ridge - 0.02f, 0f), new Vector3(0f, -1f, -1f), mat);
            }
            foreach (float sx in new[] { -1f, 1f })
            {
                fm.Quad4(new Vector3(sx * ex, eave, -ez), new Vector3(sx * ex, eave, ez), new Vector3(sx * ex, ridge, 0f), new Vector3(sx * ex, ridge, 0f), new Vector3(sx, 0f, 0f), M("plyCream"));
                fm.Quad4(new Vector3(sx * ex, eave, -ez), new Vector3(sx * ex, ridge, 0f), new Vector3(sx * ex, ridge, 0f), new Vector3(sx * ex, eave, ez), new Vector3(-sx, 0f, 0f), M("plyCream"));
            }
            // fascias with the name in bulbs on both long sides and LEDs along the eaves
            foreach (float sz in new[] { -1f, 1f })
            {
                var fc = new Vector3(0f, eave - 0.1f, sz * (ez + 0.05f));
                fm.Box(fc, new Vector3(ex * 2f + 0.2f, 1.2f, 0.12f), M("plyBlue"));
                FunText.Bulbs(glow, "DODGEMS", fc + new Vector3(0f, 0f, sz * 0.1f), sz < 0 ? Vector3.right : Vector3.left, Vector3.up, 0.8f, M("bulbWarm"), M("bulbDead"), rng);
                BulbLine(glow, new Vector3(-ex, eave + 0.55f, sz * (ez + 0.14f)), new Vector3(ex, eave + 0.55f, sz * (ez + 0.14f)), 0.35f, "ledCyan", 0.05f);
                BulbLine(glow, new Vector3(-ex, eave - 0.65f, sz * (ez + 0.14f)), new Vector3(ex, eave - 0.65f, sz * (ez + 0.14f)), 0.35f, "ledMagenta", 0.05f);
            }
            // cash box at the corner
            var cash = new Vector3(hx + 2.6f, 0f, -hz - 1.8f);
            fm.Box(cash + Vector3.up * 1.3f, new Vector3(2f, 2.6f, 1.8f), M("plyCream"));
            fm.Box(cash + new Vector3(0f, 1.5f, -0.91f), new Vector3(1.4f, 0.7f, 0.03f), M("windowLit"));
            fm.Box(cash + Vector3.up * 2.7f, new Vector3(2.4f, 0.2f, 2.2f), M("paintRed"));
            var cashCol = Col(dg, cash + Vector3.up * 1.3f, new Vector3(2f, 2.6f, 1.8f), 0f, "CashBox");
            BuildKit.Container(ctx.build, cashCol, "lt_store", "Cash Box", 1, 2, null, 0.3f);
            // the cars, where they stopped
            string[] cols = { "paintRed", "paintCream", "paintBlue", "paintRed", "paintTeal", "paintRed", "paintCream", "paintOrange" };
            for (int c = 0; c < 15; c++)
            {
                Vector3 p; float yaw;
                if (c < 4) { p = new Vector3(-hx + 1.6f + c * 0.7f, 0.3f, -hz + 1.3f + c * 1.6f); yaw = 160f + c * 25f; }   // the pile-up
                else { p = new Vector3(R(-hx + 2f, hx - 2f), 0.3f, R(-hz + 2f, hz - 2f)); yaw = R(0f, 360f); }
                bool flipped = c == 6;
                fm.Push(p + (flipped ? Vector3.up * 0.9f : Vector3.zero), Quaternion.Euler(0f, yaw, flipped ? 180f : 0f));
                DodgemCar(fm, M(cols[c % cols.Length]), !flipped);
                fm.Pop();
                Col(dg, p + Vector3.up * 0.45f, new Vector3(1.5f, 0.9f, 2.3f), yaw);
            }
            fm.Emit(dg, "Dodgems");
            glow.Emit(dg, "DodgemLights", false);
            AddLight(dg, new Vector3(0f, 3.8f, 0f), new Color(0.75f, 0.85f, 1f), 3f, 18f);
            Loot(dg, new Vector3(-hx + 2.2f, 0.4f, -hz + 2.5f), "lt_house", 0.45f);
        }

        void DodgemCar(FunMesh m, Material body, bool pole)
        {
            m.Box(new Vector3(0f, 0.18f, 0f), new Vector3(1.3f, 0.28f, 2.1f), M("steelPlate"));
            var ring = new List<Vector3>();
            for (int i = 0; i < 20; i++)
            {
                float a = i * Mathf.PI * 2f / 20f;
                ring.Add(new Vector3(Mathf.Cos(a) * 0.74f, 0.22f, Mathf.Sin(a) * 1.13f));
            }
            m.Tube(ring, 0.1f, M("rubber"), 6, true);
            m.Box(new Vector3(0f, 0.5f, 0.35f), new Vector3(1.2f, 0.45f, 1.1f), Quaternion.Euler(-12f, 0f, 0f), body);
            m.Box(new Vector3(0f, 0.6f, -0.55f), new Vector3(1.2f, 0.65f, 0.7f), body);
            m.Box(new Vector3(0f, 0.55f, -0.3f), new Vector3(0.9f, 0.12f, 0.5f), M("paintBlack"));
            m.Cyl(new Vector3(0f, 0.62f, 0.15f), new Vector3(0f, 0.86f, 0.05f), 0.02f, M("chrome"), 5);
            m.Cyl(new Vector3(0f, 0.86f, 0.05f), new Vector3(0f, 0.9f, 0.03f), 0.16f, M("paintBlack"), 10);
            if (pole) m.Cyl(new Vector3(0f, 0.9f, -0.85f), new Vector3(0f, 4.05f, -0.85f), 0.022f, M("chrome"), 5);
        }

        // ================================================================ helter-skelter
        void BuildHelterSkelter()
        {
            var hs = Node(front, "HelterSkelter", L(135f, 105f));
            const float baseR = 3.4f, topR = 2.4f, top = 15.5f;
            float TowerR(float y) => Mathf.Lerp(baseR, topR, y / top);
            // lighthouse bands of red and cream
            for (int b = 0; b < 6; b++)
            {
                float y0 = b * top / 6f, y1 = (b + 1) * top / 6f;
                fm.Lathe(Vector3.zero, new[] { new Vector2(TowerR(y0), y0), new Vector2(TowerR(y1), y1) }, M(b % 2 == 0 ? "plyRed" : "plyCream"), 8);
            }
            fm.Lathe(Vector3.zero, new[] { new Vector2(3.8f, top), new Vector2(3.8f, top + 0.2f), new Vector2(0f, top + 0.2f) }, M("planks"), 16);
            for (int i = 0; i < 16; i++)
            {
                float a = i * Mathf.PI * 2f / 16f;
                fm.Box(new Vector3(Mathf.Cos(a) * 3.7f, top + 0.7f, Mathf.Sin(a) * 3.7f), new Vector3(0.06f, 1f, 0.06f), M("paintWhite"));
            }
            var rail = new List<Vector3>();
            for (int i = 0; i < 32; i++) { float a = i * Mathf.PI * 2f / 32f; rail.Add(new Vector3(Mathf.Cos(a) * 3.7f, top + 1.2f, Mathf.Sin(a) * 3.7f)); }
            fm.Tube(rail, 0.04f, M("paintWhite"), 5, true);
            for (int i = 0; i < 6; i++)
            {
                float a = i * Mathf.PI * 2f / 6f;
                fm.Cyl(new Vector3(Mathf.Cos(a) * 2.2f, top + 0.2f, Mathf.Sin(a) * 2.2f), new Vector3(Mathf.Cos(a) * 2.2f, top + 2.6f, Mathf.Sin(a) * 2.2f), 0.07f, M("paintWhite"), 6);
            }
            for (int s = 0; s < 12; s++)
                fm.Lathe(Vector3.zero, new[] { new Vector2(3.4f, top + 2.6f), new Vector2(0f, top + 6f) }, M(s % 2 == 0 ? "canvasRed" : "canvasWhite"), 2, s * 30f, s * 30f + 30f);
            fm.Cyl(new Vector3(0f, top + 6f, 0f), new Vector3(0f, top + 8.2f, 0f), 0.05f, M("paintWhite"), 6);
            fm.Box(new Vector3(0f, top + 7.8f, 0.55f), new Vector3(0.03f, 0.5f, 1.1f), M("canvasRed"));
            // the chute: 3.5 turns of a U-section down round the tower, on brackets
            float yTop = top - 0.2f, yBot = 0.6f;
            const int steps = 3 * 72 + 36;
            for (int i = 0; i < steps; i++)
            {
                float t0 = i / (float)steps, t1 = (i + 1) / (float)steps;
                float a0 = t0 * 3.5f * Mathf.PI * 2f, a1 = t1 * 3.5f * Mathf.PI * 2f;
                float y0 = Mathf.Lerp(yTop, yBot, t0), y1 = Mathf.Lerp(yTop, yBot, t1);
                float r0 = TowerR(y0) + 0.25f, r1 = TowerR(y1) + 0.25f;
                Vector3 D(float a) => new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                Vector3 in0 = D(a0) * r0 + Vector3.up * y0, in1 = D(a1) * r1 + Vector3.up * y1;
                Vector3 out0 = D(a0) * (r0 + 1.1f) + Vector3.up * y0, out1 = D(a1) * (r1 + 1.1f) + Vector3.up * y1;
                fm.Quad4(in0, out0, out1, in1, Vector3.up, M("timber"));
                fm.Quad4(in0 - Vector3.up * 0.06f, in1 - Vector3.up * 0.06f, out1 - Vector3.up * 0.06f, out0 - Vector3.up * 0.06f, Vector3.down, M("plyCream"));
                fm.Quad4(out0, out0 + Vector3.up * 0.42f, out1 + Vector3.up * 0.42f, out1, D((a0 + a1) * 0.5f), M("plyCream"));
                fm.Quad4(out0, out1, out1 + Vector3.up * 0.42f, out0 + Vector3.up * 0.42f, -D((a0 + a1) * 0.5f), M("timber"));
                if (i % 12 == 0) fm.Beam(D(a0) * (r0 - 0.25f) + Vector3.up * (y0 - 0.7f), out0 - Vector3.up * 0.06f, 0.08f, 0.1f, M("paintWhite"));
                if (i % 3 == 0) glow.Bulb(out0 + Vector3.up * 0.48f, 0.05f, M(Chance(0.05f) ? "bulbDead" : (i / 3) % 4 == 0 ? "ledMagenta" : "bulbWarm"));
            }
            for (int i = 0; i < 24; i++)
            {
                float a = i * Mathf.PI * 2f / 24f;
                glow.Bulb(new Vector3(Mathf.Cos(a) * 3.45f, top + 2.6f, Mathf.Sin(a) * 3.45f), 0.06f, M("bulbWarm"));
            }
            for (int r = 0; r < 12; r++)
            {
                float a = r * Mathf.PI * 2f / 12f;
                for (float t = 0.1f; t < 1f; t += 0.18f)
                    glow.Bulb(new Vector3(Mathf.Cos(a) * 3.45f * (1f - t), top + 2.6f + 3.4f * t + 0.05f, Mathf.Sin(a) * 3.45f * (1f - t)), 0.05f, M("ledCyan"));
            }
            // door, the coir mats at the bottom, the name board
            fm.Box(new Vector3(0f, 1.1f, -3.3f), new Vector3(1.1f, 2.2f, 0.3f), M("dark"));
            for (int k = 0; k < 6; k++) fm.Box(new Vector3(5.4f + R(-0.1f, 0.1f), 0.05f + k * 0.04f, -2f + R(-0.1f, 0.1f)), new Vector3(0.8f, 0.04f, 1.6f), Quaternion.Euler(0f, R(-8f, 8f), 0f), M("canvasYellow"));
            var sb = new Vector3(0f, 0f, -7f);
            fm.Box(sb + Vector3.up * 2.2f, new Vector3(7.6f, 1.1f, 0.2f), M("plyRed"));
            foreach (float sx in new[] { -3.5f, 3.5f }) fm.Box(sb + new Vector3(sx, 1f, 0f), new Vector3(0.16f, 2f, 0.16f), M("gold"));
            FunText.Bulbs(glow, "THE LIGHTHOUSE", sb + new Vector3(0f, 2.2f, -0.12f), Vector3.right, Vector3.up, 0.6f, M("bulbWarm"), M("bulbDead"), rng);
            Col(hs, sb + Vector3.up * 1.6f, new Vector3(7.6f, 3.2f, 0.3f));
            Col(hs, new Vector3(0f, top * 0.5f, 0f), new Vector3(5.2f, top, 5.2f));
            Col(hs, new Vector3(0f, top * 0.5f, 0f), new Vector3(5.2f, top, 5.2f), 45f);
            fm.Emit(hs, "HelterSkelter");
            glow.Emit(hs, "HelterLights", false);
        }

        // ================================================================ Y Ddraig, the wooden rollercoaster
        static readonly Vector3[] CoasterPts =
        {
            new Vector3(30f, 1.6f, 128f), new Vector3(48f, 1.6f, 128f), new Vector3(56f, 2.4f, 128f), new Vector3(72f, 11f, 128f),
            new Vector3(88f, 19.5f, 128f), new Vector3(95f, 20.2f, 128.6f), new Vector3(101f, 17f, 130f), new Vector3(110f, 8f, 132f),
            new Vector3(118f, 2.6f, 135f), new Vector3(132f, 6f, 141f), new Vector3(146f, 9.5f, 150f), new Vector3(143f, 8f, 161f),
            new Vector3(130f, 5f, 165f), new Vector3(113f, 10.5f, 166f), new Vector3(97f, 3f, 166f), new Vector3(81f, 8.5f, 166f),
            new Vector3(65f, 2.8f, 166f), new Vector3(49f, 6f, 165f), new Vector3(34f, 4f, 162f), new Vector3(22f, 3.4f, 154f),
            new Vector3(18f, 2.6f, 142f), new Vector3(22f, 1.8f, 132f),
        };

        static Vector3 CatmullClosed(Vector3[] p, float t)
        {
            int n = p.Length;
            float f = t * n;
            int i = Mathf.FloorToInt(f) % n;
            float u = f - Mathf.Floor(f);
            Vector3 p0 = p[(i - 1 + n) % n], p1 = p[i], p2 = p[(i + 1) % n], p3 = p[(i + 2) % n];
            return 0.5f * (2f * p1 + (-p0 + p2) * u + (2f * p0 - 5f * p1 + 4f * p2 - p3) * u * u + (-p0 + 3f * p1 - 3f * p2 + p3) * u * u * u);
        }

        void BuildCoaster()
        {
            var co = Node(front, "YDdraig_Coaster", Vector3.zero);
            // sample the closed spline evenly (about 0.8 m)
            var raw = new List<Vector3>();
            for (int i = 0; i < 4000; i++) raw.Add(CatmullClosed(CoasterPts, i / 4000f));
            var pts = new List<Vector3> { raw[0] };
            float acc = 0f;
            for (int i = 1; i < raw.Count; i++)
            {
                acc += Vector3.Distance(raw[i], raw[i - 1]);
                if (acc >= 0.8f) { pts.Add(raw[i]); acc = 0f; }
            }
            int n = pts.Count;
            var wood = M("timber"); var rail = M("steelPlate");
            var right = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                var T = (pts[(i + 1) % n] - pts[(i - 1 + n) % n]).normalized;
                var rr = Vector3.Cross(Vector3.up, T); rr.y = 0f;
                right[i] = rr.sqrMagnitude > 1e-6f ? rr.normalized : Vector3.right;
            }
            bool InStation(Vector3 p) => p.x > 26f && p.x < 52f && Mathf.Abs(p.z - 128f) < 3f;
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                Vector3 a = pts[i], b = pts[j];
                foreach (float s in new[] { -0.55f, 0.55f })
                {
                    fm.Beam(a + right[i] * s, b + right[j] * s, 0.2f, 0.28f, wood);
                    fm.Beam(a + right[i] * s + Vector3.up * 0.15f, b + right[j] * s + Vector3.up * 0.15f, 0.12f, 0.03f, rail);
                }
                fm.Box((a + b) * 0.5f - Vector3.up * 0.2f, new Vector3(1.8f, 0.14f, 0.2f), Quaternion.LookRotation(b - a, Vector3.up), wood);
                bool lift = a.x > 54f && a.x < 90f && Mathf.Abs(a.z - 128f) < 1.5f;
                if (lift)
                {
                    fm.Beam(a + Vector3.up * 0.02f, b + Vector3.up * 0.02f, 0.18f, 0.08f, M("paintBlack"));
                    fm.Beam(a + right[i] * 1.5f - Vector3.up * 0.15f, b + right[j] * 1.5f - Vector3.up * 0.15f, 0.8f, 0.06f, M("planks"));
                    if (i % 2 == 0) fm.Cyl(a + right[i] * 1.85f - Vector3.up * 0.15f, a + right[i] * 1.85f + Vector3.up * 0.95f, 0.025f, M("steelPlate"), 4);
                    if (i % 2 == 0) glow.Bulb(a + right[i] * 1.0f + Vector3.up * 0.25f, 0.06f, M(i % 4 == 0 ? "ledMagenta" : "bulbWarm"));
                    if (i % 2 == 0) glow.Bulb(a - right[i] * 1.0f + Vector3.up * 0.25f, 0.06f, M(i % 4 == 0 ? "ledMagenta" : "bulbWarm"));
                }
                else if (i % 4 == 0) glow.Bulb(a + right[i] * 0.85f + Vector3.up * 0.2f, 0.05f, M(Chance(0.06f) ? "bulbDead" : "bulbWarm"));
            }
            // bents of timber every ~3.2 m: two posts, ledgers every 2.6 m, crossed braces, tied along the track
            Vector3[] prevL = null, prevR = null;
            int bents = 0;
            for (int i = 0; i < n; i += 4)
            {
                var p = pts[i];
                if (InStation(p)) { prevL = prevR = null; continue; }
                float trackBottom = p.y - 0.35f;
                if (trackBottom < 0.8f) { prevL = prevR = null; continue; }
                Vector3 baseL = new Vector3(p.x, 0f, p.z) - right[i] * 1.2f, baseR = new Vector3(p.x, 0f, p.z) + right[i] * 1.2f;
                fm.Box(baseL + Vector3.up * trackBottom * 0.5f, new Vector3(0.22f, trackBottom, 0.22f), wood);
                fm.Box(baseR + Vector3.up * trackBottom * 0.5f, new Vector3(0.22f, trackBottom, 0.22f), wood);
                fm.Box(baseL + Vector3.up * 0.15f, new Vector3(0.6f, 0.3f, 0.6f), M("concrete"));
                fm.Box(baseR + Vector3.up * 0.15f, new Vector3(0.6f, 0.3f, 0.6f), M("concrete"));
                Col(co, baseL + Vector3.up * trackBottom * 0.5f, new Vector3(0.25f, trackBottom, 0.25f));
                Col(co, baseR + Vector3.up * trackBottom * 0.5f, new Vector3(0.25f, trackBottom, 0.25f));
                var levels = new List<float>();
                for (float y = 2.6f; y < trackBottom - 0.4f; y += 2.6f) levels.Add(y);
                levels.Add(trackBottom);
                float yPrev = 0.3f;
                var curL = new Vector3[levels.Count]; var curR = new Vector3[levels.Count];
                for (int k = 0; k < levels.Count; k++)
                {
                    float y = levels[k];
                    fm.Beam(baseL + Vector3.up * y, baseR + Vector3.up * y, 0.1f, 0.2f, wood);
                    fm.Beam(baseL + Vector3.up * yPrev, baseR + Vector3.up * y, 0.06f, 0.14f, wood);
                    fm.Beam(baseR + Vector3.up * yPrev, baseL + Vector3.up * y, 0.06f, 0.14f, wood);
                    curL[k] = baseL + Vector3.up * y; curR[k] = baseR + Vector3.up * y;
                    yPrev = y;
                }
                if (prevL != null)
                {
                    int m = Mathf.Min(prevL.Length, curL.Length);
                    for (int k = 0; k < m; k++)
                    {
                        fm.Beam(prevL[k], curL[k], 0.08f, 0.16f, wood);
                        fm.Beam(prevR[k], curR[k], 0.08f, 0.16f, wood);
                    }
                    if (m > 0) fm.Beam(prevL[0] - Vector3.up * (levels[0] - 0.3f), curL[0], 0.05f, 0.12f, wood);
                }
                prevL = curL; prevR = curR;
                bents++;
            }
            // the track and bents go out now: Emit flushes everything gathered so far into the node it is given
            fm.Emit(co, "CoasterTrack");
            glow.Emit(co, "CoasterTrackLights", false);
            // the station with its name, queue rails and the operator's cabin
            var st = Node(co, "Station", new Vector3(39f, 0f, 128f));
            fm.Box(new Vector3(0f, 0.65f, -3.2f), new Vector3(24f, 1.3f, 4f), M("planks"));
            fm.Box(new Vector3(0f, 0.65f, 3.2f), new Vector3(24f, 1.3f, 4f), M("planks"));
            Col(st, new Vector3(0f, 0.65f, -3.2f), new Vector3(24f, 1.3f, 4f));
            Col(st, new Vector3(0f, 0.65f, 3.2f), new Vector3(24f, 1.3f, 4f));
            for (float x = -11.5f; x <= 11.6f; x += 4.6f)
            foreach (float z in new[] { -5f, 5f })
            {
                fm.Box(new Vector3(x, 2.6f, z), new Vector3(0.25f, 5.2f, 0.25f), M("paintRed"));
                Col(st, new Vector3(x, 2.6f, z), new Vector3(0.25f, 5.2f, 0.25f));
            }
            fm.Quad4(new Vector3(-12.5f, 5.2f, -5.6f), new Vector3(12.5f, 5.2f, -5.6f), new Vector3(12.5f, 6.8f, 0f), new Vector3(-12.5f, 6.8f, 0f), new Vector3(0f, 1f, -0.3f), M("corrugatedPaint"));
            fm.Quad4(new Vector3(-12.5f, 5.2f, 5.6f), new Vector3(-12.5f, 6.8f, 0f), new Vector3(12.5f, 6.8f, 0f), new Vector3(12.5f, 5.2f, 5.6f), new Vector3(0f, 1f, 0.3f), M("corrugatedPaint"));
            fm.Quad4(new Vector3(-12.5f, 5.18f, -5.6f), new Vector3(-12.5f, 6.78f, 0f), new Vector3(12.5f, 6.78f, 0f), new Vector3(12.5f, 5.18f, -5.6f), new Vector3(0f, -1f, 0.3f), M("plyCream"));
            fm.Quad4(new Vector3(-12.5f, 5.18f, 5.6f), new Vector3(12.5f, 5.18f, 5.6f), new Vector3(12.5f, 6.78f, 0f), new Vector3(-12.5f, 6.78f, 0f), new Vector3(0f, -1f, -0.3f), M("plyCream"));
            fm.Box(new Vector3(0f, 6.4f, -5.75f), new Vector3(20f, 2.2f, 0.2f), M("plyRed"));
            FunText.Neon(glow, "Y DDRAIG", new Vector3(0f, 6.65f, -5.9f), Vector3.right, Vector3.up, 1.2f, M("neonPink"));
            FunText.Bulbs(glow, "THE DRAGON", new Vector3(0f, 5.65f, -5.9f), Vector3.right, Vector3.up, 0.42f, M("bulbWarm"), M("bulbDead"), rng);
            BulbLine(glow, new Vector3(-10f, 7.55f, -5.9f), new Vector3(10f, 7.55f, -5.9f), 0.35f, "ledCyan");
            for (int k = 0; k < 4; k++)
                Railing(fm, new Vector3(-10f, 1.3f, -2.6f - k * 0.8f), new Vector3(8f, 1.3f, -2.6f - k * 0.8f), 1f, M("chrome"), 3f, false);
            fm.Box(new Vector3(11f, 2.4f, 3.4f), new Vector3(2.2f, 2.2f, 2.2f), M("plyCream"));
            fm.Box(new Vector3(9.89f, 2.6f, 3.4f), new Vector3(0.03f, 0.9f, 1.6f), M("windowLit"));
            for (int s = 0; s < 5; s++) fm.Box(new Vector3(-13f - s * 0.3f, 0.13f + s * 0.26f, -3.2f), new Vector3(0.3f, 0.26f + s * 0.52f, 3f), M("planks"));
            fm.Emit(st, "StationBuild");
            glow.Emit(st, "StationLights", false);
            AddLight(st, new Vector3(0f, 4.6f, 0f), new Color(1f, 0.72f, 0.5f), 2.5f, 14f);
            Loot(st, new Vector3(11f, 1.4f, 3.4f), "lt_store", 0.6f);
            // the train: stalled near the top of the lift with its riders, one car tore off at the bottom of the drop
            for (int c = 0; c < 5; c++)
            {
                int idx = 0; float best = 1e9f;
                float wantX = 86f - c * 2.4f;
                for (int i = 0; i < n; i++) { float d = Mathf.Abs(pts[i].x - wantX) + Mathf.Abs(pts[i].z - 128f) * 4f; if (pts[i].x < 90f && d < best) { best = d; idx = i; } }
                var a = pts[idx]; var b = pts[(idx + 1) % n];
                fm.Push(a + Vector3.up * 0.55f, Quaternion.LookRotation(b - a, Vector3.up));
                CoasterCar(fm, c == 0);
                fm.Pop();
            }
            fm.Push(new Vector3(121f, 0.6f, 131.5f), Quaternion.Euler(0f, 70f, 160f));
            CoasterCar(fm, false);
            fm.Pop();
            Col(co, new Vector3(121f, 0.6f, 131.5f), new Vector3(1.8f, 1.2f, 2.4f), 70f);
            fm.Emit(co, "CoasterStructure");
            glow.Emit(co, "CoasterLights", false);
            Debug.Log($"[Funfair] coaster: {n} track samples, {bents} bents");
        }

        void CoasterCar(FunMesh m, bool lead)
        {
            m.Box(new Vector3(0f, 0.25f, 0f), new Vector3(1.6f, 0.5f, 2.2f), M("paintRed"));
            m.Box(new Vector3(0f, 0.65f, -0.75f), new Vector3(1.6f, 0.4f, 0.4f), M("paintRed"));
            m.Box(new Vector3(0f, 0.45f, 0.15f), new Vector3(1.3f, 0.12f, 0.9f), M("paintBlack"));
            m.Cyl(new Vector3(-0.6f, 0.75f, 0.45f), new Vector3(0.6f, 0.75f, 0.45f), 0.03f, M("chrome"), 5);
            if (lead)
            {
                // a dragon's head on the front car
                m.Box(new Vector3(0f, 0.75f, 1.2f), new Vector3(0.9f, 0.7f, 0.9f), Quaternion.Euler(-15f, 0f, 0f), M("paintRed"));
                m.Box(new Vector3(0f, 0.68f, 1.75f), new Vector3(0.7f, 0.4f, 0.6f), M("paintRed"));
                m.Box(new Vector3(0.25f, 1.2f, 1.05f), new Vector3(0.1f, 0.4f, 0.1f), Quaternion.Euler(-30f, 0f, 0f), M("gold"));
                m.Box(new Vector3(-0.25f, 1.2f, 1.05f), new Vector3(0.1f, 0.4f, 0.1f), Quaternion.Euler(-30f, 0f, 0f), M("gold"));
                m.Bulb(new Vector3(0.22f, 0.95f, 1.62f), 0.06f, M("emberRed"));
                m.Bulb(new Vector3(-0.22f, 0.95f, 1.62f), 0.06f, M("emberRed"));
            }
        }

        // ================================================================ Ty Ysbryd, the ghost train (the horde's sleep site)
        void BuildGhostTrain()
        {
            var gt = Node(front, "TyYsbryd_GhostTrain", L(-128f, 142f));
            const float hx = 22f, hz = 18f, h = 9f;
            var black = M("plyBlack");
            var walls = Node(gt, "Walls", Vector3.zero);
            // the facade faces the avenue (+x): an entrance and an exit
            Wall(fm, walls, new Vector3(hx, 0f, -hz), new Vector3(hx, 0f, hz), h, 0.3f, black, new Vector4(10f, 3.2f, 3.4f, 0f), new Vector4(26f, 3.2f, 3.4f, 0f));
            Wall(fm, walls, new Vector3(-hx, 0f, hz), new Vector3(-hx, 0f, -hz), h, 0.3f, M("corrugatedPaint"), new Vector4(18f, 1.2f, 2.1f, 0f));
            Wall(fm, walls, new Vector3(hx, 0f, hz), new Vector3(-hx, 0f, hz), h, 0.3f, M("corrugatedPaint"));
            Wall(fm, walls, new Vector3(-hx, 0f, -hz), new Vector3(hx, 0f, -hz), h, 0.3f, M("corrugatedPaint"));
            fm.Box(new Vector3(0f, h + 0.15f, 0f), new Vector3(hx * 2f + 0.4f, 0.3f, hz * 2f + 0.4f), M("corrugated"));
            fm.Box(new Vector3(0f, 0.04f, 0f), new Vector3(hx * 2f - 0.4f, 0.08f, hz * 2f - 0.4f), M("floor"));
            Col(gt, new Vector3(0f, h + 0.15f, 0f), new Vector3(hx * 2f + 0.4f, 0.3f, hz * 2f + 0.4f));
            // crenellations, two towers, a skull with ember eyes
            for (float z = -hz; z <= hz; z += 2f) fm.Box(new Vector3(hx + 0.1f, h + 0.7f, z), new Vector3(0.5f, 1.4f, 1f), black);
            foreach (float sz in new[] { -1f, 1f })
            {
                var tc = new Vector3(hx + 0.6f, 0f, sz * (hz + 0.4f));
                fm.Cyl(tc, tc + Vector3.up * 13f, 2.6f, M("plyPurple"), 6);
                fm.Lathe(tc + Vector3.up * 13f, new[] { new Vector2(3.1f, 0f), new Vector2(0f, 5f) }, black, 6);
                Col(gt, tc + Vector3.up * 6.5f, new Vector3(4.4f, 13f, 4.4f));
                for (int k = 0; k < 6; k++)
                {
                    float a = k * Mathf.PI / 3f;
                    BulbLine(glow, tc + new Vector3(Mathf.Cos(a) * 3.1f, 13f, Mathf.Sin(a) * 3.1f), tc + Vector3.up * 17.9f, 0.5f, "ledCyan", 0.05f);
                }
            }
            var skull = new Vector3(hx + 1.2f, h + 3.2f, 0f);
            fm.Sphere(skull, new Vector3(2.0f, 2.3f, 2.4f), M("paintCream"), 14, 8);
            fm.Box(skull + new Vector3(0.6f, -2.0f, 0f), new Vector3(1.6f, 1.0f, 2.2f), M("paintCream"));
            for (int t = -3; t <= 3; t++) fm.Box(skull + new Vector3(1.42f, -1.65f, t * 0.28f), new Vector3(0.1f, 0.4f, 0.2f), M("paintWhite"));
            foreach (float z in new[] { -0.8f, 0.8f })
            {
                fm.Sphere(skull + new Vector3(1.7f, 0.2f, z), new Vector3(0.45f, 0.55f, 0.5f), M("dark"), 8, 5);
                glow.Bulb(skull + new Vector3(2.05f, 0.2f, z), 0.16f, M("emberRed"));
            }
            fm.Box(new Vector3(hx + 0.25f, 6.6f, 0f), new Vector3(0.2f, 2.4f, 26f), M("plyPurple"));
            FunText.Neon(glow, "GHOST TRAIN", new Vector3(hx + 0.4f, 7.0f, 0f), Vector3.forward, Vector3.up, 1.6f, M("neonCyan"));
            FunText.Neon(glow, "TY YSBRYD", new Vector3(hx + 0.4f, 5.6f, 0f), Vector3.forward, Vector3.up, 0.9f, M("neonPink"));
            // painted panels: bats and gravestones as cut-out shapes
            for (int k = 0; k < 7; k++)
            {
                float z = -14f + k * 4.6f;
                if (Mathf.Abs(z - (-8f)) < 2.6f || Mathf.Abs(z - 8f) < 2.6f) continue;
                fm.Box(new Vector3(hx + 0.2f, 2.0f, z), new Vector3(0.06f, 2.6f, 1.6f), M(k % 2 == 0 ? "plyGreen" : "plyPurple"));
                fm.Box(new Vector3(hx + 0.24f, 3.4f, z), new Vector3(0.06f, 0.4f, 1.0f), M("plyCream"));
            }
            // front platform with the track looping out of the exit and back into the entrance
            fm.Box(new Vector3(hx + 4f, 0.45f, 0f), new Vector3(8f, 0.9f, hz * 2f), M("planks"));
            Col(gt, new Vector3(hx + 4f, 0.45f, 0f), new Vector3(8f, 0.9f, hz * 2f));
            for (int s = 0; s < 3; s++) fm.Box(new Vector3(hx + 8.3f + s * 0.3f, 0.15f + (2 - s) * 0.3f - 0.15f, 0f), new Vector3(0.3f, 0.3f + (2 - s) * 0.3f, 8f), M("planks"));
            var track = new List<Vector3>();
            for (int i = 0; i <= 40; i++)
            {
                float t = i / 40f;
                float a = Mathf.PI * t;
                track.Add(new Vector3(hx + 0.2f + Mathf.Sin(a) * 5.2f, 0.92f, -8f + 16f * (1f - Mathf.Cos(a)) * 0.5f));
            }
            foreach (float off in new[] { -0.35f, 0.35f })
            {
                var r = new List<Vector3>();
                for (int i = 0; i < track.Count; i++)
                {
                    var tt = (track[Mathf.Min(i + 1, track.Count - 1)] - track[Mathf.Max(i - 1, 0)]).normalized;
                    r.Add(track[i] + Vector3.Cross(Vector3.up, tt).normalized * off);
                }
                fm.Tube(r, 0.04f, M("steelPlate"), 5);
            }
            for (int c = 0; c < 3; c++)
            {
                var p = track[6 + c * 14];
                var nx = track[7 + c * 14];
                fm.Push(p + Vector3.up * 0.05f, Quaternion.LookRotation(nx - p, Vector3.up) * Quaternion.Euler(0f, 0f, c == 1 ? 75f : 0f));
                fm.Box(new Vector3(0f, 0.35f, 0f), new Vector3(1.1f, 0.6f, 1.6f), M("paintBlack"));
                fm.Box(new Vector3(0f, 0.75f, 0.7f), new Vector3(1.1f, 0.6f, 0.3f), M("paintRed"));
                fm.Sphere(new Vector3(0f, 0.95f, 0.9f), new Vector3(0.3f, 0.32f, 0.3f), M("paintCream"), 8, 5);
                fm.Pop();
            }
            // inside: black, a winding track, two set pieces, curtains of rubber strips at the doors
            var inner = new List<Vector3>();
            for (int i = 0; i <= 60; i++)
            {
                float t = i / 60f;
                inner.Add(new Vector3(hx - 1f - t * 36f, 0.1f, -8f + Mathf.Sin(t * Mathf.PI * 3f) * 7f + t * 16f));
            }
            fm.Tube(inner, 0.04f, M("steelPlate"), 4);
            fm.Box(new Vector3(-6f, 3f, -6f), new Vector3(0.2f, 6f, 14f), black);
            Col(gt, new Vector3(-6f, 3f, -6f), new Vector3(0.2f, 6f, 14f));
            fm.Box(new Vector3(6f, 3f, 7f), new Vector3(0.2f, 6f, 14f), black);
            Col(gt, new Vector3(6f, 3f, 7f), new Vector3(0.2f, 6f, 14f));
            fm.Box(new Vector3(-14f, 0.4f, 9f), new Vector3(0.8f, 0.6f, 2.1f), M("plyBlack"));
            fm.Box(new Vector3(-14f, 0.75f, 9.2f), new Vector3(0.85f, 0.1f, 1.4f), Quaternion.Euler(0f, 0f, 30f), M("plyBlack"));
            fm.Sphere(new Vector3(10f, 2.2f, -10f), new Vector3(0.5f, 0.6f, 0.5f), M("paintCream"), 8, 5);
            fm.Box(new Vector3(10f, 1.2f, -10f), new Vector3(0.5f, 1.4f, 0.3f), M("paintCream"));
            foreach (float z in new[] { -8f, 8f })
                for (float dz = -1.4f; dz <= 1.45f; dz += 0.22f)
                    fm.Box(new Vector3(hx - 0.1f, 2.2f, z + dz), new Vector3(0.02f, 2.3f, 0.18f), M("rubber"));
            fm.Emit(gt, "GhostTrain");
            glow.Emit(gt, "GhostTrainLights", false);
            AddLight(gt, new Vector3(0f, 4f, 0f), new Color(1f, 0.1f, 0.15f), 1.6f, 14f);
            AddLight(gt, new Vector3(hx + 6f, 6f, 0f), new Color(0.3f, 0.85f, 1f), 2.5f, 16f);
            Loot(gt, new Vector3(-12f, 0.1f, -12f), "lt_house", 0.5f);
            Loot(gt, new Vector3(14f, 0.1f, 12f), "lt_hardware", 0.5f);
        }
    }
}
