using System;
using System.Collections.Generic;
using CheckersBrawl.Combat;
using CheckersBrawl.Core;
using CheckersBrawl.Data;
using CheckersBrawl.Roguelike;
using UnityEngine;

namespace CheckersBrawl.Battle
{
    /// <summary>
    /// 战斗模块的跨模块出口（纯静态外观）：**UI → 玩法** 这一段的唯一查询 / 命令口。
    ///
    /// 【架构定位】架构原则「跨模块只走 XxxApi 或事件总线」：战斗 → UI 的通知走
    /// <see cref="BattleEvents"/>，UI → 战斗的请求走 <see cref="BattleUiBridge"/>，
    /// 本类补上剩下的一段——界面读战斗状态、发操作钮命令，一律经本类，
    /// 不再直连 <c>BattleController</c> / <c>TurnManager</c> / <c>BattleInteractionController</c> /
    /// <c>BattleTeam</c> / <c>CrewBase</c> / <c>BattlePause</c> / <c>BattleLayers</c>。
    ///
    /// 【装配注入口】三个战斗对象仍是 <see cref="Bind"/> 显式注入的（场景内序列化接线，
    /// 不做运行期查找）；未注入时查询返回空句柄 / 默认值、命令返回 false，调用方不必判空。
    ///
    /// 【只读句柄】<see cref="BattleUnitView"/> / <see cref="BattleTeamView"/> /
    /// <see cref="BattleSelectionView"/> / <see cref="BattleAimView"/> 是值类型，内部包着活对象：
    /// 属性每次现读、不分配，逐帧读到的永远是当前值。
    ///
    /// 【静态残留】关闭 Domain Reload 时跨播放存活，由唯一入口 <c>Core/GameEntryPoint</c>
    /// 调 <see cref="ResetStatics"/> 清空。
    /// </summary>
    public static class BattleApi
    {
        static BattleController _battle;
        static TurnManager _turnManager;
        static BattleInteractionController _interaction;

        /// <summary>
        /// 注入战斗对象（由持有场景接线的装配持有方在其 Awake 调一次）。
        /// </summary>
        public static void Bind(
            BattleController battle, TurnManager turnManager, BattleInteractionController interaction)
        {
            _battle = battle;
            _turnManager = turnManager;
            _interaction = interaction;
        }

        /// <summary>撤出注入（注入方销毁时调；只撤自己注入的那一组，别把后继者的接线拆掉）。</summary>
        public static void Unbind(
            BattleController battle, TurnManager turnManager, BattleInteractionController interaction)
        {
            if (_battle == battle && _turnManager == turnManager && _interaction == interaction)
                ResetStatics();
        }

        /// <summary>
        /// 句柄有效：只判托管引用，不走 Unity 的 <c>== null</c>（那条路在无头验证台必抛 ECall，
        /// 门面的降级口径就没法无头断言）。单位与战斗对象在整个战斗场景生命周期内不被销毁，
        /// 注入方与读取方同随场景卸载，进入播放 / 再次注入时静态引用清空——两者口径一致。
        /// </summary>
        internal static bool Exists(UnityEngine.Object target)
        {
            return !ReferenceEquals(target, null);
        }

        /// <summary>
        /// 关闭 Domain Reload 时静态引用跨播放存活，进入播放前强制清空
        /// （由唯一入口 <c>Core/GameEntryPoint</c> 调度；序号接在 BattleUiBridge.ResetStatics 之后）。
        /// </summary>
        [GameBootstrap(GameBootstrapPhase.ResetStatics, order: 34)]
        internal static void ResetStatics()
        {
            _battle = null;
            _turnManager = null;
            _interaction = null;
        }

        // ------------------------------------------------------------------
        // 对局 / 回合
        // ------------------------------------------------------------------

