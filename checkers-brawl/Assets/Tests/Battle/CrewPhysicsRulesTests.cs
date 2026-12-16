using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Terrain;
using NUnit.Framework;
using UnityEngine;

namespace CheckersBrawl.Tests.Battle
{
    public sealed class CrewPhysicsRulesTests
    {
        static BattlePhysicsWorld FlatWorld(float width = 40f, float depth = 40f, float waterY = -2f)
        {
            var world = new BattlePhysicsWorld();
            world.Configure(terrain: null, waterWorldY: waterY, worldWidth: width, worldDepth: depth);
            return world;
        }

        [Test]
        public void RestingOnGround_StaysGroundedWithoutDrift()
        {
            BattlePhysicsWorld world = FlatWorld();
            Vector3 half = new Vector3(0.25f, 0.5f, 0.25f);
            Vector3 pos = new Vector3(10f, 0.502f, 10f);
            Vector3 vel = Vector3.zero;

            for (int i = 0; i < 60; i++)
            {
                CrewPhysicsRules.SimulateStep(world, ref pos, ref vel, half, LevelGeometry.FrameSeconds, 1,
                    out bool grounded, out bool water, out bool outside);
                Assert.IsTrue(grounded);
                Assert.IsFalse(water || outside);
                Assert.AreEqual(Vector3.zero, vel);
            }
            Assert.AreEqual(new Vector3(10f, 0.502f, 10f), pos);
        }

        [Test]
        public void StationaryCrewWithoutSupport_FallsOnNextStep()
        {
            Vector3 pos = new Vector3(10f, 2f, 10f);
            Vector3 vel = Vector3.zero;
            CrewPhysicsRules.SimulateStep(FlatWorld(), ref pos, ref vel, Vector3.one * 0.5f,
                LevelGeometry.FrameSeconds, 1, out bool grounded, out bool water, out bool outside);
            Assert.IsFalse(grounded || water || outside);
            Assert.Less(vel.y, 0f);
            Assert.Less(pos.y, 2f);
        }

        // 模拟只报告严格穿过表面的盒扫，起点贴面或终点恰好触面均不报告。
        sealed class OpenEndedFloor : ITerrainCollision
        {
            readonly FlatPlaneTerrain _plane = new FlatPlaneTerrain(0f);
            public float MaxHeight => 0f;
            public bool Raycast(Vector3 origin, Vector3 direction, float distance, out BallisticHit hit)
                => _plane.Raycast(origin, direction, distance, out hit);
            public bool SampleTopY(float x, float z, float fromY, out float y)
                => _plane.SampleTopY(x, z, fromY, out y);
            public bool BoxCast(Vector3 start, Vector3 end, Vector3 half, out BallisticHit hit)
            {
                hit = BallisticHit.None;
                return start.y > half.y + 0.00001f && end.y < half.y - 0.00001f
                    && _plane.BoxCast(start, end, half, out hit);
            }
        }

        [Test]
        public void VerticalJump_ApexIsAirborneAndEndpointContactStopsAtFloor()
        {
            var world = new BattlePhysicsWorld();
            world.Configure(new OpenEndedFloor(), -2f, 40f, 40f);
            var pos = new Vector3(10f, 0.5f, 10f);
            var vel = Vector3.up * 6f;
            for (int step = 1; step <= 20; step++)
            {
                CrewPhysicsRules.SimulateStep(world, ref pos, ref vel, Vector3.one * 0.5f,
                    LevelGeometry.FrameSeconds, 1, out bool grounded, out bool water, out bool outside, jumping: true);
                Assert.IsFalse(water || outside);
                Assert.AreEqual(step >= 9, grounded, $"物理步 {step}");
                if (step == 5) Assert.AreEqual(0f, vel.y, 0.0001f);
                Assert.GreaterOrEqual(pos.y, 0.5f);
            }
            Assert.AreEqual(Vector3.zero, vel);
        }

        [Test]
        public void JumpPreview_WallAndLandingInOneStep_PreservesBothContacts()
        {
            var world = FlatWorld();
            world.AddObstacle(new PhysicsObstacle(2, new Vector3(11f, 0f, 8f), new Vector3(12f, 8f, 13f), false));
            var pos = new Vector3(10.4f, 0.65f, 10f);
            var vel = new Vector3(5f, -4f, 0f);
            var samples = new Vector3[1];
            Assert.IsTrue(JumpRules.PredictLanding(world, pos, vel, Vector3.one * 0.5f, 1,
                samples, out int count, out var hit, out float seconds, out bool blocked));
            Assert.IsTrue(blocked);
            Assert.AreEqual(BallisticHitKind.Floor, hit.Kind);
            Assert.AreEqual(1, count);
            Assert.AreEqual(LevelGeometry.FrameSeconds, seconds);
            Assert.Less(hit.Point.x, 10.5f);
            Assert.AreEqual(0f, hit.SurfacePoint.y, 0.003f);
            Assert.AreEqual(hit.Point, samples[0]);
        }

