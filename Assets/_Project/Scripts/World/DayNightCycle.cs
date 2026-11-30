using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ZS
{
    /// <summary>
    /// 24-hour clock that drives the sun/moon, ambient light, fog, sky and colour grading.
    /// Other systems read <see cref="NightFactor"/> (0 = day, 1 = deep night), e.g. the zombie director spawns
    /// more zombies at night and zombies see less far in the dark unless your flashlight is on.
    /// Tweak everything in the inspector on the GameManager object.
    /// </summary>
    public class DayNightCycle : MonoBehaviour
    {
        public static DayNightCycle I { get; private set; }

        [Header("Clock")]
        [Tooltip("Real-time minutes for one full 24 h day")] public float dayLengthMinutes = 48f;
        [Tooltip("The clock runs this much faster during the night, so nights are shorter than days")] public float nightClockSpeed = 1.5f;
        [Range(0, 24)] public float startHour = 8.5f;
        [Range(0, 24)] public float sunriseHour = 6f;
        [Range(0, 24)] public float sunsetHour = 20.5f;
        [Tooltip("Hours over which dusk/dawn blend between day and night")] public float twilightHours = 1.4f;

        [Header("Night look")]
        public Color moonColor = new Color(0.55f, 0.66f, 0.95f);
        public float moonIntensity = 0.28f;
        public Color nightSky = new Color(0.09f, 0.11f, 0.18f);
        public Color nightEquator = new Color(0.07f, 0.08f, 0.12f);
        public Color nightGround = new Color(0.03f, 0.03f, 0.04f);
        [Tooltip("Lighter than the night ground and equator, so zombies stand out as silhouettes against it (research M8)")]
        public Color nightFog = new Color(0.11f, 0.13f, 0.19f);
        public float nightFogEnd = 95f;
        [Tooltip("Exponential fog: how much thicker it gets at night")] public float nightFogDensityScale = 1.35f;
        public Color duskSunColor = new Color(1f, 0.55f, 0.32f);
        [Tooltip("Post-exposure added at deep night")] public float nightExposure = -0.3f;
        public Color nightColorFilter = new Color(0.74f, 0.84f, 1.08f);

        public float Hour { get; private set; }
        public int Day { get; private set; } = 1;
        public float NightFactor { get; private set; }
        public bool IsNight => NightFactor > 0.5f;
        /// <summary>Raised with true when night falls and false at dawn.</summary>
        public event Action<bool> NightChanged;
        /// <summary>Raised when the clock passes midnight; the argument is the new day number.</summary>
        public event Action<int> DayStarted;

        /// <summary>Jump to a day (debug key / tests). Does not raise DayStarted.</summary>
        public void SetDay(int day) => Day = Mathf.Max(1, day);

        Light sun;
        Color daySunColor; float daySunIntensity;
        Color daySky, dayEquator, dayGround, dayFog;
        float dayFogStart, dayFogEnd, dayFogDensity;
        Material sky; float daySkyExposure;
        ColorAdjustments grade; float dayExposure; Color dayFilter;
        Vignette vignette; float dayVignette;
        bool wasNight;
        float ambientTimer;
        Color lastAmbient = Color.clear;

        void Awake()
        {
            I = this;
            Hour = startHour;
        }

        void Start()
        {
            sun = RenderSettings.sun;
            if (!sun) foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.type == LightType.Directional) { sun = l; break; }
            if (sun) { daySunColor = sun.color; daySunIntensity = sun.intensity; }
            daySky = RenderSettings.ambientSkyColor; dayEquator = RenderSettings.ambientEquatorColor; dayGround = RenderSettings.ambientGroundColor;
            dayFog = RenderSettings.fogColor; dayFogStart = RenderSettings.fogStartDistance; dayFogEnd = RenderSettings.fogEndDistance;
            dayFogDensity = RenderSettings.fogDensity;
            if (RenderSettings.skybox)
            {
                sky = new Material(RenderSettings.skybox); // runtime copy so the asset is never modified
                RenderSettings.skybox = sky;
                daySkyExposure = sky.HasProperty("_Exposure") ? sky.GetFloat("_Exposure") : 1f;
            }
            var vol = FindFirstObjectByType<Volume>();
            if (vol)
            {
                var profile = vol.profile; // instantiates a runtime copy
                if (profile.TryGet(out grade)) { dayExposure = grade.postExposure.value; dayFilter = grade.colorFilter.value; }
                if (profile.TryGet(out vignette)) dayVignette = vignette.intensity.value;
            }
            wasNight = ComputeNight(Hour) > 0.5f;
            Apply();
        }

        void OnDestroy() { if (I == this) I = null; }

        void Update()
        {
            float hoursPerSecond = 24f / Mathf.Max(0.1f, dayLengthMinutes * 60f);
            Hour += Time.deltaTime * hoursPerSecond * Mathf.Lerp(1f, nightClockSpeed, NightFactor);
            if (Hour >= 24f) { Hour -= 24f; Day++; DayStarted?.Invoke(Day); }
            Apply();
        }

        /// <summary>Jump the clock (debug key / tests).</summary>
        public void SetHour(float hour)
        {
            while (hour >= 24f) { hour -= 24f; Day++; }
            Hour = Mathf.Max(0f, hour);
            ambientTimer = 0f; lastAmbient = Color.clear;      // a jump in time always refreshes the ambient light
            Apply();
        }

        float ComputeNight(float h)
        {
            float t = twilightHours * 0.5f;
            // 0 in the middle of the day, 1 in the middle of the night, smooth around sunrise/sunset
            float dawn = Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(sunriseHour - t, sunriseHour + t, h));
            float dusk = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(sunsetHour - t, sunsetHour + t, h));
            return h < 12f ? dawn : dusk;
        }

        void Apply()
        {
            NightFactor = ComputeNight(Hour);
            bool night = NightFactor > 0.5f;
            if (night != wasNight) { wasNight = night; NightChanged?.Invoke(night); }
            float n = NightFactor;

            if (sun)
            {
                // sun arcs from east (sunrise) to west (sunset); the moon takes over at night
                float dayLen = sunsetHour - sunriseHour;
                float dayT = Mathf.InverseLerp(sunriseHour, sunsetHour, Hour);
                float nightHours = Hour >= sunsetHour ? Hour - sunsetHour : Hour + 24f - sunsetHour;
                float nightT = Mathf.Clamp01(nightHours / (24f - dayLen));
                bool sunUp = Hour >= sunriseHour && Hour <= sunsetHour;
                float elev = sunUp ? Mathf.Sin(dayT * Mathf.PI) * 58f : Mathf.Sin(nightT * Mathf.PI) * 42f;
                float azim = sunUp ? Mathf.Lerp(-110f, 110f, dayT) : Mathf.Lerp(-100f, 100f, nightT);
                sun.transform.rotation = Quaternion.Euler(Mathf.Max(6f, elev), azim - 55f, 0f);
                // low sun = warm golden light, then it fades into cold moonlight
                float low = 1f - Mathf.Clamp01(elev / 25f);
                Color dayCol = Color.Lerp(daySunColor, duskSunColor, sunUp ? low * 0.85f : 0f);
                sun.color = Color.Lerp(dayCol, moonColor, n);
                float horizonFade = Mathf.Lerp(0.35f, 1f, Mathf.Clamp01(elev / 12f));
                sun.intensity = Mathf.Lerp(daySunIntensity * horizonFade, moonIntensity, n);
            }

            RenderSettings.ambientSkyColor = Color.Lerp(daySky, nightSky, n);
            RenderSettings.ambientEquatorColor = Color.Lerp(dayEquator, nightEquator, n);
            RenderSettings.ambientGroundColor = Color.Lerp(dayGround, nightGround, n);
            RenderSettings.fogColor = Color.Lerp(dayFog, nightFog, n);
            float view = GameSettings.ViewScale; // player option: short / normal / far
            RenderSettings.fogStartDistance = Mathf.Lerp(dayFogStart, dayFogStart * 0.5f, n) * view;
            RenderSettings.fogEndDistance = Mathf.Lerp(dayFogEnd, nightFogEnd, n) * view;
            // exponential fog (the overhaul's default): thicker at night, thinner on the Far view-distance option
            RenderSettings.fogDensity = Mathf.Lerp(dayFogDensity, dayFogDensity * nightFogDensityScale, n) / Mathf.Max(0.3f, view);
            if (sky && sky.HasProperty("_Exposure")) sky.SetFloat("_Exposure", Mathf.Lerp(daySkyExposure, 0.12f, n));
            if (grade)
            {
                grade.postExposure.value = dayExposure + nightExposure * n;
                grade.colorFilter.value = Color.Lerp(dayFilter, nightColorFilter, n);
            }
            if (vignette) vignette.intensity.value = Mathf.Lerp(dayVignette, dayVignette + 0.12f, n);

            // trilight ambient is turned into spherical harmonics by the engine; refresh it every so often
            // Rebuilding the ambient probe is expensive (it was a hitch every half second). Through the day and the
            // middle of the night nothing changes, so only do it when the sky colour has moved, and never more than
            // once every two seconds.
            ambientTimer -= Time.unscaledDeltaTime;
            Color skyNow = RenderSettings.ambientSkyColor;
            float moved = Mathf.Abs(skyNow.r - lastAmbient.r) + Mathf.Abs(skyNow.g - lastAmbient.g) + Mathf.Abs(skyNow.b - lastAmbient.b);
            if (ambientTimer <= 0f && moved > 0.012f) { ambientTimer = 2f; lastAmbient = skyNow; DynamicGI.UpdateEnvironment(); }
        }

        /// <summary>"DAY 2  ·  21:40"</summary>
        public string ClockText()
        {
            int h = Mathf.FloorToInt(Hour), m = Mathf.FloorToInt((Hour - h) * 60f);
            return $"DAY {Day}  ·  {h:00}:{m:00}";
        }
    }
}
