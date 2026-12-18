using System.Collections.Generic;
using CheckersBrawl.Core;

namespace CheckersBrawl.Roguelike
{
    /// <summary>
    /// 肉鸽模块的静态公共门面，供战斗层 / UI 层直接消费；状态全部为纯 C# 静态持有，
    /// 跨场景存活且可在无头验证台断言。
    ///
    /// 【生命周期】进入播放时由唯一入口 <c>Core/GameEntryPoint</c> 调用
    /// <see cref="ResetStatics"/> 清空静态残留；<see cref="Run"/> / <see cref="Unlocks"/>
    /// 为懒初始化，未显式开局时访问 <see cref="Run"/> 会创建一局默认状态。
    ///
    /// 【持久化】正式对局在结算后通过 <see cref="RoguelikeUnlockStore"/> 合并写入解锁进度。
    /// </summary>
    public static class RoguelikeRunApi
    {
        /// <summary>默认开局种子。</summary>
        public const int DefaultSeed = 0;

        static RoguelikeRunState _run;
        static RoguelikeUnlockState _unlocks;
        static int _requestedLevel;
        static IReadOnlyList<int> _requestedPieces;
        static bool _preview;
        public static bool HasUnsavedUnlocks { get; internal set; }
        static IReadOnlyList<int> _activePieceIds;
        static DieChoice _choice;

        public static BattleResolution LastBattle { get; private set; }

        static bool CanEnterBattle => _run != null && !_run.RunComplete && !_run.HasPendingLoot
            && !_run.HasPendingRoute && !_run.WorkshopPending && _run.PieceCount > 0;

        static IReadOnlyList<int> CapturePieces()
        {
            var ids = new int[_run.PieceCount];
            for (int i = 0; i < ids.Length; i++)
                ids[i] = _run.Pieces[i].Id;
            return System.Array.AsReadOnly(ids);
        }

        /// <summary>冻结目标关与本局的槽位顺序。换局统一通过 AbandonRun 清理预约。</summary>
        public static bool RequestBattle(int levelNumber)
        {
            if (levelNumber <= 0 || !CanEnterBattle || _activePieceIds != null || BattleRequested)
                return false;
            if (_run.CurrentMapNumber != 0 && levelNumber != _run.CurrentMapNumber)
                return false;
            if (HasPlayerRun) RoguelikeCheckpointStore.Record(_run);
            _requestedLevel = levelNumber;
            _requestedPieces = CapturePieces();
            return true;
        }

        public static bool OpeningAvailable(RunOpening opening) => opening switch
        {
            RunOpening.Standard => true,
            RunOpening.Boots => Unlocks.IsUnlocked(AttachmentId.SpringBoots),
            RunOpening.Dice => Unlocks.IsUnlocked(RoguelikeWeaponId.GamblerDice),
            _ => false
        };

        static RunOpeningUnlocks AvailableSpecialOpenings() =>
            (OpeningAvailable(RunOpening.Boots) ? RunOpeningUnlocks.Boots : RunOpeningUnlocks.None) |
            (OpeningAvailable(RunOpening.Dice) ? RunOpeningUnlocks.Dice : RunOpeningUnlocks.None);

        public static bool CanChangeOpening => Preparing && !_run.OpeningLocked && _run.CurrentStageIndex == 0 && LastBattle == null;

        public static bool TryChangeOpening(RunOpening opening) =>
            CanChangeOpening && OpeningAvailable(opening) && _run.ChangeOpening(opening);

        static bool Preparing => HasPlayerRun && CanEnterBattle && !BattleRequested && _activePieceIds == null;

        public static WeaponInstanceState TradeBag => Preparing && _run.Preparation == null
            ? _run.PreparationBag() : null;

        public static bool TryPrepare(WeaponInstanceState bag, int pieceId, AttachmentId item) =>
            Preparing && _run.Reserve(bag, pieceId, item);

        public static bool TryCancelPreparation(BattlePreparation order) =>
            Preparing && ReferenceEquals(_run.Preparation, order) && _run.CancelPreparation();

        public static bool TrySwapFormation(int from, int to)
        {
            return Preparing && _run.TrySwapPieces(from, to);
        }

        public static bool BattleRequested => _requestedPieces != null;
        internal static bool HasBoundPlayerBattle => HasPlayerRun && _activePieceIds != null && !_run.RunComplete;

