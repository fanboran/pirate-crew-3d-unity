using System.Collections.Generic;
using UnityEngine;

namespace CheckersBrawl.Battle.Terrain
{
    /// <summary>
    /// 纯 C# 的静态盒体地形（无头测试与规则验证用）：由若干轴对齐盒组成，
    /// 支持任意高度叠放（大平台上放小平台是独立的两个盒），不再是「一列只有一个高度」。
    /// </summary>
    public sealed class StaticBoxTerrain : ITerrainCollision
    {
        public readonly struct Box
        {
            public readonly Vector3 Min;
            public readonly Vector3 Max;

            public Box(Vector3 min, Vector3 max)
            {
                Min = min;
                Max = max;
            }
        }

        readonly List<Box> _boxes = new List<Box>();
        float _maxHeight = LevelGeometry.GroundTopY;

        public float MaxHeight => _maxHeight;

        public void AddBox(Vector3 min, Vector3 max)
        {
            _boxes.Add(new Box(min, max));
            if (max.y > _maxHeight)
                _maxHeight = max.y;
        }

        /// <summary>加一块平顶平台盒（顶面 topY，向下厚度 thickness）。</summary>
        public void AddPlatform(float minX, float minZ, float maxX, float maxZ, float topY, float thickness = 4f)
        {
            AddBox(new Vector3(minX, topY - thickness, minZ), new Vector3(maxX, topY, maxZ));
        }

        public bool Raycast(Vector3 origin, Vector3 direction, float maxDistance, out BallisticHit hit)
        {
            hit = BallisticHit.None;
            float len = direction.magnitude;
            if (len < 1e-6f || maxDistance <= 0f)
                return false;
            Vector3 dir = direction / len;
            float best = maxDistance;
            bool found = false;
            BallisticHit bestHit = BallisticHit.None;

            for (int i = 0; i < _boxes.Count; i++)
            {
                Box b = _boxes[i];
                if (!IntersectRayBox(origin, dir, b.Min, b.Max, best, out float dist, out Vector3 normal))
                    continue;
                best = dist;
                Vector3 point = origin + dir * dist;
                BallisticHitKind kind = KindOf(normal);
                bestHit = new BallisticHit(kind, maxDistance > 1e-6f ? dist / maxDistance : 0f,
                    point, point, normal);
                found = true;
            }

            hit = bestHit;
            return found;
        }

        public bool BoxCast(Vector3 p0, Vector3 p1, Vector3 halfExtents, out BallisticHit hit)
        {
            hit = BallisticHit.None;
            Vector3 delta = p1 - p0;
            float bestT = 2f;
            BallisticHit bestHit = BallisticHit.None;
            bool found = false;

            for (int i = 0; i < _boxes.Count; i++)
            {
                Box b = _boxes[i];
                Vector3 min = b.Min - halfExtents;
                Vector3 max = b.Max + halfExtents;
                if (!IntersectSegmentBox(p0, delta, min, max, bestT, out float t, out Vector3 normal))
                    continue;
                bestT = t;
                Vector3 center = p0 + delta * t;
                Vector3 surface = center - Vector3.Scale(normal, halfExtents);
                bestHit = new BallisticHit(KindOf(normal), t, center, surface, normal);
                found = true;
            }

            hit = bestHit;
            return found;
        }

        public bool SampleTopY(float worldX, float worldZ, float fromY, out float topY)
        {
            topY = float.NegativeInfinity;
            bool found = false;
            for (int i = 0; i < _boxes.Count; i++)
            {
                Box b = _boxes[i];
                if (worldX < b.Min.x || worldX > b.Max.x || worldZ < b.Min.z || worldZ > b.Max.z)
                    continue;
                if (b.Max.y > fromY + 1e-4f || b.Max.y <= topY)
                    continue;
                topY = b.Max.y;
                found = true;
            }
            return found;
        }

        static BallisticHitKind KindOf(Vector3 normal)
        {
            if (normal.y >= 0.5f)
                return BallisticHitKind.Floor;
            if (normal.y <= -0.5f)
                return BallisticHitKind.Ceiling;
            return BallisticHitKind.Wall;
        }

        static bool IntersectRayBox(
            Vector3 origin, Vector3 dir, Vector3 min, Vector3 max,
            float maxDist, out float hitDist, out Vector3 normal)
        {
            hitDist = 0f;
            normal = Vector3.up;
            float tMin = 0f;
            float tMax = maxDist;
            Vector3 hitNormal = Vector3.up;

            if (!Slab(origin.x, dir.x, min.x, max.x, Vector3.right, ref tMin, ref tMax, ref hitNormal))
                return false;
            if (!Slab(origin.y, dir.y, min.y, max.y, Vector3.up, ref tMin, ref tMax, ref hitNormal))
                return false;
            if (!Slab(origin.z, dir.z, min.z, max.z, Vector3.forward, ref tMin, ref tMax, ref hitNormal))
                return false;

            hitDist = tMin;
            normal = hitNormal;
            return true;
        }

        static bool IntersectSegmentBox(
            Vector3 p0, Vector3 delta, Vector3 min, Vector3 max,
            float bestT, out float hitT, out Vector3 normal)
        {
            hitT = 0f;
            normal = Vector3.up;

            if (p0.x >= min.x && p0.x <= max.x && p0.y >= min.y && p0.y <= max.y
                && p0.z >= min.z && p0.z <= max.z)
            {
                if (bestT <= 0f)
                    return false;
                float dTop = max.y - p0.y;
                float dBottom = p0.y - min.y;
                float dLeft = p0.x - min.x;
                float dRight = max.x - p0.x;
                float dBack = p0.z - min.z;
                float dFront = max.z - p0.z;
                float minPen = dTop;
                normal = Vector3.up;
                if (dBottom < minPen) { minPen = dBottom; normal = Vector3.down; }
                if (dLeft < minPen) { minPen = dLeft; normal = Vector3.left; }
                if (dRight < minPen) { minPen = dRight; normal = Vector3.right; }
                if (dBack < minPen) { minPen = dBack; normal = Vector3.back; }
                if (dFront < minPen) { normal = Vector3.forward; }

                if (Vector3.Dot(delta, normal) >= -1e-5f)
                    return false;
                hitT = 0f;
                return true;
            }

            float tMin = 0f;
            float tMax = Mathf.Min(1f, bestT);
            Vector3 hitNormal = Vector3.up;
            if (!Slab(p0.x, delta.x, min.x, max.x, Vector3.right, ref tMin, ref tMax, ref hitNormal))
                return false;
            if (!Slab(p0.y, delta.y, min.y, max.y, Vector3.up, ref tMin, ref tMax, ref hitNormal))
                return false;
            if (!Slab(p0.z, delta.z, min.z, max.z, Vector3.forward, ref tMin, ref tMax, ref hitNormal))
                return false;

            hitT = tMin;
            normal = hitNormal;
            return true;
        }

        static bool Slab(
            float origin, float dir, float min, float max, Vector3 axis,
            ref float tMin, ref float tMax, ref Vector3 hitNormal)
        {
            if (Mathf.Abs(dir) < 1e-8f)
                return origin >= min && origin <= max;

            float inv = 1f / dir;
            float t1 = (min - origin) * inv;
            float t2 = (max - origin) * inv;
            Vector3 enterNormal = -axis;
            if (t1 > t2)
            {
                float tmp = t1;
                t1 = t2;
                t2 = tmp;
                enterNormal = axis;
            }
            if (t1 > tMin)
            {
                tMin = t1;
                hitNormal = enterNormal;
            }
            if (t2 < tMax)
                tMax = t2;
            return tMin <= tMax;
        }
    }
}
