using CheckersBrawl.Battle.Terrain;
using NUnit.Framework;
using UnityEngine;

namespace CheckersBrawl.Battle.Tests
{
    public sealed class GlowSpriteRulesTests
    {
        [Test]
        public void WaveSeparatesBothSidesAndIgnoresAnotherShelf()
        {
            Vector3 at = new(10, 5, 10);
            Vector3 a = BoardFieldRules.GlowWaveDelta(at + Vector3.left, at, 3.75f, 1);
            Vector3 b = BoardFieldRules.GlowWaveDelta(at + Vector3.right, at, 3.75f, 2);
            Assert.Less(a.x, -2);
            Assert.AreEqual(-a.x, b.x, .001f);
            Assert.Greater(a.y, 0);
            Assert.AreEqual(Vector3.zero, BoardFieldRules.GlowWaveDelta(at + Vector3.up * 2, at, 3.75f, 1));
            Assert.AreEqual(Vector3.zero, BoardFieldRules.GlowWaveDelta(at + Vector3.left * 4, at, 3.75f, 1));
        }

        [Test]
        public void SeatedFloorDoesNotSnapToAnotherLayerOrWater()
        {
            var world = new BattlePhysicsWorld();
            var terrain = new StaticBoxTerrain();
            terrain.AddPlatform(1, 1, 16, 16, 2);
            terrain.AddPlatform(1, 1, 4, 4, 6, .4f);
            world.Configure(terrain, 0, 20, 20);
            Assert.IsTrue(BoardFieldRules.TryFloorNear(world, new Vector3(2, 2, 2), .24f, out var ground));
            Assert.AreEqual(2, ground.y);
            Assert.IsTrue(BoardFieldRules.TryFloorNear(world, new Vector3(2, 6, 2), .24f, out var above));
            Assert.AreEqual(6, above.y);
            Assert.IsFalse(BoardFieldRules.TryFloorNear(world, new Vector3(7, 6, 2), .24f, out _));
            Assert.IsFalse(BoardFieldRules.TryFloorNear(world, new Vector3(18, 0, 3), .24f, out _));
        }
    }
}
