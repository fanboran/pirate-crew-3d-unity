using System.Collections;
using System.Reflection;
using NUnit.Framework;
using CheckersBrawl.Battle;
using CheckersBrawl.Core;
using CheckersBrawl.Rendering.Pixelart;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace CheckersBrawl.Tests
{
    /// <summary>
    /// 自由镜头输入 / 居中的 PlayMode 冒烟（不模拟点击、不依赖真实键鼠）：
    /// 测试旁路把 <see cref="BattleIntentFrame"/> 写进交互控制器的意图帧（生产采样路径不变），
    /// 在 Driver 的 LateUpdate 消费前生效，逐条钉住相机行为契约 #1 / #2 / #3 / #8。
    /// </summary>
    public class FreeCameraInputTests
    {
        const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

        BattleCameraDriver _driver;
        BattleInteractionController _interaction;
        BattleController _battle;
        IntentInjector _injector;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            HeadlessFrustumNoise.Suppress();
            PixelartZoom.Reset();
            yield return SceneManager.LoadSceneAsync(SceneNames.Battle);
            yield return null;
            yield return null;

            _driver = Object.FindObjectOfType<BattleCameraDriver>();
            _interaction = Object.FindObjectOfType<BattleInteractionController>();
            _battle = Object.FindObjectOfType<BattleController>();
            Assert.IsNotNull(_driver, "Battle 场景应有 BattleCameraDriver");
            Assert.IsNotNull(_interaction, "Battle 场景应有 BattleInteractionController");
            Assert.IsNotNull(_battle, "Battle 场景应有 BattleController");

            _injector = _driver.gameObject.AddComponent<IntentInjector>();
            _injector.Controller = _interaction;
            SetState(InteractionState.FreeCamera, null);
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            PixelartZoom.Reset();
            yield return null;
        }

        // ------------------------------------------------------------------
        // 键盘平移
        // ------------------------------------------------------------------

        [UnityTest]
        public IEnumerator Pan_MovesGoalAlongCameraGroundForward()
        {
            Vector3 before = _driver.GoalPosition;
            // Driver 的平移用内部 yaw 参数（不是 FocusYawDegrees：那个读数返回世界方位角，
            // 含 45° 基准朝向偏移）。反射读同一个参数，断言「前 = 沿 yaw 的画面纵深」。
            FieldInfo yawField = typeof(BattleCameraDriver).GetField("_yaw", PrivateInstance);
            Assert.IsNotNull(yawField, "BattleCameraDriver._yaw 字段不存在（实现漂移？）");
            float yaw = (float)yawField.GetValue(_driver);
            Vector3 expected = CameraFraming.PanDirection(0f, 1f, yaw);

            yield return InjectFor(new BattleIntentFrame { PanVertical = 1f }, 12);
            yield return null;

            Vector3 delta = _driver.GoalPosition - before;

            Assert.Greater(delta.magnitude, 0.1f, "键盘前移应推动焦点（批次里帧率很高，只验有位移 + 方向）");
            Assert.AreEqual(0f, delta.y, 1e-4f, "平移只在地面 XZ 平面");
            Assert.Greater(Vector3.Dot(delta.normalized, expected.normalized), 0.99f,
                "前移方向 = 相机朝向的地面投影（画面纵深）; delta=" + delta + " expected=" + expected);
        }

        [UnityTest]
        public IEnumerator Pan_ClampsGoalToArenaPlusTenMeters()
        {
            BattlePlan plan = _battle.Plan;
            Assert.IsNotNull(plan, "关卡计划应已生成");

            // 直接把目标推到场地外 500 米，再用一帧键盘输入触发钳制（不必跑几百帧）。
            SetPrivate(_driver, "_goalPosition",
                new Vector3(plan.WorldWidth + 500f, 0f, plan.WorldDepth + 500f));
            yield return InjectFor(new BattleIntentFrame { PanHorizontal = 1f }, 1);
            yield return null;

            Vector3 goal = _driver.GoalPosition;
            Assert.LessOrEqual(goal.x, plan.WorldWidth + 10f + 0.01f, "X 不得超过场地外扩 10 米");
            Assert.GreaterOrEqual(goal.x, -10f - 0.01f, "X 不得低于场地外扩 10 米");
            Assert.LessOrEqual(goal.z, plan.WorldDepth + 10f + 0.01f, "Z 不得超过场地外扩 10 米");
            Assert.GreaterOrEqual(goal.z, -10f - 0.01f, "Z 不得低于场地外扩 10 米");
        }

        // ------------------------------------------------------------------
        // 滚轮缩放
        // ------------------------------------------------------------------

        [UnityTest]
        public IEnumerator Zoom_WheelChangesTargetAndClampsToFour()
        {
            float before = PixelartZoom.Target;

            yield return InjectFor(new BattleIntentFrame { ZoomDelta = 1f }, 2);
            Assert.Greater(PixelartZoom.Target, before, "滚轮向上应放大目标值");
            Assert.GreaterOrEqual(PixelartZoom.Target, 1f);
            Assert.LessOrEqual(PixelartZoom.Target, PixelScaleContract.MaxZoom);

            yield return InjectFor(new BattleIntentFrame { ZoomDelta = 1f }, 30);
            Assert.AreEqual(PixelScaleContract.MaxZoom, PixelartZoom.Target, 1e-4f,
                "连续放大应被钳在上限 4");
        }

        // ------------------------------------------------------------------
        // 居中：选中单位 > 本回合行动单位；TurnStarted 不再迁镜
        // ------------------------------------------------------------------

        [UnityTest]
        public IEnumerator CenterRequest_PrefersSelectedUnit()
        {
            BattleTeam team = _battle.CurrentTeam;
            Assert.IsNotNull(team, "当前回合应有行动队");
            CrewBase acting = _battle.CurrentTurnCenterUnit;
            Assert.IsNotNull(acting, "当前回合应有行动单位");

            CrewBase selected = null;
            for (int i = 0; i < team.Characters.Count; i++)
            {
                CrewBase c = team.Characters[i];
                if (c != null && c.Alive && c != acting)
                {
                    selected = c;
                    break;
                }
            }
            Assert.IsNotNull(selected, "需要一个非行动单位来验证『选中优先』");

            SetState(InteractionState.SelectedIdle, selected);
            SetPrivate(_driver, "_goalPosition", new Vector3(0f, 0f, 0f));
            yield return null;

            EventBus.Publish(BattleEvents.CameraCenterRequested);
            yield return null;
            yield return null;

            Vector3 expected = CameraFraming.FocusTargetPoint(selected.transform.position);
            Assert.Less(Vector3.Distance(_driver.GoalPosition, expected), 0.01f,
                "有选中单位时居中目标 = 选中单位");
        }

        [UnityTest]
        public IEnumerator CenterRequest_FallsBackToActingUnit()
        {
            SetState(InteractionState.FreeCamera, null);
            CrewBase acting = _battle.CurrentTurnCenterUnit;
            Assert.IsNotNull(acting, "当前回合应有行动单位");

            SetPrivate(_driver, "_goalPosition", new Vector3(0f, 0f, 0f));
            yield return null;

            EventBus.Publish(BattleEvents.CameraCenterRequested);
            yield return null;
            yield return null;

            Vector3 expected = CameraFraming.FocusTargetPoint(acting.transform.position);
            Assert.Less(Vector3.Distance(_driver.GoalPosition, expected), 0.01f,
                "无选中时居中目标 = 当前回合行动单位");
        }

        [UnityTest]
        public IEnumerator LaterTurnStarted_DoesNotMoveGoal()
        {
            Vector3 before = _driver.GoalPosition;
            EventBus.Publish(BattleEvents.TurnStarted, new TurnStartedPayload(1, 2));
            yield return null;
            yield return null;

            Assert.Less(Vector3.Distance(before, _driver.GoalPosition), 0.001f,
                "非首个阵营回合不做自动开场分镜");
        }

        // ------------------------------------------------------------------
        // 选中只标记、不锁镜
        // ------------------------------------------------------------------

        [UnityTest]
        public IEnumerator SelectedIdle_PanCanLeaveSelectedUnitFocus()
        {
            BattleTeam team = _battle.CurrentTeam;
            Assert.IsNotNull(team, "当前回合应有行动队");
            CrewBase selected = team.FirstAlive();
            Assert.IsNotNull(selected, "当前回合应有存活单位");

            SetState(InteractionState.SelectedIdle, selected);
            Vector3 selectedFocus = CameraFraming.FocusTargetPoint(selected.transform.position);
            SetPrivate(_driver, "_goalPosition", selectedFocus);
            yield return null;

            yield return InjectFor(new BattleIntentFrame { PanVertical = 1f }, 10);
            yield return null;

            Assert.Greater(Vector3.Distance(_driver.GoalPosition, selectedFocus), 0.2f,
                "选中态键盘平移应能离开选中单位（不再是每帧锁定）");
        }

        [UnityTest]
        public IEnumerator OperationActive_PanAndOverview_Works()
        {
            BattleTeam team = _battle.CurrentTeam;
            Assert.IsNotNull(team, "当前回合应有行动队");
            CrewBase selected = team.FirstAlive();
            Assert.IsNotNull(selected, "当前回合应有存活单位");

            SetState(InteractionState.OperationActive, selected);
            EventBus.Publish(BattleEvents.CameraCenterRequested);
            for (int i = 0; i < 30 && _driver.CurrentOrthoScaleMultiplier >
                CameraFraming.DefaultOrthoScaleMultiplier + .025f; i++)
                yield return new WaitForSecondsRealtime(.02f);
            Vector3 startGoal = _driver.GoalPosition;
            Assert.AreEqual(CameraFraming.DefaultOrthoScaleMultiplier, _driver.CurrentOrthoScaleMultiplier, 0.05f,
                "战斗默认视野应处于中间态倍率（1.5× = 22.5m）");
            float baseOrtho = Camera.main.orthographicSize;

            yield return InjectFor(new BattleIntentFrame { PanVertical = 1f }, 10);
            yield return null;

            Assert.Greater(Vector3.Distance(_driver.GoalPosition, startGoal), 0.1f,
                "瞄准操作中键盘平移应保持开放，允许看清远距离落点");

            EventBus.Publish(BattleEvents.CameraOverviewToggleRequested);
            for (int i = 0; i < 30 && Camera.main.orthographicSize <= baseOrtho * 1.5f; i++)
                yield return new WaitForSecondsRealtime(0.02f);

            Assert.IsTrue(_driver.OverviewActive, "远景切换事件应进入 OverviewActive");
            Assert.Greater(Camera.main.orthographicSize, baseOrtho * 1.5f,
                "开启远景模式后正交视野应明显拉大");

            EventBus.Publish(BattleEvents.CameraOverviewToggleRequested);
            yield return null;
            Assert.IsFalse(_driver.OverviewActive, "再次切换应退出 OverviewActive");

            // 已经导航/切换过远景：自动拉远不能覆盖玩家的选择。
            EventBus.Publish(BattleEvents.OperationChanged,
                new OperationChangedPayload(selected.CrewId, true, Data.WeaponId.Cannon, true));
            yield return null;
            Assert.IsFalse(_driver.OverviewActive, "玩家手动接管后远距武器也不能自动拉远");
            EventBus.Publish(BattleEvents.OperationChanged,
                new OperationChangedPayload(selected.CrewId, true, Data.WeaponId.Cannon, false));
            EventBus.Publish(BattleEvents.CameraCenterRequested);
            yield return null;

            // 显式居中恢复自动；默认远距武器切入/退出仍能自动拉远还原。
            EventBus.Publish(BattleEvents.OperationChanged,
                new OperationChangedPayload(selected.CrewId, true, Data.WeaponId.Cannon, true));
            yield return null;
            Assert.IsTrue(_driver.OverviewActive, "远射程/全图类武器切入操作时应自动进入远景模式");

            EventBus.Publish(BattleEvents.OperationChanged,
                new OperationChangedPayload(selected.CrewId, true, Data.WeaponId.Cannon, false));
            yield return null;
            Assert.IsFalse(_driver.OverviewActive, "系统自动开启的远景在退出操作后应自动恢复");

            EventBus.Publish(BattleEvents.CameraOverviewToggleRequested);
            yield return null;
            Assert.IsTrue(_driver.OverviewActive);
            EventBus.Publish(BattleEvents.OperationChanged,
                new OperationChangedPayload(selected.CrewId, true, Data.WeaponId.Cannon, true));
            EventBus.Publish(BattleEvents.OperationChanged,
                new OperationChangedPayload(selected.CrewId, true, Data.WeaponId.Cannon, false));
            yield return null;
            Assert.IsTrue(_driver.OverviewActive, "玩家手动打开的远景退出操作后应继续保留");
            EventBus.Publish(BattleEvents.CameraOverviewToggleRequested);
        }

        [UnityTest]
        public IEnumerator CloudWalk_FirstSelectionKeepsBothTeamsOutOfHud()
        {
            if (_battle.LevelNumber != 1 || Camera.main.aspect < 1.25f)
                Assert.Ignore("本用例验证小地图宽画幅。狭长窗口、其他关允许采用局部对位。");
            CrewBase red = _battle.GetTeam(0).FirstAlive();
            Assert.IsNotNull(red);
            Vector3 focus = _driver.GoalPosition;
            Assert.That(_interaction.SelectUnit(red), Is.True);
            yield return new WaitForSecondsRealtime(.2f);

            AssertOpeningPawnsAreVisible();
            Assert.That(_driver.GoalPosition, Is.EqualTo(focus), "普通点选保留对阵镜头");
            Assert.That(_driver.OverviewActive, Is.False);
        }

        [UnityTest]
        public IEnumerator CloudWalk_CaptureResizeAndLocalHitKeepBothTeams()
        {
            if (_battle.LevelNumber != 1 || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                Assert.Ignore("切换取证 RT 的测试需要图形设备及正式云端漫步。");
            Camera camera = Camera.main;
            var previous = camera.targetTexture;
            var small = RenderTexture.GetTemporary(640, 480, 24);
            var large = RenderTexture.GetTemporary(1280, 720, 24);
            try
            {
                camera.targetTexture = small;
                yield return new WaitForSecondsRealtime(.32f);
                AssertOpeningPawnsAreVisible();
                float priorHeight = camera.orthographicSize * 2f;
                camera.targetTexture = large;
                yield return null;
                yield return null;
                Assert.That(camera.orthographicSize * 2f, Is.EqualTo(priorHeight).Within(1.1f),
                    "同一局换输出尺寸不得先跳成远景或推成特写");
                yield return new WaitForSecondsRealtime(.20f);

                CrewBase red = _battle.GetTeam(0).FirstAlive();
                Assert.That(red.SubtractHealth(11f), Is.False);
                // 不触发玩家投掷。已经看得清的近处受击不能把蓝方挤出对阵镜头。
                yield return new WaitForSecondsRealtime(.20f);
                AssertOpeningPawnsAreVisible();
                Assert.That(_driver.OverviewActive, Is.False);
            }
            finally
            {
                camera.targetTexture = previous;
                RenderTexture.ReleaseTemporary(small);
                RenderTexture.ReleaseTemporary(large);
            }
        }

        void AssertOpeningPawnsAreVisible()
        {
            int redVisible = 0;
            int blueVisible = 0;
            foreach (CrewBase pawn in _battle.AllCrews)
            {
                if (!pawn.Alive) continue;
                float extent = pawn.WorldHalfExtents.y;
                Vector3 floor = Camera.main.WorldToViewportPoint(pawn.PhysicsCenter - Vector3.up * extent);
                Vector3 head = Camera.main.WorldToViewportPoint(pawn.PhysicsCenter + Vector3.up * (extent + .26f));
                Assert.That(floor.z, Is.GreaterThan(0f), "棋子应在镜头前方");
                Assert.That(head.x, Is.InRange(.09f, .91f), "两队棋子不裁到两侧");
                Assert.That(floor.y, Is.GreaterThan(.16f), "脚下要露出才好判断落点和距离");
                Assert.That(head.y, Is.LessThan(.76f), "棋子头顶不能压在上方 HUD");
                if (pawn.TeamIndex == 0) redVisible++;
                else blueVisible++;
            }
            Assert.That(redVisible, Is.GreaterThan(0));
            Assert.That(blueVisible, Is.GreaterThan(0));
        }

        [UnityTest]
        public IEnumerator ActiveShot_ManualDragKeepsViewUntilExplicitCenter()
        {
            CrewBase actor = _battle.CurrentTurnCenterUnit;
            Assert.IsNotNull(actor);
            var jump = new ActionSelectedPayload(actor.CrewId, actor.TeamIndex, BattleActionKind.ThrowSelf);
            EventBus.Publish(BattleEvents.ActionSelected, jump);
            Assert.AreEqual(CameraFollowState.FollowProjectile, _driver.FollowState);

            yield return InjectFor(new BattleIntentFrame
            {
                MiddleDragHeld = true, MiddlePanDelta = new Vector2(21f, -8f)
            }, 2);
            Assert.IsTrue(_driver.IsManualCamera);
            Assert.AreEqual(CameraFollowState.None, _driver.FollowState);
            Vector3 ownedGoal = _driver.GoalPosition;
            EventBus.Publish(BattleEvents.TurnStarted, new TurnStartedPayload(2, 1));
            EventBus.Publish(BattleEvents.ActionSelected, jump);
            EventBus.Publish(BattleEvents.SelectionChanged, new SelectionChangedPayload(actor.CrewId, true));
            Assert.AreEqual(ownedGoal, _driver.GoalPosition);
            Assert.AreEqual(CameraFollowState.None, _driver.FollowState);

            EventBus.Publish(BattleEvents.CameraCenterRequested);
            Assert.IsFalse(_driver.IsManualCamera);
            EventBus.Publish(BattleEvents.ActionSelected, jump);
            Assert.AreEqual(CameraFollowState.FollowProjectile, _driver.FollowState);
        }

        // ------------------------------------------------------------------
        // 测试旁路
        // ------------------------------------------------------------------

        IEnumerator InjectFor(BattleIntentFrame frame, int frames)
        {
            _injector.Frame = frame;
            for (int i = 0; i < frames; i++)
                yield return null;
            _injector.Frame = default;
        }

        void SetState(InteractionState state, CrewBase selected)
        {
            SetPrivate(_interaction, "_state", state);
            SetPrivate(_interaction, "_selected", selected);
        }

        static void SetPrivate(object target, string name, object value)
        {
            FieldInfo field = target.GetType().GetField(name, PrivateInstance);
            Assert.IsNotNull(field, target.GetType().Name + "." + name + " 字段不存在（实现漂移？）");
            field.SetValue(target, value);
        }

        /// <summary>
        /// 在 Driver.LateUpdate 之前把意图帧写进交互控制器（-1000 保证先于默认执行序）。
        /// 只存在于测试程序集，不改变生产输入采样路径。
        /// </summary>
        [DefaultExecutionOrder(-1000)]
        sealed class IntentInjector : MonoBehaviour
        {
            public BattleInteractionController Controller;
            public BattleIntentFrame Frame;

            FieldInfo _intentField;

            void Awake()
            {
                _intentField = typeof(BattleInteractionController)
                    .GetField("_intent", BindingFlags.Instance | BindingFlags.NonPublic);
            }

            void LateUpdate()
            {
                if (Controller != null && _intentField != null)
                    _intentField.SetValue(Controller, Frame);
            }
        }
    }
}
