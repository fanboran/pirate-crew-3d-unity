using NUnit.Framework;
using CheckersBrawl.Rendering.Pixelart;
using UnityEngine;

namespace CheckersBrawl.Tests
{
    /// <summary>
    /// 视图空间像素吸附的纯函数断言（Sloane 口径）：
    /// 相机位置投影到自身 right/up 后必须落在 1/36 米格网上、位移不超过半格；
    /// 物体原点用吸附后的相机换算后同样落格。纯数学，无 GameObject。
    /// </summary>
    public class PixelSnapRuleTests
    {
        const float Unit = PixelScaleContract.ArtPixelMeters;

        static readonly Quaternion View = Quaternion.Euler(30f, 45f, 0f);

        static readonly Vector3 CameraPosition = new Vector3(12.3456f, 8.7654f, -3.2109f);

        [Test]
        public void SnapCameraPosition_ProjectionLandsOnGrid()
        {
            Vector3 snapped = PixelSnapRule.SnapCameraPosition(CameraPosition, View, Unit);

            Vector3 right = View * Vector3.right;
            Vector3 up = View * Vector3.up;
            float x = Vector3.Dot(snapped, right) / Unit;
            float y = Vector3.Dot(snapped, up) / Unit;

            Assert.That(x, Is.EqualTo(Mathf.Round(x)).Within(1e-3f), "相机在 right 轴上应落在格点");
            Assert.That(y, Is.EqualTo(Mathf.Round(y)).Within(1e-3f), "相机在 up 轴上应落在格点");
        }

        [Test]
        public void SnapCameraPosition_MovesAtMostHalfUnit()
        {
            Vector3 snapped = PixelSnapRule.SnapCameraPosition(CameraPosition, View, Unit);
            Assert.That(Vector3.Distance(snapped, CameraPosition), Is.LessThanOrEqualTo(Unit * 0.7072f),
                "吸附位移沿 right/up 两轴各 ≤ 半格，合位移 ≤ √2/2 格");
        }

        [Test]
        public void SnapCameraPosition_DoesNotChangeForwardComponent()
        {
            Vector3 snapped = PixelSnapRule.SnapCameraPosition(CameraPosition, View, Unit);
            Vector3 forward = View * Vector3.forward;

            Assert.That(Vector3.Dot(snapped, forward), Is.EqualTo(Vector3.Dot(CameraPosition, forward)).Within(1e-4f),
                "视线方向分量不属于像素格，吸附不得改动");
        }

        [Test]
        public void SnapCameraPosition_AlreadyAligned_IsNoOp()
        {
            Vector3 right = View * Vector3.right;
            Vector3 up = View * Vector3.up;
            Vector3 aligned = right * (Unit * 120f) + up * (Unit * -37f) + (View * Vector3.forward) * 9.5f;

            Vector3 snapped = PixelSnapRule.SnapCameraPosition(aligned, View, Unit);
            Assert.That(Vector3.Distance(snapped, aligned), Is.LessThan(1e-4f));
        }

        [Test]
        public void SnapObjectWorldOffset_WithSnappedCamera_PutsOriginOnGrid()
        {
            Vector3 camera = PixelSnapRule.SnapCameraPosition(CameraPosition, View, Unit);
            Vector3 objectPosition = new Vector3(-4.321f, 1.234f, 7.654f);

            Vector3 offset = PixelSnapRule.SnapObjectWorldOffset(objectPosition, camera, View, Unit);
            Vector3 snappedObject = objectPosition + offset;

            Vector3 right = View * Vector3.right;
            Vector3 up = View * Vector3.up;
            float x = Vector3.Dot(snappedObject - camera, right) / Unit;
            float y = Vector3.Dot(snappedObject - camera, up) / Unit;

            Assert.That(x, Is.EqualTo(Mathf.Round(x)).Within(1e-3f), "物体在 right 轴上应落在格点");
            Assert.That(y, Is.EqualTo(Mathf.Round(y)).Within(1e-3f), "物体在 up 轴上应落在格点");
        }

        [Test]
        public void SnapObjectWorldOffset_MovesAtMostHalfUnit()
        {
            Vector3 offset = PixelSnapRule.SnapObjectWorldOffset(
                new Vector3(-4.321f, 1.234f, 7.654f), CameraPosition, View, Unit);

            Assert.That(offset.magnitude, Is.LessThanOrEqualTo(Unit * 0.7072f),
                "物体吸附只补两轴各 ≤ 半格的余数");
        }

        [Test]
        public void SnapObjectWorldOffset_NonPositiveUnit_IsZero()
        {
            Assert.AreEqual(Vector3.zero, PixelSnapRule.SnapObjectWorldOffset(
                Vector3.one, Vector3.zero, View, 0f));
            Assert.AreEqual(Vector3.zero, PixelSnapRule.SnapObjectWorldOffset(
                Vector3.one, Vector3.zero, View, -1f));
        }

        [TestCase(20f, 0f)]
        [TestCase(30f, 45f)]
        [TestCase(60f, -149f)]
        public void Feet_StayOnPlaneWithoutChangingScreenGrid(float pitch, float yaw)
        {
            var view = Quaternion.Euler(pitch, yaw, 0);
            var p = new Vector3(13.731f, 5.502f, 2.319f);
            Vector3 offset = PixelSnapRule.SnapObjectWorldOffset(p, CameraPosition, view, Unit);
            Vector3 fixedOffset = PixelSnapRule.KeepSupportHeight(offset, view * Vector3.forward);
            Assert.AreEqual(0f, fixedOffset.y);
            Assert.AreEqual(0f, Vector3.Dot(fixedOffset - offset, view * Vector3.right), 1e-5f);
            Assert.AreEqual(0f, Vector3.Dot(fixedOffset - offset, view * Vector3.up), 1e-5f);
        }

        [Test]
        public void Feet_LevelViewCannotApplyUnboundedDepth()
        {
            var offset = new Vector3(.012f, -.012f, .005f);
            var flat = PixelSnapRule.KeepSupportHeight(offset, new Vector3(.5f, 1e-6f, .86f));
            Assert.AreEqual(0f, flat.y);
            Assert.Less(flat.magnitude, Unit);
        }
    }
}
