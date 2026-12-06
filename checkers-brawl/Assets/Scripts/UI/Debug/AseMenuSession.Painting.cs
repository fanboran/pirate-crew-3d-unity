// AseMenuSession 的命中与重绘分片。
// 入口与契约见 AseMenuSession.cs。
// 职责：行拾取、悬停态与菜单项配色重绘。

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
        // 命中拾取 / 高亮态 / 重绘
        // ------------------------------------------------------------------

        MenuRow RowAt(MenuScope scope, PointerEventData e)
        {
            if (scope == null || scope.Rect == null)
                return null;
            Camera cam = e.pressEventCamera != null ? e.pressEventCamera : e.enterEventCamera;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    scope.Rect, e.position, cam, out Vector2 local))
                return null;

            if (scope.InBar)
            {
                float x = local.x;                         // pivot (0,1)：x 自左缘
                for (int i = 0; i < scope.Rows.Count; i++)
                {
                    MenuRow row = scope.Rows[i];
                    if (x >= row.X && x < row.X + row.W)
                        return row;
                }
            }
            else
            {
                if (scope.View != null)
                {
                    // 行在 View 的视口里：先把指针换到**视口局部**（顺带做裁剪判定——滚出视口的行
                    // 在源里 pick 不到），再加滚动偏移对到内容坐标。
                    RectTransform vp = scope.View.Viewport;
                    if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                            vp, e.position, cam, out Vector2 vpLocal))
                        return null;
                    float vx = vpLocal.x;
                    float vy = -vpLocal.y;                 // pivot (0,1)：y 向下为正
                    if (vx < 0f || vy < 0f || vx > vp.rect.width || vy > vp.rect.height)
                        return null;

                    float contentY = vy + scope.View.ViewScroll.y;
                    for (int i = 0; i < scope.Rows.Count; i++)
                    {
                        MenuRow row = scope.Rows[i];
                        float top = scope.RowTopInContent(row);
                        if (contentY >= top && contentY < top + row.H)
                            return row;
                    }
                    return null;
                }

                float yDown = -local.y;                    // pivot (0,1)：y 向下为正
                for (int i = 0; i < scope.Rows.Count; i++)
                {
                    MenuRow row = scope.Rows[i];
                    if (yDown >= row.Y && yDown < row.Y + row.H)
                        return row;
                }
            }
            return null;
        }

        void SetHover(MenuScope scope, MenuRow row)
        {
            if (_hoverScope == scope && _hoverRow == row)
                return;

            if (_hoverRow != null)
            {
                _hoverRow.Hovered = false;
                OnRowLeave(_hoverRow);
                Repaint(_hoverRow);
            }
            _hoverScope = scope;
            _hoverRow = row;
            if (row != null)
            {
                row.Hovered = true;
                OnRowEnter(row);
                Repaint(row);
            }
        }

        /// <summary>MenuItem kMouseEnter（menu.cpp:841-851）：带子菜单的弹层行起 250ms 计时器。</summary>
        void OnRowEnter(MenuRow row)
        {
            if (!row.Enabled || !row.HasSubmenu)
                return;
            if (!row.InBar)                                // MenuBar::expandOnMouseover() = false
                row.Timer = 0f;
        }

        /// <summary>MenuItem kMouseLeave（menu.cpp:853-865）：子菜单未展开则去高亮，停计时器。</summary>
        void OnRowLeave(MenuRow row)
        {
            if (row.Highlighted && row.Submenu == null && row.Scope != null)
                Unhighlight(row.Scope);
            StopTimer(row);
        }

        void StopTimer(MenuRow row)
        {
            row.Timer = -1f;
        }

        void Repaint(MenuRow row)
        {
            if (row == null)
                return;

            Color32 fg;
            if (!row.Enabled)
            {
                fg = TextDisabled;
                if (row.Face != null) row.Face.color = FaceNormal;   // disabled → menuitem_normal_face
            }
            else if (row.Highlighted)
            {
                fg = TextHighlight;
                if (row.Face != null) row.Face.color = FaceHighlight;
                if (row.Label != null) row.Label.color = fg;
                if (row.ShortcutLabel != null) row.ShortcutLabel.color = fg;
                RepaintArrow(row, fg);
                RepaintCheck(row);
                return;
            }
            else if (row.Hovered)
            {
                fg = TextHot;
                if (row.Face != null) row.Face.color = FaceHot;
            }
            else
            {
                fg = TextNormal;
                if (row.Face != null) row.Face.color = FaceNormal;
            }

            if (row.Label != null) row.Label.color = fg;
            if (row.ShortcutLabel != null) row.ShortcutLabel.color = fg;
            RepaintArrow(row, fg);
            RepaintCheck(row);
        }

        void RepaintArrow(MenuRow row, Color32 fg)
        {
            for (int i = 0; i < row.Arrow.Count; i++)
                if (row.Arrow[i] != null)
                    row.Arrow[i].color = fg;
        }

        void RepaintCheck(MenuRow row)
        {
            if (row.Check == null)
                return;
            // 禁用勾选换 check_disabled 件（skin_theme.cpp:1604-1605）
            AseUi.SetRawPart(row.Check, row.Enabled ? "check_selected" : "check_disabled");
        }
    }
}
