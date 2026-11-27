using System.Collections.Generic;
using PirateCrew.Rendering.Pixelart;
using PirateCrew.Rendering;
using MaterialProps = PirateCrew.Rendering.RenderGlobals.MaterialProps;
using UnityEditor;
using UnityEngine;

namespace PirateCrew.EditorTools
{
    /// <summary>
    /// PostLineToonLit 材质默认值同步工具：把扩展着色/描边族属性在存量材质上补到目标值。
    ///
    /// 【为什么要同步】<see cref="RenderGlobals.ToonLitShaderName"/> 扩了材质属性
    /// （_RimLightColor / _OutlinePriority / _NoOutline / _CreaseMode 等），shader 默认值只对
    /// **新建**材质生效；换底期（<see cref="ToonMaterialRebaser"/>）落成的存量材质不带这些值，
    /// 序列化成什么画什么。本工具按规则把存量材质补齐，菜单手按或 <c>SetCreaseMode</c> 单独调。
    ///
    /// 【规则】边缘光：所有材质默认开（<see cref="PixelartMaterialFactory.DefaultRimLight"/>）——
    /// 只救"几乎全黑"（RGB 三分量都 &lt; 0.05）的旧链留档值，有人调过的颜色不动；
    /// _OutlinePriority 按材质角色分档（<see cref="PixelartMaterialFactory.OutlinePriorityFor"/>：
    /// 地面让位 / 普通 / 细小物体；旧链留档的 _Priority = 0 即剪影贴片归细小物体档）；
    /// _NoOutline 按材质角色（<see cref="PixelartMaterialFactory.NoOutlineFor"/>）。
    /// _CreaseMode 不在 <see cref="ApplyAll"/> 里动，由 <see cref="SetCreaseMode"/> 单独设。
    ///
    /// 【运行方式】菜单 PirateCrew/Rendering/同步 PostLineToonLit 材质默认值（编辑器手按）；
    /// <see cref="SetCreaseMode"/> 供其它编辑器代码/无头脚本按值调用。
    /// </summary>
    public static class ToonMaterialDefaultsSync
    {
        [MenuItem("PirateCrew/Rendering/同步 PostLineToonLit 材质默认值")]
        public static void ApplyAll()
        {
            // 与换装器 GetOrCreate 同款取用口（Resources 持有为主路径，不用 Shader.Find）。
            Shader toon = PixelartShaders.Load(RenderGlobals.ToonLitShaderName);
            if (toon == null)
            {
                Debug.LogError("[ToonMaterialDefaultsSync] 找不到 shader " + RenderGlobals.ToonLitShaderName
                    + "（被剔除/编译失败？），未同步任何材质。");
                return;
            }

            int changed = 0;
            foreach (Material material in ToonLitMaterials())
            {
                bool dirty = false;

                // 边缘光：默认全关，只有登记在 PixelartMaterialFactory.RimLightAllowedFor 的
                // 特定物品开（白 × 0.5）。本工具按登记表重写，手工调的值不保留。
                Color rim = PixelartMaterialFactory.RimLightAllowedFor(material.name)
                    ? PixelartMaterialFactory.RimLightOn
                    : PixelartMaterialFactory.RimLightOff;
                if (material.GetColor(MaterialProps.RimLightColor) != rim)
                {
                    material.SetColor(MaterialProps.RimLightColor, rim);
                    dirty = true;
                }

                // 像素块归属优先级：按材质角色分档；旧链留档的 _Priority 取不到 = 0，
                // 对没留档的材质等同"剪影贴片"档——所以只认显式写下的 0。
                bool legacyCutout = material.HasProperty("_Priority") && material.GetFloat("_Priority") < 0.5f;
                float outlinePriority = PixelartMaterialFactory.OutlinePriorityFor(material.name, legacyCutout);
                if (!Mathf.Approximately(material.GetFloat(MaterialProps.OutlinePriority), outlinePriority))
                {
                    material.SetFloat(MaterialProps.OutlinePriority, outlinePriority);
                    dirty = true;
                }

                // 不描边：按材质角色（眼睛这类嵌在别的部件里的小点）。
                float noOutline = PixelartMaterialFactory.NoOutlineFor(material.name) ? 1f : 0f;
                if (!Mathf.Approximately(material.GetFloat(MaterialProps.NoOutline), noOutline))
                {
                    material.SetFloat(MaterialProps.NoOutline, noOutline);
                    dirty = true;
                }

                // 光滑度 / 金属度：两项都还是 0（= 从没设过）的按材质角色给默认；有人设过的不动。
                if (material.GetFloat(MaterialProps.Smoothness) <= 0f && material.GetFloat(MaterialProps.Metallic) <= 0f)
                {
                    PixelartMaterialFactory.PhysicalDefaultsFor(material.name, out float smoothness, out float metallic);
                    if (smoothness > 0f || metallic > 0f)
                    {
                        material.SetFloat(MaterialProps.Smoothness, smoothness);
                        material.SetFloat(MaterialProps.Metallic, metallic);
                        dirty = true;
                    }
                }

                if (dirty)
                {
                    EditorUtility.SetDirty(material);
                    changed++;
                }
            }

            AssetDatabase.SaveAssets();
            Debug.Log("[ToonMaterialDefaultsSync] PostLineToonLit 材质默认值同步完成：改 "
                + changed + " 个材质。");
        }

