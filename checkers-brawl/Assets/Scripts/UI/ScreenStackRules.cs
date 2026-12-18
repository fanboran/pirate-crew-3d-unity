using System;
using UnityEngine;
using CheckersBrawl.UI.Skin;

namespace CheckersBrawl.UI
{
    /// <summary>有整屏纵排栈的界面（<see cref="ScreenStacks"/> 里对应的表）。</summary>
    public enum ScreenStackId
    {
        /// <summary>选关屏。</summary>
        LevelSelect = 0,

        /// <summary>单位管理屏。</summary>
        CrewManagement = 1,

        /// <summary>主菜单的调试场景清单窗（栈根 = 清单窗根，不是画布）。</summary>
        DebugScenes = 2,
    }

    /// <summary>
    /// 整屏纵排栈的落位规则（纯函数，无头可测）：画布多高，各块落在哪。
    ///
    /// 【规则】一条栈自然铺开的高度 = 各块自然高 + 各间距，间距与自然落点以设计高
    /// （<see cref="DesignHeight"/>）为准。画布高 <see cref="Solve(ScreenStack, int)"/> 之后只有三种情形，
    /// 按先后次序各让一步，彼此连续、不跳：
    ///   ① 装得下且有余 → 选关页整组居中，其它页面余量平分到弹性块上下两侧；
    ///   ② 装不下 → **间距先让**：每条间距按各自「自然值 − 下限」的可收紧量等比收紧；
    ///   ③ 间距到底仍不够 → **弹性块收缩**（列表窗变矮，内容滚动），收缩到下限后**整栈贴底**：
    ///      底边距保持下限，顶部被顶出画布 <see cref="Solved.Overflow"/> 格——底部的按钮行永远够得着。
    ///
    /// 【为什么间距先让】列表窗是屏上的主体，间距是留白。画布矮了先把留白收紧，列表保住行数；
    /// 留白收到头才动列表（各档露出几行由契约测试断言）。
    ///
    /// 【单位】画布格，全部取整——落点落整格是像素纪律。
    /// </summary>
    public static class ScreenStackRules
    {
        /// <summary>设计画布：线框与烘焙预览所用的尺寸（1080p 的 2× 档）。</summary>
        public const int DesignWidth = 960;
        public const int DesignHeight = 540;

        /// <summary>画布上下边距的下限。</summary>
        public const int EdgeCompact = 12;

        /// <summary>块间距的常用下限。</summary>
        public const int GapCompact = 6;

        /// <summary>12 号标题窗体的内容顶（标题行高 16 + 上边距 5 + 下余 2）——与
        /// <c>UiKit.WindowContentTopOf</c> 对 12 号标题量出的值同源，这里取纯常量供无头断言。</summary>
        public const float TitledWindowContentTop = 23f;

        /// <summary>列表行高（与选关 / 单位管理 / 调试清单的行同值）。</summary>
        public const float ListRowHeight = 16f;

        /// <summary>列表行缝（<c>UiScrollList</c> 的行容器缝）。</summary>
        public const int ListRowGap = 1;

        /// <summary>弹性列表窗收缩到只剩这么多行就不再收。</summary>
        public const int ListMinRows = 3;

        /// <summary>带标题列表窗的不变部分：窗体内容顶 23 + 窗体下边 6 + 视图上边 4 + 视图下边 3。</summary>
        public const int TitledListChrome = 36;

        /// <summary>列表窗收缩下限 = 窗体不变部分 + <paramref name="rows"/> 行。</summary>
        public static int ListMinPanelHeight(int rows = ListMinRows)
        {
            return TitledListChrome + rows * (int)ListRowHeight + (rows - 1) * ListRowGap;
        }

        /// <summary>列表窗 <paramref name="panelHeight"/> 高时完整露出的行数。</summary>
        public static int ListRowsVisible(int panelHeight)
        {
            int inner = panelHeight - TitledListChrome;
            if (inner < (int)ListRowHeight)
                return 0;

            return (inner + ListRowGap) / ((int)ListRowHeight + ListRowGap);
        }

        /// <summary>
        /// 文字块折行后的块高：一行取声明高；多出的行每行加一格行高。
        /// 文字盒被画布夹窄后会折成多行，块必须跟着长高才不压到下一块。
        /// </summary>
        public static int WrappedHeight(int declaredHeight, float preferredHeight, float lineHeight)
        {
            if (lineHeight <= 0f || preferredHeight <= 0f)
                return declaredHeight;

            int lines = Math.Max(1, Mathf.RoundToInt(preferredHeight / lineHeight));
            return declaredHeight + (lines - 1) * Mathf.CeilToInt(lineHeight);
        }

