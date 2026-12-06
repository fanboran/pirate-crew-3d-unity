using System;
using System.Collections.Generic;
using CheckersBrawl.Campaign;
using CheckersBrawl.Core;
using CheckersBrawl.CrewManagement;
using CheckersBrawl.Audio;
using CheckersBrawl.Battle;
using CheckersBrawl.Combat;
using CheckersBrawl.Data;
using CheckersBrawl.UI.Stick.Controls;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using CheckersBrawl.UI.Skin;

namespace CheckersBrawl.UI
{
    /// <summary>
    /// 战斗 HUD：交互状态由 <see cref="BattleInteractionController"/> 唯一持有。
    ///
    /// 【信息架构】
    ///   · **顶栏双队合成血条**：中轴两侧各一条，长随编成人数伸缩（每名单位 = 一段
    ///     标准段，受击只掉自己那段，白色 damage ghost 残影延迟回落），条下一排小方格
    ///     pips（存活空格 / 阵亡「×」）；
    ///   · **中央回合徽章**：theme 金面钮 + 数字，回合切换弹跳；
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
    /// </summary>
    [DisallowMultipleComponent]
    public sealed partial class BattleHud : MonoBehaviour
    {
        // ------------------------------------------------------------------
        // 墨底盘宽度自适应口径（与 Editor 侧 BattleHudZones 同源——程序集隔离各持一份，
        // 改一处必改两处）：盘宽 = 最宽行字符数 × HUD 字号 + 两侧 pad,夹在 [min, max]。
        // ------------------------------------------------------------------

        /// <summary>回合提示盘两侧内边距合计（与按钮皮 pad 观感一致）。</summary>
        internal const float PlatePadX = 8f;
        /// <summary>回合提示盘（顶中）最小/最大宽：宽变化时锚居中、两翼对称伸缩。</summary>
        internal const float TurnPlateMinWidth = 120f;
        internal const float TurnPlateMaxWidth = 300f;
        internal const float TurnPlateHeight = 24f;

        /// <summary>矮画布阈值（画布格）：低于此值 = 1080p 的 4× 降级档。4× 下武器面板顶边
        /// 距屏顶只剩 142 格，提示盘放不回徽章正下方，改到徽章右侧同一行内。</summary>
        internal const float ShortCanvasHeight = 300f;
        /// <summary>矮画布下提示盘左缘与徽章右缘的缝。</summary>
        internal const float ShortHintGapX = 4f;
        /// <summary>矮画布下提示盘高：与徽章同心一行，20 高（10 号字上下各 5）才能塞进
        /// 小地图下缘与武器面板顶边之间；小地图变高时随顶带一起下移。</summary>
        internal const float ShortHintHeight = 20f;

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

        [Header("战场引用")]
        [SerializeField] BattleController battle;
        [SerializeField] TurnManager turnManager;
        [SerializeField] BattleInteractionController interaction;

        [Header("顶栏双队血条")]
        [SerializeField] TeamBarView teamBarRed;
        [SerializeField] TeamBarView teamBarBlue;

        [Header("回合徽章（中央）")]
        [SerializeField] Image badgeRing;
        [SerializeField] MaskableGraphic badgeText;
        [SerializeField] SketchButton turnHintPlate;
        [SerializeField] MaskableGraphic turnHintText;

        /// <summary>右下操作提示裸字（纯指示，不接点击）：矮画布下降级隐藏，给底部面板让位。</summary>
        [SerializeField] MaskableGraphic sideHint;

        /// <summary>徽章/提示盘的烘焙基准 Y 与顶带累计下移量（小地图变高时只按基准偏移，不累加）。</summary>
        float _badgeBaseY;
        float _hintBaseY;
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
        [SerializeField] Button throwSelfButton;
        [SerializeField] Button endGoButton;

        [Header("操作 HUD（贴底靠左，操作中态；与操作菜单互斥）")]
        [Tooltip("操作面板根（读数行 + 发射/取消钮）。")]
        [SerializeField] GameObject operationPanelRoot;
        [SerializeField] MaskableGraphic yawReadoutText;
        [SerializeField] MaskableGraphic elevationReadoutText;
        [SerializeField] MaskableGraphic powerReadoutText;
        [SerializeField] Button confirmOperationButton;
        [SerializeField] Button cancelOperationButton;

