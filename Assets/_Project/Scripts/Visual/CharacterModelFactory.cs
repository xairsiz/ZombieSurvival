using UnityEngine;

namespace ZS
{
    // new types go at the end (prefabs store the number)
    public enum ZombieVariant { Walker, Runner, Brute, Soldier, Police, Firefighter, Crawler, Blind, Giant, Hound }

    /// <summary>
    /// Builds chunky, cartoon-proportioned characters out of rounded parts.
    /// Zombies get rotten skin, torn bloody clothes, exposed ribs, open jaws and the odd missing arm.
    /// The baked prefabs in Assets/_Project/Prefabs/Zombies come from here.
    /// </summary>
    public static class CharacterModelFactory
    {
        static readonly Color[] ZombieSkins =
        {
            new Color(0.55f, 0.6f, 0.5f), new Color(0.62f, 0.62f, 0.57f), new Color(0.55f, 0.52f, 0.55f),
            new Color(0.64f, 0.63f, 0.48f), new Color(0.46f, 0.5f, 0.42f), new Color(0.6f, 0.56f, 0.5f)
        };
        static readonly Color[] Shirts =
        {
            new Color(0.62f, 0.3f, 0.26f), new Color(0.3f, 0.4f, 0.55f), new Color(0.78f, 0.74f, 0.62f), new Color(0.36f, 0.48f, 0.36f),
            new Color(0.72f, 0.6f, 0.3f), new Color(0.47f, 0.38f, 0.52f), new Color(0.8f, 0.79f, 0.76f), new Color(0.28f, 0.28f, 0.3f),
            new Color(0.25f, 0.5f, 0.52f), new Color(0.55f, 0.2f, 0.2f)
        };
        static readonly Color[] Pants =
        {
            new Color(0.24f, 0.3f, 0.44f), new Color(0.5f, 0.44f, 0.32f), new Color(0.19f, 0.19f, 0.21f), new Color(0.34f, 0.26f, 0.2f), new Color(0.3f, 0.35f, 0.32f)
        };
        static readonly Color[] Hair = { new Color(0.18f, 0.14f, 0.1f), new Color(0.38f, 0.26f, 0.14f), new Color(0.55f, 0.5f, 0.42f), new Color(0.1f, 0.1f, 0.1f), new Color(0.5f, 0.28f, 0.15f), new Color(0.7f, 0.68f, 0.62f) };
        static readonly Color Blood = new Color(0.36f, 0.05f, 0.05f);
        static readonly Color FreshBlood = new Color(0.55f, 0.07f, 0.06f);
        static readonly Color Gore = new Color(0.45f, 0.12f, 0.12f);
        static readonly Color Bone = new Color(0.86f, 0.82f, 0.7f);
        static readonly Color Olive = new Color(0.33f, 0.37f, 0.24f);
        static readonly Color DarkOlive = new Color(0.24f, 0.27f, 0.18f);
        static readonly Color Navy = new Color(0.14f, 0.16f, 0.24f);
        static readonly Color HiVis = new Color(0.82f, 0.88f, 0.2f);
        static readonly Color Reflective = new Color(0.82f, 0.84f, 0.84f);

        public enum Outfit { TShirt, LongSleeve, Hoodie, HiVis, Suit, Gown, Shirtless, Police, Firefighter, Soldier, Casual }

        static T Pick<T>(System.Random r, T[] arr) => arr[r.Next(arr.Length)];
        static float F(System.Random r, float a, float b) => a + (float)r.NextDouble() * (b - a);
        static bool Chance(System.Random r, double p) => r.NextDouble() < p;

        /// <summary>Dirties a clothing color: desaturated and pushed toward grime.</summary>
        static Color Grime(Color c, float amount = 0.25f)
        {
            float g = c.grayscale;
            var d = Color.Lerp(c, new Color(g, g, g), 0.25f);
            return Color.Lerp(d, new Color(0.3f, 0.27f, 0.22f), amount);
        }

