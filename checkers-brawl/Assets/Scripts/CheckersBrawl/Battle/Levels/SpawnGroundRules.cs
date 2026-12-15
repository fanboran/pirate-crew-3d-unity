using CheckersBrawl.Data;
using CheckersBrawl.Battle.Terrain;
using CheckersBrawl.Data.Levels;

namespace CheckersBrawl.Battle.Levels
{
    /// <summary>
    /// 出生站面世界 Y 的**优先级仲裁**（纯 C#，无头可测）：
    ///
    ///   ① **数据优先**：关卡资产的岛带逐格高度（v4 类体素）时，光栅化后的
    ///      <see cref="HeightfieldGrid"/> 就是站面——单源在 LevelData，
    ///      blockWorldHeight（0.5 m）量化出 2-3 档台阶属预期语义
    ///      （创始人裁决口径：只动碰撞/逻辑高度场，视觉零改动）；
    ///   ② **平顶兜底**：其余关卡资产按逻辑高度场平顶；
    ///   ③ **基础地面**：无地形数据时兜底（正常不会到这里）。
    /// </summary>
    public static class SpawnGroundRules
    {
        /// <summary>
        /// 出生点所在的 2 m 采样格是否可站：运行时按 <c>floor(x/cell)</c> 取格，
        /// 该格必须既有地面又有碰撞柱。格心落在轮廓外（只有轮廓覆盖到出生点）时这里为 false，
        /// 单位开局会直接坠落。
        /// </summary>
        public static bool IsStandableSpawnCell(HeightfieldGrid terrain, int cellX, int cellY)
        {
            return terrain != null && terrain.IsGroundAt(cellX, cellY) && terrain.BlocksAt(cellX, cellY) > 0;
        }

        /// <summary>
        /// 出生站面世界 Y（不含 <see cref="LevelGeometry.UnitPivotHeight"/>，由调用方叠加）。
        /// </summary>
        /// <param name="payload">关卡资产载荷（可为 null）。</param>
        /// <param name="terrain">光栅化后的逻辑高度场（可为 null）。</param>
        /// <param name="worldX">出生点世界 X。</param>
        /// <param name="worldZ">出生点世界 Z。</param>
        /// <param name="cellX">出生点采样格 X（HeightfieldGrid 索引）。</param>
        /// <param name="cellY">出生点采样格 Z。</param>
        public static float GroundWorldY(
            LevelAssetPayload payload, HeightfieldGrid terrain,
            float worldX, float worldZ, int cellX, int cellY)
        {
            // ① 数据优先：岛带逐格高度且盖住这个点所在格 → 光栅化网格说了算。
            if (payload != null && payload.terrain.IsWellFormed
                && TerrainShapeRasterizer.HasPerCellHeight(payload.terrain, worldX, worldZ))
            {
                float dataY = terrain != null ? terrain.SurfaceWorldY(cellX, cellY) : 0f;
                if (dataY > LevelGeometry.GroundTopY)
                    return dataY;
                // 数据洞（该格块数为 0）：落到 ②/③ 兜底，别把单位钉在基础地面上。
            }

            // ② 平顶兜底：逻辑高度场（无逐格高度的关卡资产路径）。
            if (terrain != null)
                return terrain.SurfaceWorldY(cellX, cellY);

            // ③ 基础地面。
            return LevelGeometry.GroundTopY;
        }
    }
}
