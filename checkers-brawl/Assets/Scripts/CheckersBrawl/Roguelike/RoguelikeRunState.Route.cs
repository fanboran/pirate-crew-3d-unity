using System;
using System.Collections.Generic;

namespace CheckersBrawl.Roguelike
{
    /// <summary>
    /// <see cref="RoguelikeRunState"/> 的闯关路线与整备工坊部分。
    ///
    /// 【路线状态机】
    ///   CurrentChapter / CurrentLevel 表示「当前正在打/即将打的战斗关」（1 基，1..3 章 × 1..4 关）。
    ///   战胜当前关后调用 <see cref="PrepareNextRoute"/>：
    ///     · 若刚打完第 3 章第 4 关 → RunComplete = true，不再生成路线门；
    ///     · 否则锁定下一战斗关坐标并生成 2~3 扇路线门（含整备工坊门）。
    ///   选择战斗门 → 推进到该门目标关；选择工坊门 → 进入整备工坊（非战斗，不推进战斗关号），
    ///   工坊选项成功后为同一目标关重发生成战斗门（不再出现工坊门）。
    /// </summary>
    public sealed partial class RoguelikeRunState
    {
        readonly List<RouteDoor> _routeDoors = new List<RouteDoor>(RoguelikeRules.MaxRouteDoors);
        int _routeTargetChapter;
        int _routeTargetLevel;
        bool _routePrepared;
        int _workshopChapter;
        readonly List<int> _mapRotation = new List<int>();
        int _unvisitedCount;
        (int Left, int Right) _promised;

        /// <summary>冒险实战使用的关卡资产号，独立于章内进度；未绑定关卡清单时为 0。</summary>
        public int CurrentMapNumber { get; private set; }

        /// <summary>已锁定的本场规则；整备不会改写它。</summary>
        public NodeType CurrentNode { get; private set; } = NodeType.Normal;

        internal void BindMaps(IReadOnlyList<int> numbers)
        {
            if (numbers == null) return;
            if (numbers.Count == 0)
                throw new ArgumentException("闯关需要可容纳小队的战场", nameof(numbers));
            foreach (int number in numbers)
            {
                if (number <= 0 || _mapRotation.Contains(number))
                    throw new ArgumentException("战场号必须为不重复的正数", nameof(numbers));
                _mapRotation.Add(number);
            }
            _unvisitedCount = _mapRotation.Count;
            VisitMap(_mapRotation[0]);
        }

        void VisitMap(int mapNumber)
        {
            if (mapNumber == 0) return;
            _unvisitedCount = MoveToBack(_mapRotation, _unvisitedCount, mapNumber);
            CurrentMapNumber = mapNumber;
        }

        static int MoveToBack(List<int> rotation, int unvisited, int mapNumber)
        {
            int index = rotation.IndexOf(mapNumber);
            if (index < 0) throw new InvalidOperationException("目标不属于本局战场");
            rotation.RemoveAt(index);
            rotation.Add(mapNumber);
            return index < unvisited ? unvisited - 1 : unvisited;
        }

        (int Left, int Right) AfterVictory(int mapNumber, int nextSeed)
        {
            var rotation = new List<int>(_mapRotation);
            int unvisited = MoveToBack(rotation, _unvisitedCount, mapNumber);
            return RoguelikeRouteRules.PickMaps(nextSeed, rotation, unvisited);
        }

        void OfferDoors()
        {
            int seed = RoguelikeRouteRules.DoorSeed(Seed, _routeTargetChapter, _routeTargetLevel);
            var maps = _promised.Left > 0 ? _promised :
                RoguelikeRouteRules.PickMaps(seed, _mapRotation, _unvisitedCount);
            var doors = RoguelikeRouteRules.MakeDoors(_routeTargetChapter, _routeTargetLevel,
                _workshopChapter != _routeTargetChapter, maps);
            int next = RoguelikeRouteRules.ToStageIndex(_routeTargetChapter, _routeTargetLevel) + 1;
            if (_mapRotation.Count >= 3 && RoguelikeRouteRules.TryGetStage(next, out int chapter, out int level))
            {
                // 仅推演地图队列；不推进本局、不掷骰、不重排工坊前已有的两扇门。
                int nextSeed = RoguelikeRouteRules.DoorSeed(Seed, chapter, level);
                var left = AfterVictory(maps.Left, nextSeed);
                var right = AfterVictory(maps.Right, nextSeed);
                if (left == right || left == (right.Right, right.Left))
                {
                    // 两路抽中同一对未见地图时，冒险走右门可在下一战多一次回访左门战场的机会。
                    right = (right.Left, maps.Left);
                }
                doors[0].Following = left;
                doors[1].Following = right;
            }
            _routeDoors.Clear();
            _routeDoors.AddRange(doors);
        }

