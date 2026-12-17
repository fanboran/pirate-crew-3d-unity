using System.Collections.Generic;
using CheckersBrawl.Battle.Terrain;
using CheckersBrawl.Data;
using NUnit.Framework;
using UnityEngine;

namespace CheckersBrawl.Battle.Tests
{
    public sealed class BoulderRollTests
    {
        const float Dt = LevelGeometry.FrameSeconds;
        const float Gravity = StandardThrowRules.LaunchGravityY;
        static readonly Vector3 Half = Vector3.one * ProjectileProfile.BoulderHalfSize;

        [Test]
        public void ThrowMatchesPreviewBeforeTouch_ThenRollsUntilRest()
        {
            var world = new BattlePhysicsWorld();
            world.Configure(new FlatPlaneTerrain(2f), -4f, 60f, 20f);
            var position = new Vector3(4f, 3f, 8f);
            var velocity = new Vector3(12f, 3.5f, 0f);
            var samples = new Vector3[150];
            Assert.That(ThrowTrajectory.Simulate(world, position, velocity, Half, Gravity, true, 0f,
                0f, 0, 1, samples, out int count, out BallisticHit first, out _), Is.True);
            Assert.That(first.Kind, Is.EqualTo(BallisticHitKind.Floor));

            var roll = new BoulderRoll(1);
            for (int i = 0; i < count - 1; i++)
            {
                Assert.That(roll.Step(world, ref position, ref velocity, Half, Gravity, Dt),
                    Is.EqualTo(BoulderRoll.Outcome.Moving));
                Assert.That(Vector3.Distance(position, samples[i]), Is.LessThan(.0001f));
            }

            var result = BoulderRoll.Outcome.Moving;
            for (int i = 0; i < 150 && result == BoulderRoll.Outcome.Moving; i++)
            {
                result = roll.Step(world, ref position, ref velocity, Half, Gravity, Dt);
                Assert.That(position.y, Is.GreaterThanOrEqualTo(2f + Half.y - .0001f));
            }
            Assert.That(result, Is.EqualTo(BoulderRoll.Outcome.Settled));
            Assert.That(position.x, Is.GreaterThan(first.Point.x + 2f), "投掷预览是接触位置，不把巨石在此引爆");
            Assert.That(velocity, Is.EqualTo(Vector3.zero));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void WhiteArrowForecastReplaysLandingAndStopsAtTheFirstMovedPawn(bool placePawn)
        {
            var world = new BattlePhysicsWorld();
            world.Configure(new FlatPlaneTerrain(2f), -4f, 60f, 20f);
            var forecast = new BoulderRoll.Forecast();
            var start = new Vector3(4f, 3f, 8f);
            var launch = new Vector3(12f, 3.5f, 0f);
            var air = new Vector3[150];
            Assert.IsTrue(ThrowTrajectory.Simulate(world, start, launch, Half, Gravity, true, 0f, 0f, 0, 1,
                air, out int count, out var first, out _));
            Assert.That(first.Kind, Is.EqualTo(BallisticHitKind.Floor));
            Assert.That(count, Is.GreaterThan(1));
            Vector3 before = air[count - 2];
            forecast.Predict(world, before, launch, Half, Gravity, 1, count - 1);
            int unobstructed = forecast.Count;
            Assert.That(unobstructed, Is.GreaterThan(4));
            if (placePawn)
                world.AddObstacle(new PhysicsObstacle(9, new Vector3(11f, 2f, 7.7f),
                    new Vector3(11.6f, 3.3f, 8.3f), true));
            forecast.Predict(world, before, launch, Half, Gravity, 1, count - 1);
            Assert.That(forecast.StruckPawn, Is.EqualTo(placePawn));
            if (placePawn) Assert.That(forecast.Count, Is.LessThan(unobstructed));

            var rock = new BoulderRoll(1);
            int touched = -1, frames = 0;
            var result = BoulderRoll.Outcome.Moving;
            for (int i = 0; i < 150 && touched == -1 && result == BoulderRoll.Outcome.Moving; i++)
            {
                result = rock.Step(world, ref start, ref launch, Half, Gravity, Dt, (id, _, __) => touched = id);
                if (i < count - 1) continue;
                Assert.That(frames, Is.LessThan(forecast.Count));
                Assert.That(Vector3.Distance(start, forecast[frames++]), Is.LessThan(.0001f));
            }
            Assert.That(touched, Is.EqualTo(placePawn ? 9 : -1));
            Assert.That(frames, Is.EqualTo(forecast.Count));
            forecast.Clear();
            Assert.IsFalse(forecast.StruckPawn);
            Assert.That(forecast.Count, Is.Zero);
        }

        [Test]
        public void ContactsNearestPawnOnce_AheadNotBeside_AndNeverCrossesOccupiedBody()
        {
            var world = new BattlePhysicsWorld();
            world.Configure(new FlatPlaneTerrain(1f), -4f, 60f, 30f);
            // A narrow target reached and crossed within one hypothetical unchecked high-speed step.
            var near = new PhysicsObstacle(11, new Vector3(6f, 1f, 4.7f), new Vector3(6.03f, 2.2f, 5.3f), true);
            var behind = new PhysicsObstacle(12, new Vector3(8f, 1f, 4.7f), new Vector3(8.04f, 2.2f, 5.3f), true);
            var offPath = new PhysicsObstacle(13, new Vector3(5.8f, 1f, 6.1f), new Vector3(6.4f, 2.2f, 6.65f), true);
            var owner = new PhysicsObstacle(10, new Vector3(4f, 1f, 4f), new Vector3(5f, 3f, 6f), true);
            // storage order deliberately opposite the contact order
            world.AddObstacle(behind);
            world.AddObstacle(near);
            world.AddObstacle(offPath);
            world.AddObstacle(owner);
            var position = new Vector3(4.85f, 1f + Half.y + .002f, 5f);
            var velocity = new Vector3(38f, 0f, 0f);
            var roll = new BoulderRoll(10);
            var touched = new List<int>();
            void Touch(int id, Vector3 deltaV, float damage)
            {
                touched.Add(id);
                Assert.That(deltaV.x, Is.GreaterThan(4f));
                Assert.That(Mathf.Abs(deltaV.z), Is.LessThan(.001f));
                Assert.That(damage, Is.InRange(1f, 36f));
            }

            roll.Step(world, ref position, ref velocity, Half, Gravity, Dt, Touch);
            Assert.That(touched, Is.EqualTo(new[] { 11 }));
            Assert.That(position.x + Half.x, Is.LessThan(6f));
            for (int i = 0; i < 24; i++)
                roll.Step(world, ref position, ref velocity, Half, Gravity, Dt, Touch);
            Assert.That(touched, Is.EqualTo(new[] { 11 }), "被堵死时不重复碾压扣血，不碰到第二个单位");
            Assert.That(position.x + Half.x, Is.LessThan(6f + .001f));
        }

        [Test]
        public void RollsOffActualDeckAndEntersWaterWithoutAnotherImpact()
        {
            var terrain = new StaticBoxTerrain();
            terrain.AddPlatform(0f, 0f, 9f, 10f, 3f, 3.5f);
            var world = new BattlePhysicsWorld();
            world.Configure(terrain, -2f, 60f, 20f);
            var position = new Vector3(7f, 3f + Half.y + .003f, 5f);
            var velocity = new Vector3(17f, 0f, 0f);
            var roll = new BoulderRoll(1);
            var result = BoulderRoll.Outcome.Moving;
            int strikes = 0;
            for (int i = 0; i < 110 && result == BoulderRoll.Outcome.Moving; i++)
                result = roll.Step(world, ref position, ref velocity, Half, Gravity, Dt, (_, __, ___) => strikes++);
            Assert.That(result, Is.EqualTo(BoulderRoll.Outcome.Lost));
            Assert.That(position.y, Is.EqualTo(-2f).Within(.01f));
            Assert.That(position.x, Is.GreaterThan(9f));
            Assert.That(strikes, Is.Zero);
        }

        [Test]
        public void TallCliffBlocksRockBeforePawnOnOtherSide()
        {
            var terrain = new StaticBoxTerrain();
            terrain.AddPlatform(0f, 0f, 28f, 15f, 3f, 3.5f);
            terrain.AddPlatform(8f, 0f, 10f, 15f, 8f, 5f);
            var world = new BattlePhysicsWorld();
            world.Configure(terrain, -2f, 60f, 20f);
            world.AddObstacle(new PhysicsObstacle(9, new Vector3(10.2f, 3f, 4f), new Vector3(11f, 4.4f, 6f), true));
            var position = new Vector3(6.4f, 3f + Half.y + .003f, 5f);
            var velocity = new Vector3(27f, 0f, 0f);
            var roll = new BoulderRoll(1);
            for (int i = 0; i < 42; i++)
            {
                if (roll.Step(world, ref position, ref velocity, Half, Gravity, Dt, (_, __, ___) =>
                    Assert.Fail("崖后棋子不能穿墙受击")) != BoulderRoll.Outcome.Moving)
                    break;
                Assert.That(position.x + Half.x, Is.LessThan(8.001f));
            }
        }

        [Test]
        public void BoulderOwnsItsPhysicalSizeButHasNoExplosionOrAiBombPlanning()
        {
            WeaponStats stats = WeaponCatalog.Get(WeaponId.Boulder);
            ProjectileProfile profile = ProjectileProfile.FromStats(stats);
            Assert.That(profile.ColliderWidth, Is.EqualTo(1.44f).Within(.001f));
            Assert.That(profile.HasExplosion, Is.False);
            Assert.That(profile.ExplosionSize, Is.Zero);
            Assert.That(profile.ExplosionMaxDamage, Is.Zero);
            Assert.That(BattleAiRules.CanPlanThrow(WeaponId.Boulder), Is.False);
        }
    }
}
