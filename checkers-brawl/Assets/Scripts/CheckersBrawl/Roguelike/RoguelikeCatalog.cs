using System;
using System.Collections.Generic;

namespace CheckersBrawl.Roguelike
{
    /// <summary>
    /// 单武器构筑树分支的一项常数效应。
    /// </summary>
    public readonly struct WeaponBuildEffect
    {
        /// <summary>效应种类。</summary>
        public readonly WeaponBuildEffectKind Kind;

        /// <summary>常数取值（颗数 / 次数 / 段数 / 模组枚举值等）。</summary>
        public readonly int Value;

        public WeaponBuildEffect(WeaponBuildEffectKind kind, int value = 0)
        {
            Kind = kind;
            Value = value;
        }

        public override string ToString()
        {
            return Kind + "(" + Value + ")";
        }
    }

    /// <summary>
    /// 单武器构筑树上的一个分支。
    /// </summary>
    public sealed class WeaponBuildBranch
    {
        readonly WeaponBuildEffect[] _effects;

        public WeaponBuildBranch(string id, string displayName, string description, params WeaponBuildEffect[] effects)
        {
            Id = id;
            DisplayName = displayName;
            Description = description;
            _effects = effects ?? Array.Empty<WeaponBuildEffect>();
        }

        /// <summary>稳定分支 id（存档与构筑树节点用）。</summary>
        public string Id { get; }

        /// <summary>显示名。</summary>
        public string DisplayName { get; }

        /// <summary>行为说明。</summary>
        public string Description { get; }

        /// <summary>分支解锁后生效的常数效应列表。</summary>
        public IReadOnlyList<WeaponBuildEffect> Effects => _effects;

        /// <summary>是否含使用方式级质变（改写底层操作模组）。</summary>
        public bool IsUsageTransmutation
        {
            get
            {
                for (int i = 0; i < _effects.Length; i++)
                {
                    if (_effects[i].Kind == WeaponBuildEffectKind.ChangeModule)
                        return true;
                }

                return false;
            }
        }

        /// <summary>查询该分支是否改写到指定模组。</summary>
        public bool TransmutesTo(WeaponModule module)
        {
            for (int i = 0; i < _effects.Length; i++)
            {
                if (_effects[i].Kind == WeaponBuildEffectKind.ChangeModule
                    && _effects[i].Value == (int)module)
                    return true;
            }

            return false;
        }
    }

    /// <summary>
    /// 一把肉鸽武器框的定义。
    /// </summary>
    public sealed class WeaponDefinition
    {
        readonly WeaponBuildBranch[] _branches;

        public WeaponDefinition(
            RoguelikeWeaponId id,
            string displayName,
            WeaponModule baseModule,
            AmmoKind ammoKind,
            int ammoCount,
            string summary,
            params WeaponBuildBranch[] branches)
        {
            Id = id;
            DisplayName = displayName;
            BaseModule = baseModule;
            AmmoKind = ammoKind;
            AmmoCount = ammoKind == AmmoKind.Infinite ? 0 : ammoCount;
            Summary = summary;
            _branches = branches ?? Array.Empty<WeaponBuildBranch>();
        }

        public RoguelikeWeaponId Id { get; }

        public string DisplayName { get; }

        /// <summary>初始操作模组。</summary>
        public WeaponModule BaseModule { get; }

        /// <summary>初始弹药寿命形态。</summary>
        public AmmoKind AmmoKind { get; }

        /// <summary>有限弹药的上限（无限弹药为 0）。</summary>
        public int AmmoCount { get; }

        /// <summary>核心行为说明。</summary>
        public string Summary { get; }

        /// <summary>构筑树分支。</summary>
        public IReadOnlyList<WeaponBuildBranch> Branches => _branches;