        /// <summary>棱线按底色明暗自动分（无参，供菜单与无头 -executeMethod）：亮色材质提亮、暗色材质压暗。</summary>
        [MenuItem("PirateCrew/Rendering/棱线：按材质明暗自动")]
        public static void SetCreaseModeAuto() => SetCreaseMode(3f);

        /// <summary>棱线全部关（无参，供菜单与无头 -executeMethod）。</summary>
        [MenuItem("PirateCrew/Rendering/棱线：全部关")]
        public static void SetCreaseModeOff() => SetCreaseMode(0f);

        /// <summary>棱线全部压暗内线（无参，供菜单与无头 -executeMethod）。</summary>
        [MenuItem("PirateCrew/Rendering/棱线：全部压暗")]
        public static void SetCreaseModeDarken() => SetCreaseMode(1f);

        /// <summary>棱线全部提亮（无参，供菜单与无头 -executeMethod）。</summary>
        [MenuItem("PirateCrew/Rendering/棱线：全部提亮")]
        public static void SetCreaseModeBrighten() => SetCreaseMode(2f);

        /// <summary>
        /// 把同类材质的棱线模式统一设成 <paramref name="mode"/>（0 关 / 1 压暗 / 2 提亮 /
        /// 3 按底色明暗自动——由 OutlineIdRegistry 在发号时落成实档）。
        /// </summary>
        public static void SetCreaseMode(float mode)
        {
            Shader toon = PixelartShaders.Load(RenderGlobals.ToonLitShaderName);
            if (toon == null)
            {
                Debug.LogError("[ToonMaterialDefaultsSync] 找不到 shader " + RenderGlobals.ToonLitShaderName
                    + "（被剔除/编译失败？），未设任何材质。");
                return;
            }

            int changed = 0;
            foreach (Material material in ToonLitMaterials())
            {
                if (Mathf.Approximately(material.GetFloat(MaterialProps.CreaseMode), mode))
                    continue;
                material.SetFloat(MaterialProps.CreaseMode, mode);
                EditorUtility.SetDirty(material);
                changed++;
            }

            AssetDatabase.SaveAssets();
            Debug.Log("[ToonMaterialDefaultsSync] _CreaseMode → " + mode + "：改 "
                + changed + " 个材质。");
        }

        /// <summary>枚举所有 shader 为 PostLineToonLit 的材质（Assets/ 下；排除包内资产）。</summary>
        static IEnumerable<Material> ToonLitMaterials()
        {
            foreach (string guid in AssetDatabase.FindAssets("t:Material"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (string.IsNullOrEmpty(path) || !path.StartsWith("Assets/"))
                    continue;

                Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (material != null && material.shader != null
                    && material.shader.name == RenderGlobals.ToonLitShaderName)
                    yield return material;
            }
        }
    }
}
