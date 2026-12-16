using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Levels;
using CheckersBrawl.Core;
using CheckersBrawl.Data;
using CheckersBrawl.Roguelike;
using CheckersBrawl.SceneArt;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace CheckersBrawl.Tests
{
    // Native A/B witness on the existing L9 board; no fixture teleports, terrain patches, seed/loot
    // replacement, simulated Damage event or synthetic AI decision. Like R98, red fires once then
    // passes. Free-battle supplies keep their real seed, so opt in and treat a missing witness as failure.
    public sealed class FlywheelRepeatPressureLiveTests
    {
        const string OptIn = "PC3D_FLYWHEEL_REPEAT_LIVE";
        const string FixtureOptIn = "PC3D_FLYWHEEL_REPEAT_R98_FIXTURE";
        const int BlueTurnLimit = 26;
        static string _saveRoot;

        static bool Enabled(string flag) => Application.isBatchMode && Environment.GetEnvironmentVariable(flag) == "1";

        [GameBootstrap(GameBootstrapPhase.ResetStatics, order: -90)]
        static void IsolateSaveBeforeAwake()
        {
            if (!Enabled(OptIn) && !Enabled(FixtureOptIn)) return;
            _saveRoot = Path.Combine(Path.GetTempPath(), "pc3d-flywheel-repeat-save-" + Guid.NewGuid().ToString("N"));
            var host = new GameObject("FlywheelRepeatIsolatedServices");
            host.SetActive(false);
            Object.DontDestroyOnLoad(host);
            var loader = host.AddComponent<SceneLoader>();
            var save = host.AddComponent<SaveManager>();
            save.SaveRootPath = _saveRoot;
            Services.Register(loader);
            Services.Register(save);
            host.SetActive(true);
        }

        sealed class Turn
        {
            public readonly int Number;
            public readonly List<ThrowFeedbackPayload> Began = new List<ThrowFeedbackPayload>();
            public readonly List<ThrowFeedbackPayload> Resolved = new List<ThrowFeedbackPayload>();
            public readonly List<CrewDamagedPayload> Damage = new List<CrewDamagedPayload>();
            public readonly List<CrewDiedPayload> Exits = new List<CrewDiedPayload>();
            public readonly List<ActionSelectedPayload> Actions = new List<ActionSelectedPayload>();
            public Vector3 Depart, Fire;
            public bool GroundedAtFire;
            public int Prepared = -1;
            public BattleAiPlan? Baseline, WithHistory;
            public BattleAiRepeatPressure.Evidence? History;

            public Turn(int number) { Number = number; }

            public bool TryReadChip(out ThrowFeedbackPayload hit)
            {
                hit = default;
                if (Began.Count != 1 || Resolved.Count != 1 || Damage.Count != 1 || Exits.Count != 0 ||
                    Actions.Any(x => x.Kind == BattleActionKind.ThrowSelf))
                    return false;
                hit = Resolved[0];
                var removed = Damage[0];
                return hit.Token == Began[0].Token && hit.Weapon == WeaponId.Cannonball &&
                    hit.End == ThrowEndKind.Burst && hit.Damage >= 1 && hit.Damage <= 5 &&
                    hit.VictimId == removed.CrewId && removed.TeamIndex == 0 && removed.HealthRemoved == hit.Damage &&
                    hit.Impact.HasValue;
            }
        }

        [UnityTest, Timeout(160000)]
        public IEnumerator L09_TwoCompletedRealChipsThenCompareAndExecuteAUsefulSamePawnJump() => Run(false);

        [UnityTest, Timeout(160000)]
        public IEnumerator L09_R98T18Snapshot_TwoRealChipsThenOneUsefulSamePawnHop() => Run(true);

        static IEnumerator Run(bool fixture)
        {
            string flag = fixture ? FixtureOptIn : OptIn;
            if (!Enabled(flag)) Assert.Ignore($"独立原生批显式设置 {flag}=1；自由对战空投种子不注入。");
            HeadlessFrustumNoise.Suppress();
            yield return SceneFlowTests.LoadBootstrapperFresh();
            yield return SceneFlowTests.WaitForScene(SceneNames.MainMenu);
            yield return SceneFlowTests.WaitForTransitionEnd();
            Assert.That(_saveRoot, Is.Not.Null.And.Not.Empty);
            Assert.That(SaveManager.Instance.SaveRootPath, Is.EqualTo(_saveRoot), "不能读取或写入实际玩家档");
            Assert.That(RoguelikeRunApi.HasPlayerRun || RoguelikeRunApi.BattleRequested || HotSeatSession.Active, Is.False);
            Assert.That(PendingLevel.SetPending(9), Is.True);
            EventBus.Publish(SceneEvents.ChangeScene, SceneNames.Battle);
            yield return SceneFlowTests.WaitForScene(SceneNames.Battle);
            yield return SceneFlowTests.WaitForTransitionEnd();

            var battle = Object.FindObjectOfType<BattleController>();
            var turns = Object.FindObjectOfType<TurnManager>();
            var input = Object.FindObjectOfType<BattleInteractionController>();
            Assert.That(new object[] { battle, turns, input }, Has.All.Not.Null);
            Assert.That(battle.LevelNumber, Is.EqualTo(9));
            Assert.That(battle.IsPlayerRunBattle, Is.False);
            var red = battle.GetTeam(0);
            var blue = battle.GetTeam(1);
            Assert.That(red.AiControlled, Is.False);
            Assert.That(blue.AiControlled, Is.True);
            Assert.That(battle.AllCrews.Count, Is.EqualTo(8));
            if (fixture) yield return RestoreR98Snapshot(battle, turns, red, blue);

            // Production history is read, never seeded or changed. Actual HP events below
            // independently corroborate the token that generated each sample.
            var ledgerField = typeof(TurnManager).GetField("_aiRepeat", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(ledgerField);
            var ledger = (BattleAiRepeatPressure[])ledgerField.GetValue(turns);
            var completed = new List<Turn>();
            Turn current = null, positive = null;
            int observedFallback = 0, redThrows = 0;
            bool askedToFire = false;
            float oldScale = Time.timeScale;
            AimMode oldAim = AimSettings.Mode;

            CrewBase Pawn(int id) => battle.AllCrews.FirstOrDefault(c => c != null && c.CrewId == id);
            void OnTurn(TurnStartedPayload started)
            {
                if (started.TeamNumber == blue.Number)
                    current = new Turn(started.TotalTurnsTaken);
                else if (current != null)
                {
                    completed.Add(current);
                    current = null;
                }
            }
            void OnPrepare(int id)
            {
                if (current == null || current.Actions.Count != 0 || turns.CurrentTeam != blue) return;
                // Preparations may be invalidated by actual movement before a shot. Keep only
                // the most recent pre-action decision and do not confuse post-jump prep with it.
                current.Prepared = id;
                current.Baseline = current.WithHistory = null;
                var board = battle.AllCrews.Where(c => c != null && c.Alive).Select(c =>
                    new BattleAiRepeatPressure.Pawn(c.CrewId, c.TeamIndex, c.Health, c.transform.position)).ToArray();
                current.History = ledger[1].Get(board);
                if (!current.History.HasValue) return;
                CompareAtRealDecision(battle, blue, red, current);
            }
            void OnAction(ActionSelectedPayload p)
            {
                if (p.TeamIndex == 0)
                {
                    if (p.Kind == BattleActionKind.UseWeapon) redThrows++;
                    return;
                }
                if (current == null) return;
                current.Actions.Add(p);
                var unit = Pawn(p.CrewId);
                if (p.Kind == BattleActionKind.ThrowSelf) current.Depart = unit.transform.position;
                if (p.Kind == BattleActionKind.UseWeapon &&
                    current.Actions.Count(a => a.Kind == BattleActionKind.UseWeapon) == 1)
                {
                    current.Fire = unit.transform.position;
                    current.GroundedAtFire = unit.IsGrounded;
                }
            }
            void OnBegan(ThrowFeedbackPayload p) { if (current != null && p.TeamIndex == 1) current.Began.Add(p); }
            void OnResolved(ThrowFeedbackPayload p) { if (current != null && p.TeamIndex == 1) current.Resolved.Add(p); }
            void OnDamage(CrewDamagedPayload p) { if (current != null) current.Damage.Add(p); }
            void OnExit(CrewDiedPayload p) { if (current != null) current.Exits.Add(p); }

            EventBus.Subscribe(BattleEvents.TurnStarted, OnTurn);
            EventBus.Subscribe(BattleEvents.AiActionPreparing, OnPrepare);
            EventBus.Subscribe(BattleEvents.ActionSelected, OnAction);
            EventBus.Subscribe(BattleEvents.ThrowBegan, OnBegan);
            EventBus.Subscribe(BattleEvents.ThrowResolved, OnResolved);
            EventBus.Subscribe(BattleEvents.CrewDamaged, OnDamage);
            EventBus.Subscribe(BattleEvents.CrewDied, OnExit);
            try
            {
                AimSettings.SetCached(AimMode.Point);
                Time.timeScale = 4f;
                yield return new WaitForSeconds(.8f);
                int checkedTurns = 0;
                float deadline = Time.realtimeSinceStartup + 85f;
                int maxBlue = fixture ? 3 : BlueTurnLimit;
                while (Time.realtimeSinceStartup < deadline && completed.Count <= maxBlue)
                {
                    if (battle.IsMatchOver && current != null && !battle.IsAnythingActive())
                    {
                        completed.Add(current);
                        current = null;
                    }
                    while (checkedTurns < completed.Count)
                    {
                        int index = checkedTurns++;
                        Turn now = completed[index];
                        if (fixture && index < 2)
                        {
                            Assert.That(now.Number, Is.EqualTo(9 + index));
                            Assert.That(now.TryReadChip(out var actualChip), Is.True,
                                $"夹具第 {now.Number} 队回没有如实复现原来的实际小伤。");
                            Assert.That(actualChip.CrewId, Is.EqualTo(7));
                            Assert.That(actualChip.VictimId, Is.EqualTo(4));
                            Assert.That(Vector3.Distance(actualChip.Impact.Value,
                                new Vector3(51.068f, 3.746f, 13.507f)), Is.LessThan(.15f),
                                "夹具不能用不同角度、时序或爆点的一小发冒充同一墙位。");
                        }
                        if (index < 2 || !now.History.HasValue || !now.Baseline.HasValue || !now.WithHistory.HasValue ||
                            !completed[index - 2].TryReadChip(out var first) || !completed[index - 1].TryReadChip(out var second))
                            continue;
                        var proof = now.History.Value;
                        var ordinary = now.Baseline.Value;
                        var candidate = now.WithHistory.Value;
                        if (first.CrewId != proof.Shooter || second.CrewId != proof.Shooter ||
                            first.VictimId != proof.Victim || second.VictimId != proof.Victim ||
                            ordinary.Kind != BattleAiActionKind.Shoot || ordinary.Weapon != WeaponId.Cannonball ||
                            ordinary.CrewId != proof.Shooter)
                            continue;
                        if (candidate.Kind == BattleAiActionKind.Shoot && candidate.CrewId == proof.Shooter)
                        {
                            Assert.That(now.TryReadChip(out _), Is.True,
                                "没有更好的炮位时，真实动作仍应是那发合法保底炮。");
                            observedFallback++;
                            continue;
                        }
                        if (candidate.Kind != BattleAiActionKind.Jump || candidate.CrewId == proof.Shooter) continue;

                        var hops = now.Actions.Where(a => a.Kind == BattleActionKind.ThrowSelf).ToArray();
                        var shots = now.Actions.Where(a => a.Kind == BattleActionKind.UseWeapon).ToArray();
                        Assert.That(now.Prepared, Is.EqualTo(candidate.CrewId));
                        Assert.That(hops.Select(a => a.CrewId), Is.EqualTo(new[] { candidate.CrewId }), "只用掉一次真跳");
                        Assert.That(shots.Length, Is.GreaterThanOrEqualTo(1));
                        Assert.That(shots.Select(a => a.CrewId), Has.All.EqualTo(candidate.CrewId), "跳后仍必须是同一棋");
                        Assert.That(now.GroundedAtFire, Is.True);
                        Assert.That(Vector3.Distance(now.Depart, now.Fire), Is.GreaterThan(1f), "不是原地播放器动作");
                        var thrown = now.Began.First(p => p.CrewId == candidate.CrewId);
                        var settled = now.Resolved.Single(p => p.Token == thrown.Token);
                        int enemyDamage = now.Damage.Where(h => h.TeamIndex == 0).Sum(h => h.HealthRemoved);
                        var hurtVictims = now.Damage.Where(h => h.TeamIndex == 0 && h.HealthRemoved > 0)
                            .Select(h => h.CrewId).ToArray();
                        bool ringOut = now.Exits.Any(x => x.TeamIndex == 0 && hurtVictims.Contains(x.CrewId) &&
                            (x.Cause == CrewExitKind.Water || x.Cause == CrewExitKind.OutOfBounds));
                        Assert.That(settled.Damage > 0 && enemyDamage > 0 &&
                            (enemyDamage >= proof.Damage + 5 || ringOut), Is.True,
                            $"真投已落定但收益不足：直扣={settled.Damage}；对手实扣={enemyDamage}；旧擦伤={proof.Damage}；推出={ringOut}");
                        Debug.Log($"[FlywheelRepeatLive] positive turns={completed[index - 2].Number}," +
                            $"{completed[index - 1].Number},{now.Number} chips={first.Damage},{second.Damage} " +
                            $"old={proof.Shooter}->{proof.Victim} new={candidate.CrewId} token={thrown.Token} " +
                            $"depart={now.Depart:F3} fire={now.Fire:F3} damage={enemyDamage} ringOut={ringOut}");
                        positive = now;
                        break;
                    }
                    if (positive != null || (fixture && completed.Count >= maxBlue) ||
                        (battle.IsMatchOver && current == null)) break;
                    if (turns.CurrentTeam == red && !red.IsTurnComplete && !battle.IsAnythingActive() &&
                        input.State != InteractionState.Executing)
                    {
                        var actor = red.FirstAlive();
                        if (actor != null && (input.SelectedCharacter == actor || input.SelectUnit(actor)))
                        {
                            if (!fixture && redThrows == 0 && !askedToFire && BattleApi.SelectWeapon((int)WeaponId.Cannonball))
                            {
                                askedToFire = true;
                                input.ReviewPointAimWorldTarget = blue.FirstAlive().transform.position;
                                yield return null;
                                yield return null;
                                BattleApi.ConfirmOperation();
                                input.ReviewPointAimWorldTarget = null;
                            }
                            else if (fixture || redThrows > 0) BattleApi.EndGo();
                        }
                    }
                    yield return null;
                }
                Assert.That(redThrows, Is.EqualTo(fixture ? 0 : 1),
                    fixture ? "定局夹具只按正常入口过手，之后不改变血量。"
                            : "用真正的首发打开自然对局，不通过提前扣血布置目标");
                Assert.That(positive, Is.Not.Null,
                    $"没有得到真实替代动作证据。蓝方已完成 {completed.Count} 队回；" +
                    $"实际保留擦炮 {observedFallback} 次；history={completed.Count(x => x.History.HasValue)}。" +
                    "自由空投可改变自然分支；未命中场景也不应报通过。");
            }
            finally
            {
                input.ReviewPointAimWorldTarget = null;
                AimSettings.SetCached(oldAim);
                Time.timeScale = oldScale;
                EventBus.Unsubscribe(BattleEvents.TurnStarted, OnTurn);
                EventBus.Unsubscribe(BattleEvents.AiActionPreparing, OnPrepare);
                EventBus.Unsubscribe(BattleEvents.ActionSelected, OnAction);
                EventBus.Unsubscribe(BattleEvents.ThrowBegan, OnBegan);
                EventBus.Unsubscribe(BattleEvents.ThrowResolved, OnResolved);
                EventBus.Unsubscribe(BattleEvents.CrewDamaged, OnDamage);
                EventBus.Unsubscribe(BattleEvents.CrewDied, OnExit);
                PendingLevel.ClearPending();
            }
        }


        // Explicit fixture, not an R98 replay. Observed pre-action data are kept as data
        // (feet, HP and complete stock); unknown RNG state is never supplied to the game.
        sealed class RecordedSeat
        {
            internal readonly int Id, Health;
            internal readonly Vector3 Feet;
            internal readonly WeaponId[] Stock;
            internal RecordedSeat(int id, int health, float x, float y, float z, params WeaponId[] stock)
            {
                Id = id;
                Health = health;
                Feet = new Vector3(x, y, z);
                Stock = stock;
            }
        }

        static readonly RecordedSeat[] R98Seats =
        {
            new RecordedSeat(0, 30, 17.689f, 4.754f, 23.287f,
                WeaponId.Anchor, WeaponId.Banana, WeaponId.Boulder, WeaponId.Seagull),
            new RecordedSeat(1, 81, 38.307f, 3.004f, 48.184f, WeaponId.Boulder),
            new RecordedSeat(3, 100, 11f, 5.504f, 42.4f,
                WeaponId.TidalWave, WeaponId.Dynamite, WeaponId.RumBottle),
            new RecordedSeat(4, 70, 50.877f, 2.504f, 11.726f,
                WeaponId.WoodenCrate, WeaponId.CherryBomb, WeaponId.Mine),
            new RecordedSeat(5, 100, 29.7f, 3.504f, 52.7f,
                WeaponId.WoodenCrate, WeaponId.CherryBomb, WeaponId.Mine),
            // Duplicate packages are real: the two pickups on team turns 10 and 14 remain
            // in receipt order. The intermediate Dynamite was actually spent on turn 10.
            new RecordedSeat(7, 100, 52.54f, 1.503f, 27.248f,
                WeaponId.GunpowderBarrel, WeaponId.ParachuteBomb, WeaponId.VoodooDoll, WeaponId.GunpowderBarrel,
                WeaponId.TidalWave, WeaponId.Seagull, WeaponId.Anchor, WeaponId.TidalWave),
        };

        static IEnumerator RestoreR98Snapshot(BattleController battle, TurnManager turns, BattleTeam red, BattleTeam blue)
        {
            const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
            var stock = typeof(CrewBase).GetField("_inventory", Private);
            var hp = typeof(CrewBase).GetField("_health", Private);
            var alive = typeof(CrewBase).GetField("_alive", Private);
            var drops = typeof(BattleSupply).GetField("_dropCount", Private);
            var nextDrop = typeof(BattleSupply).GetField("_nextDropTurn", Private);
            var startDescent = typeof(BattleSupply).GetMethod("StartDescent", Private);
            var ferry = Object.FindObjectOfType<FlywheelFerry>();
            Assert.That(new object[] { stock, hp, alive, drops, nextDrop, startDescent, ferry, battle.Supplies },
                Has.All.Not.Null);
            Assert.That(turns.CurrentTeam, Is.SameAs(red));
            Assert.That(red.TotalTurnsTaken, Is.EqualTo(1));
            Assert.That(blue.TotalTurnsTaken, Is.Zero);
            Assert.That(battle.Supplies.Busy, Is.False);

            // Advance through real turn transitions before restoring the board. This advances the
            // travelling ferry and belt schedule exactly through eight completed blue turns. No AI
            // action or fabricated event counts toward the witness, which subscribes after this step.
            blue.AiControlled = false;
            try
            {
                for (int i = 0; i < 16; i++)
                    turns.RequestEndTurn();
                Assert.That(turns.CurrentTeam, Is.SameAs(red));
                Assert.That(red.TotalTurnsTaken, Is.EqualTo(9));
                Assert.That(blue.TotalTurnsTaken, Is.EqualTo(8));
                Assert.That(ferry.StopIndex, Is.EqualTo(3));
                Assert.That(ferry.Visible && !ferry.IsFlying, Is.True, "R98 T18 前渡台已在末站等候。");

                foreach (var piece in battle.AllCrews)
                {
                    var saved = R98Seats.FirstOrDefault(s => s.Id == piece.CrewId);
                    if (saved == null)
                    {
                        Assert.That(piece.CrewId, Is.EqualTo(2).Or.EqualTo(6));
                        // Restore the already absent chessmen, without killing them in-game or claiming any damage.
                        alive.SetValue(piece, false);
                        piece.gameObject.SetActive(false);
                        continue;
                    }

                    // LocalDuelTrace.Position is foot, not transform root. Use the *instantiated* crew
                    // collider dimensions; Unity mesh/frame scales need not match assumptions in the TSV.
                    Vector3 pivot = saved.Feet + Vector3.up * piece.WorldHalfExtents.y - piece.ColliderCenterOffset;
                    piece.transform.position = pivot;
                    if (piece.Body != null) piece.Body.position = pivot;
                    Assert.That(saved.Health, Is.InRange(1, piece.MaxHealth));
                    hp.SetValue(piece, saved.Health); // Initial fixture data, before subscribing to any live outcome.
                    var stacks = new List<WeaponStack> { new WeaponStack(WeaponId.Cannonball, 10),
                        new WeaponStack(WeaponId.PiecesOfEight, 1) };
                    stacks.AddRange(saved.Stock.Select(id => new WeaponStack(id, 1)));
                    var restoredBag = new WeaponInventory(stacks);
                    stock.SetValue(piece, restoredBag);
                    Assert.That(restoredBag.ToWeaponIdList(), Is.EqualTo(stacks.Select(w => w.id)));
                    Assert.That(restoredBag.CountUses(WeaponId.Cannonball), Is.EqualTo(int.MaxValue));
                    Assert.That(restoredBag.CountUses(WeaponId.PiecesOfEight), Is.EqualTo(8));
                }
                Physics.SyncTransforms();
                // Third real sealed crate, already landed in the R98 T18 snapshot. Restore its recorded
                // support and generation/cadence through normal descent and touch logic, not a reward grant.
                Vector3 observedCrate = new Vector3(52.139f, 2.509f, 19.459f);
                Assert.That(battle.PhysicsWorld.TerrainCollision.SampleTopY(
                    observedCrate.x, observedCrate.z, observedCrate.y + .35f, out float floor), Is.True);
                Assert.That(Mathf.Abs(floor - observedCrate.y), Is.LessThan(.05f), "未恢复 R98 箱所处的真实甲板。");
                drops.SetValue(battle.Supplies, 2);
                nextDrop.SetValue(battle.Supplies, 18); // Third drop began during T14; normal replay may drop again only when due.
                const int thirdDropPlacementSeed = 17 + 2 * 97 + (14 - 1) * 11;
                startDescent.Invoke(battle.Supplies,
                    new object[] { new Vector3(observedCrate.x, floor, observedCrate.z), thirdDropPlacementSeed });

                for (int i = 0; i < 100 && (!battle.Supplies.Resting || battle.IsAnythingActive()); i++)
                    yield return new WaitForFixedUpdate();
                Assert.That(battle.IsAnythingActive(), Is.False);
                Assert.That(battle.Supplies.Resting, Is.True);
                Assert.That(battle.Supplies.Busy, Is.False, "箱必须尚未领取，不得为了锁分支替换或抽取内容。");
                Assert.That(Vector3.Distance(battle.Supplies.Floor, observedCrate), Is.LessThan(.08f));
                Assert.That(battle.AllCrews.Count(c => c.Alive), Is.EqualTo(R98Seats.Length));
                foreach (var saved in R98Seats)
                {
                    var piece = battle.AllCrews.First(c => c.CrewId == saved.Id);
                    Vector3 feet = piece.PhysicsCenter - Vector3.up * piece.WorldHalfExtents.y;
                    Assert.That(piece.IsGrounded, Is.True, $"R98 #{saved.Id} 未真实站稳。");
                    Assert.That(Vector3.Distance(feet, saved.Feet), Is.LessThan(.08f), $"R98 #{saved.Id} 脚底未对齐。");
                    Assert.That(piece.Health, Is.EqualTo(saved.Health));
                    Assert.That(ferry.Aboard(piece), Is.False, "不能把静态截图中的棋错误放成渡台乘客。");
                }
                Debug.Log($"[FlywheelRepeatLive] R98 fixture ready turns={red.TotalTurnsTaken}/{blue.TotalTurnsTaken} " +
                    $"ferry={ferry.StopIndex} sealedCrate={battle.Supplies.Floor:F3}; prizes use the actual (unobserved) free-battle RNG");
            }
            finally { blue.AiControlled = true; }
        }

        static void CompareAtRealDecision(BattleController battle, BattleTeam blue, BattleTeam red, Turn turn)
        {
            // Read-only fresh planner: use the real map/units, the current crate, and the same
            // opening field options. Neither forecast is executed; actual AI owns the whole turn.
            var actors = blue.Characters.Where(c => c != null && c.Alive).Select(c => new BattleAiActor(c.CrewId,
                c.transform.position, c.PhysicsCenter, c.WorldHalfExtents, c.Inventory,
                c.IsGrounded && c.CurrentAction.CanThrow, c.CurrentAction.CanShoot)).ToArray();
            var opponents = red.Characters.Where(c => c != null && c.Alive).Select(c => new BattleAiTarget(
                c.transform.position, c.Health, c.MaxHealth, false, c.CrewId)).ToArray(); // This is free battle, not a crown encounter.
            BattleAiPlan? supply = null;
            if (battle.Supplies != null && battle.Supplies.TryJump(blue, out var reachable)) supply = reachable;
            var fields = new List<BattleAiFieldOption>();
            if (!battle.IsFieldWeaponActive)
                foreach (var unit in blue.Characters)
                {
                    if (unit == null || !unit.Alive) continue;
                    foreach (var id in new[] { WeaponId.Anchor, WeaponId.TidalWave })
                        if (battle.TryPlanFieldWeapon(unit, id, out var aim, out float value) &&
                            battle.TryPreviewFieldWeapon(unit, id, aim, out _))
                            fields.Add(new BattleAiFieldOption(unit.CrewId, id, aim, value));
                    if (battle.TryPlanGull(unit, out var flight, out float gullValue))
                        fields.Add(new BattleAiFieldOption(unit.CrewId, WeaponId.Seagull, flight, gullValue));
                }
            var planner = new BattleAiTurnPlanner();
            if (planner.TryPlan(actors, opponents, battle.PhysicsWorld, null, true, default, supply, fields, out var plain) &&
                plain.TargetIndex >= 0 && plain.TargetIndex < opponents.Length &&
                opponents[plain.TargetIndex].CrewId == turn.History.Value.Victim)
                turn.Baseline = plain;
            if (planner.TryPlan(actors, opponents, battle.PhysicsWorld, null, true, default, supply, fields,
                    out var candidate, turn.History))
                turn.WithHistory = candidate;
            Debug.Log($"[FlywheelRepeatLive] turn={turn.Number} history={turn.History?.Shooter}->{turn.History?.Victim} " +
                $"baseline={turn.Baseline?.Kind}/{turn.Baseline?.CrewId} historyPlan={turn.WithHistory?.Kind}/{turn.WithHistory?.CrewId} " +
                $"actualPrep={turn.Prepared} probes={planner.LastRepositionProbes} trials={planner.LastSpeculativeTrajectoryCount}");
        }
    }
}
