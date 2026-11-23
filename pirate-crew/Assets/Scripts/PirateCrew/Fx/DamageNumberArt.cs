using System.Collections.Generic;
using UnityEngine;

namespace PirateCrew.Fx
{
    /// <summary>
    /// 伤害数字的**美术渲染器**：pixelfx `ui/damage-number` 的 `drawWord` 质感原样移植
    /// （5×7 "big" 字模 + 每字竖直渐变 + 顶边受光 + 底边暗面 + 1px 深描边 + 右下投影）。
    ///
    /// 【字形】来自 pixelfx `src/core/font.js` 的 BIG（比例字宽、字距 1）。
    /// 【配色】板内色（pirate_palette.json），保证像素化量化后不被映射成板外色：
    ///   fill = UI_DANGER_DEEP 852A2A → UI_DANGER CC2222 → UI_DANGER_MID C24040 → UI_DANGER_HI DB6E6E；
    ///   顶边 UI_TEXT C0C0C0、底边 UI_DANGER_DEEP、描边 OUTLINE_INK 2A2A2A、投影 INK 0D0A08×50%。
    /// 【输出】<c>Texture2D.SetPixels32</c> 约定（索引 0 = 左下角，逐行向上）。
    /// 运行时与预览管线共用这一份像素生成，不复制第二套画法。
    /// </summary>
    public static class DamageNumberArt
    {
        /// <summary>字体高度（像素）。</summary>
        public const int FontHeight = 7;

        /// <summary>字距（像素）。</summary>
        public const int GlyphGap = 1;

        // 每字形按 "行|行|…" 编码，'#' 为实心；宽 = 首行长度（比例字宽）。
        static readonly Dictionary<char, string[]> Big = new Dictionary<char, string[]>
        {
            ['0'] = new[] { ".###.", "#...#", "#..##", "#.#.#", "##..#", "#...#", ".###." },
            ['1'] = new[] { ".#.", "##.", ".#.", ".#.", ".#.", ".#.", "###" },
            ['2'] = new[] { ".###.", "#...#", "....#", "...#.", "..#..", ".#...", "#####" },
            ['3'] = new[] { "#####", "...#.", "..#..", "...#.", "....#", "#...#", ".###." },
            ['4'] = new[] { "...#.", "..##.", ".#.#.", "#..#.", "#####", "...#.", "...#." },
            ['5'] = new[] { "#####", "#....", "####.", "....#", "....#", "#...#", ".###." },
            ['6'] = new[] { "..##.", ".#...", "#....", "####.", "#...#", "#...#", ".###." },
            ['7'] = new[] { "#####", "....#", "...#.", "..#..", ".#...", ".#...", ".#..." },
            ['8'] = new[] { ".###.", "#...#", "#...#", ".###.", "#...#", "#...#", ".###." },
            ['9'] = new[] { ".###.", "#...#", "#...#", ".####", "....#", "...#.", ".##.." },
            ['-'] = new[] { "....", "....", "....", "####", "....", "....", "...." },
            ['+'] = new[] { ".....", "..#..", "..#..", "#####", "..#..", "..#..", "....." },
            ['.'] = new[] { ".", ".", ".", ".", ".", ".", "#" },
            [' '] = new[] { "..", "..", "..", "..", "..", "..", ".." },
        };

        // 板内色（pirate_palette.json）：危险红阶 + 墨色描边/投影。
        // 用项目调色板内的颜色，像素化量化后不会被映射成板外暗红/粉边。
        static readonly Color32 Outline = new Color32(0x2A, 0x2A, 0x2A, 0xFF);  // OUTLINE_INK
        static readonly Color32 Shadow = new Color32(0x0D, 0x0A, 0x08, 0x80);   // INK 50%
        static readonly Color32 Edge = new Color32(0xC0, 0xC0, 0xC0, 0xFF);     // UI_TEXT
        static readonly Color32 Under = new Color32(0x85, 0x2A, 0x2A, 0xFF);    // UI_DANGER_DEEP

        static readonly Color32[] Fill =
        {
            new Color32(0x85, 0x2A, 0x2A, 0xFF),   // UI_DANGER_DEEP
            new Color32(0xCC, 0x22, 0x22, 0xFF),   // UI_DANGER
            new Color32(0xC2, 0x40, 0x40, 0xFF),   // UI_DANGER_MID
            new Color32(0xDB, 0x6E, 0x6E, 0xFF),   // UI_DANGER_HI
        };

