using System.Collections.Generic;
using UnityEngine;
using static ZS.EditorTools.BuildKit;

namespace ZS.EditorTools
{
    /// <summary>Building generators. Every building faces +Z in its local space (front door on the +Z wall).</summary>
    public static class Buildings
    {
        static Transform Root(BuildCtx ctx, string name, Vector3 pos, float yaw)
        {
            var go = new GameObject(name);
            go.transform.SetParent(ctx.buildings, false);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(0, yaw, 0);
            return go.transform;
        }

        // ================================================================ HOUSE
        public static Transform House(BuildCtx ctx, Vector3 pos, float yaw, Color? wallOverride = null, Color? roofOverride = null, string name = "House")
        {
            var root = Root(ctx, name, pos, yaw);
            float w = ctx.Ri(10, 13), d = ctx.Ri(8, 10), h = 3f, t = 0.2f;
            Color wall = wallOverride ?? ctx.Pick(WallColors);
            Color roof = roofOverride ?? ctx.Pick(RoofColors);
            float divX = -w * 0.5f + w * 0.45f;
            float doorX = (divX + w * 0.5f) * 0.5f;
            bool sideDoor = ctx.Chance(0.5f);

            // openings are measured as distance along each wall from its start point (see BuildKit.Shell)
            float leftRoomX = (divX - w * 0.5f) * 0.5f;
            var front = new List<Opening> { Opening.Door(doorX + w * 0.5f), Opening.Window(leftRoomX + w * 0.5f) };
            var back = new List<Opening> { Opening.Window(w * 0.5f - doorX), Opening.Window(w * 0.5f - leftRoomX) };
            var left = new List<Opening> { Opening.Window((d - 2 * t) * 0.5f) };
            var right = new List<Opening> { Opening.Window((d - 2 * t) * 0.25f) };
            if (sideDoor) right.Add(Opening.Door((d - 2 * t) * 0.65f, 1.3f));
            Shell(root, w, d, h, wall, front, back, left, right);

            // interior divider with a doorway
            var walls = root.Find("Walls");
            float innerD = d - 2 * t;
            Wall(walls, new Vector3(divX, 0, -d * 0.5f + t), new Vector3(divX, 0, d * 0.5f - t), h, 0.14f, wall * 0.97f,
                new List<Opening> { Opening.Door(innerD * 0.5f, 1.4f) });

            GableRoof(root, w, d, h + 0.15f, ctx.R(1.4f, 2.0f), roof, wall);
            if (ctx.Chance(0.6f))
                Deco(root, "Chimney", new Vector3(-w * 0.3f, h + 1.6f, -d * 0.18f), new Vector3(0.7f, 1.8f, 0.7f), new Color(0.62f, 0.34f, 0.28f), 0.05f).layer = Layers.IgnoreRaycast;

            // porch step
            Solid(root, "Step", new Vector3(doorX, -0.05f, d * 0.5f + 0.45f), new Vector3(1.8f, 0.3f, 0.7f), Concrete, 0.04f);
            if (sideDoor)
                Solid(root, "SideStep", new Vector3(w * 0.5f + 0.45f, -0.05f, d * 0.5f - t - (d - 2 * t) * 0.65f), new Vector3(0.7f, 0.3f, 1.6f), Concrete, 0.04f);

            // ---------------- right room: kitchen / living
            float rx0 = divX + 0.1f, rx1 = w * 0.5f - t;
            float rMid = (rx0 + rx1) * 0.5f;
            float backZ = -d * 0.5f + t;
            float counterLen = Mathf.Min(2.6f, rx1 - rx0 - 1.2f);
            var counter = Counter(root, new Vector3(rx0 + 0.15f + counterLen * 0.5f, 0.05f, backZ + 0.34f), 0, counterLen, new Color(0.86f, 0.83f, 0.76f), new Color(0.4f, 0.42f, 0.45f));
            Container(ctx, counter, "lt_kitchen", "Kitchen Cabinet", 1, 2, new Vector3(0, 0.6f, 0.75f));
            var fridge = Fridge(root, new Vector3(rx1 - 0.45f, 0.05f, backZ + 0.4f), 0);
            Container(ctx, fridge, "lt_kitchen", "Fridge", 1, 3, new Vector3(0, 0.5f, 0.75f), 0.1f);
            var table = Table(root, new Vector3(divX + 1.3f, 0.05f, d * 0.12f), 0, new Vector3(1.3f, 0.75f, 0.85f), Wood);
            Chair(root, new Vector3(divX + 1.3f, 0.05f, d * 0.12f - 0.65f), 0, DarkWood);
            Chair(root, new Vector3(divX + 1.3f, 0.05f, d * 0.12f + 0.65f), 180, DarkWood);
            LootPoint(ctx, table.transform, new Vector3(0, 0.82f, 0), "lt_house", 0.6f);
            if (rx1 - rx0 > 4.2f) Couch(root, new Vector3(rx1 - 0.5f, 0.05f, d * 0.18f), -90, ctx.Pick(WallColors) * 0.8f);

            // ---------------- left room: bedroom
            float lx0 = -w * 0.5f + t, lx1 = divX - 0.07f;
            float lMid = (lx0 + lx1) * 0.5f;
            Bed(root, new Vector3(lMid, 0.05f, backZ + 1.1f), 0, ctx.Pick(WallColors) * 0.85f);
            var night = Cabinet(root, new Vector3(Mathf.Min(lMid + 1.15f, lx1 - 0.3f), 0.05f, backZ + 0.3f), 0, new Vector3(0.5f, 0.55f, 0.45f), DarkWood);
            Container(ctx, night, "lt_house", "Nightstand", 1, 1, new Vector3(0, 0.6f, 0.6f), 0.3f);
            var wardrobe = Cabinet(root, new Vector3(lx0 + 0.35f, 0.05f, d * 0.5f - t - 0.75f), 90, new Vector3(1.1f, 1.95f, 0.6f), Wood);
            Container(ctx, wardrobe, "lt_house", "Wardrobe", 1, 2, new Vector3(0, 0.6f, 0.7f));
            LootPoint(ctx, root, new Vector3(lMid, 0.12f, d * 0.15f), "lt_house", 0.45f);

            // yard: mailbox
            var mb = Node(root, "Mailbox", new Vector3(doorX + 1.6f, 0, d * 0.5f + 2.6f));
            Deco(mb.transform, "Post", new Vector3(0, 0.55f, 0), new Vector3(0.08f, 1.1f, 0.08f), DarkWood, 0.02f);
            Deco(mb.transform, "Box", new Vector3(0, 1.15f, 0), new Vector3(0.22f, 0.24f, 0.45f), ctx.Pick(RoofColors), 0.08f);
            return root;
        }

