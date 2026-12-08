Shader "CheckersBrawl/PixelCyberspace"
{
    Properties
    {
        [Header(Surface Mode)]
        _SurfaceMode ("Mode (0=PCBFloor 1=CircuitConduit 2=ArmorHeatsink)", Float) = 0.0
        _BaseColor ("Lit Color", Color) = (0.08, 0.16, 0.12, 1)
        _ShadeColor ("Shadow Color", Color) = (0.04, 0.08, 0.06, 1)
        _FrameColor ("Armor Bevel / Trim Color", Color) = (0.18, 0.30, 0.24, 1)
        _FrameShadowColor ("Groove Shadow Color", Color) = (0.03, 0.06, 0.04, 1)
        _HighlightColor ("Circuit Neon Green Color", Color) = (0.18, 0.96, 0.46, 1)
        _PadColor ("Via / Contact Gold-Mint Color", Color) = (0.58, 1.0, 0.72, 1)

        [Header(Circuit Pattern)]
        _TileScale ("PCB Tile Scale (1/m)", Float) = 1.0
        _PulseSpeed ("Data Pulse Speed", Float) = 2.4

        [Header(Outline)]
        _RimLightColor ("Rim Light Color", Color) = (0.28, 0.96, 0.56, 0.55)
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
            half4 _BaseColor;
            half4 _ShadeColor;
            half4 _FrameColor;
            half4 _FrameShadowColor;
            half4 _HighlightColor;
            half4 _PadColor;
            float _TileScale;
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

            float CellHash(float2 p)
            {
                p = frac(p * float2(127.1, 311.7));
                p += dot(p, p + 34.23);
                return frac(p.x * p.y);
            }

            half3 ShadePcbFloor(float3 ws, float3 n, float shadow)
            {
                float3 lightDir = CloudSeaLightDir(normalize(float3(0.45, 0.85, -0.3)));
                float ndotl = dot(n, lightDir);

                half3 baseCol = _ShadeColor.rgb;
                if (ndotl > 0.05 && shadow > 0.5)
                    baseCol = _BaseColor.rgb;
                if (ndotl > 0.55 && shadow > 0.5)
                    baseCol = _FrameColor.rgb;

                // Side chassis walls: crisp cooling slats & glowing status trim
                if (n.y < 0.65)
                {
                    float slat = step(0.65, frac(ws.y * 3.2));
                    float ledStrip = step(0.86, sin(ws.y * 12.0)) * step(0.15, abs(frac(ws.x + ws.z) - 0.5));
                    baseCol = lerp(baseCol, _FrameShadowColor.rgb, slat * 0.65);
                    baseCol = lerp(baseCol, _HighlightColor.rgb * 0.72, ledStrip * 0.55);
                    return baseCol;
                }

                // World-space stepped PCB circuit board cells
                float2 uv = ws.xz * _TileScale;
                float2 cell = floor(uv);
                float2 f = frac(uv);
                float rnd = CellHash(cell);

                // Recessed plate border groove around each motherboard square
                float edge = max(abs(f.x - 0.5), abs(f.y - 0.5));
                float seam = step(0.47, edge);
                baseCol = lerp(baseCol, _FrameShadowColor.rgb, seam * 0.85);

                // Orthogonal + chamfered PCB traces inside cell (0/90/45 deg feel)
                float traceX = step(abs(f.y - 0.5), 0.045) * step(0.14, abs(f.x - 0.5));
                float traceZ = step(abs(f.x - 0.5), 0.045) * step(0.14, abs(f.y - 0.5));
                float diag = step(abs((f.x - f.y) - 0.22), 0.038) * step(rnd, 0.55);
                float trace = max(max(traceX * step(0.28, rnd), traceZ * step(rnd, 0.72)), diag);

                // Traveling green pulse down circuit traces
                float flowPhase = frac((ws.x + ws.z) * 0.35 - _Time.y * _PulseSpeed * 0.35 + rnd);
                float pulse = step(0.76, flowPhase);
                half3 traceCol = lerp(_HighlightColor.rgb * 0.45, _HighlightColor.rgb, pulse);
                baseCol = lerp(baseCol, traceCol, trace);

                // Solder/via pad node at center or corner of trace
                float centerPad = step(max(abs(f.x - 0.5), abs(f.y - 0.5)), 0.11);
                float padRing = step(max(abs(f.x - 0.5), abs(f.y - 0.5)), 0.06);
                if (centerPad > 0.5 && rnd > 0.25)
                {
                    baseCol = lerp(_HighlightColor.rgb * 0.65, _PadColor.rgb, padRing * pulse);
                }

                return baseCol;
            }

            half3 ShadeCircuitConduit(float3 ws, float3 n, float shadow)
            {
                float3 lightDir = CloudSeaLightDir(normalize(float3(0.45, 0.85, -0.3)));
                float ndotl = dot(n, lightDir);
                half3 shell = (ndotl > 0.1 && shadow > 0.5) ? _BaseColor.rgb : _ShadeColor.rgb;

                // Animated flowing emerald data segments along world X+Z
                float coord = (ws.x - ws.z) * 0.85 + ws.y * 0.4;
                float band = frac(coord - _Time.y * _PulseSpeed);
                float seg = step(0.55, band);
                float coreHot = step(0.84, band);

                half3 glow = lerp(_HighlightColor.rgb * 0.75, _PadColor.rgb, coreHot);
                return lerp(shell, glow, max(0.35, seg));
            }

            half3 ShadeArmorHeatsink(float3 ws, float3 n, float shadow)
            {
                float3 lightDir = CloudSeaLightDir(normalize(float3(0.45, 0.85, -0.3)));
                float ndotl = dot(n, lightDir);

                half3 col = _ShadeColor.rgb;
                if (ndotl > 0.08 && shadow > 0.5)
                    col = _BaseColor.rgb;
                if (ndotl > 0.55 && shadow > 0.5)
                    col = _FrameColor.rgb;

                float seam = step(0.46, max(abs(frac(ws.x * 1.1) - 0.5), abs(frac(ws.z * 1.1) - 0.5)));
                col = lerp(col, _FrameShadowColor.rgb, seam * (n.y > 0.7 ? 0.65 : 0.25));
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
                    finalCol = ShadePcbFloor(ws, n, shadow);
                else if (_SurfaceMode < 1.5)
                    finalCol = ShadeCircuitConduit(ws, n, shadow);
                else
                    finalCol = ShadeArmorHeatsink(ws, n, shadow);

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
