using System.Collections.Generic;
using UnityEngine;
using static ZS.EditorTools.BuildKit;

namespace ZS.EditorTools
{
    /// <summary>
    /// Welsh-town building kit: terraced houses, shop units and Morriston landmarks, dressed for the apocalypse.
    /// Everything faces +Z (front door on the +Z side), origin = ground level at the footprint centre.
    /// Furniture goes under a "Furniture" child so each piece stays separately movable in the prefab.
    /// </summary>
    public static partial class UrbanKit
    {
        // grimy Welsh palette
        public static readonly Color[] Renders =
        {
            new Color(0.56f, 0.54f, 0.5f), new Color(0.78f, 0.74f, 0.63f), new Color(0.58f, 0.65f, 0.7f), new Color(0.76f, 0.62f, 0.58f),
            new Color(0.6f, 0.67f, 0.57f), new Color(0.8f, 0.74f, 0.5f), new Color(0.52f, 0.33f, 0.27f), new Color(0.8f, 0.79f, 0.75f),
            new Color(0.66f, 0.6f, 0.68f), new Color(0.47f, 0.47f, 0.48f)
        };
        public static readonly Color Slate = new Color(0.27f, 0.29f, 0.32f);
        public static readonly Color Stone = new Color(0.62f, 0.6f, 0.55f);
        public static readonly Color Brick = new Color(0.5f, 0.3f, 0.24f);
        public static readonly Color Boards = new Color(0.52f, 0.4f, 0.27f);
        public static readonly Color DarkGlass = new Color(0.16f, 0.2f, 0.22f);
        public static readonly Color Spray = new Color(0.8f, 0.15f, 0.12f);
        public static readonly Color SprayB = new Color(0.9f, 0.9f, 0.85f);
        public static readonly Color[] DoorColors = { new Color(0.55f, 0.15f, 0.14f), new Color(0.16f, 0.26f, 0.45f), new Color(0.2f, 0.36f, 0.25f), new Color(0.12f, 0.12f, 0.13f), new Color(0.75f, 0.72f, 0.66f) };
        static readonly string[] Graffiti = { "HELP", "RUN", "NO FOOD", "DEAD", "GO WEST", "INFECTED", "STAY OUT", "SOS", "GOD HELP US" };

        public static Transform Furniture(Transform root)
        {
            var f = root.Find("Furniture");
            return f ? f : Node(root, "Furniture", Vector3.zero).transform;
        }

        // ------------------------------------------------------------------ facade details
        static void Window(Transform p, Vector3 c, float w, float h, Color trim, BuildCtx ctx, int state)
        {
            // state 0 = dark glass, 1 = boarded, 2 = broken
            Deco(p, "Sill", c + new Vector3(0, -h * 0.5f - 0.05f, 0.04f), new Vector3(w + 0.2f, 0.08f, 0.14f), trim, 0.02f);
            Deco(p, "Lintel", c + new Vector3(0, h * 0.5f + 0.06f, 0.02f), new Vector3(w + 0.16f, 0.12f, 0.08f), trim, 0.02f);
            Deco(p, "Glass", c, new Vector3(w, h, 0.04f), DarkGlass, 0.01f, default, 0.4f, 0.6f);
            Deco(p, "Mullion", c + new Vector3(0, 0, 0.025f), new Vector3(0.05f, h, 0.02f), trim, 0.01f);
            if (state == 1)
            {
                for (int i = 0; i < 3; i++)
                    Deco(p, "Board", c + new Vector3(0, -h * 0.3f + i * h * 0.3f, 0.06f), new Vector3(w + 0.15f, 0.16f, 0.03f), Boards * ctx.R(0.85f, 1.1f), 0.01f, new Vector3(0, 0, ctx.R(-8f, 8f)));
            }
            else if (state == 2)
                Deco(p, "Hole", c + new Vector3(ctx.R(-0.2f, 0.2f), ctx.R(-0.2f, 0.2f), 0.03f), new Vector3(w * 0.45f, h * 0.4f, 0.01f), new Color(0.05f, 0.05f, 0.06f), 0.03f, new Vector3(0, 0, ctx.R(0, 90f)), 0f);
        }

        /// <summary>Spray-painted rescue "X" (search-and-rescue mark) or a word.</summary>
        static void Tag(Transform p, Vector3 c, BuildCtx ctx, float maxWidth = 1.05f)
        {
            // sprayed lettering (decals baked from graffiti fonts); block letters only if the fonts are missing
            if (GraffitiKit.Ready) { GraffitiKit.Tag(p, new Vector3(c.x, c.y, 0.035f), ctx.R(0.75f, 1.15f), ctx, -1, maxWidth); return; }
            if (ctx.Chance(0.5f))
            {
                Deco(p, "SprayX1", c, new Vector3(0.9f, 0.08f, 0.01f), Spray, 0.01f, new Vector3(0, 0, 45), 0f);
                Deco(p, "SprayX2", c, new Vector3(0.9f, 0.08f, 0.01f), Spray, 0.01f, new Vector3(0, 0, -45), 0f);
            }
            else
            {
                var word = ctx.Pick(Graffiti);
                Text(ctx, p, word, c, 180, 0.28f, ctx.Chance(0.5f) ? Spray : SprayB);
            }
        }

