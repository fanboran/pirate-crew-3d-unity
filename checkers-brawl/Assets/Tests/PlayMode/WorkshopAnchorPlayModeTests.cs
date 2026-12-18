using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Levels;
using CheckersBrawl.Core;
using CheckersBrawl.Combat;
using CheckersBrawl.UI.Controls;
using CheckersBrawl.Data;
using CheckersBrawl.Roguelike;
using CheckersBrawl.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace CheckersBrawl.Tests
{
    public sealed class WorkshopAnchorPlayModeTests
    {
        [UnityTest]
        public IEnumerator WorkshopCommitsCarrier_RedUsesARealAnchor_SecondBattleRefillsOnlyThatPawn() =>
            Exercise(fullSlots: false);

        [UnityTest]
        public IEnumerator WorkshopFullCarrier_CancelKeepsOldGear_ConfirmRemovesArmorInNextBattle() =>
            Exercise(fullSlots: true);

        static IEnumerator Exercise(bool fullSlots)
        {
            if (!Application.isBatchMode || !Environment.GetCommandLineArgs().Any(
                    a => string.Equals(a, "-runTests", StringComparison.OrdinalIgnoreCase)))
                Assert.Ignore("只在启动即隔离存档的 Unity 批测进程运行");
            HeadlessFrustumNoise.Suppress();
            yield return SceneFlowTests.LoadBootstrapperFresh();
            yield return SceneFlowTests.WaitForService<SaveManager>();
            yield return SceneFlowTests.WaitForScene(SceneNames.MainMenu);
            yield return SceneFlowTests.WaitForTransitionEnd();
            var saves = SaveManager.Instance;
            string originalRoot = saves.SaveRootPath;
            StringAssert.StartsWith(Path.GetFullPath(Path.GetTempPath()), Path.GetFullPath(originalRoot));
            saves.SaveRootPath = Path.Combine(Path.GetTempPath(), "pc3d-workshop-anchor-" + Guid.NewGuid().ToString("N"));
            var oldAim = AimSettings.Mode;
            try
            {
                RoguelikeRunApi.Reset();
                PendingLevel.ClearPending();
                HotSeatSession.Exit();
                AimSettings.SetCached(AimMode.Point);
                Click(BoundButton(Object.FindObjectOfType<MainMenuController>(), "battleButton"));
                yield return SceneFlowTests.WaitForScene(SceneNames.LevelSelect);
                yield return SceneFlowTests.WaitForTransitionEnd();

                // 受控夹具：只建立一次真实扣额后的可用工坊。不是通关记录。
                var run = RoguelikeRunApi.StartNewRun(70232, PendingLevel.RunMaps());
                Assert.IsTrue(RoguelikeRunApi.RequestBattle(run.CurrentMapNumber));
                var binding = RoguelikeRunApi.BeginBattle(run.CurrentMapNumber, run.PieceCount, true, false);
                var losses = new bool[run.PieceCount];
                losses[1] = true;
                Assert.IsTrue(RoguelikeRunApi.FinishBattle(binding, true, losses));
                Assert.IsTrue(RoguelikeRunApi.TrySkipLoot());
                var recipient = run.Pieces[1];
                if (fullSlots)
                {
                    // 在真正扣额之后才布置满槽：不让急救替代那次用于打开工坊的实扣。
                    foreach (var item in new[] { AttachmentId.ArmorShell, AttachmentId.SpringBoots, AttachmentId.FirstAidKit })
                        Assert.IsTrue(run.TryAttachItem(recipient.Id, item));
                    Assert.AreEqual(RoguelikeRules.MaxAttachmentsPerPiece, recipient.Attachments.Count);
                    Assert.IsTrue(run.TryGetAttachmentBonusesAtSlot(1, out var prior));
                    Assert.AreEqual(RoguelikeCatalog.GetAttachment(AttachmentId.ArmorShell).MaxHealthBonus, prior.MaxHealthBonus);
                    Assert.IsTrue(prior.ReducesKnockback);
                    Assert.Greater(prior.ExtraJumps, 0);
                }
                var previousGear = recipient.Attachments.ToArray();
                var expected = run.RouteDoors.Where(d => !d.IsWorkshop).Select(d => d.MapNumber).ToArray();
                Object.FindObjectOfType<LevelSelectController>().Refresh();
                yield return null;
                yield return ClickVisibleWorkshopControl("VisitWorkshop");
                Assert.IsTrue(run.WorkshopPending);
                int quota = run.ReviveQuota;
                int id = recipient.Id;
                yield return ClickVisibleWorkshopControl("Piece" + id);
                var workshop = Row("WorkshopPersonalAnchor");
                Assert.IsTrue(workshop.GetComponentsInChildren<TMPro.TextMeshProUGUI>().Any(t =>
                    t.text.Contains(id + "号") && t.text.Contains(
                        UiTextRules.PersonalAnchorAmmo(RoguelikeRunApi.PersonalAnchorCharges))));
                Assert.AreEqual("坠星舱", UiTextRules.WeaponName(WeaponId.Anchor));
                if (!fullSlots) yield return DemoCapture.Observe("build-01-anchor-workshop");
                yield return ClickVisibleWorkshopControl("WorkshopPersonalAnchor");
                if (fullSlots)
                {
                    void KeepsWorkshopAndGear()
                    {
                        Assert.IsTrue(run.WorkshopPending, "没有明确确认换下旧物，不可消耗本次工坊");
                        Assert.AreEqual(quota, run.ReviveQuota);
                        CollectionAssert.AreEqual(previousGear, recipient.Attachments);
                        Assert.IsFalse(run.Weapons.Any(w => w.OwnerPieceId == id && w.WeaponId == RoguelikeWeaponId.HeavyAnchor));
                    }

                    KeepsWorkshopAndGear();
                    foreach (var old in previousGear)
                        Assert.NotNull(GameObject.Find("Replace" + old), "满槽应该先列出可换下的真实物件");
                    yield return ClickVisibleWorkshopControl("CancelReplacement");
                    KeepsWorkshopAndGear();
                    Assert.IsNull(GameObject.Find("ReplaceArmorShell"), "回退后不能保留旧替换列表");
                    var retry = Row("WorkshopPersonalAnchor");
                    Assert.IsTrue(retry.GetComponentsInChildren<TMPro.TextMeshProUGUI>().Any(t => t.text.Contains(id + "号")),
                        "回退后应仍是同一位受装棋");
                    yield return ClickVisibleWorkshopControl("WorkshopPersonalAnchor");
                    KeepsWorkshopAndGear();
                    yield return DemoCapture.Observe("build-full-01-replace");
                    yield return ClickVisibleWorkshopControl("ReplaceArmorShell");
                    CollectionAssert.AreEquivalent(new[] {
                        AttachmentId.SpringBoots, AttachmentId.FirstAidKit, AttachmentId.PersonalAnchor
                    }, recipient.Attachments, "只换下确认的旧甲，不许再动别的挂件");
                }
                Assert.AreEqual(quota, run.ReviveQuota);
                Assert.IsFalse(run.WorkshopPending);
                Assert.IsTrue(run.Pieces[1].HasAttachment(AttachmentId.PersonalAnchor));
                Assert.AreEqual(1, run.Weapons.Count(w => w.OwnerPieceId == id && w.WeaponId == RoguelikeWeaponId.HeavyAnchor));
                CollectionAssert.AreEqual(expected, run.RouteDoors.Select(d => d.MapNumber));
                Click(Row("Route" + expected[0]));
                yield return null;
                Assert.IsTrue(RoguelikeRunApi.TrySwapFormation(1, 2));
                Object.FindObjectOfType<LevelSelectController>().Refresh();
                yield return null;
                Click(Row("EnterRunBattle"));
                yield return SceneFlowTests.WaitForScene(SceneNames.Battle);
                yield return SceneFlowTests.WaitForTransitionEnd();

                int slot = run.FindSlotOfPiece(id);
                var battle = Object.FindObjectOfType<BattleController>();
                var input = Object.FindObjectOfType<BattleInteractionController>();
                var owner = battle.GetTeam(0).Characters[slot];
                var rivals = battle.GetTeam(1).Characters.ToArray();
                Assert.That(battle.IsPlayerRunBattle);
                Assert.AreEqual(2, slot);
                Assert.IsFalse(BattleOpeningKit.ForSeat(slot, run.PieceCount).Contains(WeaponId.Anchor));
                Assert.AreEqual(RoguelikeRunApi.PersonalAnchorCharges, owner.Inventory.CountUses(WeaponId.Anchor));
                Assert.AreEqual(0, battle.GetTeam(0).Characters[1].Inventory.CountUses(WeaponId.Anchor));
                if (fullSlots)
                {
                    Assert.AreEqual(CrewCatalog.MaxHealth, owner.MaxHealth, "真入战不能留下被换下旧甲的最大生命");
                    Assert.AreEqual(CrewCatalog.MaxHealth, owner.Health);
                    Assert.IsFalse(owner.ReducesKnockback, "真入战应恢复正常击退");
                    Assert.IsTrue(owner.HasExtraJump, "保留跳靴应在真入战时仍可额外跳一次");
                    Assert.IsTrue(run.Pieces[slot].HasAttachment(AttachmentId.FirstAidKit));
                    Debug.Log($"[WorkshopAnchor] FULL_SLOT_REPLACED {id}号到席{slot + 1}，旧甲生命与击退减免均消失；"
                        + $"保留跳靴/急救，真入战坠星舱={owner.Inventory.CountUses(WeaponId.Anchor)}");
                    yield return DemoCapture.Observe("build-full-02-battle");
                    yield break;
                }
                Assert.IsTrue(input.SelectedCharacter == owner || input.SelectUnit(owner));
                Assert.IsTrue(BattleApi.SelectWeapon((int)WeaponId.Anchor));
                CrewBase victim = null;
                Vector3 aim = default;
                foreach (var target in rivals)
                {
                    Vector3 point = target.PhysicsCenter - Vector3.up * target.WorldHalfExtents.y;
                    if (!battle.TryPreviewFieldWeapon(owner, WeaponId.Anchor, point, out var zone)
                        || !FieldWeaponRules.IntersectsAnchor(zone, target.PhysicsCenter, target.WorldHalfExtents))
                        continue;
                    victim = target;
                    aim = point;
                    break;
                }
                Assert.NotNull(victim, "新岗位没有找到可落锚的真实敌棋位置");
                input.ReviewPointAimWorldTarget = aim;
                yield return null;
                Assert.IsTrue(input.FieldTargetValid);
                yield return DemoCapture.Observe("build-02-anchor-aim");
                float damage = 0;
                Action<CrewDamagedPayload> onDamage = p => { if (p.CrewId == victim.CrewId) damage += p.Damage; };
                EventBus.Subscribe(BattleEvents.CrewDamaged, onDamage);
                try
                {
                    BattleApi.ConfirmOperation();
                    input.ReviewPointAimWorldTarget = null;
                    Assert.AreEqual(RoguelikeRunApi.PersonalAnchorCharges - 1, owner.Inventory.CountUses(WeaponId.Anchor));
                    yield return Until(() => damage > 0, "实落没有命中预览所示的敌棋");
                    Assert.AreEqual(FieldWeaponRules.AnchorDamage, damage);
                    Debug.Log($"[WorkshopAnchor] {id}号换至席{slot + 1}，真实落锚 {aim}→伤害{damage}，余{owner.Inventory.CountUses(WeaponId.Anchor)}");
                }
                finally
                {
                    EventBus.Unsubscribe(BattleEvents.CrewDamaged, onDamage);
                    if (input != null) input.ReviewPointAimWorldTarget = null;
                }

                // 受控收尾，只让原结算/领奖/路线推进入第二场以验跨战复弹，不算自然战胜。
                foreach (var target in rivals)
                    if (target.Alive) target.SubtractHealth(10000f);
                yield return Until(() =>
                {
                    var hud = Object.FindObjectOfType<BattleHud>();
                    var button = BoundButton(hud, "settlementBackButton");
                    return button != null && button.gameObject.activeInHierarchy;
                }, "受控战果没有走正式结算");
                Click(BoundButton(Object.FindObjectOfType<BattleHud>(), "settlementBackButton"));
                yield return SceneFlowTests.WaitForScene(SceneNames.LevelSelect);
                yield return SceneFlowTests.WaitForTransitionEnd();
                Click(Row("LootGamblerDice"));
                yield return null;
                Click(Row("Route" + run.RouteDoors.First(d => !d.IsWorkshop).MapNumber));
                yield return null;
                Click(Row("EnterRunBattle"));
                yield return SceneFlowTests.WaitForScene(SceneNames.Battle);
                yield return SceneFlowTests.WaitForTransitionEnd();
                battle = Object.FindObjectOfType<BattleController>();
                Assert.IsTrue(battle.IsPlayerRunBattle);
                slot = run.FindSlotOfPiece(id);
                Assert.AreEqual(RoguelikeRunApi.PersonalAnchorCharges,
                    battle.GetTeam(0).Characters[slot].Inventory.CountUses(WeaponId.Anchor));
                Assert.AreEqual(0, battle.GetTeam(0).Characters[1].Inventory.CountUses(WeaponId.Anchor));
                Debug.Log("[WorkshopAnchor] 受控跨战：仍跟同一棋号、有限库存重新给两发，非自然通关");
            }
            finally
            {
                AimSettings.SetCached(oldAim);
                RoguelikeRunApi.Reset();
                PendingLevel.ClearPending();
                if (saves != null) saves.SaveRootPath = originalRoot;
            }
        }

        static IEnumerator ClickVisibleWorkshopControl(string name)
        {
            // 先让刚重建的选关画布稳定一帧；列表行可能在首屏之外，使用正式滚动容器露出它。
            yield return null;
            var hits = new List<RaycastResult>();
            float end = Time.realtimeSinceStartup + 4;
            GameObject scrolled = null;
            Vector2 point = default;
            string front = "无";
            while (Time.realtimeSinceStartup < end)
            {
                Canvas.ForceUpdateCanvases();
                var row = GameObject.Find(name);
                if (row != null && row.scene.name == SceneNames.LevelSelect && EventSystem.current != null)
                {
                    var rect = (RectTransform)row.transform;
                    var button = row.GetComponent<Button>();
                    var list = button != null ? row.GetComponentInParent<AseView>() : null;
                    if (list != null && scrolled != row)
                    {
                        scrolled = row;
                        var screen = list.Viewport;
                        float delta = screen.rect.center.y - screen.InverseTransformPoint(rect.TransformPoint(rect.rect.center)).y;
                        list.SetViewScroll(new Vector2Int(0, Mathf.Max(0, Mathf.RoundToInt(list.ViewScroll.y + delta))));
                        yield return null;
                        continue;
                    }

                    var canvas = row.GetComponentInParent<Canvas>().rootCanvas;
                    var view = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
                    point = RectTransformUtility.WorldToScreenPoint(view, rect.TransformPoint(rect.rect.center));
                    var pointer = new PointerEventData(EventSystem.current)
                    {
                        button = PointerEventData.InputButton.Left, position = point, pressPosition = point, eligibleForClick = true
                    };
                    hits.Clear();
                    EventSystem.current.RaycastAll(pointer, hits);
                    front = hits.Count > 0 ? hits[0].gameObject.name : "无";
                    if ((button == null || button.IsInteractable()) && hits.Count > 0 &&
                        ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject) == row)
                    {
                        pointer.pointerCurrentRaycast = pointer.pointerPressRaycast = hits[0];
                        Assert.IsTrue(ExecuteEvents.Execute(row, pointer, ExecuteEvents.pointerClickHandler), name);
                        yield return null;
                        yield break;
                    }
                }
                yield return null;
            }
            Assert.Fail($"工坊控件未获可见首命中：{name}，中心{point}，最前{front}");
        }

        static GameObject BoundButton(Component controller, string field)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            return controller == null ? null :
                (controller.GetType().GetField(field, flags)?.GetValue(controller) as Button)?.gameObject;
        }

        static GameObject Row(string name)
        {
            var target = GameObject.Find(name);
            Assert.NotNull(target, name);
            return target;
        }

        static void Click(GameObject target)
        {
            Assert.NotNull(target);
            var button = target.GetComponent<Button>();
            Assert.IsTrue(target.activeInHierarchy && (button == null || button.IsInteractable()), target.name);
            var events = EventSystem.current;
            var rect = (RectTransform)target.transform;
            var canvas = target.GetComponentInParent<Canvas>();
            Camera view = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            var point = RectTransformUtility.WorldToScreenPoint(view, rect.TransformPoint(rect.rect.center));
            var pointer = new PointerEventData(events)
            {
                button = PointerEventData.InputButton.Left, position = point, pressPosition = point, eligibleForClick = true
            };
            var hits = new System.Collections.Generic.List<RaycastResult>();
            events.RaycastAll(pointer, hits);
            if (hits.Count > 0) pointer.pointerCurrentRaycast = pointer.pointerPressRaycast = hits[0];
            Assert.IsTrue(ExecuteEvents.Execute(target, pointer, ExecuteEvents.pointerClickHandler),
                "未进入正式按键 " + target.name);
        }

        static IEnumerator Until(Func<bool> ready, string message)
        {
            float end = Time.realtimeSinceStartup + 12;
            while (Time.realtimeSinceStartup < end && !ready()) yield return null;
            Assert.IsTrue(ready(), message);
        }
    }
}
