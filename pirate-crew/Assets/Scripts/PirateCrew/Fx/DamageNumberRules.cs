using UnityEngine;

namespace PirateCrew.Fx
{
    /// <summary>
    /// 伤害数字分档：按「本次伤害 / 最大生命」的占比切四档（只影响字号倍率；
    /// 配色统一走 pixelfx damage-number 的红色渐变）。
    /// </summary>
    public enum DamageTier
    {
        Light = 0,
        Normal = 1,
        Heavy = 2,
        Critical = 3,
    }

    /// <summary>
    /// 单条伤害数字的运动状态（纯 C#，可无头测试）。口径 = pixelfx `ui/damage-number`：
    ///   · 出字即抛体：上抛初速 175px/s、右偏 34px/s（2/s 指数阻尼）、重力 900px/s²（px→世界 0.04）；
    ///   · 0.389s 落地 → 压扁 0.09s → 以 36% 速度弹起 0.14s 再落定；
    ///   · 缩放弹簧 `s = (2 + 1.4·e^(-22t)·cos(30t)) / 2`：1.7 倍起手收敛到 1.0；
    ///   · 下落快时纵向拉伸；0.84s 起上飘 0.24 世界单位并线性淡出，1.05s 结束。
    /// </summary>
    public struct DamageNumberMotion
    {
        public float X;
        public float Y;
        public float Vx;
        public float Vy;
        public float Age;
        public float Squash;
        public int Hops;
        public bool Resting;

        public static DamageNumberMotion Launch(int seed)
        {
            // 方向只做轻微确定性差异；主运动与 demo 一致（右偏、上抛）。
            uint h = (uint)seed * 2654435761u;
            float side = ((h >> 16) & 1u) == 0u ? 1f : -1f;
            return new DamageNumberMotion
            {
                X = 0f,
                Y = 0f,
                Vx = DamageNumberRules.LaunchSideSpeed * side,
                Vy = DamageNumberRules.LaunchUpSpeed,
                Age = 0f,
                Squash = 0f,
                Hops = 0,
                Resting = false,
            };
        }

        public void Step(float dt)
        {
            if (dt <= 0f)
                return;

            Age += dt;

            if (!Resting)
            {
                Vy -= DamageNumberRules.Gravity * dt;
                Vx -= Vx * DamageNumberRules.SideDrag * dt;
                X += Vx * dt;
                Y += Vy * dt;

                if (Y <= 0f && Vy < 0f)
                {
                    Y = 0f;
                    Squash = 1f;
                    if (Hops == 0)
                    {
                        Hops = 1;
                        Vy = -Vy * DamageNumberRules.BounceRetain;
                    }
                    else
                    {
                        Resting = true;
                        Vy = 0f;
                        Vx = 0f;
                    }
                }
            }

            if (Squash > 0f)
                Squash = Mathf.Max(0f, Squash - dt / DamageNumberRules.SquashSeconds);
        }

        /// <summary>弹簧缩放（1.7 → 1.0）。</summary>
        public float Scale
        {
            get
            {
                float s = 2f + 1.4f * Mathf.Exp(-22f * Age) * Mathf.Cos(30f * Age);
                return s * 0.5f;
            }
        }

        /// <summary>横向缩放（压扁/拉伸形变）。</summary>
        public float ScaleX
        {
            get
            {
                float s = Scale;
                if (Squash > 0f)
                    return s * (1f + DamageNumberRules.SquashX * Squash);
                if (Vy < -DamageNumberRules.StretchSpeedThreshold)
                    return s * 0.92f;
                return s;
            }
        }

        /// <summary>纵向缩放（压扁/拉伸形变）。</summary>
        public float ScaleY
        {
            get
            {
                float s = Scale;
                if (Squash > 0f)
                    return s * (1f - DamageNumberRules.SquashY * Squash);
                if (Vy < -DamageNumberRules.StretchSpeedThreshold)
                    return s * 1.10f;
                return s;
            }
        }

        /// <summary>淡出期上飘（ease-in）。</summary>
        public float Lift
        {
            get
            {
                if (Age <= DamageNumberRules.FadeStart)
                    return 0f;
                float u = Mathf.Clamp01((Age - DamageNumberRules.FadeStart) / DamageNumberRules.FadeSeconds);
                return DamageNumberRules.LiftDistance * u * u;
            }
        }

        public float Alpha
        {
            get
            {
                if (Age <= DamageNumberRules.FadeStart)
                    return 1f;
                return 1f - Mathf.Clamp01((Age - DamageNumberRules.FadeStart) / DamageNumberRules.FadeSeconds);
            }
        }

        public bool Expired => Age >= DamageNumberRules.Lifetime;
    }

    /// <summary>
    /// 伤害数字的纯 C# 规则核：分档/字号、pixelfx damage-number 运动参数、文本格式化。
    /// 表现层（<see cref="DamageNumberSpawner"/>）只负责投影与 sprite 池。
    /// </summary>
    public static class DamageNumberRules
    {
        // ------------------------------------------------------------------
        // 外观
        // ------------------------------------------------------------------

        /// <summary>基础世界高度（档位倍率作用前）。</summary>
        public const float BaseHeight = 1.40f;

        /// <summary>像素→世界单位换算（640×360 基准画面）。</summary>
        public const float WorldPerPixel = 0.04f;

        /// <summary>美术渲染的字形像素放大倍数（pixelfx damage-number 用 2）。</summary>
        public const int ArtScale = 2;

        public const float LightThreshold = 0.15f;
        public const float NormalThreshold = 0.35f;
        public const float HeavyThreshold = 0.60f;

        // ------------------------------------------------------------------
        // 运动参数（pixelfx damage-number 直译，px→世界 0.04）
        // ------------------------------------------------------------------

        public const float Lifetime = 1.05f;
        public const float LaunchUpSpeed = 7.0f;       // 175px/s × 0.04
        public const float LaunchSideSpeed = 1.36f;    // 34px/s × 0.04
        public const float Gravity = 36f;              // 900px/s² × 0.04
        public const float SideDrag = 2f;
        public const float BounceRetain = 0.36f;
        public const float SquashSeconds = 0.09f;
        public const float SquashX = 0.18f;
        public const float SquashY = 0.20f;
        public const float StretchSpeedThreshold = 4.8f; // 120px/s × 0.04
        public const float FadeStart = 0.84f;
        public const float FadeSeconds = 0.17f;
        public const float LiftDistance = 0.24f;       // 6px × 0.04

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

        /// <summary>档位倍率（字号）：0.90 / 1.00 / 1.15 / 1.35。</summary>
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

        public static DamageNumberMotion Launch(int seed)
        {
            return DamageNumberMotion.Launch(seed);
        }
    }
}
