using System.Collections.Generic;
using PirateCrew.Rendering.Pixelart;
using PirateCrew.Rendering;
using MaterialProps = PirateCrew.Rendering.RenderGlobals.MaterialProps;
using UnityEditor;
using UnityEngine;

namespace PirateCrew.EditorTools
{
    /// <summary>
    /// 材质底座一次性换底工具：把仍以旧物体 shader 为本体的材质资产整体换到
    /// PostLineToonLit，配方按 <see cref="PixelartMaterialFactory"/> 的 Toon 规则
    /// （<see cref="PixelartMaterialFactory.ToonRecipeFor"/> / <see cref="PixelartMaterialFactory.ApplyToonRecipe"/>）
    /// 烘焙进资产——从此材质直接以 PostLineToonLit 画出，运行时不再需要任何换装步骤。
    ///
    /// 【旧参数留档】换 shader 前先把旧链参数记下、换完原样写回：它们不在新 shader 里，
    /// 会作为材质的附加属性（m_SavedProperties）留档，审计与回退都靠它；其中
    /// `_MainLightLevel` 还是识别"换底对象"的标志位（本工具的重跑判据）。
    /// 抖动沿用旧材质的强度（云体固定收到 <see cref="PixelartMaterialFactory.CloudBodyDitherStrength"/>，
    /// 旧强度为 0 的保持关）：换 shader 前单独记下，交给 <see cref="PixelartMaterialFactory.ToonRecipeFor"/>。
    /// 边缘光色换底后是现役属性：旧值非近黑才写回，近黑的旧留档值交给配方默认值。
    ///
    /// 【运行方式】菜单 PirateCrew/Rendering/材质底座换到 PostLineToonLit（编辑器手按）；
    /// 无头 -executeMethod PirateCrew.EditorTools.ToonMaterialRebaser.RebaseAll。
    /// </summary>
    public static class ToonMaterialRebaser
    {
        /// <summary>换 shader 后要原样留档的旧链浮点属性（新 shader 不声明，写回落附加属性）。</summary>
        static readonly string[] LegacyFloatProps =
        {
            "_DitherMode", "_DitherPatternSize", "_NormalEdgeLevel", "_NormalEdgeThreshold",
            "_AAScale", "_Smoothness", "_Metallic", "_OutlinePixels", "_Priority",
        };

        /// <summary>同上，贴图属性（旧链的抖动图案槽；贴图资产已随 CellShade 线删除，只留法线图留档）。</summary>
        static readonly string[] LegacyTextureProps = { "_BumpMap" };

        [MenuItem("PirateCrew/Rendering/材质底座换到 PostLineToonLit")]
        public static void RebaseAll()
        {
            // 与换装器 GetOrCreate 同款取用口（Resources 持有为主路径，不用 Shader.Find）。
            Shader toon = PixelartShaders.Load(RenderGlobals.ToonLitShaderName);
            if (toon == null)
            {
                Debug.LogError("[ToonMaterialRebaser] 找不到 shader " + RenderGlobals.ToonLitShaderName
                    + "（被剔除/编译失败？），未换任何材质。");
                return;
            }

            int converted = 0;
            int skipped = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Material"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (string.IsNullOrEmpty(path) || !path.StartsWith("Assets/"))
                {
                    skipped++;
                    continue;
                }

                Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (material == null || material.shader == toon)
                {
                    skipped++;
                    continue;
                }

                // 旧链换底对象的判据：带旧链留档属性 `_MainLightLevel`（以旧物体 shader 为本体的
                // 材质都写这一项；换底后 ToonLit 不声明它，重跑即跳过）。**不按旧 shader 名判**——
                // 那个 shader 资产已随 CellShade 线删除，名字引用会立刻过时。
                if (material.shader == null || !material.HasProperty("_MainLightLevel"))
                {
                    skipped++;
                    continue;
                }

                // ---- 换 shader 前记下旧值（换完旧属性就不再是"已声明属性"，不显式写回会丢）----
                // 档数缺省走装配默认（本库材质全部由 PixelartMaterialFactory 装配，实际都带该属性）。
                bool hasBaseColor = material.HasProperty(MaterialProps.BaseColor);
                Color baseColor = hasBaseColor ? material.GetColor(MaterialProps.BaseColor) : Color.white;
                bool hasLightLevel = material.HasProperty("_MainLightLevel");
                float lightLevel = hasLightLevel
                    ? material.GetFloat("_MainLightLevel")
                    : PixelartMaterialFactory.DefaultBandCount;

                // 抖动强度不在留档表里（换底后它是现役属性），换 shader 前单独记下。
                float legacyDither = material.HasProperty(MaterialProps.DitherStrength)
                    ? material.GetFloat(MaterialProps.DitherStrength)
                    : 0f;

                var legacyFloats = new List<(string name, float value)>();
                if (hasLightLevel)
                    legacyFloats.Add(("_MainLightLevel", lightLevel));
                foreach (string prop in LegacyFloatProps)
                    if (material.HasProperty(prop))
                        legacyFloats.Add((prop, material.GetFloat(prop)));

                var legacyColors = new List<(string name, Color value)>();
                if (hasBaseColor)
                    legacyColors.Add((MaterialProps.BaseColor, baseColor));

                var legacyTextures = new List<(string name, Texture value)>();
                foreach (string prop in LegacyTextureProps)
                    if (material.HasProperty(prop))
                        legacyTextures.Add((prop, material.GetTexture(prop)));

                // ---- 换底：shader 换到 PostLineToonLit，配方烘焙进资产 ----
                material.shader = toon;
                PixelartMaterialFactory.ApplyToonRecipe(material,
                    PixelartMaterialFactory.ToonRecipeFor(material.name, baseColor, lightLevel, legacyDither));

                // 旧值原样写回（_BaseColor 与配方同值，重写幂等；其余落附加属性留档）。材质名不改。
                foreach ((string name, float value) in legacyFloats)
                    material.SetFloat(name, value);
                foreach ((string name, Color value) in legacyColors)
                    material.SetColor(name, value);
                // 边缘光按登记表收口：只有特定物品开，其余一律关（旧链彩色边缘光会把
                // 单位/道具染出彩色内缘线）。旧值不留档。
                material.SetColor(MaterialProps.RimLightColor,
                    PixelartMaterialFactory.RimLightAllowedFor(material.name)
                        ? PixelartMaterialFactory.RimLightOn
                        : PixelartMaterialFactory.RimLightOff);
                foreach ((string name, Texture value) in legacyTextures)
                    material.SetTexture(name, value);

                EditorUtility.SetDirty(material);
                converted++;
            }

            AssetDatabase.SaveAssets();
            Debug.Log("[ToonMaterialRebaser] 材质底座换到 PostLineToonLit 完成：换 "
                + converted + " 个，跳过 " + skipped + " 个。");
        }
    }
}
