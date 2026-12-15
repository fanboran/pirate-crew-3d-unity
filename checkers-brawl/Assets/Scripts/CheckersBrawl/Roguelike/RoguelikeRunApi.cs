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
            _run = new RoguelikeRunState(seed);
            return _run;
        }

        /// <summary>放弃当前局（清空局内状态，不动局外解锁）。</summary>
        public static void AbandonRun()
        {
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
            _run = null;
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
