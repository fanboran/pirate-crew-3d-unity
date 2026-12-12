using CheckersBrawl.Data;
using CheckersBrawl.EditorTools.Art;
using CheckersBrawl.UI;
using CheckersBrawl.UI.Stick.Controls;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using CheckersBrawl.UI.Skin;

namespace CheckersBrawl.EditorTools
{
    /// <summary>
    /// 战斗 HUD 重建器（Aseprite 观感）。
    ///
    /// 【谁调用】<see cref="BattleUiTheme.Apply"/>（由 <c>BattleSceneSetup.BuildHud</c> 回调）；
    /// 本构建器先清掉旧 HUD 子节点再重建，产出 <see cref="Result"/> 交 BattleUiTheme 回写。
    ///
    /// 【设计语言】游戏内 UI 走菜单系统已定稿的 Aseprite dark 设计语言，窗口布局：
    ///   · **世界图窗**：theme window 直切窗体 + 标题带「海图」；内容子树 = **顶视图缩略**
    ///     （编辑器出图的关卡顶视平色 PNG 打底，运行时贴图不实时渲染）+ 单位动态点位层，
    ///     见 <see cref="EnsureMinimapContent"/>；
    ///   · **武器面板**：窗体化（标题带「选择武器」），格宽 64（「降落伞炸弹」5 字不溢格），
    ///     底行 = 行动行（名 / HP / 跳跃 / 结束回合）+ 单行名/说明；
    ///   · **顶栏血条 / pips / 徽章**：血条 = theme 暗底平涂槽 +
    ///     队色平涂段 + 白 ghost；pips = 队色平涂方格；徽章 = theme button_selected 金面钮；
    ///   · 模式钮 / 武器格选中态 = <see cref="UiKit.ApplyThemeButton"/> sticky 金面四态
    ///     （金面本身就是选中表达，与菜单系统同源）。
    ///
    /// 【皮肤】全部走 <see cref="UiKit"/> / <see cref="PixelSkin"/>。烘焙像素件**禁止乘色**；
    /// 平涂色块（血条段 / pips / ghost / 槽底）是无烘焙色阶的素面 quad，<c>Image.color</c>
    /// 取 theme / <see cref="UiSkin"/> 令牌色不属于乘色禁令（同 <see cref="UiKit.CreateDimOverlay"/>
    /// 先例）。文字信息架构走文字表达（图标换文字）。
    /// </summary>
    public static class BattleHudBuilder
    {
        /// <summary>武器槽位（= WeaponCatalog.Count，索引 = WeaponId 枚举值）。</summary>
        const int WeaponSlots = 17;

        /// <summary>每队血条段数 / pip 数（与 BattleHud.MaxSegmentsPerTeam 一致）。</summary>
        const int SegmentsPerTeam = 6;

        /// <summary>小地图面板名（必须与 HudMinimapSceneSetup.MinimapPanelName 一致，且为 Canvas 直接子节点）。</summary>
        public const string MinimapPanelName = "MinimapPanel";

        /// <summary>世界图窗内容子树节点名（接线契约：BattleMinimap 的 topViewImage / dotLayer
        /// 引用由 HudMinimapSceneSetup 写入，指向本子树下的 <see cref="MinimapTopViewName"/> /
        /// <see cref="MinimapDotLayerName"/>）。</summary>
        public const string MinimapContentName = "MinimapContent";
        public const string MinimapTopViewName = "TopViewImage";
        public const string MinimapDotLayerName = "DotLayer";

        // 全部 HUD 几何 / 摆位常量已收敛到 BattleHudZones 单一真源（改数字只改那里），
        // 本构建器只消费；下方引用点一律写 BattleHudZones.Xxx。

        /// <summary>构建产物：全部需要回写给 BattleHud 的引用。</summary>
        public sealed class Result
        {
            public BattleHud.TeamBarView teamBarRed;
            public BattleHud.TeamBarView teamBarBlue;
            public Image badgeRing;
            public TextMeshProUGUI badgeText;
            public GameObject weaponPanelRoot;
            public TextMeshProUGUI unitNameText;
            public BattleHud.HpBarView unitHpBar;
            public TextMeshProUGUI weaponNameText;
            public TextMeshProUGUI weaponDescText;
            public Button[] weaponButtons;
            public Image[] weaponFrames;
            public TextMeshProUGUI[] weaponAmmoTexts;
            public PawnPortraitAnimator weaponPortrait;
            public Button throwSelfButton;
            public Button endGoButton;
            public GameObject operationPanelRoot;
            public PawnPortraitAnimator operationPortrait;
            public TextMeshProUGUI operationHeaderText;
            public TextMeshProUGUI operationStatusText;
            public TextMeshProUGUI operationHintText;
            public TextMeshProUGUI yawReadoutText;
            public TextMeshProUGUI elevationReadoutText;
            public TextMeshProUGUI powerReadoutText;
            public Image operationPrimaryIcon;
            public Image operationSecondaryIcon;
            public Image operationTertiaryIcon;
            public Image operationStatusIcon;
            public Image[] operationGaugeSegments;
            public Sprite opDistanceSprite;
            public Sprite opAngleSprite;
            public Sprite opHeightSprite;
            public Sprite opPowerSprite;
            public Sprite opYawSprite;
            public Sprite opStatusOkSprite;
            public Sprite opStatusBlockedSprite;
            public Sprite opStatusClampedSprite;
            public Sprite opStatusWaterSprite;
            public Button confirmOperationButton;
            public Button cancelOperationButton;
            public TextMeshProUGUI sideHintText;
            public Button centerButton;
            public SketchButton overviewButton;

            // ---- 模态：暂停 / 结算 / 返回确认 ----
            public GameObject pausePanelRoot;
            public RectTransform pauseCard;
            public Button resumeButton;
            public Button pauseRestartButton;
            public Button pauseBackButton;
            public GameObject confirmDialogRoot;
            public RectTransform confirmCard;
            public TextMeshProUGUI confirmMessage;
            public Button confirmOkButton;
            public Button confirmCancelButton;
            public GameObject settlementPanelRoot;
            public RectTransform settlementCard;
            public TextMeshProUGUI settlementTitleText;
            public TextMeshProUGUI settlementLinesText;
            public Button settlementRestartButton;
            public Button settlementBackButton;
        }

