using CheckersBrawl.UI;
using NUnit.Framework;

namespace CheckersBrawl.UI.Tests
{
    public sealed class BattleGuideRulesTests
    {
        [Test]
        public void ManualNamesItsRealControlsWithoutTeachingThoseInputsForOtherActions()
        {
            Assert.That(BattleGuideRules.Text(BattleGuideStage.Tide), Does.Contain("台面").And.Contain("W/S").And.Contain("放潮"));
            string full = BattleGuideRules.Text(BattleGuideStage.Manual);
            Assert.That(full, Does.Contain("A/D").And.Contain("W/S").And.Contain("空格")
                .And.Contain("Shift").And.Contain("回车").And.Contain("Q 切落点"));
            foreach (var stage in new[] { BattleGuideStage.PickBlue, BattleGuideStage.BlueAi,
                BattleGuideStage.PlaceFirst, BattleGuideStage.Field, BattleGuideStage.PassingTurn })
                Assert.That(BattleGuideRules.Text(stage), Does.Not.Contain("Q ").And.Not.Contain("W/S"));
        }

        [Test]
        public void CurrentActionAndOutcomeAreSpelledOutBeforeAndAfterAJump()
        {
            foreach (var side in new[] { BattleGuideStage.PickRed, BattleGuideStage.PickBlue })
                Assert.That(BattleGuideRules.Text(side), Does.Contain("P 暂停设置").And.Contain("中键平移")
                    .And.Contain("右键旋转").And.Contain("滚轮缩放"));
            Assert.That(BattleGuideRules.Text(BattleGuideStage.PickAction), Does.Contain("先跳再用道具").And.Contain("落定"));
            Assert.That(BattleGuideRules.Text(BattleGuideStage.ActionAfterJump),
                Does.Contain("还能用道具").And.Contain("不再换棋"));
            Assert.That(BattleGuideRules.JumpDescription(false, true), Does.Not.Contain("仍可"));
            Assert.That(BattleGuideRules.JumpDescription(true, true), Does.Contain("落地后仍可用道具"));
            Assert.That(BattleGuideRules.EndTurnDescription, Does.Contain("放弃剩余").And.Contain("落定"));
        }

        [TestCase(BattleGuideAimWarning.ExposedEdge, "台内", "靠边")]
        [TestCase(BattleGuideAimWarning.SharedImpact, "队友", "成团")]
        public void FootingAdviceChangesWithChoiceWithoutTakingOverConfirmation(
            BattleGuideAimWarning warning, string setup, string aim)
        {
            Assert.That(BattleGuideRules.Text(BattleGuideStage.PickAction, warning), Does.Contain(setup));
            string text = BattleGuideRules.Text(BattleGuideStage.PointJump, warning);
            Assert.That(BattleGuideRules.ShortGuide(BattleGuideStage.PointJump, warning, 0, text),
                Does.Contain(aim).And.Contain("回车确认").And.Not.Contain("落水"));
            // UI 只为跳跃或转场前的棋位询问地形建议；投掷的提示不必包含这种状态。
            Assert.That(BattleGuideRules.Text(BattleGuideStage.PointThrow),
                Does.Not.Contain(setup).And.Not.Contain(aim));
        }

        [TestCase(BattleGuideStage.PointJump, BattleGuideAimWarning.JumpFall)]
        [TestCase(BattleGuideStage.PointThrow, BattleGuideAimWarning.Fall)]
        [TestCase(BattleGuideStage.Manual, BattleGuideAimWarning.Fall)]
        public void DryExitIsNeverCalledWater(BattleGuideStage stage, BattleGuideAimWarning warning)
        {
            string text = BattleGuideRules.Text(stage, warning);
            Assert.That(text, Does.Contain("坠落").And.Not.Contain("落水"));
            Assert.That(BattleGuideRules.ShortGuide(stage, warning, 0, text),
                Does.Contain("坠落").And.Not.Contain("落水"));
        }

        [Test]
        public void AnchorDistinguishesRiskFromARealFriendlyInTheCircle()
        {
            string neutral = BattleGuideRules.Text(BattleGuideStage.Anchor);
            Assert.That(neutral, Does.Contain("同层").And.Contain("自己").And.Not.Contain("粉色棋"));
            Assert.That(BattleGuideRules.ShortGuide(BattleGuideStage.Anchor, BattleGuideAimWarning.None, 0, neutral),
                Does.Contain("同层").And.Contain("自己").And.Contain("回车确认"));
            Assert.That(BattleGuideRules.Text(BattleGuideStage.AnchorFriendly),
                Does.Contain("同层").And.Contain("粉色棋也会受伤").And.Contain("Esc 取消"));
        }

        [Test]
        public void NarrowViewportKeepsAnActualGuideAndMovesItAboveTheCommandColumn()
        {
            var broad = BattleGuideRules.PlaceAt(960f, 540f);
            Assert.That(broad.AboveControls, Is.False);
            Assert.That(broad.CommandReserve, Is.EqualTo(211f));
            var thin = BattleGuideRules.PlaceAt(160f, 120f);
            Assert.That(thin.AboveControls, Is.True);
            Assert.That(thin.Width, Is.EqualTo(144f));
            Assert.That(thin.Bottom(120f, 42f), Is.EqualTo(72f));
            Assert.That(BattleGuideRules.Text(BattleGuideStage.PointJump, BattleGuideAimWarning.JumpWater),
                Does.Contain("落水会出局"));
            Assert.That(BattleGuideRules.Text(BattleGuideStage.PointThrow, BattleGuideAimWarning.OutOfRange),
                Does.Contain("射程边界"));
        }
    }
}
