Shader "CheckersBrawl/PixelInkMist"
{
    Properties
    {
        [Header(Drifting Mountain Mist)]
        _MistColor ("Mist Base Color", Color) = (0.94, 0.91, 0.85, 1)
        _EdgeInkColor ("Mist Ink Edge Color", Color) = (0.72, 0.72, 0.70, 1)
        _ScrollSpeed ("Drift Speed", Float) = 0.55
        _Opacity ("Opacity", Range(0.0, 1.0)) = 0.78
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
            half4 _MistColor;
            half4 _EdgeInkColor;
            float _ScrollSpeed;
            float _Opacity;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "InkMistForward"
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

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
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
                output.positionCS = TransformWorldToHClip(output.positionWS);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float3 ws = CloudSeaArtPixelWorld(input.positionWS, input.positionCS.xy);
                float t = _Time.y * _ScrollSpeed;
                float2 p = ws.xz * 0.22 + float2(t, -t * 0.35);

                float n1 = CloudSeaNoise(p);
                float n2 = CloudSeaNoise(p * 2.1 - float2(t * 0.6, 3.2));
                float body = n1 * 0.65 + n2 * 0.35;

                // Softly feathered radial bounds so mist vanishes without hard box edges
                float distEdge = saturate(1.0 - length(ws.xz) / 24.0);
                float val = body * distEdge;
                if (val < 0.28)
                    return half4(0, 0, 0, 0);

                float rim = step(val, 0.36);
                half3 col = lerp(_MistColor.rgb, _EdgeInkColor.rgb, rim * 0.5);
                half alpha = saturate((val > 0.48 ? 0.85 : 0.45) * _Opacity);
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
