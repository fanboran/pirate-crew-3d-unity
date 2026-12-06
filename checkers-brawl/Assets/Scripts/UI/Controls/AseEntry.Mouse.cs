// AseEntry 的鼠标交互分片。
// 入口与契约见 AseEntry.cs。
// 职责：指针按下/拖拽/抬起与鼠标定位 caret。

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
        // 鼠标（源 entry.cpp:357-448）
        // ==================================================================

        /// <summary>
        /// 源 kMouseDownMessage（entry.cpp:357-365）+ fallthrough 到 move：
        /// captureMouse → 清 m_selecting_words → 定位 caret。
        /// 双击（entry.cpp:432-441）→ 选词；三击 → 全选（非源扩展，单行「选行」= 全选）。
        /// </summary>
        public virtual void OnPointerDown(PointerEventData eventData)
        {
            if (!Resolve() || !IsEnabled)
                return;

            RequestFocus();
            eventData.useDragThreshold = false;   // 源 capture 后每个 move 都跟手，无 UGUI 死区
            _dragging = true;

            if (!_selectingWords.IsEmpty)
                _selectingWords.Reset();

            if (eventData.button == PointerEventData.InputButton.Right)
            {
                ApplyMouse(eventData, true);
                return;
            }

            int clicks = eventData.clickCount;
            if (clicks >= 3)
            {
                SelectAllText();
                return;
            }
            if (clicks == 2)
            {
                // 源 kDoubleClickMessage（entry.cpp:432-441）
                _selectingWords = WordRange(_caret);
                SelectText(_selectingWords.from, _selectingWords.to);
                return;
            }

            ApplyMouse(eventData, true);
        }

        /// <summary>源 kMouseMoveMessage with capture（entry.cpp:367-410）。</summary>
        public virtual void OnDrag(PointerEventData eventData)
        {
            ApplyMouse(eventData, false);
            eventData.Use();
        }

        public virtual void OnBeginDrag(PointerEventData eventData) { }

        /// <summary>源 kMouseUpMessage（entry.cpp:414-430）：释放 capture；右键锁选区。</summary>
        public virtual void OnPointerUp(PointerEventData eventData)
        {
            ReleaseMouse(eventData);
        }

        public virtual void OnEndDrag(PointerEventData eventData)
        {
            ReleaseMouse(eventData);
        }

        void ReleaseMouse(PointerEventData eventData)
        {
            if (!Resolve() || !_dragging)
                return;
            _dragging = false;
            if (!_selectingWords.IsEmpty)
                _selectingWords.Reset();

            if (eventData != null && eventData.button == PointerEventData.InputButton.Right)
            {
                // 源：kFocusEnter 会清 m_lock_selection，右键抬起再置 true 锁住选区。
                _lockSelection = true;
                // 源 showEditPopupMenu(display, pos)（textcmd.cpp:108-144）未移植（登记偏差）
                RequestFocus();
            }
        }

        /// <summary>源 kMouseDown/kMouseMove 的共用定位逻辑（entry.cpp:367-410）。</summary>
        void ApplyMouse(PointerEventData eventData, bool isDown)
        {
            if (!_dragging)
                return;

            bool left = eventData.button == PointerEventData.InputButton.Left;
            int c = GetCaretFromMouse(eventData);
            bool dirty = false;

            if (left || !IsPosInSelection(c))
            {
                if (_caret != c)
                {
                    SetCaretPos(c);
                    dirty = true;
                }
                if (_recentFocused)
                {
                    _recentFocused = false;
                    _select = _caret;
                }
                else if (isDown)
                {
                    _select = _caret;
                }
                else if (!_selectingWords.IsEmpty)
                {
                    EntryRange toWord = WordRange(_caret);
                    if (toWord.from < _selectingWords.from)
                    {
                        _select = Mathf.Max(_selectingWords.to, toWord.to);
                        SetCaretPos(Mathf.Min(_selectingWords.from, toWord.from));
                    }
                    else
                    {
                        _select = Mathf.Min(_selectingWords.from, toWord.from);
                        SetCaretPos(Mathf.Max(_selectingWords.to, toWord.to));
                    }
                }
            }

            if (dirty)
            {
                if (ShouldStartTimer(true)) StartTimer();
                _state = true;
                Refresh();
            }
        }

        /// <summary>源 <c>getCaretFromMouse()</c>（entry.cpp:543-578）。</summary>
        int GetCaretFromMouse(PointerEventData eventData)
        {
            float mouseX = MouseXInTextArea(eventData);

            if (mouseX < 0f)
                return Mathf.Max(0, _scroll - 1);       // 向左滚

            int lastPos = LastCaretPos();
            int scroll = _scroll;
            int i = Mathf.Min(scroll, lastPos);
            float scrollX = _boxes[scroll].x;
            int width = TextBoundsWidth;

            for (; i < lastPos; ++i)
            {
                float x = _boxes[i].x * Scale.x - scrollX;
                if (mouseX >= x && mouseX < x + _boxes[i].width)
                    break;

                if (mouseX > width)
                {
                    if (x >= width)
                    {
                        i = Mathf.Min(++scroll, lastPos);
                        if (i == lastPos) break;
                        scrollX = _boxes[scroll].x;
                    }
                }
                else if (x > mouseX)
                    break;
            }

            return Mathf.Clamp(i, 0, lastPos);
        }

        /// <summary>鼠标在文本区内的整格横坐标（相对文本区左缘）。</summary>
        float MouseXInTextArea(PointerEventData eventData)
        {
            RectTransform rect = _textArea;
            Camera cam = eventData.pressEventCamera != null
                ? eventData.pressEventCamera
                : eventData.enterEventCamera;
            Vector2 local;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, eventData.position, cam, out local))
                return 0f;
            return local.x + rect.rect.width * rect.pivot.x;
        }

        public void OnPointerEnter(PointerEventData eventData) { if (IsEnabled) Refresh(); }
        public void OnPointerExit(PointerEventData eventData) { if (IsEnabled) Refresh(); }
    }
}
