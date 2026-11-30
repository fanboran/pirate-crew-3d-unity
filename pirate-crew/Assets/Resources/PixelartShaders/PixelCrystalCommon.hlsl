#ifndef PC3D_PIXELCRYSTAL_COMMON_INCLUDED
#define PC3D_PIXELCRYSTAL_COMMON_INCLUDED

// ============================================================================
// PixelCrystalCommon.hlsl —— 刻面宝石的共用着色（背面趟 / 正面趟共用）。
//
// 【口径对照】参考视频 timbercyke《一颗钻石里藏着多少光？》抽帧
//   （external/crystal-ref/frames/）：宝石由**规则晶面**组成，每个晶面一块平色——
//   台面米白、表冠亮、腰围本色、亭部深；晶面之间米白棱线（几何细带，见 crystal_kit），
//   外轮廓深色（本函数的掠射暗环）。半透明感来自 alpha 分档：台面最透、亭部近实。
//
// 【依赖】调用方已 include Lighting.hlsl 与 CloudSeaCommon.hlsl，并在 shader 的
//   HLSLINCLUDE 里声明了 UnityPerMaterial cbuffer。
//
// 【两趟】背面先画（更深更透）、正面后画——透过去能看到内部晶面，和参考视频一致。
//   两趟 ZWrite Off：不写深度，不挡身后沙岛/海面。
// ============================================================================

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#include "CloudSeaCommon.hlsl"

// 逐晶面哈希：平法线网格上同一晶面的法线完全相同 → 同一晶面同一个值。
float CrystalFacetHash(float3 normalWS)
{
    float3 key = floor(normalize(normalWS) * 12.0 + 0.5);
    return frac(sin(dot(key, float3(12.9898, 78.233, 37.719))) * 43758.5453);
}

// backFace: 1 = 背面趟（隔着一层宝石看到的内部晶面），0 = 正面趟。
half4 CrystalShade(float3 positionWS, float3 normalWS, float2 svPos, float backFace)
{
    float3 n = normalize(normalWS);
    float3 viewDirWS = GetWorldSpaceNormalizeViewDir(positionWS);
    float3 lightDirWS = CloudSeaLightDir(GetMainLight().direction);

    // 岛影：与海面/海床同一张主光阴影图，按艺术像素中心采样。
    float3 artWS = CloudSeaArtPixelWorld(positionWS, svPos);
    float sunMask = CloudSeaSunMask(artWS, _ShadowCut);

    // ---- ① 晶面分区（按法线朝上程度）：亭部深 → 腰围本色 → 表冠亮 → 台面米白 ----
    float up = n.y;
    half3 body = _DeepColor.rgb;
    body = lerp(body, _BaseColor.rgb, smoothstep(-0.55, 0.05, up));
    body = lerp(body, _HighlightColor.rgb, smoothstep(0.30, 0.62, up));
    body = lerp(body, _TableColor.rgb, smoothstep(0.88, 0.97, up));

    // 受光面硬提一档（平色晶面之间的明暗差就是宝石的“闪”）。
    float lit = saturate(dot(n, lightDirWS));
    body *= lerp(0.82, 1.12, step(0.5, lit));

    // ---- ② 晶面微差 ----
    float facet = CrystalFacetHash(n);
    body *= 1.0 + _FacetVariation * (facet - 0.5) * 2.0;

    // ---- ③ 高光闪点（硬切；只在正对半角的面上一块白）----
    float3 halfDir = normalize(lightDirWS + viewDirWS);
    float spec = pow(saturate(dot(n, halfDir)), exp2(5.0 * _Smoothness + 1.0));
    body += _SparkleColor.rgb * step(_SpecThreshold, spec) * _SpecStrength;

    // ---- ④ 外轮廓：掠射面压成深色（参考视频的黑边；宝石不写深度，进不了 PostLine 描边）----
    float ndv = saturate(dot(n, viewDirWS));
    float rim = step(_RimThreshold, 1.0 - ndv) * _RimStrength;
    body = lerp(body, _EdgeColor.rgb, rim);

    // ---- 岛影 ----
    body = lerp(_DeepColor.rgb * 0.55, body, sunMask);

    // ---- 背面趟 ----
    body = lerp(body, body * 0.88, backFace);

    // ---- alpha 分档：台面最透、表冠半透、亭部近实、外轮廓实 ----
    float alpha = _Alpha;
    alpha = lerp(alpha, _Alpha * 0.42, step(0.88, up));
    alpha = lerp(alpha, 0.95, smoothstep(0.05, -0.35, up));
    alpha = lerp(alpha, 1.0, rim);
    alpha = lerp(alpha, alpha * 0.92, backFace);
    return half4(body, alpha);
}

#endif
