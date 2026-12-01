using System.Collections.Generic;
using UnityEngine;
using static ZS.EditorTools.BuildKit;
using static ZS.EditorTools.HouseKit;

namespace ZS.EditorTools
{
    /// <summary>
    /// The rest of Morriston's building types from the rework-2 kit (MAP007, R3 "fix the class"): the 1960s bungalows
    /// up the hill (enterable, same plan and interior as before) and St John's church on the Cross (closed, as before).
    /// </summary>
    public static partial class UrbanKit
    {
        // ------------------------------------------------------------------ bungalow
        static void BungalowKit(Transform root, BuildCtx ctx, Color wallTint, Color roof, int style)
        {
            var rng = new System.Random(ctx.rng.Next());
            float w = BungalowWidth, d = BungalowDepth, h = 2.6f, hw = w * 0.5f, hd = d * 0.5f, t = 0.25f;
            bool brick = rng.NextDouble() < 0.6;
            var pal = new Palette
            {
                wallTag = brick ? "brick" : "render",
                wall = brick ? new Color(0.55f, 0.36f, 0.28f) : Color.Lerp(wallTint, new Color(0.64f, 0.62f, 0.57f), 0.5f),
                dressTag = "kerb", dress = new Color(0.68f, 0.67f, 0.64f),
                stackTag = "brick", stack = new Color(0.52f, 0.33f, 0.26f),
                slate = Color.Lerp(roof, new Color(0.34f, 0.32f, 0.31f), 0.5f),
                ridge = roof * 0.9f,
                door = WelshDoors[rng.Next(WelshDoors.Length)],
            };
            var k = new Kit(root, pal, rng);
            Solid(root, "Foundation", new Vector3(0, -1.45f, 0), new Vector3(w, 3f, d), Brick * 0.9f, 0.03f);
            float top = h + 0.05f;
            // front: the door 44% along (the map's door lane), a wide window each side
            var front = Frame.Front(hd);
            var door = new Hole(-hw + w * 0.44f, 1.15f, 0f, 2.3f);
            var wl = new Hole(-hw + w * 0.17f, 1.8f, 0.9f, 1.2f);
            var wr = new Hole(-hw + w * 0.8f, 1.6f, 0.9f, 1.2f);
            Wall(k, Near, front, -hw, hw, -0.3f, top, t, pal.wallTag, pal.wall, new List<Hole> { door, wl, wr }, true);
            var style0 = k.Chance(0.75f) ? WinStyle.Upvc : WinStyle.Boarded;
            WindowIn(k, front, wl, style0, t, 0.1f, true, brick ? "brick" : "none", false);
            WindowIn(k, front, wr, k.Chance(0.8f) ? style0 : WinStyle.Broken, t, 0.1f, true, brick ? "brick" : "none", false);
            bool hung = FrontDoor(k, front, door, t, true, "DoorUpvc", pal.door, "none", true);
            // a flat canopy over the door on two brackets
            k.Box(Near, "Canopy", "plaster", front.P(door.x, door.Top + 0.22f, 0.4f), new Vector3(door.w + 0.6f, 0.1f, 0.8f), new Color(0.75f, 0.75f, 0.73f), front.q, false, 0f, 0.01f);
            // back: kitchen window and back door; sides: one window each
            var back = Frame.Back(-hd);
            var bw = new Hole(-(hw - w * 0.25f), 1.2f, 1.0f, 1.1f);
            var bd = new Hole(-(hw - w * 0.7f), 1.0f, 0f, 2.3f);
            Wall(k, Near, back, -hw, hw, -0.3f, top, t, pal.wallTag, pal.wall, new List<Hole> { bw, bd }, true);
            WindowIn(k, back, bw, WinStyle.Upvc, t, 0.1f, true, "none", false);
            FrontDoor(k, back, bd, t, true, "DoorUpvc", new Color(0.82f, 0.82f, 0.8f), "none", false);
            foreach (float s in new[] { -1f, 1f })
            {
                var sf = Frame.Side(s * hw);
                var sw = new Hole(0f, 1.2f, 1.0f, 1.1f);
                Wall(k, Near, sf, -hd + t, hd - t, -0.3f, top, t, pal.wallTag, pal.wall, new List<Hole> { sw }, true);
                WindowIn(k, sf, sw, k.Chance(0.3f) ? WinStyle.Boarded : WinStyle.Upvc, t, 0.1f, true, "none", false);
            }
            // a rendered bungalow sits on a brick base course (split round the door)
            if (!brick)
            {
                float dl = door.x - door.w * 0.5f - 0.1f, dr = door.x + door.w * 0.5f + 0.1f;
                foreach (var (a, b) in new[] { (-hw, dl), (dr, hw) })
                    k.Box(Near, "Plinth", "brick", front.P((a + b) * 0.5f, 0.1f, 0.01f), new Vector3(b - a, 0.8f, 0.04f), new Color(0.52f, 0.33f, 0.26f), front.q, false, 0f, 0.006f);
            }
            k.Box(L2, "Body", pal.wallTag, new Vector3(0, (top - 0.3f) * 0.5f, 0), new Vector3(w, top + 0.3f, d), pal.wall, false, 0f, 0f);
            float ridge = GableRoof(k, -hw, hw, hd, -hd, top, 30f, 0.35f, pal.wallTag, pal.wall);
            Chimney(k, -hw + 1.3f, 0f, ridge - 0.7f, ridge + 0.8f, 0.6f, 0.6f, k.rng.Next(1, 3), k.Chance(0.4f));
            Rainwater(k, front, -hw, hw, top - 0.13f, hw - 0.25f);
            Rainwater(k, back, -hw, hw, top - 0.13f, hw - 0.25f, 0.05f, false, false);
            if (k.Chance(0.3f)) k.Piece(L0, "SatDish", front.P(-hw + 0.8f, top - 0.6f, 0f), front.q * Quaternion.Euler(0, k.R(-40f, 40f), 0), Vector3.one);
            k.Finish();

            // inside: floor, ceiling and the old plan (living room and kitchen on the left, bedroom on the right)
            Deco(root, "Floor", new Vector3(0, 0.07f, 0), new Vector3(w - 0.5f, 0.04f, d - 0.5f), FloorWood * 0.8f, 0.01f, default, 0f);
            Deco(root, "Ceiling", new Vector3(0, top + 0.02f, 0), new Vector3(w - 0.5f, 0.06f, d - 0.5f), new Color(0.88f, 0.87f, 0.84f), 0.01f, default, 0f);
            var walls = Node(root, "Walls", new Vector3(0, 0.05f, 0)).transform;
            BungalowInterior(root, ctx, walls, w, d, h, t, style);
            var f = Node(root, "Facade", new Vector3(0, 0, hd)).transform;
            if (ctx.Chance(0.3f)) Tag(f, new Vector3(hw - 4.4f, 1.5f, 0.05f), ctx, 1.2f);
        }

