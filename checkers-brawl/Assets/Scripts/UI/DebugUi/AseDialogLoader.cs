using System.Collections.Generic;
using System.Xml.Linq;
using CheckersBrawl.UI.Stick.Controls;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

using CheckersBrawl.UI.Controls;

namespace CheckersBrawl.UI.DebugUi
{
    /// <summary>
    /// **Aseprite widgets.xml 通用装载器**（创始人裁决「以库为源·原封复刻」；本版走查后
    /// 把残差项升级为**逐行移植**——数值/分支结构对应源码，见各段行号引用）。
    ///
    /// 【与源码的对应】
    /// - AwNode = ui::Widget 布局域（min/max/hidden/childspacing/spans/align）；
    /// - BoxNode = ui::Box（box.cpp:33-170）：
    ///   · RawMeasure = Box::onSizeHint（ADD_CHILD_SIZE / FINAL_ADJUSTMENT 宏逐行，
    ///     含 fitIn 递减；border 计入 hint）；
    ///   · Layout = Box::onResize LAYOUT_CHILDREN（box.cpp:95-140）——**注意**：源码宏
    ///     形参 (x,y,w,h) 在宏体里未使用（宏体写死 .w/.x），纵盒分支 LAYOUT_CHILDREN(y,x,h,w)
    ///     因此无效果；本移植按 onSizeHint 同类宏的可参数化语义恢复主轴/跨轴参数化
    ///     （否则 vbox 会横排，与观测行为矛盾），此为对源码宏形参失效的处理，见交接档偏差表；
    /// - GridNode = ui::Grid（grid.cpp 全文）：Cell 占位（putWidgetInCell hspan/vspan）、
    ///   calculateStripSize、expandStrip、incColSize/incRowSize、distributeStripSize
    ///   （余数给**最后一根**可扩展条）、onResize 的 align 落格——数值逐行；
    /// - ButtonSet = app::ButtonSet : ui::Grid（button_set.cpp:243-257）——条目 align
    ///   HORIZONTAL|VERTICAL，gap = buttonset 样式 gap-rows=-3 / gap-columns=-1
    ///   （theme.xml:1070），childSpacing 0（noBorderNoChildSpacing）；
    /// - 控件 hint 统一走 theme.cpp calcWidgetMetrics 口径（border + padding + text/icon
    ///   对齐合并，theme.cpp:782-829）：Button/Check/Buttonset 条目/Separator/Label；
    /// - Entry hint = entry.cpp:479-493（w 受 kMaxWidthHintForEntry=400 夹）；
    /// - XML 属性语义 = app::WidgetLoader（widget_loader.cpp:551-685）：expansive /
    ///   homogeneous / visible / width·minwidth·maxwidth·height… / border / childspacing /
    ///   box horizontal·vertical（缺省=既非横也非纵→走 else 的纵轴）/ boxfiller / grid columns /
    ///   cell_hspan·cell_vspan·cell_align（convert_align_value_to_flags 全 token，base.h 位值）。
    ///
    /// 【已知偏差（登记）】字体用 FusionPixel 位图档非 Aseprite Mini，故文本宽用本地估宽、
    /// 行盒用 <see cref="LineH"/> 常量为 Mini lineHeight 的替身；style 自带的 min/max 尺寸
    /// （如 dir_item width/height）未解析（只解析元素级 width/height/minwidth…）；
    /// combobox hint 仍近似（源 ComboBox 复合件未逐行）；窗框高度含本端标题带 15。
    /// </summary>
    public static partial class AseDialogLoader
    {
        /// <summary>装载结果：窗根 + id→控件字典（xml 的 id 属性，供"cmd 层"接线）。</summary>
        public sealed class Result
        {
            public RectTransform Window;
            public readonly Dictionary<string, Component> ById = new Dictionary<string, Component>();
            internal readonly Dictionary<string, AwNode> NodeById = new Dictionary<string, AwNode>();
            internal AwNode Root;
            internal float InnerW;

            public T Get<T>(string id) where T : class
            {
                return ById.TryGetValue(id, out Component c) ? c as T : null;
            }

            /// <summary>盒当前是否隐藏（cmd 层切换用）。</summary>
            public bool IsHidden(string id)
            {
                return NodeById.TryGetValue(id, out AwNode node) && node.Hidden;
            }

