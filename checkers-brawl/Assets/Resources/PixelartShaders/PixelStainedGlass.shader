Shader "CheckersBrawl/PixelStainedGlass"
{
    Properties
    {
        [Header(Stained Glass)]
        _ColorA ("Ruby Color", Color) = (0.94, 0.22, 0.28, 1)
        _ColorB ("Cobalt Color", Color) = (0.18, 0.56, 0.98, 1)
        _ColorC ("Amber Color", Color) = (1.0, 0.78, 0.18, 1)
        _ColorD ("Emerald Color", Color) = (0.18, 0.85, 0.62, 1)
        _LeadColor ("Lead Mullion Color", Color) = (0.14, 0.13, 0.16, 1)
        _Opacity ("Glass Opacity", Range(0.2, 0.95)) = 0.58
        _RefractPixels ("Glass Refraction (Art Pixels)", Range(0.0, 3.0)) = 1.2
        _PatternPhase ("Pattern Phase", Float) = 0.0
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
            half4 _ColorA;
            half4 _ColorB;
            half4 _ColorC;
            half4 _ColorD;
            half4 _LeadColor;
            float _Opacity;
            float _RefractPixels;
            float _PatternPhase;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "StainedGlassForward"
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
                float3 normalOS   : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS   : TEXCOORD2;
                float  eyeDepth   : TEXCOORD3;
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

                // Snap UV to art-pixel step so lead mullions and glass tiles stay razor sharp
                float2 dpx = artCenter - input.positionCS.xy;
                float2 uv = input.uv + ddx(input.uv) * dpx.x + ddy(input.uv) * dpx.y;

                // Geometric stained glass mosaic (3x5 grid + diamond center medallion)
                float2 grid = uv * float2(3.0, 5.0);
                float2 cellId = floor(grid);
                float2 cellUv = abs(frac(grid) - 0.5);
                float border = step(0.45, max(cellUv.x, cellUv.y));

                float2 centerDist = abs(uv - 0.5);
                float diamond = abs(uv.x - 0.5) * 1.4 + abs(uv.y - 0.5);
                float isDiamond = step(diamond, 0.34);
                float diamondEdge = step(0.30, diamond) * isDiamond;

                float idx = fmod(cellId.x + cellId.y * 2.0 + floor(_PatternPhase), 4.0);
                half3 paneCol = _ColorA.rgb;
                if (idx > 0.5 && idx < 1.5) paneCol = _ColorB.rgb;
                else if (idx >= 1.5 && idx < 2.5) paneCol = _ColorC.rgb;
                else if (idx >= 2.5) paneCol = _ColorD.rgb;

                if (isDiamond > 0.5)
                    paneCol = lerp(_ColorC.rgb, _ColorA.rgb, step(diamond, 0.16));

                // Diagonal specular streak
                float glint = step(0.86, sin((uv.x * 2.0 + uv.y * 1.3 + _Time.y * 0.4) * 3.14159));
                paneCol = lerp(paneCol, half3(1.0, 1.0, 1.0), glint * 0.42);

                float lead = max(border, diamondEdge);
                float3 normalVS = TransformWorldToViewDir(normalize(input.normalWS), true);
                float2 refrUV = screenUV + round(normalVS.xy * _RefractPixels) * k * _ScreenSize.zw;
                float sceneEye = CloudSeaEyeDepth(SampleSceneDepth(refrUV));
                float2 sampleUV = sceneEye < input.eyeDepth - 0.05 ? screenUV : refrUV;
                half3 bg = SampleSceneColor(sampleUV).rgb;

                half3 glassCol = lerp(bg * lerp(half3(1,1,1), paneCol, 0.55), paneCol, _Opacity);
                half3 finalCol = lerp(glassCol, _LeadColor.rgb, lead);

                return half4(finalCol, 1.0);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
