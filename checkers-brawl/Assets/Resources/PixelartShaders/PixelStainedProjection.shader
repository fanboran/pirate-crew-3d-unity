Shader "CheckersBrawl/PixelStainedProjection"
{
    Properties
    {
        [Header(Stained Colors)]
        _ColorA ("Ruby Color", Color) = (0.94, 0.22, 0.28, 1)
        _ColorB ("Cobalt Color", Color) = (0.18, 0.56, 0.98, 1)
        _ColorC ("Amber Color", Color) = (1.0, 0.78, 0.18, 1)
        _ColorD ("Emerald Color", Color) = (0.18, 0.85, 0.62, 1)
        _Intensity ("Projection Strength", Range(0.0, 1.0)) = 0.78

        [Header(Panel 0)]
        _Panel0Center ("Panel 0 Center", Vector) = (0, 2, 0, 0)
        _Panel0Right ("Panel 0 Right", Vector) = (1, 0, 0, 0)
        _Panel0Up ("Panel 0 Up", Vector) = (0, 1, 0, 0)
        _Panel0Half ("Panel 0 HalfSize (XY)", Vector) = (1.1, 1.7, 0, 0)

        [Header(Panel 1)]
        _Panel1Center ("Panel 1 Center", Vector) = (0, -100, 0, 0)
        _Panel1Right ("Panel 1 Right", Vector) = (1, 0, 0, 0)
        _Panel1Up ("Panel 1 Up", Vector) = (0, 1, 0, 0)
        _Panel1Half ("Panel 1 HalfSize (XY)", Vector) = (1.1, 1.7, 0, 0)

        [Header(Panel 2)]
        _Panel2Center ("Panel 2 Center", Vector) = (0, -100, 0, 0)
        _Panel2Right ("Panel 2 Right", Vector) = (1, 0, 0, 0)
        _Panel2Up ("Panel 2 Up", Vector) = (0, 1, 0, 0)
        _Panel2Half ("Panel 2 HalfSize (XY)", Vector) = (1.1, 1.7, 0, 0)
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
            float _Intensity;
            float4 _Panel0Center;
            float4 _Panel0Right;
            float4 _Panel0Up;
            float4 _Panel0Half;
            float4 _Panel1Center;
            float4 _Panel1Right;
            float4 _Panel1Up;
            float4 _Panel1Half;
            float4 _Panel2Center;
            float4 _Panel2Right;
            float4 _Panel2Up;
            float4 _Panel2Half;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "StainedProjectionForward"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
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

            bool SamplePanelCast(float3 ws, float3 lightDir, float3 center, float3 rightAxis, float3 upAxis, float2 halfSize, float phase, out half3 outCol)
            {
                outCol = half3(0, 0, 0);
                if (halfSize.x <= 0.01 || halfSize.y <= 0.01)
                    return false;

                float3 planeN = normalize(cross(rightAxis, upAxis));
                float denom = dot(lightDir, planeN);
                if (abs(denom) < 0.02)
                    return false;

                float t = dot(center - ws, planeN) / denom;
                if (t <= 0.02)
                    return false;

                float3 hit = ws + lightDir * t;
                float3 rel = hit - center;
                float u = dot(rel, rightAxis) / halfSize.x;
                float v = dot(rel, upAxis) / halfSize.y;
                if (abs(u) > 1.0 || abs(v) > 1.0)
                    return false;

                float2 uv = float2(u * 0.5 + 0.5, v * 0.5 + 0.5);
                float2 grid = uv * float2(3.0, 5.0);
                float2 cellId = floor(grid);
                float2 cellUv = abs(frac(grid) - 0.5);
                float border = step(0.45, max(cellUv.x, cellUv.y));

                float diamond = abs(uv.x - 0.5) * 1.4 + abs(uv.y - 0.5);
                float isDiamond = step(diamond, 0.34);
                float diamondEdge = step(0.30, diamond) * isDiamond;
                if (max(border, diamondEdge) > 0.5)
                    return false;

                float idx = fmod(cellId.x + cellId.y * 2.0 + floor(phase), 4.0);
                outCol = _ColorA.rgb;
                if (idx > 0.5 && idx < 1.5) outCol = _ColorB.rgb;
                else if (idx >= 1.5 && idx < 2.5) outCol = _ColorC.rgb;
                else if (idx >= 2.5) outCol = _ColorD.rgb;

                if (isDiamond > 0.5)
                    outCol = lerp(_ColorC.rgb, _ColorA.rgb, step(diamond, 0.16));

                return true;
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float3 ws = CloudSeaArtPixelWorld(input.positionWS, input.positionCS.xy);
                float3 lightDir = CloudSeaLightDir(normalize(float3(0.45, 0.85, -0.3)));

                // Only project onto sunlit surfaces (respect real shadow casters like pillars & frames)
                float4 shadowCoord = TransformWorldToShadowCoord(ws);
                Light mainLight = GetMainLight(shadowCoord);
                if (mainLight.distanceAttenuation * mainLight.shadowAttenuation < 0.5)
                    return half4(0, 0, 0, 0);

                half3 castCol;
                if (SamplePanelCast(ws, lightDir, _Panel0Center.xyz, _Panel0Right.xyz, _Panel0Up.xyz, _Panel0Half.xy, 0.0, castCol))
                    return half4(castCol, _Intensity);
                if (SamplePanelCast(ws, lightDir, _Panel1Center.xyz, _Panel1Right.xyz, _Panel1Up.xyz, _Panel1Half.xy, 1.0, castCol))
                    return half4(castCol, _Intensity);
                if (SamplePanelCast(ws, lightDir, _Panel2Center.xyz, _Panel2Right.xyz, _Panel2Up.xyz, _Panel2Half.xy, 2.0, castCol))
                    return half4(castCol, _Intensity);

                return half4(0, 0, 0, 0);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
