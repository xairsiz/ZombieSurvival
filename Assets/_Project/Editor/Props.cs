using UnityEngine;
using static ZS.EditorTools.BuildKit;

namespace ZS.EditorTools
{
    /// <summary>
    /// Street furniture, vehicles, vegetation and other small props. Rework 2 (MAP008): every street-furniture
    /// builder places the street kit's real model first (World.StreetKit, made by Tools/Blender/street_kit.py); the
    /// box-built version below it only stands in when the kit model is missing, and that is logged as an error.
    /// </summary>
    public static class Props
    {
        /// <summary>The kit model named kit at pos (or null when the kit lacks it).</summary>
        static GameObject Kit(Transform parent, string kit, Vector3 pos, float yaw, string name)
        {
            if (!World.StreetKit.Has(kit)) { Debug.LogError($"[Props] street kit model {kit} missing: {name} is box-built"); return null; }
            return World.StreetKit.Place(parent, kit, pos, yaw, name);
        }

        static Transform Root(Transform parent, string name, Vector3 localPos, float yaw)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            return go.transform;
        }

        public static readonly Color[] CarColors =
        {
            new Color(0.75f, 0.25f, 0.22f), new Color(0.25f, 0.42f, 0.7f), new Color(0.9f, 0.88f, 0.82f), new Color(0.3f, 0.32f, 0.35f),
            new Color(0.85f, 0.7f, 0.3f), new Color(0.35f, 0.55f, 0.4f), new Color(0.55f, 0.6f, 0.65f), new Color(0.5f, 0.3f, 0.45f)
        };

        // ---------------------------------------------------------------- vehicles
        public static Transform Car(BuildCtx ctx, Transform parent, Vector3 pos, float yaw, Color body, bool wrecked, bool trunkLoot, bool police = false, bool burnt = false)
        {
            var root = Root(parent, burnt ? "BurntCar" : police ? "PoliceCar" : "Car", pos, yaw);
            var model = Root(root, "Model", Vector3.zero, 0);
            if (wrecked || burnt) model.localRotation = Quaternion.Euler(ctx.R(-3f, 3f), 0, ctx.R(-4f, 4f));
            Color dark = new Color(0.12f, 0.12f, 0.13f);
            if (burnt)
            {
                // charred shell: no glass, no wheels, rust and soot
                Color soot = new Color(0.16f, 0.14f, 0.13f), rust = new Color(0.42f, 0.24f, 0.14f);
                Deco(model, "Body", new Vector3(0, 0.45f, 0), new Vector3(1.85f, 0.62f, 4.3f), soot, 0.15f);
                Deco(model, "Cabin", new Vector3(0, 1.0f, -0.25f), new Vector3(1.62f, 0.55f, 2.3f), rust, 0.18f);
                Deco(model, "Hole", new Vector3(0, 1.0f, 0.88f), new Vector3(1.4f, 0.45f, 0.06f), new Color(0.04f, 0.04f, 0.04f), 0.02f, new Vector3(-28, 0, 0));
                for (int i = 0; i < 5; i++)
                    Deco(model, "Rust", new Vector3(ctx.Chance(0.5f) ? 0.93f : -0.93f, ctx.R(0.3f, 0.65f), ctx.R(-1.9f, 1.9f)), new Vector3(0.03f, ctx.R(0.15f, 0.4f), ctx.R(0.3f, 0.9f)), rust, 0.05f, default, 0f);
                foreach (var x in new[] { -0.86f, 0.86f })
                foreach (var z in new[] { -1.38f, 1.38f })
                    ModelBuilder.Cyl(model, "Rim", new Vector3(x, 0.2f, z), 0.25f, 0.18f, rust * 0.8f, new Vector3(0, 0, 90));
                var bcb = root.gameObject.AddComponent<BoxCollider>();
                bcb.center = new Vector3(0, 0.7f, 0);
                bcb.size = new Vector3(1.9f, 1.4f, 4.4f);
                return root;
            }
            Deco(model, "Body", new Vector3(0, 0.62f, 0), new Vector3(1.85f, 0.62f, 4.3f), body, 0.18f, default, 1f, 0.45f);
            Deco(model, "Cabin", new Vector3(0, 1.18f, -0.25f), new Vector3(1.62f, 0.62f, 2.3f), body * 0.95f, 0.2f, default, 1f, 0.45f);
            Deco(model, "Windshield", new Vector3(0, 1.18f, 0.9f), new Vector3(1.5f, 0.5f, 0.06f), Glass, 0.03f, new Vector3(-28, 0, 0), 0.5f, 0.7f);
            Deco(model, "RearGlass", new Vector3(0, 1.18f, -1.4f), new Vector3(1.5f, 0.5f, 0.06f), Glass, 0.03f, new Vector3(28, 0, 0), 0.5f, 0.7f);
            Deco(model, "SideGlassL", new Vector3(-0.82f, 1.2f, -0.25f), new Vector3(0.04f, 0.42f, 1.9f), Glass, 0.02f, default, 0.5f, 0.7f);
            Deco(model, "SideGlassR", new Vector3(0.82f, 1.2f, -0.25f), new Vector3(0.04f, 0.42f, 1.9f), Glass, 0.02f, default, 0.5f, 0.7f);
            Deco(model, "BumperF", new Vector3(0, 0.42f, 2.18f), new Vector3(1.9f, 0.22f, 0.15f), dark, 0.06f);
            Deco(model, "BumperR", new Vector3(0, 0.42f, -2.18f), new Vector3(1.9f, 0.22f, 0.15f), dark, 0.06f);
            ModelBuilder.Glow(model, "HeadL", new Vector3(-0.62f, 0.68f, 2.16f), new Vector3(0.32f, 0.14f, 0.04f), new Color(1f, 0.95f, 0.8f), MeshFactory.RoundedBox(Vector3.one, 0.2f, 1));
            ModelBuilder.Glow(model, "HeadR", new Vector3(0.62f, 0.68f, 2.16f), new Vector3(0.32f, 0.14f, 0.04f), new Color(1f, 0.95f, 0.8f), MeshFactory.RoundedBox(Vector3.one, 0.2f, 1));
            Deco(model, "TailL", new Vector3(-0.68f, 0.7f, -2.16f), new Vector3(0.3f, 0.14f, 0.04f), new Color(0.8f, 0.15f, 0.12f), 0.02f);
            Deco(model, "TailR", new Vector3(0.68f, 0.7f, -2.16f), new Vector3(0.3f, 0.14f, 0.04f), new Color(0.8f, 0.15f, 0.12f), 0.02f);
            int missing = wrecked && ctx.Chance(0.4f) ? ctx.Ri(0, 4) : -1;
            int wi = 0;
            foreach (var x in new[] { -0.86f, 0.86f })
            foreach (var z in new[] { -1.38f, 1.38f })
            {
                if (wi++ == missing) continue;
                ModelBuilder.Cyl(model, "Wheel", new Vector3(x, 0.36f, z), 0.36f, 0.26f, dark, new Vector3(0, 0, 90));
                ModelBuilder.Cyl(model, "Hub", new Vector3(x * 1.08f, 0.36f, z), 0.17f, 0.04f, new Color(0.7f, 0.7f, 0.72f), new Vector3(0, 0, 90), 1f, 0.6f);
            }
            if (police)
            {
                Deco(model, "DoorPanelL", new Vector3(-0.93f, 0.68f, -0.1f), new Vector3(0.02f, 0.5f, 1.8f), Color.white, 0.02f);
                Deco(model, "DoorPanelR", new Vector3(0.93f, 0.68f, -0.1f), new Vector3(0.02f, 0.5f, 1.8f), Color.white, 0.02f);
                Deco(model, "LightBar", new Vector3(0, 1.55f, -0.2f), new Vector3(1.2f, 0.12f, 0.3f), dark, 0.04f);
                ModelBuilder.Glow(model, "Red", new Vector3(-0.35f, 1.63f, -0.2f), new Vector3(0.45f, 0.1f, 0.25f), new Color(1f, 0.2f, 0.2f), MeshFactory.RoundedBox(Vector3.one, 0.2f, 1));
                ModelBuilder.Glow(model, "Blue", new Vector3(0.35f, 1.63f, -0.2f), new Vector3(0.45f, 0.1f, 0.25f), new Color(0.25f, 0.45f, 1f), MeshFactory.RoundedBox(Vector3.one, 0.2f, 1));
            }
            if (wrecked)
            {
                for (int i = 0; i < 3; i++)
                    Deco(model, "Rust", new Vector3(ctx.R(-0.93f, 0.93f) > 0 ? 0.93f : -0.93f, ctx.R(0.45f, 0.8f), ctx.R(-1.8f, 1.8f)), new Vector3(0.03f, ctx.R(0.15f, 0.35f), ctx.R(0.3f, 0.7f)), new Color(0.5f, 0.3f, 0.18f), 0.05f, default, 0f);
            }
            var bc = root.gameObject.AddComponent<BoxCollider>();
            bc.center = new Vector3(0, 0.8f, 0);
            bc.size = new Vector3(1.9f, 1.55f, 4.4f);
            if (trunkLoot) Container(ctx, root.gameObject, "lt_car", police ? "Police Car Trunk" : "Car Trunk", 1, 2, new Vector3(0, 0.6f, -2.9f), 0.25f);
            return root;
        }

