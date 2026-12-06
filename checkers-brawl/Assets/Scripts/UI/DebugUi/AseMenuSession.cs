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
    /// <summary>
    /// 菜单会话：一份 MenuBaseData（menu.cpp:84-105）+ 菜单条/弹层状态机。
    /// 挂在栏根上；因弹层挂画布层，Update 只跑计时器。
    /// </summary>
    sealed partial class AseMenuSession : MonoBehaviour, IAsePopup, IEscapeHandler
    {
        // MenuBaseData
        bool _wasClicked;        // was_clicked：展开后为 true——「悬浮切换/悬停高亮」的总闸
        bool _isProcessing;      // is_processing：open/close 消息链重入闸
        bool _closing;

        RectTransform _overlay;   // workarea = 画布（源码的显示器）
        float _overlayW, _overlayH;
        MenuScope _bar;
        GameObject _hostGo;       // 独立弹出菜单时本会话所在的宿主件（关闭即销）
        bool _standalone;
        readonly List<MenuScope> _popups = new List<MenuScope>();
        readonly List<GameObject> _catchers = new List<GameObject>();
        readonly List<MenuScope> _closeBuffer = new List<MenuScope>();   // CloseMenus 的快照缓冲（免每次 new）
        readonly Vector3[] _cornerBuffer = new Vector3[4];               // BoundsInOverlay 的 GetWorldCorners 缓冲
        MenuScope _hoverScope;
        MenuRow _hoverRow;

        // ------------------------------------------------------------------
        // 建栏（Menu / MenuBar 装配）
        // ------------------------------------------------------------------

        public void Build(RectTransform barRect, (string title, Item[] items)[] menus)
        {
            _overlay = AseUi.OverlayOf(barRect);
            _overlayW = _overlay.rect.width;
            _overlayH = _overlay.rect.height;

            _bar = new MenuScope { Rect = barRect, InBar = true };

            var hit = barRect.gameObject.AddComponent<Image>();
            hit.color = new Color(0f, 0f, 0f, 0f);
            hit.raycastTarget = true;
            var input = barRect.gameObject.AddComponent<MenuScopeInput>();
            input.Session = this;
            input.Scope = _bar;

            float textH = TextHeight(UiSkin.Font.Tiny);
            float barH = textH + ItemBorder * 2f;
            float x = 0f;
            foreach ((string title, Item[] items) in menus)
            {
                // 助记符 '&' 不进显示文本（Widget::processMnemonicFromText，widget.cpp:1587-1612）
                string barText = DisplayText(title);
                var row = new MenuRow
                {
                    Data = new Item { Label = title, Children = items },
                    Scope = _bar,
                    Rect = MakeRect("Menu_" + title, barRect),
                };
                row.Face = row.Rect.gameObject.AddComponent<Image>();
                row.Face.color = FaceNormal;
                row.Face.raycastTarget = false;
                row.Label = DebugWindowKit.Label(row.Rect, barText, UiSkin.Font.Tiny,
                    TextNormal, TextAlignmentOptions.Center);
                UiKit.Stretch(row.Label.rectTransform);

                // MenuItem::onSizeHint 栏内档：文字 + childSpacing/4 + border（menu.cpp:1049）
                float w = Mathf.Ceil(row.Label.preferredWidth) + ItemChildSpacing / 4 + ItemBorder * 2;
                UiKit.SetAnchored(row.Rect, new Vector2(0f, 1f), new Vector2(w, barH), new Vector2(x, 0f));
                row.X = x;
                row.Y = 0f;
                row.W = w;
                row.H = barH;
                x += w;                                          // Menu::onResize 栏内 childSpacing=0
                _bar.Rows.Add(row);
            }
            _bar.Rect.sizeDelta = new Vector2(x, barH);
            _bar.Width = x;
            _bar.Height = barH;
        }

        /// <summary>
        /// 独立弹出菜单（Menu::showPopup 装配）：无栏，base->was_clicked 直接置 true
        /// （menu.cpp:329）——悬停即高亮、点开即展开。
        /// </summary>
        public void BuildStandalone(RectTransform overlay, GameObject host,
            RectTransform anchor, Item[] items, bool side)
        {
            _standalone = true;
            _hostGo = host;
            _overlay = overlay;
            _overlayW = overlay.rect.width;
            _overlayH = overlay.rect.height;

            MenuScope popup = BuildPopup(null, items, anchor, side);
            _wasClicked = true;                                // menu.cpp:329
            if (popup == null)
                CloseMenus();
        }

        // ------------------------------------------------------------------
        // 计时器（kTimerMessage → kTimeoutToOpenSubmenu 250ms，menu.cpp:996-1012）
        // ------------------------------------------------------------------

        void Update()
        {
            // 键盘泵（Input.GetKeyDown；本工程既有姿势见 SketchSlider.HandleKeyboard）
            HandleKeyboard();

            if (_popups.Count == 0)
                return;

            for (int i = 0; i < _popups.Count; i++)
            {
                MenuScope scope = _popups[i];
                for (int r = 0; r < scope.Rows.Count; r++)
                {
                    MenuRow row = scope.Rows[r];
                    if (row.Timer < 0f)
                        continue;

                    row.Timer += Time.unscaledDeltaTime;
                    if (row.Timer < SubmenuDelay)
                        continue;

                    // Stop timer, then open if still closed and not processing（menu.cpp:1005-1010）
                    row.Timer = -1f;
                    if (row.Submenu == null && !_isProcessing)
                        OpenSubmenu(row, false);
                }
            }
        }

        void OnEnable()
        {
            EscapeRouter.Register(this);
        }

        void OnDisable()
        {
            EscapeRouter.Unregister(this);
            CloseMenus();
        }

        void OnDestroy()
        {
            // 会话 GameObject 被销毁（场景卸载/换栏重建）时反向解挂 Kit 侧静态槽，
            // 不让静态引用隔着 fake-null 悬挂到下一次 Build 才被发现
            Detach(this);
        }

    }
}
