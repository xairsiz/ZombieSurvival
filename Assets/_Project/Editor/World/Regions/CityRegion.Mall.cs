using UnityEngine;
using UnityEngine.Rendering;

namespace ZS.EditorTools.World
{
    /// <summary>
    /// Tawe Gate Shopping Centre: a 1970s covered centre, x 16..150, z -100..-16. A two-floor mall street runs east from
    /// the glazed High Street entrance under a pitched glass roof, galleries and a bridge on the first floor, a pair of
    /// escalators, 35 shop units with roller shutters (some smashed open), a double-height food court with a burning
    /// kiosk, and the back of house: service corridor, toilets, the security office (the safehouse), plant room and
    /// goods-in onto the loading yard. The fire alarm panel by the escalators is the section's crescendo.
    /// </summary>
    public partial class CityRegion
    {
        const float MX0 = 16f, MX1 = 150f, MZ0 = -100f, MZ1 = -16f;   // outer walls
        const float UX1 = 118f;                                          // units end, food court begins
        const float NU0 = -32f, SU1 = -48f, SU0 = -64f, SC0 = -70f;      // north units z -32..-16, mall street -48..-32, south units -64..-48, corridor -70..-64
        const float F1 = 6.15f, CEIL0 = 5.7f, CEIL1 = 11.0f, ROOF = 11.6f;
        const float VOID0 = -44f, VOID1 = -36f;                           // the open void between the galleries

        static readonly string[] MallNames =
        {
            "CWTCH HOME", "TAFF TOYS", "BAYSIDE SPORTS", "GOWER GIFTS", "DRAGON PHONES", "MUMBLES MODA", "VALLEY JEWELLERS",
            "BOOKWORM", "SHOE PALACE", "CITY CHEMIST", "TECH WORLD", "CARDS & PARTY", "MENSWEAR", "KIDS CORNER", "COFFEE BAY",
            "OPTIX", "BAKEHOUSE", "FASHION OUTLET", "GAMES VAULT", "HEALTH FOODS", "BAG SHOP", "VAPE CO", "WATCH REPAIRS",
            "PERFUME BAR", "HOMEWARES", "PHONE CASES", "SWEET SHOP", "DENIM", "SPORTS DIRECT TO YOU", "BEAUTY", "PET PALACE",
            "GADGETS", "ART SUPPLIES", "LUGGAGE", "OUTDOOR",
        };
        int mallName;

        Transform mallRoot;
        MeshBatch shell, inner;
        Material terrazzo, ceilingMat, whiteWall, concreteWall, glassClear, glassRoof, rail;

        void BuildMall()
        {
            mallRoot = Node(root, "TaweGateShoppingCentre");
            shell = Batch(83f, -58f);
            inner = Batch(83f, -58f);
            terrazzo = CityKit.Mat("terrazzo");
            ceilingMat = CityKit.Mat("ceiling");
            whiteWall = CityKit.Mat("renderWhite", new Color(0.92f, 0.91f, 0.88f));
            concreteWall = CityKit.Mat("concrete", new Color(0.86f, 0.84f, 0.8f));
            glassClear = CityKit.Glass(new Color(0.55f, 0.65f, 0.68f), 0.22f);
            glassRoof = CityKit.Glass(new Color(0.5f, 0.58f, 0.6f), 0.18f);
            rail = CityKit.Paint(new Color(0.1f, 0.1f, 0.11f), 0.6f, 0.9f);

            MallFloorsAndRoof();
            MallOuterWalls();
            MallUnits();
            MallGalleries();
            MallEscalators();
            FoodCourt();
            BackOfHouse();
            LoadingYard();
            MallDressing();

            var shellT = shell.Flush(mallRoot, "Shell");
            var innerT = inner.Flush(mallRoot, "Interior");
            // the interior is only drawn when the centre fills a good part of the screen (from the forecourt in)
            var lod = innerT.gameObject.AddComponent<LODGroup>();
            lod.SetLODs(new[] { new LOD(0.12f, innerT.GetComponentsInChildren<Renderer>()) });
            lod.RecalculateBounds();
        }