        public static Transform MilitaryTruck(BuildCtx ctx, Transform parent, Vector3 pos, float yaw)
        {
            var root = Root(parent, "MilitaryTruck", pos, yaw);
            Color dark = new Color(0.12f, 0.12f, 0.13f);
            Deco(root, "Chassis", new Vector3(0, 0.9f, 0), new Vector3(2.3f, 0.4f, 6.8f), DarkOlive, 0.08f);
            Deco(root, "Cab", new Vector3(0, 1.8f, 2.5f), new Vector3(2.3f, 1.5f, 1.8f), Olive, 0.15f);
            Deco(root, "Windshield", new Vector3(0, 2.1f, 3.41f), new Vector3(2f, 0.6f, 0.05f), Glass, 0.02f, default, 0.5f, 0.6f);
            Deco(root, "Bed", new Vector3(0, 1.35f, -1f), new Vector3(2.4f, 0.5f, 4.6f), Olive, 0.06f);
            Deco(root, "Cover", new Vector3(0, 2.4f, -1f), new Vector3(2.4f, 1.6f, 4.5f), new Color(0.45f, 0.48f, 0.33f), 0.35f);
            foreach (var x in new[] { -1.1f, 1.1f })
            foreach (var z in new[] { -2.6f, -1.2f, 2.5f })
                ModelBuilder.Cyl(root, "Wheel", new Vector3(x, 0.55f, z), 0.55f, 0.4f, dark, new Vector3(0, 0, 90));
            var bc = root.gameObject.AddComponent<BoxCollider>();
            bc.center = new Vector3(0, 1.6f, 0); bc.size = new Vector3(2.5f, 3.2f, 7f);
            Container(ctx, root.gameObject, "lt_military", "Truck Cargo", 1, 3, new Vector3(0, 0.7f, -4f), 0.1f);
            return root;
        }

        public static void Tractor(BuildCtx ctx, Transform parent, Vector3 pos, float yaw)
        {
            var root = Root(parent, "Tractor", pos, yaw);
            Color green = new Color(0.3f, 0.6f, 0.3f), yellow = new Color(0.95f, 0.8f, 0.25f), dark = new Color(0.12f, 0.12f, 0.13f);
            Deco(root, "Hood", new Vector3(0, 1.1f, 0.9f), new Vector3(1.0f, 0.9f, 2.0f), green, 0.15f, default, 1f, 0.4f);
            Deco(root, "Cab", new Vector3(0, 1.9f, -0.6f), new Vector3(1.4f, 1.6f, 1.3f), green, 0.12f);
            Deco(root, "CabGlass", new Vector3(0, 2.2f, 0.06f), new Vector3(1.2f, 0.8f, 0.04f), Glass, 0.02f, default, 0.5f, 0.6f);
            Deco(root, "Pipe", new Vector3(0.3f, 2.1f, 1.5f), new Vector3(0.1f, 0.9f, 0.1f), dark, 0.03f);
            foreach (var x in new[] { -0.95f, 0.95f })
            {
                ModelBuilder.Cyl(root, "RearWheel", new Vector3(x, 0.85f, -0.7f), 0.85f, 0.5f, dark, new Vector3(0, 0, 90));
                ModelBuilder.Cyl(root, "RearHub", new Vector3(x * 1.15f, 0.85f, -0.7f), 0.4f, 0.06f, yellow, new Vector3(0, 0, 90));
                ModelBuilder.Cyl(root, "FrontWheel", new Vector3(x * 0.7f, 0.45f, 1.5f), 0.45f, 0.3f, dark, new Vector3(0, 0, 90));
            }
            var bc = root.gameObject.AddComponent<BoxCollider>();
            bc.center = new Vector3(0, 1.3f, 0.3f); bc.size = new Vector3(2.4f, 2.6f, 3.6f);
        }

        // ---------------------------------------------------------------- street furniture
        public static void StreetLamp(Transform parent, Vector3 pos, float yaw)
        {
            if (Kit(parent, "LampColumn", pos, yaw, "StreetLamp")) return;
            var root = Root(parent, "StreetLamp", pos, yaw);
            Color pole = new Color(0.25f, 0.27f, 0.3f);
            ModelBuilder.Cyl(root, "Pole", new Vector3(0, 2.6f, 0), 0.08f, 5.2f, pole);
            Deco(root, "Arm", new Vector3(0, 5.15f, 0.6f), new Vector3(0.1f, 0.1f, 1.3f), pole, 0.03f);
            Deco(root, "Head", new Vector3(0, 5.05f, 1.2f), new Vector3(0.35f, 0.15f, 0.55f), pole, 0.05f);
            // white 4000 K LED lantern (art bible: Morriston's street lights are LED, not orange sodium)
            ModelBuilder.Glow(root, "Bulb", new Vector3(0, 4.96f, 1.2f), new Vector3(0.25f, 0.05f, 0.4f), new Color32(0xFF, 0xCE, 0xA6, 0xFF), MeshFactory.RoundedBox(Vector3.one, 0.2f, 1));
            var c = root.gameObject.AddComponent<CapsuleCollider>();
            c.radius = 0.12f; c.height = 5.2f; c.center = new Vector3(0, 2.6f, 0);
        }

        public static void Bench(Transform parent, Vector3 pos, float yaw)
        {
            if (Kit(parent, "BenchUK", pos, yaw, "Bench")) return;
            var root = Root(parent, "Bench", pos, yaw);
            Deco(root, "Seat", new Vector3(0, 0.45f, 0), new Vector3(1.8f, 0.08f, 0.45f), Wood, 0.03f);
            Deco(root, "Back", new Vector3(0, 0.8f, -0.22f), new Vector3(1.8f, 0.35f, 0.06f), Wood, 0.03f, new Vector3(-10, 0, 0));
            foreach (var x in new[] { -0.75f, 0.75f }) Deco(root, "Leg", new Vector3(x, 0.22f, 0), new Vector3(0.08f, 0.45f, 0.42f), new Color(0.2f, 0.2f, 0.22f), 0.02f);
            var bc = root.gameObject.AddComponent<BoxCollider>(); bc.center = new Vector3(0, 0.45f, 0); bc.size = new Vector3(1.8f, 0.9f, 0.5f);
        }

