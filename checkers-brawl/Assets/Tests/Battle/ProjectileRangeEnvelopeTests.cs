using System;
using CheckersBrawl.Battle.Terrain;
using CheckersBrawl.Data;
using NUnit.Framework;
using UnityEngine;

namespace CheckersBrawl.Battle.Tests
{
    /// <summary>Controlled experiment using the actual fixed-step collision and the standard game projectile.</summary>
    public sealed class ProjectileRangeEnvelopeTests
    {
        const float Top = 2f;
        const float G = StandardThrowRules.LaunchGravityY;
        readonly Vector3[] _samples = new Vector3[StandardThrowRules.PreviewMaxSteps];
        readonly ProjectileProfile _profile = ProjectileProfile.FromStats(WeaponCatalog.Get(WeaponId.Cannonball));
        Vector3 Half => new Vector3(_profile.HalfWidth, _profile.HalfHeight, _profile.HalfDepth);
        float Limit => _profile.TwangMax;
        float Gravity => G * _profile.GravityScale;

        [TestCase(false)]
        [TestCase(true)]
        public void FlatBoardCompareLegacyLowAutoAndManualFortyFive(bool equalCenterHeight)
        {
            var world = Floor();
            var origin = equalCenterHeight
                ? new Vector3(12, Top + Half.y, 48)
                : StandardThrowRules.ThrowOrigin(new Vector3(12, Top, 48));
            float centerHeightDifference = Top + Half.y - origin.y;
            float theory = Limit / -Gravity * Mathf.Sqrt(Limit * Limit - 2 * -Gravity * centerHeightDifference);
            Vector3 manual = StandardThrowRules.LaunchVelocity(new ThrowParams(90f, 45f, 1f));
            BallisticHit manualHit = Trace(world, origin, manual, out var manualT);
            Assert.AreEqual(BallisticHitKind.Floor, manualHit.Kind);
            float manualRange = manualHit.SurfacePoint.x - origin.x;
            Assert.That(manualRange, Is.InRange(theory - Limit * LevelGeometry.FrameSeconds, theory + .05f));
            float oldBest = 0f, newBest = 0f;
            TestContext.WriteLine(FormattableString.Invariant(
                $"[RANGE] centerAligned={equalCenterHeight} head={origin.y:F3} bodyHalfY={Half.y:F3} ideal={theory:F3} manual45={manualRange:F3}m @ {manualT:F2}s"));
            foreach (float d in new[] { 6f, 12f, 22f, 28f, 29.4f, 30f, 30.8f, 31.5f, 36f, 55f })
            {
                // Same shooter, yaw, object, terrain and simulation; only the release legacy/new source differs.
                Vector3 surface = origin + Vector3.right * d;
                surface.y = Top;
                Vector3 legacyAim = BallisticAimRules.ClampToReachable(origin, surface, Limit, Gravity, out bool oldClamped);
                Assert.IsTrue(BallisticAimRules.TrySolveVelocity(origin, legacyAim, Limit, Gravity, out var oldV));
                var newV = PointAimRules.SelectThrow(world, origin, new PointAimSurface(surface, Vector3.up),
                    Half, 0, Limit, Gravity, _samples, out var newAim, out bool newClamped);
                BallisticHit oldHit = Trace(world, origin, oldV, out float oldT);
                BallisticHit newHit = Trace(world, origin, newV, out float newT);
                Assert.AreEqual(BallisticHitKind.Floor, oldHit.Kind);
                Assert.AreEqual(BallisticHitKind.Floor, newHit.Kind);
                Assert.That(newV.magnitude, Is.LessThanOrEqualTo(Limit + .0001f));
                float oldDist = oldHit.SurfacePoint.x - origin.x, newDist = newHit.SurfacePoint.x - origin.x;
                oldBest = Mathf.Max(oldBest, oldDist);
                newBest = Mathf.Max(newBest, newDist);
                TestContext.WriteLine(FormattableString.Invariant(
                    $"[RANGE] want={d:F2} oldAngle={Pitch(oldV):F2} oldClamp={oldClamped} oldLand={oldDist:F3} t={oldT:F2} newAngle={Pitch(newV):F2} newSpeed={newV.magnitude:F2} newClamp={newClamped} newLand={newDist:F3} t={newT:F2}"));
                if (d == 6f) Assert.That(Pitch(oldV), Is.LessThan(10f), "旧近距确实很平。");
                if (d == 55f)
                {
                    Assert.That(Pitch(oldV), Is.GreaterThan(40f), "旧低解不是固定低角，到理论边缘时两支会合。");
                    Assert.IsTrue(oldClamped && newClamped);
                    Assert.That(Mathf.Abs(newDist - (newAim.x - origin.x)), Is.LessThan(.12f),
                        "红色夹距标的是按现行碰撞实际能够到达的位置。");
                }
                if (d == 28f)
                    Assert.That(Mathf.Abs(newDist - d), Is.LessThan(.15f));
            }
            TestContext.WriteLine(FormattableString.Invariant($"[RANGE] ideal={theory:F3} bestOld={oldBest:F3} bestAuto={newBest:F3} manual45={manualRange:F3}"));
            Assert.That(oldBest, Is.GreaterThan(theory * .88f),
                "无障碍满速低解不能被描述成严重丢失理论射程。");
            Assert.That(newBest, Is.GreaterThanOrEqualTo(oldBest));
            Assert.That(newBest, Is.InRange(theory - Limit * LevelGeometry.FrameSeconds, theory + .08f));
            Assert.That(Mathf.Abs(newBest - manualRange), Is.LessThan(.45f));
        }

