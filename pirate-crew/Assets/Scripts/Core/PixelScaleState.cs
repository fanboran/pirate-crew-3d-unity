namespace PirateCrew.Core
{
    /// <summary>
    /// 像素画面的**显示倍数**（「1 艺术像素 = N 屏幕像素」）运行期真值。
    ///
    /// 【不是玩家档】全项目只有一种像素画面（960×540 艺术画布、每艺术像素 1/36 米）。
    /// 本值只表示把这张画布铺满当前屏幕需要几倍，恒等于
    /// <c>PixelScaleStore.AutoUnit(屏高)</c>；唯一写入方是 <c>PixelScaleService</c>，
    /// 出图/调试/相机都只读。旧存档里的像素档位不再参与。
    /// </summary>
    public static class PixelScaleState
    {
        /// <summary>当前显示倍数（1080p = 2；高屏由服务按屏高重算）。</summary>
        public static int Unit = 2;
    }
}
