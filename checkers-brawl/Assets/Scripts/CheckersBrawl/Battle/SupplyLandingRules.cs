using System;
using System.Collections.Generic;
using UnityEngine;

namespace CheckersBrawl.Battle
{
    /// <summary>Finds a dry, clear supply drop both teams can contest with their real point-aim jump.</summary>
    public static class SupplyLandingRules
    {
        public const float MaxLandingError = 0.75f;

        const float CandidateSpacing = 0.78f;
        const float MinCrewDistance = 2.65f;
        const float MinSupplySpacing = 2.2f;
        const float BaseHalfWidth = 0.68f;
        const float FootMargin = 0.16f;
        const float DryMargin = 0.08f;
        const float MaxSurfaceVariation = 0.27f;
        const float MinUpNormal = 0.82f;
        const float MaxOpeningRaceSkew = 3.25f;
        const float ItemHeight = 1.3f;
        const int MaxSurfaceProbes = 640;
        const int MaxJumpSimulations = 180;
        const int CompareAfterFirst = 12;
        const int JumpSteps = 48;

        public readonly struct Actor
        {
            public readonly int CrewId;
            public readonly int TeamIndex;
            public readonly Vector3 Center;
            public readonly Vector3 HalfExtents;

            public Actor(int crewId, int teamIndex, Vector3 center, Vector3 halfExtents)
            {
                CrewId = crewId;
                TeamIndex = teamIndex;
                Center = center;
                HalfExtents = halfExtents;
            }
        }

        /// <summary>Recheck on the current snapshot before use: other pieces and platforms can move.</summary>
        public readonly struct Jump
        {
            public readonly int CrewId;
            public readonly Vector3 Velocity;
            public readonly Vector3 LandingFloor;
            public readonly float Seconds;

            internal Jump(int crewId, Vector3 velocity, Vector3 landingFloor, float seconds)
            {
                CrewId = crewId;
                Velocity = velocity;
                LandingFloor = landingFloor;
                Seconds = seconds;
            }
        }

        readonly struct Candidate
        {
            public readonly Vector3 Plane;
            public readonly float Priority;
            public readonly uint Tie;

            public Candidate(Vector3 plane, float priority, uint tie)
            {
                Plane = plane;
                Priority = priority;
                Tie = tie;
            }
        }

        /// <summary>Call at a settled turn boundary. A false result means skip the drop rather than give it to one team.</summary>
        public static bool TryFind(BattleController battle, int seed, out Vector3 floor) =>
            TryFind(battle, seed, null, out floor, out _, out _);

        public static bool TryFind(BattleController battle, int seed, out Vector3 floor, out Jump red, out Jump blue) =>
            TryFind(battle, seed, null, out floor, out red, out blue);

        public static bool TryFind(BattleController battle, int seed, IReadOnlyList<Vector3> occupiedFloors,
            out Vector3 floor, out Jump red, out Jump blue)
        {
            floor = default;
            red = blue = default;
            if (battle == null || battle.Plan == null) return false;

            IReadOnlyList<CrewBase> crews = battle.AllCrews;
            var actors = new List<Actor>(crews.Count);
            for (int i = 0; i < crews.Count; i++)
            {
                CrewBase crew = crews[i];
                if (crew != null && crew.Alive)
                    actors.Add(new Actor(crew.CrewId, crew.TeamIndex, crew.PhysicsCenter, crew.WorldHalfExtents));
            }

            return TryFind(battle.PhysicsWorld, actors, seed, occupiedFloors, out floor, out red, out blue);
        }

