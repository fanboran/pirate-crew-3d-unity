using System;
using System.Collections;
using System.IO;
using CheckersBrawl.Core;
using CheckersBrawl.Roguelike;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using RunApi = CheckersBrawl.Roguelike.RoguelikeRunApi;

namespace CheckersBrawl.Tests
{
    public sealed class AdventureCheckpointTests
    {
        SaveManager _save;
        GameObject _created;
        string _before, _isolated;

        [UnitySetUp]
        public IEnumerator Setup()
        {
            yield return null;
            _save = SaveManager.Instance;
            if (_save == null)
            {
                _created = new GameObject("AdventureCheckpointTestSave");
                _save = _created.AddComponent<SaveManager>();
            }
            _before = _save.SaveRootPath;
            _isolated = Path.Combine(Path.GetTempPath(), "pc3d-checkpoint-" + Guid.NewGuid().ToString("N"));
            _save.SaveRootPath = _isolated;
            RunApi.Reset();
        }

        [TearDown]
        public void Cleanup()
        {
            RunApi.Reset();
            if (_save != null) _save.SaveRootPath = _before;
            if (_created != null) UnityEngine.Object.DestroyImmediate(_created);
            if (_isolated != null && Directory.Exists(_isolated)) Directory.Delete(_isolated, true);
        }

        [Test]
        public void DepartureRestoresRosterRewardDiceAndTheNextRoute()
        {
            var run = RunApi.StartNewRun(9345, new[] { 1, 5, 6, 8, 9, 10, 11 });
            Assert.IsFalse(RoguelikeCheckpointStore.CanContinue, "仅打开新整备不应覆盖旧档");
            Assert.IsTrue(RunApi.RequestBattle(run.CurrentMapNumber));
            var binding = RunApi.BeginBattle(run.CurrentMapNumber, 4, true, false);
            Assert.NotNull(binding);
            Assert.IsTrue(RunApi.FinishBattle(binding, true, new[] { true, false, false, false }));
            Assert.IsTrue(RunApi.TryClaimDiceSet());
            Assert.IsTrue(RunApi.TryChooseDoor(run.RouteDoors[1]));
            int chosenMap = run.CurrentMapNumber;
            int chosenQuota = run.ReviveQuota;
            Assert.IsTrue(RunApi.TrySwapFormation(0, 2));
            int front = run.Pieces[0].Id;
            var bag = RunApi.TradeBag;
            Assert.NotNull(bag);
            int bagId = bag.InstanceId;
            Assert.IsTrue(RunApi.TryPrepare(bag, front, AttachmentId.ArmorShell));
            Assert.IsTrue(RunApi.RequestBattle(chosenMap));
            var firstAttempt = RunApi.BeginBattle(chosenMap, 4, true, false);
            Assert.That(bag.DiceCount(DieKind.D4), Is.Zero);
            Assert.IsTrue(RunApi.TrySelectDie(firstAttempt, 0, DieKind.D8, out var selection));
            Assert.IsTrue(RunApi.TryConfirmDie(firstAttempt, selection, out var firstRoll));

            Assert.IsTrue(RoguelikeCheckpointStore.TrySuspendCurrentBattle());
            Assert.IsFalse(RunApi.HasPlayerRun, "存点退出只清本场运行态");
            Assert.IsNull(RunApi.LastBattle, "退出不触发胜负结算");
            Assert.IsTrue(RoguelikeCheckpointStore.CanContinue);
            Assert.IsTrue(RoguelikeCheckpointStore.TryContinue());
            var resumed = RunApi.Run;
            Assert.That(resumed.CurrentMapNumber, Is.EqualTo(chosenMap));
            Assert.That(resumed.CurrentChapter, Is.EqualTo(1));
            Assert.That(resumed.CurrentLevel, Is.EqualTo(2));
            Assert.That(resumed.CurrentNode, Is.EqualTo(NodeType.Elite));
            Assert.That(resumed.Pieces[0].Id, Is.EqualTo(front));
            Assert.That(resumed.ReviveQuota, Is.EqualTo(chosenQuota));
            Assert.That(resumed.Preparation.Item, Is.EqualTo(AttachmentId.ArmorShell));
            Assert.IsFalse(resumed.Preparation.Paid);
            Assert.That(resumed.Preparation.Bag.InstanceId, Is.EqualTo(bagId));
            Assert.That(resumed.Preparation.Bag.DiceCount(DieKind.D4), Is.EqualTo(1));
            Assert.IsTrue(RunApi.RequestBattle(chosenMap));
            var retry = RunApi.BeginBattle(chosenMap, 4, true, false);
            Assert.That(resumed.Preparation.Bag.DiceCount(DieKind.D4), Is.Zero, "同次续战只付一次");
            Assert.IsTrue(RunApi.TrySelectDie(retry, 0, DieKind.D8, out selection));
            Assert.IsTrue(RunApi.TryConfirmDie(retry, selection, out var secondRoll));
            Assert.That(secondRoll.First.Value, Is.EqualTo(firstRoll.First.Value), "重开同一场不重摇随机结果");
            Assert.IsTrue(RunApi.FinishBattle(retry, false, new bool[4]));
            Assert.IsFalse(RoguelikeCheckpointStore.CanContinue, "正常失败已结算，不能回滚复活");
        }

        [Test]
        public void BadCheckpointDoesNotReplaceSessionOrRewriteUnreadableBytes()
        {
            var bad = new SaveData();
            bad.SetData(RoguelikeCheckpointStore.Key, "not-a-checkpoint");
            Assert.IsTrue(_save.SaveToSlot(RoguelikeCheckpointStore.Slot, bad));
            var unopened = RunApi.StartNewRun(10, new[] { 1, 5, 6 });
            Assert.IsTrue(RoguelikeCheckpointStore.CanContinue);
            Assert.IsFalse(RoguelikeCheckpointStore.TryContinue());
            Assert.AreSame(unopened, RunApi.Run);
            Assert.That(_save.TryLoadSlotQuiet(RoguelikeCheckpointStore.Slot).GetData(RoguelikeCheckpointStore.Key),
                Is.EqualTo("not-a-checkpoint"));
        }
    }
}
