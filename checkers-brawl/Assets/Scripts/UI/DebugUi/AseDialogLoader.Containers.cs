// AseDialogLoader 的容器控件分片。
// 入口与契约见 AseDialogLoader.cs。
// 职责：盒 / 网格 / 按钮组的建件与子件装配。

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
        static AwNode BuildBox(XElement el, RectTransform parent, BuildContext ctx)
        {
            string n = el.Name.LocalName;
            bool horizontal;
            if (n == "hbox" || n == "boxfiller")
                horizontal = true;
            else if (n == "vbox")
                horizontal = false;
            else
                // widget_loader.cpp:122-131：<box> 只认 horizontal/vertical；两者皆无 → align 无横位
                // → Box::onResize 走 else 分支（纵轴）。
                horizontal = Attr(el, "horizontal") == "true";

            RectTransform host = UiKit.CreateRect(
                el.Attribute("id")?.Value ?? (horizontal ? "HBox" : "VBox"), parent);
            ctx.RegisterId(el.Attribute("id")?.Value, host);
            UiLayout.Ignore(host.gameObject);

            var box = new BoxNode
            {
                Horizontal = horizontal,
                Homogeneous = Attr(el, "homogeneous") == "true",
                ChildSpacing = DefaultChildSpacing,   // skin_theme.cpp:1154
                Border = IntAttr(el, "border", 0),
                Host = host,
            };
            // noborders（widget_loader.cpp:639-641）先归零；childspacing 属性后置覆盖。
            if (Attr(el, "noborders") == "true")
                box.ChildSpacing = 0;
            if (Attr(el, "childspacing") != null)
                box.ChildSpacing = IntAttr(el, "childspacing", box.ChildSpacing);
            box.Expansive = n == "boxfiller";
            ctx.RegisterNode(el.Attribute("id")?.Value, box);

            foreach (XElement child in el.Elements())
            {
                AwNode node = BuildNode(child, host, ctx);
                if (node == null)
                    node = new LeafNode { Rect = CreateDummy(host), Hint = () => Vector2.zero, Hidden = true };
                box.Kids.Add(node);
                box.Expansive2.Add(node.Expansive);
            }
            return box;
        }

        static RectTransform CreateDummy(RectTransform host)
        {
            RectTransform dummy = UiKit.CreateRect("Skipped", host);
            UiLayout.Ignore(dummy.gameObject);
            dummy.gameObject.SetActive(false);
            return dummy;
        }

        static AwNode BuildGrid(XElement el, RectTransform parent, BuildContext ctx)
        {
            int columns = IntAttr(el, "columns", 0);
            if (columns <= 0)
            {
                // widget_loader.cpp:250-257：无 columns 不建 Grid（元素被丢弃）。
                global::CheckersBrawl.Core.Log.Error("[AseDialogLoader] <grid> 缺 columns（" + ctx.WidgetName + "）跳过");
                return null;
            }

            RectTransform host = UiKit.CreateRect(el.Attribute("id")?.Value ?? "Grid", parent);
            ctx.RegisterId(el.Attribute("id")?.Value, host);
            UiLayout.Ignore(host.gameObject);

            var grid = new GridNode
            {
                Columns = columns,
                SameWidthColumns = Attr(el, "same_width_columns") == "true",
                ChildSpacing = DefaultChildSpacing,   // skin_theme.cpp:1174
                Border = IntAttr(el, "border", 0),
                Host = host,
            };
            if (Attr(el, "noborders") == "true")
                grid.ChildSpacing = 0;
            if (Attr(el, "childspacing") != null)
                grid.ChildSpacing = IntAttr(el, "childspacing", grid.ChildSpacing);
            ctx.RegisterNode(el.Attribute("id")?.Value, grid);

            foreach (XElement child in el.Elements())
            {
                AwNode node = BuildNode(child, host, ctx);
                if (node == null)
                {
                    grid.AddCell(new LeafNode { Rect = CreateDummy(host), Hint = () => Vector2.zero, Hidden = true },
                        1, 1, 0);
                    continue;
                }
                int hspan = IntAttr(child, "cell_hspan", 1);
                int vspan = IntAttr(child, "cell_vspan", 1);
                int align = EncodeAlign(Attr(child, "cell_align"));   // convert_align_value_to_flags
                grid.AddCell(node, hspan, vspan, align);
            }
            return grid;
        }

        static AwNode BuildButtonset(XElement el, RectTransform parent, BuildContext ctx)
        {
            int columns = IntAttr(el, "columns", 0);
            if (columns <= 0)
            {
                global::CheckersBrawl.Core.Log.Error("[AseDialogLoader] <buttonset> 缺 columns（" + ctx.WidgetName + "）跳过");
                return null;
            }

            RectTransform host = UiKit.CreateRect(el.Attribute("id")?.Value ?? "ButtonSet", parent);
            ctx.RegisterId(el.Attribute("id")?.Value, host);
            UiLayout.Ignore(host.gameObject);

            // ButtonSet : Grid（button_set.cpp:194-208）：noBorderNoChildSpacing + buttonset 样式
            // gap-rows=-3 / gap-columns=-1（theme.xml:1070）。
            var grid = new GridNode
            {
                Columns = columns,
                SameWidthColumns = false,
                ChildSpacing = 0,      // noBorderNoChildSpacing
                Border = 0,
                ColGap = -1,
                RowGap = -3,
                Host = host,
            };
            ctx.RegisterNode(el.Attribute("id")?.Value, grid);

            var controls = new List<Button>();
            foreach (XElement itemEl in el.Elements("item"))
            {
                string text = ctx.Text(itemEl.Attribute("text")?.Value);
                string icon = itemEl.Attribute("icon")?.Value;
                int hspan = IntAttr(itemEl, "hspan", 1);
                int vspan = IntAttr(itemEl, "vspan", 1);
                bool hasIcon = !string.IsNullOrEmpty(icon) && PixelSkin.Ase(icon) != null;
                bool hasText = !string.IsNullOrEmpty(text);

                float textW = TextWidth(text);
                Vector2 iconSize = hasIcon ? PixelSkin.Ase(icon).rect.size : Vector2.zero;

                Button item;
                Vector2 hint;
                if (hasIcon)
                {
                    var iconItem = SketchButtonSetIcon.Create(host, "Item_" + text, text, icon,
                        Vector2.zero, new Vector2(60f, 36f));
                    item = iconItem;
                    if (hasText)
                    {
                        // buttonset_item_text_top_icon_bottom：border 3/5 + padding-top2/bottom1，
                        // text align top / icon align bottom（theme.xml:1108-1122）。
                        hint = CalcHint(3, 3, 3, 5, 0, 2, 0, 1,
                            textW, LineH, TOP, iconSize.x, iconSize.y, BOTTOM);
                    }
                    else
                    {
                        // buttonset_item_icon：仅 icon（theme.xml:1081-1085）。
                        hint = CalcHint(3, 3, 3, 5, 0, 0, 0, 0,
                            0f, 0f, CENTER | MIDDLE, iconSize.x, iconSize.y, CENTER | MIDDLE);
                    }
                }
                else
                {
                    var textItem = SketchButtonSet.Create(host, "Item_" + text, text,
                        DebugWindowKit.HandFont, UiSkin.Font.Tiny,
                        Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(60f, 16f));
                    item = textItem;
                    // buttonset_item_text：border 3/5 + padding=1（theme.xml:1098-1107）。
                    hint = CalcHint(3, 3, 3, 5, 1, 1, 1, 1,
                        textW, LineH, CENTER | MIDDLE, 0f, 0f, CENTER | MIDDLE);
                }

                controls.Add(item);
                grid.AddCell(new LeafNode
                {
                    Rect = (RectTransform)item.transform,
                    Hint = () => hint,
                }, hspan, vspan, HORIZONTAL | VERTICAL);   // button_set.cpp:257
            }

            // 互斥单选（buttonset 语义）
            for (int i = 0; i < controls.Count; i++)
            {
                int captured = i;
                controls[i].onClick.AddListener(() =>
                {
                    for (int j = 0; j < controls.Count; j++)
                        SetActive(controls[j], j == captured);
                });
            }
            if (controls.Count > 0)
                SetActive(controls[0], true);
            ctx.RegisterId(el.Attribute("id")?.Value, controls.Count > 0 ? controls[0] : null);
            return grid;
        }

        static void SetActive(Button item, bool on)
        {
            if (item is SketchButtonSet s)
                s.Active = on;
            else if (item is SketchButtonSetIcon i)
                i.Active = on;
        }
    }
}
