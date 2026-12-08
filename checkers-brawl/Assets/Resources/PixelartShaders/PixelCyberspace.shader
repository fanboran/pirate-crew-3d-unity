Shader "CheckersBrawl/PixelCyberspace"
{
    Properties
    {
        [Header(Base)]
        _BaseColor ("Base Color", Color) = (0.12, 0.14, 0.30, 1)
        _ShadeColor ("Shade Color", Color) = (0.05, 0.06, 0.16, 1)
        _GridColor ("Grid Color", Color) = (0.12, 0.92, 1.0, 1)
        _PulseColor ("Pulse Color", Color) = (1.0, 0.24, 0.65, 1)

        [Header(Grid And Pulse)]
        _GridScale ("Grid Cell Scale (1/m)", Float) = 1.0
        _LineWidth ("Grid Line Width (0..0.5)", Range(0.01, 0.35)) = 0.07
        _PulseSpeed ("Pulse Speed", Float) = 1.6
        _PulseFreq ("Pulse Freq", Float) = 0.22
        _Materialize ("Materialize (0=Wire 1=Solid)", Range(0.0, 1.0)) = 1.0
        _TopOnlyGrid ("Top Face Strong Grid (0/1)", Range(0.0, 1.0)) = 1.0

        [Header(Outline)]
        _RimLightColor ("Rim Light Color", Color) = (0.2, 0.95, 1.0, 0.65)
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
            half4 _GridColor;
            half4 _PulseColor;
            float _GridScale;
            float _LineWidth;
            float _PulseSpeed;
            float _PulseFreq;
            float _Materialize;
            float _TopOnlyGrid;
            half4 _RimLightColor;
            float _OutlinePriority;
            float _CreaseMode;
            float _NoOutline;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "CyberForward"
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

            float4 _PixelartLightColor;
            float4 _GlobalAmbientColor;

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

                // Stepped 3-band cyber shading
                float3 lightDir = CloudSeaLightDir(normalize(float3(0.4, 0.85, -0.3)));
                float4 shadowCoord = TransformWorldToShadowCoord(ws);
                Light mainLight = GetMainLight(shadowCoord);
                float shadow = mainLight.distanceAttenuation * mainLight.shadowAttenuation;
                float ndotl = saturate(dot(n, lightDir) * 0.5 + 0.5);
                float band = floor(ndotl * 2.99) / 2.0;
                band *= step(0.5, shadow);
                half3 bodyCol = lerp(_ShadeColor.rgb, _BaseColor.rgb, saturate(band + 0.2));

                // Triplanar art-pixel aligned grid
                float3 absN = abs(n);
                float2 gUV = absN.y > 0.6
                    ? ws.xz
                    : (absN.x > absN.z ? ws.zy : ws.xy);
                float2 cell = abs(frac(gUV * _GridScale) - 0.5);
                float majorEdge = step(0.5 - _LineWidth, max(cell.x, cell.y));
                float2 subCell = abs(frac(gUV * _GridScale * 2.0) - 0.5);
                float minorEdge = step(0.5 - _LineWidth * 0.65, max(subCell.x, subCell.y));
                float isTop = step(0.6, n.y);
                float showMinor = lerp(minorEdge * 0.35, minorEdge * 0.55, isTop * _TopOnlyGrid);

                // Traveling pulse wave across XZ + Y
                float wavePhase = (ws.x * 0.7 + ws.z * 0.7 + ws.y * 0.4) * _PulseFreq - _Time.y * _PulseSpeed;
                float waveBand = step(0.72, 0.5 + 0.5 * sin(wavePhase * 6.2831853));

                // Wire-to-solid materialization dissolve (crisp stepped threshold)
                float2 artPx = floor(input.positionHCS.xy / max(_PixelartSamplingScale, 1.0));
                float cellNoise = CloudSeaHash12(floor(ws.xz * 2.0) + floor(ws.y * 2.0) * 19.0);
                float pixelHatch = fmod(artPx.x + artPx.y, 2.0);
                float matMask = step(cellNoise * 0.85, _Materialize);
                float wireMask = max(majorEdge, showMinor);

                // When unmaterialized, darken body strongly and light up wireframe + magenta edge wave
                half3 wireColor = lerp(_GridColor.rgb, _PulseColor.rgb, waveBand * 0.75);
                half3 unmatCol = lerp(_ShadeColor.rgb * 0.45, wireColor, max(wireMask, pixelHatch * 0.12));
                half3 solidCol = lerp(bodyCol, wireColor, max(majorEdge * (0.65 + 0.35 * waveBand), showMinor * 0.45));

                // Scanline accent on vertical walls
                float scan = step(0.86, sin(ws.y * 8.0 - _Time.y * 4.5));
                solidCol = lerp(solidCol, _PulseColor.rgb, (1.0 - isTop) * scan * 0.65);

                half3 finalCol = lerp(unmatCol, solidCol, matMask);
                return half4(finalCol, 1.0);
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

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 normalWS    : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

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
