using System.Collections.Generic;
using NUnit.Framework;
using CheckersBrawl.Battle;
using CheckersBrawl.Data;
using UnityEngine;
using CheckersBrawl.Data.Levels;

namespace CheckersBrawl.SceneArt.Tests
{
    /// <summary>
    /// 样板关**设计契约测试**（关卡制作管线门禁：R 规则的可测项落成用例）。
    /// 设计真源 = docs/设计/关卡/NN-*.md；这里钉住「数据层 ↔ 设计文档」不无声分叉——
    /// 改设计先改文档，再改关卡资产（golden JSON），然后让这里的断言跟着新口径走。
    /// </summary>
    public class ShowcaseLevelDesignTests
    {
        static int[] ExistingLevels()
        {
            IReadOnlyList<LevelAssetPayload> levels = LevelAssetLibrary.Levels;
            Assert.That(levels.Count, Is.GreaterThan(0), "关卡库为空——门禁拒绝空跑");
            var numbers = new int[levels.Count];
            for (int i = 0; i < levels.Count; i++)
                numbers[i] = levels[i].levelNumber;
            return numbers;
        }

        [Test]
        public void AllLevels_EverySpawn_OnSolidGround()
        {
            int[] levels = ExistingLevels();
            for (int l = 0; l < levels.Length; l++)
            {
                int level = levels[l];
                LevelData data = ShowcaseLevels.BuildLevelData(level).Value;
                Assert.IsTrue(LevelAssetLibrary.TryGetLevel(level, out LevelAssetPayload payload));
                IReadOnlyList<TerrainIsland> islands = payload.terrain.islands;

                Assert.IsNotEmpty(data.Units, "关 " + level + " 应有单位");
                for (int i = 0; i < data.Units.Count; i++)
                {
                    LevelUnit unit = data.Units[i];
                    Assert.IsTrue(IsInsideIsland(unit.x, unit.z, islands),
                        "关 " + level + " 单位 " + unit.typeName + "(" + unit.x + "m," + unit.z + "m)"
                        + " 应站在地形岛形范围内");
                }
            }
        }

        [Test]
        public void EnemyLuck_FollowsPerLevelCurve()
        {
            int[] levels = ExistingLevels();
            for (int l = 0; l < levels.Length; l++)
            {
                int level = levels[l];
                LevelData data = ShowcaseLevels.BuildLevelData(level).Value;
                for (int i = 0; i < data.Units.Count; i++)
                {
                    LevelUnit unit = data.Units[i];
                    int expected = unit.teamIndex == 0 ? 5 : ExpectedBlueLuck(level);
                    Assert.AreEqual(expected, unit.luck,
                        "关 " + level + " " + unit.typeName + "(team " + unit.teamIndex + ") luck 应为 " + expected);
                }
            }
        }

        static int ExpectedBlueLuck(int level)
        {
            switch (level)
            {
                case 1: return 1;
                default: return 5;
            }
        }

        [Test]
        public void L01_CloudHeights_SevenTiers_MaxFifteenBlocks()
        {
            // 云场高度档：现役第 1 关是 7 座云台，台面顶 2.5/3/4.5/5.5/6/6.5/7.5 各一档，共 7 档（= 5–15 块）。
            Assert.IsTrue(LevelAssetLibrary.TryGetLevel(1, out LevelAssetPayload payload), "缺第 1 关资产");
            var tiers = new HashSet<int>();
            int min = int.MaxValue, max = int.MinValue;
            for (int i = 0; i < payload.terrain.islands.Count; i++)
            {
                int blocks = Mathf.RoundToInt(payload.terrain.islands[i].topY / payload.terrain.blockWorldHeight);
                if (blocks <= 0)
                    continue;
                tiers.Add(blocks);
                min = Mathf.Min(min, blocks);
                max = Mathf.Max(max, blocks);
            }

            Assert.AreEqual(5, min, "最低云应为 5 块（y2.5 NW_Islet）");
            Assert.AreEqual(15, max, "最高云应为 15 块（y7.5 East 制高）");
            Assert.AreEqual(7, tiers.Count, "7 座云台应有 7 个高度档（2.5/3/4.5/5.5/6/6.5/7.5）");
        }

        static bool IsInsideIsland(float x, float z, IReadOnlyList<TerrainIsland> islands)
        {
            if (islands == null)
                return false;
            for (int i = 0; i < islands.Count; i++)
            {
                TerrainIsland island = islands[i];
                if (island.topY <= 0f || island.outline == null)
                    continue;
                if (PointInPolygon(x, z, island.outline))
                    return true;
            }
            return false;
        }

        static bool PointInPolygon(float x, float z, IReadOnlyList<float> ring)
        {
            int n = ring.Count / 2;
            bool inside = false;
            int j = n - 1;
            for (int i = 0; i < n; i++)
            {
                float xi = ring[i * 2], zi = ring[i * 2 + 1];
                float xj = ring[j * 2], zj = ring[j * 2 + 1];
                if ((zi > z) != (zj > z) && x < (xj - xi) * (z - zi) / (zj - zi) + xi)
                    inside = !inside;
                j = i;
            }
            return inside;
        }
    }
}
