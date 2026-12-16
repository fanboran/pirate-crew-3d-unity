using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Levels;
using CheckersBrawl.Core;
using CheckersBrawl.Data;
using CheckersBrawl.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace CheckersBrawl.Tests
{
    public sealed class WeaponRackLiveTests
    {
        const string Prefix = "WeaponCell_";

        [UnityTest]
        public IEnumerator FormalRack_AllOwnedItemsReachableByRealPointer_ResizeCancelAndCommit()
        {
            HeadlessFrustumNoise.Suppress();
            int oldScale = PixelScaleService.AppliedUnit;
            AimMode oldAim = AimSettings.Mode;
            HotSeatSession.Exit();
            try
            {
                yield return SceneFlowTests.LoadBootstrapperFresh();
                yield return SceneFlowTests.WaitForScene(SceneNames.MainMenu);
                yield return SceneFlowTests.WaitForTransitionEnd();
                Assert.That(PendingLevel.SetPending(1), Is.True);
                EventBus.Publish(SceneEvents.ChangeScene, SceneNames.Battle);
                yield return SceneFlowTests.WaitForScene(SceneNames.Battle);
                yield return SceneFlowTests.WaitForTransitionEnd();
                var battle = Object.FindObjectOfType<BattleController>();
                var input = Object.FindObjectOfType<BattleInteractionController>();
                var hud = Object.FindObjectOfType<BattleHud>();
                Assert.NotNull(battle);
                Assert.NotNull(input);
                Assert.NotNull(hud);
                Assert.That(battle.LevelNumber, Is.EqualTo(1));
                yield return Until(() => BattleApi.CurrentTeam.IsBound && BattleApi.CurrentTeam.TeamIndex == 0 &&
                    !battle.IsAnythingActive() && battle.AllCrews.Count > 0 &&
                    battle.AllCrews.All(c => c.Alive && c.IsGrounded), "正式开局未站稳");

                var red = battle.GetTeam(0).Characters.Where(c => c.Alive).ToArray();
                Assert.That(red.Length, Is.EqualTo(4));
                var canvas = hud.GetComponentInParent<Canvas>();
                Assert.NotNull(canvas);
                var panel = canvas.GetComponentsInChildren<RectTransform>(true).Single(t => t.name == "WeaponPanel");
                var frame = (RectTransform)panel.parent;
                var map = (RectTransform)canvas.GetComponentInChildren<BattleMinimap>(true).transform;
                var viewport = SharedViewport(canvas, frame, map);
                var jump = FindButton(panel, "ThrowSelfButton");
                var end = FindButton(panel, "EndGoButton");
                var center = FindButton(frame, "CenterButton");
                var overview = FindButton(frame, "OverviewButton");
                var ids = ((WeaponId[])Enum.GetValues(typeof(WeaponId))).Where(WeaponAvailability.IsPlayable).ToArray();
                CollectionAssert.IsSubsetOf(new[] { WeaponId.Anchor, WeaponId.TidalWave, WeaponId.WoodenCrate,
                    WeaponId.GunpowderBarrel }, red.SelectMany(c => ids.Where(c.Inventory.Contains)).Distinct().ToArray(),
                    "指定配装须由真实开局发放");
                AimSettings.SetCached(AimMode.Drag);

                yield return FitViewport(viewport, canvas, 1920, 1080, 2);
                foreach (var pawn in red)
                {
                    SelectUnit(input, pawn);
                    yield return Until(() => Ready(panel), "开局库存栏真正展开");
                    var initial = ids.Where(id => pawn.Inventory.CountUses(id) > 0).ToArray();
                    Assert.That(initial.Length, Is.GreaterThanOrEqualTo(2));
                    CollectionAssert.AreEqual(initial, VisibleCells(panel), "开局物品和可见按钮不一致");
                    Assert.That(panel.GetComponentsInChildren<PawnPortraitAnimator>(false), Is.Empty,
                        "左下不能回流旧头像");
                    Assert.That(panel.rect.width, Is.LessThanOrEqualTo(Mathf.Max(149f, 76f + initial.Length * 31f)),
                        "稀疏真实库存不应拖出无内容长条");
                    foreach (var id in initial) CheckStock(panel, canvas, pawn, id);
                }

                var actor = red.First(c => c.Inventory.CountUses(WeaponId.Dynamite) != int.MaxValue);
                var gifts = ids.Where(id => !actor.Inventory.Contains(id)).ToList();
                gifts.AddRange(Enumerable.Repeat(WeaponId.Dynamite, 12));
                // 只在开局口径验完后，用生产入库流水构造满背包，不代替实际触箱的独立验证。
                var receipt = new SupplyReceipt();
                Assert.That(receipt.TryStart(actor.Inventory, gifts, .35f), Is.True);
                Assert.That(receipt.Tick(.35f, out var awarded), Is.True);
                Assert.That(awarded.Count, Is.EqualTo(gifts.Count));
                Assert.That(actor.Inventory.CountUses(WeaponId.Dynamite), Is.GreaterThanOrEqualTo(12));
                SelectUnit(input, red.First(c => c != actor));
                SelectUnit(input, actor);
                yield return Until(() => Ready(panel), "正式库存界面重开");
                CollectionAssert.AreEqual(ids, VisibleCells(panel), "宽画布应一次显示所有可用项");
                var previous = FindButton(panel, "InventoryPrevious");
                var next = FindButton(panel, "InventoryNext");
                CheckHiddenPager(previous, canvas);
                CheckHiddenPager(next, canvas);

                // 720p 两个常用倍数都保留小地图，顶部板不压实际行动热区。
                foreach (int scale in new[] { 2, 3 })
                {
                    yield return FitViewport(viewport, canvas, 1280, 720, scale);
                    Assert.That(map.Find("Plate").gameObject.activeInHierarchy, Is.True);
                    AssertSeparated((RectTransform)map.Find("Plate"), panel, viewport);
                    CheckSquare(center, canvas);
                    CheckSquare(overview, canvas);
                    Hit(jump, canvas);
                    Hit(end, canvas);
                }

                yield return FitViewport(viewport, canvas, 640, 480, 4);
                Assert.That(map.Find("Plate").gameObject.activeInHierarchy, Is.False,
                    "超矮屏须真实让出地图区域，不能由不可见穿透掩盖重叠");
                var round = (RectTransform)map.Find("Round");
                Assert.That(round.gameObject.activeInHierarchy, Is.True, "上部压缩仍保留回合目标");
                AssertSeparated(round, panel, viewport);
                var jumpAt = Center(jump, canvas);
                var endAt = Center(end, canvas);
                Assert.That(ShownPager(previous) && !previous.IsInteractable(), Is.True,
                    "窄画布第一页禁止上一页");
                var cancel = FindButton(frame, "CancelOperationButton");
                var confirm = FindButton(frame, "ConfirmOperationButton");
                var operation = (RectTransform)cancel.transform.parent;
                var seen = new List<WeaponId>();
                bool hoverVerified = false;
                while (true)
                {
                    var shown = VisibleCells(panel);
                    Assert.That(shown, Is.Not.Empty, "分页不能空白");
                    Assert.That(shown.All(id => !seen.Contains(id)), Is.True, "翻页必须前进且不重复物品");
                    seen.AddRange(shown);
                    Assert.That(Vector2.Distance(Center(jump, canvas), jumpAt), Is.LessThan(1f), "跳跃钮不随页移动");
                    Assert.That(Vector2.Distance(Center(end, canvas), endAt), Is.LessThan(1f), "结束钮不随页移动");
                    Hit(jump, canvas);
                    Hit(end, canvas);

                    foreach (var id in shown)
                    {
                        CheckStock(panel, canvas, actor, id);
                        int before = actor.Inventory.CountUses(id);
                        var slot = Cell(panel, id);
                        RectTransform tooltip = null;
                        if (!hoverVerified)
                        {
                            var pointer = Hit(slot, canvas);
                            ExecuteEvents.ExecuteHierarchy(pointer.pointerCurrentRaycast.gameObject, pointer,
                                ExecuteEvents.pointerEnterHandler);
                            yield return Until(() => canvas.transform.Find("BattleWeaponTooltip") != null,
                                "指针悬停真实道具格应出现提示");
                            tooltip = (RectTransform)canvas.transform.Find("BattleWeaponTooltip");
                            Assert.That(LabelText(tooltip, "Name"), Is.EqualTo(UiTextRules.WeaponName(id)));
                            Assert.That(LabelText(tooltip, "Use"), Is.EqualTo(UiTextRules.WeaponDescription(id)));
                            CheckInside(tooltip, frame, "边角的提示不能漏到画布外");
                            Assert.That(!tooltip.GetComponent<CanvasGroup>().blocksRaycasts, Is.True);
                            hoverVerified = true;
                        }
                        Click(slot, canvas);
                        if (tooltip != null) Assert.That(tooltip.gameObject.activeInHierarchy, Is.False,
                            "指针下单关闭提示，不应剩下浮层压住战场");
                        AssertOperation(input, actor, id);
                        yield return Until(() => Ready(operation), "操作窗真正展开");
                        Assert.That(operation.localScale, Is.EqualTo(Vector3.one), "改档必须按原生像素落点排版");
                        Assert.That(operation.GetComponentsInChildren<PawnPortraitAnimator>(false), Is.Empty,
                            "瞄准窗也不重绘头像");
                        CheckInside((RectTransform)cancel.transform, frame, "撤回钮必须完整留在 640×480");
                        CheckInside((RectTransform)confirm.transform, frame, "确认钮必须完整留在 640×480");
                        Click(cancel, canvas);
                        Assert.That(input.IsOperationActive, Is.False, "点撤回必须退出光标：" + id);
                        Assert.That(actor.Inventory.CountUses(id), Is.EqualTo(before), "撤回不能消耗库存：" + id);
                        Assert.That(actor.WeaponFired, Is.False, "撤回不能提交行动：" + id);
                        yield return Until(() => Ready(panel), "撤回后库存栏重新展开");
                        CollectionAssert.AreEqual(shown, VisibleCells(panel), "撤回不能丢当前页：" + id);
                    }

                    if (!next.IsInteractable()) break;
                    Click(next, canvas);
                    yield return null;
                }

                CollectionAssert.AreEqual(ids, seen, "白名单全体须能经真实翻页并点击开瞄准");
                Assert.That(previous.IsInteractable() && !next.IsInteractable(), Is.True, "已到合法末页");
                var last = VisibleCells(panel);
                Click(previous, canvas);
                yield return null;
                Assert.That(VisibleCells(panel).Intersect(last), Is.Empty);
                Click(next, canvas);
                yield return null;
                CollectionAssert.AreEqual(last, VisibleCells(panel));

                yield return FitViewport(viewport, canvas, 1280, 720, 4);
                Assert.That(VisibleCells(panel), Is.Not.Empty, "从末页改档不可卡在空页");
                yield return FitViewport(viewport, canvas, 1920, 1080, 2);
                CollectionAssert.AreEqual(ids, VisibleCells(panel));
                CheckHiddenPager(previous, canvas);
                CheckHiddenPager(next, canvas);
                yield return FitViewport(viewport, canvas, 640, 480, 4);
                Assert.That(ShownPager(previous) && !previous.IsInteractable(), Is.True);
                while (!VisibleCells(panel).Contains(WeaponId.Dynamite))
                {
                    Assert.That(ShownPager(next) && next.IsInteractable(), Is.True, "缩放后仍应能翻到有库存的风铃");
                    Click(next, canvas);
                    yield return null;
                }

                int charges = actor.Inventory.CountUses(WeaponId.Dynamite);
                Click(Cell(panel, WeaponId.Dynamite), canvas);
                AssertOperation(input, actor, WeaponId.Dynamite);
                yield return Until(() => Ready(operation), "最窄画布确认窗展开");
                Click(confirm, canvas);
                Assert.That(actor.WeaponFired, Is.True, "实点确认必须出手，不只打开界面");
                Assert.That(actor.Inventory.CountUses(WeaponId.Dynamite), Is.EqualTo(charges - 1));
                Assert.That(battle.AllProjectiles.Count, Is.GreaterThan(0), "战场必须收到真实弹体");
                Debug.Log($"[WeaponRackLive] {seen.Count} items, three viewports, cancel paths and real launch");
            }
            finally
            {
                PixelScaleService.SetScale(oldScale);
                AimSettings.SetCached(oldAim);
                PendingLevel.ClearPending();
                BattleApi.ForceResume();
            }
        }

        static RectTransform SharedViewport(Canvas canvas, RectTransform field, RectTransform minimap)
        {
            Assert.That(field.parent, Is.SameAs(minimap.parent), "生产棋盘 HUD 与地图是同画布兄弟层");
            var layers = new[] { field, minimap }.OrderBy(t => t.GetSiblingIndex()).ToArray();
            int index = layers[0].GetSiblingIndex();
            var view = (RectTransform)new GameObject("LiveHudViewport", typeof(RectTransform)).transform;
            view.SetParent(canvas.transform, false);
            view.SetSiblingIndex(index);
            // 同时装入上下层并保持真实排序，缩小宿主也不能把小地图留在不同的画幅坐标系。
            foreach (var layer in layers) layer.SetParent(view, false);
            return view;
        }

        static void AssertSeparated(RectTransform upper, RectTransform orders, RectTransform viewport)
        {
            var a = new Vector3[4];
            var b = new Vector3[4];
            upper.GetWorldCorners(a);
            orders.GetWorldCorners(b);
            float topStripBottom = a.Min(v => viewport.InverseTransformPoint(v).y);
            float orderTop = b.Max(v => viewport.InverseTransformPoint(v).y);
            Assert.That(topStripBottom, Is.GreaterThanOrEqualTo(orderTop + 1f),
                $"顶部 {upper.parent.name}/{upper.name} 不能遮盖下方战术栏");
        }

        static IEnumerator FitViewport(RectTransform frame, Canvas canvas, int width, int height, int scale)
        {
            Assert.That(PixelScaleService.SetScale(scale), Is.True);
            yield return null;
            Canvas.ForceUpdateCanvases();
            Assert.That(canvas.scaleFactor, Is.EqualTo(scale).Within(.01f), "使用真实像素显示档");
            // 无头宿主常固定为 640×480。嵌入等价逻辑画幅并等比缩小宿主显示，不改变控件排版的逻辑像素。
            frame.anchorMin = frame.anchorMax = frame.pivot = Vector2.zero;
            frame.anchoredPosition = Vector2.zero;
            frame.sizeDelta = new Vector2(width / (float)scale, height / (float)scale);
            float fit = Mathf.Min(1f, canvas.pixelRect.width / width, canvas.pixelRect.height / height);
            frame.localScale = new Vector3(fit, fit, 1f);
            yield return null;
            Canvas.ForceUpdateCanvases();
            Assert.That(frame.rect.width * scale, Is.EqualTo(width).Within(.02f));
            Assert.That(frame.rect.height * scale, Is.EqualTo(height).Within(.02f));
        }

        static void AssertOperation(BattleInteractionController input, CrewBase actor, WeaponId id)
        {
            Assert.That(input.IsOperationActive && input.SelectedCharacter == actor, Is.True, "真实瞄准光标未开启：" + id);
            Assert.That(input.CurrentWeaponId, Is.EqualTo(id));
            Assert.That(actor.Inventory.TryGetEquipped(out var equipped) && equipped == id, Is.True);
            Assert.That(input.CurrentModule, Is.EqualTo(FieldWeaponRules.Handles(id)
                ? OperationModuleKind.FieldTarget : OperationModuleRegistry.ModuleFor(id)));
            if (id == WeaponId.VoodooDoll)
                Assert.That(BattleApi.Aim.WaitingForPawn, Is.True, "影偶应先点棋，而不是直接点地");
            Assert.That(EventSystem.current.currentSelectedGameObject, Is.Null, "按钮不能夺取瞄准后的确认按键");
        }

        static void SelectUnit(BattleInteractionController input, CrewBase pawn)
        {
            Assert.That(input.SelectedCharacter == pawn || input.SelectUnit(pawn), Is.True);
        }

        static WeaponId[] VisibleCells(RectTransform panel) => panel.GetComponentsInChildren<Button>(false)
            .Where(b => b.name.StartsWith(Prefix, StringComparison.Ordinal))
            .Select(b => (WeaponId)Enum.Parse(typeof(WeaponId), b.name.Substring(Prefix.Length)))
            .OrderBy(id => (int)id).ToArray();

        static Button Cell(RectTransform panel, WeaponId id) => FindButton(panel, Prefix + id);
        static Button FindButton(Transform parent, string name) =>
            parent.GetComponentsInChildren<Button>(true).Single(b => b.name == name);

        static void CheckStock(RectTransform panel, Canvas canvas, CrewBase pawn, WeaponId id)
        {
            var slot = Cell(panel, id);
            Hit(slot, canvas);
            Assert.NotNull(slot.transform.Find("WeaponIcon").GetComponent<Image>().sprite, "图标不能空缺：" + id);
            var ammo = slot.transform.Find("Ammo").GetComponent<MaskableGraphic>();
            int uses = pawn.Inventory.CountUses(id);
            string expected = uses == int.MaxValue ? string.Empty : uses.ToString();
            if (id == WeaponId.PiecesOfEight)
            {
                int remaining = pawn.CoinThrowsRemaining;
                int unopened = pawn.Inventory.ToWeaponIdList().Count(item => item == WeaponId.PiecesOfEight);
                expected = remaining > 0 ? $"{remaining}枚" :
                    uses == int.MaxValue ? string.Empty : $"{unopened}份";
            }
            Assert.That(ammo.GetType().GetProperty("text")?.GetValue(ammo), Is.EqualTo(expected),
                "余量须对应真实库存；金币未开按份，开启后按枚；无限不得显示虚假份数：" + id);
            if (expected.Length == 0) return;
            Assert.That(ammo.isActiveAndEnabled && !ammo.canvasRenderer.cull && ammo.color.a > 0f, Is.True,
                "余量不是仅有字符串，角标必须能绘制：" + id);
            ammo.GetType().GetMethod("ForceMeshUpdate", new[] { typeof(bool), typeof(bool) })
                ?.Invoke(ammo, new object[] { false, false });
            var bounds = (Bounds)ammo.GetType().GetProperty("textBounds").GetValue(ammo);
            Assert.That(bounds.size.x, Is.GreaterThan(0f).And.LessThanOrEqualTo(ammo.rectTransform.rect.width + 1f),
                "余量字形须生成并完整放下：" + id);
            CheckInside(ammo.rectTransform, (RectTransform)slot.transform, "余量位置不能溢出道具格：" + id);
        }

        internal static IEnumerator CheckLiveCoinRack(CrewBase pawn)
        {
            var hud = Object.FindObjectOfType<BattleHud>();
            Assert.That(hud, Is.Not.Null);
            var canvas = hud.GetComponentInParent<Canvas>();
            Assert.That(canvas, Is.Not.Null);
            var panel = canvas.GetComponentsInChildren<RectTransform>(true).Single(t => t.name == "WeaponPanel");
            yield return Until(() => Ready(panel), "连续金币库存栏没有重新出现");
            CollectionAssert.AreEqual(new[] { WeaponId.PiecesOfEight }, VisibleCells(panel),
                "同组连掷期间只能显示金币");
            CheckStock(panel, canvas, pawn, WeaponId.PiecesOfEight);
        }

        static string LabelText(Transform root, string name)
        {
            var label = root.Find(name).GetComponent<MaskableGraphic>();
            return (string)label.GetType().GetProperty("text").GetValue(label);
        }

        static void CheckSquare(Button button, Canvas canvas)
        {
            var r = (RectTransform)button.transform;
            Assert.That(r.rect.width, Is.EqualTo(r.rect.height), "右下相机钮应是原生方格：" + button.name);
            Hit(button, canvas);
        }

        static void CheckInside(RectTransform rect, RectTransform frame, string what)
        {
            var corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            foreach (var corner in corners)
            {
                Vector2 local = frame.InverseTransformPoint(corner);
                Assert.That(local.x, Is.InRange(frame.rect.xMin - .7f, frame.rect.xMax + .7f), what);
                Assert.That(local.y, Is.InRange(frame.rect.yMin - .7f, frame.rect.yMax + .7f), what);
            }
        }

        static bool ShownPager(Button button) => button.isActiveAndEnabled &&
            button.TryGetComponent<CanvasGroup>(out var gate) && gate.alpha > .99f && gate.blocksRaycasts;

        static void CheckHiddenPager(Button button, Canvas canvas)
        {
            Assert.That(button.TryGetComponent<CanvasGroup>(out var gate), Is.True);
            Assert.That(gate.alpha, Is.Zero, "单页不显示箭头");
            Assert.That(!gate.blocksRaycasts && !button.IsInteractable(), Is.True, "隐藏箭头不截住单页的物品");
            var ev = new PointerEventData(EventSystem.current) { position = Center(button, canvas) };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(ev, hits);
            Assert.That(hits.Any(h => h.gameObject.transform.IsChildOf(button.transform)), Is.False,
                "通过 Canvas 射线确认单页隐藏箭头不会偷走真实点击");
        }

        static Vector2 Center(Button b, Canvas canvas)
        {
            var r = (RectTransform)b.transform;
            return RectTransformUtility.WorldToScreenPoint(
                canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera,
                r.TransformPoint(r.rect.center));
        }

        static PointerEventData Hit(Button button, Canvas canvas)
        {
            Canvas.ForceUpdateCanvases();
            Assert.That(button.isActiveAndEnabled && button.IsInteractable(), Is.True, "按钮不可用：" + button.name);
            Assert.NotNull(EventSystem.current);
            Vector2 center = Center(button, canvas);
            Assert.That(canvas.pixelRect.Contains(center), Is.True, $"点不在实际可见画布：{button.name} {center}");
            var pointer = new PointerEventData(EventSystem.current)
            {
                button = PointerEventData.InputButton.Left, position = center, pressPosition = center, eligibleForClick = true
            };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(pointer, hits);
            Assert.That(hits, Is.Not.Empty, "屏幕点击没有命中：" + button.name);
            Assert.That(ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject), Is.SameAs(button.gameObject),
                $"{button.name} 在 {center} 被 {Hierarchy(hits[0].gameObject.transform)} 遮挡；命中：{string.Join(", ", hits.Take(4).Select(h => Hierarchy(h.gameObject.transform)))}；{HitState(button, canvas)}");
            pointer.pointerCurrentRaycast = pointer.pointerPressRaycast = hits[0];
            return pointer;
        }

        static string HitState(Button button, Canvas canvas)
        {
            Graphic g = button.targetGraphic;
            if (g == null) return "无 Graphic";
            var groups = button.GetComponentsInParent<CanvasGroup>();
            return $"registry={GraphicRegistry.GetRaycastableGraphicsForCanvas(canvas).Contains(g)} " +
                $"depth={g.depth} cull={g.canvasRenderer.cull} raycast={g.raycastTarget} " +
                $"groups={string.Join(",", groups.Select(c => $"{c.name}:{c.alpha}/{c.blocksRaycasts}"))}";
        }

        static string Hierarchy(Transform item) => item.parent == null ? item.name : Hierarchy(item.parent) + "/" + item.name;

        static void Click(Button button, Canvas canvas)
        {
            var p = Hit(button, canvas);
            var hit = p.pointerPressRaycast.gameObject;
            var pressed = ExecuteEvents.ExecuteHierarchy(hit, p, ExecuteEvents.pointerDownHandler);
            p.pointerPress = pressed != null ? pressed : ExecuteEvents.GetEventHandler<IPointerClickHandler>(hit);
            Assert.That(p.pointerPress, Is.SameAs(button.gameObject));
            ExecuteEvents.Execute(p.pointerPress, p, ExecuteEvents.pointerUpHandler);
            Assert.That(ExecuteEvents.Execute(p.pointerPress, p, ExecuteEvents.pointerClickHandler), Is.True);
        }

        static bool Ready(RectTransform root)
        {
            if (!root.gameObject.activeInHierarchy || root.anchoredPosition.y < 7.99f) return false;
            var group = root.GetComponent<CanvasGroup>();
            return group == null || (group.blocksRaycasts && group.alpha >= .995f);
        }

        static IEnumerator Until(Func<bool> condition, string description)
        {
            float end = Time.realtimeSinceStartup + 15f;
            while (!condition() && Time.realtimeSinceStartup < end) yield return null;
            Assert.That(condition(), Is.True, description);
        }
    }
}
