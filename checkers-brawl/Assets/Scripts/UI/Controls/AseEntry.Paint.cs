// AseEntry 的绘制分片。
// 入口与契约见 AseEntry.cs。
// 职责：paintEntry 的底件/选区/正文/光标摆放。

using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using CheckersBrawl.UI.Skin;

namespace CheckersBrawl.UI.Controls
{
    public partial class AseEntry
    {
        // ==================================================================
        // 绘制（源 skin_theme.cpp:1357-1549 paintEntry/drawEntryText + 1915-1923 drawEntryCaret）
        // ==================================================================

        /// <summary>
        /// 复刻 paintEntry：sunken 底件按 hasFocus 换件（skin_theme.cpp:1381-1386）；
        /// 文本/选区/光标按 m_boxes 单一几何源摆放（drawEntryText/DrawEntryTextDelegate）。
        /// </summary>
        public void Refresh()
        {
            if (!Resolve())
                return;

            bool focus = HasFocus;
            if (_face != null)
                _face.sprite = PixelSkin.Sunken(focus);

            int th = TextHeight;
            int areaH = Mathf.RoundToInt(_textArea.rect.height);
            int textTop = Mathf.FloorToInt((areaH - th) / 2f);
            int scrollPx = _boxes.Count > 0
                ? Mathf.RoundToInt(_boxes[Mathf.Clamp(_scroll, 0, _boxes.Count - 1)].x)
                : 0;

            // ---- 选区（源 DrawEntryTextDelegate::preProcessChar 的 bg = colors.selected()）----
            EntryRange r = SelectedRange();
            bool hasSel = !r.IsEmpty;
            if (hasSel)
            {
                int from = Mathf.Clamp(r.from, 0, _boxes.Count - 1);
                int to = Mathf.Clamp(r.to, 0, _boxes.Count - 1);
                int x0 = Mathf.RoundToInt(_boxes[from].x) - scrollPx;
                int x1 = Mathf.RoundToInt(_boxes[to].x) - scrollPx;
                int sw = x1 - x0;

                UiKit.PlaceTopLeft(_selection.rectTransform, x0, textTop, new Vector2(sw, th));
                _selection.enabled = sw > 0;

                if (_darkClip != null)
                {
                    UiKit.PlaceTopLeft(_darkClip, x0, textTop, new Vector2(sw, th));
                    _darkClip.gameObject.SetActive(sw > 0);
                    // 暗色层与常态层同源排版：暗色层局部左缘 = -scroll - x0，
                    // 使其字形与常态层在文本区同一 x 上重合，仅被裁到选区窗口。
                    if (_darkLabel != null)
                        _darkLabel.rectTransform.anchoredPosition = new Vector2(-scrollPx - x0, 0f);
                }
            }
            else
            {
                _selection.enabled = false;
                if (_darkClip != null)
                    _darkClip.gameObject.SetActive(false);
            }

            // ---- 正文（源 colors.text()；placeholder 走 entrySuffix 色）----
            bool showPlaceholder = _text.Length == 0 && !_readonly && !string.IsNullOrEmpty(_placeholder);
            string display = showPlaceholder ? _placeholder : _text;

            // IME 组合串（预编辑）：源由 OS 原生画在 caret 处；本端自绘同位显示——
            // 定稿字符经 Input.inputString 进 InsertTypedChars 上屏（Unity 行为）
            string comp = focus && !showPlaceholder ? Input.compositionString : null;
            float compW = 0f;
            if (!string.IsNullOrEmpty(comp))
            {
                int insertAt = Mathf.Clamp(
                    _boxes[Mathf.Clamp(_caret, 0, _boxes.Count - 1)].from, 0, _text.Length);
                display = display.Insert(insertAt, comp);
                compW = _lightLabel.GetPreferredValues(comp, 4096f, 64f).x;
            }

            if (_lightLabel.text != display)
                _lightLabel.text = display;
            _lightLabel.color = showPlaceholder ? (Color)ColSuffix : (Color)ColText;
            _lightLabel.rectTransform.anchoredPosition = new Vector2(-scrollPx, 0f);

            if (_darkLabel != null)
            {
                if (_darkLabel.text != _text)
                    _darkLabel.text = _text;
                _darkLabel.color = ColSelectedText;
            }

            // ---- 光标（源 drawEntryCaret：state && focus && enabled；1 条 2px 宽竖线）----
            bool caretOn = IsCaretVisible && focus && IsEnabled;
            _caretQuad.enabled = caretOn;
            if (caretOn)
            {
                int idx = Mathf.Clamp(_caret, 0, _boxes.Count - 1);
                // 组合态光标停在预编辑串末尾（系统惯例）——box.x + 组合串实宽
                int cx = Mathf.RoundToInt((_boxes[idx].x + compW) * Scale.x) - scrollPx;
                int cy = textTop + th / 2 - CaretHeight / 2;
                UiKit.PlaceTopLeft(_caretQuad.rectTransform, cx, cy, new Vector2(CaretWidthPx, CaretHeight));
            }
        }
    }
}
