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
                };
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

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.5f, 0.7f, 1f, 0.35f);
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawWireCube(Vector3.zero, halfSize * 2f);
        }
    }
}