        /// <summary>战斗对象已注入（未注入 = 没有对局可读）。</summary>
        public static bool IsBound => Exists(_battle);
        internal static bool HasExitWater => IsBound && _battle.HasExitWater;
        public static bool SetupFailed => IsBound && _battle.SpawnFailed;
        public static bool SupplyReceiptInProgress => IsBound && _battle.Supplies?.Busy == true;
        public static int GullCargoRemaining => IsBound ? _battle.GullCargoRemaining : 0;
        public static bool GullCargoInFlight => IsBound && _battle.IsGullDeliveryActive
            && _battle.CurrentTeam?.AiControlled == false;
        public static bool MayDropGullCargo => IsBound && _battle.CanReleaseGullCargo
            && _battle.CurrentTeam?.AiControlled == false;
        public static bool IsPlayerRunBattle => Exists(_battle) && _battle.IsPlayerRunBattle;
        public static BattleWaystation EnterWaystation() => IsPlayerRunBattle && IsMatchDecided
            ? _battle.VisitStation() : null;
        public static BattleWaystation Waystation => IsBound ? _battle.Station : null;
        public static bool PlayerConcededRun => IsPlayerRunBattle && _battle.PlayerConcededRun;
        public static bool TryConcedePlayerRun() => IsPlayerRunBattle && _battle.TryConcedePlayerRun();
        public static RunObjective Objective => IsPlayerRunBattle ? _battle.Objective : default;
        public static int CrownsLeft => IsPlayerRunBattle ? _battle.CrownsLeft : 0;
        public static bool HasCrown(BattleUnitView unit) =>
            IsPlayerRunBattle && unit.IsValid && _battle.HasCrown(unit.Source);
        /// <summary>本次冒险中该棋子的稳定编号。自由战、热座及蓝方均没有这个编号，返回 0。</summary>
        public static int RunPieceId(BattleUnitView unit) =>
            IsPlayerRunBattle && unit.IsValid ? _battle.RunPieceIdFor(unit.Source) : 0;
        public static bool LostCrown => IsPlayerRunBattle && _battle.LostCrown;

        /// <summary>对局是否已分出胜负（回合管理器与战斗控制器都接上才算）。</summary>
        public static bool IsMatchDecided => Exists(_turnManager) && Exists(_battle) && _battle.IsMatchOver;

        /// <summary>当前行动方；回合尚未开始时 <see cref="BattleTeamView.IsBound"/> 为 false。</summary>
        public static BattleTeamView CurrentTeam => new BattleTeamView(Exists(_turnManager) ? _turnManager.CurrentTeam : null);

        /// <summary>按队伍索引取队伍（0 = 红，1 = 蓝）；未注入时返回未绑定句柄。</summary>
        public static BattleTeamView Team(int teamIndex)
        {
            return new BattleTeamView(Exists(_battle) ? _battle.GetTeam(teamIndex) : null);
        }

        // ------------------------------------------------------------------
        // 选中与操作 / 瞄准读数
        // ------------------------------------------------------------------

        /// <summary>当前选中与交互两态。</summary>
        public static BattleSelectionView Selection => new BattleSelectionView(_interaction);

        /// <summary>当前瞄准读数（操作中逐帧刷新）。</summary>
        public static BattleAimView Aim => new BattleAimView(_interaction);

        /// <summary>只读当前角色的正式瞄准或电脑已排定的起手，不影响行动提交。</summary>
        internal static bool TryReadPawnPreparation(CrewBase actor, out bool throwing, out float yaw, out float effort)
        {
            throwing = false;
            yaw = effort = 0f;
            if (!Exists(actor) || !Exists(_battle) || _battle.IsMatchOver) return false;

            if (Exists(_turnManager) && _turnManager.CurrentTeam?.AiControlled == true)
            {
                if (!_turnManager.TryReadPawnPreparation(actor, out var plan)) return false;
                throwing = plan.Kind == BattleAiActionKind.Shoot;
                var v = plan.Velocity;
                yaw = Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg;
                effort = Mathf.Clamp01(v.magnitude / (throwing ? StandardThrowRules.MaxLaunchSpeed : JumpRules.MaxLaunchSpeed));
                return true;
            }

            if (!Exists(_interaction) || !_interaction.IsOperationActive ||
                _interaction.SelectedCharacter != actor || _interaction.CurrentModule != OperationModuleKind.StandardThrow)
                return false;
            throwing = _interaction.OperationIsWeapon;
            var aim = _interaction.CurrentParams;
            yaw = aim.YawDegrees;
            effort = Mathf.Clamp01(aim.Power);
            return true;
        }

        public static BattleFootingAdvice FootingAdvice(bool forLanding) => Exists(_interaction)
            ? _interaction.FootingAdvice(forLanding) : BattleFootingAdvice.None;

        // ------------------------------------------------------------------
        // 操作钮命令（HUD 的武器格 / 跳跃 / 结束回合 / 发射 / 取消）
        // ------------------------------------------------------------------

