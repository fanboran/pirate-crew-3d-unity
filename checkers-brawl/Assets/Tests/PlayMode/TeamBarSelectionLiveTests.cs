using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Linq;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Levels;
using CheckersBrawl.Core;
using CheckersBrawl.Data;
using CheckersBrawl.Rendering.Pixelart;
using CheckersBrawl.Roguelike;
using TMPro;
using CheckersBrawl.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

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

        const BindingFlags InstanceFields = BindingFlags.Instance | BindingFlags.NonPublic;

        static Button Segment(BattleHud hud, int team, int slot)
        {
            var field = typeof(BattleHud).GetField(team == 0 ? "teamBarRed" : "teamBarBlue", InstanceFields);
            return ((BattleHud.TeamBarView)field.GetValue(hud)).segments[slot].button;
        }

        static void Click(BattleHud hud, int team, int slot) => ClickButton(Segment(hud, team, slot));

        static PointerEventData PointerFor(Button button)
        {
            var rect = (RectTransform)button.transform;
            var canvas = button.GetComponentInParent<Canvas>().rootCanvas;
            var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            return new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left,
                position = RectTransformUtility.WorldToScreenPoint(camera, rect.TransformPoint(rect.rect.center)),
                eligibleForClick = true };
        }

        static void ClickButton(Button button)
        {
            var pointer = PointerFor(button);
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(pointer, hits);
            Assert.IsNotEmpty(hits);
            var target = ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject);
            Assert.AreSame(button.gameObject, target, $"按钮 {button.name} 命中 {hits[0].gameObject.name}");
            ExecuteEvents.Execute(target, pointer, ExecuteEvents.pointerDownHandler);
            ExecuteEvents.Execute(target, pointer, ExecuteEvents.pointerUpHandler);
            ExecuteEvents.Execute(target, pointer, ExecuteEvents.pointerClickHandler);
        }

        [UnityTest]
        public IEnumerator AimThenRivalBarKeepsRealEnemyInViewAndOnlyWorldClickReleasesWeapon()
        {
            HeadlessFrustumNoise.Suppress();
            PendingLevel.ClearPending();
            Assert.IsTrue(PendingLevel.SetPending(9));
            var savedAim = AimSettings.Mode;
            AimSettings.SetCached(AimMode.Point);
            BattleInteractionController input = null;
            try
            {
                yield return SceneManager.LoadSceneAsync(SceneNames.Battle);
                var battle = Object.FindObjectOfType<BattleController>();
                var hud = Object.FindObjectOfType<BattleHud>();
                var driver = Object.FindObjectOfType<BattleCameraDriver>();
                var cam = Camera.main;
                input = Object.FindObjectOfType<BattleInteractionController>();
                yield return WaitFor(() => BattleApi.CurrentTeam.IsBound && !battle.IsAnythingActive(),
                    "飞轮普通对战必须等正式出生和行动权");
                Canvas.ForceUpdateCanvases();
                var actor = battle.GetTeam(0).Characters[1];
                Click(hud, 0, 1);
                Assert.AreSame(actor, input.SelectedCharacter);
                yield return WaitFor(() => Vector3.Distance(driver.FocusPoint,
                    CameraFraming.FocusTargetPoint(actor.transform.position)) < .3f, "自己的席位应先居中");
                const WeaponId weapon = WeaponId.Dynamite;
                int stock = actor.Inventory.CountUses(weapon);
                Assert.That(stock, Is.InRange(1, int.MaxValue - 1));
                var rack = (GameObject)typeof(BattleHud).GetField("weaponPanelRoot", InstanceFields).GetValue(hud);
                yield return WaitFor(() => rack.GetComponentsInChildren<Button>(false)
                    .Any(b => b.name == "WeaponCell_" + weapon && b.interactable), "等待原版武器栏收起切换动画");
                var weaponButton = rack.GetComponentsInChildren<Button>(false)
                    .Single(b => b.name == "WeaponCell_" + weapon);
                var sample = new BattleIntentFrame { PointerScreenPosition = OpenBoardPixel(cam) };
                ClickButton(weaponButton);
                input.ReviewStandardAimInput = sample;
                yield return WaitFor(() => input.AimFlightSeconds > 0f, "用摄像机真实射线建立标准弹道");
                Vector3 locked = input.AimTarget;

                var blue = battle.GetTeam(1);
                int slot = Enumerable.Range(0, blue.Characters.Count)
                    .OrderByDescending(i => Vector3.Distance(blue.Characters[i].PhysicsCenter, actor.PhysicsCenter)).First();
                var foe = blue.Characters[slot];
                Assert.Greater(Vector3.Distance(foe.PhysicsCenter, actor.PhysicsCenter), 18f);
                var foeButton = Segment(hud, 1, slot);
                var centerButton = (Button)typeof(BattleHud).GetField("centerButton", InstanceFields).GetValue(hud);
                var focus = CameraFraming.FocusTargetPoint(foe.transform.position);
                var redTeam = battle.CurrentTeam;
                bool initialManual = driver.IsManualCamera;
                bool initialOverview = driver.OverviewActive;
                int shots = 0;
                void Launched(ActionSelectedPayload action)
                {
                    if (action.CrewId == actor.CrewId && action.Kind == BattleActionKind.UseWeapon) shots++;
                }
                EventBus.Subscribe(BattleEvents.ActionSelected, Launched);
                try
                {
                    // 模拟指针从场地同帧跳到顶栏的按下。不给 UGUI 上一帧 hover 缓存，
                    // 同时保留真实按钮的射线+释放点击入口。
                    sample.PointerScreenPosition = PointerFor(foeButton).position;
                    sample.PrimaryPressed = true;
                    input.ReviewStandardAimInput = sample;
                    yield return null;
                    sample.PrimaryPressed = false;
                    input.ReviewStandardAimInput = sample;
                    Assert.AreEqual(0, shots, "点敌栏的按下不能穿透到上一帧的预览落点");
                    Assert.IsTrue(input.IsOperationActive);
                    ClickButton(foeButton);

                    yield return WaitFor(() => Vector3.Distance(driver.FocusPoint, focus) < .35f,
                        "瞄准不能在下一帧拉回自己的旧落点");
                    float steady = Time.realtimeSinceStartup + .35f;
                    while (Time.realtimeSinceStartup < steady)
                    {
                        Assert.Less(Vector3.Distance(focus, driver.GoalPosition), .03f);
                        Assert.Less(Vector3.Distance(locked, input.AimTarget), .005f);
                        yield return null;
                    }
                    var point = cam.WorldToScreenPoint(foe.PhysicsCenter);
                    Vector2 screen = PixelScaleContract.ViewToZoomed((Vector2)point, cam.pixelRect.center,
                        Mathf.Max(1, PixelartZoom.Current));
                    Assert.IsTrue(cam.pixelRect.Contains(screen));
                    Assert.IsFalse(UiAt(screen), "敌棋中心不应被相机取景放到屏幕 UI 后");
                    var ray = cam.ScreenPointToRay(point);
                    Assert.IsTrue(battle.PhysicsWorld.Raycast(ray.origin, ray.direction, 500f, out var hit,
                        out _, out _, actor.CrewId));
                    Assert.Less(Vector3.Distance(hit, foe.PhysicsCenter), .95f, "实际场景射线能读到这枚远敌棋");
                    Assert.AreSame(actor, input.SelectedCharacter);
                    Assert.AreSame(redTeam, battle.CurrentTeam);
                    Assert.AreEqual(weapon, input.CurrentWeaponId);
                    Assert.AreEqual(stock, actor.Inventory.CountUses(weapon));
                    Assert.AreEqual(initialManual, driver.IsManualCamera);
                    Assert.AreEqual(initialOverview, driver.OverviewActive);
                    Assert.AreEqual(0, shots);

                    ClickButton(centerButton);
                    var ownFocus = CameraFraming.FocusTargetPoint(actor.transform.position);
                    yield return WaitFor(() => Vector3.Distance(driver.FocusPoint, ownFocus) < .35f,
                        "居中按钮随时可从远端回到原行动棋");
                    Assert.Less(Vector3.Distance(ownFocus, driver.GoalPosition), .03f);
                    ClickButton(foeButton);
                    yield return WaitFor(() => Vector3.Distance(driver.FocusPoint, focus) < .35f,
                        "居中后仍可重复主动看敌方");
                    sample.MiddleDragHeld = true;
                    sample.MiddlePanDelta = new Vector2(28f, -10f);
                    input.ReviewStandardAimInput = sample;
                    yield return WaitFor(() => driver.IsManualCamera, "中键应立即抢回镜头");
                    Assert.Greater(Vector3.Distance(driver.GoalPosition, focus), .08f);
                    sample.MiddleDragHeld = false;
                    sample.MiddlePanDelta = Vector2.zero;
                    sample.PointerScreenPosition = OpenBoardPixel(cam);
                    input.ReviewStandardAimInput = sample;
                    yield return null;
                    Assert.IsTrue(input.IsOperationActive);
                    Assert.AreEqual(0, shots);
                    sample.PrimaryPressed = true;
                    input.ReviewStandardAimInput = sample;
                    yield return WaitFor(() => shots == 1, "只有玩家回到场地的真实左键才确认投掷");
                    Assert.AreEqual(InteractionState.Executing, input.State);
                    Assert.AreEqual(stock - 1, actor.Inventory.CountUses(weapon));
                }
                finally { EventBus.Unsubscribe(BattleEvents.ActionSelected, Launched); }
            }
            finally
            {
                if (input != null) input.ReviewStandardAimInput = null;
                AimSettings.SetCached(savedAim);
            }
        }

        static bool UiAt(Vector2 pixel)
        {
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = pixel }, hits);
            return hits.Any(h => h.module is GraphicRaycaster);
        }

        static Vector2 OpenBoardPixel(Camera camera)
        {
            foreach (var uv in new[] { new Vector2(.54f, .50f), new Vector2(.50f, .55f), new Vector2(.46f, .47f) })
            {
                var pixel = (Vector2)camera.ViewportToScreenPoint(uv);
                if (!UiAt(pixel)) return pixel;
            }
            Assert.Fail("真视口中间应有不被 UI 遮住的战场输入区");
            return default;
        }

        static IEnumerator WaitFor(System.Func<bool> ready, string message)
        {
            float until = Time.realtimeSinceStartup + 8f;
            while (!ready() && Time.realtimeSinceStartup < until) yield return null;
            Assert.IsTrue(ready(), message);
        }

        [UnityTest]
        public IEnumerator TeamSeatHoverShowsActualNextBattleArmorAndStableNumberWithoutChangingClicks()
        {
            HeadlessFrustumNoise.Suppress();
            Assert.IsFalse(RoguelikeRunApi.HasPlayerRun || RoguelikeRunApi.BattleRequested,
                "只在隔离 PlayMode 内布置，不接触进行中的玩家冒险");
            var savedAim = AimSettings.Mode;
            AimSettings.SetCached(AimMode.Point);
            try
            {
                var run = RoguelikeRunApi.StartNewRun(321, PendingLevel.RunMaps());
                int piece = run.Pieces[0].Id;
                Assert.IsTrue(run.TryAttachItem(piece, AttachmentId.SpringBoots));
                Assert.IsTrue(RoguelikeRunApi.TrySwapFormation(0, 1));
                Assert.AreEqual(piece, run.Pieces[1].Id);
                if (RoguelikeRunApi.TradeBag == null)
                    Assert.IsTrue(run.TryAddWeapon(RoguelikeWeaponId.GamblerDice, out _));
                var bag = RoguelikeRunApi.TradeBag;
                Assert.NotNull(bag);
                int dice = bag.AmmoRemaining;
                Assert.IsTrue(RoguelikeRunApi.TryPrepare(bag, piece, AttachmentId.ArmorShell));
                Assert.AreEqual(dice, bag.AmmoRemaining, "只预约时不消耗");
                int level = run.CurrentMapNumber;
                // 先设待战图（自由战 API 会清旧预约），再发本次冒险绑定凭据。
                Assert.IsTrue(PendingLevel.SetPending(level));
                Assert.IsTrue(PendingLevel.TryGetPending(out int pending) && pending == level);
                Assert.IsTrue(RoguelikeRunApi.RequestBattle(level));
                Assert.IsTrue(RoguelikeRunApi.BattleRequested, "载入前必须保留真实冒险凭据");
                yield return SceneManager.LoadSceneAsync(SceneNames.Battle);
                var battle = Object.FindObjectOfType<BattleController>();
                var hud = Object.FindObjectOfType<BattleHud>();
                var input = Object.FindObjectOfType<BattleInteractionController>();
                Assert.IsTrue(battle.IsPlayerRunBattle, "经过正式开局绑定而不是用反射临时改战场血量");
                yield return WaitFor(() => BattleApi.CurrentTeam.IsBound && !battle.IsAnythingActive(),
                    "装备后的战斗必须站稳");
                Canvas.ForceUpdateCanvases();
                var red = BattleApi.Team(0);
                var equipped = red.UnitAt(1);
                var other = red.UnitAt(0);
                Assert.AreEqual(piece, BattleApi.RunPieceId(equipped));
                Assert.IsTrue(equipped.ReducesKnockback && equipped.HasExtraJump);
                Assert.IsTrue(run.Preparation.Paid && !run.Pieces[1].HasAttachment(AttachmentId.ArmorShell));
                Assert.AreEqual(dice - 2, bag.AmmoRemaining, "正式进战兑现临战装甲");
                Assert.AreEqual(other.MaxHealth + RoguelikeCatalog.GetAttachment(AttachmentId.ArmorShell).MaxHealthBonus,
                    equipped.MaxHealth);
                var ownSlot = Segment(hud, 0, 1);
                var plainSlot = Segment(hud, 0, 0);
                var rivalSlot = Segment(hud, 1, 0);
                var pointer = HoverButton(ownSlot);
                yield return WaitFor(() => SeatTip() != null, "悬停装备棋后未出现短签");
                AssertSeatTip("红方 #" + piece, equipped, "击退减半", "双跳", "点击选中");
                Assert.IsNull(input.SelectedCharacter, "悬停不选棋");
                yield return DemoCapture.Observe("seat-hover-next-battle-armor");
                ExecuteEvents.Execute(ownSlot.gameObject, pointer, ExecuteEvents.pointerExitHandler);
                Assert.IsNull(SeatTip(), "离开后当场收起");

                pointer = HoverButton(plainSlot);
                yield return WaitFor(() => SeatTip() != null, "同场普通棋的生命作可视对照");
                AssertSeatTip("红方 #" + BattleApi.RunPieceId(other), other, "点击选中");
                Assert.That(SeatBody(), Does.Not.Contain("击退减半").And.Not.Contain("双跳"));
                yield return DemoCapture.Observe("seat-hover-next-battle-plain");
                ExecuteEvents.Execute(plainSlot.gameObject, pointer, ExecuteEvents.pointerExitHandler);

                pointer = HoverButton(rivalSlot);
                yield return WaitFor(() => SeatTip() != null, "敌方顶栏应能查看");
                AssertSeatTip("蓝方 #1", BattleApi.Team(1).UnitAt(0), "点击观察");
                Assert.That(SeatBody(), Does.Not.Contain("击退减半").And.Not.Contain("双跳")
                    .And.Not.Contain("坠星舱").And.Not.Contain("投递鸥"));
                var tip = SeatTip();
                Assert.IsFalse(tip.GetComponent<CanvasGroup>().blocksRaycasts);
                Assert.IsTrue(tip.GetComponentsInChildren<Graphic>().All(g => !g.raycastTarget));
                ExecuteEvents.Execute(rivalSlot.gameObject, pointer, ExecuteEvents.pointerDownHandler);
                Assert.IsNull(SeatTip(), "按下立即收起，正常点击仍接敌方观察");
                ClickButton(rivalSlot);
                Assert.IsNull(input.SelectedCharacter);

                ClickButton(ownSlot);
                var actor = battle.GetTeam(0).Characters[1];
                Assert.AreSame(actor, input.SelectedCharacter);
                // 起跳消耗行动但仍可用道具：其他己方席的短签须明确为何不能换人。
                Assert.IsTrue(input.SelectThrowSelf());
                HoverButton(plainSlot);
                yield return new WaitForSecondsRealtime(.34f);
                Assert.IsNull(SeatTip(), "瞄准中悬浮签不盖准圈");
                input.ReviewPointAimWorldTarget = actor.PhysicsCenter - Vector3.up * actor.WorldHalfExtents.y;
                yield return WaitFor(() => input.AimImpactHit.Kind == BallisticHitKind.Floor,
                    "只用真实落地跳建立锁棋");
                BattleApi.ConfirmOperation();
                input.ReviewPointAimWorldTarget = null;
                yield return WaitFor(() => BattleApi.Selection.IsSelectedIdle && !equipped.CanChangeSelection,
                    "正常起跳后仍由同一枚行动棋接手");
                HoverButton(plainSlot);
                yield return WaitFor(() => SeatTip() != null, "已锁棋时仍给观察解释");
                Assert.That(SeatBody(), Does.Contain("本手锁棋").And.Contain("仅观察"));
                ClickButton(plainSlot);
                Assert.AreSame(actor, input.SelectedCharacter);

                HoverButton(ownSlot);
                yield return WaitFor(() => SeatTip() != null, "已选棋仍可读取护甲信息");
                BattleApi.Pause();
                yield return null;
                Assert.IsNull(SeatTip(), "暂停遮罩出现时必须收起");
                BattleApi.Resume();
                HoverButton(ownSlot);
                yield return WaitFor(() => SeatTip() != null, "恢复后可重新悬停");
                var turn = battle.CurrentTeam;
                BattleApi.EndGo();
                yield return WaitFor(() => battle.CurrentTeam != turn, "等实际换手事件");
                Assert.IsNull(SeatTip(), "换手立即收起");
            }
            finally
            {
                var input = Object.FindObjectOfType<BattleInteractionController>();
                if (input != null) input.ReviewPointAimWorldTarget = null;
                BattleApi.ForceResume();
                PendingLevel.ClearPending();
                RoguelikeRunApi.Reset();
                AimSettings.SetCached(savedAim);
            }
        }

        static PointerEventData HoverButton(Button button)
        {
            var pointer = PointerFor(button);
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(pointer, hits);
            Assert.IsNotEmpty(hits);
            var hit = hits[0].gameObject;
            Assert.AreSame(button.gameObject, ExecuteEvents.GetEventHandler<IPointerClickHandler>(hit),
                "真实槽位应拥有这个鼠标命中，允许先打到内部 Seat");
            Assert.AreSame(button.gameObject, ExecuteEvents.GetEventHandler<IPointerDownHandler>(hit),
                "真实按下应送往短签宿主以便马上收起");
            pointer.pointerCurrentRaycast = hits[0];
            // PointerInputModule sends enter from the hit child up its parent chain. Looking
            // up only the first handler stopped at Seat and never reached the actual bar.
            for (Transform current = hit.transform; current != null; current = current.parent)
            {
                bool handled = ExecuteEvents.Execute(current.gameObject, pointer, ExecuteEvents.pointerEnterHandler);
                if (current == button.transform)
                {
                    Assert.IsTrue(handled);
                    break;
                }
            }
            return pointer;
        }

        static GameObject SeatTip() => GameObject.Find("BattleTeamSeatTooltip");

        static string SeatBody() => SeatTip().transform.Find("Use").GetComponent<TMP_Text>().text;

        static void AssertSeatTip(string who, BattleUnitView unit, params string[] notes)
        {
            var tip = SeatTip();
            var title = tip.transform.Find("Name").GetComponent<TMP_Text>();
            var body = tip.transform.Find("Use").GetComponent<TMP_Text>();
            Assert.That(title.text, Does.Contain(who).And.Contain($"{unit.Health}/{unit.MaxHealth}"));
            foreach (string note in notes) Assert.That(body.text, Does.Contain(note));
            title.ForceMeshUpdate();
            body.ForceMeshUpdate();
            Assert.IsFalse(title.isTextOverflowing || body.isTextOverflowing);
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
