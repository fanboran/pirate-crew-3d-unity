using CheckersBrawl.Battle.Terrain;
using NUnit.Framework;
using UnityEngine;

namespace CheckersBrawl.Battle.Tests
{
    public sealed class PlayerPointAimRulesTests
    {
        const float G = StandardThrowRules.LaunchGravityY;
        const float Max = StandardThrowRules.MaxLaunchSpeed;
        readonly Vector3[] _arc = new Vector3[StandardThrowRules.PreviewMaxSteps];

        [Test]
        public void ExactTimeInverseUsesTheRealPartialSweep()
        {
            Vector3 delta = new Vector3(6f, 1.7f, -3f);
            const float duration = .513f;
            float step = LevelGeometry.FrameSeconds;
            int n = Mathf.FloorToInt(duration / step);
            Vector3 velocity = PointAimRules.VelocityAtTime(delta, G, duration);
            ThrowTrajectory.Predict(Vector3.zero, velocity, G, _arc, n + 1);
            Vector3 at = Vector3.Lerp(_arc[n - 1], _arc[n], (duration - n * step) / step);
            Assert.That(Vector3.Distance(at, delta), Is.LessThan(1e-4f));
        }

        [Test]
        public void NearLevelAndLowerShotsUseDifferentAnglesAndStayWithinTheSameEnvelope()
        {
            var lower = new PointAimSurface(new Vector3(10f, .3f, 10f), Vector3.up);
            var level = new PointAimSurface(new Vector3(10f, 4f, 10f), Vector3.up);
            var origin = new Vector3(4f, 4.8f, 10f);
            var half = Vector3.one * .5f;

            var nearby = PointAimRules.SelectThrow(null, origin, level, half, 0, Max, G, _arc,
                out Vector3 target, out bool clamped);
            Assert.IsFalse(clamped);
            Assert.That(target, Is.EqualTo(level.Point));
            Assert.That(nearby.magnitude, Is.LessThanOrEqualTo(Max * StandardThrowRules.DefaultPower));
            Assert.That(BallisticAimRules.ToThrowParams(nearby).ElevationDegrees, Is.GreaterThan(10f));

            var downward = PointAimRules.SelectThrow(null, origin, lower, half, 0, Max, G, _arc,
                out _, out clamped);
            Assert.IsFalse(clamped);
            Assert.That(downward.y, Is.LessThan(0f));

            var unreachable = new PointAimSurface(level.Point + Vector3.right * 80f, Vector3.up);
            var boundary = PointAimRules.SelectThrow(null, origin, unreachable, half, 0, Max, G, _arc,
                out Vector3 cap, out clamped);
            Assert.IsTrue(clamped);
            Assert.That(boundary.magnitude, Is.LessThanOrEqualTo(Max + .0001f));
            Assert.That(cap.x - origin.x, Is.InRange(29f, 31f));
        }

        [Test]
        public void DropDirectlyUnderfootRetainsMinimumLiftAndARealApex()
        {
            var terrain = new StaticBoxTerrain();
            terrain.AddPlatform(1f, 1f, 9f, 9f, 3f);
            var world = new BattlePhysicsWorld();
            world.Configure(terrain, -1f, 12f, 12f);
            var body = new Vector3(.3f, .25f, .3f);
            var start = new Vector3(4f, 3.25f, 4f);
            var v = PointAimRules.SelectJump(world, start, start + Vector3.down, body, 0, _arc);
            Assert.AreEqual(JumpRules.MinDownwardJumpUpVelocity, v.y, .001f);
            Assert.IsTrue(JumpRules.PredictLanding(world, start, v, body, 0, _arc,
                out _, out var hit, out float time, out _));
            Assert.That(_arc[3].y, Is.GreaterThan(start.y + .4f));
            Assert.That(time, Is.EqualTo(9 * LevelGeometry.FrameSeconds).Within(.001f));
            Assert.That(Vector3.Distance(hit.Point, start), Is.LessThan(.003f));
        }

