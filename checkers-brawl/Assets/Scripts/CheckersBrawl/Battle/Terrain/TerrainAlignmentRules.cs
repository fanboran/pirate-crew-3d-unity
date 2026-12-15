using System.Collections.Generic;
using CheckersBrawl.Battle.Levels;
using CheckersBrawl.Data;
using CheckersBrawl.Data.Levels;
using UnityEngine;

namespace CheckersBrawl.Battle.Terrain
{
    /// <summary>
    /// 可站面三类高度的对齐规则与纯 C# 诊断（无头验证台可跑）：
    ///
    ///   ① 关卡声明高度（岛形轮廓 + 顶面 / 逐格高度经 <see cref="TerrainShapeRasterizer"/> 光栅化）；
    ///   ② 逻辑高度场（<see cref="HeightfieldGrid"/>，单位站位 / AI / 弹道 / 小地图用）；
    ///   ③ 碰撞柱顶面（<see cref="BattleTerrainView"/> 的隐形方块，顶面 = <see cref="HeightfieldGrid.CollisionTopWorldY"/>）。
    ///
    /// 云台网格的**视觉顶面**走 Unity 读盘巡检（<c>StandSurfaceAudit</c>，EditMode 权威），
    /// 本类负责逻辑 / 碰撞 / 数据三者，并枚举全部可站格、出生格与边缘格；
    /// 统一验收阈值 <see cref="MaxSurfaceDeviation"/>（0.15 m）是单源常量。
    ///
    /// 【判定要点】
    ///   · 声明有地面（高度 &gt; 0）的格：网格必须可站、有碰撞柱，三类高度两两偏差 ≤ 阈值；
    ///   · 声明无地面（高度 = 0）的格：网格必须是水/虚空（<see cref="HeightfieldGrid.IsGroundAt"/> false，
    ///     游戏性地表查询返回 <see cref="HeightfieldGrid.WaterVoidY"/>），不得被当成 y=0 的地面；
    ///   · 出生点：所在 2 m 采样格必须实心可站（与运行时 <c>floor(x/cell)</c> 取格同口径），
    ///     站面高度与逻辑顶面一致，且点在岛形轮廓内。
    /// </summary>
    public static class TerrainAlignmentRules
    {
        /// <summary>可站格视觉顶面 / 逻辑高度场 / 碰撞顶面允许的最大偏差（米）。</summary>
        public const float MaxSurfaceDeviation = 0.15f;

        /// <summary>一根可站格的三类高度记录。</summary>
        public sealed class CellRecord
        {
            public int CellX;
            public int CellY;
            public float DeclaredY;
            public float LogicY;
            public float CollisionTopY;
            public int Blocks;
            public float Deviation;
            public bool IsEdgeCell;
            public bool IsSpawnCell;
        }

        /// <summary>一个出生点的落地投影记录。</summary>
        public sealed class SpawnRecord
        {
            public string TypeName;
            public int TeamIndex;
            public float WorldX;
            public float WorldZ;
            public int CellX;
            public int CellY;
            public bool CellStandable;
            public float GroundY;
            public float LogicY;
        }

        public sealed class Report
        {
            public string AssetName;
            public int WidthCells;
            public int DepthCells;
            public int SolidCells;
            public int EdgeCells;
            public int WaterCells;
            public int SpawnCells;
            public int FailingCells;
            public int SpawnCount;
            public float MaxDeviation;
            public float MaxEdgeDeviation;

            /// <summary>全部可站格（含出生格与边缘格标记）。</summary>
            public readonly List<CellRecord> Cells = new List<CellRecord>();

            /// <summary>全部出生点的落地投影记录。</summary>
            public readonly List<SpawnRecord> Spawns = new List<SpawnRecord>();

            /// <summary>不通过项（空 = 全部对齐）。</summary>
            public readonly List<string> Problems = new List<string>();

            public bool Passed => Problems.Count == 0 && FailingCells == 0;
        }