        public static void CancelRequest()
        {
            _requestedPieces = null;
            _requestedLevel = 0;
        }

        /// <summary>凭据只可使用一次，进入错误关卡或编成已变时作废。</summary>
        public static IReadOnlyList<int> BeginBattle(int levelNumber, int redCount, bool singlePlayer, bool preview)
        {
            var pieces = _requestedPieces;
            int target = _requestedLevel;
            CancelRequest();
            if (!singlePlayer || redCount <= 0 || redCount > RoguelikeRules.MaxPieceCount
                || _activePieceIds != null)
                return null;

            if (pieces == null)
            {
                if (!preview || (_run != null && !_preview))
                    return null;
                _preview = true;
                _run = new RoguelikeRunState(DefaultSeed, RoguelikeRules.InitialReviveQuota, redCount);
                pieces = CapturePieces();
            }
            else
            {
                if (target != levelNumber || !CanEnterBattle || redCount != pieces.Count || redCount != _run.PieceCount)
                    return null;
                for (int i = 0; i < redCount; i++)
                    if (_run.Pieces[i].Id != pieces[i])
                        return null;
            }

            if (!_run.PayForBattle()) return null;
            LastBattle = null;
            _run.OpeningLocked = true;
            _activePieceIds = pieces;
            return _activePieceIds;
        }

        static void EndBinding()
        {
            _activePieceIds = null;
            _choice = null;
        }

        static bool IsBoundSlot(IReadOnlyList<int> binding, int slot)
        {
            return HasPlayerRun && binding != null && ReferenceEquals(binding, _activePieceIds)
                && slot >= 0 && slot < binding.Count && slot < _run.PieceCount
                && binding[slot] == _run.Pieces[slot].Id;
        }

        static bool AccessibleSet(WeaponInstanceState bag, int pieceId) =>
            bag.WeaponId == RoguelikeWeaponId.GamblerDice && (bag.OwnerPieceId == 0 || bag.OwnerPieceId == pieceId);

        public static void CollectDiceSets(IReadOnlyList<int> binding, int slot, List<WeaponInstanceState> sets)
        {
            sets.Clear();
            if (!IsBoundSlot(binding, slot)) return;
            for (int i = 0; i < _run.Weapons.Count; i++)
            {
                var bag = _run.Weapons[i];
                if (AccessibleSet(bag, binding[slot])) sets.Add(bag);
            }
        }

        static int AvailableDice(IReadOnlyList<int> binding, int slot, DieKind kind, out WeaponInstanceState preferred, int instanceId = 0)
        {
            preferred = null;
            if (!IsBoundSlot(binding, slot)) return 0;
            int total = 0;
            for (int i = 0; i < _run.Weapons.Count; i++)
            {
                var bag = _run.Weapons[i];
                if (instanceId != 0 && bag.InstanceId != instanceId) continue;
                if (!AccessibleSet(bag, binding[slot])) continue;
                int count = bag.DiceCount(kind);
                if (count == 0) continue;
                if (preferred == null || (!preferred.CanPair && bag.CanPair)) preferred = bag;
                total += count;
            }
            return total;
        }

        public static int DiceCount(IReadOnlyList<int> binding, int slot, DieKind kind)
            => AvailableDice(binding, slot, kind, out _);

        /// <summary>指定的骰组必须持有该骰。未指定时优先连掷，同级按获得顺序选取。</summary>
        public static bool TrySelectDie(IReadOnlyList<int> binding, int slot, DieKind kind, out DieChoice choice, int instanceId = 0)
        {
            choice = null;
            if (AvailableDice(binding, slot, kind, out var bag, instanceId) == 0) return false;
            choice = new DieChoice(bag.InstanceId, slot, kind, bag.CanPair);
            _choice = choice;
            return true;
        }

        public static int PartnerCount(IReadOnlyList<int> binding, DieChoice choice, DieKind kind)
        {
            if (choice == null || !choice.NeedsPartner || !ReferenceEquals(choice, _choice)
                || !IsBoundSlot(binding, choice.Slot) || !_run.TryGetWeapon(choice.InstanceId, out var bag)
                || !bag.CanPair || bag.DiceCount(choice.Kind) == 0) return 0;
            return bag.PartnerCount(choice.Kind, kind);
        }

