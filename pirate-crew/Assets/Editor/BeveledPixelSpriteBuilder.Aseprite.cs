// BeveledPixelSpriteBuilder 的 theme.xml 直切件烘焙与判据 分片。
// 入口与契约见 BeveledPixelSpriteBuilder.cs。
// 本文件只含搬运成员，逻辑未改。

using System;
using System.Collections.Generic;
using System.IO;
using System.Xml;
using UnityEditor;
using UnityEngine;
using PirateCrew.EditorTools.Art;

namespace PirateCrew.EditorTools
{
    public static partial class BeveledPixelSpriteBuilder
    {
        // ==================================================================
        // 六、画图（纯像素，无 GPU 依赖）
        // ==================================================================

        // ------------------------------------------------------------------
        // 七b、Aseprite dark 全部件搬皮（theme.xml 逐件复刻，2026-09-25 创始人裁决"全学"）
        // 几何/颜色全部取自 external/aseprite-ref dark 主题的 theme.xml 原值；
        // 固定色语义件（复选/滑条/滚动条/tooltip…）不走 tone 阶梯，用 ThemeXxx 精确色。
        // ------------------------------------------------------------------

        // ------------------------------------------------------------------
        // 七b、Aseprite dark 全部件直切（theme.xml <parts> 表 → sheet.png 逐件切片）
        //
        // 【量纲终局（悬案①裁定 ×1）】sheet.png 是 1x 设计格图集（theme 根属性
        // screenscaling="2" 只是屏幕放大系数）：1 贴图像素 = 1 设计格 = 1 画布像素。
        // 直切天然满足 ×1——贴图=模板格数、九宫格切片=声明值、渲染尺寸=格数，全链 1:1 零压缩。
        //
        // 【为什么直切而不是手绘模板】裁决「原封不动复刻参考库 + 禁止自己量图、自己设计、
        // 自己推断」：字符画模板是近似转写（自己量图），直切是唯一零推断路线——
        // 件外观与 Aseprite dark 逐位一致，切片直接取 theme.xml 声明的 w1/w2/w3 h1/h2/h3。
        //
        // 【真源】入库副本 Assets/Art/Sprites/UI/Aseprite/{theme.xml, sheet.png}
        // （出处与许可见同目录 LICENSE.txt；工作台原件在 external/aseprite-ref/）。
        // ------------------------------------------------------------------

        /// <summary>直切真源目录（theme.xml + sheet.png + LICENSE.txt）。</summary>
        public const string AsepriteFolder = "Assets/Art/Sprites/UI/Aseprite";

        /// <summary>直切件落盘目录（一件一 PNG，命名 = theme part id 原名）。</summary>
        public const string AsePartsFolder = AsepriteFolder + "/Parts";

        const string AseThemeXmlPath = AsepriteFolder + "/theme.xml";
        const string AseSheetPngPath = AsepriteFolder + "/sheet.png";

        /// <summary>theme.xml &lt;parts&gt; 一行的解析结果（源矩形 + 九宫格切片声明）。</summary>
        public sealed class AsePart
        {
            public string id;
            public int x, y, w, h;
            /// <summary>九宫格切片（Unity spriteBorder 序：左/下/右/上）；未声明件全 0。</summary>
            public int borderL, borderB, borderR, borderT;
            /// <summary>是否声明了 w1..3 / h1..3（有 = 九宫格件，无 = 固定尺寸件）。</summary>
            public bool sliced;
        }

        /// <summary>
        /// 家族归类表（陈列廊面板序 = 本表序）：id 前缀 → 家族标签。
        /// **先长后短**（buttonset 先于 button、toolbutton 先于 tool、transparent_scrollbar
        /// 先于 scrollbar），同标签多条前缀自动并成一族面板；无命中落「其它」。
        /// </summary>
        static readonly (string prefix, string label)[] AseFamilyOrder =
        {
            ("window", "窗体"), ("buttonset", "按钮组"), ("button", "按钮"),
            ("toolbutton", "工具钮"), ("drop_down", "下拉按钮"), ("drop_pixels", "拖放指示"),
            ("check", "复选框"), ("radio", "单选钮"),
            ("mini_slider", "滑条"), ("slider", "滑条"),
            ("mini_scrollbar", "滚动条"), ("transparent_scrollbar", "滚动条"), ("scrollbar", "滚动条"),
            ("combobox", "组合框"), ("spin", "组合框"),
            ("tab", "页签"), ("separator", "分隔线"), ("sunken", "凹槽"), ("tooltip", "气泡"),
            ("menu", "菜单与视图"), ("list_view", "菜单与视图"), ("small_icon", "菜单与视图"),
            ("big_icon", "菜单与视图"), ("newfolder", "菜单与视图"), ("folder", "菜单与视图"),
            ("arrow_circle", "菜单与视图"),
            ("colorbar", "色板"), ("simple_color", "色板"),
            ("editor", "编辑器视图"),
            ("selection", "变换与选区"), ("outline", "变换与选区"), ("transformation", "变换与选区"),
            ("pivot", "变换与选区"), ("canvas", "变换与选区"),
            ("ink", "绘制与混合"), ("linear_gradient", "绘制与混合"), ("radial_gradient", "绘制与混合"),
            ("dynamics", "绘制与混合"), ("tiles", "绘制与混合"),
            ("no_symmetry", "对称"), ("horizontal_symmetry", "对称"), ("vertical_symmetry", "对称"),
            ("right_diagonal", "对称"), ("left_diagonal", "对称"),
            ("icon", "图标杂项"), ("corner_radius", "图标杂项"), ("warning", "图标杂项"),
            ("pal_", "图标杂项"), ("aseprite", "图标杂项"), ("flag", "图标杂项"),
            ("pinned", "图标杂项"), ("unpinned", "图标杂项"), ("one_win", "图标杂项"),
            ("multi_win", "图标杂项"), ("color", "图标杂项"),
            ("ani_", "动画与调试"), ("debug", "动画与调试"),
            ("cursor", "光标"), ("tool", "工具图标"), ("timeline", "时间轴"),
        };

