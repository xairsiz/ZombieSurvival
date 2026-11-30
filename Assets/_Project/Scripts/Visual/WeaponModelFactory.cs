using UnityEngine;

namespace ZS
{
    /// <summary>
    /// Builds the placeholder weapon models out of rounded parts.
    /// Convention: origin = where the right hand grips, +Z = barrel direction, +Y = up.
    /// Melee weapons are built along +Y from the grip.
    /// </summary>
    public static class WeaponModelFactory
    {
        static readonly Color Gunmetal = new Color(0.22f, 0.23f, 0.25f);
        static readonly Color Black = new Color(0.12f, 0.12f, 0.13f);
        static readonly Color Polymer = new Color(0.17f, 0.17f, 0.18f);
        static readonly Color Steel = new Color(0.56f, 0.58f, 0.62f);
        static readonly Color Silver = new Color(0.8f, 0.81f, 0.84f);
        static readonly Color Wood = new Color(0.58f, 0.33f, 0.17f);
        static readonly Color LightWood = new Color(0.78f, 0.56f, 0.32f);
        static readonly Color GripBrown = new Color(0.38f, 0.22f, 0.12f);
        static readonly Color Bakelite = new Color(0.5f, 0.23f, 0.12f);
        static readonly Color Rubber = new Color(0.09f, 0.09f, 0.1f);
        static readonly Color RedPaint = new Color(0.62f, 0.13f, 0.11f);

        static GameObject B(Transform p, string n, float x, float y, float z, float sx, float sy, float sz, Color c, float ex = 0, float ey = 0, float ez = 0, float spec = 0.25f)
            => ModelBuilder.Box(p, n, new Vector3(x, y, z), new Vector3(sx, sy, sz), c, new Vector3(ex, ey, ez), -1f, 1f, spec);

        // cylinder along Z
        static GameObject CZ(Transform p, string n, float x, float y, float z, float r, float len, Color c, float spec = 0.3f)
            => ModelBuilder.Cyl(p, n, new Vector3(x, y, z), r, len, c, new Vector3(90, 0, 0), 1f, spec);

        // cylinder along Y
        static GameObject CY(Transform p, string n, float x, float y, float z, float r, float len, Color c, float spec = 0.1f, float ez = 0f)
            => ModelBuilder.Cyl(p, n, new Vector3(x, y, z), r, len, c, new Vector3(0, 0, ez), 1f, spec);

        static Transform N(Transform p, string n, float x, float y, float z, float ex = 0, float ey = 0, float ez = 0)
            => ModelBuilder.Node(p, n, new Vector3(x, y, z), new Vector3(ex, ey, ez)).transform;

        /// <summary>
        /// The weapon's model as the game shows it: its prefab in Prefabs/Weapons (the imported CC0 model, editable
        /// in the editor) when there is one, otherwise the procedural placeholder. Mods from the stack are fitted.
        /// </summary>
        public static WeaponModel Create(WeaponDefinition def, ItemStack stack = null)
        {
            var prefab = def && def.modelPrefab ? def.modelPrefab.GetComponent<WeaponModel>() : null;
            if (!prefab) return Build(def, stack);
            var m = Object.Instantiate(prefab);
            m.name = prefab.name;
            m.CacheRest();
            ApplyMods(m, stack);
            return m;
        }

        /// <summary>
        /// The weapon in the player's hands: the animated arms-and-gun viewmodel when the weapon has one (ART001,
        /// WPN003), otherwise the same model as on the ground with the procedural arms.
        /// </summary>
        public static WeaponModel CreateView(WeaponDefinition def, ItemStack stack = null)
        {
            var vm = def && def.viewModelPrefab ? def.viewModelPrefab.GetComponent<WeaponModel>() : null;
            if (!vm) return Create(def, stack);
            var m = Object.Instantiate(vm);
            m.name = vm.name;
            m.CacheRest();
            ApplyMods(m, stack);
            return m;
        }

