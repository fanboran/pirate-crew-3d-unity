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
    public sealed class KnockbackSymmetryLiveTests
    {
        static readonly WaitForFixedUpdate Tick = new WaitForFixedUpdate();
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        const float Top = 14f;
        GameObject _deck;

        sealed class Sample
        {
            public Vector3 Origin, Launch, Contact, Velocity, Travel;
            public int Damage, Shots, Hits;
        }

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            if (_deck != null) Object.Destroy(_deck);
            PendingLevel.ClearPending();
            yield return null;
        }

        [UnityTest]
        public IEnumerator RedHandReplaysBlueTurnAgainstSamePawnWithAndWithoutArmor()
        {
            HeadlessFrustumNoise.Suppress();
            BattleApi.ForceResume();
            HotSeatSession.Exit();
            var blue = new Sample();
            var red = new Sample();
            var blueArmor = new Sample();
            var redArmor = new Sample();
            yield return Play(blue, false, null);
            yield return Play(red, false, blue);
            Compare(blue, red);
            yield return Play(blueArmor, true, null);
            yield return Play(redArmor, true, blueArmor);
            Compare(blueArmor, redArmor);
            Assert.That(Vector3.Distance(blue.Contact, blueArmor.Contact), Is.LessThan(.001f));
            Assert.AreEqual(blue.Damage, blueArmor.Damage);
            Assert.That(Vector3.Distance(blue.Velocity * .5f, blueArmor.Velocity), Is.LessThan(.002f));
            Assert.Less(blueArmor.Travel.x, blue.Travel.x);
        }

        static void Compare(Sample cpu, Sample hand)
        {
            Assert.Less(Vector3.Distance(cpu.Origin, hand.Origin), .001f);
            Assert.Less(Vector3.Distance(cpu.Launch, hand.Launch), .001f);
            Assert.Less(Vector3.Distance(cpu.Contact, hand.Contact), .001f);
            Assert.AreEqual(cpu.Damage, hand.Damage);
            Assert.Less(Vector3.Distance(cpu.Velocity, hand.Velocity), .002f);
            Assert.Less(Vector3.Distance(cpu.Travel, hand.Travel), .01f);
        }

        IEnumerator Play(Sample result, bool armor, Sample replay)
        {
            PendingLevel.ClearPending();
            Assert.IsTrue(PendingLevel.SetPending(1));
            yield return SceneManager.LoadSceneAsync(SceneNames.Battle);
            var battle = Object.FindObjectOfType<BattleController>();
            var turn = Object.FindObjectOfType<TurnManager>();
            var input = Object.FindObjectOfType<BattleInteractionController>();
            bool cpu = replay == null;
            var red = battle.GetTeam(0);
            var blue = battle.GetTeam(1);
            blue.AiControlled = cpu;
            CrewBase shooter = (cpu ? blue : red).FirstAlive(), victim = (cpu ? red : blue).FirstAlive();
            foreach (var pawn in battle.AllCrews)
                if (pawn != shooter && pawn != victim) pawn.SubtractHealth(pawn.Health);
            // 只留保底球。双方用同一预制体，在同一层，按同一方向投，排除地图左右不对称。
            // 不能只扣空金币：一号位还有坠星舱、投递鸥等真实可选候选。
            var bag = new WeaponInventory(new[] { new WeaponStack(WeaponId.Cannonball, 10) });
            typeof(CrewBase).GetField("_inventory", Private).SetValue(shooter, bag);
            Assert.IsTrue(shooter.Inventory.Contains(WeaponId.Cannonball));
            Assert.IsFalse(shooter.Inventory.Contains(WeaponId.Anchor));
            if (armor)
            {
                var shell = RoguelikeCatalog.GetAttachment(AttachmentId.ArmorShell);
                typeof(CrewBase).GetMethod("SetRunBonuses", Private).Invoke(victim,
                    new object[] { shell.MaxHealthBonus, false, shell.ReducesKnockback });
            }
            _deck = new GameObject("Knockback symmetry deck") { layer = BattleLayers.Terrain };
            _deck.transform.position = new Vector3(20f, Top - .5f, 15f);
            _deck.AddComponent<BoxCollider>().size = new Vector3(38f, 1f, 10f);
            Place(shooter, 8f);
            Place(victim, 16f);
            Physics.SyncTransforms();
            for (int i = 0; i < 50 && (i < 6 || battle.IsAnythingActive()); i++) yield return Tick;
            Assert.IsTrue(shooter.IsGrounded && victim.IsGrounded);
            Assert.IsFalse(battle.IsAnythingActive());
            Vector3 start = victim.transform.position;
            int health = victim.Health;
            void Released(float speed)
            {
                result.Shots++;
                var live = Object.FindObjectOfType<WeaponProjectile>();
                if (live == null || live.WeaponId != WeaponId.Cannonball) return;
                result.Origin = live.transform.position;
                result.Launch = (Vector3)typeof(WeaponProjectile).GetField("_velocity", Private).GetValue(live);
            }
            void Damaged(CrewDamagedPayload hit)
            {
                if (hit.CrewId != victim.CrewId) return;
                result.Hits++;
                result.Velocity = victim.CurrentVelocity;
            }
            void Burst(ProjectileDetonatedPayload hit)
            {
                if (hit.Weapon == WeaponId.Cannonball) result.Contact = hit.Position;
            }
            EventBus.Subscribe(BattleEvents.ShotReleased, Released);
            EventBus.Subscribe(BattleEvents.CrewDamaged, Damaged);
            EventBus.Subscribe(BattleEvents.ProjectileDetonated, Burst);
            try
            {
                if (cpu)
                {
                    turn.RequestEndTurn();
                    Assert.AreSame(blue, turn.CurrentTeam);
                }
                else
                {
                    Assert.AreSame(red, turn.CurrentTeam);
                    Assert.IsTrue(input.SelectUnit(shooter));
                    Assert.IsTrue(input.SelectWeapon(WeaponId.Cannonball));
                    if (AimModeRules.IsPoint(input.ActiveAimMode)) Assert.IsTrue(input.ToggleAimMode());
                    Assert.IsTrue(StandardThrowRules.TryReadWeaponParams(replay.Launch, out var hand));
                    // 唯一回填的是手动模式的三个输入值，仍从 HUD 确认入口扣费并发射。
                    typeof(BattleInteractionController).GetField("_params", Private).SetValue(input, hand);
                    input.ConfirmOperationFromUi();
                }
                for (int i = 0; i < 180 && result.Hits == 0; i++) yield return Tick;
                Assert.AreEqual(1, result.Hits);
                Assert.Greater(result.Launch.magnitude, 0f);
                Assert.Greater(result.Contact.y, Top);
                Assert.Greater(result.Velocity.x, 0f);
                for (int i = 0; i < 200 && (!victim.IsGrounded || victim.CurrentVelocity.sqrMagnitude > .0001f); i++)
                    yield return Tick;
                Assert.IsTrue(victim.Alive && victim.IsGrounded);
                Assert.LessOrEqual(victim.CurrentVelocity.sqrMagnitude, .0001f);
                Assert.AreEqual(1, result.Shots);
                result.Travel = victim.transform.position - start;
                result.Damage = health - victim.Health;
                Assert.Greater(result.Damage, 0);
                Assert.Greater(result.Travel.x, 0f);
                Debug.Log($"[Knockback] cpu={cpu} armor={armor} shot={result.Launch:F4} center={result.Contact-start:F4} " +
                    $"damage={result.Damage} deltaV={result.Velocity:F4} travel={result.Travel:F4}");
            }
            finally
            {
                EventBus.Unsubscribe(BattleEvents.ShotReleased, Released);
                EventBus.Unsubscribe(BattleEvents.CrewDamaged, Damaged);
                EventBus.Unsubscribe(BattleEvents.ProjectileDetonated, Burst);
            }
        }

        static void Place(CrewBase pawn, float x)
        {
            var root = new Vector3(x, Top + pawn.WorldHalfExtents.y + .006f, 15f) - pawn.ColliderCenterOffset;
            pawn.Body.position = root;
            pawn.transform.position = root;
        }
    }
}