        // ------------------------------------------------------------------ floors, slabs, roofs
        void MallFloorsAndRoof()
        {
            float cx = (MX0 + MX1) * 0.5f, cz = (MZ0 + MZ1) * 0.5f;
            // ground floor: terrazzo in the public areas, concrete in the back of house
            inner.Box(terrazzo, new Vector3(cx, 0.16f, (SU0 + MZ1) * 0.5f), new Vector3(MX1 - MX0, 0.04f, MZ1 - SU0));
            inner.Box(CityKit.Mat("concreteFloor"), new Vector3(cx, 0.16f, (MZ0 + SU0) * 0.5f), new Vector3(MX1 - MX0, 0.04f, SU0 - MZ0));
            // first floor over the units and galleries (not over the void, the food court or the back of house)
            foreach (var (z0, z1) in new[] { (VOID1, MZ1), (SU0, VOID0) })
            {
                float zc = (z0 + z1) * 0.5f, zd = z1 - z0;
                shell.Solid(concreteWall, new Vector3((MX0 + UX1) * 0.5f, F1 - 0.25f, zc), new Vector3(UX1 - MX0, 0.4f, zd));
                inner.Box(terrazzo, new Vector3((MX0 + UX1) * 0.5f, F1 + 0.01f, zc), new Vector3(UX1 - MX0, 0.04f, zd));
                inner.Box(ceilingMat, new Vector3((MX0 + UX1) * 0.5f, CEIL0, zc), new Vector3(UX1 - MX0, 0.05f, zd), null, true, false);
            }
            // bridges across the void
            foreach (float bx in new[] { 44f, 89f })
            {
                shell.Solid(concreteWall, new Vector3(bx, F1 - 0.25f, (VOID0 + VOID1) * 0.5f), new Vector3(6f, 0.4f, VOID1 - VOID0));
                inner.Box(terrazzo, new Vector3(bx, F1 + 0.01f, (VOID0 + VOID1) * 0.5f), new Vector3(6f, 0.04f, VOID1 - VOID0));
            }
            // gallery edge fascias (white bands round the void) and the glass balustrades
            foreach (float ez in new[] { VOID0, VOID1 })
            {
                float s = ez == VOID0 ? -1f : 1f;
                inner.Box(whiteWall, new Vector3((MX0 + UX1) * 0.5f, F1 - 0.35f, ez - s * 0.0f), new Vector3(UX1 - MX0, 0.9f, 0.25f));
                Balustrade(new Vector3(MX0 + 1f, F1, ez + s * 0.15f), new Vector3(UX1, F1, ez + s * 0.15f), new[] { 41f, 47f, 86f, 92f });
            }
            Balustrade(new Vector3(41f, F1, VOID0), new Vector3(41f, F1, VOID1), null);
            Balustrade(new Vector3(47f, F1, VOID0), new Vector3(47f, F1, VOID1), null);
            Balustrade(new Vector3(86f, F1, VOID0), new Vector3(86f, F1, VOID1), null);
            // the escalators land on the east side of the second bridge: rails only beside and between them
            Balustrade(new Vector3(92f, F1, VOID0), new Vector3(92f, F1, -42.45f), null);
            Balustrade(new Vector3(92f, F1, -40.8f), new Vector3(92f, F1, -39.2f), null);
            Balustrade(new Vector3(92f, F1, -37.55f), new Vector3(92f, F1, VOID1), null);
            // the galleries end where the food court's double height begins
            Balustrade(new Vector3(UX1 - 0.2f, F1, SU1), new Vector3(UX1 - 0.2f, F1, VOID0), null);
            Balustrade(new Vector3(UX1 - 0.2f, F1, VOID1), new Vector3(UX1 - 0.2f, F1, NU0), null);
            // roofs: flat over the units and the back of house, pitched glass over the mall street, a lantern over the food court
            shell.Box(CityKit.Mat("gravel"), new Vector3((MX0 + UX1) * 0.5f, ROOF, (NU0 + MZ1) * 0.5f), new Vector3(UX1 - MX0, 0.4f, MZ1 - NU0));
            shell.Box(CityKit.Mat("gravel"), new Vector3((MX0 + UX1) * 0.5f, ROOF, (SU0 + SU1) * 0.5f), new Vector3(UX1 - MX0, 0.4f, SU1 - SU0));
            shell.Box(CityKit.Mat("gravel"), new Vector3(cx, 4.2f, (MZ0 + SU0) * 0.5f), new Vector3(MX1 - MX0, 0.4f, SU0 - MZ0));
            inner.Box(ceilingMat, new Vector3((MX0 + UX1) * 0.5f, CEIL1, (NU0 + MZ1) * 0.5f), new Vector3(UX1 - MX0, 0.05f, MZ1 - NU0), null, true, false);
            inner.Box(ceilingMat, new Vector3((MX0 + UX1) * 0.5f, CEIL1, (SU0 + SU1) * 0.5f), new Vector3(UX1 - MX0, 0.05f, SU1 - SU0), null, true, false);
            inner.Box(ceilingMat, new Vector3(cx, 3.6f, (MZ0 + SU0) * 0.5f), new Vector3(MX1 - MX0, 0.05f, SU0 - MZ0), null, true, false);
            // the glass roof: two pitches on steel portal frames
            float ridgeY = 14.4f, eave = ROOF + 0.2f, half = (NU0 - SU1) * 0.5f, zr = (NU0 + SU1) * 0.5f;
            float slope = Mathf.Sqrt(half * half + (ridgeY - eave) * (ridgeY - eave));
            float ang = Mathf.Atan2(ridgeY - eave, half) * Mathf.Rad2Deg;
            for (int s = -1; s <= 1; s += 2)
            {
                var c = new Vector3((MX0 + UX1) * 0.5f, (ridgeY + eave) * 0.5f, zr + s * half * 0.5f);
                shell.Box(glassRoof, c, new Vector3(UX1 - MX0, 0.04f, slope), Quaternion.Euler(s * ang, 0f, 0f));
                for (float x = MX0 + 1f; x <= UX1; x += 3.4f)
                    shell.Box(rail, c + new Vector3(x - (MX0 + UX1) * 0.5f, -0.12f, 0f), new Vector3(0.12f, 0.22f, slope), Quaternion.Euler(s * ang, 0f, 0f));
            }
            shell.Box(rail, new Vector3((MX0 + UX1) * 0.5f, ridgeY, zr), new Vector3(UX1 - MX0, 0.3f, 0.3f));
            foreach (float ez in new[] { SU1, NU0 })
                shell.Box(concreteWall, new Vector3((MX0 + UX1) * 0.5f, ROOF + 0.15f, ez), new Vector3(UX1 - MX0, 0.7f, 0.5f));
            // gable ends of the glass roof (stepped to follow the pitch), the bulkhead over the food court opening
            foreach (float gx in new[] { MX0 + 0.2f, UX1 })
                for (int k = 0; k < 3; k++)
                {
                    float gw = (NU0 - SU1) * (1f - k / 3f), gh = (ridgeY - eave) / 3f;
                    shell.Box(concreteWall, new Vector3(gx, eave + gh * (k + 0.5f), zr), new Vector3(0.4f, gh, gw));
                }
            shell.Box(whiteWall, new Vector3(UX1, (9.4f + ROOF) * 0.5f, zr), new Vector3(0.4f, ROOF - 9.4f + 0.2f, NU0 - SU1));
            // the outside face of the two-storey block above the back of house
            shell.Box(concreteWall, new Vector3(cx, (4.4f + ROOF + 0.6f) * 0.5f, SU0 - 0.25f), new Vector3(MX1 - MX0, ROOF + 0.6f - 4.4f, 0.4f));
            // food court: flat roof with a big lantern light
            shell.Box(CityKit.Mat("gravel"), new Vector3((UX1 + MX1) * 0.5f, ROOF, (SU0 + MZ1) * 0.5f), new Vector3(MX1 - UX1, 0.4f, MZ1 - SU0), null, false, true);
            inner.Box(ceilingMat, new Vector3((UX1 + MX1) * 0.5f, ROOF - 0.25f, (SU0 + MZ1) * 0.5f), new Vector3(MX1 - UX1, 0.05f, MZ1 - SU0), null, true, false);
            shell.Box(glassRoof, new Vector3(134f, ROOF + 1.4f, -40f), new Vector3(16f, 0.05f, 20f));
            for (float x = 126.5f; x <= 141.5f; x += 2.5f) shell.Box(rail, new Vector3(x, ROOF + 1.35f, -40f), new Vector3(0.12f, 0.2f, 20f));
            foreach (var (c, s) in new[] { (new Vector3(126f, ROOF + 0.7f, -40f), new Vector3(0.2f, 1.4f, 20f)), (new Vector3(142f, ROOF + 0.7f, -40f), new Vector3(0.2f, 1.4f, 20f)),
                                           (new Vector3(134f, ROOF + 0.7f, -50f), new Vector3(16f, 1.4f, 0.2f)), (new Vector3(134f, ROOF + 0.7f, -30f), new Vector3(16f, 1.4f, 0.2f)) })
                shell.Box(glassRoof, c, s);
            // parapets
            shell.Box(concreteWall, new Vector3(cx, ROOF + 0.6f, MZ1 - 0.2f), new Vector3(MX1 - MX0, 1.2f, 0.4f));
            shell.Box(concreteWall, new Vector3(MX1 - 0.2f, ROOF + 0.6f, (SU0 + MZ1) * 0.5f), new Vector3(0.4f, 1.2f, MZ1 - SU0));
            // roof plant
            for (int i = 0; i < 6; i++)
                CityKit.Prop(mallRoot, "exterior_aircon_unit", L(24f + i * 15f, ROOF + 0.2f, -22f), 180f, 1.4f, false);
        }

        void Balustrade(Vector3 a, Vector3 b, float[] gaps)
        {
            // glass panels with a steel handrail, broken where a bridge or escalator lands
            Vector3 d = b - a; float len = d.magnitude; Vector3 dir = d / len;
            for (float t = 0f; t < len - 0.1f; t += 1.5f)
            {
                var p = a + dir * (t + 0.75f);
                bool gap = false;
                if (gaps != null) for (int g = 0; g + 1 < gaps.Length; g += 2) if (p.x > gaps[g] && p.x < gaps[g + 1]) gap = true;
                if (gap) continue;
                var rot = Quaternion.LookRotation(dir);
                bool smashed = Chance(0.12f);
                if (!smashed) inner.Box(glassClear, p + Vector3.up * 0.55f, new Vector3(0.02f, 0.95f, 1.44f), rot);
                inner.Box(rail, p + Vector3.up * 1.08f, new Vector3(0.07f, 0.07f, 1.5f), rot);
                inner.Box(rail, a + dir * t + Vector3.up * 0.55f, new Vector3(0.05f, 1.1f, 0.05f));
                inner.Col(p + Vector3.up * 0.55f, new Vector3(0.1f, 1.1f, 1.5f), rot);
            }
        }

