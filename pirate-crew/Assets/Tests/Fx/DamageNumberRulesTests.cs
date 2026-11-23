using NUnit.Framework;
using UnityEngine;
using PirateCrew.Fx;

namespace PirateCrew.Fx.Tests
{
    /// <summary>
    /// 伤害数字规则核 + 点阵字形测试（无头可跑）：分档/配色/线性上浮与淡出/字形尺寸与描边。
    /// 口径 = 本仓旧 DamageNumberFx（世界空间、3×5 点阵、竖直上浮）。
    /// </summary>
    [TestFixture]
    public class DamageNumberRulesTests
    {
        private const float Eps = 1e-4f;

        [Test]
        public void TierFor_SplitsByDamageRatio()
        {
            Assert.AreEqual(DamageTier.Light, DamageNumberRules.TierFor(10f, 100));
            Assert.AreEqual(DamageTier.Normal, DamageNumberRules.TierFor(20f, 100));
            Assert.AreEqual(DamageTier.Heavy, DamageNumberRules.TierFor(50f, 100));
            Assert.AreEqual(DamageTier.Critical, DamageNumberRules.TierFor(80f, 100));
            Assert.AreEqual(DamageTier.Light, DamageNumberRules.TierFor(999f, 0), "maxHealth≤0 回落最轻档");

            // 边界：0.15 落 Normal、0.35 落 Heavy、0.60 落 Critical。
            Assert.AreEqual(DamageTier.Normal, DamageNumberRules.TierFor(15f, 100));
            Assert.AreEqual(DamageTier.Heavy, DamageNumberRules.TierFor(35f, 100));
            Assert.AreEqual(DamageTier.Critical, DamageNumberRules.TierFor(60f, 100));
        }

        [Test]
        public void TierColorsAndScales_MatchArtBiblePalette()
        {
            Assert.AreEqual(new Color32(0xF3, 0xE9, 0xD2, 0xFF), DamageNumberRules.TierColor(DamageTier.Light));
            Assert.AreEqual(new Color32(0xFF, 0xC2, 0x4B, 0xFF), DamageNumberRules.TierColor(DamageTier.Normal));
            Assert.AreEqual(new Color32(0xFF, 0x7A, 0x1A, 0xFF), DamageNumberRules.TierColor(DamageTier.Heavy));
            Assert.AreEqual(new Color32(0xCC, 0x22, 0x22, 0xFF), DamageNumberRules.TierColor(DamageTier.Critical));
            Assert.AreEqual(new Color32(0x2A, 0x2A, 0x2A, 0xFF), DamageNumberRules.OutlineColor);

            Assert.AreEqual(0.90f, DamageNumberRules.TierScale(DamageTier.Light), Eps);
            Assert.AreEqual(1.00f, DamageNumberRules.TierScale(DamageTier.Normal), Eps);
            Assert.AreEqual(1.15f, DamageNumberRules.TierScale(DamageTier.Heavy), Eps);
            Assert.AreEqual(1.35f, DamageNumberRules.TierScale(DamageTier.Critical), Eps);
        }

        [Test]
        public void Lifecycle_IsLinearOverNineTenths()
        {
            Assert.AreEqual(0.90f, DamageNumberRules.Lifetime, 1e-3f);

            Assert.AreEqual(DamageNumberRules.SpawnScale, DamageNumberRules.SizeAt(0f), Eps);
            Assert.AreEqual(1f, DamageNumberRules.SizeAt(DamageNumberRules.Lifetime), Eps);
            Assert.AreEqual((DamageNumberRules.SpawnScale + 1f) * 0.5f,
                DamageNumberRules.SizeAt(DamageNumberRules.Lifetime * 0.5f), 1e-3f);

            Assert.AreEqual(0f, DamageNumberRules.RiseAt(0f), Eps);
            Assert.AreEqual(DamageNumberRules.Rise, DamageNumberRules.RiseAt(DamageNumberRules.Lifetime), 1e-3f);
            Assert.AreEqual(DamageNumberRules.Rise * 0.5f,
                DamageNumberRules.RiseAt(DamageNumberRules.Lifetime * 0.5f), 1e-3f);

            Assert.AreEqual(1f, DamageNumberRules.AlphaAt(0f), Eps);
            Assert.AreEqual(0f, DamageNumberRules.AlphaAt(DamageNumberRules.Lifetime), Eps);
            Assert.AreEqual(0.5f, DamageNumberRules.AlphaAt(DamageNumberRules.Lifetime * 0.5f), 1e-3f);

            Assert.IsFalse(DamageNumberRules.IsExpired(DamageNumberRules.Lifetime - 0.01f));
            Assert.IsTrue(DamageNumberRules.IsExpired(DamageNumberRules.Lifetime));
        }

        [Test]
        public void Label_RoundsToNonNegativeInteger()
        {
            Assert.AreEqual("12", DamageNumberRules.Label(12.4f));
            Assert.AreEqual("13", DamageNumberRules.Label(12.6f));
            Assert.AreEqual("0", DamageNumberRules.Label(0.4f));
            Assert.AreEqual("0", DamageNumberRules.Label(-3f), "负值夹到 0");
            Assert.AreEqual("100", DamageNumberRules.Label(100f));
        }

        [Test]
        public void Glyph_MeasuresAndLightsExpectedPixels()
        {
            DamageNumberGlyph.Measure("12", out int w, out int h);
            Assert.AreEqual(7, w, "3+1+3");
            Assert.AreEqual(5, h);

            // '1' 顶行只有中列亮；'0' 四角亮、中心不亮。
            Assert.IsTrue(DamageNumberGlyph.IsLit('1', 1, 0));
            Assert.IsFalse(DamageNumberGlyph.IsLit('1', 0, 0));
            Assert.IsTrue(DamageNumberGlyph.IsLit('0', 0, 0));
            Assert.IsFalse(DamageNumberGlyph.IsLit('0', 1, 2));
        }

        [Test]
        public void Glyph_PixelsIncludeOutlineAndScale()
        {
            Color32 fill = new Color32(255, 255, 255, 255);
            Color32 outline = new Color32(42, 42, 42, 255);
            Color32[] pixels = DamageNumberGlyph.CreatePixels(
                "1", 4, 1, fill, outline, out int w, out int h);

            // 内容 3×5 + 四周 1 格描边，再 ×4：宽 20、高 28。
            Assert.AreEqual(20, w);
            Assert.AreEqual(28, h);
            Assert.AreEqual(w * h, pixels.Length);

            bool hasFill = false, hasOutline = false;
            foreach (Color32 p in pixels)
            {
                if (p.a == 0)
                    continue;
                if (p.Equals(fill)) hasFill = true;
                if (p.Equals(outline)) hasOutline = true;
            }

            Assert.IsTrue(hasFill, "必须含填充色像素");
            Assert.IsTrue(hasOutline, "必须含描边色像素");
        }
    }
}
