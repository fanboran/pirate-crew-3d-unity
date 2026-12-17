using CheckersBrawl.Battle.Terrain;
using NUnit.Framework;
using UnityEngine;

namespace CheckersBrawl.Battle.Tests
{
    public class BattleWaystationTests
    {
        static BattlePhysicsWorld Ground(bool empty = false)
        {
            var terrain = new StaticBoxTerrain();
            if (!empty) terrain.AddPlatform(4, 6, 16, 14, 2, 4);
            var world = new BattlePhysicsWorld();
            world.Configure(terrain, 0, 20, 20);
            return world;
        }

        static readonly Vector3 Half = new Vector3(.3f, 1.01605f, .3f);

        static void Land(BattleWaystation station)
        {
            Assert.IsTrue(station.Airborne);
            Assert.AreEqual(-1, station.StandingAt, "未落稳不可确认");
            Assert.IsFalse(station.Select(0));
            for (int step = 0; step < 180 && station.Airborne; step++) station.Tick(.04f);
            Assert.IsFalse(station.Airborne);
        }

        [TestCase(1)]
        [TestCase(4)]
        [TestCase(6)]
        public void SwitchAndMove_OnlySettledCurrentPieceQualifies(int count)
        {
            Assert.IsTrue(BattleWaystation.TryPlan(Ground(), Half, count, Vector3.right, out var station));
            for (int i = 0; i < count; i++)
            {
                Assert.IsTrue(station.Select(i));
                Assert.AreEqual(-1, station.StandingAt);
                Assert.IsTrue(station.JumpToDoor(0));
                Land(station);
                Assert.AreEqual(0, station.StandingAt);
                Assert.IsTrue(station.JumpToDoor(1));
                Land(station);
                Assert.AreEqual(1, station.StandingAt);
            }
            station.Select(0);
            Assert.AreEqual(1, station.StandingAt);
            station.Recall();
            Assert.AreEqual(-1, station.StandingAt);
        }

        [Test]
        public void Miss_ReturnsToLastFoot_NotAnotherPawnOrSpawn()
        {
            Assert.IsTrue(BattleWaystation.TryPlan(Ground(), Half, 4, Vector3.right, out var station));
            station.JumpToDoor(0);
            Land(station);
            Vector3 here = station.Foot(0);
            Assert.IsTrue(station.JumpAt(new Ray(new Vector3(5, 20, 19), Vector3.down)));
            Land(station);
            Assert.IsTrue(station.Rescued);
            Assert.AreEqual(here, station.Foot(0));
            Assert.AreEqual(0, station.StandingAt);
        }

        [Test]
        public void NoSupport_LeavesSettlementAlone()
        {
            Assert.IsFalse(BattleWaystation.TryPlan(Ground(true), Half, 4, Vector3.right, out var station));
            Assert.IsNull(station);
        }
    }
}
