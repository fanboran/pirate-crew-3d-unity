using CheckersBrawl.Campaign;
using CheckersBrawl.Settings;
using CheckersBrawl.UI.Controls;
using CheckersBrawl.UI.Stick.Controls;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using CheckersBrawl.UI.Skin;

namespace CheckersBrawl.UI
{
    /// <summary>
    /// 三张菜单/管理屏的 UI 构建器（MainMenu / CrewManagement / LevelSelect）——
    /// **唯一真相源**：烘焙期（SceneSetup / ManagementSceneSetup 经 MenuScreenPrefab）用本类
    /// 建树、接线、烘成 <c>Assets/Prefabs/UI/*Screen.prefab</c>，场景只留实例，打开即见。
    ///
    /// 【为什么烘焙】构建搬进运行时会让编辑态 Scene/Game 全空——WYSIWYG 断裂，
    /// 看一眼 UI 都得进 Play。烘焙与 Battle HUD（BattleHudBuilder）同构：代码即真相，
    /// prefab 是派生产物，改 UI 重跑生成器即重烘。
    ///
    /// 【纪律与出处】全部几何/皮/字号来自 theme 直切件链（UiKit/PixelSkin/AseLayout/UiSkin），
    /// 与 theme 声明逐值一致；注释里的像素纪律与实拍依据保留。
    /// 整屏的纵向落位归纵排栈表（<see cref="ScreenStacks"/>）：块名、尺寸、间距只在表里写一遍，
    /// 这里建节点，<see cref="ScreenStackLayout"/> 摆位——画布矮于设计高时同一张表管重排。
    ///
    /// 【接线契约】构建器只建控件不碰真实服务；返回 refs 结构由烘焙器经控制器
    /// <c>Bind</c> 序列化回写（原 [SerializeField] 字段名零改动）。
    /// </summary>
    public static class UiScreenBuilder
    {
        static readonly Vector2 CenterAnchor = new Vector2(0.5f, 0.5f);
        static readonly Vector2 TopCenterAnchor = new Vector2(0.5f, 1f);
        static readonly Vector2 BottomCenterAnchor = new Vector2(0.5f, 0f);

        // ------------------------------------------------------------------
        // 字体（运行时入口；与编辑器 MenuUiBuilder 的资产同源，Resources 副本）
        // ------------------------------------------------------------------

        /// <summary>标题档（正格点黑16）。字号由各 CreateText 的档位 + ResolvePixelFont 纠偏，
        /// 传入字体只是兜底——像素纪律在 <see cref="CreateTextExact"/> 单点执行。</summary>
        public static TMP_FontAsset TitleFont =>
            _title != null ? _title : (_title = Resources.Load<TMP_FontAsset>("Fonts/ZhengGeDianHei16"));
        static TMP_FontAsset _title;

        public static TMP_FontAsset BodyFont =>
            _body != null ? _body : (_body = Resources.Load<TMP_FontAsset>("Fonts/FusionPixel12"));
        static TMP_FontAsset _body;

        public static TMP_FontAsset SecondaryFont =>
            _secondary != null ? _secondary : (_secondary = Resources.Load<TMP_FontAsset>("Fonts/FusionPixel10"));
        static TMP_FontAsset _secondary;

        // ------------------------------------------------------------------
        // 文本 / 按钮工厂（MenuUiBuilder 同名方法的运行时版，像素口径逐行一致）
        // ------------------------------------------------------------------

        /// <summary>建 TMP 文本：字号档 + ResolvePixelFont 单点纠偏 + 图集 Point + PixelSnapText
        /// 顶点取整（半格糊字缺口的三件套，见 MenuUiBuilder.CreateTextExact 注释）。</summary>
        public static TextMeshProUGUI CreateTextExact(string name, Transform parent, string content, int fontSize,
            TextAlignmentOptions alignment, Color color, TMP_FontAsset font, bool raycast = false)
        {
            RectTransform rect = RuntimeUiBuilder.CreateRect(name, parent);
            var text = rect.gameObject.AddComponent<TextMeshProUGUI>();
            text.text = content;
            TMP_FontAsset resolved = UiKit.ResolvePixelFont(fontSize, font);
            if (resolved != null)
            {
                text.font = resolved;
                PixelAtlasPointFilter.Ensure(resolved);
            }
            text.fontSize = fontSize;
            text.alignment = alignment;
            text.color = color;
            text.enableWordWrapping = true;
            text.overflowMode = TextOverflowModes.Overflow;
            text.raycastTarget = raycast;
            text.gameObject.AddComponent<PixelSnapText>();   // 顶点像素对齐（治半格糊字）
            return text;
        }

        /// <summary>令牌按钮尺寸（宽 = 标签宽 + 8 设计格，高 24 设计格；= UiSkin.Px.ButtonWidth）。</summary>
        public static Vector2 ButtonSize(string label)
        {
            return new Vector2(UiSkin.Px.ButtonWidth(label), UiSkin.Px.Button);
        }

        /// <summary>SketchButton（theme button 四态皮 + 双层禁用字）；fontSize 0 = 控件默认正文档。</summary>
        public static SketchButton CreateSketchButton(string name, Transform parent, string label,
            Vector2 anchor, Vector2 anchoredPosition, Vector2 size, TMP_FontAsset font, int fontSize = 0)
        {
            return SketchButton.Create(parent, name, anchor, new Vector2(0.5f, 0.5f),
                anchoredPosition, size, font, label, fontSize);
        }

        /// <summary>全屏底板：theme 桌面色不透明层，不拦截点击（相机清屏色同源，UI 层统一换皮）。</summary>
        public static void CreateBackdrop(Transform parent)
        {
            RectTransform rect = RuntimeUiBuilder.CreateRect("WindowBackdrop", parent);
            RuntimeUiBuilder.Stretch(rect);

            var image = rect.gameObject.AddComponent<Image>();
            Color bg = PixelSkin.Theme.Face;   // theme window_face #2C2C30
            bg.a = 1f;
            image.color = bg;
            image.raycastTarget = false;
        }

        /// <summary>模态压暗遮罩：黑 60%，拦截点击承载模态语义。</summary>
        public static void CreateDimOverlay(Transform parent)
        {
            RectTransform rect = RuntimeUiBuilder.CreateRect("DimOverlay", parent);
            RuntimeUiBuilder.Stretch(rect);

            var image = rect.gameObject.AddComponent<Image>();
            image.color = new Color(0f, 0f, 0f, 0.6f);
            image.raycastTarget = true;
        }

        // ------------------------------------------------------------------
        // 主菜单
        // ------------------------------------------------------------------

        /// <summary>主菜单构建产物（MainMenuController.Bind 的入参；字段名 = 原 SerializeField 名）。</summary>
        public sealed class MainMenuRefs
        {
            public TextMeshProUGUI TitleText;
            public SketchButton BattleButton;
            public SketchButton CrewButton;
            public SketchButton SettingsButton;
            public SketchButton QuitButton;
            public TextMeshProUGUI StatusText;
            public TextMeshProUGUI VersionText;
            public GameObject SettingsPanel;
            public Button SettingsBackButton;
            public Button SettingsCloseButton;
            public Button SettingsRestoreButton;
            /// <summary>四条音量滑条（整数 0..100 取值）。</summary>
            public SketchSlider MasterSlider;
            public SketchSlider SfxSlider;
            public SketchSlider MusicSlider;
            public SketchSlider AmbientSlider;
            public Button QualityHighButton;
            public Button QualitySmoothButton;
            public Button FullscreenOnButton;
            public Button FullscreenOffButton;
            public Button ResolutionButton;
            public Button AimPointButton;
            public Button AimDragButton;

            // 像素比例：三档选项块 + 切 3× / 4× 前的可读性警告（确定 / 取消）
            // + 应用后的倒计时还原（图标钮：▶ 保留 / ■ 还原）。设置卡引用给控制器做「比画布高时上顶」。
            public Button PixelScale2Button;
            public Button PixelScale3Button;
            public Button PixelScale4Button;
            public RectTransform SettingsCard;
            public GameObject PixelScaleWarningPanel;
            public Button PixelScaleWarningOkButton;
            public Button PixelScaleWarningCancelButton;
            public Button PixelScaleWarningCloseButton;
            public GameObject PixelScaleConfirmPanel;
            public Button PixelScaleKeepButton;
            public Button PixelScaleRevertButton;
            public Image PixelScaleCountdownFill;
            public GameObject QuitConfirmPanel;
            public Button QuitConfirmOkButton;
            public Button QuitConfirmCancelButton;
            /// <summary>标题带 ×：与「取消」同一套关闭（控制器接线——构建期的监听不进序列化）。</summary>
            public Button QuitConfirmCloseButton;

