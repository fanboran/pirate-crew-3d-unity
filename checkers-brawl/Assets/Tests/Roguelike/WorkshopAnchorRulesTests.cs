using System.Linq;
using NUnit.Framework;

namespace CheckersBrawl.Roguelike.Tests
{
    public sealed class WorkshopAnchorRulesTests
    {
        [SetUp] public void SetUp() => RoguelikeRunApi.Reset();
        [TearDown] public void TearDown() => RoguelikeRunApi.Reset();

        static readonly int[] Maps = { 1, 5, 6, 7, 8, 9, 11 };

        static RoguelikeRunState Workshop(bool paidRevive)
        {
            var run = RoguelikeRunApi.StartNewRun(70232, Maps);
            int map = run.CurrentMapNumber;
            Assert.IsTrue(RoguelikeRunApi.RequestBattle(map));
            var binding = RoguelikeRunApi.BeginBattle(map, run.PieceCount, true, false);
            var fallen = new bool[run.PieceCount];
            fallen[1] = paidRevive;
            Assert.IsTrue(RoguelikeRunApi.FinishBattle(binding, true, fallen));
            Assert.IsTrue(RoguelikeRunApi.TrySkipLoot());
            Assert.IsTrue(RoguelikeRunApi.TryChooseDoor(run.RouteDoors.Single(d => d.IsWorkshop)));
            return run;
        }

        [Test]
        public void AnchorTradesOnlyCurrentWorkshopServiceKeepsDoorsAndFollowsThePawn()
        {
            var run = Workshop(true);
            int quota = run.ReviveQuota;
            int id = run.Pieces[1].Id;
            Assert.IsTrue(RoguelikeRunApi.CanWorkshopAnchor(id));
            Assert.IsFalse(RoguelikeRunApi.TryWorkshopAnchor(int.MaxValue));
            Assert.IsTrue(run.WorkshopPending, "坏目标不能消费工坊");

            Assert.IsTrue(RoguelikeRunApi.TryWorkshopAnchor(id));
            Assert.IsFalse(run.WorkshopPending);
            Assert.IsFalse(RoguelikeRunApi.TryWorkshopAnchor(run.Pieces[0].Id));
            Assert.IsFalse(RoguelikeRunApi.TryWorkshopResupply());
            Assert.IsFalse(RoguelikeRunApi.TryWorkshopDice());
            Assert.AreEqual(quota, run.ReviveQuota);
            Assert.AreEqual(2, run.RouteDoors.Count, "使用服务后恢复原战斗门");
            var grant = run.Weapons.Single(w => w.WeaponId == RoguelikeWeaponId.HeavyAnchor);
            Assert.AreEqual(id, grant.OwnerPieceId);

            Assert.IsTrue(RoguelikeRunApi.TryChooseDoor(run.RouteDoors[0]));
            Assert.IsTrue(RoguelikeRunApi.TrySwapFormation(1, 2));
            Assert.IsTrue(RoguelikeRunApi.RequestBattle(run.CurrentMapNumber));
            var binding = RoguelikeRunApi.BeginBattle(run.CurrentMapNumber, run.PieceCount, true, false);
            Assert.AreEqual(0, RoguelikeRunApi.PersonalAnchorGrant(binding, 1));
            Assert.AreEqual(RoguelikeRunApi.PersonalAnchorCharges, RoguelikeRunApi.PersonalAnchorGrant(binding, 2));
            Assert.AreEqual(0, RoguelikeRunApi.PersonalAnchorGrant(null, 2));

            RoguelikeRunApi.StartNewRun(99, Maps);
            Assert.AreEqual(0, RoguelikeRunApi.PersonalAnchorGrant(binding, 2));
            Assert.IsTrue(RoguelikeRunApi.Unlocks.IsUnlocked(AttachmentId.PersonalAnchor));
            Assert.IsFalse(RoguelikeRunApi.Run.Weapons.Any(w => w.WeaponId == RoguelikeWeaponId.HeavyAnchor));
        }

        [Test]
        public void KeepArmorOrReplace_AndOldEquipDoesNotConsumeServiceUntilAccepted()
        {
            var run = Workshop(true);
            var target = run.Pieces[2];
            for (int i = 0; i < RoguelikeRules.MaxAttachmentsPerPiece; i++)
                Assert.IsTrue(run.TryAttachItem(target.Id, AttachmentId.ArmorShell));

            Assert.IsFalse(RoguelikeRunApi.TryWorkshopAnchor(target.Id));
            Assert.IsFalse(RoguelikeRunApi.TryWorkshopAnchor(target.Id, AttachmentId.FirstAidKit));
            Assert.IsTrue(run.WorkshopPending);
            Assert.IsTrue(RoguelikeRunApi.TryWorkshopAnchor(target.Id, AttachmentId.ArmorShell));
            Assert.IsTrue(target.HasAttachment(AttachmentId.PersonalAnchor));
            Assert.AreEqual(RoguelikeRules.MaxAttachmentsPerPiece - 1,
                target.Attachments.Count(a => a == AttachmentId.ArmorShell));
        }

        [Test]
        public void AWorkshopStillChoicesBetweenSuppliesAndExistingBranches_NoAnchorBeforeUnlock()
        {
            var run = Workshop(false);
            int id = run.Pieces[0].Id;
            int quota = run.ReviveQuota;
            Assert.IsFalse(RoguelikeRunApi.CanWorkshopAnchor(id));
            Assert.IsFalse(RoguelikeRunApi.TryWorkshopAnchor(id));
            Assert.IsTrue(run.WorkshopPending);
            Assert.IsTrue(RoguelikeRunApi.TryWorkshopResupply());
            Assert.AreEqual(quota + RoguelikeRules.WorkshopReviveQuotaBonus, run.ReviveQuota);
            Assert.IsFalse(run.WorkshopPending);
        }
    }
}
