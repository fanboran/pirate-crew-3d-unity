using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Levels;
using CheckersBrawl.Combat;
using CheckersBrawl.Core;
using CheckersBrawl.Data;
using CheckersBrawl.Roguelike;
using CheckersBrawl.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;

namespace CheckersBrawl.Tests
{
    /// <summary>生产玩家入口的自然章节探针；输局也是结果，但不是通关。</summary>
    public sealed partial class NaturalRoguelikeChapterTests
    {
        const string Enable = "PC3D_NATURAL_ROGUE";
        const string PolicyOverride = "PC3D_NATURAL_ROGUE_POLICY";
        const string BossDoorOverride = "PC3D_NATURAL_ROGUE_BOSS_DOOR";
        const string RequireClear = "PC3D_NATURAL_ROGUE_REQUIRE_CLEAR";
        const int DefaultSeed = 70232;
        const float MaxBattleSeconds = 110f;
        const float MaxBattleRealSeconds = 55f;
        const int MaxTeamTurns = 42;

        // 只在显式连打观察时采样。Unity 加速循环的自然时钟、固定物理钟和机器
        // 墙钟各自有不同含义：不能把主机挂起、极慢帧当成棋子卡死，也不因此续时。
        sealed class StagePacing
        {
            readonly int _map;
            readonly double _start, _fixedStart, _utcStart, _reportInterval;
            double _wall, _physics, _scaled, _unscaled, _lastFrameWall, _maxGap, _nextReport;
            bool _closed;
            int _frames;

            public StagePacing(int map)
            {
                _map = map;
                _start = _wall = _lastFrameWall = Time.realtimeSinceStartupAsDouble;
                _fixedStart = _physics = Time.fixedTimeAsDouble;
                _scaled = Time.timeAsDouble;
                _unscaled = Time.unscaledTimeAsDouble;
                _utcStart = DateTime.UtcNow.Ticks * 1e-7;
                _frames = Time.frameCount;
                _reportInterval = RoguelikeRunApi.Run?.CurrentChapter == 3 ? 2.0 : 12.0;
                _nextReport = _reportInterval;
            }

            public IEnumerator EveryFrame(BattleController board, BattleInteractionController input)
            {
                while (board != null && input != null)
                {
                    yield return null;
                    if (board != null && input != null) AtFrame(board, input);
                }
            }

            public void AtFrame(BattleController board, BattleInteractionController input, bool final = false)
            {
                if (_closed) return;
                _closed = final;
                double now = Time.realtimeSinceStartupAsDouble;
                _maxGap = Math.Max(_maxGap, now - _lastFrameWall);
                _lastFrameWall = now;
                double span = now - _wall;
                if (!final && span < 1.0) return;
                double sim = Time.fixedTimeAsDouble, elapsed = now - _start;
                if (final || _maxGap > .60 || (sim - _physics) < span * .45 || elapsed >= _nextReport)
                {
                    Debug.Log($"[RunPacing] map={_map} wall={elapsed:F3} utc={DateTime.UtcNow.Ticks * 1e-7 - _utcStart:F3} " +
                        $"sim={sim - _fixedStart:F3} frames={Time.frameCount - _frames} maxGap={_maxGap:F3} " +
                        $"sample={span:F3}/{Time.unscaledTimeAsDouble - _unscaled:F3}/{sim - _physics:F3} " +
                        $"dt={Time.deltaTime:F6} realDt={Time.unscaledDeltaTime:F6} scale={Time.timeScale:F3} " +
                        $"scaledAdvance={Time.timeAsDouble - _scaled:F3} paused={BattlePause.IsPaused} " +
                        $"limit={Time.maximumDeltaTime:F3} capture={Time.captureFramerate} focus={Application.isFocused} " +
                        $"frame={Time.frameCount} fixed={sim:F3} utcAt={DateTime.UtcNow:HH:mm:ss.fff} " +
                        $"team={board.CurrentTeam?.TeamIndex} state={input.State} moving={board.IsAnythingActive()} end={final}");
                    _nextReport = elapsed + _reportInterval;
                }
                _wall = now;
                _physics = sim;
                _scaled = Time.timeAsDouble;
                _unscaled = Time.unscaledTimeAsDouble;
                _frames = Time.frameCount;
                _maxGap = 0;
            }
        }

        string _previousSaveRoot;
        bool _isolated;
        AimMode _previousAim;
        float _previousScale;
        UnityEngine.Random.State _previousRandom;
        int _seed, _bossDoor;
        bool _crownPolicy, _tacticalPolicy, _requireClear, _fullRun, _armorBoots;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _fullRun = TestContext.CurrentContext.Test.MethodName == nameof(PlayerInput_FullRunReportsNaturalOutcomeAndRestarts);
            bool concede = TestContext.CurrentContext.Test.MethodName ==
                nameof(PlayerInput_ConcedeRequiresConfirmationAndRestartsWithoutOldOffers);
            bool polarOpening = TestContext.CurrentContext.Test.MethodName ==
                nameof(PlayerInput_PolarEliteOpeningComparesFirstBlueReply);
            bool polarSlice = TestContext.CurrentContext.Test.MethodName ==
                nameof(PlayerInput_ThirdChapterPolarSliceReportsSideStep);
            string optIn = polarSlice ? EnablePolarSlice : polarOpening ? EnablePolarOpening
                : concede ? EnableConcede : _fullRun ? EnableFullRun : Enable;
            if (Environment.GetEnvironmentVariable(optIn) != "1")
                Assert.Ignore(optIn + "=1 才执行自然冒险长测。");

            string policy = Environment.GetEnvironmentVariable(PolicyOverride);
            Assert.IsTrue(string.IsNullOrEmpty(policy) || policy == "baseline" || policy == "crown" || policy == "tactical",
                PolicyOverride + " 只接受 baseline、crown 或 tactical");
            _tacticalPolicy = policy == "tactical";
            _armorBoots = _fullRun && _tacticalPolicy &&
                Environment.GetEnvironmentVariable("PC3D_NATURAL_ROGUE_ARMOR_BOOTS") == "1";
            _crownPolicy = _tacticalPolicy || policy == "crown" || (_fullRun && string.IsNullOrEmpty(policy));
            string bossDoor = Environment.GetEnvironmentVariable(BossDoorOverride);
            Assert.IsTrue(string.IsNullOrEmpty(bossDoor) || bossDoor == "1" || bossDoor == "2",
                BossDoorOverride + " 只接受 1 或 2");
            _bossDoor = bossDoor == "2" ? 2 : bossDoor == "1" ? 1 : 0;
            string requireClear = Environment.GetEnvironmentVariable(RequireClear);
            Assert.IsTrue(string.IsNullOrEmpty(requireClear) || requireClear == "0" || requireClear == "1",
                RequireClear + " 只接受 0 或 1");
            _requireClear = requireClear == "1";

            Assert.IsTrue(Application.isBatchMode, "此冒险探针须在独立 batch 进程执行，避免接触现有存档");
            HeadlessFrustumNoise.Suppress();
            _previousScale = Time.timeScale;
            _previousRandom = UnityEngine.Random.state;
            yield return SceneFlowTests.LoadBootstrapperFresh();
            yield return SceneFlowTests.WaitForService<SceneLoader>();
            yield return SceneFlowTests.WaitForService<SaveManager>();
            yield return SceneFlowTests.WaitForScene(SceneNames.MainMenu);
            yield return SceneFlowTests.WaitForTransitionEnd();