        /// <summary>件 → 家族标签（陈列廊分组用；入表见 <see cref="AseFamilyOrder"/>）。</summary>
        static string AseFamilyOf(string id)
        {
            foreach ((string prefix, string label) in AseFamilyOrder)
                if (id.StartsWith(prefix)) return label;
            return "其它";
        }

        /// <summary>件 → 家族序（GenerateAtlas 按它排陈列廊面板顺序）。</summary>
        static int AseFamilyRank(string id)
        {
            for (int i = 0; i < AseFamilyOrder.Length; i++)
                if (id.StartsWith(AseFamilyOrder[i].prefix)) return i;
            return AseFamilyOrder.Length;
        }

        static Dictionary<string, AsePart> s_aseParts;
        static Color32[] s_sheetPixels;
        static int s_sheetW, s_sheetH;

        /// <summary>解析 theme.xml &lt;parts&gt; 全表（id → 源矩形 + 切片声明）。</summary>
        public static Dictionary<string, AsePart> ParseAseParts()
        {
            if (s_aseParts != null)
                return s_aseParts;
            string abs = Path.Combine(UnityProjectRoot(), AseThemeXmlPath);
            var doc = new XmlDocument();
            doc.Load(abs);
            s_aseParts = new Dictionary<string, AsePart>();
            foreach (XmlNode node in doc.SelectNodes("/theme/parts/part"))
            {
                var part = new AsePart
                {
                    id = node.Attributes["id"].Value,
                    x = int.Parse(node.Attributes["x"].Value),
                    y = int.Parse(node.Attributes["y"].Value),
                };
                // parts 两种形态：整图件 = x/y/w/h；切片件 = x/y/w1..3/h1..3，
                // **宽 = w1+w2+w3、高 = h1+h2+h3**（theme 不给切片件 w/h——首版在此 NRE）。
                if (node.Attributes["w1"] != null)
                {
                    part.sliced = true;
                    part.borderL = int.Parse(node.Attributes["w1"].Value);
                    part.borderR = int.Parse(node.Attributes["w3"].Value);
                    part.borderT = int.Parse(node.Attributes["h1"].Value);
                    part.borderB = int.Parse(node.Attributes["h3"].Value);
                    part.w = part.borderL + int.Parse(node.Attributes["w2"].Value) + part.borderR;
                    part.h = part.borderT + int.Parse(node.Attributes["h2"].Value) + part.borderB;
                }
                else
                {
                    part.w = int.Parse(node.Attributes["w"].Value);
                    part.h = int.Parse(node.Attributes["h"].Value);
                }
                s_aseParts[part.id] = part;
            }
            return s_aseParts;
        }

        /// <summary>sheet.png 原始像素缓存（File 直读 + LoadImage，不经导入设置）。</summary>
        static Color32[] EnsureAseSheet()
        {
            if (s_sheetPixels != null)
                return s_sheetPixels;
            string abs = Path.Combine(UnityProjectRoot(), AseSheetPngPath);
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                if (!texture.LoadImage(File.ReadAllBytes(abs)))
                    throw new InvalidOperationException("[BeveledPixelSpriteBuilder] sheet.png 解不开：" + abs);
                s_sheetW = texture.width;
                s_sheetH = texture.height;
                s_sheetPixels = texture.GetPixels32();
                return s_sheetPixels;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }

