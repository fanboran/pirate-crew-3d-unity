using System.Collections.Generic;
using UnityEngine;

namespace CheckersBrawl.Battle
{
    public static class BoardFieldRules
    {
        public const float SameShelfHeight = .78f;
        public const float DyeStep = .16f;
        public const int DyeContactDamage = 7;
        public const float DyeHalfWidth = .34f;
        public const int DyeStepsPerArm = 24;
        const float DyeFloorStep = .22f;

        public static Vector3 DyeSplitAxis(Vector3 launch)
        {
            Vector3 flat = new Vector3(launch.x, 0f, launch.z);
            return flat.sqrMagnitude < .01f ? Vector3.right : Vector3.Cross(Vector3.up, flat).normalized;
        }

        // 预览和结算都由真实首触决定；打中角色时从其脚下开始，而非空中的盒碰撞点。
        internal static bool TryDyeContact(BattleController battle, in BallisticHit hit,
            out CrewBase direct, out Vector3 floor)
        {
            direct = null;
            floor = default;
            if (battle == null) return false;
            Vector3 point = hit.SurfacePoint;
            if (hit.Kind == BallisticHitKind.Obstacle && hit.ObstacleId >= 0)
            {
                var pawns = battle.AllCrews;
                for (int i = 0; i < pawns.Count; i++)
                {
                    var pawn = pawns[i];
                    if (pawn == null || !pawn.Alive || pawn.CrewId != hit.ObstacleId) continue;
                    direct = pawn;
                    point = pawn.PhysicsCenter - Vector3.up * pawn.WorldHalfExtents.y;
                    break;
                }
            }
            return (direct != null || hit.Kind == BallisticHitKind.Floor)
                && TryFloorNear(battle.PhysicsWorld, point, .24f, out floor);
        }

        public static bool SameShelfNearby(Vector3 feet, Vector3 at, float radius)
        {
            Vector3 d = feet - at;
            return Mathf.Abs(d.y) <= SameShelfHeight && d.x * d.x + d.z * d.z <= radius * radius;
        }

        public static bool TryFloorNear(BattlePhysicsWorld world, Vector3 from, float step, out Vector3 floor)
        {
            floor = default;
            if (world?.TerrainCollision == null || step <= 0f
                || !world.TerrainCollision.Raycast(from + Vector3.up * step, Vector3.down, step * 2f, out var hit)
                || hit.Kind != BallisticHitKind.Floor || hit.Normal.y < .65f
                || hit.Point.y <= world.WaterWorldY + .05f)
                return false;
            floor = hit.Point;
            return true;
        }

        /// <summary>每一步只延续上一段真实可达的地面；断崖、水面或高墙开口即终止。</summary>
        public static void TraceDyeArm(BattlePhysicsWorld world, Vector3 seat, Vector3 direction, List<Vector3> result)
        {
            result.Clear();
            if (!TryFloorNear(world, seat, DyeFloorStep, out var floor)) return;
            result.Add(floor);
            direction.y = 0f;
            if (direction.sqrMagnitude < .01f) return;
            direction.Normalize();
            for (int i = 1; i <= DyeStepsPerArm; i++)
            {
                var target = floor + direction * DyeStep;
                if (!TryFloorNear(world, target, DyeFloorStep, out floor)) break;
                result.Add(floor);
            }
        }

        public static bool FeetOnDye(Vector3 feet, IReadOnlyList<Vector3> arm, int paintedPoints)
        {
            int n = Mathf.Min(arm.Count, paintedPoints);
            if (n == 0) return false;
            for (int i = 0; i < n; i++)
            {
                Vector3 a = arm[i], b = i + 1 < n ? arm[i + 1] : a;
                Vector3 ab = b - a, d = feet - a;
                float length = ab.x * ab.x + ab.z * ab.z;
                float t = length < 1e-6f ? 0f : Mathf.Clamp01((d.x * ab.x + d.z * ab.z) / length);
                Vector3 sample = a + ab * t;
                Vector3 off = feet - sample;
                if (Mathf.Abs(off.y) <= .36f && off.x * off.x + off.z * off.z <= DyeHalfWidth * DyeHalfWidth)
                    return true;
            }
            return false;
        }

        /// <summary>短距离、有可读向上的彩色拨开效果，不继承直爆的伤害和长抛物线。</summary>
        public static Vector3 GlowWaveDelta(Vector3 feet, Vector3 center, float radius, int crewId)
        {
            if (radius <= 0f || !SameShelfNearby(feet, center, radius)) return Vector3.zero;
            Vector3 delta = feet - center;
            delta.y = 0f;
            float distance = delta.magnitude;
            Vector3 away = distance > .02f ? delta / distance : crewId % 2 == 0 ? Vector3.right : Vector3.left;
            float t = Mathf.Clamp01(distance / radius);
            return away * Mathf.Lerp(5.4f, 2.6f, t) + Vector3.up * Mathf.Lerp(3.1f, 1.9f, t);
        }
    }
}
