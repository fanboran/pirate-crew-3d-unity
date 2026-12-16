using CheckersBrawl.Data;
using UnityEngine;

namespace CheckersBrawl.Battle
{
    public struct PlaceParams
    {
        public Vector3 TargetPosition;
        public PlaceParams(Vector3 targetPosition) => TargetPosition = targetPosition;
    }

    /// <summary>放置物必须从其真实地形底面承重，不允许叠棋、叠箱、跨空缝或隔层吸附。</summary>
    public static class PlaceModuleRules
    {
        public const float PlaceholderSpawnDistance = 2f;
        public const float PlaceholderCubeSize = 0.5f; // 直线发射调试产物尺寸。
        public const float Reach = 8f;
        public const float MaxElevation = 3.5f;
        const float SeatTolerance = .14f;
        const float HeightProbe = .24f;
        const float GroundSkin = .016f;
        const float OccupantGap = .075f;

        public static bool Supports(WeaponId id) => id == WeaponId.WoodenCrate || id == WeaponId.GunpowderBarrel;

        public static int GroupSize(WeaponId id) => Supports(id) && WeaponCatalog.TryGet(id, out var stats)
            ? Mathf.Max(1, stats.PlaceableCount) : 0;

        public static Vector3 HalfExtents(WeaponId id) => id == WeaponId.WoodenCrate
            ? new Vector3(.62f, .55f, .62f) : new Vector3(.44f, .48f, .44f);

        public static PlaceParams Initial(Vector3 unitPivotPosition, float yawDegrees)
        {
            float yaw = yawDegrees * Mathf.Deg2Rad;
            var direction = new Vector3(Mathf.Sin(yaw), 0f, Mathf.Cos(yaw));
            return new PlaceParams(unitPivotPosition + direction * PlaceholderSpawnDistance);
        }

        public static bool Overlaps(Vector3 a, Vector3 aHalf, Vector3 b, Vector3 bHalf, float gap = 0f)
        {
            Vector3 delta = a - b;
            Vector3 threshold = aHalf + bHalf + Vector3.one * gap;
            return Mathf.Abs(delta.x) < threshold.x && Mathf.Abs(delta.y) < threshold.y
                && Mathf.Abs(delta.z) < threshold.z;
        }

        /// <summary>由玩家实际点中的地面高度出发，检查九点支撑及全部确定性障碍。</summary>
        public static bool TrySite(BattlePhysicsWorld world, WeaponId id, Vector3 actorFloor,
            Vector3 selectedFloor, out Vector3 center)
        {
            center = default;
            if (world == null || world.TerrainCollision == null || !Supports(id)) return false;
            Vector3 delta = selectedFloor - actorFloor;
            if (delta.x * delta.x + delta.z * delta.z > Reach * Reach || Mathf.Abs(delta.y) > MaxElevation)
                return false;

            Vector3 half = HalfExtents(id);
            if (selectedFloor.x < half.x || selectedFloor.x > world.WorldWidth - half.x
                || selectedFloor.z < half.z || selectedFloor.z > world.WorldDepth - half.z
                || selectedFloor.y <= world.WaterWorldY + .08f)
                return false;

            float lo = float.PositiveInfinity, hi = float.NegativeInfinity;
            for (int x = -1; x <= 1; x++)
                for (int z = -1; z <= 1; z++)
                {
                    Vector3 from = selectedFloor + new Vector3(x * half.x * .92f, HeightProbe, z * half.z * .92f);
                    if (!world.TerrainCollision.Raycast(from, Vector3.down, HeightProbe * 2f, out var hit)
                        || hit.Kind != BallisticHitKind.Floor || hit.Normal.y < .8f
                        || hit.Point.y < world.WaterWorldY + .08f)
                        return false;
                    lo = Mathf.Min(lo, hit.Point.y);
                    hi = Mathf.Max(hi, hit.Point.y);
                }
            if (hi - lo > SeatTolerance) return false;

            center = new Vector3(selectedFloor.x, hi + half.y + GroundSkin, selectedFloor.z);
            foreach (var obstacle in world.Obstacles)
            {
                Vector3 obsCenter = (obstacle.Min + obstacle.Max) * .5f;
                Vector3 obsHalf = (obstacle.Max - obstacle.Min) * .5f;
                if (Overlaps(center, half, obsCenter, obsHalf, OccupantGap)) return false;
            }
            return true;
        }
    }
}
