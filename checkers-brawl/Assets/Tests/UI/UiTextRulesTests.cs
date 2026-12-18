using System;
using NUnit.Framework;
using CheckersBrawl.Combat;
using CheckersBrawl.Data;
using CheckersBrawl.Roguelike;
using CheckersBrawl.UI;

namespace CheckersBrawl.Tests
{
    /// <summary>
    /// 文案格式化规则与武器中文名、单位标识的纯逻辑测试（规范 §4.5–§4.7、§4.10）。
    /// 全部不碰 GameObject，无头验证台可跑。
    ///
    /// 【文案内容不进测试契约】具体文案字面不做逐条锁定——文案属设计迭代面，
    /// 改字不应触发测试红行。规则性判据已够用：
    /// 非空 / 无不允许英文 / 参数往返（喂什么拼什么）、覆盖全枚举，
    /// 逐用例见各自注记；仅存的字面比较都在「英文串回归」与门禁哨兵（如回落值）上。
    /// </summary>
    [TestFixture]
    public class UiTextRulesTests
    {
        [Test]
        public void EarnedOpeningReceiptNamesOnlyEarnedOptionsAndDoesNotClaimAnUnsavedWrite()
        {
            Assert.IsEmpty(UiTextRules.EarnedOpeningReceipt(RunOpeningUnlocks.None, false));
            Assert.IsEmpty(UiTextRules.EarnedOpeningReceipt(RunOpeningUnlocks.None, true));
            var boots = UiTextRules.EarnedOpeningReceipt(RunOpeningUnlocks.Boots, false);
            StringAssert.Contains("双跳", boots);
            StringAssert.DoesNotContain("七骰", boots);
            var dice = UiTextRules.EarnedOpeningReceipt(RunOpeningUnlocks.Dice, false);
            StringAssert.Contains("七骰", dice);
            StringAssert.DoesNotContain("双跳", dice);
            var earned = RunOpeningUnlocks.Boots | RunOpeningUnlocks.Dice;
            var saved = UiTextRules.EarnedOpeningReceipt(earned, false);
            var pending = UiTextRules.EarnedOpeningReceipt(earned, true);
            StringAssert.Contains("双跳", pending);
            StringAssert.Contains("七骰", pending);
            StringAssert.Contains("待存", pending);
            StringAssert.DoesNotContain("待存", saved);
        }

        // ------------------------------------------------------------------
        // 武器中文名（规范 §4.6）
        // ------------------------------------------------------------------

        [Test]
        public void WeaponName_CoversAll17AndIsChinese()
        {
            var values = (WeaponId[])Enum.GetValues(typeof(WeaponId));
            Assert.AreEqual(17, values.Length, "WeaponId 应为 17 件武器");

            var offenders = new System.Collections.Generic.List<string>();
            for (int i = 0; i < values.Length; i++)
            {
                string name = UiTextRules.WeaponName(values[i]);
                if (string.IsNullOrEmpty(name)
                    || name == "未知武器"
                    || UiTextRules.ContainsDisallowedEnglish(name))
                {
                    offenders.Add(values[i] + " → \"" + name + "\"");
                }
            }

            Assert.IsEmpty(offenders, "武器中文名缺失/含英文：\n" + string.Join("\n", offenders));
        }

        [Test]
        public void WeaponName_MineCodexPairIsSingleSource()
        {
            // 「水雷」两表收敛为单源后的判据钉子：唯一单源是 UiTextRules.WeaponName，
            // 图鉴 hover 说明也出自 UiTextRules；Mine 的名字与说明必须成对通过
            // 「非空 + 无不允许英文」门禁——任一侧漏条目或漂出英文即红。
            string name = UiTextRules.WeaponName(WeaponId.Mine);
            string codexDescription = UiTextRules.WeaponDescription(WeaponId.Mine);

            Assert.IsFalse(string.IsNullOrEmpty(name),
                "水雷中文名缺失——武器名单源（UiTextRules.WeaponName）漏条目");
            Assert.IsFalse(UiTextRules.ContainsDisallowedEnglish(name),
                "水雷中文名混入英文——单源表被污染");
            Assert.IsFalse(string.IsNullOrEmpty(codexDescription),
                "水雷图鉴说明缺失——名字/说明应成对出自单源");
            Assert.IsFalse(UiTextRules.ContainsDisallowedEnglish(codexDescription),
                "水雷图鉴说明混入英文");
        }

