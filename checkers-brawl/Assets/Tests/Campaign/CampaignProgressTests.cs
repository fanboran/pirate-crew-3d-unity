using NUnit.Framework;
using CheckersBrawl.Campaign;

namespace CheckersBrawl.Tests
{
    /// <summary>
    /// 世界图进度（世界图 id → 星级）的纯 C# 断言。进度只剩「星级记录」一个职责
    /// （键 = 世界图 id，不做目录校验，任意非空 id 字符串可测——占位冻结线）。
    /// </summary>
    public class CampaignProgressTests
    {
        const string MapA = "wreck_hymn";   // 用例写入的 id（任意非空字符串均可写入，见上面的口径）

        const string NoMapSkipReason = "当前工程零世界图（八张世界图已删除待重做），用例待重做后自动生效";

        [Test]
        public void FreshProgress_IsEmpty()
        {
            var progress = new CampaignProgress();

            Assert.That(progress.GetStars(MapA), Is.EqualTo(0));
            Assert.That(progress.CompletedCount, Is.EqualTo(0));
            Assert.That(progress.TotalStars, Is.EqualTo(0));
        }

        [Test]
        public void CompleteLevel_KeepsBestStars()
        {

            var progress = new CampaignProgress();

            Assert.That(progress.CompleteLevel(MapA, 3), Is.True, "首次通关应记为改进");
            Assert.That(progress.CompleteLevel(MapA, 1), Is.False, "低星重打不降级");
            Assert.That(progress.GetStars(MapA), Is.EqualTo(3));
            Assert.That(progress.CompletedCount, Is.EqualTo(1));
            Assert.That(progress.TotalStars, Is.EqualTo(3));
        }

        [Test]
        public void CompleteLevel_IgnoresInvalidInput()
        {
            var progress = new CampaignProgress();

            Assert.That(progress.CompleteLevel(MapA, 0), Is.False, "0 星不算通关");
            // id 域不校验（占位冻结线，任意非空 id 可记）。
            Assert.That(progress.CompleteLevel(null, 3), Is.False);
            Assert.That(progress.CompleteLevel("", 3), Is.False);
            Assert.That(progress.CompletedCount, Is.EqualTo(0), "未通关不应计入通关数");
        }

        [Test]
        public void CompleteLevel_ClampsStarsToMax()
        {

            var progress = new CampaignProgress();

            progress.SetStars(MapA, 99);

            Assert.That(progress.GetStars(MapA), Is.EqualTo(StarRules.MaxStars));
        }

        [Test]
        public void SetStars_IgnoresInvalidStars()
        {
            var progress = new CampaignProgress();

            // id 域不校验（占位冻结线）；仍钉住非法星级不落表。
            progress.SetStars("any_id", 0);
            progress.SetStars("any_id", -1);
            progress.SetStars(null, 3);

            Assert.That(progress.CompletedCount, Is.EqualTo(0), "非法星级/空 id 不应落表");
        }

        [Test]
        public void CompletedMaps_CountOnceEvenIfReplayedBetter()
        {

            var progress = new CampaignProgress();
            progress.CompleteLevel(MapA, 1);
            progress.CompleteLevel(MapA, 3);

            Assert.That(progress.CompletedCount, Is.EqualTo(1));
            Assert.That(progress.TotalStars, Is.EqualTo(3));
        }

        [Test]
        public void TotalStars_SumsAcrossMaps()
        {

            var progress = new CampaignProgress();
            progress.CompleteLevel("wreck_hymn", 3);
            progress.CompleteLevel("atoll_ring", 2);

            Assert.That(progress.TotalStars, Is.EqualTo(5), "招募门槛（累计星数）的数据源");
        }

        [Test]
        public void Reset_ClearsEverything()
        {

            var progress = new CampaignProgress();
            progress.CompleteLevel(MapA, 3);

            progress.Reset();

            Assert.That(progress.CompletedCount, Is.EqualTo(0));
            Assert.That(progress.IsCompleted(MapA), Is.False);
        }
    }
}
