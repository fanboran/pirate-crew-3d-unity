// BeveledPixelSpriteBuilder 的 几何常量与色阶结构 分片。
// 入口与契约见 BeveledPixelSpriteBuilder.cs。
// 本文件只含搬运成员，逻辑未改。

using System;
using UnityEngine;
using Tone = PirateCrew.UI.PixelTone;

namespace PirateCrew.EditorTools
{
    public static partial class BeveledPixelSpriteBuilder
    {
        // ==================================================================
        // 一、几何常量（单位 u = 基本像素；改这些数字前先读类头 §一）
        // ==================================================================

        /// <summary>
        /// 基本单位（px）。【×1 终局（2026-09-25 裁决）】1 设计格 = 1 贴图像素 = 1 画布像素，
        /// 模板/几何落盘不再乘任何倍率；本常量只余画布密度语义（CanvasScaler scaleFactor，
        /// 画布 = 屏幕 ÷ <see cref="Unit"/>）与评审图放大倍率。Aseprite 直切件天然 1:1。
        /// </summary>
        public const int Unit = PirateCrew.UI.PixelSkin.Unit;

        /// <summary>Track / Tab / 投影网格贴图边长（px，×1 后 = 设计格数）。只影响"最小可渲染尺寸"。</summary>
        public const int PlateSize = 18;

        /// <summary>Track/投影的九宫格切片（px）= 黑环 1 格 + 唇边 1 格（×1 设计格）。</summary>
        public const int PlateBorder = 2;

        /// <summary>条槽五段带切片（INK/外环/斜面/内暗线/槽底各 1 格），不随面板收档。</summary>
        public const int TrackBorder = 4;

        /// <summary>低于这个尺寸装配就不能用九宫格（角会切进内容区）。装配侧应断言。</summary>
        public const int PlateMinRender = PlateBorder * 2;

        /// <summary>
        /// 切角深度（**单位数**，不是像素数；1 单位 = <see cref="Unit"/> px）。
        /// 1 = 每个角切掉**一个 2×2 的整格**（默认）；2 = 切两格（4px → 2px 阶梯）；0 = 方角。
        ///
        /// 【为什么默认 1】两处实测摆在一起看就清楚了：
        ///   · 参照的**面板**角（成就内板）切掉的是**一个格子**（1px 体系里 1 格）→ 换算到 2px 体系 = 1 格 = 2px；
        ///   · 参照的**条状件端头**是 4px → 2px → 0 的阶梯（= 2 格），但那是"条的斜切端"，不是面板角。
        /// 面板角取前者。试过 2 格：整块（12u 见方）看起来开始"变圆"，与 chunky 的取向相抵。
        /// 【4b 复核项】嫌角小改 `2`（条状件端头那档），要方角改 `0`。改一处即全族生效。
        /// </summary>
        public const int ChamferDepthUnits = 0;   // 【2026-09-24 走查】豁口观感否决——方角（本类文档原话：要方角改 0）

        /// <summary>
        /// 某点是否落在切角里（<c>true</c> = 透明）。
        ///
        /// 判据 <c>floor(dx / u) + floor(dy / u) &lt; 深度</c>：把到两边界的距离**量化到基本单位**再相加，
        /// 于是切掉的永远是**整格**（45° 折线落在 2px 网格上），不会出现半个格子的锯齿。
        ///
        /// 【实测依据】参照条状件端头从角向内的切深是 **4px（第一带）→ 2px（第二带）→ 0px**——
        /// 逐格累计正好是"深度 2 格"。若按像素判（<c>dx + dy &lt; 2</c>），得到的是
        /// 2px → 1px → 0px 的 45° 锯齿：几何上是 45° 斜边，但在 2px 体系里**离格**，
        /// 视觉上既不平也不斜，读成"缺角"。这是本类第一次实现时踩的坑。
        /// </summary>
        static bool IsChamfer(int x, int y, int n)
        {
            // 拷进局部量再比较：直接比 const 会被编译器折叠成恒真/恒假，给守卫报 CS0162
            // （"改成 0 = 全族方角"的用法要在，不能删守卫）。
            int depth = ChamferDepthUnits;
            if (depth <= 0)
                return false;
            int dx = Math.Min(x, n - 1 - x);
            int dy = Math.Min(y, n - 1 - y);
            return dx + dy < depth;
        }

