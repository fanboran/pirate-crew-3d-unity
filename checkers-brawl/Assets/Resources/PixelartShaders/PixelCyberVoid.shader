Shader "CheckersBrawl/PixelCyberVoid"
{
    Properties
    {
        [Header(Green 01 Digital Void)]
        _BaseColor ("Void Deep Color", Color) = (0.012, 0.055, 0.028, 1)
        _GridColor ("Subtle Matrix Grid Color", Color) = (0.03, 0.16, 0.08, 1)
        _EmblemColor ("Trail Green Color", Color) = (0.08, 0.72, 0.30, 1)
        _AccentColor ("Bright Stream Head Color", Color) = (0.68, 1.0, 0.80, 1)
        _CellSize ("Glyph Cell Art Pixels", Float) = 10.0
        _ScrollSpeed ("Stream Speed", Float) = 1.35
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
            half4 _BaseColor;
            half4 _GridColor;
            half4 _EmblemColor;
            half4 _AccentColor;
            float _CellSize;
            float _ScrollSpeed;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "CyberVoidForward"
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

                // Camera-facing fullscreen clip-space quad locked near far plane.
                // Works seamlessly at any 360-degree camera orbit yaw.
                float2 clipXY = input.uv * 2.0 - 1.0;
                #if UNITY_REVERSED_Z
                    float clipZ = 0.0005;
                #else
                    float clipZ = 0.9995;
                #endif
                output.positionHCS = float4(clipXY, clipZ, 1.0);
                return output;
            }

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            // Crisp 5x7 bitmap glyph evaluator in integer cell pixels (x: 0..4, y: 0..6, y=0 top).
            float SampleBinaryDigit(int x, int y, int isOne)
            {
                if (x < 0 || x > 4 || y < 0 || y > 6)
                    return 0.0;

                if (isOne == 1)
                {
                    if (y == 0) return (x == 2) ? 1.0 : 0.0;
                    if (y == 1) return (x == 1 || x == 2) ? 1.0 : 0.0;
                    if (y == 6) return (x >= 1 && x <= 3) ? 1.0 : 0.0;
                    return (x == 2) ? 1.0 : 0.0;
                }

                // '0': clean rounded pixel oval with crisp diagonal slash pixel
                if (y == 0 || y == 6)
                    return (x >= 1 && x <= 3) ? 1.0 : 0.0;
                if (x == 0 || x == 4)
                    return 1.0;
                if (y == 3 && x == 2)
                    return 0.85;
                return 0.0;
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float k = max(_PixelartSamplingScale, 1.0);
                float2 artPx = floor(input.positionHCS.xy / k);

                // Subtle static camera-facing digital matrix grid lines
                float gridX = step(fmod(artPx.x, 40.0), 0.5);
                float gridY = step(fmod(artPx.y, 40.0), 0.5);
                float gridMask = max(gridX, gridY);
                half3 col = lerp(_BaseColor.rgb, _GridColor.rgb, gridMask * 0.45);

                // Bitmap cell grid (each cell = cellSize x (cellSize * 1.2) art pixels)
                float cellW = max(_CellSize, 7.0);
                float cellH = floor(cellW * 1.25);
                float2 cellId = floor(artPx / float2(cellW, cellH));
                float2 localPx = artPx - cellId * float2(cellW, cellH);

                // Center 5x7 glyph inside cell
                int gx = (int)floor(localPx.x - floor((cellW - 5.0) * 0.5));
                int gy = (int)floor(localPx.y - floor((cellH - 7.0) * 0.5));

                // Deterministic falling column speed, wrap length & bit flicker
                float colRand = Hash21(float2(cellId.x, 17.3));
                float colSpeed = (6.0 + colRand * 10.0) * _ScrollSpeed;
                float trailLen = 7.0 + floor(Hash21(float2(cellId.x, 53.1)) * 9.0);
                float loopLen = 28.0 + floor(Hash21(float2(cellId.x, 91.7)) * 18.0);
                float headRow = fmod(floor(_Time.y * colSpeed + colRand * 40.0), loopLen);

                float rowWrapped = fmod(cellId.y, loopLen);
                if (rowWrapped < 0.0) rowWrapped += loopLen;
                float distBehind = fmod(headRow - rowWrapped + loopLen, loopLen);

                float streamFade = 0.0;
                float isHead = 0.0;
                if (distBehind < 1.0)
                {
                    streamFade = 1.0;
                    isHead = 1.0;
                }
                else if (distBehind < trailLen)
                {
                    // Stepped 3-band pixel trail intensity
                    float normTrail = 1.0 - (distBehind / trailLen);
                    streamFade = floor(normTrail * 3.0 + 0.5) / 3.0;
                    streamFade = max(streamFade, 0.22);
                }

                // Ambient sparse dim static background digits so void never feels empty between streams
                float staticSpark = step(0.84, Hash21(cellId + 3.1)) * 0.16;
                float cellBrightness = max(streamFade, staticSpark);

                if (cellBrightness > 0.05)
                {
                    float bitFlipTick = floor(_Time.y * (1.8 + colRand * 2.5));
                    int isOne = Hash21(cellId + float2(0.0, bitFlipTick * 0.13)) > 0.48 ? 1 : 0;
                    float glyph = SampleBinaryDigit(gx, gy, isOne);
                    if (glyph > 0.1)
                    {
                        half3 digitCol = lerp(_GridColor.rgb * 1.4, _EmblemColor.rgb, cellBrightness);
                        digitCol = lerp(digitCol, _AccentColor.rgb, isHead);
                        col = lerp(col, digitCol, glyph * saturate(cellBrightness * 1.15));
                    }
                }

                return half4(col, 1.0);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
