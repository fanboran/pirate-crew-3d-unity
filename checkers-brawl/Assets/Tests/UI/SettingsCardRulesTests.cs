using NUnit.Framework;
using CheckersBrawl.UI;

namespace CheckersBrawl.Tests.UI
{
    /// <summary>
    /// <see cref="SettingsCardRules"/>（设置卡纵向落位）的契约测试：
    /// 装得下就居中；装不下时卡底钉在画布底附近，且两段之间连续。
    /// </summary>
    public sealed class SettingsCardRulesTests
    {
        /// <summary>设置卡高（画布格），与 UiScreenBuilder 的卡高同值。</summary>
        const float CardHeight = 434f;

        /// <summary>给定偏移下，卡底到画布底的距离。</summary>
        static float BottomMargin(float offsetY, float viewportHeight)
        {
            return offsetY + (viewportHeight - CardHeight) * 0.5f;
        }

        [Test]
        public void Fits_StaysCentered()
        {
            Assert.AreEqual(0f, SettingsCardRules.VerticalOffset(CardHeight, 540f), "1080p·2×（画布 540 高）居中");
            Assert.AreEqual(0f, SettingsCardRules.VerticalOffset(CardHeight, 450f), "画布 450：两侧各余 8，仍居中");
            Assert.AreEqual(0f, SettingsCardRules.VerticalOffset(CardHeight, CardHeight + 2f * SettingsCardRules.BottomMargin),
                "余量恰好等于两侧边距：居中");
        }

        [Test]
        public void TooTall_PinsBottomNearCanvasEdge()
        {
            // 1080p：3× 画布 360 高、4× 画布 270 高——卡都装不下，上顶后底部按钮仍在画布内。
            foreach (float viewportHeight in new[] { 360f, 270f, 180f })
            {
                float offsetY = SettingsCardRules.VerticalOffset(CardHeight, viewportHeight);
                Assert.Greater(offsetY, 0f, "画布 {0} 高时装不下卡，应上顶", viewportHeight);
                Assert.AreEqual(SettingsCardRules.BottomMargin, BottomMargin(offsetY, viewportHeight), 0.51f,
                    "画布 {0} 高：卡底应钉在画布底 + 边距", viewportHeight);
            }
        }

        [Test]
        public void Threshold_IsContinuous()
        {
            // 从「刚好装下」走到「差 4 格」：偏移逐格不降、每步至多 1 格（卡不会跳）。
            float previous = SettingsCardRules.VerticalOffset(CardHeight, CardHeight + 2f * SettingsCardRules.BottomMargin + 4f);
            Assert.AreEqual(0f, previous);
            for (float viewportHeight = CardHeight + 2f * SettingsCardRules.BottomMargin + 3f;
                 viewportHeight >= CardHeight; viewportHeight -= 1f)
            {
                float offset = SettingsCardRules.VerticalOffset(CardHeight, viewportHeight);
                Assert.LessOrEqual(previous, offset, "画布变矮时偏移不应回落（画布 {0}）", viewportHeight);
                Assert.LessOrEqual(offset - previous, 1f, "画布 {0}：单步偏移变化至多 1 格", viewportHeight);
                previous = offset;
            }
        }
    }
}