        // ------------------------------------------------------------------ outer walls and the two entrances
        void MallOuterWalls()
        {
            float H = ROOF + 1.2f;
            var panel = CityKit.Mat("concrete", new Color(0.82f, 0.8f, 0.76f));
            var brickBase = CityKit.Mat("brick3", new Color(0.7f, 0.62f, 0.55f));
            // north wall (Cambrian Way side) with the north entrance passage x 62..74
            WallX(MZ1, MX0, 62f, H, panel, true);
            WallX(MZ1, 74f, MX1, H, panel, true);
            shell.Solid(panel, new Vector3(68f, (5.2f + H) * 0.5f, MZ1 + 0.2f), new Vector3(12f, H - 5.2f, 0.4f));
            // west wall (High Street) with the main entrance across the mall street
            WallZ(MX0, MZ0, SU0, 4.6f, brickBase, true);
            WallZ(MX0, SU0, SU1, H, panel, true);
            WallZ(MX0, NU0, MZ1, H, panel, true);
            // east wall: the food court's glazed side
            WallZ(MX1, MZ0, SU0, 4.6f, panel, true);
            shell.Solid(panel, new Vector3(MX1 - 0.2f, 0.6f, (SU0 + MZ1) * 0.5f), new Vector3(0.4f, 0.9f, MZ1 - SU0));
            shell.Solid(panel, new Vector3(MX1 - 0.2f, (8.2f + H) * 0.5f, (SU0 + MZ1) * 0.5f), new Vector3(0.4f, H - 8.2f, MZ1 - SU0));
            shell.Box(glassClear, new Vector3(MX1 - 0.2f, 4.65f, (SU0 + MZ1) * 0.5f), new Vector3(0.04f, 7.1f, MZ1 - SU0));
            shell.Col(new Vector3(MX1 - 0.2f, 4.65f, (SU0 + MZ1) * 0.5f), new Vector3(0.3f, 7.1f, MZ1 - SU0));
            for (float z = SU0 + 4f; z < MZ1; z += 4f) shell.Box(rail, new Vector3(MX1 - 0.25f, 4.65f, z), new Vector3(0.15f, 7.1f, 0.15f));
            // south wall (back of house, single storey) with the goods-in doors and the security office's fire exit
            WallX(MZ0, MX0, MX1, 4.6f, brickBase, false, new[] { (42f, 1.1f, 2.1f), (96f, 4.2f, 3.8f), (106f, 4.2f, 3.8f) });
            // the back of house's east wall
            shell.Solid(brickBase, new Vector3(MX1 - 0.2f, 2.3f, (MZ0 + SU0) * 0.5f), new Vector3(0.4f, 4.6f, SU0 - MZ0));

            // west entrance: a two-storey glazed screen with doors, a canopy and the name
            float zc = (SU1 + NU0) * 0.5f, zw = NU0 - SU1;
            shell.Box(glassClear, new Vector3(MX0 + 0.2f, (2.8f + H) * 0.5f, zc), new Vector3(0.04f, H - 2.8f, zw));
            for (float z = SU1; z <= NU0 + 0.01f; z += 2f)
                shell.Box(rail, new Vector3(MX0 + 0.2f, H * 0.5f, z), new Vector3(0.18f, H, 0.12f));
            shell.Box(rail, new Vector3(MX0 + 0.2f, 2.8f, zc), new Vector3(0.22f, 0.2f, zw));
            // doors: most smashed through, two still standing
            for (int i = 0; i < 8; i++)
            {
                float z = SU1 + 1f + i * 2f;
                if (i == 2 || i == 5) { shell.Box(glassClear, new Vector3(MX0 + 0.2f, 1.4f, z), new Vector3(0.04f, 2.6f, 1.9f)); shell.Col(new Vector3(MX0 + 0.2f, 1.4f, z), new Vector3(0.2f, 2.6f, 1.9f)); }
            }
            // canopy
            shell.Box(rail, new Vector3(MX0 - 2.5f, 3.6f, zc), new Vector3(5f, 0.35f, zw + 2f));
            shell.Box(glassRoof, new Vector3(MX0 - 2.5f, 3.85f, zc), new Vector3(5f, 0.04f, zw + 2f));
            for (int s = -1; s <= 1; s += 2) shell.Solid(rail, new Vector3(MX0 - 4.6f, 1.8f, zc + s * (zw * 0.5f + 0.5f)), new Vector3(0.2f, 3.6f, 0.2f));
            // the name over the entrance on a dark sign board (so nobody reads it backwards from inside), letters unlit
            shell.Box(CityKit.Paint(new Color(0.18f, 0.19f, 0.2f), 0.5f), new Vector3(MX0 - 0.2f, 8.7f, zc), new Vector3(0.2f, 3.6f, 15f));
            CityKit.Text(signs, "TAWE GATE", L(MX0 - 0.35f, 9.3f, zc), Vector3.left, 2.2f, new Color(0.62f, 0.6f, 0.55f), "Sign_TaweGate_West");
            CityKit.Text(signs, "SHOPPING CENTRE", L(MX0 - 0.35f, 7.6f, zc), Vector3.left, 0.75f, new Color(0.55f, 0.53f, 0.48f));
            CityKit.Text(signs, "TAWE GATE", L(68f, 8.8f, MZ1 + 0.45f), Vector3.forward, 2.4f, new Color(0.62f, 0.6f, 0.55f), "Sign_TaweGate_North");
            // north entrance canopy and doors
            shell.Box(rail, new Vector3(68f, 4.6f, MZ1 + 2.2f), new Vector3(14f, 0.35f, 4.4f));
            shell.Box(glassClear, new Vector3(68f, 2.6f, MZ1 + 0.2f), new Vector3(12f, 5.2f, 0.04f));
            for (float x = 62f; x <= 74f; x += 2f) shell.Box(rail, new Vector3(x, 2.6f, MZ1 + 0.2f), new Vector3(0.12f, 5.2f, 0.18f));
            // posters and graffiti on the long blank north wall
            var poster = CityKit.Decal("poster", CityKit.FxTex("paper"), new Color(0.95f, 0.82f, 0.25f), 0.2f);
            for (int i = 0; i < 6; i++)
            {
                float x = 24f + i * 6.3f + R(-1f, 1f);
                if (x > 58f) x += 18f;
                inner.Quad(poster, new Vector3(x, 1.7f, MZ1 + 0.42f), Vector3.forward, Vector3.up, 0.6f, 0.85f);
                CityKit.Text(signs, "EVACUATE", L(x, 1.9f, MZ1 + 0.44f), Vector3.forward, 0.1f, new Color(0.05f, 0.05f, 0.05f));
                CityKit.Text(signs, "OWAIN SQ 6PM", L(x, 1.6f, MZ1 + 0.44f), Vector3.forward, 0.06f, new Color(0.08f, 0.05f, 0.05f));
            }
        }

        /// <summary>Outer wall along x at depth z (thickness 0.4 inwards from z). Openings: (centre x, width, height).</summary>
        void WallX(float z, float x0, float x1, float h, Material m, bool outerTop, (float c, float w, float h)[] openings = null)
        {
            float zc = z + (z > -58f ? -0.2f : 0.2f);
            float cur = x0;
            if (openings != null)
                foreach (var o in openings)
                {
                    shell.Solid(m, new Vector3((cur + o.c - o.w * 0.5f) * 0.5f, h * 0.5f, zc), new Vector3(o.c - o.w * 0.5f - cur, h, 0.4f));
                    shell.Solid(m, new Vector3(o.c, (o.h + h) * 0.5f, zc), new Vector3(o.w, h - o.h, 0.4f));
                    cur = o.c + o.w * 0.5f;
                }
            shell.Solid(m, new Vector3((cur + x1) * 0.5f, h * 0.5f, zc), new Vector3(x1 - cur, h, 0.4f));
        }

        void WallZ(float x, float z0, float z1, float h, Material m, bool outerTop)
        {
            float xc = x + (x < 83f ? 0.2f : -0.2f);
            shell.Solid(m, new Vector3(xc, h * 0.5f, (z0 + z1) * 0.5f), new Vector3(0.4f, h, z1 - z0));
        }

        // ------------------------------------------------------------------ shop units
        void MallUnits()
        {
            // ground floor north (front faces south into the mall street), ground floor south (faces north), then the same upstairs
            for (int level = 0; level < 2; level++)
            {
                float y = level == 0 ? 0.17f : F1 + 0.03f;
                float h = level == 0 ? CEIL0 - 0.17f : CEIL1 - F1 - 0.03f;
                float frontN = NU0;   // upstairs the fronts stand on the gallery's back edge, right above the ones below
                // north side: x 16..62 and 74..118 downstairs (the north entrance passage between), the full run upstairs
                var runsN = level == 0 ? new[] { (MX0, 62f, 4), (74f, UX1, 4) } : new[] { (MX0, UX1, 9) };
                foreach (var (x0, x1, n) in runsN)
                {
                    float w = (x1 - x0) / n;
                    for (int i = 0; i < n; i++)
                    {
                        float ux0 = x0 + i * w;
                        // frame: front-left corner as seen from the mall street, local -z towards the street (south)
                        inner.Frame(L(ux0, y, frontN), 0f);
                        Unit(w, MZ1 - frontN - 0.4f, h, level);
                        PartyWall(ux0, frontN, MZ1, y, h);
                    }
                    PartyWall(x1, frontN, MZ1, y, h);
                }
                {
                    int n = 9; float w = (UX1 - MX0) / n;
                    for (int i = 0; i < n; i++)
                    {
                        float ux0 = MX0 + i * w;
                        inner.Frame(L(ux0 + w, y, SU1), 180f);   // fronts face north
                        Unit(w, SU1 - SU0, h, level);
                        PartyWall(ux0, SU0, SU1, y, h);
                    }
                    PartyWall(UX1, SU0, SU1, y, h);
                }
                inner.ResetFrame();
            }
            // the north entrance passage: white walls either side
            for (int s = 0; s < 2; s++) inner.Solid(whiteWall, new Vector3(s == 0 ? 62.1f : 73.9f, CEIL0 * 0.5f, (NU0 + MZ1) * 0.5f), new Vector3(0.2f, CEIL0, MZ1 - NU0));
            // the back wall of the south units, with a service door into each unit
            for (float x = MX0; x < UX1 - 0.1f; x += (UX1 - MX0) / 9f)
            {
                float w = (UX1 - MX0) / 9f;
                inner.Solid(whiteWall, new Vector3(x + w * 0.25f, CEIL0 * 0.5f, SU0 + 0.1f), new Vector3(w * 0.5f, CEIL0, 0.2f));
                inner.Solid(whiteWall, new Vector3(x + w * 0.85f, CEIL0 * 0.5f, SU0 + 0.1f), new Vector3(w * 0.3f, CEIL0, 0.2f));
                inner.Solid(whiteWall, new Vector3(x + w * 0.6f, (2.2f + CEIL0) * 0.5f, SU0 + 0.1f), new Vector3(w * 0.2f, CEIL0 - 2.2f, 0.2f));
                inner.Box(CityKit.Paint(new Color(0.35f, 0.36f, 0.38f), 0.4f, 0.5f), new Vector3(x + w * 0.6f - w * 0.1f + 0.05f, 1.1f, SU0 + 0.55f), new Vector3(0.06f, 2.1f, w * 0.18f), Quaternion.Euler(0f, 70f, 0f));
            }
            // first-floor back walls
            inner.Solid(whiteWall, new Vector3((MX0 + UX1) * 0.5f, F1 + (CEIL1 - F1) * 0.5f, SU0 + 0.1f), new Vector3(UX1 - MX0, CEIL1 - F1, 0.2f));
        }

