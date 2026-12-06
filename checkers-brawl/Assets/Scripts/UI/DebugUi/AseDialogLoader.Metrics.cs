// AseDialogLoader 的度量分片。
// 入口与契约见 AseDialogLoader.cs。
// 职责：控件 hint 合并口径与位图字估宽（theme.cpp calcWidgetMetrics）。

using System.Collections.Generic;
using System.Xml.Linq;
using CheckersBrawl.UI.Stick.Controls;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

using CheckersBrawl.UI.Controls;
using CheckersBrawl.UI.Skin;

namespace CheckersBrawl.UI.DebugUi
{
    public static partial class AseDialogLoader
    {
        // ------------------------------------------------------------------
        // 度量与件表
        // ------------------------------------------------------------------

        static string Attr(XElement el, string name) => el?.Attribute(name)?.Value;

        static int IntAttr(XElement el, string name, int fallback)
        {
            string v = Attr(el, name);
            return v != null && int.TryParse(v, out int n) ? n : fallback;
        }

        /// <summary>theme.cpp calcWidgetMetrics（:782-829）的合并口径：
        /// sizeHint = border + padding + text/icon（对齐轴相同则取 max，不同则相加）。</summary>
        static Vector2 CalcHint(
            float bl, float bt, float br, float bb,
            float pl, float pt, float pr, float pb,
            float textW, float textH, int textAlign,
            float iconW, float iconH, int iconAlign)
        {
            float w = bl + br + pl + pr;
            float h = bt + bb + pt + pb;
            if (AlignH(textAlign) == AlignH(iconAlign))
                w += Mathf.Max(textW, iconW);
            else
                w += textW + iconW;
            if (AlignV(textAlign) == AlignV(iconAlign))
                h += Mathf.Max(textH, iconH);
            else
                h += textH + iconH;
            return new Vector2(w, h);
        }

        /// <summary>TMP 位图字估宽（CJK 全宽 8 / ASCII 5——同 AseMenuKit 口径）。</summary>
        static float TextWidth(string text)
        {
            if (string.IsNullOrEmpty(text))
                return 0f;
            int wide = 0, narrow = 0;
            foreach (char c in text)
            {
                if (c > 0x2E80) wide++;
                else narrow++;
            }
            return wide * UiSkin.Font.Tiny + narrow * 5f;
        }

        static Vector4 PartBorder(string partId)
        {
            Sprite s = PixelSkin.Ase(partId);
            return s != null ? s.border : Vector4.zero;   // x=左 y=下 z=右 w=上
        }
    }
}
