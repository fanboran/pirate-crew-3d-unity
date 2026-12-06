using System;

namespace CheckersBrawl.Core
{
    /// <summary>
    /// sRGB ↔ 线性光的纯 C# 编解码（float 版，不做 8-bit 量化）。
    ///
    /// 【Unity 边界的口径】本工程是 Linear 色彩空间。ShaderLab 的 <c>Color</c> 属性按 **sRGB** 存：
    /// 材质资产 / <c>Material.GetColor</c> 拿到的是作者 sRGB 值，引擎上传 GPU 时才转线性
    /// （URP <c>MaterialPostprocessor</c> 与 <c>docs/技术/渲染/管线/实验水体.md</c> 均有同一结论）。
    /// 所以：
    ///   · 调色板 / 色卡 / 作者侧色值 = sRGB；
    ///   · 生成链内部做线性运算 = 线性光；
    ///   · 写进材质 <c>Color</c> 属性前必须 <see cref="LinearToSrgb"/> 编码一次，出口不再转换。
    ///
    /// 【公式】与 Unity <c>Color.gamma</c> / <c>Color.linear</c>（<c>Mathf.LinearToGammaSpace</c> /
    /// <c>GammaToLinearSpace</c>）同式：sRGB 分段曲线（0.04045 / 0.0031308 两个折点），
    /// 大于 1 的档位沿用 Unity 的 2.2 近似（线性→sRGB 在 &gt;2 时钳到 1）。本仓基础色都在 [0,1]，
    /// 走的是标准分段曲线；大于 1 的分支只是为了与 Unity 的属性完全同口径。
    ///
    /// 【为什么放在 Core】纯 C#、不碰任何 Unity 原生调用，无头验证台可编译可断言
    /// （与 <see cref="ColorHex"/> 同一组边界条件）。
    /// </summary>
    public static class SrgbColorSpace
    {
        /// <summary>sRGB 编码值 → 线性光（Decode）。范围 [0,1] 走标准 sRGB 分段曲线。</summary>
        public static float SrgbToLinear(float srgb)
        {
            if (srgb <= 0.04045f)
                return srgb / 12.92f;
            if (srgb < 1f)
                return (float)Math.Pow((srgb + 0.055f) / 1.055f, 2.4);
            if (srgb <= 2f)
                return (float)Math.Pow(srgb, 2.2);   // Unity 的近似档
            return srgb;
        }

        /// <summary>线性光 → sRGB 编码值（Encode）。范围 [0,1] 走标准 sRGB 分段曲线。</summary>
        public static float LinearToSrgb(float linear)
        {
            if (linear <= 0f)
                return 0f;
            if (linear <= 0.0031308f)
                return linear * 12.92f;
            if (linear < 1f)
                return 1.055f * (float)Math.Pow(linear, 1f / 2.4f) - 0.055f;
            if (linear <= 2f)
                return (float)Math.Pow(linear, 1f / 2.2f);   // Unity 的近似档
            return 1f;
        }

        /// <summary>逐通道 Decode；alpha 原样保留。</summary>
        public static UnityEngine.Color SrgbToLinear(UnityEngine.Color srgb)
        {
            return new UnityEngine.Color(
                SrgbToLinear(srgb.r), SrgbToLinear(srgb.g), SrgbToLinear(srgb.b), srgb.a);
        }

        /// <summary>逐通道 Encode；alpha 原样保留。</summary>
        public static UnityEngine.Color LinearToSrgb(UnityEngine.Color linear)
        {
            return new UnityEngine.Color(
                LinearToSrgb(linear.r), LinearToSrgb(linear.g), LinearToSrgb(linear.b), linear.a);
        }
    }
}
