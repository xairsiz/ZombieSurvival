using System.Collections.Generic;
using UnityEngine;

namespace ZS.EditorTools.World
{
    /// <summary>Streets, pavements and the city blocks: rows of 3-6 storey buildings with shopfronts and flats above.</summary>
    public partial class CityRegion
    {
        // areas kept free of ordinary buildings (local x0, z0, x1, z1): the set pieces
        readonly List<Rect> reserved = new List<Rect>();
        void Reserve(float x0, float z0, float x1, float z1) => reserved.Add(Rect.MinMaxRect(Mathf.Min(x0, x1), Mathf.Min(z0, z1), Mathf.Max(x0, x1), Mathf.Max(z0, z1)));
        bool Reserved(Rect r) { foreach (var q in reserved) if (q.Overlaps(r)) return true; return false; }

        Material asphalt, paving, kerb, plaza, linePaint, yellowPaint, darkGlass, brokenGlass, dark, metalDark, steel, frameWhite;

        void Materials()
        {
            asphalt = CityKit.Mat("asphalt");
            paving = CityKit.Mat("paving");
            kerb = CityKit.Mat("kerb");
            plaza = CityKit.Mat("plaza");
            // house values (art bible A8): dielectric albedo 40-235 sRGB, bare metal above 180 and metallic 1
            linePaint = CityKit.Paint(new Color(0.74f, 0.74f, 0.7f), 0.6f);
            yellowPaint = CityKit.Paint(new Color(0.78f, 0.58f, 0.12f), 0.6f);
            darkGlass = CityKit.Paint(new Color(0.16f, 0.17f, 0.19f), 0.94f);
            brokenGlass = CityKit.Paint(new Color(0.16f, 0.15f, 0.14f), 0.12f);
            dark = CityKit.Paint(new Color(0.17f, 0.17f, 0.18f), 0.4f);
            metalDark = CityKit.Paint(new Color(0.19f, 0.2f, 0.21f), 0.5f);
            steel = CityKit.Paint(new Color(0.72f, 0.72f, 0.73f), 0.5f, 1f);
            frameWhite = CityKit.Paint(new Color(0.78f, 0.78f, 0.75f), 0.55f);
        }

        // ================================================================== streets
        void BuildStreets()
        {
            Materials();
            // set pieces first, so blocks leave room for them
            Reserve(12f, -156f, 156f, -12f);        // Tawe Gate shopping centre + loading yard
            Reserve(-190f, -150f, -12f, -12f);      // Tawe Interchange
            Reserve(128f, 26f, 214f, 136f);         // Mariners car park
            Reserve(-124f, -372f, 124f, -166f);     // Owain Square and the Harbourlight Hotel
            Reserve(-60f, 232f, -6f, 292f);         // the plot the army cleared for the checkpoint

            var b = Batch(0f, 0f);
            // one asphalt sheet under the whole city (blocks sit on it), plus the two entry roads to the pad edge
            b.Box(asphalt, new Vector3(0f, -0.12f, 0f), new Vector3(Edge * 2f + 16f, 0.3f, Edge * 2f + 16f));
            b.Box(asphalt, new Vector3(0f, -0.12f, 400f), new Vector3(16f, 0.3f, 40f));
            b.Box(asphalt, new Vector3(-400f, -0.12f, 0f), new Vector3(40f, 0.3f, 24f));
            b.Col(new Vector3(0f, -0.12f, 0f), new Vector3(Edge * 2f + 16f, 0.3f, Edge * 2f + 16f));
            b.Col(new Vector3(0f, -0.12f, 400f), new Vector3(16f, 0.3f, 40f));
            b.Col(new Vector3(-400f, -0.12f, 0f), new Vector3(40f, 0.3f, 24f));

            // road markings
            foreach (var r in EW)
            {
                if (r.w > 15f)
                {
                    // dual carriageway: a kerbed central reservation with railings, lane lines either side
                    b.Box(kerb, new Vector3((r.x0 + r.x1) * 0.5f, 0.08f, r.z), new Vector3(r.x1 - r.x0, 0.16f, 1.6f));
                    for (float x = r.x0 + 3f; x < r.x1 - 3f; x += 2.5f)
                    {
                        if (NearNS(x, 12f)) continue;
                        b.Box(steel, new Vector3(x, 0.6f, r.z), new Vector3(0.06f, 1.0f, 0.06f));
                        b.Box(steel, new Vector3(x + 1.25f, 1.05f, r.z), new Vector3(2.5f, 0.06f, 0.05f));
                    }
                    for (int s = -1; s <= 1; s += 2) Dashes(b, r.x0, r.x1, r.z + s * 5f, true);
                }
                else Dashes(b, r.x0, r.x1, r.z, true);
                for (int s = -1; s <= 1; s += 2) DoubleYellow(b, r.x0, r.x1, r.z + s * (r.w * 0.5f - 0.45f), true);
            }
            foreach (var r in NS)
            {
                Dashes(b, r.z0, r.z1, r.x, false);
                for (int s = -1; s <= 1; s += 2) DoubleYellow(b, r.z0, r.z1, r.x + s * (r.w * 0.5f - 0.45f), false);
            }
            // zebra crossings by the main junctions, with Belisha beacons
            Zebra(b, 0f, 20f, false); Zebra(b, 0f, -20f, false); Zebra(b, 0f, 186f, false); Zebra(b, -230f, -20f, false);
            Zebra(b, -40f, 0f, true); Zebra(b, 40f, 0f, true); Zebra(b, 210f, -160f, true);
            b.Flush(root, "Streets");
        }

