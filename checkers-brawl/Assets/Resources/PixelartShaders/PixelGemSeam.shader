// ============================================================================
// PixelGemSeam.shader —— 宝石晶面棱线（独立细带网格）。
//
// 【原作】seam.gdshader：unshaded、cull_disabled、depth_draw_never、blend_mix；
//   抛光态 `c = mix(seam_color, seam_dark, polish)`、`alpha = 0.16 × seam_alpha`
//   ——也就是一条**低 alpha 的深色晶棱线**，不是不透明白线。
//   原作场景 seam_alpha = 0.2、seam_scale 0.34–0.64（净 0.07–0.13）；本仓取 0.30，
//   颜色用宝石 deep 档，保证细线在像素化后仍隐约可读。
// ============================================================================

Shader "CheckersBrawl/PixelGemSeam"
{
    Properties
    {
        _Color ("棱线色（宝石 deep 档）", Color) = (0.30, 0.0, 0.19, 1)
        _Alpha ("棱线不透明度（原作抛光态净 0.07–0.13，本仓 0.30）", Range(0.0, 1.0)) = 0.30
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent+3"
        }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _Color;
            float _Alpha;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "Seam"
            Tags { "LightMode" = "UniversalForward" }

            Cull Off
            ZWrite Off
            ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex   vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionHCS = TransformObjectToHClip(input.positionOS.xyz);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                return half4(_Color.rgb, _Alpha);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
