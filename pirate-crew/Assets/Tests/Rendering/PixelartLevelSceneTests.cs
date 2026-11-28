using System.Linq;
using NUnit.Framework;
using PirateCrew.Rendering.Pixelart;
using UnityEngine;

namespace PirateCrew.Tests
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
        static readonly int[] PlayableLevels = { 1, 2 };

        /// <summary>美术试点段的登记号。</summary>
        static readonly int[] ArtPilotLevels = { 201, 202, 203 };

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
        public void TryGet_ArtPilotLevels_ReturnsArtPilotRows()
        {
            foreach (int level in ArtPilotLevels)
            {
                Assert.That(PixelartLevelScene.TryGet(level, out PixelartLevelScene.View view), Is.True,
                    "美术试点 " + level + " 应在取景表里");
                Assert.That(view.LevelNumber, Is.EqualTo(level));
                Assert.That(view.Kind, Is.EqualTo(PixelartLevelScene.Kind.ArtPilot));
                Assert.That(view.ShotPrefix, Is.EqualTo("pl" + level), "出图前缀应由关卡号派生");
            }
        }

        [Test]
        public void TryGet_OutOfRegistryLevel_ReturnsFalse()
        {
            // 3/4/5 = 可玩关卡号与已退役的旧试点号（化工厂并入第 3 关后，各美术路线改用 201–203）；
            // 6 = 草坪验收场已退役；100/101 = 世界图号段（101–108 已删除待重做）；
            // 0/-1 = 非法号。查不到就返回 false（"未知关卡号返回 false（不静默兜底到别的关）"），
            // PlayerArtCapture.Install 依赖它走回落分支并打 error 日志。
            foreach (int level in new[] { 0, 3, 4, 5, 6, 100, 101, -1 })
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
                Assert.Greater(view.WideVisibleMeters, 0f, "三档可见米数必须为正（宽/中/近）");
                Assert.Greater(view.MidVisibleMeters, 0f);
                Assert.Greater(view.CloseVisibleMeters, 0f);
                Assert.GreaterOrEqual(view.WideVisibleMeters, view.MidVisibleMeters, "宽机位不应比中机位更近");
                Assert.GreaterOrEqual(view.MidVisibleMeters, view.CloseVisibleMeters, "中机位不应比近机位更近");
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
        public void TryGetPlayable_RejectsArtPilotAndUnknownLevels()
        {
            foreach (int level in PlayableLevels)
            {
                Assert.That(PixelartLevelScene.TryGetPlayable(level, out _), Is.True,
                    "可玩关卡 " + level + " 应能按可玩段查到");
            }

            foreach (int level in ArtPilotLevels)
            {
                Assert.That(PixelartLevelScene.TryGetPlayable(level, out _), Is.False,
                    "美术试点 " + level + " 不参与可玩关卡的装配");
            }

            Assert.That(PixelartLevelScene.TryGetPlayable(3, out _), Is.False,
                "没有试点行的关卡号在可玩段里也应查不到");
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
                new Vector3(20f, 4.5f, 15f), 32f, 13.7f, 7f, 60f);
            var notOverridden = new PixelartLevelScene.View(1, "S", PixelartLevelScene.Kind.Playable,
                new Vector3(20f, 4.5f, 15f), 32f, 13.7f, 7f);

            Assert.That(PixelartLevelScene.AzimuthFor(overridden), Is.EqualTo(60f).Within(0.0001f));
            Assert.That(PixelartLevelScene.AzimuthFor(notOverridden), Is.EqualTo(45f).Within(0.0001f),
                "未覆盖方位角应兜底全局默认 45°");
        }

        [Test]
        public void CameraDistanceFor_KeepsBaselineWhenContentNarrow_ExtendsWhenContentDeep()
        {
            // 规则（PixelartLevelScene.CameraDistanceFor 注释）：max(基准 60, wide × 1.1)——
            // 基准保证样板关老场景逐字节不变；深跨内容（如假想的 280 m 世界图）必须把机位
            // 推到内容半跨度之外，否则近侧半张图被正交近平面裁掉且不报错。
            // View 是纯数据容器，这里的 101 只作假想深跨行的标识、不进取景表。
            var narrow = new PixelartLevelScene.View(1, "S", PixelartLevelScene.Kind.Playable,
                Vector3.zero, 32f, 13.7f, 7f);
            var deep = new PixelartLevelScene.View(101, "S", PixelartLevelScene.Kind.Playable,
                Vector3.zero, 80f, 13.7f, 7f);

            Assert.That(PixelartLevelScene.CameraDistanceFor(narrow), Is.EqualTo(60f).Within(0.0001f),
                "样板关量级应保持 60 m 基准");
            Assert.That(PixelartLevelScene.CameraDistanceFor(deep), Is.EqualTo(88f).Within(0.0001f),
                "深跨内容应按 1.1 × 宽机位可见高度外推");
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
            Assert.That(PixelartCameraRig.PixelScaleDefault,
                Is.InRange(PixelartCameraRig.PixelScaleMin, PixelartCameraRig.PixelScaleMax));
        }
    }
}
