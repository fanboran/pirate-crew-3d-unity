Shader "CheckersBrawl/PixelInkWash"
{
    Properties
    {
        [Header(Sumie Ink Wash)]
        _PaperColor ("Rice Paper Lit Color", Color) = (0.93, 0.90, 0.83, 1)
        _MidInkColor ("Diluted Ink Color", Color) = (0.36, 0.45, 0.47, 1)
        _DarkInkColor ("Charcoal Brush Color", Color) = (0.14, 0.18, 0.21, 1)
        _QingLvColor ("Mineral Green Tint", Color) = (0.36, 0.55, 0.45, 1)
        _QingLvBlend ("QingLv Mix", Range(0.0, 1.0)) = 0.0
        _ToneBias ("Ink Tone Bias", Range(-0.5, 0.5)) = 0.0
        _MistFadeBottom ("Mist Fade Bottom Y", Float) = -1.6
        _MistFadeRange ("Mist Fade Range", Float) = 2.6
        _SealAccentColor ("Vermilion Seal Accent", Color) = (0.80, 0.23, 0.16, 1)
        _SealFactor ("Seal Accent Mix", Range(0.0, 1.0)) = 0.0

        [Header(Outline)]
        _RimLightColor ("Rim Light Color", Color) = (0.95, 0.92, 0.86, 0.35)
        _OutlinePriority ("Outline Priority", Range(0, 255)) = 128
        _CreaseMode ("Crease Mode", Range(0, 3)) = 1
        _NoOutline ("No Outline", Float) = 0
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
            half4 _PaperColor;
            half4 _MidInkColor;
            half4 _DarkInkColor;
            half4 _QingLvColor;
            float _QingLvBlend;
            float _ToneBias;
            float _MistFadeBottom;
            float _MistFadeRange;
            half4 _SealAccentColor;
            float _SealFactor;
            half4 _RimLightColor;
            float _OutlinePriority;
            float _CreaseMode;
            float _NoOutline;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "InkWashForward"
            Tags { "LightMode" = "UniversalForward" }

            Cull Back
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_instancing

            #include "CloudSeaCommon.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS  : TEXCOORD0;
                float3 normalWS    : TEXCOORD1;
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
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.positionHCS = TransformWorldToHClip(output.positionWS);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float3 ws = CloudSeaArtPixelWorld(input.positionWS, input.positionHCS.xy);
                float3 n = normalize(input.normalWS);
                float3 lightDir = CloudSeaLightDir(normalize(float3(0.45, 0.85, -0.3)));

                float4 shadowCoord = TransformWorldToShadowCoord(ws);
                Light mainLight = GetMainLight(shadowCoord);
                float shadow = mainLight.distanceAttenuation * mainLight.shadowAttenuation;
                float ndotl = dot(n, lightDir);

                if (_SealFactor > 0.5)
                {
                    half3 sealCol = lerp(_SealAccentColor.rgb * 0.72, _SealAccentColor.rgb, step(0.08, ndotl * shadow));
                    return half4(sealCol, 1.0);
                }

                // Rice paper flat terrace tops: subtle xuan-paper ink wash pools & clean shadow step
                float washNoise = CloudSeaNoise(ws.xz * 0.52 + ws.y * 0.22);
                if (n.y > 0.72)
                {
                    half3 paperLit = lerp(_PaperColor.rgb, _MidInkColor.rgb, step(0.72, washNoise) * 0.22);
                    half3 paperShade = lerp(_PaperColor.rgb, _MidInkColor.rgb, 0.34);
                    half3 topCol = (shadow > 0.5) ? paperLit : paperShade;
                    if (_QingLvBlend > 0.05)
                    {
                        half3 mossTop = (shadow > 0.5) ? _QingLvColor.rgb : _QingLvColor.rgb * 0.72;
                        topCol = lerp(topCol, mossTop, _QingLvBlend);
                    }
                    return half4(topCol, 1.0);
                }

                // Vertical axe-cut cunfa brush wash + mineral blue-green (QingLv) shoulder tint
                float verticalBrush = CloudSeaNoise(float2(ws.x * 0.62, ws.y * 0.34)) * 0.58
                                    + CloudSeaNoise(float2(ws.z * 0.68, ws.y * 0.42 + 4.7)) * 0.42;
                float mistFade = saturate((ws.y - _MistFadeBottom) / max(0.25, _MistFadeRange));
                float inkTone = saturate((1.0 - ndotl * 0.48) * 0.48 + verticalBrush * 0.48 + _ToneBias);
                if (shadow < 0.5)
                    inkTone = saturate(inkTone + 0.20);
                inkTone *= lerp(0.32, 1.0, mistFade);

                // Stepped sumi-e ink bands (no muddy continuous gradients)
                half3 cliffCol;
                if (inkTone > 0.68)
                    cliffCol = _DarkInkColor.rgb;
                else if (inkTone > 0.42)
                    cliffCol = _MidInkColor.rgb;
                else if (inkTone > 0.20)
                    cliffCol = lerp(_PaperColor.rgb, _MidInkColor.rgb, 0.45);
                else
                    cliffCol = lerp(_PaperColor.rgb, _MidInkColor.rgb, 0.14);

                // Mineral blue-green (QingLv) wash on mountain shoulders & sunlit upper ridges
                if (_QingLvBlend > 0.02)
                {
                    float qingMask = step(0.35, mistFade) * step(-0.10, ndotl);
                    half3 qingCol = (shadow > 0.5) ? _QingLvColor.rgb : lerp(_QingLvColor.rgb, _DarkInkColor.rgb, 0.45);
                    cliffCol = lerp(cliffCol, qingCol, _QingLvBlend * lerp(0.55, 1.0, qingMask));
                }

                return half4(cliffCol, 1.0);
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
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/CommonMaterial.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/ShadowCasterPass.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Back
            HLSLPROGRAM
            #pragma vertex DepthOnlyVertex
            #pragma fragment DepthOnlyFragment
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthOnlyPass.hlsl"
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
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            float _OutlineId;
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionHCS : SV_POSITION; float3 normalWS : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID UNITY_VERTEX_OUTPUT_STEREO };
            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionHCS = TransformObjectToHClip(input.positionOS.xyz);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }
            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                return half4(normalize(input.normalWS), _OutlineId / 127.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
