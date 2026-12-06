// ============================================================================
// GemSlabAssetBaker.cs —— 宝石平台场景件的烘焙器（中央 + 两块浮空侧台）。
//
// 数据来源：tools/blender/scene/crystal/gem_slab.py 出库的
//   GemSlab.fbx / GemSlabSideA.fbx / GemSlabSideB.fbx
//   （平顶台面 + 3 圈冠部 + 腰围 + 4 圈亭部；台面长宽不同，但每层外扩量固定，
//    切工不随长宽等比拉伸）。
// 复用 CrystalIslandAssetBaker 的导入参数 / 换装 / 晶面平面提取 / 物体空间光源：
//   宝石体 → PixelCrystal（大板台面/倒棱光照），棱线 → PixelGemSeam。
// ============================================================================

using System.Collections.Generic;
using CheckersBrawl.Rendering;
using CheckersBrawl.Rendering.Pixelart;
using UnityEditor;
using UnityEngine;

namespace CheckersBrawl.EditorTools
{
    public static class GemSlabAssetBaker
    {
        const string LogTag = "[GemSlabBaker]";
        const string ModelFolder = "Assets/Art/Models/SceneKit";
        const string SeamPath = "Assets/Art/Materials/Crystal/GemSlab_Crystal_Seam.mat";

        sealed class PlatformSpec
        {
            public string name;
            public float tableRx;
            public float tableRy;
        }

        static readonly PlatformSpec[] Platforms =
        {
            new PlatformSpec { name = "GemSlab", tableRx = 8.0f, tableRy = 5.0f },
            new PlatformSpec { name = "GemSlabSideA", tableRx = 4.0f, tableRy = 3.0f },
            new PlatformSpec { name = "GemSlabSideB", tableRx = 3.0f, tableRy = 2.0f },
        };

        [MenuItem("CheckersBrawl/烘焙/宝石板场景件")]
        public static void BuildAll()
        {
            AssetDatabase.Refresh();
            var problems = new List<string>();

            Shader crystalShader = PixelartShaders.Load(RenderGlobals.CrystalShaderName);
            Shader seamShader = PixelartShaders.Load(RenderGlobals.GemSeamShaderName);
            Shader outlineShader = PixelartShaders.Load(RenderGlobals.GemOutlineShaderName);
            Shader toonLit = PixelartShaders.Load(RenderGlobals.ToonLitShaderName);
            if (crystalShader == null)
                problems.Add("晶体 shader 摸不到：" + RenderGlobals.CrystalShaderName);
            if (seamShader == null)
                problems.Add("棱线 shader 摸不到：" + RenderGlobals.GemSeamShaderName);
            if (outlineShader == null)
                problems.Add("轮廓 shader 摸不到：" + RenderGlobals.GemOutlineShaderName);
            if (toonLit == null)
                problems.Add("物体 shader 摸不到：" + RenderGlobals.ToonLitShaderName);

            if (problems.Count == 0)
            {
                for (int i = 0; i < Platforms.Length; i++)
                    BuildOne(Platforms[i], crystalShader, seamShader, outlineShader, toonLit, problems);
            }

            AssetDatabase.SaveAssets();

            if (problems.Count > 0)
            {
                for (int i = 0; i < problems.Count; i++)
                    Debug.LogError(LogTag + " " + problems[i]);
                throw new System.InvalidOperationException(LogTag + " 带 " + problems.Count
                    + " 个问题收口（见上方报错），修完重跑。");
            }
        }

