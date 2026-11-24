using UnityEngine;

namespace PirateCrew.Fx
{
    /// <summary>
    /// 单条伤害数字的运动状态（纯 C#，可无头测试）。
    /// **单位 = 艺术像素**（不是世界单位）：弹跳/重力/上飘全部沿用 pixelfx `ui/damage-number`
    /// 的原始像素参数，表现层（<see cref="DamageNumberSpawner"/>）落到世界时统一乘
    /// 「米每艺术像素」（rig 的 <c>UnitSize</c>，逐帧取值）——换分辨率/像素档时字号与轨迹
    /// 仍钉在同一张艺术像素格上，不随世界定标漂移。
    /// 口径 = pixelfx `ui/damage-number`：
    ///   · 出字即抛体：上抛初速 175px/s、右偏 34px/s（2/s 指数阻尼）、重力 900px/s²；
    ///   · 0.389s 落地 → 压扁 0.09s → 以 36% 速度弹起 0.14s 再落定；
    ///   · 缩放弹簧 `s = (2 + 1.4·e^(-22t)·cos(30t)) / 2`：1.7 倍起手收敛到 1.0；
    ///   · 下落快时纵向拉伸；0.84s 起上飘 6px 并线性淡出，1.05s 结束。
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

        /// <summary>淡出期上飘（ease-in），单位艺术像素。</summary>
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
    /// 伤害数字的纯 C# 规则核：pixelfx damage-number 的运动参数（艺术像素口径）与文本格式化。
    /// 字号**恒定**（创始人 2026-11-24：不按伤害分档缩放）——字身高 = 字模 7px ×
    /// <see cref="ArtPxPerFontPixel"/> = 21 艺术像素，纹理像素与艺术像素 1:1。
    /// 表现层（<see cref="DamageNumberSpawner"/>）只负责投影与 sprite 池。
    /// </summary>
    public static class DamageNumberRules
    {
        // ------------------------------------------------------------------
        // 外观
        // ------------------------------------------------------------------

        /// <summary>每个字体像素占的艺术像素数（pixelfx 用 2–3，取 3：数字字身高 7×3 = 21 艺术像素，恒定）。</summary>
        public const int ArtPxPerFontPixel = 3;

        // ------------------------------------------------------------------
        // 运动参数（pixelfx damage-number 原始像素参数，单位：艺术像素）
        // ------------------------------------------------------------------

        public const float Lifetime = 1.05f;
        public const float LaunchUpSpeed = 175f;         // px/s
        public const float LaunchSideSpeed = 34f;        // px/s
        public const float Gravity = 900f;               // px/s²
        public const float SideDrag = 2f;
        public const float BounceRetain = 0.36f;
        public const float SquashSeconds = 0.09f;
        public const float SquashX = 0.18f;
        public const float SquashY = 0.20f;
        public const float StretchSpeedThreshold = 120f; // px/s
        public const float FadeStart = 0.84f;
        public const float FadeSeconds = 0.17f;
        public const float LiftDistance = 6f;            // px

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
