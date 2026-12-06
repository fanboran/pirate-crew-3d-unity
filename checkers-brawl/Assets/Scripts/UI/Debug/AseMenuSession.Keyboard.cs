// AseMenuSession 的键盘导航分片。
// 入口与契约见 AseMenuSession.cs。
// 职责：kKeyDown 消息、Esc/方向/回车分支与取消菜单循环。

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
        // 键盘导航（MenuBox::onProcessMessage kKeyDownMessage，menu.cpp:611-795）
        //   + cancelMenuLoop（menu.cpp:1379-1398）
        //   + check_for_letter / find_nextitem / find_previtem（menu.cpp:1414-1477）
        //   + Widget::isMnemonicPressed / processMnemonicFromText（widget.cpp:1587-1621）
        //
        // 【焦点等价判定】源码里键盘消息只发给**持焦控件**（菜单栏，或某个 MenuBox 弹窗）：
        //   · 弹窗一开，MenuBoxWindow 的 menubox 是 focus magnet，管理器的 _openWindow 直接夺焦
        //     （menu.cpp:1487 + manager.cpp:2394-2400 findMagneticWidget/setFocus）→ 最深弹层持焦；
        //   · 收掉一层弹层时 closeSubmenu 把焦点还回父 menubox（menu.cpp:969-975），且行的高亮位
        //     不清 → 收完最后一层后**菜单栏重新持焦**（栏项仍高亮）；
        //   · 全程收干净后 cancelMenuLoop 调 freeFocus（menu.cpp:1398）→ 键盘彻底交还。
        // 本工程无焦点系统，按上表落成：**弹层链开着 → 最深弹层接管；弹层全关而栏项还高亮 →
        // 菜单栏接管；两者都不成立 → 谁也不接管**。
        //
        // 【键位映射】aseprite scancode → Unity KeyCode：
        //   kKeyEsc→Escape / kKeyUp→UpArrow / kKeyDown→DownArrow / kKeyLeft→LeftArrow /
        //   kKeyRight→RightArrow / kKeyEnter,kKeyEnterPad→Return,KeypadEnter /
        //   修饰键 kKeyAlt→LeftAlt|RightAlt、kKeyCtrl|kKeyCmd→LeftControl|RightControl|
        //   LeftCommand|RightCommand、kKeyShift→LeftShift|RightShift。键位按下用 Input.GetKeyDown 泵。
        //   例外：kKeyEsc 由 EscapeRouter 统一采样后调 HandleEscape，本会话不自行读 Input。
        // 登记偏差：kKeyEnterPad 在源里与 kKeyEnter 同分支，本移植把 KeypadEnter 并入即可；IME
        // 组合中/中文键入走 Input.inputString（助记符 unicodeChar 通道），无 IME 预编辑态处理。
        // ------------------------------------------------------------------

        /// <summary>菜单栏的助记符总闸（MenuBar::processTopLevelShortcuts，menu.h:96-100）。
        /// 参考程序的主菜单栏按 kNo 构造（<c>src/app/ui/main_menu_bar.cpp:25</c>），故**栏上
        /// Alt+字母不触发助记符**——本移植保持同档；要开只改这一个常量。</summary>
        const bool ProcessTopLevelShortcuts = false;

        /// <summary>本帧的键盘宿主层（见上方焦点判定）：最深弹层 / 高亮中的菜单栏 / 无。</summary>
        MenuScope FocusScope()
        {
            if (_popups.Count > 0)
                return _popups[_popups.Count - 1];   // 子层总是晚于父层建，列表尾 = 最深
            return _bar != null && _bar.Highlighted != null ? _bar : null;
        }

        void HandleKeyboard()
        {
            if (_closing || _isProcessing)             // menu.cpp:620-622 base->is_processing
                return;

            MenuScope focus = FocusScope();
            if (focus == null)                         // 源码：没有持焦控件就收不到 kKeyDown
                return;

            if (!AnyKeyDown())
                return;

            // base->was_clicked = false（menu.cpp:625）——键盘一介入，「悬停切换」立即停。
            // 源码对**任意** kKeyDownMessage 都置位；Input.anyKeyDown 含鼠标键，故排掉三个
            // 鼠标键近似「键盘/手柄键」（approx：手柄键仍会误触本行）。
            _wasClicked = false;

            bool alt = AseKeyMods.Alt;
            bool ctrl = AseKeyMods.CtrlOrCmd;
            bool shift = AseKeyMods.Shift;

            // --- ALT+助记符（menu.cpp:627-641）---
            // 弹层（kMenuBoxWidget）：修饰键为「无」或「仅 Alt」都行；菜单栏（kMenuBarWidget）：
            // 必须「仅 Alt」且 processTopLevelShortcuts()。
            bool mnemonicAllowed = focus.InBar
                ? (alt && !ctrl && !shift && ProcessTopLevelShortcuts)
                : (!ctrl && !shift);
            if (mnemonicAllowed)
            {
                MenuRow hit = CheckForLetter(focus);
                if (hit != null)
                {
                    HighlightItem(focus, hit, true, true, true);   // menu.cpp:636
                    return;
                }
            }

            // --- 高亮移动（menu.cpp:640-787，外层 this->hasFocus() 恒真）---
            if (HandleMovementKey(focus))
                return;

            // --- 只按 Alt：关全部（menu.cpp:789-792 cancelMenuLoop）---
            if (Input.GetKeyDown(KeyCode.LeftAlt) || Input.GetKeyDown(KeyCode.RightAlt))
                CancelMenuLoop();
        }

        /// <summary>EscapeRouter 处理层：只接管有焦点（弹层链 / 高亮中的菜单栏）时的 Esc。</summary>
        public int EscapePriority => 300;

        public bool HandleEscape()
        {
            if (_closing || _isProcessing)
                return false;

            MenuScope focus = FocusScope();
            if (focus == null)
                return false;

            _wasClicked = false;
            KeyEscape(focus, ChildWithSubmenuOpened(focus));
            return true;
        }

        /// <summary>menu.cpp:640-783 的 <c>switch (scancode)</c>。返回是否消费了按键。</summary>
        bool HandleMovementKey(MenuScope scope)
        {
            // Search a child with highlight or the submenu opened（menu.cpp:646-656）
            MenuRow highlight = scope.Highlighted;
            MenuRow childWithSubmenuOpened = ChildWithSubmenuOpened(scope);
            if (highlight == null && childWithSubmenuOpened != null)
                highlight = childWithSubmenuOpened;

            if (Input.GetKeyDown(KeyCode.UpArrow))
            {
                if (scope.InBar)
                {
                    // 菜单栏：收掉展开的那层子菜单（menu.cpp:684-687）
                    if (childWithSubmenuOpened != null)
                        CloseSubmenu(childWithSubmenuOpened, true);
                }
                else
                {
                    // 弹层：上一个（menu.cpp:690-693）
                    HighlightItem(scope, FindPrevItem(scope, highlight), false, false, false);
                }
                return true;
            }

            if (Input.GetKeyDown(KeyCode.DownArrow))
            {
                if (scope.InBar)
                {
                    // 菜单栏：选中当前高亮项（带 click → 无子菜单的栏项直接执行，menu.cpp:699-702）
                    HighlightItem(scope, highlight, true, true, true);
                }
                else
                {
                    // 弹层：下一个（menu.cpp:704-708）
                    HighlightItem(scope, FindNextItem(scope, highlight), false, false, false);
                }
                return true;
            }

            if (Input.GetKeyDown(KeyCode.LeftArrow))
            {
                if (scope.InBar)
                {
                    // 菜单栏：上一项，**不展开**（menu.cpp:714-718）
                    HighlightItem(scope, FindPrevItem(scope, highlight), false, false, false);
                }
                else if (scope.Owner != null)
                {
                    // menu.cpp:722-740：看父层是不是菜单栏
                    MenuScope parent = scope.Owner.Scope;
                    if (parent != null && parent.InBar)
                    {
                        // 退到菜单栏，移到上一项并展开（menu.cpp:728-733）
                        HighlightItem(parent, FindPrevItem(parent, parent.Highlighted), false, true, true);
                    }
                    else
                    {
                        // 只退回一层父菜单（menu.cpp:736-739）
                        CloseSubmenu(scope.Owner, true);
                    }
                }
                return true;
            }

            if (Input.GetKeyDown(KeyCode.RightArrow))
            {
                if (scope.InBar)
                {
                    // 菜单栏：下一项，**不展开**（menu.cpp:747-751）
                    HighlightItem(scope, FindNextItem(scope, highlight), false, false, false);
                }
                else if (highlight != null && highlight.HasSubmenu)
                {
                    // 进子菜单（menu.cpp:755-757）
                    HighlightItem(scope, highlight, true, true, true);
                }
                else if (scope.Owner != null)
                {
                    // 回到根菜单，移到下一项并展开（menu.cpp:759-772）
                    MenuScope root = RootScope(scope);
                    HighlightItem(root, FindNextItem(root, root != null ? root.Highlighted : null),
                        false, true, true);
                }
                return true;
            }

            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
            {
                // kKeyEnter / kKeyEnterPad（menu.cpp:777-781）
                if (highlight != null)
                    HighlightItem(scope, highlight, true, true, true);
                return true;
            }

            return false;
        }

        /// <summary>kKeyEsc 分支（menu.cpp:660-681）。</summary>
        void KeyEscape(MenuScope scope, MenuRow childWithSubmenuOpened)
        {
            if (scope.InBar)
            {
                // 菜单栏：有高亮才关全部（menu.cpp:661-666）
                if (scope.Highlighted != null)
                    CancelMenuLoop();
                return;
            }

            if (childWithSubmenuOpened != null)
            {
                // 先收掉本层展开的子菜单（menu.cpp:669-672）
                CloseSubmenu(childWithSubmenuOpened, true);
            }
            else if (scope.Owner != null)
            {
                // 退回一层父菜单（menu.cpp:674-678）
                CloseSubmenu(scope.Owner, true);
            }
            else
            {
                // 顶层独立弹层（showPopup）：源码走前台模态循环被 kCloseDisplayMessage 收掉
                // （menu.cpp:461-467 menu->closeAll），等价地在这里直接收。
                CancelMenuLoop();
            }
        }

        /// <summary>MenuBox::cancelMenuLoop（menu.cpp:1379-1398）：closeAll + 弃键盘焦点。
        /// <c>Manager::freeFocus()</c> 无对应物（无焦点系统）；收干净后栏项高亮被清（Menu::closeAll
        /// 的 menu->unhighlightItem()，menu.cpp:1330），FocusScope 自然回到 null。</summary>
        void CancelMenuLoop()
        {
            CloseMenus();
        }
    }
}
