using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using CheckersBrawl.UI.Controls;
using CheckersBrawl.UI.Stick.Controls;

namespace CheckersBrawl.UI.Skin
{
    /// <summary>
    /// 游戏专用模块化 UI 拼装工厂（基于 <see cref="GameUiPart"/> / <see cref="GameUiStyle"/> 双风格九宫格）。
    ///
    /// 【定位】面向战斗 HUD、战利品/奖励弹窗、肉鸽跨格覆盖、工坊与详情卡等游戏界面，
    /// 提供开箱即用的复杂几何拼装件（双翼小地图、45° 阶梯坞、贴屏边/角坞、深凹武器槽、
    /// 四角括号、中空跨格框、四向尖嘴详情卡、语义彩键与分段血条）。
    ///
    /// 【像素纪律】所有贴图经 <see cref="AseUi.SetRawPart"/> 走统一出口：
    /// 固定尺寸件（如四向尖嘴）自动 <c>Image.Type.Simple</c>，九宫格件一律 <c>Image.Type.Sliced</c>，
    /// <c>pixelsPerUnitMultiplier = 1f</c>，<c>Image.color = Color.white</c>（禁止对烘焙斜面乘色），
    /// 尺寸与偏移按画布像素取整。本类触碰 UGUI，仅供 Unity 装配与运行时调用。
    /// </summary>
    public static class UiGameKit
    {
        /// <summary>45° 阶梯过渡桥件的固有像素宽度（与 <c>{gk|tk}_dock_step_bridge_*</c> 切片声明一致）。</summary>
        public const float StepBridgeWidth = 16f;

        /// <summary>45° 阶梯落差默认值（主台高与侧翼高之差，严格对齐桥件 10px 45° 斜坡）。</summary>
        public const float DefaultStepDrop = 10f;

        // ------------------------------------------------------------------
        // 底层挂皮与单件构建
        // ------------------------------------------------------------------

        /// <summary>给已有 Image 挂上游戏 UI 部件皮（自动区分九宫格件与固定尺寸件，ppum=1，禁乘色）。</summary>
        public static void ApplyPart(Image image, GameUiPart part, GameUiStyle style)
        {
            if (image == null)
                return;
            Image.Type imageType = GameUiCatalog.IsFixedSize(part) ? Image.Type.Simple : Image.Type.Sliced;
            AseUi.SetRawPart(image, GameUiCatalog.PartId(part, style), imageType);
        }

        /// <summary>使用 <see cref="PixelSkin.DefaultGameStyle"/> 给 Image 挂游戏 UI 部件皮。</summary>
        public static void ApplyPart(Image image, GameUiPart part)
        {
            ApplyPart(image, part, PixelSkin.DefaultGameStyle);
        }

        /// <summary>建一枚已挂皮的单件 Image（未设位置，由调用方决定锚点与落位）。</summary>
        public static Image CreatePart(string name, Transform parent, GameUiPart part, GameUiStyle style,
            Vector2 size, bool raycast = false)
        {
            RectTransform rect = UiKit.CreateRect(name, parent);
            rect.sizeDelta = RoundSize(size);
            var image = rect.gameObject.AddComponent<Image>();
            ApplyPart(image, part, style);
            image.raycastTarget = raycast;
            return image;
        }

        // ------------------------------------------------------------------
        // 1. 顶部战场 HUD（双翼小地图 + 下挂梯形回合牌 + 阵营回合横幅）
        // ------------------------------------------------------------------

        /// <summary>顶部双翼小地图拼装视图。</summary>
        public sealed class WingedMinimapView
        {
            public RectTransform Root;
            public Image LeftWing;
            public Image RightWing;
            public Image TurnPlaque;
            public TextMeshProUGUI TurnText;
            public Image MinimapFrame;
            /// <summary>小地图内部内容视口（已内缩 6px 避开重型框边）。</summary>
            public RectTransform MinimapViewport;
        }

