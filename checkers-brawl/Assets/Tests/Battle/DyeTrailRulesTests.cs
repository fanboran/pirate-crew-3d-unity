using System.Collections.Generic;
using CheckersBrawl.Battle.Terrain;
using NUnit.Framework;
using UnityEngine;

namespace CheckersBrawl.Battle.Tests
{
    public sealed class DyeTrailRulesTests
    {
        [Test]
        public void LeftAndRightSampleActualTerrainAndDoNotHopTheGapOrDropToAnotherTier()
        {
            var world = new BattlePhysicsWorld();
            var terrain = new StaticBoxTerrain();
            terrain.AddPlatform(2, 2, 7, 11, 3, .3f);
            terrain.AddPlatform(7.7f, 2, 12, 11, 3, .3f);
            terrain.AddPlatform(1.1f, 2, 1.9f, 11, 1, .3f);
            world.Configure(terrain, 0, 20, 20);
            var left = new List<Vector3>();
            var right = new List<Vector3>();
            var seat = new Vector3(4, 3, 5);
            BoardFieldRules.TraceDyeArm(world, seat, Vector3.left, left);
            BoardFieldRules.TraceDyeArm(world, seat, Vector3.right, right);
            Assert.Greater(left.Count, 3);
            Assert.Greater(right.Count, left.Count);
            Assert.That(left[left.Count - 1].x, Is.InRange(2f, 2.17f));
            Assert.That(right[right.Count - 1].x, Is.InRange(6.84f, 7.01f));
            Assert.IsFalse(BoardFieldRules.FeetOnDye(new Vector3(7.9f, 3, 5), right, right.Count));
            Assert.IsFalse(BoardFieldRules.FeetOnDye(new Vector3(1.8f, 1, 5), left, left.Count));
        }

        [Test]
        public void FootContactRequiresPaintedSegmentAndSameHeight()
        {
            var arm = new List<Vector3> { new(3, 2, 5), new(4, 2, 5), new(5, 2, 5) };
            Assert.IsTrue(BoardFieldRules.FeetOnDye(new Vector3(3.8f, 2, 5.15f), arm, 2));
            Assert.IsFalse(BoardFieldRules.FeetOnDye(new Vector3(3.8f, 2.65f, 5.15f), arm, 2));
            Assert.IsFalse(BoardFieldRules.FeetOnDye(new Vector3(4.7f, 2, 5), arm, 2));
            Assert.IsTrue(BoardFieldRules.FeetOnDye(new Vector3(4.7f, 2, 5), arm, 3));
        }
    }
}
