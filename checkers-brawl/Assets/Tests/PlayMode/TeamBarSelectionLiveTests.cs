using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Levels;
using CheckersBrawl.Core;
using CheckersBrawl.Data;
using CheckersBrawl.Rendering.Pixelart;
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

        // 第三章极夜的同一初始蓝席，单独核取景，不注入残局或把误点当成玩家没有炮线。
        [UnityTest]
        public IEnumerator PolarTeamBarPresentsRealBlueSeatsWithoutChangingTheActingPawn()
        {
            PendingLevel.ClearPending();
            Assert.That(PendingLevel.SetPending(6));
            yield return SceneManager.LoadSceneAsync(SceneNames.Battle);
            var battle = Object.FindObjectOfType<BattleController>();
            var hud = Object.FindObjectOfType<BattleHud>();
            var driver = Object.FindObjectOfType<BattleCameraDriver>();
            var input = Object.FindObjectOfType<BattleInteractionController>();
            float deadline = Time.realtimeSinceStartup + 12f;
            while (!BattleApi.CurrentTeam.IsBound || battle.IsAnythingActive())
            {
                Assert.Less(Time.realtimeSinceStartup, deadline);
                yield return null;
            }
            yield return null;
            Canvas.ForceUpdateCanvases();
            var own = battle.GetTeam(0).Characters[3];
            Click(hud, 0, 3);
            Assert.AreSame(own, input.SelectedCharacter);
            var cam = Camera.main;
            var pointer = new PointerEventData(EventSystem.current);
            var hits = new List<RaycastResult>();
            foreach (int slot in new[] { 1, 3, 0, 2 })
            {
                var foe = battle.GetTeam(1).Characters[slot];
                Assert.IsTrue(foe.Alive);
                Click(hud, 1, slot);
                float click = Time.realtimeSinceStartup;
                foreach (float at in new[] { .35f, 1.0f })
                {
                    while (Time.realtimeSinceStartup - click < at) yield return null;
                    Assert.AreSame(own, input.SelectedCharacter, "对手只可观看，不替换己方棋");
                    var body = foe.PhysicsCenter;
                    var point = cam.WorldToScreenPoint(body);
                    var center = PixelScaleContract.ViewToZoomed((Vector2)point, cam.pixelRect.center,
                        Mathf.Max(1, PixelartZoom.Current));
                    pointer.position = center;
                    EventSystem.current.RaycastAll(pointer, hits);
                    string blocked = "-";
                    foreach (var h in hits)
                        if (h.module is UnityEngine.UI.GraphicRaycaster)
                        {
                            blocked = $"{h.gameObject.transform.parent?.name}/{h.gameObject.name}";
                            break;
                        }
                    Ray ray = cam.ScreenPointToRay(point);
                    bool hit = battle.PhysicsWorld.Raycast(ray.origin, ray.direction, 500, out var surface,
                        out _, out bool wet, own.CrewId);
                    float distance = hit ? Vector3.Distance(body, surface) : float.PositiveInfinity;
                    string detail = $"[PolarBar] blue={foe.CrewId} t={Time.realtimeSinceStartup - click:F2} " +
                        $"world={body:F2} focus={driver.FocusPoint:F2} goal={driver.GoalPosition:F2} " +
                        $"pixel={center:F1} clip={point.z:F1} UI={blocked} first={surface:F2} water={wet} " +
                        $"distance={distance:F3} nearCenter={distance < .9f}";
                    Debug.Log(detail);
                    if (at >= 1.0f)
                    {
                        Assert.That(cam.pixelRect.Contains(center), detail);
                        Assert.That(point.z, Is.InRange(cam.nearClipPlane, cam.farClipPlane), detail);
                        Assert.AreEqual("-", blocked, detail);
                        Assert.That(distance, Is.LessThan(.9f), "镜头不能只居中却把主体藏在屋檐后。" + detail);
                        yield return DemoCapture.Observe($"polar-bar-{foe.CrewId}");
                    }
                }
            }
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
