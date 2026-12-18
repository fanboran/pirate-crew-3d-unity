using System;
using System.Collections.Generic;
using CheckersBrawl.Campaign;
using CheckersBrawl.Core;
using CheckersBrawl.CrewManagement;
using CheckersBrawl.Audio;
using CheckersBrawl.Battle;
using CheckersBrawl.Combat;
using CheckersBrawl.Data;
using CheckersBrawl.Roguelike;
using CheckersBrawl.UI.Stick.Controls;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using CheckersBrawl.UI.Skin;

namespace CheckersBrawl.UI
{
    /// <summary>
    /// 战斗 HUD：战斗状态一律经 <see cref="BattleApi"/> 读（交互状态由战斗侧的交互控制器唯一持有）。
    ///
    /// 【信息架构】
    ///   · 世界图两翼是自适应棋列，血量与残影分段，点击分段定位对应单位。
    ///   · 图下回合及胜负目标；队色标记本回合行动方。
    ///   · 左下为选中棋子的血量、实际持有物、跳跃/结束图标，操作时换为读数面板。
    ///   · 右下是居中/缩放和当前动作提示，窄屏折行。
    ///   · 底部无文字钮：暂停走 P，返回走 Esc → 退出确认（确认后 GoBack 回上一页）；
    ///     暂停面板内的返回钮走同一张确认弹窗（Esc 矩阵由交互控制器解析，经本类公开口开合面板）。
    ///
    /// 【架构约定】引用一律 <c>[SerializeField]</c>（<c>BattleUiTheme.WireHud</c> 回写）；
    /// 状态刷新全部 EventBus 事件驱动；皮肤 / 字号 / 颜色一律 <see cref="UiSkin"/> Token。
    /// 战斗对象只出现在下面三个序列化端口里（装配注入口），其余成员一律不认识战斗类。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed partial class BattleHud : MonoBehaviour
    {
        /// <summary>矮画布阈值（画布格）：保留小地图自身的窄画幅布局判断。</summary>
        internal const float ShortCanvasHeight = 300f;

        /// <summary>操作菜单头条的 HP 条（凹槽 + ghost + fill）。</summary>
        [Serializable]
        public sealed class HpBarView
        {
            public Image track;
            public Image ghost;
            public Image fill;
        }

        // ------------------------------------------------------------------
        // 序列化引用
        // ------------------------------------------------------------------

        [Header("战场引用（装配注入口：Awake 里交给 BattleApi，此后不再直连）")]
        [SerializeField] BattleController battle;
        [SerializeField] TurnManager turnManager;
        [SerializeField] BattleInteractionController interaction;

        [Header("顶栏双队血条")]
        [SerializeField] TeamBarView teamBarRed;
        [SerializeField] TeamBarView teamBarBlue;

        [Header("回合徽章（中央，底色随行动阵营变红/蓝）")]
        [SerializeField] Image badgeRing;

        /// <summary>战斗阶段提示；不占相机按钮的输入区域。</summary>
        [SerializeField] MaskableGraphic sideHint;
        Canvas _canvas;
        RectTransform _canvasRect;

        [Header("操作菜单（贴底靠左，选中·浏览态）")]
        [SerializeField] GameObject weaponPanelRoot;
        [SerializeField] MaskableGraphic unitNameText;
        [SerializeField] HpBarView unitHpBar;
        [SerializeField] MaskableGraphic weaponNameText;
        [SerializeField] MaskableGraphic weaponDescText;
        [Tooltip("17 个武器图标格按钮，索引 = WeaponId 枚举值。")]
        [SerializeField] Button[] weaponButtons = new Button[17];
        [Tooltip("与 weaponButtons 一一对应的格底（染色 / 选中金）。")]
        [SerializeField] Image[] weaponFrames = new Image[17];
        [Tooltip("与 weaponButtons 一一对应的余弹数角标（可选）。")]
        [SerializeField] MaskableGraphic[] weaponAmmoTexts = new MaskableGraphic[17];
        [SerializeField] PawnPortraitAnimator weaponPortrait;
        [SerializeField] Button throwSelfButton;
        [SerializeField] Button endGoButton;

        [Header("操作 HUD（贴底靠左，操作中态；与操作菜单互斥）")]
        [Tooltip("操作面板根（窗体标题=武器/跳跃；左侧常驻棋子头像；右侧图标+8格斜角槽+读数+确认/取消钮）。")]
        [SerializeField] GameObject operationPanelRoot;
        [SerializeField] PawnPortraitAnimator operationPortrait;
        [SerializeField] MaskableGraphic operationHeaderText;
        [SerializeField] MaskableGraphic operationStatusText;
        [SerializeField] MaskableGraphic operationHintText;
        [SerializeField] MaskableGraphic yawReadoutText;
        [SerializeField] MaskableGraphic elevationReadoutText;
        [SerializeField] MaskableGraphic powerReadoutText;
        [SerializeField] Image operationPrimaryIcon;
        [SerializeField] Image operationSecondaryIcon;
        [SerializeField] Image operationTertiaryIcon;
        [SerializeField] Image operationStatusIcon;
        [SerializeField] Image[] operationGaugeSegments = new Image[8];
        [SerializeField] Sprite opDistanceSprite;
        [SerializeField] Sprite opAngleSprite;
        [SerializeField] Sprite opHeightSprite;
        [SerializeField] Sprite opPowerSprite;
        [SerializeField] Sprite opYawSprite;
        [SerializeField] Sprite opStatusOkSprite;
        [SerializeField] Sprite opStatusBlockedSprite;
        [SerializeField] Sprite opStatusClampedSprite;
        [SerializeField] Sprite opStatusWaterSprite;
        [SerializeField] Button confirmOperationButton;
        [SerializeField] Button cancelOperationButton;

        [Header("相机控制钮")]
        [SerializeField] Button centerButton;
        [SerializeField] SketchButton overviewButton;

        [Header("暂停面板")]
        [SerializeField] GameObject pausePanelRoot;
        [SerializeField] RectTransform pauseCard;
        [SerializeField] Button resumeButton;
        [SerializeField] Button pauseRestartButton;
        [SerializeField] Button pauseBackButton;

        [Header("返回确认弹窗")]
        [SerializeField] GameObject confirmDialogRoot;
        [SerializeField] RectTransform confirmCard;
        [SerializeField] MaskableGraphic confirmMessage;
        [SerializeField] Button confirmOkButton;
        [SerializeField] Button confirmCancelButton;

        [Header("结算面板")]
        [SerializeField] GameObject settlementPanelRoot;
        [SerializeField] RectTransform settlementCard;
        [SerializeField] MaskableGraphic settlementTitleText;
        [SerializeField] MaskableGraphic settlementLinesText;
        [SerializeField] Button settlementRestartButton;
        [SerializeField] Button settlementBackButton;

        // ------------------------------------------------------------------
        // 运行时状态
        // ------------------------------------------------------------------

        /// <summary>这一局是否战役局（结算面板按它决定显示哪些行）。</summary>
        bool _campaignBattle;


        UiMotion _motion;
        CanvasGroup _panelGroup;
        RectTransform _panelRect;
        bool _panelVisible;
        /// <summary>首次状态直接落位（不打动效、不出声），之后的翻转才播动效。</summary>
        bool _panelResolved;

        /// <summary>操作读数上一次显示的缓存键（变化才写文本，避免逐帧写字符串）。</summary>
        int _lastReadoutYaw = int.MinValue;
        int _lastReadoutElevation = int.MinValue;
        int _lastReadoutPower = int.MinValue;
        int _lastReadoutStatus = int.MinValue;
        bool _lastReadoutPointMode;

        /// <summary>当前操作名(状态指示钮「操作中」态用,交互操作契约 §G1;空串 = 非操作中)。</summary>
        string _operationLabel = string.Empty;
        bool _operationIsWeapon;

        // ------------------------------------------------------------------
        // 装配自检（供 PlayMode 结构断言）
        // ------------------------------------------------------------------

        /// <summary>HUD 是否已接好核心战场引用。</summary>
        public bool HasCoreReferences => battle != null && turnManager != null && interaction != null;

        /// <summary>武器槽位数（应为 17）。</summary>
        public int WeaponSlotCount => weaponButtons != null ? weaponButtons.Length : 0;

        /// <summary>17 个武器格是否全部接好。</summary>
        public bool HasWeaponWiring
        {
            get
            {
                if (weaponButtons == null || weaponButtons.Length != 17)
                    return false;
                if (weaponFrames == null || weaponFrames.Length != 17)
                    return false;

                for (int i = 0; i < 17; i++)
                {
                    if (weaponButtons[i] == null || weaponFrames[i] == null)
                        return false;
                }
                return true;
            }
        }

        /// <summary>操作 HUD（读数 + 8格槽 + 发射/取消）是否接好。</summary>
        public bool HasOperationWiring =>
            operationPanelRoot != null && yawReadoutText != null && elevationReadoutText != null
            && powerReadoutText != null && operationGaugeSegments != null && operationGaugeSegments.Length == 8
            && confirmOperationButton != null && cancelOperationButton != null;

        /// <summary>
        /// 交互控制器是否来自**装配期注入**（PlayMode 装配测试读它；兜底成功不算过关）。
        /// </summary>
        public bool InteractionWiredByAssembly { get; private set; }

        // ------------------------------------------------------------------
        // 生命周期
        // ------------------------------------------------------------------

        void Awake()
        {
            _motion = gameObject.AddComponent<UiMotion>();
            _canvas = GetComponentInParent<Canvas>();
            _canvasRect = _canvas != null ? (RectTransform)_canvas.transform : null;
            EquipField();
            InteractionWiredByAssembly = interaction != null;
            if (interaction == null)
            {
                interaction = FindObjectOfType<BattleInteractionController>();
                Log.Warn("[BattleHud] interaction 未经装配接线，已一次性兜底解析"
                         + (interaction != null ? "成功" : "失败（Esc 矩阵的 UI 层将降级）")
                         + "。修复：跑 CheckersBrawl.EditorTools.BattleLookupWiring.Wire（写 Battle.unity）。");
            }

            BattleApi.Bind(battle, turnManager, interaction);

            WireWeaponButtons();
            WireCommandButtons();
            InstallPauseSettings();
        }

        void OnDestroy()
        {
            BattleApi.Unbind(battle, turnManager, interaction);
        }

        void OnEnable()
        {
            // Esc 矩阵的 UI 层接线（BattleUiBridge 跨程序集门面；订阅成对增删）。
            BattleUiBridge.SupplyRevealed += RevealSupply;
            BattleUiBridge.SupplyReceived += RefreshSupplyStock;
            BattleUiBridge.OpenPauseRequested += OpenPause;
            BattleUiBridge.ResumePauseRequested += ClosePause;
            BattleUiBridge.CloseDialogRequested += CloseConfirmDialog;
            BattleUiBridge.BackConfirmRequested += ShowBackConfirm;

            EventBus.Subscribe(BattleEvents.SetupFailed, OnSetupFailed);
            EventBus.Subscribe(BattleEvents.BattleStarted, OnBattleStarted);
            EventBus.Subscribe(BattleEvents.TurnStarted, OnTurnStarted);
            EventBus.Subscribe(BattleEvents.TurnEnded, OnTurnEnded);
            EventBus.Subscribe(BattleEvents.ActionSelected, OnActionSelected);
            EventBus.Subscribe(BattleEvents.CrewDamaged, OnCrewDamaged);
            EventBus.Subscribe(BattleEvents.CrewPushed, OnCrewPushed);
            EventBus.Subscribe(BattleEvents.CrewDied, OnCrewDied);
            EventBus.Subscribe(BattleEvents.MatchFinished, OnMatchFinished);
            EventBus.Subscribe(BattleEvents.SelectionChanged, OnSelectionChanged);
            EventBus.Subscribe(BattleEvents.OperationChanged, OnOperationChanged);
            EventBus.Subscribe(BattleEvents.CameraOverviewChanged, OnCameraOverviewChanged);
            SubscribeGuideFeedback();
        }

        void OnDisable()
        {
            HideSeatHovers();
            // 离场兜底：暂停中直接回主菜单/选关，绝不能把 timeScale=0 带出战斗场景。
            BattleApi.ForceResume();
            BattleUiBridge.ConfirmDialogOpen = false;
            BattleUiBridge.SupplyRevealed -= RevealSupply;
            BattleUiBridge.SupplyReceived -= RefreshSupplyStock;
            BattleUiBridge.OpenPauseRequested -= OpenPause;
            BattleUiBridge.ResumePauseRequested -= ClosePause;
            BattleUiBridge.CloseDialogRequested -= CloseConfirmDialog;
            BattleUiBridge.BackConfirmRequested -= ShowBackConfirm;

            EventBus.Unsubscribe(BattleEvents.SetupFailed, OnSetupFailed);
            EventBus.Unsubscribe(BattleEvents.BattleStarted, OnBattleStarted);
            EventBus.Unsubscribe(BattleEvents.TurnStarted, OnTurnStarted);
            EventBus.Unsubscribe(BattleEvents.TurnEnded, OnTurnEnded);
            EventBus.Unsubscribe(BattleEvents.ActionSelected, OnActionSelected);
            EventBus.Unsubscribe(BattleEvents.CrewDamaged, OnCrewDamaged);
            EventBus.Unsubscribe(BattleEvents.CrewPushed, OnCrewPushed);
            EventBus.Unsubscribe(BattleEvents.CrewDied, OnCrewDied);
            EventBus.Unsubscribe(BattleEvents.MatchFinished, OnMatchFinished);
            EventBus.Unsubscribe(BattleEvents.SelectionChanged, OnSelectionChanged);
            EventBus.Unsubscribe(BattleEvents.OperationChanged, OnOperationChanged);
            EventBus.Unsubscribe(BattleEvents.CameraOverviewChanged, OnCameraOverviewChanged);
            UnsubscribeGuideFeedback();
            if (_stationHud != null) EscapeRouter.Unregister(_stationHud);
        }

        void OnSetupFailed(string reason)
        {
            // 错误细节在 BattleSetup 记录。玩家只需要知道没有开局、怎么离开。
            if (_canvasRect == null || _canvasRect.Find("FieldSetupFailed") != null) return;
            var root = RuntimeUiBuilder.CreateRect("FieldSetupFailed", _canvasRect);
            RuntimeUiBuilder.Stretch(root);
            root.gameObject.AddComponent<Image>().color = new Color32(17, 19, 27, 219);
            var notice = UiScreenBuilder.CreateTextExact("Message", root,
                "战场未能载入\n正在返回…  Esc 返回", UiSkin.Font.Body, TMPro.TextAlignmentOptions.Center,
                PixelSkin.PaperWhite, UiScreenBuilder.BodyFont);
            RuntimeUiBuilder.Stretch(notice.rectTransform);
        }

        void Update()
        {
            if (BattleApi.SetupFailed) return;
            if (_stationHud != null) { _stationHud.Tick(); return; }
            ApplyCanvasTier();
            UpdateRoll();
            UpdateSupply();
            RefreshBattleGuide();

            // 操作读数只在操作中刷新（值变化才写文本）。
            if (BattleApi.Selection.IsOperationActive)
                RefreshOperationReadout();
        }

        void ApplyCanvasTier()
        {
            var size = FieldSize;
            if (size.x <= 0 || size.y <= 0 || size == _lastFieldSize) return;
            _lastFieldSize = size;
            LayoutField(size.x, size.y);
            FitSettlement();
        }

        void RefreshSupplyStock(BattleUnitView unit, IReadOnlyList<WeaponId> items)
        {
            var selection = BattleApi.Selection;
            if (selection.IsSelectedIdle && selection.Unit.Equals(unit))
                RefreshWeaponPanel();
        }

        void WireWeaponButtons()
        {
            if (weaponButtons == null)
                return;

            for (int i = 0; i < weaponButtons.Length; i++)
            {
                if (weaponButtons[i] == null)
                    continue;

                int weaponId = i;   // 闭包捕获局部副本
                weaponButtons[i].onClick.AddListener(() => OnWeaponClicked(weaponId));
                var hover = weaponButtons[i].gameObject.AddComponent<BattleWeaponHover>();
                hover.Bind(weaponButtons[i], (WeaponId)weaponId, _canvasRect, _fieldViewport);
            }
        }

        void WireCommandButtons()
        {
            if (throwSelfButton != null)
            {
                throwSelfButton.onClick.AddListener(OnThrowSelfClicked);
                var hover = throwSelfButton.gameObject.AddComponent<BattleWeaponHover>();
                hover.BindAction(throwSelfButton, UiStrings.BattleThrowSelf,
                    () =>
                    {
                        var unit = BattleApi.Selection.Unit;
                        return BattleGuideRules.JumpDescription(unit.CanThrow, unit.CanUseItem);
                    }, _canvasRect, _fieldViewport);
            }
            if (endGoButton != null)
            {
                endGoButton.onClick.AddListener(OnEndGoClicked);
                var hover = endGoButton.gameObject.AddComponent<BattleWeaponHover>();
                hover.BindAction(endGoButton, UiStrings.BattleEndGo, () => BattleGuideRules.EndTurnDescription,
                    _canvasRect, _fieldViewport);
            }
            if (resumeButton != null)
                resumeButton.onClick.AddListener(ClosePause);
            if (pauseRestartButton != null)
                pauseRestartButton.onClick.AddListener(OnPauseRestartClicked);
            if (pauseBackButton != null)
                pauseBackButton.onClick.AddListener(ShowBackConfirm);
            if (confirmOkButton != null)
                confirmOkButton.onClick.AddListener(ConfirmLeaveBattle);
            if (confirmCancelButton != null)
                confirmCancelButton.onClick.AddListener(CloseConfirmDialog);
            if (settlementRestartButton != null)
                settlementRestartButton.onClick.AddListener(RestartBattle);
            if (settlementBackButton != null)
                settlementBackButton.onClick.AddListener(OnBackClicked);
            if (confirmOperationButton != null)
                confirmOperationButton.onClick.AddListener(OnConfirmOperationClicked);
            if (cancelOperationButton != null)
                cancelOperationButton.onClick.AddListener(OnCancelOperationClicked);
            if (centerButton != null)
                centerButton.onClick.AddListener(OnCenterClicked);
            if (overviewButton != null)
                overviewButton.onClick.AddListener(OnOverviewClicked);
        }

        // ------------------------------------------------------------------
        // 玩家命令
        // ------------------------------------------------------------------

        /// <summary>按钮统一反馈：UiClick（失败时 UiError）+ punch 缩放。</summary>
        void ButtonFeedback(Button button, bool success)
        {
            AudioService.PlayUi(success ? SfxId.UiClick : SfxId.UiError);
            if (button != null && success && _motion != null)
                _motion.Punch(button.image != null ? button.image : button.GetComponent<Graphic>(),
                    UiMotionRules.PunchSeconds);

            // 点击后清掉 EventSystem 选中：战斗内回车是玩法确认键，若按钮保持选中，
            // Enter 会被 StandaloneInputModule 当成 Submit 再触发一次（重复开/关武器）。
            if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject != null)
                EventSystem.current.SetSelectedGameObject(null);
        }

