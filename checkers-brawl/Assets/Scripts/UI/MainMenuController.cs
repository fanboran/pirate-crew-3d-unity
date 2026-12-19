using System.Collections;
using System.Collections.Generic;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Levels;
using CheckersBrawl.Campaign;
using CheckersBrawl.Core;
using CheckersBrawl.Audio;
using CheckersBrawl.Data;
using CheckersBrawl.Settings;
using CheckersBrawl.Roguelike;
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
    ///     3× / 4× 先警告、应用后套倒计时还原（见 SettingsWindowController.PixelScale.cs）。
    ///   - 退出游戏：先弹确认框（破坏性操作），确认后退出；编辑器下 Application.Quit 不生效属预期。
    ///   - 承担管理循环的**接线点**：订阅结算事件 + 读取存档进度。
    /// </summary>
    public sealed partial class MainMenuController : SettingsWindowController
    {
        /// <summary>EventBus 切场景频道（<see cref="SceneEvents.ChangeScene"/>；payload 为 string 场景名，与 SceneLoader 约定一致）。</summary>

        [SerializeField] Button battleButton;
        [SerializeField] Button crewButton;
        [SerializeField] Button settingsButton;
        [SerializeField] Button quitButton;
        [SerializeField] TextMeshProUGUI titleText;
        [SerializeField] TextMeshProUGUI versionText;

        [Header("退出确认")]
        [SerializeField] GameObject quitConfirmPanel;
        [SerializeField] Button quitConfirmOkButton;
        [SerializeField] Button quitConfirmCancelButton;
        [Tooltip("标题带右上 ×：与「取消」同一套关闭。构建期挂在 × 上的监听不进序列化，必须在这里接。")]
        [SerializeField] Button quitConfirmCloseButton;

        // 调试入口的按钮与清单窗都由 Awake 运行时创建，不进 Prefab。
        Button debugScenesButton;
        GameObject debugScenesPanel;
        Button debugScenesCloseButton;
        Button debugScenesBackButton;
        Transform debugScenesList;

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
            BindSettings(refs);
            quitConfirmPanel = refs.QuitConfirmPanel;
            quitConfirmOkButton = refs.QuitConfirmOkButton;
            quitConfirmCancelButton = refs.QuitConfirmCancelButton;
            quitConfirmCloseButton = refs.QuitConfirmCloseButton;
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

            WireSettings();
            UiIcons.ApplyButtonIcon(quitConfirmOkButton, "cmd_confirm", 12);
            UiIcons.ApplyButtonIcon(quitConfirmCancelButton, "cmd_cancel", 12);
            UiIcons.ApplyButtonIcon(debugScenesBackButton, "ui_back", 12);
            if (quitConfirmOkButton != null)
                quitConfirmOkButton.onClick.AddListener(ConfirmQuit);
            if (quitConfirmCancelButton != null)
                quitConfirmCancelButton.onClick.AddListener(CancelQuit);
            if (quitConfirmCloseButton != null)
                quitConfirmCloseButton.onClick.AddListener(() => CancelQuit(quitConfirmCloseButton));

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
            UnwireSettings();
            if (quitConfirmOkButton != null)
                quitConfirmOkButton.onClick.RemoveListener(ConfirmQuit);
            if (quitConfirmCancelButton != null)
                quitConfirmCancelButton.onClick.RemoveListener(CancelQuit);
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
                UiIcons.AttachRowIcon(row, entry.Kind == DebugUi.DebugSceneCatalog.Kind.Level
                    ? "ui_free_battle" : "ui_scene", 12);
            }
        }

        /// <summary>分组标签行（关卡 / 场景）：图标 + 蓝字提示，不接点击（不是列表项）。</summary>
        void CreateDebugSceneGroupRow(int index, DebugUi.DebugSceneCatalog.Kind kind, TMP_FontAsset bodyFont)
        {
            string text = kind == DebugUi.DebugSceneCatalog.Kind.Level
                ? UiStrings.DebugScenesGroupLevels
                : UiStrings.DebugScenesGroupScenes;
            RectTransform row = RuntimeUiBuilder.CreateRect("Group" + index, debugScenesList);
            var element = row.gameObject.AddComponent<LayoutElement>();
            element.preferredHeight = DebugSceneGroupHeight;
            element.minHeight = DebugSceneGroupHeight;
            UiIcons.PlaceFixedLeftIcon(row, "Icon",
                kind == DebugUi.DebugSceneCatalog.Kind.Level ? "ui_battle" : "ui_scene", 4f, 12);
            TextMeshProUGUI label = RuntimeUiBuilder.CreateText("Label", row, text,
                UiSkin.Font.Body, TextAlignmentOptions.Left, PixelSkin.Theme.SeparatorLabel, bodyFont);
            UiKit.SetAnchored(label.rectTransform, new Vector2(0f, 0.5f),
                new Vector2(200f, DebugSceneGroupHeight), new Vector2(20f, 0f));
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
        // 退出（确认框）
        // ------------------------------------------------------------------

        void OnQuitClicked()
        {
            if (quitConfirmPanel != null)
            {
                // 只在真正打开时读取现况。旧烘焙和运行时菜单都有 Flow/Message；
                // 不为判断退出提示而用懒加载的 Run 创建一局。
                var prompt = quitConfirmPanel.GetComponentsInChildren<TMP_Text>(true);
                foreach (var text in prompt)
                {
                    if (text.name != "Message") continue;
                    text.text = RoguelikeRunApi.HasUnsavedUnlocks ? UiStrings.MainQuitUnsaved
                        : RoguelikeRunApi.HasPlayerRun && !RoguelikeRunApi.Run.RunComplete
                            ? UiStrings.MainQuitRun : UiStrings.MainQuitConfirm;
                    break;
                }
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
