using System.Collections.Generic;
using CheckersBrawl.Campaign;
using CheckersBrawl.Roguelike;
using CheckersBrawl.Core;
using CheckersBrawl.CrewManagement;
using CheckersBrawl.Battle.Levels;
using CheckersBrawl.Battle;
using CheckersBrawl.Data;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using CheckersBrawl.Data.Levels;
using CheckersBrawl.UI.Skin;

namespace CheckersBrawl.UI
{
    /// <summary>
    /// 编成与路线共用一张战役页。闯关固定本局选择的战场，自由对战可独立选取全表。
    ///
    /// 【结算弹窗】战役结算链**占位冻结休眠**（无数据来源；星级/跨关卡玩法尚未设计，
    /// 见 docs/项目/待办/地图重做.md），弹窗管线保留；解冻时需一并修弹窗几何错位。
    /// </summary>
    public sealed partial class LevelSelectController : MonoBehaviour, IEscapeHandler
    {
        /// <summary>列表行高（画布格）；行缝由 UiScrollList 的行容器给。弹性块下限按它折算行数。</summary>
        const float RowHeight = ScreenStackRules.ListRowHeight;
        ScreenStackLayout _layout;
        readonly List<FormationPiece> _formation = new List<FormationPiece>();
        int _selectedSlot = -1;
        AttachmentId? _chosenLoot;
        PieceState _replaceTarget;
        RoguelikeRunState _draft;
        bool _showedHotSeat;

        [Header("引用（场景内直连）")]
        [SerializeField] TextMeshProUGUI titleText;
        [SerializeField] TextMeshProUGUI listTitleText;
        [SerializeField] TextMeshProUGUI fixedArenaHintText;
        [SerializeField] TextMeshProUGUI headerText;
        [SerializeField] TextMeshProUGUI chapterNameText;
        [SerializeField] TextMeshProUGUI statusText;
        [SerializeField] Transform chapterContainer;
        [SerializeField] Transform levelListContainer;
        [SerializeField] Button crewButton;
        [SerializeField] Button backButton;

        [Header("结算弹窗（模态，规范 §3.6）")]
        [SerializeField] GameObject settlementModal;
        [SerializeField] TextMeshProUGUI settlementTitle;
        [SerializeField] TextMeshProUGUI settlementLevelText;
        [SerializeField] TextMeshProUGUI settlementScoreText;
        [SerializeField] TextMeshProUGUI settlementStarsText;
        [SerializeField] TextMeshProUGUI settlementUnlockText;
        [SerializeField] TextMeshProUGUI settlementFirstClearText;
        [SerializeField] TextMeshProUGUI settlementStarRuleText;
        [Tooltip("3 枚星级图标（点亮/熄灭）。")]
        [SerializeField] Image[] settlementStars = new Image[3];
        [SerializeField] Button settlementReplayButton;
        [SerializeField] Button settlementBackButton;

        [Header("字体（由 ManagementSceneSetup 注入中文字体资产）")]
        [SerializeField] TMP_FontAsset bodyFont;

        string _settledMapId;

        /// <summary>结算弹窗开合动效驱动（菜单 juice 与战斗内同口径；数值/曲线全在 UiMotionRules）。</summary>
        UiMotion _motion;

        /// <summary>菜单模态浮层栈（结算弹窗；Esc 由栈统一解析）。</summary>
        UiModalStack _modalStack;

        /// <summary>
        /// 注入 UI 引用（烘焙期由 MenuScreenPrefab 调用做序列化回写——字段名与原
        /// [SerializeField] 契约零改动）。必须在对象激活前调用。
        /// </summary>
        public void Bind(UiScreenBuilder.LevelRefs refs)
        {
            titleText = refs.TitleText;
            listTitleText = refs.ListTitleText;
            fixedArenaHintText = refs.FixedArenaHintText;
            headerText = refs.HeaderText;
            chapterNameText = refs.ChapterNameText;
            statusText = refs.StatusText;
            chapterContainer = refs.ChapterContainer;
            levelListContainer = refs.LevelListContainer;
            crewButton = refs.CrewButton;
            backButton = refs.BackButton;
            bodyFont = UiScreenBuilder.BodyFont;
            settlementModal = refs.SettlementModal;
            settlementTitle = refs.SettlementTitle;
            settlementLevelText = refs.SettlementLevelText;
            settlementScoreText = refs.SettlementScoreText;
            settlementStarsText = refs.SettlementStarsText;
            settlementUnlockText = refs.SettlementUnlockText;
            settlementFirstClearText = refs.SettlementFirstClearText;
            settlementStarRuleText = refs.SettlementStarRuleText;
            settlementStars = refs.SettlementStars;
            settlementReplayButton = refs.SettlementReplayButton;
            settlementBackButton = refs.SettlementBackButton;
        }

        /// <summary>静态文案在运行时从 <see cref="UiStrings"/> 回写：Prefab 里的烘焙值只是编辑期预览，
        /// 改文案表后无需重烘也不会出现两套文案。</summary>
        TMP_FontAsset _baseHintFont;
        float _baseHintSize;

