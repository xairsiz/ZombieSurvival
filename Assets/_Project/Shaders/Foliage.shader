// Dead Valley's vegetation shader (rework 2, ART008: "realistic British trees ... with wind sway and LODs").
// One shader for both parts of a tree made by Tools/Blender/tree_gen.py:
//  - bark (_Leaves = 0): opaque, a Poly Haven bark photo tiled in metres along the branch (UV0), its normal and
//    roughness maps;
//  - leaves (_Leaves = 1): alpha-cut leaf cards from the leaf atlas (Tools/Blender/leaf_atlas.py), drawn two-sided,
//    with light shining through them when the camera looks towards the sun (translucency).
// Physically based on URP's UniversalFragmentPBR like ZS/Toon, so trees take the same sun, shadows, SSAO, fog and
// flashlight as the houses next to them (the owner: "follow ONE style").
// Per vertex from the generator: UV1.x = trunk sway weight, UV1.y = leaf flutter weight, COLOR.r = ambient
// occlusion inside the crown, COLOR.g = per-card hue jitter (0.5 neutral), COLOR.b = wind phase.
// Wind (research: the art-direction note's tree spec P0-5): the crown sways about 0.2 m at the top over a few
// seconds, leaves flutter about 5x faster with 2-5 cm amplitude; the global _DV_WindGust (DayNightCycle, 0 when
// unset) doubles both in a gale. Every pass bends the same way, so shadows and depth match the colour pass.
Shader "DV/Foliage"
{
    Properties
    {
        _BaseMap ("Albedo (bark photo or leaf atlas, A = leaf coverage)", 2D) = "white" {}
        _BaseColor ("Tint", Color) = (1,1,1,1)
        [Normal][NoScaleOffset] _BumpMap ("Normal Map", 2D) = "bump" {}
        _BumpScale ("Normal Strength", Range(0,2)) = 1
        [NoScaleOffset] _RoughMap ("Roughness (R)", 2D) = "white" {}
        _HasRoughMap ("Has Roughness Map", Float) = 0
        _Smoothness ("Smoothness (without a roughness map)", Range(0,1)) = 0.3
        _Leaves ("Leaves: alpha clip, translucency, flutter", Float) = 0
        _Cutoff ("Alpha Cutoff", Range(0,1)) = 0.45
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
        _Translucency ("Translucency", Range(0,2)) = 0.7
        _HueJitter ("Per-card hue and value jitter", Range(0,0.4)) = 0.12
        _AOStrength ("Crown occlusion (vertex colour)", Range(0,1)) = 1
        _WindSway ("Crown sway at the top, metres", Range(0,1)) = 0.2
        _WindFlutter ("Leaf flutter, metres", Range(0,0.2)) = 0.035
        _WindSpeed ("Wind speed", Range(0,4)) = 1
    }

    SubShader
    {
        Tags { "RenderType"="TransparentCutout" "RenderPipeline"="UniversalPipeline" "Queue"="AlphaTest" "UniversalMaterialType"="Lit" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half _BumpScale;
            half _HasRoughMap;
            half _Smoothness;
            half _Leaves;
            half _Cutoff;
            half _Cull;
            half _Translucency;
            half _HueJitter;
            half _AOStrength;
            half _WindSway;
            half _WindFlutter;
            half _WindSpeed;
        CBUFFER_END

        #ifdef UNITY_DOTS_INSTANCING_ENABLED
            UNITY_DOTS_INSTANCING_START(MaterialPropertyMetadata)
                UNITY_DOTS_INSTANCED_PROP(float4, _BaseColor)
            UNITY_DOTS_INSTANCING_END(MaterialPropertyMetadata)
            static float4 unity_DOTS_Sampled_BaseColor;
            void SetupDOTSFoliageMaterialPropertyCaches()
            {
                unity_DOTS_Sampled_BaseColor = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _BaseColor);
            }
            #undef UNITY_SETUP_DOTS_MATERIAL_PROPERTY_CACHES
            #define UNITY_SETUP_DOTS_MATERIAL_PROPERTY_CACHES() SetupDOTSFoliageMaterialPropertyCaches()
            #define _BaseColor unity_DOTS_Sampled_BaseColor
        #endif

        TEXTURE2D(_BaseMap);    SAMPLER(sampler_BaseMap);
        TEXTURE2D(_BumpMap);    SAMPLER(sampler_BumpMap);
        TEXTURE2D(_RoughMap);   SAMPLER(sampler_RoughMap);

        // weather, set globally by DayNightCycle (0 when nothing has set them)
        float _DV_WindGust;
        float _DV_Wetness;

        // the tree's sway and the leaves' flutter, in object space (trees are only turned and scaled 0.85-1.15)
        float3 WindBend(float3 posOS, float3 normalOS, float2 w, half phase)
        {
            float3 origin = TransformObjectToWorld(float3(0, 0, 0));
            float seed = dot(origin.xz, float2(0.073, 0.051));
            float t = _Time.y * _WindSpeed;
            float k = 1.0 + saturate(_DV_WindGust);
            float s = sin(t * 0.85 + seed) * 0.6 + sin(t * 2.13 + seed * 1.7) * 0.22 + sin(t * 0.31 + seed * 0.5) * 0.4;
            float3 windOS = normalize(TransformWorldToObjectDir(normalize(float3(1.0, 0.0, 0.55))));
            float sway = s * _WindSway * k * w.x;
            posOS += windOS * sway;
            posOS.y -= abs(sway) * 0.12;
            float f = sin(t * 6.8 + phase * 6.2831 + posOS.y * 0.9) * 0.7 + sin(t * 10.7 + phase * 12.57) * 0.3;
            posOS += normalOS * (f * _WindFlutter * k * w.y);
            posOS.xz += windOS.xz * (f * _WindFlutter * 0.5 * k * w.y);
            return posOS;
        }

        void ClipLeaf(float2 uv)
        {
            if (_Leaves > 0.5)
                clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv).a * _BaseColor.a - _Cutoff);
        }
        ENDHLSL

        // ---------------------------------------------------------------- Forward (PBR)
        Pass
        {
            Name "FoliageForward"
            Tags { "LightMode"="UniversalForward" }
            Cull [_Cull]
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 tangentOS  : TANGENT;
                float2 uv         : TEXCOORD0;
                float2 wind       : TEXCOORD1;
                half4  color      : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS   : TEXCOORD2;
                float4 tangentWS  : TEXCOORD3;
                half4  color      : TEXCOORD4;
                half   fogFactor  : TEXCOORD5;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert (Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 p = WindBend(v.positionOS.xyz, v.normalOS, v.wind, v.color.b);
                VertexPositionInputs pos = GetVertexPositionInputs(p);
                o.positionCS = pos.positionCS;
                o.positionWS = pos.positionWS;
                VertexNormalInputs nrm = GetVertexNormalInputs(v.normalOS, v.tangentOS);
                o.normalWS = nrm.normalWS;
                o.tangentWS = float4(nrm.tangentWS, v.tangentOS.w * GetOddNegativeScale());
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                o.color = v.color;
                o.fogFactor = ComputeFogFactor(pos.positionCS.z);
                return o;
            }

            half4 frag (Varyings i, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                bool front = IS_FRONT_VFACE(face, true, false);
                half4 a = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv) * _BaseColor;
                bool leaves = _Leaves > 0.5;
                if (leaves) clip(a.a - _Cutoff);
                #if defined(LOD_FADE_CROSSFADE)
                    LODFadeCrossFade(i.positionCS);
                #endif

                // per-card variety: value and a slight hue turn towards yellow (old leaves) or blue-green
                half j = (i.color.g - 0.5h) * 2.0h * _HueJitter;
                half3 albedo = a.rgb * (1.0h + j * 0.7h);
                albedo.r *= 1.0h + j * 0.6h;
                albedo.b *= 1.0h - j * 0.4h;
                half ao = lerp(1.0h, i.color.r, _AOStrength);

                half3 nTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, i.uv), _BumpScale);
                // the back of a card shows the same leaves mirrored: turn the detail normal with it. The vertex normal
                // (the crown's, pointing out of the tree) stays, so a crown is lit as one mass from either side.
                if (!front) nTS.x = -nTS.x;
                float3 bitangent = i.tangentWS.w * cross(i.normalWS, i.tangentWS.xyz);
                float3 n = normalize(TransformTangentToWorld(nTS, half3x3(i.tangentWS.xyz, bitangent, i.normalWS)));

                half smooth = _HasRoughMap > 0.5 ? 1.0h - SAMPLE_TEXTURE2D(_RoughMap, sampler_RoughMap, i.uv).r : _Smoothness;
                // rain: bark darkens and shines, leaves shine a little (art bible wetness, porosity 0.2 on leaves)
                half wet = saturate(_DV_Wetness);
                albedo *= 1.0h - wet * (leaves ? 0.1h : 0.3h);
                smooth = lerp(smooth, leaves ? 0.6h : 0.7h, wet * 0.8h);

                InputData inputData = (InputData)0;
                inputData.positionWS = i.positionWS;
                inputData.positionCS = i.positionCS;
                inputData.normalWS = n;
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(i.positionWS);
                inputData.shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                inputData.fogCoord = InitializeInputDataFog(float4(i.positionWS, 1.0), i.fogFactor);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                inputData.shadowMask = half4(1, 1, 1, 1);
                inputData.bakedGI = SampleSH(n);

                SurfaceData s = (SurfaceData)0;
                s.albedo = albedo;
                s.alpha = 1.0h;
                s.metallic = 0.0h;
                s.smoothness = saturate(smooth);
                s.occlusion = ao;
                s.normalTS = half3(0, 0, 1);
                half4 color = UniversalFragmentPBR(inputData, s);

                // light through the leaves: looking towards the sun (Fresnel-free view term) and the lit side's
                // light reaching the shaded side of a card
                if (leaves)
                {
                    Light sun = GetMainLight(inputData.shadowCoord, inputData.positionWS, inputData.shadowMask);
                    half3 L = sun.direction;
                    half through = pow(saturate(dot(inputData.viewDirectionWS, -L)), 4.0h) * 0.9h + saturate(dot(-n, L)) * 0.3h;
                    color.rgb += albedo * sun.color * (sun.shadowAttenuation * sun.distanceAttenuation * through * _Translucency * ao);
                }

                color.rgb = MixFog(color.rgb, inputData.fogCoord);
                return half4(color.rgb, 1);
            }
            ENDHLSL
        }

        // ---------------------------------------------------------------- Shadows (bent and cut like the colour)
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull [_Cull]

            HLSLPROGRAM
            #pragma vertex vertShadow
            #pragma fragment fragShadow
            #pragma multi_compile_instancing
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float2 wind : TEXCOORD1; half4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings vertShadow (Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                float3 posWS = TransformObjectToWorld(WindBend(v.positionOS.xyz, v.normalOS, v.wind, v.color.b));
                float3 nWS = TransformObjectToWorldNormal(v.normalOS);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 lightDir = normalize(_LightPosition - posWS);
                #else
                    float3 lightDir = _LightDirection;
                #endif
                o.positionCS = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(posWS, nWS, lightDir)));
                return o;
            }

            half4 fragShadow (Varyings i) : SV_Target
            {
                ClipLeaf(i.uv);
                #if defined(LOD_FADE_CROSSFADE)
                    LODFadeCrossFade(i.positionCS);
                #endif
                return 0;
            }
            ENDHLSL
        }

        // ---------------------------------------------------------------- Depth only (depth priming, SSAO)
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On
            ColorMask R
            Cull [_Cull]

            HLSLPROGRAM
            #pragma vertex vertDepth
            #pragma fragment fragDepth
            #pragma multi_compile_instancing
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float2 wind : TEXCOORD1; half4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings vertDepth (Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(WindBend(v.positionOS.xyz, v.normalOS, v.wind, v.color.b));
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                return o;
            }
            half fragDepth (Varyings i) : SV_Target
            {
                ClipLeaf(i.uv);
                #if defined(LOD_FADE_CROSSFADE)
                    LODFadeCrossFade(i.positionCS);
                #endif
                return i.positionCS.z;
            }
            ENDHLSL
        }

        // ---------------------------------------------------------------- Depth + normals (SSAO)
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            ZWrite On
            Cull [_Cull]

            HLSLPROGRAM
            #pragma vertex vertDN
            #pragma fragment fragDN
            #pragma multi_compile_instancing
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float2 wind : TEXCOORD1; half4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float2 uv : TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings vertDN (Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(WindBend(v.positionOS.xyz, v.normalOS, v.wind, v.color.b));
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                return o;
            }

            half4 fragDN (Varyings i) : SV_Target
            {
                ClipLeaf(i.uv);
                #if defined(LOD_FADE_CROSSFADE)
                    LODFadeCrossFade(i.positionCS);
                #endif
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
