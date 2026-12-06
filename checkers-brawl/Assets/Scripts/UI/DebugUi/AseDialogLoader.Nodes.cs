// AseDialogLoader 的布局节点模型分片。
// 入口与契约见 AseDialogLoader.cs。
// 职责：AwNode / LeafNode / BoxNode 的尺寸提示与落位（ui::Widget / ui::Box 移植）。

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
        // 本地字体度量替身（Aseprite Mini 位图字 → 本地 FusionPixel 位图档；
        // 字体偏差已在交接档登记，这里只把"行盒/字符宽"落成常量以便布局逐行对应）
        // ------------------------------------------------------------------

        /// <summary>本地 Tiny 位图字行盒（Aseprite Mini lineHeight 的替身）。</summary>
        const float LineH = 8f;
        /// <summary>本地 "w" 字符估宽（Aseprite mini font->textLength("w") 的替身）。</summary>
        const float WChar = 5f;
        /// <summary>2 × getCaretSize().w（skin_theme.cpp:1312：2*guiscale()）。</summary>
        const float Caret2 = 4f;
        /// <summary>entry.cpp:41 kMaxWidthHintForEntry。</summary>
        const float MaxEntryHintW = 400f;
        /// <summary>ui::Box/Grid 默认 childSpacing（skin_theme.cpp:1154/1174：4*guiscale）。</summary>
        const int DefaultChildSpacing = 4;

        // ------------------------------------------------------------------
        // ui::align 位标志（src/ui/base.h:41-49）——不是自造的 0x1/0x2/0x4
        // ------------------------------------------------------------------

        const int HORIZONTAL = 0x00010000;
        const int VERTICAL = 0x00020000;
        const int LEFT = 0x00040000;
        const int CENTER = 0x00080000;
        const int RIGHT = 0x00100000;
        const int TOP = 0x00200000;
        const int MIDDLE = 0x00400000;
        const int BOTTOM = 0x00800000;

        static int AlignH(int a) => a & (LEFT | CENTER | RIGHT);
        static int AlignV(int a) => a & (TOP | MIDDLE | BOTTOM);

        /// <summary>C++ 整型除法（截断向零）——guiscaled_div/除法同口径。</summary>
        static float IDiv(float a, float b)
        {
            if (Mathf.Approximately(b, 0f))
                return 0f;
            return (int)(a / b);
        }

        /// <summary>guiscaled_center(p, s1, s2)，guiscale=1（scale.h）。</summary>
        static float Center(float p, float s1, float s2)
        {
            return p + ((int)s1 / 2) - ((int)s2 / 2);
        }

        static float Sign(float v) => v < 0f ? -1f : 1f;

        // ------------------------------------------------------------------
        // 布局域模型（ui::Widget 的移植载体）
        // ------------------------------------------------------------------

        /// <summary>布局节点：盒（box/grid）或叶子控件。Measure/Layout 分别移植
        /// sizeHint/onResize；叶子带 UGUI 件与 hint 委托。</summary>
        internal abstract class AwNode
        {
            /// <summary>minSize（widget_loader.cpp:653-668：width→min=max，minwidth…）。</summary>
            public float MinW, MinH;
            /// <summary>maxSize（同上；缺省 INT_MAX）。</summary>
            public float MaxW = int.MaxValue, MaxH = int.MaxValue;
            public bool Hidden;
            /// <summary>widget isExpansive()（widget_loader.cpp:627-628 / BoxFiller）。</summary>
            public bool Expansive;
            /// <summary>盒/格宿主件（叶子=控件本体；置 Hidden 时宿主随动失活）。</summary>
            public RectTransform Host;

            /// <summary>未夹 min/max 的 sizeHint（盒=Box/Grid::onSizeHint 移植；叶子=控件 hint）。</summary>
            internal abstract Vector2 RawMeasure(int fitW, int fitH);

            /// <summary>sizeHint(fitIn)（widget.cpp:1480-1493：结果夹 [min,max]）。</summary>
            public Vector2 Measure(int fitW, int fitH)
            {
                Vector2 r = RawMeasure(fitW, fitH);
                return new Vector2(Mathf.Clamp(r.x, MinW, MaxW), Mathf.Clamp(r.y, MinH, MaxH));
            }

            /// <summary>sizeHint()（fitIn = (0,0)）。</summary>
            public Vector2 Measure() => Measure(0, 0);

            /// <summary>setBounds(x,y,w,h)（绝对坐标，相对窗内容原点）。</summary>
            public abstract void Layout(int x, int y, int w, int h);
        }

        internal sealed class LeafNode : AwNode
        {
            public RectTransform Rect;
            public System.Func<Vector2> Hint;
            /// <summary>布局后的内件跟随回调（分隔线铺到格宽）。</summary>
            public System.Action<float> Resize;

            internal override Vector2 RawMeasure(int fitW, int fitH) => Hint();

            public override void Layout(int x, int y, int w, int h)
            {
                UiKit.PlaceTopLeft(Rect, x, y, new Vector2(w, h));
                Resize?.Invoke(w);
            }
        }

        /// <summary>盒（box.cpp 移植）。Horizontal=横向排布；Homogeneous=等分；
        /// Expansive 是**子件级**标志（与 Kids 平行）。</summary>
        internal sealed class BoxNode : AwNode
        {
            /// <summary>ui::Box align 的 HORIZONTAL 位；false 走 else 分支（纵轴）。</summary>
            public bool Horizontal;
            public bool Homogeneous;
            /// <summary>skin_theme.cpp:1154：Box childSpacing = 4*guiscale。</summary>
            public int ChildSpacing = DefaultChildSpacing;
            /// <summary>xml border 属性（widget_loader.cpp:643-646）。</summary>
            public int Border;
            public readonly List<AwNode> Kids = new List<AwNode>();
            public readonly List<bool> Expansive2 = new List<bool>();

            // Box::onSizeHint（box.cpp:33-91）：ADD_CHILD_SIZE / FINAL_ADJUSTMENT 宏逐行。
            internal override Vector2 RawMeasure(int fitW, int fitH)
            {
                int visibleChildren = 0;
                for (int i = 0; i < Kids.Count; i++)
                    if (!Kids[i].Hidden)
                        visibleChildren++;

                float prefW = 0f, prefH = 0f;
                float fitInW = Horizontal ? fitW : 0f;
                float fitInH = Horizontal ? 0f : fitH;

                for (int i = 0; i < Kids.Count; i++)
                {
                    if (Kids[i].Hidden)
                        continue;
                    Vector2 childSize = Kids[i].Measure(Mathf.RoundToInt(fitInW), Mathf.RoundToInt(fitInH));
                    if (Horizontal)
                    {
                        if (Homogeneous) prefW = Mathf.Max(prefW, childSize.x);
                        else prefW += childSize.x;
                        prefH = Mathf.Max(prefH, childSize.y);
                        fitInW = Mathf.Max(0f, fitInW - prefW);   // ADD_CHILD_SIZE
                    }
                    else
                    {
                        if (Homogeneous) prefH = Mathf.Max(prefH, childSize.y);
                        else prefH += childSize.y;
                        prefW = Mathf.Max(prefW, childSize.x);
                        fitInH = Mathf.Max(0f, fitInH - prefH);   // ADD_CHILD_SIZE(h,w)
                    }
                }

                if (visibleChildren > 0)
                {
                    if (Horizontal)
                    {
                        if (Homogeneous) prefW *= visibleChildren;  // FINAL_ADJUSTMENT
                        prefW += ChildSpacing * (visibleChildren - 1);
                    }
                    else
                    {
                        if (Homogeneous) prefH *= visibleChildren;
                        prefH += ChildSpacing * (visibleChildren - 1);
                    }
                }
                prefW += 2 * Border;   // box.cpp:87-88 border
                prefH += 2 * Border;
                return new Vector2(prefW, prefH);
            }

            // Box::onResize LAYOUT_CHILDREN（box.cpp:95-140，主轴/跨轴参数化）。
            public override void Layout(int x, int y, int w, int h)
            {
                // setBounds 先落宿主（widget.cpp setBounds：盒的 bounds 就是它的真实矩形，
                // 子件坐标相对它）。宿主不摆 = CreateRect 裸默认（拉伸锚 + sizeDelta(100,100) +
                // 垂直居中），子件锚在幽灵矩形顶上，整体平移 (parentH-100)/2——new_sprite
                // 首行 67px 死区即此（窗口高 223：(223-100)/2 + 17 = 67）。
                if (Host != null)
                    UiKit.PlaceTopLeft(Host, x, y, new Vector2(w, h));

                int visibleChildren = 0, expansiveChildren = 0;
                for (int i = 0; i < Kids.Count; i++)
                    if (!Kids[i].Hidden)
                    {
                        visibleChildren++;
                        if (Expansive2[i]) expansiveChildren++;
                    }
                if (visibleChildren == 0)
                    return;

                float innerW = w - 2 * Border;
                float innerH = h - 2 * Border;
                float availMain = Horizontal ? innerW : innerH;
                float crossSize = Horizontal ? innerH : innerW;
                // box.cpp:154-161：availSize = childrenBounds().size(); prefSize = sizeHint(availSize) - border
                Vector2 pref = Measure(Mathf.RoundToInt(innerW), Mathf.RoundToInt(innerH));
                float prefMain = (Horizontal ? pref.x : pref.y) - 2 * Border;
                float availExtraSize = availMain - prefMain;
                availMain -= ChildSpacing * (visibleChildren - 1);

                float homogeneousSize = 0f;
                if (Homogeneous)
                    homogeneousSize = IDiv(availMain, visibleChildren);   // box.cpp:99-100

                float mainPos = Border;    // 子件用盒内相对坐标（宿主已落位到 (x,y)）——
                float crossStart = Border; // 若传窗口绝对坐标，嵌套盒会层层叠加宿主偏移

                int i2 = 0, j = 0;
                for (int k = 0; k < Kids.Count; k++)
                {
                    AwNode kid = Kids[k];
                    if (kid.Hidden)
                        continue;

                    float size;
                    if (Homogeneous)
                    {
                        size = i2 < visibleChildren - 1 ? homogeneousSize : availMain;   // 末件吃余
                    }
                    else
                    {
                        // size = child->sizeHint(availSize).<main>
                        Vector2 m = Horizontal
                            ? kid.Measure(Mathf.RoundToInt(availMain), Mathf.RoundToInt(crossSize))
                            : kid.Measure(Mathf.RoundToInt(crossSize), Mathf.RoundToInt(availMain));
                        size = Horizontal ? m.x : m.y;

                        if (Expansive2[k])
                        {
                            float extraSize = IDiv(availExtraSize, expansiveChildren - j);
                            size += extraSize;
                            availExtraSize -= extraSize;
                            if (++j == expansiveChildren)
                                size += availExtraSize;
                        }
                        else
                        {
                            float natural = Horizontal ? kid.Measure().x : kid.Measure().y;
                            availExtraSize -= size - natural;
                        }
                    }

                    size = Mathf.Clamp(size, Horizontal ? kid.MinW : kid.MinH, Horizontal ? kid.MaxW : kid.MaxH);
                    float cross = Mathf.Clamp(crossSize, Horizontal ? kid.MinH : kid.MinW,
                        Horizontal ? kid.MaxH : kid.MaxW);
                    if (Horizontal)
                        kid.Layout(Mathf.RoundToInt(mainPos), Mathf.RoundToInt(crossStart),
                            Mathf.RoundToInt(size), Mathf.RoundToInt(cross));
                    else
                        kid.Layout(Mathf.RoundToInt(crossStart), Mathf.RoundToInt(mainPos),
                            Mathf.RoundToInt(cross), Mathf.RoundToInt(size));

                    mainPos += size + ChildSpacing;   // defChildPos.<main> += size + childSpacing
                    availMain -= size;
                    i2++;
                }
            }
        }
    }
}
