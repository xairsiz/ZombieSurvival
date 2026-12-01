using UnityEngine;
using UnityEngine.InputSystem;

namespace ZS
{
    /// <summary>
    /// The torch (F). Rework 3 (PLR004, ninth playtest item 5: "make the flashlight an item you switch on rather than a
    /// melee attack"): the torch is a tool you carry, not a weapon you hold. While one is anywhere in your inventory it
    /// is clipped to your jacket, and F switches it on or off whatever is in your hands (a gun, a melee weapon, the
    /// fists). A Weapon Light taped under the gun in your hands still works without one. Essential at night, but zombies
    /// notice the beam from further away.
    ///
    /// Before rework 3 the beam only worked with the torch held as a melee weapon (it filled the hands and swung like a
    /// club) or a Weapon Light on the gun in hand.
    /// </summary>
    public class Flashlight : MonoBehaviour
    {
        public static Flashlight I { get; private set; }
        /// <summary>Dev captures and tests: the beam works without the item.</summary>
        public static bool DevAlwaysAvailable;

        // rework 3: sized for a handheld torch clipped to the chest, not a searchlight. Warm white (about 3800 K, a warm LED
        // or a good incandescent; the graphics remaster's 5000 K read clinical), a 60 degree soft cone with a 30 degree core,
        // 24 m (it lit the street to 30 m before), and the soft 1024 shadow tile (the only shadowed light the player
        // carries; measured affordable in the perf probe's "night, flashlight on").
        public float range = 24f;
        public float spotAngle = 60f;
        public float innerSpotAngle = 30f;
        // 10: the graphics remaster tuned 12 for a 30 m beam on dark wet tarmac (GraphicsShots.TorchTest); a little less
        // for a torch that should light the next few houses, not the street's far end
        public float intensity = 10f;
        // warm white, about 3800 K in sRGB (Unity's CorrelatedColorTemperatureToRGB returns linear values: 3600 K came out
        // as (1, 0.57, 0.27), an orange sodium lamp, when set as a light colour; the first test run logged it)
        public Color color = new Color(1f, 0.84f, 0.68f);
        [Tooltip("Zombie sight range multiplier while the light is on at night")] public float visibilityBoost = 1.6f;

        /// <summary>Where the clipped torch sits, in the camera's space: on the left of the chest, 34 cm under the eye.</summary>
        public static readonly Vector3 ChestMount = new Vector3(-0.17f, -0.34f, 0.12f);
        /// <summary>Where a Weapon Light's beam starts: ahead of the hands, so the gun is not blasted white.</summary>
        public static readonly Vector3 GunMount = new Vector3(0.12f, -0.02f, 0.75f);
        /// <summary>The chest beam crosses the line of sight this far ahead, so it lights what you look at.</summary>
        public const float ConvergeMetres = 9f;

        /// <summary>What gives the light right now.</summary>
        public enum Source { None, Torch, WeaponLight, Dev }

        Light beam;
        Source mounted = (Source)(-1);
        bool hadTorch;
        int hintedNight = -1;

        public bool On => beam && beam.enabled;
        /// <summary>The spot light itself (tests and photo tools read it).</summary>
        public Light Beam => beam;

        /// <summary>True when the player carries a torch, holds a gun with a Weapon Light, or dev mode says so.</summary>
        public static bool Available => CurrentSource != Source.None;

        public static Source CurrentSource
        {
            get
            {
                var gm = GameManager.I;
                if (gm && gm.Inventory && CarriesTorch(gm.Inventory)) return Source.Torch;
                var s = gm && gm.Weapons ? gm.Weapons.EquippedStack : null;
                if (s != null && s.GetMod(ModSlot.Light) != null) return Source.WeaponLight;
                return DevAlwaysAvailable ? Source.Dev : Source.None;
            }
        }

        public static bool IsTorch(ItemDefinition d) => d is ToolDefinition t && t.kind == ToolKind.Flashlight;

        /// <summary>A torch anywhere in the inventory (pockets, quick slots or the bag).</summary>
        public static bool CarriesTorch(Inventory inv)
        {
            if (!inv) return false;
            for (int i = 0; i < inv.Capacity; i++)
            {
                var s = inv.Get(i);
                if (s != null && IsTorch(s.def)) return true;
            }
            return false;
        }

        void Awake()
        {
            I = this;
            var go = new GameObject("Flashlight Beam");
            go.transform.SetParent(transform, false);
            beam = go.AddComponent<Light>();
            beam.type = LightType.Spot;
            beam.range = range;
            beam.spotAngle = spotAngle;
            beam.innerSpotAngle = innerSpotAngle;
            beam.intensity = intensity;
            beam.color = color;
            beam.cookie = Cookie();
            beam.shadows = LightShadows.Soft;
            beam.shadowStrength = 0.92f;
            beam.shadowBias = 0.04f;
            beam.shadowNormalBias = 0.4f;
            beam.shadowNearPlane = 0.2f;
            // the 1024 shadow tile (URP's "High" tier); the setter refuses outside play mode, which only matters to tools
            try { UnityEngine.Rendering.Universal.LightExtensions.GetUniversalAdditionalLightData(beam).additionalLightsShadowResolutionTier = 2; }
            catch (System.Exception) { }
            Mount(Source.Torch);
            beam.enabled = false;
        }

