// AseMenuSession 的外点捕获板分片。
// 入口与契约见 AseMenuSession.cs。
// 职责：栏矩形外 4 块捕获板的建立与销毁。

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
        // 外点捕获板（MenuBox::startFilteringMouseDown/stopFilteringMouseDown 的 UGUI 替身）
        // ------------------------------------------------------------------

        void EnsureCatchers()
        {
            if (_catchers.Count > 0)
                return;

            if (_bar == null)
            {
                // 独立弹出菜单：菜单树只有弹窗本身，全屏一块（源码点哪里都在外）
                AddCatcher(0f, 0f, _overlayW, _overlayH);
                return;
            }

            Rect b = BoundsInOverlay(_bar.Rect);
            // 栏矩形之外的 4 块：菜单条自己不吃捕获板（源码在「同一菜单树」上按住是切换/开合）
            AddCatcher(0f, 0f, _overlayW, b.yMin);
            AddCatcher(0f, b.yMax, _overlayW, _overlayH - b.yMax);
            AddCatcher(0f, b.yMin, b.xMin, b.height);
            AddCatcher(b.xMax, b.yMin, _overlayW - b.xMax, b.height);
        }

        void AddCatcher(float x, float y, float w, float h)
        {
            if (w <= 0f || h <= 0f)
                return;
            RectTransform rect = MakeRect("MenuCatcher", _overlay);
            UiKit.PlaceTopLeft(rect, x, y, new Vector2(w, h));
            var image = rect.gameObject.AddComponent<Image>();
            image.color = new Color(0f, 0f, 0f, 0f);
            image.raycastTarget = true;
            var catcher = rect.gameObject.AddComponent<MenuCatcher>();
            catcher.Session = this;
            _catchers.Add(rect.gameObject);
        }

        void DestroyCatchers()
        {
            for (int i = 0; i < _catchers.Count; i++)
                UnityObjectCleanup.DestroySafe(_catchers[i]);
            _catchers.Clear();
        }
    }
}
