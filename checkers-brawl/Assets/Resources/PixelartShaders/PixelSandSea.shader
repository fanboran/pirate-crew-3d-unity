Shader "CheckersBrawl/PixelSandSea"
{
    Properties
    {
        [Header(Sunbaked Desert Sand)]
        _Mode ("Mode (0=SandSea 1=Sandstone 2=IslandSand)", Float) = 0.0
        _BaseColor ("Sand Lit Color", Color) = (0.94, 0.74, 0.40, 1)
        _MidColor ("Sand Mid Color", Color) = (0.82, 0.56, 0.25, 1)
        _ShadeColor ("Sand Shadow Color", Color) = (0.58, 0.34, 0.16, 1)
        _FreshColor ("Fresh Disturbed Sand Color", Color) = (1.0, 0.92, 0.72, 1)
        _DampColor ("Trough AO Sand Color", Color) = (0.55, 0.31, 0.12, 1)
        _GlintColor ("Quartz Sparkle Color", Color) = (1.0, 0.96, 0.78, 1)
        _SandSeaY ("Sand Sea Level Y", Float) = -0.35
        _ScratchStrength ("Deform Normal Strength", Float) = 1.65

        _WindEtch ("Lee-side rhythmic dune marks", Range(0,1)) = 0

        [Header(Outline)]
        _RimLightColor ("Rim Light Color", Color) = (1.0, 0.90, 0.65, 0.40)
        _OutlinePriority ("Outline Priority", Range(0, 255)) = 64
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
            float _Mode;
            float _WindEtch;
            half4 _BaseColor;
            half4 _MidColor;
            half4 _ShadeColor;
            half4 _FreshColor;
            half4 _DampColor;
            half4 _GlintColor;
            float _SandSeaY;
            float _ScratchStrength;
            half4 _RimLightColor;
            float _OutlinePriority;
            float _CreaseMode;
            float _NoOutline;
        CBUFFER_END

        // Global persistent interactive sand heightfield updated by actual moving actors & props:
        // R = compressed trough depth [0..1], G = pushed-up berm ridge [0..1], B = freshness [0..1]
        TEXTURE2D(_SandDeformTex);
        SAMPLER(sampler_SandDeformTex);
        float4 _SandDeformBounds; // (originX, originZ, sizeX, sizeZ)
        ENDHLSL

        Pass
        {
            Name "SandSeaForward"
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

            float3 SandHash3(float2 p)
            {
                float3 q = float3(
                    dot(p, float2(127.1, 311.7)),
                    dot(p, float2(269.5, 183.3)),
                    dot(p, float2(419.2, 371.9))
                );
                return frac(sin(q) * 43758.5453);
            }

            float4 SampleDeform(float2 xz)
            {
                float2 safeSize = max(_SandDeformBounds.zw, float2(0.01, 0.01));
                float2 uv = (xz - _SandDeformBounds.xy) / safeSize;
                float inside = step(0.01, uv.x) * step(uv.x, 0.99) * step(0.01, uv.y) * step(uv.y, 0.99);
                if (inside < 0.5)
                    return float4(0.0, 0.0, 0.0, 0.0);
                return SAMPLE_TEXTURE2D_LOD(_SandDeformTex, sampler_SandDeformTex, uv, 0) * inside;
            }

            float EvalDeformHeight(float2 xz)
            {
                float4 d = SampleDeform(xz);
                float sastrugi = sin(xz.x * 4.2 + xz.y * 2.8 + CloudSeaNoise(xz * 1.15) * 2.1) * 0.008;
                return d.g * 0.068 - d.r * 0.145 + sastrugi;
            }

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

                float4 shadowCoord = TransformWorldToShadowCoord(ws);
                Light mainLight = GetMainLight(shadowCoord);
                float shadow = mainLight.distanceAttenuation * mainLight.shadowAttenuation;
                float ndotl = dot(n, lightDir);

                if (_Mode < 0.5)
                {
                    // Mode 0: Stepped wind-rippled desert sand sea + drifting sand streaks + quartz sun glints
                    float t = _Time.y;
                    float macroDune = sin(ws.x * 0.45 + ws.z * 0.32 + CloudSeaNoise(ws.xz * 0.18) * 3.0);
                    float microRipple = sin(ws.x * 3.2 + ws.z * 2.1 - t * 0.9 + CloudSeaNoise(ws.xz * 0.65) * 1.8);
                    float val = macroDune * 0.58 + microRipple * 0.42;

                    half3 sandCol = _ShadeColor.rgb;
                    if (val > -0.15) sandCol = _MidColor.rgb;
                    if (val > 0.28) sandCol = _BaseColor.rgb;

                    float gust = CloudSeaNoise(ws.xz * float2(0.18, 0.55) + float2(-t * 1.4, -t * 0.45));
                    sandCol = lerp(sandCol, _GlintColor.rgb, step(0.76, gust) * 0.40);

                    float glint = step(0.972, CloudSeaNoise(ws.xz * 4.5 + float2(floor(t * 4.0) * 0.19, 0.0)));
                    sandCol = lerp(sandCol, _GlintColor.rgb, glint * 0.90);

                    if (shadow < 0.5)
                        sandCol = lerp(sandCol, _ShadeColor.rgb, 0.58);
                    return half4(sandCol, 1.0);
                }

                if (_Mode < 1.5)
                {
                    // Mode 1: Wind-eroded stratified Yardang sandstone with height-driven basal sand burial
                    half3 stoneCol = _ShadeColor.rgb;
                    if (ndotl > 0.08 && shadow > 0.45) stoneCol = _MidColor.rgb;
                    if (ndotl > 0.46 && shadow > 0.45) stoneCol = _BaseColor.rgb;

                    float strataCoord = ws.y * 3.4 + ws.x * 0.18 - ws.z * 0.12 + CloudSeaNoise(ws.xz * 0.55) * 0.42;
                    float band = frac(strataCoord);
                    float darkSeam = step(0.84, band) + (1.0 - step(0.08, band));
                    float paleSeam = step(0.44, band) * (1.0 - step(0.56, band));
                    stoneCol = lerp(stoneCol, _ShadeColor.rgb * 0.78, saturate(darkSeam) * 0.55);
                    stoneCol = lerp(stoneCol, _FreshColor.rgb * 0.90, paleSeam * step(0.10, ndotl) * 0.24);

                    if (n.y > 0.62)
                    {
                        float drift = CloudSeaNoise(ws.xz * 0.65);
                        stoneCol = lerp(stoneCol, _FreshColor.rgb, step(0.54, drift) * 0.42);
                    }

                    float hAboveSea = ws.y - _SandSeaY;
                    float baseBurial = smoothstep(0.30, 0.02, hAboveSea);
                    if (baseBurial > 0.01)
                    {
                        float windLap = step(0.35, baseBurial + (CloudSeaNoise(ws.xz * 1.4) - 0.5) * 0.25);
                        half3 drifted = shadow > 0.45 ? _FreshColor.rgb * 0.92 : _DampColor.rgb;
                        stoneCol = lerp(stoneCol, drifted, windLap * 0.72);
                    }

                    return half4(stoneCol, 1.0);
                }

                // Mode 2: Interactive Persistent Heightfield Sand (Wukong / Tomb Raider / BeachSandbox style)
                float4 deform = SampleDeform(ws.xz);
                float eps = 0.055;
                float hR = EvalDeformHeight(ws.xz + float2(eps, 0.0));
                float hL = EvalDeformHeight(ws.xz - float2(eps, 0.0));
                float hU = EvalDeformHeight(ws.xz + float2(0.0, eps));
                float hD = EvalDeformHeight(ws.xz - float2(0.0, eps));

                float3 nSand = normalize(n + float3(-(hR - hL), 0.0, -(hU - hD)) * (_ScratchStrength / (2.0 * eps)));
                float ndotlSand = dot(nSand, lightDir);

                half3 col = _ShadeColor.rgb;
                if (ndotlSand > 0.14 && shadow > 0.45) col = _MidColor.rgb;
                if (ndotlSand > 0.50 && shadow > 0.45) col = _BaseColor.rgb;

                // Opt-in for the long wind channels. Leave the small laboratory swatches unaltered.
                // The wind pushes east to west in the level frame; fresh landings bury the small ridges.
                if (_WindEtch > 0.001)
                {
                    float2 flow = float2(ws.z - ws.x, -ws.x - ws.z) * 0.70710678;
                    float gust = CloudSeaNoise(flow * float2(.19, .27));
                    float shelf = CloudSeaNoise(flow * float2(.086, .20) + ws.y * .7);
                    float drift = flow.y + .13 * flow.x + .43 * sin(flow.x * .56 + ws.y)
                        + 1.9 * shelf + .52 * gust;
                    float ridge = sin(11.2 * drift + 1.32 * sin(ws.z * 2.12));
                    float veil = _WindEtch * (1 - saturate(deform.r + deform.g)) * saturate(n.y);
                    float lee = smoothstep(.27, .72, gust + .25 * (shelf - .5));
                    col = lerp(col, _MidColor.rgb, veil * (.42 * step(.61,shelf)
                        + .48 * step(.61,ridge) * lee + .15 * lee));
                    col = lerp(col, _FreshColor.rgb, veil * (.58 * step(.15,ridge) *
                        step(ridge,.42) * lee + .24 * step(shelf,.31)) * step(.45,shadow));
                }
                // Fine world-locked sand grain
                float grain = CloudSeaNoise(ws.xz * 5.2) - 0.5;
                col *= 1.0 + grain * 0.07;

                // Heightfield AO inside compressed landing craters & rolling furrows
                float troughAO = saturate(deform.r * 1.35);
                col = lerp(col, _DampColor.rgb, troughAO * 0.82);

                // Pushed-up freshly exposed warm golden sand berm around edges (suppressed inside deep trough)
                float berm = saturate(deform.g * (0.65 + 0.45 * deform.b)) * saturate(1.0 - troughAO * 1.15);
                half3 freshTint = shadow > 0.45 ? _FreshColor.rgb : _MidColor.rgb;
                col = lerp(col, freshTint, berm * (ndotlSand > 0.04 ? 0.58 : 0.25));

                // Sparse tiny mineral grains / desert pebbles in world-locked 0.20 m cells
                float2 pCell = floor(ws.xz / 0.20);
                float3 pRand = SandHash3(pCell);
                float pDist = length((ws.xz / 0.20) - pCell - (0.18 + 0.64 * pRand.xy)) * 0.20;
                float pebble = (1.0 - step(0.011 * lerp(0.65, 1.15, pRand.z), pDist)) * step(0.66, frac(pRand.z * 7.13));
                col = lerp(col, _ShadeColor.rgb * 0.72, pebble * 0.60);

                // Wind-burial transition right where aprons dip into outer sand sea
                float seaProx = smoothstep(0.18, -0.04, ws.y - _SandSeaY);
                if (seaProx > 0.01)
                {
                    float seaRipple = sin(ws.x * 3.2 + ws.z * 2.1 + CloudSeaNoise(ws.xz * 0.65) * 1.8);
                    half3 apronBlend = seaRipple > 0.15 ? _BaseColor.rgb : _MidColor.rgb;
                    col = lerp(col, apronBlend, seaProx * 0.45);
                }

                // Subtle quartz glints on disturbed fresh berm & flat sunlit crests
                float sunSparkle = step(0.985, pRand.x * frac(ws.x * 1.7 + ws.z * 2.3) + berm * 0.012)
                    * step(0.55, ndotlSand) * step(0.45, shadow);
                col = lerp(col, _GlintColor.rgb, sunSparkle * 0.72);

                return half4(col, 1.0);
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
