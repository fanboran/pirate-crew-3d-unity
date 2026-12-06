using System.Collections.Generic;

namespace CheckersBrawl.UI
{
    /// <summary>
    /// 整屏纵排栈的声明：一张屏自上而下的块、块间距与弹性块，是纵向落位的唯一数字来源。
    ///
    /// 【模型】块 = 层级里的一个节点（栈根的直接子节点，按名取），自上而下排成一列。
    /// 每块带「与上一块的间距」（首块 = 顶边距），栈尾带底边距；间距各有设计高下的自然值与下限。
    /// 至多一块是弹性块（列表窗）：有自然高与下限，画布不够高时由它收缩、内容滚动。
    ///
    /// 【单位】画布格（1 格 = 1 艺术像素）。自然值即设计高（<see cref="ScreenStackRules.DesignHeight"/>）
    /// 下线框里的落点；横向只有「自然盒宽」一个数——块比画布宽时按画布夹取（文字在画布内折行），
    /// 盒宽填 0 表示宽度由节点自持（按钮行按内容排）。
    ///
    /// 【谁用】<see cref="ScreenStackRules"/> 按画布高求解落位；<see cref="ScreenStackLayout"/> 把解写到节点上。
    /// 各屏的声明在 <see cref="ScreenStacks"/>，烘焙期与运行期读同一张表。
    /// </summary>
    public sealed class ScreenStack
    {
        /// <summary>栈里的一块。</summary>
        public readonly struct Block
        {
            /// <summary>节点名（栈根的直接子节点）。</summary>
            public readonly string Name;

            /// <summary>自然盒宽（画布格）；0 = 宽度由节点自持，不参与夹取。</summary>
            public readonly int Width;

            /// <summary>自然高（画布格）。</summary>
            public readonly int Height;

            /// <summary>高度下限：弹性块收缩到此为止，非弹性块等于 <see cref="Height"/>。</summary>
            public readonly int MinHeight;

            /// <summary>与上一块的间距（首块 = 顶边距），设计高下的自然值。</summary>
            public readonly int Gap;

            /// <summary>间距下限（画布变矮时间距收紧到此为止）。</summary>
            public readonly int GapCompact;

            Block(string name, int width, int height, int minHeight, int gap, int gapCompact)
            {
                Name = name;
                Width = width;
                Height = height;
                MinHeight = minHeight;
                Gap = gap;
                GapCompact = gapCompact;
            }

            /// <summary>是否弹性块（可收缩）。</summary>
            public bool IsFlex => MinHeight < Height;

            /// <summary>定高块。</summary>
            public static Block Fixed(string name, int width, int height, int gap, int gapCompact)
            {
                return new Block(name, width, height, height, gap, gapCompact);
            }

            /// <summary>弹性块：自然高 <paramref name="height"/>，收缩下限 <paramref name="minHeight"/>。</summary>
            public static Block Flex(string name, int width, int height, int minHeight, int gap, int gapCompact)
            {
                return new Block(name, width, height, minHeight, gap, gapCompact);
            }

            public override string ToString()
            {
                return Name + " " + Width + "×" + Height + (IsFlex ? "（下限 " + MinHeight + "）" : string.Empty);
            }
        }

        readonly Block[] _blocks;

        ScreenStack(int flexIndex, int bottomGap, int bottomGapCompact, Block[] blocks)
        {
            _blocks = blocks;
            FlexIndex = flexIndex;
            BottomGap = bottomGap;
            BottomGapCompact = bottomGapCompact;
        }

        /// <summary>块（自上而下）。</summary>
        public IReadOnlyList<Block> Blocks => _blocks;

        /// <summary>弹性块的下标；没有弹性块 = -1。</summary>
        public int FlexIndex { get; }

        /// <summary>底边距：自然值 / 下限。</summary>
        public int BottomGap { get; }
        public int BottomGapCompact { get; }

        /// <summary>按名取块（构建器建节点时用它的名与尺寸）；没有这块直接抛——名对不上要在烘焙期就暴露。</summary>
        public Block this[string name]
        {
            get
            {
                if (!TryFind(name, out int index))
                    throw new System.ArgumentException("栈里没有块「" + name + "」");

                return _blocks[index];
            }
        }

        /// <summary>按名取块；没有返回 false。</summary>
        public bool TryFind(string name, out int index)
        {
            for (int i = 0; i < _blocks.Length; i++)
            {
                if (_blocks[i].Name == name)
                {
                    index = i;
                    return true;
                }
            }

            index = -1;
            return false;
        }

        /// <summary>
        /// 声明一条栈：块自上而下；至多一块是弹性块。间距与紧凑下限不能为负，下限不得大于自然值。
        /// </summary>
        public static ScreenStack Define(int bottomGap, int bottomGapCompact, params Block[] blocks)
        {
            int flexIndex = -1;
            for (int i = 0; i < blocks.Length; i++)
            {
                if (!blocks[i].IsFlex)
                    continue;

                if (flexIndex >= 0)
                    throw new System.ArgumentException("一条栈至多一块弹性块：" + blocks[i].Name);

                flexIndex = i;
            }

            return new ScreenStack(flexIndex, bottomGap, bottomGapCompact, blocks);
        }
    }
}
