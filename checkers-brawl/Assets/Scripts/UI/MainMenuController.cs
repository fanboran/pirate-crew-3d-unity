using System.Collections;
using System.Collections.Generic;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Levels;
using CheckersBrawl.Campaign;
using CheckersBrawl.Core;
using CheckersBrawl.Audio;
using CheckersBrawl.Data;
using CheckersBrawl.Settings;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using CheckersBrawl.Data.Levels;
using CheckersBrawl.UI.Skin;

namespace CheckersBrawl.UI
{
    /// <summary>
    /// 主菜单控制器。
    ///
    /// 【行为】
    ///   - 进入战斗：发布 EventBus 切场景频道（<see cref="SceneEvents.ChangeScene"/>，载荷为场景名），
    ///     由 SceneLoader 统一处理，以此示范事件驱动架构——UI 不直接持有 SceneLoader 引用。
    ///   - 战斗入口 → <see cref="SceneNames.LevelSelect"/>（必经选关）；开发版保留单位管理与调试场景入口。
    ///   - 设置（**真接线**）：音量四路实时改 <see cref="AudioService"/>、画质档与全屏立即切
    ///     <see cref="VideoSettingsService"/>；全部改动在关面板时统一落盘（设置槽 9）。
    ///     像素比例（2× / 3× / 4×）走 <see cref="PixelScaleService"/>：改了就立即落盘，
    ///     3× / 4× 先警告、应用后套倒计时还原（见 MainMenuController.PixelScale.cs）。
    ///   - 退出游戏：先弹确认框（破坏性操作），确认后退出；编辑器下 Application.Quit 不生效属预期。
    ///   - 承担管理循环的**接线点**：订阅结算事件 + 读取存档进度。
    /// </summary>
    public sealed partial class MainMenuController : MonoBehaviour
    {
        /// <summary>EventBus 切场景频道（<see cref="SceneEvents.ChangeScene"/>；payload 为 string 场景名，与 SceneLoader 约定一致）。</summary>

        [SerializeField] Button battleButton;
        [SerializeField] Button crewButton;
        [SerializeField] Button settingsButton;
        [SerializeField] Button quitButton;
        [SerializeField] TextMeshProUGUI titleText;
        [SerializeField] TextMeshProUGUI statusText;
        [SerializeField] TextMeshProUGUI versionText;

        [Header("设置面板（真接线）")]
        [Tooltip("设置面板根节点；默认隐藏，由「设置」按钮开关。")]
        [SerializeField] GameObject settingsPanel;
        [SerializeField] Button settingsBackButton;
        [SerializeField] Button settingsCloseButton;
        [SerializeField] Button settingsRestoreButton;
        [SerializeField] Stick.Controls.SketchSlider masterVolumeSlider;
        [SerializeField] Stick.Controls.SketchSlider sfxVolumeSlider;
        [SerializeField] Stick.Controls.SketchSlider musicVolumeSlider;
        [SerializeField] Stick.Controls.SketchSlider ambientVolumeSlider;
        [SerializeField] Button qualityHighButton;
        [SerializeField] Button qualitySmoothButton;
        [SerializeField] Button fullscreenOnButton;
        [SerializeField] Button fullscreenOffButton;
        [SerializeField] Button aimPointButton;
        [SerializeField] Button aimDragButton;

        /// <summary>设置页的待保存瞄准方式（关面板时统一落盘）。</summary>
        AimMode _pendingAimMode = AimSettingsStore.DefaultMode;
        bool _settingsSaveFailed;
        bool _pixelScaleSavePending;

        [Header("分辨率（真接线）")]
        [Tooltip("分辨率循环钮：点击在 跟随系统 → 各可选分辨率 间循环；真源 VideoSettingsService。")]
        [SerializeField] Button resolutionButton;

        [Header("退出确认")]
        [SerializeField] GameObject quitConfirmPanel;
        [SerializeField] Button quitConfirmOkButton;
        [SerializeField] Button quitConfirmCancelButton;
        [Tooltip("标题带右上 ×：与「取消」同一套关闭。构建期挂在 × 上的监听不进序列化，必须在这里接。")]
        [SerializeField] Button quitConfirmCloseButton;

        [Header("分辨率切换确认（倒计时还原）")]
        [SerializeField] GameObject resolutionConfirmPanel;
        [SerializeField] Button resolutionKeepButton;
        [SerializeField] Button resolutionRevertButton;
        [SerializeField] Image resolutionCountdownFill;

        // 调试入口的按钮与清单窗都由 Awake 运行时创建，不进 Prefab。
        Button debugScenesButton;
        GameObject debugScenesPanel;
        Button debugScenesCloseButton;
        Button debugScenesBackButton;
        Transform debugScenesList;

        /// <summary>倒计时时长（秒）：走完自动还原。</summary>
        const float ResolutionConfirmSeconds = 15f;
        /// <summary>倒计时条满宽（画布单位，与 UiScreenBuilder 的条宽同源）。</summary>
        const float ResolutionTrackWidth = 116f;

