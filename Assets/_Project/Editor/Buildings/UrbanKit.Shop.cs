using System.Collections.Generic;
using UnityEngine;
using static ZS.EditorTools.BuildKit;
using static ZS.EditorTools.HouseKit;

namespace ZS.EditorTools
{
    /// <summary>
    /// High-street shops from the rework-2 kit (MAP007, research W4): a traditional shopfront (pilasters, console
    /// brackets, a painted fascia under a moulded cornice, a panelled stallriser, a display window with a transom and
    /// clerestory lights, a recessed door lobby), the eroded modern front (aluminium frame, a deep box sign, an external
    /// roller-shutter box and shutters part down), or a vacant unit (boarded, "TO LET"). Above: a flat with sash windows
    /// in the terrace finishes. Same footprint, door and interior as before.
    /// </summary>
    public static partial class UrbanKit
    {
        /// <summary>Invented trading names per shop type (no real businesses).</summary>
        static readonly Dictionary<string, (string name, string sub)[]> ShopNames = new Dictionary<string, (string, string)[]>
        {
            { "NEWSAGENT", new[] { ("BEVAN'S NEWS", "Newspapers - Tobacco - Sweets"), ("THE PAPER SHOP", "Cards - Gifts - Lottery") } },
            { "CHEMIST", new[] { ("TAWE PHARMACY", "Prescriptions - Health - Beauty"), ("LLOYD & REES CHEMIST", null) } },
            { "CAFE", new[] { ("HILLTOP CAFE", "Breakfasts all day"), ("THE TEAPOT", "Cakes - Coffee - Lunches") } },
            { "TAKEAWAY", new[] { ("GOLDEN FRY", "Fish & Chips - Kebabs"), ("JADE GARDEN", "Chinese Takeaway") } },
            { "BUTCHER", new[] { ("D. HOWELLS", "Family Butcher - Est. 1958"), ("PRICE THE BUTCHER", null) } },
            { "OFF LICENCE", new[] { ("VALLEY WINES", "Beers - Wines - Spirits"), ("CORNER OFFIE", null) } },
            { "BARBER", new[] { ("SHARP CUTS", "Gents Barber"), ("STYLE & SNIP", "Unisex Salon") } },
            { "BOOKIES", new[] { ("LUCKY HORSESHOE", "Bets - Racing - Football"), ("SILVER RING BETS", null) } },
            { "HARDWARE", new[] { ("MORGAN DIY", "Paint - Tools - Keys Cut"), ("THE TOOL SHED", null) } },
            { "CHARITY SHOP", new[] { ("HOSPICE SHOP", "Every penny helps"), ("SECOND CHANCE", "Charity Shop") } },
            { "PUB", new[] { ("THE MINERS ARMS", "Free House - Real Ales"), ("THE TINPLATE INN", "Bar - Lounge - Live Sport"), ("THE COLLIERS ARMS", null) } },
        };

        static (string name, string sub) ShopName(ShopType t, System.Random rng)
        {
            if (ShopNames.TryGetValue(t.sign, out var list)) return list[rng.Next(list.Length)];
            return (t.sign, null);
        }

