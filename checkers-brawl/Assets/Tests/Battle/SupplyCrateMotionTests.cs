using System.Collections.Generic;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Terrain;
using NUnit.Framework;
using UnityEngine;

namespace CheckersBrawl.Tests
{
    public class SupplyCrateMotionTests
    {
        static readonly Vector3 BoxHalf = new Vector3(.5f, .4f, .5f);
        static readonly Vector3 PawnHalf = new Vector3(.28f, .44f, .28f);
        const float StepDt = 1f / 25f;

        static BattlePhysicsWorld World(ITerrainCollision terrain = null, float width = 40f)
        {
            var world = new BattlePhysicsWorld();
            world.Configure(terrain ?? new FlatPlaneTerrain(0f), -4f, width, 40f);
            return world;
        }

        static SupplyCrateMotion.PawnStep Pawn(int id, float fromX, float toX, float z = 2f)
            => new SupplyCrateMotion.PawnStep(id, new Vector3(fromX, .449f, z),
                new Vector3(toX, .449f, z), PawnHalf);

        [Test]
        public void FastPawn_CannotSkipThinCrateBetweenPhysicsTicks()
        {
            var box = new SupplyCrateMotion(new Vector3(4f, .409f, 2f), BoxHalf);
            var pawns = new List<SupplyCrateMotion.PawnStep> { Pawn(7, 1f, 7f) };

            var result = box.Step(World(), StepDt, pawns);
            Assert.That(result.FirstCrewId, Is.EqualTo(7));
            Assert.That(box.Position.x, Is.GreaterThan(4.25f), "不是触发器，实际让箱体移动");
            Assert.That(box.Position.x - pawns[0].Resolved.x, Is.GreaterThanOrEqualTo(.775f),
                "从左击中，不能从采样另一侧直接穿过去");
        }

        [Test]
        public void EarlierImpactWins_NotSmallerIdOrListOrder()
        {
            var box = new SupplyCrateMotion(new Vector3(4f, .409f, 2f), BoxHalf);
            var pawns = new List<SupplyCrateMotion.PawnStep>
            {
                Pawn(1, 1f, 5f, 2.62f), Pawn(9, 3f, 5.6f, 1.42f),
            };
            Assert.That(box.Step(World(), StepDt, pawns).FirstCrewId, Is.EqualTo(9));
        }

        [Test]
        public void ExactTie_UsesStableCrewIdRegardlessOfIterationOrder()
        {
            var box = new SupplyCrateMotion(new Vector3(4f, .409f, 2f), BoxHalf);
            var pawns = new List<SupplyCrateMotion.PawnStep>
            {
                Pawn(9, 2.9f, 4.1f, 2.4f), Pawn(2, 2.9f, 4.1f, 1.6f),
            };
            Assert.That(box.Step(World(), StepDt, pawns).FirstCrewId, Is.EqualTo(2));
        }

        [Test]
        public void GroundRestDoesNotSkipLateContactInSameTick()
        {
            var box = new SupplyCrateMotion(new Vector3(4f, .404f, 2f), BoxHalf);
            var pawns = new List<SupplyCrateMotion.PawnStep> { Pawn(5, 2.2f, 3.25f) };
            Assert.That(box.Step(World(), StepDt, pawns).FirstCrewId, Is.EqualTo(5));
            Assert.That(box.Position.y, Is.GreaterThanOrEqualTo(.4f));
        }

        [Test]
        public void ParallelPassOutsideTheClosedShell_IsNotTouch()
        {
            var box = new SupplyCrateMotion(new Vector3(4f, .409f, 2f), BoxHalf);
            var pawns = new List<SupplyCrateMotion.PawnStep> { Pawn(7, 1f, 7f, 2.9f) };
            Assert.That(box.Step(World(), StepDt, pawns).FirstCrewId, Is.EqualTo(-1));
            Assert.That(box.Position.x, Is.EqualTo(4f).Within(.0001f));
        }

        [Test]
        public void TouchAndExitCanBothHappenDuringOneFixedStep()
        {
            var box = new SupplyCrateMotion(new Vector3(8.93f, .409f, 2f), BoxHalf);
            var pawns = new List<SupplyCrateMotion.PawnStep> { Pawn(12, 7.99f, 9.30f) };

            var result = box.Step(World(width: 5f), StepDt, pawns);
            Assert.That(result.FirstCrewId, Is.EqualTo(12));
            Assert.That(result.Exited, Is.True);
            Assert.That(box.Position.x, Is.EqualTo(9f).Within(.01f));
            Assert.That(box.Step(World(width: 5f), StepDt, pawns).FirstCrewId, Is.EqualTo(-1));
        }

        [Test]
        public void ExplosionMovesBoxButCannotMakeItCrossSolidWall()
        {
            var box = new SupplyCrateMotion(new Vector3(4f, .409f, 2f), BoxHalf);
            var pawns = new List<SupplyCrateMotion.PawnStep>();
            var world = World();
            world.AddObstacle(new PhysicsObstacle(-1, new Vector3(5f, 0f, 1f),
                new Vector3(5.2f, 3.1f, 3f), false));
            box.ApplyExplosion(new Vector3(3.92f, .35f, 2f), 2f, 90f);
            Assert.That(box.Velocity.magnitude, Is.GreaterThan(5f));

            bool moved = false;
            for (int t = 0; t < 6; t++)
            {
                Assert.That(box.Step(world, StepDt, pawns).FirstCrewId, Is.EqualTo(-1));
                moved |= box.Position.x > 4.1f;
                Assert.That(box.Position.x + BoxHalf.x, Is.LessThanOrEqualTo(5.004f));
            }
            Assert.That(moved, Is.True);
        }

        [Test]
        public void PinnedCrate_StopsPawnWithoutShiftingThemThroughWall()
        {
            var box = new SupplyCrateMotion(new Vector3(4.49f, .409f, 2f), BoxHalf);
            var pawns = new List<SupplyCrateMotion.PawnStep> { Pawn(3, 3.4f, 4.8f) };
            var world = World();
            world.AddObstacle(new PhysicsObstacle(-1, new Vector3(5f, 0f, 1f),
                new Vector3(5.2f, 3.1f, 3f), false));

            Assert.That(box.Step(world, StepDt, pawns).FirstCrewId, Is.EqualTo(3));
            Assert.That(box.Position.x + BoxHalf.x, Is.LessThanOrEqualTo(5.004f));
            Assert.That(pawns[0].Resolved.x + PawnHalf.x,
                Is.LessThanOrEqualTo(box.Position.x - BoxHalf.x + .01f));
            Assert.That(pawns[0].Resolved.x, Is.GreaterThan(pawns[0].From.x));
        }

        [Test]
        public void ExplosionAfterInitialContact_StillMovesTheSamePhysicalBox()
        {
            var box = new SupplyCrateMotion(new Vector3(4f, .409f, 2f), BoxHalf);
            var world = World();
            var pawns = new List<SupplyCrateMotion.PawnStep> { Pawn(3, 3.17f, 3.3f) };
            Assert.That(box.Step(world, StepDt, pawns).FirstCrewId, Is.EqualTo(3));
            var before = box.Position;
            pawns.Clear();
            box.ApplyExplosion(before - Vector3.right * .35f, 2f, 60f);
            Assert.That(box.Step(world, StepDt, pawns).FirstCrewId, Is.EqualTo(-1));
            Assert.That(box.Position.x, Is.GreaterThan(before.x + .05f));
        }
    }
}