        public static Sprite DieIcon(DieKind kind, int frame = 0) =>
            Exists(_battle) ? _battle.ArtFor(kind)?.Icon(frame & 7)
                ?? CheckersBrawl.Visual.DieArtwork.StaticTypeIcon(kind) : null;

        public static IReadOnlyList<WeaponInstanceState> DiceSets =>
            Exists(_interaction) && _interaction.SelectedCharacter is CrewBase crew && crew.CoinThrowsRemaining == 0
                ? _interaction.DiceSets : Array.Empty<WeaponInstanceState>();

        public static WeaponInstanceState CurrentDiceSet =>
            Exists(_interaction) && _interaction.SelectedCharacter is CrewBase crew && crew.CoinThrowsRemaining == 0
                ? _interaction.CurrentSet : null;

        public static int DiceCount(DieKind kind) => CurrentDiceSet?.DiceCount(kind) ?? 0;

        public static bool SwitchDiceSet(int instanceId) =>
            Exists(_interaction) && _interaction.SwitchDiceSet(instanceId);

        public static int PartnerCount(DieChoice first, DieKind kind) =>
            Exists(_battle) ? _battle.PartnerCount(first, kind) : 0;

        public static bool CancelPair() => Exists(_interaction) && _interaction.CancelPair();

        public static bool SelectDie(DieKind kind) => Exists(_interaction) && _interaction.SelectDie(kind);

        public static DieChoice SelectedDie => Exists(_interaction) ? _interaction.SelectedDie : null;

        /// <summary>顶部席位等价于点击自己可行动的棋子；输入、付款与行动后锁定仍归交互控制器。</summary>
        public static bool SelectFromTeamBar(BattleUnitView unit)
        {
            BattleTeamView team = CurrentTeam;
            if (!IsBound || !Exists(_interaction) || !team.IsBound || team.AiControlled || team.IsTurnComplete
                || IsPaused || IsMatchDecided || BattleUiBridge.ConfirmDialogOpen
                || !unit.Alive || unit.TeamIndex != team.TeamIndex || team.IndexOf(unit) < 0)
                return false;
            return _interaction.SelectUnit(unit.Source);
        }

        public static bool SelectWeapon(int weaponId)
        {
            return Exists(_interaction) && _interaction.SelectWeapon((WeaponId)weaponId);
        }

        /// <summary>战斗当前的实际瞄准方式；不等于设置里下一局的默认值。</summary>
        public static void UseConfiguredAim()
        {
            if (Exists(_interaction)) _interaction.UseConfiguredAim();
        }

        public static AimMode BattleAimMode => Exists(_interaction) ? _interaction.ActiveAimMode : AimSettings.Mode;

        /// <summary>对局内切换，与 Q 相同，不消耗动作和物件。</summary>
        public static bool ToggleAimMode() => Exists(_interaction) && _interaction.ToggleAimMode();

        /// <summary>进入「抛自己」操作。</summary>
        public static void SelectThrowSelf()
        {
            if (Exists(_interaction))
                _interaction.SelectThrowSelf();
        }

        /// <summary>本方香蕉已可由下一次战场点按触发，不包含发射当帧和对手回合。</summary>
        public static bool CanClickDetonateBanana => Exists(_battle) && Exists(_interaction) &&
            _interaction.State == InteractionState.Executing && _battle.CanClickDetonateBanana;

        /// <summary>现在是玩家自己的开伞阶段；HUD 可提示短点收伞，长按扇风。</summary>
        public static bool ParasolFanAvailable => Exists(_battle) && _battle.CurrentPlayerParasol?.IsParasolGliding == true;

        public static bool IsFanningParasol => Exists(_battle) && _battle.CurrentPlayerParasol?.IsPlayerFanning == true;

        /// <summary>直接结束本回合。</summary>
        public static void EndGo()
        {
            if (Exists(_interaction))
                _interaction.EndGo();
        }

        /// <summary>确认当前操作（发射）。</summary>
        public static void ConfirmOperation()
        {
            if (Exists(_interaction))
                _interaction.ConfirmOperationFromUi();
        }

        /// <summary>取消当前操作（回到浏览态）。</summary>
        public static void CancelOperation()
        {
            if (Exists(_interaction))
                _interaction.CancelOperation();
        }

