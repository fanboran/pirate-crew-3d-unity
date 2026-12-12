// ============================================================================
// CloudSeaUnderwaterOutlined.shader —— 云端漫步水下可描边主生物着色器
//
// 【职责】继承 CloudSeaUnderwater 的平面两档卡通着⾊、关节蒙皮与物理投影通道，
//   并补齐经 CloudSeaPlaceSkinned 同步蒙皮的 DepthOnly 与 DepthNormals 通道：
//   - 让游鱼 / 魔鬼鱼 / 章鱼 / 海龟 / 巨螯蟹 / 海星等主角水下生物拥有完整深度与法线，
//     供 PostLineOutline 绘制与水色协调的色相偏移外轮廓线；
//   - 通过较高的默认 _OutlinePriority（160 > 海床 128）保护底栖生物细肢轮廓；
//   - 细小诱饵鱼群 / 海葵 / 海草 / 珊瑚仍走无描边的 CloudSeaUnderwater。
// ============================================================================

Shader "CheckersBrawl/CloudSea/CloudSeaUnderwaterOutlined"
{
    Properties
    {
        [Header(Albedo And Bands)]
        _BaseColor ("固有色", Color) = (1, 1, 1, 1)
        _HighlightColor ("受光面色（乘固有色）", Color) = (1.04, 1.02, 0.96, 1)
        _ShadowColor ("背光面色（乘固有色，偏冷）", Color) = (0.68, 0.74, 0.92, 1)
        _BandCut ("明暗切点（越大暗面越多）", Range(0.0, 1.0)) = 0.5
        _Wrap ("半兰伯特偏移（越大暗面越少）", Range(0.0, 0.5)) = 0.25
        [ToggleUI] _TwoSidedLight ("薄片（鳍 / 海草）", Float) = 0

        [Header(Island Shadow)]
        _ShadowStep ("岛影切点（阴影衰减不低于该值算阳光）", Range(0.0, 1.0)) = 0.5
        _IslandShadowTint ("影区乘色（偏冷，不压死）", Color) = (0.70, 0.78, 0.95, 1)

        [Header(Sway)]
        _SwayAmplitude ("梢部摆幅（米）", Range(0.0, 0.5)) = 0.0
        _SwaySpeed ("摆动角速度（弧度/秒）", Range(0.0, 6.0)) = 1.2
        _SwayFps ("定帧帧率（次/秒，0 = 连续）", Range(0, 30)) = 0
        _SwayDirection ("摆动方向（世界 XZ）", Vector) = (1, 0.35, 0, 0)

        [Header(Outline)]
        _OutlinePriority ("像素块归属优先级（描边用）", Range(0, 255)) = 160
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
        #include "CloudSeaAnim.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half4 _HighlightColor;
            half4 _ShadowColor;
            float _BandCut;
            float _Wrap;
            float _TwoSidedLight;

            float _ShadowStep;
            half4 _IslandShadowTint;

            float _SwayAmplitude;
            float _SwaySpeed;
            float _SwayFps;
            half4 _SwayDirection;

            float _OutlinePriority;
        CBUFFER_END

        float3 CloudSeaSwayOffset(float3 rootWS, float2 uv0, float2 uv2)
        {
            if (uv2.x >= 0.5)
                return 0.0.xxx;
            float weight = uv0.x * uv0.x;
            if (weight <= 0.0 || _SwayAmplitude <= 0.0)
                return 0.0.xxx;

            float t = _SwayFps > 0.5 ? floor(_Time.y * _SwayFps) / _SwayFps : _Time.y;
            float swing = sin(t * _SwaySpeed + rootWS.x * 0.9 + rootWS.z * 1.1)
                + 0.35 * sin(t * _SwaySpeed * 2.3 + rootWS.z * 2.7);
            float2 dir = normalize(_SwayDirection.xz + 1e-5);
            return float3(dir.x, 0.0, dir.y) * (swing * _SwayAmplitude * weight);
        }

        float3 CloudSeaPlace(float3 positionOS, float2 uv0, float2 uv2)
        {
            float3 positionWS = TransformObjectToWorld(positionOS);
            positionWS += CloudSeaSwayOffset(positionWS, uv0, uv2);
            return positionWS;
        }

        float3 CloudSeaPlaceSkinned(float3 positionOS, inout float3 normalOS, float2 uv0, float2 uv1,
                                    float2 uv2)
        {
            CloudSeaSkin(positionOS, normalOS, uv0, uv1, uv2);
            return CloudSeaPlace(positionOS, uv0, uv2);
        }

        struct CloudSeaAttributes
        {
            float4 positionOS : POSITION;
            float3 normalOS   : NORMAL;
            float2 uv         : TEXCOORD0;
            float2 uv1        : TEXCOORD1;
            float2 uv2        : TEXCOORD2;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct CloudSeaVaryings
        {
            float4 positionCS : SV_POSITION;
            float3 positionWS : TEXCOORD0;
            float3 normalWS   : TEXCOORD1;
            float  swayWeight : TEXCOORD2;
            UNITY_VERTEX_INPUT_INSTANCE_ID
            UNITY_VERTEX_OUTPUT_STEREO
        };

        CloudSeaVaryings CloudSeaVertex(CloudSeaAttributes input)
        {
            CloudSeaVaryings output;
            UNITY_SETUP_INSTANCE_ID(input);
            UNITY_TRANSFER_INSTANCE_ID(input, output);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

            float3 normalOS = input.normalOS;
            output.positionWS = CloudSeaPlaceSkinned(input.positionOS.xyz, normalOS, input.uv, input.uv1,
                input.uv2);
            output.normalWS = TransformObjectToWorldNormal(normalOS);
            output.swayWeight = input.uv.x * input.uv.x;
            output.positionCS = TransformWorldToHClip(output.positionWS);
            return output;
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
            #pragma vertex   CloudSeaVertex
            #pragma fragment frag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_instancing

            #include "CloudSeaCommon.hlsl"

            half4 frag(CloudSeaVaryings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);

                float k = max(_PixelartSamplingScale, 1.0);
                float2 dpx = (floor(input.positionCS.xy / k) + 0.5) * k - input.positionCS.xy;
                float3 ws = input.positionWS + ddx(input.positionWS) * dpx.x + ddy(input.positionWS) * dpx.y;
                float3 normalWS = normalize(input.normalWS
                    + ddx(input.normalWS) * dpx.x + ddy(input.normalWS) * dpx.y);

                float sun = CloudSeaSunMask(CloudSeaShadowProbe(ws), _ShadowStep);

                float ndl = dot(normalWS, CloudSeaLightDir(GetMainLight().direction));
                if (_TwoSidedLight > 0.5)
                    ndl = abs(ndl);
                float lit = step(_BandCut, ndl * 0.5 + 0.5 + _Wrap);

                float3 color = _BaseColor.rgb * lerp(_ShadowColor.rgb, _HighlightColor.rgb, lit);
                color *= lerp(_IslandShadowTint.rgb, float3(1.0, 1.0, 1.0), sun);
                return half4(color, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }

            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma vertex   CloudSeaShadowVertex
            #pragma fragment ShadowPassFragment

            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/CommonMaterial.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/ShadowCasterPass.hlsl"

            Varyings CloudSeaShadowVertex(CloudSeaAttributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);

                float3 normalOS = input.normalOS;
                float3 positionWS = CloudSeaPlaceSkinned(input.positionOS.xyz, normalOS, input.uv,
                    input.uv1, input.uv2);
                float3 normalWS = TransformObjectToWorldNormal(normalOS);

#if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 lightDirectionWS = normalize(_LightPosition - positionWS);
#else
                float3 lightDirectionWS = _LightDirection;
#endif

                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS));
#if UNITY_REVERSED_Z
                positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
#else
                positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
#endif

                output.positionCS = positionCS;
                return output;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ZTest LEqual
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma vertex   CloudSeaDepthVertex
            #pragma fragment CloudSeaDepthFragment
            #pragma multi_compile_instancing

            struct DepthOnlyVaryings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            DepthOnlyVaryings CloudSeaDepthVertex(CloudSeaAttributes input)
            {
                DepthOnlyVaryings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float3 normalOS = input.normalOS;
                float3 positionWS = CloudSeaPlaceSkinned(input.positionOS.xyz, normalOS, input.uv,
                    input.uv1, input.uv2);
                output.positionCS = TransformWorldToHClip(positionWS);
                return output;
            }

            half4 CloudSeaDepthFragment(DepthOnlyVaryings input) : SV_TARGET
            {
                UNITY_SETUP_INSTANCE_ID(input);
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }

            ZWrite On
            ZTest LEqual
            Cull Back

            HLSLPROGRAM
            #pragma vertex   CloudSeaDepthNormalsVertex
            #pragma fragment CloudSeaDepthNormalsFragment
            #pragma multi_compile_instancing

            float _OutlineId;

            struct DepthNormalsVaryings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS   : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            DepthNormalsVaryings CloudSeaDepthNormalsVertex(CloudSeaAttributes input)
            {
                DepthNormalsVaryings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float3 normalOS = input.normalOS;
                float3 positionWS = CloudSeaPlaceSkinned(input.positionOS.xyz, normalOS, input.uv,
                    input.uv1, input.uv2);
                output.positionCS = TransformWorldToHClip(positionWS);
                output.normalWS = TransformObjectToWorldNormal(normalOS);
                return output;
            }

            half4 CloudSeaDepthNormalsFragment(DepthNormalsVaryings input) : SV_TARGET
            {
                UNITY_SETUP_INSTANCE_ID(input);
                return half4(normalize(input.normalWS), _OutlineId / 127.0);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