        /// <summary>在 <paramref name="canvas"/> 下重建整套 HUD 节点（清旧由调用方处理）。</summary>
        public static Result Build(GameObject canvas)
        {
            MenuUiBuilder.EnsureFonts();
            TMP_FontAsset title = MenuUiBuilder.TitleFont;
            // HUD 常读文字全部走 <see cref="UiKit.ResolvePixelFont"/> 就近档，
            // 传入字体仅作资产缺失兜底。
            TMP_FontAsset body = MenuUiBuilder.TitleFont;
            TMP_FontAsset secondary = MenuUiBuilder.TitleFont;

            RectTransform hudRoot = UiKit.CreateRect("HudLayout", canvas.transform);
            UiKit.Stretch(hudRoot);

            var result = new Result();

            RectTransform minimapPanel = BuildMinimap(canvas.transform);
            BuildTeamBars(hudRoot, result);
            BuildBadge(minimapPanel, result);
            BuildWeaponPanel(hudRoot, body, secondary, result);
            BuildOperationPanel(hudRoot, body, secondary, result);
            BuildStatusHints(hudRoot, secondary, result);

            // 模态层最后建（同级后建者画在上层）。
            BuildPausePanel(hudRoot, title, body, result);
            BuildSettlementPanel(hudRoot, title, secondary, result);
            BuildBackConfirm(canvas.transform, body, result);

            // zone 防撞自检（对齐 game-2 hud_zone_layout 的越界警告合同）：顶层部件两两 AABB
            // 相交即报警——布局事故在装配期就会被点名。
            // 画布 = 恒定像素密度（ConstantPixelSize × Unit=2），自检按四档画布各跑一遍：设计档
            // 960×540 之外再过三档矮画布（1366×768 的 2×、1080p 的 3× / 4×）——部件按角/边锚定，
            // 画布变矮会往中间挤，挤到相叠在这里点名。几何口径在 HudOverlapRules：设计坐标
            // （anchor × 参考分辨率 + anchoredPosition）与 CanvasScaler 无关，装配期与运行时同口径。
            foreach (CanvasTier tier in CanvasTiers.All)
                AssertNoOverlaps(canvas.transform, hudRoot, tier);

            return result;
        }

        /// <summary>收集 HUD 顶层部件（hudRoot 与 canvas 的直接子节点），在 <paramref name="tier"/> 的画布下两两查相叠。</summary>
        static void AssertNoOverlaps(Transform canvas, RectTransform hudRoot, CanvasTier tier)
        {
            var parts = new System.Collections.Generic.List<RectTransform>();
            HudOverlapRules.CollectTopParts(hudRoot, parts);
            HudOverlapRules.CollectTopParts(canvas, parts);

            foreach (string pair in HudOverlapRules.FindOverlaps(parts, new Vector2(tier.Width, tier.Height)))
            {
                Debug.LogWarning("[HUD 布局防撞] " + tier.Name + " 下部件重叠: " + pair
                    + "——改 zone 常量，不要手挪单个部件");
            }
        }

        // ------------------------------------------------------------------
        // 平涂色块（无烘焙色阶的素面 quad；Image.color 取令牌色不属于乘色禁令）
        // ------------------------------------------------------------------

        /// <summary>建平涂色块：铺满父容器（血条段 ghost/fill 等内层件）。</summary>
        static Image FlatFill(string name, Transform parent, Color color)
        {
            Image image = UiKit.CreateRect(name, parent).gameObject.AddComponent<Image>();
            image.sprite = null;   // 素面 quad：无烘焙色阶，取色即成色
            image.color = color;
            image.raycastTarget = false;
            UiKit.Stretch(image.rectTransform);
            return image;
        }

        // ------------------------------------------------------------------
        // 顶栏：双队合成血条 + pips
        // ------------------------------------------------------------------

        static void BuildTeamBars(RectTransform hudRoot, Result result)
        {
            result.teamBarRed = BuildOneTeamBar(hudRoot, "Red", teamIndex: 0, mirror: false);
            result.teamBarBlue = BuildOneTeamBar(hudRoot, "Blue", teamIndex: 1, mirror: true);
        }

        /// <summary>建一队的血条 + pips（红蓝以屏幕中轴镜像等长；条中心距屏顶 8）。
        /// 槽 = theme 最暗面平涂（#202125），段 = 队色平涂 + 白 ghost 双层，段间 1 格缝露槽。</summary>
        static BattleHud.TeamBarView BuildOneTeamBar(RectTransform hudRoot, string teamName,
            int teamIndex, bool mirror)
        {
            var view = new BattleHud.TeamBarView();

            float barTop = BattleHudZones.TopBandFromTop - BattleHudZones.TeamBarHeight * 0.5f;
            RectTransform barRoot = UiKit.CreateRect("TeamBar_" + teamName, hudRoot);
            // 双条锚**屏幕中轴**（非屏缘）：世界图居顶部正中，红/蓝条贴其两侧，
            // 任意画布宽度下条与世界图的缝恒 8（锚屏缘会在高分画布下与世界图脱开）。
            if (mirror)
            {
                barRoot.anchorMin = barRoot.anchorMax = new Vector2(0.5f, 1f);
                barRoot.pivot = new Vector2(0f, 1f);
                barRoot.anchoredPosition = new Vector2(BattleHudZones.TeamBarFromCenter, -barTop);
            }
            else
            {
                barRoot.anchorMin = barRoot.anchorMax = new Vector2(0.5f, 1f);
                barRoot.pivot = new Vector2(1f, 1f);
                barRoot.anchoredPosition = new Vector2(-BattleHudZones.TeamBarFromCenter, -barTop);
            }
            // 条总长 = 两端 inset + n×标准段长 + (n-1)×缝;装配期按上限段数预排骨架,
            // 运行时按实际人数重排条长与段位(BattleHud.TeamBars 同式,常量同源——改一处必改两处)。
            // 段宽向下取整:平涂段边缘落整格(分数宽会在色块边缘糊出抗锯齿带)。
            float segmentWidth = Mathf.Floor(BattleHudZones.TeamBarSegmentLength);
            float barWidth = 2f * BattleHudZones.SegmentInset + SegmentsPerTeam * segmentWidth
                + (SegmentsPerTeam - 1) * BattleHudZones.SegmentGap;
            barRoot.sizeDelta = new Vector2(barWidth, BattleHudZones.TeamBarHeight);

            // 槽底 = theme disabled 面 + 1px 墨边。
            var trough = barRoot.gameObject.AddComponent<Image>();
            trough.sprite = null;
            trough.color = PixelSkin.Theme.Disabled;
            trough.raycastTarget = false;
            AddPixelBorder(barRoot, 1f, PixelSkin.Ink);
            view.root = barRoot.gameObject;
            view.segmentRoot = barRoot;

            // 段：每单位一段，斜角像素条（1px 顶高光亮带 + 1px 底暗内影 + 白色受击残影）。
            view.segments = new BattleHud.UnitSegmentView[SegmentsPerTeam];
            for (int i = 0; i < SegmentsPerTeam; i++)
            {
                float x = BattleHudZones.SegmentInset + i * (segmentWidth + BattleHudZones.SegmentGap);
                RectTransform segment = UiKit.CreateRect("Segment_" + i, barRoot);
                segment.anchorMin = segment.anchorMax = new Vector2(0f, 0.5f);
                segment.pivot = new Vector2(0f, 0.5f);
                segment.sizeDelta = new Vector2(segmentWidth, BattleHudZones.TeamBarHeight - 2f);   // 上下各让 1 露槽
                segment.anchoredPosition = new Vector2(x, 0f);

                Image ghost = FlatFill("Ghost", segment, UiSkin.DamageGhost);
                Image fill = FlatFill("Fill", segment, UiSkin.TeamFill(teamIndex));
                AddBevelShading(fill.rectTransform);

                view.segments[i] = new BattleHud.UnitSegmentView
                {
                    root = segment.gameObject,
                    fill = fill,
                    ghost = ghost,
                };
            }

            // pips：条下一排 8×10 微型棋子轮廓小图标（存活 = 队色微型棋子 / 阵亡 = 「×」+ CanvasGroup 压暗）。
            float pipTop = barTop + BattleHudZones.TeamBarHeight + 4f;
            RectTransform pipRoot = UiKit.CreateRect("Pips_" + teamName, hudRoot);
            if (mirror)
            {
                pipRoot.anchorMin = pipRoot.anchorMax = new Vector2(0.5f, 1f);
                pipRoot.pivot = new Vector2(0f, 1f);
                pipRoot.anchoredPosition = new Vector2(BattleHudZones.TeamBarFromCenter, -pipTop);
            }
            else
            {
                pipRoot.anchorMin = pipRoot.anchorMax = new Vector2(0.5f, 1f);
                pipRoot.pivot = new Vector2(1f, 1f);
                pipRoot.anchoredPosition = new Vector2(-BattleHudZones.TeamBarFromCenter, -pipTop);
            }
            pipRoot.sizeDelta = new Vector2(
                SegmentsPerTeam * (BattleHudZones.PipSize + BattleHudZones.PipGap) - BattleHudZones.PipGap,
                BattleHudZones.PipHeight);
            view.pipRoot = pipRoot;

            view.pips = new BattleHud.UnitPipView[SegmentsPerTeam];
            for (int i = 0; i < SegmentsPerTeam; i++)
            {
                RectTransform pip = UiKit.CreateRect("Pip_" + i, pipRoot);
                pip.anchorMin = pip.anchorMax = new Vector2(0f, 0.5f);
                pip.pivot = new Vector2(0f, 0.5f);
                pip.sizeDelta = new Vector2(BattleHudZones.PipSize, BattleHudZones.PipHeight);
                pip.anchoredPosition = new Vector2(i * (BattleHudZones.PipSize + BattleHudZones.PipGap), 0f);

                Image frame = pip.gameObject.AddComponent<Image>();
                frame.sprite = null;
                frame.color = UiSkin.TeamFill(teamIndex);
                frame.raycastTarget = true;
                var pipButton = pip.gameObject.AddComponent<Button>();
                pipButton.transition = Selectable.Transition.None;
                pip.gameObject.AddComponent<CanvasGroup>();

                TextMeshProUGUI label = UiKit.CreateText("Label", pip, string.Empty,
                    UiSkin.Font.Tiny, TextAlignmentOptions.Center, PixelSkin.PaperWhite, font: null);
                label.enableWordWrapping = false;
                UiKit.Stretch(label.rectTransform);

                view.pips[i] = new BattleHud.UnitPipView
                {
                    root = pip.gameObject,
                    label = label,
                    frame = frame,
                    button = pipButton,
                };
            }

            return view;
        }