        bool NearNS(float x, float clear) { foreach (var r in NS) if (Mathf.Abs(x - r.x) < r.w * 0.5f + Pave + clear) return true; return false; }
        bool NearEW(float z, float clear) { foreach (var r in EW) if (Mathf.Abs(z - r.z) < r.w * 0.5f + Pave + clear) return true; return false; }

        void Dashes(MeshBatch b, float a0, float a1, float c, bool alongX)
        {
            for (float a = a0 + 4f; a < a1 - 4f; a += 9f)
            {
                if (alongX ? NearNS(a, 6f) : NearEW(a, 6f)) continue;
                var p = alongX ? new Vector3(a, 0.04f, c) : new Vector3(c, 0.04f, a);
                b.Box(linePaint, p, alongX ? new Vector3(4f, 0.02f, 0.12f) : new Vector3(0.12f, 0.02f, 4f));
            }
        }

        void DoubleYellow(MeshBatch b, float a0, float a1, float c, bool alongX)
        {
            float a = a0;
            while (a < a1)
            {
                float end = a1;
                // stop at side roads
                for (float t = a; t < a1; t += 1f) if (alongX ? NearNS(t, -Pave + 1.5f) : NearEW(t, -Pave + 1.5f)) { end = t; break; }
                if (end - a > 2f)
                    for (int k = 0; k < 2; k++)
                    {
                        float o = (k - 0.5f) * 0.2f;
                        var p = alongX ? new Vector3((a + end) * 0.5f, 0.04f, c + o) : new Vector3(c + o, 0.04f, (a + end) * 0.5f);
                        b.Box(yellowPaint, p, alongX ? new Vector3(end - a, 0.02f, 0.1f) : new Vector3(0.1f, 0.02f, end - a));
                    }
                a = end + 1f;
                while (a < a1 && (alongX ? NearNS(a, -Pave + 1.5f) : NearEW(a, -Pave + 1.5f))) a += 1f;
            }
        }

        void Zebra(MeshBatch b, float x, float z, bool acrossX)
        {
            float width = acrossX ? 0f : 0f;
            float len = 22f;
            var white = linePaint;
            for (int i = 0; i < 11; i++)
            {
                float o = -len * 0.5f + 1f + i * 2f;
                var p = acrossX ? new Vector3(x, 0.042f, z + o) : new Vector3(x + o, 0.042f, z);
                b.Box(white, p, acrossX ? new Vector3(3f, 0.02f, 1f) : new Vector3(1f, 0.02f, 3f));
            }
            // Belisha beacons both ends: black and white poles, amber globes
            var amber = CityKit.Glow(new Color(1f, 0.55f, 0.1f), 2.2f);
            for (int s = -1; s <= 1; s += 2)
            {
                var foot = acrossX ? new Vector3(x + 2.4f, 0.15f, z + s * (len * 0.5f + 1.4f)) : new Vector3(x + s * (len * 0.5f + 1.4f), 0.15f, z + 2.4f);
                for (int k = 0; k < 6; k++)
                    b.Cyl(k % 2 == 0 ? dark : frameWhite, foot + Vector3.up * (k * 0.45f), foot + Vector3.up * ((k + 1) * 0.45f), 0.06f, 8, false);
                b.Cyl(amber, foot + Vector3.up * 2.7f, foot + Vector3.up * 3.05f, 0.17f, 10);
            }
        }

        // ================================================================== blocks
        void BuildBlocks()
        {
            float[] xs = { -Edge, -230f, 0f, 230f, Edge };
            float[] zs = { -Edge, -160f, 0f, 170f, Edge };
            float HwX(float x) { foreach (var r in NS) if (Mathf.Abs(r.x - x) < 0.1f) return r.w * 0.5f; return 0f; }
            float HwZ(float z) { foreach (var r in EW) if (Mathf.Abs(r.z - z) < 0.1f) return r.w * 0.5f; return 0f; }
            int blockId = 0;
            // one mesh batch per quarter of the city (2 x 2 blocks): a block's ~40 surfaces became ~40 renderers each, and
            // 16 blocks of them were most of the first build's 3,700 renderers
            var quarters = new MeshBatch[4];
            for (int q = 0; q < 4; q++) quarters[q] = Batch(q / 2 == 0 ? -190f : 190f, q % 2 == 0 ? -190f : 190f);
            for (int i = 0; i < 4; i++)
            for (int j = 0; j < 4; j++)
            {
                float x0 = xs[i] + HwX(xs[i]), x1 = xs[i + 1] - HwX(xs[i + 1]);
                float z0 = zs[j] + HwZ(zs[j]), z1 = zs[j + 1] - HwZ(zs[j + 1]);
                // High Street stops at Picton Street: the square takes the middle of the southern row
                if (j == 0 && (i == 1 || i == 2))
                {
                    if (i == 1) x1 = -124f; else x0 = 124f;
                }
                var batch = quarters[(i / 2) * 2 + (j / 2)];
                // the block's pavement slab with kerbs all round
                Slab(batch, x0, z0, x1, z1, paving);
                bool outer = i == 0 || i == 3 || j == 0 || j == 3;
                FillBlock(batch, x0, z0, x1, z1, outer ? 0.6f : 1f, blockId++);
                batch.ResetFrame();
            }
            for (int q = 0; q < 4; q++) quarters[q].Flush(root, $"Blocks_Q{q}");
            // the square's own paving is laid by BuildSquareAndHotel
        }

