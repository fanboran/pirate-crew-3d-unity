using UnityEngine;

namespace CheckersBrawl.Battle
{
    /// <summary>
    /// 落点选择式瞄准的**弹道反解**（纯 C#，无头可测）。
    ///
    /// 【解决什么】玩家把鼠标指到地面某点，程序要给出「以固定初速抛出去、正好落在那一点」的
    /// 初速向量。给定初速 v 与重力 g，落点方程对仰角 θ 是二次式：
    /// <c>tanθ = (v² ± √(v⁴ − g(g·d² + 2h·v²))) / (g·d)</c>，
    /// 取减号 = 低伸弧（同一点两解时选手感更直接的平抛）。
    ///
    /// 【超距】判别式为负 = 该速度打不到。调用方用 <see cref="ClampToReachable"/> 沿
    /// 起点→落点线段二分出最远可达点，HUD 据此把准星变红；不会出现「点了却原地不动」。
    ///
    /// 【与拖拽模式的关系】本类只服务落点模式；拖拽模式仍走
    /// <see cref="StandardThrowRules.Advance"/> 的三参数。两种模式最后都汇到同一个
    /// <see cref="StandardThrowRules.LaunchVelocity"/> 口径之外的实弹入口（见交互控制器）。
    /// </summary>
    public static class BallisticAimRules
    {
        /// <summary>水平距离小于此值按「正上方/正下方」处理，避免 d 作分母。</summary>
        public const float VerticalEpsilon = 0.05f;

        /// <summary>
        /// 固定初速反解：能否正中 <paramref name="target"/>。
        /// <paramref name="gravityY"/> 为负值（与 <see cref="StandardThrowRules.LaunchGravityY"/> 同号）。
        /// </summary>
        public static bool TrySolveVelocity(
            Vector3 origin, Vector3 target, float speed, float gravityY, out Vector3 velocity)
        {
            velocity = Vector3.zero;
            speed = Mathf.Max(0.01f, speed);
            float gravity = Mathf.Max(1e-4f, -gravityY);

            Vector3 delta = target - origin;
            float horizontal = new Vector2(delta.x, delta.z).magnitude;

            if (horizontal < VerticalEpsilon)
            {
                // 正上方/正下方：只能竖直抛。上升高度不超过 v²/2g 才算可达。
                float maxRise = speed * speed / (2f * gravity);
                if (delta.y > maxRise || delta.y < -maxRise)
                    return false;
                velocity = Vector3.up * speed;
                return true;
            }

            float v2 = speed * speed;
            float discriminant = v2 * v2 - gravity * (gravity * horizontal * horizontal + 2f * delta.y * v2);
            if (discriminant < 0f)
                return false;

            float tan = (v2 - Mathf.Sqrt(discriminant)) / (gravity * horizontal);
            float cos = 1f / Mathf.Sqrt(1f + tan * tan);
            float sin = tan * cos;

            Vector3 flatDirection = new Vector3(delta.x, 0f, delta.z) / horizontal;
            velocity = flatDirection * (speed * cos) + Vector3.up * (speed * sin);
            return true;
        }

        /// <summary>
        /// 沿起点→落点线段找最远可达点（超距时的兜底）。可达则原样返回，<paramref name="clamped"/>=false。
        /// </summary>
        public static Vector3 ClampToReachable(
            Vector3 origin, Vector3 target, float speed, float gravityY, out bool clamped)
        {
            if (TrySolveVelocity(origin, target, speed, gravityY, out _))
            {
                clamped = false;
                return target;
            }

            clamped = true;
            Vector3 delta = target - origin;
            float low = 0f;
            float high = 1f;
            // 24 次二分：1 像素级精度绰绰有余，纯浮点、无分配。
            for (int i = 0; i < 24; i++)
            {
                float mid = (low + high) * 0.5f;
                if (TrySolveVelocity(origin, origin + delta * mid, speed, gravityY, out _))
                    low = mid;
                else
                    high = mid;
            }

            // low 可能仍是 0（连最小距离都解不出）：给一个安全的近点，调用方据 clamped 提示。
            return origin + delta * Mathf.Max(low, 0.02f);
        }

        /// <summary>
        /// 初速 → 拖拽模式的三参数（HUD 读数用）：方位角、仰角、力度。
        /// 力度按 <see cref="StandardThrowRules.MaxLaunchSpeed"/> 归一；跳跃可能 &lt; 1。
        /// </summary>
        public static ThrowParams ToThrowParams(Vector3 velocity)
        {
            float speed = velocity.magnitude;
            if (speed < 1e-4f)
            {
                return new ThrowParams(0f, StandardThrowRules.DefaultElevationDegrees, StandardThrowRules.MinPower);
            }

            float yaw = Mathf.Atan2(velocity.x, velocity.z) * Mathf.Rad2Deg;
            float elevation = Mathf.Asin(Mathf.Clamp(velocity.y / speed, -1f, 1f)) * Mathf.Rad2Deg;
            float power = Mathf.Clamp(speed / StandardThrowRules.MaxLaunchSpeed,
                StandardThrowRules.MinPower, StandardThrowRules.MaxPower);
            return new ThrowParams(yaw, elevation, power);
        }

        /// <summary>按初速积分到 <paramref name="time"/> 秒后的位置（测试/落点校验用）。</summary>
        public static Vector3 PredictPosition(Vector3 origin, Vector3 velocity, float gravityY, float time)
        {
            return origin + velocity * time + new Vector3(0f, 0.5f * gravityY * time * time, 0f);
        }
    }
}