        /// <summary>Tier 1 crafting station: a scrappy wooden bench with a vice, saw and tools.</summary>
        public static void Workbench(Transform parent, Vector3 pos, float yaw)
        {
            var root = Root(parent, "Workbench", pos, yaw);
            Color top = new Color(0.58f, 0.42f, 0.26f), leg = new Color(0.42f, 0.3f, 0.19f), steel = new Color(0.4f, 0.42f, 0.45f);
            Deco(root, "Top", new Vector3(0, 0.88f, 0), new Vector3(1.7f, 0.07f, 0.75f), top, 0.015f);
            Deco(root, "Shelf", new Vector3(0, 0.28f, 0), new Vector3(1.55f, 0.04f, 0.62f), leg, 0.01f);
            foreach (var x in new[] { -0.78f, 0.78f })
            foreach (var z in new[] { -0.31f, 0.31f })
                Deco(root, "Leg", new Vector3(x, 0.43f, z), new Vector3(0.08f, 0.86f, 0.08f), leg, 0.01f);
            Deco(root, "Brace", new Vector3(0, 0.6f, -0.31f), new Vector3(1.5f, 0.06f, 0.03f), leg, 0.01f, new Vector3(0, 0, 18));
            // vice on the front corner
            Deco(root, "ViceBase", new Vector3(0.6f, 0.96f, 0.3f), new Vector3(0.18f, 0.09f, 0.14f), steel, 0.01f);
            Deco(root, "ViceJaw", new Vector3(0.6f, 1.03f, 0.38f), new Vector3(0.18f, 0.08f, 0.04f), steel * 0.8f, 0.006f);
            ModelBuilder.Cyl(root, "ViceScrew", new Vector3(0.6f, 0.99f, 0.46f), 0.012f, 0.16f, steel, new Vector3(90, 0, 0), 1f, 0.6f);
            // tools on the top
            Deco(root, "Saw", new Vector3(-0.35f, 0.93f, 0.05f), new Vector3(0.5f, 0.006f, 0.14f), new Color(0.72f, 0.72f, 0.74f), 0.002f, new Vector3(0, 15, 0));
            Deco(root, "SawHandle", new Vector3(-0.08f, 0.94f, 0.12f), new Vector3(0.1f, 0.03f, 0.1f), new Color(0.55f, 0.18f, 0.12f), 0.01f, new Vector3(0, 15, 0));
            Deco(root, "HammerHead", new Vector3(0.15f, 0.94f, -0.18f), new Vector3(0.14f, 0.04f, 0.04f), steel * 0.7f, 0.005f, new Vector3(0, -30, 0));
            Deco(root, "HammerGrip", new Vector3(0.24f, 0.935f, -0.05f), new Vector3(0.03f, 0.03f, 0.26f), new Color(0.6f, 0.45f, 0.28f), 0.006f, new Vector3(0, -30, 0));
            Deco(root, "Planks", new Vector3(0, 0.33f, 0.05f), new Vector3(1.3f, 0.06f, 0.4f), new Color(0.65f, 0.5f, 0.32f), 0.01f, new Vector3(0, 3, 0));
            // pegboard behind
            Deco(root, "Pegboard", new Vector3(0, 1.45f, -0.4f), new Vector3(1.5f, 0.9f, 0.04f), new Color(0.72f, 0.6f, 0.42f), 0.01f);
            Deco(root, "Wrench", new Vector3(-0.45f, 1.5f, -0.37f), new Vector3(0.05f, 0.32f, 0.015f), steel, 0.005f, new Vector3(0, 0, 12));
            Deco(root, "Screwdriver", new Vector3(-0.2f, 1.45f, -0.37f), new Vector3(0.03f, 0.28f, 0.03f), new Color(0.85f, 0.65f, 0.1f), 0.008f);
            Deco(root, "Pliers", new Vector3(0.1f, 1.5f, -0.37f), new Vector3(0.07f, 0.24f, 0.015f), new Color(0.75f, 0.15f, 0.12f), 0.006f, new Vector3(0, 0, -8));
            Deco(root, "Tape", new Vector3(0.45f, 1.55f, -0.36f), new Vector3(0.12f, 0.12f, 0.05f), new Color(0.6f, 0.62f, 0.65f), 0.05f);
            Deco(root, "PegPost", new Vector3(0, 1.1f, -0.4f), new Vector3(1.5f, 0.06f, 0.06f), leg, 0.01f);
            var bc = root.gameObject.AddComponent<BoxCollider>(); bc.center = new Vector3(0, 0.95f, -0.02f); bc.size = new Vector3(1.75f, 1.9f, 0.85f);
            var st = root.gameObject.AddComponent<CraftingStation>();
            st.tier = StationTier.Workbench; st.stationName = "Workbench";
        }

        /// <summary>Tier 2 crafting station: a steel bench with a reloading press, drill press and gun parts.</summary>
        public static void Workshop(Transform parent, Vector3 pos, float yaw)
        {
            var root = Root(parent, "GunsmithWorkshop", pos, yaw);
            Color steel = new Color(0.34f, 0.37f, 0.36f), dark = new Color(0.18f, 0.19f, 0.2f), olive = new Color(0.32f, 0.36f, 0.26f);
            Deco(root, "Top", new Vector3(0, 0.9f, 0), new Vector3(1.9f, 0.06f, 0.8f), new Color(0.48f, 0.5f, 0.5f), 0.01f, default, 1f, 0.4f);
            Deco(root, "Cabinet", new Vector3(-0.55f, 0.44f, 0), new Vector3(0.75f, 0.86f, 0.72f), olive, 0.02f);
            Deco(root, "Drawer1", new Vector3(-0.55f, 0.65f, 0.365f), new Vector3(0.68f, 0.2f, 0.02f), olive * 0.85f, 0.006f);
            Deco(root, "Drawer2", new Vector3(-0.55f, 0.4f, 0.365f), new Vector3(0.68f, 0.2f, 0.02f), olive * 0.85f, 0.006f);
            Deco(root, "Drawer3", new Vector3(-0.55f, 0.15f, 0.365f), new Vector3(0.68f, 0.2f, 0.02f), olive * 0.85f, 0.006f);
            foreach (var z in new[] { -0.34f, 0.34f }) Deco(root, "Leg", new Vector3(0.88f, 0.44f, z), new Vector3(0.07f, 0.88f, 0.07f), dark, 0.01f);
            // reloading press
            Deco(root, "PressBase", new Vector3(0.45f, 0.97f, 0.15f), new Vector3(0.16f, 0.08f, 0.2f), dark, 0.01f);
            ModelBuilder.Cyl(root, "PressColumn", new Vector3(0.45f, 1.17f, 0.1f), 0.03f, 0.36f, steel, default, 1f, 0.5f);
            Deco(root, "PressHead", new Vector3(0.45f, 1.36f, 0.16f), new Vector3(0.14f, 0.1f, 0.18f), new Color(0.75f, 0.2f, 0.12f), 0.015f);
            ModelBuilder.Cyl(root, "PressLever", new Vector3(0.6f, 1.36f, 0.16f), 0.012f, 0.32f, steel, new Vector3(0, 0, 70), 1f, 0.5f);
            // drill press
            Deco(root, "DrillBase", new Vector3(-0.55f, 0.95f, -0.15f), new Vector3(0.28f, 0.05f, 0.3f), dark, 0.01f);
            ModelBuilder.Cyl(root, "DrillColumn", new Vector3(-0.55f, 1.3f, -0.25f), 0.03f, 0.7f, steel, default, 1f, 0.5f);
            Deco(root, "DrillHead", new Vector3(-0.55f, 1.6f, -0.12f), new Vector3(0.18f, 0.2f, 0.34f), new Color(0.2f, 0.4f, 0.65f), 0.02f);
            // ammo boxes, casings and a rifle receiver
            Deco(root, "AmmoBox", new Vector3(0.1f, 0.97f, -0.2f), new Vector3(0.22f, 0.1f, 0.14f), olive, 0.01f);
            Deco(root, "AmmoBox2", new Vector3(0.1f, 1.07f, -0.2f), new Vector3(0.2f, 0.09f, 0.13f), new Color(0.65f, 0.55f, 0.25f), 0.01f);
            for (int i = 0; i < 6; i++)
                ModelBuilder.Cyl(root, "Casing", new Vector3(0.2f + (i % 3) * 0.04f, 0.95f, 0.25f + (i / 3) * 0.04f), 0.008f, 0.04f, new Color(0.85f, 0.65f, 0.25f), default, 1f, 0.7f);
            Deco(root, "Receiver", new Vector3(-0.1f, 0.96f, 0.18f), new Vector3(0.45f, 0.06f, 0.08f), dark, 0.008f, new Vector3(0, 12, 0));
            Deco(root, "Lamp", new Vector3(0.85f, 1.5f, -0.3f), new Vector3(0.05f, 1.2f, 0.05f), dark, 0.01f);
            ModelBuilder.Glow(root, "LampBulb", new Vector3(0.7f, 2.05f, -0.15f), new Vector3(0.16f, 0.06f, 0.16f), new Color(1f, 0.9f, 0.65f));
            var bc = root.gameObject.AddComponent<BoxCollider>(); bc.center = new Vector3(0, 0.95f, 0); bc.size = new Vector3(1.95f, 1.9f, 0.85f);
            var st = root.gameObject.AddComponent<CraftingStation>();
            st.tier = StationTier.Workshop; st.stationName = "Gunsmith Workshop";
        }

