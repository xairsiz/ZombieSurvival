using System;
using System.Collections.Generic;
using UnityEngine;

namespace ZS
{
    /// <summary>
    /// A section's atmosphere (art bible A4.6 / remaster plan GL4-GL5, graphics remaster 2026-11-30): a box over the
    /// section's tile with a Day, a Night and a Signature profile. While the camera is inside the box (fading out over
    /// <see cref="blendDistance"/>), <see cref="DayNightCycle"/> pulls the global fog, ambient light, valley mist and
    /// street wetness towards the section's values, blended section x time of day x weather:
    ///   profile = lerp(day, night, NightFactor), then lerp(profile, signature, signatureWeight).
    /// URP Volumes cannot carry fog, ambient or height fog, so they live here; the section's colour GRADE goes on a
    /// local URP Volume over the same tile with the same blend distance. The countryside uses the global look.
    /// A section's signature event (shower, generator stutter, flare...) drives <see cref="signatureWeight"/>.
    /// Values left at "keep" (negative numbers, NaN, alpha 0) leave the global value alone.
    /// </summary>
    public class DVSectionAtmosphere : MonoBehaviour
    {
        public static readonly List<DVSectionAtmosphere> All = new List<DVSectionAtmosphere>();

        [Serializable]
        public class Profile
        {
            [Tooltip("Fog colour (sRGB); alpha = how much it replaces the sky's horizon colour (0 keeps the global)")]
            public Color fogColor = new Color(0.6f, 0.64f, 0.66f, 0f);
            [Tooltip("Distance (m) at which the exp-squared fog is 95% opaque: density = 1.73 / distance. 0 keeps the global")]
            public float fogDistance95 = 0f;
            [Tooltip("Replace the sky's ambient light with this gradient (sRGB sky / equator / ground)")]
            public bool overrideAmbient;
            public Color ambientSky = new Color(0.56f, 0.6f, 0.64f), ambientEquator = new Color(0.44f, 0.45f, 0.41f), ambientGround = new Color(0.23f, 0.21f, 0.19f);
            [Tooltip("Valley mist density d0 at the base height (per metre); negative keeps the global")]
            public float heightFogDensity = -1f;
            [Tooltip("Valley mist base height h0 (world metres); NaN keeps the global")]
            public float heightFogBase = float.NaN;
            [Tooltip("Valley mist scale height H (metres): the mist thins by e every H metres up; 0 keeps the global")]
            public float heightFogScaleHeight = 0f;
            [Tooltip("Street wetness 0-1; negative keeps the global")] public float wetness = -1f;
            [Tooltip("Standing water 0-1; negative keeps the global")] public float puddles = -1f;
            [Tooltip("Sun / moon intensity multiplier (fog-bound sections dim the key)")] public float keyScale = 1f;
            [Tooltip("Key light colour temperature in Kelvin (0 keeps the clock's)")] public float keyKelvin = 0f;
            [Tooltip("Key light elevation, degrees (NaN keeps the clock's)")] public float keyElevation = float.NaN;
            [Tooltip("Direction towards the key light, degrees: 0 north (+z), 90 east, 180 south, 270 west (NaN keeps the clock's)")]
            public float keyAzimuth = float.NaN;
            [Tooltip("Key shadow strength 0-1 (negative keeps the clock's)")] public float keyShadow = -1f;

            public static Profile Lerp(Profile a, Profile b, float t)
            {
                if (t <= 0f) return a;
                if (t >= 1f) return b;
                float F(float x, float y) => x < 0f || y < 0f ? (t < 0.5f ? x : y) : Mathf.Lerp(x, y, t);
                float N(float x, float y) => float.IsNaN(x) || float.IsNaN(y) ? (t < 0.5f ? x : y) : Mathf.Lerp(x, y, t);
                return new Profile
                {
                    fogColor = Color.Lerp(a.fogColor, b.fogColor, t),
                    fogDistance95 = a.fogDistance95 <= 0f || b.fogDistance95 <= 0f ? (t < 0.5f ? a.fogDistance95 : b.fogDistance95) : Mathf.Lerp(a.fogDistance95, b.fogDistance95, t),
                    overrideAmbient = t < 0.5f ? a.overrideAmbient : b.overrideAmbient,
                    ambientSky = Color.Lerp(a.ambientSky, b.ambientSky, t),
                    ambientEquator = Color.Lerp(a.ambientEquator, b.ambientEquator, t),
                    ambientGround = Color.Lerp(a.ambientGround, b.ambientGround, t),
                    heightFogDensity = F(a.heightFogDensity, b.heightFogDensity),
                    heightFogBase = N(a.heightFogBase, b.heightFogBase),
                    heightFogScaleHeight = a.heightFogScaleHeight <= 0f || b.heightFogScaleHeight <= 0f ? (t < 0.5f ? a.heightFogScaleHeight : b.heightFogScaleHeight) : Mathf.Lerp(a.heightFogScaleHeight, b.heightFogScaleHeight, t),
                    wetness = F(a.wetness, b.wetness),
                    puddles = F(a.puddles, b.puddles),
                    keyScale = Mathf.Lerp(a.keyScale, b.keyScale, t),
                    keyKelvin = a.keyKelvin <= 0f || b.keyKelvin <= 0f ? (t < 0.5f ? a.keyKelvin : b.keyKelvin) : Mathf.Lerp(a.keyKelvin, b.keyKelvin, t),
                    keyElevation = N(a.keyElevation, b.keyElevation),
                    keyAzimuth = float.IsNaN(a.keyAzimuth) || float.IsNaN(b.keyAzimuth) ? (t < 0.5f ? a.keyAzimuth : b.keyAzimuth) : Mathf.LerpAngle(a.keyAzimuth, b.keyAzimuth, t),
                    keyShadow = F(a.keyShadow, b.keyShadow),
                };
            }

