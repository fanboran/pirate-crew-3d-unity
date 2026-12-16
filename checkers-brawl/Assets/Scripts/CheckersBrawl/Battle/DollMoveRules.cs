using CheckersBrawl.Data;
using UnityEngine;

namespace CheckersBrawl.Battle
{
    /// <summary>One forced jump planned by the exact same physics as a player's own jump.</summary>
    public readonly struct DollMovePlan
    {
        public readonly Vector3 Origin, Velocity;
        public readonly BallisticHit Destination;
        public readonly Vector3[] Samples;
        public readonly int SampleCount;
        public readonly float Seconds;

        internal DollMovePlan(Vector3 origin, Vector3 velocity, BallisticHit destination,
            Vector3[] samples, int count, float seconds)
        {
            Origin = origin;
            Velocity = velocity;
            Destination = destination;
            Samples = samples;
            SampleCount = count;
            Seconds = seconds;
        }
    }

    public static class DollMoveRules
    {
        public const float LinkRange = 16f;
        public const float MaxDisplacement = 8.25f;
        public const float MaxRise = 1.6f;
        public const float CueSeconds = .34f;
        public const float TailSeconds = .18f;
        public const int MaxSteps = 64;

        public static bool CanLink(Vector3 owner, Vector3 target)
        {
            // Selection range follows board distance; ladders of platforms do not make the
            // same screen pixel sufficient if the two pieces are at opposite heights.
            return (target - owner).sqrMagnitude <= LinkRange * LinkRange;
        }

        public static bool TryBuild(BattlePhysicsWorld world, int crewId, Vector3 from, Vector3 half,
            Vector3 pointer, Vector3[] samples, out DollMovePlan plan)
        {
            plan = default;
            if (world?.TerrainCollision == null || samples == null || samples.Length < MaxSteps ||
                !Finite(from) || !Finite(pointer) || half.x <= 0f || half.y <= 0f || half.z <= 0f ||
                pointer.x < 0f || pointer.x > world.WorldWidth || pointer.z < 0f || pointer.z > world.WorldDepth)
                return false;
            Vector3 flat = pointer - from;
            flat.y = 0f;
            float requestedRange = flat.magnitude;
            if (requestedRange < .90f || requestedRange > MaxDisplacement) return false;

            float floor = world.SampleSurfaceY(pointer.x, pointer.z, out bool wet, out bool vacancy);
            if (wet || vacancy) floor = world.WaterWorldY;
            if (floor + half.y - from.y > MaxRise) return false;
            Vector3 target = new Vector3(pointer.x, floor + half.y, pointer.z);
            Vector3 velocity = JumpRules.LaunchVelocity(from, target);
            if (velocity.sqrMagnitude > JumpRules.MaxLaunchSpeed * JumpRules.MaxLaunchSpeed)
                return false;

            if (!JumpRules.PredictLanding(world, from, velocity, half, crewId, samples,
                    out int count, out var contact, out float seconds, out bool blocked) || blocked)
                return false;

            if (contact.Kind == BallisticHitKind.Floor)
            {
                Vector3 error = contact.SurfacePoint - target + Vector3.up * half.y;
                if (error.sqrMagnitude > 1.1f * 1.1f ||
                    !CrewPhysicsRules.HasGroundSupport(world, contact.Point, half, crewId))
                    return false;
            }
            else if (contact.Kind == BallisticHitKind.Water && (wet || vacancy))
            {
                Vector3 actual = contact.Point - from;
                actual.y = 0f;
                // Falling is legitimate when selected and telegraphed, not from a tiny edge tap,
                // a floor prediction miss, a rebound, or from launching someone out of map bounds.
                if (actual.magnitude < 1.25f || Vector3.Dot(actual, flat) < 0f) return false;
            }
            else
                return false;

            plan = new DollMovePlan(from, velocity, contact, samples, count, seconds);
            return true;
        }

        static bool Finite(Vector3 p) =>
            !(float.IsInfinity(p.x) || float.IsNaN(p.x) || float.IsInfinity(p.y) || float.IsNaN(p.y)
              || float.IsInfinity(p.z) || float.IsNaN(p.z));
    }
}
