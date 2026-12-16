using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Terrain;
using CheckersBrawl.Data;
using NUnit.Framework;
using UnityEngine;

namespace CheckersBrawl.Tests.Battle
{
    public sealed class BattleAiObjectiveTests
    {
        static readonly Vector3 Half = new Vector3(.27f, .50f, .27f);

        static BattleAiActor Pawn(int id, float x, float z, bool crown = false, params WeaponStack[] ammo)
        {
            var pivot = new Vector3(x, 0f, z);
            var stock = ammo.Length > 0 ? ammo : new[] { new WeaponStack(WeaponId.Cannonball, 10) };
            return new BattleAiActor(id, pivot, pivot + Vector3.up * .502f, Half,
                new WeaponInventory(stock), true, true, crown);
        }

        static BattlePhysicsWorld Board(params BattleAiTarget[] foes)
        {
            var world = new BattlePhysicsWorld();
            world.Configure(new FlatPlaneTerrain(0f), -.4f, 48f, 40f);
            for (int i = 0; i < foes.Length; i++)
            {
                Vector3 center = foes[i].Pivot + Vector3.up * Half.y;
                world.AddObstacle(new PhysicsObstacle(30 + i, center - Half, center + Half, true));
            }
            return world;
        }

        static BattleAiPlan SupplyJump(BattlePhysicsWorld world, in BattleAiActor actor, Vector3 floor)
        {
            var at = new SupplyLandingRules.Actor(actor.CrewId, 1, actor.Center, actor.HalfExtents);
            Assert.IsTrue(SupplyLandingRules.TryPlanJump(world, at, floor, out var jump),
                "用真实补给跳跃预演构造候选，不能伪造能到的箱");
            return BattleAiPlan.Reposition(actor.CrewId, jump.Velocity,
                jump.LandingFloor + Vector3.up * actor.HalfExtents.y);
        }

        [Test]
        public void EliteTargetsTheVisibleCrownInsteadOfTheOrdinaryCloserPiece()
        {
            var shooter = Pawn(1, 10f, 20f);
            var targets = new[]
            {
                new BattleAiTarget(new Vector3(18f, 0f, 15f), 100, 100, false),
                new BattleAiTarget(new Vector3(18.1f, 0f, 24.9f), 100, 100, true)
            };
            var planner = new BattleAiTurnPlanner();
            var world = Board(targets);
            Assert.IsTrue(planner.TryPlan(new[] { shooter }, new[] { targets[1] }, world, null, false,
                default, null, out _), "反例中红冠必须有真实弹道，不能让偏好强迫穿地形");
            Assert.IsTrue(planner.TryPlan(new[] { shooter }, targets, world, null, false,
                new BattleAiObjective(huntCrown: true, protectCrown: false), null, out var plan));
            Assert.AreEqual(BattleAiActionKind.Shoot, plan.Kind);
            Assert.AreEqual(1, plan.TargetIndex);
        }

        [Test]
        public void HuntingACrownNeverOverridesFriendlyFireVeto()
        {
            var shooter = Pawn(1, 10f, 20f);
            var ally = Pawn(2, 20.7f, 23.5f);
            var targets = new[]
            {
                new BattleAiTarget(new Vector3(18f, 0f, 15f), 100, 100, false),
                new BattleAiTarget(new Vector3(21f, 0f, 24f), 100, 100, true)
            };
            var world = Board(targets);
            world.AddObstacle(new PhysicsObstacle(ally.CrewId, ally.Center - Half, ally.Center + Half, true));
            var planner = new BattleAiTurnPlanner();
            Assert.IsTrue(planner.TryPlan(new[] { shooter, ally }, targets, world, shooter.CrewId, false,
                new BattleAiObjective(true, false), null, out var plan));
            Assert.AreEqual(0, plan.TargetIndex);
        }

        [Test]
        public void AFreeCannonFinishesTheWoundedWithoutSpendingTheLastFiniteRound()
        {
            var shooter = Pawn(1, 10f, 20f, false,
                new WeaponStack(WeaponId.Cannonball, 10), new WeaponStack(WeaponId.Dynamite, 1),
                new WeaponStack(WeaponId.Banana, 1));
            var targets = new[] { new BattleAiTarget(new Vector3(18f, 0f, 20f), 6, 100, false) };
            var planner = new BattleAiTurnPlanner();
            Assert.IsTrue(planner.TryPlan(new[] { shooter }, targets, Board(targets), null, false,
                default, null, out var plan));
            Assert.AreEqual(WeaponId.Cannonball, plan.Weapon);
            Assert.AreEqual(1, shooter.Inventory.CountUses(WeaponId.Dynamite));
            Assert.AreEqual(1, shooter.Inventory.CountUses(WeaponId.Banana));
        }

        [Test]
        public void AnEffectiveAttackBeatsAReachableButUnneededSupplyDetour()
        {
            var shooter = Pawn(1, 10f, 20f);
            var targets = new[] { new BattleAiTarget(new Vector3(20f, 0f, 20f), 70, 100, false) };
            var world = Board(targets);
            var supply = SupplyJump(world, shooter, new Vector3(13.5f, 0f, 24f));
            var planner = new BattleAiTurnPlanner();
            Assert.IsTrue(planner.TryPlan(new[] { shooter }, targets, world, null, true, default, supply, out var plan));
            Assert.AreEqual(BattleAiActionKind.Shoot, plan.Kind, "不能退化回每轮逢箱必追");
        }