        public static void TrashCan(BuildCtx ctx, Transform parent, Vector3 pos)
        {
            var kit = Kit(parent, "Dustbin", pos, ctx.R(0, 360), "TrashCan");
            if (kit) { Container(ctx, kit, "lt_car", "Dustbin", 1, 1, new Vector3(0, 0.6f, 0.6f), 0.45f); return; }
            var root = Root(parent, "TrashCan", pos, ctx.R(0, 360));
            ModelBuilder.Cyl(root, "Can", new Vector3(0, 0.45f, 0), 0.3f, 0.9f, new Color(0.35f, 0.45f, 0.38f));
            ModelBuilder.Cyl(root, "Lid", new Vector3(0, 0.92f, 0), 0.33f, 0.06f, new Color(0.3f, 0.38f, 0.32f));
            var c = root.gameObject.AddComponent<CapsuleCollider>(); c.radius = 0.32f; c.height = 1f; c.center = new Vector3(0, 0.5f, 0);
            Container(ctx, root.gameObject, "lt_car", "Trash Can", 1, 1, new Vector3(0, 0.6f, 0.6f), 0.45f);
        }

        public static void Dumpster(BuildCtx ctx, Transform parent, Vector3 pos, float yaw)
        {
            var kit = Kit(parent, "EuroBin", pos, yaw, "Dumpster");
            if (kit) { Container(ctx, kit, "lt_house", "Commercial Bin", 1, 2, new Vector3(0, 0.6f, 1.0f), 0.3f); return; }
            var root = Root(parent, "Dumpster", pos, yaw);
            Color c = new Color(0.25f, 0.45f, 0.35f);
            Solid(root, "Body", new Vector3(0, 0.7f, 0), new Vector3(2.0f, 1.3f, 1.2f), c, 0.06f);
            Deco(root, "Lid", new Vector3(0, 1.4f, -0.05f), new Vector3(2.05f, 0.08f, 1.25f), c * 0.8f, 0.03f, new Vector3(-6, 0, 0));
            Container(ctx, root.gameObject, "lt_house", "Dumpster", 1, 2, new Vector3(0, 0.6f, 1.0f), 0.3f);
        }

        public static void Hydrant(Transform parent, Vector3 pos)
        {
            var root = Root(parent, "Hydrant", pos, 0);
            Color red = new Color(0.85f, 0.2f, 0.15f);
            ModelBuilder.Cyl(root, "Body", new Vector3(0, 0.35f, 0), 0.12f, 0.7f, red);
            ModelBuilder.Sphere(root, "Top", new Vector3(0, 0.72f, 0), new Vector3(0.24f, 0.2f, 0.24f), red);
            ModelBuilder.Cyl(root, "Nozzle", new Vector3(0, 0.45f, 0), 0.06f, 0.36f, red, new Vector3(0, 0, 90));
        }

        public static GameObject Crate(BuildCtx ctx, Transform parent, Vector3 pos, float yaw, Color c, float size = 0.8f)
        {
            var kit = Kit(parent, "Crate", pos, yaw, "Crate");
            if (kit) return kit;
            var root = Root(parent, "Crate", pos, yaw);
            Solid(root, "Box", new Vector3(0, size * 0.5f, 0), Vector3.one * size, c, 0.04f);
            Deco(root, "Slat", new Vector3(0, size * 0.5f, size * 0.5f + 0.01f), new Vector3(size * 0.9f, 0.08f, 0.03f), c * 0.8f, 0.01f);
            Deco(root, "Slat", new Vector3(0, size * 0.5f, -size * 0.5f - 0.01f), new Vector3(size * 0.9f, 0.08f, 0.03f), c * 0.8f, 0.01f);
            Deco(root, "Slat", new Vector3(size * 0.5f + 0.01f, size * 0.5f, 0), new Vector3(0.03f, 0.08f, size * 0.9f), c * 0.8f, 0.01f);
            return root.gameObject;
        }

        public static void Barrel(BuildCtx ctx, Transform parent, Vector3 pos)
        {
            if (Kit(parent, "Barrel", pos, ctx.R(0, 360), "Barrel")) return;
            var root = Root(parent, "Barrel", pos, ctx.R(0, 360));
            var cols = new[] { new Color(0.65f, 0.25f, 0.18f), new Color(0.25f, 0.4f, 0.6f), new Color(0.8f, 0.65f, 0.2f), new Color(0.35f, 0.4f, 0.3f) };
            var c = ctx.Pick(cols);
            ModelBuilder.Cyl(root, "Barrel", new Vector3(0, 0.45f, 0), 0.3f, 0.9f, c, default, 1f, 0.2f);
            ModelBuilder.Cyl(root, "Ring", new Vector3(0, 0.28f, 0), 0.31f, 0.04f, c * 0.8f);
            ModelBuilder.Cyl(root, "Ring", new Vector3(0, 0.62f, 0), 0.31f, 0.04f, c * 0.8f);
            var cc = root.gameObject.AddComponent<CapsuleCollider>(); cc.radius = 0.31f; cc.height = 0.95f; cc.center = new Vector3(0, 0.47f, 0);
        }

        public static void HayBale(BuildCtx ctx, Transform parent, Vector3 localPos, float yaw)
        {
            var root = Root(parent, "HayBale", localPos, yaw + ctx.R(-10, 10));
            var go = ModelBuilder.Cyl(root, "Hay", Vector3.zero, 0.62f, 1.2f, new Color(0.9f, 0.78f, 0.42f), new Vector3(0, 0, 90));
            ModelBuilder.Cyl(root, "Band", Vector3.zero, 0.63f, 0.06f, new Color(0.75f, 0.6f, 0.3f), new Vector3(0, 0, 90));
            var cc = root.gameObject.AddComponent<CapsuleCollider>(); cc.direction = 0; cc.radius = 0.62f; cc.height = 1.25f;
        }

        public static void Sandbags(Transform parent, Vector3 pos, float yaw, float length, int layers = 3)
        {
            if (World.StreetKit.Has("SandbagWall"))
            {
                // 2.4 m sandbag walls end to end along the run
                var run = Root(parent, "Sandbags", pos, yaw);
                int n = Mathf.Max(1, Mathf.RoundToInt(length / 2.3f));
                for (int i = 0; i < n; i++) World.StreetKit.Place(run, "SandbagWall", new Vector3(-length * 0.5f + (i + 0.5f) * length / n, 0, 0), i % 2 == 0 ? 0f : 180f, "SandbagWall");
                return;
            }
            var root = Root(parent, "Sandbags", pos, yaw);
            Color sand = new Color(0.72f, 0.64f, 0.46f);
            int per = Mathf.Max(1, Mathf.RoundToInt(length / 0.62f));
            for (int l = 0; l < layers; l++)
            for (int i = 0; i < per; i++)
            {
                float x = -length * 0.5f + 0.31f + i * 0.62f + (l % 2) * 0.31f;
                if (x > length * 0.5f) continue;
                Deco(root, "Bag", new Vector3(x, 0.15f + l * 0.28f, 0), new Vector3(0.6f, 0.3f, 0.42f), sand * (0.95f + 0.05f * ((i + l) % 2)), 0.12f);
            }
            var bc = root.gameObject.AddComponent<BoxCollider>();
            bc.center = new Vector3(0, layers * 0.14f + 0.05f, 0); bc.size = new Vector3(length, layers * 0.28f + 0.1f, 0.45f);
        }

        public static void Barrier(Transform parent, Vector3 pos, float yaw)
        {
            if (Kit(parent, "ConcreteBarrier", pos, yaw, "JerseyBarrier")) return;
            var root = Root(parent, "JerseyBarrier", pos, yaw);
            Deco(root, "Base", new Vector3(0, 0.22f, 0), new Vector3(0.62f, 0.44f, 2.6f), Concrete, 0.05f);
            Deco(root, "Top", new Vector3(0, 0.66f, 0), new Vector3(0.3f, 0.46f, 2.6f), Concrete, 0.05f);
            Deco(root, "Stripe", new Vector3(0.155f, 0.7f, 0), new Vector3(0.01f, 0.12f, 2.3f), new Color(0.9f, 0.6f, 0.15f), 0.01f, default, 0f);
            var bc = root.gameObject.AddComponent<BoxCollider>(); bc.center = new Vector3(0, 0.45f, 0); bc.size = new Vector3(0.62f, 0.9f, 2.6f);
        }

