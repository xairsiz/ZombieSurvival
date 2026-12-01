using System.Collections.Generic;
using UnityEngine;
using static ZS.EditorTools.BuildKit;
using static ZS.EditorTools.HouseKit;

namespace ZS.EditorTools
{
    /// <summary>
    /// The Welsh terraced house built from the rework-2 kit (MAP007). Same footprint, door and interior as before
    /// (5.4 x 8.6 m, front door 1.05 m from the left end), so placement, door lanes and the interiors are unchanged:
    ///  - a two-storey main block 5.8 m deep under a 35 degree slate roof with clay ridge tiles, and a single-storey
    ///    kitchen extension behind it under a lean-to;
    ///  - a 0.35 m thick front wall: windows set 12 cm back with stone sills and lintels (or brick arches, or painted
    ///    surrounds), the front door recessed with a fanlight and a stone step;
    ///  - five finishes after Cadw's Lower Swansea Valley study: Pennant rubble, dressed Pennant with brick dressings,
    ///    spar-dash, smooth painted render, red brick;
    ///  - timber sashes, uPVC, boarded or broken windows; panelled or uPVC doors in Welsh door colours;
    ///  - a chimney stack with clay pots on the party wall, cast-iron gutters and downpipes, satellite dishes, alarm boxes;
    ///  - a canted bay window on some houses with a front garden.
    /// </summary>
    public static partial class UrbanKit
    {
        public enum Finish { Pennant, Dressed, SparDash, Render, Brick }

        static readonly Color[] WelshDoors =
        {
            new Color(0.42f, 0.09f, 0.08f), new Color(0.1f, 0.18f, 0.32f), new Color(0.12f, 0.26f, 0.17f), new Color(0.07f, 0.07f, 0.075f),
            new Color(0.52f, 0.45f, 0.18f), new Color(0.32f, 0.12f, 0.2f), new Color(0.2f, 0.32f, 0.36f), new Color(0.75f, 0.73f, 0.68f),
        };
        static readonly Color[] SparDash = { new Color(0.6f, 0.58f, 0.53f), new Color(0.66f, 0.62f, 0.54f), new Color(0.55f, 0.55f, 0.53f), new Color(0.63f, 0.6f, 0.56f) };
        static readonly Color[] PaintedRender =
        {
            new Color(0.72f, 0.66f, 0.52f), new Color(0.62f, 0.68f, 0.7f), new Color(0.7f, 0.58f, 0.55f), new Color(0.64f, 0.68f, 0.58f),
            new Color(0.78f, 0.76f, 0.7f), new Color(0.74f, 0.7f, 0.5f), new Color(0.6f, 0.6f, 0.66f),
        };

        /// <summary>Picks a facade finish with the street mix from the research (W1): rubble 25%, dressed 15%, spar-dash 35%,
        /// painted render 20%, brick 5%.</summary>
        public static Finish PickFinish(System.Random rng)
        {
            double r = rng.NextDouble();
            return r < 0.25 ? Finish.Pennant : r < 0.4 ? Finish.Dressed : r < 0.75 ? Finish.SparDash : r < 0.95 ? Finish.Render : Finish.Brick;
        }