        // ================================================================ generic commercial box
        static Transform Commercial(BuildCtx ctx, string name, Vector3 pos, float yaw, float w, float d, float h, Color wall, Color trim, string sign, Color signColor, Color? floor = null)
        {
            var root = Root(ctx, name, pos, yaw);
            float t = 0.25f;
            var front = new List<Opening>
            {
                new Opening(w * 0.5f, 2.4f, 2.6f, 0f, false),
                new Opening(w * 0.2f, Mathf.Min(3.2f, w * 0.22f), 2.0f, 0.7f, true),
                new Opening(w * 0.8f, Mathf.Min(3.2f, w * 0.22f), 2.0f, 0.7f, true)
            };
            var back = new List<Opening> { Opening.Door(w * 0.75f, 1.4f), Opening.Window(w * 0.3f) };
            var left = new List<Opening> { Opening.Window(d * 0.5f, 1.6f) };
            var right = new List<Opening> { Opening.Window(d * 0.5f, 1.6f) };
            Shell(root, w, d, h, wall, front, back, left, right, trim, floor ?? new Color(0.7f, 0.7f, 0.68f), t);
            FlatRoof(root, w, d, h + 0.1f, new Color(0.45f, 0.45f, 0.47f), trim);
            // sign board above the entrance
            float sw = Mathf.Min(w * 0.6f, 9f);
            Deco(root, "SignBoard", new Vector3(0, h - 0.1f, d * 0.5f + 0.12f), new Vector3(sw, 0.9f, 0.14f), signColor, 0.06f);
            Text(ctx, root, sign, new Vector3(0, h - 0.1f, d * 0.5f + 0.2f), 180, 0.62f, Color.white);
            Solid(root, "Step", new Vector3(0, -0.05f, d * 0.5f + 0.5f), new Vector3(3.2f, 0.3f, 0.8f), Concrete, 0.04f);
            return root;
        }

        public static Transform Market(BuildCtx ctx, Vector3 pos, float yaw)
        {
            float w = 22, d = 16, h = 4.2f;
            var root = Commercial(ctx, "Market", pos, yaw, w, d, h, new Color(0.92f, 0.9f, 0.84f), new Color(0.3f, 0.55f, 0.35f), "MARKET", new Color(0.25f, 0.55f, 0.3f));
            for (int row = 0; row < 3; row++)
                Shelf(root, new Vector3(-3.5f + row * 0f, 0.05f, -4.5f + row * 3.2f), 0, 7f, new Color(0.85f, 0.85f, 0.83f), ctx, "lt_store", 0.55f);
            for (int row = 0; row < 2; row++)
                Shelf(root, new Vector3(5.5f, 0.05f, -3f + row * 3.2f), 0, 5f, new Color(0.85f, 0.85f, 0.83f), ctx, "lt_store", 0.55f);
            var freezer = Cabinet(root, new Vector3(0, 0.05f, -d * 0.5f + 0.6f), 0, new Vector3(6f, 1.8f, 0.8f), new Color(0.75f, 0.85f, 0.92f));
            Container(ctx, freezer, "lt_store", "Freezer", 2, 3, new Vector3(0, 0.6f, 0.8f), 0.1f);
            var checkout = Counter(root, new Vector3(-6.5f, 0.05f, d * 0.5f - 2.4f), 90, 2.4f, new Color(0.3f, 0.55f, 0.35f), new Color(0.2f, 0.2f, 0.22f));
            Container(ctx, checkout, "lt_store", "Checkout", 1, 2, new Vector3(0, 0.6f, 0.75f));
            Deco(root, "Register", new Vector3(-6.5f, 1.05f, d * 0.5f - 2.4f), new Vector3(0.4f, 0.25f, 0.35f), new Color(0.2f, 0.2f, 0.22f), 0.04f);
            for (int i = 0; i < 4; i++)
                Deco(root, "Cart", new Vector3(-8.5f + i * 0.7f, 0.5f, d * 0.5f - 0.9f), new Vector3(0.55f, 0.6f, 0.85f), Metal, 0.05f);
            return root;
        }

