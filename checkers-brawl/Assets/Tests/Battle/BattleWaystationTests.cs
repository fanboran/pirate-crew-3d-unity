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
        public void NarrowNativeCamera_KeepsBothAnchorsInViewBeforeFinishingTheMove()
        {
            // 640×480 原生 2×：240 艺术像素对应 6.67m，原来的 1× 足以吞掉一边。
            var first = new Vector2(-21, -4);
            var second = new Vector2(-12, -3.5f);
            var baseSpan = new Vector2(8.89f, 6.67f);
            var correction = BattleWaystation.FitView(first, second, baseSpan, out float scale);
            var half = baseSpan * (.5f * scale);
            Assert.Greater(scale, 1.2f);
            Assert.Less(correction.x, -10f, "校正还没到驿站的战斗焦点");
            foreach (var p in new[] { first, second })
            {
                Assert.Less(Mathf.Abs(p.x - correction.x) + BattleWaystation.GateRadius, half.x);
                Assert.Less(Mathf.Abs(p.y - correction.y) + BattleWaystation.GateRadius, half.y);
            }
            Assert.AreEqual(Vector2.zero, BattleWaystation.FitView(new Vector2(-4.5f, -1), new Vector2(4.5f, -1),
                new Vector2(18, 10), out scale));
            Assert.AreEqual(1f, scale, "不用放大正常宽画幅");
        }

        [Test]
        public void NoSupport_LeavesSettlementAlone()
        {
            Assert.IsFalse(BattleWaystation.TryPlan(Ground(true), Half, 4, Vector3.right, out var station));
            Assert.IsNull(station);
        }
    }
}