        [Test]
        public void WeaponDescription_CoversAll17AndIsChinese()
        {
            var values = (WeaponId[])Enum.GetValues(typeof(WeaponId));
            var offenders = new System.Collections.Generic.List<string>();
            for (int i = 0; i < values.Length; i++)
            {
                string desc = UiTextRules.WeaponDescription(values[i]);
                if (string.IsNullOrEmpty(desc) || UiTextRules.ContainsDisallowedEnglish(desc))
                    offenders.Add(values[i] + " → \"" + desc + "\"");
            }

            Assert.IsEmpty(offenders, "武器中文说明缺失/含英文：\n" + string.Join("\n", offenders));
        }

        // ------------------------------------------------------------------
        // 无职业单位标识与中立名录断言
        // ------------------------------------------------------------------

        [Test]
        public void CrewUnitLabel_UsesTeamAndOrder()
        {
            string unitLabel = UiTextRules.CrewUnitLabel(0, 2);
            Assert.AreEqual("红方 #2", unitLabel);
            Assert.IsFalse(UiTextRules.ContainsDisallowedEnglish(unitLabel));
            Assert.AreEqual("蓝方 #1", UiTextRules.CrewUnitLabel(1, 1));
        }

        // ------------------------------------------------------------------
        // 战斗 HUD 文案
        // ------------------------------------------------------------------

        // 【文案内容不进测试契约】TurnHint 不做逐字断言：
        // TurnHint 只是 UiStrings.BattleTurnAi / BattleTurnYouFormat 两常量的二选一拼接，
        // 措辞由 UiStringsTests.EveryUiString_* 反射门禁兜底，这里再锁字面即纯重复。

        [Test]
        public void Percent_Format()
        {
            Assert.AreEqual(79, UiTextRules.Percent(0.786f));
            Assert.AreEqual(0, UiTextRules.Percent(-1f));
            Assert.AreEqual(100, UiTextRules.Percent(2f));
            // StrengthPercent/StrengthLabel 的模板措辞不锁——
            // 它们只是 UiStrings 模板 + Percent 数值的拼接，数值正确性由上面三条钉住。
        }

        // 【文案内容不进测试契约】ModeLabel 不做逐字断言：
        // ModeLabel 只是 UiStrings.BattleModeMove / BattleModeAction 的二选一，
        // 措辞由 UiStringsTests.EveryUiString_* 反射门禁兜底。

        // ------------------------------------------------------------------
        // 结算（§4.7）
        // ------------------------------------------------------------------

        [Test]
        public void OutcomeTitle_MapsAllOutcomesToChinese()
        {
            // 判据（文件头裁决：字面不锁）：全部结局枚举 × 1P/2P 两态，标题非空且无不允许英文；
            // 枚举再增新值时循环自动纳入覆盖。
            var values = (MatchOutcome[])Enum.GetValues(typeof(MatchOutcome));
            bool[] aiStates = { true, false };

            var offenders = new System.Collections.Generic.List<string>();
            for (int i = 0; i < values.Length; i++)
            {
                for (int j = 0; j < aiStates.Length; j++)
                {
                    string title = UiTextRules.OutcomeTitle(values[i], aiStates[j]);
                    if (string.IsNullOrEmpty(title) || UiTextRules.ContainsDisallowedEnglish(title))
                        offenders.Add(values[i] + "(ai=" + aiStates[j] + ") → \"" + title + "\"");
                }
            }

            Assert.IsNotEmpty(values, "MatchOutcome 枚举不应为空");
            Assert.IsEmpty(offenders, "结局标题缺失/含英文：\n" + string.Join("\n", offenders));
        }

