using System;

namespace PirateCrew.Rendering.Pixelart
{
    /// <summary>
    /// **像素画面与裁切放大**的纯函数契约（只依赖 <see cref="System.Math"/>，不碰
    /// <c>GameObject</c> / <c>Camera</c> / 任何 UnityEngine 原生 API——无头验证台可直接跑）。
    ///
    /// 【唯一像素画面】全项目只有一种艺术画面：参考 1920×1080 输出 → 艺术画布 960×540、
    /// 可见 15 米高、每艺术像素 <see cref="ArtPixelMeters"/> = 15÷540 = 1/36 米。
    /// 屏幕更高时只把同一张 960×540 画布整数倍铺满屏幕（<see cref="TargetCanvas"/>），
    /// 不产生第二种美术颗粒。
    ///
    /// 【放大 = 裁切后放大，不重新渲染】<see cref="CropZoomRect"/> 给中央裁切矩形，
    /// 调用方把这块 2× 画面放大到输出尺寸。放大倍数 z 是连续浮点数（1 ≤ z ≤ 8），
    /// 不再有离散像素档。
    /// </summary>
    public static class PixelScaleContract
    {
        /// <summary>参考输出宽（1080p）。</summary>
        public const int ReferenceScreenWidth = 1920;

        /// <summary>参考输出高（1080p）。</summary>
        public const int ReferenceScreenHeight = 1080;

        /// <summary>参考艺术画布宽。</summary>
        public const int ReferenceCanvasWidth = 960;

        /// <summary>参考艺术画布高。</summary>
        public const int ReferenceCanvasHeight = 540;

        /// <summary>2× 艺术画布的可见高度（米）。</summary>
        public const float ReferenceVisibleMeters = 15f;

        /// <summary>一个艺术像素的世界尺寸（米）：15 ÷ 540 = 1/36。全仓唯一常量。</summary>
        public const float ArtPixelMeters = ReferenceVisibleMeters / ReferenceCanvasHeight;

        /// <summary>参考画布相对屏幕的显示倍数（1920×1080 → 960×540）。</summary>
        public const int PixelScaleDefault = 2;

        /// <summary>裁切放大倍数的下限。</summary>
        public const float CropZoomMin = 1f;

        /// <summary>裁切放大倍数的上限。</summary>
        public const float CropZoomMax = 8f;

        /// <summary>
        /// 「艺术画布高 → 可见米数」：<c>画布高 × ArtPixelMeters</c>。
        /// 1080p·2×（画布 540）→ 15 米。
        /// </summary>
        public static float VisibleMetersForCanvas(int canvasHeight)
        {
            return Math.Max(0, canvasHeight) * ArtPixelMeters;
        }

        /// <summary>
        /// 「想要看多少米高 → 裁切放大倍数 z」：<c>z = 15 ÷ 米数</c>，钳在
        /// [<see cref="CropZoomMin"/>, <see cref="CropZoomMax"/>]。
        /// 米数 ≥ 15（或非正）→ 1（整张 2× 画面，已经是最广）。
        /// </summary>
        public static float ZoomForVisibleMeters(float visibleMeters)
        {
            if (!(visibleMeters > 0f) || visibleMeters >= ReferenceVisibleMeters)
                return CropZoomMin;
            return ClampZoom(ReferenceVisibleMeters / visibleMeters);
        }

        /// <summary>把任意请求的放大倍数钳进契约域 [1, 8]（NaN/无穷按下限）。</summary>
        public static float ClampZoom(float zoom)
        {
            if (!(zoom > 0f) || float.IsInfinity(zoom) || float.IsNaN(zoom))
                return CropZoomMin;
            return Math.Min(Math.Max(zoom, CropZoomMin), CropZoomMax);
        }

        /// <summary>
        /// 中央裁切矩形（源图像素坐标，原点左下，与 <see cref="CanvasMetrics"/> 的画布口径一致）：
        /// 宽 = <c>width ÷ z</c>、高 = <c>height ÷ z</c>，居中。
        /// 输入宽高 ≤ 0 时返回零矩形；z 先经 <see cref="ClampZoom"/>。
        /// </summary>
        public static CropRect CropZoomRect(float zoom, int width, int height)
        {
            if (width <= 0 || height <= 0)
                return new CropRect(0f, 0f, 0f, 0f);

            float z = ClampZoom(zoom);
            float cropWidth = width / z;
            float cropHeight = height / z;
            return new CropRect(
                (width - cropWidth) * 0.5f,
                (height - cropHeight) * 0.5f,
                cropWidth,
                cropHeight);
        }

