// CloudSeaLife 的 海床高度格采样与贴床定深 分片。
// 入口与契约见 CloudSeaLife.cs。

using UnityEngine;

namespace CheckersBrawl.SceneArt.CloudSea
{
    public sealed partial class CloudSeaLife
    {
        // ------------------------------------------------------------------
        // 海床高度格
        // ------------------------------------------------------------------

        /// <summary>
        /// 写进海床高度格（CloudSeaAssetBaker 烘焙时调用）。两张同规格的格：<paramref name="heights"/>
        /// 是净空格（<see cref="CloudSeaBedGrid.Build"/>），<paramref name="ground"/> 是贴地格
        /// （<see cref="CloudSeaBedGrid.BuildGround"/>，可以不给）。
        /// </summary>
        public void SetBedHeightGrid(float[] heights, int cells, float halfSize, float[] ground = null)
        {
            bedHeights = heights ?? new float[0];
            bedGround = ground ?? new float[0];
            bedGridCells = cells;
            bedGridHalfSize = halfSize;
        }

        /// <summary>高度格齐全才启用贴床（长度对不上 = 没烘或烘坏了，退回固定带而不是读越界）。</summary>
        bool HasBedGrid =>
            bedGridCells >= 1 && bedHeights != null && bedHeights.Length == (bedGridCells + 1) * (bedGridCells + 1);

        /// <summary>贴地格齐全才给脚用。</summary>
        bool HasBedGround => HasBedGrid && bedGround != null && bedGround.Length == bedHeights.Length;

        float BedHeightAt(float x, float z)
        {
            return CloudSeaBedGrid.Sample(bedHeights, bedGridCells, bedGridHalfSize, x, z);
        }

        float GroundHeightAt(float x, float z)
        {
            return CloudSeaBedGrid.Sample(bedGround, bedGridCells, bedGridHalfSize, x, z);
        }

        /// <summary>
        /// 游泳者的下沿：中心与前后左右四个偏移点里最高的沙丘，再加净空与该生物自身的下伸。
        /// 取最高而不是平均：对活物而言「最坏情况的高度」才是不能穿的那条线。
        /// </summary>
        float BedFloor(float x, float z, float probeRadius, float bottomExtent)
        {
            float highest = BedHeightAt(x, z);
            highest = Mathf.Max(highest, BedHeightAt(x + probeRadius, z));
            highest = Mathf.Max(highest, BedHeightAt(x - probeRadius, z));
            highest = Mathf.Max(highest, BedHeightAt(x, z + probeRadius));
            highest = Mathf.Max(highest, BedHeightAt(x, z - probeRadius));
            return highest + bedClearance + bottomExtent;
        }
    }
}
