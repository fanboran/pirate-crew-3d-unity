using System;
using NUnit.Framework;
using PirateCrew.Rendering.Pixelart;

namespace PirateCrew.Tests
{
    /// <summary>
    /// <see cref="PixelScaleContract"/> 的纯函数面断言（无 GameObject——无头验证台 All 域真跑）。
    /// 判据 = 从相机装配器抽出之前的**原公式**（下方 <c>Legacy*</c> 系列逐字抄写），
    /// 覆盖 1080p 各档、奇数高度、极小目标与档位上下界/步进——算式任何一处漂移都会在这里失配。
    /// </summary>
    public class PixelScaleContractTests
    {
        // ------------------------------------------------------------------
        // 旧式判据：抽出前 PixelartCameraRig.ComputeTargetSize 的算式（逐字抄写）
        // ------------------------------------------------------------------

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

        /// <summary>抽出前 PixelartCameraRig.SteppedPixelScale 的算式（边界 = 2026-09-24 裁决的 1:2–1:5）。</summary>
        static int LegacySteppedPixelScale(int current, int direction)
        {
            const int min = 2;
            const int max = 5;
            if (direction > 0)
                return Math.Min(current + 1, max);
            if (direction < 0)
                return Math.Max(current - 1, min);
            return current;
        }

        /// <summary>抽出前 PixelartCameraRig.WorldPerPixelFor 的算式。</summary>
        static float LegacyWorldPerPixelFor(float visibleMeters, int pixelScale)
        {
            return visibleMeters * Math.Max(1, pixelScale) / 1080f;
        }

        /// <summary>抽出前 rig.UnitSize 的算式。</summary>
        static float LegacyUnitSize(int canvasHeight, float orthographicSize)
        {
            return orthographicSize * 2f / canvasHeight;
        }

        // ------------------------------------------------------------------
        // TargetCanvas：目标宽高 ÷ 档位（画布尺寸）
        // ------------------------------------------------------------------

        [Test]
        public void TargetCanvas_1080p_AllContractScales_MatchLegacyFormula()
        {
            // 1920×1080 在契约域 2..5 档下的已知画布：960×540 / 640×360 / 480×270 / 384×216。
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
            // 奇数高/宽、非整除分辨率、极小目标都按旧式逐值对齐（余数落在右/下一条边上）。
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
            // 1081 高在 2× 下：画布 540、余 1 像素；3× 下：画布 360、余 1。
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
            Assert.That(odd.IsExact, Is.False);
        }

        [Test]
        public void TargetCanvas_DegenerateTargets_ClampSourceAndCanvasToTwo()
        {
            // 旧式的两道 Max(2, …)：目标尺寸先夹、画布再夹。1×1 在任意档位都得到 2×2。
            foreach (int scale in new[] { 1, 2, 5, 9 })
            {
                CanvasMetrics canvas = PixelScaleContract.TargetCanvas(1, 1, scale);
                Assert.That(canvas.SourceWidth, Is.EqualTo(2), $"档位 {scale}：目标宽夹到 2");
                Assert.That(canvas.SourceHeight, Is.EqualTo(2), $"档位 {scale}：目标高夹到 2");
                Assert.That(canvas.Width, Is.EqualTo(2), $"档位 {scale}：画布宽夹到 2");
                Assert.That(canvas.Height, Is.EqualTo(2), $"档位 {scale}：画布高夹到 2");
            }
        }

