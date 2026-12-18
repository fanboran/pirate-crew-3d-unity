using System;
using System.Collections.Generic;

namespace CheckersBrawl.Roguelike
{
    /// <summary>
    /// 一局肉鸽局的纯 C# 状态机：横排棋子、多格覆盖框、三态弹药、复活额度/重骰、
    /// 路线门与整备工坊。不引用 UnityEngine，可在无头验证台直接断言。
    ///
    /// 【核心不变量】
    ///   1. 棋子横排始终是等宽槽位序列（逻辑槽宽恒为 <see cref="RoguelikeRules.SlotWidth"/>），
    ///      开局 4 名、上限 6 名；交换棋子只交换槽位，单体物件挂在棋子对象上随棋子移动。
    ///   2. 多格覆盖框覆盖槽位下标，按当前槽位数取模首尾循环；永久减员后对所有框重算取模落点。
    ///      焊死框不可滑移，但仍可通过交换棋子让棋子进出其覆盖范围。
    ///   3. 每关限量武器余量在 [0, Max]，过关结算回满；无限武器余量恒为 -1；
    ///      总数限量武器归零当场从武器列表移除，不留 0 发空壳。
    ///   4. 复活额度初始 10；每复活一名阵亡棋子扣 1，急救备件优先免扣并销毁；
    ///      额度为 0 且无备件时永久减员，连带销毁该棋子的单体物件与专属武器。
    ///   5. 单次结算重骰上限 1 次，消耗 1 点复活额度。
    ///
    /// 【提案/待定】设计未明确、本层按最贴近原文的可测规则落地的点，见各方法注释。
    /// </summary>
    public sealed partial class RoguelikeRunState
    {
        readonly List<PieceState> _pieces = new List<PieceState>(RoguelikeRules.MaxPieceCount);
        readonly List<FrameState> _frames = new List<FrameState>();
        readonly List<WeaponInstanceState> _weapons = new List<WeaponInstanceState>();

        readonly Random _diceRandom;
        int _nextPieceId = 1;
        int _nextFrameInstanceId = 1;
        int _nextWeaponInstanceId = 1;
        int _nextDiceSetNumber = 1;
        int _lootRerollsUsedThisSettlement;

        /// <summary>创建默认开局状态（4 名棋子、10 点复活额度、樱桃炸弹与初始覆盖框）。</summary>
        public RoguelikeRunState(int seed = 0)
            : this(seed, RoguelikeRules.InitialReviveQuota, RoguelikeRules.InitialPieceCount)
        {
        }

        /// <summary>
        /// 创建指定初始参数的开局状态（供测试与调试构造低额度/少人数边界）。
        /// 初始武器与初始覆盖框始终按默认开局给出。
        /// </summary>
        public RoguelikeRunState(int seed, int initialReviveQuota, int initialPieceCount)
        {
            if (initialReviveQuota < 0)
                throw new ArgumentOutOfRangeException(nameof(initialReviveQuota), initialReviveQuota, "复活额度不能为负");
            if (initialPieceCount < 0 || initialPieceCount > RoguelikeRules.MaxPieceCount)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(initialPieceCount), initialPieceCount, "初始棋子数必须在 0 到上限 6 之间");
            }

            Seed = seed;
            _diceRandom = new Random(seed);
            ReviveQuota = initialReviveQuota;

            for (int i = 0; i < initialPieceCount; i++)
                AddPieceInternal();

            if (!TryAddWeapon(RoguelikeWeaponId.CherryBomb, out _))
                throw new InvalidOperationException("初始保底武器创建失败");

            if (initialPieceCount > 0)
            {
                // 【提案/待定】设计只写「开局带初始覆盖框」，未指定具体框；此处取天眼选点框（2 格、起点槽 0）。
                if (!TryAddFrame(BreakFrameId.SkyEye, 0, out _))
                    throw new InvalidOperationException("初始覆盖框创建失败");
            }