        [Test]
        public void JumpPreview_InsufficientSamples_DoesNotInventLanding()
        {
            var samples = new Vector3[1];
            Assert.IsFalse(JumpRules.PredictLanding(FlatWorld(), new Vector3(10f, 0.5f, 10f),
                Vector3.up * 6f, Vector3.one * 0.5f, 1, samples, out int count, out var hit, out _, out _));
            Assert.AreEqual(1, count);
            Assert.AreEqual(BallisticHitKind.None, hit.Kind);
        }

        [Test]
        public void GlancingWallHit_ReversesOnlyNormalVelocity()
        {
            var world = FlatWorld();
            world.AddObstacle(new PhysicsObstacle(2, new Vector3(11f, 0f, 8f), new Vector3(12f, 8f, 13f), false));
            var pos = new Vector3(10.4f, 3f, 10f);
            var vel = new Vector3(5f, 0f, 2f);
            CrewPhysicsRules.SimulateStep(world, ref pos, ref vel, Vector3.one * 0.5f,
                LevelGeometry.FrameSeconds, 1, out bool grounded, out _, out _);
            Assert.IsFalse(grounded);
            Assert.Less(vel.x, 0f);
            Assert.AreEqual(2f, vel.z, 0.001f);
            Assert.Less(pos.x, 10.5f);
        }

        [Test]
        public void FallingCrew_LandsAndAppliesFriction()
        {
            BattlePhysicsWorld world = FlatWorld();
            Vector3 half = new Vector3(0.25f, 0.5f, 0.25f);
            Vector3 pos = new Vector3(10f, 3.0f, 10f);
            Vector3 vel = new Vector3(6f, 0f, 0f);

            bool everGrounded = false;
            for (int i = 0; i < 60; i++)
            {
                CrewPhysicsRules.SimulateStep(
                    world, ref pos, ref vel, half, LevelGeometry.FrameSeconds, selfCrewId: 1,
                    out bool grounded, out bool hitWater, out bool outOfBounds);
                Assert.IsFalse(hitWater);
                Assert.IsFalse(outOfBounds);
                if (grounded)
                    everGrounded = true;
            }

            Assert.IsTrue(everGrounded, "自由下落应接触地面");
            Assert.Less(vel.magnitude, 0.2f, "地面线性摩擦应使水平滑行收敛静止");
            Assert.GreaterOrEqual(pos.y, half.y - 0.01f, "不应穿透地面");
        }

        [Test]
        public void BelowWater_ReportsHitWater()
        {
            BattlePhysicsWorld world = FlatWorld(waterY: -1f);
            world.Configure(new FlatPlaneTerrain(LevelGeometry.GroundTopY),
                waterWorldY: -1f, worldWidth: 8f, worldDepth: 8f);

            Vector3 half = new Vector3(0.25f, 0.5f, 0.25f);
            Vector3 pos = new Vector3(3f, -0.8f, 3f);
            Vector3 vel = new Vector3(0f, -10f, 0f);

            CrewPhysicsRules.SimulateStep(
                world, ref pos, ref vel, half, LevelGeometry.FrameSeconds, selfCrewId: 1,
                out _, out bool hitWater, out _);

            Assert.IsTrue(hitWater);
        }

        [Test]
        public void OutsideArenaMargin_ReportsOutOfBounds()
        {
            Assert.IsTrue(CrewPhysicsRules.IsOutOfBounds(
                new Vector3(-5f, 1f, 10f), worldWidth: 40f, worldDepth: 40f, waterWorldY: -2f));
            Assert.IsTrue(CrewPhysicsRules.IsOutOfBounds(
                new Vector3(45f, 1f, 10f), worldWidth: 40f, worldDepth: 40f, waterWorldY: -2f));
            Assert.IsFalse(CrewPhysicsRules.IsOutOfBounds(
                new Vector3(20f, 1f, 20f), worldWidth: 40f, worldDepth: 40f, waterWorldY: -2f));
        }
    }
}
