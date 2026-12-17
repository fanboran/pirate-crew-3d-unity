using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Levels;
using CheckersBrawl.Core;
using CheckersBrawl.Data;
using CheckersBrawl.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace CheckersBrawl.Tests
{
    public sealed class TeamBarSelectionLiveTests
    {
        [TearDown]
        public void CleanUp()
        {
            BattleApi.ForceResume();
            PendingLevel.ClearPending();
        }

        static void Click(BattleHud hud, int team, int slot)
        {
            var field = typeof(BattleHud).GetField(team == 0 ? "teamBarRed" : "teamBarBlue",
                BindingFlags.Instance | BindingFlags.NonPublic);
            var bar = (BattleHud.TeamBarView)field.GetValue(hud);
            var button = bar.segments[slot].button;
            var rect = (RectTransform)button.transform;
            var canvas = button.GetComponentInParent<Canvas>().rootCanvas;
            var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            var events = EventSystem.current;
            var pointer = new PointerEventData(events) { button = PointerEventData.InputButton.Left,
                position = RectTransformUtility.WorldToScreenPoint(camera, rect.TransformPoint(rect.rect.center)),
                eligibleForClick = true };
            var hits = new List<RaycastResult>();
            events.RaycastAll(pointer, hits);
            Assert.IsNotEmpty(hits);
            var target = ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject);
            Assert.AreSame(button.gameObject, target, $"席 {team}/{slot} 命中 {hits[0].gameObject.name}");
            ExecuteEvents.Execute(target, pointer, ExecuteEvents.pointerDownHandler);
            ExecuteEvents.Execute(target, pointer, ExecuteEvents.pointerUpHandler);
            ExecuteEvents.Execute(target, pointer, ExecuteEvents.pointerClickHandler);
        }

        [UnityTest]
        public IEnumerator VisibleOwnSeatSelectsThroughRealButtonsAndStillRespectTurnRules()
        {
            PendingLevel.ClearPending();
            Assert.That(PendingLevel.SetPending(1));
            yield return SceneManager.LoadSceneAsync(SceneNames.Battle);
            var battle = Object.FindObjectOfType<BattleController>();
            var hud = Object.FindObjectOfType<BattleHud>();
            var input = Object.FindObjectOfType<BattleInteractionController>();
            float deadline = Time.realtimeSinceStartup + 10;
            while (!BattleApi.CurrentTeam.IsBound || battle.IsAnythingActive())
            {
                Assert.Less(Time.realtimeSinceStartup, deadline);
                yield return null;
            }
            yield return null;
            Canvas.ForceUpdateCanvases();
            var red = battle.GetTeam(0);
            var blue = battle.GetTeam(1);
            Assert.IsFalse(BattleApi.Selection.HasUnit);
            Click(hud, 1, 0);
            Assert.IsFalse(BattleApi.Selection.HasUnit);
            Click(hud, 0, 1);
            Assert.AreSame(red.Characters[1], input.SelectedCharacter);
            Assert.IsTrue(BattleApi.Selection.IsSelectedIdle);
            Click(hud, 0, 0);
            Assert.AreSame(red.Characters[0], red.SelectedCharacter);
            Click(hud, 1, 0);
            Assert.AreSame(red.Characters[0], input.SelectedCharacter);
            Assert.IsTrue(BattleApi.SelectWeapon((int)WeaponId.Cannonball));
            Click(hud, 0, 2);
            Assert.AreSame(red.Characters[0], input.SelectedCharacter);
            Assert.IsTrue(BattleApi.Selection.IsOperationActive);
            BattleApi.CancelOperation();
            BattleApi.Pause();
            Assert.IsFalse(BattleApi.SelectFromTeamBar(BattleApi.Team(0).UnitAt(2)));
            BattleApi.Resume();
            blue.AiControlled = false;
            BattleApi.EndGo();
            while (BattleApi.CurrentTeam.TeamIndex != 1)
            {
                Assert.Less(Time.realtimeSinceStartup, deadline);
                yield return null;
            }
            yield return null;
            blue.AiControlled = true;
            Assert.IsFalse(BattleApi.SelectFromTeamBar(BattleApi.Team(1).UnitAt(1)));
            blue.AiControlled = false;
            Click(hud, 1, 1);
            Assert.AreSame(blue.Characters[1], input.SelectedCharacter, "热座必须切为实际蓝队选棋");
            Assert.IsTrue(input.SelectThrowSelf());
            input.ReviewPointAimWorldTarget = blue.Characters[1].transform.position + Vector3.right;
            yield return null;
            BattleApi.ConfirmOperation();
            while (!BattleApi.Selection.IsSelectedIdle)
            {
                Assert.Less(Time.realtimeSinceStartup, deadline, "真跳未落定");
                yield return null;
            }
            Assert.IsTrue(blue.Characters[1].CurrentAction.Thrown);
            Click(hud, 1, 0);
            Assert.AreSame(blue.Characters[1], input.SelectedCharacter, "跳后不能用顶栏解锁同棋");
            input.ReviewPointAimWorldTarget = null;
        }
    }
}
