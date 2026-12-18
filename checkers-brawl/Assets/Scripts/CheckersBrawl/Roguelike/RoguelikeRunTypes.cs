using System.Collections.Generic;

namespace CheckersBrawl.Roguelike
{
    /// <summary>
    /// 横排上的一名棋子。单体物件挂在棋子对象本身上，因此交换槽位时物件随棋子走，
    /// 永久减员时随棋子对象一起销毁。
    /// </summary>
    public sealed class PieceState
    {
        readonly List<AttachmentId> _attachments = new List<AttachmentId>(RoguelikeRules.MaxAttachmentsPerPiece);

        internal PieceState(int id)
        {
            Id = id;
        }

        /// <summary>棋子在本局内的稳定 id（从 1 递增，不复用）。</summary>
        public int Id { get; }

        /// <summary>已挂载的单体物件（最多 <see cref="RoguelikeRules.MaxAttachmentsPerPiece"/> 件）。</summary>
        public IReadOnlyList<AttachmentId> Attachments => _attachments;

        internal List<AttachmentId> AttachmentsMutable => _attachments;

        /// <summary>是否携带指定单体物件。</summary>
        public bool HasAttachment(AttachmentId attachmentId)
        {
            return _attachments.Contains(attachmentId);
        }
    }

    /// <summary>
    /// 挂在横排轨道上的一个覆盖框实例。
    ///
    /// 【覆盖规则】全队框覆盖所有存活槽位；多格框从 <see cref="SlotStart"/> 起按
    /// 槽位数取模首尾循环覆盖 <c>Definition.SlotWidth</c> 格。焊死状态是「定义焊死
    /// 且尚未被工坊解锁」。
    /// </summary>
    public sealed class FrameState
    {
        internal FrameState(int instanceId, BreakFrameId definitionId, int slotStart, bool weldedUnlocked)
        {
            InstanceId = instanceId;
            DefinitionId = definitionId;
            SlotStart = slotStart;
            WeldedUnlocked = weldedUnlocked;
        }

        /// <summary>框实例稳定 id。</summary>
        public int InstanceId { get; }

        /// <summary>破规框定义 id。</summary>
        public BreakFrameId DefinitionId { get; }

        /// <summary>定义查询。</summary>
        public BreakFrameDefinition Definition => RoguelikeCatalog.GetFrame(DefinitionId);

        /// <summary>首格所在槽位（按当前棋子数取模维护；全队框恒为 0）。</summary>
        public int SlotStart { get; internal set; }

        /// <summary>焊死框是否已被工坊选项①撬开。</summary>
        public bool WeldedUnlocked { get; internal set; }

        /// <summary>当前是否仍焊死（不可滑移）。</summary>
        public bool IsWelded => !Definition.IsTeamWide && Definition.IsWelded && !WeldedUnlocked;

        /// <summary>是否全队共享通栏框。</summary>
        public bool IsTeamWide => Definition.IsTeamWide;
    }

    /// <summary>骰盒内的排列顺序。百分骰作为一对领取和消耗。</summary>
    public enum DieKind { D4, D6, D8, D10, D12, D20, Percentile }

    /// <summary>一次选骰凭据。持有它不会预扣库存。</summary>
    public sealed class DieChoice
    {
        internal DieChoice(int instanceId, int slot, DieKind kind, bool pair, DieKind? second = null)
        {
            InstanceId = instanceId;
            Slot = slot;
            Kind = kind;
            NeedsPartner = pair && !second.HasValue;
            Second = second;
        }

        public int InstanceId { get; }
        public int Slot { get; }
        public DieKind Kind { get; }
        public bool NeedsPartner { get; }
        public DieKind? Second { get; }
    }

    public readonly struct DieRoll
    {
        internal DieRoll(DieChoice choice, System.Random random, FireReport cost, bool loaded)
        {
            First = DieFace.Roll(choice.Kind, random, loaded);
            Second = choice.Second.HasValue ? DieFace.Roll(choice.Second.Value, random, loaded) : (DieFace?)null;
            Cost = cost;
        }

        public DieFace First { get; }
        public DieFace? Second { get; }
        public FireReport Cost { get; }
    }