        public static Transform Diner(BuildCtx ctx, Vector3 pos, float yaw)
        {
            float w = 14, d = 10, h = 3.6f;
            var root = Commercial(ctx, "Diner", pos, yaw, w, d, h, new Color(0.95f, 0.88f, 0.78f), new Color(0.2f, 0.6f, 0.62f), "DINER", new Color(0.85f, 0.25f, 0.25f), new Color(0.85f, 0.85f, 0.85f));
            // striped awning
            for (int i = 0; i < 10; i++)
                Deco(root, "Awning", new Vector3(-w * 0.5f + 0.7f + i * 1.4f, h - 0.75f, d * 0.5f + 0.7f), new Vector3(1.4f, 0.12f, 1.4f), i % 2 == 0 ? new Color(0.85f, 0.25f, 0.25f) : Color.white, 0.03f, new Vector3(-20, 0, 0)).layer = Layers.IgnoreRaycast;
            var bar = Counter(root, new Vector3(1.5f, 0.05f, -1.2f), 0, 6f, new Color(0.2f, 0.6f, 0.62f), new Color(0.85f, 0.85f, 0.85f));
            Container(ctx, bar, "lt_kitchen", "Diner Counter", 1, 2, new Vector3(0, 0.6f, 0.75f));
            for (int i = 0; i < 5; i++)
            {
                var stool = Node(root, "Stool", new Vector3(-1f + i * 1.2f, 0.05f, -0.3f));
                ModelBuilder.Cyl(stool.transform, "Seat", new Vector3(0, 0.75f, 0), 0.22f, 0.08f, new Color(0.85f, 0.25f, 0.25f));
                ModelBuilder.Cyl(stool.transform, "Pole", new Vector3(0, 0.37f, 0), 0.04f, 0.72f, Metal);
            }
            var fridge = Fridge(root, new Vector3(5.5f, 0.05f, -d * 0.5f + 0.6f), 0);
            Container(ctx, fridge, "lt_kitchen", "Diner Fridge", 2, 3, new Vector3(0, 0.5f, 0.75f), 0.05f);
            for (int i = 0; i < 3; i++)
            {
                float x = -5.2f + i * 2.4f;
                var tb = Table(root, new Vector3(x, 0.05f, 2.8f), 0, new Vector3(1.0f, 0.75f, 0.8f), Color.white);
                Deco(root, "Booth", new Vector3(x, 0.4f, 1.9f), new Vector3(1.1f, 0.8f, 0.5f), new Color(0.85f, 0.25f, 0.25f), 0.1f);
                Deco(root, "Booth", new Vector3(x, 0.4f, 3.7f), new Vector3(1.1f, 0.8f, 0.5f), new Color(0.85f, 0.25f, 0.25f), 0.1f);
                LootPoint(ctx, tb.transform, new Vector3(0, 0.82f, 0), "lt_kitchen", 0.35f);
            }
            return root;
        }

