// 屏后描边线（PostLine）Pass1：全分辨率色 → 低分辨率画布降采样。
// 骨架与 PostLineComposite 同（Blit.hlsl 的 Vert / Varyings / _BlitTexture）。
//
// 【采样口径】点采样（sampler_PointClamp），在「本画布像素的代表纹素」中心取色。
// 代表纹素的选取判据与 Pass2（PostLineOutline）共用 PostLineOutlineCommon.hlsl，两趟不脱节：
//   · _PriorityDownsample 关：取画布像素中心落进的那枚纹素——与旧直 blit（CoreBlit 的
//     nearest 趟按画布像素中心点采样）逐像素同一个纹素，画面与旧 Pass1 完全一致；
//   · 开：k×k 块内按物体编号的优先级选一枚（贴地/贴墙的接触处由"块里说了算的那个物体"
//     决定这块画布像素的颜色），编号/优先级同读 _CameraNormalsTexture 的 alpha 与 _OutlineProps。
// 源纹理尺寸（_PostLineSourceWidth/Height）与开关由 feature 每帧 SetGlobalFloat 下发。
Shader "Hidden/PirateCrew/PostLineDownsample"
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
            // 代表纹素判据两趟共用（_OutlineProps 运行时下标 → 至少 target 3.5）。
            #include "PostLineOutlineCommon.hlsl"

            half4 Frag(Varyings input) : SV_Target
            {
                // SV_Position 进片元即目标像素坐标（中心 = 下标 + 0.5），取整得画布像素下标——
                // 比从 texcoord 反推少一次浮点往返，画布边缘也不糊。
                int2 pixel = (int2)input.positionCS.xy;
                int2 texel = PostLineSelectedTexel(pixel);
                return SAMPLE_TEXTURE2D(_BlitTexture, sampler_PointClamp, PostLineTexelUv(texel));
            }
            ENDHLSL
        }
    }
    Fallback Off
}
