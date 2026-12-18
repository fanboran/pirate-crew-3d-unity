using CheckersBrawl.Battle.Terrain;
using NUnit.Framework;
using UnityEngine;

namespace CheckersBrawl.Battle.Tests
{
    public sealed class GroundingCueRulesTests
    {
        static readonly Vector3 Half = new Vector3(.30f, .86f, .30f);

        static BattlePhysicsWorld World(ITerrainCollision terrain, float width = 36f)
        {
            var world = new BattlePhysicsWorld();
            world.Configure(terrain, -.4f, width, 32f);
            return world;
        }

        [Test]
        public void WideInteriorAndUnsupportedAimAreSilent()
        {
            var terrace = new StaticBoxTerrain();
            terrace.AddPlatform(3f, 2f, 21f, 25f, 4.3f);
            var world = World(terrace);
            Assert.That(GroundingCueRules.TryFind(world, new Vector3(10f, 4.3f, 12f), Half, out _), Is.False);
            Assert.That(GroundingCueRules.TryFind(world, new Vector3(24f, 4.3f, 12f), Half, out _), Is.False,
                "不把没有落点的空中瞄点画成脚边标");
            Assert.That(GroundingCueRules.TryFind(world, new Vector3(20.1f, 5.6f, 12f), Half, out _), Is.False,
                "不把相机光标在空中的高度投到另一层");
            Assert.That(GroundingCueRules.TryFind(World(null), new Vector3(10f, 4.3f, 12f), Half, out _), Is.False);
        }

        [Test]
        public void NearbyOpenDropPointsOutwardNotTowardsTheBench()
        {
            var terrace = new StaticBoxTerrain();
            terrace.AddPlatform(3f, 2f, 17f, 25f, 4.3f);
            var point = new Vector3(16.1f, 4.315f, 12f);
            Assert.That(GroundingCueRules.TryFind(World(terrace), point, Half, out var risk), Is.True);
            Assert.That(risk.Kind, Is.EqualTo(GroundingEdgeKind.OpenDrop));
            Assert.That(Vector3.Dot(risk.Outward, Vector3.right), Is.GreaterThan(.96f));
            Assert.That(risk.Distance, Is.EqualTo(.9f).Within(.06f));
            Assert.That(risk.Foot.y, Is.EqualTo(4.3f).Within(.01f));
        }

        [Test]
        public void WideLowerShelfDoesNotPretendTheNearDropIsWater()
        {
            var terrace = new StaticBoxTerrain();
            terrace.AddPlatform(3f, 2f, 17f, 25f, 4.3f);
            terrace.AddPlatform(16.65f, 3f, 25f, 24f, 1.6f);
            var point = new Vector3(16.1f, 4.3f, 12f);
            Assert.That(GroundingCueRules.TryFind(World(terrace), point, Half, out var risk), Is.True);
            Assert.That(risk.Kind, Is.EqualTo(GroundingEdgeKind.LowerLanding));
            Assert.That(Vector3.Dot(risk.Outward, Vector3.right), Is.GreaterThan(.96f));
            Assert.That(risk.Distance, Is.EqualTo(.9f).Within(.06f));
        }

        [Test]
        public void ThinUncertainLowerLipDoesNotProduceAnUnearnedLowerSafetyCue()
        {
            var terrace = new StaticBoxTerrain();
            terrace.AddPlatform(3f, 2f, 17f, 25f, 4.3f);
            terrace.AddPlatform(17.39f, 3f, 17.67f, 24f, 1.6f);
            var point = new Vector3(16.1f, 4.3f, 12f);
            bool has = GroundingCueRules.TryFind(World(terrace), point, Half, out var risk);
            Assert.That(has && risk.Kind == GroundingEdgeKind.LowerLanding, Is.False);
        }

        [Test]
        public void WallFencesOffTheOpenDropInsteadOfShowingThroughIt()
        {
            var terrace = new StaticBoxTerrain();
            terrace.AddPlatform(3f, 2f, 17f, 25f, 4.3f);
            terrace.AddPlatform(16.6f, 2f, 17.02f, 25f, 7.6f, 4f);
            var point = new Vector3(15.95f, 4.3f, 12f);
            Assert.That(GroundingCueRules.TryFind(World(terrace), point, Half, out _), Is.False);
        }

        [Test]
        public void UsesActualArenaMarginEvenWhenTerrainExtendsOutside()
        {
            var terrace = new StaticBoxTerrain();
            terrace.AddPlatform(11f, 2f, 39f, 25f, 4.3f);
            var world = World(terrace, 30f);
            Assert.That(GroundingCueRules.TryFind(world, new Vector3(32.9f, 4.3f, 12f), Half, out var risk), Is.True);
            Assert.That(risk.Kind, Is.EqualTo(GroundingEdgeKind.ArenaLimit));
            Assert.That(risk.Edge.x, Is.EqualTo(34f).Within(.06f));
            Assert.That(GroundingCueRules.TryFind(world, new Vector3(34.25f, 4.3f, 12f), Half, out _), Is.False);
        }

        [Test]
        public void ShowsOnlyInTheControllableGameViewNotWhenWeaponAimingOrCovered()
        {
            Assert.That(GroundingCueRules.Allows(InteractionState.SelectedIdle, false, true, false), Is.True);
            Assert.That(GroundingCueRules.Allows(InteractionState.OperationActive, false, true, false), Is.True);
            Assert.That(GroundingCueRules.Allows(InteractionState.OperationActive, true, true, false), Is.False);
            Assert.That(GroundingCueRules.Allows(InteractionState.Executing, false, true, false), Is.False);
            Assert.That(GroundingCueRules.Allows(InteractionState.SelectedIdle, false, false, false), Is.False);
            Assert.That(GroundingCueRules.Allows(InteractionState.SelectedIdle, false, true, true), Is.False);
            Assert.That(GroundingCueRules.InPlayViewport(new Vector3(.5f, .5f, 6f)), Is.True);
            Assert.That(GroundingCueRules.InPlayViewport(new Vector3(.5f, .87f, 6f)), Is.False);
            Assert.That(GroundingCueRules.InPlayViewport(new Vector3(.5f, .06f, 6f)), Is.False);
            Assert.That(GroundingCueRules.InPlayViewport(new Vector3(.5f, .5f, -3f)), Is.False);
        }
    }
}