        public static void Fence(Transform parent, Vector3 a, Vector3 b, Color c, bool picket)
        {
            Vector3 d = b - a; d.y = 0;
            float len = d.magnitude;
            if (len < 0.5f) return;
            // the kit's panels along the run: close-board timber for gardens and allotments, site fencing round
            // yards; each panel sits on the ground under its own centre
            string panel = picket ? "FencePanel" : "HerasPanel";
            if (World.StreetKit.Has(panel))
            {
                float pw = picket ? 1.93f : 3.5f;
                int n = Mathf.Max(1, Mathf.RoundToInt(len / pw));
                float yawRun = Quaternion.LookRotation(d).eulerAngles.y + 90f;
                var run = new GameObject(picket ? "PicketFence" : "Fence").transform;
                run.SetParent(parent, false);
                for (int i = 0; i < n; i++)
                {
                    Vector3 p = a + d * ((i + 0.5f) / n);
                    p.y = a.y + (b.y - a.y) * ((i + 0.5f) / n);
                    World.StreetKit.Place(run, panel, p, yawRun, panel);
                }
                return;
            }
            var root = Root(parent, picket ? "PicketFence" : "Fence", a, Quaternion.LookRotation(d).eulerAngles.y);
            int posts = Mathf.CeilToInt(len / 2.5f);
            for (int i = 0; i <= posts; i++)
                Deco(root, "Post", new Vector3(0, 0.55f, len * i / posts), new Vector3(0.12f, 1.1f, 0.12f), c * 0.85f, 0.03f);
            Deco(root, "Rail", new Vector3(0, 0.75f, len * 0.5f), new Vector3(0.06f, 0.1f, len), c, 0.02f);
            Deco(root, "Rail", new Vector3(0, 0.35f, len * 0.5f), new Vector3(0.06f, 0.1f, len), c, 0.02f);
            if (picket)
            {
                int n = Mathf.FloorToInt(len / 0.3f);
                for (int i = 0; i < n; i++)
                    Deco(root, "Picket", new Vector3(0.04f, 0.5f, 0.15f + i * 0.3f), new Vector3(0.03f, 0.95f, 0.11f), c, 0.02f);
            }
            var bc = root.gameObject.AddComponent<BoxCollider>();
            bc.center = new Vector3(0, 0.55f, len * 0.5f); bc.size = new Vector3(0.15f, 1.1f, len);
        }

        public static void Sign(BuildCtx ctx, Transform parent, Vector3 pos, float yaw, string text, Color board)
        {
            var root = Root(parent, "Sign", pos, yaw);
            foreach (var x in new[] { -1.4f, 1.4f }) Deco(root, "Post", new Vector3(x, 1f, 0), new Vector3(0.14f, 2f, 0.14f), DarkWood, 0.03f);
            Deco(root, "Board", new Vector3(0, 1.75f, 0), new Vector3(3.4f, 1.1f, 0.12f), board, 0.06f);
            Text(ctx, root, text, new Vector3(0, 1.75f, 0.08f), 180, 0.32f, Color.white);
            Text(ctx, root, text, new Vector3(0, 1.75f, -0.08f), 0, 0.32f, Color.white);
        }

        public static void PowerPole(Transform parent, Vector3 pos, float yaw)
        {
            if (Kit(parent, "TelegraphPole", pos, yaw, "PowerPole")) return;
            var root = Root(parent, "PowerPole", pos, yaw);
            ModelBuilder.Cyl(root, "Pole", new Vector3(0, 4.5f, 0), 0.13f, 9f, DarkWood);
            Deco(root, "Cross", new Vector3(0, 8.4f, 0), new Vector3(2.2f, 0.14f, 0.14f), DarkWood, 0.03f);
            foreach (var x in new[] { -0.9f, 0f, 0.9f }) ModelBuilder.Cyl(root, "Insulator", new Vector3(x, 8.55f, 0), 0.04f, 0.16f, new Color(0.6f, 0.75f, 0.7f));
            var c = root.gameObject.AddComponent<CapsuleCollider>(); c.radius = 0.15f; c.height = 9f; c.center = new Vector3(0, 4.5f, 0);
        }

        public static void Campfire(Transform parent, Vector3 pos)
        {
            var root = Root(parent, "Campfire", pos, 0);
            for (int i = 0; i < 9; i++)
            {
                float a = i / 9f * Mathf.PI * 2f;
                ModelBuilder.Part(root, "Stone", MeshFactory.Blob(i + 7, 0.3f, 1), MaterialLibrary.Toon(new Color(0.5f, 0.5f, 0.5f)), new Vector3(Mathf.Cos(a) * 0.6f, 0.08f, Mathf.Sin(a) * 0.6f), new Vector3(0, i * 40, 0), new Vector3(0.28f, 0.2f, 0.25f));
            }
            Deco(root, "LogA", new Vector3(0, 0.12f, 0), new Vector3(0.14f, 0.14f, 0.9f), DarkWood, 0.06f, new Vector3(0, 35, 0));
            Deco(root, "LogB", new Vector3(0, 0.15f, 0), new Vector3(0.14f, 0.14f, 0.9f), DarkWood, 0.06f, new Vector3(0, -35, 0));
            Deco(root, "Ash", new Vector3(0, 0.03f, 0), new Vector3(0.8f, 0.04f, 0.8f), new Color(0.2f, 0.18f, 0.17f), 0.15f, default, 0f);
        }

        public static void Scarecrow(Transform parent, Vector3 pos, float yaw)
        {
            var root = Root(parent, "Scarecrow", pos, yaw);
            Deco(root, "Post", new Vector3(0, 1.2f, 0), new Vector3(0.1f, 2.4f, 0.1f), DarkWood, 0.02f);
            Deco(root, "Arms", new Vector3(0, 1.8f, 0), new Vector3(1.6f, 0.08f, 0.08f), DarkWood, 0.02f);
            Deco(root, "Shirt", new Vector3(0, 1.55f, 0), new Vector3(0.6f, 0.7f, 0.3f), new Color(0.7f, 0.3f, 0.25f), 0.1f);
            ModelBuilder.Sphere(root, "Head", new Vector3(0, 2.2f, 0), Vector3.one * 0.38f, new Color(0.9f, 0.8f, 0.5f));
            ModelBuilder.Cone(root, "Hat", new Vector3(0, 2.34f, 0), 0.4f, 0.4f, new Color(0.55f, 0.42f, 0.25f));
        }

        // ---------------------------------------------------------------- nature
        public static readonly Color[] LeafColors =
        {
            new Color(0.42f, 0.64f, 0.3f), new Color(0.5f, 0.7f, 0.32f), new Color(0.36f, 0.58f, 0.3f), new Color(0.56f, 0.72f, 0.35f)
        };
        public static readonly Color[] AutumnColors = { new Color(0.88f, 0.6f, 0.25f), new Color(0.82f, 0.42f, 0.22f), new Color(0.92f, 0.75f, 0.3f) };
        public static readonly Color[] PineColors = { new Color(0.24f, 0.45f, 0.32f), new Color(0.28f, 0.5f, 0.35f), new Color(0.22f, 0.4f, 0.3f) };
        static readonly Color Bark = new Color(0.42f, 0.3f, 0.21f);

        public static void PineTree(BuildCtx ctx, Transform parent, Vector3 pos)
        {
            float s = ctx.R(0.85f, 1.45f);
            var root = Root(parent, "Pine", pos, ctx.R(0, 360));
            root.localScale = Vector3.one * s;
            var c = ctx.Pick(PineColors);
            ModelBuilder.Cyl(root, "Trunk", new Vector3(0, 0.8f, 0), 0.2f, 1.6f, Bark);
            ModelBuilder.Cone(root, "Leaves1", new Vector3(0, 1.1f, 0), 1.7f, 2.3f, c);
            ModelBuilder.Cone(root, "Leaves2", new Vector3(0, 2.3f, 0), 1.35f, 2.1f, c * 1.06f);
            ModelBuilder.Cone(root, "Leaves3", new Vector3(0, 3.5f, 0), 0.95f, 1.9f, c * 1.12f);
            var cc = root.gameObject.AddComponent<CapsuleCollider>(); cc.radius = 0.28f; cc.height = 3.5f; cc.center = new Vector3(0, 1.75f, 0);
        }