            static Color Hex(string hex) => ColorUtility.TryParseHtmlString(hex, out var c) ? c : Color.magenta;

            /// <summary>A profile from the art bible's colour-script numbers (sRGB hex colours, fog as its 95% distance).</summary>
            public static Profile Make(string fog, float fog95, string sky = null, string equator = null, string ground = null,
                float mistDensity = -1f, float mistBase = float.NaN, float mistH = 0f, float wet = -1f, float puddles = -1f,
                float key = 1f, float kelvin = 0f, float elevation = float.NaN, float azimuth = float.NaN, float shadow = -1f)
            {
                var p = new Profile
                {
                    fogColor = Hex(fog), fogDistance95 = fog95,
                    heightFogDensity = mistDensity, heightFogBase = mistBase, heightFogScaleHeight = mistH,
                    wetness = wet, puddles = puddles, keyScale = key, keyKelvin = kelvin, keyElevation = elevation, keyAzimuth = azimuth, keyShadow = shadow,
                };
                p.fogColor.a = 1f;
                if (sky != null) { p.overrideAmbient = true; p.ambientSky = Hex(sky); p.ambientEquator = Hex(equator); p.ambientGround = Hex(ground); }
                return p;
            }
        }

        [Tooltip("Half extents of the box, metres (a section pad is +-420 m)")] public Vector3 halfSize = new Vector3(420f, 400f, 420f);
        [Tooltip("Fade distance outside the box, metres (art bible: 80-150)")] public float blendDistance = 100f;
        public Profile day = new Profile(), night = new Profile(), signature = new Profile();
        [Tooltip("0-1: the section's signature event (shower, generator stutter, flare...) blends this profile in")]
        [Range(0, 1)] public float signatureWeight;

        void OnEnable() { if (!All.Contains(this)) All.Add(this); }
        void OnDisable() { All.Remove(this); }

        /// <summary>1 inside the box, falling smoothly to 0 at blendDistance outside it.</summary>
        public float Weight(Vector3 worldPos)
        {
            Vector3 p = transform.InverseTransformPoint(worldPos);
            Vector3 s = transform.lossyScale;
            float dx = Mathf.Max(0f, Mathf.Abs(p.x * s.x) - halfSize.x);
            float dy = Mathf.Max(0f, Mathf.Abs(p.y * s.y) - halfSize.y);
            float dz = Mathf.Max(0f, Mathf.Abs(p.z * s.z) - halfSize.z);
            float d = Mathf.Sqrt(dx * dx + dy * dy + dz * dz);
            if (blendDistance <= 0f) return d > 0f ? 0f : 1f;
            float t = Mathf.Clamp01(1f - d / blendDistance);
            return t * t * (3f - 2f * t);
        }

        /// <summary>The section's profile for this time of day and signature weight.</summary>
        public Profile Current(float night01) => Profile.Lerp(Profile.Lerp(day, night, night01), signature, signatureWeight);

        /// <summary>Adds a section atmosphere box centred at <paramref name="center"/> (world) under <paramref name="parent"/>.</summary>
        public static DVSectionAtmosphere Create(Transform parent, string name, Vector3 center, Vector3 halfSize, float blendDistance = 100f)
        {
            var go = new GameObject("Atmosphere_" + name);
            if (parent) go.transform.SetParent(parent, true);
            go.transform.position = center;
            var z = go.AddComponent<DVSectionAtmosphere>();
            z.halfSize = halfSize;
            z.blendDistance = blendDistance;
            return z;
        }

