Shader "CheckersBrawl/PixelGelSoftbody"
{
    Properties
    {
        [Header(Gel Optics)]
        _BodyColor ("Gel Body Color", Color) = (0.12, 0.88, 0.56, 1)
        _CoreColor ("Subsurface Core Color", Color) = (0.48, 1.0, 0.72, 1)
        _EdgeColor ("Rim SSS Color", Color) = (0.78, 1.0, 0.90, 1)
        _GelSpecColor ("Specular Highlight Color", Color) = (1.0, 1.0, 1.0, 1)
        _Opacity ("Base Opacity", Range(0.05, 0.95)) = 0.42
        _RefractPixels ("Refraction (Art Pixels)", Range(0.0, 6.0)) = 3.2
        _RimStep ("Fresnel Rim Step", Range(0.1, 0.95)) = 0.52
        _SpecThreshold ("Specular Cutoff", Range(0.5, 0.99)) = 0.88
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
            half4 _BodyColor;
            half4 _CoreColor;
            half4 _EdgeColor;
            half4 _GelSpecColor;
            float _Opacity;
            float _RefractPixels;
            float _RimStep;
            float _SpecThreshold;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "GelTransparentForward"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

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
                float3 normalOS   : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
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
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.eyeDepth = -TransformWorldToView(output.positionWS).z;
                output.positionCS = TransformWorldToHClip(output.positionWS);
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

                float3 normalWS = normalize(input.normalWS);
                float3 viewDir = normalize(GetWorldSpaceViewDir(ws));
                float3 lightDir = CloudSeaLightDir(normalize(float3(0.45, 0.85, -0.3)));

                // Art-pixel snapped normal-based screen refraction with depth safety gate
                float3 normalVS = TransformWorldToViewDir(normalWS, true);
                float2 refrPx = round(normalVS.xy * _RefractPixels);
                float2 refractedUV = screenUV + refrPx * k * _ScreenSize.zw;
                float sceneEye = CloudSeaEyeDepth(SampleSceneDepth(refractedUV));
                float2 sampleUV = sceneEye < input.eyeDepth - 0.05 ? screenUV : refractedUV;
                half3 bg = SampleSceneColor(sampleUV).rgb;

                // Back-lit subsurface transmission + fresnel edge glow + internal caustic cell
                float ndotl = dot(normalWS, lightDir);
                float backTransmit = saturate(dot(-lightDir, viewDir) * 0.5 + 0.5);
                float fresnel = 1.0 - saturate(dot(normalWS, viewDir));
                float rimBand = step(_RimStep, fresnel);

                // Stepped caustics ribbon inside gel
                float causticWave = CloudSeaNoise(ws.xz * 1.4 + float2(_Time.y * 0.35, -_Time.y * 0.25) + ws.y * 0.8);
                float causticMask = step(0.66, causticWave);

                half3 gelTint = lerp(_BodyColor.rgb, _CoreColor.rgb, step(0.15, ndotl * 0.5 + 0.5) * 0.65 + backTransmit * 0.35);
                gelTint = lerp(gelTint, _EdgeColor.rgb, max(rimBand * 0.72, causticMask * 0.35));

                // Crisp cel specular streak
                float3 halfVec = normalize(lightDir + viewDir);
                float spec = step(_SpecThreshold, saturate(dot(normalWS, halfVec)));

                half alpha = saturate(_Opacity + rimBand * 0.32);
                half3 color = lerp(bg * lerp(half3(1,1,1), _CoreColor.rgb, 0.45), gelTint, alpha);
                color = lerp(color, _GelSpecColor.rgb, spec);

                return half4(color, 1.0);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
