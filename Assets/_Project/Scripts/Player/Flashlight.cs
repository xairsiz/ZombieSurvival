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

        public float range = 40f;
        public float spotAngle = 58f;
        public float intensity = 10f;
        public Color color = new Color(1f, 0.95f, 0.84f);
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
            beam.innerSpotAngle = spotAngle * 0.45f;
            beam.intensity = intensity;
            beam.color = color;
            beam.shadows = LightShadows.None; // cheap: the beam does not need shadows for gameplay
            beam.enabled = false;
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
