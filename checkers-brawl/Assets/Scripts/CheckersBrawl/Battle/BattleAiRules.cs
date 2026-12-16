using System.Collections.Generic;
using CheckersBrawl.Combat;
using CheckersBrawl.Data;
using UnityEngine;

namespace CheckersBrawl.Battle
{
    /// <summary>
    /// AI 回合抛射规划（纯 C# 静态规则，无头可测）。
    ///
    /// 【职责】借助与玩家完全同源的 <see cref="BallisticAimRules"/> 与
    /// <see cref="BattlePhysicsWorld.SimulateStep"/> 前向模拟，筛选不伤及己方且贴近目标的合法抛射初速，
    /// 彻底解决 AI 回合只会直接跳过的问题。
    /// </summary>
    public static class BattleAiRules
    {
        const int MaxSimulateSteps = 150;
        static readonly float[] SpeedFactors = { 0.72f, 0.92f, 0.55f };

        /// <summary>
        /// AI 安全/命中评估用的爆炸半径（米）：与实弹结算共用
        /// <see cref="ProjectileTriggerRules.ResolveExplosionParams"/>（逐武器爆炸参数，无爆炸占位武器回落标准炸弹），
        /// 再按 px→世界单位换算。
        /// </summary>
        public static float BlastRadiusWorld(in WeaponStats stats)
        {
            ProjectileTriggerRules.ResolveExplosionParams(stats, out float explosionSize, out _);
            return LevelGeometry.PixelsToUnits(ExplosionResolver.Radius(explosionSize));
        }

        /// <summary>
        /// 为 AI 单位规划一次安全抛投初速。成功返回 true 与推荐初速向量。
        /// </summary>
        public static bool TryPlanThrow(
            Vector3 shooterPivotPosition,
            int shooterCrewId,
            IReadOnlyList<Vector3> enemyPositions,
            IReadOnlyList<Vector3> allyPositions,
            BattlePhysicsWorld physicsWorld,
            float blastRadiusWorld,
            float maxSpeed,
            float gravityY,
            out Vector3 bestVelocity)
            => TryPlanThrow(shooterPivotPosition, shooterCrewId, enemyPositions, allyPositions,
                physicsWorld, blastRadiusWorld, maxSpeed, gravityY, Vector3.one * 0.22f,
                out bestVelocity, out _);

        /// <summary>按实际弹体截面和重力试投，返回最接近敌人的爆点质量（0 为爆炸边缘，1 为正中）。</summary>
        public static bool TryPlanThrow(
            Vector3 shooterPivotPosition, int shooterCrewId, IReadOnlyList<Vector3> enemyPositions,
            IReadOnlyList<Vector3> allyPositions, BattlePhysicsWorld physicsWorld, in WeaponStats stats,
            out Vector3 bestVelocity, out float quality)
        {
            ProjectileProfile profile = ProjectileProfile.FromStats(stats);
            var halfExtents = new Vector3(profile.HalfWidth, profile.HalfHeight, profile.HalfDepth);
            float gravity = profile.UsesGravity ? StandardThrowRules.LaunchGravityY * profile.GravityScale : 0f;
            return TryPlanThrow(shooterPivotPosition, shooterCrewId, enemyPositions, allyPositions,
                physicsWorld, BlastRadiusWorld(stats), profile.TwangMax, gravity, halfExtents, out bestVelocity, out quality);
        }

