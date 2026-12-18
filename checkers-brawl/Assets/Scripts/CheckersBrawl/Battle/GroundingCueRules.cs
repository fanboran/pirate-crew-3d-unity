using UnityEngine;

namespace CheckersBrawl.Battle
{
    public enum GroundingEdgeKind { LowerLanding, OpenDrop, ArenaLimit }

    /// <summary>读实地脚下的一个方向。不预测受击强度、敌方射程或生存结果。</summary>
    public readonly struct GroundingEdge
    {
        public readonly GroundingEdgeKind Kind;
        public readonly Vector3 Foot, Outward;
        public readonly float Distance;
        public Vector3 Edge => Foot + Outward * Distance;

        internal GroundingEdge(GroundingEdgeKind kind, Vector3 foot, Vector3 outward, float distance)
        {
            Kind = kind;
            Foot = foot;
            Outward = outward;
            Distance = distance;
        }
    }

    public static class GroundingCueRules
    {
        const int Bearings = 16;
        const float RadialStep = .27f;
        const float StepLevel = .42f;
        const float FootTolerance = .28f;
        const float WaterClearance = .075f;
        const float MinimumWalkableUp = .63f;
        static readonly Vector3 WallProbeHalf = new Vector3(.075f, .11f, .075f);
        static readonly Vector3[] Directions = MakeDirections();

        enum Floor { Same, Lower, Missing, Unclear }
        internal static float SurfaceLift => .045f;

        /// <summary>不让敌人回合、运动中、暂停、武器模式或非浏览视角出现局内脚边标。</summary>
        public static bool Allows(InteractionState state, bool weaponAim, bool hasControl, bool obscured) =>
            hasControl && !obscured && (state == InteractionState.SelectedIdle ||
                (state == InteractionState.OperationActive && !weaponAim));

        public static bool InPlayViewport(Vector3 point) =>
            point.z > .01f && point.x >= .075f && point.x <= .925f &&
            point.y >= .18f && point.y <= .76f;

        public static bool TryFind(BattlePhysicsWorld world, Vector3 expectedFoot, Vector3 half,
            out GroundingEdge edge)
        {
            edge = default;
            if (world?.TerrainCollision == null || half.x <= 0f || half.y <= 0f || half.z <= 0f ||
                IsOutside(world, expectedFoot + Vector3.up * half.y) ||
                !TryMatchSurface(world, expectedFoot, expectedFoot.y, FootTolerance, out var foot))
                return false;

            float radius = Mathf.Clamp(Mathf.Max(half.x, half.z) + 1.65f, 1.75f, 2.35f);
            float best = float.PositiveInfinity;
            foreach (Vector3 outward in Directions)
            {
                for (float near = RadialStep; near <= radius + .035f; near += RadialStep)
                {
                    if (near > best + RadialStep) break;
                    var q = foot + outward * near;
                    bool outside = IsOutside(world, q + Vector3.up * half.y);
                    Floor here = outside ? Floor.Missing : ReadFloor(world, q, foot.y, out _);
                    if (here == Floor.Same) continue;
                    if (here == Floor.Unclear) break;

                    float earlier = near - RadialStep;
                    float later = near;
                    for (int j = 0; j < 4; j++)
                    {
                        float d = (earlier + later) * .5f;
                        Vector3 at = foot + outward * d;
                        if (!IsOutside(world, at + Vector3.up * half.y) &&
                            ReadFloor(world, at, foot.y, out _) == Floor.Same)
                            earlier = d;
                        else later = d;
                    }

                    // A wall on the same approach means "can't infer a fall in this direction", not a red warning.
                    Vector3 eye = foot + Vector3.up * Mathf.Min(.61f, half.y);
                    if (world.TerrainCollision.BoxCast(eye, eye + outward * (near + .12f),
                            WallProbeHalf, out BallisticHit barrier) &&
                        Mathf.Abs(barrier.Normal.y) < .52f && Vector3.Dot(barrier.Normal, outward) < -.32f)
                        break;
                    if (!ClassifyBeyond(world, foot, outward, later, half, out GroundingEdgeKind kind))
                        break;

                    // Nearest meaningful edge. If nearly equidistant, prefer an unobstructed drop over a shelf.
                    float score = later + (kind == GroundingEdgeKind.LowerLanding ? .35f : 0f);
                    if (score < best)
                    {
                        best = score;
                        edge = new GroundingEdge(kind, foot, outward, later);
                    }
                    break;
                }
            }
            return !float.IsPositiveInfinity(best);
        }

