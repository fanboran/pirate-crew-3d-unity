Shader "CheckersBrawl/PixelAuroraBackdrop"
{
    Properties
    {
        [Header(Polar Aurora Void)]
        _ZenithColor ("Polar Zenith Color", Color) = (0.03, 0.07, 0.16, 1)
        _HorizonColor ("Polar Horizon Color", Color) = (0.06, 0.16, 0.28, 1)
        _AuroraA ("Aurora Emerald Color", Color) = (0.14, 0.96, 0.58, 1)
        _AuroraB ("Aurora Violet Color", Color) = (0.58, 0.26, 0.92, 1)
        _StarColor ("Star Tint", Color) = (0.85, 0.96, 1.0, 1)
        _FlowSpeed ("Aurora Wave Speed", Float) = 0.75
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
            half4 _HorizonColor;
            half4 _AuroraA;
            half4 _AuroraB;
            half4 _StarColor;
            float _FlowSpeed;
        CBUFFER_END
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

            float StarHash(float2 p)
            {
                p = frac(p * float2(234.34, 435.345));
                p += dot(p, p + 34.23);
                return frac(p.x * p.y);
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float k = max(_PixelartSamplingScale, 1.0);
                float2 artPx = floor(input.positionHCS.xy / k);
                float2 canvasSize = max(_ScreenSize.xy / k, float2(320.0, 180.0));
                float2 uv = artPx / canvasSize;

                // Stepped polar sky gradient (bottom darker ocean sky, upper horizon-band glow)
                float grad = floor(saturate(1.0 - uv.y) * 5.0) / 5.0;
                half3 skyCol = lerp(_HorizonColor.rgb, _ZenithColor.rgb, grad);

                // Crisp pixel stars on a sparse 12x12 art-pixel cell grid
                float2 starCell = floor(artPx / 12.0);
                float2 starLocal = artPx - starCell * 12.0;
                float rnd = StarHash(starCell);
                if (rnd > 0.87 && abs(starLocal.x - 5.0) < 0.6 && abs(starLocal.y - 5.0) < 0.6)
                {
                    float twinkle = step(0.35, sin(_Time.y * (1.5 + rnd * 2.5) + rnd * 19.0));
                    skyCol = lerp(skyCol, _StarColor.rgb, 0.45 + twinkle * 0.45);
                }

                // Dual undulating Aurora Borealis curtains with multi-octave shimmer (organic ribbons, no picket stripes)
                float t = _Time.y * _FlowSpeed;
                float wave1 = 0.66 + sin(uv.x * 5.2 + t) * 0.08 + cos(uv.x * 11.5 - t * 0.65) * 0.03;
                float wave2 = 0.77 + cos(uv.x * 4.1 - t * 0.85) * 0.07 + sin(uv.x * 8.7 + t * 0.5) * 0.025;

                float shimmer1 = CloudSeaNoise(float2(uv.x * 14.0 + t * 0.55, uv.y * 3.0 - t * 0.25));
                float band1 = saturate(1.0 - abs(uv.y - wave1) / 0.19);
                band1 *= step(wave1 - 0.06, uv.y);
                float stepBand1 = floor(band1 * (0.55 + shimmer1 * 0.45) * 3.0) / 3.0;

                float shimmer2 = CloudSeaNoise(float2(uv.x * 10.5 - t * 0.45, uv.y * 2.5 + 7.3));
                float band2 = saturate(1.0 - abs(uv.y - wave2) / 0.16);
                band2 *= step(wave2 - 0.05, uv.y);
                float stepBand2 = floor(band2 * (0.55 + shimmer2 * 0.45) * 3.0) / 3.0;

                skyCol = lerp(skyCol, _AuroraA.rgb, stepBand1 * 0.75);
                skyCol = lerp(skyCol, _AuroraB.rgb, stepBand2 * 0.55);

                return half4(skyCol, 1.0);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
