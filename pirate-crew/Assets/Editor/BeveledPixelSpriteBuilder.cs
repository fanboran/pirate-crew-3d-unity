// BeveledPixelSpriteBuilder 的契约与烘焙入口分片。
// 本文件是分部类主文件；各职责分片见同目录 BeveledPixelSpriteBuilder.*.cs。
// 成员为原文件逐字搬运，逻辑未改。

using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using PirateCrew.EditorTools.Art;
using Tone = PirateCrew.UI.PixelTone;

namespace PirateCrew.EditorTools
{
    /// <summary>
    /// **Beveled Pixel UI**（像素斜面浮雕）九宫格 Sprite 的程序化生成器。
    ///
    /// 【W3：tone 贴图件族已退役】本类现役只有两条路：① <see cref="BakeAsepriteParts"/>
    /// 从 Aseprite dark theme.xml &lt;parts&gt; 全表逐件直切（面板/按钮/窗体等全部控件件）；
    /// ② <see cref="Targets"/> 里仅存的程序化件——焦点框（Pixel_Focus）与存件 tone 族窗体
    /// （Pixel_Window_*，供 <c>PixelSkin.Window</c>）。下面【一/二/三】描述的条槽/面板
    /// 两套 tone 语法（Plate/Track/Tab 与 Fill/Pip/Sep/Shadow/Ring）**已整族退役**，
    /// 仅作历史口径保留；判据与烘焙目标表都已同步收缩。
    ///
    /// 【它替掉谁】换皮前的 <see cref="GlassPanelSpriteBuilder"/>（半透明亚克力/玻璃拟态）是
    /// 上一版 UI 语言的底座；创始人裁决 UI 改走「Beveled Pixel + Chunky Pixel」后，
    /// **视觉层整体重写、机制骨架（StickUI 令牌/骨架/装配器/布局）照旧沿用**——
    /// 本类是"换皮不换骨"里的那张皮。两个生成器并存：玻璃族仍在役（4b 试点后才逐步退役），
    /// 图集目录也分开（<c>Assets/Art/Sprites/UI/Pixel/</c> vs <c>.../UI/</c>），互不覆盖。
    ///
    /// 【几何从哪来：量出来的，不是想出来的】几何关系（基本单位 u / 层带结构 / 同一色相 3 档明暗）
    /// 逐条来自 [UI 像素化标准参照](../../../docs/images/ui-pixel-ref/README.md) 与
    /// [Beveled Pixel 九宫格规范](../../../docs/技术/资产管线/UI九宫格.md) §一 的逐像素竖切表，
    /// 那两张表是对创始人指定的参照截图取竖切量出来的。
    /// **参照里有互不相同的两套语法，别互相推广**（本类第一版的教训）：
    ///   · **条槽语法**（金框血条）：实测自 `ref-bars-life-mana.png` —— 描边/外环/斜面/内暗线/槽底 五段，
    ///     强对比的装饰框，**只用在条槽（Track）上**；
    ///   · **面板/按钮语法**（工具对话框）：实测自 `ref-pixel-tool-dialog.png` ——
    ///     **近黑描边 + 受光侧一道唇边 + 平脸**，低对比、单描边。把金框语法推广到面板上
    ///     会读成"双层相框"（创始人一眼指出"和我给你的界面不一样"）。
    /// 本类只量**几何与色彩关系**，不复制它的任何贴图资源；色相一律换成
    /// <c>Assets/Data/Palette/</c> 调色板真源（共享核心板 + 域板）合并视图的槽位（本工程色板），
    /// 于是"换主题只换色相"成立。
    ///
    /// 【一、两套边带语法（单位 u = 3px，从外缘向内）】
    /// <code>
    ///   条槽 Track（条槽语法，参照 bars）
    ///     ① 描边    INK（近黑，四周同色）        u
    ///     ② 外环    S2（受光侧）/ S1（背光侧）   u
    ///     ③ 斜面    S4 / S3                      u
    ///     ④ 内暗线  S2 / S1（与外环同色，规则 1）u
    ///     ⑤ 槽底    Floor                        剩余（九宫格拉伸区）
    ///
    ///   面板/按钮 Plate（工具对话框语法，参照 tool-dialog）
    ///     ① 描边    INK（近黑，四周同色）        u
    ///     ② 唇边    S4（**只在上/左**，背光侧无） u
    ///     ③ 脸      S3（平涂）                   剩余（九宫格拉伸区）
    /// </code>
    /// 由参照表直接读出的规则，别改：
    ///   0. **全部件的**最外 1u 都是近黑描边（`INK`）——**这是"全家一张皮"的签名**。
    ///      条槽最初没有这条（外环直接顶到最外缘），于是同一屏里条槽读成"另一种画风"：
    ///      面板近黑收边、条槽彩色收边（创始人 2026-09-22 走查："凹槽怎么画风和别的不一样"）。
    ///      参照条自己最外圈也是深近黑（`ref-bars-life-mana.png`），加这道反而是**贴回实测**。
    ///      受光侧的"亮"因此由**填充条自带的上亮沿**承担（Fill 族已退役），不靠槽的斜面。
    ///   1. **条槽的"内暗线"与同侧外环同色**——实测"外环 <c>#54481E</c> / 内暗线 <c>#54481E</c>"。
    ///      这条只对 **Track** 成立；对话框的面板/按钮没有内暗线（加了就是双层相框）。
    ///   2. **光永远来自左上**：上=左、下=右，受光侧才亮。
    ///      〔已知偏差〕参照里顶边比左边还亮一档，本波次不拆（要拆就得给每个 tone 第 5 档明暗），
    ///      登记为复核项（规范 §八）。
    ///   3. **三层带是同心环**：外环（描边）必须是一条**闭合圈**（沿切角斜线走）。
    ///      按"上下横贯 + 左右补边"画会把两侧外环截断、四角不闭合——走查记录见
    ///      <c>CreateTexture</c> 方法头与规范 §一.1；判据 = 外环 8 连通 1 段且无端点。
    ///
    /// 【二、三种内部（Piece）】
    ///   · <see cref="Piece.Plate"/> **凸起块**：对话框语法，内部 = S3 平涂。面板/按钮/列表行/标题条。
    ///   · <see cref="Piece.Track"/> **凹槽**：条槽语法，内部 = <c>Floor</c>（比最暗档再压一档）——
    ///     条状件（血条/施法条/进度条）的**空槽底**，填充件画在它上面（边距 6 艺术像素，
    ///     于是条的实际外观 = 近黑描边 + 外环 + 一段槽底 + 带亮沿的填充）。
    ///     [已知偏差] 实测槽底贴着一道 u 宽的次生亮带；本实现**有意压平成单色**（满格时被填充盖住），
    ///     登记为复核项。
    ///   · <see cref="Piece.Tab"/> **页签**：对话框语法 + 底边无带（border 下=0），与宿主面板贴合。
    ///
        /// 【三、状态（State）】按压 = **高光/阴影对调**（创始人裁决，不用 scale）：把上/左那套
        /// 与下/右那套整组互换，"凸"读成"凹"。位移 1px 右下**不在贴图里**——那是装配侧的事，
        /// 统一取 <see cref="PressOffset"/>（往贴图里烘位移会让九宫格切片错位）。
        /// 悬停 = **整条色阶上抬一档**（<see cref="HoverLift"/>）：S1~S3 与 Floor 各向亮侧邻档混
        /// 25%，最亮的 S4（唇边）不动——轮廓保持锐利、内部"点亮"。
        /// 这是「悬停 = 换一档明暗的整套贴图」的派生实现：不用多造 tone，也不出板
        /// （抬完的 5 档自成一个锁板集合）。
        ///
        /// 【三b、语义件（Singles）】除 Plate/Track/Fill 三族外，UI 还需要几件**只有一种画法**的
        /// 小件：选人圈（战场选中标记）/ 键盘焦点框 / 位点（页点·队伍槽）/ 蚀刻分隔线 / 面板投影 /
        /// 页签（底边无带、与宿主面板贴合）。它们不走 tone 表，各自固定一组槽位色，
        /// 画法与判据成对出现（各 Create* 与 <see cref="Targets"/>）。
    ///
    /// 【四、令牌：色从哪来】每个 tone 三档明暗**全部取调色板槽位 id**（不写死 hex）：
    /// <code>
    ///   Frame   （面板）    UI_BEVEL_HI / UI_PANEL    / UI_BEVEL_LO
    ///   Dense   （内容片）  UI_PANEL    / UI_BEVEL_LO  / 派生（面板最暗档再压一档）
    ///   Light   （暖白牌）  WHITE_HOT   / SAND_LIGHT  / NEUTRAL_LIGHT
    ///   Sea     （世界图）    SEA_SHALLOW / SEA_MID     / SEA_DEEP
    ///   Primary （主行动点）SAND_LIGHT  / BRASS       / WOOD_DARK
    ///   Danger  （危险）    HERO_RED    / UI_DANGER   / SHADOW_DEEP
    ///   Warn    （警告）    GLOW_WARM   / UI_WARN     / SHADOW_WARM
    /// </code>
    /// 调色板 UI 族只有 3 个中性槽（**提案**态），凑不出第 4 档明暗，于是
    /// **S1 由 S2 派生**：<c>S1 = mix(S2, INK, 0.45)</c>（往本仓统一墨色 <c>INK</c> 压一步）。
    /// 派生规则只有这一条，写在 <c>Ramp.Of</c> 里，不外扩。**描边不再是派生值**——
    /// 面板语法直接用 INK（参照的工具对话框就是近黑描边，这条已由 2026-09-22 的对照走查裁决）。
    ///
    /// 【五、为什么产物是贴图而不是"平色 Image"】UGUI 的平色矩形画不出多层带（描边/唇边）
    /// 又要在任意尺寸下不变形——九宫格（<c>spriteBorder</c>）正是为此存在的机制：
    /// 只有四个角 + 四条边不拉伸，中心区被均匀拉长。故贴图尺寸必须
    /// <c>≥ 2 × border</c>（<see cref="PlateMinRender"/> = 24px），装配侧低于这个尺寸就会
    /// 把角切进内容区。判据见 <see cref="Verify"/>。
    ///
    /// 【六、像素导入纪律】本族**不在** <see cref="PixelArtTextureRules.PixelRoot"/> 约定域内
    /// （那套规则把 textureType 定死为 Default，Sprite 会被判成"没有 sprite"而静默退化成白块），
    /// 但**共用同一份五值**（Point / 无 mip / Uncompressed / sRGB on / alphaIsTransparency **关**）——
    /// 值取自 <see cref="PixelArtTextureRules.ApplySprite"/>，规格只有一处。
    /// <c>alphaIsTransparency</c> 必须关还有个具体后果：本族的四个角是**切角**（见 <c>IsChamfer</c>），
    /// 开后 Unity 会把 RGB 膨胀进那些透明像素，切角边缘会带出板外色。
    ///
    /// 【入口】
    ///   菜单: PirateCrew/UI/重烘焙 Beveled Pixel 九宫格
    ///   无头: -batchmode -nographics -quit -projectPath &lt;工程&gt;
    ///         -executeMethod PirateCrew.EditorTools.BeveledPixelSpriteBuilder.BuildFromCommandLine   （烘焙 + 判据 + 接触表）
    ///         -executeMethod PirateCrew.EditorTools.BeveledPixelSpriteBuilder.VerifyFromCommandLine  （只判据，不写盘）
    ///   管线: <see cref="ArtGate"/> 的 ⑦.5 步（纯 CPU 像素，不依赖渲染路径）
    /// </summary>
    public static partial class BeveledPixelSpriteBuilder
    {
        /// <summary>运行时图集资产路径（Resources 内；BuildAll 末尾生成，运行时 PixelSkin 经它取图）。</summary>
        public const string AtlasAssetPath = "Assets/Resources/UI/PixelSkin.asset";

