using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Terrain;
using NUnit.Framework;
using UnityEngine;

namespace CheckersBrawl.Battle.Tests
{
    public sealed class CrewSpawnRulesTests
    {
        static readonly Vector3 Half = new Vector3(0.4f, 1.01605f, 0.4f);
        static readonly Vector3 Offset = new Vector3(0f, 0.76605f, 0f);

        [Test]
        public void PointHitCanHideInitialBodyOverlap_FullSweepKeepsTheSamePositionAtRest()
        {
            var world = World(new Shelf(0f, hasLip: true));
            var authored = new Vector3(15.5f, 1f, 6.5f);
            var oldCenter = new Vector3(authored.x, 6.5f + Half.y, authored.z);
            Assert.That(world.SampleSurfaceY(15.5f, 6.5f, out _, out _), Is.EqualTo(6.5f));
            Assert.That(CrewPhysicsRules.HasGroundSupport(world, oldCenter, Half, 1), Is.False,
                "中心射线命中，整盒却已切进左侧凸缘，旧出生位首次贴地探测会漏掉支撑");
            var oldVelocity = Vector3.zero;
            bool oldWater = false;
            for (int i = 0; i < 32 && !oldWater; i++)
                CrewPhysicsRules.SimulateStep(world, ref oldCenter, ref oldVelocity, Half, 0.04f, 1,
                    out _, out oldWater, out _);
            Assert.That(oldWater, Is.True, "复现无人输入时旧姿态贯穿至水面");

            Assert.That(CrewSpawnRules.TryPlan(world, new[] { BodyAt(authored) }, out var roots, out _), Is.True);
            Assert.That(roots[0].x, Is.EqualTo(authored.x));
            Assert.That(roots[0].z, Is.EqualTo(authored.z));
            Assert.That(roots[0].y, Is.GreaterThan(6.75f));
            var center = roots[0] + Offset;
            var velocity = Vector3.zero;
            for (int i = 0; i < 38; i++)
            {
                CrewPhysicsRules.SimulateStep(world, ref center, ref velocity, Half, 0.04f, 1,
                    out bool grounded, out bool water, out bool outside);
                Assert.That(grounded && !water && !outside, Is.True, $"第 {i} 个无人输入物理步失去支撑");
            }
            Assert.That(center.y, Is.EqualTo(roots[0].y + Offset.y).Within(0.0001f));
        }

        [Test]
        public void RecoveryDoesNotStealAnotherValidAuthoredSpotOrOverlapASecondCrew()
        {
            var blocked = new Vector3(9.9f, 0f, 6f);
            var valid = new Vector3(10.15f, 0f, 6f);
            var bodies = new[] { BodyAt(blocked), BodyAt(valid) };
            var world = World(new Shelf(10f, hasLip: false));
            Assert.That(CrewSpawnRules.TryPlan(world, bodies, out var roots, out _), Is.True);
            Assert.That(roots[1].x, Is.EqualTo(valid.x), "已有合法点留给原来的队员");
            Assert.That(roots[1].z, Is.EqualTo(valid.z));
            Assert.That(roots[0].x, Is.GreaterThanOrEqualTo(10f));
            Assert.That(Mathf.Abs(roots[0].x - roots[1].x) >= 2f * Half.x
                || Mathf.Abs(roots[0].z - roots[1].z) >= 2f * Half.z);
        }

        [Test]
        public void MissingWholeSpawnNeighborhoodFailsTheRosterInsteadOfOpeningHalfABattle()
        {
            var world = World(new Shelf(10f, hasLip: false));
            Assert.That(CrewSpawnRules.TryPlan(world, new[] { BodyAt(new Vector3(15f, 0f, 4f)),
                    BodyAt(new Vector3(2f, 0f, 4f)) }, out var roots, out var failed), Is.False);
            Assert.That(failed, Is.EqualTo(1));
            Assert.That(roots, Is.Empty);
        }

        static CrewSpawnRules.Body BodyAt(Vector3 root) => new CrewSpawnRules.Body(root, Offset, Half);

        static BattlePhysicsWorld World(ITerrainCollision ground)
        {
            var world = new BattlePhysicsWorld();
            world.Configure(ground, -0.4f, 40f, 30f);
            return world;
        }

        sealed class Shelf : ITerrainCollision
        {
            readonly float _left;
            readonly bool _hasLip;
            public Shelf(float left, bool hasLip) { _left = left; _hasLip = hasLip; }
            public float MaxHeight => 7f;

            public bool SampleTopY(float x, float z, float fromY, out float top)
            {
                top = 6.5f;
                return x >= _left && fromY >= top;
            }

            public bool Raycast(Vector3 origin, Vector3 direction, float maxDistance, out BallisticHit hit)
                => new FlatPlaneTerrain(6.5f).Raycast(origin, direction, maxDistance, out hit);

            public bool BoxCast(Vector3 start, Vector3 end, Vector3 half, out BallisticHit hit)
            {
                hit = BallisticHit.None;
                if (start.x < _left) return false;
                float top = _hasLip && start.x - half.x < 15.25f ? 6.58f : 6.5f;
                // PhysX 求的是首个接触；已穿入凸缘的盒子不能靠短盒扫从内部补救。
                if (start.y - half.y < top) return false;
                return new FlatPlaneTerrain(top).BoxCast(start, end, half, out hit);
            }
        }
    }
}
