using UnityEngine;

namespace CheckersBrawl.Battle
{
    public static class BoardFieldRules
    {
        public const float SameShelfHeight = .78f;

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