        public static Transform GasStation(BuildCtx ctx, Vector3 pos, float yaw)
        {
            var root = Commercial(ctx, "GasStation", pos, yaw, 12, 9, 3.6f, new Color(0.95f, 0.95f, 0.93f), new Color(0.85f, 0.3f, 0.2f), "GAS & GO", new Color(0.85f, 0.3f, 0.2f));
            Shelf(root, new Vector3(-1.5f, 0.05f, -0.5f), 0, 4f, new Color(0.85f, 0.85f, 0.83f), ctx, "lt_gas", 0.6f);
            var cooler = Cabinet(root, new Vector3(3.5f, 0.05f, -4.5f + 0.55f), 0, new Vector3(3f, 1.9f, 0.7f), new Color(0.7f, 0.82f, 0.9f));
            Container(ctx, cooler, "lt_gas", "Drinks Cooler", 1, 3, new Vector3(0, 0.6f, 0.75f), 0.1f);
            var cnt = Counter(root, new Vector3(-3.6f, 0.05f, 2.2f), 90, 2f, new Color(0.85f, 0.3f, 0.2f), new Color(0.2f, 0.2f, 0.22f));
            Container(ctx, cnt, "lt_gas", "Counter", 1, 2, new Vector3(0, 0.6f, 0.75f));

            // canopy + pumps in front
            var canopy = Node(root, "Canopy", new Vector3(0, 0, 12f));
            foreach (var x in new[] { -6f, 6f })
            foreach (var z in new[] { -3.5f, 3.5f })
                Solid(canopy.transform, "Pillar", new Vector3(x, 2.25f, z), new Vector3(0.4f, 4.5f, 0.4f), Color.white, 0.06f);
            var top = Deco(canopy.transform, "CanopyRoof", new Vector3(0, 4.7f, 0), new Vector3(15f, 0.45f, 9.5f), Color.white, 0.08f);
            top.layer = Layers.IgnoreRaycast;
            Deco(canopy.transform, "Stripe", new Vector3(0, 4.7f, 4.77f), new Vector3(15f, 0.22f, 0.05f), new Color(0.85f, 0.3f, 0.2f), 0.02f).layer = Layers.IgnoreRaycast;
            Deco(canopy.transform, "Stripe", new Vector3(0, 4.7f, -4.77f), new Vector3(15f, 0.22f, 0.05f), new Color(0.85f, 0.3f, 0.2f), 0.02f).layer = Layers.IgnoreRaycast;
            foreach (var x in new[] { -3f, 3f })
            {
                Solid(canopy.transform, "Island", new Vector3(x, 0.1f, 0), new Vector3(1.2f, 0.25f, 4f), Concrete, 0.05f);
                var pump = Solid(canopy.transform, "Pump", new Vector3(x, 1.0f, 0), new Vector3(0.8f, 1.6f, 0.55f), new Color(0.85f, 0.3f, 0.2f), 0.08f);
                Deco(canopy.transform, "Screen", new Vector3(x, 1.4f, 0.29f), new Vector3(0.45f, 0.3f, 0.02f), new Color(0.2f, 0.25f, 0.25f), 0.02f, default, 0f, 0.5f);
                Deco(canopy.transform, "Screen", new Vector3(x, 1.4f, -0.29f), new Vector3(0.45f, 0.3f, 0.02f), new Color(0.2f, 0.25f, 0.25f), 0.02f, default, 0f, 0.5f);
                Deco(canopy.transform, "Hose", new Vector3(x + 0.42f, 1.0f, 0), new Vector3(0.06f, 0.9f, 0.06f), new Color(0.1f, 0.1f, 0.1f), 0.02f);
            }
            // tall price sign
            var signPole = Node(root, "PriceSign", new Vector3(-7.5f, 0, 18f));
            Solid(signPole.transform, "Pole", new Vector3(0, 3f, 0), new Vector3(0.35f, 6f, 0.35f), Metal, 0.05f);
            Deco(signPole.transform, "Board", new Vector3(0, 6.3f, 0), new Vector3(2.6f, 1.6f, 0.3f), new Color(0.85f, 0.3f, 0.2f), 0.08f);
            Text(ctx, signPole.transform, "GAS", new Vector3(0, 6.3f, 0.17f), 180, 0.9f, Color.white);
            Text(ctx, signPole.transform, "GAS", new Vector3(0, 6.3f, -0.17f), 0, 0.9f, Color.white);
            return root;
        }

        public static Transform Police(BuildCtx ctx, Vector3 pos, float yaw)
        {
            float w = 18, d = 12, h = 3.8f;
            var root = Commercial(ctx, "PoliceStation", pos, yaw, w, d, h, new Color(0.62f, 0.68f, 0.76f), new Color(0.2f, 0.25f, 0.4f), "POLICE", new Color(0.18f, 0.28f, 0.55f));
            for (int i = 0; i < 4; i++)
            {
                var locker = Cabinet(root, new Vector3(-7.6f + i * 1.0f, 0.05f, -d * 0.5f + 0.5f), 0, new Vector3(0.9f, 1.9f, 0.55f), new Color(0.4f, 0.45f, 0.5f));
                Container(ctx, locker, "lt_police", "Locker", 1, 2, new Vector3(0, 0.6f, 0.7f), 0.25f);
            }
            for (int i = 0; i < 3; i++)
            {
                var desk = Table(root, new Vector3(-3f + i * 3.4f, 0.05f, 1.5f), 0, new Vector3(1.6f, 0.78f, 0.8f), DarkWood);
                Chair(root, new Vector3(-3f + i * 3.4f, 0.05f, 0.8f), 0, new Color(0.2f, 0.2f, 0.22f));
                Deco(desk.transform, "Monitor", new Vector3(0.3f, 1.02f, -0.15f), new Vector3(0.5f, 0.35f, 0.06f), new Color(0.15f, 0.15f, 0.17f), 0.02f);
                LootPoint(ctx, desk.transform, new Vector3(-0.3f, 0.85f, 0), "lt_police", 0.45f);
            }
            var armory = Cabinet(root, new Vector3(6.5f, 0.05f, -d * 0.5f + 0.5f), 0, new Vector3(2.4f, 2f, 0.6f), new Color(0.3f, 0.32f, 0.35f));
            Container(ctx, armory, "lt_police", "Weapon Locker", 2, 3, new Vector3(0, 0.6f, 0.75f), 0.05f);
            // holding cell bars
            for (int i = 0; i < 9; i++)
                Solid(root, "Bar", new Vector3(3.2f + i * 0.35f, 1.5f, -1.8f), new Vector3(0.06f, 3f, 0.06f), Metal, 0.02f, default, 1f, 0.5f);
            return root;
        }

