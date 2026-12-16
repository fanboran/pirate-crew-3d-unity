using System.Linq;
using NUnit.Framework;
using CheckersBrawl.Rendering.Pixelart;
using UnityEngine;

namespace CheckersBrawl.Tests
{
    /// <summary>
    /// 像素化"真实内容"试点场景**取景表**（<see cref="PixelartLevelScene"/>）的契约断言
    /// （纯 C#——表与查询全是静态数据/静态方法，无 GameObject）。
    ///
    /// 【为什么钉这张表】它是装配器、出图脚本与 Build Settings 登记共用的唯一数据源
    /// （PixelartLevelScene.cs 类头："两处各写一份的坑本仓踩过"）。
    /// 【号段】可玩关卡试点 1–99（号 = 关卡号）、美术试点 201–299（不参与可玩关卡）——
    /// 用途字段是 <see cref="PixelartLevelScene.Kind"/>；解析错号必须显式失败，不许静默兜底到别的关。
    /// </summary>
    public class PixelartLevelSceneTests
    {
        /// <summary>可玩段的登记号（号 = 关卡号）。</summary>
        static readonly int[] PlayableLevels = { 1, 5, 6, 7, 8, 9, 11 };

        // ------------------------------------------------------------------
        // TryGet：号段语义
        // ------------------------------------------------------------------

        [Test]
        public void TryGet_PlayableLevels_ReturnsPlayableRows()
        {
            foreach (int level in PlayableLevels)
            {
                Assert.That(PixelartLevelScene.TryGet(level, out PixelartLevelScene.View view), Is.True,
                    "关卡 " + level + " 应在取景表里");
                Assert.That(view.LevelNumber, Is.EqualTo(level));
                Assert.That(view.Kind, Is.EqualTo(PixelartLevelScene.Kind.Playable));
                Assert.That(view.SceneName, Is.Not.Empty);
                Assert.That(view.ShotPrefix, Is.EqualTo("pl" + level), "出图前缀应由关卡号派生");
            }
        }

        [Test]
        public void ArtPilotSegment_HoldsMechShowcases()
        {
            // 美术试点段（201–299）现役两行：290 机械标准件示范、291 机械机关展示场。
            // 加行要同步三处：装配器读本表取机位（PixelartMechDemoSetup）、场景登记进 BuildScenes
            // 发行集（SceneNames 常量 + _releaseSceneNames）、出图入口按 ShotPrefix 认关卡——
            // 漏一处，`-pixelartLevel <号>` 会解析不到场景。
            var artPilots = PixelartLevelScene.All
                .Where(v => v.Kind == PixelartLevelScene.Kind.ArtPilot)
                .ToArray();

            Assert.That(artPilots.Select(v => v.LevelNumber), Is.EquivalentTo(new[] { 290, 291 }),
                "美术试点段现役两行：机械标准件示范 / 机关展示场");
            Assert.That(artPilots.Select(v => v.SceneName),
                Is.EquivalentTo(new[] { "PixelartMechDemo", "PixelartMechAnim" }));
            foreach (PixelartLevelScene.View view in artPilots)
            {
                Assert.That(view.AzimuthDegrees, Is.EqualTo(135f), "机械两场沿用 135° 方位");
            }
        }

        [Test]
        public void TryGet_OutOfRegistryLevel_ReturnsFalse()
        {
            // 3/4 = 尚未登记的关卡号（美术试点走 201–203 号段）；
            // 6 = 尚未登记；100/101 = 世界图号段（世界图待重做）；
            // 0/-1 = 非法号。查不到就返回 false（"未知关卡号返回 false（不静默兜底到别的关）"），
            // PlayerArtCapture.Install 依赖它走回落分支并打 error 日志。
            foreach (int level in new[] { 0, 2, 3, 4, 6, 100, 101, 201, 202, 203, -1 })
            {
                Assert.That(PixelartLevelScene.TryGet(level, out _), Is.False,
                    "关卡 " + level + " 不应在取景表里");
            }
        }

        // ------------------------------------------------------------------
        // All / Playable：表不变量 + 防御拷贝
        // ------------------------------------------------------------------

        [Test]
        public void All_TableInvariants_IdentitiesUniqueAndFramingOrdered()
        {
            PixelartLevelScene.View[] all = PixelartLevelScene.All;

            Assert.That(all, Is.Not.Empty, "取景表不应为空");
            Assert.That(all.Select(v => v.LevelNumber).Distinct().Count(), Is.EqualTo(all.Length),
                "关卡号不应重复");
            Assert.That(all.Select(v => v.SceneName).Distinct().Count(), Is.EqualTo(all.Length),
                "场景名不应重复");
            Assert.That(all.Select(v => v.ShotPrefix).Distinct().Count(), Is.EqualTo(all.Length),
                "出图前缀不应重复");

            foreach (PixelartLevelScene.View view in all)
            {
                Assert.That(view.SceneName, Is.Not.Empty, "关卡 " + view.LevelNumber + " 场景名不应为空");
                Assert.That(view.Target, Is.Not.EqualTo(Vector3.zero), "构图中心应来自关卡数据");
            }
        }