        /// <summary>切角像素总数（4 个角 × <c>深度×(深度+1)/2</c> 个格；×1 后 1 格 = 1px）。</summary>
        public static int ChamferPixelCount()
        {
            int d = ChamferDepthUnits;
            return d <= 0 ? 0 : 4 * (d * (d + 1) / 2);
        }

        /// <summary>Fill 贴图边长（px）：上 1 亮 / 中 4 主体 / 下 1 暗（×1 设计格）。</summary>
        public const int FillSize = 6;

        /// <summary>Fill 的上下切片边框 = 1（亮/暗带各一层）；右端另有 1 宽的"前缘"列。</summary>
        public const int FillBorder = 1;

        /// <summary>Fill 的最低可渲染高度（上下两层带）。低于它带会被压没。</summary>
        public const int FillMinRender = FillBorder * 2;

        /// <summary>
        /// 按压态的元素位移。【已退役（×1 终局）】theme &lt;parts&gt; 无 button_pressed——
        /// Aseprite 按钮只有 normal/hot/focused/selected 四态，按压位移是自创语言，
        /// 随全量对齐波整体废除（按钮按压反馈 = hot 皮保持，见 <c>SketchButton</c>）。
        /// </summary>
        [Obsolete("按压位移已随 ×1 终局退役（theme 无按压皮）", true)]
        public static readonly Vector2 PressOffset = Vector2.zero;

        /// <summary>
        /// 悬停态的色阶上抬比例：每档向亮侧邻档混这个比例（S4 顶档除外，见类头 §三）。
        /// 0.25 在实机看只够"仔细看才不同"（创始人 2026-09-22 走查"悬停和按压太不明显"），
        /// 提到 0.5 —— 抬升仍夹在原值与亮邻之间（单调与锁板都成立），但一眼可辨。
        /// </summary>
        public const float HoverLift = 0.5f;

        /// <summary>
        /// 按压态的整条下沉比例：对调高光/阴影之外，每档再向**暗侧邻档**混这个比例——
        /// "按下去 = 沉下去"。只靠对调时，1px 唇边换边在实机几乎不可读（同上走查）。
        /// </summary>
        public const float PressSink = 0.5f;

        /// <summary>选人圈 / 焦点框边长（px，×1 设计格）= 8。都是 2px 厚的方环。</summary>
        public const int RingSize = 8;

        /// <summary>选人圈 / 焦点框的九宫格切片边框 = 环厚（2px：外 1px 亮沿 + 内 1px 主体）。</summary>
        public const int RingBorder = 2;

        /// <summary>位点（页点 / 队伍槽指示）边长（px，×1 设计格）= 6。菱形。</summary>
        public const int PipSize = 6;

        /// <summary>分隔线长度轴尺寸（px）；粗细恒 2px（蚀刻槽线：暗 1 压亮 1）。</summary>
        public const int SepLength = 4;

        /// <summary>
        /// 面板投影偏移。【已退役（×1 终局）】Aseprite dark grep "shadow" 零命中——对话框没有
        /// 影子层，投影是自创语言，随全量对齐波整体废除（EnsurePanel 已就地销毁 Shadow 孩子）。
        /// </summary>
        [Obsolete("面板投影已随 ×1 终局退役（theme 无影子层）", true)]
        public static readonly Vector2 ShadowOffset = Vector2.zero;

        // ==================================================================
        // 三、几何：带色与切角
        // ==================================================================

        /// <summary>一条边上的三层带（从外缘向内）：外环 / 斜面 / 内暗线。</summary>
        struct Edge
        {
            public Color32 Ring, Bevel, Line;

