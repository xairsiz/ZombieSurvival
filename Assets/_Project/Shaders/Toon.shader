// Dead Valley's world shader. The name ZS/Toon is kept so every generated material and every caller still finds it,
// but since the graphics remaster (2026-11-30) it is a physically based (GGX, metallic workflow) lit shader built on
// URP's own UniversalFragmentPBR: main light with cascaded soft shadows, Forward+ additional lights with shadows and
// cookies (the flashlight), reflection probes and the sky, SSAO, DBuffer decals (blood, bullet holes) and fog.
//
// What it adds on top of URP/Lit:
// - merged meshes pick a real surface (brick, render, slate, asphalt...) per vertex from texture arrays built by
//   Editor/DetailTextures.cs: albedo RGB + roughness A, and normal RG + AO B + height A, sampled triplanar at each
//   set's real-world size. The mesh's vertex colour still tints the surface: per layer, kTint says how much the vertex
//   colour (the builder's palette) replaces the photo's own colour. _LayerMapping picks the frame: 1 (the default
//   since rework 2) is object space in metres, so brick courses and slate rows follow a rotated house; 0 is world
//   space (the old behaviour; identical for meshes merged in world space); 2 uses the mesh's UV0 authored in metres.
// - grime: leak streaks down walls (ambientCG leak masks) and dirt at wall bases, per layer (kGrime).
// - wetness: the global _DV_Wetness darkens porous surfaces and raises their smoothness; _DV_Puddles fills flat
//   ground with standing water (mirror-smooth, flat). Both are driven by DayNightCycle / the weather.
// - the legacy toon properties (_SpecStrength, _RimStrength, _Emission, ...) still mean what callers expect:
//   _SpecStrength maps to smoothness, _Emission to an emissive glow for bloom, a faint rim stays on characters.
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
        _Smoothness ("Smoothness (-1 = from Spec Strength)", Range(-1,1)) = -1
        _Metallic ("Metallic", Range(0,1)) = 0
        _PaletteMode ("Palette Mode (1 = Base Color tints the surface layer like a vertex colour; MaterialLibrary.Surface)", Float) = 0
        _Grime ("Grime (leaks, wall-base dirt)", Range(0,2)) = 1
        [NoScaleOffset] _GrimeMap ("Grime Map (R, B leak streaks; G cloudy dirt)", 2D) = "black" {}
        _ShadowTint ("Shadow Tint (legacy, unused)", Color) = (0.55, 0.58, 0.68, 1)
        _RampThreshold ("Ramp Threshold (legacy, unused)", Range(0,1)) = 0.52
        _RampSmooth ("Ramp Smoothness (legacy, unused)", Range(0.001,0.5)) = 0.05
        _RimColor ("Rim Color", Color) = (1, 0.97, 0.9, 1)
        _RimStrength ("Rim Strength", Range(0,1)) = 0.16
        _RimPower ("Rim Power", Range(0.5,8)) = 3.5
        _SpecStrength ("Spec Strength (maps to smoothness)", Range(0,1)) = 0
        _OutlineColor ("Outline Color (legacy, unused)", Color) = (0.13, 0.1, 0.1, 1)
        _OutlineWidth ("Outline Width (legacy, unused)", Range(0,10)) = 1.5
        _UseVertexColor ("Use Vertex Color", Float) = 0
        _Emission ("Emission", Range(0,8)) = 0
        [NoScaleOffset] _DetailArray ("Surface layers: albedo RGB, roughness A", 2DArray) = "" {}
        _HasDetail ("Has Detail", Float) = 0
        _DetailStrength ("Detail Strength", Range(0,1.5)) = 1
        [NoScaleOffset] _DetailNormalArray ("Surface layers: normal RG, AO B, height A", 2DArray) = "" {}
        _HasDetailNormal ("Has Detail Normals", Float) = 0
        _DetailLayer ("Detail Layer for non-merged meshes (-1 = none)", Float) = -1
        _LayerMapping ("Surface layer mapping: 0 world triplanar, 1 object-space triplanar (default: follows a rotated house), 2 mesh UV0 in metres", Float) = 1
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" "UniversalMaterialType"="Lit" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        // LOD cross-fade (rework 3, item 17: the houses' windows and gutters popped at their LOD switches): every pass
        // compiles a LOD_FADE_CROSSFADE variant and dithers its fragments out with URP's screen-space pattern while a
        // LOD group fades (the kit's groups use LODFadeMode.CrossFade, animated)
        #if defined(LOD_FADE_CROSSFADE)
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
            #define ZS_LOD_CROSSFADE(positionCS) LODFadeCrossFade(positionCS)
        #else
            #define ZS_LOD_CROSSFADE(positionCS)
        #endif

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
            half _Smoothness;
            half _Metallic;
            half _Grime;
            half _PaletteMode;
            half _LayerMapping;
        CBUFFER_END

        // GPU Resident Drawer (BatchRendererGroup) support, as URP's LitInput.hlsl does it. Nothing is set per instance:
        // the "with default" access reads the material's own value from the constant buffer above.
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
        ENDHLSL

        // ---------------------------------------------------------------- Forward (PBR)
        Pass
        {
            Name "ToonForward"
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
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _DBUFFER_MRT1 _DBUFFER_MRT2 _DBUFFER_MRT3
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DBuffer.hlsl"

            TEXTURE2D_ARRAY(_DetailArray);
            SAMPLER(sampler_DetailArray);
            TEXTURE2D_ARRAY(_DetailNormalArray);
            SAMPLER(sampler_DetailNormalArray);
            TEXTURE2D(_GrimeMap);
            SAMPLER(sampler_GrimeMap);

            // weather, set globally by DayNightCycle (0 when nothing has set them: dry)
            float _DV_Wetness;
            float _DV_Puddles;

            // Per surface layer, in the order of DetailTextures.Layers (keep in sync):
            //  0 brick, 1 render (roughcast), 2 roof slate, 3 asphalt, 4 paving slabs, 5 wood floor, 6 planks,
            //  7 painted metal, 8 fabric, 9 wallpaper, 10 stone wall, 11 rubble, 12 mud, 13 grass, 14 plaster,
            //  15 painted wood, 16 rust, 17 kerb/raw concrete, 18 concrete wall
            // tiles per metre = 1 / the set's real-world size (Poly Haven's measured dimensions)
            static const float kTiles[32]  = { 1.0, 0.556, 0.333, 0.333, 0.556, 0.5, 0.5, 0.5, 1.667, 0.4, 0.4, 0.5, 0.77, 0.5, 0.5, 1.31, 0.455, 0.81, 0.369,
                                               0.5,0.5,0.5,0.5,0.5,0.5,0.5,0.5,0.5,0.5,0.5,0.5,0.5 };
            // how much the vertex colour (palette) replaces the photo's own colour
            static const half kTint[32]    = { 0.35, 0.8, 0.15, 0.12, 0.25, 0.4, 0.35, 0.85, 0.8, 0.6, 0.2, 0.2, 0.2, 0.3, 0.85, 0.85, 0.15, 0.2, 0.3,
                                               0.5,0.5,0.5,0.5,0.5,0.5,0.5,0.5,0.5,0.5,0.5,0.5,0.5 };
            // wetness (art bible A8, after Lagarde): how much rain reaches the surface (0 = indoor surfaces), its
            // porosity (how much it darkens: render and brick 0.8, slate 0.3, metal and glass 0) and its wet smoothness
            static const half kWet[32]     = { 1.0, 1.0, 1.0, 1.0, 1.0, 0.0, 0.8, 1.0, 0.0, 0.0, 1.0, 1.0, 1.0, 1.0, 0.0, 0.9, 1.0, 1.0, 1.0,
                                               0,0,0,0,0,0,0,0,0,0,0,0,0 };
            static const half kPorosity[32] = { 0.8, 0.8, 0.3, 0.7, 0.7, 0.0, 0.7, 0.0, 0.0, 0.0, 0.6, 0.7, 0.9, 0.5, 0.0, 0.3, 0.5, 0.7, 0.7,
                                               0,0,0,0,0,0,0,0,0,0,0,0,0 };
            static const half kWetSmooth[32] = { 0.55, 0.5, 0.78, 0.75, 0.7, 0.5, 0.5, 0.85, 0.3, 0.3, 0.6, 0.55, 0.65, 0.45, 0.4, 0.6, 0.4, 0.65, 0.55,
                                               0.5,0.5,0.5,0.5,0.5,0.5,0.5,0.5,0.5,0.5,0.5,0.5,0.5 };
            // leak streaks and wall-base dirt
            static const half kGrime[32]   = { 0.8, 1.0, 0.3, 0.0, 0.0, 0.0, 0.5, 0.7, 0.0, 0.3, 0.7, 0.0, 0.0, 0.0, 0.35, 0.6, 0.3, 0.4, 1.0,
                                               0,0,0,0,0,0,0,0,0,0,0,0,0 };
            // albedo scale per layer: wet tarmac must be the darkest large area by day (art bible: 45-55 sRGB)
            static const half kAlbedo[32]  = { 1.0, 1.0, 0.9, 0.6, 0.9, 1.0, 1.0, 1.0, 1.0, 1.0, 0.9, 1.0, 0.9, 0.9, 1.0, 1.0, 1.0, 0.9, 1.0,
                                               1,1,1,1,1,1,1,1,1,1,1,1,1 };
            static const half kMetal[32]   = { 0, 0, 0, 0, 0, 0, 0, 0.0, 0, 0, 0, 0, 0, 0, 0, 0, 0.25, 0, 0,
                                               0,0,0,0,0,0,0,0,0,0,0,0,0 };
            static const half kNormal[32]  = { 1.0, 0.9, 1.0, 0.8, 0.9, 0.7, 1.0, 0.8, 0.6, 0.6, 1.0, 1.0, 0.9, 0.7, 0.6, 0.9, 1.0, 1.0, 0.9,
                                               1,1,1,1,1,1,1,1,1,1,1,1,1 };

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
                float  objY       : TEXCOORD6;     // height above the mesh origin (wall-base dirt)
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
                o.objY = v.positionOS.y;
                return o;
            }

            half3 UnpackRG(half2 rg, half amount)
            {
                half2 xy = (rg * 2.0h - 1.0h) * amount;
                return half3(xy, sqrt(saturate(1.0h - dot(xy, xy))));
            }

            // World-space triplanar sampling of one surface layer: albedo+roughness and normal+AO+height, with the
            // whiteout normal blend (Ben Golus, "Normal Mapping for a Triplanar Shader"). Planes with almost no weight
            // are skipped (building walls are axis-aligned, so most pixels read one plane). Samples inside the branches
            // use explicit gradients (dpx, dpy: screen derivatives of the world position, taken outside any branch).
            void SampleLayer(float3 posWS, float3 dpx, float3 dpy, float3 nWS, float layer, float tiles, half nAmount, bool wantNormal,
                             out half4 alb, out half2 aoHeight, out float3 nOut)
            {
                float3 w = pow(abs(nWS), 4.0);
                w /= (w.x + w.y + w.z + 1e-5);
                float3 p = posWS * tiles;
                float3 gx = dpx * tiles, gy = dpy * tiles;
                alb = 0; aoHeight = 0;
                float3 nx = 0, ny = 0, nz = 0;
                UNITY_BRANCH if (w.x > 0.02)
                {
                    alb += SAMPLE_TEXTURE2D_ARRAY_GRAD(_DetailArray, sampler_DetailArray, p.zy, layer, gx.zy, gy.zy) * w.x;
                    half4 m = SAMPLE_TEXTURE2D_ARRAY_GRAD(_DetailNormalArray, sampler_DetailNormalArray, p.zy, layer, gx.zy, gy.zy);
                    aoHeight += m.ba * w.x;
                    half3 t = UnpackRG(m.rg, nAmount);
                    t = half3(t.xy + nWS.zy, abs(t.z) * nWS.x);
                    nx = t.zyx * w.x;
                }
                UNITY_BRANCH if (w.y > 0.02)
                {
                    alb += SAMPLE_TEXTURE2D_ARRAY_GRAD(_DetailArray, sampler_DetailArray, p.xz, layer, gx.xz, gy.xz) * w.y;
                    half4 m = SAMPLE_TEXTURE2D_ARRAY_GRAD(_DetailNormalArray, sampler_DetailNormalArray, p.xz, layer, gx.xz, gy.xz);
                    aoHeight += m.ba * w.y;
                    half3 t = UnpackRG(m.rg, nAmount);
                    t = half3(t.xy + nWS.xz, abs(t.z) * nWS.y);
                    ny = t.xzy * w.y;
                }
                UNITY_BRANCH if (w.z > 0.02)
                {
                    alb += SAMPLE_TEXTURE2D_ARRAY_GRAD(_DetailArray, sampler_DetailArray, p.xy, layer, gx.xy, gy.xy) * w.z;
                    half4 m = SAMPLE_TEXTURE2D_ARRAY_GRAD(_DetailNormalArray, sampler_DetailNormalArray, p.xy, layer, gx.xy, gy.xy);
                    aoHeight += m.ba * w.z;
                    half3 t = UnpackRG(m.rg, nAmount);
                    t = half3(t.xy + nWS.xy, abs(t.z) * nWS.z);
                    nz = t.xyz * w.z;
                }
                // renormalise the weights of the planes that were read
                float wsum = (w.x > 0.02 ? w.x : 0) + (w.y > 0.02 ? w.y : 0) + (w.z > 0.02 ? w.z : 0);
                alb /= max(wsum, 1e-4);
                aoHeight /= max(wsum, 1e-4);
                nOut = wantNormal ? normalize(nx + ny + nz) : nWS;
            }

            half Luma(half3 c) { return dot(c, half3(0.2126h, 0.7152h, 0.0722h)); }

            half4 frag (Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                ZS_LOD_CROSSFADE(i.positionCS);
                half4 baseTex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
                // rework 2 material library (MaterialLibrary.Surface): the base colour is the palette that tints the
                // photo layer, as the builders' vertex colours do; older materials keep multiplying by it
                bool paletteMode = _PaletteMode > 0.5;
                half4 albedo = baseTex * (paletteMode ? half4(1, 1, 1, _BaseColor.a) : _BaseColor);
                if (_AlphaClip > 0.5) clip(albedo.a - _Cutoff);
                bool useVC = _UseVertexColor > 0.5;
                half3 tint = useVC ? i.color.rgb : (paletteMode ? _BaseColor.rgb : half3(1, 1, 1));

                float3 nGeo = normalize(i.normalWS);
                float3 n = nGeo;
                // the model's own normal map (the Mixamo zombies: cloth folds, wounds, ribs); uniform branch
                if (_HasBumpMap > 0.5)
                {
                    half3 nTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, i.uv), _BumpScale);
                    float3 bitangent = i.tangentWS.w * cross(i.normalWS, i.tangentWS.xyz);
                    n = normalize(TransformTangentToWorld(nTS, half3x3(i.tangentWS.xyz, bitangent, i.normalWS)));
                }

                // defaults for surfaces without a layer: painted, plastic, skin, cloth; _SpecStrength = how glossy
                half smoothFromSpec = lerp(0.2h, 0.92h, saturate(_SpecStrength));
                half smooth = _Smoothness >= 0 ? _Smoothness : smoothFromSpec;
                half metallic = _Metallic;
                half occlusion = 1.0h;
                half height = 0.5h;
                half wetAffinity = 0.3h, porosity = 0.0h, wetSmooth = 0.6h;
                half grime = 0.0h;
                half3 col = albedo.rgb * tint;
                bool layered = false;
                // screen derivatives for every sample taken inside a branch below
                float3 dpx = ddx(i.positionWS), dpy = ddy(i.positionWS);
                float2 duvx = ddx(i.uv), duvy = ddy(i.uv);

                // merged meshes carry the surface in vertex alpha (32 levels); single-material meshes in _DetailLayer
                float layerF = useVC ? (i.color.a < 0.97 ? floor(i.color.a * 32.0) : -1.0) : _DetailLayer;
                if (_HasDetail > 0.5 && layerF >= 0.0)
                {
                    layered = true;
                    int L = (int)layerF;
                    float dist = distance(i.positionWS, _WorldSpaceCameraPos);
                    // the layer's average colour: its last mip level (1x1)
                    half3 mean = SAMPLE_TEXTURE2D_ARRAY_LOD(_DetailArray, sampler_DetailArray, float2(0.5, 0.5), layerF, 12).rgb;
                    half4 a = half4(mean, 0.75h);
                    half2 aoh = half2(1.0h, 0.5h);
                    float3 nd = n;
                    UNITY_BRANCH if (dist < 170.0)
                    {
                        // _LayerMapping (rework 2, for the buildings stream's rotated kit meshes): 0 world-space
                        // triplanar (merged town meshes); 1 object-space triplanar in metres, so brick courses and slate
                        // rows follow a turned house instead of the world axes; 2 the mesh's own UV0, authored in metres
                        UNITY_BRANCH if (_LayerMapping > 1.5)
                        {
                            float2 uvm = i.uv * kTiles[L];
                            a = SAMPLE_TEXTURE2D_ARRAY_GRAD(_DetailArray, sampler_DetailArray, uvm, layerF, duvx * kTiles[L], duvy * kTiles[L]);
                            UNITY_BRANCH if (_HasDetailNormal > 0.5)
                            {
                                half4 m = SAMPLE_TEXTURE2D_ARRAY_GRAD(_DetailNormalArray, sampler_DetailNormalArray, uvm, layerF, duvx * kTiles[L], duvy * kTiles[L]);
                                aoh = m.ba;
                                half3 t = UnpackRG(m.rg, kNormal[L] * _DetailStrength);
                                float3 bit = i.tangentWS.w * cross(i.normalWS, i.tangentWS.xyz);
                                nd = normalize(TransformTangentToWorld(t, half3x3(i.tangentWS.xyz, bit, i.normalWS)));
                            }
                        }
                        else UNITY_BRANCH if (_LayerMapping > 0.5)
                        {
                            float4x4 o2w = GetObjectToWorldMatrix();
                            float3 sc = float3(length(o2w._m00_m10_m20), length(o2w._m01_m11_m21), length(o2w._m02_m12_m22));
                            float3x3 w2o = (float3x3)GetWorldToObjectMatrix();
                            float3 pOS = TransformWorldToObject(i.positionWS) * sc;
                            float3 nOS = normalize(mul(w2o, n) * sc);
                            float3 ndOS;
                            SampleLayer(pOS, mul(w2o, dpx) * sc, mul(w2o, dpy) * sc, nOS, layerF, kTiles[L], kNormal[L] * _DetailStrength, _HasDetailNormal > 0.5, a, aoh, ndOS);
                            // the mapping frame is the object's rotation only (scale divided out): back to world
                            nd = TransformObjectToWorldNormal(ndOS * sc);
                        }
                        else
                            SampleLayer(i.positionWS, dpx, dpy, n, layerF, kTiles[L], kNormal[L] * _DetailStrength, _HasDetailNormal > 0.5, a, aoh, nd);
                        // far away the layer settles to its average (no tiling, no shimmer)
                        half far = smoothstep(110.0, 170.0, dist);
                        a = lerp(a, half4(mean, a.a), far);
                        nd = normalize(lerp(nd, n, far));
                    }
                    // palette tint: the photo's light and dark detail around the vertex colour, kept in the bible's range
                    half3 pal = lerp(Luma(tint).xxx, tint, 0.85h) * 0.92h;
                    half3 tinted = a.rgb / max(mean, 0.03h) * pal;
                    half3 surf = lerp(a.rgb, tinted, kTint[L]);
                    col = albedo.rgb * surf * kAlbedo[L];
                    // roughness from the set; glossy materials (paint, glass) keep their gloss
                    smooth = max(1.0h - a.a, smoothFromSpec * saturate(_SpecStrength * 2.5h - 0.1h));
                    occlusion = lerp(1.0h, aoh.x, 0.85h);
                    // rework 2: URP applies occlusion to ambient light only, so mortar joints and slate edges went flat
                    // in the sun and the torch. A share of the layer's AO darkens the albedo itself, standing in for
                    // micro-shadowing (research P0-4, SRP Core ComputeMicroShadowing) at no extra cost.
                    col *= lerp(1.0h, aoh.x, 0.4h);
                    height = aoh.y;
                    n = nd;
                    metallic = max(metallic, kMetal[L]);
                    wetAffinity = kWet[L];
                    porosity = kPorosity[L];
                    wetSmooth = kWetSmooth[L];
                    grime = kGrime[L];
                }

                // grime on walls: leak streaks from above, a cloudy wash, and dirt splashed at the base
                half vert = saturate(1.0h - abs(nGeo.y) * 1.6h);
                bool alongZ = abs(nGeo.x) > abs(nGeo.z);
                float u = alongZ ? i.positionWS.z : i.positionWS.x;
                float dux = alongZ ? dpx.z : dpx.x, duy = alongZ ? dpy.z : dpy.x;
                UNITY_BRANCH if (grime * _Grime > 0.01 && vert > 0.01)
                {
                    float2 uvA = float2(u / 3.4, i.positionWS.y / 3.1);
                    float2 uvB = float2(u / 17.0 + i.positionWS.y * 0.013, i.positionWS.y / 29.0 + u * 0.007);
                    half4 gA = SAMPLE_TEXTURE2D_GRAD(_GrimeMap, sampler_GrimeMap, uvA, float2(dux / 3.4, dpx.y / 3.1), float2(duy / 3.4, dpy.y / 3.1));
                    half4 gB = SAMPLE_TEXTURE2D_GRAD(_GrimeMap, sampler_GrimeMap, uvB, float2(dux / 17.0, dpx.y / 29.0), float2(duy / 17.0, dpy.y / 29.0));
                    half leaks = lerp(gA.r, gA.b, step(0.5h, gB.g)) * smoothstep(0.25h, 0.75h, gB.g + 0.2h);
                    half baseDirt = (1.0h - smoothstep(0.0h, 0.75h, i.objY)) * step(-0.4h, i.objY);
                    half g = saturate(leaks * 0.85h + gB.g * 0.25h + baseDirt * 0.8h) * grime * _Grime * vert;
                    col *= lerp(half3(1, 1, 1), half3(0.55h, 0.52h, 0.47h), g);
                    smooth *= 1.0h - 0.35h * g;
                    occlusion *= 1.0h - 0.25h * baseDirt * grime;
                }

                // wet weather: porous surfaces darken and gloss up, flat ground collects puddles
                half up = saturate(nGeo.y);
                half wet = saturate(_DV_Wetness * wetAffinity * (0.5h + 0.5h * up));
                half puddle = 0.0h;
                UNITY_BRANCH if (_DV_Puddles > 0.001 && up > 0.9h && wetAffinity > 0.9h && porosity >= 0.6h)
                {
                    half cloud = SAMPLE_TEXTURE2D_GRAD(_GrimeMap, sampler_GrimeMap, i.positionWS.xz / 13.0, dpx.xz / 13.0, dpy.xz / 13.0).g;
                    half cloud2 = SAMPLE_TEXTURE2D_GRAD(_GrimeMap, sampler_GrimeMap, i.positionWS.xz / 3.7 + 0.37, dpx.xz / 3.7, dpy.xz / 3.7).g;
                    half fill = cloud * 0.8h + cloud2 * 0.2h + (0.5h - height) * 0.5h;
                    puddle = saturate((fill - (1.0h - _DV_Puddles)) * 7.0h) * smoothstep(0.9h, 0.97h, up);
                }
                col *= 1.0h - wet * porosity * 0.5h;
                smooth = lerp(smooth, max(smooth, wetSmooth), wet);
                col = lerp(col, col * 0.5h, puddle);
                smooth = lerp(smooth, 0.97h, puddle);
                n = normalize(lerp(n, nGeo, puddle));
                occlusion = lerp(occlusion, 1.0h, puddle * 0.5h);

                // the art bible's albedo range: sRGB 40-235 for dielectrics (no pure black or white); emissives excepted
                if (_Emission < 0.01) col = clamp(col, 0.021h, 0.83h);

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
                s.albedo = col;
                s.alpha = 1.0h;
                s.metallic = metallic;
                s.smoothness = saturate(smooth);
                s.occlusion = occlusion;
                s.normalTS = half3(0, 0, 1);
                s.emission = col * _Emission;
                #if defined(_DBUFFER)
                    ApplyDecalToSurfaceData(i.positionCS, s, inputData);
                #endif

                half4 color = UniversalFragmentPBR(inputData, s);

                // a faint sky-lit rim on characters and props (not on merged buildings): helps zombies read against walls
                if (!layered && _RimStrength > 0.001)
                {
                    // rework 2 (research: the art-direction note's finding 12, decision X72): Fresnel^4 edges pick up
                    // the ambient light from behind the viewer (+V) on upward-facing edges, and the sun when it is
                    // behind the target, so a zombie's outline reads against fog and walls. Never from the flashlight.
                    half nv = saturate(dot(inputData.normalWS, inputData.viewDirectionWS));
                    half fres = pow(1.0h - nv, max(_RimPower, 3.0h));
                    half upRim = saturate(inputData.normalWS.y * 0.6h + 0.4h);
                    half3 amb = SampleSH(inputData.viewDirectionWS) * upRim;
                    Light key = GetMainLight(inputData.shadowCoord, inputData.positionWS, inputData.shadowMask);
                    half back = saturate(dot(-key.direction, inputData.viewDirectionWS)) * saturate(dot(inputData.normalWS, key.direction) * 0.5h + 0.6h);
                    half3 keyRim = key.color * (key.shadowAttenuation * back * 0.8h);
                    color.rgb += _RimColor.rgb * fres * _RimStrength * 2.2h * (amb + keyRim) * s.occlusion;
                }

                color.rgb = MixFog(color.rgb, inputData.fogCoord);
                return half4(color.rgb, 1);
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
            Cull [_Cull]

            HLSLPROGRAM
            #pragma vertex vertShadow
            #pragma fragment fragShadow
            #pragma multi_compile_instancing
            #pragma multi_compile _ LOD_FADE_CROSSFADE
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

            half4 fragShadow (Varyings i) : SV_Target { ZS_LOD_CROSSFADE(i.positionCS); ClipAlpha(i.uv); return 0; }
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
            #pragma multi_compile _ LOD_FADE_CROSSFADE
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
            half fragDepth (Varyings i) : SV_Target { ZS_LOD_CROSSFADE(i.positionCS); ClipAlpha(i.uv); return i.positionCS.z; }
            ENDHLSL
        }

        // ---------------------------------------------------------------- Depth + normals (SSAO, DBuffer decals)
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
                ZS_LOD_CROSSFADE(i.positionCS);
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
