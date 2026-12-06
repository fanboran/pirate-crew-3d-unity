using NUnit.Framework;
using CheckersBrawl.Core;
using UnityEngine;

namespace CheckersBrawl.Tests
{
    /// <summary>
    /// <see cref="SrgbColorSpace"/> 契约测试，以及云海取色链「入口 encode 一次 + 源色逆推」的
    /// 不变量：修正后材质 stored 与 shader 最终收到的线性值都应与修正前逐值一致。
    ///
    /// 口径（Unity 边界）：材质 <c>Color</c> 属性存 sRGB，引擎上传时转线性。
    ///   · 修正前：材质 stored = S（线性值直写），shader 最终 = Decode(S)；
    ///   · 修正后：源色 sRGB = Src，baker 入口 Decode 后在出口 Encode，
    ///     材质 stored' = Encode(Decode(Src))，shader 最终 = Decode(Src)。
    ///   普通路线 Src = S ⇒ stored' = S、最终 = Decode(S)；
    ///   海床带线性域 gain：Src = Encode(Decode(S) / gain) ⇒ gain(Decode(Src)) = Decode(S)、
    ///   stored' = Encode(Decode(S)) = S。
    /// 全部纯 C#，不碰 GameObject / Material / 原生 ECall，无头验证台可跑。
    /// </summary>
    public class SrgbColorSpaceTests
    {
        const float Tolerance = 1e-6f;

        [Test]
        public void AllEightBitSrgbLevels_EncodeDecodeRoundTripExactly()
        {
            for (int v = 0; v <= 255; v++)
            {
                float srgb = v / 255f;
                float linear = SrgbColorSpace.SrgbToLinear(srgb);
                int back = (int)System.Math.Round(SrgbColorSpace.LinearToSrgb(linear) * 255f);
                Assert.AreEqual(v, back, "8-bit sRGB " + v + " 经 Decode→Encode 未回到原字节");
            }
        }

        [TestCase("A8C4DD")]   // Cloud_Blue 旧色卡（现材质 stored = Decode(此值)）
        [TestCase("EAD6A6")]   // Beach_Sand
        [TestCase("0D0A08")]   // INK
        [TestCase("FF3A29")]   // HERO_RED
        [TestCase("F0F7FF")]   // SEA_FOAM
        [TestCase("2F5E63")]   // Cloud_SeabedDeep 旧色卡
        [TestCase("FFF2DB")]   // 暖白
        public void PaletteCardHex_EncodeOfDecodeKeepsBytes(string hex)
        {
            Color srgb = ColorHex.Parse(hex);
            Color back = SrgbColorSpace.LinearToSrgb(SrgbColorSpace.SrgbToLinear(srgb));
            Assert.AreEqual(srgb.r, back.r, Tolerance, hex + " R");
            Assert.AreEqual(srgb.g, back.g, Tolerance, hex + " G");
            Assert.AreEqual(srgb.b, back.b, Tolerance, hex + " B");
        }

        [Test]
        public void ArbitraryLinearValues_DecodeOfEncodeIsIdentity()
        {
            for (int i = 0; i <= 4096; i++)
            {
                float v = i / 4096f;
                float back = SrgbColorSpace.SrgbToLinear(SrgbColorSpace.LinearToSrgb(v));
                Assert.AreEqual(v, back, Tolerance, "线性值 " + v + " 经 Encode→Decode 未闭合");
            }
        }

        [Test]
        public void CloudBlue_OldStoredLinearValue_IsReproducedExactly()
        {
            // 现材质 Cloud_Blue.mat 的 _BaseColor（线性语义，= Decode(#A8C4DD)）。
            Color oldStored = new Color(0.39157245f, 0.55201143f, 0.7230551f);
            Color oldFinal = SrgbColorSpace.SrgbToLinear(oldStored);

            // 新色卡 srgb 三元组 = 旧 stored（直接当 sRGB 用）。
            Color newStored = SrgbColorSpace.LinearToSrgb(SrgbColorSpace.SrgbToLinear(oldStored));
            Color newFinal = SrgbColorSpace.SrgbToLinear(newStored);

            AssertColorClose(oldStored, newStored, "修正后 stored 应等于旧 stored");
            AssertColorClose(oldFinal, newFinal, "修正后 shader 最终值应等于旧最终值");
        }

