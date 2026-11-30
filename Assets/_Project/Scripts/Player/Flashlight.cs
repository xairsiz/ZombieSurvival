using UnityEngine;
using UnityEngine.InputSystem;

namespace ZS
{
    /// <summary>
    /// The torch beam on the player camera (F). It only works while you have a light to hand: either the
    /// Flashlight item is the thing you're holding, or the weapon in your hands has a Weapon Light taped to it.
    /// Essential at night, but zombies notice the beam from further away.
    /// </summary>
    public class Flashlight : MonoBehaviour
    {
        public static Flashlight I { get; private set; }
        /// <summary>Dev captures and tests: the beam works without the item.</summary>
        public static bool DevAlwaysAvailable;

        // graphics remaster (2026-11-30, art bible A6): a 5000 K LED torch (slightly cold, so it reads against warm
        // fires), 55 degree cone with a 25 degree hot core, 30 m, a reflector cookie and soft shadows from a 1024 tile,
        // so zombies throw long shadows down the street. The only shadowed light the player carries.
        public float range = 30f;
        public float spotAngle = 55f;
        public float innerSpotAngle = 25f;
        // 12: the bible's "3-4x the night ambient at 5 m" assumes auto-exposure lifting the night; without it a 4.5
        // beam vanished on dark wet tarmac (measured in GraphicsShots.TorchTest)
        public float intensity = 12f;
        public Color color = new Color(1f, 0.894f, 0.808f);   // 5000 K
        [Tooltip("Zombie sight range multiplier while the light is on at night")] public float visibilityBoost = 1.6f;

        Light beam;
        public bool On => beam && beam.enabled;

        /// <summary>True when the player is holding a flashlight or a weapon with a light on it.</summary>
        public static bool Available
        {
            get
            {
                if (DevAlwaysAvailable) return true;
                var gm = GameManager.I;
                var s = gm && gm.Weapons ? gm.Weapons.EquippedStack : null;
                if (s == null) return false;
                if (s.Weapon && s.Weapon.model == WeaponModelKind.Flashlight) return true;
                return s.GetMod(ModSlot.Light) != null;
            }
        }

        void Awake()
        {
            I = this;
            var go = new GameObject("Flashlight Beam");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0.12f, -0.02f, 0.75f); // ahead of the hands so the gun is not blasted white
            go.transform.localRotation = Quaternion.Euler(1.5f, -1.5f, 0f);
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
            beam.enabled = false;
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
            // putting the light away switches it off
            if (beam.enabled && !Available) { beam.enabled = false; return; }
            var gm = GameManager.I;
            if (!gm || !gm.GameplayInputEnabled) return;
            var kb = Keyboard.current;
            if (kb != null && kb.fKey.wasPressedThisFrame) Toggle();
        }

        public void Toggle()
        {
            if (!beam.enabled && !Available)
            {
                GameManager.NotifyThrottled("No light: hold a Flashlight, or tape one to your gun (craft a Weapon Light).", UIStyles.Muted);
                return;
            }
            beam.enabled = !beam.enabled;
            AudioFX.Play2D("flashlight", 0.6f);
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