        public static void RoundTree(BuildCtx ctx, Transform parent, Vector3 pos, bool autumn = false)
        {
            float s = ctx.R(0.85f, 1.35f);
            var root = Root(parent, "Tree", pos, ctx.R(0, 360));
            root.localScale = Vector3.one * s;
            ModelBuilder.Cyl(root, "Trunk", new Vector3(0, 1.3f, 0), 0.22f, 2.6f, Bark);
            Deco(root, "Branch", new Vector3(0.35f, 2.3f, 0), new Vector3(0.12f, 0.9f, 0.12f), Bark, 0.05f, new Vector3(0, 0, -40));
            var c = autumn ? ctx.Pick(AutumnColors) : ctx.Pick(LeafColors);
            int seed = ctx.Ri(0, 64);
            ModelBuilder.Part(root, "Crown", MeshFactory.Blob(seed, 0.22f), MaterialLibrary.Toon(c), new Vector3(0, 3.4f, 0), new Vector3(0, ctx.R(0, 360), 0), new Vector3(3.0f, 2.6f, 3.0f));
            ModelBuilder.Part(root, "Crown2", MeshFactory.Blob(seed + 64, 0.25f), MaterialLibrary.Toon(c * 1.06f), new Vector3(0.7f, 2.9f, 0.4f), Vector3.zero, new Vector3(1.9f, 1.7f, 1.9f));
            ModelBuilder.Part(root, "Crown3", MeshFactory.Blob(seed + 128, 0.25f), MaterialLibrary.Toon(c * 0.94f), new Vector3(-0.6f, 3.0f, -0.5f), Vector3.zero, new Vector3(1.8f, 1.6f, 1.8f));
            var cc = root.gameObject.AddComponent<CapsuleCollider>(); cc.radius = 0.3f; cc.height = 3f; cc.center = new Vector3(0, 1.5f, 0);
        }

        public static void Bush(BuildCtx ctx, Transform parent, Vector3 pos)
        {
            float s = ctx.R(0.7f, 1.3f);
            var root = Root(parent, "Bush", pos, ctx.R(0, 360));
            root.localScale = Vector3.one * s;
            var c = ctx.Pick(LeafColors) * 0.92f;
            int seed = ctx.Ri(0, 64);
            ModelBuilder.Part(root, "Blob", MeshFactory.Blob(seed, 0.25f), MaterialLibrary.Toon(c), new Vector3(0, 0.45f, 0), Vector3.zero, new Vector3(1.4f, 1.0f, 1.3f));
            ModelBuilder.Part(root, "Blob2", MeshFactory.Blob(seed + 3, 0.25f), MaterialLibrary.Toon(c * 1.08f), new Vector3(0.45f, 0.35f, 0.2f), Vector3.zero, new Vector3(0.9f, 0.7f, 0.9f));
            if (ctx.Chance(0.3f))
            {
                // little flowers
                var fc = ctx.Chance(0.5f) ? new Color(0.95f, 0.85f, 0.35f) : new Color(0.95f, 0.55f, 0.65f);
                for (int i = 0; i < 4; i++)
                    ModelBuilder.Sphere(root, "Flower", new Vector3(ctx.R(-0.5f, 0.5f), ctx.R(0.6f, 0.9f), ctx.R(-0.5f, 0.5f)), Vector3.one * 0.12f, fc, default, 0f);
            }
        }

        public static void Rock(BuildCtx ctx, Transform parent, Vector3 pos, float scale)
        {
            var root = Root(parent, "Rock", pos, ctx.R(0, 360));
            var size = new Vector3(ctx.R(1.2f, 1.8f), ctx.R(0.7f, 1.1f), ctx.R(1.0f, 1.6f)) * scale;
            var c = Color.Lerp(new Color(0.56f, 0.56f, 0.54f), new Color(0.62f, 0.58f, 0.52f), ctx.R(0, 1));
            ModelBuilder.Part(root, "Rock", MeshFactory.Blob(ctx.Ri(200, 260), 0.3f, 1), MaterialLibrary.Toon(c), new Vector3(0, size.y * 0.25f, 0), Vector3.zero, size);
            var sc = root.gameObject.AddComponent<SphereCollider>();
            sc.radius = Mathf.Min(size.x, size.z) * 0.42f; sc.center = new Vector3(0, size.y * 0.25f, 0);
        }

        public static void Dock(Transform parent, Vector3 pos, float yaw, float length)
        {
            var root = Root(parent, "Dock", pos, yaw);
            int planks = Mathf.RoundToInt(length / 0.32f);
            for (int i = 0; i < planks; i++)
                Deco(root, "Plank", new Vector3(0, 0.15f, i * 0.32f), new Vector3(2f, 0.08f, 0.28f), Wood * (0.92f + 0.08f * (i % 2)), 0.02f);
            for (int i = 0; i <= length / 2f; i++)
                foreach (var x in new[] { -0.95f, 0.95f })
                    ModelBuilder.Cyl(root, "Pile", new Vector3(x, -0.3f, i * 2f), 0.08f, 1.2f, DarkWood);
            var bc = root.gameObject.AddComponent<BoxCollider>();
            bc.center = new Vector3(0, 0.15f, length * 0.5f); bc.size = new Vector3(2f, 0.1f, length);
        }

        // ================================================================ UK street furniture
        static readonly Color PostRed = new Color(0.72f, 0.1f, 0.09f);

        public static void PhoneBox(Transform parent, Vector3 pos, float yaw)
        {
            if (Kit(parent, "Kiosk", pos, yaw, "PhoneBox")) return;
            var root = Root(parent, "PhoneBox", pos, yaw);
            Deco(root, "Base", new Vector3(0, 0.08f, 0), new Vector3(1.05f, 0.16f, 1.05f), PostRed * 0.9f, 0.03f);
            Deco(root, "Body", new Vector3(0, 1.3f, 0), new Vector3(0.95f, 2.3f, 0.95f), PostRed, 0.05f);
            Deco(root, "Roof", new Vector3(0, 2.55f, 0), new Vector3(1.05f, 0.22f, 1.05f), PostRed, 0.08f);
            ModelBuilder.Sphere(root, "Dome", new Vector3(0, 2.66f, 0), new Vector3(0.9f, 0.25f, 0.9f), PostRed);
            for (int s = 0; s < 4; s++)
            {
                var side = Root(root, "Side", Vector3.zero, s * 90f);
                for (int r = 0; r < 4; r++)
                    Deco(side, "Pane", new Vector3(0, 0.75f + r * 0.38f, 0.48f), new Vector3(0.62f, 0.3f, 0.02f), Glass, 0.01f, default, 0.4f, 0.6f);
                Deco(side, "Sign", new Vector3(0, 2.33f, 0.48f), new Vector3(0.7f, 0.14f, 0.02f), new Color(0.92f, 0.92f, 0.88f), 0.01f);
            }
            var bc = root.gameObject.AddComponent<BoxCollider>(); bc.center = new Vector3(0, 1.3f, 0); bc.size = new Vector3(1f, 2.6f, 1f);
        }

        public static void PostBox(Transform parent, Vector3 pos, float yaw)
        {
            if (Kit(parent, "PillarBox", pos, yaw, "PostBox")) return;
            var root = Root(parent, "PostBox", pos, yaw);
            ModelBuilder.Cyl(root, "Pillar", new Vector3(0, 0.7f, 0), 0.24f, 1.4f, PostRed, default, 1f, 0.3f);
            ModelBuilder.Sphere(root, "Cap", new Vector3(0, 1.42f, 0), new Vector3(0.52f, 0.2f, 0.52f), PostRed);
            Deco(root, "Slot", new Vector3(0, 1.15f, 0.23f), new Vector3(0.25f, 0.04f, 0.03f), new Color(0.05f, 0.05f, 0.05f), 0.01f);
            var c = root.gameObject.AddComponent<CapsuleCollider>(); c.radius = 0.25f; c.height = 1.5f; c.center = new Vector3(0, 0.75f, 0);
        }

        /// <summary>Black cast-iron style street litter bin (UK high street).</summary>
        public static void LitterBin(BuildCtx ctx, Transform parent, Vector3 pos, bool searchable)
        {
            var kit = Kit(parent, "LitterBin", pos, ctx.R(0, 360), "LitterBin");
            if (kit) { if (searchable) Container(ctx, kit, "lt_car", "Litter Bin", 0, 1, null, 0.5f); return; }
            var root = Root(parent, "LitterBin", pos, ctx.R(0, 360));
            Color iron = new Color(0.1f, 0.1f, 0.11f), gold = new Color(0.7f, 0.58f, 0.22f);
            ModelBuilder.Cyl(root, "CleanCan", new Vector3(0, 0.5f, 0), 0.27f, 1.0f, iron);
            ModelBuilder.Cyl(root, "CleanBand", new Vector3(0, 0.82f, 0), 0.28f, 0.05f, gold, default, 1f, 0.4f);
            ModelBuilder.Cyl(root, "CleanTop", new Vector3(0, 1.06f, 0), 0.3f, 0.1f, iron);
            ModelBuilder.Cyl(root, "CleanBase", new Vector3(0, 0.04f, 0), 0.3f, 0.08f, iron);
            var c = root.gameObject.AddComponent<CapsuleCollider>(); c.radius = 0.3f; c.height = 1.15f; c.center = new Vector3(0, 0.57f, 0);
            if (searchable) Container(ctx, root.gameObject, "lt_car", "Litter Bin", 0, 1, null, 0.5f);
        }

