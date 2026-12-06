namespace CheckersBrawl.Core
{
    /// <summary>
    /// 像素画面的**显示倍数**（「1 艺术像素 = N 屏幕像素」）运行期真值 = 玩家选的像素比例档。
    ///
    /// 【档位】可选 {2, 3, 4}、默认 2，不随屏幕高度自动升档；档位规则与存档在
    /// <c>PixelScaleStore</c>（上层程序集，本程序集不引用它）。每艺术像素恒为 1/36 米，
    /// 档位只决定画布（屏幕尺寸 ÷ 本值）有多少行、同屏看多少米。
    /// 唯一写入方是 <c>PixelScaleService</c>，出图 / 调试 / 相机都只读。
    /// </summary>
    public static class PixelScaleState
    {
        /// <summary>
        /// 出厂显示倍数（Core 层真源：本程序集不引用渲染程序集，
        /// <c>PixelScaleContract.PixelScaleDefault</c> 反过来引本值）。
        /// </summary>
        public const int Default = 2;

        /// <summary>当前显示倍数（默认 2；设置页可选 3、4）。</summary>
        public static int Unit = Default;
    }
}
