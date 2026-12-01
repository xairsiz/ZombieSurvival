using System.Collections.Generic;
using UnityEngine;
using static ZS.EditorTools.BuildKit;

namespace ZS.EditorTools
{
    /// <summary>
    /// Second half of the building kit (added after the second playtest): house interiors in several styles,
    /// the safehouse, shops with staff back rooms, back-of-house areas for big stores, and the building types
    /// that break up the terraces: bungalows, warehouses, a petrol station, plus a playground and allotments.
    /// </summary>
    public static partial class UrbanKit
    {
        public const int SafehouseStyle = 4;
        /// <summary>Where boards nailed inside the front window sit: behind the kit's 0.35 m front wall, or the old 0.22 m one.</summary>
        static float InnerFront => KitMeshes.Ready ? 0.385f : 0.27f;
        public const int InteriorStyles = 4;     // 0 family home, 1 bedsit, 2 hoarder's den, 3 home workshop

        static readonly Color[] Wallpapers =
        {
            new Color(0.80f, 0.74f, 0.60f), new Color(0.62f, 0.70f, 0.76f), new Color(0.52f, 0.54f, 0.42f), new Color(0.74f, 0.72f, 0.68f), new Color(0.66f, 0.62f, 0.52f),
        };
        static readonly Color[] Carpets =
        {
            new Color(0.45f, 0.20f, 0.20f), new Color(0.30f, 0.36f, 0.50f), Color.clear, Color.clear, new Color(0.35f, 0.32f, 0.28f),
        };
        static readonly Color Cardboard = new Color(0.66f, 0.52f, 0.36f);
        static readonly Color White = new Color(0.92f, 0.92f, 0.9f);

        // ------------------------------------------------------------------ house interiors
        /// <summary>Wallpaper on the two long walls, carpet in the front room, lino in the kitchen: the cheap way to make rooms feel different.</summary>
        static void InteriorSkin(Transform root, float w, float d, int style)
        {
            float hw = w * 0.5f, hd = d * 0.5f;
            var paper = Wallpapers[Mathf.Clamp(style, 0, Wallpapers.Length - 1)];
            foreach (var sx in new[] { -1f, 1f })
                Deco(root, "Wallpaper", new Vector3(sx * (hw - 0.235f), FloorH * 0.5f + 0.05f, 0), new Vector3(0.02f, FloorH - 0.15f, d - 0.5f), paper, 0.005f, default, 0f);
            var carpet = Carpets[Mathf.Clamp(style, 0, Carpets.Length - 1)];
            if (carpet.a > 0f) Deco(root, "Carpet", new Vector3(0, 0.1f, 1.8f), new Vector3(w - 0.7f, 0.02f, 4.4f), carpet, 0.01f, default, 0f);
            Deco(root, "Lino", new Vector3(0.4f, 0.1f, -2.45f), new Vector3(w - 1.6f, 0.02f, 3.2f), style == 2 ? new Color(0.38f, 0.36f, 0.3f) : new Color(0.62f, 0.62f, 0.58f), 0.01f, default, 0f);
        }

        /// <summary>
        /// MAP010: hangs a printed notice (w x h, centre height y) flat on a back wall whose inner face is at z = wallZ
        /// (facing +z), at the first candidate x inside [xMin, xMax] where the building's own wall pieces (their
        /// colliders, in the building's space) are solid behind every corner and the middle of it: never across a window
        /// or a door. Leaves it out when no candidate fits. Returns the notice or null. The card behind the print is
        /// <paramref name="border"/> wider on every side, in <paramref name="card"/> (a dark brown by default).
        /// </summary>
        static GameObject HangNotice(Transform fur, string name, float[] xs, float xMin, float xMax, float y, float wallZ, float w, float h, Material mat,
            Color? card = null, float border = 0.01f)
        {
            float cw = w + border * 2f, ch = h + border * 2f;
            var root = fur.parent ? fur.parent : fur;
            var walls = new List<Bounds>();
            foreach (var bc in root.GetComponentsInChildren<BoxCollider>(true))
            {
                if (bc.isTrigger) continue;
                bool any = false; var b = new Bounds();
                for (int k = 0; k < 8; k++)
                {
                    var c = bc.center + Vector3.Scale(bc.size * 0.5f, new Vector3((k & 1) == 0 ? -1 : 1, (k & 2) == 0 ? -1 : 1, (k & 4) == 0 ? -1 : 1));
                    var l = fur.InverseTransformPoint(bc.transform.TransformPoint(c));
                    if (!any) { b = new Bounds(l, Vector3.zero); any = true; } else b.Encapsulate(l);
                }
                walls.Add(b);
            }
            bool Solid(float px, float py)
            {
                var p = new Vector3(px, py, wallZ - 0.06f);
                foreach (var b in walls) if (b.Contains(p)) return true;
                return false;
            }
            foreach (float x in xs)
            {
                if (x - cw * 0.5f < xMin || x + cw * 0.5f > xMax) continue;
                bool ok = true;
                foreach (float sx in new[] { -0.5f, 0f, 0.5f })
                foreach (float sy in new[] { -0.5f, 0f, 0.5f })
                    if (!Solid(x + sx * (cw - 0.02f), y + sy * (ch - 0.02f))) { ok = false; break; }
                if (!ok) continue;
                // a thin card on the wall face, the print on a quad just in front of it
                Deco(fur, name + "Card", new Vector3(x, y, wallZ + 0.004f), new Vector3(cw, ch, 0.008f), card ?? new Color(0.2f, 0.19f, 0.18f), 0.002f, default, 0f);
                return SignPainter.Face(fur, name, new Vector3(x, y, wallZ + 0.0095f), Quaternion.identity, w, h, mat);
            }
            Debug.Log($"[UrbanKit] {name} left out: no solid wall for it on {root.name} (wall face z {wallZ:0.00})");
            return null;
        }

        static void BlockedStairs(Transform fur, BuildCtx ctx, float hw)
        {
            var stairs = Node(fur, "Stairs (blocked)", Vector3.zero).transform;
            for (int i = 0; i < 6; i++)
                Solid(stairs, "Stair", new Vector3(-hw + 0.55f, 0.15f + i * 0.22f, -0.9f - i * 0.25f), new Vector3(0.85f, 0.22f, 0.28f), FloorWood * 0.8f, 0.02f);
            Debris(stairs, new Vector3(-hw + 0.7f, 0.1f, -1.5f), ctx, 5);
        }

        static void Kitchen(Transform fur, BuildCtx ctx, float hw, float hd, float counterLen, bool table, bool fridgeDown = false)
        {
            Counter(fur, new Vector3(0.3f - (3f - counterLen) * 0.5f, 0.07f, -hd + 0.55f), 0, counterLen, new Color(0.8f, 0.78f, 0.7f) * ctx.R(0.8f, 1f), new Color(0.35f, 0.36f, 0.38f), ctx, "lt_kitchen", "Kitchen Cabinet");
            var fridge = Fridge(fur, new Vector3(hw - 0.6f, fridgeDown ? 0.45f : 0.07f, -hd + (fridgeDown ? 1.4f : 0.6f)), 0);
            if (fridgeDown) fridge.transform.localRotation = Quaternion.Euler(0, 20, 90);
            Container(ctx, fridge, "lt_kitchen", "Fridge", 1, 2, null, 0.25f);
            if (table)
            {
                var tb = Table(fur, new Vector3(0.6f, 0.07f, -2.3f), ctx.R(-8f, 8f), new Vector3(1.1f, 0.75f, 0.8f), Wood);
                LootPoint(ctx, tb.transform, new Vector3(0, 0.82f, 0), "lt_kitchen", 0.45f);
                Chair(fur, new Vector3(0.6f, 0.07f, -1.6f), 180, Wood * 0.9f);
                Chair(fur, new Vector3(1.5f, 0.07f, -2.3f), -90 + ctx.R(-30, 30), Wood * 0.9f);
            }
        }

        /// <summary>Front room is a bedroom: someone was renting a single room.</summary>
        static void InteriorBedsit(Transform root, BuildCtx ctx, float w, float d)
        {
            var fur = Furniture(root);
            float hw = w * 0.5f, hd = d * 0.5f;
            Bed(fur, new Vector3(hw - 1.0f, 0.07f, 2.9f), 0, ctx.Pick(WallColors) * 0.75f);
            var wardrobe = Cabinet(fur, new Vector3(-hw + 0.52f, 0.07f, 2.7f), 90, new Vector3(1.2f, 2.0f, 0.55f), DarkWood);
            Container(ctx, wardrobe, "lt_house", "Wardrobe", 1, 2, null, 0.3f);
            var drawers = Cabinet(fur, new Vector3(-hw + 0.48f, 0.07f, 0.6f), 90, new Vector3(0.9f, 0.9f, 0.45f), Wood);
            Container(ctx, drawers, "lt_house", "Chest of Drawers", 1, 2, null, 0.3f);
            Deco(drawers.transform, "Mirror", new Vector3(0, 1.45f, -0.2f), new Vector3(0.6f, 0.8f, 0.03f), new Color(0.6f, 0.68f, 0.7f), 0.02f, default, 1f, 0.8f);
            Deco(fur, "Rug", new Vector3(0.2f, 0.115f, 1.9f), new Vector3(1.6f, 0.02f, 1.1f), ctx.Pick(WallColors) * 0.6f, 0.01f, new Vector3(0, ctx.R(-15f, 15f), 0), 0f);
            var side = Table(fur, new Vector3(hw - 0.4f, 0.07f, 1.45f), 0, new Vector3(0.45f, 0.5f, 0.45f), Wood);
            LootPoint(ctx, side.transform, new Vector3(0, 0.56f, 0), "lt_clinic", 0.35f);
            Kitchen(fur, ctx, hw, hd, 2.4f, false);
            var washer = Node(fur, "Washer", new Vector3(-hw + 1.7f, 0.07f, -hd + 0.55f)).transform;
            Solid(washer, "Body", new Vector3(0, 0.43f, 0), new Vector3(0.6f, 0.85f, 0.6f), White, 0.04f, default, 1f, 0.3f);
            Deco(washer, "Door", new Vector3(0, 0.45f, 0.31f), new Vector3(0.36f, 0.36f, 0.03f), new Color(0.2f, 0.24f, 0.26f), 0.12f, default, 1f, 0.6f);
            Container(ctx, washer.gameObject, "lt_house", "Washing Machine", 0, 1, null, 0.5f);
            BlockedStairs(fur, ctx, hw);
        }

