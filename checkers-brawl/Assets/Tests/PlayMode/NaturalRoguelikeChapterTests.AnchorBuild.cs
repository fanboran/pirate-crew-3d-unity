using System;
using System.Collections;
using System.Linq;
using CheckersBrawl.Battle;
using CheckersBrawl.Combat;
using CheckersBrawl.Core;
using CheckersBrawl.Data;
using CheckersBrawl.Roguelike;
using NUnit.Framework;
using UnityEngine;

namespace CheckersBrawl.Tests
{
    public sealed partial class NaturalRoguelikeChapterTests
    {
        const string NaturalAnchorFlag = "PC3D_NATURAL_ANCHOR_BUILD";
        const string PreviousChoicesFlag = "PC3D_NATURAL_RUN_CHOICES";
        bool NaturalAnchorBuild => _fullRun && Environment.GetEnvironmentVariable(NaturalAnchorFlag) == "1";

        RoguelikeRunState _anchorObservedRun;
        int _anchorOwnerId;
        int _anchorInstanceId;
        int _anchorAdmissions;
        string _firstPaidRevive;

        IEnumerator TryNaturalAnchorWorkshop(RoguelikeRunState run)
        {
            if (!NaturalAnchorBuild || _anchorOwnerId != 0 || run.RouteTargetChapter != 2 ||
                !run.RouteDoors.Any(d => d.IsWorkshop)) yield break;

            // 只有战后真的扣过额度、目标能获得非制式库存且至少有一线救援时，
            // 才拿本章工坊换进攻。否则让原路线/工坊策略接着走，不伪造前置。
            if (!_tacticalPolicy || _firstPaidRevive == null ||
                !RoguelikeRunApi.Unlocks.IsUnlocked(AttachmentId.PersonalAnchor) ||
                Environment.GetEnvironmentVariable("PC3D_NATURAL_ROGUE_NO_WORKSHOP") == "1" ||
                run.ReviveQuota < run.PieceCount)
            {
                Debug.Log($"[AnchorBuild] 保留原策略：真实首扣={_firstPaidRevive ?? "无"}，额度={run.ReviveQuota}，编队={run.PieceCount}");
                yield break;
            }

            var owner = run.Pieces.Select((pawn, slot) => (Pawn: pawn, Slot: slot))
                .Where(x => !x.Pawn.HasAttachment(AttachmentId.PersonalAnchor) &&
                    !BattleOpeningKit.ForSeat(x.Slot, run.PieceCount).Contains(WeaponId.Anchor))
                .Select(x => (x.Pawn, x.Slot, Full: x.Pawn.Attachments.Count >= RoguelikeRules.MaxAttachmentsPerPiece,
                    Armor: x.Pawn.Attachments.Count(i => i == AttachmentId.ArmorShell)))
                .Where(x => !x.Full || x.Armor > 1) // 只肯换重复甲，保留跳靴、急救或唯一减击退。
                .OrderBy(x => x.Full).ThenByDescending(x => x.Armor).ThenBy(x => x.Slot)
                .FirstOrDefault();
            if (owner.Pawn == null)
            {
                Debug.Log("[AnchorBuild] 无可装的非坠星舱席；保留原工坊策略");
                yield break;
            }

            int quota = run.ReviveQuota;
            int pieceId = owner.Pawn.Id;
            var route = run.RouteDoors.Where(d => !d.IsWorkshop).Select(DoorSignature).ToArray();
            var roster = run.Pieces.Select(p => p.Id).ToArray();
            var dice = CarriedDiceProof(run);
            var location = (run.CurrentChapter, run.CurrentLevel, run.CurrentMapNumber);
            ClickRow("VisitWorkshop");
            yield return Wait(() => run.WorkshopPending && FindRow("Piece" + pieceId) != null,
                "合法第二章工坊没有进入真实整备页");
            ClickRow("Piece" + pieceId);
            yield return Wait(() => FindRow("WorkshopPersonalAnchor") != null, "选中的非制式舱席没有装锚选项");
            var workshopRow = FindRow("WorkshopPersonalAnchor");
            Assert.IsTrue(workshopRow.GetComponentsInChildren<TMPro.TextMeshProUGUI>().Any(t =>
                t.text.Contains(pieceId + "号") && t.text.Contains("坠星舱")), "界面未点名受装的棋与战内武器");
            yield return DemoCapture.Observe("natural-anchor-01-workshop");
            ClickRow("WorkshopPersonalAnchor");
            if (owner.Full)
            {
                yield return Wait(() => FindRow("ReplaceArmorShell") != null, "满位安装没有真实替换选择");
                Assert.IsTrue(run.WorkshopPending, "没有确认换下之前不能提前消费工坊");
                ClickRow("ReplaceArmorShell");
            }
            yield return Wait(() => !run.WorkshopPending && run.HasPendingRoute, "装锚没有走真实结算");
            Assert.AreEqual(location, (run.CurrentChapter, run.CurrentLevel, run.CurrentMapNumber));
            CollectionAssert.AreEqual(route, run.RouteDoors.Select(DoorSignature));
            CollectionAssert.AreEqual(roster, run.Pieces.Select(p => p.Id));
            CollectionAssert.AreEqual(dice, CarriedDiceProof(run), "安装不应奖励、扣除或进化普通骰组");
            Assert.AreEqual(quota, run.ReviveQuota, "选择装锚不能同时领取补给");
            Assert.IsNull(FindRow("VisitWorkshop"), "安装应占用本章唯一工坊服务");
            Assert.IsTrue(owner.Pawn.HasAttachment(AttachmentId.PersonalAnchor));
            var grant = run.Weapons.Single(w => w.OwnerPieceId == pieceId && w.WeaponId == RoguelikeWeaponId.HeavyAnchor);
            Assert.AreEqual(AmmoKind.PerBattle, grant.AmmoKind);
            Assert.AreEqual(RoguelikeRunApi.PersonalAnchorCharges, grant.AmmoRemaining);
            _anchorOwnerId = pieceId;
            _anchorInstanceId = grant.InstanceId;
            Debug.Log($"[AnchorBuild] INSTALLED 前置真扣={_firstPaidRevive}，下一战={run.RouteTargetChapter}-{run.RouteTargetLevel}，"
                + $"{pieceId}号第{owner.Slot + 1}席实例{grant.InstanceId}，战前库存={grant.AmmoRemaining}，"
                + $"放弃工坊补给，复活仍{quota}，骰组及两门不变；换下甲={owner.Full}");
        }

