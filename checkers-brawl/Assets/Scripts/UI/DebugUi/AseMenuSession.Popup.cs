// AseMenuSession 的弹层装配分片。
// 入口与契约见 AseMenuSession.cs。
// 职责：MenuBoxWindow 建层、行落位与溢出滚动视图。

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
        // 弹层构建（MenuBoxWindow + fit_bounds）
        // ------------------------------------------------------------------

        /// <summary>
        /// 建一层弹窗（MenuBoxWindow + fit_bounds）。<paramref name="owner"/>=展开本层的行
        /// （栏项/父层行）；为 null 即独立弹出菜单（<see cref="BuildStandalone"/>），
        /// 此时按 <paramref name="anchor"/> 落位。
        /// </summary>
        MenuScope BuildPopup(MenuRow owner, Item[] items, RectTransform anchor, bool side)
        {
            if (items == null || items.Length == 0)
                return null;

            EnsureCatchers();                              // 外点捕获板（先于弹层建，弹层压其上）

            var scope = new MenuScope { InBar = false, Owner = owner };
            scope.Rect = MakeRect("AseMenuPopup", _overlay);
            var frame = scope.Rect.gameObject.AddComponent<Image>();
            AseUi.SetRawPart(frame, "menu");                // theme.xml:166 直切件
            frame.raycastTarget = true;                    // 本层命中板

            var input = scope.Rect.gameObject.AddComponent<MenuScopeInput>();
            input.Session = this;
            input.Scope = scope;

            var faceRect = UiKit.CreateRect("Face", scope.Rect);
            faceRect.anchorMin = Vector2.zero;
            faceRect.anchorMax = Vector2.one;
            faceRect.offsetMin = new Vector2(MenuSliceL, MenuSliceB);
            faceRect.offsetMax = new Vector2(-MenuSliceR, -MenuSliceT);
            var face = faceRect.gameObject.AddComponent<Image>();
            face.color = FaceNormal;
            face.raycastTarget = false;

            float textH = TextHeight(UiSkin.Font.Tiny);
            float menuW = 0f;
            float y = MenuSliceT;
            foreach (Item data in items)
            {
                MenuRow row = CreateRow(scope, data, textH, y);
                scope.Rows.Add(row);
                menuW = Mathf.Max(menuW, RowHintWidth(row, data));
                y += row.H;                                // Menu::onSizeHint 纵缝 childSpacing=0
            }

            float contentH = y - MenuSliceT;               // 行列表总高（Menu::onSizeHint）
            float popupW = menuW + MenuSliceL + MenuSliceR;
            float popupH = y + MenuSliceB;

            // 定位（fit_bounds 单显示器分支的 fitLogic）：先按锚件算原始落点，
            // 再由 add_scrollbars 钳进 workarea——钳取会**同时**收缩窗口并（竖轴）加滚动条。
            Vector2 pos = FitBounds(owner, anchor, side, popupW, popupH);
            float winX = pos.x, winY = pos.y, winW = popupW, winH = popupH;
            bool scrollable = AddScrollbarsIfNeeded(ref winX, ref winY, ref winW, ref winH);

            scope.Width = winW;
            scope.Height = winH;
            scope.Rect.sizeDelta = new Vector2(winW, winH);
            AseUi.PlaceByEdges(scope.Rect, winX, winY);

            if (scrollable)
                BuildScrollableView(scope, menuW, contentH, winW, winH);
            else
                for (int i = 0; i < scope.Rows.Count; i++)
                    LayoutRow(scope.Rows[i], menuW, MenuSliceL, 0f);

            if (owner != null)
                owner.Submenu = scope;
            _popups.Add(scope);
            scope.Rect.SetAsLastSibling();
            return scope;
        }

        /// <summary>建一行（MenuItem 装配；宽度/子件落点待 menuW 定后由 <see cref="LayoutRow"/> 收回）。</summary>
        MenuRow CreateRow(MenuScope scope, Item data, float textH, float yTop)
        {
            var row = new MenuRow
            {
                Data = data,
                Scope = scope,
                Rect = MakeRect(data.Separator ? "Sep" : "Row_" + data.Label, scope.Rect),
            };
            row.Y = yTop;
            row.H = data.Separator
                ? SeparatorHeight
                : textH + ItemBorder * 2f;

            if (!data.Separator)
            {
                row.Face = row.Rect.gameObject.AddComponent<Image>();
                row.Face.color = FaceNormal;
                row.Face.raycastTarget = false;
                row.Label = DebugWindowKit.Label(row.Rect, DisplayText(data.Label),
                    UiSkin.Font.Tiny, TextNormal, TextAlignmentOptions.Left);
                // 快捷键只在**没有子菜单**的行上画（paintMenuItem 的 if/else if：带子菜单画箭头、
                // 否则才画快捷键，skin_theme.cpp:1626-1667）
                if (!string.IsNullOrEmpty(data.Shortcut) && !HasChildren(data))
                {
                    row.ShortcutLabel = DebugWindowKit.Label(row.Rect, data.Shortcut, UiSkin.Font.Tiny,
                        TextNormal, TextAlignmentOptions.Right);
                }
                if (data.Checked)
                {
                    var checkRect = UiKit.CreateRect("Check", row.Rect);
                    row.Check = checkRect.gameObject.AddComponent<Image>();
                    row.Check.raycastTarget = false;
                }
                if (!data.Enabled)
                {
                    // 禁用字：theme disabled 字色 + background 1px 影（skin_theme.cpp:1895-1904）
                    var shadow = row.Label.gameObject.AddComponent<UnityEngine.UI.Shadow>();
                    shadow.effectColor = TextDisabledShadow;
                    shadow.effectDistance = new Vector2(1f, -1f);
                }
            }
            return row;
        }

        /// <summary>行内落点：paintMenuItem 逐条换算（skin_theme.cpp:1600-1674）。
        /// <paramref name="x"/>/<paramref name="yBase"/> 是所在容器的行坐标原点：
        /// 未溢出 = 弹窗根（<c>MenuSliceL</c>, 0，行落在弹窗内容区、左/上各让边框 3）；
        /// 溢出 = View 里的 <c>Menu</c> 容器（0, <c>MenuSliceT</c>，行坐标相对内容区原点）。</summary>
        void LayoutRow(MenuRow row, float menuW, float x, float yBase)
        {
            row.W = menuW;
            UiKit.PlaceTopLeft(row.Rect, x, (row.Y - yBase), new Vector2(menuW, row.H));

            if (row.Data.Separator)
            {
                // menu_separator：行高 4（border 2+2），线件 separator_horz 9×5 顶对齐画出——
                // 件第 2 行是点线（第 0/1/3/4 行透明），故线自然落在行内第 2 行且不越色
                var lineRect = UiKit.CreateRect("Line", row.Rect);
                UiKit.SetAnchored(lineRect, new Vector2(0f, 1f), new Vector2(menuW, 5f), Vector2.zero);
                var line = lineRect.gameObject.AddComponent<Image>();
                AseUi.SetRawPart(line, "separator_horz");
                line.type = Image.Type.Tiled;              // 3px 周期点线，拉伸会变实线（覆盖单点的 Sliced）
                line.raycastTarget = false;
                return;
            }

            float left = ItemBorder + ItemChildSpacing / 2f;   // pos.offset(childSpacing()/2, 0)
            UiKit.SetAnchored(row.Label.rectTransform, new Vector2(0f, 1f),
                new Vector2(menuW - left - ItemBorder, row.H), new Vector2(left, 0f));

            if (row.ShortcutLabel != null)
            {
                // pos.w -= childSpacing()/4 → 右缘 = 行右 - border - 4
                float rightInset = ItemBorder + ItemChildSpacing / 4f;
                UiKit.SetAnchored(row.ShortcutLabel.rectTransform, new Vector2(1f, 1f),
                    new Vector2(menuW, row.H), new Vector2(-rightInset, 0f));
            }

            if (row.Check != null)
            {
                float iconTop = ItemBorder
                    + Mathf.FloorToInt((row.H - ItemBorder * 2f) * 0.5f)
                    - CheckSize * 0.5f;
                UiKit.PlaceTopLeft(row.Check.rectTransform, ItemBorder + CheckCenterOffset - CheckSize * 0.5f, iconTop, new Vector2(CheckSize, CheckSize));
            }

            if (row.HasSubmenu)
            {
                // 子菜单箭头：源码逐条 drawVLine 的 3 段三角（skin_theme.cpp:1627-1640）
                int cy = ItemBorder + Mathf.FloorToInt((row.H - ItemBorder * 2f) * 0.5f);
                for (int c = 0; c < (int)ArrowWidth; c++)
                {
                    float ax = menuW - (ItemBorder + ArrowWidth) - c;
                    float ah = 2 * c + 1;
                    var barRect = UiKit.CreateRect("Arrow" + c, row.Rect);
                    UiKit.PlaceTopLeft(barRect, ax, (cy - c), new Vector2(1f, ah));
                    var bar = barRect.gameObject.AddComponent<Image>();
                    bar.color = TextNormal;
                    bar.raycastTarget = false;
                    row.Arrow.Add(bar);
                }
            }
        }

        /// <summary>行宽提示：文字 + 子间距 + 边 + 快捷键（AppMenuItem::onSizeHint）。</summary>
        float RowHintWidth(MenuRow row, Item data)
        {
            if (data.Separator)
                return SeparatorBorder * 2f;
            float textW = row.Label != null ? Mathf.Ceil(row.Label.preferredWidth) : 0f;
            float shortcutW = row.ShortcutLabel != null ? Mathf.Ceil(row.ShortcutLabel.preferredWidth) : 0f;
            return HintWidth(textW, shortcutW, false);
        }

        /// <summary>
        /// add_scrollbars 的 UGUI 落地（源里 <c>window</c> = MenuBoxWindow、被滚件 = MenuBox/Menu）：
        /// View 用 <c>view_base</c> 样式（theme.xml:582 只有 window_face 底色、**无边框**），
        /// 填满弹窗客户区；行列表挂进 Viewport 当被滚件。视口溢出时由 <see cref="AseView"/>
        /// 按 setup_scrollbars 的 IfNeeded 判定挂 THEME 滚动条（不重造滚动条）。
        /// </summary>
        void BuildScrollableView(MenuScope scope, float menuW, float contentH, float winW, float winH)
        {
            RectTransform viewRect = MakeRect("View", scope.Rect);
            UiKit.PlaceTopLeft(viewRect, MenuSliceL, MenuSliceT, new Vector2(
                Mathf.Max(0f, winW - MenuSliceL - MenuSliceR),
                Mathf.Max(0f, winH - MenuSliceT - MenuSliceB)));

            AseView view = AseView.Attach(viewRect, 0, 0, 0, 0);

            RectTransform content = MakeRect("Menu", scope.Rect);
            view.AttachToView(content);
            view.SetContentHint(Mathf.Max(1, Mathf.RoundToInt(menuW)),
                Mathf.Max(1, Mathf.RoundToInt(contentH)));
            view.UpdateView();                       // view.cpp:143-190

            scope.View = view;
            scope.Content = content;

            // 源里 MenuBox 被 View 撑到视口大小（view.cpp:389-402 Viewport::onResize），Menu 再铺满
            // MenuBox（Menu::onResize menu.cpp:390-419）→ 行宽 = 视口宽（不是 menuW）。
            // 行从弹窗根改挂到 Menu 容器（源 attachToView 把 Menu 塞进 viewport）。
            float rowW = content.sizeDelta.x;
            for (int i = 0; i < scope.Rows.Count; i++)
            {
                scope.Rows[i].Rect.SetParent(content, false);
                LayoutRow(scope.Rows[i], rowW, 0f, MenuSliceT);
            }

            // menu.cpp:797-800 MenuBox::kMouseWheelMessage → View::scrollByMessage：
            // 滚轮在整个弹窗客户区都能滚（源里收件件是撑满视口的 MenuBox）。
            viewRect.gameObject.AddComponent<AseViewWheel>().Bind(view);
        }
    }
}
