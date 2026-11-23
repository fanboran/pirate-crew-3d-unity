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
    /// 单条伤害数字的运动状态（纯 C#，可无头测试）。
    ///
    /// 【口径来源】dnfx-godot `05-modern-indie` 的 Stardew Valley 复刻（`Debris.cs` 帧语义）：
    ///   · 起速 5.5–6.2 px/帧（向上），重力 +0.4 px/帧²，60Hz；
    ///   · 水平初速只取 -1 / 0 / +1 px/帧；
    ///   · 碰停靠线：反弹速度 ×2/3、横速减半，最多弹 2 次；
    ///   · 停靠 24 帧（0.4s）后开始淡出（alpha −0.06/帧）；
    ///   · 离停靠线越高字越大：1–2 倍线性（72px 封顶）；
    ///   · 硬上限 240 帧（4s）。
    /// 坐标：X/Y 为相对出字点的世界偏移（Y 向上），停靠线 = Y=0。
    /// </summary>
    public struct DamageNumberMotion
    {
        public float X;
        public float Y;
        public float Vx;
        public float Vy;
        public int Bounces;
        public bool Resting;
        public float RestTime;
        public float Age;
        public float Alpha;
        public bool Expired;

        /// <summary>按种子确定性地起跳（同一次命中可复现）。</summary>
        public static DamageNumberMotion Launch(int seed)
        {
            uint h = (uint)seed * 2654435761u ^ 0x9E3779B9u;

            float t = ((h >> 8) & 0xFFFF) / 65535f;
            float vyPx = Mathf.Lerp(
                DamageNumberRules.LaunchVyMinPixels, DamageNumberRules.LaunchVyMaxPixels, t);

            int vxIndex = (int)((h >> 24) % 3u) - 1;   // -1 / 0 / +1
            float pxToWorldPerSecond = 60f * DamageNumberRules.WorldPerPixel;

            return new DamageNumberMotion
            {
                X = 0f,
                Y = 0f,
                Vx = vxIndex * DamageNumberRules.LaunchVxPixels * pxToWorldPerSecond,
                Vy = vyPx * pxToWorldPerSecond,
                Bounces = 0,
                Resting = false,
                RestTime = 0f,
                Age = 0f,
                Alpha = 1f,
                Expired = false,
            };
        }

        /// <summary>按秒步进（60Hz 帧语义连续化）。</summary>
        public void Step(float dt)
        {
            if (Expired || dt <= 0f)
                return;

            Age += dt;

            if (Resting)
            {
                RestTime += dt;
                if (RestTime >= DamageNumberRules.RestFramesBeforeFade * DamageNumberRules.FrameSeconds)
                {
                    Alpha = Mathf.Max(0f, Alpha - DamageNumberRules.FadePerFrame * (dt / DamageNumberRules.FrameSeconds));
                    if (Alpha <= 0f)
                        Expired = true;
                }
            }
            else
            {
                Vy -= DamageNumberRules.Gravity * dt;
                X += Vx * dt;
                Y += Vy * dt;

                // 碰停靠线（Y=0）：反弹或停靠。
                if (Y <= 0f && Vy < 0f)
                {
                    Y = 0f;
                    if (Bounces < DamageNumberRules.MaxBounces)
                    {
                        Vy = -Vy * DamageNumberRules.BounceKeep;
                        Vx *= 0.5f;
                        Bounces++;
                    }
                    else
                    {
                        Vx = 0f;
                        Vy = 0f;
                        Resting = true;
                    }
                }
            }

            if (Age >= DamageNumberRules.MaxLifeFrames * DamageNumberRules.FrameSeconds)
                Expired = true;
        }

        /// <summary>离停靠线越高字越大：1–2 倍（72px 封顶）。</summary>
        public float Scale
        {
            get
            {
                float heightPixels = Y / DamageNumberRules.WorldPerPixel;
                return 1f + Mathf.Clamp01(heightPixels / DamageNumberRules.DockHeightPixels);
            }
        }
    }

    /// <summary>
    /// 伤害数字的纯 C# 规则核：分档/配色、Stardew 弹跳运动参数、文本格式化。
    /// 表现层只把 <see cref="DamageNumberMotion"/> 的求值写进 SpriteRenderer。
    /// </summary>
    public static class DamageNumberRules
    {
        // ------------------------------------------------------------------
        // 外观
        // ------------------------------------------------------------------

        /// <summary>基础世界高度（档位倍率作用前）。</summary>
        public const float BaseHeight = 0.40f;

        /// <summary>像素→世界单位换算（640×360 基准画面）。</summary>
        public const float WorldPerPixel = 0.04f;

        /// <summary>贴图里每个字形像素放大的纹理像素数（Stardew bounce 用 2×）。</summary>
        public const int PixelsPerGlyphPixel = 2;

        /// <summary>描边厚度（字形像素）。</summary>
        public const int GlyphOutline = 1;

        public const float LightThreshold = 0.15f;
        public const float NormalThreshold = 0.35f;
        public const float HeavyThreshold = 0.60f;

        // ------------------------------------------------------------------
        // Stardew 弹跳参数（60Hz 帧语义，px/帧口径直译）
        // ------------------------------------------------------------------

        public const float FrameSeconds = 1f / 60f;
        public const float LaunchVyMinPixels = 5.5f;
        public const float LaunchVyMaxPixels = 6.2f;
        public const float GravityPixelsPerFrame2 = 0.4f;
        public const float LaunchVxPixels = 1f;
        public const float BounceKeep = 2f / 3f;
        public const int MaxBounces = 2;
        public const float DockHeightPixels = 72f;
        public const int RestFramesBeforeFade = 24;
        public const float FadePerFrame = 0.06f;
        public const int MaxLifeFrames = 240;

        /// <summary>重力（世界单位/秒²）：0.4 px/帧² × 60² × 0.04。</summary>
        public static float Gravity => GravityPixelsPerFrame2 * 60f * 60f * WorldPerPixel;

        // ------------------------------------------------------------------
        // 分档
        // ------------------------------------------------------------------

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

        /// <summary>描边色：Stardew 复刻的 tint_outline（0.1,0.1,0.14,0.85）。</summary>
        public static Color32 OutlineColor => new Color32(0x1A, 0x1A, 0x24, 0xD9);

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

        public static string Label(float damage)
        {
            int rounded = Mathf.RoundToInt(damage);
            if (rounded < 0)
                rounded = 0;
            return rounded.ToString();
        }

        /// <summary>创建一个按种子起跳的运动状态。</summary>
        public static DamageNumberMotion Launch(int seed)
        {
            return DamageNumberMotion.Launch(seed);
        }
    }
}
