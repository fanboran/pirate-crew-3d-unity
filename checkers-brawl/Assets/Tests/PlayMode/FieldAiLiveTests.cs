using System.Collections;
using System.Reflection;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Levels;
using CheckersBrawl.Core;
using CheckersBrawl.Data;
using CheckersBrawl.Roguelike;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace CheckersBrawl.Tests
{
    public sealed class FieldAiLiveTests
    {
        static readonly WaitForFixedUpdate Tick = new WaitForFixedUpdate();
        GameObject _fixture;
        const float Top = 14f;

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            if (_fixture != null) Object.Destroy(_fixture);
            PendingLevel.ClearPending();
            yield return null;
        }

        [UnityTest]
        public IEnumerator BlueUsesAnchorThroughTurnManagerOnceWithoutPayingForAnIllegalPoint()
        {
            HeadlessFrustumNoise.Suppress();
            PendingLevel.ClearPending();
            Assert.That(PendingLevel.SetPending(1), Is.True);
            yield return SceneManager.LoadSceneAsync(SceneNames.Battle);
            var battle = Object.FindObjectOfType<BattleController>();
            var turn = Object.FindObjectOfType<TurnManager>();
            Assert.That(battle, Is.Not.Null);
            Assert.That(turn, Is.Not.Null);

            BattleTeam allies = battle.GetTeam(1), foes = battle.GetTeam(0);
            allies.AiControlled = false;
            foes.AiControlled = false;
            CrewBase shooter = allies.FirstAlive(), a = foes.Characters[0], b = foes.Characters[1];
            // Fixture only places the pieces and supplies two normal charges; no replacement planner,
            // no fabricated impact, no reflection into the production action/execution path.
            var stock = typeof(WeaponInventory).GetMethod("AddFiniteSupply", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(stock, Is.Not.Null);
            stock.Invoke(shooter.Inventory, new object[] { WeaponId.Anchor });
            stock.Invoke(shooter.Inventory, new object[] { WeaponId.Anchor });
            int initial = shooter.Inventory.CountUses(WeaponId.Anchor);
            Assert.That(initial, Is.GreaterThanOrEqualTo(2).And.LessThan(int.MaxValue));

            var world = battle.PhysicsWorld;
            float x = world.WorldWidth * .5f, z = world.WorldDepth * .5f;
            _fixture = new GameObject("Field AI PhysX board") { layer = BattleLayers.Terrain };
            _fixture.transform.position = new Vector3(x, Top - .5f, z);
            _fixture.AddComponent<BoxCollider>().size = new Vector3(17f, 1f, 9f);
            Place(shooter, x - 6f, z);
            Place(a, x + 1f, z);
            Place(b, x + 1f, z + 1.05f);
            Physics.SyncTransforms();
            for (int i = 0; i < 6; i++) yield return Tick;

            turn.RequestEndTurn();
            Assert.That(turn.CurrentTeam, Is.SameAs(allies));
            Assert.That(battle.SelectCharacter(shooter), Is.True);
            Assert.That(battle.TryUseFieldWeapon(shooter, WeaponId.Anchor, new Vector3(-5f, Top, z)), Is.False);
            Assert.That(shooter.Inventory.CountUses(WeaponId.Anchor), Is.EqualTo(initial));
            Assert.That(shooter.CurrentAction.CanShoot, Is.True);
            Assert.That(battle.TryPlanFieldWeapon(shooter, WeaponId.Anchor, out Vector3 target, out float plausible),
                Is.True, "本夹具必须真的有法术窗口");
            Assert.That(plausible, Is.GreaterThan(FieldWeaponRules.AnchorDamage));
            Assert.IsTrue(battle.TryPreviewFieldWeapon(shooter, WeaponId.Anchor, target, out var impact));
            Assert.IsFalse(FieldWeaponRules.IntersectsAnchor(impact, shooter.PhysicsCenter, shooter.WorldHalfExtents),
                "直接瞄敌人会砸到自己，AI 应选偏心落点。");
            foreach (var foe in new[] { a, b })
                Assert.IsTrue(FieldWeaponRules.IntersectsAnchor(impact, foe.PhysicsCenter, foe.WorldHalfExtents));

            int releases = 0;
            void Released(float _) => releases++;
            EventBus.Subscribe(BattleEvents.ShotReleased, Released);
            try
            {
                int aHp = a.Health, bHp = b.Health;
                allies.AiControlled = true;
                for (int i = 0; i < 95 && !battle.IsFieldWeaponActive; i++) yield return Tick;
                Assert.That(battle.IsFieldWeaponActive, Is.True, "必须走实际蓝队回合而非测试函数直接施放");
                Assert.That(allies.SelectedCharacter, Is.SameAs(shooter));
                Assert.That(shooter.Inventory.CountUses(WeaponId.Anchor), Is.EqualTo(initial - 1));
                Assert.That(shooter.CurrentAction.CanShoot, Is.False);
                for (int i = 0; i < 65 && battle.IsFieldWeaponActive; i++) yield return Tick;
                Assert.That(a.Health, Is.LessThan(aHp));
                Assert.That(b.Health, Is.LessThan(bHp));
                Assert.That(shooter.Inventory.CountUses(WeaponId.Anchor), Is.EqualTo(initial - 1));
                Assert.That(releases, Is.EqualTo(1));
            }
            finally { EventBus.Unsubscribe(BattleEvents.ShotReleased, Released); }
        }

        [UnityTest]
        public IEnumerator FlywheelRefineryStandoffUsesOneRealSidestepThenFiresFromSamePawn() =>
            FlywheelStandoff("R74/R79", new Vector3(19.23698f, 5.00350f, 18.05460f), naturalR81: false);

        [UnityTest]
        public IEnumerator FlywheelRefineryR81OffsetStillGetsARealActionInThisTurn() =>
            FlywheelStandoff("R81", new Vector3(19.09077f, 5.00350f, 18.12536f), naturalR81: true);

        IEnumerator FlywheelStandoff(string label, Vector3 redNear, bool naturalR81)
        {
            HeadlessFrustumNoise.Suppress();
            BattleApi.ForceResume();
            HotSeatSession.Exit();
            PendingLevel.ClearPending();
            Assert.That(PendingLevel.SetPending(9), Is.True);
            yield return SceneManager.LoadSceneAsync(SceneNames.Battle);
            var battle = Object.FindObjectOfType<BattleController>();
            var turn = Object.FindObjectOfType<TurnManager>();
            Assert.That(battle, Is.Not.Null);
            Assert.That(turn, Is.Not.Null);
            Assert.That(battle.LevelNumber, Is.EqualTo(9));
            CrewBase At(int id) => System.Linq.Enumerable.First(battle.AllCrews, c => c.CrewId == id);
            CrewBase red = At(0), redFar = At(2), blue = At(3);
            var blueTeam = battle.GetTeam(1);
            // Reconstitute the three survivors without changing the board or the
            // production AI; the unused pawns are not extra obstacles.
            foreach (var crew in battle.AllCrews)
                if (crew != red && crew != redFar && crew != blue) crew.SubtractHealth(crew.Health);
            if (naturalR81)
            {
                // The natural R81 red captain kept this armor from the preceding
                // real reward. Restore its normal configuration and current HP only in this fixture.
                var armor = RoguelikeCatalog.GetAttachment(AttachmentId.ArmorShell);
                var bonuses = typeof(CrewBase).GetMethod("SetRunBonuses", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.That(bonuses, Is.Not.Null);
                bonuses.Invoke(red, new object[] { armor.MaxHealthBonus, false, armor.ReducesKnockback });
                red.SubtractHealth(red.MaxHealth - 49);
                redFar.SubtractHealth(redFar.MaxHealth - 38);
                blue.SubtractHealth(blue.MaxHealth - 76);
            }
            Pose(red, redNear);
            Pose(redFar, new Vector3(40.48893f, 3.75350f, 10.53556f));
            Vector3 refinery = new Vector3(14.75474f, 4.90350f, 32.57149f);
            Pose(blue, refinery);
            foreach (var used in new[] { WeaponId.Dynamite, WeaponId.TidalWave })
                while (blue.Inventory.EquipFirst(used))
                    Assert.That(blue.Inventory.ConsumeEquipped(), Is.True, "R74 已用掉两件有限消耗品");
            Physics.SyncTransforms();
            for (int i = 0; i < 40 && (i < 5 || battle.IsAnythingActive()); i++) yield return Tick;
            Assert.That(blue.IsGrounded, Is.True);
            Assert.That(Vector3.Distance(blue.transform.position, refinery), Is.LessThan(.08f));
            Assert.That(battle.IsAnythingActive(), Is.False);

            var enemies = new[]
            {
                new BattleAiTarget(red.transform.position, red.Health, red.MaxHealth, false),
                new BattleAiTarget(redFar.transform.position, redFar.Health, redFar.MaxHealth, false),
            };
            var actor = new BattleAiActor(blue.CrewId, blue.transform.position, blue.PhysicsCenter,
                blue.WorldHalfExtents, blue.Inventory, true, true);
            var planner = new BattleAiTurnPlanner();
            Assert.That(planner.TryPlan(new[] { actor }, enemies, battle.PhysicsWorld, blue.CrewId,
                false, default, null, out _), Is.False, "真实起点没有可直接攻击的角度");
            var found = planner.TryPlan(new[] { actor }, enemies, battle.PhysicsWorld, null,
                true, default, null, out var opening);
            Debug.Log($"[Flywheel standoff {label}] Plan={found}/{opening.Kind} at={opening.LandingCenter:F4} " +
                $"armor={red.MaxHealth} stock={string.Join(",", blue.Inventory.ToWeaponIdList())} " +
                $"probes={planner.LastRepositionProbes}/{planner.LastDetourLandingProbes} " +
                $"shots={planner.LastSpeculativeTrajectoryCount}/{planner.LastSpeculativePhysicsSteps}");

            if (found && opening.Kind == BattleAiActionKind.Jump)
            {
                var point = opening.LandingCenter;
                var arrived = new BattleAiActor(blue.CrewId, point + (actor.Pivot - actor.Center), point,
                    actor.HalfExtents, actor.Inventory, false, true);
                bool canShoot = new BattleAiTurnPlanner().TryPlan(new[] { arrived }, enemies, battle.PhysicsWorld,
                    blue.CrewId, false, default, null, out var follow);
                Debug.Log($"[Flywheel standoff {label}] forecast={canShoot}/{follow.Kind}/{follow.Weapon}");
            }

            int hops = 0, shots = 0, endDamage = -1;
            Vector3 firedFrom = default;
            int ownToken = -1;
            void Action(ActionSelectedPayload payload)
            {
                if (payload.TeamIndex != 1) return;
                Assert.That(payload.CrewId, Is.EqualTo(blue.CrewId));
                if (payload.Kind == BattleActionKind.ThrowSelf) hops++;
                if (payload.Kind == BattleActionKind.UseWeapon) { shots++; firedFrom = blue.transform.position; }
            }
            void Begins(ThrowFeedbackPayload p) { if (p.CrewId == blue.CrewId && ownToken < 0) ownToken = p.Token; }
            void Resolved(ThrowFeedbackPayload p) { if (p.Token == ownToken) endDamage = p.Damage; }
            EventBus.Subscribe(BattleEvents.ActionSelected, Action);
            EventBus.Subscribe(BattleEvents.ThrowBegan, Begins);
            EventBus.Subscribe(BattleEvents.ThrowResolved, Resolved);
            try
            {
                Assert.That(blueTeam.AiControlled, Is.True);
                turn.RequestEndTurn();
                Assert.That(turn.CurrentTeam, Is.SameAs(blueTeam));
                for (int i = 0; i < 180 && endDamage < 0 && turn.CurrentTeam == blueTeam; i++) yield return Tick;
                Debug.Log($"[Flywheel standoff {label}] actual={blue.PhysicsCenter:F4} alive={blue.Alive} grounded={blue.IsGrounded}" +
                    $" selected={blueTeam.SelectedCharacter?.CrewId} ownTurn={turn.CurrentTeam == blueTeam} shots={shots}");
                Assert.That(hops, Is.EqualTo(1), "不是跳回原点来掩盖过手");
                Assert.That(shots, Is.GreaterThanOrEqualTo(1), "落地后应真从正式行动入口出手");
                Assert.That(Vector3.Distance(firedFrom, refinery), Is.GreaterThan(1.5f));
                Assert.That(endDamage, Is.GreaterThanOrEqualTo(0), "至少读到真实首投结论，不拿预测当命中");
                Debug.Log($"[Flywheel standoff {label}] crew={blue.CrewId} hop={hops} shots={shots} newPivot={firedFrom:F4} firstThrowHp={endDamage}");
            }
            finally
            {
                EventBus.Unsubscribe(BattleEvents.ActionSelected, Action);
                EventBus.Unsubscribe(BattleEvents.ThrowBegan, Begins);
                EventBus.Unsubscribe(BattleEvents.ThrowResolved, Resolved);
            }
        }

        static void Pose(CrewBase pawn, Vector3 root)
        {
            if (pawn.Body != null) pawn.Body.position = root;
            pawn.transform.position = root;
        }

        static void Place(CrewBase pawn, float x, float z)
        {
            var center = new Vector3(x, Top + pawn.WorldHalfExtents.y + .006f, z);
            Vector3 root = center - pawn.ColliderCenterOffset;
            if (pawn.Body != null) pawn.Body.position = root;
            pawn.transform.position = root;
        }
    }
}