            /// <summary>受光侧（上/左）：外环取 S2、斜面取最亮的 S4、内暗线与外环同色（规则 1）。</summary>
            public static Edge Lit(Ramp r)
            {
                return new Edge { Ring = r.S2, Bevel = r.S4, Line = r.S2 };
            }

            /// <summary>背光侧（下/右）：斜面取中间档 S3——**不是纯黑**（规则 2）。</summary>
            public static Edge Shade(Ramp r)
            {
                return new Edge { Ring = r.S1, Bevel = r.S3, Line = r.S1 };
            }
        }

        // ==================================================================
        // 四、四档明暗阶梯（Ramp）与调色板取色
        // ==================================================================

        /// <summary>一条 tone 的四档明暗 + 凹槽底。<c>S4</c> 最亮、<c>S1</c> 最暗。</summary>
        struct Ramp
        {
            public Color32 S4, S3, S2, S1, Floor;

            /// <summary>
            /// 由三档槽位色构造：<c>S1 = mix(S2, INK, 0.45)</c>（调色板 UI 族只有三档，第四档派生），
            /// <c>Floor = mix(S1, INK, 0.5)</c>（凹槽底，比**最暗档**再压一档——凹槽要压到底，
            /// 否则底内暗线与槽底同色，那道线在槽里等于没画）。
            /// **派生只有这两条**——多一条就会多一个地方要同步。
            /// 【色空间】按 sRGB（Gamma 直存）逐通道线性混合：本工程 <c>m_ActiveColorSpace = 0</c>，
            /// 参照表给的关系也是设计师在 Gamma 下调出来的；OkLCH 那一套（<see cref="ArtPaletteMath"/>）
            /// 是**量化**用的，别拿到这里来"更正确"。
            /// </summary>
            public static Ramp Of(Color32 hi, Color32 mid, Color32 dark)
            {
                Color32 ink = Slot("INK");
                Color32 s1 = Mix(dark, ink, 0.45f);
                return new Ramp
                {
                    S4 = hi,
                    S3 = mid,
                    S2 = dark,
                    S1 = s1,
                    Floor = Mix(s1, ink, 0.5f),
                };
            }

            /// <summary>
            /// 整条阶梯向亮侧抬一档（悬停态）：S1~S3 与 Floor 各与**亮侧邻档**混 t，
            /// S4 已是顶不再抬——受光外环不动，轮廓保持锐利、内部"点亮"。
            /// 抬完每档都夹在原值与亮邻之间，单调性保持；但相邻档差缩小到 <c>(1-t)</c>，
            /// 所以悬停阶梯只查单调、不再查档距（档距判据服务的是**常态**浮雕可读性，见 Verify）。
            /// </summary>
            public Ramp Lifted(float t)
            {
                return new Ramp
                {
                    S4 = S4,
                    S3 = Mix(S3, S4, t),
                    S2 = Mix(S2, S3, t),
                    S1 = Mix(S1, S2, t),
                    Floor = Mix(Floor, S1, t),
                };
            }

            /// <summary>
            /// <see cref="Lifted"/> 的镜像：整条阶梯向**暗侧**沉一档（按压态）。S4 是唯一没有暗侧
            /// 邻档语义的顶档，但也一起沉（顶档沉向 S3）——按压读的是"整块变暗"，不是某一道带。
            /// 沉完同样单调、自成一个锁板集合（判据侧按状态取表，见 <c>CheckPaletteLock</c>）。
            /// </summary>
            public Ramp Sunk(float t)
            {
                return new Ramp
                {
                    S4 = Mix(S4, S3, t),
                    S3 = Mix(S3, S2, t),
                    S2 = Mix(S2, S1, t),
                    S1 = Mix(S1, Floor, t),
                    Floor = Mix(Floor, Slot("INK"), t),
                };
            }
        }

