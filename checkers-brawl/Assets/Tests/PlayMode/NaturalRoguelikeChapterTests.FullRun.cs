using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using CheckersBrawl.Battle;
using CheckersBrawl.Combat;
using CheckersBrawl.Core;
using CheckersBrawl.Data;
using CheckersBrawl.Roguelike;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace CheckersBrawl.Tests
{
    public sealed partial class NaturalRoguelikeChapterTests
    {
        const string EnableFullRun = "PC3D_NATURAL_FULL_RUN";
        const string EnableConcede = "PC3D_DEMO_CONCEDE";
        const float FullRunSeconds = 900f;
        static readonly DieKind[] DieOrder =
            { DieKind.D8, DieKind.D10, DieKind.D12, DieKind.D6, DieKind.D4, DieKind.D20, DieKind.Percentile };
        // 读取正式战斗画到棋子头顶的同一王冠归属；不读取敌方决策、箱内物品或随机数。
        static readonly MethodInfo HasVisibleCrown = typeof(BattleController).GetMethod("HasCrown",
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        static string _fullRunStartupSaveRoot;

        [GameBootstrap(GameBootstrapPhase.Initialize, order: -100)]
        static void IsolateFullRunBeforeSaveReaders()
        {
            if (!Application.isBatchMode || (Environment.GetEnvironmentVariable(EnableFullRun) != "1"
                && Environment.GetEnvironmentVariable(EnableConcede) != "1"
                && Environment.GetEnvironmentVariable(Enable) != "1"
                && Environment.GetEnvironmentVariable(EnablePolarOpening) != "1"
                && Environment.GetEnvironmentVariable(EnablePolarSlice) != "1")) return;
            var save = SaveManager.Instance;
            if (save == null) return;
            _fullRunStartupSaveRoot = Path.Combine(Path.GetTempPath(), "pc3d-full-run-boot-" + Guid.NewGuid().ToString("N"));
            save.SaveRootPath = _fullRunStartupSaveRoot;
            Debug.Log("[RogueNatural] FULL_RUN_SAVE_ISOLATED 已在进度读者前使用临时存档");
        }

        [UnityTest]
        public IEnumerator PlayerInput_FullRunReportsNaturalOutcomeAndRestarts() =>
            WithinFullRunBudget(FullRunThroughPlayerEntry());

        // Read-only diagnostic running alongside the real test; it never waits on behalf
        // of the player loop or writes a simulated result back into the live projectile.
        static IEnumerator ObserveStalledProjectile(BattleController battle, BattleInteractionController input, BattleTrace trace)
        {
            var nextStep = new WaitForFixedUpdate();
            WeaponProjectile shot = null;
            float started = 0f;
            int samples = 0;
            while (trace.Outcome == null && battle != null && input != null)
            {
                yield return nextStep;
                if (battle == null || input == null) yield break;
                if (input.State != InteractionState.Executing)
                {
                    shot = null;
                    continue;
                }
                if (shot == null || !shot.IsInFlight)
                {
                    shot = battle.AllProjectiles.FirstOrDefault(p => p != null && p.IsInFlight);
                    samples = 0;
                    started = Time.fixedTime;
                }
                if (shot == null || samples >= 8 || Time.fixedTime - started <= 5f) continue;
                try
                {
                    trace.Log(SampleStalledProjectile(battle.PhysicsWorld, shot, ++samples, Time.fixedTime - started));
                }
                catch (Exception exception)
                {
                    trace.Log($"弹体长飞遥测不可用：{exception.Message}");
                    samples = 8; // optional evidence must not change the test outcome
                }
            }
        }

        static string SampleStalledProjectile(BattlePhysicsWorld world, WeaponProjectile shot, int frame, float age)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            T Read<T>(string field) => (T)typeof(WeaponProjectile).GetField(field, flags).GetValue(shot);
            Vector3 p = Read<Vector3>("_position"), v = Read<Vector3>("_velocity"), half = Read<Vector3>("_halfExtents");
            bool flight = Read<bool>("_inFlight"), placed = Read<bool>("_placed"), clicked = Read<bool>("_pendingClickDetonate");
            var policy = Read<CheckersBrawl.Data.WeaponTrigger>("_effectiveTrigger");
            var state = $"弹体长飞 {frame}/8 {shot.WeaponId} age={age:F5} t={Time.fixedTime:F5} p={p:F7} v={v:F7}" +
                $" flight={flight} placed={placed} click={clicked} trigger={policy}";
            // Boulder and the player-steered parasol change the integration itself.
            if (world == null || shot.WeaponId == WeaponId.Boulder || shot.WeaponId == WeaponId.ParachuteBomb)
                return state + " (非标准抛体，不推算下一碰撞)";

            var profile = Read<ProjectileProfile>("_profile");
            float gravity = profile.UsesGravity ? StandardThrowRules.LaunchGravityY * profile.GravityScale : 0f;
            int ignore = Read<int>("_ignoreCrewId");
            Vector3 p1 = p, v1 = v;
            BallisticHit hit = BallisticHit.None;
            bool hitNow = !placed && world.SimulateStep(ref p1, ref v1, half, gravity, Time.fixedDeltaTime, ignore,
                Read<bool>("_stopOnContact"), Read<float>("_friction"), Read<float>("_bounce"), out hit);
            float snap = (float)typeof(WeaponProjectile).GetField("RestSnapSpeed",
                BindingFlags.Static | BindingFlags.NonPublic).GetRawConstantValue();
            bool snapped = placed || v1.sqrMagnitude < snap * snap;
            WeaponProjectile.FlashRestComponents(snapped ? Vector3.zero : v1, out float vx, out float vy);
            var context = new TriggerContext(hitNow, clicked, false, vx, vy,
                Read<bool>("_fuseArmed"), Read<int>("_fuseFramesRemaining"));
            bool missed = hit.Kind == BallisticHitKind.Water || hit.Kind == BallisticHitKind.OutOfBounds;
            bool trigger = !missed && ProjectileTriggerRules.ShouldDetonateThisFrame(policy, context);

            string Support(Vector3 offset)
            {
                var terrain = world.TerrainCollision;
                if (terrain == null || !terrain.Raycast(p + offset + Vector3.up * (half.y + .25f),
                    Vector3.down, half.y * 2f + 1.25f, out var floor)) return "无";
                float gap = p.y - half.y - floor.SurfacePoint.y;
                return $"{floor.Kind}#{floor.TerrainColliderId}@{floor.SurfacePoint.y:F7}/{gap:F7}";
            }
            return state + $" next={hit.Kind} obs={hit.ObstacleId} terrain={hit.TerrainColliderId} n={hit.Normal:F7}" +
                $" cp={hit.SurfacePoint:F7} p1={p1:F7} v1={v1:F7} g={gravity:F5} hit={hitNow}" +
                $" support center/west/east/south/north={Support(Vector3.zero)}|{Support(Vector3.left * half.x)}|" +
                $"{Support(Vector3.right * half.x)}|{Support(Vector3.back * half.z)}|{Support(Vector3.forward * half.z)}" +
                $" downNow={v.y < 0f} snap={snapped} flashXZ={vx:F7} flashY={vy:F7}" +
                $" stopIfNoContact={snapped && !hitNow} genericTrigger={trigger} sweepMiss={missed}";
        }

        IEnumerator FullRunThroughPlayerEntry()
        {
            yield return EnterModeAndSeed();
            RoguelikeRunState run = RoguelikeRunApi.Run;
            var wins = new List<string>();
            int totalDiceShots = 0;
            for (int stage = 0; stage < RoguelikeRules.TotalBattleLevels; stage++)
            {
                int chapter = 1 + stage / RoguelikeRules.LevelsPerChapter;
                int floor = 1 + stage % RoguelikeRules.LevelsPerChapter;
                Assert.AreSame(run, RoguelikeRunApi.Run, "同一次冒险不能在换门或工坊中意外重开");
                Assert.AreEqual(chapter, run.CurrentChapter);
                Assert.AreEqual(floor, run.CurrentLevel);
                Assert.AreEqual(floor == RoguelikeRules.BossLevelWithinChapter, run.CurrentNode == NodeType.Boss);
                Assert.IsFalse(run.RunFailed || run.RunComplete || run.HasPendingLoot || run.HasPendingRoute || run.WorkshopPending,
                    "进入真实出战前上一个节点必须收口");
                var trace = new BattleTrace(_seed, run, false);
                if (RunChoices) EventBus.Subscribe(BattleEvents.OperationChanged, ObserveChoiceRoll);
                try { yield return PlayWithNaturalAnchorEvidence(run, trace); }
                finally
                {
                    if (RunChoices) EventBus.Unsubscribe(BattleEvents.OperationChanged, ObserveChoiceRoll);
                }
                totalDiceShots += trace.DiceShots;
                if (RunChoices)
                    Debug.Log($"[RunChoices] {chapter}-{floor} 地图={trace.Map} 路线={run.CurrentNode} " +
                        $"结果={trace.Outcome} 实掷={trace.DiceShots} 剩余复活={run.ReviveQuota}");

                if (trace.Outcome != MatchOutcome.Team0Win)
                {
                    Assert.AreEqual(MatchOutcome.LevelFailed, trace.Outcome, trace.Report("非预期的失败类型"));
                    string cause = trace.Battle.LostCrown ? "红冠出局" :
                        !trace.Battle.GetTeam(0).AnyAlive ? "红队全员出局" : "其他原生失败条件";
                    Assert.IsTrue(run.RunFailed, trace.Report("真实败局必须标记冒险失败"));
                    AssertTerminalWithoutOldOffers(run);
                    yield return ReturnThroughResult();
                    if (RunChoices && stage > 0) yield return RestartFromUnlockedKit(run);
                    else yield return VerifyCleanRestart(run);
                    string loss = trace.Report($"FULL_RUN_NOT_CLEARED 自然败退于 {chapter}-{floor}；原因={cause}；"
                        + $"此前胜场={string.Join(",", wins)}；真实掷骰={totalDiceShots} 次；已验证重开");
                    if (_requireClear) Assert.Fail(loss);
                    Debug.Log(loss);
                    yield break;
                }

                VerifyNativeVictory(trace, run);
                wins.Add($"{chapter}-{floor}#{trace.Map}");
                bool final = stage == RoguelikeRules.TotalBattleLevels - 1;
                bool visit = RunChoices && stage == 0 && Environment.GetEnvironmentVariable("PC3D_NATURAL_STATION") == "1";
                if (!visit) yield return ReturnThroughResult();
                if (final)
                {
                    AssertTerminalWithoutOldOffers(run);
                    Assert.IsFalse(run.RunFailed, trace.Report("最终首领胜利却标记为失败"));
                    Assert.IsTrue(RoguelikeRunApi.Unlocks.HasMilestone(RoguelikeMilestone.CompleteRun),
                        "正式通关没有触发真实通关里程碑");
                    if (RunChoices && stage > 0) yield return RestartFromUnlockedKit(run);
                    else yield return VerifyCleanRestart(run);
                    Debug.Log("[RogueNatural] FULL_RUN_CLEARED 真实全胜并重新开局；胜场="
                        + string.Join(",", wins) + "；真实掷骰次数=" + totalDiceShots);
                    yield break;
                }

                Assert.IsTrue(run.HasPendingLoot && run.HasPendingRoute, trace.Report("非终局胜利应依次领奖与选门"));
                int nextChapter = floor == RoguelikeRules.LevelsPerChapter ? chapter + 1 : chapter;
                int nextFloor = floor == RoguelikeRules.LevelsPerChapter ? 1 : floor + 1;
                Assert.AreEqual(nextChapter, run.RouteTargetChapter);
                Assert.AreEqual(nextFloor, run.RouteTargetLevel);
                if (visit)
                {
                    yield return VisitStationFromVictory(run);
                    Assert.AreEqual(nextChapter, run.CurrentChapter);
                    Assert.AreEqual(nextFloor, run.CurrentLevel);
                    continue;
                }
                if (RunChoices && stage == 1 && run.CurrentNode == NodeType.Elite && RoguelikeRunApi.HasDiceUpgradeLoot)
                    yield return ClaimPairAndCheckNextBattle(run);
                else
                    yield return ClaimVisibleLoot(run, preferDice: chapter > 1 || floor == RoguelikeRules.BossLevelWithinChapter,
                        tactical: _tacticalPolicy, armorBoots: _armorBoots, anchorBuild: NaturalAnchorBuild);
                Assert.IsTrue(run.HasPendingRoute, "领取战利品不能替玩家选门");
                if (RunChoices && stage == 0) yield return VisitFirstWorkshop(run);
                if (NaturalAnchorBuild) yield return TryNaturalAnchorWorkshop(run);
                yield return ChooseVisibleNextDoor(run);
                Assert.AreEqual(nextChapter, run.CurrentChapter);
                Assert.AreEqual(nextFloor, run.CurrentLevel);
            }
        }

        static void VerifyFullRunEntrance(BattleTrace trace)
        {
            RoguelikeRunState run = RoguelikeRunApi.Run;
            BattleController battle = trace.Battle;
            var actualReds = battle.GetTeam(0).Characters;
            Assert.AreEqual(trace.OpeningPieceIds.Length, actualReds.Count, trace.Report("实际入场人数不等于出战编成"));
            Assert.AreEqual(trace.InitialQuota, run.ReviveQuota, "入场不应扣未发生的复活");
            for (int i = 0; i < actualReds.Count; i++)
            {
                var crew = actualReds[i];
                Assert.IsTrue(crew != null && crew.Alive, trace.Report("新战斗没有带入结算后存活的棋子"));
                Assert.AreEqual(trace.OpeningPieceIds[i], run.Pieces[i].Id);
                Assert.IsTrue(run.TryGetAttachmentBonusesAtSlot(i, out var stats));
                Assert.AreEqual(CrewCatalog.MaxHealth + stats.MaxHealthBonus, crew.MaxHealth,
                    trace.Report("实际棋子没有装上本局编成对应槽位的战利品"));
                Assert.AreEqual(crew.MaxHealth, crew.Health, trace.Report("正常入场的存活棋子应恢复满血"));
            }

            int expectedBlue = trace.IsBoss ? (run.CurrentChapter == 1 ? 1 : 2) : 0;
            bool expectRed = run.CurrentNode == NodeType.Elite ||
                (trace.IsBoss && run.CurrentChapter == RoguelikeRules.ChapterCount);
            Assert.AreEqual(expectedBlue, trace.InitialBlueCrowns, trace.Report("真实首领皇冠数量不合章节契约"));
            Assert.AreEqual(expectRed, battle.Objective.GuardFirst, trace.Report("实际护冠目标不合节点契约"));
            if (expectedBlue > 0 || expectRed)
            {
                Assert.NotNull(HasVisibleCrown);
                bool Crown(CrewBase c) => c != null && c.Alive && (bool)HasVisibleCrown.Invoke(battle, new object[] { c });
                trace.Crowns = battle.GetTeam(1).Characters.Where(Crown).ToArray();
                var redCrowns = actualReds.Where(Crown).ToArray();
                Assert.AreEqual(expectedBlue, trace.Crowns.Length);
                Assert.AreEqual(expectRed ? 1 : 0, redCrowns.Length);
                if (expectRed)
                {
                    trace.ProtectedRed = redCrowns[0];
                    Assert.AreSame(actualReds[0], trace.ProtectedRed);
                    Assert.IsFalse(battle.LostCrown);
                }
            }

            trace.Log("编成 " + string.Join(" | ", run.Pieces.Select(p => p.Id + ":" + string.Join("/", p.Attachments)))
                + " 骰组=" + string.Join(",", run.Weapons.Where(w => w.WeaponId == RoguelikeWeaponId.GamblerDice)
                    .Select(w => w.InstanceId + ":" + w.AmmoRemaining)));
        }

        static void VerifyNativeDiceTray(BattleTrace trace, CrewBase selected)
        {
            int slot = trace.Battle.GetTeam(0).Characters.ToList().IndexOf(selected);
            Assert.That(slot, Is.InRange(0, trace.OpeningPieceIds.Length - 1));
            int owner = trace.OpeningPieceIds[slot];
            var expected = RoguelikeRunApi.Run.Weapons.Where(w => w.WeaponId == RoguelikeWeaponId.GamblerDice &&
                (w.OwnerPieceId == 0 || w.OwnerPieceId == owner)).ToArray();
            CollectionAssert.AreEqual(expected, BattleApi.DiceSets,
                trace.Report("选中实战棋子时没有接上跨关骰组实例与库存"));
        }

        static void VerifyNativeVictory(BattleTrace trace, RoguelikeRunState run)
        {
            Assert.IsTrue(trace.Battle.GetTeam(0).AnyAlive);
            if (trace.IsBoss)
                Assert.Zero(trace.Battle.CrownsLeft, trace.Report("首领不能在蓝冠仍存活时放行"));
            else
                Assert.IsFalse(trace.Battle.GetTeam(1).AnyAlive, trace.Report("非首领需实际清场"));
            Assert.IsFalse(trace.Battle.LostCrown, trace.Report("护冠目标出局后不能判胜"));

            BattleResolution resolved = RoguelikeRunApi.LastBattle;
            Assert.IsNotNull(resolved);
            var nativeReds = trace.Battle.GetTeam(0).Characters;
            var actualFallen = trace.OpeningPieceIds.Where((_, slot) => !nativeReds[slot].Alive).ToArray();
            CollectionAssert.AreEquivalent(actualFallen, resolved.RevivedPieceIds.Concat(resolved.PermanentDeathPieceIds),
                "结算中的复活与永久出局应覆盖战场真实死亡，不能凭库存凭空加减");
            CollectionAssert.AreEqual(trace.OpeningPieceIds.Except(resolved.PermanentDeathPieceIds),
                run.Pieces.Select(p => p.Id), "战后只可移除真实永久出局的棋子，不应悄悄重排");
            Assert.AreEqual(resolved.RevivedPieceIds.Count - resolved.FirstAidKitUsedPieceIds.Count, resolved.ReviveQuotaSpent);
            Assert.AreEqual(trace.InitialQuota - resolved.ReviveQuotaSpent, run.ReviveQuota);
            Assert.AreEqual(resolved.ReviveQuotaAfter, run.ReviveQuota);
            Debug.Log("[RogueNatural] 原生战后结算：复活=" + string.Join(",", resolved.RevivedPieceIds)
                + " 永久出局=" + string.Join(",", resolved.PermanentDeathPieceIds)
                + " 急救消耗=" + string.Join(",", resolved.FirstAidKitUsedPieceIds));
        }

        static void AssertTerminalWithoutOldOffers(RoguelikeRunState run)
        {
            Assert.IsTrue(run.RunComplete, "真实终点未关闭本轮冒险");
            Assert.IsFalse(run.HasPendingLoot || run.HasPendingRoute || run.WorkshopPending,
                "终局不应遗留旧战利品、路线或工坊");
            Assert.IsEmpty(run.RouteDoors);
        }

        static IEnumerator VerifyCleanRestart(RoguelikeRunState old)
        {
            yield return Wait(() => FindRow("EnterRunBattle") != null, "终局返回缺少新的出战入口");
            Assert.IsFalse(new[] { "LootArmorShell", "LootGamblerDice", "VisitWorkshop", "WorkshopResupply" }
                .Any(n => FindRow(n) != null), "终局页仍显示上一局的领奖或工坊");
            ClickRow("EnterRunBattle");
            yield return SceneFlowTests.WaitForScene(SceneNames.Battle);
            yield return SceneFlowTests.WaitForTransitionEnd();
            var battle = UnityEngine.Object.FindObjectOfType<BattleController>();
            Assert.NotNull(battle);
            Assert.IsTrue(battle.IsPlayerRunBattle, "重开不可跳去自由战");
            RoguelikeRunState fresh = RoguelikeRunApi.Run;
            Assert.AreNotSame(old, fresh);
            Assert.IsFalse(fresh.RunFailed || fresh.RunComplete || fresh.HasPendingLoot || fresh.HasPendingRoute || fresh.WorkshopPending);
            Assert.IsEmpty(fresh.RouteDoors);
            Assert.IsNull(RoguelikeRunApi.LastBattle);
            Assert.AreEqual(1, fresh.CurrentChapter);
            Assert.AreEqual(1, fresh.CurrentLevel);
            Assert.AreEqual(NodeType.Normal, fresh.CurrentNode);
            Assert.AreEqual(RoguelikeRules.InitialReviveQuota, fresh.ReviveQuota);
            Assert.AreEqual(RoguelikeRules.InitialPieceCount, fresh.PieceCount);
            Assert.IsTrue(fresh.Pieces.All(p => p.Attachments.Count == 0));
            var startingLoadout = RoguelikeRunState.CreateNewRun(fresh.Seed);
            CollectionAssert.AreEqual(startingLoadout.Weapons.Select(WeaponSignature), fresh.Weapons.Select(WeaponSignature),
                "重开保留了旧骰组、升级或消耗的武器状态");
            CollectionAssert.AreEqual(startingLoadout.Frames.Select(FrameSignature), fresh.Frames.Select(FrameSignature),
                "重开保留了旧覆盖框状态");
            Assert.AreEqual(fresh.CurrentMapNumber, battle.LevelNumber);
            Assert.AreEqual(fresh.PieceCount, battle.GetTeam(0).Characters.Count);
            Assert.IsTrue(battle.GetTeam(0).Characters.All(c => c != null && c.Alive));
            // 局外里程碑允许保留，清理目标仅是旧局内状态。
            Debug.Log("[RogueNatural] 终局后由真实按钮重开；旧 seed=" + old.Seed + "，新 seed=" + fresh.Seed);
        }

        static object WeaponSignature(WeaponInstanceState w) => (w.InstanceId, w.WeaponId, w.OwnerPieceId,
            w.AmmoRemaining, w.HasBranch(RoguelikeCatalog.LoadedDiceBranch), w.HasBranch(RoguelikeCatalog.DoubleRollBranch));

        static object FrameSignature(FrameState f) => (f.InstanceId, f.DefinitionId, f.SlotStart, f.WeldedUnlocked);

        static object DoorSignature(RouteDoor door) => (door.MapNumber, door.NodeType, door.RewardType,
            door.TargetChapter, door.TargetLevel);

        static IEnumerator WithinFullRunBudget(IEnumerator root)
        {
            float end = Time.realtimeSinceStartup + FullRunSeconds;
            var pending = new Stack<IEnumerator>();
            pending.Push(root);
            try
            {
                while (pending.Count > 0)
                {
                    Assert.Less(Time.realtimeSinceStartup, end, "完整冒险超过墙钟预算；没有终局证据，不是自然败退");
                    var step = pending.Peek();
                    if (!step.MoveNext())
                    {
                        (pending.Pop() as IDisposable)?.Dispose();
                        continue;
                    }
                    if (step.Current is IEnumerator nested) pending.Push(nested);
                    else yield return step.Current;
                }
            }
            finally
            {
                while (pending.Count > 0) (pending.Pop() as IDisposable)?.Dispose();
            }
        }
    }
}