        /// <summary>Raised paved area with a kerb all round (top at +0.15).</summary>
        void Slab(MeshBatch b, float x0, float z0, float x1, float z1, Material top)
        {
            b.ResetFrame();
            float cx = (x0 + x1) * 0.5f, cz = (z0 + z1) * 0.5f, w = x1 - x0, d = z1 - z0;
            b.Solid(top, new Vector3(cx, -0.05f, cz), new Vector3(w - 0.5f, 0.4f, d - 0.5f));
            b.Box(kerb, new Vector3(cx, -0.04f, z0 + 0.15f), new Vector3(w, 0.4f, 0.3f));
            b.Box(kerb, new Vector3(cx, -0.04f, z1 - 0.15f), new Vector3(w, 0.4f, 0.3f));
            b.Box(kerb, new Vector3(x0 + 0.15f, -0.04f, cz), new Vector3(0.3f, 0.4f, d - 0.6f));
            b.Box(kerb, new Vector3(x1 - 0.15f, -0.04f, cz), new Vector3(0.3f, 0.4f, d - 0.6f));
        }

        static readonly string[] ShopNames =
        {
            "MORGAN'S CHEMIST", "BARA BAKERY", "CAFFI CWTCH", "DAI'S KEBABS", "CASH 4 GOLD", "PHONE FIX", "BAY BOOKMAKERS",
            "OPTICIANS", "HOSPICE SHOP", "NAILS & BEAUTY", "TAWE BOOKS", "PAWNBROKERS", "TATTOO STUDIO", "LETTING AGENTS",
            "SIOP Y BAE", "THE COPPERWORKS", "HALF PRICE SHOES", "LLOYD & SONS", "VAPE BAY", "CHIPPY", "OFF LICENCE",
            "PET SUPPLIES", "TOOL HIRE", "LAUNDERETTE", "BARBERS", "POUND PLUS", "CREDIT UNION", "TRAVEL AGENTS",
        };
        static readonly Color[] FasciaColors =
        {
            new Color(0.17f, 0.26f, 0.2f), new Color(0.17f, 0.19f, 0.28f), new Color(0.34f, 0.17f, 0.17f), new Color(0.17f, 0.17f, 0.17f),
            new Color(0.16f, 0.27f, 0.28f), new Color(0.36f, 0.24f, 0.16f), new Color(0.26f, 0.18f, 0.26f), new Color(0.7f, 0.67f, 0.6f),
        };
        /// <summary>Stock and spilled goods: one small palette, so a city of looted shops stays a handful of materials.</summary>
        static readonly Color[] Goods =
        {
            new Color(0.62f, 0.2f, 0.16f), new Color(0.2f, 0.3f, 0.5f), new Color(0.72f, 0.68f, 0.58f), new Color(0.2f, 0.2f, 0.2f),
            new Color(0.3f, 0.42f, 0.26f), new Color(0.7f, 0.55f, 0.2f), new Color(0.5f, 0.36f, 0.5f), new Color(0.82f, 0.8f, 0.76f),
        };

        static readonly Color[] RenderTints =
        {
            new Color(0.95f, 0.9f, 0.78f), new Color(0.78f, 0.82f, 0.86f), new Color(0.9f, 0.78f, 0.72f), new Color(0.92f, 0.92f, 0.9f),
            new Color(0.8f, 0.86f, 0.76f), new Color(0.88f, 0.84f, 0.92f),
        };

        int shopIndex;

        void FillBlock(MeshBatch b, float x0, float z0, float x1, float z1, float detail, int id)
        {
            float depthN = R(12f, 16f), depthS = R(12f, 16f), depthE = R(12f, 15f), depthW = R(12f, 15f);
            // north side (front faces +z)
            Strip(b, x0 + Pave, x1 - Pave, z1 - Pave, 0, depthN, detail);
            Strip(b, x0 + Pave, x1 - Pave, z0 + Pave, 1, depthS, detail);
            Strip(b, z0 + Pave + depthS, z1 - Pave - depthN, x1 - Pave, 2, depthE, detail);
            Strip(b, z0 + Pave + depthS, z1 - Pave - depthN, x0 + Pave, 3, depthW, detail);
            b.ResetFrame();
            // the service yard in the middle: bins, a skip, a parked van
            float cx = (x0 + x1) * 0.5f, cz = (z0 + z1) * 0.5f;
            if (x1 - x0 > 60f && z1 - z0 > 60f)
                for (int k = 0; k < 3; k++)
                {
                    var p = new Vector3(cx + R(-15f, 15f), 0.15f, cz + R(-15f, 15f));
                    b.Solid(CityKit.Paint(new Color(0.12f, 0.25f, 0.14f), 0.4f), p + Vector3.up * 0.6f, new Vector3(1.8f, 1.2f, 1.1f), Quaternion.Euler(0, R(0, 90), 0));
                }
        }

