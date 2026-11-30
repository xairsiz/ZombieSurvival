// Crymlyn Bog reeds and sedges (remaster, bog stream). Blades are real geometry, merged into big cell meshes, so
// the wind cannot use the object origin as ZS/Grass does: every vertex carries its blade's root (uv1 = world xz),
// and gusts roll across the whole fen without seams between cells.
// - vertex colour = the blade's own straw / olive / rust shade (baked by BogRegion), uv0.y = height up the blade
// - lit like the ground it grows from (up normal) with light shining through the tips, receives sun shadows, fog
// - two sided, casts no shadows (cheap), writes depth and normals so SSAO and soft mist particles see it
Shader "ZS/BogReeds"
{
    Properties
    {
        _Tint ("Tint", Color) = (1, 1, 1, 1)
        _RootDark ("Root Darkening", Range(0,1)) = 0.55
        _WindStrength ("Wind Strength", Range(0,1)) = 0.16
        _WindSpeed ("Wind Speed", Range(0,5)) = 1.1
        _WindScale ("Wind Gust Size", Range(0.001,0.5)) = 0.035
        _Translucency ("Back Light", Range(0,1)) = 0.4
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _Tint;
            half _RootDark;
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

        // h = 0 at the root, 1 at the tip; root = the blade's root in world xz
        float3 ReedWind(float3 ws, float2 root, float h)
        {
            float t = _Time.y * _WindSpeed;
            float gust = sin(dot(root, float2(0.8, 0.6)) * _WindScale * 6.2831 - t) * 0.5 + 0.5;
            gust *= gust;
            float flutter = sin(t * 2.7 + Hash21(root) * 6.2831);
            float bend = (gust * 0.85 + 0.15) * _WindStrength + flutter * _WindStrength * 0.15;
            float hh = h * h;
            return float3(0.8, 0, 0.6) * bend * hh * 1.6 + float3(0, -abs(bend) * hh * 0.35, 0);
        }

        // merged far reeds carry each blade's root in uv1; terrain detail instances have none: use their origin
        float2 RootOf(float2 root)
        {
            return (abs(root.x) + abs(root.y) > 0.001) ? root : TransformObjectToWorld(float3(0, 0, 0)).xz;
        }
        ENDHLSL

        Pass
        {
            Name "ReedForward"
            Tags { "LightMode"="UniversalForward" }
            Cull Off
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
                float2 root       : TEXCOORD1;
                half4  color      : COLOR;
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
                float3 ws = TransformObjectToWorld(v.positionOS.xyz);
                ws += ReedWind(ws, RootOf(v.root), v.uv.y);
                o.positionWS = ws;
                o.positionCS = TransformWorldToHClip(ws);
                o.color = v.color.rgb * _Tint.rgb * lerp(1.0 - _RootDark, 1.0, saturate(v.uv.y * 1.6));
                o.h = v.uv.y;
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag (Varyings i) : SV_Target
            {
                float4 shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                Light mainLight = GetMainLight(shadowCoord);
                half ndl = saturate(mainLight.direction.y * 0.5 + 0.5);
                half shadow = lerp(0.4, 1.0, mainLight.shadowAttenuation);
                half3 ambient = SampleSH(half3(0, 1, 0));
                half3 lit = mainLight.color * (ndl * shadow) * 0.75 + ambient * 0.85;
                lit += mainLight.color * _Translucency * i.h * shadow * 0.3;
                #if defined(_SCREEN_SPACE_OCCLUSION)
                    float2 suv = GetNormalizedScreenSpaceUV(i.positionCS);
                    AmbientOcclusionFactor ao = GetScreenSpaceAmbientOcclusion(suv);
                    lit *= lerp(1.0, ao.indirectAmbientOcclusion, 0.6);
                #endif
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
                float2 root       : TEXCOORD1;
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
                float3 ws = TransformObjectToWorld(v.positionOS.xyz);
                ws += ReedWind(ws, RootOf(v.root), v.uv.y);
                o.positionCS = TransformWorldToHClip(ws);
                return o;
            }

            half fragDepth (Varyings i) : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            Cull Off
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vertDN
            #pragma fragment fragDN
            #pragma multi_compile_instancing
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
                float2 root       : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vertDN (Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 ws = TransformObjectToWorld(v.positionOS.xyz);
                ws += ReedWind(ws, RootOf(v.root), v.uv.y);
                o.positionCS = TransformWorldToHClip(ws);
                return o;
            }

            // reeds face the sky as far as the occlusion pass is concerned (as ZS/Grass is lit); URP keeps world normals
            half4 fragDN (Varyings i) : SV_Target
            {
                #if defined(_GBUFFER_NORMALS_OCT)
                    float2 oct = PackNormalOctQuadEncode(float3(0, 1, 0));
                    half3 packed = PackFloat2To888(saturate(oct * 0.5 + 0.5));
                    return half4(packed, 0);
                #else
                    return half4(0, 1, 0, 0);
                #endif
            }
            ENDHLSL
        }
    }
}