        public static bool TryPairDie(IReadOnlyList<int> binding, DieChoice first, DieKind kind, out DieChoice pair)
        {
            pair = null;
            if (PartnerCount(binding, first, kind) == 0) return false;
            pair = new DieChoice(first.InstanceId, first.Slot, first.Kind, true, kind);
            _choice = pair;
            return true;
        }

        public static void CancelDie(DieChoice choice)
        {
            if (ReferenceEquals(choice, _choice)) _choice = null;
        }

        public static bool TryConfirmDie(IReadOnlyList<int> binding, DieChoice choice, out DieRoll roll)
        {
            roll = default;
            if (choice == null || choice.NeedsPartner || !ReferenceEquals(choice, _choice) || !IsBoundSlot(binding, choice.Slot))
                return false;
            _choice = null;
            return _run.TryRoll(choice, out roll);
        }

        public static void AbortBattle(IReadOnlyList<int> binding)
        {
            if (ReferenceEquals(binding, _activePieceIds))
                EndBinding();
        }

        /// <summary>阵亡标志顺序与开战时的红队一致。先收回凭据再结算，防止重复扣额。</summary>
        public static bool FinishBattle(IReadOnlyList<int> binding, bool won, IReadOnlyList<bool> fallen)
        {
            if (binding == null || !ReferenceEquals(binding, _activePieceIds)
                || fallen == null || fallen.Count != binding.Count)
                return false;

            EndBinding();
            if (!won)
            {
                LastBattle = _run.ResolveDefeat();
                if (!_preview) RoguelikeCheckpointStore.ClearCompleted(_run);
                return true;
            }

            var ids = new List<int>();
            for (int i = 0; i < fallen.Count; i++)
                if (fallen[i])
                    ids.Add(binding[i]);

            LastBattle = _run.ResolveVictory(ids);
            _run.PrepareNextRoute();
            if (_run.RunComplete)
                _run.ClearPendingLoot();
            if (_preview)
                return true;

            // 用实际开局可用性作差，兼容老档已拥有物品但尚无对应里程碑。
            var before = AvailableSpecialOpenings();
            if (_run.CurrentStageIndex == 0)
                TryRecordMilestone(RoguelikeMilestone.ClearFirstLevel, out _);
            if (LastBattle.ReviveQuotaSpent > 0)
                TryRecordMilestone(RoguelikeMilestone.FirstReviveSpent, out _);
            if (_run.IsCurrentBossLevel)
                TryRecordMilestone(RoguelikeMilestone.DefeatChapterBoss, out _);
            if (_run.RunComplete)
                TryRecordMilestone(RoguelikeMilestone.CompleteRun, out _);
            LastBattle.EarnedOpenings = AvailableSpecialOpenings() & ~before;
            if (_run.RunComplete) RoguelikeCheckpointStore.ClearCompleted(_run);
            return true;
        }

        /// <summary>当前是否有活跃的肉鸽局（<see cref="StartNewRun"/> 后或访问 <see cref="Run"/> 后为真）。</summary>
        public static bool HasActiveRun => _run != null;
        public static bool HasPlayerRun => _run != null && !_preview;

        static bool CanChoose => HasPlayerRun && !_run.RunComplete && LastBattle != null
            && !BattleRequested && _activePieceIds == null;

        public static IReadOnlyList<AttachmentId> LootPool { get; } = System.Array.AsReadOnly(new[]
        {
            AttachmentId.FirstAidKit, AttachmentId.ArmorShell, AttachmentId.SpringBoots
        });

        public static bool HasDiceUpgradeLoot => CanChoose && _run.HasPendingLoot
            && _run.CurrentReward == RewardType.BuildTreeUpgrade && _run.HasDiceUpgradeTarget;

        public static bool TryClaimDiceUpgrade(int id, string branch)
        {
            if (!HasDiceUpgradeLoot ||
                (branch != RoguelikeCatalog.DoubleRollBranch && branch != RoguelikeCatalog.LoadedDiceBranch) ||
                !_run.TryGetWeapon(id, out var bag) || bag.WeaponId != RoguelikeWeaponId.GamblerDice ||
                !_run.TryUnlockBranch(id, branch)) return false;
            EnsurePairUsable(bag, branch);
            _run.ClearPendingLoot();
            return true;
        }

