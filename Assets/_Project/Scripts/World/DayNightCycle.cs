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
    /// Graphics remaster (2026-11-30, art bible "Grey Sunday" for Morriston): when the scene has a <see cref="SkyRig"/>,
    /// the sky is three Poly Haven HDRI panoramas (overcast day, dusk, night) blended by the clock; ambient light and
    /// reflections come from the same skies; the fog follows the bible's colours and 95%-distances; a valley mist
    /// (height fog), a drifting cloud cookie on the sun and the street wetness are driven from here; and every
    /// <see cref="DVSectionAtmosphere"/> pulls it towards its section's look (section x time of day x weather).
    /// The clock and <see cref="NightFactor"/> are unchanged.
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

        [Header("Sun and moon (Kelvin, art bible)")]
        [Tooltip("Highest sun elevation, degrees (a Welsh autumn sun stays low)")] public float sunPeakElevation = 34f;
        public float daySunKelvin = 6800f, lowSunKelvin = 3200f, moonKelvin = 9000f;
        [Tooltip("Overcast nights have no moon key, only the ambient gradient (art bible A9)")] public float moonIntensity = 0.05f;
        [Tooltip("Cloud shadows drifting over the town, metres per second (art bible A5)")] public float windSpeed = 4f;

        [Header("Weather")]
        [Tooltip("0 = the section's own weather, 1 = a passing shower: streets soaked (wetness 0.9), puddles fill, the fog thickens by 40% and the sun dims (art bible: Morriston's signature)")]
        [Range(0, 1)] public float rain;

        /// <summary>Weather hook for showers (debug keys, sections' signature events): 0 dry .. 1 heavy shower.</summary>
        public void SetRain(float amount) { rain = Mathf.Clamp01(amount); shTimer = 0f; }

        [Header("Night look")]
        public Color nightSky = new Color(0.09f, 0.11f, 0.18f);
        public Color nightEquator = new Color(0.07f, 0.08f, 0.12f);
        public Color nightGround = new Color(0.03f, 0.03f, 0.04f);
        [Tooltip("Lighter than the night ground and equator, so zombies stand out as silhouettes against it (research M8)")]
        public Color nightFog = new Color(0.11f, 0.13f, 0.19f);
        public float nightFogEnd = 95f;
        [Tooltip("Exponential fog: how much thicker it gets at night (scenes without a SkyRig)")] public float nightFogDensityScale = 1.3f;
        public Color duskSunColor = new Color(1f, 0.5f, 0.26f);
        [Tooltip("Post-exposure added at deep night: the eye adapting (the bible's -0.3 assumes its DVExposure auto-exposure, which is not built yet)")]
        public float nightExposure = 0.1f;   // rework 2: was 0.3 (a milky night); the look lowers the night ambient instead
        public Color nightColorFilter = new Color(0.86f, 0.92f, 1.04f);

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
        UniversalAdditionalLightData sunData;
        Color daySunColor; float daySunIntensity, daySunShadow;
        Color daySky, dayEquator, dayGround, dayFog;
        float dayFogStart, dayFogEnd, dayFogDensity;
        Material sky; float daySkyExposure;
        ColorAdjustments grade; float dayExposure; Color dayFilter;
        Vignette vignette; float dayVignette;
        FilmGrain grain; float dayGrain;
        Bloom bloom; float dayBloom;
        bool wasNight;
        float ambientTimer;
        Color lastAmbient = Color.clear;

        // HDRI sky state
        SkyRig rig;
        float shTimer, lastShKey = -1f;
        Cubemap lastReflection;
        Vector2 cookieOffset;

        static readonly int SkyAId = Shader.PropertyToID("_SkyA"), SkyBId = Shader.PropertyToID("_SkyB"), BlendId = Shader.PropertyToID("_Blend");
        static readonly int ExpAId = Shader.PropertyToID("_ExposureA"), ExpBId = Shader.PropertyToID("_ExposureB");
        static readonly int RotAId = Shader.PropertyToID("_RotationA"), RotBId = Shader.PropertyToID("_RotationB");
        static readonly int WetId = Shader.PropertyToID("_DV_Wetness"), PuddleId = Shader.PropertyToID("_DV_Puddles");
        static readonly int WindGustId = Shader.PropertyToID("_DV_WindGust");
        static readonly int HFColorId = Shader.PropertyToID("_DV_HeightFogColor"), HFParamsId = Shader.PropertyToID("_DV_HeightFogParams"), HFStartId = Shader.PropertyToID("_DV_HeightFogStart");

        void Awake()
        {
            I = this;
            Hour = startHour;
        }

        void Start()
        {
            sun = RenderSettings.sun;
            if (!sun) foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.type == LightType.Directional) { sun = l; break; }
            if (sun)
            {
                daySunColor = sun.color; daySunIntensity = sun.intensity; daySunShadow = sun.shadowStrength;
                sunData = sun.GetComponent<UniversalAdditionalLightData>();
            }
            daySky = RenderSettings.ambientSkyColor; dayEquator = RenderSettings.ambientEquatorColor; dayGround = RenderSettings.ambientGroundColor;
            dayFog = RenderSettings.fogColor; dayFogStart = RenderSettings.fogStartDistance; dayFogEnd = RenderSettings.fogEndDistance;
            dayFogDensity = RenderSettings.fogDensity;
            rig = SkyRig.I ? SkyRig.I : FindFirstObjectByType<SkyRig>();
            if (rig && rig.skyMaterial)
            {
                sky = new Material(rig.skyMaterial);   // runtime copy so the asset is never modified
                RenderSettings.skybox = sky;
                RenderSettings.ambientMode = AmbientMode.Custom;
                RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            }
            else if (RenderSettings.skybox)
            {
                sky = new Material(RenderSettings.skybox); // runtime copy so the asset is never modified
                RenderSettings.skybox = sky;
                daySkyExposure = sky.HasProperty("_Exposure") ? sky.GetFloat("_Exposure") : 1f;
            }
            var vol = FindGlobalVolume();
            if (vol)
            {
                var profile = vol.profile; // instantiates a runtime copy
                if (profile.TryGet(out grade)) { dayExposure = grade.postExposure.value; dayFilter = grade.colorFilter.value; }
                if (profile.TryGet(out vignette)) dayVignette = vignette.intensity.value;
                if (profile.TryGet(out grain)) dayGrain = grain.intensity.value;
                if (profile.TryGet(out bloom)) dayBloom = bloom.intensity.value;
            }
            wasNight = ComputeNight(Hour) > 0.5f;
            Apply();
        }

        /// <summary>The global post-processing volume (sections add local ones for their own grade).</summary>
        static Volume FindGlobalVolume()
        {
            Volume any = null;
            foreach (var v in FindObjectsByType<Volume>(FindObjectsSortMode.None))
            {
                if (v.isGlobal) return v;
                if (!any) any = v;
            }
            return any;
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
            shTimer = 0f; lastShKey = -1f;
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

        /// <summary>Light yaw over the day: the sun rises in the east-south-east, stands south-south-west in the early
        /// afternoon and sets in the west-north-west (the direction towards the sun is the yaw + 180 degrees).</summary>
        static float SunYaw(float dayT) => Mathf.Lerp(-60f, 120f, dayT);

        /// <summary>Approximate RGB of a black body at k Kelvin (Tanner Helland's fit), for light colours.</summary>
        public static Color Kelvin(float k)
        {
            float t = Mathf.Clamp(k, 1000f, 40000f) / 100f;
            float r = t <= 66f ? 255f : 329.698727446f * Mathf.Pow(t - 60f, -0.1332047592f);
            float g = t <= 66f ? 99.4708025861f * Mathf.Log(t) - 161.1195681661f : 288.1221695283f * Mathf.Pow(t - 60f, -0.0755148492f);
            float b = t >= 66f ? 255f : t <= 19f ? 0f : 138.5177312231f * Mathf.Log(t - 10f) - 305.0447927307f;
            return new Color(Mathf.Clamp01(r / 255f), Mathf.Clamp01(g / 255f), Mathf.Clamp01(b / 255f));
        }

        void Apply()
        {
            NightFactor = ComputeNight(Hour);
            bool night = NightFactor > 0.5f;
            if (night != wasNight) { wasNight = night; NightChanged?.Invoke(night); }
            float n = NightFactor;

            float view = GameSettings.ViewScale; // player option: short / normal / far
            if (rig) ApplySky(n, view);
            else
            {
                ApplyLegacySun(n);
                ApplyTrilight(n, view);
            }

            if (grade)
            {
                grade.postExposure.value = dayExposure + nightExposure * n;
                grade.colorFilter.value = Color.Lerp(dayFilter, nightColorFilter, n);
            }
            if (vignette) vignette.intensity.value = Mathf.Lerp(dayVignette, dayVignette + 0.08f, n);
            // the bible: grain 0.25 by day and 0.4 at night (Response 0.9 keeps it in the darks), bloom 0.15 -> 0.3
            if (grain) grain.intensity.value = Mathf.Lerp(dayGrain, Mathf.Max(dayGrain, 0.4f), n);
            if (bloom) bloom.intensity.value = Mathf.Lerp(dayBloom, Mathf.Max(dayBloom, 0.3f), n);
        }

        void ApplyLegacySun(float n)
        {
            if (!sun) return;
            float dayLen = sunsetHour - sunriseHour;
            float dayT = Mathf.InverseLerp(sunriseHour, sunsetHour, Hour);
            float nightHours = Hour >= sunsetHour ? Hour - sunsetHour : Hour + 24f - sunsetHour;
            float nightT = Mathf.Clamp01(nightHours / (24f - dayLen));
            bool sunUp = Hour >= sunriseHour && Hour <= sunsetHour;
            float elev = sunUp ? Mathf.Sin(dayT * Mathf.PI) * 58f : Mathf.Sin(nightT * Mathf.PI) * 42f;
            float azim = sunUp ? Mathf.Lerp(-110f, 110f, dayT) : Mathf.Lerp(-100f, 100f, nightT);
            sun.transform.rotation = Quaternion.Euler(Mathf.Max(6f, elev), azim - 55f, 0f);
            float low = 1f - Mathf.Clamp01(elev / 25f);
            Color dayCol = Color.Lerp(daySunColor, duskSunColor, sunUp ? low * 0.85f : 0f);
            sun.color = Color.Lerp(dayCol, Kelvin(moonKelvin), n);
            float horizonFade = Mathf.Lerp(0.35f, 1f, Mathf.Clamp01(elev / 12f));
            sun.intensity = Mathf.Lerp(daySunIntensity * horizonFade, moonIntensity, n);
        }

        /// <summary>The pre-remaster look (trilight ambient, one sky texture), kept for scenes built without a SkyRig.</summary>
        void ApplyTrilight(float n, float view)
        {
            RenderSettings.ambientSkyColor = Color.Lerp(daySky, nightSky, n);
            RenderSettings.ambientEquatorColor = Color.Lerp(dayEquator, nightEquator, n);
            RenderSettings.ambientGroundColor = Color.Lerp(dayGround, nightGround, n);
            RenderSettings.fogColor = Color.Lerp(dayFog, nightFog, n);
            RenderSettings.fogStartDistance = Mathf.Lerp(dayFogStart, dayFogStart * 0.5f, n) * view;
            RenderSettings.fogEndDistance = Mathf.Lerp(dayFogEnd, nightFogEnd, n) * view;
            RenderSettings.fogDensity = Mathf.Lerp(dayFogDensity, dayFogDensity * nightFogDensityScale, n) / Mathf.Max(0.3f, view);
            if (sky && sky.HasProperty("_Exposure")) sky.SetFloat("_Exposure", Mathf.Lerp(daySkyExposure, 0.12f, n));
            // Rebuilding the ambient probe is expensive: only when the sky colour has moved, at most every two seconds.
            ambientTimer -= Time.unscaledDeltaTime;
            Color skyNow = RenderSettings.ambientSkyColor;
            float moved = Mathf.Abs(skyNow.r - lastAmbient.r) + Mathf.Abs(skyNow.g - lastAmbient.g) + Mathf.Abs(skyNow.b - lastAmbient.b);
            if (ambientTimer <= 0f && moved > 0.012f) { ambientTimer = 2f; lastAmbient = skyNow; DynamicGI.UpdateEnvironment(); }
        }

        void ApplySky(float n, float view)
        {
            SkyRig.Weights(n, out float wDay, out float wDusk, out float wNight);
            bool evening = Hour >= 12f;

            // ---- sun and moon: a low Welsh arc, white at noon, 3200 K near the horizon, a cold 9000 K moon
            float sunKey = 1f;
            float dayLen = sunsetHour - sunriseHour;
            float dayT = Mathf.InverseLerp(sunriseHour, sunsetHour, Hour);
            float nightHours = Hour >= sunsetHour ? Hour - sunsetHour : Hour + 24f - sunsetHour;
            float nightT = Mathf.Clamp01(nightHours / (24f - dayLen));
            bool sunUp = Hour >= sunriseHour && Hour <= sunsetHour;
            float elev = sunUp ? Mathf.Sin(dayT * Mathf.PI) * sunPeakElevation : Mathf.Sin(nightT * Mathf.PI) * 42f;
            float yaw = sunUp ? SunYaw(dayT) : Mathf.Lerp(-100f, 100f, nightT) - 55f;

            // ---- sections: blend every atmosphere box the camera is in or near
            // dusk: the dusk sky's horizon, warmed (the low sun scattering through the damp air)
            Color duskFog = rig.dusk.horizon.gamma * new Color(1.12f, 1.0f, 0.88f);
            Color fog = Color.Lerp(Color.Lerp(rig.fogDay, duskFog, wDusk), rig.fogNight, wNight);
            float fog95 = Mathf.Lerp(rig.fogDistance95Day, rig.fogDistance95Night, n);
            float wet = Mathf.Lerp(rig.wetnessDay, rig.wetnessNight, n), puddles = rig.puddles;
            float hfDensity = Mathf.Lerp(rig.heightFogDensityDay, rig.heightFogDensityNight, n);
            float hfBase = rig.heightFogBase, hfH = rig.heightFogScaleHeight;
            var sh = rig.day.SH * wDay + rig.dusk.SH * wDusk + rig.night.SH * wNight;
            var cam = Camera.main;
            float far = cam ? cam.farClipPlane : 175f;
            bool zoned = false;
            // a section's own key light (colour, direction, shadow), blended in by its weight
            float zKelvin = 0f, zKelvinW = 0f, zElev = 0f, zAz = 0f, zDirW = 0f, zShadow = 0f, zShadowW = 0f;
            float zoneKey = 0f;
            if (cam)
            {
                var zones = DVSectionAtmosphere.All;
                if (zones.Count == 0 && !Application.isPlaying) zones = new System.Collections.Generic.List<DVSectionAtmosphere>(FindObjectsByType<DVSectionAtmosphere>(FindObjectsSortMode.None));
                Vector3 p = cam.transform.position;
                foreach (var z in zones)
                {
                    if (!z) continue;
                    float w = z.Weight(p);
                    if (w <= 0f) continue;
                    zoned = true;
                    zoneKey += w * 7.13f + z.signatureWeight;
                    var pr = z.Current(n);
                    fog = Color.Lerp(fog, new Color(pr.fogColor.r, pr.fogColor.g, pr.fogColor.b, 1f), w * pr.fogColor.a);
                    if (pr.fogDistance95 > 0f) fog95 = Mathf.Lerp(fog95, pr.fogDistance95, w);
                    if (pr.heightFogDensity >= 0f) hfDensity = Mathf.Lerp(hfDensity, pr.heightFogDensity, w);
                    if (!float.IsNaN(pr.heightFogBase)) hfBase = Mathf.Lerp(hfBase, pr.heightFogBase, w);
                    if (pr.heightFogScaleHeight > 0f) hfH = Mathf.Lerp(hfH, pr.heightFogScaleHeight, w);
                    if (pr.wetness >= 0f) wet = Mathf.Lerp(wet, pr.wetness, w);
                    if (pr.puddles >= 0f) puddles = Mathf.Lerp(puddles, pr.puddles, w);
                    sunKey *= Mathf.Lerp(1f, pr.keyScale, w);
                    if (pr.keyKelvin > 0f) { zKelvin = zKelvinW > 0f ? Mathf.Lerp(zKelvin, pr.keyKelvin, w) : pr.keyKelvin; zKelvinW = Mathf.Max(zKelvinW, w); }
                    if (!float.IsNaN(pr.keyElevation) && !float.IsNaN(pr.keyAzimuth)) { zElev = pr.keyElevation; zAz = pr.keyAzimuth; zDirW = Mathf.Max(zDirW, w); }
                    if (pr.keyShadow >= 0f) { zShadow = pr.keyShadow; zShadowW = Mathf.Max(zShadowW, w); }
                    if (pr.overrideAmbient)
                    {
                        var g = SkyRig.Trilight(pr.ambientSky, pr.ambientEquator, pr.ambientGround);
                        sh = sh * (1f - w) + g * w;
                    }
                }
            }

            // a passing shower on top of whatever the section says (fog density +40% = the 95% distance / 1.4)
            if (rain > 0f)
            {
                wet = Mathf.Lerp(wet, 0.9f, rain);
                puddles = Mathf.Lerp(puddles, 0.8f, rain);
                fog95 = Mathf.Lerp(fog95, fog95 / 1.4f, rain);
                sunKey *= Mathf.Lerp(1f, 0.55f, rain);
            }

            if (sun)
            {
                var clockRot = Quaternion.Euler(Mathf.Max(6f, elev), yaw, 0f);
                // a section with its own sun (riverside's low western sun) turns the key by day; the moon keeps the clock
                if (zDirW > 0f) clockRot = Quaternion.Slerp(clockRot, Quaternion.Euler(Mathf.Max(2f, zElev), zAz + 180f, 0f), zDirW * (1f - n));
                sun.transform.rotation = clockRot;
                float low = 1f - Mathf.Clamp01(elev / 22f);
                Color sunCol = Color.Lerp(Kelvin(daySunKelvin), Kelvin(lowSunKelvin), sunUp ? low * 0.9f : 0f);
                if (zKelvinW > 0f) sunCol = Color.Lerp(sunCol, Kelvin(zKelvin), zKelvinW);
                sun.color = Color.Lerp(sunCol, Kelvin(moonKelvin), n);
                float horizonFade = Mathf.Lerp(0.5f, 1f, Mathf.Clamp01(elev / 12f));
                sun.intensity = Mathf.Lerp(daySunIntensity * horizonFade, moonIntensity, n) * sunKey;
                sun.shadowStrength = Mathf.Lerp(zShadowW > 0f ? Mathf.Lerp(daySunShadow, zShadow, zShadowW) : daySunShadow, 0.4f, n);
                // drifting cloud shadows (the sun's cookie scrolls with the wind)
                if (sunData && sun.cookie)
                {
                    float dt = Application.isPlaying ? Time.deltaTime : 0f;
                    cookieOffset += new Vector2(0.8f, 0.6f) * windSpeed * dt;
                    if (cookieOffset.x > 1200f) cookieOffset -= new Vector2(1200f, 900f);
                    sunData.lightCookieOffset = cookieOffset;
                }
            }

            // ---- the sky on screen: day->dusk before half-night, dusk->night after it; the dusk glow turns to the sun
            float sunAz = evening ? SunYaw(1f) + 180f : SunYaw(0f) + 180f;
            float duskRot = sunAz - rig.dusk.glowAzimuth;
            SkyRig.Sky a, b; float blend, rotA, rotB;
            if (n < 0.5f) { a = rig.day; b = rig.dusk; blend = wDusk; rotA = rig.day.rotation; rotB = duskRot; }
            else { a = rig.dusk; b = rig.night; blend = wNight; rotA = duskRot; rotB = rig.night.rotation; }
            if (sky)
            {
                sky.SetTexture(SkyAId, a.panorama);
                sky.SetTexture(SkyBId, b.panorama);
                sky.SetFloat(BlendId, blend);
                sky.SetFloat(ExpAId, a.exposure);
                sky.SetFloat(ExpBId, b.exposure);
                sky.SetFloat(RotAId, rotA);
                sky.SetFloat(RotBId, rotB);
            }

            // ---- ambient (spherical harmonics) and reflections, a few times a second while they move
            shTimer -= Application.isPlaying ? Time.unscaledDeltaTime : 1f;
            float key = wDay * 1f + wDusk * 2f + wNight * 3f + (zoned ? zoneKey : 0f);
            if (shTimer <= 0f && Mathf.Abs(key - lastShKey) > 0.0005f)
            {
                shTimer = 0.2f; lastShKey = key;
                RenderSettings.ambientMode = AmbientMode.Custom;
                RenderSettings.ambientProbe = sh;
                var main = wDay >= wDusk && wDay >= wNight ? rig.day : wDusk >= wNight ? rig.dusk : rig.night;
                if (main.reflection)
                {
                    if (lastReflection != main.reflection)
                    {
                        RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
                        RenderSettings.customReflectionTexture = main.reflection;
                        lastReflection = main.reflection;
                    }
                    float lumNow = Lum(rig.day.horizon) * wDay + Lum(rig.dusk.horizon) * wDusk + Lum(rig.night.horizon) * wNight;
                    float lumMain = Mathf.Max(1e-4f, Lum(main.horizon));
                    RenderSettings.reflectionIntensity = Mathf.Clamp(main.exposure * lumNow / lumMain, 0f, 1f);
                }
            }

            // ---- distance fog: exp-squared, density = 1.73 / the 95% distance (art bible A4), never thinner than what
            // hides the camera's far plane (93% there), so buildings never pop in against the sky
            float density = 1.73f / Mathf.Max(10f, fog95 * view);
            density = Mathf.Max(density, 1.63f / Mathf.Max(20f, far));
            fog.a = 1f;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = fog;
            RenderSettings.fogDensity = density;
            RenderSettings.fogStartDistance = Mathf.Lerp(dayFogStart, dayFogStart * 0.5f, n) * view;
            RenderSettings.fogEndDistance = Mathf.Lerp(dayFogEnd, nightFogEnd, n) * view;

            Shader.SetGlobalFloat(WetId, wet);
            Shader.SetGlobalFloat(PuddleId, puddles);
            // trees and shrubs (DV/Foliage) bend harder in a shower's gusts
            Shader.SetGlobalFloat(WindGustId, rain * 0.8f);
            // valley mist: the fog colour, a touch lighter; in-scatter towards the sun strongest at dusk
            Color hf = fog * 1.05f;
            hf.a = 0.3f + 0.9f * wDusk;
            Shader.SetGlobalVector(HFColorId, hf);
            Shader.SetGlobalVector(HFParamsId, new Vector4(hfDensity, 1f / Mathf.Max(1f, hfH), hfBase, rig.heightFogMax));
            Shader.SetGlobalVector(HFStartId, new Vector4(rig.heightFogStart, Mathf.Max(far, 300f), 0f, 0f));
        }

        static float Lum(Color c) => c.r * 0.2126f + c.g * 0.7152f + c.b * 0.0722f;

        /// <summary>"DAY 2  ·  21:40"</summary>
        public string ClockText()
        {
            int h = Mathf.FloorToInt(Hour), m = Mathf.FloorToInt((Hour - h) * 60f);
            return $"DAY {Day}  ·  {h:00}:{m:00}";
        }
    }
}
