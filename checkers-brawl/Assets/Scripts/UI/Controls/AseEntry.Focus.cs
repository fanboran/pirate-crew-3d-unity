// AseEntry 的焦点与 IME 分片。
// 入口与契约见 AseEntry.cs。
// 职责：获得/失去焦点、选区锁与 IME 申领。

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
        /// <summary>源 <c>hasFocus()</c> → EventSystem 当前选中项（同 SketchSlider.HasFocus）。</summary>
        public bool HasFocus
        {
            get
            {
                EventSystem es = EventSystem.current;
                return es != null && es.currentSelectedGameObject == gameObject;
            }
        }

        /// <summary>源 <c>requestFocus()</c>：把 EventSystem 选中项设为本件 → 触发 OnSelect。</summary>
        protected void RequestFocus()
        {
            EventSystem es = EventSystem.current;
            if (es != null && es.currentSelectedGameObject != gameObject)
                es.SetSelectedGameObject(gameObject);
        }

        // ==================================================================
        // 焦点（源 kFocusEnter/kFocusLeaveMessage entry.cpp:283-318）
        // ==================================================================

        public virtual void OnSelect(BaseEventData eventData)
        {
            if (!IsEnabled)
                return;
            if (ShouldStartTimer(true))
                StartTimer();
            _state = true;
            Refresh();

            // setTextInput(true, ...)（entry.cpp:283-287）：开 IME 组合输入（中文等）——
            // Unity 默认 Auto 模式下自制编辑器不申领 IME，组合键盘打不出中文
            Input.imeCompositionMode = IMECompositionMode.On;
            _imeOnByThis = true;

            if (_lockSelection)
            {
                _lockSelection = false;
            }
            else
            {
                if (!_persistSelection)
                    SelectAllText();
                _recentFocused = true;
            }
        }

        public virtual void OnDeselect(BaseEventData eventData)
        {
            // setTextInput(false)（entry.cpp:288-292）：交还 IME 模式（只还原本件申领过的）
            if (_imeOnByThis)
            {
                Input.imeCompositionMode = IMECompositionMode.Auto;
                _imeOnByThis = false;
            }
            Refresh();
            StopTimer();

            if (!_lockSelection && !_persistSelection)
                DeselectText();
            _recentFocused = false;
            _dragging = false;
        }
    }
}
