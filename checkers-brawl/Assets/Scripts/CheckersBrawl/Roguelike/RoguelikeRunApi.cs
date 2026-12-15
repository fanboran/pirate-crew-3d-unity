using System.Collections.Generic;
using CheckersBrawl.Core;

namespace CheckersBrawl.Roguelike
{
    /// <summary>
    /// 肉鸽模块的静态公共门面，供战斗层 / UI 层直接消费；状态全部为纯 C# 静态持有，
    /// 跨场景存活且可在无头验证台断言。
    ///
    /// 【生命周期】进入播放时由唯一入口 <c>Core/GameEntryPoint</c> 调用
    /// <see cref="ResetStatics"/> 清空静态残留；<see cref="Run"/> / <see cref="Unlocks"/>
    /// 为懒初始化，未显式开局时访问 <see cref="Run"/> 会创建一局默认状态。
    ///
    /// 【持久化】局外解锁通过 <see cref="SaveUnlocks"/> / <see cref="TryLoadUnlocks"/>
    /// 以纯字符串编解码，调用方负责把字符串写进既有存档容器。
    /// </summary>
    public static class RoguelikeRunApi
    {
        /// <summary>默认开局种子。</summary>
        public const int DefaultSeed = 0;

        static RoguelikeRunState _run;
        static RoguelikeUnlockState _unlocks;
        static bool _battleRequested;
        static bool _preview;
        static IReadOnlyList<int> _activePieceIds;

        public static BattleResolution LastBattle { get; private set; }

        static bool CanEnterBattle => _run != null && !_run.RunComplete && !_run.HasPendingLoot
            && !_run.HasPendingRoute && !_run.WorkshopPending && _run.PieceCount > 0;

        /// <summary>编成确认后显式申领下一场单人战斗。读取 Run 本身不会接管普通关卡。</summary>
        public static bool RequestBattle()
        {
            if (!CanEnterBattle || _activePieceIds != null || _battleRequested)
                return false;
            _battleRequested = true;
            return true;
        }

        public static bool BattleRequested => _battleRequested;

        /// <summary>按红队生成顺序冻结棋子身份。返回值同时作为本场唯一凭据。</summary>
        public static IReadOnlyList<int> BeginBattle(int redCount, bool singlePlayer, bool preview)
        {
            bool requested = _battleRequested;
            _battleRequested = false;
            if (!singlePlayer || redCount <= 0 || redCount > RoguelikeRules.MaxPieceCount
                || _activePieceIds != null)
                return null;

            if (!requested)
            {
                if (!preview || (_run != null && !_preview))
                    return null;
                _preview = true;
                _run = new RoguelikeRunState(DefaultSeed, RoguelikeRules.InitialReviveQuota, redCount);
            }
            if (!CanEnterBattle || redCount != _run.PieceCount)
                return null;

            LastBattle = null;
            var ids = new int[redCount];
            for (int i = 0; i < redCount; i++)
                ids[i] = _run.Pieces[i].Id;
            _activePieceIds = System.Array.AsReadOnly(ids);
            return _activePieceIds;
        }

        public static void AbortBattle(IReadOnlyList<int> binding)
        {
            if (ReferenceEquals(binding, _activePieceIds))
                _activePieceIds = null;
        }

        /// <summary>阵亡标志顺序与开战时的红队一致。先收回凭据再结算，防止重复扣额。</summary>
        public static bool FinishBattle(IReadOnlyList<int> binding, bool won, IReadOnlyList<bool> fallen)
        {
            if (binding == null || !ReferenceEquals(binding, _activePieceIds)
                || fallen == null || fallen.Count != binding.Count)
                return false;

            _activePieceIds = null;
            if (!won)
            {
                LastBattle = _run.ResolveDefeat();
                return true;
            }

            var ids = new List<int>();
            for (int i = 0; i < fallen.Count; i++)
                if (fallen[i])
                    ids.Add(binding[i]);

            LastBattle = _run.ResolveVictory(ids);
            _run.PrepareNextRoute();
            if (_preview)
                return true;

            if (_run.CurrentStageIndex == 0)
                TryRecordMilestone(RoguelikeMilestone.ClearFirstLevel, out _);
            if (LastBattle.ReviveQuotaSpent > 0)
                TryRecordMilestone(RoguelikeMilestone.FirstReviveSpent, out _);
            if (_run.IsCurrentBossLevel)
                TryRecordMilestone(RoguelikeMilestone.DefeatChapterBoss, out _);
            if (_run.RunComplete)
                TryRecordMilestone(RoguelikeMilestone.CompleteRun, out _);
            return true;
        }

        /// <summary>当前是否有活跃的肉鸽局（<see cref="StartNewRun"/> 后或访问 <see cref="Run"/> 后为真）。</summary>
        public static bool HasActiveRun => _run != null;

        /// <summary>当前肉鸽局状态（懒创建默认开局）。</summary>
        public static RoguelikeRunState Run
        {
            get
            {
                if (_run == null)
                    _run = new RoguelikeRunState(DefaultSeed);

                return _run;
            }
        }

        /// <summary>局外解锁进度（懒创建默认解锁池）。</summary>
        public static RoguelikeUnlockState Unlocks
        {
            get
            {
                if (_unlocks == null)
                    _unlocks = RoguelikeUnlockState.CreateDefault();

                return _unlocks;
            }
        }

        /// <summary>开始一局新肉鸽局并替换当前局状态。</summary>
        public static RoguelikeRunState StartNewRun(int seed = DefaultSeed)
        {
            AbandonRun();
            _run = new RoguelikeRunState(seed);
            return _run;
        }

        /// <summary>放弃当前局（清空局内状态，不动局外解锁）。</summary>
        public static void AbandonRun()
        {
            _preview = false;
            _battleRequested = false;
            _activePieceIds = null;
            LastBattle = null;
            _run = null;
        }

        /// <summary>从解码字符串恢复局外解锁进度；解码失败保持原状态并返回 false。</summary>
        public static bool TryLoadUnlocks(string raw)
        {
            if (!RoguelikeUnlockCodec.TryDecode(raw, out RoguelikeUnlockState decoded))
                return false;

            _unlocks = decoded;
            return true;
        }

        /// <summary>把当前局外解锁进度编码成可写档字符串。</summary>
        public static string SaveUnlocks()
        {
            return RoguelikeUnlockCodec.Encode(Unlocks);
        }

        /// <summary>记录一个局外里程碑并发放解锁包。</summary>
        public static bool TryRecordMilestone(RoguelikeMilestone milestone, out RoguelikeMilestoneResult result)
        {
            return Unlocks.TryRecordMilestone(milestone, out result);
        }

        /// <summary>清空全部静态状态（测试隔离 / 重开档）。</summary>
        public static void Reset()
        {
            AbandonRun();
            _unlocks = null;
        }

        /// <summary>
        /// 关闭 Domain Reload 时静态字段不会自动清空，进入播放前强制重置。
        /// 由唯一入口 <c>Core/GameEntryPoint</c> 调度。
        /// </summary>
        [GameBootstrap(GameBootstrapPhase.ResetStatics, order: 35)]
        internal static void ResetStatics()
        {
            Reset();
        }
    }
}
