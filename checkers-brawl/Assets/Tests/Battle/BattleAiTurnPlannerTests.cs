using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Terrain;
using CheckersBrawl.Data;
using NUnit.Framework;
using UnityEngine;

namespace CheckersBrawl.Tests.Battle
{
    public sealed class BattleAiTurnPlannerTests
    {
        static readonly Vector3 Half = new Vector3(0.25f, 0.5f, 0.25f);

        static BattleAiActor Actor(int id, float x, float z = 20f, bool jump = true)
        {
            var pivot = new Vector3(x, 0f, z);
            return new BattleAiActor(id, pivot, pivot + Vector3.up * 0.502f, Half,
                new WeaponInventory(new[] { new WeaponStack(WeaponId.Cannonball, 1) }), jump, true);
        }

        static BattlePhysicsWorld World(ITerrainCollision terrain)
        {
            var world = new BattlePhysicsWorld();
            world.Configure(terrain, -0.4f, 84f, 48f);
            return world;
        }

        [Test]
        public void ChoosesLaterTeammateWhoCanHitInsteadOfEndingTurn()
        {
            var ai = new BattleAiTurnPlanner();
            var distant = Actor(3, 5f);
            var ready = Actor(5, 38f);
            var enemy = new[] { new Vector3(48f, 0f, 20f) };
            Assert.IsTrue(ai.TryPlan(new[] { distant, ready }, enemy, World(new FlatPlaneTerrain(0f)),
                null, true, out var plan));
            Assert.AreEqual(BattleAiActionKind.Shoot, plan.Kind);
            Assert.AreEqual(ready.CrewId, plan.CrewId);
            Assert.AreEqual(-1, ready.Inventory.EquippedIndex, "规划不得改选库存");
            Assert.AreEqual(1, ready.Inventory.UsesRemainingAt(0), "只有执行才消耗弹药");
        }

        [Test]
        public void CannotSwitchToAnotherTeammateAfterTakingAJump()
        {
            var ai = new BattleAiTurnPlanner();
            var distant = Actor(3, 5f, jump: false);
            var ready = Actor(5, 38f);
            Assert.IsFalse(ai.TryPlan(new[] { distant, ready }, new[] { new Vector3(48f, 0f, 20f) },
                World(new FlatPlaneTerrain(0f)), distant.CrewId, false, out _));
        }

        [Test]
        public void CrossesGapToASupportedFiringPositionThenShootsWithSameActor()
        {
            var ai = new BattleAiTurnPlanner();
            var actor = Actor(3, 6f);
            var enemies = new[] { new Vector3(37f, 0f, 20f) };
            var world = World(new BandedFloor(new Vector2(2f, 8f), new Vector2(12f, 23f), new Vector2(34f, 41f)));

            Assert.IsTrue(ai.TryPlan(new[] { actor }, enemies, world, null, true, out var move));
            Assert.AreEqual(BattleAiActionKind.Jump, move.Kind);
            Assert.That(move.LandingCenter.x, Is.InRange(12.4f, 22.6f));
            Assert.IsTrue(JumpRules.PredictLanding(world, actor.Center, move.Velocity, actor.HalfExtents, actor.CrewId,
                new Vector3[48], out _, out var hit, out _, out var blocked));
            Assert.IsFalse(blocked);
            Assert.AreEqual(BallisticHitKind.Floor, hit.Kind);
            Assert.AreEqual(move.LandingCenter, hit.Point);

            var arrived = new BattleAiActor(actor.CrewId, move.LandingCenter + (actor.Pivot - actor.Center),
                move.LandingCenter, Half, actor.Inventory, false, true);
            Assert.IsTrue(ai.TryPlan(new[] { arrived }, enemies, world, arrived.CrewId, false, out var shot));
            Assert.AreEqual(BattleAiActionKind.Shoot, shot.Kind);
            Assert.AreEqual(actor.CrewId, shot.CrewId);
        }

        [Test]
        public void RejectsWaterAndInsufficientFootingRatherThanLeapingBlindly()
        {
            var ai = new BattleAiTurnPlanner();
            var actors = new[] { Actor(3, 6f) };
            var enemy = new[] { new Vector3(48f, 0f, 20f) };
            // 普通台面可推进；把它缩成没有整脚落点的细棱后，只有同样的海面和原台。
            Assert.IsTrue(ai.TryPlan(actors, enemy,
                World(new BandedFloor(new Vector2(2f, 8f), new Vector2(12f, 23f))), null, true, out _));
            Assert.IsFalse(ai.TryPlan(actors, enemy,
                World(new BandedFloor(new Vector2(2f, 8f), new Vector2(10.9f, 11.45f))), null, true, out _));
            Assert.IsFalse(ai.TryPlan(actors, enemy,
                World(new BandedFloor(new Vector2(2f, 8f))), null, true, out _));
        }

        [Test]
        public void RejectsAJumpWhoseArcClipsAnObstacleEvenWithGoodTerrainBehind()
        {
            var ai = new BattleAiTurnPlanner();
            var actors = new[] { Actor(3, 6f) };
            var enemy = new[] { new Vector3(49f, 0f, 20f) };
            var world = World(new BandedFloor(new Vector2(2f, 8f), new Vector2(12f, 23f)));
            world.AddObstacle(new PhysicsObstacle(-1, new Vector3(8f, -1f, 0f), new Vector3(9f, 12f, 48f), false));
            Assert.IsFalse(ai.TryPlan(actors, enemy, world, null, true, out _));
        }

        [Test]
        public void DoesNotAcceptAttackThatWouldBlastAnotherTeammate()
        {
            var ai = new BattleAiTurnPlanner();
            var shooter = Actor(3, 6f, jump: false);
            var ally = Actor(5, 16f, jump: false);
            var enemies = new[] { new Vector3(16f, 0f, 20f) };
            Assert.IsTrue(ai.TryPlan(new[] { shooter }, enemies, World(new FlatPlaneTerrain(0f)),
                shooter.CrewId, false, out _));
            Assert.IsFalse(ai.TryPlan(new[] { shooter, ally }, enemies, World(new FlatPlaneTerrain(0f)),
                shooter.CrewId, false, out _));
        }

        // 只把真实有立足面的 X 带算成沙台；其余地面不存在，物理世界会继续下落到水面。
        sealed class BandedFloor : ITerrainCollision
        {
            readonly FlatPlaneTerrain _flat = new FlatPlaneTerrain(0f);
            readonly Vector2[] _bands;

            public BandedFloor(params Vector2[] bands) => _bands = bands;
            public float MaxHeight => 0f;

            bool Contains(float x)
            {
                foreach (Vector2 band in _bands)
                    if (x >= band.x && x <= band.y) return true;
                return false;
            }

            public bool SampleTopY(float x, float z, float fromY, out float y)
                => _flat.SampleTopY(x, z, fromY, out y) && Contains(x);
            public bool Raycast(Vector3 origin, Vector3 direction, float distance, out BallisticHit hit)
                => _flat.Raycast(origin, direction, distance, out hit) && Contains(hit.SurfacePoint.x);
            public bool BoxCast(Vector3 start, Vector3 end, Vector3 half, out BallisticHit hit)
                => _flat.BoxCast(start, end, half, out hit) && Contains(hit.SurfacePoint.x);
        }
    }
}
