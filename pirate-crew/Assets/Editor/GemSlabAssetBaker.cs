// ============================================================================
// GemSlabAssetBaker.cs —— 宝石板（一整块倒角宝石）场景件的烘焙器。
//
// 数据来源：tools/blender/scene/crystal/gem_slab.py 出库的 GemSlab.fbx
//   （台面 + 3 圈冠部 + 腰围 + 3 圈亭部 + 固定宽度棱线 + 外轮廓壳）。
// 复用 CrystalIslandAssetBaker 的导入参数 / 换装 / 晶面平面提取 / 物体空间光源：
//   宝石体 → PixelCrystal（假折射 + 五档色带），棱线 → PixelGemSeam，外壳 → PixelGemOutline。
// ============================================================================

using System.Collections.Generic;
using PirateCrew.Rendering;
using PirateCrew.Rendering.Pixelart;
using UnityEditor;
using UnityEngine;

namespace PirateCrew.EditorTools
{
    public static class GemSlabAssetBaker
    {
        const string LogTag = "[GemSlabBaker]";
        const string ModelPath = "Assets/Art/Models/SceneKit/GemSlab.fbx";
        const string PrefabPath = "Assets/Art/Models/SceneKit/GemSlab.prefab";
        const string SeamPath = "Assets/Art/Materials/Crystal/GemSlab_Crystal_Seam.mat";

        [MenuItem("PirateCrew/烘焙/宝石板场景件")]
        public static void BuildAll()
        {
            AssetDatabase.Refresh();
            var problems = new List<string>();

            CrystalIslandAssetBaker.EnsureModelImporter(ModelPath, problems);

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

            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            if (model == null)
                problems.Add("缺 " + ModelPath + "（先跑 tools/blender/scene/crystal/gem_slab.py）。");

            bool prefabSaved = false;
            int swapped = 0;
            if (problems.Count == 0)
            {
                var root = (GameObject)PrefabUtility.InstantiatePrefab(model);
                root.name = "GemSlab";

                swapped = CrystalIslandAssetBaker.SwapMaterials(root, crystalShader, seamShader,
                    outlineShader, toonLit, null, null, null, problems);
                ApplySlabSeam(root, seamShader);
                ApplySlabLighting(root);

                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out prefabSaved);
                Object.DestroyImmediate(root);
                if (!prefabSaved)
                    problems.Add("prefab 保存失败：" + PrefabPath);
            }

            AssetDatabase.SaveAssets();
            Debug.Log(LogTag + " 烘焙完成：换装 renderer " + swapped + " 个；prefab → " + PrefabPath + "。");

            if (problems.Count > 0)
            {
                for (int i = 0; i < problems.Count; i++)
                    Debug.LogError(LogTag + " " + problems[i]);
                throw new System.InvalidOperationException(LogTag + " 带 " + problems.Count
                    + " 个问题收口（见上方报错），修完重跑。");
            }
        }

        /// <summary>
        /// 宝石板专用棱线：冷灰蓝，别让钻石板沿用紫红水晶棱线。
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
        static void ApplySlabLighting(GameObject root)
        {
            Vector4 key = new Vector4(-0.55f, 0.62f, 0.56f, 0f).normalized;
            Vector4 fill = new Vector4(0.55f, 0.35f, 0.60f, 0f).normalized;
            foreach (MeshRenderer renderer in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                foreach (Material mat in renderer.sharedMaterials)
                {
                    if (mat == null || mat.name != "GemSlab_Crystal_Diamond")
                        continue;
                    mat.SetVector("_ModelKey", key);
                    mat.SetVector("_ModelFill", fill);
                    mat.SetFloat("_SlabTableRX", 8.3f);
                    mat.SetFloat("_SlabTableRY", 5.3f);
                    mat.SetFloat("_SlabThickness", 2.0f);
                    mat.SetFloat("_SlabTopY", 1.0f);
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
