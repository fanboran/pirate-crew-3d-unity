using PirateCrew.Rendering.Pixelart;

namespace PirateCrew.Settings
{
    /// <summary>
    /// **显示倍数**的纯换算层：全项目只有一种像素画面（960×540 艺术画布、
    /// 每艺术像素 <see cref="PixelScaleContract.ArtPixelMeters"/>），屏幕更高时按
    /// 「屏高 ÷ 参考画布高」取整数倍，把**同一张画布**铺满屏幕——不是另一个美术档。
    ///
    /// 【没有玩家可选档】手动像素档（2×/自动二选一）与存档字段已删除；旧存档里的
    /// <c>video.pixelScale</c> 键不再有人读，读到即忽略。倍数的唯一来路是
    /// <see cref="AutoUnit"/>，唯一写入方是 <c>PixelScaleService</c>。
    /// </summary>
    public static class PixelScaleStore
    {
        /// <summary>自动回落档（1080p 的 2×）。</summary>
        public const int ScaleDefault = PixelScaleContract.PixelScaleDefault;

        /// <summary>参考画布高（960×540）：自动倍数换算基准（屏幕高 ÷ 本值 = 整数倍数）。</summary>
        public const int ReferenceCanvasHeight = PixelScaleContract.ReferenceCanvasHeight;

        /// <summary>自动倍数下界：低于 1080p 也保持 2×（一张 960×540 画布，不再细分）。</summary>
        const int AutoUnitMin = 2;

        /// <summary>自动倍数上界：4K（2160）刚好把 960×540 画布铺满。</summary>
        const int AutoUnitMax = 4;

        /// <summary>
        /// 自动倍数（纯函数）：屏幕高 ÷ 参考画布高取最大整数，钳 [2, 4]。
        /// 1080p→2、1620p→3、2160p→4；非正数（无头/编辑器异常环境）回落默认档。
        /// </summary>
        public static int AutoUnit(int screenHeight)
        {
            if (screenHeight <= 0)
                return ScaleDefault;

            int unit = screenHeight / ReferenceCanvasHeight;
            if (unit < AutoUnitMin)
                unit = AutoUnitMin;
            if (unit > AutoUnitMax)
                unit = AutoUnitMax;
            return unit;
        }
    }
}
