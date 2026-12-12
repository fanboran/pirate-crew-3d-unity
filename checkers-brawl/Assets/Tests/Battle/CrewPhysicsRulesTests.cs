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

            CrewPhysicsRules.SimulateStep(
                world, ref pos, ref vel, half, LevelGeometry.FrameSeconds, selfCrewId: 1,
                out bool grounded, out bool hitWater, out bool outOfBounds);

            Assert.IsTrue(grounded);
            Assert.IsFalse(hitWater);
            Assert.IsFalse(outOfBounds);
            Assert.AreEqual(Vector3.zero, vel);
            Assert.AreEqual(10f, pos.x, 1e-4f);
            Assert.AreEqual(0.502f, pos.y, 1e-4f);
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
            var grid = new HeightfieldGrid(4, 4, cellSize: 2f, blockHeight: 0.5f, waterWorldY: -1f);
            world.Configure(grid, waterWorldY: -1f, worldWidth: 8f, worldDepth: 8f);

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
