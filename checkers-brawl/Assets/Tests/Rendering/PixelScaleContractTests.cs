using System;
using NUnit.Framework;
using CheckersBrawl.Rendering.Pixelart;
using UnityEngine;

namespace CheckersBrawl.Tests
{
    /// <summary>
    /// <see cref="PixelScaleContract"/> 的纯函数面断言（无 GameObject——无头验证台 All 域真跑）。
    ///
    /// 口径：每艺术像素恒为 1/36 米；画布 = 屏幕 ÷ 显示倍数（默认 2×：1080p → 960×540、可见 15 米；
    /// 3× / 4× 档画布更小、可见更少）；
    /// 放大是在整张画面上裁中央区域，倍数 z 连续（1–8）。判据 = 独立手写的锚点值。
    /// </summary>
    public class PixelScaleContractTests
    {
        static void LegacyTargetCanvas(int targetWidth, int targetHeight, int pixelScale,
            out int width, out int height, out int chosenScale, out int residualX, out int residualY)
        {
            int screenWidth = Math.Max(2, targetWidth);
            int screenHeight = Math.Max(2, targetHeight);
            int k = Math.Max(1, pixelScale);

            int exactWidth = screenWidth / k * k;
            int exactHeight = screenHeight / k * k;

            chosenScale = k;
            residualX = screenWidth - exactWidth;
            residualY = screenHeight - exactHeight;
            width = Math.Max(2, screenWidth / k);
            height = Math.Max(2, screenHeight / k);
        }

        // ------------------------------------------------------------------
        // 唯一像素画面：常量与可见米数
        // ------------------------------------------------------------------

        [Test]
        public void ArtPixelMeters_IsOneThirtySixth()
        {
            Assert.That(PixelScaleContract.ArtPixelMeters, Is.EqualTo(1f / 36f).Within(1e-7f));
            Assert.That(PixelScaleContract.ArtPixelMeters * 540f, Is.EqualTo(15f).Within(1e-5f),
                "540 行艺术画布 × 1/36 米 = 可见 15 米");
            Assert.That(PixelScaleContract.PixelScaleDefault, Is.EqualTo(2));
            Assert.That(PixelScaleContract.ReferenceVisibleMeters, Is.EqualTo(15f));
        }

        [Test]
        public void VisibleMetersForCanvas_Anchors()
        {
            Assert.That(PixelScaleContract.VisibleMetersForCanvas(540), Is.EqualTo(15f).Within(1e-5f));
            Assert.That(PixelScaleContract.VisibleMetersForCanvas(270), Is.EqualTo(7.5f).Within(1e-5f));
            Assert.That(PixelScaleContract.VisibleMetersForCanvas(0), Is.EqualTo(0f));
        }

        // ------------------------------------------------------------------
        // 裁切放大：连续倍数
        // ------------------------------------------------------------------

        [Test]
        public void ZoomForVisibleMeters_Anchors()
        {
            Assert.That(PixelScaleContract.ZoomForVisibleMeters(15f), Is.EqualTo(1f).Within(1e-6f));
            Assert.That(PixelScaleContract.ZoomForVisibleMeters(7.5f), Is.EqualTo(2f).Within(1e-6f));
            Assert.That(PixelScaleContract.ZoomForVisibleMeters(5f), Is.EqualTo(3f).Within(1e-6f));
            Assert.That(PixelScaleContract.ZoomForVisibleMeters(3f), Is.EqualTo(5f).Within(1e-6f));
            Assert.That(PixelScaleContract.ZoomForVisibleMeters(20f), Is.EqualTo(1f),
                "超过 15 米的请求按 1（最广）处理，由调用方决定是否报错");
        }

        [Test]
        public void ZoomForVisibleMeters_IsContinuousAndClamped()
        {
            Assert.That(PixelScaleContract.ZoomForVisibleMeters(10f), Is.EqualTo(1.5f).Within(1e-6f));
            Assert.That(PixelScaleContract.ZoomForVisibleMeters(12f), Is.EqualTo(1.25f).Within(1e-6f));
            Assert.That(PixelScaleContract.ZoomForVisibleMeters(1f), Is.EqualTo(8f).Within(1e-6f),
                "极小请求钳到上限 8");
            Assert.That(PixelScaleContract.ZoomForVisibleMeters(0f), Is.EqualTo(1f));
            Assert.That(PixelScaleContract.ZoomForVisibleMeters(-3f), Is.EqualTo(1f));
        }

