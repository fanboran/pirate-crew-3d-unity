using UnityEngine;

namespace CheckersBrawl.UI
{
    /// <summary>
    /// 一档画布尺寸（画布格）。画布尺寸 = 屏幕分辨率 ÷ 显示倍数，与画布的恒定像素密度缩放同一算式；
    /// 这里只登记要验证的几档，不另立取整规则。
    ///
    /// <see cref="Strict"/> = 布局档：全部件互不相交、不出画布。false = 降级档：玩家调高显示倍数时已被告知
    /// 可读性会下降，只要求可点件够得着（不出画布、可点件之间不相交），指示件相叠不报警。
    /// </summary>
    public readonly struct CanvasTier
    {
        /// <summary>画布宽（格）。</summary>
        public readonly int Width;

        /// <summary>画布高（格）。</summary>
        public readonly int Height;

        /// <summary>是否布局档（false = 降级档）。</summary>
        public readonly bool Strict;

        public CanvasTier(int width, int height, bool strict)
        {
            Width = width;
            Height = height;
            Strict = strict;
        }

        /// <summary>「宽×高」，日志用。</summary>
        public string Name => Width + "×" + Height;

        /// <summary>屏幕分辨率 ÷ 显示倍数 = 画布档。</summary>
        public static CanvasTier FromScreen(int screenWidth, int screenHeight, int scale)
        {
            return new CanvasTier(screenWidth / scale, screenHeight / scale, strict: true);
        }

        public override string ToString()
        {
            return Name + (Strict ? string.Empty : "（降级档）");
        }
    }

    /// <summary>要验证的画布档：设计高 1080p 的 2×，加三档矮画布。</summary>
    public static class CanvasTiers
    {
        /// <summary>设计档：1080p 的 2×（线框与烘焙预览的画布）。</summary>
        public static readonly CanvasTier Reference = new CanvasTier(960, 540, strict: true);

        /// <summary>1366×768 的 2×（默认档，未经可读性警告）。</summary>
        public static readonly CanvasTier Laptop1366 = new CanvasTier(683, 384, strict: true);

        /// <summary>1080p 的 3×。</summary>
        public static readonly CanvasTier Scale3x = new CanvasTier(640, 360, strict: true);

        /// <summary>1080p 的 4×——最矮的一档，降级档。</summary>
        public static readonly CanvasTier Scale4x = new CanvasTier(480, 270, strict: false);

        /// <summary>全部档（自高到矮）。</summary>
        public static readonly CanvasTier[] All = { Reference, Laptop1366, Scale3x, Scale4x };

        /// <summary>最矮的一档：居中弹窗按它验「装得下」。</summary>
        public static CanvasTier Shortest => Scale4x;
    }
}