        void OnWeaponClicked(int weaponId)
        {
            if (!BattleApi.Selection.IsBound)
                return;

            bool selected = BattleApi.SelectWeapon(weaponId);
            ButtonFeedback(weaponButtons != null && weaponId >= 0 && weaponId < weaponButtons.Length
                ? weaponButtons[weaponId]
                : null, selected);
            if (selected)
                RefreshWeaponPanel();
        }

        void OnThrowSelfClicked()
        {
            if (!BattleApi.Selection.IsBound)
                return;

            ButtonFeedback(throwSelfButton, success: true);
            BattleApi.SelectThrowSelf();
        }

        void OnEndGoClicked()
        {
            if (!BattleApi.Selection.IsBound)
                return;

            ButtonFeedback(endGoButton, success: true);
            BattleApi.EndGo();
        }

        void OnConfirmOperationClicked()
        {
            if (!BattleApi.Selection.IsBound)
                return;

            ButtonFeedback(confirmOperationButton, success: true);
            BattleApi.ConfirmOperation();
        }

        void OnCancelOperationClicked()
        {
            if (!BattleApi.Selection.IsBound)
                return;

            ButtonFeedback(cancelOperationButton, success: true);
            BattleApi.CancelOperation();
        }

        /// <summary>「居中」：显式把画面平滑移回选中单位（无选中则当前回合行动单位）。</summary>
        void OnCenterClicked()
        {
            ButtonFeedback(centerButton, success: true);
            EventBus.Publish(BattleEvents.CameraCenterRequested);
        }

