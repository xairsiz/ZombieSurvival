using System.Collections.Generic;
using UnityEngine;

namespace ZS.EditorTools.World
{
    // The lead's last pass (2026-11-30): the promenade read clean and empty in the dusk photos. This dresses it
    // with the evening's story: the escape by car, the crowd's things dropped where they ran, tape, a fallen
    // festoon, drag marks into the arcades, gulls. Everything small is merged into a few meshes.
    public partial class FunfairRegion
    {
        void BuildPromStory()
        {
            var st = Node(front, "PromStory", Vector3.zero);
            float top = PromTop + 0.012f;

            // ---- the escape by car: an ice-cream van that drove onto the prom and hit the railing, cars left behind
            GameObject van = null;
            CarPrefab("worn");
            if (carCache != null)
                foreach (var p in carCache) if (p && p.name.Contains("Van") && !p.name.Contains("Burnt")) { van = p; break; }
            if (van)
            {
                var inst = PrefabBaker.Place(van, st, W(104f, 1.6f, 0.35f), FrameYaw + 205f);
                inst.transform.rotation *= Quaternion.Euler(-4f, 0f, 7f);
                if (sandbox)
                    foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
                    {
                        var mats = r.sharedMaterials;
                        for (int i = 0; i < mats.Length; i++) if (!mats[i]) mats[i] = M("paintCream");
                        r.sharedMaterials = mats;
                    }
                // the cone on its roof, knocked crooked, and the "ICES" board
                var roof = Node(st, "IceCreamSign", new Vector3(104f, 2.75f, 1.6f), 205f);
                var sign = new FunMesh();
                sign.Push(Vector3.zero, Quaternion.Euler(0f, 0f, 14f));
                sign.Cyl(new Vector3(0f, 1.1f, 0f), new Vector3(0f, 0.05f, 0f), 0.42f, M("plyYellow"), 10, true, 0.04f);
                sign.Sphere(new Vector3(0f, 1.32f, 0f), new Vector3(0.48f, 0.4f, 0.48f), M("plyCream"), 10, 6);
                sign.Sphere(new Vector3(0.05f, 1.68f, 0f), new Vector3(0.36f, 0.3f, 0.36f), M("paintPink"), 10, 6);
                sign.Pop();
                sign.Box(new Vector3(0f, 0.25f, -0.9f), new Vector3(1.8f, 0.5f, 0.06f), M("plyBlue"));
                sign.Emit(roof, "Cone");
                var signGlow = new FunMesh();
                FunText.Bulbs(signGlow, "ICES", new Vector3(0f, 0.25f, -0.94f), Vector3.right, Vector3.up, 0.32f, M("bulbWarm"), M("bulbDead"), rng, 0.3f);
                signGlow.Emit(roof, "ConeBulbs", false);
                // the railing it hit, bent outwards over the drop; the cones and ices it shed
                fm.Box(new Vector3(102.5f, 0.5f, -2.9f), new Vector3(5f, 0.06f, 0.06f), Quaternion.Euler(0f, 8f, -28f), M("seaIron"));
                for (int k = 0; k < 30; k++)
                {
                    var p = new Vector3(R(96f, 112f), top, R(-1.5f, 6f));
                    fm.Cyl(p + Vector3.up * 0.04f, p + Vector3.up * 0.04f + Quaternion.Euler(0f, R(0f, 360f), 0f) * new Vector3(0.12f, 0f, 0f), 0.035f, M("plyYellow"), 6, true, 0.005f);
                    if (Chance(0.6f)) fm.Face(p + Vector3.up * 0.004f, Vector3.up, Vector3.right, R(0.05f, 0.14f), R(0.05f, 0.1f), M(Chance(0.5f) ? "plyCream" : "paintPink"));
                }
                for (int k = 0; k < 18; k++)
                {
                    var p = new Vector3(R(98f, 110f), top, R(-1f, 4f));
                    fm.Box(p, new Vector3(R(0.05f, 0.18f), 0.008f, R(0.05f, 0.15f)), Quaternion.Euler(0f, R(0f, 360f), 0f), M("glass"));
                }
                Region("Prom crash", 104f, 2f, 10f, 3, "Ninety-nine with a flake. He didn't make it off the prom.");
            }
            else Debug.LogError("[Funfair] no van prefab for the ice-cream van");
            // cars that tried the prom, and the esplanade jammed with the ones that didn't get away
            PlaceCar(st, "wreck", 46f, 9.5f, 115f);
            PlaceCar(st, "worn", 64f, 12.5f, 80f);
            PlaceCar(st, "burnt", -58f, 10f, 260f);
            Props.Smoke(ctx.build, st, L(-58f, 10f, 0.5f));
            for (int k = 0; k < 9; k++)
                PlaceCar(st, Chance(0.2f) ? "burnt" : Chance(0.5f) ? "wreck" : "worn", -300f + k * 70f + R(-15f, 15f), 256f + R(-2.5f, 2.5f), 90f + R(-25f, 25f) + (Chance(0.5f) ? 180f : 0f));

            // ---- what the crowd dropped: deckchairs and windbreaks blown over, prizes, pushchairs, food
            string[] stripes = { "canvasRed", "canvasWhite", "canvasRed", "canvasBlue" };
            for (int k = 0; k < 26; k++)
            {
                var p = new Vector3(R(PromW + 20f, PromE - 20f), top, R(1f, 14f));
                if (k < 14) p.x = R(-20f, 160f);
                float yaw = R(0f, 360f);
                fm.Push(p, Quaternion.Euler(0f, yaw, 0f));
                if (Chance(0.6f))
                {
                    // a deckchair on its back
                    fm.Beam(new Vector3(-0.28f, 0.05f, -0.6f), new Vector3(-0.28f, 0.05f, 0.6f), 0.03f, 0.04f, M("timber"));
                    fm.Beam(new Vector3(0.28f, 0.05f, -0.6f), new Vector3(0.28f, 0.05f, 0.6f), 0.03f, 0.04f, M("timber"));
                    fm.Beam(new Vector3(-0.28f, 0.05f, 0.2f), new Vector3(-0.28f, 0.45f, 0.5f), 0.03f, 0.04f, M("timber"));
                    fm.Beam(new Vector3(0.28f, 0.05f, 0.2f), new Vector3(0.28f, 0.45f, 0.5f), 0.03f, 0.04f, M("timber"));
                    fm.Box(new Vector3(0f, 0.07f, -0.1f), new Vector3(0.52f, 0.015f, 1.1f), Quaternion.Euler(4f, 0f, 0f), M(stripes[k % stripes.Length]));
                }
                else
                {
                    // a windbreak flat on the paving, poles splayed
                    for (int q = 0; q < 4; q++)
                    {
                        fm.Box(new Vector3(-1.5f + q * 1f + 0.5f, 0.02f, 0f), new Vector3(1f, 0.012f, 1.1f), M(stripes[(q + k) % stripes.Length]));
                        fm.Cyl(new Vector3(-1.5f + q * 1f, 0.03f, -0.7f), new Vector3(-1.5f + q * 1f + R(-0.2f, 0.2f), 0.03f, 0.75f), 0.02f, M("timber"), 5);
                    }
                }
                fm.Pop();
            }
            string[] fur = { "fur", "furPink", "furBlue" };
            for (int k = 0; k < 40; k++)
            {
                var p = new Vector3(k < 26 ? R(-10f, 160f) : R(PromW, PromE), top + 0.1f, R(0.5f, 15f));
                var mat = M(Pick(fur));
                float s = R(0.8f, 1.6f);
                fm.Push(p, Quaternion.Euler(0f, R(0f, 360f), R(-80f, 80f)));
                fm.Sphere(Vector3.zero, new Vector3(0.17f, 0.12f, 0.2f) * s, mat, 6, 4);
                fm.Sphere(new Vector3(0f, 0.09f, 0.2f) * s, Vector3.one * 0.12f * s, mat, 6, 4);
                fm.Sphere(new Vector3(0.08f, 0.18f, 0.24f) * s, Vector3.one * 0.04f * s, mat, 4, 3);
                fm.Sphere(new Vector3(-0.08f, 0.18f, 0.24f) * s, Vector3.one * 0.04f * s, mat, 4, 3);
                fm.Pop();
            }
            for (int k = 0; k < 5; k++) Pushchair(fm, new Vector3(k < 3 ? R(10f, 150f) : R(PromW, PromE), top, R(2f, 14f)), R(0f, 360f), Chance(0.6f));
            // chip papers, cups, candyfloss sticks, cans: thicker on the stretch by the arcades and kiosks
            for (int k = 0; k < 900; k++)
            {
                float u = k < 500 ? R(-20f, 170f) : R(PromW, PromE);
                var p = new Vector3(u, top, R(0.3f, 15.6f));
                var rot = Quaternion.Euler(0f, R(0f, 360f), 0f);
                int kind = Ri(0, 6);
                if (kind == 0) fm.Box(p + Vector3.up * 0.02f, new Vector3(0.28f, 0.04f, 0.2f), rot, M("paper"));                      // chip paper, screwed up
                else if (kind == 1) fm.Box(p, new Vector3(0.34f, 0.004f, 0.4f), rot * Quaternion.Euler(R(-3f, 3f), 0f, R(-3f, 3f)), M("paper"));   // flattened wrapper
                else if (kind == 2) fm.Cyl(p + Vector3.up * 0.04f, p + Vector3.up * 0.04f + rot * new Vector3(0.12f, 0f, 0f), 0.045f, M("cupRed"), 6, true, 0.035f);
                else if (kind == 3) fm.Cyl(p + Vector3.up * 0.033f, p + Vector3.up * 0.033f + rot * new Vector3(0.12f, 0f, 0f), 0.033f, M("canTin"), 6);
                else if (kind == 4)
                {
                    // a candyfloss stick with what's left of the floss
                    fm.Cyl(p + Vector3.up * 0.01f, p + Vector3.up * 0.01f + rot * new Vector3(0.35f, 0f, 0f), 0.006f, M("plyCream"), 4, false);
                    if (Chance(0.6f)) fm.Sphere(p + rot * new Vector3(0.3f, 0.05f, 0f), new Vector3(0.09f, 0.05f, 0.08f), M("paintPink"), 6, 4);
                }
                else fm.Box(p + Vector3.up * 0.03f, new Vector3(0.12f, 0.06f, 0.08f), rot, M("cupRed"));                                     // popcorn box
            }
            // a family's corner by the second shelter, where the dusk photo stands: the chairs, the pushchair, the
            // chips, the prize, the body and the trail away from it
            {
                var c = new Vector3(138f, top, 7f);
                for (int k = 0; k < 120; k++)
                {
                    var p = c + new Vector3(R(-7f, 7f), 0f, R(-5f, 6f));
                    var rot = Quaternion.Euler(0f, R(0f, 360f), 0f);
                    if (k % 3 == 0) fm.Box(p, new Vector3(0.34f, 0.004f, 0.4f), rot, M("paper"));
                    else if (k % 3 == 1) fm.Box(p + Vector3.up * 0.02f, new Vector3(0.26f, 0.04f, 0.18f), rot, M("paper"));
                    else fm.Cyl(p + Vector3.up * 0.04f, p + Vector3.up * 0.04f + rot * new Vector3(0.12f, 0f, 0f), 0.045f, M("cupRed"), 6, true, 0.035f);
                }
                Pushchair(fm, c + new Vector3(2.5f, 0f, -1f), 140f, true);
                fm.Push(c + new Vector3(-2f, 0f, 1.5f), Quaternion.Euler(0f, 30f, 0f));
                fm.Box(new Vector3(0f, 0.07f, 0f), new Vector3(0.52f, 0.015f, 1.1f), M("canvasRed"));
                fm.Beam(new Vector3(-0.28f, 0.05f, -0.6f), new Vector3(-0.28f, 0.05f, 0.6f), 0.03f, 0.04f, M("timber"));
                fm.Beam(new Vector3(0.28f, 0.05f, -0.6f), new Vector3(0.28f, 0.05f, 0.6f), 0.03f, 0.04f, M("timber"));
                fm.Pop();
                fm.Sphere(c + new Vector3(0.6f, 0.14f, -2.5f), new Vector3(0.3f, 0.22f, 0.36f), M("furPink"), 8, 5);
                fm.Sphere(c + new Vector3(0.6f, 0.3f, -2.1f), Vector3.one * 0.2f, M("furPink"), 8, 5);
                Props.Body(ctx.build, st, c + new Vector3(4f, 0f, 3f), 200f);
                fm.Face(c + new Vector3(4f, 0.003f, 3f), Vector3.up, Vector3.right, 1.3f, 0.9f, M("blood"));
                fm.Face(c + new Vector3(-3f, 0.002f, -3f), Vector3.up, Quaternion.Euler(0f, 25f, 0f) * Vector3.right, 3.2f, 1.8f, M("puddle"));
                for (float t = 0f; t < 14f; t += 0.8f)
                    fm.Face(c + new Vector3(4f - t, 0.004f, 3f - t * 0.55f), Vector3.up, new Vector3(-1f, 0f, -0.55f).normalized, R(0.3f, 0.45f), R(0.12f, 0.2f), M(t < 4f ? "blood" : "bloodDry"));
            }
            fm.Emit(st, "Dropped", true);

            // ---- police tape across the pier approach and round the crash, a fallen festoon, drag marks, gulls
            var tape = new List<(Vector3 a, Vector3 b)>
            {
                (new Vector3(-12f, 1.0f, 2f), new Vector3(-6f, 0.9f, 4.5f)), (new Vector3(6f, 0.9f, 4.5f), new Vector3(12f, 1.0f, 2f)),
                (new Vector3(96f, 0.95f, 0.5f), new Vector3(100f, 0.9f, 6.5f)), (new Vector3(100f, 0.9f, 6.5f), new Vector3(110f, 0.95f, 6f)),
                (new Vector3(110f, 0.95f, 6f), new Vector3(113f, 0.4f, 1f)),
            };
            foreach (var (a, b) in tape)
            {
                var pa = a + Vector3.up * PromTop; var pb = b + Vector3.up * PromTop;
                fm.Cyl(pa + Vector3.down * (pa.y - PromTop), pa, 0.03f, M("paintRed"), 6);
                fm.Cyl(pb + Vector3.down * (pb.y - PromTop), pb, 0.03f, M("paintRed"), 6);
                int n = Mathf.Max(2, Mathf.RoundToInt(Vector3.Distance(pa, pb) / 0.3f));
                for (int i = 0; i < n; i++)
                {
                    float t0 = i / (float)n, t1 = (i + 1) / (float)n;
                    var q0 = Vector3.Lerp(pa, pb, t0) + Vector3.down * 0.35f * 4f * t0 * (1f - t0);
                    var q1 = Vector3.Lerp(pa, pb, t1) + Vector3.down * 0.35f * 4f * t1 * (1f - t1);
                    fm.Beam(q0, q1, 0.004f, 0.06f, M(i % 2 == 0 ? "tapeYellow" : "paintBlack"), Vector3.up);
                }
            }
            // a festoon down: from a lamp top to the paving, bulbs smashed along it
            {
                var lampTop = new Vector3(126f, 0.12f + 4.6f, -1.9f);
                var end = new Vector3(138f, top, 7f);
                var path = new List<Vector3>();
                for (int i = 0; i <= 30; i++)
                {
                    float t = i / 30f;
                    var p = Vector3.Lerp(lampTop, end, t);
                    p.y = Mathf.Lerp(lampTop.y, top + 0.01f, Mathf.Clamp01(t * 2.2f));
                    path.Add(p);
                    if (i % 2 == 0)
                    {
                        if (t > 0.5f && Chance(0.5f)) fm.Box(p + new Vector3(R(-0.2f, 0.2f), 0.004f, R(-0.2f, 0.2f)), new Vector3(0.05f, 0.006f, 0.04f), M("glass"));
                        else glow.Bulb(p + Vector3.down * 0.05f, 0.05f, M(t < 0.4f ? "bulbWarm" : "bulbDead"));
                    }
                }
                fm.Tube(path, 0.009f, M("dark"), 4);
            }
            // drag marks and smears from the prom to the arcade doors, and into the gate
            void Drag(Vector3 a, Vector3 b)
            {
                float len = Vector3.Distance(a, b);
                var dir = (b - a) / len;
                var side = Vector3.Cross(Vector3.up, dir);
                for (float s = 0f; s < len; s += 0.9f)
                    foreach (float o in new[] { -0.18f, 0.18f })
                    {
                        var p = a + dir * s + side * (o + R(-0.04f, 0.04f));
                        fm.Face(p + Vector3.up * 0.003f, Vector3.up, dir, R(0.35f, 0.5f), R(0.05f, 0.09f), M(s / len < 0.3f ? "blood" : "bloodDry"));
                    }
            }
            Drag(new Vector3(-160f, top, 6f), new Vector3(-190f, top, 17.6f));
            Drag(new Vector3(-150f, top, 3f), new Vector3(-204f, top, 17.6f));
            Drag(new Vector3(160f, top, 5f), new Vector3(188f, top, 17.6f));
            Drag(new Vector3(140f, top, 9f), new Vector3(201f, top, 17.6f));
            Drag(new Vector3(20f, top, 2f), new Vector3(3f, top, 15.5f));
            for (int k = 0; k < 24; k++)
            {
                var p = new Vector3(k < 14 ? R(0f, 160f) : R(PromW, PromE), top + 0.002f, R(0.5f, 15f));
                float s = R(0.5f, 1.8f);
                fm.Face(p, Vector3.up, Quaternion.Euler(0f, R(0f, 360f), 0f) * Vector3.right, s, s * R(0.2f, 0.5f), M(Chance(0.35f) ? "blood" : "bloodDry"));
            }
            for (int k = 0; k < 18; k++)
            {
                var p = new Vector3(R(-10f, 160f), top + 0.001f, R(1f, 15f));
                float s = R(1.5f, 4f);
                fm.Face(p, Vector3.up, Quaternion.Euler(0f, R(0f, 360f), 0f) * Vector3.right, s, s * R(0.4f, 0.7f), M("puddle"));
            }
            // gulls: on the railing, on lamp tops, and on the paving at the chips
            int gulls = 0;
            void Gull(Vector3 p, float yaw, bool pecking)
            {
                fm.Push(p, Quaternion.Euler(0f, yaw, 0f));
                // canvasWhite, not paintWhite: the paint carries the rusty texture and the gulls read brown, like ducks
                fm.Sphere(new Vector3(0f, 0.13f, 0f), new Vector3(0.1f, 0.1f, 0.2f), M("canvasWhite"), 8, 5);
                fm.Box(new Vector3(0.085f, 0.15f, -0.04f), new Vector3(0.03f, 0.08f, 0.3f), Quaternion.Euler(-8f, 0f, 0f), M("paintBlack"));
                fm.Box(new Vector3(-0.085f, 0.15f, -0.04f), new Vector3(0.03f, 0.08f, 0.3f), Quaternion.Euler(-8f, 0f, 0f), M("paintBlack"));
                var head = pecking ? new Vector3(0f, 0.1f, 0.22f) : new Vector3(0f, 0.25f, 0.15f);
                fm.Sphere(head, Vector3.one * 0.06f, M("canvasWhite"), 6, 4);
                fm.Box(head + new Vector3(0f, -0.01f, 0.08f), new Vector3(0.02f, 0.02f, 0.07f), M("plyYellow"));
                fm.Cyl(new Vector3(0.03f, 0f, 0f), new Vector3(0.03f, 0.06f, 0f), 0.008f, M("paintOrange"), 4, false);
                fm.Cyl(new Vector3(-0.03f, 0f, 0f), new Vector3(-0.03f, 0.06f, 0f), 0.008f, M("paintOrange"), 4, false);
                fm.Pop();
                gulls++;
            }
            for (int k = 0; k < 16; k++) Gull(new Vector3(R(PromW + 10f, PromE - 10f), 0.12f + 1.09f, -2.55f), R(-40f, 40f) + (Chance(0.5f) ? 90f : -90f), false);
            for (int k = 0; k < 10; k++) Gull(new Vector3(R(-10f, 160f), top, R(2f, 14f)), R(0f, 360f), Chance(0.6f));
            for (float u = PromW + 6f + 24f * 4f; u < PromE; u += 24f * 5f) Gull(new Vector3(u, 0.12f + 4.72f, -1.9f), R(0f, 360f), false);
            fm.Emit(st, "TapeBloodGulls", true);
            glow.Emit(st, "FallenFestoon", false);
            Debug.Log($"[Funfair] prom story: {gulls} gulls");
        }
    }
}