        /// <summary>当前章节（1..3）。</summary>
        public int CurrentChapter { get; private set; }

        /// <summary>当前章节内关号（1..4，4 为章末 Boss）。</summary>
        public int CurrentLevel { get; private set; }

        /// <summary>当前总关序（0..11）。</summary>
        public int CurrentStageIndex =>
            (CurrentChapter - 1) * RoguelikeRules.LevelsPerChapter + (CurrentLevel - 1);

        /// <summary>当前战斗关是否为章末 Boss 关。</summary>
        public bool IsCurrentBossLevel => CurrentLevel == RoguelikeRules.BossLevelWithinChapter;

        public RewardType? CurrentReward { get; private set; }

        public bool HasDiceUpgradeTarget
        {
            get
            {
                foreach (var bag in Weapons)
                    if (bag.WeaponId == RoguelikeWeaponId.GamblerDice &&
                        (!bag.HasBranch(RoguelikeCatalog.DoubleRollBranch) ||
                         !bag.HasBranch(RoguelikeCatalog.LoadedDiceBranch))) return true;
                return false;
            }
        }

        /// <summary>当前待选的路线门（无则空列表）。</summary>
        public IReadOnlyList<RouteDoor> RouteDoors => _routeDoors;

        /// <summary>是否处于整备工坊待选状态（非战斗节点，选完一个选项后结束）。</summary>
        public bool WorkshopPending { get; private set; }

        /// <summary>路线门锁定的目标章节（无则 0）。</summary>
        public int RouteTargetChapter => _routeTargetChapter;

        /// <summary>路线门锁定的目标关号（无则 0）。</summary>
        public int RouteTargetLevel => _routeTargetLevel;

        /// <summary>是否已有准备好的待选路线门。</summary>
        public bool HasPendingRoute => _routePrepared && _routeDoors.Count > 0;

        void InitializeRouteState()
        {
            CurrentChapter = 1;
            CurrentLevel = 1;
            _routeTargetChapter = 0;
            _routeTargetLevel = 0;
            _routePrepared = false;
            WorkshopPending = false;
            RunComplete = false;
            RunFailed = false;
            _routeDoors.Clear();
        }

        void ClearRouteStateOnRunEnd()
        {
            _routeDoors.Clear();
            _routePrepared = false;
            WorkshopPending = false;
        }

        /// <summary>
        /// 战胜当前关后生成下一关的路线门。若当前已是最终关（第 3 章第 4 关），
        /// 标记 <see cref="RunComplete"/> 并返回 false。
        /// </summary>
        public bool PrepareNextRoute()
        {
            if (RunComplete || RunFailed)
                return false;

            _routeDoors.Clear();
            WorkshopPending = false;
            _routePrepared = false;

            if (CurrentChapter == RoguelikeRules.ChapterCount
                && CurrentLevel == RoguelikeRules.LevelsPerChapter)
            {
                RunComplete = true;
                return false;
            }

            int nextChapter = CurrentChapter;
            int nextLevel = CurrentLevel + 1;
            if (nextLevel > RoguelikeRules.LevelsPerChapter)
            {
                nextChapter++;
                nextLevel = 1;
            }

            _routeTargetChapter = nextChapter;
            _routeTargetLevel = nextLevel;
            _routePrepared = true;

            OfferDoors();
            return true;
        }

        /// <summary>
        /// 选择一扇路线门。战斗门推进 <see cref="CurrentChapter"/> / <see cref="CurrentLevel"/>
        /// 并清空路线门；工坊门进入 <see cref="WorkshopPending"/>（不推进战斗关号）并等待工坊选项收尾。
        /// </summary>
        public bool TrySelectDoor(int doorIndex)
        {
            if (!_routePrepared || !RoguelikeRules.IsValidSlot(doorIndex, _routeDoors.Count))
                return false;

            RouteDoor door = _routeDoors[doorIndex];
            _routeDoors.Clear();

            if (door.IsWorkshop)
            {
                WorkshopPending = true;
                return true;
            }

            _promised = door.Following;
            VisitMap(door.MapNumber);
            CurrentNode = door.NodeType;
            CurrentReward = door.RewardType;
            CurrentChapter = door.TargetChapter;
            CurrentLevel = door.TargetLevel;
            _routePrepared = false;
            WorkshopPending = false;
            return true;
        }

