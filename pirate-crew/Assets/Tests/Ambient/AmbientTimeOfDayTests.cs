using NUnit.Framework;
using PirateCrew.UI;
using UnityEngine;

namespace PirateCrew.Ambient.Tests
{
    /// <summary>
    /// 昼夜/天气档位的纯 C# 用例。
    ///
    /// 【本文件锁什么】只锁 <see cref="AmbientTimeOfDayCatalog"/> 自己的档位值（颜色 / 强度 /
    /// 雾距 / 环境光），以及档位之间的单调关系。这些值是**主动切档**时才应用的预设，
    /// <c>applyPresetOnStart</c> 在 Battle 预制体上是关的——战斗关的默认主光是
    /// <see cref="PirateCrew.Rendering.SceneSunProfile"/> 的工厂值（白光 / 1.1 / 无影），
    /// 不是正午档的暖光 / 1.55。工厂与预制体的逐字段契约由
    /// <c>Tests/Battle/SceneSunContractTests</c> 锁，两边不要互相引用期望值。
    /// </summary>
    [TestFixture]
    public class AmbientTimeOfDayTests
    {
        [Test]
        public void Default_IsNoon()
        {
            Assert.AreEqual(AmbientTimeOfDay.Noon, AmbientTimeOfDayCatalog.Default);
            Assert.AreEqual(AmbientTimeOfDay.Noon, AmbientTimeOfDayCatalog.FromInt(0));
        }

        [Test]
        public void Noon_LocksCatalogValues()
        {
            AmbientLightingPreset noon = AmbientTimeOfDayCatalog.For(AmbientTimeOfDay.Noon);

            // 目录自身的正午档值：主光 1.55 / Euler(48,140,0)，雾 #B0D4F1 · 150→1200，
            // 环境光强度 0.85（出处：docs/技术/渲染/调研/阳光感打光.md §4 调法 2 / 场景设计 §6.5）。
            // 【与战斗默认光分开】这些值只在主动切档（或显式打开 applyPresetOnStart）时写进主光；
            // 战斗关的工厂默认值是 SceneSunProfile 的白光 / 1.1 / Euler(58,140,0)，两者不是同一组。
            Assert.AreEqual(1.55f, noon.SunIntensity, 1e-4f);
            Assert.AreEqual(48f, noon.SunEuler.x, 1e-4f);
            Assert.AreEqual(140f, noon.SunEuler.y, 1e-4f);
            Assert.AreEqual(150f, noon.FogStart, 1e-4f);
            Assert.AreEqual(1200f, noon.FogEnd, 1e-4f);
            Assert.AreEqual(0.85f, noon.AmbientIntensity, 1e-4f);

            Color sun = AmbientTimeOfDayCatalog.Hex("#FFF4E0");
            Assert.AreEqual(sun.r, noon.SunColor.r, 1e-4f);
            Assert.AreEqual(sun.g, noon.SunColor.g, 1e-4f);
            Assert.AreEqual(sun.b, noon.SunColor.b, 1e-4f);

            Color fog = AmbientTimeOfDayCatalog.Hex("#B0D4F1");
            Assert.AreEqual(fog.r, noon.FogColor.r, 1e-4f);
            Assert.AreEqual(fog.g, noon.FogColor.g, 1e-4f);
            Assert.AreEqual(fog.b, noon.FogColor.b, 1e-4f);
        }

        [Test]
        public void Presets_SunIntensityIsStrictlyMonotonicDecreasing()
        {
            float noon = AmbientTimeOfDayCatalog.For(AmbientTimeOfDay.Noon).SunIntensity;
            float dusk = AmbientTimeOfDayCatalog.For(AmbientTimeOfDay.Dusk).SunIntensity;
            float overcast = AmbientTimeOfDayCatalog.For(AmbientTimeOfDay.Overcast).SunIntensity;

            Assert.Greater(noon, dusk, "正午必须比黄昏亮");
            Assert.Greater(dusk, overcast, "黄昏必须比阴云亮");
        }

        [Test]
        public void Presets_FogEndAndAmbientAreMonotonicDecreasing()
        {
            AmbientLightingPreset noon = AmbientTimeOfDayCatalog.For(AmbientTimeOfDay.Noon);
            AmbientLightingPreset dusk = AmbientTimeOfDayCatalog.For(AmbientTimeOfDay.Dusk);
            AmbientLightingPreset overcast = AmbientTimeOfDayCatalog.For(AmbientTimeOfDay.Overcast);

            Assert.Greater(noon.FogEnd, dusk.FogEnd);
            Assert.Greater(dusk.FogEnd, overcast.FogEnd);
            Assert.Greater(noon.FogStart, dusk.FogStart);
            Assert.Greater(dusk.FogStart, overcast.FogStart);

            Assert.Greater(noon.AmbientIntensity, dusk.AmbientIntensity);
            Assert.Greater(dusk.AmbientIntensity, overcast.AmbientIntensity);
        }