        static void Grime(Transform p, float w, float h, float zFront)
        {
            // This used to put a dark 0.7 m band along the foot of every facade. In play it read as a black bar
            // under the houses, so it is gone; the wall textures carry the dirt now.
        }

        // ------------------------------------------------------------------ terraced house
        public const float TerraceWidth = 5.4f, TerraceDepth = 8.6f, FloorH = 2.8f;

        /// <summary>Two-storey Welsh terraced house. open = enterable ground floor with searchable furniture.</summary>
        public static void TerraceHouse(Transform root, BuildCtx ctx, Color wall, Color trim, bool open, bool garden, int style = 0, int facade = 0)
        {
            // rework 2: the building kit (Editor/Buildings) builds the house when its Blender pieces are there
            if (KitMeshes.Ready) { TerraceHouseKit(root, ctx, wall, trim, open, garden, style, facade); return; }
            float w = TerraceWidth, d = TerraceDepth, h = FloorH * 2f;
            float hd = d * 0.5f, hw = w * 0.5f;
            var door = ctx.Pick(DoorColors);
            float doorX = -hw + 1.05f;

            // deep foundation so the house sits cleanly on sloped streets
            Solid(root, "Foundation", new Vector3(0, -1.45f, 0), new Vector3(w, 3f, d), Stone * 0.85f, 0.03f);
            if (!open)
            {
                Solid(root, "Shell", new Vector3(0, h * 0.5f + 0.05f, 0), new Vector3(w, h, d), wall, 0.04f);
            }
            else
            {
                var walls = Node(root, "Walls", new Vector3(0, 0.05f, 0)).transform;
                float t = 0.22f;
                Wall(walls, new Vector3(-hw, 0, hd - t / 2), new Vector3(hw, 0, hd - t / 2), FloorH, t, wall,
                    new List<Opening> { Opening.Door(doorX + hw, 1.35f, 2.2f), Opening.Window(hw + 0.95f, 1.6f, 1.25f, 0.85f) }, trim);
                Wall(walls, new Vector3(hw, 0, -hd + t / 2), new Vector3(-hw, 0, -hd + t / 2), FloorH, t, wall, new List<Opening> { Opening.Window(hw - 1.3f, 1.1f, 1.1f, 1f) }, trim);
                Wall(walls, new Vector3(-hw + t / 2, 0, -hd + t), new Vector3(-hw + t / 2, 0, hd - t), FloorH, t, wall * 0.97f, null, trim);
                Wall(walls, new Vector3(hw - t / 2, 0, hd - t), new Vector3(hw - t / 2, 0, -hd + t), FloorH, t, wall * 0.97f, null, trim);
                // upper storey is closed off (solid block)
                Solid(root, "UpperFloor", new Vector3(0, FloorH + FloorH * 0.5f + 0.05f, 0), new Vector3(w, FloorH, d), wall, 0.04f);
                Deco(root, "Ceiling", new Vector3(0, FloorH + 0.02f, 0), new Vector3(w - 0.4f, 0.06f, d - 0.4f), new Color(0.72f, 0.7f, 0.65f), 0.01f, default, 0f);
                Deco(root, "Floor", new Vector3(0, 0.07f, 0), new Vector3(w - 0.4f, 0.04f, d - 0.4f), FloorWood * 0.85f, 0.01f, default, 0f);
                // inner wall between front room and kitchen
                Wall(walls, new Vector3(-hw + 0.22f, 0, -0.6f), new Vector3(hw - 0.22f, 0, -0.6f), FloorH, 0.12f, wall * 0.9f, new List<Opening> { Opening.Door(2.0f, 1.35f) }, trim);
                InteriorSkin(root, w, d, style);
                if (style == SafehouseStyle) SafehouseInterior(root, ctx, w, d);
                else
                {
                    Interior(root, ctx, w, d, style);
                    // kicked-in front door lying in the hall
                    Deco(root, "BrokenDoor", new Vector3(doorX + 0.2f, 0.12f, hd - 1.3f), new Vector3(0.95f, 0.06f, 2.0f), door, 0.02f, new Vector3(0, ctx.R(-20, 20), 3f));
                }
            }

            // facade (front, +Z)
            var f = Node(root, "Facade", new Vector3(0, 0, hd)).transform;
            if (!open)
            {
                Deco(f, "Door", new Vector3(doorX, 1.1f, 0.03f), new Vector3(1.0f, 2.1f, 0.06f), door, 0.02f);
                Deco(f, "Knob", new Vector3(doorX + 0.35f, 1.1f, 0.07f), new Vector3(0.05f, 0.05f, 0.03f), new Color(0.7f, 0.6f, 0.3f), 0.01f, default, 1f, 0.7f);
                Window(f, new Vector3(hw - 1.9f, 1.45f, 0.02f), 1.6f, 1.25f, trim, ctx, ctx.Chance(0.45f) ? 1 : ctx.Chance(0.3f) ? 2 : 0);
            }
            Deco(f, "DoorFrame", new Vector3(doorX, 2.32f, 0.04f), new Vector3(1.6f, 0.14f, 0.1f), trim, 0.02f);
            Solid(root, "Step", new Vector3(doorX, -0.02f, hd + 0.3f), new Vector3(1.3f, 0.24f, 0.55f), Stone, 0.03f);
            Window(f, new Vector3(-hw + 1.3f, FloorH + 1.4f, 0.02f), 1.1f, 1.2f, trim, ctx, ctx.Chance(0.3f) ? 1 : ctx.Chance(0.3f) ? 2 : 0);
            Window(f, new Vector3(hw - 1.3f, FloorH + 1.4f, 0.02f), 1.1f, 1.2f, trim, ctx, ctx.Chance(0.3f) ? 1 : ctx.Chance(0.3f) ? 2 : 0);
            Deco(f, "Band", new Vector3(0, FloorH + 0.15f, 0.02f), new Vector3(w, 0.1f, 0.05f), trim * 0.95f, 0.01f);
            FacadeExtras(f, ctx, w, wall, trim, facade, doorX);
            // the strip of wall between the door and the window is where people write
            if (style == SafehouseStyle) { if (GraffitiKit.Ready) GraffitiKit.Tag(f, new Vector3(-0.55f, 1.55f, 0.035f), 0.85f, ctx, GraffitiKit.Safe, 1.1f); }
            else if (ctx.Chance(0.4f)) Tag(f, new Vector3(-0.55f, ctx.R(1.35f, 1.7f), 0.07f), ctx);

            // back (-Z) windows
            var b = Node(root, "Back", new Vector3(0, 0, -hd), 180f).transform;
            Window(b, new Vector3(0.8f, FloorH + 1.4f, 0.02f), 1.0f, 1.1f, trim, ctx, ctx.Chance(0.3f) ? 1 : 0);
            if (!open) Window(b, new Vector3(-1f, 1.4f, 0.02f), 1.0f, 1.1f, trim, ctx, 1);

            // roof with ridge along the street, chimney stack on the party wall
            GableRoof(root, w, d, h + 0.05f, 1.7f, Slate * ctx.R(0.9f, 1.08f), wall * 0.95f, 0.2f);
            var ch = Node(root, "Chimney", new Vector3(hw - 0.05f, h + 1.7f, 0.2f)).transform;
            Deco(ch, "Stack", new Vector3(0, 0.5f, 0), new Vector3(0.6f, 1.2f, 0.7f), Brick, 0.03f).layer = Layers.IgnoreRaycast;
            Deco(ch, "Pot", new Vector3(-0.12f, 1.2f, 0), new Vector3(0.16f, 0.3f, 0.16f), new Color(0.6f, 0.36f, 0.25f), 0.04f).layer = Layers.IgnoreRaycast;
            Deco(ch, "Pot", new Vector3(0.12f, 1.2f, 0), new Vector3(0.16f, 0.3f, 0.16f), new Color(0.6f, 0.36f, 0.25f), 0.04f).layer = Layers.IgnoreRaycast;

            if (garden)
            {
                // low front wall with a gap at the gate
                float gz = hd + 1.5f;
                Solid(root, "GardenWall", new Vector3((doorX + 0.7f + hw) * 0.5f, 0.35f, gz), new Vector3(hw - doorX - 0.7f, 0.7f, 0.25f), Stone, 0.03f);
                Solid(root, "GardenWall", new Vector3((-hw + doorX - 0.6f) * 0.5f, 0.35f, gz), new Vector3(Mathf.Max(0.1f, doorX - 0.6f + hw), 0.7f, 0.25f), Stone, 0.03f);
            }
        }