    public readonly struct DieFace
    {
        static readonly int[] Faces = { 4, 6, 8, 10, 12, 20, 100 };

        internal static DieFace Roll(DieKind kind, System.Random random, bool loaded) =>
            Resolve(kind, random.Next(1, Faces[(int)kind] + 1), loaded);

        public static DieFace Resolve(DieKind kind, int value, bool loaded)
        {
            if ((uint)kind >= Faces.Length) throw new System.ArgumentOutOfRangeException(nameof(kind));
            if (value < 1 || value > Faces[(int)kind]) throw new System.ArgumentOutOfRangeException(nameof(value));
            return new DieFace(kind, value, loaded);
        }

        DieFace(DieKind kind, int value, bool loaded)
        {
            Kind = kind;
            Sides = Faces[(int)kind];
            Value = value;
            IsDud = !loaded && value == 1;
            GrantsBonus = loaded && value * 4 > Sides * 3;
        }

        public DieKind Kind { get; }
        public int Sides { get; }
        public int Value { get; }
        public bool IsMaximum => Value > 0 && Value == Sides;
        public bool IsDud { get; }
        public bool GrantsBonus { get; }
        public int Score => IsDud ? 0 : IsMaximum ? Value * 2 : Value;
    }


    /// <summary>
    /// 一件局内武器实例（共享武器框或棋子专属武器物件）及其弹药与已解锁构筑分支。
    ///
    /// 【弹药不变量】
    ///   · <see cref="AmmoKind.Infinite"/>：<see cref="AmmoRemaining"/> 恒为 -1；
    ///   · <see cref="AmmoKind.PerBattle"/>：余量在 [0, MaxAmmo]，过关结算回满；
    ///   · <see cref="AmmoKind.Total"/>：余量归零的瞬间武器实例从状态中销毁，绝不保留 0 发空壳。
    /// </summary>
    public sealed class WeaponInstanceState
    {
        readonly List<string> _unlockedBranches = new List<string>(2);

        /// <summary>本局领取顺序。已耗尽的骰组编号不复用。</summary>
        public int DiceSetNumber { get; }

        internal WeaponInstanceState(int instanceId, RoguelikeWeaponId weaponId, int ownerPieceId, int setNumber)
        {
            InstanceId = instanceId;
            WeaponId = weaponId;
            DiceSetNumber = setNumber;
            OwnerPieceId = ownerPieceId;
            if (weaponId == RoguelikeWeaponId.GamblerDice)
            {
                _dice = new int[(int)DieKind.Percentile + 1];
                RefillDice(MaxAmmo);
            }
            else
                _remaining = IsInfinite ? -1 : MaxAmmo;
        }

        /// <summary>武器实例稳定 id。</summary>
        public int InstanceId { get; }

        /// <summary>武器定义 id。</summary>
        public RoguelikeWeaponId WeaponId { get; }

        /// <summary>定义查询。</summary>
        public WeaponDefinition Definition => RoguelikeCatalog.GetWeapon(WeaponId);

        /// <summary>弹药形态。</summary>
        public AmmoKind AmmoKind => Definition.AmmoKind;

        /// <summary>有限弹药上限（无限弹药为 0）。</summary>
        public int MaxAmmo => Definition.AmmoCount;

        /// <summary>当前剩余（无限弹药为 -1）。</summary>
        public int AmmoRemaining
        {
            get
            {
                if (_dice == null) return _remaining;
                int total = 0;
                foreach (int count in _dice) total += count;
                return total;
            }
        }

        readonly int[] _dice;
        int _remaining;

        public int DiceCount(DieKind kind)
        {
            int index = (int)kind;
            return _dice != null && index >= 0 && index < _dice.Length ? _dice[index] : 0;
        }

        public bool CanPair => WeaponId == RoguelikeWeaponId.GamblerDice
            && HasBranch(RoguelikeCatalog.DoubleRollBranch) && AmmoRemaining >= 2;

        internal bool RestoreCheckpointAmmo(int remaining, int[] dice)
        {
            if (_dice != null)
            {
                if (dice == null || dice.Length != _dice.Length || remaining <= 0) return false;
                long sum = 0;
                foreach (int count in dice)
                {
                    if (count < 0) return false;
                    sum += count;
                }
                if (sum != remaining) return false;
                System.Array.Copy(dice, _dice, _dice.Length);
                return true;
            }

            if (dice != null || (IsInfinite ? remaining != -1 :
                AmmoKind == AmmoKind.Total ? remaining <= 0 : remaining < 0 || remaining > MaxAmmo))
                return false;
            _remaining = remaining;
            return true;
        }

        internal int PartnerCount(DieKind first, DieKind next) =>
            System.Math.Max(0, DiceCount(next) - (first == next ? 1 : 0));

        internal bool TrySpend(DieKind? choice, bool free, DieKind? second)
        {
            if (second.HasValue)
            {
                if (!choice.HasValue || !CanPair || DiceCount(choice.Value) == 0
                    || PartnerCount(choice.Value, second.Value) == 0) return false;
                if (!free)
                {
                    _dice[(int)choice.Value]--;
                    _dice[(int)second.Value]--;
                }
                return true;
            }

            if (_dice == null)
            {
                if (choice.HasValue || _remaining == 0) return false;
                if (!free && !IsInfinite) _remaining--;
                return true;
            }

            for (int i = 0; i < _dice.Length; i++)
            {
                if ((choice.HasValue && (int)choice.Value != i) || _dice[i] == 0) continue;
                if (!free) _dice[i]--;
                return true;
            }
            return false;
        }

