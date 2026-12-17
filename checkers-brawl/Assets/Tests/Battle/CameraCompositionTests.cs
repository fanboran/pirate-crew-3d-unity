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

        [Test]
        public void InspectKeepsASightlineOrSweepsTheSmallestClearAngle()
        {
            const float yaw = 357f;
            Assert.AreEqual(yaw, CameraComposition.NearestInspectionYaw(yaw, _ => true));
            Assert.AreEqual(yaw, CameraComposition.NearestInspectionYaw(yaw, _ => false));
            Assert.AreEqual(yaw - 12f, CameraComposition.NearestInspectionYaw(yaw,
                a => a - yaw >= 20f || yaw - a >= 11f));
            Assert.AreEqual(yaw + 16f, CameraComposition.NearestInspectionYaw(yaw,
                a => a - yaw >= 15f || yaw - a >= 19f));
        }

        [TestCase(29f, 16f)]
        [TestCase(13f, 20f)]
        [TestCase(7.25f, 4f)]
        public void Aim_LeansTowardContactAndLeavesTheActorInFrame(float width, float height)
        {
            Vector2 visible = new Vector2(width, height);
            Vector3 actor = new Vector3(9f, 2f, 5f);
            Vector3 Focus(Vector3 end) =>
                CameraComposition.AimFocus(actor, end, Vector3.right, Vector3.up, visible);
            Assert.AreEqual(actor, Focus(actor));
            Vector3 near = actor + new Vector3(width * .35f, -height * .22f, 2f);
            Assert.Less(Vector3.Distance(Focus(near), Vector3.Lerp(actor, near, .4f)), .001f);
            Assert.IsTrue(IsSafe(near, Focus(near), visible));
            foreach (float sign in new[] { -1f, 1f })
            {
                Vector3 far = actor + new Vector3(sign * width * 4f, sign * height * 3f, -20f);
                Vector3 focus = Focus(far);
                Assert.IsTrue(IsSafe(actor, focus, visible));
                Assert.Greater(Vector3.Dot((focus - actor).normalized, (far - actor).normalized), .999f);
                Assert.Less((focus - actor).magnitude, .4f * (far - actor).magnitude);
            }
        }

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
        public void LongKnockbackAvoidsTheOldHoldAndRecenterOscillation()
        {
            // R62 千嶂飞练的同一枚红棋：以近似的实际俯角、速度、落差和取景，
            // 对照原内框判定跳到新构图，不靠改变焦距/帧率把问题藏起来。
            var size = new Vector2(1280f / 48f, 720f / 48f);
            // 导出的相机 Euler 为 (30,225,0)，直接用该投影平面，和驱动 yaw 参数分开。
            Vector3 right = new Vector3(-.707107f, 0f, .707107f);
            Vector3 up = new Vector3(-.353553f, .866025f, -.353553f);
            var origin = new Vector3(39.65f, 4.02f, 43.18f);
            var half = new Vector3(.33f, .86f, .33f);
            var launch = new Vector3(24.25f, 23.55f, -7.46f);
            const float gravity = 29.8f;
            var trail = origin;
            var legacy = CameraComposition.Frame(origin, null, right, up, size, CameraComposition.EstablishingAnchor);
            var next = legacy;
            var oldLens = legacy;
            var newLens = next;
            Vector3 previous = origin;
            Vector2 oldLastMove = Vector2.zero, newLastMove = Vector2.zero;
            float oldLargest = 0f, newLargest = 0f;
            for (int frame = 1; frame <= 41; frame++)
            {
                float t = Mathf.Floor(frame * (25f / 24f)) / 25f;
                Vector3 velocity = launch - Vector3.up * (gravity * t);
                Vector3 point = origin + launch * t - Vector3.up * (.5f * gravity * t * t);
                if ((point - trail).sqrMagnitude > 25f) trail = Vector3.Lerp(trail, point, .44f);
                Vector3 lead = CameraComposition.Anticipation(velocity, pawn: true);
                if (!CameraComposition.ReactionFits(point, point + lead, legacy, right, up, size))
                {
                    var context = CameraComposition.ReactionContext(point, origin, trail, right, up, size);
                    Vector3 framed = CameraComposition.Frame(point, context, right, up, size, CameraComposition.AirborneAnchor);
                    Vector3 led = framed + lead * .55f;
                    legacy = CameraComposition.IsSafe(point, led, right, up, size) ? led : framed;
                }
                next = CameraComposition.AdvanceReactionFocus(next, origin, previous, point, half,
                    velocity, right, up, size, 1f / 24f);
                float alpha = CameraFeelRules.ApproachAlpha(6f * 2.08f, .074f);
                Vector3 moveOld = Vector3.Lerp(oldLens, legacy, alpha) - oldLens;
                Vector3 moveNew = Vector3.Lerp(newLens, next, alpha) - newLens;
                oldLens += moveOld;
                newLens += moveNew;
                Vector2 oldStep = Plane(moveOld), newStep = Plane(moveNew);
                oldLargest = Mathf.Max(oldLargest, (oldStep - oldLastMove).magnitude);
                newLargest = Mathf.Max(newLargest, (newStep - newLastMove).magnitude);
                oldLastMove = oldStep;
                newLastMove = newStep;
                Assert.That(CameraComposition.IsSafe(point, newLens, right, up, size), Is.True,
                    $"快速离岸仍需拍清受击人，帧 {frame}");
                previous = point;
            }

            Assert.That(oldLargest, Is.GreaterThan(1.5f), "旧构图从停到追的速度变化大于一个正常物理步");
            Assert.That(newLargest, Is.LessThan(oldLargest * .70f),
                $"相同焦距与输出平滑下，不能把每次离开内框变成一次新的猛追；旧/新 {oldLargest:F2}/{newLargest:F2}m");

            Vector2 Plane(Vector3 offset) => new Vector2(Vector3.Dot(offset, right), Vector3.Dot(offset, up));
        }

        [Test]
        public void SmallReadableRecoilDoesNotSendTheCameraDrifting()
        {
            Vector3 origin = Vector3.zero;
            Vector3 point = new Vector3(.32f, .11f, .22f);
            Vector3 focus = Vector3.right * .40f;
            Assert.That(CameraComposition.AdvanceReactionFocus(focus, origin, origin, point,
                new Vector3(.33f, .86f, .33f), new Vector3(7f, 2f, 3f),
                Vector3.right, Vector3.up, Wide, .04f), Is.EqualTo(focus));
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
