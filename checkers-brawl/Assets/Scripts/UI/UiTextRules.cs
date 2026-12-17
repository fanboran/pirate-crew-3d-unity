using System;
using System.Collections.Generic;
using System.Text;
using CheckersBrawl.CrewManagement;
using CheckersBrawl.Combat;
using CheckersBrawl.Data;
using CheckersBrawl.Roguelike;

namespace CheckersBrawl.UI
{
    /// <summary>
    /// UI 文案格式化规则（**纯 C# 静态类**，不引用 UnityEngine / MonoBehaviour）。
    ///
    /// 【职责】
    ///   · 把 <see cref="UiStrings"/> 的模板与运行时数据拼成最终文案（回合提示 / 存活 / 名册行 / 结算…）；
    ///   · 提供 17 件武器的中文名与中文说明（数据层的 <c>WeaponCatalog.DisplayName</c> 是英文导出名，
    ///     属只读黑名单，故中文名在 UI 层单独建表）；
    ///   · 提供 <c>CrewType</c> 英文导出符号 → 中文职业名的反查（规范 §4.10 第 9 条）。
    ///
    /// 【为什么纯 C#】可在无头验证台直接跑 NUnit（不实例化 GameObject），是「无英文残留」验收的判据载体。
    /// </summary>
    public static class UiTextRules
    {
        public static string PersonalAnchorAmmo(int shots) => $"每战+{shots}发{WeaponName(WeaponId.Anchor)}";

        public static string EarnedOpeningReceipt(RunOpeningUnlocks openings, bool unsaved)
        {
            const RunOpeningUnlocks shown = RunOpeningUnlocks.Boots | RunOpeningUnlocks.Dice;
            string choices = (openings & shown) switch
            {
                shown => "双跳/七骰",
                RunOpeningUnlocks.Boots => "双跳",
                RunOpeningUnlocks.Dice => "七骰",
                _ => ""
            };
            if (choices.Length == 0) return "";
            return unsaved ? $"新局可选 {choices}·待存" : $"解锁新开局 {choices}";
        }

        // ------------------------------------------------------------------
        // 武器中文名 / 说明（规范 §4.6 全 17 行）
        // ------------------------------------------------------------------

        /// <summary>武器中文名（规范 §4.6）。</summary>
        public static string WeaponName(WeaponId id)
        {
            switch (id)
            {
                case WeaponId.Cannonball: return "炸弹";        // 【AI 提案】名
                case WeaponId.CherryBomb: return "双生果";
                case WeaponId.Dynamite: return "鸣铃";
                case WeaponId.Boulder: return "巨石";
                case WeaponId.Banana: return "香蕉";
                // 「萤石」是裁决值（UiSkin.WeaponColor(Mine) 行内注：萤石玩法语义保留不换）；
                // 本类为武器中文名单一真源。
                case WeaponId.Mine: return "萤石";
                case WeaponId.ParachuteBomb: return "飘伞铃";
                case WeaponId.RumBottle: return "染色瓶";
                case WeaponId.PiecesOfEight: return "八枚金币";  // 【AI 提案】名
                case WeaponId.GunpowderBarrel: return "幻彩块";
                case WeaponId.WoodenCrate: return "战术木箱";
                case WeaponId.Anchor: return "坠星舱";
                case WeaponId.Seagull: return "投递鸥";
                case WeaponId.TidalWave: return "潮涌";      // 【AI 提案】名
                case WeaponId.VoodooDoll: return "影偶";
                case WeaponId.Cannon: return "加农炮";
                case WeaponId.SweepingFlame: return "扫射火焰";
                default: return "未知武器";
            }
        }

        /// <summary>武器中文说明（HUD / 图鉴 hover 用；规范 §4.6）。</summary>
        public static string WeaponDescription(WeaponId id)
        {
            switch (id)
            {
                case WeaponId.Cannonball:
                    return "保底武器：每回合没武器时自动补发；撞到瓦片或敌人即爆。";
                case WeaponId.CherryBomb:
                    return "着陆向两侧分出滚果，珊瑚果推得远，青露果推得轻。";
                case WeaponId.Dynamite:
                    return "落地滚动，停稳时释放一圈冲击。";
                case WeaponId.Boulder:
                    return "白箭头预告落地后的滚向，遇棋截断。巨石只推撞到的棋子，越快推得越远。";
                case WeaponId.Banana:
                    return "落地能弹跳；飞行中再点一下释放，停稳自动触发。";
                case WeaponId.Mine:
                    return "站稳后守住一小片地面，同层棋子经过会被光波推开。";
                case WeaponId.ParachuteBomb:
                    return "下降张伞。在伞侧按住左键将它吹向另一边，松开停吹，轻点收伞。";
                case WeaponId.RumBottle:
                    return "直击或踩线扣7血。落地横铺两道色线，敌我每回合各最多受一次伤，跳过可躲。";
                case WeaponId.PiecesOfEight:
                    return "瞄准一次，按同一方向自动连发最多八枚。碰地炸开，落水消失。";
                case WeaponId.GunpowderBarrel:
                    return "连续部署两块幻彩棱镜，受冲击后沿邻近棱镜接力。";
                case WeaponId.WoodenCrate:
                    return "一次最多搭三只木箱，挡住来路，也能跳到箱顶。";
                case WeaponId.Anchor:
                    return "点干地让星舱坠落。触地冲击覆盖外圈内同层的敌我棋子，包括自己。";
                case WeaponId.Seagull:
                    return "从棋子朝所指方向飞到场边。飞过干地时点场地投下果囊，共四枚，敌我都会受伤。";
                case WeaponId.TidalWave:
                    return "指向台面选潮高，W/S 微调。潮水从所选一侧横扫全图，连续冲刷水位线以下的敌我棋子。";
                case WeaponId.VoodooDoll:
                    return "先点选看得见的敌棋，再选让它跳往的地点。";
                case WeaponId.Cannon:
                    return "拖到圈里摆好，拉尾部销钉调角度蓄力，松手开炮。";
                case WeaponId.SweepingFlame:
                    return "染色瓶留下的色线。踩到会受伤，跳过可躲。";
                default:
                    return string.Empty;
            }
        }