        void PartyWall(float x, float z0, float z1, float y, float h)
        {
            inner.ResetFrame();
            inner.Solid(whiteWall, new Vector3(x, y - 0.17f + (h + 0.17f) * 0.5f, (z0 + z1) * 0.5f), new Vector3(0.2f, h + 0.17f, z1 - z0));
        }

        /// <summary>One shop unit in the current frame (front-left corner at the origin, front facing -z).</summary>
        void Unit(float w, float d, float h, int level)
        {
            string name = MallNames[mallName++ % MallNames.Length];
            float fasciaY = Mathf.Min(h - 0.8f, 4.0f);
            var fascia = CityKit.Paint(Pick(FasciaColors), 0.55f);
            var b = inner;
            // bulkhead above the shopfront, the fascia, pilasters
            b.Solid(whiteWall, new Vector3(w * 0.5f, (fasciaY + 0.8f + h) * 0.5f, 0.1f), new Vector3(w, h - fasciaY - 0.8f, 0.2f));
            b.Box(fascia, new Vector3(w * 0.5f, fasciaY + 0.4f, -0.02f), new Vector3(w - 0.3f, 0.8f, 0.16f));
            CityKit.Text(signs, name, b.P(new Vector3(w * 0.5f, fasciaY + 0.4f, -0.12f)), b.D(Vector3.back), 0.36f, Chance(0.1f) ? new Color(1f, 0.85f, 0.6f) : new Color(0.46f, 0.44f, 0.4f));
            b.Box(whiteWall, new Vector3(0.2f, fasciaY * 0.5f, 0.05f), new Vector3(0.4f, fasciaY, 0.3f));
            b.Box(whiteWall, new Vector3(w - 0.2f, fasciaY * 0.5f, 0.05f), new Vector3(0.4f, fasciaY, 0.3f));
            float ow = w - 0.8f, ocx = w * 0.5f;
            var shutter = CityKit.Mat("shutter");
            b.Box(metalDark, new Vector3(ocx, fasciaY - 0.15f, 0.05f), new Vector3(ow, 0.3f, 0.3f));
            int state = level == 1 ? (Chance(0.7f) ? 0 : Chance(0.5f) ? 1 : 3) : (Chance(0.35f) ? 2 : Chance(0.45f) ? 0 : Chance(0.5f) ? 1 : 3);
            if (state == 0)
            {
                b.Box(shutter, new Vector3(ocx, (fasciaY - 0.3f) * 0.5f, 0.12f), new Vector3(ow, fasciaY - 0.3f, 0.04f));
                b.Col(new Vector3(ocx, fasciaY * 0.5f, 0.12f), new Vector3(ow, fasciaY, 0.2f));
                if (Chance(0.4f)) CityKit.Text(signs, Pick(new[] { "CLOSED", "LOOTERS WILL BE SHOT", "NO STOCK", "STAY OUT" }), b.P(new Vector3(ocx, 1.6f, 0.08f)), b.D(Vector3.back), 0.22f, new Color(0.75f, 0.06f, 0.05f));
                return;
            }
            if (state == 1 || state == 3)
            {
                if (state == 1)
                {
                    float sy = 1.6f;
                    b.Box(shutter, new Vector3(ocx, (fasciaY - 0.3f + sy) * 0.5f, 0.12f), new Vector3(ow, fasciaY - 0.3f - sy, 0.04f));
                }
                b.Quad(darkGlass, new Vector3(ocx, (fasciaY - 0.3f) * 0.5f, 0.2f), Vector3.back, Vector3.up, ow, fasciaY - 0.3f);
                for (float x = 0.4f + ow / 3f; x < w - 0.5f; x += ow / 3f) b.Box(metalDark, new Vector3(x, fasciaY * 0.5f, 0.18f), new Vector3(0.06f, fasciaY, 0.06f));
                b.Col(new Vector3(ocx, fasciaY * 0.5f, 0.2f), new Vector3(ow, fasciaY, 0.2f));
                return;
            }
            // smashed open: a looted shop with its stock all over the floor
            b.Solid(whiteWall, new Vector3(w * 0.5f, h * 0.5f, d - 0.5f), new Vector3(w - 0.25f, h, 0.2f));      // stock-room wall
            var floor = CityKit.Mat(Chance(0.5f) ? "wood" : "tilesFloor");
            b.Box(floor, new Vector3(w * 0.5f, 0.015f, (d - 0.6f) * 0.5f + 0.05f), new Vector3(w - 0.25f, 0.03f, d - 0.7f));
            // fittings: wall shelving down both sides, a till, racks, mannequins knocked flat
            var shelf = CityKit.Paint(new Color(0.85f, 0.85f, 0.83f), 0.35f);
            for (int s = 0; s < 2; s++)
            {
                float x = s == 0 ? 0.55f : w - 0.55f;
                b.Solid(shelf, new Vector3(x, 1.1f, d * 0.55f), new Vector3(0.5f, 2.2f, d - 4f));
                for (int g = 0; g < 8; g++)
                    b.Box(CityKit.Paint(Pick(Goods), 0.3f), new Vector3(x + (s == 0 ? 0.05f : -0.05f), 0.5f + Ri(0, 3) * 0.6f, R(3f, d - 2f)), new Vector3(0.35f, R(0.15f, 0.35f), R(0.25f, 0.5f)));
            }
            b.Solid(fascia, new Vector3(w * 0.5f + 1.5f, 0.5f, d - 3f), new Vector3(2.4f, 1f, 0.7f));
            for (int k = 0; k < 14; k++)
                b.Box(CityKit.Paint(Pick(Goods), 0.15f),
                    new Vector3(R(1f, w - 1f), 0.04f, R(0.8f, d - 1f)), new Vector3(R(0.3f, 0.7f), 0.04f, R(0.3f, 0.6f)), Quaternion.Euler(0f, R(0f, 180f), 0f));
            for (int k = 0; k < 2; k++)
            {
                // a toppled clothes rail
                var p = new Vector3(R(2f, w - 2f), 0.25f, R(2.5f, d - 3f));
                b.Box(steel, p, new Vector3(1.6f, 0.05f, 0.05f), Quaternion.Euler(0f, R(0f, 180f), 0f));
            }
            // shards on the floor where the glass came in
            var shard = CityKit.Glass(new Color(0.7f, 0.8f, 0.82f), 0.45f);
            for (int k = 0; k < 10; k++) b.Box(shard, new Vector3(R(0.5f, w - 0.5f), 0.03f, R(-1.5f, 1.2f)), new Vector3(R(0.05f, 0.25f), 0.01f, R(0.05f, 0.2f)), Quaternion.Euler(0f, R(0f, 180f), 0f));
            string table = name.Contains("CHEMIST") || name.Contains("HEALTH") || name.Contains("OPTIX") ? "lt_clinic" : name.Contains("SPORTS") || name.Contains("OUTDOOR") ? "lt_camp"
                : name.Contains("COFFEE") || name.Contains("BAKE") || name.Contains("SWEET") ? "lt_kitchen" : name.Contains("TECH") || name.Contains("GADGET") || name.Contains("PHONE") ? "lt_hardware" : "lt_store";
            Loot(mallRoot, b.P(new Vector3(w * 0.5f, 0.1f, d * 0.4f)), table, 0.75f);
            Loot(mallRoot, b.P(new Vector3(w * 0.5f + 1.5f, 1.05f, d - 3f)), table, 0.6f);
            Loot(mallRoot, b.P(new Vector3(0.6f, 1.25f, d * 0.6f)), table, 0.45f);
        }

        // ------------------------------------------------------------------ galleries, columns, escalators
        void MallGalleries()
        {
            inner.ResetFrame();
            var col = CityKit.Mat("renderWhite", new Color(0.88f, 0.87f, 0.84f));
            for (float x = MX0 + 11f; x < UX1; x += 11f)
                foreach (float z in new[] { VOID0 - 0.4f, VOID1 + 0.4f })
                {
                    inner.Cyl(col, new Vector3(x, 0.17f, z), new Vector3(x, ROOF, z), 0.32f, 16, false);
                    inner.Col(new Vector3(x, ROOF * 0.5f, z), new Vector3(0.64f, ROOF, 0.64f));
                }
            // first-floor gallery bulkheads (the fronts of the upper units are set back, the soffit above the gallery)
        }