        /// <summary>
        /// 倒计时确认的还原点：一次变更前的设置快照。显示三项（分辨率 / 全屏 / 画质）是倒计时
        /// 要兜底的部分——切坏了会黑屏，用户够得着的只有自动还原；像素比例、音量与瞄准方式只为
        /// 「恢复默认」的整体撤销而入镜：它一次重置全部设置，还原不能只退一半。
        /// </summary>
        struct SettingsSnapshot
        {
            public int Width;
            public int Height;
            public bool Fullscreen;
            public int Quality;
            public int PixelScale;
            public float Master;
            public float Sfx;
            public float Music;
            public float Ambient;
            public AimMode Aim;
        }

        /// <summary>倒计时确认的还原点（变更前的设置快照）。</summary>
        SettingsSnapshot _settingsPrevious;

        Coroutine _resolutionCountdown;

        /// <summary>面板开合动效驱动（菜单 juice 与战斗内同口径；数值/曲线全在 UiMotionRules）。</summary>
        UiMotion _motion;

        /// <summary>菜单模态浮层栈（设置/退出确认共用；Esc 由栈统一解析）。</summary>
        UiModalStack _modalStack;

        /// <summary>
        /// 注入 UI 引用（烘焙期由 MenuScreenPrefab 调用做序列化回写——字段名与原
        /// [SerializeField] 契约零改动）。必须在对象激活前调用。
        /// </summary>
        public void Bind(UiScreenBuilder.MainMenuRefs refs)
        {
            battleButton = refs.BattleButton;
            crewButton = refs.CrewButton;
            settingsButton = refs.SettingsButton;
            titleText = refs.TitleText;
            quitButton = refs.QuitButton;
            statusText = refs.StatusText;
            versionText = refs.VersionText;
            settingsPanel = refs.SettingsPanel;
            settingsBackButton = refs.SettingsBackButton;
            settingsCloseButton = refs.SettingsCloseButton;
            settingsRestoreButton = refs.SettingsRestoreButton;
            masterVolumeSlider = refs.MasterSlider;
            sfxVolumeSlider = refs.SfxSlider;
            musicVolumeSlider = refs.MusicSlider;
            ambientVolumeSlider = refs.AmbientSlider;
            qualityHighButton = refs.QualityHighButton;
            qualitySmoothButton = refs.QualitySmoothButton;
            fullscreenOnButton = refs.FullscreenOnButton;
            fullscreenOffButton = refs.FullscreenOffButton;
            resolutionButton = refs.ResolutionButton;
            aimPointButton = refs.AimPointButton;
            aimDragButton = refs.AimDragButton;
            BindPixelScale(refs);
            quitConfirmPanel = refs.QuitConfirmPanel;
            quitConfirmOkButton = refs.QuitConfirmOkButton;
            quitConfirmCancelButton = refs.QuitConfirmCancelButton;
            quitConfirmCloseButton = refs.QuitConfirmCloseButton;
            resolutionConfirmPanel = refs.ResolutionConfirmPanel;
            resolutionKeepButton = refs.ResolutionKeepButton;
            resolutionRevertButton = refs.ResolutionRevertButton;
            resolutionCountdownFill = refs.ResolutionCountdownFill;
        }

        /// <summary>静态文案在运行时从 <see cref="UiStrings"/> 回写：Prefab 里的烘焙值只是编辑期预览，
        /// 改文案表后无需重烘也不会出现两套文案。</summary>
        void ApplyStaticTexts()
        {
            if (titleText != null)
                titleText.text = UiStrings.MainTitle;

            SetButtonLabel(battleButton, UiStrings.MainBattle);
            SetButtonLabel(crewButton, UiStrings.MainCrew);
            SetButtonLabel(settingsButton, UiStrings.MainSettings);
            SetButtonLabel(quitButton, UiStrings.MainQuit);
        }

        /// <summary>把按钮可见标签写成指定文案（<see cref="RuntimeUiBuilder.GetButtonLabel"/>
        /// 走 SketchButton 的可见层，避开影子层）。</summary>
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

            ApplyStaticTexts();

            if (transform.parent != null && transform.parent.Find("MenuWindow") is RectTransform menuRect)
            {
                Button developmentCrew = null;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                developmentCrew = crewButton;
                UiScreenBuilder.DebugEntryResult debug =
                    UiScreenBuilder.BuildDebugEntry(menuRect.parent, menuRect, settingsButton);
                debugScenesButton = debug.Button;
                debugScenesPanel = debug.Panel.Root;
                debugScenesCloseButton = debug.Panel.CloseButton;
                debugScenesBackButton = debug.Panel.BackButton;
                debugScenesList = debug.Panel.List;
                ScreenStackLayout.Ensure((RectTransform)debug.Panel.Root.transform, ScreenStackId.DebugScenes);
#else
                if (crewButton != null) crewButton.gameObject.SetActive(false);
#endif
                MainMenuLanding.Mount(menuRect, battleButton, settingsButton, quitButton,
                    debugScenesButton, developmentCrew, versionText, statusText);
            }

