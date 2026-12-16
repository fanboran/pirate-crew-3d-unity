using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Levels;
using CheckersBrawl.Core;
using CheckersBrawl.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace CheckersBrawl.Tests
{
    public sealed class PauseSettingsPlayTests
    {
        string _previousRoot;
        AimMode _previousAim;
        bool _isolated;

        [UnitySetUp]
        public IEnumerator LoadMenu()
        {
            HeadlessFrustumNoise.Suppress();
            HotSeatSession.Exit();
            PendingLevel.ClearPending();
            yield return SceneFlowTests.LoadBootstrapperFresh();
            yield return SceneFlowTests.WaitForService<SaveManager>();
            var field = typeof(SaveManager).GetField("_saveRootPath", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(field);
            _previousRoot = (string)field.GetValue(SaveManager.Instance);
            _previousAim = AimSettings.Mode;
            SaveManager.Instance.SaveRootPath = Path.Combine(Path.GetTempPath(), "pc3d-overlay-" + Guid.NewGuid().ToString("N"));
            _isolated = true;
            AimSettings.SetCached(AimMode.Point);
            yield return Ready(SceneNames.MainMenu);
        }

        [TearDown]
        public void Unbind()
        {
            if (_isolated)
            {
                AimSettings.SetCached(_previousAim);
                if (SaveManager.Instance != null) SaveManager.Instance.SaveRootPath = _previousRoot;
            }
            BattleApi.ForceResume();
            PendingLevel.ClearPending();
            HotSeatSession.Exit();
        }

        [UnityTest]
        public IEnumerator SameNativeSettingsSheetChangesAimInTheSamePausedBattleAndEscReturnsOneLayer()
        {
            var menu = GameObject.Find("MenuWindow");
            Assert.That(menu, Is.Not.Null);
            Assert.That(menu.transform.localScale, Is.EqualTo(Vector3.one));
            Assert.That(GameObject.Find("PlayBorder"), Is.Null);
            Assert.That(Resources.Load<Texture2D>("MainMenu/TitleMark"), Is.Null);
            var labels = menu.GetComponentsInChildren<MaskableGraphic>()
                .Where(g => g.GetType().Name == "TextMeshProUGUI").ToArray();
            Assert.That(labels.Length, Is.GreaterThanOrEqualTo(3));
            foreach (var label in labels)
                Assert.That(new[] {8f,10f,12f,16f},
                    Does.Contain((float)label.GetType().GetProperty("fontSize").GetValue(label)), label.name);
            Press("SettingsButton");
            yield return Settled();
            var menuStack = Object.FindObjectOfType<UiModalStack>();
            Assert.IsTrue(menuStack.IsOpen);
            Press("SettingsBackButton");
            yield return Settled();
            Assert.IsFalse(menuStack.IsOpen);
            Press("BattleButton");
            yield return Ready(SceneNames.LevelSelect);
            var map = (RectTransform)GameObject.Find("FreeBattle7").transform;
            var view = map.GetComponentInParent<CheckersBrawl.UI.Controls.AseView>();
            // 小画布的第 7 关一开始在列表裁剪区域外。真实滚轮滚入后才派发屏幕点击。
            if (view != null)
            {
                for (int i = 0; i < 16; ++i)
                {
                    Vector2 p = view.Viewport.InverseTransformPoint(map.TransformPoint(map.rect.center));
                    if (view.Viewport.rect.Contains(p)) break;
                    view.ScrollByMessage(0f, p.y < view.Viewport.rect.yMin ? -1f : 1f);
                    yield return null;
                }
            }
            Press("FreeBattle7");
            yield return Ready(SceneNames.Battle);
            var battle = Object.FindObjectOfType<BattleController>();
            Assert.NotNull(battle);
            var start = battle.CurrentTeam;
            int count = battle.AllCrews.Count(c => c.Alive);
            var before = battle.AllCrews.Select(c => c.PhysicsCenter).ToArray();
            Assert.That(count, Is.EqualTo(8));
            BattleUiBridge.RequestOpenPause();
            yield return Settled();
            Assert.That(BattleApi.IsPaused && Mathf.Approximately(Time.timeScale, 0f), Is.True);
            Press("PauseSettingsButton");
            yield return Settled();
            var overlay = GameObject.Find("BattleSettingsOverlay");
            Assert.NotNull(overlay);
            var stack = overlay.GetComponent<UiModalStack>();
            Assert.That(stack.IsOpen, Is.True);
            Assert.That(Object.FindObjectOfType<MainMenuController>(), Is.Null, "不启动主菜单场景与管理循环");
            BattleUiBridge.RequestResumePause();
            Assert.That(BattleApi.IsPaused, Is.True, "不能穿过设置面板恢复对局");
            yield return DemoCapture.Observe("09-paused-settings");
            Press("SettingsPanel/SettingsCard/SettingsViewport/Rows/Row8/Option1");
            Assert.That(stack.HandleEscape(), Is.True);
            yield return Settled();
            Assert.That(BattleApi.BattleAimMode, Is.EqualTo(AimMode.Drag));
            Assert.That(BattleApi.IsPaused && !stack.IsOpen, Is.True);
            Assert.That(battle, Is.SameAs(Object.FindObjectOfType<BattleController>()));
            Assert.That(battle.CurrentTeam, Is.SameAs(start));
            CollectionAssert.AreEqual(before, battle.AllCrews.Select(c => c.PhysicsCenter).ToArray());
            Press("PauseSettingsButton");
            yield return Settled();
            Press("SettingsPanel/SettingsCard/SettingsViewport/Rows/Row8/Option0");
            Press("SettingsBackButton");
            yield return Settled();
            Assert.That(BattleApi.BattleAimMode, Is.EqualTo(AimMode.Point));
            Assert.IsTrue(BattleApi.IsPaused);
            Press("ResumeButton");
            Assert.IsFalse(BattleApi.IsPaused);
            yield return new WaitForFixedUpdate();
            Assert.That(battle.AllCrews.Count(c => c.Alive), Is.EqualTo(count));
            Assert.That(Object.FindObjectOfType<BattleInteractionController>().SelectUnit(start.FirstAlive()), Is.True);
        }

        static IEnumerator Ready(string name)
        {
            yield return SceneFlowTests.WaitForScene(name);
            yield return SceneFlowTests.WaitForTransitionEnd();
            yield return Settled();
        }

        static IEnumerator Settled()
        {
            yield return new WaitForSecondsRealtime(.40f);
            Canvas.ForceUpdateCanvases();
        }

        static void Press(string name)
        {
            var obj = GameObject.Find(name);
            Assert.That(obj, Is.Not.Null, name);
            var rect = (RectTransform)obj.transform;
            var canvas = obj.GetComponentInParent<Canvas>();
            var position = RectTransformUtility.WorldToScreenPoint(
                canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera,
                rect.TransformPoint(rect.rect.center));
            var pointer = new PointerEventData(EventSystem.current)
            {
                button = PointerEventData.InputButton.Left, position = position,
                pressPosition = position, eligibleForClick = true
            };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(pointer, hits);
            Assert.That(hits.Count, Is.GreaterThan(0), $"{name} 实际中心 {position} 未命中");
            pointer.pointerPressRaycast = pointer.pointerCurrentRaycast = hits[0];
            var target = ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject);
            Assert.That(target, Is.SameAs(obj), $"{name} 中心 {position} 被 {hits[0].gameObject.name} 遮挡");
            ExecuteEvents.Execute(target, pointer, ExecuteEvents.pointerDownHandler);
            ExecuteEvents.Execute(target, pointer, ExecuteEvents.pointerUpHandler);
            ExecuteEvents.Execute(target, pointer, ExecuteEvents.pointerClickHandler);
        }
    }
}