        void MallEscalators()
        {
            inner.ResetFrame();
            var truss = CityKit.Paint(new Color(0.62f, 0.63f, 0.64f), 0.6f, 0.9f);
            var step = CityKit.Paint(new Color(0.2f, 0.21f, 0.22f), 0.5f, 0.9f);
            float rise = F1 - 0.17f, run = rise / Mathf.Tan(30f * Mathf.Deg2Rad);
            float xTop = 92f, xBot = xTop + run;
            foreach (float zc in new[] { -41.6f, -38.4f })
            {
                float len = Mathf.Sqrt(run * run + rise * rise);
                var mid = new Vector3((xTop + xBot) * 0.5f, 0.17f + rise * 0.5f, zc);
                var rot = Quaternion.Euler(0f, 0f, -30f);   // rises towards -x (a positive turn about z lifts +x)
                inner.Box(truss, mid - new Vector3(0f, 0.55f, 0f), new Vector3(len, 0.9f, 1.5f), rot);
                // steps
                int n = Mathf.RoundToInt(rise / 0.2f);
                for (int i = 0; i < n; i++)
                {
                    float t = (i + 0.5f) / n;
                    var p = new Vector3(xBot - run * t, 0.17f + rise * t, zc);
                    inner.Box(step, p, new Vector3(run / n + 0.02f, 0.2f, 1.05f));
                }
                inner.Box(step, new Vector3(xBot + 1f, 0.2f, zc), new Vector3(2f, 0.06f, 1.1f));
                inner.Box(step, new Vector3(xTop - 1f, F1 + 0.04f, zc), new Vector3(2f, 0.06f, 1.1f));
                // walkable: a ramp collider under the steps
                inner.Col(mid + new Vector3(0f, -0.08f, 0f), new Vector3(len, 0.2f, 1.1f), rot);
                // glass sides and black handrails
                for (int s = -1; s <= 1; s += 2)
                {
                    inner.Box(glassClear, mid + new Vector3(0f, 0.55f, s * 0.62f), new Vector3(len - 0.5f, 0.85f, 0.03f), rot);
                    inner.Box(rail, mid + new Vector3(0f, 1.02f, s * 0.62f), new Vector3(len + 0.4f, 0.1f, 0.12f), rot);
                    inner.Col(mid + new Vector3(0f, 0.55f, s * 0.66f), new Vector3(len, 1.1f, 0.08f), rot);
                }
            }
            // the fire alarm panel at the foot of the escalators: the crescendo
            var alarmRoot = Node(mallRoot, "Crescendo_FireAlarm");
            alarmRoot.position = L(xBot + 3.2f, 0.17f, VOID0 - 0.75f);
            CityKit.Prop(alarmRoot, "fire_alarm", L(xBot + 3.2f, 1.3f, VOID0 - 1.05f), 0f, 2.2f, false);
            inner.Box(CityKit.Paint(new Color(0.55f, 0.06f, 0.05f), 0.5f), new Vector3(xBot + 3.2f, 1.4f, VOID0 - 0.95f), new Vector3(0.7f, 0.9f, 0.2f));
            inner.Cyl(CityKit.Paint(new Color(0.6f, 0.62f, 0.64f), 0.5f, 1f), new Vector3(xBot + 3.2f, 0.17f, VOID0 - 0.75f), new Vector3(xBot + 3.2f, 2.0f, VOID0 - 0.75f), 0.08f, 10);
            CityKit.Text(signs, "FIRE ALARM - BREAK GLASS", L(xBot + 3.2f, 2.05f, VOID0 - 0.82f), Vector3.forward, 0.12f, new Color(0.95f, 0.92f, 0.88f));
            // red sounder/beacons round the mall: what goes off with it
            var beaconMat = CityKit.Glow(new Color(1f, 0.08f, 0.04f), 2.5f);
            for (float x = 25f; x < UX1; x += 22f)
                foreach (float z in new[] { VOID0 - 3.6f, VOID1 + 3.6f })
                    inner.Box(beaconMat, new Vector3(x, CEIL0 - 0.25f, z), new Vector3(0.25f, 0.25f, 0.25f));
        }

        // ------------------------------------------------------------------ food court
        void FoodCourt()
        {
            inner.ResetFrame();
            var kioskNames = new[] { "TATWS", "PIZZA TAWE", "CURRY HOUSE", "FISH BAR", "BURGER SHACK", "NOODLE BAR" };
            // kiosks along the east and south walls
            for (int i = 0; i < 6; i++)
            {
                // four along the east wall facing west, two along the south wall facing north
                bool east = i < 4;
                Vector3 front; float yaw;
                if (east) { front = L(MX1 - 6.5f, 0.17f, -18f - i * 11f); yaw = 90f; }
                else { front = L(132f + (i - 4) * 10f, 0.17f, SU0 + 6.5f); yaw = 180f; }
                inner.Frame(front, yaw);
                Kiosk(kioskNames[i], i);
            }
            inner.ResetFrame();
            // tables and chairs, half of them knocked over
            for (int i = 0; i < 12; i++)
            {
                float x = 123f + (i % 4) * 4.6f + R(-0.6f, 0.6f), z = -24f - (i / 4) * 9f + R(-1f, 1f);
                bool over = Chance(0.35f);
                CityKit.Prop(mallRoot, "outdoor_table_chair_set_01", L(x, 0.18f, z), R(0f, 360f), 1f, true, over ? new Vector3(R(-80f, 80f), 0f, R(-10f, 10f)) : (Vector3?)null);
            }
            // the burning kiosk: the only warm light in the building
            CityKit.Fire(fxRoot, L(MX1 - 3.5f, 0.6f, -56f), 1.1f, true, 0.6f, 77);
            var scorch = CityKit.Decal("scorch", CityKit.FxTex("scorch"), Color.white, 0.1f);
            inner.Quad(scorch, new Vector3(MX1 - 7.5f, 0.2f, -55f), Vector3.up, Vector3.forward, 6f, 6f);
            inner.Quad(scorch, new Vector3(MX1 - 3.5f, ROOF - 0.3f, -55f), Vector3.down, Vector3.forward, 9f, 9f);
            Loot(mallRoot, L(130f, 0.2f, -45f), "lt_kitchen", 0.6f);
            Loot(mallRoot, L(140f, 0.2f, -30f), "lt_kitchen", 0.6f);
            CityKit.Text(signs, "FOOD COURT", L(UX1 + 0.2f, 8.5f, -40f), Vector3.left, 0.9f, new Color(0.95f, 0.85f, 0.6f));
        }

        void Kiosk(string name, int i)
        {
            var b = inner;
            var body = CityKit.Paint(Pick(FasciaColors), 0.5f);
            float w = 9f, d = 6f, h = 3.4f;
            b.Solid(CityKit.Mat("tilesWhite"), new Vector3(w * 0.5f, 0.55f, 0.4f), new Vector3(w - 0.6f, 1.1f, 0.8f));               // counter
            b.Box(CityKit.Paint(new Color(0.6f, 0.62f, 0.63f), 0.6f, 0.9f), new Vector3(w * 0.5f, 1.12f, 0.4f), new Vector3(w - 0.5f, 0.05f, 0.9f));
            b.Solid(body, new Vector3(0.1f, h * 0.5f, d * 0.5f), new Vector3(0.2f, h, d));
            b.Solid(body, new Vector3(w - 0.1f, h * 0.5f, d * 0.5f), new Vector3(0.2f, h, d));
            b.Box(body, new Vector3(w * 0.5f, h + 0.45f, 0f), new Vector3(w, 0.9f, 0.25f));
            CityKit.Text(signs, name, b.P(new Vector3(w * 0.5f, h + 0.45f, -0.15f)), b.D(Vector3.back), 0.48f, new Color(0.5f, 0.47f, 0.42f));
            // dead menu boards, one still lit on the emergency circuit
            b.Quad(i == 2 ? CityKit.Glow(new Color(0.9f, 0.75f, 0.5f), 1.2f) : darkGlass, new Vector3(w * 0.5f, 2.6f, d - 0.25f), Vector3.back, Vector3.up, w - 1.5f, 1.1f);
            b.Solid(CityKit.Paint(new Color(0.65f, 0.66f, 0.67f), 0.55f, 0.9f), new Vector3(w * 0.5f, 0.45f, d - 0.6f), new Vector3(w - 0.8f, 0.9f, 0.9f));
            var lc = BuildKit.Container(bc, new GameObject("KioskFridge").gameObject, "lt_kitchen", "Kiosk Fridge", 1, 2);
            lc.transform.SetParent(mallRoot, false);
            lc.transform.position = b.P(new Vector3(w * 0.25f, 0.9f, d - 0.6f));
            var bx = lc.GetComponent<BoxCollider>(); if (bx) bx.size = new Vector3(1.6f, 1.8f, 0.9f);
        }

