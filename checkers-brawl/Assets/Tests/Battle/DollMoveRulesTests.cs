using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Terrain;
using CheckersBrawl.Data;
using NUnit.Framework;
using UnityEngine;

namespace CheckersBrawl.Tests.Battle
{
    public sealed class DollMoveRulesTests
    {
        static readonly Vector3 Pawn = new Vector3(.28f, .78f, .28f);

        static BattlePhysicsWorld World(bool wall = false)
        {
            var terrain = new StaticBoxTerrain();
            terrain.AddPlatform(2f, 2f, 7.2f, 15f, 5f, 2f); // Starting shelf, actual lower landing is separate.
            terrain.AddPlatform(9f, 2f, 19f, 15f, 2f, 1f);
            if (wall) terrain.AddPlatform(7.4f, 2f, 8.3f, 15f, 13f, 10f);
            var world = new BattlePhysicsWorld();
            world.Configure(terrain, -.4f, 24f, 24f);
            return world;
        }

        static Vector3 Origin => new Vector3(6f, 5f + Pawn.y + .01f, 8f);

        [Test]
        public void DescendsOntoTheLowerTerraceRatherThanTeleporting()
        {
            var samples = new Vector3[DollMoveRules.MaxSteps];
            Assert.That(DollMoveRules.TryBuild(World(), 4, Origin, Pawn, new Vector3(11.8f, 2f, 8f),
                samples, out var p), Is.True);
            Assert.That(p.Destination.Kind, Is.EqualTo(BallisticHitKind.Floor));
            Assert.That(p.Destination.SurfacePoint.y, Is.EqualTo(2f).Within(.05f));
            Assert.That(p.Seconds, Is.GreaterThan(.5f));
            Assert.That(samples[0].y, Is.GreaterThan(Origin.y));
            Assert.That(samples[p.SampleCount - 1].y, Is.LessThan(Origin.y));
        }

        [Test]
        public void AHighWallMakesTheConfirmInvalid()
        {
            Assert.That(DollMoveRules.TryBuild(World(wall: true), 4, Origin, Pawn,
                new Vector3(11.8f, 2f, 8f), new Vector3[DollMoveRules.MaxSteps], out _), Is.False);
        }

        [Test]
        public void OnlyAChosenWaterLandingCanProduceAFall()
        {
            var world = World();
            Assert.That(DollMoveRules.TryBuild(world, 4, Origin, Pawn,
                new Vector3(6f, 0f, 18.1f), new Vector3[DollMoveRules.MaxSteps], out _), Is.False);
            Assert.That(DollMoveRules.TryBuild(world, 4, new Vector3(6f, Origin.y, 13.5f), Pawn,
                new Vector3(6f, -.4f, 19f), new Vector3[DollMoveRules.MaxSteps], out var p), Is.True);
            Assert.That(p.Destination.Kind, Is.EqualTo(BallisticHitKind.Water));
        }

        [Test]
        public void CannotSpendOnAnOverlongOrTooHighDisplacement()
        {
            var world = World();
            var samples = new Vector3[DollMoveRules.MaxSteps];
            Assert.That(DollMoveRules.TryBuild(world, 4, Origin, Pawn, new Vector3(18f, 2f, 8f),
                samples, out _), Is.False);
            Assert.That(DollMoveRules.TryBuild(world, 4, new Vector3(10f, 2.79f, 8f), Pawn,
                new Vector3(6f, 5f, 8f), samples, out _), Is.False);
            Assert.That(DollMoveRules.CanLink(Origin, Origin + Vector3.up * 16.01f), Is.False);
            Assert.That(FieldWeaponRules.Handles(WeaponId.VoodooDoll), Is.True);
            Assert.That(FieldWeaponRules.TryBuild(world, WeaponId.VoodooDoll, Origin,
                new Vector3(11f, 2f, 8f), out _), Is.False);
        }
    }
}
