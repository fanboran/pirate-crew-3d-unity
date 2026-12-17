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
        public const int CargoPerTrip = 4;
        public const float ReleaseInterval = .38f;
        public const float CargoGravity = 29f;
        public const float StartCue = .27f;
        public const float DropPause = .25f;
        public const float ParcelRadius = .24f;
        public const float PulseRadius = 3.35f;
        public const int Damage = 16;

        public static bool TryBuild(BattlePhysicsWorld world, Vector3 owner, Vector3 click, out GullPass pass)
        {
            pass = default;
            if (world?.TerrainCollision == null || !Finite(owner) || !Finite(click) || click.x < 0f ||
                click.z < 0f || click.x > world.WorldWidth || click.z > world.WorldDepth) return false;
            if (world.WorldWidth < 2f || world.WorldDepth < 2f || owner.x < 0f ||
                owner.z < 0f || owner.x > world.WorldWidth || owner.z > world.WorldDepth) return false;
            // 选点只定义水平航向。只取正向第一条边，不反转，不把起点挪到地图外。
            Vector3 delta = new Vector3(click.x - owner.x, 0f, click.z - owner.z);
            if (delta.sqrMagnitude < .01f) return false;
            Vector3 heading = delta.normalized;
            float length = Mathf.Min(ToEdge(owner.x, heading.x, world.WorldWidth),
                                     ToEdge(owner.z, heading.z, world.WorldDepth));
            if (length < .5f) return false;
            Vector3 start = owner;
            float altitude = Mathf.Max(world.WaterWorldY + 3.8f, owner.y + 3.25f);
            Vector3 side = Vector3.Cross(Vector3.up, heading);
            int samples = Mathf.Clamp(Mathf.CeilToInt(length / 1.5f), 10, 96);
            for (int i = 0; i <= samples; i++)
            {
                Vector3 basePos = start + heading * (i * length / samples);
                for (int band = -1; band <= 1; band++)
                {
                    Vector3 probe = basePos + side * (band * .58f);
                    float top = world.SampleSurfaceY(probe.x, probe.z, out _, out bool empty);
                    if (!empty) altitude = Mathf.Max(altitude, top + 3.25f);
                }
            }

            start.y = altitude;
            Vector3 half = new Vector3(.66f, .29f, .66f);
            // A final real sweep catches narrow features between height samples. Lift rather than
            // sever the pass; extreme authored bounds fail safely instead of flying through terrain.
            for (int lift = 0; lift < 12; lift++)
            {
                if (!world.TerrainCollision.BoxCast(start, start + heading * length, half, out _))
                {
                    pass = new GullPass(start, heading, length);
                    return true;
                }
                start.y += 1.25f;
            }
            return false;
        }

        static float ToEdge(float at, float direction, float size) =>
            direction == 0f ? float.PositiveInfinity : ((direction > 0f ? size : 0f) - at) / direction;

        public static float TravelSpeed(in GullPass pass) => Mathf.Clamp(pass.Length / 7.2f, 7.5f, 22f);

        public static bool IsReleasePosition(in GullPass pass, float meter, BattlePhysicsWorld world,
            out Vector3 from, out Vector3 floor)
        {
            from = pass.At(meter) - Vector3.up * .32f;
            floor = default;
            return meter >= 0f && meter < pass.Length && TryGround(world, from, out floor);
        }

        public static bool TryGround(BattlePhysicsWorld world, Vector3 from, out Vector3 ground)
        {
            ground = default;
            if (world?.TerrainCollision == null || !Finite(from) || from.y <= world.WaterWorldY) return false;
            // The parcel first hits the roof it encounters BELOW release, never a higher surface.
            Vector3 to = new Vector3(from.x, world.WaterWorldY, from.z);
            if (!world.TerrainCollision.BoxCast(from, to, Vector3.one * ParcelRadius, out var hit) ||
                hit.Normal.y <= .4f || hit.Point.y - ParcelRadius <= world.WaterWorldY) return false;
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