        /// <summary>The kit version of <see cref="ShopUnit"/>.</summary>
        static void ShopUnitKit(Transform root, BuildCtx ctx, ShopType type, Color wallTint, Color trim)
        {
            var rng = new System.Random(ctx.rng.Next());
            var finish = PickFinish(rng);
            if (finish == Finish.Pennant && rng.NextDouble() < 0.5) finish = Finish.Render;        // shop flats are mostly rendered
            var pal = PaletteFor(finish, rng, wallTint);
            var k = new Kit(root, pal, rng);
            float w = ShopWidth, d = ShopDepth, hw = w * 0.5f, hd = d * 0.5f, t = 0.22f;
            float h1 = FloorH + 0.45f, eY = h1 + FloorH + 0.05f;
            float pz = -hd + 3.7f, mainBack = hd - 7.2f;
            int kind = k.rng.Next(10) < 4 ? 0 : k.rng.Next(10) < 7 ? 1 : 2;   // 40% traditional, 42% modern, 18% vacant
            if (type.sign == "PUB") kind = 3;
            var (shopName, shopSub) = ShopName(type, rng);
            Color frontPaint = kind == 0 || kind == 3 ? type.color * 0.85f : new Color(0.5f, 0.52f, 0.54f);
            bool smashed = kind != 2 && kind != 3 && k.Chance(0.45f);
            var front = Frame.Front(hd);

            Solid(root, "Foundation", new Vector3(0, -1.45f, 0), new Vector3(w, 3f, d), Stone * 0.85f, 0.03f);

            // ---------------------------------------------------------------- the shell (colliders)
            foreach (float s in new[] { -1f, 1f })
                k.Box(Near, "PartyWall", pal.wallTag, new Vector3(s * (hw - 0.11f), (h1 + 0.05f - 0.3f) * 0.5f, (hd - 0.3f - hd) * 0.5f), new Vector3(0.22f, h1 + 0.35f, d - 0.3f), pal.wall, true);
            k.Box(Near, "UpperFloor", pal.wallTag, new Vector3(0, (h1 + 0.05f + eY) * 0.5f, (hd - 0.3f + mainBack + 0.3f) * 0.5f), new Vector3(w, eY - h1 - 0.05f, hd - mainBack - 0.6f), pal.wall, true);
            var back = Frame.Back(-hd);
            var backDoor = new Hole(1.8f, 1.3f, 0f, 2.4f);
            var backWin = new Hole(-1.2f, 0.75f, 1.4f, 0.9f);
            Wall(k, Near, back, -hw, hw, -0.3f, h1 + 0.05f, t, pal.wallTag, pal.wall, new List<Hole> { backDoor, backWin }, true);
            WindowIn(k, back, backWin, k.Chance(0.5f) ? WinStyle.Boarded : WinStyle.Sash11, t, 0.06f, true, "lintel", false);
            FrontDoor(k, back, backDoor, t, true, "DoorPanel4", pal.door * 0.7f, "lintel", false);
            // upper front wall (the flat) and its back wall over the lean-to
            var up1 = new Hole(-hw + 1.45f, 0.95f, h1 + 0.85f, 1.35f);
            var up2 = new Hole(hw - 1.45f, 0.95f, h1 + 0.85f, 1.35f);
            string head = finish == Finish.Pennant ? "lintel" : finish == Finish.Dressed ? "brick" : finish == Finish.Brick ? "lintel" : "surround";
            Wall(k, Near, front, -hw, hw, h1 + 0.05f, eY, 0.3f, pal.wallTag, pal.wall, new List<Hole> { up1, up2 }, true);
            var upStyle = kind == 2 ? WinStyle.Boarded : k.Chance(0.35f) ? WinStyle.Upvc : k.Chance(0.2f) ? WinStyle.Broken : WinStyle.Sash22;
            WindowIn(k, front, up1, upStyle, 0.3f, 0.11f, true, head);
            WindowIn(k, front, up2, k.Chance(0.85f) ? upStyle : WinStyle.Boarded, 0.3f, 0.11f, true, head);
            var upBack = Frame.Back(mainBack);
            var ubw = new Hole(0.6f, 0.75f, h1 + 1.45f, 1.05f);
            Wall(k, Near, upBack, -hw, hw, h1 - 0.1f, eY, 0.3f, pal.wallTag, pal.wall, new List<Hole> { ubw }, true);
            WindowIn(k, upBack, ubw, WinStyle.Sash11, 0.3f, 0.1f, true, "lintel");
            // far version
            k.Box(L2, "Body", pal.wallTag, new Vector3(0, (eY - 0.3f) * 0.5f, (hd + mainBack) * 0.5f), new Vector3(w, eY + 0.3f, hd - mainBack), pal.wall, false, 0f, 0.004f);
            k.Box(L2, "Rear", pal.wallTag, new Vector3(0, (h1 - 0.25f) * 0.5f, (mainBack - hd) * 0.5f), new Vector3(w, h1 + 0.35f, mainBack + hd), pal.wall, false, 0f, 0.004f);
            k.Box(L2, "Shopfront", "none", new Vector3(0, 1.4f, hd - 0.08f), new Vector3(w - 0.8f, 2.4f, 0.04f), new Color(0.05f, 0.055f, 0.06f), false, Glossy, 0.002f);

            // ---------------------------------------------------------------- the shopfront
            Shopfront(k, root, front, w, h1, kind, frontPaint, type, shopName, shopSub, smashed);

            // ---------------------------------------------------------------- roofs, rainwater, chimney
            float ridge = GableRoof(k, -hw, hw, hd, mainBack, eY, Pitch, 0.24f, pal.wallTag, pal.wall);
            LeanTo(k, -hw, hw, mainBack, h1 + 1.2f, -hd, h1 + 0.05f, 0.22f);
            foreach (float s in new[] { -1f, 1f })
                Slab(k, Near, "LeanToGable", pal.wallTag, new[] { new Vector3(s * hw, h1 + 0.03f, mainBack), new Vector3(s * hw, h1 + 1.17f, mainBack), new Vector3(s * hw, h1 + 0.03f, -hd + 0.22f) }, new Vector3(-0.22f * s, 0f, 0f), pal.wall);
            if (k.Chance(0.65f))
                // MAP010: on its own side of the party wall, not half over the gable at the end of a row
                Chimney(k, (k.Chance(0.5f) ? 1f : -1f) * (hw - 0.6f), (hd + mainBack) * 0.5f, ridge - 0.9f, ridge + k.R(0.9f, 1.2f), 1.0f, 0.58f, k.rng.Next(2, 5), k.Chance(0.25f));
            Rainwater(k, front, -hw, hw, eY - 0.135f, -hw + 0.2f, h1 + 0.45f);
            Rainwater(k, upBack, -hw, hw, eY - 0.135f, 99f, 0.05f, false, false);
            Rainwater(k, back, -hw, hw, h1 + 0.05f - 0.13f, hw - 0.3f, 0.05f, false, false);
            if (k.Chance(0.3f)) k.Piece(L0, "SatDish", front.P(0f, eY - 0.7f, 0f), front.q * Quaternion.Euler(0, k.R(-40f, 40f), 0), Vector3.one);
            if (kind != 2 && k.Chance(0.5f)) k.Piece(L0, "AlarmBox", front.P(hw - 0.55f, h1 + 0.45f, 0f), front.q, Vector3.one);
            k.Finish();

            // ---------------------------------------------------------------- inside (the old shop interior)
            var walls = Node(root, "Walls", new Vector3(0, 0.05f, 0)).transform;
            Wall(walls, new Vector3(-hw + t, 0, pz), new Vector3(hw - t, 0, pz), h1 - 0.05f, 0.12f, new Color(0.78f, 0.77f, 0.72f), new List<Opening> { Opening.Door(w - t * 2f - 1.0f, 1.05f, 2.1f) }, trim);
            Deco(root, "Lino", new Vector3(0, 0.07f, (pz + hd) * 0.5f - 0.3f), new Vector3(w - 0.4f, 0.04f, hd - pz - 0.9f), new Color(0.55f, 0.55f, 0.52f), 0.01f, default, 0f);
            Deco(root, "Floor", new Vector3(0, 0.07f, (pz - hd) * 0.5f), new Vector3(w - 0.4f, 0.04f, pz + hd - 0.3f), FloorWood * 0.7f, 0.01f, default, 0f);
            Deco(root, "Ceiling", new Vector3(0, h1 - 0.02f, 0), new Vector3(w - 0.4f, 0.06f, d - 0.4f), new Color(0.75f, 0.74f, 0.7f), 0.01f, default, 0f);
            ShopInterior(root, ctx, type, w, d, pz, t);
            var f = root.Find("Facade");
            if (!f) f = Node(root, "Facade", new Vector3(0, 0, hd)).transform;
            if (ctx.Chance(0.45f)) Tag(f, new Vector3(0f, h1 + 1.35f, 0.05f), ctx, 1.6f);
        }