        // ------------------------------------------------------------------ back of house: corridor, toilets, security office, plant, goods-in
        void BackOfHouse()
        {
            inner.ResetFrame();
            var corridorWall = CityKit.Mat("renderGrey", new Color(0.78f, 0.8f, 0.78f));
            float zc = (SC0 + SU0) * 0.5f, ch = 3.4f;
            inner.Box(ceilingMat, new Vector3((MX0 + MX1) * 0.5f, ch, zc), new Vector3(MX1 - MX0, 0.05f, SU0 - SC0), null, true, false);
            // pipes and a cable tray along the corridor ceiling
            inner.Cyl(CityKit.Mat("rust"), new Vector3(MX0, ch - 0.3f, SC0 + 0.5f), new Vector3(MX1, ch - 0.3f, SC0 + 0.5f), 0.12f, 10, false);
            inner.Cyl(CityKit.Paint(new Color(0.55f, 0.12f, 0.1f), 0.4f), new Vector3(MX0, ch - 0.25f, SC0 + 0.85f), new Vector3(MX1, ch - 0.25f, SC0 + 0.85f), 0.08f, 8, false);
            inner.Box(steel, new Vector3((MX0 + MX1) * 0.5f, ch - 0.2f, SU0 - 0.6f), new Vector3(MX1 - MX0, 0.06f, 0.4f));
            // strip lights: a few still on the emergency circuit
            var tubeOn = CityKit.Glow(new Color(0.85f, 0.95f, 1f), 2.4f);
            for (float x = MX0 + 6f; x < MX1; x += 8f)
                inner.Box(Chance(0.3f) ? tubeOn : CityKit.Paint(new Color(0.7f, 0.7f, 0.7f), 0.5f), new Vector3(x, ch - 0.05f, zc), new Vector3(1.5f, 0.06f, 0.2f));
            // the corridor's south wall, with doors into each room
            // (the security office was 18 x 16 m in the fourth build's photo, a cavern: now 12 x 10 m with a store beside it)
            var rooms = new[] { (MX0, 26f, "GENTS"), (26f, 34f, "LADIES"), (34f, 46f, "SECURITY"), (46f, 52f, "STORE"), (52f, 90f, "PLANT ROOM"), (90f, 118f, "GOODS IN"), (118f, MX1, "STORES") };
            foreach (var (x0, x1, label) in rooms)
            {
                float door = x0 + 2.2f;
                inner.Solid(corridorWall, new Vector3((x0 + door - 0.6f) * 0.5f, ch * 0.5f, SC0 - 0.1f), new Vector3(door - 0.6f - x0, ch, 0.2f));
                inner.Solid(corridorWall, new Vector3((door + 0.6f + x1) * 0.5f, ch * 0.5f, SC0 - 0.1f), new Vector3(x1 - door - 0.6f, ch, 0.2f));
                inner.Solid(corridorWall, new Vector3(door, (2.2f + ch) * 0.5f, SC0 - 0.1f), new Vector3(1.2f, ch - 2.2f, 0.2f));
                CityKit.Text(signs, label, L(door, 2.5f, SC0 + 0.02f), Vector3.forward, 0.14f, new Color(0.1f, 0.1f, 0.12f));
                inner.Solid(corridorWall, new Vector3(x1, 2.1f, (MZ0 + SC0) * 0.5f), new Vector3(0.2f, 4.2f, SC0 - MZ0));
            }
            // fire exit signs
            var exit = CityKit.Glow(new Color(0.1f, 1f, 0.35f), 2.2f);
            foreach (float x in new[] { 30f, 70f, 110f }) inner.Box(exit, new Vector3(x, ch - 0.35f, zc), new Vector3(0.6f, 0.22f, 0.04f));
            foreach (float x in new[] { 40f, 80f }) inner.Box(exit, new Vector3(x, CEIL0 - 0.4f, VOID0 - 2f), new Vector3(0.6f, 0.22f, 0.04f));

            // ---- toilets: white tiles, cubicles, basins
            var tiles = CityKit.Mat("tilesWhite");
            foreach (var (x0, x1) in new[] { (MX0, 26f), (26f, 34f) })
            {
                inner.Box(tiles, new Vector3((x0 + x1) * 0.5f, 1.2f, MZ0 + 0.45f), new Vector3(x1 - x0 - 0.4f, 2.4f, 0.05f));
                for (float x = x0 + 1f; x < x1 - 1f; x += 1.6f)
                {
                    inner.Solid(CityKit.Paint(new Color(0.35f, 0.45f, 0.5f), 0.4f), new Vector3(x + 0.8f, 1.05f, MZ0 + 2f), new Vector3(0.05f, 1.9f, 3.2f));
                    inner.Box(CityKit.Paint(new Color(0.9f, 0.9f, 0.88f), 0.7f), new Vector3(x, 0.45f, MZ0 + 0.9f), new Vector3(0.45f, 0.5f, 0.6f));
                }
                for (float x = x0 + 1.2f; x < x1 - 1f; x += 1.4f)
                    inner.Box(CityKit.Paint(new Color(0.9f, 0.9f, 0.88f), 0.7f), new Vector3(x, 0.85f, SC0 - 0.55f), new Vector3(0.55f, 0.2f, 0.45f));
                inner.Quad(darkGlass, new Vector3((x0 + x1) * 0.5f, 1.7f, SC0 - 0.22f), Vector3.back, Vector3.up, x1 - x0 - 1.5f, 0.9f);
            }

            // ---- the security office: the safehouse
            float sx0 = 34f, sx1 = 46f, sz0 = -80f;      // 12 x 10 m, door from the corridor at x 36.2
            inner.Solid(corridorWall, new Vector3((sx0 + sx1) * 0.5f, 2.1f, sz0), new Vector3(sx1 - sx0, 4.2f, 0.2f));
            inner.Box(CityKit.Mat("tilesFloor", new Color(0.62f, 0.64f, 0.66f)), new Vector3((sx0 + sx1) * 0.5f, 0.19f, (sz0 + SC0) * 0.5f), new Vector3(sx1 - sx0 - 0.3f, 0.02f, SC0 - sz0 - 0.3f));
            inner.Box(CityKit.Mat("ceiling"), new Vector3((sx0 + sx1) * 0.5f, 2.9f, (sz0 + SC0) * 0.5f), new Vector3(sx1 - sx0 - 0.2f, 0.05f, SC0 - sz0 - 0.2f), null, true, false);   // a lower office ceiling
            var safe = Node(mallRoot, "Safehouse_SecurityOffice");
            safe.position = L(40f, 0.2f, -75f);
            var marker = new GameObject("SafehouseSpawn");
            marker.transform.SetParent(safe, false);
            marker.transform.position = L(38f, 0.2f, -72f);
            marker.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            marker.AddComponent<SpawnMarker>();
            // CCTV wall: a desk, a bank of monitors (two still showing the empty mall), the office chair
            CityKit.Prop(safe, "metal_office_desk", L(40f, 0.2f, -78.6f), 0f);
            for (int i = 0; i < 6; i++)
            {
                float x = 38.4f + (i % 3) * 1.6f, y = 1.35f + (i / 3) * 0.75f;
                inner.Box(CityKit.Paint(new Color(0.17f, 0.17f, 0.17f), 0.4f), new Vector3(x, y, sz0 + 0.45f), new Vector3(1.45f, 0.7f, 0.35f));
                inner.Quad(i == 1 || i == 3 ? CityKit.Glow(new Color(0.55f, 0.75f, 0.9f), 1.6f) : darkGlass, new Vector3(x, y, sz0 + 0.64f), Vector3.forward, Vector3.up, 1.3f, 0.56f);
            }
            CityKit.Prop(safe, "Television_01", L(44.2f, 1.0f, -78.8f), 180f, 1f, false);
            // lockers (searchable) along the east wall, a camp bed, supplies someone stacked here
            for (int i = 0; i < 4; i++)
            {
                float lz = -78.6f + i * 0.9f;
                var locker = new GameObject("Locker");
                locker.transform.SetParent(safe, false);
                locker.transform.position = L(sx1 - 1.1f, 0.2f, lz);
                var lockerMat = CityKit.Paint(new Color(0.32f, 0.36f, 0.4f), 0.45f, 0.6f);
                inner.Box(lockerMat, new Vector3(sx1 - 0.9f, 1.15f, lz), new Vector3(0.55f, 1.9f, 0.85f));
                inner.Box(metalDark, new Vector3(sx1 - 1.2f, 1.3f, lz + 0.3f), new Vector3(0.03f, 0.2f, 0.04f));
                var lc = BuildKit.Container(bc, locker, i == 0 ? "lt_police" : i == 3 ? "lt_clinic" : "lt_store", "Staff Locker", 1, 2, null, 0.2f);
                var box = locker.GetComponent<BoxCollider>(); box.center = new Vector3(0.2f, 0.95f, 0f); box.size = new Vector3(0.55f, 1.9f, 0.85f);
            }
            inner.Solid(CityKit.Paint(new Color(0.25f, 0.3f, 0.22f), 0.2f), new Vector3(35.2f, 0.45f, -75f), new Vector3(0.8f, 0.3f, 2f));
            inner.Box(CityKit.Paint(new Color(0.5f, 0.45f, 0.35f), 0.15f), new Vector3(35.2f, 0.65f, -75.7f), new Vector3(0.6f, 0.12f, 0.4f));
            CityKit.Prop(safe, "medical_box", L(39f, 0.98f, -78.4f), 20f, 1f, false);
            CityKit.Prop(safe, "korean_fire_extinguisher_01", L(34.6f, 0.2f, -71f), 0f);
            for (int i = 0; i < 5; i++) CityKit.Prop(safe, "cardboard_box_01", L(35f + i * 0.7f, 0.2f + (i == 4 ? 0.5f : 0f), -79.2f + (i == 4 ? 0.1f : 0f)), R(-15f, 15f), 1f, true);
            Loot(safe, L(41f, 1.0f, -78.6f), "lt_police", 0.9f);
            Loot(safe, L(36f, 0.25f, -78f), "lt_kitchen", 0.9f);
            Loot(safe, L(35.4f, 0.65f, -75f), "lt_clinic", 0.8f);
            // the only steady warm light in the centre (2700-3000 K practical, the bible's safe-room light) and the monitors
            var lamp = CityKit.Point(lightsRoot, L(40f, 2.5f, -75f), new Color(1f, 0.72f, 0.45f), 10f, 8f, true, "SafehouseLight");
            inner.Box(CityKit.Glow(new Color(1f, 0.8f, 0.55f), 3f), new Vector3(40f, 2.86f, -75f), new Vector3(1.2f, 0.05f, 0.3f));
            ChalkCross(inner, new Vector3(37.6f, 1.7f, SC0 + 0.03f), Vector3.forward);
            // a steel door, propped open into the corridor; the fire exit to the yard is shut and barred
            inner.Box(CityKit.Paint(new Color(0.3f, 0.33f, 0.35f), 0.4f, 0.6f), new Vector3(35.5f, 1.25f, SC0 - 0.75f), new Vector3(0.06f, 2.1f, 1.1f), Quaternion.Euler(0f, 25f, 0f));
            inner.Solid(CityKit.Paint(new Color(0.3f, 0.33f, 0.35f), 0.4f, 0.6f), new Vector3(42f, 1.25f, MZ0 + 0.25f), new Vector3(1.1f, 2.1f, 0.08f));
            inner.Box(CityKit.Mat("planks"), new Vector3(42f, 1.2f, MZ0 + 0.35f), new Vector3(1.6f, 0.18f, 0.06f), Quaternion.Euler(0f, 0f, 12f));
            CityKit.Text(signs, "SECURITY - STAFF ONLY", L(36f, 2.6f, SC0 + 0.02f), Vector3.forward, 0.12f, new Color(0.05f, 0.05f, 0.05f));

            // ---- plant room: boilers, a generator, ducts
            for (int i = 0; i < 3; i++)
            {
                var p = new Vector3(58f + i * 7f, 0.2f, -90f);
                inner.Cyl(CityKit.Paint(new Color(0.55f, 0.18f, 0.12f), 0.4f, 0.4f), p + new Vector3(0, 0.1f, 0), p + new Vector3(0, 2.6f, 0), 1.1f, 16);
                inner.Col(p + new Vector3(0, 1.3f, 0), new Vector3(2.2f, 2.6f, 2.2f));
            }
            inner.Solid(CityKit.Paint(new Color(0.75f, 0.6f, 0.12f), 0.45f, 0.5f), new Vector3(80f, 1.1f, -88f), new Vector3(5f, 2f, 2f));
            CityKit.Text(signs, "STANDBY GENERATOR", L(80f, 1.6f, -86.95f), Vector3.forward, 0.18f, new Color(0.05f, 0.05f, 0.05f));
            inner.Box(steel, new Vector3(70f, 3.2f, -80f), new Vector3(36f, 0.6f, 0.9f));
            // ---- goods in: cages, pallets, the dock shutters (one open onto the yard)
            for (int i = 0; i < 6; i++)
                inner.Solid(CityKit.Paint(new Color(0.55f, 0.56f, 0.57f), 0.5f, 0.9f), new Vector3(93f + i * 1.1f, 0.95f, -74f), new Vector3(0.9f, 1.6f, 0.75f));
            var shutter = CityKit.Mat("shutter");
            inner.Solid(shutter, new Vector3(106f, 2.1f, MZ0 + 0.35f), new Vector3(4.2f, 3.8f, 0.05f));
            inner.Box(shutter, new Vector3(96f, 3.6f, MZ0 + 0.35f), new Vector3(4.2f, 0.8f, 0.05f));
            Loot(mallRoot, L(100f, 0.2f, -80f), "lt_store", 0.6f);
            Loot(mallRoot, L(110f, 0.2f, -85f), "lt_hardware", 0.6f);
        }

