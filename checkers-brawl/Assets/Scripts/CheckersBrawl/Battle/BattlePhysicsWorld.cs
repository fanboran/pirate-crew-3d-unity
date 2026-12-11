using System.Collections.Generic;
using CheckersBrawl.Battle.Terrain;
using CheckersBrawl.Combat;
using UnityEngine;

namespace CheckersBrawl.Battle
{
    /// <summary>
    /// 物理世界中的动态/常驻障碍包围盒（纯数据结构，无 MonoBehaviour 依赖，可无头测试）。
    /// </summary>
    public readonly struct PhysicsObstacle
    {
        /// <summary>障碍唯一标识（单位用 CrewId &gt;= 0；常驻物如木箱/火药桶用负值编号）。</summary>
        public readonly int Id;

        /// <summary>世界空间 AABB 最小角。</summary>
        public readonly Vector3 Min;

        /// <summary>世界空间 AABB 最大角。</summary>
        public readonly Vector3 Max;

        /// <summary>是否为参战单位。</summary>
        public readonly bool IsCrew;

        public PhysicsObstacle(int id, Vector3 min, Vector3 max, bool isCrew)
        {
            Id = id;
            Min = min;
            Max = max;
            IsCrew = isCrew;
        }
    }

    /// <summary>物理碰撞类型。</summary>
    public enum BallisticHitKind
    {
        None = 0,
        Floor = 1,
        Wall = 2,
        Ceiling = 3,
        Obstacle = 4,
        Water = 5,
        OutOfBounds = 6,
    }

    /// <summary>单步扫掠或射线求交的命中结果。</summary>
    public readonly struct BallisticHit
    {
        public readonly BallisticHitKind Kind;
        /// <summary>命中参数 t ∈ [0, 1]（沿本步位移的比例）。</summary>
        public readonly float TimeFraction;
        /// <summary>修正后的物体中心坐标（不穿入障碍物）。</summary>
        public readonly Vector3 Point;
        /// <summary>碰撞接触面的表面点（供落点标记/准星贴面用）。</summary>
        public readonly Vector3 SurfacePoint;
        /// <summary>表面法线。</summary>
        public readonly Vector3 Normal;
        /// <summary>命中的障碍物 Id；地形/水面命中时为 int.MinValue。</summary>
        public readonly int ObstacleId;

        public BallisticHit(
            BallisticHitKind kind, float timeFraction, Vector3 point, Vector3 surfacePoint,
            Vector3 normal, int obstacleId = int.MinValue)
        {
            Kind = kind;
            TimeFraction = timeFraction;
            Point = point;
            SurfacePoint = surfacePoint;
            Normal = normal;
            ObstacleId = obstacleId;
        }

        public static BallisticHit None => new BallisticHit(
            BallisticHitKind.None, 1f, Vector3.zero, Vector3.zero, Vector3.up);
    }

    /// <summary>
    /// 纯 C# 确定性 3D 物理碰撞核（服务预览轨迹、实弹步进、指针射线拾取与未来 AI 评估，全端同一份真源）。
    ///
    /// 【为什么重构掉零半径地面采样 + PhysX 混用】
    ///   旧架构里预测只测「零半径点是否低于地面高度」，而实弹走 PhysX + 2 帧宽限帧 + BoxCollider：
    ///   高台侧壁、单位、箱体全都会导致「预览画穿过去、实弹半路撞爆」，指针射线先打 y=0 也会穿过高台。
    ///   本类提供：
    ///   1. <see cref="Raycast"/>：沿 3D 射线用 XZ 网格 DDA 逐格扫掠高度场格柱顶/立面 + 水面 + 障碍盒；
    ///   2. <see cref="SweepStep"/>：按碰撞半尺寸做 Minkowski 扩展连续扫掠（含相邻同高地板防卡缝守卫），
    ///      高速弹体（30 m/s ⇒ 1.2 m/步）也不会穿薄币或陡壁；
    ///   3. <see cref="SimulateStep"/>：含重力/空气阻尼/撞地撞墙弹跳与摩擦的统一单步积分。
    /// </summary>
    public sealed class BattlePhysicsWorld
    {
        const float ColumnBottomOffset = 12f;
        const float HorizontalSeamEpsilon = 0.025f;
        const float SurfaceSkinOffset = 0.002f;
        const float DefaultOutOfMapMargin = 4f;

