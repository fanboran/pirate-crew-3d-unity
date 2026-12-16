
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using CheckersBrawl.ArtReview;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Levels;
using CheckersBrawl.Combat;
using CheckersBrawl.Core;
using CheckersBrawl.Roguelike;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace CheckersBrawl.Tests
{
    /// <summary>真实双方 AI 自然打完一局；只在 PC3D_NATURAL_AI_MATCHES=1 时进入长测。</summary>
    public sealed class NaturalAiMatchTests
    {
        const string EnableFlag = "PC3D_NATURAL_AI_MATCHES";
        const float MaxGameSeconds = 420f;
        const float MaxRealSeconds = 150f;
        const float MaxDecisionSilence = 45f;
        const int MaxTurns = 140;
        const int QuietTurnLimit = 24;
        const int RepeatedPositionLimit = 6;
        const int DefaultSeed = 70231;

        [UnityTest] public IEnumerator L01_CloudWalk_NaturalAiMatch() => Run(1);
        [UnityTest] public IEnumerator L05_Sunfall_NaturalAiMatch() => Run(5);
        [UnityTest] public IEnumerator L06_PolarOrrery_NaturalAiMatch() => Run(6);
        [UnityTest] public IEnumerator L07_Switchyard_NaturalAiMatch() => Run(7);
        [UnityTest] public IEnumerator L08_InkPass_NaturalAiMatch() => Run(8);
        [UnityTest] public IEnumerator L09_Flywheel_NaturalAiMatch() => Run(9);
        [UnityTest] public IEnumerator L11_SandRift_NaturalAiMatch() => Run(11);

        static IEnumerator Run(int level)
        {
            if (Environment.GetEnvironmentVariable(EnableFlag) != "1")
                Assert.Ignore($"{EnableFlag}=1 才运行自然长局。");

            // 不清真实存档，也不在一局尚未完成的肉鸽上覆写待战或战果。
            Assert.IsFalse(RoguelikeRunApi.BattleRequested || RoguelikeRunApi.HasPlayerRun,
                "请在隔离 Edit/Play 会话或正常结束肉鸽后单独运行自然对局。");
            Assert.IsTrue(PendingLevel.SetPending(level), $"无正式关卡 {level}");
            var oldRandom = Random.state;
            float oldScale = Time.timeScale;
            int oldOverride = ArtReviewCaptureOverride.LevelNumber;
            var trace = new MatchTrace(level);
            BattleController battle = null;
            bool oldRedAi = false;
            bool oldBlueAi = false;
            bool toggled = false;
            float startedReal = Time.realtimeSinceStartup;
            float speed = NaturalSpeed();
            int seed = NaturalSeed(level);

            // 真场景的 Awake 已装配，此回调在 Start/首回合之前只设两队的控制归属。
            UnityAction<Scene, LoadSceneMode> onLoaded = (scene, _) =>
            {
                if (scene.name != SceneNames.Battle) return;
                battle = Object.FindObjectOfType<BattleController>();
                if (battle == null || battle.LevelNumber != level) return;
                var red = battle.GetTeam(0);
                var blue = battle.GetTeam(1);
                if (red == null || blue == null) return;
                oldRedAi = red.AiControlled;
                oldBlueAi = blue.AiControlled;
                red.AiControlled = blue.AiControlled = true;
                toggled = true;
                trace.Battle = battle;
            };

            SceneManager.sceneLoaded += onLoaded;
            trace.Subscribe();
            try
            {
                HeadlessFrustumNoise.Suppress();
                ArtReviewCaptureOverride.LevelNumber = 0;
                Random.InitState(seed);
                var load = SceneManager.LoadSceneAsync(SceneNames.Battle, LoadSceneMode.Single);
                Assert.NotNull(load);
                while (!load.isDone)
                {
                    Assert.Less(Time.realtimeSinceStartup - startedReal, 30f, $"装入 L{level} 超时");
                    yield return null;
                }
                Assert.IsTrue(toggled && battle != null && battle.LevelNumber == level,
                    $"未通过正式待战入口初始化 L{level} 的两支队伍");
                Assert.NotNull(battle.Plan);
                Assert.AreEqual(battle.Plan.Entries.Count, battle.AllCrews.Count);
                Assert.Greater(battle.GetTeam(0).Characters.Count, 0);
                Assert.Greater(battle.GetTeam(1).Characters.Count, 0);

                // 战斗 HUD 在场景切换边界恢复暂停状态，会覆盖加载前设置的倍速。
                // 只在开局后设置一次，不能在后续帧偷偷解除停顿、暂停或逻辑卡死。
                Time.timeScale = speed;
                float startGame = Time.fixedTime;
                float startReal = Time.realtimeSinceStartup;
                string failure = null;
                // 不等待 FixedUpdate：暂停或物理不走时，实时时钟仍必须让测试失败收口。
                while (trace.Finished == 0 && failure == null)
                {
                    trace.RecordWater();
                    float elapsedGame = Time.fixedTime - startGame;
                    float elapsedReal = Time.realtimeSinceStartup - startReal;
                    if (elapsedReal >= MaxRealSeconds || elapsedGame >= MaxGameSeconds || trace.TurnCount >= MaxTurns)
                        failure = "自然比赛达到时间或回合上限仍未结束";
                    else if (Time.fixedTime - trace.LastDecisionTime >= MaxDecisionSilence)
                        failure = "同一回合长时间没有出手、命中或换队，检查未落地棋子/飞行物/操作锁";
                    else if (trace.TurnCount - trace.LastCombatTurn >= QuietTurnLimit)
                        failure = $"{QuietTurnLimit} 个回合没有伤害、阵亡或落水；可能一直空过或无法命中";
                    else if (trace.MaxRepeatedBoard >= RepeatedPositionLimit)
                        failure = "同一方轮到行动时无伤害进展，反复落回同一战术局面；疑似循环";
                    if (failure == null) yield return null;
                }

                trace.RecordWater();
                float gameSeconds = Time.fixedTime - startGame;
                float wallSeconds = Time.realtimeSinceStartup - startReal;
                string report = trace.Report(seed, speed, gameSeconds, wallSeconds, failure);
                Debug.Log(report);
                TestContext.WriteLine(string.Join("\n", trace.Recent));
                if (failure != null) Assert.Fail(report + "\n" + string.Join("\n", trace.Recent));

                Assert.AreEqual(level, trace.StartedLevel, report);
                Assert.AreEqual(1, trace.Finished, report);
                Assert.IsTrue(trace.Result.Team1IsAi, report);
                Assert.IsTrue(battle.IsMatchOver, report);
                Assert.IsTrue(trace.Turns[0] > 0 && trace.Turns[1] > 0, "两队都应实际进入回合\n" + report);
                Assert.Greater(trace.Weapons[0] + trace.Weapons[1], 0, "未观测到真实出手，不算自然战斗\n" + report);
            }
            finally
            {
                trace.Unsubscribe();
                SceneManager.sceneLoaded -= onLoaded;
                if (toggled && battle != null)
                {
                    battle.GetTeam(0).AiControlled = oldRedAi;
                    battle.GetTeam(1).AiControlled = oldBlueAi;
                }
                PendingLevel.ClearPending();
                Time.timeScale = oldScale;
                Random.state = oldRandom;
                ArtReviewCaptureOverride.LevelNumber = oldOverride;
            }
        }

        static float NaturalSpeed()
        {
            string raw = Environment.GetEnvironmentVariable("PC3D_NATURAL_AI_SPEED");
            return float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out float value)
                && !float.IsNaN(value) ? Mathf.Clamp(value, 1f, 4f) : 4f;
        }

        static int NaturalSeed(int level)
        {
            return int.TryParse(Environment.GetEnvironmentVariable("PC3D_NATURAL_AI_SEED"), out int seed)
                ? seed : DefaultSeed + level;
        }

        sealed class MatchTrace
        {
            readonly int _level;
            readonly Dictionary<string, int> _boardRepeats = new Dictionary<string, int>();
            readonly HashSet<int> _waterIds = new HashSet<int>();
            readonly Queue<string> _recent = new Queue<string>();
            int _damageEvents;
            int _died;
            int _detonations;
            float _damage;
            public BattleController Battle;
            public int StartedLevel;
            public int Finished;
            public MatchFinishedPayload Result;
            public float LastDecisionTime;
            public int LastCombatTurn;
            public int MaxRepeatedBoard;
            public readonly int[] Turns = new int[2];
            public readonly int[] Jumps = new int[2];
            public readonly int[] Weapons = new int[2];
            public int TurnCount => Turns[0] + Turns[1];
            public IEnumerable<string> Recent => _recent;

            public MatchTrace(int level) => _level = level;

            public void Subscribe()
            {
                EventBus.Subscribe(BattleEvents.BattleStarted, OnStarted);
                EventBus.Subscribe(BattleEvents.TurnStarted, OnTurn);
                EventBus.Subscribe(BattleEvents.ActionSelected, OnAction);
                EventBus.Subscribe(BattleEvents.CrewDamaged, OnDamage);
                EventBus.Subscribe(BattleEvents.CrewDied, OnDeath);
                EventBus.Subscribe(BattleEvents.ProjectileDetonated, OnDetonated);
                EventBus.Subscribe(BattleEvents.MatchFinished, OnFinished);
                LastDecisionTime = Time.fixedTime;
            }

            public void Unsubscribe()
            {
                EventBus.Unsubscribe(BattleEvents.BattleStarted, OnStarted);
                EventBus.Unsubscribe(BattleEvents.TurnStarted, OnTurn);
                EventBus.Unsubscribe(BattleEvents.ActionSelected, OnAction);
                EventBus.Unsubscribe(BattleEvents.CrewDamaged, OnDamage);
                EventBus.Unsubscribe(BattleEvents.CrewDied, OnDeath);
                EventBus.Unsubscribe(BattleEvents.ProjectileDetonated, OnDetonated);
                EventBus.Unsubscribe(BattleEvents.MatchFinished, OnFinished);
            }

            void OnStarted(BattleStartedPayload p) { StartedLevel = p.LevelNumber; Add($"start L{p.LevelNumber}"); }

            void OnTurn(TurnStartedPayload p)
            {
                if (p.TeamNumber < 1 || p.TeamNumber > 2) return;
                Turns[p.TeamNumber - 1]++;
                LastDecisionTime = Time.fixedTime;
                Add($"turn {TurnCount} team={p.TeamNumber} personal={p.TotalTurnsTaken}");
                if (Battle == null) return;
                string key = Fingerprint(p.TeamNumber);
                _boardRepeats.TryGetValue(key, out int previous);
                _boardRepeats[key] = previous + 1;
                MaxRepeatedBoard = Math.Max(MaxRepeatedBoard, previous + 1);
            }

            void OnAction(ActionSelectedPayload p)
            {
                if (p.TeamIndex < 0 || p.TeamIndex >= 2) return;
                if (p.Kind == BattleActionKind.ThrowSelf) Jumps[p.TeamIndex]++;
                if (p.Kind == BattleActionKind.UseWeapon) Weapons[p.TeamIndex]++;
                LastDecisionTime = Time.fixedTime;
                Add($"action {p.Kind} team={p.TeamIndex} crew={p.CrewId}");
            }

            void OnDamage(CrewDamagedPayload p)
            {
                if (p.Damage <= 0f) return;
                _damageEvents++;
                _damage += p.Damage;
                CombatProgress();
                Add($"damage team={p.TeamIndex} crew={p.CrewId} amount={p.Damage:F1} HP={p.Health}");
            }

            void OnDeath(CrewDiedPayload p)
            {
                _died++;
                CombatProgress();
                Add($"death team={p.TeamIndex} crew={p.CrewId} type={p.CrewType}");
            }

            void OnDetonated(ProjectileDetonatedPayload p)
            {
                _detonations++;
                Add($"detonate {p.Weapon} at {p.Position:F2}");
            }

            void OnFinished(MatchFinishedPayload p)
            {
                if (Finished++ == 0) Result = p;
                Add($"finish event={(MatchOutcome)p.Outcome} score={p.Score}");
            }

            public void RecordWater()
            {
                if (Battle == null) return;
                foreach (var crew in Battle.AllCrews)
                {
                    if (crew == null || !crew.Drowned || !_waterIds.Add(crew.CrewId)) continue;
                    CombatProgress();
                    Add($"water team={crew.TeamIndex} crew={crew.CrewId} at {crew.transform.position:F2}");
                }
            }

            void CombatProgress()
            {
                LastCombatTurn = TurnCount;
                LastDecisionTime = Time.fixedTime;
                MaxRepeatedBoard = 0;
                _boardRepeats.Clear();
            }

            string Fingerprint(int side)
            {
                var key = new StringBuilder().Append(side);
                foreach (var u in Battle.AllCrews)
                {
                    if (u == null || !u.Alive || u.Drowned) continue;
                    Vector3 p = u.transform.position;
                    key.Append('|').Append(u.CrewId).Append(':').Append(u.Health)
                        .Append(':').Append(Mathf.RoundToInt(p.x * 4f))
                        .Append(',').Append(Mathf.RoundToInt(p.y * 4f))
                        .Append(',').Append(Mathf.RoundToInt(p.z * 4f));
                    if (u.Inventory == null) continue;
                    foreach (var type in u.Inventory.ToWeaponIdList())
                        key.Append(';').Append((int)type);
                }
                return key.ToString();
            }

            public string Report(int seed, float speed, float game, float real, string failure)
            {
                var turn = Object.FindObjectOfType<TurnManager>();
                var interaction = Object.FindObjectOfType<BattleInteractionController>();
                int livingRed = Battle == null ? 0 : Battle.AllCrews.Count(c => c != null && c.Alive && c.TeamIndex == 0);
                int livingBlue = Battle == null ? 0 : Battle.AllCrews.Count(c => c != null && c.Alive && c.TeamIndex == 1);
                var unresolved = Battle == null ? Enumerable.Empty<string>() : Battle.AllCrews
                    .Where(c => c != null && c.Alive)
                    .Select(c => $"{c.TeamIndex}:{c.CrewId}/{c.Health}HP@{c.transform.position:F2}"
                        + $"g={c.IsGrounded}/mv={c.IsMoving()}/jump={c.IsJumping}");
                var flying = Battle == null ? Enumerable.Empty<string>() : Battle.AllProjectiles
                    .Where(p => p != null && p.IsInFlight)
                    .Select(p => $"{p.name}@{p.transform.position:F2}");
                string result = Finished > 0 ? ((MatchOutcome)Result.Outcome).ToString() : "未结算";
                return $"[NaturalAI] L{_level} seed={seed} x{speed:F1} game={game:F1}s wall={real:F1}s "
                    + $"turns={Turns[0]}+{Turns[1]} jumps={Jumps[0]}+{Jumps[1]} shots={Weapons[0]}+{Weapons[1]} "
                    + $"damage={_damageEvents}/{_damage:F1} detonate={_detonations} water={_waterIds.Count} death={_died} "
                    + $"alive={livingRed}+{livingBlue} result={result} finishEvents={Finished} "
                    + $"quietTurns={TurnCount - LastCombatTurn} repeatedBoard={MaxRepeatedBoard} "
                    + $"current={turn?.CurrentTeam?.TeamIndex} chosen={turn?.CurrentTeam?.SelectedCharacter?.CrewId} "
                    + $"idleFrames={turn?.InactivityFrames} op={interaction?.IsOperationActive} active={Battle?.IsAnythingActive()} "
                    + $"roster=[{string.Join("; ", unresolved)}] airborne=[{string.Join("; ", flying)}]"
                    + (failure == null ? "" : $" 失败：{failure}");
            }

            void Add(string line)
            {
                if (_recent.Count == 42) _recent.Dequeue();
                _recent.Enqueue($"{Time.fixedTime:F2}: {line}");
            }
        }
    }
}