        [Header("状态钮")]
        [SerializeField] SketchButton stateIndicator;
        [SerializeField] MaskableGraphic stateIndicatorLabel;
        [SerializeField] Button centerButton;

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
        [SerializeField] Image[] settlementStars = new Image[3];
        [SerializeField] Button settlementRestartButton;
        [SerializeField] Button settlementBackButton;

        // ------------------------------------------------------------------
        // 运行时状态
        // ------------------------------------------------------------------

        /// <summary>这一局是否战役局（结算面板按它决定显示哪些行）。</summary>
        bool _campaignBattle;

        /// <summary>对局第 N 手（每次 TurnStarted 频道触发递增；原版 §3 无回合上限）。</summary>
        int _turnNumber;

        UiMotion _motion;
        CanvasGroup _panelGroup;
        RectTransform _panelRect;
        bool _panelVisible;
        /// <summary>首次状态直接落位（不打动效、不出声），之后的翻转才播动效。</summary>
        bool _panelResolved;

        /// <summary>操作读数上一次显示的三元组（变化才写文本，避免逐帧写字符串）。</summary>
        int _lastReadoutYaw = int.MinValue;
        int _lastReadoutElevation = int.MinValue;
        int _lastReadoutPower = int.MinValue;

        /// <summary>当前操作名(状态指示钮「操作中」态用,交互操作契约 §G1;空串 = 非操作中)。</summary>
        string _operationLabel = string.Empty;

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

        /// <summary>操作 HUD（读数 + 发射/取消）是否接好。</summary>
        public bool HasOperationWiring =>
            operationPanelRoot != null && yawReadoutText != null && elevationReadoutText != null
            && powerReadoutText != null && confirmOperationButton != null && cancelOperationButton != null;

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
            if (turnHintPlate != null)
                _hintBaseY = ((RectTransform)turnHintPlate.transform).anchoredPosition.y;
            InteractionWiredByAssembly = interaction != null;
            if (interaction == null)
            {
                interaction = FindObjectOfType<BattleInteractionController>();
                Log.Warn("[BattleHud] interaction 未经装配接线，已一次性兜底解析"
                         + (interaction != null ? "成功" : "失败（Esc 矩阵的 UI 层将降级）")
                         + "。修复：跑 CheckersBrawl.EditorTools.BattleLookupWiring.Wire（写 Battle.unity）。");
            }

            WireWeaponButtons();
            WireCommandButtons();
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
        }

        void OnDisable()
        {
            // 离场兜底：暂停中直接回主菜单/选关，绝不能把 timeScale=0 带出战斗场景。
            BattlePause.ForceResume();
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
        }

        void Update()
        {
            ApplyCanvasTier();

            // 操作读数只在操作中刷新（值变化才写文本）。
            if (interaction != null && interaction.IsOperationActive)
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

            if (turnHintPlate != null)
            {
                var rect = (RectTransform)turnHintPlate.transform;
                float width = rect.rect.width;
                float y = _hintBaseY - _topBandDelta;
                rect.sizeDelta = new Vector2(width, shortCanvas ? ShortHintHeight : TurnPlateHeight);

                float x = 0f;
                if (shortCanvas && badgeRing != null)
                {
                    x = badgeRing.rectTransform.rect.width * 0.5f + ShortHintGapX + width * 0.5f;
                    y = HintBaseY() - _topBandDelta;   // 与徽章同心：小地图变高时一起下移
                }

                rect.anchoredPosition = new Vector2(x, y);
            }

            if (sideHint != null)
                sideHint.gameObject.SetActive(!shortCanvas);
        }

