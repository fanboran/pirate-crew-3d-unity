// ============================================================================
// CloudSeaWater.shader —— 云端漫步（7 座云台浮在浅海）的海水/水洼/玻璃**透明**材质
//
// 【收件口径】主相机是普通 URP 前向，按标准 `LightMode = UniversalForward` 收件：
//   `Blend SrcAlpha OneMinusSrcAlpha` + `ZWrite Off` + 硬件 `ZTest LEqual`。
//
// 【顶点色默认不乘】FBX 水网格没有 COLOR 通道，Unity 给顶点色输入 0
//   （不是白）——`贴图 × 顶点色 × _Color` 会把整片水乘成 alpha 0。`_VertexColorWeight`
//   默认 0，只有将来真烘了顶点渐变的水件才置 1。水色不靠贴图，`_MainTex` 也刻意不参与
//   颜色（贴图缺失时采样可能为 0，同样会把水乘没）。
//
// 【水波：平涂色块的缓慢起伏】世界坐标上 3 组不同方向/频率的 sin 叠加成缓涌
//   → 量化 3 档明度块（floor 取整、档间硬边）→ 上下调明度 ±_WaveStrength（中档恒为原色）。
//   相位吃 `_Time.y × _WaveSpeed`，运行时组件只做幅度呼吸。alpha 全程不参与水波、不挖洞。
// ============================================================================

Shader "CheckersBrawl/CloudSea/CloudSeaWater"
{
    Properties
    {
        _PuddleDetail ("云台雨水洼", Float) = 0
        _MainTex ("贴图（保留槽位；当前不参与颜色）", 2D) = "white" {}
        _Color ("乘色 rgba（a = 不透明度；深浅水色在这里分档）", Color) = (0.31, 0.83, 0.85, 0.60)
        _WaveStrength ("水波明度幅度（±；量化块间，0 = 全平）", Range(0, 0.5)) = 0.22
        _WaveSpeed ("水波速度（相位 = _Time.y × 此值）", Range(0, 4)) = 0.6
        _DepthTest ("手动深度遮挡（仅像素化趟；0 = 纯覆盖不裁）", Range(0, 1)) = 1
        _VertexColorWeight ("顶点色权重（0 = 不乘，网格无 COLOR 通道时必须 0）", Range(0, 1)) = 0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
        }

        // ==================================================================
        // Pass 2 / UniversalForward：PostLine 主相机（普通 URP 前向）的透明趟。
        //   标准透明收件：SrcAlpha 混合、ZWrite Off、硬件 ZTest LEqual。
        // ==================================================================
        Pass
        {
            Name "UniversalForward"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex VertForward
            #pragma fragment FragForward

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            #include "CloudSeaCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _PuddleDetail;
                half4 _Color;
                float _WaveStrength;
                float _WaveSpeed;
                float _DepthTest;
                float _VertexColorWeight;
            CBUFFER_END

            struct AttributesForward
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                float4 color      : COLOR;
            };

            struct VaryingsForward
            {
                float4 positionCS : SV_POSITION;
                float4 color      : COLOR;
                float3 positionWS : TEXCOORD0;
                float2 pool : TEXCOORD1;
            };

            float WaveBandForward(float3 positionWS, float phase)
            {
                float2 p = positionWS.xz + positionWS.yy * 0.37;
                float s = sin(p.x * 2.6 + phase * 1.3)
                        + sin((p.x + p.y) * 1.8 - phase * 0.9)
                        + sin(p.y * 3.4 + phase * 1.7);
                float t = saturate(s * (1.0 / 3.0) * 0.5 + 0.5);
                return floor(t * 3.0) / 3.0;
            }

            VaryingsForward VertForward(AttributesForward input)
            {
                VaryingsForward output;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(positionWS);
                output.color = input.color;
                output.pool = input.uv * 2.0 - 1.0;
                output.positionWS = positionWS;
                return output;
            }

            half4 FragForward(VaryingsForward input) : SV_Target
            {
                half4 vcol = lerp(half4(1.0, 1.0, 1.0, 1.0), input.color,
                    saturate(_VertexColorWeight));
                half4 tint = vcol * _Color;

                float band = WaveBandForward(input.positionWS, _Time.y * _WaveSpeed);
                tint.rgb *= lerp(1.0 - _WaveStrength, 1.0 + _WaveStrength, band);
                // Blender 透镜以中心为原点，最外圈半径 0.95。未写 UV 的面落在范围外。
                float2 delta = CloudSeaArtPixelCentre(input.positionCS.xy) - input.positionCS.xy;
                float2 p = input.pool + ddx(input.pool) * delta.x + ddy(input.pool) * delta.y;
                if (_PuddleDetail > 0.5 && dot(p, p) < 1.0)
                {
                    float2 right = normalize(UNITY_MATRIX_V[0].xz);
                    float2 q = float2(dot(p, right), dot(p, float2(-right.y, right.x)));
                    float r = length(q);
                    float phase = _Time.y * _WaveSpeed + dot(input.positionWS.xz, float2(0.53, 0.31));
                    float swell = sin(phase * 1.4 + q.x * 5.0);
                    float shelf = length(q + float2(0.08, 0.19)) + 0.035 * swell;
                    half3 shade = lerp(half3(0.04, 0.35, 0.54), half3(0.10, 0.65, 0.72), step(0.64, shelf));
                    shade = lerp(shade, half3(0.42, 0.89, 0.84), step(0.83, shelf));
                    tint.rgb = lerp(tint.rgb, shade, 0.82);
                    tint.a = max(tint.a, 0.78);
                    // 反光沿视平线断开，短弧只出现在迎光半边。
                    float rim = step(0.84, r) * step(0.16, q.y + q.x * 0.45 + 0.16 * swell);
                    float row = floor(q.y * 7.0);
                    float drift = sin(row * 13.7 + phase);
                    float stripeDistance = abs(frac(q.y * 7.0 + 0.18 * swell) - 0.5);
                    float glint = step(stripeDistance, 0.115) * step(abs(q.x - 0.55 * drift), 0.14 + 0.09 * swell)
                        * step(0.18, cos(row * 3.8 + phase)) * step(r, 0.79);
                    tint = lerp(tint, half4(0.94, 1.0, 0.96, 0.96), max(rim, glint));
                }
                return tint;
            }
            ENDHLSL
        }
    }
}
