using NUnit.Framework;
using CheckersBrawl.UI;

namespace CheckersBrawl.Tests.UI
{
    /// <summary>
    /// 整屏纵排栈的落位契约：设计高下逐块复现线框落点；四档画布（设计档与三档矮画布）下块与块不
    /// 互压、全部落在画布内，列表窗最矮仍留足行数；画布逐格变矮时各块只上移、不下跳，
    /// 装不下后整栈贴底（底部按钮够得着）。居中弹窗在最矮一档装得下。
    /// </summary>
    public sealed class ScreenStackRulesTests
    {
        const int ShrinkFloor = 160;   // 连续性检查走到的画布高：比三条栈收紧后的总高都矮

        static readonly ScreenStackId[] Stacks =
        {
            ScreenStackId.LevelSelect, ScreenStackId.CrewManagement, ScreenStackId.DebugScenes,
        };

        static CanvasTier[] Tiers => CanvasTiers.All;

        static ScreenStackRules.Solved Solve(ScreenStackId id, int height)
        {
            return ScreenStackRules.Solve(ScreenStacks.For(id), height);
        }

        [Test]
        public void DesignHeight_ReproducesWireframeTops()
        {
            // 自然值 = 设计高下各件的落点（与改造前构建器里的硬编码逐值相同）。
            CollectionAssert.AreEqual(new[] { 44, 104, 160, 185, 438, 460, 488 },
                Solve(ScreenStackId.LevelSelect, ScreenStackRules.DesignHeight).Tops);
            CollectionAssert.AreEqual(new[] { 44, 104, 179, 376, 444 },
                Solve(ScreenStackId.CrewManagement, ScreenStackRules.DesignHeight).Tops);
            CollectionAssert.AreEqual(new[] { 64, 486 },
                Solve(ScreenStackId.DebugScenes, ScreenStackRules.DesignHeight).Tops);
        }

        [Test]
        public void EveryTier_StacksInsideCanvasWithoutOverlap(
            [Values] ScreenStackId id, [ValueSource(nameof(Tiers))] CanvasTier tier)
        {
            ScreenStack stack = ScreenStacks.For(id);
            ScreenStackRules.Solved solved = Solve(id, tier.Height);
            string where = id + " · " + tier.Name;

            Assert.AreEqual(0, solved.Overflow, where + "：整栈在画布内");
            for (int i = 0; i < stack.Blocks.Count; i++)
            {
                string block = where + " · " + stack.Blocks[i].Name;
                Assert.GreaterOrEqual(solved.Tops[i], 0, block + "：顶边不出画布");
                Assert.LessOrEqual(solved.Tops[i] + solved.Heights[i], tier.Height, block + "：底边不出画布");
                if (i > 0)
                    Assert.GreaterOrEqual(solved.Tops[i], solved.Tops[i - 1] + solved.Heights[i - 1],
                        block + "：不压到上一块");
            }

            Assert.GreaterOrEqual(solved.Bottom(stack.Blocks.Count - 1), stack.BottomGapCompact,
                where + "：底边距不低于下限");
        }

        [Test]
        public void EveryTier_ListKeepsMinimumRows([Values] ScreenStackId id, [ValueSource(nameof(Tiers))] CanvasTier tier)
        {
            ScreenStack stack = ScreenStacks.For(id);
            int listHeight = Solve(id, tier.Height).Heights[stack.FlexIndex];

            Assert.GreaterOrEqual(ScreenStackRules.ListRowsVisible(listHeight), ScreenStackRules.ListMinRows,
                id + " · " + tier.Name + "：列表窗至少露出 " + ScreenStackRules.ListMinRows + " 行");
        }

        [Test]
        public void DesignTier_ListsTakeTheirNaturalHeight([Values] ScreenStackId id)
        {
            ScreenStack stack = ScreenStacks.For(id);
            int listHeight = Solve(id, CanvasTiers.Reference.Height).Heights[stack.FlexIndex];

            Assert.AreEqual(stack.Blocks[stack.FlexIndex].Height, listHeight, id + "：设计高下列表窗不收缩");
        }