        public static Palette PaletteFor(Finish f, System.Random rng, Color renderTint)
        {
            var p = new Palette();
            Color Jit(Color c, float a) => c * (1f + ((float)rng.NextDouble() - 0.5f) * a);
            p.slate = Jit(new Color(0.34f, 0.36f, 0.4f), 0.15f);
            p.ridge = rng.NextDouble() < 0.6 ? Jit(new Color(0.42f, 0.23f, 0.17f), 0.2f) : Jit(new Color(0.24f, 0.24f, 0.25f), 0.2f);
            p.door = WelshDoors[rng.Next(WelshDoors.Length)];
            p.joinery = rng.NextDouble() < 0.75 ? Jit(new Color(0.84f, 0.83f, 0.78f), 0.08f) : rng.NextDouble() < 0.5 ? new Color(0.08f, 0.08f, 0.08f) : new Color(0.14f, 0.24f, 0.16f);
            switch (f)
            {
                case Finish.Pennant:
                    p.wallTag = "stone"; p.wall = Jit(new Color(0.5f, 0.52f, 0.53f), 0.12f);
                    p.dressTag = "kerb"; p.dress = Jit(new Color(0.66f, 0.64f, 0.6f), 0.1f);
                    p.stackTag = rng.NextDouble() < 0.6 ? "brick" : "stone"; p.stack = p.stackTag == "brick" ? new Color(0.5f, 0.3f, 0.24f) : p.wall;
                    break;
                case Finish.Dressed:
                    p.wallTag = "stone"; p.wall = Jit(new Color(0.46f, 0.48f, 0.5f), 0.1f);
                    p.dressTag = "kerb"; p.dress = Jit(new Color(0.7f, 0.68f, 0.63f), 0.08f);
                    p.stackTag = "brick"; p.stack = new Color(0.52f, 0.3f, 0.23f);
                    break;
                case Finish.SparDash:
                    p.wallTag = "render"; p.wall = Jit(Color.Lerp(SparDash[rng.Next(SparDash.Length)], renderTint, 0.25f), 0.08f);
                    p.dressTag = "plaster"; p.dress = rng.NextDouble() < 0.7 ? new Color(0.82f, 0.81f, 0.77f) : new Color(0.25f, 0.25f, 0.26f);
                    p.plinthTag = "plaster"; p.plinth = new Color(0.12f, 0.12f, 0.12f);
                    p.stackTag = "render"; p.stack = p.wall * 0.95f;
                    break;
                case Finish.Render:
                    p.wallTag = "plaster"; p.wall = Jit(rng.NextDouble() < 0.5 ? PaintedRender[rng.Next(PaintedRender.Length)] : Color.Lerp(renderTint, new Color(0.7f, 0.68f, 0.62f), 0.4f), 0.06f);
                    p.dressTag = "plaster"; p.dress = rng.NextDouble() < 0.6 ? new Color(0.84f, 0.83f, 0.79f) : p.wall * 0.7f;
                    p.plinthTag = "plaster"; p.plinth = rng.NextDouble() < 0.7 ? new Color(0.1f, 0.1f, 0.1f) : new Color(0.3f, 0.3f, 0.3f);
                    p.stackTag = rng.NextDouble() < 0.5 ? "brick" : "plaster"; p.stack = p.stackTag == "brick" ? new Color(0.5f, 0.3f, 0.24f) : p.wall * 0.95f;
                    break;
                default:
                    p.wallTag = "brick"; p.wall = Jit(new Color(0.55f, 0.33f, 0.26f), 0.1f);
                    p.dressTag = "kerb"; p.dress = Jit(new Color(0.7f, 0.68f, 0.64f), 0.08f);
                    p.stackTag = "brick"; p.stack = p.wall;
                    break;
            }
            return p;
        }

        /// <summary>Faded painted adverts on end-of-terrace gables: invented businesses only (W13).</summary>
        static readonly (string text, string sub, Color board)[] GhostSigns =
        {
            ("W. REES & SONS", "COAL MERCHANTS", new Color(0.18f, 0.22f, 0.2f)),
            ("TANNER'S TEAS", "THE CUP THAT CHEERS", new Color(0.32f, 0.15f, 0.12f)),
            ("VALLEY DAIRIES", "FRESH MILK DAILY", new Color(0.17f, 0.2f, 0.29f)),
            ("J. MORGAN", "BUILDER & DECORATOR", new Color(0.23f, 0.21f, 0.17f)),
            ("PRICE'S BREAD", "BAKED FRESH EVERY DAY", new Color(0.3f, 0.24f, 0.13f)),
        };

        // the terrace's fixed lines (kept from the old kit so interiors, doors and placement don't move)
        // master plan BLD1: walls 0.35 m or more, reveals 0.15-0.22 m, Welsh slate at 37 degrees
        const float FrontWall = 0.35f, MainBack = -1.5f, BackWallT = 0.3f, ExtEaves = 2.95f, Reveal = 0.16f, Pitch = 37f, GableT = 0.3f;
        static float Eaves => FloorH * 2f + 0.05f;
        static float DoorX => -TerraceWidth * 0.5f + 1.05f;

