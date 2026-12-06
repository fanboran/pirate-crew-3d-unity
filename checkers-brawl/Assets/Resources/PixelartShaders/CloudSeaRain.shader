// ============================================================================
// CloudSeaRain.shader —— 云端漫步「太阳雨」天气件的**透明** shader。
// 雨丝 / 云隙光柱 / 彩虹 / 涟漪共用这一份 shader，材质按
// _SrcBlend / _DstBlend（普通透明 vs 加法）与两个 UV 渐变开关（_TipFade / _EdgeFade）
// 分装扮；颜色 / 强度全走 _Color / _Intensity + 顶点色。
//
// 【收件口径】无 LightMode 标签 = SRPDefaultUnlit：标准前向透明趟（队列 >= 3001）
// 在真实深度缓冲上正常画。
//
// 【颜色与两个渐变】rgb = _Color × _Intensity × 顶点色；alpha = _Color.a × 顶点色.a，再乘：
//   · `_TipFade`：沿 **uv.y** 淡出——拉伸公告板把 v=1 端对齐到速度方向（下落的前端），
//     v=0 端是尾端；_TipFade = 1 即尾端渐隐（雨丝装扮），= 0 关闭；
//   · `_EdgeFade`：沿 **uv.x** 向两侧柔边（u=0/1 处 alpha→0）——光柱 / 彩虹带 / 涟漪环
//     的宽向柔边（= 1 开，雨丝关闭）。
//
// 【混向逐材质】`Blend [_SrcBlend] [_DstBlend]`：雨 / 彩虹 / 涟漪 = SrcAlpha,
// OneMinusSrcAlpha（普通透明）；光柱 = SrcAlpha, One（加法——云隙光要的是叠亮）。
// 全程 ZWrite Off、Cull Off（细长面片与交叉光柱都可能被自由方位相机从背面看到）、不写深度。
//
// 【队列】材质一律 3001（Transparent + 1）：URP 标准透明档实测下界是 3001 而不是 3000，
// 队列 3000 的材质标准相机摸不到。
// ============================================================================

Shader "CheckersBrawl/CloudSea/CloudSeaRain"
{
    Properties
    {
        _Color ("着色（rgb = 色，a = 基础 alpha）", Color) = (1, 0.949, 0.816, 0.42)
        _Intensity ("亮度倍率", Range(0, 4)) = 1
        _TipFade ("尾端沿 uv.y 淡出（雨丝 1，其余 0）", Range(0, 1)) = 0
        _EdgeFade ("宽向沿 uv.x 柔边（光柱/带/环 1）", Range(0, 1)) = 0
        _SrcBlend ("混合源因子（BlendMode 枚举值）", Float) = 5
        _DstBlend ("混合目标因子（BlendMode 枚举值）", Float) = 10
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #pragma target 3.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _Color;
            float _Intensity;
            float _TipFade;
            float _EdgeFade;
        CBUFFER_END

        struct Attributes
        {
            float4 positionOS : POSITION;
            float2 uv         : TEXCOORD0;
            float4 color      : COLOR;      // 粒子 startColor（含生命期渐隐）/ 网格烘焙色（彩虹光谱）
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float2 uv         : TEXCOORD0;
            float4 color      : COLOR;
            float4 screenPos  : TEXCOORD1;  // NDC：/w = 屏幕 uv
            float4 clipPos    : TEXCOORD2;  // 原始 clip 坐标（不走 SV_POSITION，z/w = NDC 深度口径明确）
        };

        Varyings Vert(Attributes input)
        {
            Varyings output;
            VertexPositionInputs vpi = GetVertexPositionInputs(input.positionOS.xyz);
            output.positionCS = vpi.positionCS;
            output.screenPos = vpi.positionNDC;
            output.clipPos = vpi.positionCS;
            output.uv = input.uv;
            output.color = input.color;
            return output;
        }

        // 颜色数学：贴图没有——太阳雨全是程序色，颜色全靠 _Color × 顶点色。
        half4 FragCommon(float2 uv, half4 vertexColor)
        {
            half alpha = _Color.a * vertexColor.a;
            alpha *= lerp(1.0, uv.y, _TipFade);                          // 雨丝尾端淡出
            alpha *= lerp(1.0, 1.0 - abs(uv.x * 2.0 - 1.0), _EdgeFade);  // 宽向两侧柔边
            half3 rgb = _Color.rgb * _Intensity * vertexColor.rgb;
            return half4(rgb, saturate(alpha));
        }
        ENDHLSL

        // ---------- Pass：标准前向透明趟（PostLine 主相机 / 普通 URP） ----------
        Pass
        {
            Name "CloudSeaRainForward"
            // 无 LightMode 标签 = SRPDefaultUnlit：URP 标准 DrawObjects（透明档）收这一条。

            Blend [_SrcBlend] [_DstBlend]
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragForward

            half4 FragForward(Varyings input) : SV_Target
            {
                return FragCommon(input.uv, input.color);
            }
            ENDHLSL
        }
    }
}