        [Test]
        public void Presets_FogDistances_PinVisibleSeaBudgetProposal()
        {
            // 黄昏/阴云雾距同为契约表【提案/待定】（docs/项目/审计/归档/视觉审计报告.md §三「可见海域预算」）：
            // 黄昏 130→1000、阴云 110→800，维持"正午>黄昏>阴云"的距离单调性（阴云能见度最差）。
            // 实拍验收后随契约表一起转正；改这里必须同步目录与契约表。
            Assert.AreEqual(130f, AmbientTimeOfDayCatalog.For(AmbientTimeOfDay.Dusk).FogStart, 1e-4f);
            Assert.AreEqual(1000f, AmbientTimeOfDayCatalog.For(AmbientTimeOfDay.Dusk).FogEnd, 1e-4f);
            Assert.AreEqual(110f, AmbientTimeOfDayCatalog.For(AmbientTimeOfDay.Overcast).FogStart, 1e-4f);
            Assert.AreEqual(800f, AmbientTimeOfDayCatalog.For(AmbientTimeOfDay.Overcast).FogEnd, 1e-4f);
        }

        [Test]
        public void Presets_SunElevation_DuskIsLowerThanNoon()
        {
            // 美术风格指南 §4.6「黄昏暖调」：太阳更低、更长阴影。
            float noon = AmbientTimeOfDayCatalog.For(AmbientTimeOfDay.Noon).SunEuler.x;
            float dusk = AmbientTimeOfDayCatalog.For(AmbientTimeOfDay.Dusk).SunEuler.x;

            Assert.Less(dusk, noon, "黄昏太阳高度必须低于正午");
            Assert.That(dusk, Is.InRange(15f, 35f), "黄昏俯仰角应在低斜射区间（提案 24°）");
        }

        [Test]
        public void Presets_AllColorsParseAndAreNotFallbackMagenta()
        {
            for (int i = 0; i < AmbientTimeOfDayCatalog.Count; i++)
            {
                AmbientLightingPreset preset = AmbientTimeOfDayCatalog.For(AmbientTimeOfDayCatalog.FromInt(i));

                Assert.AreNotEqual(Color.magenta, preset.SunColor, "档 " + i + " 主光色解析失败");
                Assert.AreNotEqual(Color.magenta, preset.FogColor, "档 " + i + " 雾色解析失败");
                Assert.AreNotEqual(Color.magenta, preset.AmbientColor, "档 " + i + " 环境光色解析失败");
                Assert.AreNotEqual(Color.magenta, preset.SkyTint, "档 " + i + " 天空 tint 解析失败");
                Assert.AreEqual(1f, preset.SunColor.a, 1e-4f);
            }
        }

        [Test]
        public void Next_CyclesThroughAllTiers()
        {
            AmbientTimeOfDay t = AmbientTimeOfDay.Noon;

            t = AmbientTimeOfDayCatalog.Next(t);
            Assert.AreEqual(AmbientTimeOfDay.Dusk, t);
            t = AmbientTimeOfDayCatalog.Next(t);
            Assert.AreEqual(AmbientTimeOfDay.Overcast, t);
            t = AmbientTimeOfDayCatalog.Next(t);
            Assert.AreEqual(AmbientTimeOfDay.Noon, t, "三轮后回到正午");
        }

        [Test]
        public void FromInt_ClampsOutOfRangeToDefault()
        {
            Assert.AreEqual(AmbientTimeOfDay.Noon, AmbientTimeOfDayCatalog.FromInt(-1));
            Assert.AreEqual(AmbientTimeOfDay.Noon, AmbientTimeOfDayCatalog.FromInt(99));
            Assert.AreEqual(AmbientTimeOfDay.Overcast, AmbientTimeOfDayCatalog.FromInt(2));
        }

        [Test]
        public void DisplayName_IsChinese()
        {
            // 判据：逐档非空 + 无不允许英文（文案字面不锁，方法名 IsChinese 与该判据自洽）；
            // 循环遍历全部档位，新增档自动纳入。
            for (int i = 0; i < AmbientTimeOfDayCatalog.Count; i++)
            {
                string display = AmbientTimeOfDayCatalog.DisplayName(AmbientTimeOfDayCatalog.FromInt(i));
                Assert.IsFalse(string.IsNullOrEmpty(display), "档 " + i + " 显示名为空");
                Assert.IsFalse(UiTextRules.ContainsDisallowedEnglish(display),
                    "档 " + i + " 显示名混入英文：" + display);
            }
        }

        [Test]
        public void Hex_ParsesSixAndEightDigits()
        {
            Assert.IsTrue(AmbientTimeOfDayCatalog.TryParseHex("#FF3A29", out Color red));
            Assert.AreEqual(1f, red.r, 1e-4f);
            Assert.AreEqual(0x3A / 255f, red.g, 1e-3f);
            Assert.AreEqual(1f, red.a, 1e-4f);

            Assert.IsTrue(AmbientTimeOfDayCatalog.TryParseHex("3366FF80", out Color blue));
            Assert.AreEqual(0x80 / 255f, blue.a, 1e-3f);

            Assert.IsFalse(AmbientTimeOfDayCatalog.TryParseHex("nope", out _));
            Assert.IsFalse(AmbientTimeOfDayCatalog.TryParseHex(null, out _));
            Assert.IsFalse(AmbientTimeOfDayCatalog.TryParseHex("#12345", out _));
        }
    }
}