        public static Transform Clinic(BuildCtx ctx, Vector3 pos, float yaw)
        {
            float w = 14, d = 10, h = 3.6f;
            var root = Commercial(ctx, "Clinic", pos, yaw, w, d, h, new Color(0.96f, 0.96f, 0.95f), new Color(0.8f, 0.2f, 0.2f), "CLINIC", new Color(0.8f, 0.2f, 0.2f), new Color(0.82f, 0.88f, 0.86f));
            Deco(root, "CrossH", new Vector3(w * 0.32f, h - 0.1f, d * 0.5f + 0.15f), new Vector3(0.9f, 0.3f, 0.08f), new Color(0.85f, 0.2f, 0.2f), 0.03f);
            Deco(root, "CrossV", new Vector3(w * 0.32f, h - 0.1f, d * 0.5f + 0.15f), new Vector3(0.3f, 0.9f, 0.08f), new Color(0.85f, 0.2f, 0.2f), 0.03f);
            for (int i = 0; i < 3; i++)
            {
                Bed(root, new Vector3(-5f + i * 2.2f, 0.05f, -d * 0.5f + 1.3f), 0, new Color(0.6f, 0.8f, 0.85f));
                LootPoint(ctx, root, new Vector3(-5f + i * 2.2f + 0.9f, 0.12f, -d * 0.5f + 2.6f), "lt_clinic", 0.4f);
            }
            for (int i = 0; i < 2; i++)
            {
                var cab = Cabinet(root, new Vector3(3.5f + i * 1.6f, 0.05f, -d * 0.5f + 0.45f), 0, new Vector3(1.4f, 1.9f, 0.5f), Color.white);
                Container(ctx, cab, "lt_clinic", "Medicine Cabinet", 1, 3, new Vector3(0, 0.6f, 0.7f), 0.1f);
            }
            var desk = Counter(root, new Vector3(3.5f, 0.05f, 2.2f), 180, 2.6f, Color.white, new Color(0.6f, 0.8f, 0.85f));
            Container(ctx, desk, "lt_clinic", "Reception Desk", 1, 1, new Vector3(0, 0.6f, 0.75f));
            return root;
        }

        public static Transform Hardware(BuildCtx ctx, Vector3 pos, float yaw)
        {
            float w = 15, d = 11, h = 3.8f;
            var root = Commercial(ctx, "HardwareStore", pos, yaw, w, d, h, new Color(0.88f, 0.76f, 0.55f), new Color(0.35f, 0.3f, 0.25f), "HARDWARE", new Color(0.92f, 0.5f, 0.15f));
            for (int i = 0; i < 2; i++) Shelf(root, new Vector3(-3f, 0.05f, -2.5f + i * 3f), 0, 5f, new Color(0.55f, 0.6f, 0.65f), ctx, "lt_hardware", 0.6f);
            var bench = Table(root, new Vector3(4f, 0.05f, -d * 0.5f + 0.9f), 0, new Vector3(3f, 0.9f, 1f), Wood);
            Container(ctx, bench, "lt_hardware", "Workbench", 1, 3, new Vector3(0, 0.6f, 0.9f), 0.1f);
            Deco(root, "Pegboard", new Vector3(4f, 2f, -d * 0.5f + 0.27f), new Vector3(3f, 1.2f, 0.05f), new Color(0.75f, 0.6f, 0.4f), 0.02f);
            var chest = Cabinet(root, new Vector3(5.8f, 0.05f, 1.5f), -90, new Vector3(1.2f, 1.0f, 0.6f), new Color(0.75f, 0.15f, 0.12f));
            Container(ctx, chest, "lt_hardware", "Tool Chest", 1, 2, new Vector3(0, 0.6f, 0.7f));
            return root;
        }