        /// <summary>提示盘基准 Y（盘锚点在**上缘**）：矮画布下与徽章同心——盘顶 = 徽章中心 − 盘半高，
        /// 高 20 的盘在徽章>小地图下缘 / 武器面板顶边之间恰好塞下（0–16 格顶带增量内只贴边不重叠）。
        /// 其余档用烘焙值。</summary>
        float HintBaseY()
        {
            return _shortCanvas ? _badgeBaseY + ShortHintHeight * 0.5f : _hintBaseY;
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
            if (interaction == null)
                return;

            bool selected = interaction.SelectWeapon((WeaponId)weaponId);
            ButtonFeedback(weaponButtons != null && weaponId >= 0 && weaponId < weaponButtons.Length
                ? weaponButtons[weaponId]
                : null, selected);
            if (selected)
                RefreshWeaponPanel();
        }

        void OnThrowSelfClicked()
        {
            if (interaction == null)
                return;

            ButtonFeedback(throwSelfButton, success: true);
            interaction.SelectThrowSelf();
        }

        void OnEndGoClicked()
        {
            if (interaction == null)
                return;

            ButtonFeedback(endGoButton, success: true);
            interaction.EndGo();
        }

        void OnConfirmOperationClicked()
        {
            if (interaction == null)
                return;

            ButtonFeedback(confirmOperationButton, success: true);
            interaction.ConfirmOperationFromUi();
        }

        void OnCancelOperationClicked()
        {
            if (interaction == null)
                return;

            ButtonFeedback(cancelOperationButton, success: true);
            interaction.CancelOperation();
        }

        /// <summary>「居中」：显式把画面平滑移回选中单位（无选中则当前回合行动单位）。</summary>
        void OnCenterClicked()
        {
            ButtonFeedback(centerButton, success: true);
            EventBus.Publish(BattleEvents.CameraCenterRequested);
        }

        void OnBackClicked()
        {
            ButtonFeedback(settlementBackButton, success: true);
            EventBus.Publish(SceneEvents.GoBack);
        }

        // ------------------------------------------------------------------
        // 暂停 / 返回确认 / 结算 / 重开
        // ------------------------------------------------------------------

        /// <summary>进入暂停：timeScale=0 + BattlePause 状态位（冻逐帧计数，见 BattlePause 类注释）。</summary>
        void OpenPause()
        {
            if (BattlePause.IsPaused || (turnManager != null && battle != null && battle.IsMatchOver))
                return;

            BattlePause.Pause();
            RefreshWeaponPanel(hide: true);
            HideOperationPanel();
            OpenModal(pausePanelRoot, pauseCard);
            RefreshStateIndicator();
        }

        /// <summary>解除暂停（按钮 / Esc 矩阵 C2 / P 键经 BattleUiBridge 共用）。</summary>
        public void ClosePause()
        {
            if (!BattlePause.IsPaused)
                return;

            BattlePause.Resume();
            CloseModal(pausePanelRoot);
            AudioService.PlayUi(SfxId.UiClick);
            RefreshWeaponPanel();
            RefreshStateIndicator();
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
            BattlePause.ForceResume();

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
            BattlePause.ForceResume();
            AudioService.PlayUi(SfxId.UiClick);
            EventBus.Publish(SceneEvents.GoBack);
        }

        // ------------------------------------------------------------------
        // EventBus 回调
        // ------------------------------------------------------------------

        void OnBattleStarted(BattleStartedPayload payload)
        {
            // 载荷（关卡/队伍数）不进 HUD，只用“一局开始”这个时机重建面板。
            _turnNumber = 0;
            RefreshBadge();

            // BattleStarted 时仍有待结算关卡 = 这一局从选关进来（结算面板要显示星级/招募）。
            _campaignBattle = CampaignApi.HasPendingMap;

            // 重开一局经场景重载进来：清掉可能残留的暂停态与旧模态。
            BattlePause.ForceResume();
            CloseModal(settlementPanelRoot);
            CloseModal(confirmDialogRoot);
            CloseModal(pausePanelRoot);

            BuildTeamBars();
            RefreshTurnHint();
            RefreshWeaponPanel(hide: true);
            HideOperationPanel();
            RefreshStateIndicator();
        }

        void OnTurnStarted(TurnStartedPayload payload)
        {
            // 行动角色/镜头目标由相机层消费，HUD 只刷新回合徽章与队伍条。
            _turnNumber++;
            RefreshBadge(punch: true);
            RefreshTurnHint();
            RefreshTeamBars();
            RefreshWeaponPanel(hide: true);
            HideOperationPanel();
            RefreshStateIndicator();
        }