        /// <summary>Someone holed up here: boxes everywhere, a mattress on the floor, the window boarded from inside.</summary>
        static void InteriorHoarder(Transform root, BuildCtx ctx, float w, float d)
        {
            var fur = Furniture(root);
            float hw = w * 0.5f, hd = d * 0.5f;
            for (int i = 0; i < 7; i++)
            {
                float s = ctx.R(0.45f, 0.7f);
                var pos = new Vector3(hw - 0.6f - (i % 2) * 0.75f, 0.07f + s * 0.5f + (i / 4) * 0.55f, 0.2f + (i % 4) * 0.75f);
                var box = Solid(fur, "Cardboard", pos, new Vector3(s, s, s), Cardboard * ctx.R(0.8f, 1.05f), 0.03f, new Vector3(0, ctx.R(-20f, 20f), 0));
                if (i < 3) Container(ctx, box, "lt_house", "Cardboard Box", 0, 2, null, 0.3f);
            }
            Deco(fur, "Mattress", new Vector3(-hw + 1.1f, 0.2f, 3.0f), new Vector3(1.0f, 0.2f, 1.95f), new Color(0.72f, 0.7f, 0.62f), 0.08f, new Vector3(0, ctx.R(-10f, 10f), 0));
            Deco(fur, "Blanket", new Vector3(-hw + 1.1f, 0.32f, 2.7f), new Vector3(1.05f, 0.06f, 1.2f), new Color(0.3f, 0.35f, 0.3f), 0.04f, new Vector3(0, ctx.R(-25f, 25f), 3));
            for (int i = 0; i < 3; i++)
                Deco(root, "Board", new Vector3(0.95f, 1.15f + i * 0.42f, hd - InnerFront), new Vector3(1.9f, 0.16f, 0.03f), Boards * ctx.R(0.8f, 1.1f), 0.01f, new Vector3(0, 0, ctx.R(-7f, 7f)));
            var tb = Table(fur, new Vector3(-0.3f, 0.07f, 0.5f), ctx.R(-20f, 20f), new Vector3(0.9f, 0.7f, 0.6f), DarkWood);
            LootPoint(ctx, tb.transform, new Vector3(0, 0.78f, 0), "lt_house", 0.6f);
            for (int i = 0; i < 4; i++)
                ModelBuilder.Cyl(tb.transform, "CleanTin", new Vector3(ctx.R(-0.3f, 0.3f), 0.8f, ctx.R(-0.2f, 0.2f)), 0.04f, 0.11f, new Color(0.6f, 0.62f, 0.6f), default, 1f, 0.5f);
            LootPoint(ctx, root, new Vector3(-hw + 1.9f, 0.12f, 2.0f), "lt_kitchen", 0.5f);
            Kitchen(fur, ctx, hw, hd, 1.8f, false, true);
            Debris(fur, new Vector3(0.2f, 0.1f, -2.4f), ctx, 6);
            BlockedStairs(fur, ctx, hw);
        }

        /// <summary>The front room was somebody's workshop: bench, tool chest, shelves of tins, tyres.</summary>
        static void InteriorWorkshop(Transform root, BuildCtx ctx, float w, float d)
        {
            var fur = Furniture(root);
            float hw = w * 0.5f, hd = d * 0.5f;
            var bench = Table(fur, new Vector3(hw - 0.62f, 0.07f, 1.9f), 90, new Vector3(2.0f, 0.9f, 0.7f), Wood * 0.9f);
            LootPoint(ctx, bench.transform, new Vector3(ctx.R(-0.6f, 0.6f), 0.98f, 0), "lt_hardware", 0.6f);
            Deco(bench.transform, "Pegboard", new Vector3(0, 1.6f, -0.32f), new Vector3(1.9f, 0.9f, 0.03f), new Color(0.55f, 0.45f, 0.32f), 0.01f);
            Deco(bench.transform, "Vice", new Vector3(0.7f, 1.0f, 0.15f), new Vector3(0.16f, 0.14f, 0.2f), Metal, 0.02f, default, 1f, 0.5f);
            var chest = Cabinet(fur, new Vector3(hw - 0.5f, 0.07f, 3.6f), -90, new Vector3(0.8f, 0.95f, 0.5f), new Color(0.65f, 0.14f, 0.12f));
            Container(ctx, chest, "lt_garage", "Tool Chest", 1, 3, null, 0.15f);
            var racks = Cabinet(fur, new Vector3(-hw + 0.48f, 0.07f, 2.4f), 90, new Vector3(1.7f, 1.9f, 0.45f), Metal);
            Container(ctx, racks, "lt_hardware", "Metal Shelving", 1, 2, null, 0.3f);
            for (int i = 0; i < 3; i++)
                ModelBuilder.Cyl(fur, "Tyre", new Vector3(-hw + 0.75f, 0.2f + i * 0.24f, 0.55f), 0.33f, 0.22f, new Color(0.09f, 0.09f, 0.1f));
            Deco(fur, "OilStain", new Vector3(0.1f, 0.105f, 1.6f), new Vector3(1.1f, 0.01f, 0.8f), new Color(0.12f, 0.11f, 0.1f), 0.2f, new Vector3(0, ctx.R(0, 90f), 0), 0f);
            Kitchen(fur, ctx, hw, hd, 3.0f, true);
            BlockedStairs(fur, ctx, hw);
        }