        public struct Look
        {
            public Color skin, shirt, pants, shoes, hair, eyes;
            public Outfit outfit;
            public bool hasHair, helmet, zombie, missingArm, rotten;
            public float width, scale;
        }

        public static CharacterRig BuildZombie(Transform parent, ZombieVariant v, int seed)
        {
            var r = new System.Random(seed);
            var look = new Look
            {
                skin = Pick(r, ZombieSkins),
                shirt = Grime(Pick(r, Shirts), F(r, 0.15f, 0.4f)),
                pants = Grime(Pick(r, Pants), F(r, 0.1f, 0.3f)),
                shoes = new Color(0.14f, 0.12f, 0.11f),
                hair = Pick(r, Hair),
                eyes = new Color(1f, 0.85f, 0.45f),
                hasHair = Chance(r, 0.65),
                zombie = true,
                rotten = Chance(r, 0.4),
                missingArm = Chance(r, 0.12),
                width = 1f,
                scale = F(r, 0.95f, 1.04f)
            };
            var outfits = new[] { Outfit.TShirt, Outfit.TShirt, Outfit.LongSleeve, Outfit.Hoodie, Outfit.HiVis, Outfit.Suit, Outfit.Gown, Outfit.Casual, Outfit.Casual };
            look.outfit = Pick(r, outfits);
            switch (v)
            {
                case ZombieVariant.Runner:
                    look.width = 0.86f; look.scale = 0.96f; look.eyes = new Color(1f, 0.45f, 0.25f);
                    look.outfit = Chance(r, 0.5) ? Outfit.TShirt : Outfit.Hoodie;
                    break;
                case ZombieVariant.Brute:
                    look.width = 1.4f; look.scale = 1.22f; look.skin = look.skin * 0.9f; look.skin.a = 1f;
                    look.outfit = Chance(r, 0.6) ? Outfit.Shirtless : Outfit.HiVis; look.missingArm = false;
                    break;
                case ZombieVariant.Soldier:
                    look.outfit = Outfit.Soldier; look.shirt = Olive; look.pants = DarkOlive; look.helmet = true; look.hasHair = false;
                    break;
                case ZombieVariant.Police:
                    look.outfit = Outfit.Police; look.shirt = Navy; look.pants = new Color(0.12f, 0.12f, 0.14f); look.hasHair = Chance(r, 0.5);
                    break;
                case ZombieVariant.Firefighter:
                    look.outfit = Outfit.Firefighter; look.shirt = new Color(0.42f, 0.36f, 0.22f); look.pants = new Color(0.4f, 0.34f, 0.21f); look.helmet = true; look.hasHair = false;
                    break;
            }
            if (look.outfit == Outfit.Gown) { look.shirt = Grime(new Color(0.62f, 0.75f, 0.8f), 0.2f); look.pants = look.skin; }
            if (look.outfit == Outfit.Suit) { look.shirt = Grime(new Color(0.18f, 0.18f, 0.22f), 0.1f); look.pants = look.shirt; }
            return Build(parent, look, r);
        }

        public static CharacterRig BuildSurvivor(Transform parent, int seed)
        {
            var r = new System.Random(seed);
            var look = new Look
            {
                skin = new Color(0.94f, 0.76f, 0.6f),
                shirt = Pick(r, Shirts),
                pants = Pick(r, Pants),
                shoes = new Color(0.25f, 0.18f, 0.13f),
                hair = Pick(r, Hair),
                eyes = new Color(0.12f, 0.1f, 0.1f),
                outfit = Outfit.Casual,
                hasHair = true,
                width = 1f,
                scale = 1f
            };
            return Build(parent, look, r);
        }