        static bool ClassifyBeyond(BattlePhysicsWorld world, Vector3 foot, Vector3 outward,
            float distance, Vector3 half, out GroundingEdgeKind kind)
        {
            kind = default;
            // Probe at pawn-sized distance beyond the lip; a foot on the very rim does not define what catches a pawn.
            float footprint = Mathf.Max(half.x, half.z);
            Vector3 beyond = foot + outward * (distance + footprint + .16f);
            if (IsOutside(world, foot + outward * (distance + .035f) + Vector3.up * half.y))
            {
                kind = GroundingEdgeKind.ArenaLimit;
                return true;
            }
            Vector3 lateral = Vector3.Cross(Vector3.up, outward);
            bool partial = false;
            for (int band = 0; band < 5; band++)
            {
                Vector3 at = beyond + outward * (band * .38f);
                if (IsOutside(world, at + Vector3.up * half.y))
                {
                    kind = GroundingEdgeKind.OpenDrop;
                    return !partial;
                }
                Floor middle = ReadFloor(world, at, foot.y, out float level);
                if (middle == Floor.Lower && LowerSurfaceHolds(world, at, level, half))
                {
                    kind = GroundingEdgeKind.LowerLanding;
                    return true;
                }
                // Any ambiguous slope or fragment of floor within the width forbids a false red stamp.
                if (middle != Floor.Missing) partial = true;
                for (int s = -1; s <= 1; s += 2)
                    if (ReadFloor(world, at + s * lateral * footprint, foot.y, out _) != Floor.Missing)
                        partial = true;
            }
            kind = GroundingEdgeKind.OpenDrop;
            return !partial;
        }

        static bool LowerSurfaceHolds(BattlePhysicsWorld world, Vector3 at, float lower, Vector3 half)
        {
            if (IsOutside(world, new Vector3(at.x, lower + half.y, at.z)))
                return false;
            for (int x = -1; x <= 1; x += 2)
                for (int z = -1; z <= 1; z += 2)
                {
                    Vector3 sample = new Vector3(at.x + half.x * x, lower, at.z + half.z * z);
                    if (IsOutside(world, sample + Vector3.up * half.y) ||
                        !TryMatchSurface(world, sample, lower, .24f, out _))
                        return false;
                }
            return true;
        }

        /// <summary>标线及锚点只贴真实且接近给定高度的可走表面；不把悬空线贴去另一层。</summary>
        public static bool TryMatchSurface(BattlePhysicsWorld world, Vector3 at, float expectedY,
            float tolerance, out Vector3 surface)
        {
            surface = default;
            if (world?.TerrainCollision == null) return false;
            Vector3 start = new Vector3(at.x, expectedY + tolerance + .045f, at.z);
            if (!world.TerrainCollision.Raycast(start, Vector3.down, 2f * tolerance + .10f, out var hit) ||
                hit.Kind != BallisticHitKind.Floor || hit.Normal.y < MinimumWalkableUp ||
                Mathf.Abs(hit.Point.y - expectedY) > tolerance ||
                hit.Point.y <= world.WaterWorldY + WaterClearance)
                return false;
            surface = hit.Point;
            return true;
        }

        static Floor ReadFloor(BattlePhysicsWorld world, Vector3 at, float high, out float level)
        {
            level = float.NegativeInfinity;
            Vector3 start = new Vector3(at.x, high + StepLevel + .055f, at.z);
            float depth = Mathf.Max(.12f, start.y - world.WaterWorldY + .02f);
            if (!world.TerrainCollision.Raycast(start, Vector3.down, depth, out var hit) ||
                hit.Point.y <= world.WaterWorldY + WaterClearance)
                return Floor.Missing;
            if (hit.Kind != BallisticHitKind.Floor || hit.Normal.y < MinimumWalkableUp ||
                hit.Point.y > high + StepLevel)
                return Floor.Unclear;
            level = hit.Point.y;
            return level >= high - StepLevel ? Floor.Same : Floor.Lower;
        }

        static bool IsOutside(BattlePhysicsWorld world, Vector3 at) =>
            CrewPhysicsRules.IsOutOfBounds(at, world.WorldWidth, world.WorldDepth, world.WaterWorldY);

        static Vector3[] MakeDirections()
        {
            var result = new Vector3[Bearings];
            for (int i = 0; i < Bearings; i++)
            {
                float angle = i * (2f * Mathf.PI / Bearings);
                result[i] = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            }
            return result;
        }
    }
}