        /// <summary>Where the game starts: a barricaded front room with a bed, a lantern, a map and a crate of basics.</summary>
        static void SafehouseInterior(Transform root, BuildCtx ctx, float w, float d)
        {
            var fur = Furniture(root);
            float hw = w * 0.5f, hd = d * 0.5f;
            // window boarded from the inside, sandbags banked under it. MAP010: the bags were a row 0.2 m behind the front
            // door, across its whole width (x -2.3..-0.6, the door -2.3..-1.0) and with no collider, so the game began
            // with the way out barred by bags you walked through; they now sit against the front wall between the door
            // (its trim ends at x -0.9) and the bed (from x 1.2): x -0.83..0.83. The random draws are unchanged.
            for (int i = 0; i < 4; i++)
                Deco(root, "Board", new Vector3(0.95f, 1.0f + i * 0.36f, hd - InnerFront), new Vector3(1.95f, 0.17f, 0.03f), Boards * ctx.R(0.85f, 1.1f), 0.01f, new Vector3(0, 0, ctx.R(-5f, 5f)));
            for (int i = 0; i < 5; i++)
                Deco(fur, "Sandbag", new Vector3(-0.55f + (i % 3) * 0.55f + (i / 3) * 0.27f, 0.2f + (i / 3) * 0.24f, hd - InnerFront - 0.17f), new Vector3(0.55f, 0.24f, 0.32f), new Color(0.62f, 0.56f, 0.42f), 0.1f, new Vector3(0, ctx.R(-8f, 8f), 0));
            // somewhere to sleep
            Deco(fur, "Mattress", new Vector3(hw - 1.0f, 0.2f, 3.0f), new Vector3(1.0f, 0.2f, 1.95f), new Color(0.74f, 0.72f, 0.64f), 0.08f);
            Deco(fur, "SleepingBag", new Vector3(hw - 1.0f, 0.34f, 2.75f), new Vector3(0.8f, 0.12f, 1.5f), new Color(0.2f, 0.36f, 0.3f), 0.06f, new Vector3(0, 4, 0));
            Deco(fur, "Pillow", new Vector3(hw - 1.0f, 0.36f, 3.75f), new Vector3(0.6f, 0.12f, 0.32f), White, 0.06f);
            // table, lantern, radio
            var tb = Table(fur, new Vector3(-hw + 0.85f, 0.07f, 1.7f), 90, new Vector3(1.3f, 0.76f, 0.7f), Wood);
            ModelBuilder.Cyl(tb.transform, "CleanLanternBase", new Vector3(0.3f, 0.85f, 0), 0.07f, 0.1f, new Color(0.15f, 0.3f, 0.2f), default, 1f, 0.4f);
            ModelBuilder.Glow(tb.transform, "LanternGlow", new Vector3(0.3f, 0.97f, 0), new Vector3(0.11f, 0.14f, 0.11f), new Color(1f, 0.82f, 0.5f));
            var lamp = Node(tb.transform, "Lantern", new Vector3(0.3f, 1.05f, 0));
            lamp.layer = Layers.IgnoreRaycast;
            var light = lamp.AddComponent<Light>();
            light.type = LightType.Point; light.color = new Color(1f, 0.78f, 0.5f); light.range = 7.5f; light.intensity = 2.6f; light.shadows = LightShadows.None;
            Deco(tb.transform, "Radio", new Vector3(-0.3f, 0.9f, 0.05f), new Vector3(0.3f, 0.18f, 0.12f), new Color(0.2f, 0.2f, 0.22f), 0.02f, new Vector3(0, 15, 0));
            Deco(tb.transform, "Paper", new Vector3(0f, 0.8f, -0.1f), new Vector3(0.3f, 0.005f, 0.21f), White, 0.002f, new Vector3(0, -12, 0), 0f);
            Chair(fur, new Vector3(-hw + 1.7f, 0.07f, 1.7f), -90, Wood * 0.9f);
            // the map on the wall, with the places that matter circled
            // MAP010 (rework 3b): the front door's leaf, when it hangs open (HouseKit.FrontDoor's coin flip), lies along
            // this wall from the front wall's inner face to 0.86 m back, 0.24 m off the wall; at z 3.0 the map's front 0.6 m
            // was behind it. The map hangs 0.1 m behind the leaf's far edge now (its own half width 0.68 m)
            var map = Node(root, "MapBoard", new Vector3(-hw + 0.255f, 1.55f, hd - InnerFront - 0.9f - 0.1f - 0.68f), 90).transform;
            // MAP010: the map was a flat cream box (1.3 x 0.9 m) with red squares, the first flat panel the player saw;
            // it is a printed town plan now (SignPainter.Map) on a dark board, ringed in red marker
            Deco(map, "MapBacking", Vector3.zero, new Vector3(1.36f, 0.96f, 0.015f), DarkWood, 0.005f, default, 0f);
            SignPainter.Face(map, "MapFace", new Vector3(0f, 0f, 0.0085f), Quaternion.identity, 1.3f, 0.9f, SignPainter.Map("MORRISTON", 7, 1.3f / 0.9f));
            for (int i = 0; i < 5; i++)
                Deco(map, "Paper", new Vector3(ctx.R(-0.5f, 0.5f), ctx.R(-0.3f, 0.3f), 0.012f), new Vector3(0.09f, 0.09f, 0.004f), new Color(0.7f, 0.12f, 0.1f), 0.03f, default, 0f);
            // the crate: always the same basics, so every run starts with a light and a first meal
            var crate = Solid(fur, "Crate", new Vector3(hw - 0.62f, 0.45f, 0.75f), new Vector3(0.9f, 0.75f, 0.7f), new Color(0.36f, 0.4f, 0.28f), 0.04f);
            Deco(crate.transform, "Stripe", new Vector3(0, 0.1f, 0.355f), new Vector3(0.6f, 0.12f, 0.01f), new Color(0.85f, 0.8f, 0.6f), 0.01f, default, 0f);
            var lc = Container(ctx, crate, "lt_house", "Safehouse Crate", 0, 0, null, 0f);
            lc.respawns = false;
            lc.weaponPartsChance = 0f;
            foreach (var id in new[] { "flashlight", "bandage", "bandage", "water_bottle", "canned_beans", "duct_tape" })
            {
                var def = ctx.cat.I<ItemDefinition>(id);
                if (def) lc.alwaysContains.Add(def);
            }
            // kitchen at the back still has cupboards worth a look
            Kitchen(fur, ctx, hw, hd, 2.4f, false);
            for (int i = 0; i < 3; i++)
                ModelBuilder.Cyl(fur, "CleanWaterDrum", new Vector3(-hw + 1.7f + i * 0.5f, 0.42f, -hd + 0.5f), 0.22f, 0.7f, new Color(0.2f, 0.4f, 0.62f), default, 1f, 0.3f);
            BlockedStairs(fur, ctx, hw);
            // where the player stands at the start, facing the front door
            Node(root, "PlayerSpawn", new Vector3(0.1f, 0.12f, 0.6f), 0f).AddComponent<SpawnMarker>();
        }

        /// <summary>Things that make one terrace front different from the next: bay windows, door canopies, brick dados.</summary>
        static void FacadeExtras(Transform f, BuildCtx ctx, float w, Color wall, Color trim, int facade, float doorX)
        {
            if (facade <= 0) return;
            bool open = f.parent.Find("Walls") != null;
            float hw = w * 0.5f;
            if (facade == 1)
            {
                // red brick up to the sills, either side of the door
                Deco(f, "BrickDado", new Vector3((doorX + 0.75f + hw) * 0.5f, 0.5f, 0.02f), new Vector3(hw - doorX - 0.75f, 0.9f, 0.05f), Brick, 0.01f);
                Deco(f, "BrickDado", new Vector3((-hw + doorX - 0.75f) * 0.5f, 0.5f, 0.02f), new Vector3(Mathf.Max(0.1f, doorX - 0.75f + hw), 0.9f, 0.05f), Brick, 0.01f);
                if (!open)
                {
                    // boxed bay window with its own little roof
                    var bay = Node(f, "Bay", new Vector3(hw - 1.9f, 0, 0.3f)).transform;
                    Solid(bay, "BayWall", new Vector3(0, 0.45f, 0), new Vector3(2.0f, 0.9f, 0.6f), Brick, 0.02f);
                    Deco(bay, "Glass", new Vector3(0, 1.5f, 0.27f), new Vector3(1.8f, 1.2f, 0.05f), DarkGlass, 0.01f, default, 0.4f, 0.6f);
                    Deco(bay, "BayFrame", new Vector3(0, 1.5f, 0), new Vector3(2.0f, 1.25f, 0.55f), trim, 0.02f);
                    Deco(bay, "RoofSlab", new Vector3(0, 2.25f, 0.05f), new Vector3(2.2f, 0.14f, 0.8f), Slate, 0.03f, new Vector3(14, 0, 0)).layer = Layers.IgnoreRaycast;
                }
            }
            else
            {
                // slate canopy on brackets over the door, stone blocks up the corners
                var c = Deco(f, "RoofSlab", new Vector3(doorX, 2.62f, 0.45f), new Vector3(1.7f, 0.1f, 0.95f), Slate, 0.02f, new Vector3(16, 0, 0));
                c.layer = Layers.IgnoreRaycast;
                foreach (var sx in new[] { -0.75f, 0.75f })
                    Deco(f, "Bracket", new Vector3(doorX + sx, 2.4f, 0.25f), new Vector3(0.07f, 0.35f, 0.5f), trim, 0.02f, new Vector3(-30, 0, 0)).layer = Layers.IgnoreRaycast;
                for (int i = 0; i < 9; i++)
                    foreach (var sx in new[] { -1f, 1f })
                        Deco(f, "Quoin", new Vector3(sx * (hw - 0.17f), 0.35f + i * 0.6f, 0.02f), new Vector3(i % 2 == 0 ? 0.42f : 0.28f, 0.3f, 0.06f), Stone, 0.02f);
            }
        }

        // ------------------------------------------------------------------ shops with a staff back room
        public const float ShopWidth = TerraceWidth + 0.6f, ShopDepth = TerraceDepth + 3.6f;

        enum ShopKind { Retail, Food, Service, Pub }
        static ShopKind KindOf(ShopType t)
        {
            switch (t.sign)
            {
                case "CAFE": case "TAKEAWAY": case "BUTCHER": return ShopKind.Food;
                case "BARBER": case "BOOKIES": return ShopKind.Service;
                case "PUB": return ShopKind.Pub;
                default: return ShopKind.Retail;
            }
        }