        static void AddBevelShading(RectTransform parent)
        {
            CreateEdgeStrip("BevelTop", parent, new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(0f, -1f), Vector2.zero, new Color(1f, 1f, 1f, 0.32f));
            CreateEdgeStrip("BevelBottom", parent, Vector2.zero, new Vector2(1f, 0f),
                Vector2.zero, new Vector2(0f, 1f), new Color(0f, 0f, 0f, 0.34f));
        }

        // ------------------------------------------------------------------
        // 中央斜角回合牌（紧贴小地图底缘等宽 10px 阵营斜角牌 + T01 像素数字）
        // ------------------------------------------------------------------

        static void BuildBadge(RectTransform minimapPanel, Result result)
        {
            Transform old = minimapPanel.Find("TurnBadge");
            if (old != null)
                Object.DestroyImmediate(old.gameObject);

            RectTransform bar = UiKit.CreateRect("TurnBadge", minimapPanel);
            bar.anchorMin = new Vector2(0f, 0f);
            bar.anchorMax = new Vector2(1f, 0f);
            bar.pivot = new Vector2(0.5f, 1f);
            bar.sizeDelta = new Vector2(0f, BattleHudZones.BadgeHeight);
            bar.anchoredPosition = new Vector2(0f, -BattleHudZones.TurnBarGap);

            result.badgeRing = bar.gameObject.AddComponent<Image>();
            result.badgeRing.sprite = null;
            result.badgeRing.color = UiSkin.TeamFill(0);
            result.badgeRing.raycastTarget = false;
            AddBevelShading(bar);
            AddPixelBorder(bar, 1f, PixelSkin.Ink);

            result.badgeText = UiKit.CreateText("TurnNumber", bar, "T01", UiSkin.Font.Tiny,
                TextAlignmentOptions.Center, PixelSkin.PaperWhite, font: null);
            result.badgeText.enableWordWrapping = false;
            result.badgeText.raycastTarget = false;
            UiKit.Stretch(result.badgeText.rectTransform);
        }

        static void AddPixelBorder(RectTransform parent, float thickness, Color color)
        {
            CreateEdgeStrip("BorderTop", parent, new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(0f, -thickness), Vector2.zero, color);
            CreateEdgeStrip("BorderBottom", parent, Vector2.zero, new Vector2(1f, 0f),
                Vector2.zero, new Vector2(0f, thickness), color);
            CreateEdgeStrip("BorderLeft", parent, Vector2.zero, new Vector2(0f, 1f),
                Vector2.zero, new Vector2(thickness, 0f), color);
            CreateEdgeStrip("BorderRight", parent, new Vector2(1f, 0f), Vector2.one,
                new Vector2(-thickness, 0f), Vector2.zero, color);
        }

        static void CreateEdgeStrip(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax,
            Vector2 offsetMin, Vector2 offsetMax, Color color)
        {
            RectTransform strip = UiKit.CreateRect(name, parent);
            strip.anchorMin = anchorMin;
            strip.anchorMax = anchorMax;
            strip.offsetMin = offsetMin;
            strip.offsetMax = offsetMax;
            Image img = strip.gameObject.AddComponent<Image>();
            img.sprite = null;
            img.color = color;
            img.raycastTarget = false;
        }

