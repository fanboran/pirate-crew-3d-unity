// ============================================================================
// GemMapAssetBaker.cs —— 巨宝石金币岛（GemMap.fbx）的烘焙器。
//
// 内容来源：tools/blender/scene/crystal/gem_map.py
//   · 金币岛核心 + 静态金币壳（Kit_Brass，场景侧换成 Sloane 金币材质）
//   · 6 颗 10–15 m 巨宝石墙：祖母绿阶梯 / 圆明亮 / 椭圆 / 枕形 / 梨形 / 公主方，
//     每颗不同 Crystal_* 材质；不生成外轮廓壳。
// 复用 CrystalIslandAssetBaker 的导入参数、按材质名换装、逐宝石晶面平面烘焙。
// ============================================================================

using System.Collections.Generic;
using CheckersBrawl.Rendering;
using CheckersBrawl.Rendering.Pixelart;
using UnityEditor;
using UnityEngine;

namespace CheckersBrawl.EditorTools
{
    public static class GemMapAssetBaker
    {
        const string LogTag = "[GemMapBaker]";
        const string ModelPath = "Assets/Art/Models/SceneKit/GemMap.fbx";
        const string PrefabPath = "Assets/Art/Models/SceneKit/GemMap.prefab";

        [MenuItem("CheckersBrawl/烘焙/巨宝石金币岛场景件")]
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
                problems.Add("缺 " + ModelPath + "（先跑 tools/blender/scene/crystal/gem_map.py）。");

            bool prefabSaved = false;
            int swapped = 0;
            if (problems.Count == 0)
            {
                var root = (GameObject)PrefabUtility.InstantiatePrefab(model);
                root.name = "GemMap";
                swapped = CrystalIslandAssetBaker.SwapMaterials(root, crystalShader, seamShader,
                    outlineShader, toonLit, null, null, null, problems);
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
    }
}
