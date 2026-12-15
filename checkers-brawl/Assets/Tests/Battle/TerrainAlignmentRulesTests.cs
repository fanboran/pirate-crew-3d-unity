using System.Collections.Generic;
using NUnit.Framework;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Levels;
using CheckersBrawl.Battle.Terrain;
using CheckersBrawl.Data;
using CheckersBrawl.Data.Levels;
using UnityEngine;

namespace CheckersBrawl.Battle.Tests
{
    /// <summary>
    /// 可站面三类高度（关卡声明 / 逻辑高度场 / 碰撞柱顶面）与出生落地投影的契约回归
    /// （纯 C#，无头验证台与 EditMode 共用）。视觉云台网格顶面由 <c>StandSurfaceAudit</c> 负责。
    /// </summary>
    [TestFixture]
    public class TerrainAlignmentRulesTests
    {
        const float Cell = LevelGeometry.SampleCellSize;

        static LevelAssetPayload FindLevel(string assetName)
        {
            IReadOnlyList<LevelAssetPayload> levels = LevelAssetLibrary.Levels;
            for (int i = 0; i < levels.Count; i++)
            {
                if (levels[i].assetName == assetName)
                    return levels[i];
            }
            Assert.Fail("关卡库里没有 " + assetName);
            return null;
        }

        static LevelAssetPayload RectPayload(float topY, float sizeX, float sizeZ, float maxX, float maxZ,
            params LevelUnit[] units)
        {
            var payload = new LevelAssetPayload
            {
                schema = LevelAssetSchema.Version,
                levelNumber = 99,
                assetName = "align_fixture",
                displayName = "对齐测试",
                sizeX = sizeX,
                sizeZ = sizeZ,
                waterWorldY = LevelGeometry.WaterSurfaceY,
                terrain = new TerrainShape
                {
                    blockWorldHeight = LevelGeometry.BlockWorldHeight,
                    islands = new List<TerrainIsland>
                    {
                        new TerrainIsland
                        {
                            topY = topY,
                            outline = new List<float> { 0f, 0f, maxX, 0f, maxX, maxZ, 0f, maxZ },
                        },
                    },
                },
                units = new List<LevelUnit>(units),
            };
            return payload;
        }

        static LevelUnit Unit(string typeName, int team, float x, float z, int luck)
        {
            return new LevelUnit(typeName, team, x, z, luck, new List<WeaponStack>());
        }

        [Test]
        public void Threshold_IsPointFifteenMeters()
        {
            Assert.AreEqual(0.15f, TerrainAlignmentRules.MaxSurfaceDeviation, 1e-6f,
                "可站面三类高度允许偏差的单源常量是 0.15 m。");
            Assert.That(StandSurfaceTolerance(), Is.LessThanOrEqualTo(TerrainAlignmentRules.MaxSurfaceDeviation),
                "视觉岗哨（StandSurfaceAudit）的容差不得比总契约阈值还宽。");
        }

