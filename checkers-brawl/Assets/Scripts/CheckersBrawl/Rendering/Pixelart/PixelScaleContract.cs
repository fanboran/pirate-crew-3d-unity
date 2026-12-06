using System;
using CheckersBrawl.Core;
using UnityEngine;

namespace CheckersBrawl.Rendering.Pixelart
{
    /// <summary>
    /// **像素画面与裁切放大**的纯函数契约（只依赖 <see cref="System.Math"/>，不碰
    /// <c>GameObject</c> / <c>Camera</c> / 任何 UnityEngine 原生 API——无头验证台可直接跑）。
    ///
    /// 【唯一像素画面】全项目只有一种像素颗粒：每艺术像素恒为 <see cref="ArtPixelMeters"/> = 1/36 米。
    /// 艺术画布 = 屏幕尺寸 ÷ 显示倍数（<see cref="TargetCanvas"/>）：默认 2× 下参考输出 1920×1080
    /// → 画布 960×540、可见 15 米高；玩家可在设置里选 3× / 4×（1080p → 640×360 / 480×270，
    /// 可见 10 / 7.5 米）。档位不随屏幕高度自动升档——颗粒不变，变的只是同屏看多少。
    ///
    /// 【放大 = 管线内裁切放大，不重新渲染】<see cref="CropZoomRect"/> 给整张画面正中央
    /// 的 1/z 子矩形（出图口径戳与纯函数测试用）；实际缩放由 PostLineSharpUpscale 按同一个 z
    /// 在管线内采样。裁切倍数 z 是连续浮点数，运行时与出图实际都钳在 [1, <see cref="MaxZoom"/>]。
    ///
    /// 【运行时滚轮缩放】玩家缩放 = 同一套裁切放大的连续倍数，域 [1, <see cref="MaxZoom"/>]：
    /// <see cref="ZoomTowards"/> 指数平滑逼近目标，<see cref="ZoomToView"/> /
    /// <see cref="ViewToZoomed"/> 互逆，供拾取与悬停把屏幕坐标换算回未缩放的视图坐标。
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

        /// <summary>默认显示倍数：参考画布相对屏幕的比例（1920×1080 → 960×540）。出厂值真源在
        /// <see cref="PixelScaleState.Default"/>（本程序集引 Core）；可选档位在 PixelScaleStore。</summary>
        public const int PixelScaleDefault = PixelScaleState.Default;

        /// <summary>裁切放大倍数的下限。</summary>
        public const float CropZoomMin = 1f;

        /// <summary>裁切矩形纯函数的倍数上限（<see cref="CropZoomRect"/> / <see cref="ZoomForVisibleMeters"/>
        /// 自用；出图与运行时缩放实际都钳在 <see cref="MaxZoom"/>）。</summary>
        public const float CropZoomMax = 8f;

        /// <summary>运行时滚轮缩放的上限：4 = 画面裁到中央 1/4 边长（1 = 基准整张画面）。</summary>
        public const float MaxZoom = 4f;

        /// <summary>滚轮每一格的缩放倍数（目标值乘它；向上滚放大）。</summary>
        public const float ZoomStep = 1.1f;

        /// <summary>缩放指数平滑的时间常数（秒）：约 0.08 s 追上目标。</summary>
        public const float ZoomSmoothingSeconds = 0.08f;

        /// <summary>
        /// 「艺术画布高 → 可见米数」：<c>画布高 × ArtPixelMeters</c>。
        /// 1080p：2×（画布 540）→ 15 米，3×（360）→ 10 米，4×（270）→ 7.5 米。
        /// </summary>
        public static float VisibleMetersForCanvas(int canvasHeight)
        {
            return Math.Max(0, canvasHeight) * ArtPixelMeters;
        }

        /// <summary>
        /// 「想要看多少米高 → 裁切放大倍数 z」：<c>z = 15 ÷ 米数</c>，钳在
        /// [<see cref="CropZoomMin"/>, <see cref="CropZoomMax"/>]。基准 15 米是默认 2× 档的整张画面——
        /// 3× / 4× 档整张画面本来就只有 10 / 7.5 米，本函数不替它们换算。
        /// 米数 ≥ 15（或非正）→ 1（整张画面，已经是最广）。
        /// </summary>
        public static float ZoomForVisibleMeters(float visibleMeters)
        {
            if (!(visibleMeters > 0f) || visibleMeters >= ReferenceVisibleMeters)
                return CropZoomMin;
            return ClampCropZoom(ReferenceVisibleMeters / visibleMeters);
        }

        /// <summary>把裁切矩形的倍数钳进纯函数域 [1, 8]（NaN/无穷按下限）；
        /// 出图与运行时缩放另经 <see cref="ClampZoom"/> 钳到 <see cref="MaxZoom"/>。</summary>
        public static float ClampCropZoom(float zoom)
        {
            if (!(zoom > 0f) || float.IsInfinity(zoom) || float.IsNaN(zoom))
                return CropZoomMin;
            return Math.Min(Math.Max(zoom, CropZoomMin), CropZoomMax);
        }

        /// <summary>把运行时滚轮缩放钳进契约域 [1, <see cref="MaxZoom"/>]（NaN/无穷按下限）。</summary>
        public static float ClampZoom(float zoom)
        {
            if (!(zoom > 0f) || float.IsInfinity(zoom) || float.IsNaN(zoom))
                return CropZoomMin;
            return Math.Min(Math.Max(zoom, CropZoomMin), MaxZoom);
        }

        /// <summary>
        /// 缩放指数平滑一步：<c>target + (current − target)·e^(−dt / 时间常数)</c>。
        /// dt ≤ 0 返回 current；current/target 都先经 <see cref="ClampZoom"/>。
        /// </summary>
        public static float ZoomTowards(float current, float target, float deltaTime)
        {
            if (deltaTime <= 0f)
                return ClampZoom(current);

            float to = ClampZoom(target);
            float from = ClampZoom(current);
            return (float)(to + (from - to) * Math.Exp(-deltaTime / ZoomSmoothingSeconds));
        }

        /// <summary>
        /// 缩放后的画面坐标 → 未缩放的视图坐标：<c>center + (point − center) ÷ z</c>。
        /// 与 <see cref="ViewToZoomed"/> 互逆（z = 1 恒等）。
        /// </summary>
        public static Vector2 ZoomToView(Vector2 zoomedScreenPoint, Vector2 screenCenter, float zoom)
        {
            float z = ClampZoom(zoom);
            return screenCenter + (zoomedScreenPoint - screenCenter) / z;
        }

        /// <summary>未缩放的视图坐标 → 缩放后的画面坐标（<see cref="ZoomToView"/> 的逆）。</summary>
        public static Vector2 ViewToZoomed(Vector2 viewPoint, Vector2 screenCenter, float zoom)
        {
            float z = ClampZoom(zoom);
            return screenCenter + (viewPoint - screenCenter) * z;
        }

        /// <summary>
        /// 中央裁切矩形（源图像素坐标，原点左下，与 <see cref="CanvasMetrics"/> 的画布口径一致）：
        /// 宽 = <c>width ÷ z</c>、高 = <c>height ÷ z</c>，居中。
        /// 输入宽高 ≤ 0 时返回零矩形；z 先经 <see cref="ClampCropZoom"/>。
        /// </summary>
        public static CropRect CropZoomRect(float zoom, int width, int height)
        {
            if (width <= 0 || height <= 0)
                return new CropRect(0f, 0f, 0f, 0f);

            float z = ClampCropZoom(zoom);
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