        readonly List<PhysicsObstacle> _obstacles = new List<PhysicsObstacle>(32);

        HeightfieldGrid _terrain;
        float _waterWorldY = LevelGeometry.WaterSurfaceY;
        float _worldWidth;
        float _worldDepth;
        float _maxTerrainHeight = 20f;

        public HeightfieldGrid Terrain => _terrain;
        public float WaterWorldY => _waterWorldY;
        public float WorldWidth => _worldWidth;
        public float WorldDepth => _worldDepth;
        public IReadOnlyList<PhysicsObstacle> Obstacles => _obstacles;

        /// <summary>装配地形与水界；terrain 可空（退化为 y=0 无界平地）。</summary>
        public void Configure(
            HeightfieldGrid terrain, float waterWorldY, float worldWidth, float worldDepth)
        {
            _terrain = terrain;
            _waterWorldY = waterWorldY;
            _worldWidth = worldWidth;
            _worldDepth = worldDepth;
            _maxTerrainHeight = ComputeMaxTerrainHeight(terrain);
        }

        public void ClearObstacles() => _obstacles.Clear();

        public void AddObstacle(in PhysicsObstacle obstacle) => _obstacles.Add(obstacle);

        static float ComputeMaxTerrainHeight(HeightfieldGrid terrain)
        {
            if (terrain == null)
                return LevelGeometry.GroundTopY + 1f;

            float maxY = LevelGeometry.GroundTopY;
            for (int gy = 0; gy < terrain.DepthCells; gy++)
            {
                for (int gx = 0; gx < terrain.WidthCells; gx++)
                {
                    if (!terrain.IsGroundAt(gx, gy))
                        continue;
                    float y = terrain.SurfaceWorldY(gx, gy);
                    if (y > maxY)
                        maxY = y;
                }
            }
            return maxY + 2f;
        }

        // ------------------------------------------------------------------
        // 3D 射线求交（指针拾取 / 直线武器指示）
        // ------------------------------------------------------------------

        /// <summary>
        /// 3D 射线与高度场格柱（顶面 + 崖面）+ 障碍盒 + 水面求交，返回最近前向命中。
        /// 解决「先投 y=0 导致指高台穿到台后」的问题。
        /// </summary>
        public bool Raycast(
            Vector3 origin, Vector3 direction, float maxDistance,
            out Vector3 hitPoint, out Vector3 hitNormal,
            out bool hitWater, int ignoreObstacleId = int.MinValue)
        {
            hitPoint = Vector3.zero;
            hitNormal = Vector3.up;
            hitWater = false;

            float len = direction.magnitude;
            if (len < 1e-6f || maxDistance <= 0f)
                return false;

            Vector3 dir = direction / len;
            float bestDist = maxDistance;
            bool hasHit = false;

            // 1) 障碍盒求交（单位 / 箱体 / 火药桶）
            for (int i = 0; i < _obstacles.Count; i++)
            {
                PhysicsObstacle obs = _obstacles[i];
                if (obs.Id == ignoreObstacleId)
                    continue;
                if (IntersectRayBox(origin, dir, obs.Min, obs.Max, bestDist, out float dist, out Vector3 n))
                {
                    bestDist = dist;
                    hitPoint = origin + dir * dist;
                    hitNormal = n;
                    hitWater = false;
                    hasHit = true;
                }
            }

            // 2) 无高度场时退回 y = GroundTopY 平面
            if (_terrain == null)
            {
                if (IntersectHorizontalPlane(origin, dir, LevelGeometry.GroundTopY, 0f, bestDist, out float flatDist))
                {
                    hitPoint = origin + dir * flatDist;
                    hitNormal = Vector3.up;
                    hitWater = false;
                    return true;
                }
                return hasHit;
            }

            // 3) 高度场 3D DDA 网格遍历（只访问射线经过的格柱，顺序即从近到远）
            float cellSize = LevelGeometry.SampleCellSize;
            float gridMaxX = _terrain.WidthCells * cellSize;
            float gridMaxZ = _terrain.DepthCells * cellSize;
            float minY = Mathf.Min(_waterWorldY, HeightfieldGrid.WaterVoidY) - ColumnBottomOffset;
            float maxY = Mathf.Max(_maxTerrainHeight, _waterWorldY + 1f);

            if (IntersectRayBoxInterval(
                origin, dir,
                new Vector3(0f, minY, 0f),
                new Vector3(gridMaxX, maxY, gridMaxZ),
                out float tStart, out float tEnd))
            {
                tStart = Mathf.Max(0f, tStart);
                tEnd = Mathf.Min(bestDist, tEnd);
                if (tEnd >= tStart)
                {
                    if (TraverseHeightfieldRay(
                        origin, dir, tStart, tEnd, cellSize, minY,
                        out float terrainDist, out Vector3 terrainNormal, out bool terrainWater))
                    {
                        bestDist = terrainDist;
                        hitPoint = origin + dir * terrainDist;
                        hitNormal = terrainNormal;
                        hitWater = terrainWater;
                        hasHit = true;
                    }
                }
            }

            // 4) 若射线越过网格边缘打在场外海域（且此前没有任何岛面/障碍阻挡），兜底返回海平面交点
            if (!hasHit && IntersectHorizontalPlane(origin, dir, _waterWorldY, 0f, bestDist, out float waterDist))
            {
                hitPoint = origin + dir * waterDist;
                hitNormal = Vector3.up;
                hitWater = true;
                hasHit = true;
            }

            return hasHit;
        }