        public static Transform Church(BuildCtx ctx, Vector3 pos, float yaw)
        {
            float w = 12, d = 20, h = 5f;
            var root = Root(ctx, "Church", pos, yaw);
            var front = new List<Opening> { Opening.Door(w * 0.5f, 2.2f, 3f) };
            var back = new List<Opening> { Opening.Window(w * 0.5f, 1.4f, 2.4f, 1.6f) };
            var left = new List<Opening>();
            var right = new List<Opening>();
            for (int i = 0; i < 4; i++) { left.Add(Opening.Window(2.5f + i * 4.6f, 1.1f, 2.6f, 1.4f)); right.Add(Opening.Window(2.5f + i * 4.6f, 1.1f, 2.6f, 1.4f)); }
            Shell(root, w, d, h, new Color(0.95f, 0.94f, 0.9f), front, back, left, right, new Color(0.7f, 0.65f, 0.55f), new Color(0.55f, 0.38f, 0.26f));
            // roof ridge along Z: build in a rotated child
            var roofNode = Node(root, "RoofNode", Vector3.zero, 90).transform;
            GableRoof(roofNode, d, w, h + 0.15f, 3.6f, new Color(0.35f, 0.38f, 0.44f), new Color(0.95f, 0.94f, 0.9f));
            // steeple
            var st = Node(root, "Steeple", new Vector3(0, 0, d * 0.5f - 1.6f)).transform;
            Deco(st, "Tower", new Vector3(0, h + 3.5f, 0), new Vector3(3f, 5f, 3f), new Color(0.95f, 0.94f, 0.9f), 0.05f).layer = Layers.IgnoreRaycast;
            ModelBuilder.Cone(st, "Spire", new Vector3(0, h + 6f, 0), 2.1f, 5f, new Color(0.35f, 0.38f, 0.44f)).layer = Layers.IgnoreRaycast;
            Deco(st, "CrossV", new Vector3(0, h + 11.6f, 0), new Vector3(0.15f, 1.2f, 0.15f), new Color(0.85f, 0.75f, 0.4f), 0.03f).layer = Layers.IgnoreRaycast;
            Deco(st, "CrossH", new Vector3(0, h + 11.8f, 0), new Vector3(0.7f, 0.15f, 0.15f), new Color(0.85f, 0.75f, 0.4f), 0.03f).layer = Layers.IgnoreRaycast;
            for (int i = 0; i < 6; i++)
            {
                Solid(root, "PewL", new Vector3(-2.8f, 0.3f, -6f + i * 2f), new Vector3(3.6f, 0.5f, 0.6f), DarkWood, 0.04f);
                Solid(root, "PewR", new Vector3(2.8f, 0.3f, -6f + i * 2f), new Vector3(3.6f, 0.5f, 0.6f), DarkWood, 0.04f);
            }
            var altar = Table(root, new Vector3(0, 0.05f, -d * 0.5f + 2f), 0, new Vector3(2.4f, 1f, 1f), Wood);
            LootPoint(ctx, altar.transform, new Vector3(0, 1.07f, 0), "lt_clinic", 0.6f);
            var box = Cabinet(root, new Vector3(4.6f, 0.05f, d * 0.5f - 1f), 180, new Vector3(0.8f, 1.1f, 0.5f), DarkWood);
            Container(ctx, box, "lt_house", "Donation Box", 1, 2, new Vector3(0, 0.6f, 0.7f));
            return root;
        }

        // ================================================================ farm
        public static Transform Barn(BuildCtx ctx, Vector3 pos, float yaw)
        {
            float w = 14, d = 20, h = 5.5f;
            var root = Root(ctx, "Barn", pos, yaw);
            Color red = new Color(0.72f, 0.22f, 0.18f);
            var front = new List<Opening> { new Opening(w * 0.5f, 4.2f, 4.2f, 0f, false), Opening.Window(2f, 1f, 1f, 2.8f), Opening.Window(w - 2f, 1f, 1f, 2.8f) };
            var back = new List<Opening> { Opening.Door(w * 0.5f, 2.4f, 3f) };
            var side = new List<Opening> { Opening.Window(5f, 1f, 1f, 2.6f), Opening.Window(13f, 1f, 1f, 2.6f) };
            Shell(root, w, d, h, red, front, back, side, new List<Opening>(side), Color.white, new Color(0.6f, 0.5f, 0.35f));
            var roofNode = Node(root, "RoofNode", Vector3.zero, 90).transform;
            GableRoof(roofNode, d, w, h + 0.15f, 3.8f, new Color(0.3f, 0.32f, 0.35f), red, 0.6f);
            // white X braces on the big door frame
            Deco(root, "BraceA", new Vector3(-3.4f, 2.2f, d * 0.5f + 0.05f), new Vector3(0.2f, 4f, 0.08f), Color.white, 0.03f, new Vector3(0, 0, 30));
            Deco(root, "BraceB", new Vector3(3.4f, 2.2f, d * 0.5f + 0.05f), new Vector3(0.2f, 4f, 0.08f), Color.white, 0.03f, new Vector3(0, 0, -30));
            for (int i = 0; i < 6; i++) Props.HayBale(ctx, root, new Vector3(-5f + (i % 2) * 1.3f, 0.6f, -7f + (i / 2) * 1.7f), 90);
            Props.HayBale(ctx, root, new Vector3(-4.35f, 1.8f, -6.2f), 90);
            for (int i = 0; i < 3; i++)
                Solid(root, "Stall", new Vector3(4.2f, 0.7f, -6f + i * 3.5f), new Vector3(3.5f, 1.4f, 0.15f), Wood, 0.03f);
            var chest = Cabinet(root, new Vector3(5.8f, 0.05f, 6.5f), -90, new Vector3(1.4f, 0.9f, 0.6f), DarkWood);
            Container(ctx, chest, "lt_farm", "Tool Chest", 1, 3, new Vector3(0, 0.6f, 0.75f), 0.1f);
            var bin = Cabinet(root, new Vector3(-5.8f, 0.05f, 4f), 90, new Vector3(1.6f, 1.0f, 0.8f), Wood);
            Container(ctx, bin, "lt_farm", "Feed Bin", 1, 2, new Vector3(0, 0.6f, 0.8f));
            LootPoint(ctx, root, new Vector3(0, 0.12f, -3f), "lt_farm", 0.6f);
            LootPoint(ctx, root, new Vector3(2f, 0.12f, 4f), "lt_farm", 0.6f);
            return root;
        }

