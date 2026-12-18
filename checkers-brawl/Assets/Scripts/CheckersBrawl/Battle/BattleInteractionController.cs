using System;
using System.Collections.Generic;
using CheckersBrawl.Core;
using CheckersBrawl.Combat;
using CheckersBrawl.Data;
using CheckersBrawl.Roguelike;
using CheckersBrawl.Rendering.Pixelart;
using UnityEngine;
using UnityEngine.EventSystems;

namespace CheckersBrawl.Battle
{
    /// <summary>
    /// 战斗交互编排薄壳（两态状态机的持有者）。
    ///
    /// 【职责】每帧采样一次 <see cref="BattleInputReader"/>（战斗键位唯一采样点；Esc 由
    /// <see cref="EscapeRouter"/> 统一采样后经 <see cref="HandleEscape"/> 进入本控制器），
    /// 把意图翻译成 <see cref="InteractionTrigger"/> 交给纯规则 <see cref="InteractionRules"/> 迁移，
    /// 然后应用结果：点选/换人/取消（选中域）、操作模组的激活/瞄准/确认/取消（操作域）、
    /// 执行落定分流（回合经济域）。
    /// 规格唯一出处 = docs/技术/交互操作契约.md；设计意图见 docs/设计/操作与交互.md。
    ///
    /// 【操作模组】现役 = 标准投掷（<see cref="StandardThrowRules"/> 三参数）；专用模组（轨道轰炸等）
    /// 按「新增模组规则类 + 此处分派」接入，不改状态机（交互操作契约 §F）。
    ///
    /// 【与相机】相机驱动拉取本控制器的 <see cref="State"/> / <see cref="SelectedTarget"/> /
    /// <see cref="LastIntent"/> 决定自身模式（FreeOrbit / FreeOrbit / OpLock / Follow）——拉模型，无帧序依赖。
    ///
    /// 【挂机保护】操作中（<see cref="IsOperationActive"/>）计入 <c>BattleController.IsAnythingActive</c>，
    /// 回合推进器的 inactivity 清零（契约不变量 5）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed partial class BattleInteractionController : MonoBehaviour, IEscapeHandler
    {
        [Header("组装引用（场景内直连）")]
        [SerializeField] Camera battleCamera;
        [SerializeField] BattleController battle;
        [SerializeField] BattleCameraDriver cameraDriver;
        // 抛物线指示器（在役）：BattleRig 的 trajectory 引用在位，瞄准期 Show/逐帧重建/失焦 Hide。
        [SerializeField] TrajectoryPreview trajectory;

        BattleInputReader _input;
        BattleIntentFrame _intent;
        AimMode? _battleAimOverride;

        /// <summary>当前对局实际控制方式，可在瞄准中切换而不覆盖设置中的起始方式。</summary>
        public AimMode ActiveAimMode => _battleAimOverride ?? AimSettings.Mode;

        public bool ToggleAimMode()
        {
            if (battle == null || battle.IsMatchOver || BattlePause.IsPaused || BattleUiBridge.ConfirmDialogOpen
                || WaitingForReceipt || _state == InteractionState.Executing
                || (_state == InteractionState.OperationActive && _opModule != OperationModuleKind.StandardThrow))
                return false;
            _battleAimOverride = AimModeRules.Toggle(ActiveAimMode);
            InvalidateAimPreview();
            return true;
        }

        internal void UseConfiguredAim()
        {
            _battleAimOverride = null;
            if (_opModule == OperationModuleKind.StandardThrow)
                InvalidateAimPreview();
        }

        void InvalidateAimPreview()
        {
            _pointAnchor = default;
            _hasAim = false;
            _aimClamped = false;
            _aimObstructed = false;
            if (trajectory != null) trajectory.Hide();
        }

        InteractionState _state = InteractionState.FreeCamera;
        CrewBase _selected;
        CrewBase _hovered;

        // 操作模组状态由武器路由选择。
        bool _opIsWeapon;
        WeaponId _opWeapon;
        readonly List<WeaponInstanceState> _sets = new List<WeaponInstanceState>();
        internal IReadOnlyList<WeaponInstanceState> DiceSets => _sets;
        internal WeaponInstanceState CurrentSet { get; private set; }

        void RefreshSets()
        {
            battle.CollectDiceSets(_selected, _sets);
            if (CurrentSet != null && _sets.Contains(CurrentSet)) return;
            CurrentSet = _sets.Find(set => set.CanPair) ?? (_sets.Count == 0 ? null : _sets[0]);
        }

        internal bool SwitchDiceSet(int instanceId)
        {
            if (WaitingForReceipt) return false;
            if (_state != InteractionState.SelectedIdle || _selected == null || !_selected.Alive || _die != null
                || _selected.CoinThrowsRemaining > 0)
                return false;
            var next = _sets.Find(set => set.InstanceId == instanceId);
            if (next == null || next.AmmoRemaining <= 0) return false;
            CurrentSet = next;
            EventBus.Publish(BattleEvents.SelectionChanged, new SelectionChangedPayload(_selected.CrewId, true));
            return true;
        }

        DieChoice _die;
        internal DieChoice SelectedDie => _die;

        internal bool SelectDie(DieKind kind)
        {
            if (WaitingForReceipt) return false;
            if (_state != InteractionState.SelectedIdle || _selected == null || !_selected.Alive
                || !_selected.CurrentAction.CanShoot || battle == null)
                return false;

            if (_die != null && _die.NeedsPartner)
            {
                if (!battle.TryPairDie(_die, kind, out var pair)) return false;
                _die = pair;
            }
            else
            {
                if (CurrentSet == null || !battle.TrySelectDie(_selected, kind, CurrentSet.InstanceId, out _die)) return false;
                if (_die.NeedsPartner)
                {
                    EventBus.Publish(BattleEvents.SelectionChanged, new SelectionChangedPayload(_selected.CrewId, true));
                    return true;
                }
            }

            _selected.Inventory.Unequip();
            _opIsWeapon = true;
            _opWeapon = WeaponId.PiecesOfEight;
            _opModule = OperationModuleKind.StandardThrow;
            BeginOperation();
            return true;
        }

        internal bool CancelPair()
        {
            if (_die == null || !_die.NeedsPartner || _selected == null) return false;
            ClearDie();
            EventBus.Publish(BattleEvents.SelectionChanged, new SelectionChangedPayload(_selected.CrewId, true));
            return true;
        }

        void ClearDie()
        {
            RoguelikeRunApi.CancelDie(_die);
            _die = null;
        }
        OperationModuleKind _opModule = OperationModuleKind.StandardThrow;
        ThrowParams _params;
        PlaceParams _placeParams;
        LineLaunchParams _lineParams;

        // 落点选择式瞄准的当前解（Point 模式逐帧刷新；Drag 模式不消费）。
        readonly Vector3[] _pointAimSamples = new Vector3[StandardThrowRules.PreviewMaxSteps];
        PointAimAnchor _pointAnchor;
        PointAimSurface _requestedAim;
        Vector3 _aimOrigin;
        bool _wasNavigatingWhileAiming;
        Vector3 _aimVelocity;
        Vector3 _aimPoint;
        bool _aimClamped;
        bool _hasAim;
        BallisticHit _aimHit = BallisticHit.None;
        float _aimHorizontalDistance;
        float _aimHeightDelta;
        float _aimFlightSeconds;
        bool _aimObstructed;

        /// <summary>当前交互状态（相机驱动据此分派模式）。</summary>
        public InteractionState State => _state;

        bool WaitingForReceipt => battle != null && battle.Supplies?.Busy == true;

        /// <summary>当前选中角色（无则 null）。</summary>
        public CrewBase SelectedCharacter => _selected;

        /// <summary>选中单位的 Transform（相机环绕目标；无则 null）。</summary>
        public Transform SelectedTarget => _selected != null ? _selected.transform : null;

        readonly List<Vector3> _footingEnemies = new List<Vector3>(8);
        int _footingFrame = -16;
        CrewBase _footingActor;
        Vector3 _footingCenter;
        BattleFootingAdvice _footingAdvice;

        internal BattleFootingAdvice FootingAdvice(bool forLanding)
        {
            CrewBase actor = _selected;
            if (actor == null || !actor.Alive || battle == null || battle.IsMatchOver)
                return BattleFootingAdvice.None;
            if (forLanding
                ? !IsOperationActive || _opIsWeapon || _opModule != OperationModuleKind.StandardThrow ||
                  (_aimHit.Kind != BallisticHitKind.Floor && _aimHit.Kind != BallisticHitKind.Obstacle) ||
                  _aimHit.Normal.y < .55f
                : _state != InteractionState.SelectedIdle || !actor.IsGrounded || !actor.CurrentAction.CanThrow)
                return BattleFootingAdvice.None;

            Vector3 center = forLanding ? _aimHit.Point : actor.PhysicsCenter;
            // Camera motion doesn't alter this position. Refresh nearby pieces at a bounded cadence while hovering.
            if (_footingActor == actor && (_footingCenter - center).sqrMagnitude < .0225f &&
                Time.frameCount - _footingFrame < 4)
                return _footingAdvice;
            _footingFrame = Time.frameCount;
            _footingActor = actor;
            _footingCenter = center;
            _footingAdvice = AssessFooting(actor, center);
            return _footingAdvice;
        }

        BattleFootingAdvice AssessFooting(CrewBase actor, Vector3 center)
        {
            BattlePhysicsWorld world = battle.PhysicsWorld;
            _footingEnemies.Clear();
            CrewBase anchorCarrier = null;
            foreach (CrewBase pawn in battle.AllCrews)
            {
                if (pawn == null || !pawn.Alive || pawn.TeamIndex == actor.TeamIndex) continue;
                _footingEnemies.Add(pawn.transform.position);
                if (pawn.Inventory?.Contains(WeaponId.Anchor) == true) anchorCarrier = pawn;
            }
            // 普通首局封闭台面也可能因四枚挤作一团而一手掉大半血；只提示确实存在的同层落圈。
            if (anchorCarrier != null && battle.TryPreviewFieldWeapon(anchorCarrier, WeaponId.Anchor, center, out var zone)
                && FieldWeaponRules.IntersectsAnchor(zone, center, actor.WorldHalfExtents))
            {
                int allies = 0;
                foreach (CrewBase pawn in battle.AllCrews)
                    if (pawn != null && pawn != actor && pawn.Alive && pawn.TeamIndex == actor.TeamIndex &&
                        FieldWeaponRules.IntersectsAnchor(zone, pawn.PhysicsCenter, pawn.WorldHalfExtents) && ++allies >= 2)
                        return BattleFootingAdvice.SharedImpact;
            }
            return BattleAiTacticalTerrain.At(world, center, actor.WorldHalfExtents, _footingEnemies).Value >=
                BattleAiTacticalTerrain.NoticeableExposure ? BattleFootingAdvice.ExposedEdge : BattleFootingAdvice.None;
        }

        /// <summary>操作模组是否激活（挂机保护口径：契约不变量 5）。</summary>
        public bool IsOperationActive => _state == InteractionState.OperationActive;

        /// <summary>标准投掷模组当前参数（HUD 读数用；非操作中为上次残留，消费方自查状态）。</summary>
        public ThrowParams CurrentParams => _params;

        /// <summary>落点模式当前目标是否被射程夹取（准星/读数提示用）。</summary>
        public bool AimTargetClamped => _aimClamped;

        /// <summary>落点模式当前目标世界点（调试/出图用；Drag 模式为上次残留）。</summary>
        public Vector3 AimTarget => _aimPoint;

        /// <summary>当前操作模组（参数面板/状态钮按它分派读数形态；骨架槽占位可用）。</summary>
        public OperationModuleKind CurrentModule => _opModule;

        FieldWeaponView _fieldCursor;
        Vector3 _fieldPointer;
        float _waveTrim;
        GullCourierView _gullCursor;
        CrewBase _dollTarget;
        /// <summary>第一阶段已锁敌棋；第二阶段仍需合法目的地并单独确认。</summary>
        public bool DollTargetLocked => _dollTarget != null;
        public Vector3? ReviewDollPickerWorldPoint { get; set; }
        /// <summary>当前场地瞄点可确认；射程外、无支撑或被崖挡时不扣库存。</summary>
        public bool FieldTargetValid { get; private set; }

        int _fieldFriendlyHits;
        public int AnchorFriendlies => IsOperationActive && FieldTargetValid && _opWeapon == WeaponId.Anchor
            ? _fieldFriendlyHits : 0;

        /// <summary>放置模组当前参数（仅 <see cref="OperationModuleKind.Place"/> 激活时有效）。</summary>
        public PlaceParams CurrentPlaceParams => _placeParams;

        /// <summary>直线发射模组当前参数（仅 <see cref="OperationModuleKind.LineLaunch"/> 激活时有效）。</summary>
        public LineLaunchParams CurrentLineLaunchParams => _lineParams;

        /// <summary>本帧采样的意图帧（相机驱动在 LateUpdate 拉取——所有 Update 已跑完，无帧序竞态）。</summary>
        public BattleIntentFrame LastIntent => _intent;

        /// <summary>当前操作是否为武器操作（false = 跳跃/抛自己）。</summary>
        public bool OperationIsWeapon => _opIsWeapon;

        /// <summary>当前操作武器 id（仅 OperationIsWeapon=true 时有效）。</summary>
        public WeaponId CurrentWeaponId => _opWeapon;

        /// <summary>预测轨迹末次碰撞结果（HUD 与调试读数用）。</summary>
        public BallisticHit AimImpactHit => _aimHit;

        /// <summary>摄影与 HUD 读同一个实际画出的落圈位置，不拿障碍外侧的碰撞中心代替。</summary>
        internal Vector3 AimContact => _aimHit.Kind != BallisticHitKind.None && trajectory != null
            ? trajectory.ImpactMarkerPoint : _aimPoint;

        /// <summary>当前预测落点相对出手的水平距离（米）。</summary>
        public float AimHorizontalDistance => _aimHorizontalDistance;

        /// <summary>当前预测落点相对起点的高度差（米）。</summary>
        public float AimHeightDelta => _aimHeightDelta;

        /// <summary>当前预测滞空时长（秒）。</summary>
        public float AimFlightSeconds => _aimFlightSeconds;

        /// <summary>路径是否被墙体/障碍物提前阻挡（落点明显短于光标目标）。</summary>
        public bool AimPathObstructed => _aimObstructed;

        /// <summary>自动化/预览验收用的世界坐标目标覆写（默认 null，不干预实机鼠标拾取）。</summary>
        public Vector3? ReviewPointAimWorldTarget { get; set; }

        /// <summary>PlayMode 替换鼠标坐标但走真实相机、射线与生产交互。</summary>
        public Vector2? ReviewPointAimScreenPosition { get; set; }

        /// <summary>原生无头验收可替代本地鼠标采样，但仍由生产 UI 射线和标准投掷模组消费。</summary>
        public BattleIntentFrame? ReviewStandardAimInput { get; set; }

        /// <summary>当前操作在落点显示的作用范围半径（米；爆炸半径或跳跃落足圈）。</summary>
        public float CurrentBlastRadiusMeters
        {
            get
            {
                if (_opModule == OperationModuleKind.FieldTarget || IsPlacementActive) return 0f;
                if (!_opIsWeapon) return .65f;
                if (_opWeapon == WeaponId.Boulder || _opWeapon == WeaponId.RumBottle || _opWeapon == WeaponId.CherryBomb) return 0f;
                if (_opWeapon == WeaponId.Mine) return ProjectileTriggerRules.ProximityRadiusUnits;
                return LevelGeometry.PixelsToUnits(ExplosionResolver.Radius(SelectedExplosionSize()));
            }
        }

        /// <summary>
        /// 预览圈与实弹结算同源：取所选武器的爆炸尺寸，无爆炸的武器回落标准炸弹
        /// （判据见 <see cref="ProjectileTriggerRules.ResolveExplosionParams"/>）。
        /// </summary>
        float SelectedExplosionSize()
        {
            if (!WeaponCatalog.TryGet(_opWeapon, out WeaponStats stats))
                return StandardBombRules.ExplosionSize;

            ProjectileTriggerRules.ResolveExplosionParams(stats, out float size, out _);
            return size;
        }

        /// <summary>操作中是否占用 W/S/A/D 作为模组输入（此时平移让位给方向键与中键）。</summary>
        public bool ConsumesWasdForOperation =>
            _state == InteractionState.OperationActive
            && ((_opModule == OperationModuleKind.StandardThrow && !AimModeRules.IsPoint(ActiveAimMode))
                || _opModule == OperationModuleKind.LineLaunch
                || (_opIsWeapon && _opWeapon == WeaponId.TidalWave));

        void Awake()
        {
            if (battleCamera == null)
                battleCamera = Camera.main;

            _input = GetComponent<BattleInputReader>();
            if (_input == null)
                _input = gameObject.AddComponent<BattleInputReader>();
            GroundingRiskCue.Attach(this, battle, battleCamera, cameraDriver);
        }

        void OnEnable()
        {
            EscapeRouter.Register(this);
            EventBus.Subscribe(BattleEvents.BattleStarted, OnBattleStarted);
            EventBus.Subscribe(BattleEvents.TurnEnded, OnTurnEnded);
        }

        void OnDisable()
        {
            EscapeRouter.Unregister(this);
            EventBus.Unsubscribe(BattleEvents.BattleStarted, OnBattleStarted);
            EventBus.Unsubscribe(BattleEvents.TurnEnded, OnTurnEnded);
            ResetAll();
        }

        void OnDestroy() => DisposePlacementGuide();

        // ------------------------------------------------------------------
        // Esc 处理层（EscapeRouter 优先级 100）
        // ------------------------------------------------------------------

        /// <summary>战斗矩阵：高于调试场兜底，低于菜单浮层。</summary>
        public int EscapePriority => 100;

        public bool HandleEscape()
        {
            // 故障返回不能依赖可能尚未装配的镜头、对局结束标志或不存在的结算窗。
            if (battle != null && battle.SpawnFailed)
            {
                SceneLoader.Instance?.TryLeaveFailedBattle();
                return true;
            }
            if (battle == null || battleCamera == null)
                return false;

            EscAction action = InteractionRules.ResolveEsc(
                BattleUiBridge.ConfirmDialogOpen, BattlePause.IsPaused, _state);

            // 对局已结束：结算面板自己管返回，C5 的退出确认不再叠加（C1–C4 照旧）。
            if (action == EscAction.OpenBackConfirm && battle.IsMatchOver)
                return true;

            switch (action)
            {
                case EscAction.CloseDialog:
                    BattleUiBridge.RequestCloseDialog();
                    break;
                case EscAction.ResumePause:
                    BattleUiBridge.RequestResumePause();
                    break;
                case EscAction.CancelOperation:
                    CancelOperation();
                    break;
                case EscAction.DeselectUnit:
                    if (!CancelPair()) Deselect();
                    break;
                case EscAction.OpenBackConfirm:
                    BattleUiBridge.RequestBackConfirm();
                    break;
            }

            return true;
        }

        void Update()
        {
            if (battle == null || battleCamera == null)
                return;

            _intent = _state == InteractionState.OperationActive && _opModule == OperationModuleKind.StandardThrow
                && ReviewStandardAimInput.HasValue ? ReviewStandardAimInput.Value : _input.Sample();
            if (battle.Station != null)
            {
                BattleIntentFrame stationIntent = ReviewExecutingPointer ?? _intent;
                if (stationIntent.PausePressed) BattleUiBridge.RequestOpenPause();
                else if (!BattlePause.IsPaused && stationIntent.PrimaryPressed)
                {
                    // 直接按本次点击像素做 UGUI 命中，避免同帧移入景窗仍把上一帧的空白当跳点。
                    Vector2 pointer = stationIntent.PointerScreenPosition;
                    if (EventSystem.current != null)
                    {
                        var hits = new List<RaycastResult>();
                        EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current)
                            { position = pointer }, hits);
                        foreach (var hit in hits)
                            if (hit.gameObject.GetComponentInParent<Canvas>() != null) return;
                    }
                    var point = PixelScaleContract.ZoomToView(pointer, battleCamera.pixelRect.center,
                        Mathf.Max(1f, PixelartZoom.Current));
                    battle.Station.JumpAt(battleCamera.ScreenPointToRay(point));
                }
                return;
            }