        /// <summary>Puts the beam where its source is: the chest for the torch, under the gun for a Weapon Light.</summary>
        void Mount(Source src)
        {
            mounted = src;
            var t = beam.transform;
            if (src == Source.WeaponLight)
            {
                t.localPosition = GunMount;
                t.localRotation = Quaternion.Euler(1.5f, -1.5f, 0f);
            }
            else
            {
                t.localPosition = ChestMount;
                t.localRotation = Quaternion.LookRotation(new Vector3(0f, 0f, ConvergeMetres) - ChestMount, Vector3.up);
            }
        }

        static Texture2D cookie;

        /// <summary>A torch reflector pattern: bright core, soft falloff, a faint ring at the reflector's edge and a
        /// little unevenness, so the beam reads as a real torch rather than a perfect disc.</summary>
        static Texture2D Cookie()
        {
            if (cookie) return cookie;
            const int n = 256;
            cookie = new Texture2D(n, n, TextureFormat.RGBA32, true, true) { name = "FlashlightCookie", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = (x + 0.5f) / n * 2f - 1f, v = (y + 0.5f) / n * 2f - 1f;
                    float r = Mathf.Sqrt(u * u + v * v);
                    float a = Mathf.Atan2(v, u);
                    float core = Mathf.Exp(-r * r * 9f);                                   // hot spot
                    float body = 1f - Mathf.SmoothStep(0.35f, 0.97f, r);                  // main beam
                    float ring = Mathf.Exp(-Mathf.Pow((r - 0.62f) / 0.045f, 2f)) * 0.22f;  // reflector edge
                    float uneven = 1f + 0.05f * Mathf.Sin(a * 7f + r * 11f) + 0.04f * Mathf.Sin(a * 3f - r * 23f);
                    float val = Mathf.Clamp01((0.38f * body + 0.62f * core + ring) * uneven) * (r < 1f ? 1f : 0f);
                    byte b = (byte)Mathf.RoundToInt(val * 255f);
                    px[y * n + x] = new Color32(b, b, b, b);
                }
            cookie.SetPixels32(px);
            cookie.Apply(true, true);
            return cookie;
        }

        void OnDestroy() { if (I == this) I = null; }

        void Update()
        {
            var src = CurrentSource;
            // putting the light away (dropping the torch, holstering the gun with the light) switches it off
            if (beam.enabled && src == Source.None) { beam.enabled = false; return; }
            if (src != Source.None && src != mounted) Mount(src);
            var gm = GameManager.I;
            if (!gm) return;
            Hints(gm);
            if (!gm.GameplayInputEnabled) return;
            var kb = Keyboard.current;
            if (kb != null && kb.fKey.wasPressedThisFrame) Toggle();
        }

        /// <summary>The HUD hints: once when a torch first goes in your pockets, and once a night when it gets dark while
        /// you carry one and it is off.</summary>
        void Hints(GameManager gm)
        {
            bool has = gm.Inventory && CarriesTorch(gm.Inventory);
            if (has && !hadTorch && gm.Stats && !gm.Stats.IsDead && !gm.InMenu)
                GameManager.NotifyThrottled("Torch clipped to your jacket. F switches it on.", UIStyles.Yellow);
            hadTorch = has;
            var dn = DayNightCycle.I;
            if (!has || On || !dn || dn.NightFactor < 0.6f || hintedNight == dn.Day || !gm.GameplayInputEnabled) return;
            hintedNight = dn.Day;
            GameManager.NotifyThrottled("It's getting dark. F for your torch.", UIStyles.Muted);
        }

        public void Toggle()
        {
            if (!beam.enabled && !Available)
            {
                GameManager.NotifyThrottled("No torch. Find one, or tape a Weapon Light under your gun.", UIStyles.Muted);
                return;
            }
            beam.enabled = !beam.enabled;
            AudioFX.Play2D("flashlight", 0.6f);
        }

        /// <summary>Off without a click (dying, tools).</summary>
        public void SwitchOff()
        {
            if (beam) beam.enabled = false;
        }

        /// <summary>How much further zombies can see you right now (used by zombie perception).</summary>
        public static float SightMultiplier()
        {
            var dn = DayNightCycle.I;
            float night = dn ? dn.NightFactor : 0f;
            float dark = Mathf.Lerp(1f, 0.55f, night);                       // harder to spot you in the dark...
            if (I && I.On) dark = Mathf.Lerp(dark, I.visibilityBoost, night);   // ...unless you shine a light around
            return dark;
        }
    }
}
