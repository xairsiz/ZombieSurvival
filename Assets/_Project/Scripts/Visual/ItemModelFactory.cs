using UnityEngine;

namespace ZS
{
    /// <summary>Builds the placeholder model of an item lying in the world.</summary>
    public static class ItemModelFactory
    {
        public static GameObject Build(ItemDefinition def, ItemStack stack = null)
        {
            if (def is WeaponDefinition w)
            {
                var wm = WeaponModelFactory.Create(w, stack);
                var holder = new GameObject(def.displayName);
                wm.transform.SetParent(holder.transform, false);
                // lie the weapon flat on the ground
                if (w.IsMelee) wm.transform.localRotation = Quaternion.Euler(90f, 0f, 90f);
                else wm.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                holder.transform.localScale = Vector3.one * 1.15f;
                return holder;
            }

            if (def != null && def.modelPrefab != null)
            {
                var custom = Object.Instantiate(def.modelPrefab);
                custom.name = def.displayName;
                // rework 3 (player stream): the torch is a tool now; its model is built along +Y like the melee weapons
                // it was filed with, so it lies flat as they do instead of standing on its tail
                if (def is ToolDefinition tool && tool.kind == ToolKind.Flashlight) custom.transform.localRotation = Quaternion.Euler(90f, 0f, 90f);
                return custom;
            }
            return BuildProcedural(def);
        }