            // P = 全局暂停键（唯一的开暂停入口；对局结束的守卫在 HUD 的 OpenPause 内）。
            // 退出确认弹窗开着时忽略 P：弹窗叠在暂停面板之上，此刻解除暂停会让确认框悬在
            // 恢复运转的战局上；弹窗未叠在暂停上时开暂停则会让两个模态叠在一起。
            if (_intent.PausePressed && !BattleUiBridge.ConfirmDialogOpen)
                TogglePause();

            // 暂停中：P 之外冻结一切玩法输入（Esc 由 EscapeRouter 在暂停层解析为恢复）。
            if (BattlePause.IsPaused || WaitingForReceipt)
            {
                ClearParasolInput();
                SetHoverTarget(null);
                return;
            }

            if (_intent.AimModeTogglePressed) ToggleAimMode();

            if (_intent.OverviewTogglePressed && InteractionRules.CameraOverviewAllowed(_state))
                EventBus.Publish(BattleEvents.CameraOverviewToggleRequested);

            switch (_state)
            {
                case InteractionState.FreeCamera:
                case InteractionState.SelectedIdle:
                    HandleSelectionInput();
                    break;
                case InteractionState.OperationActive:
                    HandleOperation();
                    break;
                case InteractionState.Executing:
                    HandleExecutingPointer(ReviewExecutingPointer ?? _intent,
                        !ReviewExecutingPointer.HasValue && IsPointerOverUi());
                    HandleExecuting();
                    break;
            }

