using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Levels;
using CheckersBrawl.Core;
using CheckersBrawl.Data;
using CheckersBrawl.Roguelike;
using CheckersBrawl.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace CheckersBrawl.Tests
{
    public sealed partial class NaturalRoguelikeChapterTests
    {
        const string EnablePolarOpening = "PC3D_POLAR_ELITE_OPENING";
        const int PolarR88Seed = 70232;
        // 现有实拍中的红方普通炮弹，以及地图制作端角色脚可站的两侧内台；都须重新走真实镜头/预览。
        static readonly Vector3 R88OpeningAim = new Vector3(26.699990f, 6.744938f, 35.000000f);
        static readonly Vector3[] PolarRetreatFloors =
        {
            new Vector3(37.25f, 9f, 51.52f), // Meridian，较宽高台
            new Vector3(36f, 9f, 51.5f),
            new Vector3(39.60f, 5f, 34.78f),  // Dawn，离开原击退轴的备选低台
        };

        [UnityTest]
        public IEnumerator PlayerInput_PolarEliteOpeningComparesFirstBlueReply()
        {
            _seed = PolarR88Seed;
            var screen = new List<string[]>();
            // 分开开场，保留原对手规划与随机源；不强制任一分支输赢。
            yield return EnterModeAndSeed();
            yield return ComparePolarOpening(false, screen);

            if (BattleApi.IsMatchDecided)
                yield return ReturnThroughResult();
            else
            {
                // 裁到第一次蓝方回应为止；抛弃本次测试场景只为重建同配置，不把退出当战果。
                EventBus.Publish(SceneEvents.GoBack);
                yield return SceneFlowTests.WaitForScene(SceneNames.LevelSelect);
                yield return SceneFlowTests.WaitForTransitionEnd();
            }

            yield return ComparePolarOpening(true, screen);
            Assert.AreEqual(2, screen.Count);
            CollectionAssert.AreEqual(screen[0], screen[1],
                "A/B 必须使用同一开局棋位、库存与挂件；差异只能从第一个红方选择开始");
        }

        static RoguelikeRunState PreparePolarR88()
        {
            // 此处只搭定向盘口，不宣称实际打赢前两局。门序、挂件和额度仍用生产 API。
            var maps = PendingLevel.RunMaps();
            var run = RoguelikeRunApi.StartNewRun(PolarR88Seed, maps);
            Assert.AreEqual(1, run.CurrentMapNumber);
            MarkFixtureWin();
            Assert.IsTrue(RoguelikeRunApi.TryClaimAttachment(1, AttachmentId.ArmorShell));
            Assert.IsTrue(RoguelikeRunApi.TryChooseDoor(run.RouteDoors.Single(d => d.IsWorkshop)));
            Assert.IsTrue(RoguelikeRunApi.TryWorkshopResupply());
            SelectElite(9);
            MarkFixtureWin(run.PieceCount - 1); // R88 飞轮最后席有一枚阵亡并用 1 额度复活
            Assert.IsTrue(RoguelikeRunApi.TryClaimAttachment(2, AttachmentId.ArmorShell));
            SelectElite(6);
            Assert.AreEqual(1, run.CurrentChapter);
            Assert.AreEqual(3, run.CurrentLevel);
            Assert.AreEqual(12, run.ReviveQuota);
            // 空骰组不等于空武器表：正式开局永久带一件保底樱桃。
            Assert.IsFalse(run.Weapons.Any(w => w.WeaponId == RoguelikeWeaponId.GamblerDice), "R88 未领骰组");
            Assert.IsTrue(run.Weapons.Any(w => w.WeaponId == RoguelikeWeaponId.CherryBomb),
                "定向开局没有保留正式保底武器");
            CollectionAssert.AreEqual(new[] { 1, 2, 3, 4 }, run.Pieces.Select(p => p.Id));
            for (int slot = 0; slot < run.PieceCount; slot++)
                CollectionAssert.AreEqual(slot < 2 ? new[] { AttachmentId.ArmorShell } : Array.Empty<AttachmentId>(),
                    run.GetAttachmentsAtSlot(slot), "R88 只有首两枚各一件铁甲，第四枚曾经阵亡但已复活");
            Assert.IsFalse(run.HasPendingLoot || run.HasPendingRoute || run.WorkshopPending);
            Object.FindObjectOfType<LevelSelectController>().Refresh();
            return run;

            void SelectElite(int map)
            {
                var door = run.RouteDoors.Single(d => d.NodeType == NodeType.Elite);
                Assert.AreEqual(map, door.MapNumber, "当前素材/路线不再等于 R88 的精英路线");
                Assert.IsTrue(RoguelikeRunApi.TryChooseDoor(door));
            }

            void MarkFixtureWin(int fallenSlot = -1)
            {
                int map = run.CurrentMapNumber;
                Assert.IsTrue(RoguelikeRunApi.RequestBattle(map));
                var binding = RoguelikeRunApi.BeginBattle(map, run.PieceCount, true, false);
                Assert.IsNotNull(binding);
                var fallen = new bool[run.PieceCount];
                if (fallenSlot >= 0) fallen[fallenSlot] = true;
                Assert.IsTrue(RoguelikeRunApi.FinishBattle(binding, true, fallen));
            }
        }

        static IEnumerator ComparePolarOpening(bool retreat, List<string[]> openings)
        {
            string variant = retreat ? "B-撤冠" : "A-先攻";
            var run = PreparePolarR88();
            yield return null;
            var trace = new BattleTrace(PolarR88Seed, run, false);
            ClickRow("EnterRunBattle");
            yield return SceneFlowTests.WaitForScene(SceneNames.Battle);
            yield return SceneFlowTests.WaitForTransitionEnd();
            var battle = Object.FindObjectOfType<BattleController>();
            var input = Object.FindObjectOfType<BattleInteractionController>();
            var hud = Object.FindObjectOfType<BattleHud>();
            var turns = Object.FindObjectOfType<TurnManager>();
            Assert.IsNotNull(battle);
            Assert.IsNotNull(input);
            Assert.IsNotNull(hud);
            Assert.IsNotNull(turns);
            trace.Battle = battle;
            trace.InitialBlueCrowns = battle.CrownsLeft;
            VerifyFullRunEntrance(trace);
            Assert.IsTrue(battle.IsPlayerRunBattle && !battle.GetTeam(0).AiControlled && battle.GetTeam(1).AiControlled);
            var crown = trace.ProtectedRed;
            Assert.AreEqual(140, crown.MaxHealth);
            Assert.AreEqual(140, battle.GetTeam(0).Characters[1].MaxHealth);
            Assert.AreEqual(100, battle.GetTeam(0).Characters[2].MaxHealth);
            Assert.AreEqual(100, battle.GetTeam(0).Characters[3].MaxHealth);
            yield return Wait(() => !battle.IsAnythingActive() && battle.AllCrews.All(c => c != null && c.Alive && c.IsGrounded),
                "不能用未停稳或阵亡的初始棋位对照");

            var hint = typeof(BattleHud).GetField("sideHint", BindingFlags.NonPublic | BindingFlags.Instance)
                ?.GetValue(hud) as TMPro.TMP_Text;
            Assert.IsNotNull(hint);
            yield return Wait(() => hint.isActiveAndEnabled && hint.text.Contains("红#1 戴冠，出局即败"),
                "红冠首轮必须显示真实棋号、失败条件和可选的换位顺序");
            StringAssert.Contains("左键选红棋", hint.text);
            StringAssert.Contains("可先跳，身后留块宽地", hint.text);
            hint.ForceMeshUpdate();
            Assert.That(hint.textBounds.size.x, Is.LessThanOrEqualTo(hint.rectTransform.rect.width + .6f));
            Assert.That(hint.textBounds.size.y, Is.LessThanOrEqualTo(hint.rectTransform.rect.height + .6f));
            if (!retreat) yield return DemoCapture.Observe("polar-crown-opening");

            openings.Add(battle.AllCrews.Select(c => $"{c.TeamIndex}:{c.CrewId}:{c.Health}:" +
                $"{c.transform.position.x:F2},{c.transform.position.y:F2},{c.transform.position.z:F2}:" +
                string.Join(",", Enumerable.Range(0, c.Inventory.Count).Select(i =>
                    c.Inventory.TryGetWeaponAt(i, out var w) ? $"{w}:{c.Inventory.UsesRemainingAt(i)}" : "?"))).ToArray());
            Assert.That(Vector2.Distance(new Vector2(crown.transform.position.x, crown.transform.position.z),
                new Vector2(34.9f, 42.7f)), Is.LessThan(.15f), "须是 R88 的真实王冠出生台");
            trace.Log("入场 " + trace.Board());

            var cameraMouse = input.gameObject.AddComponent<CameraMouseAdapter>();
            cameraMouse.Bind(input);
            var tactical = new TacticalPlayerPolicy(Array.Empty<CrewBase>(), crown);
            int blueActors = 0, crownJumps = 0, crownShots = 0;
            CrewDiedPayload? guardedExit = null;
            void RecordGuard(CrewDiedPayload died)
            {
                if (died.TeamIndex == 0 && died.CrewId == crown.CrewId) guardedExit = died;
            }
            var blueHits = new List<string>();
            var blueIntents = new List<string>();
            Vector3 start = crown.transform.position, landing = start;
            float oldTime = Time.timeScale;
            var preparing = typeof(TurnManager).GetField("_preparing", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(preparing, "只读原 CPU 计划槽，用于区分蓝方计划瞄谁和实际打中谁");
            trace.Subscribe();
            EventBus.Subscribe(BattleEvents.ActionSelected, OnAction);
            EventBus.Subscribe(BattleEvents.AiActionPreparing, OnPreparing);
            EventBus.Subscribe(BattleEvents.CrewDamaged, OnHit);
            EventBus.Subscribe(BattleEvents.ThrowResolved, OnResolved);
            EventBus.Subscribe(BattleEvents.CrewDied, RecordGuard);
            try
            {
                Time.timeScale = 1; // 给默认相机、HUD 和自然 25 Hz 水位完整的时间窗，不改物理步。
                Click(SerializedButton(hud, "overviewButton"), "真实远景观察开局两岸");
                yield return new WaitForSecondsRealtime(.45f);
                tactical.TryChoose(battle, out _); // 只绑定现有取景射线/世界；没有执行返回的动作。

                if (!retreat)
                {
                    var attacker = battle.GetTeam(0).Characters[3];
                    var command = new Command(attacker, R88OpeningAim, WeaponId.Cannonball, tactic: "R88 唯一红首发");
                    yield return AimAndCommit(command, new[] { R88OpeningAim });
                    Assert.AreEqual(0, crownJumps);
                    Assert.AreEqual(0, crownShots);
                    Assert.AreEqual(1, trace.PlayerShots);
                }
                else
                {
                    var jump = new Command(crown, PolarRetreatFloors[0], default, jump: true, tactic: "先看干地承托再转移王冠");
                    yield return AimAndCommit(jump, PolarRetreatFloors);
                    yield return Wait(() => !battle.IsAnythingActive() && crown.Alive && crown.IsGrounded && !crown.IsJumping,
                        "已确认的护冠跳跃必须实际落稳在干地");
                    landing = crown.transform.position;
                    Assert.That(Vector2.Distance(new Vector2(start.x, start.z), new Vector2(landing.x, landing.z)),
                        Is.GreaterThan(5f), "原地跳不算转移");
                    Assert.That(PolarRetreatFloors.Min(p => Vector2.Distance(new Vector2(p.x, p.z),
                        new Vector2(landing.x, landing.z))), Is.LessThan(1.8f),
                        "实际落到了不同于已看过的地面");
                    Assert.AreEqual(crown, input.SelectedCharacter);
                    Assert.IsTrue(crown.CurrentAction.CanShoot, "真实跳跃应保留这枚棋的出手权");
                    trace.Log($"红冠落稳 {landing:F3}，HP={crown.Health}；仍由同棋出手");
                    yield return DemoCapture.Observe("polar-elite-b-crown-landed");

                    Vector3 followup;
                    // 优先取得真实视线下的普通炮弹手；若被图形挡住，再走同一实际移镜，不用 CPU 发射。
                    var planned = tactical.TryChoose(battle, out var shot) && !shot.Jump &&
                        shot.Crew == crown && shot.Weapon == WeaponId.Cannonball;
                    if (planned) followup = shot.Point;
                    else
                    {
                        var target = battle.GetTeam(1).Characters.Where(c => c.Alive).OrderBy(c =>
                            Vector3.Distance(c.transform.position, crown.transform.position)).First();
                        followup = target.PhysicsCenter;
                    }
                    var command = new Command(crown, followup, WeaponId.Cannonball, tactic: "撤位后同棋出手");
                    yield return AimAndCommit(command, new[] { followup }.Concat(
                        battle.GetTeam(1).Characters.Where(c => c.Alive).Select(c => c.PhysicsCenter)).ToArray());
                    Assert.AreEqual(1, crownJumps);
                    Assert.AreEqual(1, crownShots);
                }

                var red = battle.GetTeam(0);
                var blue = battle.GetTeam(1);
                int priorRed = red.TotalTurnsTaken;
                yield return Wait(() => trace.Outcome.HasValue ||
                    (battle.CurrentTeam == red && red.TotalTurnsTaken > priorRed && blue.TotalTurnsTaken > 0),
                    "等待真实首轮回击后的红队交接/真实结算超时");
                Assert.That(blue.TotalTurnsTaken, Is.EqualTo(1), "应只比较第一次自然蓝方回应");
                trace.Log($"{variant} 蓝动作={blueActors} 蓝意图={string.Join(" / ", blueIntents)} " +
                    $"蓝命中={string.Join(" / ", blueHits)}；红冠跳={crownJumps}, 出手={crownShots}, " +
                    $"起={start:F3} 落={landing:F3} 终={crown.transform.position:F3} HP={crown.Health}, " +
                    $"在场={crown.Alive}, 落水={crown.Drowned}, 红冠失去={battle.LostCrown}");
                Debug.Log(trace.Report($"POLAR_ELITE_R88_AB {variant}：仅比较首轮，不作通关证明"));
                if (trace.Outcome.HasValue && battle.LostCrown)
                {
                    Assert.IsTrue(guardedExit.HasValue, "有红冠失守却未收到真实出局事件");
                    var lines = typeof(BattleHud).GetField("settlementLinesText", BindingFlags.NonPublic | BindingFlags.Instance)
                        ?.GetValue(hud) as TMPro.TMP_Text;
                    Assert.NotNull(lines);
                    yield return Wait(() => lines.isActiveAndEnabled && lines.text.Contains("复活额度只在胜后生效"),
                        "失败结算没有说明为何不能立即扣额复活");
                    yield return new WaitForSecondsRealtime(UiMotionRules.PanelShowSeconds + .05f);
                    var lost = guardedExit.Value;
                    string cause = lost.Cause switch
                    {
                        CrewExitKind.Water => "落水",
                        CrewExitKind.Fall => "坠落",
                        CrewExitKind.OutOfBounds => "出界",
                        CrewExitKind.Health => "生命耗尽",
                        _ => throw new InvalidOperationException("未识别的实际护冠出局事件")
                    };
                    StringAssert.Contains("红#1 " + cause, lines.text);
                    if (lost.Cause != CrewExitKind.Health && lost.RemainingHealth > 0)
                        StringAssert.Contains("余血 " + lost.RemainingHealth, lines.text);
                    lines.ForceMeshUpdate();
                    Assert.False(lines.isTextOverflowing, lines.text);
                    Assert.LessOrEqual(lines.textBounds.size.y, lines.rectTransform.rect.height + .6f);
                    yield return DemoCapture.Observe("polar-crown-loss");
                }
            }
            finally
            {
                input.ReviewPointAimScreenPosition = null;
                Time.timeScale = oldTime;
                trace.Unsubscribe();
                EventBus.Unsubscribe(BattleEvents.ActionSelected, OnAction);
                EventBus.Unsubscribe(BattleEvents.AiActionPreparing, OnPreparing);
                EventBus.Unsubscribe(BattleEvents.CrewDamaged, OnHit);
                EventBus.Unsubscribe(BattleEvents.ThrowResolved, OnResolved);
                EventBus.Unsubscribe(BattleEvents.CrewDied, RecordGuard);
            }

            void OnAction(ActionSelectedPayload action)
            {
                if (action.TeamIndex == 1) blueActors++;
                else if (action.CrewId == crown.CrewId)
                {
                    if (action.Kind == BattleActionKind.ThrowSelf) crownJumps++;
                    if (action.Kind == BattleActionKind.UseWeapon) crownShots++;
                }
            }

            void OnPreparing(int actor)
            {
                if (battle.CurrentTeam != battle.GetTeam(1) || preparing?.GetValue(turns) is not BattleAiPlan plan)
                    return;
                var enemies = battle.GetTeam(0).Characters.Where(c => c != null && c.Alive).ToArray();
                string target = plan.TargetIndex >= 0 && plan.TargetIndex < enemies.Length
                    ? enemies[plan.TargetIndex].CrewId.ToString() : "无单棋目标";
                blueIntents.Add($"蓝#{actor} {plan.Kind}/{plan.Weapon} 目标红#{target}");
            }

            void OnHit(CrewDamagedPayload hit)
            {
                if (battle.CurrentTeam == battle.GetTeam(1))
                    blueHits.Add($"{hit.TeamIndex}:{hit.CrewId} -{hit.HealthRemoved} HP={hit.Health}");
            }

            void OnResolved(ThrowFeedbackPayload result)
            {
                if (result.TeamIndex == 1)
                    blueHits.Add($"蓝#{result.CrewId} {result.Weapon}/{result.End} 主要受击#{result.VictimId}");
            }

            IEnumerator AimAndCommit(Command initial, Vector3[] desiredPoints)
            {
                Assert.IsTrue(input.SelectedCharacter == initial.Crew || input.SelectUnit(initial.Crew),
                    "生产玩家选棋失败");
                Assert.AreEqual(initial.Crew, input.SelectedCharacter);
                int stock = initial.Jump ? -1 : initial.Crew.Inventory.CountUses(initial.Weapon);
                Assert.IsTrue(initial.Jump ? input.SelectThrowSelf() : BattleApi.SelectWeapon((int)initial.Weapon),
                    "通过生产操作未进入跳跃/炮弹入口");
                yield return new WaitForSecondsRealtime(UiMotionRules.PanelShowSeconds + .05f);
                var hits = new List<RaycastResult>();
                PointerEventData pointer = null;
                foreach (var desired in desiredPoints)
                {
                    bool Seen(out Vector2 cursor, out PointAimSurface visible) =>
                        TryVisiblePoint(battle.PhysicsWorld, Camera.main, initial.Crew, desired, out cursor, out visible,
                            out _, hits, ref pointer, diagnostics: true) && !visible.Water;

                    if (initial.Jump &&
                        (!battle.PhysicsWorld.TerrainCollision.SampleTopY(desired.x, desired.z, desired.y + .20f,
                            out float y) || Mathf.Abs(y - desired.y) > .15f)) continue;
                    if (!Seen(out var point, out var surface))
                    {
                        yield return ReframeVisiblePoint(cameraMouse, tactical, initial, desired, trace);
                        if (!Seen(out point, out surface)) continue;
                    }
                    input.ReviewPointAimScreenPosition = point;
                    yield return null;
                    yield return null;
                    var impact = input.AimImpactHit;
                    if (!input.IsOperationActive || input.AimTargetClamped || (initial.Jump && input.AimPathObstructed) ||
                        impact.Kind == BallisticHitKind.OutOfBounds || impact.Kind == BallisticHitKind.Water ||
                        (initial.Jump && (impact.Kind != BallisticHitKind.Floor ||
                            Vector3.Distance(impact.SurfacePoint, surface.Point) > .95f)))
                    {
                        input.ReviewPointAimScreenPosition = null;
                        continue;
                    }

                    trace.Log($"正式瞄准 {initial} 屏={point:F2} 表面={surface.Point:F3} 实际首碰={impact.Kind}@{impact.SurfacePoint:F3}");
                    int actionsBefore = trace.PlayerCommands;
                    BattleApi.ConfirmOperation();
                    input.ReviewPointAimScreenPosition = null;
                    Assert.AreEqual(actionsBefore + 1, trace.PlayerCommands, "确认没有产生真实红方行动");
                    if (stock > 0 && stock < int.MaxValue)
                        Assert.AreEqual(stock - 1, initial.Crew.Inventory.CountUses(initial.Weapon));
                    yield break;
                }
                BattleApi.CancelOperation();
                Assert.Fail(trace.Report(variant + " 不存在可通过真实镜头确认的指定动作；不注入落点或胜负"));
            }
        }
    }
}