            if (battleButton != null)
                battleButton.onClick.AddListener(OnBattleClicked);
            if (crewButton != null)
                crewButton.onClick.AddListener(OnCrewClicked);
            if (settingsButton != null)
                settingsButton.onClick.AddListener(OpenSettings);
            if (debugScenesButton != null)
                debugScenesButton.onClick.AddListener(OpenDebugScenes);
            if (debugScenesCloseButton != null)
                debugScenesCloseButton.onClick.AddListener(CloseDebugScenes);
            if (debugScenesBackButton != null)
                debugScenesBackButton.onClick.AddListener(CloseDebugScenes);
            if (quitButton != null)
                quitButton.onClick.AddListener(OnQuitClicked);

            if (settingsBackButton != null)
                settingsBackButton.onClick.AddListener(CloseSettings);
            if (settingsCloseButton != null)
                settingsCloseButton.onClick.AddListener(CloseSettings);   // 标题带右上 ×：同返回
            if (settingsRestoreButton != null)
                settingsRestoreButton.onClick.AddListener(RestoreDefaults);

            WireVolumeSlider(masterVolumeSlider, AudioCategory.Master);
            WireVolumeSlider(sfxVolumeSlider, AudioCategory.Sfx);
            WireVolumeSlider(musicVolumeSlider, AudioCategory.Music);
            WireVolumeSlider(ambientVolumeSlider, AudioCategory.Ambient);

            if (qualityHighButton != null)
                qualityHighButton.onClick.AddListener(() =>
                {
                    RuntimeUiBuilder.ButtonFeedback(qualityHighButton, true, _motion);
                    SetQuality(VideoSettingsStore.QualityHigh);
                });
            if (qualitySmoothButton != null)
                qualitySmoothButton.onClick.AddListener(() =>
                {
                    RuntimeUiBuilder.ButtonFeedback(qualitySmoothButton, true, _motion);
                    SetQuality(VideoSettingsStore.QualitySmooth);
                });
            if (fullscreenOnButton != null)
                fullscreenOnButton.onClick.AddListener(() =>
                {
                    RuntimeUiBuilder.ButtonFeedback(fullscreenOnButton, true, _motion);
                    SetFullscreen(true);
                });
            if (fullscreenOffButton != null)
                fullscreenOffButton.onClick.AddListener(() =>
                {
                    RuntimeUiBuilder.ButtonFeedback(fullscreenOffButton, true, _motion);
                    SetFullscreen(false);
                });

            WirePixelScale();

            if (resolutionButton != null)
                resolutionButton.onClick.AddListener(() =>
                {
                    RuntimeUiBuilder.ButtonFeedback(resolutionButton, true, _motion);
                    CycleResolution();
                });
            if (aimPointButton != null)
                aimPointButton.onClick.AddListener(() =>
                {
                    RuntimeUiBuilder.ButtonFeedback(aimPointButton, true, _motion);
                    SetAimMode(AimMode.Point);
                });
            if (aimDragButton != null)
                aimDragButton.onClick.AddListener(() =>
                {
                    RuntimeUiBuilder.ButtonFeedback(aimDragButton, true, _motion);
                    SetAimMode(AimMode.Drag);
                });
            if (resolutionKeepButton != null)
                resolutionKeepButton.onClick.AddListener(ConfirmResolution);
            if (resolutionRevertButton != null)
                resolutionRevertButton.onClick.AddListener(RevertResolution);
            if (quitConfirmOkButton != null)
                quitConfirmOkButton.onClick.AddListener(ConfirmQuit);
            if (quitConfirmCancelButton != null)
                quitConfirmCancelButton.onClick.AddListener(CancelQuit);
            if (quitConfirmCloseButton != null)
                quitConfirmCloseButton.onClick.AddListener(() => CancelQuit(quitConfirmCloseButton));

            if (settingsPanel != null)
                settingsPanel.SetActive(false);
            if (quitConfirmPanel != null)
                quitConfirmPanel.SetActive(false);

            if (versionText != null)
            {
                // 版本号单一真源链：BuildVersion.Current →（构建期）bundleVersion →（运行时）
                // Application.version。文案只出前缀，不写死数字。
                versionText.text = UiStrings.MainVersionPrefix + " " + Application.version;
            }

            // 管理循环接线（订阅结算事件 + 首次读进度）在组合根：
            // Core/GameEntryPoint → CampaignApi.Install()。这里只做一次"进菜单时从存档刷新进度"，
            // 因为本场景可能出现"打完一局回到菜单"的情形（无存档时静默返回 false）。
            CampaignApi.LoadProgress();
        }

