using System;
using System.Collections.Generic;

namespace CheckersBrawl.Roguelike
{
    /// <summary>
    /// 战后路线门选项：指明下一关的强度、地图主题与奖励类型。
    /// </summary>
    public sealed class RouteDoor
    {
        internal RouteDoor(
            NodeType nodeType,
            int mapNumber,
            RewardType rewardType,
            int targetChapter,
            int targetLevel)
        {
            NodeType = nodeType;
            MapNumber = mapNumber;
            RewardType = rewardType;
            TargetChapter = targetChapter;
            TargetLevel = targetLevel;
        }

        /// <summary>节点强度/类型。</summary>
        public NodeType NodeType { get; }

        /// <summary>正式关卡号。工坊与未绑定关卡表的纯规则推演为 0。</summary>
        public int MapNumber { get; }

        /// <summary>打赢这扇门后可选的两张图，依次对应左门和右门；终战、工坊及未绑定地图时均为零。</summary>
        public (int Left, int Right) Following { get; internal set; }

        /// <summary>奖励类型。</summary>
        public RewardType RewardType { get; }

        /// <summary>通往的章节（1..3）。</summary>
        public int TargetChapter { get; }

        /// <summary>通往的章节内关号（1..4）。</summary>
        public int TargetLevel { get; }

        /// <summary>是否整备工坊（非战斗节点）。</summary>
        public bool IsWorkshop => NodeType == NodeType.Workshop;
    }

    /// <summary>
    /// 3 章 × 4 关路线门结构规则与确定性生成（纯 C#，不依赖 UnityEngine）。
    /// </summary>
    public static class RoguelikeRouteRules
    {
        /// <summary>章节与关号是否在 3 × 4 范围内（1 基）。</summary>
        public static bool IsValidStage(int chapter, int level)
        {
            return chapter >= 1 && chapter <= RoguelikeRules.ChapterCount
                   && level >= 1 && level <= RoguelikeRules.LevelsPerChapter;
        }

        /// <summary>把 (章, 关) 转成 0 基总关序（0..11）。</summary>
        public static int ToStageIndex(int chapter, int level)
        {
            if (!IsValidStage(chapter, level))
                throw new ArgumentOutOfRangeException(nameof(chapter), chapter + "/" + level, "章节或关号越界");

            return (chapter - 1) * RoguelikeRules.LevelsPerChapter + (level - 1);
        }

        /// <summary>把 0 基总关序转回 (章, 关)。</summary>
        public static bool TryGetStage(int stageIndex, out int chapter, out int level)
        {
            if (stageIndex < 0 || stageIndex >= RoguelikeRules.TotalBattleLevels)
            {
                chapter = 0;
                level = 0;
                return false;
            }

            chapter = stageIndex / RoguelikeRules.LevelsPerChapter + 1;
            level = stageIndex % RoguelikeRules.LevelsPerChapter + 1;
            return true;
        }

        /// <summary>章节内第 4 关是否为章末 Boss。</summary>
        public static bool IsBossLevel(int level)
        {
            return level == RoguelikeRules.BossLevelWithinChapter;
        }

        /// <summary>由局种子与目标关卡推导路线门生成种子（确定性）。</summary>
        public static int DoorSeed(int runSeed, int chapter, int level)
        {
            unchecked
            {
                int hash = runSeed;
                hash = hash * 397 ^ chapter;
                hash = hash * 397 ^ level;
                hash = hash * 397 ^ 0x2F6E2B1;
                return hash;
            }
        }

        /// <summary>
        /// 两条实战路线和可选工坊。工坊不消耗关号，也不洗掉已经看见的战场。
        /// 地图先在本局内按近期使用情况筛选，再由关卡种子打散同优先级的候选。
        /// </summary>
        public static IReadOnlyList<RouteDoor> BuildDoors(
            int targetChapter, int targetLevel, int seed, bool allowWorkshop = true,
            IReadOnlyList<int> mapRotation = null, int unvisitedCount = 0)
        {
            if (!IsValidStage(targetChapter, targetLevel))
                throw new ArgumentOutOfRangeException(nameof(targetChapter), targetChapter + "/" + targetLevel, "目标关卡越界");

            var maps = PickMaps(seed, mapRotation, unvisitedCount);
            return MakeDoors(targetChapter, targetLevel, allowWorkshop, maps);
        }

        internal static (int Left, int Right) PickMaps(
            int seed, IReadOnlyList<int> mapRotation, int unvisitedCount)
        {
            int first = 0, second = 0;
            if (mapRotation != null && mapRotation.Count != 0)
            {
                var rng = new Random(seed);
                // 队尾是本场。新图不足两张时，从最久没去的战场补足。
                int count = Math.Min(mapRotation.Count, Math.Max(2, unvisitedCount));
                int a = rng.Next(count);
                int b = count == 1 ? a : (a + 1 + rng.Next(count - 1)) % count;
                first = mapRotation[a];
                second = mapRotation[b];
            }

            return (first, second);
        }

        internal static List<RouteDoor> MakeDoors(int targetChapter, int targetLevel, bool allowWorkshop,
            (int Left, int Right) maps)
        {
            bool boss = IsBossLevel(targetLevel);
            var doors = new List<RouteDoor>(RoguelikeRules.MaxRouteDoors)
            {
                new RouteDoor(boss ? NodeType.Boss : NodeType.Normal,
                    maps.Left, RewardType.BreakFrameOrAttachment, targetChapter, targetLevel),
                new RouteDoor(boss ? NodeType.Boss : NodeType.Elite,
                    maps.Right, RewardType.BuildTreeUpgrade, targetChapter, targetLevel)
            };
            if (!boss && allowWorkshop)
                doors.Add(new RouteDoor(NodeType.Workshop, 0, RewardType.ReinforceOrSpare, targetChapter, targetLevel));
            return doors;
        }
    }
}
