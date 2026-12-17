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

        public static Vector3 SelectJump(BattlePhysicsWorld world, Vector3 origin, Vector3 surface,
            Vector3 half, int crew, Vector3[] samples)
        {
            Vector3 target = surface + Vector3.up * half.y;
            Vector3 delta = target - origin;
            Vector3 normal = JumpRules.LaunchVelocity(origin, target);
            float distance = new Vector2(delta.x, delta.z).magnitude;
            float normalTime = distance > .001f
                ? distance / new Vector2(normal.x, normal.z).magnitude : JumpRules.FlightTimeForDistance(distance);
            Vector3 best = VelocityAtTime(delta, StandardThrowRules.LaunchGravityY, normalTime);
            // Picking straight down has no XZ flight time to recover. The inverse at
            // MinFlightTime must respect the same minimum lift as every later candidate.
            best.y = Mathf.Max(JumpRules.MinDownwardJumpUpVelocity, best.y);
            float leastError = JumpError(world, origin, best, surface, half, crew, samples);
            if (leastError <= ClearTargetError || world == null) return best;
            // Do not create a more powerful jump to bypass a cliff. Prefer reallocating the
            // existing launch to lift when the intended platform is actually reachable.
            float limit = Mathf.Max(normal.magnitude, JumpRules.MaxLaunchSpeed * 1.05f);
            for (int i = 1; i <= 5; i++)
            {
                Vector3 candidate = VelocityAtTime(delta, StandardThrowRules.LaunchGravityY,
                    normalTime + i * 2 * LevelGeometry.FrameSeconds);
                if (candidate.sqrMagnitude > limit * limit || candidate.y < JumpRules.MinDownwardJumpUpVelocity)
                    continue;
                float error = JumpError(world, origin, candidate, surface, half, crew, samples);
                if (error >= leastError) continue;
                best = candidate;
                leastError = error;
                if (error <= ClearTargetError) break;
            }
            return best;
        }

        static float JumpError(BattlePhysicsWorld world, Vector3 origin, Vector3 velocity, Vector3 target,
            Vector3 half, int crew, Vector3[] samples)
        {
            if (!JumpRules.PredictLanding(world, origin, velocity, half, crew, samples,
                out _, out var hit, out _, out bool blocked) ||
                (hit.Kind != BallisticHitKind.Floor && hit.Kind != BallisticHitKind.Obstacle))
                return float.PositiveInfinity;
            return Vector3.Distance(hit.SurfacePoint, target) + (blocked ? 1f : 0f);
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

            int ColliderAt(Vector3 point)
            {
                const float lift = .025f;
                point.y = target.y;
                if (!terrain.Raycast(point + Vector3.up * lift, Vector3.down, 2f * lift, out BallisticHit supportingHit)
                    || supportingHit.Kind != BallisticHitKind.Floor || !FlatUp(supportingHit.Normal)
                    || Mathf.Abs(supportingHit.SurfacePoint.y - target.y) > FirstContactTieDistance)
                    return 0;
                return supportingHit.TerrainColliderId;
            }
        }
    }
}
