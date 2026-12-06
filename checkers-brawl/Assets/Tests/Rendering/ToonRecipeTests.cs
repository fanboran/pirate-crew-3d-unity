using NUnit.Framework;
using CheckersBrawl.Rendering.Pixelart;
using UnityEngine;

namespace CheckersBrawl.Tests
{
    /// <summary>
    /// Toon 换底配方的**纯函数面**断言（无 GameObject / 无 new Material / 无 AssetDatabase
    /// ——无头验证台 All 域真跑）：影调判名（云体 / 海底自然物 / 普通）、旧档数 → `_Cuts`
    /// 的四舍五入与钳制、抖动沿用旧强度（云体特例）。影调名单取自
    /// <see cref="CloudSeaPath.IsCloudBodyMaterial"/> 的 case 表实名字——字符串契约拼错即静默失效，
    /// 所以测试用真实认得的名字对表。
    /// </summary>
    public class ToonRecipeTests
    {
        // ------------------------------------------------------------------
        // PixelartMaterialFactory.ToneFor：按材质名定影调
        // ------------------------------------------------------------------

        [Test]
        public void ToneFor_CloudBodyNames_FromIsCloudBodyMaterialCaseTable()
        {
            // 云体名单（CloudSeaPath.IsCloudBodyMaterial 的 case 表：只这些开影调乘色 + 斑块）。
            Assert.That(PixelartMaterialFactory.ToneFor("Cloud_White"),
                Is.EqualTo(ToonTone.CloudBody), "主云体应判为云体");
            Assert.That(PixelartMaterialFactory.ToneFor("Cloud_Mist"),
                Is.EqualTo(ToonTone.CloudBody), "薄雾是云体");
            Assert.That(PixelartMaterialFactory.ToneFor("Cloud_Sea"),
                Is.EqualTo(ToonTone.CloudBody), "Cloud_Sea 在 case 表内，是云体而非海底物（名字带 Sea 但算云）");
            Assert.That(PixelartMaterialFactory.ToneFor("Cloud_SeaDeep"),
                Is.EqualTo(ToonTone.CloudBody), "深色云体也在 case 表内");
        }

        [Test]
        public void ToneFor_CloudPrefixButNotCloudBody_IsSeabedNatural()
        {
            // Cloud_ 前缀但不在云体 case 表：海底自然物（海草/岩石/鱼/蟹，材质工厂同族判定）。
            Assert.That(PixelartMaterialFactory.ToneFor("Cloud_Sea_Weed"),
                Is.EqualTo(ToonTone.SeabedNatural), "海草是海底自然物，不得染成云色");
            Assert.That(PixelartMaterialFactory.ToneFor("Cloud_FishSchool_A"),
                Is.EqualTo(ToonTone.SeabedNatural), "鱼群是海底自然物");
            Assert.That(PixelartMaterialFactory.ToneFor("Cloud_Crab_Red"),
                Is.EqualTo(ToonTone.SeabedNatural), "螃蟹是海底自然物");
        }

        [Test]
        public void ToneFor_OtherNames_ArePlain()
        {
            Assert.That(PixelartMaterialFactory.ToneFor("Mat_Hull"), Is.EqualTo(ToonTone.Plain));
            Assert.That(PixelartMaterialFactory.ToneFor("Ground_Sand"), Is.EqualTo(ToonTone.Plain));
            // "Cloud" 子串但无前缀下划线的名字不该碰巧命中海底分支。
            Assert.That(PixelartMaterialFactory.ToneFor("Cloud"), Is.EqualTo(ToonTone.Plain));
            Assert.That(PixelartMaterialFactory.ToneFor("Cloudberry_Wood"), Is.EqualTo(ToonTone.Plain));
            // 空名/null 安全（返回普通，不抛）。
            Assert.That(PixelartMaterialFactory.ToneFor(""), Is.EqualTo(ToonTone.Plain));
            Assert.That(PixelartMaterialFactory.ToneFor(null), Is.EqualTo(ToonTone.Plain));
        }