        public static Transform Silo(BuildCtx ctx, Vector3 pos)
        {
            var root = Root(ctx, "Silo", pos, 0);
            ModelBuilder.Cyl(root, "Body", new Vector3(0, 5.5f, 0), 3f, 11f, new Color(0.7f, 0.74f, 0.78f), default, 1f, 0.3f);
            ModelBuilder.Sphere(root, "Dome", new Vector3(0, 11f, 0), new Vector3(6.1f, 3.4f, 6.1f), new Color(0.6f, 0.64f, 0.68f));
            for (int i = 0; i < 4; i++) ModelBuilder.Cyl(root, "Band", new Vector3(0, 2f + i * 2.6f, 0), 3.05f, 0.15f, new Color(0.55f, 0.58f, 0.62f));
            for (int i = 0; i < 20; i++) Deco(root, "Rung", new Vector3(0, 0.5f + i * 0.5f, 3.05f), new Vector3(0.5f, 0.05f, 0.05f), Metal, 0.01f);
            var col = root.gameObject.AddComponent<CapsuleCollider>();
            col.radius = 3f; col.height = 14f; col.center = new Vector3(0, 7f, 0);
            return root;
        }

        // ================================================================ cabin
        public static Transform Cabin(BuildCtx ctx, Vector3 pos, float yaw)
        {
            var root = Root(ctx, "Cabin", pos, yaw);
            float w = 7.5f, d = 6.5f, h = 2.8f;
            Color log = new Color(0.55f, 0.36f, 0.22f);
            var front = new List<Opening> { Opening.Door(w * 0.35f), Opening.Window(w * 0.75f) };
            var back = new List<Opening> { Opening.Window(w * 0.5f) };
            var side = new List<Opening> { Opening.Window(d * 0.45f) };
            Shell(root, w, d, h, log, front, back, side, new List<Opening>(side), new Color(0.35f, 0.24f, 0.15f));
            // log stripes
            for (int i = 0; i < 6; i++)
            {
                Deco(root, "Log", new Vector3(0, 0.3f + i * 0.47f, d * 0.5f + 0.02f), new Vector3(w + 0.1f, 0.06f, 0.06f), log * 0.75f, 0.02f).layer = Layers.IgnoreRaycast;
                Deco(root, "Log", new Vector3(0, 0.3f + i * 0.47f, -d * 0.5f - 0.02f), new Vector3(w + 0.1f, 0.06f, 0.06f), log * 0.75f, 0.02f).layer = Layers.IgnoreRaycast;
            }
            GableRoof(root, w, d, h + 0.15f, 1.8f, new Color(0.3f, 0.36f, 0.3f), log);
            Bed(root, new Vector3(-2f, 0.05f, -1.8f), 0, new Color(0.7f, 0.25f, 0.2f));
            var tb = Table(root, new Vector3(1.5f, 0.05f, 0f), 0, new Vector3(1.2f, 0.75f, 0.8f), Wood);
            LootPoint(ctx, tb.transform, new Vector3(0, 0.82f, 0), "lt_camp", 0.7f);
            var cab = Cabinet(root, new Vector3(2.8f, 0.05f, -2.7f), 0, new Vector3(1.2f, 1.6f, 0.5f), DarkWood);
            Container(ctx, cab, "lt_camp", "Cabinet", 1, 3, new Vector3(0, 0.6f, 0.7f), 0.1f);
            Solid(root, "Fireplace", new Vector3(-w * 0.5f + 0.55f, 0.9f, 1.2f), new Vector3(0.9f, 1.8f, 1.6f), new Color(0.55f, 0.55f, 0.55f), 0.05f);
            return root;
        }

        // ================================================================ military
        public static Transform Tent(BuildCtx ctx, Vector3 pos, float yaw, float width = 4.4f, float length = 5.5f, float height = 2.7f, Color? color = null, string loot = "lt_military")
        {
            var root = Root(ctx, "Tent", pos, yaw);
            Color c = color ?? Olive;
            float half = width * 0.5f;
            float slope = Mathf.Sqrt(half * half + height * height);
            float ang = Mathf.Atan2(height, half) * Mathf.Rad2Deg;
            for (int s = -1; s <= 1; s += 2)
            {
                // ridge runs along Z, slabs lean left/right
                Vector3 center = new Vector3(s * half * 0.5f, height * 0.5f, 0);
                Solid(root, "Canvas", center, new Vector3(slope, 0.06f, length), c, 0.02f, new Vector3(0, 0, -s * ang));
            }
            Deco(root, "Ridge", new Vector3(0, height, 0), new Vector3(0.12f, 0.12f, length + 0.2f), c * 0.8f, 0.03f);
            Deco(root, "Pole", new Vector3(0, height * 0.5f, length * 0.5f - 0.1f), new Vector3(0.08f, height, 0.08f), DarkWood, 0.02f);
            Deco(root, "Pole", new Vector3(0, height * 0.5f, -length * 0.5f + 0.1f), new Vector3(0.08f, height, 0.08f), DarkWood, 0.02f);
            Deco(root, "Groundsheet", new Vector3(0, 0.03f, 0), new Vector3(width - 0.4f, 0.04f, length), c * 0.6f, 0.01f, default, 0f);
            if (loot != null)
            {
                var crate = Props.Crate(ctx, root, new Vector3(-half * 0.45f, 0, -length * 0.3f), 0, DarkOlive, 0.7f);
                Container(ctx, crate, loot, "Supply Crate", 1, 2, new Vector3(0, 0.5f, 0.6f), 0.2f);
                LootPoint(ctx, root, new Vector3(half * 0.3f, 0.1f, 0.4f), loot, 0.5f);
            }
            return root;
        }

