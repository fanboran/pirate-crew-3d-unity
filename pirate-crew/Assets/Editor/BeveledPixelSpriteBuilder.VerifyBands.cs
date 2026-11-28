// BeveledPixelSpriteBuilder 的 色带/外环/锁板判据 分片。
// 入口与契约见 BeveledPixelSpriteBuilder.cs。
// 本文件只含搬运成员，逻辑未改。

using System;
using System.Collections.Generic;
using UnityEngine;
using Tone = PirateCrew.UI.PixelTone;

namespace PirateCrew.EditorTools
{
    public static partial class BeveledPixelSpriteBuilder
    {
        /// <summary>
        /// 几何判据：中轴色带边界必须落在 <see cref="Unit"/> 的整数倍上；
        /// 另加"孔洞计数"：除该族已知形状（切角/环内）外不应有任何透明像素。
        /// </summary>
        static List<string> CheckBandsAndHoles(string label, Texture2D tex, int expectedTransparent, string kind)
        {
            var problems = new List<string>();
            Color32[] px = tex.GetPixels32();
            int w = tex.width, h = tex.height;

            var column = new Color32[h];
            for (int y = 0; y < h; y++)
                column[y] = px[y * w + w / 2];
            problems.AddRange(CheckBands(label + " 竖切 x=" + w / 2, column, "行"));

            var row = new Color32[w];
            for (int x = 0; x < w; x++)
                row[x] = px[(h / 2) * w + x];
            problems.AddRange(CheckBands(label + " 横切 y=" + h / 2, row, "列"));

            int transparent = 0;
            for (int i = 0; i < px.Length; i++)
            {
                if (px[i].a != 255)
                    transparent++;
            }
            if (transparent != expectedTransparent)
                problems.Add(label + "：透明像素 " + transparent + " 个，应为 " + expectedTransparent
                    + " 个（超出该族已知形状 = 画法被改坏了）。");

            // 外环闭合：ring（焦点框）是同心方环，走像素级"边界 1u 内"判据。
            if (kind == "ring")
                problems.AddRange(CheckRingClosed(label, px, w, h, false));

            return problems;
        }

        /// <summary>
        /// **外环必须是一条闭合圈**：三层带是同心环，所以最外那一圈像素（到边界距离在 1 个单位内的
        /// 非透明像素）必须 <b>8 连通为 1 个分量</b>、且没有任何"端点"（每个外环像素至少有两个外环邻居）。
        ///
        /// 【为什么要这条】本类第一版把三层带画成"上下横贯 + 左右补边"，结果水平带的**斜面**
        /// 一直顶到块的左右外缘，把左/右两条边在那 2px 上截断——四个角的轮廓线不闭合。
        /// 创始人看图直接问"为什么 4 角还是不是连着的"，走查后改成同心环。
        /// 人眼能看出"断"，但只有把它变成这条可复算的判据，才拦得住下一次回归。
        /// </summary>
        static List<string> CheckRingClosed(string label, Color32[] px, int w, int h, bool bottomOpen)
        {
            var problems = new List<string>();
            var isRing = new bool[px.Length];
            int count = 0;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    if (px[i].a == 0)
                        continue;
                    int dx = Math.Min(x, w - 1 - x);
                    // 页签底边无带：判"外环像素"时到下边界的距离不参与（否则整条底边会被误记成环）
                    int dy = bottomOpen ? h - 1 - y : Math.Min(y, h - 1 - y);
                    if (Math.Min(dx, dy) != 0)
                        continue;
                    isRing[i] = true;
                    count++;
                }
            }

