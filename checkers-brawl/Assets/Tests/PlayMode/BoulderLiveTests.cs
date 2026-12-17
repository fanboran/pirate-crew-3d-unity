using System.Collections;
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
    public sealed class BoulderLiveTests
    {
        const float Top = 17f;
        static readonly WaitForFixedUpdate Tick = new WaitForFixedUpdate();
        GameObject _deck;
        BattleController _battle;

        [UnitySetUp]
        public IEnumerator Setup()
        {
            HeadlessFrustumNoise.Suppress();
            PendingLevel.ClearPending();
            Assert.That(PendingLevel.SetPending(1), Is.True);
            yield return SceneManager.LoadSceneAsync(SceneNames.Battle);
            _battle = Object.FindObjectOfType<BattleController>();
            Assert.That(_battle, Is.Not.Null);
            _battle.GetTeam(0).AiControlled = false;
            _battle.GetTeam(1).AiControlled = false;
        }

        [UnityTearDown]
        public IEnumerator Clean()
        {
            PendingLevel.ClearPending();
            if (_deck != null) Object.Destroy(_deck);
            yield return null;
        }

        [UnityTest]
        public IEnumerator GroundPreviewUsesWhiteChevronsOnlyForTheRollingStone()
        {
            var world = _battle.PhysicsWorld;
            var center = new Vector3(world.WorldWidth * .5f, Top, world.WorldDepth * .5f);
            _deck = new GameObject("Boulder preview lane") { layer = BattleLayers.Terrain };
            _deck.transform.position = center - Vector3.up * .5f;
            _deck.AddComponent<BoxCollider>().size = new Vector3(20f, 1f, 5f);
            Physics.SyncTransforms();
            yield return Tick;
            var view = Object.FindObjectOfType<TrajectoryPreview>();
            Assert.NotNull(view);
            var options = new TrajectoryPreview.PreviewOptions
            {
                PhysicsWorld = world,
                HalfExtents = Vector3.one * ProjectileProfile.BoulderHalfSize,
                GravityY = StandardThrowRules.LaunchGravityY,
                StopOnContact = true,
                IgnoreObstacleId = _battle.GetTeam(0).FirstAlive().CrewId,
                Boulder = true,
            };
            Vector3 origin = center + Vector3.left * 6f + Vector3.up;
            Vector3 velocity = Vector3.right * 12f;
            var first = view.Show(origin, velocity, options);
            Assert.That(first.Kind, Is.EqualTo(BallisticHitKind.Floor));
            var mesh = view.transform.Find("TrajectoryArc").GetComponent<MeshFilter>().sharedMesh;
            Assert.IsTrue(HasRollInk(mesh), "落地后应有滚向箭头，不能只剩首触准星");
            options.Boulder = false;
            var ordinary = view.Show(origin, velocity, options);
            Assert.That(Vector3.Distance(ordinary.Point, first.Point), Is.LessThan(.001f));
            Assert.IsFalse(HasRollInk(mesh), "相同首触的普通投掷不应残留巨石箭头");
            view.Hide();
        }

        static bool HasRollInk(Mesh mesh)
        {
            foreach (var c in mesh.colors32)
                if (c.r == 255 && c.g == 255 && c.b == 255) return true;
            return false;
        }

        [UnityTest]
        public IEnumerator FactoryThrowRollsOnTerrainShovesOnlyTouchedPawnAndNeverDetonates()
        {
            BattlePhysicsWorld world = _battle.PhysicsWorld;
            float x = world.WorldWidth * .5f - 5f, z = world.WorldDepth * .5f;
            _deck = new GameObject("Boulder PhysX lane") { layer = BattleLayers.Terrain };
            _deck.transform.position = new Vector3(x + 5f, Top - .5f, z);
            _deck.AddComponent<BoxCollider>().size = new Vector3(16f, 1f, 5f);
            CrewBase caster = _battle.GetTeam(0).FirstAlive();
            CrewBase target = _battle.GetTeam(1).FirstAlive();
            CrewBase nearby = null;
            foreach (CrewBase pawn in _battle.GetTeam(1).Characters)
                if (pawn != target) { nearby = pawn; break; }
            Assert.That(nearby, Is.Not.Null);

            Place(caster, x, z);
            Place(target, x + 3.6f, z);
            Place(nearby, x + 3.6f, z + 1.8f);
            Physics.SyncTransforms();
            yield return Tick;
            yield return Tick;
            Assert.That(target.IsGrounded, Is.True, "fixture is a real collider on the battle Terrain layer");

            int damageCount = 0, blasts = 0;
            int targetHp = target.Health, nearHp = nearby.Health;
            target.HealthChanged += (_, __, ___) => damageCount++;
            void WatchExplosion(ProjectileDetonatedPayload detonation)
            {
                if (detonation.Weapon == WeaponId.Boulder) blasts++;
            }
            EventBus.Subscribe(BattleEvents.ProjectileDetonated, WatchExplosion);
            try
            {
                Assert.That(_battle.SpawnWeaponProjectiles(WeaponCatalog.Get(WeaponId.Boulder), caster,
                    StandardThrowRules.ThrowOrigin(caster.transform.position), new Vector3(12f, 0f, 0f)),
                    Is.EqualTo(1));
                WeaponProjectile rock = null;
                foreach (WeaponProjectile projectile in _battle.AllProjectiles)
                    if (projectile != null && projectile.WeaponId == WeaponId.Boulder) rock = projectile;
                Assert.That(rock, Is.Not.Null);
                Assert.That(rock.IsInFlight, Is.True);
                Assert.That(rock.TriggersOnBlast, Is.False);
                float targetStartX = target.PhysicsCenter.x;
                for (int i = 0; i < 25 && damageCount == 0; i++) yield return Tick;
                Assert.That(damageCount, Is.EqualTo(1), "本体接触后发真实伤害，不靠爆炸或假碰撞回调");
                Assert.That(target.Health, Is.LessThan(targetHp));
                Assert.That(nearby.Health, Is.EqualTo(nearHp));
                for (int i = 0; i < 5; i++) yield return Tick;
                Assert.That(target.PhysicsCenter.x, Is.GreaterThan(targetStartX + .10f));
                if (rock != null)
                    Assert.That(rock.transform.position.x, Is.LessThan(target.PhysicsCenter.x), "巨石不能穿过棋子");
                for (int i = 0; i < 160 && rock != null; i++) yield return Tick;
                Assert.That(rock == null, Is.True, "停下后必须真正退出回合，不留下不可见刚体");
                Assert.That(damageCount, Is.EqualTo(1));
                Assert.That(nearby.Health, Is.EqualTo(nearHp));
                Assert.That(blasts, Is.Zero);
            }
            finally
            {
                EventBus.Unsubscribe(BattleEvents.ProjectileDetonated, WatchExplosion);
            }
        }

        static void Place(CrewBase pawn, float x, float z)
        {
            Assert.That(pawn, Is.Not.Null);
            var center = new Vector3(x, Top + pawn.WorldHalfExtents.y + .006f, z);
            Vector3 root = center - pawn.ColliderCenterOffset;
            if (pawn.Body != null) pawn.Body.position = root;
            pawn.transform.position = root;
        }
    }
}