        /// <summary>The kit version of <see cref="TerraceHouse"/>.</summary>
        static void TerraceHouseKit(Transform root, BuildCtx ctx, Color wallTint, Color trim, bool open, bool garden, int style, int facade)
        {
            var rng = new System.Random(ctx.rng.Next());
            var finish = PickFinish(rng);
            var pal = PaletteFor(finish, rng, wallTint);
            var k = new Kit(root, pal, rng);
            float w = TerraceWidth, d = TerraceDepth, hw = w * 0.5f, hd = d * 0.5f, eY = Eaves;
            float doorX = DoorX;
            bool bay = !open && garden && k.Chance(0.45f);
            bool upvcHouse = k.Chance(0.35f);
            string head = finish == Finish.Pennant ? "lintel" : finish == Finish.Dressed ? "brick" : finish == Finish.Brick ? (k.Chance(0.5f) ? "lintel" : "brick") : "surround";

            // ---------------------------------------------------------------- the solid ground and the body
            Solid(root, "Foundation", new Vector3(0, -1.45f, 0), new Vector3(w, 3f, d), Stone * 0.85f, 0.03f);
            var doorHole = new Hole(doorX, open ? 1.35f : 1.0f, 0f, 2.525f);
            var winGround = new Hole(0.95f, 1.25f, 0.8f, 1.5f);
            bool smallOverDoor = k.Chance(0.35f);
            var winUp1 = smallOverDoor ? new Hole(doorX, 0.75f, FloorH + 1.0f, 1.05f) : new Hole(doorX, 0.95f, FloorH + 0.85f, 1.35f);
            var winUp2 = new Hole(0.95f, k.Chance(0.3f) ? 1.25f : 0.95f, FloorH + 0.85f, 1.35f);
            var front = Frame.Front(hd);
            var holes = new List<Hole> { doorHole, winUp1, winUp2 };
            if (!bay) holes.Add(winGround);
            else holes.Add(new Hole(0.95f, 2.4f, 0.75f, 1.75f));      // the bay opens the front wall
            Wall(k, Near, front, -hw, hw, -0.3f, eY, FrontWall, pal.wallTag, pal.wall, holes, open);

            float bodyFront = hd - FrontWall, bodyBack = MainBack + BackWallT;
            if (open)
            {
                // ground-floor party walls and the upper floor, closed off as before
                foreach (float s in new[] { -1f, 1f })
                    k.Box(Near, "PartyWall", pal.wallTag, new Vector3(s * (hw - 0.11f), (ExtEaves - 0.3f) * 0.5f, (bodyFront - hd) * 0.5f), new Vector3(0.22f, ExtEaves + 0.3f, bodyFront + hd), pal.wall, true);
                k.Box(Near, "UpperFloor", pal.wallTag, new Vector3(0, (FloorH + 0.05f + eY) * 0.5f, (bodyFront + bodyBack) * 0.5f), new Vector3(w, eY - FloorH - 0.05f, bodyFront - bodyBack), pal.wall, true);
                // the extension's back wall with the kitchen window (the old house's back wall)
                Wall(k, Near, Frame.Back(-hd), -hw, hw, -0.3f, ExtEaves, 0.22f, pal.wallTag, pal.wall, new List<Hole> { new Hole(-1.3f, 1.1f, 1.0f, 1.1f) }, true);
                WindowIn(k, Frame.Back(-hd), new Hole(-1.3f, 1.1f, 1.0f, 1.1f), WinStyle.Broken, 0.22f, 0.08f, true, head == "brick" ? "brick" : "lintel", false, Clear);
                // a plaster lining on the inside of the front wall (inside, the stone or render showed through)
                Wall(k, L0, new Frame(new Vector3(0f, 0f, bodyFront), 0f), -hw + 0.22f, hw - 0.22f, 0.05f, FloorH, 0.02f, "plaster", new Color(0.7f, 0.68f, 0.62f),
                    new List<Hole> { doorHole, winGround }, false, "Lining");
            }
            else
            {
                // the body between the two gable walls (built below with their windows cut in)
                k.Box(Near, "Body", pal.wallTag, new Vector3(0, (eY - 0.3f) * 0.5f, (bodyFront + bodyBack) * 0.5f), new Vector3(w - GableT * 2f, eY + 0.3f, bodyFront - bodyBack), pal.wall);
                k.Box(Near, "Extension", pal.wallTag, new Vector3(0, (ExtEaves - 0.3f) * 0.5f, (MainBack - hd + 0.25f) * 0.5f), new Vector3(w, ExtEaves + 0.3f, MainBack + hd - 0.25f), pal.wall);
                k.Collider("BodyCollider", new Vector3(0, (eY + 0.05f) * 0.5f, (hd + MainBack) * 0.5f), new Vector3(w, eY - 0.05f, hd - MainBack));
                k.Collider("ExtensionCollider", new Vector3(0, (ExtEaves + 0.05f) * 0.5f, (MainBack - hd) * 0.5f), new Vector3(w, ExtEaves - 0.05f, MainBack + hd));
                var back = Frame.Back(-hd);
                var backDoor = new Hole(-1.6f, 0.95f, 0f, 2.525f);
                var backWin = new Hole(0.9f, 1.0f, 1.05f, 1.05f);
                Wall(k, Near, back, -hw, hw, -0.3f, ExtEaves, 0.25f, pal.wallTag, pal.wall, new List<Hole> { backDoor, backWin }, false);
                WindowIn(k,back, backWin, upvcHouse ? WinStyle.Upvc : k.Chance(0.2f) ? WinStyle.Boarded : WinStyle.Sash11, 0.25f, 0.08f, true, head == "brick" ? "brick" : "lintel");
                FrontDoor(k, back, backDoor, 0.25f, false, upvcHouse || k.Chance(0.5f) ? "DoorUpvc" : "DoorPanel4", pal.door * 0.8f, "none", false);
            }
            // far version of the whole block
            k.Box(L2, "Body", pal.wallTag, new Vector3(0, (eY - 0.3f) * 0.5f, (hd + MainBack) * 0.5f), new Vector3(w, eY + 0.3f, hd - MainBack), pal.wall, false, 0f, 0.004f);
            k.Box(L2, "Extension", pal.wallTag, new Vector3(0, (ExtEaves - 0.3f) * 0.5f, (MainBack - hd) * 0.5f), new Vector3(w, ExtEaves + 0.3f, MainBack + hd), pal.wall, false, 0f, 0.004f);

            // the upper back wall of the main block, over the lean-to
            var upBack = Frame.Back(MainBack);
            var upBackWin = new Hole(k.Chance(0.5f) ? 0.9f : -0.6f, 0.75f, FloorH + 1.45f, 1.05f);
            Wall(k, Near, upBack, -hw, hw, ExtEaves - 0.1f, eY, BackWallT, pal.wallTag, pal.wall, new List<Hole> { upBackWin }, open);
            WindowIn(k,upBack, upBackWin, upvcHouse ? WinStyle.Upvc : WinStyle.Sash11, BackWallT, 0.1f, true, head == "surround" ? "none" : head);

            // ---------------------------------------------------------------- the front
            WinStyle Pick(bool ground)
            {
                if (upvcHouse) return k.Chance(ground ? 0.15f : 0.08f) ? WinStyle.Boarded : WinStyle.Upvc;
                float r = (float)k.rng.NextDouble();
                if (r < (ground ? 0.2f : 0.1f)) return WinStyle.Boarded;
                if (r < (ground ? 0.28f : 0.18f)) return WinStyle.Broken;
                return finish == Finish.Pennant || finish == Finish.Dressed ? (k.Chance(0.7f) ? WinStyle.Sash22 : WinStyle.Sash11) : (k.Chance(0.5f) ? WinStyle.Sash22 : WinStyle.Sash11);
            }
            if (bay) Bay(k, front, 0.95f, head);
            else if (open) WindowIn(k, front, winGround, WinStyle.Broken, FrontWall, Reveal, true, head, false, Clear);   // see into the room
            else WindowIn(k, front, winGround, Pick(true), FrontWall, Reveal, true, head);
            var upStyle = Pick(false);
            WindowIn(k, front, winUp1, upStyle, FrontWall, Reveal, true, head);
            WindowIn(k, front, winUp2, k.Chance(0.8f) ? upStyle : Pick(false), FrontWall, Reveal, true, head);
            string leaf = upvcHouse ? "DoorUpvc" : "DoorPanel4";
            bool doorHung = FrontDoor(k, front, doorHole, FrontWall, open, leaf, pal.door, head == "surround" ? "surround" : head);
            if (!open && k.Chance(0.12f))
                k.Piece(L0 | L1, "Boards0_G", front.P(doorHole.x, 0.35f, 0f), front.q, new Vector3(1.05f, 1.35f, 1f));   // the door boarded up
            if (head != "surround" && k.Chance(0.3f))
            {
                // a bracketed slate hood over the front door
                float cy = doorHole.Top + 0.36f;
                foreach (float s in new[] { -1f, 1f })
                    k.Piece(L0 | L1, "Console", front.P(doorHole.x + s * (doorHole.w * 0.5f + 0.1f), cy - 0.5f, 0f), front.q, new Vector3(0.7f, 0.8f, 1.5f), pal.joinery);
                k.Box(Near, "Hood", "slate", front.P(doorHole.x, cy + 0.05f, 0.3f), new Vector3(doorHole.w + 0.55f, 0.07f, 0.66f), pal.slate, front.q * Quaternion.Euler(14f, 0, 0), false, 0f, 0.01f);
                k.Box(Near, "HoodFascia", "paint", front.P(doorHole.x, cy - 0.04f, 0.6f), new Vector3(doorHole.w + 0.55f, 0.12f, 0.04f), pal.joinery, front.q, false, 0f, 0.006f);
            }
            // the base course (master plan BLD1: 0.3-0.45 m in a contrasting material): a painted band on rendered fronts,
            // a dressed course on stone, blue engineering brick on brick. Split round the door: a band across a doorway
            // was a sixth-playtest bug.
            bool rendered = finish == Finish.SparDash || finish == Finish.Render;
            string bTag = rendered ? pal.plinthTag : finish == Finish.Brick ? "brick" : pal.dressTag;
            Color bCol = rendered ? pal.plinth : finish == Finish.Brick ? new Color(0.24f, 0.2f, 0.22f) : pal.dress * 0.92f;
            float bTop = rendered ? 0.5f : 0.38f, proud = rendered ? 0.014f : 0.03f;
            {
                float dl = doorHole.x - doorHole.w * 0.5f - 0.15f, dr = doorHole.x + doorHole.w * 0.5f + 0.15f;
                float bl = bay ? 0.95f - 1.32f : hw, br = bay ? 0.95f + 1.32f : hw;
                foreach (var (a, b) in new[] { (-hw, dl), (dr, bay ? bl : hw), (bay ? br : hw, hw) })
                    if (b - a > 0.05f) k.Box(Near, "Plinth", bTag, front.P((a + b) * 0.5f, (bTop - 0.3f) * 0.5f, proud * 0.5f - 0.01f), new Vector3(b - a, bTop + 0.3f, proud + 0.02f), bCol, front.q, false, 0f, 0.006f);
            }

            // ---------------------------------------------------------------- the gable ends (lead: blank gables)
            // Everything here stands at most 3 cm proud of the side walls: in a row it is inside the neighbour (or inside an
            // open neighbour's 22 cm party wall); at the end of a row it dresses the gable: the base course round the
            // corner, a cement verge under the slates, quoins on stone and some rendered fronts, a landing window and a
            // ground-floor window (research: no plain wall wider than 4 m), a meter box, render patches, now and then a
            // faded painted sign.
            {
                float zr = (hd + MainBack) * 0.5f;
                float ridgeY = eY + (hd - MainBack) * 0.5f * Mathf.Tan(Pitch * Mathf.Deg2Rad);
                bool quoins = finish == Finish.Pennant || finish == Finish.Dressed ? k.Chance(0.65f) : rendered && k.Chance(0.3f);
                string qTag = rendered ? "plaster" : pal.dressTag;
                Color qCol = rendered ? pal.dress : pal.dress * 0.95f;
                Color verge = rendered ? pal.wall * 1.05f : new Color(0.6f, 0.6f, 0.58f);
                foreach (float s in new[] { -1f, 1f })
                {
                    var sideF = Frame.Side(s * hw);
                    float sgn = s;
                    float Lx(float z) => sgn < 0 ? z : -z;           // Side(-x): local x runs to +z; Side(+x): to -z
                    // the base course round the corner, along the house and its back extension
                    k.Box(Near, "Plinth", bTag, sideF.P(Lx(proud * 0.5f), (bTop - 0.3f) * 0.5f, proud * 0.5f - 0.01f),
                        new Vector3(d + proud, bTop + 0.3f, proud + 0.02f), bCol, sideF.q, false, 0f, 0.006f);
                    // the cement verge fillet under the slates, up both rakes
                    foreach (float e in new[] { hd, MainBack })
                    {
                        var a = new Vector3(s * (hw + 0.012f), eY, e);
                        var b = new Vector3(s * (hw + 0.012f), ridgeY, zr);
                        var rot = Quaternion.LookRotation(b - a, Vector3.up);
                        k.Box(Near, "Verge", rendered ? pal.wallTag : "plaster", (a + b) * 0.5f + rot * new Vector3(0f, -0.075f, 0f), new Vector3(0.025f, 0.15f, (b - a).magnitude + 0.1f), verge, rot, false, 0f, 0.004f);
                    }
                    if (quoins)
                        for (int i = 0; ; i++)
                        {
                            float qy = bTop + 0.03f + i * 0.3f;
                            if (qy + 0.28f > eY - 0.12f) break;
                            float ql = i % 2 == 0 ? 0.5f : 0.28f;
                            k.Box(L0, "Quoin", qTag, sideF.P(Lx(hd - ql * 0.5f), qy + 0.135f, 0.012f), new Vector3(ql, 0.27f, 0.024f), qCol, sideF.q, false, 0f, 0.005f);
                        }
                    bool ghost = k.Chance(0.12f);
                    // the gable wall of the main block (closed houses; the enterable ones have their party walls) with a
                    // landing window (not under a painted sign) and a ground-floor window cut into it: real reveals, as on
                    // the front. The first version laid the window on the body's face, so its glass sat behind the wall
                    // and only a frame, a sill and a lintel showed.
                    var wins = new List<Hole>();
                    if (!open)
                    {
                        if (!ghost && k.Chance(0.6f)) wins.Add(new Hole(Lx(k.R(-0.6f, 1.0f)), 0.6f, FloorH + 1.0f, 0.9f));
                        if (k.Chance(0.35f)) wins.Add(new Hole(Lx(k.R(-0.4f, 1.2f)), 0.75f, 0.95f, 1.05f));
                        float ga = Lx(MainBack), gb = Lx(bodyFront);
                        Wall(k, Near, sideF, Mathf.Min(ga, gb), Mathf.Max(ga, gb), -0.3f, eY, GableT, pal.wallTag, pal.wall, new List<Hole>(wins), false, "GableWall");
                        foreach (var sh in wins)
                            WindowIn(k, sideF, sh, upvcHouse ? WinStyle.Upvc : k.Chance(0.15f) ? WinStyle.Boarded : WinStyle.Sash11, GableT, 0.12f, true, head == "surround" ? "surround" : "lintel");
                    }
                    // a meter box near the front corner
                    if (k.Chance(0.3f))
                    {
                        k.Box(L0 | L1, "MeterBox", "plaster", sideF.P(Lx(hd - 0.9f), 0.85f, 0.012f), new Vector3(0.46f, 0.6f, 0.024f), new Color(0.82f, 0.82f, 0.79f), sideF.q, false, 0f, 0.004f);
                        k.Box(L0, "MeterSlot", "none", sideF.P(Lx(hd - 0.9f), 0.85f, 0.025f), new Vector3(0.36f, 0.012f, 0.004f), new Color(0.1f, 0.1f, 0.1f), sideF.q, false, 0f, 0f);
                    }
                    // patched render low on the gable (kept clear of a ground-floor window)
                    if (rendered && wins.Count < 2)
                        for (int i = 0, np = k.rng.Next(1, 4); i < np; i++)
                            k.Box(L0 | L1, "RenderPatch", pal.wallTag, sideF.P(Lx(k.R(-hd + 1.2f, MainBack - 0.3f)), k.R(0.9f, FloorH - 0.5f), 0.006f),
                                new Vector3(k.R(0.6f, 1.8f), k.R(0.4f, 1.0f), 0.012f), pal.wall * k.R(0.85f, 1.08f), sideF.q, false, 0f, 0.003f);
                    // a faded painted sign on the upper gable (invented names)
                    if (ghost)
                    {
                        var gs = GhostSigns[k.rng.Next(GhostSigns.Length)];
                        var gm = SignPainter.Get(gs.text, gs.board, new Color(0.78f, 0.74f, 0.62f), 3.4f / 1.5f, SignPainter.Style.Painted, gs.sub);
                        SignPainter.Face(root, "Text_Ghost", sideF.P(Lx(zr), FloorH + 1.35f, 0.014f), sideF.q, 3.4f, 1.5f, gm);
                    }
                }
            }
            // a moulded eaves cornice on the better stone fronts, a string course on some
            if ((finish == Finish.Dressed || finish == Finish.Pennant) && k.Chance(0.45f))
            {
                var cb = KitMeshes.BoundsOf("Cornice_eaves");
                k.Piece(L0 | L1, "Cornice_eaves", front.P(cb.center.x < 0 ? hw : -hw, eY - 0.16f, 0f), front.q, new Vector3(w, 1f, 1f), null, null, pal.dressTag, pal.dress);
            }
            if (finish != Finish.Pennant && k.Chance(0.3f))
            {
                var cb = KitMeshes.BoundsOf("Cornice_string");
                float sy = FloorH + 0.3f;
                // the course stops at the door and window openings it would cross (none at this height on a terrace)
                k.Piece(L0 | L1, "Cornice_string", front.P(cb.center.x < 0 ? hw : -hw, sy, 0f), front.q, new Vector3(w, 1f, 1f), null, null, pal.dressTag, pal.dress);
            }

            // ---------------------------------------------------------------- roofs, chimney, rainwater
            float ridge = GableRoof(k, -hw, hw, hd, MainBack, eY, Pitch, 0.24f, pal.wallTag, pal.wall);
            LeanTo(k, -hw, hw, MainBack, ExtEaves + 1.05f, -hd, ExtEaves, 0.22f);
            // lean-to side fills (seen where a neighbour is missing)
            foreach (float s in new[] { -1f, 1f })
                Slab(k, Near, "LeanToGable", pal.wallTag, new[] { new Vector3(s * hw, ExtEaves - 0.02f, MainBack), new Vector3(s * hw, ExtEaves + 1.02f, MainBack), new Vector3(s * hw, ExtEaves - 0.02f, -hd + 0.25f) }, new Vector3(-0.22f * s, 0f, 0f), pal.wall);
            if (k.Chance(0.72f))
            {
                // MAP010: the stack sat centred on the party wall (x = +-hw), so at the end of a row half of it (and its
                // oversailing courses, 0.58 m) stood out past the gable. It now stands on this house's own side of the
                // wall, its widest course flush with it; the random draws are unchanged.
                float cx = (k.Chance(0.5f) ? 1f : -1f) * (hw - 0.6f);
                float zr = (hd + MainBack) * 0.5f;
                Chimney(k, cx, zr, ridge - 0.9f, ridge + k.R(0.9f, 1.25f), 1.0f, 0.58f, k.rng.Next(2, 5), k.Chance(0.35f));
            }
            float pipeX = k.Chance(0.5f) ? hw - 0.2f : -hw + 0.2f;
            if (Mathf.Abs(pipeX - doorHole.x) < 0.9f) pipeX = -pipeX;
            Rainwater(k, front, -hw, hw, eY - 0.135f, pipeX, 0.05f, finish == Finish.Dressed && k.Chance(0.5f));
            Rainwater(k, upBack, -hw, hw, eY - 0.135f, 99f, 0.05f, false, false);
            Rainwater(k, Frame.Back(-hd), -hw, hw, ExtEaves - 0.13f, k.Chance(0.5f) ? hw - 0.25f : -hw + 0.25f, 0.05f, false, false);

            // ---------------------------------------------------------------- the things people fix to a house
            if (k.Chance(0.28f))
                k.Piece(L0, "SatDish", front.P(k.Chance(0.5f) ? hw - 0.45f : -0.35f, eY - k.R(0.6f, 1.1f), 0f), front.q * Quaternion.Euler(0, k.R(-40f, 40f), 0), Vector3.one);
            if (k.Chance(0.22f))
                k.Piece(L0, "AlarmBox", front.P(k.Chance(0.5f) ? -0.35f : hw - 0.5f, FloorH + 1.9f, 0f), front.q, Vector3.one);

            if (garden) GardenWall(k, hd, hw, doorX, finish);
            k.Finish();

            // ---------------------------------------------------------------- inside (unchanged interiors)
            if (open)
            {
                var walls = Node(root, "Walls", new Vector3(0, 0.05f, 0)).transform;
                Deco(root, "Ceiling", new Vector3(0, FloorH + 0.02f, 0), new Vector3(w - 0.4f, 0.06f, d - 0.55f), new Color(0.72f, 0.7f, 0.65f), 0.01f, default, 0f);
                Deco(root, "Floor", new Vector3(0, 0.07f, 0), new Vector3(w - 0.4f, 0.04f, d - 0.6f), FloorWood * 0.85f, 0.01f, default, 0f);
                Wall(walls, new Vector3(-hw + 0.22f, 0, -0.6f), new Vector3(hw - 0.22f, 0, -0.6f), FloorH, 0.12f, new Color(0.7f, 0.68f, 0.62f), new List<Opening> { Opening.Door(2.0f, 1.35f) }, trim);
                InteriorSkin(root, w, d, style);
                if (style == SafehouseStyle) SafehouseInterior(root, ctx, w, d);
                else
                {
                    Interior(root, ctx, w, d, style);
                    if (!doorHung)
                        Deco(root, "BrokenDoor", new Vector3(doorX + 0.2f, 0.12f, hd - 1.4f), new Vector3(0.86f, 0.05f, 2.04f), pal.door, 0.02f, new Vector3(0, ctx.R(-20, 20), 3f));
                }
            }
            var f = Node(root, "Facade", new Vector3(0, 0, hd)).transform;
            if (style == SafehouseStyle) { if (GraffitiKit.Ready) GraffitiKit.Tag(f, new Vector3(-0.45f, 1.55f, 0.035f), 0.85f, ctx, GraffitiKit.Safe, 1.0f); }
            else if (ctx.Chance(0.4f)) Tag(f, new Vector3(-0.42f, ctx.R(1.35f, 1.7f), 0.07f), ctx, 0.95f);
        }