        [Test]
        public void ClampCropZoom_ClampsIntoOneToEight()
        {
            Assert.That(PixelScaleContract.ClampCropZoom(0f), Is.EqualTo(1f));
            Assert.That(PixelScaleContract.ClampCropZoom(1f), Is.EqualTo(1f));
            Assert.That(PixelScaleContract.ClampCropZoom(2.5f), Is.EqualTo(2.5f));
            Assert.That(PixelScaleContract.ClampCropZoom(8f), Is.EqualTo(8f));
            Assert.That(PixelScaleContract.ClampCropZoom(99f), Is.EqualTo(8f));
        }

        [Test]
        public void ClampZoom_ClampsRuntimeIntoOneToFour()
        {
            Assert.That(PixelScaleContract.MaxZoom, Is.EqualTo(4f));
            Assert.That(PixelScaleContract.ClampZoom(0f), Is.EqualTo(1f));
            Assert.That(PixelScaleContract.ClampZoom(1f), Is.EqualTo(1f));
            Assert.That(PixelScaleContract.ClampZoom(2.5f), Is.EqualTo(2.5f));
            Assert.That(PixelScaleContract.ClampZoom(4f), Is.EqualTo(4f));
            Assert.That(PixelScaleContract.ClampZoom(99f), Is.EqualTo(4f));
            Assert.That(PixelScaleContract.ClampZoom(float.NaN), Is.EqualTo(1f));
        }

        [Test]
        public void ZoomConstants_MatchDesign()
        {
            Assert.That(PixelScaleContract.ZoomStep, Is.EqualTo(1.1f).Within(1e-6f));
            Assert.That(PixelScaleContract.ZoomSmoothingSeconds, Is.EqualTo(0.08f).Within(1e-6f));
        }

        [Test]
        public void ZoomTowards_AfterTenTimeConstants_IsWithinOnePercent()
        {
            float current = 1f;
            const float target = 4f;
            float tenTau = PixelScaleContract.ZoomSmoothingSeconds * 10f;

            float next = PixelScaleContract.ZoomTowards(current, target, tenTau);
            float error = Math.Abs(next - target) / target;
            Assert.That(error, Is.LessThan(0.01f), "10 倍时间常数后误差应 < 1%");

            // 逐帧推进（每帧 1/60 s）同样在 10τ 内收敛。
            float stepCurrent = current;
            for (int i = 0; i < Mathf.RoundToInt(tenTau * 60f); i++)
                stepCurrent = PixelScaleContract.ZoomTowards(stepCurrent, target, 1f / 60f);
            Assert.That(Math.Abs(stepCurrent - target) / target, Is.LessThan(0.01f));
        }

        [Test]
        public void ZoomToView_IsIdentityAtZoomOne()
        {
            var center = new Vector2(960f, 540f);
            foreach (Vector2 p in new[]
            {
                Vector2.zero, new Vector2(0.25f, 0.75f), new Vector2(1920f, 1080f), new Vector2(123f, 456f),
            })
            {
                Assert.That(PixelScaleContract.ZoomToView(p, center, 1f), Is.EqualTo(p),
                    "z = 1 时画面坐标 → 视图坐标必须恒等");
            }
        }

        [Test]
        public void ZoomToView_AnchorsAtZoomTwo()
        {
            var center = new Vector2(0.5f, 0.5f);
            Vector2 unchanged = PixelScaleContract.ZoomToView(center, center, 2f);
            Assert.That(unchanged.x, Is.EqualTo(center.x).Within(1e-7f));
            Assert.That(unchanged.y, Is.EqualTo(center.y).Within(1e-7f));

            Vector2 quarter = PixelScaleContract.ZoomToView(new Vector2(0.25f, 0.25f), center, 2f);
            Assert.That(quarter.x, Is.EqualTo(0.375f).Within(1e-7f), "四分之一点映射到 0.375");
            Assert.That(quarter.y, Is.EqualTo(0.375f).Within(1e-7f));
        }