        /// <summary>直切全表：theme &lt;parts&gt; **全量 345 件**逐件从 sheet.png 切 PNG 落 Parts/
        /// （创始人 2026-09-25 裁决「全部移动过来，即便本端没必要有的」），九宫格切片 = 声明值。
        /// 旧白名单已退役——加件 = 改 theme.xml 后重烘焙，无需在本文件登记。</summary>
        public static void BakeAsepriteParts()
        {
            Dictionary<string, AsePart> table = ParseAseParts();
            EnsureAseSheet();
            EnsureFolder(AsePartsFolder);
            foreach (AsePart part in table.Values)
                BakeAsePart(part);
            AssetDatabase.Refresh();
        }

        static void BakeAsePart(AsePart part)
        {
            Color32[] sheet = EnsureAseSheet();
            if (part.x + part.w > s_sheetW || part.y + part.h > s_sheetH)
                throw new InvalidOperationException("[BeveledPixelSpriteBuilder] part "
                    + part.id + " 的源矩形越界 sheet.png。");
            var px = new Color32[part.w * part.h];
            // theme 坐标 y=0 在 sheet 顶部；Texture2D/SetPixels32 的 (0,0) 在左下——行序翻转。
            for (int row = 0; row < part.h; row++)
            {
                int srcRow = part.y + (part.h - 1 - row);
                Array.Copy(sheet, (s_sheetH - 1 - srcRow) * s_sheetW + part.x, px, row * part.w, part.w);
            }
            var texture = new Texture2D(part.w, part.h, TextureFormat.RGBA32, false);
            texture.SetPixels32(px);
            texture.Apply();
            try
            {
                string path = AsePartsFolder + "/" + part.id + ".png";
                string abs = Path.Combine(UnityProjectRoot(), path);
                Directory.CreateDirectory(Path.GetDirectoryName(abs));
                File.WriteAllBytes(abs, texture.EncodeToPNG());
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                PixelArtTextureRules.ApplySprite(AssetImporter.GetAtPath(path) as TextureImporter,
                    part.sliced
                        ? new Vector4(part.borderL, part.borderB, part.borderR, part.borderT)
                        : Vector4.zero);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }

        /// <summary>
        /// 直切件判据：盘上 PNG 与 sheet.png 源区域**逐位一致** + 尺寸与 theme.xml 声明一致
        /// + 导入五值/切片与声明一致。直切件没有"生成器参数"，与源逐位比对就是最强判据
        /// （手改盘上 PNG 或 sheet.png 更新后忘重烘都会被抓）。
        /// </summary>
        public static void VerifyAsepriteParts(List<string> problems)
        {
            Dictionary<string, AsePart> table = ParseAseParts();
            Color32[] sheet = EnsureAseSheet();
            List<string> ids = new List<string>(table.Keys);
            ids.Sort(StringComparer.Ordinal);
            foreach (string id in ids)
            {
                AsePart part = table[id];
                string path = AsePartsFolder + "/" + id + ".png";
                string abs = Path.Combine(UnityProjectRoot(), path);
                if (!File.Exists(abs))
                {
                    problems.Add("Aseprite 直切件 " + id + "：盘上没有 " + path + "（全量迁移，缺件即重烘）。");
                    continue;
                }
                var disk = new Texture2D(2, 2);
                try
                {
                    if (!disk.LoadImage(File.ReadAllBytes(abs)))
                    {
                        problems.Add("Aseprite 直切件 " + id + "：盘上 PNG 解不开。");
                        continue;
                    }
                    if (disk.width != part.w || disk.height != part.h)
                    {
                        problems.Add("Aseprite 直切件 " + id + "：尺寸 " + disk.width + "×" + disk.height
                            + "，theme.xml 声明 " + part.w + "×" + part.h + "。");
                        continue;
                    }
                    Color32[] px = disk.GetPixels32();
                    for (int row = 0; row < part.h; row++)
                    {
                        int srcRow = part.y + (part.h - 1 - row);
                        int sheetRowStart = (s_sheetH - 1 - srcRow) * s_sheetW + part.x;
                        for (int col = 0; col < part.w; col++)
                        {
                            Color32 a = px[row * part.w + col];
                            Color32 b = sheet[sheetRowStart + col];
                            if (!Same(a, b))
                            {
                                problems.Add("Aseprite 直切件 " + id + "：像素 (" + col + "," + row
                                    + ") 与 sheet.png 源区域不一致（盘上 " + Hex(a) + " / 源 " + Hex(b)
                                    + "）——直切件必须与参考库逐位一致，重跑烘焙。");
                                row = part.h;
                                break;
                            }
                        }
                    }
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(disk);
                }
                var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                Vector4 border = part.sliced
                    ? new Vector4(part.borderL, part.borderB, part.borderR, part.borderT)
                    : Vector4.zero;
                if (importer == null)
                    problems.Add("Aseprite 直切件 " + id + "：读不到 TextureImporter。");
                else
                {
                    List<string> importProblems = PixelArtTextureRules.CheckSprite(importer, border);
                    for (int i = 0; i < importProblems.Count; i++)
                        problems.Add("Aseprite 直切件 " + id + "：" + importProblems[i]);
                }
            }
        }
    }
}