        /// <summary>The code-built placeholder model (also used to bake the item prefabs).</summary>
        public static GameObject BuildProcedural(ItemDefinition def)
        {

            var root = new GameObject(def ? def.displayName : "Item");
            var t = root.transform;
            Color a = def ? def.primaryColor : Color.gray;
            Color b = def ? def.secondaryColor : Color.white;
            var shape = def ? def.shape : ItemShape.Box;
            switch (shape)
            {
                case ItemShape.Can:
                    ModelBuilder.Cyl(t, "Can", new Vector3(0, 0.055f, 0), 0.038f, 0.11f, new Color(0.75f, 0.76f, 0.78f), default, 1f, 0.5f);
                    ModelBuilder.Cyl(t, "Label", new Vector3(0, 0.055f, 0), 0.0395f, 0.075f, a);
                    ModelBuilder.Box(t, "LabelMark", new Vector3(0, 0.06f, 0.036f), new Vector3(0.03f, 0.03f, 0.008f), b);
                    break;
                case ItemShape.Bottle:
                    ModelBuilder.Cyl(t, "Body", new Vector3(0, 0.08f, 0), 0.034f, 0.16f, a);
                    ModelBuilder.Cyl(t, "Label", new Vector3(0, 0.075f, 0), 0.0355f, 0.06f, b);
                    ModelBuilder.Cyl(t, "Neck", new Vector3(0, 0.175f, 0), 0.016f, 0.03f, a);
                    ModelBuilder.Cyl(t, "Cap", new Vector3(0, 0.195f, 0), 0.017f, 0.014f, new Color(0.2f, 0.4f, 0.85f));
                    break;
                case ItemShape.Bar:
                    ModelBuilder.Box(t, "Wrapper", new Vector3(0, 0.012f, 0), new Vector3(0.06f, 0.022f, 0.16f), a);
                    ModelBuilder.Box(t, "Band", new Vector3(0, 0.013f, 0), new Vector3(0.062f, 0.024f, 0.05f), b);
                    break;
                case ItemShape.ChipsBag:
                    ModelBuilder.Box(t, "Bag", new Vector3(0, 0.03f, 0), new Vector3(0.16f, 0.06f, 0.2f), a, default, 0.028f);
                    ModelBuilder.Box(t, "Logo", new Vector3(0, 0.061f, 0), new Vector3(0.08f, 0.006f, 0.08f), b);
                    break;
                case ItemShape.Medkit:
                    ModelBuilder.Box(t, "Case", new Vector3(0, 0.05f, 0), new Vector3(0.24f, 0.1f, 0.17f), a);
                    ModelBuilder.Box(t, "CrossH", new Vector3(0, 0.102f, 0), new Vector3(0.09f, 0.006f, 0.03f), b);
                    ModelBuilder.Box(t, "CrossV", new Vector3(0, 0.102f, 0), new Vector3(0.03f, 0.006f, 0.09f), b);
                    ModelBuilder.Box(t, "Handle", new Vector3(0, 0.05f, 0.092f), new Vector3(0.08f, 0.02f, 0.015f), new Color(0.2f, 0.2f, 0.2f));
                    break;
                case ItemShape.Bandage:
                    ModelBuilder.Cyl(t, "Roll", new Vector3(0, 0.03f, 0), 0.035f, 0.06f, a, new Vector3(0, 0, 90));
                    ModelBuilder.Box(t, "Tail", new Vector3(0, 0.002f, 0.05f), new Vector3(0.055f, 0.004f, 0.07f), a);
                    break;
                case ItemShape.Pills:
                    ModelBuilder.Cyl(t, "Bottle", new Vector3(0, 0.04f, 0), 0.025f, 0.08f, a);
                    ModelBuilder.Cyl(t, "Cap", new Vector3(0, 0.087f, 0), 0.027f, 0.016f, b);
                    break;
                case ItemShape.AmmoBox:
                    ModelBuilder.Box(t, "Box", new Vector3(0, 0.03f, 0), new Vector3(0.12f, 0.06f, 0.08f), a);
                    ModelBuilder.Box(t, "Stripe", new Vector3(0, 0.061f, 0), new Vector3(0.122f, 0.006f, 0.03f), b);
                    for (int i = 0; i < 3; i++)
                        ModelBuilder.Cyl(t, "Round", new Vector3(-0.03f + i * 0.03f, 0.075f, 0.0f), 0.007f, 0.03f, new Color(0.85f, 0.65f, 0.25f), default, 1f, 0.6f);
                    break;
                case ItemShape.Parts:
                    ModelBuilder.Box(t, "Case", new Vector3(0, 0.035f, 0), new Vector3(0.18f, 0.07f, 0.12f), a);
                    ModelBuilder.Box(t, "Lid", new Vector3(0, 0.074f, 0), new Vector3(0.185f, 0.012f, 0.125f), b);
                    ModelBuilder.Cyl(t, "Spring", new Vector3(0.05f, 0.095f, 0), 0.01f, 0.05f, new Color(0.7f, 0.7f, 0.72f), new Vector3(0, 0, 90), 1f, 0.6f);
                    break;
                case ItemShape.Scrap:
                    ModelBuilder.Box(t, "Plate1", new Vector3(0, 0.01f, 0), new Vector3(0.18f, 0.01f, 0.12f), a, new Vector3(0, 20, 6));
                    ModelBuilder.Box(t, "Plate2", new Vector3(0.03f, 0.025f, 0.02f), new Vector3(0.12f, 0.01f, 0.1f), b, new Vector3(8, -30, 0));
                    ModelBuilder.Cyl(t, "Pipe", new Vector3(-0.04f, 0.02f, -0.02f), 0.012f, 0.14f, a, new Vector3(90, 40, 0));
                    break;
                case ItemShape.Tape:
                    ModelBuilder.Cyl(t, "Roll", new Vector3(0, 0.025f, 0), 0.045f, 0.05f, a);
                    ModelBuilder.Cyl(t, "Core", new Vector3(0, 0.026f, 0), 0.025f, 0.052f, b);
                    break;
                case ItemShape.Fruit:
                    ModelBuilder.Sphere(t, "Apple", new Vector3(0, 0.04f, 0), new Vector3(0.08f, 0.075f, 0.08f), a);
                    ModelBuilder.Cyl(t, "Stem", new Vector3(0, 0.085f, 0), 0.004f, 0.02f, new Color(0.35f, 0.22f, 0.1f));
                    ModelBuilder.Box(t, "Leaf", new Vector3(0.012f, 0.09f, 0), new Vector3(0.025f, 0.004f, 0.014f), b, new Vector3(0, 0, -20));
                    break;
                case ItemShape.Backpack:
                    ModelBuilder.Box(t, "Body", new Vector3(0, 0.15f, 0), new Vector3(0.32f, 0.3f, 0.42f), a, default, 0.06f);
                    ModelBuilder.Box(t, "Pocket", new Vector3(0, 0.12f, 0.22f), new Vector3(0.24f, 0.16f, 0.06f), b, default, 0.03f);
                    ModelBuilder.Box(t, "Flap", new Vector3(0, 0.3f, -0.02f), new Vector3(0.3f, 0.04f, 0.36f), b, default, 0.02f);
                    break;
                case ItemShape.ModSight:
                    ModelBuilder.Box(t, "Housing", new Vector3(0, 0.025f, 0), new Vector3(0.04f, 0.045f, 0.06f), a);
                    ModelBuilder.Glow(t, "Lens", new Vector3(0, 0.028f, 0.031f), new Vector3(0.028f, 0.028f, 0.002f), new Color(0.4f, 0.65f, 0.75f));
                    break;
                case ItemShape.ModMuzzle:
                    ModelBuilder.Cyl(t, "Comp", new Vector3(0, 0.018f, 0), 0.018f, 0.06f, a, new Vector3(90, 0, 0), 1f, 0.4f);
                    break;
                case ItemShape.ModSuppressor:
                    ModelBuilder.Cyl(t, "Can", new Vector3(0, 0.022f, 0), 0.022f, 0.17f, a, new Vector3(90, 0, 0), 1f, 0.2f);
                    break;
                case ItemShape.ModMag:
                    ModelBuilder.Box(t, "Mag", new Vector3(0, 0.02f, 0), new Vector3(0.05f, 0.035f, 0.2f), a, new Vector3(0, 0, 0));
                    break;
                case ItemShape.ModNails:
                    ModelBuilder.Box(t, "NailBox", new Vector3(0, 0.03f, 0), new Vector3(0.1f, 0.06f, 0.07f), a);
                    ModelBuilder.Box(t, "Label", new Vector3(0, 0.061f, 0), new Vector3(0.06f, 0.004f, 0.04f), b);
                    break;
                case ItemShape.ModLight:
                    WeaponModelFactory.Torch(t, new Vector3(0, 0.03f, 0), Quaternion.Euler(90f, 30f, 0f), 1f);
                    ModelBuilder.Box(t, "Tape", new Vector3(0, 0.03f, 0.03f), new Vector3(0.05f, 0.05f, 0.03f), new Color(0.55f, 0.56f, 0.58f), default, 0.01f);
                    break;
                case ItemShape.FuelCan:
                    ModelBuilder.Box(t, "Can", new Vector3(0, 0.17f, 0), new Vector3(0.3f, 0.34f, 0.14f), a, default, 0.03f, 1f, 0.3f);
                    ModelBuilder.Box(t, "Handle", new Vector3(0, 0.37f, 0), new Vector3(0.16f, 0.03f, 0.04f), b, default, 0.012f);
                    ModelBuilder.Cyl(t, "Spout", new Vector3(0.11f, 0.37f, 0), 0.02f, 0.07f, b, new Vector3(0, 0, -25));
                    ModelBuilder.Box(t, "Stamp", new Vector3(0, 0.17f, 0.072f), new Vector3(0.18f, 0.18f, 0.004f), a * 0.8f, new Vector3(0, 0, 45), 0.005f);
                    break;
                case ItemShape.EngineParts:
                    ModelBuilder.Box(t, "Tray", new Vector3(0, 0.02f, 0), new Vector3(0.26f, 0.04f, 0.18f), a, default, 0.01f);
                    ModelBuilder.Cyl(t, "Plug", new Vector3(-0.06f, 0.06f, 0.02f), 0.012f, 0.09f, Color.white, new Vector3(90, 30, 0));
                    ModelBuilder.Cyl(t, "Plug", new Vector3(0.0f, 0.06f, -0.03f), 0.012f, 0.09f, Color.white, new Vector3(90, -20, 0));
                    ModelBuilder.Cyl(t, "Belt", new Vector3(0.07f, 0.055f, 0.02f), 0.05f, 0.02f, new Color(0.08f, 0.08f, 0.08f));
                    ModelBuilder.Box(t, "Filter", new Vector3(0.02f, 0.07f, 0.05f), new Vector3(0.07f, 0.06f, 0.05f), b, default, 0.015f);
                    break;
                case ItemShape.ModGrip:
                    ModelBuilder.Cyl(t, "Roll", new Vector3(0, 0.02f, 0), 0.035f, 0.04f, a);
                    break;
                case ItemShape.Cloth:
                    ModelBuilder.Box(t, "Rag1", new Vector3(0, 0.015f, 0), new Vector3(0.22f, 0.03f, 0.16f), a, new Vector3(0, 12, 3), 0.012f);
                    ModelBuilder.Box(t, "Rag2", new Vector3(0.02f, 0.04f, 0.01f), new Vector3(0.17f, 0.025f, 0.13f), b, new Vector3(4, -18, 0), 0.01f);
                    ModelBuilder.Box(t, "Stain", new Vector3(-0.03f, 0.054f, 0.02f), new Vector3(0.05f, 0.004f, 0.04f), new Color(0.4f, 0.08f, 0.07f), new Vector3(0, 30, 0), 0.002f, 0f);
                    break;
                case ItemShape.Planks:
                    for (int i = 0; i < 3; i++)
                        ModelBuilder.Box(t, "Plank", new Vector3(-0.05f + i * 0.05f, 0.012f + i * 0.022f, 0.01f * i), new Vector3(0.045f, 0.02f, 0.42f), i == 1 ? b : a, new Vector3(0, -8 + i * 7, 0), 0.004f);
                    ModelBuilder.Box(t, "Nailhead", new Vector3(0, 0.068f, 0.15f), new Vector3(0.01f, 0.004f, 0.01f), new Color(0.6f, 0.6f, 0.62f), default, 0.002f, 0f);
                    break;
                case ItemShape.Nails:
                    ModelBuilder.Box(t, "Bag", new Vector3(0, 0.025f, 0), new Vector3(0.1f, 0.05f, 0.07f), new Color(0.82f, 0.74f, 0.55f), default, 0.015f);
                    for (int i = 0; i < 5; i++)
                        ModelBuilder.Cyl(t, "Nail", new Vector3(-0.04f + i * 0.02f, 0.03f, 0.05f + (i % 2) * 0.012f), 0.0035f, 0.07f, a, new Vector3(90, i * 17f, 0), 1f, 0.7f);
                    break;
                case ItemShape.Powder:
                    ModelBuilder.Cyl(t, "Tin", new Vector3(0, 0.045f, 0), 0.04f, 0.09f, a, default, 1f, 0.3f);
                    ModelBuilder.Cyl(t, "Label", new Vector3(0, 0.045f, 0), 0.0415f, 0.04f, b);
                    ModelBuilder.Cyl(t, "Lid", new Vector3(0, 0.093f, 0), 0.042f, 0.008f, new Color(0.15f, 0.15f, 0.15f));
                    break;
                case ItemShape.Kit:
                    ModelBuilder.Box(t, "Crate", new Vector3(0, 0.09f, 0), new Vector3(0.42f, 0.18f, 0.3f), a, default, 0.012f);
                    ModelBuilder.Box(t, "Slat", new Vector3(0, 0.12f, 0.152f), new Vector3(0.43f, 0.04f, 0.01f), a * 0.8f, default, 0.004f);
                    ModelBuilder.Box(t, "Strap", new Vector3(0.12f, 0.09f, 0), new Vector3(0.03f, 0.185f, 0.305f), b, default, 0.004f);
                    ModelBuilder.Box(t, "Saw", new Vector3(-0.05f, 0.186f, 0), new Vector3(0.22f, 0.006f, 0.07f), new Color(0.7f, 0.7f, 0.72f), new Vector3(0, 20, 0), 0.002f, 0.6f);
                    break;
                // rework 2 survival items: blueprints and notes, camp badges, the sleeping bag
                case ItemShape.Paper:
                    ModelBuilder.Box(t, "Sheet", new Vector3(0, 0.003f, 0), new Vector3(0.21f, 0.004f, 0.28f), a, new Vector3(0, 8, 0), 0.001f, 0f);
                    ModelBuilder.Box(t, "Fold", new Vector3(0.02f, 0.008f, -0.06f), new Vector3(0.19f, 0.004f, 0.12f), b, new Vector3(4, -6, 0), 0.001f, 0f);
                    break;
                case ItemShape.Badge:
                    ModelBuilder.Cyl(t, "Enamel", new Vector3(0, 0.004f, 0), 0.022f, 0.006f, a, default, 1f, 0.7f);
                    ModelBuilder.Cyl(t, "Rim", new Vector3(0, 0.002f, 0), 0.025f, 0.004f, b, default, 1f, 0.8f);
                    break;
                case ItemShape.Roll:
                    ModelBuilder.Cyl(t, "Bag", new Vector3(0, 0.11f, 0), 0.11f, 0.42f, a, new Vector3(0, 0, 90));
                    ModelBuilder.Cyl(t, "Strap", new Vector3(0.1f, 0.11f, 0), 0.114f, 0.03f, b, new Vector3(0, 0, 90));
                    ModelBuilder.Cyl(t, "Strap", new Vector3(-0.1f, 0.11f, 0), 0.114f, 0.03f, b, new Vector3(0, 0, 90));
                    break;
                default:
                    ModelBuilder.Box(t, "Box", new Vector3(0, 0.06f, 0), new Vector3(0.14f, 0.12f, 0.1f), a);
                    ModelBuilder.Box(t, "Label", new Vector3(0, 0.07f, 0.051f), new Vector3(0.09f, 0.06f, 0.004f), b);
                    break;
            }
            float s = def ? def.visualScale : 1f;
            // slightly oversized so loot is easy to spot
            root.transform.localScale = Vector3.one * 1.25f * s;
            return root;
        }
    }
}