        void ApplyStaticTexts()
        {
            if (titleText != null)
                titleText.text = UiStrings.LevelTitle;
            if (listTitleText != null)
                listTitleText.text = UiStrings.LevelListTitle;
            if (fixedArenaHintText != null)
            {
                if (_baseHintFont == null)
                {
                    _baseHintFont = fixedArenaHintText.font;
                    _baseHintSize = fixedArenaHintText.fontSize;
                }
                fixedArenaHintText.font = _baseHintFont;
                fixedArenaHintText.fontSize = _baseHintSize;
                fixedArenaHintText.text = UiStrings.LevelStatusFixedArena;
            }

            SetButtonLabel(crewButton, UiStrings.MainCrew);
            SetButtonLabel(backButton, UiStrings.Back);
            RefreshActionButtonIcons();
        }

        /// <summary>给选关底栏与结算弹窗按钮装配 12×12 图标，并同步刷新水平按钮行宽度。</summary>
        void RefreshActionButtonIcons()
        {
            UiIcons.ApplyButtonIcon(crewButton, "ui_crew", 12);
            UiIcons.ApplyButtonIcon(backButton, HotSeatSession.Active ? "ui_quit" : "ui_back", 12);
            UiIcons.ApplyButtonIcon(settlementReplayButton, "ui_restart", 12);
            UiIcons.ApplyButtonIcon(settlementBackButton, "ui_back", 12);
            if (backButton != null && backButton.transform.parent is RectTransform actionsRow && !_wide)
                UiIcons.FitHorizontalButtonRow(actionsRow);
            if (settlementBackButton != null && settlementBackButton.transform.parent is RectTransform modalRow)
                UiIcons.FitHorizontalButtonRow(modalRow);
        }

        /// <summary>把按钮可见标签写成指定文案（走 SketchButton 的可见层，避开影子层）。</summary>
        static void SetButtonLabel(Button button, string text)
        {
            TextMeshProUGUI label = RuntimeUiBuilder.GetButtonLabel(button);
            if (label != null)
                label.text = text;
        }

        void Awake()
        {
            _motion = gameObject.AddComponent<UiMotion>();
            _modalStack = UiModalStack.Ensure(transform.parent != null ? transform.parent : transform, _motion);
            UiKeyboardFocus.Ensure(transform.parent != null ? transform.parent : transform, _modalStack);

            // 整屏纵排栈：画布矮于设计高时按 ScreenStackRules 收紧间距、收缩列表，按钮行始终够得着。
            _layout = ScreenStackLayout.Ensure(transform.parent as RectTransform, ScreenStackId.LevelSelect);

            ApplyStaticTexts();
            MountManifest();
            RefreshActionButtonIcons();

            if (crewButton != null)
                crewButton.onClick.AddListener(OnCrewClicked);
            if (backButton != null)
                backButton.onClick.AddListener(OnBackClicked);
            if (settlementReplayButton != null)
                settlementReplayButton.onClick.AddListener(OnReplayClicked);
            if (settlementBackButton != null)
                settlementBackButton.onClick.AddListener(OnSettlementBackClicked);

            EventBus.Subscribe(CrewManagementEvents.CrewUnlocked, OnCrewUnlocked);
        }

        // ------------------------------------------------------------------
        // Esc（返回主菜单）
        // ------------------------------------------------------------------

        /// <summary>菜单返回层：低于模态栈（200，结算弹窗先关），高于战斗矩阵（100）。</summary>
        public int EscapePriority => 150;

        void OnEnable() => EscapeRouter.Register(this);

        void OnDisable() => EscapeRouter.Unregister(this);

        public bool HandleEscape()
        {
            if (_modalStack != null && _modalStack.IsOpen)
                return false;   // 结算弹窗由浮层栈先处理

            if (_selectedSlot >= 0)
                SelectSlot(-1);
            else
                OnBackClicked();
            return true;
        }

        void Start()
        {
            if (!HotSeatSession.Active) ShowLastSettlement();
            Refresh();
            if (!HotSeatSession.Active && !RoguelikeUnlockStore.TryFlush(SaveManager.Instance) && statusText != null)
                statusText.text = "解锁进度尚未保存，请检查存储空间或存档版本。";
        }

        void OnDestroy()
        {
            if (crewButton != null)
                crewButton.onClick.RemoveListener(OnCrewClicked);
            if (backButton != null)
                backButton.onClick.RemoveListener(OnBackClicked);
            if (settlementReplayButton != null)
                settlementReplayButton.onClick.RemoveListener(OnReplayClicked);
            if (settlementBackButton != null)
                settlementBackButton.onClick.RemoveListener(OnSettlementBackClicked);

            EventBus.Unsubscribe(CrewManagementEvents.CrewUnlocked, OnCrewUnlocked);
        }

        // ------------------------------------------------------------------
        // 结算弹窗（§3.6：一次说清 胜负 / 星级 / 评分 / 经验 / 招募）
        // ------------------------------------------------------------------