            // 分辨率切换确认（倒计时还原；图标钮：▶ 保留 / ■ 还原）。
            public GameObject ResolutionConfirmPanel;
            public Button ResolutionKeepButton;
            public Button ResolutionRevertButton;
            public Image ResolutionCountdownFill;

            // 调试场景清单窗的引用不在这里：它不在烘焙产物里，由 MainMenuController 运行时
            // 用 BuildDebugEntry 建。
        }

        /// <summary>主菜单烘焙产物里的按钮数（「调试场景」钮由运行时追加，不在烘焙产物里）。</summary>
        public const int MainMenuReleaseButtonCount = 4;

        /// <summary>主菜单按钮列按钮间距（theme button 下切片 6 + 按钮上切片 4）。</summary>
        public const float MainMenuButtonGap = 10f;

        /// <summary>确认弹窗卡宽（退出确认、像素比例警告共用）；卡高随内容走。</summary>
        public const float ConfirmCardWidth = 160f;

        /// <summary>确认弹窗卡高的上限：窗体内容顶 + 流（内边距 2×2 + 正文 + 缝 3 + 按钮行 24）+ 窗体下边。
        /// 按钮行按全高 24 计是上限——「矮画布下装得下」按它验才稳妥。</summary>
        public static float ConfirmCardHeightUpperBound(int messageLines)
        {
            return ScreenStackRules.TitledCardHeight(4f + (messageLines > 1 ? 32f : 20f) + 3f + UiSkin.Px.Button);
        }

        /// <summary>倒计时确认卡（分辨率 / 像素比例还原）尺寸，取偶。</summary>
        public static readonly Vector2 CountdownCardSize = new Vector2(140f, 56f);

        /// <summary>选关结算弹窗卡尺寸。</summary>
        public static readonly Vector2 SettlementCardSize = new Vector2(300f, 245f);

        /// <summary>
        /// 建主菜单（窗体化：window_with_title 装标题带 + 按钮列）。几何口径见各段注释
        /// （移植自 SceneSetup.BuildMainMenuScene）。
        /// </summary>
        public static MainMenuRefs BuildMainMenu(Transform canvas)
        {
            TMP_FontAsset hand = TitleFont;

            CreateBackdrop(canvas);

            // 主菜单**窗体化**：window_with_title 容器
            // 装标题带 + 按钮列。几何（设计格）：标题带 15 原生，带下内容顶随标题字高动态
            // （EnsureWindow 量行高：12 号 → 23）；按钮高 24（参考库 OK 钮）；相邻钮间距 =
            // 上钮下切片 6 + 下钮上切片 4 = 10；下 border 6。
            RectTransform menuWindow = RuntimeUiBuilder.CreateRect("MenuWindow", canvas);
            UiKit.EnsureWindow(menuWindow, PixelTone.Frame, UiStrings.MainTitle,
                hand, UiSkin.Font.Body, helpButton: false, closeButton: false);
            var refs = new MainMenuRefs
            {
                TitleText = UiKit.TitleLabelOf(menuWindow),
            };
            SizeMainMenuWindow(menuWindow, MainMenuReleaseButtonCount);

            var menuColumn = menuWindow.gameObject.GetComponent<VerticalLayoutGroup>();
            if (menuColumn == null)
                menuColumn = menuWindow.gameObject.AddComponent<VerticalLayoutGroup>();
            menuColumn.padding = new RectOffset(
                (int)AseLayout.Px(AseLayout.WindowBorder), (int)AseLayout.Px(AseLayout.WindowBorder),
                (int)AseLayout.Px(UiKit.WindowContentTopOf(menuWindow)), (int)AseLayout.Px(AseLayout.WindowBorder));
            menuColumn.spacing = AseLayout.Px(MainMenuButtonGap);   // 按钮下切片 6 + 按钮上切片 4
            menuColumn.childControlWidth = false;
            menuColumn.childControlHeight = false;
            menuColumn.childForceExpandWidth = false;
            menuColumn.childForceExpandHeight = false;
            menuColumn.childAlignment = TextAnchor.UpperCenter;

            refs.BattleButton = CreateMenuButton(menuWindow, "BattleButton", UiStrings.MainBattle, hand);
            refs.CrewButton = CreateMenuButton(menuWindow, "CrewButton", UiStrings.MainCrew, hand);
            refs.SettingsButton = CreateMenuButton(menuWindow, "SettingsButton", UiStrings.MainSettings, hand);
            refs.QuitButton = CreateMenuButton(menuWindow, "QuitButton", UiStrings.MainQuit, hand);

            // 左下：版本号 + 存档状态（安全边距 12；角标 Tiny 8 原生档 + 亮字 32%/55% 两档）。
            refs.VersionText = CreateTextExact("VersionText", canvas,
                UiStrings.MainVersionPrefix + " " + Application.version, UiSkin.Font.Tiny,
                TextAlignmentOptions.BottomLeft, new Color(0.93f, 0.94f, 0.96f, 0.32f), hand);
            RuntimeUiBuilder.SetAnchored(refs.VersionText.rectTransform,
                new Vector2(0f, 0f), new Vector2(133f, 12f), new Vector2(12f, 12f));

            refs.StatusText = CreateTextExact("StatusText", canvas, string.Empty,
                UiSkin.Font.Tiny, TextAlignmentOptions.BottomLeft,
                new Color(0.93f, 0.94f, 0.96f, 0.55f), hand);
            RuntimeUiBuilder.SetAnchored(refs.StatusText.rectTransform,
                new Vector2(0f, 0f), new Vector2(167f, 12f), new Vector2(12f, 12f + 13f));

            BuildSettingsWindows(canvas, refs);
            // 退出确认框（默认隐藏；theme window 直切件底板）。
            ConfirmDialogResult quitConfirm = BuildConfirmDialog(canvas, UiStrings.MainQuitConfirm);
            refs.QuitConfirmPanel = quitConfirm.Root;
            refs.QuitConfirmOkButton = quitConfirm.OkButton;
            refs.QuitConfirmCancelButton = quitConfirm.CancelButton;
            refs.QuitConfirmCloseButton = quitConfirm.CloseButton;

            return refs;
        }

        internal static void BuildSettingsWindows(Transform canvas, MainMenuRefs refs)
        {
            // 设置界面（真接线：音量滑条 ×4 / 画质档 / 窗口模式 / 像素比例 / 分辨率 / 瞄准方式；默认隐藏）。
            SettingsPanelResult settings = BuildSettingsPanel(canvas);
            refs.SettingsPanel = settings.Root;
            refs.SettingsBackButton = settings.BackButton;
            refs.SettingsCloseButton = settings.CloseButton;
            refs.SettingsRestoreButton = settings.RestoreButton;
            refs.MasterSlider = settings.MasterSlider;
            refs.SfxSlider = settings.SfxSlider;
            refs.MusicSlider = settings.MusicSlider;
            refs.AmbientSlider = settings.AmbientSlider;
            refs.QualityHighButton = settings.QualityHighButton;
            refs.QualitySmoothButton = settings.QualitySmoothButton;
            refs.FullscreenOnButton = settings.FullscreenOnButton;
            refs.FullscreenOffButton = settings.FullscreenOffButton;
            refs.ResolutionButton = settings.ResolutionButton;
            refs.AimPointButton = settings.AimPointButton;
            refs.AimDragButton = settings.AimDragButton;
            refs.PixelScale2Button = settings.PixelScale2Button;
            refs.PixelScale3Button = settings.PixelScale3Button;
            refs.PixelScale4Button = settings.PixelScale4Button;
            refs.SettingsCard = settings.SettingsCard;

            // 分辨率切换确认（默认隐藏；倒计时条 + ▶/■ 图标钮，不写字）。
            ResolutionConfirmResult resolutionConfirm = BuildResolutionConfirm(canvas);
            refs.ResolutionConfirmPanel = resolutionConfirm.Root;
            refs.ResolutionKeepButton = resolutionConfirm.KeepButton;
            refs.ResolutionRevertButton = resolutionConfirm.RevertButton;
            refs.ResolutionCountdownFill = resolutionConfirm.CountdownFill;

            // 像素比例：切 3× / 4× 前的可读性警告（默认隐藏；确认框与退出确认同款，正文两行）
            // + 应用后的倒计时还原（默认隐藏；与分辨率确认同款卡）。
            ConfirmDialogResult pixelScaleWarning = BuildConfirmDialog(canvas, UiStrings.MainPixelScaleWarning,
                name: "PixelScaleWarning", messageLines: 2);
            refs.PixelScaleWarningPanel = pixelScaleWarning.Root;
            refs.PixelScaleWarningOkButton = pixelScaleWarning.OkButton;
            refs.PixelScaleWarningCancelButton = pixelScaleWarning.CancelButton;
            refs.PixelScaleWarningCloseButton = pixelScaleWarning.CloseButton;
            ResolutionConfirmResult pixelScaleConfirm = BuildResolutionConfirm(canvas,
                "PixelScaleConfirm", "PixelScale");
            refs.PixelScaleConfirmPanel = pixelScaleConfirm.Root;
            refs.PixelScaleKeepButton = pixelScaleConfirm.KeepButton;
            refs.PixelScaleRevertButton = pixelScaleConfirm.RevertButton;
            refs.PixelScaleCountdownFill = pixelScaleConfirm.CountdownFill;
        }