        /// <summary>Builder's skip: a big open steel tub, usually full of rubble. Good for scrap and planks.</summary>
        public static void Skip(BuildCtx ctx, Transform parent, Vector3 pos, float yaw)
        {
            var kit = Kit(parent, "Skip", pos, yaw, "Skip");
            if (kit) { Container(ctx, kit, "lt_hardware", "Skip", 1, 3, null, 0.2f); return; }
            var root = Root(parent, "Skip", pos, yaw);
            Color c = ctx.Pick(new[] { new Color(0.85f, 0.62f, 0.1f), new Color(0.25f, 0.4f, 0.6f), new Color(0.55f, 0.56f, 0.58f) });
            Solid(root, "RustyFloor", new Vector3(0, 0.2f, 0), new Vector3(1.6f, 0.2f, 2.6f), c * 0.8f, 0.03f);
            Solid(root, "RustySideL", new Vector3(-0.85f, 0.75f, 0), new Vector3(0.1f, 1.1f, 3.2f), c, 0.03f, new Vector3(0, 0, 8));
            Solid(root, "RustySideR", new Vector3(0.85f, 0.75f, 0), new Vector3(0.1f, 1.1f, 3.2f), c, 0.03f, new Vector3(0, 0, -8));
            Solid(root, "RustyEndF", new Vector3(0, 0.7f, 1.55f), new Vector3(1.7f, 1.1f, 0.1f), c, 0.03f, new Vector3(-24, 0, 0));
            Solid(root, "RustyEndB", new Vector3(0, 0.7f, -1.55f), new Vector3(1.7f, 1.1f, 0.1f), c, 0.03f, new Vector3(24, 0, 0));
            for (int i = 0; i < 7; i++)
                Deco(root, "Rubble", new Vector3(ctx.R(-0.6f, 0.6f), ctx.R(0.45f, 0.95f), ctx.R(-1.2f, 1.2f)), new Vector3(ctx.R(0.3f, 0.8f), ctx.R(0.15f, 0.35f), ctx.R(0.3f, 0.9f)), ctx.Chance(0.5f) ? new Color(0.5f, 0.38f, 0.26f) : new Color(0.55f, 0.54f, 0.52f), 0.04f, new Vector3(ctx.R(-25, 25), ctx.R(0, 180), ctx.R(-25, 25)));
            Container(ctx, root.gameObject, "lt_hardware", "Skip", 1, 3, null, 0.2f);
        }

        public static void WheelieBin(BuildCtx ctx, Transform parent, Vector3 pos, float yaw)
        {
            var kit = Kit(parent, ctx.Pick(new[] { "WheelieBin", "WheelieBin", "WheelieBin_Green", "WheelieBin_Blue", "WheelieBinOpen" }), pos, yaw + ctx.R(-15f, 15f), "WheelieBin");
            if (kit) { Container(ctx, kit, ctx.Chance(0.5f) ? "lt_car" : "lt_kitchen", "Wheelie Bin", 0, 2, null, 0.4f); return; }
            var root = Root(parent, "WheelieBin", pos, yaw + ctx.R(-15f, 15f));
            var col = ctx.Pick(new[] { new Color(0.15f, 0.25f, 0.18f), new Color(0.12f, 0.12f, 0.13f), new Color(0.2f, 0.3f, 0.5f), new Color(0.45f, 0.3f, 0.2f) });
            Deco(root, "Bin", new Vector3(0, 0.52f, 0), new Vector3(0.58f, 1.0f, 0.7f), col, 0.05f);
            Deco(root, "Lid", new Vector3(0, 1.06f, -0.03f), new Vector3(0.62f, 0.06f, 0.78f), col * 0.85f, 0.02f, new Vector3(ctx.Chance(0.3f) ? -35f : 0f, 0, 0));
            ModelBuilder.Cyl(root, "Wheel", new Vector3(-0.25f, 0.1f, -0.32f), 0.1f, 0.06f, new Color(0.08f, 0.08f, 0.08f), new Vector3(0, 0, 90));
            ModelBuilder.Cyl(root, "Wheel", new Vector3(0.25f, 0.1f, -0.32f), 0.1f, 0.06f, new Color(0.08f, 0.08f, 0.08f), new Vector3(0, 0, 90));
            var bc = root.gameObject.AddComponent<BoxCollider>(); bc.center = new Vector3(0, 0.55f, 0); bc.size = new Vector3(0.6f, 1.1f, 0.75f);
            Container(ctx, root.gameObject, ctx.Chance(0.5f) ? "lt_car" : "lt_kitchen", "Wheelie Bin", 0, 2, null, 0.4f);
        }

        public static void BusStop(Transform parent, Vector3 pos, float yaw)
        {
            if (Kit(parent, "BusShelter", pos, yaw, "BusStop")) return;
            var root = Root(parent, "BusStop", pos, yaw);
            Color frame = new Color(0.2f, 0.22f, 0.25f);
            foreach (var x in new[] { -1.6f, 1.6f })
                Deco(root, "Post", new Vector3(x, 1.2f, -0.6f), new Vector3(0.08f, 2.4f, 0.08f), frame, 0.02f);
            Deco(root, "Back", new Vector3(0, 1.3f, -0.6f), new Vector3(3.2f, 1.9f, 0.04f), Glass, 0.01f, default, 0.4f, 0.6f);
            Deco(root, "Roof", new Vector3(0, 2.45f, -0.25f), new Vector3(3.5f, 0.08f, 1.0f), frame, 0.02f);
            Deco(root, "Seat", new Vector3(0, 0.5f, -0.4f), new Vector3(2.4f, 0.06f, 0.3f), Metal, 0.02f);
            Deco(root, "SignPole", new Vector3(2.2f, 1.3f, 0.2f), new Vector3(0.07f, 2.6f, 0.07f), frame, 0.02f);
            Deco(root, "Sign", new Vector3(2.2f, 2.45f, 0.2f), new Vector3(0.45f, 0.45f, 0.04f), new Color(0.85f, 0.15f, 0.12f), 0.05f);
            var bc = root.gameObject.AddComponent<BoxCollider>(); bc.center = new Vector3(0, 1.25f, -0.6f); bc.size = new Vector3(3.3f, 2.5f, 0.15f);
        }

        // ================================================================ apocalypse dressing
        public static void TrashPile(BuildCtx ctx, Transform parent, Vector3 pos)
        {
            if (World.StreetKit.Has("BinBag"))
            {
                // Swansea's sacks: mostly black, some green and pink recycling, one split
                var pile = Root(parent, "TrashBags", pos, ctx.R(0, 360));
                int count = ctx.Ri(3, 6);
                string[] kinds = { "BinBag", "BinBag", "BinBag", "BinBagGreen", "BinBagPink" };
                var laid = new System.Collections.Generic.List<Vector3>();
                for (int i = 0; i < count; i++)
                {
                    var bag = World.StreetKit.Place(pile, ctx.Pick(kinds), new Vector3(ctx.R(-0.55f, 0.55f), 0f, ctx.R(-0.4f, 0.4f)), ctx.R(0, 360), "BinBag");
                    if (!bag) continue;
                    // the fourth and later go on top of the first three (they were lifted 0.22 m wherever they fell
                    // and floated: map audit, ninth playtest item 13)
                    if (i >= 3 && laid.Count > 0)
                    {
                        var under = laid[i % laid.Count];
                        bag.transform.localPosition = new Vector3(under.x + bag.transform.localPosition.x * 0.2f, under.y + 0.34f, under.z + bag.transform.localPosition.z * 0.2f);
                    }
                    else laid.Add(bag.transform.localPosition);
                }
                return;
            }
            var root = Root(parent, "TrashBags", pos, ctx.R(0, 360));
            int n = ctx.Ri(3, 7);
            for (int i = 0; i < n; i++)
            {
                var c = ctx.Chance(0.8f) ? new Color(0.08f, 0.08f, 0.09f) : new Color(0.3f, 0.45f, 0.3f);
                ModelBuilder.Part(root, "Bag", MeshFactory.Blob(ctx.Ri(400, 420), 0.3f, 1), MaterialLibrary.Toon(c, 1f, 0.5f),
                    new Vector3(ctx.R(-0.7f, 0.7f), ctx.R(0.2f, 0.35f), ctx.R(-0.7f, 0.7f)), new Vector3(0, ctx.R(0, 360), 0), new Vector3(0.7f, 0.6f, 0.65f) * ctx.R(0.8f, 1.2f));
            }
            for (int i = 0; i < 4; i++)
                Deco(root, "Paper", new Vector3(ctx.R(-1.5f, 1.5f), 0.02f, ctx.R(-1.5f, 1.5f)), new Vector3(0.25f, 0.01f, 0.32f), new Color(0.85f, 0.83f, 0.76f), 0.005f, new Vector3(0, ctx.R(0, 360), 0), 0f);
        }

