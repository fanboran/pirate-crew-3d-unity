using System.Globalization;
using UnityEngine;

namespace CheckersBrawl.Core
{
    /// <summary>
    /// sRGB 十六进制颜色的纯 C# 解析（<c>#RRGGBB</c> / <c>#RRGGBBAA</c>；<c>#</c> 可省、大小写不限）。
    ///
    /// 【为什么不用 <c>ColorUtility.TryParseHtmlString</c>】它是原生 <c>ECall</c>，脱离 Unity
    /// 运行时必抛 <c>SecurityException</c>（见 external/harness/README.md）——配色目录/调色板
    /// 一旦用了它，整个色值表就无法在无头验证台上断言。本类自实现解析，保住"色值可无头测试"。
    ///
    /// 【两个出口】<see cref="TryParse"/> 给需要 <see cref="Color"/> 的调用方；
    /// <see cref="TryParse32"/> 直接给字节（theme.xml 这类以 <see cref="Color32"/> 存色表的调用方，
    /// 避免经 float 色值再转回字节）。两者逐字节同源。
    ///
    /// 【兜底口径】<see cref="Parse"/> 失败返回品红（便于肉眼发现问题）；需要区分
    /// "解析失败"与"真·品红"的调用方用 <see cref="TryParse"/> / <see cref="TryParse32"/>。
    /// </summary>
    public static class ColorHex
    {
        /// <summary>纯 C# 十六进制解析；失败返回 false（不抛异常，<paramref name="color"/> 置品红）。</summary>
        public static bool TryParse32(string hex, out Color32 color)
        {
            color = new Color32(255, 0, 255, 255);
            if (string.IsNullOrEmpty(hex))
                return false;

            string text = hex.Trim();
            if (text.Length > 0 && text[0] == '#')
                text = text.Substring(1);

            if (text.Length != 6 && text.Length != 8)
                return false;

            if (!TryParseByte(text, 0, out int r)
                || !TryParseByte(text, 2, out int g)
                || !TryParseByte(text, 4, out int b))
                return false;

            int a = 255;
            if (text.Length == 8 && !TryParseByte(text, 6, out a))
                return false;

            color = new Color32((byte)r, (byte)g, (byte)b, (byte)a);
            return true;
        }

        /// <summary>纯 C# 十六进制解析；失败返回 false（不抛异常，<paramref name="color"/> 置品红）。</summary>
        public static bool TryParse(string hex, out Color color)
        {
            bool parsed = TryParse32(hex, out Color32 packed);
            color = new Color(packed.r / 255f, packed.g / 255f, packed.b / 255f, packed.a / 255f);
            return parsed;
        }

        /// <summary>解析 sRGB 十六进制；失败返回品红（与工程既有色值表兜底同口径）。</summary>
        public static Color Parse(string hex)
        {
            return TryParse(hex, out Color color) ? color : Color.magenta;
        }

        static bool TryParseByte(string text, int offset, out int value)
        {
            return int.TryParse(text.Substring(offset, 2), NumberStyles.HexNumber,
                CultureInfo.InvariantCulture, out value);
        }
    }
}
