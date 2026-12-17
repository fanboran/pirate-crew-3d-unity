using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Levels;
using CheckersBrawl.Campaign;
using CheckersBrawl.Core;
using CheckersBrawl.Roguelike;
using CheckersBrawl.UI;
using CheckersBrawl.UI.Skin;
using CheckersBrawl.UI.Controls;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace CheckersBrawl.Tests
{
    /// <summary>测正式选关画布，不创建战斗场景；通过原生 UGUI 命中和事件测试控件。</summary>
    public sealed class ExpeditionFormationPlayModeTests
    {
        string _saveRoot, _originalSaveRoot;
        int _oldScale;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            if (!Application.isBatchMode || !Environment.GetCommandLineArgs().Any(
                    a => string.Equals(a, "-runTests", StringComparison.OrdinalIgnoreCase)))
                Assert.Ignore("只在启动即隔离存档的 Unity 批测进程运行。");
            yield return SceneFlowTests.LoadBootstrapperFresh();
            yield return SceneFlowTests.WaitForService<SaveManager>();
            _originalSaveRoot = SaveManager.Instance.SaveRootPath;
            StringAssert.StartsWith(Path.GetFullPath(Path.GetTempPath()), Path.GetFullPath(_originalSaveRoot));
            _saveRoot = Path.Combine(Path.GetTempPath(), "pc3d-formation-ui-" + Guid.NewGuid().ToString("N"));
            SaveManager.Instance.SaveRootPath = _saveRoot;
            _oldScale = PixelScaleService.AppliedUnit;
            Assert.IsTrue(PixelScaleService.SetScale(2));
            RoguelikeRunApi.Reset();
            PendingLevel.ClearPending();
            HotSeatSession.Exit();
            CampaignApi.Reset();
            CampaignApi.EnsureBootstrapped();
            yield return SceneFlowTests.WaitForScene(SceneNames.MainMenu);
            yield return SceneFlowTests.WaitForTransitionEnd();
            Click(BoundControl(Object.FindObjectOfType<MainMenuController>(), "battleButton"));
            yield return SceneFlowTests.WaitForScene(SceneNames.LevelSelect);
            yield return SceneFlowTests.WaitForTransitionEnd();
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_saveRoot != null)
            {
                PixelScaleService.SetScale(_oldScale);
                RoguelikeRunApi.Reset();
                PendingLevel.ClearPending();
                HotSeatSession.Exit();
                if (SaveManager.Instance != null) SaveManager.Instance.SaveRootPath = _originalSaveRoot;
                if (Directory.Exists(_saveRoot)) Directory.Delete(_saveRoot, true);
                _saveRoot = _originalSaveRoot = null;
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator Formation_HoverAndFocusReadRealSeat_LoadoutSwapsAndNeverBlocksInput()
        {
            var hint = NamedText("ChapterNameText");
            StringAssert.Contains("换席就换岗位道具", hint.text);
            AssertFits(hint);
            AssertFits(NamedText("FixedArenaHint"));
            Assert.IsFalse(RoguelikeRunApi.HasPlayerRun, "浏览和查看岗位不应私自开启冒险");

            var first = Piece(1);
            var second = Piece(2);
            var hover = Enter(first);
            var role = VisibleRole(1, 0, RoguelikeRules.InitialPieceCount);
            string before = role.text.Split('\n')[1];
            AssertPreviewDoesNotCatchRay(role);
            yield return DemoCapture.Observe("44-formation-role-before");
            Exit(first, hover);
            Assert.IsNull(GameObject.Find("FormationSeatPreview"), "离开棋子必须收起浮层");

            var focus = first.GetComponent<Selectable>();
            Assert.IsNotNull(focus);
            Assert.IsTrue(focus.IsInteractable());
            Assert.AreNotEqual(Navigation.Mode.None, focus.navigation.mode);
            EventSystem.current.SetSelectedGameObject(first);
            VisibleRole(1, 0, RoguelikeRules.InitialPieceCount);
            Assert.IsTrue(ExecuteEvents.Execute(first, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler));
            StringAssert.Contains("交换席位和岗位道具", hint.text);
            AssertFits(hint);
            EventSystem.current.SetSelectedGameObject(second);
            VisibleRole(2, 1, RoguelikeRules.InitialPieceCount);
            // 同一个流程里交叉验证鼠标点击：焦点浮层不会拦掉第二枚棋子的确认。
            Click(second);
            yield return null;
            var run = RoguelikeRunApi.Run;
            CollectionAssert.AreEqual(new[] { 2, 1 }, run.Pieces.Take(2).Select(p => p.Id));
            Assert.IsNull(GameObject.Find("FormationSeatPreview"), "编成重建不应沿用上一席浮层");

            first = Piece(1);
            Enter(first);
            role = VisibleRole(1, 1, run.PieceCount);
            Assert.AreNotEqual(before, role.text.Split('\n')[1], "同一棋子换席后必须显示不同岗位");
            AssertPreviewDoesNotCatchRay(role);
            yield return DemoCapture.Observe("45-formation-role-after");
            Click(Find("HotSeatEntry", "同机双人入口"));
            yield return null;
            Assert.IsTrue(HotSeatSession.Active);
            AssertFits(NamedText("ChapterNameText"));
            AssertFits(NamedText("FixedArenaHint"));
            Assert.IsNull(GameObject.Find("FormationSeatPreview"), "切到同机页后不应残留冒险岗位浮层");
            Assert.IsNull(GameObject.Find("Piece1"));
            Assert.AreSame(run, RoguelikeRunApi.Run, "同机页不应覆盖正在整备的冒险");
            Click(BoundControl(Object.FindObjectOfType<LevelSelectController>(), "backButton"));
            yield return null;
            Assert.IsFalse(HotSeatSession.Active);
            first = Piece(1);
            Enter(first);
            VisibleRole(1, 1, run.PieceCount);
            Click(BoundControl(Object.FindObjectOfType<LevelSelectController>(), "backButton"));
            yield return SceneFlowTests.WaitForScene(SceneNames.MainMenu);
            yield return SceneFlowTests.WaitForTransitionEnd();
            Assert.IsNull(GameObject.Find("FormationSeatPreview"), "退出选关页后浮层应随原画布销毁");
        }

        [UnityTest]
        public IEnumerator OpeningOptions_FitAndFollowTheRecipientAfterARealSwap()
        {
            // 此处只布置永久解锁，验证真实选关控件；解锁取得与再次入场由自然局验证。
            Assert.IsTrue(RoguelikeRunApi.TryRecordMilestone(RoguelikeMilestone.ClearFirstLevel, out _));
            Assert.IsTrue(RoguelikeRunApi.TryRecordMilestone(RoguelikeMilestone.FirstReviveSpent, out _));
            var controller = Object.FindObjectOfType<LevelSelectController>();
            foreach (int scale in new[] { 2, 4 })
            {
                RoguelikeRunApi.AbandonRun();
                Assert.IsTrue(PixelScaleService.SetScale(scale));
                controller.Refresh();
                yield return null;
                yield return null;
                var boots = Find("OpeningBoots", "双跳方案");
                yield return InspectOffer(boots);
                AssertFits(boots.GetComponentInChildren<TMP_Text>());
                Click(boots);
                yield return null;
                var run = RoguelikeRunApi.Run;
                Assert.AreEqual(8, run.ReviveQuota);
                Assert.AreEqual(1, run.BootsOwner);
                Click(Piece(1));
                yield return null;
                Click(Piece(2));
                yield return null;
                Assert.AreEqual(1, run.Pieces[1].Id);
                Assert.IsTrue(run.Pieces[1].HasAttachment(AttachmentId.SpringBoots));
                var entry = Find("EnterRunBattle", "首战");
                yield return InspectOffer(entry);
                var label = entry.GetComponentInChildren<TMP_Text>();
                AssertFits(label);
                StringAssert.Contains("1号双跳", label.text);
                StringAssert.Contains("复活8", label.text);
                var dice = Find("OpeningDice", "共享方案");
                yield return InspectOffer(dice);
                AssertFits(dice.GetComponentInChildren<TMP_Text>());
                Click(dice);
                yield return null;
                Assert.IsEmpty(run.Pieces[1].Attachments);
                Assert.AreEqual(7, run.ReviveQuota);
                Assert.AreEqual(7, run.Weapons.Last().AmmoRemaining);
                var reset = Find("OpeningStandard", "恢复标准");
                yield return InspectOffer(reset);
                Click(reset);
                yield return null;
                Assert.AreEqual(1, run.WeaponCount);
                Assert.AreEqual(10, run.ReviveQuota);
            }
        }

        [UnityTest]
        public IEnumerator RouteAndEliteFormation_ConditionAndCrownStayLegibleDuringSwap()
        {
            // 用正式结算 API 布置选路线页，省去本用例无需验证的战斗；后续只用画布控件换路线和席位。
            var maps = PendingLevel.RunMaps();
            Assert.GreaterOrEqual(maps.Count, 2);
            var run = RoguelikeRunApi.StartNewRun(17, maps);
            int map = run.CurrentMapNumber;
            Assert.IsTrue(RoguelikeRunApi.RequestBattle(map));
            var binding = RoguelikeRunApi.BeginBattle(map, run.PieceCount, true, false);
            Assert.IsNotNull(binding);
            Assert.IsTrue(RoguelikeRunApi.FinishBattle(binding, true, new bool[run.PieceCount]));
            Assert.IsTrue(RoguelikeRunApi.TrySkipLoot());
            var screen = Object.FindObjectOfType<LevelSelectController>();
            Assert.IsNotNull(screen);
            screen.Refresh();
            yield return null;

            var route = run.RouteDoors.Single(d => d.NodeType == NodeType.Elite);
            var row = Find("Route" + route.MapNumber, "精英路线");
            var labels = row.GetComponentsInChildren<TMP_Text>();
            Assert.IsTrue(labels.Any(t => t.text.Contains("骰组路线")), "战斗门要显示骰组路线");
            foreach (var label in labels.Where(l => l.text.Contains("骰组路线"))) AssertFits(label);
            var hint = NamedText("ChapterNameText");
            StringAssert.Contains("升旧骰组，无可升则领新进化组", hint.text);
            AssertFits(hint);
            AssertFits(NamedText("FixedArenaHint"));
            Assert.IsNull(GameObject.Find("FormationSeatPreview"));
            StringAssert.Contains("已过 1-1", NamedText("FixedArenaHint").text);
            yield return InspectOffer(row);
            if (GameObject.Find("Lookout") != null)
            {
                var forecast = NamedText("Brief");
                AssertFits(forecast);
                Assert.IsTrue(CheckersBrawl.Data.Levels.LevelAssetLibrary.TryGetLevel(route.Following.Left, out var left));
                Assert.IsTrue(CheckersBrawl.Data.Levels.LevelAssetLibrary.TryGetLevel(route.Following.Right, out var right));
                StringAssert.Contains($"胜后可选：{left.displayName} / {right.displayName}", forecast.text);
            }
            else
            {
                var forecast = NamedText("StatusText");
                StringAssert.Contains("护冠清场后选", forecast.text);
                AssertFits(forecast);
            }
            yield return DemoCapture.Observe("46-formation-route-condition");
            Click(row);
            yield return null;

            var fixedGoal = NamedText("StatusText");
            StringAssert.Contains("保护排首红冠", fixedGoal.text);
            string goalBefore = fixedGoal.text;
            AssertFits(fixedGoal);
            StringAssert.Contains($"保护 {run.Pieces[0].Id} 号", hint.text);
            StringAssert.Contains("换席改王冠", hint.text);
            AssertFits(hint);

            int previousLeader = run.Pieces[0].Id;
            int nextLeader = run.Pieces[1].Id;
            var first = Piece(previousLeader);
            var hover = Enter(first);
            VisibleRole(previousLeader, 0, run.PieceCount);
            Click(first);
            Assert.AreEqual(goalBefore, fixedGoal.text, "选棋提示不能覆盖固定的护冠目标");
            StringAssert.Contains("交换席位", hint.text);
            AssertFits(hint);
            Exit(first, hover);
            Click(first);
            Assert.AreEqual(goalBefore, fixedGoal.text, "取消换位不能清空护冠目标");
            StringAssert.Contains($"保护 {previousLeader} 号", hint.text);
            AssertFits(hint);

            // 执行真实拖放，用首发和新席共同验证棋号、岗位与固定目标同时更新。
            first = Piece(previousLeader);
            var destination = PointerFor(Piece(nextLeader)).position;
            var drag = Enter(first);
            Assert.IsTrue(ExecuteEvents.Execute(first, drag, ExecuteEvents.beginDragHandler));
            Assert.IsFalse(drag.eligibleForClick);
            Assert.IsNull(GameObject.Find("FormationSeatPreview"), "拖起时浮层不能挡住落点");
            drag.position = destination;
            Assert.IsTrue(ExecuteEvents.Execute(first, drag, ExecuteEvents.dragHandler));
            Assert.IsTrue(ExecuteEvents.Execute(first, drag, ExecuteEvents.endDragHandler));
            yield return null;
            Assert.AreEqual(nextLeader, run.Pieces[0].Id);
            Assert.AreEqual(previousLeader, run.Pieces[1].Id);
            Assert.AreEqual(goalBefore, fixedGoal.text);
            StringAssert.Contains($"保护 {nextLeader} 号", hint.text);
            AssertFits(fixedGoal);
            AssertFits(hint);
            Enter(Piece(nextLeader));
            var role = VisibleRole(nextLeader, 0, run.PieceCount);
            if (GameObject.Find("Lookout") != null)
            {
                var panel = (RectTransform)role.transform.parent;
                Assert.IsFalse(ScreenRect(panel).Overlaps(ScreenRect(hint.rectTransform)), "浮层不能盖住新护冠身份");
                Assert.IsFalse(ScreenRect(panel).Overlaps(ScreenRect((RectTransform)Find("EnterRunBattle", "出战行").transform)),
                    "浮层不能盖住出战");
            }
            yield return DemoCapture.Observe("47-formation-crown-after");
        }

        [UnityTest]
        public IEnumerator FourTimesPixels_FirstScreenCanStillInspectSwapScrollAndLeave()
        {
            Assert.IsTrue(PixelScaleService.SetScale(4));
            yield return null;
            yield return null;
            var first = Piece(1);
            var second = Piece(2);
            var hint = NamedText("ChapterNameText");
            StringAssert.Contains("换席就换岗位道具", hint.text);
            AssertFits(hint);
            Enter(first);
            AssertPreviewDoesNotCatchRay(VisibleRole(1, 0, RoguelikeRules.InitialPieceCount));
            var drop = PointerFor(second).position;
            var drag = PointerFor(first);
            Assert.IsTrue(ExecuteEvents.Execute(first, drag, ExecuteEvents.beginDragHandler));
            drag.position = drop;
            ExecuteEvents.Execute(first, drag, ExecuteEvents.dragHandler);
            ExecuteEvents.Execute(first, drag, ExecuteEvents.endDragHandler);
            yield return null;
            var run = RoguelikeRunApi.Run;
            Assert.AreEqual(1, run.Pieces[1].Id);
            Enter(Piece(1));
            AssertFits(VisibleRole(1, 1, run.PieceCount));
            yield return DemoCapture.Observe("48-formation-four-times");

            var list = Find("ListScroll", "正式关卡滚动列表").GetComponent<AseView>();
            Assert.IsNotNull(list);
            var target = Find("HotSeatEntry", "同机双人入口");
            var viewport = list.Viewport;
            var row = (RectTransform)target.transform;
            float at = viewport.rect.yMax - viewport.InverseTransformPoint(row.TransformPoint(row.rect.center)).y;
            list.SetViewScroll(new Vector2Int(0, Mathf.Max(0,
                Mathf.RoundToInt(list.ViewScroll.y + at - viewport.rect.height / 2))));
            Canvas.ForceUpdateCanvases();
            yield return null;
            Click(target);
            yield return null;
            Assert.IsTrue(HotSeatSession.Active);
            Assert.IsNull(GameObject.Find("FormationSeatPreview"));
            Click(BoundControl(Object.FindObjectOfType<LevelSelectController>(), "backButton"));
            yield return null;
            Assert.IsFalse(HotSeatSession.Active);
            Assert.AreEqual(1, run.Pieces[1].Id);
            Click(BoundControl(Object.FindObjectOfType<LevelSelectController>(), "backButton"));
            yield return SceneFlowTests.WaitForScene(SceneNames.MainMenu);
            // 场景名在淡入中段已经切换；不能让下一个用例重载 Bootstrapper 时撞进同一次过渡。
            yield return SceneFlowTests.WaitForTransitionEnd();
        }

        [UnityTest]
        public IEnumerator WorkshopPreview_OnlyPromisesActionsActuallyAvailableAndPreservesBothRoutes()
        {
            var screen = Object.FindObjectOfType<LevelSelectController>();
            Assert.IsNotNull(screen);
            // 只用结算 API 布置战后页面；从查看奖励开始，进入工坊和补给用正式 UGUI 射线。
            for (int state = 0; state <= 2; state++)
            {
                var run = RoguelikeRunApi.StartNewRun(17, PendingLevel.RunMaps());
                int map = run.CurrentMapNumber;
                Assert.IsTrue(RoguelikeRunApi.RequestBattle(map));
                var binding = RoguelikeRunApi.BeginBattle(map, run.PieceCount, true, false);
                Assert.IsNotNull(binding);
                Assert.IsTrue(RoguelikeRunApi.FinishBattle(binding, true, new bool[run.PieceCount]));
                if (state == 0)
                {
                    screen.Refresh();
                    yield return null;
                    var shell = Find("LootArmorShell", "铁甲护壳");
                    yield return InspectOffer(shell);
                    AssertFits(shell.GetComponentInChildren<TMP_Text>());
                    StringAssert.Contains("击退最多减半", shell.GetComponentInChildren<TMP_Text>().text);
                    if (GameObject.Find("Lookout") != null)
                    {
                        var brief = NamedText("Brief");
                        AssertFits(brief);
                        StringAssert.Contains("击退只减半一次", brief.text);
                    }
                }

                Assert.IsTrue(RoguelikeRunApi.TrySkipLoot());
                Assert.IsTrue(run.Weapons.Any(w => w.WeaponId == RoguelikeWeaponId.CherryBomb));
                int id = 0;
                if (state != 0)
                    Assert.IsTrue(run.TryAddWeapon(RoguelikeWeaponId.GamblerDice, out id));
                if (state == 2)
                {
                    Assert.IsTrue(run.TryUnlockBranch(id, RoguelikeCatalog.DoubleRollBranch));
                    Assert.IsTrue(run.TryUnlockBranch(id, RoguelikeCatalog.LoadedDiceBranch));
                }
                var doors = run.RouteDoors.Where(d => !d.IsWorkshop)
                    .Select(d => (d.MapNumber, d.NodeType, d.RewardType)).ToArray();
                Assert.AreEqual(2, doors.Length);
                int beforeQuota = run.ReviveQuota;
                int beforeAmmo = run.Weapons.Where(w => w.WeaponId == RoguelikeWeaponId.GamblerDice)
                    .Sum(w => w.AmmoRemaining);

                screen.Refresh();
                yield return null;
                var row = Find("VisitWorkshop", "工坊");
                yield return InspectOffer(row);
                var caption = row.GetComponentInChildren<TMP_Text>();
                AssertFits(caption);
                StringAssert.Contains(state == 0 ? "补给或组装骰组" : state == 1 ? "补给或骰组进化" : "补额度与骰子", caption.text);
                // 交互使用实际窗口。另开取证时，在宽画布完成布局后查同一条目的侧栏。
                yield return DemoCapture.Sequence("workshop-offer-" + state, 1, _ =>
                {
                    if (GameObject.Find("Lookout") == null)
                    {
                        Assert.IsFalse(!string.IsNullOrEmpty(DemoCapture.EvidenceDir) &&
                            Environment.GetEnvironmentVariable("CB_DEMO_SHOT_WIDTH") == "1280",
                            "720p 2× 必须真的展开工坊右栏");
                        return;
                    }
                    var brief = NamedText("Brief");
                    AssertFits(brief);
                    AssertFits(caption);
                    StringAssert.Contains(state == 0 ? "暂无骰组" : "每套骰子", brief.text);
                    Assert.AreEqual(state == 1, brief.text.Contains("骰组进化"));
                });
                Assert.IsFalse(run.WorkshopPending);
                Click(row);
                yield return null;
                Assert.IsTrue(run.WorkshopPending);
                Assert.AreEqual(state == 1, GameObject.Find("DoubleRoll" + id) != null);
                Assert.AreEqual(state == 1, GameObject.Find("LoadedDice" + id) != null);
                Assert.AreEqual(state == 0, GameObject.Find("WorkshopNewDice") != null);
                var refill = Find("WorkshopResupply", "补给");
                yield return InspectOffer(refill);
                AssertFits(refill.GetComponentInChildren<TMP_Text>());
                if (state > 0 && GameObject.Find("Lookout") != null)
                {
                    var brief = NamedText("Brief");
                    AssertFits(brief);
                    StringAssert.Contains("用完的骰组不会恢复", brief.text);
                }
                Click(refill);
                yield return null;
                Assert.AreEqual(beforeQuota + RoguelikeRules.WorkshopReviveQuotaBonus, run.ReviveQuota);
                int afterAmmo = run.Weapons.Where(w => w.WeaponId == RoguelikeWeaponId.GamblerDice)
                    .Sum(w => w.AmmoRemaining);
                Assert.AreEqual(beforeAmmo + (state == 0 ? 0 : RoguelikeRules.WorkshopTotalAmmoBonus), afterAmmo);
                Assert.IsFalse(run.WorkshopPending);
                Assert.IsFalse(run.RouteDoors.Any(d => d.IsWorkshop));
                CollectionAssert.AreEqual(doors, run.RouteDoors
                    .Select(d => (d.MapNumber, d.NodeType, d.RewardType)).ToArray());
            }
        }

        static IEnumerator InspectOffer(GameObject row)
        {
            Canvas.ForceUpdateCanvases();
            var list = Find("ListScroll", "列表").GetComponent<AseView>();
            var rect = (RectTransform)row.transform;
            var viewport = list.Viewport;
            float delta = viewport.rect.center.y - viewport.InverseTransformPoint(rect.TransformPoint(rect.rect.center)).y;
            list.SetViewScroll(new Vector2Int(0, Mathf.Max(0, Mathf.RoundToInt(list.ViewScroll.y + delta))));
            yield return null;
            Enter(row);
            yield return null;
        }

        static GameObject BoundControl(Component controller, string field)
        {
            Assert.IsNotNull(controller);
            var button = controller.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)
                ?.GetValue(controller) as Component;
            Assert.IsNotNull(button, "正式界面未绑定 " + field);
            return button.gameObject;
        }

        static GameObject Find(string name, string message)
        {
            var target = GameObject.Find(name);
            Assert.IsNotNull(target, message);
            return target;
        }

        static GameObject Piece(int id) => Find("Piece" + id, $"缺少棋子 {id}");
        static TMP_Text NamedText(string name) => Find(name, name).GetComponent<TMP_Text>();

        static List<RaycastResult> Hits(PointerEventData pointer)
        {
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(pointer, hits);
            return hits;
        }

        static PointerEventData PointerFor(GameObject target)
        {
            Canvas.ForceUpdateCanvases();
            Assert.IsNotNull(EventSystem.current, "选关场景缺少 UGUI EventSystem");
            var rect = target.GetComponent<RectTransform>();
            var center = RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center));
            var pointer = new PointerEventData(EventSystem.current)
            {
                button = PointerEventData.InputButton.Left, position = center,
                pressPosition = center, eligibleForClick = true
            };
            var hits = Hits(pointer);
            Assert.IsNotEmpty(hits, "控件中心不可命中：" + target.name);
            Assert.IsTrue(hits[0].gameObject.transform.IsChildOf(target.transform),
                $"命中 {hits[0].gameObject.name}，预期命中 {target.name}");
            pointer.pointerCurrentRaycast = pointer.pointerPressRaycast = hits[0];
            return pointer;
        }

        static void Click(GameObject target)
        {
            var pointer = PointerFor(target);
            Assert.AreSame(target, ExecuteEvents.ExecuteHierarchy(pointer.pointerPressRaycast.gameObject,
                pointer, ExecuteEvents.pointerClickHandler), target.name + " 没有接到正式点击");
        }

        static PointerEventData Enter(GameObject target)
        {
            var pointer = PointerFor(target);
            Assert.IsTrue(ExecuteEvents.Execute(target, pointer, ExecuteEvents.pointerEnterHandler));
            return pointer;
        }

        static void Exit(GameObject target, PointerEventData pointer) =>
            Assert.IsTrue(ExecuteEvents.Execute(target, pointer, ExecuteEvents.pointerExitHandler));

        static TMP_Text VisibleRole(int id, int slot, int count)
        {
            var panel = Find("FormationSeatPreview", "棋子的岗位浮层未出现");
            var role = panel.GetComponentInChildren<TMP_Text>();
            Assert.IsNotNull(role);
            Assert.AreEqual(PixelSkin.Theme.TextSelected, (Color32)role.color, "蓝底编成检视应使用主题选中文字");
            var lines = role.text.Split('\n');
            Assert.AreEqual(3, lines.Length);
            Assert.AreEqual($"{id} 号 · 第 {slot + 1} 席", lines[0]);
            Assert.AreEqual(string.Join("、", BattleOpeningKit.ForSeat(slot, count)
                .Select(w => UiTextRules.WeaponName(w))), lines[1]);
            StringAssert.Contains("挂件跟棋子", lines[2]);
            AssertFits(role);
            return role;
        }

        static void AssertPreviewDoesNotCatchRay(TMP_Text role)
        {
            var preview = (RectTransform)role.transform.parent;
            var group = preview.GetComponent<CanvasGroup>();
            Assert.IsNotNull(group);
            Assert.IsFalse(group.blocksRaycasts);
            var center = RectTransformUtility.WorldToScreenPoint(null, preview.TransformPoint(preview.rect.center));
            var hits = Hits(new PointerEventData(EventSystem.current) { position = center });
            Assert.IsFalse(hits.Any(h => h.gameObject.transform.IsChildOf(preview)),
                "浮层自己的背景或文字截断了 UGUI 射线");

            var corners = new Vector3[4];
            preview.GetWorldCorners(corners);
            var canvasArea = (RectTransform)preview.parent;
            foreach (var corner in corners)
                Assert.IsTrue(canvasArea.rect.Contains(canvasArea.InverseTransformPoint(corner)),
                    "岗位浮层超出选关画布");
        }

        static Rect ScreenRect(RectTransform item)
        {
            var min = RectTransformUtility.WorldToScreenPoint(null, item.TransformPoint(item.rect.min));
            var max = RectTransformUtility.WorldToScreenPoint(null, item.TransformPoint(item.rect.max));
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        static void AssertFits(TMP_Text label)
        {
            Assert.IsNotNull(label);
            Assert.IsTrue(label.isActiveAndEnabled);
            Canvas.ForceUpdateCanvases();
            label.ForceMeshUpdate();
            var rect = label.rectTransform.rect;
            var drawn = label.GetRenderedValues(false);
            string detail = $"{label.text} / 格子 {rect.size} / 实际字形 {drawn}";
            Assert.IsFalse(label.isTextOverflowing, "文字溢出：" + detail);
            Assert.Greater(label.textInfo.characterCount, 0, "没有生成可检查的实际字形：" + detail);
            Assert.Greater(drawn.x, 0);
            Assert.Greater(drawn.y, 0);
            Assert.LessOrEqual(drawn.x, rect.width + 1f, "实际字形宽度超格：" + detail);
            Assert.LessOrEqual(drawn.y, rect.height + 1f, "实际字形高度超格：" + detail);
        }
    }
}
