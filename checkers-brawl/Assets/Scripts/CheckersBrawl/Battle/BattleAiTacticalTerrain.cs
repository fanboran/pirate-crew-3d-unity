using System.Collections.Generic;
using UnityEngine;

namespace CheckersBrawl.Battle
{
    /// <summary>看现成棋位与地形的提示，不是对手的计划，也不阻止确认。</summary>
    public enum BattleFootingAdvice { None, ExposedEdge, SharedImpact }

    /// <summary>局部地形的战术暴露；只估算击退方向的后果，不宣称预测下一回合会怎样打。</summary>
    internal static class BattleAiTacticalTerrain
    {
        const float NearStep = .9f;
        const float MidStep = 2.2f;
        const float OuterStep = 3.8f;
        const float ConsiderEnemyWithin = 29f;
        // 分别给当前选择与预计落脚点使用；与 AI 在岸边开始认真考虑退位的阈值一致。
        internal const float NoticeableExposure = .28f;
        static readonly Vector3 WallProbe = new Vector3(.15f, .18f, .15f);

        internal readonly struct Exposure
        {
            internal readonly float Value;
            internal readonly int ThreatIndex;

            internal Exposure(float value, int threatIndex)
            {
                Value = value;
                ThreatIndex = threatIndex;
            }
        }

        /// <summary>只对最近两个敌人评估实际被推方向。对手在悬崖那侧时，被推通常是回到陆地。</summary>
        internal static Exposure At(BattlePhysicsWorld world, Vector3 center, Vector3 half,
            IReadOnlyList<Vector3> enemyPivots)
        {
            if (world.TerrainCollision == null)
                return new Exposure(0f, -1);
            int nearest = -1, next = -1;
            float nearestSq = ConsiderEnemyWithin * ConsiderEnemyWithin, nextSq = nearestSq;
            for (int i = 0; i < enemyPivots.Count; i++)
            {
                float d = HorizontalDistanceSquared(center, enemyPivots[i]);
                if (d < nearestSq)
                {
                    next = nearest;
                    nextSq = nearestSq;
                    nearestSq = d;
                    nearest = i;
                }
                else if (d < nextSq)
                {
                    nextSq = d;
                    next = i;
                }
            }
            float RiskFor(int index, float distanceSq)
            {
                if (index < 0) return 0f;
                float distance = Mathf.Sqrt(distanceSq);
                float reach = Mathf.Lerp(1f, .37f, Mathf.Clamp01((distance - 8f) / (ConsiderEnemyWithin - 8f)));
                return reach * PushRouteRisk(world, center, half, center - enemyPivots[index], 1f, cover: true);
            }

            float front = RiskFor(nearest, nearestSq), flank = RiskFor(next, nextSq);
            return new Exposure(Mathf.Max(front, flank), front >= flank ? nearest : next);
        }

        /// <summary>给候选排序用的廉价预筛：不做球扫或试射，正式判定用落地后的 At。</summary>
        internal static float CoarseLandingRisk(BattlePhysicsWorld world, Vector3 center,
            Vector3 half, Vector3 threat)
        {
            Vector3 heading = center - threat;
            heading.y = 0f;
            if (heading.sqrMagnitude < .01f) return 0f;
            heading.Normalize();
            float foot = center.y - half.y;
            return .72f * GroundLoss(world, center + heading * NearStep, foot) +
                   .28f * GroundLoss(world, center + heading * MidStep, foot);
        }

        /// <summary>沿爆点至棋子的真实水平推向，较弱爆点只检查较短距离；只用于机会优先级。</summary>
        internal static float RingOutOpportunity(BattlePhysicsWorld world, Vector3 impact, Vector3 enemyPivot,
            float blastQuality)
        {
            if (world.TerrainCollision == null || blastQuality < .28f)
                return 0f;
            var estimatedHalf = new Vector3(.28f, .50f, .28f);
            return blastQuality * PushRouteRisk(world, enemyPivot + Vector3.up * estimatedHalf.y,
                estimatedHalf, enemyPivot - impact, Mathf.Lerp(.46f, 1f, blastQuality), cover: true);
        }

        // 爆炸伤害很小也会给一段冲量；不能拿伤害或普通环出估值的下限把靠岸的机会筛掉。
        internal static bool ChipCouldChangeFooting(BattlePhysicsWorld world, Vector3 pivot, Vector3 impact)
        {
            if (world?.TerrainCollision == null) return true;
            Vector3 half = new Vector3(.28f, .5f, .28f);
            Vector3 center = pivot + Vector3.up * half.y, push = pivot - impact;
            if (HorizontalDistanceSquared(pivot, impact) < .04f)
            {
                // 近垂直爆点没有可靠的水平推向，保守回查四周，别把窄柱上的小伤当作稳定局面。
                return GroundLoss(world, pivot + Vector3.right * .7f, pivot.y) > .04f ||
                    GroundLoss(world, pivot - Vector3.right * .7f, pivot.y) > .04f ||
                    GroundLoss(world, pivot + Vector3.forward * .7f, pivot.y) > .04f ||
                    GroundLoss(world, pivot - Vector3.forward * .7f, pivot.y) > .04f;
            }
            return PushRouteRisk(world, center, half, push, travelScale: .66f, cover: true) > .04f;
        }

        static float PushRouteRisk(BattlePhysicsWorld world, Vector3 center, Vector3 half,
            Vector3 heading, float travelScale, bool cover)
        {
            heading.y = 0f;
            if (heading.sqrMagnitude < .01f) return 0f;
            heading.Normalize();
            float distance = OuterStep * travelScale;
            if (cover && world.TerrainCollision.BoxCast(center + Vector3.up * .23f,
                    center + Vector3.up * .23f + heading * distance, WallProbe, out var wall) &&
                Mathf.Abs(wall.Normal.y) < .55f && Vector3.Dot(wall.Normal, heading) < -.25f)
            {
                // 面前有实体墙能挡住这个推出方向，不把墙后看不见的水域当成这一炮必死。
                distance = Mathf.Min(distance, Mathf.Max(0f, distance * wall.TimeFraction - .12f));
            }

            float foot = center.y - half.y;
            float At(float d) => d <= distance + .001f ? GroundLoss(world, center + heading * d, foot) : 0f;
            return .64f * At(NearStep * travelScale) + .25f * At(MidStep * travelScale) +
                   .11f * At(OuterStep * travelScale);
        }

        static float GroundLoss(BattlePhysicsWorld world, Vector3 where, float footing)
        {
            // 和棋子一样以出界余量而非版图坐标判威胁；模型在版图边界外但仍可站时不应被当成水。
            if (CrewPhysicsRules.IsOutOfBounds(where, world.WorldWidth, world.WorldDepth, world.WaterWorldY))
                return 1f;
            if (!world.TerrainCollision.SampleTopY(where.x, where.z, footing + .42f, out float floor)
                || floor <= world.WaterWorldY + .08f)
                return 1f;
            // 低层甲板是退路，不和无支撑/入水记一档。
            return .23f * Mathf.Clamp01((footing - floor - .65f) / 2.2f);
        }

        internal static float HorizontalDistanceSquared(Vector3 a, Vector3 b)
        {
            float x = a.x - b.x, z = a.z - b.z;
            return x * x + z * z;
        }
    }
}
