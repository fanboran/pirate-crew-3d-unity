// AseMenuSession 的弹层定位分片。
// 入口与契约见 AseMenuSession.cs。
// 职责：fit_bounds / choose_side / add_scrollbars 与 overlay 矩形换算。

using System.Collections.Generic;
using CheckersBrawl.Core;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static CheckersBrawl.UI.DebugUi.AseMenuKit;

using CheckersBrawl.UI.Controls;
using CheckersBrawl.UI.Skin;

namespace CheckersBrawl.UI.DebugUi
{
    sealed partial class AseMenuSession
    {
        // ------------------------------------------------------------------
        // fit_bounds / choose_side 移植（fit_bounds.cpp:110-157、menu.cpp:115-146、901-922）
        // ------------------------------------------------------------------

        /// <summary>弹层定位（单显示器分支：workarea = 画布）。</summary>
        Vector2 FitBounds(MenuRow owner, RectTransform anchor, bool side, float popupW, float popupH)
        {
            if (owner != null && !owner.InBar)
            {
                // 二层子菜单（menu.cpp:912-918）：行左上 3px + choose_side（父窗 = 本层窗）
                Rect itemBounds = BoundsInOverlay(owner.Rect);
                float sy = Mathf.Clamp(itemBounds.yMin - SubmenuAnchorUp, 0f,
                    Mathf.Max(0f, _overlayH - popupH));
                Rect parentBounds = BoundsInOverlay(owner.Scope.Rect);
                return new Vector2(ChooseSideX(parentBounds, popupW, popupH, sy), sy);
            }

            // 一层下拉 / 独立弹出：锚件正下、左缘钳进 workarea（menu.cpp:905-910）
            Rect a = BoundsInOverlay(anchor);
            float x = side
                ? Mathf.Clamp(a.xMax, 0f, Mathf.Max(0f, _overlayW - popupW))   // 侧向：锚件右侧
                : Mathf.Clamp(a.xMin, 0f, Mathf.Max(0f, _overlayW - popupW));

            if (owner != null && owner.InBar)
            {
                // 栏项下拉（menu.cpp:909）：y = max(workarea.y, itemBounds.y2())，**不因超高上移**——
                // 放不下交给 add_scrollbars 收高度加滚动条。源码次序是先 add_scrollbars 再钳位置，
                // 而末尾钳位置用的已是收缩后的高度，对 y 恒为恒等，故这里不重复钳。
                return new Vector2(x, Mathf.Max(0f, a.yMax));
            }

            // 独立弹出（showPopup menu.cpp:336-344）：choose_side 已把 y 用自然高度钳进 workarea
            float y = side ? a.yMin : a.yMax;
            y = Mathf.Clamp(y, 0f, Mathf.Max(0f, _overlayH - popupH));
            return new Vector2(x, y);
        }

        /// <summary>choose_side（menu.cpp:115-146）：左右两侧各算与父窗的重叠，取重叠少的一侧。</summary>
        float ChooseSideX(Rect parentBounds, float w, float h, float y)
        {
            float xLeft = parentBounds.xMin - w + SideOverlap;
            float xRight = parentBounds.xMax - SideOverlap;   // 源 x2()=x+w（开区间，window.cpp:265 命中区铁证）
            float maxX = Mathf.Max(0f, _overlayW - w);
            xLeft = Mathf.Clamp(xLeft, 0f, maxX);
            xRight = Mathf.Clamp(xRight, 0f, maxX);

            float s1 = IntersectArea(xLeft, y, w, h, parentBounds);
            float s2 = IntersectArea(xRight, y, w, h, parentBounds);

            if (s2 <= 0f)
                return xRight;
            if (s1 <= 0f)
                return xLeft;
            return s2 <= s1 ? xRight : xLeft;
        }

        static float IntersectArea(float x, float y, float w, float h, Rect other)
        {
            float x0 = Mathf.Max(x, other.xMin);
            float x1 = Mathf.Min(x + w, other.xMax);
            float y0 = Mathf.Max(y, other.yMin);
            float y1 = Mathf.Min(y + h, other.yMax);
            if (x1 <= x0 || y1 <= y0)
                return 0f;
            return (x1 - x0) * (y1 - y0);
        }

        // ------------------------------------------------------------------
        // add_scrollbars（scroll_window.cpp:23-91）+ 菜单滚轮（menu.cpp:797-800）
        // ------------------------------------------------------------------

        /// <summary>
        /// scroll_window.cpp:23-91 <c>add_scrollbars(window, workarea, bounds, IfNeeded)</c>：
        /// 窗口矩形先横向、再纵向钳进 workarea（<c>x2()</c>/<c>y2()</c> 是开区间 = x+w / y+h）；
        /// 只有真的发生钳取（<c>rc != bounds</c>）才需要 View。竖轴钳取还会给窗口加宽
        /// <c>2 * 滚动条宽</c>（源 <c>barWidth = theme getScrollbarSize()</c> = theme.xml
        /// <c>scrollbar_size</c> = 12），让被滚内容不被滚动条吃掉宽度。返回 true = 溢出。
        /// </summary>
        bool AddScrollbarsIfNeeded(ref float x, ref float y, ref float w, ref float h)
        {
            float rx = x, ry = y, rw = w, rh = h;
            float workX2 = _overlayW;                // workarea.x2()（开区间）
            float workY2 = _overlayH;

            if (rx < 0f)                             // scroll_window.cpp:30-33
            {
                rw -= (0f - rx);
                rx = 0f;
            }
            if (rx + rw > workX2)                    // scroll_window.cpp:34-36
                rw = workX2 - rx;

            bool vScrollbarsAdded = false;           // scroll_window.cpp:38-47
            if (ry < 0f)
            {
                rh -= (0f - ry);
                ry = 0f;
                vScrollbarsAdded = true;
            }
            if (ry + rh > workY2)
            {
                rh = workY2 - ry;
                vScrollbarsAdded = true;
            }

            if (rx == x && ry == y && rw == w && rh == h)
                return false;                        // scroll_window.cpp:49-50（IfNeeded 未钳取 → 不加 View）

            if (vScrollbarsAdded)                    // scroll_window.cpp:59-72
            {
                float barWidth = AseLayout.ScrollbarSize;
                rw += 2f * barWidth;
                if (rx + rw > workX2)
                {
                    rx = workX2 - rw;
                    if (rx < 0f)
                    {
                        rx = 0f;
                        rw = _overlayW;
                    }
                }
            }

            x = rx;
            y = ry;
            w = rw;
            h = rh;
            return true;
        }

        /// <summary>件在 overlay 左上原点、y 向下坐标系的矩形（workarea/父窗都按它算）。
        /// 左上角走 <see cref="AseUi.EdgesOf"/> 单点（世界 → 宿主左/上缘）；右下角同式换角
        /// ——EdgesOf 只导出左上角，而 fit_bounds 的 choose_side/钳取要两个角点。
        /// _overlayW/_overlayH 是本会话内部的 workarea 坐标系，保持不动。</summary>
        Rect BoundsInOverlay(RectTransform rect)
        {
            Vector2 tl = AseUi.EdgesOf(rect, _overlay);
            rect.GetWorldCorners(_cornerBuffer);           // 0 左下 / 1 左上 / 2 右上 / 3 右下
            Vector2 local = _overlay.InverseTransformPoint(_cornerBuffer[3]);
            Rect hr = _overlay.rect;
            Vector2 br = new Vector2(local.x - hr.xMin, hr.yMax - local.y);
            return new Rect(tl.x, tl.y, br.x - tl.x, br.y - tl.y);
        }
    }
}