        /// <summary>A row of buildings along one side of a block. side: 0 north-facing, 1 south, 2 east, 3 west.</summary>
        // buildings that are certainly on fire (local x, z): the terrace the fire crews are fighting on Cambrian Way
        static readonly Vector2[] ForcedFires = { new Vector2(88f, 20f), new Vector2(-150f, 186f) };

        void Strip(MeshBatch b, float a0, float a1, float front, int side, float depth, float detail, bool ignoreReserve = false)
        {
            float a = a0;
            while (a1 - a > 6f)
            {
                float w = R(9f, 17f);
                if (a1 - (a + w) < 7f) w = a1 - a;
                // the building's footprint in local section coordinates, to keep set pieces clear
                Rect fp;
                switch (side)
                {
                    case 0: fp = Rect.MinMaxRect(a, front - depth, a + w, front); break;
                    case 1: fp = Rect.MinMaxRect(a, front, a + w, front + depth); break;
                    case 2: fp = Rect.MinMaxRect(front - depth, a, front, a + w); break;
                    default: fp = Rect.MinMaxRect(front, a, front + depth, a + w); break;
                }
                if (ignoreReserve || !Reserved(fp))
                {
                    // frame: origin at the building's front-left corner (seen from the street), local -z towards the street
                    switch (side)
                    {
                        case 0: b.Frame(L(a + w, 0.15f, front), 180f); break;
                        case 1: b.Frame(L(a, 0.15f, front), 0f); break;
                        case 2: b.Frame(L(front, 0.15f, a), -90f); break;
                        default: b.Frame(L(front, 0.15f, a + w), 90f); break;
                    }
                    bool mainStreet = Mathf.Abs(front) < 30f || Mathf.Abs(front - 170f) < 30f || side >= 2 && Mathf.Abs(front) < 30f;
                    onMainStreet = mainStreet;
                    int style = Ri(0, 5);
                    int floors = detail < 1f ? Ri(3, 6) : Ri(3, 7);
                    bool shop = mainStreet ? Chance(0.9f) : Chance(0.55f);
                    bool forced = false;
                    foreach (var p in ForcedFires) if (fp.Contains(p)) forced = true;
                    if (forced) floors = Mathf.Max(floors, 4);
                    bool burning = forced || burningBuildings < 6 && floors >= 4 && Chance(detail >= 1f ? 0.05f : 0.025f);
                    float top = Building(b, w, depth, floors, style, shop, detail, burning);
                    if (burning)
                    {
                        // the top two floors are alight: flames out of the windows, a plume over the roof
                        burningBuildings++;
                        float fy = top - 0.9f - 3.05f * 1.5f;
                        CityKit.Fire(fxRoot, b.P(new Vector3(w * 0.5f, fy, -0.35f)), 2.4f, forced, 0f, burningBuildings, new Vector3(w * 0.8f, 0f, 0.4f), b.R.eulerAngles.y);
                        CityKit.SmokePlume(fxRoot, b.P(new Vector3(w * 0.5f, top, depth * 0.5f)), 1.2f);
                        // fire light on the facade round the burning floors and on the street in front
                        b.Quad(CityKit.LightPool(new Color(1f, 0.42f, 0.1f), 0.8f), new Vector3(w * 0.5f, fy + 1f, -0.06f), Vector3.back, Vector3.up, w + 8f, 14f);
                        b.Quad(CityKit.LightPool(new Color(1f, 0.45f, 0.12f), 0.45f), new Vector3(w * 0.5f, 0.02f, -2.2f), Vector3.up, Vector3.back, w + 6f, 4.2f);     // the pavement
                        b.Quad(CityKit.LightPool(new Color(1f, 0.45f, 0.12f), 0.55f), new Vector3(w * 0.5f, -0.1f, -11f), Vector3.up, Vector3.back, w + 14f, 13f);    // the carriageway
                    }
                }
                a += w;
            }
        }

        // ================================================================== one building
        enum Win { Dark, Warm, Tv, Broken, Boarded, Curtain, Fire }

        Win PickWindow(bool burning)
        {
            if (burning) return Chance(0.55f) ? Win.Fire : Win.Broken;
            float r = R(0f, 1f);
            return r < 0.56f ? Win.Dark : r < 0.66f ? Win.Warm : r < 0.69f ? Win.Tv : r < 0.8f ? Win.Broken : r < 0.9f ? Win.Boarded : Win.Curtain;
        }

        Material WindowMat(Win k)
        {
            switch (k)
            {
                case Win.Warm: return CityKit.Glow(new Color(1f, 0.655f, 0.34f), 0.9f);            // 2700 K, a candle or a battery lamp
                case Win.Tv: return CityKit.Glow(new Color(0.45f, 0.62f, 1f), 0.6f);
                case Win.Broken: return brokenGlass;
                case Win.Boarded: return CityKit.Mat("plywood");
                case Win.Curtain: return CityKit.Paint(new Color(0.42f, 0.2f, 0.17f), 0.15f);
                case Win.Fire: return CityKit.Glow(new Color(1f, 0.3f, 0.04f), 3.2f);
                default: return darkGlass;
            }
        }