        /// <summary>Same selection path as the runtime, without a Unity scene object. Coordinates are world metres.</summary>
        public static bool TryFind(BattlePhysicsWorld world, IReadOnlyList<Actor> actors, int seed,
            IReadOnlyList<Vector3> occupiedFloors, out Vector3 floor, out Jump red, out Jump blue)
        {
            floor = default;
            red = blue = default;
            if (world?.TerrainCollision == null || actors == null) return false;

            var reds = new List<Actor>(4);
            var blues = new List<Actor>(4);
            float radiusX = BaseHalfWidth, radiusZ = BaseHalfWidth;
            for (int i = 0; i < actors.Count; i++)
            {
                Actor actor = actors[i];
                if (!CanStart(world, actor)) continue;
                if (actor.TeamIndex == 0) reds.Add(actor);
                else if (actor.TeamIndex == 1) blues.Add(actor);
                radiusX = Mathf.Max(radiusX, actor.HalfExtents.x + FootMargin);
                radiusZ = Mathf.Max(radiusZ, actor.HalfExtents.z + FootMargin);
            }

            if (reds.Count == 0 || blues.Count == 0) return false;

            var candidates = Gather(reds, blues, actors, occupiedFloors, world, seed);
            var samples = new Vector3[JumpSteps];
            int jumpsLeft = MaxJumpSimulations;
            int stop = Mathf.Min(candidates.Count, MaxSurfaceProbes);
            float best = float.NegativeInfinity;
            for (int i = 0; i < stop && jumpsLeft > 0; i++)
            {
                Candidate candidate = candidates[i];
                if (!TryFloor(world, candidate.Plane, radiusX, radiusZ, out Vector3 point)) continue;

                if (!BestJump(world, reds, point, samples, ref jumpsLeft, out Jump r, out float redRange) ||
                    !BestJump(world, blues, point, samples, ref jumpsLeft, out Jump b, out float blueRange))
                    continue;

                if (Mathf.Abs(redRange - blueRange) > MaxOpeningRaceSkew) continue;

                // Re-rank using the reachable pair, not the deceptively close units behind a wall.
                float score = Priority(redRange, blueRange)
                    - Mathf.Abs(r.Seconds - b.Seconds) * 1.6f + Noise(candidate.Tie);

                if (score <= best) continue;
                if (float.IsNegativeInfinity(best))
                    stop = Mathf.Min(stop, i + CompareAfterFirst + 1);
                best = score;
                floor = point;
                red = r;
                blue = b;
            }

            return !float.IsNegativeInfinity(best);
        }

        /// <summary>Verify/recompute a safe approach to an existing supply point using the live collision world.</summary>
        public static bool TryPlanJump(BattlePhysicsWorld world, in Actor actor, Vector3 floor, out Jump jump)
        {
            jump = default;
            if (world?.TerrainCollision == null || !CanStart(world, actor)) return false;
            int left = 1;
            return Predict(world, actor, floor, new Vector3[JumpSteps], ref left, out jump);
        }

        static List<Candidate> Gather(List<Actor> reds, List<Actor> blues, IReadOnlyList<Actor> all,
            IReadOnlyList<Vector3> occupied, BattlePhysicsWorld world, int seed)
        {
            var candidates = new List<Candidate>(512);
            var checkedCells = new HashSet<(int, int)>();
            float ox = CandidateSpacing * ((Hash(seed, 11, 29) & 1023u) / 1024f);
            float oz = CandidateSpacing * ((Hash(seed, 23, 43) & 1023u) / 1024f);
            float reach = JumpRules.MaxHorizontalDistance;
            float reachSq = reach * reach;

            // Only scan the intersection of reachable disks of opposing actors, never the map area.
            foreach (Actor red in reds)
            foreach (Actor blue in blues)
            {
                if (DistanceSq(red.Center, blue.Center) >= 4f * reachSq) continue;
                int minX = Mathf.CeilToInt((Mathf.Max(red.Center.x, blue.Center.x) - reach - ox) / CandidateSpacing);
                int maxX = Mathf.FloorToInt((Mathf.Min(red.Center.x, blue.Center.x) + reach - ox) / CandidateSpacing);
                int minZ = Mathf.CeilToInt((Mathf.Max(red.Center.z, blue.Center.z) - reach - oz) / CandidateSpacing);
                int maxZ = Mathf.FloorToInt((Mathf.Min(red.Center.z, blue.Center.z) + reach - oz) / CandidateSpacing);
                for (int z = minZ; z <= maxZ; z++)
                for (int x = minX; x <= maxX; x++)
                {
                    var point = new Vector3(x * CandidateSpacing + ox, 0f, z * CandidateSpacing + oz);
                    if (DistanceSq(point, red.Center) > reachSq || DistanceSq(point, blue.Center) > reachSq ||
                        !Inside(world, point.x, point.z) || !checkedCells.Add((x, z)))
                        continue;

                    if (NearCrew(point, all) || NearSupply(point, occupied)) continue;
                    float dr = NearestRangeSq(point, reds), db = NearestRangeSq(point, blues);
                    uint tie = Hash(seed, x, z);
                    candidates.Add(new Candidate(point, Priority(Mathf.Sqrt(dr), Mathf.Sqrt(db)) + Noise(tie), tie));
                }
            }

            candidates.Sort((a, b) =>
            {
                int byPriority = b.Priority.CompareTo(a.Priority);
                return byPriority != 0 ? byPriority : a.Tie.CompareTo(b.Tie);
            });
            return candidates;
        }