        /// <summary>「远景」：平滑切换广域俯瞰与标准视角。</summary>
        void OnOverviewClicked()
        {
            ButtonFeedback(overviewButton, success: true);
            EventBus.Publish(BattleEvents.CameraOverviewToggleRequested);
        }

        void OnCameraOverviewChanged(bool active)
        {
            if (overviewButton != null)
                overviewButton.Sticky = active;
        }

        void OnBackClicked()
        {
            ButtonFeedback(settlementBackButton, success: true);
            EventBus.Publish(SceneEvents.GoBack);
        }

        // ------------------------------------------------------------------
        // 暂停 / 返回确认 / 结算 / 重开
        // ------------------------------------------------------------------

        /// <summary>进入暂停：timeScale=0 + 战斗暂停状态位（逐帧计数同时冻结）。</summary>
        void OpenPause()
        {
            if (_stationHud != null) { _stationHud.HandleEscape(); return; }
            if (BattleApi.IsPaused || BattleApi.IsMatchDecided)
                return;

            BattleApi.Pause();
            RefreshPauseRestartAction();
            RefreshWeaponPanel(hide: true);
            HideOperationPanel();
            OpenModal(pausePanelRoot, pauseCard);
        }

        /// <summary>解除暂停（按钮 / Esc 矩阵 C2 / P 键经 BattleUiBridge 共用）。</summary>
        public void ClosePause()
        {
            // Esc 在设置栈优先出栈；P 或外部恢复命令不能穿过一层或两层模态。
            if (!BattleApi.IsPaused || (_pausedSettings != null && _pausedSettings.HasOverlay))
                return;

            BattleApi.Resume();
            CloseModal(pausePanelRoot);
            AudioService.PlayUi(SfxId.UiClick);
            RefreshWeaponPanel();
        }

