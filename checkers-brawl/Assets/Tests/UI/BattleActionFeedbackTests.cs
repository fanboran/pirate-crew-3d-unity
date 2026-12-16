using CheckersBrawl.Battle;
using CheckersBrawl.Data;
using CheckersBrawl.UI;
using NUnit.Framework;

namespace CheckersBrawl.UI.Tests
{
    public sealed class BattleActionFeedbackTests
    {
        static BattleActionFeedback Battle(int side = 0)
        {
            var feedback = new BattleActionFeedback();
            feedback.StartBattle();
            feedback.AddSeat(0, 0, 1, 7); // 冒险中原棋号和当前席位不同。
            feedback.AddSeat(4, 0, 2, 12);
            feedback.AddSeat(3, 1, 2, 0); // 蓝方按队内席位，不按交错的 CrewId。
            feedback.StartTurn(side);
            return feedback;
        }

        static string Text(BattleActionFeedback feedback, BattleGuideStage stage, int coins = 0)
            => feedback.Text(stage, BattleGuideAimWarning.None, coins);

        [Test]
        public void BananaShowsTheActualActorAndOnlyTheLiveClickStageOffersDetonation()
        {
            var feedback = Battle();
            feedback.BeginThrow(new ThrowFeedbackPayload(1, 0, 0, WeaponId.Banana));
            Assert.That(Text(feedback, BattleGuideStage.BananaClick),
                Is.EqualTo("红方 #7 · 香蕉\n左键引爆"));
            Assert.That(Text(feedback, BattleGuideStage.PassingTurn), Does.Not.Contain("左键"));
            feedback.ResolveThrow(new ThrowFeedbackPayload(1, 0, 0, WeaponId.Banana, ThrowEndKind.Burst));
            Assert.That(Text(feedback, BattleGuideStage.PassingTurn),
                Is.EqualTo("红方 #7 · 香蕉\n引爆，未伤到棋子"));
        }

        [Test]
        public void BluePreparationUsesTheChosenSeatAndActualReleaseReplacesGenericAiText()
        {
            var feedback = Battle(1);
            feedback.PrepareAi(0);
            Assert.That(Text(feedback, BattleGuideStage.BlueAi), Is.EqualTo("蓝方行动中"));
            feedback.PrepareAi(3);
            Assert.That(Text(feedback, BattleGuideStage.BlueAi), Is.EqualTo("蓝方 #2 准备行动"));
            feedback.BeginThrow(new ThrowFeedbackPayload(1, 3, 1, WeaponId.Dynamite));
            Assert.That(Text(feedback, BattleGuideStage.BlueAi), Is.EqualTo("蓝方 #2 · 鸣铃\n正在结算"));
            feedback.ResolveThrow(new ThrowFeedbackPayload(1, 3, 1, WeaponId.Dynamite, ThrowEndKind.Burst,
                damage: 56, victimId: 4));
            Assert.That(Text(feedback, BattleGuideStage.BlueAi),
                Does.Contain("蓝方 #2 · 鸣铃").And.Contain("红方 #12").And.Contain("56 HP"));
        }

        [Test]
        public void ZeroDamagePushIsNotAnEmptyBurstOrDamage()
        {
            var feedback = Battle();
            feedback.BeginThrow(new ThrowFeedbackPayload(1, 0, 0, WeaponId.Banana));
            feedback.ResolveThrow(new ThrowFeedbackPayload(1, 0, 0, WeaponId.Banana, ThrowEndKind.Burst,
                pushOnlyCount: 1, victimId: 3));
            string text = Text(feedback, BattleGuideStage.PassingTurn);
            Assert.That(text, Does.Contain("只推开 1 枚棋子").And.Not.Contain("未伤到").And.Not.Contain("HP"));
        }

        [TestCase(ThrowEndKind.Water, "道具落水")]
        [TestCase(ThrowEndKind.Outside, "道具飞出场地")]
        [TestCase(ThrowEndKind.Other, "已出手")]
        public void UnknownAndTwoFormsOfPhysicalExpiryAreNotMisses(ThrowEndKind end, string expected)
        {
            var feedback = Battle();
            feedback.BeginThrow(new ThrowFeedbackPayload(1, 0, 0, WeaponId.Banana));
            feedback.ResolveThrow(new ThrowFeedbackPayload(1, 0, 0, WeaponId.Banana, end));
            Assert.That(Text(feedback, BattleGuideStage.PassingTurn),
                Does.Contain(expected).And.Not.Contain("未命中").And.Not.Contain("引爆"));
        }

        [Test]
        public void DelayedOrUnrelatedResultsAreNeverAttributedToTheCurrentItem()
        {
            var feedback = Battle();
            feedback.BeginThrow(new ThrowFeedbackPayload(1, 0, 0, WeaponId.Mine));
            feedback.BeginThrow(new ThrowFeedbackPayload(2, 0, 0, WeaponId.Banana));
            feedback.ResolveThrow(new ThrowFeedbackPayload(1, 0, 0, WeaponId.Mine, ThrowEndKind.Burst,
                damage: 20, victimId: 3));
            feedback.ResolveThrow(new ThrowFeedbackPayload(2, 0, 0, WeaponId.Mine, ThrowEndKind.Burst,
                damage: 9, victimId: 3));
            Assert.That(Text(feedback, BattleGuideStage.PassingTurn),
                Is.EqualTo("红方 #7 · 香蕉\n正在结算"));
            feedback.StartTurn(1);
            feedback.ResolveThrow(new ThrowFeedbackPayload(2, 0, 0, WeaponId.Banana, ThrowEndKind.Burst));
            Assert.That(Text(feedback, BattleGuideStage.BlueAi), Is.EqualTo("蓝方行动中"));
        }

        [Test]
        public void ExitsKeepCachedRosterIdentityAndNextTurnKeepsItsActualCommands()
        {
            var feedback = Battle(1);
            feedback.BeginThrow(new ThrowFeedbackPayload(1, 3, 1, WeaponId.Dynamite));
            feedback.RecordExit(new CrewDiedPayload(4, 0, "piece", CrewExitKind.Water));
            Assert.That(Text(feedback, BattleGuideStage.BlueAi), Does.Contain("\n红方 #12 落水出局"));
            feedback.StartTurn(0);
            Assert.That(Text(feedback, BattleGuideStage.PickRed),
                Does.Contain("左键选红棋").And.Not.Contain("鸣铃").And.Not.Contain("出局"));

            feedback.RecordExit(new CrewDiedPayload(66, 1, "unregistered", CrewExitKind.OutOfBounds));
            Assert.That(Text(feedback, BattleGuideStage.PassingTurn),
                Does.Contain("蓝方棋子 出界").And.Not.Contain("#"));
        }

        [Test]
        public void CoinsReportRealRemainingThrowsAndDoNotPromiseInputBeforeThePreviousOneSettles()
        {
            var feedback = Battle();
            feedback.BeginThrow(new ThrowFeedbackPayload(1, 0, 0, WeaponId.PiecesOfEight));
            Assert.That(Text(feedback, BattleGuideStage.SettlingAction, 5),
                Does.Contain("等落定 · 还剩 5 枚").And.Not.Contain("还可投"));
            Assert.That(Text(feedback, BattleGuideStage.ContinueCoins, 4),
                Does.Contain("红方 #7").And.Contain("还可投 4 枚金币"));
            Assert.That(Text(feedback, BattleGuideStage.PassingTurn), Does.Not.Contain("还剩"));
        }
    }
}