        void OnTurnEnded(int teamNumber)
        {
            // 队伍编号不进 HUD，只用“回合结束”这个时机收起操作面。
            RefreshWeaponPanel(hide: true);
            HideOperationPanel();
            RefreshStateIndicator();
        }

        void OnActionSelected(ActionSelectedPayload action)
        {
            // 动作种类不进 HUD（面板收起与队伍条刷新与种类无关）。
            RefreshWeaponPanel(hide: true);
            RefreshTeamBars();
            RefreshStateIndicator();
        }

        void OnSelectionChanged(SelectionChangedPayload payload)
        {
            // 选中/取消/换人/落定回浏览——操作菜单随之开合；读数面板只在操作中（OperationChanged 管）。
            RefreshWeaponPanel();
            RefreshStateIndicator();
        }

        void OnOperationChanged(OperationChangedPayload payload)
        {
            // 操作名进状态钮（§G1）：跳跃 = 「跳跃」，武器 = 武器名。
            _operationLabel = payload.Active
                ? (payload.IsWeapon ? UiTextRules.WeaponName(payload.WeaponId) : UiStrings.BattleThrowSelf)
                : string.Empty;

            if (payload.Active)
            {
                RefreshWeaponPanel(hide: true);
                ShowOperationPanel();
                _lastReadoutYaw = int.MinValue;   // 强制下一次读数刷新
            }
            else
            {
                HideOperationPanel();
                // 取消操作回浏览 → 操作菜单重新弹出；进入执行则保持收起（等落定 SelectionChanged）。
                if (interaction != null && interaction.State == InteractionState.SelectedIdle)
                    RefreshWeaponPanel();
            }
            RefreshStateIndicator();
        }

        void OnCrewDamaged(CrewDamagedPayload damaged)
        {
            UpdateUnitSegment(damaged.TeamIndex, damaged.CrewId, damaged.Health, damaged.MaxHealth);

            // 受伤者 = 当前选中单位时同步右列血条（否则只有顶栏段掉血，右列停留在选中时的旧值）。
            CrewBase selected = interaction != null ? interaction.SelectedCharacter : null;
            if (selected != null
                && selected.CrewId == damaged.CrewId
                && selected.TeamIndex == damaged.TeamIndex)
                RefreshUnitHpBar(selected);

            RefreshTurnHint();
        }

        void OnCrewDied(CrewDiedPayload died)
        {
            UpdateUnitSegment(died.TeamIndex, died.CrewId, 0, CrewCatalog.MaxHealth);
            MarkPipDead(died.TeamIndex, died.CrewId);
            RefreshTurnHint();
        }

        void OnMatchFinished(MatchFinishedPayload finished)
        {
            if (turnHintText != null)
            {
                UiTextUtil.SetText(turnHintText, UiTextRules.OutcomeTitle(
                    (MatchOutcome)finished.Outcome, finished.Team1IsAi));
                FitTurnPlate();
            }

            ShowSettlement(finished);
            RefreshWeaponPanel(hide: true);
            HideOperationPanel();
        }

        // ------------------------------------------------------------------
        // 回合徽章与提示
        // ------------------------------------------------------------------

        void RefreshBadge(bool punch = false)
        {
            if (badgeText != null)
                UiTextUtil.SetText(badgeText, Mathf.Max(1, _turnNumber).ToString());

            // 徽章外观固定为像素皮（暖金环 + 黄铜宝石），不按队色乘色——
            // 队别由队血条 / 提示文字承载（像素件乘色会压平烘焙色阶）。
            if (punch && _motion != null && badgeRing != null)
                _motion.Pop(badgeRing);
        }

        /// <summary>
        /// 小地图面板比旧 102 高时，把回合徽章/提示盘整体下移，避免压在新底图上。
        /// 由 <c>BattleMinimap</c> 在算出本关面板高后调用；<paramref name="delta"/> 只取正值，
        /// 面板变矮时不向上顶（旧位置仍有安全间距）。
        /// </summary>
        public void ShiftTopBand(float delta)
        {
            if (delta <= 0f)
                return;

            _topBandDelta = delta;

            if (badgeRing != null)
            {
                RectTransform rect = badgeRing.rectTransform;
                rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, _badgeBaseY - delta);
            }

