using System.Collections.Generic;
using NUnit.Framework;
using PirateCrew.Battle;
using PirateCrew.Data;
using UnityEngine;

namespace PirateCrew.SceneArt.Tests
{
    /// <summary>
    /// 样板关**设计契约测试**（关卡制作管线阶段 2 门禁：R 规则的可测项落成用例）。
    /// 设计真源 = docs/设计/关卡/NN-*.md；这里钉住「数据层 ↔ 设计文档」不无声分叉——
    /// 改设计先改文档，再改关卡资产（golden JSON），然后让这里的断言跟着新口径走。
    /// 规则出处：docs/设计/关卡/00-管线与设计语言.md 与各关设计文档。
    /// </summary>
    public class ShowcaseLevelDesignTests
    {
        /// <summary>
        /// 数据源里现存的关卡号（从 <see cref="LevelAssetLibrary.Levels"/> 派生：新增一关不必改本文件）。
        /// 空库当场判红——遍历派生名单的用例在空数据源下会一次都不跑，门禁就成了空跑绿灯。
        /// </summary>
        static int[] ExistingLevels()
        {
            IReadOnlyList<LevelAssetPayload> levels = LevelAssetLibrary.Levels;
            Assert.That(levels.Count, Is.GreaterThan(0), "关卡库为空——门禁拒绝空跑");
            var numbers = new int[levels.Count];
            for (int i = 0; i < levels.Count; i++)
                numbers[i] = levels[i].levelNumber;
            return numbers;
        }

        // ------------------------------------------------------------------
        // 硬门禁：站位 / 难度旋钮（全关普查）
        // ------------------------------------------------------------------

        [Test]
        public void AllLevels_EverySpawn_OnSolidGround()
        {
            // 出生点落位：必须落在实心格上（否则开局悬空/落水，"开局就是靶子"都不算）。
            int[] levels = ExistingLevels();
            for (int l = 0; l < levels.Length; l++)
            {
                int level = levels[l];
                LevelData data = ShowcaseLevels.BuildLevelData(level).Value;
                HeightfieldGrid grid = ShowcaseLevels.BuildLogicGrid(level);

                Assert.IsNotEmpty(data.Units, "关 " + level + " 应有单位");
                for (int i = 0; i < data.Units.Count; i++)
                {
                    LevelUnit unit = data.Units[i];
                    int cellX = LevelGeometry.WorldToTileIndex(unit.x);
                    int cellZ = LevelGeometry.WorldToTileIndex(unit.z);
                    Assert.Greater(grid.BlocksAt(cellX, cellZ), 0,
                        "关 " + level + " 单位 " + unit.typeName + "(" + unit.x + "m," + unit.z + "m)"
                        + " 应站在实心地面上");
                }
            }
        }

        [Test]
        public void EnemyLuck_FollowsPerLevelCurve()
        {
            // 关间难度曲线（设计文档 README curve 块）：蓝方按关卡号取档；红方（玩家）恒 5。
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

        /// <summary>
        /// 蓝方 luck 按**关卡号**取值（难度曲线档位）：第 1 关教学档 = 1，其余 = 5。
        /// **新关默认 5**，要别的档位才改这里（在下方 switch 加一个 case）。
        /// 这里按键取而不是「下标 = 关卡号 - 1」：关卡号与 curve 档位是两张表，不能互相推。
        /// </summary>
        static int ExpectedBlueLuck(int level)
        {
            switch (level)
            {
                case 1: return 1;   // 云端漫步（教学）
                default: return 5;  // 天空之岛 / 废弃化工厂 / 新增关卡默认同档
            }
        }

        // ------------------------------------------------------------------
        // L1 云端漫步：教学关尺度
        // ------------------------------------------------------------------

        [Test]
        public void L01_CloudHeights_SevenTiers_MaxFifteenBlocks()
        {
            // 云场高度档：现役第 1 关是「7 座云台 + 连续浅海」的微缩场景，台面顶
            // y2.5/3/4.5/5.5/6/6.5/7.5 各一档，共 7 档（= 5–15 块）。布局真源是
            // `tools/blender/scene/cloudsea/cloudsea_common.py` 的 `PLATFORMS`，关卡高度场由
            // `tools/level-design/rebuild_cloudsea_terrain.py` 从同一份 PLATFORMS 生成；
            // 这里钉住实际档位防漂移。
            HeightfieldGrid grid = ShowcaseLevels.BuildLogicGrid(1);
            int min = int.MaxValue, max = int.MinValue;
            var tiers = new HashSet<int>();
            ForEachSolid(grid, (blocks) =>
            {
                min = Mathf.Min(min, blocks);
                max = Mathf.Max(max, blocks);
                tiers.Add(blocks);
            });

            Assert.AreEqual(5, min, "最低云应为 5 块（y2.5 NW_Islet）");
            Assert.AreEqual(15, max, "最高云应为 15 块（y7.5 East 制高）");
            Assert.AreEqual(7, tiers.Count, "7 座云台应有 7 个高度档（2.5/3/4.5/5.5/6/6.5/7.5）；");
        }

        // ------------------------------------------------------------------
        // L2 天空之岛：考核关尺度
        // ------------------------------------------------------------------

        [Test]
        public void L02_SkyIsland_DomeSteps_WithinThreeTiers()
        {
            // 穹顶已烘焙进 LevelData 逐格高度（v4 类体素）：岛面从恒 28 块平顶变为
            // 0.5 m 量化的穹顶台阶（27/28/29 块，y13.5–14.5）——判定场与可见穹顶同源，
            // 视觉零改动（创始人裁决口径）；至少出现两档才证明「穹顶真的进了数据」。
            HeightfieldGrid grid = ShowcaseLevels.BuildLogicGrid(2);
            int solid = 0;
            var tiers = new HashSet<int>();
            ForEachSolid(grid, (blocks) =>
            {
                Assert.GreaterOrEqual(blocks, 27, "台阶不得低于 27 块（穹顶崖沿 13.3 → 量化 13.5）");
                Assert.LessOrEqual(blocks, 29, "台阶不得高于 29 块（穹顶中心 14.65 → 量化 14.5）");
                tiers.Add(blocks);
                solid++;
            });

            Assert.GreaterOrEqual(solid, 36, "大岛面积 ≥9 人 ×4 格（出生点落位余量）");
            Assert.GreaterOrEqual(tiers.Count, 2,
                "岛面只有一档 = 逐格高度没生效（穹顶没烘进 LevelData，退回了平顶？）");
        }

        [Test]
        public void L02_SkyIsland_FourVersusFive()
        {
            // 以少打多（设计文档 02-天空之岛 §4）：红 4 vs 蓝 5。
            LevelData data = ShowcaseLevels.BuildLevelData(2).Value;
            int red = 0, blue = 0;
            for (int i = 0; i < data.Units.Count; i++)
            {
                if (data.Units[i].teamIndex == 0) red++;
                else blue++;
            }
            Assert.AreEqual(4, red);
            Assert.AreEqual(5, blue);
        }

        // ------------------------------------------------------------------
        // 工具
        // ------------------------------------------------------------------

        delegate void SolidVisitor(int blocks);

        static void ForEachSolid(HeightfieldGrid grid, SolidVisitor visit)
        {
            for (int y = 0; y < grid.DepthCells; y++)
                for (int x = 0; x < grid.WidthCells; x++)
                {
                    int blocks = grid.BlocksAt(x, y);
                    if (blocks > 0)
                        visit(blocks);
                }
        }
    }
}