        /// <summary>
        /// 执行一次整备工坊服务。
        ///
        ///   · OpenWeldedFrame：撬开指定焊死框（request.FrameInstanceId）；
        ///   · FreeBuildBranch：免费解锁指定武器分支（request.WeaponInstanceId + request.BranchId）；
        ///   · ReviveAndResupply：复活额度 +3，全部总数限量武器 +2 发；
        ///   · ReinforceSquad：小队 +1 棋子（达到上限 6 时失败）。
        ///   · NewDiceSet：缺少骰组时，组装全新的共享骰组。
        ///
        /// 若当前处于由工坊门进入的待选状态，成功后自动清标记并为同一目标关重发战斗路线门。
        /// 【提案/待定】选项②沿用「任意分支免费解锁且无前置分支要求」，与武器构筑树解锁 API 一致。
        /// </summary>
        public WorkshopResult ApplyWorkshopOption(WorkshopOption option, WorkshopRequest request = default)
        {
            if (!Enum.IsDefined(typeof(WorkshopOption), option))
            {
                return new WorkshopResult(
                    false, option, "未知工坊选项", 0, 0, ReviveQuota);
            }

            WorkshopResult result;
            switch (option)
            {
                case WorkshopOption.OpenWeldedFrame:
                {
                    if (!UnlockWeldedFrame(request.FrameInstanceId))
                    {
                        result = new WorkshopResult(
                            false, option, "指定的框不是未解锁的焊死框", 0, 0, ReviveQuota);
                        break;
                    }

                    result = new WorkshopResult(true, option, string.Empty, 0, 0, ReviveQuota);
                    break;
                }

                case WorkshopOption.FreeBuildBranch:
                {
                    if (string.IsNullOrEmpty(request.BranchId)
                        || !TryUnlockBranch(request.WeaponInstanceId, request.BranchId))
                    {
                        result = new WorkshopResult(
                            false, option, "武器不存在、分支无效或已解锁", 0, 0, ReviveQuota);
                        break;
                    }

                    result = new WorkshopResult(true, option, string.Empty, 0, 0, ReviveQuota);
                    break;
                }

                case WorkshopOption.NewDiceSet:
                {
                    if (!WorkshopPending || _weapons.Exists(w => w.WeaponId == RoguelikeWeaponId.GamblerDice)
                        || !TryAddWeapon(RoguelikeWeaponId.GamblerDice, out _))
                        return new WorkshopResult(false, option, "只能在工坊中给没有骰组的小队组装", 0, 0, ReviveQuota);
                    result = new WorkshopResult(true, option, string.Empty, 0, 0, ReviveQuota);
                    break;
                }

                case WorkshopOption.ReviveAndResupply:
                {
                    ReviveQuota += RoguelikeRules.WorkshopReviveQuotaBonus;
                    int resupplied = 0;
                    for (int i = 0; i < _weapons.Count; i++)
                    {
                        WeaponInstanceState weapon = _weapons[i];
                        if (weapon.TryResupply(RoguelikeRules.WorkshopTotalAmmoBonus))
                            resupplied++;
                    }

                    result = new WorkshopResult(true, option, string.Empty, 0, resupplied, ReviveQuota);
                    break;
                }

                case WorkshopOption.ReinforceSquad:
                {
                    if (!TryAddPiece(out int addedPieceId))
                    {
                        result = new WorkshopResult(
                            false, option, "小队已达上限 6 人", 0, 0, ReviveQuota);
                        break;
                    }

                    result = new WorkshopResult(true, option, string.Empty, addedPieceId, 0, ReviveQuota);
                    break;
                }

                default:
                    result = new WorkshopResult(false, option, "未知工坊选项", 0, 0, ReviveQuota);
                    break;
            }

            if (result.Success && WorkshopPending)
                FinishWorkshopVisit();

            return result;
        }

        /// <summary>安装占一次工坊服务和一个挂件位。未成功安装时保留本次工坊及原发门。</summary>
        internal bool InstallWorkshopAnchor(int pieceId, AttachmentId? replace)
        {
            if (!WorkshopPending || !TryGetPiece(pieceId, out var piece)
                || piece.HasAttachment(AttachmentId.PersonalAnchor)
                || !TryAttachItem(pieceId, AttachmentId.PersonalAnchor, replace))
                return false;
            FinishWorkshopVisit();
            return true;
        }

        void FinishWorkshopVisit()
        {
            WorkshopPending = false;

            if (!_routePrepared)
                return;

            _workshopChapter = _routeTargetChapter;
            OfferDoors();
        }
    }
}