        /// <summary>产物目录（与玻璃族分开，4b 试点后玻璃族逐步退役）。</summary>
        const string SpriteFolder = PixelArtTextureRules.UiSpriteFolder;

        // ==================================================================
        // 二、枚举与烘焙目标
        // ==================================================================

        // tone / piece / state / fill 的枚举定义在运行时 PirateCrew.UI（PixelSkin.cs）——
        // 一处定义、两侧同型，图集资产的下标算式（tone×3+state 等）才不会出现两套真相。
        // 文件顶部的 using 别名让本文件继续写短名（Tone/Piece/State/FillKind）。

        /// <summary>一条烘焙目标（公开可反射：契约测试按它逐张断言尺寸/切片/导入设置）。</summary>
        [Serializable]
        public sealed class BakeTarget
        {
            /// <summary>资产名（不含扩展名）。</summary>
            public string name;
            /// <summary>工程内资产路径（含扩展名）。</summary>
            public string assetPath;
            /// <summary>贴图宽（px）。</summary>
            public int width;
            /// <summary>贴图高（px）。</summary>
            public int height;
            /// <summary>九宫格切片边框 <c>(left, bottom, right, top)</c>。</summary>
            public Vector4 border;
            /// <summary>是否为填充件（判据要区分：填充无切角、透明确认数为 0）。</summary>
            public bool isFill;
            /// <summary>
            /// 画法族（plate / tab / fill / ring / pip / sep / shadow）——判据按它分流
            /// （期望透明数、是否查外环闭合、锁板色表）。名→族的推导见 <see cref="KindOfName"/>。
            /// </summary>
            public string kind;
        }