        void OnDestroy()
        {
            if (battleButton != null)
                battleButton.onClick.RemoveListener(OnBattleClicked);
            if (crewButton != null)
                crewButton.onClick.RemoveListener(OnCrewClicked);
            if (settingsButton != null)
                settingsButton.onClick.RemoveListener(OpenSettings);
            if (debugScenesButton != null)
                debugScenesButton.onClick.RemoveListener(OpenDebugScenes);
            if (debugScenesCloseButton != null)
                debugScenesCloseButton.onClick.RemoveListener(CloseDebugScenes);
            if (debugScenesBackButton != null)
                debugScenesBackButton.onClick.RemoveListener(CloseDebugScenes);
            if (quitButton != null)
                quitButton.onClick.RemoveListener(OnQuitClicked);
            if (settingsBackButton != null)
                settingsBackButton.onClick.RemoveListener(CloseSettings);
            if (settingsCloseButton != null)
                settingsCloseButton.onClick.RemoveListener(CloseSettings);
            if (settingsRestoreButton != null)
                settingsRestoreButton.onClick.RemoveListener(RestoreDefaults);
            if (quitConfirmOkButton != null)
                quitConfirmOkButton.onClick.RemoveListener(ConfirmQuit);
            if (quitConfirmCancelButton != null)
                quitConfirmCancelButton.onClick.RemoveListener(CancelQuit);
            if (resolutionKeepButton != null)
                resolutionKeepButton.onClick.RemoveListener(ConfirmResolution);
            if (resolutionRevertButton != null)
                resolutionRevertButton.onClick.RemoveListener(RevertResolution);
            // 音量滑条/画质与全屏按钮的监听用 lambda 捕获，组件销毁时随之失效，无需手动退订。
        }

        // ------------------------------------------------------------------
        // 导航
        // ------------------------------------------------------------------

        /// <summary>
        /// 进入战斗：**必经选关面板**（主菜单只留一个进游戏入口，选关不可绕过）。
        /// </summary>
        void OnBattleClicked()
        {
            RuntimeUiBuilder.ButtonFeedback(battleButton, true, _motion);
            EventBus.Publish(SceneEvents.ChangeScene, SceneNames.LevelSelect);
        }

        void OnCrewClicked()
        {
            RuntimeUiBuilder.ButtonFeedback(crewButton, true, _motion);
            EventBus.Publish(SceneEvents.ChangeScene, SceneNames.CrewManagement);
        }

        /// <summary>清单行高：与选关列表同档紧凑行（正文档 12 + 上下各 2）。</summary>
        const float DebugSceneRowHeight = ScreenStackRules.ListRowHeight;

        /// <summary>清单分组标签行高（奇数，与设置页分组行同档）。</summary>
        const float DebugSceneGroupHeight = 13f;

        /// <summary>
        /// 弹出**场景清单窗**——关卡表全部关卡 + 包内登记的**全部非外壳场景**（含关卡里没有的调试场 / 美术试点），点行直接进。
        /// </summary>
        void OpenDebugScenes()
        {
            RuntimeUiBuilder.ButtonFeedback(debugScenesButton, true, _motion);
            if (debugScenesPanel == null)
                return;

            RebuildDebugSceneList();
            if (_modalStack != null)
                _modalStack.Push(debugScenesPanel);
            else
                RuntimeUiBuilder.OpenPanel(debugScenesPanel, _motion);
        }

        void CloseDebugScenes()
        {
            RuntimeUiBuilder.ButtonFeedback(debugScenesBackButton, true, _motion);
            RuntimeUiBuilder.ButtonFeedback(debugScenesCloseButton, true, _motion);

            if (_modalStack != null)
                _modalStack.Pop(debugScenesPanel);
            else
                RuntimeUiBuilder.ClosePanel(debugScenesPanel, _motion);
        }

        /// <summary>
        /// 重建清单（每次打开都重建）：关卡行来自关卡资产表，场景行来自播放器场景登记表（Build Settings）
        /// （<c>SceneUtility</c> 是唯一需要 Unity 运行时的部分）——新场景登记了就在表里，不用改这里。
        /// </summary>
        void RebuildDebugSceneList()
        {
            if (debugScenesList == null)
                return;

            TMP_FontAsset bodyFont = UiScreenBuilder.BodyFont;
            UiTextUtil.WarnIfMissing(bodyFont, "调试场景清单");
            RuntimeUiBuilder.ClearChildren(debugScenesList);

            List<DebugUi.DebugSceneCatalog.Entry> entries =
                DebugUi.DebugSceneCatalog.Build(LevelAssetLibrary.Levels, RegisteredScenePaths());

            int index = 0;
            DebugUi.DebugSceneCatalog.Kind? group = null;
            foreach (DebugUi.DebugSceneCatalog.Entry entry in entries)
            {
                if (group != entry.Kind)
                {
                    group = entry.Kind;
                    CreateDebugSceneGroupRow(index++, entry.Kind, bodyFont);
                }

                RectTransform row = RuntimeUiBuilder.CreateRow(debugScenesList, index++, DebugSceneRowHeight);
                Button rowButton = RuntimeUiBuilder.RowButton(row);
                TextMeshProUGUI label = RuntimeUiBuilder.CreateText("Label", row, entry.Label,
                    UiSkin.Font.Body, TextAlignmentOptions.Left,
                    RuntimeUiBuilder.ListItemTextColor(ListItemState.Normal), bodyFont);

                DebugUi.DebugSceneCatalog.Entry captured = entry;
                rowButton.onClick.AddListener(() => OnDebugSceneClicked(captured, rowButton));

                RuntimeUiBuilder.LayoutRowContent(row, label, DebugSceneRowHeight);
            }
        }

