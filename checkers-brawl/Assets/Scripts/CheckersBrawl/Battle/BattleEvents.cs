using CheckersBrawl.Core;
using CheckersBrawl.Data;
using CheckersBrawl.Roguelike;
using UnityEngine;
using CheckersBrawl.Events;
using Event = CheckersBrawl.Events.Event;   // 消解与 UnityEngine.Event 的二义性（CS0104）

namespace CheckersBrawl.Battle
{
    /// <summary>
    /// 战斗模块的 EventBus 事件频道集中声明（对应逆向文档 §3.1/§3.2/§3.3/§8.1）。
    ///
    /// 【约定】跨模块通信只走 <c>CheckersBrawl.Core.EventBus</c> 的类型化频道；
    ///         本类是战斗事件的唯一声明处，发布/订阅双方都从这里取频道字段，
    ///         禁止在调用点内联 new Event。
    ///
    /// 【载荷】统一用本文件里定义的只读结构体（值类型，跨模块可安全传递）；
    ///         只有 <c>CameraFocusRequested</c> 带 <see cref="Transform"/>
    ///         （UnityEngine 类型，符合参照库调研「不跨模块传自定义业务类型」的约定）。
    ///
    /// 对应交付约束 D：BattleStarted / TurnStarted / TurnEnded / ActionSelected /
    ///                 CrewDamaged / CrewDied / MatchFinished 为必需事件。
    /// </summary>
    public static class BattleEvents
    {
        /// <summary>战斗开始（载荷 <see cref="BattleStartedPayload"/>）。</summary>
        public static readonly Event<BattleStartedPayload> BattleStarted = new();

        /// <summary>正式关卡未能组队，载荷为面向玩家的错误说明；不是比赛胜负。</summary>
        public static readonly Event<string> SetupFailed = new();

        /// <summary>回合开始（载荷 <see cref="TurnStartedPayload"/>）。</summary>
        public static readonly Event<TurnStartedPayload> TurnStarted = new();

        /// <summary>回合结束（载荷 int：队伍编号 1/2）。</summary>
        public static readonly Event<int> TurnEnded = new();

        /// <summary>电脑已选定实际行动者；值是 CrewId，演出不得改变合法性或直接执行动作。</summary>
        public static readonly Event<int> AiActionPreparing = new();

        /// <summary>每一枚实体各有不可复用的局内 Token；不是武器选择或瞄准事件。</summary>
        public static readonly Event<ThrowFeedbackPayload> ThrowBegan = new();
        /// <summary>同 Token 的直接结果。间接连锁、后续落水不得并入这里的直接实扣。</summary>
        public static readonly Event<ThrowFeedbackPayload> ThrowResolved = new();

        /// <summary>玩家/AI 选定一次动作（载荷 <see cref="ActionSelectedPayload"/>）。</summary>
        public static readonly Event<ActionSelectedPayload> ActionSelected = new();

        /// <summary>选中状态变化（载荷 <see cref="SelectionChangedPayload"/>；选中/取消/换人/执行落定回浏览）。</summary>
        public static readonly Event<SelectionChangedPayload> SelectionChanged = new();

        /// <summary>操作模组激活/结束（载荷 <see cref="OperationChangedPayload"/>；开始瞄准、取消或进入执行）。</summary>
        public static readonly Event<OperationChangedPayload> OperationChanged = new();

        /// <summary>角色受伤（载荷 <see cref="CrewDamagedPayload"/>）。</summary>
        public static readonly Event<CrewDamagedPayload> CrewDamaged = new();

        /// <summary>已生效的纯击退（与真正扣血独立，不用于伤害结算）。</summary>
        public static readonly Event<CrewPushedPayload> CrewPushed = new();

        /// <summary>角色死亡（载荷 <see cref="CrewDiedPayload"/>）。</summary>
        public static readonly Event<CrewDiedPayload> CrewDied = new();