        public static Transform ShippingContainer(BuildCtx ctx, Vector3 pos, float yaw, Color c, bool withLoot)
        {
            var root = Root(ctx, "ShippingContainer", pos, yaw);
            // rework 2: the building kit's container (Editor/Buildings/UrbanKit.Industrial.cs), same size, colliders and loot
            if (KitMeshes.Ready) { UrbanKit.ShippingContainerKit(root, ctx, c, withLoot); return root; }
            float L = 6f, W = 2.5f, H = 2.6f, t = 0.08f;
            Solid(root, "Floor", new Vector3(0, 0.05f, 0), new Vector3(W, 0.1f, L), c * 0.7f, 0.02f);
            Solid(root, "Roof", new Vector3(0, H, 0), new Vector3(W, 0.1f, L), c, 0.03f).layer = Layers.IgnoreRaycast;
            Solid(root, "SideL", new Vector3(-W * 0.5f, H * 0.5f, 0), new Vector3(t, H, L), c, 0.02f);
            Solid(root, "SideR", new Vector3(W * 0.5f, H * 0.5f, 0), new Vector3(t, H, L), c, 0.02f);
            Solid(root, "Back", new Vector3(0, H * 0.5f, -L * 0.5f), new Vector3(W, H, t), c, 0.02f);
            for (int i = 0; i < 9; i++)
            {
                Deco(root, "Rib", new Vector3(-W * 0.5f - 0.04f, H * 0.5f, -L * 0.5f + 0.4f + i * 0.65f), new Vector3(0.05f, H - 0.2f, 0.12f), c * 0.85f, 0.01f);
                Deco(root, "Rib", new Vector3(W * 0.5f + 0.04f, H * 0.5f, -L * 0.5f + 0.4f + i * 0.65f), new Vector3(0.05f, H - 0.2f, 0.12f), c * 0.85f, 0.01f);
            }
            Deco(root, "DoorOpen", new Vector3(-W * 0.5f - 0.6f, H * 0.5f, L * 0.5f + 0.55f), new Vector3(0.06f, H, 1.2f), c * 0.9f, 0.02f, new Vector3(0, -60, 0));
            if (withLoot)
            {
                var crate = Props.Crate(ctx, root, new Vector3(0.4f, 0.1f, -L * 0.5f + 0.8f), 10, DarkOlive, 0.8f);
                Container(ctx, crate, "lt_military", "Military Crate", 1, 3, new Vector3(0, 0.6f, 0.8f), 0.1f);
                LootPoint(ctx, root, new Vector3(-0.5f, 0.15f, 0.5f), "lt_military", 0.55f);
            }
            return root;
        }

        public static Transform Watchtower(BuildCtx ctx, Vector3 pos, float yaw)
        {
            var root = Root(ctx, "Watchtower", pos, yaw);
            float H = 6f;
            foreach (var x in new[] { -1.3f, 1.3f })
            foreach (var z in new[] { -1.3f, 1.3f })
                Solid(root, "Leg", new Vector3(x, H * 0.5f, z), new Vector3(0.22f, H, 0.22f), DarkWood, 0.03f);
            Deco(root, "BraceA", new Vector3(0, 2.5f, 1.3f), new Vector3(3.2f, 0.12f, 0.1f), DarkWood, 0.02f, new Vector3(0, 0, 40));
            Deco(root, "BraceB", new Vector3(0, 2.5f, -1.3f), new Vector3(3.2f, 0.12f, 0.1f), DarkWood, 0.02f, new Vector3(0, 0, -40));
            Deco(root, "Platform", new Vector3(0, H, 0), new Vector3(3.4f, 0.2f, 3.4f), Wood, 0.03f).layer = Layers.IgnoreRaycast;
            foreach (var s in new[] { -1f, 1f })
            {
                Deco(root, "Rail", new Vector3(0, H + 0.6f, s * 1.65f), new Vector3(3.4f, 1.0f, 0.1f), Olive, 0.02f).layer = Layers.IgnoreRaycast;
                Deco(root, "Rail", new Vector3(s * 1.65f, H + 0.6f, 0), new Vector3(0.1f, 1.0f, 3.4f), Olive, 0.02f).layer = Layers.IgnoreRaycast;
            }
            ModelBuilder.Cone(root, "Roof", new Vector3(0, H + 2.4f, 0), 2.6f, 1.3f, DarkOlive).layer = Layers.IgnoreRaycast;
            foreach (var x in new[] { -1.3f, 1.3f })
            foreach (var z in new[] { -1.3f, 1.3f })
                Deco(root, "RoofPost", new Vector3(x, H + 1.2f, z), new Vector3(0.1f, 2.4f, 0.1f), DarkWood, 0.02f).layer = Layers.IgnoreRaycast;
            return root;
        }
    }
}