        static CharacterRig Build(Transform parent, Look l, System.Random r)
        {
            var root = new GameObject("Model");
            root.transform.SetParent(parent, false);
            var rig = root.AddComponent<CharacterRig>();
            var t = root.transform;
            float w = l.width;
            bool z = l.zombie;

            rig.body = ModelBuilder.Node(t, "Body", new Vector3(0, 0.9f, 0)).transform;
            rig.hips = rig.body;
            ModelBuilder.Box(rig.body, "Pelvis", new Vector3(0, 0.02f, 0), new Vector3(0.36f * w, 0.2f, 0.24f * Mathf.Sqrt(w)), l.pants, default, 0.07f);
            if (l.outfit == Outfit.Gown)
                ModelBuilder.Box(rig.body, "GownSkirt", new Vector3(0, -0.12f, 0), new Vector3(0.42f * w, 0.36f, 0.28f), l.shirt, default, 0.06f);

            rig.legL = Leg(rig.body, "LegL", -0.105f * w, l, r, true);
            rig.legR = Leg(rig.body, "LegR", 0.105f * w, l, r, false);

            rig.torso = ModelBuilder.Node(rig.body, "Torso", new Vector3(0, 0.06f, 0)).transform;
            var chest = new Vector3(0.44f * w, 0.56f, 0.27f * Mathf.Sqrt(w));
            Torso(rig.torso, chest, l, r);

            // ---------------- head
            rig.head = ModelBuilder.Node(rig.torso, "Head", new Vector3(0, 0.6f, 0)).transform;
            Head(rig.head, l, r);

            // ---------------- arms
            bool leftMissing = l.missingArm && Chance(r, 0.5);
            rig.armL = Arm(rig.torso, "ArmL", -(chest.x * 0.5f + 0.05f), l, w, r, l.missingArm && leftMissing);
            rig.armR = Arm(rig.torso, "ArmR", chest.x * 0.5f + 0.05f, l, w, r, l.missingArm && !leftMissing);

            root.transform.localScale = Vector3.one * l.scale;
            rig.height = 1.95f * l.scale;
            return rig;
        }