        /// <summary>主菜单窗高 = 窗体内容顶 + 按钮行 24 × 行数 + 行缝 ×（行数 − 1）+ 窗体下边。</summary>
        public static float MainMenuWindowHeight(int buttonCount, float contentTop)
        {
            return contentTop + UiSkin.Px.Button * buttonCount + UiScreenBuilder.MainMenuButtonGap * (buttonCount - 1)
                + AseLayout.WindowBorder;
        }

        /// <summary>带标题窗体卡的高 = 窗体内容顶 + 卡内流高 + 窗体下边（卡高随内容走，内容在流里）。</summary>
        public static float TitledCardHeight(float flowHeight)
        {
            return TitledWindowContentTop + flowHeight + AseLayout.WindowBorder;
        }

        /// <summary>一次求解的结果（画布坐标：原点 = 画布左下）。</summary>
        public readonly struct Solved
        {
            /// <summary>画布高。</summary>
            public readonly int ViewportHeight;

            /// <summary>整栈贴底时顶部被顶出画布的格数；0 = 整栈在画布内。</summary>
            public readonly int Overflow;

            /// <summary>各块顶边距画布顶的格数（下标同声明顺序）。</summary>
            public readonly int[] Tops;

            /// <summary>各块落位后的高。</summary>
            public readonly int[] Heights;

            public Solved(int viewportHeight, int overflow, int[] tops, int[] heights)
            {
                ViewportHeight = viewportHeight;
                Overflow = overflow;
                Tops = tops;
                Heights = heights;
            }

            /// <summary>块 <paramref name="index"/> 的底边距画布底的格数。</summary>
            public int Bottom(int index)
            {
                return ViewportHeight - Tops[index] - Heights[index];
            }
        }

        /// <summary>求解并分配结果（测试与一次性调用用；逐帧路径用不分配的重载）。</summary>
        public static Solved Solve(ScreenStack stack, int viewportHeight)
        {
            int count = stack.Blocks.Count;
            var heights = new int[count];
            for (int i = 0; i < count; i++)
                heights[i] = stack.Blocks[i].Height;

            var tops = new int[count];
            var gaps = new int[count + 1];
            int overflow = Solve(stack, viewportHeight, heights, tops, gaps);
            return new Solved(viewportHeight, overflow, tops, heights);
        }

        /// <summary>
        /// 求解落位（不分配）。<paramref name="heights"/> 进 = 各块当前自然高（折行的文字块传折行后的高），
        /// 出 = 落位后的高（弹性块可能被收缩）；<paramref name="tops"/> 出 = 各块顶边距画布顶；
        /// <paramref name="gaps"/> 出 = 落位后的各条间距（下标 0 = 顶边距，末位 = 底边距）。
        /// 返回顶部被顶出画布的格数（0 = 整栈在画布内）。
        /// </summary>
        public static int Solve(ScreenStack stack, int viewportHeight, int[] heights, int[] tops, int[] gaps)
        {
            int count = stack.Blocks.Count;
            for (int i = 0; i < count; i++)
                heights[i] = Math.Max(0, heights[i]);

            for (int i = 0; i < count; i++)
                gaps[i] = stack.Blocks[i].Gap;
            gaps[count] = stack.BottomGap;

            int used = gaps[count];
            for (int i = 0; i < count; i++)
                used += heights[i] + gaps[i];

            int delta = viewportHeight - used;
            int overflow = 0;
            if (delta >= 0)
            {
                // 选关信息与操作保持为一组，空白空间留给画布上下边缘。
                bool centered = stack.FlexIndex < 0 || ReferenceEquals(stack, ScreenStacks.LevelSelect);
                int above = centered ? 0 : stack.FlexIndex;
                int below = centered ? count : stack.FlexIndex + 1;
                gaps[above] += delta / 2;
                gaps[below] += delta - delta / 2;
            }
            else
            {
                int deficit = -delta;

                // ① 间距按各自可收紧量等比收紧
                long slackTotal = 0;
                for (int i = 0; i <= count; i++)
                    slackTotal += gaps[i] - CompactGap(stack, i);

                if (slackTotal > 0)
                {
                    int take = (int)Math.Min(deficit, slackTotal);

                    // 自上而下按累计可收紧量取整分配：每块上方的累计收紧量随画布变矮只增不减、
                    // 每步至多 1 格——块只上移，不会在某个高度回跳。
                    long cumulative = 0;
                    int previousCut = 0;
                    for (int i = 0; i <= count; i++)
                    {
                        cumulative += gaps[i] - CompactGap(stack, i);
                        int cut = (int)(cumulative * take / slackTotal);
                        gaps[i] -= cut - previousCut;
                        previousCut = cut;
                    }

                    deficit -= take;
                }

                // ② 弹性块收缩
                int flex = stack.FlexIndex;
                if (flex >= 0 && deficit > 0)
                {
                    int cut = Math.Min(deficit, Math.Max(0, heights[flex] - stack.Blocks[flex].MinHeight));
                    heights[flex] -= cut;
                    deficit -= cut;
                }

                // ③ 贴底：底边距保持下限，顶部被顶出画布
                overflow = deficit;
                gaps[0] -= overflow;
            }

            int cursor = 0;
            for (int i = 0; i < count; i++)
            {
                cursor += gaps[i];
                tops[i] = cursor;
                cursor += heights[i];
            }

            return overflow;
        }