        bool TraverseHeightfieldRay(
            Vector3 origin, Vector3 dir, float tStart, float tEnd,
            float cellSize, float colBottom,
            out float hitDist, out Vector3 hitNormal, out bool isWater)
        {
            hitDist = 0f;
            hitNormal = Vector3.up;
            isWater = false;

            // 前推微步确保落在网格内部
            float probeT = Mathf.Min(tEnd, tStart + 1e-4f);
            Vector3 startPos = origin + dir * probeT;
            int gx = Mathf.Clamp(Mathf.FloorToInt(startPos.x / cellSize), 0, _terrain.WidthCells - 1);
            int gy = Mathf.Clamp(Mathf.FloorToInt(startPos.z / cellSize), 0, _terrain.DepthCells - 1);

            int stepX = dir.x > 1e-7f ? 1 : (dir.x < -1e-7f ? -1 : 0);
            int stepY = dir.z > 1e-7f ? 1 : (dir.z < -1e-7f ? -1 : 0);

            float tDeltaX = stepX != 0 ? cellSize / Mathf.Abs(dir.x) : float.PositiveInfinity;
            float tDeltaY = stepY != 0 ? cellSize / Mathf.Abs(dir.z) : float.PositiveInfinity;

            float nextBoundaryX = (gx + (stepX > 0 ? 1 : 0)) * cellSize;
            float nextBoundaryZ = (gy + (stepY > 0 ? 1 : 0)) * cellSize;

            float tMaxX = stepX != 0 ? (nextBoundaryX - origin.x) / dir.x : float.PositiveInfinity;
            float tMaxY = stepY != 0 ? (nextBoundaryZ - origin.z) / dir.z : float.PositiveInfinity;

            float currentT = tStart;
            int maxVisits = _terrain.WidthCells + _terrain.DepthCells + 4;

            for (int iter = 0; iter < maxVisits && currentT <= tEnd; iter++)
            {
                float exitT = Mathf.Min(tEnd, Mathf.Min(tMaxX, tMaxY));

                if (_terrain.IsGroundAt(gx, gy))
                {
                    float topY = _terrain.SurfaceWorldY(gx, gy);
                    Vector3 bMin = new Vector3(gx * cellSize, colBottom, gy * cellSize);
                    Vector3 bMax = new Vector3((gx + 1) * cellSize, topY, (gy + 1) * cellSize);
                    if (IntersectRayBox(origin, dir, bMin, bMax, exitT + 1e-4f, out float boxDist, out Vector3 boxNormal))
                    {
                        if (boxDist >= tStart - 1e-4f)
                        {
                            hitDist = Mathf.Max(tStart, boxDist);
                            hitNormal = boxNormal;
                            isWater = false;
                            return true;
                        }
                    }
                }
                else
                {
                    // 水道格：检测射线在当前格跨度内是否穿过水面
                    if (IntersectHorizontalPlane(origin, dir, _waterWorldY, currentT - 1e-4f, exitT + 1e-4f, out float wDist))
                    {
                        hitDist = Mathf.Max(tStart, wDist);
                        hitNormal = Vector3.up;
                        isWater = true;
                        return true;
                    }
                }

                if (tMaxX < tMaxY)
                {
                    currentT = tMaxX;
                    tMaxX += tDeltaX;
                    gx += stepX;
                }
                else
                {
                    currentT = tMaxY;
                    tMaxY += tDeltaY;
                    gy += stepY;
                }

                if (gx < 0 || gx >= _terrain.WidthCells || gy < 0 || gy >= _terrain.DepthCells)
                    break;
            }

            return false;
        }