        /// <summary>视觉巡检容差（SceneArtBake 常量）；用反射避免 Battle 测试程序集反向依赖。</summary>
        static float StandSurfaceTolerance()
        {
            foreach (System.Reflection.Assembly assembly in System.AppDomain.CurrentDomain.GetAssemblies())
            {
                System.Type type = assembly.GetType("CheckersBrawl.SceneArtBake.StandSurfaceAudit");
                if (type == null)
                    continue;
                var field = type.GetField("ToleranceMeters",
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                if (field != null)
                    return System.Convert.ToSingle(field.GetValue(null));
            }
            return 0f;
        }

        [Test]
        public void CloudWalk_AllStandableCells_DeclaredLogicCollisionAlign()
        {
            LevelAssetPayload payload = FindLevel("cloud_walk");
            HeightfieldGrid grid = LevelRasterFromAsset.Build(payload);
            TerrainAlignmentRules.Report report = TerrainAlignmentRules.Audit(payload);
            string detail = string.Join("\n", TerrainAlignmentRules.Describe(report));

            Assert.That(report.Passed, Is.True, detail);
            Assert.That(report.SolidCells, Is.GreaterThan(0), detail);
            Assert.That(report.EdgeCells, Is.GreaterThan(0), "云端漫步应存在贴着水面的边缘可站格：" + detail);
            Assert.That(report.WaterCells, Is.GreaterThan(0), detail);
            Assert.That(report.FailingCells, Is.Zero, detail);
            Assert.That(report.MaxDeviation, Is.LessThanOrEqualTo(TerrainAlignmentRules.MaxSurfaceDeviation), detail);

            foreach (TerrainAlignmentRules.CellRecord cell in report.Cells)
            {
                Assert.That(cell.LogicY, Is.EqualTo(cell.CollisionTopY).Within(1e-5f),
                    "碰撞柱顶面必须与逻辑高度场同值：格 (" + cell.CellX + "," + cell.CellY + ")");
                Assert.That(cell.DeclaredY, Is.EqualTo(cell.LogicY).Within(TerrainAlignmentRules.MaxSurfaceDeviation),
                    "声明高度与逻辑顶面偏差超阈：格 (" + cell.CellX + "," + cell.CellY + ")");
                Assert.That(grid.IsGroundAt(cell.CellX, cell.CellY), Is.True,
                    "可站格必须在逻辑网格上算地面：格 (" + cell.CellX + "," + cell.CellY + ")");
                Assert.That(grid.CollisionTopWorldY(cell.CellX, cell.CellY),
                    Is.EqualTo(grid.SurfaceWorldY(cell.CellX, cell.CellY)).Within(1e-5f));
            }
        }

        [Test]
        public void CloudWalk_WaterCells_AreVoidNotGround()
        {
            LevelAssetPayload payload = FindLevel("cloud_walk");
            HeightfieldGrid grid = LevelRasterFromAsset.Build(payload);
            bool foundWater = false;
            for (int gy = 0; gy < grid.DepthCells && !foundWater; gy++)
            {
                for (int gx = 0; gx < grid.WidthCells && !foundWater; gx++)
                {
                    if (grid.BlocksAt(gx, gy) > 0)
                        continue;
                    foundWater = true;
                    Assert.That(grid.IsGroundAt(gx, gy), Is.False,
                        "零高度格应是水/虚空，不能算可站地面：格 (" + gx + "," + gy + ")");
                    Assert.That(grid.CollisionTopWorldY(gx, gy), Is.EqualTo(float.NegativeInfinity),
                        "零高度格没有碰撞柱：格 (" + gx + "," + gy + ")");
                    float wx = (gx + 0.5f) * Cell;
                    float wz = (gy + 0.5f) * Cell;
                    Assert.AreEqual(HeightfieldGrid.WaterVoidY, grid.SurfaceWorldYAtWorld(wx, wz), 1e-4f,
                        "水格的游戏性地表查询应返回虚空哨兵：格 (" + gx + "," + gy + ")");
                }
            }
            Assert.That(foundWater, Is.True, "云端漫步全图应有水域格");
        }

        [Test]
        public void CloudWalk_SpawnProjection_LandsOnSolidCellHeight()
        {
            LevelAssetPayload payload = FindLevel("cloud_walk");
            HeightfieldGrid grid = LevelRasterFromAsset.Build(payload);
            Assert.That(payload.units, Is.Not.Empty);

            for (int i = 0; i < payload.units.Count; i++)
            {
                LevelUnit unit = payload.units[i];
                int cx = LevelGeometry.WorldToTileIndex(unit.x);
                int cy = LevelGeometry.WorldToTileIndex(unit.z);
                string tag = "出生点 #" + i + " (" + unit.typeName + ") (" + unit.x + "," + unit.z + ")";
                Assert.That(SpawnGroundRules.IsStandableSpawnCell(grid, cx, cy), Is.True,
                    tag + " 所在采样格 (" + cx + "," + cy + ") 必须实心可站");
                Assert.That(TerrainShapeRasterizer.PointOnGround(payload.terrain, unit.x, unit.z), Is.True,
                    tag + " 必须在岛形轮廓内");
                float ground = SpawnGroundRules.GroundWorldY(payload, grid, unit.x, unit.z, cx, cy);
                Assert.AreEqual(grid.SurfaceWorldY(cx, cy), ground, 1e-4f,
                    tag + " 落地高度应与运行时格心顶面一致");
            }

            TerrainAlignmentRules.Report report = TerrainAlignmentRules.Audit(payload);
            Assert.That(report.Passed, Is.True, string.Join("\n", TerrainAlignmentRules.Describe(report)));
            Assert.That(report.Spawns.Count, Is.EqualTo(payload.units.Count));
            for (int i = 0; i < report.Spawns.Count; i++)
                Assert.That(report.Spawns[i].CellStandable, Is.True, "出生点 #" + i + " 落地投影必须合法");
            Assert.That(TerrainAlignmentRules.SpawnProjectionProblems(payload), Is.Empty,
                "云端漫步全部出生点的落地投影应通过单独校验");
        }

        [Test]
        public void AllLevels_SpawnProjection_IsLegal()
        {
            IReadOnlyList<LevelAssetPayload> levels = LevelAssetLibrary.Levels;
            Assert.That(levels, Is.Not.Empty);
            for (int i = 0; i < levels.Count; i++)
            {
                Assert.That(TerrainAlignmentRules.SpawnProjectionProblems(levels[i]), Is.Empty,
                    "关卡 " + levels[i].assetName + " 存在不合法的出生落地投影");
            }
        }

        [Test]
        public void SpawnRule_FlagsPointInsideOutlineWhoseCellCenterIsOutside()
        {
            // 岛轮廓 0..2.1 × 0..6；格 (1,0) 的格心是 (3,1)，在轮廓外 → 无实心格。
            // 出生点 (2.0, 1.0) 仍在轮廓内，旧的多边形判据会放过，运行时按 floor(x/2) 取格却会开局坠落。
            LevelAssetPayload payload = RectPayload(2f, 8f, 6f, 2.1f, 6f,
                Unit("redCrew", 0, 2.0f, 1.0f, 5),
                Unit("cabinBoy", 1, 1.0f, 5.0f, 1));
            Assert.That(TerrainShapeRasterizer.PointOnGround(payload.terrain, 2.0f, 1.0f), Is.True,
                "前置：该点确实在岛形轮廓内");

            HeightfieldGrid grid = LevelRasterFromAsset.Build(payload);
            Assert.That(grid.BlocksAt(1, 0), Is.Zero, "前置：点所在的 2 m 格格心不在轮廓内，无实心块");
            TerrainAlignmentRules.Report report = TerrainAlignmentRules.Audit(payload);
            string detail = string.Join("\n", TerrainAlignmentRules.Describe(report));
            Assert.That(report.Passed, Is.False, detail);
            Assert.That(report.Problems, Has.Some.Contains("不是实心可站格"), detail);
            Assert.That(TerrainAlignmentRules.SpawnProjectionProblems(payload),
                Has.Some.Contains("不是实心可站格"), "校验器单查出生投影也必须拦住这种格心在轮廓外的出生点");
        }

        [Test]
        public void HeightDeviation_ApartFromBlockGrid_IsFlaggedAboveThreshold()
        {
            // 顶面 2.3m / 块高 0.5m → 折成 5 块 = 2.5m，偏差 0.2m > 0.15m。
            LevelAssetPayload payload = RectPayload(2.3f, 8f, 6f, 8f, 6f,
                Unit("redCrew", 0, 2f, 2f, 5),
                Unit("cabinBoy", 1, 6f, 4f, 1));
            TerrainAlignmentRules.Report report = TerrainAlignmentRules.Audit(payload);
            string detail = string.Join("\n", TerrainAlignmentRules.Describe(report));
            Assert.That(report.FailingCells, Is.GreaterThan(0), detail);
            Assert.That(report.MaxDeviation, Is.GreaterThan(TerrainAlignmentRules.MaxSurfaceDeviation), detail);
            Assert.That(report.Problems, Has.Some.Contains("高度偏差"), detail);

            // 偏差 0.1m（2.4m → 5 块 = 2.5m）在阈值内应通过。
            LevelAssetPayload ok = RectPayload(2.4f, 8f, 6f, 8f, 6f,
                Unit("redCrew", 0, 2f, 2f, 5),
                Unit("cabinBoy", 1, 6f, 4f, 1));
            TerrainAlignmentRules.Report okReport = TerrainAlignmentRules.Audit(ok);
            Assert.That(okReport.Passed, Is.True, string.Join("\n", TerrainAlignmentRules.Describe(okReport)));
        }

        [Test]
        public void RasterFromAsset_ZeroHeightIsWater_AndLegacyFlatStaysGround()
        {
            // 岛占 x 0..4（两列实心格），右半 4..8 为水。
            LevelAssetPayload payload = RectPayload(2f, 8f, 6f, 4f, 6f,
                Unit("redCrew", 0, 1f, 1f, 5),
                Unit("cabinBoy", 1, 1f, 5f, 1));
            HeightfieldGrid grid = LevelRasterFromAsset.Build(payload);

            Assert.That(grid.IsGroundAt(0, 0), Is.True);
            Assert.AreEqual(4, grid.BlocksAt(0, 0), "2.0m / 0.5m = 4 块");
            Assert.AreEqual(2f, grid.CollisionTopWorldY(0, 0), 1e-5f);

            Assert.That(grid.IsGroundAt(2, 0), Is.False, "资产零高度格应是水/虚空");
            Assert.AreEqual(0, grid.BlocksAt(2, 0));
            Assert.AreEqual(float.NegativeInfinity, grid.CollisionTopWorldY(2, 0));
            Assert.AreEqual(HeightfieldGrid.WaterVoidY, grid.SurfaceWorldYAtWorld(5f, 1f), 1e-4f);

            // 旧的无掩码构造（Flat / 合成地形）语义保持不变：0 块仍是 y=0 基础地面。
            HeightfieldGrid flat = HeightfieldGrid.Flat(4, 4);
            Assert.That(flat.IsGroundAt(0, 0), Is.True);
            Assert.AreEqual(LevelGeometry.GroundTopY, flat.SurfaceWorldYAtWorld(1f, 1f), 1e-5f);
        }

        [Test]
        public void PositiveHeight_RoundsToAtLeastOneBlock()
        {
            // 0.1m → 至少 1 块（0.5m），碰撞层不会因零块跳过建柱；偏差会被对齐规则判红。
            LevelAssetPayload payload = RectPayload(0.1f, 8f, 6f, 8f, 6f,
                Unit("redCrew", 0, 2f, 2f, 5),
                Unit("cabinBoy", 1, 6f, 4f, 1));
            HeightfieldGrid grid = LevelRasterFromAsset.Build(payload);
            Assert.AreEqual(1, grid.BlocksAt(0, 0));
            Assert.That(grid.IsGroundAt(0, 0), Is.True);
            Assert.AreEqual(0.5f, grid.CollisionTopWorldY(0, 0), 1e-5f);
            Assert.That(TerrainAlignmentRules.Audit(payload).Passed, Is.False,
                "0.1m 声明高度折成 0.5m 块，偏差 0.4m 超阈，必须判红");
        }
    }
}