        static bool TryPlanThrow(
            Vector3 shooterPivotPosition, int shooterCrewId, IReadOnlyList<Vector3> enemyPositions,
            IReadOnlyList<Vector3> allyPositions, BattlePhysicsWorld physicsWorld,
            float blastRadiusWorld, float maxSpeed, float gravityY, Vector3 halfExtents,
            out Vector3 bestVelocity, out float quality)
        {
            bestVelocity = Vector3.zero;
            quality = 0f;
            if (enemyPositions == null || enemyPositions.Count == 0 || physicsWorld == null || blastRadiusWorld <= 0f)
                return false;

            Vector3 origin = StandardThrowRules.ThrowOrigin(shooterPivotPosition);
            float safeSelfRadius = Mathf.Max(1.0f, blastRadiusWorld * 1.15f);
            // 只承认爆炸半径内的机会，不能把碰巧落在目标附近的空弹算成可以出手。
            float maxHitDist = blastRadiusWorld * 0.96f;
            float dt = LevelGeometry.FrameSeconds;

            float bestScore = float.NegativeInfinity;
            bool found = false;

            // 试探中等与偏高速两档初速，避开高台边角并保留抛物线可读性

            for (int e = 0; e < enemyPositions.Count; e++)
            {
                Vector3 target = enemyPositions[e];
                for (int s = 0; s < SpeedFactors.Length; s++)
                {
                    float speed = Mathf.Clamp(maxSpeed * SpeedFactors[s], 4f, maxSpeed);
                    Vector3 candidateVel;
                    if (!BallisticAimRules.TrySolveVelocity(origin, target, speed, gravityY, out candidateVel))
                    {
                        Vector3 reachable = BallisticAimRules.ClampToReachable(
                            origin, target, speed, gravityY, out _);
                        if (!BallisticAimRules.TrySolveVelocity(origin, reachable, speed, gravityY, out candidateVel))
                            continue;
                    }

                    if (!SimulateImpactPoint(
                        physicsWorld, origin, candidateVel, halfExtents, gravityY, dt, shooterCrewId,
                        out Vector3 impactPoint))
                    {
                        continue;
                    }

                    // 绝不炸伤自己或队友
                    if (Vector3.Distance(impactPoint, shooterPivotPosition) < safeSelfRadius)
                        continue;
                    bool hitsAlly = false;
                    if (allyPositions != null)
                    {
                        for (int a = 0; a < allyPositions.Count; a++)
                        {
                            if (Vector3.Distance(impactPoint, allyPositions[a]) < safeSelfRadius)
                            {
                                hitsAlly = true;
                                break;
                            }
                        }
                    }
                    if (hitsAlly)
                        continue;

                    // 计算离最近敌人的命中距离
                    float minEnemyDist = float.MaxValue;
                    for (int k = 0; k < enemyPositions.Count; k++)
                    {
                        float d = Vector3.Distance(impactPoint, enemyPositions[k]);
                        if (d < minEnemyDist)
                            minEnemyDist = d;
                    }

                    if (minEnemyDist > maxHitDist)
                        continue;

                    float score = -minEnemyDist;
                    if (!found || score > bestScore)
                    {
                        bestScore = score;
                        bestVelocity = candidateVel;
                        quality = 1f - minEnemyDist / blastRadiusWorld;
                        found = true;
                    }
                }
            }

            return found;
        }

        static bool SimulateImpactPoint(
            BattlePhysicsWorld world,
            Vector3 origin,
            Vector3 velocity,
            Vector3 halfExtents,
            float gravityY,
            float dt,
            int ignoreCrewId,
            out Vector3 impactPoint)
        {
            Vector3 pos = origin;
            Vector3 vel = velocity;
            impactPoint = origin;

            for (int step = 0; step < MaxSimulateSteps; step++)
            {
                if (world.SimulateStep(
                    ref pos, ref vel, halfExtents, gravityY, dt,
                    ignoreCrewId, stopOnContact: true, friction: 0.3f, bounce: 0.2f,
                    out BallisticHit hit))
                {
                    if (hit.Kind == BallisticHitKind.Water || hit.Kind == BallisticHitKind.OutOfBounds)
                        return false;
                    // 爆炸取弹体中心而非地表接触点（避免把脚下炸得到当成半空炸得到）。
                    impactPoint = pos;
                    return true;
                }
            }

            return false;
        }
    }
}
