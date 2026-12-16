using System.Collections.Generic;
using CheckersBrawl.Combat;
using CheckersBrawl.Data;
using UnityEngine;
using DataTrigger = CheckersBrawl.Data.WeaponTrigger;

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

        /// <summary>正式 AI 只装备能由同一条抛射/引爆模型模拟的武器，不跟玩家新物品自动扩展。</summary>
        public static bool CanPlanThrow(WeaponId id)
        {
            return WeaponAvailability.IsPlayable(id) && (id == WeaponId.Cannonball ||
                id == WeaponId.PiecesOfEight || id == WeaponId.Dynamite || id == WeaponId.Banana);
        }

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
        {
            int remaining = int.MaxValue, steps = int.MaxValue;
            return TryPlanThrow(shooterPivotPosition, shooterCrewId, enemyPositions, allyPositions,
                physicsWorld, blastRadiusWorld, maxSpeed, gravityY, Vector3.one * .22f,
                DataTrigger.OnContact, .3f, .2f, null, ref remaining, ref steps, out bestVelocity, out _, out _, out _);
        }

        /// <summary>按实际弹体截面和重力试投，返回最接近敌人的爆点质量（0 为爆炸边缘，1 为正中）。</summary>
        public static bool TryPlanThrow(
            Vector3 shooterPivotPosition, int shooterCrewId, IReadOnlyList<Vector3> enemyPositions,
            IReadOnlyList<Vector3> allyPositions, BattlePhysicsWorld physicsWorld, in WeaponStats stats,
            out Vector3 bestVelocity, out float quality)
        {
            int remaining = int.MaxValue, steps = int.MaxValue;
            return TryPlanThrow(shooterPivotPosition, shooterCrewId, enemyPositions, allyPositions, physicsWorld,
                stats, null, ref remaining, ref steps, out bestVelocity, out quality, out _, out _);
        }

        // 试跳后的估值共用整个回合的弹道预算；预算耗尽保留已经证明可射的结果。
        internal static bool TryPlanThrow(
            Vector3 shooterPivotPosition, int shooterCrewId, IReadOnlyList<Vector3> enemyPositions,
            IReadOnlyList<Vector3> allyPositions, BattlePhysicsWorld physicsWorld, in WeaponStats stats,
            IReadOnlyList<float> targetWeights, ref int remainingTrajectories, ref int remainingSteps, out Vector3 bestVelocity, out float quality,
            out Vector3 bestImpact, out int targetIndex)
        {
            ProjectileProfile profile = ProjectileProfile.FromStats(stats);
            var halfExtents = new Vector3(profile.HalfWidth, profile.HalfHeight, profile.HalfDepth);
            float gravity = profile.UsesGravity ? StandardThrowRules.LaunchGravityY * profile.GravityScale : 0f;
            ProjectileContactRules.Resolve(stats.Id, out float friction, out float bounce);
            return TryPlanThrow(shooterPivotPosition, shooterCrewId, enemyPositions, allyPositions,
                physicsWorld, BlastRadiusWorld(stats), profile.TwangMax, gravity, halfExtents,
                stats.Trigger, friction, bounce, targetWeights, ref remainingTrajectories, ref remainingSteps, out bestVelocity, out quality, out bestImpact, out targetIndex);
        }

        static bool TryPlanThrow(
            Vector3 shooterPivotPosition, int shooterCrewId, IReadOnlyList<Vector3> enemyPositions,
            IReadOnlyList<Vector3> allyPositions, BattlePhysicsWorld physicsWorld,
            float blastRadiusWorld, float maxSpeed, float gravityY, Vector3 halfExtents,
            DataTrigger trigger, float friction, float bounce, IReadOnlyList<float> targetWeights,
            ref int remainingTrajectories, ref int remainingSteps, out Vector3 bestVelocity, out float quality,
            out Vector3 bestImpact, out int targetIndex)
        {
            bestVelocity = Vector3.zero;
            quality = 0f;
            bestImpact = default;
            targetIndex = -1;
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
                    if (!BallisticAimRules.TrySolveWeaponVelocity(origin, target, speed, gravityY, out candidateVel))
                    {
                        Vector3 reachable = BallisticAimRules.ClampToReachable(
                            origin, target, speed, gravityY, out _);
                        if (!BallisticAimRules.TrySolveWeaponVelocity(origin, reachable, speed, gravityY, out candidateVel))
                            continue;
                    }

                    if (remainingTrajectories <= 0 || remainingSteps <= 0)
                        return found;
                    remainingTrajectories--;
                    if (!SimulateImpactPoint(
                        physicsWorld, origin, candidateVel, halfExtents, gravityY, dt, shooterCrewId,
                        trigger, friction, bounce, ref remainingSteps, out Vector3 impactPoint))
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

                    // 按可见目标权重比较真实爆点，普通投掷仍以最接近的有效目标为准。
                    float score = 0f;
                    float hitQuality = 0f;
                    int hitTarget = -1;
                    for (int k = 0; k < enemyPositions.Count; k++)
                    {
                        float d = Vector3.Distance(impactPoint, enemyPositions[k]);
                        if (d > maxHitDist) continue;
                        float raw = 1f - d / blastRadiusWorld;
                        float weighted = raw * (targetWeights != null ? targetWeights[k] : 1f);
                        if (weighted <= score) continue;
                        score = weighted;
                        hitQuality = raw;
                        hitTarget = k;
                    }

                    if (hitTarget < 0)
                        continue;

                    if (!found || score > bestScore)
                    {
                        bestScore = score;
                        bestVelocity = candidateVel;
                        bestImpact = impactPoint;
                        targetIndex = hitTarget;
                        quality = hitQuality;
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
            DataTrigger trigger, float friction, float bounce, ref int remainingSteps,
            out Vector3 impactPoint)
        {
            Vector3 pos = origin;
            Vector3 vel = velocity;
            impactPoint = origin;

            bool stopOnContact = (trigger & DataTrigger.OnContact) != 0;
            for (int step = 0; step < MaxSimulateSteps && remainingSteps > 0; step++)
            {
                remainingSteps--;
                bool contact = world.SimulateStep(ref pos, ref vel, halfExtents, gravityY, dt,
                    ignoreCrewId, stopOnContact, friction, bounce, out BallisticHit hit);
                if (hit.Kind == BallisticHitKind.Water || hit.Kind == BallisticHitKind.OutOfBounds ||
                    LevelGeometry.IsBelowWater(pos.y, world.WaterWorldY) ||
                    CrewPhysicsRules.IsOutOfBounds(pos, world.WorldWidth, world.WorldDepth, world.WaterWorldY))
                    return false;

                // 和 WeaponProjectile 一样等待静止类真正停下；无玩家点击，香蕉只考虑自行停稳的机会。
                WeaponProjectile.FlashRestComponents(vel, out float vx, out float vy);
                if (vel.sqrMagnitude < .2f * .2f)
                    vx = vy = 0f;
                var context = new TriggerContext(contact, clicked: false, blastHit: false,
                    vx, vy, fuseArmed: false, fuseFramesRemaining: 0);
                if (!ProjectileTriggerRules.ShouldDetonateThisFrame(trigger, context))
                    continue;
                impactPoint = pos;
                return true;
            }

            return false;
        }
    }
}
