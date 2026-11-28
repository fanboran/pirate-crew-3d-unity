using System;

namespace PirateCrew.Rendering.Pixelart
{
    /// <summary>
    /// **像素档与尺寸换算**的纯函数契约（只依赖 <see cref="System.Math"/>，不碰
    /// <c>GameObject</c> / <c>Camera</c> / 任何 UnityEngine 原生 API——无头验证台可直接跑）。
    ///
    /// 【为什么单独一层】画布尺寸、1 画布像素的世界尺寸、正交取景与可见米数的互推、档位步进
    /// 这几条换算同时被相机装配器（<see cref="PixelartCameraRig"/>）与屏后描边链
    /// （<c>PostLineRendererFeature</c> 的兜底路径）消费。算式只写在这里一份：两侧只负责
    /// **取输入**（屏幕 / 当前相机目标尺寸）与**写全局**，改口径不会一处改一处忘。
    ///
    /// 【口径】「档位」= 一个艺术画布像素占几个屏幕（或渲染目标）像素，整数、锁死；
    /// 「可见米数」是美术锚，1 画布像素的世界尺寸 = 可见米数 × 档位 ÷
    /// <see cref="ReferenceScreenHeight"/>（<see cref="WorldPerPixelFor"/>，全仓唯一换算式）。
    /// </summary>
    public static class PixelScaleContract
    {
        /// <summary>像素档位下限（1:2）。</summary>
        public const int PixelScaleMin = 2;

        /// <summary>像素档位上限（1:5）。</summary>
        public const int PixelScaleMax = 5;

        /// <summary>默认档位（1:2）。</summary>
        public const int PixelScaleDefault = 2;

        /// <summary>「可见米数 → 每画布像素世界尺寸」换算的参考屏幕高（1080p 口径）。</summary>
        public const int ReferenceScreenHeight = 1080;

        /// <summary>
        /// 把任意档位夹进契约域 [<see cref="PixelScaleMin"/>, <see cref="PixelScaleMax"/>]。
        /// 运行期真值（设置页 / 滚轮）进装配器之前过这一道，域外值不会被拿去算画布。
        /// </summary>
        public static int ClampPixelScale(int pixelScale)
        {
            return Math.Min(Math.Max(pixelScale, PixelScaleMin), PixelScaleMax);
        }

        /// <summary>
        /// 档位步进：当前档 ±1，端点同向再步进返回原值；<paramref name="direction"/> = 0 原样返回。
        /// 步进**只挪一格再夹取**，不会把域外输入先拽回域内（与滚轮输入的实际语义一致）。
        /// </summary>
        public static int StepPixelScale(int current, int direction)
        {
            if (direction > 0)
                return Math.Min(current + 1, PixelScaleMax);
            if (direction < 0)
                return Math.Max(current - 1, PixelScaleMin);
            return current;
        }

        /// <summary>
        /// 「可见多少米高 → 1 画布像素多少米」：<c>可见米数 × 档位 ÷ 1080</c>。
        /// 算式里内嵌档位，于是「可见世界高 = 画布高 × 本值」在屏高恒定时与档位无关
        /// （换档取景不动、只变颗粒粗细）。档位 ≤ 0 按 1 算，不产出 0 / 负值。
        /// </summary>
        public static float WorldPerPixelFor(float visibleMeters, int pixelScale)
        {
            return visibleMeters * Math.Max(1, pixelScale) / ReferenceScreenHeight;
        }

        /// <summary>
        /// 「画布高 + 正交尺寸 → 1 画布像素多少米」：<c>2 × 正交尺寸 ÷ 画布高</c>。
        /// 画布高 ≤ 0 或未取景时返回 0（调用方据此跳过下发，避免除零/无穷）。
        /// </summary>
        public static float WorldPerPixelForCanvas(int canvasHeight, float orthographicSize)
        {
            if (canvasHeight <= 0)
                return 0f;
            return orthographicSize * 2f / canvasHeight;
        }

        /// <summary>「画布高 + 1 画布像素世界尺寸 → 正交尺寸」：<c>画布高 × 每像素米数 × 0.5</c>。</summary>
        public static float OrthographicSizeForCanvas(int canvasHeight, float worldPerPixel)
        {
            return canvasHeight * worldPerPixel * 0.5f;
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

        /// <summary>
        /// **目标画布尺寸**：把一块实际渲染目标（屏幕 / RT 宽高）按档位整数除出画布。
        ///
        /// 取法固定为「目标宽高 ÷ 档位」（向下取整、至少 2），不要求目标被档位整除——
        /// 上采样按同一档位整数放大时，屏幕块中心与画布像素中心是同一个点。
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
