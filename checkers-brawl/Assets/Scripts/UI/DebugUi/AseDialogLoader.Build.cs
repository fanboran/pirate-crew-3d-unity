// AseDialogLoader 的声明构建分片。
// 入口与契约见 AseDialogLoader.cs。
// 职责：xml 元素分派、通用属性与尺寸属性应用（widget_loader.cpp）。

using System.Collections.Generic;
using System.Xml.Linq;
using CheckersBrawl.UI.Stick.Controls;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

using CheckersBrawl.UI.Controls;

namespace CheckersBrawl.UI.DebugUi
{
    public static partial class AseDialogLoader
    {
        // ------------------------------------------------------------------
        // 构建：xml → AwNode（控件即刻建好，尺寸由 hint/Layout 管）
        // ------------------------------------------------------------------

        sealed class BuildContext
        {
            public string WidgetName;
            public Result Result;
            public RectTransform Window;

            /// <summary>@.key → 本 widget 节；@section.key → 跨节；@general.x → [general]。</summary>
            public string Text(string raw, string fallback = null)
            {
                if (string.IsNullOrEmpty(raw))
                    return fallback ?? string.Empty;
                if (!raw.StartsWith("@"))
                    return raw.Replace("&", string.Empty);
                string body = raw.Substring(1);
                int cut = body.IndexOf('.');
                if (cut < 0)
                    return fallback ?? raw;
                string section = cut == 0 ? WidgetName : body.Substring(0, cut);
                string value = AseStrings.Get(section, body.Substring(cut + 1));
                return string.IsNullOrEmpty(value) ? fallback ?? raw : value.Replace("&", string.Empty);
            }

            public void RegisterId(string id, Component c)
            {
                if (!string.IsNullOrEmpty(id) && c != null)
                    Result.ById[id] = c;
            }

            public void RegisterNode(string id, AwNode node)
            {
                if (!string.IsNullOrEmpty(id) && node != null)
                    Result.NodeById[id] = node;
            }
        }

        static AwNode BuildNode(XElement el, RectTransform parent, BuildContext ctx)
        {
            AwNode node;
            switch (el.Name.LocalName)
            {
                case "box":
                case "vbox":
                case "hbox":
                case "boxfiller":
                    node = BuildBox(el, parent, ctx);
                    break;
                case "grid":
                    node = BuildGrid(el, parent, ctx);
                    break;
                case "separator":
                    node = BuildSeparator(el, parent, ctx);
                    break;
                case "label":
                    node = BuildLabel(el, parent, ctx);
                    break;
                case "entry":
                case "expr":
                    node = BuildEntry(el, parent, ctx);
                    break;
                case "check":
                    node = BuildCheck(el, parent, ctx);
                    break;
                case "buttonset":
                    node = BuildButtonset(el, parent, ctx);
                    break;
                case "combobox":
                    node = BuildCombobox(el, parent, ctx);
                    break;
                case "button":
                    node = BuildButton(el, parent, ctx);
                    break;
                default:
                    global::CheckersBrawl.Core.Log.Error("[AseDialogLoader] 未实现语义 <" + el.Name.LocalName
                        + ">（" + ctx.WidgetName + "）跳过——覆盖表登记");
                    return null;
            }
            if (node == null)
                return null;
            ApplyXmlFlags(node, el);
            ApplySizeAttrs(node, el);
            return node;
        }

        /// <summary>widget_loader.cpp:551-651 的通用属性：visible/expansive（+boxfiller）。</summary>
        static void ApplyXmlFlags(AwNode node, XElement el)
        {
            if (Attr(el, "visible") == "false")
            {
                node.Hidden = true;
                if (node.Host != null)
                    node.Host.gameObject.SetActive(false);
            }
            if (el.Name.LocalName == "boxfiller" || Attr(el, "expansive") == "true")
                node.Expansive = true;
        }

        /// <summary>widget_loader.cpp:653-668：width→min=max=width；min/max 缺侧回自然 hint/INT_MAX。</summary>
        static void ApplySizeAttrs(AwNode node, XElement el)
        {
            string width = Attr(el, "width"), height = Attr(el, "height");
            string minw = Attr(el, "minwidth"), minh = Attr(el, "minheight");
            string maxw = Attr(el, "maxwidth"), maxh = Attr(el, "maxheight");
            if (width != null) { if (minw == null) minw = width; if (maxw == null) maxw = width; }
            if (height != null) { if (minh == null) minh = height; if (maxh == null) maxh = height; }
            if (minw == null && minh == null && maxw == null && maxh == null)
                return;

            Vector2 raw = node.RawMeasure(0, 0);
            node.MinW = SizeAttr(minw, raw.x);
            node.MinH = SizeAttr(minh, raw.y);
            node.MaxW = Mathf.Max(node.MinW, SizeAttr(maxw, int.MaxValue));
            node.MaxH = Mathf.Max(node.MinH, SizeAttr(maxh, int.MaxValue));
        }

        static float SizeAttr(string s, float fallback)
        {
            return s != null && int.TryParse(s, out int v) && v > 0 ? v : fallback;
        }

        /// <summary>convert_align_value_to_flags（widget_loader.cpp:740-777）全 token；
        /// 位值与 ui::align 一致（base.h:41-49）。</summary>
        static int EncodeAlign(string attr)
        {
            int flags = 0;
            if (string.IsNullOrEmpty(attr))
                return flags;
            foreach (string tok in attr.Split(' '))
            {
                switch (tok)
                {
                    case "horizontal": flags |= HORIZONTAL; break;
                    case "vertical": flags |= VERTICAL; break;
                    case "left": flags |= LEFT; break;
                    case "center": flags |= CENTER; break;
                    case "right": flags |= RIGHT; break;
                    case "top": flags |= TOP; break;
                    case "middle": flags |= MIDDLE; break;
                    case "bottom": flags |= BOTTOM; break;
                    case "homogeneous": flags |= 0x01000000; break;
                }
            }
            return flags;
        }
    }
}