        /// <summary>把上一局结算结果以模态弹窗显示一次（打完回来时 Start 会走到这里）。</summary>
        void ShowLastSettlement()
        {
            CampaignSettlement? settlement = CampaignApi.LastSettlement;
            if (settlement == null)
            {
                CloseSettlement();
                return;
            }

            CampaignSettlement value = settlement.Value;
            _settledMapId = value.MapId;

            if (settlementTitle != null)
                settlementTitle.text = value.Cleared ? UiStrings.SettlementWin : UiStrings.SettlementFail;

            if (settlementLevelText != null)
                settlementLevelText.text = UiTextRules.SettlementLevel(UiTextRules.MapDisplayName(value.MapId));

            if (settlementScoreText != null)
                settlementScoreText.text = UiTextRules.SettlementScore(value.Score);

            if (settlementStarsText != null)
                settlementStarsText.text = UiTextRules.SettlementStars(value.Stars, StarRules.MaxStars);

            ApplyStars(value.Stars);

            if (settlementUnlockText != null)
            {
                CrewRewardPayload? reward = CampaignApi.LastReward;
                string[] unlockedIds = reward != null ? reward.Value.UnlockedCrewIds : new string[0];
                bool hasUnlock = unlockedIds.Length > 0;
                settlementUnlockText.text = hasUnlock
                    ? UiTextRules.SettlementUnlock(string.Join("、", UiTextRules.CrewDisplayNames(unlockedIds)))
                    : string.Empty;
                settlementUnlockText.gameObject.SetActive(hasUnlock);
            }

            if (settlementFirstClearText != null)
            {
                settlementFirstClearText.text = UiStrings.SettlementRowFirstClear;
                settlementFirstClearText.gameObject.SetActive(value.FirstClear);
            }

            if (settlementReplayButton != null)
            {
                settlementReplayButton.gameObject.SetActive(value.Cleared);
                TextMeshProUGUI replayLabel = RuntimeUiBuilder.GetButtonLabel(settlementReplayButton);
                if (replayLabel != null)
                    replayLabel.text = UiStrings.LevelReplay;
            }

            if (settlementStarRuleText != null)
                settlementStarRuleText.text = UiStrings.SettlementStarRuleHint;

            if (settlementBackButton != null)
            {
                TextMeshProUGUI backLabel = RuntimeUiBuilder.GetButtonLabel(settlementBackButton);
                if (backLabel != null)
                    backLabel.text = UiStrings.SettlementBackToSelect;
            }

            RefreshActionButtonIcons();

            if (settlementModal != null)
            {
                if (_modalStack != null)
                    _modalStack.Push(settlementModal, onEsc: CloseSettlement);
                else
                    RuntimeUiBuilder.OpenPanel(settlementModal, _motion);
            }

            CampaignApi.ClearLastResult();

            if (statusText != null)
                statusText.text = string.Empty;
        }

        void ApplyStars(int stars)
        {
            if (settlementStars == null)
                return;

            for (int i = 0; i < settlementStars.Length; i++)
            {
                if (settlementStars[i] == null)
                    continue;

                bool lit = i < stars;
                settlementStars[i].color = lit ? PixelSkin.MidOf(PixelTone.Primary) : UiSkin.WithAlpha(PixelSkin.Ink, 0.35f);
            }
        }

        /// <summary>结算弹窗「返回选图」：按钮反馈 + 关弹窗（Add/Remove 同一方法目标，退订可靠）。</summary>
        void OnSettlementBackClicked()
        {
            RuntimeUiBuilder.ButtonFeedback(settlementBackButton, true, _motion);
            CloseSettlement();
        }

        void CloseSettlement()
        {
            if (_modalStack != null)
                _modalStack.Pop(settlementModal);
            else
                RuntimeUiBuilder.ClosePanel(settlementModal, _motion);
        }

        void OnReplayClicked()
        {
            RuntimeUiBuilder.ButtonFeedback(settlementReplayButton, true, _motion);
            // 结算链占位冻结休眠中，本按钮当前不可达；重载即重进待战/兜底关卡
            //（SceneLoader 对同名目标自动不压栈）。
            EventBus.Publish(SceneEvents.ChangeScene, SceneNames.Battle);
        }

        // ------------------------------------------------------------------
        // 列表
        // ------------------------------------------------------------------

        /// <summary>重建选关列表。</summary>
        public void Refresh()
        {
            if (!RoguelikeRunApi.HasPlayerRun || !RoguelikeRunApi.Run.HasPendingLoot)
            {
                _chosenLoot = null;
                _replaceTarget = null;
            }
            if (_showedHotSeat && !HotSeatSession.Active)
            {
                ApplyStaticTexts();
                if (statusText != null) statusText.text = string.Empty;
            }
            _showedHotSeat = HotSeatSession.Active;
            RefreshHeader();
            RebuildLevelList();
        }