        // ------------------------------------------------------------------ the loading yard
        void LoadingYard()
        {
            var yard = Batch(115f, -128f);
            float x0 = 86f, x1 = 156f, z0 = -154f, z1 = MZ0;
            yard.Solid(CityKit.Mat("concretePave"), new Vector3((x0 + x1) * 0.5f, 0.0f, (z0 + z1) * 0.5f), new Vector3(x1 - x0, 0.36f, z1 - z0));
            // dock buffers and hazard stripes
            foreach (float x in new[] { 96f, 106f })
                for (int s = -1; s <= 1; s += 2)
                    yard.Box(CityKit.Paint(new Color(0.08f, 0.08f, 0.08f), 0.2f), new Vector3(x + s * 2.4f, 1.0f, MZ0 - 0.15f), new Vector3(0.3f, 0.5f, 0.3f));
            for (int i = 0; i < 10; i++)
                yard.Box(i % 2 == 0 ? yellowPaint : dark, new Vector3(91f + i * 2.6f, 0.19f, MZ0 - 6f), new Vector3(1.3f, 0.02f, 0.25f));
            // a lorry backed into bay 1, its box doors open
            Lorry(yard, L(96f, 0.18f, -107f), 0f);
            // skips, pallets, a hand truck, a cage on its side
            yard.Solid(CityKit.Paint(new Color(0.75f, 0.55f, 0.1f), 0.35f, 0.4f), new Vector3(130f, 0.9f, -110f), new Vector3(2f, 1.6f, 3.8f));
            yard.Solid(CityKit.Paint(new Color(0.15f, 0.3f, 0.6f), 0.35f, 0.4f), new Vector3(140f, 0.9f, -110f), new Vector3(2f, 1.6f, 3.8f));
            for (int i = 0; i < 5; i++)
                yard.Solid(CityKit.Mat("planks"), new Vector3(120f + R(-2f, 2f), 0.25f + i * 0.15f, -140f), new Vector3(1.2f, 0.14f, 1.0f), Quaternion.Euler(0, R(-10f, 10f), 0));
            CityKit.Prop(mallRoot, "hand_truck", L(110f, 0.18f, -104f), 30f);
            // the yard's fence and gate onto Picton Street
            var fence = CityKit.Paint(new Color(0.18f, 0.3f, 0.2f), 0.4f, 0.6f);
            for (float x = x0; x < x1; x += 2.5f)
            {
                if (x > 112f && x < 126f) continue;   // the gate, rammed open
                yard.Box(fence, new Vector3(x, 1.2f, z0 + 0.3f), new Vector3(0.08f, 2.4f, 0.08f));
                for (float y = 0.3f; y < 2.4f; y += 0.12f) yard.Box(fence, new Vector3(x + 1.25f, y, z0 + 0.3f), new Vector3(2.5f, 0.02f, 0.02f));
                yard.Col(new Vector3(x + 1.25f, 1.2f, z0 + 0.3f), new Vector3(2.5f, 2.4f, 0.2f));
            }
            yard.Box(fence, new Vector3(117f, 1.1f, z0 + 3.5f), new Vector3(5f, 2.2f, 0.06f), Quaternion.Euler(0f, 60f, 0f));
            // a security light still on over the dock
            yard.Box(CityKit.Glow(new Color(1f, 0.9f, 0.75f), 4f), new Vector3(101f, 4.3f, MZ0 - 0.4f), new Vector3(0.5f, 0.2f, 0.3f));
            CityKit.Spot(lightsRoot, L(101f, 4.3f, MZ0 - 0.6f), L(105f, 0f, -118f), new Color(1f, 0.88f, 0.72f), 32f, 75f, 90f, false);
            yard.Flush(mallRoot, "LoadingYard");
            Loot(mallRoot, L(98f, 1.5f, -114f), "lt_store", 0.7f);
            Loot(mallRoot, L(135f, 0.3f, -120f), "lt_hardware", 0.5f);
        }

