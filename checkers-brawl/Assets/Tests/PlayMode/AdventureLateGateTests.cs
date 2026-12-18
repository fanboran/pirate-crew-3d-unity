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
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using RunApi = CheckersBrawl.Roguelike.RoguelikeRunApi;

namespace CheckersBrawl.Tests
{
    /// <summary>
    /// 独立批处理：PC3D_LATE_GATES=1，PlayMode 过滤 AdventureLateGateTests。
    /// 前序胜场和致命伤均是夹具；检验选关、出手、目标响应、结算及存档，不是自然通关证据。
    /// </summary>
    public sealed class AdventureLateGateTests
    {
        const string Tag = "[LateGates/fixture] ";
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        SaveManager _save;
        string _batchRoot, _caseRoot, _error;
        readonly List<MatchOutcome> _results = new List<MatchOutcome>();

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            if (Environment.GetEnvironmentVariable("PC3D_LATE_GATES") != "1")
                Assert.Ignore("仅在独立批测显式设置 PC3D_LATE_GATES=1 时运行。");

            // 与 SaveManager 的编辑器专用默认根守卫一致；先验启动参数，再读根、加载任何场景。
            Assert.IsTrue(Application.isEditor && Application.isBatchMode &&
                Environment.GetCommandLineArgs().Any(a => a.Equals("-runTests", StringComparison.OrdinalIgnoreCase)));
            Assert.IsFalse(RunApi.HasPlayerRun || RunApi.BattleRequested || HotSeatSession.Active);
            _save = SaveManager.Instance;
            Assert.NotNull(_save, "启动期未装配保存服务");
            _batchRoot = _save.SaveRootPath;
            var batch = new DirectoryInfo(_batchRoot);
            Assert.AreEqual("saves", batch.Name);
            Assert.AreEqual(Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar),
                batch.Parent.Parent.FullName, "启动期未落入批测临时目录");
            const string prefix = "pc3d-batch-";
            Assert.IsTrue(batch.Parent.Name.StartsWith(prefix, StringComparison.Ordinal) &&
                Guid.TryParseExact(batch.Parent.Name.Substring(prefix.Length), "N", out _), "拒绝复用非批测存档");
            _caseRoot = Path.Combine(batch.Parent.FullName, "late-" + Guid.NewGuid().ToString("N"));
            Assert.IsFalse(Directory.Exists(_caseRoot) || File.Exists(_caseRoot));
            _save.SaveRootPath = _caseRoot;
            _error = null;
            _results.Clear();
            HeadlessFrustumNoise.Suppress();
            Application.logMessageReceived += TrackErrors;
            EventBus.Subscribe(BattleEvents.MatchFinished, Finished);
            RunApi.Reset();
            CheckSave();
            Assert.IsFalse(_save.SlotExists(RoguelikeUnlockStore.Slot));
            Assert.IsTrue(RoguelikeUnlockStore.TryRestore(_save));
            yield return SceneFlowTests.LoadBootstrapperFresh();
            yield return Arrive(SceneNames.MainMenu);
            CheckSave();
            yield return Press("BattleButton");
            yield return Arrive(SceneNames.LevelSelect);
        }

        void CheckSave()
        {
            Assert.AreSame(_save, SaveManager.Instance);
            Assert.AreEqual(_caseRoot, _save.SaveRootPath);
        }

        void TrackErrors(string message, string stack, LogType type)
        {
            if (type == LogType.Exception || type == LogType.Assert ||
                (type == LogType.Error && !message.StartsWith("Screen position out of view frustum", StringComparison.Ordinal)))
                _error ??= message + "\n" + stack;
        }

        void Finished(MatchFinishedPayload result) => _results.Add((MatchOutcome)result.Outcome);

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_caseRoot == null) yield break;
            Application.logMessageReceived -= TrackErrors;
            EventBus.Unsubscribe(BattleEvents.MatchFinished, Finished);
            BattleApi.ForceResume();
            PendingLevel.ClearPending();
            RunApi.Reset();
            if (_save != null) _save.SaveRootPath = _batchRoot;
            _caseRoot = null;
            yield return null;
            Assert.IsNull(_error, "原生流程出现错误");
        }

        [UnityTest]
        public IEnumerator SecondBoss_FirstRedMayFall_ThenRewardAndThirdChapter() => Exercise(2, false);

        [UnityTest]
        public IEnumerator FinalBoss_TwoCrownsUnlockAndRestart() => Exercise(3, false);

        [UnityTest]
        public IEnumerator FinalBoss_GuardFallsWithAllies_NoCompletionUnlock() => Exercise(3, true);

        static RoguelikeRunState PrepareDoor(int chapter)
        {
            int count = RoguelikeRouteRules.ToStageIndex(chapter, 4);
            Debug.Log(Tag + $"前置 {count} 场 FinishBattle(true)，仅布置关前状态；目标 {chapter}-4");
            var run = RunApi.StartNewRun(70232, PendingLevel.RunMaps());
            for (int stage = 0; stage < count; stage++)
            {
                Assert.AreEqual(stage, run.CurrentStageIndex);
                int map = run.CurrentMapNumber;
                Assert.IsTrue(RunApi.RequestBattle(map));
                var binding = RunApi.BeginBattle(map, run.PieceCount, true, false);
                Assert.NotNull(binding);
                Assert.IsTrue(RunApi.FinishBattle(binding, true, new bool[run.PieceCount]));
                // 第二席带甲，第一场选精英门，第二场领取全队骰组；其余奖励放弃。
                Assert.IsTrue(stage == 0 ? RunApi.TryClaimAttachment(run.Pieces[1].Id, AttachmentId.ArmorShell)
                    : stage == 1 ? RunApi.TryClaimDiceSet() : RunApi.TrySkipLoot());
                if (stage + 1 < count)
                    Assert.IsTrue(RunApi.TryChooseDoor(stage == 0
                        ? run.RouteDoors.Single(d => d.NodeType == NodeType.Elite)
                        : run.RouteDoors.First(d => !d.IsWorkshop)));
            }
            Assert.AreEqual(chapter, run.RouteTargetChapter);
            Assert.AreEqual(4, run.RouteTargetLevel);
            Assert.AreEqual(2, run.RouteDoors.Count(d => d.NodeType == NodeType.Boss));
            CheckUnlocks(RunApi.Unlocks, false);
            return run;
        }

        IEnumerator Exercise(int chapter, bool lose)
        {
            bool guard = chapter == 3;
            var run = PrepareDoor(chapter);
            Object.FindObjectOfType<LevelSelectController>().Refresh();
            yield return null;
            CheckGoalCopy(Visible("StatusText"), guard);
            int map = run.RouteDoors[0].MapNumber;
            yield return Press("Route" + map);
            Assert.AreEqual(chapter, run.CurrentChapter);
            Assert.AreEqual(4, run.CurrentLevel);
            Assert.AreEqual(NodeType.Boss, run.CurrentNode);
            Assert.AreEqual(map, run.CurrentMapNumber);
            int old = run.Pieces[0].Id, leader = run.Pieces[1].Id;
            yield return Press("Piece" + old);
            yield return Press("Piece" + leader);
            Assert.AreEqual(leader, run.Pieces[0].Id);
            Assert.AreEqual(old, run.Pieces[1].Id);
            CheckGoalCopy(Visible("StatusText"), guard);
            if (guard) StringAssert.Contains($"保护 {leader} 号", Visible("ChapterNameText"));
            CheckSave();
            yield return Launch(run);

            var battle = Object.FindObjectOfType<BattleController>();
            var red = battle.GetTeam(0).Characters;
            var blue = battle.GetTeam(1).Characters;
            Assert.Greater(red[0].MaxHealth, red[1].MaxHealth, "带甲棋应换到排首");
            Assert.AreEqual(2, battle.Objective.EnemyCrowns);
            Assert.AreEqual(guard, battle.Objective.GuardFirst);
            CheckDisplay(battle, guard, 0);
            var crowns = blue.Where((c, i) => BattleApi.HasCrown(BattleApi.Team(1).UnitAt(i))).ToArray();
            Assert.AreEqual(2, crowns.Length);
            Assert.Greater(blue.Count, 2, "需有非冠蓝棋，才能区分夺冠和清场");
            Debug.Log(Tag + $"{chapter}-4 图={map} 排首={leader} 保红={guard} 蓝冠={crowns[0].CrewId}/{crowns[1].CrewId}");
            yield return ConfirmDie(battle, run);
            Assert.IsTrue(battle.AllCrews.All(c => c.Alive), "实投已改变出局状态，不能继续套用定向布置");
            Assert.IsFalse(battle.IsMatchOver || RunApi.LastBattle != null);

            if (!guard)
            {
                FatalHit(red[0]);
                yield return null;
                Assert.IsFalse(battle.LostCrown || battle.IsMatchOver, "二章不能把排首当作红冠");
            }
            FatalHit(crowns[0]);
            yield return null;
            yield return null;
            CheckDisplay(battle, guard, 1);
            Assert.IsFalse(battle.IsMatchOver || run.RunComplete || RunApi.LastBattle != null);
            Assert.IsEmpty(_results);
            CheckSave();
            FatalHit(lose ? red[0] : crowns[1]);
            yield return Until(() => _results.Count > 0, "原生战斗未发出结算");
            Assert.AreSame(run, RunApi.Run);
            Assert.NotNull(RunApi.LastBattle);
            Assert.IsTrue(red.Any(c => c.Alive) && blue.Any(c => c.Alive), "只按目标结算，不靠清场");
            Assert.AreEqual(lose, battle.LostCrown);
            Assert.AreEqual(lose ? 1 : 0, battle.CrownsLeft);
            Assert.AreEqual(lose, run.RunFailed);
            Assert.AreEqual(guard, run.RunComplete);
            Assert.AreEqual(guard && !lose, RunApi.Unlocks.HasMilestone(RoguelikeMilestone.CompleteRun));

            var hud = Object.FindObjectOfType<BattleHud>();
            var back = Field<Button>(hud, "settlementBackButton");
            yield return Until(() => back != null && back.isActiveAndEnabled && back.IsInteractable(), "战后按钮未启用");
            var receipt = Field<TMP_Text>(hud, "settlementLinesText");
            Assert.IsTrue(receipt.isActiveAndEnabled);
            string lines = receipt.text;
            StringAssert.Contains($"第 {chapter} 章   第 4 关", lines);
            StringAssert.Contains(guard ? (lose ? "已过 11 战" : "已过 12 战") : "首领已败", lines);
            if (guard)
                StringAssert.Contains(lose ? "红冠失守" : "三章通关", Field<TMP_Text>(hud, "settlementTitleText").text);
            else
                {
                CollectionAssert.AreEqual(new[] { leader }, RunApi.LastBattle.RevivedPieceIds);
                StringAssert.Contains($"复活 {leader} 号", lines);
            }
            VerifyDisk(guard && !lose);
            yield return DemoCapture.Observe(!guard ? "late-24-revive" : lose ? "late-34-guard-loss" : "late-34-victory");
            yield return Ready(back.name);
            Assert.IsFalse(receipt.isTextOverflowing, "结算文案被裁切");
            Click(back.gameObject);
            yield return Arrive(SceneNames.LevelSelect);
            CollectionAssert.AreEqual(new[] { lose ? MatchOutcome.LevelFailed : MatchOutcome.Team0Win }, _results);
            Debug.Log(Tag + $"原生事件={_results.Single()} 结算={lines.Replace('\n', '/')}");

            if (guard) yield return Restart(run, !lose);
            else
            {
                Assert.IsTrue(run.HasPendingRoute && run.HasPendingLoot);
                yield return Press("LootFirstAidKit");
                yield return Press("Piece" + leader);
                Assert.IsTrue(run.Pieces[0].HasAttachment(AttachmentId.FirstAidKit));
                yield return Press("Route" + run.RouteDoors.First(d => !d.IsWorkshop).MapNumber);
                Assert.AreSame(run, RunApi.Run);
                Assert.AreEqual(3, run.CurrentChapter);
                Assert.AreEqual(1, run.CurrentLevel);
                Assert.NotNull(GameObject.Find("EnterRunBattle"));
                Assert.IsFalse(run.HasPendingLoot || run.HasPendingRoute || run.WorkshopPending);
                Debug.Log(Tag + "二章排首复活，战后领奖与选门抵达 3-1 编成页");
            }
        }

        static void CheckGoalCopy(string copy, bool guard)
        {
            // Compact dossier can combine the two-crown goal with the next maps. Check
            // its meaning here; the battlefield separately asserts actual crown counts.
            Assert.IsTrue(copy.Contains("夺双冠") || copy.Contains("两顶蓝冠") || copy.Contains("两枚蓝冠棋子"),
                "整备应说明双冠目标：" + copy);
            Assert.AreEqual(guard, copy.Contains("红冠"), "整备应区分是否护红冠：" + copy);
        }

        static IEnumerator Launch(RoguelikeRunState expected)
        {
            yield return Press("EnterRunBattle");
            yield return Arrive(SceneNames.Battle);
            var battle = Object.FindObjectOfType<BattleController>();
            Assert.NotNull(battle);
            Assert.IsTrue(battle.IsPlayerRunBattle && !battle.GetTeam(0).AiControlled && battle.GetTeam(1).AiControlled);
            yield return Until(() => battle.CurrentTeam == battle.GetTeam(0) && !battle.IsAnythingActive(),
                "开场队伍未站稳");
            if (expected != null) Assert.AreSame(expected, RunApi.Run);
            var run = RunApi.Run;
            Assert.AreEqual(run.CurrentMapNumber, battle.LevelNumber);
            Assert.IsNull(RunApi.LastBattle);
            Assert.IsFalse(RunApi.BattleRequested);
            Assert.IsTrue(battle.AllCrews.All(c => c.Alive));
            Assert.AreEqual(run.PieceCount, BattleApi.Team(0).UnitCount);
            for (int i = 0; i < run.PieceCount; i++)
            {
                Assert.AreEqual(run.Pieces[i].Id, BattleApi.RunPieceId(BattleApi.Team(0).UnitAt(i)));
                Assert.IsTrue(run.TryGetAttachmentBonusesAtSlot(i, out var stats));
                var crew = battle.GetTeam(0).Characters[i];
                Assert.AreEqual(CrewCatalog.MaxHealth + stats.MaxHealthBonus, crew.MaxHealth);
                Assert.AreEqual(crew.MaxHealth, crew.Health);
            }
        }

        static void CheckDisplay(BattleController battle, bool guard, int taken)
        {
            Assert.AreEqual(2 - taken, battle.CrownsLeft);
            string status = Visible("Goal");
            StringAssert.Contains($"夺蓝冠 {taken}/2", status);
            Assert.AreEqual(guard, status.Contains("保红冠"));
            var seats = Field<FieldPiece[,]>(Object.FindObjectOfType<BattleHud>(), "_seatStates");
            for (int side = 0; side < 2; side++)
            {
                var team = BattleApi.Team(side);
                for (int i = 0; i < team.UnitCount; i++)
                {
                    var pawn = team.UnitAt(i);
                    bool has = BattleApi.HasCrown(pawn);
                    if (side == 0) Assert.AreEqual(guard && i == 0, has);
                    var seat = seats[side, i];
                    Assert.IsTrue(seat != null && seat.isActiveAndEnabled, $"顶栏缺失 {side}/{i}");
                    Assert.AreEqual(pawn.Alive, Field<bool>(seat, "_alive"));
                    Assert.AreEqual(has && pawn.Alive, Field<bool>(seat, "_crowned") && pawn.Alive);
                    var bar = battle.GetTeam(side).Characters[i].GetComponent<SelectionHealthBar>();
                    var crown = Field<Transform>(bar, "_crown");
                    Assert.AreEqual(has && pawn.Alive, crown != null && crown.gameObject.activeInHierarchy &&
                        crown.GetComponent<MeshRenderer>().enabled, $"头顶冠标 {side}/{i} 跟战场不符");
                }
            }
            Debug.Log(Tag + "战中目标：" + status);
        }

        static IEnumerator ConfirmDie(BattleController battle, RoguelikeRunState run)
        {
            var input = Object.FindObjectOfType<BattleInteractionController>();
            var actor = battle.GetTeam(0).Characters[1];
            // 仍从真实 HUD 格选骰。角度力度档按与玩家确认相同的公开控制入口发射，
            // 不依赖正式 UI 是否将确认键绘成可见按钮（或在无图形模式能否点击）。
            Assert.IsTrue(input.SelectUnit(actor));
            var bag = run.Weapons.Single(w => w.WeaponId == RoguelikeWeaponId.GamblerDice);
            int before = bag.AmmoRemaining;
            yield return Ready("WeaponPanel");
            for (int i = 0; i < 32 && GameObject.Find("Die_D4") == null; i++)
                yield return Press("InventoryNext");
            yield return Press("Die_D4");
            Assert.AreEqual(bag.InstanceId, BattleApi.SelectedDie.InstanceId);
            Assert.AreEqual(DieKind.D4, BattleApi.SelectedDie.Kind);
            Assert.AreEqual(before, bag.AmmoRemaining, "确认前提前扣骰");
            // An elite fixture can award the Double Roll branch. The first die then
            // selects but cannot start a throw until the real rack provides its partner.
            bool pair = BattleApi.SelectedDie.NeedsPartner;
            if (pair)
            {
                Assert.Greater(bag.DiceCount(DieKind.D6), 0);
                for (int i = 0; i < 32 && GameObject.Find("Die_D6") == null; i++)
                    yield return Press("InventoryNext");
                yield return Press("Die_D6");
                Assert.AreEqual(DieKind.D6, BattleApi.SelectedDie.Second);
                Assert.AreEqual(before, bag.AmmoRemaining, "选齐骰也不应提前扣除");
            }
            int shots = 0;
            var rolls = new List<DieRoll>();
            void Shot(float speed) => shots++;
            void Changed(OperationChangedPayload e)
            {
                if (!e.Active && e.CrewId == actor.CrewId && e.Roll.HasValue) rolls.Add(e.Roll.Value);
            }
            if (AimModeRules.IsPoint(input.ActiveAimMode)) Assert.IsTrue(input.ToggleAimMode());
            Assert.IsFalse(AimModeRules.IsPoint(input.ActiveAimMode));
            Assert.AreEqual(InteractionState.OperationActive, input.State,
                "选择实战骰后必须已有正式投掷操作，不能凭空生成实弹");
            EventBus.Subscribe(BattleEvents.ShotReleased, Shot);
            EventBus.Subscribe(BattleEvents.OperationChanged, Changed);
            try { BattleApi.ConfirmOperation(); }
            finally
            {
                EventBus.Unsubscribe(BattleEvents.ShotReleased, Shot);
                EventBus.Unsubscribe(BattleEvents.OperationChanged, Changed);
            }
            Assert.AreEqual(1, shots);
            Assert.AreEqual(1, rolls.Count);
            Assert.AreEqual(DieKind.D4, rolls[0].First.Kind);
            Assert.AreEqual(pair ? (DieKind?)DieKind.D6 : null, rolls[0].Second?.Kind);
            Assert.AreEqual(before - (pair ? 2 : 1), bag.AmmoRemaining);
            Assert.IsTrue(battle.IsAnythingActive(), "没有实弹在场");
            yield return Until(() => !battle.IsAnythingActive(), "原生行动未落定");
            Debug.Log(Tag + $"控制器实投确认：ShotReleased={shots} D4={rolls[0].First.Value} 库存={before}→{bag.AmmoRemaining}");
        }

        static void FatalHit(CrewBase unit)
        {
            Debug.Log(Tag + $"脚本致命伤：队={unit.TeamIndex} 棋={unit.CrewId} hp={unit.Health}");
            Assert.IsTrue(unit.Alive && unit.SubtractHealth(unit.Health));
        }

        static void CheckUnlocks(RoguelikeUnlockState saved, bool cleared)
        {
            Assert.IsTrue(saved.HasMilestone(RoguelikeMilestone.DefeatChapterBoss));
            Assert.AreEqual(cleared, saved.HasMilestone(RoguelikeMilestone.CompleteRun));
            Assert.AreEqual(cleared, saved.IsUnlocked(RoguelikeWeaponId.TacticalCrate));
            Assert.AreEqual(cleared, saved.IsUnlocked(RoguelikeWeaponId.TidalWave));
            Assert.AreEqual(cleared, saved.IsUnlocked(BreakFrameId.ArmsAirdrop));
        }

        void VerifyDisk(bool cleared)
        {
            CheckSave();
            Assert.IsFalse(RunApi.HasUnsavedUnlocks);
            CheckUnlocks(RunApi.Unlocks, cleared);
            // 不调用 TryFlush，不合并内存进度，直接解码生产结算自行写出的临时专槽。
            var slot = _save.TryLoadSlotQuiet(RoguelikeUnlockStore.Slot);
            Assert.NotNull(slot, "解锁专槽未落盘");
            string raw = slot.GetData(RoguelikeUnlockStore.Key);
            Assert.IsTrue(RoguelikeUnlockCodec.TryDecode(raw, out var saved));
            CheckUnlocks(saved, cleared);
            Assert.AreEqual(RunApi.SaveUnlocks(), raw);
        }

        IEnumerator Restart(RoguelikeRunState old, bool cleared)
        {
            Assert.IsFalse(old.HasPendingLoot || old.HasPendingRoute || old.WorkshopPending);
            Assert.IsEmpty(old.RouteDoors);
            Assert.IsFalse(Object.FindObjectsOfType<Button>().Any(b =>
                b.name.StartsWith("Loot") || b.name.StartsWith("Route") || b.name == "VisitWorkshop" ||
                b.name == "WorkshopResupply"), "重开页显示上一局的奖励、路线或工坊");
            yield return Launch(null);
            var fresh = RunApi.Run;
            Assert.AreNotSame(old, fresh);
            Assert.IsFalse(fresh.RunComplete || fresh.RunFailed || fresh.HasPendingLoot ||
                fresh.HasPendingRoute || fresh.WorkshopPending);
            Assert.IsEmpty(fresh.RouteDoors);
            Assert.AreEqual(1, fresh.CurrentChapter);
            Assert.AreEqual(1, fresh.CurrentLevel);
            Assert.AreEqual(NodeType.Normal, fresh.CurrentNode);
            Assert.AreEqual(RoguelikeRules.InitialReviveQuota, fresh.ReviveQuota);
            Assert.AreEqual(RoguelikeRules.InitialPieceCount, fresh.PieceCount);
            Assert.IsTrue(fresh.Pieces.All(p => p.Attachments.Count == 0));
            CollectionAssert.AreEqual(RoguelikeRunState.CreateNewRun(fresh.Seed).Pieces.Select(p => p.Id),
                fresh.Pieces.Select(p => p.Id), "重开保留旧排首");
            Assert.IsFalse(fresh.Weapons.Any(w => w.WeaponId == RoguelikeWeaponId.GamblerDice));
            Assert.IsFalse(BattleApi.Objective.GuardFirst);
            Assert.Zero(BattleApi.CrownsLeft);
            VerifyDisk(cleared);
            Debug.Log(Tag + $"终局返回新开 1-1；内存及专槽通关包={cleared}，旧编成和骰组均已清理");
        }

        static T Field<T>(Component host, string name)
        {
            Assert.NotNull(host, name);
            var field = host.GetType().GetField(name, Private);
            Assert.NotNull(field, name);
            return (T)field.GetValue(host);
        }

        static string Visible(string name)
        {
            Canvas.ForceUpdateCanvases();
            var text = GameObject.Find(name)?.GetComponent<TMP_Text>();
            Assert.IsTrue(text != null && text.isActiveAndEnabled, name);
            text.ForceMeshUpdate();
            Assert.IsFalse(text.isTextOverflowing, name + " 文案超框：" + text.text);
            Assert.Greater(text.textInfo.characterCount, 0, name);
            return text.text;
        }

        static IEnumerator Arrive(string scene)
        {
            yield return SceneFlowTests.WaitForScene(scene);
            yield return SceneFlowTests.WaitForTransitionEnd();
            yield return null;
        }

        static IEnumerator Until(Func<bool> done, string message)
        {
            float end = Time.realtimeSinceStartup + 15f;
            while (!done())
            {
                Assert.Less(Time.realtimeSinceStartup, end, message);
                yield return null;
            }
        }

        static IEnumerator Ready(string name) => Until(() =>
        {
            var go = GameObject.Find(name);
            if (go == null) return false;
            var button = go.GetComponent<Button>();
            return (button == null || button.isActiveAndEnabled && button.IsInteractable()) &&
                go.GetComponentsInParent<CanvasGroup>().All(g => g.alpha >= .99f && g.blocksRaycasts && g.interactable);
        }, "控件不可操作：" + name);

        static IEnumerator Press(string name)
        {
            yield return Ready(name);
            Click(GameObject.Find(name));
            yield return null;
        }

        static void Click(GameObject target)
        {
            Canvas.ForceUpdateCanvases();
            var canvas = target.GetComponentInParent<Canvas>().rootCanvas;
            var rect = (RectTransform)target.transform;
            var at = RectTransformUtility.WorldToScreenPoint(
                canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera,
                rect.TransformPoint(rect.rect.center));
            Assert.IsTrue(canvas.pixelRect.Contains(at), target.name + " 不在画面内");
            var data = new PointerEventData(EventSystem.current)
            {
                position = at, pressPosition = at, button = PointerEventData.InputButton.Left, eligibleForClick = true
            };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(data, hits);
            Assert.IsNotEmpty(hits, target.name);
            var hit = hits[0].gameObject;
            Assert.AreSame(target, ExecuteEvents.GetEventHandler<IPointerClickHandler>(hit),
                $"{target.name} 被 {hit.name} 遮挡");
            data.pointerCurrentRaycast = data.pointerPressRaycast = hits[0];
            data.pointerPress = ExecuteEvents.ExecuteHierarchy(hit, data, ExecuteEvents.pointerDownHandler) ?? target;
            Assert.AreSame(target, data.pointerPress);
            ExecuteEvents.Execute(target, data, ExecuteEvents.pointerUpHandler);
            Assert.IsTrue(ExecuteEvents.Execute(target, data, ExecuteEvents.pointerClickHandler));
        }
    }
}