        [Test]
        public void TargetCanvas_NonPositiveScale_UsesOneLikeLegacyFormula()
        {
            // 旧式的 Mathf.Max(1, pixelScale)：0/负档按 1 算，不会除零。
            foreach (int scale in new[] { 0, -1, -7 })
            {
                CanvasMetrics canvas = PixelScaleContract.TargetCanvas(1920, 1080, scale);
                AssertLegacyTargetCanvas(1920, 1080, scale, canvas);
                Assert.That(canvas.Scale, Is.EqualTo(1));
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
        // 档位域：夹取与步进（上下界规则）
        // ------------------------------------------------------------------

        [Test]
        public void ContractBounds_AreTheRuledRange()
        {
            // 2026-09-24 裁决：滚轮只在 1:2–1:5 间步进，默认 2。
            Assert.That(PixelScaleContract.PixelScaleMin, Is.EqualTo(2));
            Assert.That(PixelScaleContract.PixelScaleMax, Is.EqualTo(5));
            Assert.That(PixelScaleContract.PixelScaleDefault, Is.EqualTo(2));
            Assert.That(PixelScaleContract.PixelScaleDefault,
                Is.InRange(PixelScaleContract.PixelScaleMin, PixelScaleContract.PixelScaleMax));
        }

        [Test]
        public void ClampPixelScale_ClampsIntoContractRange()
        {
            Assert.That(PixelScaleContract.ClampPixelScale(0), Is.EqualTo(PixelScaleContract.PixelScaleMin));
            Assert.That(PixelScaleContract.ClampPixelScale(1), Is.EqualTo(PixelScaleContract.PixelScaleMin));
            Assert.That(PixelScaleContract.ClampPixelScale(2), Is.EqualTo(2));
            Assert.That(PixelScaleContract.ClampPixelScale(3), Is.EqualTo(3));
            Assert.That(PixelScaleContract.ClampPixelScale(5), Is.EqualTo(5));
            Assert.That(PixelScaleContract.ClampPixelScale(6), Is.EqualTo(PixelScaleContract.PixelScaleMax));
            Assert.That(PixelScaleContract.ClampPixelScale(99), Is.EqualTo(PixelScaleContract.PixelScaleMax));
        }

        [Test]
        public void StepPixelScale_MatchesLegacyFormula_AcrossRangeAndDirections()
        {
            foreach (int current in new[] { -1, 0, 1, 2, 3, 4, 5, 6, 9 })
            {
                foreach (int direction in new[] { -2, -1, 0, 1, 2 })
                {
                    Assert.That(PixelScaleContract.StepPixelScale(current, direction),
                        Is.EqualTo(LegacySteppedPixelScale(current, direction)),
                        $"current={current} direction={direction}");
                }
            }
        }

        [Test]
        public void StepPixelScale_StopsAtBothEnds()
        {
            Assert.That(PixelScaleContract.StepPixelScale(PixelScaleContract.PixelScaleMin, -1),
                Is.EqualTo(PixelScaleContract.PixelScaleMin));
            Assert.That(PixelScaleContract.StepPixelScale(PixelScaleContract.PixelScaleMax, +1),
                Is.EqualTo(PixelScaleContract.PixelScaleMax));
            Assert.That(PixelScaleContract.StepPixelScale(4, +1), Is.EqualTo(5));
            Assert.That(PixelScaleContract.StepPixelScale(3, -1), Is.EqualTo(2));
        }

        // ------------------------------------------------------------------
        // 每像素世界尺寸与正交 / 可见米数互推
        // ------------------------------------------------------------------

        [Test]
        public void WorldPerPixelFor_MatchesLegacyFormula()
        {
            foreach (float visible in new[] { 8f, 13.7f, 18f, 28f, 32f, 37.5f })
            {
                foreach (int scale in new[] { 0, 1, 2, 3, 4, 5, 7 })
                {
                    Assert.That(PixelScaleContract.WorldPerPixelFor(visible, scale),
                        Is.EqualTo(LegacyWorldPerPixelFor(visible, scale)).Within(1e-7f),
                        $"visible={visible} scale={scale}");
                }
            }
        }

        [Test]
        public void WorldPerPixelFor_KeepsVisibleHeightIndependentOfScale()
        {
            // 不变量：画布高 × 每像素米数 = 屏幕高 ÷ 档位 × (可见米数 × 档位 ÷ 1080) = 可见米数（1080p）。
            foreach (int scale in new[] { 2, 3, 4, 5 })
            {
                int canvasHeight = 1080 / scale;
                float wpp = PixelScaleContract.WorldPerPixelFor(28f, scale);
                Assert.That(canvasHeight * wpp, Is.EqualTo(28f).Within(0.001f),
                    $"档位 {scale} 下可见高度应锁在 28m");
            }
        }

        [Test]
        public void CanvasUnitAndOrthographicSize_AreInverses()
        {
            foreach (int canvasHeight in new[] { 216, 270, 360, 540, 1080 })
            {
                foreach (float orthographicSize in new[] { 4f, 9f, 14f, 18f })
                {
                    float unit = PixelScaleContract.WorldPerPixelForCanvas(canvasHeight, orthographicSize);
                    Assert.That(unit, Is.EqualTo(LegacyUnitSize(canvasHeight, orthographicSize)).Within(1e-7f),
                        $"canvasHeight={canvasHeight} ortho={orthographicSize}");

                    float derivedSize = PixelScaleContract.OrthographicSizeForCanvas(canvasHeight, unit);
                    Assert.That(derivedSize, Is.EqualTo(orthographicSize).Within(1e-5f),
                        "画布 × 每像素米数 × 0.5 应还原正交尺寸");
                }
            }
        }

        [Test]
        public void WorldPerPixelForCanvas_DegenerateHeight_ReturnsZero()
        {
            Assert.That(PixelScaleContract.WorldPerPixelForCanvas(0, 14f), Is.EqualTo(0f));
            Assert.That(PixelScaleContract.WorldPerPixelForCanvas(-3, 14f), Is.EqualTo(0f));
        }

        [Test]
        public void VisibleMetersAndOrthographicSize_RoundTrip()
        {
            foreach (float visible in new[] { 0f, 8f, 18f, 28f, 37.5f })
            {
                float size = PixelScaleContract.OrthographicSizeForVisibleMeters(visible);
                Assert.That(size, Is.EqualTo(visible * 0.5f).Within(1e-7f));
                Assert.That(PixelScaleContract.VisibleMetersForOrthographicSize(size),
                    Is.EqualTo(visible).Within(1e-6f));
            }
        }

        // ------------------------------------------------------------------
        // 相机装配器的同名入口仍在，且委托到契约（签名与取值都不破）
        // ------------------------------------------------------------------

        [Test]
        public void CameraRig_PublicMembersDelegateToContract()
        {
            Assert.That(PixelartCameraRig.PixelScaleMin, Is.EqualTo(PixelScaleContract.PixelScaleMin));
            Assert.That(PixelartCameraRig.PixelScaleMax, Is.EqualTo(PixelScaleContract.PixelScaleMax));
            Assert.That(PixelartCameraRig.PixelScaleDefault, Is.EqualTo(PixelScaleContract.PixelScaleDefault));
            Assert.That(PixelartCameraRig.ReferenceScreenHeight,
                Is.EqualTo(PixelScaleContract.ReferenceScreenHeight));

            foreach (int current in new[] { 2, 3, 4, 5 })
            {
                foreach (int direction in new[] { -1, 0, 1 })
                {
                    Assert.That(PixelartCameraRig.SteppedPixelScale(current, direction),
                        Is.EqualTo(PixelScaleContract.StepPixelScale(current, direction)));
                }
            }

            foreach (int scale in new[] { 0, 2, 3, 5 })
            {
                Assert.That(PixelartCameraRig.WorldPerPixelFor(28f, scale),
                    Is.EqualTo(PixelScaleContract.WorldPerPixelFor(28f, scale)).Within(1e-7f));
            }
        }
    }
}