        /// <summary>
        /// A city building in the current batch frame: front-left corner at the origin, front wall along +x facing -z,
        /// depth along +z. A ground-floor shop (shutter down, half up, or smashed open with a little interior), flats or
        /// offices above with recessed windows, sills, cornice and parapet, a roof with plant, a downpipe and rain grime.
        /// </summary>
        float Building(MeshBatch b, float w, float d, int floors, int style, bool shop, float detail, bool burning = false, string forcedSign = null)
        {
            Material wall, trim, frame;
            switch (style)
            {
                case 0: wall = CityKit.Mat(Chance(0.5f) ? "brick" : "brick2"); trim = CityKit.Mat("stone", new Color(0.92f, 0.9f, 0.85f)); frame = frameWhite; break;
                case 1: wall = CityKit.Mat("render", Pick(RenderTints)); trim = CityKit.Mat("renderWhite"); frame = metalDark; break;
                case 2: wall = CityKit.Mat("stone"); trim = CityKit.Mat("stone", new Color(0.8f, 0.78f, 0.72f)); frame = CityKit.Paint(new Color(0.18f, 0.13f, 0.09f), 0.45f, 0.6f); break;
                case 3: wall = CityKit.Mat("concrete"); trim = CityKit.Mat("concrete", new Color(0.85f, 0.85f, 0.85f)); frame = metalDark; break;
                default: wall = CityKit.Mat("brick3", new Color(1f, 0.92f, 0.78f)); trim = CityKit.Mat("renderWhite"); frame = frameWhite; break;
            }
            if (burning) wall = CityKit.Mat(style == 1 ? "renderGrey" : style == 3 ? "concrete" : "brick", new Color(0.45f, 0.42f, 0.4f));
            float gH = shop ? 4.3f : 3.3f, sH = 3.05f;
            float H = gH + (floors - 1) * sH, top = H + 0.9f;
            bool looted = shop && Chance(0.28f);
            float roomD = Mathf.Min(6f, d - 1f);

            // ---------- the body behind the facade and its roof
            float bodyFloor = looted ? gH - 0.8f : 0f;
            b.Box(wall, new Vector3(w * 0.5f, (bodyFloor + H) * 0.5f, (0.3f + d) * 0.5f), new Vector3(w, H - bodyFloor, d - 0.3f), null, false, false);
            if (looted) b.Box(wall, new Vector3(w * 0.5f, bodyFloor * 0.5f, (0.5f + roomD + d) * 0.5f), new Vector3(w, bodyFloor, d - roomD - 0.5f), null, false, false);
            b.Box(CityKit.Mat("gravel"), new Vector3(w * 0.5f, H + 0.02f, (0.3f + d) * 0.5f), new Vector3(w - 0.1f, 0.12f, d - 0.4f));
            b.Box(wall, new Vector3(w * 0.5f, H + 0.45f, d - 0.12f), new Vector3(w, 0.9f, 0.24f));                    // back parapet
            b.Box(wall, new Vector3(0.12f, H + 0.45f, d * 0.5f), new Vector3(0.24f, 0.9f, d));
            b.Box(wall, new Vector3(w - 0.12f, H + 0.45f, d * 0.5f), new Vector3(0.24f, 0.9f, d));
            b.Box(trim, new Vector3(w * 0.5f, top + 0.04f, 0.12f), new Vector3(w + 0.04f, 0.08f, 0.42f));
            b.Box(trim, new Vector3(0.12f, top + 0.04f, d * 0.5f), new Vector3(0.3f, 0.08f, d));
            b.Box(trim, new Vector3(w - 0.12f, top + 0.04f, d * 0.5f), new Vector3(0.3f, 0.08f, d));
            // roof plant: a vent stack, an AC box, sometimes a water tank
            if (detail >= 1f || Chance(0.5f))
            {
                b.Box(steel, new Vector3(w * R(0.25f, 0.75f), H + 0.5f, d * R(0.35f, 0.75f)), new Vector3(1.4f, 0.9f, 0.9f));
                b.Cyl(metalDark, new Vector3(w * 0.3f, H, d * 0.6f), new Vector3(w * 0.3f, H + 1.6f, d * 0.6f), 0.15f, 8);
                if (Chance(0.3f)) b.Box(CityKit.Mat("rust"), new Vector3(w * 0.6f, H + 1.2f, d * 0.7f), new Vector3(2f, 2.2f, 2f));
            }
            if (looted)
            {
                // solid above the shop, the shop room is walled separately
                b.Col(new Vector3(w * 0.5f, (bodyFloor + top) * 0.5f, d * 0.5f), new Vector3(w, top - bodyFloor, d));
                b.Col(new Vector3(w * 0.5f, bodyFloor * 0.5f, (0.5f + roomD + d) * 0.5f), new Vector3(w, bodyFloor, d - roomD - 0.5f));
            }
            else b.Col(new Vector3(w * 0.5f, top * 0.5f, d * 0.5f), new Vector3(w, top, d));

            // ---------- upper floors
            int n = Mathf.Max(1, Mathf.FloorToInt((w - 1f) / 2.7f));
            float spacing = w / n;
            float ww = style == 3 ? spacing * 0.82f : Mathf.Min(1.45f, spacing * 0.55f);
            float wh = style == 0 || style == 2 ? 1.85f : 1.6f, sill = 0.85f;
            var grime = CityKit.Decal("grime", CityKit.FxTex("grime"), Color.white, 0.2f);
            var soot = burning ? CityKit.Decal("soot", CityKit.FxTex("soot"), Color.white, 0.1f) : null;
            for (int f = 1; f < floors; f++)
            {
                float y0 = gH + (f - 1) * sH;
                float yw0 = y0 + sill, yw1 = yw0 + wh;
                b.Box(wall, new Vector3(w * 0.5f, y0 + sill * 0.5f, 0.15f), new Vector3(w, sill, 0.3f), null, false, false);
                b.Box(wall, new Vector3(w * 0.5f, (yw1 + y0 + sH) * 0.5f, 0.15f), new Vector3(w, y0 + sH - yw1, 0.3f), null, false, false);
                float prev = 0f;
                for (int i = 0; i < n; i++)
                {
                    float cx = spacing * (i + 0.5f);
                    float l = cx - ww * 0.5f, r = cx + ww * 0.5f;
                    b.Box(wall, new Vector3((prev + l) * 0.5f, (yw0 + yw1) * 0.5f, 0.15f), new Vector3(l - prev, wh, 0.3f), null, false, false);
                    prev = r;
                    var k = PickWindow(burning && f >= floors - 2);
                    var gm = WindowMat(k);
                    b.Quad(gm, new Vector3(cx, (yw0 + yw1) * 0.5f, 0.2f), Vector3.back, Vector3.up, ww, wh);
                    if (k != Win.Broken && k != Win.Fire)
                    {
                        // frame, a mullion and a transom
                        b.Box(frame, new Vector3(cx, yw1 - 0.04f, 0.17f), new Vector3(ww, 0.08f, 0.08f));
                        b.Box(frame, new Vector3(cx, yw0 + 0.04f, 0.17f), new Vector3(ww, 0.08f, 0.08f));
                        b.Box(frame, new Vector3(l + 0.04f, (yw0 + yw1) * 0.5f, 0.17f), new Vector3(0.08f, wh, 0.08f));
                        b.Box(frame, new Vector3(r - 0.04f, (yw0 + yw1) * 0.5f, 0.17f), new Vector3(0.08f, wh, 0.08f));
                        if (ww > 1.1f) b.Box(frame, new Vector3(cx, (yw0 + yw1) * 0.5f, 0.17f), new Vector3(0.06f, wh, 0.06f));
                        b.Box(frame, new Vector3(cx, yw0 + wh * 0.68f, 0.17f), new Vector3(ww, 0.06f, 0.06f));
                    }
                    else if (k == Win.Fire && detail >= 1f && fireWindows < 40)
                        fireWindows++;
                    b.Box(trim, new Vector3(cx, yw0 - 0.04f, -0.02f), new Vector3(ww + 0.22f, 0.09f, 0.26f));          // sill
                    if (style == 0 || style == 4) b.Box(trim, new Vector3(cx, yw1 + 0.12f, 0.02f), new Vector3(ww + 0.24f, 0.24f, 0.1f));   // lintel
                    if (Chance(0.35f)) b.Quad(grime, new Vector3(cx, yw0 - 0.75f, -0.005f), Vector3.back, Vector3.up, ww + 0.1f, 1.4f);
                    if (soot != null && (k == Win.Fire || Chance(0.5f))) b.Quad(soot, new Vector3(cx, yw1 + 1.3f, -0.01f), Vector3.back, Vector3.up, ww * 1.8f, 2.8f);
                }
                b.Box(wall, new Vector3((prev + w) * 0.5f, (yw0 + yw1) * 0.5f, 0.15f), new Vector3(w - prev, wh, 0.3f), null, false, false);
                if (style == 0 || style == 2) b.Box(trim, new Vector3(w * 0.5f, y0 + 0.05f, 0.02f), new Vector3(w, 0.16f, 0.36f));        // string course
                // windows in both side walls too: where a neighbour is lower, or at a block corner, the gable shows them
                // (where a neighbour stands against the wall they sit inside its body and are never seen)
                for (float z = 2.2f; z < d - 1.5f; z += 3.2f)
                    foreach (int s in new[] { -1, 1 })
                    {
                        float sx = s < 0 ? -0.02f : w + 0.02f;
                        var sk = PickWindow(burning && f >= floors - 2);
                        b.Quad(WindowMat(sk), new Vector3(sx, (yw0 + yw1) * 0.5f, z), new Vector3(s, 0f, 0f), Vector3.up, 1.2f, wh);
                        b.Box(trim, new Vector3(s < 0 ? -0.07f : w + 0.07f, yw0 - 0.04f, z), new Vector3(0.14f, 0.09f, 1.4f));
                    }
            }
            // parapet, cornice, rain grime under the cornice
            b.Box(wall, new Vector3(w * 0.5f, H + 0.45f, 0.15f), new Vector3(w, 0.9f, 0.3f), null, false, false);
            b.Box(trim, new Vector3(w * 0.5f, H + 0.02f, 0.02f), new Vector3(w + 0.08f, 0.3f, 0.5f));
            if (detail >= 1f) b.Quad(grime, new Vector3(w * 0.5f, H - 1.0f, -0.005f), Vector3.back, Vector3.up, w * 0.96f, 1.8f);
            // downpipe
            b.Cyl(metalDark, new Vector3(w - 0.3f, 0.1f, -0.08f), new Vector3(w - 0.3f, H + 0.1f, -0.08f), 0.055f, 6, false);

            // ---------- ground floor
            if (shop) ShopFront(b, w, gH, roomD, looted, wall, trim, forcedSign);
            else
            {
                // a street door to the flats and windows either side
                float doorX = w * (Chance(0.5f) ? 0.22f : 0.78f);
                b.Box(wall, new Vector3(w * 0.5f, (gH + 0f) * 0.5f, 0.15f), new Vector3(w, gH, 0.3f), null, false, false);
                b.Box(CityKit.Paint(Pick(FasciaColors), 0.35f), new Vector3(doorX, 1.1f, -0.01f), new Vector3(1.05f, 2.2f, 0.08f));
                b.Box(trim, new Vector3(doorX, 2.35f, -0.03f), new Vector3(1.4f, 0.22f, 0.16f));
                b.Quad(darkGlass, new Vector3(doorX, 2.6f, -0.02f), Vector3.back, Vector3.up, 0.9f, 0.32f);
                for (float x = 1.4f; x < w - 1.2f; x += 2.7f)
                {
                    if (Mathf.Abs(x - doorX) < 1.6f) continue;
                    var k = Chance(0.35f) ? Win.Boarded : PickWindow(false);
                    b.Quad(WindowMat(k), new Vector3(x, 1.9f, -0.02f), Vector3.back, Vector3.up, 1.3f, 1.5f);
                    b.Box(trim, new Vector3(x, 1.1f, -0.06f), new Vector3(1.5f, 0.09f, 0.14f));
                }
            }
            return top;
        }

