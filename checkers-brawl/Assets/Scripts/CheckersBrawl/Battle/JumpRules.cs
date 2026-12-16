using UnityEngine;

namespace CheckersBrawl.Battle
{
    /// <summary>
    /// 「跳跃」（抛自己）的**米制手感规则**（纯 C#，无头可测）。
    ///
    /// 【为什么单独一份】跳跃与武器抛掷共用抛物线，但玩法约束不同：武器射程是武器数值，
    /// 跳跃射程是角色位移能力。旧实现让跳跃直接吃 <see cref="StandardThrowRules.MaxLaunchSpeed"/>
    /// 的 30 m 包络，等于半张地图传送；本类把跳跃的距离/滞空独立出来，武器仍用标准投掷。
    ///
    /// 【手感口径（创始人裁决）】最大水平距离 12 m；滞空随距离从 0.45 s 增到 0.8 s；
    /// 满距弧顶约 2.4 m。落点选择式下点哪落哪，超过 12 m 夹到最大射程（HUD 用红准星提示）。
    ///
    /// 【数值性质】重力仍取 <see cref="StandardThrowRules.LaunchGravityY"/>（全工程唯一真源），
    /// 本类只决定初速大小与方向；预览与实弹共用 <see cref="LaunchVelocity"/>。
    /// </summary>
    public static class JumpRules
    {
        /// <summary>每次写入一个真实物理步末的棋子中心，准星取脚下支撑而非首次撞墙处。</summary>
        public static bool PredictLanding(BattlePhysicsWorld world, Vector3 origin, Vector3 velocity,
            Vector3 halfExtents, int crewId, Vector3[] samples, out int count, out BallisticHit landing,
            out float seconds, out bool blocked)
        {
            count = 0;
            seconds = 0f;
            blocked = false;
            landing = BallisticHit.None;
            if (world == null || samples == null) return false;

            Vector3 position = origin;
            int limit = Mathf.Min(samples.Length, StandardThrowRules.PreviewMaxSteps);
            while (count < limit)
            {
                var contacts = CrewPhysicsRules.SimulateStep(world, ref position, ref velocity,
                    halfExtents, LevelGeometry.FrameSeconds, crewId, out bool grounded,
                    out bool water, out bool outside, jumping: true);
                samples[count++] = position;
                seconds = count * LevelGeometry.FrameSeconds;
                blocked |= contacts.FirstBlock.Kind != BallisticHitKind.None;
                if (water || outside)
                {
                    var kind = water ? BallisticHitKind.Water : BallisticHitKind.OutOfBounds;
                    landing = new BallisticHit(kind, 1f, position, position, Vector3.up);
                    return true;
                }
                if (!grounded) continue;
                var support = contacts.Support;
                Vector3 foot = position - Vector3.up * halfExtents.y;
                landing = new BallisticHit(support.Kind, 1f, position, foot, support.Normal, support.ObstacleId);
                return true;
            }
            return false;
        }

        /// <summary>最大水平位移（米）。</summary>
        public const float MaxHorizontalDistance = 12f;

        /// <summary>最短滞空（秒；近距离小跳）。</summary>
        public const float MinFlightTime = 0.45f;

        /// <summary>最长滞空（秒；满距大跳）。</summary>
        public const float MaxFlightTime = 0.8f;

        /// <summary>
        /// 满距跳跃的初速模长（m/s）：12 m / 0.8 s 的水平分量 15 + 反解竖直分量 12 →
        /// √(15²+12²)。拖拽模式用它把力度映射到同一射程包络。
        /// </summary>
        public const float MaxLaunchSpeed = 19.20937f;

        /// <summary>拖拽模式的最低初速（m/s）：力度 0 也给一个可读的小跳，不产生零向量。</summary>
        public const float MinLaunchSpeed = 3f;

        /// <summary>
        /// 拖拽模式的跳跃初速：方向仍按方位/仰角，力度映射到 [Min, Max] 初速。
        /// 这样切回旧瞄准方式时跳跃也不会再回到 30 m 的旧包络。
        /// </summary>
        public static Vector3 DragLaunchVelocity(float yawDegrees, float elevationDegrees, float power)
        {
            float speed = Mathf.Lerp(MinLaunchSpeed, MaxLaunchSpeed, Mathf.Clamp01(power));
            return StandardThrowRules.LaunchDirection(yawDegrees, elevationDegrees) * speed;
        }

        /// <summary>滞空按水平距离在 [Min, Max] 间插值（距离越远弧越高、飞得越久）。</summary>
        public static float FlightTimeForDistance(float horizontalDistance)
        {
            float t = Mathf.Clamp01(horizontalDistance / MaxHorizontalDistance);
            return Mathf.Lerp(MinFlightTime, MaxFlightTime, t);
        }

        /// <summary>
        /// 把落点夹进最大水平射程：只缩 XZ，Y 保持调用方给的地表高度。
        /// <paramref name="clamped"/> = 是否发生了夹取（HUD 用它把准星变红）。
        /// </summary>
        public static Vector3 ClampTarget(Vector3 origin, Vector3 target, out bool clamped)
        {
            Vector3 delta = target - origin;
            delta.y = 0f;
            float distance = delta.magnitude;
            if (distance <= MaxHorizontalDistance || distance <= 1e-4f)
            {
                clamped = false;
                return target;
            }

            clamped = true;
            float scale = MaxHorizontalDistance / distance;
            return new Vector3(
                origin.x + delta.x * scale,
                target.y,
                origin.z + delta.z * scale);
        }

        /// <summary>向低处跳跃时的最小向上起跳初速（m/s），保证高台向低处起跳仍先离地成弧而非原地砸向脚底平台。</summary>
        public const float MinDownwardJumpUpVelocity = 6f;

        /// <summary>
        /// 从起点到落点的初速：按水平距离取滞空，反解 vy = (Δy − ½gt²)/t；
        /// 若目标明显更低导致 vy 过小或向下，则固定向上初速为 <see cref="MinDownwardJumpUpVelocity"/>
        /// 并重解落到目标高度所需的真实滞空时间，使角色先起跳离台再精确落到低台面。
        /// </summary>
        public static Vector3 LaunchVelocity(Vector3 origin, Vector3 target)
        {
            Vector3 delta = target - origin;
            float horizontalDistance = new Vector2(delta.x, delta.z).magnitude;
            float flightTime = Mathf.Max(1e-3f, FlightTimeForDistance(horizontalDistance));

            float gravityY = StandardThrowRules.LaunchGravityY;
            float vy = (delta.y - 0.5f * gravityY * flightTime * flightTime) / flightTime;
            if (vy < MinDownwardJumpUpVelocity)
            {
                vy = MinDownwardJumpUpVelocity;
                float gAbs = Mathf.Max(1e-4f, -gravityY);
                float disc = vy * vy - 2f * gAbs * delta.y;
                if (disc >= 0f)
                    flightTime = Mathf.Max(1e-3f, (vy + Mathf.Sqrt(disc)) / gAbs);
            }
            return new Vector3(delta.x / flightTime, vy, delta.z / flightTime);
        }

        /// <summary>按初速积分到 <paramref name="time"/> 秒后的位置（测试/预览用）。</summary>
        public static Vector3 PredictPosition(Vector3 origin, Vector3 velocity, float time)
        {
            float g = StandardThrowRules.LaunchGravityY;
            return origin + velocity * time + new Vector3(0f, 0.5f * g * time * time, 0f);
        }
    }
}
