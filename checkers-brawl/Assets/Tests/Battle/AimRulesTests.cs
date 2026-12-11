using NUnit.Framework;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Levels;
using UnityEngine;

namespace CheckersBrawl.Battle.Tests
{
    /// <summary>
    /// 落点瞄准 / 跳跃 / 小地图取景 / 选中血条的纯规则测试（无头可跑，不实例化 MonoBehaviour）。
    /// </summary>
    [TestFixture]
    public class AimRulesTests
    {
        const float Tolerance = 1e-3f;

        // ------------------------------------------------------------------
        // 小地图固定比例取景
        // ------------------------------------------------------------------

        [Test]
        public void Minimap_L2_UsesFixedScaleAndShiftsTopBand()
        {
            MinimapFramingRules.Layout layout = MinimapFramingRules.ForArena(66f, 58f);

            Assert.AreEqual(1.75f, layout.Scale, Tolerance, "常规跨度必须用固定比例");
            Assert.AreEqual(119, layout.ContentWidth);
            Assert.AreEqual(105, layout.ContentHeight);
            Assert.AreEqual(131f, layout.PanelWidth, Tolerance);
            Assert.AreEqual(119f, layout.PanelHeight, Tolerance);
            Assert.AreEqual(17f, layout.TopBandShift, Tolerance, "比旧 102 高 17，徽章/提示盘下移 17");
        }

        [Test]
        public void Minimap_MechArena_DoesNotShiftTopBand()
        {
            MinimapFramingRules.Layout layout = MinimapFramingRules.ForArena(52f, 26f);

            Assert.AreEqual(95, layout.ContentWidth);
            Assert.AreEqual(49, layout.ContentHeight);
            Assert.AreEqual(0f, layout.TopBandShift, Tolerance, "低于旧窗体高时不向上顶 HUD");
        }

        [Test]
        public void Minimap_Mapping_CenterAndCornersStayInFrame()
        {
            MinimapFramingRules.Layout layout = MinimapFramingRules.ForArena(66f, 58f);
            Vector2 center = layout.Mapping.WorldToNormalized(33f, 29f);
            Assert.AreEqual(0.5f, center.x, Tolerance);
            Assert.AreEqual(0.5f, center.y, Tolerance);

            foreach (Vector2 corner in new[]
            {
                layout.Mapping.WorldToNormalized(0f, 0f),
                layout.Mapping.WorldToNormalized(66f, 58f),
            })
            {
                Assert.GreaterOrEqual(corner.x, 0f);
                Assert.LessOrEqual(corner.x, 1f);
                Assert.GreaterOrEqual(corner.y, 0f);
                Assert.LessOrEqual(corner.y, 1f);
            }
        }

        [Test]
        public void Minimap_OversizedArena_FallsBackWithinPanelCaps()
        {
            MinimapFramingRules.Layout layout = MinimapFramingRules.ForArena(1000f, 1000f);

            Assert.Less(layout.Scale, MinimapFramingRules.PixelsPerMeter);
            Assert.LessOrEqual(layout.ContentWidth, MinimapFramingRules.MaxContentWidth);
            Assert.LessOrEqual(layout.ContentHeight, MinimapFramingRules.MaxContentHeight);
        }

        // ------------------------------------------------------------------
        // 跳跃
        // ------------------------------------------------------------------

        [Test]
        public void Jump_LaunchesToPointWithinRange()
        {
            Vector3 origin = new Vector3(3f, 1f, 4f);
            Vector3 target = new Vector3(11f, 0.5f, 10f);

            Vector3 clampedTarget = JumpRules.ClampTarget(origin, target, out bool clamped);
            Assert.IsFalse(clamped, "10 m 内不夹取");
            Assert.AreEqual(target, clampedTarget);

            Vector3 velocity = JumpRules.LaunchVelocity(origin, target);
            float flightTime = JumpRules.FlightTimeForDistance(
                new Vector2(target.x - origin.x, target.z - origin.z).magnitude);
            Vector3 predicted = JumpRules.PredictPosition(origin, velocity, flightTime);

            Assert.AreEqual(target.x, predicted.x, Tolerance);
            Assert.AreEqual(target.y, predicted.y, Tolerance);
            Assert.AreEqual(target.z, predicted.z, Tolerance);
        }

        [Test]
        public void Jump_ClampsBeyondTwelveMeters()
        {
            Vector3 origin = Vector3.zero;
            Vector3 target = new Vector3(30f, 0f, 0f);

            Vector3 clampedTarget = JumpRules.ClampTarget(origin, target, out bool clamped);

            Assert.IsTrue(clamped);
            Assert.AreEqual(12f, clampedTarget.x, Tolerance);
            Assert.AreEqual(0f, clampedTarget.z, Tolerance);
        }

        [Test]
        public void Jump_MaxDistanceApexIsAboutTwoPointFourMeters()
        {
            Vector3 target = new Vector3(JumpRules.MaxHorizontalDistance, 0f, 0f);
            Vector3 velocity = JumpRules.LaunchVelocity(Vector3.zero, target);
            float apex = velocity.y * velocity.y / (2f * -StandardThrowRules.LaunchGravityY);

            Assert.AreEqual(2.4f, apex, 1e-2f);
        }

