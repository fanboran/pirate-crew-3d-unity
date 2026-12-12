Shader "CheckersBrawl/PixelGemCausticSeabed"
{
    Properties
    {
        _DeepBase ("Deep Seabed Color", Color) = (0.045, 0.065, 0.135, 1)
        _MidBase ("Mid Seabed Color", Color) = (0.078, 0.108, 0.205, 1)
        _CausticGain ("Caustic Intensity", Range(0.0, 2.0)) = 0.92
        _PixelWorld ("Art Pixel World Size", Float) = 0.0277778
        _RingRadius ("Outer Gem Ring Radius", Float) = 27.5
        _NoOutline ("No Outline", Float) = 1
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry"
        }

        Pass
        {
            Name "GemCausticSeabedForward"
            Tags { "LightMode" = "UniversalForward" }

            Cull Back
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _DeepBase;
                half4 _MidBase;
                float _CausticGain;
                float _PixelWorld;
                float _RingRadius;
                float _NoOutline;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS  : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionHCS = TransformWorldToHClip(output.positionWS);
                return output;
            }

            float hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            half3 SpectrumTint(float idx)
            {
                if (idx < 0.5) return half3(0.32, 0.85, 1.00); // 蓝晶
                if (idx < 1.5) return half3(0.95, 0.36, 0.78); // 粉晶
                if (idx < 2.5) return half3(0.35, 0.96, 0.68); // 祖母绿
                if (idx < 3.5) return half3(1.00, 0.78, 0.28); // 黄钻
                if (idx < 4.5) return half3(0.72, 0.45, 1.00); // 紫晶
                return half3(1.00, 0.44, 0.34);                // 红宝石
            }

            half3 CausticPool(float2 pos, float2 center, float radius, half3 tint, float stepTime)
            {
                float2 d = pos - center;
                float dist = length(d);
                float norm = dist / max(radius, 0.1);
                if (norm > 1.35)
                    return half3(0.0, 0.0, 0.0);

                float ang = atan2(d.y, d.x);
                float ripple = sin(ang * 5.0 + stepTime * 1.4) * 0.08
                             + cos(ang * 3.0 - stepTime * 1.1) * 0.06;
                float r = norm + ripple;

                // 三环焦散池 + 亮核：模拟折射聚焦色散斑
                float core = step(r, 0.26);
                float ring1 = step(0.42, r) * step(r, 0.56);
                float ring2 = step(0.74, r) * step(r, 0.88);
                float ring3 = step(0.98, r) * step(r, 1.10);

                half3 prism = lerp(tint, half3(1.0, 0.98, 0.90), core * 0.65);
                half3 outerTint = lerp(tint, tint.gbr, 0.45);
                return prism * (core * 0.55 + ring1 * 0.40) + outerTint * (ring2 * 0.28 + ring3 * 0.16);
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                // 艺术像素格对齐 + 12fps 定帧微曳，保持硬边像素画风。
                float cell = max(_PixelWorld, 0.01) * 4.0;
                float2 p = floor(input.positionWS.xz / cell) * cell;
                float stepTime = floor(_Time.y * 12.0) / 12.0;

                float radial = saturate(length(p) / 36.0);
                float micro = hash21(floor(p * 0.5));
                half3 col = lerp(_MidBase.rgb, _DeepBase.rgb, radial);
                col *= 0.90 + 0.18 * step(0.55, micro);

                // 6 颗外环巨宝石投影焦散池（沿主光微偏）。
                Light mainLight = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                float2 sunShift = -normalize(mainLight.direction.xz + 1e-4) * 5.5;

                half3 causticSum = half3(0.0, 0.0, 0.0);
                [unroll]
                for (int i = 0; i < 6; i++)
                {
                    float a = (float)i * 1.0471976 + 0.35;
                    float2 gemCenter = float2(cos(a), sin(a)) * (_RingRadius * 0.68) + sunShift;
                    causticSum += CausticPool(p, gemCenter, 7.2, SpectrumTint((float)i), stepTime + i * 0.7);
                }

                // 中央与四象限空中宝石平台投影彩色焦散。
                causticSum += CausticPool(p, sunShift * 0.45, 6.2, half3(0.36, 0.88, 1.0), stepTime);
                causticSum += CausticPool(p, float2(-8.0, -7.5) + sunShift * 0.5, 4.2, half3(0.95, 0.42, 0.82), stepTime + 1.1);
                causticSum += CausticPool(p, float2(8.0, -7.5) + sunShift * 0.5, 4.2, half3(0.38, 0.95, 0.72), stepTime + 2.2);
                causticSum += CausticPool(p, float2(-8.0, 7.5) + sunShift * 0.5, 4.2, half3(0.76, 0.48, 1.0), stepTime + 3.3);
                causticSum += CausticPool(p, float2(8.0, 7.5) + sunShift * 0.5, 4.2, half3(1.0, 0.78, 0.32), stepTime + 4.4);

                // URP 真实主光阴影裁切焦散。
                float shadowAtten = saturate(mainLight.shadowAttenuation);
                col += causticSum * (_CausticGain * lerp(0.28, 1.0, shadowAtten));

                return half4(col, 1.0);
            }
            ENDHLSL
        }
    }
}