        [Test]
        public void ShrinkingCanvas_BlocksNeverMoveDownOrOverlap([Values] ScreenStackId id)
        {
            ScreenStack stack = ScreenStacks.For(id);
            ScreenStackRules.Solved previous = Solve(id, ScreenStackRules.DesignHeight);

            for (int height = ScreenStackRules.DesignHeight - 1; height >= ShrinkFloor; height--)
            {
                ScreenStackRules.Solved solved = Solve(id, height);
                string where = id + " · 画布 " + height;
                for (int i = 0; i < stack.Blocks.Count; i++)
                {
                    Assert.LessOrEqual(solved.Tops[i], previous.Tops[i],
                        where + "：" + stack.Blocks[i].Name + " 变矮时不下移");
                    Assert.GreaterOrEqual(solved.Tops[i], previous.Tops[i] - 1,
                        where + "：" + stack.Blocks[i].Name + " 画布每矮一格至多上移一格");
                    Assert.LessOrEqual(solved.Heights[i], previous.Heights[i],
                        where + "：" + stack.Blocks[i].Name + " 不回弹变高");
                    if (i > 0)
                        Assert.GreaterOrEqual(solved.Tops[i], solved.Tops[i - 1] + solved.Heights[i - 1],
                            where + "：" + stack.Blocks[i].Name + " 不压到上一块");
                }

                if (solved.Overflow > 0)
                    Assert.AreEqual(stack.BottomGapCompact, solved.Bottom(stack.Blocks.Count - 1),
                        where + "：装不下时整栈贴底，底边距保持下限");

                previous = solved;
            }
        }

        [Test]
        public void TallerCanvas_SurplusSplitsAroundTheList([Values] ScreenStackId id)
        {
            // 画布比设计高还高（窗口比例更方）：余量平分到弹性块上下两侧——列表上半份、列表下半份，
            // 列表自身不跟着长高，上面的块不动，下面的块随画布下移。
            ScreenStack stack = ScreenStacks.For(id);
            const int Surplus = 100;
            ScreenStackRules.Solved design = Solve(id, ScreenStackRules.DesignHeight);
            ScreenStackRules.Solved tall = Solve(id, ScreenStackRules.DesignHeight + Surplus);
            int flex = stack.FlexIndex;

            Assert.AreEqual(design.Heights[flex], tall.Heights[flex], id + "：列表窗不跟着长高");
            for (int i = 0; i < stack.Blocks.Count; i++)
            {
                int expected = design.Tops[i] + (i < flex ? 0 : i == flex ? Surplus / 2 : Surplus);
                Assert.AreEqual(expected, tall.Tops[i], id + "：" + stack.Blocks[i].Name);
            }
        }

        [Test]
        public void WrappedText_GrowsItsBlockByWholeLines()
        {
            Assert.AreEqual(15, ScreenStackRules.WrappedHeight(15, 12f, 12f), "一行：声明高");
            Assert.AreEqual(27, ScreenStackRules.WrappedHeight(15, 24f, 12f), "两行：加一格行高");
            Assert.AreEqual(15, ScreenStackRules.WrappedHeight(15, 24f, 0f), "量不到行高：取声明高");
        }

        [Test]
        public void CenteredCards_FitTheShortestTier()
        {
            CanvasTier shortest = CanvasTiers.Shortest;
            float margin = ScreenStackRules.EdgeCompact;

            Assert.IsTrue(HudOverlapRules.FitsCentered(UiScreenBuilder.ConfirmCardWidth,
                UiScreenBuilder.ConfirmCardHeightUpperBound(1), shortest, margin), "确认弹窗（一行正文）");
            Assert.IsTrue(HudOverlapRules.FitsCentered(UiScreenBuilder.ConfirmCardWidth,
                UiScreenBuilder.ConfirmCardHeightUpperBound(2), shortest, margin), "确认弹窗（两行正文）");
            Assert.IsTrue(HudOverlapRules.FitsCentered(UiScreenBuilder.CountdownCardSize.x,
                UiScreenBuilder.CountdownCardSize.y, shortest, margin), "倒计时确认卡");
            Assert.IsTrue(HudOverlapRules.FitsCentered(UiScreenBuilder.SettlementCardSize.x,
                UiScreenBuilder.SettlementCardSize.y, shortest, margin), "结算卡");
            Assert.IsTrue(HudOverlapRules.FitsCentered(132f,
                ScreenStackRules.MainMenuWindowHeight(5, ScreenStackRules.TitledWindowContentTop), shortest, margin),
                "主菜单窗（含调试入口共 5 钮）");
        }
    }
}