        /// <summary>建左侧 36×36 凹槽头像匣（内嵌 32×32 2D 像素棋子动态头像）。</summary>
        static PawnPortraitAnimator BuildPortraitBox(Transform panel, float x, float y)
        {
            float size = BattleHudZones.PortraitBoxSize;
            RectTransform box = UiKit.CreateRect("PortraitBox", panel);
            UiKit.PlaceTopLeft(box, x, y, new Vector2(size, size));

            var frame = box.gameObject.AddComponent<Image>();
            frame.sprite = PixelSkin.Sunken(false);
            frame.type = Image.Type.Sliced;
            frame.color = Color.white;
            frame.raycastTarget = false;

            RectTransform imgRect = UiKit.CreateRect("PortraitImage", box);
            UiKit.Stretch(imgRect);
            imgRect.offsetMin = new Vector2(2f, 2f);
            imgRect.offsetMax = new Vector2(-2f, -2f);
            var img = imgRect.gameObject.AddComponent<Image>();
            img.color = Color.white;
            img.preserveAspect = true;
            img.raycastTarget = false;

            var animator = imgRect.gameObject.AddComponent<PawnPortraitAnimator>();
            animator.BindImage(img);
            return animator;
        }

        // ------------------------------------------------------------------
        // 底部：紧凑战术指令坞（296×76，与 OperationPanel 同高零跳变）
        // ------------------------------------------------------------------

        static void BuildWeaponPanel(RectTransform hudRoot, TMP_FontAsset body,
            TMP_FontAsset secondary, Result result)
        {
            RectTransform panel = UiKit.CreatePanel("WeaponPanel", hudRoot,
                new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(BattleHudZones.Safe, BattleHudZones.Safe),
                new Vector2(BattleHudZones.WeaponPanelWidth, BattleHudZones.WeaponPanelHeight));
            result.weaponPanelRoot = panel.gameObject;
            UiKit.EnsureWindow(panel, PixelTone.Frame, UiStrings.BattleWeaponListTitle,
                body, UiSkin.Font.Body, helpButton: false, closeButton: false);
            float contentTop = UiKit.WindowContentTopOf(panel);   // 23
            float border = AseLayout.Px(AseLayout.WindowBorder);
            float rightEdge = BattleHudZones.WeaponPanelWidth - border;

            // ---- 左侧头像匣（36×36，32×32 2D 像素棋子动态头像）----
            result.weaponPortrait = BuildPortraitBox(panel, border, contentTop + 2f);
            float contentX = border + BattleHudZones.PortraitBoxSize + 4f;

            // ---- 上排：横排图标武器栏（只激活已拥有且可用武器，每格 28×28）+ 右侧跳跃/结束回合钮 ----
            float row1Y = contentTop + 1f;
            float endGoWidth = BattleHudZones.IconButtonWidth;
            float throwWidth = BattleHudZones.IconButtonWidth;
            float actionBlockWidth = endGoWidth + 2f + throwWidth;
            float weaponRowWidth = Mathf.Max(80f, rightEdge - actionBlockWidth - 4f - contentX);

            RectTransform weaponRow = UiKit.CreateRect("WeaponGrid", panel);
            UiKit.PlaceTopLeft(weaponRow, contentX, row1Y,
                new Vector2(weaponRowWidth, BattleHudZones.WeaponCellHeight));
            var hlg = weaponRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = BattleHudZones.WeaponCellGap;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = false;
            hlg.childControlHeight = false;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            var buttons = new Button[WeaponSlots];
            var frames = new Image[WeaponSlots];
            var ammoTexts = new TextMeshProUGUI[WeaponSlots];

            for (int i = 0; i < WeaponSlots; i++)
            {
                var id = (WeaponId)i;
                SketchButton button = SketchButton.Create(weaponRow, "WeaponCell_" + id,
                    new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero,
                    new Vector2(BattleHudZones.WeaponCell, BattleHudZones.WeaponCellHeight),
                    secondary, string.Empty, UiSkin.Font.Tiny);

                // 自绘像素武器图标占位（运行时由 BattleHud 赋对应 WeaponId 图标）。
                RectTransform iconRect = UiKit.CreateRect("WeaponIcon", button.transform);
                iconRect.anchorMin = iconRect.anchorMax = new Vector2(0.5f, 0.5f);
                iconRect.pivot = new Vector2(0.5f, 0.5f);
                iconRect.anchoredPosition = new Vector2(0f, 1f);
                iconRect.sizeDelta = new Vector2(20f, 20f);
                var iconImg = iconRect.gameObject.AddComponent<Image>();
                iconImg.color = Color.white;
                iconImg.preserveAspect = true;
                iconImg.raycastTarget = false;

                // 右下角余弹数角标。
                TextMeshProUGUI ammo = UiKit.CreateText("Ammo", button.transform, string.Empty,
                    UiSkin.Font.Tiny, TextAlignmentOptions.BottomRight, PixelSkin.PaperWhite, secondary);
                ammo.enableWordWrapping = false;
                ammo.raycastTarget = false;
                UiKit.Stretch(ammo.rectTransform);
                ammo.rectTransform.offsetMin = new Vector2(1f, 1f);
                ammo.rectTransform.offsetMax = new Vector2(-2f, -1f);

                buttons[i] = button;
                frames[i] = button.image;
                ammoTexts[i] = ammo;
            }

            result.weaponButtons = buttons;
            result.weaponFrames = frames;
            result.weaponAmmoTexts = ammoTexts;

            // 右侧紧凑行动图标钮（跳跃 + 结束回合）。
            float actionY = row1Y + Mathf.Floor((BattleHudZones.WeaponCellHeight - BattleHudZones.HudButtonHeight) * 0.5f);
            result.endGoButton = TopLeftIconButton("EndGoButton", panel, "flag_highlight",
                rightEdge - endGoWidth, actionY, new Vector2(endGoWidth, BattleHudZones.HudButtonHeight), body);
            result.throwSelfButton = TopLeftIconButton("ThrowSelfButton", panel, "tool_move",
                rightEdge - endGoWidth - 2f - throwWidth, actionY,
                new Vector2(throwWidth, BattleHudZones.HudButtonHeight), body);

            // ---- 下排：单位编号 + 斜角 HP 条 + 精简武器名/说明 ----
            float row2Y = row1Y + BattleHudZones.WeaponCellHeight + 3f;

            result.unitNameText = UiKit.CreateText("UnitName", panel, string.Empty, UiSkin.Font.Hint,
                TextAlignmentOptions.MidlineLeft, PixelSkin.PaperWhite, body);
            result.unitNameText.enableWordWrapping = false;
            UiKit.PlaceTopLeft(result.unitNameText.rectTransform, contentX, row2Y, new Vector2(46f, 12f));

            result.unitHpBar = BuildUnitHpBar(panel, contentX + 48f, row2Y);

            result.weaponNameText = UiKit.CreateText("WeaponName", panel, string.Empty, UiSkin.Font.Hint,
                TextAlignmentOptions.MidlineLeft, PixelSkin.LightOf(PixelTone.Primary), secondary);
            result.weaponNameText.enableWordWrapping = false;
            UiKit.PlaceTopLeft(result.weaponNameText.rectTransform, contentX + 122f, row2Y, new Vector2(56f, 12f));

            result.weaponDescText = UiKit.CreateText("WeaponDesc", panel, string.Empty, UiSkin.Font.Tiny,
                TextAlignmentOptions.MidlineLeft, UiSkin.WithAlpha(PixelSkin.PaperWhite, 0.72f), secondary);
            result.weaponDescText.enableWordWrapping = false;
            result.weaponDescText.overflowMode = TextOverflowModes.Ellipsis;
            UiKit.PlaceTopLeft(result.weaponDescText.rectTransform, contentX + 180f, row2Y,
                new Vector2(Mathf.Max(40f, rightEdge - (contentX + 180f)), 12f));
        }

