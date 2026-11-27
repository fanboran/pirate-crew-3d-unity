// ============================================================================
// CloudSeaWater.shader —— 云端漫步（7 座云台浮在浅海）的海水/水洼/玻璃**透明**材质
//
// 【收件口径】主相机是普通 URP 前向，按标准 `LightMode = UniversalForward` 收件：
//   `Blend SrcAlpha OneMinusSrcAlpha` + `ZWrite Off` + 硬件 `ZTest LEqual`。
//
// 【顶点色默认不乘（2026-11-18）】FBX 水网格没有 COLOR 通道，Unity 给顶点色输入 0
//   （不是白）——`贴图 × 顶点色 × _Color` 会把整片水乘成 alpha 0。`_VertexColorWeight`
//   默认 0，只有将来真烘了顶点渐变的水件才置 1。水色不靠贴图，`_MainTex` 也刻意不参与
//   颜色（贴图缺失时采样可能为 0，同样会把水乘没）。
//
// 【水波：平涂色块的缓慢起伏】世界坐标上 3 组不同方向/频率的 sin 叠加成缓涌
//   → 量化 3 档明度块（floor 取整、档间硬边）→ 上下调明度 ±_WaveStrength（中档恒为原色）。
//   相位吃 `_Time.y × _WaveSpeed`，运行时组件只做幅度呼吸。alpha 全程不参与水波、不挖洞。
// ============================================================================

Shader "PirateCrew/CloudSea/Water"
{
    Properties
    {
        _MainTex ("贴图（保留槽位；当前不参与颜色）", 2D) = "white" {}
        _Color ("乘色 rgba（a = 不透明度；深浅水色在这里分档）", Color) = (0.31, 0.83, 0.85, 0.60)
        _WaveStrength ("水波明度幅度（±；量化块间，0 = 全平）", Range(0, 0.5)) = 0.22
        _WaveSpeed ("水波速度（相位 = _Time.y × 此值）", Range(0, 4)) = 0.6
        _DepthTest ("手动深度遮挡（仅像素化趟；0 = 纯覆盖不裁）", Range(0, 1)) = 1
        _VertexColorWeight ("顶点色权重（0 = 不乘，网格无 COLOR 通道时必须 0）", Range(0, 1)) = 0
        // WaterLab 域内挖洞：**只有 Cloud_Sea_Surface 专用材质置 1**（水洼/玻璃保持 0）。
        // 简版水面与 ocean 同高共存时，透明排序会把大平面简版水画在 ocean 之上，
        // 把 WaterLab 水整片盖住（2026-11-21 实拍：多轮"焦散/海浪看不见"的真因）。
        _WaterLabHole ("WaterLab 域内挖洞（仅海面材质置 1）", Range(0, 1)) = 0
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

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _WaveStrength;
                float _WaveSpeed;
                float _DepthTest;
                float _VertexColorWeight;
                // 海面挖洞开关（必须进 UnityPerMaterial：CBUFFER 外的材质属性在 SRP Batcher
                // 下不会绑定，读到的永远是 0——2026-11-21 实拍"挖洞没生效"的真因）。
                float _WaterLabHole;
            CBUFFER_END

            float4 _WaterLabOrigin;
            float _WaterLabSimEnabled;

            void ClipWaterLabHoleForward(float3 positionWS)
            {
                if (_WaterLabHole < 0.5 || _WaterLabSimEnabled < 0.5)
                    return;
                // 挖洞半径 = ocean 网格半宽 45 m − 1 m：整张可见海面只留 WaterLab ocean
                // 一层（简版水只做 90 m 外的远景兜底），避免域外叠出方形环带。
                float2 halfDomain = float2(44.0, 44.0);
                float2 d = halfDomain - abs(positionWS.xz - _WaterLabOrigin.xz);
                if (d.x > 0.0 && d.y > 0.0)
                    clip(-1);
            }

            struct AttributesForward
            {
                float4 positionOS : POSITION;
                float4 color      : COLOR;
            };

            struct VaryingsForward
            {
                float4 positionCS : SV_POSITION;
                float4 color      : COLOR;
                float3 positionWS : TEXCOORD0;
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
                output.positionWS = positionWS;
                return output;
            }

            half4 FragForward(VaryingsForward input) : SV_Target
            {
                ClipWaterLabHoleForward(input.positionWS);

                half4 vcol = lerp(half4(1.0, 1.0, 1.0, 1.0), input.color,
                    saturate(_VertexColorWeight));
                half4 tint = vcol * _Color;

                float band = WaveBandForward(input.positionWS, _Time.y * _WaveSpeed);
                tint.rgb *= lerp(1.0 - _WaveStrength, 1.0 + _WaveStrength, band);
                return tint;
            }
            ENDHLSL
        }
    }
}
