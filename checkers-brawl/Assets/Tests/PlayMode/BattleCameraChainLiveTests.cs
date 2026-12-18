using System.Collections;
using System.Linq;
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
            if (_input != null)
            {
                _input.ReviewPointAimScreenPosition = null;
                _input.ReviewPointAimWorldTarget = null;
            }
            BattleApi.ForceResume();
            PendingLevel.ClearPending();
        }

        [UnityTest]
        public IEnumerator BattleExitSurfacesUseActualWaterAndOnlyWaterGetsASplash()
        {
            // 七套资产的美术真值用于回归，不参与运行时路由。所有关的物理线都是相同高度。
            foreach (int map in new[] { 1, 5, 6, 7, 8, 9, 11 })
            {
                yield return LoadMap(map);
                bool water = map == 1 || map == 8 || map == 9;
                Assert.AreEqual(water, _battle.HasExitWater, $"L{map} 装配件的真实水面");
                var actor = _battle.GetTeam(0).FirstAlive();
                var before = actor.Health;
                CrewDiedPayload? seen = null;
                void Exit(CrewDiedPayload e) { if (e.CrewId == actor.CrewId) seen = e; }
                EventBus.Subscribe(BattleEvents.CrewDied, Exit);
                try
                {
                    Vector3 point = actor.transform.position;
                    point.y = _battle.WaterWorldY - .18f;
                    actor.transform.position = point;
                    Assert.IsTrue(actor.CheckWaterDeath(_battle.WaterWorldY));
                    Assert.IsTrue(seen.HasValue, $"L{map} 漏报出局");
                    Assert.AreEqual(water ? CrewExitKind.Water : CrewExitKind.Fall, seen.Value.Cause, $"L{map}");
                    Assert.AreEqual(before, seen.Value.RemainingHealth);
                    Assert.IsNotNull(GameObject.Find(water ? "棋子触点_Splash" : "棋子触点_Void"), $"L{map}");
                    Assert.IsNull(GameObject.Find(water ? "棋子触点_Void" : "棋子触点_Splash"), $"L{map}");
                }
                finally { EventBus.Unsubscribe(BattleEvents.CrewDied, Exit); }
            }
        }

        [UnityTest]
        public IEnumerator GullBodyStaysAtCenterAcrossFlightAndPause()
        {
            yield return LoadMap(1);
            var actor = _battle.GetTeam(0).Characters.First(c => c.Alive && c.Inventory.Contains(WeaponId.Seagull));
            Assert.IsTrue(_input.SelectUnit(actor));
            Assert.IsTrue(BattleApi.SelectWeapon((int)WeaponId.Seagull));
            // 从真实席位沿对角线指向远角。确认在「首边离场」规则下也有足够长的可测航程。
            var routePoint = new Vector3(.05f, 0f, .05f);
            Assert.IsTrue(_battle.TryPreviewGull(actor, routePoint, out var flight));
            Assert.Greater(flight.Length, _battle.PhysicsWorld.WorldWidth * .75f);
            _input.ReviewPointAimWorldTarget = routePoint;
            yield return null;
            Assert.IsTrue(_input.FieldTargetValid);
            EventBus.Publish(BattleEvents.CameraOverviewToggleRequested);
            Assert.IsTrue(_driver.IsManualCamera);
            BattleApi.ConfirmOperation();
            _input.ReviewPointAimWorldTarget = null;
            Assert.IsFalse(_driver.IsManualCamera);
            Assert.IsTrue(_battle.TryGetGullPosition(out var start));
            yield return new WaitForSeconds(.75f);
            BattleApi.Pause();
            Vector3 frozen = _driver.FocusPoint;
            yield return null;
            yield return null;
            Assert.Less(Vector3.Distance(_driver.FocusPoint, frozen), .001f);
            BattleApi.Resume();

            int samples = 0;
            float travel = 0f, deadline = Time.realtimeSinceStartup + 15f;
            while (_battle.TryGetGullPosition(out var current) && Time.realtimeSinceStartup < deadline)
            {
                // 协程在 LateUpdate 之前读：下一次恢复时比对上一次物理位置和已呈现的画面。
                yield return null;
                if (!_battle.TryGetGullPosition(out _)) break;
                travel = Vector3.Distance(start, current);
                Assert.Less(Vector3.Distance(_driver.FocusPoint, current), .1f, "不能跟随地面投影或上一枚果囊");
                samples++;
            }
            Assert.Greater(samples, 3);
            Assert.Greater(travel, _battle.PhysicsWorld.WorldWidth * .7f);
            Assert.IsFalse(_battle.TryGetGullPosition(out _), "离场后空中镜头应释放");
        }

        [UnityTest]
        public IEnumerator FixedPointerKeepsWorldContactWhileTheAimCameraMoves()
        {
            yield return LoadMap(1);
            CrewBase actor = _battle.GetTeam(0).FirstAlive();
            Assert.IsTrue(_input.SelectUnit(actor));
            EventBus.Publish(BattleEvents.CameraFocusRequested, actor.transform);
            yield return new WaitForSecondsRealtime(.65f);
            EventBus.Publish(BattleEvents.CameraOverviewToggleRequested);
            EventBus.Publish(BattleEvents.CameraOverviewToggleRequested);
            Assert.IsTrue(_driver.IsManualCamera);

            var rect = Camera.main.pixelRect;
            _input.ReviewPointAimScreenPosition = rect.center + Vector2.right * (rect.width * .18f);
            Assert.IsTrue(_input.SelectThrowSelf());
            if (!AimModeRules.IsPoint(_input.ActiveAimMode)) Assert.IsTrue(BattleApi.ToggleAimMode());
            Assert.IsFalse(_driver.IsManualCamera);
            Vector3 before = _driver.FocusPoint;
            yield return null;
            yield return null;
            Assert.AreNotEqual(BallisticHitKind.None, _input.AimImpactHit.Kind);
            Vector3 target = _input.AimTarget;
            var contact = _input.AimImpactHit;
            Vector3 end = contact.SurfacePoint != Vector3.zero ? contact.SurfacePoint : contact.Point;
            Vector3 delta = end - actor.PhysicsCenter;
            Assert.Greater(delta.magnitude, .5f);
            float start = Time.realtimeSinceStartup;
            do
            {
                yield return null;
                Assert.Less(Vector3.Distance(_input.AimTarget, target), .005f);
                Assert.Less(Vector3.Distance(_input.AimImpactHit.Point, contact.Point), .035f);
            } while (Time.realtimeSinceStartup - start < .65f);
            Vector3 lean = _driver.GoalPosition - actor.PhysicsCenter;
            Assert.Greater(Vector3.Dot(lean.normalized, delta.normalized), .999f);
            Assert.That(lean.magnitude / delta.magnitude, Is.InRange(.01f, .401f));
            Assert.Greater(Vector3.Distance(before, _driver.FocusPoint), .1f);
            Assert.IsTrue(FullyReadable(actor));
            EventBus.Publish(BattleEvents.CameraOverviewToggleRequested);
            Assert.IsTrue(_driver.IsManualCamera);
            Vector3 held = _driver.GoalPosition;
            _input.ReviewPointAimScreenPosition = rect.center;
            yield return null;
            yield return null;
            Assert.Less(Vector3.Distance(held, _driver.GoalPosition), .01f);
            _input.CancelOperation();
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
                EventBus.Publish(BattleEvents.CameraOverviewToggleRequested);
                Assert.IsTrue(_driver.IsManualCamera, "先自由看过地图，敌方接手时也要重新建立行动者");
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
            Vector3 seenFocus = _driver.FocusPoint;
            EventBus.Publish(BattleEvents.CameraOverviewToggleRequested);
            Assert.That(Vector3.Distance(_driver.GoalPosition, seenFocus), Is.LessThan(.02f),
                "接管从当前画面开始，不能退回击飞前的旧焦点");
            yield return null;
            Assert.IsTrue(_driver.IsManualCamera);
            Assert.That(_driver.ReactionCrewId, Is.EqualTo(-1));
        }

        [UnityTest]
        public IEnumerator WaterExitKeepsSplashThenPresentsAnUnselectedPawnForNewHumanTurn()
        {
            yield return LoadMap(8);
            var turns = Object.FindObjectOfType<TurnManager>();
            Assert.NotNull(turns);
            var red = _battle.GetTeam(0);
            _battle.GetTeam(1).AiControlled = false;
            turns.RequestEndTurn();
            Assert.AreEqual(1, turns.CurrentTeam.TeamIndex);
            var victim = red.FirstAlive();
            var world = _battle.PhysicsWorld;
            var corners = new[]
            {
                new Vector2(2f, 2f), new Vector2(2f, world.WorldDepth - 2f),
                new Vector2(world.WorldWidth - 2f, 2f),
                new Vector2(world.WorldWidth - 2f, world.WorldDepth - 2f),
            };
            bool IsWater(Vector2 q)
            {
                world.SampleSurfaceY(q.x, q.y, out bool wet, out bool absent);
                return wet || absent;
            }

            var isolated = corners.Where(IsWater).OrderByDescending(q =>
                red.Characters.Where(c => c != victim && c.Alive).Min(c =>
                    (new Vector2(c.PhysicsCenter.x, c.PhysicsCenter.z) - q).sqrMagnitude)).ToArray();
            Assert.That(isolated, Is.Not.Empty, "需要真实的场边水面");
            var xz = isolated[0];
            float top = world.WaterWorldY + 1.65f;
            _fixture = new GameObject("Temporary lip above real L8 water") { layer = BattleLayers.Terrain };
            _fixture.transform.position = new Vector3(xz.x, top - .5f, xz.y);
            var lip = _fixture.AddComponent<BoxCollider>();
            lip.size = new Vector3(2f, 1f, 2f);
            Vector3 pivot = new Vector3(xz.x, top + victim.WorldHalfExtents.y + .006f, xz.y) - victim.ColliderCenterOffset;
            if (victim.Body != null) victim.Body.position = pivot;
            victim.transform.position = pivot;
            Physics.SyncTransforms();
            for (int i = 0; i < 6; i++) yield return new WaitForFixedUpdate();
            Assert.IsTrue(victim.IsGrounded);
            EventBus.Publish(BattleEvents.CameraFocusRequested, victim.transform);
            yield return new WaitForSecondsRealtime(.65f);
            Assert.IsTrue(FullyReadable(victim));
            Assert.IsFalse(red.Characters.Any(c => c != victim && c.Alive && FullyReadable(c)),
                "夹具必须先复现退场镜头附近没有其他可点红棋");

            lip.enabled = false;
            Physics.SyncTransforms();
            float lostBy = Time.realtimeSinceStartup + 3f;
            while (victim.Alive && Time.realtimeSinceStartup < lostBy) yield return null;
            Assert.IsFalse(victim.Alive);
            Assert.IsTrue(victim.Drowned && !victim.WentOutOfBounds, "须走真实触水，而不是测试广播出局");
            Assert.That(_driver.ReactionCrewId, Is.EqualTo(victim.CrewId));
            turns.RequestEndTurn();
            Assert.AreSame(red, turns.CurrentTeam);
            float handoffStart = Time.realtimeSinceStartup;
            var card = GameObject.Find($"Impact_Exit_0_{victim.CrewId}")?.transform as RectTransform;
            Assert.IsNotNull(card, "真实落水必须有带棋号的出局牌");
            yield return new WaitForSecondsRealtime(.18f);
            var dock = card.anchoredPosition;
            Assert.That(dock.x, Is.InRange(card.rect.width * .5f, card.rect.width * .5f + 53.01f),
                "交给新一方时上一步出局签应立即停靠在左边，不随旧世界坐标滑过幸存棋");
            Assert.Greater(card.GetComponent<CanvasGroup>().alpha, .01f);
            Assert.That(_driver.ReactionCrewId, Is.EqualTo(victim.CrewId), "红方开回合不打断仍在播的入水尾奏");

            CrewBase found = null;
            while (Time.realtimeSinceStartup - handoffStart < 1.23f)
            {
                if (card.gameObject.activeInHierarchy)
                    Assert.That((card.anchoredPosition - dock).sqrMagnitude, Is.LessThan(.01f),
                        "退镜中旧出局签不再重投到棋场");
                found = red.Characters.FirstOrDefault(c => c.Alive && c.IsGrounded && FullyReadable(c));
                if (found != null) break;
                yield return null;
            }
            Assert.IsNotNull(found, "同一镜头应在红回合重新提供实际可读可选棋子，不永远停在水面");
            Assert.IsNull(red.SelectedCharacter, "摄影不能替玩家预选棋子");
            Assert.IsTrue(_input.SelectUnit(found));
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