        // ------------------------------------------------------------------
        // 暂停状态位（转发 BattlePause）
        // ------------------------------------------------------------------

        /// <summary>战斗是否处于暂停（timeScale=0 + 状态位）。</summary>
        public static bool IsPaused => BattlePause.IsPaused;

        /// <summary>进入暂停。</summary>
        public static void Pause()
        {
            BattlePause.Pause();
        }

        /// <summary>解除暂停。</summary>
        public static void Resume()
        {
            BattlePause.Resume();
        }

        /// <summary>无条件解除暂停（离场兜底：暂停态不许带出战斗场景）。</summary>
        public static void ForceResume()
        {
            BattlePause.ForceResume();
        }

        // ------------------------------------------------------------------
        // 小地图
        // ------------------------------------------------------------------

        /// <summary>小地图相机只渲的关卡陈设层号（<see cref="BattleLayers.MinimapWorld"/>）。</summary>
        public const int MinimapWorldLayer = BattleLayers.MinimapWorld;

        /// <summary>
        /// 收集若干根节点子树下的全部单位（含未激活；同一单位只收一次，保持场景层级顺序）。
        /// 结果追加进 <paramref name="into"/>。
        /// </summary>
        public static void CollectCrewsUnder(IReadOnlyList<Transform> roots, List<BattleUnitView> into)
        {
            if (roots == null || into == null)
                return;

            for (int i = 0; i < roots.Count; i++)
            {
                Transform root = roots[i];
                if (root == null)
                    continue;

                CrewBase[] children = root.GetComponentsInChildren<CrewBase>(includeInactive: true);
                for (int c = 0; c < children.Length; c++)
                {
                    var unit = new BattleUnitView(children[c]);
                    if (unit.IsValid && !into.Contains(unit))
                        into.Add(unit);
                }
            }
        }
    }

