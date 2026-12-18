using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using CheckersBrawl.Battle;
using CheckersBrawl.Core;
using CheckersBrawl.Combat;
using CheckersBrawl.Data;
using CheckersBrawl.Roguelike;
using CheckersBrawl.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace CheckersBrawl.Tests
{
    public sealed partial class NaturalRoguelikeChapterTests
    {
        [UnityTest]
        public IEnumerator PlayerInput_ConcedeRequiresConfirmationAndRestartsWithoutOldOffers()
        {
            yield return EnterModeAndSeed();
            RoguelikeRunState before = RoguelikeRunApi.Run;
            // Give the isolation fixture one run-owned set so stale stock could not pass unnoticed.
            Assert.IsTrue(before.TryAddWeapon(RoguelikeWeaponId.GamblerDice, out int oldSet));
            Assert.IsTrue(before.TryGetWeapon(oldSet, out var bag));
            int oldAmmo = bag.AmmoRemaining;
            Assert.That(oldAmmo, Is.GreaterThan(0));
            string unlocks = RoguelikeRunApi.SaveUnlocks();
            ClickRow("EnterRunBattle");
            yield return SceneFlowTests.WaitForScene(SceneNames.Battle);
            yield return SceneFlowTests.WaitForTransitionEnd();
            var battle = UnityEngine.Object.FindObjectOfType<BattleController>();
            var input = UnityEngine.Object.FindObjectOfType<BattleInteractionController>();
            var hud = UnityEngine.Object.FindObjectOfType<BattleHud>();
            Assert.NotNull(battle);
            Assert.NotNull(input);
            Assert.NotNull(hud);
            Assert.IsTrue(battle.IsPlayerRunBattle);
            yield return Wait(() => battle.AllCrews.All(c => c.Alive && c.IsGrounded), "正式开局未落稳");

            int finishes = 0;
            MatchOutcome result = default;
            void Observe(MatchFinishedPayload ended) { finishes++; result = (MatchOutcome)ended.Outcome; }
            EventBus.Subscribe(BattleEvents.MatchFinished, Observe);
            try
            {
                Vector3[] positions = battle.AllCrews.Select(c => c.PhysicsCenter).ToArray();
                int[] hp = battle.AllCrews.Select(c => c.Health).ToArray();
                int[] stock = battle.AllCrews.Select(c => c.Inventory.CountUses(WeaponId.Cannonball)).ToArray();
                int scene = battle.LevelNumber;
                // Esc out of free camera uses the same visible confirm as the pause button.
                Assert.IsTrue(input.HandleEscape());
                Assert.IsTrue(BattleUiBridge.ConfirmDialogOpen && BattleApi.IsPaused);
                var confirm = SerializedButton(hud, "confirmOkButton");
                var cancel = SerializedButton(hud, "confirmCancelButton");
                yield return Wait(() => cancel != null && cancel.gameObject.activeInHierarchy && cancel.IsInteractable(),
                    "取消按钮不可用");
                var text = (UnityEngine.UI.MaskableGraphic)typeof(BattleHud).GetField("confirmMessage",
                    BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(hud);
                Assert.IsNotNull(text);
                Assert.AreEqual(UiStrings.RunConcedeConfirm, UiTextUtil.GetText(text));
                Click(cancel, "取消直接 Esc 的放弃窗口");
                Assert.IsFalse(BattleUiBridge.ConfirmDialogOpen || BattleApi.IsPaused);
                Assert.IsFalse(before.RunComplete || battle.IsMatchOver);
                Assert.AreEqual(0, finishes);
                Assert.AreSame(before, RoguelikeRunApi.Run);

                BattleUiBridge.RequestOpenPause();
                Assert.IsTrue(BattleApi.IsPaused);
                var leave = SerializedButton(hud, "pauseBackButton");
                yield return Wait(() => leave != null && leave.gameObject.activeInHierarchy && leave.IsInteractable(),
                    "暂停内放弃按钮不可用");
                Click(leave, "打开暂停内放弃确认");
                yield return Wait(() => cancel.gameObject.activeInHierarchy && cancel.IsInteractable(), "暂停确认没有取消按钮");
                Click(cancel, "取消后仍停留在暂停菜单");
                Assert.IsTrue(BattleApi.IsPaused);
                Assert.IsFalse(BattleUiBridge.ConfirmDialogOpen);
                Assert.AreSame(before, RoguelikeRunApi.Run);
                Assert.AreEqual(scene, battle.LevelNumber);
                Assert.AreEqual(oldAmmo, bag.AmmoRemaining);
                CollectionAssert.AreEqual(hp, battle.AllCrews.Select(c => c.Health));
                CollectionAssert.AreEqual(stock, battle.AllCrews.Select(c => c.Inventory.CountUses(WeaponId.Cannonball)));
                Assert.That(battle.AllCrews.Select((c, i) => Vector3.Distance(c.PhysicsCenter, positions[i])).Max(),
                    Is.LessThan(.02f), "取消不会重建战场或推棋");
                Assert.AreEqual(0, finishes);

                Click(leave, "重新打开确认");
                yield return Wait(() => confirm != null && confirm.gameObject.activeInHierarchy && confirm.IsInteractable(),
                    "确认放弃按钮不可用");
                Click(confirm, "确认放弃冒险");
                Assert.AreEqual(MatchOutcome.LevelFailed, result);
                Assert.AreEqual(1, finishes);
                Assert.IsTrue(battle.PlayerConcededRun && battle.IsMatchOver && before.RunFailed && before.RunComplete);
                Assert.IsFalse(BattleUiBridge.ConfirmDialogOpen || BattleApi.IsPaused);
                Assert.IsFalse(before.HasPendingLoot || before.HasPendingRoute || before.WorkshopPending);
                Assert.AreEqual(0, RoguelikeRunApi.LastBattle.ReviveQuotaSpent);
                Assert.AreEqual(unlocks, RoguelikeRunApi.SaveUnlocks());
                Assert.IsFalse(BattleApi.TryConcedePlayerRun(), "重复确认不能重放结算");
                yield return ReturnThroughResult();
                Assert.IsNull(FindRow("VisitWorkshop"));
                Assert.IsNull(FindRow("LootArmorShell"));
                ClickRow("EnterRunBattle");
                yield return SceneFlowTests.WaitForScene(SceneNames.Battle);
                yield return SceneFlowTests.WaitForTransitionEnd();
                var restarted = RoguelikeRunApi.Run;
                Assert.AreNotSame(before, restarted);
                Assert.IsFalse(restarted.RunComplete || restarted.RunFailed || restarted.HasPendingLoot ||
                    restarted.HasPendingRoute || restarted.WorkshopPending);
                Assert.That(restarted.Weapons.All(w => w.WeaponId != RoguelikeWeaponId.GamblerDice), Is.True);
                Assert.AreEqual(1, restarted.CurrentChapter);
                Assert.AreEqual(1, restarted.CurrentLevel);
                Assert.AreEqual(RoguelikeRules.InitialReviveQuota, restarted.ReviveQuota);
            }
            finally { EventBus.Unsubscribe(BattleEvents.MatchFinished, Observe); }
        }
    }
}
