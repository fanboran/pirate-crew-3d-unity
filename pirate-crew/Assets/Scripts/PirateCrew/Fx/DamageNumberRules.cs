using UnityEngine;

namespace PirateCrew.Fx
{
    /// <summary>
    /// 伤害数字分档：按「本次伤害 / 最大生命」的占比切四档（沿用旧 <c>FxRules.TierFor</c> 口径）。
    /// </summary>
    public enum DamageTier
    {
        /// <summary>&lt; 15%：淡白（UI 主文字色）。</summary>
        Light = 0,

        /// <summary>15%–35%：强调金。</summary>
        Normal = 1,

        /// <summary>35%–60%：岩浆橙。</summary>
        Heavy = 2,

        /// <summary>≥ 60%：危险红。</summary>
        Critical = 3,
    }

    /// <summary>
    /// 伤害数字的纯 C# 规则核：分档、调色、字号倍率、竖直上浮/缩放/淡出的逐帧求值、文本格式化。
    ///
    /// 【口径来源】本仓旧 <c>DamageNumberFx</c>（2e78f640 随 FX 模块删除）：
    ///   · 世界空间 billboard、程序化 3×5 点阵字形（<see cref="DamageNumberGlyph"/>）；
    ///   · 基础世界高度 0.60，出生 1.25 倍再线性回到 1.0；
    ///   · **正上方**上浮 1.70 世界单位，生命周期 0.90s，全程线性，alpha 1→0；
    ///   · 四档颜色/字号倍率按「伤害/最大生命」占比切；描边 #2A2A2A（Art Bible §2.5）。
    /// 表现层（<c>UI/DamageNumberLayer</c>）只把本类求值写进 SpriteRenderer；曲线/分档可无头测试。
    /// </summary>
    public static class DamageNumberRules
    {
        /// <summary>基础世界高度（单位）：约为单位 AABB 总高的 3/5。</summary>
        public const float BaseHeight = 0.60f;

        /// <summary>上浮距离（世界单位，竖直向上）。</summary>
        public const float Rise = 1.70f;

        /// <summary>存活时长（秒）。</summary>
        public const float Lifetime = 0.90f;

        /// <summary>出生尺寸倍率（再线性回到 1.0，读作「蹦出来」）。</summary>
        public const float SpawnScale = 1.25f;

        /// <summary>贴图里每个字形像素放大的纹理像素数（旧值 4）。</summary>
        public const int PixelsPerGlyphPixel = 4;

        /// <summary>描边厚度（字形像素，向四周扩张 1 格）。</summary>
        public const int GlyphOutline = 1;

        /// <summary>分档阈值（伤害/最大生命）。</summary>
        public const float LightThreshold = 0.15f;
        public const float NormalThreshold = 0.35f;
        public const float HeavyThreshold = 0.60f;

        /// <summary>按「伤害/最大生命」分四档；maxHealth ≤ 0 回落到最轻档。</summary>
        public static DamageTier TierFor(float damage, int maxHealth)
        {
            if (maxHealth <= 0)
                return DamageTier.Light;

            float ratio = damage / maxHealth;
            if (ratio < LightThreshold)
                return DamageTier.Light;
            if (ratio < NormalThreshold)
                return DamageTier.Normal;
            if (ratio < HeavyThreshold)
                return DamageTier.Heavy;
            return DamageTier.Critical;
        }

        /// <summary>档位填充色（Art Bible §2.1/§2.2/§2.3 调色板）。</summary>
        public static Color32 TierColor(DamageTier tier)
        {
            switch (tier)
            {
                case DamageTier.Light: return new Color32(0xF3, 0xE9, 0xD2, 0xFF);
                case DamageTier.Normal: return new Color32(0xFF, 0xC2, 0x4B, 0xFF);
                case DamageTier.Heavy: return new Color32(0xFF, 0x7A, 0x1A, 0xFF);
                default: return new Color32(0xCC, 0x22, 0x22, 0xFF);
            }
        }

        /// <summary>描边色（Art Bible §2.5：场景叠加文字必须带深色描边）。</summary>
        public static Color32 OutlineColor => new Color32(0x2A, 0x2A, 0x2A, 0xFF);

        /// <summary>档位字号倍率（越大越醒目）。</summary>
        public static float TierScale(DamageTier tier)
        {
            switch (tier)
            {
                case DamageTier.Light: return 0.90f;
                case DamageTier.Normal: return 1.00f;
                case DamageTier.Heavy: return 1.15f;
                default: return 1.35f;
            }
        }

        /// <summary>文本内容：四舍五入到非负整数（旧实现 ≥0）。</summary>
        public static string Label(float damage)
        {
            int rounded = Mathf.RoundToInt(damage);
            if (rounded < 0)
                rounded = 0;
            return rounded.ToString();
        }

        /// <summary>归一化年龄（0..1）。</summary>
        public static float Progress(float age)
        {
            return Mathf.Clamp01(age / Lifetime);
        }

        /// <summary>尺寸倍率：出生 1.25 → 1.0 线性回落。</summary>
        public static float SizeAt(float age)
        {
            return Mathf.Lerp(SpawnScale, 1f, Progress(age));
        }

        /// <summary>竖直上浮距离（世界单位，线性）。</summary>
        public static float RiseAt(float age)
        {
            return Rise * Progress(age);
        }

        /// <summary>透明度：1 → 0 线性。</summary>
        public static float AlphaAt(float age)
        {
            return 1f - Progress(age);
        }

        /// <summary>生命周期结束判定。</summary>
        public static bool IsExpired(float age)
        {
            return age >= Lifetime;
        }
    }
}