        /// <summary>
        /// High-street shop: shop floor at the front, a wall with a "staff only" door, then a back room with lockers,
        /// a tea table and the stock. What is on the shop floor depends on the kind of shop.
        /// </summary>
        public static void ShopUnit(Transform root, BuildCtx ctx, ShopType type, Color wall, Color trim)
        {
            // rework 2: the building kit (Editor/Buildings) builds the shopfront and the flat above when its pieces are there
            if (KitMeshes.Ready) { ShopUnitKit(root, ctx, type, wall, trim); return; }
            float w = ShopWidth, d = ShopDepth, hw = w * 0.5f, hd = d * 0.5f, t = 0.22f;
            float h1 = FloorH + 0.45f, wh = FloorH + 0.4f;
            float pz = -hd + 3.7f;                                         // the partition between shop floor and back room
            Solid(root, "Foundation", new Vector3(0, -1.45f, 0), new Vector3(w, 3f, d), Stone * 0.85f, 0.03f);
            var walls = Node(root, "Walls", new Vector3(0, 0.05f, 0)).transform;
            Wall(walls, new Vector3(-hw, 0, hd - t / 2), new Vector3(hw, 0, hd - t / 2), wh, t, wall,
                new List<Opening> { Opening.Door(1.1f, 1.35f, 2.3f), new Opening(w * 0.62f, 3.2f, 2.0f, 0.55f, true) }, trim);
            Wall(walls, new Vector3(hw, 0, -hd + t / 2), new Vector3(-hw, 0, -hd + t / 2), wh, t, wall, new List<Opening> { Opening.Door(w - 1.2f, 1.3f) }, trim);
            Wall(walls, new Vector3(-hw + t / 2, 0, -hd + t), new Vector3(-hw + t / 2, 0, hd - t), wh, t, wall * 0.97f, null, trim);
            Wall(walls, new Vector3(hw - t / 2, 0, hd - t), new Vector3(hw - t / 2, 0, -hd + t), wh, t, wall * 0.97f, null, trim);
            Wall(walls, new Vector3(-hw + t, 0, pz), new Vector3(hw - t, 0, pz), wh, 0.12f, new Color(0.78f, 0.77f, 0.72f), new List<Opening> { Opening.Door(w - t * 2f - 1.0f, 1.05f, 2.1f) }, trim);
            Solid(root, "UpperFloor", new Vector3(0, h1 + FloorH * 0.5f, 0), new Vector3(w, FloorH, d), wall, 0.04f);
            Deco(root, "Lino", new Vector3(0, 0.07f, (pz + hd) * 0.5f), new Vector3(w - 0.4f, 0.04f, hd - pz - 0.3f), new Color(0.55f, 0.55f, 0.52f), 0.01f, default, 0f);
            Deco(root, "Floor", new Vector3(0, 0.07f, (pz - hd) * 0.5f), new Vector3(w - 0.4f, 0.04f, pz + hd - 0.3f), FloorWood * 0.7f, 0.01f, default, 0f);
            Deco(root, "Ceiling", new Vector3(0, h1 - 0.02f, 0), new Vector3(w - 0.4f, 0.06f, d - 0.4f), new Color(0.75f, 0.74f, 0.7f), 0.01f, default, 0f);
            // shop front
            var f = Node(root, "Facade", new Vector3(0, 0, hd)).transform;
            Deco(f, "Fascia", new Vector3(0, h1 - 0.25f, 0.1f), new Vector3(w - 0.2f, 0.6f, 0.12f), type.color, 0.04f);
            Text(ctx, f, type.sign, new Vector3(0, h1 - 0.25f, 0.18f), 180, type.sign.Length > 9 ? 0.26f : 0.34f, new Color(0.92f, 0.9f, 0.82f));
            if (ctx.Chance(0.4f))
                for (int i = 0; i < 6; i++)
                    Deco(f, "Awning", new Vector3(-hw + 0.5f + i * (w - 1f) / 5f, h1 - 0.75f, 0.55f), new Vector3((w - 1f) / 5f, 0.08f, 0.9f), i % 2 == 0 ? type.color : new Color(0.85f, 0.83f, 0.78f), 0.02f, new Vector3(-18, 0, 0)).layer = Layers.IgnoreRaycast;
            Window(f, new Vector3(-hw + 1.4f, h1 + 1.4f, 0.02f), 1.1f, 1.2f, trim, ctx, ctx.Chance(0.4f) ? 1 : 0);
            Window(f, new Vector3(hw - 1.4f, h1 + 1.4f, 0.02f), 1.1f, 1.2f, trim, ctx, ctx.Chance(0.4f) ? 1 : 2);
            if (ctx.Chance(0.45f)) Tag(f, new Vector3(0f, h1 + 1.35f, 0.05f), ctx, 2.4f);
            GableRoof(root, w, d, h1 + FloorH + 0.05f, 1.6f, Slate, wall * 0.95f, 0.2f);
            ShopInterior(root, ctx, type, w, d, pz, t);
        }

        /// <summary>The shop floor (by kind of shop), the staff door and the back room; shared by the old and the kit shop.</summary>
        static void ShopInterior(Transform root, BuildCtx ctx, ShopType type, float w, float d, float pz, float t)
        {
            float hw = w * 0.5f, hd = d * 0.5f;
            var fur = Furniture(root);
            Color shelf = new Color(0.7f, 0.7f, 0.68f), dark = new Color(0.3f, 0.3f, 0.32f);
            switch (KindOf(type))
            {
                case ShopKind.Pub:
                {
                    // the bar along the side wall, bottles behind it, tables and stools in the room
                    Counter(fur, new Vector3(hw - 0.75f, 0.07f, 1.0f), -90, 4.2f, new Color(0.3f, 0.18f, 0.1f), new Color(0.22f, 0.14f, 0.08f), ctx, "lt_kitchen", "Bar");
                    var back = Cabinet(fur, new Vector3(hw - 0.3f, 0.07f, 1.0f), -90, new Vector3(3.6f, 2.0f, 0.35f), new Color(0.25f, 0.16f, 0.1f));
                    Container(ctx, back, "lt_store", "Back Bar", 1, 3, null, 0.15f);
                    for (int i = 0; i < 3; i++)
                    {
                        var tb = Table(fur, new Vector3(-1.4f + (i % 2) * 0.9f, 0.07f, -0.6f + i * 1.5f), ctx.R(-15f, 15f), new Vector3(0.75f, 0.72f, 0.75f), new Color(0.3f, 0.2f, 0.12f));
                        LootPoint(ctx, tb.transform, new Vector3(0, 0.78f, 0), "lt_kitchen", 0.35f);
                        Chair(fur, tb.transform.localPosition + new Vector3(0.7f, 0, 0), -90 + ctx.R(-30, 30), new Color(0.3f, 0.2f, 0.12f));
                        if (i != 1) Chair(fur, tb.transform.localPosition + new Vector3(-0.7f, 0, 0), 90 + ctx.R(-30, 30), new Color(0.3f, 0.2f, 0.12f));
                    }
                    Deco(fur, "Bench", new Vector3(-hw + 0.45f, 0.45f, 1.0f), new Vector3(0.5f, 0.1f, 4.5f), new Color(0.35f, 0.12f, 0.1f), 0.03f);
                    break;
                }
                case ShopKind.Food:
                {
                    // counter across the room, kitchen behind it, customers in front
                    Counter(fur, new Vector3(0.6f, 0.07f, 0.5f), 180, 3.6f, type.color * 0.9f, dark, ctx, type.loot, "Counter");
                    var cooker = Cabinet(fur, new Vector3(hw - 0.6f, 0.07f, -1.1f), -90, new Vector3(0.9f, 0.92f, 0.65f), Metal);
                    Container(ctx, cooker, type.loot, type.sign == "BUTCHER" ? "Meat Locker" : "Cooker", 0, 2, null, 0.35f);
                    var fr = Fridge(fur, new Vector3(-hw + 0.62f, 0.07f, -1.6f), 90);
                    Container(ctx, fr, "lt_kitchen", "Fridge", 1, 3, null, 0.2f);
                    var prep = Table(fur, new Vector3(-0.3f, 0.07f, -1.3f), 0, new Vector3(1.4f, 0.9f, 0.7f), Metal);
                    LootPoint(ctx, prep.transform, new Vector3(0, 0.98f, 0), type.loot, 0.5f);
                    // MAP010: the menu board was a bare flat panel, and at x 0.6 its right end hung 15 cm down over the
                    // staff door's head (the wall-panel audit); now it is a printed menu on a black card, hung on the
                    // partition (face at pz + 0.06) only where the wall is solid behind all of it
                    HangNotice(fur, "MenuBoard", new[] { 0.6f, 0.2f, -0.2f, -0.6f, -1.0f }, -hw + t + 0.1f, hw - t - 0.1f, 2.3f, pz + 0.06f, 2.5f, 0.62f,
                        SignPainter.Get(type.sign == "CAFE" ? "TEA  COFFEE  TOAST  BREAKFAST" : type.sign == "BUTCHER" ? "BEEF  PORK  LAMB  SAUSAGES" : "FISH  CHIPS  PIES  PEAS",
                            new Color(0.1f, 0.1f, 0.11f), new Color(0.92f, 0.9f, 0.82f), 2.5f / 0.62f, SignPainter.Style.Board, "Open 7 days - cash only"),
                        new Color(0.12f, 0.12f, 0.13f), 0.045f);
                    if (type.sign == "CAFE")
                        for (int i = 0; i < 3; i++)
                        {
                            var tb = Table(fur, new Vector3(i == 1 ? -1.6f : 1.2f, 0.07f, 2.0f + i * 1.3f), ctx.R(-10f, 10f), new Vector3(0.8f, 0.74f, 0.8f), Wood);
                            if (i == 0) LootPoint(ctx, tb.transform, new Vector3(0, 0.8f, 0), "lt_kitchen", 0.4f);
                            Chair(fur, tb.transform.localPosition + new Vector3(0.75f, 0, 0), -90 + ctx.R(-20, 20), type.color * 0.8f);
                            Chair(fur, tb.transform.localPosition + new Vector3(-0.75f, 0, ctx.R(-0.2f, 0.2f)), 90, type.color * 0.8f);
                        }
                    else
                    {
                        var disp = Cabinet(fur, new Vector3(1.4f, 0.07f, 2.6f), -90, new Vector3(2.2f, 1.1f, 0.7f), new Color(0.75f, 0.82f, 0.86f));
                        Container(ctx, disp, "lt_kitchen", "Display Fridge", 0, 2, null, 0.4f);
                        Deco(fur, "Bench", new Vector3(-hw + 0.5f, 0.45f, 2.6f), new Vector3(0.4f, 0.08f, 2.2f), Wood, 0.02f);
                    }
                    break;
                }
                case ShopKind.Service:
                {
                    if (type.sign == "BARBER")
                    {
                        for (int i = 0; i < 3; i++)
                        {
                            float z = 0.6f + i * 1.6f;
                            Deco(fur, "Mirror", new Vector3(hw - 0.24f, 1.5f, z), new Vector3(0.03f, 1.0f, 0.8f), new Color(0.62f, 0.7f, 0.72f), 0.01f, default, 1f, 0.8f);
                            var ch = Node(fur, "BarberChair", new Vector3(hw - 1.2f, 0.07f, z), -90 + ctx.R(-25f, 25f)).transform;
                            Solid(ch, "Base", new Vector3(0, 0.25f, 0), new Vector3(0.5f, 0.5f, 0.5f), Metal, 0.1f);
                            Deco(ch, "Seat", new Vector3(0, 0.58f, 0), new Vector3(0.6f, 0.14f, 0.6f), new Color(0.5f, 0.12f, 0.12f), 0.05f);
                            Deco(ch, "Back", new Vector3(0, 1.0f, -0.28f), new Vector3(0.6f, 0.75f, 0.12f), new Color(0.5f, 0.12f, 0.12f), 0.05f);
                            var unit = Cabinet(fur, new Vector3(hw - 0.5f, 0.07f, z + 0.8f), -90, new Vector3(0.5f, 0.85f, 0.4f), DarkWood);
                            Container(ctx, unit, "lt_clinic", "Drawer", 0, 1, null, 0.45f);
                        }
                        Couch(fur, new Vector3(-hw + 0.7f, 0.07f, 1.4f), 90, new Color(0.2f, 0.2f, 0.22f));
                    }
                    else
                    {
                        // bookies: a wall of screens, standing tables, a counter behind glass
                        for (int i = 0; i < 4; i++)
                            Deco(fur, "Screen", new Vector3(-hw + 0.25f, 1.9f, 0.4f + i * 1.25f), new Vector3(0.05f, 0.65f, 1.05f), new Color(0.07f, 0.08f, 0.09f), 0.01f, default, 1f, 0.7f);
                        for (int i = 0; i < 3; i++)
                        {
                            var tb = Table(fur, new Vector3(-0.2f + (i % 2) * 1.3f, 0.07f, 1.2f + i * 1.4f), 0, new Vector3(0.6f, 1.1f, 0.6f), DarkWood);
                            LootPoint(ctx, tb.transform, new Vector3(0, 1.16f, 0), "lt_house", 0.25f);
                        }
                        Deco(fur, "Glass", new Vector3(0.3f, 1.6f, -1.25f), new Vector3(3.2f, 1.2f, 0.03f), Glass, 0.01f, default, 0.4f, 0.6f);
                    }
                    Counter(fur, new Vector3(0.3f, 0.07f, -1.6f), 0, 3.0f, type.color * 0.9f, dark, ctx, type.loot, "Counter");
                    break;
                }
                default:
                {
                    Counter(fur, new Vector3(hw - 0.56f, 0.07f, 3.4f), -90, 2.4f, type.color * 0.9f, dark, ctx, type.loot, "Counter");
                    Shelf(fur, new Vector3(-hw + 0.75f, 0.07f, 0.2f), 90, 3.8f, shelf, ctx, type.loot, 0.5f);
                    Shelf(fur, new Vector3(0.45f, 0.07f, 0.4f), 90, 4.2f, shelf, ctx, type.loot, 0.5f);
                    var rack = Cabinet(fur, new Vector3(hw - 0.5f, 0.07f, 0.4f), -90, new Vector3(1.6f, 1.8f, 0.45f), shelf);
                    Container(ctx, rack, type.loot, "Display Rack", 0, 2, null, 0.3f);
                    break;
                }
            }
            Debris(fur, new Vector3(-1.2f, 0.1f, 4.2f), ctx, 4);
            StaffRoom(fur, ctx, type.loot, -hw + t, hw - t, -hd + t, pz - 0.06f, false);
        }