        [Test]
        public void RegularPawnMayRestockButProtectedCrownWillNotChaseWithinEnemyReach()
        {
            var targets = new[] { new BattleAiTarget(new Vector3(18f, 0f, 22f), 100, 100, false) };
            var regular = Pawn(1, 9f, 20f, false, new WeaponStack(WeaponId.Anchor, 1));
            var boss = Pawn(1, 9f, 20f, true, new WeaponStack(WeaponId.Anchor, 1));
            var world = Board(targets);
            var route = SupplyJump(world, regular, new Vector3(13.8f, 0f, 22f));
            var planner = new BattleAiTurnPlanner();

            Assert.IsTrue(planner.TryPlan(new[] { regular }, targets, world, null, true, default, route, out var move));
            Assert.AreEqual(BattleAiActionKind.Jump, move.Kind);
            Assert.AreEqual(route.LandingCenter, move.LandingCenter);
            Assert.IsFalse(planner.TryPlan(new[] { boss }, targets, world, null, true,
                new BattleAiObjective(false, true), route, out _),
                "护冠者不应为补给落到对手身前；当前没有可模拟的武器也不能假装会用");
        }

        [TestCase(WeaponId.Anchor, 88f)]
        [TestCase(WeaponId.TidalWave, 97f)]
        public void SafeFieldOptionCompetesWithARealCannonAndDoesNotSpendOnPlanning(WeaponId id, float score)
        {
            var pawn = Pawn(1, 10f, 20f, false,
                new WeaponStack(WeaponId.Cannonball, 10), new WeaponStack(id, 1));
            var target = new BattleAiTarget(new Vector3(18f, 0f, 20f), 20, 100, false);
            var world = Board(target);
            Assert.IsTrue(FieldWeaponRules.TryBuild(world, id, pawn.Pivot, target.Pivot, out _));
            var planner = new BattleAiTurnPlanner();
            Assert.IsTrue(planner.TryPlan(new[] { pawn }, new[] { target }, world, null, true,
                default, null, out var cannon));
            Assert.AreEqual(BattleAiActionKind.Shoot, cannon.Kind);
            var actionable = new BattleAiFieldOption(pawn.CrewId, id, target.Pivot, score);
            Assert.IsTrue(planner.TryPlan(new[] { pawn }, new[] { target }, world, null, true,
                default, null, new[] { actionable }, out var ability));
            Assert.AreEqual(BattleAiActionKind.FieldWeapon, ability.Kind);
            Assert.AreEqual(target.Pivot, ability.FieldAim);
            Assert.AreEqual(Vector3.zero, ability.Velocity);
            Assert.AreEqual(1, pawn.Inventory.CountUses(id), "只比较不会扣弹");
            Assert.That(pawn.Inventory.HasEquipped, Is.False, "只比较不会替玩家或执行器换武器");
        }

        [Test]
        public void AfterTheJumpOnlyLockedPawnCanUseAFieldAbilityAndItMustHaveAmmo()
        {
            var first = Pawn(1, 10f, 20f);
            var other = Pawn(2, 11f, 29f, false, new WeaponStack(WeaponId.Anchor, 1));
            var target = new BattleAiTarget(new Vector3(18f, 0f, 20f), 20, 100, false);
            var options = new[]
            {
                new BattleAiFieldOption(first.CrewId, WeaponId.Anchor, target.Pivot, 200f),
                new BattleAiFieldOption(other.CrewId, WeaponId.Anchor, target.Pivot, 200f),
                new BattleAiFieldOption(first.CrewId, WeaponId.VoodooDoll, target.Pivot, 200f),
            };
            var planner = new BattleAiTurnPlanner();
            var world = Board(target);
            Assert.IsTrue(planner.TryPlan(new[] { first, other }, new[] { target }, world, first.CrewId,
                false, default, null, options, out var action));
            Assert.AreEqual(first.CrewId, action.CrewId);
            Assert.AreEqual(BattleAiActionKind.Shoot, action.Kind);
            Assert.AreEqual(1, other.Inventory.CountUses(WeaponId.Anchor));
        }

        [Test]
        public void MarginalFieldEffectDoesNotBurnTheLastRoundAgainstAFreeFinish()
        {
            var pawn = Pawn(1, 10f, 20f, false,
                new WeaponStack(WeaponId.Cannonball, 10), new WeaponStack(WeaponId.TidalWave, 1));
            var target = new BattleAiTarget(new Vector3(17f, 0f, 20f), 6, 100, false);
            var option = new BattleAiFieldOption(pawn.CrewId, WeaponId.TidalWave, target.Pivot, 12f);
            var planner = new BattleAiTurnPlanner();
            Assert.IsTrue(planner.TryPlan(new[] { pawn }, new[] { target }, Board(target), null, true,
                default, null, new[] { option }, out var action));
            Assert.AreEqual(WeaponId.Cannonball, action.Weapon);
        }

        [TestCase(WeaponId.Anchor)]
        [TestCase(WeaponId.TidalWave)]
        [TestCase(WeaponId.WoodenCrate)]
        [TestCase(WeaponId.GunpowderBarrel)]
        public void FieldOrDeployWeaponIsNotFakedAsConventionalProjectile(WeaponId id)
        {
            Assert.IsFalse(BattleAiRules.CanPlanThrow(id));
        }
    }
}
