using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Terrain;
using CheckersBrawl.Data;
using NUnit.Framework;
using UnityEngine;

namespace CheckersBrawl.Tests.Battle
{
    public sealed class FieldWeaponRulesTests
    {
        static readonly Vector3 Pawn = new Vector3(.28f, .80f, .28f);
        static readonly Vector3 Caster = new Vector3(4f, 1.2f, 13f);

        static BattlePhysicsWorld World(bool cliff = false, bool canopy = false)
        {
            var terrain = new StaticBoxTerrain();
            terrain.AddPlatform(1f, 1f, 27f, 27f, 1.2f);
            if (cliff) terrain.AddPlatform(9f, 12f, 10.8f, 14f, 7.8f, 8f);
            if (canopy) terrain.AddPlatform(12f, 10f, 16f, 15f, 7.5f, .5f);
            var world = new BattlePhysicsWorld();
            world.Configure(terrain, -.4f, 30f, 30f);
            return world;
        }

        [Test]
        public void AnchorTouchdownChecksEveryPawnInsideOneSharedLowVolume()
        {
            Assert.That(FieldWeaponRules.TryBuild(World(), WeaponId.Anchor, Caster,
                new Vector3(12f, 7f, 13f), out var p), Is.True);
            Assert.That(p.Floor, Is.EqualTo(1.2f).Within(.001f));
            Vector3 close = new Vector3(12.2f, 2f, 13.1f);
            Vector3 other = new Vector3(20.49f, 2f, 13.02f);
            Vector3 far = new Vector3(20.51f, 2f, 13f);
            Assert.That(p.HalfWidth * 2f, Is.EqualTo(17f).Within(.001f));
            Assert.That(FieldWeaponRules.AnchorHullRadius, Is.LessThan(p.HalfWidth));
            Assert.That(FieldWeaponRules.IntersectsAnchor(p, close + new Vector3(6f, 0f, 6f), Pawn), Is.False);
            Assert.That(FieldWeaponRules.IntersectsAnchor(p, close + Vector3.up * 3.3f, Pawn), Is.False);
            Assert.That(FieldWeaponRules.IntersectsAnchor(p, close, Pawn), Is.True);
            Assert.That(FieldWeaponRules.IntersectsAnchor(p, other, Pawn), Is.True);
            Assert.That(FieldWeaponRules.IntersectsAnchor(p, far, Pawn), Is.False);
            Assert.That(FieldWeaponRules.AnchorBottomAt(p, 0f), Is.EqualTo(p.Crest));
            Assert.That(FieldWeaponRules.AnchorBottomAt(p,
                FieldWeaponRules.AnchorMarkSeconds + FieldWeaponRules.AnchorFallSeconds), Is.EqualTo(p.Floor));
        }

        [Test]
        public void AnchorStopsAtRoofAndCannotReachUnderneath()
        {
            Assert.That(FieldWeaponRules.TryBuild(World(canopy: true), WeaponId.Anchor, Caster,
                new Vector3(13f, 1f, 13f), out var p), Is.True);
            Assert.That(p.Floor, Is.EqualTo(7.5f).Within(.02f));
            Assert.That(FieldWeaponRules.IntersectsAnchor(p, new Vector3(13f, 2f, 13f), Pawn),
                Is.False);
            Assert.That(FieldWeaponRules.IntersectsAnchor(p, new Vector3(13f, 8f, 13f), Pawn),
                Is.True);
        }

        [Test]
        public void AnchorUsesTheWholeDryBoardAndRejectsVoidOrOutside()
        {
            var world = World();
            Assert.That(FieldWeaponRules.TryBuild(world, WeaponId.Anchor, Caster,
                new Vector3(.3f, 0f, 13f), out _), Is.False);
            Assert.That(FieldWeaponRules.TryBuild(world, WeaponId.Anchor, Caster,
                new Vector3(25f, 1f, 13f), out var far), Is.True);
            Assert.That(far.Origin.x, Is.EqualTo(25f));
            Assert.That(FieldWeaponRules.TryBuild(world, WeaponId.Anchor, Caster,
                new Vector3(31f, 1f, 13f), out _), Is.False);
            Assert.That(FieldWeaponRules.TryBuild(world, WeaponId.Cannonball, Caster,
                new Vector3(5f, 1f, 13f), out _), Is.False);
        }

