using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Levels;
using CheckersBrawl.Battle.Terrain;
using CheckersBrawl.Combat;
using CheckersBrawl.Core;
using CheckersBrawl.Data;
using CheckersBrawl.Roguelike;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace CheckersBrawl.Tests
{
    public sealed class InkBananaPlaybackTests
    {
        const string OptIn = "PC3D_L8_BANANA_REPLAY";
        static readonly Vector3 RecordedAim = new Vector3(42.33f, 5f, 30.60f);
        static readonly Vector3 RecordedRed0 = new Vector3(52.37f, 5.25f, 20.56f);
        static readonly Vector3 RecordedBlue1 = new Vector3(41.41f, 5.25f, 31.52f);
        static readonly BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        static readonly FieldInfo Position = typeof(WeaponProjectile).GetField("_position", Private);
        static readonly FieldInfo Velocity = typeof(WeaponProjectile).GetField("_velocity", Private);
        static string _saveRoot;

        [GameBootstrap(GameBootstrapPhase.Initialize, order: -90)]
        static void IsolateSave()
        {
            if (!Application.isBatchMode || Environment.GetEnvironmentVariable(OptIn) != "1") return;
            _saveRoot = Path.Combine(Path.GetTempPath(), "pc3d-ink-banana-save-" + Guid.NewGuid().ToString("N"));
            SaveManager.Instance.SaveRootPath = _saveRoot;
        }

        [UnityTest]
        public IEnumerator L08_InkBananaAtRecordedPointResolvesWithoutSecondClick()
        {
            if (Environment.GetEnvironmentVariable(OptIn) != "1")
                Assert.Ignore("只在隔离批处理启用 " + OptIn + "=1。");
            Assert.IsTrue(Application.isBatchMode, "不在用户交互进程复现。");
            HeadlessFrustumNoise.Suppress();
            AimMode? previousAim = null;
            int previousReview = ArtReview.ArtReviewCaptureOverride.LevelNumber;
            var evidence = new List<string>();
            string report = Path.Combine(Path.GetTempPath(), "pc3d-l8-banana-" + Guid.NewGuid().ToString("N") + ".tsv");
            BattleInteractionController input = null;
            ProjectileDetonatedPayload? explosion = null;
            void OnDetonation(ProjectileDetonatedPayload p)
            {
                if (p.Weapon == WeaponId.Banana) explosion = p;
            }
            EventBus.Subscribe(BattleEvents.ProjectileDetonated, OnDetonation);
            try
            {
                yield return SceneFlowTests.LoadBootstrapperFresh();
                yield return SceneFlowTests.WaitForService<SaveManager>();
                yield return SceneFlowTests.WaitForScene(SceneNames.MainMenu);
                yield return SceneFlowTests.WaitForTransitionEnd();
                Assert.IsNotNull(_saveRoot);
                Assert.AreEqual(_saveRoot, SaveManager.Instance.SaveRootPath,
                    "启动阶段必须使用独立空目录，不碰默认存档。");
                Assert.IsFalse(RoguelikeRunApi.HasPlayerRun || RoguelikeRunApi.BattleRequested);
                previousAim = AimSettings.Mode;
                AimSettings.SetCached(AimMode.Point);
                ArtReview.ArtReviewCaptureOverride.LevelNumber = 0;
                Assert.IsTrue(PendingLevel.SetPending(8));
                void SetHotseat(Scene scene, LoadSceneMode mode)
                {
                    if (scene.name != SceneNames.Battle) return;
                    var b = Object.FindObjectOfType<BattleController>();
                    if (b == null || b.LevelNumber != 8) return;
                    b.GetTeam(0).AiControlled = false;
                    b.GetTeam(1).AiControlled = false;
                }
                SceneManager.sceneLoaded += SetHotseat;
                try { yield return SceneManager.LoadSceneAsync(SceneNames.Battle, LoadSceneMode.Single); }
                finally { SceneManager.sceneLoaded -= SetHotseat; }
                yield return SceneFlowTests.WaitForTransitionEnd();

                var battle = Object.FindObjectOfType<BattleController>();
                input = Object.FindObjectOfType<BattleInteractionController>();
                Assert.IsNotNull(battle);
                Assert.IsNotNull(input);
                Assert.AreEqual(8, battle.LevelNumber);
                Assert.That(battle.PhysicsWorld.TerrainCollision, Is.InstanceOf<SceneTerrainCollision>());
                for (int i = 0; i < 60 && battle.IsAnythingActive(); ++i) yield return new WaitForFixedUpdate();
                Assert.IsFalse(battle.IsAnythingActive(), "开局未收敛，不能把出生问题当本次香蕉卡死。");
                var actor = battle.AllCrews.Single(c => c.CrewId == 0 && c.TeamIndex == 0);
                var enemy = battle.AllCrews.Single(c => c.CrewId == 1 && c.TeamIndex == 1);
                evidence.Add($"opening\tred0={V(actor.transform.position)}\tblue1={V(enemy.transform.position)}");
                Assert.That(Vector3.Distance(actor.transform.position, RecordedRed0), Is.LessThan(.20f), "开局红0与 R47 不同");
                Assert.That(Vector3.Distance(enemy.transform.position, RecordedBlue1), Is.LessThan(.20f), "开局蓝1与 R47 不同");
                Assert.IsTrue(actor.IsGrounded && enemy.IsGrounded);
                Assert.IsTrue(input.SelectUnit(actor));
                Assert.IsTrue(BattleApi.SelectWeapon((int)WeaponId.Banana));
                // 只代替无头进程的指针位置；仍走正式点瞄解算、预览、确认、扣弹和真实弹体。
                input.ReviewPointAimWorldTarget = RecordedAim;
                yield return null;
                yield return null;
                Assert.IsTrue(input.IsOperationActive);
                Assert.AreEqual(BallisticHitKind.Floor, input.AimImpactHit.Kind);
                evidence.Add($"aim\trequested={V(RecordedAim)}\tpreview={V(input.AimImpactHit.Point)}\tdt={F(Time.fixedDeltaTime)}");
                Assert.That(Vector3.Distance(input.AimImpactHit.Point, new Vector3(42.34f, 5.50f, 30.60f)),
                    Is.LessThan(.25f), "同坐标没有产生 R47 的第一碰撞，不能声称复现原发。");
                int uses = actor.Inventory.CountUses(WeaponId.Banana);
                BattleApi.ConfirmOperation();
                input.ReviewPointAimWorldTarget = null;
                Assert.AreEqual(uses - 1, actor.Inventory.CountUses(WeaponId.Banana));
                Assert.AreEqual(InteractionState.Executing, input.State);
                var shot = battle.AllProjectiles.Single(p => p != null && p.WeaponId == WeaponId.Banana);
                var world = battle.PhysicsWorld;
                var profile = ProjectileProfile.FromStats(WeaponCatalog.Get(WeaponId.Banana));
                var half = new Vector3(profile.HalfWidth, profile.HalfHeight, profile.HalfDepth);
                ProjectileContactRules.Resolve(WeaponId.Banana, out float friction, out float bounce);
                evidence.Add("step\taction\tactive\tprojectile_active\tactual_position\tactual_velocity\tnext_first_hit_prediction\tnext_hit_id\tnext_hit_normal");
                for (int frame = 0; frame < 400 && shot != null && !explosion.HasValue; ++frame)
                {
                    Vector3 p = (Vector3)Position.GetValue(shot), v = (Vector3)Velocity.GetValue(shot);
                    Vector3 p1 = p, v1 = v;
                    world.SimulateStep(ref p1, ref v1, half, StandardThrowRules.LaunchGravityY * profile.GravityScale,
                        Time.fixedDeltaTime, actor.CrewId, false, friction, bounce, out var anticipated);
                    evidence.Add($"{frame}\t{input.State}\t{battle.IsAnythingActive()}\t{shot.IsInFlight}\t{V(p)}\t{V(v)}"
                        + $"\t{anticipated.Kind}\t{anticipated.ObstacleId}\t{V(anticipated.Normal)}");
                    yield return new WaitForFixedUpdate();
                }

                evidence.Add($"projectile_end\tblast={(explosion.HasValue ? V(explosion.Value.Position) : "none")}\t"
                    + $"present={shot != null}\tactive={battle.IsAnythingActive()}\tstate={input.State}\ttimescale={F(Time.timeScale)}");
                if (shot != null && shot.IsInFlight && !explosion.HasValue)
                    Assert.Fail("原生香蕉出手后 400 个物理步仍在飞，未二次点击；" + report);
                Assert.IsTrue(explosion.HasValue, "R47 着地弹道预期静止引爆，不能用清除弹体伪造结案；" + report);
                for (int i = 0; i < 250 && input.State == InteractionState.Executing; ++i)
                    yield return new WaitForFixedUpdate();
                Assert.AreNotEqual(InteractionState.Executing, input.State, "爆炸之后正常回合仍须可继续。");
                evidence.Add("operation_settled\t" + input.State);
            }
            finally
            {
                EventBus.Unsubscribe(BattleEvents.ProjectileDetonated, OnDetonation);
                if (input != null) input.ReviewPointAimWorldTarget = null;
                ArtReview.ArtReviewCaptureOverride.LevelNumber = previousReview;
                if (previousAim.HasValue) AimSettings.SetCached(previousAim.Value);
                PendingLevel.ClearPending();
                File.WriteAllLines(report, evidence);
                Debug.Log("[InkBananaReplay] " + report);
            }
        }

        static string F(float n) => n.ToString("G9", CultureInfo.InvariantCulture);
        static string V(Vector3 v) => $"{F(v.x)},{F(v.y)},{F(v.z)}";
    }
}
