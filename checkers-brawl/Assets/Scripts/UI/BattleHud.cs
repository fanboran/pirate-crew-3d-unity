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
    ///   · **顶栏双队合成血条**：中轴两侧各一条，长随编成人数伸缩（每名单位 = 一段
    ///     标准段，受击只掉自己那段，白色 damage ghost 残影延迟回落），点击分段定位对应单位；
    ///   · **中央回合徽章**：平涂当前队色，回合切换弹跳；
    ///   · **操作菜单**（选中·浏览态弹出，贴底靠左）：17 武器各占一格
    ///     文字钮，跳跃 / 结束回合为文字按钮；
    ///   · **操作 HUD**（操作中弹出，与操作菜单互斥同位）：方向/仰角/力度三读数 + 发射/取消钮；
    ///   · **操作提示裸字**（正右方贴边，无底盘）与**回合提示盘**（徽章正下方）：
    ///     前者静态两行常驻（点击单位选中 / 右键拖动旋转视角），后者宽随文案自适应；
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
        /// <summary>矮画布阈值（画布格）：低于此值 = 1080p 的 4× 降级档（隐藏右下裸字）。</summary>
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

        /// <summary>右下操作提示裸字（纯指示，不接点击）：矮画布下降级隐藏，给底部面板让位。</summary>
        [SerializeField] MaskableGraphic sideHint;

        /// <summary>徽章的烘焙基准 Y 与顶带累计下移量（小地图变高时只按基准偏移，不累加）。</summary>
        float _badgeBaseY;
        float _topBandDelta;
        Canvas _canvas;
        RectTransform _canvasRect;
        bool _tierApplied;
        bool _shortCanvas;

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
            if (badgeRing != null)
                _badgeBaseY = badgeRing.rectTransform.anchoredPosition.y;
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
        }

        void OnDestroy()
        {
            BattleApi.Unbind(battle, turnManager, interaction);
        }

        void OnEnable()
        {
            // Esc 矩阵的 UI 层接线（BattleUiBridge 跨程序集门面；订阅成对增删）。
            BattleUiBridge.OpenPauseRequested += OpenPause;
            BattleUiBridge.ResumePauseRequested += ClosePause;
            BattleUiBridge.CloseDialogRequested += CloseConfirmDialog;
            BattleUiBridge.BackConfirmRequested += ShowBackConfirm;

            EventBus.Subscribe(BattleEvents.BattleStarted, OnBattleStarted);
            EventBus.Subscribe(BattleEvents.TurnStarted, OnTurnStarted);
            EventBus.Subscribe(BattleEvents.TurnEnded, OnTurnEnded);
            EventBus.Subscribe(BattleEvents.ActionSelected, OnActionSelected);
            EventBus.Subscribe(BattleEvents.CrewDamaged, OnCrewDamaged);
            EventBus.Subscribe(BattleEvents.CrewDied, OnCrewDied);
            EventBus.Subscribe(BattleEvents.MatchFinished, OnMatchFinished);
            EventBus.Subscribe(BattleEvents.SelectionChanged, OnSelectionChanged);
            EventBus.Subscribe(BattleEvents.OperationChanged, OnOperationChanged);
            EventBus.Subscribe(BattleEvents.CameraOverviewChanged, OnCameraOverviewChanged);
        }

        void OnDisable()
        {
            // 离场兜底：暂停中直接回主菜单/选关，绝不能把 timeScale=0 带出战斗场景。
            BattleApi.ForceResume();
            BattleUiBridge.ConfirmDialogOpen = false;
            BattleUiBridge.OpenPauseRequested -= OpenPause;
            BattleUiBridge.ResumePauseRequested -= ClosePause;
            BattleUiBridge.CloseDialogRequested -= CloseConfirmDialog;
            BattleUiBridge.BackConfirmRequested -= ShowBackConfirm;

            EventBus.Unsubscribe(BattleEvents.BattleStarted, OnBattleStarted);
            EventBus.Unsubscribe(BattleEvents.TurnStarted, OnTurnStarted);
            EventBus.Unsubscribe(BattleEvents.TurnEnded, OnTurnEnded);
            EventBus.Unsubscribe(BattleEvents.ActionSelected, OnActionSelected);
            EventBus.Unsubscribe(BattleEvents.CrewDamaged, OnCrewDamaged);
            EventBus.Unsubscribe(BattleEvents.CrewDied, OnCrewDied);
            EventBus.Unsubscribe(BattleEvents.MatchFinished, OnMatchFinished);
            EventBus.Unsubscribe(BattleEvents.SelectionChanged, OnSelectionChanged);
            EventBus.Unsubscribe(BattleEvents.OperationChanged, OnOperationChanged);
            EventBus.Unsubscribe(BattleEvents.CameraOverviewChanged, OnCameraOverviewChanged);
        }

        void Update()
        {
            ApplyCanvasTier();
            if (_rollPanel != null && _rollPanel.gameObject.activeSelf)
            {
                float remaining = _rollUntil - Time.unscaledTime;
                if (remaining <= 0) _rollPanel.gameObject.SetActive(false);
                else if (_rollIcon.enabled)
                {
                    float progress = Mathf.Clamp01((1.6f - remaining) / 0.48f);
                    int frame = Mathf.FloorToInt(8f * progress * (2f - progress));
                    _rollIcon.sprite = BattleApi.DieIcon(_rollKind, frame);
                }
            }

            // 操作读数只在操作中刷新（值变化才写文本）。
            if (BattleApi.Selection.IsOperationActive)
                RefreshOperationReadout();
        }

        /// <summary>矮画布降级摆位（4×）：画布高低于 <see cref="ShortCanvasHeight"/> 时，
        /// 回合提示盘移到徽章右侧、右下操作提示隐藏——底部武器面板在 480×270 下会顶到提示盘。
        /// 只动指示件；可点件（武器格 / 跳跃 / 结束回合）保持烘焙锚点不动。</summary>
        void ApplyCanvasTier()
        {
            if (_canvas == null)
                return;

            // 画布矩形在首帧可能还没按 scaleFactor 定尺，等它算出来再判档（免得闪一帧降级摆位）。
            float canvasHeight = _canvasRect != null ? _canvasRect.rect.height : 0f;
            if (canvasHeight <= 0f)
                return;

            bool shortCanvas = canvasHeight < ShortCanvasHeight;
            if (_tierApplied && shortCanvas == _shortCanvas)
                return;
            _tierApplied = true;
            _shortCanvas = shortCanvas;

            if (sideHint != null)
                sideHint.gameObject.SetActive(!shortCanvas);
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
            }
        }

        void WireCommandButtons()
        {
            if (throwSelfButton != null)
                throwSelfButton.onClick.AddListener(OnThrowSelfClicked);
            if (endGoButton != null)
                endGoButton.onClick.AddListener(OnEndGoClicked);
            if (resumeButton != null)
                resumeButton.onClick.AddListener(ClosePause);
            if (pauseRestartButton != null)
                pauseRestartButton.onClick.AddListener(RestartBattle);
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
            if (BattleApi.IsPaused || BattleApi.IsMatchDecided)
                return;

            BattleApi.Pause();
            RefreshWeaponPanel(hide: true);
            HideOperationPanel();
            OpenModal(pausePanelRoot, pauseCard);
        }

        /// <summary>解除暂停（按钮 / Esc 矩阵 C2 / P 键经 BattleUiBridge 共用）。</summary>
        public void ClosePause()
        {
            if (!BattleApi.IsPaused)
                return;

            BattleApi.Resume();
            CloseModal(pausePanelRoot);
            AudioService.PlayUi(SfxId.UiClick);
            RefreshWeaponPanel();
        }

        /// <summary>关闭返回确认弹窗（Esc 矩阵 C1 经 BattleUiBridge 的动作口）。</summary>
        public void CloseConfirmDialog()
        {
            BattleUiBridge.ConfirmDialogOpen = false;
            CloseModal(confirmDialogRoot);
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
        void ShowBackConfirm()
        {
            if (confirmDialogRoot == null)
            {
                OnBackClicked();
                return;
            }

            if (confirmMessage != null)
                UiTextUtil.SetText(confirmMessage, UiStrings.BackConfirm);
            BattleUiBridge.ConfirmDialogOpen = true;
            OpenModal(confirmDialogRoot, confirmCard);
        }

        void ConfirmLeaveBattle()
        {
            BattleUiBridge.ConfirmDialogOpen = false;
            CloseModal(confirmDialogRoot);
            BattleApi.ForceResume();
            AudioService.PlayUi(SfxId.UiClick);
            EventBus.Publish(SceneEvents.GoBack);
        }

        // ------------------------------------------------------------------
        // EventBus 回调
        // ------------------------------------------------------------------

        void OnBattleStarted(BattleStartedPayload payload)
        {
            // 载荷（关卡/队伍数）不进 HUD，只用“一局开始”这个时机重建面板。
            RefreshBadge();

            // BattleStarted 时仍有待结算关卡 = 这一局从选关进来（结算面板要显示星级/招募）。
            _campaignBattle = CampaignApi.HasPendingMap;
            if (BattleApi.IsPlayerRunBattle)
            {
                if (pauseRestartButton != null) pauseRestartButton.gameObject.SetActive(false);
                if (settlementRestartButton != null) settlementRestartButton.gameObject.SetActive(false);
            }

            // 重开一局经场景重载进来：清掉可能残留的暂停态与旧模态。
            BattleApi.ForceResume();
            CloseModal(settlementPanelRoot);
            CloseModal(confirmDialogRoot);
            CloseModal(pausePanelRoot);

            BuildTeamBars();
            RefreshBadge();
            RefreshWeaponPanel(hide: true);
            HideOperationPanel();
        }

        void OnTurnStarted(TurnStartedPayload payload)
        {
            // 行动角色/镜头目标由相机层消费，HUD 只刷新回合徽章与队伍条。
            RefreshBadge(punch: true);
            RefreshTeamBars();
            RefreshWeaponPanel(hide: true);
            HideOperationPanel();
        }

        void OnTurnEnded(int teamNumber)
        {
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
            UpdateUnitSegment(died.TeamIndex, died.CrewId, 0, CrewCatalog.MaxHealth);
        }

        void OnMatchFinished(MatchFinishedPayload finished)
        {
            ShowSettlement(finished);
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

        /// <summary>
        /// 兼容入口：回合徽章已内嵌到小地图顶栏（随小地图同锚不动），面板增高不再下推顶部中心区域。
        /// </summary>
        public void ShiftTopBand(float delta)
        {
            if (delta > 0f)
                _topBandDelta = delta;
        }

        // ------------------------------------------------------------------

        /// <summary>
        /// 右列单位血条刷新（操作菜单与 <see cref="OnCrewDamaged"/> 共用，避免两处各自算比例）。
        /// </summary>
        void RefreshUnitHpBar(BattleUnitView unit)
        {
            if (!unit.IsValid || unitHpBar == null || unitHpBar.fill == null)
                return;

            float ratio = HealthRatio(unit.Health, unit.MaxHealth);
            if (_motion != null)
                _motion.SetFillPairTarget(unitHpBar.fill, unitHpBar.ghost, ratio);
            else
                unitHpBar.fill.rectTransform.anchorMax = new Vector2(ratio, 1f);
        }

        /// <summary>操作菜单显示条件：选中·浏览态 &amp;&amp; 角色存活 &amp;&amp; 当前队非 AI。</summary>
        RectTransform _rollPanel;
        TMPro.TextMeshProUGUI _rollText;
        float _rollUntil;
        Image _rollIcon;
        DieKind _rollKind;

        void ShowRoll(DieRoll result)
        {
            var roll = result.First;
            if (weaponPanelRoot == null) return;
            if (_rollPanel == null)
            {
                _rollPanel = UiKit.CreatePanel("DiceResult", weaponPanelRoot.transform.parent,
                    Vector2.zero, Vector2.zero, new Vector2(6, 8), new Vector2(156, 26));
                _rollPanel.gameObject.AddComponent<CanvasGroup>().blocksRaycasts = false;
                _rollText = UiKit.CreateText("Result", _rollPanel, "", UiSkin.Font.Body,
                    TMPro.TextAlignmentOptions.Center, Color.white, null);
                UiKit.Stretch(_rollText.rectTransform);
                var icon = UiKit.CreateRect("Die", _rollPanel);
                UiKit.SetAnchored(icon, new Vector2(0, 0.5f), new Vector2(20, 20), new Vector2(4, 0));
                _rollIcon = icon.gameObject.AddComponent<Image>();
                _rollIcon.raycastTarget = false;
            }
            _rollKind = roll.Kind;
            _rollIcon.sprite = BattleApi.DieIcon(roll.Kind);
            _rollIcon.enabled = _rollIcon.sprite != null;
            _rollText.rectTransform.offsetMin = new Vector2(_rollIcon.enabled ? 22 : 0, 0);
            string Result(DieFace face) => $"{DieLabel(face.Kind)}  {face.Value}"
                + (face.IsOne ? " 落空" : face.IsMaximum ? " ×2" : "");
            bool paired = result.Second.HasValue;
            _rollPanel.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, paired ? 232 : 156);
            _rollText.color = roll.IsMaximum || result.Second?.IsMaximum == true
                ? new Color32(225, 184, 95, 255) : Color.white;
            _rollText.text = result.Second is DieFace partner
                ? $"{Result(roll)}    +    {Result(partner)}"
                : $"{DieLabel(roll.Kind)}   掷出 {roll.Value}" + (roll.IsOne ? "  落空" : roll.IsMaximum ? "  满点 ×2" : "");
            _rollPanel.gameObject.SetActive(true);
            _rollUntil = Time.unscaledTime + 1.6f;
        }

        readonly Image[] _diceIcons = new Image[(int)DieKind.Percentile + 1];
        readonly SketchButton[] _diceButtons = new SketchButton[(int)DieKind.Percentile + 1];

        static string DieLabel(DieKind kind) => kind == DieKind.Percentile ? "D%" : kind.ToString();

        SketchButton _pairPrompt;

        void RefreshDice()
        {
            if (weaponPanelRoot == null || weaponButtons == null || weaponButtons.Length == 0) return;
            var choice = BattleApi.SelectedDie;
            bool pairing = choice != null && choice.NeedsPartner;
            if (pairing && _pairPrompt == null)
            {
                _pairPrompt = SketchButton.Create(weaponPanelRoot.transform, "CancelPair", Vector2.up, Vector2.zero,
                    new Vector2(2, 28), new Vector2(292, 20), SketchButton.LabelOf(weaponButtons[0]).font,
                    "", UiSkin.Font.Body);
                _pairPrompt.onClick.AddListener(() => BattleApi.CancelPair());
            }
            if (_pairPrompt != null)
            {
                _pairPrompt.gameObject.SetActive(pairing);
                if (pairing) UiTextUtil.SetText(_pairPrompt.Label, $"已选 {DieLabel(choice.Kind)}    选第二颗    点此取消");
            }
            bool any = false;
            for (int i = 0; i < _diceButtons.Length; i++)
                any |= BattleApi.DiceCount((DieKind)i) > 0;

            for (int i = 0; i < _diceButtons.Length; i++)
            {
                var kind = (DieKind)i;
                var button = _diceButtons[i];
                if (!any)
                {
                    if (button != null) button.gameObject.SetActive(false);
                    continue;
                }
                if (button == null)
                {
                    var label = SketchButton.LabelOf(weaponButtons[0]);
                    if (label == null) return;
                    button = _diceButtons[i] = SketchButton.Create(weaponPanelRoot.transform, "Die_" + kind,
                        Vector2.up, Vector2.zero, new Vector2(2 + 42 * i, 2), new Vector2(40, 24),
                        label.font, DieLabel(kind), UiSkin.Font.Tiny);
                    button.onClick.AddListener(() => BattleApi.SelectDie(kind));
                    var sprite = BattleApi.DieIcon(kind);
                    if (sprite != null)
                    {
                        var icon = UiKit.CreateRect("DieIcon", button.transform);
                        UiKit.SetAnchored(icon, new Vector2(0, 0.5f), new Vector2(20, 20), new Vector2(1, 0));
                        var image = _diceIcons[i] = icon.gameObject.AddComponent<Image>();
                        image.raycastTarget = false;
                        image.sprite = sprite;
                        var text = SketchButton.LabelOf(button);
                        text.rectTransform.offsetMin = new Vector2(19, 1);
                        text.rectTransform.offsetMax = new Vector2(-1, -1);
                        text.enableWordWrapping = false;
                    }
                }
                int count = pairing ? BattleApi.PartnerCount(choice, kind) : BattleApi.DiceCount(kind);
                button.gameObject.SetActive(true);
                button.interactable = count != 0;
                bool hasIcon = _diceIcons[i] != null;
                if (hasIcon) _diceIcons[i].color = count > 0 ? Color.white : new Color(1, 1, 1, 0.33f);
                var face = SketchButton.LabelOf(button);
                UiTextUtil.SetText(face, hasIcon ? $"{DieLabel(kind)}\n×{count}" : $"{DieLabel(kind)} ×{count}");
                if (count == 0 && button.transform.Find("LabelShadow") is RectTransform shadow)
                {
                    shadow.sizeDelta = face.rectTransform.sizeDelta;
                    shadow.anchoredPosition = face.rectTransform.anchoredPosition + new Vector2(1, -1);
                    UiTextUtil.SetText(shadow.GetComponent<TMPro.TextMeshProUGUI>(), face.text);
                }
            }
        }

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

            // 左下头条：队伍色 + 编队编号（无职业体系）+ 2D 像素棋子动态头像。
            if (unitNameText != null)
            {
                int indexInTeam = team.IndexOf(selection.Unit);
                int order = indexInTeam >= 0 ? indexInTeam + 1 : 1;
                UiTextUtil.SetText(unitNameText,
                    UiTextRules.CrewUnitLabel(selection.Unit.TeamIndex, order));
                UiTextUtil.SetColor(unitNameText, UiSkin.TeamText(selection.Unit.TeamIndex));
            }

            if (weaponPortrait != null)
            {
                bool lowHp = selection.Unit.MaxHealth > 0
                    && selection.Unit.Health * 10 <= selection.Unit.MaxHealth * 3;
                weaponPortrait.SetUnit(
                    selection.Unit.TeamIndex,
                    lowHp ? PawnPortraitState.LowHp : PawnPortraitState.Selected);
            }

            RefreshUnitHpBar(selection.Unit);
            RefreshDice();

            if (throwSelfButton != null)
                throwSelfButton.interactable = selection.Unit.CanThrow;

            if (endGoButton != null)
                endGoButton.interactable = true;

            // 已装备的武器名 / 说明（未装备时留空——格子本身已表意）。
            // EquippedIndex 是库存槽位下标，不是武器 id：武器 id 一律经 TryGetEquipped 取。
            bool equipped = selection.Unit.TryGetEquippedWeapon(out int equippedId);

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
                bool owned = selection.Unit.OwnsWeapon(id);
                bool usable = owned && WeaponAvailability.IsPlayable((WeaponId)id);

                // 仅横排展示当前单位实际拥有且可用的武器图标，隐藏其余灰色禁用字格。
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
                        int slotIdx = selection.Unit.TryGetWeaponSlot(id, out BattleWeaponSlotView slot) ? slot.Index : -1;
                        string ammoLabel = string.Empty;
                        if (slotIdx >= 0 && !slot.Infinite)
                            ammoLabel = slot.UsesRemaining.ToString();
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

            if (operationPortrait != null)
            {
                BattleUnitView selected = BattleApi.Selection.Unit;
                int teamIdx = selected.TeamIndex;
                operationPortrait.SetUnit(teamIdx, PawnPortraitState.Aiming);
            }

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

            bool isPoint = AimModeRules.IsPoint(AimSettings.Mode);
            if (_lastReadoutPointMode != isPoint)
            {
                force = true;
                _lastReadoutPointMode = isPoint;
                RefreshOperationHeader();
            }

            BattleAimView aim = BattleApi.Aim;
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

            // 命中状态图标：0=可命中，1=超距红叉，2=途阻黄障，3=落水水滴
            int statusCode = 0;
            if (isPoint && aim.TargetClamped)
                statusCode = 1;
            else if (aim.PathObstructed)
                statusCode = 2;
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