        void Lorry(MeshBatch b, Vector3 pos, float yaw)
        {
            b.Frame(pos, yaw);
            var cab = CityKit.Paint(new Color(0.75f, 0.75f, 0.73f), 0.55f, 0.3f);
            var box = CityKit.Paint(new Color(0.85f, 0.85f, 0.82f), 0.35f);
            b.Solid(box, new Vector3(0f, 2.3f, 2f), new Vector3(2.5f, 2.9f, 8f));
            b.Solid(cab, new Vector3(0f, 1.8f, -3.3f), new Vector3(2.45f, 2.6f, 2.2f));
            b.Quad(darkGlass, new Vector3(0f, 2.3f, -4.42f), Vector3.back, Vector3.up, 2.1f, 1.0f);
            b.Box(dark, new Vector3(0f, 0.75f, -0.5f), new Vector3(2.2f, 0.4f, 11f));
            foreach (float z in new[] { -3.3f, 3f, 4.4f })
                for (int s = -1; s <= 1; s += 2) b.Cyl(dark, new Vector3(s * 1.05f, 0.5f, z), new Vector3(s * 1.3f, 0.5f, z), 0.5f, 14);
            CityKit.Text(signs, "FRESH FOODS DIRECT", b.P(new Vector3(1.27f, 2.6f, 2f)), b.D(Vector3.right), 0.45f, new Color(0.15f, 0.35f, 0.2f));
            b.ResetFrame();
        }

        // ------------------------------------------------------------------ dressing inside and in front of the centre
        void MallDressing()
        {
            inner.ResetFrame();
            var blood = CityKit.Decal("blood", CityKit.FxTex("blood"), Color.white, 0.75f);
            var trail = CityKit.Decal("trail", CityKit.FxTex("trail"), Color.white, 0.7f);
            var planter = CityKit.Mat("concrete", new Color(0.7f, 0.68f, 0.64f));
            foreach (float x in new[] { 30f, 56f, 76f, 112f })
            {
                inner.Solid(planter, new Vector3(x, 0.6f, -40f), new Vector3(3f, 0.9f, 3f));
                inner.Box(CityKit.Paint(new Color(0.12f, 0.1f, 0.08f), 0.1f), new Vector3(x, 1.06f, -40f), new Vector3(2.7f, 0.04f, 2.7f));
                CityKit.Prop(mallRoot, "modular_street_seating", L(x + 4.5f, 0.17f, -40f), 90f);
            }
            for (int i = 0; i < 4; i++) CityKit.Prop(mallRoot, "metal_trash_can", L(22f + i * 26f, 0.17f, -46.8f), R(0f, 360f));
            CityKit.Prop(mallRoot, "WetFloorSign_01", L(56f, 0.17f, -36f), 30f, 1f, false);
            // what happened here: luggage, a wheelchair, a blood trail from the entrance to the escalators
            CityKit.Prop(mallRoot, "vintage_suitcase", L(36f, 0.17f, -42.5f), 70f);
            CityKit.Prop(mallRoot, "vintage_suitcase", L(64f, 0.17f, -35f), 10f, 1f, true, new Vector3(0f, 0f, 90f));
            CityKit.Prop(mallRoot, "wheelchair_01", L(78f, 0.17f, -45f), 140f);
            for (int i = 0; i < 9; i++)
                inner.Quad(trail, new Vector3(30f + i * 7f, 0.185f, -41f + Mathf.Sin(i * 0.8f) * 1.5f), Vector3.up, Vector3.right, 1.2f, 7.5f);
            for (int i = 0; i < 10; i++)
                inner.Quad(blood, new Vector3(R(20f, 115f), 0.188f, R(-47f, -33f)), Vector3.up, Quaternion.Euler(0, R(0, 360), 0) * Vector3.forward, R(1f, 2.4f), R(1f, 2.4f));
            // bodies under sheets
            for (int i = 0; i < 4; i++) BodyUnderSheet(inner, new Vector3(R(24f, 110f), 0.17f, i % 2 == 0 ? -46f : -34f), R(0f, 180f));
            // mall lighting: dead, apart from a couple of fluorescent bays and the daylight through the roof
            var panelOn = CityKit.Glow(new Color(0.85f, 0.92f, 1f), 2.6f);
            var panelOff = CityKit.Paint(new Color(0.75f, 0.75f, 0.74f), 0.4f);
            for (float x = 22f; x < UX1; x += 6f)
                foreach (float z in new[] { -34f, -46f })
                    inner.Box(Chance(0.3f) ? panelOn : panelOff, new Vector3(x, CEIL0 - 0.04f, z), new Vector3(1.2f, 0.04f, 0.6f));
            // the art bible's city interior: half-dead 5000 K emergency bulkheads, green exits, shop lights dead
            var flick = CityKit.Point(lightsRoot, L(100f, 4.8f, -46f), new Color(1f, 0.894f, 0.808f), 14f, 16f, false, "MallBulkheadFlicker");
            CityKit.Flicker(flick, 0.9f, 0.5f, 12);
            CityKit.Point(lightsRoot, L(52f, 4.8f, -34f), new Color(1f, 0.894f, 0.808f), 12f, 10f, false, "MallBulkhead");
            // fluorescent tubes in the entrance canopy and lobby: two still on, one dying (the flicker light)
            var tube = CityKit.Glow(new Color(0.88f, 0.95f, 1f), 4f);
            var tubeDead = CityKit.Paint(new Color(0.75f, 0.76f, 0.76f), 0.5f);
            for (int k = 0; k < 6; k++)
            {
                float tz = -46f + k * 2.6f;
                inner.Box(k == 1 || k == 4 ? tube : tubeDead, new Vector3(MX0 - 2.5f, 3.4f, tz), new Vector3(2.4f, 0.07f, 0.12f));
                inner.Box(k == 2 ? tube : tubeDead, new Vector3(MX0 + 4f, CEIL0 - 0.06f, tz), new Vector3(2.4f, 0.07f, 0.12f));
            }
            inner.Quad(CityKit.LightPool(new Color(0.85f, 0.93f, 1f), 0.6f), new Vector3(MX0 - 2.5f, 0.2f, -40f), Vector3.up, Vector3.forward, 8f, 18f);
            var entranceFlicker = CityKit.Point(lightsRoot, L(MX0 + 3f, 4.6f, -40f), new Color(0.85f, 0.93f, 1f), 16f, 22f, false, "MallEntranceTubes");
            CityKit.Flicker(entranceFlicker, 1f, 2.2f, 33);
            // a van rammed through the west entrance screen
            PlaceCar("Car_W124_3_Wreck", L(MX0 + 1.5f, 0.17f, -40.5f), 100f, mallRoot);
            for (int k = 0; k < 30; k++)
                inner.Box(CityKit.Glass(new Color(0.7f, 0.8f, 0.82f), 0.45f), new Vector3(MX0 + R(-6f, 6f), 0.19f, R(-47f, -33f)), new Vector3(R(0.05f, 0.3f), 0.01f, R(0.05f, 0.25f)), Quaternion.Euler(0f, R(0f, 180f), 0f));
            // the forecourt on High Street: bollards, planters, a bus shelter's worth of posters
            inner.ResetFrame();
            for (float z = -95f; z <= -20f; z += 3f)
            {
                if (z > -49f && z < -31f) continue;
                inner.Solid(metalDark, new Vector3(MX0 - 6f, 0.6f, z), new Vector3(0.2f, 0.9f, 0.2f));
            }
        }

        void BodyUnderSheet(MeshBatch b, Vector3 p, float yaw)
        {
            var sheet = CityKit.Paint(new Color(0.78f, 0.78f, 0.76f), 0.15f);
            var rot = Quaternion.Euler(0f, yaw, 0f);
            b.Box(sheet, p + rot * new Vector3(0f, 0.14f, 0f), new Vector3(0.62f, 0.24f, 1.85f), rot);
            b.Box(sheet, p + rot * new Vector3(0f, 0.2f, 0.72f), new Vector3(0.36f, 0.22f, 0.3f), rot);
            b.Box(sheet, p + rot * new Vector3(0f, 0.04f, 0f), new Vector3(0.9f, 0.06f, 2.05f), rot);
            var blood = CityKit.Decal("blood", CityKit.FxTex("blood"), Color.white, 0.75f);
            b.Quad(blood, p + rot * new Vector3(0.2f, 0.025f, 0.6f), Vector3.up, rot * Vector3.forward, 1.6f, 1.6f);
        }
    }
}
