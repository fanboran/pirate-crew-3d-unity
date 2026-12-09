Shader "CheckersBrawl/PixelInkWash"
{
    Properties
    {
        [Header(Sumie Ink Wash)]
        _PaperColor ("Rice Paper Lit Color", Color) = (0.93, 0.90, 0.84, 1)
        _MidInkColor ("Diluted Ink Color", Color) = (0.48, 0.50, 0.52, 1)
        _DarkInkColor ("Charcoal Brush Color", Color) = (0.14, 0.16, 0.19, 1)
        _SealAccentColor ("Vermilion Seal Accent", Color) = (0.85, 0.22, 0.16, 1)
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
                    return half4(lerp(_SealAccentColor.rgb * 0.72, _SealAccentColor.rgb, step(0.1, ndotl * shadow)), 1.0);

                // Rice paper flat top lit areas vs vertical axe-cut cunfa brush strokes on cliff walls
                float washNoise = CloudSeaNoise(ws.xz * 0.55 + ws.y * 0.25);
                if (n.y > 0.68)
                {
                    half3 topCol = (shadow > 0.5)
                        ? lerp(_PaperColor.rgb, _MidInkColor.rgb, step(0.68, washNoise) * 0.35)
                        : lerp(_MidInkColor.rgb, _PaperColor.rgb, 0.25);
                    return half4(topCol, 1.0);
                }

                // Organic layered mountain ink wash fading softly toward mist-shrouded foothills (no diagonal moire stripes)
                float mountainWash = CloudSeaNoise(float2(ws.x * 0.55, ws.y * 0.42)) * 0.60
                                   + CloudSeaNoise(float2(ws.z * 0.65, ws.y * 0.52 + 4.7)) * 0.40;
                float cliffFade = saturate((ws.y + 1.4) * 0.30);
                float inkTone = saturate((1.0 - ndotl * 0.45) * 0.50 + mountainWash * 0.50) * cliffFade;
                if (shadow < 0.5)
                    inkTone = saturate(inkTone + 0.22);

                half3 cliffCol = _PaperColor.rgb;
                if (inkTone > 0.62)
                    cliffCol = _DarkInkColor.rgb;
                else if (inkTone > 0.28)
                    cliffCol = _MidInkColor.rgb;
                else
                    cliffCol = lerp(_PaperColor.rgb, _MidInkColor.rgb, 0.35);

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