            InitializeRouteState();
        }

        /// <summary>开局随机种子（路线门等规则确定性推导用）。</summary>
        public int Seed { get; }

        public RunOpening Opening { get; private set; }
        public int BootsOwner { get; private set; }
        int _openingSet;
        internal bool OpeningLocked { get; set; }

        // 只撤回上一次出发方案发放的物件，不重新开局，不改变种子或阵容排列。
        internal bool ChangeOpening(RunOpening next)
        {
            if (OpeningLocked || Opening == next || PieceCount == 0) return false;
            int quota = RoguelikeRules.OpeningQuota(next);
            if (quota < 0) return false;
            int boots = next == RunOpening.Boots ? Pieces[0].Id : 0;
            int set = 0;
            if (next == RunOpening.Boots && !TryAttachItem(boots, AttachmentId.SpringBoots)) return false;
            if (next == RunOpening.Dice && !TryAddWeapon(RoguelikeWeaponId.GamblerDice, out set)) return false;
            if (Opening == RunOpening.Boots) TryRemoveAttachment(BootsOwner, AttachmentId.SpringBoots);
            if (Opening == RunOpening.Dice) TryRemoveWeapon(_openingSet);
            CancelPreparation();
            _openingSet = set;
            BootsOwner = boots;
            Opening = next;
            ReviveQuota = quota;
            return true;
        }

        /// <summary>剩余复活额度。</summary>
        public int ReviveQuota { get; private set; }

        /// <summary>当前是否有待选择的战利品（战后结算后置真）。</summary>
        public bool HasPendingLoot { get; private set; }

        /// <summary>整局是否已结束（通关或失败）。</summary>
        public bool RunComplete { get; private set; }

        /// <summary>整局是否以失败结束。</summary>
        public bool RunFailed { get; private set; }

        /// <summary>当前横排棋子数。</summary>
        public int PieceCount => _pieces.Count;

        /// <summary>当前覆盖框实例数。</summary>
        public int FrameCount => _frames.Count;

        /// <summary>当前武器实例数（含共享武器框与专属武器物件）。</summary>
        public int WeaponCount => _weapons.Count;

        /// <summary>横排棋子（只读视图，按槽位顺序）。</summary>
        public IReadOnlyList<PieceState> Pieces => _pieces;

        /// <summary>覆盖框实例（只读视图）。</summary>
        public IReadOnlyList<FrameState> Frames => _frames;

        /// <summary>武器实例（只读视图）。</summary>
        public IReadOnlyList<WeaponInstanceState> Weapons => _weapons;

        /// <summary>新建一局默认状态。</summary>
        public static RoguelikeRunState CreateNewRun(int seed = 0)
        {
            return new RoguelikeRunState(seed);
        }

        // ------------------------------------------------------------------
        // 横排棋子与单体直挂物件
        // ------------------------------------------------------------------

        /// <summary>查找棋子所在槽位；不存在返回 -1。</summary>
        public int FindSlotOfPiece(int pieceId)
        {
            for (int i = 0; i < _pieces.Count; i++)
            {
                if (_pieces[i].Id == pieceId)
                    return i;
            }

            return -1;
        }

        /// <summary>按 id 取棋子。</summary>
        public bool TryGetPiece(int pieceId, out PieceState piece)
        {
            piece = null;
            for (int i = 0; i < _pieces.Count; i++)
            {
                if (_pieces[i].Id == pieceId)
                {
                    piece = _pieces[i];
                    return true;
                }
            }

            return false;
        }

        /// <summary>按槽位取棋子。</summary>
        public bool TryGetPieceAtSlot(int slot, out PieceState piece)
        {
            piece = null;
            if (!RoguelikeRules.IsValidSlot(slot, _pieces.Count))
                return false;

            piece = _pieces[slot];
            return true;
        }

        /// <summary>
        /// 小队增援一名棋子（追加到最右槽位；居中排布是表现层的行居中，不改变逻辑槽序）。
        /// 达到上限 6 返回 false。
        /// 【提案/待定】「人数增减时居中增删槽位」按表现层整行居中处理，逻辑槽位始终保持 0..N-1。
        /// </summary>
        public bool TryAddPiece(out int pieceId)
        {
            pieceId = 0;
            if (_pieces.Count >= RoguelikeRules.MaxPieceCount)
                return false;

            pieceId = AddPieceInternal();
            return true;
        }

        int AddPieceInternal()
        {
            var piece = new PieceState(_nextPieceId++);
            _pieces.Add(piece);
            return piece.Id;
        }

        /// <summary>交换两个槽位的棋子；单体物件随棋子对象移动，覆盖框仍按槽位覆盖。</summary>
        public bool TrySwapPieces(int slotA, int slotB)
        {
            if (!RoguelikeRules.IsValidSlot(slotA, _pieces.Count)
                || !RoguelikeRules.IsValidSlot(slotB, _pieces.Count))
                return false;

            if (slotA == slotB)
                return true;

            PieceState temp = _pieces[slotA];
            _pieces[slotA] = _pieces[slotB];
            _pieces[slotB] = temp;
            return true;
        }

        /// <summary>
        /// 给指定棋子挂载单体物件。每名棋子最多 3 件；贴身重锚会同时创建归属该棋子的
        /// 专属武器实例（每关限量 2 发，随棋子永久减员销毁）。
        /// 弹簧靴每人限一双。满槽时须明确指定要替换的物件。
        /// </summary>
        public bool TryAttachItem(int pieceId, AttachmentId attachmentId, AttachmentId? replace = null)
        {
            if (!RoguelikeCatalog.TryGetAttachment(attachmentId, out AttachmentDefinition definition))
                return false;
            if (!TryGetPiece(pieceId, out PieceState piece))
                return false;
            bool full = piece.Attachments.Count >= RoguelikeRules.MaxAttachmentsPerPiece;
            if (full != replace.HasValue || replace == attachmentId
                || (attachmentId == AttachmentId.SpringBoots && piece.HasAttachment(attachmentId)))
                return false;

            int index = replace.HasValue ? piece.AttachmentsMutable.IndexOf(replace.Value) : piece.Attachments.Count;
            if (index < 0)
                return false;

            // 先完成所有可能失败的校验和创建，避免挂载失败时丢失原物件或其附属状态。
            if (definition.HasAttachedWeapon && !TryAddWeapon(definition.AttachedWeaponId, out _, pieceId))
                return false;
            if (replace.HasValue)
                RemoveAttachmentAt(piece, index);
            piece.AttachmentsMutable.Insert(index, attachmentId);
            return true;
        }

        /// <summary>移除指定棋子的一个单体物件（贴身重锚会连带移除对应专属武器）。</summary>
        public bool TryRemoveAttachment(int pieceId, AttachmentId attachmentId)
        {
            if (!TryGetPiece(pieceId, out PieceState piece))
                return false;

            int index = piece.AttachmentsMutable.IndexOf(attachmentId);
            if (index < 0)
                return false;

            RemoveAttachmentAt(piece, index);
            return true;
        }

        void RemoveAttachmentAt(PieceState piece, int index)
        {
            var definition = RoguelikeCatalog.GetAttachment(piece.Attachments[index]);
            piece.AttachmentsMutable.RemoveAt(index);

            if (definition.HasAttachedWeapon)
            {
                for (int i = 0; i < _weapons.Count; i++)
                {
                    if (_weapons[i].OwnerPieceId == piece.Id && _weapons[i].WeaponId == definition.AttachedWeaponId)
                    {
                        _weapons.RemoveAt(i);
                        break;
                    }
                }
            }
        }

        /// <summary>某槽位棋子的单体物件列表；非法槽位返回空列表。</summary>
        public IReadOnlyList<AttachmentId> GetAttachmentsAtSlot(int slot)
        {
            if (!RoguelikeRules.IsValidSlot(slot, _pieces.Count))
                return Array.Empty<AttachmentId>();

            return _pieces[slot].Attachments;
        }

        /// <summary>聚合某槽位棋子的单体物件常数效果。</summary>
        public bool TryGetAttachmentBonusesAtSlot(int slot, out AttachmentBonuses bonuses)
        {
            bonuses = default;
            if (!RoguelikeRules.IsValidSlot(slot, _pieces.Count))
                return false;

            PieceState piece = _pieces[slot];
            int maxHealthBonus = 0;
            bool reducesKnockback = false;
            int extraJumps = 0;
            bool boostsThrowSpeed = false;
            int damageBonus = 0;
            int mines = 0;
            int freeRevives = 0;

            for (int i = 0; i < piece.AttachmentsMutable.Count; i++)
            {
                AttachmentDefinition definition = RoguelikeCatalog.GetAttachment(piece.AttachmentsMutable[i]);
                maxHealthBonus += definition.MaxHealthBonus;
                if (definition.ReducesKnockback)
                    reducesKnockback = true;
                extraJumps += definition.ExtraJumps;
                if (definition.BoostsThrowSpeed)
                    boostsThrowSpeed = true;
                damageBonus += definition.ThrowAndExplosionDamageBonus;
                mines += definition.ExplosionLeavesMines;
                if (definition.FreeReviveOnce)
                    freeRevives++;
            }

            if (Preparation != null && Preparation.Paid && Preparation.PieceId == piece.Id)
            {
                var effect = RoguelikeCatalog.GetAttachment(Preparation.Item);
                maxHealthBonus += effect.MaxHealthBonus;
                reducesKnockback |= effect.ReducesKnockback;
                extraJumps += effect.ExtraJumps;
            }

            bonuses = new AttachmentBonuses(
                maxHealthBonus,
                reducesKnockback,
                extraJumps,
                boostsThrowSpeed,
                damageBonus,
                mines,
                freeRevives);
            return true;
        }

        // ------------------------------------------------------------------
        // 多格覆盖框
        // ------------------------------------------------------------------

        /// <summary>
        /// 新增一个覆盖框实例。全队框每个定义只允许存在一个实例；
        /// 多格框的起始槽位按当前人数取模归一化。
        /// </summary>
        public bool TryAddFrame(BreakFrameId frameId, int slotStart, out int instanceId)
        {
            instanceId = 0;
            if (!RoguelikeCatalog.TryGetFrame(frameId, out BreakFrameDefinition definition))
                return false;

            if (definition.IsTeamWide)
            {
                for (int i = 0; i < _frames.Count; i++)
                {
                    if (_frames[i].IsTeamWide && _frames[i].DefinitionId == frameId)
                        return false;
                }

                var teamFrame = new FrameState(_nextFrameInstanceId++, frameId, 0, false);
                _frames.Add(teamFrame);
                instanceId = teamFrame.InstanceId;
                return true;
            }

            if (_pieces.Count == 0)
                return false;

            int normalized = RoguelikeRules.Mod(slotStart, _pieces.Count);
            var frame = new FrameState(_nextFrameInstanceId++, frameId, normalized, false);
            _frames.Add(frame);
            instanceId = frame.InstanceId;
            return true;
        }

        /// <summary>移除一个覆盖框实例。</summary>
        public bool TryRemoveFrame(int instanceId)
        {
            for (int i = 0; i < _frames.Count; i++)
            {
                if (_frames[i].InstanceId == instanceId)
                {
                    _frames.RemoveAt(i);
                    return true;
                }
            }

            return false;
        }

        /// <summary>按实例 id 取覆盖框。</summary>
        public bool TryGetFrame(int instanceId, out FrameState frame)
        {
            frame = null;
            for (int i = 0; i < _frames.Count; i++)
            {
                if (_frames[i].InstanceId == instanceId)
                {
                    frame = _frames[i];
                    return true;
                }
            }

            return false;
        }

        /// <summary>取一个覆盖框当前覆盖的槽位（首尾循环去重；全队框返回全部存活槽位）。</summary>
        public IReadOnlyList<int> GetCoveredSlots(int frameInstanceId)
        {
            var result = new List<int>();
            if (!TryGetFrame(frameInstanceId, out FrameState frame))
                return result;

            FillCoveredSlots(frame, result);
            return result;
        }

        /// <summary>某槽位是否被指定覆盖框覆盖。</summary>
        public bool IsSlotCoveredByFrame(int frameInstanceId, int slot)
        {
            if (!TryGetFrame(frameInstanceId, out FrameState frame))
                return false;

            return IsSlotCoveredByFrameInternal(frame, slot);
        }

        void FillCoveredSlots(FrameState frame, List<int> result)
        {
            int count = _pieces.Count;
            if (count <= 0)
                return;

            if (frame.IsTeamWide)
            {
                for (int i = 0; i < count; i++)
                    result.Add(i);
                return;
            }

            int width = frame.Definition.SlotWidth;
            if (width <= 0)
                return;

            int start = RoguelikeRules.Mod(frame.SlotStart, count);
            for (int offset = 0; offset < width; offset++)
            {
                int slot = RoguelikeRules.Mod(start + offset, count);
                if (!result.Contains(slot))
                    result.Add(slot);
            }
        }

        bool IsSlotCoveredByFrameInternal(FrameState frame, int slot)
        {
            int count = _pieces.Count;
            if (count <= 0 || !RoguelikeRules.IsValidSlot(slot, count))
                return false;

            if (frame.IsTeamWide)
                return true;

            int width = frame.Definition.SlotWidth;
            if (width <= 0)
                return false;

            int start = RoguelikeRules.Mod(frame.SlotStart, count);
            for (int offset = 0; offset < width; offset++)
            {
                if (RoguelikeRules.Mod(start + offset, count) == slot)
                    return true;
            }

            return false;
        }

        /// <summary>
        /// 循环滑动一个非焊死、非全队的覆盖框；delta 正数向右、负数向左，
        /// 跨最右端无缝回绕到最左端。焊死框 / 全队框 / 非法 id 返回 false。
        /// </summary>
        public bool TrySlideFrame(int frameInstanceId, int deltaSlots)
        {
            if (!TryGetFrame(frameInstanceId, out FrameState frame))
                return false;
            if (frame.IsTeamWide || frame.IsWelded)
                return false;
            if (_pieces.Count == 0)
                return false;

            frame.SlotStart = RoguelikeRules.Mod(frame.SlotStart + deltaSlots, _pieces.Count);
            return true;
        }

        /// <summary>解除焊死框的锁头（工坊选项①）；仅对定义焊死且尚未解锁的框成功。</summary>
        public bool UnlockWeldedFrame(int frameInstanceId)
        {
            if (!TryGetFrame(frameInstanceId, out FrameState frame))
                return false;
            if (frame.IsTeamWide || !frame.Definition.IsWelded || frame.WeldedUnlocked)
                return false;

            frame.WeldedUnlocked = true;
            return true;
        }

        /// <summary>人数变化后对所有覆盖框重算起始槽位取模（全队框归零）。</summary>
        void NormalizeFrameStarts()
        {
            int count = _pieces.Count;
            for (int i = 0; i < _frames.Count; i++)
            {
                FrameState frame = _frames[i];
                if (frame.IsTeamWide)
                    frame.SlotStart = 0;
                else
                    frame.SlotStart = count <= 0 ? 0 : RoguelikeRules.Mod(frame.SlotStart, count);
            }
        }

        /// <summary>聚合某槽位上全部覆盖框的规则效应。</summary>
        public bool TryGetSlotEffects(int slot, out SlotEffects effects)
        {
            effects = default;
            if (!RoguelikeRules.IsValidSlot(slot, _pieces.Count))
                return false;

            bool forcePointAim = false;
            bool noAmmoConsume = false;
            int extraSplit = 0;
            bool echoDetonation = false;
            int extraBounce = 0;
            bool bounceShockwave = false;
            bool deathExplosion = false;
            int neighborReloadAmount = 0;

            for (int i = 0; i < _frames.Count; i++)
            {
                FrameState frame = _frames[i];
                if (!IsSlotCoveredByFrameInternal(frame, slot))
                    continue;

                BreakFrameDefinition definition = frame.Definition;
                switch (definition.EffectKind)
                {
                    case FrameEffectKind.ForcePointAim:
                        forcePointAim = true;
                        break;
                    case FrameEffectKind.NoAmmoConsume:
                        noAmmoConsume = true;
                        break;
                    case FrameEffectKind.ExtraSplit:
                        extraSplit += definition.Value;
                        break;
                    case FrameEffectKind.EchoDetonation:
                        echoDetonation = true;
                        break;
                    case FrameEffectKind.ExtraBounceWithShockwave:
                        extraBounce += definition.Value;
                        bounceShockwave = true;
                        break;
                    case FrameEffectKind.DeathExplosion:
                        deathExplosion = true;
                        break;
                    case FrameEffectKind.NeighborReload:
                        neighborReloadAmount += definition.Value;
                        break;
                    case FrameEffectKind.AirdropBarrels:
                        // 全队框的投放数由 GetLevelStartBarrelDropCount 单独提供。
                        break;
                }
            }

            effects = new SlotEffects(
                forcePointAim,
                noAmmoConsume,
                extraSplit,
                echoDetonation,
                extraBounce,
                bounceShockwave,
                deathExplosion,
                neighborReloadAmount);
            return true;
        }

        /// <summary>聚合某槽位覆盖框效应；非法槽位抛异常。</summary>
        public SlotEffects GetSlotEffects(int slot)
        {
            if (!TryGetSlotEffects(slot, out SlotEffects effects))
                throw new ArgumentOutOfRangeException(nameof(slot), slot, "槽位越界");

            return effects;
        }

        /// <summary>全队军火空投框每关开局投放的常驻炸药桶总数。</summary>
        public int GetLevelStartBarrelDropCount()
        {
            int total = 0;
            for (int i = 0; i < _frames.Count; i++)
            {
                FrameState frame = _frames[i];
                if (frame.IsTeamWide && frame.Definition.EffectKind == FrameEffectKind.AirdropBarrels)
                    total += frame.Definition.Value;
            }

            return total;
        }

        // ------------------------------------------------------------------
        // 武器、构筑树与三态弹药
        // ------------------------------------------------------------------

        /// <summary>
        /// 添加一件武器实例（共享武器框或指定棋子的专属武器物件）。
        /// 初始弹药按武器定义的形态给出。
        /// </summary>
        public bool TryAddWeapon(RoguelikeWeaponId weaponId, out int instanceId, int ownerPieceId = 0)
        {
            instanceId = 0;
            if (!RoguelikeCatalog.TryGetWeapon(weaponId, out _))
                return false;
            if (ownerPieceId != 0 && !TryGetPiece(ownerPieceId, out _))
                return false;

            int setNumber = weaponId == RoguelikeWeaponId.GamblerDice ? _nextDiceSetNumber++ : 0;
            var weapon = new WeaponInstanceState(_nextWeaponInstanceId++, weaponId, ownerPieceId, setNumber);
            _weapons.Add(weapon);
            instanceId = weapon.InstanceId;
            return true;
        }

        /// <summary>移除一件武器实例。</summary>
        public bool TryRemoveWeapon(int instanceId)
        {
            for (int i = 0; i < _weapons.Count; i++)
            {
                if (_weapons[i].InstanceId == instanceId)
                {
                    _weapons.RemoveAt(i);
                    return true;
                }
            }

            return false;
        }

        /// <summary>按实例 id 取武器。</summary>
        public bool TryGetWeapon(int instanceId, out WeaponInstanceState weapon)
        {
            weapon = null;
            for (int i = 0; i < _weapons.Count; i++)
            {
                if (_weapons[i].InstanceId == instanceId)
                {
                    weapon = _weapons[i];
                    return true;
                }
            }

            return false;
        }

        /// <summary>解锁一个武器构筑树分支（免费；每个分支只能解锁一次）。</summary>
        public bool TryUnlockBranch(int weaponInstanceId, string branchId)
        {
            if (!TryGetWeapon(weaponInstanceId, out WeaponInstanceState weapon))
                return false;
            if (!RoguelikeCatalog.TryGetBranch(weapon.WeaponId, branchId, out _))
                return false;
            if (weapon.UnlockedBranchesMutable.Contains(branchId))
                return false;

            weapon.UnlockedBranchesMutable.Add(branchId);
            return true;
        }

        /// <summary>某武器实例是否已解锁指定分支。</summary>
        public bool HasUnlockedBranch(int weaponInstanceId, string branchId)
        {
            return TryGetWeapon(weaponInstanceId, out WeaponInstanceState weapon) && weapon.HasBranch(branchId);
        }

        /// <summary>按解锁顺序汇总某武器实例已生效的构筑树效应。</summary>
        public IReadOnlyList<WeaponBuildEffect> GetActiveBuildEffects(int weaponInstanceId)
        {
            var result = new List<WeaponBuildEffect>();
            if (!TryGetWeapon(weaponInstanceId, out WeaponInstanceState weapon))
                return result;

            for (int i = 0; i < weapon.UnlockedBranches.Count; i++)
            {
                if (!RoguelikeCatalog.TryGetBranch(weapon.WeaponId, weapon.UnlockedBranches[i], out WeaponBuildBranch branch))
                    continue;

                for (int e = 0; e < branch.Effects.Count; e++)
                    result.Add(branch.Effects[e]);
            }

            return result;
        }

        /// <summary>
        /// 计算某武器在指定出手槽位上的有效操作模组：
        /// 先应用已解锁分支的模组质变，再结算天眼选点框（当前模组为抛投时改任意选点）。
        /// </summary>
        public bool TryGetEffectiveModule(int weaponInstanceId, int firingSlot, out WeaponModule module)
        {
            module = default;
            if (!TryGetWeapon(weaponInstanceId, out WeaponInstanceState weapon))
                return false;
            if (!TryGetSlotEffects(firingSlot, out SlotEffects effects))
                return false;

            WeaponDefinition definition = weapon.Definition;
            WeaponModule current = definition.BaseModule;
            for (int i = 0; i < weapon.UnlockedBranches.Count; i++)
            {
                if (!definition.TryGetBranch(weapon.UnlockedBranches[i], out WeaponBuildBranch branch))
                    continue;

                for (int e = 0; e < branch.Effects.Count; e++)
                {
                    WeaponBuildEffect effect = branch.Effects[e];
                    if (effect.Kind == WeaponBuildEffectKind.ChangeModule)
                        current = (WeaponModule)effect.Value;
                }
            }

            if (current == WeaponModule.Throw && effects.ForcesPointAim)
                current = WeaponModule.Point;

            module = current;
            return true;
        }

        /// <summary>计算某武器在指定出手槽位上的有效操作模组；非法 id / 槽位抛异常。</summary>
        public WeaponModule GetEffectiveModule(int weaponInstanceId, int firingSlot)
        {
            if (!TryGetEffectiveModule(weaponInstanceId, firingSlot, out WeaponModule module))
                throw new ArgumentOutOfRangeException(nameof(weaponInstanceId), weaponInstanceId, "武器或出手槽位非法");

            return module;
        }

        /// <summary>
        /// 出手一次并结算三态弹药。
        ///
        /// 规则：
        ///   · 专属武器物件只能由归属棋子在对应槽位使用；
        ///   · 无限弹药不扣减；有限弹药余量为 0 时不可出手；
        ///   · 出手槽位被永动核心覆盖时不扣弹药（总数限量也不会因此销毁）；
        ///   · 总数限量武器扣到 0 的瞬间销毁并从武器列表移除；
        ///   · 出手槽位被邻居装填框覆盖时，为左侧循环相邻棋子名下的每关限量武器 +1 发。
        ///
        /// 【提案/待定】共享武器不归属具体棋子，邻居装填只恢复左侧相邻棋子「名下」的
        /// 每关限量武器（目前即其贴身重锚等专属武器）；若后续把共享武器框改为按棋子持有，
        /// 在此接入即可。
        /// </summary>
        public bool TryFireWeapon(int weaponInstanceId, int firingSlot)
        {
            return TryFireWeapon(weaponInstanceId, firingSlot, out _);
        }

        /// <summary>出手一次并返回结算报告。</summary>
        public bool TryFireWeapon(int weaponInstanceId, int firingSlot, out FireReport report)
        {
            return TrySpendFromSlot(weaponInstanceId, firingSlot, null, out report);
        }

        public bool TryPlayDie(int weaponInstanceId, int firingSlot, DieKind die, out FireReport report)
        {
            return TrySpendFromSlot(weaponInstanceId, firingSlot, die, out report);
        }

        internal bool TryRoll(DieChoice choice, out DieRoll roll)
        {
            roll = default;
            // 最后一颗消耗后整套会移除，结算前冻结本次有效的升级。
            bool loaded = HasUnlockedBranch(choice.InstanceId, RoguelikeCatalog.LoadedDiceBranch);
            if (choice.NeedsPartner || !TrySpendFromSlot(choice.InstanceId, choice.Slot, choice.Kind, out var cost, choice.Second))
                return false;
            roll = new DieRoll(choice, _diceRandom, cost, loaded);
            _diceDraws += choice.Second.HasValue ? 2 : 1;
            return true;
        }

        bool TrySpendFromSlot(int weaponInstanceId, int firingSlot, DieKind? die, out FireReport report, DieKind? second = null)
        {
            report = default;
            if (!TryGetWeapon(weaponInstanceId, out WeaponInstanceState weapon))
                return false;
            if (!RoguelikeRules.IsValidSlot(firingSlot, _pieces.Count))
                return false;

            if (weapon.OwnerPieceId != 0 && _pieces[firingSlot].Id != weapon.OwnerPieceId)
                return false;

            bool infinite = weapon.AmmoKind == AmmoKind.Infinite;
            TryGetSlotEffects(firingSlot, out SlotEffects effects);
            bool freeByRule = effects.NoAmmoConsume;
            if (!weapon.TrySpend(die, freeByRule, second))
                return false;

            bool consumed = !infinite && !freeByRule;
            bool destroyed = weapon.AmmoKind == AmmoKind.Total && weapon.AmmoRemaining == 0;
            if (destroyed) _weapons.Remove(weapon);

            int restored = 0;
            if (effects.NeighborReloadAmount > 0 && _pieces.Count > 0)
            {
                int leftSlot = RoguelikeRules.Mod(firingSlot - 1, _pieces.Count);
                PieceState leftNeighbor = _pieces[leftSlot];
                restored = RestoreOwnedPerBattleAmmo(leftNeighbor.Id, effects.NeighborReloadAmount);
            }

            int remainingAfter = destroyed ? 0 : weapon.AmmoRemaining;
            report = new FireReport(
                true,
                weapon.InstanceId,
                firingSlot,
                consumed,
                freeByRule && !infinite,
                destroyed,
                remainingAfter,
                restored);
            return true;
        }

        /// <summary>补充总数限量武器余量（补给 / 敌人掉落）。非总数限量或非法输入返回 false。</summary>
        public bool TryResupplyTotalAmmo(int weaponInstanceId, int amount)
        {
            return TryGetWeapon(weaponInstanceId, out WeaponInstanceState weapon) && weapon.TryResupply(amount);
        }

        /// <summary>恢复某把每关限量武器的弹药（不超过上限）；返回实际恢复的发数。</summary>
        public int RestorePerBattleAmmo(int weaponInstanceId, int amount)
        {
            return TryGetWeapon(weaponInstanceId, out WeaponInstanceState weapon)
                ? weapon.RestorePerBattle(amount) : 0;
        }

        int RestoreOwnedPerBattleAmmo(int ownerPieceId, int amount)
        {
            if (amount <= 0)
                return 0;

            int total = 0;
            for (int i = 0; i < _weapons.Count; i++)
            {
                WeaponInstanceState weapon = _weapons[i];
                if (weapon.OwnerPieceId == ownerPieceId)
                    total += weapon.RestorePerBattle(amount);
            }

            return total;
        }

        // ------------------------------------------------------------------
        // 战后结算、复活额度与战利品重骰
        // ------------------------------------------------------------------

        /// <summary>是否可以重骰当前战利品（需在战利品选择阶段、本次未用过、且额度足够）。</summary>
        public bool CanRerollLoot =>
            HasPendingLoot
            && _lootRerollsUsedThisSettlement < RoguelikeRules.MaxRerollsPerSettlement
            && ReviveQuota >= RoguelikeRules.RerollQuotaCost;

        /// <summary>
        /// 花费 1 点复活额度重骰战利品（单次结算限 1 次）。
        /// </summary>
        public bool TryRerollLoot()
        {
            if (!CanRerollLoot)
                return false;

            ReviveQuota -= RoguelikeRules.RerollQuotaCost;
            _lootRerollsUsedThisSettlement++;
            return true;
        }

        /// <summary>结束当前战利品选择（清待选标记；下次胜利结算重新开放重骰）。</summary>
        public void ClearPendingLoot()
        {
            HasPendingLoot = false;
        }

        /// <summary>
        /// 胜利结算：处理阵亡棋子复活/永久减员、回满每关限量弹药、开启战利品重骰。
        ///
        /// 复活的判定顺序（按横排从左到右，保证确定性）：
        ///   ① 有急救备件 → 消耗 1 个备件，免费复活，不扣额度；
        ///   ② 否则复活额度 &gt; 0 → 扣 1 点额度复活；
        ///   ③ 否则永久减员 → 移除棋子、销毁其全部单体物件与专属武器、重算覆盖框落点。
        /// 未知 / 重复的棋子 id 被忽略（不重复扣额度）。存活的 HP 回满由战斗层负责（本层不持血量）。
        /// </summary>
        public BattleResolution ResolveVictory(IReadOnlyList<int> fallenPieceIds)
        {
            Preparation = null;
            var fallenSet = new HashSet<int>();
            if (fallenPieceIds != null)
            {
                for (int i = 0; i < fallenPieceIds.Count; i++)
                {
                    if (fallenPieceIds[i] > 0)
                        fallenSet.Add(fallenPieceIds[i]);
                }
            }

            var resolution = new BattleResolution();
            var permanentDeaths = new HashSet<int>();
            PieceState[] snapshot = _pieces.ToArray();

            for (int i = 0; i < snapshot.Length; i++)
            {
                PieceState piece = snapshot[i];
                if (!fallenSet.Contains(piece.Id))
                    continue;

                int kitIndex = piece.AttachmentsMutable.IndexOf(AttachmentId.FirstAidKit);
                if (kitIndex >= 0)
                {
                    piece.AttachmentsMutable.RemoveAt(kitIndex);
                    resolution.FirstAidKitUsedMutable.Add(piece.Id);
                    resolution.RevivedMutable.Add(piece.Id);
                }
                else if (ReviveQuota > 0)
                {
                    ReviveQuota--;
                    resolution.ReviveQuotaSpent++;
                    resolution.RevivedMutable.Add(piece.Id);
                }
                else
                {
                    permanentDeaths.Add(piece.Id);
                    resolution.PermanentDeathsMutable.Add(piece.Id);
                }
            }

            if (permanentDeaths.Count > 0)
            {
                for (int i = _pieces.Count - 1; i >= 0; i--)
                {
                    if (permanentDeaths.Contains(_pieces[i].Id))
                        _pieces.RemoveAt(i);
                }

                for (int i = 0; i < _weapons.Count; i++)
                {
                    int owner = _weapons[i].OwnerPieceId;
                    if (owner != 0 && permanentDeaths.Contains(owner))
                        resolution.DestroyedWeaponsMutable.Add(_weapons[i].InstanceId);
                }

                for (int i = _weapons.Count - 1; i >= 0; i--)
                {
                    int owner = _weapons[i].OwnerPieceId;
                    if (owner != 0 && permanentDeaths.Contains(owner))
                        _weapons.RemoveAt(i);
                }

                NormalizeFrameStarts();
            }

            for (int i = 0; i < _weapons.Count; i++)
            {
                WeaponInstanceState weapon = _weapons[i];
                if (weapon.AmmoKind == AmmoKind.PerBattle)
                    weapon.RestorePerBattle(weapon.MaxAmmo);
            }

            HasPendingLoot = true;
            _lootRerollsUsedThisSettlement = 0;
            resolution.ReviveQuotaAfter = ReviveQuota;
            return resolution;
        }

        /// <summary>战败结算：标记整局失败并结束，清空待选路线门与待选战利品。</summary>
        public BattleResolution ResolveDefeat()
        {
            Preparation = null;
            RunFailed = true;
            RunComplete = true;
            HasPendingLoot = false;
            ClearRouteStateOnRunEnd();
            var resolution = new BattleResolution { ReviveQuotaAfter = ReviveQuota };
            return resolution;
        }
    }
}
