// Dead Valley's height fog pass (graphics remaster 2026-11-30): a cheap full-screen pass (URP Full Screen Pass renderer
// feature, before transparents) that lays mist into the low ground on top of URP's exponential-squared distance fog.
// The function lives in DVHeightFog.hlsl so transparents and particles can fog the same way. Sky pixels are fogged
// as if a wall stood _DV_HeightFogStart.y metres away, so the mist sits on the horizon too.
Shader "Hidden/ZS/HeightFog"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        ZWrite Off ZTest Always Cull Off Blend Off

        Pass
        {
            Name "HeightFog"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RealtimeLights.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "DVHeightFog.hlsl"

            half4 Frag (Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                half4 src = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv, 0);
                if (_DV_HeightFogParams.x <= 0.0) return src;

                float raw = SampleSceneDepth(uv);
                #if UNITY_REVERSED_Z
                    bool sky = raw <= 0.000001;
                #else
                    bool sky = raw >= 0.999999;
                #endif
                float3 posWS = ComputeWorldSpacePosition(uv, raw, UNITY_MATRIX_I_VP);
                float3 cam = _WorldSpaceCameraPos;
                float3 ray = posWS - cam;
                float dist = length(ray);
                float3 dir = ray / max(dist, 1e-4);
                if (sky) dist = _DV_HeightFogStart.y;

                float fog = DVHeightFogAmount(cam, dir, dist);
                Light mainLight = GetMainLight();
                half3 fogCol = DVHeightFogColor(dir, mainLight.direction, mainLight.color);
                return half4(lerp(src.rgb, fogCol, fog), src.a);
            }
            ENDHLSL
        }
    }
}
