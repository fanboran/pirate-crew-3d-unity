using UnityEngine;

namespace CheckersBrawl.Battle.Terrain
{
    /// <summary>
    /// 地形碰撞查询接口：地图平台的真实三维碰撞几何（场景网格 / 测试盒体）与战斗规则层之间的唯一接口。
    /// 射线拾取、预览与实弹扫掠、落点表面采样都读这一份几何，不再经过任何栅格高度场。
    /// </summary>
    public interface ITerrainCollision
    {
        /// <summary>3D 射线与地形求交（不得返回水面；水面由调用方单独判定）。</summary>
        bool Raycast(Vector3 origin, Vector3 direction, float maxDistance, out BallisticHit hit);

        /// <summary>按半尺寸 <paramref name="halfExtents"/> 对位移线段 p0→p1 做地形扫掠。</summary>
        bool BoxCast(Vector3 p0, Vector3 p1, Vector3 halfExtents, out BallisticHit hit);

        /// <summary>从 <paramref name="fromY"/> 向下取 (x,z) 处最高地表；没有命中返回 false。</summary>
        bool SampleTopY(float worldX, float worldZ, float fromY, out float topY);

        /// <summary>地形最高点估计（米），供表面采样从上方开始。</summary>
        float MaxHeight { get; }
    }

    /// <summary>无地形时的平坦地面兜底（测试 / 空场地）。</summary>
    public sealed class FlatPlaneTerrain : ITerrainCollision
    {
        readonly float _topY;

        public FlatPlaneTerrain(float topY)
        {
            _topY = topY;
        }

        public float MaxHeight => _topY;

        public bool Raycast(Vector3 origin, Vector3 direction, float maxDistance, out BallisticHit hit)
        {
            hit = BallisticHit.None;
            float len = direction.magnitude;
            if (len < 1e-6f || maxDistance <= 0f)
                return false;
            Vector3 dir = direction / len;
            if (Mathf.Abs(dir.y) < 1e-6f)
                return false;
            float t = (_topY - origin.y) / dir.y;
            if (t < 0f || t > maxDistance)
                return false;
            Vector3 point = origin + dir * t;
            hit = new BallisticHit(BallisticHitKind.Floor, maxDistance > 0f ? t / maxDistance : 0f,
                point, point, Vector3.up);
            return true;
        }

        public bool BoxCast(Vector3 p0, Vector3 p1, Vector3 halfExtents, out BallisticHit hit)
        {
            hit = BallisticHit.None;
            float ground = _topY + halfExtents.y;
            if (p0.y >= ground - 1e-4f && p1.y <= ground)
            {
                float span = p0.y - p1.y;
                float t = span > 1e-6f ? Mathf.Clamp01((p0.y - ground) / span) : 0f;
                Vector3 center = p0 + (p1 - p0) * t;
                hit = new BallisticHit(BallisticHitKind.Floor, t, center,
                    new Vector3(center.x, _topY, center.z), Vector3.up);
                return true;
            }
            return false;
        }

        public bool SampleTopY(float worldX, float worldZ, float fromY, out float topY)
        {
            topY = _topY;
            return fromY >= _topY;
        }
    }
}