        /// <summary>
        /// 建顶部双翼小地图组合头：左右斜切翼板咬进小地图左右缘 3px，下挂梯形回合牌咬进底缘 3px，
        /// 小地图重型主框最后绘制压住三条接缝。
        /// </summary>
        public static WingedMinimapView CreateWingedMinimapHeader(string name, Transform parent,
            GameUiStyle style, float minimapW = 112f, float minimapH = 76f,
            float wingW = 163f, float wingH = 36f, float plaqueW = 76f, float plaqueH = 18f,
            bool neutralWings = false, TMP_FontAsset font = null)
        {
            const float overlap = 3f;
            float mw = Mathf.Round(minimapW);
            float mh = Mathf.Round(minimapH);
            float ww = Mathf.Round(wingW);
            float wh = Mathf.Round(wingH);
            float pw = Mathf.Round(plaqueW);
            float ph = Mathf.Round(plaqueH);

            RectTransform root = UiKit.CreateRect(name, parent);
            UiKit.SetAnchored(root, new Vector2(0.5f, 1f),
                new Vector2(mw + (ww - overlap) * 2f, mh + ph - overlap), Vector2.zero);

            GameUiPart leftPart = neutralWings ? GameUiPart.WingLeftNeutral : GameUiPart.WingLeftRed;
            GameUiPart rightPart = neutralWings ? GameUiPart.WingRightNeutral : GameUiPart.WingRightBlue;

            Image leftWing = CreatePart("LeftWing", root, leftPart, style, new Vector2(ww, wh), raycast: true);
            RectTransform lwRect = leftWing.rectTransform;
            lwRect.anchorMin = lwRect.anchorMax = new Vector2(0.5f, 1f);
            lwRect.pivot = new Vector2(1f, 1f);
            lwRect.anchoredPosition = new Vector2(-Mathf.Round(mw * 0.5f) + overlap, -4f);

            Image rightWing = CreatePart("RightWing", root, rightPart, style, new Vector2(ww, wh), raycast: true);
            RectTransform rwRect = rightWing.rectTransform;
            rwRect.anchorMin = rwRect.anchorMax = new Vector2(0.5f, 1f);
            rwRect.pivot = new Vector2(0f, 1f);
            rwRect.anchoredPosition = new Vector2(Mathf.Round(mw * 0.5f) - overlap, -4f);

            Image plaque = CreatePart("TurnPlaque", root, GameUiPart.TurnPlaqueHanging, style,
                new Vector2(pw, ph), raycast: false);
            RectTransform pqRect = plaque.rectTransform;
            pqRect.anchorMin = pqRect.anchorMax = new Vector2(0.5f, 1f);
            pqRect.pivot = new Vector2(0.5f, 1f);
            pqRect.anchoredPosition = new Vector2(0f, -(mh - overlap));

            TextMeshProUGUI turnText = UiKit.CreateText("TurnText", plaque.transform, string.Empty,
                UiSkin.Font.Hint, TextAlignmentOptions.Center, PixelSkin.Theme.Selected, font, wrap: false);
            UiKit.Stretch(turnText.rectTransform, 2f);

            // 小地图主框置顶，干净压住左右翼板与下挂回合牌接缝
            Image frame = CreatePart("MinimapFrame", root, GameUiPart.MinimapFrame, style,
                new Vector2(mw, mh), raycast: true);
            RectTransform fmRect = frame.rectTransform;
            fmRect.anchorMin = fmRect.anchorMax = new Vector2(0.5f, 1f);
            fmRect.pivot = new Vector2(0.5f, 1f);
            fmRect.anchoredPosition = Vector2.zero;

            RectTransform viewport = UiKit.CreateRect("Viewport", frame.transform);
            UiKit.Stretch(viewport, 6f);

            return new WingedMinimapView
            {
                Root = root,
                LeftWing = leftWing,
                RightWing = rightWing,
                TurnPlaque = plaque,
                TurnText = turnText,
                MinimapFrame = frame,
                MinimapViewport = viewport,
            };
        }

