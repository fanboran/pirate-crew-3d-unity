using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Terrain;
using NUnit.Framework;
using UnityEngine;

namespace CheckersBrawl.Tests.Battle
{
    public sealed class CherrySplitRulesTests
    {
        static BattlePhysicsWorld World(bool barrier = false, bool water = false)
        {
            var terrain = new StaticBoxTerrain();
            terrain.AddPlatform(2f, water ? 9.8f : 2f, 24f, 20f, 2f);
            if (barrier) terrain.AddPlatform(9f, 8.0f, 12f, 8.3f, 4f);
            var world = new BattlePhysicsWorld();
            world.Configure(terrain, -.35f, 28f, 26f);
            return world;
        }

        static CherrySplitRules.Result Until(BattlePhysicsWorld world, ref CherrySplitRules.Traveler fruit,
            out BallisticHit hit)
        {
            hit = BallisticHit.None;
            for (int i = 0; i < 50; i++)
            {
                var outcome = CherrySplitRules.Advance(world, ref fruit, LevelGeometry.FrameSeconds, -99, out hit);
                if (outcome != CherrySplitRules.Result.Moving) return outcome;
            }
            Assert.Fail("a fruit outlived its bound");
            return CherrySplitRules.Result.Exhausted;
        }

        [Test]
        public void TwoDifferentFruitsChooseOppositeBranchesOnRealFloor()
        {
            var world = World();
            Assert.That(CherrySplitRules.TryInitialPosition(world, new Vector3(10f, 2f, 10f), out var root), Is.True);
            CherrySplitRules.Split(Vector3.right, out var red, out var mint);
            Assert.That(Vector3.Dot(red.Heading, mint.Heading), Is.LessThan(-.7f));
            Assert.That(red.Push, Is.GreaterThan(mint.Push));
            Assert.That(red.Damage, Is.GreaterThan(mint.Damage));
            var a = new CherrySplitRules.Traveler(root, red);
            var b = new CherrySplitRules.Traveler(root, mint);
            Assert.That(Until(world, ref a, out _), Is.EqualTo(CherrySplitRules.Result.Exhausted));
            Assert.That(Until(world, ref b, out _), Is.EqualTo(CherrySplitRules.Result.Exhausted));
            Assert.That(a.Position.z, Is.LessThan(root.z - 1f));
            Assert.That(b.Position.z, Is.GreaterThan(root.z + 1f));
            Assert.That(a.Distance, Is.GreaterThan(b.Distance));
            Assert.That(a.Position.y, Is.EqualTo(root.y).Within(.08f));
        }

        [Test]
        public void WallTerminatesOnlyTheBranchItActuallyBlocks()
        {
            var world = World(barrier: true);
            Assert.That(CherrySplitRules.TryInitialPosition(world, new Vector3(10f, 2f, 10f), out var root), Is.True);
            CherrySplitRules.Split(Vector3.right, out var red, out var mint);
            var a = new CherrySplitRules.Traveler(root, red);
            var b = new CherrySplitRules.Traveler(root, mint);
            Assert.That(Until(world, ref a, out _), Is.EqualTo(CherrySplitRules.Result.Wall));
            Assert.That(Until(world, ref b, out _), Is.EqualTo(CherrySplitRules.Result.Exhausted));
            Assert.That(a.Position.z, Is.GreaterThanOrEqualTo(8.3f));
            Assert.That(b.Position.z, Is.GreaterThan(11f));
        }

        [Test]
        public void FirstRealPawnContactCarriesItsIdButPropsAreNeverTreatedAsPawns()
        {
            var world = World();
            Assert.That(CherrySplitRules.TryInitialPosition(world, new Vector3(10f, 2f, 10f), out var root), Is.True);
            CherrySplitRules.Split(Vector3.right, out var red, out var mint);
            world.AddObstacle(new PhysicsObstacle(77, new Vector3(9.6f, 2f, 8.05f), new Vector3(11.2f, 3.5f, 8.6f), true));
            world.AddObstacle(new PhysicsObstacle(-2, new Vector3(9.6f, 2f, 11.4f), new Vector3(11.5f, 3.5f, 12f), false));
            var a = new CherrySplitRules.Traveler(root, red);
            var b = new CherrySplitRules.Traveler(root, mint);
            Assert.That(Until(world, ref a, out var hit), Is.EqualTo(CherrySplitRules.Result.Crew));
            Assert.That(hit.ObstacleId, Is.EqualTo(77));
            Assert.That(Until(world, ref b, out _), Is.EqualTo(CherrySplitRules.Result.Wall));
        }

        [Test]
        public void FruitContinuesDownOverCliffAndDisappearsAtTheRealWaterline()
        {
            var world = World(water: true);
            Assert.That(CherrySplitRules.TryInitialPosition(world, new Vector3(10f, 2f, 10.7f), out var root), Is.True);
            CherrySplitRules.Split(Vector3.right, out var red, out _);
            var fruit = new CherrySplitRules.Traveler(root, red);
            Assert.That(Until(world, ref fruit, out _), Is.EqualTo(CherrySplitRules.Result.Water));
            Assert.That(fruit.Position.y, Is.EqualTo(world.WaterWorldY).Within(.04f));
        }

        [Test]
        public void NoVirtualFloorNorSnapToAnOverheadBridge()
        {
            var terrain = new StaticBoxTerrain();
            terrain.AddPlatform(2f, 2f, 7f, 7f, 1.3f);
            terrain.AddPlatform(2f, 2f, 7f, 7f, 9f);
            var world = new BattlePhysicsWorld();
            world.Configure(terrain, -.5f, 18f, 18f);
            Assert.That(CherrySplitRules.TryInitialPosition(world, new Vector3(4f, 1.3f, 4f), out var root), Is.True);
            Assert.That(root.y, Is.LessThan(2f));
            Assert.That(CherrySplitRules.TryInitialPosition(world, new Vector3(9f, 2f, 9f), out _), Is.False);
        }
    }
}
