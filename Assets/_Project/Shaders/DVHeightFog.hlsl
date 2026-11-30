// Dead Valley's height fog function (graphics remaster 2026-11-30), shared by the full-screen pass (Hidden/ZS/HeightFog,
// opaque world) and any transparent or particle shader that wants to fog the same way:
//     #include "Assets/_Project/Shaders/DVHeightFog.hlsl"      (after URP's Lighting.hlsl or RealtimeLights.hlsl)
//     color.rgb = DVApplyHeightFog(color.rgb, positionWS);
// Density d(h) = d0 * exp(-(h - h0) / H), integrated in closed form along the view ray, plus sun in-scattering.
// Globals (set by DayNightCycle, blended by DVSectionAtmosphere):
//   _DV_HeightFogColor  rgb colour, a = in-scatter strength towards the sun / moon
//   _DV_HeightFogParams x = d0 (density at h0, per metre), y = 1 / H (per metre), z = h0 (world metres), w = max opacity
//   _DV_HeightFogStart  x = clear distance around the eye (metres), y = distance used for the sky (metres)
#ifndef DV_HEIGHT_FOG_INCLUDED
#define DV_HEIGHT_FOG_INCLUDED

float4 _DV_HeightFogColor;
float4 _DV_HeightFogParams;
float4 _DV_HeightFogStart;

// opacity of the mist between the eye and a point dist metres along dir
float DVHeightFogAmount(float3 camPos, float3 dir, float dist)
{
    float density = _DV_HeightFogParams.x;
    if (density <= 0.0) return 0.0;
    float falloff = max(_DV_HeightFogParams.y, 1e-4);
    float d = max(dist - _DV_HeightFogStart.x, 0.0);
    float h = camPos.y + dir.y * _DV_HeightFogStart.x - _DV_HeightFogParams.z;
    float k = falloff * dir.y * d;
    float lineInt = abs(k) > 1e-3 ? (1.0 - exp(-k)) / k : 1.0 - 0.5 * k;
    float tau = density * exp(-falloff * h) * d * lineInt;
    return min(1.0 - exp(-tau), _DV_HeightFogParams.w);
}

// the mist's colour looking along dir: its own colour plus light scattered towards the eye near the main light
half3 DVHeightFogColor(float3 dir, half3 lightDir, half3 lightColor)
{
    half sun = pow(saturate(dot(dir, lightDir)), 8.0) * _DV_HeightFogColor.a;
    return _DV_HeightFogColor.rgb + lightColor * sun * 0.5;
}

#if defined(UNIVERSAL_REALTIME_LIGHTS_INCLUDED)
half3 DVApplyHeightFog(half3 color, float3 positionWS)
{
    float3 ray = positionWS - _WorldSpaceCameraPos;
    float dist = length(ray);
    float3 dir = ray / max(dist, 1e-4);
    float a = DVHeightFogAmount(_WorldSpaceCameraPos, dir, dist);
    Light l = GetMainLight();
    return lerp(color, DVHeightFogColor(dir, l.direction, l.color), a);
}
#endif

#endif
