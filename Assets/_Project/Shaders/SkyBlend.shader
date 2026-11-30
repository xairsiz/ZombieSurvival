// Dead Valley's sky (graphics remaster 2026-11-30): two HDRI panoramas (Poly Haven, latitude-longitude) blended by
// DayNightCycle (day -> dusk -> night), each with its own exposure and rotation, sinking into the fog colour at the
// horizon so the distance fog and the sky meet without a seam. The same panoramas give the ambient light (their
// spherical harmonics, computed by the builder) and, through a sky-only reflection probe, the reflections.
Shader "ZS/SkyBlend"
{
    Properties
    {
        [NoScaleOffset] _SkyA ("Sky A (lat-long HDR)", 2D) = "grey" {}
        [NoScaleOffset] _SkyB ("Sky B (lat-long HDR)", 2D) = "grey" {}
        _Blend ("Blend A -> B", Range(0,1)) = 0
        _ExposureA ("Exposure A", Float) = 1
        _ExposureB ("Exposure B", Float) = 1
        _RotationA ("Rotation A (degrees)", Float) = 0
        _RotationB ("Rotation B (degrees)", Float) = 0
        _Tint ("Tint", Color) = (1,1,1,1)
        _HorizonFog ("Horizon fog amount", Range(0,1)) = 0.6
        _HorizonFogHeight ("Horizon fog height (sine of elevation)", Range(0.01,1)) = 0.22
        _GroundColor ("Below-horizon colour scale", Range(0,1)) = 0.35
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" "RenderPipeline"="UniversalPipeline" }
        Cull Off ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_SkyA); SAMPLER(sampler_SkyA);
            TEXTURE2D(_SkyB); SAMPLER(sampler_SkyB);
            CBUFFER_START(UnityPerMaterial)
                half _Blend, _ExposureA, _ExposureB;
                float _RotationA, _RotationB;
                half4 _Tint;
                half _HorizonFog, _HorizonFogHeight, _GroundColor;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 dir : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings vert (Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.dir = v.positionOS.xyz;
                return o;
            }

            // latitude-longitude lookup; the same mapping as SkyRig.LatLongDir in C# (u = 0.5 + atan2(x, z) / 2pi)
            float2 LatLong(float3 d, float rotDeg)
            {
                float a = atan2(d.x, d.z) - radians(rotDeg);
                float u = 0.5 + a / (2.0 * PI);
                float v = 0.5 + asin(clamp(d.y, -1.0, 1.0)) / PI;
                return float2(u, v);
            }

            half3 SampleSky(TEXTURE2D_PARAM(tex, samp), float3 d, float rot)
            {
                float2 uv = LatLong(d, rot);
                // explicit LOD 0: the panorama has no mips (they would make a seam where u wraps)
                return SAMPLE_TEXTURE2D_LOD(tex, samp, uv, 0).rgb;
            }

            half4 frag (Varyings i) : SV_Target
            {
                float3 d = normalize(i.dir);
                // below the horizon: mirror the lower sky and darken it (the panoramas are pure skies)
                float3 ds = float3(d.x, abs(d.y), d.z);
                half3 a = SampleSky(TEXTURE2D_ARGS(_SkyA, sampler_SkyA), ds, _RotationA) * _ExposureA;
                half3 c = a;
                UNITY_BRANCH if (_Blend > 0.001)
                {
                    half3 b = SampleSky(TEXTURE2D_ARGS(_SkyB, sampler_SkyB), ds, _RotationB) * _ExposureB;
                    c = lerp(a, b, _Blend);
                }
                c *= _Tint.rgb;
                if (d.y < 0) c *= lerp(1.0, _GroundColor, saturate(-d.y * 6.0));
                // the horizon sinks into the fog colour (unity_FogColor, driven by DayNightCycle and the atmosphere zones)
                half h = 1.0 - saturate(d.y / _HorizonFogHeight);
                h = h * h * (3.0 - 2.0 * h);
                c = lerp(c, unity_FogColor.rgb, h * _HorizonFog);
                return half4(c, 1);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