        [Test]
        public void ZoomToView_AndViewToZoomed_AreInverses()
        {
            var center = new Vector2(480f, 270f);
            var p = new Vector2(123f, 456f);
            foreach (float z in new[] { 1f, 1.37f, 2f, 4f })
            {
                Vector2 view = PixelScaleContract.ZoomToView(p, center, z);
                Vector2 back = PixelScaleContract.ViewToZoomed(view, center, z);
                Assert.That(back.x, Is.EqualTo(p.x).Within(1e-3f), "z=" + z);
                Assert.That(back.y, Is.EqualTo(p.y).Within(1e-3f), "z=" + z);
            }
        }

        [Test]
        public void CropZoomRect_CentersAndScales()
        {
            CropRect four = PixelScaleContract.CropZoomRect(4f, 1920, 1080);
            Assert.That(four.Width, Is.EqualTo(480f).Within(1e-5f));
            Assert.That(four.Height, Is.EqualTo(270f).Within(1e-5f));
            Assert.That(four.X, Is.EqualTo(720f).Within(1e-5f));
            Assert.That(four.Y, Is.EqualTo(405f).Within(1e-5f));

            CropRect oneAndHalf = PixelScaleContract.CropZoomRect(1.5f, 1920, 1080);
            Assert.That(oneAndHalf.Width, Is.EqualTo(1280f).Within(1e-5f));
            Assert.That(oneAndHalf.Height, Is.EqualTo(720f).Within(1e-5f));
            Assert.That(oneAndHalf.X, Is.EqualTo(320f).Within(1e-5f));
            Assert.That(oneAndHalf.Y, Is.EqualTo(180f).Within(1e-5f));

            CropRect one = PixelScaleContract.CropZoomRect(1f, 1920, 1080);
            Assert.That(one.Width, Is.EqualTo(1920f).Within(1e-5f));
            Assert.That(one.Height, Is.EqualTo(1080f).Within(1e-5f));
            Assert.That(one.X, Is.EqualTo(0f));
            Assert.That(one.Y, Is.EqualTo(0f));
        }

        [Test]
        public void CropZoomRect_DegenerateInputs_ReturnZero()
        {
            CropRect zeroWidth = PixelScaleContract.CropZoomRect(4f, 0, 1080);
            Assert.That(zeroWidth.Width, Is.EqualTo(0f));
            Assert.That(zeroWidth.Height, Is.EqualTo(0f));

            CropRect negative = PixelScaleContract.CropZoomRect(4f, -1920, -1080);
            Assert.That(negative.Width, Is.EqualTo(0f));
        }

        // ------------------------------------------------------------------
        // TargetCanvas：目标宽高 ÷ 显示倍数（画布尺寸）
        // ------------------------------------------------------------------

        [Test]
        public void TargetCanvas_1080p_AllScales_MatchLegacyFormula()
        {
            int[][] expected =
            {
                new[] { 2, 960, 540 },
                new[] { 3, 640, 360 },
                new[] { 4, 480, 270 },
                new[] { 5, 384, 216 },
            };

            foreach (int[] row in expected)
            {
                int scale = row[0];
                CanvasMetrics canvas = PixelScaleContract.TargetCanvas(1920, 1080, scale);

                Assert.That(canvas.Width, Is.EqualTo(row[1]), $"档位 {scale} 的画布宽");
                Assert.That(canvas.Height, Is.EqualTo(row[2]), $"档位 {scale} 的画布高");
                Assert.That(canvas.IsExact, Is.True, $"1080p 在 {scale}× 下应严格整数映射");
                AssertLegacyTargetCanvas(1920, 1080, scale, canvas);
            }
        }