        static void Interior(Transform root, BuildCtx ctx, float w, float d, int style = 0)
        {
            if (style == 1) { InteriorBedsit(root, ctx, w, d); return; }
            if (style == 2) { InteriorHoarder(root, ctx, w, d); return; }
            if (style == 3) { InteriorWorkshop(root, ctx, w, d); return; }
            var fur = Furniture(root);
            float hw = w * 0.5f, hd = d * 0.5f;
            // front room
            Couch(fur, new Vector3(hw - 0.55f, 0.07f, 1.6f), -90, ctx.Pick(Renders) * 0.7f);
            var tv = Cabinet(fur, new Vector3(-hw + 0.45f, 0.07f, 1.4f), 90, new Vector3(1.3f, 0.6f, 0.45f), DarkWood);
            Container(ctx, tv, "lt_house", "TV Cabinet", 1, 2);
            Deco(tv.transform, "TV", new Vector3(0, 0.85f, 0), new Vector3(0.9f, 0.55f, 0.08f), new Color(0.08f, 0.08f, 0.09f), 0.02f, default, 1f, 0.6f);
            var shelf = Cabinet(fur, new Vector3(0.2f, 0.07f, hd - 0.23f - InnerFront), 180, new Vector3(1.0f, 1.8f, 0.4f), Wood);
            Container(ctx, shelf, "lt_house", "Bookshelf", 1, 1, null, 0.4f);
            LootPoint(ctx, root, new Vector3(0.3f, 0.12f, 1.2f), "lt_house", 0.4f);
            // kitchen: every cabinet unit is searched separately
            Counter(fur, new Vector3(-0.3f, 0.07f, -hd + 0.55f), 0, 3.0f, new Color(0.8f, 0.78f, 0.7f), new Color(0.35f, 0.36f, 0.38f), ctx, "lt_kitchen", "Kitchen Cabinet");
            var fridge = Fridge(fur, new Vector3(hw - 0.55f, 0.07f, -hd + 0.6f), 0);
            Container(ctx, fridge, "lt_kitchen", "Fridge", 1, 2, null, 0.25f);
            var table = Table(fur, new Vector3(-0.8f, 0.07f, -2.3f), 0, new Vector3(1.1f, 0.75f, 0.8f), Wood);
            LootPoint(ctx, table.transform, new Vector3(0, 0.82f, 0), "lt_kitchen", 0.45f);
            // stairs blocked with debris (one movable piece)
            var stairs = Node(fur, "Stairs (blocked)", Vector3.zero).transform;
            for (int i = 0; i < 6; i++)
                Solid(stairs, "Stair", new Vector3(-hw + 0.55f, 0.15f + i * 0.22f, -0.9f - i * 0.25f), new Vector3(0.85f, 0.22f, 0.28f), FloorWood * 0.8f, 0.02f);
            Debris(stairs, new Vector3(-hw + 0.7f, 0.1f, -1.5f), ctx, 5);
        }

