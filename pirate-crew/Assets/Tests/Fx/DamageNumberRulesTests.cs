using NUnit.Framework;
using UnityEngine;
using PirateCrew.Fx;

namespace PirateCrew.Fx.Tests
{
    /// <summary>
    /// 伤害数字规则核 + 美术渲染测试（无头可跑）：分档、pixelfx damage-number 抛体/压扁/弹跳/
    /// 上飘淡出、以及 5×7 字模的渐变/描边/投影像素。
    /// </summary>
    [TestFixture]
    public class DamageNumberRulesTests
    {
        private const float Eps = 1e-4f;
        private const float Dt = 1f / 120f;

        [Test]
        public void TierFor_SplitsByDamageRatio()
        {
            Assert.AreEqual(DamageTier.Light, DamageNumberRules.TierFor(10f, 100));
            Assert.AreEqual(DamageTier.Normal, DamageNumberRules.TierFor(20f, 100));
            Assert.AreEqual(DamageTier.Heavy, DamageNumberRules.TierFor(50f, 100));
            Assert.AreEqual(DamageTier.Critical, DamageNumberRules.TierFor(80f, 100));
            Assert.AreEqual(DamageTier.Light, DamageNumberRules.TierFor(999f, 0));

            Assert.AreEqual(DamageTier.Normal, DamageNumberRules.TierFor(15f, 100));
            Assert.AreEqual(DamageTier.Heavy, DamageNumberRules.TierFor(35f, 100));
            Assert.AreEqual(DamageTier.Critical, DamageNumberRules.TierFor(60f, 100));

            Assert.AreEqual(0.90f, DamageNumberRules.TierScale(DamageTier.Light), Eps);
            Assert.AreEqual(1.00f, DamageNumberRules.TierScale(DamageTier.Normal), Eps);
            Assert.AreEqual(1.15f, DamageNumberRules.TierScale(DamageTier.Heavy), Eps);
            Assert.AreEqual(1.35f, DamageNumberRules.TierScale(DamageTier.Critical), Eps);
        }

        [Test]
        public void Launch_IsUpwardAndDeterministic()
        {
            DamageNumberMotion a = DamageNumberMotion.Launch(42);
            DamageNumberMotion b = DamageNumberMotion.Launch(42);

            Assert.AreEqual(DamageNumberRules.LaunchUpSpeed, a.Vy, Eps);
            Assert.AreEqual(a.Vx, b.Vx, Eps, "同种子同方向");
            Assert.AreEqual(a.Vy, b.Vy, Eps);
            Assert.LessOrEqual(Mathf.Abs(a.Vx), DamageNumberRules.LaunchSideSpeed + Eps);
        }

        [Test]
        public void Motion_ArcsUpLandsHopsAndRests()
        {
            DamageNumberMotion m = DamageNumberMotion.Launch(7);

            float firstLand = 2f * DamageNumberRules.LaunchUpSpeed / DamageNumberRules.Gravity;
            float peak = 0f;
            float peakAge = 0f;
            while (m.Age < firstLand)
            {
                m.Step(Dt);
                if (m.Y > peak)
                {
                    peak = m.Y;
                    peakAge = m.Age;
                }
            }

            Assert.Greater(peak, 0.6f, "抛物线顶点明显高于出字点");
            Assert.AreEqual(DamageNumberRules.LaunchUpSpeed / DamageNumberRules.Gravity, peakAge, 0.02f);
            Assert.AreEqual(1, m.Hops, "首次落地弹起一次");

            // 二段落定：弹跳总时长为 v/g + 0.36v/g。
            float restTime = 2f * DamageNumberRules.LaunchUpSpeed / DamageNumberRules.Gravity
                             + 2f * DamageNumberRules.LaunchUpSpeed * DamageNumberRules.BounceRetain / DamageNumberRules.Gravity;
            while (m.Age < restTime + 0.1f)
                m.Step(Dt);
            Assert.IsTrue(m.Resting, "弹一下后落定");
            Assert.AreEqual(0f, m.Y, 1e-3f);
        }

        [Test]
        public void Motion_SquashesOnLanding_AndStretchesWhileFalling()
        {
            DamageNumberMotion m = DamageNumberMotion.Launch(7);
            float firstLand = 2f * DamageNumberRules.LaunchUpSpeed / DamageNumberRules.Gravity;
            while (m.Age < firstLand - Dt)
                m.Step(Dt);

            // 刚好越过落地：Squash 拉满。
            m.Step(Dt);
            Assert.Greater(m.Squash, 0.7f, "落地瞬间明显压扁");
            Assert.Greater(m.ScaleX, m.ScaleY, "压扁时变宽变矮");

            // 下落最快附近：纵向拉伸。
            DamageNumberMotion fall = DamageNumberMotion.Launch(7);
            while (fall.Age < firstLand * 0.9f)
                fall.Step(Dt);
            Assert.Less(fall.Vy, -DamageNumberRules.StretchSpeedThreshold);
            Assert.Greater(fall.ScaleY, fall.ScaleX, "下落时纵向拉伸");
        }

        [Test]
        public void Motion_SpringsToBaseline_ThenFadesAndLifts()
        {
            DamageNumberMotion m = DamageNumberMotion.Launch(3);
            Assert.AreEqual(1.7f, m.Scale, 1e-3f, "起手 1.7 倍");

            while (m.Age < DamageNumberRules.FadeStart - 0.01f)
                m.Step(Dt);
            Assert.AreEqual(1f, m.Alpha, Eps, "淡出前全不透明");
            Assert.AreEqual(1f, m.Scale, 0.05f, "弹簧收敛到基线");
            Assert.AreEqual(0f, m.Lift, 1e-3f);

            while (m.Age < DamageNumberRules.FadeStart + DamageNumberRules.FadeSeconds - 0.01f)
                m.Step(Dt);
            Assert.Less(m.Alpha, 0.2f, "临近结束接近透明");
            Assert.Greater(m.Lift, 0.15f, "淡出期上飘");

            while (!m.Expired)
                m.Step(Dt);
            Assert.IsTrue(m.Expired, "1.05s 过期");
        }

        [Test]
        public void Art_RendersGradientOutlineAndShadow()
        {
            Color32[] px = DamageNumberArt.Render("12", 2, out int w, out int h);
            Assert.Greater(w, 10);
            Assert.Greater(h, 10);
            Assert.AreEqual(w * h, px.Length);

            int opaque = 0, darkOutline = 0, redFill = 0;
            foreach (Color32 c in px)
            {
                if (c.a == 0)
                    continue;
                opaque++;
                if ((c.r == 0x2A && c.g == 0x2A && c.b == 0x2A) || (c.r == 0x0D && c.g == 0x0A && c.b == 0x08))
                    darkOutline++;
                if (c.r > 0xB0 && c.g < 0x90 && c.b < 0x90)
                    redFill++;
            }

            Assert.Greater(opaque, 0, "必须有不透明像素");
            Assert.Greater(darkOutline, 0, "必须有深色描边/投影");
            Assert.Greater(redFill, 0, "必须有红色渐变填充");
        }
    }
}