        static void BuildOne(PlatformSpec spec, Shader crystalShader, Shader seamShader,
            Shader outlineShader, Shader toonLit, List<string> problems)
        {
            string modelPath = ModelFolder + "/" + spec.name + ".fbx";
            string prefabPath = ModelFolder + "/" + spec.name + ".prefab";

            CrystalIslandAssetBaker.EnsureModelImporter(modelPath, problems);
            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            if (model == null)
            {
                problems.Add("缺 " + modelPath + "（先跑 tools/blender/scene/crystal/gem_slab.py）。");
                return;
            }

            var root = (GameObject)PrefabUtility.InstantiatePrefab(model);
            root.name = spec.name;
            int swapped = CrystalIslandAssetBaker.SwapMaterials(root, crystalShader, seamShader,
                outlineShader, toonLit, null, null, null, problems);
            ApplySlabSeam(root, seamShader);
            ApplySlabLighting(root, spec);

            bool prefabSaved = false;
            PrefabUtility.SaveAsPrefabAsset(root, prefabPath, out prefabSaved);
            Object.DestroyImmediate(root);
            if (!prefabSaved)
                problems.Add("prefab 保存失败：" + prefabPath);
            else
                Debug.Log(LogTag + " " + spec.name + "：换装 renderer " + swapped
                    + " 个；prefab → " + prefabPath + "。");
        }

        /// <summary>
        /// 宝石平台专用棱线：冷灰蓝，别让钻石板沿用紫红水晶棱线。
        /// 只换本 prefab 的槽位，其他水晶继续用共享的 Crystal_Seam。
        /// </summary>
        static void ApplySlabSeam(GameObject root, Shader seamShader)
        {
            if (seamShader == null)
                return;

            Material seam = AssetDatabase.LoadAssetAtPath<Material>(SeamPath);
            if (seam == null)
            {
                seam = new Material(seamShader) { name = "GemSlab_Crystal_Seam" };
                AssetDatabase.CreateAsset(seam, SeamPath);
            }
            seam.shader = seamShader;
            seam.SetColor("_Color", new Color(0.06f, 0.08f, 0.12f, 1f));
            EditorUtility.SetDirty(seam);

            foreach (MeshRenderer renderer in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                Material[] slots = renderer.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < slots.Length; i++)
                {
                    if (slots[i] != null && slots[i].name == "Crystal_Seam")
                    {
                        slots[i] = seam;
                        changed = true;
                    }
                }
                if (changed)
                    renderer.sharedMaterials = slots;
            }
        }

        /// <summary>
        /// 宝石板的主光/补光方向按场景相机重新定：相机在 (+x,+y,+z) 俯视，
        /// 主光从左上前方来、补光从右前下方来，倒角才会有一圈明确的明暗。
        /// 物体无旋转，物体空间方向即世界方向。
        /// </summary>
        static void ApplySlabLighting(GameObject root, PlatformSpec spec)
        {
            Vector4 key = new Vector4(-0.55f, 0.62f, 0.56f, 0f).normalized;
            Vector4 fill = new Vector4(0.55f, 0.35f, 0.60f, 0f).normalized;
            foreach (MeshRenderer renderer in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                foreach (Material mat in renderer.sharedMaterials)
                {
                    if (mat == null || !mat.name.Contains("Crystal_Diamond"))
                        continue;
                    mat.SetVector("_ModelKey", key);
                    mat.SetVector("_ModelFill", fill);
                    // 大板走专门的台面/倒棱光照；不开这个开关会退回整块内部折射，
                    // 台面被亭部暗色吃掉，看起来像一块黑玻璃。
                    mat.SetFloat("_SlabMode", 1f);
                    mat.SetFloat("_SlabTableRX", spec.tableRx + 0.3f);
                    mat.SetFloat("_SlabTableRY", spec.tableRy + 0.3f);
                    mat.SetFloat("_SlabThickness", 2.0f);
                    mat.SetFloat("_SlabTopY", 0f);
                    mat.SetFloat("_SlabBevel", 0f);
                    // 冷蓝钻石五档：暗部深蓝、亮部冰白，别再用中性灰。
                    mat.SetColor("_DeepColor", new Color(0.015f, 0.020f, 0.080f, 1f));
                    mat.SetColor("_MidColor", new Color(0.120f, 0.180f, 0.340f, 1f));
                    mat.SetColor("_BrightColor", new Color(0.420f, 0.550f, 0.780f, 1f));
                    mat.SetColor("_HotColor", new Color(0.720f, 0.820f, 0.940f, 1f));
                    mat.SetColor("_CreamColor", new Color(0.970f, 0.990f, 1.000f, 1f));
                    EditorUtility.SetDirty(mat);
                }
            }
        }
    }
}
