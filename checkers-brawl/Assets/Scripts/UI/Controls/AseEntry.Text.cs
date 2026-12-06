// AseEntry 的文本与字符盒分片。
// 入口与契约见 AseEntry.cs。
// 职责：字符盒重算、caret/选区语义与文本尺寸查询。

using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CheckersBrawl.UI.Controls
{
    public partial class AseEntry
    {
        // ==================================================================
        // 文本与字符盒（源 entry.cpp:203-224 / 506-514 / 903-931）
        // ==================================================================

        public void SetText(string value)
        {
            _text = value ?? string.Empty;
            RecalcCharBoxes(_text);

            // 源 onSetText（entry.cpp:506-514）：caret 越界回夹
            int textlen = LastCaretPos();
            if (_caret > textlen) _caret = textlen;
            if (_caret < 0) _caret = 0;
            _scroll = Mathf.Clamp(_scroll, 0, textlen);

            SyncToField();
            Refresh();
        }

        /// <summary>源 <c>lastCaretPos()</c>（entry.cpp:124-127）= boxes.size()-1。</summary>
        public int LastCaretPos() => _boxes.Count - 1;

        /// <summary>
        /// 源 <c>recalcCharBoxes()</c>（entry.cpp:903-931）：重建每个字符的盒 + 末尾
        /// 哨兵盒（宽 = 光标宽）。源用 text shaper 的 charBounds；本端取 TMP 的
        /// characterInfo.xAdvance 累加，语义同为「标量游标位置 + 前进宽」。
        /// </summary>
        void RecalcCharBoxes(string text)
        {
            _boxes.Clear();
            float x = 0f;
            if (_lightLabel != null)
            {
                _lightLabel.text = text;
                _lightLabel.ForceMeshUpdate();
                TMP_TextInfo info = _lightLabel.textInfo;
                int n = text.Length;
                if (!string.IsNullOrEmpty(text) && info != null && info.characterCount >= n)
                {
                    for (int i = 0; i < n; i++)
                    {
                        // 【顶点制】字的左右 = TMP 实渲染顶点（含字距/字偶调整）。
                        // 不用 xAdvance 累加——它不含 characterSpacing，位图字档下每字
                        // 比实际渲染宽，光标越走越偏右（「前进距离比文字长」的元凶）。
                        float l = info.characterInfo[i].bottomLeft.x;
                        float r = info.characterInfo[i].bottomRight.x;
                        if (r <= l) r = l + _fontSize;   // 不可见/零宽字符兜底
                        _boxes.Add(new CharBox
                        {
                            // 【提案/待定】codepoint 存的是 UTF-16 code unit 不是完整码点：
                            // 代理对（emoji 等增补平面字符）会拆成两个字符盒（光标/选词按
                            // 半格走）；是否改按码点建盒待定。
                            codepoint = text[i],
                            from = i,
                            to = i + 1,
                            x = l,
                            width = r - l,
                        });
                        x = r;
                    }
                }
                else if (!string.IsNullOrEmpty(text))
                {
                    // TMP 信息缺失（字体没烘/rich 索引错位）时的均匀兜底，避免空盒。
                    for (int i = 0; i < n; i++)
                    {
                        _boxes.Add(new CharBox
                        {
                            codepoint = text[i], from = i, to = i + 1,
                            x = x, width = _fontSize,
                        });
                        x += _fontSize;
                    }
                }
            }

            // 末位哨兵盒（entry.cpp:924-930）
            _boxes.Add(new CharBox
            {
                codepoint = 0,
                from = text.Length,
                to = text.Length,
                x = x,
                width = CaretWidthPx,
            });
        }

        int CodeAt(int i)
        {
            if (i < 0 || i >= _boxes.Count) return 0;
            return _boxes[i].codepoint;
        }

        /// <summary>源 <c>is_word_char()</c>（entry.cpp:46-49）：非空白、非标点符号。</summary>
        protected static bool IsWordChar(int ch)
        {
            if (ch == 0) return false;
            char c = (char)ch;
            return !char.IsWhiteSpace(c) && !char.IsPunctuation(c) && !char.IsSymbol(c);
        }

        // ==================================================================
        // caret / selection（源 entry.cpp:109-224）
        // ==================================================================

        /// <summary>源 <c>setCaretPos()</c>（entry.cpp:138-173）：夹取 + 双向滚动 + 起表。</summary>
        public void SetCaretPos(int pos)
        {
            int textlen = LastCaretPos();
            _caret = Mathf.Clamp(pos, 0, textlen);
            _scroll = Mathf.Clamp(_scroll, 0, textlen);

            if (_caret < _scroll)
            {
                _scroll = _caret;                                   // 向后滚
            }
            else if (_caret > _scroll)
            {
                int xLimit = TextBoundsWidth;                       // 源 bounds.x2()
                while (_caret > _scroll)
                {
                    float visible = _boxes[_caret].x - _boxes[_scroll].x;
                    int x = Mathf.RoundToInt(visible * Scale.x) + CaretWidthPx;
                    if (x < xLimit) break;
                    ++_scroll;                                      // 向前滚
                }
            }

            if (ShouldStartTimer(HasFocus))
                StartTimer();
            _state = true;
            Refresh();
        }

        public void SetCaretToEnd()
        {
            int end = LastCaretPos();
            SelectText(end, end);
        }

        /// <summary>源 <c>selectText()</c>（entry.cpp:181-190）：to&lt;0 表示「到末尾」。</summary>
        public void SelectText(int from, int to)
        {
            int end = LastCaretPos();
            _select = from;
            SetCaretPos(from);
            SetCaretPos((to >= 0) ? to : end + to + 1);
            Refresh();
        }

        public void SelectAllText() { SelectText(0, -1); }

        public void DeselectText() { _select = -1; Refresh(); }

        /// <summary>源 <c>selectedRange()</c>（entry.cpp:213-224）。</summary>
        public EntryRange SelectedRange()
        {
            EntryRange r = new EntryRange(-1, -1);
            if (_select >= 0 && _caret != _select)
            {
                r.from = Mathf.Min(_caret, _select);
                r.to = Mathf.Max(_caret, _select);
                r.from = Mathf.Clamp(r.from, 0, Mathf.Max(0, _boxes.Count - 1));
                r.to = Mathf.Clamp(r.to, 0, _boxes.Count);
            }
            return r;
        }

        /// <summary>源 <c>selectedText()</c>（entry.cpp:203-211）。</summary>
        public string SelectedText()
        {
            EntryRange r = SelectedRange();
            if (!r.IsEmpty)
                return _text.Substring(_boxes[r.from].from, _boxes[r.to - 1].to - _boxes[r.from].from);
            return string.Empty;
        }

        public void ShowCaret()
        {
            _hidden = false;
            if (ShouldStartTimer(HasFocus)) StartTimer();
            Refresh();
        }

        public void HideCaret()
        {
            _hidden = true;
            StopTimer();
            Refresh();
        }

        /// <summary>源 <c>getEntryThemeInfo()</c>（entry.cpp:246-256）。</summary>
        public void GetEntryThemeInfo(out int scroll, out int caret, out bool caretVisible, out EntryRange range)
        {
            scroll = _scroll;
            caret = _caret;
            caretVisible = !_hidden && _state;
            range = SelectedRange();
        }

        /// <summary>源 <c>nodeTextBounds</c> 替身：文本区（clientBounds 内缩 border）。</summary>
        public Rect GetEntryTextBounds()
        {
            if (_textArea == null) return new Rect(0f, 0f, 0f, TextHeight);
            int th = TextHeight;
            float h = _textArea.rect.height;
            return new Rect(0f, Mathf.FloorToInt((h - th) / 2f), TextBoundsWidth, th);
        }

        int TextBoundsWidth => _textArea != null ? Mathf.RoundToInt(_textArea.rect.width) : 0;

        /// <summary>源 <c>textHeight()</c> = 字体行高（单行）。</summary>
        public int TextHeight
        {
            get
            {
                if (_lightLabel != null && _lightLabel.font != null)
                {
                    var fi = _lightLabel.font.faceInfo;
                    float ps = fi.pointSize > 0.0001f ? fi.pointSize : _lightLabel.fontSize;
                    float h = fi.lineHeight * (_lightLabel.fontSize / ps);
                    if (h > 0.1f) return Mathf.Max(1, Mathf.RoundToInt(h));
                }
                return Mathf.Max(1, _fontSize);
            }
        }

        /// <summary>源 getCaretSize()（skin_theme.cpp:1311-1314）位图字分支：h = textHeight + 2。</summary>
        public int CaretHeight => TextHeight + 2;   // 2*guiscale，本端 guiscale=1
    }
}
