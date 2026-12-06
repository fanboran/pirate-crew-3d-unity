using System;

namespace CheckersBrawl.UI
{
    /// <summary>
    /// 设置卡的**纵向落位规则**（纯函数，无头可测）。
    ///
    /// 【规则】卡装得下（画布比卡至少高出两侧边距）→ 偏移 0，居中；余量不足或装不下 → 整体上顶，
    /// 卡底钉在「画布底 + 边距」上。两段之间连续，不会跳。
    ///
    /// 【为什么要上顶】像素比例调到 3× / 4× 后画布只剩 640×360 / 480×270，设置卡（434 高）装不下。
    /// 居中摆放是上下各裁一半：底部的「恢复默认 / 返回」整个落在画布外，玩家找不回关面板的入口；
    /// 上顶之后出画布的是顶部标题带与最上面几行，底部按钮始终够得着。
    /// </summary>
    public static class SettingsCardRules
    {
        /// <summary>卡底与画布底的边距（画布格）。</summary>
        public const float BottomMargin = 6f;

        /// <summary>
        /// 卡中心相对画布中心的纵向偏移（画布格，取整）。
        /// <paramref name="cardHeight"/> / <paramref name="viewportHeight"/> = 卡高 / 画布高（画布格）。
        /// </summary>
        public static float VerticalOffset(float cardHeight, float viewportHeight)
        {
            // slack = 画布比卡高出多少（负数 = 装不下）。
            float slack = viewportHeight - cardHeight;
            if (slack >= 2f * BottomMargin)
                return 0f;

            return (float)Math.Max(0d, Math.Round(BottomMargin - slack * 0.5d));
        }
    }
}