        public static void Rubble(BuildCtx ctx, Transform parent, Vector3 pos, float size = 1f)
        {
            var kit = Kit(parent, "RubblePile", pos, ctx.R(0, 360), "Rubble");
            if (kit) { kit.transform.localScale = Vector3.one * Mathf.Clamp(size, 0.7f, 1.5f); return; }
            var root = Root(parent, "Rubble", pos, ctx.R(0, 360));
            for (int i = 0; i < 8; i++)
            {
                var c = ctx.Chance(0.5f) ? new Color(0.52f, 0.32f, 0.26f) : new Color(0.5f, 0.49f, 0.46f);
                Deco(root, "Chunk", new Vector3(ctx.R(-1f, 1f), ctx.R(0.05f, 0.3f), ctx.R(-1f, 1f)) * size, new Vector3(ctx.R(0.2f, 0.6f), ctx.R(0.1f, 0.3f), ctx.R(0.2f, 0.5f)) * size, c, 0.03f, new Vector3(ctx.R(-25, 25), ctx.R(0, 360), ctx.R(-25, 25)));
            }
            for (int i = 0; i < 3; i++)
                Deco(root, "Plank", new Vector3(ctx.R(-0.8f, 0.8f), 0.15f, ctx.R(-0.8f, 0.8f)) * size, new Vector3(0.12f, 0.05f, 1.4f) * size, UrbanKit.Boards, 0.01f, new Vector3(ctx.R(-15, 15), ctx.R(0, 180), ctx.R(-10, 10)));
        }

        public static void WoodBarricade(BuildCtx ctx, Transform parent, Vector3 pos, float yaw, float len)
        {
            if (Kit(parent, "PlankBarricade", pos, yaw, "Barricade")) return;
            var root = Root(parent, "Barricade", pos, yaw);
            foreach (var x in new[] { -len * 0.45f, len * 0.45f })
                Deco(root, "Leg", new Vector3(x, 0.55f, 0), new Vector3(0.12f, 1.1f, 0.12f), UrbanKit.Boards * 0.8f, 0.02f, new Vector3(0, 0, ctx.R(-8, 8)));
            for (int i = 0; i < 3; i++)
                Deco(root, "Plank", new Vector3(0, 0.3f + i * 0.35f, 0.08f), new Vector3(len, 0.2f, 0.05f), UrbanKit.Boards * ctx.R(0.8f, 1.1f), 0.01f, new Vector3(0, 0, ctx.R(-6, 6)));
            Deco(root, "Wire", new Vector3(0, 1.25f, 0.05f), new Vector3(len, 0.04f, 0.04f), Metal, 0.01f);
            var bc = root.gameObject.AddComponent<BoxCollider>(); bc.center = new Vector3(0, 0.6f, 0); bc.size = new Vector3(len, 1.2f, 0.3f);
        }

        public static void PoliceBarrier(Transform parent, Vector3 pos, float yaw)
        {
            if (Kit(parent, "CrowdBarrier", pos, yaw, "PoliceBarrier")) return;
            var root = Root(parent, "PoliceBarrier", pos, yaw);
            foreach (var x in new[] { -0.95f, 0.95f })
                Deco(root, "Foot", new Vector3(x, 0.45f, 0), new Vector3(0.06f, 0.9f, 0.5f), new Color(0.15f, 0.25f, 0.6f), 0.02f);
            for (int i = 0; i < 4; i++)
                Deco(root, "Stripe", new Vector3(-0.75f + i * 0.5f, 0.8f, 0), new Vector3(0.5f, 0.22f, 0.04f), i % 2 == 0 ? new Color(0.15f, 0.25f, 0.6f) : Color.white, 0.01f);
            var bc = root.gameObject.AddComponent<BoxCollider>(); bc.center = new Vector3(0, 0.5f, 0); bc.size = new Vector3(2f, 1f, 0.3f);
        }

        public static void Smoke(BuildCtx ctx, Transform parent, Vector3 pos)
        {
            // the puffs are made and animated at runtime (rising, swelling, drifting): see SmokeColumn
            var root = Root(parent, "SmokeColumn", pos, 0);
            root.gameObject.AddComponent<SmokeColumn>().seed = ctx.Ri(0, 1000);
        }

        public static void FireEngine(BuildCtx ctx, Transform parent, Vector3 pos, float yaw)
        {
            var root = Root(parent, "FireEngine", pos, yaw);
            Color red = new Color(0.72f, 0.12f, 0.1f), dark = new Color(0.1f, 0.1f, 0.11f);
            Deco(root, "Body", new Vector3(0, 1.6f, -0.6f), new Vector3(2.4f, 2.2f, 6.2f), red, 0.15f, default, 1f, 0.4f);
            Deco(root, "Cab", new Vector3(0, 1.5f, 2.9f), new Vector3(2.4f, 2.0f, 1.6f), red, 0.18f, default, 1f, 0.4f);
            Deco(root, "Windscreen", new Vector3(0, 2.0f, 3.71f), new Vector3(2.1f, 0.8f, 0.04f), Glass, 0.02f, default, 0.5f, 0.6f);
            Deco(root, "Stripe", new Vector3(0, 1.1f, 0), new Vector3(2.45f, 0.18f, 7.6f), new Color(0.9f, 0.85f, 0.2f), 0.02f);
            Deco(root, "Ladder", new Vector3(0, 2.85f, -0.6f), new Vector3(0.7f, 0.15f, 6f), Metal, 0.03f, default, 1f, 0.5f);
            ModelBuilder.Glow(root, "Light", new Vector3(0, 2.6f, 2.9f), new Vector3(1.2f, 0.15f, 0.3f), new Color(0.3f, 0.5f, 1f), MeshFactory.RoundedBox(Vector3.one, 0.2f, 1));
            foreach (var x in new[] { -1.1f, 1.1f })
            foreach (var z in new[] { -2.5f, -1.2f, 2.6f })
                ModelBuilder.Cyl(root, "Wheel", new Vector3(x, 0.55f, z), 0.55f, 0.4f, dark, new Vector3(0, 0, 90));
            var bc = root.gameObject.AddComponent<BoxCollider>(); bc.center = new Vector3(0, 1.6f, 0.2f); bc.size = new Vector3(2.5f, 3.1f, 7.8f);
            Container(ctx, root.gameObject, "lt_hardware", "Equipment Locker", 1, 3, null, 0.15f);
        }

        /// <summary>
        /// A dead body on the ground. Only a marker and a blood pool are baked: at runtime CorpseProp drops a real
        /// zombie model there as a ragdoll (the old box-model body looked out of place next to the real zombies).
        /// </summary>
        public static void Body(BuildCtx ctx, Transform parent, Vector3 pos, float yaw)
        {
            var root = Root(parent, "Body", pos, yaw);
            var marker = root.gameObject.AddComponent<CorpseProp>();
            marker.variant = ctx.Chance(0.8f) ? ZombieVariant.Walker : ZombieVariant.Police;
            Deco(root, "BloodPool", new Vector3(0, 0.02f, ctx.R(0.2f, 0.6f)), new Vector3(1.3f, 0.02f, 1.0f), new Color(0.3f, 0.04f, 0.04f), 0.3f, new Vector3(0, ctx.R(0, 360), 0), 0f);
        }
    }
}