        /// <summary>对局结束（载荷 <see cref="MatchFinishedPayload"/>）。</summary>
        public static readonly Event<MatchFinishedPayload> MatchFinished = new();

        /// <summary>请求战斗相机聚焦某目标（载荷 <see cref="Transform"/>；显式动作：点血条角色方块）。</summary>
        public static readonly Event<Transform> CameraFocusRequested = new();

        /// <summary>主动点敌方顶栏：聚焦真实敌棋；普通居中遇到遮挡也不会进入此通道。</summary>
        public static readonly Event<int> RivalInspectRequested = new();

        /// <summary>请求战斗相机平滑居中到「选中单位 &gt; 当前回合行动单位」（无载荷；HUD「居中」按钮）。</summary>
        public static readonly Event CameraCenterRequested = new();

        /// <summary>请求战斗相机在标准视角与广域「远景模式」间切换（无载荷；HUD「远景」按钮或 V 键）。</summary>
        public static readonly Event CameraOverviewToggleRequested = new();

        /// <summary>战斗相机远景开关变化（载荷 bool：true = 远景开启；供 HUD 按钮高亮同步）。</summary>
        public static readonly Event<bool> CameraOverviewChanged = new();

        /// <summary>投掷/发射释放（载荷 float：初速 m/s，米制口径）。</summary>
        public static readonly Event<float> ShotReleased = new();

        /// <summary>武器弹体引爆（载荷 <see cref="ProjectileDetonatedPayload"/>，供表现层做爆炸特效）。</summary>
        public static readonly Event<ProjectileDetonatedPayload> ProjectileDetonated = new();

        /// <summary>一瓶染料的实际终止结果，不冒充通用爆炸。</summary>
        public static readonly Event<DyeBottleImpactPayload> DyeBottleImpact = new();
    }

    /// <summary>动作种类（<see cref="BattleEvents.ActionSelected"/> 载荷用，对应 §3.4 三路径）。</summary>
    public enum BattleActionKind
    {
        /// <summary>抛自己（§3.4 Character.twang）。</summary>
        ThrowSelf = 0,

        /// <summary>使用武器（§3.4 Weapon.twang；用武器即结束回合）。</summary>
        UseWeapon = 1,

        /// <summary>点 end go 直接结束回合（§3.4 button_endTurn）。</summary>
        EndGo = 2,
    }

    /// <summary>battle_started 载荷。</summary>
    public readonly struct BattleStartedPayload
    {
        /// <summary>关卡序号（1–33）。</summary>
        public readonly int LevelNumber;

        /// <summary>队伍数量（恒为 2）。</summary>
        public readonly int TeamCount;

        public BattleStartedPayload(int levelNumber, int teamCount)
        {
            LevelNumber = levelNumber;
            TeamCount = teamCount;
        }
    }

    /// <summary>turn_started 载荷。</summary>
    public readonly struct TurnStartedPayload
    {
        /// <summary>本回合行动方队伍编号（1 = 红队，2 = 蓝队）。</summary>
        public readonly int TeamNumber;

        /// <summary>该队累计消耗的回合数（§3.3 得分公式用）。</summary>
        public readonly int TotalTurnsTaken;

        public TurnStartedPayload(int teamNumber, int totalTurnsTaken)
        {
            TeamNumber = teamNumber;
            TotalTurnsTaken = totalTurnsTaken;
        }
    }

    /// <summary>action_selected 载荷。</summary>
    public readonly struct ActionSelectedPayload
    {
        /// <summary>行动角色 id。</summary>
        public readonly int CrewId;

        /// <summary>角色所属队伍索引（0 = 红队，1 = 蓝队）。</summary>
        public readonly int TeamIndex;

        /// <summary>动作种类（<see cref="BattleActionKind"/>）。</summary>
        public readonly BattleActionKind Kind;

        public ActionSelectedPayload(int crewId, int teamIndex, BattleActionKind kind)
        {
            CrewId = crewId;
            TeamIndex = teamIndex;
            Kind = kind;
        }
    }

