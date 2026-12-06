// AseMenuSession 的指针消息分片。
// 入口与契约见 AseMenuSession.cs。
// 职责：UGUI 指针事件 → 菜单盒 onProcessMessage 语义。

using System.Collections.Generic;
using CheckersBrawl.Core;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static CheckersBrawl.UI.DebugUi.AseMenuKit;

using CheckersBrawl.UI.Controls;

namespace CheckersBrawl.UI.DebugUi
{
    sealed partial class AseMenuSession
    {
        // ------------------------------------------------------------------
        // MenuBox::onProcessMessage 语义
        // ------------------------------------------------------------------

        /// <summary>kMouseMoveMessage / kMouseEnterMessage（menu.cpp:482-491、543-550）。</summary>
        public void ScopePointerMove(MenuScope scope, PointerEventData e)
        {
            if (scope == null)
                return;

            MenuRow row = RowAt(scope, e);
            SetHover(scope, row);

            if (!_wasClicked || _isProcessing)
                return;              // 冷态菜单条：移动不处理（源码 kMouseMove 门）
            if (row == null || !row.Enabled || row.Data.Separator)
                return;              // 拾取到非菜单项：was_clicked=true 时不动（menu.cpp:569）
            if (row.Highlighted)
                return;

            // 菜单条：悬停即展开切换；弹层：只高亮（展开交给计时器/按下）
            HighlightItem(scope, row, false, scope.InBar, false);
        }

        /// <summary>kMouseLeaveMessage（menu.cpp:576-590）。</summary>
        public void ScopePointerExit(MenuScope scope)
        {
            if (_hoverScope == scope)
            {
                if (_hoverRow != null)
                {
                    _hoverRow.Hovered = false;
                    OnRowLeave(_hoverRow);
                    Repaint(_hoverRow);
                }
                _hoverScope = null;
                _hoverRow = null;
            }

            if (scope != null && scope.Highlighted != null && scope.Highlighted.Submenu == null)
                Unhighlight(scope);
        }

        /// <summary>kMouseDownMessage / kDoubleClickMessage（menu.cpp:494-574）。</summary>
        public void ScopePointerDown(MenuScope scope, PointerEventData e)
        {
            if (scope == null || _isProcessing)
                return;

            MenuRow row = RowAt(scope, e);

            // 点在菜单树之外/窗框/栏空白：closeAll（menu.cpp:524-535）
            if (row == null)
            {
                CloseMenus();
                return;
            }
            // 拾取到分隔线等非菜单项：不动（menu.cpp:539 else 分支）
            if (row.Data.Separator)
                return;
            if (!row.Enabled)
            {
                if (!_wasClicked)
                    Unhighlight(scope);
                return;
            }

            if (!row.Highlighted)
            {
                // 栏内恒展开、弹层「按下才展开」（menu.cpp:546-547 open_submenu = bar || mousedown）
                HighlightItem(scope, row, false, true, false);
            }
            else if (row.HasSubmenu)
            {
                // 已高亮且带子菜单：先停计时器；未展开则展开，已展开且是栏项 → 收起整套（menu.cpp:554-566）
                StopTimer(row);
                if (row.Submenu == null)
                    OpenSubmenu(row, false);
                else if (row.InBar)
                    CloseMenus();
            }
        }

        /// <summary>kMouseUpMessage（menu.cpp:592-609）：叶子项在松开且无待展开计时器时执行。</summary>
        public void ScopePointerUp(MenuScope scope)
        {
            if (scope == null || _isProcessing)
                return;

            MenuRow h = scope.Highlighted;
            if (h != null && h.Submenu == null && h.Timer < 0f)
            {
                CloseMenus();
                h.Data.Action?.Invoke();
            }
        }
    }
}