        // ------------------------------------------------------------------ St John's (closed)
        static void ChurchKit(Transform root, BuildCtx ctx, float w, float d)
        {
            w = Mathf.Clamp(w, 6f, 14f); d = Mathf.Clamp(d, 10f, 26f);
            var rng = new System.Random(ctx.rng.Next());
            var pal = new Palette
            {
                wallTag = "stone", wall = new Color(0.47f, 0.48f, 0.47f), dressTag = "kerb", dress = new Color(0.66f, 0.64f, 0.6f),
                stackTag = "stone", slate = new Color(0.3f, 0.32f, 0.36f), joinery = new Color(0.3f, 0.24f, 0.18f), door = new Color(0.25f, 0.17f, 0.11f),
            };
            var k = new Kit(root, pal, rng);
            float h = 6f, hw = w * 0.5f, hd = d * 0.5f, t = 0.6f;
            Solid(root, "Foundation", new Vector3(0, -1.45f, 0), new Vector3(w, 3f, d), Stone * 0.8f, 0.03f);
            k.Collider("NaveCollider", new Vector3(0, h * 0.5f, 0), new Vector3(w, h, d));
            k.Box(Near, "Body", pal.wallTag, new Vector3(0, (h - 0.3f) * 0.5f, 0), new Vector3(w - t * 2f, h + 0.3f, d - t * 2f), pal.wall);
            // the long walls: tall round-headed windows between buttresses
            int bays = Mathf.Max(2, Mathf.FloorToInt(d / 3.6f));
            foreach (float s in new[] { -1f, 1f })
            {
                var side = Frame.Side(s * hw);
                var hs = new List<Hole>();
                for (int i = 0; i < bays; i++) hs.Add(new Hole(-hd + d * (i + 0.5f) / bays, 0.9f, 1.6f, 2.6f));
                Wall(k, Near, side, -hd, hd, -0.3f, h, t, pal.wallTag, pal.wall, new List<Hole>(hs), false);
                foreach (var hh in hs) ChapelWindow(k, side, hh, t, false);
                for (int i = 0; i <= bays; i++)
                {
                    float x = -hd + d * i / bays;
                    k.Box(Near, "Buttress", pal.wallTag, side.P(x, 1.6f, 0.3f), new Vector3(0.6f, 3.8f, 0.6f), pal.wall, side.q, false, 0f, 0.02f);
                    k.Box(Near, "Weathering", pal.dressTag, side.P(x, 3.55f, 0.32f), new Vector3(0.66f, 0.12f, 0.66f), pal.dress, side.q * Quaternion.Euler(-20f, 0, 0), false, 0f, 0.01f);
                }
                Rainwater(k, side, -hd, hd, h - 0.15f, hd - 0.4f);
            }
            // the east end: one big window
            var east = Frame.Back(-hd);
            var ew = new Hole(0f, 1.6f, 2.0f, 3.4f);
            Wall(k, Near, east, -hw, hw, -0.3f, h, t, pal.wallTag, pal.wall, new List<Hole> { ew }, false);
            ChapelWindow(k, east, ew, t, false);
            var west = Frame.Front(hd);
            Wall(k, Near, west, -hw, hw, -0.3f, h, t, pal.wallTag, pal.wall, null, false);
            k.Box(L2, "Nave", pal.wallTag, new Vector3(0, (h - 0.3f) * 0.5f, 0), new Vector3(w, h + 0.3f, d), pal.wall, false, 0f, 0f);
            ChapelRoof(k, 0f, w, hd, -hd, h, 47f);

            // the west tower: stages, belfry louvres, a boarded door (the police made it a post), and the spire
            var tc = new Vector3(0, 0, hd + 1.8f);
            float th = 14f, tw = 3.6f;
            k.Box(All, "Tower", pal.wallTag, tc + Vector3.up * (th - 0.3f) * 0.5f, new Vector3(tw, th + 0.3f, tw), pal.wall, true, 0f, 0.02f);
            foreach (float y in new[] { 4.6f, 9.4f, th - 0.15f })
                k.Box(Near, "StringCourse", pal.dressTag, tc + Vector3.up * y, new Vector3(tw + 0.2f, 0.22f, tw + 0.2f), pal.dress, false, 0f, 0.02f);
            for (int i = 0; i < 4; i++)
            {
                var f = new Frame(tc + Quaternion.Euler(0, i * 90f, 0) * new Vector3(0, 0, tw * 0.5f), i * 90f);
                k.Piece(Near, "ArchSurround", f.P(0, 10.2f, 0f), f.q, new Vector3(0.9f / 1.3f, 2.6f / 3.3f, 1f), null, null, pal.dressTag, pal.dress);
                k.Box(Near, "BelfryDark", "none", f.P(0, 11.3f, 0.005f), new Vector3(0.9f, 2.0f, 0.02f), new Color(0.02f, 0.02f, 0.02f), f.q, false, 0f, 0.002f);
                for (int j = 0; j < 6; j++)
                    k.Box(L0, "Louvre", "planks", f.P(0, 10.45f + j * 0.3f, 0.04f), new Vector3(0.85f, 0.05f, 0.16f), new Color(0.35f, 0.3f, 0.25f), f.q * Quaternion.Euler(35f, 0, 0), false, 0f, 0.004f);
            }
            var df = new Frame(tc + new Vector3(0, 0, tw * 0.5f), 0f);
            k.Piece(Near, "ArchSurround", df.P(0, 0f, 0f), df.q, new Vector3(1.3f / 1.3f, 2.6f / 3.3f, 1f), null, null, pal.dressTag, pal.dress);
            k.Piece(L0, "DoorPanel4", df.P(0, 0f, 0.02f), df.q, new Vector3(1.2f / 0.86f, 2.2f / 2.04f, 1f), pal.door);
            for (int i = 0; i < 3; i++)
                k.Box(L0, "Board", "planks", df.P(0, 0.7f + i * 0.7f, 0.1f), new Vector3(1.6f, 0.18f, 0.04f), new Color(0.5f, 0.42f, 0.3f), df.q * Quaternion.Euler(0, 0, k.R(-10f, 10f)), false, 0f, 0.004f);
            k.Piece(All, "Steeple", tc + Vector3.up * th, Quaternion.Euler(0, 22.5f, 0), new Vector3(2.1f, 11f, 2.1f));
            k.Piece(L0 | L1, "Finial", tc + Vector3.up * (th + 10.7f), Quaternion.identity, Vector3.one);
            k.Finish();
            var tower = Node(root, "Tower", tc).transform;
            Text(ctx, tower, "SOS", new Vector3(0, 4.2f, tw * 0.5f + 0.06f), 180, 0.6f, SprayB);
        }
    }
}