        /// <summary>The ground-floor front: pilasters with consoles, fascia and cornice, door lobby, display window.</summary>
        static void Shopfront(Kit k, Transform root, Frame f, float w, float h1, int kind, Color paint, ShopType type, string name, string sub, bool smashed)
        {
            var pal = k.pal;
            float hw = w * 0.5f, pil = 0.36f, fasciaB = 2.72f, fasciaT = h1 + 0.05f;
            float lobbyL = -hw + pil, lobbyR = -1.2f, lobbyD = 0.7f;
            float winL = lobbyR, winR = hw - pil;
            bool modern = kind == 1, vacant = kind == 2;
            string jTag = modern ? "none" : "paint";
            Color jCol = modern ? new Color(0.46f, 0.48f, 0.5f) : paint;
            float jSpec = modern ? Glossy : 0f;
            Color dark = new Color(0.03f, 0.035f, 0.04f);
            // the wall band behind the fascia, across the whole front (solid)
            k.Box(Near, "FasciaWall", pal.wallTag, f.P(0, (fasciaB + fasciaT) * 0.5f, -0.15f), new Vector3(w, fasciaT - fasciaB, 0.3f), pal.wall, f.q, true);
            // pilasters (solid)
            foreach (float s in new[] { -1f, 1f })
            {
                float px = s * (hw - pil * 0.5f);
                k.Box(Near, "Pilaster", modern ? "plaster" : jTag, f.P(px, fasciaB * 0.5f - 0.15f, -0.08f), new Vector3(pil, fasciaB + 0.3f, 0.36f), modern ? pal.wall * 0.9f : jCol, f.q, true, 0f, 0.015f);
                if (!modern)
                {
                    k.Box(L0, "PilasterBase", "paint", f.P(px, 0.25f, 0.12f), new Vector3(pil + 0.06f, 0.5f, 0.06f), jCol * 0.8f, f.q, false, 0f, 0.008f);
                    k.Box(L0, "PilasterCap", "paint", f.P(px, fasciaB - 0.08f, 0.12f), new Vector3(pil + 0.08f, 0.1f, 0.08f), jCol, f.q, false, 0f, 0.008f);
                    k.Piece(L0 | L1, "Console", f.P(px, fasciaB, 0.1f), f.q, Vector3.one, jCol);
                }
            }
            // fascia and cornice
            float fx0 = modern ? -hw : -hw + pil + 0.06f, fx1 = -fx0;
            if (modern)
            {
                // a deep box sign over the old fascia, a shutter box under it
                k.Box(Near, "BoxSign", "plaster", f.P(0, fasciaB + 0.28f + 0.05f, 0.14f), new Vector3(w, 0.86f, 0.28f), new Color(0.2f, 0.2f, 0.22f), f.q, false, 0f, 0.01f);
                var sign = SignPainter.Get(name, type.color * 1.1f, new Color(0.95f, 0.94f, 0.9f), (w - 0.3f) / 0.7f, SignPainter.Style.Box, sub);
                Sign(k, f, root, new Vector3(0, fasciaB + 0.33f, 0.285f), w - 0.3f, 0.7f, sign);
                k.Piece(L0 | L1, "ShutterBox", f.P(0, fasciaB - 0.32f, 0.06f), f.q, new Vector3(w - pil * 2f, 1f, 1f));
            }
            else
            {
                k.Box(Near, "Fascia", jTag, f.P(0, (fasciaB + fasciaT) * 0.5f - 0.02f, 0.05f), new Vector3(fx1 - fx0, fasciaT - fasciaB - 0.04f, 0.1f), jCol * 0.9f, f.q, false, 0f, 0.012f);
                var cb = KitMeshes.BoundsOf("Cornice_shop");
                k.Piece(Near, "Cornice_shop", f.P(cb.center.x < 0 ? hw : -hw, fasciaT, 0f), f.q, new Vector3(w, 1f, 1f), jCol);
                string text = vacant ? "TO LET" : name;
                string line = vacant ? "Retail unit - all enquiries 01792 000 000" : sub;
                var mat = SignPainter.Get(text, vacant ? new Color(0.85f, 0.84f, 0.8f) : jCol * 0.9f, vacant ? new Color(0.65f, 0.1f, 0.08f) : new Color(0.86f, 0.8f, 0.6f),
                    (fx1 - fx0 - 0.2f) / (fasciaT - fasciaB - 0.14f), SignPainter.Style.Painted, line);
                Sign(k, f, root, new Vector3(0, (fasciaB + fasciaT) * 0.5f - 0.02f, 0.102f), fx1 - fx0 - 0.2f, fasciaT - fasciaB - 0.14f, mat);
            }

            // ---------------------------------------------------------------- door lobby
            float lobbyC = (lobbyL + lobbyR) * 0.5f, lobbyW = lobbyR - lobbyL;
            k.Box(L0 | L1, "LobbyFloor", "tiles", f.P(lobbyC, 0.065f, -lobbyD * 0.5f), new Vector3(lobbyW, 0.03f, lobbyD), new Color(0.55f, 0.5f, 0.45f), f.q, false, 0f, 0.002f);
            k.Box(Near, "LobbySoffit", jTag, f.P(lobbyC, 2.56f, -lobbyD * 0.5f), new Vector3(lobbyW, 0.32f, lobbyD), jCol * 0.85f, f.q, false, jSpec, 0.008f);
            // over the door: a transom light
            k.Box(Near, "Transom", jTag, f.P(lobbyC, 2.18f, -lobbyD + 0.03f), new Vector3(lobbyW, 0.06f, 0.08f), jCol, f.q, false, jSpec, 0.006f);
            k.Glass(Near, "TransomGlass", f.P(lobbyC, 2.3f, -lobbyD + 0.03f), new Vector3(lobbyW - 0.04f, 0.18f, 0.012f), f.q);
            // the doors: two glazed leaves wedged open into the shop
            foreach (float s in new[] { -1f, 1f })
            {
                float hingeX = s < 0 ? lobbyL + 0.04f : lobbyR - 0.04f;
                var rot = f.q * Quaternion.Euler(0, s < 0 ? -95f : 95f, 0);
                var hinge = f.P(hingeX, 0.06f, -lobbyD - 0.03f);
                string leaf = modern ? "DoorShop" : "DoorShop";
                k.Piece(L0, leaf, hinge + rot * new Vector3(s < 0 ? -0.36f : 0.36f, 0, 0), rot, new Vector3(lobbyW * 0.5f / 0.92f, 1f, 1f), modern ? null : jCol);
            }
            // the return of the display window along the lobby (stallriser + glass), solid
            k.Box(Near, "Stallriser", modern ? "metal" : "paint", f.P(lobbyR + 0.06f, 0.3f, -lobbyD * 0.5f), new Vector3(0.12f, 0.6f, lobbyD), modern ? new Color(0.3f, 0.31f, 0.32f) : jCol * 0.8f, f.q, false, 0f, 0.008f);
            k.Glass(Near, "ReturnGlass", f.P(lobbyR + 0.06f, 1.4f, -lobbyD * 0.5f), new Vector3(0.02f, 1.6f, lobbyD - 0.06f), f.q);
            k.Box(Near, "ReturnPost", jTag, f.P(lobbyR + 0.06f, 1.35f, -0.04f), new Vector3(0.1f, 2.7f, 0.1f), jCol, f.q, false, jSpec, 0.006f);
            k.Collider("LobbyReturn", f.P(lobbyR + 0.06f, 1.35f, -lobbyD * 0.5f), new Vector3(0.14f, 2.7f, lobbyD), f.q);
            k.Box(L2, "Lobby", "none", f.P(lobbyC, 1.2f, -0.3f), new Vector3(lobbyW, 2.4f, 0.04f), dark, f.q, false, 0f, 0.002f);

            // ---------------------------------------------------------------- display window (a pub: a solid front with sashes)
            float wc = (winL + winR) * 0.5f, ww = winR - winL - 0.12f;
            if (kind == 3)
            {
                var a = new Hole(winL + (winR - winL) * 0.3f, 1.25f, 0.8f, 1.65f);
                var b = new Hole(winL + (winR - winL) * 0.76f, 1.25f, 0.8f, 1.65f);
                // glazed-tile ground floor in the pub's colour, a dressed base, two tall sashes with frosted lower panes
                Wall(k, Near, f, winL, winR, -0.3f, fasciaB, 0.3f, "plaster", jCol * 0.9f, new List<Hole> { a, b }, true);
                k.Box(Near, "Plinth", "kerb", f.P(wc, 0.1f, 0.01f), new Vector3(winR - winL, 0.8f, 0.04f), new Color(0.2f, 0.2f, 0.21f), f.q, false, 0f, 0.006f);
                foreach (var h in new[] { a, b })
                    WindowIn(k, f, h, WinStyle.Sash22, 0.3f, 0.12f, true, "surround", true, new Color(0.42f, 0.4f, 0.36f), new Color(0.12f, 0.12f, 0.12f));
                // the hanging sign on its iron bracket, on the flat's wall
                var hp = f.P(hw - 0.55f, h1 + 0.75f, 0f);
                k.Piece(L0 | L1, "PubBracket", hp, f.q, Vector3.one, jCol);
                var board = SignPainter.Get(name.Replace("THE ", ""), jCol, new Color(0.86f, 0.74f, 0.42f), 0.8f / 0.62f, SignPainter.Style.Board);
                var facade = root.Find("Facade");
                if (!facade) facade = Node(root, "Facade", f.o).transform;
                foreach (float s in new[] { -1f, 1f })
                    SignPainter.Face(facade, "Text_PubSign", hp + f.q * new Vector3(s * 0.032f, -0.28f, 0.55f) - facade.localPosition, f.q * Quaternion.Euler(0, s * 90f, 0), 0.78f, 0.6f, board);
                k.Collider("PubFront", f.P(wc, 1.3f, -0.15f), new Vector3(winR - winL, 2.6f, 0.3f), f.q);
                return;
            }
            float sr = modern ? 0.4f : 0.58f;
            if (modern)
                k.Box(Near, "Stallriser", "metal", f.P(wc, sr * 0.5f, -0.1f), new Vector3(ww + 0.12f, sr, 0.2f), new Color(0.3f, 0.31f, 0.32f), f.q, false, 0f, 0.006f);
            else
            {
                k.Box(Near, "Stallriser", "paint", f.P(wc, sr * 0.5f, -0.1f), new Vector3(ww + 0.12f, sr, 0.2f), jCol * 0.78f, f.q, false, 0f, 0.01f);
                int panels = 3;
                for (int i = 0; i < panels; i++)
                {
                    float px = winL + 0.06f + (ww) * (i + 0.5f) / panels;
                    k.Box(L0, "StallPanel", "paint", f.P(px, sr * 0.5f, 0.005f), new Vector3(ww / panels - 0.14f, sr - 0.16f, 0.02f), jCol * 0.72f, f.q, false, 0f, 0.012f);
                }
                k.Box(Near, "Cill", "paint", f.P(wc, sr + 0.03f, -0.02f), new Vector3(ww + 0.16f, 0.06f, 0.24f), jCol, f.q, false, 0f, 0.008f);
            }
            float gy0 = sr + 0.06f, gy1 = 2.3f, cl0 = 2.36f, cl1 = fasciaB - 0.05f;
            // frame: posts at both ends, transom, head
            foreach (float x in new[] { winL + 0.05f, winR - 0.05f })
                k.Box(Near, "WinPost", jTag, f.P(x, (gy0 + cl1) * 0.5f, -0.12f), new Vector3(0.1f, cl1 - gy0, 0.12f), jCol, f.q, false, jSpec, 0.006f);
            k.Box(Near, "WinTransom", jTag, f.P(wc, 2.33f, -0.12f), new Vector3(ww, 0.06f, 0.12f), jCol, f.q, false, jSpec, 0.006f);
            k.Box(Near, "WinHead", jTag, f.P(wc, cl1 + 0.03f, -0.12f), new Vector3(ww + 0.2f, 0.08f, 0.14f), jCol, f.q, false, jSpec, 0.006f);
            int lights = modern ? 1 : 3;
            for (int i = 1; i < lights; i++)
                k.Box(Near, "Mullion", jTag, f.P(winL + 0.06f + ww * i / lights, (gy0 + gy1) * 0.5f, -0.12f), new Vector3(0.06f, gy1 - gy0, 0.1f), jCol, f.q, false, jSpec, 0.004f);
            if (!modern)
                for (int i = 1; i < 6; i++)
                    k.Box(L0, "ClereBar", "paint", f.P(winL + 0.06f + ww * i / 6f, (cl0 + cl1) * 0.5f, -0.12f), new Vector3(0.03f, cl1 - cl0, 0.05f), jCol, f.q, false, 0f, 0.003f);
            k.Glass(Near, "Clerestory", f.P(wc, (cl0 + cl1) * 0.5f, -0.14f), new Vector3(ww, cl1 - cl0, 0.012f), f.q);
            if (vacant)
                k.Piece(L0 | L1, "Boards0_W", f.P(wc, gy0 - 0.02f, -0.05f), f.q, new Vector3(ww / 1.25f, (gy1 - gy0) / 1.5f, 1f));
            if (!smashed)
            {
                // see-through display glass with the shop behind it (opaque dark glass read as a flat black void: lead
                // review); a third of them have a blind pulled part way down
                k.Glass(Near, "Display", f.P(wc, (gy0 + gy1) * 0.5f, -0.14f), new Vector3(ww, gy1 - gy0, 0.012f), f.q);
                if (k.Chance(0.35f))
                {
                    float drop = k.R(0.5f, 1.3f);
                    k.Box(Near, "Blind", "fabric", f.P(wc, gy1 - drop * 0.5f, -0.2f), new Vector3(ww - 0.06f, drop, 0.01f), new Color(0.62f, 0.56f, 0.44f), f.q, false, 0f, 0f);
                }
            }
            else
            {
                // smashed: jagged pieces left round the frame, glass on the pavement
                for (int i = 0; i < 5; i++)
                {
                    float sx = k.R(0.15f, 0.5f), sy = k.R(0.2f, 0.7f);
                    bool left = k.Chance(0.5f), low = k.Chance(0.5f);
                    float x = left ? winL + 0.1f + sx * 0.5f : winR - 0.1f - sx * 0.5f;
                    float y = low ? gy0 + sy * 0.5f : gy1 - sy * 0.5f;
                    k.Glass(L0, "Shard", f.P(x, y, -0.14f), new Vector3(sx * 0.6f, sy * 0.6f, 0.008f), f.q * Quaternion.Euler(0, 0, k.R(-20f, 20f)));
                }
                for (int i = 0; i < 14; i++)
                    k.Box(L0, "GlassBits", "none", f.P(k.R(winL, winR), 0.02f, k.R(0.1f, 1.4f)), new Vector3(k.R(0.03f, 0.1f), 0.006f, k.R(0.03f, 0.08f)), new Color(0.3f, 0.33f, 0.35f), f.q * Quaternion.Euler(0, k.R(0, 180), 0), false, Glossy, 0.001f);
            }
            k.Collider("DisplayWindow", f.P(wc, 1.35f, -0.12f), new Vector3(ww + 0.12f, 2.7f, 0.2f), f.q);
            if (modern)
            {
                // the shutter: down over the window, part down over the door, or up in its box
                float r = (float)k.rng.NextDouble();
                if (r < 0.5f)
                {
                    float bottom = r < 0.3f ? gy0 - 0.1f : k.R(1.0f, 1.8f);
                    k.Piece(L0 | L1, "Shutter", f.P(wc, fasciaB - 0.32f, 0.02f), f.q, new Vector3(ww + 0.12f, fasciaB - 0.32f - bottom, 1f));
                }
                if (k.Chance(0.35f))
                    k.Piece(L0 | L1, "Shutter", f.P(lobbyC, fasciaB - 0.32f, 0.02f), f.q, new Vector3(lobbyW, fasciaB - 0.32f - 2.2f, 1f));
            }
        }

        static void Sign(Kit k, Frame f, Transform root, Vector3 local, float w, float h, Material mat)
        {
            // under Facade as "Text_..." so a section that paints its own signs (the riverside) can swap it
            var facade = root.Find("Facade");
            if (!facade) facade = Node(root, "Facade", f.o).transform;
            var face = SignPainter.Face(facade, "Text_Sign", f.q * (local) + f.o - facade.localPosition, f.q, w, h, mat);
        }
    }
}
