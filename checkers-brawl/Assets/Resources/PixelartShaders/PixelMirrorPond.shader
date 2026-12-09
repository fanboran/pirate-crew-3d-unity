Shader "CheckersBrawl/PixelMirrorPond"
{
    Properties
    {
        [Header(Twilight Mirror Pond)]
        _BaseColor ("Deep Pond Ink Color", Color) = (0.04, 0.06, 0.13, 1)
        _ShallowColor ("Shallow Stone Water Color", Color) = (0.14, 0.21, 0.28, 1)
        _ShoreFoamColor ("Shore Contact Edge Color", Color) = (0.50, 0.54, 0.66, 1)
        _RippleColor ("Twilight Surface Crest Color", Color) = (0.18, 0.14, 0.25, 1)
        _LanternGlowColor ("Lantern Shimmer Color", Color) = (0.98, 0.66, 0.24, 1)
        _PetalColor ("Floating Sakura Petal Color", Color) = (0.95, 0.56, 0.70, 1)

        [Header(Depth And Motion)]
        _WaterOpacity ("Deep Water Opacity", Range(0.0, 1.0)) = 0.88
        _ShallowOpacity ("Shallow Water Opacity", Range(0.0, 1.0)) = 0.34
        _ShadowOpacity ("Shadow Darken Opacity", Range(0.0, 0.7)) = 0.26
        _ShoreWidth ("Shore Contact Depth (m)", Range(0.1, 1.5)) = 0.65
        _RefractionPixels ("Refraction Offset (Art Pixels)", Range(0.0, 3.0)) = 1.4
        _ShadowStep ("Shadow Cut Threshold", Range(0.0, 1.0)) = 0.5

        [Header(Lantern Anchors)]
        _Lantern0 ("Lantern Anchor 0", Vector) = (0, 0, 0, 0)
        _Lantern1 ("Lantern Anchor 1", Vector) = (0, 0, 0, 0)
        _Lantern2 ("Lantern Anchor 2", Vector) = (0, 0, 0, 0)
        _Lantern3 ("Lantern Anchor 3", Vector) = (0, 0, 0, 0)

        [Header(Outline)]
        _OutlinePriority ("Outline Priority", Range(0, 255)) = 64
        _CreaseMode ("Crease Mode", Range(0, 3)) = 0
        _NoOutline ("No Outline", Float) = 1
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent+1"
        }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half4 _ShallowColor;
            half4 _ShoreFoamColor;
            half4 _RippleColor;
            half4 _LanternGlowColor;
            half4 _PetalColor;
            float _WaterOpacity;
            float _ShallowOpacity;
            float _ShadowOpacity;
            float _ShoreWidth;
            float _RefractionPixels;
            float _ShadowStep;
            float4 _Lantern0;
            float4 _Lantern1;
            float4 _Lantern2;
            float4 _Lantern3;
            float _OutlinePriority;
            float _CreaseMode;
            float _NoOutline;
        CBUFFER_END

        // Real petal water-touchdown ripples driven from CPU particle simulation: xy=XZ, z=normalized age [0..1], w=active
        float4 _PetalRipples[12];
        ENDHLSL

        Pass
        {
            Name "MirrorPondForward"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_instancing

            #include "CloudSeaCommon.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS  : TEXCOORD0;
                float  eyeDepth    : TEXCOORD1;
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
                output.positionHCS = TransformWorldToHClip(output.positionWS);
                return output;
            }

            float EvalLanternShimmer(float2 wsXZ, float4 lantern, float qTime, float depthMask)
            {
                if (lantern.w < 0.5)
                    return 0.0;
                float2 delta = wsXZ - lantern.xz;
                // Generous warm dusk shimmer column tapering gently across open pond water
                float dElong = length(float2(delta.x * 1.15, delta.y * 0.58));
                float radiusMask = step(dElong, 1.80) * (1.0 - dElong / 1.80);
                float slat = step(0.46, sin(wsXZ.y * 5.6 + CloudSeaNoise(wsXZ * 1.2) * 2.8 - qTime * 2.1));
                float breakUp = step(0.24, CloudSeaNoise(wsXZ * 1.8 + float2(qTime * 0.12, 0.0)));
                return step(0.24, radiusMask * slat * breakUp) * depthMask;
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float k = max(_PixelartSamplingScale, 1.0);
                float2 artCenterCS = CloudSeaArtPixelCentre(input.positionHCS.xy);
                float2 screenUV = artCenterCS * _ScreenSize.zw;
                float3 ws = CloudSeaArtPixelWorld(input.positionWS, input.positionHCS.xy);

                // 1. Real orthographic water column depth derived from scene geometry depth
                float sceneEye = CloudSeaEyeDepth(SampleSceneDepth(screenUV));
                float depth = max(0.0, sceneEye - input.eyeDepth);

                // 2. Depth-gated pixel refraction reading pond bed & submerged island skirts
                float2 offsetPixels = CloudSeaRefractOffsetEx(ws.xz, _Time.y, _RefractionPixels, 0.34, 8.0);
                float2 refractedUV = screenUV + offsetPixels * k * _ScreenSize.zw;
                float refractedEye = CloudSeaEyeDepth(SampleSceneDepth(refractedUV));
                float2 sampleUV = refractedEye < input.eyeDepth - 0.05 ? screenUV : refractedUV;
                half3 sceneColor = SampleSceneColor(sampleUV).rgb;

                // 3. Real main-light cast shadow onto the pond surface
                float sunMask = CloudSeaSunMask(ws, _ShadowStep);

                // 4. Stepped water absorption from shallow shore ledges to tranquil twilight pond
                float depthBand = saturate(depth / 1.25);
                half3 waterTint = lerp(_ShallowColor.rgb, _BaseColor.rgb, step(0.42, depthBand) * 0.6 + depthBand * 0.4);
                float opacity = lerp(_ShallowOpacity, _WaterOpacity, saturate(depth / 0.85));
                opacity = saturate(opacity + (1.0 - sunMask) * _ShadowOpacity);
                half3 col = lerp(sceneColor, waterTint, opacity);

                // Calm twilight surface drift bands
                float qTime = floor(_Time.y * 8.0) / 8.0;
                float surfaceNoise = CloudSeaNoise(ws.xz * float2(0.32, 0.78) + float2(qTime * 0.14, -qTime * 0.08));
                float calmBand = step(0.62, surfaceNoise) * step(0.16, depth);
                col = lerp(col, _RippleColor.rgb, calmBand * (0.35 + 0.32 * sunMask));

                // 5. Data-driven delicate shoreline contact & contour ripples hugging rock geometry
                float inShore = step(depth, _ShoreWidth) * step(0.002, depth);
                float kiss = step(depth, 0.085) * step(0.002, depth);
                float contourBreak = CloudSeaNoise(ws.xz * 1.45 + float2(qTime * 0.22, -qTime * 0.16));
                float contourWave = sin(depth * 20.0 - qTime * 2.8);
                float shoreRipple = step(0.75, contourWave) * step(0.11, depth) * inShore * step(0.42, contourBreak);
                col = lerp(col, col * 1.15 + _ShoreFoamColor.rgb * 0.32, kiss * (0.55 + 0.25 * sunMask));
                col = lerp(col, col * 1.12 + _ShoreFoamColor.rgb * 0.20, shoreRipple * 0.48);

                // 6. Warm twilight lantern glow pools across open pond water (all 4 lanterns, depth-masked)
                float openDepthMask = step(0.16, depth);
                float stoneLampMask = step(0.30, depth);
                float shimmer = 0.0;
                shimmer = max(shimmer, EvalLanternShimmer(ws.xz, _Lantern0, qTime, stoneLampMask) * 0.65);
                shimmer = max(shimmer, EvalLanternShimmer(ws.xz, _Lantern1, qTime, stoneLampMask) * 0.65);
                shimmer = max(shimmer, EvalLanternShimmer(ws.xz, _Lantern2, qTime, openDepthMask));
                shimmer = max(shimmer, EvalLanternShimmer(ws.xz, _Lantern3, qTime, openDepthMask));
                col = lerp(col, _LanternGlowColor.rgb, shimmer * 0.72);

                // 7. Hairline (~1 art pixel), faint ripples strictly at real falling-petal water touchdown points
                float pxWorld = _PixelartUnitSize > 1e-4 ? _PixelartUnitSize : (1.0 / 36.0);
                float halfBand = pxWorld * 0.65;
                if (depth > 0.14)
                {
                    [unroll]
                    for (int i = 0; i < 12; i++)
                    {
                        float4 rp = _PetalRipples[i];
                        if (rp.w < 0.5)
                            continue;
                        float ageNorm = rp.z;
                        float radius = 0.04 + ageNorm * 0.44;
                        float d = length(ws.xz - rp.xy);
                        float ringHit = step(abs(d - radius), halfBand);
                        float fade = (1.0 - ageNorm) * (1.0 - ageNorm);
                        half3 faintTint = col * 1.18 + _ShoreFoamColor.rgb * 0.16;
                        col = lerp(col, faintTint, ringHit * fade * 0.40);
                    }
                }

                // 8. Soft drifting fallen sakura petals resting gently on open pond water
                float2 pCoord = ws.xz * 0.85 + float2(qTime * 0.14, -qTime * 0.09);
                float2 pCell = floor(pCoord);
                float2 pFrac = frac(pCoord) - 0.5;
                float pHash = CloudSeaHash12(pCell + 11.4);
                if (pHash > 0.84 && depth > 0.18)
                {
                    float2 pOff = (float2(pHash, frac(pHash * 17.3)) - 0.5) * 0.36;
                    if (length(pFrac - pOff) < 0.068)
                        col = lerp(col, _PetalColor.rgb, 0.82);
                }

                return half4(col, 1.0);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