        public static WeaponModel Build(WeaponDefinition def, ItemStack stack = null)
        {
            var kind = def ? def.model : WeaponModelKind.Fists;
            var root = new GameObject(def ? def.displayName : "Fists");
            var m = root.AddComponent<WeaponModel>();
            m.kind = kind;
            var t = root.transform;
            switch (kind)
            {
                case WeaponModelKind.Glock: BuildGlock(t, m); break;
                case WeaponModelKind.Revolver: BuildRevolver(t, m); break;
                case WeaponModelKind.Deagle: BuildDeagle(t, m); break;
                case WeaponModelKind.Uzi: BuildUzi(t, m); break;
                case WeaponModelKind.AK47: BuildAK(t, m); break;
                case WeaponModelKind.PumpShotgun: BuildShotgun(t, m); break;
                case WeaponModelKind.BaseballBat: BuildBat(t, m); break;
                case WeaponModelKind.Wrench: BuildWrench(t, m); break;
                case WeaponModelKind.Crowbar: BuildCrowbar(t, m); break;
                case WeaponModelKind.Machete: BuildMachete(t, m); break;
                case WeaponModelKind.Flashlight: BuildFlashlight(t, m); break;
                default:
                    m.hipOffset = new Vector3(0f, -0.25f, 0.4f);
                    m.oneHanded = false;
                    break;
            }
            m.attachments = N(t, "Attachments", 0, 0, 0);
            m.CacheRest();
            if (stack != null) ApplyMods(m, stack);
            return m;
        }

        // ------------------------------------------------------------------ pistols
        static void BuildGlock(Transform t, WeaponModel m)
        {
            m.slide = N(t, "Slide", 0, 0.042f, 0.065f);
            B(m.slide, "SlideBody", 0, 0, 0, 0.028f, 0.032f, 0.19f, new Color(0.14f, 0.14f, 0.15f), spec: 0.35f);
            B(m.slide, "FrontSight", 0, 0.02f, 0.085f, 0.005f, 0.009f, 0.006f, Black);
            B(m.slide, "RearSight", 0, 0.02f, -0.08f, 0.02f, 0.009f, 0.006f, Black);
            B(t, "Frame", 0, 0.017f, 0.055f, 0.026f, 0.022f, 0.16f, Polymer);
            B(t, "Grip", 0, -0.04f, -0.012f, 0.026f, 0.1f, 0.042f, Polymer, 16);
            B(t, "TriggerGuard", 0, -0.006f, 0.045f, 0.01f, 0.024f, 0.04f, Polymer);
            m.mag = N(t, "Mag", 0, -0.035f, -0.012f, 16);
            B(m.mag, "BasePlate", 0, -0.055f, 0, 0.028f, 0.012f, 0.045f, Black);
            m.magBottom = new Vector3(0, -0.06f, 0);
            m.muzzle = N(t, "Muzzle", 0, 0.042f, 0.162f);
            m.sight = N(t, "Sight", 0, 0.068f, -0.015f);
            m.leftHand = N(t, "LeftHand", -0.026f, -0.04f, 0.01f);
            m.sightMount = N(t, "SightMount", 0, 0.058f, 0.04f);
            m.muzzleMount = N(t, "MuzzleMount", 0, 0.042f, 0.16f);
            m.hipOffset = new Vector3(0.14f, -0.16f, 0.38f);
            m.adsDistance = 0.42f;
        }

        static void BuildRevolver(Transform t, WeaponModel m)
        {
            B(t, "Frame", 0, 0.03f, 0.03f, 0.03f, 0.05f, 0.08f, Steel, spec: 0.6f);
            CZ(t, "Barrel", 0, 0.045f, 0.13f, 0.009f, 0.15f, Steel, 0.6f);
            B(t, "Rib", 0, 0.056f, 0.13f, 0.008f, 0.008f, 0.15f, Steel, spec: 0.6f);
            B(t, "Grip", 0, -0.035f, -0.03f, 0.03f, 0.1f, 0.04f, GripBrown, 18);
            B(t, "TriggerGuard", 0, -0.005f, 0.035f, 0.01f, 0.026f, 0.04f, Steel);
            B(t, "FrontSight", 0, 0.064f, 0.2f, 0.004f, 0.01f, 0.006f, Black);
            m.cylinder = N(t, "Cylinder", 0, 0.03f, 0.035f);
            CZ(m.cylinder, "Drum", 0, 0, 0, 0.02f, 0.04f, Gunmetal, 0.5f);
            m.muzzle = N(t, "Muzzle", 0, 0.045f, 0.21f);
            m.sight = N(t, "Sight", 0, 0.066f, -0.01f);
            m.leftHand = N(t, "LeftHand", -0.027f, -0.035f, 0.0f);
            m.sightMount = N(t, "SightMount", 0, 0.06f, 0.06f);
            m.muzzleMount = N(t, "MuzzleMount", 0, 0.045f, 0.205f);
            m.hipOffset = new Vector3(0.14f, -0.16f, 0.38f);
            m.adsDistance = 0.42f;
        }