        public static void Debris(Transform p, Vector3 c, BuildCtx ctx, int n)
        {
            for (int i = 0; i < n; i++)
            {
                var col = ctx.Chance(0.5f) ? Boards * ctx.R(0.7f, 1f) : Stone * ctx.R(0.7f, 1f);
                Deco(p, "Debris", c + new Vector3(ctx.R(-0.5f, 0.5f), ctx.R(0f, 0.3f), ctx.R(-0.5f, 0.5f)), new Vector3(ctx.R(0.2f, 0.8f), ctx.R(0.06f, 0.2f), ctx.R(0.2f, 0.6f)), col, 0.02f, new Vector3(ctx.R(-20, 20), ctx.R(0, 180), ctx.R(-20, 20)));
            }
        }

        // ------------------------------------------------------------------ shop unit (shop below, flat above)
        public struct ShopType
        {
            public string sign, loot;
            public Color color;
            public ShopType(string s, string l, Color c) { sign = s; loot = l; color = c; }
        }

        public static readonly ShopType[] ShopTypes =
        {
            new ShopType("NEWSAGENT", "lt_store", new Color(0.18f, 0.3f, 0.5f)),
            new ShopType("CHEMIST", "lt_clinic", new Color(0.2f, 0.5f, 0.35f)),
            new ShopType("CAFE", "lt_kitchen", new Color(0.55f, 0.25f, 0.2f)),
            new ShopType("PUB", "lt_kitchen", new Color(0.14f, 0.22f, 0.15f)),       // rework 2: pubs on the high street (built by the kit)
            new ShopType("TAKEAWAY", "lt_kitchen", new Color(0.7f, 0.2f, 0.15f)),
            new ShopType("BUTCHER", "lt_kitchen", new Color(0.5f, 0.12f, 0.12f)),
            new ShopType("OFF LICENCE", "lt_store", new Color(0.35f, 0.15f, 0.4f)),
            new ShopType("BARBER", "lt_house", new Color(0.15f, 0.15f, 0.18f)),
            new ShopType("BOOKIES", "lt_house", new Color(0.12f, 0.4f, 0.2f)),
            new ShopType("HARDWARE", "lt_hardware", new Color(0.75f, 0.45f, 0.12f)),
            new ShopType("CHARITY SHOP", "lt_house", new Color(0.3f, 0.45f, 0.6f)),
        };

