using CheckersBrawl.Combat;
using UnityEngine;

namespace CheckersBrawl.Battle
{
    /// <summary>棋子独立积分与接触响应。地形和障碍几何由 BattlePhysicsWorld 统一查询。</summary>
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

        /// <summary>同一步可以先碰墙再落地，路径受阻与最终支撑分别记录。</summary>
        public readonly struct StepContacts
        {
            public readonly BallisticHit FirstBlock;
            public readonly BallisticHit Support;

            internal StepContacts(BallisticHit firstBlock, BallisticHit support)
            {
                FirstBlock = firstBlock;
                Support = support;
            }
        }

        /// <summary>每步积分一次重力，按剩余时间处理接触，最终支撑决定是否停稳。</summary>
        public static StepContacts SimulateStep(
            BattlePhysicsWorld world,
            ref Vector3 position,
            ref Vector3 velocity,
            Vector3 halfExtents,
            float dt,
            int selfCrewId,
            out bool grounded,
            out bool hitWater,
            out bool outOfBounds,
            bool jumping = false)
        {
            grounded = false;
            hitWater = false;
            outOfBounds = false;

            if (world == null || dt <= 0f)
                return default;
            var firstBlock = BallisticHit.None;
            var support = BallisticHit.None;

            // 近静止且下方紧贴支撑面：跳过微小重力抖动，保持贴地静止。
            if (velocity.sqrMagnitude <= SleepSpeedSqr
                && TrySupport(world, position, halfExtents, selfCrewId, out support))
            {
                velocity = Vector3.zero;
                grounded = true;
            }
            else
            {
                float incomingY = velocity.y;
                velocity.y += StandardThrowRules.LaunchGravityY * dt;
                float remaining = dt;
                bool landed = false;
                for (int contact = 0; contact < 2 && remaining > 0f; contact++)
                {
                    Vector3 end = position + velocity * remaining;
                    if (!world.SweepStep(position, end, halfExtents, selfCrewId, out var hit))
                    {
                        position = end;
                        // 盒扫恰好终止于表面时，下一步可能从重叠位置起步。用脚底支撑确认接触。
                        if (velocity.y >= 0f || !TrySupport(world, end, halfExtents, selfCrewId, out hit)
                            || end.y - hit.Point.y > BattlePhysicsWorld.SurfaceSkinOffset)
                            break;
                        remaining = 0f;
                    }
                    else
                    {
                        remaining *= 1f - Mathf.Clamp01(hit.TimeFraction);
                    }

                    position = hit.Point;
                    if (hit.Kind == BallisticHitKind.Water || hit.Kind == BallisticHitKind.OutOfBounds)
                    {
                        hitWater = hit.Kind == BallisticHitKind.Water;
                        outOfBounds = !hitWater;
                        velocity = Vector3.zero;
                        return new StepContacts(firstBlock, BallisticHit.None);
                    }

                    position += hit.Normal * BattlePhysicsWorld.SurfaceSkinOffset;
                    if (IsSupport(hit))
                    {
                        if (!landed)
                        {
                            if (jumping)
                                velocity = Vector3.zero;
                            else
                                ApplyLanding(ref velocity, incomingY, dt);
                            landed = true;
                        }
                        else velocity.y = 0f;
                    }
                    else if (Vector3.Dot(velocity, hit.Normal) < 0f)
                    {
                        if (firstBlock.Kind == BallisticHitKind.None) firstBlock = hit;
                        if (hit.Normal.y < -0.5f)
                            velocity.y *= -RollRules.LandBounceFactor;
                        else
                            velocity += (Ballistics.WallBounceScale - 1f) * Vector3.Project(velocity, hit.Normal);
                    }
                    if (velocity.sqrMagnitude <= SleepSpeedSqr) break;
                }

                grounded = (landed || Mathf.Abs(velocity.y) < RollRules.MinBounceUpSpeed)
                    && TrySupport(world, position, halfExtents, selfCrewId, out support);
                if (grounded && Mathf.Abs(velocity.y) < RollRules.MinBounceUpSpeed)
                    velocity.y = 0f;
            }

            CheckBounds(world, position, out hitWater, out outOfBounds);
            if (outOfBounds) velocity = Vector3.zero;
            return new StepContacts(firstBlock, grounded ? support : BallisticHit.None);
        }

        static void ApplyLanding(ref Vector3 velocity, float incomingY, float dt)
        {
            velocity.y = RollRules.LandBounceUpSpeed(-incomingY);
            float speed = new Vector2(velocity.x, velocity.z).magnitude;
            if (speed <= 1e-6f) return;
            float ratio = RollRules.GroundSpeedAfterFriction(speed, dt) / speed;
            velocity.x *= ratio;
            velocity.z *= ratio;
        }

        static bool IsSupport(BallisticHit hit) => hit.Kind == BallisticHitKind.Floor
            || (hit.Kind == BallisticHitKind.Obstacle && hit.Normal.y >= 0.5f);

        static bool TrySupport(BattlePhysicsWorld world, Vector3 position, Vector3 halfExtents,
            int selfCrewId, out BallisticHit hit)
        {
            Vector3 start = position + Vector3.up * GroundProbeLift;
            Vector3 end = position + Vector3.down * GroundProbeDepth;
            return world.SweepStep(start, end, halfExtents, selfCrewId, out hit) && IsSupport(hit);
        }

        public static bool HasGroundSupport(
            BattlePhysicsWorld world, Vector3 position, Vector3 halfExtents, int selfCrewId)
        {
            return world != null && TrySupport(world, position, halfExtents, selfCrewId, out _);
        }

        /// <summary>按棋子中心判定水面和出界。</summary>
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