        [Test]
        public void ShortRaisedShelfChoosesRealClearanceRatherThanHittingTheFrontWall()
        {
            var terrain = new StaticBoxTerrain();
            terrain.AddPlatform(1f, 6f, 6.2f, 16f, 3f);
            terrain.AddPlatform(7.2f, 6f, 13f, 16f, 5.1f);
            var world = new BattlePhysicsWorld();
            world.Configure(terrain, -1f, 35f, 35f);
            var half = new Vector3(.38f, .42f, .38f);
            Vector3 start = new Vector3(5f, 3f + half.y, 12f);
            Vector3 target = new Vector3(10.5f, 5.1f, 12f);

            Vector3 old = JumpRules.LaunchVelocity(start, target + Vector3.up * half.y);
            Assert.That(JumpRules.PredictLanding(world, start, old, half, 0, _arc,
                out _, out BallisticHit blockedHit, out _, out bool blocked), Is.True);
            Assert.That(blocked || Vector3.Distance(blockedHit.SurfacePoint, target) > .6f, Is.True,
                "R22 low/continuous solution must fail this exact lip.");
            Vector3 aimed = PointAimRules.SelectJump(world, start, target, half, 0, _arc);
            Assert.That(JumpRules.PredictLanding(world, start, aimed, half, 0, _arc,
                out _, out BallisticHit hit, out _, out blocked), Is.True);
            Assert.That(hit.Kind, Is.EqualTo(BallisticHitKind.Floor));
            Assert.That(blocked, Is.False);
            Assert.That(Vector3.Distance(hit.SurfacePoint, target), Is.LessThan(.35f));
            Assert.That(aimed.magnitude, Is.LessThan(JumpRules.MaxLaunchSpeed * 1.05f));
        }

        [TestCase(.432f, .00025f, false, .41f)]
        [TestCase(.432f, -.00025f, false, .41f)]
        [TestCase(.4002f, .0004f, false, .77f)]
        [TestCase(.432f, .00025f, true, .77f)]
        public void AlternativeOnlyBreaksAFirstContactTieForARealChange(
            float miss, float witnessImprovement, bool differentPoint, float expectedFlightTime)
        {
            // Same game-anchor distances as a short diagonal cross-bank throw. The floor fixture
            // isolates the witness point, not Unity's mesh query or the actual map.
            var origin = new Vector3(48.8384666f, 6.252f, 24.0905342f);
            var point = new Vector3(43.8887177f, 5f, 29.0402832f);
            var aim = new PointAimSurface(point, Vector3.up);
            var half = Vector3.one * .5f;
            var world = new BattlePhysicsWorld();
            world.Configure(new FloorWitness((high, hit) =>
            {
                float error = high ? miss - witnessImprovement : miss;
                var direction = high && differentPoint ? Vector3.right : Vector3.forward;
                return new BallisticHit(hit.Kind, hit.TimeFraction, hit.Point, point + direction * error, hit.Normal);
            }), -1f, 80f, 80f);

            Vector3 expected = PointAimRules.VelocityAtTime(point + Vector3.up * half.y - origin, G, expectedFlightTime);
            Vector3 selected = PointAimRules.SelectThrow(world, origin, aim, half, 0, Max, G, _arc,
                out Vector3 aimed, out bool clamped);

            Assert.That(aimed, Is.EqualTo(point));
            Assert.That(clamped, Is.False);
            Assert.That(Vector3.Distance(selected, expected), Is.LessThan(.002f));
        }

        [TestCase(17, 0f, 0f, .41f)]
        [TestCase(19, 0f, 0f, .77f)]
        [TestCase(17, .002f, 0f, .77f)]
        [TestCase(17, 0f, .002f, .77f)]
        public void SameNativeFloorDoesNotChangeArcWhenPhysicsReportsAnotherCorner(
            int highCollider, float highPlaneOffset, float highCentreOffset, float expectedTime)
        {
            // Real R63 inputs/witnesses: the reported points are on different corners
            // of one swept body on one flat bank, not two different landing positions.
            var origin = new Vector3(48.8384666f, 6.252f, 24.0905342f);
            var target = new Vector3(43.8887138f, 5f, 29.0402832f);
            var half = Vector3.one * .5f;
            var world = new BattlePhysicsWorld();
            world.Configure(new FloorWitness((high, hit) =>
            {
                var corner = high ? new Vector3(43.896946f, 5f + highPlaneOffset, 29.4719658f)
                    : new Vector3(43.45697f, 5f, 29.03199f);
                Vector3 centre = hit.Point + (high ? Vector3.right * highCentreOffset : Vector3.zero);
                return new BallisticHit(hit.Kind, hit.TimeFraction, centre, corner, hit.Normal,
                    terrainColliderId: high ? highCollider : 17);
            }), -1f, 80f, 80f);

            Vector3 expected = PointAimRules.VelocityAtTime(target + half.y * Vector3.up - origin, G, expectedTime);
            Vector3 chosen = PointAimRules.SelectThrow(world, origin, new PointAimSurface(target, Vector3.up),
                half, 0, Max, G, _arc, out _, out bool clamped);
            Assert.IsFalse(clamped);
            Assert.That(Vector3.Distance(chosen, expected), Is.LessThan(.002f));
        }