        /// <summary>
        /// Back-of-house fittings in the rectangle x0..x1, z0..z1 (z1 is the partition side): staff lockers, a tea
        /// table, a sink unit, and the stock. big = add a manager's desk, filing cabinet and safe.
        /// </summary>
        static void StaffRoom(Transform fur, BuildCtx ctx, string loot, float x0, float x1, float z0, float z1, bool big)
        {
            float cx = (x0 + x1) * 0.5f;
            Color lockerCol = ctx.Pick(new[] { new Color(0.3f, 0.4f, 0.5f), new Color(0.5f, 0.5f, 0.52f), new Color(0.35f, 0.45f, 0.35f) });
            int lockers = big ? 4 : 2;
            for (int i = 0; i < lockers; i++)
            {
                var locker = Cabinet(fur, new Vector3(x0 + 0.3f, 0.07f, z1 - 0.45f - i * 0.56f), 90, new Vector3(0.5f, 1.9f, 0.5f), lockerCol);
                locker.name = "Locker";
                Container(ctx, locker, i % 2 == 0 ? "lt_house" : "lt_clinic", "Staff Locker", 0, 2, null, 0.35f);
            }
            var tb = Table(fur, new Vector3(cx - 0.5f, 0.07f, (z0 + z1) * 0.5f + 0.2f), ctx.R(-12f, 12f), new Vector3(1.0f, 0.74f, 0.8f), Wood);
            LootPoint(ctx, tb.transform, new Vector3(0, 0.8f, 0), "lt_kitchen", 0.5f);
            Deco(tb.transform, "CleanMug", new Vector3(0.25f, 0.82f, 0.15f), new Vector3(0.08f, 0.1f, 0.08f), White, 0.02f);
            Chair(fur, tb.transform.localPosition + new Vector3(0, 0, 0.75f), 180 + ctx.R(-25, 25), new Color(0.25f, 0.3f, 0.4f));
            Chair(fur, tb.transform.localPosition + new Vector3(-0.8f, 0, 0), 90 + ctx.R(-25, 25), new Color(0.25f, 0.3f, 0.4f));
            Counter(fur, new Vector3(cx + 0.9f, 0.07f, z0 + 0.36f), 0, 1.2f, new Color(0.75f, 0.75f, 0.72f), new Color(0.4f, 0.4f, 0.42f), ctx, "lt_kitchen", "Staff Kitchen");
            // MAP010 (tenth playtest, "yellow rectangles floating inside the house"): the staff notice was a 0.9 x 0.6 m box
            // in flat olive (no surface layer: DetailRules maps "poster" to none) at a fixed spot 0.9 m right of the room's
            // middle, 1.7 m up; in a shop that is in front of the kit's back window (x 0.83..1.58, y 1.4..2.3). It is a
            // printed notice now, hung only where the drawn wall is solid behind all of it, else left out.
            // (clear of the lockers along x0 and the stock cupboard at x1)
            HangNotice(fur, "StaffNotice", new[] { cx + 0.9f, cx - 0.2f, cx + 0.4f, cx - 0.7f, cx + 1.4f }, x0 + 0.85f, x1 - 0.95f, 1.7f, z0, 0.62f, 0.44f,
                SignPainter.Get("STAFF NOTICE", new Color(0.92f, 0.9f, 0.84f), new Color(0.12f, 0.12f, 0.14f), 0.62f / 0.44f, SignPainter.Style.Board, "Wash hands - Rota on the door - Keep fire exit clear"));
            // stock
            var stock = Cabinet(fur, new Vector3(x1 - 0.3f, 0.07f, z0 + 1.0f), -90, new Vector3(1.0f, 1.85f, 0.5f), Metal);
            Container(ctx, stock, loot, "Stock Cupboard", 1, 3, null, 0.2f);
            for (int i = 0; i < (big ? 5 : 3); i++)
            {
                float s = ctx.R(0.4f, 0.6f);
                var box = Solid(fur, "Cardboard", new Vector3(x1 - 0.45f - (i % 2) * 0.6f, 0.07f + s * 0.5f + (i / 2) * 0.5f, z1 - 0.5f - (i % 2) * 0.1f), new Vector3(s, s, s), Cardboard * ctx.R(0.8f, 1.05f), 0.03f, new Vector3(0, ctx.R(-20f, 20f), 0));
                if (i == 0) Container(ctx, box, loot, "Stock Box", 1, 2, null, 0.25f);
            }
            if (big)
            {
                var desk = Table(fur, new Vector3(x1 - 1.3f, 0.07f, z0 + 2.3f), 90, new Vector3(1.5f, 0.76f, 0.75f), DarkWood);
                LootPoint(ctx, desk.transform, new Vector3(0.3f, 0.82f, 0), loot, 0.4f);
                Deco(desk.transform, "Screen", new Vector3(-0.3f, 1.0f, -0.1f), new Vector3(0.5f, 0.35f, 0.05f), new Color(0.08f, 0.08f, 0.09f), 0.01f, default, 1f, 0.6f);
                Chair(fur, new Vector3(x1 - 2.1f, 0.07f, z0 + 2.3f), 90, new Color(0.15f, 0.15f, 0.17f));
                var files = Cabinet(fur, new Vector3(x1 - 0.32f, 0.07f, z0 + 3.2f), -90, new Vector3(0.5f, 1.3f, 0.6f), new Color(0.5f, 0.52f, 0.5f));
                Container(ctx, files, "lt_house", "Filing Cabinet", 0, 2, null, 0.4f);
                var safe = Cabinet(fur, new Vector3(x1 - 2.6f, 0.07f, z0 + 0.36f), 0, new Vector3(0.6f, 0.7f, 0.55f), new Color(0.2f, 0.22f, 0.24f));
                var sc = Container(ctx, safe, loot, "Safe", 2, 3, null, 0.05f);
                sc.searchTime = 4f;                      // it takes a while to get into
                sc.weaponPartsChance = 0.35f;
            }
        }

