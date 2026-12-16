using System;
using System.Collections;
using System.Collections.Generic;
using CheckersBrawl.UI.Controls;
using UnityEngine.EventSystems;
using CheckersBrawl.Battle;
using CheckersBrawl.Combat;
using CheckersBrawl.Core;
using CheckersBrawl.Data;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace CheckersBrawl.Tests
{
    public sealed class HotSeatPlayTests
    {
        [Test]
        public void HotSeatSeries_NoDuplicateResultsOrLeakedScore()
        {
            var series = new HotSeatSeries();
            Assert.IsFalse(series.Reserve(1));
            series.Begin();
            Assert.IsTrue(series.Reserve(1));
            Assert.IsFalse(series.BeginBattle(7));
            Assert.IsTrue(series.BeginBattle(1));
            Assert.IsTrue(series.Score(MatchOutcome.Team1Win));
            Assert.IsFalse(series.Score(MatchOutcome.Team1Win));
            Assert.IsTrue(series.BeginBattle(1));
            Assert.IsTrue(series.Score(MatchOutcome.Draw));
            series.ChooseMap();
            Assert.AreEqual((0, 1, 1), (series.RedWins, series.BlueWins, series.Draws));
            Assert.IsTrue(series.Reserve(5));
            Assert.IsTrue(series.BeginBattle(5));
            Assert.IsTrue(series.Score(MatchOutcome.Team0Win));
            series.Clear();
            Assert.IsFalse(series.Active);
            Assert.IsFalse(series.OwnsBattle(5));
            Assert.AreEqual((0, 0, 0), (series.RedWins, series.BlueWins, series.Draws));
        }

        [UnityTest]
        public IEnumerator HotSeat_OfficialPicker_BothPlayers_RealResults_AndCpuDefaults()
        {
            HeadlessFrustumNoise.Suppress();
            HotSeatSession.Exit();
            // 冷启动复用其他正式流程的入口。前一用例可留有常驻宿主，直接切场会销毁新副本。
            yield return SceneFlowTests.LoadBootstrapperFresh();
            yield return SceneReady(SceneNames.MainMenu);
            yield return Press("BattleButton");
            yield return SceneReady(SceneNames.LevelSelect);

            yield return Press("HotSeatEntry");
            yield return null;
            Assert.IsTrue(HotSeatSession.Active);
            foreach (int level in new[] { 1, 5, 6, 7, 8, 9, 11 })
                Assert.IsNotNull(GameObject.Find("FreeBattle" + level), "同机选择缺地图 " + level);
            yield return Press("FreeBattle1");
            yield return WaitFor(() => ReadyBattle(1), "热座第一场开局");

            var battle = Object.FindObjectOfType<BattleController>();
            var input = Object.FindObjectOfType<BattleInteractionController>();
            var red = Living(battle, 0);
            var blue = Living(battle, 1);
            Assert.IsFalse(battle.GetTeam(0).AiControlled);
            Assert.IsFalse(battle.GetTeam(1).AiControlled);
            Assert.IsFalse(BattleApi.IsPlayerRunBattle);
            Assert.IsFalse(input.SelectUnit(blue), "红方回合不能选蓝棋");
            Assert.IsTrue(input.SelectedCharacter == red || input.SelectUnit(red));
            Assert.IsTrue(input.EndGo());

            yield return WaitFor(() => BattleApi.CurrentTeam.IsBound && BattleApi.CurrentTeam.TeamIndex == 1,
                "红方结束后轮到蓝方");
            Assert.IsFalse(input.SelectUnit(red), "蓝方回合不能控制红棋");
            Assert.IsTrue(input.SelectedCharacter == blue || input.SelectUnit(blue), "蓝方必须经过原交互入口真选中自己棋子");
            Assert.IsTrue(input.SelectWeapon(WeaponId.Cannonball), "蓝方须能进入实有库存的武器交互");
            input.ReviewPointAimWorldTarget = red.transform.position;
            yield return null;
            input.ConfirmOperationFromUi();
            Assert.IsTrue(blue.WeaponFired, "蓝方确认必须真实发射，关闭 AI 不算通过");

            Eliminate(battle, 0);
            yield return Result(0, 1, 0);
            int previous = battle.GetInstanceID();
            yield return Press("SettlementRestartButton");
            yield return WaitFor(() => ReadyBattle(1) &&
                Object.FindObjectOfType<BattleController>().GetInstanceID() != previous, "同图重开");
            Assert.AreEqual(1, HotSeatSession.BlueWins, "重开不可清系列比分");

            // 物理对局同步全灭，胜负由 BattleController 收口；不伪造 MatchFinished。
            battle = Object.FindObjectOfType<BattleController>();
            Eliminate(battle, 0);
            Eliminate(battle, 1);
            yield return Result(0, 1, 1);

            yield return Press("SettlementBackButton");
            yield return SceneReady(SceneNames.LevelSelect);
            Assert.IsTrue(HotSeatSession.Active);
            Assert.AreEqual(1, HotSeatSession.Draws);
            yield return Press("FreeBattle5");
            yield return WaitFor(() => ReadyBattle(5), "换同一套关卡资源的第二张图");
            battle = Object.FindObjectOfType<BattleController>();
            Assert.IsFalse(battle.GetTeam(1).AiControlled);
            Eliminate(battle, 1);
            yield return Result(1, 1, 1);

            yield return Press("HotSeatExit");
            yield return SceneReady(SceneNames.LevelSelect);
            Assert.IsFalse(HotSeatSession.Active);
            Assert.AreEqual((0, 0, 0), (HotSeatSession.RedWins, HotSeatSession.BlueWins, HotSeatSession.Draws));
            yield return Press("FreeBattle1");
            yield return WaitFor(() => ReadyBattle(1), "退出热座后的普通自由战");
            Assert.IsTrue(Object.FindObjectOfType<BattleController>().GetTeam(1).AiControlled,
                "单人自由战不能继承蓝方真人");
            Assert.IsFalse(BattleApi.IsPlayerRunBattle);
        }

        [UnityTearDown]
        public IEnumerator CleanUp()
        {
            HotSeatSession.Exit();
            BattleApi.ForceResume();
            yield return null;
        }

        static CrewBase Living(BattleController battle, int team)
        {
            foreach (var unit in battle.GetTeam(team).Characters)
                if (unit != null && unit.Alive) return unit;
            Assert.Fail("没有可操作棋子：" + team);
            return null;
        }

        static void Eliminate(BattleController battle, int team)
        {
            foreach (var unit in battle.GetTeam(team).Characters)
                if (unit != null && unit.Alive) unit.SubtractHealth(unit.Health);
        }

        static IEnumerator Result(int red, int blue, int draw)
        {
            yield return WaitFor(() => GameObject.Find("HotSeatExit") != null, "原结算面板出现");
            Assert.AreEqual((red, blue, draw), (HotSeatSession.RedWins, HotSeatSession.BlueWins, HotSeatSession.Draws));
            var label = GameObject.Find("SettlementLines")?.GetComponent("TextMeshProUGUI");
            Assert.IsNotNull(label);
            StringAssert.Contains($"红方 {red}    蓝方 {blue}    平局 {draw}", (string)label.GetType().GetProperty("text").GetValue(label));
        }

        // 通过真实 UGUI 射线点按；同一行若尚不在遮罩范围内，先滚到它。
        static IEnumerator Press(string name)
        {
            var button = GameObject.Find(name)?.GetComponent<Button>();
            Assert.That(button != null && button.interactable, Is.True, "没有可点击入口：" + name);
            var rect = (RectTransform)button.transform;
            var canvas = rect.GetComponentInParent<Canvas>();
            Assert.IsNotNull(canvas);
            Assert.IsNotNull(EventSystem.current);
            Canvas.ForceUpdateCanvases();
            var view = rect.GetComponentInParent<AseView>();
            if (view != null)
            {
                var viewport = view.Viewport;
                float y = viewport.InverseTransformPoint(rect.TransformPoint(rect.rect.center)).y;
                view.SetViewScroll(view.ViewScroll + new Vector2Int(0, Mathf.RoundToInt(viewport.rect.center.y - y)));
                yield return null;
            }

            float until = Time.realtimeSinceStartup + 3f;
            var hits = new List<RaycastResult>();
            do
            {
                var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
                var center = RectTransformUtility.WorldToScreenPoint(camera, rect.TransformPoint(rect.rect.center));
                var ev = new PointerEventData(EventSystem.current)
                {
                    button = PointerEventData.InputButton.Left, position = center, pressPosition = center,
                    eligibleForClick = true
                };
                EventSystem.current.RaycastAll(ev, hits);
                var first = hits.Count > 0 ? hits[0].gameObject : null;
                if (first != null && ExecuteEvents.GetEventHandler<IPointerClickHandler>(first) == button.gameObject)
                {
                    ev.pointerCurrentRaycast = ev.pointerPressRaycast = hits[0];
                    ev.pointerPress = ExecuteEvents.ExecuteHierarchy(first, ev, ExecuteEvents.pointerDownHandler);
                    Assert.That(ev.pointerPress, Is.SameAs(button.gameObject), name + " 无真实按下事件");
                    ExecuteEvents.Execute(ev.pointerPress, ev, ExecuteEvents.pointerUpHandler);
                    Assert.IsTrue(ExecuteEvents.Execute(ev.pointerPress, ev, ExecuteEvents.pointerClickHandler),
                        name + " 点击未被接收");
                    Debug.Log($"[HotSeat] {name} 屏幕首命中 {center}");
                    yield break;
                }
                if (Time.realtimeSinceStartup >= until)
                    Assert.Fail($"按钮 {name} 位于 {center}，实际首命中 {first?.name ?? "空"}");
                yield return null;
            } while (true);
        }

        static bool ReadyBattle(int level)
        {
            var battle = Object.FindObjectOfType<BattleController>();
            return InScene(SceneNames.Battle) && battle != null && battle.LevelNumber == level &&
                BattleApi.IsBound && BattleApi.CurrentTeam.IsBound;
        }

        static bool InScene(string name) => SceneManager.GetActiveScene().name == name &&
            SceneLoader.Instance != null && !SceneLoader.Instance.IsLoading;

        static IEnumerator SceneReady(string scene) => WaitFor(() => InScene(scene), "加载 " + scene);

        static IEnumerator WaitFor(Func<bool> ready, string what)
        {
            float end = Time.realtimeSinceStartup + 25f;
            while (!ready() && Time.realtimeSinceStartup < end) yield return null;
            Assert.IsTrue(ready(), what);
        }
    }
}