        /// <summary>A canted bay window (ground floor) projecting 0.62 m: stone base, three sashes between mullion posts,
        /// a cornice and a slate roof.</summary>
        static void Bay(Kit k, Frame f, float cx, string head)
        {
            var pal = k.pal;
            float depth = 0.62f, fw = 1.4f, sill = 0.75f, top = 2.45f;
            float hw0 = fw * 0.5f + depth;                       // half width at the wall
            // corner points (frame space): wall-left, front-left, front-right, wall-right
            var wl = new Vector3(cx - hw0, 0, 0); var fl = new Vector3(cx - fw * 0.5f, 0, depth);
            var fr = new Vector3(cx + fw * 0.5f, 0, depth); var wr = new Vector3(cx + hw0, 0, 0);
            Vector3 P(Vector3 v, float y) => f.P(v.x, y, v.z);
            // base wall (stone or the dressing colour)
            string baseTag = pal.wallTag == "stone" || pal.wallTag == "brick" ? pal.wallTag : pal.dressTag;
            Color baseCol = baseTag == pal.wallTag ? pal.wall : pal.dress;
            Slab(k, All, "BayBase", baseTag, new[] { P(wl, sill), P(fl, sill), P(fr, sill), P(wr, sill) }, sill + 0.3f, baseCol);
            // sill slab
            Slab(k, Near, "BaySill", pal.dressTag, new[] { P(wl + new Vector3(-0.06f, 0, 0), sill + 0.06f), P(fl + new Vector3(-0.05f, 0, 0.07f), sill + 0.06f), P(fr + new Vector3(0.05f, 0, 0.07f), sill + 0.06f), P(wr + new Vector3(0.06f, 0, 0), sill + 0.06f) }, 0.09f, pal.dress);
            // the three lights
            var g = GlassTone(k);
            void Light(Vector3 a, Vector3 b)
            {
                var mid = (a + b) * 0.5f;
                float len = Vector3.Distance(a, b);
                float yaw = Mathf.Atan2(b.z - a.z, b.x - a.x) * Mathf.Rad2Deg;
                var sub = new Frame(f.P(mid.x, 0, mid.z), f.q * Quaternion.Euler(0, -yaw, 0));
                var h = new Hole(0f, len - 0.16f, sill + 0.06f, top - sill - 0.12f);
                string b0 = NearestBase(h.w, h.h);
                var sc = BaseScale(b0, h.w, h.h);
                k.Piece(L0, "WinSash11_" + b0, sub.P(0, h.sill, -0.02f), sub.q, sc, null, g);
                k.Piece(L1, "WinSash11_" + b0 + "_lod1", sub.P(0, h.sill, -0.02f), sub.q, sc, null, g);
                k.Box(L2, "Glass", "none", sub.P(0, (h.sill + top) * 0.5f, -0.05f), new Vector3(len, top - h.sill, 0.04f), new Color(0.04f, 0.045f, 0.05f), sub.q, false, Glossy, 0.002f);
                // a dark back so the bay is not see-through
                k.Box(Near, "Void", "none", sub.P(0, (h.sill + top) * 0.5f, -0.16f), new Vector3(len - 0.1f, top - h.sill, 0.02f), new Color(0.02f, 0.02f, 0.02f), sub.q);
            }
            Light(wl, fl); Light(fl, fr); Light(fr, wr);
            // mullion posts at the corners
            foreach (var c in new[] { wl, fl, fr, wr })
                k.Box(Near, "Mullion", pal.dressTag, P(c, (sill + top) * 0.5f + 0.03f), new Vector3(0.14f, top - sill, 0.14f), pal.dress, f.q * Quaternion.Euler(0, 45f, 0), false, 0f, 0.01f);
            // head: a deep fascia then a lean slate roof up to the wall
            Slab(k, All, "BayHead", pal.dressTag, new[] { P(wl, top + 0.3f), P(fl, top + 0.3f), P(fr, top + 0.3f), P(wr, top + 0.3f) }, 0.3f, pal.dress);
            float ry = top + 0.3f, rTop = top + 0.85f;
            var o = 0.1f;
            Vector3 Out(Vector3 v, float dx, float dz) => new Vector3(v.x + dx, 0, v.z + dz);
            Slab(k, All, "BayRoof", "slate", new[] { P(Out(fl, -o * 0.4f, o), ry), P(Out(fr, o * 0.4f, o), ry), P(new Vector3(cx + fw * 0.5f - 0.1f, 0, 0), rTop), P(new Vector3(cx - fw * 0.5f + 0.1f, 0, 0), rTop) }, 0.07f, pal.slate);
            Slab(k, All, "BayRoof", "slate", new[] { P(Out(wl, -o, 0), ry), P(Out(fl, -o * 0.4f, o), ry), P(new Vector3(cx - fw * 0.5f + 0.1f, 0, 0), rTop) }, 0.07f, pal.slate);
            Slab(k, All, "BayRoof", "slate", new[] { P(Out(fr, o * 0.4f, o), ry), P(Out(wr, o, 0), ry), P(new Vector3(cx + fw * 0.5f - 0.1f, 0, 0), rTop) }, 0.07f, pal.slate);
            // lead flashing against the wall
            k.Box(L0, "Flashing", "metal", f.P(cx, rTop + 0.05f, 0.02f), new Vector3(fw, 0.14f, 0.03f), new Color(0.3f, 0.32f, 0.34f), f.q, false, 0f, 0.004f);
            k.Collider("BayCollider", f.P(cx, 1.25f, depth * 0.5f), new Vector3(hw0 * 2f - 0.4f, 2.5f, depth), f.q);
        }