        static string[] CarriedDiceProof(RoguelikeRunState run) => run.Weapons
            .Where(w => w.WeaponId == RoguelikeWeaponId.GamblerDice)
            .Select(w => $"{w.InstanceId}:{w.AmmoRemaining}:{string.Join("/", w.UnlockedBranches)}").ToArray();

        IEnumerator PlayWithNaturalAnchorEvidence(RoguelikeRunState run, BattleTrace trace)
        {
            if (!NaturalAnchorBuild)
            {
                yield return PlayFromRealButton(trace);
                yield break;
            }
            if (!ReferenceEquals(run, _anchorObservedRun))
            {
                _anchorObservedRun = run;
                _anchorOwnerId = _anchorInstanceId = _anchorAdmissions = 0;
                _firstPaidRevive = null;
            }

            string stage = $"{run.CurrentChapter}-{run.CurrentLevel}";
            bool hasGrant = _anchorOwnerId != 0 && run.TryGetPiece(_anchorOwnerId, out var pawn) &&
                pawn.HasAttachment(AttachmentId.PersonalAnchor);
            if (!hasGrant)
            {
                if (_anchorOwnerId != 0)
                {
                    Assert.IsFalse(run.Weapons.Any(w => w.InstanceId == _anchorInstanceId),
                        "真实减员或换下重锚后不能留下孤立专属武器");
                    Debug.Log($"[AnchorBuild] {stage} {_anchorOwnerId}号已失去装备或永久减员，后续无复弹可验");
                }
                yield return PlayFromRealButton(trace);
                RememberAnchorOutcome(run, trace, stage);
                yield break;
            }

            var pending = run.Weapons.Single(w => w.InstanceId == _anchorInstanceId && w.OwnerPieceId == _anchorOwnerId);
            Assert.AreEqual(RoguelikeWeaponId.HeavyAnchor, pending.WeaponId);
            Assert.AreEqual(AmmoKind.PerBattle, pending.AmmoKind);
            Debug.Log($"[AnchorBuild] PREPARED {stage} 地图{run.CurrentMapNumber}，{_anchorOwnerId}号"
                + $"第{run.FindSlotOfPiece(_anchorOwnerId) + 1}席仍绑定实例{pending.InstanceId}；每战额外{RoguelikeRunApi.PersonalAnchorCharges}发");

            // 暂停证明骰组存在时「把首发炮改为掷骰」的旧验收捷径。当前回合由原 Tactical
            // 自行在可见合法解中取舍，包括原生炮、原生骰、锚与跳跃；不写命令、目标或结果。
            string oldChoicesFlag = Environment.GetEnvironmentVariable(PreviousChoicesFlag);
            var observer = new AnchorBattleObservation(run, trace, _anchorOwnerId, _anchorInstanceId, stage);
            EventBus.Subscribe(BattleEvents.BattleStarted, observer.Enter);
            EventBus.Subscribe(BattleEvents.OperationChanged, observer.AimOrFire);
            try
            {
                Environment.SetEnvironmentVariable(PreviousChoicesFlag, "0");
                yield return PlayFromRealButton(trace);
            }
            finally
            {
                Environment.SetEnvironmentVariable(PreviousChoicesFlag, oldChoicesFlag);
                EventBus.Unsubscribe(BattleEvents.OperationChanged, observer.AimOrFire);
                EventBus.Unsubscribe(BattleEvents.BattleStarted, observer.Enter);
            }
            Assert.NotNull(observer.Owner, "正常战斗没有完成武器库存核验");
            _anchorAdmissions++;
            observer.Report(_anchorAdmissions);
            RememberAnchorOutcome(run, trace, stage);
        }