        /// <summary>当前单位斜角 HP 条：sunken 凹槽 + 白 ghost + 斜角高光队色填充。</summary>
        static BattleHud.HpBarView BuildUnitHpBar(Transform panel, float x, float y)
        {
            RectTransform root = UiKit.CreateRect("UnitHp", panel);
            UiKit.PlaceTopLeft(root, x, y, new Vector2(70f, 12f));

            var track = root.gameObject.AddComponent<Image>();
            track.sprite = PixelSkin.Sunken(false);   // theme sunken（边框 3）
            track.type = Image.Type.Sliced;
            track.color = Color.white;
            track.raycastTarget = false;

            BattleHud.HpBarView view = new BattleHud.HpBarView { track = track };
            foreach (string layer in new[] { "Ghost", "Fill" })
            {
                Image fill = UiKit.CreateRect(layer, root).gameObject.AddComponent<Image>();
                fill.sprite = null;   // 素面 quad
                fill.color = layer == "Ghost" ? UiSkin.DamageGhost : UiSkin.TeamRed;
                fill.raycastTarget = false;
                UiKit.Stretch(fill.rectTransform);
                fill.rectTransform.offsetMin = new Vector2(3f, 3f);
                fill.rectTransform.offsetMax = new Vector2(-3f, -3f);
                if (layer == "Ghost")
                {
                    view.ghost = fill;
                }
                else
                {
                    AddBevelShading(fill.rectTransform);
                    view.fill = fill;
                }
            }
            return view;
        }

        /// <summary>theme 图标钮（原生 Aseprite 1:1 像素图标居中，零文本冗余）。</summary>
        static SketchButton CreateIconButton(string name, Transform parent, string aseIconId,
            Vector2 anchor, Vector2 pivot, Vector2 anchoredPosition, Vector2 size, TMP_FontAsset font)
        {
            SketchButton button = SketchButton.Create(parent, name, anchor, pivot, anchoredPosition, size,
                font, string.Empty, UiSkin.Font.Hud);
            Sprite iconSprite = PixelSkin.Ase(aseIconId);
            if (iconSprite != null)
            {
                RectTransform iconRect = UiKit.CreateRect("Icon", button.transform);
                iconRect.anchorMin = iconRect.anchorMax = new Vector2(0.5f, 0.5f);
                iconRect.pivot = new Vector2(0.5f, 0.5f);
                iconRect.anchoredPosition = Vector2.zero;
                Image icon = iconRect.gameObject.AddComponent<Image>();
                icon.sprite = iconSprite;
                icon.SetNativeSize();
                icon.color = Color.white;
                icon.raycastTarget = false;
            }
            return button;
        }

        static Button TopLeftIconButton(string name, Transform parent, string aseIconId,
            float x, float y, Vector2 size, TMP_FontAsset font)
        {
            SketchButton button = CreateIconButton(name, parent, aseIconId,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(x, -y), size, font);
            return button;
        }

        /// <summary>theme 文字钮，按面板内**左上坐标**摆放（ActionButton 建件后重锚顶左）。</summary>
        static Button TopLeftButton(string name, Transform parent, string label,
            float x, float y, Vector2 size, TMP_FontAsset font)
        {
            Button button = UiKit.ActionButton(name, parent, label, Vector2.zero, size, font);
            UiKit.PlaceTopLeft((RectTransform)button.transform, x, y, size);
            return button;
        }

        /// <summary>模态按钮贴合标签后再加宽（「文字贴边」：
        /// FitToLabel 的 ButtonPadX=8 两侧各 4 格在放大观感下贴边，模态按钮补到每侧 6 格）。</summary>
        static void FitToLabelPadded(Button button, float extraWidth)
        {
            UiKit.FitToLabel(button);
            RectTransform rect = (RectTransform)button.transform;
            rect.sizeDelta = new Vector2(rect.sizeDelta.x + extraWidth, rect.sizeDelta.y);
            var element = button.GetComponent<UnityEngine.UI.LayoutElement>();
            if (element != null)
            {
                element.preferredWidth += extraWidth;
                element.minWidth += extraWidth;
            }
        }

        // ------------------------------------------------------------------
        // 右侧操作提示（裸字）+ 右上状态钮
        // ------------------------------------------------------------------

        static void BuildStatusHints(RectTransform hudRoot, TMP_FontAsset secondary, Result result)
        {
            // 操作提示裸字（交互操作契约 §G2）——屏幕**右下角**靠相机竖排钮左侧的无底悬浮字，静态两行
            // 常驻（「左键选中 / 投掷 · 右键旋转」「WASD/中键平移 · 滚轮缩放」）：新玩家基础操作引导，
            // 不随交互状态刷新。贴底放，避开底部右下竖排相机钮与左下武器面板。
            result.sideHintText = UiKit.CreateText("SideHintText", hudRoot, UiStrings.BattleSideHint,
                UiSkin.Font.Hud, TextAlignmentOptions.BottomRight, PixelSkin.PaperWhite, secondary);
            result.sideHintText.enableWordWrapping = false;
            result.sideHintText.raycastTarget = false;   // 纯指示：矮画布下会压在底部按钮上，不能截点击
            var sideShadow = result.sideHintText.gameObject.AddComponent<Shadow>();
            sideShadow.effectColor = PixelSkin.Ink;
            sideShadow.effectDistance = new Vector2(1f, -1f);
            UiKit.SetAnchored(result.sideHintText.rectTransform, new Vector2(1f, 0f),
                new Vector2(BattleHudZones.SideHintWidth, BattleHudZones.SideHintHeight),
                new Vector2(-BattleHudZones.SideHintFromRight, BattleHudZones.Safe));

            // 右下角竖排纯相机图标钮（上 = 放大镜「远景」，下 = 准星「居中」）。
            float camBtnW = BattleHudZones.BottomCameraButtonWidth;
            float btnH = BattleHudZones.HudButtonHeight;
            float bottomY = BattleHudZones.BottomCameraButtonsFromBottom;
            result.centerButton = CreateIconButton("CenterButton", hudRoot, "cursor_crosshair",
                new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-BattleHudZones.BottomCameraButtonsFromRight, bottomY),
                new Vector2(camBtnW, btnH), secondary);