        /// <summary>分组标签行（关卡 / 场景）：蓝字提示，不接点击（不是列表项）。</summary>
        void CreateDebugSceneGroupRow(int index, DebugUi.DebugSceneCatalog.Kind kind, TMP_FontAsset bodyFont)
        {
            string text = kind == DebugUi.DebugSceneCatalog.Kind.Level
                ? UiStrings.DebugScenesGroupLevels
                : UiStrings.DebugScenesGroupScenes;
            TextMeshProUGUI label = RuntimeUiBuilder.CreateText("Group" + index, debugScenesList, text,
                UiSkin.Font.Body, TextAlignmentOptions.Left, PixelSkin.Theme.SeparatorLabel, bodyFont);
            label.margin = new Vector4(4f, 0f, 0f, 0f);   // 与行内文字左缩进同档（4 艺术像素）
            var element = label.gameObject.AddComponent<LayoutElement>();
            element.preferredHeight = DebugSceneGroupHeight;
            element.minHeight = DebugSceneGroupHeight;
        }

        /// <summary>点清单行：关卡 → 待战槽 + Battle；场景 → 直接切场景名（标准切场景通道）。</summary>
        void OnDebugSceneClicked(DebugUi.DebugSceneCatalog.Entry entry, Button action)
        {
            RuntimeUiBuilder.ButtonFeedback(action, true, _motion);

            if (entry.Kind == DebugUi.DebugSceneCatalog.Kind.Level)
            {
                if (!PendingLevel.SetPending(entry.LevelNumber))
                {
                    Log.Warn("[MainMenu] 调试清单关卡 " + entry.LevelNumber + " 取不到关卡资产，切场景请求已忽略");
                    return;
                }

                EventBus.Publish(SceneEvents.ChangeScene, SceneNames.Battle);
                return;
            }

            EventBus.Publish(SceneEvents.ChangeScene, entry.SceneName);
        }

        /// <summary>Build Settings 里登记的场景资产路径（播放器 = 包内场景；编辑器登记集 = 开发集，见 BuildScenes）。</summary>
        static List<string> RegisteredScenePaths()
        {
            int count = UnityEngine.SceneManagement.SceneManager.sceneCountInBuildSettings;
            var paths = new List<string>(count);
            for (int i = 0; i < count; i++)
            {
                string path = UnityEngine.SceneManagement.SceneUtility.GetScenePathByBuildIndex(i);
                if (!string.IsNullOrEmpty(path))
                    paths.Add(path);
            }

            return paths;
        }

        // ------------------------------------------------------------------
        // 设置（真接线）
        // ------------------------------------------------------------------

        void OpenSettings()
        {
            if (settingsPanel == null)
                return;

            RefreshSettingsControls();
            if (_modalStack != null)
                _modalStack.Push(settingsPanel, onClosed: SaveSettingsOnClose);
            else
                RuntimeUiBuilder.OpenPanel(settingsPanel, _motion);
        }

        void CloseSettings()
        {
            RuntimeUiBuilder.ButtonFeedback(settingsBackButton, true, _motion);
            RuntimeUiBuilder.ButtonFeedback(settingsCloseButton, true, _motion);

            if (_modalStack != null)
                _modalStack.Pop(settingsPanel);   // 出栈回调统一落盘
            else
            {
                SaveSettingsOnClose();
                RuntimeUiBuilder.ClosePanel(settingsPanel, _motion);
            }
        }

        /// <summary>关面板统一落盘：拖动滑条的过程不写盘，避免一次拖动几十次 IO。
        /// 按钮返回、窗控钮 ×、Esc 三条关闭路径共用（浮层栈的出栈回调）。</summary>
        void SaveSettingsOnClose()
        {
            bool saved = SaveSlot9.TryUpdate(SaveManager.Instance, "游戏设置", WriteMenuSettings);
            _settingsSaveFailed = !saved;
            if (saved)
            {
                _pixelScaleSavePending = false;
                AimSettings.Invalidate();
            }

            if (statusText != null)
                statusText.text = saved ? UiStrings.MainStatusSettingsSaved : UiStrings.MainStatusSettingsSaveFailed;
        }

        void WriteMenuSettings(SaveData data)
        {
            AudioService.WriteVolumesTo(data);
            if (VideoSettingsService.Instance != null)
                VideoSettingsService.Instance.WriteTo(data);
            AimSettingsStore.WriteTo(data, _pendingAimMode);
            if (_pixelScaleSavePending)
                PixelScaleStore.WriteTo(data, PixelScaleService.AppliedUnit);
        }