        [Test]
        public void TideFollowsPointedSurfaceWithReversibleTrimAndExactWaterline()
        {
            var world = World();
            float trim = 0f;
            float low = FieldWeaponRules.WavePointerHeight(world, 1.2f, 0, .1f, ref trim);
            float high = FieldWeaponRules.WavePointerHeight(world, 3.2f, 1, .4f, ref trim);
            Assert.That(low, Is.EqualTo(1.2f + FieldWeaponRules.WaveFootClearance).Within(.001f));
            Assert.That(high - low, Is.EqualTo(3f).Within(.001f));
            float held = FieldWeaponRules.WavePointerHeight(world, 3.2f, 0, .4f, ref trim);
            Assert.That(held, Is.EqualTo(high).Within(.001f));
            Assert.That(FieldWeaponRules.TryBuild(world, WeaponId.TidalWave, Caster,
                new Vector3(.1f, held, 15f), out var plan), Is.True);
            Vector3 center = new Vector3(10f, held + Pawn.y, 13f);
            Assert.IsTrue(FieldWeaponRules.IntersectsWave(plan, 0f, plan.Length, center - Vector3.up * .01f, Pawn));
            Assert.IsFalse(FieldWeaponRules.IntersectsWave(plan, 0f, plan.Length, center + Vector3.up * .01f, Pawn));
            float limit = FieldWeaponRules.WavePointerHeight(world, 3.2f, 1, 30f, ref trim);
            Assert.That(limit, Is.EqualTo(world.WaterWorldY + FieldWeaponRules.WaveMaxRise).Within(.001f));
            Assert.That(FieldWeaponRules.WavePointerHeight(world, 3.2f, -1, .1f, ref trim), Is.LessThan(limit));
            Assert.That(FieldWeaponRules.WavePointerHeight(world, 3.2f, -1, 30f, ref trim),
                Is.EqualTo(world.WaterWorldY + FieldWeaponRules.WaveMinRise).Within(.001f));
        }

        [Test]
        public void TideCoversOppositeEdgeAndLateralLowUnitsOnlyDuringItsPassingWindow()
        {
            var world = World();
            Assert.That(FieldWeaponRules.TryBuild(world, WeaponId.TidalWave, Caster,
                new Vector3(0f, 2f, 15f), out var plan), Is.True);
            var low = new Vector3(23f, 1.97f, 26f);
            Assert.That(plan.Direction, Is.EqualTo(Vector3.right));
            Assert.That(FieldWeaponRules.IntersectsWave(plan, 0f, 2f, low, Pawn), Is.False);
            Assert.That(FieldWeaponRules.IntersectsWave(plan, 19f, 24f, low, Pawn), Is.True);
            Assert.That(FieldWeaponRules.IntersectsWave(plan, 26f, 30f, low, Pawn), Is.False);
            Assert.That(FieldWeaponRules.IntersectsWave(plan, 19f, 24f, low + Vector3.up * 6f, Pawn), Is.False);
            Assert.That(FieldWeaponRules.WaveFrontAt(plan, FieldWeaponRules.WaveTraceSeconds - .05f), Is.Zero);
            Assert.That(FieldWeaponRules.WaveFrontAt(plan, 30f), Is.GreaterThan(plan.Length));
        }

        [Test]
        public void TideCrossesBehindCliffButOnlyReachesRoofAfterRaisingItsCrest()
        {
            var world = World(cliff: true, canopy: true);
            Assert.That(FieldWeaponRules.TryBuild(world, WeaponId.TidalWave, Caster,
                new Vector3(0f, 1.4f, 13f), out var through), Is.True);
            Assert.That(FieldWeaponRules.TryBuild(world, WeaponId.TidalWave, Caster,
                new Vector3(0f, 7.6f, 13f), out var high), Is.True);
            Assert.That(through.Crest, Is.EqualTo(1.4f).Within(.001f));
            Assert.That(high.Crest, Is.EqualTo(7.6f).Within(.001f));
            Assert.That(high.Direction, Is.EqualTo(through.Direction));
            Assert.That(FieldWeaponRules.IntersectsWave(high, 0f, high.Length,
                new Vector3(13.5f, 8.3f, 13f), Pawn), Is.True);
            Assert.That(through.StopAt(0f), Is.EqualTo(through.Length));
            Assert.That(FieldWeaponRules.IntersectsWave(through, 0f, through.Length,
                new Vector3(13.5f, 2.0f, 13f), Pawn), Is.True);
            Assert.That(FieldWeaponRules.IntersectsWave(through, 0f, through.Length,
                new Vector3(13.5f, 8.3f, 13f), Pawn), Is.False);
            Assert.That(FieldWeaponRules.TryBuild(world, WeaponId.TidalWave, Caster,
                FieldWeaponRules.WaveEdgeChoice(world, 1), out var reverse), Is.True);
            Assert.That(reverse.Direction, Is.EqualTo(Vector3.left));
        }
    }
}
