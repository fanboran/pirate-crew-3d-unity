using UnityEngine;

namespace CheckersBrawl.Battle
{
    // The pointer names a world surface. Camera motion does not choose another surface
    // until the player moves the pointer or deliberately navigates the camera.
    internal struct PointAimAnchor
    {
        const float PointerNoiseSquared = .25f;
        public bool HasValue { get; private set; }
        Vector2 _screen;
        public PointAimSurface Surface { get; private set; }

        public bool NeedsPick(Vector2 screen, bool manualCamera) =>
            !HasValue || manualCamera || (screen - _screen).sqrMagnitude > PointerNoiseSquared;

        public void Set(Vector2 screen, PointAimSurface surface)
        {
            _screen = screen;
            Surface = surface;
            HasValue = true;
        }
    }

    public readonly struct PointAimSurface
    {
        public readonly Vector3 Point;
        public readonly Vector3 Normal;
        public readonly bool Water;

        public PointAimSurface(Vector3 point, Vector3 normal, bool water = false)
        {
            Point = point;
            Normal = normal;
            Water = water;
        }
    }

    /// <summary>Player point aiming against the same fixed-step and collider used in play.</summary>
    public static class PointAimRules
    {
        const float ClearTargetError = .40f;
        const float FirstContactTieDistance = .001f;
        const float StableDeckGrid = .001f;
        // Impact can happen between two 25 Hz steps. Sub-step candidate times allow
        // clicking actual edge-of-range landings (including a manually released 45°).
        const int AimSamplesPerStep = 4;
        const int AlternativeTicks = 3 * AimSamplesPerStep;
        static float AimTimeStep => LevelGeometry.FrameSeconds / AimSamplesPerStep;

        /// <summary>Inverse of the game's gravity-before-movement integration, including a partial final sweep.</summary>
        public static Vector3 VelocityAtTime(Vector3 delta, float gravityY, float seconds)
        {
            float step = LevelGeometry.FrameSeconds;
            seconds = Mathf.Max(.001f, seconds);
            int full = Mathf.FloorToInt(seconds / step);
            float remainder = Mathf.Max(0f, seconds - full * step);
            float fall = gravityY * (step * step * full * (full + 1) * .5f + step * (full + 1) * remainder);
            return (delta - Vector3.up * fall) / seconds;
        }

        // A lower floor directly under the pointer is a miss even if its XZ is exact.
        public static bool MissedJumpLayer(Vector3 target, BallisticHit hit) =>
            Mathf.Abs(hit.SurfacePoint.y - target.y) > ClearTargetError;

        public static Vector3 SelectJump(BattlePhysicsWorld world, Vector3 origin, Vector3 surface,
            Vector3 half, int crew, Vector3[] samples) =>
            SelectJump(world, origin, surface, half, crew, samples, out _);