        [Test]
        public void SeabedGain_SandWith_1_11_1_07_0_53_PreservesStoredAndFinal()
        {
            // Cloud_Sand_Seabed.mat 的 _BaseColor（旧管线：gain 后的线性值直写）。
            Color oldStored = new Color(0.8783407f, 0.7975825f, 0.32002845f);
            AssertSeabedGainInverse(oldStored, new Color(1.11f, 1.07f, 0.53f), "Cloud_Sand_Seabed");
        }

        [Test]
        public void SeabedGain_DeepBed_PreservesStoredAndFinal()
        {
            // Cloud_SeabedDeep.mat 的 _BaseColor。
            Color oldStored = new Color(0.031552903f, 0.11976768f, 0.06612904f);
            AssertSeabedGainInverse(oldStored, new Color(1.11f, 1.07f, 0.53f), "Cloud_SeabedDeep");
        }

        [Test]
        public void SeabedLowColor_DerivedFromStoredBase_IsUnchanged()
        {
            // 旧管线 _LowColor = 0.7 × 已存 base；修正后对编码后的 base 乘 0.7 原样写入。
            Color oldStored = new Color(0.8783407f, 0.7975825f, 0.32002845f);
            Color oldLow = new Color(oldStored.r * 0.7f, oldStored.g * 0.7f, oldStored.b * 0.7f);

            Color newStored = SrgbColorSpace.LinearToSrgb(SrgbColorSpace.SrgbToLinear(oldStored));
            Color newLow = new Color(newStored.r * 0.7f, newStored.g * 0.7f, newStored.b * 0.7f);

            AssertColorClose(oldLow, newLow, "_LowColor 应逐值不变");
        }

        [Test]
        public void Alpha_IsPreservedByBothDirections()
        {
            Color srgb = new Color(0.2f, 0.4f, 0.6f, 0.25f);
            Assert.AreEqual(0.25f, SrgbColorSpace.SrgbToLinear(srgb).a);
            Assert.AreEqual(0.25f, SrgbColorSpace.LinearToSrgb(srgb).a);
        }

        static void AssertSeabedGainInverse(Color oldStored, Color gain, string label)
        {
            Color oldFinal = SrgbColorSpace.SrgbToLinear(oldStored);

            // 按链反推源 sRGB：Decode(Src) / gain = Decode(oldStored)。
            Color linearTarget = SrgbColorSpace.SrgbToLinear(oldStored);
            Color srcLinear = new Color(linearTarget.r / gain.r, linearTarget.g / gain.g, linearTarget.b / gain.b);
            Color srcSrgb = SrgbColorSpace.LinearToSrgb(srcLinear);

            // 新管线：Decode(源) → gain → Encode 写材质；最终 = gain(Decode(源))。
            Color decoded = SrgbColorSpace.SrgbToLinear(srcSrgb);
            Color newStored = SrgbColorSpace.LinearToSrgb(
                new Color(decoded.r * gain.r, decoded.g * gain.g, decoded.b * gain.b));
            Color newFinal = new Color(decoded.r * gain.r, decoded.g * gain.g, decoded.b * gain.b);

            AssertColorClose(oldStored, newStored, label + " 的 stored 应不变");
            AssertColorClose(oldFinal, newFinal, label + " 的 shader 最终值应不变");
        }

        static void AssertColorClose(Color expected, Color actual, string message)
        {
            Assert.AreEqual(expected.r, actual.r, Tolerance, message + " R");
            Assert.AreEqual(expected.g, actual.g, Tolerance, message + " G");
            Assert.AreEqual(expected.b, actual.b, Tolerance, message + " B");
            Assert.AreEqual(expected.a, actual.a, Tolerance, message + " A");
        }
    }
}
