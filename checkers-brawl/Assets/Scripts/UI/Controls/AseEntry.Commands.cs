// AseEntry 的编辑命令执行分片。
// 入口与契约见 AseEntry.cs。
// 职责：onExecuteCmd 全分支、词移动与剪贴板。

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
        // 命令执行（源 entry.cpp:580-792 onExecuteCmd 逐分支）
        // ==================================================================

        /// <summary>源 <c>onExecuteCmd</c>（entry.cpp:580-792）。</summary>
        protected virtual void ExecuteCmd(Cmd cmd, int unicodeChar, bool expandSelection)
        {
            string text = _text;
            EntryRange range = SelectedRange();

            // 【已知性能债·Debug 工具】一条命令可能多次 RecalcCharBoxes（Paste 最多 3 次：
            // 删选区/插入/超限裁剪后各一次，每次都 ForceMeshUpdate）——合并重算要动中间态
            // 盒表语义，Debug 工具不优化，行为保持与源 entry.cpp 对齐。
            switch (cmd)
            {
                case Cmd.NoOp:
                    break;

                case Cmd.InsertChar:
                    if (!range.IsEmpty)
                    {
                        DeleteRange(range, ref text);
                        RecalcCharBoxes(text);
                        SetCaretPos(_caret);
                    }
                    if (LastCaretPos() < _maxsize)
                    {
                        int oldnboxes = _boxes.Count;
                        text = text.Insert(_boxes[_caret].from, ((char)unicodeChar).ToString());
                        RecalcCharBoxes(text);
                        int delta = _boxes.Count - oldnboxes;
                        _caret += delta;
                    }
                    _select = -1;
                    break;

                case Cmd.PrevChar:
                case Cmd.PrevWord:
                    if (expandSelection) { if (_select < 0) _select = _caret; }
                    else _select = -1;
                    if (cmd == Cmd.PrevWord) BackwardWord();
                    else if (_caret > 0) _caret--;
                    break;

                case Cmd.NextChar:
                case Cmd.NextWord:
                    if (expandSelection) { if (_select < 0) _select = _caret; }
                    else _select = -1;
                    if (cmd == Cmd.NextWord) ForwardWord();
                    else if (_caret < text.Length) _caret++;
                    break;

                case Cmd.BegOfLine:
                case Cmd.BegOfFile:
                    if (expandSelection) { if (_select < 0) _select = _caret; }
                    else _select = -1;
                    _caret = 0;
                    break;

                case Cmd.EndOfLine:
                case Cmd.EndOfFile:
                    if (expandSelection) { if (_select < 0) _select = _caret; }
                    else _select = -1;
                    _caret = LastCaretPos();
                    break;

                case Cmd.DeleteNextChar:
                case Cmd.Cut:
                    if (!range.IsEmpty)
                    {
                        if (cmd == Cmd.Cut && HasValidSelection())
                            SetClipboard(SelectedText());
                        DeleteRange(range, ref text);
                    }
                    else if (_caret < text.Length)
                    {
                        text = text.Remove(_boxes[_caret].from, _boxes[_caret].to - _boxes[_caret].from);
                    }
                    _select = -1;
                    break;

                case Cmd.Paste:
                {
                    string clip = GetClipboard();
                    if (!string.IsNullOrEmpty(clip))
                    {
                        if (!range.IsEmpty)
                        {
                            DeleteRange(range, ref text);
                            _select = -1;
                        }
                        RecalcCharBoxes(text);
                        int oldBoxes = _boxes.Count;
                        text = text.Insert(_boxes[_caret].from, clip);
                        RecalcCharBoxes(text);
                        if (LastCaretPos() > _maxsize)
                        {
                            text = text.Remove(_boxes[_maxsize].from,
                                text.Length - _boxes[_maxsize].from);
                            RecalcCharBoxes(text);
                        }
                        int newBoxes = _boxes.Count;
                        SetCaretPos(_caret + (newBoxes - oldBoxes));
                    }
                    break;
                }

                case Cmd.Copy:
                    if (!range.IsEmpty)
                        SetClipboard(SelectedText());
                    break;

                case Cmd.DeletePrevChar:
                    if (!range.IsEmpty)
                    {
                        DeleteRange(range, ref text);
                    }
                    else if (_caret > 0)
                    {
                        --_caret;
                        text = text.Remove(_boxes[_caret].from, _boxes[_caret].to - _boxes[_caret].from);
                    }
                    _select = -1;
                    break;

                case Cmd.DeletePrevWord:
                    _select = _caret;
                    BackwardWord();
                    if (_caret < _select)
                        text = text.Remove(_boxes[_caret].from,
                            _boxes[_select - 1].to - _boxes[_caret].from);
                    _select = -1;
                    break;

                case Cmd.DeleteNextWord:
                    _select = _caret;
                    ForwardWord();
                    if (_caret > _select)
                    {
                        text = text.Remove(_boxes[_select].from,
                            _boxes[_caret].to - _boxes[_select].from);
                        _caret = _select;
                    }
                    _select = -1;
                    break;

                case Cmd.DeleteToEndOfLine:
                    text = text.Remove(_boxes[_caret].from);
                    break;

                case Cmd.SelectAll:
                    SelectAllText();
                    break;
            }

            if (text != _text)
            {
                SetText(text);
                OnChange();
            }

            SetCaretPos(_caret);
            Refresh();
        }

        /// <summary>源 <c>deleteRange()</c>（entry.cpp:938-942）。</summary>
        void DeleteRange(EntryRange range, ref string text)
        {
            text = text.Remove(_boxes[range.from].from,
                _boxes[range.to - 1].to - _boxes[range.from].from);
            _caret = range.from;
        }

        /// <summary>源 <c>forwardWord()</c>（entry.cpp:794-807）。</summary>
        void ForwardWord()
        {
            int textlen = LastCaretPos();
            for (; _caret < textlen; ++_caret)
                if (IsWordChar(CodeAt(_caret))) break;
            for (; _caret < textlen; ++_caret)
                if (!IsWordChar(CodeAt(_caret))) break;
        }

        /// <summary>源 <c>backwardWord()</c>（entry.cpp:809-825）。</summary>
        void BackwardWord()
        {
            for (--_caret; _caret >= 0; --_caret)
                if (IsWordChar(CodeAt(_caret))) break;
            for (; _caret >= 0; --_caret)
            {
                if (!IsWordChar(CodeAt(_caret))) { ++_caret; break; }
            }
            if (_caret < 0) _caret = 0;
        }

        /// <summary>源 <c>wordRange()</c>（entry.cpp:827-860）。</summary>
        EntryRange WordRange(int pos)
        {
            int last = LastCaretPos();
            pos = Mathf.Clamp(pos, 0, last);
            int i, j;
            i = j = pos;

            if (IsWordChar(CodeAt(pos)))
            {
                for (; i >= 0; --i) if (!IsWordChar(CodeAt(i))) break;
                ++i;
                for (; j <= last; ++j) if (!IsWordChar(CodeAt(j))) break;
            }
            else
            {
                for (; i >= 0; --i) if (IsWordChar(CodeAt(i))) break;
                ++i;
                for (; j <= last; ++j) if (IsWordChar(CodeAt(j))) break;
            }
            return new EntryRange(i, j);
        }

        /// <summary>源 <c>isPosInSelection()</c>（entry.cpp:862-865）。</summary>
        bool IsPosInSelection(int pos)
        {
            return pos >= Mathf.Min(_caret, _select) && pos <= Mathf.Max(_caret, _select);
        }

        /// <summary>源 <c>onChange()</c> → <c>Change()</c>（entry.cpp:528-531）。</summary>
        protected virtual void OnChange()
        {
            Change?.Invoke();
        }

        // ==================================================================
        // 剪贴板（源 set_clipboard_text/get_clipboard_text）
        // ==================================================================

        protected static string GetClipboard()
        {
            try { return GUIUtility.systemCopyBuffer ?? string.Empty; }
            catch (Exception) { return string.Empty; }
        }

        protected static void SetClipboard(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            try { GUIUtility.systemCopyBuffer = text; }
            catch (Exception) { /* 无系统剪贴板环境忽略 */ }
        }
    }
}
