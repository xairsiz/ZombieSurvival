// Terrain grass: blade clumps placed by the Unity Terrain detail system (GPU instanced).
// Rework 2 (ART008, one style): lit like the world shader and the trees (full sun shadows, the sky's ambient,
// light through the blades when looking towards the sun), colours calibrated to the photo grass of the terrain
// (Unity's Green Grass preset: luminance 0.16-0.26 linear) instead of the old toon look.
// - Sways in the wind (stronger towards the tips, gusts travel across the map)
// - Each clump gets its own shade between lush and dry, so lawns look unkempt
// - Lighting that matches ZS/Toon and DV/Foliage, receives sun shadows, fades into the fog
// - Two-sided, no shadow casting (cheap)
Shader "ZS/Grass"
{
    Properties
    {
        _RootColor ("Root Color", Color) = (0.20, 0.24, 0.12, 1)
        _TipColor ("Tip Color", Color) = (0.42, 0.47, 0.25, 1)
        _DryColor ("Dry Tip Color", Color) = (0.55, 0.50, 0.32, 1)
        _DryAmount ("Dry Amount", Range(0,1)) = 0.45
        _WindStrength ("Wind Strength", Range(0,1)) = 0.22
        _WindSpeed ("Wind Speed", Range(0,5)) = 1.6
        _WindScale ("Wind Gust Size", Range(0.01,1)) = 0.09
        _Translucency ("Back Light", Range(0,1)) = 0.35
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _RootColor;
            half4 _TipColor;
            half4 _DryColor;
            half _DryAmount;
            half _WindStrength;
            half _WindSpeed;
            half _WindScale;
            half _Translucency;
        CBUFFER_END

        float Hash21(float2 p)
        {
            p = frac(p * float2(123.34, 456.21));
            p += dot(p, p + 45.32);
            return frac(p.x * p.y);
        }

        // smooth value noise (bilinear between hashed lattice points): patches of dry and lush grass tens of metres
        // across, so a field reads as a field and not as one evenly speckled sheet (rework 2)
        float ValueNoise(float2 p)
        {
            float2 i = floor(p), f = frac(p);
            f = f * f * (3.0 - 2.0 * f);
            float a = Hash21(i), b = Hash21(i + float2(1, 0)), c = Hash21(i + float2(0, 1)), d = Hash21(i + float2(1, 1));
            return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
        }

        // world-space wind offset for a vertex; h = 0 at the root, 1 at the tip
        float3 Wind(float3 positionWS, float3 origin, float h)
        {
            float t = _Time.y * _WindSpeed;
            float gust = sin(dot(origin.xz, float2(0.8, 0.6)) * _WindScale * 6.2831 - t) * 0.5 + 0.5;   // travelling waves
            float flutter = sin(t * 3.1 + Hash21(origin.xz) * 6.2831 + positionWS.y * 4.0);
            float bend = (gust * 0.8 + 0.2) * _WindStrength + flutter * _WindStrength * 0.18;
            float hh = h * h;
            return float3(0.8, 0, 0.6) * bend * hh + float3(0, -abs(bend) * hh * 0.25, 0);
        }
        ENDHLSL

        Pass
        {
            Name "GrassForward"
            Tags { "LightMode"="UniversalForward" }
            Cull Off
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;   // y = height along the blade (0 root .. 1 tip)
                half4  color      : COLOR;       // r = per-blade shade
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3  color      : TEXCOORD1;
                half   h          : TEXCOORD2;
                half   fogFactor  : TEXCOORD3;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert (Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 origin = TransformObjectToWorld(float3(0, 0, 0));
                float3 ws = TransformObjectToWorld(v.positionOS.xyz);
                ws += Wind(ws, origin, v.uv.y);
                o.positionWS = ws;
                o.positionCS = TransformWorldToHClip(ws);
                // each clump picks its own place between lush and dry; each blade is a bit lighter or darker
                float clump = Hash21(origin.xz * 0.37);
                // dry and lush in patches (35 m and 9 m noise), each clump still a little different
                float patchN = ValueNoise(origin.xz / 35.0) * 0.7 + ValueNoise(origin.xz / 9.0 + 13.7) * 0.3;
                float dry = saturate((patchN - (1.0 - _DryAmount)) * 3.0 + (clump - 0.5) * 0.3);
                half3 tip = lerp(_TipColor.rgb, _DryColor.rgb, dry);
                // darker, denser-looking hollows and lighter rises, also in patches
                float value = lerp(0.78, 1.12, ValueNoise(origin.xz / 22.0 + 41.3));
                o.color = lerp(_RootColor.rgb, tip, v.uv.y) * (0.85 + v.color.r * 0.22) * value;
                o.h = v.uv.y;
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag (Varyings i, half facing : VFACE) : SV_Target
            {
                float4 shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                Light mainLight = GetMainLight(shadowCoord);
                // grass is lit like the ground it grows from (an up normal, Lambert, the same sun shadows as the
                // houses), darker at the root where the blades shade each other, with light through the tips when
                // the camera looks towards the sun
                half ndl = saturate(mainLight.direction.y);
                half shadow = mainLight.shadowAttenuation;
                half3 ambient = SampleSH(half3(0, 1, 0)) * lerp(0.55h, 1.0h, i.h);
                half3 lit = mainLight.color * (ndl * shadow) + ambient;
                half3 viewDir = normalize(GetCameraPositionWS() - i.positionWS);
                half through = pow(saturate(dot(viewDir, -mainLight.direction)), 4.0h);
                lit += mainLight.color * _Translucency * i.h * shadow * (0.15h + through * 0.6h);
                half3 c = i.color * lit;
                c = MixFog(c, i.fogFactor);
                return half4(c, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            Cull Off
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma vertex vertDepth
            #pragma fragment fragDepth
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vertDepth (Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 origin = TransformObjectToWorld(float3(0, 0, 0));
                float3 ws = TransformObjectToWorld(v.positionOS.xyz);
                ws += Wind(ws, origin, v.uv.y);
                o.positionCS = TransformWorldToHClip(ws);
                return o;
            }

            half fragDepth (Varyings i) : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