        /// <summary>Staff area across the back of a big store: a partition with a door, then staff room, stock and office.</summary>
        public static void BackOfHouse(Transform root, BuildCtx ctx, float w, float d, float depth, float wallHeight, Color wall, string loot)
        {
            float hw = w * 0.5f, hd = d * 0.5f, t = 0.25f;
            float pz = -hd + depth;
            var walls = root.Find("Walls");
            if (!walls) walls = Node(root, "Walls", new Vector3(0, 0.05f, 0)).transform;
            float len = w - t * 2f;
            Wall(walls, new Vector3(-hw + t, 0, pz), new Vector3(hw - t, 0, pz), wallHeight, 0.14f, new Color(0.76f, 0.75f, 0.7f),
                new List<Opening> { Opening.Door(len * 0.3f, 1.2f, 2.2f), Opening.Door(len * 0.82f, 1.6f, 2.4f) }, Stone);
            // staff room on the left, stock and office on the right
            Wall(walls, new Vector3(0.6f, 0, pz - 0.07f), new Vector3(0.6f, 0, -hd + t), wallHeight, 0.12f, new Color(0.76f, 0.75f, 0.7f),
                new List<Opening> { Opening.Door((depth - t) * 0.5f, 1.1f, 2.1f) }, Stone);
            var fur = Furniture(root);
            StaffRoom(fur, ctx, loot, -hw + t, 0.5f, -hd + t + 0.7f, pz - 0.08f, false);
            StaffRoom(fur, ctx, loot, 0.75f, hw - t, -hd + t, pz - 0.08f, true);
            // pallets of stock
            for (int i = 0; i < Mathf.Clamp(Mathf.FloorToInt((hw - 3f) / 1.6f), 0, 3); i++)
            {
                var pal = Node(fur, "Pallet", new Vector3(2.2f + i * 1.6f, 0.07f, pz - 1.0f), ctx.R(-8f, 8f)).transform;
                Solid(pal, "Pallet", new Vector3(0, 0.07f, 0), new Vector3(1.2f, 0.14f, 1.0f), Boards * 0.9f, 0.01f);
                for (int k = 0; k < 4; k++)
                    Deco(pal, "Cardboard", new Vector3((k % 2 - 0.5f) * 0.55f, 0.4f + (k / 2) * 0.5f, ctx.R(-0.15f, 0.15f)), new Vector3(0.5f, 0.48f, 0.6f), Cardboard * ctx.R(0.8f, 1.05f), 0.02f);
            }
        }

        // ------------------------------------------------------------------ bungalow (the estates up the hill)
        public const float BungalowWidth = 9.6f, BungalowDepth = 7.6f;

        /// <summary>Single-storey 1960s bungalow, always enterable: living room and kitchen on one side, bedroom on the other.</summary>
        public static void Bungalow(Transform root, BuildCtx ctx, Color wall, Color roof, int style)
        {
            // rework 2: the building kit's bungalow (Editor/Buildings/UrbanKit.Other.cs), same plan and interior
            if (KitMeshes.Ready) { BungalowKit(root, ctx, wall, roof, style); return; }
            float w = BungalowWidth, d = BungalowDepth, h = 2.6f, hw = w * 0.5f, hd = d * 0.5f, t = 0.2f;
            Solid(root, "Foundation", new Vector3(0, -1.45f, 0), new Vector3(w, 3f, d), Brick * 0.9f, 0.03f);
            Shell(root, w, d, h, wall,
                new List<Opening> { Opening.Door(w * 0.44f, 1.15f, 2.1f), Opening.Window(w * 0.17f, 1.8f, 1.2f, 0.9f), Opening.Window(w * 0.8f, 1.6f, 1.2f, 0.9f) },
                new List<Opening> { Opening.Window(w * 0.25f, 1.2f, 1.1f, 1.0f), Opening.Door(w * 0.7f, 1.0f, 2.05f) },
                new List<Opening> { Opening.Window(d * 0.5f, 1.2f, 1.1f, 1.0f) }, new List<Opening> { Opening.Window(d * 0.5f, 1.2f, 1.1f, 1.0f) }, White, FloorWood * 0.8f, t);
            GableRoof(root, w, d, h + 0.15f, 1.35f, roof, wall * 0.95f, 0.4f);
            var ch = Node(root, "Chimney", new Vector3(-hw + 1.2f, h + 1.2f, 0.3f)).transform;
            Deco(ch, "Stack", new Vector3(0, 0.4f, 0), new Vector3(0.55f, 1.2f, 0.55f), Brick, 0.03f).layer = Layers.IgnoreRaycast;
            var f = Node(root, "Facade", new Vector3(0, 0, hd)).transform;
            // the brick band either side of the front door (it ran straight across the doorway: sixth playtest, "bricks
            // across the doorways in some houses"); the door is the front wall's opening at w * 0.44, 1.15 m wide
            float doorL = -hw + w * 0.44f - 0.6f, doorR = -hw + w * 0.44f + 0.6f;
            Deco(f, "BrickDado", new Vector3((-hw + doorL) * 0.5f, 0.3f, 0.02f), new Vector3(doorL + hw, 0.5f, 0.05f), Brick, 0.01f);
            Deco(f, "BrickDado", new Vector3((doorR + hw) * 0.5f, 0.3f, 0.02f), new Vector3(hw - doorR, 0.5f, 0.05f), Brick, 0.01f);
            Solid(root, "Step", new Vector3(-w * 0.06f, -0.02f, hd + 0.3f), new Vector3(1.4f, 0.22f, 0.6f), Concrete, 0.03f);
            if (ctx.Chance(0.3f)) Tag(f, new Vector3(hw - 4.4f, 1.5f, 0.05f), ctx, 1.2f);

            BungalowInterior(root, ctx, root.Find("Walls"), w, d, h, t, style);
        }

        /// <summary>The bungalow's partition, wallpaper, carpet and furniture (shared by the old and the kit bungalow).</summary>
        static void BungalowInterior(Transform root, BuildCtx ctx, Transform walls, float w, float d, float h, float t, int style)
        {
            float hw = w * 0.5f, hd = d * 0.5f;
            // inside: a wall splits the bedroom (right) from the living room and kitchen (left)
            float px = 1.3f;
            Wall(walls, new Vector3(px, 0, hd - t), new Vector3(px, 0, -hd + t), h, 0.12f, Wallpapers[style % Wallpapers.Length], new List<Opening> { Opening.Door(2.4f, 1.0f, 2.05f) }, White);
            Deco(root, "Wallpaper", new Vector3(-hw + t + 0.012f, h * 0.5f + 0.05f, 0), new Vector3(0.02f, h - 0.1f, d - 0.5f), Wallpapers[style % Wallpapers.Length], 0.005f, default, 0f);
            Deco(root, "Carpet", new Vector3((px + hw) * 0.5f, 0.1f, 0), new Vector3(hw - px - 0.3f, 0.02f, d - 0.6f), Carpets[style % 2], 0.01f, default, 0f);
            var fur = Furniture(root);
            // living room
            Couch(fur, new Vector3(-hw + 0.7f, 0.07f, 1.6f), 90, ctx.Pick(Renders) * 0.7f);
            var tv = Cabinet(fur, new Vector3(px - 0.4f, 0.07f, 1.9f), -90, new Vector3(1.2f, 0.55f, 0.42f), DarkWood);
            Container(ctx, tv, "lt_house", "TV Cabinet", 1, 2);
            Deco(tv.transform, "TV", new Vector3(0, 0.8f, 0), new Vector3(0.85f, 0.5f, 0.07f), new Color(0.08f, 0.08f, 0.09f), 0.02f, default, 1f, 0.6f);
            LootPoint(ctx, root, new Vector3(-1.4f, 0.12f, 1.2f), "lt_house", 0.4f);
            // kitchen along the back
            Counter(fur, new Vector3(-hw + 2.0f, 0.07f, -hd + 0.55f), 0, 2.4f, new Color(0.8f, 0.78f, 0.7f) * ctx.R(0.8f, 1f), new Color(0.35f, 0.36f, 0.38f), ctx, "lt_kitchen", "Kitchen Cabinet");
            var fridge = Fridge(fur, new Vector3(-hw + 0.6f, 0.07f, -hd + 1.6f), 90);
            Container(ctx, fridge, "lt_kitchen", "Fridge", 1, 2, null, 0.25f);
            var tb = Table(fur, new Vector3(-1.2f, 0.07f, -1.2f), ctx.R(-10f, 10f), new Vector3(1.1f, 0.75f, 0.8f), Wood);
            LootPoint(ctx, tb.transform, new Vector3(0, 0.82f, 0), "lt_kitchen", 0.45f);
            Chair(fur, new Vector3(-1.2f, 0.07f, -0.5f), 180, Wood * 0.9f);
            // bedroom
            Bed(fur, new Vector3(hw - 1.0f, 0.07f, -1.7f), 0, ctx.Pick(WallColors) * 0.75f);
            var wardrobe = Cabinet(fur, new Vector3(hw - 0.5f, 0.07f, 2.2f), -90, new Vector3(1.3f, 2.0f, 0.55f), DarkWood);
            Container(ctx, wardrobe, "lt_house", "Wardrobe", 1, 2, null, 0.3f);
            var drawers = Cabinet(fur, new Vector3(px + 0.4f, 0.07f, -2.6f), 90, new Vector3(0.9f, 0.9f, 0.45f), Wood);
            Container(ctx, drawers, style % 2 == 0 ? "lt_house" : "lt_clinic", "Chest of Drawers", 1, 2, null, 0.3f);
            Debris(fur, new Vector3(-0.5f, 0.1f, 2.6f), ctx, 3);
        }

