// AseEntry 的外向文本模型分片。
// 入口与契约见 AseEntry.cs。
// 职责：禁用态 TMP_InputField 的双向同步。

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
        // 外向文本模型（禁用态 TMP_InputField）
        // ==================================================================

        void SyncToField()
        {
            if (_field == null)
                return;
            _syncingField = true;
            if (_field.text != _text)
                _field.text = _text;
            _syncingField = false;
        }

        void SyncFromField()
        {
            if (_field == null || _syncingField)
                return;
            string ft = _field.text;
            if (ft != null && ft != _text)
                SetText(ft);
        }

        void AdoptExternalText(string value)
        {
            // 【取舍登记·Debug 工具】本回调只接住走 onValueChanged 的外部写入；无事件路径
            // （SetTextWithoutNotify 等）依赖 Update 每帧 SyncFromField 兜底收敛——两条路
            // 缺一不可，所以每帧 O(n) 比较这笔性能债不修（登记见 Update）。
            if (_syncingField)
                return;
            if (value == null) value = string.Empty;
            if (value != _text)
                SetText(value);
        }
    }
}