        static void BuildDeagle(Transform t, WeaponModel m)
        {
            m.slide = N(t, "Slide", 0, 0.05f, 0.08f);
            B(m.slide, "SlideBody", 0, 0, 0, 0.036f, 0.042f, 0.25f, Silver, spec: 0.7f);
            B(m.slide, "TopRail", 0, 0.026f, 0.04f, 0.02f, 0.012f, 0.17f, Silver, spec: 0.7f);
            B(m.slide, "FrontSight", 0, 0.036f, 0.118f, 0.006f, 0.01f, 0.008f, Black);
            B(m.slide, "RearSight", 0, 0.03f, -0.11f, 0.024f, 0.01f, 0.008f, Black);
            B(t, "Frame", 0, 0.02f, 0.065f, 0.034f, 0.026f, 0.2f, Silver, spec: 0.6f);
            B(t, "Grip", 0, -0.048f, -0.015f, 0.034f, 0.115f, 0.05f, Rubber, 14);
            B(t, "Hammer", 0, 0.06f, -0.052f, 0.012f, 0.02f, 0.012f, Black, -20);
            B(t, "TriggerGuard", 0, -0.008f, 0.05f, 0.012f, 0.03f, 0.05f, Silver, spec: 0.6f);
            m.mag = N(t, "Mag", 0, -0.045f, -0.015f, 14);
            B(m.mag, "BasePlate", 0, -0.062f, 0, 0.034f, 0.012f, 0.05f, Black);
            m.magBottom = new Vector3(0, -0.068f, 0);
            m.muzzle = N(t, "Muzzle", 0, 0.05f, 0.207f);
            m.sight = N(t, "Sight", 0, 0.088f, -0.03f);
            m.leftHand = N(t, "LeftHand", -0.03f, -0.045f, 0.01f);
            m.sightMount = N(t, "SightMount", 0, 0.082f, 0.04f);
            m.muzzleMount = N(t, "MuzzleMount", 0, 0.05f, 0.205f);
            m.hipOffset = new Vector3(0.14f, -0.17f, 0.38f);
            m.adsDistance = 0.42f;
        }

        // ------------------------------------------------------------------ SMG / rifle / shotgun
        static void BuildUzi(Transform t, WeaponModel m)
        {
            B(t, "Receiver", 0, 0.045f, 0.06f, 0.05f, 0.065f, 0.24f, Gunmetal, spec: 0.25f);
            B(t, "TopCover", 0, 0.082f, 0.05f, 0.046f, 0.014f, 0.2f, Black);
            B(t, "Grip", 0, -0.045f, 0.0f, 0.036f, 0.11f, 0.05f, Polymer, 6);
            B(t, "TriggerGuard", 0, -0.004f, 0.04f, 0.012f, 0.026f, 0.05f, Gunmetal);
            CZ(t, "Barrel", 0, 0.04f, 0.2f, 0.01f, 0.07f, Steel);
            B(t, "Stock", 0, 0.03f, -0.1f, 0.044f, 0.035f, 0.11f, Black);
            B(t, "RearSight", 0, 0.098f, -0.02f, 0.022f, 0.016f, 0.008f, Black);
            B(t, "FrontSight", 0, 0.097f, 0.16f, 0.007f, 0.014f, 0.007f, Black);
            m.mag = N(t, "Mag", 0, -0.1f, 0.0f, 6);
            B(m.mag, "MagBody", 0, -0.04f, 0, 0.026f, 0.12f, 0.035f, Black);
            m.magBottom = new Vector3(0, -0.1f, 0);
            m.muzzle = N(t, "Muzzle", 0, 0.04f, 0.236f);
            m.sight = N(t, "Sight", 0, 0.104f, -0.02f);
            m.leftHand = N(t, "LeftHand", -0.005f, 0.005f, 0.14f);
            m.sightMount = N(t, "SightMount", 0, 0.09f, 0.05f);
            m.muzzleMount = N(t, "MuzzleMount", 0, 0.04f, 0.234f);
            m.hipOffset = new Vector3(0.15f, -0.18f, 0.36f);
            m.adsDistance = 0.34f;
        }

