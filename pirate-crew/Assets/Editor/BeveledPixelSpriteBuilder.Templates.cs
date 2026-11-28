// BeveledPixelSpriteBuilder 的 模板画法与语义件贴图 分片。
// 入口与契约见 BeveledPixelSpriteBuilder.cs。
// 本文件只含搬运成员，逻辑未改。

using System;
using System.Collections.Generic;
using UnityEngine;

namespace PirateCrew.EditorTools
{
    public static partial class BeveledPixelSpriteBuilder
    {
        /// <summary>窗控钮 9×11（theme window_button；三态换色不换几何）。【已退役】窗控钮等
        /// theme 语义件全部改为 sheet.png 直切（见 BakeAsepriteParts），手绘模板仅存 tone 族。</summary>

        /// <summary>带标题栏的窗体 13×24（theme window：3/7/3 × 15/4/5）。
        /// B=标题带（tone 亮档），带底暗线 D，窗体 E；顶部切片 15 = 环+带+带底线。</summary>
        static readonly string[] WindowTemplate =
        {
            "KKKKKKKKKKKKK",
            "KCCCCCCCCCCCK",
            "KBBBBBBBBBBBK",
            "KBBBBBBBBBBBK",
            "KBBBBBBBBBBBK",
            "KBBBBBBBBBBBK",
            "KBBBBBBBBBBBK",
            "KBBBBBBBBBBBK",
            "KBBBBBBBBBBBK",
            "KBBBBBBBBBBBK",
            "KBBBBBBBBBBBK",
            "KBBBBBBBBBBBK",
            "KBBBBBBBBBBBK",
            "KBBBBBBBBBBBK",
            "KDDDDDDDDDDDK",
            "KEEEEEEEEEEEK",
            "KEEEEEEEEEEEK",
            "KEEEEEEEEEEEK",
            "KEEEEEEEEEEEK",
            "KEEEEEEEEEEEK",
            "KEEEEEEEEEEEK",
            "KEEEEEEEEEEEK",
            "KEEEEEEEEEEEK",
            "KKKKKKKKKKKKK",
        };

        /// <summary>通用字母模板构建：'.' = 透明，其余按 map 取色，×1 落盘（1 格 = 1 贴图像素）。</summary>
        static Texture2D BuildTemplateTexture(string[] template, Dictionary<char, Color32> map,
            Vector4 border)
        {
            int rows = template.Length;
            int cols = template[0].Length;
            for (int i = 1; i < rows; i++)
            {
                if (template[i].Length != cols)
                    throw new InvalidOperationException("[BeveledPixelSpriteBuilder] 模板第 " + i
                        + " 行宽 " + template[i].Length + " ≠ 首行 " + cols + "——参差模板会越界。");
            }
            int w = cols, h = rows;
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    char ch = template[y][x];
                    px[y * w + x] = ch == '.' ? new Color32(0, 0, 0, 0) : map[ch];
                }
            }
            return ToTexture(px, w, h);
        }

        /// <summary>带标题栏的窗体（theme window：13×24，切片 左3/下5/右3/上15）。
        /// 标题带 = tone 亮档（Dense/Frame 下即 theme 的 #41444a），带底暗线 = 暗档，
        /// 窗体 = 中档——tone 阶梯在无色 tone 上正好落 theme 中性三档。</summary>
        static Texture2D BuildWindowFromTemplate(Ramp r, out Vector4 border)
        {
            var map = new Dictionary<char, Color32>
            {
                { 'K', Slot("INK") },
                { 'C', r.S4 },   // 带顶受光唇
                { 'B', r.S4 },   // 标题带面
                { 'D', r.S2 },   // 带底暗线
                { 'E', r.S3 },   // 窗体面
            };
            border = new Vector4(3, 5, 3, 15);   // 左/下/右/上（×1）
            return BuildTemplateTexture(WindowTemplate, map, border);
        }

        static Texture2D ToTexture(Color32[] px, int w, int h)
        {
            var texture = new Texture2D(w, h, TextureFormat.RGBA32, false);
            texture.SetPixels32(px);
            texture.filterMode = FilterMode.Point;      // 像素硬边（与导入设置同口径）
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.Apply();
            return texture;
        }

        // ==================================================================
        // 六b、语义件（Singles）：色表与画法成对，锁板判据直接复用色表
        // ==================================================================

        /// <summary>焦点框两色：海蓝外缘、内缘提白——键盘焦点的"电气"读法。</summary>
        public static Color32[] FocusColors()
        {
            Color32 blue = Slot("HERO_BLUE");
            return new[] { blue, Mix(blue, Slot("WHITE_HOT"), 0.45f) };
        }

        /// <summary>
        /// 方环（选人圈 / 焦点框共用画法）：**2u 厚**、带同款切角——外 u 一色（亮沿）、
        /// 内 u 一色（主体）。为什么 2u 而不是 1u：环要在"外缘亮、内缘主色"的双档读法下
        /// 仍落在 u 网格上，厚度只能取 2u（1u 厚里切 1px 亮沿 = 离格带，判据必拦）。
        /// 九宫格 border = 环厚（2u）：拉伸只把环拉大，厚度永远 2u。
        /// </summary>
        public static Texture2D CreateRingTexture(Color32 outer, Color32 inner, out Vector4 border)
        {
            int n = RingSize;
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    if (IsChamfer(x, y, n))
                    {
                        px[y * n + x] = new Color32(0, 0, 0, 0);
                        continue;
                    }
                    int d = Math.Min(Math.Min(x, n - 1 - x), Math.Min(y, n - 1 - y));
                    if (d >= 2)
                    {
                        px[y * n + x] = new Color32(0, 0, 0, 0);   // 环内是透的（垫在目标物外沿）
                        continue;
                    }
                    px[y * n + x] = d < 1 ? outer : inner;
                }
            }
            border = new Vector4(RingBorder, RingBorder, RingBorder, RingBorder);
            return ToTexture(px, n, n);
        }
    }
}
