using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Terrain;
using CheckersBrawl.Data;
using NUnit.Framework;
using UnityEngine;

namespace CheckersBrawl.Tests.Battle
{
    public sealed class GullDeliveryRulesTests
    {
        static BattlePhysicsWorld Flat(bool cliff = false, bool lowWall = false, bool upperRoof = false)
        {
            var floor = new StaticBoxTerrain();
            floor.AddPlatform(2f, 2f, 28f, 22f, .5f);
            if (cliff) floor.AddPlatform(13f, 5f, 14f, 15f, 7.5f);
            if (lowWall) floor.AddPlatform(9.65f, 8f, 9.85f, 11f, .86f, .35f);
            if (upperRoof) floor.AddPlatform(5f, 5f, 8f, 15f, 3.5f, .4f);
            var world = new BattlePhysicsWorld();
            world.Configure(floor, -.5f, 32f, 22f);
            return world;
        }

        [Test]
        public void FlightStartsOverOwnerAndFollowsHeadingToBoundaryAboveCliff()
        {
            Vector3 owner = new Vector3(4f, .5f, 10f), click = new Vector3(9f, .5f, 10f);
            Assert.That(GullDeliveryRules.TryBuild(Flat(), owner, click, out var open), Is.True);
            Assert.That(GullDeliveryRules.TryBuild(Flat(cliff: true), owner, click, out var raised), Is.True);
            Assert.That(open.Length, Is.EqualTo(raised.Length));
            Assert.That(raised.At(15f).y, Is.GreaterThan(7.5f));
            Assert.That(open.At(2f).y, Is.EqualTo(open.At(9f).y).Within(.001));
            Assert.That(Vector3.Dot(open.Direction, Vector3.right), Is.EqualTo(1f).Within(.001));
            Assert.That(open.Start.x, Is.EqualTo(owner.x));
            Assert.That(open.Start.z, Is.EqualTo(owner.z));
            Assert.That(open.At(open.Length).x, Is.EqualTo(32f).Within(.001));
        }

        [TestCase(3f, 4f, 13f, 22f)]
        [TestCase(-3f, 4f, 0f, 15.333333f)]
        [TestCase(0f, -3f, 4f, 0f)]
        [TestCase(6f, 0f, 32f, 10f)]
        public void ObliqueAndAxisHeadingsStopAtFirstForwardEdge(float dx, float dz, float x, float z)
        {
            Vector3 owner = new Vector3(4f, .5f, 10f);
            Vector3 click = owner + new Vector3(dx, 12f, dz);
            Assert.That(GullDeliveryRules.TryBuild(Flat(), owner, click, out var pass), Is.True);
            var end = pass.At(pass.Length);
            Assert.That(end.x, Is.EqualTo(x).Within(.001));
            Assert.That(end.z, Is.EqualTo(z).Within(.001));
        }

        [Test]
        public void NearAndFarAimBothWorkButOutsideAndNoFloorCannotDrop()
        {
            var world = Flat();
            Vector3 owner = new Vector3(4f, .5f, 10f);
            Assert.That(GullDeliveryRules.TryBuild(world, owner, owner + Vector3.right, out _), Is.True);
            Assert.That(GullDeliveryRules.TryBuild(world, owner, owner + Vector3.right * 23f, out var pass), Is.True);
            Assert.That(pass.Direction, Is.EqualTo(Vector3.right));
            Assert.That(GullDeliveryRules.TryBuild(world, owner, owner, out _), Is.False);
            Assert.That(GullDeliveryRules.IsReleasePosition(pass, -.01f, world, out _, out _), Is.False);
            Assert.That(GullDeliveryRules.IsReleasePosition(pass, 10f, world, out _, out Vector3 floor), Is.True);
            Assert.That(floor.y, Is.EqualTo(.5f).Within(.01f));
            Assert.That(GullDeliveryRules.TryBuild(world, owner, new Vector3(-2f, .5f, 10f), out _), Is.False);
            Assert.That(FieldWeaponRules.Handles(WeaponId.Seagull), Is.True);
        }

        [Test]
        public void CargoOnlyHitsRoofBelowItAndCannotDeliverToWater()
        {
            var world = Flat(upperRoof: true);
            Assert.That(GullDeliveryRules.TryGround(world, new Vector3(7f, 7f, 8f), out var roof), Is.True);
            Assert.That(roof.y, Is.EqualTo(3.5f).Within(.01f));
            Assert.That(GullDeliveryRules.TryGround(world, new Vector3(7f, 2.8f, 8f), out var under), Is.True);
            Assert.That(under.y, Is.EqualTo(.5f).Within(.01f));
            Assert.That(GullDeliveryRules.TryGround(world, new Vector3(.5f, 7f, 8f), out _), Is.False);
        }

        [Test]
        public void LowObstacleAndHighTargetAreNotAffectedByCargoOnTheGround()
        {
            Vector3 impact = new Vector3(9.1f, .5f, 10f), other = new Vector3(10.2f, .5f, 10f);
            Assert.That(GullDeliveryRules.CanPulse(Flat(), impact, other), Is.True);
            Assert.That(GullDeliveryRules.CanPulse(Flat(lowWall: true), impact, other), Is.False);
            Assert.That(GullDeliveryRules.CanPulse(Flat(), impact, other + Vector3.up), Is.False);
            Assert.That(GullDeliveryRules.PulseRadius, Is.GreaterThan(3f));
            Assert.That(GullDeliveryRules.CanPulse(Flat(), impact, impact + Vector3.right *
                (GullDeliveryRules.PulseRadius - .01f)), Is.True);
            Assert.That(GullDeliveryRules.CanPulse(Flat(), impact, impact + Vector3.right *
                (GullDeliveryRules.PulseRadius + .01f)), Is.False);
        }
    }
}
