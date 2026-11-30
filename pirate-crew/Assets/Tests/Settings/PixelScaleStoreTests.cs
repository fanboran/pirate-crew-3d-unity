using NUnit.Framework;
using PirateCrew.Rendering.Pixelart;
using PirateCrew.Settings;

namespace PirateCrew.Tests.Settings
{
    /// <summary>
    /// <see cref="PixelScaleStore"/>（显示倍数纯换算）的契约测试：
    /// 全项目只有一种像素画面，倍数只由屏高决定；没有玩家可选档与存档字段。
    /// </summary>
    public sealed class PixelScaleStoreTests
    {
        [Test]
        public void ScaleDefault_IsTheTwoTimesReference()
        {
            Assert.AreEqual(PixelScaleContract.PixelScaleDefault, PixelScaleStore.ScaleDefault);
            Assert.AreEqual(2, PixelScaleStore.ScaleDefault);
            Assert.AreEqual(PixelScaleContract.ReferenceCanvasHeight, PixelScaleStore.ReferenceCanvasHeight,
                "参考画布高单一真源在 PixelScaleContract");
        }

        [Test]
        public void AutoUnit_ScalesWithScreenHeight_ClampedToContract()
        {
            // 参考画布高 540：整倍数换算 + [2,4] 钳制。
            Assert.AreEqual(2, PixelScaleStore.AutoUnit(1080), "1080p → 2×（960×540 画布）");
            Assert.AreEqual(3, PixelScaleStore.AutoUnit(1620), "1620p → 3×");
            Assert.AreEqual(4, PixelScaleStore.AutoUnit(2160), "2160p → 4×（仍是 960×540 画布）");
            Assert.AreEqual(2, PixelScaleStore.AutoUnit(1440), "1440p floor=2 → 下界 2");
            Assert.AreEqual(2, PixelScaleStore.AutoUnit(540), "540 floor=1 → 钳到下界");
            Assert.AreEqual(4, PixelScaleStore.AutoUnit(4320), "4320p → 上界 4");
            Assert.AreEqual(2, PixelScaleStore.AutoUnit(0), "无头/异常环境（高 0）回落默认档");
            Assert.AreEqual(2, PixelScaleStore.AutoUnit(-100));
        }

        [Test]
        public void AutoUnit_KeepsOneArtCanvasAcrossReferenceResolutions()
        {
            // 1080/1620/2160 都整除 540：同一张 960×540 画布，只是屏幕倍数不同。
            foreach (int height in new[] { 1080, 1620, 2160 })
            {
                int unit = PixelScaleStore.AutoUnit(height);
                Assert.AreEqual(540, height / unit, $"{height}p 下画布高应仍是 540 行");
                Assert.AreEqual(PixelScaleContract.ReferenceVisibleMeters,
                    PixelScaleContract.VisibleMetersForCanvas(height / unit), 1e-5f,
                    $"{height}p 下可见高度应仍是 15 米");
            }
        }
    }
}