        // ------------------------------------------------------------------
        // 连续扫掠与确定性步进（预览 / 实弹 / 未来 AI 共享）
        // ------------------------------------------------------------------

        /// <summary>
        /// 按半尺寸 <paramref name="halfExtents"/> 对位移线段 <c>p0 → p1</c> 做 Minkowski 扫掠，
        /// 返回最早的地形 / 障碍 / 落水 / 出界命中。
        /// </summary>
        public bool SweepStep(
            Vector3 p0, Vector3 p1, Vector3 halfExtents, int ignoreObstacleId, out BallisticHit hit)
        {
            hit = BallisticHit.None;
            Vector3 delta = p1 - p0;
            float bestT = 2f;

            // 1) 动态与常驻障碍物（排除投掷者自身）
            for (int i = 0; i < _obstacles.Count; i++)
            {
                PhysicsObstacle obs = _obstacles[i];
                if (obs.Id == ignoreObstacleId)
                    continue;
                Vector3 expMin = obs.Min - halfExtents;
                Vector3 expMax = obs.Max + halfExtents;
                if (IntersectSegmentBox(p0, delta, expMin, expMax, bestT, out float tObs, out Vector3 nObs))
                {
                    bestT = tObs;
                    Vector3 center = p0 + delta * tObs;
                    Vector3 surface = center - Vector3.Scale(nObs, halfExtents);
                    hit = new BallisticHit(BallisticHitKind.Obstacle, tObs, center, surface, nObs, obs.Id);
                }
            }

            // 2) 高度场格柱（支持平坦兜底与悬浮平台/崖壁）
            if (_terrain == null)
            {
                float groundContactY = LevelGeometry.GroundTopY + halfExtents.y;
                if (p0.y >= groundContactY - 1e-4f && p1.y <= groundContactY)
                {
                    float span = p0.y - p1.y;
                    float tFlat = span > 1e-6f ? Mathf.Clamp01((p0.y - groundContactY) / span) : 0f;
                    if (tFlat < bestT)
                    {
                        bestT = tFlat;
                        Vector3 center = p0 + delta * tFlat;
                        Vector3 surface = new Vector3(center.x, LevelGeometry.GroundTopY, center.z);
                        hit = new BallisticHit(BallisticHitKind.Floor, tFlat, center, surface, Vector3.up);
                    }
                }
            }
            else
            {
                float cellSize = LevelGeometry.SampleCellSize;
                float minX = Mathf.Min(p0.x, p1.x) - halfExtents.x;
                float maxX = Mathf.Max(p0.x, p1.x) + halfExtents.x;
                float minZ = Mathf.Min(p0.z, p1.z) - halfExtents.z;
                float maxZ = Mathf.Max(p0.z, p1.z) + halfExtents.z;

                int gxMin = Mathf.Max(0, Mathf.FloorToInt(minX / cellSize));
                int gxMax = Mathf.Min(_terrain.WidthCells - 1, Mathf.FloorToInt(maxX / cellSize));
                int gyMin = Mathf.Max(0, Mathf.FloorToInt(minZ / cellSize));
                int gyMax = Mathf.Min(_terrain.DepthCells - 1, Mathf.FloorToInt(maxZ / cellSize));

                float colBottom = Mathf.Min(_waterWorldY, HeightfieldGrid.WaterVoidY) - ColumnBottomOffset;

                for (int gy = gyMin; gy <= gyMax; gy++)
                {
                    for (int gx = gxMin; gx <= gxMax; gx++)
                    {
                        if (!_terrain.IsGroundAt(gx, gy))
                            continue;

                        float colTop = _terrain.SurfaceWorldY(gx, gy);
                        Vector3 expMin = new Vector3(gx * cellSize - halfExtents.x, colBottom - halfExtents.y, gy * cellSize - halfExtents.z);
                        Vector3 expMax = new Vector3((gx + 1) * cellSize + halfExtents.x, colTop + halfExtents.y, (gy + 1) * cellSize + halfExtents.z);

                        if (IntersectSegmentBox(p0, delta, expMin, expMax, bestT, out float tCol, out Vector3 nCol))
                        {
                            // 防接缝卡顿：物体脚底高于该格顶面（只差极小误差），忽略来自水平方向的相邻格侧壁夹撞
                            if (Mathf.Abs(nCol.y) < 0.5f && p0.y >= colTop + halfExtents.y - HorizontalSeamEpsilon)
                                continue;

                            bestT = tCol;
                            Vector3 center = p0 + delta * tCol;
                            Vector3 surface = center - Vector3.Scale(nCol, halfExtents);
                            BallisticHitKind kind = nCol.y >= 0.5f
                                ? BallisticHitKind.Floor
                                : (nCol.y <= -0.5f ? BallisticHitKind.Ceiling : BallisticHitKind.Wall);
                            hit = new BallisticHit(kind, tCol, center, surface, nCol);
                        }
                    }
                }
            }

            // 3) 落水检测（若未在更早时刻撞到实体，则判是否穿入水面）
            float waterThreshold = _waterWorldY;
            if (p0.y > waterThreshold && p1.y <= waterThreshold)
            {
                float span = p0.y - p1.y;
                float tWater = span > 1e-6f ? Mathf.Clamp01((p0.y - waterThreshold) / span) : 0f;
                if (tWater < bestT)
                {
                    bestT = tWater;
                    Vector3 center = p0 + delta * tWater;
                    hit = new BallisticHit(BallisticHitKind.Water, tWater, center, center, Vector3.up);
                }
            }
            else if (p1.y <= waterThreshold && bestT > 1f)
            {
                hit = new BallisticHit(BallisticHitKind.Water, 0f, p0, p0, Vector3.up);
                return true;
            }

            // 4) 出界检测（WorldWidth / WorldDepth 仅在配置有效时检查）
            if (_worldWidth > 0f && _worldDepth > 0f && bestT > 1f)
            {
                if (p1.x < -DefaultOutOfMapMargin || p1.x > _worldWidth + DefaultOutOfMapMargin
                    || p1.z < -DefaultOutOfMapMargin || p1.z > _worldDepth + DefaultOutOfMapMargin)
                {
                    hit = new BallisticHit(BallisticHitKind.OutOfBounds, 1f, p1, p1, Vector3.up);
                    return true;
                }
            }

            return hit.Kind != BallisticHitKind.None;
        }

