Shader "CheckersBrawl/PixelLavaSurface"
{
    Properties
    {
        [Header(Base)]
        _BaseColor ("Crust Dark Color", Color) = (0.14, 0.08, 0.11, 1)
        _MidCrustColor ("Crust Warm Color", Color) = (0.28, 0.11, 0.12, 1)
        _LavaColor ("Magma Crack Color", Color) = (1.0, 0.34, 0.06, 1)
        _HotColor ("White Hot Core Color", Color) = (1.0, 0.86, 0.28, 1)

        [Header(Flow)]
        _FlowScale ("Noise Scale", Float) = 0.28
        _FlowSpeed ("Flow Speed", Float) = 0.25
        _CrackThreshold ("Crack Threshold", Range(0.1, 0.9)) = 0.50
        _HotThreshold ("Hot Core Threshold", Range(0.3, 0.98)) = 0.76
        _SteppedFps ("Bubble Step FPS", Float) = 6.0

        [Header(Outline)]
        _RimLightColor ("Rim Light Color", Color) = (1.0, 0.4, 0.1, 0.0)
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
            half4 _MidCrustColor;
            half4 _LavaColor;
            half4 _HotColor;
            float _FlowScale;
            float _FlowSpeed;
            float _CrackThreshold;
            float _HotThreshold;
            float _SteppedFps;
            half4 _RimLightColor;
            float _OutlinePriority;
            float _CreaseMode;
            float _NoOutline;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "LavaForward"
            Tags { "LightMode" = "UniversalForward" }

            Cull Back
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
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

                float k = max(_PixelartSamplingScale, 1.0);
                float3 ws = CloudSeaArtPixelWorld(input.positionWS, input.positionHCS.xy);

                float stepT = floor(_Time.y * _SteppedFps) / max(_SteppedFps, 1.0);
                float2 flowUV = ws.xz * _FlowScale + float2(stepT * _FlowSpeed, stepT * _FlowSpeed * 0.45);
                float n1 = CloudSeaNoise(flowUV);
                float n2 = CloudSeaNoise(ws.xz * (_FlowScale * 2.1) - float2(stepT * _FlowSpeed * 0.7, -stepT * _FlowSpeed * 0.5));
                float heat = saturate(n1 * 0.62 + n2 * 0.38);

                half3 col = _BaseColor.rgb;
                col = lerp(col, _MidCrustColor.rgb, step(_CrackThreshold - 0.14, heat));
                col = lerp(col, _LavaColor.rgb, step(_CrackThreshold, heat));
                col = lerp(col, _HotColor.rgb, step(_HotThreshold, heat));

                // Stepped popping magma bubbles locked to art pixels
                float2 artPx = floor(input.positionHCS.xy / k);
                float bHash = CloudSeaHash12(artPx + floor(fmod(_Time.y, 32.0) * _SteppedFps) * 13.0);
                float bubble = step(0.985, bHash) * step(_CrackThreshold, heat);
                col = lerp(col, _HotColor.rgb, bubble);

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
