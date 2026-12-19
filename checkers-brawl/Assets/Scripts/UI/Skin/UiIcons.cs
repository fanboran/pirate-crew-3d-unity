using System;
using System.Collections.Generic;
using CheckersBrawl.Roguelike;
using CheckersBrawl.UI.Stick.Controls;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CheckersBrawl.UI.Skin
{
    /// <summary>
    /// 全游戏像素 UI 图标的唯一加载与整像素排版入口（Resources/UI/Icons/*）。
    ///
    /// 【像素对齐铁律】
    ///   · 所有图标均为 1:1 原生整数像素（10 / 12 / 14 / 20），绝不分数缩放；
    ///   · theme.xml button 九宫格上切片 4 / 下切片 6，视觉亮面中心比几何中心高 1 画布格，
    ///     按钮内图标一律按 y = +1 对齐字区，与 FusionPixel12 汉字基线完全齐平；
    ///   · 所有图标 Image 均关 raycastTarget，绝不拦截按钮射线命中。
    /// </summary>
    public static class UiIcons
    {
        const string ResourcePrefix = "UI/Icons/";
        const string ButtonIconName = "ButtonIcon";
        const string GlyphIconName = "Icon";
        const string RowIconName = "RowIcon";

        /// <summary>按钮内图标与汉字的默认像素间距。</summary>
        public const int DefaultGap = 4;

        /// <summary>标准按钮内边距（每侧 6 格：4px 九宫格描边 + 2px 呼吸缝）。</summary>
        const int ButtonSideMargin = 6;

        /// <summary>theme button 上切片 4 / 下切片 6 → 视觉面中心较几何中心上偏 1 格。</summary>
        const float ButtonFaceOffsetY = 1f;

        static readonly Dictionary<string, Sprite> Cache = new Dictionary<string, Sprite>(StringComparer.Ordinal);

        /// <summary>按文件名（不含扩展名）从 Resources/UI/Icons/ 加载像素图标。</summary>
        public static Sprite Load(string key)
        {
            if (string.IsNullOrEmpty(key))
                return null;

            if (Cache.TryGetValue(key, out Sprite cached) && cached != null)
                return cached;

            Sprite loaded = Resources.Load<Sprite>(ResourcePrefix + key);
            if (loaded != null)
                Cache[key] = loaded;
            return loaded;
        }

        /// <summary>7 颗赌徒骰子的 20×20 像素静态图标。</summary>
        public static Sprite Die(DieKind kind)
        {
            switch (kind)
            {
                case DieKind.D4: return Load("die_d4");
                case DieKind.D6: return Load("die_d6");
                case DieKind.D8: return Load("die_d8");
                case DieKind.D10: return Load("die_d10");
                case DieKind.D12: return Load("die_d12");
                case DieKind.D20: return Load("die_d20");
                case DieKind.Percentile: return Load("die_percentile");
                default: return null;
            }
        }

        /// <summary>6 件单单位直挂物件的像素图标（small=true 取 12×12 行档，否则取 20×20 大格档）。</summary>
        public static Sprite Attachment(AttachmentId id, bool small = true)
        {
            string suffix = small ? "_12" : string.Empty;
            switch (id)
            {
                case AttachmentId.ArmorShell: return Load("att_armor_shell" + suffix);
                case AttachmentId.SpringBoots: return Load("att_spring_boots" + suffix);
                case AttachmentId.FirstAidKit: return Load("att_first_aid_kit" + suffix);
                case AttachmentId.SniperScope: return Load("att_sniper_scope" + suffix);
                case AttachmentId.BlastFuse: return Load("att_blast_fuse" + suffix);
                case AttachmentId.PersonalAnchor: return Load("att_personal_anchor" + suffix);
                default: return null;
            }
        }

        /// <summary>路线门节点类型图标（12×12）。</summary>
        public static Sprite Node(NodeType type)
        {
            switch (type)
            {
                case NodeType.Elite: return Load("ui_node_elite");
                case NodeType.Boss: return Load("ui_node_boss");
                case NodeType.Workshop: return Load("ui_workshop");
                default: return Load("ui_node_normal");
            }
        }

        // ------------------------------------------------------------------
        // 纯图标方钮（战斗行动钮 / 相机钮 / 确认取消 / 翻页箭头）
        // ------------------------------------------------------------------

        /// <summary>
        /// 给纯图标按钮装配居中 1:1 像素图标（默认沿 theme button 视觉面中心上偏 +1 格）。
        /// 幂等：复用同名 Icon 孩子，替换旧 Aseprite 占位图标。
        /// </summary>
        public static Image SetButtonGlyph(Button button, string iconKey, int size, float offsetY = ButtonFaceOffsetY)
        {
            if (button == null)
                return null;

            Sprite sprite = Load(iconKey);
            if (sprite == null)
                return null;

            TextMeshProUGUI label = SketchButton.LabelOf(button);
            if (label != null)
                label.text = string.Empty;

            Transform shadow = button.transform.Find("LabelShadow");
            if (shadow != null)
                shadow.gameObject.SetActive(false);

            Transform existing = button.transform.Find(GlyphIconName);
            RectTransform iconRect = existing != null
                ? (RectTransform)existing
                : UiKit.CreateRect(GlyphIconName, button.transform);

            iconRect.anchorMin = iconRect.anchorMax = new Vector2(0.5f, 0.5f);
            iconRect.pivot = new Vector2(0.5f, 0.5f);
            iconRect.sizeDelta = new Vector2(size, size);
            iconRect.anchoredPosition = new Vector2(0f, Mathf.Round(offsetY));

            Image image = iconRect.GetComponent<Image>();
            if (image == null)
                image = iconRect.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.type = Image.Type.Simple;
            image.preserveAspect = true;
            image.color = Color.white;
            image.raycastTarget = false;
            return image;
        }

        // ------------------------------------------------------------------
        // 带文字按钮的图标 + 文字整像素对齐
        // ------------------------------------------------------------------

        /// <summary>估算像素字文本的整数渲染宽度（兼顾未激活态 TMP 测不到宽的兜底）。</summary>
        public static int EstimateTextWidth(TextMeshProUGUI label)
        {
            if (label == null)
                return 0;

            string text = label.text;
            if (string.IsNullOrEmpty(text))
                return 0;

            int fontSize = Mathf.Max(8, Mathf.RoundToInt(label.fontSize > 0f ? label.fontSize : UiSkin.Font.Body));
            float approx = 0f;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == ' ')
                    approx += fontSize * 0.45f;
                else if (c < 0x80)
                    approx += fontSize * 0.58f;
                else
                    approx += fontSize;
            }

            float measured = 0f;
            if (label.font != null)
            {
                Vector2 pref = label.GetPreferredValues(text);
                if (pref.x > 0.5f && pref.x < 2048f)
                    measured = pref.x;
            }

            return Mathf.CeilToInt(Mathf.Max(approx, measured));
        }

        /// <summary>计算「图标 + 间距 + 文字」按钮所需最小偶数宽度。</summary>
        public static int MinButtonWidthWithIcon(TextMeshProUGUI label, int iconSize = 12, int gap = DefaultGap)
        {
            int raw = ButtonSideMargin * 2 + iconSize + gap + EstimateTextWidth(label);
            // 向上取偶，避免中心锚按钮落半格相位。
            return ((raw + 1) / 2) * 2;
        }

        /// <summary>
        /// 为带文字按钮装配左侧 1:1 像素图标，并将 [图标 + 间距 + 文字] 整体落到按钮内整数格：
        ///   · expandToFit=true 时自动扩宽过窄按钮（并同步 LayoutElement），杜绝图标挤字；
        ///   · fixedStartX >= 0 时按指定左起点对齐（用于纵排菜单整列图标成直线）；
        ///   · 按钮被极端压窄装不下时自动隐藏图标并居中文字，保住文字可读性。
        /// </summary>
        public static Image ApplyButtonIcon(Button button, string iconKey, int iconSize = 12,
            int gap = DefaultGap, bool expandToFit = true, int fixedStartX = -1)
        {
            if (button == null)
                return null;

            Sprite sprite = Load(iconKey);
            TextMeshProUGUI label = SketchButton.LabelOf(button);
            RectTransform btnRect = (RectTransform)button.transform;

            if (sprite == null || label == null)
                return null;

            int textW = EstimateTextWidth(label);
            int minW = MinButtonWidthWithIcon(label, iconSize, gap);
            float currentW = btnRect.sizeDelta.x > 1f ? btnRect.sizeDelta.x : btnRect.rect.width;

            if (expandToFit && currentW < minW)
            {
                currentW = minW;
                btnRect.sizeDelta = new Vector2(currentW, btnRect.sizeDelta.y);
                var element = button.GetComponent<LayoutElement>();
                if (element != null)
                {
                    element.minWidth = Mathf.Max(element.minWidth, currentW);
                    element.preferredWidth = Mathf.Max(element.preferredWidth, currentW);
                }
            }

            int btnW = Mathf.RoundToInt(currentW);
            int contentW = iconSize + gap + textW;

            Transform existing = button.transform.Find(ButtonIconName);
            RectTransform iconRect = existing != null
                ? (RectTransform)existing
                : UiKit.CreateRect(ButtonIconName, button.transform);

            Image image = iconRect.GetComponent<Image>();
            if (image == null)
                image = iconRect.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.type = Image.Type.Simple;
            image.preserveAspect = true;
            image.color = Color.white;
            image.raycastTarget = false;

            // 极端窄按钮（如开发版紧凑双列）装不下图标+字时隐藏图标保住文字。
            if (btnW < contentW + 8)
            {
                iconRect.gameObject.SetActive(false);
                ApplyLabelBox(button, label, TextAlignmentOptions.Center, 4f, 4f);
                return image;
            }

            iconRect.gameObject.SetActive(true);
            int startX = fixedStartX >= 0
                ? Mathf.Clamp(fixedStartX, ButtonSideMargin, Mathf.Max(ButtonSideMargin, btnW - contentW - ButtonSideMargin))
                : Mathf.FloorToInt((btnW - contentW) * 0.5f);

            iconRect.anchorMin = iconRect.anchorMax = new Vector2(0f, 0.5f);
            iconRect.pivot = new Vector2(0f, 0.5f);
            iconRect.sizeDelta = new Vector2(iconSize, iconSize);
            iconRect.anchoredPosition = new Vector2(startX, ButtonFaceOffsetY);

            int textLeft = startX + iconSize + gap;
            ApplyLabelBox(button, label, TextAlignmentOptions.Left, textLeft, 4f);
            return image;
        }

        /// <summary>
        /// 为同一纵列的多个按钮按统一列宽与统一图标左起点对齐：
        /// 使整列图标排成一条笔直纵线、文字整齐左齐，同时整体视觉居中于按钮内。
        /// </summary>
        public static void AlignButtonColumn(IReadOnlyList<Button> buttons, IReadOnlyList<string> iconKeys,
            int iconSize = 12, int gap = DefaultGap, bool equalizeWidth = false)
        {
            if (buttons == null || iconKeys == null)
                return;

            int count = Mathf.Min(buttons.Count, iconKeys.Count);
            int maxTextW = 0;
            int maxBtnW = 0;
            for (int i = 0; i < count; i++)
            {
                Button b = buttons[i];
                if (b == null || !b.gameObject.activeSelf)
                    continue;
                TextMeshProUGUI label = SketchButton.LabelOf(b);
                int tw = EstimateTextWidth(label);
                if (tw > maxTextW)
                    maxTextW = tw;
                var rt = (RectTransform)b.transform;
                int bw = Mathf.RoundToInt(rt.sizeDelta.x > 1f ? rt.sizeDelta.x : rt.rect.width);
                int need = MinButtonWidthWithIcon(label, iconSize, gap);
                if (equalizeWidth)
                    bw = Mathf.Max(bw, need);
                if (bw > maxBtnW)
                    maxBtnW = bw;
            }

            if (equalizeWidth && maxBtnW > 0)
            {
                maxBtnW = ((maxBtnW + 1) / 2) * 2;
                for (int i = 0; i < count; i++)
                {
                    Button b = buttons[i];
                    if (b == null || !b.gameObject.activeSelf)
                        continue;
                    var rt = (RectTransform)b.transform;
                    rt.sizeDelta = new Vector2(maxBtnW, rt.sizeDelta.y);
                    var el = b.GetComponent<LayoutElement>();
                    if (el != null)
                    {
                        el.minWidth = maxBtnW;
                        el.preferredWidth = maxBtnW;
                    }
                }
            }

            int sharedBlockW = iconSize + gap + maxTextW;
            for (int i = 0; i < count; i++)
            {
                Button b = buttons[i];
                if (b == null || !b.gameObject.activeSelf)
                    continue;
                var rt = (RectTransform)b.transform;
                int bw = Mathf.RoundToInt(rt.sizeDelta.x > 1f ? rt.sizeDelta.x : rt.rect.width);
                int colStart = bw >= sharedBlockW + ButtonSideMargin * 2
                    ? Mathf.FloorToInt((bw - sharedBlockW) * 0.5f)
                    : -1;
                ApplyButtonIcon(b, iconKeys[i], iconSize, gap, expandToFit: equalizeWidth, fixedStartX: colStart);
            }
        }

        static void ApplyLabelBox(Button button, TextMeshProUGUI label, TextAlignmentOptions align,
            float leftPad, float rightPad)
        {
            label.alignment = align;
            label.enableWordWrapping = false;
            RectTransform rt = label.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(Mathf.Round(leftPad), 3f);
            rt.offsetMax = new Vector2(-Mathf.Round(rightPad), -1f);

            Transform shadowTf = button.transform.Find("LabelShadow");
            if (shadowTf != null && shadowTf.TryGetComponent(out TextMeshProUGUI shadow))
            {
                shadow.alignment = align;
                shadow.enableWordWrapping = false;
                RectTransform srt = shadow.rectTransform;
                srt.anchorMin = Vector2.zero;
                srt.anchorMax = Vector2.one;
                srt.pivot = new Vector2(0.5f, 0.5f);
                srt.offsetMin = rt.offsetMin + new Vector2(1f, -1f);
                srt.offsetMax = rt.offsetMax + new Vector2(1f, -1f);
            }
        }

        // ------------------------------------------------------------------
        // 列表行 / 设置行前缀图标
        // ------------------------------------------------------------------

        /// <summary>
        /// 在 HorizontalLayoutGroup 列表行首插入 1:1 像素图标（位于文本前、不吃拉伸）。
        /// </summary>
        public static Image AttachRowIcon(RectTransform row, string iconKey, int size = 12)
        {
            if (row == null)
                return null;

            Sprite sprite = Load(iconKey);
            if (sprite == null)
                return null;

            Transform existing = row.Find(RowIconName);
            RectTransform rect = existing != null
                ? (RectTransform)existing
                : UiKit.CreateRect(RowIconName, row);

            rect.sizeDelta = new Vector2(size, size);
            var element = rect.GetComponent<LayoutElement>();
            if (element == null)
                element = rect.gameObject.AddComponent<LayoutElement>();
            element.minWidth = element.preferredWidth = size;
            element.minHeight = element.preferredHeight = size;
            element.flexibleWidth = 0f;
            element.flexibleHeight = 0f;

            Image image = rect.GetComponent<Image>();
            if (image == null)
                image = rect.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.type = Image.Type.Simple;
            image.preserveAspect = true;
            image.color = Color.white;
            image.raycastTarget = false;

            // 确保图标位于行内 Label 之前（焦点框与装饰条均已 ignoreLayout）。
            Transform label = row.Find("Label");
            if (label != null)
                rect.SetSiblingIndex(label.GetSiblingIndex());

            if (row.TryGetComponent(out HorizontalLayoutGroup flow))
            {
                if (flow.spacing > 5f)
                    flow.spacing = 5f;
                if (flow.padding.left < 4)
                    flow.padding = new RectOffset(4, flow.padding.right, flow.padding.top, flow.padding.bottom);
            }

            return image;
        }

        /// <summary>
        /// 按水平按钮行内实际激活子按钮的宽度与布局间距重算行容器偶数宽度，
        /// 防止带图标扩宽按钮后被水平组挤出容器或偏心。
        /// </summary>
        public static float FitHorizontalButtonRow(RectTransform row, float minWidth = 0f, float maxWidth = 0f)
        {
            if (row == null)
                return 0f;

            float gap = 8f;
            float pad = 0f;
            if (row.TryGetComponent(out HorizontalLayoutGroup layout))
            {
                gap = layout.spacing;
                pad = layout.padding.left + layout.padding.right;
            }

            int activeCount = 0;
            float total = pad;
            for (int i = 0; i < row.childCount; i++)
            {
                Transform child = row.GetChild(i);
                if (!child.gameObject.activeSelf)
                    continue;
                if (child.TryGetComponent(out LayoutElement el) && el.ignoreLayout)
                    continue;

                var rt = child as RectTransform;
                float w = rt != null && rt.sizeDelta.x > 1f ? rt.sizeDelta.x : (rt != null ? rt.rect.width : 0f);
                if (el != null && el.preferredWidth > w)
                    w = el.preferredWidth;
                total += w;
                activeCount++;
            }

            if (activeCount > 1)
                total += gap * (activeCount - 1);

            float target = Mathf.Max(minWidth, total);
            if (maxWidth > 0f)
                target = Mathf.Min(target, maxWidth);
            target = Mathf.Ceil(target * 0.5f) * 2f;
            row.sizeDelta = new Vector2(target, row.sizeDelta.y);
            return target;
        }

        /// <summary>在固定定位容器（如设置行 / 分组行）中按左侧整像素坐标放置图标。</summary>
        public static Image PlaceFixedLeftIcon(RectTransform parent, string name, string iconKey,
            float leftX, int size = 12, float offsetY = 0f)
        {
            if (parent == null)
                return null;

            Sprite sprite = Load(iconKey);
            if (sprite == null)
                return null;

            Transform existing = parent.Find(name);
            RectTransform rect = existing != null
                ? (RectTransform)existing
                : UiKit.CreateRect(name, parent);

            rect.anchorMin = rect.anchorMax = new Vector2(0f, 0.5f);
            rect.pivot = new Vector2(0f, 0.5f);
            rect.sizeDelta = new Vector2(size, size);
            rect.anchoredPosition = new Vector2(Mathf.Round(leftX), Mathf.Round(offsetY));

            Image image = rect.GetComponent<Image>();
            if (image == null)
                image = rect.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.type = Image.Type.Simple;
            image.preserveAspect = true;
            image.color = Color.white;
            image.raycastTarget = false;
            return image;
        }
    }
}