        /// <summary>
        /// 把整串数字渲染成带描边/投影的像素数组（SetPixels32 约定）。
        /// <paramref name="scale"/> = 每个字体像素放大的纹理像素数（damage-number 用 2–3）。
        /// </summary>
        public static Color32[] Render(string text, int scale, out int width, out int height)
        {
            if (scale < 1)
                scale = 1;

            // 布局：比例字宽 + 字距。
            var glyphs = new List<(char ch, int x, int w)>();
            int cursor = 0;
            foreach (char ch in text)
            {
                bool has = Big.TryGetValue(ch, out string[] rows);
                int w = has ? rows[0].Length : 2;
                glyphs.Add((ch, cursor, w));
                cursor += w + GlyphGap;
            }

            int textW = Mathf.Max(1, cursor - GlyphGap);
            int textH = FontHeight;

            // 留边：1px 描边 + 1px 投影 + 1px 余量。
            const int pad = 2;
            width = (textW + pad * 2) * scale;
            height = (textH + pad * 2) * scale;

            int W = width, H = height;
            // 画布（自顶向下，最后整体翻转成 SetPixels32 约定）。
            var ink = new Color32[W * H];
            var inkMask = new bool[W * H];

            int originX = pad * scale;
            int originYTop = pad * scale;

            foreach ((char ch, int gx, int gw) in glyphs)
            {
                if (!Big.TryGetValue(ch, out string[] rows))
                    continue;

                for (int fy = 0; fy < FontHeight; fy++)
                {
                    for (int fx = 0; fx < gw; fx++)
                    {
                        if (rows[fy][fx] != '#')
                            continue;

                        bool edgeTop = fy == 0 || rows[fy - 1][fx] != '#';
                        bool edgeBottom = fy == FontHeight - 1 || rows[fy + 1][fx] != '#';
                        bool edgeLeft = fx == 0 || rows[fy][fx - 1] != '#';

                        for (int sy = 0; sy < scale; sy++)
                        {
                            int py = originYTop + (fy * scale + sy) * 1 + 0;
                            // 竖直渐变：以整个字形高度归一化（同 drawWord 的 v）。
                            float v = (fy * scale + sy + 0.5f) / (FontHeight * scale);
                            int grad = Mathf.Clamp(Mathf.FloorToInt((1f - v) * Fill.Length), 0, Fill.Length - 1);
                            Color32 c = Fill[grad];
                            if (edgeTop && sy == 0)
                                c = Edge;
                            else if (edgeBottom && sy == scale - 1)
                                c = Under;
                            else if (edgeLeft && sy > 0 && sy < scale - 1 && grad < Fill.Length - 1)
                                c = Fill[grad + 1];

                            for (int sx = 0; sx < scale; sx++)
                            {
                                int px = originX + (gx * scale) + fx * scale + sx;
                                int idx = py * W + px;
                                if (idx < 0 || idx >= W * H)
                                    continue;
                                ink[idx] = c;
                                inkMask[idx] = true;
                            }
                        }
                    }
                }
            }

            // 描边 + 投影（自顶向下坐标，投影在右下）。
            var finalTop = new Color32[W * H];
            var outlineMask = new bool[W * H];
            for (int y = 0; y < H; y++)
            {
                for (int x = 0; x < W; x++)
                {
                    int idx = y * W + x;
                    if (inkMask[idx])
                    {
                        finalTop[idx] = ink[idx];
                        continue;
                    }

                    bool near = false;
                    for (int dy = -2; dy <= 2 && !near; dy++)
                        for (int dx = -2; dx <= 2 && !near; dx++)
                        {
                            int nx = x + dx, ny = y + dy;
                            if (nx < 0 || ny < 0 || nx >= W || ny >= H)
                                continue;
                            near = inkMask[ny * W + nx];
                        }

                    if (near)
                    {
                        finalTop[idx] = Outline;
                        outlineMask[idx] = true;
                        continue;
                    }

                    // 投影只落在右下方：检查左上方 1–2 格是否有字/描边。
                    bool shadow = false;
                    for (int dy = -2; dy <= -1 && !shadow; dy++)
                        for (int dx = -2; dx <= -1 && !shadow; dx++)
                        {
                            int nx = x + dx, ny = y + dy;
                            if (nx < 0 || ny < 0 || nx >= W || ny >= H)
                                continue;
                            int nidx = ny * W + nx;
                            shadow = inkMask[nidx] || outlineMask[nidx];
                        }

                    if (shadow)
                    {
                        finalTop[idx] = new Color32(Shadow.r, Shadow.g, Shadow.b, Shadow.a);
                        continue;
                    }

                }
            }

            // 翻成 SetPixels32 约定（自底向上）。
            var pixels = new Color32[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                    pixels[(H - 1 - y) * W + x] = finalTop[y * W + x];

            return pixels;
        }
    }
}