        /// <summary>按按钮数定主菜单窗高（<see cref="ScreenStackRules.MainMenuWindowHeight"/>），
        /// 并把中心锚的奇高相位补回整数格（奇高 + 中心锚 → 缘落半格）。</summary>
        static void SizeMainMenuWindow(RectTransform menuWindow, int buttonCount)
        {
            float contentTop = UiKit.WindowContentTopOf(menuWindow);
            Vector2 windowSize = new Vector2(132f,
                ScreenStackRules.MainMenuWindowHeight(buttonCount, contentTop));
            float yNudge = Mathf.Abs(windowSize.y % 2f) > 0.01f ? -0.5f : 0f;
            RuntimeUiBuilder.SetAnchored(menuWindow, CenterAnchor, windowSize, new Vector2(0f, -6.5f + yNudge));
        }

        /// <summary>分辨率切换确认的构建产物（像素比例切换的倒计时确认同用本产物）。</summary>
        sealed class ResolutionConfirmResult
        {
            public GameObject Root;
            public Button KeepButton;
            public Button RevertButton;
            public Image CountdownFill;
        }

        /// <summary>倒计时确认（图标化，不写字）：倒计时条 15 秒走完自动还原；▶ = 保留新设置，
        /// ■ = 立即还原。卡 140×56（取偶），条 116×4。分辨率切换与像素比例切换各建一张：
        /// <paramref name="name"/> = 根名，<paramref name="buttonPrefix"/> + KeepButton / RevertButton = 两个图标钮名。</summary>
        static ResolutionConfirmResult BuildResolutionConfirm(Transform canvas,
            string name = "ResolutionConfirm", string buttonPrefix = "Resolution")
        {
            RectTransform root = UiKit.CreateRect(name, canvas);
            UiKit.Stretch(root);
            CreateDimOverlay(root);

            RectTransform card = UiKit.CreateRect("Card", root);
            card.anchorMin = card.anchorMax = new Vector2(0.5f, 0.5f);
            card.pivot = new Vector2(0.5f, 0.5f);
            card.anchoredPosition = Vector2.zero;
            card.sizeDelta = CountdownCardSize;
            UiKit.EnsurePanel(card, PixelTone.Frame);

            // 倒计时条：暗槽 + 金色余量（逐帧按剩余比例取整缩宽）。
            RectTransform track = UiKit.CreateRect("Countdown", card);
            UiKit.SetAnchored(track, new Vector2(0.5f, 1f), new Vector2(116f, 4f), new Vector2(0f, -14f));
            var trackImage = track.gameObject.AddComponent<Image>();
            trackImage.color = PixelSkin.Theme.Disabled;
            trackImage.raycastTarget = false;

            RectTransform fill = UiKit.CreateRect("Fill", track);
            fill.anchorMin = new Vector2(0f, 0f);
            fill.anchorMax = new Vector2(0f, 1f);
            fill.pivot = new Vector2(0f, 0.5f);
            fill.anchoredPosition = Vector2.zero;
            fill.sizeDelta = new Vector2(116f, 0f);
            var fillImage = fill.gameObject.AddComponent<Image>();
            fillImage.color = PixelSkin.Theme.Selected;
            fillImage.raycastTarget = false;

            Button keep = CreateIconButton(buttonPrefix + "KeepButton", card,
                PixelSkin.WindowIconSprite(PixelSkin.WindowIcon.Play), new Vector2(-28f, -8f));
            Button revert = CreateIconButton(buttonPrefix + "RevertButton", card,
                PixelSkin.WindowIconSprite(PixelSkin.WindowIcon.Stop), new Vector2(28f, -8f));

            root.gameObject.SetActive(false);

            return new ResolutionConfirmResult
            {
                Root = root.gameObject,
                KeepButton = keep,
                RevertButton = revert,
                CountdownFill = fillImage,
            };
        }

        /// <summary>图标按钮：无文字 sketch 钮 + 居中窗口图标件（图标不接射线）。</summary>
        static Button CreateIconButton(string name, Transform parent, Sprite icon, Vector2 position)
        {
            SketchButton button = CreateSketchButton(name, parent, string.Empty,
                new Vector2(0.5f, 0.5f), position, new Vector2(24f, 24f), BodyFont);

            RectTransform iconRect = UiKit.CreateRect("Icon", button.transform);
            Vector2 iconSize = icon != null ? icon.rect.size : new Vector2(9f, 11f);
            UiKit.SetAnchored(iconRect, new Vector2(0.5f, 0.5f), iconSize, Vector2.zero);
            var image = iconRect.gameObject.AddComponent<Image>();
            image.sprite = icon;
            image.raycastTarget = false;
            return button;
        }

        /// <summary>主菜单窗体按钮列的按钮：LayoutElement 声明高 24（参考库 OK 钮），
        /// 宽 = 标签宽 + 8（UiSkin.Px.ButtonWidth）；字号 0 = 控件默认正文档。</summary>
        static SketchButton CreateMenuButton(Transform parent, string name, string label, TMP_FontAsset font)
        {
            SketchButton button = CreateSketchButton(name, parent, label,
                new Vector2(0.5f, 0.5f), Vector2.zero, ButtonSize(label), font);
            var element = button.gameObject.AddComponent<LayoutElement>();
            element.preferredHeight = UiSkin.Px.Button;
            element.minHeight = UiSkin.Px.Button;
            return button;
        }

        // ------------------------------------------------------------------
        // 调试场景清单（主菜单「调试场景」：关卡表 + Build Settings 登记的全部非外壳场景）
        // ------------------------------------------------------------------

        /// <summary>运行时追加的调试入口构建产物。</summary>
        public sealed class DebugEntryResult
        {
            public SketchButton Button;
            public DebugScenesPanelResult Panel;
        }

        /// <summary>
        /// 在已烘好的主菜单窗体上**运行时追加**调试入口：
        /// 在「设置」之后插一枚按钮、建清单窗、窗体按多一行加高。
        /// 烘焙产物只含前四枚按钮，调试钮与清单窗不进 Prefab。
        /// </summary>
        public static DebugEntryResult BuildDebugEntry(Transform canvas, RectTransform menuWindow,
            Button settingsButton)
        {
            SketchButton button = CreateMenuButton(menuWindow, "DebugScenesButton",
                UiStrings.MainDebugScenes, TitleFont);
            if (settingsButton != null)
                button.transform.SetSiblingIndex(settingsButton.transform.GetSiblingIndex() + 1);
            SizeMainMenuWindow(menuWindow, MainMenuReleaseButtonCount + 1);

            return new DebugEntryResult
            {
                Button = button,
                Panel = BuildDebugScenesPanel(canvas),
            };
        }

        /// <summary>「调试场景」清单窗构建产物（控制器按字段接线）。</summary>
        public sealed class DebugScenesPanelResult
        {
            public GameObject Root;
            public Button CloseButton;
            public Button BackButton;
            public Transform List;
        }

