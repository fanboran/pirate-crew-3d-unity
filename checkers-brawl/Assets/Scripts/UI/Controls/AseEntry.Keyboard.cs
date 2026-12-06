// AseEntry 的键盘映射分片。
// 入口与契约见 AseEntry.cs。
// 职责：按键 → 编辑命令映射与字符插入。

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
        // 键盘（源 onProcessMessage kKeyDown + textcmd.cpp cmdFromKeyMessage）
        // ==================================================================

        /// <summary>
        /// 源 <c>TextCmdProcessor::Cmd</c>（textcmd.h:21-43）。
        /// </summary>
        protected enum Cmd
        {
            NoOp, InsertChar,
            PrevChar, PrevWord, PrevLine,
            NextChar, NextWord, NextLine,
            BegOfLine, EndOfLine, BegOfFile, EndOfFile,
            DeletePrevChar, DeleteNextChar, DeletePrevWord, DeleteNextWord,
            DeleteToEndOfLine, Cut, Copy, Paste, SelectAll,
        }

        // 修饰键语义统一走 AseKeyMods 单点（原 AseKeyMods.CtrlOrCmd/AseKeyMods.Alt/AseKeyMods.Shift 三行本地实现删除）

        /// <summary>
        /// 源 <c>cmdFromKeyMessage()</c>（textcmd.cpp:21-99）逐条移植。
        /// 【通道差异，登记 subst】源是 kKeyDownMessage 事件；UGUI 不派发这些键，
        /// 故在 Update 里以 Input.GetKeyDown 等价实现（同 SketchSlider.HandleKeyboard）。
        /// Left/Right 的「cmdPressed → Beg/EndOfLine」（macOS Cmd/Win 键）未映射（无 Win 键分支）。
        /// </summary>
        Cmd CmdFromKeyMessage()
        {
            bool ctrl = AseKeyMods.CtrlOrCmd, alt = AseKeyMods.Alt, shift = AseKeyMods.Shift;

            if (Input.GetKeyDown(KeyCode.LeftArrow))
                return (ctrl || alt) ? Cmd.PrevWord : Cmd.PrevChar;
            if (Input.GetKeyDown(KeyCode.RightArrow))
                return (ctrl || alt) ? Cmd.NextWord : Cmd.NextChar;
            if (Input.GetKeyDown(KeyCode.UpArrow))
                return Cmd.PrevLine;
            if (Input.GetKeyDown(KeyCode.DownArrow))
                return Cmd.NextLine;
            if (Input.GetKeyDown(KeyCode.Home))
                return ctrl ? Cmd.BegOfFile : Cmd.BegOfLine;
            if (Input.GetKeyDown(KeyCode.End))
                return ctrl ? Cmd.EndOfFile : Cmd.EndOfLine;
            if (Input.GetKeyDown(KeyCode.Delete))
            {
                if (shift)
                {
                    if (ctrl) return Cmd.DeleteToEndOfLine;
                    if (HasValidSelection()) return Cmd.Cut;
                }
                if (ctrl) return Cmd.DeleteNextWord;
                return Cmd.DeleteNextChar;
            }
            if (Input.GetKeyDown(KeyCode.Insert))
            {
                if (shift) return Cmd.Paste;
                if (ctrl) return Cmd.Copy;
            }
            if (Input.GetKeyDown(KeyCode.Backspace))
                return (ctrl || alt) ? Cmd.DeletePrevWord : Cmd.DeletePrevChar;

            // onlyCtrlPressed()（message.h:58 = 仅 Ctrl，无 shift/alt/cmd）
            if (ctrl && !alt && !shift)
            {
                if (Input.GetKeyDown(KeyCode.X)) return Cmd.Cut;
                if (Input.GetKeyDown(KeyCode.C)) return Cmd.Copy;
                if (Input.GetKeyDown(KeyCode.V)) return Cmd.Paste;
                if (Input.GetKeyDown(KeyCode.A)) return Cmd.SelectAll;
            }
            return Cmd.NoOp;
        }

        void HandleKeyboard()
        {
            Cmd cmd = CmdFromKeyMessage();

            // 源：Ignore Up/Down（焦点在控件间移动用），break 不消费（entry.cpp:328-329）
            if (cmd == Cmd.PrevLine || cmd == Cmd.NextLine)
                return;

            if (cmd != Cmd.NoOp)
            {
                ExecuteCmd(cmd, 0, AseKeyMods.Shift);   // 源：msg->shiftPressed()
                return;
            }

            // 源：unicodeChar >= 32 → InsertChar（entry.cpp:336-345）
            InsertTypedChars();
        }

        void InsertTypedChars()
        {
            string typed = Input.inputString;
            if (string.IsNullOrEmpty(typed))
                return;
            bool ctrl = AseKeyMods.CtrlOrCmd;
            for (int i = 0; i < typed.Length; i++)
            {
                char c = typed[i];
                if (c < 32 || c == 127) continue;   // 控制字符（Backspace/Enter/Tab/Ctrl 组合）
                if (ctrl) continue;                 // Ctrl 组合走命令，不插入
                int cp = c;
                if (!OnAcceptUnicodeChar(cp))       // 源 IntEntry 吃非法字符（int_entry.cpp:126-129）
                    continue;
                ExecuteCmd(Cmd.InsertChar, cp, false);
            }
        }

        /// <summary>源 <c>onAcceptUnicodeChar</c>（int_entry.cpp:176-179）；Entry 基类恒真。</summary>
        protected virtual bool OnAcceptUnicodeChar(int unicodeChar) => true;

        bool HasValidSelection() => _select >= 0;
    }
}