        // ------------------------------------------------------------------ generic big building from an OSM footprint
        /// <summary>Commercial / civic building sized to the real footprint.</summary>
        public static void Commercial(Transform root, BuildCtx ctx, float w, float d, string sign, Color signColor, Color wall, string loot, int storeys = 1, bool shelves = true)
        {
            // rework 2: the building kit's post-war commercial front (invented names on the signs)
            if (KitMeshes.Ready) { CommercialKit(root, ctx, w, d, sign, signColor, wall, loot, storeys, shelves); return; }
            w = Mathf.Clamp(w, 6f, 60f); d = Mathf.Clamp(d, 6f, 50f);
            float h = 3.9f, hw = w * 0.5f, hd = d * 0.5f, t = 0.25f;
            Solid(root, "Foundation", new Vector3(0, -1.45f, 0), new Vector3(w, 3f, d), Stone * 0.85f, 0.03f);
            var walls = Node(root, "Walls", new Vector3(0, 0.05f, 0)).transform;
            var front = new List<Opening> { Opening.Door(w * 0.5f, 2.4f, 2.6f) };
            int nWin = Mathf.Max(1, Mathf.FloorToInt(w / 6f));
            for (int i = 0; i < nWin; i++)
            {
                float x = (i + 0.5f) * w / nWin;
                if (Mathf.Abs(x - w * 0.5f) > 2.4f) front.Add(new Opening(x, Mathf.Min(2.6f, w / nWin - 1.2f), 1.9f, 0.7f, true));
            }
            var back = new List<Opening> { Opening.Door(w * 0.8f, 1.3f) };
            var side = new List<Opening>();
            for (float s = 3f; s < d - 3f; s += 6f) side.Add(Opening.Window(s, 1.4f, 1.2f, 1.2f));
            Shell(root, w, d, h, wall, front, back, side, new List<Opening>(side), Stone, new Color(0.55f, 0.55f, 0.52f), t);
            if (storeys > 1)
                Solid(root, "UpperFloors", new Vector3(0, h + 0.15f + (storeys - 1) * 1.6f, 0), new Vector3(w, (storeys - 1) * 3.2f, d), wall * 0.97f, 0.05f);
            FlatRoof(root, w, d, h + 0.1f + (storeys - 1) * 3.2f, Slate * 1.2f, Stone);
            var f = Node(root, "Facade", new Vector3(0, 0, hd)).transform;
            if (!string.IsNullOrEmpty(sign))
            {
                float sw = Mathf.Min(w * 0.7f, sign.Length * 0.62f + 1.2f);
                Deco(f, "SignBoard", new Vector3(0, h - 0.35f, 0.15f), new Vector3(sw, 0.85f, 0.14f), signColor, 0.05f);
                Text(ctx, f, sign, new Vector3(0, h - 0.35f, 0.24f), 180, 0.55f, new Color(0.94f, 0.92f, 0.85f));
            }
            Grime(f, w, h, 0.02f);
            if (ctx.Chance(0.6f)) Tag(f, new Vector3((ctx.Chance(0.5f) ? -1f : 1f) * Mathf.Min(hw - 1.2f, 2.3f), 1.5f, 0.05f), ctx, 1.6f);
            if (ctx.Chance(0.5f)) { var sideWall = Node(root, "SideTags", new Vector3(hw, 0, ctx.R(-hd * 0.5f, hd * 0.5f)), 90f).transform; Tag(sideWall, new Vector3(0, 1.6f, 0.05f), ctx, 3.2f); }
            Solid(root, "Step", new Vector3(0, -0.05f, hd + 0.5f), new Vector3(3.4f, 0.3f, 0.9f), Stone, 0.04f);
            CommercialInterior(root, ctx, w, d, h, wall, loot, shelves, signColor);
        }

        /// <summary>Shelves or desks, the back of house, the counter and cabinets (shared by the old and the kit building).</summary>
        static void CommercialInterior(Transform root, BuildCtx ctx, float w, float d, float h, Color wall, string loot, bool shelves, Color signColor)
        {
            float hw = w * 0.5f, hd = d * 0.5f;
            var fur = Furniture(root);
            // big enough for a staff area across the back (staff room, stock, office)?
            float backDepth = d >= 13f && w >= 9f ? 4.8f : 0f;
            if (backDepth > 0f) BackOfHouse(root, ctx, w, d, backDepth, h, wall, loot);
            if (shelves)
            {
                int rows = Mathf.Clamp(Mathf.FloorToInt((d - 4f - backDepth) / 3.2f), 1, 6);
                float len = Mathf.Min(w - 4f, 9f);
                for (int i = 0; i < rows; i++)
                    Shelf(fur, new Vector3(0, 0.07f, -hd + 2.4f + backDepth + i * 3.2f), 0, len, new Color(0.72f, 0.72f, 0.7f), ctx, loot, 0.5f);
            }
            else
            {
                for (int i = 0; i < Mathf.Clamp(Mathf.FloorToInt(w / 4f), 1, 6); i++)
                {
                    var desk = Table(fur, new Vector3(-hw + 2.2f + i * 3.6f, 0.07f, 0.5f + backDepth * 0.5f), 0, new Vector3(1.5f, 0.78f, 0.8f), DarkWood);
                    LootPoint(ctx, desk.transform, new Vector3(0, 0.85f, 0), loot, 0.45f);
                }
            }
            Counter(fur, new Vector3(hw - 2.5f, 0.07f, hd - 2.6f), 180, Mathf.Min(3.6f, w * 0.3f), signColor * 0.8f, new Color(0.3f, 0.3f, 0.32f), ctx, loot, "Counter");
            int cabs = backDepth > 0f ? 0 : Mathf.Clamp(Mathf.FloorToInt(w / 5f), 1, 5);
            for (int i = 0; i < cabs; i++)
            {
                var cab = Cabinet(fur, new Vector3(-hw + 1.2f + i * 1.3f, 0.07f, -hd + 0.45f), 0, new Vector3(1.1f, 1.9f, 0.5f), Metal);
                Container(ctx, cab, loot, "Cabinet", 1, 2, null, 0.25f);
            }
            Debris(fur, new Vector3(ctx.R(-hw * 0.5f, hw * 0.5f), 0.1f, 0f), ctx, 6);
        }

