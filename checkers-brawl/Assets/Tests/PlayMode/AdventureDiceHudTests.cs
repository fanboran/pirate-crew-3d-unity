using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Levels;
using CheckersBrawl.Core;
using CheckersBrawl.Data;
using CheckersBrawl.Roguelike;
using CheckersBrawl.UI;
using CheckersBrawl.UI.Skin;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace CheckersBrawl.Tests
{
    public sealed class AdventureDiceHudTests
    {
        static readonly DieKind[] Faces = (DieKind[])Enum.GetValues(typeof(DieKind));
        int? _previousScale;
        bool _ownsRun;
        RectTransform _viewport;
        Transform _originalParent, _mountedField, _mountedMap;
        int _fieldIndex, _mapIndex;

        [UnityTearDown]
        public IEnumerator RestoreAfterNestedFailure()
        {
            // UnityTest 的子迭代器中断时，外层 finally 未必执行。不能把这道窄框和 4× 留给下一用例。
            RestoreScope();
            yield return null;
        }

        void RestoreScope()
        {
            if (_viewport != null && _originalParent != null)
            {
                _viewport.SetAsLastSibling();
                if (_mountedField != null) _mountedField.SetParent(_originalParent, false);
                if (_mountedMap != null) _mountedMap.SetParent(_originalParent, false);
                if (_fieldIndex < _mapIndex) RestoreIndices(_mountedField, _fieldIndex, _mountedMap, _mapIndex);
                else RestoreIndices(_mountedMap, _mapIndex, _mountedField, _fieldIndex);
                Object.Destroy(_viewport.gameObject);
            }
            _viewport = null;
            if (_previousScale is int scale)
            {
                _previousScale = null;
                PixelScaleService.SetScale(scale);
            }
            if (_ownsRun)
            {
                _ownsRun = false;
                PendingLevel.ClearPending();
                BattleApi.ForceResume();
                RoguelikeRunApi.Reset();
            }
        }

        static void RestoreIndices(Transform first, int firstIndex, Transform second, int secondIndex)
        {
            if (first != null) first.SetSiblingIndex(firstIndex);
            if (second != null) second.SetSiblingIndex(secondIndex);
        }

        [Test]
        public void DiceCopyMatchesEveryFaceAndTruePayment()
        {
            var describe = typeof(BattleHud).GetMethod("DescribeDie", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.NotNull(describe);
            string Copy(DieKind die, int group, bool loaded, bool doubleRoll, bool pairing, bool free) =>
                (string)describe.Invoke(null, new object[] { die, 3, group, 1, loaded, doubleRoll, pairing, free });
            foreach (var kind in Faces)
            {
                int sides = DieFace.Resolve(kind, 1, false).Sides;
                int high = DieFace.Resolve(kind, sides, true).Score;
                Assert.That(Copy(kind, 7, false, false, false, false), Does.Contain($"满面×2（{high}）").And.Contain("掷1落空"));
                int anchor = Enumerable.Range(1, sides).First(n => DieFace.Resolve(kind, n, true).GrantsBonus);
                Assert.That(Copy(kind, 7, true, false, false, false), Does.Contain("1有效").And.Contain($"{anchor}+"));
            }
            Assert.That(Copy(DieKind.Percentile, 7, true, false, false, false),
                Does.Contain("随机伤一枚活棋").And.Contain("含自己与队友"));
            Assert.That(Copy(DieKind.D4, 2, false, true, true, false),
                Does.Contain("是第二颗").And.Contain("扣2颗").And.Contain("升级消失"));
            Assert.That(Copy(DieKind.D4, 1, true, true, false, false),
                Does.Contain("改投单颗").And.Contain("扣1颗").And.Contain("升级消失"));
            Assert.That(Copy(DieKind.D4, 1, true, true, false, true),
                Does.Contain("永动免扣").And.Not.Contain("升级消失"));

            var compact = typeof(BattleHud).GetMethod("DescribeCompactDie", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.NotNull(compact);
            string Short(DieKind die, int group, int cell, bool pairing, bool free) =>
                (string)compact.Invoke(null, new object[] { die, 3, group, cell, true, true, pairing, free });
            string terminal = Short(DieKind.D4, 1, 1, false, false);
            Assert.That(terminal.Split('\n').Length, Is.EqualTo(5));
            Assert.That(terminal, Does.Contain("伤害上限").And.Contain("1有效").And.Contain("4+加重锚")
                .And.Contain("组3余1").And.Contain("改投单颗").And.Contain("确认扣1颗").And.Contain("骰组连同升级消失"));
            Assert.That(Short(DieKind.Percentile, 2, 1, true, false), Does.Contain("含自己与队友")
                .And.Contain("76+加重锚").And.Contain("本格×1").And.Contain("确认扣2颗").And.Contain("骰组连同升级消失"));
            Assert.That(Short(DieKind.D4, 1, 1, false, true), Does.Contain("永动免扣").And.Not.Contain("升级消失"));
        }

        [TestCase(WeaponId.Cannonball, "UI/wpn_cannonball")]
        [TestCase(WeaponId.PiecesOfEight, "UI/wpn_piecesofeight")]
        public void SharedWeaponInventoryAndPickupUseNativeImportedIcon(WeaponId id, string resource)
        {
            Sprite imported = Resources.Load<Sprite>(resource);
            Assert.IsNotNull(imported);
            Assert.AreSame(imported, PawnPortraitAnimator.GetOrCreateWeaponIconSprite(id));
            Assert.AreEqual(new Vector2(20, 20), imported.rect.size);
            Assert.AreEqual(FilterMode.Point, imported.texture.filterMode);
            Assert.AreEqual(1, imported.texture.mipmapCount);
        }

        [UnityTest]
        public IEnumerator AdventureDiceHud_RealNarrowTabsPairCancelAndFinalGroup()
        {
            HeadlessFrustumNoise.Suppress();
            try
            {
                yield return SceneFlowTests.LoadBootstrapperFresh();
                yield return SceneFlowTests.WaitForScene(SceneNames.MainMenu);
                yield return SceneFlowTests.WaitForTransitionEnd();
                Click(GameObject.Find("BattleButton").GetComponent<Button>());
                yield return SceneFlowTests.WaitForScene(SceneNames.LevelSelect);
                yield return SceneFlowTests.WaitForTransitionEnd();

                var maps = PendingLevel.RunMaps();
                Assert.That(maps, Is.Not.Empty);
                // 只布置库存条件；选、配、取消、正式投出和扣除仍用战斗的原生 UI。
                _ownsRun = true;
                var run = RoguelikeRunApi.StartNewRun(114, maps);
                Assert.IsTrue(run.TryAddWeapon(RoguelikeWeaponId.GamblerDice, out int first));
                Assert.IsTrue(run.TryAddWeapon(RoguelikeWeaponId.GamblerDice, out int pair));
                Assert.IsTrue(run.TryAddWeapon(RoguelikeWeaponId.GamblerDice, out int last));
                Assert.IsTrue(run.TryUnlockBranch(pair, RoguelikeCatalog.LoadedDiceBranch));
                Assert.IsTrue(run.TryUnlockBranch(pair, RoguelikeCatalog.DoubleRollBranch));
                // 正常补给接口制造两位数骰量；随后仍经真投掷扣除。
                Assert.IsTrue(run.TryResupplyTotalAmmo(pair, Faces.Length * 11));
                Assert.IsTrue(run.TryUnlockBranch(last, RoguelikeCatalog.LoadedDiceBranch));
                Assert.IsTrue(run.TryUnlockBranch(last, RoguelikeCatalog.DoubleRollBranch));
                foreach (var kind in Faces.Where(k => k != DieKind.D4))
                    Assert.IsTrue(run.TryPlayDie(last, 0, kind, out _));
                Object.FindObjectOfType<LevelSelectController>().Refresh();
                yield return null;
                Click(GameObject.Find("EnterRunBattle").GetComponent<Button>());
                yield return SceneFlowTests.WaitForScene(SceneNames.Battle);
                yield return SceneFlowTests.WaitForTransitionEnd();
                var battle = Object.FindObjectOfType<BattleController>();
                var input = Object.FindObjectOfType<BattleInteractionController>();
                var hud = Object.FindObjectOfType<BattleHud>();
                Assert.IsTrue(battle.IsPlayerRunBattle);
                yield return Until(() => battle.AllCrews.All(c => c.Alive && c.IsGrounded) &&
                    !battle.IsAnythingActive(), "实际冒险开局未站稳");
                var canvas = hud.GetComponentInParent<Canvas>();
                var panel = Find<RectTransform>(canvas.transform, "WeaponPanel");
                var field = (RectTransform)panel.parent;
                var map = canvas.GetComponentInChildren<BattleMinimap>(true).transform;
                Assert.AreSame(field.parent, map.parent);
                _originalParent = field.parent;
                _mountedField = field;
                _mountedMap = map;
                _fieldIndex = field.GetSiblingIndex();
                _mapIndex = map.GetSiblingIndex();
                var viewport = _viewport = (RectTransform)new GameObject("DiceQaViewport", typeof(RectTransform)).transform;
                viewport.SetParent(_originalParent, false);
                viewport.SetSiblingIndex(Mathf.Min(field.GetSiblingIndex(), map.GetSiblingIndex()));
                foreach (var child in new[] { field.transform, map }.OrderBy(t => t.GetSiblingIndex()).ToArray())
                    child.SetParent(viewport, false);
                viewport.anchorMin = viewport.anchorMax = viewport.pivot = Vector2.zero;
                viewport.anchoredPosition = Vector2.zero;
                _previousScale = PixelScaleService.AppliedUnit;
                Assert.IsTrue(PixelScaleService.SetScale(4));
                yield return null;
                viewport.sizeDelta = new Vector2(160, 120);
                viewport.localScale = Vector3.one;
                yield return null;
                Assert.That(canvas.pixelRect.width, Is.GreaterThanOrEqualTo(640f));
                Assert.That(canvas.pixelRect.height, Is.GreaterThanOrEqualTo(480f), "不以缩小投影替代 640×480 真像素验收");
                Assert.That(canvas.scaleFactor, Is.EqualTo(4f).Within(.01f));

                var actor = battle.GetTeam(0).FirstAlive();
                var addStock = typeof(WeaponInventory).GetMethod("AddFiniteSupply", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.NotNull(addStock);
                foreach (var item in new[] { WeaponId.Banana, WeaponId.Anchor })
                {
                    for (int i = 0; i < 12 && actor.Inventory.CountUses(item) < 12; i++)
                        addStock.Invoke(actor.Inventory, new object[] { item });
                    Assert.That(actor.Inventory.CountUses(item), Is.EqualTo(12), "布景只有真实两位数库存");
                }
                Assert.IsTrue(input.SelectUnit(actor));
                yield return Until(() => Ready(panel), "冒险库存未显示");
                Assert.That(BattleApi.CurrentDiceSet.InstanceId, Is.EqualTo(pair));
                CheckDock(panel, field);
                Click(Find<Button>(panel, "DiceSet0"));
                Assert.That(BattleApi.CurrentDiceSet.InstanceId, Is.EqualTo(first));
                Click(Find<Button>(panel, "DiceSet2"));
                Assert.That(BattleApi.CurrentDiceSet.InstanceId, Is.EqualTo(pair));
                Assert.IsTrue(run.TryGetWeapon(pair, out var both));
                int beforePair = both.AmmoRemaining;
                foreach (var weapon in new[] { WeaponId.Banana, WeaponId.Anchor })
                {
                    Button stock = null;
                    yield return PageTo(panel, "WeaponCell_" + weapon, b => stock = b);
                    var icon = stock.transform.Find("WeaponIcon").GetComponent<Image>();
                    int pixels = weapon == WeaponId.Anchor ? 24 : 20;
                    NativeSprite(icon, pixels, canvas, field);
                    var ammo = stock.transform.Find("Ammo").GetComponent<TMP_Text>();
                    Assert.That(ammo.text, Is.EqualTo(actor.Inventory.CountUses(weapon).ToString()));
                    MeshFits(ammo);
                    Inside(ammo.rectTransform, (RectTransform)stock.transform);
                    SeparateColumn(icon, ammo);
                }

                // 按真实库存页把七颗逐一找到。每格的实悬停本身也不能拦住同一点击点。
                foreach (var kind in Faces)
                {
                    Button cell = null;
                    yield return PageTo(panel, "Die_" + kind, b => cell = b);
                    var face = cell.transform.Find("Label").GetComponent<TMP_Text>();
                    Assert.That(both.DiceCount(kind), Is.GreaterThanOrEqualTo(10), "布景需覆盖每种两位数余量");
                    StringAssert.Contains($"\n×{both.DiceCount(kind)}", face.text);
                    Inside(face.rectTransform, (RectTransform)cell.transform);
                    MeshFits(face);
                    var icon = Find<Image>(cell.transform, "DieIcon");
                    NativeSprite(icon, 20, canvas, field);
                    Assert.AreSame(BattleApi.DieIcon(kind), icon.sprite);
                    SeparateColumn(icon, face);
                    yield return Hover(cell, canvas, field,
                        kind == DieKind.Percentile ? "D% · 百分骰" : $"{kind} · 赌徒骰组",
                        kind == DieKind.Percentile ? "含自己与队友" : "伤害上限", "灌铅", "确认扣2颗");
                }

                Button die = null;
                yield return PageTo(panel, "Die_D4", b => die = b);
                Click(die);
                Assert.IsTrue(BattleApi.SelectedDie.NeedsPartner);
                Assert.That(both.AmmoRemaining, Is.EqualTo(beforePair));
                var cancelPair = Find<Button>(panel, "CancelPair");
                Inside((RectTransform)cancelPair.transform, panel);
                MeshFits(cancelPair.transform.Find("Label").GetComponent<TMP_Text>());
                yield return Hover(cancelPair, canvas, field, "取消双骰配对", "尚未扣骰");
                var legend = Find<RectTransform>(field, "ControlLegend");
                var prompt = legend.GetComponentInChildren<TMP_Text>();
                MeshFits(prompt);
                StringAssert.Contains("第二颗骰子", prompt.text);
                var corners = new Vector3[4];
                legend.GetWorldCorners(corners);
                Debug.Log($"[DiceUI] guide={legend.anchoredPosition}/{legend.sizeDelta} panel={panel.anchoredPosition}/{panel.sizeDelta} preferred={prompt.preferredHeight:F3} actual={prompt.textBounds.size}");
                Assert.That(field.InverseTransformPoint(corners[2]).y,
                    Is.LessThanOrEqualTo(field.rect.yMax - 20.5f), "配对说明不能被回合条盖住");
                Assert.That(panel.InverseTransformPoint(corners[0]).y,
                    Is.GreaterThanOrEqualTo(panel.rect.yMax + .5f), "配对说明不能盖住选择棋和行动钮");
                yield return DemoCapture.Observe("adventure-dice-pair");
                Click(cancelPair);
                Assert.That(BattleApi.SelectedDie, Is.Null);
                Assert.That(both.AmmoRemaining, Is.EqualTo(beforePair));
                CheckDock(panel, field);

                yield return PageTo(panel, "Die_D4", b => die = b);
                Click(die);
                yield return PageTo(panel, "Die_D6", b => die = b);
                Click(die);
                Assert.That(BattleApi.SelectedDie.Second, Is.EqualTo(DieKind.D6));
                yield return Until(() => Find<Button>(field, "ConfirmOperationButton").IsInteractable() &&
                    Ready((RectTransform)Find<Button>(field, "ConfirmOperationButton").transform.parent), "双骰真瞄准未就绪");
                var red = battle.GetTeam(0);
                var blue = battle.GetTeam(1);
                int firstRedTurn = red.TotalTurnsTaken;
                int previousBlueTurn = blue.TotalTurnsTaken;
                Click(Find<Button>(field, "ConfirmOperationButton"));
                Assert.That(both.AmmoRemaining, Is.EqualTo(beforePair - 2), "真实双骰确认恰扣两颗");
                RectTransform receipt = Find<RectTransform>(field, "DiceResult");
                Assert.IsTrue(receipt.gameObject.activeInHierarchy);
                Assert.That(receipt.rect.height, Is.GreaterThan(43f), "短画布的两颗结果应换成两行");
                CheckReceipt(receipt, field, "本次扣 2 颗");
                var firstFace = receipt.Find("Die").GetComponent<Image>();
                NativeSprite(firstFace, 20, canvas, field);
                Assert.AreSame(BattleApi.DieIcon(DieKind.D4, frame: 7), firstFace.sprite, "D4 使用静态骰种原图，不伪造旋转帧");
                var firstText = receipt.Find("Result").GetComponent<TMP_Text>();
                StringAssert.StartsWith("D4", firstText.text);
                SeparateColumn(firstFace, firstText);
                var secondFace = receipt.Find("SecondDie").GetComponent<Image>();
                NativeSprite(secondFace, 20, canvas, field);
                SeparateColumn(secondFace, receipt.Find("SecondResult").GetComponent<TMP_Text>());

                // 上一回合的弹体落定即回自由镜头；直到正式换队前仍不能再选棋。
                yield return Until(() => !battle.IsMatchOver && battle.CurrentTeam == red
                    && red.TotalTurnsTaken == firstRedTurn + 1 && blue.TotalTurnsTaken == previousBlueTurn + 1
                    && !red.IsTurnComplete && !battle.IsAnythingActive()
                    && input.State == InteractionState.FreeCamera, "实战未完成红→蓝→红交接", 35f);
                Debug.Log($"[DiceUI] 真实交接：红方第 {firstRedTurn} → 蓝方第 {blue.TotalTurnsTaken} → 红方第 {red.TotalTurnsTaken} 回合");
                actor = red.FirstAlive();
                Assert.IsTrue(input.SelectUnit(actor), "红方得到新回合后须通过真实选棋守卫");
                yield return Until(() => Ready(panel), "下回合库存未展开");
                if (BattleApi.CurrentDiceSet.InstanceId != pair)
                {
                    Click(Find<Button>(panel, "DiceSet2"));
                    Assert.That(BattleApi.CurrentDiceSet.InstanceId, Is.EqualTo(pair));
                    yield return null; // 两次点击不共享一个输入帧。
                }

                Button oldFace = null;
                yield return PageTo(panel, "Die_D6", b => oldFace = b);
                var oldPointer = Hit(oldFace);
                ExecuteEvents.ExecuteHierarchy(oldPointer.pointerCurrentRaycast.gameObject, oldPointer, ExecuteEvents.pointerEnterHandler);
                yield return Until(() => Find<RectTransform>(canvas.transform, "BattleWeaponTooltip")?.gameObject.activeInHierarchy == true,
                    "切组前必须已看见 D6 用法");
                var oldTip = Find<RectTransform>(canvas.transform, "BattleWeaponTooltip");
                Assert.That(oldTip.Find("Name").GetComponent<TMP_Text>().text, Is.EqualTo("D6 · 赌徒骰组"));

                int switchFrame = Time.frameCount;
                Click(Find<Button>(panel, "DiceSet2"));
                Assert.That(BattleApi.CurrentDiceSet.InstanceId, Is.EqualTo(last));
                Assert.IsFalse(oldTip.gameObject.activeSelf, "换组当帧收掉已不可用的说明");
                Assert.IsFalse(oldFace.isActiveAndEnabled && oldFace.IsInteractable(), "旧格不能继续接收输入");
                Assert.AreNotSame(oldFace.gameObject, EventSystem.current.currentSelectedGameObject);
                var oldHits = new List<RaycastResult>();
                EventSystem.current.RaycastAll(oldPointer, oldHits);
                Assert.IsFalse(oldHits.Any(hit => ExecuteEvents.GetEventHandler<IPointerClickHandler>(hit.gameObject) == oldFace.gameObject),
                    "隐藏格不能继续占真实射线");
                die = Find<Button>(panel, "Die_D4");
                ObserveRackHit(die, "组签点击当帧");
                yield return null;
                Assert.That(Time.frameCount, Is.EqualTo(switchFrame + 1), "只允许等到下一次真实输入帧");
                Assert.AreSame(die.gameObject, ObserveRackHit(die, "下一输入帧"), "下一输入帧不能漏到 Plate");
                Hit(die); // 末页缩短至末骰；下一输入帧必须真的可点，不等它最终就绪。
                yield return PageTo(panel, "Die_D4", b => die = b);
                yield return Hover(die, canvas, field, "D4 · 赌徒骰组", "伤害上限", "4+加重锚",
                    $"组{BattleApi.CurrentDiceSet.DiceSetNumber}余1",
                    "改投单颗", "确认扣1颗", "骰组连同升级消失");
                Click(die);
                Assert.IsFalse(BattleApi.SelectedDie.NeedsPartner, "只剩最后一颗时双掷降为单掷");
                yield return Until(() => Find<Button>(field, "ConfirmOperationButton").IsInteractable() &&
                    Ready((RectTransform)Find<Button>(field, "ConfirmOperationButton").transform.parent), "末骰真瞄准未就绪");
                Click(Find<Button>(field, "ConfirmOperationButton"));
                Assert.IsFalse(run.TryGetWeapon(last, out _), "末骰实际确认后整组实例与升级一起移除");
                Assert.That(run.Weapons.Count(w => w.WeaponId == RoguelikeWeaponId.GamblerDice), Is.EqualTo(2));
                CheckReceipt(receipt, field, "骰组耗尽 · 组与升级已移除");
                Assert.IsFalse(receipt.Find("SecondResult").gameObject.activeSelf);
                yield return DemoCapture.Observe("adventure-dice-exhausted");
            }
            finally
            {
                RestoreScope();
            }
        }

        static void CheckDock(Transform panel, RectTransform field)
        {
            foreach (string name in new[] { "DiceSet0", "DiceSet1", "DiceSet2", "ThrowSelfButton", "EndGoButton" })
            {
                var button = Find<Button>(panel, name);
                Inside((RectTransform)button.transform, (RectTransform)panel);
                Inside((RectTransform)button.transform, field);
                if (name.StartsWith("DiceSet", StringComparison.Ordinal))
                    MeshFits(button.transform.Find("Label").GetComponent<TMP_Text>());
                Hit(button);
            }
        }

        static IEnumerator PageTo(Transform panel, string name, Action<Button> found)
        {
            var target = Find<Button>(panel, name);
            Assert.NotNull(target, name);
            if (!target.isActiveAndEnabled)
            {
                var previous = Find<Button>(panel, "InventoryPrevious");
                for (int n = 0; n < 32 && previous.IsInteractable() && !target.isActiveAndEnabled; n++)
                {
                    Click(previous);
                    yield return null;
                }
                var next = Find<Button>(panel, "InventoryNext");
                for (int n = 0; n < 32 && next.IsInteractable() && !target.isActiveAndEnabled; n++)
                {
                    Click(next);
                    yield return null;
                }
            }
            Hit(target);
            found(target);
        }

        static IEnumerator Hover(Button button, Canvas canvas, RectTransform frame, string title, params string[] expected)
        {
            var p = Hit(button);
            var hit = p.pointerCurrentRaycast.gameObject;
            ExecuteEvents.ExecuteHierarchy(hit, p, ExecuteEvents.pointerEnterHandler);
            yield return Until(() => Find<RectTransform>(canvas.transform, "BattleWeaponTooltip")?.gameObject.activeInHierarchy == true,
                "真实指针没有显示说明：" + button.name);
            var tip = Find<RectTransform>(canvas.transform, "BattleWeaponTooltip");
            var name = tip.Find("Name").GetComponent<TMP_Text>();
            var body = tip.Find("Use").GetComponent<TMP_Text>();
            Assert.AreEqual(title, name.text);
            foreach (string word in expected) StringAssert.Contains(word, body.text);
            Assert.That(tip.GetComponent<CanvasGroup>().blocksRaycasts, Is.False);
            Inside(tip, frame);
            MeshFits(name);
            MeshFits(body);
            Assert.AreEqual(PixelSkin.Theme.TextSelected, (Color32)name.color, "蓝底道具名使用主题选中文字");
            Assert.AreEqual(PixelSkin.Theme.TextSelected, (Color32)body.color, "蓝底说明应与名称同样清晰");
            if (expected.Contains("骰组连同升级消失"))
                yield return DemoCapture.Observe("adventure-last-die-tip");
            Hit(button);
            ExecuteEvents.ExecuteHierarchy(hit, p, ExecuteEvents.pointerExitHandler);
            Assert.IsFalse(tip.gameObject.activeSelf);
            yield return null;
        }

        static void SeparateColumn(Image icon, TMP_Text label)
        {
            Assert.That(label.rectTransform.anchoredPosition.x,
                Is.GreaterThanOrEqualTo(icon.rectTransform.anchoredPosition.x + icon.rectTransform.rect.width),
                $"{label.name} 的文字区不能压住 {icon.name} 的图源区域");
        }

        static void NativeSprite(Image image, int pixels, Canvas canvas, RectTransform frame)
        {
            canvas = canvas.rootCanvas;
            var sprite = image.sprite;
            Assert.NotNull(sprite, image.name);
            Assert.That(sprite.rect.size, Is.EqualTo(new Vector2(pixels, pixels)), "实际源纹理 " + image.name);
            Assert.That(sprite.texture.filterMode, Is.EqualTo(FilterMode.Point));
            var rect = image.rectTransform;
            Assert.That(rect.rect.size, Is.EqualTo(sprite.rect.size), "显示不再放缩图源 " + image.name);
            Inside(rect, frame);
            var cam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            var corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            var span = RectTransformUtility.WorldToScreenPoint(cam, corners[2]) -
                RectTransformUtility.WorldToScreenPoint(cam, corners[0]);
            float screenPixels = pixels * 4f;
            Assert.That(span.x, Is.EqualTo(screenPixels).Within(.05f), "真正屏幕投影宽 " + image.name);
            Assert.That(span.y, Is.EqualTo(screenPixels).Within(.05f), "真正屏幕投影高 " + image.name);
            Vector3 origin = frame.InverseTransformPoint(corners[0]);
            Assert.That(origin.x, Is.EqualTo(Mathf.Round(origin.x)).Within(.05f), "水平整格 " + image.name);
            Assert.That(origin.y, Is.EqualTo(Mathf.Round(origin.y)).Within(.05f), "竖直整格 " + image.name);
            Debug.Log($"[DiceUI] {image.transform.parent.name}/{image.name} 源/版 {pixels}px，显示 {span.x:F0}×{span.y:F0}px");
        }

        static void CheckReceipt(RectTransform receipt, RectTransform frame, string content)
        {
            Inside(receipt, frame);
            Assert.IsFalse(receipt.GetComponent<CanvasGroup>().blocksRaycasts);
            var label = receipt.Find("DiceCost").GetComponent<TMP_Text>();
            StringAssert.Contains(content, label.text);
            Inside(label.rectTransform, receipt);
            MeshFits(label);
            foreach (string name in new[] { "Result", "SecondResult" })
            {
                var result = receipt.Find(name).GetComponent<TMP_Text>();
                if (!result.gameObject.activeSelf) continue;
                Inside(result.rectTransform, receipt);
                MeshFits(result);
                Assert.That(label.rectTransform.anchoredPosition.y,
                    Is.LessThanOrEqualTo(result.rectTransform.anchoredPosition.y - result.rectTransform.rect.height),
                    result.name + " 不应压住扣除说明");
            }
        }

        static void MeshFits(TMP_Text label)
        {
            Assert.IsTrue(label.isActiveAndEnabled);
            label.ForceMeshUpdate();
            Vector3 size = label.textBounds.size;
            Assert.That(size.x, Is.GreaterThan(0f).And.LessThanOrEqualTo(label.rectTransform.rect.width + 1f),
                "文字超出实际宽度：" + label.text);
            Assert.That(size.y, Is.GreaterThan(0f).And.LessThanOrEqualTo(label.rectTransform.rect.height + 2f),
                "文字超出实际高度：" + label.text);
        }

        static bool Ready(RectTransform root)
        {
            if (root == null || !root.gameObject.activeInHierarchy) return false;
            var group = root.GetComponent<CanvasGroup>();
            return group == null || (group.blocksRaycasts && group.interactable && group.alpha >= .99f);
        }

        static IEnumerator Until(Func<bool> done, string failure, float seconds = 8f)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (!done())
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(end), failure);
                yield return null;
            }
        }

        static T Find<T>(Transform root, string name) where T : Component =>
            root.GetComponentsInChildren<T>(true).FirstOrDefault(x => x.name == name && x.gameObject.activeInHierarchy)
            ?? root.GetComponentsInChildren<T>(true).FirstOrDefault(x => x.name == name);

        static void Inside(RectTransform rect, RectTransform bounds)
        {
            var corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            foreach (Vector3 corner in corners)
            {
                Vector3 p = bounds.InverseTransformPoint(corner);
                Assert.That(p.x, Is.InRange(bounds.rect.xMin - .6f, bounds.rect.xMax + .6f), rect.name + " 横向裁切");
                Assert.That(p.y, Is.InRange(bounds.rect.yMin - .6f, bounds.rect.yMax + .6f), rect.name + " 纵向裁切");
            }
        }

        static GameObject ObserveRackHit(Button button, string moment)
        {
            Assert.NotNull(button);
            var canvas = button.GetComponentInParent<Canvas>().rootCanvas;
            var rect = (RectTransform)button.transform;
            var point = RectTransformUtility.WorldToScreenPoint(
                canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera,
                rect.TransformPoint(rect.rect.center));
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = point }, hits);
            // 诊断不 ForceUpdateCanvases，避免强制预构建提前改变实际下一输入帧。
            var hit = hits.FirstOrDefault().gameObject;
            var owner = hit == null ? null : ExecuteEvents.GetEventHandler<IPointerClickHandler>(hit);
            Debug.Log($"[DiceUI] {moment} f{Time.frameCount} active={button.isActiveAndEnabled} hit={hit?.name} owner={owner?.name}");
            return owner;
        }

        static PointerEventData Hit(Button button)
        {
            Canvas.ForceUpdateCanvases();
            Assert.That(button != null && button.isActiveAndEnabled && button.IsInteractable(), Is.True,
                "现役按钮不可点：" + button?.name);
            var canvas = button.GetComponentInParent<Canvas>().rootCanvas;
            var rect = (RectTransform)button.transform;
            var at = RectTransformUtility.WorldToScreenPoint(
                canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera,
                rect.TransformPoint(rect.rect.center));
            Assert.IsTrue(canvas.pixelRect.Contains(at), $"画幅外按钮 {button.name}: {at}");
            var data = new PointerEventData(EventSystem.current)
            {
                position = at, pressPosition = at, button = PointerEventData.InputButton.Left, eligibleForClick = true
            };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(data, hits);
            Assert.IsNotEmpty(hits, button.name);
            Assert.AreSame(button.gameObject, ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject),
                $"{button.name} 被 {hits[0].gameObject.name} 遮挡");
            data.pointerCurrentRaycast = data.pointerPressRaycast = hits[0];
            return data;
        }

        static void Click(Button button)
        {
            var data = Hit(button);
            var hit = data.pointerCurrentRaycast.gameObject;
            data.pointerPress = ExecuteEvents.ExecuteHierarchy(hit, data, ExecuteEvents.pointerDownHandler);
            if (data.pointerPress == null) data.pointerPress = button.gameObject;
            Assert.AreSame(button.gameObject, data.pointerPress);
            ExecuteEvents.Execute(data.pointerPress, data, ExecuteEvents.pointerUpHandler);
            Assert.IsTrue(ExecuteEvents.Execute(data.pointerPress, data, ExecuteEvents.pointerClickHandler));
        }
    }
}
