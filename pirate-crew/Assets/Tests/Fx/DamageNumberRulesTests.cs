using NUnit.Framework;
using UnityEngine;
using PirateCrew.Fx;

namespace PirateCrew.Fx.Tests
{
    /// <summary>
    /// 伤害数字规则核 + 8×8 点阵字形测试（无头可跑）：分档/配色、Stardew 弹跳物理、
    /// 停靠淡出、越高越大，以及字形尺寸/描边。
    /// </summary>
    [TestFixture]
    public class DamageNumberRulesTests
    {
        private const float Eps = 1e-4f;
        private const float Dt = 1f / 60f;

        [Test]
        public void TierFor_SplitsByDamageRatio()
        {
            Assert.AreEqual(DamageTier.Light, DamageNumberRules.TierFor(10f, 100));
            Assert.AreEqual(DamageTier.Normal, DamageNumberRules.TierFor(20f, 100));
            Assert.AreEqual(DamageTier.Heavy, DamageNumberRules.TierFor(50f, 100));
            Assert.AreEqual(DamageTier.Critical, DamageNumberRules.TierFor(80f, 100));
            Assert.AreEqual(DamageTier.Light, DamageNumberRules.TierFor(999f, 0), "maxHealth≤0 回落最轻档");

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
            Assert.AreEqual(new Color32(0x1A, 0x1A, 0x24, 0xD9), DamageNumberRules.OutlineColor);

            Assert.AreEqual(0.90f, DamageNumberRules.TierScale(DamageTier.Light), Eps);
            Assert.AreEqual(1.00f, DamageNumberRules.TierScale(DamageTier.Normal), Eps);
            Assert.AreEqual(1.15f, DamageNumberRules.TierScale(DamageTier.Heavy), Eps);
            Assert.AreEqual(1.35f, DamageNumberRules.TierScale(DamageTier.Critical), Eps);
        }

        [Test]
        public void Launch_IsDeterministic_WithUpwardAndSmallSideVelocity()
        {
            DamageNumberMotion a = DamageNumberMotion.Launch(42);
            DamageNumberMotion b = DamageNumberMotion.Launch(42);
            Assert.AreEqual(a.Vy, b.Vy, Eps, "同种子必须同起跳（回归可复现）");
            Assert.AreEqual(a.Vx, b.Vx, Eps);

            Assert.Greater(a.Vy, 0f, "起跳向上");
            Assert.LessOrEqual(Mathf.Abs(a.Vx), 60f * DamageNumberRules.WorldPerPixel + Eps,
                "水平初速最多 1px/帧");

            // 起跳速度落在 5.5–6.2 px/帧 的换算区间。
            float perFrame = a.Vy / (60f * DamageNumberRules.WorldPerPixel);
            Assert.That(perFrame, Is.InRange(5.5f - 0.01f, 6.2f + 0.01f));
        }

        [Test]
        public void Motion_RisesFallsAndBouncesTwice()
        {
            DamageNumberMotion m = DamageNumberMotion.Launch(7);

            float peak = 0f;
            bool sawFirstBounce = false;
            bool sawSecondBounce = false;
            int lastBounces = 0;

            for (int i = 0; i < 120; i++)
            {
                m.Step(Dt);
                peak = Mathf.Max(peak, m.Y);
                if (m.Bounces > lastBounces)
                {
                    if (m.Bounces == 1) sawFirstBounce = true;
                    if (m.Bounces == 2) sawSecondBounce = true;
                    lastBounces = m.Bounces;
                }
            }

            Assert.Greater(peak, 0.5f, "必须跳起（峰值高度明显）");
            Assert.IsTrue(sawFirstBounce, "必须落地反弹一次");
            Assert.IsTrue(sawSecondBounce, "最多反弹两次（第二次应发生）");
            Assert.LessOrEqual(m.Bounces, DamageNumberRules.MaxBounces);
            Assert.IsTrue(m.Resting, "两次反弹后停靠");
            Assert.AreEqual(0f, m.Y, 1e-3f, "停靠线在 Y=0");
        }

        [Test]
        public void Motion_RestsThenFadesAndExpires()
        {
            DamageNumberMotion m = DamageNumberMotion.Launch(11);
            int guard = 0;
            while (!m.Resting && guard++ < 200)
                m.Step(Dt);

            Assert.IsTrue(m.Resting, "两次反弹后必须停靠");
            Assert.AreEqual(1f, m.Alpha, Eps, "停靠瞬间不淡出");

            for (int i = 0; i < 10; i++)
                m.Step(Dt);
            Assert.AreEqual(1f, m.Alpha, Eps, "停靠后 0.4s 内保持全不透明");

            for (int i = 0; i < 20; i++)
                m.Step(Dt);
            Assert.Less(m.Alpha, 1f, "0.4s 后开始淡出");

            m = DamageNumberMotion.Launch(11);
            for (int i = 0; i < DamageNumberRules.MaxLifeFrames + 5; i++)
                m.Step(Dt);
            Assert.IsTrue(m.Expired, "超过 240 帧硬上限必须过期");
        }

        [Test]
        public void Scale_GrowsWithHeightAboveDockLine()
        {
            DamageNumberMotion m = DamageNumberMotion.Launch(3);
            Assert.AreEqual(1f, m.Scale, Eps, "停靠线上为 1 倍");

            float peak = 0f;
            for (int i = 0; i < 20; i++)
            {
                m.Step(Dt);
                peak = Mathf.Max(peak, m.Scale);
            }

            Assert.Greater(peak, 1f, "跳得越高字越大");
            Assert.LessOrEqual(peak, 2f + Eps, "封顶 2 倍");
        }

        [Test]
        public void Glyph_MeasuresAndLightsExpectedPixels()
        {
            DamageNumberGlyph.Measure("12", out int w, out int h);
            Assert.AreEqual(18, w, "8+2+8");
            Assert.AreEqual(8, h);

            // '1' 顶行只有中列亮；'0' 顶行中段亮、左上角不亮。
            Assert.IsTrue(DamageNumberGlyph.IsLit('1', 3, 0));
            Assert.IsFalse(DamageNumberGlyph.IsLit('1', 0, 0));
            Assert.IsTrue(DamageNumberGlyph.IsLit('0', 3, 0));
            Assert.IsFalse(DamageNumberGlyph.IsLit('0', 0, 0));
        }

        [Test]
        public void Glyph_PixelsIncludeOutlineAndScale()
        {
            Color32 fill = new Color32(255, 255, 255, 255);
            Color32 outline = new Color32(26, 26, 36, 217);
            Color32[] pixels = DamageNumberGlyph.CreatePixels(
                "1", 2, 1, fill, outline, out int w, out int h);

            Assert.AreEqual(20, w);
            Assert.AreEqual(20, h);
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
