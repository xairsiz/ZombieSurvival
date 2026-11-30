// A broken car window (rework 2, VEH007). The window glass is part of each car's body mesh, so one pane can't be
// switched off: this draws nothing but depth over the hole, just before the transparent queue, so the glass behind it
// (drawn later, in the transparent queue) fails the depth test there and the frame is empty. Opaque things (the cabin,
// a zombie's arms reaching in) are drawn earlier and are not touched.
Shader "Hidden/DeadValley/VehicleGlassHole"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-20" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Pass
        {
            Name "GlassHole"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            ColorMask 0
            ZWrite On
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; };

            Varyings vert(Attributes i)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(i.positionOS.xyz);
                return o;
            }

            half4 frag(Varyings i) : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
