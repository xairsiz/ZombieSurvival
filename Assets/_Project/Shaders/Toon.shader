// Dead Valley's stylised-lit shader (the name ZS/Toon is kept so every generated material still finds it).
// Since the overhaul of 2026-11-29 (ART002 art direction, ART004 light):
// - a soft, painterly terminator from the main light with real soft shadows (no hard cel step)
// - ambient from the environment, darkened by SSAO (indirect and direct)
// - a soft specular plus the sky reflected at grazing angles (Fresnel), scaled by _SpecStrength
// - a faint rim; no outline pass any more (outlines are retired)
// - triplanar detail layers for merged meshes; additional lights in Forward and Forward+
Shader "ZS/Toon"
{
    Properties
    {
        _BaseColor ("Base Color", Color) = (1,1,1,1)
        _BaseMap ("Base Map", 2D) = "white" {}
        [NoScaleOffset][Normal] _BumpMap ("Normal Map (characters, ZOM003)", 2D) = "bump" {}
        _BumpScale ("Normal Strength", Range(0,2)) = 1
        _HasBumpMap ("Has Normal Map", Float) = 0
        _AlphaClip ("Alpha Clip (hair, torn cloth)", Float) = 0
        _Cutoff ("Alpha Cutoff", Range(0,1)) = 0.5
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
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
        [NoScaleOffset] _DetailNormalArray ("Detail Normals (RG, same layers)", 2DArray) = "" {}
        _HasDetailNormal ("Has Detail Normals", Float) = 0
        _DetailLayer ("Detail Layer for non-merged meshes (-1 = none)", Float) = -1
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
            half _HasDetailNormal;
            half _DetailLayer;
            half _BumpScale;
            half _HasBumpMap;
            half _AlphaClip;
            half _Cutoff;
            half _Cull;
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
        TEXTURE2D(_BumpMap);
        SAMPLER(sampler_BumpMap);

        // alpha-tested cut-outs (hair cards, torn cloth): every pass clips the same way, so shadows, depth and SSAO
        // see the same holes as the colour pass. A uniform branch: opaque materials skip the texture read.
        void ClipAlpha(float2 uv)
        {
            if (_AlphaClip > 0.5)
                clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv).a * _BaseColor.a - _Cutoff);
        }
        TEXTURE2D_ARRAY(_DetailArray);
        SAMPLER(sampler_DetailArray);
        TEXTURE2D_ARRAY(_DetailNormalArray);
        SAMPLER(sampler_DetailNormalArray);

        // per detail layer (see DetailTextures.Layers): tiles per metre, how strongly the colour detail shows, and
        // how strongly its normal map bends the light (ART005). Layer 4 (concrete) became paving slabs: 0.35/m
        // gives about 0.6 m slabs, the British size.
        static const float kDetailTiles[16] = { 0.9, 0.55, 0.4, 0.22, 0.35, 0.5, 0.8, 0.6, 1.4, 0.6, 0.5, 0.35, 0.3, 0.3, 0.5, 0.5 };
        static const float kDetailAmount[16] = { 0.9, 0.5, 0.85, 0.6, 0.6, 0.75, 0.8, 0.65, 0.5, 0.6, 0.85, 0.85, 0.6, 0.5, 0.5, 0.5 };
        static const float kNormalAmount[16] = { 1.0, 0.7, 0.8, 0.5, 0.65, 0.5, 0.9, 0.6, 0.4, 0.3, 1.0, 0.8, 0.7, 0.7, 0.5, 0.5 };

        half3 UnpackDetailNormal(half2 rg, half amount)
        {
            half2 xy = (rg * 2.0h - 1.0h) * amount;
            return half3(xy, sqrt(saturate(1.0h - dot(xy, xy))));
        }

        // World-space triplanar normal mapping with the whiteout blend (Ben Golus, "Normal Mapping for a Triplanar
        // Shader"). The planes use the same unflipped UVs as DetailSample (zy, xz, xy), so the relief always lines
        // up with the colour detail and needs no axis-sign correction.
        float3 DetailNormal(float3 posWS, float3 nWS, float layer, float tiles, half amount)
        {
            float3 w = pow(abs(nWS), 4.0);
            w /= (w.x + w.y + w.z + 1e-5);
            float3 p = posWS * tiles;
            half3 tx = UnpackDetailNormal(SAMPLE_TEXTURE2D_ARRAY(_DetailNormalArray, sampler_DetailNormalArray, p.zy, layer).rg, amount);
            half3 ty = UnpackDetailNormal(SAMPLE_TEXTURE2D_ARRAY(_DetailNormalArray, sampler_DetailNormalArray, p.xz, layer).rg, amount);
            half3 tz = UnpackDetailNormal(SAMPLE_TEXTURE2D_ARRAY(_DetailNormalArray, sampler_DetailNormalArray, p.xy, layer).rg, amount);
            tx = half3(tx.xy + nWS.zy, abs(tx.z) * nWS.x);
            ty = half3(ty.xy + nWS.xz, abs(ty.z) * nWS.y);
            tz = half3(tz.xy + nWS.xy, abs(tz.z) * nWS.z);
            return normalize(tx.zyx * w.x + ty.xzy * w.y + tz.xyz * w.z);
        }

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
            Cull [_Cull]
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
                float4 tangentOS  : TANGENT;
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
                float4 tangentWS  : TEXCOORD5;     // xyz tangent, w bitangent sign (normal maps)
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
                VertexNormalInputs nrm = GetVertexNormalInputs(v.normalOS, v.tangentOS);
                o.normalWS = nrm.normalWS;
                o.tangentWS = float4(nrm.tangentWS, v.tangentOS.w * GetOddNegativeScale());
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                o.color = v.color;
                o.fogFactor = ComputeFogFactor(pos.positionCS.z);
                return o;
            }

            // Art direction 2026-11-29 (ART002/ART004): the hard two-tone cel step became a soft, painterly terminator.
            // Generated materials still carry the old 0.05 smoothness, so the softness has a floor here.
            half ToonRamp(half value)
            {
                half soft = max(_RampSmooth, 0.24h);
                return smoothstep(_RampThreshold - soft, _RampThreshold + soft, value);
            }

            half4 frag (Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                half4 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv) * _BaseColor;
                if (_AlphaClip > 0.5) clip(albedo.a - _Cutoff);
                albedo.rgb *= lerp(half3(1,1,1), i.color.rgb, _UseVertexColor);

                float3 n = normalize(i.normalWS);
                // the model's own normal map (the Mixamo zombies: cloth folds, wounds, ribs); uniform branch
                if (_HasBumpMap > 0.5)
                {
                    half3 nTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, i.uv), _BumpScale);
                    float3 bitangent = i.tangentWS.w * cross(i.normalWS, i.tangentWS.xyz);
                    n = normalize(TransformTangentToWorld(nTS, half3x3(i.tangentWS.xyz, bitangent, i.normalWS)));
                }
                // merged meshes: vertex alpha picks a surface (brick, slate, wood...) from the detail array
                // which surface: merged meshes carry it in vertex alpha; single-material meshes (the Blender props,
                // ART006) carry it in _DetailLayer
                float layerF = _UseVertexColor > 0.5 ? (i.color.a < 0.97 ? floor(i.color.a * 16.0) : -1.0) : _DetailLayer;
                if (_HasDetail > 0.5 && layerF >= 0.0)
                {
                    int layer = (int)layerF;
                    // 1024 layers with normals since ART005: they hold up further, so they fade later
                    half fade = 1.0 - smoothstep(55.0, 115.0, distance(i.positionWS, _WorldSpaceCameraPos));
                    if (fade > 0.001)
                    {
                        half d = DetailSample(i.positionWS, n, layer, kDetailTiles[layer]);
                        albedo.rgb *= lerp(1.0, d * 2.0, kDetailAmount[layer] * _DetailStrength * fade);
                        if (_HasDetailNormal > 0.5)
                            n = normalize(lerp(n, DetailNormal(i.positionWS, n, layer, kDetailTiles[layer], kNormalAmount[layer] * _DetailStrength), fade));
                    }
                }
                float3 viewDir = GetWorldSpaceNormalizeViewDir(i.positionWS);
                float4 shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                Light mainLight = GetMainLight(shadowCoord);

                half ndl = dot(n, mainLight.direction) * 0.5h + 0.5h;
                half lit = ToonRamp(ndl) * mainLight.shadowAttenuation;

                half3 ambient = SampleSH(n);
                float2 screenUV = GetNormalizedScreenSpaceUV(i.positionCS);
                half ao = 1.0h, directAO = 1.0h;
                #if defined(_SCREEN_SPACE_OCCLUSION)
                    AmbientOcclusionFactor aoFactor = GetScreenSpaceAmbientOcclusion(screenUV);
                    ao = aoFactor.indirectAmbientOcclusion;
                    directAO = aoFactor.directAmbientOcclusion;
                #endif

                half3 lightCol = mainLight.color;
                // shadow colour: the materials' old cool tint, pulled toward a neutral grey (the first overhaul build
                // showed purple shadows once the cool white balance and grade were stacked on it)
                half3 shadowTint = lerp(_ShadowTint.rgb, half3(0.6h, 0.61h, 0.64h), 0.65h);
                half3 shade = lerp(shadowTint, half3(1,1,1), lit);
                half3 color = albedo.rgb * (lightCol * shade * 0.85h * directAO + ambient * 0.78h * ao);

                // specular: a soft highlight that tightens with _SpecStrength (paint, glass, metal), plus the sky
                // reflected at grazing angles (Fresnel), so cars, glass and wet-looking surfaces pick up the sky
                float3 h = normalize(mainLight.direction + viewDir);
                half nv = saturate(dot(n, viewDir));
                half gloss = lerp(12.0h, 220.0h, _SpecStrength);
                half spec = pow(saturate(dot(n, h)), gloss) * _SpecStrength * lit * (gloss * 0.012h + 0.2h);
                color += spec * lightCol;
                half fresnel = 0.04h + 0.96h * pow(1.0h - nv, 5.0h);
                half3 env = GlossyEnvironmentReflection(reflect(-viewDir, n), 1.0h - _SpecStrength * 0.85h, ao);
                color += env * fresnel * _SpecStrength * 0.9h;

                // a faint rim on the lit side (much weaker than before: a strong rim made everything look like a toy)
                half rim = pow(1.0h - nv, _RimPower) * _RimStrength * 0.35h;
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

        // (The inverted-hull outline pass was removed on 2026-11-29: the art direction retires outlines and lets light
        //  carry the look, ART002. It also drew every object twice.)

        // ---------------------------------------------------------------- Shadow caster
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
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
            };

            Varyings vertShadow (Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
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

            half4 fragShadow (Varyings i) : SV_Target { ClipAlpha(i.uv); return 0; }
            ENDHLSL
        }

        // ---------------------------------------------------------------- Depth only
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
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings vertDepth (Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                return o;
            }
            half fragDepth (Varyings i) : SV_Target { ClipAlpha(i.uv); return i.positionCS.z; }
            ENDHLSL
        }

        // ---------------------------------------------------------------- Depth + normals (SSAO etc.)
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
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float2 uv : TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings vertDN (Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                return o;
            }

            half4 fragDN (Varyings i) : SV_Target
            {
                ClipAlpha(i.uv);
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