        // ------------------------------------------------------------------
        // 战斗单位标识（无职业体系：统一使用阵营与编号或中立名称）
        // ------------------------------------------------------------------

        /// <summary>
        /// 战斗内单位头条标签：不区分职业，直接以队伍名 + 编队序号标识（如「红方 #1」）。
        /// </summary>
        public static string CrewUnitLabel(int teamIndex, int oneBasedOrder)
        {
            string team = teamIndex == 0 ? "红方" : "蓝方";
            int number = oneBasedOrder > 0 ? oneBasedOrder : 1;
            return team + " #" + number;
        }

        /// <summary>单位 id → 显示名；查不到回显 id。</summary>
        public static string CrewNameById(string crewId)
        {
            return CrewRosterCatalog.TryGet(crewId, out CrewRosterEntry entry) ? entry.DisplayName : crewId;
        }

        // ------------------------------------------------------------------
        // 世界图名 / 单位显示名（单一真源：结算行 / 选关 / 单位管理共用）
        // ------------------------------------------------------------------

        /// <summary>结算线的关卡显示名（占位冻结：只剩 id 原样返回，见 CampaignApi 头注）。</summary>
        public static string MapDisplayName(string mapId)
        {
            return mapId;
        }

        /// <summary>单位 id 数组 → 显示名数组（目录查不到回显 id；结算「新招募」行用）。</summary>
        public static string[] CrewDisplayNames(string[] crewIds)
        {
            var names = new string[crewIds.Length];
            for (int i = 0; i < crewIds.Length; i++)
                names[i] = CrewNameById(crewIds[i]);
            return names;
        }

        /// <summary>单位 id 列表 → 显示名数组（编成概况行的「已编成」串用）。</summary>
        public static string[] CrewDisplayNames(IReadOnlyList<string> crewIds)
        {
            var names = new string[crewIds.Count];
            for (int i = 0; i < crewIds.Count; i++)
                names[i] = CrewNameById(crewIds[i]);
            return names;
        }

        // ------------------------------------------------------------------
        // 战斗 HUD 文案
        // ------------------------------------------------------------------

        /// <summary>回合提示：AI 控制 → 电脑回合；否则「玩家 N，该你了」。</summary>
        public static string TurnHint(bool aiControlled, int teamNumber)
        {
            return aiControlled ? UiStrings.BattleTurnAi : string.Format(UiStrings.BattleTurnYouFormat, teamNumber);
        }

        /// <summary>力度数字（操作中读数，不标「力度」）。</summary>
        public static string StrengthPercent(float normalized01)
        {
            return string.Format(UiStrings.BattleStrengthFormat, Percent(normalized01));
        }

        /// <summary>仰角读数（度，四舍五入整数；不引 UnityEngine——本类刻意纯托管）。</summary>
        public static string ElevationDegrees(float degrees)
        {
            return string.Format(UiStrings.BattleElevationFormat, ElevationRounded(degrees));
        }

        /// <summary>仰角读数的整数值（四舍五入；供 HUD 的变化检测直接比 int）。</summary>
        public static int ElevationRounded(float degrees)
        {
            return (int)Math.Round(degrees);
        }

        /// <summary>方向角读数（度，规范到 [0,360) 后四舍五入整数）。</summary>
        public static string YawDegrees(float degrees)
        {
            return YawRounded(degrees).ToString();
        }

        /// <summary>方向角读数的整数值（规范到 [0,360) 后四舍五入）。</summary>
        public static int YawRounded(float degrees)
        {
            float wrapped = degrees % 360f;
            if (wrapped < 0f)
                wrapped += 360f;
            return (int)Math.Round(wrapped);
        }

        /// <summary>0–1 → 0–100 整数百分比（夹取）。</summary>
        public static int Percent(float normalized01)
        {
            float clamped = normalized01 < 0f ? 0f : (normalized01 > 1f ? 1f : normalized01);
            return (int)(clamped * 100f + 0.5f);
        }