        [Test]
        public void All_LevelNumbersStayInTheirSegment()
        {
            foreach (PixelartLevelScene.View view in PixelartLevelScene.All)
            {
                if (view.Kind == PixelartLevelScene.Kind.Playable)
                {
                    Assert.That(view.LevelNumber, Is.InRange(
                            PixelartLevelScene.PlayableMinLevel, PixelartLevelScene.PlayableMaxLevel),
                        "可玩行号 = 关卡号，必须落在可玩段 1–99");
                }
                else
                {
                    Assert.That(view.Kind, Is.EqualTo(PixelartLevelScene.Kind.ArtPilot), "用途只有两种");
                    Assert.That(view.LevelNumber, Is.InRange(
                            PixelartLevelScene.ArtPilotMinLevel, PixelartLevelScene.ArtPilotMaxLevel),
                        "美术试点行必须落在 201–299");
                }
            }
        }

        [Test]
        public void Playable_ContainsOnlyPlayableRows()
        {
            PixelartLevelScene.View[] playable = PixelartLevelScene.Playable;

            Assert.That(playable, Is.Not.Empty, "可玩段不应为空");
            Assert.That(playable.Select(v => v.LevelNumber), Is.EquivalentTo(PlayableLevels),
                "可玩段的号应与登记的可玩关卡一致");
            foreach (PixelartLevelScene.View view in playable)
            {
                Assert.That(view.Kind, Is.EqualTo(PixelartLevelScene.Kind.Playable),
                    "Playable 不应含美术试点行（关卡 " + view.LevelNumber + "）");
            }
        }

        [Test]
        public void TryGetPlayable_RejectsUnknownAndArtPilotLevels()
        {
            foreach (int level in PlayableLevels)
            {
                Assert.That(PixelartLevelScene.TryGetPlayable(level, out _), Is.True,
                    "可玩关卡 " + level + " 应能按可玩段查到");
            }

            foreach (int level in new[] { 2, 3, 4, 6, 100, 101, 201, 202, 203 })
            {
                Assert.That(PixelartLevelScene.TryGetPlayable(level, out _), Is.False,
                    "没有可玩试点行的关卡号在可玩段里应查不到");
            }
        }

        [Test]
        public void All_ReturnsDefensiveCopy_WritingIntoItDoesNotCorruptRegistry()
        {
            // All 明写 "(View[])_views.Clone()"：调用方改返回数组不许污染注册表——
            // 否则装配器/出图脚本谁先跑谁改表，后跑的拿到被改过的取景口径。
            PixelartLevelScene.View[] copy = PixelartLevelScene.All;
            copy[0] = default;

            Assert.That(PixelartLevelScene.TryGet(1, out PixelartLevelScene.View view), Is.True,
                "外部改 All() 返回数组不应影响注册表");
            Assert.That(view.SceneName, Is.EqualTo("PixelartCloud"));
        }

        // ------------------------------------------------------------------
        // AzimuthFor / CameraDistanceFor：装配器与出图脚本共用的派生规则
        // ------------------------------------------------------------------

        [Test]
        public void AzimuthFor_RowOverrideWins_ZeroFallsBackToGlobalDefault()
        {
            // 覆盖分支：行里给了方位角（> 0）就用行值；
            // 兜底分支：0 = 未覆盖，回落全局默认 45°（PixelartPilotScene.AzimuthDegrees，对称菱形）。
            var overridden = new PixelartLevelScene.View(1, "S", PixelartLevelScene.Kind.Playable,
                new Vector3(20f, 4.5f, 15f), 60f);
            var notOverridden = new PixelartLevelScene.View(1, "S", PixelartLevelScene.Kind.Playable,
                new Vector3(20f, 4.5f, 15f));

            Assert.That(PixelartLevelScene.AzimuthFor(overridden), Is.EqualTo(60f).Within(0.0001f));
            Assert.That(PixelartLevelScene.AzimuthFor(notOverridden), Is.EqualTo(45f).Within(0.0001f),
                "未覆盖方位角应兜底全局默认 45°");
        }

        [Test]
        public void CameraDistanceFor_IsFixedBaseline()
        {
            // 取景只有一档：机位距离恒 = PixelartPilotScene.CameraDistance（60），
            // 不再按内容跨度外推（宽机位档已删除）。
            var narrow = new PixelartLevelScene.View(1, "S", PixelartLevelScene.Kind.Playable,
                Vector3.zero);
            var deep = new PixelartLevelScene.View(101, "S", PixelartLevelScene.Kind.Playable,
                Vector3.zero);

            Assert.That(PixelartLevelScene.CameraDistanceFor(narrow), Is.EqualTo(60f).Within(0.0001f));
            Assert.That(PixelartLevelScene.CameraDistanceFor(deep), Is.EqualTo(60f).Within(0.0001f),
                "距离恒定，不随跨度变化");
        }

        // ------------------------------------------------------------------
        // 与装配契约的联动
        // ------------------------------------------------------------------

        [Test]
        public void Contract_PixelScale_MatchesPilotSceneConstant()
        {
            // PixelartSceneContract.PixelScale 是装配契约的转发口（PixelartSceneContract.cs:18）——
            // 转发源与 rigs 的默认/端点常量必须同值：契约说 2，滚轮却从别的档起步，就是单源失守。
            Assert.That(PixelartSceneContract.PixelScale, Is.EqualTo(PixelartPilotScene.PixelScale));
            Assert.That(PixelartPilotScene.PixelScale, Is.EqualTo(PixelartCameraRig.PixelScaleDefault));
            Assert.That(PixelartCameraRig.PixelScaleDefault, Is.EqualTo(2));
        }
    }
}