        void RefreshHeader()
        {
            if (headerText == null || chapterContainer == null)
                return;

            if (HotSeatSession.Active)
            {
                RuntimeUiBuilder.ClearChildren(chapterContainer);
                _formation.Clear();
                _selectedSlot = -1;
                headerText.text = $"红方 {HotSeatSession.RedWins}     蓝方 {HotSeatSession.BlueWins}     平局 {HotSeatSession.Draws}";
                if (titleText != null) titleText.text = "同机双人";
                if (listTitleText != null) listTitleText.text = "选择战场";
                if (chapterNameText != null) chapterNameText.text = "轮到哪方，就操作哪方的棋子";
                if (fixedArenaHintText != null) fixedArenaHintText.text = "同图再战或换图，都保留本系列比分";
                SetButtonLabel(backButton, "退出热座");
                RefreshActionButtonIcons();
                return;
            }

            // 初始编成只作预览，普通选关不会占用闯关会话。
            var run = RoguelikeRunApi.HasPlayerRun && !RoguelikeRunApi.Run.RunComplete
                ? RoguelikeRunApi.Run : (_draft ??= RoguelikeRunState.CreateNewRun());
            headerText.text = string.Empty;
            var strip = (RectTransform)chapterContainer;
            strip.SetParent(headerText.transform, false);
            strip.anchorMin = strip.anchorMax = strip.pivot = new Vector2(0.5f, 1f);
            strip.anchoredPosition = Vector2.zero;
            strip.sizeDelta = new Vector2(run.PieceCount * FormationPiece.Step, 50f);
            RuntimeUiBuilder.ClearChildren(strip);
            _formation.Clear();
            _selectedSlot = -1;
            bool ready = !run.HasPendingLoot && !run.HasPendingRoute && !run.WorkshopPending;
            for (int i = 0; i < run.PieceCount; i++)
            {
                var piece = run.Pieces[i];
                var rect = RuntimeUiBuilder.CreateRect("Piece" + piece.Id, strip);
                rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
                rect.sizeDelta = new Vector2(36f, 50f);
                var item = rect.gameObject.AddComponent<FormationPiece>();
                item.Bind(i, run.PieceCount, piece.Attachments, ready,
                    ready || (run.HasPendingLoot && _replaceTarget == null) ? (System.Action<int>)ChoosePiece : null, SwapPieces);
                item.Select(piece == _replaceTarget);
                _formation.Add(item);
                var number = RuntimeUiBuilder.CreateText("Number", rect, piece.Id.ToString(), UiSkin.Font.Body,
                    TextAlignmentOptions.Center, UiSkin.TeamRedText, bodyFont);
                number.raycastTarget = false;
                number.rectTransform.sizeDelta = new Vector2(14f, 14f);
                number.rectTransform.anchoredPosition = new Vector2(14f, -13f);
            }
        }

        bool InputBlocked => (_modalStack != null && _modalStack.IsOpen)
            || (SceneLoader.Instance != null && SceneLoader.Instance.IsLoading);

        void ChoosePiece(int slot)
        {
            if (InputBlocked) return;
            if (RoguelikeRunApi.HasPlayerRun && RoguelikeRunApi.Run.HasPendingLoot)
            {
                if (!_chosenLoot.HasValue || _replaceTarget != null) return;
                var piece = RoguelikeRunApi.Run.Pieces[slot];
                var item = _chosenLoot.Value;
                if (RoguelikeRunApi.TryClaimAttachment(piece.Id, item))
                    Refresh();
                else if (item == AttachmentId.SpringBoots && piece.HasAttachment(item))
                {
                    if (chapterNameText != null) chapterNameText.text = "已有弹簧靴，请换一名棋子";
                }
                else if (piece.Attachments.Count == RoguelikeRules.MaxAttachmentsPerPiece
                    && CountItem(piece, item) < piece.Attachments.Count)
                {
                    _replaceTarget = piece;
                    Refresh();
                }
                else if (chapterNameText != null)
                    chapterNameText.text = "没有可替换的物件，请换一名棋子";
                return;
            }
            if (_selectedSlot < 0 || _selectedSlot == slot)
                SelectSlot(_selectedSlot == slot ? -1 : slot);
            else
                SwapPieces(_selectedSlot, slot);
        }

        void SelectSlot(int slot)
        {
            _selectedSlot = slot;
            for (int i = 0; i < _formation.Count; i++)
                _formation[i].Select(i == slot);
            if (chapterNameText != null)
                chapterNameText.text = slot < 0 ? "点选或拖动棋子换位" : "选择另一名棋子交换位置";
        }

        void SwapPieces(int from, int to)
        {
            if (InputBlocked) return;
            if (!RoguelikeRunApi.HasPlayerRun || RoguelikeRunApi.Run.RunComplete)
            {
                var maps = PendingLevel.RunMaps();
                if (maps.Count == 0) return;
                RoguelikeRunApi.StartNewRun(System.Environment.TickCount, maps);
            }
            if (RoguelikeRunApi.TrySwapFormation(from, to))
                Refresh();
        }

