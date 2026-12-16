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
        public void AnchorOnlyHitsFootprintAndAtItsSweptHeight()
        {
            Assert.That(FieldWeaponRules.TryBuild(World(), WeaponId.Anchor, Caster,
                new Vector3(12f, 7f, 13f), out var p), Is.True);
            Assert.That(p.Floor, Is.EqualTo(1.2f).Within(.001f));
            Vector3 close = new Vector3(12.2f, 2f, 13.1f);
            Vector3 far = new Vector3(14.0f, 2f, 13f);
            Assert.That(FieldWeaponRules.IntersectsAnchor(p, 6f, 9f, close, Pawn), Is.False);
            Assert.That(FieldWeaponRules.IntersectsAnchor(p, p.Floor, 2.55f, close, Pawn), Is.True);
            Assert.That(FieldWeaponRules.IntersectsAnchor(p, p.Floor, 2.55f, far, Pawn), Is.False);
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
            Assert.That(FieldWeaponRules.IntersectsAnchor(p, p.Floor, p.Crest, new Vector3(13f, 2f, 13f), Pawn),
                Is.False);
            Assert.That(FieldWeaponRules.IntersectsAnchor(p, p.Floor, p.Crest, new Vector3(13f, 8f, 13f), Pawn),
                Is.True);
        }

        [Test]
        public void AnchorRejectsVoidAndOutOfRangeBeforeSpending()
        {
            var world = World();
            Assert.That(FieldWeaponRules.TryBuild(world, WeaponId.Anchor, Caster,
                new Vector3(.3f, 0f, 13f), out _), Is.False);
            Assert.That(FieldWeaponRules.TryBuild(world, WeaponId.Anchor, Caster,
                new Vector3(23f, 1f, 13f), out _), Is.False);
            Assert.That(FieldWeaponRules.TryBuild(world, WeaponId.Cannonball, Caster,
                new Vector3(5f, 1f, 13f), out _), Is.False);
        }

        [Test]
        public void TideSweepsOnlyReachedLaneAndCrestCoversOnlyLowPawn()
        {
            Assert.That(FieldWeaponRules.TryBuild(World(), WeaponId.TidalWave, Caster,
                new Vector3(16f, 1f, 13f), out var p), Is.True);
            var low = new Vector3(11f, 1.97f, 13f);
            Assert.That(FieldWeaponRules.IntersectsWave(p, 0f, 2f, low, Pawn), Is.False);
            Assert.That(FieldWeaponRules.IntersectsWave(p, 2f, 7f, low, Pawn), Is.True);
            Assert.That(FieldWeaponRules.IntersectsWave(p, 8f, 10f, low, Pawn), Is.False);
            Assert.That(FieldWeaponRules.IntersectsWave(p, 2f, 7f, low + Vector3.up * 6f, Pawn), Is.False);
            Assert.That(FieldWeaponRules.IntersectsWave(p, 2f, 7f, low + Vector3.forward * 3.1f, Pawn), Is.False);
            Assert.That(FieldWeaponRules.WaveFrontAt(p, FieldWeaponRules.WaveTraceSeconds - .05f), Is.Zero);
            Assert.That(FieldWeaponRules.WaveFrontAt(p, 5f), Is.EqualTo(p.Length));
        }

        [Test]
        public void CliffBlocksCentralLanesButLeavesTheirOuterNeighborOpen()
        {
            Assert.That(FieldWeaponRules.TryBuild(World(cliff: true), WeaponId.TidalWave, Caster,
                new Vector3(17f, 1f, 13f), out var p), Is.True);
            Assert.That(p.StopAt(0f), Is.LessThan(4f));
            Assert.That(p.StopAt(2f), Is.GreaterThan(9f));
            Vector3 behind = new Vector3(12.5f, 2f, 13f);
            Assert.That(FieldWeaponRules.IntersectsWave(p, 0f, p.Length, behind, Pawn), Is.False);
            Assert.That(FieldWeaponRules.IntersectsWave(p, 0f, p.Length,
                behind + Vector3.back * 2.1f, Pawn), Is.True);
        }

        [Test]
        public void TideCrestCapsEvenWhenPlayerTargetsAHighRoof()
        {
            var world = World(canopy: true);
            Assert.That(FieldWeaponRules.TryBuild(world, WeaponId.TidalWave, Caster,
                new Vector3(13.5f, 7.5f, 13f), out var p), Is.True);
            Assert.That(p.Crest, Is.EqualTo(world.WaterWorldY + 6.55f).Within(.001f));
            Assert.That(FieldWeaponRules.IntersectsWave(p, 0f, p.Length,
                new Vector3(13.5f, 8.3f, 13f), Pawn), Is.False);
        }
    }
}
