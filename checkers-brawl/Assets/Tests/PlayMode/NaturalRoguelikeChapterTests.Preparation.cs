using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using CheckersBrawl.Roguelike;
using CheckersBrawl.UI.Controls;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;

namespace CheckersBrawl.Tests
{
    public sealed partial class NaturalRoguelikeChapterTests
    {
        // 对照组仍会优先实掷。此组给同样的一套骰另一种用途，不改变路线、胜负或敌方。
        bool UsePreparation => RunChoices && _tacticalPolicy &&
            Environment.GetEnvironmentVariable("PC3D_NATURAL_TRADE_BOOTS") == "1";

        static IEnumerator PrepareOneBattle(RoguelikeRunState run)
        {
            var owner = run.Pieces[0];
            var bag = RoguelikeRunApi.TradeBag;
            Assert.IsNotNull(bag, "首场工坊的七骰应当可以整备");
            Assert.AreEqual(7, bag.AmmoRemaining);
            Assert.IsTrue(owner.HasAttachment(AttachmentId.ArmorShell));
            Assert.IsFalse(owner.HasAttachment(AttachmentId.SpringBoots));
            Assert.AreEqual(1, bag.DiceCount(DieKind.D4));
            Assert.AreEqual(1, bag.DiceCount(DieKind.D6));
            yield return TradeClick("TradeBoots");
            Assert.AreSame(bag, run.Preparation?.Bag);
            Assert.AreEqual(owner.Id, run.Preparation.PieceId);
            Assert.AreEqual(AttachmentId.SpringBoots, run.Preparation.Item);
            Assert.IsFalse(run.Preparation.Paid);
            Assert.AreEqual(7, bag.AmmoRemaining);
            yield return TradeClick("CancelTrade");
            Assert.IsNull(run.Preparation);
            Assert.AreEqual(7, bag.AmmoRemaining);
            yield return TradeClick("TradeBoots");
            Assert.AreEqual(owner.Id, run.Preparation?.PieceId);
            Assert.AreEqual(7, bag.AmmoRemaining);
            Assert.IsTrue(run.TryGetAttachmentBonusesAtSlot(0, out var before));
            Assert.AreEqual(0, before.ExtraJumps, "预约未出发不能提前生效");
            Debug.Log($"[RunChoices] 战备：组{bag.DiceSetNumber} 双跳→撤回→再选，棋号{owner.Id}，未提前扣库存");
        }

        static IEnumerator TradeClick(string name)
        {
            yield return Wait(() => FindRow(name) != null, "找不到整备按钮 " + name);
            var row = FindRow(name);
            var list = row.GetComponentInParent<AseView>();
            Assert.NotNull(list);
            Canvas.ForceUpdateCanvases();
            var rect = (RectTransform)row.transform;
            var screen = list.Viewport;
            float delta = screen.rect.center.y - screen.InverseTransformPoint(rect.TransformPoint(rect.rect.center)).y;
            list.SetViewScroll(new Vector2Int(0, Mathf.Max(0, Mathf.RoundToInt(list.ViewScroll.y + delta))));
            yield return null;
            var center = RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center));
            var pointer = new PointerEventData(EventSystem.current)
            {
                position = center, pressPosition = center, button = PointerEventData.InputButton.Left,
                eligibleForClick = true
            };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(pointer, hits);
            Assert.IsNotEmpty(hits, "整备行未收到鼠标命中：" + name);
            var target = ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject);
            Assert.AreSame(row, target, "整备行被遮挡：" + name + " → " + hits[0].gameObject.name);
            pointer.pointerCurrentRaycast = pointer.pointerPressRaycast = hits[0];
            Assert.IsTrue(ExecuteEvents.Execute(target, pointer, ExecuteEvents.pointerClickHandler));
            yield return null;
        }

        static void VerifyOneBattlePreparation(RoguelikeRunState run)
        {
            var trade = run.Preparation;
            Assert.NotNull(trade);
            Assert.IsTrue(trade.Paid);
            Assert.AreEqual(5, trade.Bag.AmmoRemaining);
            Assert.AreEqual(0, trade.Bag.DiceCount(DieKind.D4));
            Assert.AreEqual(0, trade.Bag.DiceCount(DieKind.D6));
            Assert.AreEqual(run.Pieces[0].Id, trade.PieceId);
            Assert.IsFalse(run.Pieces[0].HasAttachment(AttachmentId.SpringBoots), "临战装备不应占永久挂件");
            Assert.IsTrue(run.TryGetAttachmentBonusesAtSlot(0, out var bonus));
            Assert.IsTrue(bonus.ReducesKnockback);
            Assert.AreEqual(1, bonus.ExtraJumps);
            Debug.Log($"[RunChoices] 实战入场：棋号{trade.PieceId}保留护甲，D4+D6 入场扣 7→5，额外跳跃={bonus.ExtraJumps}");
        }

        static bool ShellAndBootsAt(int slot)
        {
            var run = RoguelikeRunApi.Run;
            return run.TryGetAttachmentBonusesAtSlot(slot, out var bonus) &&
                bonus.ReducesKnockback && bonus.ExtraJumps > 0;
        }
    }
}
