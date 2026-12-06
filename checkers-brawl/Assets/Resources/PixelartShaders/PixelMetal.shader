// ============================================================================
// PixelMetal.shader —— 金锭 / 铁锭 / 金币：**Sloane 像素管线 ShadingPass 的前向移植**。
//
// 【不允许自创】参照库 external/sloane-urp（SloanePixelartRenderPipeline）：
//   · 着色数学 = Shaders/Includes/Passes/ShadingPass.hlsl 的
//     DiffuseShading / SpecularShading / GlobalIlluminationShading 三个函数，逐行搬；
//   · 参数 = Materials/Gold.mat、Silver.mat（_MainLightLevel 4、_Metallic 0.8、
//     _Smoothness 1、_DiffuseDitherStrength 0.038、_EdgeLevel 1、_RimLightColor）；
//   · dither = Textures/DitherGrayScale/dither_6.png（16×16，Gold.mat 的 ST = 16）；
//   · 模型 = Models/GoldIngot/GoldIngot.fbx。
//
// 【为什么不能直接挂 Default.shader】Sloane 的 Default.shader 只有 PixelartOpaque
//   （自定义 G-buffer）通道，本仓 PostLine 走 URP 的 UniversalForward；所以这里只做
//   “同一套函数体 → 前向入口”的搬运：G-buffer 取数改成顶点/主光/额外光直接取，
//   数学与参数不动。
//
// 【与 Sloane 的三处入口差异（不是数学差异）】
//   ① dither 采样坐标：Sloane 在低分辨率 G-buffer 里用屏幕像素 / 16；本仓物体 pass
//      在全分辨率跑、像素化在后处理，故先用 _PixelartSamplingScale 换回画布像素，
//      再 / _DiffuseDitherPalette_ST.xy（材质里 = 16），等价于 Sloane 的低分辨率索引；
//   ② normalDiff：Sloane 从邻域法线缓冲取，前向里用 fwidth 法线近似（阈值/加档不变）；
//   ③ connect：无邻域连通缓冲，恒按内部像素（1.0）传入，即不做剪影减档；剪影由
//      PostLine 的屏后描边负责。_RimLightColor 只登记给 OutlineIdRegistry，
//      边缘光由屏后描边趟按参照 RimLight.hlsl 画（与 PostLineToonLit 同口径）。
// ============================================================================