        /// <summary>关闭返回确认弹窗（Esc 矩阵 C1 经 BattleUiBridge 的动作口）。</summary>
        bool _pauseFromLeaveConfirm;
        bool _suspendFromLeaveConfirm;
        float _scaleBeforeLeaveConfirm;

        public void CloseConfirmDialog()
        {
            _suspendFromLeaveConfirm = false;
            BattleUiBridge.ConfirmDialogOpen = false;
            CloseModal(confirmDialogRoot);
            if (!_pauseFromLeaveConfirm) return;
            _pauseFromLeaveConfirm = false;
            BattleApi.Resume();
            Time.timeScale = _scaleBeforeLeaveConfirm;
        }

        /// <summary>再来一局：重载 Battle 场景（同名目标自动不压栈，栈顶返回点天然保住）。
        /// 结算链占位冻结休眠（LastSettlement 无写入方）；重载即重进当前待战关卡。</summary>
        void RestartBattle()
        {
            AudioService.PlayUi(SfxId.UiClick);
            BattleApi.ForceResume();

            EventBus.Publish(SceneEvents.ChangeScene, SceneNames.Battle);
        }

        /// <summary>模态入场：Dim 淡入 + 卡片滑入 + pop 弹一下 + UiPanelOpen 音。</summary>
        void OpenModal(GameObject root, RectTransform card)
        {
            if (root == null)
                return;

            if (_motion != null)
            {
                _motion.ShowPanel(root, UiMotionRules.PanelShowSeconds, UiMotionRules.PanelSlideOffsetPixels);
                var cardImage = card != null ? card.GetComponent<Image>() : null;
                if (cardImage != null)
                    _motion.Pop(cardImage);
            }
            else
            {
                root.SetActive(true);
            }

            AudioService.PlayUi(SfxId.UiPanelOpen);
        }

        void CloseModal(GameObject root)
        {
            if (root == null)
                return;

            if (_motion != null)
                _motion.HidePanel(root, UiMotionRules.PanelHideSeconds);
            else
                root.SetActive(false);
        }

        /// <summary>
        /// 退出本局前先确认：Esc 矩阵 C5 与暂停面板返回钮共用（确认后 GoBack 回上一页——
        /// 调试入口回主菜单、正常流程回选关；结算面板的返回按钮不经过这里）。
        /// </summary>
        void RefreshPauseRestartAction()
        {
            if (pauseRestartButton == null) return;
            bool run = BattleApi.IsPlayerRunBattle;
            pauseRestartButton.gameObject.SetActive(!run || RoguelikeRunApi.HasPlayerRun &&
                RoguelikeCheckpointStore.CanSuspendCurrentBattle());
            var label = RuntimeUiBuilder.GetButtonLabel(pauseRestartButton);
            if (label != null) label.text = run ? UiStrings.RunSaveSuspend : UiStrings.BattleRestart;
        }

        void OnPauseRestartClicked()
        {
            if (!BattleApi.IsPlayerRunBattle) { RestartBattle(); return; }
            if (RoguelikeCheckpointStore.CanSuspendCurrentBattle())
                ShowLeaveConfirm(suspend: true);
        }

        void ShowBackConfirm() => ShowLeaveConfirm(suspend: false);

        void ShowLeaveConfirm(bool suspend)
        {
            if (BattleUiBridge.ConfirmDialogOpen) return;
            bool run = BattleApi.IsPlayerRunBattle && !BattleApi.IsMatchDecided;
            if (confirmDialogRoot == null)
            {
                // A missing dialog cannot stand in for explicit adventure surrender.
                if (!run) OnBackClicked();
                return;
            }

            if (run && !BattleApi.IsPaused)
            {
                _pauseFromLeaveConfirm = true;
                _scaleBeforeLeaveConfirm = Time.timeScale;
                BattleApi.Pause();
            }
            _suspendFromLeaveConfirm = run && suspend;
            if (confirmMessage != null)
                UiTextUtil.SetText(confirmMessage, _suspendFromLeaveConfirm ? UiStrings.RunSaveSuspendConfirm
                    : run ? UiStrings.RunConcedeConfirm : UiStrings.BackConfirm);
            var confirmLabel = confirmOkButton != null ? RuntimeUiBuilder.GetButtonLabel(confirmOkButton) : null;
            if (confirmLabel != null) confirmLabel.text = _suspendFromLeaveConfirm ? UiStrings.RunSaveSuspend
                : run ? UiStrings.RunConcedeAction : UiStrings.Confirm;
            BattleUiBridge.ConfirmDialogOpen = true;
            OpenModal(confirmDialogRoot, confirmCard);
        }

