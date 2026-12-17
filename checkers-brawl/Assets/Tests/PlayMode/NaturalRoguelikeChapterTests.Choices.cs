using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using CheckersBrawl.Battle;
using CheckersBrawl.Core;
using CheckersBrawl.Data;
using CheckersBrawl.Roguelike;
using NUnit.Framework;
using UnityEngine;

namespace CheckersBrawl.Tests
{
    public sealed partial class NaturalRoguelikeChapterTests
    {
        // 在原 FullRun 临时存档和时限内运行。只改红方的可见选择，战果、奖励、掉落和蓝方不作布置。
        bool RunChoices => _fullRun && Environment.GetEnvironmentVariable("PC3D_NATURAL_RUN_CHOICES") == "1";

        static IEnumerator VisitFirstWorkshop(RoguelikeRunState run)
        {
            Assert.AreEqual(0, run.CurrentStageIndex);
            Assert.IsFalse(run.HasPendingLoot);
            var before = run.RouteDoors.Where(d => !d.IsWorkshop).Select(DoorSignature).ToArray();
            int quota = run.ReviveQuota;
            ClickRow("VisitWorkshop");
            yield return Wait(() => run.WorkshopPending && FindRow("WorkshopNewDice") != null, "首胜无法组装骰组");
            ClickRow("WorkshopNewDice");
            yield return Wait(() => !run.WorkshopPending && run.HasPendingRoute, "组装后没有回到原路线");
            CollectionAssert.AreEqual(before, run.RouteDoors.Where(d => !d.IsWorkshop).Select(DoorSignature));
            Assert.IsNull(FindRow("VisitWorkshop"));
            Assert.AreEqual(quota, run.ReviveQuota);
            var bag = run.Weapons.Single(w => w.WeaponId == RoguelikeWeaponId.GamblerDice);
            Assert.AreEqual(7, bag.AmmoRemaining);
            Debug.Log($"[RunChoices] 工坊放弃补额度，组装骰组{bag.DiceSetNumber}，余{bag.AmmoRemaining}，复活{quota}；两门保留");
        }

        static Command UseCarriedDice(Command cmd, BattleTrace trace)
        {
            if (cmd.Jump || cmd.Die.HasValue || trace.DiceShots != 0 || cmd.Crew.CoinThrowsRemaining > 0 ||
                (cmd.Weapon != WeaponId.Cannonball && cmd.Weapon != WeaponId.Dynamite) ||
                BattleApi.CurrentDiceSet == null) return cmd;
            foreach (var die in DieOrder)
                if (BattleApi.DiceCount(die) > 0)
                    return new Command(cmd.Crew, cmd.Point, WeaponId.Cannonball, die: die, tactic: "跨战实掷");
            return cmd;
        }

        static IEnumerator RestartFromUnlockedKit(RoguelikeRunState old)
        {
            // 不写入里程碑。核对真实隔离盘上已落档的开放条件，再点新局的备选方案。
            Assert.IsTrue(RoguelikeRunApi.Unlocks.HasMilestone(RoguelikeMilestone.ClearFirstLevel));
            Assert.IsFalse(RoguelikeRunApi.HasUnsavedUnlocks, "解锁没有实存，不能把内存视作持久化");
            var data = SaveManager.Instance.TryLoadSlotQuiet(RoguelikeUnlockStore.Slot);
            Assert.NotNull(data);
            Assert.AreEqual(RoguelikeRunApi.SaveUnlocks(), data.GetData(RoguelikeUnlockStore.Key));
            bool dice = RoguelikeRunApi.Unlocks.HasMilestone(RoguelikeMilestone.FirstReviveSpent);
            yield return Wait(() => FindRow("OpeningBoots") != null, "首胜后无重开双跳");
            Assert.AreEqual(dice, FindRow("OpeningDice") != null);
            Assert.IsNull(FindRow("VisitWorkshop"));
            Assert.IsNull(FindRow("LootArmorShell"));
            ClickRow("OpeningBoots");
            yield return null;
            var fresh = RoguelikeRunApi.Run;
            Assert.AreNotSame(old, fresh);
            Assert.AreEqual(0, fresh.CurrentStageIndex);
            Assert.AreEqual(RoguelikeRules.InitialPieceCount, fresh.PieceCount);
            Assert.AreEqual(8, fresh.ReviveQuota);
            Assert.AreEqual(1, fresh.WeaponCount);
            Assert.IsFalse(fresh.HasPendingLoot || fresh.HasPendingRoute || fresh.WorkshopPending || fresh.RunComplete);
            Assert.IsTrue(fresh.Pieces[0].HasAttachment(AttachmentId.SpringBoots));
            Assert.AreEqual(1, fresh.Pieces.Sum(p => p.Attachments.Count));
            if (dice)
            {
                ClickRow("OpeningDice");
                yield return null;
                Assert.AreEqual(7, fresh.ReviveQuota);
                Assert.AreEqual(0, fresh.Pieces.Sum(p => p.Attachments.Count));
            }
            ClickRow("EnterRunBattle");
            yield return SceneFlowTests.WaitForScene(SceneNames.Battle);
            yield return SceneFlowTests.WaitForTransitionEnd();
            var battle = UnityEngine.Object.FindObjectOfType<BattleController>();
            Assert.IsTrue(battle.IsPlayerRunBattle);
            Assert.AreSame(fresh, RoguelikeRunApi.Run);
            Assert.IsNull(RoguelikeRunApi.LastBattle);
            Assert.IsFalse(RoguelikeRunApi.CanChangeOpening);
            var pawn = battle.GetTeam(0).Characters[0];
            var input = UnityEngine.Object.FindObjectOfType<BattleInteractionController>();
            Assert.IsTrue(input.SelectedCharacter == pawn || input.SelectUnit(pawn));
            Assert.AreEqual(!dice, (bool)typeof(CrewBase).GetField("_extraJump",
                BindingFlags.Instance | BindingFlags.NonPublic).GetValue(pawn));
            Assert.AreEqual(dice ? 1 : 0, BattleApi.DiceSets.Count);
            if (dice)
            {
                var bag = BattleApi.DiceSets[0];
                Assert.AreEqual(7, bag.AmmoRemaining);
                Assert.IsFalse(bag.HasBranch(RoguelikeCatalog.LoadedDiceBranch) ||
                    bag.HasBranch(RoguelikeCatalog.DoubleRollBranch));
            }
            Debug.Log($"[RunChoices] 隔离盘解锁已核，旧局结束于{old.CurrentChapter}-{old.CurrentLevel}，" +
                $"新1-1实战方案={fresh.Opening} 复活={fresh.ReviveQuota} 骰组={BattleApi.DiceSets.Count}");
        }
    }
}