        // 这不是一次投掷。成对验证再扣，不触发掷点、连掷或免费开火。
        internal bool TryTradeSmallDice()
        {
            if (DiceCount(DieKind.D4) == 0 || DiceCount(DieKind.D6) == 0) return false;
            _dice[(int)DieKind.D4]--;
            _dice[(int)DieKind.D6]--;
            return true;
        }

        internal bool TryResupply(int amount)
        {
            if (AmmoKind != AmmoKind.Total || amount <= 0 || amount > int.MaxValue - AmmoRemaining)
                return false;
            if (_dice == null) _remaining += amount;
            else RefillDice(amount);
            return true;
        }

        // 先补最少的种类。同量按盒内顺序分配，整批补给与逐颗补给结果一致。
        void RefillDice(int amount)
        {
            while (amount > 0)
            {
                int min = int.MaxValue;
                foreach (int count in _dice) min = System.Math.Min(min, count);
                int width = 0, next = int.MaxValue;
                foreach (int count in _dice)
                    if (count == min) width++;
                    else next = System.Math.Min(next, count);

                int step = System.Math.Max(1, System.Math.Min(next - min, amount / width));
                for (int i = 0; i < _dice.Length && amount > 0; i++)
                    if (_dice[i] == min)
                    {
                        _dice[i] += step;
                        amount -= step;
                    }
            }
        }

        internal int RestorePerBattle(int amount)
        {
            if (AmmoKind != AmmoKind.PerBattle || amount <= 0) return 0;
            int added = System.Math.Min(amount, MaxAmmo - _remaining);
            _remaining += added;
            return added;
        }

        /// <summary>挂载棋子 id；0 表示共享武器框，可被任意棋子使用。</summary>
        public int OwnerPieceId { get; internal set; }

        /// <summary>是否无限弹药。</summary>
        public bool IsInfinite => AmmoKind == AmmoKind.Infinite;

        /// <summary>已解锁的构筑树分支 id（按解锁顺序）。</summary>
        public IReadOnlyList<string> UnlockedBranches => _unlockedBranches;

        internal List<string> UnlockedBranchesMutable => _unlockedBranches;

        /// <summary>是否已解锁指定分支。</summary>
        public bool HasBranch(string branchId)
        {
            return _unlockedBranches.Contains(branchId);
        }
    }

    /// <summary>
    /// 某个槽位当前生效的破规框效应聚合。
    /// </summary>
    public readonly struct SlotEffects
    {
        public SlotEffects(
            bool forcesPointAim,
            bool noAmmoConsume,
            int extraSplit,
            bool echoDetonation,
            int extraBounce,
            bool bounceShockwave,
            bool deathExplosion,
            int neighborReloadAmount)
        {
            ForcesPointAim = forcesPointAim;
            NoAmmoConsume = noAmmoConsume;
            ExtraSplit = extraSplit;
            EchoDetonation = echoDetonation;
            ExtraBounce = extraBounce;
            BounceShockwave = bounceShockwave;
            DeathExplosion = deathExplosion;
            NeighborReloadAmount = neighborReloadAmount;
        }

        /// <summary>抛投武器改为任意选点（天眼选点框）。</summary>
        public bool ForcesPointAim { get; }

        /// <summary>出手不消耗弹药（永动核心）。</summary>
        public bool NoAmmoConsume { get; }

        /// <summary>爆破武器落地额外分裂颗数（子母分裂框）。</summary>
        public int ExtraSplit { get; }

        /// <summary>爆炸后延迟二次引爆（回响引信框）。</summary>
        public bool EchoDetonation { get; }

        /// <summary>弹跳次数增量（强力弹跳框）。</summary>
        public int ExtraBounce { get; }

        /// <summary>每次弹跳触发小冲击波（强力弹跳框）。</summary>
        public bool BounceShockwave { get; }

        /// <summary>阵亡时原地引爆（亡语自爆框）。</summary>
        public bool DeathExplosion { get; }

        /// <summary>为左侧相邻棋子恢复每关限量弹药的发数（邻居装填框）。</summary>
        public int NeighborReloadAmount { get; }
    }

