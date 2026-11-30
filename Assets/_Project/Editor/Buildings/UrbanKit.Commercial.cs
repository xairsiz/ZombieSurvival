using System.Collections.Generic;
using UnityEngine;
using static ZS.EditorTools.BuildKit;
using static ZS.EditorTools.HouseKit;

namespace ZS.EditorTools
{
    /// <summary>
    /// Morriston's bigger buildings from real OSM footprints (supermarket, bank, post office, housing office, vets,
    /// bingo, MOT centre) from the rework-2 kit: post-war brick, render or concrete-panel fronts with real reveals,
    /// aluminium shop glazing, uPVC windows upstairs, a parapet with a coping, a painted fascia with an invented name,
    /// rainwater goods and roof plant. The interiors (shelves, back of house, counter) are the old ones.
    /// </summary>
    public static partial class UrbanKit
    {
        /// <summary>Real businesses and brands in the OSM names become invented ones (W13: no real names on signs).</summary>
        public static string FictionalSign(string sign)
        {
            if (string.IsNullOrEmpty(sign)) return sign;
            string s = sign.ToUpperInvariant();
            if (s.Contains("ICELAND")) return "FREEZE FOODS";
            if (s.Contains("MATALAN")) return "BARGAIN BARN";
            if (s.Contains("SPAR")) return "DAILY MART";
            if (s.Contains("LIDL") || s.Contains("ALDI") || s.Contains("TESCO") || s.Contains("CO-OP")) return "VALLEY FOODSTORE";
            if (s.Contains("LLOYDS") || s.Contains("BARCLAYS") || s.Contains("HSBC") || s.Contains("NATWEST") || s.Contains("BANK")) return "CAMBRIAN BANK";
            if (s.Contains("JOBCENTRE")) return "EMPLOYMENT OFFICE";
            if (s.Contains("POST")) return "POST & PARCELS";
            if (s.Contains("KEBAB")) return "KEBAB HOUSE";
            if (s.Contains("LATE")) return "LATE SHOP";
            if (s.Contains("GROOM") || s.Contains("SMOXIE")) return "DOG GROOMING";
            if (s.Contains("HOUSING")) return "HOUSING OFFICE";
            if (s.Contains("BOWLS")) return "BOWLS CLUB";
            if (s.Contains("BINGO")) return "BINGO";
            if (s.Contains("VET")) return "VETS";
            if (s.Contains("MOT")) return "MOT CENTRE";
            if (s == "STORE" || s == "STORES" || s == "SHOP") return s;
            // anything else came from a map name (a real place, often cut to its first word, "MORRISTON"): no sign
            return null;
        }

