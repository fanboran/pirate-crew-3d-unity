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

        [TestCase(640, 480)]
        [TestCase(1280, 720)]
        [TestCase(1920, 1080)]
        public void CloudWalkSpawns_AreReadableWithBothTeamsWithinTheSameWorldSpan(int width, int height)
        {
            // 云端漫步双方站位与可站面高差：红四棋、蓝三棋。
            var pawns = new[]
            {
                new Vector3(23f, 6.5f, 23.5f), new Vector3(25f, 6.5f, 23.5f),
                new Vector3(23f, 6.5f, 26.5f), new Vector3(25f, 6.5f, 26.5f),
                new Vector3(15.5f, 7.5f, 6.5f), new Vector3(18.5f, 7.5f, 6.5f),
                new Vector3(17f, 7.5f, 3f)
            };
            Vector3 forward = -CameraFraming.ComputeFocusOffset(0f, 30f, 1f);
            Quaternion rotation = CameraFraming.ComputeRotationLooking(forward, 0f);
            Vector3 right = CameraFraming.Rotate(rotation, Vector3.right);
            Vector3 up = CameraFraming.Rotate(rotation, Vector3.up);
            var group = new CameraComposition.OpeningBounds();
            foreach (var pawn in pawns)
                group.AddPawn(pawn, new Vector3(.33f, .86f, .33f), right, up);
            // 两倍像素下，40/22.5 是 1080p 的保底视野，但 640×480 原生验证不能沿用这个倍率。
            float ordinaryHeight = height / 48f;
            var normal = new Vector2(ordinaryHeight * width / height, ordinaryHeight);
            Assert.IsTrue(CameraComposition.TryOpeningFrame(
                pawns[3], group, right, up, normal, CameraComposition.OpeningHeightLimit,
                out var focus, out float scale));
            Assert.That(ordinaryHeight * scale, Is.LessThanOrEqualTo(CameraComposition.OpeningHeightLimit));
            Assert.That(scale, Is.GreaterThanOrEqualTo(1f));
            var viewportCenter = new Vector2(Vector3.Dot(focus, right), Vector3.Dot(focus, up));
            var minimum = (group.Min - viewportCenter) / (normal * scale) + new Vector2(.5f, .5f);
            var maximum = (group.Max - viewportCenter) / (normal * scale) + new Vector2(.5f, .5f);
            Assert.That(CameraComposition.OpeningSafeArea.Contains(minimum), Is.True);
            Assert.That(CameraComposition.OpeningSafeArea.Contains(maximum), Is.True);
            Vector3 oldFocus = CameraComposition.Frame(pawns[3], pawns[2], right, up, normal,
                CameraComposition.EstablishingAnchor);
            Assert.That(CameraComposition.IsSafe(pawns[6], oldFocus, right, up, normal), Is.False,
                "回归必须能揭露原先以单队为焦点会丢另一队");
        }

        [Test]
        public void LongOpeningArena_RejectsAForcedOverview()
        {
            var group = new CameraComposition.OpeningBounds();
            var half = new Vector3(.3f, .9f, .3f);
            group.AddPawn(new Vector3(-25f, 2f, -9f), half, Vector3.right, Vector3.up);
            group.AddPawn(new Vector3(25f, 9f, 11f), half, Vector3.right, Vector3.up);
            Assert.That(CameraComposition.TryOpeningFrame(Vector3.zero, group, Vector3.right, Vector3.up,
                new Vector2(40f, 22.5f), CameraComposition.OpeningHeightLimit, out _, out _), Is.False);
        }

        [Test]
        public void Resize_TransfersTheLensWithoutJumpingTheWorldSpan()
        {
            const float physical = 25f;
            const float small = 240f / 36f;
            const float large = 360f / 36f;
            float optical = CameraComposition.TransferOpticalScale(physical / small, small, large);
            Assert.That(optical * large, Is.EqualTo(physical).Within(.001f));
            Assert.That(CameraComposition.TransferOpticalScale(optical, large, small) * small,
                Is.EqualTo(physical).Within(.001f));
        }

        [Test]
        public void RemoteReaction_DoesNotPullPrimaryOutOfFrame()
        {
            var primary = new Vector3(2f, 2f, 0f);
            var distant = new Vector3(2f, 18f, 0f);
            Assert.That(Frame(primary, distant, Wide), Is.EqualTo(Frame(primary, null, Wide)));
        }

        [Test]
        public void ReactionHoldsAtReadablyStableSubjectAndMovesBeforeItTouchesHud()
        {
            var size = new Vector2(20f, 12f);
            Assert.That(CameraComposition.ReactionFits(Vector3.zero, Vector3.right * 2f,
                Vector3.zero, Vector3.right, Vector3.up, size), Is.True);
            Assert.That(CameraComposition.ReactionFits(Vector3.right * 4f, Vector3.right * 6f,
                Vector3.zero, Vector3.right, Vector3.up, size), Is.False);
            Assert.That(CameraComposition.ReactionFits(Vector3.up * -3f, Vector3.up * -4f,
                Vector3.zero, Vector3.right, Vector3.up, size), Is.False);
        }

        [Test]
        public void ReactionKeepsTheImpactBankOnlyWhileItFitsOtherwiseKeepsTheTravelContext()
        {
            var size = new Vector2(20f, 12f);
            Vector3 from = Vector3.zero, trail = Vector3.right * 14f;
            Assert.That(CameraComposition.ReactionContext(Vector3.right * 5f, from, trail,
                Vector3.right, Vector3.up, size), Is.EqualTo(from));
            Assert.That(CameraComposition.ReactionContext(Vector3.right * 18f, from, trail,
                Vector3.right, Vector3.up, size), Is.EqualTo(trail));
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
