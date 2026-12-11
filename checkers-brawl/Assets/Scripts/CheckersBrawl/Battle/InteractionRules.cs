using CheckersBrawl.Data;
using UnityEngine;

namespace CheckersBrawl.Battle
{
    /// <summary>
    /// 战斗交互状态机的状态（见 <see cref="InteractionRules.Advance"/>）。
    ///
    /// 两态模型（创始人裁决）：自由镜头 ⇄ 选中；选中态内分
    /// 浏览 / 操作中 / 执行中三个子状态。规格唯一出处 =
    /// docs/技术/交互操作契约.md §A；设计意图见 docs/设计/操作与交互.md §2。
    /// </summary>
    public enum InteractionState
    {
        /// <summary>自由镜头：未选中任何单位，拖拽绕焦点转方位观察战场（默认起态；俯角恒 30°）。</summary>
        FreeCamera = 0,

        /// <summary>选中 · 浏览：唯一单位为视野中心（可环绕），等待选择操作。</summary>
        SelectedIdle = 1,

        /// <summary>选中 · 操作中：操作模组激活，相机锁定，等待瞄准/确认。</summary>
        OperationActive = 2,

        /// <summary>执行中：弹体/被抛角色飞行（相机跟随），等待落定。</summary>
        Executing = 3,
    }

    /// <summary>驱动 <see cref="InteractionState"/> 迁移的触发源（由编排层从意图帧翻译）。</summary>
    public enum InteractionTrigger
    {
        /// <summary>无触发。</summary>
        None = 0,

        /// <summary>自由镜头下左键点中己方存活单位。</summary>
        SelectUnit = 1,

        /// <summary>取消选中（Esc / 编排层清理）。</summary>
        Deselect = 2,

        /// <summary>换选中（未行动时点其他己方单位；合法性由 <see cref="CheckersBrawl.Combat.TurnRules.CanSwitchSelection"/> 把关）。</summary>
        SwitchUnit = 3,

        /// <summary>选择操作（点武器格/跳跃）。</summary>
        StartOperation = 4,

        /// <summary>取消操作（Esc）。</summary>
        CancelOperation = 5,

        /// <summary>确认执行（回车/屏幕确认钮）。</summary>
        ConfirmOperation = 6,

        /// <summary>执行落定且行动角色仍有行动（抛自己后 CanShoot 仍在）。</summary>
        SettledCanAct = 7,

        /// <summary>执行落定且无剩余行动（用武器/结束回合），回合推进。</summary>
        SettledDone = 8,

        /// <summary>直接结束回合（end go）。</summary>
        EndGo = 9,
    }

    /// <summary>「居中」按钮的目标来源（<see cref="InteractionRules.ResolveCameraCenterTarget"/> 的结果）。</summary>
    public enum CameraCenterTarget
    {
        /// <summary>没有可居中的单位（焦点保持不动）。</summary>
        None = 0,

        /// <summary>当前选中单位。</summary>
        SelectedUnit = 1,

        /// <summary>当前行动方本回合的行动单位（沿用原 panToCharacter 的选法）。</summary>
        ActingUnit = 2,
    }

    /// <summary>Esc 矩阵的解析结果（对一层退栈动作）。</summary>
    public enum EscAction
    {
        /// <summary>关闭确认弹窗。</summary>
        CloseDialog = 0,

        /// <summary>解除暂停。</summary>
        ResumePause = 1,

        /// <summary>取消操作回浏览（模组参数丢弃）。</summary>
        CancelOperation = 2,

        /// <summary>取消选中回自由镜头。</summary>
        DeselectUnit = 3,

        /// <summary>打开退出本局确认（确认后 GoBack 回上一页；暂停走 P / HUD 暂停钮）。</summary>
        OpenBackConfirm = 4,
    }

    /// <summary>
    /// 两态交互的纯规则层（无头可测）。
    ///
    /// 【分层】本类不引用 MonoBehaviour / GameObject，可在无头验证台直接断言；
    /// 编排薄壳 = <see cref="BattleInteractionController"/>（采样意图 → 翻译触发源 → 调本类 → 应用结果）。
    ///
    /// 【规格出处】docs/技术/交互操作契约.md（改行为先改契约，再动实现，同步测试）。
    /// </summary>
    public static class InteractionRules
    {
        /// <summary>
        /// 状态机一步迁移。纯函数：非法组合一律保持原状态（防御式，编排层负责只发合法触发）。
        /// 迁移表逐条对应交互操作契约 §A 的 T1–T8。
        /// </summary>
        public static InteractionState Advance(InteractionState state, InteractionTrigger trigger)
        {
            switch (state)
            {
                case InteractionState.FreeCamera:
                    if (trigger == InteractionTrigger.SelectUnit)
                        return InteractionState.SelectedIdle;
                    return InteractionState.FreeCamera;

                case InteractionState.SelectedIdle:
                    switch (trigger)
                    {
                        case InteractionTrigger.Deselect:
                        case InteractionTrigger.EndGo:
                            return InteractionState.FreeCamera;
                        case InteractionTrigger.SwitchUnit:
                            return InteractionState.SelectedIdle;   // 换人：状态不变、单位换
                        case InteractionTrigger.StartOperation:
                            return InteractionState.OperationActive;
                        default:
                            return InteractionState.SelectedIdle;
                    }

                case InteractionState.OperationActive:
                    switch (trigger)
                    {
                        case InteractionTrigger.CancelOperation:
                            return InteractionState.SelectedIdle;
                        case InteractionTrigger.ConfirmOperation:
                            return InteractionState.Executing;
                        case InteractionTrigger.Deselect:
                            return InteractionState.FreeCamera;     // 编排层清理（如单位死亡）
                        default:
                            return InteractionState.OperationActive;
                    }

                case InteractionState.Executing:
                    if (trigger == InteractionTrigger.SettledCanAct)
                        return InteractionState.SelectedIdle;
                    if (trigger == InteractionTrigger.SettledDone)
                        return InteractionState.FreeCamera;
                    return InteractionState.Executing;

                default:
                    return InteractionState.FreeCamera;
            }
        }

