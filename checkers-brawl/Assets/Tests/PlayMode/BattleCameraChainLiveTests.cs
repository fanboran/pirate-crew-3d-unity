using System.Collections;
using System.Linq;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Levels;
using CheckersBrawl.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace CheckersBrawl.Tests
{
    public sealed class BattleCameraChainLiveTests
    {
        BattleController _battle;
        BattleCameraDriver _driver;
        BattleInteractionController _input;
        GameObject _fixture;

        IEnumerator LoadMap(int map)
        {
            HeadlessFrustumNoise.Suppress();
            BattleApi.ForceResume();
            HotSeatSession.Exit();
            PendingLevel.ClearPending();
            Assert.IsTrue(PendingLevel.SetPending(map));
            yield return SceneManager.LoadSceneAsync(SceneNames.Battle);
            _battle = Object.FindObjectOfType<BattleController>();
            _driver = Object.FindObjectOfType<BattleCameraDriver>();
            _input = Object.FindObjectOfType<BattleInteractionController>();
            Assert.NotNull(_battle);
            Assert.NotNull(_driver);
            Assert.NotNull(_input);
            Assert.That(_battle.LevelNumber, Is.EqualTo(map));
            float end = Time.realtimeSinceStartup + 5f;
            while ((_battle.CurrentTeam == null || _battle.IsAnythingActive()) && Time.realtimeSinceStartup < end)
                yield return null;
            Assert.IsNotNull(_battle.CurrentTeam);
            Assert.IsFalse(_battle.IsAnythingActive());
        }

        [TearDown]
        public void Cleanup()
        {
            if (_fixture != null) Object.Destroy(_fixture);
            BattleApi.ForceResume();
            PendingLevel.ClearPending();
        }

        [UnityTest]
        public IEnumerator InkBlueActualActorCanBeReadBeforeItsFirstRealAction()
        {
            yield return LoadMap(8);
            Assert.IsTrue(_battle.GetTeam(1).AiControlled);
            int prepared = -1, actionCrew = -1;
            float prepareAt = -1f, actionAt = -1f, visibleBeforeRelease = 0f;
            void Preparation(int id)
            {
                if (prepared >= 0) return;
                prepared = id;
                prepareAt = Time.fixedTime;
            }
            void Action(ActionSelectedPayload p)
            {
                if (p.TeamIndex != 1 || p.Kind == BattleActionKind.EndGo || actionCrew >= 0) return;
                actionCrew = p.CrewId;
                actionAt = Time.fixedTime;
            }

            EventBus.Subscribe(BattleEvents.AiActionPreparing, Preparation);
            EventBus.Subscribe(BattleEvents.ActionSelected, Action);
            try
            {
                Assert.IsTrue(_input.SelectUnit(_battle.GetTeam(0).FirstAlive()));
                BattleApi.EndGo();
                float deadline = Time.realtimeSinceStartup + 7f;
                while (actionCrew < 0 && Time.realtimeSinceStartup < deadline)
                {
                    if (prepared >= 0)
                    {
                        Assert.That(_driver.PreparedCrewId, Is.EqualTo(prepared), "不得去找另一枚蓝棋来充镜头");
                        var shooter = _battle.GetTeam(1).Characters.First(c => c.CrewId == prepared);
                        if (FullyReadable(shooter)) visibleBeforeRelease += Time.unscaledDeltaTime;
                    }
                    yield return null;
                }
                Assert.That(prepared, Is.GreaterThanOrEqualTo(0), "实际 CPU 未发出准备");
                Assert.That(actionCrew, Is.EqualTo(prepared), "实际出手与准备主体不是同一人");
                Assert.That(actionAt - prepareAt, Is.GreaterThanOrEqualTo(.32f));
                Assert.That(visibleBeforeRelease, Is.GreaterThanOrEqualTo(.08f),
                    "应在飞行前先看见棋，不能从已经飞出的弹体补猜是谁");
            }
            finally
            {
                EventBus.Unsubscribe(BattleEvents.AiActionPreparing, Preparation);
                EventBus.Unsubscribe(BattleEvents.ActionSelected, Action);
            }
        }

        [UnityTest]
        public IEnumerator RealKnockbackKeepsOneFramingUntilSettleOrExit()
        {
            yield return LoadMap(1);
            var target = _battle.GetTeam(0).FirstAlive();
            var shooter = _battle.GetTeam(1).FirstAlive();
            _battle.GetTeam(1).AiControlled = false;
            float z = _battle.PhysicsWorld.WorldDepth * .5f;
            const float rimTop = 14f;
            // Fixture only raises one real bank and puts one selected pawn on it. The actual
            // explosion, PhysX terrain, water/arena loss and camera events are all production.
            _fixture = new GameObject("Camera reaction test bank") { layer = BattleLayers.Terrain };
            _fixture.transform.position = new Vector3(6.25f, rimTop - .5f, z);
            _fixture.AddComponent<BoxCollider>().size = new Vector3(8.5f, 1, 7f);
            Vector3 pivot = new Vector3(7.1f, rimTop + target.WorldHalfExtents.y + .006f, z) - target.ColliderCenterOffset;
            if (target.Body != null) target.Body.position = pivot;
            target.transform.position = pivot;
            Physics.SyncTransforms();
            for (int i = 0; i < 6; i++) yield return new WaitForFixedUpdate();
            Assert.IsTrue(target.IsGrounded);
            EventBus.Publish(BattleEvents.CameraFocusRequested, target.transform);
            yield return new WaitForSecondsRealtime(.52f);
            Assert.IsTrue(FullyReadable(target));
            Vector3 before = _driver.FocusPoint;

            var impact = _battle.ResolveExplosion(target.transform.position + Vector3.right * 1.10f, 85f, 52f, shooter);
            Assert.That(impact.HitCount, Is.GreaterThanOrEqualTo(1));
            Assert.That(target.IsBlastKnockback, Is.True);
            int lostIdentityFrames = 0, samples = 0;
            float firstStep = Time.realtimeSinceStartup, deadline = firstStep + 5f;
            while (target.Alive && (target.IsBlastKnockback || !target.IsGrounded) &&
                   Time.realtimeSinceStartup < deadline)
            {
                if (_driver.ReactionCrewId != target.CrewId) lostIdentityFrames++;
                samples++;
                yield return null;
            }
            Assert.That(Time.realtimeSinceStartup - firstStep, Is.LessThan(5f));
            Assert.That(samples, Is.GreaterThan(10), "夹具需真的完整飞行，不能在一帧内假落定");
            Assert.That(lostIdentityFrames, Is.Zero, "不能追半段后回原镜头，掉水了再找人");
            Assert.That(_driver.ReactionCrewId, Is.EqualTo(target.CrewId), "真实落点仍短暂停在同一个受击棋");
            Assert.That(Vector3.Distance(before, _driver.FocusPoint), Is.GreaterThan(1.5f));

            // The real overview command takes ownership even during this final hold.
            EventBus.Publish(BattleEvents.CameraOverviewToggleRequested);
            yield return null;
            Assert.IsTrue(_driver.IsManualCamera);
            Assert.That(_driver.ReactionCrewId, Is.EqualTo(-1));
        }

        static bool FullyReadable(CrewBase pawn)
        {
            var camera = Camera.main;
            var foot = camera.WorldToViewportPoint(pawn.PhysicsCenter - Vector3.up * pawn.WorldHalfExtents.y);
            var head = camera.WorldToViewportPoint(pawn.PhysicsCenter + Vector3.up * (pawn.WorldHalfExtents.y + .22f));
            return foot.z > camera.nearClipPlane && head.z < camera.farClipPlane &&
                CameraComposition.ActionSafeArea.Contains(foot) &&
                CameraComposition.ActionSafeArea.Contains(head);
        }
    }
}