        [Test]
        public void AutoCanReverseActualManualFortyFiveImpactUsingOnlyLegalParameters()
        {
            const float dt = LevelGeometry.FrameSeconds;
            var origin = StandardThrowRules.ThrowOrigin(new Vector3(12, Top, 48));
            var world = Floor();
            Vector3 manual = StandardThrowRules.LaunchVelocity(new ThrowParams(90f, 45f, 1f));
            Vector3 manualSurface = Trace(world, origin, manual, out _).SurfacePoint;
            Vector3 automatic = PointAimRules.SelectThrow(world, origin, new PointAimSurface(manualSurface, Vector3.up),
                Half, 0, Limit, Gravity, _samples, out _, out bool clamped);
            Assert.That(clamped, Is.False, "实际手动可达的点不能被智能模式当成更小的射程。");
            Assert.That(StandardThrowRules.TryReadWeaponParams(automatic, out var parameters), Is.True);
            Vector3 autoSurface = Trace(world, origin, StandardThrowRules.LaunchVelocity(parameters), out _).SurfacePoint;
            Assert.That(Vector3.Distance(manualSurface, autoSurface), Is.LessThan(.08f));
            TestContext.WriteLine(FormattableString.Invariant(
                $"[RANGE] manual impact replay dt={dt:F2} manualPitch=45.00 autoPitch={parameters.ElevationDegrees:F3} autoPower={parameters.Power:F5} error={Vector3.Distance(autoSurface, manualSurface):F5}m"));
        }

