using CheckersBrawl.Battle.Levels;
using CheckersBrawl.Combat;
using CheckersBrawl.Core;

namespace CheckersBrawl.Battle
{
    /// <summary>一场同机系列赛的纯内存流程；选场、对局凭据和胜负都不进入闯关或存档。</summary>
    public sealed class HotSeatSeries
    {
        public enum Phase { Off, Choosing, Reserved, Playing, Finished }

        public Phase Current { get; private set; }
        public int Level { get; private set; }
        public int RedWins { get; private set; }
        public int BlueWins { get; private set; }
        public int Draws { get; private set; }
        public bool Active => Current != Phase.Off;

        public void Begin()
        {
            Clear();
            Current = Phase.Choosing;
        }

        public bool Reserve(int level)
        {
            if (Current != Phase.Choosing || level <= 0) return false;
            Level = level;
            Current = Phase.Reserved;
            return true;
        }

        public bool OwnsBattle(int level) => activeRound() && Level == level;

        bool activeRound() => Current == Phase.Reserved || Current == Phase.Playing || Current == Phase.Finished;

        public bool BeginBattle(int level)
        {
            if (!OwnsBattle(level)) return false;
            Current = Phase.Playing;
            return true;
        }

        public bool Score(MatchOutcome result)
        {
            if (Current != Phase.Playing) return false;
            switch (result)
            {
                case MatchOutcome.Team0Win: RedWins++; break;
                case MatchOutcome.Team1Win: BlueWins++; break;
                case MatchOutcome.Draw: Draws++; break;
                default: return false;
            }
            Current = Phase.Finished;
            return true;
        }

        public void ChooseMap()
        {
            if (!Active) return;
            Level = 0;
            Current = Phase.Choosing;
        }

        public void Clear()
        {
            Current = Phase.Off;
            Level = RedWins = BlueWins = Draws = 0;
        }
    }

    /// <summary>同机双人入口与既有场景路由的接线；所有移动、命中、回合和胜负继续使用同一战斗。</summary>
    public static class HotSeatSession
    {
        static readonly HotSeatSeries Series = new HotSeatSeries();
        static bool _subscribed;
        public static bool Active => Series.Active;
        public static bool InMatch => Series.OwnsBattle(Series.Level);
        public static int RedWins => Series.RedWins;
        public static int BlueWins => Series.BlueWins;
        public static int Draws => Series.Draws;
        public static bool OwnsBattle(int level) => Series.OwnsBattle(level);

        public static void OpenMapChoice()
        {
            if (!_subscribed)
            {
                _subscribed = true;
                EventBus.Subscribe(BattleEvents.BattleStarted, BeginBattle);
                EventBus.Subscribe(BattleEvents.MatchFinished, Score);
                EventBus.Subscribe(SceneEvents.SceneLoadCompleted, OnScene);
            }
            if (!Series.Active) Series.Begin();
        }

        public static bool TryStart(int level)
        {
            var loader = SceneLoader.Instance;
            if (loader == null || loader.IsLoading || Series.Current != HotSeatSeries.Phase.Choosing ||
                !PendingLevel.SetPending(level) || !Series.Reserve(level))
                return false;

            if (loader.TryChangeScene(SceneNames.Battle, OnLoad)) return true;
            OnLoad(false);
            return false;

            void OnLoad(bool loaded)
            {
                if (loaded) return;
                Series.ChooseMap();
                PendingLevel.ClearPending();
            }
        }

        public static void Exit()
        {
            if (!Series.Active) return;
            if (InMatch) PendingLevel.ClearPending();
            Series.Clear();
        }

        static void BeginBattle(BattleStartedPayload payload) => Series.BeginBattle(payload.LevelNumber);

        static void Score(MatchFinishedPayload payload)
        {
            if (!payload.Team1IsAi) Series.Score((MatchOutcome)payload.Outcome);
        }

        static void OnScene(string scene)
        {
            if (!Series.Active) return;
            if (scene == SceneNames.LevelSelect)
            {
                if (InMatch) PendingLevel.ClearPending();
                Series.ChooseMap();
            }
            else if (scene != SceneNames.Battle) Exit();
        }

        [GameBootstrap(GameBootstrapPhase.ResetStatics, order: 21)]
        internal static void Reset()
        {
            if (_subscribed)
            {
                EventBus.Unsubscribe(BattleEvents.BattleStarted, BeginBattle);
                EventBus.Unsubscribe(BattleEvents.MatchFinished, Score);
                EventBus.Unsubscribe(SceneEvents.SceneLoadCompleted, OnScene);
            }
            _subscribed = false;
            Series.Clear();
        }
    }
}
