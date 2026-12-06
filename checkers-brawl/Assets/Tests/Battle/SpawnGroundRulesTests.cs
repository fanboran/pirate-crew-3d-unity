using System.Collections.Generic;
using NUnit.Framework;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Levels;
using CheckersBrawl.Data;
using UnityEngine;
using CheckersBrawl.Battle.Terrain;
using CheckersBrawl.Data.Levels;

namespace CheckersBrawl.Battle.Tests
{
    /// <summary>
    /// <see cref="SpawnGroundRules"/>（出生站面优先级仲裁）的纯 C# 用例（无头可跑）。
    ///
    /// 【钉住的口径】①数据高度优先（岛带逐格高度时，光栅化网格说了算）；
    /// ②无逐格高度 → 平顶；③兜底地面；数据洞不钉在基础地面。
    /// </summary>
    [TestFixture]
    public class SpawnGroundRulesTests
    {
        const float Cell = 2f;

        static LevelAssetPayload PayloadWithHeights()
        {
            // 8×6 m 岛，4×3 个 2 m 采样格，逐格高度 13.5/14/14.5 m（0.5 m 量化后 27/28/29 块）。
            var island = new TerrainIsland
            {
                topY = 14f,
                outline = new List<float> { 0f, 0f, 8f, 0f, 8f, 6f, 0f, 6f },
                heightCol0 = 0,
                heightRow0 = 0,
                heightCols = 4,
                heightRows = 3,
                heights = new List<float>
                {
                    13.5f, 14f, 14.5f, 14f,
                    14f, 14.5f, 14f, 13.5f,
                    14.5f, 14f, 13.5f, 14f,
                },
            };

            return new LevelAssetPayload
            {
                levelNumber = 2,
                assetName = "spawn_rules_fixture",
                displayName = "fixture",
                sizeX = 8f,
                sizeZ = 6f,
                waterWorldY = LevelGeometry.WaterSurfaceY,
                terrain = new TerrainShape
                {
                    blockWorldHeight = LevelGeometry.BlockWorldHeight,
                    islands = new List<TerrainIsland> { island },
                },
            };
        }

        static LevelAssetPayload PayloadFlat()
        {
            return new LevelAssetPayload
            {
                levelNumber = 2,
                assetName = "spawn_rules_fixture_flat",
                displayName = "fixture",
                sizeX = 8f,
                sizeZ = 6f,
                waterWorldY = LevelGeometry.WaterSurfaceY,
                terrain = new TerrainShape
                {
                    blockWorldHeight = LevelGeometry.BlockWorldHeight,
                    islands = new List<TerrainIsland>
                    {
                        new TerrainIsland
                        {
                            topY = 14f,
                            outline = new List<float> { 0f, 0f, 8f, 0f, 8f, 6f, 0f, 6f },
                        },
                    },
                },
            };
        }

        [Test]
        public void DataHeights_Win_OverFlatTop()
        {
            // ①数据优先：同一个岛同时有 topY=14 与逐格高度，站面取逐格高度（14.5），不是平顶。
            LevelAssetPayload payload = PayloadWithHeights();
            HeightfieldGrid grid = LevelRasterFromAsset.Build(payload);

            float x = 3f, z = 3f;
            int cellX = LevelGeometry.WorldToTileIndex(x), cellY = LevelGeometry.WorldToTileIndex(z);
            float gridY = grid.SurfaceWorldY(cellX, cellY);
            Assert.That(gridY, Is.EqualTo(14.5f).Within(1e-4f), "前置：该格逐格高度应为 14.5 m");

            float actual = SpawnGroundRules.GroundWorldY(payload, grid, x, z, cellX, cellY);

            Assert.AreEqual(gridY, actual, 1e-4f, "数据高度优先：逐格高度在场时必须吃光栅化网格的高度");
        }

        [Test]
        public void MissingHeights_FlatTop()
        {
            // ②平顶兜底：数据缺失（岛没带逐格高度）→ 逻辑高度场平顶。
            LevelAssetPayload payload = PayloadFlat();
            HeightfieldGrid grid = LevelRasterFromAsset.Build(payload);

            float x = 4f, z = 3f;
            int cellX = LevelGeometry.WorldToTileIndex(x), cellY = LevelGeometry.WorldToTileIndex(z);

            float actual = SpawnGroundRules.GroundWorldY(payload, grid, x, z, cellX, cellY);
            Assert.AreEqual(14f, actual, 1e-4f, "无逐格高度时按逻辑高度场平顶 topY=14");
        }

        [Test]
        public void NoPayloadNoTerrain_GroundTopY()
        {
            // ③兜底地面：载荷与网格全空。
            float actual = SpawnGroundRules.GroundWorldY(null, null, 4f, 3f, 2, 1);
            Assert.AreEqual(LevelGeometry.GroundTopY, actual, 1e-6f);
        }

    }
}