        // ------------------------------------------------------------------ chapel (Welsh nonconformist style)
        public static void Chapel(Transform root, BuildCtx ctx, float w, float d, string name, bool grand)
        {
            // rework 2: the building kit's chapels (renamed, temple front and side tower for the grand one)
            if (KitMeshes.Ready) { ChapelKit(root, ctx, w, d, name, grand); return; }
            w = Mathf.Clamp(w, 8f, 30f); d = Mathf.Clamp(d, 10f, 40f);
            float h = grand ? 9f : 6.5f, hw = w * 0.5f, hd = d * 0.5f;
            Color wall = grand ? new Color(0.58f, 0.56f, 0.52f) : ctx.Pick(new[] { new Color(0.7f, 0.68f, 0.62f), new Color(0.55f, 0.53f, 0.5f), new Color(0.6f, 0.5f, 0.42f) });
            Solid(root, "Foundation", new Vector3(0, -1.45f, 0), new Vector3(w, 3f, d), Stone * 0.8f, 0.03f);
            var front = new List<Opening> { Opening.Door(hw, 2.2f, 3.2f) };
            var side = new List<Opening>();
            for (float s = 3f; s < d - 2f; s += 4.5f) side.Add(new Opening(s, 1.3f, 3.2f, 2.2f, true));
            Shell(root, w, d, h, wall, front, new List<Opening>(), side, new List<Opening>(side), Stone, new Color(0.45f, 0.33f, 0.24f));
            var roofNode = Node(root, "RoofNode", Vector3.zero, 90).transform;
            GableRoof(roofNode, d, w, h + 0.15f, w * 0.28f, Slate, wall, 0.35f);
            var f = Node(root, "Facade", new Vector3(0, 0, hd)).transform;
            // pediment + pilasters, big arched window
            for (int i = 0; i < 4; i++)
                Deco(f, "Pilaster", new Vector3(-hw + 0.6f + i * (w - 1.2f) / 3f, h * 0.5f, 0.12f), new Vector3(0.55f, h, 0.25f), Stone * 1.05f, 0.05f);
            Deco(f, "Cornice", new Vector3(0, h, 0.15f), new Vector3(w + 0.3f, 0.35f, 0.35f), Stone * 1.05f, 0.05f);
            Deco(f, "ArchWindow", new Vector3(0, h * 0.68f, 0.05f), new Vector3(w * 0.25f, h * 0.32f, 0.08f), DarkGlass, 0.3f, default, 0.5f, 0.5f);
            ModelBuilder.Sphere(f, "Arch", new Vector3(0, h * 0.68f + h * 0.16f, 0.05f), new Vector3(w * 0.25f, w * 0.18f, 0.08f), DarkGlass);
            if (!string.IsNullOrEmpty(name))
            {
                Deco(f, "NameBoard", new Vector3(0, h * 0.42f + 0.6f, 0.2f), new Vector3(Mathf.Min(w - 1.5f, name.Length * 0.42f + 1f), 0.6f, 0.08f), new Color(0.2f, 0.22f, 0.25f), 0.03f);
                Text(ctx, f, name.ToUpperInvariant(), new Vector3(0, h * 0.42f + 0.6f, 0.26f), 180, 0.34f, new Color(0.85f, 0.8f, 0.6f));
            }
            if (grand)
            {
                // Tabernacle: giant columns and a tall spire over the entrance
                for (int i = 0; i < 4; i++)
                    ModelBuilder.Cyl(f, "Column", new Vector3(-hw * 0.55f + i * hw * 0.37f, h * 0.45f, 1.6f), 0.45f, h * 0.9f, Stone * 1.08f);
                Deco(f, "Portico", new Vector3(0, h * 0.93f, 1.5f), new Vector3(w * 0.7f, 0.6f, 3.4f), Stone * 1.05f, 0.08f).layer = Layers.IgnoreRaycast;
                ModelBuilder.Prism(f, "Pediment", new Vector3(0, h * 0.93f + 0.3f, 1.5f), w * 0.72f, 2.2f, 3.4f, Stone).layer = Layers.IgnoreRaycast;
                var tower = Node(root, "Spire", new Vector3(0, 0, hd - 3f)).transform;
                Solid(tower, "Tower", new Vector3(0, h + 4f, 0), new Vector3(4.5f, 8f, 4.5f), wall, 0.08f);
                Deco(tower, "Belfry", new Vector3(0, h + 9.5f, 0), new Vector3(3.6f, 3f, 3.6f), Stone, 0.08f).layer = Layers.IgnoreRaycast;
                ModelBuilder.Cone(tower, "Spire", new Vector3(0, h + 11f, 0), 2.4f, 16f, Slate).layer = Layers.IgnoreRaycast;
            }
            // interior: pews + a relief station (the chapel was used as a shelter)
            var fur = Furniture(root);
            int rows = Mathf.FloorToInt((d - 6f) / 1.8f);
            for (int i = 0; i < rows; i++)
            {
                Solid(fur, "PewL", new Vector3(-hw * 0.45f, 0.3f, -hd + 4f + i * 1.8f), new Vector3(hw * 0.75f, 0.5f, 0.6f), DarkWood, 0.04f);
                Solid(fur, "PewR", new Vector3(hw * 0.45f, 0.3f, -hd + 4f + i * 1.8f), new Vector3(hw * 0.75f, 0.5f, 0.6f), DarkWood, 0.04f);
            }
            Solid(fur, "Pulpit", new Vector3(0, 0.9f, -hd + 1.6f), new Vector3(2.2f, 1.8f, 1.2f), DarkWood, 0.05f);
            for (int i = 0; i < (grand ? 4 : 2); i++)
            {
                var crate = Props.Crate(ctx, fur, new Vector3(-hw + 1f + i * 1.1f, 0.07f, -hd + 1.2f), ctx.R(-10, 10), new Color(0.6f, 0.55f, 0.42f), 0.75f);
                Container(ctx, crate, i % 2 == 0 ? "lt_clinic" : "lt_store", "Relief Supplies", 1, 2, null, 0.15f);
                Deco(crate.transform, "Cross", new Vector3(0, 0.76f, 0), new Vector3(0.3f, 0.01f, 0.1f), new Color(0.85f, 0.15f, 0.12f), 0.005f, default, 0f);
            }
            if (grand)
                for (int i = 0; i < 4; i++)
                    Solid(fur, "Cot", new Vector3(hw - 1.4f, 0.3f, -hd + 3f + i * 2.2f), new Vector3(0.8f, 0.4f, 1.9f), BuildKit.Olive, 0.05f);
        }