        // ------------------------------------------------------------------ torso / clothes
        static void Torso(Transform torso, Vector3 chest, Look l, System.Random r)
        {
            bool z = l.zombie;
            bool shirtless = l.outfit == Outfit.Shirtless;
            var top = shirtless ? l.skin : l.shirt;
            ModelBuilder.Box(torso, "Chest", new Vector3(0, 0.27f, 0), chest, top, default, 0.11f);
            float front = chest.z * 0.5f;

            switch (l.outfit)
            {
                case Outfit.HiVis:
                    ModelBuilder.Box(torso, "Vest", new Vector3(0, 0.3f, 0), chest + new Vector3(0.03f, -0.12f, 0.04f), Grime(HiVis, 0.25f), default, 0.08f);
                    ModelBuilder.Box(torso, "Stripe", new Vector3(0, 0.2f, 0), chest + new Vector3(0.04f, -0.5f, 0.05f), Reflective, default, 0.02f);
                    break;
                case Outfit.Suit:
                    ModelBuilder.Box(torso, "ShirtFront", new Vector3(0, 0.36f, front + 0.005f), new Vector3(0.12f, 0.32f, 0.02f), new Color(0.82f, 0.8f, 0.76f), default, 0.01f);
                    ModelBuilder.Box(torso, "Tie", new Vector3(0, 0.33f, front + 0.02f), new Vector3(0.05f, 0.26f, 0.02f), new Color(0.5f, 0.12f, 0.12f), default, 0.01f);
                    break;
                case Outfit.Hoodie:
                    ModelBuilder.Sphere(torso, "Hood", new Vector3(0, 0.6f, -0.13f), new Vector3(0.36f, 0.22f, 0.2f), l.shirt * 0.9f);
                    ModelBuilder.Box(torso, "Pocket", new Vector3(0, 0.12f, front + 0.01f), new Vector3(0.24f, 0.12f, 0.03f), l.shirt * 0.9f, default, 0.02f);
                    break;
                case Outfit.Police:
                    ModelBuilder.Box(torso, "StabVest", new Vector3(0, 0.3f, 0), chest + new Vector3(0.04f, -0.14f, 0.05f), Grime(HiVis, 0.3f), default, 0.08f);
                    ModelBuilder.Box(torso, "Badge", new Vector3(-0.1f, 0.42f, front + 0.04f), new Vector3(0.06f, 0.05f, 0.01f), new Color(0.75f, 0.75f, 0.78f), default, 0.005f, 1f, 0.6f);
                    ModelBuilder.Box(torso, "Radio", new Vector3(0.12f, 0.44f, front + 0.04f), new Vector3(0.05f, 0.09f, 0.03f), new Color(0.1f, 0.1f, 0.1f), default, 0.01f);
                    break;
                case Outfit.Firefighter:
                    foreach (var y in new[] { 0.1f, 0.38f })
                        ModelBuilder.Box(torso, "Band", new Vector3(0, y, 0), chest + new Vector3(0.02f, -0.5f, 0.02f), Reflective, default, 0.02f);
                    ModelBuilder.Box(torso, "Collar", new Vector3(0, 0.56f, 0), new Vector3(0.36f, 0.08f, 0.24f), l.shirt * 0.8f, default, 0.03f);
                    break;
                case Outfit.Soldier:
                    ModelBuilder.Box(torso, "Vest", new Vector3(0, 0.3f, 0), chest + new Vector3(0.05f, -0.14f, 0.06f), DarkOlive, default, 0.08f);
                    ModelBuilder.Box(torso, "Pouch", new Vector3(0.09f, 0.2f, front + 0.05f), new Vector3(0.1f, 0.1f, 0.05f), Olive, default, 0.02f);
                    ModelBuilder.Box(torso, "Pouch", new Vector3(-0.09f, 0.2f, front + 0.05f), new Vector3(0.1f, 0.1f, 0.05f), Olive, default, 0.02f);
                    break;
            }
            if (!z) return;

            // torn shirt: skin showing through, sometimes ribs
            if (!shirtless && Chance(r, 0.75))
            {
                float tx = F(r, -0.1f, 0.1f), ty = F(r, 0.12f, 0.3f);
                ModelBuilder.Box(torso, "Tear", new Vector3(tx, ty, front + 0.006f), new Vector3(F(r, 0.12f, 0.2f), F(r, 0.12f, 0.22f), 0.02f), l.skin * 0.95f, new Vector3(0, 0, F(r, -25f, 25f)), 0.02f, 0f);
                if (Chance(r, 0.5))
                {
                    ModelBuilder.Box(torso, "Wound", new Vector3(tx, ty, front + 0.014f), new Vector3(0.12f, 0.1f, 0.015f), Gore, default, 0.03f, 0f);
                    for (int i = 0; i < 3; i++)
                        ModelBuilder.Box(torso, "Rib", new Vector3(tx, ty + 0.035f - i * 0.03f, front + 0.024f), new Vector3(0.1f, 0.012f, 0.012f), Bone, new Vector3(0, 0, 8f), 0.005f, 0.5f);
                }
            }
            if (shirtless)
            {
                // bloated, bruised and scarred
                ModelBuilder.Sphere(torso, "Belly", new Vector3(0, 0.15f, front - 0.02f), new Vector3(0.36f, 0.3f, 0.16f), l.skin * 0.96f);
                for (int i = 0; i < 3; i++)
                    ModelBuilder.Box(torso, "Scar", new Vector3(F(r, -0.15f, 0.15f), F(r, 0.2f, 0.45f), front + 0.003f), new Vector3(F(r, 0.06f, 0.14f), 0.015f, 0.01f), Blood, new Vector3(0, 0, F(r, -40f, 40f)), 0.004f, 0f);
            }
            // blood splashes and dirt
            int stains = 3 + r.Next(4);
            for (int i = 0; i < stains; i++)
            {
                float x = F(r, -chest.x * 0.38f, chest.x * 0.38f);
                float y = F(r, 0.05f, 0.48f);
                float s = F(r, 0.05f, 0.14f);
                ModelBuilder.Sphere(torso, "Stain", new Vector3(x, y, front - 0.004f), new Vector3(s, s * F(r, 0.6f, 1.6f), 0.025f), Chance(r, 0.6) ? Blood : FreshBlood, default, 0f);
            }
            // blood running down from the mouth
            ModelBuilder.Box(torso, "Drip", new Vector3(F(r, -0.04f, 0.04f), 0.47f, front + 0.004f), new Vector3(0.06f, 0.18f, 0.015f), FreshBlood, default, 0.015f, 0f);
            ModelBuilder.Sphere(torso, "BackStain", new Vector3(F(r, -0.1f, 0.1f), F(r, 0.15f, 0.4f), -front + 0.004f), new Vector3(0.14f, 0.18f, 0.025f), Blood, default, 0f);
        }