            result.overviewButton = CreateIconButton("OverviewButton", hudRoot, "tool_zoom",
                new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-BattleHudZones.BottomCameraButtonsFromRight,
                    bottomY + btnH + BattleHudZones.BottomCameraButtonsGap),
                new Vector2(camBtnW, btnH), secondary);
        }

        // ------------------------------------------------------------------
        // 操作 HUD（操作中态：图标 + 8格渐变槽 + 紧凑读数 + 像素状态徽标 + 发射/取消；与武器面板互斥）
        // ------------------------------------------------------------------

        static Sprite LoadOperationIcon(string fileName)
        {
            string path = "Assets/Art/Sprites/UI/OperationIcons/" + fileName + ".png";
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer != null
                && (importer.textureType != TextureImporterType.Sprite
                    || importer.filterMode != FilterMode.Point
                    || importer.textureCompression != TextureImporterCompression.Uncompressed))
            {
                PixelArtTextureRules.ApplySprite(importer, Vector4.zero);
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        static Image CreateOperationIconSlot(Transform parent, string name, float x, float y, Sprite sprite)
        {
            RectTransform rect = UiKit.CreateRect(name, parent);
            UiKit.PlaceTopLeft(rect, x, y,
                new Vector2(BattleHudZones.OperationIconSize, BattleHudZones.OperationIconSize));
            var img = rect.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.preserveAspect = true;
            img.color = Color.white;
            img.raycastTarget = false;
            return img;
        }

        /// <summary>
        /// 建操作面板。构建后即休眠（activeSelf=false）——操作中态由 BattleHud 弹出；
        /// 休眠件不参与防撞自检（与武器面板共用贴底位是设计意图，不是事故）。
        /// </summary>
        static void BuildOperationPanel(RectTransform hudRoot, TMP_FontAsset body, TMP_FontAsset secondary,
            Result result)
        {
            RectTransform panel = UiKit.CreatePanel("OperationPanel", hudRoot,
                new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(BattleHudZones.Safe, BattleHudZones.Safe),
                new Vector2(BattleHudZones.OperationPanelWidth, BattleHudZones.OperationPanelHeight));
            result.operationPanelRoot = panel.gameObject;
            UiKit.EnsureWindow(panel, PixelTone.Frame, UiStrings.BattleOperationTitle,
                body, UiSkin.Font.Body, helpButton: false, closeButton: false);
            float contentTop = UiKit.WindowContentTopOf(panel);
            float border = AseLayout.Px(AseLayout.WindowBorder);
            float iconSize = BattleHudZones.OperationIconSize;
            float rightEdge = BattleHudZones.OperationPanelWidth - border;

            // 窗体标题带直接承担「武器名 / 跳跃」，面板内容区不另占标题文字行。
            result.operationHeaderText = UiKit.TitleLabelOf(panel);
            result.operationStatusText = null;
            result.operationHintText = null;

            result.opDistanceSprite = LoadOperationIcon("op_distance");
            result.opAngleSprite = LoadOperationIcon("op_angle");
            result.opHeightSprite = LoadOperationIcon("op_height");
            result.opPowerSprite = LoadOperationIcon("op_power");
            result.opYawSprite = LoadOperationIcon("op_yaw");
            result.opStatusOkSprite = LoadOperationIcon("op_status_ok");
            result.opStatusBlockedSprite = LoadOperationIcon("op_status_blocked");
            result.opStatusClampedSprite = LoadOperationIcon("op_status_clamped");
            result.opStatusWaterSprite = LoadOperationIcon("op_status_water");

            // ---- 左侧常驻 36×36 头像匣（切至瞄准蓄力态），右侧原位展示操作读数，消除跳变 ----
            result.operationPortrait = BuildPortraitBox(panel, border, contentTop + 2f);
            float contentX = border + BattleHudZones.PortraitBoxSize + 4f;

            // ---- 首行：主图标 + 8 格断开斜角渐变长条 + 数值（xx.xm / xx%）+ 状态像素图标 ----
            float row1Y = contentTop + 1f;
            result.operationPrimaryIcon = CreateOperationIconSlot(panel, "PrimaryIcon",
                contentX, row1Y, result.opDistanceSprite);

            float gaugeX = contentX + iconSize + 2f;
            float gaugeY = row1Y + Mathf.Floor((BattleHudZones.OperationReadoutRowHeight - BattleHudZones.OperationGaugeSegHeight) * 0.5f);
            int segCount = BattleHudZones.OperationGaugeSegments;
            result.operationGaugeSegments = new Image[segCount];
            for (int i = 0; i < segCount; i++)
            {
                float sx = gaugeX + i * (BattleHudZones.OperationGaugeSegWidth + BattleHudZones.OperationGaugeSegGap);
                RectTransform cell = UiKit.CreateRect("GaugeSeg_" + i, panel);
                UiKit.PlaceTopLeft(cell, sx, gaugeY,
                    new Vector2(BattleHudZones.OperationGaugeSegWidth, BattleHudZones.OperationGaugeSegHeight));

                var cellFill = UiKit.CreateRect("Fill", cell).gameObject.AddComponent<Image>();
                cellFill.sprite = null;
                cellFill.color = new Color32(40, 42, 49, 255);
                cellFill.raycastTarget = false;
                UiKit.Stretch(cellFill.rectTransform);
                cellFill.rectTransform.offsetMin = new Vector2(1f, 1f);
                cellFill.rectTransform.offsetMax = new Vector2(-1f, -1f);
                AddBevelShading(cellFill.rectTransform);

                AddPixelBorder(cell, 1f, PixelSkin.Ink);
                result.operationGaugeSegments[i] = cellFill;
            }

            float gaugeEnd = gaugeX + segCount * BattleHudZones.OperationGaugeSegWidth
                + (segCount - 1) * BattleHudZones.OperationGaugeSegGap;
            result.powerReadoutText = CreateDynamicReadout(panel, "PowerReadout",
                gaugeEnd + 4f, row1Y, 44f, TextAlignmentOptions.MidlineLeft, secondary);
            result.operationStatusIcon = CreateOperationIconSlot(panel, "StatusIcon",
                rightEdge - iconSize, row1Y, result.opStatusOkSprite);

            // ---- 末行：副图标/数值（选点=高差；角度力度=仰角+方向）+ 右侧取消/确认钮 ----
            float row2Y = row1Y + BattleHudZones.OperationReadoutRowHeight + 4f;
            float iconY2 = row2Y + Mathf.Floor((BattleHudZones.HudButtonHeight - iconSize) * 0.5f);
            float textY2 = row2Y + Mathf.Floor((BattleHudZones.HudButtonHeight - BattleHudZones.OperationReadoutRowHeight) * 0.5f);

            result.operationSecondaryIcon = CreateOperationIconSlot(panel, "SecondaryIcon",
                contentX, iconY2, result.opHeightSprite);
            result.elevationReadoutText = CreateDynamicReadout(panel, "ElevationReadout",
                contentX + iconSize + 2f, textY2, 42f, TextAlignmentOptions.MidlineLeft, secondary);

            result.operationTertiaryIcon = CreateOperationIconSlot(panel, "TertiaryIcon",
                contentX + iconSize + 44f, iconY2, result.opYawSprite);
            result.yawReadoutText = CreateDynamicReadout(panel, "YawReadout",
                contentX + 2f * iconSize + 46f, textY2, 36f, TextAlignmentOptions.MidlineLeft, secondary);

            float confirmWidth = BattleHudZones.IconButtonWidth;
            float cancelWidth = BattleHudZones.IconButtonWidth;
            result.confirmOperationButton = TopLeftIconButton("ConfirmOperationButton", panel,
                "drop_pixels_ok",
                rightEdge - confirmWidth, row2Y, new Vector2(confirmWidth, BattleHudZones.HudButtonHeight), body);
            result.cancelOperationButton = TopLeftIconButton("CancelOperationButton", panel,
                "drop_pixels_cancel",
                rightEdge - confirmWidth - 2f - cancelWidth, row2Y,
                new Vector2(cancelWidth, BattleHudZones.HudButtonHeight), body);

            panel.gameObject.SetActive(false);
        }

        static TextMeshProUGUI CreateDynamicReadout(RectTransform panel, string name,
            float x, float y, float width, TextAlignmentOptions alignment, TMP_FontAsset font)
        {
            var value = UiKit.CreateText(name, panel, string.Empty, UiSkin.Font.Hint,
                alignment, PixelSkin.PaperWhite, font);
            value.enableWordWrapping = false;
            UiKit.PlaceTopLeft(value.rectTransform, x, y,
                new Vector2(width, BattleHudZones.OperationReadoutRowHeight));
            return value;
        }

        // ------------------------------------------------------------------
        // 模态层
        // ------------------------------------------------------------------

        /// <summary>暂停面板：Dim + 卡片 + 继续 / 再来一局 / 返回主菜单（三钮同宽纵排）。</summary>
        static void BuildPausePanel(RectTransform hudRoot, TMP_FontAsset title, TMP_FontAsset body,
            Result result)
        {
            UiKit.ModalView modal = UiKit.CreateModal("PausePanel", hudRoot, new Vector2(120f, 84f),
                title: UiStrings.BattlePauseTitle, titleFont: title, titleFontSize: UiSkin.Font.Body,
                closeButton: false);   // 隐藏 ≠ 取消暂停——恢复必须走「继续」按钮
            result.pausePanelRoot = modal.Root;
            result.pauseCard = modal.Card;

            // 流式内容（UiLayout）：三钮纵排（标题已上窗体标题带，不单独建横幅）——
            // 间距/内边距全 u 档，卡片内不手摆 y 坐标。
            // Flow 是卡片 VBox 的弹性子件（宽吃满内容区）；卡片高由 ContentSizeFitter 贴内容。
            RectTransform flow = UiKit.CreateRect("Flow", modal.Card);
            UiLayout.Flexible(flow.gameObject);
            UiLayout.VBox(flow, 2, UiPadding.Uniform(2), alignment: TextAnchor.MiddleCenter, controlHeights: true);

            // 三钮 = 文字贴合（按钮大小跟文字走，不统一最宽档）；纵排顺序即声明顺序。
            result.resumeButton = UiKit.ActionButton("ResumeButton", flow,
                UiStrings.BattleResume,
                Vector2.zero, new Vector2(35f, BattleHudZones.HudButtonHeight), body);
            FitToLabelPadded(result.resumeButton, 4f);
            result.pauseRestartButton = UiKit.ActionButton("PauseRestartButton", flow,
                UiStrings.BattleRestart,
                Vector2.zero, new Vector2(35f, BattleHudZones.HudButtonHeight), body);
            FitToLabelPadded(result.pauseRestartButton, 4f);
            result.pauseBackButton = UiKit.ActionButton("PauseBackButton", flow,
                UiStrings.BackToMainMenu,
                Vector2.zero, new Vector2(35f, BattleHudZones.HudButtonHeight), body);
            FitToLabelPadded(result.pauseBackButton, 4f);
        }

        /// <summary>结算面板（窗体标题带「战斗结算」）：窗内胜负大字 + 明细 + 再来一局 / 返回。</summary>
        static void BuildSettlementPanel(RectTransform hudRoot, TMP_FontAsset title, TMP_FontAsset secondary,
            Result result)
        {
            UiKit.ModalView modal = UiKit.CreateModal("SettlementPanel", hudRoot, new Vector2(200f, 140f),
                title: UiStrings.SettlementPanelTitle, titleFont: title, titleFontSize: UiSkin.Font.Body);
            result.settlementPanelRoot = modal.Root;
            result.settlementCard = modal.Card;

            // 流式内容：标题 / 明细 / 按钮行——VBox 声明顺序 = 视觉顺序，纵缝全 u 档。
            RectTransform flow = UiKit.CreateRect("Flow", modal.Card);
            UiLayout.Flexible(flow.gameObject);
            UiLayout.VBox(flow, 2, UiPadding.Uniform(2), alignment: TextAnchor.MiddleCenter, controlHeights: true);

            result.settlementTitleText = UiKit.CreateText("SettlementTitle", flow, string.Empty,
                UiSkin.Font.Banner, TextAlignmentOptions.Center, PixelSkin.LightOf(PixelTone.Primary), title);
            UiLayout.Element(result.settlementTitleText.gameObject, 160f, 16f);

            result.settlementLinesText = UiKit.CreateText("SettlementLines", flow, string.Empty,
                UiSkin.Font.Body, TextAlignmentOptions.Center, PixelSkin.Theme.Text, secondary);
            UiLayout.Element(result.settlementLinesText.gameObject, 160f, 56f);

            // 按钮行宽度要显式落到 RectTransform：VBox 只接管高度（childControlWidth=false），
            // 不写会保留默认宽，贴合文字后的两钮会被居中裁到行外。
            RectTransform actionRow = UiKit.CreateRect("Actions", flow);
            actionRow.sizeDelta = new Vector2(160f, BattleHudZones.HudButtonHeight);
            UiLayout.HStack(actionRow, 4, default(UiPadding), alignment: TextAnchor.MiddleCenter);
            result.settlementRestartButton = UiKit.ActionButton("SettlementRestartButton", actionRow,
                UiStrings.BattleRestart,
                Vector2.zero, new Vector2(30f, BattleHudZones.HudButtonHeight), secondary);
            FitToLabelPadded(result.settlementRestartButton, 4f);
            result.settlementBackButton = UiKit.ActionButton("SettlementBackButton", actionRow,
                UiStrings.SettlementBackToSelect,
                Vector2.zero, new Vector2(30f, BattleHudZones.HudButtonHeight), secondary);
            FitToLabelPadded(result.settlementBackButton, 4f);
        }

        /// <summary>返回确认弹窗（挂在 Canvas 直下压过全部元素）。</summary>
        static void BuildBackConfirm(Transform canvas, TMP_FontAsset body, Result result)
        {
            UiKit.ModalView modal = UiKit.CreateModal("BackConfirmDialog", canvas, new Vector2(160f, 68f),
                title: UiStrings.ConfirmTitle, titleFont: body, titleFontSize: UiSkin.Font.Body);
            result.confirmDialogRoot = modal.Root;
            result.confirmCard = modal.Card;

            // 流式内容：正文 + 按钮行（VBox 居中块，缝 3u）。
            RectTransform flow = UiKit.CreateRect("Flow", modal.Card);
            UiLayout.Flexible(flow.gameObject);
            UiLayout.VBox(flow, 3, UiPadding.Uniform(2), alignment: TextAnchor.MiddleCenter, controlHeights: true);

            result.confirmMessage = UiKit.CreateText("Message", flow, UiStrings.BackConfirm,
                UiSkin.Font.Section, TextAlignmentOptions.Center, PixelSkin.Theme.Text, body);
            // VBox 只接管高度（childControlWidth=false），宽度必须显式落到 RectTransform；
            // 只写 LayoutElement.preferredWidth 会保留 CreateRect 的 100px 默认宽——
            // 正文被压成三行、20px 高只够一行，字就压在按钮行上。
            result.confirmMessage.rectTransform.sizeDelta = new Vector2(134f, 32f);
            UiLayout.Element(result.confirmMessage.gameObject, 134f, 32f);

            RectTransform actionRow = UiKit.CreateRect("Actions", flow);
            actionRow.sizeDelta = new Vector2(134f, BattleHudZones.HudButtonHeight);
            UiLayout.HStack(actionRow, 4, default(UiPadding), alignment: TextAnchor.MiddleCenter);
            result.confirmOkButton = UiKit.ActionButton("OkButton", actionRow,
                UiStrings.Confirm,
                Vector2.zero, new Vector2(UiSkin.Px.ButtonWidth(UiStrings.Confirm), BattleHudZones.HudButtonHeight), body);
            FitToLabelPadded(result.confirmOkButton, 4f);
            result.confirmCancelButton = UiKit.ActionButton("CancelButton", actionRow,
                UiStrings.Cancel,
                Vector2.zero, new Vector2(UiSkin.Px.ButtonWidth(UiStrings.Cancel), BattleHudZones.HudButtonHeight), body);
            FitToLabelPadded(result.confirmCancelButton, 4f);
        }

        // ------------------------------------------------------------------
        // 小地图（顶部正中；窗体皮 + 内容子树：顶视底图 + 点位层）
        // ------------------------------------------------------------------

        /// <summary>
        /// 世界图窗内容子树：底图（RawImage，运行时由 <c>BattleMinimap</c> 贴顶视相机渲出的
        /// RenderTexture）+ 点位层（单位动态点 + 相机取景框）。
        ///
        /// 【内容区内缩】= window_with_title border（左/右 6、顶 17，<c>AseLayout</c> 同源）；
        /// 底 7 = border 6 + 1 px 取偶——底图 1 纹素 = 1 画布单位 = 1 艺术像素，
        /// 内容区两轴取偶避免点采样错半块。
        /// 面板尺寸在运行时由 <c>MinimapFramingRules</c> 按本关竞技场重设（初始 136×102 只是占位）。
        ///
        /// 【幂等】按名复用；<see cref="BuildMinimap"/>（HUD 重建）与
        /// <c>HudMinimapSceneSetup</c>（增量接线）共用本方法，两处不重复造子树。
        /// </summary>
        public static RectTransform EnsureMinimapContent(Transform panel)
        {
            RectTransform content = panel.Find(MinimapContentName) as RectTransform;
            if (content == null)
                content = UiKit.CreateRect(MinimapContentName, panel);
            content.anchorMin = Vector2.zero;
            content.anchorMax = Vector2.one;
            content.pivot = new Vector2(0.5f, 0.5f);
            content.offsetMin = new Vector2(6f, 7f);
            content.offsetMax = new Vector2(-6f, -7f);

            RectTransform topView = content.Find(MinimapTopViewName) as RectTransform;
            if (topView == null)
            {
                topView = UiKit.CreateRect(MinimapTopViewName, content);
                topView.gameObject.AddComponent<RawImage>();
            }
            topView.SetSiblingIndex(0);   // 底图在最下
            UiKit.Stretch(topView);
            var rawImage = topView.GetComponent<RawImage>();
            rawImage.raycastTarget = false;

            RectTransform dotLayer = content.Find(MinimapDotLayerName) as RectTransform;
            if (dotLayer == null)
                dotLayer = UiKit.CreateRect(MinimapDotLayerName, content);
            UiKit.Stretch(dotLayer);

            return content;
        }

        static RectTransform BuildMinimap(Transform canvas)
        {
            Transform existing = canvas.Find(MinimapPanelName);
            RectTransform panel = existing as RectTransform;
            if (panel == null)
                panel = UiKit.CreateRect(MinimapPanelName, canvas);

            // 顶部正中：锚点 x=0.5 + 位置 x=0（SetAnchored 以锚点为 pivot，横轴自动居中）。
            UiKit.SetAnchored(panel, new Vector2(0.5f, 1f), new Vector2(BattleHudZones.MinimapWidth, BattleHudZones.MinimapHeight),
                new Vector2(0f, -BattleHudZones.Safe));

            // 复用已有面板时清掉根 Image 与描边（外观件统一由 EnsurePanel 兜底——
            // 场景重存会洗组件）。
            var legacyImage = panel.GetComponent<Image>();
            if (legacyImage != null)
                Object.DestroyImmediate(legacyImage);
            var legacyOutline = panel.GetComponent<Outline>();
            if (legacyOutline != null)
                Object.DestroyImmediate(legacyOutline);

            // 旧内容残件（空窗暂态前的点位/瓦片/标题文字）整棵退场——
            // 旧 DotLayer 是 panel 直接子节点（现行结构里它在 MinimapContent 下，不撞名），
            // 再由 EnsureMinimapContent 按现行结构重建。
            Transform legacyDots = panel.Find("DotLayer");
            if (legacyDots != null)
                Object.DestroyImmediate(legacyDots.gameObject);
            Transform legacyCaption = panel.Find("MinimapCaption");
            if (legacyCaption != null)
                Object.DestroyImmediate(legacyCaption.gameObject);
            Transform legacyTitle = panel.Find("TitleLabel");
            if (legacyTitle != null)
                Object.DestroyImmediate(legacyTitle.gameObject);

            // 世界图容器 = 无标题细框（对称 7px 上下边距，取消标题条与「地图」二字）。
            UiKit.EnsurePanel(panel, PixelTone.Frame);

            EnsureMinimapContent(panel);
            return panel;
        }
    }
}
