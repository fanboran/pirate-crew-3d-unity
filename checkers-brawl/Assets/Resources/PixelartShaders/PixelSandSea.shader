Shader "CheckersBrawl/PixelSandSea"
{
    Properties
    {
        [Header(Sunbaked Desert Sand)]
        _Mode ("Mode (0=SandSea 1=SandstoneRuin)", Float) = 0.0
        _BaseColor ("Sand Lit Color", Color) = (0.94, 0.74, 0.40, 1)
        _MidColor ("Sand Mid Color", Color) = (0.82, 0.56, 0.25, 1)
        _ShadeColor ("Sand Shadow Color", Color) = (0.58, 0.34, 0.16, 1)
        _GlintColor ("Quartz Sparkle Color", Color) = (1.0, 0.96, 0.78, 1)

        [Header(Outline)]
        _RimLightColor ("Rim Light Color", Color) = (1.0, 0.90, 0.65, 0.45)
        _OutlinePriority ("Outline Priority", Range(0, 255)) = 64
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
            float _Mode;
            half4 _BaseColor;
            half4 _MidColor;
            half4 _ShadeColor;
            half4 _GlintColor;
            half4 _RimLightColor;
            float _OutlinePriority;
            float _CreaseMode;
            float _NoOutline;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "SandSeaForward"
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

                if (_Mode < 0.5)
                {
                    // Stepped wind-rippled sand sea dunes + blowing sand streaks + quartz sparkles
                    float t = _Time.y;
                    float macroDune = sin(ws.x * 0.45 + ws.z * 0.32 + CloudSeaNoise(ws.xz * 0.18) * 3.0);
                    float microRipple = sin(ws.x * 3.2 + ws.z * 2.1 - t * 0.9 + CloudSeaNoise(ws.xz * 0.65) * 1.8);
                    float val = macroDune * 0.58 + microRipple * 0.42;

                    half3 sandCol = _ShadeColor.rgb;
                    if (val > -0.15) sandCol = _MidColor.rgb;
                    if (val > 0.28) sandCol = _BaseColor.rgb;

                    // Subtle drifting surface sand sheen streak
                    float gust = CloudSeaNoise(ws.xz * float2(0.18, 0.55) + float2(-t * 1.4, -t * 0.45));
                    sandCol = lerp(sandCol, _GlintColor.rgb, step(0.76, gust) * 0.40);

                    // Noon quartz sun glints
                    float glint = step(0.972, CloudSeaNoise(ws.xz * 4.5 + float2(floor(t * 4.0) * 0.19, 0.0)));
                    sandCol = lerp(sandCol, _GlintColor.rgb, glint * 0.90);

                    if (shadow < 0.5)
                        sandCol = lerp(sandCol, _ShadeColor.rgb, 0.58);
                    return half4(sandCol, 1.0);
                }

                // Sunbaked carved sandstone ruin masonry with drifted sand tops
                half3 stoneCol = _ShadeColor.rgb;
                if (ndotl > 0.08 && shadow > 0.5) stoneCol = _MidColor.rgb;
                if (ndotl > 0.48 && shadow > 0.5) stoneCol = _BaseColor.rgb;

                // Carved ashlar stone block bands on walls
                if (n.y < 0.65)
                {
                    float course = step(0.90, frac(ws.y * 1.6));
                    float joint = step(0.92, frac((ws.x + ws.z) * 0.75 + floor(ws.y * 1.6) * 0.5));
                    stoneCol = lerp(stoneCol, _ShadeColor.rgb * 0.78, max(course, joint) * 0.65);
                }
                else
                {
                    // Drifted dune-sand tongue across sunbaked terrace tops
                    float drift = CloudSeaNoise(ws.xz * 0.55);
                    stoneCol = lerp(stoneCol, _GlintColor.rgb, step(0.62, drift) * 0.35);
                }

                return half4(stoneCol, 1.0);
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
