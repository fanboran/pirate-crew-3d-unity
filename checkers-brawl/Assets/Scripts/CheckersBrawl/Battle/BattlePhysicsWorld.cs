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
        /// <summary>原生地形碰撞器身份；非原生地形或无碰撞器时为 0。</summary>
        public readonly int TerrainColliderId;

        public BallisticHit(
            BallisticHitKind kind, float timeFraction, Vector3 point, Vector3 surfacePoint,
            Vector3 normal, int obstacleId = int.MinValue, int terrainColliderId = 0)
        {
            Kind = kind;
            TimeFraction = timeFraction;
            Point = point;
            SurfacePoint = surfacePoint;
            Normal = normal;
            ObstacleId = obstacleId;
            TerrainColliderId = terrainColliderId;
        }

        public static BallisticHit None => new BallisticHit(
            BallisticHitKind.None, 1f, Vector3.zero, Vector3.zero, Vector3.up);
    }

    /// <summary>
    /// 物理规则层：障碍盒、水面与出界由本类统一处理；地形碰撞查询全部委托给
    /// <see cref="ITerrainCollision"/>（运行时 = 场景平台模型上的 MeshCollider / PhysX，
    /// 测试 = 纯 C# 盒体地形），不再有任何栅格高度场。
    ///
    /// 预览、实弹、角色步进、指针拾取全部共用本类同一套查询入口，保证「预览 = 实弹」。
    /// </summary>
    public sealed class BattlePhysicsWorld
    {
        internal const float SurfaceSkinOffset = 0.002f;
        const float DefaultOutOfMapMargin = 4f;

        readonly List<PhysicsObstacle> _obstacles = new List<PhysicsObstacle>(32);

        ITerrainCollision _terrain;
        float _waterWorldY = LevelGeometry.WaterSurfaceY;
        float _worldWidth;
        float _worldDepth;

        public ITerrainCollision TerrainCollision => _terrain;
        public float WaterWorldY => _waterWorldY;
        /// <summary>淘汰平面是否有真实水面。只用于反馈，不改变碰撞或出局判定。</summary>
        public bool HasExitWater { get; private set; }
        public float WorldWidth => _worldWidth;
        public float WorldDepth => _worldDepth;
        public IReadOnlyList<PhysicsObstacle> Obstacles => _obstacles;

        /// <summary>装配地形碰撞与水位/世界边界；terrain 可空（退化为 y = GroundTopY 的平坦地面）。</summary>
        public void Configure(
            ITerrainCollision terrain, float waterWorldY, float worldWidth, float worldDepth, bool hasExitWater = false)
        {
            HasExitWater = hasExitWater;
            _terrain = terrain;
            _waterWorldY = waterWorldY;
            _worldWidth = worldWidth;
            _worldDepth = worldDepth;
        }

        public void ClearObstacles() => _obstacles.Clear();

        public void AddObstacle(in PhysicsObstacle obstacle) => _obstacles.Add(obstacle);

        /// <summary>
        /// 采样 (x,z) 处地形表面高度。没有地形命中时为水面/虚空（isWater = isVoid = true）。
        /// </summary>
        public float SampleSurfaceY(float worldX, float worldZ, out bool isWater, out bool isVoid)
        {
            isWater = false;
            isVoid = false;
            if (_terrain == null)
            {
                isVoid = true;
                return _waterWorldY;
            }

            float fromY = Mathf.Max(_terrain.MaxHeight, _waterWorldY) + 10f;
            if (!_terrain.SampleTopY(worldX, worldZ, fromY, out float top))
            {
                isWater = true;
                isVoid = true;
                return _waterWorldY;
            }

            if (top <= _waterWorldY + 0.02f)
                isWater = true;
            return top;
        }

        // ------------------------------------------------------------------
        // 3D 射线求交（指针拾取 / 直线武器指示）
        // ------------------------------------------------------------------

        /// <summary>
        /// 3D 射线与地形碰撞（场景平台模型）、障碍盒、水面求交，返回最近前向命中。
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

            // 2) 地形碰撞（真实平台模型 / 盒体地形 / 无地形时的基础平面）
            if (_terrain != null)
            {
                if (_terrain.Raycast(origin, dir, bestDist, out BallisticHit th))
                {
                    float dist = Vector3.Distance(origin, th.Point);
                    if (dist <= bestDist + 1e-4f)
                    {
                        bestDist = dist;
                        hitPoint = th.Point;
                        hitNormal = th.Normal;
                        hitWater = false;
                        hasHit = true;
                    }
                }
            }
            else if (IntersectHorizontalPlane(origin, dir, LevelGeometry.GroundTopY, 0f, bestDist, out float flatDist))
            {
                bestDist = flatDist;
                hitPoint = origin + dir * flatDist;
                hitNormal = Vector3.up;
                hitWater = false;
                hasHit = true;
            }

            // 3) 水面：比任何实体命中更近时，按落水点处理
            if (IntersectHorizontalPlane(origin, dir, _waterWorldY, 0f, maxDistance, out float waterDist)
                && (!hasHit || waterDist < bestDist))
            {
                hitPoint = origin + dir * waterDist;
                hitNormal = Vector3.up;
                hitWater = true;
                return true;
            }

            return hasHit;
        }

        // ------------------------------------------------------------------
        // 连续扫掠与确定性步进（预览 / 实弹 / AI 共享）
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

            // 2) 地形碰撞（真实平台模型扫掠；无地形时退化为 y = GroundTopY 平面）
            if (_terrain != null)
            {
                if (_terrain.BoxCast(p0, p1, halfExtents, out BallisticHit th) && th.TimeFraction < bestT)
                {
                    bestT = th.TimeFraction;
                    hit = th;
                }
            }
            else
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

                // 法向只反转一次。旧二维系数 -0.4 已经包含反向，不能再乘给
                // 整个 Reflect 结果，否则物件会被送回墙内，连下落速度也会翻向。
                float incomingY = -velocity.y;
                bool supported = hit.Kind == BallisticHitKind.Floor;
                if (supported)
                    velocity = ProjectileContactRules.IntegrateGroundVelocity(velocity, friction, bounce);
                else if (hit.Kind == BallisticHitKind.Wall || hit.Kind == BallisticHitKind.Ceiling
                    || hit.Kind == BallisticHitKind.Obstacle)
                {
                    float into = Vector3.Dot(velocity, hit.Normal);
                    if (into < 0f)
                    {
                        if (Mathf.Abs(hit.Normal.y) > 0.5f)
                        {
                            velocity.y *= -Mathf.Clamp01(bounce);
                            supported = hit.Normal.y > 0.5f;
                        }
                        else
                            velocity += (Ballistics.WallBounceScale - 1f) * Vector3.Project(velocity, hit.Normal);
                    }
                }

                if (supported)
                    velocity.y = LimitSupportRebound(incomingY, velocity.y, gravityY, dt,
                        remaining * Mathf.Clamp01(1f - hit.TimeFraction));

                remaining *= Mathf.Clamp01(1f - hit.TimeFraction);
                if (remaining < 1e-3f || velocity.sqrMagnitude < 1e-5f)
                    break;
            }

            return hadHit;
        }

        // 自由步进先扣重力再位移，半步居中后的 (v - g·dt/2)² + 2g·高度 为离散守恒量（g 取正）。
        // 若很早就撞上支撑，整步重力先加给入射，剩余时间却按完整弹速继续上升，能反复补回
        // 碰撞损失。例：25Hz、弹性 .8，竖速 3.2→2→.8→-.4→-1.6→-2.8→3.2 循环。
        // 用实弹的回弹率 e 限制保留能量（比理想 e² 宽松），不额外损耗正常的大跳。
        static float LimitSupportRebound(float incoming, float rebound, float gravityY, float dt, float leftover)
        {
            float step = -gravityY * dt;
            if (Mathf.Abs(rebound) < .4f || (rebound > 0f && rebound <= step)) return 0f;
            if (step <= 0f || incoming <= 0f || rebound <= 0f || rebound >= incoming) return rebound;

            float before = incoming - .5f * step;
            float after = rebound - .5f * step;
            // 接触前到地距离 = incoming·dt·(1-leftover)，之后还要计入安全隙和余下步长。
            float budget = (rebound / incoming) * (before * before + 2f * step * incoming * (1f - leftover))
                + 2f * gravityY * SurfaceSkinOffset;
            if (after * after + 2f * step * rebound * leftover <= budget) return rebound;

            // 解剩余位移和速度共同满足上界的正根。下步不能再上升的微弹按现有贴地规则处理。
            float radicand = budget - step * step * leftover * (1f - leftover);
            float adjusted = Mathf.Sqrt(Mathf.Max(0f, radicand)) + step * (.5f - leftover);
            return adjusted > step && adjusted >= .4f ? Mathf.Min(rebound, adjusted) : 0f;
        }

        // ------------------------------------------------------------------
        // 纯几何求交原语（障碍盒 / 水平面）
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
