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
