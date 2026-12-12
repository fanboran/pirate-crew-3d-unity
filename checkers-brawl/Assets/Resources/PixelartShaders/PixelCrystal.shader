// ============================================================================
// PixelCrystal.shader —— 刻面宝石：**原作 gem.gdshader 抛光路径的 Unity 移植**。
//
// 【原作（第一手）】MIT 工程 pixel-gem-workshop-open-gems/pixel_gems/shaders/gem.gdshader：
//   · unshaded / cull_back / depth_draw_opaque —— 没有任何 alpha，看起来“半透明”是
//     **假折射**：视线折射进宝石，与宝石的全部晶面平面求交两次，取内部回返光；
//   · band5 阈值 0.10 / 0.32 / 0.58 / 0.86、gem_ramp 五档、facet_jitter 0.06；
//   · exit_plane() 用一张 facet_planes 纹理（每行一个平面 xyz+距离）做凸体求交；
//   · internal_fire() / faceted_polish() / polished_fire() 逐段叠内部回返、色散、
//     奶白窗、台面黑面；
//   · 晶面种子与面积原作从 UV.y / UV2.y 取；本仓 FBX 带不了两套 UV，改走 COLOR_0
//     （R=种子、G=归一化面积），见 crystal_kit._add_facet_attributes。
//
// 【本仓落地】光源方向在**物体空间**由烘焙器逐宝石写入（宝石是静态件）：
//   _ModelKey / _ModelFill / _ModelView 与 facet_planes 一样是逐网格数据。
//   像素化与最外圈描边仍交给 PostLine；轮廓壳另有一层（PixelGemOutline）。
// ============================================================================