        /// <summary>建阵营/公告回合横幅（<c>BannerRed</c> / <c>BannerBlue</c> / <c>BannerGold</c>）与居中文字。</summary>
        public static Image CreateTurnBanner(string name, Transform parent, GameUiPart bannerPart,
            GameUiStyle style, Vector2 size, string text = null, TMP_FontAsset font = null)
        {
            Image banner = CreatePart(name, parent, bannerPart, style, size, raycast: false);
            if (!string.IsNullOrEmpty(text))
            {
                Color textColor = bannerPart == GameUiPart.BannerGold
                    ? (Color)PixelSkin.Ink
                    : (Color)PixelSkin.Theme.TextSelected;
                TextMeshProUGUI label = UiKit.CreateText("Label", banner.transform, text,
                    UiSkin.Font.Hint, TextAlignmentOptions.Center, textColor, font, wrap: false);
                UiKit.Stretch(label.rectTransform, 4f);
            }
            return banner;
        }

        // ------------------------------------------------------------------
        // 2. 45° 阶梯主指令坞、贴屏边/角坞与上挂耳翼页签
        // ------------------------------------------------------------------

        /// <summary>无缝三段 45° 阶梯指令坞视图。</summary>
        public sealed class SteppedDockView
        {
            public RectTransform Root;
            public Image MainPlate;
            public Image StepBridge;
            public Image WingPlate;
            /// <summary>主控台内容安全区（内缩 6px）。</summary>
            public RectTransform MainContent;
            /// <summary>低矮侧翼内容安全区（内缩 6px）。</summary>
            public RectTransform WingContent;
        }

        /// <summary>
        /// 建无缝三段 45° 阶梯组合指令坞：
        /// 主台（<c>DockOpenRight/Left</c>）+ 16px 固定宽 45° 过渡桥（<c>DockStepBridgeRight/Left</c>）+
        /// 低矮侧翼（<c>DockWingRight/Left</c>），底边平齐、内部接缝完全融合。
        /// </summary>
        public static SteppedDockView CreateSteppedDock(string name, Transform parent, GameUiStyle style,
            float mainWidth, float wingWidth, float mainHeight = 84f,
            float stepDrop = DefaultStepDrop, bool mirroredLeft = false)
        {
            float mw = Mathf.Round(mainWidth);
            float ww = Mathf.Round(wingWidth);
            float mh = Mathf.Round(mainHeight);
            float wh = Mathf.Max(22f, Mathf.Round(mh - stepDrop));
            float totalW = mw + StepBridgeWidth + ww;

            RectTransform root = UiKit.CreateRect(name, parent);
            Vector2 anchor = mirroredLeft ? new Vector2(1f, 0f) : new Vector2(0f, 0f);
            UiKit.SetAnchored(root, anchor, new Vector2(totalW, mh), Vector2.zero);

            GameUiPart mainPart = mirroredLeft ? GameUiPart.DockOpenLeft : GameUiPart.DockOpenRight;
            GameUiPart bridgePart = mirroredLeft ? GameUiPart.DockStepBridgeLeft : GameUiPart.DockStepBridgeRight;
            GameUiPart wingPart = mirroredLeft ? GameUiPart.DockWingLeft : GameUiPart.DockWingRight;

            float mainX = mirroredLeft ? ww + StepBridgeWidth : 0f;
            float bridgeX = mirroredLeft ? ww : mw;
            float wingX = mirroredLeft ? 0f : mw + StepBridgeWidth;

            Image mainPlate = CreatePart("MainPlate", root, mainPart, style, new Vector2(mw, mh), raycast: true);
            UiKit.SetAnchored(mainPlate.rectTransform, Vector2.zero, new Vector2(mw, mh), new Vector2(mainX, 0f));

            Image bridge = CreatePart("StepBridge", root, bridgePart, style,
                new Vector2(StepBridgeWidth, mh), raycast: true);
            UiKit.SetAnchored(bridge.rectTransform, Vector2.zero,
                new Vector2(StepBridgeWidth, mh), new Vector2(bridgeX, 0f));

            Image wingPlate = CreatePart("WingPlate", root, wingPart, style, new Vector2(ww, wh), raycast: true);
            UiKit.SetAnchored(wingPlate.rectTransform, Vector2.zero, new Vector2(ww, wh), new Vector2(wingX, 0f));

            RectTransform mainContent = UiKit.CreateRect("MainContent", mainPlate.transform);
            UiKit.Stretch(mainContent, 6f);

            RectTransform wingContent = UiKit.CreateRect("WingContent", wingPlate.transform);
            UiKit.Stretch(wingContent, 6f);

            return new SteppedDockView
            {
                Root = root,
                MainPlate = mainPlate,
                StepBridge = bridge,
                WingPlate = wingPlate,
                MainContent = mainContent,
                WingContent = wingContent,
            };
        }