            if (turnHintPlate != null)
            {
                var rect = (RectTransform)turnHintPlate.transform;
                rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, HintBaseY() - delta);
            }
        }

        void RefreshTurnHint()
        {
            BattleTeam team = turnManager != null ? turnManager.CurrentTeam : null;
            if (turnHintText == null)
                return;

            UiTextUtil.SetText(turnHintText, team != null
                ? UiTextRules.TurnHint(team.AiControlled, team.Number)
                : string.Empty);
            FitTurnPlate();
        }

        /// <summary>回合盘宽随文案自适应（顶中锚,宽变化两翼对称伸缩）。
        /// 只写宽度不写位置——「运行时不写坐标」纪律的受控扩展:盘宽是内容自适应口径,
        /// 上下限常量与 Editor 侧 BattleHudZones 同源。矮画布下盘在徽章右侧，宽度变了
        /// 要同步重算让位 x，免得盘变宽压回徽章。</summary>
        void FitTurnPlate()
        {
            if (turnHintPlate == null || turnHintText == null)
                return;

            float width = PlateWidthFor(UiTextUtil.GetText(turnHintText), TurnPlateMinWidth, TurnPlateMaxWidth);
            var rect = (RectTransform)turnHintPlate.transform;
            rect.sizeDelta = new Vector2(width, _shortCanvas ? ShortHintHeight : TurnPlateHeight);

            if (_shortCanvas && badgeRing != null)
                rect.anchoredPosition = new Vector2(
                    badgeRing.rectTransform.rect.width * 0.5f + ShortHintGapX + width * 0.5f,
                    rect.anchoredPosition.y);
        }

        /// <summary>墨底盘宽 = 最宽行字符数 × HUD 字号 + 两侧 pad,夹在 [min, max]。
        /// 与 <see cref="UiSkin.Px.ButtonWidth"/> 同口径：全 CJK 按全宽计（半角偏宽是
        /// 安全向,略宽不截断）,无头可测。</summary>
        static float PlateWidthFor(string text, float minWidth, float maxWidth)
        {
            float widest = 0f;
            if (!string.IsNullOrEmpty(text))
            {
                foreach (string line in text.Split('\n'))
                    widest = Mathf.Max(widest, line.Length * UiSkin.Font.Hud);
            }
            return Mathf.Clamp(widest + 2f * PlatePadX, minWidth, maxWidth);
        }

        /// <summary>
        /// 状态指示钮（交互操作契约 §G1）：文字 = 当前交互状态名（操作中含操作名），
        /// 暂停态覆盖为「已暂停」。随状态翻转在各个 EventBus 回调里刷新。
        /// </summary>
        void RefreshStateIndicator()
        {
            string title;
            if (BattlePause.IsPaused)
                title = UiStrings.BattleStatePaused;
            else if (interaction == null)
                title = string.Empty;
            else
            {
                switch (interaction.State)
                {
                    case InteractionState.FreeCamera:
                        title = UiStrings.BattleStateFreeCamera;
                        break;
                    case InteractionState.SelectedIdle:
                        title = UiStrings.BattleStateSelected;
                        break;
                    case InteractionState.OperationActive:
                        title = string.Format(UiStrings.BattleStateOperationFormat, _operationLabel);
                        break;
                    case InteractionState.Executing:
                        title = UiStrings.BattleStateExecuting;
                        break;
                    default:
                        title = string.Empty;
                        break;
                }
            }

            // 状态钮：自由镜头灰面，其余态金面 sticky（空标题 = 未接线兜底，灰面）。
            if (stateIndicatorLabel != null)
                UiTextUtil.SetText(stateIndicatorLabel, title);
            if (stateIndicator != null)
                stateIndicator.Sticky = title.Length > 0 && title != UiStrings.BattleStateFreeCamera;
        }

        // ------------------------------------------------------------------

        /// <summary>
        /// 右列单位血条刷新（操作菜单与 <see cref="OnCrewDamaged"/> 共用，避免两处各自算比例）。
        /// </summary>
        void RefreshUnitHpBar(CrewBase unit)
        {
            if (unit == null || unitHpBar == null || unitHpBar.fill == null)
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
            CrewBase selected = interaction != null ? interaction.SelectedCharacter : null;
            BattleTeam team = turnManager != null ? turnManager.CurrentTeam : null;

            bool visible = !hide
                && interaction != null
                && interaction.State == InteractionState.SelectedIdle
                && selected != null
                && selected.Alive
                && team != null
                && !team.AiControlled;

            SetWeaponPanelVisible(visible);

            if (!visible)
                return;

            // 右列头条：队色职业名 + HP 条。
            if (unitNameText != null)
            {
                UiTextUtil.SetText(unitNameText,
                    UiTextRules.CrewNameByBattleSymbol(selected.CrewType));
                // 【配色冻结】维持既有 TeamText 提亮档；
                // 任何配色调整先出截图给创始人过目再落。
                UiTextUtil.SetColor(unitNameText, UiSkin.TeamText(selected.TeamIndex));
            }

            RefreshUnitHpBar(selected);

            if (throwSelfButton != null)
                throwSelfButton.interactable = selected.CurrentAction.CanThrow;

            if (endGoButton != null)
                endGoButton.interactable = true;

            // 已装备的武器名 / 说明（未装备时留空——格子本身已表意）。
            // EquippedIndex 是库存槽位下标，不是武器 id：武器 id 一律经 TryGetEquipped 取。
            WeaponInventory inventory = selected.Inventory;
            var equippedId = (WeaponId)(-1);
            bool equipped = inventory != null && inventory.TryGetEquipped(out equippedId);

            if (weaponNameText != null)
            {
                UiTextUtil.SetText(weaponNameText, equipped
                    ? UiTextRules.WeaponName(equippedId)
                    : string.Empty);
                UiTextUtil.SetColor(weaponNameText, equipped
                    ? PixelSkin.LightOf(PixelTone.Primary)
                    : UiSkin.WithAlpha(PixelSkin.PaperWhite, 0.72f));
            }

            if (weaponDescText != null)
                UiTextUtil.SetText(weaponDescText, equipped
                    ? UiTextRules.WeaponDescription(equippedId)
                    : string.Empty);

            if (weaponButtons == null)
                return;

            for (int i = 0; i < weaponButtons.Length; i++)
            {
                if (weaponButtons[i] == null)
                    continue;

                var id = (WeaponId)i;
                bool owned = inventory != null && inventory.Contains(id);
                // 未拥有 / 未接通投掷链 → 按钮禁用（theme disabled 双层影子字压暗，不烘黑图也不乘色）。
                // 现阶段只放行普通炸弹与八枚金币，其余武器即使库存里有也不可按。
                weaponButtons[i].interactable = owned && WeaponAvailability.IsPlayable(id);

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

            RefreshOperationReadout(force: true);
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

        /// <summary>三参数读数（方向/仰角/力度），值变化才写文本。</summary>
        void RefreshOperationReadout(bool force = false)
        {
            if (interaction == null || yawReadoutText == null)
                return;

            ThrowParams p = interaction.CurrentParams;
            int yaw = UiTextRules.YawRounded(p.YawDegrees);
            int elevation = UiTextRules.ElevationRounded(p.ElevationDegrees);
            int power = UiTextRules.Percent(p.Power);

            if (force || yaw != _lastReadoutYaw)
            {
                UiTextUtil.SetText(yawReadoutText, yaw + "°");
                _lastReadoutYaw = yaw;
            }
            if (force || elevation != _lastReadoutElevation)
            {
                UiTextUtil.SetText(elevationReadoutText, UiTextRules.ElevationDegrees(p.ElevationDegrees));
                _lastReadoutElevation = elevation;
            }
            if (force || power != _lastReadoutPower)
            {
                UiTextUtil.SetText(powerReadoutText, UiTextRules.StrengthPercent(p.Power));
                _lastReadoutPower = power;
            }
        }
    }
}
