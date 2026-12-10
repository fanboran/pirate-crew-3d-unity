Shader "CheckersBrawl/PixelGlacierIce"
{
    Properties
    {
        [Header(Glacier Ice And Frost)]
        _BaseColor ("Ice Sunlit Color", Color) = (0.48, 0.85, 0.98, 1)
        _ShadeColor ("Deep Ice Shadow Color", Color) = (0.11, 0.30, 0.58, 1)
        _SubsurfaceColor ("Subsurface Glacial Glow", Color) = (0.20, 0.88, 0.86, 1)
        _SnowColor ("Frost Cap Color", Color) = (0.93, 0.98, 1.0, 1)
        _SnowShadowColor ("Snow Shadow Color", Color) = (0.44, 0.60, 0.84, 1)
        _CrackColor ("Internal Fracture Color", Color) = (0.76, 0.96, 1.0, 1)
        _SparkColor ("Ice Specular Color", Color) = (1.0, 1.0, 1.0, 1)
        _SnowBlend ("Snow Top Blend (0=DeepIce 1=SnowCrust)", Range(0.0, 1.0)) = 0.35

        [Header(Outline)]
        _RimLightColor ("Rim Light Color", Color) = (0.48, 0.96, 0.92, 0.72)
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
            half4 _SubsurfaceColor;
            half4 _SnowColor;
            half4 _SnowShadowColor;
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

            float GlacierBayer4(float2 artPx)
            {
                int2 idx = int2(fmod(abs(artPx), 4.0));
                int m[16] = {
                     0,  8,  2, 10,
                    12,  4, 14,  6,
                     3, 11,  1,  9,
                    15,  7, 13,  5
                };
                return (float(m[idx.y * 4 + idx.x]) + 0.5) / 16.0;
            }

            float GlacierFbm(float2 p)
            {
                float s = 0.0;
                float a = 0.5;
                for (int i = 0; i < 3; i++)
                {
                    s += a * CloudSeaNoise(p);
                    p = p * 2.03 + float2(7.3, 4.1);
                    a *= 0.5;
                }
                return s;
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float k = max(_PixelartSamplingScale, 1.0);
                float2 artPx = floor(input.positionHCS.xy / k);
                float bayer = GlacierBayer4(artPx);

                float3 ws = CloudSeaArtPixelWorld(input.positionWS, input.positionHCS.xy);
                float3 n = normalize(input.normalWS);
                float3 lightDir = CloudSeaLightDir(normalize(float3(0.45, 0.85, -0.3)));
                float3 viewDir = normalize(GetWorldSpaceViewDir(ws));

                float4 shadowCoord = TransformWorldToShadowCoord(ws);
                Light mainLight = GetMainLight(shadowCoord);
                float shadow = mainLight.distanceAttenuation * mainLight.shadowAttenuation;
                float ndotl = dot(n, lightDir);
                float lit = saturate(ndotl * 0.65 + 0.35) * lerp(0.32, 1.0, step(0.45, shadow));

                // Stratified glacial ice shading (clean faceted bands, crisp subtle dither only near transitions)
                float bandVal = saturate(lit + (bayer - 0.5) * 0.055);
                half3 iceCol = _ShadeColor.rgb;
                if (bandVal > 0.30)
                    iceCol = lerp(_ShadeColor.rgb, _BaseColor.rgb, 0.58);
                if (bandVal > 0.62)
                    iceCol = _BaseColor.rgb;

                // Clean subsurface cyan translucency strictly on thin backlit cliff edges & lower keels
                float fresnel = 1.0 - saturate(dot(n, viewDir));
                float backLight = pow(saturate(dot(-lightDir, viewDir) * 0.5 + 0.5), 2.0);
                float thinEdge = saturate(fresnel * 0.68 + backLight * 0.32) * saturate(1.1 - max(0.0, n.y) * 0.9);
                iceCol = lerp(iceCol, _SubsurfaceColor.rgb, smoothstep(0.58, 0.88, thinEdge) * (1.0 - _SnowBlend * 0.80) * 0.42);

                // Subtle internal glacial pressure strata (delicate sheen without busy zebra patches)
                float strata = CloudSeaNoise(float2(ws.x * 0.45 + ws.z * 0.35, ws.y * 2.2));
                float vein = smoothstep(0.68, 0.92, strata) * saturate(1.0 - abs(n.y));
                iceCol = lerp(iceCol, _CrackColor.rgb, vein * (1.0 - _SnowBlend * 0.70) * 0.16);

                // Snow cap & wind-packed snow crusts on top surfaces
                float snowFactor = saturate(_SnowBlend * smoothstep(0.45, 0.78, n.y + (CloudSeaNoise(ws.xz * 0.8) - 0.5) * 0.18));
                if (snowFactor > 0.05)
                {
                    float windRipples = (CloudSeaNoise(float2(ws.x * 0.95 + ws.z * 0.40, ws.z * 1.8)) - 0.5) * 0.12;
                    float snowBand = saturate(lit + windRipples + (bayer - 0.5) * 0.08);
                    half3 snowLit = snowBand > 0.56
                        ? _SnowColor.rgb
                        : (snowBand > 0.28 ? lerp(_SnowShadowColor.rgb, _SnowColor.rgb, 0.58) : _SnowShadowColor.rgb);
                    iceCol = lerp(iceCol, snowLit, step(0.45, snowFactor + (bayer - 0.5) * 0.12));
                }

                // Subtle polar aurora bounce light on top edges + crisp 1-artPx diamond glints
                float auroraSkyBounce = saturate(n.y * 0.6 + fresnel * 0.4) * step(0.62, fresnel);
                iceCol = lerp(iceCol, _RimLightColor.rgb, auroraSkyBounce * _RimLightColor.a * 0.28);

                float2 sparkGrid = floor(ws.xz * 4.5 + ws.y * 1.7);
                float sparkHash = frac(sin(dot(sparkGrid, float2(127.1, 311.7)) + floor(_Time.y * 2.2) * 19.3) * 43758.5453);
                float glint = step(0.986, sparkHash) * step(0.45, ndotl) * step(0.5, shadow);
                iceCol = lerp(iceCol, _SparkColor.rgb, glint * 0.85);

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