        /// <summary>
        /// 建贴屏边或贴屏角坞板（<c>DockCornerBottomLeft</c> / <c>DockCornerBottomRight</c> /
        /// <c>DockEdgeTop</c> / <c>DockEdgeBottom</c>），自动配置贴屏锚点与 pivot。
        /// </summary>
        public static Image CreateScreenDockedPanel(string name, Transform parent, GameUiPart dockPart,
            GameUiStyle style, Vector2 size)
        {
            Image panel = CreatePart(name, parent, dockPart, style, size, raycast: true);
            Vector2 anchor;
            switch (dockPart)
            {
                case GameUiPart.DockCornerBottomRight: anchor = new Vector2(1f, 0f); break;
                case GameUiPart.DockEdgeTop: anchor = new Vector2(0.5f, 1f); break;
                case GameUiPart.DockEdgeBottom: anchor = new Vector2(0.5f, 0f); break;
                default: anchor = new Vector2(0f, 0f); break;
            }
            UiKit.SetAnchored(panel.rectTransform, anchor, RoundSize(size), Vector2.zero);
            return panel;
        }

        /// <summary>建上挂耳翼页签按钮（绑定 <c>{gk|tk}_dock_tab</c> 样式，底缘贴合主坞顶边）。</summary>
        public static GameStyleButton CreateDockTab(string name, Transform parent, GameUiStyle style,
            string label, Vector2 size, TMP_FontAsset font = null, bool active = false)
        {
            GameStyleButton tab = GameStyleButton.Create(parent, name, GameUiCatalog.DockTabStyleId(style),
                new Vector2(0f, 1f), new Vector2(0f, 0f), Vector2.zero, RoundSize(size),
                font, label, UiSkin.Font.Hint, withLabel: true, horizontalPad: 6f);
            tab.Sticky = active;
            return tab;
        }

        // ------------------------------------------------------------------
        // 3. 深凹武器/物品槽、独立四角选择括号与数字角标胶囊
        // ------------------------------------------------------------------

        /// <summary>深凹武器/物品槽组合视图（含四态交互槽、品质角标、外扩四角选择框与右下角标胶囊）。</summary>
        public sealed class ItemSlotView
        {
            public RectTransform Root;
            public GameStyleButton Button;
            /// <summary>图标承载区（内缩 4px；图标由业务/武器系统挂载）。</summary>
            public RectTransform ContentArea;
            public Image TierOverlay;
            public Image SelectionBracket;
            public Image CounterPill;
            public TextMeshProUGUI CounterText;

            /// <summary>同步切换业务选中态（槽皮高亮 + 外扩四角支架显隐）。</summary>
            public void SetSelected(bool selected)
            {
                if (Button != null)
                    Button.Sticky = selected;
                if (SelectionBracket != null)
                    SelectionBracket.gameObject.SetActive(selected);
            }

            /// <summary>更新右下角数字角标文案（传 null/空串自动隐藏胶囊）。</summary>
            public void SetCounter(string text)
            {
                bool show = !string.IsNullOrEmpty(text);
                if (CounterPill != null)
                    CounterPill.gameObject.SetActive(show);
                if (CounterText != null && show)
                    CounterText.text = text;
            }
        }

