using System;
using CheckersBrawl.Core;
using CheckersBrawl.Events;

namespace CheckersBrawl.CrewManagement
{
    /// <summary>
    /// 单位管理模块（CrewManagement）的 EventBus 事件频道集中声明。
    ///
    /// 【约定】跨模块通信只走 <c>CheckersBrawl.Core.EventBus</c> 的类型化频道；
    ///         本类是单位管理事件的唯一声明处，人读登记表在 <c>docs/技术/架构/EventBus事件契约.md</c>。
    ///
    /// 【方向】本模块只<b>发布</b>事件（通知名册/招募/奖励变化）；
    ///         结算命令由 <c>CampaignApi</c> 直接调用 <see cref="CrewManagementApi"/> 的公开方法
    ///         （跨模块调用的公共出口按架构原则放 XxxApi）。
    /// </summary>
    public static class CrewManagementEvents
    {
        /// <summary>名册或编成发生变化（载荷 <see cref="RosterUpdatedPayload"/>）。</summary>
        public static readonly Event<RosterUpdatedPayload> RosterUpdated = new();

        /// <summary>新单位被招募（载荷 <see cref="CrewUnlockedPayload"/>）。</summary>
        public static readonly Event<CrewUnlockedPayload> CrewUnlocked = new();

        /// <summary>关卡结算的奖励通知（招募发放；载荷 <see cref="CrewRewardPayload"/>）。</summary>
        public static readonly Event<CrewRewardPayload> RewardGranted = new();
    }

    /// <summary><see cref="CrewManagementEvents.RosterUpdated"/> 载荷。</summary>
    public readonly struct RosterUpdatedPayload
    {
        /// <summary>已拥有（已解锁）单位数。</summary>
        public readonly int UnlockedCount;

        /// <summary>当前编成阵容（单位 id 列表，拷贝）。</summary>
        public readonly string[] ActiveCrewIds;

        public RosterUpdatedPayload(int unlockedCount, string[] activeCrewIds)
        {
            UnlockedCount = unlockedCount;
            ActiveCrewIds = activeCrewIds ?? Array.Empty<string>();
        }
    }

    /// <summary><see cref="CrewManagementEvents.CrewUnlocked"/> 载荷。</summary>
    public readonly struct CrewUnlockedPayload
    {
        /// <summary>新招募的单位 id。</summary>
        public readonly string CrewId;

        /// <summary>中文显示名（直接带出来，省得订阅方再查名录）。</summary>
        public readonly string DisplayName;

        public CrewUnlockedPayload(string crewId, string displayName)
        {
            CrewId = crewId;
            DisplayName = displayName;
        }
    }

    /// <summary><see cref="CrewManagementEvents.RewardGranted"/> 载荷。</summary>
    public readonly struct CrewRewardPayload
    {
        /// <summary>结算是哪一关（占位冻结线）。</summary>
        public readonly string LevelId;

        /// <summary>本局星级（0 = 未通关）。</summary>
        public readonly int Stars;

        /// <summary>本局编成阵容（单位 id 列表）。</summary>
        public readonly string[] CrewIds;

        /// <summary>本次结算新招募的单位 id（无则空数组）。</summary>
        public readonly string[] UnlockedCrewIds;

        public CrewRewardPayload(string levelId, int stars,
            string[] crewIds, string[] unlockedCrewIds)
        {
            LevelId = levelId;
            Stars = stars;
            CrewIds = crewIds ?? Array.Empty<string>();
            UnlockedCrewIds = unlockedCrewIds ?? Array.Empty<string>();
        }
    }
}