        void RememberAnchorOutcome(RoguelikeRunState run, BattleTrace trace, string stage)
        {
            if (trace.Outcome == MatchOutcome.Team0Win && _firstPaidRevive == null &&
                RoguelikeRunApi.LastBattle?.ReviveQuotaSpent > 0)
            {
                _firstPaidRevive = stage + "/地图" + trace.Map;
                Debug.Log($"[AnchorBuild] FIRST_PAID_REVIVE {_firstPaidRevive}，额度{RoguelikeRunApi.LastBattle.ReviveQuotaSpent}，"
                    + "贴身重锚可在尚未使用的后续工坊安装");
            }
            if (run.RunFailed)
                Debug.Log($"[AnchorBuild] NATURAL_DEFEAT {stage}；入战核验{_anchorAdmissions}场，"
                    + (_anchorOwnerId == 0 ? "尚未合法安装" : "安装并不等于胜利"));
        }

        sealed class AnchorBattleObservation
        {
            readonly RoguelikeRunState _run;
            readonly BattleTrace _trace;
            readonly int _pieceId, _instance;
            readonly string _stage;
            int _startAmmo, _aimAmmo = -1, _shots;

            public CrewBase Owner { get; private set; }

            public AnchorBattleObservation(RoguelikeRunState run, BattleTrace trace, int pieceId, int instance, string stage)
            {
                _run = run;
                _trace = trace;
                _pieceId = pieceId;
                _instance = instance;
                _stage = stage;
            }

            public void Enter(BattleStartedPayload payload)
            {
                var battle = UnityEngine.Object.FindObjectOfType<BattleController>();
                Assert.IsNotNull(battle);
                Assert.IsTrue(battle.IsPlayerRunBattle);
                Assert.AreEqual(_trace.Map, payload.LevelNumber);
                int seat = _run.FindSlotOfPiece(_pieceId);
                var reds = battle.GetTeam(0).Characters;
                Assert.AreEqual(_trace.OpeningPieceIds[seat], _pieceId);
                Assert.IsTrue(_run.Weapons.Any(w => w.InstanceId == _instance && w.OwnerPieceId == _pieceId));
                var owner = reds[seat];
                int baseAmmo = BattleOpeningKit.ForSeat(seat, reds.Count).Contains(WeaponId.Anchor) ? 1 : 0;
                _startAmmo = owner.Inventory.CountUses(WeaponId.Anchor);
                Assert.AreEqual(baseAmmo + RoguelikeRunApi.PersonalAnchorCharges, _startAmmo,
                    "实际入战必须在本棋原席道具外新增两发/跨战复位");
                Owner = owner;
                Debug.Log($"[AnchorBuild] ENTRANCE {_stage} 地图{payload.LevelNumber}，"
                    + $"{_pieceId}号席{seat + 1} 实例{_instance}，坠星舱{_startAmmo}发=席位{baseAmmo}+挂件{RoguelikeRunApi.PersonalAnchorCharges}");
            }

            public void AimOrFire(OperationChangedPayload operation)
            {
                if (Owner == null || operation.CrewId != Owner.CrewId || !operation.IsWeapon ||
                    operation.WeaponId != WeaponId.Anchor || operation.Roll.HasValue) return;

                int stock = Owner.Inventory.CountUses(WeaponId.Anchor);
                if (operation.Active) _aimAmmo = stock;
                else if (_aimAmmo >= 0)
                {
                    Assert.That(_aimAmmo - stock, Is.InRange(0, 1), "普通架势结束只能是取消或实扣一发");
                    if (stock == _aimAmmo - 1)
                    {
                        _shots++;
                        Debug.Log($"[AnchorBuild] FIRED {_stage} {_pieceId}号真实坠星舱 {_aimAmmo}→{stock}（非掷骰）");
                    }
                    _aimAmmo = -1;
                }
            }

            public void Report(int admissions)
            {
                Debug.Log($"[AnchorBuild] ROUND {_stage} 入场#{admissions}，原生结果={_trace.Outcome}，"
                    + $"己方实扣锚{_shots}发，库存{_startAmmo}→{Owner.Inventory.CountUses(WeaponId.Anchor)}，"
                    + "实掷骰=" + _trace.DiceShots + (_shots == 0 ? "；未自然选择该武器，不补做出手" : ""));
            }
        }
    }
}