        void RebuildLevelList()
        {
            if (levelListContainer == null)
                return;

            UiTextUtil.WarnIfMissing(bodyFont, "选关列表");
            RuntimeUiBuilder.ClearChildren(levelListContainer);

            int index = 0;
            StartManifest();
            if (HotSeatSession.Active)
                AddFreeBattleRows(ref index);
            else
            {
                AddRunRows(ref index);
                AddRow(index++, "同机双人    红蓝轮流 · 跨局比分", EnterHotSeat, "HotSeatEntry");
                if (_replaceTarget == null && (!RoguelikeRunApi.HasPlayerRun ||
                    !(RoguelikeRunApi.Run.HasPendingLoot || RoguelikeRunApi.Run.HasPendingRoute || RoguelikeRunApi.Run.WorkshopPending)))
                    AddFreeBattleRows(ref index);
            }
            _actualRows = index;
            if (_wall != null) ArrangeManifest();
            else if (_layout != null) _layout.SetListRows(index);
        }

        void AddFreeBattleRows(ref int index)
        {
            foreach (var entry in BuildLevelList())
            {
                int number = entry.LevelNumber;
                string mode = HotSeatSession.Active ? "同机双人" : "自由对战";
                AddRow(index++, mode + "    " + entry.Label, button => OnLevelClicked(number, button), "FreeBattle" + number);
            }
        }

        void AddRow(int index, string label, System.Action<Button> action, string controlName = null)
        {
            RectTransform row = RuntimeUiBuilder.CreateRow(levelListContainer, index, CurrentRowHeight);
            Button button = RuntimeUiBuilder.RowButton(row);
            if (controlName != null) button.name = controlName;
            TextMeshProUGUI text = RuntimeUiBuilder.CreateText("Label", row, label, UiSkin.Font.Body,
                TextAlignmentOptions.Left, RuntimeUiBuilder.ListItemTextColor(ListItemState.Normal), bodyFont);
            button.onClick.AddListener(() =>
            {
                if (SceneLoader.Instance != null && SceneLoader.Instance.IsLoading)
                    return;
                action(button);
            });
            RuntimeUiBuilder.LayoutRowContent(row, text, CurrentRowHeight);
            UiIcons.AttachRowIcon(row, RowIconKeyFor(controlName), 12);
            AddChoice(row, text, controlName, label, index);
        }

        static string RowIconKeyFor(string controlName)
        {
            if (string.IsNullOrEmpty(controlName))
                return "ui_discard";
            if (controlName == "EnterRunBattle")
                return "ui_battle";
            if (controlName == "HotSeatEntry")
                return "ui_duel";
            if (controlName == "VisitWorkshop")
                return "ui_workshop";
            if (controlName == "WorkshopResupply")
                return "ui_resupply";
            if (controlName == "CancelReplacement")
                return "ui_back";
            if (controlName == "LootGamblerDice")
                return "rl_gambler_dice_12";
            if (controlName.StartsWith("DoubleRoll", System.StringComparison.Ordinal))
                return "rl_double_roll_12";
            if (controlName.StartsWith("LoadedDice", System.StringComparison.Ordinal))
                return "rl_loaded_dice_12";
            if (controlName.StartsWith("FreeBattle", System.StringComparison.Ordinal))
                return HotSeatSession.Active ? "ui_duel" : "ui_free_battle";

            if (controlName.StartsWith("Route", System.StringComparison.Ordinal))
            {
                if (int.TryParse(controlName.Substring(5), out int map) && RoguelikeRunApi.HasPlayerRun)
                {
                    foreach (var door in RoguelikeRunApi.Run.RouteDoors)
                    {
                        if (!door.IsWorkshop && door.MapNumber == map)
                        {
                            return door.NodeType switch
                            {
                                NodeType.Elite => "ui_node_elite",
                                NodeType.Boss => "ui_node_boss",
                                NodeType.Workshop => "ui_workshop",
                                _ => "ui_node_normal"
                            };
                        }
                    }
                }
                return "ui_node_normal";
            }

            string attName = null;
            if (controlName.StartsWith("Loot", System.StringComparison.Ordinal))
                attName = controlName.Substring(4);
            else if (controlName.StartsWith("Replace", System.StringComparison.Ordinal))
                attName = controlName.Substring(7);

            if (attName != null && System.Enum.TryParse(attName, out AttachmentId att))
            {
                return att switch
                {
                    AttachmentId.ArmorShell => "att_armor_shell_12",
                    AttachmentId.SpringBoots => "att_spring_boots_12",
                    AttachmentId.FirstAidKit => "att_first_aid_kit_12",
                    AttachmentId.SniperScope => "att_sniper_scope_12",
                    AttachmentId.BlastFuse => "att_blast_fuse_12",
                    AttachmentId.PersonalAnchor => "att_personal_anchor_12",
                    _ => "ui_scene"
                };
            }

            return "ui_scene";
        }