        /// <summary>
        /// The art bible's colour scripts as atmosphere presets ("riverside", "funfair", "bog", "city"; Morriston is the
        /// global look). groundY = the section pad's height (WorldLayout.PadHeight): the valley mist sits on it. The
        /// section still puts its own local URP Volume (grade, blend ~80-150 m) over the tile and drives
        /// <see cref="signatureWeight"/> from its signature event.
        ///  - riverside "Chapel at Golden Hour": 3200 K sun 8 degrees up from the west, haze #C9A982 at 455 m, trilight
        ///    #7D8FA8 / #8A7B62 / #2E2A22, valley mist H 15 m; signature "Valley Rain": 7500 K overcast, #7B858C at 170 m,
        ///    wetness 1 with puddles.
        ///  - funfair "Last Light on the Prom": blue hour, a weak 2600 K sky glow from the west, sea fret #5C6A86 at 240 m,
        ///    thick mist at sand and water level (H 6 m), trilight #2B3A63 / #4A4058 / #1A1A22, wetness 0.6.
        ///  - bog "Sea Fret over the Reeds": a pale 5500 K sun behind fog (shadows 0.35), near-white #C8CEC9 at 55 m, mist
        ///    thick below 3 m (H 8 m), trilight #C9CFCB / #A9AE9B / #3B3A2C, wetness 1; night #3A4038 at 35 m.
        ///  - city "The Tower Burns": night after rain, fire-lit cloud #2A1E1A / #1B1B22 / #0C0C0E, smoke #4A3A34 at
        ///    160 m, wetness 0.8; by day a smoky overcast (the bible has no day column yet).
        /// </summary>
        public static DVSectionAtmosphere CreateForSection(Transform parent, string section, Vector3 center, float groundY, float halfSize = 420f, float blend = 120f)
        {
            var z = Create(parent, section, center, new Vector3(halfSize, 600f, halfSize), blend);
            switch ((section ?? "").ToLowerInvariant())
            {
                case "riverside":
                    // rework 2: the golden haze a little less orange (the remaster's aerials turned sepia)
                    z.day = Profile.Make("#B89E7E", 455f, "#7D8FA8", "#8A7B62", "#2E2A22", 0.006f, groundY, 15f, 0.3f, 0.15f, 1.25f, 3200f, 8f, 270f, 0.85f);
                    z.night = Profile.Make("#2B3138", 150f, "#151A22", "#12151A", "#0B0C0D", 0.012f, groundY, 15f, 0.5f, 0.3f);
                    z.signature = Profile.Make("#7B858C", 170f, "#59636E", "#454B4A", "#1C1D1C", 0.012f, groundY, 15f, 1f, 0.8f, 0.6f, 7500f, float.NaN, float.NaN, 0.4f);
                    break;
                case "funfair":
                    z.day = Profile.Make("#5C6A86", 240f, "#2B3A63", "#4A4058", "#1A1A22", 0.025f, groundY, 6f, 0.6f, 0.35f, 0.35f, 2600f, 3f, 270f, 0f);
                    z.night = Profile.Make("#252B3C", 160f, "#141A2C", "#1C1824", "#0B0B10", 0.03f, groundY, 6f, 0.6f, 0.35f);
                    z.signature = z.night;
                    break;
                case "bog":
                    // rework 2: the sea fret darker than the sky and a little thinner, so reeds and dead trees layer into
                    // it instead of the whole fen turning white (owner: "flat grey fog")
                    z.day = Profile.Make("#A4AAA5", 75f, "#B9BFBB", "#9DA290", "#3B3A2C", 0.025f, groundY + 1f, 8f, 1f, 0.6f, 0.45f, 5500f, float.NaN, float.NaN, 0.35f);
                    z.night = Profile.Make("#3A4038", 35f, "#12140F", "#0F110D", "#090907", 0.04f, groundY + 1f, 8f, 1f, 0.6f);
                    z.signature = z.day;
                    break;
                case "city":
                    z.day = Profile.Make("#8E8A86", 250f, null, null, null, -1f, float.NaN, 0f, 0.6f, 0.3f);
                    z.night = Profile.Make("#4A3A34", 160f, "#2A1E1A", "#1B1B22", "#0C0C0E", -1f, float.NaN, 0f, 0.8f, 0.5f);
                    z.signature = z.night;
                    break;
                default:
                    Debug.LogWarning($"[Atmosphere] no preset for section '{section}': the box keeps the global look");
                    break;
            }
            return z;
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.5f, 0.7f, 1f, 0.35f);
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawWireCube(Vector3.zero, halfSize * 2f);
        }
    }
}
