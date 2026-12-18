using NUnit.Framework;
using CheckersBrawl.Data;
using CheckersBrawl.UI.DebugUi;
using CheckersBrawl.Data.Levels;

namespace CheckersBrawl.Tests
{
    /// <summary>
    /// 主菜单「调试场景」清单（<see cref="DebugSceneCatalog"/>）的纯 C# 验收：分组顺序、外壳场景
    /// 排除、登记顺序保留、重复与空路径跳过、命名回退。不碰 GameObject，无头验证台可跑。
    /// </summary>
    [TestFixture]
    public class DebugSceneCatalogTests
    {
        static LevelAssetPayload Level(int number, string displayName)
        {
            return new LevelAssetPayload { levelNumber = number, displayName = displayName };
        }

        static readonly string[] RegisteredPaths =
        {
            "Assets/Scenes/Game/Bootstrapper.unity",
            "Assets/Scenes/Game/MainMenu.unity",
            "Assets/Scenes/Game/Battle.unity",
            "Assets/Scenes/Game/CrewManagement.unity",
            "Assets/Scenes/Game/LevelSelect.unity",
            "Assets/Scenes/Pixelart/PixelartCloud.unity",
            "Assets/Scenes/Lab/WaterLab.unity",
        };

        [Test]
        public void Build_PutsLevelsFirst_InLevelNumberOrder()
        {
            var entries = DebugSceneCatalog.Build(
                new[] { Level(3, "废弃化工厂"), Level(1, "云端漫步"), Level(2, "天空之岛") },
                new string[0]);

            Assert.AreEqual(3, entries.Count);
            CollectionAssert.AreEqual(new[] { 1, 2, 3 },
                entries.ConvertAll(e => e.LevelNumber).ToArray());
            Assert.AreEqual(DebugSceneCatalog.Kind.Level, entries[0].Kind);
            Assert.AreEqual("1. 云端漫步", entries[0].Label);
        }

        [Test]
        public void Build_SkipsShellScenes_AndKeepsRegistrationOrder()
        {
            var entries = DebugSceneCatalog.Build(null, RegisteredPaths);

            CollectionAssert.AreEqual(new[] { "PixelartCloud", "WaterLab" },
                entries.ConvertAll(e => e.SceneName).ToArray());
            Assert.AreEqual(DebugSceneCatalog.Kind.Scene, entries[0].Kind);
        }

        [Test]
        public void Build_AppendsScenesAfterLevels()
        {
            var entries = DebugSceneCatalog.Build(
                new[] { Level(1, "云端漫步") },
                new[] { "Assets/Scenes/Game/Battle.unity", "Assets/Scenes/Pixelart/PixelartCloud.unity" });

            Assert.AreEqual(2, entries.Count);
            Assert.AreEqual(DebugSceneCatalog.Kind.Level, entries[0].Kind);
            Assert.AreEqual(DebugSceneCatalog.Kind.Scene, entries[1].Kind);
            Assert.AreEqual("PixelartCloud", entries[1].SceneName);
        }

        [Test]
        public void Build_NumbersSceneRows_WithSPrefix()
        {
            var entries = DebugSceneCatalog.Build(null, new[]
            {
                "Assets/Scenes/Pixelart/PixelartCloud.unity",
                "Assets/Scenes/Lab/WaterLab.unity",
            });

            Assert.AreEqual(2, entries.Count);
            StringAssert.StartsWith("S01. ", entries[0].Label);
            StringAssert.StartsWith("S02. ", entries[1].Label);
            StringAssert.Contains("PixelartCloud", entries[0].Label);
        }

        [Test]
        public void Build_SkipsEmptyPaths_AndDeduplicates()
        {
            var entries = DebugSceneCatalog.Build(null, new[]
            {
                null,
                string.Empty,
                "Assets/Scenes/Pixelart/PixelartCloud.unity",
                "Assets/Scenes/Pixelart/PixelartCloud.unity",
            });

            Assert.AreEqual(1, entries.Count);
            Assert.AreEqual("PixelartCloud", entries[0].SceneName);
        }

        [Test]
        public void Build_KeepsArtTrialScenesInSceneGroup()
        {
            var entries = DebugSceneCatalog.Build(null, new[]
            {
                "Assets/Scenes/Pixelart/PixelartGemMap.unity",
                "Assets/Scenes/Pixelart/PixelartMechDemo.unity",
                "Assets/Scenes/Pixelart/PixelartMechAnim.unity",
                "Assets/Scenes/Pixelart/PixelartCloud.unity",
            });

            CollectionAssert.AreEqual(
                new[] { "PixelartGemMap", "PixelartMechDemo", "PixelartMechAnim", "PixelartCloud" },
                entries.ConvertAll(e => e.SceneName).ToArray());
        }

        [Test]
        public void SceneLabel_KnownScene_CarriesChineseNameAndRawName()
        {
            string label = DebugSceneCatalog.SceneLabel("PixelartMechAnim");

            StringAssert.Contains("机械机关展示场", label);
            StringAssert.Contains("PixelartMechAnim", label);
        }

        [Test]
        public void SceneLabel_UnknownScene_FallsBackToRawName()
        {
            Assert.AreEqual("PixelartSomeNewScene",
                DebugSceneCatalog.SceneLabel("PixelartSomeNewScene"));
        }

        [Test]
        public void IsShellScene_RecognizesShellAndDebugScenes()
        {
            Assert.IsTrue(DebugSceneCatalog.IsShellScene("Battle"));
            Assert.IsTrue(DebugSceneCatalog.IsShellScene("LevelSelect"));
            Assert.IsFalse(DebugSceneCatalog.IsShellScene("PixelartMechAnim"));
            Assert.IsFalse(DebugSceneCatalog.IsShellScene("WaterLab"));
        }
    }
}