        void RestoreDefaults()
        {
            RuntimeUiBuilder.ButtonFeedback(settingsRestoreButton, true, _motion);
            VideoSettingsService video = VideoSettingsService.Instance;
            SettingsSnapshot previous = CaptureSettings();

            AudioService.SetVolume(AudioCategory.Master, AudioSettingsStore.DefaultMasterVolume);
            AudioService.SetVolume(AudioCategory.Sfx, AudioSettingsStore.DefaultSfxVolume);
            AudioService.SetVolume(AudioCategory.Music, AudioSettingsStore.DefaultMusicVolume);
            AudioService.SetVolume(AudioCategory.Ambient, AudioSettingsStore.DefaultAmbientVolume);

            ApplyPixelScale(PixelScaleStore.ScaleDefault);   // 回默认 2×：立即生效并落盘

            // 显示三项恢复默认同样可能黑屏：有变化时走与分辨率 / 全屏钮同一套倒计时确认。
            bool displayChanges = video != null
                && (video.Fullscreen != VideoSettingsStore.DefaultFullscreen
                    || video.QualityIndex != VideoSettingsStore.DefaultQuality
                    || video.ResolutionWidth > 0 || video.ResolutionHeight > 0);

            if (video != null)
            {
                video.SetFullscreen(VideoSettingsStore.DefaultFullscreen);
                video.SetQuality(VideoSettingsStore.DefaultQuality);
                video.SetResolution(0, 0);   // 跟随系统
            }
            RefreshSettingsControls();
            // Refresh 会从旧存档重读瞄准方式；恢复默认要把它覆盖回出厂值（关面板时统一落盘）。
            _pendingAimMode = AimSettingsStore.DefaultMode;
            RefreshAimChips();

            if (displayChanges)
                ShowResolutionConfirm(previous);
        }

        /// <summary>接线一条音量滑条：源口径整数 0..100，
        /// 回调里折回 0..1 归一音量喂 AudioService。ValueChanged 只在用户操作时发
        /// （程序设值走 <see cref="SetSliderNoNotify"/>）。</summary>
        void WireVolumeSlider(Stick.Controls.SketchSlider slider, AudioCategory category)
        {
            if (slider == null)
                return;

            slider.ValueChanged += value => AudioService.SetVolume(category, value / 100f);
        }

        void SetQuality(int qualityIndex)
        {
            if (VideoSettingsService.Instance != null)
                VideoSettingsService.Instance.SetQuality(qualityIndex);
            RefreshVideoChips();
        }

        /// <summary>全屏钮：与分辨率切换同一套倒计时确认——全屏切换同样可能黑屏，真变了才弹。</summary>
        void SetFullscreen(bool fullscreen)
        {
            VideoSettingsService video = VideoSettingsService.Instance;
            bool changes = video != null && video.Fullscreen != fullscreen;
            SettingsSnapshot previous = CaptureSettings();

            if (video != null)
                video.SetFullscreen(fullscreen);
            RefreshVideoChips();

            if (changes)
                ShowResolutionConfirm(previous);
        }

        void SetAimMode(AimMode mode)
        {
            _pendingAimMode = mode;
            RefreshAimChips();
        }

        void RefreshAimChips()
        {
            SetChipSelected(aimPointButton, _pendingAimMode == AimMode.Point);
            SetChipSelected(aimDragButton, _pendingAimMode == AimMode.Drag);
        }

        /// <summary>当前分辨率候选（跟随系统 + 按宽高去重的可用清单，编辑器下通常只有当前档）。</summary>
        static List<(int Width, int Height)> ResolutionChoices()
        {
            var choices = new List<(int Width, int Height)> { (0, 0) };   // 0 = 跟随系统
            foreach (Resolution r in Screen.resolutions)
            {
                var size = (r.width, r.height);
                if (!choices.Contains(size))
                    choices.Add(size);
            }
            return choices;
        }

        (int Width, int Height) _currentResolutionChoice;

        /// <summary>循环切换分辨率：跟随系统 → 候选 1 → … → 候选 N → 回到跟随系统。</summary>
        void CycleResolution()
        {
            var choices = ResolutionChoices();
            int index = choices.IndexOf(_currentResolutionChoice);
            (int Width, int Height) previous = _currentResolutionChoice;
            SettingsSnapshot snapshot = CaptureSettings();
            _currentResolutionChoice = choices[(index + 1) % choices.Count];

            if (_currentResolutionChoice.Width == previous.Width
                && _currentResolutionChoice.Height == previous.Height)
            {
                RefreshVideoChips();
                return;   // 只有一档（编辑器常见）：没有变化就不弹确认
            }

            if (VideoSettingsService.Instance != null)
                VideoSettingsService.Instance.SetResolution(
                    _currentResolutionChoice.Width, _currentResolutionChoice.Height);

            RefreshVideoChips();
            ShowResolutionConfirm(snapshot);
        }

        /// <summary>取当前设置快照：显示三项以服务真值为准（服务缺席时分辨率取本地记录、其余取出厂值）。</summary>
        SettingsSnapshot CaptureSettings()
        {
            VideoSettingsService video = VideoSettingsService.Instance;
            return new SettingsSnapshot
            {
                Width = video != null ? video.ResolutionWidth : _currentResolutionChoice.Width,
                Height = video != null ? video.ResolutionHeight : _currentResolutionChoice.Height,
                Fullscreen = video != null ? video.Fullscreen : VideoSettingsStore.DefaultFullscreen,
                Quality = video != null ? video.QualityIndex : VideoSettingsStore.DefaultQuality,
                PixelScale = PixelScaleService.AppliedUnit,
                Master = GetVolumeOr(AudioCategory.Master),
                Sfx = GetVolumeOr(AudioCategory.Sfx),
                Music = GetVolumeOr(AudioCategory.Music),
                Ambient = GetVolumeOr(AudioCategory.Ambient),
                Aim = _pendingAimMode,
            };
        }