        /// <summary>
        /// 建一枚完整深凹物品/武器槽：
        /// 底座走 <c>{gk|tk}_slot_button</c> 交互样式，支持可选品质角标覆盖层、外扩 2px 的
        /// 独立四角选择括号（默认隐藏）与右下角数字胶囊。
        /// </summary>
        public static ItemSlotView CreateItemSlot(string name, Transform parent, GameUiStyle style,
            Vector2 size, GameUiPart? tierPart = null, GameUiPart bracketPart = GameUiPart.BracketGold,
            bool createCounterPill = true, GameUiPart pillPart = GameUiPart.PillDark, TMP_FontAsset font = null)
        {
            Vector2 rounded = RoundSize(size);
            GameStyleButton button = GameStyleButton.Create(parent, name,
                GameUiCatalog.SlotButtonStyleId(style),
                new Vector2(0f, 1f), new Vector2(0f, 1f), Vector2.zero, rounded,
                font, label: null, fontSize: 0f, withLabel: false);

            RectTransform root = (RectTransform)button.transform;

            Image tierOverlay = null;
            if (tierPart.HasValue)
            {
                tierOverlay = CreatePart("TierOverlay", root, tierPart.Value, style, rounded, raycast: false);
                UiKit.Stretch(tierOverlay.rectTransform);
            }

            RectTransform content = UiKit.CreateRect("Content", root);
            UiKit.Stretch(content, 4f);

            Image bracket = CreatePart("SelectionBracket", root, bracketPart, style, rounded, raycast: false);
            RectTransform br = bracket.rectTransform;
            br.anchorMin = Vector2.zero;
            br.anchorMax = Vector2.one;
            br.pivot = new Vector2(0.5f, 0.5f);
            br.offsetMin = new Vector2(-2f, -2f);
            br.offsetMax = new Vector2(2f, 2f);
            bracket.gameObject.SetActive(false);

            Image pill = null;
            TextMeshProUGUI pillText = null;
            if (createCounterPill)
            {
                pill = CreateCounterPill("CounterPill", root, pillPart, style, new Vector2(18f, 10f), null, font);
                UiKit.SetAnchored(pill.rectTransform, new Vector2(1f, 0f), new Vector2(18f, 10f), Vector2.zero);
                pillText = pill.GetComponentInChildren<TextMeshProUGUI>(true);
                pill.gameObject.SetActive(false);
            }

            return new ItemSlotView
            {
                Root = root,
                Button = button,
                ContentArea = content,
                TierOverlay = tierOverlay,
                SelectionBracket = bracket,
                CounterPill = pill,
                CounterText = pillText,
            };
        }

        /// <summary>建紧凑数字角标胶囊（<c>PillDark</c> / <c>PillGold</c> / <c>PillRed</c> / <c>PillBlue</c>）。</summary>
        public static Image CreateCounterPill(string name, Transform parent, GameUiPart pillPart,
            GameUiStyle style, Vector2 size, string text = null, TMP_FontAsset font = null)
        {
            Image pill = CreatePart(name, parent, pillPart, style, size, raycast: false);
            Color textColor = pillPart == GameUiPart.PillGold
                ? (Color)PixelSkin.Ink
                : (Color)PixelSkin.Theme.TextSelected;
            TextMeshProUGUI label = UiKit.CreateText("Label", pill.transform, text ?? string.Empty,
                UiSkin.Font.Tiny, TextAlignmentOptions.Center, textColor, font, wrap: false);
            UiKit.Stretch(label.rectTransform, 1f);
            return pill;
        }

        // ------------------------------------------------------------------
        // 4. 肉鸽中空跨格框、卡片、游戏窗体与顶冠徽帽
        // ------------------------------------------------------------------

        /// <summary>建中空跨格覆盖框或端帽（默认不挡射线，直接罩在多格槽位上方）。</summary>
        public static Image CreateClampOverlay(string name, Transform parent, GameUiPart clampPart,
            GameUiStyle style, Vector2 size)
        {
            return CreatePart(name, parent, clampPart, style, size, raycast: false);
        }

        /// <summary>建战利品/三选一竖卡底板（顶部内置 15px 品质色带）。</summary>
        public static Image CreateLootCard(string name, Transform parent, GameUiPart cardPart,
            GameUiStyle style, Vector2 size)
        {
            return CreatePart(name, parent, cardPart, style, size, raycast: true);
        }

        /// <summary>建空投拾取横向飞卡底板。</summary>
        public static Image CreatePickupToast(string name, Transform parent, GameUiStyle style, Vector2 size)
        {
            return CreatePart(name, parent, GameUiPart.CardPickup, style, size, raycast: false);
        }