        /// <summary>
        /// 搭主菜单「调试场景」清单窗（默认隐藏）：模态遮罩 + 带标题带的列表窗体 + 返回钮。
        /// 行内容不在这里建——清单来自运行时登记表（关卡资产 + Build Settings），由控制器每次
        /// 打开时重建，新场景登记后无需重烘本窗。
        /// </summary>
        public static DebugScenesPanelResult BuildDebugScenesPanel(Transform canvas)
        {
            TMP_FontAsset hand = TitleFont;

            RectTransform root = RuntimeUiBuilder.CreateRect("DebugScenesPanel", canvas);
            RuntimeUiBuilder.Stretch(root);
            CreateDimOverlay(root);

            // 清单窗是一条纵排栈（清单窗弹性、返回钮在下）：块名与尺寸取自 ScreenStacks.DebugScenes，
            // 这里按设计画布摆一次，运行期由 MainMenuController 挂 ScreenStackLayout 随画布重排。
            // 清单窗宽与选关 / 名册列表同档 334（偶数——中心锚 + 奇数宽落半格）；
            // 高 380 让当前 3 关 + 14 场景一屏放下，再多由 UiScrollList 按需出条。
            ScreenStack stack = ScreenStacks.DebugScenes;
            ScreenStack.Block listBlock = stack["DebugScenesListPanel"];
            ScreenStack.Block backBlock = stack["DebugScenesBackButton"];
            RectTransform list = CreateTitledListPanel(listBlock.Name, root, CenterAnchor,
                Vector2.zero, new Vector2(listBlock.Width, listBlock.Height), UiStrings.DebugScenesTitle, hand);
            Button closeButton = UiKit.CreateWindowButton(list, "DebugScenesCloseButton",
                PixelSkin.WindowIconSprite(PixelSkin.WindowIcon.Close),
                AseLayout.Px(AseLayout.CloseButtonMarginRight));
            Button backButton = CreateSketchButton(backBlock.Name, root, UiStrings.Back,
                BottomCenterAnchor, Vector2.zero, ButtonSize(UiStrings.Back), BodyFont);

            ScreenStackLayout.Arrange(root, ScreenStackId.DebugScenes,
                ScreenStackRules.DesignWidth, ScreenStackRules.DesignHeight, measureText: false);

            root.gameObject.SetActive(false);

            return new DebugScenesPanelResult
            {
                Root = root.gameObject,
                CloseButton = closeButton,
                BackButton = backButton,
                List = AddListContent(list),
            };
        }

        // ------------------------------------------------------------------
        // 设置面板（自 MenuUiBuilder 移入运行时；接线纪律原样：只建控件不碰服务）
        // ------------------------------------------------------------------

        /// <summary>设置面板构建产物（控制器按字段接线）。</summary>
        public sealed class SettingsPanelResult
        {
            public GameObject Root;
            /// <summary>带标题窗体的设置卡本体（居中锚；比画布高时由控制器上顶）。</summary>
            public RectTransform SettingsCard;
            public Button BackButton;
            public Button CloseButton;
            public Button RestoreButton;
            public SketchSlider MasterSlider;
            public SketchSlider SfxSlider;
            public SketchSlider MusicSlider;
            public SketchSlider AmbientSlider;
            public Button QualityHighButton;
            public Button QualitySmoothButton;
            public Button FullscreenOnButton;
            public Button FullscreenOffButton;
            public Button ResolutionButton;
            public Button AimPointButton;
            public Button AimDragButton;
            /// <summary>像素比例三档选项块（2× / 3× / 4×）。</summary>
            public Button PixelScale2Button;
            public Button PixelScale3Button;
            public Button PixelScale4Button;
        }

        /// <summary>
        /// 搭「设置」界面（默认隐藏）：四条音量滑条 + 画质档 + 窗口模式 + 像素比例 + 分辨率 +
        /// 瞄准方式 + 恢复默认/返回。【接线纪律】本方法只建控件，不改任何真实设置；应用与持久化都在控制器里做。
        /// </summary>
        public static SettingsPanelResult BuildSettingsPanel(Transform canvas)
        {
            TMP_FontAsset hand = TitleFont;

            RectTransform root = RuntimeUiBuilder.CreateRect("SettingsPanel", canvas);
            RuntimeUiBuilder.Stretch(root);

            CreateDimOverlay(root);

            // 底板：**带标题窗体**（theme window 直切件）。【尺寸偶数纪律】卡 426 + 中心锚：
            // 奇数宽居中会让左右缘落 x.5 画布格；内层行的宽同样取偶（384）。
            RectTransform panel = RuntimeUiBuilder.CreateRect("SettingsCard", root);
            panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0.5f);
            panel.pivot = new Vector2(0.5f, 0.5f);
            panel.anchoredPosition = Vector2.zero;
            panel.sizeDelta = new Vector2(426f, 434f);
            UiKit.EnsureWindow(panel, PixelTone.Frame, UiStrings.SettingsTitle, hand, UiSkin.Font.Body,
                helpButton: false, closeButton: false);

            // 右上窗控钮：theme window_button（9×11 件 + window_close_icon），行为 = CloseSettings。
            Button settingsCloseButton = UiKit.CreateWindowButton(panel, "SettingsCloseButton",
                PixelSkin.WindowIconSprite(PixelSkin.WindowIcon.Close),
                AseLayout.Px(AseLayout.CloseButtonMarginRight));

            var result = new SettingsPanelResult
            {
                Root = root.gameObject,   // 【必赋】漏赋 → 控制器 OpenSettings 首行判空早退，面板开不出来
                SettingsCard = panel,
                CloseButton = settingsCloseButton,
            };

            // 行容器：流式纵排（缝 3 设计格）。高 324 = 3 组标签×13 + 9 行×28 + 11 缝×3
            // （行高取偶、线行取奇——奇偶相位注释见行高常量处）。
            RectTransform rows = UiKit.CreateRect("Rows", panel);
            rows.pivot = new Vector2(0.5f, 1f);
            UiKit.SetAnchored(rows, new Vector2(0.5f, 1f), new Vector2(384f, 324f), new Vector2(0f, -40f));
            UiLayout.VBox(rows, 3, default(UiPadding));

            BuildSettingsGroupLabel(rows, "GroupAudio", UiStrings.SettingsGroupAudio, hand);
            result.MasterSlider = BuildVolumeRow(rows, 0, UiStrings.SettingsFieldVolumeMaster, hand);
            result.SfxSlider = BuildVolumeRow(rows, 1, UiStrings.SettingsFieldVolumeSfx, hand);
            result.MusicSlider = BuildVolumeRow(rows, 2, UiStrings.SettingsFieldVolumeMusic, hand);
            result.AmbientSlider = BuildVolumeRow(rows, 3, UiStrings.SettingsFieldVolumeAmbient, hand);

            BuildSettingsGroupLabel(rows, "GroupVideo", UiStrings.SettingsGroupVideo, hand);
            BuildSettingsRow(rows, 4, UiStrings.SettingsFieldQuality, hand,
                out result.QualityHighButton, out result.QualitySmoothButton,
                UiStrings.SettingsOptionQualityHigh, UiStrings.SettingsOptionQualitySmooth);
            BuildSettingsRow(rows, 5, UiStrings.SettingsFieldWindowMode, hand,
                out result.FullscreenOnButton, out result.FullscreenOffButton,
                UiStrings.SettingsOptionFullscreen, UiStrings.SettingsOptionWindowed);
            // 像素比例：三档选项块（第四格空标签 = 不建）。选中态由控制器按已应用的档刷新；
            // 切 3× / 4× 的警告与倒计时还原也在控制器。本行刻意排在视频组中段——高倍档把设置卡
            // 上下裁出画布时，它仍落在可见带里，玩家找得回调回 2× 的入口。
            BuildSettingsRowN(rows, 6, UiStrings.SettingsFieldPixelScale, hand,
                out result.PixelScale2Button, out result.PixelScale3Button, out result.PixelScale4Button, out _,
                UiStrings.SettingsOptionPixelScale2, UiStrings.SettingsOptionPixelScale3,
                UiStrings.SettingsOptionPixelScale4, string.Empty);
            result.ResolutionButton = BuildResolutionRow(rows, 7, UiStrings.SettingsFieldResolution, hand);

            BuildSettingsGroupLabel(rows, "GroupGameplay", UiStrings.SettingsGroupGameplay, hand);
            BuildSettingsRow(rows, 8, UiStrings.SettingsFieldAimMode, hand,
                out result.AimPointButton, out result.AimDragButton,
                UiStrings.SettingsOptionAimPoint, UiStrings.SettingsOptionAimDrag);

