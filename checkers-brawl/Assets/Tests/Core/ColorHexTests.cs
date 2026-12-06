using NUnit.Framework;
using CheckersBrawl.Core;
using UnityEngine;

namespace CheckersBrawl.Tests
{
    /// <summary>
    /// <see cref="ColorHex"/> 契约测试：六位/八位制、井号可省、大小写、非法输入拒绝、
    /// 兜底品红。纯 C#（不碰 Unity 原生调用），无头验证台可跑。
    /// </summary>
    public class ColorHexTests
    {
        [Test]
        public void SixDigit_ParsesRgbAndOpaqueAlpha()
        {
            Assert.IsTrue(ColorHex.TryParse("#FF3A29", out Color color));
            Assert.AreEqual(1f, color.r, 1e-6f);
            Assert.AreEqual(58f / 255f, color.g, 1e-6f);
            Assert.AreEqual(41f / 255f, color.b, 1e-6f);
            Assert.AreEqual(1f, color.a, 1e-6f, "六位制 alpha 应为 255");
        }

        [Test]
        public void EightDigit_ParsesAlpha()
        {
            Assert.IsTrue(ColorHex.TryParse("3366FF80", out Color color));
            Assert.AreEqual(51f / 255f, color.r, 1e-6f);
            Assert.AreEqual(102f / 255f, color.g, 1e-6f);
            Assert.AreEqual(1f, color.b, 1e-6f);
            Assert.AreEqual(128f / 255f, color.a, 1e-6f);
        }

        [Test]
        public void HashPrefixOptional_And_CaseInsensitive()
        {
            Color withHash = ColorHex.Parse("#AbCdEf");
            Color withoutHash = ColorHex.Parse("abcdef");
            Color upper = ColorHex.Parse("#ABCDEF");

            Assert.AreEqual(withHash, withoutHash);
            Assert.AreEqual(withHash, upper);
        }

        [Test]
        public void SurroundingWhitespace_IsTrimmed()
        {
            Assert.IsTrue(ColorHex.TryParse("  #FF3A29\t", out Color color));
            Assert.AreEqual(ColorHex.Parse("#FF3A29"), color);
        }

        [Test]
        public void InvalidInputs_ReturnFalseAndMagenta()
        {
            string[] invalid =
            {
                null,
                "",
                "#12345",
                "FF3A2",
                "FF3A292",
                "FF3A2Z",
                "#GGGGGG",
                "#",
                "##FF3A29",
            };

            foreach (string hex in invalid)
            {
                Assert.IsFalse(ColorHex.TryParse(hex, out Color color), "应拒绝：" + (hex ?? "<null>"));
                Assert.AreEqual(Color.magenta, color, "失败兜底应为品红：" + (hex ?? "<null>"));
                Assert.AreEqual(Color.magenta, ColorHex.Parse(hex), "Parse 失败兜底应为品红：" + hex);
            }
        }

        [Test]
        public void TryParse32_IsByteExact_AndMatchesTryParse()
        {
            Assert.IsTrue(ColorHex.TryParse32("#3366FF80", out Color32 packed));
            Assert.AreEqual((byte)0x33, packed.r);
            Assert.AreEqual((byte)0x66, packed.g);
            Assert.AreEqual((byte)0xFF, packed.b);
            Assert.AreEqual((byte)0x80, packed.a);

            Assert.IsTrue(ColorHex.TryParse("#3366FF80", out Color color));
            Assert.AreEqual(packed.r / 255f, color.r, 1e-6f);
            Assert.AreEqual(packed.g / 255f, color.g, 1e-6f);
            Assert.AreEqual(packed.b / 255f, color.b, 1e-6f);
            Assert.AreEqual(packed.a / 255f, color.a, 1e-6f);

            Assert.IsFalse(ColorHex.TryParse32("no", out Color32 failed));
            Assert.AreEqual(new Color32(255, 0, 255, 255), failed, "失败兜底应为品红");
        }

        [Test]
        public void Parse_MatchesTryParseOnValidInput()
        {
            Assert.AreEqual(ColorHex.Parse("#0A1400E6"), ColorHex.Parse("0a1400e6"));
            Assert.IsTrue(ColorHex.TryParse("#0A1400E6", out Color color));
            Assert.AreEqual(color, ColorHex.Parse("#0A1400E6"));
        }
    }
}
