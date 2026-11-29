using UnityEngine;

namespace PirateCrew.Rendering.Pixelart
{
    /// <summary>
    /// **裁切放大**的唯一 Blit 实现：从 2× 世界画面正中央裁出一块，再放大到目标尺寸。
    ///
    /// 【为什么不重新渲染】全项目只有一种像素画面（960×540 艺术画布、每艺术像素 1/36 米）。
    /// 放大 = 在已经渲染好的 2× 画面上取中央区域再放大，相机与画布尺寸都不动，
    /// 所以像素网格日志与基准图逐字一致。
    ///
    /// 【两级采样】源图是 2× 画面（每个艺术像素 2×2 屏像素）；先在艺术像素分辨率上点采样
    /// 取裁切区（2×2 块均匀，等价无损），再放大到目标：
    /// <list type="bullet">
    ///   <item><b>2z 为整数</b>（z = 1、1.5、2、2.5、3…）：点采样放大成等大的 2z 像素块，边缘 crisp；</item>
    ///   <item><b>其余倍数</b>：双线性放大，得到连续的平滑观感（《泰拉瑞亚》式），不做最近邻硬跳。</item>
    /// </list>
    /// 裁切矩形本身是纯函数 <see cref="PixelScaleContract.CropZoomRect"/>（无头可测）。
    /// </summary>
    public static class PixelartCropZoom
    {
        /// <summary>裁切放大到 <paramref name="destination"/>。z 先经
        /// <see cref="PixelScaleContract.ClampCropZoom"/>；源/目标为空时直接返回。</summary>
        public static void Blit(Texture source, RenderTexture destination, float zoom)
        {
            if (source == null || destination == null)
                return;

            float z = PixelScaleContract.ClampCropZoom(zoom);
            CropRect crop = PixelScaleContract.CropZoomRect(z, source.width, source.height);
            if (crop.Width <= 0f || crop.Height <= 0f)
                return;

            // 源是 2× 画面：裁切区在艺术像素分辨率下 = 源裁切尺寸 ÷ 2。
            int artWidth = Mathf.Max(1, Mathf.RoundToInt(crop.Width * 0.5f));
            int artHeight = Mathf.Max(1, Mathf.RoundToInt(crop.Height * 0.5f));

            RenderTexture art = RenderTexture.GetTemporary(artWidth, artHeight, 0, destination.format);
            FilterMode savedFilter = source.filterMode;
            try
            {
                source.filterMode = FilterMode.Point;
                Graphics.Blit(source, art,
                    new Vector2(crop.Width / source.width, crop.Height / source.height),
                    new Vector2(crop.X / source.width, crop.Y / source.height));

                float block = 2f * z;
                bool crisp = Mathf.Abs(block - Mathf.Round(block)) < 1e-3f;
                art.filterMode = crisp ? FilterMode.Point : FilterMode.Bilinear;
                Graphics.Blit(art, destination);
            }
            finally
            {
                source.filterMode = savedFilter;
                RenderTexture.ReleaseTemporary(art);
            }
        }
    }
}
