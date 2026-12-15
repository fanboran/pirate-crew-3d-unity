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
            MapTheme theme,
            RewardType rewardType,
            int targetChapter,
            int targetLevel)
        {
            NodeType = nodeType;
            Theme = theme;
            RewardType = rewardType;
            TargetChapter = targetChapter;
            TargetLevel = targetLevel;
        }

        /// <summary>节点强度/类型。</summary>
        public NodeType NodeType { get; }

        /// <summary>地图主题。</summary>
        public MapTheme Theme { get; }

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
        static readonly NodeType[] NormalNodeSequence = { NodeType.Normal };

        static readonly RewardType[] AllRewards =
        {
            RewardType.NewWeaponFrame,
            RewardType.BreakFrameOrAttachment,
            RewardType.BuildTreeUpgrade,
            RewardType.ReinforceOrSpare,
        };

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

        /// <summary>
        /// 关卡地图主题：4 套主题按 12 关总序轮转。
        /// 【提案/待定】设计只给了 4 套主题与 3 章×4 关结构，未指定每关对应哪套主题；
        /// 此处按总关序轮转，表现层可替换为固定关卡表而不影响本规则结构的可测性。
        /// </summary>
        public static MapTheme ThemeForStage(int chapter, int level)
        {
            int stageIndex = ToStageIndex(chapter, level);
            return (MapTheme)(stageIndex % 4);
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
        /// 为指定目标关卡生成 2~3 扇路线门（同种子结果确定）。
        ///
        /// 规则：
        ///   · 目标是章末 Boss 关（关号 4）时，所有门类型为 <see cref="NodeType.Boss"/>（奖励类型仍可选）；
        ///   · 目标是普通关时至少保证 1 扇战斗门（普通/精英）；allowWorkshop 为真时额外挂 1 扇
        ///     整备工坊门（非战斗，不推进战斗关号，由状态机在工坊结业后重发战斗门）；
        ///   · 门的主题取目标关卡主题，奖励类型在 4 类中无重复抽取。
        /// 【提案/待定】Boss 关仍保持 2~3 扇门（仅奖励类型不同）；工坊门在允许时固定出现 1 扇。
        /// </summary>
        public static IReadOnlyList<RouteDoor> BuildDoors(
            int targetChapter, int targetLevel, int seed, bool allowWorkshop = true)
        {
            if (!IsValidStage(targetChapter, targetLevel))
                throw new ArgumentOutOfRangeException(nameof(targetChapter), targetChapter + "/" + targetLevel, "目标关卡越界");

            var rng = new Random(seed);
            int count = RoguelikeRules.MinRouteDoors
                        + rng.Next(RoguelikeRules.MaxRouteDoors - RoguelikeRules.MinRouteDoors + 1);

            var nodes = new List<NodeType>(count);
            bool bossTarget = IsBossLevel(targetLevel);
            if (bossTarget)
            {
                for (int i = 0; i < count; i++)
                    nodes.Add(NodeType.Boss);
            }
            else
            {
                nodes.Add(NormalNodeSequence[0]);
                if (count >= 3)
                    nodes.Add(NodeType.Elite);
                if (allowWorkshop)
                    nodes.Add(NodeType.Workshop);

                while (nodes.Count < count)
                    nodes.Add(rng.Next(2) == 0 ? NodeType.Normal : NodeType.Elite);
            }

            Shuffle(nodes, rng);

            var rewards = new List<RewardType>(AllRewards.Length);
            rewards.AddRange(AllRewards);
            Shuffle(rewards, rng);

            MapTheme theme = ThemeForStage(targetChapter, targetLevel);
            var doors = new List<RouteDoor>(count);
            for (int i = 0; i < count; i++)
            {
                doors.Add(new RouteDoor(
                    nodes[i],
                    theme,
                    rewards[i % rewards.Count],
                    targetChapter,
                    targetLevel));
            }

            return doors;
        }

        static void Shuffle<T>(List<T> list, Random rng)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                T temp = list[i];
                list[i] = list[j];
                list[j] = temp;
            }
        }
    }
}
