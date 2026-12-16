using NUnit.Framework;
using UnityEngine;
using Beat = CheckersBrawl.Battle.CameraComposition.Impact;

namespace CheckersBrawl.Battle.Tests
{
    public class CameraCompositionTests
    {
        static readonly Vector2 Wide = new Vector2(29f, 16f);

        static Vector3 Frame(Vector3 point, Vector3? context, Vector2 visible) =>
            CameraComposition.Frame(point, context, Vector3.right, Vector3.up, visible,
                CameraComposition.EstablishingAnchor);

        static bool IsSafe(Vector3 point, Vector3 pose, Vector2 visible) =>
            CameraComposition.IsSafe(point, pose, Vector3.right, Vector3.up, visible);

        [TestCase(29f, 16f)]
        [TestCase(16f, 24f)]
        [TestCase(7.25f, 4f)]
        public void HighTarget_IsBroughtBelowHudAcrossWidthsAndZooms(float width, float height)
        {
            var visible = new Vector2(width, height);
            Vector3 subject = new Vector3(2f, height * .41f, 100f);
            Assert.That(IsSafe(subject, Vector3.zero, visible), Is.False);
            Assert.That(IsSafe(subject, Frame(subject, null, visible), visible), Is.True);
        }

        [Test]
        public void TwoNearbyPoints_StayBelowHudWithoutChangingZoom()
        {
            var primary = new Vector3(0f, 0f, 0f);
            var landing = new Vector3(10f, 5f, 0f);
            Vector3 pose = Frame(primary, landing, Wide);
            Assert.That(IsSafe(primary, pose, Wide), Is.True);
            Assert.That(IsSafe(landing, pose, Wide), Is.True);
        }

        [Test]
        public void RemoteReaction_DoesNotPullPrimaryOutOfFrame()
        {
            var primary = new Vector3(2f, 2f, 0f);
            var distant = new Vector3(2f, 18f, 0f);
            Assert.That(Frame(primary, distant, Wide), Is.EqualTo(Frame(primary, null, Wide)));
        }

        [Test]
        public void Lead_HasBoundAndKeepsDirection()
        {
            Vector3 lead = CameraComposition.Anticipation(new Vector3(-60f, 9f, 0f), pawn: false);
            Assert.That(lead.magnitude, Is.LessThanOrEqualTo(2.001f));
            Assert.That(lead.x, Is.LessThan(0));
        }

        [Test]
        public void Execution_RealDragAndScrollCanReclaimButHeldButtonAndAimArrowsCannot()
        {
            var held = new BattleIntentFrame { OrbitDragHeld = true, MiddleDragHeld = true };
            Assert.That(CameraComposition.HasManualMotion(false, 1, 0, held), Is.False);
            held.LookYawDelta = 6f;
            Assert.That(CameraComposition.HasManualMotion(false, 0, 0, held), Is.True);
            held = new BattleIntentFrame { MiddleDragHeld = true, MiddlePanDelta = Vector2.right };
            Assert.That(CameraComposition.HasManualMotion(false, 0, 0, held), Is.True);
            held = new BattleIntentFrame { ZoomDelta = -1f };
            Assert.That(CameraComposition.HasManualMotion(false, 0, 0, held), Is.True);
            Assert.That(CameraComposition.HasManualMotion(true, 0, -1, default), Is.True);
        }

        [Test]
        public void ManualHold_RequiresExplicitReleaseNotASubsequentEvent()
        {
            var ownership = new CameraComposition.Ownership();
            Assert.That(ownership.TakeManual(), Is.True);
            Assert.That(ownership.TakeManual(), Is.False);
            Assert.That(ownership.IsManual, Is.True);
            ownership.ResumeDirection();
            Assert.That(ownership.IsManual, Is.False);
        }

        [Test]
        public void NearbyComboGroupsButLastKnockoutTakesPriorityAndFullDwell()
        {
            var composition = new CameraComposition.ImpactBeat();
            Assert.That(composition.Add(Vector3.zero, Beat.Blast, 0f, .35f), Is.True);
            Assert.That(composition.Add(Vector3.right, Beat.Hit, .03f, .50f), Is.True);
            Assert.That(composition.Add(2f * Vector3.right, Beat.Hit, .18f, .50f), Is.False);
            Assert.That(composition.Subject, Is.EqualTo(Vector3.right));
            Assert.That(composition.Context, Is.EqualTo(2f * Vector3.right));

            composition.Add(3f * Vector3.right, Beat.Exit, .25f, .95f);
            Assert.That(composition.Add(4f * Vector3.right, Beat.FinalExit, .31f, 1.15f), Is.True);
            Assert.That(composition.Subject, Is.EqualTo(4f * Vector3.right));
            Assert.That(composition.IsActive(1.40f), Is.True);
            Assert.That(composition.IsActive(1.50f), Is.False);
        }

        [Test]
        public void DistantAndRepeatImpacts_CannotProlongTheSequenceIndefinitely()
        {
            var composition = new CameraComposition.ImpactBeat();
            composition.Add(Vector3.zero, Beat.Hit, 0f, 1f);
            composition.Add(Vector3.up * 15f, Beat.Blast, .9f, 1f);
            Assert.That(composition.End, Is.EqualTo(1f));
            composition.Add(Vector3.right, Beat.Hit, .95f, .9f);
            Assert.That(composition.End, Is.EqualTo(1.25f));
            composition.Add(Vector3.zero, Beat.Hit, 1.20f, .9f);
            Assert.That(composition.Context, Is.EqualTo(Vector3.right));
            Assert.That(composition.IsActive(1.27f), Is.False);
        }
    }
}