        // ------------------------------------------------------------------
        // PixelartMaterialFactory.ToonRecipeFor：档数换算 + 抖动
        // ------------------------------------------------------------------

        [Test]
        public void ToonRecipeFor_RoundsLegacyLightLevel_ThenClampsTo1to8()
        {
            // 四舍五入后钳到 1..8（材质工厂 ToonRecipeFor 的 _Cuts 同式）。
            Assert.That(PixelartMaterialFactory.ToonRecipeFor("Mat_Hull", Color.red, 3.4f, 0.21f).Cuts,
                Is.EqualTo(3), "3.4 四舍五入为 3");
            Assert.That(PixelartMaterialFactory.ToonRecipeFor("Mat_Hull", Color.red, 3.6f, 0.21f).Cuts,
                Is.EqualTo(4), "3.6 四舍五入为 4");
            Assert.That(PixelartMaterialFactory.ToonRecipeFor("Mat_Hull", Color.red, 0f, 0.21f).Cuts,
                Is.EqualTo(1), "0 钳到下界 1");
            Assert.That(PixelartMaterialFactory.ToonRecipeFor("Mat_Hull", Color.red, 9f, 0.21f).Cuts,
                Is.EqualTo(8), "9 钳到上界 8");
        }

        [Test]
        public void ToonRecipeFor_DitherFollowsLegacyStrength_ExceptCloudBody()
        {
            // 与运行时材质工厂（PixelartMaterialFactory.ToonRecipeFor）同一规则：抖动取旧材质的强度，
            // 云体是大面积白面、固定收到云体值。
            Assert.That(PixelartMaterialFactory.ToonRecipeFor("Mat_Hull", Color.white, 4f, 0.21f).DitherStrength,
                Is.EqualTo(0.21f), "普通材质沿用旧强度");
            Assert.That(PixelartMaterialFactory.ToonRecipeFor("Cloud_Sea_Weed", Color.white, 4f, 0.21f).DitherStrength,
                Is.EqualTo(0.21f), "海底自然物沿用旧强度");
            Assert.That(PixelartMaterialFactory.ToonRecipeFor("Cloud_White", Color.white, 4f, 0.21f).DitherStrength,
                Is.EqualTo(PixelartMaterialFactory.CloudBodyDitherStrength), "云体固定收到云体值");
            Assert.That(PixelartMaterialFactory.ToonRecipeFor("Mat_Hull", Color.white, 4f, 0f).DitherStrength,
                Is.EqualTo(0f), "旧强度为 0（关着）的原样带过去，不被打开");
        }

        [Test]
        public void DitherDefaults_AreStyleAnchors()
        {
            // 全仓抖动默认与云体特例是风格锚点：漂移即换底产物与存量材质不一致。
            Assert.That(PixelartMaterialFactory.DefaultDitherStrength, Is.EqualTo(0.21f));
            Assert.That(PixelartMaterialFactory.CloudBodyDitherStrength, Is.EqualTo(0.08f));
        }

        [Test]
        public void ToonRecipeFor_KeepsBaseColor_AndCarriesTone()
        {
            var albedo = new Color(0.2f, 0.4f, 0.6f, 1f);
            ToonRecipe plain = PixelartMaterialFactory.ToonRecipeFor("Mat_Hull", albedo, 4f, 0.21f);
            Assert.That(plain.BaseColor, Is.EqualTo(albedo), "底色原样带入");
            Assert.That(plain.Tone, Is.EqualTo(ToonTone.Plain));

            ToonRecipe cloud = PixelartMaterialFactory.ToonRecipeFor("Cloud_Warm", albedo, 4f, 0.21f);
            Assert.That(cloud.BaseColor, Is.EqualTo(albedo));
            Assert.That(cloud.Tone, Is.EqualTo(ToonTone.CloudBody));
        }
    }
}