            Assert.IsFalse(RoguelikeRunApi.HasPlayerRun, "只在隔离的无头验证会话运行，不覆盖既有冒险");
            Assert.IsNotNull(_fullRunStartupSaveRoot, "启动期临时目录未挂载，不读默认存档");
            Assert.AreEqual(_fullRunStartupSaveRoot, SaveManager.Instance.SaveRootPath);
            _previousSaveRoot = SaveManager.Instance.SaveRootPath;
            _previousAim = AimSettings.Mode;
            SaveManager.Instance.SaveRootPath = Path.Combine(Path.GetTempPath(), "pc3d-rogue-natural-" + Guid.NewGuid().ToString("N"));
            _isolated = true;
            RoguelikeRunApi.Reset();
            RoguelikeUnlockStore.Install();
            PendingLevel.ClearPending();
            AimSettings.SetCached(AimMode.Point);
            _seed = IntEnv("PC3D_NATURAL_ROGUE_SEED", DefaultSeed);
            UnityEngine.Random.InitState(_seed);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_isolated)
            {
                BattleApi.ForceResume();
                Time.timeScale = _previousScale;
                AimSettings.SetCached(_previousAim);
                UnityEngine.Random.state = _previousRandom;
                RoguelikeRunApi.Reset();
                PendingLevel.ClearPending();
                if (SaveManager.Instance != null) SaveManager.Instance.SaveRootPath = _previousSaveRoot;
                _isolated = false;
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator PlayerInput_ChapterOneReportsNaturalOutcome()
        {
            yield return EnterModeAndSeed();
            RoguelikeRunState run = RoguelikeRunApi.Run;
            var wins = new List<int>();
            for (int stage = 1; stage <= RoguelikeRules.BossLevelWithinChapter; stage++)
            {
                Assert.AreEqual(1, run.CurrentChapter);
                Assert.AreEqual(stage, run.CurrentLevel);
                int map = run.CurrentMapNumber;
                var result = new BattleTrace(_seed, run, false);
                yield return PlayFromRealButton(result);
                if (result.Outcome != MatchOutcome.Team0Win)
                {
                    Assert.AreEqual(MatchOutcome.LevelFailed, result.Outcome, result.Report("未经识别的冒险结算"));
                    Assert.IsTrue(run.RunFailed && run.RunComplete, result.Report("真实败退没有结束冒险"));
                    Assert.IsFalse(run.HasPendingLoot || run.HasPendingRoute || run.WorkshopPending,
                        result.Report("真实败退后出现了下一门或奖励"));
                    yield return ReturnThroughResult();
                    yield return Wait(() => FindRow("EnterRunBattle") != null, "败退后没有重新闯关的入口");
                    string loss = result.Report("CHAPTER_ONE_NOT_CLEARED 自然败退；此前胜图=" + string.Join(",", wins));
                    if (_requireClear) Assert.Fail(loss);
                    Debug.Log(loss);
                    yield break;
                }
                if (stage == RoguelikeRules.BossLevelWithinChapter)
                    Assert.Zero(result.Battle.CrownsLeft, result.Report("首领战结束仍有蓝冠在场"));

                wins.Add(map);
                yield return ReturnThroughResult();
                Assert.IsTrue(run.HasPendingLoot, result.Report("自然胜利没有回到真实战利品"));
                Assert.IsTrue(run.HasPendingRoute, result.Report("自然胜利没有生成下一站"));
                yield return ClaimVisibleLoot(run, tactical: _tacticalPolicy);
                if (stage == RoguelikeRules.BossLevelWithinChapter)
                {
                    Assert.AreEqual(RoguelikeRules.BossLevelWithinChapter, wins.Count);
                    Assert.AreEqual(2, run.RouteTargetChapter, "首领胜利应通往下一章，不是直接注入进度");
                    Assert.AreEqual(1, run.RouteTargetLevel);
                    Assert.AreEqual(1, result.InitialBlueCrowns, result.Report("章一首领必须是真实蓝冠局"));
                    Debug.Log("[RogueNatural] CHAPTER_ONE_CLEARED 章一从玩家发射入口完成，地图序列=" + string.Join(",", wins));
                    break;
                }

                yield return ChooseVisibleNextDoor(run);
            }
        }

        [UnityTest]
        public IEnumerator PlayerInput_NaturalDefeatExposesFreshRestartWithoutOldLoot()
        {
            yield return EnterModeAndSeed();
            RoguelikeRunState before = RoguelikeRunApi.Run;
            var failed = new BattleTrace(_seed, before, true);
            yield return PlayFromRealButton(failed);
            Assert.AreEqual(MatchOutcome.LevelFailed, failed.Outcome, failed.Report("过回合策略未能产生真实败退"));
            Assert.IsTrue(before.RunFailed && before.RunComplete, failed.Report("真实失败没有终止冒险"));
            Assert.IsFalse(before.HasPendingLoot || before.HasPendingRoute || before.WorkshopPending);
            Assert.AreEqual(0, failed.PlayerShots, "失败探针只能合法结束回合，不能直接伤害队友");
            yield return ReturnThroughResult();

            yield return Wait(() => FindRow("EnterRunBattle") != null, "自然失败无可用的新开局按钮");
            ClickRow("EnterRunBattle");
            yield return SceneFlowTests.WaitForScene(SceneNames.Battle);
            yield return SceneFlowTests.WaitForTransitionEnd();
            var battle = UnityEngine.Object.FindObjectOfType<BattleController>();
            Assert.NotNull(battle);
            Assert.IsTrue(battle.IsPlayerRunBattle, "重开按钮必须进入冒险，不是自由战");
            RoguelikeRunState restarted = RoguelikeRunApi.Run;
            Assert.AreNotSame(before, restarted, "失败后不能污染新局");
            Assert.IsFalse(restarted.RunFailed || restarted.HasPendingLoot || restarted.HasPendingRoute);
            Assert.AreEqual(1, restarted.CurrentChapter);
            Assert.AreEqual(1, restarted.CurrentLevel);
            Assert.AreEqual(RoguelikeRules.InitialReviveQuota, restarted.ReviveQuota);
            Assert.AreEqual(RoguelikeRules.InitialPieceCount, restarted.PieceCount);
            Assert.IsTrue(battle.GetTeam(0).Characters.All(c => c != null && c.Alive));
            Debug.Log("[RogueNatural] 自然失败后真实重开：旧 seed=" + _seed + "，新 seed=" + restarted.Seed);
        }

        IEnumerator EnterModeAndSeed()
        {
            var menu = UnityEngine.Object.FindObjectOfType<MainMenuController>();
            Click(SerializedButton(menu, "battleButton"), "主菜单战斗入口");
            yield return SceneFlowTests.WaitForScene(SceneNames.LevelSelect);
            yield return SceneFlowTests.WaitForTransitionEnd();
            yield return Wait(() => FindRow("EnterRunBattle") != null, "没有进入冒险的 Run 按钮");

            var maps = PendingLevel.RunMaps();
            Assert.IsNotEmpty(maps);
            // 与按钮同一个公开 StartNewRun 命令，仅把系统时钟 seed 换为可复现值；从未写阶段或战果。
            RoguelikeRunApi.StartNewRun(_seed, maps);
            UnityEngine.Object.FindObjectOfType<LevelSelectController>().Refresh();
            yield return null;
            Debug.Log("[RogueNatural] 开局 seed=" + _seed + " policy=" + (_tacticalPolicy ? "tactical" : _crownPolicy ? "crown" : "baseline")
                + " bossDoor=" + (_bossDoor == 0 ? "跟随路线策略" : _bossDoor.ToString())
                + " requireClear=" + _requireClear + " routePool=" + string.Join(",", maps));
        }

        IEnumerator PlayFromRealButton(BattleTrace trace, int maxRedTurns = 0)
        {
            yield return Wait(() => FindRow("EnterRunBattle") != null, trace.Report("没有可点击的冒险出战"));
            bool prepared = UsePreparation && RoguelikeRunApi.Run.CurrentStageIndex == 1;
            if (prepared)
            {
                yield return PrepareOneBattle(RoguelikeRunApi.Run);
                yield return TradeClick("EnterRunBattle");
            }
            else ClickRow("EnterRunBattle");
            yield return SceneFlowTests.WaitForScene(SceneNames.Battle);
            yield return SceneFlowTests.WaitForTransitionEnd();
            var battle = UnityEngine.Object.FindObjectOfType<BattleController>();
            var input = UnityEngine.Object.FindObjectOfType<BattleInteractionController>();
            var turns = UnityEngine.Object.FindObjectOfType<TurnManager>();
            Assert.NotNull(battle);
            Assert.NotNull(input);
            Assert.NotNull(turns);
            Assert.IsTrue(battle.IsPlayerRunBattle, trace.Report("出战按钮没有绑定真实冒险"));
            Assert.AreEqual(trace.Map, battle.LevelNumber, trace.Report("选门没有锁定实际地图"));
            Assert.IsFalse(battle.GetTeam(0).AiControlled, "红队必须仍是玩家控制，不能走 AI 发射执行入口");
            Assert.IsTrue(battle.GetTeam(1).AiControlled);

            if (prepared) VerifyOneBattlePreparation(RoguelikeRunApi.Run);
            trace.Battle = battle;
            trace.InitialBlueCrowns = battle.CrownsLeft;
            bool huntCrown = _crownPolicy && battle.Objective.EnemyCrowns > 0;
            if (_fullRun)
                VerifyFullRunEntrance(trace);
            else if (trace.IsBoss)
            {
                Assert.AreEqual(1, trace.InitialBlueCrowns, trace.Report("章一首领战应有一顶真实蓝冠"));
                var blue = battle.GetTeam(1);
                trace.Crowns = new[] { blue.Captain() ?? blue.FirstAlive() };
            }
            trace.Log("入场 " + trace.Board() + (trace.IsBoss
                ? $" 蓝冠={string.Join(",", trace.Crowns.Select(c => c.CrewId))} 保护红首={battle.Objective.GuardFirst}"
                    + $" 策略={(huntCrown ? "crown" : "baseline")}"
                : ""));
            trace.Subscribe();
            if (maxRedTurns > 0)
                Debug.Log(trace.Report($"POLAR_SLICE_LIVE 本场真实玩家出战；至多 {maxRedTurns} 个红回合"));
            float original = Time.timeScale;
            Time.timeScale = Mathf.Clamp(IntEnv("PC3D_NATURAL_ROGUE_SPEED", 4), 1, 5);
            float localStart = Time.fixedTime, realStart = Time.realtimeSinceStartup;
            // 仅观察普通长残局结束后的真实解锁/下一局。保留原 110s 判据，超时必须单独报红。
            bool observeToEnd = maxRedTurns == 0 && RunChoices && !_requireClear &&
                Environment.GetEnvironmentVariable("PC3D_NATURAL_OBSERVE_OVERTIME") == "1";
            var pacing = (_fullRun || maxRedTurns > 0) && Environment.GetEnvironmentVariable("PC3D_NATURAL_PACING") == "1"
                ? new StagePacing(trace.Map) : null;
            bool flaggedSlow = false;
            var policy = new PlayerPolicy(huntCrown, trace.Crowns, trace.ProtectedRed);
            // A/B: leave CROWN_OPENING unset for the tactical control; set it to 1 for
            // the same run/route/clock with the first-turn guard option. Use the real
            // blue countermove and live crown position, not the floor preview, as evidence.
            bool crownOpening = Environment.GetEnvironmentVariable("PC3D_NATURAL_ROGUE_CROWN_OPENING") == "1";
            bool shotFirst = _tacticalPolicy && Environment.GetEnvironmentVariable("PC3D_NATURAL_ROGUE_SHOT_FIRST") == "1";
            // When comparing a known forward route, don't change how its proven early
            // chapters gather the target. This gates the probe, not player mechanics.
            bool lateControlsOnly = _fullRun &&
                Environment.GetEnvironmentVariable("PC3D_NATURAL_ROGUE_LATE_VIEW") == "1";
            bool advancedView = !lateControlsOnly || RoguelikeRunApi.Run.CurrentChapter == RoguelikeRules.ChapterCount;
            bool allowSideStep = advancedView && shotFirst &&
                Environment.GetEnvironmentVariable("PC3D_NATURAL_ROGUE_SIDE_STEP") == "1";
            bool rearSupport = crownOpening && Environment.GetEnvironmentVariable("PC3D_NATURAL_ROGUE_REAR_SUPPORT") == "1";
            bool bootsFocus = shotFirst && _armorBoots && trace.ProtectedRed != null &&
                ShellAndBootsAt(0);
            // 对照组不变；实验组只把原来一次居中重试换成看另一队已公开的单位栏。
            bool seekByTab = allowSideStep || (advancedView && shotFirst && (RunChoices || maxRedTurns > 0) &&
                Environment.GetEnvironmentVariable("PC3D_NATURAL_ROGUE_ENEMY_TAB") == "1");
            if (lateControlsOnly)
                trace.Log(advancedView ? "晚章对照：血条取景与可选侧移从第三章启用"
                    : "晚章对照：本章保留原居中取景，不启血条侧移");
            bool tryEnemyBar = bootsFocus || seekByTab;
            bool refindByBar = seekByTab &&
                Environment.GetEnvironmentVariable("PC3D_NATURAL_ROGUE_REFIND_BAR") == "1";
            int nextBlueSlot = 0;
            bool readContour = allowSideStep || (tryEnemyBar &&
                Environment.GetEnvironmentVariable("PC3D_NATURAL_ROGUE_VISIBLE_SILHOUETTE") == "1");
            var tactical = _tacticalPolicy
                ? new TacticalPlayerPolicy(trace.Crowns, trace.ProtectedRed, crownOpening, shotFirst, rearSupport, _armorBoots, readContour)
                : null;
            if (shotFirst) trace.Log("战术对照：实攻优先，落地后按同棋当前视图重选");
            if (rearSupport && tactical != null)
                trace.Log("护冠对照：查看身后的可见宽面，只测试玩家可尝试的判断，不保证接住真实击退");
            bool checkedLoadout = false;
            int refocusTurn = -1;
            int reportedBootsTurn = -1;
            int scoutTurn = -1;
            int sideStepTurn = -1;
            CrewBase sideStepActor = null;
            Vector3 sideStepStart = default;
            bool sideStepLandingReported = false, sideStepLanded = false;
            bool scoutEnabled = Environment.GetEnvironmentVariable("PC3D_NATURAL_ROGUE_NO_SCOUT") != "1";
            CameraMouseAdapter cameraMouse = null;
            Coroutine paceObserver = pacing == null ? null : battle.StartCoroutine(pacing.EveryFrame(battle, input));
            Coroutine projectileObserver = _fullRun && !trace.PassOnly
                ? battle.StartCoroutine(ObserveStalledProjectile(battle, input, trace)) : null;
            try
            {
                if (tactical != null && !trace.PassOnly)
                {
                    var configuredCamera = typeof(BattleInteractionController).GetField("battleCamera",
                        BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(input);
                    Assert.NotNull(Camera.main, "正式战斗没有可投影的主相机");
                    Assert.AreSame(Camera.main, configuredCamera, "探针和玩家必须经过相同镜头射线");
                    Assert.That(Time.fixedDeltaTime, Is.EqualTo(LevelGeometry.FrameSeconds).Within(.0001f),
                        "切图不得改变真实 25Hz 物理步长");
                    cameraMouse = input.gameObject.AddComponent<CameraMouseAdapter>();
                    cameraMouse.Bind(input);
                    var hud = UnityEngine.Object.FindObjectOfType<BattleHud>();
                    Click(SerializedButton(hud, "overviewButton"), "先用实际远景观察两边落脚与空隙");
                    yield return new WaitForSecondsRealtime(.40f);
                }
                while (trace.Outcome == null)
                {
                    if (maxRedTurns > 0 && (trace.PolarSideStepShot.HasValue ||
                        battle.GetTeam(0).TotalTurnsTaken > maxRedTurns))
                    {
                        pacing?.AtFrame(battle, input, true);
                        Debug.Log(trace.Report(trace.PolarSideStepShot.HasValue
                            ? "POLAR_SLICE_RESOLVED 同棋实落后真实炮弹爆点"
                            : "POLAR_SLICE_NO_FOLLOWUP 窗口用尽，没有证实同棋实落续攻"));
                        yield break; // Do not pretend this slice ended the battle.
                    }
                    if (observeToEnd && !flaggedSlow && Time.fixedTime - localStart > MaxBattleSeconds)
                    {
                        flaggedSlow = true;
                        Debug.Log($"[RunChoices] OVERTIME map={trace.Map} 超过标准 {MaxBattleSeconds}s；只观察后续，不算节奏通过");
                    }
                    if (Time.fixedTime - localStart > MaxBattleSeconds * (observeToEnd ? 2 : 1) ||
                        Time.realtimeSinceStartup - realStart > MaxBattleRealSeconds * (observeToEnd ? 2 : 1) ||
                        battle.GetTeam(0).TotalTurnsTaken + battle.GetTeam(1).TotalTurnsTaken > MaxTeamTurns)
                    {
                        pacing?.AtFrame(battle, input, true);
                        // Capture the precise live blocker, without altering motion or forcing a turn.
                        trace.Log("截止棋子 " + string.Join(" | ", battle.AllCrews.Where(c => c != null && c.Alive)
                            .Select(c => $"{c.CrewId}@{c.transform.position:F5} v={c.CurrentVelocity:F5} grounded={c.IsGrounded}")));
                        trace.Log("截止投掷 " + string.Join(" | ", battle.AllProjectiles.Where(p => p != null)
                            .Select(p => $"{p.WeaponId}@{p.transform.position:F6} active={p.IsInFlight}")));
                        trace.Log($"其他锁 field={battle.IsFieldWeaponActive} split={battle.IsCherrySplitActive} " +
                            $"supply={battle.Supplies?.Busy} operation={input.IsOperationActive} team={battle.CurrentTeam?.TeamIndex} " +
                            $"appElapsed={Time.realtimeSinceStartup - realStart:F2} gameElapsed={Time.fixedTime - localStart:F2}");
                        Assert.Fail(trace.Report("自然战未收束；行动态=" + input.State + " 活动=" + battle.IsAnythingActive()));
                    }

                    if (battle.IsMatchOver || battle.CurrentTeam != battle.GetTeam(0) || battle.CurrentTeam.IsTurnComplete ||
                        battle.IsAnythingActive() || input.State == InteractionState.Executing || input.IsOperationActive)
                    {
                        yield return null;
                        continue;
                    }

                    if (trace.PassOnly)
                    {
                        var alive = battle.GetTeam(0).FirstAlive();
                        if (alive != null && (input.SelectedCharacter == alive || input.SelectUnit(alive))) BattleApi.EndGo();
                        else Assert.Fail(trace.Report("红队合法结束回合前无法选中一枚存活棋子"));
                        yield return null;
                        continue;
                    }

                    bool canAct = tactical != null ? tactical.TryChoose(battle, out var cmd) : policy.TryChoose(battle, out cmd);
                    var team = battle.CurrentTeam;
                    int turnNumber = team.TotalTurnsTaken;
                    bool sideStepCommand = false;
                    if (sideStepActor != null && turnNumber != sideStepTurn)
                    {
                        trace.Log($"侧移未在原回合形成真实续攻：棋子={sideStepActor.CrewId}");
                        sideStepActor = null;
                    }
                    if (sideStepActor != null && !sideStepLandingReported)
                    {
                        sideStepLandingReported = true;
                        Vector3 shift = sideStepActor.transform.position - sideStepStart;
                        float moved = new Vector2(shift.x, shift.z).magnitude;
                        sideStepLanded = sideStepActor.Alive && sideStepActor.IsGrounded && moved >= 2.5f &&
                            team.SelectedCharacter == sideStepActor && sideStepActor.CurrentAction.CanShoot &&
                            CrewPhysicsRules.HasGroundSupport(battle.PhysicsWorld, sideStepActor.PhysicsCenter,
                                sideStepActor.WorldHalfExtents, sideStepActor.CrewId);
                        trace.Log($"侧移实落：棋子={sideStepActor.CrewId} 横移={moved:F2}m " +
                            $"位置={sideStepActor.transform.position:F2} 有承托且可同棋出手={sideStepLanded}");
                    }
                    if (_armorBoots && reportedBootsTurn != turnNumber && tactical?.GuardFollowupDeclined == true)
                    {
                        reportedBootsTurn = turnNumber;
                        trace.Log("甲靴护冠已落稳，仍可二跳；原视图没有显著更安全的合法落脚，改找同棋出手");
                    }
                    if (tactical != null && scoutEnabled && scoutTurn != turnNumber &&
                        (team.SelectedCharacter == null || TurnRules.CanSwitchSelection(team.SelectedCharacter.CurrentAction) ||
                         (shotFirst && team.SelectedCharacter.CurrentAction.CanShoot)) &&
                        !cmd.GuardOpening && tactical.VisibleAttackScore <= 0f && (!canAct || cmd.Jump))
                    {
                        // A/B from 70232: on the same sixth red turn, R47 found a real dynamite shot
                        // after viewing the other bank; R55 locked a different actor with an empty
                        // jump first. Missing view is not evidence that the jump is the only move.
                        scoutTurn = turnNumber;
                        float beforeSurvey = tactical.ChosenScore;
                        var visit = new SurveyView();
                        yield return ScoutVisibleFarBank(cameraMouse, battle, visit, shotFirst);
                        bool surveyed = tactical.TryChoose(battle, out Command scanned, survey: true);
                        float after = tactical.ChosenScore;
                        if (surveyed && tactical.VisibleAttackScore > 0f && !scanned.Jump &&
                            (shotFirst || after > beforeSurvey + .01f))
                        {
                            cmd = scanned;
                            canAct = true;
                            trace.Log(shotFirst
                                ? $"侦察发现实攻 {after:F1}，原视图仅有移位或结束：{cmd}"
                                : $"侦察后实看出手胜过原跳/结束 {beforeSurvey:F1}→{after:F1}：{cmd}");
                        }
                        else if (shotFirst && surveyed && scanned.Jump && after > beforeSurvey + .01f)
                        {
                            cmd = scanned;
                            canAct = true;
                            trace.Log($"侦察后有更好落脚 {beforeSurvey:F1}→{after:F1}：{cmd}");
                        }
                        else
                        {
                            trace.Log($"侦察未增加有收益的实际出手（原 {beforeSurvey:F1}，侦察 {after:F1}）；复看原视野");
                            yield return DepartSurvey(cameraMouse, visit);
                            // Re-pick after normal camera motion. Never fulfil a stale command's pixel.
                            canAct = tactical.TryChoose(battle, out cmd);
                        }
                    }
                    if (!canAct)
                    {
                        if (tactical != null && refocusTurn != battle.CurrentTeam.TotalTurnsTaken)
                        {
                            refocusTurn = battle.CurrentTeam.TotalTurnsTaken;
                            var hud = UnityEngine.Object.FindObjectOfType<BattleHud>();
                            var beforeFocus = team.SelectedCharacter;
                            string visibleBefore = tryEnemyBar ? tactical.ReadableEnemyIds() : null;
                            bool cameraTrace = tryEnemyBar && Environment.GetEnvironmentVariable("PC3D_NATURAL_ROGUE_CAMERA_TRACE") == "1";
                            var driverBefore = cameraTrace ? UnityEngine.Object.FindObjectOfType<BattleCameraDriver>() : null;
                            Vector3 goalBefore = driverBefore != null ? driverBefore.GoalPosition : Vector3.zero;
                            var foe = tryEnemyBar && hud != null
                                ? FocusUnseenEnemy(hud, battle, tactical, seekByTab ? nextBlueSlot : 0)
                                : null;
                            if (seekByTab && foe != null)
                                nextBlueSlot = battle.GetTeam(1).IndexOf(foe) + 1;
                            float sinceClick = Time.realtimeSinceStartup;
                            Coroutine earlyFrame = null;
                            if (foe == null)
                            {
                                trace.Log("当前视角没有正收益动作；点真实居中，重新观察一次");
                                Click(SerializedButton(hud, "centerButton"), "真实玩家居中");
                            }
                            else
                            {
                                trace.Log($"远景与原视图没有正收益动作；真实点击未看清的蓝棋血条 id={foe.CrewId}，此前可见=[{visibleBefore}]");
                                if (cameraTrace)
                                {
                                    trace.Log($"蓝血条点击前目标={goalBefore:F3} 状态={input.State}");
                                    LogBloodbarFrame(trace, foe, sinceClick, "click");
                                    earlyFrame = battle.StartCoroutine(LogBloodbarEarlyFrame(trace, foe, sinceClick));
                                }
                            }
                            tactical.Accepted(); // view changed; previously unavailable buttons/points may now be reachable
                            yield return new WaitForSecondsRealtime(.35f);
                            if (foe != null)
                            {
                                Assert.AreSame(beforeFocus, team.SelectedCharacter, "点击血条只移动玩家镜头，不得换棋");
                                if (earlyFrame != null) battle.StopCoroutine(earlyFrame);
                                if (cameraTrace)
                                {
                                    LogBloodbarFrame(trace, foe, sinceClick, "0.35");
                                    trace.Log(tactical.DescribeFocusedEnemy(battle, foe));
                                }
                                string afterFocus = tactical.ReadableEnemyIds();
                                trace.Log($"血条取景后可见=[{afterFocus}]；下一帧按真实视口重选");
                                if (seekByTab)
                                    Debug.Log($"[EnemyTab] map={battle.LevelNumber} redTurn={refocusTurn} blue={foe.CrewId} 真实取景 [{visibleBefore}]→[{afterFocus}]");
                            }
                            continue;
                        }
                        if (allowSideStep && tactical != null && sideStepTurn != turnNumber)
                        {
                            sideStepTurn = turnNumber;
                            canAct = sideStepCommand = tactical.TryChooseSideStep(battle, out cmd, out string evidence);
                            trace.Log("侧移评估：" + evidence + (canAct ? "；" + cmd : "；不盲跳"));
                        }
                        if (!canAct)
                        {
                            var current = battle.GetTeam(0).SelectedCharacter ?? battle.GetTeam(0).FirstAlive();
                            Assert.IsTrue(current != null && (input.SelectedCharacter == current || input.SelectUnit(current)), trace.Report("无合法攻击，结束回合入口又拒绝"));
                            trace.Log(tactical == null ? "无安全出手，本回合结束" :
                                $"当前实际视图无可用操作；排除 {tactical.TriedOperations} 个已试棋子/武器后结束");
                            BattleApi.EndGo();
                            yield return null;
                            continue;
                        }
                    }

                    CrewBase remembered = refindByBar ? tactical?.RememberRivalAt(cmd) : null;
                    Assert.IsTrue(input.SelectedCharacter == cmd.Crew || input.SelectUnit(cmd.Crew), "玩家输入选棋被拒绝");
                    if (_fullRun && !checkedLoadout)
                    {
                        VerifyNativeDiceTray(trace, cmd.Crew);
                        checkedLoadout = true;
                    }
                    if (RunChoices && !prepared) cmd = UseCarriedDice(cmd, trace);
                    if (_fullRun && tactical == null && !cmd.Jump && !cmd.Die.HasValue && trace.DiceShots == 0 &&
                        cmd.Weapon == WeaponId.Cannonball && BattleApi.DiceCount(DieKind.D8) > 0)
                        cmd = new Command(cmd.Crew, cmd.Point, cmd.Weapon, die: DieKind.D8, tactic: "实际掷骰");

                    // Keep the historical probe as a control. New policy must pick an actual visible point.
                    if (tactical == null) input.ReviewPointAimWorldTarget = cmd.Point;
                    WeaponInstanceState dice = cmd.Die.HasValue ? BattleApi.CurrentDiceSet : null;
                    int diceAmmoBefore = dice?.AmmoRemaining ?? 0;
                    int firstCountBefore = cmd.Die.HasValue ? BattleApi.DiceCount(cmd.Die.Value) : 0;
                    DieKind? partner = null;
                    int partnerCountBefore = 0;
                    int usesBefore = cmd.Jump || cmd.Die.HasValue ? -1 : cmd.Crew.Inventory.CountUses(cmd.Weapon);
                    bool coin = !cmd.Jump && !cmd.Die.HasValue && cmd.Weapon == WeaponId.PiecesOfEight;
                    int coinsInHand = coin ? cmd.Crew.CoinThrowsRemaining : 0;
                    int packSize = coin && coinsInHand == 0
                        && BattleApi.Selection.Unit.TryGetWeaponSlot((int)WeaponId.PiecesOfEight, out var slot)
                        ? Mathf.Min(WeaponCatalog.Get(WeaponId.PiecesOfEight).MaxReuses, slot.UsesRemaining) : 0;
                    if (cmd.Jump) BattleApi.SelectThrowSelf();
                    else if (cmd.Die.HasValue)
                    {
                        Assert.IsTrue(BattleApi.SelectDie(cmd.Die.Value), trace.Report("骰组可见库存无法投掷"));
                        DieChoice chosen = BattleApi.SelectedDie;
                        Assert.NotNull(chosen);
                        if (chosen.NeedsPartner)
                        {
                            partner = DieOrder.Where(kind => BattleApi.PartnerCount(chosen, kind) > 0)
                                .Select(kind => (DieKind?)kind).FirstOrDefault();
                            Assert.IsTrue(partner.HasValue, trace.Report("连掷缺少合法的第二颗骰"));
                            partnerCountBefore = BattleApi.DiceCount(partner.Value);
                            Assert.IsTrue(BattleApi.SelectDie(partner.Value), trace.Report("实际连掷第二颗骰被拒绝"));
                        }
                    }
                    else
                        Assert.IsTrue(BattleApi.SelectWeapon((int)cmd.Weapon), "真实库存无法装备 " + cmd.Weapon);

                    if (tactical != null)
                    {
                        // Compare the operation's finished HUD, not the old browsing layer or a tween's first frame.
                        // The player can change the target while aiming, and can cancel without forfeiting a turn.
                        yield return new WaitForSecondsRealtime(UiMotionRules.PanelShowSeconds + .035f);
                        string reason = null;
                        Vector3 blockedPoint = cmd.Point;
                        bool Pick(Command candidate, out Vector2 cursor, out PointAimSurface visible)
                        {
                            blockedPoint = candidate.Point;
                            if (!tactical.ReadOpenPointer(candidate.Crew, candidate.Point, out cursor, out visible, out reason))
                                return false;
                            if (shotFirst && !candidate.Jump && candidate.Weapon == WeaponId.Anchor &&
                                !tactical.AnchorStillCoversEnemy(battle, candidate.Crew, visible.Point))
                            {
                                reason = "锚点仍可点击，但落区已无可见敌棋";
                                return false; // Use the existing single open-panel repick, not another camera sweep.
                            }
                            if (candidate.Doll == null) return true;
                            blockedPoint = candidate.Doll.PhysicsCenter;
                            return tactical.ReadOpenPointer(candidate.Crew, blockedPoint, out _, out _, out reason);
                        }
                        if (!Pick(cmd, out Vector2 cursor, out var visible))
                        {
                            trace.Log("操作窗打开后重选落点 " + cmd + "；" + reason);
                            // Preserve the useful target when the camera, not gameplay, obstructed it.
                            bool recovered = false;
                            if (reason != null && (reason.StartsWith("HUD=", StringComparison.Ordinal) ||
                                reason.StartsWith("屏外", StringComparison.Ordinal)) && tactical.TakeCameraRecovery())
                            {
                                // Same recovery budget. When a formerly visible rival was pushed off
                                // screen by the operation camera, first use the normal HUD button.
                                // The click never substitutes for testing the real surface again.
                                bool inspect = remembered != null && remembered.Alive &&
                                    reason.StartsWith("屏外", StringComparison.Ordinal);
                                if (inspect)
                                {
                                    var hud = UnityEngine.Object.FindObjectOfType<BattleHud>();
                                    int commands = trace.PlayerCommands;
                                    var rival = hud == null ? null :
                                        FocusUnseenEnemy(hud, battle, tactical, 0, remembered);
                                    if (rival != null)
                                    {
                                        yield return new WaitForSecondsRealtime(.35f);
                                        Assert.AreSame(cmd.Crew, input.SelectedCharacter, "瞄准中点敌格不能切换操作者");
                                        Assert.IsTrue(input.IsOperationActive, "观察不能替玩家出手或撤单");
                                        Assert.AreEqual(commands, trace.PlayerCommands, "观察不能消耗动作");
                                        recovered = Pick(cmd, out cursor, out visible);
                                        string observed = recovered ? "已重获真实指针" : reason;
                                        string note = $"[AimTab] map={trace.Map} red={cmd.Crew.CrewId} " +
                                            $"blue={rival.CrewId} point={cmd.Point:F6} {observed}";
                                        trace.Log(note);
                                        Debug.Log(note);
                                    }
                                }
                                if (!recovered)
                                {
                                    yield return ReframeVisiblePoint(cameraMouse, tactical, cmd, blockedPoint, trace);
                                    recovered = Pick(cmd, out cursor, out visible);
                                }
                            }
                            if (!recovered)
                            {
                                if (sideStepCommand || !tactical.TryChoose(battle, out var alternative, opened: cmd) ||
                                    !Pick(alternative, out cursor, out visible))
                                {
                                    tactical.Decline(cmd);
                                    BattleApi.CancelOperation();
                                    trace.Log("本操作当前视图不可点，保留库存；同回合试别的操作");
                                    yield return null;
                                    continue;
                                }
                                cmd = cmd.Die.HasValue
                                    ? new Command(cmd.Crew, alternative.Point, cmd.Weapon, die: cmd.Die, tactic: "跨战改瞄")
                                    : alternative;
                            }
                        }
                        if (cmd.Doll != null)
                        {
                            input.ReviewDollPickerWorldPoint = cmd.Doll.PhysicsCenter;
                            int beforeLock = trace.PlayerCommands;
                            BattleApi.ConfirmOperation(); // first real click: choose the visible enemy pawn
                            input.ReviewDollPickerWorldPoint = null;
                            Assert.AreEqual(beforeLock, trace.PlayerCommands, "影偶锁棋不能先扣道具");
                        }
                        if (!cmd.Jump && FieldWeaponRules.Handles(cmd.Weapon))
                            input.ReviewPointAimWorldTarget = visible.Point; // field has no screen device shim
                        else
                            input.ReviewPointAimScreenPosition = cursor;
                    }
                    yield return null; // 真瞄准刷新，不直接设置初速或消耗库存。
                    Assert.IsTrue(input.IsOperationActive, trace.Report("武器/跳跃未进入玩家操作态"));
                    var aim = input.AimImpactHit;
                    if (tactical != null && (cmd.Jump ? aim.Kind != BallisticHitKind.Floor
                        || ((cmd.GuardOpening || shotFirst) && Vector3.Distance(aim.SurfacePoint, cmd.Point) > .9f)
                        : FieldWeaponRules.Handles(cmd.Weapon) ? !input.FieldTargetValid
                        : aim.Kind == BallisticHitKind.Water || aim.Kind == BallisticHitKind.OutOfBounds))
                    {
                        trace.Log("最终真实预览表明目标无效，撤销而不是强投 " + cmd + " 实际=" + aim.Kind);
                        input.ReviewPointAimWorldTarget = null;
                        input.ReviewPointAimScreenPosition = null;
                        tactical.Decline(cmd);
                        BattleApi.CancelOperation();
                        yield return null;
                        continue;
                    }
                    trace.Log("红选 " + cmd + " 预览=" + aim.Kind + "@" + aim.Point.ToString("F6"));
                    int before = trace.PlayerCommands;
                    bool secondGuardJump = _armorBoots && cmd.Jump && cmd.GuardOpening && cmd.Crew.Thrown;
                    if (secondGuardJump)
                        Assert.IsTrue(cmd.Crew == trace.ProtectedRed && cmd.Crew == input.SelectedCharacter &&
                            cmd.Crew.CurrentAction.CanThrow && cmd.Crew.IsGrounded, "二跳只由落稳且仍有跳跃权的同一红冠确认");
                    Vector3 launchPosition = sideStepCommand ? cmd.Crew.transform.position : default;
                    if (maxRedTurns > 0 && sideStepLanded && cmd.Crew == sideStepActor && !cmd.Jump &&
                        cmd.Weapon == WeaponId.Cannonball && !cmd.Die.HasValue)
                    {
                        int polarSlot = team.IndexOf(cmd.Crew);
                        trace.ObservePolarFollowup(cmd.Crew.CrewId, trace.OpeningPieceIds[polarSlot]);
                    }
                    BattleApi.ConfirmOperation();
                    input.ReviewPointAimWorldTarget = null;
                    input.ReviewPointAimScreenPosition = null;
                    Assert.AreEqual(before + 1, trace.PlayerCommands, trace.Report("确认未发出真实行动"));
                    if (sideStepCommand)
                    {
                        sideStepActor = cmd.Crew;
                        sideStepStart = launchPosition;
                        sideStepLandingReported = sideStepLanded = false;
                    }
                    else if (sideStepActor != null && cmd.Crew == sideStepActor && !cmd.Jump)
                    {
                        string outcome = sideStepLanded ? "侧移后同棋真实续攻" : "发出同棋操作，但未证实有效侧移";
                        trace.Log($"{outcome}：棋子={cmd.Crew.CrewId} {cmd.Die?.ToString() ?? cmd.Weapon.ToString()}");
                        sideStepActor = null;
                    }
                    if (secondGuardJump)
                    {
                        Assert.IsFalse(cmd.Crew.CurrentAction.CanThrow, "两跳后不再有第三跳");
                        Assert.IsTrue(cmd.Crew.CurrentAction.CanShoot, "二跳后仍由同棋保有一次出手");
                        trace.Log($"甲靴二跳已真实确认：棋子={cmd.Crew.CrewId}，仍可同棋出手");
                    }
                    tactical?.Accepted();
                    if (cmd.Die.HasValue)
                    {
                        Assert.NotNull(dice);
                        Assert.AreEqual(diceAmmoBefore - (partner.HasValue ? 2 : 1), dice.AmmoRemaining,
                            trace.Report("掷骰没有从实际共享骰组扣除正确的库存"));
                        Assert.AreEqual(firstCountBefore - (partner == cmd.Die ? 2 : 1), dice.DiceCount(cmd.Die.Value));
                        if (partner.HasValue && partner != cmd.Die)
                            Assert.AreEqual(partnerCountBefore - 1, dice.DiceCount(partner.Value));
                        trace.Log($"实掷 {cmd.Die}+{partner} 余量 {diceAmmoBefore}→{dice.AmmoRemaining}");
                        if (RunChoices)
                            Debug.Log($"[RunChoices] 实掷骰组{dice.DiceSetNumber} {cmd.Die}+{partner} " +
                                $"余量={diceAmmoBefore}→{dice.AmmoRemaining} 灌铅={dice.HasBranch(RoguelikeCatalog.LoadedDiceBranch)}");
                        trace.DiceShots++;
                    }
                    if (coin)
                    {
                        Assert.AreEqual(Mathf.Max(coinsInHand, packSize) - 1, cmd.Crew.CoinThrowsRemaining,
                            trace.Report("金币实发后当前组未准确少一枚"));
                        if (usesBefore != int.MaxValue)
                            Assert.AreEqual(usesBefore - packSize, cmd.Crew.Inventory.CountUses(cmd.Weapon),
                                trace.Report("金币必须首枚扣整组，其余不重复从库存扣份"));
                    }
                    else if (usesBefore > 0 && usesBefore < int.MaxValue)
                        Assert.AreEqual(usesBefore - 1, cmd.Crew.Inventory.CountUses(cmd.Weapon),
                            trace.Report("有限武器未从行动棋子库存扣除"));
                    yield return null;
                }
                if (prepared)
                {
                    Assert.IsNull(RoguelikeRunApi.Run.Preparation, "实际结算没有移除一次性战备");
                    Debug.Log("[RunChoices] 单战靴已在真实结算撤下，已记录回合结果=" + trace.Outcome);
                }
                pacing?.AtFrame(battle, input, true);
                if (sideStepActor != null)
                    trace.Log($"结算前未形成已确认的同棋续攻：棋子={sideStepActor.CrewId}");
                Debug.Log(trace.Report(maxRedTurns > 0 ? "POLAR_SLICE_MATCH_END" : "实战结算"));
                if (!trace.PassOnly)
                    Assert.Greater(trace.PlayerShots, 0, trace.Report("红队没有用玩家入口实际攻击"));
            }
            finally
            {
                if (input != null)
                {
                    input.ReviewPointAimWorldTarget = null;
                    input.ReviewPointAimScreenPosition = null;
                    input.ReviewDollPickerWorldPoint = null;
                }
                // Keep the last window even if an input assertion interrupted the battle.
                if (pacing != null && input != null && battle != null) pacing.AtFrame(battle, input, true);
                if (paceObserver != null && battle != null) battle.StopCoroutine(paceObserver);
                if (projectileObserver != null && battle != null) battle.StopCoroutine(projectileObserver);
                if (cameraMouse != null) UnityEngine.Object.Destroy(cameraMouse);
                Time.timeScale = original;
                trace.Unsubscribe();
            }
        }

        static IEnumerator ClaimVisibleLoot(RoguelikeRunState run, bool preferDice = false, bool tactical = false,
            bool armorBoots = false, bool anchorBuild = false)
        {
            yield return null;
            var guard = run.Pieces.FirstOrDefault();
            bool pairBoots = armorBoots && guard != null && guard.HasAttachment(AttachmentId.ArmorShell) &&
                CanEquip(guard, AttachmentId.SpringBoots) && FindRow("LootSpringBoots") != null;
            if (RoguelikeRunApi.CanForgeDice)
            {
                int previous = run.WeaponCount;
                ClickRow("ForgeLoaded");
                Assert.AreEqual(previous + 1, run.WeaponCount);
                var forged = run.Weapons.Last();
                Assert.IsTrue(forged.HasBranch(RoguelikeCatalog.LoadedDiceBranch));
                Assert.AreEqual(7, forged.AmmoRemaining);
                Debug.Log("[RogueNatural] 骰组路线领到新灌铅七骰");
            }
            else if (RoguelikeRunApi.HasDiceUpgradeLoot)
            {
                var choice = run.Weapons
                    .Select(w => (Bag: w, Branch: RoguelikeCatalog.LoadedDiceBranch, Row: "LoadedDice" + w.InstanceId))
                    .Concat(run.Weapons.Select(w =>
                        (Bag: w, Branch: RoguelikeCatalog.DoubleRollBranch, Row: "DoubleRoll" + w.InstanceId)))
                    .FirstOrDefault(c => FindRow(c.Row) != null);
                Assert.IsNotNull(choice.Bag, "骰组进化奖励没有真实可点击行");
                Assert.IsFalse(choice.Bag.HasBranch(choice.Branch), "已装配的进化不能再次出现");
                ClickRow(choice.Row);
                Assert.IsTrue(choice.Bag.HasBranch(choice.Branch), "没有给所选骰组装配进化");
                Debug.Log("[RogueNatural] 选择真实进化 " + choice.Row);
            }
            else if (!pairBoots && FindRow("LootGamblerDice") != null && (!tactical || FindRow("LootArmorShell") == null
                || !run.Pieces.Any(p => CanEquip(p, AttachmentId.ArmorShell))) &&
                (run.Weapons.Count == 0 ||
                (preferDice && !run.Weapons.Any(w => w.WeaponId == RoguelikeWeaponId.GamblerDice))))
            {
                ClickRow("LootGamblerDice");
                Assert.IsTrue(run.Weapons.Any(w => w.WeaponId == RoguelikeWeaponId.GamblerDice && w.OwnerPieceId == 0),
                    "没有拿到可供全队使用的骰组");
                Debug.Log("[RogueNatural] 拿到赌徒骰组");
            }
            else
            {
                var candidates = tactical && run.ReviveQuota <= 4
                    ? new[] { AttachmentId.FirstAidKit, AttachmentId.ArmorShell, AttachmentId.SpringBoots }
                    : new[] { AttachmentId.ArmorShell, AttachmentId.SpringBoots, AttachmentId.FirstAidKit };
                var available = candidates.Where(a => FindRow("Loot" + a) != null && run.Pieces.Any(p => CanEquip(p, a)))
                    .ToArray();
                Assert.IsNotEmpty(available, "没有可装配的真实战利品");
                var pick = pairBoots ? AttachmentId.SpringBoots : available[0];
                int index = pick == AttachmentId.SpringBoots && run.PieceCount > 1 ? 1 : 0;
                var preferred = run.Pieces[index];
                var piece = pairBoots ? guard : tactical && pick == AttachmentId.ArmorShell
                    ? run.Pieces.Where(p => CanEquip(p, pick)).OrderBy(p => p.Attachments.Contains(pick)).First()
                    : CanEquip(preferred, pick) ? preferred : run.Pieces.First(p => CanEquip(p, pick));
                var armorDecision = PlanNaturalAnchorArmor(run, piece, pick, tactical, anchorBuild);
                piece = armorDecision.Alternative ?? piece;
                var expected = piece.Attachments.ToList();
                int freeBefore = RoguelikeRules.MaxAttachmentsPerPiece - expected.Count;
                AttachmentId? discarded = null;

                ClickRow("Loot" + pick);
                yield return null;
                Assert.IsTrue(run.HasPendingLoot, "单击挂件卡不能在选棋前兑现");
                ClickRow("Piece" + piece.Id);
                yield return null;
                if (expected.Count == RoguelikeRules.MaxAttachmentsPerPiece)
                {
                    // 满槽时必须真的通过选择替换件完成，不能把误触、取消或直接清除战利品当成功。
                    Assert.IsTrue(run.HasPendingLoot, "满槽未确认丢弃就已经兑现");
                    CollectionAssert.AreEqual(expected, piece.Attachments, "确认替换前不能改变原有装备");
                    var replace = expected.Where(a => a != pick && FindRow("Replace" + a) != null).ToArray();
                    Assert.IsNotEmpty(replace, "没有出现所选棋子的真实替换项");
                    var old = armorDecision.Replace ?? NaturalLootReplacement(replace, tactical);
                    CollectionAssert.Contains(replace, old, "预选换下的物件必须出现在实际确认里");
                    expected.Remove(old);
                    ClickRow("Replace" + old);
                    discarded = old;
                }
                expected.Add(pick);
                CollectionAssert.AreEquivalent(expected, piece.Attachments, "奖励没有装配到点选的棋子 " + piece.Id);
                Debug.Log("[RogueNatural] 领取 " + pick + " → 稳定棋子 ID=" + piece.Id +
                    (pairBoots ? "（给已有铁甲的排首棋，保留真实二跳）" : ""));
                if (armorDecision.Holder != null)
                    ReportNaturalAnchorLoot(run, armorDecision.Holder, piece, freeBefore, discarded, armorDecision.Policy);
            }
            yield return Wait(() => !run.HasPendingLoot, "真实奖励点击没有兑现，无法进入下一门");
        }

        static bool CanEquip(PieceState piece, AttachmentId item) =>
            !(item == AttachmentId.SpringBoots && piece.HasAttachment(item)) &&
            (piece.Attachments.Count < RoguelikeRules.MaxAttachmentsPerPiece || piece.Attachments.Any(a => a != item));

        IEnumerator ChooseVisibleNextDoor(RoguelikeRunState run)
        {
            // 工坊与路线都用真实按钮；给各轮对照保留关闭整备的试验条件。
            if (Environment.GetEnvironmentVariable("PC3D_NATURAL_ROGUE_NO_WORKSHOP") != "1" &&
                FindRow("VisitWorkshop") != null)
            {
                int quota = run.ReviveQuota;
                var battleDoorsBefore = run.RouteDoors.Where(d => !d.IsWorkshop).Select(DoorSignature).ToArray();
                var fieldBefore = (run.CurrentChapter, run.CurrentLevel, run.CurrentMapNumber);
                var ammo = run.Weapons.Where(w => w.AmmoKind == AmmoKind.Total)
                    .Select(w => (Weapon: w, Amount: w.AmmoRemaining)).ToArray();
                ClickRow("VisitWorkshop");
                yield return Wait(() => run.WorkshopPending, "整备门没有进入工坊");
                WeaponInstanceState pair = _fullRun && (!_tacticalPolicy || (run.ReviveQuota >= 7 && run.PieceCount >= 3))
                    ? run.Weapons.FirstOrDefault(w => w.WeaponId == RoguelikeWeaponId.GamblerDice &&
                        FindRow("DoubleRoll" + w.InstanceId) != null) : null;
                ClickRow(pair == null ? "WorkshopResupply" : "DoubleRoll" + pair.InstanceId);
                yield return Wait(() => !run.WorkshopPending, "工坊没有回到路线");
                if (_fullRun)
                {
                    Assert.AreEqual(fieldBefore, (run.CurrentChapter, run.CurrentLevel, run.CurrentMapNumber),
                        "进工坊不能推进战斗关或更换已锁定地图");
                    CollectionAssert.AreEqual(battleDoorsBefore, run.RouteDoors.Where(d => !d.IsWorkshop).Select(DoorSignature),
                        "工坊应恢复本来两扇战斗门");
                    Assert.IsNull(FindRow("VisitWorkshop"), "同章不能无限整备");
                    Assert.AreEqual(quota + (pair == null ? RoguelikeRules.WorkshopReviveQuotaBonus : 0), run.ReviveQuota);
                    foreach (var entry in ammo)
                        Assert.AreEqual(entry.Amount + (pair == null ? RoguelikeRules.WorkshopTotalAmmoBonus :
                                pair == entry.Weapon && entry.Amount == 1 ? 1 : 0),
                            entry.Weapon.AmmoRemaining);
                    if (pair != null) Assert.IsTrue(pair.HasBranch(RoguelikeCatalog.DoubleRollBranch));
                }
                Debug.Log("[RogueNatural] 工坊" + (pair == null ? "整备" : "装配双骰连掷") + "后复活额度=" + run.ReviveQuota);
            }

            var doors = run.RouteDoors.Where(x => !x.IsWorkshop).ToArray();
            Assert.AreEqual(2, doors.Length, "需有两扇真实战斗门");
            Assert.AreNotEqual(doors[0].MapNumber, doors[1].MapNumber, "两扇门不能只是换名");
            bool elite = Environment.GetEnvironmentVariable("PC3D_NATURAL_ROGUE_ELITE") == "1";
            int choice = run.RouteTargetLevel == RoguelikeRules.BossLevelWithinChapter && _bossDoor > 0
                ? _bossDoor - 1 : elite ? 1 : 0;
            if (_tacticalPolicy && !elite &&
                !(run.RouteTargetLevel == RoguelikeRules.BossLevelWithinChapter && _bossDoor > 0))
            {
                // Take the less costly publicly labelled path; looking at the two doors is not a seed search.
                int Cost(RouteDoor door) => (door.NodeType == NodeType.Elite ? 8 : 0) +
                    (run.ReviveQuota <= 5 && door.RewardType != RewardType.BreakFrameOrAttachment ? 3 : 0) +
                    (run.PieceCount <= 2 && (door.MapNumber == 1 || door.MapNumber == 6) ? 2 : 0);
                if (Cost(doors[1]) < Cost(doors[0])) choice = 1;
            }
            RouteDoor picked = doors[choice];
            Debug.Log("[RogueNatural] 两门 " + string.Join(" / ", doors.Select(x => x.NodeType + ":" + x.MapNumber
                + ":" + x.RewardType)) + " → " + picked.NodeType + ":" + picked.MapNumber);
            ClickRow("Route" + picked.MapNumber);
            yield return Wait(() => !run.HasPendingRoute, "点击路线不推进");
            Assert.AreEqual(picked.MapNumber, run.CurrentMapNumber);
            Assert.AreEqual(picked.NodeType, run.CurrentNode);

            // 精英进场前把实际护壳棋子排首；若已在首位不假做一次拖拽。
            if ((run.CurrentNode == NodeType.Elite || (_fullRun && run.CurrentNode == NodeType.Boss &&
                run.CurrentChapter == RoguelikeRules.ChapterCount)) && run.PieceCount > 1)
            {
                int guard = Enumerable.Range(0, run.PieceCount).OrderByDescending(i => _fullRun
                    ? run.GetAttachmentsAtSlot(i).Count(a => a == AttachmentId.ArmorShell)
                    : run.GetAttachmentsAtSlot(i).Contains(AttachmentId.ArmorShell) ? 1 : 0).First();
                if (guard != 0)
                {
                    yield return null;
                    int id = run.Pieces[guard].Id;
                    ClickRow("Piece" + id);
                    yield return null;
                    ClickRow("Piece" + run.Pieces[0].Id);
                    yield return null;
                    Assert.AreEqual(id, run.Pieces[0].Id, "编成 UI 没有把实际护壳棋子放到排首护冠");
                    Debug.Log("[RogueNatural] 排首护冠改为 ID=" + id);
                }
            }
        }

        static IEnumerator ReturnThroughResult()
        {
            yield return Wait(() =>
            {
                var hud = UnityEngine.Object.FindObjectOfType<BattleHud>();
                var btn = SerializedButton(hud, "settlementBackButton");
                return btn != null && btn.gameObject.activeInHierarchy && btn.IsInteractable();
            }, "自然战果没有可用的返回按钮");
            Click(SerializedButton(UnityEngine.Object.FindObjectOfType<BattleHud>(), "settlementBackButton"),
                "战斗结果返回");
            yield return SceneFlowTests.WaitForScene(SceneNames.LevelSelect);
            yield return SceneFlowTests.WaitForTransitionEnd();
        }

        static UnityEngine.UI.Button SerializedButton(MonoBehaviour host, string field) => host == null ? null :
            host.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(host)
                as UnityEngine.UI.Button;

        static GameObject FindRow(string name) => GameObject.Find(name);
        static void ClickRow(string name)
        {
            var row = FindRow(name);
            Assert.NotNull(row, "正式 UI 未找到 " + name);
            var button = row.GetComponent<UnityEngine.UI.Button>();
            if (button != null) { Click(button, name); return; }
            var formationPiece = row.GetComponent<FormationPiece>();
            Assert.IsTrue(formationPiece != null && formationPiece.raycastTarget, "编成棋子不可点击：" + name);
            var events = EventSystem.current;
            Assert.NotNull(events, "无 EventSystem");
            Canvas.ForceUpdateCanvases();
            var rect = formationPiece.rectTransform;
            Assert.NotNull(formationPiece.canvas, "编成棋子没有挂载到画布：" + name);
            var canvas = formationPiece.canvas.rootCanvas;
            var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            var center = RectTransformUtility.WorldToScreenPoint(camera, rect.TransformPoint(rect.rect.center));
            var pointer = new PointerEventData(events)
            {
                button = PointerEventData.InputButton.Left,
                position = center,
                pressPosition = center,
                eligibleForClick = true // 正常左键按下后未拖拽；空 PointerEventData 不具备点击资格。
            };
            var hits = new List<RaycastResult>();
            events.RaycastAll(pointer, hits);
            Assert.IsNotEmpty(hits, "棋子中心没有命中：" + name);
            Assert.AreSame(row, hits[0].gameObject, "编成棋子被遮挡：" + name);
            pointer.pointerCurrentRaycast = pointer.pointerPressRaycast = hits[0];
            Assert.IsTrue(ExecuteEvents.Execute(hits[0].gameObject, pointer, ExecuteEvents.pointerClickHandler),
                "找不到棋子点击处理器：" + name);
        }

        static void Click(UnityEngine.UI.Button button, string label)
        {
            Assert.IsTrue(button != null && button.gameObject.activeInHierarchy && button.IsInteractable(),
                "正式 UI 不可操作: " + label);
            Assert.NotNull(EventSystem.current, "无 EventSystem");
            Assert.IsTrue(ExecuteEvents.Execute(button.gameObject, new PointerEventData(EventSystem.current)
            {
                button = PointerEventData.InputButton.Left
            }, ExecuteEvents.pointerClickHandler), "没有发出玩家点击: " + label);
        }

        static IEnumerator Wait(Func<bool> predicate, string error)
        {
            float start = Time.realtimeSinceStartup;
            while (!predicate() && Time.realtimeSinceStartup - start < 12f)
                yield return null;
            Assert.IsTrue(predicate(), error);
        }

        static int IntEnv(string name, int fallback) =>
            int.TryParse(Environment.GetEnvironmentVariable(name), out int value) ? value : fallback;

        readonly struct Command
        {
            public readonly CrewBase Crew;
            public readonly Vector3 Point;
            public readonly WeaponId Weapon;
            public readonly bool Jump;
            public readonly bool GuardOpening;
            public readonly DieKind? Die;
            public readonly CrewBase Doll;
            readonly string _tactic;
            public Command(CrewBase c, Vector3 point, WeaponId weapon, bool jump = false, DieKind? die = null,
                string tactic = null, CrewBase doll = null, bool guardOpening = false)
            {
                Crew = c; Point = point; Weapon = weapon;
                Jump = jump; Die = die; _tactic = tactic; Doll = doll; GuardOpening = guardOpening;
            }
            public override string ToString() =>
                $"棋子={Crew.CrewId} {(Jump ? "Jump" : Die?.ToString() ?? Weapon.ToString())} aim={Point:F6}" +
                (_tactic == null ? "" : " tactic=" + _tactic);
        }

        sealed class PlayerPolicy
        {
            static readonly Vector3[] Offsets = {
                Vector3.zero, Vector3.up * .65f, Vector3.up * -.45f,
                Vector3.forward * .65f, Vector3.back * .65f, Vector3.left * .65f, Vector3.right * .65f
            };
            static readonly Vector3[] CrownOffsets = Offsets.Concat(new[]
            {
                new Vector3(-.48f, 0, -.48f), new Vector3(-.48f, 0, .48f),
                new Vector3(.48f, 0, -.48f), new Vector3(.48f, 0, .48f)
            }).ToArray();
            readonly bool _huntCrown;
            readonly CrewBase[] _crowns;
            readonly CrewBase _protectedRed;
            readonly BattleAiTurnPlanner _reposition = new BattleAiTurnPlanner();
            readonly List<BattleAiActor> _actors = new List<BattleAiActor>(8);
            readonly List<Vector3> _enemies = new List<Vector3>(8);
            readonly List<CrewBase> _targets = new List<CrewBase>(8);
            readonly HashSet<WeaponId> _slots = new HashSet<WeaponId>();

            public PlayerPolicy(bool huntCrown, CrewBase[] crowns, CrewBase protectedRed)
            {
                _huntCrown = huntCrown;
                _crowns = crowns;
                _protectedRed = protectedRed;
            }

            public bool TryChoose(BattleController battle, out Command cmd)
            {
                cmd = default;
                BattleTeam red = battle.GetTeam(0);
                CrewBase selected = red.SelectedCharacter;
                int? locked = selected != null && !TurnRules.CanSwitchSelection(selected.CurrentAction)
                    ? selected.CrewId : (int?)null;
                BattlePhysicsWorld world = battle.PhysicsWorld;
                _enemies.Clear();
                _targets.Clear();
                _actors.Clear();
                foreach (CrewBase crew in battle.GetTeam(1).Characters)
                    if (crew != null && crew.Alive)
                    {
                        _targets.Add(crew);
                        _enemies.Add(crew.transform.position);
                    }

                if (_huntCrown)
                {
                    var crown = _crowns.Where(c => c != null && c.Alive)
                        .OrderBy(c => c.Health * .12f + red.Characters
                            .Where(redCrew => redCrew != null && redCrew.Alive && (!locked.HasValue || redCrew.CrewId == locked.Value))
                            .Select(redCrew => Vector3.Distance(redCrew.transform.position, c.transform.position))
                            .DefaultIfEmpty(float.MaxValue).Min())
                        .FirstOrDefault();
                    if (crown != null && crown.Alive && TryHuntCrown(battle, red, world, crown, locked, out cmd))
                        return true;
                }

                // 可争夺的补给优先一次，奖励真入库后再按武器出手。
                var supplies = battle.Supplies;
                if (!locked.HasValue && red.TotalTurnsTaken % 3 == 2 && supplies != null && supplies.Resting &&
                    supplies.TryJump(red, out var chase))
                {
                    var finder = red.Characters.First(c => c.CrewId == chase.CrewId);
                    cmd = new Command(finder, supplies.Floor, default, jump: true);
                    return true;
                }

                float best = 0f;
                foreach (var crew in red.Characters)
                {
                    if (crew == null || !crew.Alive || !crew.IsGrounded) continue;
                    _actors.Add(new BattleAiActor(crew.CrewId, crew.transform.position, crew.PhysicsCenter,
                        crew.WorldHalfExtents, crew.Inventory, crew.CurrentAction.CanThrow, crew.CurrentAction.CanShoot));
                    if (!crew.CurrentAction.CanShoot || (locked.HasValue && crew.CrewId != locked.Value)) continue;

                    _slots.Clear();
                    for (int slot = 0; slot < crew.Inventory.Count; slot++)
                    {
                        if (!crew.Inventory.TryGetWeaponAt(slot, out WeaponId weapon) ||
                            !WeaponAvailability.IsPlayable(weapon) || !_slots.Add(weapon)) continue;
                        if (FieldWeaponRules.Handles(weapon))
                        {
                            if (battle.TryPlanFieldWeapon(crew, weapon, out Vector3 aim, out float score) && score > best)
                            {
                                best = score;
                                cmd = new Command(crew, aim, weapon);
                            }
                        }
                        else if (weapon == WeaponId.Cannonball || weapon == WeaponId.PiecesOfEight ||
                                 weapon == WeaponId.Banana || weapon == WeaponId.Dynamite)
                            ConsiderShots(battle, red, world, crew, weapon, ref best, ref cmd);
                    }
                }

                if (best > 0f)
                {
                    // 节省稀有骰，当预测机会足够高才通过正式骰按钮消费一颗。
                    if (cmd.Weapon == WeaponId.Cannonball && best > 29f && red.TotalTurnsTaken % 3 == 0 &&
                        UsableDie(cmd.Crew, out DieKind die))
                        cmd = new Command(cmd.Crew, cmd.Point, cmd.Weapon, die: die);
                    return true;
                }

                if (!_reposition.TryPlan(_actors, _enemies, world, locked, true, out var fallback) ||
                    fallback.Kind != BattleAiActionKind.Jump) return false;
                CrewBase jumper = red.Characters.First(c => c.CrewId == fallback.CrewId);
                cmd = new Command(jumper, fallback.LandingCenter - Vector3.up * jumper.WorldHalfExtents.y,
                    default, jump: true);
                return true;
            }

            bool TryHuntCrown(BattleController battle, BattleTeam red, BattlePhysicsWorld world, CrewBase crown,
                int? locked, out Command command)
            {
                command = default;
                float best = 0f;
                int ringChecks = 20;
                bool anotherJumper = red.Characters.Any(crew => crew != null && crew != _protectedRed && crew.Alive &&
                    crew.IsGrounded && crew.CurrentAction.CanThrow && (!locked.HasValue || crew.CrewId == locked.Value));
                foreach (var crew in red.Characters)
                {
                    if (crew == null || !crew.Alive || !crew.IsGrounded) continue;
                    _actors.Add(new BattleAiActor(crew.CrewId, crew.transform.position, crew.PhysicsCenter,
                        crew.WorldHalfExtents, crew.Inventory,
                        crew.CurrentAction.CanThrow && (crew != _protectedRed || !anotherJumper),
                        crew.CurrentAction.CanShoot, crew == _protectedRed));
                    if (!crew.CurrentAction.CanShoot || (locked.HasValue && crew.CrewId != locked.Value)) continue;

                    _slots.Clear();
                    for (int slot = 0; slot < crew.Inventory.Count; slot++)
                    {
                        if (!crew.Inventory.TryGetWeaponAt(slot, out WeaponId weapon) ||
                            !WeaponAvailability.IsPlayable(weapon) || !_slots.Add(weapon)) continue;

                        if (weapon == WeaponId.Anchor || weapon == WeaponId.TidalWave)
                        {
                            if (!battle.TryPreviewFieldWeapon(crew, weapon, crown.transform.position, out var plan) ||
                                !FieldHits(weapon, plan, crown)) continue;
                            float damage = weapon == WeaponId.Anchor ? FieldWeaponRules.AnchorDamage : FieldWeaponRules.WavePreviewDamage;
                            float score = damage + (damage >= crown.Health ? 90f : 0f);
                            foreach (var ally in red.Characters)
                                if (ally != null && ally.Alive && FieldHits(weapon, plan, ally))
                                    score -= damage * 2f;
                            if (score > best)
                            {
                                best = score;
                                command = new Command(crew, crown.transform.position, weapon, tactic: "打冠·场地武器");
                            }
                        }
                        else if (weapon == WeaponId.Cannonball || weapon == WeaponId.PiecesOfEight ||
                                 weapon == WeaponId.Banana || weapon == WeaponId.Dynamite)
                        {
                            ConsiderShots(battle, red, world, crew, weapon, ref best, ref command, crown, ref ringChecks);
                        }
                    }
                }

                if (best >= 18f) return true;
                // 没有值得打的蓝冠角度时，以蓝冠而不是最近的普通棋子作为换位目标。
                var crownTargets = new[] { new BattleAiTarget(crown.transform.position, crown.Health, crown.MaxHealth, true) };
                if (_reposition.TryPlan(_actors, crownTargets, world, locked, true,
                    new BattleAiObjective(huntCrown: true, protectCrown: _protectedRed != null), null, out var move) &&
                    move.Kind == BattleAiActionKind.Jump)
                {
                    var actor = red.Characters.First(c => c.CrewId == move.CrewId);
                    command = new Command(actor, move.LandingCenter - Vector3.up * actor.WorldHalfExtents.y,
                        default, jump: true, tactic: "换位找蓝冠角度");
                    return true;
                }
                _actors.Clear(); // 普通策略如需保命，重新构建含全体可用棋子的候选。
                return best > 0f;
            }

            internal static bool FieldHits(WeaponId weapon, in FieldWeaponPlan plan, CrewBase unit) =>
                weapon == WeaponId.Anchor
                    ? FieldWeaponRules.IntersectsAnchor(plan, unit.PhysicsCenter, unit.WorldHalfExtents)
                    : FieldWeaponRules.IntersectsWave(plan, 0f, plan.Length, unit.PhysicsCenter, unit.WorldHalfExtents);

            static bool UsableDie(CrewBase crew, out DieKind die)
            {
                die = default;
                var run = RoguelikeRunApi.Run;
                var active = BattleApi.CurrentDiceSet;
                if (active == null || active.DiceCount(DieKind.D8) <= 0) return false;
                // 只在它本来就是当前选中单位时替换为骰，避免测具预先改变选中或装备状态。
                if (!crew.Selected || run.Weapons.Count == 0) return false;
                die = DieKind.D8;
                return true;
            }

            void ConsiderShots(BattleController battle, BattleTeam red, BattlePhysicsWorld world, CrewBase crew,
                WeaponId weapon, ref float best, ref Command command)
            {
                int noRingForecast = 0;
                ConsiderShots(battle, red, world, crew, weapon, ref best, ref command, null, ref noRingForecast);
            }

            void ConsiderShots(BattleController battle, BattleTeam red, BattlePhysicsWorld world, CrewBase crew,
                WeaponId weapon, ref float best, ref Command command, CrewBase crown, ref int ringChecks)
            {
                var stats = WeaponCatalog.Get(weapon);
                var profile = ProjectileProfile.FromStats(stats);
                var half = new Vector3(profile.HalfWidth, profile.HalfHeight, profile.HalfDepth);
                var origin = StandardThrowRules.ThrowOrigin(crew.transform.position);
                ProjectileTriggerRules.ResolveExplosionParams(stats, out float size, out float damage);
                float radius = LevelGeometry.PixelsToUnits(ExplosionResolver.Radius(size));
                ProjectileContactRules.Resolve(weapon, out float friction, out float bounce);
                bool onContact = (stats.Trigger & CheckersBrawl.Data.WeaponTrigger.OnContact) != 0;
                foreach (CrewBase target in _targets)
                {
                    if (crown != null && target != crown) continue;
                    foreach (Vector3 offset in crown == null ? Offsets : CrownOffsets)
                    {
                        Vector3 point = target.PhysicsCenter + offset;
                        // 操作器用同一个 30m/s 低弧解。只模拟候选，不传计算出的初速给游戏。
                        Vector3 clamped = BallisticAimRules.ClampToReachable(origin, point, StandardThrowRules.MaxLaunchSpeed,
                            StandardThrowRules.LaunchGravityY, out _);
                        if (!BallisticAimRules.TrySolveVelocity(origin, clamped, StandardThrowRules.MaxLaunchSpeed,
                            StandardThrowRules.LaunchGravityY, out var velocity)) continue;
                        if (!Simulate(world, origin, velocity, half, crew.CrewId, onContact, friction, bounce,
                            out Vector3 blast)) continue;

                        float score = 0f;
                        foreach (var foe in _targets)
                        {
                            float damageGuess = DamageAt(blast, foe, radius, damage);
                            if (damageGuess <= 0f) continue;
                            if (crown != null && foe != crown)
                            {
                                score += damageGuess * .15f;
                                continue;
                            }
                            score += damageGuess;
                            if (damageGuess >= foe.Health) score += 45f;
                            if (battle.Objective.EnemyCrowns > 0 && IsLikelyCrown(battle, foe))
                                score += damageGuess * .6f;
                        }
                        foreach (var ally in red.Characters)
                        {
                            if (ally == null || !ally.Alive) continue;
                            float risk = DamageAt(blast, ally, radius, damage);
                            score -= risk * (battle.Objective.GuardFirst && ally == red.Characters[0] ? 6f : 4f);
                        }

                        if (crown != null)
                        {
                            float hit = DamageAt(blast, crown, radius, damage);
                            if (hit < 14f) continue;
                            // 对冠不以溅射其他人的高总分取代目标，保留已计入的友伤扣分。
                            score += hit * .4f;
                            if (hit >= crown.Health) score += 45f;
                            else if (ringChecks > 0 && hit >= 26f && score + 100f > best)
                            {
                                --ringChecks;
                                if (ForecastCrownRingOut(world, crown, blast, size, damage)) score += 100f;
                            }
                        }
                        if (score <= best + .01f) continue;
                        best = score;
                        command = new Command(crew, point, weapon, tactic: crown == null ? null : "打冠·投射");
                    }
                }
            }

            static bool ForecastCrownRingOut(BattlePhysicsWorld world, CrewBase crown, Vector3 blast,
                float size, float damage)
            {
                // 对局内只看当前棋位、可见地形和护壳规则；预测不改棋子状态，也不能作为证据/结算。
                Vector3 crownPivot = crown.transform.position;
                Vector2 px = LevelGeometry.ArenaToPixel(crownPivot);
                Vector2 center = LevelGeometry.ArenaToPixel(blast);
                var target = new ExplosionTarget(px.x, px.y, LevelGeometry.UnitsToPixels(crownPivot.y), true);
                var result = ExplosionResolver.Resolve(size, damage, center.x, center.y,
                    LevelGeometry.UnitsToPixels(blast.y), new[] { target });
                if (result.HitCount == 0) return false;
                var hit = result.Hits[0];
                Vector3 push = LevelGeometry.FlashVelocityDeltaToArena(hit.DeltaVx, hit.DeltaVy);
                push.y = hit.DeltaVUp * LevelGeometry.FlashSpeedScale;
                Vector3 position = crown.PhysicsCenter;
                Vector3 velocity = crown.CurrentVelocity + push * .5f; // 首领自带护壳，击退减半。
                for (int i = 0; i < 55; i++)
                {
                    CrewPhysicsRules.SimulateStep(world, ref position, ref velocity, crown.WorldHalfExtents,
                        LevelGeometry.FrameSeconds, crown.CrewId, out bool grounded, out bool wet, out bool outside);
                    if (wet || outside) return true;
                    if (grounded && velocity.sqrMagnitude < .16f) break;
                }
                return false;
            }

            static bool IsLikelyCrown(BattleController battle, CrewBase foe)
            {
                // 章一只有队长为冠。若默认队长缺失，生产同样回退首个蓝棋。
                BattleTeam blue = battle.GetTeam(1);
                return foe == (blue.Captain() ?? blue.FirstAlive());
            }

            static float DamageAt(Vector3 blast, CrewBase crew, float radius, float damage) =>
                damage * Mathf.Clamp01(1f - Vector3.Distance(blast, crew.transform.position) / radius);

            static bool Simulate(BattlePhysicsWorld world, Vector3 position, Vector3 velocity, Vector3 half,
                int crewId, bool onContact, float friction, float bounce, out Vector3 blast)
            {
                for (int i = 0; i < 90; i++)
                {
                    bool hit = world.SimulateStep(ref position, ref velocity, half, StandardThrowRules.LaunchGravityY,
                        LevelGeometry.FrameSeconds, crewId, onContact, friction, bounce, out var contact);
                    if (hit && (contact.Kind == BallisticHitKind.Water || contact.Kind == BallisticHitKind.OutOfBounds))
                        break;
                    if ((hit && onContact) || velocity.sqrMagnitude < .04f)
                    {
                        blast = position;
                        return true;
                    }
                }
                blast = default;
                return false;
            }
        }

        sealed class BattleTrace
        {
            readonly int _chapter, _stage, _seed, _quota;
            readonly NodeType _node;
            readonly List<string> _log = new List<string>(180);
            public readonly int Map;
            public readonly bool PassOnly;
            public BattleController Battle;
            public MatchOutcome? Outcome;
            public int InitialBlueCrowns, DiceShots;
            public CrewBase[] Crowns = Array.Empty<CrewBase>();
            public CrewBase ProtectedRed;
            public readonly int[] OpeningPieceIds;
            public bool IsBoss => _node == NodeType.Boss;
            public int InitialQuota => _quota;
            public int PlayerCommands { get; private set; }
            public int PlayerShots { get; private set; }
            public ThrowFeedbackPayload? PolarSideStepShot { get; private set; }
            int _polarFollowupCrew = -1, _polarFollowupPiece;
            int _redRingOuts, _blueRingOuts;

            public BattleTrace(int seed, RoguelikeRunState run, bool pass)
            { _seed = seed; _chapter = run.CurrentChapter; _stage = run.CurrentLevel; Map = run.CurrentMapNumber;
              _node = run.CurrentNode; _quota = run.ReviveQuota; PassOnly = pass;
              OpeningPieceIds = run.Pieces.Select(p => p.Id).ToArray(); }

            public void Subscribe()
            {
                EventBus.Subscribe(BattleEvents.TurnStarted, OnTurn);
                EventBus.Subscribe(BattleEvents.ActionSelected, OnAction);
                EventBus.Subscribe(BattleEvents.ThrowResolved, OnThrowResolved);
                EventBus.Subscribe(BattleEvents.CrewDamaged, OnDamage);
                EventBus.Subscribe(BattleEvents.CrewDied, OnDeath);
                EventBus.Subscribe(BattleEvents.MatchFinished, OnFinish);
            }
            public void Unsubscribe()
            {
                EventBus.Unsubscribe(BattleEvents.TurnStarted, OnTurn);
                EventBus.Unsubscribe(BattleEvents.ActionSelected, OnAction);
                EventBus.Unsubscribe(BattleEvents.ThrowResolved, OnThrowResolved);
                EventBus.Unsubscribe(BattleEvents.CrewDamaged, OnDamage);
                EventBus.Unsubscribe(BattleEvents.CrewDied, OnDeath);
                EventBus.Unsubscribe(BattleEvents.MatchFinished, OnFinish);
            }
            void OnTurn(TurnStartedPayload p) => Log("换队=" + p.TeamNumber + "/" + p.TotalTurnsTaken + " " + Board());
            void OnAction(ActionSelectedPayload p)
            {
                if (p.TeamIndex == 0 && (p.Kind == BattleActionKind.UseWeapon || p.Kind == BattleActionKind.ThrowSelf))
                    PlayerCommands++;
                if (p.TeamIndex == 0 && p.Kind == BattleActionKind.UseWeapon) PlayerShots++;
                Log($"动作 team={p.TeamIndex} id={p.CrewId} {p.Kind}");
            }
            public void ObservePolarFollowup(int crew, int piece)
            {
                _polarFollowupCrew = crew;
                _polarFollowupPiece = piece;
            }
            void OnThrowResolved(ThrowFeedbackPayload p)
            {
                Log($"投掷结论 {p.Token} actor={p.CrewId} {p.Weapon} {p.End} hp={p.Damage} pushes={p.PushOnlyCount}");
                if (p.TeamIndex != 0 || p.CrewId != _polarFollowupCrew || p.Weapon != WeaponId.Cannonball ||
                    p.End == ThrowEndKind.InFlight) return;
                Log($"侧移续攻回执：红#{_polarFollowupPiece} 实例#{p.CrewId} {p.End} 爆点={p.Impact} 伤害={p.Damage}");
                if (p.End == ThrowEndKind.Burst && p.Impact.HasValue) PolarSideStepShot = p;
                _polarFollowupCrew = -1;
            }
            void OnDamage(CrewDamagedPayload p) => Log($"命中 team={p.TeamIndex} id={p.CrewId} -{p.Damage}, HP={p.Health}");
            void OnDeath(CrewDiedPayload p)
            {
                CrewBase crew = Battle.AllCrews.FirstOrDefault(x => x != null && x.CrewId == p.CrewId);
                string cause = crew == null ? "未知" : crew.WentOutOfBounds ? "场外" : crew.EnteredWater ? "落水" : crew.Drowned ? "坠落" : "HP";
                if (crew != null && (crew.WentOutOfBounds || crew.Drowned))
                {
                    if (p.TeamIndex == 0) _redRingOuts++;
                    else _blueRingOuts++;
                }
                Log($"出局 team={p.TeamIndex} id={p.CrewId} reason={cause} HP={crew?.Health} at={crew?.transform.position}");
            }
            void OnFinish(MatchFinishedPayload p)
            {
                Assert.IsNull(Outcome, "自然战出现两次结算");
                Outcome = (MatchOutcome)p.Outcome;
                var result = RoguelikeRunApi.LastBattle;
                Log("结算=" + Outcome + " 复活扣额=" + result?.ReviveQuotaSpent + " 剩余=" + result?.ReviveQuotaAfter
                    + (IsBoss ? " 仍在场蓝冠=" + Battle.CrownsLeft : "")
                    + (ProtectedRed != null ? " 红冠失去=" + Battle.LostCrown : ""));
            }

            public string Board() => Battle == null ? "<未入场>" :
                string.Join(" | ", Battle.AllCrews.Where(x => x != null && x.Alive)
                    .Select(c => $"{c.TeamIndex}:{c.CrewId}/{c.Health}HP@{c.transform.position:F2}"
                        + $" g={c.IsGrounded} mv={c.IsMoving()}"));
            public void Log(string item) => _log.Add(Time.fixedTime.ToString("F2") + " " + item);
            public string Report(string reason) =>
                $"[RogueNatural] seed={_seed} {_chapter}-{_stage} map={Map} node={_node} openQuota={_quota}"
                + $" crowns={InitialBlueCrowns} redShots={PlayerShots} redJumps={PlayerCommands - PlayerShots}"
                + $" rings=red:{_redRingOuts}/blue:{_blueRingOuts} passOnly={PassOnly} outcome={Outcome} {reason}\n"
                + string.Join("\n", _log);
        }
    }
}