        // ------------------------------------------------------------------ warehouse unit (the trading estate)
        public static void Warehouse(Transform root, BuildCtx ctx, float w, float d, string unitName, Color cladding)
        {
            // rework 2: the building kit's steel-clad unit (Editor/Buildings/UrbanKit.Industrial.cs), same doors and interior
            if (KitMeshes.Ready) { WarehouseKit(root, ctx, w, d, unitName, cladding); return; }
            float h = 6.2f, hw = w * 0.5f, hd = d * 0.5f, t = 0.3f;
            Solid(root, "Foundation", new Vector3(0, -1.45f, 0), new Vector3(w, 3f, d), Concrete * 0.9f, 0.03f);
            Shell(root, w, d, h, cladding,
                new List<Opening> { new Opening(w * 0.36f, 4.4f, 4.3f, 0f, false), Opening.Door(w * 0.82f, 1.2f, 2.2f) },
                new List<Opening> { Opening.Door(w * 0.2f, 1.2f, 2.2f) }, new List<Opening>(), new List<Opening>(), Concrete, new Color(0.5f, 0.5f, 0.48f), t);
            GableRoof(root, w, d, h + 0.15f, 1.5f, new Color(0.42f, 0.45f, 0.48f), cladding * 0.95f, 0.3f);
            var f = Node(root, "Facade", new Vector3(0, 0, hd)).transform;
            // roller shutter stuck a third of the way down
            Deco(f, "RollerDoor", new Vector3(-hw + w * 0.36f, 3.6f, -0.05f), new Vector3(4.4f, 1.5f, 0.08f), new Color(0.6f, 0.62f, 0.64f), 0.01f);
            Deco(f, "SignBoard", new Vector3(hw - 3.2f, h - 0.9f, 0.16f), new Vector3(4.6f, 0.9f, 0.1f), new Color(0.15f, 0.25f, 0.4f), 0.03f);
            Text(ctx, f, unitName, new Vector3(hw - 3.2f, h - 0.9f, 0.23f), 180, 0.42f, White);
            Tag(f, new Vector3(hw - 3.2f, 1.6f, 0.05f), ctx, 3.2f);
            var fur = Furniture(root);
            // racking down the building
            int rows = Mathf.Clamp(Mathf.FloorToInt((w - 6f) / 3.4f), 1, 4);
            for (int i = 0; i < rows; i++)
            {
                float x = hw - 2.2f - i * 3.4f;
                Shelf(fur, new Vector3(x, 0.07f, -1.5f), 90, Mathf.Min(d - 9f, 9f), new Color(0.3f, 0.4f, 0.55f), ctx, "lt_hardware", 0.5f);
            }
            // loose crates and pallets by the door
            for (int i = 0; i < 6; i++)
            {
                var c = Props.Crate(ctx, fur, new Vector3(-hw + 1.4f + (i % 3) * 1.0f, 0.07f + (i / 3) * 0.82f, hd - 3.2f - (i % 2) * 0.2f), ctx.R(-10f, 10f), Boards * ctx.R(0.8f, 1.05f), 0.8f);
                if (i < 3) Container(ctx, c, i == 0 ? "lt_military" : "lt_hardware", "Crate", 1, 2, null, 0.3f);
            }
            // office cabin in the back corner
            var walls = root.Find("Walls");
            float ox = -hw + 4.6f, oz = -hd + 4.4f;
            Wall(walls, new Vector3(-hw + t, 0, oz), new Vector3(ox, 0, oz), 2.6f, 0.12f, White * 0.9f, new List<Opening> { Opening.Window(2.4f, 1.6f, 1.0f, 1.0f) }, Concrete);
            Wall(walls, new Vector3(ox, 0, oz), new Vector3(ox, 0, -hd + t), 2.6f, 0.12f, White * 0.9f, new List<Opening> { Opening.Door(1.4f, 1.0f, 2.05f) }, Concrete);
            Deco(root, "Ceiling", new Vector3((-hw + ox) * 0.5f, 2.7f, (oz - hd) * 0.5f), new Vector3(ox + hw, 0.1f, oz + hd), White * 0.85f, 0.01f, default, 0f);
            StaffRoom(fur, ctx, "lt_hardware", -hw + t, ox - 0.1f, -hd + t, oz - 0.08f, true);
            Debris(fur, new Vector3(1f, 0.1f, hd - 5f), ctx, 6);
        }

        // ------------------------------------------------------------------ petrol station: kiosk at the back, pumps under a canopy in front
        public const float PetrolWidth = 17f, PetrolDepth = 21f;

        /// <summary>Origin is the centre of the whole forecourt; the road is on the +Z side.</summary>
        public static void PetrolStation(Transform root, BuildCtx ctx)
        {
            // rework 2: the building kit's kiosk, canopy and pumps (Editor/Buildings/UrbanKit.Industrial.cs), same layout and loot
            if (KitMeshes.Ready) { PetrolStationKit(root, ctx); return; }
            Color brand = new Color(0.1f, 0.42f, 0.3f);
            // kiosk
            float kw = 10f, kd = 6.5f, kh = 3.3f;
            var kiosk = Node(root, "Kiosk", new Vector3(0, 0, -PetrolDepth * 0.5f + kd * 0.5f + 0.5f)).transform;
            Solid(kiosk, "Foundation", new Vector3(0, -1.45f, 0), new Vector3(kw, 3f, kd), Concrete * 0.9f, 0.03f);
            Shell(kiosk, kw, kd, kh, White,
                new List<Opening> { Opening.Door(kw * 0.5f, 1.8f, 2.4f), new Opening(kw * 0.18f, 2.4f, 1.7f, 0.7f, true), new Opening(kw * 0.82f, 2.4f, 1.7f, 0.7f, true) },
                new List<Opening> { Opening.Door(kw * 0.85f, 1.0f, 2.05f) }, new List<Opening>(), new List<Opening>(), brand, new Color(0.55f, 0.55f, 0.52f), 0.22f);
            FlatRoof(kiosk, kw, kd, kh + 0.1f, Slate, brand);
            var kf = Node(kiosk, "Facade", new Vector3(0, 0, kd * 0.5f)).transform;
            Deco(kf, "SignBoard", new Vector3(0, kh - 0.3f, 0.14f), new Vector3(kw - 0.4f, 0.7f, 0.12f), brand, 0.03f);
            Text(ctx, kf, "PETROL  SHOP", new Vector3(0, kh - 0.3f, 0.22f), 180, 0.4f, White);
            var fur = Furniture(root);
            float kz = kiosk.localPosition.z;
            Shelf(fur, new Vector3(-1.8f, 0.07f, kz + 0.2f), 0, 3.6f, new Color(0.8f, 0.8f, 0.78f), ctx, "lt_gas", 0.6f);
            Counter(fur, new Vector3(3.3f, 0.07f, kz + 1.2f), -90, 2.4f, brand * 0.9f, new Color(0.3f, 0.3f, 0.32f), ctx, "lt_gas", "Counter");
            var cooler = Cabinet(fur, new Vector3(-2.6f, 0.07f, kz - kd * 0.5f + 0.6f), 0, new Vector3(2.6f, 1.9f, 0.7f), new Color(0.7f, 0.82f, 0.9f));
            Container(ctx, cooler, "lt_gas", "Drinks Cooler", 1, 3, null, 0.15f);
            var parts = Cabinet(fur, new Vector3(1.4f, 0.07f, kz - kd * 0.5f + 0.5f), 0, new Vector3(1.6f, 1.9f, 0.5f), Metal);
            Container(ctx, parts, "lt_garage", "Motoring Shelf", 1, 2, null, 0.2f);
            // canopy and pump islands
            float cz = 3.2f;
            var canopy = Node(root, "Forecourt", new Vector3(0, 0, cz)).transform;
            foreach (var x in new[] { -6.2f, 6.2f })
            foreach (var z in new[] { -3.2f, 3.2f })
                Solid(canopy, "Pillar", new Vector3(x, 2.3f, z), new Vector3(0.4f, 4.6f, 0.4f), White, 0.05f);
            Deco(canopy, "CanopyRoof", new Vector3(0, 4.85f, 0), new Vector3(15.5f, 0.5f, 9.4f), White, 0.06f).layer = Layers.IgnoreRaycast;
            foreach (var z in new[] { -4.72f, 4.72f })
                Deco(canopy, "CanopyStripe", new Vector3(0, 4.85f, z), new Vector3(15.5f, 0.3f, 0.06f), brand, 0.02f).layer = Layers.IgnoreRaycast;
            int n = 0;
            foreach (var x in new[] { -3.3f, 3.3f })
            {
                Solid(canopy, "Island", new Vector3(x, 0.1f, 0), new Vector3(1.2f, 0.22f, 5.2f), Concrete, 0.04f);
                foreach (var z in new[] { -1.3f, 1.3f })
                {
                    var pump = Node(canopy, "PetrolPump", new Vector3(x, 0.2f, z)).transform;
                    Solid(pump, "PumpBody", new Vector3(0, 0.85f, 0), new Vector3(0.75f, 1.7f, 0.5f), brand, 0.06f);
                    Deco(pump, "Screen", new Vector3(0.38f, 1.3f, 0), new Vector3(0.02f, 0.3f, 0.34f), new Color(0.15f, 0.2f, 0.2f), 0.01f, default, 0f, 0.5f);
                    Deco(pump, "Screen", new Vector3(-0.38f, 1.3f, 0), new Vector3(0.02f, 0.3f, 0.34f), new Color(0.15f, 0.2f, 0.2f), 0.01f, default, 0f, 0.5f);
                    Deco(pump, "Hose", new Vector3(0, 0.9f, 0.29f), new Vector3(0.06f, 0.9f, 0.06f), new Color(0.08f, 0.08f, 0.08f), 0.02f);
                    // a little is still in the lines: the best place on the map to find petrol
                    if (n++ % 2 == 0) Container(ctx, pump.gameObject, "lt_gas", "Petrol Pump", 0, 1, null, 0.35f);
                }
            }
            // price pole by the road
            var pole = Node(root, "PriceSign", new Vector3(-PetrolWidth * 0.5f + 1.2f, 0, PetrolDepth * 0.5f - 1.2f)).transform;
            Solid(pole, "Pole", new Vector3(0, 3f, 0), new Vector3(0.3f, 6f, 0.3f), Metal, 0.04f);
            Deco(pole, "SignBoard", new Vector3(0, 6.2f, 0), new Vector3(2.4f, 1.5f, 0.28f), brand, 0.06f).layer = Layers.IgnoreRaycast;
            Text(ctx, pole, "PETROL", new Vector3(0, 6.2f, 0.16f), 180, 0.42f, White);
            Text(ctx, pole, "PETROL", new Vector3(0, 6.2f, -0.16f), 0, 0.42f, White);
        }

