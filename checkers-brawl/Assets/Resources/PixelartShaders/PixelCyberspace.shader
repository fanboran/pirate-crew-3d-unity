Shader "CheckersBrawl/PixelCyberspace"
{
    Properties
    {
        [Header(Surface Mode)]
        _SurfaceMode ("Mode (0=AlloyFrame 1=PanelGrid 2=ArrowTile)", Float) = 1.0
        _BaseColor ("Lit / Panel Bottom Color", Color) = (0.98, 0.34, 0.46, 1)
        _ShadeColor ("Shadow / Panel Top Color", Color) = (0.64, 0.14, 0.28, 1)
        _FrameColor ("Tile Bevel Frame Color", Color) = (0.86, 0.90, 0.96, 1)
        _FrameShadowColor ("Tile Bevel Shadow Color", Color) = (0.42, 0.48, 0.64, 1)
        _HighlightColor ("Active Highlight Border Color", Color) = (1.0, 0.88, 0.26, 1)

        [Header(EXE Grid And Animation)]
        _TileScale ("Tile Size (1/m)", Float) = 0.5555556
        _SheenStrength ("Diagonal Gloss Sheen", Range(0.0, 1.0)) = 0.78
        _BorderPulse ("Highlight Border Strength", Range(0.0, 1.0)) = 0.0
        _ChevronDir ("Chevron Speed", Float) = 2.2
        _Materialize ("Panel Integrity (0=Cracked 1=Solid)", Range(0.0, 1.0)) = 1.0

        [Header(Outline)]
        _RimLightColor ("Rim Light Color", Color) = (0.55, 0.92, 1.0, 0.55)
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
            float _TileScale;
            float _SheenStrength;
            float _BorderPulse;
            float _ChevronDir;
            float _Materialize;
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

            half3 ShadeAlloyFrame(float3 ws, float3 n, float shadow)
            {
                float3 lightDir = CloudSeaLightDir(normalize(float3(0.45, 0.85, -0.3)));
                float ndotl = dot(n, lightDir);
                // Crisp 3-band Y2K enamel alloy with cool blue-violet shadows
                half3 lit = _BaseColor.rgb;
                half3 mid = _FrameColor.rgb;
                half3 shade = _ShadeColor.rgb;
                half3 baseCol = shade;
                if (ndotl > 0.08 && shadow > 0.5)
                    baseCol = mid;
                if (ndotl > 0.52 && shadow > 0.5)
                    baseCol = lit;

                // Clean circuit seam grooves on Y2K alloy trim
                float seam = step(0.475, max(abs(frac(ws.x * 0.5555556) - 0.5), abs(frac(ws.z * 0.5555556) - 0.5)));
                float sideStripe = step(0.75, sin(ws.y * 5.0)) * (1.0 - step(0.7, abs(n.y)));
                baseCol = lerp(baseCol, _FrameShadowColor.rgb, seam * 0.45);
                baseCol = lerp(baseCol, _HighlightColor.rgb, sideStripe * 0.55);
                return baseCol;
            }

            half3 ShadeExePanel(float3 ws, float3 n, float shadow)
            {
                // On side walls of panel slabs, draw crisp metallic casing instead of stretching top tile UVs
                if (n.y < 0.65)
                {
                    float band = step(0.15, dot(n, CloudSeaLightDir(normalize(float3(0.45, 0.85, -0.3)))) * shadow);
                    return lerp(_FrameShadowColor.rgb, _FrameColor.rgb, band);
                }

                float2 tileUv = frac((ws.xz + 0.9) * _TileScale);
                float edgeDist = max(abs(tileUv.x - 0.5), abs(tileUv.y - 0.5));

                // 3D beveled metallic divider rim around each 1.8m EXE panel
                if (edgeDist > 0.415)
                {
                    // Active glowing border pulse (yellow/magenta EXE battle flash)
                    float pulse = _BorderPulse * (0.55 + 0.45 * sin(_Time.y * 7.0));
                    if (edgeDist < 0.465 && pulse > 0.15)
                        return lerp(_FrameColor.rgb, _HighlightColor.rgb, step(0.25, pulse));

                    // Top-left bevel lighter than bottom-right bevel
                    float litBevel = step(tileUv.x + tileUv.y, 1.0);
                    half3 rimCol = lerp(_FrameShadowColor.rgb, _FrameColor.rgb, litBevel);
                    // Crisp dark 1-pixel inner seam line between adjacent tiles
                    float outerHair = step(0.482, edgeDist);
                    return lerp(rimCol, _FrameShadowColor.rgb * 0.65, outerHair);
                }

                // Inner CRT glass tile UV (0..1 inside metal bezel)
                float2 innerUv = saturate((tileUv - 0.085) / 0.83);

                // Stepped vertical cel gradient inside panel (deeper top, vivid mid, luminous bottom)
                half3 glassCol = _BaseColor.rgb;
                if (innerUv.y > 0.68)
                    glassCol = _ShadeColor.rgb;
                else if (innerUv.y > 0.34)
                    glassCol = lerp(_BaseColor.rgb, _ShadeColor.rgb, 0.42);

                // Iconic MMBN diagonal glossy white reflection streak across every tile
                float diag = innerUv.x * 0.82 + innerUv.y * 0.65;
                float mainStreak = step(0.62, diag) * step(diag, 0.78);
                float thinStreak = step(0.84, diag) * step(diag, 0.90);
                float sheen = max(mainStreak, thinStreak * 0.75) * _SheenStrength;
                glassCol = lerp(glassCol, half3(0.97, 0.99, 1.0), sheen);

                // Mode 2: scrolling EXE glowing conveyor chevron arrows inside the panel
                if (_SurfaceMode > 1.5)
                {
                    float chevronX = abs(innerUv.x - 0.5);
                    float arrowPhase = frac(innerUv.y * 2.0 - _Time.y * _ChevronDir + chevronX * 1.4);
                    float arrowMask = step(0.55, arrowPhase) * step(chevronX, 0.36);
                    glassCol = lerp(glassCol, _HighlightColor.rgb, arrowMask);
                }

                // Cracked / pulsing warning panel pattern when _Materialize < 0.95
                if (_Materialize < 0.95)
                {
                    float crackDiag = abs((innerUv.x - innerUv.y) * 1.1);
                    float crackZag = abs(innerUv.x + innerUv.y - 1.0 + sin(innerUv.x * 16.0) * 0.06);
                    float crackLine = max(step(crackDiag, 0.045), step(crackZag, 0.045));
                    glassCol = lerp(glassCol, half3(0.14, 0.09, 0.32), crackLine * (1.0 - _Materialize * 0.6));
                }

                // Soft real shadow tint shifted toward cool violet instead of grey
                if (shadow < 0.5)
                    glassCol = lerp(glassCol, glassCol * half3(0.55, 0.58, 0.85), 0.75);

                return glassCol;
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

                half3 finalCol = _SurfaceMode < 0.5
                    ? ShadeAlloyFrame(ws, n, shadow)
                    : ShadeExePanel(ws, n, shadow);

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
