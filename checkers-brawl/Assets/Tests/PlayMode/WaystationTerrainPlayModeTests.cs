using System.Collections;
using System.Linq;
using CheckersBrawl.ArtReview;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Levels;
using CheckersBrawl.Core;
using CheckersBrawl.Roguelike;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace CheckersBrawl.Tests
{
    public sealed class WaystationTerrainPlayModeTests
    {
        // 单独的碰撞边界验收。载入正式场地但不布置任何胜利；转场、领奖和门的兑现由真胜测试负责。
        [UnityTest]
        public IEnumerator SevenMaps_RosterCanLandAtBothExitsAndCrossBack()
        {
            if (!Application.isBatchMode || !System.Environment.GetCommandLineArgs().Any(
                    arg => string.Equals(arg, "-runTests", System.StringComparison.OrdinalIgnoreCase)))
                Assert.Ignore("仅限隔离批测");
            HeadlessFrustumNoise.Suppress();
            ArtReviewCaptureOverride.LevelNumber = 0;
            RoguelikeRunApi.Reset();
            foreach (int level in new[] { 1, 5, 6, 7, 8, 9, 11 })
            {
                Assert.IsTrue(PendingLevel.SetPending(level));
                yield return SceneManager.LoadSceneAsync(SceneNames.Battle);
                var battle = Object.FindObjectOfType<BattleController>();
                Assert.IsNotNull(battle);
                Assert.AreEqual(level, battle.LevelNumber);
                if (level == 6)
                {
                    var weather = Object.FindObjectOfType<CheckersBrawl.SceneArt.PolarOrreryMotion>();
                    Assert.NotNull(weather);
                    var flakes = weather.GetComponentInChildren<ParticleSystemRenderer>(true);
                    Assert.NotNull(flakes, "不能为了无图形批测删掉正式雪景");
                    bool shouldDraw = SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null;
                    Assert.AreEqual(shouldDraw, flakes.enabled, "只在无图形设备时停雪粒子的绘制");
                    Debug.Log($"[PolarWeather] device={SystemInfo.graphicsDeviceType} snowDraw={flakes.enabled}");
                }
                Assert.IsNull(BattleApi.EnterWaystation(), "非冒险自由战不能进入驿站");
                var source = battle.PhysicsWorld;
                var ground = new BattlePhysicsWorld();
                ground.Configure(source.TerrainCollision, source.WaterWorldY, source.WorldWidth, source.WorldDepth);
                var half = battle.AllCrews.First().WorldHalfExtents;
                foreach (int yaw in new[] { -135, -90, -45, 0 })
                {
                    string note = $"[WaystationTerrain] map={level} yaw={yaw}";
                    var right = Quaternion.Euler(0, yaw, 0) * Vector3.right;
                    Assert.IsTrue(BattleWaystation.TryPlan(ground, half, 4, right, out var station), note);
                    Assert.Greater(Vector3.Dot(station.Door(1) - station.Door(0), right), 3f, note);
                    for (int i = 0; i < 4; i++)
                    {
                        Assert.IsTrue(station.Select(i));
                        for (int n = 0; n < 3; n++)
                        {
                            int gate = (i + n) % 2;
                            Assert.IsTrue(station.JumpToDoor(gate), note);
                            Assert.AreEqual(-1, station.StandingAt);
                            for (int t = 0; t < 240 && station.Airborne; ++t)
                                station.Tick(LevelGeometry.FrameSeconds);
                            Assert.IsFalse(station.Rescued, note + $" 第{i + 1}席误落");
                            Assert.AreEqual(gate, station.StandingAt,
                                note + $" 第{i + 1}席目标={station.Door(gate)} 实落={station.Foot(i)}");
                        }
                    }
                    Debug.Log($"{note} 左={station.Door(0)} 右={station.Door(1)} 4席各实跳3次");
                }
            }
        }
    }
}
