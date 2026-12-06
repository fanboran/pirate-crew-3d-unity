using System.Collections.Generic;
using NUnit.Framework;
using CheckersBrawl.Rendering.Pixelart;
using CheckersBrawl.Rendering;
using UnityEditor;
using UnityEngine;

namespace CheckersBrawl.Tests
{
    /// <summary>
    /// 材质底座换底（一次性工具已完成退役）的**资产级契约**：全库材质不得以
    /// 旧渲染线物体 shader 为本体；换底到 PostLineToonLit 的材质必须带着烘焙好的配方
    /// （档数 / 抖动 / 影调乘色开关 / 影调暗面色）。用 <c>AssetDatabase.FindAssets</c>
    /// 遍历真实材质资产，只有 Unity 里能跑——无头验证台按 fixture 名排除本类，由 Unity batchmode 收口。
    ///
    /// 【候选面为什么是冻结路径表】旧版本拿留档属性 `_MainLightLevel` 当"换底材质"标志位；
    /// 该属性已按 C5 从 ToonLit 材质清掉，重烘后不会回来，不能再作判据。换底材质是固定的一批资产，
    /// 路径与烘焙档数一起冻结在 <see cref="RebasedMaterials"/>：资产被删/改名/重烘丢配方都会红。
    /// </summary>
    public class ToonMaterialRebaseAssetTests
    {
        /// <summary>旧渲染线 shader 名（换底后全库材质都不许再用；此处以字面量冻结，防常量删除后失守）。</summary>
        static readonly string[] LegacyObjectShaderNames =
        {
            "CheckersBrawl/Pixelart/PixelartObject",
            "CheckersBrawl/Pixelart/PixelartTransparent",
            "CheckersBrawl/Pixelart/PixelartShading",
            "CheckersBrawl/Pixelart/PixelartOutline",
            "CheckersBrawl/Pixelart/PixelartRimLight",
        };

        /// <summary>
        /// 影调乘色**有据的例外**：海报专用材质从 <c>Cloud_Bone</c>（SeabedNatural）复制，
        /// 刻意继承 <c>_UseToneColors=1</c> 与冷灰 / 暖白影调对，配深蓝底色出
        /// 「平色蓝宝石三档色带」（见 <c>PosterStudioSetup.PosterGemMaterial</c> 注释）。
        /// <c>ToneFor</c> 按材质名判 Plain 只是游戏内材质的默认配方，不适用于这张离屏素材；
        /// 改它会改变标题宝石段的观感，因此在这里显式登记为预期开启。
        /// </summary>
        static readonly HashSet<string> ToneColorOnByDesign = new HashSet<string>
        {
            "Assets/Art/Materials/Crystal/PosterTitleGem.mat",
        };