    /// <summary>selection_changed 载荷（两态交互，规格见 docs/技术/交互操作契约.md §事件）。</summary>
    public readonly struct SelectionChangedPayload
    {
        /// <summary>角色 id。</summary>
        public readonly int CrewId;

        /// <summary>true = 该角色成为当前选中；false = 取消选中（含换人时旧单位的取消）。</summary>
        public readonly bool Selected;

        public SelectionChangedPayload(int crewId, bool selected)
        {
            CrewId = crewId;
            Selected = selected;
        }
    }

    /// <summary>operation_changed 载荷（操作模组激活/结束；武器格或跳跃对应的瞄准交互）。</summary>
    public readonly struct OperationChangedPayload
    {
        /// <summary>行动角色 id。</summary>
        public readonly int CrewId;

        /// <summary>true = 武器操作；false = 跳跃（抛自己）。</summary>
        public readonly bool IsWeapon;

        /// <summary>武器 id（IsWeapon=false 时无意义，取 -1）。</summary>
        public readonly WeaponId WeaponId;

        /// <summary>true = 模组激活（进入操作中）；false = 结束（取消或进入执行）。</summary>
        public readonly bool Active;

        /// <summary>
        /// 本次操作的模组（操作与交互 §6 模组体系；默认 StandardThrow——
        /// 未显式传模组的调用点/武器格即标准投掷，行为不变）。
        /// HUD 状态钮/参数面板按它分派模组名与读数形态。
        /// </summary>
        public readonly OperationModuleKind Module;

        /// <summary>仅在确认掷骰时有值。</summary>
        public readonly DieRoll? Roll;

        public OperationChangedPayload(
            int crewId, bool isWeapon, WeaponId weaponId, bool active,
            OperationModuleKind module = OperationModuleKind.StandardThrow, DieRoll? roll = null)
        {
            Roll = roll;
            CrewId = crewId;
            IsWeapon = isWeapon;
            WeaponId = weaponId;
            Active = active;
            Module = module;
        }
    }

    /// <summary>crew_damaged 载荷。</summary>
    public readonly struct CrewDamagedPayload
    {
        /// <summary>角色 id。</summary>
        public readonly int CrewId;

        /// <summary>角色所属队伍索引（0/1）。</summary>
        public readonly int TeamIndex;

        /// <summary>本次攻击结算量（已按 §4.4 round，可能超过剩余生命）。</summary>
        public readonly float Damage;

        /// <summary>结算后生命值。</summary>
        public readonly int Health;

        /// <summary>最大生命值。</summary>
        public readonly int MaxHealth;

        /// <summary>生命值真正减少的整数点数，不把过量伤害写进画面。</summary>
        public readonly int HealthRemoved;

        public CrewDamagedPayload(int crewId, int teamIndex, float damage, int health, int maxHealth,
            int healthRemoved = -1)
        {
            CrewId = crewId;
            TeamIndex = teamIndex;
            Damage = damage;
            Health = health;
            MaxHealth = maxHealth;
            HealthRemoved = healthRemoved >= 0 ? healthRemoved : Mathf.Max(0, Mathf.RoundToInt(damage));
        }
    }

    public readonly struct CrewPushedPayload
    {
        public readonly int CrewId, TeamIndex;
        public readonly Vector3 Position;

        public CrewPushedPayload(int crewId, int teamIndex, Vector3 position)
        {
            CrewId = crewId;
            TeamIndex = teamIndex;
            Position = position;
        }
    }

    public enum CrewExitKind { None, Health, Water, OutOfBounds, Fall }