        public static Vector3 SelectJump(BattlePhysicsWorld world, Vector3 origin, Vector3 surface,
            Vector3 half, int crew, Vector3[] samples, out bool clamped)
        {
            surface = JumpRules.ClampTarget(origin, surface, out clamped);
            Vector3 target = surface + Vector3.up * half.y;
            Vector3 delta = target - origin;
            float distance = new Vector2(delta.x, delta.z).magnitude;
            float normalTime = JumpRules.FlightTimeForDistance(distance);
            if (delta.y < 0f && distance > .001f)
            {
                // Preserve the existing lift and flight time to the lower catch.
                Vector3 normal = JumpRules.LaunchVelocity(origin, target);
                normalTime = distance / new Vector2(normal.x, normal.z).magnitude;
            }

            const float gravity = StandardThrowRules.LaunchGravityY;
            const float speed = JumpRules.MaxLaunchSpeed;
            const float step = LevelGeometry.FrameSeconds;
            float leastError = float.PositiveInfinity;
            Vector3 best = default;
            // Preserve short hops. If blocked, try longer arcs to the SAME target, through the
            // last feasible tick. A high shelf can only catch us on the descending sweep.
            const float effectiveSpeed = speed + .5f * gravity * step;
            float lastTime = (effectiveSpeed + Mathf.Sqrt(Mathf.Max(0f,
                effectiveSpeed * effectiveSpeed + 2f * gravity * delta.y))) / -gravity;
            // On level ground and descents keep the original five retries. For climbs, do
            // cheap arithmetic first; spend a sweep at the steepest legal arc, not beyond it.
            int attempts = delta.y > 0f ? Mathf.CeilToInt((lastTime - normalTime) / (2 * step)) : 5;
            float previousLegal = 0f;
            for (int i = 0; i <= attempts; i++)
            {
                float t = Mathf.Min(lastTime, normalTime + i * 2 * step);
                Vector3 v = VelocityAtTime(delta, gravity, t);
                if (v.sqrMagnitude > speed * speed)
                {
                    if (previousLegal <= 0f) continue;
                    for (int k = 0; k < 8; k++)
                    {
                        float middle = (previousLegal + t) * .5f;
                        if (VelocityAtTime(delta, gravity, middle).sqrMagnitude <= speed * speed)
                            previousLegal = middle;
                        else t = middle;
                    }
                    t = previousLegal;
                    v = VelocityAtTime(delta, gravity, t);
                    attempts = i;
                }
                previousLegal = t;
                v.y = Mathf.Max(JumpRules.MinDownwardJumpUpVelocity, v.y);
                if (delta.y > 0f && v.y + gravity * Mathf.Ceil(t / step) * step >= 0f) continue;
                bool needsCatch = JumpRules.NeedsUpperLanding(v);
                if (needsCatch && delta.y <= 0f) continue;
                if (world == null && !needsCatch) return v;
                bool landed = JumpRules.PredictLanding(world, origin, v, half, crew, samples,
                    out _, out var hit, out _, out bool blocked);
                if (needsCatch && (!landed || blocked || !JumpRules.CaughtAbove(origin, hit))) continue;
                // An unreachable surface must still preview a real, legal launch, even over water.
                if (best == default) best = v;
                if (!landed || (hit.Kind != BallisticHitKind.Floor && hit.Kind != BallisticHitKind.Obstacle))
                    continue;
                float error = Vector3.Distance(hit.SurfacePoint, surface) + (blocked ? 1f : 0f);
                if (error <= ClearTargetError) return v;
                if (error >= leastError) continue;
                best = v;
                leastError = error;
            }
            if (best != default) return best;
            clamped = true;
            float yaw = Mathf.Atan2(delta.x, delta.z) * Mathf.Rad2Deg;
            float pitch = Mathf.Atan2(speed * speed, -gravity * distance) * Mathf.Rad2Deg;
            return JumpRules.DragLaunchVelocity(yaw, pitch, 1f);
        }

