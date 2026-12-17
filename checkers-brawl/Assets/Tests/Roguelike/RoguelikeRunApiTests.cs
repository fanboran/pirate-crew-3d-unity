using System.Reflection;
using CheckersBrawl.Core;
using NUnit.Framework;

namespace CheckersBrawl.Roguelike.Tests
{
    /// <summary>
    /// 静态门面生命周期、开局替换、解锁存档往返与 GameBootstrap 复位入口登记。
    /// </summary>
    public class RoguelikeRunApiTests
    {
        [SetUp]
        public void SetUp()
        {
            RoguelikeRunApi.Reset();
        }

        [TearDown]
        public void TearDown()
        {
            RoguelikeRunApi.Reset();
        }

        [Test]
        public void OpeningChoicesSurviveDefeatOnlyAsUnlocksAndCannotBeFarmed()
        {
            var initial = RoguelikeRunApi.StartNewRun(77);
            Assert.IsFalse(RoguelikeRunApi.TryChangeOpening(RunOpening.Boots));
            Assert.IsFalse(RoguelikeRunApi.TryChangeOpening(RunOpening.Dice));
            Assert.IsTrue(RoguelikeRunApi.RequestBattle(1));
            var first = RoguelikeRunApi.BeginBattle(1, initial.PieceCount, true, false);
            var fallen = new bool[initial.PieceCount];
            fallen[2] = true;
            Assert.IsTrue(RoguelikeRunApi.FinishBattle(first, true, fallen));
            Assert.AreEqual(RunOpeningUnlocks.Boots | RunOpeningUnlocks.Dice, RoguelikeRunApi.LastBattle.EarnedOpenings);
            Assert.IsTrue(RoguelikeRunApi.HasUnsavedUnlocks, "收据新增不等于已存盘");
            Assert.IsTrue(RoguelikeRunApi.TryClaimDiceSet());
            Assert.IsTrue(RoguelikeRunApi.TryChooseDoor(initial.RouteDoors[0]));
            Assert.IsFalse(RoguelikeRunApi.TryChangeOpening(RunOpening.Dice));
            Assert.IsTrue(RoguelikeRunApi.RequestBattle(1));
            var second = RoguelikeRunApi.BeginBattle(1, initial.PieceCount, true, false);
            Assert.IsNull(RoguelikeRunApi.LastBattle, "实战开始不得沿用上场收据");
            Assert.IsTrue(RoguelikeRunApi.FinishBattle(second, false, fallen));
            Assert.AreEqual(RunOpeningUnlocks.None, RoguelikeRunApi.LastBattle.EarnedOpenings);
            string profile = RoguelikeRunApi.SaveUnlocks();
            RoguelikeRunApi.Reset();
            Assert.IsTrue(RoguelikeRunApi.TryLoadUnlocks(profile));
            var run = RoguelikeRunApi.StartNewRun(78);
            Assert.AreEqual(1, run.WeaponCount);
            Assert.AreEqual(RoguelikeRules.InitialReviveQuota, run.ReviveQuota);
            Assert.IsTrue(RoguelikeRunApi.TrySwapFormation(0, 1));
            int head = run.Pieces[0].Id;
            Assert.IsTrue(RoguelikeRunApi.TryChangeOpening(RunOpening.Boots));
            Assert.AreEqual(8, run.ReviveQuota);
            Assert.IsTrue(RoguelikeRunApi.TrySwapFormation(0, 2));
            Assert.AreEqual(head, run.BootsOwner);
            Assert.IsTrue(run.TryGetAttachmentBonusesAtSlot(2, out var bonus));
            Assert.AreEqual(1, bonus.ExtraJumps);
            Assert.IsFalse(RoguelikeRunApi.TryChangeOpening(RunOpening.Boots));
            Assert.IsTrue(RoguelikeRunApi.TryChangeOpening(RunOpening.Dice));
            Assert.AreEqual(7, run.ReviveQuota);
            Assert.IsEmpty(run.Pieces[2].Attachments);
            Assert.IsTrue(RoguelikeRunApi.TryChangeOpening(RunOpening.Standard));
            Assert.AreEqual(10, run.ReviveQuota);
            Assert.AreEqual(1, run.WeaponCount);
            Assert.IsTrue(RoguelikeRunApi.TryChangeOpening(RunOpening.Dice));
            Assert.IsTrue(RoguelikeRunApi.RequestBattle(1));
            Assert.IsFalse(RoguelikeRunApi.TryChangeOpening(RunOpening.Standard));
            var binding = RoguelikeRunApi.BeginBattle(1, run.PieceCount, true, false);
            Assert.AreEqual(2, run.WeaponCount);
            Assert.AreEqual(7, run.Weapons[1].AmmoRemaining);
            Assert.IsTrue(RoguelikeRunApi.TrySelectDie(binding, 1, DieKind.D6, out var choice));
            Assert.IsTrue(RoguelikeRunApi.TryConfirmDie(binding, choice, out _));
            Assert.AreEqual(6, run.Weapons[1].AmmoRemaining);
            RoguelikeRunApi.AbortBattle(binding);
            Assert.IsFalse(RoguelikeRunApi.TryChangeOpening(RunOpening.Standard));
            Assert.AreEqual(6, run.Weapons[1].AmmoRemaining);
            Assert.AreEqual(profile, RoguelikeRunApi.SaveUnlocks());
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Receipt_OnlyFreshOptions_TracksActualQuotaUseAndLeavesOldFileAlone(bool freeReviveFirst)
        {
            var run = RoguelikeRunApi.StartNewRun(77);
            var firstLosses = new bool[run.PieceCount];
            if (freeReviveFirst)
            {
                Assert.IsTrue(run.TryAttachItem(run.Pieces[0].Id, AttachmentId.FirstAidKit));
                firstLosses[0] = true;
            }
            Assert.IsTrue(RoguelikeRunApi.RequestBattle(1));
            var first = RoguelikeRunApi.BeginBattle(1, run.PieceCount, true, false);
            Assert.IsTrue(RoguelikeRunApi.FinishBattle(first, true, firstLosses));
            Assert.AreEqual(0, RoguelikeRunApi.LastBattle.ReviveQuotaSpent);
            Assert.AreEqual(RunOpeningUnlocks.Boots, RoguelikeRunApi.LastBattle.EarnedOpenings);
            Assert.IsTrue(RoguelikeRunApi.TrySkipLoot());
            Assert.IsTrue(RoguelikeRunApi.TryChooseDoor(run.RouteDoors[0]));
            Assert.IsTrue(RoguelikeRunApi.RequestBattle(1));
            var second = RoguelikeRunApi.BeginBattle(1, run.PieceCount, true, false);
            var fallen = new bool[run.PieceCount];
            fallen[0] = true;
            Assert.IsTrue(RoguelikeRunApi.FinishBattle(second, true, fallen));
            Assert.AreEqual(RunOpeningUnlocks.Dice, RoguelikeRunApi.LastBattle.EarnedOpenings);
            string profile = RoguelikeRunApi.SaveUnlocks();
            var repeat = RoguelikeRunApi.StartNewRun(78);
            Assert.IsNull(RoguelikeRunApi.LastBattle);
            Assert.IsTrue(RoguelikeRunApi.RequestBattle(1));
            var again = RoguelikeRunApi.BeginBattle(1, repeat.PieceCount, true, false);
            Assert.IsTrue(RoguelikeRunApi.FinishBattle(again, true, fallen));
            Assert.AreEqual(RunOpeningUnlocks.None, RoguelikeRunApi.LastBattle.EarnedOpenings);
            Assert.AreEqual(profile, RoguelikeRunApi.SaveUnlocks());
        }

        [Test]
        public void Receipt_PreviewEarlyLossAbortedSetupAndLegacyUnlocksDoNotAnnounce()
        {
            var preview = RoguelikeRunApi.BeginBattle(1, 1, true, true);
            Assert.IsNotNull(preview);
            Assert.IsTrue(RoguelikeRunApi.FinishBattle(preview, true, new[] { true }));
            Assert.AreEqual(RunOpeningUnlocks.None, RoguelikeRunApi.LastBattle.EarnedOpenings);
            Assert.IsFalse(RoguelikeRunApi.OpeningAvailable(RunOpening.Boots));
            var run = RoguelikeRunApi.StartNewRun(88);
            Assert.IsTrue(RoguelikeRunApi.RequestBattle(1));
            Assert.IsNull(RoguelikeRunApi.BeginBattle(2, run.PieceCount, true, false), "地图装配失败");
            Assert.IsNull(RoguelikeRunApi.LastBattle);
            Assert.IsTrue(RoguelikeRunApi.RequestBattle(1));
            var start = RoguelikeRunApi.BeginBattle(1, run.PieceCount, true, false);
            RoguelikeRunApi.AbortBattle(start);
            Assert.IsNull(RoguelikeRunApi.LastBattle);
            Assert.IsFalse(RoguelikeRunApi.FinishBattle(start, true, new bool[run.PieceCount]));
            Assert.IsTrue(RoguelikeRunApi.RequestBattle(1));
            var loss = RoguelikeRunApi.BeginBattle(1, run.PieceCount, true, false);
            Assert.IsTrue(RoguelikeRunApi.FinishBattle(loss, false, new bool[run.PieceCount]));
            Assert.AreEqual(RunOpeningUnlocks.None, RoguelikeRunApi.LastBattle.EarnedOpenings);
            Assert.IsFalse(RoguelikeRunApi.HasUnsavedUnlocks);

            Assert.IsTrue(RoguelikeRunApi.Unlocks.Unlock(AttachmentId.SpringBoots));
            Assert.IsTrue(RoguelikeRunApi.Unlocks.Unlock(RoguelikeWeaponId.GamblerDice));
            Assert.IsTrue(RoguelikeRunApi.TryLoadUnlocks(RoguelikeRunApi.SaveUnlocks()));
            Assert.IsFalse(RoguelikeRunApi.Unlocks.HasMilestone(RoguelikeMilestone.ClearFirstLevel));
            run = RoguelikeRunApi.StartNewRun(89);
            Assert.IsTrue(RoguelikeRunApi.RequestBattle(1));
            var battle = RoguelikeRunApi.BeginBattle(1, run.PieceCount, true, false);
            var losses = new bool[run.PieceCount];
            losses[0] = true;
            Assert.IsTrue(RoguelikeRunApi.FinishBattle(battle, true, losses));
            Assert.IsTrue(RoguelikeRunApi.HasUnsavedUnlocks, "老档照常保留本次其它里程碑奖励");
            Assert.AreEqual(RunOpeningUnlocks.None, RoguelikeRunApi.LastBattle.EarnedOpenings);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void PreparationIsOneBattleDoesNotReplaceGearAndCannotBypassLastDice(bool armor)
        {
            var run = RoguelikeRunApi.StartNewRun(17, new[] { 1, 5, 6, 7 });
            Assert.IsTrue(run.TryAddWeapon(RoguelikeWeaponId.GamblerDice, out int id));
            Assert.IsTrue(run.TryGetWeapon(id, out var bag));
            for (int kind = (int)DieKind.D8; kind <= (int)DieKind.Percentile; kind++)
                Assert.IsTrue(run.TryPlayDie(id, 0, (DieKind)kind, out _));
            var item = armor ? AttachmentId.ArmorShell : AttachmentId.SpringBoots;
            int owner = run.Pieces[0].Id;
            Assert.AreSame(bag, RoguelikeRunApi.TradeBag);
            Assert.IsTrue(run.TryAttachItem(run.Pieces[1].Id, item));
            Assert.IsFalse(RoguelikeRunApi.TryPrepare(bag, run.Pieces[1].Id, item));
            Assert.IsTrue(RoguelikeRunApi.TryPrepare(bag, owner, item));
            Assert.IsTrue(RoguelikeRunApi.TryCancelPreparation(run.Preparation));
            Assert.IsTrue(RoguelikeRunApi.TryPrepare(bag, owner, item));
            Assert.IsTrue(RoguelikeRunApi.TrySwapFormation(0, 2));
            Assert.IsTrue(RoguelikeRunApi.RequestBattle(1));
            Assert.IsFalse(RoguelikeRunApi.TryCancelPreparation(run.Preparation));
            Assert.IsNull(RoguelikeRunApi.BeginBattle(5, 4, true, false));
            Assert.AreEqual(2, bag.AmmoRemaining);
            Assert.IsTrue(RoguelikeRunApi.RequestBattle(1));
            var binding = RoguelikeRunApi.BeginBattle(1, 4, true, false);
            Assert.NotNull(binding);
            Assert.IsEmpty(run.Pieces[2].Attachments);
            Assert.IsTrue(run.TryGetAttachmentBonusesAtSlot(2, out var effect));
            Assert.AreEqual(armor, effect.ReducesKnockback);
            Assert.AreEqual(armor ? 0 : 1, effect.ExtraJumps);
            Assert.AreEqual(0, bag.AmmoRemaining);
            Assert.IsFalse(run.TryGetWeapon(id, out _));
            Assert.IsFalse(run.HasDiceUpgradeTarget);
            RoguelikeRunApi.AbortBattle(binding);
            Assert.IsTrue(RoguelikeRunApi.RequestBattle(1));
            binding = RoguelikeRunApi.BeginBattle(1, 4, true, false);
            Assert.IsTrue(RoguelikeRunApi.FinishBattle(binding, true, new bool[4]));
            Assert.IsNull(run.Preparation);
            Assert.IsTrue(RoguelikeRunApi.TrySkipLoot());
            Assert.IsTrue(RoguelikeRunApi.TryChooseDoor(run.RouteDoors[1]));
            int map = run.CurrentMapNumber;
            Assert.IsTrue(RoguelikeRunApi.RequestBattle(map));
            var next = RoguelikeRunApi.BeginBattle(map, 4, true, false);
            Assert.IsTrue(run.TryGetAttachmentBonusesAtSlot(2, out var clear));
            Assert.IsFalse(clear.ReducesKnockback);
            Assert.AreEqual(0, clear.ExtraJumps);
            Assert.IsTrue(RoguelikeRunApi.FinishBattle(next, true, new bool[4]));
            Assert.IsTrue(RoguelikeRunApi.CanForgeDice);
            Assert.IsTrue(RoguelikeRunApi.TryForgeDice(RoguelikeCatalog.LoadedDiceBranch));
            Assert.IsTrue(run.TryPlayDie(run.Weapons[1].InstanceId, 0, DieKind.D4, out _));
            Assert.IsTrue(RoguelikeRunApi.TryChooseDoor(run.RouteDoors[0]));
            Assert.IsNull(RoguelikeRunApi.TradeBag);
            Assert.IsFalse(RoguelikeRunApi.TryPrepare(run.Weapons[1], owner, item));
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(5)]
        public void WorkshopOrEliteUsesActualRemainingDiceAndKeepsTheDoor(int left)
        {
            var run = RoguelikeRunApi.StartNewRun(17, new[] { 1, 5, 6, 7, 8, 9, 11 });
            void Win()
            {
                Assert.IsTrue(RoguelikeRunApi.RequestBattle(run.CurrentMapNumber));
                var token = RoguelikeRunApi.BeginBattle(run.CurrentMapNumber, run.PieceCount, true, false);
                Assert.IsTrue(RoguelikeRunApi.FinishBattle(token, true, new bool[run.PieceCount]));
            }
            Win();
            Assert.IsFalse(RoguelikeRunApi.TryWorkshopDice());
            Assert.IsTrue(RoguelikeRunApi.TryClaimAttachment(run.Pieces[0].Id, AttachmentId.ArmorShell));
            int next = run.RouteDoors[1].MapNumber;
            int quota = run.ReviveQuota;
            Assert.IsTrue(RoguelikeRunApi.TryChooseDoor(run.RouteDoors[2]));
            Assert.IsTrue(RoguelikeRunApi.TryWorkshopDice());
            Assert.IsFalse(RoguelikeRunApi.TryWorkshopResupply());
            Assert.IsFalse(RoguelikeRunApi.TryWorkshopDice());
            Assert.AreEqual(quota, run.ReviveQuota);
            Assert.AreEqual(next, run.RouteDoors[1].MapNumber);
            Assert.AreEqual(2, run.RouteDoors.Count);
            Assert.IsTrue(RoguelikeRunApi.TryChooseDoor(run.RouteDoors[1]));
            Assert.AreEqual(RewardType.BuildTreeUpgrade, run.CurrentReward);
            Assert.IsTrue(RoguelikeRunApi.RequestBattle(next));
            var token = RoguelikeRunApi.BeginBattle(next, run.PieceCount, true, false);
            int id = run.Weapons[1].InstanceId;
            Assert.AreEqual(7, run.Weapons[1].AmmoRemaining);
            for (int i = 7; i > left; i--)
                Assert.IsTrue(run.TryFireWeapon(id, 0));
            Assert.IsTrue(RoguelikeRunApi.FinishBattle(token, true, new bool[run.PieceCount]));
            Assert.IsFalse(RoguelikeRunApi.TryForgeDice("unknown"));
            Assert.IsFalse(RoguelikeRunApi.TryClaimAttachment(1, AttachmentId.SpringBoots));
            if (left == 0)
            {
                Assert.IsFalse(run.TryGetWeapon(id, out _));
                Assert.IsTrue(RoguelikeRunApi.TryForgeDice(RoguelikeCatalog.DoubleRollBranch));
                Assert.AreNotEqual(id, run.Weapons[1].InstanceId);
            }
            else
            {
                Assert.IsFalse(RoguelikeRunApi.TryForgeDice(RoguelikeCatalog.DoubleRollBranch));
                Assert.IsTrue(RoguelikeRunApi.TryClaimDiceUpgrade(id, RoguelikeCatalog.DoubleRollBranch));
                Assert.AreEqual(id, run.Weapons[1].InstanceId);
            }
            Assert.IsFalse(RoguelikeRunApi.TryForgeDice(RoguelikeCatalog.LoadedDiceBranch));
            Assert.IsFalse(RoguelikeRunApi.TryClaimDiceUpgrade(id, RoguelikeCatalog.DoubleRollBranch));
            var chosen = run.Weapons[1];
            int ammo = left == 0 ? 7 : System.Math.Max(2, left);
            Assert.AreEqual(ammo, chosen.AmmoRemaining);
            Assert.IsTrue(chosen.CanPair);
            Assert.IsTrue(RoguelikeRunApi.TryChooseDoor(run.RouteDoors[0]));
            Assert.IsTrue(RoguelikeRunApi.RequestBattle(run.CurrentMapNumber));
            var third = RoguelikeRunApi.BeginBattle(run.CurrentMapNumber, run.PieceCount, true, false);
            Assert.IsTrue(RoguelikeRunApi.TrySelectDie(third, 1, DieKind.Percentile, out var one));
            Assert.IsTrue(one.NeedsPartner);
            DieKind other = left <= 1 ? DieKind.D4 : DieKind.D8;
            Assert.IsTrue(RoguelikeRunApi.TryPairDie(third, one, other, out var pair));
            Assert.IsTrue(RoguelikeRunApi.TryConfirmDie(third, pair, out _));
            Assert.AreEqual(ammo - 2, chosen.AmmoRemaining);
            Assert.AreEqual(ammo > 2, run.TryGetWeapon(chosen.InstanceId, out _));
        }

        [TestCase(false, false)]
        [TestCase(true, false)]
        [TestCase(false, true)]
        public void UpgradeDoor_SettlesOnceAgainstSurvivingSets(bool spent, bool complete)
        {
            var run = RoguelikeRunApi.StartNewRun(3);
            Assert.IsTrue(run.TryAddWeapon(RoguelikeWeaponId.GamblerDice, out int id));
            Assert.IsTrue(run.TryUnlockBranch(id, RoguelikeCatalog.DoubleRollBranch));
            if (complete) Assert.IsTrue(run.TryUnlockBranch(id, RoguelikeCatalog.LoadedDiceBranch));
            Assert.IsTrue(RoguelikeRunApi.RequestBattle(1));
            var first = RoguelikeRunApi.BeginBattle(1, run.PieceCount, true, false);
            Assert.IsTrue(RoguelikeRunApi.FinishBattle(first, true, new bool[run.PieceCount]));
            Assert.IsFalse(RoguelikeRunApi.TryClaimDiceUpgrade(id, RoguelikeCatalog.LoadedDiceBranch));
            Assert.IsTrue(RoguelikeRunApi.TrySkipLoot());
            foreach (var door in run.RouteDoors)
                if (!door.IsWorkshop && door.RewardType == RewardType.BuildTreeUpgrade &&
                    RoguelikeRunApi.TryChooseDoor(door)) break;
            Assert.AreEqual(RewardType.BuildTreeUpgrade, run.CurrentReward);
            Assert.IsTrue(RoguelikeRunApi.RequestBattle(1));
            var second = RoguelikeRunApi.BeginBattle(1, run.PieceCount, true, false);
            if (spent)
                for (int i = 0; i < 7; i++) Assert.IsTrue(run.TryFireWeapon(id, 2));
            Assert.IsTrue(RoguelikeRunApi.FinishBattle(second, true, new bool[run.PieceCount]));
            Assert.IsFalse(RoguelikeRunApi.TryClaimDiceUpgrade(-1, RoguelikeCatalog.LoadedDiceBranch));
            Assert.IsFalse(RoguelikeRunApi.TryClaimDiceUpgrade(id, RoguelikeCatalog.DoubleRollBranch));
            Assert.IsTrue(run.HasPendingLoot);
            if (spent || complete)
            {
                Assert.IsFalse(RoguelikeRunApi.HasDiceUpgradeLoot);
                Assert.IsTrue(RoguelikeRunApi.TryClaimDiceSet());
            }
            else
            {
                Assert.IsFalse(RoguelikeRunApi.TryClaimDiceSet());
                Assert.IsFalse(RoguelikeRunApi.TryClaimAttachment(run.Pieces[0].Id, AttachmentId.FirstAidKit));
                Assert.IsTrue(RoguelikeRunApi.TryClaimDiceUpgrade(id, RoguelikeCatalog.LoadedDiceBranch));
                Assert.IsTrue(run.HasUnlockedBranch(id, RoguelikeCatalog.LoadedDiceBranch));
            }
            Assert.IsFalse(RoguelikeRunApi.TrySkipLoot());
            Assert.IsFalse(run.HasPendingLoot);
        }

        [TestCase(DieKind.D4, 4, 4)]
        [TestCase(DieKind.D6, 6, 5)]
        [TestCase(DieKind.D8, 8, 7)]
        [TestCase(DieKind.D10, 10, 8)]
        [TestCase(DieKind.D12, 12, 10)]
        [TestCase(DieKind.D20, 20, 16)]
        [TestCase(DieKind.Percentile, 100, 76)]
        public void LoadedDice_KeepOneAndRewardHighFaces(DieKind kind, int sides, int firstHigh)
        {
            for (int value = 1; value <= sides; value++)
            {
                var plain = DieFace.Resolve(kind, value, false);
                var loaded = DieFace.Resolve(kind, value, true);
                Assert.AreEqual(value == 1, plain.IsDud);
                Assert.IsFalse(plain.GrantsBonus);
                Assert.IsFalse(loaded.IsDud);
                Assert.AreEqual(value >= firstHigh, loaded.GrantsBonus);
                Assert.AreEqual(value == sides ? 2 * value : value, loaded.Score);
                Assert.AreEqual(value == 1 ? 0 : loaded.Score, plain.Score);
            }
        }

        [Test]
        public void LoadedDice_BothFacesKeepUpgradeAfterSetIsConsumed()
        {
            var run = RoguelikeRunApi.StartNewRun(7);
            run.TryAddWeapon(RoguelikeWeaponId.GamblerDice, out int id);
            Assert.IsTrue(run.TryUnlockBranch(id, RoguelikeCatalog.DoubleRollBranch));
            Assert.IsTrue(run.TryUnlockBranch(id, RoguelikeCatalog.LoadedDiceBranch));
            foreach (var kind in new[] { DieKind.D4, DieKind.D8, DieKind.D10, DieKind.D12, DieKind.Percentile })
                Assert.IsTrue(run.TryPlayDie(id, 2, kind, out _));
            Assert.IsTrue(RoguelikeRunApi.RequestBattle(1));
            var binding = RoguelikeRunApi.BeginBattle(1, run.PieceCount, true, false);
            Assert.IsTrue(RoguelikeRunApi.TrySelectDie(binding, 2, DieKind.D6, out var first, id));
            Assert.IsTrue(RoguelikeRunApi.TryPairDie(binding, first, DieKind.D20, out var pair));
            Assert.IsTrue(RoguelikeRunApi.TryConfirmDie(binding, pair, out var roll));
            Assert.IsTrue(roll.Cost.WeaponDestroyed);
            Assert.IsFalse(run.TryGetWeapon(id, out _));
            Assert.IsFalse(roll.First.GrantsBonus);
            Assert.IsTrue(roll.Second.Value.GrantsBonus);
        }

        [Test]
        public void DiceSets_ExplicitSingleDoesNotSpendUpgradedCopies()
        {
            var run = RoguelikeRunApi.StartNewRun(7);
            run.TryAddWeapon(RoguelikeWeaponId.GamblerDice, out int normal);
            run.TryAddWeapon(RoguelikeWeaponId.GamblerDice, out int upgraded);
            Assert.IsTrue(run.TryUnlockBranch(upgraded, RoguelikeCatalog.DoubleRollBranch));
            Assert.IsTrue(RoguelikeRunApi.RequestBattle(1));
            var binding = RoguelikeRunApi.BeginBattle(1, run.PieceCount, true, false);
            Assert.IsTrue(RoguelikeRunApi.TrySelectDie(binding, 2, DieKind.D6, out var choice, normal));
            Assert.IsFalse(choice.NeedsPartner);
            Assert.IsTrue(RoguelikeRunApi.TryConfirmDie(binding, choice, out var result));
            Assert.IsFalse(result.Second.HasValue);
            Assert.IsFalse(RoguelikeRunApi.TrySelectDie(binding, 2, DieKind.D6, out _, normal));
            Assert.IsTrue(RoguelikeRunApi.TrySelectDie(binding, 2, DieKind.D6, out var pair, upgraded));
            Assert.IsTrue(pair.NeedsPartner);
            Assert.AreEqual(upgraded, pair.InstanceId);
            Assert.IsTrue(run.TryGetWeapon(upgraded, out var bag));
            Assert.AreEqual(7, bag.AmmoRemaining);
        }

        [Test]
        public void DiceSets_KeepNumbersAfterRemoval_AndFilterByOwnerAndBattle()
        {
            var run = RoguelikeRunApi.StartNewRun();
            run.TryAddWeapon(RoguelikeWeaponId.GamblerDice, out int first);
            run.TryAddWeapon(RoguelikeWeaponId.GamblerDice, out int personal, run.Pieces[1].Id);
            for (int i = 0; i < 7; i++) Assert.IsTrue(run.TryFireWeapon(first, 2));
            run.TryAddWeapon(RoguelikeWeaponId.GamblerDice, out int shared);
            Assert.IsTrue(RoguelikeRunApi.RequestBattle(1));
            var binding = RoguelikeRunApi.BeginBattle(1, run.PieceCount, true, false);
            var sets = new System.Collections.Generic.List<WeaponInstanceState>();
            RoguelikeRunApi.CollectDiceSets(binding, 1, sets);
            Assert.AreEqual(2, sets.Count);
            Assert.AreEqual(2, sets[0].DiceSetNumber);
            Assert.AreEqual(personal, sets[0].InstanceId);
            Assert.AreEqual(3, sets[1].DiceSetNumber);
            RoguelikeRunApi.CollectDiceSets(binding, 2, sets);
            Assert.AreEqual(1, sets.Count);
            Assert.AreEqual(shared, sets[0].InstanceId);
            Assert.IsFalse(RoguelikeRunApi.TrySelectDie(binding, 2, DieKind.D4, out _, personal));
            Assert.IsFalse(RoguelikeRunApi.TrySelectDie(binding, 2, DieKind.D4, out _, first));
            RoguelikeRunApi.AbortBattle(binding);
            RoguelikeRunApi.CollectDiceSets(binding, 1, sets);
            Assert.IsEmpty(sets);
            Assert.IsFalse(RoguelikeRunApi.TrySelectDie(binding, 1, DieKind.D4, out _, shared));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void DiceUpgrade_RequiresWorkshop_RejectsInvalidId_AndConsumesOnce(bool loaded)
        {
            bool Upgrade(int set) => loaded ? RoguelikeRunApi.TryWorkshopLoadedDice(set)
                : RoguelikeRunApi.TryWorkshopDoubleRoll(set);
            string branch = loaded ? RoguelikeCatalog.LoadedDiceBranch : RoguelikeCatalog.DoubleRollBranch;
            var run = RoguelikeRunApi.StartNewRun(7);
            Assert.IsTrue(run.TryAddWeapon(RoguelikeWeaponId.GamblerDice, out int id));
            Assert.IsTrue(RoguelikeRunApi.RequestBattle(1));
            var binding = RoguelikeRunApi.BeginBattle(1, run.PieceCount, true, false);
            Assert.IsTrue(RoguelikeRunApi.FinishBattle(binding, true, new bool[run.PieceCount]));
            Assert.IsTrue(RoguelikeRunApi.TrySkipLoot());

            Assert.IsFalse(Upgrade(id));

            bool enteredWorkshop = false;
            foreach (var door in run.RouteDoors)
            {
                if (door.IsWorkshop)
                {
                    Assert.IsTrue(RoguelikeRunApi.TryChooseDoor(door));
                    enteredWorkshop = true;
                    break;
                }
            }
            Assert.IsTrue(enteredWorkshop);

            Assert.IsTrue(run.WorkshopPending);
            Assert.IsFalse(Upgrade(-1));
            Assert.IsTrue(run.WorkshopPending);

            Assert.IsTrue(Upgrade(id));
            Assert.IsTrue(run.HasUnlockedBranch(id, branch));
            Assert.IsFalse(Upgrade(id));
            Assert.IsFalse(RoguelikeRunApi.TryWorkshopResupply());
            Assert.IsTrue(run.HasUnlockedBranch(id, branch));
        }

        [Test]
        public void Pair_UsesUpgradedSetOnly_AndRevalidatesBeforeSpendingEitherDie()
        {
            var run = RoguelikeRunApi.StartNewRun(7);
            run.TryAddWeapon(RoguelikeWeaponId.GamblerDice, out int normal);
            run.TryAddWeapon(RoguelikeWeaponId.GamblerDice, out int id);
            Assert.IsTrue(run.TryUnlockBranch(id, RoguelikeCatalog.DoubleRollBranch));
            Assert.IsTrue(RoguelikeRunApi.RequestBattle(1));
            var binding = RoguelikeRunApi.BeginBattle(1, run.PieceCount, true, false);
            Assert.IsTrue(RoguelikeRunApi.TrySelectDie(binding, 2, DieKind.D6, out var first));
            Assert.AreEqual(id, first.InstanceId);
            Assert.IsTrue(first.NeedsPartner);
            Assert.IsFalse(RoguelikeRunApi.TryConfirmDie(binding, first, out _));
            Assert.IsFalse(RoguelikeRunApi.TryPairDie(binding, first, DieKind.D6, out _));
            Assert.IsTrue(RoguelikeRunApi.TryPairDie(binding, first, DieKind.D20, out var pair));
            Assert.IsTrue(run.TryPlayDie(id, 2, DieKind.D20, out _));
            Assert.IsFalse(RoguelikeRunApi.TryConfirmDie(binding, pair, out _));
            run.TryGetWeapon(id, out var bag);
            Assert.AreEqual(1, bag.DiceCount(DieKind.D6));
            run.TryGetWeapon(normal, out var other);
            Assert.AreEqual(7, other.AmmoRemaining);
        }

        [Test]
        public void Pair_SameKindNeedsTwoCopies_SingleRemainingDieCanFinishSet()
        {
            var run = RoguelikeRunApi.StartNewRun(7);
            run.TryAddWeapon(RoguelikeWeaponId.GamblerDice, out int id);
            run.TryUnlockBranch(id, RoguelikeCatalog.DoubleRollBranch);
            run.TryResupplyTotalAmmo(id, 1);
            Assert.IsTrue(RoguelikeRunApi.RequestBattle(1));
            var binding = RoguelikeRunApi.BeginBattle(1, run.PieceCount, true, false);
            Assert.IsTrue(RoguelikeRunApi.TrySelectDie(binding, 2, DieKind.D4, out var first));
            Assert.IsTrue(RoguelikeRunApi.TryPairDie(binding, first, DieKind.D4, out var pair));
            Assert.IsTrue(RoguelikeRunApi.TryConfirmDie(binding, pair, out var roll));
            Assert.AreEqual(DieKind.D4, roll.Second.Value.Kind);
            Assert.AreEqual(6, roll.Cost.AmmoRemainingAfter);
            Assert.IsFalse(RoguelikeRunApi.TryConfirmDie(binding, pair, out _));
            for (int i = 0; i < 5; i++) Assert.IsTrue(run.TryFireWeapon(id, 2));
            Assert.IsTrue(RoguelikeRunApi.TrySelectDie(binding, 2, DieKind.Percentile, out var last));
            Assert.IsFalse(last.NeedsPartner);
            Assert.IsTrue(RoguelikeRunApi.TryConfirmDie(binding, last, out var final));
            Assert.IsFalse(final.Second.HasValue);
            Assert.IsTrue(final.Cost.WeaponDestroyed);
        }

        [Test]
        public void DiceSet_WhenNoPieceFalls_RemainsLockedAndPreservesReward()
        {
            var run = RoguelikeRunApi.StartNewRun();
            Assert.IsTrue(RoguelikeRunApi.RequestBattle(7));

            var binding = RoguelikeRunApi.BeginBattle(7, run.PieceCount, true, false);
            var fallen = new bool[run.PieceCount];
            Assert.IsTrue(RoguelikeRunApi.FinishBattle(binding, true, fallen));

            var weaponCountBeforeAttempt = run.WeaponCount;
            Assert.IsFalse(RoguelikeRunApi.CanClaimDiceSet);
            Assert.IsFalse(RoguelikeRunApi.TryClaimDiceSet());
            Assert.IsTrue(run.HasPendingLoot);
            Assert.AreEqual(weaponCountBeforeAttempt, run.WeaponCount);
        }

        [Test]
        public void Dice_ReviveLootIsSharedAcrossNextBattle_AndChoiceCommitsOnce()
        {
            var run = RoguelikeRunApi.StartNewRun(19);
            Assert.IsTrue(RoguelikeRunApi.RequestBattle(1));
            var first = RoguelikeRunApi.BeginBattle(1, run.PieceCount, true, false);
            var fallen = new bool[first.Count];
            fallen[0] = true;
            Assert.IsTrue(RoguelikeRunApi.FinishBattle(first, true, fallen));
            Assert.IsTrue(RoguelikeRunApi.CanClaimDiceSet);
            int before = run.WeaponCount;
            Assert.IsTrue(RoguelikeRunApi.TryClaimDiceSet());
            Assert.IsFalse(run.HasPendingLoot);
            Assert.IsFalse(RoguelikeRunApi.TrySkipLoot());
            Assert.IsFalse(RoguelikeRunApi.TryClaimDiceSet());
            Assert.AreEqual(before + 1, run.WeaponCount);
            Assert.IsFalse(RoguelikeRunApi.TryClaimAttachment(first[0], AttachmentId.FirstAidKit));
            foreach (var door in run.RouteDoors)
                if (!door.IsWorkshop)
                {
                    Assert.IsTrue(RoguelikeRunApi.TryChooseDoor(door));
                    break;
                }

            Assert.IsTrue(RoguelikeRunApi.RequestBattle(2));
            var battle = RoguelikeRunApi.BeginBattle(2, run.PieceCount, true, false);
            Assert.IsTrue(RoguelikeRunApi.TrySelectDie(battle, 0, DieKind.D4, out var old));
            Assert.IsTrue(RoguelikeRunApi.TrySelectDie(battle, 0, DieKind.D20, out var chosen));
            Assert.IsFalse(RoguelikeRunApi.TryConfirmDie(battle, old, out _));
            RoguelikeRunApi.CancelDie(old);
            Assert.IsFalse(RoguelikeRunApi.TryConfirmDie(first, chosen, out _));
            Assert.AreEqual(1, RoguelikeRunApi.DiceCount(battle, 1, DieKind.D20));
            Assert.IsTrue(RoguelikeRunApi.TryConfirmDie(battle, chosen, out var roll));
            Assert.That(roll.First.Value, Is.InRange(1, 20));
            Assert.AreEqual(6, roll.Cost.AmmoRemainingAfter);
            Assert.IsFalse(RoguelikeRunApi.TryConfirmDie(battle, chosen, out _));
            Assert.AreEqual(0, RoguelikeRunApi.DiceCount(battle, 1, DieKind.D20));
            Assert.AreEqual(1, RoguelikeRunApi.DiceCount(battle, 1, DieKind.D4));
        }

        [Test]
        public void Dice_AbortAndCancelKeepStockAndRandomSequence()
        {
            int Play(bool interrupt)
            {
                var run = RoguelikeRunApi.StartNewRun(82);
                run.TryAddWeapon(RoguelikeWeaponId.GamblerDice, out _, run.Pieces[1].Id);
                Assert.IsTrue(RoguelikeRunApi.RequestBattle(1));
                var battle = RoguelikeRunApi.BeginBattle(1, run.PieceCount, true, false);
                if (interrupt)
                {
                    Assert.IsFalse(RoguelikeRunApi.TrySelectDie(battle, 0, DieKind.Percentile, out _));
                    Assert.IsTrue(RoguelikeRunApi.TrySelectDie(battle, 1, DieKind.Percentile, out var cancel));
                    RoguelikeRunApi.CancelDie(cancel);
                    Assert.IsFalse(RoguelikeRunApi.TryConfirmDie(battle, cancel, out _));
                    Assert.IsTrue(RoguelikeRunApi.TrySelectDie(battle, 1, DieKind.Percentile, out var stale));
                    RoguelikeRunApi.AbortBattle(battle);
                    Assert.IsTrue(RoguelikeRunApi.RequestBattle(1));
                    battle = RoguelikeRunApi.BeginBattle(1, run.PieceCount, true, false);
                    Assert.IsFalse(RoguelikeRunApi.TryConfirmDie(battle, stale, out _));
                }
                Assert.IsTrue(RoguelikeRunApi.TrySelectDie(battle, 1, DieKind.Percentile, out var die));
                Assert.IsTrue(RoguelikeRunApi.TryConfirmDie(battle, die, out var roll));
                Assert.AreEqual(100, roll.First.Sides);
                return roll.First.Value;
            }
            Assert.AreEqual(Play(false), Play(true));
        }

        [Test]
        public void Preview_RestartsWithoutGrantingUnlocks()
        {
            var first = RoguelikeRunApi.BeginBattle(7, 2, true, true);
            Assert.That(RoguelikeRunApi.FinishBattle(first, true, new[] { true, false }), Is.True);
            Assert.That(RoguelikeRunApi.Unlocks.HasMilestone(RoguelikeMilestone.ClearFirstLevel), Is.False);
            var next = RoguelikeRunApi.BeginBattle(7, 3, true, true);
            Assert.That(next.Count, Is.EqualTo(3));
            Assert.That(RoguelikeRunApi.LastBattle, Is.Null);
            Assert.That(RoguelikeRunApi.Run.ReviveQuota, Is.EqualTo(RoguelikeRules.InitialReviveQuota));
        }

        [TestCase(0, 0)]
        [TestCase(11, 1)]
        [TestCase(19, 2)]
        public void FullRoute_LocksTheChosenMapAndGivesOneWorkshopPerChapter(int seed, int path)
        {
            var maps = new[] { 1, 5, 6, 7, 8, 9, 11 };
            var run = RoguelikeRunApi.StartNewRun(seed, maps);
            var visited = new System.Collections.Generic.HashSet<int>();
            int workshops = 0;
            for (int i = 0; i < RoguelikeRules.TotalBattleLevels; i++)
            {
                int number = run.CurrentMapNumber;
                Assert.Contains(number, maps);
                visited.Add(number);
                Assert.IsTrue(RoguelikeRunApi.RequestBattle(number));
                var binding = RoguelikeRunApi.BeginBattle(number, run.PieceCount, true, false);
                Assert.IsNotNull(binding);
                Assert.IsTrue(RoguelikeRunApi.FinishBattle(binding, true, new bool[run.PieceCount]));
                Assert.IsFalse(RoguelikeRunApi.RequestBattle(number));
                if (run.RunComplete) break;
                Assert.IsFalse(RoguelikeRunApi.TryChooseDoor(run.RouteDoors[0]));
                Assert.IsTrue(RoguelikeRunApi.TrySkipLoot());
                var left = run.RouteDoors[0];
                var right = run.RouteDoors[1];
                Assert.AreNotEqual(number, left.MapNumber);
                Assert.AreNotEqual(number, right.MapNumber);
                Assert.AreNotEqual(left.MapNumber, right.MapNumber);
                if (run.RouteDoors.Count == 3)
                {
                    Assert.IsTrue(RoguelikeRunApi.TryChooseDoor(run.RouteDoors[2]));
                    Assert.IsTrue(RoguelikeRunApi.TryWorkshopResupply());
                    Assert.IsFalse(RoguelikeRunApi.TryWorkshopResupply());
                    Assert.IsFalse(RoguelikeRunApi.TryChooseDoor(left));
                    Assert.AreEqual(2, run.RouteDoors.Count);
                    Assert.AreEqual(left.MapNumber, run.RouteDoors[0].MapNumber);
                    Assert.AreEqual(right.MapNumber, run.RouteDoors[1].MapNumber);
                    workshops++;
                }

                var door = run.RouteDoors[path == 2 ? i % 2 : path];
                Assert.IsTrue(RoguelikeRunApi.TryChooseDoor(door));
                Assert.AreEqual(door.MapNumber, run.CurrentMapNumber);
                Assert.AreEqual(door.NodeType, run.CurrentNode);
                Assert.AreEqual(run.IsCurrentBossLevel, run.CurrentNode == NodeType.Boss);
                Assert.IsFalse(RoguelikeRunApi.RequestBattle(number), "不能借旧入口把路线换回上一张地图");
            }
            Assert.AreEqual(RoguelikeRules.ChapterCount, workshops);
            Assert.GreaterOrEqual(visited.Count, maps.Length - 1);
            Assert.That(run.CurrentStageIndex, Is.EqualTo(RoguelikeRules.TotalBattleLevels - 1));
            Assert.That(run.RunComplete && !run.HasPendingRoute, Is.True);
            Assert.That(RoguelikeRunApi.Unlocks.HasMilestone(RoguelikeMilestone.DefeatChapterBoss), Is.True);
            Assert.That(RoguelikeRunApi.Unlocks.HasMilestone(RoguelikeMilestone.CompleteRun), Is.True);
        }

        [Test]
        public void DistinctForecastBecomesActualDoorsAcrossWorkshopsAndChapters()
        {
            int[] maps = { 1, 5, 6, 7, 8, 9, 11 };
            for (int seed = 0; seed < 96; seed++)
            {
                var run = RoguelikeRunApi.StartNewRun(seed, maps);
                (int Left, int Right) promised = default;
                for (int stage = 0; stage < RoguelikeRules.TotalBattleLevels; stage++)
                {
                    int map = run.CurrentMapNumber;
                    Assert.IsTrue(RoguelikeRunApi.RequestBattle(map));
                    var binding = RoguelikeRunApi.BeginBattle(map, run.PieceCount, true, false);
                    Assert.IsTrue(RoguelikeRunApi.FinishBattle(binding, true, new bool[run.PieceCount]));
                    if (run.RunComplete)
                    {
                        Assert.AreEqual((0, 0), promised);
                        Assert.AreEqual(RoguelikeRules.TotalBattleLevels - 1, stage);
                        break;
                    }
                    Assert.IsTrue(RoguelikeRunApi.TrySkipLoot());
                    var a = run.RouteDoors[0];
                    var b = run.RouteDoors[1];
                    if (stage > 0) Assert.AreEqual(promised, (a.MapNumber, b.MapNumber));
                    Assert.AreNotEqual(map, a.MapNumber);
                    Assert.AreNotEqual(map, b.MapNumber);
                    if (stage == RoguelikeRules.TotalBattleLevels - 2)
                    {
                        Assert.AreEqual((0, 0), a.Following);
                        Assert.AreEqual((0, 0), b.Following);
                    }
                    else
                    {
                        Assert.AreNotEqual(a.Following, b.Following);
                        Assert.AreNotEqual(a.Following, (b.Following.Right, b.Following.Left));
                        foreach (var door in new[] { a, b })
                        {
                            Assert.Contains(door.Following.Left, maps);
                            Assert.Contains(door.Following.Right, maps);
                            Assert.AreNotEqual(door.MapNumber, door.Following.Left);
                            Assert.AreNotEqual(door.MapNumber, door.Following.Right);
                            Assert.AreNotEqual(door.Following.Left, door.Following.Right);
                        }
                    }
                    if (run.RouteDoors.Count == 3)
                    {
                        Assert.IsTrue(RoguelikeRunApi.TryChooseDoor(run.RouteDoors[2]));
                        Assert.IsTrue(RoguelikeRunApi.TryWorkshopResupply());
                        Assert.AreEqual(a.Following, run.RouteDoors[0].Following);
                        Assert.AreEqual(b.Following, run.RouteDoors[1].Following);
                    }
                    var chosen = run.RouteDoors[(seed >> (stage % 6)) & 1];
                    promised = chosen.Following;
                    Assert.IsTrue(RoguelikeRunApi.TryChooseDoor(chosen));
                }
            }
        }

        [Test]
        public void EliteLoot_OffersASetWithoutRequiringACasualtyOrGrantingTheUnlock()
        {
            var run = RoguelikeRunApi.StartNewRun(7, new[] { 1, 5, 7 });
            Assert.IsTrue(RoguelikeRunApi.RequestBattle(1));
            var first = RoguelikeRunApi.BeginBattle(1, 4, true, false);
            Assert.IsTrue(RoguelikeRunApi.FinishBattle(first, true, new bool[4]));
            Assert.IsFalse(RoguelikeRunApi.CanClaimDiceSet);
            Assert.IsTrue(RoguelikeRunApi.TrySkipLoot());
            Assert.IsTrue(RoguelikeRunApi.TryChooseDoor(run.RouteDoors[1]));
            Assert.AreEqual(NodeType.Elite, run.CurrentNode);
            Assert.IsTrue(RoguelikeRunApi.RequestBattle(run.CurrentMapNumber));
            var second = RoguelikeRunApi.BeginBattle(run.CurrentMapNumber, 4, true, false);
            Assert.IsTrue(RoguelikeRunApi.FinishBattle(second, true, new bool[4]));
            Assert.IsTrue(RoguelikeRunApi.TryClaimDiceSet());
            Assert.IsFalse(RoguelikeRunApi.Unlocks.IsUnlocked(RoguelikeWeaponId.GamblerDice));
        }

        [Test]
        public void Victory_UsesOpeningOrder_AndSettlesOnce()
        {
            var run = RoguelikeRunApi.StartNewRun();
            run.TrySwapPieces(0, 2);
            int victim = run.Pieces[0].Id;
            Assert.That(RoguelikeRunApi.RequestBattle(7), Is.True);
            var binding = RoguelikeRunApi.BeginBattle(7, 4, true, false);
            run.TrySwapPieces(0, 2);
            var fallen = new[] { true, false, false, false };
            Assert.That(RoguelikeRunApi.FinishBattle(binding, true, fallen), Is.True);
            Assert.That(RoguelikeRunApi.FinishBattle(binding, true, fallen), Is.False);
            Assert.That(RoguelikeRunApi.LastBattle.RevivedPieceIds, Is.EqualTo(new[] { victim }));
            Assert.That(run.ReviveQuota, Is.EqualTo(9));
            Assert.That(run.HasPendingLoot && run.HasPendingRoute, Is.True);
            Assert.That(RoguelikeRunApi.RequestBattle(7), Is.False);
            Assert.That(RoguelikeRunApi.Unlocks.HasMilestone(RoguelikeMilestone.ClearFirstLevel), Is.True);
            Assert.That(RoguelikeRunApi.Unlocks.HasMilestone(RoguelikeMilestone.FirstReviveSpent), Is.True);
        }

        [Test]
        public void OrdinaryBattle_HotSeat_AndMismatchedRoster_LeaveRunAlone()
        {
            var run = RoguelikeRunApi.Run;
            Assert.That(RoguelikeRunApi.BeginBattle(7, 4, true, false), Is.Null);
            RoguelikeRunApi.RequestBattle(7);
            Assert.That(RoguelikeRunApi.BeginBattle(7, 4, false, false), Is.Null);
            Assert.That(RoguelikeRunApi.BattleRequested, Is.False);
            RoguelikeRunApi.RequestBattle(7);
            Assert.That(RoguelikeRunApi.BeginBattle(7, 3, true, false), Is.Null);
            Assert.That(RoguelikeRunApi.BeginBattle(7, 3, true, true), Is.Null);
            Assert.That(RoguelikeRunApi.Run, Is.SameAs(run));
            Assert.That(RoguelikeRunApi.LastBattle, Is.Null);
        }

        [TestCase(AttachmentId.ArmorShell)]
        [TestCase(AttachmentId.SpringBoots)]
        public void FirstVictory_OffersUnlockedItemOnce(AttachmentId item)
        {
            var run = RoguelikeRunApi.StartNewRun(7);
            int id = run.Pieces[0].Id;
            Assert.IsTrue(run.TryAttachItem(id, AttachmentId.SpringBoots));
            Assert.IsTrue(RoguelikeRunApi.RequestBattle(1));
            var first = RoguelikeRunApi.BeginBattle(1, 4, true, false);
            Assert.IsTrue(RoguelikeRunApi.FinishBattle(first, true, new bool[4]));
            Assert.IsFalse(RoguelikeRunApi.TryClaimAttachment(id, AttachmentId.SpringBoots));
            Assert.IsFalse(RoguelikeRunApi.TryClaimAttachment(id, AttachmentId.SniperScope));
            Assert.IsTrue(run.HasPendingLoot);
            Assert.IsTrue(RoguelikeRunApi.TryClaimAttachment(first[1], item));
            Assert.IsTrue(run.Pieces[1].HasAttachment(item));
            Assert.IsFalse(RoguelikeRunApi.TryClaimAttachment(id, AttachmentId.FirstAidKit));
        }

        [Test]
        public void FullPiece_OnlyExplicitValidReplacementConsumesReward()
        {
            var run = RoguelikeRunApi.StartNewRun(7);
            var piece = run.Pieces[0];
            int id = piece.Id;
            const AttachmentId armor = AttachmentId.ArmorShell;
            const AttachmentId kit = AttachmentId.FirstAidKit;
            const AttachmentId boots = AttachmentId.SpringBoots;
            Assert.IsTrue(run.TryAttachItem(id, armor));
            Assert.IsTrue(run.TryAttachItem(id, boots));
            Assert.IsTrue(run.TryAttachItem(id, armor));
            Assert.IsTrue(RoguelikeRunApi.RequestBattle(1));
            var first = RoguelikeRunApi.BeginBattle(1, 4, true, false);
            Assert.IsTrue(RoguelikeRunApi.FinishBattle(first, true, new bool[4]));

            Assert.IsFalse(RoguelikeRunApi.TryClaimAttachment(id, kit));
            Assert.IsFalse(RoguelikeRunApi.TryClaimAttachment(id, armor, armor));
            Assert.IsFalse(RoguelikeRunApi.TryClaimAttachment(id, boots, armor));
            Assert.IsFalse(RoguelikeRunApi.TryClaimAttachment(id, kit, AttachmentId.SniperScope));
            Assert.IsFalse(RoguelikeRunApi.TryClaimAttachment(first[1], kit, armor));
            CollectionAssert.AreEqual(new[] { armor, boots, armor }, piece.Attachments);
            Assert.IsTrue(run.HasPendingLoot);

            Assert.IsTrue(RoguelikeRunApi.TryClaimAttachment(id, kit, armor));
            CollectionAssert.AreEqual(new[] { kit, boots, armor }, piece.Attachments);
            Assert.IsFalse(run.HasPendingLoot);
            Assert.IsFalse(RoguelikeRunApi.TryClaimAttachment(id, kit, boots));
            Assert.IsTrue(run.TryGetAttachmentBonusesAtSlot(0, out var bonuses));
            Assert.AreEqual(40, bonuses.MaxHealthBonus);
            Assert.AreEqual(1, bonuses.ExtraJumps);
        }

        [Test]
        public void TwoBattles_RewardFollowsPieceAndProtectsQuotaOnce()
        {
            var run = RoguelikeRunApi.StartNewRun(7);
            Assert.IsTrue(RoguelikeRunApi.RequestBattle(1));
            var first = RoguelikeRunApi.BeginBattle(1, 4, true, false);
            Assert.IsTrue(RoguelikeRunApi.FinishBattle(first, true, new bool[4]));
            RouteDoor door = null;
            foreach (var option in run.RouteDoors)
                if (!option.IsWorkshop) door = option;
            Assert.NotNull(door);
            Assert.IsFalse(RoguelikeRunApi.TryChooseDoor(door));
            Assert.IsFalse(RoguelikeRunApi.TryClaimAttachment(-1, AttachmentId.FirstAidKit));
            Assert.IsTrue(RoguelikeRunApi.TryClaimAttachment(first[0], AttachmentId.FirstAidKit));
            Assert.IsFalse(RoguelikeRunApi.TryClaimAttachment(first[1], AttachmentId.FirstAidKit));
            Assert.IsTrue(RoguelikeRunApi.TryChooseDoor(door));
            Assert.IsFalse(RoguelikeRunApi.TryChooseDoor(door));
            run.TrySwapPieces(0, 2);
            Assert.IsTrue(RoguelikeRunApi.RequestBattle(1));
            var second = RoguelikeRunApi.BeginBattle(1, 4, true, false);
            Assert.IsTrue(RoguelikeRunApi.FinishBattle(second, true, new[] { true, false, true, false }));
            Assert.AreEqual(9, run.ReviveQuota);
            CollectionAssert.AreEqual(new[] { first[0] }, RoguelikeRunApi.LastBattle.FirstAidKitUsedPieceIds);
            Assert.IsEmpty(run.GetAttachmentsAtSlot(2));
            Assert.IsFalse(RoguelikeRunApi.TryWorkshopResupply());
        }

        [Test]
        public void Formation_SwapsOnlyBeforeConfirmationAndCarriesItem()
        {
            Assert.IsFalse(RoguelikeRunApi.TrySwapFormation(0, 1));
            var run = RoguelikeRunApi.StartNewRun(17);
            int id = run.Pieces[0].Id;
            Assert.IsTrue(run.TryAttachItem(id, AttachmentId.FirstAidKit));
            Assert.IsTrue(RoguelikeRunApi.TrySwapFormation(0, 2));
            Assert.IsTrue(RoguelikeRunApi.RequestBattle(1));
            Assert.IsFalse(RoguelikeRunApi.TrySwapFormation(2, 1));
            var binding = RoguelikeRunApi.BeginBattle(1, 4, true, false);
            Assert.AreEqual(id, binding[2]);
            Assert.IsFalse(RoguelikeRunApi.TrySwapFormation(2, 1));
            Assert.IsTrue(RoguelikeRunApi.FinishBattle(binding, true, new[] { false, false, true, false }));
            Assert.IsFalse(RoguelikeRunApi.TrySwapFormation(2, 1));
            CollectionAssert.AreEqual(new[] { id }, RoguelikeRunApi.LastBattle.FirstAidKitUsedPieceIds);
        }

        [Test]
        public void Request_LevelMismatchCannotLeakIntoRetry()
        {
            RoguelikeRunApi.StartNewRun();
            Assert.IsFalse(RoguelikeRunApi.RequestBattle(0));
            Assert.IsTrue(RoguelikeRunApi.RequestBattle(7));
            Assert.IsFalse(RoguelikeRunApi.RequestBattle(8));
            Assert.IsNull(RoguelikeRunApi.BeginBattle(8, 4, true, false));
            Assert.IsNull(RoguelikeRunApi.BeginBattle(7, 4, true, false));
            Assert.IsNull(RoguelikeRunApi.LastBattle);
        }

        [Test]
        public void Request_ReorderedPiecesRequireFreshConfirmation()
        {
            var run = RoguelikeRunApi.StartNewRun();
            Assert.IsTrue(RoguelikeRunApi.RequestBattle(7));
            run.TrySwapPieces(0, 2);
            Assert.IsNull(RoguelikeRunApi.BeginBattle(7, 4, true, false));
            Assert.IsTrue(RoguelikeRunApi.RequestBattle(7));
            var binding = RoguelikeRunApi.BeginBattle(7, 4, true, false);
            Assert.AreEqual(run.Pieces[0].Id, binding[0]);
        }

        [Test]
        public void Request_CancelOrNewRunLeavesSameLevelOrdinary()
        {
            RoguelikeRunApi.StartNewRun();
            Assert.IsTrue(RoguelikeRunApi.RequestBattle(7));
            RoguelikeRunApi.CancelRequest();
            Assert.IsNull(RoguelikeRunApi.BeginBattle(7, 4, true, false));
            Assert.IsTrue(RoguelikeRunApi.RequestBattle(7));
            RoguelikeRunApi.StartNewRun();
            Assert.IsNull(RoguelikeRunApi.BeginBattle(7, 4, true, false));
        }

        [Test]
        public void CancelAndReplace_RejectStaleResults()
        {
            var old = RoguelikeRunApi.BeginBattle(7, 3, true, true);
            Assert.That(old.Count, Is.EqualTo(3));
            RoguelikeRunApi.AbortBattle(old);
            Assert.That(RoguelikeRunApi.FinishBattle(old, false, new bool[3]), Is.False);
            RoguelikeRunApi.RequestBattle(7);
            var retry = RoguelikeRunApi.BeginBattle(7, 3, true, false);
            var run = RoguelikeRunApi.StartNewRun();
            Assert.That(RoguelikeRunApi.FinishBattle(retry, false, new bool[3]), Is.False);
            RoguelikeRunApi.RequestBattle(7);
            var current = RoguelikeRunApi.BeginBattle(7, 4, true, false);
            RoguelikeRunApi.AbortBattle(retry);
            Assert.That(RoguelikeRunApi.FinishBattle(current, false, new bool[4]), Is.True);
            Assert.That(run.RunFailed && run.RunComplete, Is.True);
            Assert.That(run.HasPendingLoot || run.HasPendingRoute, Is.False);
            Assert.That(RoguelikeRunApi.RequestBattle(7), Is.False);
        }

        [Test]
        public void Reset_ClearsRunAndUnlocks_AndLazyRunCreatesDefaultState()
        {
            Assert.That(RoguelikeRunApi.HasActiveRun, Is.False);
            Assert.That(RoguelikeRunApi.Unlocks.UnlockCount, Is.EqualTo(7), "解锁进度懒创建默认池");

            RoguelikeRunState lazyRun = RoguelikeRunApi.Run;
            Assert.That(RoguelikeRunApi.HasActiveRun, Is.True);
            Assert.That(lazyRun.Seed, Is.EqualTo(RoguelikeRunApi.DefaultSeed));
            Assert.That(lazyRun.PieceCount, Is.EqualTo(4));
            Assert.That(lazyRun.ReviveQuota, Is.EqualTo(10));

            Assert.That(RoguelikeRunApi.StartNewRun(7).Seed, Is.EqualTo(7));
            Assert.That(RoguelikeRunApi.Run.Seed, Is.EqualTo(7));

            Assert.That(
                RoguelikeRunApi.TryRecordMilestone(RoguelikeMilestone.ClearFirstLevel, out RoguelikeMilestoneResult result),
                Is.True);
            Assert.That(result.HasNewUnlocks, Is.True);

            RoguelikeRunApi.Reset();

            Assert.That(RoguelikeRunApi.HasActiveRun, Is.False);
            Assert.That(RoguelikeRunApi.Run.Seed, Is.EqualTo(0), "Reset 后重新懒创建默认局");
            Assert.That(RoguelikeRunApi.Unlocks.HasMilestone(RoguelikeMilestone.ClearFirstLevel), Is.False);
            Assert.That(RoguelikeRunApi.Unlocks.UnlockCount, Is.EqualTo(7));
        }

        [Test]
        public void StartNewRun_ReplacesRun_ButKeepsMetaUnlocks()
        {
            Assert.That(
                RoguelikeRunApi.TryRecordMilestone(RoguelikeMilestone.BarrelChainReaction, out _),
                Is.True);
            int unlockCount = RoguelikeRunApi.Unlocks.UnlockCount;

            RoguelikeRunState run = RoguelikeRunApi.StartNewRun(42);
            Assert.That(run.Seed, Is.EqualTo(42));
            Assert.That(RoguelikeRunApi.Run.Seed, Is.EqualTo(42));
            Assert.That(RoguelikeRunApi.Unlocks.UnlockCount, Is.EqualTo(unlockCount), "开新局不清局外解锁");
            Assert.That(RoguelikeRunApi.Unlocks.HasMilestone(RoguelikeMilestone.BarrelChainReaction), Is.True);

            RoguelikeRunApi.AbandonRun();
            Assert.That(RoguelikeRunApi.HasActiveRun, Is.False);
            Assert.That(RoguelikeRunApi.Unlocks.HasMilestone(RoguelikeMilestone.BarrelChainReaction), Is.True);
        }

        [Test]
        public void SaveAndLoadUnlocks_RoundTrip_InvalidInputKeepsExistingState()
        {
            Assert.That(
                RoguelikeRunApi.TryRecordMilestone(RoguelikeMilestone.ClearFirstLevel, out _),
                Is.True);
            string saved = RoguelikeRunApi.SaveUnlocks();
            Assert.That(saved, Does.StartWith("v1;"));

            RoguelikeRunApi.Reset();
            Assert.That(RoguelikeRunApi.HasActiveRun, Is.False);

            Assert.That(RoguelikeRunApi.TryLoadUnlocks(saved), Is.True);
            Assert.That(RoguelikeRunApi.Unlocks.HasMilestone(RoguelikeMilestone.ClearFirstLevel), Is.True);
            Assert.That(RoguelikeRunApi.Unlocks.IsUnlocked(RoguelikeWeaponId.HeavyAnchor), Is.True);
            Assert.That(RoguelikeRunApi.SaveUnlocks(), Is.EqualTo(saved));

            Assert.That(RoguelikeRunApi.TryLoadUnlocks("not-a-valid-payload"), Is.False);
            Assert.That(RoguelikeRunApi.Unlocks.HasMilestone(RoguelikeMilestone.ClearFirstLevel), Is.True,
                "读取失败不应覆盖现有解锁进度");
            Assert.That(RoguelikeRunApi.Unlocks.IsUnlocked(RoguelikeWeaponId.HeavyAnchor), Is.True);
        }

        [Test]
        public void TryRecordMilestone_InvalidMilestone_ReturnsFalse()
        {
            Assert.That(
                RoguelikeRunApi.TryRecordMilestone((RoguelikeMilestone)99, out RoguelikeMilestoneResult result),
                Is.False);
            Assert.That(result.Valid, Is.False);
            Assert.That(RoguelikeRunApi.Unlocks.UnlockCount, Is.EqualTo(7));
        }

        [Test]
        public void ResetStatics_IsRegisteredAsGameBootstrapResetEntry()
        {
            MethodInfo method = typeof(RoguelikeRunApi).GetMethod(
                "ResetStatics",
                BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);

            Assert.That(method, Is.Not.Null, "缺少 GameBootstrap 复位方法 ResetStatics");
            GameBootstrapAttribute attribute = method.GetCustomAttribute<GameBootstrapAttribute>();
            Assert.That(attribute, Is.Not.Null, "ResetStatics 必须标注 [GameBootstrap]");
            Assert.That(attribute.Phase, Is.EqualTo(GameBootstrapPhase.ResetStatics));
            Assert.That(attribute.Order, Is.EqualTo(35));
        }
    }
}