Shader "CheckersBrawl/PixelCrystal"
{
    Properties
    {
        [Header(Palette)]
        _DeepColor ("deep", Color) = (0.0, 0.0, 0.047, 1)
        _MidColor ("mid", Color) = (0.227, 0.247, 0.290, 1)
        _BrightColor ("bright", Color) = (0.549, 0.573, 0.612, 1)
        _HotColor ("hot", Color) = (0.784, 0.800, 0.824, 1)
        _CreamColor ("cream", Color) = (0.988, 0.988, 0.988, 1)

        [Header(Dispersion)]
        _DispPurple ("disp purple", Color) = (0.729, 0.369, 0.973, 1)
        _DispMagenta ("disp magenta", Color) = (0.937, 0.204, 0.624, 1)
        _DispOrange ("disp orange", Color) = (0.957, 0.604, 0.267, 1)
        _DispYellow ("disp yellow", Color) = (0.973, 0.859, 0.459, 1)

        [Header(Optics)]
        _FacetPlanes ("晶面平面表（RGBAFloat，每像素一个平面）", 2D) = "black" {}
        _PlaneCount ("平面数", Float) = 0
        _Ior ("折射率（原作 1.695–1.76）", Range(1.0, 2.5)) = 1.76
        _PolishContrast ("内部对比", Range(0.0, 2.0)) = 1.0
        _PolishCreamGain ("奶白增益", Range(0.0, 1.0)) = 0.7
        _PolishRimGain ("边缘光增益", Range(0.0, 1.0)) = 1.0
        _FireStrength ("色散强度", Range(0.0, 1.0)) = 0.20
        _InternalContrast ("内部暗部", Range(0.0, 1.0)) = 0.57
        _ReturnStrength ("回返光强度", Range(0.0, 1.0)) = 0.51
        _ColorCharacter ("彩度性格", Range(0.0, 1.0)) = 0.46
        _PavilionDetail ("亭部细节", Range(0.0, 1.0)) = 0.52
        _FacetJitter ("逐面抖动（原作 0.06）", Range(0.0, 0.3)) = 0.06
        _LightGain ("光照增益", Range(0.5, 2.0)) = 1.0
        _TableGloss ("台面高光门", Range(0.0, 1.0)) = 1.0
        _SlabMode ("板状模式（1 = 大板表面宝石光照）", Range(0.0, 1.0)) = 0.0
        _SlabTableRX ("板台面半宽 X", Float) = 8.3
        _SlabTableRY ("板台面半宽 Z", Float) = 5.3
        _SlabThickness ("板厚", Float) = 2.0
        _SlabTopY ("板台面世界 Y", Float) = 1.0
        _SlabBevel ("板切棱着色（1 = 倒棱面按角度分三档）", Range(0.0, 1.0)) = 0.0
        _NoOutline ("No Outline", Float) = 0
        // 屏后棱线模式（0 关 / 1 压暗 / 2 提亮 / >2.5 自动按底色明暗）。
        // 默认关：晶体岛宝石的棱线走独立的 Crystal_Seam 细带网格，不靠屏后棱线；
        // 大宝石板没有 seam 网格，靠它在倒棱转角处出内部转角线。
        _CreaseMode ("Crease Mode", Float) = 0
        _OutlinePriority ("Outline Priority", Float) = 128

        [Header(Object Space Lights)]
        _ModelKey ("key（物体空间，指向光源）", Vector) = (-0.63, 0.68, 0.36, 0)
        _ModelFill ("fill（物体空间，指向光源）", Vector) = (0.71, 0.20, -0.68, 0)
        _ModelView ("视线（物体空间，指向相机）", Vector) = (0, 0, 1, 0)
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

        TEXTURE2D(_FacetPlanes);
        SAMPLER(sampler_FacetPlanes);

        CBUFFER_START(UnityPerMaterial)
            half4 _DeepColor;
            half4 _MidColor;
            half4 _BrightColor;
            half4 _HotColor;
            half4 _CreamColor;
            half4 _DispPurple;
            half4 _DispMagenta;
            half4 _DispOrange;
            half4 _DispYellow;
            float _PlaneCount;
            float _Ior;
            float _PolishContrast;
            float _PolishCreamGain;
            float _PolishRimGain;
            float _FireStrength;
            float _InternalContrast;
            float _ReturnStrength;
            float _ColorCharacter;
            float _PavilionDetail;
            float _FacetJitter;
            float _LightGain;
            float _TableGloss;
            float _SlabMode;
            float _SlabTableRX;
            float _SlabTableRY;
            float _SlabThickness;
            float _SlabTopY;
            float _SlabBevel;
            float _NoOutline;
            float4 _ModelKey;
            float4 _ModelFill;
            float4 _ModelView;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "GemForward"
            Tags { "LightMode" = "UniversalForward" }

            Cull Back
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 color      : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionOS  : TEXCOORD0;
                float3 normalOS    : TEXCOORD1;
                float4 color       : TEXCOORD2;
                float3 positionWS  : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionOS = input.positionOS.xyz;
                output.normalOS = input.normalOS;
                output.color = input.color;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionHCS = TransformWorldToHClip(output.positionWS);
                return output;
            }

            float hash11(float p)
            {
                p = frac(p * 0.1031);
                p *= p + 33.33;
                p *= p + p;
                return frac(p);
            }

            float band5(float v)
            {
                if (v < 0.10) return 0.0;
                if (v < 0.32) return 1.0;
                if (v < 0.58) return 2.0;
                if (v < 0.86) return 3.0;
                return 4.0;
            }

            half3 GemRamp(float lv)
            {
                if (lv < 0.5) return _DeepColor.rgb;
                if (lv < 1.5) return _MidColor.rgb;
                if (lv < 2.5) return _BrightColor.rgb;
                if (lv < 3.5) return _BrightColor.rgb;
                return lerp(_BrightColor.rgb, _HotColor.rgb, 0.22);
            }

            // 大板用五档，不合并 2/3 档：倒角/亭部之间要有明确的明暗层级。
            half3 SlabRamp(float lv)
            {
                if (lv < 0.5) return _DeepColor.rgb * 0.65;
                if (lv < 1.5) return _MidColor.rgb * 0.90;
                if (lv < 2.5) return _BrightColor.rgb;
                if (lv < 3.5) return _HotColor.rgb;
                return _CreamColor.rgb;
            }

            struct GemRay
            {
                float3 farPoint;
                float3 returnPoint;
                float3 reflected;
                float3 outgoing;
                float3 exitNormal;
                float depth;
            };

            // 原作 facet_planes：每像素 (normal.xyz, distance)，凸体沿射线找最近出射面。
            float4 ExitPlane(float3 p, float3 direction)
            {
                float4 hit = float4(0.0, 0.0, 1.0, 8.0);
                int count = (int)_PlaneCount;
                for (int i = 0; i < count; i++)
                {
                    float4 plane = LOAD_TEXTURE2D(_FacetPlanes, int2(i, 0));
                    float outward = dot(plane.xyz, direction);
                    if (outward > 0.0001)
                    {
                        float dist = (plane.w - dot(plane.xyz, p)) / outward;
                        if (dist > 0.00015 && dist < hit.w)
                            hit = float4(plane.xyz, dist);
                    }
                }
                return hit;
            }

            GemRay TraceGem(float3 p, float3 n, float3 view)
            {
                GemRay sample;
                p -= n * 0.0005;
                float3 ray = normalize(refract(-normalize(view), n, 1.0 / _Ior));
                float4 first = ExitPlane(p, ray);
                float3 bounce = reflect(ray, first.xyz);
                float3 inside = p + ray * first.w - first.xyz * 0.0005;
                float4 second = ExitPlane(inside, bounce);
                float3 outRay = refract(bounce, -second.xyz, _Ior);
                if (dot(outRay, outRay) < 0.001)
                    outRay = reflect(bounce, second.xyz);
                sample.farPoint = inside;
                sample.returnPoint = inside + bounce * second.w;
                sample.reflected = bounce;
                sample.outgoing = normalize(outRay);
                sample.exitNormal = second.xyz;
                sample.depth = first.w + second.w;
                return sample;
            }

            // 内部回返光的五档走位 —— 原作 internal_fire 原样搬运。
            half3 InternalFire(half3 matte, float facetSeed, GemRay ray, float smallFacet)
            {
                float3 outDir = ray.outgoing;
                float3 bounce = ray.reflected;
                float key = dot(outDir, _ModelKey.xyz);
                float fill = dot(outDir, _ModelFill.xyz);
                float tint = dot(bounce, _ModelFill.xyz);
                float path = ray.depth;

                float randA = hash11(facetSeed * 19.17 + 1.3);
                float randB = hash11(facetSeed * 37.71 + 4.7);
                float energy = 0.34 + 0.60 * max(key, 0.0) + 0.28 * max(fill, 0.0);
                energy -= 0.15 * smoothstep(0.55, 2.4, path);
                if (randA < 0.18) energy *= 0.52;
                else if (randA > 0.78) energy += 0.13;
                energy += (randB - 0.5) * 0.14;
                energy = clamp(energy * _PolishContrast, 0.0, 1.0);

                half3 col = _DeepColor.rgb * 0.84;
                if (energy > 0.30) col = lerp(col, _MidColor.rgb, 0.55);
                if (energy > 0.41) col = _MidColor.rgb;
                if (energy > 0.54) col = _BrightColor.rgb;
                if (energy > 0.68) col = lerp(_BrightColor.rgb, _HotColor.rgb, 0.56);
                if (energy > 0.78) col = _HotColor.rgb;
                float creamThreshold = clamp(0.66 - 0.34 * _PolishCreamGain, 0.22, 0.60);
                if (energy > 0.80 && randB > creamThreshold)
                    col = lerp(_HotColor.rgb, _CreamColor.rgb, 0.85);
                if (energy > 0.88 && randB > creamThreshold + 0.12)
                    col = lerp(col, _CreamColor.rgb, 1.0);
                col = lerp(col, matte, 0.10);

                float clean = smoothstep(0.54, 0.82, key) * step(0.68, randB);
                col = lerp(col, _CreamColor.rgb, clean * 0.88
                    * clamp(0.55 + _PolishCreamGain, 0.0, 1.0));

                float returned = dot(ray.returnPoint, float3(-0.47, 0.63, 0.51));
                float ribbon = 1.0 - smoothstep(0.10, 0.30, abs(returned - 0.13 + 0.21 * tint));
                float window = smoothstep(0.50, 0.83, max(key, fill * 0.87)) * ribbon;
                window *= smoothstep(0.25, 0.63, randB) * (1.0 - smoothstep(1.8, 3.0, path));
                half3 returnTone = lerp(_HotColor.rgb, _CreamColor.rgb,
                    0.82 + 0.18 * step(0.68, window));
                col = lerp(col, returnTone, window * 0.87);

                if (fill > 0.40)
                    col = lerp(col, tint > 0.0 ? _DispPurple.rgb : _DispMagenta.rgb,
                        clamp((fill - 0.40) * 0.40, 0.0, 0.32));
                float band = smoothstep(0.63, 0.67, fill) * (1.0 - smoothstep(0.72, 0.77, fill));
                if (band > 0.01 && randA > 0.33)
                {
                    half3 wedgeCol = tint > 0.15 ? _DispPurple.rgb : _DispOrange.rgb;
                    col = lerp(col, wedgeCol, band * 0.55);
                }
                return col;
            }

            // 原作 studio_card：有限光板在平面晶面上的反射，边缘会滑动。
            float StudioCard(float3 reflected, float3 center, float2 halfSize,
                float edge, float angle, float3 viewPoint)
            {
                float3 axis = normalize(center);
                float hit = dot(reflected, axis);
                if (hit < 0.33) return 0.0;
                float3 right = normalize(cross(float3(0.0, 1.0, 0.0), axis));
                float3 up = cross(axis, right);
                float3 pnt = viewPoint + reflected * (dot(center - viewPoint, axis) / hit) - center;
                float2 uv = float2(dot(pnt, right), dot(pnt, up));
                float c = cos(angle);
                float s = sin(angle);
                float2 card = abs(float2(c * uv.x + s * uv.y, -s * uv.x + c * uv.y)) / halfSize;
                float dist = max(max(card.x, card.y), (card.x + card.y) * 0.57);
                return 1.0 - smoothstep(1.0 - edge, 1.0 + edge, dist);
            }

            // 原作 polished_fire：出射面分光，短条/碎片上色散。
            half3 PolishedFire(half3 body, GemRay ray, float seed);

            // 原作 faceted_polish：内部暗面、回返窗、奶白板、色散条、顶光卡片。
            half3 FacetedPolish(half3 body, GemRay ray, float seed, float smallFacet,
                float3 viewPoint, float3 modelPos, float3 modelNormal)
            {
                float travel = smoothstep(0.42, 2.1, ray.depth);
                float key = dot(ray.outgoing, normalize(_ModelKey.xyz * 0.87 + _ModelFill.xyz * 0.13));
                float fill = dot(ray.outgoing, _ModelFill.xyz);
                float lit = smoothstep(-0.34, 0.68, max(key, fill * 0.77));
                float shadowWindow = dot(ray.farPoint, float3(-0.37, 0.69, 0.29))
                    + dot(ray.reflected, float3(0.34, 0.10, 0.39));
                float shadow = smoothstep(0.04, 0.28, shadowWindow)
                    * (0.35 + 0.65 * travel) * (1.0 - lit * 0.58);
                body = lerp(body, _DeepColor.rgb, shadow * _InternalContrast * 0.78);

                float returnPosition = dot(ray.returnPoint, float3(0.67, 0.31, -0.42))
                    + dot(ray.outgoing, float3(-0.14, 0.41, 0.11));
                float border = 1.0 - smoothstep(0.032, 0.102, abs(returnPosition - 0.19));
                float window = 1.0 - smoothstep(0.07, 0.22, abs(returnPosition - 0.24));
                float pick = 0.43 + 0.57 * smoothstep(0.25, 0.76, hash11(seed * 32.81 + 0.13));
                float returnLight = smoothstep(0.17, 0.70, max(key, fill * 0.86));
                half3 toned = lerp(_BrightColor.rgb, _HotColor.rgb, lerp(0.30, 0.76, lit));
                body = lerp(body, toned, window * lit * pick * (0.46 + 0.34 * travel));
                float tableMask = lerp(0.58, 1.0, smallFacet);
                half3 reflected = lerp(_HotColor.rgb, _CreamColor.rgb, 0.84 - travel * 0.34);
                body = lerp(body, reflected, border * returnLight * pick * tableMask * _ReturnStrength);

                float reflectionField = dot(ray.farPoint, float3(0.34, 0.42, -0.44))
                    + dot(ray.reflected, float3(-0.51, 0.17, 0.31));
                float innerColor = smoothstep(-0.18, -0.04, reflectionField)
                    * (1.0 - smoothstep(0.26, 0.38, reflectionField));
                float energy = floor(lit * 4.0) / 4.0;
                half3 coreColor = lerp(_MidColor.rgb, _BrightColor.rgb, energy);
                coreColor = lerp(coreColor, _HotColor.rgb, step(0.72, lit) * 0.68);
                float protectWhite = 1.0 - smoothstep(0.54, 0.82, dot(body, float3(0.23, 0.67, 0.10)));
                body = lerp(body, coreColor, innerColor * _ColorCharacter * (0.48 + 0.33 * lit) * protectWhite);
                float accent = (1.0 - smoothstep(0.10, 0.17, abs(reflectionField - 0.43)))
                    * smoothstep(0.35, 0.67, max(key, fill)) * step(0.54, hash11(seed * 23.7 + 4.1));
                half3 accentColor = lerp(_DispPurple.rgb, _DispOrange.rgb, step(0.0, key - fill));
                body = lerp(body, accentColor, accent * _ColorCharacter * 0.81);
                float brightCut = smoothstep(0.55, 0.83, key) * step(0.70, hash11(seed * 17.3 + 2.1));
                brightCut *= 1.0 - smoothstep(0.18, 0.29, abs(returnPosition + 0.17));
                body = lerp(body, _CreamColor.rgb, brightCut * _ColorCharacter * _ReturnStrength);

                float plate = dot(ray.farPoint, float3(0.56, -0.34, 0.47))
                    + dot(ray.outgoing, float3(0.29, 0.45, -0.36));
                float facetMix = hash11(seed * 31.19 + 2.4);
                float panel = smoothstep(0.20, 0.36, key)
                    * (1.0 - smoothstep(0.20, 0.28, abs(plate + 0.18 - (facetMix - 0.5) * 0.34)));
                float deepPanel = smoothstep(0.08, 0.27, plate) * step(0.63, facetMix)
                    * (1.0 - smoothstep(0.48, 0.76, key));
                float shine = smoothstep(0.34, 0.64, fill)
                    * (1.0 - smoothstep(0.11, 0.19, abs(plate - 0.39))) * step(0.36, facetMix);
                half3 edgeColor = lerp(_DispPurple.rgb, _DispYellow.rgb, step(0.63, facetMix));
                body = lerp(body, _DeepColor.rgb, deepPanel * _ColorCharacter * 0.75);
                body = lerp(body, _CreamColor.rgb, panel * step(0.47, facetMix)
                    * _ColorCharacter * _ReturnStrength * 0.88);
                body = lerp(body, edgeColor, shine * _ColorCharacter * 0.82);

                float returnedLight = dot(ray.reflected, _ModelKey.xyz);
                float bounce = max(key, returnedLight * 0.78);
                float contrast = smoothstep(0.18, 0.44, bounce + (facetMix - 0.5) * 0.33);
                float block = dot(ray.returnPoint, float3(-0.48, -0.41, 0.53))
                    + dot(ray.exitNormal, float3(0.29, 0.16, 0.32));
                float brightPlate = smoothstep(0.22, 0.30, abs(block - 0.12));
                half3 bodyReturn = lerp(_MidColor.rgb, _BrightColor.rgb, step(0.52, bounce));
                bodyReturn = lerp(bodyReturn, _HotColor.rgb, step(0.70, bounce) * 0.72);
                float luminance = dot(body, float3(0.23, 0.67, 0.10));
                float protectHighlight = 1.0 - smoothstep(0.41, 0.79, luminance);
                body = lerp(body, bodyReturn, brightPlate * contrast * _ColorCharacter
                    * protectHighlight * 0.54);
                float darkReturn = (1.0 - contrast) * smoothstep(-0.30, -0.11, block);
                body = lerp(body, _DeepColor.rgb, darkReturn * _ColorCharacter
                    * protectHighlight * 0.48);

                float3 returnNormal = normalize(ray.exitNormal);
                float3 cardUp = abs(returnNormal.y) < 0.90 ? float3(0.0, 1.0, 0.0) : float3(0.0, 0.0, 1.0);
                float3 returnAxis = normalize(cross(returnNormal, cardUp));
                float3 returnUp = cross(returnNormal, returnAxis);
                float2 imagePos = float2(dot(ray.returnPoint, returnAxis), dot(ray.returnPoint, returnUp));
                imagePos += float2(dot(ray.outgoing, returnAxis), dot(ray.outgoing, returnUp)) * 0.40;
                float streak = abs(imagePos.x - imagePos.y * 0.42 + 0.12);
                float windowImage = (1.0 - smoothstep(0.10, 0.135, streak))
                    * (1.0 - smoothstep(0.25, 0.40, abs(imagePos.y + 0.11)));
                float rayGate = smoothstep(0.12, 0.58, max(key, fill)) * lerp(0.60, 1.0, smallFacet);
                float edgeImage = smoothstep(0.105, 0.14, streak) * (1.0 - smoothstep(0.167, 0.20, streak))
                    * (1.0 - smoothstep(0.25, 0.37, abs(imagePos.y + 0.11)));
                half3 chroma = lerp(_DispPurple.rgb, _DispYellow.rgb, step(0.12, imagePos.y));
                body = lerp(body, chroma, edgeImage * rayGate * _PavilionDetail);
                body = lerp(body, lerp(_HotColor.rgb, _CreamColor.rgb, 0.76),
                    windowImage * rayGate * _PavilionDetail * (0.62 + travel * 0.38));

                float chromaRange = max(body.r, max(body.g, body.b)) - min(body.r, min(body.g, body.b));
                float value = dot(body, float3(0.23, 0.67, 0.10));
                float vivid = smoothstep(0.07, 0.29, chromaRange) * (1.0 - smoothstep(0.71, 0.92, value));
                body = clamp(body + (body - value) * vivid * _ColorCharacter * 0.48, 0.0, 1.0);
                body = PolishedFire(body, ray, seed);

                float3 rear = normalize(ray.reflected);
                float keyReturn = dot(rear, normalize(_ModelKey.xyz * 0.76 - _ModelFill.xyz * 0.24));
                float sideReturn = max(fill, dot(rear, _ModelFill.xyz) * 0.81);
                float angle = smoothstep(0.23, 0.69, max(key, keyReturn));
                float panelSeed = hash11(seed * 41.17 + 2.9);
                float2 q = imagePos + float2((panelSeed - 0.5) * 0.27, 0.0);
                float glassFace = max(abs(q.x + 0.38 * q.y + 0.15) * 3.9, abs(q.y - 0.03) * 2.5);
                float glassMask = 1.0 - smoothstep(0.90, 1.02, glassFace);
                float glassCore = 1.0 - smoothstep(0.40, 0.51, glassFace);
                float cardGate = angle * lerp(0.40, 1.0, smallFacet)
                    * smoothstep(0.32, 0.62, panelSeed);
                float edgeGate = smoothstep(0.25, 0.72, sideReturn) * lerp(0.53, 1.0, smallFacet);
                float wedge = abs(q.x - 0.53 * q.y - 0.25) * 4.6 + abs(q.y + 0.19) * 1.75;
                float colorMask = (1.0 - smoothstep(0.72, 0.91, wedge)) * edgeGate;
                half3 fireTint = lerp(_DispPurple.rgb, _DispYellow.rgb, step(0.45, panelSeed));
                body = lerp(body, fireTint, colorMask * _ColorCharacter * 0.91);
                body = lerp(body, lerp(_HotColor.rgb, _CreamColor.rgb, 0.42),
                    glassMask * cardGate * _ReturnStrength * 0.72);
                return lerp(body, _CreamColor.rgb, glassCore * cardGate * _ReturnStrength * 0.91);
            }

            // 原作 polished_fire：出射面分光，短条/碎片上色散。
            half3 PolishedFire(half3 body, GemRay ray, float seed)
            {
                float amount = _FireStrength;
                float spread = lerp(0.011, 0.035, amount);
                float3 redRay = refract(ray.reflected, -ray.exitNormal, max(1.0, _Ior - spread));
                float3 blueRay = refract(ray.reflected, -ray.exitNormal, _Ior + spread);
                if (dot(redRay, redRay) < 0.001) redRay = ray.outgoing;
                if (dot(blueRay, blueRay) < 0.001) blueRay = ray.outgoing;

                float3 axis = normalize(_ModelKey.xyz * 0.72 + _ModelFill.xyz * 0.28);
                float3 lightEdge = smoothstep(float3(0.49, 0.49, 0.49), float3(0.71, 0.71, 0.71),
                    float3(dot(redRay, axis), dot(ray.outgoing, axis), dot(blueRay, axis)));
                float separation = max(lightEdge.r, max(lightEdge.g, lightEdge.b))
                    - min(lightEdge.r, min(lightEdge.g, lightEdge.b));

                float position = dot(ray.returnPoint, float3(0.76, -0.43, 0.30));
                float direction = dot(ray.outgoing, float3(0.55, 0.37, 0.69));
                float wavelength = frac(position * 0.94 + direction * 0.76 + seed * 0.21);
                float shard = frac(position * 1.71 - direction * 0.56 + seed * 0.29);
                float edge = 1.0 - smoothstep(0.053, 0.14, abs(shard - 0.5));
                float facetPick = smoothstep(0.43, 0.70, hash11(seed * 29.3 + 4.9));
                float angled = smoothstep(0.04, 0.61, max(dot(ray.outgoing, _ModelKey.xyz),
                    dot(ray.outgoing, _ModelFill.xyz) * 0.94));
                float hue = floor(wavelength * 7.0) / 7.0;
                half3 spectrum = clamp(abs(frac(hue + half3(0.0, 0.667, 0.333)) * 6.0 - 3.0) - 1.0,
                    0.0, 1.0);
                spectrum = lerp(half3(0.14, 0.19, 0.25), half3(1.0, 1.0, 1.0), spectrum);
                float bodyTint = lerp(0.89, 0.16, smoothstep(0.37, 0.58, amount));
                spectrum = lerp(spectrum, lerp(_BrightColor.rgb, _HotColor.rgb, 0.59), bodyTint);
                float fire = edge * facetPick * angled * (0.78 + separation * 0.40);

                float depth = smoothstep(0.81, 1.92, ray.depth);
                float lowReturn = 1.0 - smoothstep(0.13, 0.66, dot(body, float3(0.23, 0.67, 0.10)));
                body = lerp(body, _DeepColor.rgb, depth * lowReturn * 0.20);
                return lerp(body, spectrum, clamp(fire * amount, 0.0, 0.88));
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float3 N = normalize(input.normalOS);
                // 实时世界视线与物体空间视线：360° 旋转镜头时触发真实表面高光、内部折射回弹与色散火彩。
                float3 VwRealtime = GetWorldSpaceNormalizeViewDir(input.positionWS);
                float3 V = normalize(TransformWorldToObjectDir(VwRealtime));
                float3 L = normalize(_ModelKey.xyz);
                float3 L2 = normalize(_ModelFill.xyz);
                float3 H = normalize(L + V);
                float3 H2 = normalize(L2 + V);

                float seed = input.color.r;
                float facetArea = input.color.g;
                // FBX 顶点色没导进来的兜底：按法线哈希一个稳定种子。
                if (seed < 0.0001 || seed > 0.9999)
                    seed = frac(dot(N, float3(12.9898, 78.233, 37.719)) * 43758.5453);
                if (facetArea <= 0.0)
                    facetArea = 0.5;
                float smallFacet = 1.0 - smoothstep(0.30, 0.55, facetArea);
                float facetNoise = (hash11(seed * 91.73) - 0.5) * _FacetJitter;

                float ndl = dot(N, L) + facetNoise;
                float facing = clamp(((ndl + 0.10) / 1.10) * _LightGain, 0.0, 1.0);
                float lv = band5(facing);
                float fres = pow(1.0 - clamp(dot(N, V), 0.0, 1.0), 2.4);

                half3 base = GemRamp(lv);
                base *= 1.0 + (hash11(seed * 7.77) - 0.5) * 0.10;

                float spec = pow(max(dot(N, H), 0.0), 28.0);
                float spec2 = pow(max(dot(N, H2), 0.0), 24.0);

                // 大板专用表面宝石光照：吃 URP 真实主光阴影 + 视角动态扫光 + 单步视差内部虚拟晶面 +
                // 倒角边缘火彩 + 底缘来自下方金币海的暖金反光回弹。
                if (_SlabMode > 0.5)
                {
                    float3 Nw = normalize(TransformObjectToWorldNormal(N));
                    float3 Vw = VwRealtime;
                    float3 pls = input.positionOS;

                    // 优先采用 URP 主光方向，与全场阴影投影一致。
                    Light mainLight = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                    float3 Lw = normalize(mainLight.direction);
                    float3 L2w = normalize(float3(0.55, 0.35, 0.60));
                    float3 Hw = normalize(Lw + Vw);
                    float3 H2w = normalize(L2w + Vw);

                    float table = smoothstep(0.86, 0.98, Nw.y);
                    float3 T = normalize(cross(Nw, float3(0.0, 1.0, 0.0)) + 1e-4);
                    float3 B = cross(Nw, T);
                    float j1 = hash11(seed * 17.1) - 0.5;
                    float j2 = hash11(seed * 29.3) - 0.5;
                    float3 Ns = normalize(Nw + (T * j1 + B * j2) * 0.70 * (1.0 - table));
                    float facetSeed = hash11(seed * 13.7);
                    float lit = saturate(dot(Ns, Lw) + (facetSeed - 0.5) * 0.04);
                    float fill = saturate(dot(Ns, L2w));
                    half3 baseSlab = SlabRamp(band5(lit));
                    baseSlab = lerp(baseSlab, lerp(_MidColor.rgb, _BrightColor.rgb, 0.55),
                                    fill * (1.0 - lit) * 0.18);

                    // 硬阈值镜面：随实时视角与主光触发晶面闪白。
                    float specK = pow(saturate(dot(Ns, Hw)), 42.0);
                    float specF = pow(saturate(dot(Ns, H2w)), 26.0);
                    float glint = saturate(smoothstep(0.26, 0.50, specK)
                                           + 0.14 * smoothstep(0.32, 0.58, specF));
                    baseSlab = lerp(baseSlab, _CreamColor.rgb, glint * 0.88);

                    // 环境反射带：反射向量落到水平亮带 → 玻璃反光。
                    float3 R = reflect(-Vw, Ns);
                    float envBand = smoothstep(0.16, 0.36, R.y)
                                    * (1.0 - smoothstep(0.60, 0.80, R.y));
                    float envLow = smoothstep(-0.08, 0.06, R.y)
                                   * (1.0 - smoothstep(0.16, 0.30, R.y));
                    float azim = 0.5 + 0.5 * dot(normalize(R.xz + 1e-4),
                                                 normalize(float2(-0.70, 0.70)));
                    half3 env = lerp(_DeepColor.rgb, _CreamColor.rgb, envBand);
                    env = lerp(env, _BrightColor.rgb, envLow * 0.45);
                    env *= 0.72 + 0.38 * azim;
                    float fresSlab = pow(1.0 - saturate(dot(Ns, Vw)), 2.6);
                    baseSlab = lerp(baseSlab, env, 0.12 + 0.40 * fresSlab);

                    // 背光轮廓：从相机反方向提掠射边。
                    float3 Lrw = normalize(-Vw * 0.65 + float3(0.0, 0.55, 0.0));
                    float rim = pow(1.0 - saturate(dot(Ns, Vw)), 3.0)
                                * saturate(dot(Ns, Lrw) + 0.25);
                    baseSlab = lerp(baseSlab, _HotColor.rgb, rim * 0.42);

                    // 台面：本体色渐变 + 单步视差内部虚拟晶面反射层 + 相机视角动态扫光亮带。
                    float2 lxz = normalize(Lw.xz + 1e-4);
                    float sweep = saturate(dot(pls.xz, lxz) * 0.055 + 0.50);
                    half3 tableCol = lerp(_MidColor.rgb, _BrightColor.rgb, sweep);

                    // 单步视差内部虚拟晶面层：沿折射视线在台面下方投射晶面纵深纹理。
                    float3 refr = refract(-Vw, float3(0.0, 1.0, 0.0), 1.0 / max(_Ior, 1.01));
                    float2 innerPos = pls.xz + refr.xz * (_SlabThickness * 0.55);
                    float2 cellA = floor(innerPos * 0.62);
                    float2 cellB = floor((innerPos + float2(innerPos.y * 0.45, -innerPos.x * 0.45)) * 0.48);
                    float innerFacet = hash11(dot(cellA, float2(19.3, 47.1)) + dot(cellB, float2(11.7, 29.9)));
                    float innerBand = step(0.58, innerFacet);
                    float innerDeep = step(innerFacet, 0.26);
                    tableCol = lerp(tableCol, _HotColor.rgb, innerBand * 0.16);
                    tableCol = lerp(tableCol, _DeepColor.rgb, innerDeep * 0.18);

                    // 视角动态扫光亮带：随相机方位角实时滑过抛光台面。
                    float2 sheenDir = normalize(Lw.xz + Vw.xz + 1e-4);
                    float sheenPos = dot(pls.xz, sheenDir) - dot(Vw.xz, sheenDir) * 1.4;
                    float sheen = exp(-pow(sheenPos / 3.0, 2.0));
                    float sheenCore = exp(-pow(sheenPos / 1.35, 2.0));
                    tableCol = lerp(tableCol, _CreamColor.rgb, sheen * 0.22);
                    tableCol = lerp(tableCol, _CreamColor.rgb, sheenCore * 0.12);
                    baseSlab = lerp(baseSlab, tableCol, table * 0.92);

                    // 侧壁向下压暗 + 底缘来自下方金币海的暖金反光回弹。
                    float sideDepth = saturate((-pls.y) / max(_SlabThickness, 0.01));
                    baseSlab = lerp(baseSlab, _DeepColor.rgb, (1.0 - table) * sideDepth * 0.28);
                    float goldBounce = (1.0 - table) * smoothstep(0.42, 0.98, sideDepth)
                                       * saturate(0.45 - Nw.y * 0.55);
                    baseSlab = lerp(baseSlab, half3(1.0, 0.80, 0.34), goldBounce * 0.36);

                    // 倒角边缘火彩：随视角与主光在斜倒角晶面迸射七彩棱镜色散。
                    float fireGate = smoothstep(0.32, 0.62, specK + specF * 0.60 + fresSlab * 0.35)
                                     * (1.0 - table)
                                     * smoothstep(0.18, 0.62, Nw.y);
                    half3 fire = lerp(_DispPurple.rgb, _DispOrange.rgb, facetSeed);
                    fire = lerp(fire, _DispYellow.rgb, step(0.68, facetSeed));
                    baseSlab = lerp(baseSlab, fire, fireGate * 0.24);

                    // URP 真实主光阴影：受影面染为深宝石冷青/冷紫影（取代角色脚底假黑圆片）。
                    float shadowAtten = saturate(mainLight.shadowAttenuation);
                    half3 gemShadowCol = baseSlab * half3(0.44, 0.48, 0.66) + _DeepColor.rgb * 0.18;
                    baseSlab = lerp(gemShadowCol, baseSlab, lerp(0.28, 1.0, shadowAtten));

                    return half4(baseSlab, 1.0);
                }

                GemRay ray;
                ray.farPoint = 0.0;
                ray.returnPoint = 0.0;
                ray.reflected = 0.0;
                ray.outgoing = 0.0;
                ray.exitNormal = float3(0.0, 0.0, 1.0);
                ray.depth = 0.0;
                if (_PlaneCount > 0.5)
                {
                    ray = TraceGem(input.positionOS, N, V);
                    base = InternalFire(base, seed, ray, smallFacet);
                }

                float specP = smoothstep(0.56, 0.82, spec);
                float specP2 = smoothstep(0.66, 0.90, spec2);
                float glint = clamp(max(specP, specP2 * 0.72), 0.0, 1.0);
                float creamPick = step(0.42, hash11(seed * 5.13 + 0.7));
                glint *= lerp(0.28, 1.0, creamPick);
                if (abs(N.z) > 0.995) glint *= _TableGloss;
                base = lerp(base, _CreamColor.rgb,
                    glint * clamp(0.55 + 0.45 * _PolishCreamGain, 0.0, 1.0));

                float creamFace = smoothstep(0.70, 0.86, dot(N, H))
                    * step(0.72, hash11(seed * 5.13 + 0.7));
                float cleanGain = 0.80 + 0.20 * _PolishCreamGain;
                base = lerp(base, _CreamColor.rgb, creamFace * cleanGain);

                float rimTerm = pow(1.0 - clamp(dot(N, V), 0.0, 1.0), 2.8)
                    * smoothstep(0.0, 0.55, dot(N, L2));
                float rimPick = step(0.52, hash11(seed * 8.1 + 1.2));
                float rimPick2 = step(0.62, hash11(seed * 10.7 + 2.2));
                float rimStrength = rimTerm * _PolishRimGain;
                base = lerp(base, _DispOrange.rgb, rimStrength * 0.26 * rimPick);
                base = lerp(base, _DispPurple.rgb, rimStrength * 0.22 * rimPick2);
                base = lerp(base, _CreamColor.rgb, rimStrength * 0.15);

                float spectralEdge = smoothstep(0.56, 0.90, fres)
                    * step(0.67, hash11(seed * 13.9 + 0.3));
                float spectralPick = hash11(seed * 17.3 + 2.4);
                half3 spectralCol = lerp(_DispOrange.rgb,
                    lerp(_DispPurple.rgb, _DispMagenta.rgb, 0.55), spectralPick);
                base = lerp(base, spectralCol, spectralEdge * 0.38);

                float edgeDark = smoothstep(0.58, 0.92, fres) * smoothstep(0.02, 0.55, N.x + N.y);
                base = lerp(base, _DeepColor.rgb, edgeDark * 0.80);

                float edgeSliver = smoothstep(0.55, 0.92, fres) * step(0.55, spectralPick);
                base = lerp(base, spectralCol, edgeSliver * 0.42);

                float3 viewReturn = reflect(-V, N);
                float panelA = smoothstep(0.87, 0.96, dot(viewReturn, normalize(float3(-0.39, 0.53, 0.75))));
                float panelB = smoothstep(0.93, 0.99, dot(viewReturn, normalize(float3(0.48, -0.27, 0.83))));
                float glassNeedle = smoothstep(0.60, 0.95, max(panelA, 0.8 * panelB));
                float crystalPick = step(0.34, hash11(seed * 19.2 + 5.3));
                base = lerp(base, _CreamColor.rgb, glassNeedle * crystalPick * 0.84);
                float windowEdge = 1.0 - smoothstep(0.035, 0.13,
                    abs(input.positionOS.x * 0.55 + input.positionOS.y * 0.34 - V.x * 0.72 - 0.28));
                base = lerp(base, lerp(_CreamColor.rgb, _DispYellow.rgb, 0.33),
                    windowEdge * panelA * step(0.40, creamPick) * 0.58);

                if (_PlaneCount > 0.5)
                {
                    float2 hardSize = float2(0.64, 0.19);
                    float2 sideSize = float2(0.15, 0.63);
                    float hardWindow = StudioCard(viewReturn, float3(-0.91, 0.59, 2.23),
                        hardSize, 0.12, -0.31, input.positionOS);
                    float sideWindow = StudioCard(viewReturn, float3(1.16, -0.62, 1.94),
                        sideSize, 0.14, 0.19, input.positionOS);
                    float reflection = max(hardWindow, sideWindow * 0.73);
                    half3 whiteReturn = lerp(_CreamColor.rgb, half3(0.98, 0.99, 1.0),
                        sideWindow * 0.42);
                    base = lerp(base, whiteReturn, reflection * (0.62 + 0.26 * crystalPick));
                    base = FacetedPolish(base, ray, seed, smallFacet, input.positionOS, input.positionOS, N);
                }

                // 宝石板倒棱：3 个等宽切面（30°/45°/60°）按面角度分三档，
                // 叠在完整钻石光学色上，保证三个面对称读出明暗；台面/侧壁不受影响。
                if (_SlabBevel > 0.5)
                {
                    float3 Nw = normalize(TransformObjectToWorldNormal(N));
                    float bevelMask = smoothstep(0.42, 0.50, Nw.y)
                                      * (1.0 - smoothstep(0.90, 0.97, Nw.y));
                    if (bevelMask > 0.01)
                    {
                        // 5 个倒棱面的法线 Y 从 cos30° 到 cos60°，
                        // 直接按角度分 5 档，保证 5 个等分面对称读出层次。
                        float t = saturate((Nw.y - 0.49) / (0.87 - 0.49));
                        half3 tone = SlabRamp(band5(t));
                        base = lerp(base, tone, bevelMask * 0.62);
                    }
                }
                return half4(base, 1.0);
            }
            ENDHLSL
        }

        // ==================================================================
        // Pass / DepthNormals：写 _CameraNormalsTexture 与物体编号。
        // 宝石体在 Geometry 队列写深度；若只有深度没有编号，屏后描边会把宝石
        // 后面的金币当成可见物体，把金币描边画到宝石表面上。这里补上编号后，
        // 宝石材质 _NoOutline=1 同时压掉自己的棱线，金币描边也不会透到表面。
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
                output.normalWS    = TransformObjectToWorldNormal(input.normalOS);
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
    }

    Fallback Off
}
