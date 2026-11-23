using UnityEngine;

namespace PirateCrew.Fx
{
    /// <summary>
    /// 伤害数字用的**程序化粗体点阵字模**（8×8，移植自 dnfx-godot 05-modern-indie 的
    /// `PixelFont.BOLD`；该 demo 复刻 Stardew Valley `NumberSprite.cs`）。
    ///
    /// 【为什么自己画】伤害数字只有 0-9 与 '-'/'+' 等少量字符；点阵生成与中文字体无关，
    /// 算法是纯 C#，可在无头验证台断言字形/尺寸。
    /// 【一处算法两处用】表现层生成内存贴图；预览管线直接读 <see cref="CreatePixels"/> 的像素，
    /// 不复制第二份字形。
    /// </summary>
    public static class DamageNumberGlyph
    {
        /// <summary>字形宽（字体像素）。</summary>
        public const int GlyphWidth = 8;

        /// <summary>字形高（字体像素）。</summary>
        public const int GlyphHeight = 8;

        /// <summary>字距（字体像素；dnfx 的 `pad` = 2）。</summary>
        public const int GlyphSpacing = 2;

        /// <summary>
        /// 每行一个字节、bit7 = 最左列；行序自上而下（第 8 行为 0，是基线留白）。
        /// 数据与 dnfx-godot `05-modern-indie/src/core/pixel_font.gd` 的 "bold8x8" 一致。
        /// </summary>
        static readonly byte[] Zero = { 60, 102, 110, 118, 102, 102, 60, 0 };
        static readonly byte[] One = { 24, 56, 24, 24, 24, 24, 126, 0 };
        static readonly byte[] Two = { 60, 102, 6, 12, 48, 96, 126, 0 };
        static readonly byte[] Three = { 60, 102, 6, 28, 6, 102, 60, 0 };
        static readonly byte[] Four = { 12, 28, 60, 108, 126, 12, 12, 0 };
        static readonly byte[] Five = { 60, 102, 96, 124, 6, 102, 60, 0 };
        static readonly byte[] Six = { 28, 48, 96, 124, 102, 102, 60, 0 };
        static readonly byte[] Seven = { 126, 99, 6, 12, 24, 24, 24, 0 };
        static readonly byte[] Eight = { 60, 102, 102, 60, 102, 102, 60, 0 };
        static readonly byte[] Nine = { 60, 102, 102, 62, 6, 12, 56, 0 };
        static readonly byte[] Minus = { 0, 0, 0, 252, 0, 0, 0, 0 };
        static readonly byte[] Plus = { 0, 48, 48, 252, 48, 48, 0, 0 };
        static readonly byte[] Dot = { 0, 0, 0, 0, 0, 0, 24, 0 };
        static readonly byte[] Unknown = { 255, 129, 189, 165, 153, 129, 255, 0 };

        /// <summary>取字形（8 行、每行 8 bit；未知字符回落到方框）。</summary>
        public static byte[] GetGlyph(char c)
        {
            switch (c)
            {
                case '0': return Zero;
                case '1': return One;
                case '2': return Two;
                case '3': return Three;
                case '4': return Four;
                case '5': return Five;
                case '6': return Six;
                case '7': return Seven;
                case '8': return Eight;
                case '9': return Nine;
                case '-': return Minus;
                case '+': return Plus;
                case '.': return Dot;
                default: return Unknown;
            }
        }

        /// <summary>字形是否为实心像素（col 0..7 从左到右，row 0..7 从上到下）。</summary>
        public static bool IsLit(char c, int col, int row)
        {
            if (col < 0 || col >= GlyphWidth || row < 0 || row >= GlyphHeight)
                return false;
            byte[] glyph = GetGlyph(c);
            return (glyph[row] & (1 << (GlyphWidth - 1 - col))) != 0;
        }

        /// <summary>内容像素尺寸（不含描边）：宽 = n×8 + (n−1)×2；高 = 8。</summary>
        public static void Measure(string text, out int width, out int height)
        {
            int n = string.IsNullOrEmpty(text) ? 0 : text.Length;
            width = n <= 0 ? GlyphWidth : n * GlyphWidth + (n - 1) * GlyphSpacing;
            height = GlyphHeight;
        }

        /// <summary>
        /// 生成整串文本的像素（含描边）。输出像素序为 <c>Texture2D.SetPixels32</c> 约定
        /// （索引 0 = 左下角，逐行向上）；预览管线按同一约定解码。
        /// </summary>
        public static Color32[] CreatePixels(
            string text, int scale, int outline, Color32 fill, Color32 outlineColor,
            out int width, out int height)
        {
            if (scale < 1)
                scale = 1;
            if (outline < 0)
                outline = 0;

            Measure(text, out int contentW, out int contentH);

            int totalW = (contentW + outline * 2) * scale;
            int totalH = (contentH + outline * 2) * scale;
            var pixels = new Color32[totalW * totalH];

            for (int y = 0; y < totalH; y++)
            {
                for (int x = 0; x < totalW; x++)
                {
                    int fx = x / scale - outline;
                    int fyBottom = y / scale - outline;
                    int fy = contentH - 1 - fyBottom;

                    Color32 c;
                    if (IsLitAt(text, fx, fy))
                        c = fill;
                    else if (outline > 0 && IsLitAtOutline(text, fx, fy, outline))
                        c = outlineColor;
                    else
                        c = new Color32(0, 0, 0, 0);

                    pixels[y * totalW + x] = c;
                }
            }

            width = totalW;
            height = totalH;
            return pixels;
        }

        static bool IsLitAt(string text, int fx, int fy)
        {
            if (string.IsNullOrEmpty(text) || fy < 0 || fy >= GlyphHeight)
                return false;

            int advance = GlyphWidth + GlyphSpacing;
            int index = fx / advance;
            if (fx < 0 || index < 0 || index >= text.Length)
                return false;

            int col = fx - index * advance;
            if (col < 0 || col >= GlyphWidth)
                return false;

            return IsLit(text[index], col, fy);
        }

        static bool IsLitAtOutline(string text, int fx, int fy, int thickness)
        {
            for (int dy = -thickness; dy <= thickness; dy++)
            {
                for (int dx = -thickness; dx <= thickness; dx++)
                {
                    if (dx == 0 && dy == 0)
                        continue;
                    if (IsLitAt(text, fx + dx, fy + dy))
                        return true;
                }
            }
            return false;
        }
    }
}