        // 交互状态由右上状态指示钮的文字（自由镜头/已选中单位/操作中/执行中）表达。

        // ------------------------------------------------------------------
        // 结算文案
        // ------------------------------------------------------------------

        /// <summary>对局结果标题（1P 模式玩家胜显示「胜利」，2P 显示「玩家 N 获胜」）。</summary>
        public static string OutcomeTitle(MatchOutcome outcome, bool team1IsAi)
        {
            switch (outcome)
            {
                case MatchOutcome.Team0Win:
                    return team1IsAi ? UiStrings.SettlementWin : UiStrings.SettlementWinP1;
                case MatchOutcome.Team1Win:
                    return UiStrings.SettlementWinP2;
                case MatchOutcome.Draw:
                    return UiStrings.SettlementDraw;
                default:
                    return UiStrings.SettlementFail;
            }
        }

        /// <summary>结算行：关卡。</summary>
        public static string SettlementLevel(string levelDisplayName)
        {
            return string.Format(UiStrings.SettlementRowLevelFormat, levelDisplayName);
        }

        /// <summary>结算行：评分。</summary>
        public static string SettlementScore(int score)
        {
            return string.Format(UiStrings.SettlementRowScoreFormat, score);
        }

        /// <summary>结算行：星级。</summary>
        public static string SettlementStars(int stars, int maxStars)
        {
            return string.Format(UiStrings.SettlementRowStarsFormat, stars, maxStars);
        }

        /// <summary>结算行：新招募。</summary>
        public static string SettlementUnlock(string displayNames)
        {
            return string.Format(UiStrings.SettlementRowUnlockFormat, displayNames);
        }

        // ------------------------------------------------------------------
        // 单位管理文案
        // ------------------------------------------------------------------

        /// <summary>单位管理行文本（未解锁）。</summary>
        public static string CrewRowLocked(string displayName, int unlockLevelNumber)
        {
            return string.Format(UiStrings.CrewRowLockedFormat, displayName, unlockLevelNumber);
        }

        // ------------------------------------------------------------------
        // 「无英文残留」判据（验收 V1 的可程序化部分）
        // ------------------------------------------------------------------

        /// <summary>规范明确允许保留半角的例外 token（品牌名 / 按键字母）。</summary>
        static readonly string[] AllowedTokens = { "3d", "esc", "e", "w", "s", "wasd", "p" };

        /// <summary>
        /// 文案里是否含**不允许**的英文单词/字母串。
        /// 数字串（0.1 之类）不算；允许 token 见 <see cref="AllowedTokens"/>；
        /// 「死亡」「存活」等中文不受影响。
        /// </summary>
        public static bool ContainsDisallowedEnglish(string text)
        {
            if (string.IsNullOrEmpty(text))
                return false;

            int i = 0;
            while (i < text.Length)
            {
                if (!IsAsciiAlnum(text[i]))
                {
                    i++;
                    continue;
                }

                int start = i;
                while (i < text.Length && IsAsciiAlnum(text[i]))
                    i++;

                string token = text.Substring(start, i - start);
                if (ContainsAsciiLetter(token) && !IsAllowedToken(token))
                    return true;
            }

            return false;
        }

        /// <summary>非 ASCII 字符占比（中文文案应显著高于半角；用于粗筛未翻译串）。</summary>
        public static float NonAsciiRatio(string text)
        {
            if (string.IsNullOrEmpty(text))
                return 0f;

            int nonAscii = 0;
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] > 0x7F)
                    nonAscii++;
            }

            return (float)nonAscii / text.Length;
        }

        /// <summary>把文本里所有不允许的英文 token 列出来（诊断用）。</summary>
        public static string DescribeDisallowedEnglish(string text)
        {
            if (string.IsNullOrEmpty(text))
                return string.Empty;

            var sb = new StringBuilder();
            int i = 0;
            while (i < text.Length)
            {
                if (!IsAsciiAlnum(text[i]))
                {
                    i++;
                    continue;
                }

                int start = i;
                while (i < text.Length && IsAsciiAlnum(text[i]))
                    i++;

                string token = text.Substring(start, i - start);
                if (ContainsAsciiLetter(token) && !IsAllowedToken(token))
                {
                    if (sb.Length > 0)
                        sb.Append('、');
                    sb.Append(token);
                }
            }

            return sb.ToString();
        }

        static bool IsAsciiAlnum(char c)
        {
            return (c >= '0' && c <= '9') || (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z');
        }

        static bool ContainsAsciiLetter(string token)
        {
            for (int i = 0; i < token.Length; i++)
            {
                char c = token[i];
                if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z'))
                    return true;
            }

            return false;
        }

        static bool IsAllowedToken(string token)
        {
            for (int i = 0; i < AllowedTokens.Length; i++)
            {
                if (string.Equals(token, AllowedTokens[i], System.StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return false;
        }
    }
}