        /// <summary>只可领取池中已解锁的物件，挂载失败时保留本次选择。</summary>
        public static bool TryClaimAttachment(int pieceId, AttachmentId item, AttachmentId? replace = null)
        {
            if (!CanChoose || !_run.HasPendingLoot || HasDiceUpgradeLoot || CanForgeDice || !Unlocks.IsUnlocked(item))
                return false;
            bool offered = false;
            foreach (var candidate in LootPool)
                if (candidate == item) offered = true;
            if (!offered || !_run.TryAttachItem(pieceId, item, replace))
                return false;
            _run.ClearPendingLoot();
            return true;
        }

        public static bool CanClaimDiceSet => CanChoose && _run.HasPendingLoot && !HasDiceUpgradeLoot
            && (Unlocks.IsUnlocked(RoguelikeWeaponId.GamblerDice) || _run.CurrentReward == RewardType.BuildTreeUpgrade);

        // 已经用尽或升满：骰组路线仍然兑现所选进化；普通门仍按解锁池发基础组。
        public static bool CanForgeDice => CanClaimDiceSet && _run.CurrentReward == RewardType.BuildTreeUpgrade;

        public static bool TryForgeDice(string branch)
        {
            if (!CanForgeDice ||
                (branch != RoguelikeCatalog.DoubleRollBranch && branch != RoguelikeCatalog.LoadedDiceBranch)
                || !_run.TryAddWeapon(RoguelikeWeaponId.GamblerDice, out int id)) return false;
            if (!_run.TryUnlockBranch(id, branch))
            {
                _run.TryRemoveWeapon(id);
                return false;
            }
            _run.ClearPendingLoot();
            return true;
        }

        /// <summary>整套归全队，与本次挂件奖励互斥。</summary>
        public static bool TryClaimDiceSet()
        {
            if (CanForgeDice) return TryForgeDice(RoguelikeCatalog.DoubleRollBranch);
            if (!CanClaimDiceSet || !_run.TryAddWeapon(RoguelikeWeaponId.GamblerDice, out _))
                return false;
            _run.ClearPendingLoot();
            return true;
        }

        public static bool TrySkipLoot()
        {
            if (!CanChoose || !_run.HasPendingLoot)
                return false;
            _run.ClearPendingLoot();
            return true;
        }

        public static bool TryChooseDoor(RouteDoor door)
        {
            if (!CanChoose || _run.HasPendingLoot || !_run.HasPendingRoute)
                return false;
            for (int i = 0; i < _run.RouteDoors.Count; i++)
                if (ReferenceEquals(door, _run.RouteDoors[i]))
                {
                    if (!_run.TrySelectDoor(i)) return false;
                    if (_run.CanCheckpoint) RoguelikeCheckpointStore.Record(_run);
                    return true;
                }
            return false;
        }

        public static bool TryWorkshopDoubleRoll(int id) => TryUpgradeDice(id, RoguelikeCatalog.DoubleRollBranch);

        public static bool TryWorkshopLoadedDice(int id) => TryUpgradeDice(id, RoguelikeCatalog.LoadedDiceBranch);

        static bool TryUpgradeDice(int id, string branch)
        {
            if (!CanChoose || _run.HasPendingLoot || !_run.WorkshopPending
                || !_run.TryGetWeapon(id, out var bag) || bag.WeaponId != RoguelikeWeaponId.GamblerDice)
                return false;
            if (!_run.ApplyWorkshopOption(WorkshopOption.FreeBuildBranch,
                WorkshopRequest.UnlockBranch(id, branch)).Success) return false;
            EnsurePairUsable(bag, branch);
            return true;
        }

        static void EnsurePairUsable(WeaponInstanceState bag, string branch)
        {
            if (branch == RoguelikeCatalog.DoubleRollBranch && bag.AmmoRemaining == 1)
                bag.TryResupply(1);
        }

        public static int PersonalAnchorCharges =>
            RoguelikeCatalog.GetAttachment(AttachmentId.PersonalAnchor).AttachedWeaponAmmoCount;

        /// <summary>按已绑定的入战棋号发放既有重锚；每场现时弹药由战斗库存持有。</summary>
        public static int PersonalAnchorGrant(IReadOnlyList<int> binding, int slot) =>
            IsBoundSlot(binding, slot) && _run.TryGetPiece(binding[slot], out var piece)
            && piece.HasAttachment(AttachmentId.PersonalAnchor) ? PersonalAnchorCharges : 0;

