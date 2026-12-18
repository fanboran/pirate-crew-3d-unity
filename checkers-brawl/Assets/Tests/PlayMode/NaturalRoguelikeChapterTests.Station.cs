using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using CheckersBrawl.Battle;
using CheckersBrawl.Core;
using CheckersBrawl.Data;
using CheckersBrawl.Data.Levels;
using TMPro;
using CheckersBrawl.Roguelike;
using CheckersBrawl.Rendering.Pixelart;
using CheckersBrawl.UI;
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
            VerifyFirstWinOpeningReceipt();
            if (ProbeStation) yield return VerifyTinyOpeningReceipt();
            yield return DemoCapture.Observe("station-01-receipt");
            yield return ClickStation("VisitStation");
            yield return Wait(() => BattleApi.Waystation != null, "没有找到可达的双向实台或驿站没有接入");
            var station = BattleApi.Waystation;
            Assert.IsTrue(BattleApi.IsMatchDecided);
            Assert.IsNull(FindRow("MinimapPanel"), "旧战斗小地图遮住了驿站战备栏");
            Assert.IsTrue(run.HasPendingLoot);
            Assert.IsNull(FindRow("StationConfirm"));
            foreach (int id in roster)
                Assert.NotNull(FindRow("StationPiece" + id), "战后名册缺少棋子" + id);
            string terms = StationChoiceText("StationLootTerms", "Caption");
            StringAssert.Contains("限领一件", terms);
            StringAssert.Contains($"挂件给{roster[0]}号", terms);
            StringAssert.Contains("点即领取", terms);
            string armor = StationChoiceText("StationHint", "Caption") +
                (FindRow("StationLootEffects") != null ? StationChoiceText("StationLootEffects", "Caption") : "");
            StringAssert.Contains("+" + RoguelikeCatalog.GetAttachment(AttachmentId.ArmorShell).MaxHealthBonus, armor);
            StringAssert.Contains("击退", armor);
            StringAssert.Contains("半", armor);
            yield return DemoCapture.Observe("station-02-rewards");
            if (ProbeStation) yield return CheckTinyStation("领奖", "StationLootArmorShell");
            else yield return ClickStation("StationLootArmorShell");
            Assert.IsFalse(run.HasPendingLoot);
            Assert.IsTrue(run.Pieces[0].HasAttachment(AttachmentId.ArmorShell));
            Assert.IsNull(FindRow("StationConfirm"));
            yield return DemoCapture.Observe("station-03-armored");
            yield return ClickStation("StationWorkshop");
            Assert.IsTrue(run.WorkshopPending);
            yield return DemoCapture.Observe("station-04-workshop");
            yield return CheckTinyStation("工坊");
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
            AssertStationMark(0, false);
            AssertStationMark(1, false);
            int choice = Environment.GetEnvironmentVariable("PC3D_NATURAL_ROGUE_ELITE") == "1" ? 1 : 0;
            int first = 1 - choice;
            if (run.PieceCount > 1)
            {
                yield return ClickStation("StationSwitch");
                Assert.AreEqual(1, station.Selected);
            }
            VerifyStationSignposts(run, doors, roster);
            Debug.Log($"[Waystation] 真胜入站，名册={string.Join(",", roster)} 复活={quota}，首棋领甲，工坊七骰，"
                + $"门={images[0].name}@{station.Door(0)} / {images[1].name}@{station.Door(1)}");
            yield return DemoCapture.Observe("station-05-two-gates");
            yield return CheckTinyStation("双门");
            if (ProbeStation) yield return StationInputCheck(station);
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
            Assert.AreEqual("去整备", FindRow("StationConfirm").GetComponent<Button>().GetComponentInChildren<TextMeshProUGUI>().text);
            if (FindRow("StationHint") != null)
                StringAssert.Contains("尚未开战", StationChoiceText("StationHint", "Caption"));
            if (ProbeStation) yield return CheckTinyStation("确认", "StationConfirm");
            else yield return ClickStation("StationConfirm");
            yield return SceneFlowTests.WaitForScene(SceneNames.LevelSelect);
            yield return SceneFlowTests.WaitForTransitionEnd();
            Assert.AreEqual(doors[choice].MapNumber, run.CurrentMapNumber);
            Assert.AreEqual(doors[choice].NodeType, run.CurrentNode);
            Assert.IsFalse(run.HasPendingRoute);
            yield return Wait(() => FindRow("EnterRunBattle") != null, "驿站确认没有回到原整备");
            yield return DemoCapture.Observe("station-08-ready");
            Debug.Log($"[Waystation] 已确认第{choice + 1}门，整备地图={run.CurrentMapNumber}，复活={run.ReviveQuota}");
        }

        static void VerifyFirstWinOpeningReceipt()
        {
            var last = RoguelikeRunApi.LastBattle;
            Assert.NotNull(last);
            var expected = RunOpeningUnlocks.Boots;
            if (last.ReviveQuotaSpent > 0) expected |= RunOpeningUnlocks.Dice;
            Assert.AreEqual(expected, last.EarnedOpenings);
            Assert.IsTrue(RoguelikeRunApi.OpeningAvailable(RunOpening.Boots));
            Assert.AreEqual(last.ReviveQuotaSpent > 0, RoguelikeRunApi.OpeningAvailable(RunOpening.Dice));
            var save = SaveManager.Instance.TryLoadSlotQuiet(RoguelikeUnlockStore.Slot);
            Assert.IsFalse(RoguelikeRunApi.HasUnsavedUnlocks);
            Assert.NotNull(save);
            Assert.AreEqual(RoguelikeRunApi.SaveUnlocks(), save.GetData(RoguelikeUnlockStore.Key));
            var hud = UnityEngine.Object.FindObjectOfType<BattleHud>();
            var receipt = (TextMeshProUGUI)typeof(BattleHud).GetField("settlementLinesText",
                BindingFlags.Instance | BindingFlags.NonPublic).GetValue(hud);
            StringAssert.Contains("解锁新开局 双跳", receipt.text);
            Assert.AreEqual(last.ReviveQuotaSpent > 0, receipt.text.Contains("七骰"));
            Debug.Log($"[Waystation] 首胜结算实显{expected}，真实消耗额度={last.ReviveQuotaSpent}，隔离存档已核");
        }

        static IEnumerator VerifyTinyOpeningReceipt()
        {
            var hud = UnityEngine.Object.FindObjectOfType<BattleHud>();
            const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
            var field = (RectTransform)typeof(BattleHud).GetField("_fieldViewport", instance).GetValue(hud);
            var card = (RectTransform)typeof(BattleHud).GetField("settlementCard", instance).GetValue(hud);
            var text = (TextMeshProUGUI)typeof(BattleHud).GetField("settlementLinesText", instance).GetValue(hud);
            var fit = typeof(BattleHud).GetMethod("FitSettlement", instance);
            Assert.NotNull(field);
            Assert.NotNull(card);
            var a = field.anchorMin;
            var b = field.anchorMax;
            var size = field.sizeDelta;
            var pos = field.anchoredPosition;
            try
            {
                field.anchorMin = field.anchorMax = Vector2.one * .5f;
                field.sizeDelta = new Vector2(160, 120);
                field.anchoredPosition = Vector2.zero;
                yield return null;
                fit.Invoke(hud, null);
                Canvas.ForceUpdateCanvases();
                Assert.That(card.rect.height, Is.LessThanOrEqualTo(120.5f), $"160×120 结算卡溢出 {card.rect}");
                var expected = text.GetPreferredValues(text.text, 4096, 4096);
                Assert.LessOrEqual(expected.x, text.rectTransform.rect.width + 1,
                    $"160×120 结算单字行溢出 {expected} / {text.rectTransform.rect.size}: " + text.text);
                StringAssert.Contains("解锁新开局", text.text);
                Debug.Log($"[Waystation] 160×120 真实结算容纳新选项，尺寸={card.rect.size}");
            }
            finally
            {
                field.anchorMin = a;
                field.anchorMax = b;
                field.sizeDelta = size;
                field.anchoredPosition = pos;
                fit.Invoke(hud, null);
            }
            yield return null;
        }

        static string StationChoiceText(string name, string label)
        {
            var group = FindRow(name);
            Assert.NotNull(group, name);
            var child = group.transform.Find(label);
            Assert.NotNull(child, name + "/" + label);
            return child.GetComponent<TextMeshProUGUI>().text;
        }

        static void VerifyStationSignposts(RoguelikeRunState run, RouteDoor[] doors, int[] roster)
        {
            StringAssert.Contains("清场", StationChoiceText("StationGate0", "GateGoal"));
            StringAssert.Contains("挂件", StationChoiceText("StationGate0", "GateReward"));
            string guardGoal = StationChoiceText("StationGate1", "GateGoal");
            StringAssert.Contains(roster[0] + "号", guardGoal, "护的是待出战的排首，不是当前试跳棋");
            if (roster.Length > 1) StringAssert.DoesNotContain(roster[1] + "号", guardGoal);
            StringAssert.Contains("清场", guardGoal);
            StringAssert.Contains("升骰", StationChoiceText("StationGate1", "GateReward"));
            foreach (var label in new[] { ("GateName", doors[0].MapNumber, 0), ("GateName", doors[1].MapNumber, 1) })
            {
                Assert.IsTrue(LevelAssetLibrary.TryGetLevel(label.Item2, out var level));
                StringAssert.Contains(level.displayName, StationChoiceText("StationGate" + label.Item3, label.Item1));
            }
            var root = FindRow("Waystation").GetComponent<RectTransform>();
            if (root.rect.width >= 340 && root.rect.height >= 190)
                for (int i = 0; i < doors.Length; i++)
                {
                    if (doors[i].Following.Left <= 0) continue;
                    string following = StationChoiceText("StationGate" + i, "GateFollowing");
                    foreach (int destination in new[] { doors[i].Following.Left, doors[i].Following.Right })
                    {
                        Assert.IsTrue(LevelAssetLibrary.TryGetLevel(destination, out var level));
                        StringAssert.Contains(level.displayName, following);
                    }
                }
            if (doors.All(d => d.Following.Left > 0))
                Assert.AreNotEqual(StationChoiceText("StationGate0", "GateFollowing"),
                    StationChoiceText("StationGate1", "GateFollowing"), "窄屏也应保留可区分的后继签");
            Assert.IsTrue(run.HasPendingRoute && run.CurrentLevel == 1 && FindRow("StationConfirm") == null,
                "两门同时可比较，但看牌、换棋都不预选门");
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
            AssertStationMark(gate, true);
            AssertStationMark(1 - gate, false);
            Debug.Log($"[Waystation] 第{station.Selected + 1}席落稳第{gate + 1}门 {station.Foot(station.Selected)}");
        }

        static void AssertStationMark(int gate, bool standing)
        {
            var world = BattleApi.Waystation.Door(gate);
            var camera = Camera.main;
            Vector3 target = camera.WorldToViewportPoint(world);
            var crop = PixelScaleContract.ViewToZoomed((Vector2)target, Vector2.one * .5f, Mathf.Max(1, PixelartZoom.Current));
            var mark = FindRow("Landing" + gate);
            string view = $"门{gate} {world} → 裁剪视口{crop} z={target.z:F2} 画幅{camera.pixelRect} 半高{camera.orthographicSize:F2}";
            Assert.NotNull(mark, "应有实际门区像素标记 " + view);
            Assert.IsTrue(target.z > 0f && crop.x > 0f && crop.x < 1f && crop.y > 0f && crop.y < 1f, view);
            var canvas = (RectTransform)FindRow("Waystation").transform;
            var rect = (RectTransform)mark.transform;
            var actual = (Vector2)canvas.InverseTransformPoint(rect.TransformPoint(rect.rect.center));
            var expected = canvas.rect.min + Vector2.Scale(canvas.rect.size, crop);
            Assert.Less(Vector2.Distance(expected, actual), 6f, "标记未跟真实投影 " + view);
            var images = mark.GetComponentsInChildren<Image>().Where(i => i.enabled && i.color.a > .98f).ToArray();
            Color32 tint = standing ? new Color32(255, 215, 100, 255) : new Color32(96, 223, 247, 255);
            Assert.AreEqual(standing ? 4 : 8, images.Count(i => ((Color32)i.color).Equals(tint)), "门区颜色/边缘数量");
            Assert.IsFalse(images.Any(i => i.raycastTarget), "门区标记不能遮住真实地面拾取");
        }

        static bool ProbeStation => Environment.GetEnvironmentVariable("PC3D_STATION_LAYOUT") == "1";

        // 附加边界验收与全程分开标记：只收放 HUD 逻辑视口，不写设置，不注入对局或改物理。
        static IEnumerator CheckTinyStation(string state, string click = null)
        {
            if (!ProbeStation) yield break;
            var root = (RectTransform)FindRow("Waystation").transform;
            var a = root.anchorMin;
            var b = root.anchorMax;
            var size = root.sizeDelta;
            var pos = root.anchoredPosition;
            try
            {
                root.anchorMin = root.anchorMax = Vector2.one * .5f;
                root.sizeDelta = new Vector2(160, 120);
                root.anchoredPosition = Vector2.zero;
                yield return null;
                yield return null;
                Canvas.ForceUpdateCanvases();
                var seen = new List<(string Name, Rect Box)>();
                var corners = new Vector3[4];
                foreach (var button in root.GetComponentsInChildren<Button>())
                {
                    var rect = (RectTransform)button.transform;
                    rect.GetWorldCorners(corners);
                    var low = root.InverseTransformPoint(corners[0]);
                    var high = root.InverseTransformPoint(corners[2]);
                    var box = Rect.MinMaxRect(low.x, low.y, high.x, high.y);
                    string context = $"160×120 {state} {button.name} {box}";
                    Assert.IsTrue(box.xMin >= -80.5f && box.xMax <= 80.5f && box.yMin >= -60.5f && box.yMax <= 60.5f,
                        "控件越界 " + context);
                    foreach (var other in seen)
                        Assert.IsFalse(box.Overlaps(other.Box), context + " 与 " + other.Name + " 重叠");
                    seen.Add((button.name, box));
                }
                Assert.Greater(seen.Count, 2, "控件不完整 " + state);
                foreach (var text in root.GetComponentsInChildren<TMPro.TextMeshProUGUI>())
                {
                    if (string.IsNullOrEmpty(text.text)) continue;
                    var needed = text.GetPreferredValues(text.text, 4096, 4096);
                    var rect = text.rectTransform.rect;
                    Assert.IsTrue(needed.x <= rect.width + 1 && needed.y <= rect.height + 1,
                        $"160×120 {state} 字形超格 {text.text} {needed} / {rect.size}");
                }
                if (click != null) yield return ClickStation(click);
                Debug.Log($"[WaystationCheck] 160×120 {state} {seen.Count} 控件不重叠，字形可容纳"
                    + (click != null ? "，真实点击 " + click : ""));
            }
            finally
            {
                if (root != null)
                {
                    root.anchorMin = a;
                    root.anchorMax = b;
                    root.sizeDelta = size;
                    root.anchoredPosition = pos;
                }
            }
            yield return null;
            yield return null;
        }

        static IEnumerator StationInputCheck(BattleWaystation station)
        {
            var input = UnityEngine.Object.FindObjectOfType<BattleInteractionController>();
            var old = station.Foot(station.Selected);
            var camera = Camera.main;
            // 从中央的实际地面取一个非门点；用屏幕像素走缩放、遮挡和正式地面拾取。
            yield return new WaitForSecondsRealtime(.45f);
            var mid = (station.Door(0) + station.Door(1)) / 2;
            var pixel = PixelScaleContract.ViewToZoomed((Vector2)camera.WorldToScreenPoint(mid),
                camera.pixelRect.center, Mathf.Max(1, PixelartZoom.Current));
            try
            {
                input.ReviewExecutingPointer = new BattleIntentFrame { PointerScreenPosition = pixel, PrimaryPressed = true };
                yield return null;
                input.ReviewExecutingPointer = null;
                Assert.IsTrue(station.Airborne, "中心可站面点击未起跳 " + pixel);
                yield return Wait(() => !station.Airborne, "站内点地未落稳");
                Assert.IsFalse(station.Rescued);
                Vector3 at = station.Foot(station.Selected);
                Assert.Greater(Vector3.Distance(at, old), .6f);
                Assert.AreEqual(-1, station.StandingAt);
                input.ReviewExecutingPointer = new BattleIntentFrame { PausePressed = true };
                yield return null;
                input.ReviewExecutingPointer = null;
                Assert.IsTrue(BattleApi.IsPaused);
                yield return CheckTinyStation("暂停");
                yield return ClickStation("StationSettings");
                yield return new WaitForSecondsRealtime(.38f);
                var stack = FindRow("BattleSettingsOverlay").GetComponent<UiModalStack>();
                Assert.IsTrue(stack.IsOpen && BattleApi.IsPaused);
                input.ReviewExecutingPointer = new BattleIntentFrame { PausePressed = true };
                yield return null;
                input.ReviewExecutingPointer = null;
                Assert.IsTrue(stack.IsOpen && BattleApi.IsPaused, "P 不应穿过设置");
                yield return DemoCapture.Observe("station-05b-settings");
                Assert.IsTrue(stack.HandleEscape());
                yield return new WaitForSecondsRealtime(.35f);
                Assert.IsTrue(BattleApi.IsPaused && !stack.IsOpen);
                yield return ClickStation("StationResume");
                Assert.IsFalse(BattleApi.IsPaused);
                Assert.AreEqual(at, station.Foot(station.Selected));
                Assert.IsNull(FindRow("StationConfirm"));
                Debug.Log($"[WaystationCheck] 点地 {pixel}: {old}→{at}，P 暂停/设置/返回位置不变");
            }
            finally { if (input != null) input.ReviewExecutingPointer = null; }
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