        [Test]
        public void PlayerAndAiCanExpressExistingDownhillThrowsButNeitherGetsANinetyDegreeShortcut()
        {
            Vector3 origin = new Vector3(10f, 8f, 10f);
            Vector3 floor = new Vector3(14f, 2f, 10f);
            var v = PointAimRules.SelectThrow(null, origin, new PointAimSurface(floor, Vector3.up),
                Half, 0, Limit, Gravity, _samples, out _, out bool clamped);
            Assert.IsFalse(clamped);
            Assert.IsTrue(StandardThrowRules.TryReadWeaponParams(v, out var automatic));
            Assert.Less(automatic.ElevationDegrees, 0f);
            Assert.IsTrue(BallisticAimRules.TrySolveWeaponVelocity(origin, floor, Limit, Gravity, out var ai));
            Assert.IsTrue(StandardThrowRules.TryReadWeaponParams(ai, out var choice));
            Assert.Less(choice.ElevationDegrees, 0f);
            var manual = StandardThrowRules.Advance(StandardThrowRules.Initial(90f), 0, -1, 0, 2f, weapon: true);
            Assert.Less(manual.ElevationDegrees, 0f);
            Vector3 nearVertical = PointAimRules.SelectThrow(null, origin,
                new PointAimSurface(origin + Vector3.up * 25f, Vector3.up),
                Half, 0, Limit, Gravity, _samples, out _, out clamped);
            Assert.IsTrue(clamped);
            Assert.IsTrue(StandardThrowRules.TryReadWeaponParams(nearVertical, out _));
            Assert.IsFalse(BallisticAimRules.TrySolveWeaponVelocity(origin, origin + Vector3.up * 4f,
                Limit, Gravity, out _));
        }

        [Test]
        public void NearbyFrontLipCanMakeOldFullPowerFallFarShortOfIdenticalTarget()
        {
            var origin = StandardThrowRules.ThrowOrigin(new Vector3(12, Top, 48));
            var want = new Vector3(22, Top, 48);
            var clear = Floor();
            var blocked = Floor(wall: true);
            Assert.IsTrue(BallisticAimRules.TrySolveVelocity(origin, want, Limit, Gravity, out Vector3 low));
            BallisticHit clearHit = Trace(clear, origin, low, out _);
            BallisticHit oldHit = Trace(blocked, origin, low, out _);
            Vector3 auto = PointAimRules.SelectThrow(blocked, origin, new PointAimSurface(want, Vector3.up),
                Half, 0, Limit, Gravity, _samples, out var aim, out bool clamped);
            BallisticHit newHit = Trace(blocked, origin, auto, out _);
            TestContext.WriteLine(FormattableString.Invariant(
                $"[RANGE] front lip wanted=10.00m oldClear={clearHit.SurfacePoint.x - origin.x:F3}m oldBlocked={oldHit.Kind}/{oldHit.SurfacePoint.x - origin.x:F3}m auto={newHit.Kind}/{newHit.SurfacePoint.x - origin.x:F3}m oldAngle={Pitch(low):F2} newAngle={Pitch(auto):F2}"));
            Assert.That(clearHit.SurfacePoint.x - origin.x, Is.GreaterThan(7f));
            Assert.That(oldHit.Kind, Is.EqualTo(BallisticHitKind.Wall));
            Assert.That(oldHit.SurfacePoint.x - origin.x, Is.LessThan(4f));
            Assert.That(newHit.Kind, Is.EqualTo(BallisticHitKind.Floor));
            Assert.That(Vector3.Distance(newHit.SurfacePoint, want), Is.LessThan(.22f));
            Assert.IsFalse(clamped);
            Assert.That(aim, Is.EqualTo(want));
            Assert.That(auto.magnitude, Is.LessThan(Limit));
        }

        static BattlePhysicsWorld Floor(bool wall = false)
        {
            var terrain = new StaticBoxTerrain();
            terrain.AddPlatform(0, 0, 90, 90, Top);
            if (wall) terrain.AddPlatform(15f, 45f, 16.4f, 51f, 4.25f);
            var world = new BattlePhysicsWorld();
            world.Configure(terrain, -1f, 90f, 90f);
            return world;
        }

        BallisticHit Trace(BattlePhysicsWorld world, Vector3 origin, Vector3 v, out float seconds)
        {
            Assert.IsTrue(ThrowTrajectory.Simulate(world, origin, v, Half, Gravity, true, 0f, 0f,
                0, 0, _samples, out _, out var hit, out seconds));
            return hit;
        }

        static float Pitch(Vector3 velocity) => Mathf.Atan2(velocity.y,
            new Vector2(velocity.x, velocity.z).magnitude) * Mathf.Rad2Deg;
    }
}