        static int CompactGap(ScreenStack stack, int index)
        {
            return index < stack.Blocks.Count ? stack.Blocks[index].GapCompact : stack.BottomGapCompact;
        }
    }

    /// <summary>
    /// 各屏的纵排栈声明（数字只此一处）：烘焙期按它摆 540 的预览，运行期按它随画布重排。
    /// 自然值 = 设计高下各件的落点；下限 = 画布变矮时最多收紧到的值。
    /// </summary>
    public static class ScreenStacks
    {
        // Fusion Pixel 12 号的单行字形实高为 16 格，10 号底注也不能挤在 12 格内。
        public const int LevelSelectChapterHintHeight = 20;
        public const int LevelSelectFooterHintHeight = 16;

        /// <summary>选关屏：标题 / 页头 / 章节名 / 关卡列表（弹性）/ 出战提示 / 按钮行 / 状态行。</summary>
        public static ScreenStack LevelSelect { get; } = ScreenStack.Define(
            bottomGap: 12, bottomGapCompact: ScreenStackRules.EdgeCompact,
            ScreenStack.Block.Fixed("Title", 300, 15, 12, ScreenStackRules.EdgeCompact),
            ScreenStack.Block.Fixed("HeaderText", 334, 50, 16, 4),
            ScreenStack.Block.Fixed("ChapterNameText", 334, LevelSelectChapterHintHeight, 9, 2),
            ScreenStack.Block.Flex("LevelList", 334, ScreenStackRules.ListMinPanelHeight(6),
                ScreenStackRules.ListMinPanelHeight(), 8, 4),
            ScreenStack.Block.Fixed("FixedArenaHint", 567, LevelSelectFooterHintHeight, 10, 4),
            ScreenStack.Block.Fixed("BottomActions", 0, UiSkin.Px.Button, 8, 3),
            ScreenStack.Block.Fixed("StatusText", 567, LevelSelectFooterHintHeight, 4, 2));

        /// <summary>单位管理屏：标题 / 概况 / 名册（弹性）/ 状态行 / 按钮行。</summary>
        public static ScreenStack CrewManagement { get; } = ScreenStack.Define(
            bottomGap: 72, bottomGapCompact: ScreenStackRules.EdgeCompact,
            ScreenStack.Block.Fixed("Title", 300, 15, 44, ScreenStackRules.EdgeCompact),
            ScreenStack.Block.Fixed("SummaryText", 567, 15, 45, ScreenStackRules.GapCompact),
            ScreenStack.Block.Flex("CrewList", 334, 166, ScreenStackRules.ListMinPanelHeight(), 60,
                ScreenStackRules.GapCompact),
            ScreenStack.Block.Fixed("StatusText", 567, 12, 31, ScreenStackRules.GapCompact),
            ScreenStack.Block.Fixed("BottomActions", 0, UiSkin.Px.Button, 56, ScreenStackRules.GapCompact));

        /// <summary>主菜单调试场景清单窗：清单（弹性）/ 返回钮。</summary>
        public static ScreenStack DebugScenes { get; } = ScreenStack.Define(
            bottomGap: 30, bottomGapCompact: ScreenStackRules.EdgeCompact,
            ScreenStack.Block.Flex("DebugScenesListPanel", 334, 380, ScreenStackRules.ListMinPanelHeight(), 64,
                ScreenStackRules.EdgeCompact),
            ScreenStack.Block.Fixed("DebugScenesBackButton", 0, UiSkin.Px.Button, 42, ScreenStackRules.GapCompact));

        /// <summary>取某屏的栈声明。</summary>
        public static ScreenStack For(ScreenStackId id)
        {
            switch (id)
            {
                case ScreenStackId.CrewManagement:
                    return CrewManagement;
                case ScreenStackId.DebugScenes:
                    return DebugScenes;
                default:
                    return LevelSelect;
            }
        }
    }
}