        static void CommercialKit(Transform root, BuildCtx ctx, float w, float d, string sign, Color signColor, Color wallTint, string loot, int storeys, bool shelves)
        {
            w = Mathf.Clamp(w, 6f, 60f); d = Mathf.Clamp(d, 6f, 50f);
            var rng = new System.Random(ctx.rng.Next());
            float h = 3.9f, hw = w * 0.5f, hd = d * 0.5f, t = 0.3f;
            float top = h + 0.1f + (storeys - 1) * 3.2f, parapet = top + 0.85f;
            var pal = new Palette();
            double r = rng.NextDouble();
            if (r < 0.4) { pal.wallTag = "brick"; pal.wall = new Color(0.52f, 0.32f, 0.26f) * (0.9f + (float)rng.NextDouble() * 0.2f); }
            else if (r < 0.7) { pal.wallTag = "render"; pal.wall = Color.Lerp(wallTint, new Color(0.66f, 0.64f, 0.6f), 0.5f); }
            else { pal.wallTag = "concretewall"; pal.wall = new Color(0.68f, 0.67f, 0.63f); }
            pal.dressTag = "kerb"; pal.dress = new Color(0.7f, 0.69f, 0.66f);
            pal.joinery = new Color(0.82f, 0.82f, 0.8f);
            var k = new Kit(root, pal, rng);
            Solid(root, "Foundation", new Vector3(0, -1.45f, 0), new Vector3(w, 3f, d), Stone * 0.85f, 0.03f);

            // ---------------------------------------------------------------- front: shop glazing, the door, windows above
            var front = Frame.Front(hd);
            var door = new Hole(0f, 2.4f, 0f, 2.6f);
            var holes = new List<Hole> { door };
            var ground = new List<Hole>();
            int nWin = Mathf.Max(1, Mathf.FloorToInt(w / 6f));
            for (int i = 0; i < nWin; i++)
            {
                float x = (i + 0.5f) * w / nWin - hw;
                if (Mathf.Abs(x) > 2.4f) ground.Add(new Hole(x, Mathf.Min(2.6f, w / nWin - 1.2f), 0.7f, 1.9f));
            }
            holes.AddRange(ground);
            var upper = new List<Hole>();
            for (int s = 1; s < storeys; s++)
            {
                int n = Mathf.Max(1, Mathf.FloorToInt(w / 3.2f));
                for (int i = 0; i < n; i++) upper.Add(new Hole((i + 0.5f) * w / n - hw, 1.3f, h + 0.1f + (s - 1) * 3.2f + 0.9f, 1.4f));
            }
            holes.AddRange(upper);
            Wall(k, Near, front, -hw, hw, -0.3f, parapet, t, pal.wallTag, pal.wall, holes, true);
            bool upvc = k.Chance(0.6f);
            foreach (var g in ground)
                WindowIn(k, front, g, k.Chance(0.3f) ? WinStyle.Boarded : k.Chance(0.3f) ? WinStyle.Broken : WinStyle.Upvc, t, 0.12f, true, "none", false, Clear);   // see the shop floor
            foreach (var u in upper)
                WindowIn(k, front, u, upvc ? WinStyle.Upvc : WinStyle.Sash11, t, 0.14f, true, "lintel", true);
            FrontDoor(k, front, new Hole(0f, 2.4f, 0f, 2.6f), t, true, "DoorShop", pal.door, "none", true);
            // fascia band with the name over the ground floor
            string name = FictionalSign(sign);
            if (!string.IsNullOrEmpty(name))
            {
                float sw = Mathf.Min(w - 1f, Mathf.Max(4f, name.Length * 0.45f + 1.5f));
                k.Box(Near, "Fascia", "paint", front.P(0f, h - 0.3f, 0.08f), new Vector3(sw + 0.2f, 0.85f, 0.16f), signColor * 0.9f, front.q, false, 0f, 0.012f);
                var mat = SignPainter.Get(name, signColor * 0.9f, new Color(0.93f, 0.92f, 0.88f), sw / 0.7f, SignPainter.Style.Box);
                var facade = root.Find("Facade");
                if (!facade) facade = Node(root, "Facade", new Vector3(0, 0, hd)).transform;
                SignPainter.Face(facade, "Text_Sign", new Vector3(0f, h - 0.3f, 0.165f), Quaternion.identity, sw, 0.7f, mat);
            }
            // a canopy over the door
            k.Box(Near, "Canopy", "metal", front.P(0f, 2.9f, 0.55f), new Vector3(3.4f, 0.12f, 1.1f), new Color(0.3f, 0.32f, 0.34f), front.q, false, 0f, 0.01f);

            // ---------------------------------------------------------------- sides and back
            foreach (float sgn in new[] { -1f, 1f })
            {
                var side = new Frame(new Vector3(sgn * hw, 0, 0), sgn > 0 ? 90f : -90f);
                var sh = new List<Hole>();
                for (float s = 3f; s < d - 3f; s += 6f) sh.Add(new Hole(s - hd, 1.4f, 1.2f, 1.2f));
                Wall(k, Near, side, -hd + t, hd - t, -0.3f, parapet, t, pal.wallTag, pal.wall, new List<Hole>(sh), true);
                foreach (var hs in sh) WindowIn(k, side, hs, k.Chance(0.5f) ? WinStyle.Boarded : WinStyle.Upvc, t, 0.12f, true, "none", true);
            }
            var back = Frame.Back(-hd);
            var bd = new Hole(-w * 0.3f, 1.3f, 0f, 2.525f);
            Wall(k, Near, back, -hw, hw, -0.3f, parapet, t, pal.wallTag, pal.wall, new List<Hole> { bd }, true);
            FrontDoor(k, back, bd, t, true, "DoorPanel4", new Color(0.25f, 0.27f, 0.3f), "none", false);
            if (storeys > 1)
                k.Box(Near, "UpperFloors", pal.wallTag, new Vector3(0, (h + 0.1f + top) * 0.5f, 0), new Vector3(w - t * 2f, top - h - 0.1f, d - t * 2f), pal.wall, true);
            // far version
            k.Box(L2, "Body", pal.wallTag, new Vector3(0, (parapet - 0.3f) * 0.5f, 0), new Vector3(w, parapet + 0.3f, d), pal.wall, false, 0f, 0f);

            // ---------------------------------------------------------------- roof
            k.Box(All, "Roof", "concrete", new Vector3(0, top + 0.05f, 0), new Vector3(w - t, 0.2f, d - t), new Color(0.3f, 0.3f, 0.3f), false, 0f, 0f);
            foreach (var (c, s) in new[] { (new Vector3(0, parapet + 0.04f, hd - t * 0.5f), new Vector3(w + 0.06f, 0.08f, t + 0.08f)), (new Vector3(0, parapet + 0.04f, -hd + t * 0.5f), new Vector3(w + 0.06f, 0.08f, t + 0.08f)),
                                           (new Vector3(hw - t * 0.5f, parapet + 0.04f, 0), new Vector3(t + 0.08f, 0.08f, d)), (new Vector3(-hw + t * 0.5f, parapet + 0.04f, 0), new Vector3(t + 0.08f, 0.08f, d)) })
                k.Box(Near, "Coping", "kerb", c, s, pal.dress, false, 0f, 0.01f);
            k.Box(L0, "RoofPlant", "metal", new Vector3(w * 0.2f, top + 0.6f, -d * 0.15f), new Vector3(1.6f, 1.0f, 1.1f), new Color(0.6f, 0.62f, 0.63f), false, 0f, 0.02f);
            k.Box(L0, "RoofPlant", "metal", new Vector3(-w * 0.25f, top + 0.4f, d * 0.2f), new Vector3(1.0f, 0.6f, 0.8f), new Color(0.55f, 0.57f, 0.58f), false, 0f, 0.02f);
            // a parapet outlet into a rainwater head and a pipe down the front corner
            Rainwater(k, front, hw - 0.6f, hw - 0.05f, parapet - 0.35f, hw - 0.3f, 0.05f, true, false);
            k.Finish();

            // ---------------------------------------------------------------- inside (the old interior)
            Deco(root, "Floor", new Vector3(0, 0.07f, 0), new Vector3(w - 0.6f, 0.04f, d - 0.6f), new Color(0.55f, 0.55f, 0.52f), 0.01f, default, 0f);
            Deco(root, "Ceiling", new Vector3(0, h + 0.05f, 0), new Vector3(w - 0.6f, 0.1f, d - 0.6f), new Color(0.85f, 0.84f, 0.8f), 0.02f, default, 0f);
            var f = root.Find("Facade");
            if (!f) f = Node(root, "Facade", new Vector3(0, 0, hd)).transform;
            if (ctx.Chance(0.6f)) Tag(f, new Vector3((ctx.Chance(0.5f) ? -1f : 1f) * Mathf.Min(hw - 1.2f, 2.3f), 1.5f, 0.05f), ctx, 1.6f);
            CommercialInterior(root, ctx, w, d, h, wallTint, loot, shelves, signColor);
        }
    }
}