        /// <summary>巡检一张关卡资产的三类高度与出生投影。</summary>
        public static Report Audit(LevelAssetPayload payload)
        {
            var report = new Report { AssetName = payload != null ? payload.assetName : "<null>" };
            if (payload == null)
            {
                report.Problems.Add("关卡载荷为空，无法巡检高度对齐。");
                return report;
            }
            if (!payload.terrain.IsWellFormed)
            {
                report.Problems.Add("地形数据不自洽，逻辑高度场建不起来。");
                return report;
            }
            if (payload.sizeX <= 0f || payload.sizeZ <= 0f)
            {
                report.Problems.Add("场地尺幅非法：" + payload.sizeX + "m × " + payload.sizeZ + "m。");
                return report;
            }

            HeightfieldGrid grid = LevelRasterFromAsset.Build(payload);
            List<float> declared = TerrainShapeRasterizer.ToHeights(payload.terrain, payload.sizeX, payload.sizeZ);
            report.WidthCells = grid.WidthCells;
            report.DepthCells = grid.DepthCells;

            var spawnCells = new bool[grid.WidthCells * grid.DepthCells];
            List<LevelUnit> units = payload.units ?? new List<LevelUnit>();
            for (int i = 0; i < units.Count; i++)
            {
                LevelUnit unit = units[i];
                int cx = LevelGeometry.WorldToTileIndex(unit.x);
                int cy = LevelGeometry.WorldToTileIndex(unit.z);
                int index = grid.IndexOf(cx, cy);
                if (index >= 0)
                    spawnCells[index] = true;
            }

            float cellSize = LevelGeometry.SampleCellSize;
            bool[] solid = new bool[grid.WidthCells * grid.DepthCells];
            for (int gy = 0; gy < grid.DepthCells; gy++)
            {
                for (int gx = 0; gx < grid.WidthCells; gx++)
                {
                    int index = gx + gy * grid.WidthCells;
                    solid[index] = grid.BlocksAt(gx, gy) > 0;
                }
            }

            for (int gy = 0; gy < grid.DepthCells; gy++)
            {
                for (int gx = 0; gx < grid.WidthCells; gx++)
                {
                    int index = gx + gy * grid.WidthCells;
                    float declaredY = index < declared.Count ? declared[index] : 0f;
                    int blocks = grid.BlocksAt(gx, gy);
                    bool ground = grid.IsGroundAt(gx, gy);
                    bool isSolid = solid[index];
                    bool isSpawn = spawnCells[index];
                    bool edge = isSolid && IsEdgeCell(solid, grid.WidthCells, grid.DepthCells, gx, gy);
                    bool cellFailed = false;

                    if (declaredY > 0f)
                    {
                        report.SolidCells++;
                        if (edge)
                            report.EdgeCells++;
                        if (isSpawn)
                            report.SpawnCells++;

                        float logicY = grid.SurfaceWorldY(gx, gy);
                        float collisionY = grid.CollisionTopWorldY(gx, gy);
                        float deviation = Mathf.Max(
                            Mathf.Abs(logicY - declaredY),
                            Mathf.Abs(collisionY - declaredY),
                            Mathf.Abs(logicY - collisionY));
                        report.MaxDeviation = Mathf.Max(report.MaxDeviation, deviation);
                        if (edge)
                            report.MaxEdgeDeviation = Mathf.Max(report.MaxEdgeDeviation, deviation);

                        if (!ground || !isSolid)
                        {
                            report.Problems.Add("格 (" + gx + "," + gy + ") 声明有地面 " + declaredY
                                + "m，但逻辑网格不可站（ground=" + ground + " / blocks=" + blocks + "）");
                            cellFailed = true;
                        }
                        else if (deviation > MaxSurfaceDeviation)
                        {
                            report.Problems.Add("格 (" + gx + "," + gy + ") 高度偏差 " + deviation.ToString("0.000")
                                + "m 超过上限 " + MaxSurfaceDeviation.ToString("0.000") + "m（声明 " + declaredY
                                + " / 逻辑 " + logicY + " / 碰撞 " + collisionY + "）");
                            cellFailed = true;
                        }

                        report.Cells.Add(new CellRecord
                        {
                            CellX = gx,
                            CellY = gy,
                            DeclaredY = declaredY,
                            LogicY = logicY,
                            CollisionTopY = collisionY,
                            Blocks = blocks,
                            Deviation = deviation,
                            IsEdgeCell = edge,
                            IsSpawnCell = isSpawn,
                        });
                    }
                    else
                    {
                        report.WaterCells++;
                        float worldY = grid.SurfaceWorldYAtWorld((gx + 0.5f) * cellSize, (gy + 0.5f) * cellSize);
                        if (ground || isSolid)
                        {
                            report.Problems.Add("格 (" + gx + "," + gy + ") 声明无地面（水），但逻辑网格把它当成可站地面"
                                + "（ground=" + ground + " / blocks=" + blocks + "）");
                            cellFailed = true;
                        }
                        else if (Mathf.Abs(worldY - HeightfieldGrid.WaterVoidY) > 1e-4f)
                        {
                            report.Problems.Add("格 (" + gx + "," + gy + ") 的游戏性地表查询应返回虚空哨兵 "
                                + HeightfieldGrid.WaterVoidY + "m，实际 " + worldY + "m");
                            cellFailed = true;
                        }
                    }

                    if (cellFailed)
                        report.FailingCells++;
                }
            }

            // 出生点落地投影：与运行时 BuildBattlePlan 的格号口径（floor(x/cell)）一致。
            report.SpawnCount = units.Count;
            AuditSpawns(payload, grid, report);
            return report;
        }

        /// <summary>
        /// 只查出生点落地投影（供关卡资产校验器等只关心出生合法性的调用方）：
        /// 所在 2 m 采样格必须实心可站、点在轮廓内、落地高度与逻辑顶面一致。
        /// </summary>
        public static List<string> SpawnProjectionProblems(LevelAssetPayload payload)
        {
            var report = new Report { AssetName = payload != null ? payload.assetName : "<null>" };
            if (payload == null || !payload.terrain.IsWellFormed)
            {
                report.Problems.Add("地形数据不自洽，出生点落地投影无法校验。");
                return report.Problems;
            }
            HeightfieldGrid grid = LevelRasterFromAsset.Build(payload);
            report.SpawnCount = payload.units != null ? payload.units.Count : 0;
            AuditSpawns(payload, grid, report);
            return report.Problems;
        }