            /// <summary>隐藏/显示一个盒并**重排收窗高**（隐藏的盒不占高度）。</summary>
            public void SetHidden(string id, bool hidden)
            {
                if (!NodeById.TryGetValue(id, out AwNode node))
                    return;
                node.Hidden = hidden;
                if (node.Host != null)
                    node.Host.gameObject.SetActive(!hidden);
                Reflow();
            }

            /// <summary>按当前可见子件重跑布局与窗高（cmd 层动态改显隐后调用）。</summary>
            public void Reflow()
            {
                if (Window == null || Root == null)
                    return;
                ApplyLayout(Root, Window, InnerW, Root.Measure().y);
            }
        }

        /// <summary>装载 data/widgets/&lt;widgetName&gt;.xml 为可交互窗。</summary>
        public static Result Load(string widgetName, Transform overlay, Vector2 topLeft)
        {
            // 本装载器是调试面板的物料入口（widgets.xml 声明资产 +
            // 可拖调试窗）：正式包物理断供，Resources 不装、窗口不建；编辑器/开发构建不受影响。
#if !UNITY_EDITOR && !DEVELOPMENT_BUILD
            return null;
#else
            TextAsset xmlAsset = Resources.Load<TextAsset>("AseWidgets/" + widgetName);
            if (xmlAsset == null)
            {
                global::CheckersBrawl.Core.Log.Error("[AseDialogLoader] 找不到声明资产 AseWidgets/" + widgetName
                    + "（菜单 CheckersBrawl/同步 Aseprite widgets 资产）");
                return null;
            }

            XDocument doc;
            try { doc = XDocument.Parse(xmlAsset.text); }
            catch (System.Exception e)
            {
                global::CheckersBrawl.Core.Log.Error("[AseDialogLoader] xml 解析失败 " + widgetName + "：" + e.Message);
                return null;
            }
            XElement win = doc.Root?.Element("window");
            if (win == null)
            {
                global::CheckersBrawl.Core.Log.Error("[AseDialogLoader] " + widgetName + " 无 <window> 根件。");
                return null;
            }

            var ctx = new BuildContext { WidgetName = widgetName, Result = new Result() };
            string title = ctx.Text(win.Attribute("text")?.Value, fallback: widgetName);
            RectTransform window = DebugWindowKit.CreateWindow(overlay, "AseDlg_" + widgetName, title,
                topLeft, Vector2.zero, closeButton: true, helpButton: win.Attribute("help") != null);
            ctx.Window = window;
            ctx.RegisterId(win.Attribute("id")?.Value, window);

            // 内容 = window 下第一个盒；无盒则直接排 window 子件
            XElement content = FirstLayoutChild(win) ?? win;
            AwNode root = BuildNode(content, window, ctx);
            if (root == null)
                root = new BoxNode { Horizontal = false, Host = window };   // 无盒可排（内容为空）

            // 两遍：Measure（自然尺寸）→ Layout（按窗内宽落位）——同 aseprite 先 sizeHint 后 setBounds
            Vector2 hint = root.Measure();
            float innerW = Mathf.Max(MinInnerW, hint.x);
            ApplyLayout(root, window, innerW, hint.y);
            ctx.Result.Window = window;
            ctx.Result.Root = root;      // cmd 层 SetHidden/Reflow 用
            ctx.Result.InnerW = innerW;
            return ctx.Result;
#endif
        }

        /// <summary>按内容高落位根盒并同步窗高。窗高须含顶部 inset（内容自 ContentTop 起排）。</summary>
        static void ApplyLayout(AwNode root, RectTransform window, float innerW, float contentH)
        {
            root.Layout(Mathf.RoundToInt(DebugWindowKit.Pad),
                Mathf.RoundToInt(DebugWindowKit.ContentTopOf(window)),
                Mathf.RoundToInt(innerW), Mathf.RoundToInt(contentH));
            window.sizeDelta = new Vector2(innerW + DebugWindowKit.Pad * 2f,
                DebugWindowKit.ContentTopOf(window) + contentH + DebugWindowKit.Pad);
        }

        const float MinInnerW = 150f;

        static XElement FirstLayoutChild(XElement el)
        {
            foreach (XElement child in el.Elements())
            {
                string n = child.Name.LocalName;
                if (n == "box" || n == "vbox" || n == "hbox" || n == "boxfiller" || n == "grid")
                    return child;
            }
            return null;
        }

    }
}