        void ConfirmLeaveBattle()
        {
            if (!BattleUiBridge.ConfirmDialogOpen) return;
            if (_suspendFromLeaveConfirm)
            {
                if (!RoguelikeCheckpointStore.TrySuspendCurrentBattle())
                {
                    CloseConfirmDialog();
                    RefreshPauseRestartAction();
                    return;
                }
                _pauseFromLeaveConfirm = false;
                CloseConfirmDialog();
                CloseModal(pausePanelRoot);
                BattleApi.ForceResume();
                AudioService.PlayUi(SfxId.UiClick);
                EventBus.Publish(SceneEvents.GoBack);
                return;
            }
            if (BattleApi.IsPlayerRunBattle)
            {
                if (!BattleApi.TryConcedePlayerRun())
                {
                    CloseConfirmDialog();
                    return;
                }
                _pauseFromLeaveConfirm = false;
                CloseConfirmDialog();
                CloseModal(pausePanelRoot);
                BattleApi.ForceResume();
                AudioService.PlayUi(SfxId.UiClick);
                return;
            }

            CloseConfirmDialog();
            BattleApi.ForceResume();
            AudioService.PlayUi(SfxId.UiClick);
            EventBus.Publish(SceneEvents.GoBack);
        }

        // ------------------------------------------------------------------
        // EventBus 回调
        // ------------------------------------------------------------------

        RectTransform _objectiveRibbon;
        TMPro.TextMeshProUGUI _objectiveCaption;

        void OnBattleStarted(BattleStartedPayload payload)
        {
            // 载荷（关卡/队伍数）不进 HUD，只用“一局开始”这个时机重建面板。
            RefreshBadge();

            // BattleStarted 时仍有待结算关卡 = 这一局从选关进来（结算面板要显示星级/招募）。
            _campaignBattle = CampaignApi.HasPendingMap;
            if (BattleApi.IsPlayerRunBattle)
            {
                RefreshPauseRestartAction();
                if (settlementRestartButton != null) settlementRestartButton.gameObject.SetActive(false);
                var pauseExitLabel = pauseBackButton != null ? RuntimeUiBuilder.GetButtonLabel(pauseBackButton) : null;
                if (pauseExitLabel != null) pauseExitLabel.text = UiStrings.RunConcedeAction;
            }

            // 重开一局经场景重载进来：清掉可能残留的暂停态与旧模态。
            _pauseFromLeaveConfirm = false;
            BattleApi.ForceResume();
            CloseModal(settlementPanelRoot);
            CloseModal(confirmDialogRoot);
            CloseModal(pausePanelRoot);

            BuildTeamBars();
            RefreshObjective();
            RefreshBadge();
            RefreshWeaponPanel(hide: true);
            HideOperationPanel();
        }

        void OnTurnStarted(TurnStartedPayload payload)
        {
            HideSeatHovers();
            // 行动角色/镜头目标由相机层消费，HUD 只刷新回合徽章与队伍条。
            DockPreviousExits();
            _round = Mathf.Max(1, payload.TotalTurnsTaken);
            RefreshObjective();
            RefreshSeats();
            RefreshBadge(punch: true);
            RefreshTeamBars();
            RefreshWeaponPanel(hide: true);
            HideOperationPanel();
        }

        void OnTurnEnded(int teamNumber)
        {
            HideSeatHovers();
            // 队伍编号不进 HUD，只用“回合结束”这个时机收起操作面。
            RefreshWeaponPanel(hide: true);
            HideOperationPanel();
        }

        void OnActionSelected(ActionSelectedPayload action)
        {
            // 动作种类不进 HUD（面板收起与队伍条刷新与种类无关）。
            RefreshWeaponPanel(hide: true);
            RefreshTeamBars();
        }

        void OnSelectionChanged(SelectionChangedPayload payload)
        {
            RefreshSeats();
            // 选中/取消/换人/落定回浏览——操作菜单随之开合；读数面板只在操作中（OperationChanged 管）。
            RefreshWeaponPanel();
        }

        void OnOperationChanged(OperationChangedPayload payload)
        {
            // 操作名进窗体标题带：跳跃 = 「跳跃」，武器 = 武器名。
            if (payload.Roll is DieRoll result) ShowRoll(result);
            _operationIsWeapon = payload.IsWeapon;
            _operationLabel = payload.Active
                ? (payload.IsWeapon ? UiTextRules.WeaponName(payload.WeaponId) : UiStrings.BattleThrowSelf)
                : string.Empty;

            if (payload.Active)
            {
                if (BattleApi.SelectedDie is DieChoice die)
                    _operationLabel = die.Second is DieKind second
                        ? $"双骰连掷  {DieLabel(die.Kind)} + {DieLabel(second)}"
                        : $"赌徒骰组  {DieLabel(die.Kind)}  ×{BattleApi.DiceCount(die.Kind)}";
                else if (payload.IsWeapon && payload.WeaponId == WeaponId.PiecesOfEight)
                    _operationLabel += $" · 连发 {BattleApi.Selection.Unit.CoinAimCount} 枚";
                RefreshWeaponPanel(hide: true);
                ShowOperationPanel();
                _lastReadoutYaw = int.MinValue;   // 强制下一次读数刷新
            }
            else
            {
                HideOperationPanel();
                // 取消操作回浏览 → 操作菜单重新弹出；进入执行则保持收起（等落定 SelectionChanged）。
                if (BattleApi.Selection.IsSelectedIdle)
                    RefreshWeaponPanel();
            }
        }

        void OnCrewDamaged(CrewDamagedPayload damaged)
        {
            ReportDamage(damaged);
            UpdateUnitSegment(damaged.TeamIndex, damaged.CrewId, damaged.Health, damaged.MaxHealth);

            // 受伤者 = 当前选中单位时同步右列血条（否则只有顶栏段掉血，右列停留在选中时的旧值）。
            BattleUnitView selected = BattleApi.Selection.Unit;
            if (selected.IsValid
                && selected.CrewId == damaged.CrewId
                && selected.TeamIndex == damaged.TeamIndex)
                RefreshUnitHpBar(selected);
        }