        // ==================================================================
        // 九、入口：烘焙 / 判据 / 接触表
        // ==================================================================

        /// <summary>
        /// 重烘焙全部九宫格 + 跑判据 + 出接触表。**不终止进程**（管线步骤可复用）；
        /// 判据不过抛 <see cref="InvalidOperationException"/>，命令行入口据此给非零退出码。
        /// </summary>
        [MenuItem("PirateCrew/UI/重烘焙 Beveled Pixel 九宫格")]
        public static void BuildAll()
        {
            s_cache.Clear();
            s_slots = null;                     // 强制重读真源（同一次会话里改过板也能生效）
            EnsurePalette();

            // 预检：缺槽必须在写盘之前红灯，否则会烘出一批品红贴图。
            var missing = new List<string>();
            foreach (string id in UsedSlotIds())
            {
                if (!s_slots.ContainsKey(id))
                    missing.Add(id);
            }
            if (missing.Count > 0)
            {
                throw new InvalidOperationException(
                    "[BeveledPixelSpriteBuilder] 调色板缺少槽位：" + string.Join(", ", missing.ToArray())
                    + "（真源 " + PaletteAssetBuilder.JsonPath + " + 当前域板）。缺槽时烘焙会画成品红——先补板再加 tone。");
            }

            BakeTarget[] targets = Targets();
            for (int i = 0; i < targets.Length; i++)
            {
                Texture2D texture = CreateByName(targets[i].name, out Vector4 border);
                WriteSprite(targets[i].assetPath, texture, targets[i].border);
            }

            // Aseprite dark 控件件：theme.xml <parts> 表 → sheet.png 直切（×1 全量对齐波主菜）
            BakeAsepriteParts();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            GenerateAtlas();                        // 图集资产要在贴图导入之后生成

            List<string> problems = Verify();

            Debug.Log("[BeveledPixelSpriteBuilder] Beveled Pixel 重烘焙完成，共 " + targets.Length
                + " 张：" + SpriteFolder + "（图集 " + AtlasAssetPath + "）");
            LogRampReport();

            if (problems.Count > 0)
            {
                for (int i = 0; i < problems.Count; i++)
                    Debug.LogError("[BeveledPixelSpriteBuilder] " + problems[i]);
                throw new InvalidOperationException(
                    "[BeveledPixelSpriteBuilder] 判据不过 " + problems.Count + " 条，资产已写盘但不可用（见上）。");
            }
        }