        bool AddDiceUpgradeRows(ref int index, bool workshop)
        {
            var run = RoguelikeRunApi.Run;
            bool hasDice = false;
            foreach (var bag in run.Weapons)
            {
                if (bag.WeaponId != RoguelikeWeaponId.GamblerDice) continue;
                hasDice = true;
                int id = bag.InstanceId;
                string set = $"骰组{bag.DiceSetNumber}  余{bag.AmmoRemaining}";
                if (!bag.HasBranch(RoguelikeCatalog.DoubleRollBranch))
                    AddRow(index++, $"{set}    双骰连掷    一次选两颗",
                        button => Choose(button, workshop ? RoguelikeRunApi.TryWorkshopDoubleRoll(id)
                        : RoguelikeRunApi.TryClaimDiceUpgrade(id, RoguelikeCatalog.DoubleRollBranch)), "DoubleRoll" + id);
                if (!bag.HasBranch(RoguelikeCatalog.LoadedDiceBranch))
                    AddRow(index++, $"{set}    灌铅底面    保底1点，高点落锚",
                        button => Choose(button, workshop ? RoguelikeRunApi.TryWorkshopLoadedDice(id)
                        : RoguelikeRunApi.TryClaimDiceUpgrade(id, RoguelikeCatalog.LoadedDiceBranch)), "LoadedDice" + id);
            }
            return hasDice;
        }

        void CancelReplacement()
        {
            _replaceTarget = null;
            Refresh();
        }

        void AddReplacementRows(ref int index, PieceState piece, AttachmentId reward)
        {
            if (chapterNameText != null)
                chapterNameText.text = $"棋子 {piece.Id} 已满    装备{RoguelikeCatalog.GetAttachment(reward).DisplayName}";
            if (listTitleText != null) listTitleText.text = "选择要丢弃的一件物品";
            var shown = new HashSet<AttachmentId>();
            foreach (var old in piece.Attachments)
            {
                if (old == reward || !shown.Add(old)) continue;
                var definition = RoguelikeCatalog.GetAttachment(old);
                string loss = old switch
                {
                    AttachmentId.ArmorShell => CountItem(piece, old) > 1
                        ? $"生命 -{definition.MaxHealthBonus}" : $"生命 -{definition.MaxHealthBonus}    恢复正常击退",
                    AttachmentId.SpringBoots => "失去第二次跳跃",
                    AttachmentId.FirstAidKit => "少一次免费复活",
                    _ => definition.Description
                };
                AddRow(index++, $"丢弃{definition.DisplayName}    {loss}", button =>
                {
                    if (InputBlocked || _replaceTarget != piece || _chosenLoot != reward) return;
                    Choose(button, RoguelikeRunApi.TryClaimAttachment(piece.Id, reward, old));
                }, "Replace" + old);
            }
            AddRow(index++, "取消替换", _ => CancelReplacement(), "CancelReplacement");
        }

        static int CountItem(PieceState piece, AttachmentId item)
        {
            int total = 0;
            foreach (var current in piece.Attachments)
                if (current == item) total++;
            return total;
        }

