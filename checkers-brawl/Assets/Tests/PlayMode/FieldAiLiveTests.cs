using System.Collections;
using System.Reflection;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Levels;
using CheckersBrawl.Core;
using CheckersBrawl.Data;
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
            Assert.That(battle.TryPlanFieldWeapon(shooter, WeaponId.Anchor, out _, out float plausible),
                Is.True, "本夹具必须真的有法术窗口");
            Assert.That(plausible, Is.GreaterThan(FieldWeaponRules.AnchorDamage));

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

        static void Place(CrewBase pawn, float x, float z)
        {
            var center = new Vector3(x, Top + pawn.WorldHalfExtents.y + .006f, z);
            Vector3 root = center - pawn.ColliderCenterOffset;
            if (pawn.Body != null) pawn.Body.position = root;
            pawn.transform.position = root;
        }
    }
}
