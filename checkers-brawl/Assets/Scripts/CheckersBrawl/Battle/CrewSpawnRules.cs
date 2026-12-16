using System;
using System.Collections.Generic;
using UnityEngine;

namespace CheckersBrawl.Battle
{
    /// <summary>Places complete collision bodies, not point probes, on the surface used by the first physics step.</summary>
    public static class CrewSpawnRules
    {
        const float SearchStep = 0.25f;
        const int SearchRadiusSteps = 8;
        const float DryClearance = 0.02f;

        public readonly struct Body
        {
            public readonly Vector3 RequestedRoot;
            public readonly Vector3 CenterOffset;
            public readonly Vector3 HalfExtents;

            public Body(Vector3 requestedRoot, Vector3 centerOffset, Vector3 halfExtents)
            {
                RequestedRoot = requestedRoot;
                CenterOffset = centerOffset;
                HalfExtents = halfExtents;
            }
        }

        /// <summary>Keep every supported authored position before repairing nearby unsupported or overlapping starts.</summary>
        public static bool TryPlan(BattlePhysicsWorld world, IReadOnlyList<Body> bodies,
            out Vector3[] roots, out int failedIndex)
        {
            roots = new Vector3[bodies.Count];
            var reserved = new bool[bodies.Count];
            for (int i = 0; i < bodies.Count; i++)
                reserved[i] = TryCandidate(world, bodies, roots, reserved, i, 0f, 0f, out roots[i]);

            for (int i = 0; i < bodies.Count; i++)
            {
                if (reserved[i]) continue;
                // Nearest first (by squared distance); bounded to the authored spawn neighborhood.
                for (int distance = 1; distance <= SearchRadiusSteps * SearchRadiusSteps && !reserved[i]; distance++)
                {
                    for (int x = -SearchRadiusSteps; x <= SearchRadiusSteps && !reserved[i]; x++)
                    for (int z = -SearchRadiusSteps; z <= SearchRadiusSteps && !reserved[i]; z++)
                    {
                        if (x * x + z * z == distance)
                            reserved[i] = TryCandidate(world, bodies, roots, reserved, i,
                                x * SearchStep, z * SearchStep, out roots[i]);
                    }
                }
                if (reserved[i]) continue;
                roots = Array.Empty<Vector3>();
                failedIndex = i;
                return false;
            }
            failedIndex = -1;
            return true;
        }

        static bool TryCandidate(BattlePhysicsWorld world, IReadOnlyList<Body> bodies, Vector3[] roots,
            bool[] reserved, int index, float dx, float dz, out Vector3 root)
        {
            root = default;
            var terrain = world.TerrainCollision;
            if (terrain == null) return false;
            Body body = bodies[index];
            float x = body.RequestedRoot.x + body.CenterOffset.x + dx;
            float z = body.RequestedRoot.z + body.CenterOffset.z + dz;
            if ((world.WorldWidth > 0f && (x < 0f || x > world.WorldWidth))
                || (world.WorldDepth > 0f && (z < 0f || z > world.WorldDepth)))
                return false;

            // Do not perch a footprint on a bank when its center is over water.
            world.SampleSurfaceY(x, z, out bool water, out bool empty);
            if (water || empty) return false;

            // Start wholly above terrain, then use the very same swept body as FixedUpdate.
            // A point height may be lower than the high side of the footprint.
            var from = new Vector3(x, Mathf.Max(terrain.MaxHeight, world.WaterWorldY) + body.HalfExtents.y + 1f, z);
            var to = new Vector3(x, world.WaterWorldY + body.HalfExtents.y, z);
            if (!terrain.BoxCast(from, to, body.HalfExtents, out BallisticHit ground)
                || ground.Kind != BallisticHitKind.Floor
                || ground.Point.y - body.HalfExtents.y <= world.WaterWorldY + DryClearance)
                return false;

            Vector3 center = ground.Point + Vector3.up * BattlePhysicsWorld.SurfaceSkinOffset;
            if (!CrewPhysicsRules.HasGroundSupport(world, center, body.HalfExtents, int.MinValue))
                return false;

            for (int i = 0; i < bodies.Count; i++)
            {
                if (!reserved[i]) continue;
                Vector3 otherCenter = roots[i] + bodies[i].CenterOffset;
                var gap = center - otherCenter;
                var reach = body.HalfExtents + bodies[i].HalfExtents;
                if (Mathf.Abs(gap.x) < reach.x && Mathf.Abs(gap.y) < reach.y && Mathf.Abs(gap.z) < reach.z)
                    return false;
            }
            root = center - body.CenterOffset;
            return true;
        }
    }
}