        void AddRunRows(ref int index)
        {
            var run = RoguelikeRunApi.HasPlayerRun ? RoguelikeRunApi.Run : null;
            bool fresh = run == null || run.RunComplete;
            if (statusText != null)
            {
                statusText.text = fresh || run.WorkshopPending || run.HasPendingLoot ? string.Empty
                    : run.HasPendingRoute
                        ? run.RouteTargetLevel == RoguelikeRules.BossLevelWithinChapter
                            ? GoalText(RunObjective.For(NodeType.Boss, run.RouteTargetChapter))
                            : "普通：清场    精英：还须保护排首棋子"
                        : GoalText(RunObjective.For(run.CurrentNode, run.CurrentChapter));
            }
            if (_replaceTarget != null && _chosenLoot.HasValue)
            {
                AddReplacementRows(ref index, _replaceTarget, _chosenLoot.Value);
                return;
            }
            if (chapterNameText != null)
                chapterNameText.text = fresh ? "点选或拖动棋子换位" : run.HasPendingLoot ? (_chosenLoot.HasValue
                    ? $"点选棋子装备{RoguelikeCatalog.GetAttachment(_chosenLoot.Value).DisplayName}" : RoguelikeRunApi.CanClaimDiceSet
                        ? "骰组直接领取，挂件需选择棋子" : "先选战利品，再点选棋子") :
                    run.WorkshopPending ? "本次可选一项整备" : run.HasPendingRoute ? "下一站" : "点选或拖动棋子换位";
            if (fixedArenaHintText != null)
            {
                // 只有当额度可能不够时才打断常规整备信息。选择王冠仍沿用上方原提示。
                if (!fresh && run.ReviveQuota < run.PieceCount && !run.HasPendingLoot && !run.WorkshopPending)
                {
                    // 窄屏的底注只有 12 格高，使用原生 8 像素字而非缩放 10 像素图集。
                    if (!_wide)
                    {
                        fixedArenaHintText.font = UiKit.ResolvePixelFont(UiSkin.Font.Tiny, fixedArenaHintText.font);
                        fixedArenaHintText.fontSize = UiSkin.Font.Tiny;
                    }
                    fixedArenaHintText.text = run.ReviveQuota == 0
                        ? "额度 0   无急救时阵亡将永久减员"
                        : $"额度 {run.ReviveQuota}   急救优先，从左到右复活，超额永久减员";
                }
                else fixedArenaHintText.text = fresh ? UiStrings.LevelStatusFixedArena
                    : $"第 {run.CurrentChapter} 章   第 {run.CurrentLevel} 关      小队 {run.PieceCount} 人      复活额度 {run.ReviveQuota}";
            }

            if (!fresh && run.HasPendingLoot)
            {
                if (RoguelikeRunApi.HasDiceUpgradeLoot)
                {
                    if (listTitleText != null) listTitleText.text = "骰组进化";
                    if (chapterNameText != null) chapterNameText.text = "选择一套骰组，解锁一项升级";
                    AddDiceUpgradeRows(ref index, false);
                    AddRow(index++, "放弃进化", button => Choose(button, RoguelikeRunApi.TrySkipLoot()));
                    return;
                }
                if (listTitleText != null) listTitleText.text = "选择一件战利品";
                if (RoguelikeRunApi.CanClaimDiceSet)
                    AddRow(index++, "赌徒骰组    全队共享七颗骰子", button =>
                    {
                        if (!InputBlocked) Choose(button, RoguelikeRunApi.TryClaimDiceSet());
                    }, "LootGamblerDice");
                foreach (var item in RoguelikeRunApi.LootPool)
                {
                    if (!RoguelikeRunApi.Unlocks.IsUnlocked(item)) continue;
                    var definition = RoguelikeCatalog.GetAttachment(item);
                    string effect = item switch
                    {
                        AttachmentId.ArmorShell => $"生命 +{definition.MaxHealthBonus}    击退减半",
                        AttachmentId.SpringBoots => "每回合可跳两次",
                        _ => "阵亡时免扣一次复活额度"
                    };
                    string prefix = _chosenLoot == item ? "已选    " : "";
                    AddRow(index++, $"{prefix}{definition.DisplayName}    {effect}", button =>
                    {
                        if (InputBlocked) return;
                        _chosenLoot = item;
                        Refresh();
                    }, "Loot" + item);
                }
                AddRow(index++, "放弃战利品", button => Choose(button, RoguelikeRunApi.TrySkipLoot()));
                return;
            }

            if (!fresh && run.WorkshopPending)
            {
                if (listTitleText != null) listTitleText.text = "整备工坊";
                bool hasDice = AddDiceUpgradeRows(ref index, true);
                string refill = hasDice ? $"    每套骰子 +{RoguelikeRules.WorkshopTotalAmmoBonus}" : "";
                AddRow(index++, $"整备补给    复活额度 +{RoguelikeRules.WorkshopReviveQuotaBonus}{refill}",
                    button => Choose(button, RoguelikeRunApi.TryWorkshopResupply()), "WorkshopResupply");
                return;
            }

            if (!fresh && run.HasPendingRoute)
            {
                bool finale = run.RouteTargetChapter == RoguelikeRules.ChapterCount
                    && run.RouteTargetLevel == RoguelikeRules.LevelsPerChapter;
                if (listTitleText != null)
                    listTitleText.text = $"选择路线    {run.RouteTargetChapter} - {run.RouteTargetLevel}";
                if (chapterNameText != null)
                    chapterNameText.text = "选定战场后调整站位";
                foreach (var door in run.RouteDoors)
                {
                    if (door.IsWorkshop)
                    {
                        AddRow(index++, "整备工坊    每章一次，保留两条路线",
                            button => Choose(button, RoguelikeRunApi.TryChooseDoor(door)), "VisitWorkshop");
                        continue;
                    }
                    if (!LevelAssetLibrary.TryGetLevel(door.MapNumber, out var map)) continue;
                    string reward = finale ? "最终战" : door.RewardType == RewardType.BuildTreeUpgrade
                        ? run.HasDiceUpgradeTarget ? "骰组进化" : "赌徒骰组"
                        : "战利品";
                    string title = $"{NodeName(door.NodeType)}    {map.displayName}    {reward}";
                    AddRow(index++, title, button => Choose(button, RoguelikeRunApi.TryChooseDoor(door)),
                        "Route" + door.MapNumber);
                }
                return;
            }

            if (listTitleText != null) listTitleText.text = fresh ? "选择玩法" : "确认出战";
            var maps = fresh ? PendingLevel.RunMaps() : null;
            int number = fresh ? (maps.Count > 0 ? maps[0] : 0) : run.CurrentMapNumber;
            if (!LevelAssetLibrary.TryGetLevel(number, out var level) ||
                !PendingLevel.FitsSquad(level, fresh ? RoguelikeRules.InitialPieceCount : run.PieceCount))
            {
                if (statusText != null) statusText.text = "战场不可用，无法确认出战。";
                return;
            }
            string action = fresh ? "开始闯关" : "继续闯关";
            var goal = RunObjective.For(fresh ? NodeType.Normal : run.CurrentNode, fresh ? 1 : run.CurrentChapter);
            if (!fresh && goal.GuardFirst && chapterNameText != null)
                chapterNameText.text = $"保护 {run.Pieces[0].Id} 号    拖到排首更换王冠";
            string detail = fresh ? "三章十二战" : NodeName(run.CurrentNode);
            AddRow(index++, $"{action}    {level.displayName}    {detail}", button =>
            {
                if (InputBlocked) return;
                if (fresh)
                    RoguelikeRunApi.StartNewRun(System.Environment.TickCount, maps);
                bool started = PendingLevel.TryEnterRunBattle(number);
                RuntimeUiBuilder.ButtonFeedback(button, started, _motion);
                if (!started && statusText != null)
                    statusText.text = "无法进入关卡，请重试。";
            }, "EnterRunBattle");
        }