        /// <summary>升级游戏窗体视图（可选居中顶冠标徽帽）。</summary>
        public sealed class GameWindowView
        {
            public RectTransform Root;
            public Image Plate;
            public TextMeshProUGUI TitleLabel;
            public Image HeaderCrest;
            public TextMeshProUGUI CrestLabel;
            /// <summary>正文内容安全区（已避开顶部 16px 标题带与四周边框）。</summary>
            public RectTransform ContentArea;
        }

        /// <summary>
        /// 建游戏专用升级窗体（<c>WindowGame</c>）：
        /// Classic 呈双层暗槽顶带（可叠加 <c>HeaderCrestGold</c> 顶冠标徽帽），Tactical 自带不对称文件夹阶梯耳。
        /// </summary>
        public static GameWindowView CreateGameWindow(string name, Transform parent, GameUiStyle style,
            Vector2 size, string title = null, TMP_FontAsset font = null,
            bool withGoldCrest = false, string crestText = null, float crestWidth = 98f)
        {
            Vector2 rounded = RoundSize(size);
            RectTransform root = UiKit.CreateRect(name, parent);
            UiKit.SetAnchored(root, new Vector2(0.5f, 0.5f), rounded, Vector2.zero);

            Image plate = CreatePart("Plate", root, GameUiPart.WindowGame, style, rounded, raycast: true);
            UiKit.Stretch(plate.rectTransform);

            TextMeshProUGUI titleLabel = null;
            if (!string.IsNullOrEmpty(title))
            {
                titleLabel = UiKit.CreateText("TitleLabel", root, title,
                    UiSkin.Font.Hint, TextAlignmentOptions.Left, PixelSkin.Theme.Text, font, wrap: false);
                RectTransform tr = titleLabel.rectTransform;
                tr.anchorMin = new Vector2(0f, 1f);
                tr.anchorMax = new Vector2(1f, 1f);
                tr.pivot = new Vector2(0f, 1f);
                tr.offsetMin = new Vector2(8f, -16f);
                tr.offsetMax = new Vector2(-8f, -3f);
            }

            Image crest = null;
            TextMeshProUGUI crestLabel = null;
            if (withGoldCrest)
            {
                Vector2 cSize = new Vector2(Mathf.Round(crestWidth), 14f);
                crest = CreatePart("HeaderCrest", root, GameUiPart.HeaderCrestGold, style, cSize, raycast: false);
                UiKit.SetAnchored(crest.rectTransform, new Vector2(0.5f, 1f), cSize, new Vector2(0f, 10f));
                if (!string.IsNullOrEmpty(crestText))
                {
                    crestLabel = UiKit.CreateText("Label", crest.transform, crestText,
                        UiSkin.Font.Hint, TextAlignmentOptions.Center, PixelSkin.Ink, font, wrap: false);
                    UiKit.Stretch(crestLabel.rectTransform, 2f);
                }
            }

            RectTransform content = UiKit.CreateRect("Content", root);
            content.anchorMin = Vector2.zero;
            content.anchorMax = Vector2.one;
            content.pivot = new Vector2(0.5f, 0.5f);
            content.offsetMin = new Vector2(8f, 8f);
            content.offsetMax = new Vector2(-8f, -20f);

            return new GameWindowView
            {
                Root = root,
                Plate = plate,
                TitleLabel = titleLabel,
                HeaderCrest = crest,
                CrestLabel = crestLabel,
                ContentArea = content,
            };
        }

        // ------------------------------------------------------------------
        // 5. 深色战术详情卡 + 四向独立可滑移尖嘴
        // ------------------------------------------------------------------

        /// <summary>深色战术详情卡视图（含沿卡边自由滑移的四向独立尖嘴）。</summary>
        public sealed class TooltipCardView
        {
            public RectTransform Root;
            public Image Card;
            public Image Nub;
            public RectTransform ContentArea;
            public GameUiStyle Style;