            // 提示：角标档 + 三级提示字（HintText，压窗底 ≥4.5:1），放底部通带。
            TextMeshProUGUI note = CreateTextExact("SaveHint", panel, UiStrings.SettingsSaveHint,
                UiSkin.Font.Tiny, TextAlignmentOptions.Center, UiSkin.HintText, hand);
            RuntimeUiBuilder.SetAnchored(note.rectTransform, new Vector2(0.5f, 0f), new Vector2(394f, 12f),
                new Vector2(0f, 54f));

            // 恢复默认 / 返回：同排左右对称（x=±100、y=26）。
            result.RestoreButton = CreateSketchButton("RestoreButton", panel, UiStrings.SettingsRestore,
                new Vector2(0.5f, 0f), new Vector2(-100f, 26f), ButtonSize(UiStrings.SettingsRestore), BodyFont);
            result.BackButton = CreateSketchButton("SettingsBackButton", panel, UiStrings.Back,
                new Vector2(0.5f, 0f), new Vector2(100f, 26f), ButtonSize(UiStrings.Back), BodyFont);

            root.gameObject.SetActive(false);

            return result;
        }

        /// <summary>建一行「字段名 + 音量滑条」：走 <see cref="Stick.Controls.SketchSlider"/>
        /// （Aseprite slider.cpp 逐函数移植——槽件/双色分区文本/命中盒由
        /// <see cref="Stick.Controls.SketchSlider.Create"/> 内置）。音量按 0..100 整数
        /// 取值（源口径），文案经 valueToText 带百分号；几何：右缘内缩 8、槽 186×16。</summary>
        static SketchSlider BuildVolumeRow(Transform rows, int index, string field, TMP_FontAsset hand)
        {
            RectTransform row = CreateSettingsRowBackground(rows, index);

            TextMeshProUGUI fieldLabel = CreateTextExact("Field", row, field, UiSkin.Font.Body,
                TextAlignmentOptions.Left, PixelSkin.Theme.Text, hand);
            RuntimeUiBuilder.SetAnchored(fieldLabel.rectTransform,
                new Vector2(0f, 0.5f), new Vector2(120f, 15f), new Vector2(8f, 0f));

            return SketchSlider.Create(row, "Slider",
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-8f, 0f),
                new Vector2(186f, 16f), 0, 100, 0, hand, UiSkin.Font.Tiny,
                v => v + "%");
        }

        /// <summary>设置行高 = theme slider 件高 16 + 上下各 6 格呼吸。**必须偶数**（行内居中子件落整格）。</summary>
        const float SettingsRowHeight = 28f;

        /// <summary>分组标签行高。**必须奇数**（分隔线盒高 5 的居中偏移取整）。</summary>
        const float SettingsGroupRowHeight = 13f;

        /// <summary>选项块字号 = theme buttonset_item 的 mini 档映射到本工程最小原生档 8（禁放大）。</summary>
        const int ButtonSetFontSize = UiSkin.Font.Tiny;

        /// <summary>一对选项块之间的缝（theme 未声明，取 4 格）。</summary>
        const float ButtonSetGap = 4f;

        /// <summary>设置行底板：theme list_item 纯色面（#41444A），行位交 VBox 排。</summary>
        static RectTransform CreateSettingsRowBackground(Transform rows, int index)
        {
            RectTransform row = UiKit.CreateRect("Row" + index, rows);
            row.anchorMin = row.anchorMax = new Vector2(0.5f, 0.5f);
            row.pivot = new Vector2(0.5f, 0.5f);
            row.sizeDelta = new Vector2(384f, SettingsRowHeight);

            var image = row.gameObject.AddComponent<Image>();
            image.color = PixelSkin.Theme.Background;   // theme listitem_normal_face 纯色
            image.raycastTarget = false;
            return row;
        }

        /// <summary>建一行「字段名 + 二选一选项块」（theme buttonset_item，右对齐等宽一对）。</summary>
        static void BuildSettingsRow(Transform rows, int index, string field, TMP_FontAsset hand,
            out Button primaryOption, out Button secondaryOption, string primaryLabel, string secondaryLabel)
        {
            BuildSettingsRowN(rows, index, field, hand,
                out primaryOption, out secondaryOption, out _, out _,
                primaryLabel, secondaryLabel, string.Empty, string.Empty);
            // 两档版复用 N 档实现：多建的两块空档位不建（N 版对空标签跳过）。
        }

        /// <summary>建一行「字段名 + N 个等宽选项块」（右对齐成组，从右往左排；宽按最长标签定）。</summary>
        static void BuildSettingsRowN(Transform rows, int index, string field, TMP_FontAsset hand,
            out Button option0, out Button option1, out Button option2, out Button option3,
            string label0, string label1, string label2, string label3)
        {
            RectTransform row = CreateSettingsRowBackground(rows, index);

            TextMeshProUGUI fieldLabel = CreateTextExact("Field", row, field, UiSkin.Font.Body,
                TextAlignmentOptions.Left, PixelSkin.Theme.Text, hand);
            RuntimeUiBuilder.SetAnchored(fieldLabel.rectTransform, new Vector2(0f, 0.5f), new Vector2(120f, 15f),
                new Vector2(8f, 0f));

            string[] labels = { label0, label1, label2, label3 };
            Button[] options = { null, null, null, null };
            int count = 0;
            float maxLen = 0f;
            foreach (string t in labels)
            {
                if (string.IsNullOrEmpty(t))
                    continue;
                count++;
                maxLen = Mathf.Max(maxLen, t.Length);
            }

            float itemWidth = maxLen * ButtonSetFontSize + 2f * (AseLayout.Px(AseLayout.CheckBorder) + 3f);
            for (int i = labels.Length - 1; i >= 0; i--)
            {
                if (string.IsNullOrEmpty(labels[i]))
                    continue;
                int filled = 0;
                for (int j = labels.Length - 1; j > i; j--)
                    if (!string.IsNullOrEmpty(labels[j]))
                        filled++;
                float x = -6f - filled * (itemWidth + ButtonSetGap);
                options[i] = SketchButtonSet.Create(row, "Option" + i, labels[i], hand,
                    ButtonSetFontSize, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
                    new Vector2(x, 0f), new Vector2(itemWidth, 16f));
            }

            option0 = options[0];
            option1 = options[1];
            option2 = options[2];
            option3 = options[3];
        }

        /// <summary>建一行「字段名 + 分辨率循环钮」（钮宽按占位串定死；候选与刷新在控制器）。</summary>
        static Button BuildResolutionRow(Transform rows, int index, string field, TMP_FontAsset hand)
        {
            RectTransform row = CreateSettingsRowBackground(rows, index);

            TextMeshProUGUI fieldLabel = CreateTextExact("Field", row, field, UiSkin.Font.Body,
                TextAlignmentOptions.Left, PixelSkin.Theme.Text, hand);
            RuntimeUiBuilder.SetAnchored(fieldLabel.rectTransform, new Vector2(0f, 0.5f), new Vector2(120f, 15f),
                new Vector2(8f, 0f));

            // 轴心固定为中心（CreateSketchButton 口径）：右锚位必须再让半个钮宽，
            // 否则宽按钮会以右缘为心、半个身子戳出窗体（实拍「跟随系统」出界）。
            Vector2 buttonSize = ButtonSize(UiStrings.SettingsOptionResolutionPlaceholder);
            return CreateSketchButton("ResolutionButton", row,
                UiStrings.SettingsOptionResolutionPlaceholder,
                new Vector2(1f, 0.5f), new Vector2(-6f - buttonSize.x * 0.5f, 0f),
                buttonSize, BodyFont);
        }

        /// <summary>建**蓝字分组线**行（图标 + 蓝字左对齐，线从标签右缘之后起铺，彻底杜绝线穿字）。</summary>
        static void BuildSettingsGroupLabel(Transform rows, string name, string label, TMP_FontAsset hand)
        {
            RectTransform row = UiKit.CreateRect(name, rows);
            row.sizeDelta = new Vector2(384f, SettingsGroupRowHeight);

            string iconKey = name == "GroupAudio" ? "ui_audio"
                : name == "GroupVideo" ? "ui_video"
                : name == "GroupGameplay" ? "ui_aim" : null;
            float leftX = AseLayout.Px(AseLayout.SeparatorTextX);
            if (!string.IsNullOrEmpty(iconKey))
            {
                UiIcons.PlaceFixedLeftIcon(row, "GroupIcon", iconKey, leftX, 12);
                leftX += 16f;
            }

            TextMeshProUGUI text = CreateTextExact("Label", row, label, UiSkin.Font.Body,
                TextAlignmentOptions.Left, PixelSkin.Theme.SeparatorLabel, hand);
            text.enableWordWrapping = false;
            int textW = UiIcons.EstimateTextWidth(text);
            RuntimeUiBuilder.SetAnchored(text.rectTransform, new Vector2(0f, 0.5f),
                new Vector2(Mathf.Max(28f, textW + 4f), SettingsGroupRowHeight),
                new Vector2(leftX, 0f));

            float lineX = leftX + textW + AseLayout.Px(AseLayout.SeparatorBorder) + 2f;
            SketchSeparator.Create(row, "Line", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(lineX, 0f), new Vector2(Mathf.Max(8f, 384f - lineX), 1f),
                SketchSeparator.Direction.Horizontal);
        }

        // ------------------------------------------------------------------
        // 确认弹窗
        // ------------------------------------------------------------------

        /// <summary>确认弹窗构建产物。</summary>
        public sealed class ConfirmDialogResult
        {
            public GameObject Root;
            public TextMeshProUGUI Message;
            public Button OkButton;
            public Button CancelButton;
            /// <summary>标题带右上 ×。它不自带点击行为——「× = 取消」之类的语义由控制器自己接。</summary>
            public Button CloseButton;
        }

        /// <summary>
        /// 搭通用确认弹窗（默认隐藏）：走 <see cref="UiKit.CreateModal"/> 标准模态路径——
        /// Dim 遮罩 + theme window 直切窗体皮 + 标题带 + 右上 × + 卡片高随内容。
        /// 与战斗侧返回确认同形同数（卡宽 160 / 正文 134×20 / 缝 3 设计格）。语义由调用方定义。
        /// <paramref name="name"/> = 根名；<paramref name="messageLines"/> &gt; 1 时正文盒按两行给
        /// （134×32，同战斗侧两行正文）并允许换行，单行正文禁换行。
        /// </summary>
        public static ConfirmDialogResult BuildConfirmDialog(Transform canvas, string defaultMessage,
            string name = "ConfirmDialog", int messageLines = 1)
        {
            UiKit.ModalView modal = UiKit.CreateModal(name, canvas, new Vector2(ConfirmCardWidth, 68f),
                title: UiStrings.ConfirmTitle, titleFont: BodyFont, titleFontSize: UiSkin.Font.Body);

            RectTransform flow = RuntimeUiBuilder.CreateRect("Flow", modal.Card);
            UiLayout.Flexible(flow.gameObject);
            UiLayout.VBox(flow, 3, UiPadding.Uniform(2), alignment: TextAnchor.MiddleCenter, controlHeights: true);

            // 正文：窗体面上的正文档暖白字。【宽度纪律】VBox 只接管高度——rect 宽必须自己给，
            // 否则回落默认 100 宽把短文案挤成两行。
            TextMeshProUGUI message = UiKit.CreateText("Message", flow, defaultMessage,
                UiSkin.Font.Body, TextAlignmentOptions.Center, PixelSkin.TextColorOn(PixelTone.Frame), BodyFont);
            float messageHeight = messageLines > 1 ? 32f : 20f;
            message.enableWordWrapping = messageLines > 1;
            message.rectTransform.sizeDelta = new Vector2(134f, messageHeight);
            UiLayout.Element(message.gameObject, 134f, messageHeight);

            RectTransform actionRow = RuntimeUiBuilder.CreateRect("Actions", flow);
            UiLayout.HStack(actionRow, 4, default(UiPadding), alignment: TextAnchor.MiddleCenter);

            return new ConfirmDialogResult
            {
                Root = modal.Root,
                Message = message,
                OkButton = CreateSketchButton("OkButton", actionRow, UiStrings.Confirm,
                    new Vector2(0.5f, 0.5f), Vector2.zero, ButtonSize(UiStrings.Confirm), BodyFont),
                CancelButton = CreateSketchButton("CancelButton", actionRow, UiStrings.Cancel,
                    new Vector2(0.5f, 0.5f), Vector2.zero, ButtonSize(UiStrings.Cancel), BodyFont),
                CloseButton = modal.Card.Find("CloseButton")?.GetComponent<Button>(),
            };
        }

        // ------------------------------------------------------------------
        // 单位管理 / 关卡选择（自 ManagementSceneSetup 移入运行时）
        // ------------------------------------------------------------------

        /// <summary>单位管理屏构建产物（CrewManagementController.Bind 的入参）。</summary>
        public sealed class CrewRefs
        {
            public TextMeshProUGUI TitleText;
            public TextMeshProUGUI RosterTitleText;
            public TextMeshProUGUI SummaryText;
            public TextMeshProUGUI StatusText;
            public Transform CrewListContainer;
            public Button LevelSelectButton;
            public Button SaveButton;
            public Button BackButton;
        }

        /// <summary>建单位管理屏（移植自 ManagementSceneSetup.BuildCrewManagementScene）。</summary>
        public static CrewRefs BuildCrewManagement(Transform canvas)
        {
            TMP_FontAsset titleFont = TitleFont;
            TMP_FontAsset bodyFont = BodyFont;
            TMP_FontAsset secondaryFont = SecondaryFont;

            CreateBackdrop(canvas);

            // 整屏是一条纵排栈（标题 / 概况 / 名册 / 状态行 / 按钮行，自上而下）：块名与尺寸取自
            // ScreenStacks.CrewManagement，这里按设计画布摆一次，
            // 运行期由控制器挂 ScreenStackLayout 随画布重排。
            ScreenStack stack = ScreenStacks.CrewManagement;
            ScreenStack.Block titleBlock = stack["Title"];
            ScreenStack.Block summaryBlock = stack["SummaryText"];
            ScreenStack.Block listBlock = stack["CrewList"];
            ScreenStack.Block statusBlock = stack["StatusText"];

            // 文字层级：标题 Title / 概况 Body / 状态 Hint（层级靠颜色，不靠字号）。
            TextMeshProUGUI title = RuntimeUiBuilder.CreateText(titleBlock.Name, canvas, UiStrings.CrewTitle,
                UiSkin.Font.Title, TextAlignmentOptions.Center, PixelSkin.Theme.Text, titleFont);
            RuntimeUiBuilder.SetAnchored(title.rectTransform, TopCenterAnchor,
                new Vector2(titleBlock.Width, titleBlock.Height), Vector2.zero);

            TextMeshProUGUI summary = RuntimeUiBuilder.CreateText(summaryBlock.Name, canvas, string.Empty,
                UiSkin.Font.Body, TextAlignmentOptions.Center, PixelSkin.Theme.Text, bodyFont);
            RuntimeUiBuilder.SetAnchored(summary.rectTransform, TopCenterAnchor,
                new Vector2(summaryBlock.Width, summaryBlock.Height), Vector2.zero);

            // 名册容器：带标题窗体，是栈里的弹性块（画布不够高时变矮、名册滚动）；
            // 宽 334 取偶——中心锚 + 奇数宽会落半格相位。
            RectTransform list = CreateTitledListPanel(listBlock.Name, canvas,
                CenterAnchor, Vector2.zero, new Vector2(listBlock.Width, listBlock.Height),
                UiStrings.CrewRosterTitle, titleFont);

            TextMeshProUGUI status = RuntimeUiBuilder.CreateText(statusBlock.Name, canvas, string.Empty,
                UiSkin.Font.Hint, TextAlignmentOptions.Center, UiSkin.HintText, secondaryFont);
            RuntimeUiBuilder.SetAnchored(status.rectTransform, BottomCenterAnchor,
                new Vector2(statusBlock.Width, statusBlock.Height), Vector2.zero);

            // 屏内按钮：选关 / 保存 / 返回 = 一行居中（缝 = theme 按钮左右切片相加 8）。
            Button[] crewButtons = CreateStackButtonRow(canvas, stack["BottomActions"].Name, bodyFont,
                (UiStrings.CrewLevelSelect, ButtonSize(UiStrings.CrewLevelSelect)),
                (UiStrings.CrewSave, ButtonSize(UiStrings.CrewSave)),
                (UiStrings.Back, ButtonSize(UiStrings.Back)));

            ScreenStackLayout.Arrange((RectTransform)canvas, ScreenStackId.CrewManagement,
                ScreenStackRules.DesignWidth, ScreenStackRules.DesignHeight, measureText: false);

            return new CrewRefs
            {
                TitleText = title,
                RosterTitleText = UiKit.TitleLabelOf(list),
                SummaryText = summary,
                StatusText = status,
                CrewListContainer = AddListContent(list),
                LevelSelectButton = crewButtons[0],
                SaveButton = crewButtons[1],
                BackButton = crewButtons[2],
            };
        }

        /// <summary>关卡选择屏构建产物（LevelSelectController.Bind 的入参）。</summary>
        public sealed class LevelRefs
        {
            public TextMeshProUGUI TitleText;
            public TextMeshProUGUI ListTitleText;
            public TextMeshProUGUI FixedArenaHintText;
            public TextMeshProUGUI HeaderText;
            public TextMeshProUGUI ChapterNameText;
            public TextMeshProUGUI StatusText;
            public Transform ChapterContainer;
            public Transform LevelListContainer;
            public Button CrewButton;
            public Button BackButton;
            public GameObject SettlementModal;
            public TextMeshProUGUI SettlementTitle;
            public TextMeshProUGUI SettlementLevelText;
            public TextMeshProUGUI SettlementScoreText;
            public TextMeshProUGUI SettlementStarsText;
            public TextMeshProUGUI SettlementUnlockText;
            public TextMeshProUGUI SettlementFirstClearText;
            public TextMeshProUGUI SettlementStarRuleText;
            public Image[] SettlementStars;
            public Button SettlementReplayButton;
            public Button SettlementBackButton;
        }

        /// <summary>建关卡选择屏（移植自 ManagementSceneSetup.BuildLevelSelectScene）。</summary>
        public static LevelRefs BuildLevelSelect(Transform canvas)
        {
            TMP_FontAsset titleFont = TitleFont;
            TMP_FontAsset bodyFont = BodyFont;
            TMP_FontAsset secondaryFont = SecondaryFont;

            CreateBackdrop(canvas);

            // 整屏是一条纵排栈（标题 / 页头 / 章节名 / 关卡列表 / 出战提示 / 按钮行 / 状态行，自上而下）：
            // 块名与尺寸取自 ScreenStacks.LevelSelect，这里按设计画布摆一次，
            // 运行期由控制器挂 ScreenStackLayout 随画布重排。
            ScreenStack stack = ScreenStacks.LevelSelect;
            ScreenStack.Block titleBlock = stack["Title"];
            ScreenStack.Block headerBlock = stack["HeaderText"];
            ScreenStack.Block chapterBlock = stack["ChapterNameText"];
            ScreenStack.Block listBlock = stack["LevelList"];
            ScreenStack.Block hintBlock = stack["FixedArenaHint"];
            ScreenStack.Block statusBlock = stack["StatusText"];

            TextMeshProUGUI title = RuntimeUiBuilder.CreateText(titleBlock.Name, canvas, UiStrings.LevelTitle,
                UiSkin.Font.Title, TextAlignmentOptions.Center, PixelSkin.Theme.Text, titleFont);
            RuntimeUiBuilder.SetAnchored(title.rectTransform, TopCenterAnchor,
                new Vector2(titleBlock.Width, titleBlock.Height), Vector2.zero);

            TextMeshProUGUI header = RuntimeUiBuilder.CreateText(headerBlock.Name, canvas, string.Empty,
                UiSkin.Font.Hud, TextAlignmentOptions.Center, PixelSkin.Theme.Text, bodyFont);
            RuntimeUiBuilder.SetAnchored(header.rectTransform, TopCenterAnchor,
                new Vector2(headerBlock.Width, headerBlock.Height), Vector2.zero);

            TextMeshProUGUI chapterName = RuntimeUiBuilder.CreateText(chapterBlock.Name, canvas,
                string.Empty, UiSkin.Font.Section, TextAlignmentOptions.Center,
                PixelSkin.Theme.Text, secondaryFont);
            RuntimeUiBuilder.SetAnchored(chapterName.rectTransform, TopCenterAnchor,
                new Vector2(chapterBlock.Width, chapterBlock.Height), Vector2.zero);

            // 章节页签行（容器保留契约；当前只承载占位，页签按钮未建——不在栈里）。
            RectTransform chapters = RuntimeUiBuilder.CreateRect("ChapterContainer", canvas);
            RuntimeUiBuilder.SetAnchored(chapters, TopCenterAnchor, new Vector2(173f, 15f), new Vector2(0f, -72f));

            // 关卡列表：带标题窗体「关卡列表」，是栈里的弹性块（画布不够高时变矮、列表滚动；
            // 宽 334 取偶——中心锚 + 奇数宽落半格相位）。
            RectTransform list = CreateTitledListPanel(listBlock.Name, canvas,
                CenterAnchor, Vector2.zero, new Vector2(listBlock.Width, listBlock.Height),
                UiStrings.LevelListTitle, titleFont);

            // 出战加载说明 + 状态提示。
            TextMeshProUGUI hint = RuntimeUiBuilder.CreateText(hintBlock.Name, canvas,
                UiStrings.LevelStatusFixedArena, UiSkin.Font.Hint, TextAlignmentOptions.Center,
                UiSkin.HintText, secondaryFont);
            RuntimeUiBuilder.SetAnchored(hint.rectTransform, BottomCenterAnchor,
                new Vector2(hintBlock.Width, hintBlock.Height), Vector2.zero);

            TextMeshProUGUI status = RuntimeUiBuilder.CreateText(statusBlock.Name, canvas, string.Empty,
                UiSkin.Font.Hint, TextAlignmentOptions.Center, UiSkin.HintText, secondaryFont);
            RuntimeUiBuilder.SetAnchored(status.rectTransform, BottomCenterAnchor,
                new Vector2(statusBlock.Width, statusBlock.Height), Vector2.zero);

            Button[] levelButtons = CreateStackButtonRow(canvas, stack["BottomActions"].Name, bodyFont,
                (UiStrings.MainCrew, ButtonSize(UiStrings.MainCrew)),
                (UiStrings.Back, ButtonSize(UiStrings.Back)));

            ScreenStackLayout.Arrange((RectTransform)canvas, ScreenStackId.LevelSelect,
                ScreenStackRules.DesignWidth, ScreenStackRules.DesignHeight, measureText: false);

            SettlementRefs settlement = BuildSettlementModal(canvas, titleFont, bodyFont, secondaryFont);

            return new LevelRefs
            {
                TitleText = title,
                ListTitleText = UiKit.TitleLabelOf(list),
                FixedArenaHintText = hint,
                HeaderText = header,
                ChapterNameText = chapterName,
                StatusText = status,
                ChapterContainer = chapters,
                LevelListContainer = AddListContent(list),
                CrewButton = levelButtons[0],
                BackButton = levelButtons[1],
                SettlementModal = settlement.Root,
                SettlementTitle = settlement.Title,
                SettlementLevelText = settlement.LevelText,
                SettlementScoreText = settlement.ScoreText,
                SettlementStarsText = settlement.StarsText,
                SettlementUnlockText = settlement.UnlockText,
                SettlementFirstClearText = settlement.FirstClearText,
                SettlementStarRuleText = settlement.StarRuleText,
                SettlementStars = settlement.Stars,
                SettlementReplayButton = settlement.ReplayButton,
                SettlementBackButton = settlement.BackButton,
            };
        }

        /// <summary>结算弹窗节点集合。</summary>
        sealed class SettlementRefs
        {
            public GameObject Root;
            public TextMeshProUGUI Title;
            public TextMeshProUGUI LevelText;
            public TextMeshProUGUI ScoreText;
            public TextMeshProUGUI StarsText;
            public TextMeshProUGUI UnlockText;
            public TextMeshProUGUI FirstClearText;
            public TextMeshProUGUI StarRuleText;
            public Image[] Stars;
            public Button ReplayButton;
            public Button BackButton;
        }

        /// <summary>结算模态弹窗（theme window_without_title 直切件 "menu" 底；736 口径高）。</summary>
        static SettlementRefs BuildSettlementModal(Transform canvas, TMP_FontAsset titleFont,
            TMP_FontAsset bodyFont, TMP_FontAsset secondaryFont)
        {
            var refs = new SettlementRefs();

            RectTransform root = RuntimeUiBuilder.CreateRect("SettlementModal", canvas);
            RuntimeUiBuilder.Stretch(root);
            refs.Root = root.gameObject;

            CreateDimOverlay(root);

            RectTransform card = CreateStickPanel("SettlementCard", root,
                CenterAnchor, CenterAnchor, Vector2.zero, SettlementCardSize);

            TextMeshProUGUI title = RuntimeUiBuilder.CreateText("Title", card, string.Empty,
                UiSkin.Font.Display, TextAlignmentOptions.Center, PixelSkin.Theme.Text, titleFont);
            RuntimeUiBuilder.SetAnchored(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(260f, 20f),
                new Vector2(0f, -14f));
            refs.Title = title;

            // 星级图标（3 枚，点亮 = theme selected 金；运行时由 LevelSelectController.ApplyStars 重写）。
            var stars = new Image[StarRules.MaxStars];
            for (int i = 0; i < stars.Length; i++)
            {
                Image image = UiKit.CreateGlyph("Star" + i, card, UiGlyphs.Glyph.Star,
                    PixelSkin.Theme.Selected);
                RuntimeUiBuilder.SetAnchored(image.rectTransform, new Vector2(0.5f, 1f), new Vector2(24f, 24f),
                    new Vector2((i - (stars.Length - 1) * 0.5f) * 32f, -44f));
                stars[i] = image;
            }
            refs.Stars = stars;

            TextMeshProUGUI starsText = RuntimeUiBuilder.CreateText("StarsText", card, string.Empty,
                UiSkin.Font.Body, TextAlignmentOptions.Center, PixelSkin.Theme.Text, bodyFont);
            RuntimeUiBuilder.SetAnchored(starsText.rectTransform, new Vector2(0.5f, 1f), new Vector2(220f, 16f),
                new Vector2(0f, -66f));
            refs.StarsText = starsText;

            SketchSeparator.Create(card, "Divider", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -84f), new Vector2(264f, 1f));

            refs.LevelText = BuildSettlementRow(card, "LevelRow", -96f, bodyFont);
            refs.ScoreText = BuildSettlementRow(card, "ScoreRow", -114f, bodyFont);
            refs.UnlockText = BuildSettlementRow(card, "UnlockRow", -132f, bodyFont);
            refs.FirstClearText = BuildSettlementRow(card, "FirstClearRow", -150f, bodyFont);

            TextMeshProUGUI rule = RuntimeUiBuilder.CreateText("StarRuleText", card,
                UiStrings.SettlementStarRuleHint, UiSkin.Font.Tiny, TextAlignmentOptions.Center,
                UiSkin.HintText, secondaryFont);
            RuntimeUiBuilder.SetAnchored(rule.rectTransform, new Vector2(0.5f, 1f), new Vector2(268f, 24f),
                new Vector2(0f, -176f));
            refs.StarRuleText = rule;

            Button[] settlementButtons = CreateCenteredButtonRow(card, "SettlementActions", 16f, bodyFont,
                (UiStrings.LevelReplay, ButtonSize(UiStrings.LevelReplay)),
                (UiStrings.SettlementBackToSelect, ButtonSize(UiStrings.SettlementBackToSelect)));
            refs.ReplayButton = settlementButtons[0];
            refs.BackButton = settlementButtons[1];

            root.gameObject.SetActive(false);
            return refs;
        }

        /// <summary>结算弹窗里的「左标签 + 右值」行。</summary>
        static TextMeshProUGUI BuildSettlementRow(Transform card, string name, float y, TMP_FontAsset bodyFont)
        {
            TextMeshProUGUI text = RuntimeUiBuilder.CreateText(name, card, string.Empty, UiSkin.Font.Body,
                TextAlignmentOptions.Left, PixelSkin.Theme.Text, bodyFont);
            RuntimeUiBuilder.SetAnchored(text.rectTransform, new Vector2(0.5f, 1f), new Vector2(260f, 16f),
                new Vector2(0f, y));
            return text;
        }

        // ------------------------------------------------------------------
        // 管理侧共用装配件（自 ManagementSceneSetup 移入运行时）
        // ------------------------------------------------------------------

        /// <summary>建像素面板底（theme window_without_title 直切件 "menu"：无标题面板，
        /// 内容沿 AseLayout.PopupBorder=3 内缩）。</summary>
        static RectTransform CreateStickPanel(string name, Transform parent, Vector2 anchor,
            Vector2 pivot, Vector2 anchoredPosition, Vector2 size)
        {
            RectTransform rect = UiKit.CreateRect(name, parent);
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = pivot;
            rect.anchoredPosition = anchoredPosition;
            rect.sizeDelta = size;
            UiKit.EnsurePanel(rect, PixelTone.Frame);
            return rect;
        }

        /// <summary>建带标题带的列表窗体（theme window 直切件 + EnsureTitleLabel 唯一入口）。</summary>
        static RectTransform CreateTitledListPanel(string name, Transform parent, Vector2 anchor,
            Vector2 anchoredPosition, Vector2 size, string title, TMP_FontAsset titleFont)
        {
            RectTransform rect = UiKit.CreateRect(name, parent);
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = CenterAnchor;
            rect.anchoredPosition = anchoredPosition;
            rect.sizeDelta = size;

            UiKit.EnsureWindow(rect, PixelTone.Frame, title, titleFont, UiSkin.Font.Body,
                helpButton: false, closeButton: false);
            return rect;
        }

        /// <summary>给列表窗体加内层滚动内容区（theme view 复刻：view 皮 + 按需滚动条；
        /// 行缝 1 设计格）。返回控制器应接线的行容器。</summary>
        static RectTransform AddListContent(RectTransform listPanel)
        {
            RectTransform viewRect = UiKit.CreateRect("ListScroll", listPanel);
            viewRect.anchorMin = Vector2.zero;
            viewRect.anchorMax = Vector2.one;
            viewRect.pivot = new Vector2(0.5f, 0.5f);
            // 窗体内容区：theme window_with_title border=6；顶 = 实际内容顶（标题字大时 > 17）。
            viewRect.offsetMin = new Vector2(
                AseLayout.Px(AseLayout.WindowBorder), AseLayout.Px(AseLayout.WindowBorder));
            viewRect.offsetMax = new Vector2(
                -AseLayout.Px(AseLayout.WindowBorder),
                -AseLayout.Px(UiKit.WindowContentTopOf(listPanel)));

            // 滚动内核（AseView：内容超高才出条，条挤窄视口）由 UiScrollList 整装；
            // 行容器 = 视口里的 Content，行增删后本件自动量高刷新。
            UiScrollList list = UiScrollList.Attach(viewRect);
            return list.Content;
        }

        /// <summary>底部按钮行间隙：theme button 左右切片各 4 设计格相加 = 8。</summary>
        const float ButtonRowGap = 8f;

        /// <summary>纵排栈里的按钮行：横向排布同 <see cref="CreateCenteredButtonRow"/>，
        /// 纵向落位由 <see cref="ScreenStackLayout"/> 写（先放在底锚，占位 0）。</summary>
        static Button[] CreateStackButtonRow(Transform parent, string name, TMP_FontAsset font,
            params (string label, Vector2 size)[] buttons)
        {
            return CreateCenteredButtonRow(parent, name, 0f, font, buttons);
        }

        /// <summary>建一行居中排布的底部按钮（行宽 = 各钮宽之和 + 缝，锚 BottomCenter）。
        /// <paramref name="bottomOffset"/> = 行底距父容器底。</summary>
        /// 【必须 controlWidths: false】按钮无内层布局组，让 HStack 接管宽会把九宫格按钮挤成窄条
        /// （实拍：只见字不见盒）——各钮宽由 ButtonSize 造出，组只负责按缝排布 + 整行居中。</summary>
        static Button[] CreateCenteredButtonRow(Transform parent, string name, float bottomOffset,
            TMP_FontAsset font, params (string label, Vector2 size)[] buttons)
        {
            float total = ButtonRowGap * (buttons.Length - 1);
            foreach ((string _, Vector2 size) in buttons)
                total += size.x;

            RectTransform row = RuntimeUiBuilder.CreateRect(name, parent);
            RuntimeUiBuilder.SetAnchored(row, BottomCenterAnchor, new Vector2(total, UiSkin.Px.Button),
                new Vector2(0f, bottomOffset));
            UiLayout.HStack(row, (int)ButtonRowGap, default(UiPadding), controlWidths: false,
                alignment: TextAnchor.MiddleCenter);

            var result = new Button[buttons.Length];
            for (int i = 0; i < buttons.Length; i++)
                result[i] = CreateSketchButton(name + i, row, buttons[i].label,
                    CenterAnchor, Vector2.zero, buttons[i].size, font, UiSkin.Font.Body);
            return result;
        }
    }
}
