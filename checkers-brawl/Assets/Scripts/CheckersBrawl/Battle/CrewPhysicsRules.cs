using System;
using UnityEngine;

namespace CheckersBrawl.Battle
{
    /// <summary>
    /// 角色确定性物理步进与边界检查规则（纯 C#，与 <see cref="BattlePhysicsWorld"/> 同源，可无头测试）。
    ///
    /// 【为什么存在】
    ///   弹体与投掷预览均走 <see cref="BattlePhysicsWorld"/>；角色若留在 PhysX 动态刚体轨道，
    ///   既会在台阶边缘与预测产生微差，又会被场景装饰物理件推挤。本类把角色单步重力积分、
    ///   地面线性摩擦、落地反弹、水面与地图出界判定统一收敛到 <see cref="BattlePhysicsWorld"/>。
    /// </summary>
    public static class CrewPhysicsRules
    {
        /// <summary>静止贴地探测深度（米）：下方该距离内有支撑且速度近零时保持静止不飘移。</summary>
        public const float GroundProbeDepth = 0.03f;

        /// <summary>静止贴地探测起点的抬升量（米）：避开盒扫从接触面起步被 PhysX 判成初始重叠而漏检。</summary>
        public const float GroundProbeLift = 0.01f;

        /// <summary>出界宽松边距（米），与 <see cref="WeaponProjectile"/> 保持一致。</summary>
        public const float DefaultOutOfBoundsMargin = 4f;

        /// <summary>视为静止的速度平方阈值（m²/s²）。</summary>
        const float SleepSpeedSqr = 1e-4f;

        /// <summary>
        /// 角色确定性物理单步：
        ///   1. 若近静止且脚下紧贴地面/障碍，保持贴地静止并返回 <paramref name="grounded"/> = true；
        ///   2. 否则沿 <see cref="StandardThrowRules.LaunchGravityY"/> 走 <see cref="BattlePhysicsWorld.SimulateStep"/>；
        ///   3. 接地时按 <see cref="RollRules.GroundSpeedAfterFriction"/> 衰减水平速度；
        ///   4. 输出水面命中与出界判定。
        /// </summary>
        public static void SimulateStep(
            BattlePhysicsWorld world,
            ref Vector3 position,
            ref Vector3 velocity,
            Vector3 halfExtents,
            float dt,
            int selfCrewId,
            out bool grounded,
            out bool hitWater,
            out bool outOfBounds)
        {
            grounded = false;
            hitWater = false;
            outOfBounds = false;

            if (world == null || dt <= 0f)
                return;

            // 近静止且下方紧贴支撑面：跳过微小重力抖动，保持贴地静止。
            if (velocity.sqrMagnitude <= SleepSpeedSqr
                && HasGroundSupport(world, position, halfExtents, selfCrewId))
            {
                velocity = Vector3.zero;
                grounded = true;
                CheckBounds(world, position, out hitWater, out outOfBounds);
                return;
            }

            float preVy = velocity.y;
            bool hitNow = world.SimulateStep(
                ref position,
                ref velocity,
                halfExtents,
                StandardThrowRules.LaunchGravityY,
                dt,
                selfCrewId,
                stopOnContact: false,
                friction: 0f,
                bounce: RollRules.LandBounceFactor,
                out BallisticHit hit);

            if (hitNow)
            {
                if (hit.Kind == BallisticHitKind.Water)
                {
                    hitWater = true;
                    return;
                }
                if (hit.Kind == BallisticHitKind.OutOfBounds)
                {
                    outOfBounds = true;
                    velocity = Vector3.zero;
                    return;
                }
                if (hit.Kind == BallisticHitKind.Floor
                    || (hit.Kind == BallisticHitKind.Obstacle && hit.Normal.y >= 0.5f))
                {
                    grounded = true;
                    // 对齐 RollRules 落地反弹阈值与地面线性摩擦。
                    if (preVy < -1e-4f)
                    {
                        float bounceUp = RollRules.LandBounceUpSpeed(-preVy);
                        velocity.y = bounceUp;
                    }
                    else if (Mathf.Abs(velocity.y) < RollRules.MinBounceUpSpeed)
                    {
                        velocity.y = 0f;
                    }

                    Vector3 flat = new Vector3(velocity.x, 0f, velocity.z);
                    float horizontalSpeed = flat.magnitude;
                    if (horizontalSpeed > 1e-6f)
                    {
                        float after = RollRules.GroundSpeedAfterFriction(horizontalSpeed, dt);
                        float ratio = after / horizontalSpeed;
                        velocity.x *= ratio;
                        velocity.z *= ratio;
                    }
                }
            }

            if (!grounded && Mathf.Abs(velocity.y) < RollRules.MinBounceUpSpeed
                && HasGroundSupport(world, position, halfExtents, selfCrewId))
            {
                grounded = true;
                velocity.y = 0f;
            }

            CheckBounds(world, position, out bool waterByPos, out bool oobByPos);
            hitWater |= waterByPos;
            outOfBounds |= oobByPos;
            if (outOfBounds)
                velocity = Vector3.zero;
        }

        /// <summary>
        /// 检测脚下极短距离内是否存在地形或非自身障碍支撑。
        /// 探测起点先抬高 <see cref="GroundProbeLift"/>：贴地静止时碰撞体底面与地表重合，
        /// PhysX BoxCast 从接触面起步可能把起始接触判成重叠而返回 false（高个子碰撞体浮点误差下必现），
        /// 先抬一点再向下扫，才能稳定命中脚下的地面。
        /// </summary>
        public static bool HasGroundSupport(
            BattlePhysicsWorld world, Vector3 position, Vector3 halfExtents, int selfCrewId)
        {
            if (world == null)
                return false;

            Vector3 probeStart = position + Vector3.up * GroundProbeLift;
            Vector3 probeEnd = position + Vector3.down * GroundProbeDepth;
            if (!world.SweepStep(probeStart, probeEnd, halfExtents, selfCrewId, out BallisticHit hit))
                return false;

            return hit.Kind == BallisticHitKind.Floor
                || (hit.Kind == BallisticHitKind.Obstacle && hit.Normal.y >= 0.5f);
        }

        /// <summary>判定角色坐标是否落水或超出地图边界。</summary>
        public static void CheckBounds(
            BattlePhysicsWorld world, Vector3 position, out bool hitWater, out bool outOfBounds,
            float margin = DefaultOutOfBoundsMargin)
        {
            hitWater = LevelGeometry.IsBelowWater(position.y, world.WaterWorldY);
            outOfBounds = IsOutOfBounds(position, world.WorldWidth, world.WorldDepth, world.WaterWorldY, margin);
        }

        /// <summary>纯坐标边界判定（宽深有效时检查 XZ 范围，并兜底检查水面下深渊）。</summary>
        public static bool IsOutOfBounds(
            Vector3 position, float worldWidth, float worldDepth, float waterWorldY,
            float margin = DefaultOutOfBoundsMargin)
        {
            if (position.y < waterWorldY - margin)
                return true;

            if (worldWidth > 0f && worldDepth > 0f)
            {
                if (position.x < -margin || position.x > worldWidth + margin
                    || position.z < -margin || position.z > worldDepth + margin)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
