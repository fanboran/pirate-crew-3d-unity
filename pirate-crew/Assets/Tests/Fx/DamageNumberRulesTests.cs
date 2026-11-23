using NUnit.Framework;
using UnityEngine;
using PirateCrew.Fx;

namespace PirateCrew.Fx.Tests
{
    /// <summary>
    /// 伤害跳字规则核测试（无头可跑）：三阶段曲线、受力方向、伤害→字号、确定性与边界。
    /// </summary>
    [TestFixture]
    public class DamageNumberRulesTests
    {
        private const float Eps = 1e-4f;

        [Test]
        public void Preset_CurvesAreSorted_AndLifetimeIsLastEnd()
        {
            foreach (DamageNumberKind kind in new[] { DamageNumberKind.Normal, DamageNumberKind.Crit })
            {
                DamageNumberPreset p = DamageNumberRules.Preset(kind);
                Assert.Greater(p.Lifetime, 0f, kind + " 生命周期必须为正");
                Assert.Greater(p.Scale.EndTime, 0f, kind + " 大小曲线必须有结束帧");
                Assert.AreEqual(
                    Mathf.Max(Mathf.Max(p.Scale.EndTime, p.Rise.EndTime),
                              Mathf.Max(p.Drift.EndTime, p.Alpha.EndTime)),
                    p.Lifetime, Eps, kind + " Lifetime 取四条曲线最晚结束");
            }
        }

        [Test]
        public void Scale_StartsLarge_AndSettlesToBaseline()
        {
            DamageNumberPreset p = DamageNumberRules.Preset(DamageNumberKind.Normal);
            // 命中段：起手 >1，收缩到 1（之后保持）。
            Assert.Greater(DamageNumberRules.ScaleAt(p, 0f), 1.5f, "命中段起手必须放大");
            Assert.AreEqual(1f, DamageNumberRules.ScaleAt(p, 0.17f), 1e-3f, "命中段结束回到基线");
            Assert.AreEqual(1f, DamageNumberRules.ScaleAt(p, 10f), Eps, "末帧外推保持基线");
        }

        [Test]
        public void Alpha_StaysOpaqueThenFadesToZero()
        {
            DamageNumberPreset p = DamageNumberRules.Preset(DamageNumberKind.Normal);
            Assert.AreEqual(1f, DamageNumberRules.AlphaAt(p, 0f), Eps);
            Assert.AreEqual(1f, DamageNumberRules.AlphaAt(p, 0.3f), Eps, "淡出前保持全不透明");
            Assert.AreEqual(0f, DamageNumberRules.AlphaAt(p, p.Lifetime), Eps, "生命周期末必须归零");
        }

        [Test]
        public void Offset_RisesOverTime_AndFollowsDirection()
        {
            DamageNumberPreset p = DamageNumberRules.Preset(DamageNumberKind.Normal);
            Vector3 dir = new Vector3(1f, 0f, 0f);

            Vector3 early = DamageNumberRules.OffsetAt(p, 0f, dir, Vector2.zero);
            Vector3 late = DamageNumberRules.OffsetAt(p, 0.5f, dir, Vector2.zero);

            Assert.Greater(late.y, early.y, "垂直必须上浮");
            Assert.Greater(late.x, early.x, "水平必须沿受力方向推开");
            Assert.AreEqual(0f, late.z, Eps, "纯 X 方向的受力不应产生 Z 位移");
        }

        [Test]
        public void DriftDirection_UsesPlanarHitVector_AndIsUnitLength()
        {
            Vector3 dir = DamageNumberRules.DriftDirection(new Vector3(3f, 9f, -4f), seed: 7);
            Assert.AreEqual(0f, dir.y, Eps, "方向只在水平面");
            Assert.AreEqual(1f, dir.magnitude, 1e-3f, "方向必须归一化");
            Assert.Greater(dir.x, 0f);
            Assert.Less(dir.z, 0f);
        }

        [Test]
        public void DriftDirection_NoHitVector_IsDeterministicPerSeed()
        {
            Vector3 a = DamageNumberRules.DriftDirection(Vector3.zero, seed: 42);
            Vector3 b = DamageNumberRules.DriftDirection(Vector3.zero, seed: 42);
            Vector3 c = DamageNumberRules.DriftDirection(Vector3.zero, seed: 43);

            Assert.AreEqual(1f, a.magnitude, 1e-3f);
            Assert.AreEqual(a.x, b.x, Eps, "同种子必须同方向（回归可复现）");
            Assert.AreEqual(a.z, b.z, Eps);
            Assert.That(Mathf.Abs(a.x - c.x) + Mathf.Abs(a.z - c.z), Is.GreaterThan(1e-3f),
                "不同种子应给出不同方向");
        }

        [Test]
        public void DamageSize_IsMonotonicAndClamped()
        {
            DamageNumberPreset p = DamageNumberRules.Preset(DamageNumberKind.Normal);
            Assert.AreEqual(1f, DamageNumberRules.DamageSize(0f, p), Eps);
            Assert.Greater(DamageNumberRules.DamageSize(50f, p), 1f);
            Assert.LessOrEqual(DamageNumberRules.DamageSize(100f, p), 1f + p.DamageSizeBonus + Eps);
            Assert.AreEqual(
                DamageNumberRules.DamageSize(100f, p),
                DamageNumberRules.DamageSize(1000f, p), Eps, "超过参考值后饱和");
        }

        [Test]
        public void Label_RoundsToInteger_AndNeverZero()
        {
            Assert.AreEqual("12", DamageNumberRules.Label(12.4f));
            Assert.AreEqual("13", DamageNumberRules.Label(12.6f));
            Assert.AreEqual("1", DamageNumberRules.Label(0.4f), "净伤害不足 1 也不显示 0");
            Assert.AreEqual("100", DamageNumberRules.Label(100f));
        }

        [Test]
        public void Jitter_IsDeterministic_AndBounded()
        {
            Vector2 j1 = DamageNumberRules.Jitter(123);
            Vector2 j2 = DamageNumberRules.Jitter(123);
            Assert.AreEqual(j1.x, j2.x, Eps);
            Assert.AreEqual(j1.y, j2.y, Eps);
            Assert.LessOrEqual(Mathf.Abs(j1.x), 0.12f + Eps);
            Assert.LessOrEqual(Mathf.Abs(j1.y), 0.08f + Eps);
        }

        [Test]
        public void IsExpired_FlipsExactlyAtLifetime()
        {
            DamageNumberPreset p = DamageNumberRules.Preset(DamageNumberKind.Crit);
            Assert.IsFalse(DamageNumberRules.IsExpired(p, p.Lifetime - 0.01f));
            Assert.IsTrue(DamageNumberRules.IsExpired(p, p.Lifetime));
        }
    }
}