            // 8 连通分量数
            var seen = new bool[px.Length];
            int components = 0;
            var stack = new Stack<int>();
            for (int i = 0; i < px.Length; i++)
            {
                if (!isRing[i] || seen[i])
                    continue;
                components++;
                seen[i] = true;
                stack.Push(i);
                while (stack.Count > 0)
                {
                    int cur = stack.Pop();
                    int cx = cur % w, cy = cur / w;
                    for (int ox = -1; ox <= 1; ox++)
                    {
                        for (int oy = -1; oy <= 1; oy++)
                        {
                            if (ox == 0 && oy == 0)
                                continue;
                            int nx = cx + ox, ny = cy + oy;
                            if (nx < 0 || ny < 0 || nx >= w || ny >= h)
                                continue;
                            int ni = ny * w + nx;
                            if (isRing[ni] && !seen[ni])
                            {
                                seen[ni] = true;
                                stack.Push(ni);
                            }
                        }
                    }
                }
            }

            if (components != 1)
            {
                problems.Add(label + "：外环有 " + components + " 段（应为 1 段闭合圈）——"
                    + "上/下带整幅横贯会把它截断，四角的轮廓就[不连着]了（本类第一版就是这个毛病）。");
            }

            int ends = 0;
            for (int i = 0; i < px.Length; i++)
            {
                if (!isRing[i])
                    continue;
                int cx = i % w, cy = i / w;
                // 【×1 口径】页签（bottomOpen）左右带直通底边 = 两条 1px"腿"，
                // 腿脚像素在 1px 网格下必然只有 1 个环邻——那是 Tab 语义（底边无带）的
                // 必然形状，不是断点（×2 时代腿有 2px 宽互相支撑，故旧判据未暴露）。
                if (bottomOpen && cy == 0)
                    continue;   // y=0 在下（Texture2D 坐标）——腿脚在底行
                int neighbours = 0;
                for (int ox = -1; ox <= 1; ox++)
                {
                    for (int oy = -1; oy <= 1; oy++)
                    {
                        if (ox == 0 && oy == 0)
                            continue;
                        int nx = cx + ox, ny = cy + oy;
                        if (nx < 0 || ny < 0 || nx >= w || ny >= h)
                            continue;
                        if (isRing[ny * w + nx])
                            neighbours++;
                    }
                }
                if (neighbours < 2)
                    ends++;
            }
            if (ends > 0)
            {
                problems.Add(label + "：外环有 " + ends + " 个端点（外环像素的邻居少于 2 个）——"
                    + "闭合圈不该有端点，出现了说明某处只有 1px 相连或断开了。");
            }