        static float Priority(float red, float blue)
        {
            float nearest = Mathf.Min(red, blue);
            return -1.8f * Mathf.Abs(red - blue) - 0.32f * (red + blue) -
                0.75f * Mathf.Max(0f, 4.8f - nearest);
        }

        static bool BestJump(BattlePhysicsWorld world, List<Actor> actors, Vector3 floor,
            Vector3[] samples, ref int left, out Jump jump, out float range)
        {
            jump = default;
            range = float.PositiveInfinity;
            float best = float.PositiveInfinity;
            for (int i = 0; i < actors.Count && left > 0; i++)
            {
                Actor actor = actors[i];
                float d = DistanceSq(floor, actor.Center);
                if (d >= best) continue;
                if (!Predict(world, actor, floor, samples, ref left, out Jump attempt)) continue;
                best = d;
                jump = attempt;
            }

            if (float.IsPositiveInfinity(best)) return false;
            range = Mathf.Sqrt(best);
            return true;
        }

        static bool Predict(BattlePhysicsWorld world, in Actor actor, Vector3 floor,
            Vector3[] samples, ref int left, out Jump jump)
        {
            jump = default;
            if (!Inside(world, floor.x, floor.z) ||
                DistanceSq(floor, actor.Center) > JumpRules.MaxHorizontalDistance * JumpRules.MaxHorizontalDistance ||
                floor.y <= world.WaterWorldY + DryMargin || left <= 0)
                return false;

            // Exactly the target/velocity pair used by BattleInteractionController in point-aim mode.
            Vector3 target = floor + Vector3.up * actor.HalfExtents.y;
            Vector3 velocity = JumpRules.LaunchVelocity(actor.Center, target);
            float speedLimit = JumpRules.MaxLaunchSpeed * 1.05f;
            if (velocity.sqrMagnitude > speedLimit * speedLimit) return false;

            left--;
            if (!JumpRules.PredictLanding(world, actor.Center, velocity, actor.HalfExtents, actor.CrewId,
                    samples, out _, out var hit, out float seconds, out bool blocked) ||
                blocked || hit.Kind != BallisticHitKind.Floor || hit.Normal.y < MinUpNormal ||
                DistanceSq(hit.SurfacePoint, floor) > MaxLandingError * MaxLandingError ||
                Mathf.Abs(hit.SurfacePoint.y - floor.y) > MaxSurfaceVariation ||
                !HasFootprint(world, hit.SurfacePoint, actor.HalfExtents.x + FootMargin,
                    actor.HalfExtents.z + FootMargin))
                return false;

            jump = new Jump(actor.CrewId, velocity, hit.SurfacePoint, seconds);
            return true;
        }

        static bool CanStart(BattlePhysicsWorld world, in Actor actor) =>
            actor.HalfExtents.x > 0f && actor.HalfExtents.y > 0f && actor.HalfExtents.z > 0f &&
            actor.Center.y - actor.HalfExtents.y > world.WaterWorldY + DryMargin &&
            CrewPhysicsRules.HasGroundSupport(world, actor.Center, actor.HalfExtents, actor.CrewId);

