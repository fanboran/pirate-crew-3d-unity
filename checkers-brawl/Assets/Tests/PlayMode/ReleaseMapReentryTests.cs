using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using CheckersBrawl.Ambient;
using CheckersBrawl.ArtReview;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Levels;
using CheckersBrawl.Battle.Terrain;
using CheckersBrawl.Core;
using CheckersBrawl.Roguelike;
using CheckersBrawl.SceneArt;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace CheckersBrawl.Tests
{
    public sealed class ReleaseMapReentryTests
    {
        string _previousSaveRoot;
        int _previousArtOverride;
        static readonly WaitForFixedUpdate PhysicsTick = new WaitForFixedUpdate();

        [UnitySetUp]
        public IEnumerator Setup()
        {
            HeadlessFrustumNoise.Suppress();
            HotSeatSession.Exit();
            RoguelikeRunApi.Reset();
            PendingLevel.ClearPending();
            _previousArtOverride = ArtReviewCaptureOverride.LevelNumber;
            ArtReviewCaptureOverride.LevelNumber = 0;
            yield return SceneFlowTests.LoadBootstrapperFresh();
            yield return SceneFlowTests.WaitForService<SaveManager>();
            var field = typeof(SaveManager).GetField("_saveRootPath", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null);
            _previousSaveRoot = (string)field.GetValue(SaveManager.Instance);
            // No fixture reads or writes the real user's slot files.
            SaveManager.Instance.SaveRootPath = Path.Combine(Path.GetTempPath(), "pc3d-release-map-" + Guid.NewGuid().ToString("N"));
            yield return InScene(SceneNames.MainMenu);
            Press("BattleButton");
            yield return InScene(SceneNames.LevelSelect);
        }

        [TearDown]
        public void Cleanup()
        {
            HotSeatSession.Exit();
            PendingLevel.ClearPending();
            RoguelikeRunApi.Reset();
            ArtReviewCaptureOverride.LevelNumber = _previousArtOverride;
            BattleApi.ForceResume();
            if (SaveManager.Instance != null) SaveManager.Instance.SaveRootPath = _previousSaveRoot;
        }

        [UnityTest]
        public IEnumerator MenuSwitchyardAndHotSeatAcrossMapsKeepTheActualTerrainRosterAndMode()
        {
            Press("FreeBattle7");
            yield return CheckBattle(7, false, 4, 4);
            EventBus.Publish(SceneEvents.GoBack);
            yield return InScene(SceneNames.LevelSelect);

            Press("HotSeatEntry");
            Assert.That(HotSeatSession.Active, Is.True);
            Press("FreeBattle8");
            yield return CheckBattle(8, true, 4, 4);
            EventBus.Publish(SceneEvents.GoBack);
            yield return InScene(SceneNames.LevelSelect);

            Press("FreeBattle7");
            yield return CheckBattle(7, true, 4, 4);
            var battle = Object.FindObjectOfType<BattleController>();
            var crossbar = Object.FindObjectOfType<SwitchyardCrossbar>();
            int phase = crossbar.Phase;
            var input = Object.FindObjectOfType<BattleInteractionController>();
            Assert.That(input.SelectUnit(battle.GetTeam(0).FirstAlive()), Is.True);
            BattleApi.EndGo();
            yield return WaitFor(() => battle.CurrentTeam?.TeamIndex == 1, "原生 L7 热座红交蓝");
            Assert.That(input.SelectUnit(battle.GetTeam(1).FirstAlive()), Is.True);
            BattleApi.EndGo();
            yield return WaitFor(() => battle.CurrentTeam?.TeamIndex == 0 && crossbar.Phase != phase,
                "第二轮真实切换 L7 活动平台");
            Assert.That(battle.AllCrews.Count(c => c.Alive), Is.EqualTo(8));
            EventBus.Publish(SceneEvents.GoBack);
            yield return InScene(SceneNames.LevelSelect);

            Press("BottomActions1");
            Assert.That(HotSeatSession.Active, Is.False);
            Press("FreeBattle1");
            yield return CheckBattle(1, false, 4, 3);
            EventBus.Publish(SceneEvents.GoBack);
            yield return InScene(SceneNames.LevelSelect);
            Press("FreeBattle7");
            yield return CheckBattle(7, false, 4, 4);
        }

        [UnityTest]
        public IEnumerator MissingSwitchyardKitFailsOnceDoesNotStartOrSpawnShoreLifeAndReturnsToPicker()
        {
            Press("FreeBattle7");
            yield return CheckBattle(7, false, 4, 4);
            var art = Object.FindObjectOfType<RuntimeSceneArt>();
            var field = typeof(RuntimeSceneArt).GetField("sceneKitCatalog", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null);
            var catalog = field.GetValue(art) as LevelSceneKitCatalog;
            Assert.That(catalog, Is.Not.Null);
            int index = catalog.kits.FindIndex(k => k != null && k.data?.levelNumber == 7);
            Assert.That(index, Is.GreaterThanOrEqualTo(0));
            LevelSceneKit kit = catalog.kits[index];
            EventBus.Publish(SceneEvents.GoBack);
            yield return InScene(SceneNames.LevelSelect);

            int errors = 0, start = 0, finish = 0;
            string reason = null;
            void Failure(string content) { errors++; reason = content; }
            void Started(BattleStartedPayload _) => start++;
            void Finished(MatchFinishedPayload _) => finish++;
            EventBus.Subscribe(BattleEvents.SetupFailed, Failure);
            EventBus.Subscribe(BattleEvents.BattleStarted, Started);
            EventBus.Subscribe(BattleEvents.MatchFinished, Finished);
            // Test injects only a missing catalog reference in memory. The original kit is restored in finally.
            catalog.kits.RemoveAt(index);
            try
            {
                LogAssert.Expect(LogType.Error, new Regex(@"[BattleSetup].*关卡 7.*出生点"));
                Press("FreeBattle7");
                yield return WaitFor(() => errors > 0, "正式套件故障没有通知", 9f);
                var broken = Object.FindObjectOfType<BattleController>();
                Assert.That(broken, Is.Not.Null);
                Assert.That(broken.SpawnFailed, Is.True);
                Assert.That(GameObject.Find("FieldSetupFailed"), Is.Not.Null, "装配失败时必须有可见的返回说明");
                Assert.That(broken.IsMatchOver, Is.False, "空世界不是真的败局");
                Assert.That(reason, Does.Contain("关卡 7").And.Contain("碰撞面"));
                var director = Object.FindObjectOfType<AmbientDirector>();
                Assert.That(director, Is.Not.Null);
                Assert.That(director.CrabCount + director.GullCount, Is.Zero);
                Assert.That(Object.FindObjectsOfType<FishSchoolAgent>().Length, Is.Zero);
                yield return InScene(SceneNames.LevelSelect);
                Assert.That(errors, Is.EqualTo(1));
                Assert.That(start, Is.Zero, "失败关不能广播伪开局");
                Assert.That(finish, Is.Zero, "失败关不能结算或扣复活");
            }
            finally
            {
                catalog.kits.Insert(index, kit);
                EventBus.Unsubscribe(BattleEvents.SetupFailed, Failure);
                EventBus.Unsubscribe(BattleEvents.BattleStarted, Started);
                EventBus.Unsubscribe(BattleEvents.MatchFinished, Finished);
            }

            Press("FreeBattle7");
            yield return CheckBattle(7, false, 4, 4);
        }

        static IEnumerator CheckBattle(int level, bool hotSeat, int redCount, int blueCount)
        {
            yield return InScene(SceneNames.Battle);
            var battle = Object.FindObjectOfType<BattleController>();
            Assert.That(battle, Is.Not.Null);
            Assert.That(battle.LevelNumber, Is.EqualTo(level));
            Assert.That(battle.SpawnFailed, Is.False, battle.SpawnFailureReason);
            Assert.That(BattleApi.IsBound && BattleApi.CurrentTeam.IsBound, Is.True);
            Assert.That(battle.GetTeam(0).AiControlled, Is.False);
            Assert.That(battle.GetTeam(1).AiControlled, Is.EqualTo(!hotSeat));
            Assert.That(HotSeatSession.InMatch, Is.EqualTo(hotSeat));
            Assert.That(BattleApi.IsPlayerRunBattle, Is.False);
            Assert.That(battle.GetTeam(0).Characters.Count, Is.EqualTo(redCount));
            Assert.That(battle.GetTeam(1).Characters.Count, Is.EqualTo(blueCount));
            Assert.That(battle.PhysicsWorld.TerrainCollision, Is.InstanceOf<SceneTerrainCollision>());
            var art = Object.FindObjectOfType<RuntimeSceneArt>();
            Assert.That(art.LastLevelNumber, Is.EqualTo(level));
            var legacy = Object.FindObjectOfType<AmbientDirector>();
            Assert.That(legacy.CrabCount + legacy.GullCount, Is.Zero);
            Assert.That(Object.FindObjectsOfType<FishSchoolAgent>().Length, Is.Zero);
            Assert.That(Object.FindObjectsOfType<SwitchyardCrossbar>().Length, Is.EqualTo(level == 7 ? 1 : 0));
            yield return WaitFor(() => battle.AllCrews.All(c => c.Alive && c.IsGrounded),
                $"L{level} 整队实际站到真平台");
            yield return PhysicsTick;
            Camera camera = Camera.main;
            Assert.That(camera, Is.Not.Null);
            Assert.That(battle.GetTeam(0).Characters.Any(c =>
            {
                Vector3 q = camera.WorldToViewportPoint(c.PhysicsCenter);
                return q.z > 0f && q.x > 0f && q.x < 1f && q.y > 0f && q.y < 1f &&
                    c.GetComponentsInChildren<Renderer>().Any(r => r.enabled && (camera.cullingMask & (1 << r.gameObject.layer)) != 0);
            }), Is.True, "相机里要真的有可渲染的红棋，不只检查对象数量");
            Debug.Log($"[ReleaseMapReentry] L{level} mode={(hotSeat ? "hotseat" : "cpu")} " +
                $"stand={redCount}+{blueCount} sceneArt={art.LastLevelNumber} noLegacyShore=true");
        }

        static void Press(string name)
        {
            var button = GameObject.Find(name)?.GetComponent<Button>();
            Assert.That(button != null && button.interactable, Is.True, "缺正式按钮：" + name);
            button.onClick.Invoke();
        }

        static IEnumerator InScene(string name) => WaitFor(() =>
            SceneManager.GetActiveScene().name == name && SceneLoader.Instance != null && !SceneLoader.Instance.IsLoading,
            "场景过渡到 " + name);

        static IEnumerator WaitFor(Func<bool> done, string reason, float seconds = 14f)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (!done() && Time.realtimeSinceStartup < end) yield return null;
            Assert.That(done(), Is.True, reason);
        }
    }
}
