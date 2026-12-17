using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using CheckersBrawl.Battle;
using CheckersBrawl.Core;
using CheckersBrawl.Data;
using CheckersBrawl.Roguelike;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CheckersBrawl.Tests
{
    public sealed partial class NaturalRoguelikeChapterTests
    {
        // 开关只改首胜回程；未胜照常进入失败/重开，既不注入终局也不缩短任何战斗。
        static IEnumerator VisitStationFromVictory(RoguelikeRunState run)
        {
            var prior = run.RouteDoors.Where(d => !d.IsWorkshop).Select(DoorSignature).ToArray();
            var roster = run.Pieces.Select(p => p.Id).ToArray();
            int quota = run.ReviveQuota;
            yield return Wait(() => FindRow("VisitStation") != null, "胜局未出现驿站按钮");
            yield return DemoCapture.Observe("station-01-receipt");
            yield return ClickStation("VisitStation");
            yield return Wait(() => BattleApi.Waystation != null, "没有找到可达的双向实台或驿站没有接入");
            var station = BattleApi.Waystation;
            Assert.IsTrue(BattleApi.IsMatchDecided);
            Assert.IsTrue(run.HasPendingLoot);
            Assert.IsNull(FindRow("StationConfirm"));
            foreach (int id in roster)
                Assert.NotNull(FindRow("StationPiece" + id), "战后名册缺少棋子" + id);
            yield return DemoCapture.Observe("station-02-rewards");
            yield return ClickStation("StationLootArmorShell");
            Assert.IsFalse(run.HasPendingLoot);
            Assert.IsTrue(run.Pieces[0].HasAttachment(AttachmentId.ArmorShell));
            Assert.IsNull(FindRow("StationConfirm"));
            yield return DemoCapture.Observe("station-03-armored");
            yield return ClickStation("StationWorkshop");
            Assert.IsTrue(run.WorkshopPending);
            yield return DemoCapture.Observe("station-04-workshop");
            yield return ClickStation("StationWorkshopDice");
            Assert.IsFalse(run.WorkshopPending);
            Assert.IsNull(FindRow("StationWorkshop"));
            Assert.AreEqual(7, run.Weapons.Single(w => w.WeaponId == RoguelikeWeaponId.GamblerDice).AmmoRemaining);
            CollectionAssert.AreEqual(prior, run.RouteDoors.Where(d => !d.IsWorkshop).Select(DoorSignature));
            var doors = run.RouteDoors.Where(d => !d.IsWorkshop).ToArray();
            var images = new List<Texture>();
            for (int i = 0; i < 2; i++)
            {
                var image = FindRow("StationGate" + i).GetComponentInChildren<RawImage>();
                Assert.NotNull(image);
                Assert.NotNull(image.texture);
                images.Add(image.texture);
            }
            Assert.AreNotSame(images[0], images[1]);
            int choice = Environment.GetEnvironmentVariable("PC3D_NATURAL_ROGUE_ELITE") == "1" ? 1 : 0;
            int first = 1 - choice;
            if (run.PieceCount > 1)
            {
                yield return ClickStation("StationSwitch");
                Assert.AreEqual(1, station.Selected);
            }
            Debug.Log($"[Waystation] 真胜入站，名册={string.Join(",", roster)} 复活={quota}，首棋领甲，工坊七骰，"
                + $"门={images[0].name}@{station.Door(0)} / {images[1].name}@{station.Door(1)}");
            yield return DemoCapture.Observe("station-05-two-gates");
            yield return ApproachGate(station, first);
            yield return DemoCapture.Observe("station-06-before-choice");
            if (run.PieceCount > 1)
            {
                yield return ClickStation("StationSwitch");
                Assert.AreEqual(-1, station.StandingAt);
                Assert.IsNull(FindRow("StationConfirm"), "不在门前的棋不能沿用上一枚的确认");
                for (int i = 0; i < run.PieceCount - 1; ++i) yield return ClickStation("StationSwitch");
                Assert.AreEqual(1, station.Selected);
                Assert.AreEqual(first, station.StandingAt);
            }
            yield return ApproachGate(station, choice);
            yield return DemoCapture.Observe("station-07-confirm");
            CollectionAssert.AreEqual(roster, run.Pieces.Select(p => p.Id));
            Assert.AreEqual(quota, run.ReviveQuota);
            Assert.IsTrue(run.HasPendingRoute);
            yield return ClickStation("StationConfirm");
            yield return SceneFlowTests.WaitForScene(SceneNames.LevelSelect);
            yield return SceneFlowTests.WaitForTransitionEnd();
            Assert.AreEqual(doors[choice].MapNumber, run.CurrentMapNumber);
            Assert.AreEqual(doors[choice].NodeType, run.CurrentNode);
            Assert.IsFalse(run.HasPendingRoute);
            yield return Wait(() => FindRow("EnterRunBattle") != null, "驿站确认没有回到原整备");
            yield return DemoCapture.Observe("station-08-ready");
            Debug.Log($"[Waystation] 已确认第{choice + 1}门，整备地图={run.CurrentMapNumber}，复活={run.ReviveQuota}");
        }

        static IEnumerator ApproachGate(BattleWaystation station, int gate)
        {
            yield return ClickStation("StationGate" + gate);
            Assert.IsTrue(station.Airborne);
            Assert.IsNull(FindRow("StationConfirm"), "起跳即撤回确认");
            yield return Wait(() => !station.Airborne, "跳跃没有落稳");
            Assert.AreEqual(gate, station.StandingAt,
                $"门{gate}脚下={station.Foot(station.Selected)} 目标={station.Door(gate)}");
            Assert.IsFalse(station.Rescued);
            Assert.NotNull(FindRow("StationConfirm"));
            Debug.Log($"[Waystation] 第{station.Selected + 1}席落稳第{gate + 1}门 {station.Foot(station.Selected)}");
        }

        static IEnumerator ClickStation(string name)
        {
            yield return Wait(() => FindRow(name) != null && FindRow(name).GetComponent<Button>().IsInteractable(),
                "未找到可操作的 " + name);
            yield return null;
            Canvas.ForceUpdateCanvases();
            var row = FindRow(name);
            var rect = (RectTransform)row.transform;
            var canvas = row.GetComponentInParent<Canvas>();
            Camera cam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            var center = RectTransformUtility.WorldToScreenPoint(cam, rect.TransformPoint(rect.rect.center));
            var pointer = new PointerEventData(EventSystem.current) { position = center, button = PointerEventData.InputButton.Left };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(pointer, hits);
            Assert.IsNotEmpty(hits, name + " 未命中 " + center);
            var owner = ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject);
            Assert.AreSame(row, owner, $"{name} 中心 {center} 被 {hits[0].gameObject.name} 遮挡");
            pointer.pointerCurrentRaycast = pointer.pointerPressRaycast = hits[0];
            Assert.IsTrue(ExecuteEvents.Execute(row, pointer, ExecuteEvents.pointerClickHandler), "点击未送达 " + name);
        }
    }
}
