using UnityEngine;

namespace CheckersBrawl.Battle
{
    /// <summary>
    /// 3D 投掷物抛物线采样（纯 C#，可在无头验证台断言）。
    ///
    /// 【为什么要有这个类】
    ///   3D 化之后，2D 的"平面内受重力"变成"XZ 水平面内**匀速** + Y 方向受重力"：
    ///   重力与水平面正交，所以水平分量没有加速度，竖直分量才有。
    ///   若拿 2D 平面积分画预览就会与实弹分叉——这正是"预览 ≠ 实弹"的病根。
    ///
    /// 【与实弹严格同源】
    ///   实弹走 PhysX：<c>v += g·dt; p += v·dt</c>（半隐式欧拉，dt = <see cref="LevelGeometry.FrameSeconds"/>）。
    ///   本类用**同一套离散格式**；初速与重力由调用方传入（<see cref="StandardThrowRules"/> 单源，
    ///   米制下没有 weight/Flash px 分流），故逐步严格一致：
    ///   预览线上第 i 个采样点 = 实弹第 i 个物理步的位置。
    ///
    /// 【谁在用】<see cref="TrajectoryPreview"/>（玩家预览，落点终止采样）；
    ///   实弹生成与预览共用同一初速向量（调用方保证），本类是唯一积分器。
    /// </summary>
    public static class ThrowTrajectory
    {
        /// <summary>
        /// 半隐式欧拉逐步积分，写入 <paramref name="buffer"/>（长度需 &gt;= <paramref name="steps"/>）。
        /// 采样点**不含**起点：第 i 个元素 = 第 i+1 步结束时的位置。
        /// </summary>
        public static void Predict(
            Vector3 origin, Vector3 initialVelocity, float gravityY,
            Vector3[] buffer, int steps, float stepSeconds = LevelGeometry.FrameSeconds)
        {
            Vector3 v = initialVelocity;
            Vector3 p = origin;

            for (int i = 0; i < steps && i < buffer.Length; i++)
            {
                // 与 PhysX 相同的半隐式欧拉：先更新速度，再用新速度更新位置。
                v.y += gravityY * stepSeconds;
                p += v * stepSeconds;
                buffer[i] = p;
            }
        }

        /// <summary>
        /// **落点终止采样**（预览重做，投掷行为契约 #9）：半隐式欧拉积分到首次穿地——
        /// 跨越地表的那一步按 y 线性插值出恰好落在地面上的终点，
        /// 因此写入的全部采样点 **y ≥ 当地地表**（不入地），末点即预测落点。
        ///
        /// 【地表高度】（掉血未生效 ③a）默认 <paramref name="groundY"/> 是平地口径；
        /// 传入 <paramref name="groundSampler"/> 后每一步按世界 XZ 查**真实地表**，
        /// 抬升岛面/云场/水格（<see cref="HeightfieldGrid.SurfaceWorldYAtWorld"/> 对水格
        /// 返回 <see cref="HeightfieldGrid.WaterVoidY"/>）都能落到正确高度——预览落点不会
        /// 与实弹（PhysX 真实地形碰撞）分叉。采样器作为参数注入，本方法仍是纯函数。
        ///
        /// 步数上限 <paramref name="maxSteps"/> 兜底（默认
        /// <see cref="StandardThrowRules.PreviewMaxSteps"/> = 300 步 = 12 s）；
        /// 到上限仍未穿地（如极限平射出图）返回 <c>false</c> 且不写终点。
        /// </summary>
        /// <param name="groundSampler">世界 (x, z) → 地表世界 Y；null = 用 <paramref name="groundY"/> 平地口径。</param>
        /// <returns>写入 <paramref name="buffer"/> 的采样数；out 参数为预测落点（无则 zero）。</returns>
        public static bool TryPredictUntilImpact(
            Vector3 origin, Vector3 initialVelocity, float gravityY,
            Vector3[] buffer, out int count, out Vector3 impact,
            float groundY = LevelGeometry.GroundTopY,
            int maxSteps = StandardThrowRules.PreviewMaxSteps,
            float stepSeconds = LevelGeometry.FrameSeconds,
            System.Func<float, float, float> groundSampler = null)
        {
            Vector3 v = initialVelocity;
            Vector3 p = origin;
            count = 0;
            impact = Vector3.zero;

            int limit = Mathf.Min(maxSteps, buffer.Length);
            for (int i = 0; i < limit; i++)
            {
                // 与 PhysX 相同的半隐式欧拉：先更新速度，再用新速度更新位置。
                v.y += gravityY * stepSeconds;
                Vector3 next = p + v * stepSeconds;

                float surfaceY = groundSampler != null ? groundSampler(next.x, next.z) : groundY;
                if (next.y <= surfaceY)
                {
                    // 从上方穿入 → 按 y 线性插值收在地表；横向撞上更高台阶/崖面时
                    // p.y 可能已低于新格地表，t 夹到 0 退回最后一个合法采样点，保证不入地。
                    float span = p.y - next.y;
                    float t = span > 1e-6f ? Mathf.Clamp01((p.y - surfaceY) / span) : 0f;
                    impact = Vector3.Lerp(p, next, t);
                    buffer[count++] = impact;
                    return true;
                }

                buffer[count++] = next;
                p = next;
            }

            return false;
        }

