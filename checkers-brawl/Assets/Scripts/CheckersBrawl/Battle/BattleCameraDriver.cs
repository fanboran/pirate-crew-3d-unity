using System.Collections.Generic;
using CheckersBrawl.Core;
using CheckersBrawl.Combat;
using CheckersBrawl.Data;
using CheckersBrawl.Rendering.Pixelart;
using UnityEngine;

namespace CheckersBrawl.Battle
{
    /// <summary>
    /// 战斗相机 **Driver**（主相机的唯一写入者）。
    ///
    /// 【位姿全目标化（核心不变量，相机行为契约）】
    ///   相机位姿 = {焦点, 方位, 俯角, 取景档} 四元目标 + 指数平滑的现实值。
    ///   除**对局开局的首次落位**外，全工程不存在直写现实值的路径——任何状态切换
    ///   （键盘平移 / 居中 / 显式聚焦）都是目标变更，跳变在结构上不可构造。玩家链路之外
    ///   唯一的直写口是出图专用的 <see cref="ApplyCaptureYaw"/>。
    ///   · 取景恒定一档（禁多镜头距离裁决）：Tab 无相机职责；
    ///   · 俯角恒 30°——**无任何玩家偏离通道**（创始人裁决：拖动只转方位角，俯仰角不变）。
    ///
    /// 【模式表（相机行为契约 #1）】由 <see cref="BattleInteractionController.State"/> 拉模型分派：
    ///   FreeCamera → **FreeOrbit**（拖拽绕当前焦点转方位；W/S/A/D 或方向键沿 yaw 平移；
    ///     滚轮连续缩放；焦点默认开局场地中心，仅由血条方块 / 「居中」按钮的显式请求平滑引导）；
    ///   SelectedIdle → **Orbit**（拖拽转方位 + 键盘平移 + 滚轮缩放，与自由镜头同手感；
    ///     焦点不再锁定选中单位——点选只标记不迁镜）；
    ///   OperationActive → **OpLock**（焦点锁定选中单位附近、取景档冻结；右键拖拽可转
    ///     方位——瞄准时观察地形与落点）；
    ///   Executing → **Follow**（既有跟随状态机：弹体/被抛角色/命中停留/回焦）。
    ///
    /// 【三件套分工】<see cref="CameraFraming"/>（纯数学）→ <see cref="BattleInputReader"/>（唯一输入
    /// 采样，经交互控制器转手）→ 本类（唯一写入者）。**除本类外任何系统不得写主相机的
    /// transform / orthographicSize / near / far**（PlayMode 守卫测试逐帧比对相机实况与
    /// <see cref="LastFrame"/>；far 的唯一例外口是 <see cref="SetFarClipForSpan"/>）。
    ///
    /// 【安全底线（勿破坏）】
    ///   · 震屏只加在最终位置上，且玩家按住左键期间不施加；
    ///     <see cref="FocusPoint"/> 返回**去震屏**的干净位置，不影响"离相机中心最近"判定。
    ///   · 顿帧的 timeScale 安全上限在 <see cref="CameraFeelRules"/>；暂停中不施加、退场兜底恢复。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BattleCameraDriver : MonoBehaviour
    {
        [Header("写入目标（唯一写入者的对象）")]
        [Tooltip("主相机。本类是它 transform/lens 的唯一写入者（像素化 rig 只改掩码/渲染器，不碰取景）。")]
        [SerializeField] Camera mainCamera;

        [Tooltip("像素化相机 rig（主相机同物体；可见高度由 rig 按 960×540 画布 × 1/36 米守恒，"
                 + "本类不写取景）。")]
        [SerializeField] PixelartCameraRig pixelRig;

        [Header("组装引用（手感数据源；留空时跟随/死亡反馈降级，其余仍工作）")]
        [Tooltip("战斗根。用于把 CrewId 解析成角色、把弹体取出做跟随。")]
        [SerializeField] BattleController battle;

        [Tooltip("交互控制器（热路径依赖：每帧拉取 State/SelectedTarget/LastIntent 决定相机模式）。"
                 + "必须显式注入，绝不做每帧回退扫描。")]
        [SerializeField] BattleInteractionController interaction;

        [Header("参数")]
        [Tooltip("聚焦平滑速度（1/s）。默认 6 → 90% 到位约 0.384s，贴合回合节奏。")]
        [SerializeField] float focusLerpPerSecond = 6f;

        [Tooltip("环绕方位角的平滑速度（1/s）：自由/环绕两态拖拽转方位共用，柔和阻尼防晕眩。")]
        [SerializeField] float orbitSmoothingPerSecond = CameraOrbitFeel.SmoothingPerSecond;

        [Tooltip("取景档平滑速度（1/s）：近景⇄远景两档切换的指数逼近速率（【提案/待定】）。")]
        [SerializeField] float orthoSmoothingPerSecond = 8f;

        [Tooltip("键盘平移速度（米/秒，屏幕上的移动速度 = 本值 × 缩放倍数）。")]
        [SerializeField] float panMetersPerSecond = 10f;

        [Header("像素吸附（Sloane 口径）")]
        [Tooltip("把相机位置在视图平面上硬吸附到艺术像素格（1/36 米）：画面锁格，慢速平移按整像素步进。"
                 + "关闭仅用于对照/调试；关闭时单位视觉的 PixelartSnapVisual 也会失去参照而互相抖。")]
        [SerializeField] bool enablePixelSnap = true;

        [Header("震屏（提案/待定）")]
        [Tooltip("总开关：关闭后命中/爆炸/死亡都不震屏。")]
        [SerializeField] bool enableShake = true;

        [Tooltip("震屏强度整体缩放（1 = 默认）。")]
        [SerializeField] float shakeAmplitudeScale = 1f;

        [Tooltip("峰值位移（世界单位）；默认 0.7 ≈ 11px，小于 30px 选中半径。")]
        [SerializeField] float maxShakeAmplitude = CameraFeelRules.DefaultMaxShakeAmplitude;

        [Tooltip("峰值滚转（度）；默认 1.2°。")]
        [SerializeField] float maxShakeRollDegrees = CameraFeelRules.DefaultMaxShakeRollDegrees;

        [Tooltip("单次震屏时长（秒）；默认 0.30s。")]
        [SerializeField] float shakeDurationSeconds = CameraFeelRules.DefaultShakeDurationSeconds;

        [Tooltip("震屏振荡频率（Hz）；默认 18。")]
        [SerializeField] float shakeFrequencyHz = CameraFeelRules.DefaultShakeFrequencyHz;

        [Header("顿帧（hitstop；提案/待定）")]
        [Tooltip("总开关。安全上限硬编码在 CameraFeelRules（≤2 帧 @25fps、timeScale ≥ 0.05）。")]
        [SerializeField] bool enableHitStop = true;

        [Tooltip("顿帧时长（秒）；会被夹到 CameraFeelRules.MaxHitStopSeconds。")]
        [SerializeField] float hitStopDurationSeconds = CameraFeelRules.DefaultHitStopSeconds;

        [Tooltip("顿帧期间的 timeScale；会被夹到 [MinHitStopTimeScale, 1]。")]
        [SerializeField] float hitStopTimeScale = CameraFeelRules.DefaultHitStopTimeScale;

        [Header("聚焦表现（提案/待定）")]
        [Tooltip("选中/回合聚焦时的轻微推近峰值（度，当量映射到 OrthoSize）。")]
        [SerializeField] float selectionPushInDegrees = CameraFeelRules.SelectionPushInDegrees;

        [Tooltip("推近单程时长（秒）。")]
        [SerializeField] float selectionPushInDurationSeconds = CameraFeelRules.SelectionPushInDurationSeconds;

        [Header("跟随弹体（提案/待定）")]
        [Tooltip("跟随的最长时长（秒），兜底防止弹体卡住时相机不回来。")]
        [SerializeField] float followTimeoutSeconds = 2.5f;

        [Tooltip("命中/引爆后在落点停留的时长（秒）。")]
        [SerializeField] float detonationHoldSeconds = 0.35f;

        [Tooltip("从落点缓动回焦点进入 ReturnToFocus 态的时长（秒）。")]
        [SerializeField] float followReturnSeconds = 0.35f;

        [Header("落水/死亡（提案/待定）")]
        [Tooltip("落水时相机焦点下压位移（世界单位）。")]
        [SerializeField] float drownDipWorldUnits = CameraFeelRules.DrownDipWorldUnits;

        /// <summary>键盘平移的场地外扩余量（米）：焦点可越过场地边缘这么多，仍能观察外圈。</summary>
        const float ArenaPanMarginMeters = 10f;

        // ---- 位姿（目标 + 现实；"位姿全目标化"不变量的载体）----
        float _yaw;
        float _targetYaw;
        float _pitch;
        float _targetPitch;
        // 取景恒定一档（禁多镜头距离裁决）：运行时目标档不被任何输入改写，
        // 仅出图路径（ApplyCaptureFraming）可覆写；平滑通道为它保留。
        float _targetOrthoSize = CameraFraming.CloseUpOrthoSize;
        float _orthoSize = CameraFraming.CloseUpOrthoSize;

        // ---- 焦点（干净位置，不含震屏/下压；FocusPoint 与距离判定都用它）----
        Vector3 _cleanPosition;
        Vector3 _goalPosition;
        bool _cleanInitialized;
        // 出图专用：ApplyCaptureYaw 给定的旋转圆心。锁定后 LateUpdate 不再按跟随态 / 落水定焦
        // 解析焦点目标——360° 旋转出图的圆心不会被抢走。
        Vector3 _captureFocus;
        bool _captureFocusLocked;
        // 出图专用：沿视线后移的机位距离。正交投影下画面与距离无关，后移只把前景大件推离
        // 近裁剪面，避免「巨宝石切一半露内壁」。
        float _captureDistance = CameraFraming.BaseDistance;

        // ---- 震屏 ----
        float _shakeElapsed;
        float _shakeDuration;
        float _shakeAmplitude;
        float _shakeRoll;
        float _shakeFrequency;
        float _shakePhase;
        bool _shakeJustStarted;

        // ---- 顿帧 ----
        bool _hitStopActive;
        float _hitStopRemaining;
        float _hitStopSavedTimeScale = 1f;
        bool _sceneUnloading;

        // ---- 推近 ----
        bool _pushInActive;
        float _pushInElapsed;

        // ---- 跟随状态机 ----
        CameraFollowState _followState = CameraFollowState.None;
        Transform _followTarget;
        CrewBase _followCrew;
        WeaponProjectile _followProjectile;
        Vector3 _followLastPosition;
        Vector3 _returnGoal;
        float _followStateElapsed;

        // ---- 落水/死亡定焦 ----
        float _deathHoldUntilUnscaled;
        Vector3 _deathHoldPosition;
        float _dipElapsed;
        float _dipDuration;
        float _dipAmount;
        bool _dipActive;

        /// <summary>本帧实际落到主相机上的取景（守卫测试用它逐帧比对相机实况）。</summary>
        public CameraFrame LastFrame { get; private set; }

        /// <summary>
        /// 像素吸附开关的运行时读数/覆写（出图对照与调试用；玩家链路不改它）。
        /// 关闭时相机走未吸附位姿，`LastFrame` 同步为未吸附——守卫测试的"相机 = LastFrame"仍成立。
        /// </summary>
        public bool PixelSnapEnabled
        {
            get { return enablePixelSnap; }
            set { enablePixelSnap = value; }
        }

        /// <summary>跟随状态机的时间参数。</summary>
        CameraFeelTimings Timings => new CameraFeelTimings(
            followTimeoutSeconds, detonationHoldSeconds, followReturnSeconds);

        /// <summary>
        /// 当前相机聚焦参考点（供"离相机中心最近"判定）。
        /// <b>返回去震屏的干净位置</b>：震屏是纯表现，不影响"选哪个角色当镜头目标"的判定。
        /// </summary>
        public Vector3 FocusPoint
        {
            get
            {
                if (_cleanInitialized)
                    return _cleanPosition;
                return mainCamera != null ? mainCamera.transform.position : transform.position;
            }
        }

        /// <summary>当前焦点目标（未平滑；诊断 / PlayMode 测试读数）。</summary>
        public Vector3 GoalPosition => _goalPosition;

        /// <summary>当前是否处于「远景模式」俯瞰。</summary>
        public bool OverviewActive => _overviewMode;

        /// <summary>当前生效的视野倍率（默认中间态 = 1.5×，远景 = [2.4, 3.4]）。</summary>
        public float CurrentOrthoScaleMultiplier => _overviewMultiplier;

        bool _overviewMode;
        bool _autoOverviewApplied;
        float _overviewMultiplier = CameraFraming.DefaultOrthoScaleMultiplier;
        bool _captureOrthoLocked;
        float _captureOrthoScale = 1f;

        /// <summary>当前跟随状态（调试/测试用）。</summary>
        public CameraFollowState FollowState => _followState;

        /// <summary>交互状态读数（camdiag 诊断用；未接线为 &lt;null&gt;）。</summary>
        public string InteractionStateForDiagnostics =>
            interaction != null ? interaction.State.ToString() : "<null>";

        /// <summary>
        /// <see cref="interaction"/> 是否来自**装配期注入**（而非 Awake 的一次性兜底）。
        /// 供 PlayMode 装配完整性测试区分"装配接线"与"兜底也能跑"——兜底成功不算过关。
        /// </summary>
        public bool InteractionWiredByAssembly { get; private set; }

        /// <summary>当前取景档目标（近景 / 远景两档之一；四舍五入读数，camdiag 与测试用）。</summary>
        public int RuntimeOrthoSize => Mathf.RoundToInt(_targetOrthoSize);

        /// <summary>运行时取景的等效"可见高度"（米）= 2 × OrthoSize。</summary>
        public float RuntimeVisibleMeters => _targetOrthoSize * 2f;

        /// <summary>
        /// 当前全景档 OrthoSize（禁多镜头距离：全景档 = 近景基准档，恒定），
        /// 读数保留只为 camdiag 打印兼容（<c>RemotePlayControl</c>）。
        /// </summary>
        public int PanoramaOrthoSize => Mathf.RoundToInt(CameraFraming.CloseUpOrthoSize);

        /// <summary>
        /// 相机当前朝向的世界方位角（度；0 = +Z，俯视顺时针——与 <see cref="ThrowParams.YawDegrees"/>
        /// 同约定）。交互控制器用它做投掷方向角的"玩家面向起步"。
        /// </summary>
        public float FocusYawDegrees
        {
            get
            {
                Vector3 toCamera = CameraFraming.ComputeFocusOffset(_targetYaw, _targetPitch, 1f);
                Vector3 forward = new Vector3(-toCamera.x, 0f, -toCamera.z);
                return Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
            }
        }

        /// <summary>
        /// 按场景跨度抬高远裁剪面（唯一写入者契约的**显式例外**：本类之外不得直写
        /// <c>farClipPlane</c>，统一经此入口——内部保底不低于 <see cref="CameraFraming.OrthoFarClip"/>）。
        /// 供 <see cref="BattleController.SetupBattleEnvironment"/> 按本关可达的最松取景档设置远裁剪。
        /// </summary>
        public void SetFarClipForSpan(float farClipPlane)
        {
            if (mainCamera == null)
                return;
            mainCamera.farClipPlane = Mathf.Max(CameraFraming.OrthoFarClip, farClipPlane);
        }

        /// <summary>
        /// 【出图专用】把取景覆写成「焦点 = 世界点、手动档 ortho」：只写目标值，随帧由既有
        /// 平滑收口。消费方是编辑器侧截图器（BattleHudScreenshot）——README/验收图要把
        /// <b>整张地图</b>收进画框并指向<b>本关</b>场地中心，而场景里烘的机位是装配那关的中心、
        /// 运行时恒定取景档也只保证 32 m 窗（禁多镜头距离的裁决管运行时，不管出图口径）。
        /// 游戏运行链路不得调用（显式聚焦与「居中」走各自入口）。
        /// </summary>
        public void ApplyCaptureFraming(Vector3 focusWorldPoint, float orthoSize)
        {
            _goalPosition = focusWorldPoint;
            _targetOrthoSize = Mathf.Max(1f, orthoSize);
            _cleanInitialized = true;

            float refHalfHeight = PixelScaleContract.ReferenceVisibleMeters * 0.5f;
            _captureOrthoScale = refHalfHeight > 0f
                ? Mathf.Max(1f, _targetOrthoSize / refHalfHeight)
                : 1f;
            _captureOrthoLocked = true;
            _overviewMultiplier = _captureOrthoScale;
            if (pixelRig != null)
                pixelRig.SetOrthoScaleMultiplier(_overviewMultiplier);
        }

        /// <summary>
        /// 【出图专用】把方位角与焦点瞬切到指定值：绕场地中心旋转的 GIF（每帧 yaw = i × 360 / N）
        /// 与慢速平移的 GIF（yaw 恒 0、焦点逐帧挪亚像素步）都用它。俯角恒基准 30°。
        /// <b>瞬切只服务出图</b>——相机行为契约 §6 的「除开局落位外不得瞬切」管的是玩家可感知链路，
        /// 出图口径走 <see cref="ApplyCaptureFraming"/> 这条出图例外口。本方法同时立即写一次
        /// 主相机（不等 LateUpdate），因为出图是在 Editor 的 update 回调里手动 <c>cam.Render()</c>。
        /// 调用起即锁定圆心，直到退 Play 都不再变：跟随态、落水定焦都改不了它。
        /// <paramref name="distanceMeters"/> 只改机位沿视线的距离：正交下画面不变，
        /// 后移可把前景大件推离近裁剪面（默认仍是 <see cref="CameraFraming.BaseDistance"/>）。
        /// </summary>
        public void ApplyCaptureYaw(float yawDegrees, Vector3 focusWorldPoint,
            float distanceMeters = CameraFraming.BaseDistance)
        {
            _captureFocus = focusWorldPoint;
            _captureFocusLocked = true;
            _captureDistance = Mathf.Max(1f, distanceMeters);
            _targetYaw = yawDegrees;
            _yaw = yawDegrees;
            _targetPitch = CameraFraming.BasePitchDegrees;
            _pitch = CameraFraming.BasePitchDegrees;
            _cleanPosition = _captureFocus;
            _cleanInitialized = true;

            if (mainCamera == null)
                return;
            Vector3 position = CameraFraming.ComputePosition(
                _cleanPosition, _yaw, _pitch, _captureDistance);
            Quaternion rotation = CameraFraming.ComputeRotationLooking(
                (_cleanPosition - position).normalized, 0f);
            ApplyFrame(ComposeFrame(position, rotation, _orthoSize));
        }

        void Awake()
        {
            ResolveInteractionOnce();
            ApplyLensClips();

            // 像素化 rig 与主相机同物体（BattleSceneSetup 装配）；未注入时一次性兜底取同物体组件。
            if (pixelRig == null && mainCamera != null)
                pixelRig = mainCamera.GetComponent<PixelartCameraRig>();

            _overviewMultiplier = CameraFraming.DefaultOrthoScaleMultiplier;
            if (pixelRig != null)
                pixelRig.SetOrthoScaleMultiplier(_overviewMultiplier);

            // 【全工程唯一瞬切点】对局开局从烘焙机位反推初始位姿（相机行为契约 #7 的唯一例外）：
            // 烘焙位置 = 场地中心 + 方位 0 / 俯角 30° 的基准偏移。
            if (mainCamera != null)
            {
                Vector3 offset = CameraFraming.ComputeFocusOffset(
                    0f, CameraFraming.BasePitchDegrees, CameraFraming.BaseDistance);
                _cleanPosition = mainCamera.transform.position - offset;
                _goalPosition = _cleanPosition;
                _cleanInitialized = true;
                _yaw = _targetYaw = 0f;
                _pitch = _targetPitch = CameraFraming.BasePitchDegrees;
            }
        }

        /// <summary>装配期注入优先；未注入时一次性兜底并吵闹（装配缺陷交给 PlayMode 断言钉住）。</summary>
        void ResolveInteractionOnce()
        {
            InteractionWiredByAssembly = interaction != null;
            if (interaction != null)
                return;

            interaction = FindObjectOfType<BattleInteractionController>();
            Log.Warn("[BattleCameraDriver] interaction 未经装配接线，已一次性兜底解析"
                     + (interaction != null ? "成功" : "失败（相机将停留在开局机位，拖拽旋转不生效）")
                     + "。修复：跑 CheckersBrawl.EditorTools.BattleLookupWiring.Wire（写 Battle.unity）。");
        }

        /// <summary>正交近/远裁剪写一次（常量单源 CameraFraming）。</summary>
        void ApplyLensClips()
        {
            if (mainCamera == null)
                return;
            mainCamera.nearClipPlane = CameraFraming.OrthoNearClip;
            mainCamera.farClipPlane = CameraFraming.OrthoFarClip;
        }

        void OnEnable()
        {
            _sceneUnloading = false;
            EventBus.Subscribe(BattleEvents.TurnEnded, OnTurnEnded);
            EventBus.Subscribe(BattleEvents.CameraFocusRequested, OnCameraFocusRequested);
            EventBus.Subscribe(BattleEvents.CameraCenterRequested, OnCameraCenterRequested);
            EventBus.Subscribe(BattleEvents.CameraOverviewToggleRequested, OnCameraOverviewToggleRequested);
            EventBus.Subscribe(BattleEvents.OperationChanged, OnOperationChanged);
            EventBus.Subscribe(BattleEvents.BattleStarted, OnBattleStarted);
            EventBus.Subscribe(BattleEvents.ActionSelected, OnActionSelected);
            EventBus.Subscribe(BattleEvents.ProjectileDetonated, OnProjectileDetonated);
            EventBus.Subscribe(BattleEvents.CrewDamaged, OnCrewDamaged);
            EventBus.Subscribe(BattleEvents.CrewDied, OnCrewDied);
            EventBus.Subscribe(BattleEvents.MatchFinished, OnMatchFinished);
        }

        void OnDisable()
        {
            // 【退订，不是再订阅】订阅/退订必须成对（把 Subscribe 抄进 OnDisable 会让订阅表翻倍）。
            EventBus.Unsubscribe(BattleEvents.TurnEnded, OnTurnEnded);
            EventBus.Unsubscribe(BattleEvents.CameraFocusRequested, OnCameraFocusRequested);
            EventBus.Unsubscribe(BattleEvents.CameraCenterRequested, OnCameraCenterRequested);
            EventBus.Unsubscribe(BattleEvents.CameraOverviewToggleRequested, OnCameraOverviewToggleRequested);
            EventBus.Unsubscribe(BattleEvents.OperationChanged, OnOperationChanged);
            EventBus.Unsubscribe(BattleEvents.BattleStarted, OnBattleStarted);
            EventBus.Unsubscribe(BattleEvents.ActionSelected, OnActionSelected);
            EventBus.Unsubscribe(BattleEvents.ProjectileDetonated, OnProjectileDetonated);
            EventBus.Unsubscribe(BattleEvents.CrewDamaged, OnCrewDamaged);
            EventBus.Unsubscribe(BattleEvents.CrewDied, OnCrewDied);
            EventBus.Unsubscribe(BattleEvents.MatchFinished, OnMatchFinished);

            // 兜底：任何情况下都不能把 timeScale 留在压低状态（否则整个工程"卡死"）。
            _sceneUnloading = true;
            RestoreTimeScale();
        }

        void LateUpdate()
        {
            float unscaledDt = Time.unscaledDeltaTime;

            AdvanceFollowState(unscaledDt);
            AdvancePushIn(unscaledDt);
            AdvanceHitStop(unscaledDt);
            AdvanceDip(unscaledDt);

            // ---- 按交互状态分派相机模式（拉模型：所有 Update 已跑完，无帧序竞态）----
            BattleIntentFrame intent = interaction != null ? interaction.LastIntent : default;
            InteractionState state = interaction != null
                ? interaction.State
                : InteractionState.FreeCamera;

            // 暂停中冻结相机输入（交互操作契约 E2）：保持位姿，恢复后继续。
            bool cameraInputAllowed = !BattlePause.IsPaused;
            if (cameraInputAllowed && InteractionRules.CameraAcceptsOrbit(state))
                ApplyOrbitInput(intent, unscaledDt);
            // 取景档输入不设入口：恒定一档（禁多镜头距离裁决），Tab 无相机职责
            //（docs/设计/操作与交互.md §恒定取景）；操作中的"取景冻结"由恒定一档天然成立。
            // Executing：跟随态，不接受任何相机输入。操作中：焦点锁定选中单位附近，
            // 右键拖拽可转方位（瞄准观察；取景档保持冻结）。

            // ---- 自由镜头输入：键盘平移 + 中键拖动 + 滚轮缩放（状态纯函数在 InteractionRules）----
            if (cameraInputAllowed && InteractionRules.CameraPanAllowed(state))
            {
                ApplyPanInput(intent, Time.deltaTime);
                ApplyMiddlePanInput(intent);
            }
            if (cameraInputAllowed && InteractionRules.CameraZoomAllowed(state))
                ApplyZoomInput(intent);

            // ---- 解析焦点目标（跟随态覆盖；其余用 _goalPosition）----
            // 出图圆心锁定期间不解析：LateUpdate 每帧仍会把 _goalPosition 解析成
            //「跟随弹体 > 落水定焦窗口 > _goalPosition」，而 360° 旋转出图要的是始终盯着给定世界点。
            _goalPosition = _captureFocusLocked ? _captureFocus : ResolveGoalPosition();

            // ---- 平滑 ----
            float focusScale = _followState == CameraFollowState.FollowProjectile
                ? CameraFeelRules.ProjectileFollowFocusScale
                : 1f;
            float t = CameraFeelRules.ApproachAlpha(focusLerpPerSecond * focusScale, Time.deltaTime);
            if (!_cleanInitialized)
            {
                _cleanPosition = _goalPosition;
                _cleanInitialized = true;
            }
            else
            {
                _cleanPosition = Vector3.Lerp(_cleanPosition, _goalPosition, t);
            }

            SmoothManualCamera(Time.deltaTime);

            // ---- 震屏采样：玩家按住左键期间一律为 0，保证不影响瞄准精度判定 ----
            Vector2 shake2D = Vector2.zero;
            float roll = 0f;
            if (enableShake && !intent.PrimaryHeld
                && _shakeElapsed < _shakeDuration && _shakeDuration > 0f)
            {
                shake2D = CameraFeelRules.ShakeOffset2D(
                    _shakeElapsed, _shakeDuration, _shakeAmplitude, _shakeFrequency, _shakePhase);
                roll = CameraFeelRules.ShakeRoll(
                    _shakeElapsed, _shakeDuration, _shakeRoll, _shakeFrequency, _shakePhase);
            }
            _shakeElapsed += unscaledDt;
            _shakeJustStarted = false;

            float dipOffset = _dipActive
                ? CameraFeelRules.DrownDipOffset(_dipElapsed, _dipDuration, _dipAmount)
                : 0f;

            // ---- 组装本帧取景 ----
            Vector3 appliedFocus = ResolveAppliedFocus();
            Vector3 basePosition = CameraFraming.ComputePosition(
                appliedFocus, _yaw, _pitch,
                _captureFocusLocked ? _captureDistance : CameraFraming.BaseDistance);

            // 朝向 = 看向焦点（环绕重瞄 = 画面绕焦点转动）。
            Quaternion rotation = CameraFraming.ComputeRotationLooking(
                (appliedFocus - basePosition).normalized, roll);

            Vector3 position = basePosition + Vector3.up * dipOffset
                + CameraFraming.PlaneOffsetToWorld(shake2D, rotation);

            if (!Mathf.Approximately(_orthoSize, _targetOrthoSize))
                _orthoSize = Mathf.Lerp(_orthoSize, _targetOrthoSize,
                    CameraFeelRules.ApproachAlpha(orthoSmoothingPerSecond, Time.deltaTime));

            float targetOverview = _captureOrthoLocked
                ? _captureOrthoScale
                : (_overviewMode ? ComputeOverviewScale() : CameraFraming.DefaultOrthoScaleMultiplier);
            if (!Mathf.Approximately(_overviewMultiplier, targetOverview))
            {
                _overviewMultiplier = Mathf.Lerp(_overviewMultiplier, targetOverview,
                    CameraFeelRules.ApproachAlpha(orthoSmoothingPerSecond, unscaledDt));
                if (Mathf.Abs(_overviewMultiplier - targetOverview) < 0.005f)
                    _overviewMultiplier = targetOverview;
            }
            if (pixelRig != null)
                pixelRig.SetOrthoScaleMultiplier(_overviewMultiplier);

            float orthoSize = CameraFraming.ComposeOrthoSize(
                _orthoSize,
                _pushInActive, _pushInElapsed, selectionPushInDurationSeconds, selectionPushInDegrees);

            var frame = ComposeFrame(position, rotation, orthoSize);
            LastFrame = frame;
            ApplyFrame(frame);
        }

        /// <summary>
        /// 组装一帧取景并套上**像素吸附**（相机位置在视图平面取整到 1/36 米）。
        /// 所有落相机的路径（正常 LateUpdate 与出图直写）都必须经过这里，
        /// 保证 `LastFrame` 与相机实况逐位一致，也保证出图帧同样锁在像素格上。
        /// </summary>
        CameraFrame ComposeFrame(Vector3 position, Quaternion rotation, float orthoSize)
        {
            if (enablePixelSnap)
            {
                float snapUnit = pixelRig != null ? pixelRig.UnitSize : PixelScaleContract.ArtPixelMeters;
                position = PixelSnapRule.SnapCameraPosition(position, rotation, snapUnit);
            }

            return new CameraFrame
            {
                Position = position,
                Rotation = rotation,
                OrthoSize = orthoSize,
            };
        }

        /// <summary>
        /// 把一帧取景写到主相机。**全工程只有这里写主相机的 transform**——
        /// 【距离不写（禁多镜头距离）】ortho 由 rig 的
        /// <c>deriveOrthographicSize</c> 模式按「画布高 × 1/36 米 × 视野倍率」自反推，
        /// 本驱动只管位置/朝向；取景/聚焦/全景的距离语义在 <see cref="CameraFraming"/> 恒定。
        /// </summary>
        void ApplyFrame(in CameraFrame frame)
        {
            if (mainCamera == null)
                return;
            mainCamera.transform.SetPositionAndRotation(frame.Position, frame.Rotation);
        }

        // ------------------------------------------------------------------
        // 模式输入
        // ------------------------------------------------------------------

        /// <summary>
        /// 拖拽转方位（自由镜头与选中**共用**，创始人裁决「以焦点为锚拖动旋转、俯仰角不变」）：
        /// 右键拖拽（超过阈值）只加经防晕眩限幅的方位角目标；俯角目标恒基准 30°；焦点不动——
        /// 焦点 = 上次显式引导点（开局为场地中心，血条方块 / 居中按钮可平滑引导）。
        /// 现实值由 <see cref="SmoothManualCamera"/> 指数平滑逼近（两态手感一致）。
        /// </summary>
        void ApplyOrbitInput(in BattleIntentFrame intent, float deltaTime)
        {
            _targetPitch = CameraFraming.BasePitchDegrees;
            if (intent.OrbitDragHeld)
                _targetYaw += CameraOrbitFeel.ClampOrbitYawDelta(intent.LookYawDelta, deltaTime);
        }

        /// <summary>
        /// 键盘平移：沿当前 yaw 的地面 forward / right 推 <see cref="_goalPosition"/>（目标值，不直写位姿），
        /// 速度 = 基线 10 m/s × 当前缩放倍数（屏幕上的移动速度恒定）；焦点钳在场地外扩 10 米内。
        /// </summary>
        void ApplyPanInput(in BattleIntentFrame intent, float deltaTime)
        {
            bool restrictWasd = interaction != null && interaction.ConsumesWasdForOperation;
            float h = restrictWasd ? intent.ArrowPanHorizontal : intent.PanHorizontal;
            float v = restrictWasd ? intent.ArrowPanVertical : intent.PanVertical;
            if (Mathf.Abs(h) < 0.01f && Mathf.Abs(v) < 0.01f)
                return;

            float speed = panMetersPerSecond * PixelartZoom.Current * _overviewMultiplier;
            Vector3 delta = CameraFraming.PanDelta(new Vector2(h, v), _yaw, speed, deltaTime);
            _goalPosition = ClampToArena(_goalPosition + delta);
        }

        /// <summary>
        /// 中键拖动平移：鼠标拖动多少屏像素，焦点就在地面反向移动多少世界米
        /// （正交相机下 1 屏像素 = 2×orthoSize/屏高 米；再除以管线缩放倍数，
        /// 保证放大后画面仍跟手）。方向 = 反鼠标位移，符合“抓着地图拖”的行业惯例。
        /// </summary>
        void ApplyMiddlePanInput(in BattleIntentFrame intent)
        {
            if (!intent.MiddleDragHeld || intent.MiddlePanDelta.sqrMagnitude < 0.01f)
                return;

            float worldPerPixel = 0.02f;
            if (mainCamera != null && mainCamera.orthographic && Screen.height > 0)
                worldPerPixel = mainCamera.orthographicSize * 2f / Screen.height;
            worldPerPixel /= Mathf.Max(1f, PixelartZoom.Current);

            _goalPosition = ClampToArena(_goalPosition
                + CameraFraming.PanDragDelta(intent.MiddlePanDelta, _yaw, worldPerPixel));
        }

        /// <summary>滚轮缩放：目标值乘 <see cref="PixelScaleContract.ZoomStep"/> 的格数次方，钳 [1, 4]。</summary>
        void ApplyZoomInput(in BattleIntentFrame intent)
        {
            PixelartZoom.Scroll(intent.ZoomDelta);
        }

        /// <summary>焦点钳制：场地范围（本关图幅，原点 0,0）外扩 <see cref="ArenaPanMarginMeters"/>。</summary>
        Vector3 ClampToArena(Vector3 point)
        {
            BattlePlan plan = battle != null ? battle.Plan : null;
            if (plan == null)
                return point;

            point.x = Mathf.Clamp(point.x, -ArenaPanMarginMeters, plan.WorldWidth + ArenaPanMarginMeters);
            point.z = Mathf.Clamp(point.z, -ArenaPanMarginMeters, plan.WorldDepth + ArenaPanMarginMeters);
            return point;
        }

        /// <summary>位姿平滑：方位与俯角目标一律指数逼近（自由/环绕两态同手感）。</summary>
        void SmoothManualCamera(float deltaTime)
        {
            float t = CameraFeelRules.ApproachAlpha(orbitSmoothingPerSecond, deltaTime);
            if (!Mathf.Approximately(_yaw, _targetYaw))
                _yaw = Mathf.Lerp(_yaw, _targetYaw, t);
            if (!Mathf.Approximately(_pitch, _targetPitch))
                _pitch = Mathf.Lerp(_pitch, _targetPitch, t);
        }

        // ------------------------------------------------------------------
        // 焦点目标解析
        // ------------------------------------------------------------------

        /// <summary>本帧的焦点目标：跟随弹体 > 落水定焦窗口 > _goalPosition。
        /// 不按选中状态锁定单位：选中只标记，镜头只由平移 / 显式居中请求改变。</summary>
        Vector3 ResolveGoalPosition()
        {
            switch (_followState)
            {
                case CameraFollowState.FollowProjectile:
                    return _followTarget != null ? _followTarget.position : _followLastPosition;

                case CameraFollowState.DetonationHold:
                    return _deathHoldUntilUnscaled > Time.unscaledTime
                        ? _deathHoldPosition
                        : _goalPosition;

                case CameraFollowState.ReturnToFocus:
                    return _returnGoal;
            }

            // None：落水定焦窗口内先看落水点；其余维持 _goalPosition。
            if (Time.unscaledTime < _deathHoldUntilUnscaled)
                return _deathHoldPosition;
            return _goalPosition;
        }

        /// <summary>本帧的取景焦点：跟随弹体 → 弹体精确位置（无平滑，原链阻尼 0 语义）；其余 → 平滑焦点。</summary>
        Vector3 ResolveAppliedFocus()
        {
            if (_followState == CameraFollowState.FollowProjectile && _followTarget != null)
                return _followTarget.position;
            return _cleanPosition;
        }

        // ------------------------------------------------------------------
        // 震屏
        // ------------------------------------------------------------------

        float CurrentShakeAmplitude()
        {
            if (_shakeDuration <= 0f || _shakeElapsed <= 0f || _shakeElapsed >= _shakeDuration)
                return 0f;
            return _shakeAmplitude * CameraFeelRules.ShakeEnvelope(_shakeElapsed / _shakeDuration);
        }

        void ApplyShake(in ShakeProfile profile)
        {
            if (!enableShake || !profile.IsActive)
                return;

            // 不叠加：只有更强者才替换（避免 AoE 同时命中多单位时连抖）。
            bool shakePlaying = _shakeJustStarted
                                || (_shakeElapsed > 0f && _shakeElapsed < _shakeDuration);
            float currentAmplitude = _shakeJustStarted
                ? _shakeAmplitude
                : CurrentShakeAmplitude();
            if (shakePlaying && !CameraFeelRules.ShouldReplaceShake(currentAmplitude, profile.Amplitude))
                return;

            _shakeElapsed = 0f;
            _shakeDuration = profile.DurationSeconds;
            _shakeAmplitude = profile.Amplitude;
            _shakeRoll = profile.RollDegrees;
            _shakeFrequency = profile.FrequencyHz;
            _shakePhase = Random.Range(0f, Mathf.PI * 2f);
            _shakeJustStarted = true;
        }

        // ------------------------------------------------------------------
        // 顿帧（timeScale 瞬时压低再恢复）
        // ------------------------------------------------------------------

        void StartHitStop()
        {
            if (!enableHitStop || _sceneUnloading)
                return;

            // 暂停中不启动顿帧（timeScale 已被 BattlePause 归 0，两者都改 timeScale 会互相踩）。
            if (BattlePause.IsPaused)
                return;

            bool matchOver = battle != null && battle.IsMatchOver;
            if (!CameraFeelRules.ShouldApplyHitStop(matchOver, sceneTransitioning: false, Time.timeScale))
                return;

            float duration = CameraFeelRules.ClampHitStopDuration(hitStopDurationSeconds);
            float scale = CameraFeelRules.ClampHitStopTimeScale(hitStopTimeScale);
            if (duration <= 0f || scale >= 1f || !CameraFeelRules.IsHitStopSafe(duration, scale))
                return;

            if (!_hitStopActive)
                _hitStopSavedTimeScale = Time.timeScale;

            _hitStopActive = true;
            _hitStopRemaining = duration;
            Time.timeScale = scale;
        }

        void AdvanceHitStop(float unscaledDt)
        {
            if (!_hitStopActive)
                return;

            _hitStopRemaining -= unscaledDt;
            if (_hitStopRemaining <= 0f)
                RestoreTimeScale();
        }

        void RestoreTimeScale()
        {
            if (!_hitStopActive)
                return;

            _hitStopActive = false;
            // 顿帧期间玩家可能按了暂停（timeScale 被压到 0）：此时不能把 saved 值(1)盖回去，
            // 否则"暂停"被静默解除——保持 0，等 BattlePause.Resume 统一恢复。
            Time.timeScale = BattlePause.IsPaused ? 0f : _hitStopSavedTimeScale;
            _hitStopSavedTimeScale = 1f;
        }

        // ------------------------------------------------------------------
        // 跟随状态机
        // ------------------------------------------------------------------

        void BeginFollowProjectile(WeaponProjectile projectile)
        {
            if (projectile == null || projectile.transform == null)
                return;

            _followProjectile = projectile;
            _followCrew = null;
            BeginFollow(projectile.transform);
        }

        void BeginFollowCrew(CrewBase crew)
        {
            if (crew == null)
                return;

            _followCrew = crew;
            _followProjectile = null;
            BeginFollow(crew.transform);
        }

        void BeginFollow(Transform target)
        {
            _followTarget = target;
            _followState = CameraFollowState.FollowProjectile;
            _followStateElapsed = 0f;
            _followLastPosition = target.position;
            // 演出结束回到**开场前的焦点**（不是选中单位）：自由镜头下玩家可能已平移到别处。
            _returnGoal = _cleanPosition;
        }

        /// <summary>结束跟随并停在 <paramref name="position"/>（平滑焦点同步搬过去，切回不跳帧）。</summary>
        void EndFollowAt(Vector3 position)
        {
            _followLastPosition = position;
            _cleanPosition = position;
            _goalPosition = position;
            _cleanInitialized = true;

            _followCrew = null;
            _followProjectile = null;
            _followTarget = null;
        }

        void CancelFollow()
        {
            if (_followState == CameraFollowState.None && _followTarget == null)
                return;

            _followState = CameraFollowState.None;
            _followTarget = null;
            _followCrew = null;
            _followProjectile = null;
            _followStateElapsed = 0f;
        }

        bool IsFollowTargetActive()
        {
            // 抛自己：AddForce 的冲量要到下一个物理步才体现速度，开局给一个短暂宽限。
            if (_followCrew != null)
                return _followCrew.IsMoving() || _followStateElapsed < 0.2f;

            if (_followProjectile != null)
                return _followProjectile.IsInFlight;

            return false;
        }

        void AdvanceFollowState(float unscaledDt)
        {
            if (_followState == CameraFollowState.None)
                return;

            // 目标被销毁（非引爆路径，如出界）→ 视为 TargetLost。
            CameraFollowTrigger trigger = CameraFollowTrigger.None;
            if (_followState == CameraFollowState.FollowProjectile && _followTarget == null)
                trigger = CameraFollowTrigger.TargetLost;

            CameraFollowState next = CameraFeelRules.Advance(
                _followState, trigger, IsFollowTargetActive(), _followStateElapsed + unscaledDt, Timings);

            if (next == _followState)
            {
                if (_followState == CameraFollowState.FollowProjectile && _followTarget != null)
                    _followLastPosition = _followTarget.position;
                _followStateElapsed += unscaledDt;
                return;
            }

            // 进入 DetonationHold 由 OnProjectileDetonated 直接设定；此处只处理其余迁移。
            if (next == CameraFollowState.None || next == CameraFollowState.ReturnToFocus)
            {
                _followTarget = null;
                _followCrew = null;
                _followProjectile = null;
                if (next == CameraFollowState.ReturnToFocus)
                {
                    // 从落点平滑回开场焦点（_returnGoal 在 BeginFollow 已捕获），不瞬移。
                    _goalPosition = _returnGoal;
                }
            }

            _followState = next;
            _followStateElapsed = 0f;
        }

        // ------------------------------------------------------------------
        // 推近 / 下压
        // ------------------------------------------------------------------

        void StartPushIn()
        {
            if (selectionPushInDegrees <= 0f || selectionPushInDurationSeconds <= 0f)
                return;

            _pushInElapsed = 0f;
            _pushInActive = true;
        }

        void AdvancePushIn(float unscaledDt)
        {
            if (!_pushInActive)
                return;

            _pushInElapsed += unscaledDt;
            if (_pushInElapsed >= selectionPushInDurationSeconds)
            {
                _pushInElapsed = selectionPushInDurationSeconds;
                _pushInActive = false;
            }
        }

        void StartDrownDip(Vector3 position)
        {
            _deathHoldUntilUnscaled = Time.unscaledTime + CameraFeelRules.DrownFocusHoldSeconds;
            _deathHoldPosition = position;
            _dipActive = true;
            _dipElapsed = 0f;
            _dipDuration = CameraFeelRules.DrownDipDurationSeconds;
            _dipAmount = drownDipWorldUnits;
        }

        void AdvanceDip(float unscaledDt)
        {
            if (!_dipActive)
                return;

            _dipElapsed += unscaledDt;
            if (_dipElapsed >= _dipDuration)
            {
                _dipElapsed = _dipDuration;
                _dipActive = false;
            }
        }

        // ------------------------------------------------------------------
        // EventBus 回调
        // ------------------------------------------------------------------

        void OnBattleStarted(BattleStartedPayload payload)
        {
            _overviewMode = false;
            _autoOverviewApplied = false;
            _captureOrthoLocked = false;
            _overviewMultiplier = CameraFraming.DefaultOrthoScaleMultiplier;
            if (pixelRig != null)
                pixelRig.SetOrthoScaleMultiplier(_overviewMultiplier);
            EventBus.Publish(BattleEvents.CameraOverviewChanged, false);
        }

        void OnOperationChanged(OperationChangedPayload payload)
        {
            if (payload.Active)
            {
                if (InteractionRules.ShouldAutoOverview(payload.IsWeapon, payload.WeaponId) && !_overviewMode)
                    SetOverviewMode(true, autoApplied: true);
                else
                    _autoOverviewApplied = false;
            }
            else if (_autoOverviewApplied)
            {
                SetOverviewMode(false, autoApplied: false);
            }
        }

        void OnCameraOverviewToggleRequested()
        {
            if (interaction != null && !InteractionRules.CameraOverviewAllowed(interaction.State))
                return;

            SetOverviewMode(!_overviewMode, autoApplied: false);
        }

        void SetOverviewMode(bool enabled, bool autoApplied)
        {
            _overviewMode = enabled;
            _autoOverviewApplied = enabled && autoApplied;
            if (enabled)
            {
                float overviewSpan = CameraFraming.PanoramaOrthoSizeForSpan(
                    battle != null && battle.Plan != null
                        ? Mathf.Max(battle.Plan.WorldWidth, battle.Plan.WorldDepth)
                        : CameraFraming.DefaultWorldSpan) * ComputeOverviewScale();
                SetFarClipForSpan(CameraFraming.MinFarClipForOrthoSize(overviewSpan));
            }
            EventBus.Publish(BattleEvents.CameraOverviewChanged, _overviewMode);
        }

        float ComputeOverviewScale()
        {
            BattlePlan plan = battle != null ? battle.Plan : null;
            if (plan == null)
                return CameraFraming.OverviewScaleFallback;
            return CameraFraming.ComputeOverviewScale(plan.WorldWidth, plan.WorldDepth);
        }

        void OnTurnEnded(int teamNumber)
        {
            // 只借"回合结束"这个时机清落水定焦窗口（若有残留）与自动拉开的远景。
            _deathHoldUntilUnscaled = 0f;
            if (_autoOverviewApplied)
                SetOverviewMode(false, autoApplied: false);
        }

        void OnCameraFocusRequested(Transform target)
        {
            // 显式聚焦（点血条角色方块）：自由 / 选中态平滑挪焦点；操作中锁焦、执行中跟随，不抢。
            if (target == null)
                return;
            if (interaction != null && !InteractionRules.CameraCenterAllowed(interaction.State))
                return;

            FocusOn(target);
        }

        void OnCameraCenterRequested()
        {
            // 「居中」按钮：选中单位 > 当前回合行动单位；只在自由 / 选中态生效。
            if (interaction != null && !InteractionRules.CameraCenterAllowed(interaction.State))
                return;

            CrewBase selected = interaction != null ? interaction.SelectedCharacter : null;
            CrewBase acting = battle != null ? battle.CurrentTurnCenterUnit : null;
            switch (InteractionRules.ResolveCameraCenterTarget(
                selected != null && selected.Alive, acting != null && acting.Alive))
            {
                case CameraCenterTarget.SelectedUnit:
                    FocusOn(selected.transform);
                    break;
                case CameraCenterTarget.ActingUnit:
                    FocusOn(acting.transform);
                    break;
            }
        }

        /// <summary>平滑把焦点挪向目标（目标值，不直写位姿；推近表现与血条聚焦同源）。</summary>
        void FocusOn(Transform target)
        {
            if (target == null)
                return;
            _goalPosition = CameraFraming.FocusTargetPoint(target.position);
            StartPushIn();
        }

        void OnActionSelected(ActionSelectedPayload action)
        {
            if (battle == null)
                return;

            switch (action.Kind)
            {
                case BattleActionKind.UseWeapon:
                {
                    WeaponProjectile projectile = FindNewestInFlightProjectile();
                    if (projectile != null)
                        BeginFollowProjectile(projectile);
                    break;
                }

                case BattleActionKind.ThrowSelf:
                {
                    CrewBase crew = FindCrew(action.CrewId);
                    if (crew != null)
                        BeginFollowCrew(crew);
                    break;
                }
            }
        }

        void OnProjectileDetonated(ProjectileDetonatedPayload detonated)
        {
            bool wasFollowing = _followState == CameraFollowState.FollowProjectile;
            if (wasFollowing)
            {
                // 事件在 Destroy(gameObject) 之前同步发布，此处切回是安全的。
                EndFollowAt(detonated.Position);
                _followState = CameraFollowState.DetonationHold;
                _followStateElapsed = 0f;
                _goalPosition = detonated.Position;
            }

            StartExplosionShake(detonated);

            // 顿帧只在"这一炸在观感范围内"时施加：远端地雷自爆不该让整局卡一下。
            if (IsImpactVisible(detonated))
                StartHitStop();
        }

        void OnCrewDamaged(CrewDamagedPayload damaged)
        {
            if (!enableShake)
                return;

            if (damaged.MaxHealth <= 0)
                return;

            float ratio = Mathf.Clamp01(damaged.Damage / damaged.MaxHealth);
            float amplitude = maxShakeAmplitude * shakeAmplitudeScale * 0.4f * ratio;
            if (amplitude <= 0.001f)
                return;

            // "命中反馈"：比爆炸弱得多；爆炸随后到达时会以更强振幅替换它（strongest-wins）。
            ApplyShake(new ShakeProfile(
                amplitude, 0f, shakeDurationSeconds * 0.5f, shakeFrequencyHz));
        }

        void OnCrewDied(CrewDiedPayload died)
        {
            if (battle == null)
                return;

            CrewBase crew = FindCrew(died.CrewId);
            if (crew == null)
                return;

            if (crew.Drowned)
            {
                // §4.4 落水即死：焦点短暂停在落水点并轻微下压。
                StartDrownDip(crew.transform.position);
            }
            else if (enableShake)
            {
                ApplyShake(new ShakeProfile(
                    CameraFeelRules.DeathShakeAmplitude * shakeAmplitudeScale,
                    0f, shakeDurationSeconds * 0.6f, shakeFrequencyHz));
            }
        }

        void OnMatchFinished(MatchFinishedPayload payload)
        {
            _pushInActive = false;
            CancelFollow();
            _dipActive = false;
            _deathHoldUntilUnscaled = 0f;
            RestoreTimeScale();
        }

        void StartExplosionShake(ProjectileDetonatedPayload detonated)
        {
            if (!enableShake)
                return;

            float radiusWorld = ExplosionRadiusWorld(detonated.Weapon);
            float distance = Vector3.Distance(_cleanPosition, detonated.Position);
            ShakeProfile profile = CameraFeelRules.ExplosionShake(
                distance, radiusWorld,
                maxShakeAmplitude * shakeAmplitudeScale, maxShakeRollDegrees,
                shakeDurationSeconds, shakeFrequencyHz);
            ApplyShake(profile);
        }

        /// <summary>爆炸在观感范围内（震屏衰减不为 0）。用于决定是否施加顿帧。</summary>
        bool IsImpactVisible(ProjectileDetonatedPayload detonated)
        {
            float radiusWorld = ExplosionRadiusWorld(detonated.Weapon);
            float distance = Vector3.Distance(_cleanPosition, detonated.Position);
            return CameraFeelRules.ShakeFalloff(distance, radiusWorld) >= CameraFeelRules.MinShakeFalloff;
        }

        /// <summary>
        /// 爆炸半径（米）：按引爆武器解析爆炸参数（无爆炸数据的占位武器回落标准炸弹），
        /// 与实弹结算共用 <see cref="ProjectileTriggerRules.ResolveExplosionParams"/> 和
        /// <see cref="BattleAiRules.BlastRadiusWorld"/>，震屏/顿帧的衰减圈与真实命中圈自洽。
        /// </summary>
        static float ExplosionRadiusWorld(WeaponId weapon)
        {
            if (WeaponCatalog.TryGet(weapon, out WeaponStats stats))
                return BattleAiRules.BlastRadiusWorld(stats);
            return LevelGeometry.PixelsToUnits(ExplosionResolver.Radius(StandardBombRules.ExplosionSize));
        }

        // ------------------------------------------------------------------
        // 查找工具（全部走 battle 的公开只读列表，不用 GameObject.Find）
        // ------------------------------------------------------------------

        WeaponProjectile FindNewestInFlightProjectile()
        {
            if (battle == null)
                return null;
            IReadOnlyList<WeaponProjectile> all = battle.AllProjectiles;
            for (int i = all.Count - 1; i >= 0; i--)
            {
                WeaponProjectile projectile = all[i];
                if (projectile != null && projectile.IsInFlight)
                    return projectile;
            }

            return null;
        }

        CrewBase FindCrew(int crewId)
        {
            if (battle == null)
                return null;
            IReadOnlyList<CrewBase> all = battle.AllCrews;
            for (int i = 0; i < all.Count; i++)
            {
                CrewBase crew = all[i];
                if (crew != null && crew.CrewId == crewId)
                    return crew;
            }

            return null;
        }
    }
}
