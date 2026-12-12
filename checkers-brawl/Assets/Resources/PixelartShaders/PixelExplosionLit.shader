// ============================================================================
// PixelExplosionLit.shader —— 等距像素火球核爆专用着色器（4 档热力硬色带 + 4x4 Bayer 溶解）
//
// 【职责】为 BattleExplosionFx 的多簇低模火球群提供与 PostLine 管线一致的像素卡通外观：
//   1. 前向通道按热力进度（顶点色 R）与受光/浮力梯度分成 4 档硬色带（白热→橙焰→紫红烟→煤灰），
//      并在色带交界及消散期执行与降采倍率对齐的 4x4 Bayer 有序抖动裁剪；
//   2. DepthOnly 与 DepthNormals 通道执行完全一致的 Bayer clip，确保屏后描边轮廓与像素侵蚀孔洞
//      逐像素同步收缩，不残留隐形球体边界；
//   3. DepthNormals 直写归一化世界法线 + _OutlineId/127，配合爆炸组根节点的 OutlineGroup
//      实现整个爆炸簇共享单条外轮廓。
// ============================================================================

Shader "CheckersBrawl/PixelExplosionLit"
{
    Properties
    {
        [Header(Thermal Palette)]
        _CoreColor ("白热核心色", Color) = (1.0, 0.96, 0.72, 1.0)
        _FlameColor ("明焰橙色", Color) = (1.0, 0.45, 0.08, 1.0)
        _SmokeColor ("烟尘红灰", Color) = (0.38, 0.17, 0.19, 1.0)
        _AshColor ("余烬煤灰", Color) = (0.14, 0.11, 0.16, 1.0)

        [Header(Dither)]
        _DitherScale ("溶解抖动强度（0 = 关闭裁剪，1 = 标准 4x4 Bayer）", Range(0.0, 1.0)) = 1.0

        [Header(Outline)]
        _OutlinePriority ("像素块归属优先级（描边用）", Range(0, 255)) = 224
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "TransparentCutout"
            "Queue" = "AlphaTest"
            "RenderPipeline" = "UniversalPipeline"
        }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _CoreColor;
            half4 _FlameColor;
            half4 _SmokeColor;
            half4 _AshColor;
            float _DitherScale;
            float _OutlinePriority;
        CBUFFER_END

        float _PixelartSamplingScale;
        float4 _PixelartLightDirWS;

        float ExplosionBayer4x4(float2 posCS)
        {
            float2 canvasPx = floor(posCS / max(_PixelartSamplingScale, 1.0));
            int x = int(fmod(canvasPx.x, 4.0));
            int y = int(fmod(canvasPx.y, 4.0));
            x = x < 0 ? x + 4 : x;
            y = y < 0 ? y + 4 : y;
            static const float kBayer[16] = {
                 0.0 / 16.0,  8.0 / 16.0,  2.0 / 16.0, 10.0 / 16.0,
                12.0 / 16.0,  4.0 / 16.0, 14.0 / 16.0,  6.0 / 16.0,
                 3.0 / 16.0, 11.0 / 16.0,  1.0 / 16.0,  9.0 / 16.0,
                15.0 / 16.0,  7.0 / 16.0, 13.0 / 16.0,  5.0 / 16.0
            };
            return kBayer[y * 4 + x];
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Cull Back
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                half4 color : COLOR;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(input.normalOS);
                output.positionCS = posInputs.positionCS;
                output.normalWS = normInputs.normalWS;
                output.color = input.color;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float bayer = ExplosionBayer4x4(input.positionCS.xy);
                clip(input.color.a - bayer * saturate(_DitherScale) - 0.001);

                float3 normalWS = normalize(input.normalWS);
                float3 lightDir = dot(_PixelartLightDirWS.xyz, _PixelartLightDirWS.xyz) > 1e-8
                    ? normalize(_PixelartLightDirWS.xyz)
                    : normalize(GetMainLight().direction);

                float shading = dot(normalWS, lightDir) * 0.16 + normalWS.y * 0.12 + 0.08;
                float temp = saturate(input.color.r * 0.78 + shading + (bayer - 0.5) * 0.12);

                half3 col;
                if (temp >= 0.78)
                    col = _CoreColor.rgb;
                else if (temp >= 0.52)
                    col = _FlameColor.rgb;
                else if (temp >= 0.26)
                    col = _SmokeColor.rgb;
                else
                    col = _AshColor.rgb;

                col = lerp(col, _CoreColor.rgb, saturate(input.color.g) * 0.65);
                return half4(col, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            Cull Back
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.color = input.color;
                return output;
            }

            half4 frag(Varyings input) : SV_TARGET
            {
                float bayer = ExplosionBayer4x4(input.positionCS.xy);
                clip(input.color.a - bayer * saturate(_DitherScale) - 0.001);
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }

            Cull Back
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag

            float _OutlineId;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                half4 color : COLOR;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(input.normalOS);
                output.positionCS = posInputs.positionCS;
                output.normalWS = normInputs.normalWS;
                output.color = input.color;
                return output;
            }

            half4 frag(Varyings input) : SV_TARGET
            {
                float bayer = ExplosionBayer4x4(input.positionCS.xy);
                clip(input.color.a - bayer * saturate(_DitherScale) - 0.001);
                return half4(normalize(input.normalWS), _OutlineId / 127.0);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