        /// <summary>
        /// **物理确定性轨迹仿真**（新版统一主入口）：
        /// 使用 <see cref="BattlePhysicsWorld.SimulateStep"/> 逐帧积分（固定 25 Hz 步长），
        /// 同步考虑弹体碰撞半尺寸、高台侧壁、存活单位与放置物；与实弹飞行逐帧等价。
        /// </summary>
        public static bool Simulate(
            BattlePhysicsWorld world,
            Vector3 origin,
            Vector3 initialVelocity,
            Vector3 halfExtents,
            float gravityY,
            bool stopOnContact,
            float friction,
            float bounce,
            int maxBounces,
            int ignoreObstacleId,
            Vector3[] buffer,
            out int count,
            out BallisticHit finalHit,
            out float flightSeconds,
            int maxSteps = StandardThrowRules.PreviewMaxSteps,
            float stepSeconds = LevelGeometry.FrameSeconds,
            float horizontalDragPerStep = 1f,
            float maxFallSpeed = 0f)
        {
            count = 0;
            finalHit = BallisticHit.None;
            flightSeconds = 0f;

            if (buffer == null || buffer.Length == 0)
                return false;

            if (world == null)
            {
                bool landed = TryPredictUntilImpact(
                    origin, initialVelocity, gravityY, buffer, out count, out Vector3 flatImpact,
                    LevelGeometry.GroundTopY, maxSteps, stepSeconds);
                if (landed)
                {
                    finalHit = new BallisticHit(
                        BallisticHitKind.Floor, 1f, flatImpact, flatImpact, Vector3.up);
                    flightSeconds = count * stepSeconds;
                }
                return landed;
            }

            Vector3 pos = origin;
            Vector3 vel = initialVelocity;
            int bounces = 0;
            int limit = Mathf.Min(maxSteps, buffer.Length);

            for (int i = 0; i < limit; i++)
            {
                if (horizontalDragPerStep < 1f)
                {
                    vel.x *= horizontalDragPerStep;
                    vel.z *= horizontalDragPerStep;
                }
                if (maxFallSpeed > 0f && vel.y < -maxFallSpeed)
                    vel.y = -maxFallSpeed;

                bool hitThisStep = world.SimulateStep(
                    ref pos, ref vel, halfExtents, gravityY, stepSeconds,
                    ignoreObstacleId, stopOnContact, friction, bounce, out BallisticHit hit);

                buffer[count++] = pos;
                flightSeconds = (i + 1) * stepSeconds;

                if (!hitThisStep)
                    continue;

                if (stopOnContact
                    || hit.Kind == BallisticHitKind.Water
                    || hit.Kind == BallisticHitKind.OutOfBounds)
                {
                    finalHit = hit;
                    return true;
                }

                // 弹跳类武器（如香蕉/炸药/地雷）：记录首次显著撞击或静止终止
                if (finalHit.Kind == BallisticHitKind.None)
                    finalHit = hit;

                bounces++;
                WeaponProjectile.FlashRestComponents(vel, out float fvx, out float fvy);
                bool atRest = vel.sqrMagnitude < 0.04f
                    || (Mathf.Abs(fvx) < 0.05f && Mathf.Abs(fvy) < 0.2f && hit.Kind == BallisticHitKind.Floor);
                if (atRest || (maxBounces > 0 && bounces >= maxBounces))
                {
                    finalHit = new BallisticHit(
                        hit.Kind, hit.TimeFraction, pos, hit.SurfacePoint, hit.Normal, hit.ObstacleId);
                    return true;
                }
            }

            return finalHit.Kind != BallisticHitKind.None;
        }
    }
}

