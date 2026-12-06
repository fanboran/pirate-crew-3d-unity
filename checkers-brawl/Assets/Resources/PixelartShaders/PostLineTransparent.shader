// ============================================================================
// PostLineTransparent.shader —— 像素化覆盖层的半透明标准前向通道
//
// 【职责】给"按艺术像素画线画框"的覆盖件（弹道预览 / 选中框 / 落点准星）提供一条
//   能进 PostLine 链的透明通道：标准 URP 前向 pass，透明混合、不写深度、可关深度测试。
//   PostLine 链的物体走 PostLineToonLit（不透明前向），半透明件没有别的入口——
//   本 shader 补的就是这一格。
//
// 【颜色口径】最终色 = 贴图 × 顶点色 × _BaseColor。顶点色是逐像素的"底色通道"
//   （弹道的阵营色、选中框的高亮色都烘在顶点色里），所以不能用 URP 自带 Unlit
//   （它不乘顶点色）；贴图留白、_BaseColor 留白时就是顶点色原样。
//
// 【只带一个 Forward 通道，刻意不写 DepthOnly / DepthNormals / ShadowCaster】
//   这是覆盖层语义：它不参与深度预通道、不投影、不被物体编号登记（不进描边判据）；
//   深度关系只由 _ZTest 决定（4 = LEqual 被地形遮挡；8 = Always 纯覆盖、任何东西都盖不住）。
//
// 【SRP Batcher】材质属性只有 _BaseMap_ST / _BaseColor / _ZTest 三项，全部放进
//   唯一的 UnityPerMaterial CBUFFER；贴图声明在 CBUFFER 之外。
// ============================================================================

Shader "CheckersBrawl/PostLineTransparent"
{
    Properties
    {
        [MainTexture] _BaseMap ("贴图（乘到顶点色与基色上）", 2D) = "white" {}
        [MainColor] _BaseColor ("基色（alpha 参与混合）", Color) = (1, 1, 1, 1)
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest ("深度测试（4 = LEqual；8 = Always 纯覆盖）", Float) = 4
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
        }

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest [_ZTest]
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                float _ZTest;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 color : TEXCOORD1;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs positionInputs = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = positionInputs.positionCS;
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.color = input.color;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
                return tex * input.color * _BaseColor;
            }
            ENDHLSL
        }
    }
}