            /// <summary>
            /// 设置尖嘴朝向与沿该边的像素偏移（Down/Up 为距左缘偏移；Left/Right 为距顶缘偏移）。
            /// 尖嘴向卡内咬合 2px 以消除拼接黑缝。
            /// </summary>
            public void SetNub(GameTooltipNubDirection direction, float offsetAlongEdge)
            {
                if (Nub == null)
                    return;
                ApplyPart(Nub, GameUiCatalog.TooltipNubPart(direction), Style);
                RectTransform nr = Nub.rectTransform;
                float off = Mathf.Round(offsetAlongEdge);
                const float bite = 2f;

                switch (direction)
                {
                    case GameTooltipNubDirection.Up:
                        nr.anchorMin = nr.anchorMax = new Vector2(0f, 1f);
                        nr.pivot = new Vector2(0.5f, 0f);
                        nr.sizeDelta = new Vector2(11f, 7f);
                        nr.anchoredPosition = new Vector2(off, -bite);
                        break;
                    case GameTooltipNubDirection.Left:
                        nr.anchorMin = nr.anchorMax = new Vector2(0f, 1f);
                        nr.pivot = new Vector2(1f, 0.5f);
                        nr.sizeDelta = new Vector2(7f, 11f);
                        nr.anchoredPosition = new Vector2(bite, -off);
                        break;
                    case GameTooltipNubDirection.Right:
                        nr.anchorMin = nr.anchorMax = new Vector2(1f, 1f);
                        nr.pivot = new Vector2(0f, 0.5f);
                        nr.sizeDelta = new Vector2(7f, 11f);
                        nr.anchoredPosition = new Vector2(-bite, -off);
                        break;
                    default:
                        nr.anchorMin = nr.anchorMax = new Vector2(0f, 0f);
                        nr.pivot = new Vector2(0.5f, 1f);
                        nr.sizeDelta = new Vector2(11f, 7f);
                        nr.anchoredPosition = new Vector2(off, bite);
                        break;
                }
            }
        }

        /// <summary>建深色战术 Tooltip 卡（<c>TooltipBlue/Gold/Red/Green</c>）与独立尖嘴。</summary>
        public static TooltipCardView CreateTacticalTooltip(string name, Transform parent, GameUiPart cardPart,
            GameUiStyle style, Vector2 size,
            GameTooltipNubDirection nubDirection = GameTooltipNubDirection.Down, float nubOffset = 48f)
        {
            Vector2 rounded = RoundSize(size);
            RectTransform root = UiKit.CreateRect(name, parent);
            root.sizeDelta = rounded;

            Image card = CreatePart("Card", root, cardPart, style, rounded, raycast: false);
            UiKit.Stretch(card.rectTransform);

            Image nub = CreatePart("Nub", root, GameUiCatalog.TooltipNubPart(nubDirection), style,
                new Vector2(11f, 7f), raycast: false);

            RectTransform content = UiKit.CreateRect("Content", root);
            UiKit.Stretch(content, 6f);

            var view = new TooltipCardView
            {
                Root = root,
                Card = card,
                Nub = nub,
                ContentArea = content,
                Style = style,
            };
            view.SetNub(nubDirection, nubOffset);
            return view;
        }

        // ------------------------------------------------------------------
        // 6. 四语义色游戏行动按钮
        // ------------------------------------------------------------------

        /// <summary>建游戏行动彩键（蓝/绿/红/金三态换图 + 禁用双层影子字）。</summary>
        public static GameStyleButton CreateGameButton(string name, Transform parent, GameButtonTone tone,
            GameUiStyle style, string label, Vector2 size, TMP_FontAsset font = null, float fontSize = 0f)
        {
            return GameStyleButton.Create(parent, name, GameUiCatalog.ButtonStyleId(tone, style),
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, RoundSize(size),
                font, label, fontSize > 0f ? fontSize : UiSkin.Font.Body,
                withLabel: true, horizontalPad: 6f);
        }

        // ------------------------------------------------------------------
        // 7. 斜切分段血条 / 能量条
        // ------------------------------------------------------------------

        /// <summary>斜切分段血条/能量条视图（支持扣血白色残影与均匀刻度齿）。</summary>
        public sealed class SegmentedBarView
        {
            public RectTransform Root;
            public Image Track;
            public RectTransform FillArea;
            public Image GhostFill;
            public Image Fill;
            public readonly List<Image> Ticks = new List<Image>();