        /// <summary>显示设置变更后弹倒计时确认（分辨率 / 全屏 / 恢复默认共用）：
        /// 15 秒内不保留就自动还原到 <paramref name="previous"/>（防黑屏/超采样锁死）。</summary>
        void ShowResolutionConfirm(SettingsSnapshot previous)
        {
            _settingsPrevious = previous;
            if (resolutionCountdownFill != null)
                resolutionCountdownFill.rectTransform.sizeDelta = new Vector2(ResolutionTrackWidth, 0f);

            if (_modalStack != null)
                _modalStack.Push(resolutionConfirmPanel, onEsc: RevertResolution);
            else if (resolutionConfirmPanel != null)
                resolutionConfirmPanel.SetActive(true);

            // 默认焦点给「保留」：回车即确认；Tab 可在两钮间切换。
            if (EventSystem.current != null && resolutionKeepButton != null)
                EventSystem.current.SetSelectedGameObject(resolutionKeepButton.gameObject);

            StopResolutionCountdown();
            _resolutionCountdown = StartCoroutine(ResolutionCountdownRoutine());
        }

        IEnumerator ResolutionCountdownRoutine()
        {
            float remaining = ResolutionConfirmSeconds;
            while (remaining > 0f)
            {
                remaining -= Time.unscaledDeltaTime;
                if (resolutionCountdownFill != null)
                {
                    float t = Mathf.Clamp01(remaining / ResolutionConfirmSeconds);
                    resolutionCountdownFill.rectTransform.sizeDelta =
                        new Vector2(Mathf.Round(ResolutionTrackWidth * t), 0f);
                }
                yield return null;
            }

            _resolutionCountdown = null;
            RevertResolution();
        }

        void StopResolutionCountdown()
        {
            if (_resolutionCountdown == null)
                return;
            StopCoroutine(_resolutionCountdown);
            _resolutionCountdown = null;
        }

        /// <summary>保留新设置（▶）：关确认框，落盘仍走设置面板关闭时的统一保存。</summary>
        void ConfirmResolution()
        {
            RuntimeUiBuilder.ButtonFeedback(resolutionKeepButton, true, _motion);
            StopResolutionCountdown();
            if (_modalStack != null)
                _modalStack.Pop(resolutionConfirmPanel);
            else if (resolutionConfirmPanel != null)
                resolutionConfirmPanel.SetActive(false);
        }

        /// <summary>还原到变更前（■ / Esc / 倒计时走完）：写回快照里的全部设置并刷新读数。</summary>
        void RevertResolution()
        {
            RuntimeUiBuilder.ButtonFeedback(resolutionRevertButton, true, _motion);
            StopResolutionCountdown();

            SettingsSnapshot previous = _settingsPrevious;
            AudioService.SetVolume(AudioCategory.Master, previous.Master);
            AudioService.SetVolume(AudioCategory.Sfx, previous.Sfx);
            AudioService.SetVolume(AudioCategory.Music, previous.Music);
            AudioService.SetVolume(AudioCategory.Ambient, previous.Ambient);
            _pendingAimMode = previous.Aim;
            ApplyPixelScale(previous.PixelScale);   // 像素比例立即生效并落盘，还原同理

            VideoSettingsService video = VideoSettingsService.Instance;
            if (video != null)
            {
                // 分辨率最后写：它带着最终的全屏态一并下发给引擎。
                video.SetFullscreen(previous.Fullscreen);
                video.SetQuality(previous.Quality);
                video.SetResolution(previous.Width, previous.Height);
            }
            _currentResolutionChoice = (previous.Width, previous.Height);

            if (_modalStack != null)
                _modalStack.Pop(resolutionConfirmPanel);
            else if (resolutionConfirmPanel != null)
                resolutionConfirmPanel.SetActive(false);

            RefreshVolumeSliders();
            RefreshAimChips();
            RefreshVideoChips();
            RefreshPixelScaleChips();
        }

        /// <summary>打开面板时把控件对齐到真实状态（音量 ← AudioService，画质/全屏 ← VideoSettingsService）。</summary>
        void RefreshSettingsControls()
        {
            RefreshVolumeSliders();

            RefreshVideoChips();

            if (!_settingsSaveFailed)
                _pendingAimMode = AimSettingsStore.TryLoad(out AimMode loaded)
                    ? loaded
                    : AimSettingsStore.DefaultMode;
            RefreshAimChips();
            RefreshPixelScaleChips();
        }

