// ============================================================================
// PixelGemOutline.shader —— 宝石外轮廓（反向外扩壳）。
//
// 【原作做法】参照工程里宝石的轮廓是一层**外扩壳**：宝石网格 ×1.028、正面剔除、
//   unshaded，颜色 = 宝石的 deep 档（不是纯黑）。本仓像素密度下 1.028 只有约半像素，
//   几何侧取 1.045 保证 2 像素量级；颜色用中性近黑（逐宝石 deep 档差异极小）。
//   壳网格在 Blender 里已翻转绕序，所以这里 Cull Back 看到的是壳的背面。
// ============================================================================

Shader "CheckersBrawl/PixelGemOutline"
{
    Properties
    {
        _Color ("外轮廓色（宝石 deep 档）", Color) = (0.02, 0.015, 0.03, 1)
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry"
        }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _Color;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "Outline"
            Tags { "LightMode" = "UniversalForward" }

            Cull Back
            ZWrite On
            ZTest LEqual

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
                return _Color;
            }
            ENDHLSL
        }
    }

    Fallback Off
}