        static void BuildAK(Transform t, WeaponModel m)
        {
            B(t, "Receiver", 0, 0.03f, 0.11f, 0.048f, 0.065f, 0.34f, Gunmetal, spec: 0.25f);
            B(t, "DustCover", 0, 0.066f, 0.08f, 0.044f, 0.016f, 0.26f, new Color(0.18f, 0.19f, 0.2f));
            B(t, "LowerHandguard", 0, 0.022f, 0.38f, 0.054f, 0.05f, 0.2f, Wood, spec: 0.1f);
            B(t, "UpperHandguard", 0, 0.06f, 0.37f, 0.04f, 0.026f, 0.15f, Wood, spec: 0.1f);
            CZ(t, "GasTube", 0, 0.062f, 0.5f, 0.009f, 0.12f, Gunmetal);
            CZ(t, "Barrel", 0, 0.035f, 0.58f, 0.011f, 0.3f, Black);
            B(t, "FrontSight", 0, 0.068f, 0.68f, 0.016f, 0.04f, 0.02f, Black);
            CZ(t, "MuzzleBrake", 0, 0.035f, 0.735f, 0.013f, 0.03f, Black);
            B(t, "RearSight", 0, 0.08f, 0.24f, 0.022f, 0.014f, 0.03f, Black);
            B(t, "PistolGrip", 0, -0.045f, -0.005f, 0.034f, 0.1f, 0.046f, Wood, 18, spec: 0.1f);
            B(t, "TriggerGuard", 0, -0.006f, 0.05f, 0.01f, 0.024f, 0.06f, Gunmetal);
            B(t, "Stock", 0, 0.005f, -0.2f, 0.04f, 0.075f, 0.26f, Wood, -4, spec: 0.1f);
            B(t, "ButtPad", 0, -0.004f, -0.333f, 0.044f, 0.09f, 0.022f, Black, -4);
            m.mag = N(t, "Mag", 0, -0.005f, 0.17f);
            B(m.mag, "MagTop", 0, -0.04f, 0.0f, 0.03f, 0.085f, 0.064f, Bakelite, -8, spec: 0.15f);
            B(m.mag, "MagMid", 0, -0.11f, 0.022f, 0.03f, 0.07f, 0.06f, Bakelite, -20, spec: 0.15f);
            B(m.mag, "MagLow", 0, -0.168f, 0.055f, 0.03f, 0.06f, 0.056f, Bakelite, -32, spec: 0.15f);
            m.magBottom = new Vector3(0, -0.195f, 0.075f);
            m.muzzle = N(t, "Muzzle", 0, 0.035f, 0.755f);
            m.sight = N(t, "Sight", 0, 0.093f, 0.24f);
            m.leftHand = N(t, "LeftHand", 0, -0.01f, 0.38f);
            m.sightMount = N(t, "SightMount", 0, 0.076f, 0.12f);
            m.muzzleMount = N(t, "MuzzleMount", 0, 0.035f, 0.75f);
            m.hipOffset = new Vector3(0.16f, -0.2f, 0.3f);
            m.adsDistance = 0.22f;
        }

        static void BuildShotgun(Transform t, WeaponModel m)
        {
            B(t, "Receiver", 0, 0.03f, 0.08f, 0.05f, 0.066f, 0.22f, Black, spec: 0.25f);
            CZ(t, "Barrel", 0, 0.05f, 0.47f, 0.014f, 0.56f, Gunmetal, 0.35f);
            CZ(t, "MagTube", 0, 0.018f, 0.42f, 0.012f, 0.46f, new Color(0.17f, 0.18f, 0.2f));
            m.pump = N(t, "Pump", 0, 0.018f, 0.4f);
            B(m.pump, "Forend", 0, 0, 0, 0.048f, 0.044f, 0.17f, LightWood, spec: 0.1f);
            B(t, "Stock", 0, -0.005f, -0.19f, 0.044f, 0.085f, 0.3f, Wood, -7, spec: 0.1f);
            B(t, "Wrist", 0, -0.03f, -0.035f, 0.036f, 0.07f, 0.07f, Wood, 25, spec: 0.1f);
            B(t, "TriggerGuard", 0, -0.008f, 0.05f, 0.012f, 0.026f, 0.06f, Black);
            ModelBuilder.Sphere(t, "Bead", new Vector3(0, 0.068f, 0.74f), Vector3.one * 0.01f, Silver);
            m.muzzle = N(t, "Muzzle", 0, 0.05f, 0.755f);
            m.sight = N(t, "Sight", 0, 0.072f, 0.06f);
            m.leftHand = N(m.pump, "LeftHand", 0, -0.02f, 0);
            m.sightMount = N(t, "SightMount", 0, 0.064f, 0.08f);
            m.muzzleMount = N(t, "MuzzleMount", 0, 0.05f, 0.75f);
            m.hipOffset = new Vector3(0.16f, -0.2f, 0.32f);
            m.adsDistance = 0.26f;
        }

