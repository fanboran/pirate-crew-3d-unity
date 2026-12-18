using System;
using System.Collections;
using System.Linq;
using System.Collections.Generic;
using UnityEngine.EventSystems;
using CheckersBrawl.Battle;
using CheckersBrawl.Core;
using CheckersBrawl.Data;
using CheckersBrawl.Roguelike;
using NUnit.Framework;
using UnityEngine;

namespace CheckersBrawl.Tests
{
    public sealed partial class NaturalRoguelikeChapterTests
    {
        // 在原 FullRun 临时存档和时限内运行。只改红方的可见选择，战果、奖励、掉落和蓝方不作布置。
        bool RunChoices => _fullRun && Environment.GetEnvironmentVariable("PC3D_NATURAL_RUN_CHOICES") == "1";

        static IEnumerator VisitFirstWorkshop(RoguelikeRunState run)
        {
            Assert.AreEqual(0, run.CurrentStageIndex);
            Assert.IsFalse(run.HasPendingLoot);
            var before = run.RouteDoors.Where(d => !d.IsWorkshop).Select(DoorSignature).ToArray();
            int quota = run.ReviveQuota;
            ClickRow("VisitWorkshop");
            yield return Wait(() => run.WorkshopPending && FindRow("WorkshopNewDice") != null, "首胜无法组装骰组");
            ClickRow("WorkshopNewDice");
            yield return Wait(() => !run.WorkshopPending && run.HasPendingRoute, "组装后没有回到原路线");
            CollectionAssert.AreEqual(before, run.RouteDoors.Where(d => !d.IsWorkshop).Select(DoorSignature));
            Assert.IsNull(FindRow("VisitWorkshop"));
            Assert.AreEqual(quota, run.ReviveQuota);
            var bag = run.Weapons.Single(w => w.WeaponId == RoguelikeWeaponId.GamblerDice);
            Assert.AreEqual(7, bag.AmmoRemaining);
            Debug.Log($"[RunChoices] 工坊放弃补额度，组装骰组{bag.DiceSetNumber}，余{bag.AmmoRemaining}，复活{quota}；两门保留");
        }

        static Command UseCarriedDice(Command cmd, BattleTrace trace)
        {
            if (cmd.Jump || cmd.Die.HasValue || trace.DiceShots != 0 || cmd.Crew.CoinThrowsRemaining > 0 ||
                (cmd.Weapon != WeaponId.Cannonball && cmd.Weapon != WeaponId.Dynamite) ||
                BattleApi.CurrentDiceSet == null) return cmd;
            foreach (var die in DieOrder)
                if (BattleApi.DiceCount(die) > 0)
                    return new Command(cmd.Crew, cmd.Point, WeaponId.Cannonball, die: die, tactic: "跨战实掷");
            return cmd;
        }