        /// <summary>Small stone church with a square tower and spire (St John's on Morriston Cross).</summary>
        public static void Church(Transform root, BuildCtx ctx, float w, float d)
        {
            // rework 2: the building kit's church (Editor/Buildings/UrbanKit.Other.cs)
            if (KitMeshes.Ready) { ChurchKit(root, ctx, w, d); return; }
            w = Mathf.Clamp(w, 6f, 14f); d = Mathf.Clamp(d, 10f, 26f);
            float h = 6f, hw = w * 0.5f, hd = d * 0.5f;
            Color stone = new Color(0.5f, 0.48f, 0.44f);
            Solid(root, "Foundation", new Vector3(0, -1.45f, 0), new Vector3(w, 3f, d), stone * 0.8f, 0.03f);
            Solid(root, "Nave", new Vector3(0, h * 0.5f, 0), new Vector3(w, h, d), stone, 0.06f);
            var roofNode = Node(root, "RoofNode", Vector3.zero, 90).transform;
            GableRoof(roofNode, d, w, h, w * 0.45f, Slate, stone, 0.3f);
            var tower = Node(root, "Tower", new Vector3(0, 0, hd + 1.8f)).transform;
            Solid(tower, "Tower", new Vector3(0, 7f, 0), new Vector3(3.6f, 14f, 3.6f), stone, 0.08f);
            ModelBuilder.Cone(tower, "Spire", new Vector3(0, 14f, 0), 2.1f, 11f, Slate).layer = Layers.IgnoreRaycast;
            Deco(tower, "Door", new Vector3(0, 1.3f, 1.82f), new Vector3(1.3f, 2.5f, 0.05f), DarkWood, 0.04f);
            for (int i = 0; i < 3; i++)
                Deco(tower, "Board", new Vector3(0, 0.7f + i * 0.7f, 1.88f), new Vector3(1.6f, 0.18f, 0.04f), Boards, 0.01f, new Vector3(0, 0, ctx.R(-10, 10)));
            for (float s = -hd + 2f; s < hd - 1f; s += 3.5f)
            {
                Deco(root, "Win", new Vector3(hw + 0.02f, 3.2f, s), new Vector3(0.05f, 2.2f, 0.9f), DarkGlass, 0.02f, default, 0.5f, 0.5f);
                Deco(root, "Win", new Vector3(-hw - 0.02f, 3.2f, s), new Vector3(0.05f, 2.2f, 0.9f), DarkGlass, 0.02f, default, 0.5f, 0.5f);
            }
            Text(ctx, tower, "SOS", new Vector3(0, 4.2f, 1.86f), 180, 0.6f, SprayB);
        }

