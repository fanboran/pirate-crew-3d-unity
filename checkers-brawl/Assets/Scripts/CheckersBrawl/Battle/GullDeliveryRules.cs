using UnityEngine;

namespace CheckersBrawl.Battle
{
    public readonly struct GullPass
    {
        public readonly Vector3 Start, Direction;
        public readonly float Length;
        internal GullPass(Vector3 start, Vector3 direction, float length)
        { Start = start; Direction = direction; Length = length; }
        public Vector3 At(float meters) => Start + Direction * Mathf.Clamp(meters, 0f, Length);
    }

    public static class GullDeliveryRules
    {
        public const float FlightRange = 21f;
        public const float FlightSpeed = 8.2f;
        public const float MinPath = 6f;
        public const float StartCue = .27f;
        public const float DropPause = .25f;
        public const float ParcelRadius = .24f;
        public const float PulseRadius = 1.85f;
        public const int Damage = 16;

        public static bool TryBuild(BattlePhysicsWorld world, Vector3 owner, Vector3 click, out GullPass pass)
        {
            pass = default;
            if (world?.TerrainCollision == null || !Finite(owner) || !Finite(click) || click.x < 0f ||
                click.z < 0f || click.x > world.WorldWidth || click.z > world.WorldDepth) return false;
            Vector3 heading = click - owner;
            heading.y = 0f;
            float wanted = heading.magnitude;
            if (wanted < 3f || wanted > FlightRange) return false;
            heading /= wanted;
            float top = world.SampleSurfaceY(click.x, click.z, out bool wet, out bool empty);
            if (wet || empty) top = world.WaterWorldY;
            // Setting a high entry does not let the bird fly through roofs later in the line.
            float flightY = Mathf.Clamp(top + 3.95f,
                Mathf.Max(world.WaterWorldY + 3.4f, owner.y + 3.15f),
                Mathf.Max(world.WaterWorldY + 8f, owner.y + 5.8f));
            Vector3 center = new Vector3(owner.x, flightY, owner.z) + heading * .8f;
            float close = Mathf.Max(MinPath, Mathf.Min(FlightRange, wanted + 2.8f));
            float edgeX = heading.x > .001f ? (world.WorldWidth - center.x) / heading.x :
                heading.x < -.001f ? -center.x / heading.x : float.PositiveInfinity;
            float edgeZ = heading.z > .001f ? (world.WorldDepth - center.z) / heading.z :
                heading.z < -.001f ? -center.z / heading.z : float.PositiveInfinity;
            close = Mathf.Min(close, Mathf.Min(edgeX, edgeZ));
            if (close < MinPath) return false;

            // A small real wing/body box samples terrain only. Chess pieces on a balcony do not block the bird.
            Vector3 half = new Vector3(.62f, .26f, .62f);
            if (ClearanceBlocked(world, center, half)) return false;
            if (world.TerrainCollision.BoxCast(center, center + heading * close, half, out var contact))
                close = Mathf.Min(close, Mathf.Clamp01(contact.TimeFraction) * close - .48f);
            if (close < MinPath) return false;
            pass = new GullPass(center, heading, close);
            return true;
        }

        static bool ClearanceBlocked(BattlePhysicsWorld world, Vector3 p, Vector3 half)
        {
            return world.TerrainCollision.BoxCast(p + Vector3.up * .09f, p + Vector3.down * .42f,
                half, out _);
        }

        public static bool TryGround(BattlePhysicsWorld world, Vector3 from, out Vector3 ground)
        {
            ground = default;
            if (world?.TerrainCollision == null || !Finite(from) || from.y <= world.WaterWorldY) return false;
            // The parcel first hits the roof it encounters BELOW release, never a higher surface.
            Vector3 to = new Vector3(from.x, world.WaterWorldY, from.z);
            if (!world.TerrainCollision.BoxCast(from, to, Vector3.one * ParcelRadius, out var hit) ||
                hit.Normal.y < .4f || hit.Point.y - ParcelRadius <= world.WaterWorldY) return false;
            ground = new Vector3(hit.Point.x, hit.Point.y - ParcelRadius, hit.Point.z);
            return true;
        }

        public static bool CanPulse(BattlePhysicsWorld world, Vector3 impact, Vector3 otherFoot)
        {
            Vector3 a = impact + Vector3.up * .18f;
            Vector3 b = otherFoot + Vector3.up * .18f;
            Vector3 delta = b - a;
            float flatSq = delta.x * delta.x + delta.z * delta.z;
            if (flatSq > PulseRadius * PulseRadius || Mathf.Abs(delta.y) > .55f) return false;
            float d = delta.magnitude;
            return d < .1f || world?.TerrainCollision == null ||
                !world.TerrainCollision.Raycast(a, delta / d, d, out var hit) ||
                Vector3.Distance(a, hit.Point) >= d - .04f;
        }

        static bool Finite(Vector3 p) =>
            !(float.IsInfinity(p.x) || float.IsNaN(p.x) || float.IsInfinity(p.y) || float.IsNaN(p.y)
              || float.IsInfinity(p.z) || float.IsNaN(p.z));
    }
}
