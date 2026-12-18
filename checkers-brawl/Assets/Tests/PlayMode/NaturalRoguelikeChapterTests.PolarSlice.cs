using System;
using System.Collections;
using System.Linq;
using CheckersBrawl.Battle;
using CheckersBrawl.Core;
using CheckersBrawl.Data;
using CheckersBrawl.Roguelike;
using CheckersBrawl.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace CheckersBrawl.Tests
{
    public sealed partial class NaturalRoguelikeChapterTests
    {
        const string EnablePolarSlice = "PC3D_NATURAL_POLAR_SLICE";
        const string RequirePolarSideStep = "PC3D_NATURAL_POLAR_REQUIRE_SIDE_STEP";
        const int PolarSliceRedTurns = 3;

        [UnityTest]
        public IEnumerator PlayerInput_ThirdChapterPolarSliceReportsSideStep()
        {
            Assert.IsTrue(_tacticalPolicy, PolicyOverride + "=tactical");
            Assert.AreEqual("1", Environment.GetEnvironmentVariable("PC3D_NATURAL_ROGUE_SHOT_FIRST"));
            bool require = Environment.GetEnvironmentVariable(RequirePolarSideStep) == "1";
            Assert.IsTrue(!require || Environment.GetEnvironmentVariable("PC3D_NATURAL_ROGUE_SIDE_STEP") == "1",
                "严验侧移应先启用侧移对照");

            _seed = PolarR88Seed; // R187 uses the same 70232 seed as the independent R88 fixture.
            UnityEngine.Random.InitState(_seed);
            yield return EnterModeAndSeed();
            var run = PreparePolarThirdChapterFixture();
            int polar = run.RouteDoors.Single(d => !d.IsWorkshop && d.NodeType == NodeType.Normal && d.MapNumber == 6).MapNumber;
            UnityEngine.Object.FindObjectOfType<LevelSelectController>().Refresh();
            yield return null;
            ClickRow("Route" + polar); // Real LevelSelect route row, not a forced scene or map override.
            yield return Wait(() => !run.HasPendingRoute, "没有通过实际路线门进入第 3 章整备");
            Assert.AreEqual((3, 1, polar, NodeType.Normal),
                (run.CurrentChapter, run.CurrentLevel, run.CurrentMapNumber, run.CurrentNode));

            var trace = new BattleTrace(_seed, run, pass: false);
            yield return PlayFromRealButton(trace, maxRedTurns: PolarSliceRedTurns);
            Assert.IsNotNull(trace.Battle, "3-1 没有真正入战");
            if (require)
                Assert.IsTrue(trace.PolarSideStepShot.HasValue,
                    trace.Report("指定窗口没有出现侧移后同一红棋的真实爆点，不算成功"));
        }

        static RoguelikeRunState PreparePolarThirdChapterFixture()
        {
            // R187 reference: 8 earlier victories are fixtures, including death / revive and
            // the recorded gear. The live run starts only after the actual 3-1 door click.
            var run = RoguelikeRunApi.Run;
            int[] maps = { 1, 11, 9, 7, 8, 5, 1, 11 };
            int[] loot = { 1, 2, 3, 4, 1, 1, 2, 3 };
            int[] fallen = { -1, -1, 3, 3, 2, -1, -1, -1 };
            var spent = new[] { DieKind.D8, DieKind.D10, DieKind.D12 };
            Debug.Log("[PolarSlice/fixture] 70232 前八场 RequestBattle / BeginBattle / FinishBattle(true)，只复刻路线、扣额与构筑，不算实胜");
            for (int i = 0; i < maps.Length; i++)
            {
                Assert.AreEqual((i, maps[i]), (run.CurrentStageIndex, run.CurrentMapNumber));
                Assert.IsTrue(RoguelikeRunApi.RequestBattle(maps[i]));
                var binding = RoguelikeRunApi.BeginBattle(maps[i], run.PieceCount, true, false);
                Assert.NotNull(binding);
                if (i >= 1 && i <= 3)
                {
                    var bag = run.Weapons.Single(w => w.WeaponId == RoguelikeWeaponId.GamblerDice);
                    // Consume exactly the three recorded kinds; no RNG replay or live shots before 3-1.
                    Assert.IsTrue(run.TryPlayDie(bag.InstanceId, 0, spent[i - 1], out _));
                }
                var losers = new bool[run.PieceCount];
                if (fallen[i] >= 0) losers[fallen[i]] = true;
                Assert.IsTrue(RoguelikeRunApi.FinishBattle(binding, true, losers));
                Assert.IsTrue(RoguelikeRunApi.TryClaimAttachment(loot[i], AttachmentId.ArmorShell));
                if (i == 0 || i == 3 || i == 7)
                {
                    Assert.IsTrue(RoguelikeRunApi.TryChooseDoor(run.RouteDoors.Single(d => d.IsWorkshop)));
                    Assert.IsTrue(i == 0 ? RoguelikeRunApi.TryWorkshopDice()
                        : i == 3 ? RoguelikeRunApi.TryWorkshopAnchor(2)
                        : RoguelikeRunApi.TryWorkshopDoubleRoll(
                            run.Weapons.Single(w => w.WeaponId == RoguelikeWeaponId.GamblerDice).InstanceId));
                }
                if (i + 1 < maps.Length)
                    Assert.IsTrue(RoguelikeRunApi.TryChooseDoor(
                        run.RouteDoors.Single(d => !d.IsWorkshop && d.MapNumber == maps[i + 1])));
            }
            Assert.AreEqual(7, run.ReviveQuota);
            CollectionAssert.AreEqual(new[] { 1, 2, 3, 4 }, run.Pieces.Select(p => p.Id));
            CollectionAssert.AreEqual(new[] { 3, 2, 2, 1 },
                run.Pieces.Select(p => p.Attachments.Count(a => a == AttachmentId.ArmorShell)));
            Assert.IsTrue(run.Pieces[1].HasAttachment(AttachmentId.PersonalAnchor));
            var finalBag = run.Weapons.Single(w => w.WeaponId == RoguelikeWeaponId.GamblerDice);
            Assert.AreEqual(4, finalBag.AmmoRemaining);
            Assert.IsTrue(finalBag.CanPair);
            Assert.IsTrue(run.HasPendingRoute);
            Assert.AreEqual((3, 1), (run.RouteTargetChapter, run.RouteTargetLevel));
            return run;
        }
    }
}