        /// <summary>
        /// 统一物理单步（半隐式欧拉 + 碰撞响应）：
        /// <paramref name="stopOnContact"/> 为 true 时命中实体即停止；为 false 时按
        /// <paramref name="friction"/> / <paramref name="bounce"/> 弹跳滑行（最多 2 次子碰撞）。
        /// </summary>
        public bool SimulateStep(
            ref Vector3 position,
            ref Vector3 velocity,
            Vector3 halfExtents,
            float gravityY,
            float dt,
            int ignoreObstacleId,
            bool stopOnContact,
            float friction,
            float bounce,
            out BallisticHit primaryHit)
        {
            primaryHit = BallisticHit.None;
            if (dt <= 0f)
                return false;

            velocity.y += gravityY * dt;

            float remaining = 1f;
            bool hadHit = false;

            for (int sub = 0; sub < 2; sub++)
            {
                Vector3 next = position + velocity * (dt * remaining);
                if (!SweepStep(position, next, halfExtents, ignoreObstacleId, out BallisticHit hit))
                {
                    position = next;
                    return hadHit;
                }

                if (!hadHit)
                {
                    primaryHit = hit;
                    hadHit = true;
                }

                if (hit.Kind == BallisticHitKind.Water || hit.Kind == BallisticHitKind.OutOfBounds)
                {
                    position = hit.Point;
                    velocity = Vector3.zero;
                    return true;
                }

                // 将位置停在离表面极薄的安全隙，防下一步数值粘连穿透
                position = hit.Point + hit.Normal * SurfaceSkinOffset;

                if (stopOnContact)
                    return true;

                // 弹跳与摩擦（使用既有 ProjectileContactRules 口径）
                if (hit.Kind == BallisticHitKind.Floor)
                {
                    velocity = ProjectileContactRules.IntegrateGroundVelocity(velocity, friction, bounce);
                    // 若垂向微弹跳低于噪音门限则吸在地面（避免无休止微震）
                    if (Mathf.Abs(velocity.y) < 0.4f)
                        velocity.y = 0f;
                }
                else if (hit.Kind == BallisticHitKind.Wall || hit.Kind == BallisticHitKind.Ceiling
                    || hit.Kind == BallisticHitKind.Obstacle)
                {
                    // 仅对指向障碍内侧的速度分量反弹
                    float into = Vector3.Dot(velocity, hit.Normal);
                    if (into < 0f)
                    {
                        if (Mathf.Abs(hit.Normal.y) > 0.5f)
                            velocity.y *= -Mathf.Clamp01(bounce);
                        else
                            velocity = Vector3.Reflect(velocity, hit.Normal) * Ballistics.WallBounceScale;
                    }
                }

                remaining *= Mathf.Clamp01(1f - hit.TimeFraction);
                if (remaining < 1e-3f || velocity.sqrMagnitude < 1e-5f)
                    break;
            }

            return hadHit;
        }

