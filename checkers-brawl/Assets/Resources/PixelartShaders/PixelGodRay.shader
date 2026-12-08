Shader "CheckersBrawl/PixelGodRay"
{
    Properties
    {
        [Header(God Ray)]
        _BaseColor ("Ray Color", Color) = (1.0, 0.94, 0.72, 1)
        _Opacity ("Max Opacity", Range(0.0, 0.8)) = 0.28
        _PulseSpeed ("Pulse Speed", Float) = 1.4
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent+1"
            "RenderPipeline" = "UniversalPipeline"
        }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            float _Opacity;
            float _PulseSpeed;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "GodRayForward"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            #include "CloudSeaCommon.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float k = max(_PixelartSamplingScale, 1.0);
                float2 artPx = floor(input.positionCS.xy / k);
                float2 artCenter = CloudSeaArtPixelCentre(input.positionCS.xy);
                float2 dpx = artCenter - input.positionCS.xy;
                float2 uv = input.uv + ddx(input.uv) * dpx.x + ddy(input.uv) * dpx.y;

                float along = saturate(1.0 - uv.y);
                float across = saturate(1.0 - abs(uv.x * 2.0 - 1.0));
                float pulse = 0.85 + 0.15 * sin(_Time.y * _PulseSpeed + uv.x * 6.283);
                float density = along * across * pulse;

                // Crisp pixel-dithered beam falloff (no soft muddy gradient)
                float checker = CloudSeaHash12(artPx + floor(_Time.y * 4.0) * 0.0);
                float stepped = floor(density * 3.0) / 3.0;
                float keep = step(0.18, density) * step(checker * 0.35, stepped);

                return half4(_BaseColor.rgb, _Opacity * stepped * keep);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
