using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace ZS
{
    /// <summary>
    /// The scene's sky and weather data, written by the map builder (graphics remaster 2026-11-30) and driven at run
    /// time by <see cref="DayNightCycle"/>: three Poly Haven HDRI skies (overcast day, dusk, night), each with its
    /// exposure, ambient light as spherical harmonics, horizon colour and a pre-filtered reflection cubemap; the
    /// blended sky material; and the default weather (how wet the streets are).
    /// Sections change the look locally with <see cref="AtmosphereZone"/>s.
    /// </summary>
    public class SkyRig : MonoBehaviour
    {
        public static SkyRig I { get; private set; }

        [Serializable]
        public class Sky
        {
            public string name;
            [Tooltip("Latitude-longitude HDR panorama shown by ZS/SkyBlend")] public Texture panorama;
            [Tooltip("The same sky as a pre-filtered (glossy) cubemap for reflections")] public Cubemap reflection;
            [Tooltip("Multiplier that brings the HDRI to the game's light level")] public float exposure = 1f;
            [Tooltip("Panorama yaw in degrees (the dusk sky's glow is turned to the sun at run time)")] public float rotation;
            [Tooltip("Azimuth (degrees, atan2(x, z)) of the brightest point near the horizon in the panorama")] public float glowAzimuth;
            [Tooltip("Average colour of the horizon band, already exposed: the fog colour that matches this sky")] public Color horizon = Color.grey;
            [Tooltip("Ambient light (L2 spherical harmonics, 27 floats: rgb x 9), already exposed")] public float[] sh = new float[27];
            [Tooltip("Rework 2: the ambient (sh) is the exposed panorama's light times this, so the sky can stay brighter than the light it gives")] public float ambientScale = 1f;

            public SphericalHarmonicsL2 SH
            {
                get
                {
                    var s = new SphericalHarmonicsL2();
                    if (sh == null || sh.Length < 27) return s;
                    for (int c = 0; c < 3; c++) for (int k = 0; k < 9; k++) s[c, k] = sh[c * 9 + k];
                    return s;
                }
            }
        }

        public Sky day = new Sky { name = "day" }, dusk = new Sky { name = "dusk" }, night = new Sky { name = "night" };
        [Tooltip("ZS/SkyBlend material; DayNightCycle works on a runtime copy")] public Material skyMaterial;
        [Tooltip("Grime/noise texture the world shader and the weather share")] public Texture2D grimeMap;

        [Header("Global fog (art bible, Morriston 'Grey Sunday'; sRGB colours)")]
        public Color fogDay = new Color32(0x9A, 0xA3, 0xA8, 0xFF);
        [Tooltip("Always lighter than the night ambient, so silhouettes read against it")] public Color fogNight = new Color32(0x2E, 0x36, 0x40, 0xFF);
        [Tooltip("Distance (m) at which the exp-squared fog is 95% opaque; density = 1.73 / distance")] public float fogDistance95Day = 320f;
        public float fogDistance95Night = 140f;

        [Header("Weather (Morriston: damp by day, wetter at night)")]
        [Range(0, 1)] public float wetnessDay = 0.35f;
        [Range(0, 1)] public float wetnessNight = 0.5f;
        [Range(0, 1)] public float puddles = 0.3f;

        [Header("Height fog (valley mist): d(h) = d0 * exp(-(h - h0) / H)")]
        [Tooltip("h0: the valley floor, world metres")] public float heightFogBase = 0f;
        [Tooltip("d0 by day and by night, per metre")] public float heightFogDensityDay = 0.006f, heightFogDensityNight = 0.01f;
        [Tooltip("H, metres (Morriston: 25)")] public float heightFogScaleHeight = 25f;
        [Tooltip("The mist never covers more than this")] [Range(0, 1)] public float heightFogMax = 0.85f;
        [Tooltip("Clear zone around the eye, metres")] public float heightFogStart = 12f;

        void Awake() { I = this; }
        void OnEnable() { I = this; }
        void OnDestroy() { if (I == this) I = null; }

        /// <summary>Weights of the three skies for a night factor (0 day, 1 night): dusk peaks at half.</summary>
        public static void Weights(float night, out float wDay, out float wDusk, out float wNight)
        {
            // Max(0): in float, Sin(PI) is -8.7e-8, and Pow of a negative number is NaN (it turned every night frame grey)
            wDusk = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(Mathf.Clamp01(night) * Mathf.PI)), 0.8f);
            wDay = night < 0.5f ? 1f - wDusk : 0f;
            wNight = night >= 0.5f ? 1f - wDusk : 0f;
        }

        static Vector3[] fib;

        /// <summary>
        /// Ambient spherical harmonics of a sky / equator / ground gradient (sRGB colours, as URP's trilight ambient),
        /// so a section can replace the sky's ambient with its colour script. 128 directions, each added as a cosine
        /// lobe with weight 4/N (a uniform white sphere evaluates to 1, like the sky projection in the builder).
        /// </summary>
        public static SphericalHarmonicsL2 Trilight(Color sky, Color equator, Color ground)
        {
            const int n = 128;
            if (fib == null)
            {
                fib = new Vector3[n];
                float ga = Mathf.PI * (3f - Mathf.Sqrt(5f));
                for (int i = 0; i < n; i++)
                {
                    float y = 1f - (i + 0.5f) * 2f / n, r = Mathf.Sqrt(1f - y * y);
                    fib[i] = new Vector3(Mathf.Cos(ga * i) * r, y, Mathf.Sin(ga * i) * r);
                }
            }
            Color s = sky.linear, e = equator.linear, g = ground.linear;
            var sh = new SphericalHarmonicsL2();
            foreach (var d in fib)
            {
                Color c = d.y >= 0f ? Color.Lerp(e, s, d.y) : Color.Lerp(e, g, -d.y);
                sh.AddDirectionalLight(d, c, 4f / n);
            }
            return sh * (1f / Calibration);
        }

        static float calibration = -1f;

        /// <summary>
        /// What a uniform white sphere projected with AddDirectionalLight(d, white, 4/N) evaluates to (ideally 1).
        /// Every sky and gradient SH is divided by it, so "1" always means "a white surface under a sky of radiance 1".
        /// </summary>
        public static float Calibration
        {
            get
            {
                if (calibration > 0f) return calibration;
                const int n = 512;
                var sh = new SphericalHarmonicsL2();
                float ga = Mathf.PI * (3f - Mathf.Sqrt(5f));
                for (int i = 0; i < n; i++)
                {
                    float y = 1f - (i + 0.5f) * 2f / n, r = Mathf.Sqrt(1f - y * y);
                    sh.AddDirectionalLight(new Vector3(Mathf.Cos(ga * i) * r, y, Mathf.Sin(ga * i) * r), Color.white, 4f / n);
                }
                var res = new Color[1];
                sh.Evaluate(new[] { Vector3.up }, res);
                calibration = Mathf.Max(0.01f, res[0].r);
                return calibration;
            }
        }

        /// <summary>The latitude-longitude mapping shared with ZS/SkyBlend: texture (u, v) to a world direction.</summary>
        public static Vector3 LatLongDir(float u, float v, float rotationDeg)
        {
            float a = (u - 0.5f) * 2f * Mathf.PI + rotationDeg * Mathf.Deg2Rad;
            float lat = (v - 0.5f) * Mathf.PI;
            float cl = Mathf.Cos(lat);
            return new Vector3(Mathf.Sin(a) * cl, Mathf.Sin(lat), Mathf.Cos(a) * cl);
        }
    }
}
