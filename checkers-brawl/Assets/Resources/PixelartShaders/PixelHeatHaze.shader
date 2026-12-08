Shader "CheckersBrawl/PixelHeatHaze"
{
    Properties
    {
        [Header(Heat Haze)]
        _ShiftPixels ("Max Pixel Shift", Range(0.0, 4.0)) = 1.6
        _WaveFreq ("Vertical Wave Freq", Float) = 2.6
        _WaveSpeed ("Rise Speed", Float) = 5.5
        _HazeFps ("Stepped FPS", Float) = 10.0
        _WarmTint ("Warm Shimmer Tint", Color) = (1.0, 0.55, 0.22, 0.14)
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent+1"
            "RenderPipeline" = "UniversalPipeline"
        }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float _ShiftPixels;
            float _WaveFreq;
            float _WaveSpeed;
            float _HazeFps;
            half4 _WarmTint;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "HeatHazeForward"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            #include "CloudSeaCommon.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float  eyeDepth   : TEXCOORD2;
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
                output.eyeDepth = -TransformWorldToView(output.positionWS).z;
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.uv = input.uv;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float k = max(_PixelartSamplingScale, 1.0);
                float2 artCenter = CloudSeaArtPixelCentre(input.positionCS.xy);
                float2 screenUV = artCenter * _ScreenSize.zw;
                float3 ws = CloudSeaArtPixelWorld(input.positionWS, input.positionCS.xy);

                // Radial dithered falloff so heat shimmer shows zero hard quad/oval sticker borders
                float2 centered = input.uv * 2.0 - 1.0;
                float radial = saturate(1.0 - dot(centered, centered));
                float dither = CloudSeaHash12(floor(input.positionCS.xy / k));
                float mask = step(0.18 + dither * 0.25, radial);

                float tStep = floor(_Time.y * _HazeFps) / max(_HazeFps, 1.0);
                float wave = sin(ws.y * _WaveFreq - tStep * _WaveSpeed + ws.x * 1.3 + ws.z * 1.1);
                float shiftX = round(wave * _ShiftPixels) * mask;
                float shiftY = round(cos(ws.y * _WaveFreq * 0.7 - tStep * _WaveSpeed * 0.8) * (_ShiftPixels * 0.45)) * mask;

                float2 shiftedUV = screenUV + float2(shiftX, shiftY) * k * _ScreenSize.zw;
                float sceneEye = CloudSeaEyeDepth(SampleSceneDepth(shiftedUV));
                float2 sampleUV = sceneEye < input.eyeDepth - 0.05 ? screenUV : shiftedUV;
                half3 sceneCol = SampleSceneColor(sampleUV).rgb;

                float peakWarm = smoothstep(0.65, 1.0, abs(wave)) * radial * _WarmTint.a;
                half3 color = lerp(sceneCol, _WarmTint.rgb, peakWarm);
                return half4(color, mask);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