    /// <summary>一个战斗单位的只读句柄（属性现读；<see cref="IsValid"/> 为 false 时各属性取默认值）。</summary>
    public readonly struct BattleUnitView : IEquatable<BattleUnitView>
    {
        internal readonly CrewBase Source;

        internal BattleUnitView(CrewBase source)
        {
            Source = source;
        }

        /// <summary>句柄指向一个存活的对象。</summary>
        public bool IsValid => BattleApi.Exists(Source);

        /// <summary>角色 id。</summary>
        public int CrewId => BattleApi.Exists(Source) ? Source.CrewId : -1;

        /// <summary>所属队伍索引（0 = 红，1 = 蓝）。</summary>
        public int TeamIndex => BattleApi.Exists(Source) ? Source.TeamIndex : 0;

        /// <summary>当前生命值。</summary>
        public int Health => BattleApi.Exists(Source) ? Source.Health : 0;

        /// <summary>最大生命值。</summary>
        public int MaxHealth => BattleApi.Exists(Source) ? Source.MaxHealth : 0;

        /// <summary>是否存活。</summary>
        public bool Alive => BattleApi.Exists(Source) && Source.Alive;
        public bool Fell => BattleApi.Exists(Source) && Source.Drowned;

        /// <summary>世界坐标。</summary>
        public Vector3 Position => BattleApi.Exists(Source) ? TransformOf(Source).position : Vector3.zero;

        /// <summary>世界变换（相机对焦等只认 UnityEngine 类型的通道用）。</summary>
        public Transform Focus => BattleApi.Exists(Source) ? TransformOf(Source) : null;

        /// <summary>当前能否「抛自己」。</summary>
        public bool CanThrow => BattleApi.Exists(Source) && Source.CurrentAction.CanThrow;
        public bool CanUseItem => BattleApi.Exists(Source) && Source.CurrentAction.CanShoot;
        public bool CanChangeSelection => BattleApi.Exists(Source) &&
            TurnRules.CanSwitchSelection(Source.CurrentAction);

        // transform 取用单独成方法：无头验证台在「方法体里含 ECall 调用」时连 JIT 都过不去
        //（整条方法抛 SecurityException），隔离后只在本方法被真正调用时才会碰到。
        static Transform TransformOf(CrewBase crew)
        {
            return crew.transform;
        }

        // 实际战斗端修正，而不是整备页面的候选/预订。
        public bool HasExtraJump => BattleApi.Exists(Source) && Source.HasExtraJump;
        public bool ReducesKnockback => BattleApi.Exists(Source) && Source.ReducesKnockback;

        /// <summary>该武器是否在库存里。</summary>
        public bool OwnsWeapon(int weaponId)
        {
            return BattleApi.Exists(Source) && Source.Inventory != null && Source.Inventory.Contains((WeaponId)weaponId);
        }

        /// <summary>所有同类槽的剩余使用次数合计；无限道具不显示虚假的有限数量。</summary>
        public int RemainingUses(WeaponId id) =>
            BattleApi.Exists(Source) && Source.Inventory != null ? Source.Inventory.CountUses(id) : 0;

        /// <summary>未激活的金币份数，以及激活后仍可投的枚数。两者不叠加。</summary>
        public int CoinPacks => BattleApi.Exists(Source) && Source.Inventory != null ? Source.Inventory.CoinPackCount : 0;
        public int CoinThrowsRemaining => BattleApi.Exists(Source) ? Source.CoinThrowsRemaining : 0;

        /// <summary>当前金币组下一次瞄准时可用的枚数（包含所在次出手）。</summary>
        public int CoinAimCount => CoinThrowsRemaining > 0 ? CoinThrowsRemaining :
            (BattleApi.Exists(Source) && Source.Inventory != null ? Source.Inventory.EquippedCoinPackShots : 0);

        /// <summary>当前装备的武器 id（未装备返回 false）。</summary>
        public bool TryGetEquippedWeapon(out int weaponId)
        {
            weaponId = -1;
            if (Source == null || Source.Inventory == null)
                return false;

            bool equipped = Source.Inventory.TryGetEquipped(out WeaponId id);
            weaponId = (int)id;
            return equipped;
        }

        /// <summary>该武器占用的第一个库存槽位（没有返回 false）。</summary>
        public bool TryGetWeaponSlot(int weaponId, out BattleWeaponSlotView slot)
        {
            slot = default;
            if (Source == null || Source.Inventory == null)
                return false;

            int index = Source.Inventory.FirstIndexOf((WeaponId)weaponId);
            if (index < 0)
                return false;

            slot = new BattleWeaponSlotView(index, Source.Inventory.IsInfiniteAt(index),
                Source.Inventory.UsesRemainingAt(index));
            return true;
        }

        public bool Equals(BattleUnitView other)
        {
            return ReferenceEquals(Source, other.Source);
        }

        public override bool Equals(object obj)
        {
            return obj is BattleUnitView other && Equals(other);
        }

        public override int GetHashCode()
        {
            return BattleApi.Exists(Source) ? Source.GetInstanceID() : 0;
        }
    }

    /// <summary>单位库存里的一个武器槽（只读快照）。</summary>
    public readonly struct BattleWeaponSlotView
    {
        internal BattleWeaponSlotView(int index, bool infinite, int usesRemaining)
        {
            Index = index;
            Infinite = infinite;
            UsesRemaining = usesRemaining;
        }

        /// <summary>槽位下标。</summary>
        public int Index { get; }

        /// <summary>无限武器。</summary>
        public bool Infinite { get; }

        /// <summary>剩余可用次数（无限武器为 <see cref="int.MaxValue"/>）。</summary>
        public int UsesRemaining { get; }
    }

    /// <summary>一支队伍的只读句柄（属性现读）。</summary>
    public readonly struct BattleTeamView
    {
        internal readonly BattleTeam Source;

        internal BattleTeamView(BattleTeam source)
        {
            Source = source;
        }

        /// <summary>句柄指向一支队伍（回合未开始 / 未注入时为 false）。</summary>
        public bool IsBound => Source != null;

        /// <summary>队伍索引（0 = 红，1 = 蓝）。</summary>
        public int TeamIndex => Source != null ? Source.TeamIndex : 0;

        /// <summary>是否由 AI 控制（界面只对人类队弹操作菜单）。</summary>
        public bool AiControlled => Source != null && Source.AiControlled;
        public bool IsTurnComplete => Source != null && Source.IsTurnComplete;

        /// <summary>队员数。</summary>
        public int UnitCount => Source != null ? Source.Characters.Count : 0;

        /// <summary>按编队顺序取队员；越界或空位返回无效句柄。</summary>
        public BattleUnitView UnitAt(int index)
        {
            IReadOnlyList<CrewBase> characters = Source != null ? Source.Characters : null;
            return characters != null && index >= 0 && index < characters.Count
                ? new BattleUnitView(characters[index])
                : default;
        }

        /// <summary>单位在编队里的下标；不在本队返回 -1。</summary>
        public int IndexOf(BattleUnitView unit)
        {
            return Source != null ? Source.IndexOf(unit.Source) : -1;
        }
    }

