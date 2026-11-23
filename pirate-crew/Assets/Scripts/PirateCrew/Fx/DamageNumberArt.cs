using System.Collections.Generic;
using UnityEngine;

namespace PirateCrew.Fx
{
    /// <summary>
    /// 伤害数字的**美术渲染器**：pixelfx `ui/damage-number` 的 `drawWord` 质感原样移植
    /// （5×7 "big" 字模 + 每字竖直渐变 + 顶边受光 + 底边暗面 + 1px 深描边 + 右下投影）。
    ///
    /// 【字形】来自 pixelfx `src/core/font.js` 的 BIG（比例字宽、字距 1）。
    /// 【配色】damage-number 默认调色板：
    ///   C0 #1A0508 / C1 #4A0B12 / C2 #8C1420 / C3 #D42A2E / C4 #FF5A4A / C5 #FF9A86 / C6 #FFD8CC / C7 #FFFFFF
    ///   fill = C3→C5 竖直渐变，顶边 C6、底边 C2、左缘提亮一档、描边 C0、投影 C0×50%。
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

        // 默认调色板（pixelfx damage-number）。
        static readonly Color32 C0 = new Color32(0x1A, 0x05, 0x08, 0xFF);
        static readonly Color32 C1 = new Color32(0x4A, 0x0B, 0x12, 0xFF);
        static readonly Color32 C2 = new Color32(0x8C, 0x14, 0x20, 0xFF);
        static readonly Color32 C3 = new Color32(0xD4, 0x2A, 0x2E, 0xFF);
        static readonly Color32 C4 = new Color32(0xFF, 0x5A, 0x4A, 0xFF);
        static readonly Color32 C5 = new Color32(0xFF, 0x9A, 0x86, 0xFF);
        static readonly Color32 C6 = new Color32(0xFF, 0xD8, 0xCC, 0xFF);

        static readonly Color32[] Fill = { C3, C3, C4, C5 };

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
                                c = C6;
                            else if (edgeBottom && sy == scale - 1)
                                c = C2;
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
                    for (int dy = -1; dy <= 1 && !near; dy++)
                        for (int dx = -1; dx <= 1 && !near; dx++)
                        {
                            int nx = x + dx, ny = y + dy;
                            if (nx < 0 || ny < 0 || nx >= W || ny >= H)
                                continue;
                            near = inkMask[ny * W + nx];
                        }

                    if (near)
                    {
                        finalTop[idx] = C0;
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
                        finalTop[idx] = new Color32(C0.r, C0.g, C0.b, 128);
                        continue;
                    }

                    // 原版 p.glow：字外 1–2px 叠一层低 alpha 的红光。
                    bool glow = false;
                    for (int dy = -2; dy <= 2 && !glow; dy++)
                        for (int dx = -2; dx <= 2 && !glow; dx++)
                        {
                            int nx = x + dx, ny = y + dy;
                            if (nx < 0 || ny < 0 || nx >= W || ny >= H)
                                continue;
                            glow = inkMask[ny * W + nx];
                        }

                    if (glow)
                        finalTop[idx] = new Color32(C4.r, C4.g, C4.b, 0x48);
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