        // ------------------------------------------------------------------ melee (built along +Y)
        static void BuildBat(Transform t, WeaponModel m)
        {
            CY(t, "Knob", 0, -0.065f, 0, 0.025f, 0.02f, LightWood);
            CY(t, "GripTape", 0, 0.06f, 0, 0.018f, 0.24f, new Color(0.16f, 0.13f, 0.11f));
            CY(t, "Taper1", 0, 0.27f, 0, 0.021f, 0.18f, LightWood);
            CY(t, "Taper2", 0, 0.42f, 0, 0.028f, 0.14f, LightWood);
            ModelBuilder.Capsule(t, "Barrel", new Vector3(0, 0.66f, 0), 0.037f, 0.42f, LightWood);
            m.leftHand = N(t, "LeftHand", 0, -0.08f, 0);
            m.headMount = N(t, "HeadMount", 0, 0.66f, 0);
            m.gripMount = N(t, "GripMount", 0, 0.06f, 0);
            m.hipOffset = new Vector3(0.3f, -0.36f, 0.45f);
            m.hipEuler = new Vector3(20f, -10f, 15f);
        }

        static void BuildWrench(Transform t, WeaponModel m)
        {
            B(t, "Handle", 0, 0.12f, 0, 0.024f, 0.26f, 0.012f, Steel, spec: 0.6f);
            B(t, "Rubber", 0, 0.02f, 0, 0.03f, 0.15f, 0.018f, new Color(0.72f, 0.16f, 0.12f), spec: 0.05f);
            B(t, "Head", 0, 0.27f, 0, 0.064f, 0.05f, 0.017f, Steel, spec: 0.6f);
            B(t, "UpperJaw", 0.024f, 0.315f, 0, 0.022f, 0.05f, 0.017f, Steel, spec: 0.6f);
            B(t, "LowerJaw", -0.022f, 0.3f, 0, 0.016f, 0.03f, 0.017f, Steel, spec: 0.6f);
            ModelBuilder.Cyl(t, "Adjuster", new Vector3(0, 0.255f, 0), 0.009f, 0.05f, Gunmetal, new Vector3(0, 0, 90));
            m.oneHanded = true;
            m.headMount = N(t, "HeadMount", 0, 0.28f, 0);
            m.gripMount = N(t, "GripMount", 0, 0.02f, 0);
            m.hipOffset = new Vector3(0.28f, -0.32f, 0.45f);
            m.hipEuler = new Vector3(18f, -10f, 12f);
        }

        static void BuildCrowbar(Transform t, WeaponModel m)
        {
            CY(t, "Shaft", 0, 0.22f, 0, 0.012f, 0.6f, RedPaint, 0.2f);
            ModelBuilder.Cyl(t, "Bend", new Vector3(0.025f, 0.54f, 0), 0.012f, 0.08f, RedPaint, new Vector3(0, 0, -45f));
            B(t, "Claw", 0.06f, 0.565f, 0, 0.012f, 0.05f, 0.028f, Gunmetal, 0, 0, -100f);
            B(t, "Chisel", 0, -0.09f, 0.008f, 0.012f, 0.04f, 0.028f, Gunmetal, 22);
            m.oneHanded = true;
            m.headMount = N(t, "HeadMount", 0, 0.5f, 0);
            m.gripMount = N(t, "GripMount", 0, 0.0f, 0);
            m.hipOffset = new Vector3(0.28f, -0.32f, 0.45f);
            m.hipEuler = new Vector3(18f, -10f, 12f);
        }