        static bool TryFloor(BattlePhysicsWorld world, Vector3 plane, float radiusX, float radiusZ, out Vector3 floor)
        {
            floor = default;
            if (!SurfaceAt(world, plane.x, plane.z, out float y)) return false;
            floor = new Vector3(plane.x, y, plane.z);
            if (!HasFootprint(world, floor, radiusX, radiusZ, checkCenter: false)) return false;

            // Sweep a small volume down to the top: isolated ray hits do not guarantee room for the box.
            var half = new Vector3(radiusX, ItemHeight * 0.5f, radiusZ);
            Vector3 from = floor + Vector3.up * (ItemHeight + half.y);
            Vector3 to = floor + Vector3.up * (half.y - 0.06f);
            if (!world.SweepStep(from, to, half, int.MinValue, out var support) ||
                support.Kind != BallisticHitKind.Floor || support.Normal.y < MinUpNormal ||
                Mathf.Abs(support.Point.y - half.y - floor.y) > MaxSurfaceVariation)
                return false;

            for (int i = 0; i < world.Obstacles.Count; i++)
            {
                PhysicsObstacle o = world.Obstacles[i];
                if (floor.x + radiusX + FootMargin > o.Min.x && floor.x - radiusX - FootMargin < o.Max.x &&
                    floor.z + radiusZ + FootMargin > o.Min.z && floor.z - radiusZ - FootMargin < o.Max.z &&
                    floor.y + ItemHeight > o.Min.y && floor.y < o.Max.y)
                    return false;
            }

            return true;
        }

        static bool HasFootprint(BattlePhysicsWorld world, Vector3 floor, float radiusX, float radiusZ,
            bool checkCenter = true)
        {
            for (int x = -1; x <= 1; x++)
            for (int z = -1; z <= 1; z++)
            {
                if (x == 0 && z == 0) continue;
                if (!SurfaceAt(world, floor.x + x * radiusX, floor.z + z * radiusZ, out float y) ||
                    Mathf.Abs(y - floor.y) > MaxSurfaceVariation)
                    return false;
            }

            return !checkCenter || (SurfaceAt(world, floor.x, floor.z, out float center) &&
                Mathf.Abs(center - floor.y) <= MaxSurfaceVariation);
        }

        static bool SurfaceAt(BattlePhysicsWorld world, float x, float z, out float y)
        {
            y = 0f;
            if (!Inside(world, x, z)) return false;
            y = world.SampleSurfaceY(x, z, out bool water, out bool empty);
            return !water && !empty && y > world.WaterWorldY + DryMargin;
        }

        static bool Inside(BattlePhysicsWorld world, float x, float z) =>
            (world.WorldWidth <= 0f || (x >= 0f && x <= world.WorldWidth)) &&
            (world.WorldDepth <= 0f || (z >= 0f && z <= world.WorldDepth));

        static bool NearCrew(Vector3 point, IReadOnlyList<Actor> actors)
        {
            for (int i = 0; i < actors.Count; i++)
                if (DistanceSq(point, actors[i].Center) < MinCrewDistance * MinCrewDistance) return true;
            return false;
        }

        static bool NearSupply(Vector3 point, IReadOnlyList<Vector3> occupied)
        {
            if (occupied == null) return false;
            for (int i = 0; i < occupied.Count; i++)
                if (DistanceSq(point, occupied[i]) < MinSupplySpacing * MinSupplySpacing) return true;
            return false;
        }

        static float NearestRangeSq(Vector3 point, List<Actor> actors)
        {
            float best = float.PositiveInfinity;
            for (int i = 0; i < actors.Count; i++)
                best = Mathf.Min(best, DistanceSq(point, actors[i].Center));
            return best;
        }

        static float DistanceSq(Vector3 a, Vector3 b)
        {
            float x = a.x - b.x, z = a.z - b.z;
            return x * x + z * z;
        }

        static float Noise(uint hash) => (hash & 1023u) * (0.18f / 1024f);

        static uint Hash(int seed, int x, int z)
        {
            unchecked
            {
                uint n = (uint)seed ^ ((uint)x * 0x9e3779b9u) ^ ((uint)z * 0x85ebca6bu);
                n ^= n >> 16; n *= 0x7feb352du;
                n ^= n >> 15; n *= 0x846ca68bu;
                return n ^ (n >> 16);
            }
        }
    }
}