        [Test]
        public void TargetCanvas_ArbitraryAndOddSizes_MatchLegacyFormula()
        {
            int[][] targets =
            {
                new[] { 1920, 1081 },
                new[] { 1919, 1079 },
                new[] { 2560, 1440 },
                new[] { 1366, 768 },
                new[] { 3840, 2160 },
                new[] { 1281, 721 },
                new[] { 2, 2 },
                new[] { 1, 1 },
                new[] { 3, 5 },
            };

            foreach (int[] target in targets)
            {
                for (int scale = 1; scale <= 7; scale++)
                {
                    CanvasMetrics canvas = PixelScaleContract.TargetCanvas(target[0], target[1], scale);
                    AssertLegacyTargetCanvas(target[0], target[1], scale, canvas);
                }
            }
        }

        [Test]
        public void TargetCanvas_OddHeight_LeavesResidualAndReportsNotExact()
        {
            CanvasMetrics even = PixelScaleContract.TargetCanvas(1920, 1081, 2);
            Assert.That(even.Height, Is.EqualTo(540));
            Assert.That(even.ResidualY, Is.EqualTo(1));
            Assert.That(even.ResidualX, Is.EqualTo(0));
            Assert.That(even.IsExact, Is.False);

            CanvasMetrics odd = PixelScaleContract.TargetCanvas(1919, 1079, 3);
            Assert.That(odd.Width, Is.EqualTo(639));
            Assert.That(odd.Height, Is.EqualTo(359));
            Assert.That(odd.ResidualX, Is.EqualTo(2));
            Assert.That(odd.ResidualY, Is.EqualTo(2));
        }

        [Test]
        public void TargetCanvas_DegenerateTargets_ClampSourceAndCanvasToTwo()
        {
            foreach (int scale in new[] { 1, 2, 5, 9 })
            {
                CanvasMetrics canvas = PixelScaleContract.TargetCanvas(1, 1, scale);
                Assert.That(canvas.SourceWidth, Is.EqualTo(2), $"档位 {scale}：目标宽夹到 2");
                Assert.That(canvas.SourceHeight, Is.EqualTo(2), $"档位 {scale}：目标高夹到 2");
                Assert.That(canvas.Width, Is.EqualTo(2), $"档位 {scale}：画布宽夹到 2");
                Assert.That(canvas.Height, Is.EqualTo(2), $"档位 {scale}：画布高夹到 2");
            }
        }

        static void AssertLegacyTargetCanvas(int targetWidth, int targetHeight, int pixelScale,
            CanvasMetrics actual)
        {
            LegacyTargetCanvas(targetWidth, targetHeight, pixelScale,
                out int width, out int height, out int chosenScale, out int residualX, out int residualY);

            Assert.That(actual.Width, Is.EqualTo(width), $"{targetWidth}×{targetHeight}@{pixelScale} 宽");
            Assert.That(actual.Height, Is.EqualTo(height), $"{targetWidth}×{targetHeight}@{pixelScale} 高");
            Assert.That(actual.Scale, Is.EqualTo(chosenScale), $"{targetWidth}×{targetHeight}@{pixelScale} 档位");
            Assert.That(actual.ResidualX, Is.EqualTo(residualX), $"{targetWidth}×{targetHeight}@{pixelScale} 横向余数");
            Assert.That(actual.ResidualY, Is.EqualTo(residualY), $"{targetWidth}×{targetHeight}@{pixelScale} 纵向余数");
            Assert.That(actual.IsExact, Is.EqualTo(residualX == 0 && residualY == 0),
                $"{targetWidth}×{targetHeight}@{pixelScale} 整数映射标记");
        }

        // ------------------------------------------------------------------
        // 正交 / 可见米数互推
        // ------------------------------------------------------------------

        [Test]
        public void VisibleMetersAndOrthographicSize_RoundTrip()
        {
            foreach (float visible in new[] { 0f, 7.5f, 15f })
            {
                float size = PixelScaleContract.OrthographicSizeForVisibleMeters(visible);
                Assert.That(size, Is.EqualTo(visible * 0.5f).Within(1e-7f));
                Assert.That(PixelScaleContract.VisibleMetersForOrthographicSize(size),
                    Is.EqualTo(visible).Within(1e-6f));
            }
        }

        [Test]
        public void CameraRig_DefaultDelegatesToContract()
        {
            Assert.That(PixelartCameraRig.PixelScaleDefault,
                Is.EqualTo(PixelScaleContract.PixelScaleDefault));
        }
    }
}
