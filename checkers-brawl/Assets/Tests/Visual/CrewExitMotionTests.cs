using CheckersBrawl.Visual;
using NUnit.Framework;
using UnityEngine;

namespace CheckersBrawl.Tests
{
    public sealed class CrewExitMotionTests
    {
        [Test]
        public void FallingPiece_DoesNotBuryItsRimOrHeadThroughTheBoard()
        {
            for (int i = 0; i <= 120; i++)
            {
                var pose = CrewExitMotion.Sample(i / 120f, true);
                float r = pose.Angle * Mathf.Deg2Rad;
                float sole = pose.Lift - Mathf.Sin(r) * CrewMeshLibrary.BodyBottomRadius * pose.Scale;
                float head = pose.Lift + (Mathf.Cos(r) * CrewMeshLibrary.HeadSphereCenterY
                    - CrewMeshLibrary.HeadSphereRadius) * pose.Scale;
                Assert.GreaterOrEqual(sole, -1e-5f, "脚底穿地：" + i);
                Assert.GreaterOrEqual(head, -1e-5f, "球头穿地：" + i);
            }
            Assert.AreEqual(90f, CrewExitMotion.Sample(.5f, true).Angle, .0001f);
        }

        [Test]
        public void WithoutRoom_RiseInsideFootprint_AndVanishBeforeResults()
        {
            for (int i = 0; i < 100; i++)
            {
                var pose = CrewExitMotion.Sample(i / 100f, false);
                Assert.AreEqual(0, pose.Angle);
                Assert.That(pose.Scale, Is.InRange(0f, 1f));
                Assert.GreaterOrEqual(pose.Lift, 0);
            }
            Assert.AreEqual(0, CrewExitMotion.Sample(CrewExitMotion.GateSeconds, false).Scale);
            Assert.AreEqual(0, CrewExitMotion.Sample(CrewExitMotion.GateSeconds, true).Scale);
        }
    }
}