        void OnCrewDied(CrewDiedPayload died)
        {
            ReportExit(died);
            UpdateUnitSegment(died.TeamIndex, died.CrewId, 0, CrewCatalog.MaxHealth);
            RefreshSeats();
            RefreshObjective();
        }

        void OnMatchFinished(MatchFinishedPayload finished)
        {
            if (_objectiveRibbon != null) _objectiveRibbon.gameObject.SetActive(false);
            if (!_settling) StartCoroutine(SettleAfterExit(finished));
            RefreshWeaponPanel(hide: true);
            HideOperationPanel();
        }

        // ------------------------------------------------------------------
        // 回合徽章（当前回合方阵营色）
        // ------------------------------------------------------------------

        void RefreshBadge(bool punch = false)
        {
            if (badgeRing != null)
            {
                BattleTeamView team = BattleApi.CurrentTeam;
                badgeRing.color = team.IsBound
                    ? UiSkin.TeamFill(team.TeamIndex)
                    : PixelSkin.Theme.Face;
            }

            if (punch && _motion != null && badgeRing != null)
                _motion.Pop(badgeRing);
        }

        /// <summary>世界图已按关卡跨度定尺，左右棋列在下一帧按实际画布重排。</summary>
        public void ShiftTopBand(float delta)
        {
            _nativeMapSize = Vector2.zero;
            _lastFieldSize = Vector2.zero;
        }

        // ------------------------------------------------------------------

        /// <summary>
        /// 右列单位血条刷新（操作菜单与 <see cref="OnCrewDamaged"/> 共用，避免两处各自算比例）。
        /// </summary>
        void RefreshUnitHpBar(BattleUnitView unit)
        {
            if (_hpNumber != null && unit.IsValid)
                _hpNumber.text = $"{Mathf.Max(0, unit.Health)}/{unit.MaxHealth}";
            if (!unit.IsValid || unitHpBar == null || unitHpBar.fill == null)
                return;

            float ratio = HealthRatio(unit.Health, unit.MaxHealth);
            if (_motion != null)
                _motion.SetFillPairTarget(unitHpBar.fill, unitHpBar.ghost, ratio);
            else
                unitHpBar.fill.rectTransform.anchorMax = new Vector2(ratio, 1f);
        }

        /// <summary>操作菜单显示条件：选中·浏览态 &amp;&amp; 角色存活 &amp;&amp; 当前队非 AI。</summary>
        void RefreshWeaponPanel(bool hide = false)
        {
            BattleSelectionView selection = BattleApi.Selection;
            BattleTeamView team = BattleApi.CurrentTeam;

            bool visible = !hide
                && selection.IsSelectedIdle
                && selection.HasUnit
                && selection.Unit.Alive
                && team.IsBound
                && !team.AiControlled;

            SetWeaponPanelVisible(visible);

            if (!visible)
                return;

            // 冒险沿用编成页的棋号；只有普通对战、热座和蓝方按队内顺序编号。
            if (unitNameText != null)
            {
                int order = BattleApi.RunPieceId(selection.Unit);
                if (order == 0) order = team.IndexOf(selection.Unit) + 1;
                UiTextUtil.SetText(unitNameText,
                    UiTextRules.CrewUnitLabel(selection.Unit.TeamIndex, order));
                UiTextUtil.SetColor(unitNameText, UiSkin.TeamText(selection.Unit.TeamIndex));
            }

            RefreshUnitHpBar(selection.Unit);
            RefreshDice();

            if (throwSelfButton != null)
                throwSelfButton.interactable = selection.Unit.CanThrow;

            if (endGoButton != null)
                endGoButton.interactable = true;

            // 已装备的武器名 / 说明（未装备时留空——格子本身已表意）。
            // EquippedIndex 是库存槽位下标，不是武器 id：武器 id 一律经 TryGetEquipped 取。
            int coins = selection.Unit.CoinThrowsRemaining;
            bool equipped = selection.Unit.TryGetEquippedWeapon(out int equippedId);
            if (coins > 0)
            {
                equipped = true;
                equippedId = (int)WeaponId.PiecesOfEight;
            }

            if (weaponNameText != null)
            {
                UiTextUtil.SetText(weaponNameText, equipped
                    ? UiTextRules.WeaponName((WeaponId)equippedId)
                    : string.Empty);
                UiTextUtil.SetColor(weaponNameText, equipped
                    ? PixelSkin.LightOf(PixelTone.Primary)
                    : UiSkin.WithAlpha(PixelSkin.PaperWhite, 0.72f));
            }

            if (weaponDescText != null)
                UiTextUtil.SetText(weaponDescText, equipped
                    ? UiTextRules.WeaponDescription((WeaponId)equippedId)
                    : string.Empty);

            if (weaponButtons == null)
                return;

            for (int i = 0; i < weaponButtons.Length; i++)
            {
                if (weaponButtons[i] == null)
                    continue;

                int id = i;
                bool coin = id == (int)WeaponId.PiecesOfEight;
                int uses = coin ? (coins > 0 ? coins : selection.Unit.CoinPacks)
                    : selection.Unit.RemainingUses((WeaponId)id);
                bool usable = uses > 0 && (coins == 0 || coin) && WeaponAvailability.IsPlayable((WeaponId)id);

                // 库存先按真可用项收集，展示层再按画布分页。
                weaponButtons[i].gameObject.SetActive(usable);
                weaponButtons[i].interactable = usable;

                if (usable)
                {
                    Transform iconTf = weaponButtons[i].transform.Find("WeaponIcon");
                    if (iconTf != null)
                    {
                        var iconImg = iconTf.GetComponent<Image>();
                        if (iconImg != null)
                            iconImg.sprite = PawnPortraitAnimator.GetOrCreateWeaponIconSprite((WeaponId)id);
                    }

                    if (weaponAmmoTexts != null && i < weaponAmmoTexts.Length && weaponAmmoTexts[i] != null)
                    {
                        string ammoLabel = uses == int.MaxValue ? string.Empty : coin
                            ? (coins > 0 ? $"{coins}枚" : $"{uses}份")
                            : uses.ToString();
                        UiTextUtil.SetText(weaponAmmoTexts[i], ammoLabel);
                    }
                }

                // 格底状态：已装备 = 金面 sticky；其余 = 常态灰面。
                if (weaponFrames != null && i < weaponFrames.Length && weaponFrames[i] != null)
                {
                    bool chosen = equipped && i == (int)equippedId;
                    if (weaponButtons[i] is SketchButton sketch)
                        sketch.Sticky = chosen;
                    else
                        UiKit.ApplyThemeButton(weaponButtons[i], weaponFrames[i], sticky: chosen);
                }
            }
            CacheRack(selection.Unit);
            FitOrders();
        }