        public static void FireStation(Transform root, BuildCtx ctx, float w, float d)
        {
            // rework 2: the building kit's fire station (Editor/Buildings/UrbanKit.Industrial.cs), same bays and interior
            if (KitMeshes.Ready) { FireStationKit(root, ctx, w, d); return; }
            w = Mathf.Clamp(w, 12f, 40f); d = Mathf.Clamp(d, 10f, 30f);
            float h = 5.5f, hw = w * 0.5f, hd = d * 0.5f;
            Color brick = new Color(0.55f, 0.33f, 0.27f);
            int bays = Mathf.Clamp(Mathf.FloorToInt(w / 5.5f), 2, 4);
            var front = new List<Opening>();
            for (int i = 0; i < bays; i++) front.Add(new Opening((i + 0.5f) * w / bays, 4.2f, 4.4f, 0f, false));
            Solid(root, "Foundation", new Vector3(0, -1.45f, 0), new Vector3(w, 3f, d), Stone * 0.85f, 0.03f);
            Shell(root, w, d, h, brick, front, new List<Opening> { Opening.Door(w * 0.8f) }, new List<Opening>(), new List<Opening> { Opening.Window(d * 0.5f) }, new Color(0.8f, 0.2f, 0.16f), new Color(0.5f, 0.5f, 0.5f), 0.3f);
            FlatRoof(root, w, d, h + 0.1f, Slate, new Color(0.8f, 0.2f, 0.16f));
            var f = Node(root, "Facade", new Vector3(0, 0, hd)).transform;
            Deco(f, "Sign", new Vector3(0, h - 0.4f, 0.15f), new Vector3(Mathf.Min(w - 2f, 10f), 0.8f, 0.12f), new Color(0.75f, 0.15f, 0.12f), 0.04f);
            Text(ctx, f, "FIRE STATION", new Vector3(0, h - 0.4f, 0.23f), 180, 0.5f, Color.white);
            var fur = Furniture(root);
            for (int i = 0; i < 4; i++)
            {
                var locker = Cabinet(fur, new Vector3(-hw + 1f + i * 1.0f, 0.07f, -hd + 0.45f), 0, new Vector3(0.9f, 1.9f, 0.5f), new Color(0.7f, 0.15f, 0.12f));
                Container(ctx, locker, i % 2 == 0 ? "lt_clinic" : "lt_hardware", "Locker", 1, 2, null, 0.2f);
            }
            var bench = Table(fur, new Vector3(hw - 2.5f, 0.07f, -hd + 1f), 0, new Vector3(3f, 0.9f, 0.9f), Wood);
            Container(ctx, bench, "lt_hardware", "Workbench", 1, 3, null, 0.1f);
        }

        // ------------------------------------------------------------------ outdoor bits
        public static void Gravestones(Transform parent, BuildCtx ctx, List<Vector2> poly, TerrainBuilder tb)
        {
            var b = TerrainBuilder.Bounds(poly);
            for (float x = b.xMin + 1.5f; x < b.xMax - 1f; x += 2.2f)
            for (float z = b.yMin + 1.5f; z < b.yMax - 1f; z += 2.8f)
            {
                var p = new Vector2(x + ctx.R(-0.3f, 0.3f), z + ctx.R(-0.3f, 0.3f));
                if (!OsmData.PointInPolygon(p, poly) || ctx.Chance(0.25f)) continue;
                var g = Node(parent, "Gravestone", new Vector3(p.x, tb.Height(p.x, p.y), p.y), ctx.R(-8f, 8f)).transform;
                float tilt = ctx.R(-10f, 10f);
                if (ctx.Chance(0.25f))
                {
                    Deco(g, "Cross", new Vector3(0, 0.55f, 0), new Vector3(0.12f, 1.1f, 0.12f), Stone, 0.03f, new Vector3(tilt, 0, 0));
                    Deco(g, "Arm", new Vector3(0, 0.75f, 0), new Vector3(0.5f, 0.12f, 0.12f), Stone, 0.03f, new Vector3(tilt, 0, 0));
                }
                else Deco(g, "Stone", new Vector3(0, 0.4f, 0), new Vector3(0.6f, 0.85f, 0.15f), Stone * ctx.R(0.75f, 1f), 0.08f, new Vector3(tilt, 0, ctx.R(-6f, 6f)));
                // solid (world stream, MAP009 map audit: 450 gravestones could be walked through)
                var gc = g.gameObject.AddComponent<BoxCollider>();
                gc.center = new Vector3(0f, 0.45f, 0f); gc.size = new Vector3(0.5f, 0.9f, 0.18f);
            }
        }

        public static void FootballGoal(Transform parent, Vector3 pos, float yaw)
        {
            var g = Node(parent, "Goal", pos, yaw).transform;
            foreach (var x in new[] { -3.6f, 3.6f }) Deco(g, "Post", new Vector3(x, 1.2f, 0), new Vector3(0.12f, 2.44f, 0.12f), Color.white, 0.04f);
            Deco(g, "Bar", new Vector3(0, 2.44f, 0), new Vector3(7.32f, 0.12f, 0.12f), Color.white, 0.04f);
        }
    }
}
