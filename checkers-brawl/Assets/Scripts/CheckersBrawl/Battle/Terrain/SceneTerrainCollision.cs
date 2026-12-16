using UnityEngine;

namespace CheckersBrawl.Battle.Terrain
{
    /// <summary>
    /// 以场景中真实平台模型的 MeshCollider（<see cref="BattleLayers.Terrain"/> 层）为几何源的碰撞查询。
    /// 射线、盒扫与表面采样全走 PhysX，与实际渲染的平台造型完全一致，支持任意形状与多平台叠放。
    /// </summary>
    public sealed class SceneTerrainCollision : ITerrainCollision
    {
        readonly int _mask;
        readonly float _maxHeight;

        public SceneTerrainCollision(int layerMask, float maxHeight = 60f)
        {
            _mask = layerMask;
            _maxHeight = maxHeight;
        }

        public float MaxHeight => _maxHeight;

        public bool Raycast(Vector3 origin, Vector3 direction, float maxDistance, out BallisticHit hit)
        {
            hit = BallisticHit.None;
            float len = direction.magnitude;
            if (len < 1e-6f || maxDistance <= 0f)
                return false;

            Vector3 dir = direction / len;
            if (!Physics.Raycast(origin, dir, out RaycastHit rh, maxDistance, _mask, QueryTriggerInteraction.Ignore))
                return false;

            hit = ToHit(rh, origin, dir, maxDistance);
            return true;
        }

        public bool BoxCast(Vector3 p0, Vector3 p1, Vector3 halfExtents, out BallisticHit hit)
        {
            hit = BallisticHit.None;
            Vector3 delta = p1 - p0;
            float dist = delta.magnitude;
            if (dist < 1e-6f)
                return false;

            Vector3 dir = delta / dist;
            // 下落末端恰好贴面时，下一步从轻微重叠处开始，PhysX 可能漏掉整个平台。
            // 仅给向下扫掠留浮点余量，侧壁和顶面仍按原长度判定。
            const float floorTolerance = 0.0001f;
            float castDistance = dir.y < 0f ? dist + floorTolerance : dist;
            if (!Physics.BoxCast(p0, halfExtents, dir, out RaycastHit rh, Quaternion.identity,
                    castDistance, _mask, QueryTriggerInteraction.Ignore))
                return false;
            if (rh.distance > dist && KindOf(rh.normal) != BallisticHitKind.Floor)
                return false;

            float t = Mathf.Clamp01(rh.distance / dist);
            Vector3 center = p0 + delta * t;
            Vector3 normal = rh.normal.sqrMagnitude > 1e-8f ? rh.normal : Vector3.up;
            hit = new BallisticHit(KindOf(normal), t, center, rh.point, normal);
            return true;
        }

        public bool SampleTopY(float worldX, float worldZ, float fromY, out float topY)
        {
            topY = 0f;
            Vector3 origin = new Vector3(worldX, fromY, worldZ);
            if (!Physics.Raycast(origin, Vector3.down, out RaycastHit rh, _maxHeight + fromY + 10f,
                    _mask, QueryTriggerInteraction.Ignore))
                return false;
            topY = rh.point.y;
            return true;
        }

        BallisticHit ToHit(in RaycastHit rh, Vector3 origin, Vector3 dir, float maxDistance)
        {
            Vector3 normal = rh.normal.sqrMagnitude > 1e-8f ? rh.normal : Vector3.up;
            float t = maxDistance > 1e-6f ? Mathf.Clamp01(rh.distance / maxDistance) : 0f;
            return new BallisticHit(KindOf(normal), t, rh.point, rh.point, normal);
        }

        static BallisticHitKind KindOf(Vector3 normal)
        {
            if (normal.y >= 0.5f)
                return BallisticHitKind.Floor;
            if (normal.y <= -0.5f)
                return BallisticHitKind.Ceiling;
            return BallisticHitKind.Wall;
        }
    }
}