    /// <summary>crew_died 载荷。原因及余血是演出快照，不额外变更生命或记作攻击伤害。</summary>
    public readonly struct CrewDiedPayload
    {
        /// <summary>角色 id。</summary>
        public readonly int CrewId;

        /// <summary>角色所属队伍索引（0/1）。</summary>
        public readonly int TeamIndex;

        /// <summary>角色种类导出符号名（§4.2）。</summary>
        public readonly string CrewType;

        public readonly CrewExitKind Cause;
        public bool IsEnvironmental => Cause == CrewExitKind.Water || Cause == CrewExitKind.Fall ||
            Cause == CrewExitKind.OutOfBounds;
        public readonly int RemainingHealth;
        public readonly Vector3 Position;

        public CrewDiedPayload(int crewId, int teamIndex, string crewType,
            CrewExitKind cause = CrewExitKind.None, int remainingHealth = 0, Vector3 position = default)
        {
            CrewId = crewId;
            TeamIndex = teamIndex;
            CrewType = crewType;
            Cause = cause;
            RemainingHealth = remainingHealth;
            Position = position;
        }
    }

    /// <summary>match_finished 载荷。</summary>
    public readonly struct MatchFinishedPayload
    {
        /// <summary>对局结果（<c>CheckersBrawl.Combat.MatchOutcome</c> 的整数值）。</summary>
        public readonly int Outcome;

        /// <summary>1P 关卡得分（§3.3 / §7.3；2P 模式该值为 0）。</summary>
        public readonly int Score;

        /// <summary>team2 是否由 AI 控制（1P 模式 true）。</summary>
        public readonly bool Team1IsAi;

        public MatchFinishedPayload(int outcome, int score, bool team1IsAi)
        {
            Outcome = outcome;
            Score = score;
            Team1IsAi = team1IsAi;
        }
    }

    /// <summary>染色瓶首次且唯一的触物、触地或落空反馈。</summary>
    public readonly struct DyeBottleImpactPayload
    {
        public readonly BallisticHitKind ContactKind;
        public readonly Vector3 Position;
        public readonly int CrewId;
        public readonly int Damage;
        public readonly Vector3? PaintPoint;
        public bool PaintLaid => PaintPoint.HasValue;

        public DyeBottleImpactPayload(BallisticHitKind contactKind, Vector3 position, int crewId,
            int damage, Vector3? paintPoint)
        {
            ContactKind = contactKind;
            Position = position;
            CrewId = crewId;
            Damage = damage;
            PaintPoint = paintPoint;
        }
    }

    public enum ThrowEndKind { InFlight, Burst, Water, Outside, Other, Fall, Paint, NoPaint, FieldComplete }

    /// <summary>一次真实投掷。Other 表示没有通用结论，不能显示“未命中”。</summary>
    public readonly struct ThrowFeedbackPayload
    {
        public readonly int Token, CrewId, TeamIndex, Damage, PushOnlyCount, VictimId;
        public readonly WeaponId Weapon;
        public readonly ThrowEndKind End;
        public readonly Vector3? Impact;

        public ThrowFeedbackPayload(int token, int crewId, int teamIndex, WeaponId weapon,
            ThrowEndKind end = ThrowEndKind.InFlight, int damage = 0, int pushOnlyCount = 0, int victimId = -1,
            Vector3? impact = null)
        {
            Token = token;
            CrewId = crewId;
            TeamIndex = teamIndex;
            Weapon = weapon;
            End = end;
            Damage = damage;
            PushOnlyCount = pushOnlyCount;
            VictimId = victimId;
            Impact = impact;
        }
    }

    /// <summary>WeaponProjectileDetonated 载荷。</summary>
    public readonly struct ProjectileDetonatedPayload
    {
        /// <summary>引爆的武器 id。</summary>
        public readonly WeaponId Weapon;

        /// <summary>爆心世界坐标（Unity，y 向上）。</summary>
        public readonly Vector3 Position;

        public ProjectileDetonatedPayload(WeaponId weapon, Vector3 position)
        {
            Weapon = weapon;
            Position = position;
        }
    }
}