        // ------------------------------------------------------------------ head
        static void Head(Transform head, Look l, System.Random r)
        {
            bool z = l.zombie;
            ModelBuilder.Cyl(head, "Neck", new Vector3(0, -0.02f, 0), 0.07f, 0.1f, l.skin);
            ModelBuilder.Sphere(head, "Skull", new Vector3(0, 0.2f, 0), new Vector3(0.4f, 0.42f, 0.4f), l.skin);
            ModelBuilder.Sphere(head, "Nose", new Vector3(0, 0.18f, 0.195f), new Vector3(0.06f, 0.07f, 0.06f), l.skin * 0.9f);
            ModelBuilder.Sphere(head, "EarL", new Vector3(-0.2f, 0.2f, 0), new Vector3(0.05f, 0.09f, 0.07f), l.skin * 0.92f);
            ModelBuilder.Sphere(head, "EarR", new Vector3(0.2f, 0.2f, 0), new Vector3(0.05f, 0.09f, 0.07f), l.skin * 0.92f);
            if (z)
            {
                // sunken dark sockets with small glowing pupils
                var socket = new Color(0.14f, 0.1f, 0.1f);
                ModelBuilder.Sphere(head, "SocketL", new Vector3(-0.08f, 0.235f, 0.165f), new Vector3(0.095f, 0.085f, 0.05f), socket, default, 0f);
                ModelBuilder.Sphere(head, "SocketR", new Vector3(0.08f, 0.235f, 0.165f), new Vector3(0.095f, 0.085f, 0.05f), socket, default, 0f);
                float ps = l.outfit == Outfit.Shirtless ? 0.03f : 0.035f;
                ModelBuilder.Glow(head, "EyeL", new Vector3(-0.08f, 0.235f, 0.19f), Vector3.one * ps, l.eyes);
                ModelBuilder.Glow(head, "EyeR", new Vector3(0.08f, 0.235f, 0.19f), Vector3.one * ps, l.eyes);
                ModelBuilder.Box(head, "BrowL", new Vector3(-0.08f, 0.29f, 0.178f), new Vector3(0.09f, 0.02f, 0.02f), l.skin * 0.55f, new Vector3(0, 0, -16f), 0.006f, 0f);
                ModelBuilder.Box(head, "BrowR", new Vector3(0.08f, 0.29f, 0.178f), new Vector3(0.09f, 0.02f, 0.02f), l.skin * 0.55f, new Vector3(0, 0, 16f), 0.006f, 0f);
                // hanging jaw with teeth
                var mouth = new Color(0.16f, 0.05f, 0.05f);
                float tilt = F(r, -10f, 10f);
                ModelBuilder.Box(head, "Mouth", new Vector3(0, 0.09f, 0.172f), new Vector3(0.15f, F(r, 0.06f, 0.09f), 0.04f), mouth, new Vector3(0, 0, tilt), 0.015f, 0.5f);
                for (int i = 0; i < 4; i++)
                    ModelBuilder.Box(head, "Tooth", new Vector3(-0.045f + i * 0.03f, 0.115f, 0.19f), new Vector3(0.018f, 0.022f, 0.01f), Bone * 0.95f, new Vector3(0, 0, tilt), 0.003f, 0f);
                // head wound / rot
                if (Chance(r, 0.55))
                    ModelBuilder.Sphere(head, "HeadWound", new Vector3(F(r, -0.12f, 0.12f), F(r, 0.28f, 0.36f), F(r, 0.05f, 0.15f)), new Vector3(0.09f, 0.06f, 0.05f), Gore, default, 0f);
                if (l.rotten)
                    ModelBuilder.Sphere(head, "Rot", new Vector3(F(r, -0.14f, 0.14f), F(r, 0.1f, 0.2f), 0.16f), new Vector3(0.08f, 0.07f, 0.04f), l.skin * 0.7f, default, 0f);
            }
            else
            {
                ModelBuilder.Glow(head, "EyeL", new Vector3(-0.08f, 0.235f, 0.17f), new Vector3(0.07f, 0.075f, 0.04f), l.eyes);
                ModelBuilder.Glow(head, "EyeR", new Vector3(0.08f, 0.235f, 0.17f), new Vector3(0.07f, 0.075f, 0.04f), l.eyes);
            }

            switch (l.outfit)
            {
                case Outfit.Soldier:
                    ModelBuilder.Sphere(head, "Helmet", new Vector3(0, 0.3f, -0.01f), new Vector3(0.47f, 0.32f, 0.48f), Olive);
                    ModelBuilder.Box(head, "HelmetRim", new Vector3(0, 0.26f, 0), new Vector3(0.48f, 0.03f, 0.5f), DarkOlive, default, 0.012f);
                    break;
                case Outfit.Firefighter:
                    ModelBuilder.Sphere(head, "Helmet", new Vector3(0, 0.31f, -0.02f), new Vector3(0.46f, 0.3f, 0.5f), Grime(new Color(0.9f, 0.75f, 0.15f), 0.2f));
                    ModelBuilder.Box(head, "Brim", new Vector3(0, 0.25f, -0.06f), new Vector3(0.5f, 0.03f, 0.6f), Grime(new Color(0.9f, 0.75f, 0.15f), 0.3f), default, 0.012f);
                    break;
                case Outfit.Police:
                    if (Chance(r, 0.6))
                    {
                        ModelBuilder.Cyl(head, "Cap", new Vector3(0, 0.37f, 0), 0.21f, 0.1f, new Color(0.1f, 0.1f, 0.12f));
                        ModelBuilder.Box(head, "Peak", new Vector3(0, 0.33f, 0.17f), new Vector3(0.3f, 0.02f, 0.12f), new Color(0.06f, 0.06f, 0.07f), default, 0.008f);
                        ModelBuilder.Box(head, "CapBand", new Vector3(0, 0.345f, 0), new Vector3(0.43f, 0.035f, 0.43f), new Color(0.85f, 0.85f, 0.85f), default, 0.01f);
                    }
                    else if (l.hasHair) ModelBuilder.Sphere(head, "Hair", new Vector3(0, 0.29f, -0.025f), new Vector3(0.42f, 0.3f, 0.42f), l.hair);
                    break;
                default:
                    if (l.hasHair)
                    {
                        if (z && Chance(r, 0.35))
                        {
                            // patchy, half pulled out
                            ModelBuilder.Sphere(head, "Hair", new Vector3(F(r, -0.06f, 0.06f), 0.3f, -0.05f), new Vector3(0.34f, 0.24f, 0.36f), l.hair);
                        }
                        else ModelBuilder.Sphere(head, "Hair", new Vector3(0, 0.29f, -0.025f), new Vector3(0.42f, 0.3f, 0.42f), l.hair);
                    }
                    break;
            }
        }

