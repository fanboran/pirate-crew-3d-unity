using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace CheckersBrawl.Roguelike.Tests
{
    /// <summary>
    /// 3 章 × 4 关路线门结构、路线推进、整备工坊四选一与相关非法输入。
    /// </summary>
    public class RoguelikeRouteAndWorkshopTests
    {
        [TestCase(NodeType.Normal, 1, false, 0)]
        [TestCase(NodeType.Elite, 1, true, 0)]
        [TestCase(NodeType.Boss, 1, false, 1)]
        [TestCase(NodeType.Boss, 2, false, 2)]
        [TestCase(NodeType.Boss, 3, true, 2)]
        public void CrownContract_OnlyMarkedPiecesChangeTheVictoryCondition(NodeType node, int chapter, bool guard, int crowns)
        {
            var goal = RunObjective.For(node, chapter);
            Assert.AreEqual(guard, goal.GuardFirst);
            Assert.AreEqual(crowns, goal.EnemyCrowns);
            Assert.IsFalse(goal.PlayerStanding(false, false));
            Assert.AreEqual(!guard, goal.PlayerStanding(true, false));
            Assert.IsTrue(goal.PlayerStanding(true, true));
            Assert.AreEqual(crowns == 0, goal.RivalStanding(true, 0));
            Assert.IsTrue(goal.RivalStanding(true, 1));
            Assert.IsFalse(goal.RivalStanding(false, 0));
        }

        [Test]
        public void RouteStructure_IsThreeChaptersByFourLevels_WithBossOnFourth()
        {
            Assert.That(RoguelikeRules.ChapterCount, Is.EqualTo(3));
            Assert.That(RoguelikeRules.LevelsPerChapter, Is.EqualTo(4));
            Assert.That(RoguelikeRules.TotalBattleLevels, Is.EqualTo(12));

            int seenStages = 0;
            for (int chapter = 1; chapter <= 3; chapter++)
            {
                for (int level = 1; level <= 4; level++)
                {
                    Assert.That(RoguelikeRouteRules.IsValidStage(chapter, level), Is.True);
                    Assert.That(RoguelikeRouteRules.IsBossLevel(level), Is.EqualTo(level == 4));

                    int stageIndex = RoguelikeRouteRules.ToStageIndex(chapter, level);
                    Assert.That(stageIndex, Is.EqualTo(seenStages));
                    Assert.That(RoguelikeRouteRules.TryGetStage(stageIndex, out int parsedChapter, out int parsedLevel), Is.True);
                    Assert.That(parsedChapter, Is.EqualTo(chapter));
                    Assert.That(parsedLevel, Is.EqualTo(level));
                    seenStages++;
                }
            }

            Assert.That(seenStages, Is.EqualTo(12));
            Assert.That(RoguelikeRouteRules.IsValidStage(0, 1), Is.False);
            Assert.That(RoguelikeRouteRules.IsValidStage(1, 0), Is.False);
            Assert.That(RoguelikeRouteRules.IsValidStage(1, 5), Is.False);
            Assert.That(RoguelikeRouteRules.IsValidStage(4, 1), Is.False);
            Assert.That(RoguelikeRouteRules.TryGetStage(-1, out _, out _), Is.False);
            Assert.That(RoguelikeRouteRules.TryGetStage(12, out _, out _), Is.False);
            Assert.Throws<ArgumentOutOfRangeException>(() => RoguelikeRouteRules.ToStageIndex(0, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => RoguelikeRouteRules.ToStageIndex(1, 5));
        }

        [Test]
        public void FullRunProgression_TraversesTwelveBattles_ThenCompletesAfterChapterThreeBoss()
        {
            RoguelikeRunState run = new RoguelikeRunState(seed: 12345);

            for (int stage = 0; stage < RoguelikeRules.TotalBattleLevels; stage++)
            {
                Assert.That(run.CurrentStageIndex, Is.EqualTo(stage));
                Assert.That(run.CurrentChapter, Is.EqualTo(stage / 4 + 1));
                Assert.That(run.CurrentLevel, Is.EqualTo(stage % 4 + 1));
                Assert.That(run.IsCurrentBossLevel, Is.EqualTo(stage % 4 == 3));
                Assert.That(run.RunComplete, Is.False);

                run.ResolveVictory(new int[0]);

                if (stage == RoguelikeRules.TotalBattleLevels - 1)
                {
                    Assert.That(run.PrepareNextRoute(), Is.False, "第 3 章第 4 关通关后不再有路线门");
                    Assert.That(run.RunComplete, Is.True);
                    Assert.That(run.RouteDoors.Count, Is.EqualTo(0));
                }
                else
                {
                    Assert.That(run.PrepareNextRoute(), Is.True);
                    Assert.That(run.RouteDoors.Count, Is.InRange(2, 3));
                    Assert.That(run.RouteTargetChapter, Is.EqualTo((stage + 1) / 4 + 1));
                    Assert.That(run.RouteTargetLevel, Is.EqualTo((stage + 1) % 4 + 1));

                    int combatIndex = FirstCombatDoorIndex(run.RouteDoors);
                    Assert.That(combatIndex, Is.GreaterThanOrEqualTo(0), "路线门里必须至少有 1 扇战斗门");

                    RouteDoor door = run.RouteDoors[combatIndex];
                    Assert.That(door.TargetChapter, Is.EqualTo(run.RouteTargetChapter));
                    Assert.That(door.TargetLevel, Is.EqualTo(run.RouteTargetLevel));
                    if (door.TargetLevel == 4)
                        Assert.That(door.NodeType, Is.EqualTo(NodeType.Boss));

                    Assert.That(run.TrySelectDoor(combatIndex), Is.True);
                    Assert.That(run.CurrentChapter, Is.EqualTo(door.TargetChapter));
                    Assert.That(run.CurrentLevel, Is.EqualTo(door.TargetLevel));
                    Assert.That(run.RouteDoors.Count, Is.EqualTo(0));
                }
            }

            Assert.That(run.CurrentChapter, Is.EqualTo(3));
            Assert.That(run.CurrentLevel, Is.EqualTo(4));
            Assert.That(run.RunComplete, Is.True);
        }

        [Test]
        public void Doors_AreTwoOrThree_Deterministic_AndRespectBossAndWorkshopRules()
        {
            var targets = new[]
            {
                new[] { 1, 2 }, new[] { 1, 3 }, new[] { 1, 4 }, new[] { 2, 1 },
            };

            for (int t = 0; t < targets.Length; t++)
            {
                int chapter = targets[t][0];
                int level = targets[t][1];
                for (int seed = 0; seed < 16; seed++)
                {
                    IReadOnlyList<RouteDoor> first =
                        RoguelikeRouteRules.BuildDoors(chapter, level, seed, allowWorkshop: true);
                    IReadOnlyList<RouteDoor> second =
                        RoguelikeRouteRules.BuildDoors(chapter, level, seed, allowWorkshop: true);

                    Assert.That(first.Count, Is.InRange(2, 3));
                    Assert.That(second.Count, Is.EqualTo(first.Count), "同种子门数必须确定");

                    var rewards = new HashSet<RewardType>();
                    int workshopCount = 0;
                    int combatCount = 0;
                    for (int i = 0; i < first.Count; i++)
                    {
                        RouteDoor a = first[i];
                        RouteDoor b = second[i];
                        Assert.That(b.NodeType, Is.EqualTo(a.NodeType));
                        Assert.That(b.MapNumber, Is.EqualTo(a.MapNumber));
                        Assert.That(b.RewardType, Is.EqualTo(a.RewardType));
                        Assert.That(a.TargetChapter, Is.EqualTo(chapter));
                        Assert.That(a.TargetLevel, Is.EqualTo(level));
                        Assert.That(a.MapNumber, Is.Zero, "纯规则推演不自行编造关卡号");
                        Assert.That(rewards.Add(a.RewardType), Is.True, "同组路线门奖励类型不重复");

                        if (a.IsWorkshop)
                            workshopCount++;
                        if (a.NodeType == NodeType.Normal || a.NodeType == NodeType.Elite)
                            combatCount++;

                        if (level == 4)
                            Assert.That(a.NodeType, Is.EqualTo(NodeType.Boss));
                        else
                            Assert.That(a.NodeType, Is.Not.EqualTo(NodeType.Boss));
                    }

                    if (level == 4)
                    {
                        Assert.That(combatCount, Is.EqualTo(0));
                    }
                    else
                    {
                        Assert.That(combatCount, Is.GreaterThanOrEqualTo(1));
                        Assert.That(workshopCount, Is.EqualTo(1), "允许工坊时非 Boss 关恰有 1 扇工坊门");

                        IReadOnlyList<RouteDoor> noWorkshop =
                            RoguelikeRouteRules.BuildDoors(chapter, level, seed, allowWorkshop: false);
                        Assert.That(noWorkshop.Count, Is.InRange(2, 3));
                        for (int i = 0; i < noWorkshop.Count; i++)
                        {
                            Assert.That(noWorkshop[i].IsWorkshop, Is.False);
                            Assert.That(
                                noWorkshop[i].NodeType == NodeType.Normal || noWorkshop[i].NodeType == NodeType.Elite,
                                Is.True);
                        }
                    }
                }
            }

            Assert.Throws<ArgumentOutOfRangeException>(() => RoguelikeRouteRules.BuildDoors(1, 5, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => RoguelikeRouteRules.BuildDoors(0, 1, 0));
        }

        [Test]
        public void SelectingWorkshopDoor_EntersPendingWithoutAdvancing_ThenReturnsToCombatDoors()
        {
            RoguelikeRunState run = new RoguelikeRunState(seed: 7);
            Assert.That(run.TrySelectDoor(0), Is.False, "未准备路线门时不能选门");

            Assert.That(run.PrepareNextRoute(), Is.True);
            Assert.That(run.TrySelectDoor(-1), Is.False);
            Assert.That(run.TrySelectDoor(99), Is.False);

            int workshopIndex = IndexOfWorkshopDoor(run.RouteDoors);
            Assert.That(workshopIndex, Is.GreaterThanOrEqualTo(0), "非 Boss 目标关应含整备工坊门");

            int stageBefore = run.CurrentStageIndex;
            Assert.That(run.TrySelectDoor(workshopIndex), Is.True);
            Assert.That(run.WorkshopPending, Is.True);
            Assert.That(run.RouteDoors.Count, Is.EqualTo(0));
            Assert.That(run.CurrentStageIndex, Is.EqualTo(stageBefore), "整备工坊是非战斗节点，不推进战斗关号");
            Assert.That(run.CurrentChapter, Is.EqualTo(1));
            Assert.That(run.CurrentLevel, Is.EqualTo(1));

            WorkshopResult result = run.ApplyWorkshopOption(WorkshopOption.ReinforceSquad);
            Assert.That(result.Success, Is.True);
            Assert.That(run.WorkshopPending, Is.False);
            Assert.That(run.PieceCount, Is.EqualTo(5));
            Assert.That(run.RouteDoors.Count, Is.InRange(2, 3));
            for (int i = 0; i < run.RouteDoors.Count; i++)
            {
                Assert.That(run.RouteDoors[i].IsWorkshop, Is.False, "工坊结业后只重发战斗门");
                Assert.That(run.RouteDoors[i].TargetChapter, Is.EqualTo(1));
                Assert.That(run.RouteDoors[i].TargetLevel, Is.EqualTo(2));
            }

            Assert.That(run.TrySelectDoor(0), Is.True);
            Assert.That(run.WorkshopPending, Is.False);
            Assert.That(run.CurrentChapter, Is.EqualTo(1));
            Assert.That(run.CurrentLevel, Is.EqualTo(2));
            Assert.That(run.RouteDoors.Count, Is.EqualTo(0));
        }

        [Test]
        public void Workshop_FailedOption_KeepsWorkshopPending_ThenValidOptionFinishes()
        {
            RoguelikeRunState run = new RoguelikeRunState(seed: 7);
            Assert.That(run.PrepareNextRoute(), Is.True);
            int workshopIndex = IndexOfWorkshopDoor(run.RouteDoors);
            Assert.That(run.TrySelectDoor(workshopIndex), Is.True);
            Assert.That(run.WorkshopPending, Is.True);

            WorkshopResult failed = run.ApplyWorkshopOption(
                WorkshopOption.OpenWeldedFrame, WorkshopRequest.OpenFrame(99999));
            Assert.That(failed.Success, Is.False);
            Assert.That(failed.Error, Is.Not.Empty);
            Assert.That(run.WorkshopPending, Is.True, "失败选项不消耗工坊机会");
            Assert.That(run.RouteDoors.Count, Is.EqualTo(0));

            WorkshopResult success = run.ApplyWorkshopOption(WorkshopOption.ReinforceSquad);
            Assert.That(success.Success, Is.True);
            Assert.That(run.WorkshopPending, Is.False);
            Assert.That(run.RouteDoors.Count, Is.InRange(2, 3));
        }

        [Test]
        public void Workshop_OpenWeldedFrame_UnlocksOnlyWeldedLockedFrame()
        {
            RoguelikeRunState run = new RoguelikeRunState();
            RemoveAllFrames(run);
            Assert.That(run.TryAddFrame(BreakFrameId.PerpetualCore, 0, out int coreId), Is.True);
            Assert.That(run.TryAddFrame(BreakFrameId.SplitFrame, 0, out int splitId), Is.True);
            Assert.That(run.TryAddFrame(BreakFrameId.ArmsAirdrop, 0, out int airId), Is.True);

            WorkshopResult result = run.ApplyWorkshopOption(
                WorkshopOption.OpenWeldedFrame, WorkshopRequest.OpenFrame(coreId));
            Assert.That(result.Success, Is.True);
            Assert.That(result.Option, Is.EqualTo(WorkshopOption.OpenWeldedFrame));
            Assert.That(run.TryGetFrame(coreId, out FrameState core), Is.True);
            Assert.That(core.IsWelded, Is.False);
            Assert.That(run.TrySlideFrame(coreId, 1), Is.True);

            Assert.That(run.ApplyWorkshopOption(
                WorkshopOption.OpenWeldedFrame, WorkshopRequest.OpenFrame(coreId)).Success, Is.False,
                "已撬开的框不能重复撬");
            Assert.That(run.ApplyWorkshopOption(
                WorkshopOption.OpenWeldedFrame, WorkshopRequest.OpenFrame(splitId)).Success, Is.False,
                "非焊死框不需要撬");
            Assert.That(run.ApplyWorkshopOption(
                WorkshopOption.OpenWeldedFrame, WorkshopRequest.OpenFrame(airId)).Success, Is.False);
            Assert.That(run.ApplyWorkshopOption(
                WorkshopOption.OpenWeldedFrame, WorkshopRequest.OpenFrame(99999)).Success, Is.False);
        }

        [Test]
        public void Workshop_FreeBuildBranch_UnlocksValidBranch_AndRejectsInvalidRequests()
        {
            RoguelikeRunState run = new RoguelikeRunState();
            int cherryId = run.Weapons[0].InstanceId;
            Assert.That(run.TryAddWeapon(RoguelikeWeaponId.Molotov, out int molotovId), Is.True);

            WorkshopResult ok = run.ApplyWorkshopOption(
                WorkshopOption.FreeBuildBranch, WorkshopRequest.UnlockBranch(cherryId, "cherry_tri_split"));
            Assert.That(ok.Success, Is.True);
            Assert.That(run.HasUnlockedBranch(cherryId, "cherry_tri_split"), Is.True);

            Assert.That(run.ApplyWorkshopOption(
                WorkshopOption.FreeBuildBranch, WorkshopRequest.UnlockBranch(molotovId, "molotov_skyfire")).Success,
                Is.True);
            Assert.That(run.HasUnlockedBranch(molotovId, "molotov_skyfire"), Is.True);

            Assert.That(run.ApplyWorkshopOption(
                WorkshopOption.FreeBuildBranch, WorkshopRequest.UnlockBranch(cherryId, "cherry_tri_split")).Success,
                Is.False, "已解锁分支不能重复进化");
            Assert.That(run.ApplyWorkshopOption(
                WorkshopOption.FreeBuildBranch, WorkshopRequest.UnlockBranch(cherryId, "missing_branch")).Success,
                Is.False);
            Assert.That(run.ApplyWorkshopOption(
                WorkshopOption.FreeBuildBranch, WorkshopRequest.UnlockBranch(cherryId, null)).Success,
                Is.False);
            Assert.That(run.ApplyWorkshopOption(
                WorkshopOption.FreeBuildBranch, WorkshopRequest.UnlockBranch(99999, "cherry_tri_split")).Success,
                Is.False);
        }

        [Test]
        public void Workshop_ReviveAndResupply_AddsQuotaAndOnlyResuppliesTotalWeapons()
        {
            RoguelikeRunState run = new RoguelikeRunState(seed: 0, initialReviveQuota: 2, initialPieceCount: 4);
            Assert.That(run.TryAddWeapon(RoguelikeWeaponId.BatteryPanel, out int batteryId), Is.True);
            Assert.That(run.TryAddWeapon(RoguelikeWeaponId.TidalWave, out int waveId), Is.True);
            Assert.That(run.TryAddWeapon(RoguelikeWeaponId.Molotov, out int molotovId), Is.True);
            int cherryId = run.Weapons[0].InstanceId;

            Assert.That(run.TryFireWeapon(batteryId, 2), Is.True);
            Assert.That(run.TryFireWeapon(batteryId, 2), Is.True);
            Assert.That(run.TryFireWeapon(waveId, 2), Is.True);
            Assert.That(run.TryFireWeapon(molotovId, 2), Is.True);

            WorkshopResult result = run.ApplyWorkshopOption(WorkshopOption.ReviveAndResupply);

            Assert.That(result.Success, Is.True);
            Assert.That(result.ResuppliedWeaponCount, Is.EqualTo(2));
            Assert.That(result.ReviveQuotaAfter, Is.EqualTo(5));
            Assert.That(run.ReviveQuota, Is.EqualTo(5));
            Assert.That(run.TryGetWeapon(batteryId, out WeaponInstanceState battery), Is.True);
            Assert.That(battery.AmmoRemaining, Is.EqualTo(8), "总数限量 +2：6 + 2");
            Assert.That(run.TryGetWeapon(waveId, out WeaponInstanceState wave), Is.True);
            Assert.That(wave.AmmoRemaining, Is.EqualTo(3), "总数限量 +2：1 + 2");
            Assert.That(run.TryGetWeapon(molotovId, out WeaponInstanceState molotov), Is.True);
            Assert.That(molotov.AmmoRemaining, Is.EqualTo(1), "每关限量武器不参与工坊补给");
            Assert.That(run.TryGetWeapon(cherryId, out WeaponInstanceState cherry), Is.True);
            Assert.That(cherry.AmmoRemaining, Is.EqualTo(-1));
        }

        [Test]
        public void Workshop_ReinforceSquad_AddsOnePieceUntilSixThenFails()
        {
            RoguelikeRunState run = new RoguelikeRunState();
            Assert.That(run.PieceCount, Is.EqualTo(4));

            WorkshopResult first = run.ApplyWorkshopOption(WorkshopOption.ReinforceSquad);
            Assert.That(first.Success, Is.True);
            Assert.That(first.AddedPieceId, Is.GreaterThan(0));
            Assert.That(run.PieceCount, Is.EqualTo(5));

            WorkshopResult second = run.ApplyWorkshopOption(WorkshopOption.ReinforceSquad);
            Assert.That(second.Success, Is.True);
            Assert.That(run.PieceCount, Is.EqualTo(6));

            WorkshopResult third = run.ApplyWorkshopOption(WorkshopOption.ReinforceSquad);
            Assert.That(third.Success, Is.False);
            Assert.That(third.AddedPieceId, Is.EqualTo(0));
            Assert.That(third.Error, Is.Not.Empty);
            Assert.That(run.PieceCount, Is.EqualTo(6));
        }

        [Test]
        public void Workshop_InvalidOption_ReturnsFailureWithoutSideEffects()
        {
            RoguelikeRunState run = new RoguelikeRunState(seed: 0, initialReviveQuota: 4, initialPieceCount: 4);
            int pieceCount = run.PieceCount;

            WorkshopResult invalidOption = run.ApplyWorkshopOption((WorkshopOption)99);
            Assert.That(invalidOption.Success, Is.False);
            Assert.That(invalidOption.Error, Is.Not.Empty);
            Assert.That(run.ReviveQuota, Is.EqualTo(4));
            Assert.That(run.PieceCount, Is.EqualTo(pieceCount));

            WorkshopResult defaultRequest = run.ApplyWorkshopOption(WorkshopOption.FreeBuildBranch);
            Assert.That(defaultRequest.Success, Is.False);
            Assert.That(defaultRequest.ReviveQuotaAfter, Is.EqualTo(4));
        }

        static int FirstCombatDoorIndex(IReadOnlyList<RouteDoor> doors)
        {
            for (int i = 0; i < doors.Count; i++)
            {
                if (!doors[i].IsWorkshop)
                    return i;
            }

            return -1;
        }

        static int IndexOfWorkshopDoor(IReadOnlyList<RouteDoor> doors)
        {
            for (int i = 0; i < doors.Count; i++)
            {
                if (doors[i].IsWorkshop)
                    return i;
            }

            return -1;
        }

        static void RemoveAllFrames(RoguelikeRunState run)
        {
            while (run.FrameCount > 0)
                Assert.That(run.TryRemoveFrame(run.Frames[run.FrameCount - 1].InstanceId), Is.True);
        }
    }
}
