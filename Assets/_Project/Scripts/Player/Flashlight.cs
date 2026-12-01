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
        [Tooltip("The beam's cone, full angle (drawn by the cookie)")] public float spotAngle = 60f;
        [Tooltip("Where the cone's soft edge starts, full angle")] public float innerSpotAngle = 30f;
        // the cone's strength: the graphics remaster's 12 for a 30 m beam, a little less for a handheld torch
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

        Light beam, spot;
        Source mounted = (Source)(-1);
        bool hadTorch;
        int hintedNight = -1;

        public bool On => beam && beam.enabled;
        /// <summary>The light itself (tests and photo tools read it): a point light with a cone-shaped cube cookie.</summary>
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
            // Two lights (rework 3, measured in PlayerRework3Tests rw3t2 to rw3player-t9):
            //  - the cone: a spot from the chest with the reflector cookie, the torch as it should be;
            //  - the throw: a point light carried along the line of sight, up to 3.5 m ahead and short of whatever the
            //    eye meets first, which lights the street ahead.
            // Why both: under this project's Forward+ renderer, a spot light whose axis points into the view lights only
            // what is within a hand's length. The old torch did the same, at x10 intensity too, without its cookie or
            // shadows, and so did a plain spot 5 m ahead pointing along the view. A spot pointing straight down lit the
            // road, and so did point lights. A point light's cube cookie came out black in every direction. Once the
            // renderer lights a spot pointing into the view, the cone alone can carry the torch (open issue for the
            // graphics owner).
            beam = go.AddComponent<Light>();
            beam.type = LightType.Point;
            beam.range = throwRange;
            beam.intensity = throwIntensity;
            beam.color = color;
            beam.shadows = LightShadows.Soft;     // so it doesn't light the next room through the wall it faces
            beam.shadowStrength = 0.9f;
            beam.shadowBias = 0.04f;
            beam.shadowNormalBias = 0.4f;
            beam.shadowNearPlane = 0.1f;
            // a point light's shadow is six tiles: the 256 tier (URP's "Low"); the setter refuses outside play mode,
            // which only matters to tools
            try { UnityEngine.Rendering.Universal.LightExtensions.GetUniversalAdditionalLightData(beam).additionalLightsShadowResolutionTier = 0; }
            catch (System.Exception) { }
            beam.enabled = false;

            var sgo = new GameObject("Flashlight Cone");
            sgo.transform.SetParent(transform, false);
            spot = sgo.AddComponent<Light>();
            spot.type = LightType.Spot;
            spot.range = range;
            spot.spotAngle = spotAngle;
            spot.innerSpotAngle = innerSpotAngle;
            spot.intensity = intensity;
            spot.color = color;
            spot.cookie = Cookie();
            spot.shadows = LightShadows.None;    // it lights only what is near the hands under Forward+ (above)
            spot.enabled = false;
            Mount(Source.Torch);
        }

        /// <summary>The throw light's reach and strength, and how far ahead it is carried.</summary>
        public float throwRange = 8f, throwIntensity = 6f;
        public const float ThrowMetres = 3.5f;
        float throwDist = ThrowMetres;

        void LateUpdate()
        {
            if (!beam || !beam.enabled) return;
            // along the line of sight, short of the first wall, car or body it meets (so it stays on your side of it)
            var t = transform;
            float want = ThrowMetres;
            if (Physics.Raycast(t.position, t.forward, out var hit, ThrowMetres + 0.4f, Layers.WorldMask | (1 << Layers.Zombie), QueryTriggerInteraction.Ignore))
                want = Mathf.Max(0.4f, hit.distance - 0.4f);
            throwDist = want < throwDist ? want : Mathf.MoveTowards(throwDist, want, 8f * Time.deltaTime);
            beam.transform.position = t.position + t.forward * throwDist - Vector3.up * 0.25f;
        }

        /// <summary>Puts the beam where its source is: the chest for the torch, under the gun for a Weapon Light.</summary>
        void Mount(Source src)
        {
            mounted = src;
            var t = spot.transform;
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

        /// <summary>A torch reflector pattern at radius r (0 on the axis, 1 at the cone's edge) and angle a round the
        /// axis: bright core, soft falloff, a faint ring at the reflector's edge and a little unevenness, so the beam
        /// reads as a real torch rather than a perfect disc. <paramref name="soft"/> is where the falloff starts.</summary>
        public static float Profile(float r, float a, float soft = 0.35f)
        {
            if (r >= 1f) return 0f;
            float core = Mathf.Exp(-r * r * 9f);                                   // hot spot
            float body = 1f - Mathf.SmoothStep(soft, 0.97f, r);                   // main beam
            float ring = Mathf.Exp(-Mathf.Pow((r - 0.62f) / 0.045f, 2f)) * 0.22f;  // reflector edge
            float uneven = 1f + 0.05f * Mathf.Sin(a * 7f + r * 11f) + 0.04f * Mathf.Sin(a * 3f - r * 23f);
            return Mathf.Clamp01((0.38f * body + 0.62f * core + ring) * uneven);
        }

        /// <summary>The cone's reflector cookie (the graphics remaster's pattern).</summary>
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
                    byte b = (byte)Mathf.RoundToInt(Profile(Mathf.Sqrt(u * u + v * v), Mathf.Atan2(v, u)) * 255f);
                    px[y * n + x] = new Color32(b, b, b, b);
                }
            cookie.SetPixels32(px);
            cookie.Apply(true, true);
            return cookie;
        }

        /// <summary>The cone, full angle in degrees.</summary>
        public float ConeAngle => spotAngle;
        /// <summary>The cone light from the chest (see Awake for why the throw light carries the street).</summary>
        public Light Spot => spot;

        void OnDestroy() { if (I == this) I = null; }

        void Update()
        {
            var src = CurrentSource;
            // putting the light away (dropping the torch, holstering the gun with the light) switches it off
            if (beam.enabled && src == Source.None) { SetLit(false); return; }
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
            SetLit(!beam.enabled);
            AudioFX.Play2D("flashlight", 0.6f);
        }

        /// <summary>Off without a click (dying, tools).</summary>
        public void SwitchOff() => SetLit(false);

        void SetLit(bool on)
        {
            if (beam) beam.enabled = on;
            if (spot) spot.enabled = on;
            if (on) { throwDist = 0.4f; LateUpdate(); }   // starts at the hands and reaches out, never through a wall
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