        /// <summary>
        /// 从旧渲染线换到底座的材质：资产路径 → 烘焙档数（换底时旧档数四舍五入后钳到 1..8）。
        /// 路径不随重烘变化，是识别"换底材质"的稳定依据；档数冻结在表内，配方漂移即红。
        /// </summary>
        static readonly (string AssetPath, int ExpectedCuts)[] RebasedMaterials =
        {
            ("Assets/Art/Materials/CloudSea/Cloud_Black.mat", 4),
            ("Assets/Art/Materials/CloudSea/Cloud_Blue.mat", 4),
            ("Assets/Art/Materials/CloudSea/Cloud_Bone.mat", 4),
            ("Assets/Art/Materials/CloudSea/Cloud_Bubble.mat", 4),
            ("Assets/Art/Materials/CloudSea/Cloud_Coral.mat", 4),
            ("Assets/Art/Materials/CloudSea/Cloud_Deep.mat", 4),
            ("Assets/Art/Materials/CloudSea/Cloud_Fin_Pale.mat", 4),
            ("Assets/Art/Materials/CloudSea/Cloud_Ink.mat", 4),
            ("Assets/Art/Materials/CloudSea/Cloud_Mist.mat", 4),
            ("Assets/Art/Materials/CloudSea/Cloud_Paper.mat", 4),
            ("Assets/Art/Materials/CloudSea/Cloud_Rope.mat", 4),
            ("Assets/Art/Materials/CloudSea/Cloud_Shade.mat", 4),
            ("Assets/Art/Materials/CloudSea/Cloud_Silver.mat", 4),
            ("Assets/Art/Materials/CloudSea/Cloud_Tang.mat", 4),
            ("Assets/Art/Materials/CloudSea/Cloud_Warm.mat", 4),
            ("Assets/Art/Materials/CloudSea/Cloud_White.mat", 4),
            ("Assets/Art/Materials/CloudSea/Cloud_WoodDark.mat", 4),
            ("Assets/Art/Materials/CloudSea/Cloud_Yellow.mat", 4),
            ("Assets/Art/Materials/Crew/CrewTeamCloth.mat", 4),
            ("Assets/Art/Materials/Crew/CrewWood.mat", 4),
            ("Assets/Art/Materials/Crystal/PosterTitleGem.mat", 4),
            ("Assets/Art/Materials/Lowpoly/Lowpoly_CloudPaleGold.mat", 4),
            ("Assets/Art/Materials/Lowpoly/Lowpoly_CloudWarmWhite.mat", 4),
            ("Assets/Pixelart/Materials/MechDemo_Crew_Blue.mat", 4),
            ("Assets/Pixelart/Materials/MechDemo_Crew_Red.mat", 4),
            ("Assets/Pixelart/Materials/PixelartAssetInspect_Ground.mat", 2),
            ("Assets/Pixelart/Materials/PixelartAssetInspect_Prop.mat", 3),
            ("Assets/Pixelart/Materials/PixelartCharCamDebug_Ground.mat", 2),
            ("Assets/Pixelart/Materials/PixelartCharCamDebug_Prop.mat", 3),
            ("Assets/Pixelart/Materials/PixelartCrewProbe_BodyRed.mat", 4),
            ("Assets/Pixelart/Materials/PixelartCrewProbe_Ground.mat", 1),
            ("Assets/Pixelart/Materials/PixelartCrewProbe_Head.mat", 4),
            ("Assets/Pixelart/Materials/PixelartCrew_Blue.mat", 3),
            ("Assets/Pixelart/Materials/PixelartCrew_Head.mat", 3),
            ("Assets/Pixelart/Materials/PixelartCrew_Red.mat", 3),
            ("Assets/Pixelart/Materials/PixelartGeoProbe_Blue.mat", 4),
            ("Assets/Pixelart/Materials/PixelartGeoProbe_BodyRed.mat", 4),
            ("Assets/Pixelart/Materials/PixelartGeoProbe_Ground.mat", 1),
            ("Assets/Pixelart/Materials/PixelartGeoProbe_Head.mat", 4),
            ("Assets/Pixelart/Materials/PixelartGeoProbe_Magenta.mat", 4),
            ("Assets/Pixelart/Materials/PixelartGeoProbe_Orange.mat", 4),
            ("Assets/Pixelart/Materials/PixelartGeoProbe_Red.mat", 4),
            ("Assets/Pixelart/Materials/PixelartGeoProbe_White.mat", 4),
            ("Assets/Pixelart/Materials/PixelartGeoProbe_Yellow.mat", 4),
            ("Assets/Pixelart/Materials/PixelartLevel_CloudPaleGold.mat", 3),
            ("Assets/Pixelart/Materials/PixelartLevel_CloudWarmWhite.mat", 3),
            ("Assets/Pixelart/Materials/PixelartLevel_Sea.mat", 2),
            ("Assets/Pixelart/Materials/PixelartPilot_Crate.mat", 3),
            ("Assets/Pixelart/Materials/PixelartPilot_Ground.mat", 2),
            ("Assets/Pixelart/Materials/PixelartPilot_Pillar.mat", 3),
            ("Assets/Pixelart/Materials/PixelartPilot_Rock.mat", 3),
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
        public void RebasedToonLitMaterials_CarryBakedToonRecipe()
        {
            Assert.That(RebasedMaterials.Length, Is.GreaterThan(0), "换底材质路径表为空");

            foreach ((string assetPath, int expectedCuts) in RebasedMaterials)
            {
                Material material = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
                Assert.That(material, Is.Not.Null, "换底材质资产缺失：" + assetPath);
                Assert.That(material.shader, Is.Not.Null, assetPath + " 没有 shader");
                Assert.That(material.shader.name, Is.EqualTo(RenderGlobals.ToonLitShaderName),
                    assetPath + " 应已换到底座 PostLineToonLit");

                // C5：死属性已从 ToonLit 材质清掉，重烘也不得再写回（本轮清理的回归门禁）。
                Assert.That(material.HasProperty("_MainLightLevel"), Is.False,
                    assetPath + " 仍带死属性 _MainLightLevel");
                Assert.That(material.HasProperty("_NormalEdgeLevel"), Is.False,
                    assetPath + " 仍带死属性 _NormalEdgeLevel");
                Assert.That(material.HasProperty("_NormalEdgeThreshold"), Is.False,
                    assetPath + " 仍带死属性 _NormalEdgeThreshold");

                // 档数 = 换底时旧档数四舍五入后钳到 1..8；数值冻结在上表。
                Assert.That(material.GetFloat("_Cuts"), Is.EqualTo(expectedCuts),
                    assetPath + " 的色带档数与换底冻结值不一致");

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

                // 影调乘色开关与按名判定一致（Plain 关，云体/海底自然物开）；
                // 海报专用例外见 ToneColorOnByDesign。
                bool expectToneColors = tone != ToonTone.Plain || ToneColorOnByDesign.Contains(assetPath);
                Assert.That(material.GetFloat("_UseToneColors"),
                    Is.EqualTo(expectToneColors ? 1f : 0f),
                    assetPath + " 的影调乘色开关应与影调判定/登记例外一致");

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