        // ------------------------------------------------------------------ limbs
        static Transform Leg(Transform body, string name, float x, Look l, System.Random r, bool left)
        {
            var leg = ModelBuilder.Node(body, name, new Vector3(x, -0.02f, 0)).transform;
            ModelBuilder.Capsule(leg, "Thigh", new Vector3(0, -0.42f, 0), 0.088f * Mathf.Sqrt(l.width), 0.84f, l.pants);
            if (l.zombie && Chance(r, 0.45))
            {
                // ripped knee
                ModelBuilder.Box(leg, "Rip", new Vector3(0, -0.46f, 0.07f), new Vector3(0.1f, F(r, 0.06f, 0.12f), 0.04f), l.skin * 0.9f, default, 0.02f, 0f);
                ModelBuilder.Box(leg, "Scrape", new Vector3(0, -0.47f, 0.085f), new Vector3(0.06f, 0.04f, 0.02f), Blood, default, 0.01f, 0f);
            }
            if (l.zombie && Chance(r, 0.35))
                ModelBuilder.Box(leg, "LegBlood", new Vector3(0, F(r, -0.25f, -0.7f), 0.08f), new Vector3(0.09f, F(r, 0.1f, 0.25f), 0.02f), Blood, default, 0.02f, 0f);
            bool barefoot = l.zombie && Chance(r, 0.12);
            ModelBuilder.Box(leg, "Shoe", new Vector3(0, -0.85f, 0.035f), new Vector3(0.13f, 0.08f, 0.24f), barefoot ? l.skin * 0.85f : l.shoes, default, 0.035f);
            return leg;
        }