        public bool TryGetBranch(string branchId, out WeaponBuildBranch branch)
        {
            branch = null;
            if (string.IsNullOrEmpty(branchId))
                return false;

            for (int i = 0; i < _branches.Length; i++)
            {
                if (_branches[i].Id == branchId)
                {
                    branch = _branches[i];
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>
    /// 多格破规覆盖框（含全队通栏框）的定义。
    /// </summary>
    public sealed class BreakFrameDefinition
    {
        public BreakFrameDefinition(
            BreakFrameId id,
            string displayName,
            int slotWidth,
            bool isWelded,
            bool isTeamWide,
            FrameEffectKind effectKind,
            int value,
            string description)
        {
            Id = id;
            DisplayName = displayName;
            SlotWidth = isTeamWide ? 0 : slotWidth;
            IsWelded = isWelded;
            IsTeamWide = isTeamWide;
            EffectKind = effectKind;
            Value = value;
            Description = description;
        }

        public BreakFrameId Id { get; }

        public string DisplayName { get; }

        /// <summary>覆盖格数（2 或 3；全队通栏为 0）。</summary>
        public int SlotWidth { get; }

        /// <summary>是否焊死（不可滑移；可用工坊选项①解除）。</summary>
        public bool IsWelded { get; }

        /// <summary>是否全队共享通栏框。</summary>
        public bool IsTeamWide { get; }

        /// <summary>规则效应种类。</summary>
        public FrameEffectKind EffectKind { get; }

        /// <summary>效应常数参数。</summary>
        public int Value { get; }

        public string Description { get; }
    }

    /// <summary>
    /// 单单位直挂物件的定义。
    /// </summary>
    public sealed class AttachmentDefinition
    {
        public AttachmentDefinition(
            AttachmentId id,
            string displayName,
            string description,
            bool isConsumable = false,
            int maxHealthBonus = 0,
            bool reducesKnockback = false,
            int extraJumps = 0,
            bool boostsThrowSpeed = false,
            int throwAndExplosionDamageBonus = 0,
            int explosionLeavesMines = 0,
            bool freeReviveOnce = false,
            bool hasAttachedWeapon = false,
            RoguelikeWeaponId attachedWeaponId = RoguelikeWeaponId.HeavyAnchor,
            AmmoKind attachedWeaponAmmoKind = AmmoKind.PerBattle,
            int attachedWeaponAmmoCount = 0)
        {
            Id = id;
            DisplayName = displayName;
            Description = description;
            IsConsumable = isConsumable;
            MaxHealthBonus = maxHealthBonus;
            ReducesKnockback = reducesKnockback;
            ExtraJumps = extraJumps;
            BoostsThrowSpeed = boostsThrowSpeed;
            ThrowAndExplosionDamageBonus = throwAndExplosionDamageBonus;
            ExplosionLeavesMines = explosionLeavesMines;
            FreeReviveOnce = freeReviveOnce;
            HasAttachedWeapon = hasAttachedWeapon;
            AttachedWeaponId = attachedWeaponId;
            AttachedWeaponAmmoKind = attachedWeaponAmmoKind;
            AttachedWeaponAmmoCount = attachedWeaponAmmoCount;
        }

        public AttachmentId Id { get; }

        public string DisplayName { get; }

        public string Description { get; }

        /// <summary>是否单次消耗（触发后销毁）。</summary>
        public bool IsConsumable { get; }

        /// <summary>最大生命常数加成。</summary>
        public int MaxHealthBonus { get; }

        /// <summary>受击退幅度是否大幅降低。</summary>
        public bool ReducesKnockback { get; }

        /// <summary>每回合额外跳跃次数。</summary>
        public int ExtraJumps { get; }

        /// <summary>是否提升投掷初速上限。</summary>
        public bool BoostsThrowSpeed { get; }

        /// <summary>直击 / 爆炸伤害常数加成。</summary>
        public int ThrowAndExplosionDamageBonus { get; }

        /// <summary>该棋子制造的爆炸额外留下的感应地雷数。</summary>
        public int ExplosionLeavesMines { get; }

        /// <summary>首次阵亡是否免扣复活额度。</summary>
        public bool FreeReviveOnce { get; }

        /// <summary>是否附带专属武器物件。</summary>
        public bool HasAttachedWeapon { get; }

        public RoguelikeWeaponId AttachedWeaponId { get; }

        public AmmoKind AttachedWeaponAmmoKind { get; }

        public int AttachedWeaponAmmoCount { get; }
    }

    /// <summary>
    /// 常数词条目录项（构筑树 / 掉落池共享的干净数值修饰）。
    /// </summary>
    public readonly struct ConstantAffixDefinition
    {
        public ConstantAffixDefinition(string id, string displayName, WeaponBuildEffectKind effectKind, int value)
        {
            Id = id;
            DisplayName = displayName;
            EffectKind = effectKind;
            Value = value;
        }

        public string Id { get; }

        public string DisplayName { get; }

        public WeaponBuildEffectKind EffectKind { get; }

        /// <summary>常数取值（不允许百分比）。</summary>
        public int Value { get; }
    }

    /// <summary>
    /// 整备工坊四选一的静态说明定义。
    /// </summary>
    public sealed class WorkshopOptionDefinition
    {
        public WorkshopOptionDefinition(WorkshopOption option, string displayName, string description)
        {
            Option = option;
            DisplayName = displayName;
            Description = description;
        }

        public WorkshopOption Option { get; }

        public string DisplayName { get; }

        public string Description { get; }
    }

    /// <summary>
    /// 肉鸽玩法的静态纯数据目录：12 武器 / 5 类模组 / 8 破规框 / 6 单体物件 /
    /// 常数词条 / 工坊选项。是策划规则与测试的无 UnityEngine 真源。
    ///
    /// 【数值口径】常数取值（弹药数、格数、+2 / +40 / +12 等）直接取自
    /// <c>docs/设计/肉鸽与构筑.md</c>；设计未给出具体数值的行为（如击飞扩大倍率、
    /// 落水短路半径增量）以「行为标记」建模，不在本层擅自发明倍率。
    /// </summary>
    public static class RoguelikeCatalog
    {
        public const string LoadedDiceBranch = "dice_loaded";
        public const string DoubleRollBranch = "dice_double_roll";

        static readonly WeaponDefinition[] _weapons = BuildWeapons();
        static readonly BreakFrameDefinition[] _frames = BuildFrames();
        static readonly AttachmentDefinition[] _attachments = BuildAttachments();
        static readonly ConstantAffixDefinition[] _affixes = BuildAffixes();
        static readonly WorkshopOptionDefinition[] _workshopOptions = BuildWorkshopOptions();

        /// <summary>全部 12 把武器。</summary>
        public static IReadOnlyList<WeaponDefinition> Weapons => _weapons;

        /// <summary>全部 8 个破规覆盖框。</summary>
        public static IReadOnlyList<BreakFrameDefinition> Frames => _frames;

        /// <summary>全部 6 个单单位直挂物件。</summary>
        public static IReadOnlyList<AttachmentDefinition> Attachments => _attachments;

        /// <summary>常数词条示例集。</summary>
        public static IReadOnlyList<ConstantAffixDefinition> ConstantAffixes => _affixes;

        /// <summary>整备工坊四个选项的显示定义。</summary>
        public static IReadOnlyList<WorkshopOptionDefinition> WorkshopOptions => _workshopOptions;

        /// <summary>按 id 取武器定义；id 非法抛 <see cref="ArgumentOutOfRangeException"/>。</summary>
        public static WeaponDefinition GetWeapon(RoguelikeWeaponId id)
        {
            if (!TryGetWeapon(id, out WeaponDefinition definition))
                throw new ArgumentOutOfRangeException(nameof(id), id, "未知肉鸽武器 id");

            return definition;
        }

        /// <summary>按 id 取武器定义。</summary>
        public static bool TryGetWeapon(RoguelikeWeaponId id, out WeaponDefinition definition)
        {
            int index = (int)id;
            if (index < 0 || index >= _weapons.Length)
            {
                definition = null;
                return false;
            }

            definition = _weapons[index];
            return definition != null && definition.Id == id;
        }

        /// <summary>按 id 取破规框定义；id 非法抛异常。</summary>
        public static BreakFrameDefinition GetFrame(BreakFrameId id)
        {
            if (!TryGetFrame(id, out BreakFrameDefinition definition))
                throw new ArgumentOutOfRangeException(nameof(id), id, "未知破规框 id");

            return definition;
        }

        /// <summary>按 id 取破规框定义。</summary>
        public static bool TryGetFrame(BreakFrameId id, out BreakFrameDefinition definition)
        {
            int index = (int)id;
            if (index < 0 || index >= _frames.Length)
            {
                definition = null;
                return false;
            }

            definition = _frames[index];
            return definition != null && definition.Id == id;
        }

        /// <summary>按 id 取单体物件定义；id 非法抛异常。</summary>
        public static AttachmentDefinition GetAttachment(AttachmentId id)
        {
            if (!TryGetAttachment(id, out AttachmentDefinition definition))
                throw new ArgumentOutOfRangeException(nameof(id), id, "未知单体物件 id");

            return definition;
        }

        /// <summary>按 id 取单体物件定义。</summary>
        public static bool TryGetAttachment(AttachmentId id, out AttachmentDefinition definition)
        {
            int index = (int)id;
            if (index < 0 || index >= _attachments.Length)
            {
                definition = null;
                return false;
            }

            definition = _attachments[index];
            return definition != null && definition.Id == id;
        }

        /// <summary>在指定武器的构筑树里查找分支。</summary>
        public static bool TryGetBranch(
            RoguelikeWeaponId weaponId, string branchId, out WeaponBuildBranch branch)
        {
            branch = null;
            return TryGetWeapon(weaponId, out WeaponDefinition definition)
                   && definition.TryGetBranch(branchId, out branch);
        }

        /// <summary>按弹药形态筛选武器数量。</summary>
        public static int CountWeaponsByAmmoKind(AmmoKind kind)
        {
            int count = 0;
            for (int i = 0; i < _weapons.Length; i++)
            {
                if (_weapons[i].AmmoKind == kind)
                    count++;
            }

            return count;
        }

        static WeaponDefinition[] BuildWeapons()
        {
            return new[]
            {
                new WeaponDefinition(
                    RoguelikeWeaponId.CherryBomb, "樱桃炸弹", WeaponModule.Throw, AmmoKind.Infinite, 0,
                    "保底直爆弹。",
                    new WeaponBuildBranch(
                        "cherry_point_drop", "定点空降", "改为任意选点天降。",
                        new WeaponBuildEffect(WeaponBuildEffectKind.ChangeModule, (int)WeaponModule.Point)),
                    new WeaponBuildBranch(
                        "cherry_tri_split", "三裂果核", "落地额外分裂 3 颗小弹。",
                        new WeaponBuildEffect(WeaponBuildEffectKind.ExtraSplit, 3)),
                    new WeaponBuildBranch(
                        "cherry_rubber_fuse", "橡胶引信", "弹跳 +2，且每次弹跳触发小冲击波。",
                        new WeaponBuildEffect(WeaponBuildEffectKind.ExtraBounce, 2),
                        new WeaponBuildEffect(WeaponBuildEffectKind.BounceShockwave, 1))),

                new WeaponDefinition(
                    RoguelikeWeaponId.Molotov, "莫洛托夫", WeaponModule.Throw, AmmoKind.PerBattle, 2,
                    "触地碎裂并向两侧蔓延 4 段地面火焰。",
                    new WeaponBuildBranch(
                        "molotov_skyfire", "天火直降", "改为任意选点。",
                        new WeaponBuildEffect(WeaponBuildEffectKind.ChangeModule, (int)WeaponModule.Point)),
                    new WeaponBuildBranch(
                        "molotov_oil_barrel", "油雾凝桶", "落点额外生成 1 个常驻炸药桶。",
                        new WeaponBuildEffect(WeaponBuildEffectKind.SpawnExtraBarrel, 1))),

                new WeaponDefinition(
                    RoguelikeWeaponId.DynamiteBarrel, "炸药桶", WeaponModule.Place, AmmoKind.PerBattle, 2,
                    "放置跨回合常驻桶，被任意爆炸波及即连环殉爆。",
                    new WeaponBuildBranch(
                        "barrel_double", "双桶齐下", "单次多放 1 桶。",
                        new WeaponBuildEffect(WeaponBuildEffectKind.ExtraPlacement, 1)),
                    new WeaponBuildBranch(
                        "barrel_roll", "滚桶抛投", "改为抛投，落地变常驻桶。",
                        new WeaponBuildEffect(WeaponBuildEffectKind.ChangeModule, (int)WeaponModule.Throw))),

                new WeaponDefinition(
                    RoguelikeWeaponId.HeavyAnchor, "重锚天降", WeaponModule.Point, AmmoKind.PerBattle, 2,
                    "无视地形遮挡垂直砸落，固定无衰减直击。",
                    new WeaponBuildBranch(
                        "anchor_double", "双锚齐坠", "左右再降 1 锚。",
                        new WeaponBuildEffect(WeaponBuildEffectKind.ExtraSecondAnchor, 1)),
                    new WeaponBuildBranch(
                        "anchor_quake", "震地击飞", "大幅扩大震飞范围。",
                        new WeaponBuildEffect(WeaponBuildEffectKind.ExpandKnockback, 1))),

                new WeaponDefinition(
                    RoguelikeWeaponId.Boulder, "碾压巨石", WeaponModule.Throw, AmmoKind.PerBattle, 2,
                    "重型滚石，沿途撞飞敌人并传递速度。",
                    new WeaponBuildBranch(
                        "boulder_meteor", "陨石空投", "改为任意选点高空砸落滚行。",
                        new WeaponBuildEffect(WeaponBuildEffectKind.ChangeModule, (int)WeaponModule.Point)),
                    new WeaponBuildBranch(
                        "boulder_crystal", "晶石碎裂", "停下时剧烈爆炸。",
                        new WeaponBuildEffect(WeaponBuildEffectKind.ExplodeOnStop, 1))),

                new WeaponDefinition(
                    RoguelikeWeaponId.BatteryPanel, "电池板", WeaponModule.Throw, AmmoKind.Total, 8,
                    "高频小电爆；落水短路触发大范围雷击，用完即毁。",
                    new WeaponBuildBranch(
                        "battery_arc_chain", "串联电弧", "命中追加 2 段跳跃电弧。",
                        new WeaponBuildEffect(WeaponBuildEffectKind.ChainArcBonus, 2)),
                    new WeaponBuildBranch(
                        "battery_high_voltage", "强压电解", "落水短路半径扩大。",
                        new WeaponBuildEffect(WeaponBuildEffectKind.WaterShortRadiusBonus, 1))),

                new WeaponDefinition(
                    RoguelikeWeaponId.VoodooDoll, "巫毒娃娃", WeaponModule.Lock, AmmoKind.PerBattle, 2,
                    "锁定敌方棋子直接斜向上抛飞，制造高落差与落水。",
                    new WeaponBuildBranch(
                        "voodoo_curse", "诅咒引爆", "目标落地时原地爆炸。",
                        new WeaponBuildEffect(WeaponBuildEffectKind.ExplodeOnLand, 1)),
                    new WeaponBuildBranch(
                        "voodoo_mirror", "镜像连坐", "同步抛飞其最近 1 名友军。",
                        new WeaponBuildEffect(WeaponBuildEffectKind.FlingNearestAlly, 1))),

                new WeaponDefinition(
                    RoguelikeWeaponId.GamblerDice, "赌徒骰组", WeaponModule.Throw, AmmoKind.Total, 7,
                    "当场掷骰定伤：满面暴击 ×2、掷 1 哑弹，用完即毁。",
                    new WeaponBuildBranch(
                        LoadedDiceBranch, "灌铅底面", "掷出 1 仍计 1 点，超过面数的四分之三时追加重锚。",
                        new WeaponBuildEffect(WeaponBuildEffectKind.RemoveDud, 1),
                        new WeaponBuildEffect(WeaponBuildEffectKind.HighRollExtraAnchor, 1)),
                    new WeaponBuildBranch(
                        DoubleRollBranch, "双骰连掷", "一次连投 2 颗。",
                        new WeaponBuildEffect(WeaponBuildEffectKind.DoubleCast, 1))),

                new WeaponDefinition(
                    RoguelikeWeaponId.BananaBouncer, "香蕉弹跳弹", WeaponModule.Throw, AmmoKind.PerBattle, 2,
                    "高弹跳 3 次，最终爆裂出 3 颗小香蕉。",
                    new WeaponBuildBranch(
                        "banana_precise", "精准空投", "改为任意选点。",
                        new WeaponBuildEffect(WeaponBuildEffectKind.ChangeModule, (int)WeaponModule.Point)),
                    new WeaponBuildBranch(
                        "banana_five_petals", "五瓣香蕉", "分裂数量 +2。",
                        new WeaponBuildEffect(WeaponBuildEffectKind.ExtraSplit, 2))),

                new WeaponDefinition(
                    RoguelikeWeaponId.ProximityMine, "感应地雷", WeaponModule.Throw, AmmoKind.PerBattle, 2,
                    "落地转为跨回合感应陷阱，敌方靠近即引爆。",
                    new WeaponBuildBranch(
                        "mine_cluster", "连环雷阵", "一次投出 2 枚。",
                        new WeaponBuildEffect(WeaponBuildEffectKind.ExtraPlacement, 1)),
                    new WeaponBuildBranch(
                        "mine_magnetic", "磁力牵引", "引爆前把附近敌人拉向爆心。",
                        new WeaponBuildEffect(WeaponBuildEffectKind.PullEnemies, 1))),

                new WeaponDefinition(
                    RoguelikeWeaponId.TacticalCrate, "战术木箱", WeaponModule.Place, AmmoKind.PerBattle, 2,
                    "放置常驻掩体挡弹道与垫脚，可被炸碎。",
                    new WeaponBuildBranch(
                        "crate_decoy", "伪装炸箱", "被击碎时触发高伤殉爆。",
                        new WeaponBuildEffect(WeaponBuildEffectKind.ExplodeOnBreak, 1))),

                new WeaponDefinition(
                    RoguelikeWeaponId.TidalWave, "潮汐巨浪", WeaponModule.Wave, AmmoKind.Total, 2,
                    "横扫全图低高度带的水墙，整体冲推敌人，用完即毁。",
                    new WeaponBuildBranch(
                        "wave_double", "双重涌浪", "连续推进两道巨浪。",
                        new WeaponBuildEffect(WeaponBuildEffectKind.DoubleWave, 1))),
            };
        }

        static BreakFrameDefinition[] BuildFrames()
        {
            return new[]
            {
                new BreakFrameDefinition(
                    BreakFrameId.SkyEye, "天眼选点框", 2, false, false,
                    FrameEffectKind.ForcePointAim, 0,
                    "罩住棋子的所有抛投武器改为任意选点。"),

                new BreakFrameDefinition(
                    BreakFrameId.PerpetualCore, "永动核心", 2, true, false,
                    FrameEffectKind.NoAmmoConsume, 0,
                    "罩住棋子出手不消耗弹药（包括总数限量武器）。"),

                new BreakFrameDefinition(
                    BreakFrameId.SplitFrame, "子母分裂框", 2, false, false,
                    FrameEffectKind.ExtraSplit, 2,
                    "罩住棋子的爆破武器落地额外分裂 +2 颗小弹。"),

                new BreakFrameDefinition(
                    BreakFrameId.EchoFuse, "回响引信框", 2, false, false,
                    FrameEffectKind.EchoDetonation, 0,
                    "罩住棋子的武器爆炸后延迟 0.4s 触发第 2 次引爆。"),

                new BreakFrameDefinition(
                    BreakFrameId.PowerBounce, "强力弹跳框", 3, false, false,
                    FrameEffectKind.ExtraBounceWithShockwave, 1,
                    "罩住棋子的抛投武器弹跳 +1 次且每次弹跳触发小冲击波。"),

                new BreakFrameDefinition(
                    BreakFrameId.DeathExplosion, "亡语自爆框", 3, false, false,
                    FrameEffectKind.DeathExplosion, 0,
                    "罩住棋子阵亡时在原地引爆高伤炸弹。"),

                new BreakFrameDefinition(
                    BreakFrameId.NeighborReload, "邻居装填框", 2, true, false,
                    FrameEffectKind.NeighborReload, 1,
                    "罩住棋子每次出手，为左侧相邻棋子恢复 +1 发每关限量弹药。"),

                new BreakFrameDefinition(
                    BreakFrameId.ArmsAirdrop, "军火空投", 0, false, true,
                    FrameEffectKind.AirdropBarrels, 2,
                    "每关开局自动在战场随机投放 +2 个常驻炸药桶。"),
            };
        }

        static AttachmentDefinition[] BuildAttachments()
        {
            return new[]
            {
                new AttachmentDefinition(
                    AttachmentId.ArmorShell, "铁甲护壳", "最大生命 +40，受击退幅度大幅降低。",
                    maxHealthBonus: 40, reducesKnockback: true),

                new AttachmentDefinition(
                    AttachmentId.SpringBoots, "弹簧靴", "该棋子每回合可跳跃 2 次（额外 1 次）。",
                    extraJumps: 1),

                new AttachmentDefinition(
                    AttachmentId.SniperScope, "狙击目镜", "投掷初速上限提升，直击/爆炸伤害 +12。",
                    boostsThrowSpeed: true, throwAndExplosionDamageBonus: 12),

                new AttachmentDefinition(
                    AttachmentId.BlastFuse, "爆破引信", "该棋子制造的爆炸额外在爆心留下 1 枚感应地雷。",
                    explosionLeavesMines: 1),

                new AttachmentDefinition(
                    AttachmentId.FirstAidKit, "急救备件", "该棋子首次阵亡后复活不扣复活额度，触发后销毁。",
                    isConsumable: true, freeReviveOnce: true),

                new AttachmentDefinition(
                    AttachmentId.PersonalAnchor, "贴身重锚", "直接挂在单名棋子身上的专属武器物件（每关限量 2 发）。",
                    hasAttachedWeapon: true,
                    attachedWeaponId: RoguelikeWeaponId.HeavyAnchor,
                    attachedWeaponAmmoKind: AmmoKind.PerBattle,
                    attachedWeaponAmmoCount: 2),
            };
        }

        static ConstantAffixDefinition[] BuildAffixes()
        {
            return new[]
            {
                new ConstantAffixDefinition(
                    "affix_bounce_plus_2", "+2 弹跳",
                    WeaponBuildEffectKind.ExtraBounce, 2),
                new ConstantAffixDefinition(
                    "affix_split_3", "分裂 3 颗",
                    WeaponBuildEffectKind.ExtraSplit, 3),
                new ConstantAffixDefinition(
                    "affix_extra_barrel_1", "多放 1 桶",
                    WeaponBuildEffectKind.ExtraPlacement, 1),
            };
        }

        static WorkshopOptionDefinition[] BuildWorkshopOptions()
        {
            return new[]
            {
                new WorkshopOptionDefinition(
                    WorkshopOption.OpenWeldedFrame, "撬开焊死框", "解除一个焊死框的锁头，使其可滑移。"),
                new WorkshopOptionDefinition(
                    WorkshopOption.FreeBuildBranch, "免费进化构筑树", "免费解锁任意武器框的一个构筑树分支。"),
                new WorkshopOptionDefinition(
                    WorkshopOption.ReviveAndResupply, "复活与补给",
                    "复活额度 +3，并补充全部总数限量武器 +2 发。"),
                new WorkshopOptionDefinition(
                    WorkshopOption.NewDiceSet, "组装骰组", "没有骰组时，组装一套全队共用的骰子。"),
                new WorkshopOptionDefinition(
                    WorkshopOption.ReinforceSquad, "小队增援",
                    "小队增援 +1 名棋子（上限 6）。"),
            };
        }
    }
}
