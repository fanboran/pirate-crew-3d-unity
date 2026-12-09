Shader "CheckersBrawl/PixelCyberspace"
{
    Properties
    {
        [Header(Surface Mode)]
        _SurfaceMode ("Mode (0=PCBMap 1=ConduitPulse 2=HardwareChassis)", Float) = 0.0
        _PcbTex ("Procedural PCB Routing Map", 2D) = "black" {}
        _BoardSize ("Board World Size (XZ)", Vector) = (16.0, 13.0, 0, 0)

        [Header(Colors)]
        _BaseColor ("Lit Color", Color) = (0.06, 0.14, 0.10, 1)
        _ShadeColor ("Shadow Color", Color) = (0.03, 0.07, 0.05, 1)
        _FrameColor ("Armor Bevel / Trim Color", Color) = (0.14, 0.25, 0.20, 1)
        _FrameShadowColor ("Groove Shadow Color", Color) = (0.02, 0.05, 0.03, 1)
        _HighlightColor ("Circuit Neon Green Color", Color) = (0.18, 0.96, 0.46, 1)
        _PadColor ("Via / Pulse Peak Color", Color) = (0.72, 1.0, 0.84, 1)
        _PulseSpeed ("Data Pulse Speed", Float) = 2.0

        [Header(Outline)]
        _RimLightColor ("Rim Light Color", Color) = (0.28, 0.96, 0.56, 0.65)
        _OutlinePriority ("Outline Priority", Range(0, 255)) = 128
        _CreaseMode ("Crease Mode", Range(0, 3)) = 1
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
            float _SurfaceMode;
            float4 _PcbTex_TexelSize;
            float4 _BoardSize;
            half4 _BaseColor;
            half4 _ShadeColor;
            half4 _FrameColor;
            half4 _FrameShadowColor;
            half4 _HighlightColor;
            half4 _PadColor;
            float _PulseSpeed;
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

            TEXTURE2D(_PcbTex);
            SAMPLER(sampler_PcbTex);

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

            half3 ShadePcbMap(float3 ws, float3 n, float shadow)
            {
                float3 lightDir = CloudSeaLightDir(normalize(float3(0.45, 0.85, -0.3)));
                float ndotl = dot(n, lightDir);

                half3 baseCol = _ShadeColor.rgb;
                if (ndotl > 0.05 && shadow > 0.5)
                    baseCol = _BaseColor.rgb;
                if (ndotl > 0.55 && shadow > 0.5)
                    baseCol = _FrameColor.rgb;

                // Side bevels and vertical walls: clean cooling ribs + edge solder trim
                if (n.y < 0.65)
                {
                    float rib = step(0.68, frac(ws.y * 3.0));
                    baseCol = lerp(baseCol, _FrameShadowColor.rgb, rib * 0.68);
                    return baseCol;
                }

                float2 pcbUv = float2(ws.x / max(_BoardSize.x, 1.0) + 0.5, ws.z / max(_BoardSize.y, 1.0) + 0.5);
                if (pcbUv.x < 0.0 || pcbUv.x > 1.0 || pcbUv.y < 0.0 || pcbUv.y > 1.0)
                    return baseCol;

                half4 pcb = SAMPLE_TEXTURE2D(_PcbTex, sampler_PcbTex, pcbUv);
                float cls = pcb.r;
                float flow = pcb.g;
                float via = pcb.b;

                // Isolated sector groove seams
                if (cls > 0.12 && cls < 0.40)
                    return _FrameShadowColor.rgb;

                // Traces, branch buses, trunk lanes & via pads all share ONE coherent topology flow
                if (cls >= 0.40)
                {
                    float wave = frac(flow * 2.0 - _Time.y * _PulseSpeed * 0.22);
                    float pulse = step(0.72, wave);
                    float peak = step(0.89, wave);

                    float isTrunk = step(0.88, cls);
                    float isBranch = step(0.68, cls);

                    half3 dimTrace = lerp(_HighlightColor.rgb * 0.34, _HighlightColor.rgb * 0.60, isBranch);
                    dimTrace = lerp(dimTrace, _HighlightColor.rgb * 0.85, isTrunk);

                    half3 activeTrace = lerp(dimTrace, _HighlightColor.rgb * 1.15, pulse);
                    activeTrace = lerp(activeTrace, _PadColor.rgb, peak * max(isBranch, via));

                    if (via > 0.70)
                        activeTrace = lerp(_HighlightColor.rgb * 0.85, _PadColor.rgb, max(pulse, isTrunk * 0.45));

                    return (shadow < 0.5) ? activeTrace * 0.72 : activeTrace;
                }

                return baseCol;
            }

            half3 ShadeConduitPulse(float3 ws, float3 n, float shadow)
            {
                float3 lightDir = CloudSeaLightDir(normalize(float3(0.45, 0.85, -0.3)));
                float ndotl = dot(n, lightDir);
                half3 shell = (ndotl > 0.1 && shadow > 0.5) ? _BaseColor.rgb : _ShadeColor.rgb;

                float radial = length(ws.xz) * 0.45 + ws.y * 0.35;
                float band = frac(radial - _Time.y * _PulseSpeed * 0.45);
                float seg = step(0.58, band);
                float hot = step(0.86, band);

                half3 glow = lerp(_HighlightColor.rgb * 0.75, _PadColor.rgb, hot);
                return lerp(shell, glow, max(0.32, seg));
            }

            half3 ShadeHardwareChassis(float3 ws, float3 n, float shadow)
            {
                float3 lightDir = CloudSeaLightDir(normalize(float3(0.45, 0.85, -0.3)));
                float ndotl = dot(n, lightDir);

                half3 col = _ShadeColor.rgb;
                if (ndotl > 0.08 && shadow > 0.5)
                    col = _BaseColor.rgb;
                if (ndotl > 0.55 && shadow > 0.5)
                    col = _FrameColor.rgb;

                // Crisp panel groove lines on hardware casings (aligned cleanly without clutter)
                float panelEdge = step(0.47, max(abs(frac(ws.x * 0.5) - 0.5), abs(frac(ws.z * 0.5) - 0.5)));
                col = lerp(col, _FrameShadowColor.rgb, panelEdge * (n.y > 0.7 ? 0.55 : 0.25));
                return col;
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float3 ws = CloudSeaArtPixelWorld(input.positionWS, input.positionHCS.xy);
                float3 n = normalize(input.normalWS);

                float4 shadowCoord = TransformWorldToShadowCoord(ws);
                Light mainLight = GetMainLight(shadowCoord);
                float shadow = mainLight.distanceAttenuation * mainLight.shadowAttenuation;

                half3 finalCol;
                if (_SurfaceMode < 0.5)
                    finalCol = ShadePcbMap(ws, n, shadow);
                else if (_SurfaceMode < 1.5)
                    finalCol = ShadeConduitPulse(ws, n, shadow);
                else
                    finalCol = ShadeHardwareChassis(ws, n, shadow);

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