        /// <summary>逐通道线性混合（四舍五入到 byte）。未混合的通道**逐字节等于**槽位值。</summary>
        static Color32 Mix(Color32 a, Color32 b, float t)
        {
            return new Color32(
                (byte)Mathf.RoundToInt(a.r + (b.r - a.r) * t),
                (byte)Mathf.RoundToInt(a.g + (b.g - a.g) * t),
                (byte)Mathf.RoundToInt(a.b + (b.b - a.b) * t),
                255);
        }

        /// <summary>感知亮度（WCAG 2.1 相对亮度的简化式，仅用于**单调性判据**，不是物理量）。</summary>
        static float Lum(Color32 c)
        {
            return 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;
        }

        /// <summary>tone → 三档槽位（<c>dark</c> 为空表示从 <c>deriveDarkFrom</c> 的暗档再压一档）。</summary>
        struct ToneSlots
        {
            public string hi, mid, dark, deriveDarkFrom;
        }

        /// <summary>tone 的三档槽位表。**改色只改这里**（值都是槽位 id，不写死 hex）。</summary>
        static ToneSlots SlotsOf(Tone tone)
        {
            switch (tone)
            {
                case Tone.Dense:
                    // 内容片/按钮 = Aseprite dark 主题 button_normal 三档（2026-09-24 创始人
                    // 裁决"整个游戏复用 Aseprite 这套 UI"）：唇亮 #41444A / 身 #292B30 / 唇暗 #202125。
                    // 与 Frame 共用唇色、身体压暗一档——与原版按钮/窗口的关系一致。
                    return new ToneSlots { hi = "UI_BEVEL_HI", mid = "UI_BTN_BODY", dark = "UI_BEVEL_LO" };
                case Tone.Light:
                    // 亮牌 = Aseprite 悬停面族：#575B61 / #41444A / #2C2C30（slider_full / check_hot_face 同源）。
                    return new ToneSlots { hi = "UI_HOVER_HI", mid = "UI_BEVEL_HI", dark = "UI_PANEL" };
                case Tone.Sea:
                    return new ToneSlots { hi = "SEA_SHALLOW", mid = "SEA_MID", dark = "SEA_DEEP" };
                case Tone.Primary:
                    // 主行动 = Aseprite button_selected 蓝三档原值（#6E9ADB / #4069C2 / #2A4185）。
                    return new ToneSlots { hi = "UI_ACCENT_HI", mid = "UI_ACCENT_MID", dark = "UI_ACCENT_DEEP" };
                case Tone.Danger:
                    // 危险 = 蓝阶 R/B 换位（与 Aseprite 蓝阶同亮度结构，色相转红）——
                    // 原 UI_DANGER(#CC2222) 保留给血条底/落水提示，不随 tone 走。
                    return new ToneSlots { hi = "UI_DANGER_HI", mid = "UI_DANGER_MID", dark = "UI_DANGER_DEEP" };
                case Tone.Warn:
                    return new ToneSlots { hi = "GLOW_WARM", mid = "UI_WARN", dark = "SHADOW_WARM" };
                default:
                    // Frame（面板）= Aseprite window_face 族：#41444A / #2C2C30 / #202125
                    // （background / face / editor_face 三色原值）。
                    return new ToneSlots { hi = "UI_BEVEL_HI", mid = "UI_PANEL", dark = "UI_BEVEL_LO" };
            }
        }

        /// <summary>tone 的成套明暗。</summary>
        static Ramp RampOf(Tone tone)
        {
            ToneSlots s = SlotsOf(tone);
            // dark 缺省 = 从 deriveDarkFrom 的暗档再压一档（Dense 用：它没有第四个 UI 槽可用）。
            Color32 dark = string.IsNullOrEmpty(s.dark)
                ? Mix(Slot(s.deriveDarkFrom), Slot("INK"), 0.45f)
                : Slot(s.dark);
            return Ramp.Of(Slot(s.hi), Slot(s.mid), dark);
        }
    }
}
