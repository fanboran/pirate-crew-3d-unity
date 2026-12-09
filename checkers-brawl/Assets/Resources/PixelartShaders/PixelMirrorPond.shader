Shader "CheckersBrawl/PixelMirrorPond"
{
    Properties
    {
        [Header(Twilight Mirror Pond)]
        _BaseColor ("Deep Water Ink Color", Color) = (0.05, 0.07, 0.14, 1)
        _RippleColor ("Dusk Sky Reflection Color", Color) = (0.28, 0.16, 0.28, 1)
        _LanternGlowColor ("Lantern Warm Reflection", Color) = (1.0, 0.62, 0.20, 1)
        _PetalColor ("Floating Maple Petal Color", Color) = (0.90, 0.24, 0.14, 1)

        [Header(Outline)]
        _RimLightColor ("Rim Light Color", Color) = (1.0, 0.7, 0.35, 0.3)
        _OutlinePriority ("Outline Priority", Range(0, 255)) = 64
        _CreaseMode ("Crease Mode", Range(0, 3)) = 0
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

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half4 _RippleColor;
            half4 _LanternGlowColor;
            half4 _PetalColor;
            half4 _RimLightColor;
            float _OutlinePriority;
            float _CreaseMode;
            float _NoOutline;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "MirrorPondForward"
            Tags { "LightMode" = "UniversalForward" }

            Cull Back
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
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
                half3 col = _BaseColor.rgb;

                // Subtle twilight horizontal water shimmer bands
                float wave = sin(ws.z * 2.2 + ws.x * 0.4 + _Time.y * 1.1) * 0.5 + 0.5;
                float n = CloudSeaNoise(ws.xz * 0.38 + float2(_Time.y * 0.15, -_Time.y * 0.1));
                float band = step(0.55, wave * 0.5 + n * 0.5);
                col = lerp(col, _RippleColor.rgb, band * 0.65);

                // Warm amber lantern glow pools & expanding concentric water rings
                float2 pA = float2(-3.2, 2.4);
                float2 pB = float2(3.6, -2.1);
                float dA = length(ws.xz - pA);
                float dB = length(ws.xz - pB);

                float glowMask = max(saturate(1.0 - dA / 5.5), saturate(1.0 - dB / 5.5));
                float ringA = step(0.84, sin(dA * 3.8 - _Time.y * 3.2)) * saturate(1.0 - dA / 6.0);
                float ringB = step(0.86, sin(dB * 3.4 - _Time.y * 2.8 + 1.5)) * saturate(1.0 - dB / 6.0);
                float warmShimmer = step(0.45, glowMask * (0.65 + 0.35 * sin(ws.z * 4.5 + _Time.y * 2.4)));
                col = lerp(col, _LanternGlowColor.rgb * 0.72, warmShimmer * 0.55);
                col = lerp(col, _LanternGlowColor.rgb, max(ringA, ringB) * 0.85);

                // Sparse drifting fallen autumn petals on the water surface
                float2 petalCoord = ws.xz * 0.85 + float2(_Time.y * 0.22, -_Time.y * 0.14);
                float2 pCell = floor(petalCoord);
                float2 pFrac = frac(petalCoord) - 0.5;
                float pHash = CloudSeaHash12(pCell);
                if (pHash > 0.84 && length(pFrac - (float2(pHash, frac(pHash * 13.7)) - 0.5) * 0.4) < 0.08)
                    col = _PetalColor.rgb;

                return half4(col, 1.0);
            }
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
