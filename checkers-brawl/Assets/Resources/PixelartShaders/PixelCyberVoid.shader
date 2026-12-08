Shader "CheckersBrawl/PixelCyberVoid"
{
    Properties
    {
        [Header(EXE Net Void)]
        _BaseColor ("Void Deep Color", Color) = (0.10, 0.05, 0.44, 1)
        _BandColor ("Void Band Color", Color) = (0.14, 0.08, 0.56, 1)
        _EmblemColor ("Net Emblem Color", Color) = (0.28, 0.16, 0.80, 1)
        _AccentColor ("Data Stream Color", Color) = (0.22, 0.65, 0.98, 1)
        _EmblemScale ("Emblem Grid Scale", Float) = 0.11
        _ScrollSpeed ("Scroll Speed", Float) = 0.55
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
            half4 _BandColor;
            half4 _EmblemColor;
            half4 _AccentColor;
            float _EmblemScale;
            float _ScrollSpeed;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "CyberVoidForward"
            Tags { "LightMode" = "UniversalForward" }

            Cull Back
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
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS  : TEXCOORD0;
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
                output.positionHCS = TransformWorldToHClip(output.positionWS);
                return output;
            }

            // Mega Man Battle Network Net emblem: outer ring + tri-sector Navi crest
            float NetEmblemMask(float2 cellUv, float spin)
            {
                float2 p = cellUv - 0.5;
                float r = length(p);
                float outerRing = step(0.32, r) * step(r, 0.40);
                float innerDisc = step(r, 0.25);

                float ang = atan2(p.y, p.x) + spin;
                float triWave = cos(ang * 3.0);
                float gapSpokes = step(0.45, triWave);
                float centerDot = step(r, 0.08);
                float ringMask = max(outerRing, innerDisc * (1.0 - gapSpokes * step(0.10, r)));
                return max(ringMask, centerDot * 0.6);
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float3 ws = CloudSeaArtPixelWorld(input.positionWS, input.positionHCS.xy);

                // Stepped horizontal cyber atmosphere bands
                float bandWave = sin(ws.z * 0.35 + ws.x * 0.20 - _Time.y * 0.6);
                half3 col = lerp(_BaseColor.rgb, _BandColor.rgb, step(0.15, bandWave));

                // Staggered scrolling circular Net emblems (iconic MMBN backdrop)
                float2 scroll = ws.xz * _EmblemScale + float2(_Time.y * _ScrollSpeed * 0.16, -_Time.y * _ScrollSpeed * 0.11);
                float row = floor(scroll.y);
                scroll.x += fmod(abs(row), 2.0) * 0.5;
                float2 cellUv = frac(scroll);
                float emblem = NetEmblemMask(cellUv, _Time.y * 0.35 + row * 0.7);
                col = lerp(col, _EmblemColor.rgb, emblem * 0.85);

                return half4(col, 1.0);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
