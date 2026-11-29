// Stylized toon shader for the prototype.
// - Soft 2-tone cel lighting from the main light (with real-time shadows)
// - Ambient from the scene's environment lighting, small rim light, optional toon specular
// - Inverted-hull outline pass (disable per material with SetShaderPassEnabled("SRPDefaultUnlit", false))
// - Additional lights (muzzle flashes etc.) work in Forward and Forward+
Shader "ZS/Toon"
{
    Properties
    {
        _BaseColor ("Base Color", Color) = (1,1,1,1)
        _BaseMap ("Base Map", 2D) = "white" {}
        _ShadowTint ("Shadow Tint", Color) = (0.55, 0.58, 0.68, 1)
        _RampThreshold ("Ramp Threshold", Range(0,1)) = 0.52
        _RampSmooth ("Ramp Smoothness", Range(0.001,0.5)) = 0.05
        _RimColor ("Rim Color", Color) = (1, 0.97, 0.9, 1)
        _RimStrength ("Rim Strength", Range(0,1)) = 0.16
        _RimPower ("Rim Power", Range(0.5,8)) = 3.5
        _SpecStrength ("Toon Spec Strength", Range(0,1)) = 0
        _OutlineColor ("Outline Color", Color) = (0.13, 0.1, 0.1, 1)
        _OutlineWidth ("Outline Width", Range(0,10)) = 1.5
        _UseVertexColor ("Use Vertex Color", Float) = 0
        _Emission ("Emission", Range(0,4)) = 0
        [NoScaleOffset] _DetailArray ("Detail Layers (vertex alpha picks one)", 2DArray) = "" {}
        _HasDetail ("Has Detail", Float) = 0
        _DetailStrength ("Detail Strength", Range(0,1.5)) = 1
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" "UniversalMaterialType"="Lit" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half4 _ShadowTint;
            half _RampThreshold;
            half _RampSmooth;
            half4 _RimColor;
            half _RimStrength;
            half _RimPower;
            half _SpecStrength;
            half4 _OutlineColor;
            float _OutlineWidth;
            half _UseVertexColor;
            half _Emission;
            half _HasDetail;
            half _DetailStrength;
        CBUFFER_END

        // GPU Resident Drawer (BatchRendererGroup) support, as URP's LitInput.hlsl does it. Nothing is set per instance:
        // the "with default" access reads the material's own value from the constant buffer above. A shader needs at
        // least one block like this to be drawn by the GPU Resident Drawer; the DOTS_INSTANCING_ON variant comes from
        // DOTS.hlsl, included in every pass.
        #ifdef UNITY_DOTS_INSTANCING_ENABLED
            UNITY_DOTS_INSTANCING_START(MaterialPropertyMetadata)
                UNITY_DOTS_INSTANCED_PROP(float4, _BaseColor)
            UNITY_DOTS_INSTANCING_END(MaterialPropertyMetadata)

            static float4 unity_DOTS_Sampled_BaseColor;
            void SetupDOTSToonMaterialPropertyCaches()
            {
                unity_DOTS_Sampled_BaseColor = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _BaseColor);
            }
            #undef UNITY_SETUP_DOTS_MATERIAL_PROPERTY_CACHES
            #define UNITY_SETUP_DOTS_MATERIAL_PROPERTY_CACHES() SetupDOTSToonMaterialPropertyCaches()
            #define _BaseColor unity_DOTS_Sampled_BaseColor
        #endif

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);
        TEXTURE2D_ARRAY(_DetailArray);
        SAMPLER(sampler_DetailArray);

        // per detail layer (see DetailTextures.Layers): tiles per metre and how strongly it shows
        static const float kDetailTiles[16] = { 0.9, 0.55, 0.4, 0.22, 0.55, 0.5, 0.8, 0.6, 1.4, 0.6, 0.5, 0.35, 0.3, 0.3, 0.5, 0.5 };
        static const float kDetailAmount[16] = { 0.9, 0.5, 0.85, 0.6, 0.6, 0.75, 0.8, 0.65, 0.5, 0.6, 0.85, 0.85, 0.6, 0.5, 0.5, 0.5 };

        // world-space triplanar sample of one detail layer (0.5 = no change)
        half DetailSample(float3 posWS, float3 nWS, float layer, float tiles)
        {
            float3 w = pow(abs(nWS), 4.0);
            w /= (w.x + w.y + w.z + 1e-5);
            float3 p = posWS * tiles;
            half x = SAMPLE_TEXTURE2D_ARRAY(_DetailArray, sampler_DetailArray, p.zy, layer).r;
            half y = SAMPLE_TEXTURE2D_ARRAY(_DetailArray, sampler_DetailArray, p.xz, layer).r;
            half z = SAMPLE_TEXTURE2D_ARRAY(_DetailArray, sampler_DetailArray, p.xy, layer).r;
            return x * w.x + y * w.y + z * w.z;
        }
        ENDHLSL

        // ---------------------------------------------------------------- Forward (toon lighting)
        Pass
        {
            Name "ToonForward"
            Tags { "LightMode"="UniversalForward" }
            Cull Back
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                half4  color      : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS   : TEXCOORD2;
                half4  color      : TEXCOORD3;
                half   fogFactor  : TEXCOORD4;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert (Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                VertexPositionInputs pos = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = pos.positionCS;
                o.positionWS = pos.positionWS;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                o.color = v.color;
                o.fogFactor = ComputeFogFactor(pos.positionCS.z);
                return o;
            }

            half ToonRamp(half value)
            {
                return smoothstep(_RampThreshold - _RampSmooth, _RampThreshold + _RampSmooth, value);
            }

            half4 frag (Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                half4 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv) * _BaseColor;
                albedo.rgb *= lerp(half3(1,1,1), i.color.rgb, _UseVertexColor);

                float3 n = normalize(i.normalWS);
                // merged meshes: vertex alpha picks a surface (brick, slate, wood...) from the detail array
                if (_HasDetail > 0.5 && _UseVertexColor > 0.5 && i.color.a < 0.97)
                {
                    int layer = (int)floor(i.color.a * 16.0);
                    half fade = 1.0 - smoothstep(40.0, 85.0, distance(i.positionWS, _WorldSpaceCameraPos));
                    if (fade > 0.001)
                    {
                        half d = DetailSample(i.positionWS, n, layer, kDetailTiles[layer]);
                        albedo.rgb *= lerp(1.0, d * 2.0, kDetailAmount[layer] * _DetailStrength * fade);
                    }
                }
                float3 viewDir = GetWorldSpaceNormalizeViewDir(i.positionWS);
                float4 shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                Light mainLight = GetMainLight(shadowCoord);

                half ndl = dot(n, mainLight.direction) * 0.5h + 0.5h;
                half lit = ToonRamp(ndl) * smoothstep(0.3h, 0.7h, mainLight.shadowAttenuation);

                half3 ambient = SampleSH(n);
                float2 screenUV = GetNormalizedScreenSpaceUV(i.positionCS);
                half ao = 1.0h;
                #if defined(_SCREEN_SPACE_OCCLUSION)
                    AmbientOcclusionFactor aoFactor = GetScreenSpaceAmbientOcclusion(screenUV);
                    ao = aoFactor.indirectAmbientOcclusion;
                #endif

                half3 lightCol = mainLight.color;
                half3 shade = lerp(_ShadowTint.rgb, half3(1,1,1), lit);
                half3 color = albedo.rgb * (lightCol * shade * 0.85h + ambient * 0.7h * ao);

                // toon specular (for metal/plastic)
                float3 h = normalize(mainLight.direction + viewDir);
                half spec = smoothstep(0.93h, 0.96h, saturate(dot(n, h))) * _SpecStrength * lit;
                color += spec * lightCol;

                // rim light on the lit side
                half rim = pow(1.0h - saturate(dot(n, viewDir)), _RimPower) * _RimStrength;
                color += _RimColor.rgb * rim * (0.35h + 0.65h * lit);

                // additional lights (muzzle flash, lamps) - stepped too
                #if defined(_ADDITIONAL_LIGHTS)
                    uint lightCount = GetAdditionalLightsCount();
                    InputData inputData = (InputData)0;
                    inputData.positionWS = i.positionWS;
                    inputData.normalizedScreenSpaceUV = screenUV;
                    #if USE_CLUSTER_LIGHT_LOOP
                    [loop] for (uint li = 0; li < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); li++)
                    {
                        Light dl = GetAdditionalLight(li, i.positionWS, half4(1,1,1,1));
                        half dn = ToonRamp(dot(n, dl.direction) * 0.5h + 0.5h);
                        color += albedo.rgb * dl.color * dn * dl.distanceAttenuation * dl.shadowAttenuation;
                    }
                    #endif
                    LIGHT_LOOP_BEGIN(lightCount)
                        Light al = GetAdditionalLight(lightIndex, i.positionWS, half4(1,1,1,1));
                        half an = smoothstep(0.3h, 0.7h, dot(n, al.direction) * 0.5h + 0.5h);
                        color += albedo.rgb * al.color * an * al.distanceAttenuation * al.shadowAttenuation;
                    LIGHT_LOOP_END
                #endif

                color += albedo.rgb * _Emission;
                color = MixFog(color, i.fogFactor);
                return half4(color, 1);
            }
            ENDHLSL
        }

        // ---------------------------------------------------------------- Outline (inverted hull)
        Pass
        {
            Name "Outline"
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Front
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vertOutline
            #pragma fragment fragOutline
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                half4  color      : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half fogFactor : TEXCOORD0;
                half3 outlineColor : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vertOutline (Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 posWS = TransformObjectToWorld(v.positionOS.xyz);
                float3 nWS = normalize(TransformObjectToWorldNormal(v.normalOS));
                float dist = distance(posWS, _WorldSpaceCameraPos);
                // roughly constant screen thickness up close, thinner and fading far away
                float width = _OutlineWidth * 0.0011 * min(dist, 22.0);
                width *= 1.0 - smoothstep(45.0, 75.0, dist);
                posWS += nWS * width;
                o.positionCS = TransformWorldToHClip(posWS);
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                // combined (vertex-coloured) meshes: darker shade of each part's own colour, like the per-material outline
                half3 vcOutline = lerp(v.color.rgb * 0.25h, half3(0.01h, 0.007h, 0.007h), 0.6h);
                o.outlineColor = lerp(_OutlineColor.rgb, vcOutline, _UseVertexColor);
                return o;
            }

            half4 fragOutline (Varyings i) : SV_Target
            {
                half3 c = MixFog(i.outlineColor, i.fogFactor);
                return half4(c, 1);
            }
            ENDHLSL
        }

        // ---------------------------------------------------------------- Shadow caster
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma vertex vertShadow
            #pragma fragment fragShadow
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings vertShadow (Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                float3 posWS = TransformObjectToWorld(v.positionOS.xyz);
                float3 nWS = TransformObjectToWorldNormal(v.normalOS);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 lightDir = normalize(_LightPosition - posWS);
                #else
                    float3 lightDir = _LightDirection;
                #endif
                float4 cs = TransformWorldToHClip(ApplyShadowBias(posWS, nWS, lightDir));
                o.positionCS = ApplyShadowClamping(cs);
                return o;
            }

            half4 fragShadow (Varyings i) : SV_Target { return 0; }
            ENDHLSL
        }

        // ---------------------------------------------------------------- Depth only
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma vertex vertDepth
            #pragma fragment fragDepth
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            struct Attributes { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings vertDepth (Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                return o;
            }
            half fragDepth (Varyings i) : SV_Target { return i.positionCS.z; }
            ENDHLSL
        }

        // ---------------------------------------------------------------- Depth + normals (SSAO etc.)
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma vertex vertDN
            #pragma fragment fragDN
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings vertDN (Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                return o;
            }

            half4 fragDN (Varyings i) : SV_Target
            {
                float3 normalWS = normalize(i.normalWS);
                #if defined(_GBUFFER_NORMALS_OCT)
                    float2 oct = PackNormalOctQuadEncode(normalWS);
                    float2 remapped = saturate(oct * 0.5 + 0.5);
                    return half4(PackFloat2To888(remapped), 0.0);
                #else
                    return half4(normalWS, 0.0);
                #endif
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