        [TestCase(false, false, 0f, .41f)]
        [TestCase(true, false, 0f, 1.13f)]
        [TestCase(false, true, 0f, 1.13f)]
        [TestCase(false, false, .004f, 1.13f)]
        public void OnlyProvenLocalFlatFootingIgnoresCornerDistanceForTheClearWindow(
            bool openSeam, bool exposedCorner, float centreOffset, float expectedTime)
        {
            // R71: the same floor centre, but one sampled witness clears .40 and another does not.
            var origin = new Vector3(48.83997f, 6.252f, 24.0899963f);
            var target = new Vector3(43.88869f, 5f, 29.04029f);
            var half = Vector3.one * .5f;
            int TerrainUnder(Vector3 surface)
            {
                Vector3 delta = surface - target;
                if (openSeam && delta.z > .18f && delta.z < .25f && Mathf.Abs(delta.x) < .05f) return 0;
                if (exposedCorner && delta.x < -.4f && delta.z < -.4f) return 0;
                return delta.z >= .40f ? 17 : 31; // two separate coplanar supports at a real seam
            }

            var world = new BattlePhysicsWorld();
            world.Configure(new FloorWitness((high, hit) =>
            {
                var witness = high ? new Vector3(43.6769562f, 5f, 29.2519779f)
                    : new Vector3(43.896946f, 5f, 29.4719658f);
                var centre = hit.Point + (high ? Vector3.zero : Vector3.right * centreOffset);
                return new BallisticHit(hit.Kind, hit.TimeFraction, centre, witness, hit.Normal,
                    terrainColliderId: TerrainUnder(witness));
            }, TerrainUnder, alternativeStep: .175f), -1f, 80f, 80f);

            Vector3 expected = PointAimRules.VelocityAtTime(target + half.y * Vector3.up - origin, G, expectedTime);
            Vector3 chosen = PointAimRules.SelectThrow(world, origin, new PointAimSurface(target, Vector3.up),
                half, 0, Max, G, _arc, out _, out bool clamped);
            Assert.IsFalse(clamped);
            Assert.That(Vector3.Distance(chosen, expected), Is.LessThan(.002f));
        }

