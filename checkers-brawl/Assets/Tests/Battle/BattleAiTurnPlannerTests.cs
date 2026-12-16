using System.Reflection;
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

        [Test]
        public void AThreatenedLedgeRetreatsSidewaysEvenWhenARealShotExists()
        {
            var ai = new BattleAiTurnPlanner();
            var actor = Actor(8, 18.35f);
            var enemies = new[] { new Vector3(11.2f, 0f, 20f) };
            // 西侧敌台、东北仅四米宽的原射击台、南侧能挡住西→东击退的深台面。
            var world = World(new RegionalFloor(
                Rect.MinMaxRect(9.8f, 18.75f, 12.25f, 21.25f),
                Rect.MinMaxRect(17.88f, 18f, 19f, 21f),
                Rect.MinMaxRect(18.2f, 22f, 34f, 32f)));
            AddEnemyBody(world, enemies[0], 16);

            Assert.IsTrue(ai.TryPlan(new[] { actor }, enemies, world, null, false, out var hold));
            Assert.AreEqual(BattleAiActionKind.Shoot, hold.Kind, "反例必须先证明原地确实有一发可打");
            Assert.IsTrue(ai.TryPlan(new[] { actor }, enemies, world, null, true, out var move));
            Assert.AreEqual(BattleAiActionKind.Jump, move.Kind, $"复算跳 {ai.LastRepositionProbes}，试射 {ai.LastSpeculativeTrajectoryCount}");
            Assert.That(move.LandingCenter.z, Is.GreaterThan(22.4f), "应撤上南侧深台，而非往悬崖继续推进");
            Assert.That(Vector3.Distance(move.LandingCenter, enemies[0]),
                Is.GreaterThan(Vector3.Distance(actor.Center, enemies[0])),
                "不能把更接近对手当作选择此跳的唯一理由");
            Assert.IsTrue(JumpRules.PredictLanding(world, actor.Center, move.Velocity, actor.HalfExtents, actor.CrewId,
                new Vector3[48], out _, out var landed, out _, out var blocked));
            Assert.IsFalse(blocked);
            Assert.AreEqual(BallisticHitKind.Floor, landed.Kind);

            var samePawn = new BattleAiActor(actor.CrewId, move.LandingCenter + (actor.Pivot - actor.Center),
                move.LandingCenter, actor.HalfExtents, actor.Inventory, false, true);
            Assert.IsTrue(ai.TryPlan(new[] { samePawn, Actor(9, 27f, 25f) }, enemies, world,
                actor.CrewId, false, out var followUp));
            Assert.AreEqual(BattleAiActionKind.Shoot, followUp.Kind);
            Assert.AreEqual(actor.CrewId, followUp.CrewId, "不能把其他棋子的炮算成此跳兑现机会");
        }

        [Test]
        public void UsefulOutwardFacingLedgeStaysWhenIncomingBlastPushesOntoLand()
        {
            var ai = new BattleAiTurnPlanner();
            var actor = Actor(8, 8.55f);
            var enemy = new[] { new Vector3(1.7f, 0f, 20f) };
            var world = World(new BandedFloor(new Vector2(0f, 4f), new Vector2(8.0f, 24f)));

            Assert.IsTrue(ai.TryPlan(new[] { actor }, enemy, world, null, true, out var plan));
            Assert.AreEqual(BattleAiActionKind.Shoot, plan.Kind);
            Assert.AreEqual(0, ai.LastSpeculativeTrajectoryCount, "安全有效的炮法不额外搜索撤位");
        }

        [Test]
        public void DangerousButTrappedStillFiresInsteadOfBlindJumpOrPass()
        {
            var ai = new BattleAiTurnPlanner();
            var actor = Actor(8, 7.2f);
            var enemy = new[] { new Vector3(20.25f, 0f, 20f) };
            var world = World(new BandedFloor(new Vector2(6.6f, 8.5f), new Vector2(18.95f, 25f)));
            AddEnemyBody(world, enemy[0], 16);

            Assert.That(ai.TryPlan(new[] { actor }, enemy, world, null, false, out _), Is.True,
                "反例必须确实存在不跳的弹道");
            Assert.IsTrue(ai.TryPlan(new[] { actor }, enemy, world, null, true, out var plan));
            Assert.AreEqual(BattleAiActionKind.Shoot, plan.Kind, "没能站稳的退路不应吞掉当前可用炮法");
        }

        [Test]
        public void MultipleDangerousActors_KeepDeterministicGlobalSpeculationBudget()
        {
            var ai = new BattleAiTurnPlanner();
            var actors = new[] { Actor(1, 18.35f, 19.2f), Actor(2, 18.35f, 20.6f),
                Actor(3, 18.35f, 21.4f), Actor(4, 18.35f, 22.3f) };
            var enemies = new[] { new Vector3(10.5f, 0f, 19f), new Vector3(11.2f, 0f, 21.5f),
                new Vector3(12.0f, 0f, 23.5f), new Vector3(12.4f, 0f, 24.6f) };
            var world = World(new RegionalFloor(
                Rect.MinMaxRect(8f, 17f, 14f, 27f),
                Rect.MinMaxRect(15f, 18f, 19f, 24f),
                Rect.MinMaxRect(18.2f, 25f, 34f, 33f)));
            Assert.IsTrue(ai.TryPlan(actors, enemies, world, null, true, out var a));
            Assert.That(ai.LastSpeculativeTrajectoryCount, Is.InRange(1, BattleAiTurnPlanner.SpeculativeTrajectoryLimit));
            Assert.That(ai.LastRepositionProbes, Is.InRange(1, actors.Length * 8));
            Assert.That(ai.LastSpeculativePhysicsSteps, Is.InRange(1, BattleAiTurnPlanner.SpeculativeStepLimit));
            int probes = ai.LastSpeculativeTrajectoryCount;
            Assert.IsTrue(ai.TryPlan(actors, enemies, world, null, true, out var b));
            Assert.AreEqual(a.CrewId, b.CrewId);
            Assert.AreEqual(a.Kind, b.Kind);
            Assert.AreEqual(a.Velocity, b.Velocity);
            Assert.AreEqual(probes, ai.LastSpeculativeTrajectoryCount);
        }

        [Test]
        public void BlockedDirectApproachTakesARealSideRelayWithoutReturningToItsOldSpot()
        {
            var ai = new BattleAiTurnPlanner();
            var actor = Actor(3, 6f);
            var enemy = new[] { new Vector3(44f, 0f, 20f) };
            var world = RelayWorld(true);
            Assert.IsTrue(ai.TryPlan(new[] { actor }, enemy, world, null, true, out var detour));
            Assert.IsTrue(detour.IsDetour, "直线推进无解时才触发绕行");
            Assert.AreEqual(BattleAiActionKind.Jump, detour.Kind);
            Assert.AreEqual(actor.CrewId, detour.CrewId);
            Assert.That(detour.LandingCenter.z, Is.GreaterThan(26.45f));
            Assert.That(Vector3.Distance(detour.LandingCenter, enemy[0]),
                Is.GreaterThan(Vector3.Distance(actor.Center, enemy[0])), "第一跳应真实远离对手以绕过障碍");
            Assert.IsTrue(JumpRules.PredictLanding(world, actor.Center, detour.Velocity, actor.HalfExtents, actor.CrewId,
                new Vector3[48], out _, out var landing, out _, out bool blocked));
            Assert.IsFalse(blocked);
            Assert.AreEqual(BallisticHitKind.Floor, landing.Kind);
            Assert.AreEqual(detour.LandingCenter, landing.Point);
            Assert.That(ai.LastDetourLandingProbes, Is.InRange(1, BattleAiTurnPlanner.DetourLandingProbeLimit));
            Assert.That(ai.LastSpeculativeTrajectoryCount, Is.LessThanOrEqualTo(BattleAiTurnPlanner.SpeculativeTrajectoryLimit));
            Assert.That(ai.LastSpeculativePhysicsSteps, Is.LessThanOrEqualTo(BattleAiTurnPlanner.SpeculativeStepLimit));

            var committed = typeof(BattleAiTurnPlanner).GetMethod("RecordExecutedDetour", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(committed);
            committed.Invoke(ai, new object[] { actor.CrewId, actor.Center });
            var arrived = new BattleAiActor(actor.CrewId, landing.Point + (actor.Pivot - actor.Center),
                landing.Point, Half, actor.Inventory, true, true);
            Assert.IsFalse(ai.TryPlan(new[] { arrived }, enemy, world, arrived.CrewId, false, out _),
                "本回合不能用假想的第二跳或提前射击");
            Assert.IsTrue(ai.TryPlan(new[] { arrived }, enemy, world, null, true, out var next));
            Assert.AreEqual(BattleAiActionKind.Jump, next.Kind);
            Assert.AreEqual(actor.CrewId, next.CrewId);
            Assert.That(next.LandingCenter.x, Is.GreaterThan(11.5f), "换回合后走真中继，不跳回刚离开的原台");
        }

        [Test]
        public void SidePatchWithoutAnyUsefulFurtherLandingDoesNotTriggerBlindMovement()
        {
            var ai = new BattleAiTurnPlanner();
            var actor = Actor(3, 6f);
            var enemy = new[] { new Vector3(44f, 0f, 20f) };
            Assert.IsFalse(ai.TryPlan(new[] { actor }, enemy, RelayWorld(false), null, true, out _),
                "有退台本身不代表能绕出去，不能用原地来回跳掩盖堵路");
        }

        [Test]
        public void LocalCoverMoveNeedsAnActualFiringLaneAndLandingSupport()
        {
            var actor = Actor(3, 6f);
            var targets = new[] { new Vector3(14f, 0f, 20f) };
            var start = Rect.MinMaxRect(4.8f, 18.8f, 7.2f, 21.2f);
            var side = Rect.MinMaxRect(1.9f, 21.15f, 6.25f, 24.0f);
            var goal = Rect.MinMaxRect(12f, 18.7f, 16f, 21.3f);
            BattlePhysicsWorld Board(bool withSupport)
            {
                var w = World(withSupport ? new RegionalFloor(start, side, goal) : new RegionalFloor(start, goal));
                w.AddObstacle(new PhysicsObstacle(-1, new Vector3(8.2f, -1f, 0f),
                    new Vector3(8.85f, 12f, 20.75f), false));
                AddEnemyBody(w, targets[0], 4);
                return w;
            }
            var planner = new BattleAiTurnPlanner();
            var world = Board(true);
            Assert.IsFalse(planner.TryPlan(new[] { actor }, targets, world, actor.CrewId, false, out _),
                "墙还挡着开局的真弹道");
            Assert.IsTrue(planner.TryPlan(new[] { actor }, targets, world, null, true, out var move),
                "只有侧向找角度才能恢复实际开火");
            Assert.AreEqual(BattleAiActionKind.Jump, move.Kind);
            Assert.That(move.LandingCenter.z, Is.GreaterThan(21.5f));
            Assert.That(move.LandingCenter.x, Is.LessThan(6f), "不靠逼近敌人赚位置分");
            var arrived = new BattleAiActor(actor.CrewId, move.LandingCenter + (actor.Pivot - actor.Center),
                move.LandingCenter, actor.HalfExtents, actor.Inventory, false, true);
            Assert.IsTrue(planner.TryPlan(new[] { arrived }, targets, world, actor.CrewId, false, out var shot));
            Assert.AreEqual(BattleAiActionKind.Shoot, shot.Kind);
            Assert.AreEqual(actor.CrewId, shot.CrewId);
            Assert.IsFalse(planner.TryPlan(new[] { actor }, targets, Board(false), null, true, out _),
                "拆掉侧台后必须仍可过手，不能把没有承接的方向当成战术");
        }

        static BattlePhysicsWorld RelayWorld(bool links)
        {
            var start = Rect.MinMaxRect(3f, 17.8f, 8f, 22f);
            var side = Rect.MinMaxRect(3.6f, 26.0f, 7.8f, 32f);
            var target = Rect.MinMaxRect(42f, 17f, 48f, 23f);
            var world = World(links
                ? new RegionalFloor(start, side, target, Rect.MinMaxRect(11.5f, 26.8f, 17.2f, 32.4f),
                    Rect.MinMaxRect(20.5f, 25f, 25.5f, 32.5f))
                : new RegionalFloor(start, side, target));
            world.AddObstacle(new PhysicsObstacle(-1, new Vector3(8.8f, -1f, 0f),
                new Vector3(10.8f, 12f, 26.2f), false));
            AddEnemyBody(world, new Vector3(44f, 0f, 20f), 4);
            return world;
        }

        static void AddEnemyBody(BattlePhysicsWorld world, Vector3 floor, int id)
        {
            Vector3 half = new Vector3(.25f, .5f, .25f);
            Vector3 center = floor + Vector3.up * .5f;
            world.AddObstacle(new PhysicsObstacle(id, center - half, center + half, true));
        }

        sealed class RegionalFloor : ITerrainCollision
        {
            readonly FlatPlaneTerrain _flat = new FlatPlaneTerrain(0f);
            readonly Rect[] _regions;
            public RegionalFloor(params Rect[] regions) => _regions = regions;
            public float MaxHeight => 0f;

            bool Contains(float x, float z)
            {
                foreach (Rect region in _regions)
                    if (region.Contains(new Vector2(x, z))) return true;
                return false;
            }

            public bool SampleTopY(float x, float z, float fromY, out float y)
                => _flat.SampleTopY(x, z, fromY, out y) && Contains(x, z);
            public bool Raycast(Vector3 start, Vector3 direction, float distance, out BallisticHit hit)
                => _flat.Raycast(start, direction, distance, out hit) && Contains(hit.SurfacePoint.x, hit.SurfacePoint.z);
            public bool BoxCast(Vector3 start, Vector3 end, Vector3 half, out BallisticHit hit)
                => _flat.BoxCast(start, end, half, out hit) && Contains(hit.SurfacePoint.x, hit.SurfacePoint.z);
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
