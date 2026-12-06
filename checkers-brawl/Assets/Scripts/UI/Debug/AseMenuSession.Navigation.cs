// AseMenuSession 的行导航与助记符分片。
// 入口与契约见 AseMenuSession.cs。
// 职责：find_nextitem / find_previtem / check_for_letter / 助记符解析。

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
        /// <summary>menu.cpp:1414-1427 check_for_letter：只扫**本层**子件（不递归）。
        /// 注意源码此处**不查 enabled**——禁用项带助记符照样被选中。</summary>
        static MenuRow CheckForLetter(MenuScope scope)
        {
            for (int i = 0; i < scope.Rows.Count; i++)
            {
                MenuRow row = scope.Rows[i];
                if (row.Data.Separator)
                    continue;
                if (MnemonicPressed(MnemonicOf(row.Data.Label)))
                    return row;
            }
            return null;
        }

        /// <summary>menu.cpp:1429-1451 find_nextitem：从 menuitem 之后找第一个启用项；
        /// 到尾则绕回开头（<paramref name="from"/> == null 时从首项起，找不到即 null）。</summary>
        static MenuRow FindNextItem(MenuScope scope, MenuRow from)
        {
            int start = 0;
            if (from != null)
            {
                int i = scope.Rows.IndexOf(from);
                start = i >= 0 ? i + 1 : 0;      // std::find 落空 → it==end → 递归从头找
            }
            for (int i = start; i < scope.Rows.Count; i++)
                if (IsNavigable(scope.Rows[i]))
                    return scope.Rows[i];
            return from != null ? FindNextItem(scope, null) : null;
        }

        /// <summary>menu.cpp:1454-1477 find_previtem：反向找，语义同 <see cref="FindNextItem"/>。</summary>
        static MenuRow FindPrevItem(MenuScope scope, MenuRow from)
        {
            int start = scope.Rows.Count - 1;
            if (from != null)
            {
                int i = scope.Rows.IndexOf(from);
                start = i >= 0 ? i - 1 : scope.Rows.Count - 1;
            }
            for (int i = start; i >= 0; i--)
                if (IsNavigable(scope.Rows[i]))
                    return scope.Rows[i];
            return from != null ? FindPrevItem(scope, null) : null;
        }

        /// <summary>源码的过滤条件：<c>type == kMenuItemWidget &amp;&amp; isEnabled()</c>——分隔线
        /// 不是 MenuItem 故天然跳过，禁用项跳过（menu.cpp:1444-1445、1467-1468）。</summary>
        static bool IsNavigable(MenuRow row)
        {
            return row != null && !row.Data.Separator && row.Enabled;
        }

        /// <summary>本层带子菜单展开的那个子件（menu.cpp:648-655；源码后写覆盖前值，无 break——
        /// 同层同时只可能开一个，这里照抄语义）。</summary>
        static MenuRow ChildWithSubmenuOpened(MenuScope scope)
        {
            MenuRow found = null;
            for (int i = 0; i < scope.Rows.Count; i++)
                if (scope.Rows[i].Submenu != null)
                    found = scope.Rows[i];
            return found;
        }

        /// <summary>根层菜单（get_base_menubox 取到的根 Menu，menu.cpp:1058-1098）：沿 m_menuitem
        /// 链上溯（Menu::m_menuitem = 展开本层的那一行）。</summary>
        static MenuScope RootScope(MenuScope scope)
        {
            while (scope != null && scope.Owner != null)
                scope = scope.Owner.Scope;
            return scope;
        }

        /// <summary>Widget::processMnemonicFromText（widget.cpp:1587-1612）：<c>'&amp;'</c> 后的字符是
        /// 助记符且 <c>'&amp;'</c> 本身**不显示**；<c>"&amp;&amp;"</c> 是字面 <c>'&amp;'</c>（不设助记符）；
        /// <c>'&amp;'</c> 后是空白不设助记符（<c>'&amp;'</c> 原样留着）；串以 <c>'&amp;'</c> 结尾则截断。</summary>
        internal static string StripMnemonic(string label, out char mnemonic)
        {
            mnemonic = '\0';
            if (string.IsNullOrEmpty(label))
                return label;

            var sb = new System.Text.StringBuilder(label.Length);
            for (int i = 0; i < label.Length; i++)
            {
                char c = label[i];
                if (c != '&')
                {
                    sb.Append(c);
                    continue;
                }
                if (i + 1 >= label.Length)
                    break;                            // 畸形串（以 escape 结尾）：源码 break

                char next = label[++i];
                if (char.IsWhiteSpace(next))
                    sb.Append('&').Append(next);      // 空格不做助记符
                else if (next != '&')
                    mnemonic = next;                  // 吃到 '&'，下一字符作助记符
                else
                    sb.Append('&');                   // "&&" → 字面 '&'
            }
            return sb.ToString();
        }

        internal static char MnemonicOf(string label)
        {
            char mnemonic;
            StripMnemonic(label, out mnemonic);
            return mnemonic;
        }

        /// <summary>显示用文本（吃掉助记符转义，见 <see cref="StripMnemonic"/>）。</summary>
        internal static string DisplayText(string label)
        {
            char ignored;
            return StripMnemonic(label, out ignored);
        }

        /// <summary>Widget::isMnemonicPressed（widget.cpp:1615-1621）：不区分大小写地比 mnemonic
        /// （unicodeChar 相等，或 scancode 落在 a-z / 0-9 区间）。本移植：a-z / 0-9 走 KeyCode 区间，
        /// 其余（含中文助记符）走 Input.inputString 的 unicode 通道。</summary>
        static bool MnemonicPressed(char mnemonic)
        {
            if (mnemonic == '\0')
                return false;

            char lower = char.ToLowerInvariant(mnemonic);
            if (lower >= 'a' && lower <= 'z')
                return Input.GetKeyDown((KeyCode)((int)KeyCode.A + (lower - 'a')));
            if (lower >= '0' && lower <= '9')
                return Input.GetKeyDown((KeyCode)((int)KeyCode.Alpha0 + (lower - '0')));

            string typed = Input.inputString;
            for (int i = 0; i < typed.Length; i++)
                if (char.ToLowerInvariant(typed[i]) == lower)
                    return true;
            return false;
        }




        /// <summary>本帧是否有「键盘键」按下：Input.anyKeyDown 含鼠标键，排掉三个鼠标键（approx）。</summary>
        static bool AnyKeyDown()
        {
            return Input.anyKeyDown
                && !Input.GetMouseButtonDown(0)
                && !Input.GetMouseButtonDown(1)
                && !Input.GetMouseButtonDown(2);
        }
    }
}