            return problems;
        }

        static List<string> CheckBands(string label, Color32[] axis, string axisName)
        {
            var problems = new List<string>();
            int start = 0;
            for (int i = 1; i <= axis.Length; i++)
            {
                if (i < axis.Length && Same(axis[i], axis[start]))
                    continue;

                int band = i - start;
                if (band % 1 != 0)   // ×1 后 1px 网格上任何带宽都合法——判据退化为占位（保留结构防回跳）
                {
                    problems.Add(label + "：" + axisName + " " + start + ".." + (i - 1)
                        + " 带宽 " + band + "px 不是 1 的整数倍（该带色 " + Hex(axis[start])
                        + "）——色带边界必须落在像素网格上。");
                }
                start = i;
            }
            return problems;
        }

        /// <summary>
        /// 锁板判据：画出来的每个不透明像素都必须在该画法族的色表里。这条挡的是
        /// "渐变/噪点/抗锯齿会带出板外色"——本族一律平涂，出现板外色说明有人往生成器里加了渐变。
        /// 各族的色表与画法取同一张源（Ramp/Fill/各 Colors() 表），色表和画法不会各改各的。
        /// </summary>
        static List<string> CheckPaletteLock(string label, BakeTarget t, Texture2D tex)
        {
            var allowed = new List<Color32>();
            string name = t.name;
            string kind = t.kind ?? KindOfName(name);
            switch (kind)
            {
                case "ring":
                    // Pixel_Focus 方环（海蓝外缘 + 内缘提白）
                    allowed.AddRange(FocusColors());
                    break;
                default:
                {
                    // window：本 tone 的阶梯纯档 + 近黑描边 INK（与 BuildWindowFromTemplate 同源）。
                    Tone tone = ToneOfName(name);
                    Ramp r = RampOf(tone);
                    allowed.Add(r.S1);
                    allowed.Add(r.S2);
                    allowed.Add(r.S3);
                    allowed.Add(r.S4);
                    allowed.Add(r.Floor);
                    allowed.Add(Slot("INK"));
                    break;
                }
            }

            Color32[] px = tex.GetPixels32();
            for (int i = 0; i < px.Length; i++)
            {
                if (px[i].a == 0)
                    continue;
                bool ok = false;
                for (int k = 0; k < allowed.Count; k++)
                {
                    if (Same(px[i], allowed[k])) { ok = true; break; }
                }
                if (!ok)
                {
                    var names = new List<string>();
                    for (int k = 0; k < allowed.Count; k++)
                        names.Add(Hex(allowed[k]));
                    return new List<string>
                    {
                        label + "：像素 #" + i + " 的色 " + Hex(px[i]) + " 不在本画法族的色表里（"
                        + string.Join("/", names.ToArray()) + "）——本族平涂，出现板外色说明画法被改了。",
                    };
                }
            }
            return new List<string>();
        }

        /// <summary>
        /// 相邻两档的**相对亮度比**下限：<c>Lum(暗档) ≤ 0.90 × Lum(亮档)</c>。
        ///
        /// 【这个数从哪来】参照条实测的相邻档亮度比全部落在 <b>0.55~0.74</b>
        /// （<c>#B9973B→#8C6F2A</c> 0.74 / <c>#8C6F2A→#54481E</c> 0.64 / <c>#54481E→#2F261F</c> 0.55）。
        /// 本判据放宽到 0.90，是留给"本工程色相跨度大、档间可以更密"的余量；
        /// 一旦超过 0.90 就说明两档**几乎同亮**——斜面读不出来，等于没做浮雕。
        ///
        /// 【为什么用比值而不是绝对差】亮度感知是相对的（Weber）：
        /// 深色档之间差 10 个单位是肉眼可辨的一大步（Frame 的 <c>#1E252F→#16191D</c> 只差 11.6），
        /// 而浅色档之间差 10 个单位几乎看不出来（Light 曾用 <c>#F0F0F0 / #F5E8C8</c> 差 7.6）。
        /// 绝对差阈值会在深色端误伤、在浅色端放过——比值阈值两边都对。
        /// </summary>
        const float RampStepRatio = 0.90f;

        /// <summary>逐档查"相邻档是否分得开"（<paramref name="shades"/> 必须由亮到暗）。</summary>
        static List<string> CheckSteps(string label, Color32[] shades, string[] names)
        {
            var problems = new List<string>();
            for (int i = 0; i + 1 < shades.Length; i++)
            {
                float hi = Lum(shades[i]);
                float lo = Lum(shades[i + 1]);
                if (hi <= 0f)
                    continue;
                if (lo >= RampStepRatio * hi)
                {
                    problems.Add(label + " 的 " + names[i] + "→" + names[i + 1] + " 两档分不开："
                        + Hex(shades[i]) + "（亮度 " + hi.ToString("F1") + "）→ " + Hex(shades[i + 1])
                        + "（" + lo.ToString("F1") + "），比值 " + (lo / hi).ToString("F2")
                        + " ≥ " + RampStepRatio.ToString("F2")
                        + "——这两档在画面上几乎同亮，斜面会读不出来（换槽位，或把档位重新安排）。");
                }
            }
            return problems;
        }

        static bool Same(Color32 a, Color32 b)
        {
            return a.r == b.r && a.g == b.g && a.b == b.b && a.a == b.a;
        }

        static string Hex(Color32 c)
        {
            return "#" + c.r.ToString("X2") + c.g.ToString("X2") + c.b.ToString("X2")
                + (c.a == 255 ? "" : " a" + c.a);
        }
    }
}