            UpdateHover();
        }

        // ------------------------------------------------------------------
        // 选中域（自由镜头 / 浏览）
        // ------------------------------------------------------------------

        /// <summary>左键点选（自由镜头与浏览共用：选中 / 换人；点空白无操作——取消只走 Esc，契约 §B）。</summary>
        void HandleSelectionInput()
        {
            if (!_intent.PrimaryPressed || IsPointerOverUi())
                return;

            CrewBase picked = PickTeamCharacter(_intent.PointerScreenPosition);
            SelectUnit(picked);
        }

        /// <summary>通过状态机正式选中指定己方单位（点击拾取与自动化演示共用）。</summary>
        public bool SelectUnit(CrewBase picked)
        {
            if (WaitingForReceipt) return false;
            if (picked == null || picked == _selected)
                return false;
            if (_state != InteractionState.FreeCamera && _state != InteractionState.SelectedIdle)
                return false;

            // 换人合法性由队伍规则把关（未行动可换、动作后锁定——TurnRules.CanSwitchSelection）。
            if (!battle.SelectCharacter(picked))
                return false;

            int oldId = _selected != null ? _selected.CrewId : -1;
            bool wasSelected = _selected != null;
            if (wasSelected)
                _selected.Inventory.Unequip();

            ClearDie();
            _selected = picked;
            RefreshSets();
            _state = InteractionRules.Advance(
                _state, wasSelected ? InteractionTrigger.SwitchUnit : InteractionTrigger.SelectUnit);

            if (wasSelected)
                EventBus.Publish(BattleEvents.SelectionChanged, new SelectionChangedPayload(oldId, false));
            EventBus.Publish(BattleEvents.SelectionChanged,
                new SelectionChangedPayload(picked.CrewId, true));
            return true;
        }

        /// <summary>取消选中（Esc 矩阵 C4 / 回合推进清理）。</summary>
        void Deselect()
        {
            ForgetFieldTarget();
            ClearDie();
            if (_selected == null)
                return;

            EventBus.Publish(BattleEvents.SelectionChanged,
                new SelectionChangedPayload(_selected.CrewId, false));
            _selected = null;
            _state = InteractionRules.Advance(_state, InteractionTrigger.Deselect);
            if (trajectory != null)
                trajectory.Hide();
        }

        // ------------------------------------------------------------------
        // 操作域（标准投掷模组）
        // ------------------------------------------------------------------

        /// <summary>
        /// HUD 入口：选择武器 → 查 <see cref="OperationModuleRegistry"/> 路由进入该武器的操作模组
        /// 装备库存里的该武器并激活模组；未选中/已行动（CanShoot=false）/库存没有 → false。
        /// </summary>
        public bool SelectWeapon(WeaponId weapon)
        {
            return SelectWeaponForModule(weapon, OperationModuleRegistry.ModuleFor(weapon));
        }

        /// <summary>
        /// 显式模组入口（放置类武器必须使用真实部署；未成型的调试模组另行走入口）。
        /// </summary>
        public bool SelectWeaponForModule(WeaponId weapon, OperationModuleKind module)
        {
            if (WaitingForReceipt) return false;
            if (_state != InteractionState.SelectedIdle || _selected == null || !_selected.Alive)
                return false;
            if (!_selected.CurrentAction.CanShoot)
                return false;

            if (weapon == WeaponId.PiecesOfEight && module != OperationModuleKind.StandardThrow) return false;
            if (PlaceModuleRules.Supports(weapon) != (module == OperationModuleKind.Place)) return false;

            if (!_selected.Inventory.EquipFirst(weapon))
                return false;

            ClearDie();
            _opIsWeapon = true;
            _opWeapon = weapon;
            _waveTrim = 0f;
            _opModule = FieldWeaponRules.Handles(weapon) ? OperationModuleKind.FieldTarget : module;
            BeginOperation();
            return true;
        }

        /// <summary>HUD 入口：选择"跳跃"（抛自己）→ 进入标准投掷操作。本回合已抛过 → false。</summary>
        public bool SelectThrowSelf()
        {
            if (WaitingForReceipt) return false;
            if (_state != InteractionState.SelectedIdle || _selected == null || !_selected.Alive)
                return false;
            if (!_selected.CurrentAction.CanThrow)
                return false;

            ClearDie();
            _selected.Inventory.Unequip();
            _opIsWeapon = false;
            _opWeapon = (WeaponId)(-1);
            _opModule = OperationModuleKind.StandardThrow;
            BeginOperation();
            return true;
        }

        void BeginOperation()
        {
            ResetPlacement();
            // 方向角以玩家正对方向起步（契约 §B10）：取相机当前朝向的世界方位角。
            float yaw = cameraDriver != null ? cameraDriver.FocusYawDegrees : 0f;
            _params = StandardThrowRules.Initial(yaw);
            _placeParams = PlaceModuleRules.Initial(_selected.transform.position, yaw);
            _lineParams = LineLaunchModuleRules.Initial(yaw);
            _pointAnchor = default;
            _wasNavigatingWhileAiming = false;
            _aimVelocity = Vector3.zero;
            _aimPoint = Vector3.zero;
            _aimClamped = false;
            _hasAim = false;
            _aimHit = BallisticHit.None;
            _aimHorizontalDistance = 0f;
            _aimHeightDelta = 0f;
            _aimFlightSeconds = 0f;
            _aimObstructed = false;
            ForgetFieldTarget();
            _aimObstructed = false;
            _state = InteractionRules.Advance(_state, InteractionTrigger.StartOperation);
            EventBus.Publish(BattleEvents.OperationChanged, new OperationChangedPayload(
                _selected.CrewId, _opIsWeapon, _opWeapon, active: true, _opModule));
        }

        /// <summary>取消操作回浏览（Esc 矩阵 C3；模组参数丢弃）。</summary>
        public void CancelOperation()
        {
            if (_state != InteractionState.OperationActive)
                return;

            ForgetFieldTarget();
            if (IsPlacementActive)
            {
                if (FinishPlacementGroup()) return;
                ResetPlacement();
                _selected?.Inventory.Unequip();
            }
            ClearDie();
            _state = InteractionRules.Advance(_state, InteractionTrigger.CancelOperation);
            EventBus.Publish(BattleEvents.OperationChanged, new OperationChangedPayload(
                _selected.CrewId, _opIsWeapon, _opWeapon, active: false, _opModule));
            if (trajectory != null)
                trajectory.Hide();
        }

        /// <summary>操作中：按已选武器的模组分派。</summary>
        void HandleOperation()
        {
            if (_selected == null || !_selected.Alive)
            {
                if (IsPlacementActive)
                {
                    ResetPlacement();
                    EventBus.Publish(BattleEvents.OperationChanged, new OperationChangedPayload(
                        _selected != null ? _selected.CrewId : -1, true, _opWeapon, false, OperationModuleKind.Place));
                }
                Deselect();
                return;
            }

            switch (_opModule)
            {
                case OperationModuleKind.FieldTarget:
                    HandleFieldTarget();
                    break;
                case OperationModuleKind.Place:
                    HandlePlaceOperation();
                    break;
                case OperationModuleKind.LineLaunch:
                    HandleLineLaunchOperation();
                    break;
                default:
                    HandleStandardThrowOperation();
                    break;
            }
        }

        void HandleFieldTarget()
        {
            if (_opWeapon == WeaponId.VoodooDoll)
            {
                HandleDollTarget();
                return;
            }
            bool overUi = IsPointerOverUi();
            if (ReviewPointAimWorldTarget.HasValue)
                RefreshFieldTarget(ReviewPointAimWorldTarget.Value);
            else if (!overUi)
            {
                if (TryResolveAimTarget(_intent.PointerScreenPosition, out Vector3 point))
                {
                    if (_opWeapon == WeaponId.TidalWave)
                    {
                        point.y = FieldWeaponRules.WavePointerHeight(battle.PhysicsWorld, point.y,
                            _intent.ThrowElevationInput, Time.deltaTime, ref _waveTrim);
                    }
                    RefreshFieldTarget(point);
                }
                else
                    ForgetFieldTarget();
            }
            if (_intent.ConfirmPressed || (_intent.PrimaryPressed && !overUi))
                ConfirmFieldTarget();
        }

        void RefreshFieldTarget(Vector3 pointer)
        {
            _fieldPointer = pointer;
            if (_opWeapon == WeaponId.Seagull)
            {
                RefreshGullPreview(pointer);
                return;
            }
            FieldTargetValid = battle.TryPreviewFieldWeapon(_selected, _opWeapon, pointer, out var plan);
            _aimObstructed = !FieldTargetValid;
            _aimClamped = false;
            _aimPoint = pointer;
            _hasAim = FieldTargetValid;
            _aimVelocity = Vector3.zero;
            _aimHit = BallisticHit.None;
            if (!FieldTargetValid)
            {
                if (_fieldCursor != null) _fieldCursor.gameObject.SetActive(false);
                return;
            }
            var flat = plan.Origin - _selected.transform.position;
            _aimHorizontalDistance = _opWeapon == WeaponId.Anchor
                ? new Vector2(flat.x, flat.z).magnitude : plan.Length;
            _aimHeightDelta = _opWeapon == WeaponId.Anchor ? flat.y : plan.Crest - plan.Floor;
            _aimFlightSeconds = _opWeapon == WeaponId.Anchor
                ? FieldWeaponRules.AnchorMarkSeconds + FieldWeaponRules.AnchorFallSeconds
                : FieldWeaponRules.WaveTraceSeconds + plan.Length / FieldWeaponRules.WaveSpeed(plan);
            if (_fieldCursor == null) _fieldCursor = FieldWeaponView.Create(transform);
            _fieldFriendlyHits = _fieldCursor.Preview(plan, battle.AllCrews, _selected.TeamIndex);
        }

        void ConfirmFieldTarget()
        {
            if (_opWeapon == WeaponId.VoodooDoll)
            {
                if (!_dollTarget)
                {
                    TryLockDollTarget();
                    return;
                }
                if (!FieldTargetValid || !battle.TryUseDoll(_selected, _dollTarget, _fieldPointer)) return;
            }
            else if (_opWeapon == WeaponId.Seagull)
            {
                if (!FieldTargetValid || !battle.TryStartGullDelivery(_selected, _fieldPointer)) return;
            }
            else if (!FieldTargetValid || !battle.TryUseFieldWeapon(_selected, _opWeapon, _fieldPointer)) return;
            ForgetFieldTarget();
            _state = InteractionRules.Advance(_state, InteractionTrigger.ConfirmOperation);
            EventBus.Publish(BattleEvents.OperationChanged, new OperationChangedPayload(
                _selected.CrewId, true, _opWeapon, active: false, _opModule));
        }

        void ForgetFieldTarget()
        {
            if (_gullCursor != null) _gullCursor.gameObject.SetActive(false);
            _dollTarget = null;
            FieldTargetValid = false;
            if (_opModule == OperationModuleKind.FieldTarget)
            {
                _hasAim = false;
                _aimObstructed = true;
            }
            if (_fieldCursor != null) _fieldCursor.gameObject.SetActive(false);
        }

        ParasolFanGesture _parasolGesture;
        WeaponProjectile _inputParasol;

        /// <summary>PlayMode 替换执行态或关间驿站的指针设备，不跳过同一个战斗操作和真实伞轨迹。</summary>
        public BattleIntentFrame? ReviewExecutingPointer { get; set; }

        void HandleExecutingPointer(in BattleIntentFrame pointer, bool overUi)
        {
            // Existing quick commands on bananas/gulls still happen on press.
            // A separate press-held-release gesture is reserved to a currently owned parasol.
            var parasol = battle.CurrentPlayerParasol;
            bool blocked = overUi || pointer.PausePressed || BattleUiBridge.ConfirmDialogOpen;
            if (_inputParasol != parasol) ClearParasolInput();
            if (parasol == null)
            {
                if (!blocked && pointer.PrimaryPressed) HandleExecutingWorldRelease(overUi);
                return;
            }

            _inputParasol = parasol;
            var action = _parasolGesture.Step(pointer.PrimaryPressed, pointer.PrimaryHeld, pointer.PrimaryReleased,
                blocked, Time.unscaledDeltaTime);
            if (action == ParasolGestureAction.Tap)
            {
                parasol.SetPlayerFan(Vector3.zero);
                HandleExecutingWorldRelease(overUi);
                return;
            }
            Vector3 fan = Vector3.zero;
            if (action == ParasolGestureAction.Fan && parasol.IsParasolGliding)
            {
                var ray = AimRay(pointer.PointerScreenPosition);
                Vector3 center = parasol.transform.position;
                var canopyPlane = new Plane(Vector3.up, center);
                if (canopyPlane.Raycast(ray, out float distance))
                    fan = ParasolGlideRules.DirectionAwayFromPointer(center, ray.GetPoint(distance));
            }
            parasol.SetPlayerFan(fan);
        }

        void ClearParasolInput()
        {
            if (_inputParasol != null) _inputParasol.SetPlayerFan(Vector3.zero);
            _inputParasol = null;
            _parasolGesture = default;
        }

        /// <summary>战场左键执行期命令，UI、模态与非执行态均不投递；与玩家输入共用。</summary>
        public bool HandleExecutingWorldRelease(bool pointerOverUi)
        {
            if (_state != InteractionState.Executing || pointerOverUi || BattlePause.IsPaused ||
                BattleUiBridge.ConfirmDialogOpen || WaitingForReceipt || battle == null) return false;
            if (battle.IsGullDeliveryActive) return battle.TryReleaseGullCargo();
            battle.RequestClickDetonateForCurrentPlayer();
            return false;
        }

        void RefreshGullPreview(Vector3 pointer)
        {
            FieldTargetValid = battle.TryPreviewGull(_selected, pointer, out var route);
            _aimObstructed = !FieldTargetValid;
            _hasAim = FieldTargetValid;
            _aimClamped = false;
            _aimHit = BallisticHit.None;
            _aimPoint = FieldTargetValid ? route.At(route.Length) : pointer;
            _aimFlightSeconds = FieldTargetValid ? route.Length / GullDeliveryRules.TravelSpeed(route) : 0f;
            _aimHorizontalDistance = FieldTargetValid ? route.Length : 0f;
            _aimHeightDelta = FieldTargetValid ? route.Start.y - _selected.transform.position.y : 0f;
            if (!FieldTargetValid)
            {
                if (_gullCursor != null) _gullCursor.gameObject.SetActive(false);
                return;
            }
            if (_gullCursor == null) _gullCursor = GullCourierView.Create(transform);
            _gullCursor.DrawPreview(route, _selected.transform.position);
        }

        void HandleDollTarget()
        {
            bool blockedByUi = IsPointerOverUi();
            bool confirm = _intent.ConfirmPressed || (_intent.PrimaryPressed && !blockedByUi);
            if (_dollTarget != null && !battle.CanLinkDoll(_selected, _dollTarget)) ForgetFieldTarget();
            if (_dollTarget == null)
            {
                if (!blockedByUi || ReviewDollPickerWorldPoint.HasValue)
                {
                    CrewBase hover = PickVisibleDoll();
                    if (hover != null)
                    {
                        if (_fieldCursor == null) _fieldCursor = FieldWeaponView.Create(transform);
                        _fieldCursor.ShowDoll(_selected, hover, default, false, 0f);
                    }
                    else if (_fieldCursor != null) _fieldCursor.gameObject.SetActive(false);
                }
                if (confirm) TryLockDollTarget();
                return;
            }

            if (ReviewPointAimWorldTarget.HasValue)
                RefreshDollDestination(ReviewPointAimWorldTarget.Value);
            else if (!blockedByUi && TryResolveAimTarget(_intent.PointerScreenPosition, out Vector3 point))
                RefreshDollDestination(point);
            else if (!blockedByUi)
            {
                FieldTargetValid = false;
                _hasAim = false;
                _aimObstructed = true;
                _aimHit = BallisticHit.None;
                if (_fieldCursor != null) _fieldCursor.ShowDoll(_selected, _dollTarget, default, false, 0f);
            }

            if (confirm) ConfirmFieldTarget();
        }

        void TryLockDollTarget()
        {
            _dollTarget = PickVisibleDoll();
            FieldTargetValid = false;
            if (_dollTarget == null) return;
            if (_fieldCursor == null) _fieldCursor = FieldWeaponView.Create(transform);
            _fieldCursor.ShowDoll(_selected, _dollTarget, default, false, 0f);
        }

        CrewBase PickVisibleDoll()
        {
            if (battleCamera == null || _selected == null) return null;
            Ray ray;
            if (ReviewDollPickerWorldPoint.HasValue)
            {
                // Same visibility ray and first-hit rule; only the pointer device is substituted in review.
                Vector3 p = battleCamera.WorldToViewportPoint(ReviewDollPickerWorldPoint.Value);
                if (p.z <= 0f || p.x < 0f || p.x > 1f || p.y < 0f || p.y > 1f) return null;
                ray = battleCamera.ViewportPointToRay(p);
            }
            else
                ray = AimRay(_intent.PointerScreenPosition);

            BattlePhysicsWorld world = battle.PhysicsWorld;
            float first = world.Raycast(ray.origin, ray.direction, 500f, out var hit, out _, out _, _selected.CrewId)
                ? Vector3.Distance(ray.origin, hit) : float.PositiveInfinity;
            CrewBase picked = null;
            var crews = battle.AllCrews;
            for (int i = 0; i < crews.Count; i++)
            {
                var unit = crews[i];
                if (!battle.CanLinkDoll(_selected, unit)) continue;
                var box = new Bounds(unit.PhysicsCenter, unit.WorldHalfExtents * 2f);
                if (!box.IntersectRay(ray, out float distance) || distance > first + .028f) continue;
                first = distance;
                picked = unit;
            }
            return picked;
        }

        void RefreshDollDestination(Vector3 pointer)
        {
            _fieldPointer = pointer;
            FieldTargetValid = battle.TryPreviewDoll(_selected, _dollTarget, pointer, out var plan);
            _aimObstructed = !FieldTargetValid;
            _aimClamped = false;
            _hasAim = FieldTargetValid;
            _aimPoint = pointer;
            _aimHit = FieldTargetValid ? plan.Destination : BallisticHit.None;
            _aimFlightSeconds = FieldTargetValid ? plan.Seconds : 0f;
            Vector3 delta = pointer - _dollTarget.transform.position;
            _aimHorizontalDistance = new Vector2(delta.x, delta.z).magnitude;
            _aimHeightDelta = delta.y;
            if (_fieldCursor == null) _fieldCursor = FieldWeaponView.Create(transform);
            _fieldCursor.ShowDoll(_selected, _dollTarget, plan, FieldTargetValid, 0f);
        }

        Vector3 OperationLaunchOrigin(CrewBase crew)
        {
            // 武器从手高（根枢轴 + ThrowOriginHeight）出手；跳跃按碰撞体中心走确定性步进，
            // 预览起点与 CrewPhysicsRules 的模拟中心必须同源，否则落点会偏高半个身高。
            return _opIsWeapon
                ? StandardThrowRules.ThrowOrigin(crew.transform.position)
                : crew.PhysicsCenter;
        }

        Vector3 OperationBodyHalfExtents(CrewBase crew)
        {
            if (_opIsWeapon)
            {
                ProjectileProfile profile = ProjectileProfile.FromStats(WeaponCatalog.Get(_opWeapon));
                return new Vector3(profile.HalfWidth, profile.HalfHeight, profile.HalfDepth);
            }
            return crew != null ? crew.WorldHalfExtents : Vector3.one * 0.35f;
        }

        /// <summary>标准投掷模组：按设置分派落点选择 / 拖拽三参数（现役两条路径共用执行与预览）。</summary>
        void HandleStandardThrowOperation()
        {
            if (AimModeRules.IsPoint(ActiveAimMode))
            {
                HandlePointAimOperation();
                return;
            }

            AdvanceManualAim(_intent.ThrowYawInput, _intent.ThrowElevationInput, _intent.ThrowPowerInput, Time.deltaTime);

            Vector3 origin = OperationLaunchOrigin(_selected);
            // 跳跃走独立的 12 m 包络（逐环推同一套初速合成，不再吃武器 30 m 的旧口径）。
            Vector3 velocity = _opIsWeapon
                ? StandardThrowRules.LaunchVelocity(_params)
                : ManualJump(origin);

            _aimClamped = false;
            UpdatePreviewAndTelemetry(origin, velocity, desiredTarget: null);

            if (_intent.ConfirmPressed)
                ExecuteModule((crew, used, roll) => SpawnWeapon(crew, used, origin, velocity, roll), velocity);
        }

        Vector3 ManualJump(Vector3 origin) => JumpRules.DragLaunchVelocity(
            _params.YawDegrees, _params.ElevationDegrees, _params.Power, battle.PhysicsWorld,
            origin, _selected.WorldHalfExtents, _selected.CrewId, _pointAimSamples);

        void AdvanceManualAim(int yaw, int elevation, int power, float dt)
        {
            float angle = _params.ElevationDegrees + elevation * StandardThrowRules.ElevationRateDegreesPerSecond * dt;
            _params = StandardThrowRules.Advance(_params, yaw, elevation, power, dt, weapon: _opIsWeapon);
            if (!_opIsWeapon)
                _params.ElevationDegrees = Mathf.Clamp(angle, StandardThrowRules.ElevationMinDegrees, 90f);
        }

        /// <summary>
        /// 落点选择式：玩家指向一个世界表面；自动运镜不重新拾取目标。
        /// 左键落点即投出（Enter / 屏幕确认钮共用）。
        /// </summary>
        void HandlePointAimOperation()
        {
            Vector3 origin = OperationLaunchOrigin(_selected);
            bool overUi = !ReviewPointAimScreenPosition.HasValue && IsAimPointerOverUi();
            RefreshPointAim(origin, overUi);
            UpdatePreviewAndTelemetry(origin, _aimVelocity, _aimPoint);

            if (_intent.ConfirmPressed || (_intent.PrimaryPressed && !overUi))
                ReleasePointAim(origin);
        }

        readonly List<RaycastResult> _aimUiHits = new List<RaycastResult>(8);
        PointerEventData _aimUiPointer;
        EventSystem _aimUiSystem;

        bool IsAimPointerOverUi()
        {
            // Mouse-down 投掷可能先于 UGUI 更新缓存。用同一帧同一指针的当前命中，
            // 不能把从场上飞快点到敌栏的第一下误当成旧世界落点出手。
            EventSystem system = EventSystem.current;
            if (system == null) return false;
            if (_aimUiSystem != system)
            {
                _aimUiSystem = system;
                _aimUiPointer = new PointerEventData(system);
            }
            _aimUiPointer.position = _intent.PointerScreenPosition;
            system.RaycastAll(_aimUiPointer, _aimUiHits);
            foreach (var hit in _aimUiHits)
                if (hit.module is UnityEngine.UI.GraphicRaycaster) return true;
            return false;
        }

        void RefreshPointAim(Vector3 origin, bool overUi)
        {
            PointAimSurface aim = _requestedAim;
            if (ReviewPointAimWorldTarget is Vector3 review)
            {
                aim = new PointAimSurface(review, Vector3.up);
                _pointAnchor = default;
            }
            else
            {
                bool navigating = _intent.PanHorizontal != 0f || _intent.PanVertical != 0f
                    || (_intent.OrbitDragHeld && _intent.LookYawDelta != 0f)
                    || (_intent.MiddleDragHeld && _intent.MiddlePanDelta.sqrMagnitude > 0f)
                    || _intent.ZoomDelta != 0f || _intent.OverviewTogglePressed;
                bool newView = navigating || _wasNavigatingWhileAiming;
                _wasNavigatingWhileAiming = navigating;
                Vector2 screen = ReviewPointAimScreenPosition ?? _intent.PointerScreenPosition;
                if (!overUi && _pointAnchor.NeedsPick(screen, newView)
                    && TryPickPointAimSurface(screen, out var picked))
                    _pointAnchor.Set(screen, picked);
                if (_pointAnchor.HasValue)
                    aim = _pointAnchor.Surface;
                else if (!_hasAim)
                    aim = new PointAimSurface(FallbackAimPoint(origin), Vector3.up);
            }
            if (!_hasAim || origin != _aimOrigin || aim.Point != _requestedAim.Point ||
                aim.Normal != _requestedAim.Normal || aim.Water != _requestedAim.Water)
                ComputePointAim(origin, aim);
        }

        void ReleasePointAim(Vector3 origin)
        {
            Vector3 velocity = _aimVelocity;
            ExecuteModule((crew, used, roll) => SpawnWeapon(crew, used, origin, velocity, roll), velocity);
        }

        void UpdatePreviewAndTelemetry(Vector3 origin, Vector3 velocity, Vector3? desiredTarget)
        {
            Vector3 halfExtents = OperationBodyHalfExtents(_selected);
            float gravityY = _opIsWeapon ? ActiveProjectileGravity() : StandardThrowRules.LaunchGravityY;
            ProjectileContactRules.Resolve(_opWeapon, out float friction, out float bounce);

            BattlePhysicsWorld world = battle != null ? battle.PhysicsWorld : null;
            int ignoreId = _selected != null ? _selected.CrewId : int.MinValue;

            if (trajectory != null)
            {
                var options = new TrajectoryPreview.PreviewOptions
                {
                    PhysicsWorld = world,
                    HalfExtents = halfExtents,
                    GravityY = gravityY,
                    StopOnContact = true,
                    Friction = friction,
                    Bounce = bounce,
                    MaxBounces = 0,
                    IgnoreObstacleId = ignoreId,
                    Boulder = _opIsWeapon && _opWeapon == WeaponId.Boulder,
                    DyeBoard = _opIsWeapon && _opWeapon == WeaponId.RumBottle ? battle : null,
                    BlastRadiusMeters = CurrentBlastRadiusMeters,
                    Clamped = _aimClamped,
                    Jump = !_opIsWeapon,
                    ParasolLevel = _opIsWeapon && _opWeapon == WeaponId.ParachuteBomb && battle != null
                        ? battle.LevelNumber : 0,
                    DesiredTarget = desiredTarget,
                    DrawOriginLeadIn = _opIsWeapon,
                };

                BallisticHit hit = trajectory.Show(origin, velocity, options, out _aimFlightSeconds, out _aimObstructed);
                _aimHit = hit;

                Vector3 impactRef = hit.Kind != BallisticHitKind.None
                    ? trajectory.ImpactMarkerPoint
                    : _aimPoint;
                Vector3 basePivot = _selected != null ? _selected.transform.position : origin;
                _aimHorizontalDistance = new Vector2(impactRef.x - basePivot.x, impactRef.z - basePivot.z).magnitude;
                _aimHeightDelta = impactRef.y - basePivot.y;
            }
        }

        float ActiveProjectileGravity()
        {
            var profile = ProjectileProfile.FromStats(WeaponCatalog.Get(_opWeapon));
            return StandardThrowRules.LaunchGravityY * profile.GravityScale;
        }

        void ComputePointAim(Vector3 origin, PointAimSurface surface)
        {
            _requestedAim = surface;
            _aimOrigin = origin;
            Vector3 half = OperationBodyHalfExtents(_selected);
            var world = battle.PhysicsWorld;
            int crew = _selected.CrewId;
            if (_opIsWeapon)
            {
                var profile = ProjectileProfile.FromStats(WeaponCatalog.Get(_opWeapon));
                float gravity = StandardThrowRules.LaunchGravityY * profile.GravityScale;
                if (_opWeapon == WeaponId.ParachuteBomb)
                {
                    // 独立伞降改变飞行，保留现有释放口径，不用普通弧线给它挑路线。
                    _aimPoint = BallisticAimRules.ClampToReachable(origin, surface.Point, profile.TwangMax,
                        gravity, out _aimClamped);
                    if (!BallisticAimRules.TrySolveWeaponVelocity(origin, _aimPoint, profile.TwangMax, gravity, out _aimVelocity))
                    {
                        _aimClamped = true;
                        _aimVelocity = StandardThrowRules.LaunchVelocity(StandardThrowRules.Initial(_params.YawDegrees));
                    }
                }
                else
                {
                    _aimVelocity = PointAimRules.SelectThrow(world, origin, surface, half, crew, profile.TwangMax,
                        gravity, _pointAimSamples, out _aimPoint, out _aimClamped);
                }
                // Inverse modes choose parameters; the positive launch transform is the same
                // one used for manually selecting all three inputs.
                if (StandardThrowRules.TryReadWeaponParams(_aimVelocity, out var selected))
                {
                    _params = selected;
                    _aimVelocity = StandardThrowRules.LaunchVelocity(_params);
                }
                else
                {
                    _aimClamped = true;
                    _params = StandardThrowRules.Initial(_params.YawDegrees);
                    _aimVelocity = StandardThrowRules.LaunchVelocity(_params);
                }
            }
            else
            {
                _aimPoint = JumpRules.ClampTarget(origin, surface.Point, out _);
                _aimVelocity = PointAimRules.SelectJump(world, origin, surface.Point, half, crew, _pointAimSamples,
                    out _aimClamped);
                _params = JumpRules.ToJumpParams(_aimVelocity);
            }
            _hasAim = true;
        }

        /// <summary>
        /// 屏幕指针 → 世界落点：使用三维 <see cref="BattlePhysicsWorld.Raycast"/> 遍历平台模型表面/崖面、
        /// 障碍盒与水面精确求交，解决 30° 俯视高台穿模问题；再夹进竞技场矩形。
        /// </summary>
        Ray AimRay(Vector2 screenPosition)
        {
            Rect viewport = battleCamera.pixelRect;
            float width = Mathf.Max(1f, viewport.width);
            float height = Mathf.Max(1f, viewport.height);
            var screenCenter = viewport.min + new Vector2(width * .5f, height * .5f);
            Vector2 view = PixelScaleContract.ZoomToView(screenPosition, screenCenter,
                Mathf.Max(1f, PixelartZoom.Current)) - viewport.min;
            return battleCamera.ViewportPointToRay(new Vector3(view.x / width, view.y / height));
        }

        bool TryResolveAimTarget(Vector2 screenPosition, out Vector3 point)
        {
            bool hit = TryPickPointAimSurface(screenPosition, out var surface);
            point = surface.Point;
            return hit;
        }

        bool TryPickPointAimSurface(Vector2 screenPosition, out PointAimSurface surface)
        {
            surface = default;
            if (battleCamera == null)
                return false;

            Ray ray = AimRay(screenPosition);

            if (battle != null && battle.PhysicsWorld != null)
            {
                int ignoreId = _selected != null ? _selected.CrewId : int.MinValue;
                bool hitWorld = battle.PhysicsWorld.Raycast(ray.origin, ray.direction, 500f,
                    out Vector3 hitPoint, out Vector3 hitNormal, out bool hitWater, ignoreId);
                // 只有跳跃且指针真的指向落稳的密封物时，才把指向目标投到脚底。
                // 不把可推动的箱子塞进静态地形，也不能隔着前景高墙吸走玩家的落点。
                var drop = battle.Supplies;
                if (!_opIsWeapon && drop != null && drop.Resting)
                {
                    var shape = new Bounds(drop.Center, 2f * SupplyCrateBody.HalfExtentsForLevel(battle.LevelNumber));
                    if (shape.IntersectRay(ray, out float crateEntry)
                        && (!hitWorld || crateEntry <= Vector3.Distance(ray.origin, hitPoint) + .015f))
                    {
                        surface = new PointAimSurface(drop.Floor, Vector3.up);
                        return true;
                    }
                }
                if (hitWorld)
                {
                    ClampToArena(ref hitPoint);
                    surface = new PointAimSurface(hitPoint, hitNormal, hitWater);
                    return true;
                }
            }

            var flat = new Plane(Vector3.up, Vector3.zero);
            if (!flat.Raycast(ray, out float enter))
                return false;

            Vector3 hit = ray.GetPoint(enter);
            float surfaceY = TerrainHeightAt(hit.x, hit.z);
            var surfacePlane = new Plane(Vector3.up, new Vector3(0f, surfaceY, 0f));
            if (surfacePlane.Raycast(ray, out enter))
                hit = ray.GetPoint(enter);
            hit.y = surfaceY;

            ClampToArena(ref hit);
            surface = new PointAimSurface(hit, Vector3.up);
            return true;
        }

        /// <summary>指针解析失败（相机平行地面等）时的兜底落点：正前方 8 m，按当前相机方位。</summary>
        Vector3 FallbackAimPoint(Vector3 origin)
        {
            float yaw = cameraDriver != null ? cameraDriver.FocusYawDegrees : 0f;
            Vector3 direction = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            Vector3 point = origin + direction * 8f;
            point.y = TerrainHeightAt(point.x, point.z);
            ClampToArena(ref point);
            return point;
        }

        float TerrainHeightAt(float x, float z)
        {
            if (battle == null || battle.PhysicsWorld == null)
                return 0f;
            float surf = battle.PhysicsWorld.SampleSurfaceY(x, z, out _, out bool isVoid);
            return isVoid ? 0f : surf;
        }

        void ClampToArena(ref Vector3 point)
        {
            if (battle == null || battle.Plan == null)
                return;
            point.x = Mathf.Clamp(point.x, 0f, battle.Plan.WorldWidth);
            point.z = Mathf.Clamp(point.z, 0f, battle.Plan.WorldDepth);
        }

        /// <summary>
        /// 直线发射模组（骨架槽）：占位键位推进方向/蓄力——TODO(逐格定案·加农炮)：拖拽炮尾
        /// 手势同时调角度与蓄力、发射阈值（fireStrength）、弹道预览。
        /// </summary>
        void HandleLineLaunchOperation()
        {
            _lineParams = LineLaunchModuleRules.Advance(
                _lineParams, _intent.ThrowYawInput, _intent.ThrowPowerInput, Time.deltaTime);

            // TODO(逐格定案)：发射预览（直线弹道）。
            if (_intent.ConfirmPressed)
                ExecuteModule(
                    SpawnLineLaunchPlaceholder, LineLaunchModuleRules.LaunchVelocity(_lineParams));
        }

        /// <summary>
        /// 确认执行的公共骨架（回车/屏幕确认钮同一入口；各模组只差「武器产物怎么生成」，
        /// 行动经济、事件序列与状态迁移完全共用）。
        /// </summary>
        /// <param name="spawnWeaponAction">武器操作的产物生成（参数为行动者与实际消耗的武器 id；抛自己时忽略）。</param>
        /// <param name="reportedVelocity">事件上报用速度（ShotReleased 的模长；跳跃时为真实初速；放置骨架传零向量）。</param>
        void ExecuteModule(Action<CrewBase, WeaponId, DieRoll?> spawnWeaponAction, Vector3 reportedVelocity)
        {
            CrewBase crew = _selected;
            DieRoll? result = null;

            if (_opIsWeapon)
            {
                if (_die != null)
                {
                    if (!crew.Alive || !crew.CurrentAction.CanShoot || !battle.TryConfirmDie(crew, _die, out var roll))
                    {
                        CancelOperation();
                        return;
                    }
                    _die = null;
                    crew.CommitThrowAction();
                    result = roll;
                    spawnWeaponAction(crew, _opWeapon, roll);
                }
                else if (_opWeapon == WeaponId.PiecesOfEight)
                {
                    if (!battle.TryThrowCoin(crew, OperationLaunchOrigin(crew), reportedVelocity))
                    {
                        CancelOperation();
                        return;
                    }
                }
                else
                {
                    if (!crew.MarkUseWeapon(out WeaponId used))
                    {
                        CancelOperation();
                        return;
                    }
                    spawnWeaponAction(crew, used, null);
                }
                PublishAction(crew, BattleActionKind.UseWeapon);
            }
            else
            {
                crew.ApplyLaunchVelocity(reportedVelocity);
                crew.MarkThrowSelf();
                PublishAction(crew, BattleActionKind.ThrowSelf);
            }

            EventBus.Publish(BattleEvents.ShotReleased, reportedVelocity.magnitude);
            if (trajectory != null)
                trajectory.Hide();

            _state = InteractionRules.Advance(_state, InteractionTrigger.ConfirmOperation);
            EventBus.Publish(BattleEvents.OperationChanged, new OperationChangedPayload(
                crew.CrewId, _opIsWeapon, _opWeapon, active: false, _opModule, result));
        }

        /// <summary>屏幕确认钮入口（HUD 调用；与回车同一条执行路径）。</summary>
        public void ConfirmOperationFromUi()
        {
            if (WaitingForReceipt) return;
            if (_state != InteractionState.OperationActive || _selected == null)
                return;

            switch (_opModule)
            {
                case OperationModuleKind.FieldTarget:
                    ConfirmFieldTarget();
                    break;
                case OperationModuleKind.Place:
                    if (_hasPlacementTarget) TryPlaceAt(_placeParams.TargetPosition);
                    break;
                case OperationModuleKind.LineLaunch:
                    ExecuteModule(
                        SpawnLineLaunchPlaceholder, LineLaunchModuleRules.LaunchVelocity(_lineParams));
                    break;
                default:
                    Vector3 origin = OperationLaunchOrigin(_selected);
                    Vector3 velocity;
                    if (AimModeRules.IsPoint(ActiveAimMode))
                    {
                        if (!_hasAim)
                            RefreshPointAim(origin, overUi: true);
                        ReleasePointAim(origin);
                        break;
                    }
                    else if (!_opIsWeapon)
                    {
                        velocity = ManualJump(origin);
                    }
                    else
                    {
                        velocity = StandardThrowRules.LaunchVelocity(_params);
                    }

                    ExecuteModule((crew, used, roll) => SpawnWeapon(crew, used, origin, velocity, roll), velocity);
                    break;
            }
        }

        /// <summary>
        /// 直线发射模组的占位产物（调度链路验证）：无重力刚体立方沿发射方向恒速直线飞行。
        /// TODO(逐格定案)：正式弹药走 cannonball 格的实弹链（§2 第 1 格），由炮位发射。
        /// </summary>
        void SpawnLineLaunchPlaceholder(CrewBase crew, WeaponId used, DieRoll? _)
        {
            if (battle == null)
                return;

            float size = PlaceModuleRules.PlaceholderCubeSize;
            GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = "LineLaunchPlaceholder_" + used;
            cube.transform.SetParent(battle.transform, false);
            cube.transform.position = StandardThrowRules.ThrowOrigin(crew.transform.position);
            cube.transform.localScale = new Vector3(size, size, size);
            ApplyPlaceholderMaterial(cube);

            Rigidbody body = cube.AddComponent<Rigidbody>();
            body.useGravity = false;
            body.velocity = LineLaunchModuleRules.LaunchVelocity(_lineParams);
        }

        /// <summary>占位立方走像素化物体材质（与弹体兜底视觉同路径；拿不到 shader 就禁渲染）。</summary>
        static void ApplyPlaceholderMaterial(GameObject cube)
        {
            Renderer renderer = cube.GetComponent<Renderer>();
            if (renderer == null)
                return;
            Material material = PixelartMaterialFactory.Create("PixelartProjectile", Color.yellow);
            if (material != null)
                renderer.material = material;
            else
                renderer.enabled = false;
        }

        /// <summary>生成武器弹体（通用抛掷，BattleController 的单一弹体路径）。</summary>
        void SpawnWeapon(CrewBase crew, WeaponId weapon, Vector3 origin, Vector3 velocity, DieRoll? roll)
        {
            if (battle == null)
                return;
            battle.SpawnWeaponProjectiles(WeaponCatalog.Get(weapon), crew, origin, velocity, roll);
        }

        // ------------------------------------------------------------------
        // 执行域（落定分流）
        // ------------------------------------------------------------------

        /// <summary>执行落定判定：全部活动静止后按回合经济分流（T7/T8）。</summary>
        void HandleExecuting()
        {
            if (battle.IsAnythingActive())
                return;

            bool canContinue = !battle.IsMatchOver && _selected != null && _selected.Alive
                && battle.CurrentTeam != null
                && !battle.CurrentTeam.AiControlled
                && battle.CurrentTeam.SelectedCharacter == _selected
                && _selected.CurrentAction.CanAct;

            if (canContinue)
            {
                _state = InteractionRules.Advance(_state, InteractionTrigger.SettledCanAct);
                // 回到浏览：重新宣告选中（HUD 借此重开操作菜单）。
                EventBus.Publish(BattleEvents.SelectionChanged,
                    new SelectionChangedPayload(_selected.CrewId, true));
            }
            else
            {
                if (_selected != null)
                    EventBus.Publish(BattleEvents.SelectionChanged,
                        new SelectionChangedPayload(_selected.CrewId, false));
                _selected = null;
                _state = InteractionRules.Advance(_state, InteractionTrigger.SettledDone);
            }
        }

        /// <summary>HUD 入口：结束回合（end go）——直接清选中回自由镜头，回合推进交给回合机。</summary>
        public bool EndGo()
        {
            if (WaitingForReceipt || _state == InteractionState.Executing) return false;
            if (_selected == null)
                return false;

            ClearDie();
            if (IsPlacementActive)
            {
                EventBus.Publish(BattleEvents.OperationChanged, new OperationChangedPayload(
                    _selected.CrewId, true, _opWeapon, false, OperationModuleKind.Place));
                ResetPlacement();
                _state = InteractionRules.Advance(_state, InteractionTrigger.Deselect);
            }
            _selected.MarkEndGo();
            PublishAction(_selected, BattleActionKind.EndGo);

            EventBus.Publish(BattleEvents.SelectionChanged,
                new SelectionChangedPayload(_selected.CrewId, false));
            _selected = null;
            _state = InteractionRules.Advance(_state, InteractionTrigger.EndGo);
            if (trajectory != null)
                trajectory.Hide();
            return true;
        }

        // ------------------------------------------------------------------
        // 事件回调
        // ------------------------------------------------------------------

        void OnBattleStarted(BattleStartedPayload payload)
        {
            ResetAll();
            PixelartZoom.Reset();   // 缩放不进存档：每局从基准画面开始
        }

        void OnTurnEnded(int teamNumber)
        {
            // 回合推进时若仍持有选中（异常路径：未消耗动作被超时推进等）——清理回自由镜头。
            if (_state == InteractionState.SelectedIdle || _state == InteractionState.OperationActive)
                ResetAll();
        }

        void ResetAll()
        {
            ClearParasolInput();
            ForgetFieldTarget();
            if (IsPlacementActive && _selected != null)
                EventBus.Publish(BattleEvents.OperationChanged, new OperationChangedPayload(
                    _selected.CrewId, true, _opWeapon, false, OperationModuleKind.Place));
            ResetPlacement();
            ClearDie();
            if (_selected != null)
                EventBus.Publish(BattleEvents.SelectionChanged,
                    new SelectionChangedPayload(_selected.CrewId, false));
            _selected = null;
            _state = InteractionState.FreeCamera;
            CurrentSet = null;
            _sets.Clear();
            SetHoverTarget(null);
            if (trajectory != null)
                trajectory.Hide();
        }

        // ------------------------------------------------------------------
        // 悬停反馈（§4.5：30px 内最近本队存活角色高亮）
        // ------------------------------------------------------------------

        void UpdateHover()
        {
            bool pickable = (_state == InteractionState.FreeCamera || _state == InteractionState.SelectedIdle)
                && !IsPointerOverUi();
            CrewBase target = pickable ? PickTeamCharacter(_intent.PointerScreenPosition) : null;
            SetHoverTarget(target);
        }

        void SetHoverTarget(CrewBase target)
        {
            if (target == _hovered)
                return;

            if (_hovered != null)
                _hovered.SetHover(false);
            _hovered = target;
            if (_hovered != null)
                _hovered.SetHover(true);
        }

        /// <summary>鼠标是否悬停在 UGUI 控件上（无 EventSystem 视为不在 UI 上，不阻塞操作）。</summary>
        static bool IsPointerOverUi()
        {
            EventSystem eventSystem = EventSystem.current;
            return eventSystem != null && eventSystem.IsPointerOverGameObject();
        }

        /// <summary>
        /// 屏幕空间 30px（缩放后仍是 30 屏幕像素）内最近的本队存活角色（§3.4 minD2=900）。
        ///
        /// 【滚轮缩放】鼠标与单位投影都先经 <see cref="PixelScaleContract.ZoomToView"/> 逆变换回
        /// 未缩放的视图坐标再比较；半径按 30 ÷ z 换算（视图坐标 1 单位 = 1 屏幕像素 × z）。
        /// </summary>
        CrewBase PickTeamCharacter(Vector2 screenPosition)
        {
            BattleTeam team = battle.CurrentTeam;
            if (team == null)
                return null;

            int width = battleCamera.pixelWidth > 0 ? battleCamera.pixelWidth : Screen.width;
            int height = battleCamera.pixelHeight > 0 ? battleCamera.pixelHeight : Screen.height;
            var screenCenter = new Vector2(width * 0.5f, height * 0.5f);
            float zoom = PixelartZoom.Current;
            Vector2 pointerView = PixelScaleContract.ZoomToView(screenPosition, screenCenter, zoom);

            CrewBase best = null;
            float radiusView = LevelGeometry.SelectionRadiusPixels / zoom;
            float bestSqr = radiusView * radiusView;

            for (int i = 0; i < team.Characters.Count; i++)
            {
                CrewBase c = team.Characters[i];
                if (c == null || !c.Alive)
                    continue;

                Vector3 screen = battleCamera.WorldToScreenPoint(c.transform.position);
                if (screen.z < 0f)
                    continue;   // 相机背后

                Vector2 unitView = PixelScaleContract.ZoomToView(
                    new Vector2(screen.x, screen.y), screenCenter, zoom);
                float sqr = (unitView - pointerView).sqrMagnitude;
                if (sqr < bestSqr)
                {
                    bestSqr = sqr;
                    best = c;
                }
            }

            return best;
        }

        void PublishAction(CrewBase crew, BattleActionKind kind)
        {
            // battle.NotifyActionSelected 内部发布 ActionSelected 频道并清零 inactivity；
            // 未接线时退化为直接发布，避免事件丢失。
            if (battle != null)
                battle.NotifyActionSelected(crew, kind);
            else
                EventBus.Publish(BattleEvents.ActionSelected, new ActionSelectedPayload(
                    crew.CrewId, crew.TeamIndex, kind));
        }

        void TogglePause()
        {
            if (BattlePause.IsPaused)
                BattleUiBridge.RequestResumePause();
            else
                BattleUiBridge.RequestOpenPause();
        }
    }
}
