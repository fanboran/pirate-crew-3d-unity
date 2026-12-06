using CheckersBrawl.Core;
using CheckersBrawl.Events;

namespace CheckersBrawl.Campaign
{
    /// <summary>
    /// 战役模块（Campaign）的 EventBus 事件频道集中声明。
    ///
    /// 【约定】跨模块通信只走 <c>CheckersBrawl.Core.EventBus</c> 的类型化频道；
    ///         本类是战役事件的唯一声明处，人读登记表在 <c>docs/技术/架构/EventBus事件契约.md</c>。
    ///
    /// 【契约】世界图结算事件 <see cref="MapCompleted"/> 的载荷只有世界图 id
    /// （世界图没有序号与章节），id 值域为世界图 id。
    /// </summary>
    public static class CampaignEvents
    {
        /// <summary>
        /// 一场世界图战的**对局结算完成**（载荷 <see cref="CampaignMapCompletedPayload"/>）。
        /// <b>挑战失败（Cleared=false）也走此频道</b>：失败结算的 Stars=0、FirstClear=false，
        /// 同样广播——消费方须按 <see cref="CampaignMapCompletedPayload.Cleared"/> 区分成败，
        /// 不要拿"收到本频道"当通关信号。
        /// </summary>
        public static readonly Event<CampaignMapCompletedPayload> MapCompleted = new();
    }

    /// <summary><see cref="CampaignEvents.MapCompleted"/> 载荷。</summary>
    public readonly struct CampaignMapCompletedPayload
    {
        /// <summary>关卡 id（占位冻结：结算链休眠，见 CampaignApi 头注）。</summary>
        public readonly string MapId;

        /// <summary>本局星级（0 = 挑战失败；1–3 见 <see cref="StarRules"/>）。</summary>
        public readonly int Stars;

        /// <summary>是否通关。</summary>
        public readonly bool Cleared;

        /// <summary>本次是否首次通关（星级此前为 0）。</summary>
        public readonly bool FirstClear;

        /// <summary>1P 得分（来自 <c>BattleEvents.MatchFinished</c> 载荷；2P 为 0）。</summary>
        public readonly int Score;

        public CampaignMapCompletedPayload(string mapId, int stars, bool cleared, bool firstClear, int score)
        {
            MapId = mapId;
            Stars = stars;
            Cleared = cleared;
            FirstClear = firstClear;
            Score = score;
        }
    }
}