Shader "CheckersBrawl/PixelMetal"
{
    Properties
    {
        [Gamma] _BaseColor ("Color", Color) = (1.0, 0.844, 0.495, 1.0)
        [NoScaleOffset] _DiffuseDitherPalette ("Diffuse Dither Palette", 2D) = "gray" {}
        _DiffuseDitherStrength ("Diffuse Dither Strength", Range(0.0, 1.0)) = 0.038
        _MainLightLevel ("Main Light Level", Float) = 4
        _Smoothness ("Smoothness", Range(0.0, 1.0)) = 1
        _Metallic ("Metallic", Range(0.0, 1.0)) = 0.8
        _NormalEdgeThreshold ("Normal Edge Threshold", Range(0.0, 1.0)) = 0.9
        _EdgeLevel ("Edge Level", Float) = 1
        _NoOutline ("No Outline", Float) = 0
        _RimLightColor ("Rim Light Color (A = strength; 屏后描边趟读取)", Color) = (0.5843, 0.5773, 0.4118, 1)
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

        // SRP Batcher：四个 pass 共用这一份，字段与 Properties 一一对应。
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseColor;
            float4 _RimLightColor;
            float4 _DiffuseDitherPalette_ST;
            float _DiffuseDitherStrength;
            float _MainLightLevel;
            float _Smoothness;
            float _Metallic;
            float _NormalEdgeThreshold;
            float _EdgeLevel;
            float _NoOutline;
        CBUFFER_END
        ENDHLSL

        // ==================================================================
        // Pass 1 / UniversalForward：Sloane ShadingPass 的三段相加。
        // ==================================================================
        Pass
        {
            Name "MetalForward"
            Tags { "LightMode" = "UniversalForward" }

            Cull Back
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_DiffuseDitherPalette);
            SAMPLER(sampler_DiffuseDitherPalette);

            // 1 画布像素 = 几个屏幕像素（rig 经 RenderGlobals.SamplingScaleId 下发）。
            float _PixelartSamplingScale;

            // ---------------- 环境全局（与 PostLineToonLit 同一组，回退链也一致）----------------
            // 三段环境由 PostLineEnvironment 每帧下发；全 0（没人接管环境光 / 材质预览）时
            // 回退 _GlobalAmbientColor（主光全局在场 = 后处理链在跑），再回退 URP 球谐。
            // 金属不再单独读 SampleSH：否则同一画面里金属件的暗面亮度会跟场景环境光档位脱节。
            float4 _PixelartLightDirWS;
            float4 _GlobalAmbientColor;
            float4 _PixelartAmbientSky;
            float4 _PixelartAmbientEquator;
            float4 _PixelartAmbientGround;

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
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionHCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            // —— 以下三个函数逐行来自 Sloane ShadingPass.hlsl / Step.hlsl ——

            float multiStep(float value, float level, float minValue, float offset)
            {
                if (level <= 1.0) return 1.0;
                float curLevel = value * level;
                curLevel = floor(curLevel + offset);
                float curOffset = curLevel / (level - 1.0);
                curLevel += lerp(minValue, 1.0, curOffset);
                curLevel = curLevel / level;
                return saturate(curLevel);
            }

            float3 DiffuseShading(Light light, float3 normal, float connect,
                float normalDiff, float normalEdgeThreshold, float normalEdgeLevel,
                float level, float offset, float transmission, float applyAA)
            {
                float ndotl = dot(light.direction, normal);
                ndotl *= light.distanceAttenuation * light.shadowAttenuation;
                ndotl = saturate(ndotl);

                if (level > 0.0)
                {
                    float singleLevel = 1.0 / (level - 1.0);

                    ndotl = pow(ndotl, 1.0 / 2.2);
                    ndotl = saturate(ndotl);
                    ndotl += singleLevel * offset;

                    ndotl = multiStep(ndotl, level, 0.0, 0.0);
                    if ((ndotl > singleLevel && connect < 0.5)) ndotl -= applyAA * singleLevel;
                    if (normalDiff > normalEdgeThreshold) ndotl += singleLevel * normalEdgeLevel;

                    ndotl = clamp(ndotl, 0.0, 1.0 + singleLevel);
                    ndotl = lerp(transmission, 1.0, ndotl);
                }

                return ndotl * light.color;
            }

            float3 SpecularShading(Light light, float3 normal, float3 viewDir,
                float3 specular, float smoothness, float expSmoothness, float level)
            {
                float3 halfVec = SafeNormalize(float3(light.direction) + float3(viewDir));

                half NdotH = half(saturate(dot(normal, halfVec)));
                float modifier = pow(NdotH, expSmoothness)
                    * light.distanceAttenuation * light.shadowAttenuation;
                modifier = multiStep(modifier, level, 0.0, 0.0);

                return light.color * specular * modifier * smoothness;
            }

            half3 GlobalIlluminationShading(BRDFData brdfData, half3 bakedGI, half occlusion,
                half3 normalWS, half3 viewDirectionWS, float levelBias)
            {
                half3 reflectVector = reflect(-viewDirectionWS, normalWS);
                half NoV = multiStep(saturate(dot(normalWS, viewDirectionWS)), 2.0, 0.0, levelBias);
                half fresnelTerm = lerp(Pow4(1.0 - NoV), 0.0, brdfData.reflectivity);

                half3 indirectDiffuse = bakedGI;
                half3 indirectSpecular = GlossyEnvironmentReflection(
                    reflectVector, brdfData.perceptualRoughness, 1.0h);

                half3 color = EnvironmentBRDF(brdfData, indirectDiffuse, indirectSpecular, fresnelTerm);
                return color * occlusion;
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float3 normalWS = normalize(input.normalWS);
                float3 viewDir = GetWorldSpaceNormalizeViewDir(input.positionWS);
                float3 albedo = _BaseColor.rgb;

                float smoothness = _Smoothness;
                float expSmoothness = exp2(5.0 * smoothness + 1.0);
                float metallic = _Metallic;
                float3 specular = lerp(float3(1.0, 1.0, 1.0), albedo, metallic);

                // dither：换回画布像素后按 Sloane 的 ST(=16) 取样（入口差异①）。
                float2 canvasPixel = floor(input.positionHCS.xy / max(_PixelartSamplingScale, 1.0));
                float2 ditherUV = canvasPixel / max(_DiffuseDitherPalette_ST.xy, 1.0);
                float ditherSample = SAMPLE_TEXTURE2D(
                    _DiffuseDitherPalette, sampler_DiffuseDitherPalette, ditherUV).r;
                float ditherOffset = (ditherSample * 2.0 - 1.0) * _DiffuseDitherStrength;

                // Sloane 的 normalEdgeLevel 反打包 = _EdgeLevel；normalDiff 用 fwidth 法线近似
                // （入口差异②）：0.9 阈值 = 约 50° 的相邻面突变。
                float normalEdgeLevel = _EdgeLevel;
                float normalDiff = length(fwidth(normalWS));

                float4 shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                Light mainLight = GetMainLight(shadowCoord);

                int additionalCount = GetAdditionalLightsCount();
                float3 outputColor = float3(0.0, 0.0, 0.0);
                outputColor += DiffuseShading(mainLight, normalWS, 1.0, normalDiff,
                    _NormalEdgeThreshold, normalEdgeLevel, _MainLightLevel, ditherOffset, 0.0, 1.0);

                for (int lightIndex = 0; lightIndex < additionalCount; ++lightIndex)
                {
                    Light light = GetAdditionalLight(lightIndex, input.positionWS);
                    outputColor += DiffuseShading(light, normalWS, 1.0, normalDiff,
                        _NormalEdgeThreshold, normalEdgeLevel * 0.5, 3.0, ditherOffset, 0.0, 1.0);
                }

                outputColor *= albedo;
                outputColor = outputColor * (1.0 - metallic);

                // 高光：主光与额外光用同一套 Sloane 公式（2 档量化 + smoothness 强度）。
                float3 specularColor = float3(0.0, 0.0, 0.0);
                specularColor += SpecularShading(mainLight, normalWS, viewDir,
                    specular, smoothness, expSmoothness, 2.0);
                for (int specIndex = 0; specIndex < additionalCount; ++specIndex)
                {
                    Light light = GetAdditionalLight(specIndex, input.positionWS);
                    specularColor += SpecularShading(light, normalWS, viewDir,
                        specular, smoothness, expSmoothness, 2.0);
                }

                // GI：照 Sloane 的 BRDFData 手工装配（specular 取 lerp(0, albedo, metallic)）。
                float oneMinusReflectivity = OneMinusReflectivityMetallic(metallic);
                float reflectivity = 1.0 - oneMinusReflectivity;
                BRDFData brdfData = (BRDFData)0;
                brdfData.albedo = albedo;
                brdfData.diffuse = albedo * oneMinusReflectivity;
                brdfData.specular = lerp(float3(0.0, 0.0, 0.0), albedo, metallic);
                brdfData.reflectivity = reflectivity;
                brdfData.perceptualRoughness = PerceptualSmoothnessToPerceptualRoughness(smoothness);
                brdfData.roughness = max(PerceptualRoughnessToRoughness(brdfData.perceptualRoughness), HALF_MIN_SQRT);
                brdfData.roughness2 = max(brdfData.roughness * brdfData.roughness, HALF_MIN);
                brdfData.grazingTerm = clamp(smoothness + reflectivity, 0.0, 1.0);
                brdfData.normalizationTerm = brdfData.roughness * 4.0h + 2.0h;
                brdfData.roughness2MinusOne = brdfData.roughness2 - 1.0h;

                // 环境间接光：与 PostLineToonLit 同一条回退链——三段环境（按法线朝向取天/中/地色）
                // → _GlobalAmbientColor（主光全局在场 = PostLine 链在跑）→ URP 球谐（材质预览兜底）。
                float upness = normalWS.y;
                half3 triAmbient = upness >= 0.0
                    ? lerp(_PixelartAmbientEquator.rgb, _PixelartAmbientSky.rgb, upness)
                    : lerp(_PixelartAmbientEquator.rgb, _PixelartAmbientGround.rgb, -upness);
                bool hasTriAmbient = dot(_PixelartAmbientSky.rgb, _PixelartAmbientSky.rgb)
                                   + dot(_PixelartAmbientEquator.rgb, _PixelartAmbientEquator.rgb)
                                   + dot(_PixelartAmbientGround.rgb, _PixelartAmbientGround.rgb) > 0.0;
                bool useGlobals = dot(_PixelartLightDirWS.xyz, _PixelartLightDirWS.xyz) > 1e-8;
                half3 bakedGI = hasTriAmbient
                    ? triAmbient
                    : (useGlobals ? _GlobalAmbientColor.rgb : SampleSH(normalWS));
                float3 giColor = GlobalIlluminationShading(brdfData, bakedGI, 1.0,
                    normalWS, viewDir, 0.0);

                return half4(outputColor + specularColor + giColor, 1.0);
            }
            ENDHLSL
        }

        // ==================================================================
        // Pass 2 / ShadowCaster
        // ==================================================================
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

        // ==================================================================
        // Pass 3 / DepthOnly：PostLine 描边的深度判据
        // ==================================================================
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

        // ==================================================================
        // Pass 4 / DepthNormals：写世界法线 + 物体编号（与 PostLineToonLit 同口径）
        // ==================================================================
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