        // ------------------------------------------------------------------ park and allotments
        public static void Playground(Transform parent, BuildCtx ctx, Vector3 pos, float yaw)
        {
            var g = Node(parent, "Playground", pos, yaw).transform;
            Color red = new Color(0.72f, 0.16f, 0.13f), blue = new Color(0.18f, 0.32f, 0.6f), yellow = new Color(0.85f, 0.68f, 0.15f);
            // swings
            var sw = Node(g, "Swings", new Vector3(-4f, 0, 0)).transform;
            foreach (var x in new[] { -1.8f, 1.8f })
            {
                Solid(sw, "Leg", new Vector3(x, 1.2f, 0.5f), new Vector3(0.09f, 2.6f, 0.09f), blue, 0.03f, new Vector3(-18, 0, 0));
                Solid(sw, "Leg", new Vector3(x, 1.2f, -0.5f), new Vector3(0.09f, 2.6f, 0.09f), blue, 0.03f, new Vector3(18, 0, 0));
            }
            Deco(sw, "Bar", new Vector3(0, 2.4f, 0), new Vector3(3.8f, 0.1f, 0.1f), blue, 0.03f);
            foreach (var x in new[] { -0.8f, 0.8f })
            {
                float swing = ctx.R(-14f, 14f);
                var s = Node(sw, "Swing", new Vector3(x, 2.4f, 0)).transform;
                s.localRotation = Quaternion.Euler(swing, 0, 0);
                Deco(s, "Chain", new Vector3(-0.22f, -0.9f, 0), new Vector3(0.02f, 1.8f, 0.02f), Metal, 0.005f);
                Deco(s, "Chain", new Vector3(0.22f, -0.9f, 0), new Vector3(0.02f, 1.8f, 0.02f), Metal, 0.005f);
                Deco(s, "Seat", new Vector3(0, -1.82f, 0), new Vector3(0.5f, 0.04f, 0.2f), new Color(0.1f, 0.1f, 0.1f), 0.01f);
            }
            // slide
            var sl = Node(g, "Slide", new Vector3(1.5f, 0, 0.5f), 30).transform;
            Solid(sl, "Platform", new Vector3(0, 1.6f, -1.2f), new Vector3(1.0f, 0.1f, 1.0f), yellow, 0.03f);
            foreach (var x in new[] { -0.45f, 0.45f })
            foreach (var z in new[] { -1.65f, -0.75f })
                Solid(sl, "Leg", new Vector3(x, 0.8f, z), new Vector3(0.08f, 1.6f, 0.08f), red, 0.02f);
            Solid(sl, "Chute", new Vector3(0, 0.82f, 0.75f), new Vector3(0.7f, 0.06f, 3.5f), new Color(0.75f, 0.76f, 0.78f), 0.02f, new Vector3(27, 0, 0), 1f, 0.6f);
            for (int i = 0; i < 5; i++) Deco(sl, "Rung", new Vector3(0, 0.3f + i * 0.3f, -1.75f), new Vector3(0.7f, 0.05f, 0.05f), red, 0.015f);
            // roundabout
            var rb = Node(g, "Roundabout", new Vector3(5f, 0, -2f), ctx.R(0, 90f)).transform;
            ModelBuilder.Cyl(rb, "Deck", new Vector3(0, 0.3f, 0), 1.1f, 0.1f, red);
            ModelBuilder.Cyl(rb, "Hub", new Vector3(0, 0.6f, 0), 0.08f, 0.7f, Metal);
            for (int i = 0; i < 4; i++)
                Deco(rb, "Bar", new Vector3(Mathf.Cos(i * Mathf.PI * 0.5f) * 0.5f, 0.85f, Mathf.Sin(i * Mathf.PI * 0.5f) * 0.5f), new Vector3(1.0f, 0.05f, 0.05f), yellow, 0.02f, new Vector3(0, -i * 90f, 0));
            rb.gameObject.AddComponent<BoxCollider>().size = new Vector3(2.2f, 0.7f, 2.2f);
            rb.GetComponent<BoxCollider>().center = new Vector3(0, 0.35f, 0);
            Props.Bench(g, new Vector3(-1f, 0, -4f), 0);
            Props.Bench(g, new Vector3(3f, 0, 4f), 180);
        }

        /// <summary>A garden shed: one door, one window, one shelf worth searching.</summary>
        public static void Shed(Transform parent, BuildCtx ctx, Vector3 pos, float yaw)
        {
            var g = Node(parent, "Shed", pos, yaw).transform;
            Color wood = Boards * ctx.R(0.75f, 1.05f);
            float w = 2.4f, d = 1.9f, h = 2.0f;
            var walls = Node(g, "Walls", Vector3.zero).transform;
            Wall(walls, new Vector3(-w * 0.5f, 0, d * 0.5f), new Vector3(w * 0.5f, 0, d * 0.5f), h, 0.08f, wood, new List<Opening> { Opening.Door(0.7f, 0.85f, 1.85f) }, wood * 0.8f);
            Wall(walls, new Vector3(w * 0.5f, 0, -d * 0.5f), new Vector3(-w * 0.5f, 0, -d * 0.5f), h, 0.08f, wood, null, wood * 0.8f);
            Wall(walls, new Vector3(-w * 0.5f, 0, -d * 0.5f), new Vector3(-w * 0.5f, 0, d * 0.5f), h, 0.08f, wood, null, wood * 0.8f);
            Wall(walls, new Vector3(w * 0.5f, 0, d * 0.5f), new Vector3(w * 0.5f, 0, -d * 0.5f), h, 0.08f, wood, new List<Opening> { Opening.Window(d * 0.5f, 0.7f, 0.6f, 1.0f) }, wood * 0.8f);
            Deco(g, "RoofSlab", new Vector3(0, h + 0.12f, 0), new Vector3(w + 0.4f, 0.08f, d + 0.4f), new Color(0.2f, 0.2f, 0.21f), 0.02f, new Vector3(0, 0, 7)).layer = Layers.IgnoreRaycast;
            var shelf = Cabinet(g, new Vector3(0.5f, 0.02f, -d * 0.5f + 0.25f), 0, new Vector3(1.2f, 1.5f, 0.35f), wood * 0.85f);
            Container(ctx, shelf, ctx.Chance(0.5f) ? "lt_farm" : "lt_hardware", "Shed Shelf", 1, 2, null, 0.3f);
        }

        public static void RaisedBed(Transform parent, BuildCtx ctx, Vector3 pos, float yaw, float len)
        {
            var g = Node(parent, "RaisedBed", pos, yaw).transform;
            Solid(g, "Planks", new Vector3(0, 0.15f, 0), new Vector3(1.2f, 0.3f, len), Boards * ctx.R(0.7f, 1f), 0.02f);
            Deco(g, "Soil", new Vector3(0, 0.31f, 0), new Vector3(1.05f, 0.04f, len - 0.15f), new Color(0.2f, 0.15f, 0.1f), 0.01f, default, 0f);
            for (float z = -len * 0.5f + 0.3f; z < len * 0.5f - 0.2f; z += 0.45f)
                if (ctx.Chance(0.75f))
                    Deco(g, "Plant", new Vector3(ctx.R(-0.3f, 0.3f), 0.45f, z), new Vector3(0.25f, ctx.R(0.2f, 0.45f), 0.25f), new Color(0.25f, ctx.R(0.4f, 0.55f), 0.2f), 0.1f, new Vector3(0, ctx.R(0, 90f), 0), 0.6f);
            if (ctx.Chance(0.35f)) LootPoint(ctx, g, new Vector3(0, 0.36f, ctx.R(-len * 0.3f, len * 0.3f)), "lt_farm", 0.6f);
        }
    }
}
