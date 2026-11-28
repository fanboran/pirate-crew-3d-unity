using System.Collections.Generic;
using NUnit.Framework;
using PirateCrew.Rendering.Pixelart;
using PirateCrew.Rendering;
using UnityEditor;
using UnityEngine;

namespace PirateCrew.Tests
{
    /// <summary>
    /// 材质底座换底（<c>ToonMaterialRebaser.RebaseAll</c>）的**资产级契约**：全库材质不再以
    /// 旧渲染线物体 shader 为本体；PostLineToonLit 材质带着烘焙好的配方（档数 / 抖动 /
    /// 影调乘色开关 / 影调暗面色）。用 <c>AssetDatabase.FindAssets</c> 遍历真实材质资产，
    /// 只有 Unity 里能跑——无头验证台按 fixture 名排除本类，由 Unity batchmode 收口。
    /// 识别"换底材质"的标志位是留档的旧档数属性 `_MainLightLevel` >= 1（换底时原样写回的
    /// 附加属性；运行时材质工厂派生的 PostLine 材质没有它，不进断言面）。
    /// </summary>
    public class ToonMaterialRebaseAssetTests
    {
        /// <summary>旧渲染线 shader 名（换底后全库材质都不许再用；此处以字面量冻结，防常量删除后失守）。</summary>
        static readonly string[] LegacyObjectShaderNames =
        {
            "PirateCrew/Pixelart/PixelartObject",
            "PirateCrew/Pixelart/PixelartTransparent",
            "PirateCrew/Pixelart/PixelartShading",
            "PirateCrew/Pixelart/PixelartOutline",
            "PirateCrew/Pixelart/PixelartRimLight",
        };

        [Test]
        public void NoMaterial_StillUsesLegacyPixelartObjectShader()
        {
            foreach (Material material in LoadAllMaterials())
            {
                string assetPath = AssetDatabase.GetAssetPath(material);
                string shaderName = material.shader != null ? material.shader.name : "";
                foreach (string legacy in LegacyObjectShaderNames)
                {
                    Assert.That(shaderName, Is.Not.EqualTo(legacy),
                        assetPath + " 仍是旧渲染线 shader \"" + legacy + "\"——材质底座还没换到 PostLineToonLit");
                }
            }
        }

        [Test]
        public void ToonLitMaterials_CarryBakedToonRecipe()
        {
            foreach (Material material in LoadAllMaterials())
            {
                if (material.shader == null || material.shader.name != RenderGlobals.ToonLitShaderName)
                    continue;
                // 只对"从旧链换底来的材质"验配方（换底材质必留档旧档数且 >= 1）。
                if (!material.HasProperty("_MainLightLevel") || material.GetFloat("_MainLightLevel") < 1f)
                    continue;

                string assetPath = AssetDatabase.GetAssetPath(material);

                // 档数 = 旧档数四舍五入后钳到 1..8（PixelartMaterialFactory.ToonRecipeFor 的换算）。
                float legacyLevel = material.GetFloat("_MainLightLevel");
                int expectedCuts = Mathf.Clamp(Mathf.RoundToInt(legacyLevel), 1, 8);
                Assert.That(material.GetFloat("_Cuts"), Is.EqualTo(expectedCuts),
                    assetPath + " 的色带档数应按旧档数换算烘焙");

                ToonTone tone = PixelartMaterialFactory.ToneFor(material.name);

                // 抖动沿用旧材质的强度（PixelartMaterialFactory.ToonRecipeFor 的规则）：云体固定收到云体值且必开；
                // 其余材质要么是全仓默认值且开，要么旧强度为 0（保持关）。旧强度本身不留档，所以只验这两种合法形态。
                float dither = material.GetFloat("_DitherStrength");
                float useDither = material.GetFloat("_UseDither");
                if (tone == ToonTone.CloudBody)
                {
                    Assert.That(dither, Is.EqualTo(PixelartMaterialFactory.CloudBodyDitherStrength).Within(0.0005f),
                        assetPath + " 的抖动强度应是云体值");
                    Assert.That(useDither, Is.EqualTo(1f), assetPath + " 的云体抖动应开");
                }
                else
                {
                    Assert.That(useDither > 0.5f, Is.EqualTo(dither > 0f),
                        assetPath + " 的抖动开关应与强度一致（强度 0 = 关）");
                    bool isDefault = Mathf.Abs(dither - PixelartMaterialFactory.DefaultDitherStrength) <= 0.0005f;
                    bool isOff = Mathf.Abs(dither) <= 0.0005f;
                    Assert.That(isDefault || isOff, Is.True,
                        assetPath + " 的抖动强度应是全仓默认或 0（关）");
                }

                // 影调乘色开关与按名判定一致（Plain 关，云体/海底自然物开）。
                Assert.That(material.GetFloat("_UseToneColors"),
                    Is.EqualTo(tone == ToonTone.Plain ? 0f : 1f),
                    assetPath + " 的影调乘色开关应与影调判定一致");

                // 影调暗面色按类别对表（亮面色不在此验，走目检出图）。
                if (tone == ToonTone.CloudBody)
                    AssertShadowColor(material, assetPath, 0.58f, 0.68f, 0.80f);
                if (tone == ToonTone.SeabedNatural)
                    AssertShadowColor(material, assetPath, 0.55f, 0.63f, 0.74f);
            }
        }

        static void AssertShadowColor(Material material, string assetPath, float r, float g, float b)
        {
            Color expected = new Color(r, g, b, 1f);
            Color actual = material.GetColor("_ShadowColor");
            Assert.That(actual.r, Is.EqualTo(expected.r).Within(0.01f), assetPath + " 阴影色 r");
            Assert.That(actual.g, Is.EqualTo(expected.g).Within(0.01f), assetPath + " 阴影色 g");
            Assert.That(actual.b, Is.EqualTo(expected.b).Within(0.01f), assetPath + " 阴影色 b");
        }

        static IEnumerable<Material> LoadAllMaterials()
        {
            foreach (string guid in AssetDatabase.FindAssets("t:Material"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (string.IsNullOrEmpty(path))
                    continue;
                Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (material != null)
                    yield return material;
            }
        }
    }
}