        int fireWindows, burningBuildings;
        bool onMainStreet = true;

        void ShopFront(MeshBatch b, float w, float gH, float roomD, bool looted, Material wall, Material trim, string forcedSign)
        {
            string sign = forcedSign ?? ShopNames[shopIndex++ % ShopNames.Length];
            var fascia = CityKit.Paint(Pick(FasciaColors), 0.55f);
            float fy0 = gH - 0.85f;          // top of the shop opening
            // pilasters, fascia, the ledge above
            b.Box(trim, new Vector3(0.25f, fy0 * 0.5f, 0.1f), new Vector3(0.5f, fy0, 0.42f));
            b.Box(trim, new Vector3(w - 0.25f, fy0 * 0.5f, 0.1f), new Vector3(0.5f, fy0, 0.42f));
            b.Box(fascia, new Vector3(w * 0.5f, fy0 + 0.4f, -0.08f), new Vector3(w - 0.2f, 0.8f, 0.22f));
            b.Box(trim, new Vector3(w * 0.5f, gH - 0.02f, 0.0f), new Vector3(w, 0.12f, 0.5f));
            b.Box(wall, new Vector3(w * 0.5f, fy0 + 0.42f, 0.2f), new Vector3(w, 0.85f, 0.2f), null, false, false);
            // shop lights are dead (art bible): painted lettering reads dim; one sign in eight is a light box still on a battery.
            // Back streets mostly lose their names (each sign is a renderer).
            var signPos = b.P(new Vector3(w * 0.5f, fy0 + 0.4f, -0.2f));
            bool litSign = Chance(0.12f);
            if (onMainStreet || Chance(0.3f))
                CityKit.Text(signs, sign, signPos, b.D(Vector3.back), 0.42f, litSign ? new Color(1f, 0.82f, 0.55f) : new Color(0.44f, 0.42f, 0.38f));

            float ox0 = 0.5f, ox1 = w - 0.5f, ow = ox1 - ox0, ocx = (ox0 + ox1) * 0.5f;
            int state = looted ? 2 : Chance(0.45f) ? 0 : Chance(0.5f) ? 1 : 3;   // 0 shutter down, 1 half up, 2 smashed open, 3 intact glass
            var shutter = CityKit.Mat("shutter");
            // shutter box under the fascia
            b.Box(metalDark, new Vector3(ocx, fy0 - 0.17f, -0.12f), new Vector3(ow, 0.34f, 0.3f));
            if (state == 0)
            {
                b.Box(shutter, new Vector3(ocx, (fy0 - 0.34f) * 0.5f, -0.05f), new Vector3(ow, fy0 - 0.34f, 0.05f));
                b.Box(steel, new Vector3(ocx, 0.06f, -0.06f), new Vector3(ow, 0.1f, 0.08f));
                return;
            }
            // stall riser and the shop window
            b.Box(CityKit.Mat("tilesWhite", new Color(0.3f, 0.32f, 0.33f)), new Vector3(ocx, 0.3f, 0.14f), new Vector3(ow, 0.6f, 0.2f));
            if (state == 1)
            {
                float sy = fy0 - 0.34f - 1.3f;    // jammed 1.3 m down
                b.Box(shutter, new Vector3(ocx, (fy0 - 0.34f + sy) * 0.5f, -0.05f), new Vector3(ow, fy0 - 0.34f - sy, 0.05f));
                b.Box(steel, new Vector3(ocx, sy, -0.06f), new Vector3(ow, 0.1f, 0.08f));
            }
            if (state == 3 || state == 1)
            {
                // one shop in five still glows: a fridge, a light box, the emergency light on a battery; it spills onto the pavement
                bool glowing = Chance(0.22f);
                b.Quad(glowing ? CityKit.Glow(Chance(0.5f) ? new Color(1f, 0.8f, 0.58f) : new Color(0.7f, 0.82f, 0.95f), 0.32f) : darkGlass,
                    new Vector3(ocx, (0.6f + fy0 - 0.34f) * 0.5f, 0.14f), Vector3.back, Vector3.up, ow, fy0 - 0.94f);
                if (glowing) b.Quad(CityKit.LightPool(new Color(1f, 0.85f, 0.65f), 0.45f), new Vector3(ocx, 0.02f, -1.6f), Vector3.up, Vector3.forward, ow + 1f, 3.6f);
                for (float x = ox0 + ow / 3f; x < ox1 - 0.5f; x += ow / 3f)
                    b.Box(metalDark, new Vector3(x, (0.6f + fy0) * 0.5f, 0.12f), new Vector3(0.07f, fy0 - 0.6f, 0.08f));
                return;
            }
            // ---------- smashed open: a shallow shop the player can walk into
            var floorMat = CityKit.Mat(Chance(0.5f) ? "tilesFloor" : "wood");
            var inner = CityKit.Mat("renderWhite");
            b.Box(floorMat, new Vector3(w * 0.5f, -0.015f, 0.3f + roomD * 0.5f), new Vector3(w - 0.4f, 0.05f, roomD));
            b.Box(CityKit.Mat("ceiling"), new Vector3(w * 0.5f, fy0 + 0.02f, 0.3f + roomD * 0.5f), new Vector3(w - 0.4f, 0.06f, roomD), null, true, false);
            b.Solid(inner, new Vector3(w * 0.5f, fy0 * 0.5f, 0.3f + roomD + 0.1f), new Vector3(w - 0.4f, fy0, 0.2f));
            b.Solid(inner, new Vector3(0.3f, fy0 * 0.5f, 0.3f + roomD * 0.5f), new Vector3(0.2f, fy0, roomD));
            b.Solid(inner, new Vector3(w - 0.3f, fy0 * 0.5f, 0.3f + roomD * 0.5f), new Vector3(0.2f, fy0, roomD));
            // shards left in the frame
            for (int k = 0; k < 4; k++)
                b.Box(CityKit.Glass(new Color(0.6f, 0.7f, 0.72f), 0.35f), new Vector3(ox0 + R(0.2f, ow - 0.2f), R(0.7f, fy0 - 0.6f), 0.14f), new Vector3(R(0.15f, 0.5f), R(0.2f, 0.6f), 0.01f), Quaternion.Euler(0, 0, R(-40, 40)));
            // fittings knocked about
            var shelfMat = CityKit.Paint(new Color(0.62f, 0.63f, 0.62f), 0.4f, 0.6f);
            for (int s = 0; s < 2; s++)
            {
                float sx = w * (s == 0 ? 0.3f : 0.7f);
                float tilt = Chance(0.3f) ? R(-70f, 70f) : 0f;
                b.Solid(shelfMat, new Vector3(sx, 0.9f, 0.3f + roomD * 0.6f), new Vector3(0.5f, 1.8f, Mathf.Min(3f, roomD - 1.5f)), Quaternion.Euler(0, 0, tilt * 0.2f));
                for (int g = 0; g < 4; g++)
                    b.Box(CityKit.Paint(Pick(Goods), 0.3f), new Vector3(sx + R(-1.2f, 1.2f), 0.08f, 0.3f + R(1f, roomD - 0.5f)), new Vector3(R(0.2f, 0.4f), 0.15f, R(0.2f, 0.35f)), Quaternion.Euler(0, R(0, 90), 0));
            }
            b.Solid(fascia, new Vector3(w * 0.7f, 0.5f, 0.3f + 1.2f), new Vector3(1.8f, 1f, 0.6f));    // counter
            var origin = b.P(new Vector3(w * 0.5f, 0.1f, 0.3f + roomD * 0.5f));
            string table = sign.Contains("CHEMIST") || sign.Contains("OPTICIANS") ? "lt_clinic" : sign.Contains("TOOL") || sign.Contains("PAWN") ? "lt_hardware"
                : sign.Contains("CAFFI") || sign.Contains("KEBAB") || sign.Contains("BAKERY") || sign.Contains("CHIPPY") || sign.Contains("LICENCE") ? "lt_kitchen" : "lt_store";
            Loot(props, origin, table, 0.7f);
            Loot(props, b.P(new Vector3(w * 0.7f, 1.05f, 1.5f)), table, 0.5f);
            // the stock-room door at the back: where the horde comes out into the street (WR4)
            if (Chance(0.5f)) HordeEntry("shopBack", b.P(new Vector3(w * 0.25f, 0.05f, 0.3f + roomD - 0.6f)), b.P(new Vector3(w * 0.25f, 0.05f, -2.2f)));
        }

        Transform signsRoot;
        Transform signs { get { if (!signsRoot) signsRoot = Node(root, "Signs"); return signsRoot; } }
    }
}