        /// <summary>操作菜单显隐唯一入口：状态翻转才动效 + 音。</summary>
        void SetWeaponPanelVisible(bool visible)
        {
            if (_panelVisible == visible && _panelResolved)
                return;
            bool animate = _panelResolved;
            _panelVisible = visible;
            _panelResolved = true;

            if (weaponPanelRoot == null)
                return;

            if (_panelRect == null)
                _panelRect = weaponPanelRoot.transform as RectTransform;
            if (_panelGroup == null)
            {
                _panelGroup = weaponPanelRoot.GetComponent<CanvasGroup>();
                if (_panelGroup == null)
                    _panelGroup = weaponPanelRoot.AddComponent<CanvasGroup>();
            }

            if (visible)
            {
                if (animate && _motion != null)
                {
                    _motion.ShowPanel(weaponPanelRoot, UiMotionRules.PanelShowSeconds,
                        UiMotionRules.PanelSlideOffsetPixels);
                    AudioService.PlayUi(SfxId.UiPanelOpen);
                }
                else
                {
                    weaponPanelRoot.SetActive(true);
                    _panelGroup.alpha = 1f;
                    _panelGroup.interactable = true;
                    _panelGroup.blocksRaycasts = true;
                }
            }
            else
            {
                if (animate && _motion != null)
                    _motion.HidePanel(weaponPanelRoot, UiMotionRules.PanelHideSeconds);
                else
                    weaponPanelRoot.SetActive(false);
            }
        }

        // ------------------------------------------------------------------
        // 操作 HUD（操作中态）
        // ------------------------------------------------------------------

        /// <summary>操作面板弹出（OperationChanged Active=true 时）。</summary>
        void ShowOperationPanel()
        {
            if (operationPanelRoot == null)
                return;

            if (_motion != null)
            {
                _motion.ShowPanel(operationPanelRoot, UiMotionRules.PanelShowSeconds,
                    UiMotionRules.PanelSlideOffsetPixels);
                AudioService.PlayUi(SfxId.UiPanelOpen);
            }
            else
                operationPanelRoot.SetActive(true);

            _lastReadoutStatus = int.MinValue;
            RefreshOperationHeader();
            RefreshOperationReadout(force: true);
        }

        static readonly Color32[] OperationGaugeColors =
        {
            new Color32(72, 224, 128, 255),   // 0: 翠绿
            new Color32(126, 232, 86, 255),   // 1: 草绿
            new Color32(184, 235, 62, 255),   // 2: 黄绿
            new Color32(245, 220, 61, 255),   // 3: 金黄
            new Color32(247, 174, 52, 255),   // 4: 琥珀
            new Color32(242, 126, 46, 255),   // 5: 亮橙
            new Color32(235, 82, 52, 255),    // 6: 朱红
            new Color32(224, 48, 62, 255),    // 7: 深红
        };
        static readonly Color32 OperationGaugeEmpty = new Color32(40, 42, 49, 255);

        void RefreshOperationHeader()
        {
            string opTitle = string.IsNullOrEmpty(_operationLabel) ? UiStrings.BattleOperationTitle : _operationLabel;
            if (operationHeaderText != null)
                UiTextUtil.SetText(operationHeaderText, opTitle);
        }

        /// <summary>操作面板收起（取消/进入执行）。</summary>
        void HideOperationPanel()
        {
            if (operationPanelRoot == null)
                return;

            if (_motion != null && operationPanelRoot.activeSelf)
                _motion.HidePanel(operationPanelRoot, UiMotionRules.PanelHideSeconds);
            else if (operationPanelRoot.activeSelf)
                operationPanelRoot.SetActive(false);
        }

        void UpdateOperationGauge(float normalizedRatio, bool clampedRed = false)
        {
            if (operationGaugeSegments == null)
                return;

            int total = operationGaugeSegments.Length;
            float clamped = Mathf.Clamp01(normalizedRatio);
            int lit = clamped <= 0.001f ? 0 : Mathf.Clamp(Mathf.CeilToInt(clamped * total), 1, total);

            for (int i = 0; i < total; i++)
            {
                Image seg = operationGaugeSegments[i];
                if (seg == null)
                    continue;
                if (clampedRed)
                    seg.color = OperationGaugeColors[OperationGaugeColors.Length - 1];
                else if (i < lit)
                    seg.color = OperationGaugeColors[Mathf.Min(i, OperationGaugeColors.Length - 1)];
                else
                    seg.color = OperationGaugeEmpty;
            }
        }

