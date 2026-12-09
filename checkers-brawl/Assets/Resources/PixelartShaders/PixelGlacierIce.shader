Shader "CheckersBrawl/PixelGlacierIce"
{
    Properties
    {
        [Header(Glacier Ice And Frost)]
        _BaseColor ("Ice Top Color", Color) = (0.62, 0.92, 1.0, 1)
        _ShadeColor ("Deep Ice Shadow Color", Color) = (0.14, 0.38, 0.66, 1)
        _SnowColor ("Frost Cap Color", Color) = (0.90, 0.97, 1.0, 1)
        _CrackColor ("Internal Crack Color", Color) = (0.34, 0.72, 0.96, 1)
        _SparkColor ("Ice Specular Color", Color) = (1.0, 1.0, 1.0, 1)
        _SnowBlend ("Snow Top Blend (0=PureIce 1=Snowy)", Range(0.0, 1.0)) = 0.35

        [Header(Outline)]
        _RimLightColor ("Rim Light Color", Color) = (0.65, 0.96, 1.0, 0.75)
        _OutlinePriority ("Outline Priority", Range(0, 255)) = 128
        _CreaseMode ("Crease Mode", Range(0, 3)) = 2
        _NoOutline ("No Outline", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry"
        }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half4 _ShadeColor;
            half4 _SnowColor;
            half4 _CrackColor;
            half4 _SparkColor;
            float _SnowBlend;
            half4 _RimLightColor;
            float _OutlinePriority;
            float _CreaseMode;
            float _NoOutline;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "GlacierForward"
            Tags { "LightMode" = "UniversalForward" }

            Cull Back
            ZWrite On
            ZTest LEqual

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
                float3 normalOS   : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS  : TEXCOORD0;
                float3 normalWS    : TEXCOORD1;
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
                output.positionHCS = TransformWorldToHClip(output.positionWS);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float3 ws = CloudSeaArtPixelWorld(input.positionWS, input.positionHCS.xy);
                float3 n = normalize(input.normalWS);
                float3 lightDir = CloudSeaLightDir(normalize(float3(0.45, 0.85, -0.3)));
                float3 viewDir = normalize(GetWorldSpaceViewDir(ws));

                float4 shadowCoord = TransformWorldToShadowCoord(ws);
                Light mainLight = GetMainLight(shadowCoord);
                float shadow = mainLight.distanceAttenuation * mainLight.shadowAttenuation;
                float ndotl = dot(n, lightDir);

                half3 iceCol = _ShadeColor.rgb;
                if (ndotl > 0.05 && shadow > 0.5)
                    iceCol = lerp(_ShadeColor.rgb, _BaseColor.rgb, 0.55);
                if (ndotl > 0.45 && shadow > 0.5)
                    iceCol = _BaseColor.rgb;

                // Faceted crystalline Voronoi/fracture striations inside ice
                float c1 = abs(sin(ws.x * 2.1 + ws.z * 1.5 + ws.y * 1.8));
                float c2 = abs(cos(ws.x * 1.4 - ws.z * 2.3 + ws.y * 0.9));
                float crack = step(0.92, 1.0 - min(c1, c2));
                iceCol = lerp(iceCol, _CrackColor.rgb, crack * 0.65);

                // Snow crust cap on horizontal faces
                if (_SnowBlend > 0.05 && n.y > 0.72)
                {
                    float driftNoise = CloudSeaNoise(ws.xz * 0.7 + 2.1);
                    float snowMask = step(1.0 - _SnowBlend, driftNoise * 0.65 + 0.35);
                    half3 snowTint = shadow > 0.5 ? _SnowColor.rgb : lerp(_ShadeColor.rgb, _SnowColor.rgb, 0.45);
                    iceCol = lerp(iceCol, snowTint, snowMask);
                }

                // Crisp icy glint & Fresnel frost highlight
                float fresnel = 1.0 - saturate(dot(n, viewDir));
                float rimFrost = step(0.68, fresnel);
                float glint = step(0.96, CloudSeaNoise(ws.xz * 3.8 + float2(floor(_Time.y * 3.0) * 0.13, 0.0))) * step(0.3, ndotl);
                iceCol = lerp(iceCol, _SparkColor.rgb, max(rimFrost * 0.38, glint * 0.85));

                return half4(iceCol, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Back
            HLSLPROGRAM
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/CommonMaterial.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/ShadowCasterPass.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Back
            HLSLPROGRAM
            #pragma vertex DepthOnlyVertex
            #pragma fragment DepthOnlyFragment
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthOnlyPass.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            ZTest LEqual
            Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            float _OutlineId;
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionHCS : SV_POSITION; float3 normalWS : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID UNITY_VERTEX_OUTPUT_STEREO };
            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionHCS = TransformObjectToHClip(input.positionOS.xyz);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }
            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                return half4(normalize(input.normalWS), _OutlineId / 127.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
