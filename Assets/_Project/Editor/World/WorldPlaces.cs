using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace ZS.EditorTools.World
{
    /// <summary>
    /// The countryside's places and roadside beats: the farm and the quarry (NE), the docks, the evacuation point and
    /// Kilvey Hill's mast (SE), the moor mast, the plantation cabin and the survivors' camp (W and NW), lay-bys, a
    /// petrol station, a lost army convoy, abandoned traffic, roadblocks, three river crossings (a footbridge, the
    /// broken railway viaduct, the barrage), road signs. Each gets its region name, zombies and loot.
    /// </summary>
    public static class WorldPlaces
    {
        static BuildCtx ctx;
        static Transform root, cars, dress;
        static int carCount;

        // lay-bys and other level sites (centre, along-road direction, half length, half width)
        static readonly List<(string name, Vector2 c, float yaw, float hl, float hw)> sites = new List<(string, Vector2, float, float, float)>();
        static readonly Vector2 PetrolSite = new Vector2(1005f, 688f);
        static readonly Vector2 Camp = new Vector2(-1150f, 110f);
        static readonly Vector2 Convoy = new Vector2(-905f, -330f);
        static readonly Vector2 Evac = new Vector2(700f, -960f);
        static readonly Vector2 MoorMast = new Vector2(-860f, 1190f);
        static readonly Vector2 Cabin = new Vector2(-1190f, 1000f);

        static GameObject P(string name) => MorristonBuilder.Prefab(name);
        static GameObject Pick(string list)
        {
            var l = MorristonBuilder.PrefabList(list);
            return l != null && l.Count > 0 ? l[ctx.Ri(0, l.Count)] : null;
        }
        static Vector3 G(Vector2 p, float up = 0f) => new Vector3(p.x, WorldTerrain.Height(p.x, p.y) + up, p.y);
        static float YawOf(Vector2 d) => Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg;

        // ------------------------------------------------------------------ before the terrain exists
        /// <summary>Levels the ground for the lay-bys, the petrol forecourt, the camp and the evacuation point.</summary>
        public static void ShapeGround()
        {
            sites.Clear();
            AddLayBy("Lay-by Bryn Coch", "A48(T) Ffordd Morgannwg West", -760f, -1);
            AddLayBy("Lay-by Pen-y-Fan", "A48(T) Ffordd Morgannwg East", 1260f, 1);
            AddLayBy("Lay-by Heol y Bryniau", "B4489 Heol y Bryniau", -790f, -1);
            foreach (var s in sites)
                Level(s.c, s.hl + 6f, s.hw + 4f, s.yaw, WorldTerrain.GroundBeforeRoads(s.c.x, s.c.y));
            Level(PetrolSite, 22f, 18f, 0f, WorldTerrain.Height(PetrolSite.x, PetrolSite.y));
            Level(Camp, 18f, 18f, 0f, WorldTerrain.Height(Camp.x, Camp.y));
            Level(MoorMast, 10f, 10f, 0f, WorldTerrain.Height(MoorMast.x, MoorMast.y));
            Level(Cabin, 9f, 9f, 0f, WorldTerrain.Height(Cabin.x, Cabin.y));
            Level(WorldTerrain.Kilvey, 9f, 9f, 0f, WorldTerrain.Height(WorldTerrain.Kilvey.x, WorldTerrain.Kilvey.y));
        }

        /// <summary>A lay-by beside a road: the road's sample nearest the given x, on the given side.</summary>
        static void AddLayBy(string name, string road, float x, int side)
        {
            var r = WorldRoads.Roads.FirstOrDefault(q => q.name == road);
            if (r == null) return;
            int best = 0; float bd = float.MaxValue;
            for (int i = 0; i < r.pts.Count; i++) { float d = Mathf.Abs(r.pts[i].x - x); if (d < bd) { bd = d; best = i; } }
            var c = r.pts[best] + r.Normal(best) * side * (r.Half + 4.2f);
            sites.Add((name, c, YawOf(r.Dir(best)), 22f, 3.2f));
        }

        static void Level(Vector2 c, float hl, float hw, float yaw, float h)
        {
            var fwd = new Vector2(Mathf.Sin(yaw * Mathf.Deg2Rad), Mathf.Cos(yaw * Mathf.Deg2Rad)); var right = new Vector2(fwd.y, -fwd.x);
            float rad = Mathf.Sqrt(hl * hl + hw * hw) + 14f;
            WorldTerrain.Modify(new Rect(c.x - rad, c.y - rad, rad * 2f, rad * 2f), p =>
            {
                var q = p - c;
                float dx = Mathf.Max(0f, Mathf.Abs(Vector2.Dot(q, right)) - hw), dz = Mathf.Max(0f, Mathf.Abs(Vector2.Dot(q, fwd)) - hl);
                float d = Mathf.Sqrt(dx * dx + dz * dz);
                return (h - 0.03f, 1f - WorldTerrain.S01(d / 12f));
            });
        }

        public static void Paint()
        {
            foreach (var s in sites) PaintRect(s.c, s.hl, s.hw + 0.5f, s.yaw, WorldTerrain.L.Gravel);
            PaintRect(PetrolSite, 20f, 16f, 0f, WorldTerrain.L.Pavement);
            PaintRect(Evac, 34f, 26f, 0f, WorldTerrain.L.Mud, 0.6f);
            PaintRect(WorldTerrain.FarmYard, 38f, 30f, 0f, WorldTerrain.L.Mud, 0.75f);
            PaintRect(WorldTerrain.FarmYard + new Vector2(10f, 0f), 18f, 14f, 0f, WorldTerrain.L.Gravel, 0.8f);
            PaintRect(Camp, 16f, 16f, 0f, WorldTerrain.L.Mud, 0.7f);
            PaintRect(MoorMast, 9f, 9f, 0f, WorldTerrain.L.Gravel);
            PaintRect(WorldTerrain.Kilvey, 9f, 9f, 0f, WorldTerrain.L.Gravel);
            PaintRect(Cabin, 10f, 10f, 0f, WorldTerrain.L.Mud, 0.8f);
        }

        static void PaintRect(Vector2 c, float hl, float hw, float yaw, WorldTerrain.L layer, float strength = 1f)
        {
            var fwd = new Vector2(Mathf.Sin(yaw * Mathf.Deg2Rad), Mathf.Cos(yaw * Mathf.Deg2Rad)); var right = new Vector2(fwd.y, -fwd.x);
            float rad = Mathf.Sqrt(hl * hl + hw * hw) + 3f;
            WorldTerrain.Paint(new Rect(c.x - rad, c.y - rad, rad * 2f, rad * 2f), layer, p =>
            {
                var q = p - c;
                float dx = Mathf.Abs(Vector2.Dot(q, right)) - hw, dz = Mathf.Abs(Vector2.Dot(q, fwd)) - hl;
                float edge = Mathf.Max(dx, dz) + (Mathf.PerlinNoise(p.x * 0.3f, p.y * 0.3f) - 0.5f) * 2.5f;
                return edge < 0f ? strength : 0f;
            });
        }

        // ------------------------------------------------------------------ after the terrain and roads exist
        public static void Build(BuildCtx context)
        {
            ctx = context;
            carCount = 0;
            root = WorldBuilder.Places;
            cars = WorldBuilder.Node(ctx.props, "WorldCars");
            dress = WorldBuilder.Node(ctx.props, "WorldDressing");
            Physics.SyncTransforms();
            Farm(); Quarry(); Docks(); Masts(); Woods(); Roadside(); Crossings(); Traffic(); Roadblocks(); Signs();
            WorldRegions();
            Debug.Log($"[World] places built: {carCount} abandoned vehicles, {ctx.lootPoints.Count} loot points in the map so far");
        }

        static Transform Group(string name) => WorldBuilder.Node(root, name);

        /// <summary>Box-built kit pieces are merged per place so a farm is a handful of draws.</summary>
        static void Finish(Transform g) { foreach (var c in g.Cast<Transform>().ToList()) Merge(c); }

        /// <summary>Merges a subtree, stepping round prefab instances (their parts belong to the prefab).</summary>
        static void Merge(Transform t)
        {
            if (!t || PrefabUtility.IsPartOfPrefabInstance(t)) return;
            bool hasPrefab = t.GetComponentsInChildren<Transform>(true).Any(x => x != t && PrefabUtility.IsPartOfPrefabInstance(x));
            if (!hasPrefab) { if (t.GetComponentInChildren<MeshFilter>(true)) WorldBuilder.Combine(t); return; }
            foreach (var c in t.Cast<Transform>().ToList()) Merge(c);
        }

        static Transform Building(Transform g, Transform b, float w, float d)
        {
            b.SetParent(g, true);
            WorldBuilder.Reserve(new Vector2(b.position.x, b.position.z), w, d, b.eulerAngles.y);
            return b;
        }

        static GameObject Place(GameObject prefab, Transform parent, Vector2 p, float yaw, float up = 0f)
        {
            if (!prefab) return null;
            return PrefabBaker.Place(prefab, parent, new Vector3(p.x, SurfaceY(p) + up, p.y), yaw);
        }

        /// <summary>Height of what you'd stand on here: a road deck or the terrain.</summary>
        public static float SurfaceY(Vector2 p)
        {
            float best = float.MinValue;
            var hits = Physics.RaycastAll(new Vector3(p.x, 400f, p.y), Vector3.down, 600f, 1 << Layers.Default, QueryTriggerInteraction.Ignore);
            foreach (var h in hits)
            {
                bool ground = h.collider is TerrainCollider || (ctx.roads && h.collider.transform.IsChildOf(ctx.roads));
                if (ground && h.point.y > best) best = h.point.y;
            }
            return best > float.MinValue ? best : WorldTerrain.Height(p.x, p.y);
        }

        /// <summary>A vehicle with all four wheels on the ground (road or terrain), its fuel and repair state rolled
        /// the same way Morriston's parked cars are.</summary>
        static GameObject Vehicle(GameObject prefab, Vector2 p, float yaw, Transform parent = null)
        {
            if (!prefab) return null;
            float halfLen = 2.1f, halfWid = 0.85f;
            var box = prefab.GetComponent<BoxCollider>();
            if (box) { halfLen = box.size.z * 0.5f * 0.75f; halfWid = box.size.x * 0.5f * 0.85f; }
            Vector2 f = new Vector2(Mathf.Sin(yaw * Mathf.Deg2Rad), Mathf.Cos(yaw * Mathf.Deg2Rad)), r = new Vector2(f.y, -f.x);
            float fl = SurfaceY(p + f * halfLen - r * halfWid), fr = SurfaceY(p + f * halfLen + r * halfWid), rl = SurfaceY(p - f * halfLen - r * halfWid), rr = SurfaceY(p - f * halfLen + r * halfWid);
            float y = (fl + fr + rl + rr) * 0.25f + 0.06f;
            float pitch = -Mathf.Atan2((fl + fr) * 0.5f - (rl + rr) * 0.5f, halfLen * 2f) * Mathf.Rad2Deg;
            float roll = Mathf.Atan2((fr + rr) * 0.5f - (fl + rl) * 0.5f, halfWid * 2f) * Mathf.Rad2Deg;
            var inst = PrefabBaker.Place(prefab, parent ? parent : cars, new Vector3(p.x, y, p.y), yaw);
            inst.transform.rotation = Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(pitch, 0f, roll);
            var v = inst.GetComponent<ZS.Vehicle>();
            if (v)
            {
                bool broken = v.partsNeeded > 0;
                v.partsNeeded = broken ? ctx.Ri(1, 4) : 0;
                v.condition = broken ? ctx.R(0.35f, 0.65f) : ctx.R(0.7f, 1f);
                v.fuel = broken ? (ctx.Chance(0.5f) ? 0f : ctx.R(0.05f, 0.3f)) : ctx.R(0.12f, 0.5f);
                PrefabUtility.RecordPrefabInstancePropertyModifications(v);
            }
            carCount++;
            return inst;
        }

        static GameObject AnyCar(float burnt = 0.2f)
        {
            float r = ctx.R(0f, 1f);
            string list = r < burnt ? "burnt" : r < 0.62f ? "carWreck" : r < 0.88f ? "carWorn" : "carGood";
            return Pick(list) ?? Pick("carWreck");
        }

        static void Loot(Vector2 p, string table, float up = 0.1f, float chance = 0.75f) =>
            BuildKit.LootPoint(ctx, ctx.loot, new Vector3(p.x, SurfaceY(p) + up, p.y), table, chance);

        static ZombieSpawner Spawner(Vector2 c, float radius, int max, ZombieVariant special = ZombieVariant.Walker, float weight = 0f)
        {
            var go = new GameObject("ZombieSpawner");
            go.transform.SetParent(ctx.spawners, false);
            go.transform.position = G(c);
            var s = go.AddComponent<ZombieSpawner>();
            s.radius = radius; s.maxAlive = max;
            s.walkerWeight = 1f; s.runnerWeight = 0.05f; s.bruteWeight = 0.06f;
            s.soldierWeight = special == ZombieVariant.Soldier ? weight : 0f;
            s.policeWeight = special == ZombieVariant.Police ? weight : 0f;
            s.firefighterWeight = special == ZombieVariant.Firefighter ? weight : 0f;
            return s;
        }

        public static RegionZone Region(string name, Vector2 c, float radius, int priority, string flavor)
        {
            var go = new GameObject("Region_" + name);
            go.transform.SetParent(ctx.regions, false);
            go.transform.position = G(c);
            var r = go.AddComponent<RegionZone>();
            r.regionName = name; r.radius = radius; r.priority = priority; r.flavor = flavor;
            return r;
        }

        static void Body(Vector2 p) { var b = Pick("body"); if (b) Place(b, dress, p, ctx.R(0f, 360f), 0.02f); }

        // ------------------------------------------------------------------ the farm (NE)
        static void Farm()
        {
            var g = Group("Fferm Pant-y-Fedwen");
            var y0 = WorldTerrain.FarmYard;
            var house = Pick("bungalow");
            if (house) { var h = Place(house, g, y0 + new Vector2(-22f, 22f), 180f); WorldBuilder.Reserve(new Vector2(h.transform.position.x, h.transform.position.z), 12f, 10f, 180f); }
            Building(g, Buildings.Barn(ctx, G(y0 + new Vector2(26f, 4f)), 270f), 22f, 16f);
            Building(g, Buildings.Silo(ctx, G(y0 + new Vector2(42f, 26f))), 7f, 7f);
            Building(g, Buildings.Silo(ctx, G(y0 + new Vector2(49f, 18f))), 7f, 7f);
            var shed = Pick("shed"); if (shed) Place(shed, g, y0 + new Vector2(-30f, -6f), 90f);
            var props = WorldBuilder.Node(g, "Yard");
            Props.Tractor(ctx, props, G(y0 + new Vector2(2f, -8f)), 35f);
            for (int i = 0; i < 7; i++) Props.HayBale(ctx, props, G(y0 + new Vector2(10f + (i % 3) * 1.4f, -24f + (i / 3) * 1.4f), 0.6f), ctx.R(0f, 30f));
            for (int i = 0; i < 4; i++) Props.Barrel(ctx, props, G(y0 + new Vector2(18f + i * 0.8f, 18f)));
            Props.Scarecrow(props, G(new Vector2(1010f, 800f)), 200f);
            var fence = new Color(0.45f, 0.38f, 0.28f);
            Vector2[] yard = { y0 + new Vector2(-40f, -32f), y0 + new Vector2(-40f, 36f), y0 + new Vector2(58f, 36f), y0 + new Vector2(58f, -32f) };
            for (int i = 0; i < 3; i++) Props.Fence(props, G(yard[i]), G(yard[i + 1]), fence, false);
            Props.Fence(props, G(yard[3]), G(y0 + new Vector2(0f, -32f)), fence, false);
            Vehicle(AnyCar(0.1f), y0 + new Vector2(-8f, 6f), 120f);
            Vehicle(Pick("carWorn") ?? AnyCar(), y0 + new Vector2(-12f, -16f), 15f);
            Body(y0 + new Vector2(4f, 12f)); Body(y0 + new Vector2(30f, -14f));
            Loot(y0 + new Vector2(-18f, -2f), "lt_farm"); Loot(y0 + new Vector2(34f, 22f), "lt_farm"); Loot(y0 + new Vector2(6f, -10f), "lt_garage");
            Region("Fferm Pant-y-Fedwen", y0, 70f, 3, "The milking stopped weeks ago. Something still moves in the barn.");
            var s = Spawner(y0, 45f, 6); s.crawlerWeight = 0.2f; s.houndWeight = 0.12f;
            Finish(g);
        }

        // ------------------------------------------------------------------ the quarry (NE)
        static void Quarry()
        {
            var g = Group("Chwarel Graig-lwyd");
            var q = WorldTerrain.Quarry + new Vector2(-15f, -25f);
            Building(g, Buildings.ShippingContainer(ctx, G(q + new Vector2(-40f, -22f)), 30f, new Color(0.62f, 0.5f, 0.18f), true), 7f, 3f);
            Building(g, Buildings.ShippingContainer(ctx, G(q + new Vector2(-46f, -14f)), 30f, new Color(0.3f, 0.38f, 0.42f), false), 7f, 3f);
            // the conveyor: a long inclined gantry from the pit floor up over the rim, the quarry's skyline
            var c = WorldBuilder.Node(g, "Conveyor");
            Vector3 a = G(q + new Vector2(20f, 10f), 2f), b = G(q + new Vector2(82f, 58f), 0f) + Vector3.up * 26f;
            var mid = (a + b) * 0.5f; var dir = b - a;
            float yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg, pitch = -Mathf.Asin(dir.y / dir.magnitude) * Mathf.Rad2Deg;
            BuildKit.Solid(c, "RustyBelt", mid, new Vector3(1.6f, 1.2f, dir.magnitude), new Color(0.42f, 0.33f, 0.24f), 0.05f, new Vector3(pitch, yaw, 0f), 0f);
            for (int i = 1; i < 6; i++)
            {
                var p = Vector3.Lerp(a, b, i / 6f); float gy = WorldTerrain.Height(p.x, p.z);
                if (p.y - gy < 1f) continue;
                BuildKit.Solid(c, "RustyTrestle", new Vector3(p.x, (p.y + gy) * 0.5f, p.z), new Vector3(0.5f, p.y - gy, 0.5f), new Color(0.4f, 0.32f, 0.25f), 0.04f, new Vector3(0f, yaw, 0f), 0f);
            }
            BuildKit.Solid(c, "RustyHopper", b + Vector3.up * 2f, new Vector3(5f, 4f, 5f), new Color(0.45f, 0.36f, 0.26f), 0.08f, new Vector3(0f, yaw, 0f), 0f);
            var rocks = WorldBuilder.Node(g, "Rocks");
            for (int i = 0; i < 18; i++)
            {
                var p = q + new Vector2(ctx.R(-70f, 70f), ctx.R(-50f, 50f));
                if (WorldTerrain.QuarryPit(p.x, p.y) > -6f) continue;
                Props.Rock(ctx, rocks, G(p), ctx.R(1f, 2.6f));
            }
            for (int i = 0; i < 5; i++) { var rb = Pick("rubble"); if (rb) Place(rb, g, q + new Vector2(ctx.R(-40f, 40f), ctx.R(-30f, 30f)), ctx.R(0f, 360f)); }
            Vehicle(Pick("MilitaryTruck") == null ? AnyCar() : AnyCar(0.4f), q + new Vector2(-20f, -30f), 40f);
            Body(q + new Vector2(-30f, -8f));
            Loot(q + new Vector2(-40f, -22f), "lt_hardware"); Loot(q + new Vector2(10f, 0f), "lt_hardware"); Loot(q + new Vector2(-50f, 20f), "lt_garage");
            Region("Chwarel Graig-lwyd", q, 95f, 2, "Blasting stopped mid-shift. The pit echoes every shot back at you.");
            var s = Spawner(q, 60f, 8); s.bruteWeight = 0.18f;
            Finish(g);
        }

        // ------------------------------------------------------------------ the docks and the evacuation point (SE)
        static void Docks()
        {
            var g = Group("Dociau Glan-y-Môr");
            float qz = WorldTerrain.QuayZ;
            // claim the big pieces' ground first, so the clutter below keeps out of them
            WorldBuilder.Reserve(new Vector2(760f, -955f), 20f, 26f, 180f); WorldBuilder.Reserve(new Vector2(1330f, -945f), 18f, 22f, 180f);
            WorldBuilder.Reserve(new Vector2(1375f, -1055f), 70f, 80f, 0f); WorldBuilder.Reserve(Evac, 56f, 56f, 0f);
            // the quay wall: concrete face down into the water, a cap along the edge, bollards
            var wall = WorldBuilder.Node(g, "QuayWall");
            for (float x = WorldTerrain.QuayX0; x < WorldTerrain.QuayX1; x += 20f)
            {
                float len = Mathf.Min(20f, WorldTerrain.QuayX1 - x);
                BuildKit.Solid(wall, "Foundation_Quay", new Vector3(x + len * 0.5f, -1.8f, qz - 1.6f), new Vector3(len, 10.2f, 1.6f), new Color(0.5f, 0.49f, 0.46f), 0.05f, default, 0f);
                BuildKit.Solid(wall, "Kerb_QuayCap", new Vector3(x + len * 0.5f, 3.35f, qz - 1.3f), new Vector3(len, 0.35f, 1.1f), new Color(0.6f, 0.59f, 0.55f), 0.04f, default, 0f);
                ModelBuilder.Cyl(wall, "Bollard", new Vector3(x + 4f, 3.85f, qz - 0.4f), 0.22f, 0.7f, new Color(0.15f, 0.15f, 0.16f));
            }
            foreach (float x in new[] { WorldTerrain.QuayX0, WorldTerrain.QuayX1 })
                BuildKit.Solid(wall, "Foundation_QuayEnd", new Vector3(x, -1.8f, qz - 6f), new Vector3(1.6f, 10.2f, 10f), new Color(0.5f, 0.49f, 0.46f), 0.05f, default, 0f);
            // two gantry cranes on the quay, booms out over the water: the docks' skyline
            foreach (float x in new[] { 905f, 1135f }) Crane(g, new Vector2(x, qz + 9f));
            // container stacks
            var cont = WorldBuilder.Node(g, "Containers");
            Color[] cc = { new Color(0.55f, 0.22f, 0.18f), new Color(0.2f, 0.34f, 0.5f), new Color(0.3f, 0.42f, 0.3f), new Color(0.62f, 0.5f, 0.2f), new Color(0.45f, 0.45f, 0.47f) };
            for (int row = 0; row < 4; row++)
            for (int k = 0; k < 9; k++)
            {
                if (ctx.Chance(0.15f)) continue;
                var p = new Vector2(860f + k * 7.2f + (row % 2) * 1.5f, -1105f + row * 14f);
                int levels = ctx.Ri(1, 4);
                for (int l = 0; l < levels; l++)
                    Buildings.ShippingContainer(ctx, G(p) + Vector3.up * (l * 2.62f), 90f + ctx.R(-2f, 2f), cc[ctx.Ri(0, cc.Length)], l == 0 && ctx.Chance(0.3f)).SetParent(cont, true);
                WorldBuilder.Reserve(p, 3f, 7f, 90f);
            }
            // a second, smaller yard by the quay's west end, so the apron is never empty for long
            for (int row = 0; row < 3; row++)
            for (int k = 0; k < 6; k++)
            {
                if (ctx.Chance(0.2f)) continue;
                var p = new Vector2(655f + k * 7.2f, -1150f + row * 13f);
                int levels = ctx.Ri(1, 3);
                for (int l = 0; l < levels; l++)
                    Buildings.ShippingContainer(ctx, G(p) + Vector3.up * (l * 2.62f), 90f + ctx.R(-3f, 3f), cc[ctx.Ri(0, cc.Length)], l == 0 && ctx.Chance(0.3f)).SetParent(cont, true);
                WorldBuilder.Reserve(p, 3f, 7f, 90f);
            }
            // quay lamps (sodium, the bible's one place for orange light besides the dual carriageway), and the clutter
            // of a working dock: pallets, drums, skips, the cars of people who never sailed
            var lamp = P("StreetLamp");
            for (float x = WorldTerrain.QuayX0 + 25f; x < WorldTerrain.QuayX1 - 10f; x += 48f) if (lamp) Place(lamp, g, new Vector2(x, qz + 7f), 180f);
            var pallet = P("PalletStack");
            for (int i = 0; i < 40; i++)
            {
                var p = new Vector2(ctx.R(640f, 1420f), ctx.R(-1168f, -915f));
                if (WorldBuilder.MaskAround(p, 3f) != WorldBuilder.Free) continue;
                float r = ctx.R(0f, 1f);
                var what = r < 0.35f && pallet ? pallet : r < 0.65f ? Pick("barrel") : r < 0.8f ? Pick("skip") : Pick("trash");
                if (what) Place(what, g, p, ctx.R(0f, 360f));
                WorldBuilder.Reserve(p, 3f, 3f, 0f, 0.5f);
            }
            for (int i = 0; i < 10; i++)
            {
                var p = new Vector2(ctx.R(650f, 1400f), ctx.R(-1150f, -925f));
                if (WorldBuilder.MaskAround(p, 4f) != WorldBuilder.Free) continue;
                Vehicle(AnyCar(0.3f), p, ctx.R(0f, 360f));
                WorldBuilder.Reserve(p, 3f, 5f, 0f, 0.5f);
            }
            // warehouses, oil tanks
            var wa = P("Warehouse_A"); var wb = P("Warehouse_B");
            if (wa) { Place(wa, g, new Vector2(760f, -955f), 180f); WorldBuilder.Reserve(new Vector2(760f, -955f), 18f, 24f, 180f); }
            if (wb) { Place(wb, g, new Vector2(1330f, -945f), 180f); WorldBuilder.Reserve(new Vector2(1330f, -945f), 16f, 20f, 180f); }
            var tanks = WorldBuilder.Node(g, "Tanks");
            foreach (var p in new[] { new Vector2(1395f, -1030f), new Vector2(1395f, -1080f), new Vector2(1345f, -1060f) })
            {
                var t = WorldBuilder.Node(tanks, "OilTank");
                ModelBuilder.Cyl(t, "TankBody", G(p, 6f), 11f, 12f, new Color(0.62f, 0.62f, 0.6f), default, 0f, 0.3f);
                ModelBuilder.Cyl(t, "RustyBand", G(p, 11.7f), 11.1f, 0.6f, new Color(0.45f, 0.36f, 0.28f));
                var col = t.gameObject.AddComponent<CapsuleCollider>(); col.radius = 11f; col.height = 30f; col.center = G(p, 6f);
                WorldBuilder.Reserve(p, 24f, 24f, 0f);
            }
            // a cargo ship that never sailed, against the quay
            Ship(g, new Vector2(1020f, qz - 12f));
            // the evacuation point: the army set it up for the boats that never came
            var ev = WorldBuilder.Node(g, "EvacuationPoint");
            Building(ev, Buildings.Tent(ctx, G(Evac + new Vector2(-10f, 6f)), 0f), 6f, 7f);
            Building(ev, Buildings.Tent(ctx, G(Evac + new Vector2(2f, 8f)), 0f), 6f, 7f);
            Building(ev, Buildings.Tent(ctx, G(Evac + new Vector2(14f, 6f)), 0f, 5.5f, 7f, 3f, BuildKit.DarkOlive), 6f, 8f);
            Building(ev, Buildings.Watchtower(ctx, G(Evac + new Vector2(-24f, -14f)), 45f), 4f, 4f);
            var truck = P("MilitaryTruck");
            Vehicle(truck, Evac + new Vector2(-14f, -12f), 80f); Vehicle(truck, Evac + new Vector2(20f, -14f), 100f);
            var sb = P("Sandbags");
            for (int i = 0; i < 9; i++) { float an = i * 40f * Mathf.Deg2Rad; if (sb) Place(sb, ev, Evac + new Vector2(Mathf.Cos(an), Mathf.Sin(an)) * 26f, i * 40f + 90f); }
            var heras = P("HerasFence");
            for (int i = 0; i < 8; i++) if (heras) Place(heras, ev, Evac + new Vector2(-14f + i * 3.4f, -24f), 0f);
            for (int i = 0; i < 4; i++) { var ac = P("AmmoCrate"); if (ac) Place(ac, ev, Evac + new Vector2(ctx.R(-8f, 8f), ctx.R(-6f, 4f)), ctx.R(0f, 90f)); }
            for (int i = 0; i < 8; i++) Body(Evac + new Vector2(ctx.R(-20f, 20f), ctx.R(-18f, 14f)));
            Props.Sign(ctx, ev, G(Evac + new Vector2(0f, -27f)), 180f, "EVACUATION", new Color(0.2f, 0.32f, 0.2f));
            Loot(Evac, "lt_military"); Loot(Evac + new Vector2(14f, 6f), "lt_military"); Loot(Evac + new Vector2(-10f, 6f), "lt_clinic");
            Loot(new Vector2(760f, -955f), "lt_hardware"); Loot(new Vector2(1330f, -945f), "lt_store"); Loot(new Vector2(1000f, -1080f), "lt_hardware");
            Region("Dociau Glan-y-Môr", new Vector2(1030f, -1050f), 230f, 1, "Cranes, containers and a ship that never left. The tide still comes in.");
            Region("Cei'r Fyddin", Evac, 45f, 3, "The army's evacuation point. The boats never came.");
            Spawner(new Vector2(950f, -1060f), 70f, 8);
            Spawner(new Vector2(1300f, -1000f), 60f, 6);
            Spawner(Evac, 40f, 8, ZombieVariant.Soldier, 0.6f);
            Finish(g);
        }

        static void Crane(Transform g, Vector2 p)
        {
            var c = WorldBuilder.Node(g, "Crane");
            var col = new Color(0.32f, 0.42f, 0.5f);
            float y = WorldTerrain.Height(p.x, p.y);
            foreach (var o in new[] { new Vector2(-6f, -7f), new Vector2(6f, -7f), new Vector2(-6f, 7f), new Vector2(6f, 7f) })
                BuildKit.Solid(c, "RustyLeg", new Vector3(p.x + o.x, y + 15f, p.y + o.y), new Vector3(1.1f, 30f, 1.1f), col, 0.05f, default, 0f);
            BuildKit.Deco(c, "RustyBeam", new Vector3(p.x, y + 30.5f, p.y), new Vector3(14f, 1.6f, 16f), col, 0.05f, default, 0f);
            BuildKit.Deco(c, "RustyBoom", new Vector3(p.x, y + 32f, p.y - 22f), new Vector3(3f, 2f, 64f), col * 1.05f, 0.05f, default, 0f);
            BuildKit.Deco(c, "RustyHouse", new Vector3(p.x, y + 34f, p.y + 4f), new Vector3(6f, 4f, 8f), new Color(0.6f, 0.58f, 0.5f), 0.05f, default, 0f);
            BuildKit.Deco(c, "RustyAFrame", new Vector3(p.x, y + 40f, p.y + 2f), new Vector3(1f, 14f, 1f), col, 0.03f, default, 0f);
            BuildKit.Deco(c, "RustyHook", new Vector3(p.x, y + 18f, p.y - 40f), new Vector3(0.12f, 26f, 0.12f), new Color(0.15f, 0.15f, 0.15f), 0.01f, default, 0f);
            // the aircraft warning lamp on top: a red accent in the haze
            BuildKit.Deco(c, "LampGlow", new Vector3(p.x, y + 47.3f, p.y + 2f), new Vector3(0.5f, 0.5f, 0.5f), new Color(1f, 0.15f, 0.1f), 0.2f, default, 0f).GetComponent<MeshRenderer>().sharedMaterial = MaterialLibrary.Toon(new Color(1f, 0.15f, 0.1f), 0f, 0f, 2.5f);
        }

        static void Ship(Transform g, Vector2 p)
        {
            var s = WorldBuilder.Node(g, "CargoShip");
            var hull = new Color(0.32f, 0.12f, 0.1f); var dark = new Color(0.16f, 0.16f, 0.17f); var white = new Color(0.82f, 0.8f, 0.75f);
            BuildKit.Solid(s, "RustyHull", new Vector3(p.x, 0.5f, p.y), new Vector3(96f, 11f, 16f), hull, 0.4f, default, 0f);
            BuildKit.Solid(s, "RustyBow", new Vector3(p.x - 52f, 1f, p.y), new Vector3(12f, 10f, 11f), hull, 0.4f, new Vector3(0f, 45f, 0f), 0f);
            BuildKit.Deco(s, "RustyDeckEdge", new Vector3(p.x, 6.1f, p.y), new Vector3(96f, 0.3f, 16.2f), dark, 0.05f, default, 0f);
            BuildKit.Solid(s, "Bridge", new Vector3(p.x + 38f, 11f, p.y), new Vector3(12f, 10f, 14f), white, 0.1f, default, 0f);
            BuildKit.Deco(s, "BridgeWindow", new Vector3(p.x + 31.9f, 14f, p.y), new Vector3(0.1f, 1.2f, 12f), new Color(0.12f, 0.15f, 0.17f), 0.02f, default, 0f);
            BuildKit.Deco(s, "Funnel", new Vector3(p.x + 42f, 19f, p.y), new Vector3(4f, 7f, 4f), new Color(0.6f, 0.15f, 0.1f), 0.2f, default, 0f);
            for (int i = 0; i < 4; i++)
                BuildKit.Solid(s, "RustyHatch", new Vector3(p.x - 30f + i * 16f, 7f, p.y), new Vector3(12f, 1.6f, 12f), new Color(0.3f, 0.32f, 0.3f), 0.05f, default, 0f);
        }

        // ------------------------------------------------------------------ masts (Kilvey Hill, the moor)
        static void Masts()
        {
            var g = Group("Masts");
            Mast(g, WorldTerrain.Kilvey, 64f);
            Mast(g, MoorMast, 52f);
            Region("Mynydd Cilfái", WorldTerrain.Kilvey, 160f, 1, "The TV mast still blinks. From up here you can see every fire in the valley.");
            Region("Mast Mynydd y Garth", MoorMast, 60f, 2, "Sheep fences, a relay hut and the wind. Nothing else for a mile.");
            Loot(WorldTerrain.Kilvey + new Vector2(6f, -4f), "lt_hardware"); Loot(MoorMast + new Vector2(5f, 5f), "lt_camp");
            Spawner(MoorMast, 40f, 3); Spawner(WorldTerrain.Kilvey, 50f, 4);
            Finish(g);
        }

        static void Mast(Transform g, Vector2 p, float height)
        {
            var m = WorldBuilder.Node(g, "Mast");
            float y = WorldTerrain.Height(p.x, p.y);
            var steel = new Color(0.62f, 0.62f, 0.6f);
            int segs = Mathf.RoundToInt(height / 6f);
            for (int i = 0; i < segs; i++)
            {
                float t0 = i / (float)segs, t1 = (i + 1) / (float)segs;
                float w0 = Mathf.Lerp(3.2f, 0.9f, t0), w1 = Mathf.Lerp(3.2f, 0.9f, t1);
                float y0 = y + t0 * height, y1 = y + t1 * height;
                foreach (var o in new[] { new Vector2(-1f, -1f), new Vector2(1f, -1f), new Vector2(-1f, 1f), new Vector2(1f, 1f) })
                {
                    var a = new Vector3(p.x + o.x * w0, y0, p.y + o.y * w0); var b = new Vector3(p.x + o.x * w1, y1, p.y + o.y * w1);
                    var d = b - a;
                    BuildKit.Deco(m, "RailLeg", (a + b) * 0.5f, new Vector3(0.25f, d.magnitude, 0.25f), steel, 0.02f, Quaternion.FromToRotation(Vector3.up, d).eulerAngles, 0f);
                }
                BuildKit.Deco(m, "RailBrace", new Vector3(p.x, y1, p.y), new Vector3(w1 * 2f, 0.15f, 0.15f), steel, 0.01f, default, 0f);
                BuildKit.Deco(m, "RailBrace", new Vector3(p.x, y1, p.y), new Vector3(0.15f, 0.15f, w1 * 2f), steel, 0.01f, default, 0f);
            }
            BuildKit.Deco(m, "LampGlow", new Vector3(p.x, y + height + 0.4f, p.y), Vector3.one * 0.6f, Color.red, 0.2f, default, 0f).GetComponent<MeshRenderer>().sharedMaterial = MaterialLibrary.Toon(new Color(1f, 0.12f, 0.08f), 0f, 0f, 3f);
            BuildKit.Deco(m, "LampGlow", new Vector3(p.x + 1.6f, y + height * 0.55f, p.y), Vector3.one * 0.45f, Color.red, 0.2f, default, 0f).GetComponent<MeshRenderer>().sharedMaterial = MaterialLibrary.Toon(new Color(1f, 0.12f, 0.08f), 0f, 0f, 3f);
            var col = m.gameObject.AddComponent<BoxCollider>(); col.center = new Vector3(p.x, y + height * 0.5f, p.y); col.size = new Vector3(4f, height, 4f);
            // the relay hut and its fence
            Building(m, Buildings.ShippingContainer(ctx, G(p + new Vector2(6f, -5f)), 0f, new Color(0.42f, 0.45f, 0.4f), true), 3f, 7f);
            var fence = new Color(0.5f, 0.52f, 0.54f);
            Vector2[] c = { p + new Vector2(-9f, -9f), p + new Vector2(-9f, 9f), p + new Vector2(9f, 9f), p + new Vector2(9f, -9f) };
            for (int i = 0; i < 4; i++) if (i != 3) Props.Fence(m, G(c[i]), G(c[(i + 1) % 4]), fence, false);
            WorldBuilder.Reserve(p, 18f, 18f, 0f);
        }

        // ------------------------------------------------------------------ the woods and the moor (W, NW)
        static void Woods()
        {
            var g = Group("Coed y Bryniau");
            // the survivors' camp in a clearing: tents, a burnt-out fire, the cars they came in
            Building(g, Buildings.Tent(ctx, G(Camp + new Vector2(-6f, 4f)), 20f, 3.5f, 4.5f, 2.3f, new Color(0.25f, 0.35f, 0.42f), "lt_camp"), 4f, 5f);
            Building(g, Buildings.Tent(ctx, G(Camp + new Vector2(6f, 6f)), -15f, 3.5f, 4.5f, 2.3f, new Color(0.55f, 0.35f, 0.2f), "lt_camp"), 4f, 5f);
            Building(g, Buildings.Tent(ctx, G(Camp + new Vector2(0f, -8f)), 180f, 4f, 5f, 2.5f, new Color(0.3f, 0.4f, 0.25f), "lt_camp"), 5f, 6f);
            Props.Campfire(g, G(Camp));
            Vehicle(AnyCar(0.3f), Camp + new Vector2(-14f, -10f), 60f);
            Vehicle(AnyCar(0.3f), Camp + new Vector2(14f, -12f), -40f);
            for (int i = 0; i < 4; i++) Body(Camp + new Vector2(ctx.R(-10f, 10f), ctx.R(-10f, 10f)));
            Loot(Camp + new Vector2(2f, 2f), "lt_camp"); Loot(Camp + new Vector2(-4f, -4f), "lt_kitchen");
            Region("Gwersyll Coed y Bryniau", Camp, 40f, 3, "They thought the woods would be safer. The tents are still zipped.");
            Region("Coed y Bryniau", new Vector2(-1050f, 0f), 420f, 0, "Oak and pine on the hills west of town. Easy to get lost, easier to be followed.");
            var s = Spawner(Camp, 35f, 6); s.runnerWeight = 0.12f;
            Spawner(new Vector2(-1300f, -200f), 60f, 4);
            Spawner(new Vector2(-850f, 250f), 60f, 4);
            // the forestry cabin at the plantation's edge, log stacks by the track
            Building(g, Buildings.Cabin(ctx, G(Cabin), 160f), 9f, 8f);
            var logs = WorldBuilder.Node(g, "LogPile");
            for (int i = 0; i < 12; i++)
                ModelBuilder.Cyl(logs, "Log", G(Cabin + new Vector2(14f, 6f), 0.3f + (i / 4) * 0.55f) + new Vector3(0f, 0f, (i % 4) * 0.56f - 0.8f), 0.28f, 7f, new Color(0.5f, 0.36f, 0.22f), new Vector3(0f, 0f, 90f));
            var lc = logs.gameObject.AddComponent<BoxCollider>(); lc.center = G(Cabin + new Vector2(14f, 6f), 0.9f); lc.size = new Vector3(7f, 1.8f, 2.4f);
            Loot(Cabin + new Vector2(2f, 0f), "lt_camp");
            Region("Planhigfa Cefn Oer", new Vector2(-1250f, 1240f), 260f, 1, "Rows of spruce, dark at noon. The forestry men never came back for their logs.");
            Region("Mynydd y Garth", new Vector2(-900f, 1000f), 520f, 0, "Open moor, gorse and old stone. Wind that hides footsteps.");
            Spawner(Cabin, 35f, 4); Spawner(new Vector2(-1250f, 1250f), 70f, 5);
            // a sheepfold of dry-stone walls on the moor
            Sheepfold(g, new Vector2(-1250f, 760f));
            Finish(g);
        }

        static void Sheepfold(Transform g, Vector2 c)
        {
            var w = WorldBuilder.Node(g, "Sheepfold");
            var stone = new Color(0.52f, 0.48f, 0.42f);
            const int n = 18;
            for (int i = 0; i < n; i++)
            {
                if (i == 3) continue;                                    // the way in
                float a0 = i / (float)n * Mathf.PI * 2f, a1 = (i + 1) / (float)n * Mathf.PI * 2f;
                var p0 = c + new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * 11f; var p1 = c + new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * 11f;
                var m = (p0 + p1) * 0.5f; var d = p1 - p0;
                BuildKit.Solid(w, "GardenWall", G(m, 0.45f), new Vector3(0.7f, 1.1f, d.magnitude + 0.3f), stone * ctx.R(0.92f, 1.05f), 0.12f, new Vector3(0f, YawOf(d), 0f), 0f);
            }
            WorldBuilder.Reserve(c, 24f, 24f, 0f);
            Region("Corlan y Garth", c, 18f, 3, "A sheepfold. Whatever was penned in here got out.");
            Loot(c, "lt_farm", 0.1f, 0.5f);
        }

        // ------------------------------------------------------------------ roadside beats
        static void Roadside()
        {
            var g = Group("Roadside");
            foreach (var s in sites)
            {
                var fwd = new Vector2(Mathf.Sin(s.yaw * Mathf.Deg2Rad), Mathf.Cos(s.yaw * Mathf.Deg2Rad));
                Vehicle(AnyCar(0.15f), s.c - fwd * 8f, s.yaw + ctx.R(-6f, 6f));
                if (ctx.Chance(0.6f)) Vehicle(AnyCar(0.3f), s.c + fwd * 9f, s.yaw + ctx.R(-8f, 8f));
                var bin = Pick("litter"); if (bin) Place(bin, g, s.c + fwd * 1f + new Vector2(fwd.y, -fwd.x) * 2.5f, s.yaw);
                var bench = P("Bench"); if (bench) Place(bench, g, s.c - fwd * 1f + new Vector2(fwd.y, -fwd.x) * 3f, s.yaw + 90f);
                var trash = Pick("trash"); if (trash) Place(trash, g, s.c + fwd * 3f, ctx.R(0f, 360f));
                Body(s.c + fwd * ctx.R(-4f, 4f));
                Loot(s.c, "lt_car"); Loot(s.c + fwd * 5f, "lt_kitchen", 0.1f, 0.5f);
                Region(s.name, s.c, 26f, 2, "A lay-by. Somebody stopped here to wait it out.");
                Spawner(s.c, 30f, 3);
            }
            // the petrol station on the dual carriageway
            var petrol = P("PetrolStation");
            if (petrol)
            {
                Place(petrol, g, PetrolSite, 180f);
                WorldBuilder.Reserve(PetrolSite, UrbanKit.PetrolWidth, UrbanKit.PetrolDepth, 180f);
                Vehicle(AnyCar(0.25f), PetrolSite + new Vector2(-4f, -6f), 90f);
                Vehicle(AnyCar(0.4f), PetrolSite + new Vector2(9f, -9f), 70f);
            }
            Loot(PetrolSite + new Vector2(0f, -3f), "lt_gas");
            Region("Garej Ffordd Morgannwg", PetrolSite, 35f, 3, "Last fuel before the army line. The pumps are dry; the shop isn't.");
            Spawner(PetrolSite, 35f, 5);
            // the lost convoy on the hill road: the army tried to get out west
            var truck = P("MilitaryTruck");
            Vehicle(truck, Convoy, 215f); Vehicle(truck, Convoy + new Vector2(10f, 14f), 200f + ctx.R(-20f, 20f));
            var police = P("PoliceCar_Wrecked") ?? AnyCar(); Vehicle(police, Convoy + new Vector2(-7f, -11f), 120f);
            Vehicle(Pick("burnt") ?? AnyCar(), Convoy + new Vector2(6f, -16f), 30f);
            var crate = P("AmmoCrate");
            for (int i = 0; i < 4; i++) if (crate) Place(crate, g, Convoy + new Vector2(ctx.R(-8f, 8f), ctx.R(-8f, 8f)), ctx.R(0f, 360f));
            var sbag = P("Sandbags"); if (sbag) Place(sbag, g, Convoy + new Vector2(-9f, 6f), 30f);
            for (int i = 0; i < 6; i++) Body(Convoy + new Vector2(ctx.R(-12f, 12f), ctx.R(-14f, 14f)));
            var smoke = P("SmokeColumn"); if (smoke) Place(smoke, g, Convoy + new Vector2(6f, -16f), 0f, 0.5f);
            Loot(Convoy, "lt_military"); Loot(Convoy + new Vector2(10f, 14f), "lt_military");
            Region("Y Confoi Coll", Convoy, 40f, 3, "The army's last convoy west. It got this far.");
            Spawner(Convoy, 35f, 7, ZombieVariant.Soldier, 0.7f);
            Finish(g);
        }

        // ------------------------------------------------------------------ river crossings with a job each
        static void Crossings()
        {
            var g = Group("Crossings");
            var steel = new Color(0.36f, 0.42f, 0.44f); var stone = new Color(0.56f, 0.5f, 0.44f); var concrete = new Color(0.58f, 0.57f, 0.54f);
            // 1. a footbridge between Morriston's riverside and the river road: on foot only, a short cut to the bog
            {
                var f = WorldBuilder.Node(g, "Footbridge");
                Vector2 a = new Vector2(522f, -300f), b = new Vector2(592f, -300f);
                float ya = WorldTerrain.Height(a.x, a.y), yb = WorldTerrain.Height(b.x, b.y);
                int n = 14;
                for (int i = 0; i < n; i++)
                {
                    float t0 = i / (float)n, t1 = (i + 1) / (float)n;
                    float arc0 = Mathf.Sin(t0 * Mathf.PI) * 2.6f, arc1 = Mathf.Sin(t1 * Mathf.PI) * 2.6f;
                    var p0 = Vector2.Lerp(a, b, t0); var p1 = Vector2.Lerp(a, b, t1);
                    float y0 = Mathf.Lerp(ya, yb, t0) + arc0 + 0.1f, y1 = Mathf.Lerp(ya, yb, t1) + arc1 + 0.1f;
                    var c = new Vector3((p0.x + p1.x) * 0.5f, (y0 + y1) * 0.5f, (p0.y + p1.y) * 0.5f);
                    float len = Vector2.Distance(p0, p1) + 0.05f, pitch = -Mathf.Atan2(y1 - y0, len) * Mathf.Rad2Deg;
                    BuildKit.Solid(f, "Planks_Deck", c, new Vector3(2.4f, 0.2f, len), new Color(0.4f, 0.32f, 0.24f), 0.02f, new Vector3(pitch, 90f, 0f), 0f);
                    foreach (float s in new[] { -1.2f, 1.2f })
                        BuildKit.Solid(f, "Rail", c + new Vector3(0f, 0.6f, s), new Vector3(0.08f, 1.1f, len), steel, 0.01f, new Vector3(pitch, 90f, 0f), 0f);
                }
                BuildKit.Deco(f, "RailArch", new Vector3((a.x + b.x) * 0.5f, Mathf.Max(ya, yb) + 5.5f, a.y), new Vector3(46f, 0.5f, 0.5f), steel, 0.05f, default, 0f);
                Region("Pont Droed y Tawe", (a + b) * 0.5f, 30f, 2, "The footbridge. Too narrow for a car, too narrow for a crowd.");
            }
            // (the railway viaduct is the riverside section's, on its east hillside)
            // 2. the barrage at the river mouth: a quiet way across, the gates long shut
            {
                var b = WorldBuilder.Node(g, "Barrage");
                float z = -1398f, x0 = 438f, x1 = 506f, y = 3.4f;
                BuildKit.Solid(b, "Foundation_Walkway", new Vector3((x0 + x1) * 0.5f, y - 0.4f, z), new Vector3(x1 - x0, 0.8f, 5f), concrete, 0.05f, default, 0f);
                BuildKit.Solid(b, "Foundation_Weir", new Vector3((x0 + x1) * 0.5f, -1.2f, z + 4f), new Vector3(x1 - x0, 4.8f, 3f), concrete * 0.9f, 0.05f, default, 0f);
                foreach (float s in new[] { -2.4f, 2.4f })
                    BuildKit.Solid(b, "Rail", new Vector3((x0 + x1) * 0.5f, y + 0.55f, z + s), new Vector3(x1 - x0, 1.1f, 0.08f), steel, 0.01f, default, 0f);
                for (int i = 0; i < 3; i++)
                {
                    float x = Mathf.Lerp(x0 + 12f, x1 - 12f, i / 2f);
                    BuildKit.Solid(b, "Tower", new Vector3(x, y + 4f, z + 4.5f), new Vector3(5f, 9f, 4f), concrete, 0.1f, default, 0f);
                    BuildKit.Deco(b, "RustyGate", new Vector3(x, 0.8f, z + 6.6f), new Vector3(8f, 4f, 0.3f), new Color(0.35f, 0.3f, 0.26f), 0.03f, default, 0f);
                }
                Region("Morglawdd Tawe", new Vector2((x0 + x1) * 0.5f, z), 45f, 2, "The barrage. The sea on one side, the river on the other, nobody in between.");
                Spawner(new Vector2(470f, -1360f), 30f, 3);
            }
            Finish(g);
        }

        // ------------------------------------------------------------------ traffic and roadblocks
        /// <summary>Abandoned queues: everyone tried to leave at once and the army closed the roads.</summary>
        static void Traffic()
        {
            Jam("A48(T) Ffordd Morgannwg West", 0.02f, 0.3f, 28, true);
            Jam("A48(T) Ffordd Morgannwg East", 0.7f, 0.98f, 22, true);
            Jam("A4067 Pentrepoeth Road", 0.25f, 0.9f, 5, false);
            Jam("A4067 Cwm Tawe Road", 0.2f, 0.8f, 6, false);
            Jam("A48 Llansamlet Road", 0.15f, 0.55f, 8, false);
            Jam("A4067 Martin Street", 0.25f, 0.85f, 6, false);
            Jam("B4489 Heol y Bryniau", 0.1f, 0.9f, 7, false);
            Jam("A4067 Ffordd y Môr", 0.2f, 0.8f, 5, false);
            Jam("Heol Glan-yr-Afon", 0.1f, 0.95f, 6, false);
        }

        static void Jam(string road, float t0, float t1, int count, bool fleeing)
        {
            var r = WorldRoads.Roads.FirstOrDefault(q => q.name == road);
            if (r == null || r.pts.Count < 10) return;
            int i0 = Mathf.RoundToInt(t0 * (r.pts.Count - 1)), i1 = Mathf.RoundToInt(t1 * (r.pts.Count - 1));
            int placed = 0;
            for (int i = i0; i < i1 && placed < count; i += ctx.Ri(3, fleeing ? 5 : 14))
            {
                if (r.bridge[i] && !fleeing && ctx.Chance(0.5f)) continue;
                var nrm = r.Normal(i); var dir = r.Dir(i);
                float lane;
                if (r.dual) lane = (ctx.Chance(0.75f) ? 1f : -1f) * (ctx.Chance(0.5f) ? 3.3f : 6.9f);   // mostly the westbound side: everybody fled the same way
                else lane = (ctx.Chance(0.5f) ? 1f : -1f) * r.Half * 0.45f;
                float yaw = YawOf(lane > 0 ? -dir : dir) + ctx.R(-7f, 7f);
                if (ctx.Chance(0.15f)) yaw += ctx.R(-50f, 50f);         // swerved, crashed
                var p = r.pts[i] + nrm * lane + dir * ctx.R(-1f, 1f);
                if (WorldTerrain.InPad(p.x, p.y, -2f)) continue;
                GameObject prefab = ctx.Chance(0.04f) ? P("FireEngine") : ctx.Chance(0.05f) ? P("PoliceCar_Wrecked") : AnyCar(0.18f);
                Vehicle(prefab ?? AnyCar(), p, yaw);
                if (ctx.Chance(0.12f)) Body(p + nrm * ctx.R(-2.5f, 2.5f) + dir * ctx.R(-3f, 3f));
                placed++;
            }
        }

        static void Roadblocks()
        {
            var g = Group("Roadblocks");
            var jersey = P("JerseyBarrier"); var heras = P("HerasFence"); var wire = P("RazorWire"); var sign = P("SignRoadClosed"); var truck = P("MilitaryTruck"); var sand = P("Sandbags");
            // the quarantine line where the dual carriageway leaves the world, both ends
            foreach (var (road, atStart) in new[] { ("A48(T) Ffordd Morgannwg West", true), ("A48(T) Ffordd Morgannwg East", false) })
            {
                var r = WorldRoads.Roads.FirstOrDefault(q => q.name == road);
                if (r == null) continue;
                int i = atStart ? 14 : r.pts.Count - 15;
                var dir = r.Dir(i) * (atStart ? -1f : 1f); var nrm = new Vector2(dir.y, -dir.x);
                var c = r.pts[i];
                for (float s = -r.Half - 2f; s <= r.Half + 2f; s += 2.1f)
                    if (jersey) Place(jersey, g, c + nrm * s, YawOf(nrm) + ctx.R(-3f, 3f));
                for (float s = -r.Half - 6f; s <= r.Half + 6f; s += 3.4f)
                    if (heras) Place(heras, g, c + dir * 3f + nrm * s, YawOf(nrm));
                for (float s = -r.Half; s <= r.Half; s += 3f)
                    if (wire) Place(wire, g, c + dir * 1.6f + nrm * s, YawOf(nrm));
                if (truck) { Vehicle(truck, c - dir * 9f + nrm * (r.Half - 3f), YawOf(nrm) + 10f, g); Vehicle(truck, c - dir * 12f - nrm * (r.Half - 4f), YawOf(-dir), g); }
                if (sand) { Place(sand, g, c - dir * 5f + nrm * 4f, YawOf(nrm)); Place(sand, g, c - dir * 5f - nrm * 4f, YawOf(nrm)); }
                if (sign) Place(sign, g, c - dir * 18f + nrm * 2f, YawOf(-dir));
                Props.Sign(ctx, g, G(c - dir * 20f - nrm * 6f), YawOf(-dir), "NO ENTRY", new Color(0.75f, 0.12f, 0.1f));
                for (int k = 0; k < 6; k++) Body(c - dir * ctx.R(4f, 20f) + nrm * ctx.R(-r.Half, r.Half));
                Loot(c - dir * 8f, "lt_military");
                Region(atStart ? "Llinell Cwarantîn Gorllewin" : "Llinell Cwarantîn Dwyrain", c, 45f, 3, "The quarantine line. Nobody gets out. Nobody got out.");
                Spawner(c - dir * 20f, 40f, 8, ZombieVariant.Soldier, 0.7f);
            }
            // the army checkpoint on the roundabout's north arm
            {
                var c = WorldRoads.Roundabout + new Vector2(0f, WorldRoads.RoundaboutR + 10f);
                if (jersey) { Place(jersey, g, c + new Vector2(-3.4f, 0f), 90f); Place(jersey, g, c + new Vector2(3.4f, 0f), 90f); }
                if (sand) { Place(sand, g, c + new Vector2(-9f, 4f), 90f); Place(sand, g, c + new Vector2(9f, 4f), 90f); }
                Building(g, Buildings.Watchtower(ctx, G(WorldRoads.Roundabout + new Vector2(32f, 24f)), 220f), 4f, 4f);
                if (truck) Vehicle(truck, WorldRoads.Roundabout + new Vector2(-30f, 22f), 160f, g);
                Building(g, Buildings.Tent(ctx, G(WorldRoads.Roundabout + new Vector2(-36f, 38f)), 90f), 6f, 7f);
                Loot(WorldRoads.Roundabout + new Vector2(-36f, 38f), "lt_military");
                Region("Cylchfan Cwm Tawe", WorldRoads.Roundabout, 60f, 2, "The army held the junction for two days. The sandbags are still warm.");
                Spawner(WorldRoads.Roundabout + new Vector2(0f, 30f), 45f, 7, ZombieVariant.Soldier, 0.5f);
            }
            // police at the town bridge
            {
                var police = P("PoliceBarrier");
                var c = new Vector2(588f, 2f);
                if (police) { Place(police, g, c + new Vector2(0f, 3f), 0f); Place(police, g, c + new Vector2(0f, -3.5f), 10f); }
                Vehicle(P("PoliceCar_Wrecked") ?? AnyCar(), c + new Vector2(8f, -6f), 70f, g);
                Region("Pont Llansamlet", new Vector2(556f, 2f), 40f, 2, "The town bridge. The police tried to close it.");
                Spawner(c + new Vector2(10f, 0f), 30f, 5, ZombieVariant.Police, 0.5f);
            }
            Finish(g);
        }

        /// <summary>Bilingual fingerposts at the junctions (Welsh first, the newer rule).</summary>
        static void Signs()
        {
            var g = Group("Signs");
            var green = new Color(0.12f, 0.32f, 0.2f);
            Props.Sign(ctx, g, G(WorldRoads.Roundabout + new Vector2(14f, -30f)), 180f, "TREFORYS", green);
            Props.Sign(ctx, g, G(WorldRoads.Roundabout + new Vector2(-14f, 32f)), 0f, "CWM TAWE", green);
            Props.Sign(ctx, g, G(new Vector2(530f, 14f)), 90f, "CORS CRYMLYN", green);
            Props.Sign(ctx, g, G(new Vector2(70f, -585f)), 200f, "ABERTAWE", green);
            Props.Sign(ctx, g, G(new Vector2(-640f, -60f)), 260f, "Y FFAIR", green);
            Props.Sign(ctx, g, G(new Vector2(600f, -560f)), 180f, "DOCIAU", green);
            Finish(g);
        }

        static void WorldRegions()
        {
            Region("Afon Tawe", new Vector2(556f, 0f), 60f, 1, "The Tawe, brown and fast. Bodies drift down to the bay.");
            Region("Ffordd Morgannwg", new Vector2(-700f, 590f), 160f, 0, "The dual carriageway. Three lanes of cars that never moved again.");
            Region("Ffordd Morgannwg", new Vector2(900f, 640f), 160f, 0, "The dual carriageway. Three lanes of cars that never moved again.");
            Region("Caeau Pant-y-Fedwen", new Vector2(1100f, 1050f), 420f, 0, "Hedged fields above the river. Good sightlines, nowhere to hide.");
            Region("Glannau Tawe", new Vector2(560f, -700f), 140f, 0, "The east bank, under Kilvey Hill.");
            // sparse walkers along the roads between the places
            foreach (var r in WorldRoads.Roads)
            {
                float acc = 0f;
                for (int i = 1; i < r.pts.Count; i++)
                {
                    acc += Vector2.Distance(r.pts[i], r.pts[i - 1]);
                    if (acc < 260f) continue;
                    acc = 0f;
                    var p = r.pts[i] + r.Normal(i) * (r.Half + 8f);
                    if (WorldTerrain.InPad(p.x, p.y, 20f) || WorldTerrain.InMorriston(p.x, p.y)) continue;
                    Spawner(p, 40f, 3);
                }
            }
        }

        // ------------------------------------------------------------------ photos
        public static IEnumerable<(string name, Vector3 cam, Vector3 target)> PhotoSpots()
        {
            Vector3 Gy(Vector2 p, float up) => new Vector3(p.x, WorldBuilder.GroundY(p.x, p.y) + up, p.y);
            yield return ("W40_farm", Gy(WorldTerrain.FarmYard + new Vector2(-12f, -46f), 2.0f), Gy(WorldTerrain.FarmYard + new Vector2(14f, 6f), 3f));
            yield return ("W41_fields_hedges", Gy(new Vector2(780f, 760f), 1.8f), Gy(new Vector2(1000f, 900f), 2f));
            yield return ("W42_quarry", Gy(WorldTerrain.Quarry + new Vector2(-170f, -150f), 4f), Gy(WorldTerrain.Quarry + new Vector2(-15f, -25f), 0f));
            yield return ("W43_docks_cranes", Gy(new Vector2(700f, -1060f), 1.8f), Gy(new Vector2(1000f, -1150f), 18f));
            yield return ("W44_evacuation_point", Gy(Evac + new Vector2(-30f, -36f), 1.8f), Gy(Evac, 1.5f));
            yield return ("W45_kilvey_mast", Gy(WorldTerrain.Kilvey + new Vector2(-60f, -90f), 2f), Gy(WorldTerrain.Kilvey, 30f));
            yield return ("W46_moor_mast", Gy(MoorMast + new Vector2(-70f, -60f), 1.8f), Gy(MoorMast, 22f));
            yield return ("W47_plantation", Gy(Cabin + new Vector2(-10f, -24f), 1.8f), Gy(Cabin + new Vector2(10f, 20f), 3f));
            yield return ("W48_woods_camp", Gy(Camp + new Vector2(-22f, -20f), 1.8f), Gy(Camp, 1f));
            yield return ("W49_convoy", Gy(Convoy + new Vector2(-24f, -22f), 1.8f), Gy(Convoy, 1.2f));
            yield return ("W50_petrol_station", Gy(PetrolSite + new Vector2(-30f, -40f), 1.8f), Gy(PetrolSite, 3f));
            yield return ("W52_barrage", Gy(new Vector2(530f, -1360f), 3f), Gy(new Vector2(470f, -1398f), 2f));
            yield return ("W53_footbridge", Gy(new Vector2(560f, -255f), 2.5f), Gy(new Vector2(556f, -300f), 3f));
            yield return ("W54_quarantine_line_west", Gy(new Vector2(-1420f, 680f), 2f), Gy(new Vector2(-1520f, 700f), 1.5f));
            yield return ("W55_sheepfold_moor", Gy(new Vector2(-1225f, 735f), 1.8f), Gy(new Vector2(-1250f, 760f), 0.5f));
        }
    }
}
