Shader "CheckersBrawl/PixelWetAsphalt"
{
    Properties
    {
        [Header(Midnight Neon Rooftop)]
        _BaseColor ("Dry Asphalt Color", Color) = (0.11, 0.13, 0.21, 1)
        _ShadeColor ("Dark Asphalt Color", Color) = (0.05, 0.06, 0.12, 1)
        _PuddleColor ("Puddle Mirror Color", Color) = (0.06, 0.09, 0.20, 1)
        _NeonA ("Neon Magenta Reflect", Color) = (1.0, 0.22, 0.72, 1)
        _NeonB ("Neon Cyan Reflect", Color) = (0.14, 0.90, 1.0, 1)

        [Header(Outline)]
        _RimLightColor ("Rim Light Color", Color) = (0.45, 0.85, 1.0, 0.65)
        _OutlinePriority ("Outline Priority", Range(0, 255)) = 128
        _CreaseMode ("Crease Mode", Range(0, 3)) = 2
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
            half4 _BaseColor;
            half4 _ShadeColor;
            half4 _PuddleColor;
            half4 _NeonA;
            half4 _NeonB;
            half4 _RimLightColor;
            float _OutlinePriority;
            float _CreaseMode;
            float _NoOutline;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "WetAsphaltForward"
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

                half3 col = (ndotl > 0.1 && shadow > 0.5) ? _BaseColor.rgb : _ShadeColor.rgb;

                // Building side facade windows (rows of warm/cyan lit rooftop building windows!)
                if (n.y < 0.65)
                {
                    float wx = frac((ws.x + ws.z) * 1.1);
                    float wy = frac(ws.y * 1.35);
                    float isWin = step(0.24, wx) * step(wx, 0.76) * step(0.26, wy) * step(wy, 0.72);
                    float winRnd = CloudSeaHash12(floor(float2((ws.x + ws.z) * 1.1, ws.y * 1.35)));
                    if (isWin > 0.5 && winRnd > 0.35)
                    {
                        half3 winCol = winRnd > 0.70 ? _NeonB.rgb * 0.72 : _NeonA.rgb * 0.62;
                        col = lerp(col, winCol, 0.75);
                    }
                    return half4(col, 1.0);
                }

                // Rooftop wet asphalt rain puddles with neon shimmer + raindrop ripple rings
                float puddleNoise = CloudSeaNoise(ws.xz * 0.52 + 4.3);
                if (puddleNoise > 0.54)
                {
                    col = _PuddleColor.rgb;
                    float streak = sin(ws.z * 5.0 + ws.x * 2.0 + _Time.y * 2.4) * 0.5 + 0.5;
                    half3 neonPick = frac(floor(ws.x * 0.35) * 0.37) > 0.5 ? _NeonA.rgb : _NeonB.rgb;
                    col = lerp(col, neonPick, step(0.58, streak) * 0.58);

                    // Raindrop splash rings inside puddles
                    float2 rCell = floor(ws.xz * 0.9);
                    float2 rLocal = frac(ws.xz * 0.9) - 0.5;
                    float h = CloudSeaHash12(rCell);
                    float tPhase = frac(_Time.y * 1.6 + h * 7.0);
                    float ringDist = abs(length(rLocal) - tPhase * 0.42);
                    float splash = step(ringDist, 0.045) * step(tPhase, 0.85) * step(0.55, h);
                    col = lerp(col, half3(0.75, 0.98, 1.0), splash * 0.85);
                }

                return half4(col, 1.0);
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