        public static Vector3 SelectThrow(BattlePhysicsWorld world, Vector3 origin, PointAimSurface surface,
            Vector3 half, int crew, float speed, float gravity, Vector3[] samples,
            out Vector3 target, out bool clamped)
        {
            Vector3 n = surface.Normal;
            float support = Mathf.Abs(n.x) * half.x + Mathf.Abs(n.y) * half.y + Mathf.Abs(n.z) * half.z;
            Vector3 offset = surface.Water ? Vector3.zero : n * support;
            target = surface.Point;
            Vector3 delta = target + offset - origin;
            clamped = false;
            if (!GetThrowTimes(delta, speed, gravity, out int primary, out int first, out int last))
            {
                // Apply the existing height-dependent range clamp, then remove only the small
                // excess from the discrete simulation. No horizontal fallback onto some other angle.
                Vector3 reachable = BallisticAimRules.ClampToReachable(origin, target + offset, speed, gravity, out _);
                Vector3 close = reachable;
                Vector3 heading = reachable - origin;
                heading.y = 0f;
                close.x = origin.x + heading.normalized.x * .5f;
                close.z = origin.z + heading.normalized.z * .5f;
                if (!GetThrowTimes(close - origin, speed, gravity, out primary, out first, out last))
                {
                    // At an unreachable height or essentially vertical target we cannot
                    // honestly invent a 90° shot. Show a red out-of-range target and preview
                    // the conventional legal launch in that bearing.
                    clamped = true;
                    float yaw = Mathf.Atan2(heading.x, heading.z) * Mathf.Rad2Deg;
                    close = origin + StandardThrowRules.LaunchDirection(yaw,
                        StandardThrowRules.DefaultElevationDegrees) * 6f;
                }
                float low = 0f, high = 1f;
                for (int i = 0; i < 12; i++)
                {
                    float mid = (low + high) * .5f;
                    if (GetThrowTimes(Vector3.Lerp(close, reachable, mid) - origin, speed, gravity, out _, out _, out _))
                        low = mid;
                    else high = mid;
                }
                delta = Vector3.Lerp(close, reachable, low) - origin;
                target = origin + delta - offset;
                clamped = true;
                if (!GetThrowTimes(delta, speed, gravity, out primary, out first, out last))
                {
                    float yaw = Mathf.Atan2(heading.x, heading.z) * Mathf.Rad2Deg;
                    return StandardThrowRules.LaunchVelocity(StandardThrowRules.Initial(yaw));
                }
            }

            Vector3 At(int steps) => VelocityAtTime(delta, gravity, steps * AimTimeStep);
            Vector3 best = At(primary);
            if (world == null) return best;
            Vector3 surfacePoint = target;
            bool allowFloorProof = !clamped && !surface.Water;
            float leastError = ThrowError(world, origin, best, surfacePoint, half, crew, gravity, n, samples,
                allowFloorProof, out BallisticHit bestHit);

            // 水墨同点两次输入只差约 23 微米，却报两只盒扫角，0.39s 翻成 0.23s。
            // 两发先证实同台面着地，才稳定反解的内部输入；原始指点、承托与手动投法不改。
            if (allowFloorProof && FlatUp(n) && ArrivesOnDeck(bestHit, surfacePoint, half) &&
                TryStableDeckPoint(world.TerrainCollision, surfacePoint, bestHit.TerrainColliderId, out var stable))
            {
                Vector3 stableDelta = stable + offset - origin;
                if (GetThrowTimes(stableDelta, speed, gravity, out int p, out int f, out int l) &&
                    p == primary && f == first && l == last)
                {
                    Vector3 steady = VelocityAtTime(stableDelta, gravity, p * AimTimeStep);
                    float steadyError = ThrowError(world, origin, steady, stable, half, crew, gravity, n, samples,
                        allowFloorProof, out BallisticHit steadyHit);
                    if (steadyHit.TerrainColliderId == bestHit.TerrainColliderId &&
                        ArrivesOnDeck(steadyHit, stable, half))
                    {
                        delta = stableDelta;
                        surfacePoint = stable;
                        best = steady;
                        bestHit = steadyHit;
                        leastError = steadyError;
                    }
                }
            }

            // Search the same target with the remaining flight times. Deliberate fast/low
            // paths can thread a ceiling; longer paths can clear a near cliff without moving the aim.
            for (int i = 1; leastError > ClearTargetError && i <= 8; i++)
            {
                int higher = Mathf.Min(last, primary + i * AlternativeTicks);
                int lower = Mathf.Max(first, primary - i * AlternativeTicks);
                if (TryAlternative(higher) || TryAlternative(lower) || (higher == last && lower == first))
                    break;
            }
            // A centre just short of the pointer can still land directly on it. Only clear
            // the warning on a proved first contact after the exact player parameter round trip.
            // The legal speed, angle, and landing centre are unchanged.
            if (clamped && !surface.Water && FlatUp(n)
                && Vector3.Distance(surfacePoint, surface.Point) <= ClearTargetError
                && StandardThrowRules.TryReadWeaponParams(best, out var selected)
                && ThrowTrajectory.Simulate(world, origin, StandardThrowRules.LaunchVelocity(selected),
                    half, gravity, true, 0f, 0f, 0, crew, samples, out _, out var contact, out _)
                && CoversDeckPoint(world.TerrainCollision, contact, half, surface.Point))
            {
                target = surface.Point;
                clamped = false;
            }
            return best;

            bool TryAlternative(int steps)
            {
                if (steps == primary) return false;
                Vector3 candidate = At(steps);
                if (candidate.sqrMagnitude > speed * speed || !StandardThrowRules.IsLegalWeaponVelocity(candidate)) return false;
                float error = ThrowError(world, origin, candidate, surfacePoint, half, crew, gravity, n, samples,
                    allowFloorProof, out BallisticHit hit);
                if (error >= leastError) return false;
                bool clearsTarget = error <= ClearTargetError;
                // An equivalent first contact does not earn a new arc for a sub-millimetre score change.
                // An actual arrival inside the acceptance window, or a distinct first hit, still wins.
                if (!clearsTarget && leastError - error <= FirstContactTieDistance && SameFirstContact(bestHit, hit))
                    return false;

                leastError = error;
                bestHit = hit;
                best = candidate;
                return clearsTarget;
            }
        }