        /// <summary>A hand torch, held like a club (built along +Y like the other melee weapons).</summary>
        static void BuildFlashlight(Transform t, WeaponModel m)
        {
            Torch(t, new Vector3(0, 0.02f, 0), Quaternion.identity, 1f);
            m.oneHanded = true;
            m.headMount = N(t, "HeadMount", 0, 0.2f, 0);
            m.gripMount = N(t, "GripMount", 0, 0.0f, 0);
            m.hipOffset = new Vector3(0.24f, -0.26f, 0.42f);
            m.hipEuler = new Vector3(72f, -8f, 6f);   // pointed forward, the way you hold a torch
        }

        /// <summary>The torch itself: body along +Y, lens at the top. Shared by the item and the weapon light.</summary>
        public static Transform Torch(Transform parent, Vector3 pos, Quaternion rot, float scale)
        {
            var n = N(parent, "Torch", pos.x, pos.y, pos.z);
            n.localRotation = rot;
            n.localScale = Vector3.one * scale;
            Color body = new Color(0.13f, 0.13f, 0.15f);
            CY(n, "Body", 0, 0.03f, 0, 0.017f, 0.15f, body, 0.35f);
            CY(n, "Grip", 0, 0.0f, 0, 0.019f, 0.07f, new Color(0.08f, 0.08f, 0.09f), 0.1f);
            CY(n, "Head", 0, 0.13f, 0, 0.027f, 0.05f, body, 0.4f);
            CY(n, "Bezel", 0, 0.158f, 0, 0.029f, 0.01f, Steel, 0.6f);
            ModelBuilder.Glow(n, "Lens", new Vector3(0, 0.164f, 0), new Vector3(0.046f, 0.004f, 0.046f), new Color(1f, 0.96f, 0.8f));
            B(n, "Switch", 0, 0.07f, 0.018f, 0.012f, 0.02f, 0.006f, RedPaint);
            return n;
        }

        static void BuildMachete(Transform t, WeaponModel m)
        {
            B(t, "Handle", 0, 0.02f, 0, 0.026f, 0.13f, 0.032f, Rubber);
            B(t, "Guard", 0, 0.095f, 0.004f, 0.034f, 0.012f, 0.046f, Gunmetal);
            B(t, "Blade", 0, 0.31f, 0.01f, 0.006f, 0.42f, 0.052f, Steel, spec: 0.9f);
            B(t, "Tip", 0, 0.525f, 0.0f, 0.006f, 0.06f, 0.036f, Steel, 32, spec: 0.9f);
            m.oneHanded = true;
            m.headMount = N(t, "HeadMount", 0, 0.35f, 0);
            m.gripMount = N(t, "GripMount", 0, 0.02f, 0);
            m.hipOffset = new Vector3(0.28f, -0.32f, 0.45f);
            m.hipEuler = new Vector3(18f, -12f, 12f);
        }

