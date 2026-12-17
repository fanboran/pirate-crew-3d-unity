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

        [TestCase(CrewExitKind.Fall, 83, "红#7 坠落 · 余血 83")]
        [TestCase(CrewExitKind.Water, 83, "红#7 落水 · 余血 83")]
        [TestCase(CrewExitKind.OutOfBounds, 1, "红#7 出界 · 余血 1")]
        [TestCase(CrewExitKind.Health, 0, "红#7 生命耗尽")]
        public void GuardLossKeepsRunIdAndRealCauseWhenAnotherPawnFalls(CrewExitKind cause, int hp, string expected)
        {
            var f = new BattleActionFeedback();
            f.StartBattle();
            f.AddSeat(0, 0, 1, 7, true);
            f.AddSeat(4, 0, 2, 9);
            f.RecordExit(new CrewDiedPayload(4, 0, null, CrewExitKind.Water, 95));
            f.RecordExit(new CrewDiedPayload(0, 1, null, cause, hp));
            f.RecordExit(new CrewDiedPayload(0, 0, null));
            Assert.IsNull(f.GuardLoss);
            f.RecordExit(new CrewDiedPayload(0, 0, null, cause, hp));
            f.RecordExit(new CrewDiedPayload(3, 1, null, CrewExitKind.OutOfBounds, 9));
            f.StartTurn(1);
            Assert.AreEqual(expected, f.GuardLoss);
            f.StartBattle();
            f.AddSeat(0, 0, 1, 7);
            f.RecordExit(new CrewDiedPayload(0, 0, null, cause, hp));
            Assert.IsNull(f.GuardLoss);
        }

        [Test]
        public void WaterAndBoundaryKeepOriginalPieceNumberAfterTurnChangeAndResetBetweenBattles()
        {
            var feedback = Battle(1);
            feedback.StartTurn(0);
            Assert.That(feedback.ExitTitle(4, 0, CrewExitKind.Water), Is.EqualTo("红#12 落水"));
            Assert.That(feedback.ExitTitle(3, 1, CrewExitKind.OutOfBounds), Is.EqualTo("蓝#2 出界"));
            Assert.That(feedback.ExitTitle(4, 1, CrewExitKind.Water), Is.EqualTo("落水出局"));
            feedback.StartBattle();
            Assert.That(feedback.ExitTitle(4, 0, CrewExitKind.OutOfBounds), Is.EqualTo("界外出局"));
        }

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

        [TestCase(ThrowEndKind.Fall, "道具坠落")]
        [TestCase(ThrowEndKind.Water, "道具落水")]
        [TestCase(ThrowEndKind.Outside, "道具飞出场地")]
        [TestCase(ThrowEndKind.Other, "已出手")]
        public void UnknownAndPhysicalExpiryAreNotMisses(ThrowEndKind end, string expected)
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
        public void RecentHumanResultOutlivesTheAiTurnMarkerButYieldsToItsRealPreparation()
        {
            var feedback = Battle();
            feedback.BeginThrow(new ThrowFeedbackPayload(1, 0, 0, WeaponId.Banana));
            feedback.ResolveThrow(new ThrowFeedbackPayload(1, 0, 0, WeaponId.Banana, ThrowEndKind.Burst), now: 12.58f);
            feedback.RecordExit(new CrewDiedPayload(4, 0, "piece", CrewExitKind.Water));
            feedback.StartTurn(1, ai: true, now: 13f);

            Assert.That(feedback.Text(BattleGuideStage.BlueAi, default, 0, now: 13.4f),
                Is.EqualTo("红方 #7 · 香蕉\n引爆，未伤到棋子"));
            Assert.That(feedback.Text(BattleGuideStage.PickBlue, default, 0, now: 13.4f),
                Does.Contain("左键选蓝棋").And.Not.Contain("香蕉"));
            feedback.PrepareAi(3);
            Assert.That(feedback.ShowsHandoff(BattleGuideStage.BlueAi, now: 13.45f), Is.False);
            Assert.That(feedback.Text(BattleGuideStage.BlueAi, default, 0, now: 13.45f),
                Is.EqualTo("蓝方 #2 准备行动"));
        }

        [Test]
        public void HandoffDeadlineRunsFromResultAndCannotBlockAnUnannouncedNewThrow()
        {
            var feedback = Battle();
            feedback.BeginThrow(new ThrowFeedbackPayload(1, 0, 0, WeaponId.Banana));
            feedback.ResolveThrow(new ThrowFeedbackPayload(1, 0, 0, WeaponId.Banana, ThrowEndKind.Water), now: 10f);
            feedback.StartTurn(1, ai: true, now: 11.1f);
            Assert.That(feedback.ShowsHandoff(BattleGuideStage.BlueAi, now: 11.2f), Is.True);
            Assert.That(feedback.Text(BattleGuideStage.BlueAi, default, 0, now: 11.5f), Is.EqualTo("蓝方行动中"));

            feedback.StartTurn(0, now: 12f);
            feedback.BeginThrow(new ThrowFeedbackPayload(2, 0, 0, WeaponId.Banana));
            feedback.ResolveThrow(new ThrowFeedbackPayload(2, 0, 0, WeaponId.Banana, ThrowEndKind.Burst), now: 13f);
            feedback.StartTurn(1, ai: true, now: 13.1f);
            feedback.BeginThrow(new ThrowFeedbackPayload(3, 3, 1, WeaponId.Dynamite));
            Assert.That(feedback.Text(BattleGuideStage.BlueAi, default, 0, now: 13.2f),
                Is.EqualTo("蓝方 #2 · 鸣铃\n正在结算"));
        }

        [TestCase(ThrowEndKind.InFlight, true, false, 2f)]
        [TestCase(ThrowEndKind.Other, true, false, 2f)]
        [TestCase(ThrowEndKind.Burst, false, false, 2f)]
        [TestCase(ThrowEndKind.Burst, true, true, 2f)]
        [TestCase(ThrowEndKind.Burst, true, false, 4f)]
        public void HandoffRequiresRecentConfirmedHumanEffectAndAnIncomingComputer(
            ThrowEndKind result, bool enteringAi, bool outgoingAi, float swapTime)
        {
            var feedback = Battle();
            feedback.StartTurn(0, ai: outgoingAi, now: 1f);
            feedback.BeginThrow(new ThrowFeedbackPayload(1, 0, 0, WeaponId.Banana));
            feedback.ResolveThrow(new ThrowFeedbackPayload(1, 0, 0, WeaponId.Banana, result), now: 1.9f);
            feedback.StartTurn(1, ai: enteringAi, now: swapTime);
            Assert.That(feedback.ShowsHandoff(BattleGuideStage.BlueAi, now: swapTime), Is.False);
            Assert.That(feedback.Text(BattleGuideStage.PickBlue, default, 0, now: swapTime),
                Does.Contain("左键选蓝棋").And.Not.Contain("香蕉"));
        }


        [Test]
        public void FieldReceiptsDistinguishTheWaitingBeatAndRealMultipleHits()
        {
            var feedback = Battle();
            feedback.BeginThrow(new ThrowFeedbackPayload(1, 0, 0, WeaponId.Anchor));
            Assert.That(Text(feedback, BattleGuideStage.PassingTurn), Does.Contain("正在结算"));
            feedback.ResolveThrow(new ThrowFeedbackPayload(1, 0, 0, WeaponId.Anchor, ThrowEndKind.FieldComplete, 96));
            Assert.That(Text(feedback, BattleGuideStage.PassingTurn), Does.Contain("棋子合计 -96 HP"));
            feedback.BeginThrow(new ThrowFeedbackPayload(2, 0, 0, WeaponId.TidalWave));
            feedback.ResolveThrow(new ThrowFeedbackPayload(2, 0, 0, WeaponId.TidalWave, ThrowEndKind.FieldComplete));
            Assert.That(Text(feedback, BattleGuideStage.PassingTurn),
                Does.Contain("效果结束，未伤到棋子").And.Not.Contain("引爆"));
        }

        [Test]
        public void DyeShowsTheDifferenceBetweenAnImpactAndAnUntriggeredStain()
        {
            var feedback = Battle();
            var id = WeaponId.RumBottle;
            feedback.BeginThrow(new ThrowFeedbackPayload(1, 0, 0, id));
            feedback.ResolveThrow(new ThrowFeedbackPayload(1, 0, 0, id, ThrowEndKind.Paint));
            Assert.That(Text(feedback, BattleGuideStage.PassingTurn), Does.Contain("踩中 -7 HP").And.Not.Contain("直击"));
            feedback.BeginThrow(new ThrowFeedbackPayload(2, 0, 0, id));
            feedback.ResolveThrow(new ThrowFeedbackPayload(2, 0, 0, id, ThrowEndKind.Paint, 4));
            Assert.That(Text(feedback, BattleGuideStage.PassingTurn), Does.Contain("直击 -4 HP").And.Contain("已铺色线"));
            feedback.BeginThrow(new ThrowFeedbackPayload(3, 0, 0, id));
            feedback.ResolveThrow(new ThrowFeedbackPayload(3, 0, 0, id, ThrowEndKind.NoPaint));
            Assert.That(Text(feedback, BattleGuideStage.PassingTurn), Does.Contain("未能铺色").And.Not.Contain("HP"));
        }

        [Test]
        public void OneConfirmationDrivesTheWholeVolleyAndOnlyUniqueRealReceiptsCount()
        {
            var feedback = Battle();
            var id = WeaponId.PiecesOfEight;
            feedback.BeginThrow(new ThrowFeedbackPayload(1, 0, 0, id));
            Assert.That(Text(feedback, BattleGuideStage.SettlingAction, 7),
                Does.Contain("金币连发 · 待发 7 枚").And.Not.Contain("还可投"));
            feedback.BeginThrow(new ThrowFeedbackPayload(2, 0, 0, id));
            feedback.ResolveThrow(new ThrowFeedbackPayload(2, 0, 0, id, ThrowEndKind.Water));
            feedback.ResolveThrow(new ThrowFeedbackPayload(99, 0, 0, id, ThrowEndKind.Burst, 80));
            Assert.That(Text(feedback, BattleGuideStage.PassingTurn), Does.Contain("飞行中"));
            feedback.ResolveThrow(new ThrowFeedbackPayload(1, 0, 0, id, ThrowEndKind.Burst, 6));
            feedback.ResolveThrow(new ThrowFeedbackPayload(1, 0, 0, id, ThrowEndKind.Burst, 6));
            Assert.That(Text(feedback, BattleGuideStage.PassingTurn), Does.Contain("2 枚合计 -6 HP"));
            feedback.StartTurn(1, true, .5f);
            Assert.That(feedback.Text(BattleGuideStage.BlueAi, default, 0, .5f), Does.Contain("2 枚合计 -6 HP"));
        }
    }
}
