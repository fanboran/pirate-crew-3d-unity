// AseDialogLoader 的叶子控件分片。
// 入口与契约见 AseDialogLoader.cs。
// 职责：标签 / 输入 / 勾选 / 下拉 / 按钮 / 分隔线的建件。

using System.Collections.Generic;
using System.Xml.Linq;
using CheckersBrawl.UI.Stick.Controls;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

using CheckersBrawl.UI.Controls;
using CheckersBrawl.UI.Skin;

namespace CheckersBrawl.UI.DebugUi
{
    public static partial class AseDialogLoader
    {
        static AwNode BuildSeparator(XElement el, RectTransform parent, BuildContext ctx)
        {
            string text = ctx.Text(el.Attribute("text")?.Value);
            bool hasText = !string.IsNullOrEmpty(text);
            // theme horizontal_separator：border=2；文字层 x=4 align left middle；
            // background-border part separator_horz（9×5 无切片 → calcWidgetMetrics 记入 iconHint）。
            float textW = hasText ? TextWidth(text) : 0f;
            float textH = hasText ? LineH : 0f;
            Vector2 hint = CalcHint(
                2, 2, 2, 2,   // borderHint = style border 2（applyOnlyDefinedBorders）
                0, 0, 0, 0,   // padding 0
                textW + 4f, textH, LEFT | MIDDLE,
                9f, 5f, CENTER | MIDDLE);

            if (hasText)
            {
                RectTransform host = UiKit.CreateRect("Sep", parent);
                UiLayout.Ignore(host.gameObject);
                float titleW = Mathf.Ceil(textW);
                var label = DebugWindowKit.Label(host, text, UiSkin.Font.Tiny,
                    PixelSkin.Theme.SeparatorLabel, TMPro.TextAlignmentOptions.Left);
                RectTransform lr = label.rectTransform;
                // style text x=4（theme.xml horizontal_separator），纵横中线对齐
                UiKit.SetAnchored(lr, new Vector2(0f, 0.5f), new Vector2(titleW + 2f, LineH),
                    new Vector2(4f, 0f));
                float lineX = 4f + titleW + 2f;
                RectTransform line = (RectTransform)SketchSeparator.Create(host, "Line",
                    new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                    new Vector2(lineX, 0f), new Vector2(100f, 1f),
                    SketchSeparator.Direction.Horizontal).transform;
                return new LeafNode
                {
                    Rect = host,
                    Hint = () => hint,
                    Resize = w => line.sizeDelta = new Vector2(Mathf.Max(1f, w - lineX), 1f),
                };
            }

            RectTransform lineHost = UiKit.CreateRect("SepLine", parent);
            UiLayout.Ignore(lineHost.gameObject);
            RectTransform plain = (RectTransform)SketchSeparator.Create(lineHost, "Line",
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(100f, 1f),
                SketchSeparator.Direction.Horizontal).transform;
            return new LeafNode
            {
                Rect = lineHost,
                Hint = () => hint,
                Resize = w => plain.sizeDelta = new Vector2(w, 1f),
            };
        }

        static AwNode BuildLabel(XElement el, RectTransform parent, BuildContext ctx)
        {
            string text = ctx.Text(el.Attribute("text")?.Value);
            var label = DebugWindowKit.Label(parent, text, UiSkin.Font.Tiny,
                PixelSkin.Theme.Text, TMPro.TextAlignmentOptions.Left);
            label.gameObject.name = "Label_" + (el.Attribute("id")?.Value ?? text);
            ctx.RegisterId(el.Attribute("id")?.Value, label);
            // theme label：padding=1，text align left；Widget::onSizeHint → calcWidgetMetrics。
            Vector2 hint = CalcHint(
                0, 0, 0, 0,
                1, 1, 1, 1,
                TextWidth(text), LineH, LEFT,
                0f, 0f, CENTER | MIDDLE);
            return new LeafNode
            {
                Rect = label.rectTransform,
                Hint = () => hint,
            };
        }

