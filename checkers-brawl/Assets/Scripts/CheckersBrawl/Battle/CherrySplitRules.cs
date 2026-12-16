using UnityEngine;

namespace CheckersBrawl.Battle
{
    /// <summary>甜果开瓣后的弹珠绝不走引爆表；每支有物理生命周期与不同位移价值。</summary>
    public static class CherrySplitRules
    {
        public const float Radius = .24f;
        public const float MaxLifetime = 1.58f;
        public const float MotherMaximumFlight = 3.1f;
        const float TopSkin = .018f;
        public static Vector3 HalfExtents => Vector3.one * Radius;

        public enum Result { Moving, Crew, Wall, Water, Outside, Exhausted }

        public readonly struct Seed
        {
            public readonly bool Coral;
            public readonly Vector3 Heading;
            internal Seed(bool coral, Vector3 heading) { Coral = coral; Heading = heading; }
            public float Speed => Coral ? 8.25f : 5.6f;
            public int Damage => Coral ? 18 : 10;
            public float Push => Coral ? 5.8f : 3.2f;
        }

        public struct Traveler
        {
            public Vector3 Position;
            public Vector3 Velocity;
            public float Age;
            public float Distance;
            public readonly Seed Mode;
            public Traveler(Vector3 position, Seed mode)
            {
                Position = position;
                Velocity = mode.Heading * mode.Speed;
                Age = Distance = 0f;
                Mode = mode;
            }
        }

        public static void Split(Vector3 approach, out Seed coral, out Seed mint)
        {
            approach.y = 0f;
            var forward = approach.sqrMagnitude < .001f ? Vector3.forward : approach.normalized;
            Vector3 lateral = Vector3.Cross(Vector3.up, forward);
            coral = new Seed(true, (lateral + forward * .28f).normalized);
            mint = new Seed(false, (-lateral + forward * .28f).normalized);
        }

        public static bool TryInitialPosition(BattlePhysicsWorld world, Vector3 contact, out Vector3 root)
        {
            root = default;
            if (world?.TerrainCollision == null) return false;
            // Only accept a support close below the mother's actual foot. A high bridge over it
            // is not a valid support, so the split cannot teleport onto a higher level.
            Vector3 from = contact + Vector3.up * .57f;
            if (!world.TerrainCollision.SampleTopY(contact.x, contact.z, from.y, out float support) ||
                support <= world.WaterWorldY || contact.y - support > .55f)
                return false;
            root = new Vector3(contact.x, support + Radius + TopSkin, contact.z);
            return true;
        }

        public static Result Advance(BattlePhysicsWorld world, ref Traveler fruit, float dt,
            int ownerId, out BallisticHit contact)
        {
            contact = BallisticHit.None;
            if (world == null || dt <= 0f || fruit.Age >= MaxLifetime ||
                fruit.Velocity.sqrMagnitude < .075f) return Result.Exhausted;
            fruit.Age += dt;
            Vector3 start = fruit.Position;
            Vector3 v = fruit.Velocity;
            v.y += StandardThrowRules.LaunchGravityY * dt;
            float time = dt;
            for (int n = 0; n < 2 && time > .00001f; n++)
            {
                Vector3 aim = fruit.Position + v * time;
                if (!world.SweepStep(fruit.Position, aim, HalfExtents, ownerId, out var hit))
                {
                    fruit.Position = aim;
                    break;
                }

                contact = hit;
                fruit.Position = hit.Point;
                if (hit.Kind == BallisticHitKind.Water) return Result.Water;
                if (hit.Kind == BallisticHitKind.OutOfBounds) return Result.Outside;

                if (hit.Kind == BallisticHitKind.Floor && hit.Normal.y > .47f)
                {
                    fruit.Position += hit.Normal * TopSkin;
                    time *= 1f - Mathf.Clamp01(hit.TimeFraction);
                    // Preserve the rolling leg on support. A short drop is allowed; no artificial
                    // spring may hop across a blocking wall.
                    v.y = 0f;
                    continue;
                }

                if (hit.Kind == BallisticHitKind.Obstacle)
                    return IsCrew(world, hit.ObstacleId) ? Result.Crew : Result.Wall;
                return Result.Wall;
            }

            float used = Vector3.Distance(start, fruit.Position);
            fruit.Distance += used;
            float drag = Mathf.Max(0f, 1f - dt * (fruit.Mode.Coral ? 1.4f : 1.65f));
            v.x *= drag;
            v.z *= drag;
            fruit.Velocity = v;
            return Result.Moving;
        }

        static bool IsCrew(BattlePhysicsWorld world, int id)
        {
            var items = world.Obstacles;
            for (int i = 0; i < items.Count; i++)
                if (items[i].Id == id) return items[i].IsCrew;
            return false;
        }
    }
}