        static void AuditSpawns(LevelAssetPayload payload, HeightfieldGrid grid, Report report)
        {
            List<LevelUnit> units = payload.units ?? new List<LevelUnit>();
            for (int i = 0; i < units.Count; i++)
            {
                LevelUnit unit = units[i];
                int cx = LevelGeometry.WorldToTileIndex(unit.x);
                int cy = LevelGeometry.WorldToTileIndex(unit.z);
                var spawn = new SpawnRecord
                {
                    TypeName = unit.typeName,
                    TeamIndex = unit.teamIndex,
                    WorldX = unit.x,
                    WorldZ = unit.z,
                    CellX = cx,
                    CellY = cy,
                };
                report.Spawns.Add(spawn);

                string tag = "出生点 #" + i + " (" + unit.typeName + ") (" + unit.x + ", " + unit.z + ")";
                if (unit.x < 0f || unit.z < 0f || unit.x >= payload.sizeX || unit.z >= payload.sizeZ)
                {
                    report.Problems.Add(tag + " 落在场外");
                    continue;
                }
                if (grid.IndexOf(cx, cy) < 0)
                {
                    report.Problems.Add(tag + " 的采样格 (" + cx + "," + cy + ") 越界");
                    continue;
                }

                spawn.CellStandable = SpawnGroundRules.IsStandableSpawnCell(grid, cx, cy);
                spawn.GroundY = SpawnGroundRules.GroundWorldY(payload, grid, unit.x, unit.z, cx, cy);
                spawn.LogicY = grid.SurfaceWorldY(cx, cy);

                if (!spawn.CellStandable)
                {
                    report.Problems.Add(tag + " 所在采样格 (" + cx + "," + cy
                        + ") 不是实心可站格（运行时按格心高度落地，会开局坠落）");
                }
                if (!TerrainShapeRasterizer.PointOnGround(payload.terrain, unit.x, unit.z))
                {
                    report.Problems.Add(tag + " 不在岛形轮廓内（站在空地上）");
                }
                if (spawn.CellStandable && Mathf.Abs(spawn.GroundY - spawn.LogicY) > MaxSurfaceDeviation)
                {
                    report.Problems.Add(tag + " 落地高度 " + spawn.GroundY + "m 与逻辑顶面 "
                        + spawn.LogicY + "m 偏差超过 " + MaxSurfaceDeviation.ToString("0.000") + "m");
                }
            }
        }

        static bool IsEdgeCell(bool[] solid, int width, int depth, int gx, int gy)
        {
            if (gx <= 0 || gy <= 0 || gx >= width - 1 || gy >= depth - 1)
                return true;
            return !solid[gx - 1 + gy * width] || !solid[gx + 1 + gy * width]
                || !solid[gx + (gy - 1) * width] || !solid[gx + (gy + 1) * width];
        }

        /// <summary>逐行可读报告（诊断入口 / 测试失败信息共用）。</summary>
        public static List<string> Describe(Report report)
        {
            var lines = new List<string>();
            lines.Add("[TerrainAlignment] " + report.AssetName + "：可站格 " + report.SolidCells
                + "（边缘格 " + report.EdgeCells + "），水格 " + report.WaterCells
                + "，出生点 " + report.SpawnCount + "（占 " + report.SpawnCells + " 格）；最大偏差 "
                + report.MaxDeviation.ToString("0.000") + "m（边缘 " + report.MaxEdgeDeviation.ToString("0.000")
                + "m），不合格 " + report.FailingCells + " 格 → " + (report.Passed ? "通过" : "未通过"));
            foreach (string problem in report.Problems)
                lines.Add("  未通过：" + problem);
            foreach (CellRecord cell in report.Cells)
            {
                lines.Add(string.Format(
                    "  格 ({0},{1}) 声明 {2:0.000} / 逻辑 {3:0.000} / 碰撞 {4:0.000}：偏差 {5:0.000}m{6}{7}",
                    cell.CellX, cell.CellY, cell.DeclaredY, cell.LogicY, cell.CollisionTopY, cell.Deviation,
                    cell.IsEdgeCell ? " [边缘]" : string.Empty,
                    cell.IsSpawnCell ? " [出生格]" : string.Empty));
            }
            foreach (SpawnRecord spawn in report.Spawns)
            {
                lines.Add(string.Format(
                    "  出生 {0} t{1} ({2:0.###}, {3:0.###}) → 格 ({4},{5}) 可站={6} 落地 {7:0.000} / 逻辑 {8:0.000}",
                    spawn.TypeName, spawn.TeamIndex, spawn.WorldX, spawn.WorldZ, spawn.CellX, spawn.CellY,
                    spawn.CellStandable ? "是" : "否", spawn.GroundY, spawn.LogicY));
            }
            return lines;
        }
    }
}