    /// <summary>
    /// 某个槽位上棋子所挂单体物件的常数效果聚合。
    /// </summary>
    public readonly struct AttachmentBonuses
    {
        public AttachmentBonuses(
            int maxHealthBonus,
            bool reducesKnockback,
            int extraJumps,
            bool boostsThrowSpeed,
            int throwAndExplosionDamageBonus,
            int explosionLeavesMines,
            int freeReviveCount)
        {
            MaxHealthBonus = maxHealthBonus;
            ReducesKnockback = reducesKnockback;
            ExtraJumps = extraJumps;
            BoostsThrowSpeed = boostsThrowSpeed;
            ThrowAndExplosionDamageBonus = throwAndExplosionDamageBonus;
            ExplosionLeavesMines = explosionLeavesMines;
            FreeReviveCount = freeReviveCount;
        }

        public int MaxHealthBonus { get; }

        public bool ReducesKnockback { get; }

        public int ExtraJumps { get; }

        public bool BoostsThrowSpeed { get; }

        public int ThrowAndExplosionDamageBonus { get; }

        public int ExplosionLeavesMines { get; }

        /// <summary>可免扣复活额度的急救备件数量。</summary>
        public int FreeReviveCount { get; }
    }

    /// <summary>
    /// 单次武器出手结算报告（供战斗层驱动表现与销毁动画）。
    /// </summary>
    public readonly struct FireReport
    {
        internal FireReport(
            bool fired,
            int weaponInstanceId,
            int firingSlot,
            bool consumedAmmo,
            bool freeByRule,
            bool weaponDestroyed,
            int ammoRemainingAfter,
            int neighborReloadedAmmo)
        {
            Fired = fired;
            WeaponInstanceId = weaponInstanceId;
            FiringSlot = firingSlot;
            ConsumedAmmo = consumedAmmo;
            FreeByRule = freeByRule;
            WeaponDestroyed = weaponDestroyed;
            AmmoRemainingAfter = ammoRemainingAfter;
            NeighborReloadedAmmo = neighborReloadedAmmo;
        }

        /// <summary>是否允许出手（武器不存在/无弹药/非归属棋子时为 false）。</summary>
        public bool Fired { get; }

        public int WeaponInstanceId { get; }

        public int FiringSlot { get; }

        /// <summary>本次是否真的扣减了弹药。</summary>
        public bool ConsumedAmmo { get; }

        /// <summary>是否因永动核心免消耗。</summary>
        public bool FreeByRule { get; }

        /// <summary>总数限量武器是否在本次出手后归零销毁。</summary>
        public bool WeaponDestroyed { get; }

        /// <summary>出手后余量（无限弹药仍为 -1；销毁为 0）。</summary>
        public int AmmoRemainingAfter { get; }

        /// <summary>本次触发邻居装填框实际恢复的弹药总数。</summary>
        public int NeighborReloadedAmmo { get; }
    }

    /// <summary>这场结算后才从不可选变成可选的新局方案，不代表其已成功存盘。</summary>
    [System.Flags]
    public enum RunOpeningUnlocks { None = 0, Boots = 1, Dice = 2 }

    /// <summary>
    /// 一场战斗的结算结果：复活/永久减员、消耗/销毁，以及本场新开的出发方案。
    /// </summary>
    public sealed class BattleResolution
    {
        readonly List<int> _revived = new List<int>();
        readonly List<int> _permanentDeaths = new List<int>();
        readonly List<int> _firstAidKitUsed = new List<int>();
        readonly List<int> _destroyedWeapons = new List<int>();

        internal BattleResolution()
        {
        }

        /// <summary>成功复活的棋子 id。</summary>
        public IReadOnlyList<int> RevivedPieceIds => _revived;

        /// <summary>因复活额度不足而永久减员的棋子 id。</summary>
        public IReadOnlyList<int> PermanentDeathPieceIds => _permanentDeaths;

        /// <summary>消耗了急救备件免扣额度的棋子 id。</summary>
        public IReadOnlyList<int> FirstAidKitUsedPieceIds => _firstAidKitUsed;

        /// <summary>因棋子永久减员而连带销毁的专属武器实例 id。</summary>
        public IReadOnlyList<int> DestroyedWeaponInstanceIds => _destroyedWeapons;

        /// <summary>只记录本次真正新增的开局，不包含已拥有方案、掉落池或预览局。</summary>
        public RunOpeningUnlocks EarnedOpenings { get; internal set; }

        /// <summary>本场复活消耗的复活额度点数。</summary>
        public int ReviveQuotaSpent { get; internal set; }

        /// <summary>结算后剩余复活额度。</summary>
        public int ReviveQuotaAfter { get; internal set; }

        internal List<int> RevivedMutable => _revived;

        internal List<int> PermanentDeathsMutable => _permanentDeaths;

        internal List<int> FirstAidKitUsedMutable => _firstAidKitUsed;

        internal List<int> DestroyedWeaponsMutable => _destroyedWeapons;
    }
}
