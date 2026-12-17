using System;
using System.Collections;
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
        public IEnumerator WorkshopCommitsCarrier_RedUsesARealAnchor_SecondBattleRefillsOnlyThatPawn()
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
                var expected = run.RouteDoors.Where(d => !d.IsWorkshop).Select(d => d.MapNumber).ToArray();
                Object.FindObjectOfType<LevelSelectController>().Refresh();
                yield return null;
                Click(Row("VisitWorkshop"));
                yield return null;
                Assert.IsTrue(run.WorkshopPending);
                int quota = run.ReviveQuota;
                int id = run.Pieces[1].Id;
                var formation = Object.FindObjectsOfType<FormationPiece>()
                    .OrderBy(p => p.transform.GetSiblingIndex()).ToArray();
                Assert.AreEqual(run.PieceCount, formation.Length);
                Click(formation[1].gameObject);
                yield return null;
                var workshop = Row("WorkshopPersonalAnchor");
                Assert.IsTrue(workshop.GetComponentsInChildren<TMPro.TextMeshProUGUI>().Any(t =>
                    t.text.Contains(id + "号") && t.text.Contains(
                        UiTextRules.PersonalAnchorAmmo(RoguelikeRunApi.PersonalAnchorCharges))));
                Assert.AreEqual("坠星舱", UiTextRules.WeaponName(WeaponId.Anchor));
                yield return DemoCapture.Observe("build-01-anchor-workshop");
                Click(workshop);
                yield return null;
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