        static AwNode BuildEntry(XElement el, RectTransform parent, BuildContext ctx)
        {
            bool numeric = el.Name.LocalName == "expr";
            string suffix = Attr(el, "suffix");
            // entry.cpp:479-493：trailing = max(textLength(suffix), 2*caret.w)；
            // w = textLength("w") * min(maxsize,6) + trailing + border.width()，夹 400。
            int maxsize = numeric ? 1024 : IntAttr(el, "maxsize", 6);   // ExprEntry 默认 1024
            int chars = Mathf.Min(maxsize, 6);
            float borderW = PartBorder("sunken_normal").x + PartBorder("sunken_normal").z;
            float borderH = PartBorder("sunken_normal").y + PartBorder("sunken_normal").w;
            float suffixW = string.IsNullOrEmpty(suffix) ? 0f : TextWidth(suffix);
            float w = WChar * chars + Mathf.Max(suffixW, Caret2) + borderW;
            w = Mathf.Min(w, MaxEntryHintW);
            float h = LineH + borderH;

            TMP_InputField.ContentType type = numeric
                ? TMP_InputField.ContentType.IntegerNumber
                : TMP_InputField.ContentType.Standard;
            TMP_InputField field = AseWidgetKit.SunkenEntry(parent,
                el.Attribute("id")?.Value ?? "Entry", 0f, 0f, w, string.Empty, type, suffix);
            ctx.RegisterId(el.Attribute("id")?.Value, field);
            return new LeafNode
            {
                Rect = (RectTransform)field.transform,
                Hint = () => new Vector2(w, h),
            };
        }

        static AwNode BuildCheck(XElement el, RectTransform parent, BuildContext ctx)
        {
            string text = ctx.Text(el.Attribute("text")?.Value);
            Button check = AseWidgetKit.CheckRow(parent, text, 0f, 0f, false, null);
            ctx.RegisterId(el.Attribute("id")?.Value, check);
            // theme check_box：border=2；text align left middle x=14；icon check_normal 8×8 x=2。
            // calcWidgetMetrics：text/icon 横对齐相同 → w += max(textW+14, 8+2)；纵相同 → h += max(textH,8)。
            Vector2 hint = CalcHint(
                2, 2, 2, 2,
                0, 0, 0, 0,
                TextWidth(text) + 14f, LineH, LEFT | MIDDLE,
                10f, 8f, LEFT | MIDDLE);
            return new LeafNode
            {
                Rect = (RectTransform)check.transform,
                Hint = () => hint,
            };
        }

        static AwNode BuildCombobox(XElement el, RectTransform parent, BuildContext ctx)
        {
            var options = new List<string>();
            foreach (XElement li in el.Elements("listitem"))
                options.Add(ctx.Text(li.Attribute("text")?.Value));
            if (options.Count == 0)
                options.Add(string.Empty);
            // combobox.cpp:438-452 onSizeHint × entry.cpp:455-467 sizeHintWithText：
            // w = max(选项文字宽) + 2×光标宽(2px×2) + 词条边框宽 + 箭头钮宽，夹 kMaxWidthHintForEntry(400)。
            Vector4 cb = PartBorder("sunken2_normal");
            float maxTextW = 0f;
            foreach (string opt in options)
                maxTextW = Mathf.Max(maxTextW, TextWidth(opt));
            float w = Mathf.Min(maxTextW + 4f + cb.x + cb.z + AseComboBox.ButtonWidth, MaxEntryHintW);
            TextMeshProUGUI value = AseWidgetKit.ComboBox(parent,
                el.Attribute("id")?.Value ?? "Combo", 0f, 0f, w, options.ToArray(), 0);
            ctx.RegisterId(el.Attribute("id")?.Value, value);
            return new LeafNode
            {
                Rect = (RectTransform)value.transform.parent,
                Hint = () => new Vector2(w, LineH + cb.y + cb.w),   // 源：lineHeight + entry border().height()
            };
        }

        static AwNode BuildButton(XElement el, RectTransform parent, BuildContext ctx)
        {
            string text = ctx.Text(el.Attribute("text")?.Value);
            // theme button：border = button_normal 切片 4/4/4/6；text align center middle。
            Vector4 b = PartBorder("button_normal");
            Vector2 hint = CalcHint(b.x, b.w, b.z, b.y, 0, 0, 0, 0,
                TextWidth(text), LineH, CENTER | MIDDLE, 0f, 0f, CENTER | MIDDLE);
            var button = SketchButton.Create(parent, "Btn_" + text,
                Vector2.zero, Vector2.zero, Vector2.zero, hint,
                DebugWindowKit.HandFont, text, UiSkin.Font.Tiny);
            ctx.RegisterId(el.Attribute("id")?.Value, button);
            if (Attr(el, "closewindow") == "true")
            {
                RectTransform windowRoot = ctx.Window;
                button.onClick.AddListener(() => windowRoot.gameObject.SetActive(false));
            }
            return new LeafNode
            {
                Rect = (RectTransform)button.transform,
                Hint = () => hint,
            };
        }
    }
}