        // Find the shortest normally-powered shot; where ordinary power cannot reach, choose
        // the least-power legal time. Exact angular range is a result, not a separate preset.
        static bool GetThrowTimes(Vector3 delta, float maxSpeed, float gravity, out int preferred,
            out int first, out int last)
        {
            float preferredSpeed = maxSpeed * StandardThrowRules.DefaultPower;
            float preferredSquared = preferredSpeed * preferredSpeed;
            float best = float.PositiveInfinity;
            int closest = 0;
            first = last = preferred = 0;
            float maxSquared = maxSpeed * maxSpeed;
            float step = AimTimeStep;
            float g = -gravity;
            int span = Mathf.Min(StandardThrowRules.PreviewMaxSteps * AimSamplesPerStep,
                Mathf.CeilToInt((maxSpeed + Mathf.Sqrt(maxSquared + 2f * g * Mathf.Max(0f, -delta.y))) / (g * step)) + 1);
            for (int i = 1; i <= span; i++)
            {
                Vector3 v = VelocityAtTime(delta, gravity, i * step);
                float power = v.sqrMagnitude;
                if (power > maxSquared || !StandardThrowRules.IsLegalWeaponVelocity(v)) continue;
                if (first == 0) first = i;
                last = i;
                if (power < best) { best = power; closest = i; }
                if (preferred == 0 && power <= preferredSquared) preferred = i;
            }
            if (preferred == 0) preferred = closest;
            return preferred != 0;
        }

        static bool SameFirstContact(BallisticHit a, BallisticHit b)
        {
            if (a.Kind != b.Kind || a.ObstacleId != b.ObstacleId || a.TerrainColliderId != b.TerrainColliderId
                || (a.Normal - b.Normal).sqrMagnitude > 1e-6f)
                return false;

            const float tieSquared = FirstContactTieDistance * FirstContactTieDistance;
            Vector3 witnessDelta = a.SurfacePoint - b.SurfacePoint;
            if (witnessDelta.sqrMagnitude <= tieSquared) return true;
            if (a.Kind != BallisticHitKind.Floor || a.TerrainColliderId == 0
                || (a.Point - b.Point).sqrMagnitude > tieSquared)
                return false;

            // A box sweeping one plane can return different corners of the same contact patch.
            // Compare the swept center and normal projections, not the witnesses' lateral separation.
            return Mathf.Abs(Vector3.Dot(witnessDelta, a.Normal)) <= FirstContactTieDistance
                && Mathf.Abs(Vector3.Dot(witnessDelta, b.Normal)) <= FirstContactTieDistance;
        }

        static float ThrowError(BattlePhysicsWorld world, Vector3 origin, Vector3 velocity, Vector3 target,
            Vector3 half, int crew, float gravity, Vector3 desiredNormal, Vector3[] samples,
            bool allowFloorProof, out BallisticHit hit)
        {
            if (!ThrowTrajectory.Simulate(world, origin, velocity, half, gravity, true, 0f, 0f,
                0, crew, samples, out _, out hit, out _))
                return float.PositiveInfinity;

            float error = Vector3.Distance(hit.SurfacePoint, target)
                + (desiredNormal.y > .65f && hit.Normal.y < .45f ? .75f : 0f);
            if (!allowFloorProof || error <= ClearTargetError || hit.Kind != BallisticHitKind.Floor
                || hit.TerrainColliderId == 0 || !FlatUp(hit.Normal) || !FlatUp(desiredNormal))
                return error;

            Vector3 bottom = hit.Point - Vector3.up * half.y;
            float centreError = Vector3.Distance(bottom, target);
            if (centreError > FirstContactTieDistance) return error;

            // PhysX may name any corner of the box contact patch, even on joined coplanar slabs.
            // Only accept the exact bottom centre if the live terrain also proves its local footing.
            return ProvesFlatFooting(world.TerrainCollision, target, bottom, half, hit) ? centreError : error;
        }

        static bool ArrivesOnDeck(BallisticHit hit, Vector3 point, Vector3 half) =>
            hit.Kind == BallisticHitKind.Floor && hit.TerrainColliderId != 0 && FlatUp(hit.Normal) &&
            Mathf.Abs(hit.SurfacePoint.y - point.y) <= FirstContactTieDistance &&
            (hit.Point - Vector3.up * half.y - point).sqrMagnitude <= 4f * StableDeckGrid * StableDeckGrid;