            /// <summary>
            /// 按比例刷新当前填充与可选扣血残影宽（像素宽度取整，防止小数像素模糊）。
            /// </summary>
            public void SetRatio(float ratio, float ghostRatio = -1f)
            {
                float maxW = FillArea != null ? FillArea.rect.width : 0f;
                if (maxW <= 0f && Root != null)
                    maxW = Mathf.Max(0f, Root.sizeDelta.x - 6f);

                SetBarWidth(Fill, maxW, ratio);
                if (GhostFill != null)
                {
                    if (ghostRatio >= 0f)
                        SetBarWidth(GhostFill, maxW, ghostRatio);
                    else
                        GhostFill.gameObject.SetActive(false);
                }
            }

            static void SetBarWidth(Image bar, float maxWidth, float ratio)
            {
                if (bar == null)
                    return;
                float clamped = Mathf.Clamp01(ratio);
                float w = Mathf.Round(maxWidth * clamped);
                bool visible = w >= 1f;
                bar.gameObject.SetActive(visible);
                if (visible)
                {
                    RectTransform rt = bar.rectTransform;
                    rt.sizeDelta = new Vector2(w, rt.sizeDelta.y);
                }
            }
        }

        /// <summary>
        /// 建斜切血条/能量条（<c>BarTrack</c> 凹槽 + 可选 <c>BarFillGhost</c> 扣血残影 +
        /// <paramref name="fillPart"/> 填充条 + <paramref name="segments"/> 段内部分隔刻度齿）。
        /// </summary>
        public static SegmentedBarView CreateSegmentedBar(string name, Transform parent, GameUiPart fillPart,
            GameUiStyle style, Vector2 size, bool withGhostFill = true, int segments = 0)
        {
            Vector2 rounded = RoundSize(size);
            RectTransform root = UiKit.CreateRect(name, parent);
            root.sizeDelta = rounded;

            Image track = CreatePart("Track", root, GameUiPart.BarTrack, style, rounded, raycast: false);
            UiKit.Stretch(track.rectTransform);

            RectTransform fillArea = UiKit.CreateRect("FillArea", root);
            fillArea.anchorMin = Vector2.zero;
            fillArea.anchorMax = Vector2.one;
            fillArea.pivot = new Vector2(0f, 0.5f);
            fillArea.offsetMin = new Vector2(3f, 2f);
            fillArea.offsetMax = new Vector2(-3f, -2f);

            float innerW = Mathf.Max(0f, rounded.x - 6f);
            float innerH = Mathf.Max(2f, rounded.y - 4f);

            Image ghost = null;
            if (withGhostFill)
            {
                ghost = CreatePart("GhostFill", fillArea, GameUiPart.BarFillGhost, style,
                    new Vector2(innerW, innerH), raycast: false);
                UiKit.SetAnchored(ghost.rectTransform, new Vector2(0f, 0.5f),
                    new Vector2(innerW, innerH), Vector2.zero);
                ghost.gameObject.SetActive(false);
            }

            Image fill = CreatePart("Fill", fillArea, fillPart, style,
                new Vector2(innerW, innerH), raycast: false);
            UiKit.SetAnchored(fill.rectTransform, new Vector2(0f, 0.5f),
                new Vector2(innerW, innerH), Vector2.zero);

            var view = new SegmentedBarView
            {
                Root = root,
                Track = track,
                FillArea = fillArea,
                GhostFill = ghost,
                Fill = fill,
            };

            if (segments > 1 && innerW > 0f)
            {
                float tickH = Mathf.Max(4f, rounded.y - 2f);
                for (int i = 1; i < segments; i++)
                {
                    float tx = Mathf.Round(innerW * i / segments);
                    Image tick = CreatePart("Tick_" + i, fillArea, GameUiPart.BarTick, style,
                        new Vector2(2f, tickH), raycast: false);
                    UiKit.SetAnchored(tick.rectTransform, new Vector2(0f, 0.5f),
                        new Vector2(2f, tickH), new Vector2(tx, 0f));
                    view.Ticks.Add(tick);
                }
            }

            return view;
        }

        static Vector2 RoundSize(Vector2 size)
        {
            return new Vector2(Mathf.Round(size.x), Mathf.Round(size.y));
        }
    }
}