        /// <summary>
        /// **目标画布尺寸**：把一块实际渲染目标（屏幕 / RT 宽高）按放大倍数整数除出画布。
        ///
        /// 取法固定为「目标宽高 ÷ 倍数」（向下取整、至少 2），不要求目标被倍数整除——
        /// 上采样按同一倍数整数放大时，屏幕块中心与画布像素中心是同一个点。
        /// 余数（<see cref="CanvasMetrics.ResidualX"/> / <see cref="CanvasMetrics.ResidualY"/>）
        /// 是整除不掉、会落在右/下一条边上的目标像素数，供装配器打日志。
        /// </summary>
        public static CanvasMetrics TargetCanvas(int targetWidth, int targetHeight, int pixelScale)
        {
            int scale = Math.Max(1, pixelScale);
            int sourceWidth = Math.Max(2, targetWidth);
            int sourceHeight = Math.Max(2, targetHeight);
            int exactWidth = sourceWidth / scale * scale;
            int exactHeight = sourceHeight / scale * scale;

            return new CanvasMetrics(
                width: Math.Max(2, sourceWidth / scale),
                height: Math.Max(2, sourceHeight / scale),
                scale: scale,
                sourceWidth: sourceWidth,
                sourceHeight: sourceHeight,
                residualX: sourceWidth - exactWidth,
                residualY: sourceHeight - exactHeight);
        }

        /// <summary>可见米数 → 正交尺寸（纵向可见高度的一半）。</summary>
        public static float OrthographicSizeForVisibleMeters(float visibleMeters)
        {
            return visibleMeters * 0.5f;
        }

        /// <summary>正交尺寸 → 可见米数（纵向可见高度）。</summary>
        public static float VisibleMetersForOrthographicSize(float orthographicSize)
        {
            return orthographicSize * 2f;
        }
    }

    /// <summary>中央裁切矩形（像素坐标；<see cref="PixelScaleContract.CropZoomRect"/> 的结果）。</summary>
    public readonly struct CropRect
    {
        /// <summary>左边界（源图像素）。</summary>
        public readonly float X;

        /// <summary>下边界（源图像素）。</summary>
        public readonly float Y;

        /// <summary>裁切宽（源图像素）。</summary>
        public readonly float Width;

        /// <summary>裁切高（源图像素）。</summary>
        public readonly float Height;

        public CropRect(float x, float y, float width, float height)
        {
            X = x;
            Y = y;
            Width = width;
            Height = height;
        }
    }

    /// <summary>
    /// <see cref="PixelScaleContract.TargetCanvas"/> 的结果：画布宽高、实际采用的档位、
    /// 夹到最小 2 之后的目标宽高，以及右/下边上整除不掉的残余像素数。
    /// </summary>
    public readonly struct CanvasMetrics
    {
        /// <summary>画布宽（艺术像素）。</summary>
        public readonly int Width;

        /// <summary>画布高（艺术像素）。</summary>
        public readonly int Height;

        /// <summary>实际参与整除的档位（<c>Max(1, pixelScale)</c>）。</summary>
        public readonly int Scale;

        /// <summary>参与换算的目标宽（已夹到至少 2）。</summary>
        public readonly int SourceWidth;

        /// <summary>参与换算的目标高（已夹到至少 2）。</summary>
        public readonly int SourceHeight;

        /// <summary>目标宽整除档位后的余数（0 = 横向严格整数映射）。</summary>
        public readonly int ResidualX;

        /// <summary>目标高整除档位后的余数（0 = 纵向严格整数映射）。</summary>
        public readonly int ResidualY;

        /// <summary>目标宽高都能被档位整除（残余像素为 0）。</summary>
        public bool IsExact { get { return ResidualX == 0 && ResidualY == 0; } }

        public CanvasMetrics(int width, int height, int scale,
            int sourceWidth, int sourceHeight, int residualX, int residualY)
        {
            Width = width;
            Height = height;
            Scale = scale;
            SourceWidth = sourceWidth;
            SourceHeight = sourceHeight;
            ResidualX = residualX;
            ResidualY = residualY;
        }
    }
}