        [Test]
        public void JumpDownward_StillArcsUpwardAndHitsLowerTarget()
        {
            Vector3 origin = new Vector3(0f, 6f, 0f);
            Vector3 target = new Vector3(5f, 0.5f, 0f);
            Vector3 velocity = JumpRules.LaunchVelocity(origin, target);

            Assert.GreaterOrEqual(velocity.y, JumpRules.MinDownwardJumpUpVelocity - 1e-4f,
                "向低处跳跃必须有向上的起跳弧，不得原地向下砸进自身地板");

            float gAbs = -StandardThrowRules.LaunchGravityY;
            float tHit = (velocity.y + Mathf.Sqrt(velocity.y * velocity.y - 2f * gAbs * (target.y - origin.y))) / gAbs;
            Vector3 predicted = JumpRules.PredictPosition(origin, velocity, tHit);
            Assert.AreEqual(target.x, predicted.x, Tolerance);
            Assert.AreEqual(target.y, predicted.y, Tolerance);
        }

        // ------------------------------------------------------------------
        // 落点反解
        // ------------------------------------------------------------------

        [Test]
        public void Ballistic_SolvesArcThatPassesThroughTargetAtFixedSpeed()
        {
            Vector3 origin = new Vector3(0f, 1f, 0f);
            Vector3 target = new Vector3(20f, 0f, 10f);
            const float speed = StandardThrowRules.MaxLaunchSpeed;

            bool solved = BallisticAimRules.TrySolveVelocity(
                origin, target, speed, StandardThrowRules.LaunchGravityY, out Vector3 velocity);

            Assert.IsTrue(solved);
            Assert.AreEqual(speed, velocity.magnitude, 1e-2f, "反解不改变初速大小");

            float horizontalSpeed = new Vector2(velocity.x, velocity.z).magnitude;
            float time = new Vector2(target.x - origin.x, target.z - origin.z).magnitude / horizontalSpeed;
            Vector3 predicted = BallisticAimRules.PredictPosition(
                origin, velocity, StandardThrowRules.LaunchGravityY, time);

            Assert.AreEqual(target.x, predicted.x, 1e-2f);
            Assert.AreEqual(target.y, predicted.y, 1e-2f);
            Assert.AreEqual(target.z, predicted.z, 1e-2f);
        }

        [Test]
        public void Ballistic_ClampsTargetWhenOutOfRange()
        {
            Vector3 origin = new Vector3(0f, 1f, 0f);
            Vector3 target = new Vector3(0f, 0f, 100f);

            Vector3 clampedTarget = BallisticAimRules.ClampToReachable(
                origin, target, StandardThrowRules.MaxLaunchSpeed,
                StandardThrowRules.LaunchGravityY, out bool clamped);

            Assert.IsTrue(clamped);
            Assert.Less(new Vector2(clampedTarget.x, clampedTarget.z).magnitude, 40f);
            Assert.IsTrue(BallisticAimRules.TrySolveVelocity(
                origin, clampedTarget, StandardThrowRules.MaxLaunchSpeed,
                StandardThrowRules.LaunchGravityY, out _), "夹取后的点必须可解");
        }

        [Test]
        public void Ballistic_ToThrowParams_RoundTripsYawAndSpeed()
        {
            Vector3 velocity = new Vector3(10f, 12f, 10f);
            ThrowParams p = BallisticAimRules.ToThrowParams(velocity);

            Assert.AreEqual(45f, p.YawDegrees, 1e-2f, "世界方位：+X 与 +Z 等分 = 45°");
            Assert.Greater(p.ElevationDegrees, 0f);
            Assert.Greater(p.Power, 0f);
            Assert.LessOrEqual(p.Power, 1f);
        }

        // ------------------------------------------------------------------
        // 瞄准模式 / 选中血条
        // ------------------------------------------------------------------

        [Test]
        public void AimMode_TogglesBetweenPointAndDrag()
        {
            Assert.AreEqual(AimMode.Drag, AimModeRules.Toggle(AimMode.Point));
            Assert.AreEqual(AimMode.Point, AimModeRules.Toggle(AimMode.Drag));
            Assert.IsTrue(AimModeRules.IsPoint(AimMode.Point));
            Assert.IsFalse(AimModeRules.IsPoint(AimMode.Drag));
        }

        [Test]
        public void HealthBar_FillPixels_IsPixelAligned()
        {
            Assert.AreEqual(32, HealthBarRules.FillPixels(100, 100));
            Assert.AreEqual(16, HealthBarRules.FillPixels(50, 100));
            Assert.AreEqual(0, HealthBarRules.FillPixels(0, 100));
            Assert.AreEqual(0, HealthBarRules.FillPixels(1, 100));
            Assert.AreEqual(0, HealthBarRules.FillPixels(100, 0), "坏数据不除零");
        }
    }
}