        // ------------------------------------------------------------------ attachments
        public static void ApplyMods(WeaponModel m, ItemStack stack)
        {
            if (!m || !m.attachments) return;
            for (int i = m.attachments.childCount - 1; i >= 0; i--)
            {
                var c = m.attachments.GetChild(i).gameObject;
                if (Application.isPlaying) Object.Destroy(c); else Object.DestroyImmediate(c);
            }
            if (m.muzzle) m.muzzle.localPosition = m.muzzleRest;
            if (m.sight) m.sight.localPosition = m.sightRest;
            if (m.nails) m.nails.gameObject.SetActive(false);
            if (stack == null) return;

            foreach (var mod in stack.mods)
            {
                if (!mod) continue;
                switch (mod.shape)
                {
                    case ItemShape.ModSight when m.sightMount:
                    {
                        var n = N(m.attachments, "RedDot", 0, 0, 0);
                        n.position = m.sightMount.position; n.rotation = m.sightMount.rotation;
                        B(n, "Base", 0, 0.004f, 0, 0.022f, 0.01f, 0.04f, Black);
                        B(n, "Housing", 0, 0.024f, 0, 0.03f, 0.032f, 0.036f, Black);
                        ModelBuilder.Glow(n, "Dot", new Vector3(0, 0.026f, 0.019f), Vector3.one * 0.005f, new Color(1f, 0.15f, 0.1f));
                        ModelBuilder.Glow(n, "Lens", new Vector3(0, 0.026f, 0.0185f), new Vector3(0.022f, 0.022f, 0.001f), new Color(0.35f, 0.55f, 0.6f));
                        if (m.sight) { m.sight.position = n.TransformPoint(new Vector3(0, 0.026f, 0)); }
                        break;
                    }
                    case ItemShape.ModSuppressor when m.muzzleMount:
                    {
                        var n = N(m.attachments, "Suppressor", 0, 0, 0);
                        n.position = m.muzzleMount.position; n.rotation = m.muzzleMount.rotation;
                        CZ(n, "Can", 0, 0, 0.08f, 0.018f, 0.16f, Black, 0.2f);
                        if (m.muzzle) m.muzzle.position = n.TransformPoint(new Vector3(0, 0, 0.165f));
                        break;
                    }
                    case ItemShape.ModMuzzle when m.muzzleMount:
                    {
                        var n = N(m.attachments, "Compensator", 0, 0, 0);
                        n.position = m.muzzleMount.position; n.rotation = m.muzzleMount.rotation;
                        CZ(n, "Comp", 0, 0, 0.025f, 0.015f, 0.05f, Gunmetal, 0.4f);
                        B(n, "Slot", 0, 0.012f, 0.03f, 0.008f, 0.008f, 0.02f, Black);
                        if (m.muzzle) m.muzzle.position = n.TransformPoint(new Vector3(0, 0, 0.055f));
                        break;
                    }
                    case ItemShape.ModMag when m.mag:
                    {
                        var n = N(m.mag, "ExtendedMag", 0, 0, 0);
                        n.localPosition = m.magBottom;
                        B(n, "Extension", 0, -0.03f, 0, 0.03f, 0.06f, 0.05f, new Color(0.2f, 0.2f, 0.22f));
                        n.SetParent(m.mag, true);
                        // keep it in the attachments list for cleanup by naming convention
                        n.name = "Attachment_ExtendedMag";
                        break;
                    }
                    case ItemShape.ModLight when m.muzzleMount:
                    {
                        // taped under the barrel, a little behind the muzzle
                        var n = N(m.attachments, "WeaponLight", 0, 0, 0);
                        n.position = m.muzzleMount.position; n.rotation = m.muzzleMount.rotation;
                        Torch(n, new Vector3(0, -0.035f, -0.2f), Quaternion.Euler(90f, 0f, 0f), 0.8f);
                        B(n, "Tape", 0, -0.02f, -0.13f, 0.05f, 0.06f, 0.025f, new Color(0.55f, 0.56f, 0.58f), spec: 0.05f);
                        B(n, "Tape", 0, -0.02f, -0.19f, 0.05f, 0.06f, 0.025f, new Color(0.55f, 0.56f, 0.58f), spec: 0.05f);
                        break;
                    }
                    case ItemShape.ModNails when m.nails:
                        m.nails.gameObject.SetActive(true);
                        break;
                    case ItemShape.ModNails when m.headMount:
                    {
                        var n = N(m.attachments, "Nails", 0, 0, 0);
                        n.position = m.headMount.position; n.rotation = m.headMount.rotation;
                        for (int i = 0; i < 10; i++)
                        {
                            float a = i * 137.5f;
                            float y = -0.12f + (i % 5) * 0.06f;
                            var dir = Quaternion.Euler(0, a, 0) * Vector3.forward;
                            var rot = Quaternion.LookRotation(dir) * Quaternion.Euler(90, 0, 0);
                            ModelBuilder.Cyl(n, "Nail", new Vector3(0, y, 0) + dir * 0.045f, 0.003f, 0.045f, Steel, rot.eulerAngles, 1f, 0.6f);
                        }
                        break;
                    }
                    case ItemShape.ModGrip when m.gripMount:
                    {
                        var n = N(m.attachments, "GripWrap", 0, 0, 0);
                        n.position = m.gripMount.position; n.rotation = m.gripMount.rotation;
                        ModelBuilder.Cyl(n, "Wrap", Vector3.zero, 0.022f, 0.13f, new Color(0.15f, 0.45f, 0.85f));
                        break;
                    }
                }
            }

            // remove old extended mag pieces that live under the mag transform
            if (m.mag)
            {
                bool want = stack.GetMod(ModSlot.Magazine) != null;
                int count = 0;
                for (int i = m.mag.childCount - 1; i >= 0; i--)
                {
                    var c = m.mag.GetChild(i);
                    if (c.name != "Attachment_ExtendedMag") continue;
                    count++;
                    if (!want || count > 1)
                    {
                        if (Application.isPlaying) Object.Destroy(c.gameObject); else Object.DestroyImmediate(c.gameObject);
                    }
                }
            }
        }
    }
}