    /// <summary>当前选中与交互两态的只读句柄（属性现读）。</summary>
    public readonly struct BattleSelectionView
    {
        internal readonly BattleInteractionController Source;

        internal BattleSelectionView(BattleInteractionController source)
        {
            Source = source;
        }

        /// <summary>交互控制器已注入。</summary>
        public bool IsBound => BattleApi.Exists(Source);

        /// <summary>有选中单位且处于浏览态（操作菜单该弹出）。</summary>
        public bool IsSelectedIdle => BattleApi.Exists(Source) && Source.State == InteractionState.SelectedIdle;

        /// <summary>操作中（瞄准 / 参数读数该刷新）。</summary>
        public bool IsOperationActive => BattleApi.Exists(Source) && Source.IsOperationActive;
        public bool IsExecuting => BattleApi.Exists(Source) && Source.State == InteractionState.Executing;

        /// <summary>有选中单位。</summary>
        public bool HasUnit => BattleApi.Exists(Source) && Source.SelectedCharacter != null;

        /// <summary>选中单位（无选中 = 无效句柄）。</summary>
        public BattleUnitView Unit => new BattleUnitView(BattleApi.Exists(Source) ? Source.SelectedCharacter : null);
    }

    /// <summary>瞄准读数的只读句柄（属性现读；未注入时全为默认值）。</summary>
    public readonly struct BattleAimView
    {
        internal readonly BattleInteractionController Source;

        internal BattleAimView(BattleInteractionController source)
        {
            Source = source;
        }

        // 棋盘类指令没有出手角度；面板只读现场，不另做一份判定。
        public bool IsPlacement => BattleApi.Exists(Source) && Source.IsPlacementActive;
        public bool IsField => BattleApi.Exists(Source) && Source.CurrentModule == OperationModuleKind.FieldTarget;
        public bool IsLineLaunch => BattleApi.Exists(Source) && Source.CurrentModule == OperationModuleKind.LineLaunch;
        public bool IsWeapon => BattleApi.Exists(Source) && Source.OperationIsWeapon;
        public bool WaitingForPawn => IsField && Source.CurrentWeaponId == WeaponId.VoodooDoll && !Source.DollTargetLocked;
        public bool TargetValid => IsPlacement ? Source.HasValidPlacementTarget : IsField && Source.FieldTargetValid;
        public int PiecesLeft => IsPlacement ? Source.PlacementRemaining : 0;
        public bool HasPlaced => IsPlacement && Source.HasCommittedPlacement;
        public WeaponId Weapon => BattleApi.Exists(Source) ? Source.CurrentWeaponId : default;
        public int AnchorFriendlies => BattleApi.Exists(Source) ? Source.AnchorFriendlies : 0;

        /// <summary>瞄准点水平距离（米）。</summary>
        public float HorizontalDistance => BattleApi.Exists(Source) ? Source.AimHorizontalDistance : 0f;

        /// <summary>瞄准点相对高差（米）。</summary>
        public float HeightDelta => BattleApi.Exists(Source) ? Source.AimHeightDelta : 0f;

        /// <summary>瞄准点被夹到射程边界。</summary>
        public bool TargetClamped => BattleApi.Exists(Source) && Source.AimTargetClamped;

        /// <summary>弹道中途被遮挡。</summary>
        public bool PathObstructed => BattleApi.Exists(Source) && Source.AimPathObstructed;

        /// <summary>预计落点是水面。</summary>
        public bool ImpactIsWater => HitsExitPlane && BattleApi.HasExitWater;
        public bool ImpactIsFall => HitsExitPlane && !BattleApi.HasExitWater;
        bool HitsExitPlane => BattleApi.Exists(Source) && Source.AimImpactHit.Kind == BallisticHitKind.Water;

        /// <summary>当前角度 / 力度参数（角度·力度模式的读数来源）。</summary>
        public ThrowParams Params => BattleApi.Exists(Source) ? Source.CurrentParams : default;
    }
}
