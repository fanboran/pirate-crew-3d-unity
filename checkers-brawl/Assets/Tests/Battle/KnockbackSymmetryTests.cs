using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Terrain;
using CheckersBrawl.Combat;
using CheckersBrawl.Data;
using NUnit.Framework;
using UnityEngine;

namespace CheckersBrawl.Tests.Battle
{
    // 无头只验投掷参数、碰撞与运动；实际红蓝操作入口、装备和扣血见 KnockbackSymmetryLiveTests。
    public sealed class KnockbackSymmetryTests
    {
        // Crew.prefab 的胶囊。障碍扫中心，爆心衰减取棋子根；两者相距约 0.77。
        static readonly Vector3 Half = new Vector3(.3f, 1.01605f, .3f);
        static readonly Vector3 Offset = Vector3.up * .76605f;
        static readonly Vector3 Pivot = new Vector3(16f, .252f, 12f);
        static readonly WeaponStats Item = WeaponCatalog.Get(WeaponId.Cannonball);
        const float Dt = LevelGeometry.FrameSeconds;

        static BattlePhysicsWorld Board(int targetId, float edge, bool wall)
        {
            var world = new BattlePhysicsWorld();
            world.Configure(new FlatPlaneTerrain(-12f), -.4f, 60f, 24f);
            world.AddObstacle(new PhysicsObstacle(-2, new Vector3(0f, -1f, 0f),
                new Vector3(edge, 0f, 24f), false));
            Vector3 center = Pivot + Offset;
            world.AddObstacle(new PhysicsObstacle(targetId, center - Half, center + Half, true));
            if (wall)
                world.AddObstacle(new PhysicsObstacle(-3, new Vector3(18f, 0f, 9f), new Vector3(19f, 10f, 15f), false));
            return world;
        }

        static Vector3 Contact(BattlePhysicsWorld world, int shooter, Vector3 at, Vector3 velocity)
        {
            var p = ProjectileProfile.FromStats(Item);
            var half = new Vector3(p.HalfWidth, p.HalfHeight, p.HalfDepth);
            ProjectileContactRules.Resolve(Item.Id, out float friction, out float bounce);
            Vector3 pos = StandardThrowRules.ThrowOrigin(at);
            Assert.That(Item.Trigger, Is.EqualTo(CheckersBrawl.Data.WeaponTrigger.OnContact));
            for (int i = 0; i < StandardThrowRules.PreviewMaxSteps; i++)
                if (world.SimulateStep(ref pos, ref velocity, half, StandardThrowRules.LaunchGravityY * p.GravityScale,
                        Dt, shooter, true, friction, bounce, out var h))
                {
                    Assert.That(h.Kind, Is.EqualTo(BallisticHitKind.Obstacle));
                    return pos;
                }
            throw new AssertionException("未发生真实接触");
        }

        static Vector3 Kick(Vector3 contact)
        {
            ProjectileTriggerRules.ResolveExplosionParams(Item, out float size, out float damage);
            Vector2 p = LevelGeometry.ArenaToPixel(Pivot), c = LevelGeometry.ArenaToPixel(contact);
            var target = new ExplosionTarget(p.x, p.y, LevelGeometry.UnitsToPixels(Pivot.y), true);
            var result = ExplosionResolver.Resolve(size, damage, c.x, c.y, LevelGeometry.UnitsToPixels(contact.y),
                new[] { target });
            Assert.That(result.HitCount, Is.EqualTo(1));
            ExplosionHit hit = result.Hits[0];
            Vector3 delta = LevelGeometry.FlashVelocityDeltaToArena(hit.DeltaVx, hit.DeltaVy);
            delta.y = hit.DeltaVUp * LevelGeometry.FlashSpeedScale;
            return delta;
        }

        static Vector3 Trace(BattlePhysicsWorld world, int target, Vector3 velocity, bool wall, bool fall)
        {
            Vector3 center = Pivot + Offset;
            bool rebound = false;
            for (int step = 0; step < 240; step++)
            {
                var contacts = CrewPhysicsRules.SimulateStep(world, ref center, ref velocity, Half, Dt, target,
                    out bool grounded, out bool water, out bool outside);
                Assert.IsFalse(outside);
                if (contacts.FirstBlock.Kind != BallisticHitKind.None)
                {
                    Assert.That(contacts.FirstBlock.ObstacleId, Is.EqualTo(-3));
                    Assert.Less(velocity.x, 0f);
                    rebound = true;
                }
                if (!water && (!grounded || velocity.sqrMagnitude > .0001f)) continue;
                Assert.AreEqual(wall, rebound);
                Assert.AreEqual(fall, water);
                return center - Offset;
            }
            throw new AssertionException("未停稳或离场");
        }

        [TestCase(0f, false, false)]
        [TestCase(2f, false, false)]
        [TestCase(0f, true, false)]
        [TestCase(0f, false, true)]
        public void CpuChoiceCanBeReplayedByHandWithSameContactAndRest(float height, bool wall, bool fall)
        {
            float edge = fall ? 17f : 55f;
            var cpu = Board(0, edge, wall);
            var manual = Board(4, edge, wall);
            Vector3 from = Pivot + new Vector3(-8f, height, 0f);
            Assert.IsTrue(BattleAiRules.TryPlanThrow(from, 4, new[] { Pivot }, null, cpu, Item, out var v, out _));
            Assert.IsTrue(StandardThrowRules.TryReadWeaponParams(v, out var p));
            Vector3 c = Contact(cpu, 4, from, v);
            Vector3 m = Contact(manual, 0, from, StandardThrowRules.LaunchVelocity(p));
            Assert.Less(Vector3.Distance(c, m), .0001f);
            Vector3 kick = Kick(c);
            Assert.Less(Vector3.Distance(kick, Kick(m)), .001f);
            Vector3 end = Trace(cpu, 0, kick, wall, fall);
            Vector3 other = Trace(manual, 4, Kick(m), wall, fall);
            Assert.Less(Vector3.Distance(end, other), .003f);
            TestContext.WriteLine($"高差={height} 墙={wall} 跌落={fall} 爆心相对根={c-Pivot:F4} Δv={kick:F4} " +
                $"运动至停稳或离场 Δx={end.x-Pivot.x:F4}/{other.x-Pivot.x:F4}");
        }

        [Test]
        public void EqualGearDoesNotMeanEqualTravelWhenExplosionMoves()
        {
            float Travel(Vector3 offset)
            {
                var kick = Kick(Pivot + offset);
                var end = Trace(Board(0, 55f, false), 0, kick, false, false);
                TestContext.WriteLine($"爆心相对根={offset:F3} Δv={kick:F3} Δx={end.x-Pivot.x:F3}");
                return end.x - Pivot.x;
            }
            float low = Travel(new Vector3(-.8f, .25f, 0f));
            Assert.Greater(low, Travel(new Vector3(-1.6f, .25f, 0f)));
            Assert.Greater(low, Travel(new Vector3(-.8f, 1.25f, 0f)));
        }
    }
}