        static Transform Arm(Transform torso, string name, float x, Look l, float w, System.Random r, bool missing)
        {
            var arm = ModelBuilder.Node(torso, name, new Vector3(x, 0.5f, 0)).transform;
            float thick = Mathf.Sqrt(w);
            bool shortSleeve = l.outfit == Outfit.TShirt || l.outfit == Outfit.Shirtless || l.outfit == Outfit.Gown;
            if (l.outfit != Outfit.Shirtless)
                ModelBuilder.Capsule(arm, "Sleeve", new Vector3(0, shortSleeve ? -0.09f : -0.2f, 0), 0.08f * thick, shortSleeve ? 0.22f : 0.44f, l.shirt);
            ModelBuilder.Capsule(arm, "Upper", new Vector3(0, -0.15f, 0), 0.07f * thick, 0.32f, l.skin);
            if (missing)
            {
                // bloody stump at the elbow
                ModelBuilder.Sphere(arm, "Stump", new Vector3(0, -0.32f, 0), new Vector3(0.12f, 0.08f, 0.12f) * thick, Gore);
                ModelBuilder.Sphere(arm, "Bone", new Vector3(0, -0.36f, 0), new Vector3(0.035f, 0.06f, 0.035f), Bone);
                return arm;
            }
            if (!shortSleeve && l.outfit != Outfit.Shirtless)
                ModelBuilder.Capsule(arm, "LowerSleeve", new Vector3(0, -0.38f, 0), 0.068f * thick, 0.24f, l.shirt * 0.95f);
            ModelBuilder.Capsule(arm, "Forearm", new Vector3(0, -0.4f, 0), 0.064f * thick, 0.34f, l.skin);
            ModelBuilder.Sphere(arm, "Hand", new Vector3(0, -0.6f, 0), new Vector3(0.12f, 0.13f, 0.12f) * thick, l.skin);
            if (l.zombie)
            {
                // bony fingers and blood on the hands
                for (int i = 0; i < 3; i++)
                    ModelBuilder.Capsule(arm, "Finger", new Vector3(-0.03f + i * 0.03f, -0.68f, 0.02f), 0.012f, 0.07f, l.skin * 0.9f);
                if (Chance(r, 0.6)) ModelBuilder.Sphere(arm, "HandBlood", new Vector3(0, -0.6f, 0.04f), new Vector3(0.1f, 0.08f, 0.06f), FreshBlood, default, 0f);
            }
            return arm;
        }
    }
}
