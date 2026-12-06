// 屏后描边线（PostLine）Pass4：低分辨率合成结果锐利放大到全分辨率相机色目标。
// 规格：docs/技术/渲染/调研/PostLine规格.md §2.4；
// 源级参照 external/ref/unity-isometric-pixel-pipeline 的 SharpUpscaleShader.shader
//（MIT License, Copyright (c) 2026 bababuyyy——移植按其许可保留声明）。
//
// 【公式（逐行对应规格 §2.4）】
//   uv      = (texcoord - 0.5) / z + 0.5 + 平移补偿.xy  // 运行时刻缩放：裁中央 1/z 子矩形
//             （z = 1 时走原式 uv = texcoord + 平移补偿.xy，逐位不变）
//   px      = 画布纹素（1/宽, 1/高）
//   fw      = clamp(fwidth(uv) / px, 1e-5, 1)        // 屏幕像素 : 画布纹素的密度比（≤1）
//   grid    = uv / px - 0.5 * fw
//   blend   = smoothstep(1 - fw, 1, frac(grid))      // 纹素边界处的平滑窗口
//   finalUV = (floor(grid) + 0.5 + blend) * px      // 块内取中心、边界处过渡
//   color   = SAMPLE_LOD(源, LinearClamp, finalUV, 0)
// 【性质】整数倍放大（本仓 2:1）时 fw = 1/k，过渡窗口宽恰为 1 屏幕像素——介于 Point（k=1 退化）
//         与 Bilinear 之间的"数学上平滑的锐利边"。平移补偿非纹素整数倍，产生亚纹素级滚动：
//         像素网格静止、画面内容平滑移动（规格 §2.4 / §7.1）。
//
// 【与参照库的移植差异】
//  · 平移补偿量：参照叫 _PixelPanOffset；本仓接 rig 预留的 _PixelartSnapOffsetUv
//   （RenderGlobals.SnapOffsetUvId，规格 §10"避免双全局"）。当前采用 Sloane 口径的硬吸附
//   （相机与单位都取整到像素格），**不下发**补偿 = 恒 0；改走"格内平滑滚动"时再由相机侧下发。
//  · 纹素尺寸：参照读 _BlitTexture_TexelSize；本仓从画布尺寸全局推（与 Outline 同理由：
//    Blitter 不保证填充该伴生量；本趟 blit 源即画布尺寸的合成图，数值等价）。
Shader "Hidden/CheckersBrawl/PostLineSharpUpscale"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Cull Off ZWrite Off ZTest Always

        Pass
        {
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            // 全屏三角形与 uv 口径由官方 Blit.hlsl 提供（Vert / Varyings / _BlitTexture）。
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            // 亚纹素平移补偿（xy，画布 uv 空间；名字契约见 RenderGlobals.SnapOffsetUvId）。
            float4 _PixelartSnapOffsetUv;

            // 画布尺寸（feature 每帧下发；名字契约见 RenderGlobals.CanvasWidthId/CanvasHeightId）。
            float _PixelartRTWidth;
            float _PixelartRTHeight;

            // 运行时滚轮缩放倍数（rig 每帧下发；名字契约见 RenderGlobals.PixelartZoomId）。
            // 1 = 基准整张画面；> 1 = 把屏幕 UV 裁到以画面中心为中心、边长 1/z 的子矩形再放大。
            float _PixelartZoom;

            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.texcoord + _PixelartSnapOffsetUv.xy;

                // 【z = 1 逐位一致】只在 > 1 时做中心裁切；分支条件是全屏统一量，不产生像素级分歧。
                if (_PixelartZoom > 1.0000001)
                    uv = (uv - 0.5) / _PixelartZoom + 0.5;

                float2 px = float2(1.0 / _PixelartRTWidth, 1.0 / _PixelartRTHeight);

                float2 fw = clamp(fwidth(uv) / px, 1e-5, 1.0);
                float2 grid = uv / px - 0.5 * fw;
                float2 blend = smoothstep(1.0 - fw, float2(1.0, 1.0), frac(grid));
                float2 finalUV = (floor(grid) + 0.5 + blend) * px;

                // LinearClamp + 显式 LOD0：块内只取中心、边界 1 屏幕像素内线性过渡。
                return SAMPLE_TEXTURE2D_LOD(_BlitTexture, sampler_LinearClamp, finalUV, 0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