        // Opening seats and interior points from the L7/L6 board outlines. The fixture
        // isolates the final flat deck and records the launch after manual parameter conversion.
        [TestCase(24.858f, 2.5f, 12.413f, 53.893f, 1f, 24.144f)]
        [TestCase(34.9f, 7.5f, 42.7f, 65.9105f, 6f, 47.0582f)]
        public void CoveredDeckAtRangeLimitUsesTheActualReleasedFootprint(
            float x, float y, float z, float tx, float ty, float tz)
        {
            var origin = StandardThrowRules.ThrowOrigin(new Vector3(x, y, z));
            var point = new Vector3(tx, ty, tz);
            var half = Vector3.one * .5f;
            var world = new BattlePhysicsWorld();
            world.Configure(new FloorWitness((_, h) => new BallisticHit(h.Kind, h.TimeFraction,
                h.Point, h.SurfacePoint + Vector3.forward * .42f, h.Normal, terrainColliderId: 17),
                _ => 17, height: ty), -.4f, 80f, 80f);
            Vector3 aim = PointAimRules.SelectThrow(world, origin, new PointAimSurface(point, Vector3.up),
                half, 0, Max, G, _arc, out var target, out bool clamped);
            Assert.IsTrue(StandardThrowRules.TryReadWeaponParams(aim, out var selected));
            Vector3 release = StandardThrowRules.LaunchVelocity(selected);
            Assert.That(release.magnitude, Is.LessThanOrEqualTo(Max + .0001f));
            Assert.IsTrue(ThrowTrajectory.Simulate(world, origin, release, half, G, true, 0f, 0f, 0, 0,
                _arc, out _, out var hit, out _));
            Vector3 bottom = hit.Point - Vector3.up * half.y;
            Assert.That(Vector3.Distance(bottom, point), Is.InRange(.15f, .25f));
            Assert.IsFalse(clamped, "出手参数回算后实际已压在选中平面内，不应再标超程。");
            Assert.AreEqual(point, target);

            var further = point + Vector3.right;
            PointAimRules.SelectThrow(world, origin, new PointAimSurface(further, Vector3.up),
                half, 0, Max, G, _arc, out _, out bool beyond);
            Assert.IsTrue(beyond);

            // An unsupported gap between the centre and pointer invalidates that proof.
            float gap = (bottom.x + point.x) * .5f;
            world.Configure(new FloorWitness((_, h) => new BallisticHit(h.Kind, h.TimeFraction,
                h.Point, h.SurfacePoint, h.Normal, terrainColliderId: 17),
                at => Mathf.Abs(at.x - gap) < .025f ? 0 : 17, height: ty), -.4f, 80f, 80f);
            PointAimRules.SelectThrow(world, origin, new PointAimSurface(point, Vector3.up),
                half, 0, Max, G, _arc, out _, out bool unsupported);
            Assert.IsTrue(unsupported);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void SwitchyardFlatMarkerIgnoresAlternatingContactCornersOnlyWithSupport(bool lostSupport)
        {
            Vector3 bottom = new Vector3(25.4945f, 1.625f, 25.4945f); // L7 转接台
            var terrain = new FloorWitness((_, h) => h,
                p => lostSupport && p.x < bottom.x - .45f ? 0 : 17, height: bottom.y);
            Vector3 half = Vector3.one * .5f;
            for (int i = -1; i <= 1; i += 2)
            {
                Vector3 corner = bottom + Vector3.forward * (i * .43f);
                var hit = new BallisticHit(BallisticHitKind.Floor, .25f, bottom + Vector3.up * half.y,
                    corner, Vector3.up, terrainColliderId: 17);
                Assert.AreEqual(lostSupport ? corner : bottom, PointAimRules.PreviewSurface(terrain, hit, half));
                Assert.AreEqual(corner, hit.SurfacePoint);
            }
        }

        sealed class FloorWitness : ITerrainCollision
        {
            readonly FlatPlaneTerrain _floor;
            readonly System.Func<bool, BallisticHit, BallisticHit> _reportContact;
            readonly System.Func<Vector3, int> _terrainUnder;
            readonly float _alternativeStep;

            public FloorWitness(System.Func<bool, BallisticHit, BallisticHit> reportContact,
                System.Func<Vector3, int> terrainUnder = null, float alternativeStep = .257f, float height = 5f)
            {
                _floor = new FlatPlaneTerrain(height);
                _reportContact = reportContact;
                _terrainUnder = terrainUnder;
                _alternativeStep = alternativeStep;
            }

            public float MaxHeight => _floor.MaxHeight;
            public bool Raycast(Vector3 p, Vector3 dir, float distance, out BallisticHit hit)
            {
                if (!_floor.Raycast(p, dir, distance, out hit)) return false;
                if (_terrainUnder == null) return true;
                int id = _terrainUnder(hit.SurfacePoint);
                if (id == 0) return false;
                hit = new BallisticHit(hit.Kind, hit.TimeFraction, hit.Point, hit.SurfacePoint, hit.Normal,
                    terrainColliderId: id);
                return true;
            }
            public bool SampleTopY(float x, float z, float fromY, out float y) =>
                _floor.SampleTopY(x, z, fromY, out y);

            public bool BoxCast(Vector3 p0, Vector3 p1, Vector3 half, out BallisticHit hit)
            {
                if (!_floor.BoxCast(p0, p1, half, out hit)) return false;
                float step = Mathf.Abs(p1.x - p0.x);
                bool highAlternative = Mathf.Abs(step - _alternativeStep) < .012f;
                hit = _reportContact(highAlternative, hit);
                return true;
            }
        }


        [Test]
        public void ManualAimCanSelectFortyFiveDegreesWithoutBecomingARequiredPreset()
        {
            var initial = StandardThrowRules.Initial(20f);
            var at45 = StandardThrowRules.Advance(initial, 0, 1, 0,
                (45f - initial.ElevationDegrees) / StandardThrowRules.ElevationRateDegreesPerSecond);
            var v = StandardThrowRules.LaunchVelocity(at45);
            Assert.That(at45.ElevationDegrees, Is.EqualTo(45f).Within(.001f));
            Assert.That(v.y, Is.EqualTo(new Vector2(v.x, v.z).magnitude).Within(.001f));
            var steeper = StandardThrowRules.Advance(at45, 0, 1, 0, .4f);
            Assert.That(steeper.ElevationDegrees, Is.GreaterThan(45f));
        }
    }
}