        static IEnumerator VerifyOpeningActions(BattleController battle, BattleInteractionController input,
            CrewBase pawn, bool dice)
        {
            var world = battle.PhysicsWorld;
            var hits = new List<RaycastResult>();
            PointerEventData pointer = null;
            Vector3[] arc = new Vector3[StandardThrowRules.PreviewMaxSteps];
            int actions = 0;
            void Count(ActionSelectedPayload action)
            {
                if (action.CrewId == pawn.CrewId && action.Kind ==
                    (dice ? BattleActionKind.UseWeapon : BattleActionKind.ThrowSelf)) actions++;
            }

            EventBus.Subscribe(BattleEvents.ActionSelected, Count);
            try
            {
                int turn = battle.CurrentTeam.TotalTurnsTaken;
                for (int index = 0; index < (dice ? 1 : 2); index++)
                {
                    Assert.AreSame(pawn, input.SelectedCharacter);
                    Assert.AreEqual(turn, battle.CurrentTeam.TotalTurnsTaken);
                    if (dice) Assert.IsTrue(BattleApi.SelectDie(DieKind.D8));
                    else Assert.IsTrue(input.SelectThrowSelf());
                    yield return new WaitForSecondsRealtime(.45f);
                    Assert.IsTrue(input.IsOperationActive);
                    Vector3 start = pawn.PhysicsCenter;
                    Vector3 foot = start - Vector3.up * pawn.WorldHalfExtents.y;
                    bool found = false;
                    for (int ring = 0; ring < 7 && !found; ring++)
                    for (int ray = 0; ray < 24 && !found; ray++)
                    {
                        float reach = dice ? 8 - ring : 1.5f + ring * .5f;
                        Vector3 spot = foot + Quaternion.Euler(0, ray * 15f, 0) * Vector3.forward * reach;
                        if (!world.TerrainCollision.SampleTopY(spot.x, spot.z, foot.y + 1.5f, out spot.y) ||
                            !TryVisiblePoint(world, Camera.main, pawn, spot, out var cursor, out var aim,
                                out _, hits, ref pointer, false) || aim.Water || aim.Normal.y < .7f)
                            continue;
                        if (!dice)
                        {
                            var v = PointAimRules.SelectJump(world, start, aim.Point, pawn.WorldHalfExtents, pawn.CrewId, arc);
                            if (!JumpRules.PredictLanding(world, start, v, pawn.WorldHalfExtents, pawn.CrewId, arc,
                                out _, out var hit, out _, out bool blocked) || blocked ||
                                hit.Kind != BallisticHitKind.Floor || Vector3.Distance(hit.SurfacePoint, aim.Point) > .4f)
                                continue;
                        }
                        input.ReviewPointAimScreenPosition = cursor;
                        yield return null;
                        var actual = input.AimImpactHit;
                        found = dice ? actual.Kind == BallisticHitKind.Floor || actual.Kind == BallisticHitKind.Obstacle
                            : actual.Kind == BallisticHitKind.Floor && Vector3.Distance(actual.SurfacePoint, aim.Point) < .55f;
                    }
                    Assert.IsTrue(found, "重开后没有找到真实镜头可点击的落点");
                    BattleApi.ConfirmOperation();
                    input.ReviewPointAimScreenPosition = null;
                    Assert.AreEqual(index + 1, actions);
                    if (dice)
                    {
                        Assert.AreEqual(6, BattleApi.DiceSets[0].AmmoRemaining);
                        Debug.Log("[RunChoices] 新局实掷 D8 7→6");
                        yield break;
                    }
                    yield return Wait(() => input.State == InteractionState.SelectedIdle && pawn.IsGrounded,
                        "重开试跳没有回到同棋待操作状态");
                    float displacement = Vector3.Distance(start, pawn.PhysicsCenter);
                    Assert.Greater(displacement, .7f);
                    Assert.AreSame(pawn, input.SelectedCharacter);
                    Assert.IsTrue(pawn.CurrentAction.CanShoot);
                    Assert.AreEqual(index == 0, pawn.CurrentAction.CanThrow);
                    Debug.Log($"[RunChoices] 同回合第{index + 1}跳已着地 id={pawn.CrewId} 位移={displacement:F2} 仍可出手");
                }
                Assert.IsFalse(input.SelectThrowSelf(), "双跳不得有第三次");
            }
            finally
            {
                input.ReviewPointAimScreenPosition = null;
                EventBus.Unsubscribe(BattleEvents.ActionSelected, Count);
            }
        }

        static IEnumerator ClaimPairAndCheckNextBattle(RoguelikeRunState run)
        {
            var bag = run.Weapons.Single(w => w.WeaponId == RoguelikeWeaponId.GamblerDice);
            int left = bag.AmmoRemaining;
            ClickRow("DoubleRoll" + bag.InstanceId);
            yield return Wait(() => !run.HasPendingLoot, "精英战利品没有兑现双骰连掷");
            Assert.IsTrue(bag.CanPair);
            Assert.AreEqual(Math.Max(2, left), bag.AmmoRemaining);
            Debug.Log($"[RunChoices] 1-2 真胜精英，骰组{bag.DiceSetNumber}已进化双骰，余量={bag.AmmoRemaining}");
        }

        static void ObserveChoiceRoll(OperationChangedPayload action)
        {
            if (!action.Roll.HasValue) return;
            var roll = action.Roll.Value;
            Debug.Log($"[RunChoices] 实战掷出 实例{roll.Cost.WeaponInstanceId} 余{roll.Cost.AmmoRemainingAfter} " +
                $"{roll.First.Kind}={roll.First.Value} {roll.Second?.Kind}={roll.Second?.Value}");
        }