        static string GoalText(RunObjective goal)
        {
            if (goal.EnemyCrowns == 0)
                return goal.GuardFirst ? "保护排首红冠，清除所有蓝棋" : "清除蓝棋，落水即出局";
            if (goal.GuardFirst) return "保护排首红冠，夺下两顶蓝冠";
            return goal.EnemyCrowns == 2 ? "击落两枚蓝冠棋子，不必清场" : "击落蓝冠棋子，不必清场";
        }

        static string NodeName(NodeType type) => type switch
        {
            NodeType.Elite => "精英",
            NodeType.Boss => "首领",
            _ => "普通"
        };

        void Choose(Button button, bool success)
        {
            RuntimeUiBuilder.ButtonFeedback(button, success, _motion);
            if (success)
                Refresh();
        }

        /// <summary>
        /// 关卡表：编号取自关卡号本身，按号升序——不依赖声明顺序，
        /// 也不需要在别处维护一张"顺序表"。
        /// </summary>
        static List<LevelListRow> BuildLevelList()
        {
            IReadOnlyList<LevelAssetPayload> levels = LevelAssetLibrary.Levels;
            var rows = new List<LevelListRow>(levels.Count);

            for (int i = 0; i < levels.Count; i++)
            {
                LevelAssetPayload level = levels[i];
                rows.Add(new LevelListRow(level.levelNumber, level.displayName));
            }

            rows.Sort((a, b) => a.LevelNumber.CompareTo(b.LevelNumber));
            return rows;
        }

        /// <summary>选关列表的一行（纯视图数据）。</summary>
        readonly struct LevelListRow
        {
            /// <summary>关卡号（排序键）。</summary>
            public readonly int LevelNumber;

            /// <summary>行标签（theme list_item 的唯一一条左对齐文本）。</summary>
            public readonly string Label;

            public LevelListRow(int levelNumber, string label)
            {
                LevelNumber = levelNumber;
                Label = label;
            }
        }

        // 单位显示名统一走 UiTextRules（CrewDisplayNames，与结算 HUD、
        // 单位管理同源），本类只做调用。

        // ------------------------------------------------------------------
        // 按钮
        // ------------------------------------------------------------------

        /// <summary>
        /// 出战关卡：<see cref="PendingLevel.SetPending"/> 成功即切 Battle。
        /// 关卡自带布阵（关卡资产里的 units）→ 不做空编成拦截。
        /// </summary>
        void EnterHotSeat(Button action)
        {
            if (InputBlocked) return;
            RuntimeUiBuilder.ButtonFeedback(action, true, _motion);
            HotSeatSession.OpenMapChoice();
            _replaceTarget = null;
            Refresh();
        }

        void OnLevelClicked(int levelNumber, Button action)
        {
            if (HotSeatSession.Active)
            {
                bool accepted = HotSeatSession.TryStart(levelNumber);
                RuntimeUiBuilder.ButtonFeedback(action, accepted, _motion);
                if (!accepted && statusText != null) statusText.text = "这张战场未能进入，请再选一次";
                return;
            }
            RuntimeUiBuilder.ButtonFeedback(action, true, _motion);
            if (PendingLevel.SetPending(levelNumber))
                EventBus.Publish(SceneEvents.ChangeScene, SceneNames.Battle);
            else
                Log.Warn("[LevelSelect] 关卡 " + levelNumber + " 取不到关卡资产，出战请求已忽略");
        }

        void OnCrewClicked()
        {
            RuntimeUiBuilder.ButtonFeedback(crewButton, true, _motion);
            EventBus.Publish(SceneEvents.ChangeScene, SceneNames.CrewManagement);
        }

        internal Button MenuProbeBackButton => backButton;

        void OnBackClicked()
        {
            if (HotSeatSession.Active)
            {
                if (InputBlocked) return;
                RuntimeUiBuilder.ButtonFeedback(backButton, true, _motion);
                HotSeatSession.Exit();
                Refresh();
                return;
            }
            if (_replaceTarget != null)
            {
                CancelReplacement();
                return;
            }
            RuntimeUiBuilder.ButtonFeedback(backButton, true, _motion);
            EventBus.Publish(SceneEvents.GoBack);
        }

        void OnCrewUnlocked(CrewUnlockedPayload unlocked)
        {
            if (statusText != null)
                statusText.text = string.Format(UiStrings.LevelStatusNewCrewFormat, unlocked.DisplayName);
        }
    }
}