        /// <summary>音量四条滑条对齐到 AudioService 的当前值（服务缺席时取出厂值）。</summary>
        void RefreshVolumeSliders()
        {
            SetSliderNoNotify(masterVolumeSlider, GetVolumeOr(AudioCategory.Master));
            SetSliderNoNotify(sfxVolumeSlider, GetVolumeOr(AudioCategory.Sfx));
            SetSliderNoNotify(musicVolumeSlider, GetVolumeOr(AudioCategory.Music));
            SetSliderNoNotify(ambientVolumeSlider, GetVolumeOr(AudioCategory.Ambient));
        }

        static float GetVolumeOr(AudioCategory category)
        {
            if (AudioService.IsAvailable)
                return AudioService.GetVolume(category);

            return category switch
            {
                AudioCategory.Master => AudioSettingsStore.DefaultMasterVolume,
                AudioCategory.Sfx => AudioSettingsStore.DefaultSfxVolume,
                AudioCategory.Music => AudioSettingsStore.DefaultMusicVolume,
                _ => AudioSettingsStore.DefaultAmbientVolume,
            };
        }

        void RefreshVideoChips()
        {
            int quality = VideoSettingsService.Instance != null
                ? VideoSettingsService.Instance.QualityIndex
                : VideoSettingsStore.DefaultQuality;
            bool fullscreen = VideoSettingsService.Instance != null
                ? VideoSettingsService.Instance.Fullscreen
                : VideoSettingsStore.DefaultFullscreen;

            SetChipSelected(qualityHighButton, quality == VideoSettingsStore.QualityHigh);
            SetChipSelected(qualitySmoothButton, quality == VideoSettingsStore.QualitySmooth);
            SetChipSelected(fullscreenOnButton, fullscreen);
            SetChipSelected(fullscreenOffButton, !fullscreen);

            // 分辨率循环钮：标签 = 当前选择（锁定值优先取服务真值，未走服务的刷新路径回落本地记录）。
            int width = VideoSettingsService.Instance != null
                ? VideoSettingsService.Instance.ResolutionWidth : _currentResolutionChoice.Width;
            int height = VideoSettingsService.Instance != null
                ? VideoSettingsService.Instance.ResolutionHeight : _currentResolutionChoice.Height;
            if (VideoSettingsService.Instance != null)
                _currentResolutionChoice = (width, height);
            if (resolutionButton != null && resolutionButton is Stick.Controls.SketchButton sketch
                && sketch.Label != null)
            {
                sketch.Label.text = width > 0 && height > 0
                    ? $"{width}×{height}"
                    : UiStrings.SettingsOptionResolutionFollow;
            }
        }

        /// <summary>编程改值走静默通道：SketchSlider 的 Value01 setter 内部是源 setValue
        /// 语义（不发 Change 信号），不会把「刷新」误当成一次用户输入。</summary>
        static void SetSliderNoNotify(Stick.Controls.SketchSlider slider, float value)
        {
            if (slider == null)
                return;

            slider.Value01 = Mathf.Clamp01(value);
        }

        /// <summary>
        /// 选项块选中态。**theme buttonset_item**（<see cref="Stick.Controls.SketchButtonSet"/>）：当前值换 hot 件——
        /// 更亮面 + 底边下沉的**无彩色**件（theme <c>state="selected"</c> 的映射，语义见控件类注释）。
        /// 画质/窗口模式两组选项一律出 SketchButtonSet
        /// （MenuUiBuilder.BuildSettingsRow），不走 tone Plate 选项钮。
        /// </summary>
        static void SetChipSelected(Button chip, bool selected)
        {
            if (chip == null)
                return;

            if (chip is Stick.Controls.SketchButtonSet set)
                set.Active = selected;   // theme buttonset_item：当前值换 hot 件（无彩色）
        }

        // ------------------------------------------------------------------
        // 退出（确认框）
        // ------------------------------------------------------------------

        void OnQuitClicked()
        {
            if (quitConfirmPanel != null)
            {
                if (settingsPanel != null)
                {
                    if (_modalStack != null)
                        _modalStack.Pop(settingsPanel);     // 出栈即落盘
                    else
                        RuntimeUiBuilder.ClosePanel(settingsPanel, _motion);
                }
                if (_modalStack != null)
                    _modalStack.Push(quitConfirmPanel);
                else
                    RuntimeUiBuilder.OpenPanel(quitConfirmPanel, _motion);
                return;
            }

            // 没装配确认框时直接退出（构建后正常退出；编辑器里 Unity 会忽略）。
            // 刻意不引用 UnityEditor 命名空间：本文件在运行时程序集里。
            Application.Quit();
        }

        void ConfirmQuit()
        {
            RuntimeUiBuilder.ButtonFeedback(quitConfirmOkButton, true, _motion);
            Application.Quit();
        }

        void CancelQuit() => CancelQuit(quitConfirmCancelButton);

        /// <param name="source">被点的钮（「取消」或标题带 ×），按压回弹落在它身上。</param>
        void CancelQuit(Button source)
        {
            RuntimeUiBuilder.ButtonFeedback(source, true, _motion);
            if (_modalStack != null)
                _modalStack.Pop(quitConfirmPanel);
            else
                RuntimeUiBuilder.ClosePanel(quitConfirmPanel, _motion);
        }
    }
}