        /// <summary>
        /// Esc 矩阵解析（唯一裁决表，交互操作契约 §C）：自上而下取第一个命中情形。
        /// 情形由编排层汇总（弹窗开 > 暂停 > 操作中 > 已选中 > 自由镜头），
        /// 本函数按优先级重排后映射——即使编排层传乱序上下文集合也保持裁决序。
        /// </summary>
        public static EscAction ResolveEsc(bool confirmDialogOpen, bool paused, InteractionState state)
        {
            if (confirmDialogOpen)
                return EscAction.CloseDialog;
            if (paused)
                return EscAction.ResumePause;
            if (state == InteractionState.OperationActive)
                return EscAction.CancelOperation;
            if (state == InteractionState.SelectedIdle)
                return EscAction.DeselectUnit;
            return EscAction.OpenBackConfirm;
        }

        /// <summary>该状态是否接受相机 orbit 输入（右键拖拽绕焦点转方位；相机行为契约 #1 的
        /// 纯函数形式）。自由/环绕/操作中三态开放——操作中开放拖拽旋转（创始人裁决：瞄准时
        /// 可观察地形与落点；焦点仍锁定选中单位附近，方位平滑与两态同源），仅执行跟随态封闭。</summary>
        public static bool CameraAcceptsOrbit(InteractionState state)
        {
            return state != InteractionState.Executing;
        }

        /// <summary>该状态是否接受相机平移：自由镜头 / 选中·浏览 / 操作中全开放（操作中在拖拽模式下仅允许中键与方向键平移，落点模式下额外开放 WASD）；执行中封闭。</summary>
        public static bool CameraPanAllowed(InteractionState state)
        {
            return state != InteractionState.Executing;
        }

        /// <summary>该状态是否接受滚轮缩放：自由镜头 / 选中·浏览 / 操作中全开放；执行中不缩放。</summary>
        public static bool CameraZoomAllowed(InteractionState state)
        {
            return state != InteractionState.Executing;
        }

        /// <summary>该状态是否接受「居中」请求（按钮 / 血条方块的显式聚焦）：
        /// 自由镜头 / 选中·浏览 / 操作中开放（瞄准平移后可一键回焦点），仅执行跟随态封闭。</summary>
        public static bool CameraCenterAllowed(InteractionState state)
        {
            return state != InteractionState.Executing;
        }

        /// <summary>该状态是否允许切换「远景模式」：非执行中均可切换。</summary>
        public static bool CameraOverviewAllowed(InteractionState state)
        {
            return state != InteractionState.Executing;
        }

        /// <summary>
        /// 进入操作时是否自动切换为「远景模式」（创始人裁决：部分远距/全图打击类武器自动拉远，
        /// 取消或执行结束自动还原，不干扰玩家手动开启的远景）。
        /// </summary>
        public static bool ShouldAutoOverview(bool isWeapon, WeaponId weaponId)
        {
            if (!isWeapon)
                return false;

            switch (weaponId)
            {
                case WeaponId.ParachuteBomb:
                case WeaponId.Anchor:
                case WeaponId.Seagull:
                case WeaponId.TidalWave:
                case WeaponId.VoodooDoll:
                case WeaponId.Cannon:
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>「居中」目标来源（优先级：选中单位 &gt; 当前回合行动单位）。</summary>
        public static CameraCenterTarget ResolveCameraCenterTarget(bool hasSelectedUnit, bool hasActingUnit)
        {
            if (hasSelectedUnit)
                return CameraCenterTarget.SelectedUnit;
            if (hasActingUnit)
                return CameraCenterTarget.ActingUnit;
            return CameraCenterTarget.None;
        }

        /// <summary>当前是否处于「操作模组激活」态（挂机保护/inactivity 清零的判定口径）。</summary>
        public static bool IsOperationActive(InteractionState state)
        {
            return state == InteractionState.OperationActive;
        }
    }
}