        // ------------------------------------------------------------------
        // 纯几何求交原语（AABB / 水平面）
        // ------------------------------------------------------------------

        static bool IntersectHorizontalPlane(
            Vector3 origin, Vector3 dir, float planeY, float minT, float maxT, out float t)
        {
            t = 0f;
            if (Mathf.Abs(dir.y) < 1e-6f)
                return false;
            float hitT = (planeY - origin.y) / dir.y;
            if (hitT < minT || hitT > maxT)
                return false;
            t = hitT;
            return true;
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

            // X
            if (!Slab(origin.x, dir.x, min.x, max.x, Vector3.right, ref tMin, ref tMax, ref hitNormal))
                return false;
            // Y
            if (!Slab(origin.y, dir.y, min.y, max.y, Vector3.up, ref tMin, ref tMax, ref hitNormal))
                return false;
            // Z
            if (!Slab(origin.z, dir.z, min.z, max.z, Vector3.forward, ref tMin, ref tMax, ref hitNormal))
                return false;

            hitDist = tMin;
            normal = hitNormal;
            return true;
        }

        static bool IntersectRayBoxInterval(
            Vector3 origin, Vector3 dir, Vector3 min, Vector3 max,
            out float tStart, out float tEnd)
        {
            tStart = float.NegativeInfinity;
            tEnd = float.PositiveInfinity;
            Vector3 dummy = Vector3.up;

            if (!Slab(origin.x, dir.x, min.x, max.x, Vector3.right, ref tStart, ref tEnd, ref dummy))
                return false;
            if (!Slab(origin.y, dir.y, min.y, max.y, Vector3.up, ref tStart, ref tEnd, ref dummy))
                return false;
            if (!Slab(origin.z, dir.z, min.z, max.z, Vector3.forward, ref tStart, ref tEnd, ref dummy))
                return false;

            return tEnd >= 0f;
        }

        static bool IntersectSegmentBox(
            Vector3 p0, Vector3 delta, Vector3 min, Vector3 max,
            float bestT, out float hitT, out Vector3 normal)
        {
            hitT = 0f;
            normal = Vector3.up;

            // 起点已经微嵌或贴靠在盒子边界时的兜底：只有速度朝向内侧时才判定碰撞，
            // 否则（例如单位从地面向上起跳）允许顺利离开支撑面。
            if (p0.x >= min.x && p0.x <= max.x && p0.y >= min.y && p0.y <= max.y && p0.z >= min.z && p0.z <= max.z)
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
