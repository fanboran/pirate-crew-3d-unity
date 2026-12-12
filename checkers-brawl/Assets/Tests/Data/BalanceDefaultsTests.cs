using NUnit.Framework;
using CheckersBrawl.Battle;
using CheckersBrawl.Combat;
using CheckersBrawl.Data;

namespace CheckersBrawl.Tests
{
    /// <summary>
    /// BalanceConfig.Defaults 的纯 C# 断言（对应静态逆向文档 §5.3 / §3.1 / §1 / §7.3 / §4.1 / §5.2）。
    /// 直接断言 <see cref="BalanceConfig.Defaults"/>，不实例化 ScriptableObject。
    /// </summary>
    public class BalanceDefaultsTests
    {
        [Test]
        public void ExplosionAndKnockback_MatchDocument()
        {
            Assert.That(BalanceConfig.Defaults.ExplosionRadiusPadding, Is.EqualTo(20f), "§5.3");
            Assert.That(BalanceConfig.Defaults.KnockbackCoefficient, Is.EqualTo(0.06f), "§5.3");
            Assert.That(BalanceConfig.Defaults.KnockbackHorizontal, Is.EqualTo(5f), "§5.3");
            Assert.That(BalanceConfig.Defaults.KnockbackVertical, Is.EqualTo(6f), "§5.3");
        }

        [Test]
        public void PhysicsDefaults_MatchDocument()
        {
            Assert.That(BalanceConfig.Defaults.DefaultFriction, Is.EqualTo(2f), "§4.1 / §5.2");
            Assert.That(BalanceConfig.Defaults.DefaultBounce, Is.EqualTo(0.2f), "§4.1 / §5.2");
        }

        [Test]
        public void TurnAndFrameConstants_MatchDocument()
        {
            Assert.That(BalanceConfig.Defaults.InactivityFramesToAdvance, Is.EqualTo(10), "§3.1");
            Assert.That(BalanceConfig.Defaults.OriginalFps, Is.EqualTo(25), "§1");
        }

        [Test]
        public void ScoreConstants_MatchDocument()
        {
            Assert.That(BalanceConfig.Defaults.ScoreHealthWeight, Is.EqualTo(20f), "§7.3");
            Assert.That(BalanceConfig.Defaults.ScoreTurnPenalty, Is.EqualTo(25f), "§7.3");
            Assert.That(BalanceConfig.Defaults.ScoreFloorPerLevel, Is.EqualTo(10f), "§7.3");
        }

        [Test]
        public void CharacterAabb_MatchDocument()
        {
            Assert.That(BalanceConfig.Defaults.CharHalfWidth, Is.EqualTo(6f), "§4.1");
            Assert.That(BalanceConfig.Defaults.CharHalfHeight, Is.EqualTo(8f), "§4.1");
        }

        [Test]
        public void StandardBombDamage_MatchDocument()
        {
            Assert.That(BalanceConfig.Defaults.StandardBombDamage, Is.EqualTo(50f));
        }

        /// <summary>
        /// 半径契约的字面量锁：标准小炸弹的杀伤半径为一格（32px = 2 m）。
        /// 期望值不取自生产常量——常量被改成别的数时本用例要红。
        /// </summary>
        [Test]
        public void StandardBombRadius_IsOneTile()
        {
            Assert.That(ExplosionResolver.Radius(StandardBombRules.ExplosionSize), Is.EqualTo(32f).Within(1e-4f));
            Assert.That(LevelGeometry.PixelsToUnits(ExplosionResolver.Radius(StandardBombRules.ExplosionSize)),
                Is.EqualTo(LevelGeometry.SampleCellSize).Within(1e-4f));
        }

        /// <summary>
        /// 交叉一致性：运行时规则类持有的别名必须等于 BalanceConfig.Defaults 的单源值，
        /// 防止某处又把字面量写回去、两处各自漂移。
        /// </summary>
        [Test]
        public void CrossCheck_RuntimeRuleAliases()
        {
            Assert.That(BalanceConfig.Defaults.CharHalfWidth, Is.EqualTo(CrewCatalog.LeftExtent));
            Assert.That(BalanceConfig.Defaults.CharHalfWidth, Is.EqualTo(CrewCatalog.RightExtent));
            Assert.That(BalanceConfig.Defaults.CharHalfHeight, Is.EqualTo(CrewCatalog.TopExtent));
            Assert.That(BalanceConfig.Defaults.CharHalfHeight, Is.EqualTo(CrewCatalog.BottomExtent));
            Assert.That(BalanceConfig.Defaults.DefaultFriction, Is.EqualTo(CrewCatalog.Friction));
            Assert.That(BalanceConfig.Defaults.DefaultBounce, Is.EqualTo(CrewCatalog.Bounce));

            Assert.That(BalanceConfig.Defaults.InactivityFramesToAdvance, Is.EqualTo(TurnRules.DefaultInactivityThreshold));
            Assert.That((float)BalanceConfig.Defaults.OriginalFps, Is.EqualTo(LevelGeometry.FrameRate));
            Assert.That(BalanceConfig.Defaults.ScoreHealthWeight, Is.EqualTo(ScoreRules.HealthScorePerPoint));
            Assert.That(BalanceConfig.Defaults.ScoreTurnPenalty, Is.EqualTo(ScoreRules.TurnScorePenalty));
            Assert.That(BalanceConfig.Defaults.ScoreFloorPerLevel, Is.EqualTo(ScoreRules.LevelFloorPerIndex));
        }
    }
}
