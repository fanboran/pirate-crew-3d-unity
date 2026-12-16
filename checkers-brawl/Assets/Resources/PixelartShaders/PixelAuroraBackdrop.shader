Shader "CheckersBrawl/PixelAuroraBackdrop"
{
    Properties
    {
        [Header(Polar Aurora Void)]
        _ZenithColor ("Polar Zenith Color", Color) = (0.012, 0.030, 0.078, 1)
        _MidSkyColor ("Polar Horizon Band Color", Color) = (0.048, 0.125, 0.240, 1)
        _HorizonColor ("Lower Abyss Color", Color) = (0.018, 0.046, 0.105, 1)
        _AuroraCore ("Aurora Bright Lower Emerald", Color) = (0.28, 1.00, 0.60, 1)
        _AuroraMid ("Aurora Mid Turquoise", Color) = (0.14, 0.84, 0.86, 1)
        _AuroraHigh ("Aurora Upper Violet", Color) = (0.74, 0.26, 0.96, 1)
        _StarColor ("Star Tint", Color) = (0.86, 0.95, 1.0, 1)
        _WarmStarColor ("Warm Star Tint", Color) = (1.0, 0.91, 0.74, 1)
        _FlowSpeed ("Aurora Wave Speed", Float) = 0.65
        _Intensity ("Aurora Intensity", Float) = 1.65
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "Queue" = "Geometry-50"
            "RenderPipeline" = "UniversalPipeline"
        }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _ZenithColor;
            half4 _MidSkyColor;
            half4 _HorizonColor;
            half4 _AuroraCore;
            half4 _AuroraMid;
            half4 _AuroraHigh;
            half4 _StarColor;
            half4 _WarmStarColor;
            float _FlowSpeed;
            float _Intensity;
        CBUFFER_END

        // Global horizontal azimuth phase driven by DebugOrbitCamera yaw [0..1 per 360 deg]
        float _AuroraYawOffset;
        ENDHLSL

        Pass
        {
            Name "AuroraBackdropForward"
            Tags { "LightMode" = "UniversalForward" }

            Cull Off
            ZWrite Off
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
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                float2 clipXY = input.uv * 2.0 - 1.0;
                #if UNITY_REVERSED_Z
                    float clipZ = 0.0005;
                #else
                    float clipZ = 0.9995;
                #endif
                output.positionHCS = float4(clipXY, clipZ, 1.0);
                return output;
            }

            float Hash13(float3 p3)
            {
                p3 = frac(p3 * 0.1031);
                p3 += dot(p3, p3.zyx + 31.32);
                return frac((p3.x + p3.y) * p3.z);
            }

            float3 Hash32(float2 p)
            {
                float3 p3 = frac(float3(p.xyx) * float3(0.1031, 0.1030, 0.0973));
                p3 += dot(p3, p3.yxz + 33.33);
                return frac((p3.xxy + p3.yzz) * p3.zyx);
            }

            float ValueNoise3(float3 x)
            {
                float3 i = floor(x);
                float3 f = frac(x);
                f = f * f * (3.0 - 2.0 * f);

                float n000 = Hash13(i + float3(0, 0, 0));
                float n100 = Hash13(i + float3(1, 0, 0));
                float n010 = Hash13(i + float3(0, 1, 0));
                float n110 = Hash13(i + float3(1, 1, 0));
                float n001 = Hash13(i + float3(0, 0, 1));
                float n101 = Hash13(i + float3(1, 0, 1));
                float n011 = Hash13(i + float3(0, 1, 1));
                float n111 = Hash13(i + float3(1, 1, 1));

                float nx00 = lerp(n000, n100, f.x);
                float nx10 = lerp(n010, n110, f.x);
                float nx01 = lerp(n001, n101, f.x);
                float nx11 = lerp(n011, n111, f.x);
                float nxy0 = lerp(nx00, nx10, f.y);
                float nxy1 = lerp(nx01, nx11, f.y);
                return lerp(nxy0, nxy1, f.z);
            }

            float AuroraFbm(float3 p)
            {
                float s = 0.0;
                float a = 0.5;
                for (int i = 0; i < 3; i++)
                {
                    s += a * ValueNoise3(p);
                    p = p * 2.07 + float3(7.1, 3.7, 5.3);
                    a *= 0.5;
                }
                return s;
            }

            float Bayer4x4(float2 artPx)
            {
                int2 idx = int2(fmod(abs(artPx), 4.0));
                int x = idx.x;
                int y = idx.y;
                int m[16] = {
                     0,  8,  2, 10,
                    12,  4, 14,  6,
                     3, 11,  1,  9,
                    15,  7, 13,  5
                };
                return (float(m[y * 4 + x]) + 0.5) / 16.0;
            }

            half3 EvalStarLayer(float2 wrapPx, float cellSize, float threshold, float allowCross, float auroraMask, float t)
            {
                float2 cell = floor(wrapPx / cellSize);
                float2 local = wrapPx - cell * cellSize;
                float3 h = Hash32(cell + float2(cellSize * 1.7, cellSize * 0.9));
                if (h.z < threshold)
                    return half3(0.0, 0.0, 0.0);

                float2 starPos = floor((0.18 + 0.64 * h.xy) * cellSize) + 0.5;
                float2 d = abs(local - starPos);

                float twinkle = 0.65 + 0.35 * sin(t * (1.2 + h.x * 2.6) + h.y * 40.0);
                float dimBehindAurora = saturate(1.0 - auroraMask * 0.82);

                half3 tint = h.y > 0.78 ? _WarmStarColor.rgb : _StarColor.rgb;
                float starAlpha = 0.0;

                if (d.x < 0.6 && d.y < 0.6)
                {
                    starAlpha = (0.45 + 0.55 * frac(h.z * 17.3)) * twinkle;
                }
                else if (allowCross > 0.5 && h.z > 0.965 && max(d.x, d.y) < 1.6 && min(d.x, d.y) < 0.6)
                {
                    // Subtle 4-pixel glint cross on rare bright anchor stars
                    starAlpha = 0.32 * saturate(sin(t * 2.1 + h.x * 19.0) * 0.5 + 0.5);
                }

                return tint * (starAlpha * dimBehindAurora);
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float k = max(_PixelartSamplingScale, 1.0);
                float2 artPx = floor(input.positionHCS.xy / k);
                float2 canvasSize = max(_ScreenSize.xy / k, float2(320.0, 180.0));
                float2 uv = (artPx + 0.5) / canvasSize;
                float bayer = Bayer4x4(artPx);

                // Cylindrical sky-dome direction so 360-degree camera orbit seamlessly rotates sky
                float yawTurn = _AuroraYawOffset;
                float az = (uv.x + yawTurn) * 6.2831853 * 0.55;
                float2 skyDir = float2(cos(az), sin(az));
                float t = _Time.y * _FlowSpeed;

                // 1. Dithered stepped polar sky: darkest abyss below, subtle atmospheric glow at horizon band (0.36), deep zenith above
                float skyBandGlow = exp(-pow((uv.y - 0.38) / 0.26, 2.0));
                float qGlow = floor(saturate(skyBandGlow + (bayer - 0.5) * 0.14) * 5.0) / 5.0;
                half3 skyCol = lerp(_HorizonColor.rgb, _ZenithColor.rgb, smoothstep(0.15, 0.85, uv.y));
                skyCol = lerp(skyCol, _MidSkyColor.rgb, qGlow * 0.88);

                // The nebula starts at y=.24. Both the stars and the curtains fade from .18.
                UNITY_BRANCH
                if (uv.y <= 0.18) return half4(saturate(skyCol), 1.0);

                // Faint diagonal Milky Way cosmic haze band (dithered cleanly at art-pixel scale)
                float mwNoise = AuroraFbm(float3(skyDir * 2.2, uv.y * 2.8 + 1.5));
                float mwBand = saturate(1.0 - abs(uv.y - (0.62 + 0.16 * skyDir.x)) / 0.28);
                float mwDust = step(0.56, mwBand * mwNoise + (bayer - 0.5) * 0.22);
                skyCol += half3(0.014, 0.030, 0.056) * mwDust * smoothstep(0.24, 0.55, uv.y);

                // 2. Raymarched multi-slice physical Aurora Borealis curtains (28 dithered slices -> zero banding lines)
                half3 auroraGreen = half3(0.0, 0.0, 0.0);
                half3 auroraViolet = half3(0.0, 0.0, 0.0);

                const int SLICES = 28;
                for (int i = 0; i < SLICES; i++)
                {
                    float h = (float(i) + 0.15 + bayer * 0.70) / float(SLICES);

                    // Noise is in [0,1]; the three fBm weights sum to .875.
                    // With the original curl and widths, A can contribute only on
                    // [.202,.683], B on [.418,.792]. Use wider bounds for precision.
                    // Keep these conservative if the arc profiles below change.
                    float ySampleA = uv.y - h * 0.38;
                    float ySampleB = uv.y - h * 0.34;
                    bool nearA = ySampleA > 0.19 && ySampleA < 0.70;
                    bool nearB = ySampleB > 0.40 && ySampleB < 0.81;
                    UNITY_BRANCH
                    if (!nearA && !nearB) continue;

                    // Field-line perspective rays converge slightly upward toward magnetic zenith
                    float fanScale = 1.0 - h * 0.09;
                    float fanAz = (uv.x * fanScale + 0.5 * (1.0 - fanScale) + yawTurn) * 6.2831853 * 0.55;
                    float2 rayDir = float2(cos(fanAz), sin(fanAz));

                    float ribbonA = 0.0, raysA = 0.0;
                    UNITY_BRANCH
                    if (nearA)
                    {
                        // Primary sweeping curtain arc
                        float curlA = ValueNoise3(float3(rayDir * 1.65 + t * 0.05, 1.2)) - 0.5;
                        float arcA = 0.46
                                   + 0.14 * (AuroraFbm(float3(rayDir * 1.35, t * 0.07)) - 0.5) * 2.0
                                   + 0.058 * sin(az * 2.0 + curlA * 5.2 + t * 0.32);

                        float distA = abs(ySampleA - arcA);
                        float foldWidthA = 0.032 + 0.028 * saturate(abs(curlA) * 2.2);
                        ribbonA = saturate(1.0 - distA / foldWidthA);
                        ribbonA = ribbonA * ribbonA;
                        UNITY_BRANCH
                        if (ribbonA > 0.0)
                        {
                            // Dense vertical shimmering ray-bundle pillars along the magnetic arc
                            float rayFreqA = AuroraFbm(float3(rayDir * 8.5 + t * 0.09, h * 0.16 + 2.1));
                            float rayFineA = ValueNoise3(float3(rayDir * 24.0 - t * 0.16, h * 0.12 + 5.7));
                            raysA = smoothstep(0.24, 0.80, rayFreqA * 0.72 + rayFineA * 0.34);
                        }
                    }

                    float ribbonB = 0.0, raysB = 0.0;
                    UNITY_BRANCH
                    if (nearB)
                    {
                        // Secondary slightly higher undulating companion curtain
                        float curlB = ValueNoise3(float3(rayDir * 2.05 - t * 0.04, 6.8)) - 0.5;
                        float arcB = 0.62
                                   + 0.12 * (AuroraFbm(float3(rayDir * 1.75 + 2.3, t * 0.06 + 4.0)) - 0.5) * 2.0
                                   + 0.048 * cos(az * 3.0 - curlB * 4.4 - t * 0.26);

                        float distB = abs(ySampleB - arcB);
                        ribbonB = saturate(1.0 - distB / 0.034);
                        ribbonB = ribbonB * ribbonB;
                        UNITY_BRANCH
                        if (ribbonB > 0.0)
                        {
                            raysB = smoothstep(0.28, 0.84, AuroraFbm(float3(rayDir * 11.0 - t * 0.08, h * 0.15 + 8.3)));
                        }
                    }

                    float dens = ribbonA * raysA * 1.25 + ribbonB * raysB * 0.85;

                    // Real aurora vertical emission profile: luminous sharp emerald bottom rim rising into distinct violet-magenta crown
                    float lowerPeak = smoothstep(0.0, 0.08, h) * exp(-h * 3.2);
                    float midCyan   = smoothstep(0.12, 0.34, h) * exp(-max(0.0, h - 0.22) * 4.2);
                    float upperPurp = smoothstep(0.38, 0.76, h) * saturate(1.12 - h);

                    auroraGreen  += (_AuroraCore.rgb * lowerPeak * 1.15 + _AuroraMid.rgb * midCyan * 0.58) * dens;
                    auroraViolet += _AuroraHigh.rgb * (upperPurp * dens * 1.18);
                }

                float norm = (1.0 / float(SLICES)) * 4.2 * _Intensity;
                half3 rawAurora = (auroraGreen + auroraViolet) * norm;

                // Quantize aurora into crisp pixel-art luminance bands via Bayer 4x4 dithering
                float lum = dot(rawAurora, float3(0.299, 0.587, 0.114));
                float qLum = floor(saturate(lum + (bayer - 0.5) * 0.09) * 10.0) / 10.0;
                float lumScale = lum > 1e-4 ? (qLum / lum) : 0.0;
                half3 crispAurora = rawAurora * lerp(1.0, lumScale, 0.82);

                float auroraMask = saturate(qLum * 1.3);

                // 3. Poetic jittered multi-depth crisp pixel starfield (upper polar night sky only)
                float2 wrapPx = float2(floor(fmod(artPx.x + floor(yawTurn * 2093.0) + 20930.0, 2093.0)), artPx.y);
                half3 stars = half3(0.0, 0.0, 0.0);
                float horizonStarFade = smoothstep(0.18, 0.45, uv.y);
                stars += EvalStarLayer(wrapPx,  7.0, 0.955, 0.0, auroraMask, _Time.y) * 0.65;
                stars += EvalStarLayer(wrapPx, 13.0, 0.942, 0.0, auroraMask, _Time.y) * 0.92;
                stars += EvalStarLayer(wrapPx, 23.0, 0.925, 1.0, auroraMask, _Time.y) * 1.18;

                skyCol += stars * horizonStarFade;
                skyCol += crispAurora * smoothstep(0.18, 0.36, uv.y);

                return half4(saturate(skyCol), 1.0);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
