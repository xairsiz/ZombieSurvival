// Stylized terrain grass: blade clumps placed by the Unity Terrain detail system (GPU instanced).
// - Sways in the wind (stronger towards the tips, gusts travel across the map)
// - Each clump gets its own shade between lush and dry, so lawns look unkempt
// - Toon-ish lighting that matches ZS/Toon, receives sun shadows, fades into the fog
// - Two-sided, no shadow casting (cheap)
Shader "ZS/Grass"
{
    Properties
    {
        _RootColor ("Root Color", Color) = (0.16, 0.22, 0.09, 1)
        _TipColor ("Tip Color", Color) = (0.48, 0.56, 0.24, 1)
        _DryColor ("Dry Tip Color", Color) = (0.62, 0.55, 0.3, 1)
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
                float dry = saturate((clump - (1.0 - _DryAmount)) * 2.5 + Hash21(origin.zx) * 0.25);
                half3 tip = lerp(_TipColor.rgb, _DryColor.rgb, dry);
                o.color = lerp(_RootColor.rgb, tip, v.uv.y) * (0.82 + v.color.r * 0.3);
                o.h = v.uv.y;
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag (Varyings i, half facing : VFACE) : SV_Target
            {
                float4 shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                Light mainLight = GetMainLight(shadowCoord);
                // grass is lit like the ground it grows from (up normal), with a little light shining through
                half ndl = saturate(mainLight.direction.y * 0.5 + 0.5);
                half shadow = lerp(0.45, 1.0, mainLight.shadowAttenuation);
                half3 ambient = SampleSH(half3(0, 1, 0));
                half3 lit = mainLight.color * (ndl * shadow) * 0.8 + ambient * 0.75;
                lit += mainLight.color * _Translucency * i.h * shadow * 0.25;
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
