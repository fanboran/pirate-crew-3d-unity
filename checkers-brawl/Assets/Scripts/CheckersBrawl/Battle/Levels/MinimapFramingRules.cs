using UnityEngine;

namespace CheckersBrawl.Battle.Levels
{
    /// <summary>
    /// 战斗小地图的**固定比例取景规则**（纯 C#，无头可测）。
    ///
    /// 【口径】小地图底图 = 一台正上方正交相机实时渲染关卡陈设（不烘焙 PNG、不读高度场）。
    /// 世界 → 纹理按**固定比例** <see cref="PixelsPerMeter"/> 换算，面板尺寸随本关竞技场
    /// 大小自动伸缩：内容纹素 = ceil(跨度 × 比例)，窗体 = 内容 + 边框（左右 6、上 17、下 7）。
    ///
    /// 【为什么固定比例】不同关卡同一米数在图上长度一致，玩家能把「这张图多大」读成
    /// 「场地多大」；旧做法按窗体铺满，L2 与 L3 的实际比例相差近一倍。
    ///
    /// 【超限兜底】未来出现超大关卡时，比例按内容上限回退（只在超限时发生），
    /// 保证窗体不越过顶部队血条的内缘。
    ///
    /// 【坐标方向】屏幕上方 = 远处（-Z）、右侧 = +X；取景中心 = 竞技场几何中心，
    /// 四边各留 <see cref="ArenaMarginMeters"/> 米，避免岸线/围栏贴图缘。
    /// </summary>
    public static class MinimapFramingRules
    {
        /// <summary>固定世界→图比例（画布像素/米）。</summary>
        public const float PixelsPerMeter = 1.75f;

        /// <summary>竞技场四边留白（米）。</summary>
        public const float ArenaMarginMeters = 1f;

        /// <summary>窗体左右边框（画布像素；与 AseLayout.WindowBorder 同源）。</summary>
        public const float BorderHorizontal = 6f;

        /// <summary>窗体顶部标题带高（画布像素；12 号标题的实际内容顶 = 23，不是 17）。</summary>
        public const float BorderTop = 23f;

        /// <summary>窗体底部内缩（画布像素；6 + 1 取偶）。</summary>
        public const float BorderBottom = 7f;

        /// <summary>内容纹素上限（宽）：超过时按比例回退。
        /// 146 + 左右边框 12 = 面板 158，半宽 79 &lt; 队血条内缘 80，不会压到顶部队血条。</summary>
        public const int MaxContentWidth = 146;

        /// <summary>内容纹素上限（高）：超过时按比例回退。</summary>
        public const int MaxContentHeight = 140;

        /// <summary>旧窗体高（102）：战斗 HUD 的回合徽章/提示盘按它定位，运行时只向下让位。</summary>
        public const float LegacyPanelHeight = 102f;

        /// <summary>一关小地图的完整取景与窗体尺寸。</summary>
        public readonly struct Layout
        {
            /// <summary>底图纹理宽（纹素）。</summary>
            public readonly int ContentWidth;

            /// <summary>底图纹理高（纹素）。</summary>
            public readonly int ContentHeight;

            /// <summary>窗体宽（画布像素）。</summary>
            public readonly float PanelWidth;

            /// <summary>窗体高（画布像素）。</summary>
            public readonly float PanelHeight;

            /// <summary>世界 XZ → 图归一化映射（相机取景与单位点位共用）。</summary>
            public readonly TopViewMapping Mapping;

            /// <summary>实际采用的比例（超限回退后可能小于 <see cref="PixelsPerMeter"/>）。</summary>
            public readonly float Scale;

            public Layout(int contentWidth, int contentHeight, float panelWidth, float panelHeight,
                TopViewMapping mapping, float scale)
            {
                ContentWidth = contentWidth;
                ContentHeight = contentHeight;
                PanelWidth = panelWidth;
                PanelHeight = panelHeight;
                Mapping = mapping;
                Scale = scale;
            }

            /// <summary>回合徽章/提示盘需要下移的像素（面板不高于旧窗体时为 0）。</summary>
            public float TopBandShift => Mathf.Max(0f, PanelHeight - LegacyPanelHeight);
        }

        /// <summary>
        /// 按竞技场跨度（米）算本关小地图布局。跨度非正按 1 米兜底（坏数据不除零）。
        /// </summary>
        public static Layout ForArena(float spanX, float spanZ)
        {
            spanX = Mathf.Max(1f, spanX);
            spanZ = Mathf.Max(1f, spanZ);

            float contentSpanX = spanX + ArenaMarginMeters * 2f;
            float contentSpanZ = spanZ + ArenaMarginMeters * 2f;

            // 固定比例优先；只有内容超过上限时才回退（当前四关都不会触发）。
            float scale = PixelsPerMeter;
            scale = Mathf.Min(scale, MaxContentWidth / contentSpanX);
            scale = Mathf.Min(scale, MaxContentHeight / contentSpanZ);
            scale = Mathf.Max(0.1f, scale);

            int contentWidth = Mathf.Max(1, Mathf.CeilToInt(contentSpanX * scale));
            int contentHeight = Mathf.Max(1, Mathf.CeilToInt(contentSpanZ * scale));

            float panelWidth = contentWidth + BorderHorizontal * 2f;
            float panelHeight = contentHeight + BorderTop + BorderBottom;

            // 纹理长宽比 = 实际纹素比，相机取景与点位映射共用这一份数学。
            TopViewMapping mapping = TopViewMapping.ForContent(
                spanX * 0.5f, spanZ * 0.5f, contentSpanX, contentSpanZ,
                (float)contentWidth / contentHeight);

            return new Layout(contentWidth, contentHeight, panelWidth, panelHeight, mapping, scale);
        }
    }
}
