using System;
using System.Collections.Generic;

namespace PirateCrew.CrewManagement
{
    /// <summary>
    /// 一名可招募单位的名录条目（纯 C# 结构）。
    /// </summary>
    public readonly struct CrewRosterEntry
    {
        /// <summary>单位 id（字符串，如 <c>sailor</c>）。</summary>
        public readonly string Id;

        /// <summary>中文显示名（UI 用）。</summary>
        public readonly string DisplayName;

        /// <summary>
        /// 累计星数达到该值时招募开放；<c>0</c> 表示初始单位。
        /// 【口径】招募门槛 =「累计星数（8 图满分 24）」，
        /// 数值取「解锁」口径——量级恰好匹配
        ///（3/5/7/10/13 星 ≈ 打通 1/2/3/4/5 张世界图）。<b>提案/待定</b>：非逆向文档结论——
        /// <b>原版 Flash 没有单位招募系统</b>
        ///（见 <c>docs/项目/归档/参考逆向/参考游戏逆向-海盗军团抢宝藏-静态.md</c> §7.3 末「无金币/商店系统，只有关卡得分 + 解锁进度」），
        /// 因此本表整体属于本项目自创设计，需人工确认。
        /// </summary>
        public readonly int UnlockStars;

        /// <summary>
        /// 对应战斗数据层的单位导出符号（<c>PirateCrew.Data.CrewCatalog.ExportSymbols</c>，§4.2）。
        /// <b>提案/待定</b>：世界图战用地图自带布阵，编成暂不注入战斗（见 <c>CampaignApi</c> 类头），
        /// 该映射仅供后续打通时参考，未经确认。
        /// </summary>
        public readonly string BattleSymbol;

        public CrewRosterEntry(string id, string displayName, int unlockStars, string battleSymbol)
        {
            Id = id;
            DisplayName = displayName;
            UnlockStars = unlockStars;
            BattleSymbol = battleSymbol;
        }

        /// <summary>是否为初始单位（无需任何星数）。</summary>
        public bool IsInitial => UnlockStars <= 0;
    }

    /// <summary>
    /// 可招募单位名录（真值来源，纯 C# 静态类，无头验证台可断言）。
    ///
    /// 【出处与性质】
    ///   · 初始 <c>["sailor"]</c>、编成上限 <c>4</c>。
    ///   · ⚠ <b>原版 Flash 没有单位管理系统</b>（所有单位属性相同，只有美术/初始武器差异，
    ///     见 <c>docs/项目/归档/参考逆向/参考游戏逆向-海盗军团抢宝藏-静态.md</c> §4.1/§4.2），
    ///     因此本表全部为<b>提案/待定</b>，实现按「最小可玩闭环」取，不当作已确认设定。
    /// </summary>
    public static class CrewRosterCatalog
    {
        /// <summary>
        /// 初始单位 id。
        /// </summary>
        public const string InitialCrewId = "sailor";

        /// <summary>
        /// 编成上限。
        /// </summary>
        public const int MaxRosterSize = 4;

        static readonly CrewRosterEntry[] _all =
        {
            // 解锁关卡列 = gdd.md §5.2「解锁」列（提案/待定）。
            new CrewRosterEntry("sailor",        "水手",   0,  "redPirate"),
            new CrewRosterEntry("gunner",        "炮手",   3,  "redPirateCaptain"),
            new CrewRosterEntry("sniper",        "狙击手", 5,  "bluePirate"),
            new CrewRosterEntry("hooker",        "钩子手", 7,  "bluePirateCaptain"),
            new CrewRosterEntry("arsonist",      "纵火狂", 10, "oldPirate"),
            new CrewRosterEntry("skeleton",      "骷髅海盗", 13, "skeletonPirate"),
        };

        /// <summary>全部可招募单位（顺序即展示顺序）。</summary>
        public static IReadOnlyList<CrewRosterEntry> All => _all;

        /// <summary>名录条目数。</summary>
        public static int Count => _all.Length;

        /// <summary>id 是否在名录内（<see cref="StringComparison.Ordinal"/> 精确匹配）。</summary>
        public static bool Contains(string crewId)
        {
            return TryGet(crewId, out _);
        }

        /// <summary>按 id 取条目；不存在返回 false。</summary>
        public static bool TryGet(string crewId, out CrewRosterEntry entry)
        {
            if (!string.IsNullOrEmpty(crewId))
            {
                for (int i = 0; i < _all.Length; i++)
                {
                    if (string.Equals(_all[i].Id, crewId, StringComparison.Ordinal))
                    {
                        entry = _all[i];
                        return true;
                    }
                }
            }

            entry = default;
            return false;
        }

        /// <summary>初始即开放的单位 id 列表（当前只有 <see cref="InitialCrewId"/>）。</summary>
        public static IReadOnlyList<string> InitialCrewIds
        {
            get
            {
                var ids = new List<string>();
                for (int i = 0; i < _all.Length; i++)
                {
                    if (_all[i].IsInitial)
                        ids.Add(_all[i].Id);
                }

                return ids;
            }
        }
    }
}
