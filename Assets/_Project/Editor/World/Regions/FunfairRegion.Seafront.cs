using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace ZS.EditorTools.World
{
    // The seafront: beach, sea wall, groynes, rock armour, promenade, pier, lifeguard station, roads, car park, caravans.
    public partial class FunfairRegion
    {
        const float PromW = -400f, PromE = 440f;          // promenade ends (frame x)
        const float PromTop = 0.08f;                       // paving top
        const float DeckTop = 0.1f;                        // pier deck top
        static readonly float[] StairsU = { -330f, -160f, 90f, 230f, 370f };
        const float SlipU = -232f, PierHalf = 5f;

        // ================================================================ shared pieces
        /// <summary>Railing from a to b (bases): posts, top rail with finials, two lower rails.</summary>
        void Railing(FunMesh m, Vector3 a, Vector3 b, float h, Material mat, float gap = 2.4f, bool finials = true)
        {
            float len = Vector3.Distance(a, b);
            if (len < 0.3f) return;
            int n = Mathf.Max(1, Mathf.RoundToInt(len / gap));
            for (int i = 0; i <= n; i++)
            {
                var p = Vector3.Lerp(a, b, i / (float)n);
                m.Box(p + Vector3.up * h * 0.5f, new Vector3(0.07f, h, 0.07f), mat);
                if (finials) m.Sphere(p + Vector3.up * (h + 0.05f), Vector3.one * 0.055f, mat, 6, 4);
            }
            m.Cyl(a + Vector3.up * h, b + Vector3.up * h, 0.035f, mat, 6, false);
            m.Cyl(a + Vector3.up * h * 0.55f, b + Vector3.up * h * 0.55f, 0.02f, mat, 5, false);
            m.Cyl(a + Vector3.up * 0.14f, b + Vector3.up * 0.14f, 0.02f, mat, 5, false);
        }

        // bulb chains are 2700 K (art bible): warm, with the odd amber and a few dead
        static readonly string[] FestoonColours = { "bulbWarm", "bulbWarm", "bulbAmber", "bulbWarm", "bulbWhite" };

        /// <summary>A string of coloured bulbs hanging between two points (the seafront illuminations).</summary>
        void Festoon(Vector3 a, Vector3 b, float sag, float spacing, float bulbR = 0.05f)
        {
            float len = Vector3.Distance(a, b);
            int n = Mathf.Max(2, Mathf.RoundToInt(len / spacing));
            var path = new List<Vector3>();
            for (int i = 0; i <= n; i++)
            {
                float t = i / (float)n;
                var p = Vector3.Lerp(a, b, t) + Vector3.down * sag * 4f * t * (1f - t);
                path.Add(p);
                if (i > 0 && i < n)
                {
                    string k = Chance(0.05f) ? "bulbDead" : FestoonColours[i % FestoonColours.Length];
                    glow.Bulb(p + Vector3.down * 0.06f, bulbR, M(k));
                }
            }
            fm.Tube(path, 0.008f, M("dark"), 4);
        }

        void BulbLine(FunMesh g, Vector3 a, Vector3 b, float spacing, string mat, float r = 0.05f, float deadChance = 0.04f)
        {
            float len = Vector3.Distance(a, b);
            int n = Mathf.Max(1, Mathf.RoundToInt(len / spacing));
            for (int i = 0; i <= n; i++) g.Bulb(Vector3.Lerp(a, b, i / (float)n), r, M(Chance(deadChance) ? "bulbDead" : mat));
        }

        /// <summary>Victorian seafront lamp with two lanterns (emissive globes; no real light).</summary>
        void Lamp(FunMesh m, FunMesh g, Vector3 p, float yaw, float h = 4.6f, bool lit = true)
        {
            var globe = M(lit ? "lampGlobe" : "lampDead");
            var iron = M("seaIron");
            var rot = Quaternion.Euler(0f, yaw, 0f);
            m.Cyl(p, p + Vector3.up * 0.7f, 0.17f, iron, 10, true, 0.12f);
            m.Cyl(p + Vector3.up * 0.7f, p + Vector3.up * h, 0.085f, iron, 8, false, 0.06f);
            m.Cyl(p + Vector3.up * (h - 0.3f), p + Vector3.up * (h - 0.15f), 0.11f, iron, 8);
            foreach (var s in new[] { -1f, 1f })
            {
                var arm = rot * new Vector3(s * 0.75f, 0f, 0f);
                var top = p + Vector3.up * (h - 0.05f);
                m.Cyl(top, top + arm, 0.035f, iron, 5, false);
                m.Cyl(top + arm * 0.5f, top + arm * 0.5f + Vector3.down * 0.35f, 0.025f, iron, 5, false);
                var lantern = top + arm + Vector3.down * 0.15f;
                m.Cyl(lantern + Vector3.up * 0.12f, lantern + Vector3.up * 0.3f, 0.16f, iron, 8, true, 0.02f);
                (lit ? g : m).Sphere(lantern - Vector3.up * 0.06f, new Vector3(0.15f, 0.2f, 0.15f), globe, 12, 8);
            }
            m.Sphere(p + Vector3.up * (h + 0.08f), Vector3.one * 0.09f, iron, 6, 4);
        }

        /// <summary>A wall from a to b (base points) with rectangular holes (x = centre along, y = width, z = top, w = sill), with colliders.</summary>
        void Wall(FunMesh m, Transform colParent, Vector3 a, Vector3 b, float h, float t, Material mat, params Vector4[] holes)
        {
            Vector3 d = b - a; d.y = 0f;
            float len = d.magnitude;
            if (len < 0.05f) return;
            Vector3 dir = d / len;
            var rot = Quaternion.LookRotation(dir, Vector3.up);
            var list = holes.OrderBy(x => x.x).ToList();
            void Piece(float s0, float s1, float y0, float y1)
            {
                if (s1 - s0 < 0.02f || y1 - y0 < 0.02f) return;
                Vector3 c = a + dir * ((s0 + s1) * 0.5f) + Vector3.up * ((y0 + y1) * 0.5f);
                var size = new Vector3(t, y1 - y0, s1 - s0);
                m.Box(c, size, rot, mat);
                if (colParent) Col(colParent, c, size, rot);
            }
            float cur = 0f;
            foreach (var o in list)
            {
                float s0 = Mathf.Clamp(o.x - o.y * 0.5f, 0f, len), s1 = Mathf.Clamp(o.x + o.y * 0.5f, 0f, len);
                // MAP010 (buildings stream): the building audit checks every doorway (not the ghost train's car doors,
                // which open onto its 0.9 m loading platform)
                if (o.w <= 0f && colParent && !(colParent.parent && colParent.parent.name.Contains("GhostTrain"))) ZS.BuildingAudit.MarkDoor(colParent, a + dir * o.x, Quaternion.LookRotation(Vector3.Cross(dir, Vector3.up), Vector3.up), o.y, o.z, t, colParent.parent ? colParent.parent.name : colParent.name);
                Piece(cur, s0, 0f, h);
                if (o.w > 0f) Piece(s0, s1, 0f, o.w);
                Piece(s0, s1, o.z, h);
                cur = s1;
            }
            Piece(cur, len, 0f, h);
        }

        // ================================================================ beach and sea wall
        void BuildShore()
        {
            var beach = Node(front, "Beach", Vector3.zero);
            // ---- the sand: one sheet following the ground, dry above a ragged strand line, wet below it
            float u0 = -480f, u1 = 580f, du = 4f;
            int nu = Mathf.CeilToInt((u1 - u0) / du), nv = 36;
            float VRow(int j) => -2.75f - Mathf.Pow(j / (float)nv, 1.25f) * 84f;
            var P = new Vector3[nu + 1, nv + 1];
            for (int i = 0; i <= nu; i++)
            for (int j = 0; j <= nv; j++)
            {
                float u = u0 + i * du, v = VRow(j);
                P[i, j] = new Vector3(u, GY(u, v) + 0.05f, v);
            }
            Vector3 Nrm(int i, int j)
            {
                var du3 = P[Mathf.Min(nu, i + 1), j] - P[Mathf.Max(0, i - 1), j];
                var dv3 = P[i, Mathf.Min(nv, j + 1)] - P[i, Mathf.Max(0, j - 1)];
                var n = Vector3.Cross(dv3, du3).normalized;
                return n.y < 0f ? -n : n;
            }
            bool InTile(float u, float v) { var t = TileLocal(u, v); return Mathf.Abs(t.x) < 511f && Mathf.Abs(t.y) < 511f; }
            var dry = M("sand"); var wet = M("wetsand");
            int chunk = 0;
            for (int i0 = 0; i0 < nu; i0 += 40)
            {
                for (int i = i0; i < Mathf.Min(nu, i0 + 40); i++)
                for (int j = 0; j < nv; j++)
                {
                    float u = u0 + (i + 0.5f) * du, v = (VRow(j) + VRow(j + 1)) * 0.5f;
                    if (!InTile(u0 + i * du, VRow(j)) || !InTile(u0 + (i + 1) * du, VRow(j + 1))) continue;
                    float strand = -34f + 5f * Mathf.Sin(u * 0.045f) + 6f * (Mathf.PerlinNoise(u * 0.03f, 3.3f) - 0.5f) + 3f * (Mathf.PerlinNoise(u * 0.4f, j * 0.7f) - 0.5f);
                    fm.GroundQuad(P[i, j], P[i + 1, j], P[i + 1, j + 1], P[i, j + 1], Nrm(i, j), Nrm(i + 1, j), Nrm(i + 1, j + 1), Nrm(i, j + 1), v < strand ? wet : dry);
                }
                fm.Emit(beach, "Sand_" + chunk++, false);
            }
            // a wrack line of weed and litter along the last high tide
            for (float u = PromW - 60f; u < PromE + 100f; u += R(1.5f, 4f))
            {
                float v = -31f + 4f * Mathf.Sin(u * 0.045f) + R(-1.5f, 1.5f);
                fm.Box(L(u, v, 0.03f), new Vector3(R(0.6f, 2.2f), 0.04f, R(0.15f, 0.5f)), Quaternion.Euler(0f, R(-25f, 25f), 0f), M("seaweed"));
            }
            fm.Emit(beach, "WrackLine", false);

            // ---- the sea wall: a vertical concrete wall 2.7 m deep, a bullnose coping, a weed line and a toe
            var wall = Node(front, "SeaWall", Vector3.zero);
            for (float u = PromW; u < PromE; u += 20f)
            {
                float uc = u + 10f;
                fm.Box(new Vector3(uc, -2.4f, -1.35f), new Vector3(20f, 4.8f, 2.7f), M("seawall"));
                fm.Box(new Vector3(uc, 0.0f, -1.42f), new Vector3(20f, 0.24f, 2.95f), M("concrete"));
                fm.Box(new Vector3(uc, -0.3f, -2.86f), new Vector3(20f, 0.32f, 0.24f), M("concrete"));
                fm.Box(new Vector3(uc, -2.25f, -2.73f), new Vector3(20f, 0.8f, 0.04f), M("seaweed"));
                fm.Box(new Vector3(uc, -2.95f, -3.4f), new Vector3(20f, 0.9f, 1.4f), Quaternion.Euler(-12f, 0f, 0f), M("seawall"));
                for (float j = u + 4f; j < u + 20f; j += 4f) fm.Box(new Vector3(j, -1.4f, -2.72f), new Vector3(0.05f, 2.4f, 0.03f), M("dark"));
                if (Mathf.Abs(uc % 60f) < 1f) fm.Cyl(new Vector3(uc + 3f, -2.0f, -2.6f), new Vector3(uc + 3f, -2.0f, -3.1f), 0.28f, M("rust"), 10);
            }
            for (float u = PromW; u < PromE; u += 100f) Col(wall, new Vector3(u + 50f, -2.3f, -1.35f), new Vector3(100f, 4.8f, 2.7f));
            fm.Emit(wall, "SeaWall");

            // ---- steps down to the beach (along the wall face) and the lifeguards' slipway
            foreach (float su in StairsU)
            {
                const int steps = 15;
                for (int k = 0; k < steps; k++)
                {
                    float top = -(k + 1) * (2.6f / steps);
                    var c = new Vector3(su + k * 0.3f + 0.15f, (top - 3.2f) * 0.5f + 0.0f, -3.55f);
                    fm.Box(c, new Vector3(0.3f, top + 3.2f, 1.6f), M("concrete"));
                }
                Col(wall, new Vector3(su + 2.25f, -1.6f, -3.55f), new Vector3(4.5f, 0.2f, 1.6f), Quaternion.Euler(0f, 0f, -30f));
                Railing(fm, new Vector3(su, 0f, -4.33f), new Vector3(su + 4.5f, -2.6f, -4.33f), 1f, M("seaIron"), 1.5f, false);
            }
            {
                // slipway: 4 m wide ramp straight out from the wall, 1 in 5
                float len = 14f, drop = 2.7f;
                var rot = Quaternion.Euler(-Mathf.Atan2(drop, len) * Mathf.Rad2Deg, 0f, 0f);
                var c = new Vector3(SlipU, -drop * 0.5f - 0.2f, -2.7f - len * 0.5f);
                fm.Box(c, new Vector3(4f, 0.45f, Mathf.Sqrt(len * len + drop * drop)), Quaternion.Euler(Mathf.Atan2(drop, len) * Mathf.Rad2Deg, 0f, 0f), M("concrete"));
                Col(wall, c, new Vector3(4f, 0.45f, Mathf.Sqrt(len * len + drop * drop)), Quaternion.Euler(Mathf.Atan2(drop, len) * Mathf.Rad2Deg, 0f, 0f));
                foreach (float s in new[] { -2.1f, 2.1f })
                    fm.Box(c + new Vector3(s, 0.35f, 0f), new Vector3(0.25f, 0.5f, Mathf.Sqrt(len * len + drop * drop)), Quaternion.Euler(Mathf.Atan2(drop, len) * Mathf.Rad2Deg, 0f, 0f), M("seawall"));
                _ = rot;
            }
            fm.Emit(wall, "Stairs");

            // ---- groynes: timber walls out across the sand every 70 m
            var groynes = Node(front, "Groynes", Vector3.zero);
            for (float gu = PromW + 35f; gu < PromE + 60f; gu += 70f)
            {
                if (Mathf.Abs(gu) < 25f) continue;
                for (float v = -3.6f; v > -72f; v -= 2.5f)
                {
                    float vc = v - 1.25f, g = GY(gu, vc);
                    float hAbove = Mathf.Lerp(1.3f, 0.35f, (-vc - 3f) / 70f);
                    fm.Box(new Vector3(gu, g + (hAbove - 1f) * 0.5f, vc), new Vector3(0.16f, hAbove + 1f, 2.5f), M("groyne"));
                    fm.Box(new Vector3(gu, g + hAbove + 0.05f, v), new Vector3(0.34f, 0.25f + R(0f, 0.25f), 0.3f), M("groyne"));
                    fm.Box(new Vector3(gu, g + 0.12f, vc), new Vector3(0.2f, 0.25f, 2.4f), M("seaweed"));
                }
                Col(groynes, new Vector3(gu, GY(gu, -20f) + 0.2f, -20f), new Vector3(0.3f, 2.4f, 33f), Quaternion.Euler(Mathf.Atan2(GY(gu, -4f) - GY(gu, -36f), 32f) * Mathf.Rad2Deg, 0f, 0f));
                Col(groynes, new Vector3(gu, GY(gu, -54f) + 0.1f, -54f), new Vector3(0.3f, 2f, 36f), Quaternion.Euler(Mathf.Atan2(GY(gu, -36f) - GY(gu, -72f), 36f) * Mathf.Rad2Deg, 0f, 0f));
            }
            fm.Emit(groynes, "Groynes");

            // ---- rock armour where the wall ends and either side of the pier landing
            var rocks = Node(front, "RockArmour", Vector3.zero);
            int seed = 11;
            void Pile(float ua, float ub, float va, float vb, int count, float size)
            {
                for (int k = 0; k < count; k++)
                {
                    float u = R(ua, ub), v = R(va, vb);
                    float s = size * R(0.6f, 1.25f);
                    fm.Rock(L(u, v, s * 0.25f), new Vector3(s, s * R(0.55f, 0.8f), s * R(0.8f, 1.1f)), seed++, M("rock"));
                }
                Col(rocks, L((ua + ub) * 0.5f, (va + vb) * 0.5f, size * 0.3f), new Vector3(ub - ua, size * 1.1f, vb - va));
            }
            Pile(PromW - 70f, PromW + 2f, -12f, -1f, 60, 1.6f);
            Pile(PromE - 2f, PromE + 80f, -12f, -1f, 60, 1.6f);
            Pile(-26f, -PierHalf - 1f, -10f, -3f, 22, 1.3f);
            Pile(PierHalf + 1f, 26f, -10f, -3f, 22, 1.3f);
            fm.Emit(rocks, "Rocks");

            BuildBeachLife();
        }

        /// <summary>The beach on the evening: lifeguard tower, windbreaks, deckchairs, towels, things dropped in a hurry.</summary>
        void BuildBeachLife()
        {
            var life = Node(front, "BeachLife", Vector3.zero);
            // ---- lifeguard tower on the sand
            {
                var t = Node(life, "LifeguardTower", L(-200f, -24f), 8f);
                var wood = M("timber");
                foreach (var (x, z) in new[] { (-1.1f, -1.1f), (1.1f, -1.1f), (-1.1f, 1.1f), (1.1f, 1.1f) })
                    fm.Box(new Vector3(x, 1.4f, z), new Vector3(0.18f, 3.6f, 0.18f), wood);
                fm.Beam(new Vector3(-1.1f, 0.2f, -1.1f), new Vector3(1.1f, 2.6f, -1.1f), 0.08f, 0.14f, wood);
                fm.Beam(new Vector3(1.1f, 0.2f, 1.1f), new Vector3(-1.1f, 2.6f, 1.1f), 0.08f, 0.14f, wood);
                fm.Box(new Vector3(0f, 3.1f, 0f), new Vector3(3f, 0.16f, 3f), M("planks"));
                fm.Box(new Vector3(0f, 4.2f, 0.3f), new Vector3(2.2f, 2.0f, 2f), M("plasterYellow"));
                fm.Box(new Vector3(0f, 4.55f, -0.71f), new Vector3(1.8f, 0.8f, 0.04f), M("glass"));
                fm.Box(new Vector3(0f, 5.3f, 0.3f), new Vector3(2.7f, 0.16f, 2.6f), M("paintRed"));
                Railing(fm, new Vector3(-1.45f, 3.18f, -1.45f), new Vector3(1.45f, 3.18f, -1.45f), 0.9f, M("paintWhite"), 1f, false);
                for (int k = 0; k < 9; k++) fm.Box(new Vector3(1.7f, 0.25f + k * 0.34f, -0.6f + k * 0.08f), new Vector3(0.6f, 0.05f, 0.12f), wood);
                fm.Cyl(new Vector3(-1.2f, 5.3f, 1.2f), new Vector3(-1.2f, 8.4f, 1.2f), 0.035f, M("paintWhite"), 6);
                fm.Box(new Vector3(-1.2f, 8.0f, 1.65f), new Vector3(0.03f, 0.45f, 0.9f), M("canvasRed"));
                fm.Box(new Vector3(-1.2f, 7.55f, 1.65f), new Vector3(0.03f, 0.45f, 0.9f), M("canvasYellow"));
                fm.Emit(t, "Tower");
                Col(t, new Vector3(0f, 3.1f, 0f), new Vector3(3f, 0.2f, 3f));
                Col(t, new Vector3(0f, 4.2f, 0.3f), new Vector3(2.2f, 2f, 2f));
                foreach (var (x, z) in new[] { (-1.1f, -1.1f), (1.1f, -1.1f), (-1.1f, 1.1f), (1.1f, 1.1f) }) Col(t, new Vector3(x, 1.5f, z), new Vector3(0.2f, 3f, 0.2f));
                Loot(t, new Vector3(0.4f, 3.25f, -0.6f), "lt_clinic", 0.75f);
            }
            // ---- windbreaks, deckchairs, towels, buckets: the camp the crowd ran from
            string[] stripes = { "canvasRed", "canvasBlue", "canvasGreen", "canvasYellow", "canvasPurple" };
            for (int k = 0; k < 46; k++)
            {
                float u = R(PromW + 20f, PromE - 20f), v = R(-30f, -7f);
                if (Mathf.Abs(u) < 14f || Mathf.Abs(u - SlipU) < 6f) continue;
                var n = Node(life, "BeachCamp", L(u, v), R(0f, 360f));
                int kind = Ri(0, 4);
                if (kind == 0)
                {
                    // windbreak: striped canvas on five poles, in a shallow arc
                    for (int p = 0; p < 5; p++)
                    {
                        float a = (p - 2) * 0.32f;
                        var pp = new Vector3(Mathf.Sin(a) * 2.6f, 0f, Mathf.Cos(a) * 2.6f - 2.6f);
                        fm.Cyl(pp + Vector3.down * 0.3f, pp + Vector3.up * 1.15f, 0.02f, M("timber"), 5);
                        if (p < 4)
                        {
                            float a2 = (p - 1) * 0.32f;
                            var q = new Vector3(Mathf.Sin(a2) * 2.6f, 0f, Mathf.Cos(a2) * 2.6f - 2.6f);
                            fm.Quad4(pp + Vector3.up * 0.1f, q + Vector3.up * 0.1f, q + Vector3.up * 1.1f, pp + Vector3.up * 1.1f, Vector3.back, M(stripes[(p + k) % stripes.Length]));
                            fm.Quad4(pp + Vector3.up * 0.1f, pp + Vector3.up * 1.1f, q + Vector3.up * 1.1f, q + Vector3.up * 0.1f, Vector3.forward, M(stripes[(p + k) % stripes.Length]));
                        }
                    }
                }
                else if (kind == 1)
                {
                    // deckchairs, one knocked flat
                    for (int c = 0; c < 2; c++)
                    {
                        var o = new Vector3(c * 0.8f, 0f, 0f);
                        if (c == 1 && Chance(0.5f))
                        {
                            fm.Box(o + new Vector3(0f, 0.06f, 0f), new Vector3(0.55f, 0.04f, 1.3f), M(stripes[(k + c) % stripes.Length]));
                            continue;
                        }
                        fm.Beam(o + new Vector3(-0.28f, 0f, -0.5f), o + new Vector3(-0.28f, 0.95f, 0.35f), 0.03f, 0.04f, M("timber"));
                        fm.Beam(o + new Vector3(0.28f, 0f, -0.5f), o + new Vector3(0.28f, 0.95f, 0.35f), 0.03f, 0.04f, M("timber"));
                        fm.Beam(o + new Vector3(-0.28f, 0f, 0.3f), o + new Vector3(-0.28f, 0.45f, -0.45f), 0.03f, 0.04f, M("timber"));
                        fm.Beam(o + new Vector3(0.28f, 0f, 0.3f), o + new Vector3(0.28f, 0.45f, -0.45f), 0.03f, 0.04f, M("timber"));
                        fm.Quad4(o + new Vector3(-0.26f, 0.3f, -0.3f), o + new Vector3(0.26f, 0.3f, -0.3f), o + new Vector3(0.26f, 0.9f, 0.3f), o + new Vector3(-0.26f, 0.9f, 0.3f), new Vector3(0f, 1f, -1f), M(stripes[(k + c) % stripes.Length]));
                        fm.Quad4(o + new Vector3(-0.26f, 0.3f, -0.3f), o + new Vector3(-0.26f, 0.9f, 0.3f), o + new Vector3(0.26f, 0.9f, 0.3f), o + new Vector3(0.26f, 0.3f, -0.3f), new Vector3(0f, -1f, 1f), M(stripes[(k + c) % stripes.Length]));
                    }
                }
                else if (kind == 2)
                {
                    // towels, a bucket and spade, a cool box
                    fm.Box(new Vector3(0f, 0.015f, 0f), new Vector3(0.9f, 0.02f, 1.7f), M(stripes[k % stripes.Length]));
                    fm.Box(new Vector3(1.1f, 0.015f, 0.2f), new Vector3(0.8f, 0.02f, 1.6f), Quaternion.Euler(0f, 12f, 0f), M(stripes[(k + 2) % stripes.Length]));
                    fm.Cyl(new Vector3(-0.8f, 0f, 0.6f), new Vector3(-0.8f, 0.2f, 0.6f), 0.1f, M("paintRed"), 8, true, 0.12f);
                    fm.Box(new Vector3(-0.7f, 0.18f, -0.7f), new Vector3(0.55f, 0.36f, 0.35f), M("paintBlue"));
                }
                else
                {
                    // a sandcastle and a lost pushchair
                    fm.Cyl(new Vector3(0f, 0f, 0f), new Vector3(0f, 0.25f, 0f), 0.22f, M("wetsand"), 8, true, 0.16f);
                    fm.Cyl(new Vector3(0.35f, 0f, 0.1f), new Vector3(0.35f, 0.2f, 0.1f), 0.14f, M("wetsand"), 8, true, 0.1f);
                    Pushchair(fm, new Vector3(1.4f, 0f, 0.6f), R(0f, 360f), Chance(0.4f));
                }
                fm.Emit(n, "Camp", true);
            }
        }

        /// <summary>A pushchair (lying on its side when tipped).</summary>
        void Pushchair(FunMesh m, Vector3 p, float yaw, bool tipped)
        {
            m.Push(p + (tipped ? Vector3.up * 0.3f : Vector3.zero), Quaternion.Euler(0f, yaw, tipped ? 90f : 0f));
            var frame = M("chrome");
            m.Beam(new Vector3(-0.25f, 0.1f, -0.4f), new Vector3(-0.25f, 1.0f, -0.55f), 0.025f, 0.025f, frame);
            m.Beam(new Vector3(0.25f, 0.1f, -0.4f), new Vector3(0.25f, 1.0f, -0.55f), 0.025f, 0.025f, frame);
            m.Beam(new Vector3(-0.25f, 0.1f, 0.35f), new Vector3(-0.25f, 0.55f, -0.2f), 0.025f, 0.025f, frame);
            m.Beam(new Vector3(0.25f, 0.1f, 0.35f), new Vector3(0.25f, 0.55f, -0.2f), 0.025f, 0.025f, frame);
            m.Box(new Vector3(0f, 0.55f, -0.15f), new Vector3(0.48f, 0.08f, 0.6f), M("canvasBlue"));
            m.Box(new Vector3(0f, 0.8f, -0.45f), new Vector3(0.48f, 0.5f, 0.08f), M("canvasBlue"));
            m.Lathe(new Vector3(0f, 0.95f, -0.4f), new[] { new Vector2(0.3f, 0f), new Vector2(0.24f, 0.18f) }, M("canvasBlue"), 8, 0f, 180f);
            foreach (var (x, z) in new[] { (-0.27f, -0.4f), (0.27f, -0.4f), (-0.27f, 0.35f), (0.27f, 0.35f) })
                m.Cyl(new Vector3(x - 0.02f, 0.09f, z), new Vector3(x + 0.02f, 0.09f, z), 0.09f, M("rubber"), 8);
            m.Pop();
        }

        // ================================================================ promenade
        void BuildPromenade()
        {
            var prom = Node(front, "Promenade", Vector3.zero);
            // paving and the granite kerb on the land side
            for (float u = PromW; u < PromE; u += 40f)
            {
                fm.Box(new Vector3(u + 20f, PromTop - 0.2f, 8f), new Vector3(40f, 0.4f, 16f), M("paving"));
                fm.Box(new Vector3(u + 20f, 0.02f, 16.1f), new Vector3(40f, 0.26f, 0.3f), M("granite"));
                Col(prom, new Vector3(u + 20f, PromTop - 0.2f, 8f), new Vector3(40f, 0.4f, 16f));
            }
            fm.Emit(prom, "Paving");

            // railings along the wall edge, with gaps for the stairs, the slipway and the pier
            var gaps = new List<(float a, float b)> { (-PierHalf - 0.2f, PierHalf + 0.2f), (SlipU - 2.3f, SlipU + 2.3f) };
            foreach (float su in StairsU) gaps.Add((su - 0.2f, su + 1.2f));
            gaps.Sort((x, y) => x.a.CompareTo(y.a));
            float cur = PromW;
            var rails = Node(front, "PromRailings", Vector3.zero);
            void RailRun(float a, float b)
            {
                if (b - a < 1f) return;
                Railing(fm, new Vector3(a, 0.12f, -2.55f), new Vector3(b, 0.12f, -2.55f), 1.05f, M("seaIron"), 2.4f);
                Col(rails, new Vector3((a + b) * 0.5f, 0.7f, -2.55f), new Vector3(b - a, 1.2f, 0.12f));
            }
            foreach (var g in gaps) { RailRun(cur, g.a); cur = g.b; }
            RailRun(cur, PromE);
            fm.Emit(rails, "Railings");

            // lamps every 24 m on the coping, coloured festoons between their lanterns
            var lamps = Node(front, "PromLamps", Vector3.zero);
            Vector3? prev = null;
            for (float u = PromW + 6f; u < PromE; u += 24f)
            {
                if (Mathf.Abs(u) < 8f) { prev = null; continue; }
                var p = new Vector3(u, 0.12f, -1.9f);
                Lamp(fm, glow, p, 0f, 4.6f, Chance(0.5f));   // the prom's 2000 K sodium: half of them dead
                Col(lamps, p + Vector3.up * 2.3f, new Vector3(0.25f, 4.6f, 0.25f));
                var top = p + Vector3.up * 4.62f;
                if (prev.HasValue) Festoon(prev.Value + Vector3.right * 0.1f, top - Vector3.right * 0.1f, 0.9f, 0.55f);
                prev = top;
            }
            fm.Emit(lamps, "Lamps");
            glow.Emit(lamps, "LampGlow", false);

            // shelters, benches, lifebuoys
            foreach (float su in new[] { -330f, -120f, 130f, 330f }) Shelter(prom, su, 8.5f);
            for (float u = PromW + 15f; u < PromE; u += 30f)
            {
                if (Mathf.Abs(u) < 10f || Mathf.Abs(u - SlipU) < 5f) continue;
                bool near = false;
                foreach (float su in new[] { -330f, -120f, 130f, 330f }) if (Mathf.Abs(u - su) < 7f) near = true;
                if (near) continue;
                FunMat.Model("painted_wooden_bench", prom, new Vector3(u, PromTop, -0.9f), 0f);
            }
            for (float u = PromW + 45f; u < PromE; u += 60f)
            {
                if (Mathf.Abs(u) < 10f) continue;
                var n = Node(prom, "LifebuoyStand", new Vector3(u, PromTop, -2.2f));
                fm.Box(new Vector3(0f, 0.75f, 0f), new Vector3(0.1f, 1.5f, 0.1f), M("paintRed"));
                fm.Box(new Vector3(0f, 1.05f, 0.08f), new Vector3(0.95f, 0.95f, 0.06f), M("paintRed"));
                fm.Emit(n, "Stand");
                FunMat.Model("lifebuoy", n, new Vector3(0f, 1.05f, 0.18f), 0f, 1f, false);
                Col(n, new Vector3(0f, 0.8f, 0f), new Vector3(1f, 1.6f, 0.3f));
            }
            for (float u = PromW + 25f; u < PromE; u += 40f)
            {
                Props.LitterBin(ctx.build, prom, new Vector3(u, PromTop, 14.6f), Chance(0.3f));
                var bin = prom.GetChild(prom.childCount - 1);
                MeshCombiner.CombineExcluding(bin, null);
                if (Chance(0.5f)) FunMat.Model("trashbag", prom, new Vector3(u + R(0.6f, 1.1f), PromTop, 14.4f + R(-0.3f, 0.3f)), R(0f, 360f), 1f, false, 0.02f);
            }
        }

        /// <summary>Victorian shelter: iron columns, glazed screen down the middle, benches both sides, hipped roof with fairy lights.</summary>
        void Shelter(Transform parent, float u, float v)
        {
            var s = Node(parent, "Shelter", new Vector3(u, PromTop, v));
            var iron = M("seaIron");
            fm.Box(new Vector3(0f, 0.08f, 0f), new Vector3(9.4f, 0.16f, 4.2f), M("granite"));
            for (int i = 0; i < 4; i++)
            foreach (float z in new[] { -1.8f, 1.8f })
            {
                float x = -4.2f + i * 2.8f;
                fm.Cyl(new Vector3(x, 0.16f, z), new Vector3(x, 2.75f, z), 0.07f, iron, 8);
                fm.Beam(new Vector3(x, 2.35f, z), new Vector3(x + (i < 3 ? 0.6f : -0.6f), 2.75f, z), 0.04f, 0.06f, iron);
                Col(s, new Vector3(x, 1.4f, z), new Vector3(0.15f, 2.6f, 0.15f));
            }
            // the glazed screen
            fm.Box(new Vector3(0f, 0.55f, 0f), new Vector3(8.6f, 0.8f, 0.12f), M("timber"));
            for (int i = 0; i < 6; i++)
            {
                float x = -3.6f + i * 1.44f;
                fm.Box(new Vector3(x, 1.65f, 0f), new Vector3(1.32f, 1.4f, 0.03f), M("glass"));
                fm.Box(new Vector3(x - 0.72f, 1.65f, 0f), new Vector3(0.06f, 1.4f, 0.08f), iron);
            }
            Col(s, new Vector3(0f, 1.3f, 0f), new Vector3(8.6f, 2.4f, 0.15f));
            // benches on both sides
            foreach (float z in new[] { -0.55f, 0.55f })
            {
                fm.Box(new Vector3(0f, 0.45f, z), new Vector3(8.2f, 0.06f, 0.45f), M("timber"));
                fm.Box(new Vector3(0f, 0.8f, z * 0.3f), new Vector3(8.2f, 0.4f, 0.05f), M("timber"));
                for (int i = 0; i < 5; i++) fm.Box(new Vector3(-4f + i * 2f, 0.22f, z), new Vector3(0.06f, 0.44f, 0.4f), iron);
            }
            // hipped roof
            float eave = 2.8f, ridge = 4.0f;
            var roof = M("corrugatedPaint");
            fm.Quad4(new Vector3(-4.9f, eave, -2.3f), new Vector3(4.9f, eave, -2.3f), new Vector3(3.6f, ridge, 0f), new Vector3(-3.6f, ridge, 0f), new Vector3(0f, 1f, -1f), roof);
            fm.Quad4(new Vector3(-4.9f, eave, 2.3f), new Vector3(-3.6f, ridge, 0f), new Vector3(3.6f, ridge, 0f), new Vector3(4.9f, eave, 2.3f), new Vector3(0f, 1f, 1f), roof);
            fm.Quad4(new Vector3(-4.9f, eave, -2.3f), new Vector3(-3.6f, ridge, 0f), new Vector3(-3.6f, ridge, 0f), new Vector3(-4.9f, eave, 2.3f), new Vector3(-1f, 1f, 0f), roof);
            fm.Quad4(new Vector3(4.9f, eave, 2.3f), new Vector3(3.6f, ridge, 0f), new Vector3(3.6f, ridge, 0f), new Vector3(4.9f, eave, -2.3f), new Vector3(1f, 1f, 0f), roof);
            fm.Quad4(new Vector3(-4.9f, eave - 0.02f, -2.3f), new Vector3(-4.9f, eave - 0.02f, 2.3f), new Vector3(4.9f, eave - 0.02f, 2.3f), new Vector3(4.9f, eave - 0.02f, -2.3f), Vector3.down, M("plyCream"));
            // fascia with a fringe of valance teeth
            foreach (float z in new[] { -2.3f, 2.3f })
            {
                fm.Box(new Vector3(0f, eave - 0.12f, z), new Vector3(9.8f, 0.24f, 0.05f), M("plyCream"));
                for (float x = -4.8f; x < 4.85f; x += 0.3f) fm.Box(new Vector3(x, eave - 0.32f, z), new Vector3(0.12f, 0.16f, 0.03f), M("plyCream"));
                BulbLine(glow, new Vector3(-4.8f, eave - 0.1f, z * 1.03f), new Vector3(4.8f, eave - 0.1f, z * 1.03f), 0.35f, "bulbWarm", 0.035f);
            }
            fm.Cyl(new Vector3(0f, ridge, 0f), new Vector3(0f, ridge + 0.8f, 0f), 0.05f, iron, 6, true, 0.01f);
            fm.Emit(s, "Shelter");
            glow.Emit(s, "ShelterLights", false);
            Col(s, new Vector3(0f, 0.08f, 0f), new Vector3(9.4f, 0.16f, 4.2f));
        }

        // ================================================================ pier
        void BuildPier()
        {
            var pier = Node(front, "HeulwenPier", Vector3.zero);
            const float end = -266f, headEnd = -302f, headHalf = 17f;
            var iron = M("seaIron");
            // deck in 12 m sections, stringers and cross girders beneath
            for (float v = 0f; v > end; v -= 12f)
            {
                float vc = v - 6f;
                fm.Box(new Vector3(0f, DeckTop - 0.15f, vc), new Vector3(PierHalf * 2f, 0.3f, 12f), M("deck"));
                foreach (float x in new[] { -4.6f, -1.6f, 1.6f, 4.6f }) fm.Box(new Vector3(x, -0.6f, vc), new Vector3(0.3f, 0.6f, 12f), iron);
                Col(pier, new Vector3(0f, DeckTop - 0.15f, vc), new Vector3(PierHalf * 2f, 0.3f, 12f));
            }
            // the bays with kiosks (wider deck) and the pier head
            float[] bays = { -66f, -146f };
            foreach (float bv in bays)
            foreach (float sx in new[] { -1f, 1f })
            {
                fm.Box(new Vector3(sx * (PierHalf + 2.5f), DeckTop - 0.15f, bv), new Vector3(5f, 0.3f, 14f), M("deck"));
                Col(pier, new Vector3(sx * (PierHalf + 2.5f), DeckTop - 0.15f, bv), new Vector3(5f, 0.3f, 14f));
            }
            fm.Box(new Vector3(0f, DeckTop - 0.15f, (end + headEnd) * 0.5f), new Vector3(headHalf * 2f, 0.3f, end - headEnd), M("deck"));
            Col(pier, new Vector3(0f, DeckTop - 0.15f, (end + headEnd) * 0.5f), new Vector3(headHalf * 2f, 0.3f, end - headEnd));
            // piles: cast-iron columns in bents every 6 m, braced
            void Bent(float v, float half)
            {
                for (float x = -half + 0.4f; x <= half - 0.39f; x += Mathf.Max(3f, (half * 2f - 0.8f) / Mathf.Max(1, Mathf.Round((half * 2f - 0.8f) / 4f))))
                {
                    float g = GY(x, v) - 1.5f;
                    fm.Cyl(new Vector3(x, -0.9f, v), new Vector3(x, g, v), 0.2f, iron, 8, false);
                    fm.Cyl(new Vector3(x, -0.95f, v), new Vector3(x, -0.7f, v), 0.3f, iron, 8);
                    float sea = WorldLayout.SeaLevel - front.position.y;
                    if (g < sea) fm.Cyl(new Vector3(x, g, v), new Vector3(x, sea + 0.25f, v), 0.23f, M("seaweed"), 8, false);
                }
                fm.Box(new Vector3(0f, -1.0f, v), new Vector3(half * 2f, 0.35f, 0.3f), iron);
                float gl = Mathf.Max(GY(-half + 0.4f, v), GY(half - 0.4f, v));
                fm.Cyl(new Vector3(-half + 0.4f, -1.2f, v), new Vector3(half - 0.4f, Mathf.Max(gl + 0.5f, -4.5f), v), 0.05f, iron, 5);
                fm.Cyl(new Vector3(half - 0.4f, -1.2f, v), new Vector3(-half + 0.4f, Mathf.Max(gl + 0.5f, -4.5f), v), 0.05f, iron, 5);
            }
            for (float v = -6f; v > end; v -= 6f)
            {
                bool bay = false;
                foreach (float bv in bays) if (Mathf.Abs(v - bv) < 7.5f) bay = true;
                Bent(v, bay ? PierHalf + 5f : PierHalf);
            }
            for (float v = end; v >= headEnd; v -= 6f) Bent(v, headHalf);
            fm.Emit(pier, "PierStructure");

            // railings round the deck edges (with the bays and head stepped out)
            var rails = Node(pier, "PierRailings", Vector3.zero);
            void RailRun(Vector3 a, Vector3 b)
            {
                Railing(fm, a, b, 1.05f, iron, 2.2f);
                var c = (a + b) * 0.5f; var d = b - a;
                Col(rails, c + Vector3.up * 0.6f, new Vector3(Mathf.Abs(d.x) + 0.12f, 1.2f, Mathf.Abs(d.z) + 0.12f));
            }
            foreach (float sx in new[] { -1f, 1f })
            {
                float x = sx * (PierHalf - 0.05f), xb = sx * (PierHalf + 4.95f);
                RailRun(new Vector3(x, DeckTop, -1f), new Vector3(x, DeckTop, bays[0] + 7f));
                RailRun(new Vector3(x, DeckTop, bays[0] + 7f), new Vector3(xb, DeckTop, bays[0] + 7f));
                RailRun(new Vector3(xb, DeckTop, bays[0] + 7f), new Vector3(xb, DeckTop, bays[0] - 7f));
                RailRun(new Vector3(xb, DeckTop, bays[0] - 7f), new Vector3(x, DeckTop, bays[0] - 7f));
                RailRun(new Vector3(x, DeckTop, bays[0] - 7f), new Vector3(x, DeckTop, bays[1] + 7f));
                RailRun(new Vector3(x, DeckTop, bays[1] + 7f), new Vector3(xb, DeckTop, bays[1] + 7f));
                RailRun(new Vector3(xb, DeckTop, bays[1] + 7f), new Vector3(xb, DeckTop, bays[1] - 7f));
                RailRun(new Vector3(xb, DeckTop, bays[1] - 7f), new Vector3(x, DeckTop, bays[1] - 7f));
                RailRun(new Vector3(x, DeckTop, bays[1] - 7f), new Vector3(x, DeckTop, end));
                RailRun(new Vector3(x, DeckTop, end), new Vector3(sx * (headHalf - 0.05f), DeckTop, end));
                RailRun(new Vector3(sx * (headHalf - 0.05f), DeckTop, end), new Vector3(sx * (headHalf - 0.05f), DeckTop, headEnd + 0.05f));
            }
            RailRun(new Vector3(-headHalf + 0.05f, DeckTop, headEnd + 0.05f), new Vector3(headHalf - 0.05f, DeckTop, headEnd + 0.05f));
            fm.Emit(rails, "Railings");

            // lamps both sides with festoons along each side
            var lamps = Node(pier, "PierLamps", Vector3.zero);
            foreach (float sx in new[] { -1f, 1f })
            {
                Vector3? prev = null;
                for (float v = -8f; v > end; v -= 18f)
                {
                    bool bay = false;
                    foreach (float bv in bays) if (Mathf.Abs(v - bv) < 8f) bay = true;
                    if (bay) { prev = null; continue; }
                    var p = new Vector3(sx * (PierHalf - 0.35f), DeckTop, v);
                    Lamp(fm, glow, p, 90f, 4.2f);
                    Col(lamps, p + Vector3.up * 2.1f, new Vector3(0.25f, 4.2f, 0.25f));
                    var top = p + Vector3.up * 4.22f;
                    if (prev.HasValue) Festoon(prev.Value, top, 0.8f, 0.55f);
                    prev = top;
                }
            }
            fm.Emit(lamps, "Lamps");
            glow.Emit(lamps, "LampGlow", false);

            // the entrance arch
            {
                var arch = Node(pier, "PierArch", new Vector3(0f, DeckTop, -2f));
                foreach (float sx in new[] { -1f, 1f })
                {
                    fm.Box(new Vector3(sx * 4.6f, 2.6f, 0f), new Vector3(0.6f, 5.2f, 0.6f), M("plaster"));
                    fm.Box(new Vector3(sx * 4.6f, 5.35f, 0f), new Vector3(0.8f, 0.3f, 0.8f), M("paintTeal"));
                    fm.Sphere(new Vector3(sx * 4.6f, 5.75f, 0f), Vector3.one * 0.32f, M("paintTeal"), 8, 5);
                    Col(arch, new Vector3(sx * 4.6f, 2.6f, 0f), new Vector3(0.6f, 5.2f, 0.6f));
                }
                fm.Box(new Vector3(0f, 4.8f, 0f), new Vector3(8.6f, 1.3f, 0.25f), M("plyBlue"));
                FunText.Bulbs(glow, "HEULWEN PIER", new Vector3(0f, 4.8f, 0.16f), Vector3.left, Vector3.up, 0.75f, M("bulbWarm"), M("bulbDead"), rng);
                FunText.Bulbs(glow, "HEULWEN PIER", new Vector3(0f, 4.8f, -0.16f), Vector3.right, Vector3.up, 0.75f, M("bulbWarm"), M("bulbDead"), rng);
                BulbLine(glow, new Vector3(-4.3f, 5.48f, 0.14f), new Vector3(4.3f, 5.48f, 0.14f), 0.3f, "bulbRed");
                BulbLine(glow, new Vector3(-4.3f, 4.12f, 0.14f), new Vector3(4.3f, 4.12f, 0.14f), 0.3f, "bulbRed");
                fm.Emit(arch, "Arch");
                glow.Emit(arch, "ArchBulbs", false);
            }

            // kiosks on the bays, a windbreak shelter half way, the pavilion at the end
            var kiosks = Node(pier, "PierKiosks", Vector3.zero);
            PierKiosk(kiosks, new Vector3(-(PierHalf + 2.4f), DeckTop, bays[0]), 90f, "ROCK", "paintPink");
            PierKiosk(kiosks, new Vector3(PierHalf + 2.4f, DeckTop, bays[0]), -90f, "TEAS", "paintTeal");
            PierKiosk(kiosks, new Vector3(-(PierHalf + 2.4f), DeckTop, bays[1]), 90f, "TACKLE", "paintBlue");
            PierKiosk(kiosks, new Vector3(PierHalf + 2.4f, DeckTop, bays[1]), -90f, "FORTUNES", "paintPurple");
            {
                var ws = Node(pier, "PierWindbreak", new Vector3(0f, DeckTop, -106f));
                fm.Box(new Vector3(0f, 1.3f, 0f), new Vector3(0.1f, 2.2f, 10f), M("glass"));
                fm.Box(new Vector3(0f, 2.45f, 0f), new Vector3(2.6f, 0.12f, 10.4f), M("paintTeal"));
                foreach (float z in new[] { -5f, 0f, 5f }) fm.Box(new Vector3(0f, 1.25f, z), new Vector3(0.14f, 2.5f, 0.14f), iron);
                foreach (float x in new[] { -0.5f, 0.5f }) fm.Box(new Vector3(x, 0.45f, 0f), new Vector3(0.5f, 0.06f, 9.6f), M("timber"));
                BulbLine(glow, new Vector3(-1.25f, 2.4f, -5.1f), new Vector3(-1.25f, 2.4f, 5.1f), 0.32f, "bulbWarm", 0.035f);
                BulbLine(glow, new Vector3(1.25f, 2.4f, -5.1f), new Vector3(1.25f, 2.4f, 5.1f), 0.32f, "bulbWarm", 0.035f);
                fm.Emit(ws, "Windbreak");
                glow.Emit(ws, "Bulbs", false);
                Col(ws, new Vector3(0f, 1.2f, 0f), new Vector3(1.2f, 2.4f, 10f));
            }
            Pavilion(pier, (end + headEnd) * 0.5f - 1f);
            for (float v = -30f; v > end; v -= 32f)
                foreach (float sx in new[] { -1f, 1f })
                    FunMat.Model("lifebuoy", pier, new Vector3(sx * (PierHalf - 0.12f), DeckTop + 0.75f, v), sx * 90f, 1f, false);
            FunMat.Model("ocean_buoy", pier, L(60f, -230f, -0.2f) + new Vector3(0f, WorldLayout.SeaLevel - front.position.y - GY(60f, -230f), 0f), 30f, 1f, false, 0.004f);
        }

        void PierKiosk(Transform parent, Vector3 p, float yaw, string title, string body)
        {
            var k = Node(parent, "Kiosk_" + title, p, yaw);
            fm.Cyl(Vector3.zero, new Vector3(0f, 2.6f, 0f), 1.5f, M(body), 8, false);
            fm.Box(new Vector3(0f, 1.6f, 1.38f), new Vector3(1.3f, 1.0f, 0.12f), M("dark"));
            fm.Box(new Vector3(0f, 1.08f, 1.55f), new Vector3(1.5f, 0.06f, 0.45f), M("timber"));
            fm.Box(new Vector3(0f, 2.2f, 1.5f), new Vector3(1.4f, 0.4f, 0.06f), M("shutter"));
            fm.Lathe(new Vector3(0f, 2.6f, 0f), new[] { new Vector2(1.85f, 0f), new Vector2(1.85f, 0.12f), new Vector2(1.5f, 0.45f), new Vector2(0.9f, 0.95f), new Vector2(0.25f, 1.25f), new Vector2(0f, 1.3f) }, M("paintCream"), 16);
            fm.Cyl(new Vector3(0f, 3.85f, 0f), new Vector3(0f, 4.4f, 0f), 0.04f, M("gold"), 6, true, 0.005f);
            fm.Box(new Vector3(0f, 3.2f, 1.55f), new Vector3(2.2f, 0.5f, 0.08f), M("plyCream"));
            FunText.Neon(glow, title, new Vector3(0f, 3.2f, 1.62f), Vector3.left, Vector3.up, 0.32f, M("neonPink"));
            for (int i = 0; i < 16; i++)
            {
                float a = i * Mathf.PI * 2f / 16f;
                glow.Bulb(new Vector3(Mathf.Cos(a) * 1.88f, 2.62f, Mathf.Sin(a) * 1.88f), 0.045f, M(i % 2 == 0 ? "bulbWarm" : "bulbRed"));
            }
            fm.Emit(k, "Kiosk");
            glow.Emit(k, "KioskLights", false);
            Col(k, new Vector3(0f, 1.4f, 0f), new Vector3(2.9f, 2.8f, 2.9f));
            Loot(k, new Vector3(0f, 1.15f, 1.55f), "lt_kitchen", 0.6f);
        }

        /// <summary>The pier pavilion: domed hall with turrets, open to wander in (tea room and a stage).</summary>
        void Pavilion(Transform parent, float v)
        {
            var pv = Node(parent, "PierPavilion", new Vector3(0f, DeckTop, v));
            float W2 = 11f, D2 = 8f, H = 6.2f;
            var wallMat = M("plaster");
            var cols = Node(pv, "Walls", Vector3.zero);
            // front (toward the shore, +z) with the entrance, the sides with tall windows, the back with a stage door
            Wall(fm, cols, new Vector3(W2, 0f, D2), new Vector3(-W2, 0f, D2), H, 0.3f, wallMat, new Vector4(11f, 3.4f, 3.8f, 0f), new Vector4(4.5f, 1.6f, 3.6f, 1.0f), new Vector4(17.5f, 1.6f, 3.6f, 1.0f));
            Wall(fm, cols, new Vector3(-W2, 0f, -D2), new Vector3(W2, 0f, -D2), H, 0.3f, wallMat, new Vector4(4f, 1.6f, 3.6f, 1.0f), new Vector4(18f, 1.6f, 3.6f, 1.0f));
            Wall(fm, cols, new Vector3(-W2, 0f, D2), new Vector3(-W2, 0f, -D2), H, 0.3f, wallMat, new Vector4(4f, 1.6f, 3.6f, 1.0f), new Vector4(8f, 1.6f, 3.6f, 1.0f), new Vector4(12f, 1.6f, 3.6f, 1.0f));
            Wall(fm, cols, new Vector3(W2, 0f, -D2), new Vector3(W2, 0f, D2), H, 0.3f, wallMat, new Vector4(4f, 1.6f, 3.6f, 1.0f), new Vector4(8f, 1.6f, 3.6f, 1.0f), new Vector4(12f, 1.6f, 3.6f, 1.0f));
            // roof, parapet, dome and four turrets
            fm.Box(new Vector3(0f, H + 0.15f, 0f), new Vector3(W2 * 2f + 0.6f, 0.3f, D2 * 2f + 0.6f), M("plasterDark"));
            fm.Box(new Vector3(0f, H + 0.75f, D2 + 0.15f), new Vector3(W2 * 2f + 0.6f, 0.9f, 0.3f), M("plaster"));
            fm.Box(new Vector3(0f, H + 0.75f, -D2 - 0.15f), new Vector3(W2 * 2f + 0.6f, 0.9f, 0.3f), M("plaster"));
            fm.Box(new Vector3(0f, H + 1.6f, D2 + 0.2f), new Vector3(12f, 2.6f, 0.3f), M("plaster"));
            fm.Lathe(new Vector3(0f, H + 0.3f, 0f), new[] { new Vector2(5.2f, 0f), new Vector2(5.2f, 1.2f), new Vector2(4.9f, 2.4f), new Vector2(3.9f, 3.6f), new Vector2(2.4f, 4.5f), new Vector2(0.6f, 4.9f), new Vector2(0f, 4.95f) }, M("paintTeal"), 24);
            fm.Cyl(new Vector3(0f, H + 5.2f, 0f), new Vector3(0f, H + 6.4f, 0f), 0.06f, M("gold"), 6, true, 0.01f);
            foreach (float sx in new[] { -1f, 1f })
            foreach (float sz in new[] { -1f, 1f })
            {
                var c = new Vector3(sx * W2, 0f, sz * D2);
                fm.Cyl(c, c + Vector3.up * (H + 1.6f), 1.2f, M("plaster"), 10);
                fm.Lathe(c + Vector3.up * (H + 1.6f), new[] { new Vector2(1.35f, 0f), new Vector2(1.3f, 0.6f), new Vector2(0.8f, 1.5f), new Vector2(0f, 2.0f) }, M("paintTeal"), 12);
                Col(pv, c + Vector3.up * (H * 0.5f), new Vector3(2.2f, H, 2.2f));
                for (int i = 0; i < 10; i++)
                {
                    float a = i * Mathf.PI * 2f / 10f;
                    glow.Bulb(c + new Vector3(Mathf.Cos(a) * 1.38f, H + 1.6f, Mathf.Sin(a) * 1.38f), 0.05f, M("bulbWarm"));
                }
            }
            // bulb ribs on the dome and lights along the parapet
            for (int r = 0; r < 12; r++)
            {
                float a = r * Mathf.PI * 2f / 12f;
                Vector2[] prof = { new Vector2(5.25f, 1.2f), new Vector2(4.95f, 2.4f), new Vector2(3.95f, 3.6f), new Vector2(2.45f, 4.5f), new Vector2(0.65f, 4.9f) };
                for (int k = 0; k < prof.Length - 1; k++)
                    for (float t = 0f; t < 1f; t += 0.34f)
                    {
                        var q = Vector2.Lerp(prof[k], prof[k + 1], t);
                        glow.Bulb(new Vector3(Mathf.Cos(a) * q.x, H + 0.3f + q.y, Mathf.Sin(a) * q.x), 0.06f, M(Chance(0.05f) ? "bulbDead" : "bulbWhite"));
                    }
            }
            BulbLine(glow, new Vector3(-W2, H + 1.25f, D2 + 0.32f), new Vector3(W2, H + 1.25f, D2 + 0.32f), 0.4f, "bulbAmber");
            BulbLine(glow, new Vector3(-6f, H + 2.95f, D2 + 0.37f), new Vector3(6f, H + 2.95f, D2 + 0.37f), 0.3f, "bulbRed");
            FunText.Bulbs(glow, "PIER PAVILION", new Vector3(0f, H + 1.75f, D2 + 0.4f), Vector3.left, Vector3.up, 1.0f, M("bulbWarm"), M("bulbDead"), rng);
            fm.Emit(pv, "PavilionShell");   // before the bar: Emit flushes everything gathered so far
            glow.Emit(pv, "PavilionBulbs", false);
            // inside: tea room, bar, stage
            fm.Box(new Vector3(0f, 0.25f, -6.2f), new Vector3(12f, 0.5f, 3.2f), M("deck"));
            Col(pv, new Vector3(0f, 0.25f, -6.2f), new Vector3(12f, 0.5f, 3.2f));
            fm.Box(new Vector3(0f, 3.2f, -7.75f), new Vector3(11.5f, 5.4f, 0.1f), M("canvasRed"));
            var bar = Node(pv, "Bar", new Vector3(-8.5f, 0f, 2f), 90f);
            fm.Box(new Vector3(0f, 0.55f, 0f), new Vector3(6f, 1.1f, 0.7f), M("timber"));
            fm.Box(new Vector3(0f, 1.12f, 0f), new Vector3(6.2f, 0.06f, 0.85f), M("granite"));
            fm.Emit(bar, "Bar");
            BuildKit.Container(ctx.build, Col(bar, new Vector3(0f, 0.55f, 0f), new Vector3(6f, 1.1f, 0.7f), 0f, "BarCounter"), "lt_kitchen", "Bar Counter", 1, 3);
            for (int i = 0; i < 6; i++)
            {
                var tp = new Vector3(-3f + (i % 3) * 3.4f, 0f, -2.2f + (i / 3) * 4.6f);
                var t = Node(pv, "Table", tp, R(0f, 40f));
                fm.Cyl(new Vector3(0f, 0f, 0f), new Vector3(0f, 0.72f, 0f), 0.05f, M("chrome"), 6);
                fm.Cyl(new Vector3(0f, 0.72f, 0f), new Vector3(0f, 0.76f, 0f), 0.45f, M("plyCream"), 12);
                fm.Emit(t, "Table");
                Col(t, new Vector3(0f, 0.38f, 0f), new Vector3(0.9f, 0.76f, 0.9f));
                for (int c = 0; c < 3; c++)
                {
                    float a = c * 120f + R(-20f, 20f);
                    var cp = Quaternion.Euler(0f, a, 0f) * new Vector3(0f, 0f, 0.85f);
                    var ch = FunMat.Model("plastic_monobloc_chair_01", t, cp, a + 180f, 1f, true, 0.02f);
                    if (ch && Chance(0.3f)) { ch.transform.localRotation *= Quaternion.Euler(0f, 0f, 90f); ch.transform.localPosition += Vector3.up * 0.4f; }
                }
            }
            Loot(pv, new Vector3(-8.4f, 1.2f, 1f), "lt_kitchen", 0.7f);
            Loot(pv, new Vector3(2f, 0.6f, -6.2f), "lt_store", 0.5f);
            Loot(pv, new Vector3(6f, 0.05f, 4f), "lt_house", 0.5f);
            fm.Box(new Vector3(0f, H - 0.05f, 0f), new Vector3(W2 * 2f - 0.4f, 0.08f, D2 * 2f - 0.4f), M("plasterDark"));
            for (int i = 0; i < 4; i++) glow.Box(new Vector3(-6f + i * 4f, H - 0.12f, 0f), new Vector3(1.2f, 0.05f, 0.6f), M("panelLight"));
            fm.Emit(pv, "Pavilion");
            glow.Emit(pv, "PavilionLights", false);
            AddLight(pv, new Vector3(0f, H - 1f, 0f), new Color(1f, 0.82f, 0.62f), 2.2f, 16f);
        }

        // ================================================================ the lifeguard station (safehouse)
        void BuildLifeguardStation()
        {
            float uc = -262f, vc = 12.2f;
            var st = Node(front, "LifeguardStation_Safehouse", new Vector3(uc, PromTop, vc));
            float hw = 4.6f, hd = 3.6f, h = 3.1f;
            var walls = Node(st, "Walls", Vector3.zero);
            // front faces the sea (-z): door and two windows
            Wall(fm, walls, new Vector3(-hw, 0f, -hd), new Vector3(hw, 0f, -hd), h, 0.25f, M("plaster"), new Vector4(3.1f, 1.1f, 2.15f, 0f), new Vector4(1.3f, 1.2f, 2.2f, 1.0f), new Vector4(6.6f, 1.6f, 2.2f, 1.0f));
            Wall(fm, walls, new Vector3(hw, 0f, hd), new Vector3(-hw, 0f, hd), h, 0.25f, M("plaster"), new Vector4(4.6f, 1.4f, 2.2f, 1.1f));
            Wall(fm, walls, new Vector3(-hw, 0f, hd), new Vector3(-hw, 0f, -hd), h, 0.25f, M("plaster"));
            Wall(fm, walls, new Vector3(hw, 0f, -hd), new Vector3(hw, 0f, hd), h, 0.25f, M("plaster"), new Vector4(3.6f, 1.2f, 2.2f, 1.0f));
            fm.Box(new Vector3(0f, 0.05f, 0f), new Vector3(hw * 2f - 0.3f, 0.06f, hd * 2f - 0.3f), M("floor"));
            fm.Box(new Vector3(0f, h + 0.15f, 0f), new Vector3(hw * 2f + 0.4f, 0.3f, hd * 2f + 0.4f), M("concrete"));
            fm.Box(new Vector3(0f, h - 0.04f, 0f), new Vector3(hw * 2f - 0.3f, 0.06f, hd * 2f - 0.3f), M("plaster"));
            // red and yellow lifeguard bands, a fascia with the bilingual sign
            fm.Box(new Vector3(0f, 2.65f, -hd - 0.14f), new Vector3(hw * 2f + 0.1f, 0.5f, 0.04f), M("paintRed"));
            fm.Box(new Vector3(0f, 2.3f, -hd - 0.14f), new Vector3(hw * 2f + 0.1f, 0.2f, 0.04f), M("paintYellow"));
            fm.Box(new Vector3(0f, h + 0.75f, -hd - 0.1f), new Vector3(hw * 2f + 0.4f, 0.9f, 0.1f), M("plyRed"));
            FunText.Bulbs(glow, "ACHUB BYWYD", new Vector3(-2.3f, h + 0.75f, -hd - 0.17f), Vector3.right, Vector3.up, 0.42f, M("bulbWhite"));
            FunText.Bulbs(glow, "LIFEGUARD", new Vector3(2.4f, h + 0.75f, -hd - 0.17f), Vector3.right, Vector3.up, 0.42f, M("bulbWhite"));
            fm.Box(new Vector3(-3.4f, 2.45f, -hd - 0.2f), new Vector3(0.7f, 0.7f, 0.05f), M("paintWhite"));
            fm.Box(new Vector3(-3.4f, 2.45f, -hd - 0.24f), new Vector3(0.5f, 0.14f, 0.02f), M("paintGreen"));
            fm.Box(new Vector3(-3.4f, 2.45f, -hd - 0.24f), new Vector3(0.14f, 0.5f, 0.02f), M("paintGreen"));
            fm.Emit(st, "StationWalls");   // before the door: Emit flushes everything gathered so far
            // the door, left ajar; planks nailed over the big window; sandbags at the step
            // MAP010: the leaf stood 70 degrees open, its far edge (and its collider) in the 1.1 m doorway of the
            // section's safe room; it now stands open past square, along the inside wall
            var door = Node(st, "Door", new Vector3(-hw + 3.1f - 0.55f, 0f, -hd), -95f);
            fm.Box(new Vector3(0.55f, 1.05f, 0f), new Vector3(1.08f, 2.1f, 0.05f), M("paintBlue"));
            fm.Emit(door, "DoorLeaf");
            Col(door, new Vector3(0.55f, 1.05f, 0f), new Vector3(1.08f, 2.1f, 0.06f));
            for (int i = 0; i < 4; i++)
                fm.Box(new Vector3(-hw + 6.6f, 1.25f + i * 0.33f, -hd - 0.125f - 0.02f), new Vector3(1.9f, 0.2f, 0.04f), Quaternion.Euler(0f, 0f, R(-8f, 8f)), M("timber"));   // MAP010: on the wall face (they stood 2.5 cm off it)
            // MAP010: this window was a pane of the emissive "lit window" fill, which from inside the safe room read as a
            // flat cream panel; it is glass with a timber cross bar now
            fm.Box(new Vector3(-hw + 1.3f, 1.6f, -hd), new Vector3(1.2f, 1.2f, 0.03f), M("glass"));
            fm.Box(new Vector3(-hw + 1.3f, 1.6f, -hd), new Vector3(0.05f, 1.2f, 0.07f), M("timber"));
            fm.Box(new Vector3(-hw + 1.3f, 1.75f, -hd), new Vector3(1.2f, 0.05f, 0.07f), M("timber"));
            // a lookout box on the roof, flagpole
            fm.Box(new Vector3(2.4f, h + 1.4f, 1.2f), new Vector3(2.4f, 2.2f, 2.4f), M("plaster"));
            fm.Box(new Vector3(2.4f, h + 1.6f, 1.2f - 1.21f), new Vector3(2.0f, 0.9f, 0.04f), M("windowLit"));
            fm.Box(new Vector3(2.4f, h + 2.6f, 1.2f), new Vector3(2.8f, 0.16f, 2.8f), M("paintRed"));
            fm.Cyl(new Vector3(-3.8f, h + 0.3f, 2.8f), new Vector3(-3.8f, h + 5.5f, 2.8f), 0.04f, M("paintWhite"), 6);
            fm.Box(new Vector3(-3.8f, h + 5.1f, 3.25f), new Vector3(0.03f, 0.45f, 0.9f), M("canvasRed"));
            fm.Box(new Vector3(-3.8f, h + 4.65f, 3.25f), new Vector3(0.03f, 0.45f, 0.9f), M("canvasYellow"));
            fm.Emit(st, "Station");
            glow.Emit(st, "StationSigns", false);
            Col(st, new Vector3(0f, h + 0.15f, 0f), new Vector3(hw * 2f + 0.4f, 0.3f, hd * 2f + 0.4f));
            PropImporter.Place(st, "Sandbag_Wall", new Vector3(-1.2f, 0f, -hd - 1.4f), 0f);
            // inside: two beds, the first-aid cabinet, shelves with kit, desk and radio
            var furn = Node(st, "Furniture", Vector3.zero);
            BuildKit.Bed(furn, new Vector3(-3.2f, 0.08f, 1.7f), 90f, new Color(0.55f, 0.15f, 0.12f));
            BuildKit.Bed(furn, new Vector3(-3.2f, 0.08f, -0.8f), 90f, new Color(0.25f, 0.3f, 0.5f));
            var cab = BuildKit.Cabinet(furn, new Vector3(1.0f, 0.08f, hd - 0.4f), 180f, new Vector3(1.2f, 1.9f, 0.5f), new Color(0.88f, 0.88f, 0.86f));
            BuildKit.Container(ctx.build, cab, "lt_clinic", "First Aid Cabinet", 1, 3, null, 0.1f);
            var desk = BuildKit.Table(furn, new Vector3(3.3f, 0.08f, -2.4f), 0f, new Vector3(1.6f, 0.76f, 0.8f), new Color(0.45f, 0.33f, 0.22f));
            BuildKit.Chair(furn, new Vector3(3.3f, 0.08f, -1.6f), 180f, new Color(0.3f, 0.3f, 0.32f));
            FunMat.Model("medical_box", furn, new Vector3(3.0f, 0.86f, -2.4f), 20f, 1f, false, 0f);
            FunMat.Model("medical_box", furn, new Vector3(-1.6f, 0.08f, hd - 0.5f), -10f, 1f, false, 0f);
            Loot(furn, new Vector3(3.6f, 0.9f, -2.3f), "lt_clinic", 0.8f);
            Loot(furn, new Vector3(-0.6f, 0.15f, 2.6f), "lt_clinic", 0.7f);
            Loot(furn, new Vector3(1.2f, 0.15f, -1.0f), "lt_kitchen", 0.6f);
            Loot(furn, new Vector3(-3.0f, 0.7f, 0.4f), "lt_house", 0.5f);
            _ = desk;
            foreach (Transform piece in furn) if (!piece.GetComponent<LootSpawnPoint>()) MeshCombiner.CombineExcluding(piece, null);
            // the safe-room mark (second-pass plan WR5): a chalk cross by the door and a hurricane lamp over it
            var mark = Node(st, "SafeRoomMark", new Vector3(-hw + 4.3f, 0f, -hd - 0.125f - 0.005f));   // MAP010: chalk on the wall face (it stood 2.5 cm off)
            var mk2 = new FunMesh();
            mk2.Box(new Vector3(0f, 1.5f, 0f), new Vector3(0.07f, 0.75f, 0.01f), Quaternion.Euler(0f, 0f, 40f), M("paintWhite"));
            mk2.Box(new Vector3(0f, 1.5f, 0f), new Vector3(0.07f, 0.75f, 0.01f), Quaternion.Euler(0f, 0f, -40f), M("paintWhite"));
            mk2.Beam(new Vector3(-0.6f, 2.35f, 0f), new Vector3(-0.6f, 2.35f, -0.35f), 0.03f, 0.03f, M("paintBlack"));
            mk2.Cyl(new Vector3(-0.6f, 2.0f, -0.35f), new Vector3(-0.6f, 2.3f, -0.35f), 0.08f, M("paintBlack"), 8, true, 0.03f);
            mk2.Emit(mark, "Cross");
            var lampGlow = new FunMesh();
            lampGlow.Cyl(new Vector3(-0.6f, 1.82f, -0.35f), new Vector3(-0.6f, 2.0f, -0.35f), 0.065f, M("bulbWarm"), 8);
            lampGlow.Emit(mark, "HurricaneLamp", false);
            AddLight(mark, new Vector3(-0.6f, 1.9f, -0.6f), new Color(1f, 0.66f, 0.36f), 1.6f, 7f);
            AddLight(st, new Vector3(0f, h - 0.4f, 0f), new Color(1f, 0.74f, 0.48f), 2.4f, 9f, true);
            var mk = new GameObject("SafehouseSpawn");
            mk.transform.SetParent(st, false);
            mk.transform.localPosition = new Vector3(0.6f, 0.1f, 0.6f);
            mk.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            mk.AddComponent<SpawnMarker>();
        }

        // ================================================================ roads, car park
        const float EspV = 256f;

        void BuildRoads()
        {
            var roads = Node(front, "Roads", Vector3.zero);
            // the esplanade: straight along the coast to the east entry (frame x 347.6 is the middle of the tile's east edge)
            float uEnd = FrameU(WorldLayout.Tile * 0.5f - 130f, 0f);
            Road(roads, new Vector2(-395f, EspV), new Vector2(uEnd + 4f, EspV), 4.2f, true);
            // the north road: from the middle of the north edge straight south to the esplanade
            Vector2 n0 = new Vector2(FrameU(0f, 382f), FrameV(0f, 382f)), n1 = new Vector2(FrameU(0f, 0f), FrameV(0f, 0f));
            // where x = 0 meets the esplanade
            float t = (EspV + 6f - n0.y) / (n1.y - n0.y);
            Vector2 join = Vector2.Lerp(n0, n1, t);
            Road(roads, n0, join, 4.2f, true);
            // the car park entrance
            Road(roads, new Vector2(0f, EspV - 5f), new Vector2(0f, 243f), 3.5f, false);
            CarPark(roads);
        }

        /// <summary>A straight road with kerbs, pavements and a dashed centre line, on the ground, with colliders.</summary>
        void Road(Transform parent, Vector2 a, Vector2 b, float half, bool pavements)
        {
            Vector2 d = b - a; float len = d.magnitude;
            Vector2 f = d / len;
            float yaw = Mathf.Atan2(f.x, f.y) * Mathf.Rad2Deg;
            var rot = Quaternion.Euler(0f, yaw, 0f);
            Vector3 mid = new Vector3((a.x + b.x) * 0.5f, 0f, (a.y + b.y) * 0.5f);
            for (float s = 0f; s < len; s += 30f)
            {
                float seg = Mathf.Min(30f, len - s);
                var c = new Vector3(a.x + f.x * (s + seg * 0.5f), 0f, a.y + f.y * (s + seg * 0.5f));
                fm.Box(c + Vector3.up * -0.14f, new Vector3(half * 2f, 0.3f, seg), rot, M("asphalt"));
                if (pavements)
                    foreach (float sx in new[] { -1f, 1f })
                    {
                        var side = rot * new Vector3(sx, 0f, 0f);
                        fm.Box(c + side * (half + 0.15f) + Vector3.up * -0.04f, new Vector3(0.3f, 0.3f, seg), rot, M("granite"));
                        fm.Box(c + side * (half + 1.8f) + Vector3.up * -0.06f, new Vector3(3f, 0.3f, seg), rot, M("paving"));
                    }
                for (float k = 1.5f; k < seg - 1.5f; k += 6f)
                    fm.Box(c + rot * new Vector3(0f, 0.015f, -seg * 0.5f + k + 1.5f), new Vector3(0.12f, 0.01f, 3f), rot, M("lineWhite"));
            }
            var col = Col(parent, mid + Vector3.up * -0.14f, new Vector3(half * 2f + (pavements ? 6.6f : 0f), 0.3f, len), rot, "RoadCollider");
            col.name = "RoadCollider";
            fm.Emit(parent, "Road");
        }

        static List<GameObject> carCache;
        static readonly Dictionary<string, List<GameObject>> carLists = new Dictionary<string, List<GameObject>>();

        GameObject CarPrefab(string kind)
        {
            if (carCache == null)
            {
                carCache = new List<GameObject>(); carLists.Clear();
                string dir = PrefabBaker.PrefabDir + "/Props/Cars";
                if (AssetDatabase.IsValidFolder(dir))
                    foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { dir }))
                    {
                        var p = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
                        if (!p) continue;
                        carCache.Add(p);
                        string k = p.name.Contains("Police") ? "police" : p.name.Contains("Burnt") ? "burnt" : p.name.Contains("Wreck") ? "wreck" : p.name.Contains("Worn") ? "worn" : p.name.Contains("Good") ? "good" : "wreck";
                        if (!carLists.TryGetValue(k, out var l)) carLists[k] = l = new List<GameObject>();
                        l.Add(p);
                    }
                if (carCache.Count == 0) Debug.LogError("[Funfair] no car prefabs in " + dir + ": the car park stays empty (run the Morriston bake first)");
            }
            if (carLists.TryGetValue(kind, out var list) && list.Count > 0) return Pick(list);
            return carCache.Count > 0 ? Pick(carCache) : null;
        }

        GameObject PlaceCar(Transform parent, string kind, float u, float v, float yaw)
        {
            var prefab = CarPrefab(kind);
            if (!prefab) return null;
            var inst = PrefabBaker.Place(prefab, parent, W(u, v, 0.06f), FrameYaw + yaw);
            // the car prefabs' materials live in Generated/, which a section worktree may not have: in the sandbox
            // only, missing slots get a stand-in so the review photos aren't full of magenta (the world build has them)
            if (sandbox)
                foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
                {
                    var mats = r.sharedMaterials;
                    bool fix = false;
                    for (int i = 0; i < mats.Length; i++) if (!mats[i]) { mats[i] = M(r.name.Contains("Glass") || r.name.Contains("Window") ? "glass" : Pick(new[] { "paintBlue", "paintRed", "paintCream", "paintBlack", "paintTeal" })); fix = true; }
                    if (fix) r.sharedMaterials = mats;
                }
            var veh = inst.GetComponent<Vehicle>();
            if (veh)
            {
                bool broken = veh.partsNeeded > 0;
                veh.partsNeeded = broken ? Ri(1, 4) : 0;
                veh.condition = broken ? R(0.35f, 0.65f) : R(0.7f, 1f);
                veh.fuel = broken ? (Chance(0.5f) ? 0f : R(0.05f, 0.3f)) : R(0.12f, 0.5f);
                PrefabUtility.RecordPrefabInstancePropertyModifications(veh);
            }
            return inst;
        }

        void CarPark(Transform roads)
        {
            var cp = Node(front, "SeafrontCarPark", Vector3.zero);
            const float u0 = -125f, u1 = 125f, v0 = 176f, v1 = 246f;
            for (float u = u0; u < u1; u += 50f)
            for (float v = v0; v < v1; v += 35f)
                fm.Box(new Vector3(u + 25f, -0.14f, v + 17.5f), new Vector3(50f, 0.3f, 35f), M("asphalt"));
            Col(cp, new Vector3(0f, -0.14f, (v0 + v1) * 0.5f), new Vector3(u1 - u0, 0.3f, v1 - v0));
            // bays: rows facing each other across 6.5 m aisles
            float[] rows = { 181f, 197.1f, 201.9f, 213.2f, 218f, 229.3f, 234.1f };
            float[] facing = { 1f, -1f, 1f, -1f, 1f, -1f, 1f };
            var bays = new List<(float u, float v, float yaw)>();
            for (int r = 0; r < rows.Length; r++)
            {
                float vEdge = rows[r];
                float depth = 4.8f * facing[r];
                for (float u = u0 + 4f; u <= u1 - 4f; u += 2.5f)
                {
                    if (Mathf.Abs(u) < 5f) continue;     // the drive through the middle
                    fm.Box(new Vector3(u, 0.015f, vEdge + depth * 0.5f), new Vector3(0.1f, 0.01f, 4.8f), M("lineWhite"));
                    bays.Add((u + 1.25f, vEdge + depth * 0.5f, facing[r] > 0 ? 0f : 180f));
                }
                fm.Box(new Vector3(0f, 0.015f, vEdge), new Vector3(u1 - u0 - 8f, 0.01f, 0.1f), M("lineWhite"));
            }
            fm.Emit(cp, "CarParkSurface");
            // lighting columns (sodium heads, emissive only)
            for (float u = u0 + 20f; u < u1; u += 45f)
            foreach (float v in new[] { 189f, 223f })
            {
                var p = new Vector3(u, 0f, v);
                fm.Cyl(p, p + Vector3.up * 8f, 0.1f, M("steelPlate"), 8, true, 0.07f);
                fm.Beam(p + Vector3.up * 7.9f, p + new Vector3(0.9f, 8.1f, 0f), 0.08f, 0.08f, M("steelPlate"));
                fm.Box(p + new Vector3(1.15f, 8.05f, 0f), new Vector3(0.7f, 0.16f, 0.3f), M("steelPlate"));
                (Chance(0.6f) ? glow : fm).Box(p + new Vector3(1.15f, 7.96f, 0f), new Vector3(0.6f, 0.03f, 0.24f), M(Chance(0.6f) ? "led4000" : "lampDead"));
                Col(cp, p + Vector3.up * 4f, new Vector3(0.22f, 8f, 0.22f));
            }
            fm.Emit(cp, "LightingColumns");   // before the pay machine: Emit flushes everything gathered so far
            glow.Emit(cp, "CarParkLights", false);
            // pay and display, a broken entrance barrier
            var pay = Node(cp, "PayAndDisplay", new Vector3(8f, 0f, 244f), 180f);
            fm.Box(new Vector3(0f, 0.8f, 0f), new Vector3(0.6f, 1.6f, 0.4f), M("paintBlue"));
            glow.Box(new Vector3(0f, 1.25f, 0.205f), new Vector3(0.3f, 0.2f, 0.01f), M("screenBlue"));
            fm.Box(new Vector3(-6f, 0.6f, -1f), new Vector3(0.3f, 1.2f, 0.3f), M("paintWhite"));
            fm.Box(new Vector3(-3.5f, 0.35f, -1.2f), new Vector3(5f, 0.1f, 0.1f), Quaternion.Euler(0f, 18f, 8f), M("paintRed"));
            fm.Emit(pay, "Pay");
            glow.Emit(pay, "PayScreen", false);
            Col(pay, new Vector3(0f, 0.8f, 0f), new Vector3(0.6f, 1.6f, 0.4f));
            glow.Emit(cp, "CarParkLights", false);

            // the cars: a full car park on a bank holiday; doors left open, some burnt out, a few still drive
            var cars = Node(cp, "Cars", Vector3.zero);
            int placed = 0;
            foreach (var b in bays)
            {
                if (!Chance(0.075f)) continue;   // 0.42 filled it with 264 cars: far over the renderer budget
                float r = R(0f, 1f);
                string kind = r < 0.1f ? "burnt" : r < 0.5f ? "wreck" : r < 0.85f ? "worn" : "good";
                if (PlaceCar(cars, kind, b.u + R(-0.25f, 0.25f), b.v + R(-0.3f, 0.3f), b.yaw + R(-6f, 6f))) placed++;
                if (Chance(0.12f)) Loot(cars, L(b.u + 1.6f, b.v, 0.1f), "lt_car", 0.6f);
            }
            // abandoned mid-escape in the aisles
            for (int i = 0; i < 6; i++)
                if (PlaceCar(cars, Chance(0.3f) ? "burnt" : "wreck", R(-110f, 110f), Pick(new[] { 190f, 207f, 224f, 239f }), R(60f, 120f) * (Chance(0.5f) ? 1f : -1f))) placed++;
            Debug.Log($"[Funfair] car park: {placed} cars in {bays.Count} bays");
        }

        // ================================================================ caravans
        void BuildCaravans()
        {
            var park = Node(front, "HeulwenHolidayPark", Vector3.zero);
            // four static caravan designs, each made once and repeated (shared meshes draw instanced)
            var designs = new List<GameObject>();
            string[] bodies = { "plasterMint", "plaster", "plasterYellow", "plasterBlue" };
            string[] bands = { "paintGreen", "paintBlue", "paintOrange", "paintPurple" };
            var tpl = Node(park, "Templates", new Vector3(0f, -200f, 0f));
            for (int d = 0; d < 4; d++)
            {
                var t = Node(tpl, "StaticCaravan_" + d, Vector3.zero);
                fm.Box(new Vector3(0f, 0.35f, 0f), new Vector3(10.6f, 0.5f, 3.4f), M("rust"));
                fm.Box(new Vector3(0f, 1.75f, 0f), new Vector3(10.4f, 2.3f, 3.6f), M(bodies[d]));
                fm.Box(new Vector3(0f, 1.15f, 0f), new Vector3(10.42f, 0.22f, 3.62f), M(bands[d]));
                fm.Quad4(new Vector3(-5.3f, 2.9f, -1.9f), new Vector3(5.3f, 2.9f, -1.9f), new Vector3(5.3f, 3.25f, 0f), new Vector3(-5.3f, 3.25f, 0f), new Vector3(0f, 1f, -0.2f), M("corrugated"));
                fm.Quad4(new Vector3(-5.3f, 2.9f, 1.9f), new Vector3(-5.3f, 3.25f, 0f), new Vector3(5.3f, 3.25f, 0f), new Vector3(5.3f, 2.9f, 1.9f), new Vector3(0f, 1f, 0.2f), M("corrugated"));
                fm.Quad4(new Vector3(-5.3f, 2.9f, -1.9f), new Vector3(-5.3f, 3.25f, 0f), new Vector3(-5.3f, 3.25f, 0f), new Vector3(-5.3f, 2.9f, 1.9f), Vector3.left, M(bodies[d]));
                fm.Quad4(new Vector3(5.3f, 2.9f, 1.9f), new Vector3(5.3f, 3.25f, 0f), new Vector3(5.3f, 3.25f, 0f), new Vector3(5.3f, 2.9f, -1.9f), Vector3.right, M(bodies[d]));
                for (int w = 0; w < 4; w++)
                {
                    float x = -3.8f + w * 2.4f;
                    fm.Box(new Vector3(x, 2.0f, -1.81f), new Vector3(1.3f, 0.9f, 0.03f), M(w == 1 && d % 2 == 0 ? "windowLit" : "glass"));
                    fm.Box(new Vector3(x, 2.0f, 1.81f), new Vector3(1.0f, 0.8f, 0.03f), M("glass"));
                }
                fm.Box(new Vector3(-5.21f, 2.0f, 0f), new Vector3(0.03f, 0.9f, 2.4f), M("glass"));
                fm.Box(new Vector3(2.6f, 1.55f, -1.82f), new Vector3(0.85f, 1.9f, 0.04f), M("plasterDark"));
                for (int s = 0; s < 3; s++) fm.Box(new Vector3(2.6f, 0.1f + s * 0.2f, -2.25f + s * 0.2f), new Vector3(1.0f, 0.2f, 0.45f), M("concrete"));
                designs.Add(fm.Emit(t, "Body"));
                Col(t, new Vector3(0f, 1.6f, 0f), new Vector3(10.6f, 3.2f, 3.6f));
                Col(t, new Vector3(2.6f, 0.3f, -2.0f), new Vector3(1f, 0.6f, 0.8f));
            }
            // rows of statics north of the esplanade, a lane between every pair of rows
            int n = 0;
            for (float v = 274f; v <= 372f; v += 14f)
            {
                fm.Box(new Vector3(-268f, -0.12f, v + 7f), new Vector3(214f, 0.26f, 4f), M("asphalt"));
                for (float u = -368f; u <= -170f; u += 13.2f)
                {
                    if (Chance(0.08f)) continue;
                    var src = tpl.GetChild(Ri(0, 4));
                    var c = Object.Instantiate(src.gameObject, park);
                    c.name = "StaticCaravan";
                    c.transform.localPosition = L(u + R(-0.4f, 0.4f), v + R(-0.3f, 0.3f), 0f);
                    c.transform.localRotation = Quaternion.Euler(0f, (Chance(0.5f) ? 0f : 180f) + R(-2f, 2f), 0f);
                    n++;
                    if (Chance(0.12f)) Loot(c.transform, new Vector3(2.6f, 0.75f, -2.4f), "lt_house", 0.55f);
                }
            }
            fm.Emit(park, "Lanes");
            Col(park, new Vector3(-268f, -0.12f, 323f), new Vector3(214f, 0.26f, 100f));
            Object.DestroyImmediate(tpl.gameObject);
            Debug.Log($"[Funfair] holiday park: {n} static caravans");
            // the site office by the entrance with a sign
            var off = Node(park, "SiteOffice", new Vector3(-150f, 0f, 274f), 0f);
            fm.Box(new Vector3(0f, 1.5f, 0f), new Vector3(8f, 3f, 5f), M("plaster"));
            fm.Box(new Vector3(0f, 3.1f, 0f), new Vector3(8.6f, 0.3f, 5.6f), M("corrugatedPaint"));
            fm.Box(new Vector3(0f, 1.1f, -2.52f), new Vector3(1.1f, 2.1f, 0.05f), M("plasterDark"));
            fm.Box(new Vector3(0f, 3.8f, -2.6f), new Vector3(7f, 1f, 0.12f), M("plyGreen"));
            FunText.Bulbs(glow, "HEULWEN HOLIDAY PARK", new Vector3(0f, 3.8f, -2.68f), Vector3.right, Vector3.up, 0.42f, M("bulbWarm"), M("bulbDead"), rng, 0.15f);
            fm.Emit(off, "Office");
            glow.Emit(off, "Sign", false);
            Col(off, new Vector3(0f, 1.5f, 0f), new Vector3(8f, 3f, 5f));
            Loot(off, new Vector3(2.5f, 0.1f, -3.2f), "lt_house", 0.6f);
        }
    }
}