        static IEnumerator RestartFromUnlockedKit(RoguelikeRunState old)
        {
            // 不写入里程碑。核对真实隔离盘上已落档的开放条件，再点新局的备选方案。
            if (old.RunFailed)
                Assert.AreEqual(RunOpeningUnlocks.None, RoguelikeRunApi.LastBattle.EarnedOpenings,
                    "失败没有新增方案，不得沿用前次胜局的收据");
            Assert.IsTrue(RoguelikeRunApi.Unlocks.HasMilestone(RoguelikeMilestone.ClearFirstLevel));
            Assert.IsFalse(RoguelikeRunApi.HasUnsavedUnlocks, "解锁没有实存，不能把内存视作持久化");
            var data = SaveManager.Instance.TryLoadSlotQuiet(RoguelikeUnlockStore.Slot);
            Assert.NotNull(data);
            Assert.AreEqual(RoguelikeRunApi.SaveUnlocks(), data.GetData(RoguelikeUnlockStore.Key));
            bool dice = RoguelikeRunApi.Unlocks.HasMilestone(RoguelikeMilestone.FirstReviveSpent);
            yield return Wait(() => FindRow("OpeningBoots") != null, "首胜后无重开双跳");
            Assert.AreEqual(dice, FindRow("OpeningDice") != null);
            Assert.IsNull(FindRow("VisitWorkshop"));
            Assert.IsNull(FindRow("LootArmorShell"));
            ClickRow("OpeningBoots");
            yield return null;
            var fresh = RoguelikeRunApi.Run;
            Assert.AreNotSame(old, fresh);
            Assert.IsNull(RoguelikeRunApi.LastBattle, "换局后没有旧结算收据");
            Assert.AreEqual(0, fresh.CurrentStageIndex);
            Assert.AreEqual(RoguelikeRules.InitialPieceCount, fresh.PieceCount);
            Assert.AreEqual(8, fresh.ReviveQuota);
            Assert.AreEqual(1, fresh.WeaponCount);
            Assert.IsFalse(fresh.HasPendingLoot || fresh.HasPendingRoute || fresh.WorkshopPending || fresh.RunComplete);
            Assert.IsTrue(fresh.Pieces[0].HasAttachment(AttachmentId.SpringBoots));
            Assert.AreEqual(1, fresh.Pieces.Sum(p => p.Attachments.Count));
            if (dice)
            {
                ClickRow("OpeningDice");
                yield return null;
                Assert.AreEqual(7, fresh.ReviveQuota);
                Assert.AreEqual(0, fresh.Pieces.Sum(p => p.Attachments.Count));
            }
            ClickRow("EnterRunBattle");
            yield return SceneFlowTests.WaitForScene(SceneNames.Battle);
            yield return SceneFlowTests.WaitForTransitionEnd();
            var battle = UnityEngine.Object.FindObjectOfType<BattleController>();
            Assert.IsTrue(battle.IsPlayerRunBattle);
            Assert.AreSame(fresh, RoguelikeRunApi.Run);
            Assert.IsNull(RoguelikeRunApi.LastBattle);
            Assert.IsFalse(RoguelikeRunApi.CanChangeOpening);
            var pawn = battle.GetTeam(0).Characters[0];
            var input = UnityEngine.Object.FindObjectOfType<BattleInteractionController>();
            Assert.IsTrue(input.SelectedCharacter == pawn || input.SelectUnit(pawn));
            Assert.AreEqual(dice ? 1 : 0, BattleApi.DiceSets.Count);
            if (dice)
            {
                var bag = BattleApi.DiceSets[0];
                Assert.AreEqual(7, bag.AmmoRemaining);
                Assert.IsFalse(bag.HasBranch(RoguelikeCatalog.LoadedDiceBranch) ||
                    bag.HasBranch(RoguelikeCatalog.DoubleRollBranch));
            }
            yield return VerifyOpeningActions(battle, input, pawn, dice);
            Debug.Log($"[RunChoices] 隔离盘解锁已核，旧局结束于{old.CurrentChapter}-{old.CurrentLevel}，" +
                $"新1-1实战方案={fresh.Opening} 复活={fresh.ReviveQuota} 骰组={BattleApi.DiceSets.Count}");
        }
    }
}
