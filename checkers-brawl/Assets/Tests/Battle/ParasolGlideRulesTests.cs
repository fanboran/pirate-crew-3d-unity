using CheckersBrawl.Battle.Terrain;
using NUnit.Framework;
using UnityEngine;

namespace CheckersBrawl.Battle.Tests
{
    public sealed class ParasolGlideRulesTests
    {
        [Test]
        public void OnlyDescentOpensAndThenLowWindMovesTowardPredictedSide()
        {
            var state = ParasolGlideRules.Begin(new Vector3(0, 5, 14), 1);
            var v = new Vector3(0, 5, 14);
            Assert.AreEqual(-30, ParasolGlideRules.PrepareStep(ref state, ref v, -30, .04f, false));
            Assert.IsFalse(state.Open);
            v.y = -4f;
            float g = ParasolGlideRules.PrepareStep(ref state, ref v, -30, .04f, false);
            Assert.IsTrue(state.Open);
            Assert.Greater(v.x, .4f);
            Assert.Greater(v.y, -3f);
            Assert.Greater(g, -7f);
            var mirror = ParasolGlideRules.Begin(new Vector3(0, 5, 14), 6);
            Assert.AreEqual(-state.Wind.x, mirror.Wind.x, .001f);
        }

        [Test]
        public void ManualCloseRestoresOrdinaryFallAndDoesNotOpenTwice()
        {
            var state = ParasolGlideRules.Begin(Vector3.forward * 20, 1);
            var v = new Vector3(0, -1f, 20);
            ParasolGlideRules.PrepareStep(ref state, ref v, -30, .04f, false);
            Assert.IsTrue(state.Open);
            Assert.AreEqual(-30, ParasolGlideRules.PrepareStep(ref state, ref v, -30, .04f, true));
            Assert.IsFalse(state.Open);
            Assert.IsTrue(state.Spent);
            Assert.LessOrEqual(v.y, -2f);
            ParasolGlideRules.PrepareStep(ref state, ref v, -30, .04f, false);
            Assert.IsFalse(state.Open);
        }

        [Test]
        public void PredictedAirMotionLandsAcrossTheLowWindOnActualFloor()
        {
            var world = new BattlePhysicsWorld();
            var terrain = new StaticBoxTerrain();
            terrain.AddPlatform(0, 0, 86, 86, 2);
            world.Configure(terrain, 0, 86, 86);
            var origin = new Vector3(12, 6, 12);
            var launch = new Vector3(0, 9, 12);
            Assert.IsTrue(ParasolGlideRules.PredictLanding(world, origin, launch, Vector3.one * .35f, 1, -30f,
                .3f, .2f, int.MaxValue, new Vector3[175], out int count, out var hit,
                out float seconds, out bool blocked));
            Assert.AreEqual(BallisticHitKind.Floor, hit.Kind);
            Assert.Greater(hit.Point.x, origin.x + .7f);
            Assert.Greater(seconds, 1.3f);
            Assert.Greater(count, 30);
            Assert.IsFalse(blocked);
        }

        [Test]
        public void UncontrolledAiOrIdlePlayerAlsoClosesWithinBoundedTime()
        {
            var state = ParasolGlideRules.Begin(Vector3.forward * 20, 1);
            var v = new Vector3(0, -1f, 20);
            ParasolGlideRules.PrepareStep(ref state, ref v, -30, .04f, false);
            for (int i = 0; i < 60; i++)
                ParasolGlideRules.PrepareStep(ref state, ref v, -30, .04f, false);
            Assert.IsFalse(state.Open);
            Assert.IsTrue(state.Spent);
        }
    }
}