        [Test]
        public void SettlementRows_FormatParamsAndStayChinese()
        {
            // 判据（文件头裁决：字面不锁）：结算行非空、无不允许英文、且吃进传入参数
            //（数字/名称原样出现——模板漏拼参数即红；具体模板措辞归 UiStrings 门禁）。
            string level = UiTextRules.SettlementLevel("第 3 关");
            Assert.IsFalse(string.IsNullOrEmpty(level), "结算「关卡」行为空");
            Assert.That(level, Does.Contain("第 3 关"), "结算「关卡」行未吃进关卡名");
            Assert.IsFalse(UiTextRules.ContainsDisallowedEnglish(level), "结算「关卡」行混入英文");

            string score = UiTextRules.SettlementScore(1250);
            Assert.IsFalse(string.IsNullOrEmpty(score), "结算「评分」行为空");
            Assert.That(score, Does.Contain("1250"), "结算「评分」行未吃进分数");
            Assert.IsFalse(UiTextRules.ContainsDisallowedEnglish(score), "结算「评分」行混入英文");

            string stars = UiTextRules.SettlementStars(2, 3);
            Assert.IsFalse(string.IsNullOrEmpty(stars), "结算「星级」行为空");
            Assert.That(stars, Does.Contain("2").And.Contains("3"), "结算「星级」行未吃进星数");
            Assert.IsFalse(UiTextRules.ContainsDisallowedEnglish(stars), "结算「星级」行混入英文");

            string unlock = UiTextRules.SettlementUnlock("棋子 2号");
            Assert.IsFalse(string.IsNullOrEmpty(unlock), "结算「新招募」行为空");
            Assert.That(unlock, Does.Contain("棋子 2号"), "结算「新招募」行未吃进招募名");
            Assert.IsFalse(UiTextRules.ContainsDisallowedEnglish(unlock), "结算「新招募」行混入英文");
        }

        // ------------------------------------------------------------------
        // 单位管理 / 选关（§4.3 / §4.4）
        // ------------------------------------------------------------------

        [Test]
        public void CrewRows_FormatParamsAndStayChinese()
        {
            string locked = UiTextRules.CrewRowLocked("棋子 3号", 5);
            Assert.IsFalse(string.IsNullOrEmpty(locked), "未解锁行为空");
            Assert.That(locked, Does.Contain("棋子 3号").And.Contains("5"),
                "未解锁行未吃进名字/解锁等级");
            Assert.IsFalse(UiTextRules.ContainsDisallowedEnglish(locked), "未解锁行混入英文");
        }

        // ------------------------------------------------------------------
        // 英文扫描器自身（判据可信度）
        // ------------------------------------------------------------------

        [Test]
        public void EnglishScanner_FlagsOldStringsButAllowsExemptions()
        {
            Assert.IsTrue(UiTextRules.ContainsDisallowedEnglish("Player 1 wins!"));
            Assert.IsTrue(UiTextRules.ContainsDisallowedEnglish("Roster — Level 3"));
            Assert.IsTrue(UiTextRules.ContainsDisallowedEnglish("Lv.3 XP 120"));

            Assert.IsFalse(UiTextRules.ContainsDisallowedEnglish("海盗军团夺宝 3D"));
            Assert.IsFalse(UiTextRules.ContainsDisallowedEnglish("空格 瞄准　E 聚焦　Esc 取消"));
            Assert.IsFalse(UiTextRules.ContainsDisallowedEnglish("版本 0.1"));
            Assert.IsFalse(UiTextRules.ContainsDisallowedEnglish("已经没有了 100%"));
        }

        [Test]
        public void NonAsciiRatio_Behaves()
        {
            Assert.AreEqual(0f, UiTextRules.NonAsciiRatio("ABC123"));
            Assert.AreEqual(1f, UiTextRules.NonAsciiRatio("海盗军团"), 1e-4f);
        }
    }
}