        void RefreshBoardReadout(BattleAimView aim, bool force)
        {
            // 不把无弹道动作显示成 0°/0%；面板的确认、取消仍走同一业务入口。
            bool pick = aim.WaitingForPawn;
            bool valid = aim.TargetValid;
            int state = 100 + (int)aim.Weapon * 64 + aim.PiecesLeft * 8
                + (pick ? 4 : 0) + (valid ? 2 : 0) + (aim.HasPlaced ? 1 : 0);
            bool tide = aim.Weapon == WeaponId.TidalWave;
            int rise = tide && valid ? Mathf.RoundToInt(aim.HeightDelta * 10f) : 0;
            int friendlies = aim.AnchorFriendlies;
            state += (tide ? rise : friendlies) << 14;
            if (!force && _lastReadoutStatus == state) return;
            _lastReadoutStatus = state;
            if (operationPrimaryIcon != null)
                operationPrimaryIcon.sprite = PawnPortraitAnimator.GetOrCreateWeaponIconSprite(aim.Weapon);
            if (operationTertiaryIcon != null) operationTertiaryIcon.gameObject.SetActive(false);
            if (yawReadoutText != null) yawReadoutText.gameObject.SetActive(false);
            if (operationSecondaryIcon != null)
                operationSecondaryIcon.sprite = aim.HasPlaced ? opStatusOkSprite : opDistanceSprite;
            if (operationStatusIcon != null)
                operationStatusIcon.sprite = pick ? opDistanceSprite :
                    valid && friendlies == 0 ? opStatusOkSprite : opStatusBlockedSprite;
            if (confirmOperationButton != null) confirmOperationButton.interactable = valid;
            UpdateOperationGauge(aim.IsPlacement ? aim.PiecesLeft / (aim.Weapon == WeaponId.WoodenCrate ? 3f : 2f)
                : aim.Weapon == WeaponId.VoodooDoll ? (pick ? .5f : 1f) : valid ? 1f : 0f);
            UiTextUtil.SetText(powerReadoutText, aim.IsPlacement ? "余 " + aim.PiecesLeft :
                pick ? "选敌棋" : aim.Weapon == WeaponId.Seagull ? "选航向" :
                tide ? "潮高" : friendlies > 0 ? "友伤×" + friendlies : "选落点");
            UiTextUtil.SetColor(powerReadoutText, PixelSkin.PaperWhite);
            if (elevationReadoutText != null)
                UiTextUtil.SetText(elevationReadoutText, aim.HasPlaced ? "Esc 收工" :
                    tide && valid ? (rise * .1f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "m" :
                    pick ? "点选" : valid ? (aim.IsPlacement ? "可放置" : "可确认") : "无效");
        }

        /// <summary>
        /// 动态参数读数与命中状态：
        /// · 选点瞄准 = 图标 + 8格俯视距离条 + xx.xm，副行高差图标 + ±x.xm（不显示滞空）；
        /// · 角度力度 = 图标 + 8格力度条 + xx%，副行仰角图标 + xx° 与方向图标 + xx°；
        /// · 状态一律以像素图标呈现，面板内零冗余文案。
        /// </summary>
        void RefreshOperationReadout(bool force = false)
        {
            if (!BattleApi.Selection.IsBound || powerReadoutText == null)
                return;

            BattleAimView aim = BattleApi.Aim;
            if (aim.IsPlacement || aim.IsField)
            {
                RefreshBoardReadout(aim, force);
                return;
            }
            if (force && confirmOperationButton != null) confirmOperationButton.interactable = true;
            bool isPoint = AimModeRules.IsPoint(BattleApi.BattleAimMode);
            if (_lastReadoutPointMode != isPoint)
            {
                force = true;
                _lastReadoutPointMode = isPoint;
                RefreshOperationHeader();
            }

            if (isPoint)
            {
                int distDeci = Mathf.RoundToInt(aim.HorizontalDistance * 10f);
                int heightDeci = Mathf.RoundToInt(aim.HeightDelta * 10f);
                int clampedFlag = aim.TargetClamped ? 1 : 0;

                if (force)
                {
                    if (operationPrimaryIcon != null && opDistanceSprite != null)
                        operationPrimaryIcon.sprite = opDistanceSprite;
                    if (operationSecondaryIcon != null && opHeightSprite != null)
                        operationSecondaryIcon.sprite = opHeightSprite;
                    if (operationTertiaryIcon != null)
                        operationTertiaryIcon.gameObject.SetActive(false);
                    if (yawReadoutText != null)
                        yawReadoutText.gameObject.SetActive(false);
                }

                if (force || distDeci != _lastReadoutYaw || clampedFlag != _lastReadoutPower)
                {
                    float maxHoriz = _operationIsWeapon
                        ? (StandardThrowRules.MaxLaunchSpeed * StandardThrowRules.MaxLaunchSpeed / -StandardThrowRules.LaunchGravityY)
                        : JumpRules.MaxHorizontalDistance;
                    float ratio = clampedFlag != 0 ? 1f : aim.HorizontalDistance / Mathf.Max(0.1f, maxHoriz);
                    UpdateOperationGauge(ratio, clampedRed: clampedFlag != 0);

                    UiTextUtil.SetText(powerReadoutText,
                        string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:F1}m", distDeci * 0.1f));
                    UiTextUtil.SetColor(powerReadoutText, clampedFlag != 0
                        ? new Color(1.00f, 0.36f, 0.34f, 1f)
                        : PixelSkin.PaperWhite);
                    _lastReadoutYaw = distDeci;
                    _lastReadoutPower = clampedFlag;
                }
                if (force || heightDeci != _lastReadoutElevation)
                {
                    if (elevationReadoutText != null)
                        UiTextUtil.SetText(elevationReadoutText,
                            string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:+0.0;-0.0;0.0}m", heightDeci * 0.1f));
                    _lastReadoutElevation = heightDeci;
                }
            }
            else
            {
                ThrowParams p = aim.Params;
                int yaw = UiTextRules.YawRounded(p.YawDegrees);
                int elevation = UiTextRules.ElevationRounded(p.ElevationDegrees);
                int power = UiTextRules.Percent(p.Power);

                if (force)
                {
                    if (operationPrimaryIcon != null && opPowerSprite != null)
                        operationPrimaryIcon.sprite = opPowerSprite;
                    if (operationSecondaryIcon != null && opAngleSprite != null)
                        operationSecondaryIcon.sprite = opAngleSprite;
                    if (operationTertiaryIcon != null)
                    {
                        if (opYawSprite != null)
                            operationTertiaryIcon.sprite = opYawSprite;
                        operationTertiaryIcon.gameObject.SetActive(true);
                    }
                    if (yawReadoutText != null)
                        yawReadoutText.gameObject.SetActive(true);
                }

                if (force || power != _lastReadoutPower)
                {
                    UpdateOperationGauge(p.Power);
                    UiTextUtil.SetText(powerReadoutText, power + "%");
                    UiTextUtil.SetColor(powerReadoutText, PixelSkin.PaperWhite);
                    _lastReadoutPower = power;
                }
                if (force || elevation != _lastReadoutElevation)
                {
                    if (elevationReadoutText != null)
                        UiTextUtil.SetText(elevationReadoutText, elevation + "°");
                    _lastReadoutElevation = elevation;
                }
                if (force || yaw != _lastReadoutYaw)
                {
                    if (yawReadoutText != null)
                        UiTextUtil.SetText(yawReadoutText, yaw + "°");
                    _lastReadoutYaw = yaw;
                }
            }

            // 命中状态图标：0=可命中，1=超距或坠落红叉，2=途阻黄障，3=落水水滴
            int statusCode = 0;
            if (isPoint && aim.TargetClamped)
                statusCode = 1;
            else if (aim.PathObstructed)
                statusCode = 2;
            else if (aim.ImpactIsFall)
                statusCode = 1;
            else if (aim.ImpactIsWater)
                statusCode = 3;

            if (force || statusCode != _lastReadoutStatus)
            {
                _lastReadoutStatus = statusCode;
                if (operationStatusIcon != null)
                {
                    switch (statusCode)
                    {
                        case 1:
                            if (opStatusClampedSprite != null) operationStatusIcon.sprite = opStatusClampedSprite;
                            break;
                        case 2:
                            if (opStatusBlockedSprite != null) operationStatusIcon.sprite = opStatusBlockedSprite;
                            break;
                        case 3:
                            if (opStatusWaterSprite != null) operationStatusIcon.sprite = opStatusWaterSprite;
                            break;
                        default:
                            if (opStatusOkSprite != null) operationStatusIcon.sprite = opStatusOkSprite;
                            break;
                    }
                }
            }
        }
    }
}