        public static bool CanWorkshopAnchor(int pieceId) =>
            CanChoose && !_run.HasPendingLoot && _run.WorkshopPending && Unlocks.IsUnlocked(AttachmentId.PersonalAnchor)
            && _run.TryGetPiece(pieceId, out var piece) && !piece.HasAttachment(AttachmentId.PersonalAnchor);

        public static bool TryWorkshopAnchor(int pieceId, AttachmentId? replace = null) =>
            CanWorkshopAnchor(pieceId) && _run.InstallWorkshopAnchor(pieceId, replace);

        public static bool TryWorkshopDice()
        {
            return CanChoose && !_run.HasPendingLoot && _run.WorkshopPending
                && _run.ApplyWorkshopOption(WorkshopOption.NewDiceSet).Success;
        }

        public static bool TryWorkshopResupply()
        {
            return CanChoose && !_run.HasPendingLoot && _run.WorkshopPending
                && _run.ApplyWorkshopOption(WorkshopOption.ReviveAndResupply).Success;
        }

        /// <summary>当前肉鸽局状态（懒创建默认开局）。</summary>
        public static RoguelikeRunState Run
        {
            get
            {
                if (_run == null)
                    _run = new RoguelikeRunState(DefaultSeed);

                return _run;
            }
        }

        /// <summary>局外解锁进度（懒创建默认解锁池）。</summary>
        public static RoguelikeUnlockState Unlocks
        {
            get
            {
                if (_unlocks == null)
                    _unlocks = RoguelikeUnlockState.CreateDefault();

                return _unlocks;
            }
        }

        /// <summary>开始一局新肉鸽局并替换当前局状态。</summary>
        public static RoguelikeRunState StartNewRun(int seed = DefaultSeed, IReadOnlyList<int> maps = null)
        {
            var next = new RoguelikeRunState(seed);
            next.BindMaps(maps);
            AbandonRun();
            _run = next;
            return _run;
        }

        /// <summary>放弃当前局（清空局内状态，不动局外解锁）。</summary>
        internal static bool TryRestoreCheckpoint(RoguelikeRunState run)
        {
            if (run == null || !run.CanCheckpoint || _activePieceIds != null || BattleRequested)
                return false;
            AbandonRun();
            _run = run;
            RoguelikeCheckpointStore.Reset();
            return true;
        }

        public static void AbandonRun()
        {
            _preview = false;
            CancelRequest();
            EndBinding();
            LastBattle = null;
            _run = null;
        }

        /// <summary>从解码字符串恢复局外解锁进度；解码失败保持原状态并返回 false。</summary>
        public static bool TryLoadUnlocks(string raw)
        {
            if (!RoguelikeUnlockCodec.TryDecode(raw, out RoguelikeUnlockState decoded))
                return false;

            _unlocks = decoded;
            HasUnsavedUnlocks = false;
            return true;
        }

        /// <summary>把当前局外解锁进度编码成可写档字符串。</summary>
        public static string SaveUnlocks()
        {
            return RoguelikeUnlockCodec.Encode(Unlocks);
        }

        /// <summary>记录一个局外里程碑并发放解锁包。</summary>
        public static bool TryRecordMilestone(RoguelikeMilestone milestone, out RoguelikeMilestoneResult result)
        {
            if (!Unlocks.TryRecordMilestone(milestone, out result))
                return false;
            if (!result.AlreadyAchieved)
                HasUnsavedUnlocks = true;
            return true;
        }

        /// <summary>清空全部静态状态（测试隔离 / 重开档）。</summary>
        public static void Reset()
        {
            AbandonRun();
            _unlocks = null;
            RoguelikeCheckpointStore.Reset();
            HasUnsavedUnlocks = false;
        }

        /// <summary>
        /// 关闭 Domain Reload 时静态字段不会自动清空，进入播放前强制重置。
        /// 由唯一入口 <c>Core/GameEntryPoint</c> 调度。
        /// </summary>
        [GameBootstrap(GameBootstrapPhase.ResetStatics, order: 35)]
        internal static void ResetStatics()
        {
            Reset();
        }
    }
}