        /// <summary>无头入口：烘焙 + 判据，按结果给退出码（**唯一该终止进程的地方**）。</summary>
        public static void BuildFromCommandLine()
        {
            try
            {
                BuildAll();
            }
            catch (Exception e)
            {
                // 打全堆栈：只打 Message 会把真出错的位置吞掉（无头排查只能靠日志）。
                Debug.LogError("[BeveledPixelSpriteBuilder] 命令行烘焙失败：" + e);
                EditorApplication.Exit(1);
                return;
            }
            EditorApplication.Exit(0);
        }

        /// <summary>无头入口：只跑判据（不写盘），按结果给退出码。</summary>
        public static void VerifyFromCommandLine()
        {
            List<string> problems = Verify();
            for (int i = 0; i < problems.Count; i++)
                Debug.LogError("[BeveledPixelSpriteBuilder] " + problems[i]);
            Debug.Log("[BeveledPixelSpriteBuilder] 判据 "
                + (problems.Count == 0 ? "全部通过" : problems.Count + " 条不通过"));
            EditorApplication.Exit(problems.Count == 0 ? 0 : 1);
        }

        /// <summary>把每条 tone 的实测色阶打进日志（评审时不用开取色器；也是改参数的对照表）。</summary>
        static void LogRampReport()
        {
            var sb = new System.Text.StringBuilder("[BeveledPixelSpriteBuilder] 色阶实测（S4亮→S1暗 / 槽底）：\n");
            foreach (Tone tone in Enum.GetValues(typeof(Tone)))
            {
                Ramp r = RampOf(tone);
                sb.Append("  ").Append(tone.ToString().PadRight(8))
                    .Append(Hex(r.S4)).Append(" / ").Append(Hex(r.S3)).Append(" / ").Append(Hex(r.S2))
                    .Append(" / ").Append(Hex(r.S1)).Append("  · 槽底 ").Append(Hex(r.Floor))
                    .Append('\n');
            }
            Debug.Log(sb.ToString());
        }
    }
}
