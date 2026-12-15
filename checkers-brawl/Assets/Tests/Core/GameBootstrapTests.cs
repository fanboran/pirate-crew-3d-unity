using System.Collections.Generic;
using NUnit.Framework;
using CheckersBrawl.Core;

namespace CheckersBrawl.Tests
{
    /// <summary>
    /// 接线发现的钉子测试（<see cref="GameBootstrap"/>）：唯一入口能发现哪些模块接线入口、
    /// 顺序是不是声明里写的那套。
    ///
    /// 【为什么要有它】"初始化顺序是显式代码而非执行时机"这条判据，必须能被命令复现——
    /// 否则它只是文档里的一句话。本文件把**启动期会执行的全部接线入口与顺序**钉死：
    ///   · 某个模块的接线入口被删/改名/丢掉特性 → 失败（静默失效的接线是最难查的故障）；
    ///   · 有人把 Order 调乱（比如让工具出图早于服务创建）→ 失败。
    ///
    /// 【本文件不调用 Initialize / ResetStatics 阶段】那两个阶段会碰 <c>Time.timeScale</c>、
    /// <c>new GameObject</c> 等原生调用，无头验证台跑不了（ECall 边界，见 external/harness/README）。
    /// 它们由 Unity batchmode 侧的冒烟收口；这里只验证"发现与顺序"。
    /// </summary>
    public class GameBootstrapTests
    {
        [SetUp]
        public void SetUp()
        {
            GameBootstrap.ResetDiscovery();
        }

        [TearDown]
        public void TearDown()
        {
            GameBootstrap.ResetDiscovery();
        }

        [Test]
        public void DescribeAll_FindsEveryExpectedParticipant()
        {
            var descriptions = new HashSet<string>();
            foreach (GameBootstrap.Entry entry in GameBootstrap.DescribeAll())
                descriptions.Add(entry.Description);

            // 全仓接线入口清单（由 Core/GameEntryPoint 一处调度）。
            string[] expected =
            {
                // ResetStatics：进入播放前清静态残留
                "CheckersBrawl.Battle.Levels.PendingLevel.ResetStatics",
                "CheckersBrawl.Campaign.CampaignApi.ResetStatics",
                "CheckersBrawl.CrewManagement.CrewManagementApi.ResetStatics",
                "CheckersBrawl.Battle.BattlePause.ResetStatics",
                "CheckersBrawl.Battle.BattleApi.ResetStatics",
                // Initialize：服务创建 / 事件订阅 / 命令行工具装配
                "CheckersBrawl.Audio.AudioService.Install",
                "CheckersBrawl.Campaign.CampaignApi.Install",
                "CheckersBrawl.Roguelike.RoguelikeUnlockStore.Install",
                "CheckersBrawl.ArtReview.PlayerArtCapture.Install",
                "CheckersBrawl.SceneKitPilot.SceneKitPilotCapture.Install",
            };

            var missing = new List<string>();
            for (int i = 0; i < expected.Length; i++)
            {
                if (!descriptions.Contains(expected[i]))
                    missing.Add(expected[i]);
            }

            Assert.That(missing, Is.Empty, "下列接线入口没被唯一入口发现：" + string.Join("、", missing));
        }

        [Test]
        public void DescribeAll_IsDeterministic()
        {
            var first = Snapshot();
            GameBootstrap.ResetDiscovery();
            var second = Snapshot();

            Assert.That(second, Is.EqualTo(first), "两次发现的顺序必须一致（顺序敏感 = 不可复现）");
        }

        /// <summary>
        /// 排序契约必须能吃**未排序输入**：把乱序的 Entry 交给生产比较器，断言结果按
        /// 阶段 → Order → 描述（ordinal）排好。只回读 <c>DescribeAll()</c> 是自证——
        /// 那串结果在 <c>Scan</c> 里已经被同一个比较器排过。
        /// </summary>
        [Test]
        public void CompareEntries_SortsUnsortedInputByPhaseThenOrderThenDescription()
        {
            var entries = new List<GameBootstrap.Entry>
            {
                new GameBootstrap.Entry(GameBootstrapPhase.Initialize, 5, "CheckersBrawl.Zeta.Install"),
                new GameBootstrap.Entry(GameBootstrapPhase.ResetStatics, 0, "CheckersBrawl.Beta.ResetStatics"),
                new GameBootstrap.Entry(GameBootstrapPhase.Initialize, 2, "CheckersBrawl.Mike.Install"),
                new GameBootstrap.Entry(GameBootstrapPhase.ResetStatics, 9, "CheckersBrawl.Alpha.ResetStatics"),
                new GameBootstrap.Entry(GameBootstrapPhase.Initialize, 2, "CheckersBrawl.Alpha.Install"),
            };

            entries.Sort(GameBootstrap.CompareEntries);

            string[] expected =
            {
                "CheckersBrawl.Beta.ResetStatics",     // ResetStatics / 0
                "CheckersBrawl.Alpha.ResetStatics",    // ResetStatics / 9
                "CheckersBrawl.Alpha.Install",         // Initialize / 2 / 描述序
                "CheckersBrawl.Mike.Install",          // Initialize / 2 / 描述序
                "CheckersBrawl.Zeta.Install",          // Initialize / 5
            };

            var actual = new string[entries.Count];
            for (int i = 0; i < entries.Count; i++)
                actual[i] = entries[i].Description;

            Assert.That(actual, Is.EqualTo(expected),
                "未排序输入没有排成「阶段 → Order → 描述」");
        }

        [Test]
        public void DescribeAll_ServiceAndWiringOrderIsExplicit()
        {
            IReadOnlyList<GameBootstrap.Entry> entries = GameBootstrap.DescribeAll();

            int audio = IndexOf(entries, "CheckersBrawl.Audio.AudioService.Install");
            int campaign = IndexOf(entries, "CheckersBrawl.Campaign.CampaignApi.Install");
            int artCapture = IndexOf(entries, "CheckersBrawl.ArtReview.PlayerArtCapture.Install");

            Assert.That(audio, Is.GreaterThanOrEqualTo(0));
            Assert.That(campaign, Is.GreaterThan(audio), "玩法接线晚于服务装配");
            Assert.That(artCapture, Is.GreaterThan(campaign),
                "命令行工具的最后装配位：工具要等服务与玩法接线都就位（否则出图链路取不到状态）");
        }

        [Test]
        public void ResetDiscovery_ThenScan_IsStable()
        {
            int before = GameBootstrap.DescribeAll().Count;

            GameBootstrap.ResetDiscovery();

            Assert.That(GameBootstrap.DescribeAll().Count, Is.EqualTo(before), "重新发现不该得到不同的集合");
        }

        [Test]
        public void EntryDescriptions_AreUnique()
        {
            var seen = new HashSet<string>();
            foreach (GameBootstrap.Entry entry in GameBootstrap.DescribeAll())
                Assert.That(seen.Add(entry.Description), Is.True, "接线入口重复：" + entry.Description);
        }

        static List<string> Snapshot()
        {
            var list = new List<string>();
            foreach (GameBootstrap.Entry entry in GameBootstrap.DescribeAll())
                list.Add((int)entry.Phase + ":" + entry.Order + ":" + entry.Description);
            return list;
        }

        static int IndexOf(IReadOnlyList<GameBootstrap.Entry> entries, string description)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].Description == description)
                    return i;
            }

            return -1;
        }
    }
}