        /// <summary>A low front-garden wall with a coping and gate piers, 1.5 m in front of the house.</summary>
        static void GardenWall(Kit k, float hd, float hw, float doorX, Finish finish)
        {
            var pal = k.pal;
            float gz = hd + 1.5f, h = 0.75f, t = 0.24f;
            string tag = finish == Finish.Brick ? "brick" : finish == Finish.Render || finish == Finish.SparDash ? (k.Chance(0.5f) ? "render" : "stone") : "stone";
            Color col = tag == "brick" ? new Color(0.5f, 0.3f, 0.24f) : tag == "render" ? pal.wall : new Color(0.48f, 0.5f, 0.5f);
            float gl = doorX - 0.6f, gr = doorX + 0.6f;
            foreach (var (a, b) in new[] { (-hw, gl), (gr, hw) })
            {
                if (b - a < 0.1f) continue;
                k.Box(All, "GardenWall", tag, new Vector3((a + b) * 0.5f, h * 0.5f - 0.15f, gz), new Vector3(b - a, h + 0.3f, t), col, true, 0f, 0.012f);
                var cb = KitMeshes.BoundsOf("Coping");
                k.Piece(Near, "Coping", new Vector3((a + b) * 0.5f, h, gz), Quaternion.identity, new Vector3(b - a, 1f, 0.8f), null, null, finish == Finish.Pennant ? "none" : pal.dressTag,
                    finish == Finish.Pennant ? new Color(0.07f, 0.07f, 0.08f) : pal.dress);    // black copper-slag copings on the stone walls (Cadw)
            }
            foreach (float x in new[] { gl - 0.17f, gr + 0.17f })
            {
                k.Box(Near, "GatePier", tag, new Vector3(x, (h + 0.25f) * 0.5f - 0.15f, gz), new Vector3(0.36f, h + 0.55f, 0.36f), col, false, 0f, 0.015f);
                k.Box(Near, "PierCap", pal.dressTag, new Vector3(x, h + 0.17f, gz), new Vector3(0.44f, 0.08f, 0.44f), pal.dress, false, 0f, 0.012f);
            }
        }
    }
}