        static bool TryStableDeckPoint(Terrain.ITerrainCollision terrain, Vector3 point, int colliderId, out Vector3 stable)
        {
            const float guard = 3f * StableDeckGrid;
            stable = new Vector3(Mathf.Round(point.x / StableDeckGrid) * StableDeckGrid, point.y,
                Mathf.Round(point.z / StableDeckGrid) * StableDeckGrid);
            if (terrain == null || (stable - point).sqrMagnitude <= 1e-12f ||
                DeckColliderAt(terrain, point) != colliderId || DeckColliderAt(terrain, stable) != colliderId)
                return false;
            for (int x = -1; x <= 1; x += 2)
                for (int z = -1; z <= 1; z += 2)
                    if (DeckColliderAt(terrain, stable + new Vector3(x * guard, 0f, z * guard)) != colliderId)
                        return false;
            return true;
        }

        static int DeckColliderAt(Terrain.ITerrainCollision terrain, Vector3 point)
        {
            const float lift = .025f;
            if (!terrain.Raycast(point + Vector3.up * lift, Vector3.down, 2f * lift, out BallisticHit hit)
                || hit.Kind != BallisticHitKind.Floor || !FlatUp(hit.Normal)
                || Mathf.Abs(hit.SurfacePoint.y - point.y) > FirstContactTieDistance)
                return 0;
            return hit.TerrainColliderId;
        }

        static bool FlatUp(Vector3 normal) => (normal - Vector3.up).sqrMagnitude <= 1e-6f;

        /// <summary>同一平面上盒扫可报告任一角点。只在台面确实托住底面时用底心画准星，保留原始碰撞证据。</summary>
        public static Vector3 PreviewSurface(Terrain.ITerrainCollision terrain, BallisticHit hit, Vector3 half)
        {
            if (hit.Kind == BallisticHitKind.Floor && hit.TerrainColliderId != 0 && FlatUp(hit.Normal))
            {
                Vector3 bottom = hit.Point - Vector3.up * half.y;
                if (ProvesFlatFooting(terrain, bottom, bottom, half, hit)) return bottom;
            }
            return hit.SurfacePoint;
        }

        static bool CoversDeckPoint(Terrain.ITerrainCollision terrain, BallisticHit hit, Vector3 half, Vector3 target)
        {
            if (hit.Kind != BallisticHitKind.Floor || hit.TerrainColliderId == 0 || !FlatUp(hit.Normal))
                return false;
            Vector3 bottom = hit.Point - Vector3.up * half.y;
            Vector3 delta = target - bottom;
            return Mathf.Abs(delta.y) <= FirstContactTieDistance && delta.sqrMagnitude <= ClearTargetError * ClearTargetError
                && Mathf.Abs(delta.x) <= half.x && Mathf.Abs(delta.z) <= half.z
                && ProvesFlatFooting(terrain, target, bottom, half, hit);
        }

        static bool ProvesFlatFooting(Terrain.ITerrainCollision terrain, Vector3 target, Vector3 bottom,
            Vector3 half, BallisticHit hit)
        {
            Vector3 witness = hit.SurfacePoint;
            if (terrain == null || Mathf.Abs(witness.y - target.y) > FirstContactTieDistance
                || Mathf.Abs(witness.x - bottom.x) > half.x + FirstContactTieDistance
                || Mathf.Abs(witness.z - bottom.z) > half.z + FirstContactTieDistance)
                return false;

            int support = ColliderAt(target);
            if (support == 0 || ColliderAt(bottom) != support || ColliderAt(witness) != hit.TerrainColliderId)
                return false;

            bool IsDeck(Vector3 point)
            {
                int id = ColliderAt(point);
                return id == support || id == hit.TerrainColliderId;
            }

            bool checkTarget = (bottom - target).sqrMagnitude > FirstContactTieDistance * FirstContactTieDistance;
            for (int i = 1; i <= 3; i++)
                if (!IsDeck(Vector3.Lerp(bottom, witness, i * .25f))
                    || (checkTarget && !IsDeck(Vector3.Lerp(bottom, target, i * .25f)))) return false;
            for (int x = -1; x <= 1; x += 2)
                for (int z = -1; z <= 1; z += 2)
                    if (!IsDeck(bottom + new Vector3(x * half.x, 0f, z * half.z))) return false;
            return true;

            int ColliderAt(Vector3 point) =>
                DeckColliderAt(terrain, new Vector3(point.x, target.y, point.z));
        }
    }
}
