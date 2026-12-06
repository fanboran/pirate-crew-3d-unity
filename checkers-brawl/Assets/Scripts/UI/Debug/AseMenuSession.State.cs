// AseMenuSession 的高亮与开合状态机分片。
// 入口与契约见 AseMenuSession.cs。
// 职责：highlightItem / openSubmenu / closeSubmenu / closeAll 与弹层销毁。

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
        // Menu::highlightItem / unhighlightItem（menu.cpp:1108-1194）
        // ------------------------------------------------------------------

        void HighlightItem(MenuScope scope, MenuRow row, bool click, bool openSubmenu, bool selectFirst)
        {
            for (int i = 0; i < scope.Rows.Count; i++)
            {
                MenuRow other = scope.Rows[i];
                if (other != row && other.Highlighted)
                {
                    other.Highlighted = false;
                    Repaint(other);
                }
            }

            if (row == null)
            {
                scope.Highlighted = null;
                return;
            }

            if (!row.Highlighted)
            {
                row.Highlighted = true;
                scope.Highlighted = row;
                Repaint(row);
            }

            // 父链高亮（menu.cpp:1163-1167）
            if (scope.Owner != null)
                HighlightItem(scope.Owner.Scope, scope.Owner, false, false, false);

            if (row.HasSubmenu)
            {
                if (openSubmenu)
                {
                    if (row.Submenu == null)
                        OpenSubmenu(row, selectFirst);
                    _wasClicked = true;               // menu.cpp:1177-1180
                }
            }
            else if (click)
            {
                CloseMenus();                          // menu.cpp:1184-1187
                row.Data.Action?.Invoke();
            }
        }

        void Unhighlight(MenuScope scope)
        {
            HighlightItem(scope, null, false, false, false);
        }

        // ------------------------------------------------------------------
        // MenuItem::openSubmenu / closeSubmenu（menu.cpp:1201-1290）
        // ------------------------------------------------------------------

        void OpenSubmenu(MenuRow row, bool selectFirst)
        {
            if (row == null || !row.HasSubmenu || _isProcessing)
                return;

            // 先关掉同层其它已展开的兄弟（menu.cpp:1216-1226）
            for (int i = 0; i < row.Scope.Rows.Count; i++)
            {
                MenuRow sibling = row.Scope.Rows[i];
                if (sibling != row && sibling.Submenu != null)
                    CloseSubmenu(sibling, false);
            }

            _isProcessing = true;                          // base->is_processing（menu.cpp:1241）
            MenuScope popup = BuildPopup(row, row.Data.Children, row.Rect, false);
            if (popup == null)
            {
                _isProcessing = false;
                return;
            }
            if (selectFirst)
            {
                MenuRow first = null;
                for (int i = 0; i < popup.Rows.Count; i++)
                {
                    MenuRow child = popup.Rows[i];
                    if (!child.Data.Separator && child.Enabled)
                    {
                        first = child;
                        break;
                    }
                }
                if (first != null)
                    HighlightItem(popup, first, false, false, false);
                else
                    Unhighlight(popup);
            }
            else
            {
                Unhighlight(popup);                        // menu.cpp:945
            }
            _isProcessing = false;                         // menu.cpp:950
        }

        void CloseSubmenu(MenuRow row, bool lastOfCloseChain)
        {
            if (row == null || row.Submenu == null)
                return;

            MenuScope popup = row.Submenu;
            for (int i = 0; i < popup.Rows.Count; i++)
            {
                MenuRow child = popup.Rows[i];
                if (child.Submenu != null)
                    CloseSubmenu(child, false);            // 递归关孙层（menu.cpp:1264-1270）
            }

            DestroyPopup(popup);                           // window->closeWindow()（menu.cpp:969）

            // 不清本行的 m_highlighted —— 源码 MenuItem::closeSubmenu 只销子菜单窗并**把焦点还回
            // 父 menubox**（menu.cpp:969-975），行的高亮位保持不动：Esc 收掉一层弹层后，父层那一行
            // 仍是高亮的（栏上就是「栏项仍高亮 = 菜单栏重新持焦」的键盘入口）。
            if (lastOfCloseChain)
                _isProcessing = false;
        }

        /// <summary>IAsePopup：弹层打开前被全局收起。</summary>
        public void ClosePopup() => CloseMenus();

        /// <summary>Menu::closeAll（menu.cpp:1307-1350）。</summary>
        public void CloseMenus()
        {
            if (_closing)
                return;

            _closing = true;
            _wasClicked = false;                           // base->was_clicked = false
            _isProcessing = false;
            // 快照到成员缓冲再倒序销（DestroyPopup 会从 _popups 摘除）；重入由上面的
            // _closing 闸挡住，缓冲不会被嵌套调用改写。
            _closeBuffer.Clear();
            _closeBuffer.AddRange(_popups);
            for (int i = _closeBuffer.Count - 1; i >= 0; i--)
                DestroyPopup(_closeBuffer[i]);
            _popups.Clear();

            if (_bar != null)
            {
                for (int i = 0; i < _bar.Rows.Count; i++)
                {
                    MenuRow row = _bar.Rows[i];
                    row.Highlighted = false;
                    row.Timer = -1f;
                    Repaint(row);
                }
                _bar.Highlighted = null;
            }

            _hoverScope = null;
            _hoverRow = null;
            DestroyCatchers();
            _closing = false;

            // 独立弹出菜单：会话随弹层一起收
            if (_standalone && _hostGo != null)
            {
                GameObject host = _hostGo;
                _hostGo = null;
                UnityObjectCleanup.DestroySafe(host);
            }
        }

        // ------------------------------------------------------------------
        // 小工具
        // ------------------------------------------------------------------

        void DestroyPopup(MenuScope scope)
        {
            if (scope == null)
                return;
            _popups.Remove(scope);
            if (scope.Owner != null && scope.Owner.Submenu == scope)
                scope.Owner.Submenu = null;
            if (_hoverRow != null && _hoverRow.Scope == scope)
            {
                _hoverScope = null;
                _hoverRow = null;
            }
            if (scope.Rect != null)
                UnityObjectCleanup.DestroySafe(scope.Rect.gameObject);
            scope.Rect = null;
        }
    }
}
