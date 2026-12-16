using UnityEngine;

namespace CheckersBrawl.Visual
{
    /// <summary>出局时保留脚底接触、方向与动势，物理角色本身不再行动。</summary>
    public static class CrewExitMotion
    {
        // 着地后的第一次压缩与粒子释放；水面只走物理侧的下沉，不再二次平移。
        public const float BreakAt = .65f;
        public const float WaterSeconds = .58f;
        public const float VoidSeconds = .41f;
        public const float GateSeconds = 1.12f;
        public const float FloorMargin = .07f;

        public readonly struct Pose
        {
            public readonly float Angle, Lift, Scale;
            public Pose(float angle, float lift, float scale)
            {
                Angle = angle;
                Lift = lift;
                Scale = scale;
            }
        }

        /// <summary>
        /// 先收、再翻、触地轻弹，最后从棋子中心收进一簇队色碎光。
        /// 浮空、狭道与崖边没有着陆面时只在原来的占地内向上收，不把身体放进墙或悬在崖外。
        /// </summary>
        public static Pose Sample(float elapsed, bool hasRunway)
        {
            float t = Mathf.Max(0, elapsed);
            float turn = CrewAnimationRules.DeathFallAngle(t);
            float angle = hasRunway ? turn : 0f;
            float shrink = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(BreakAt, CrewAnimationRules.DeathTotalSeconds, t));
            float punch = Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / .16f));
            float arc = Mathf.Sin(Mathf.PI * Mathf.Clamp01((t - .06f) / .44f));
            float rebound = Mathf.Sin(Mathf.PI * Mathf.Clamp01((t - CrewAnimationRules.DeathFallSeconds) / .16f));
            float scale = (1f - .09f * punch - .18f * turn / 90f) * (1f - shrink);
            float lift = hasRunway
                ? .54f * arc + .11f * rebound + .40f * shrink
                : .88f * Mathf.SmoothStep(0, 1, Mathf.Clamp01((t - .04f) / .65f)) + .65f * shrink;
            // 旋转轴是脚底圆心，圆柱最下缘要补回半径 sin θ。接触面再留出拼缝余量。
            lift += CrewMeshLibrary.BodyBottomRadius * Mathf.Sin(angle * Mathf.Deg2Rad) * scale;
            lift += FloorMargin * Mathf.Clamp01(t / .12f);
            return new Pose(angle, lift, Mathf.Max(0f, scale));
        }
    }
}
