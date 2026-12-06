using System.IO;
using CheckersBrawl.Battle;
using UnityEditor;
using UnityEngine;

namespace CheckersBrawl.EditorTools
{
    /// <summary>
    /// 把 Blender 导出的道具 FBX 组装成战斗弹体 Prefab：
    ///   Prop_StandardBomb.fbx → Projectile_StandardBomb.prefab（暗铁球身 + 奶油弹口 + 火头）
    ///   Prop_BigCoin.fbx      → Projectile_BigCoin.prefab（场景金币同款，GemIsland_Gold）
    ///
    /// 【层级】Root（无渲染/无碰撞，运行时由 BattleController 加 Rigidbody/BoxCollider/WeaponProjectile）
    ///   └ Visual（SpinningProjectileVisual，自转；统一 0.5× 可见缩放）
    ///       └ FBX 模型实例
    /// 这样物理根锁旋转时，模型仍能翻面/慢慢滚，且可见体量可独立调小、不牵动碰撞手感。
    ///
    /// 【入口】菜单 CheckersBrawl/构建/弹体预制体；无头
    ///   tools/headless/run.sh build CheckersBrawl.EditorTools.ProjectilePrefabBuilder.BuildAll
    /// </summary>
    public static class ProjectilePrefabBuilder
    {
        const string BombFbx = "Assets/Art/Models/SceneKit/Prop_StandardBomb.fbx";
        const string CoinFbx = "Assets/Art/Models/SceneKit/Prop_BigCoin.fbx";
        const string BombPrefab = "Assets/Prefabs/CheckersBrawl/Battle/Projectile_StandardBomb.prefab";
        const string CoinPrefab = "Assets/Prefabs/CheckersBrawl/Battle/Projectile_BigCoin.prefab";
        const string MechMaterialFolder = "Assets/Pixelart/Materials";
        const string GoldMaterialPath = "Assets/Art/Materials/Crystal/GemIsland_Gold.mat";

        [MenuItem("CheckersBrawl/构建/弹体预制体")]
        public static void BuildAll()
        {
            bool bomb = BuildOne(BombFbx, BombPrefab, coin: false, standUpright: false,
                visualScale: 0.5f, spinDegrees: 70f);
            bool coin = BuildOne(CoinFbx, CoinPrefab, coin: true, standUpright: true,
                visualScale: 0.5f, spinDegrees: 220f);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            if (bomb && coin)
                Debug.Log("[ProjectilePrefabBuilder] 弹体预制体完成："
                    + BombPrefab + " / " + CoinPrefab);
            else
                Debug.LogError("[ProjectilePrefabBuilder] 弹体预制体未全部生成（缺 FBX？先跑 Blender build_props.py）");
        }

        static bool BuildOne(string fbxPath, string prefabPath, bool coin,
            bool standUpright, float visualScale, float spinDegrees)
        {
            EnsureImporter(fbxPath);
            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            if (model == null)
            {
                Debug.LogError("[ProjectilePrefabBuilder] 找不到模型：" + fbxPath);
                return false;
            }

            string rootName = Path.GetFileNameWithoutExtension(prefabPath);
            var root = new GameObject(rootName);
            var visual = new GameObject("Visual");
            visual.transform.SetParent(root.transform, false);
            // 可见模型缩放不改碰撞体（根上的 BoxCollider 由运行时按 ProjectileProfile 加），
            // 这样美术体量可以独立调小而不牵动手感。
            visual.transform.localScale = Vector3.one * visualScale;

            var instance = (GameObject)PrefabUtility.InstantiatePrefab(model);
            instance.transform.SetParent(visual.transform, false);
            instance.transform.localPosition = Vector3.zero;
            // 不改 localScale：FBX 导入根的单位缩放由导入器决定，归一化会把它抹掉。
            // 金币要立起来看正面：在导入器的 Y-up 转换之上再补 90°X，让币面法线从竖直转到水平。
            if (standUpright)
                instance.transform.localRotation =
                    Quaternion.Euler(90f, 0f, 0f) * instance.transform.localRotation;

            // 物理由运行时根节点统一加；模型自带的碰撞/刚体一律清掉，避免双层。
            foreach (Collider collider in root.GetComponentsInChildren<Collider>(true))
                Object.DestroyImmediate(collider);
            foreach (Rigidbody body in root.GetComponentsInChildren<Rigidbody>(true))
                Object.DestroyImmediate(body);

            ApplyMaterials(root, coin);

            var spin = visual.AddComponent<SpinningProjectileVisual>();
            spin.Configure(spinDegrees, Vector3.up);

            bool success;
            PrefabUtility.SaveAsPrefabAsset(root, prefabPath, out success);
            Object.DestroyImmediate(root);

            if (success)
                Debug.Log("[ProjectilePrefabBuilder] 已生成 " + prefabPath);
            else
                Debug.LogError("[ProjectilePrefabBuilder] 保存失败 " + prefabPath);
            return success;
        }

        /// <summary>FBX 导入参数与 MechDemo 同一口径：1 单位 = 1 m，轴转换烘到变换。</summary>
        static void EnsureImporter(string fbxPath)
        {
            AssetDatabase.ImportAsset(fbxPath, ImportAssetOptions.ForceUpdate);
            var importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
            if (importer == null)
                return;

            importer.globalScale = 1f;
            importer.useFileScale = true;
            importer.useFileUnits = true;
            importer.bakeAxisConversion = true;
            importer.importAnimation = false;
            importer.importBlendShapes = false;
            importer.importCameras = false;
            importer.importLights = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            importer.SaveAndReimport();
        }

        static void ApplyMaterials(GameObject root, bool coin)
        {
            Material gold = coin
                ? AssetDatabase.LoadAssetAtPath<Material>(GoldMaterialPath)
                : null;

            foreach (MeshRenderer renderer in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                Material[] materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    if (coin)
                    {
                        if (gold != null)
                            materials[i] = gold;
                        continue;
                    }

                    Material mech = ResolveMechMaterial(materials[i]);
                    if (mech != null)
                        materials[i] = mech;
                }
                renderer.sharedMaterials = materials;
            }
        }

        static Material ResolveMechMaterial(Material source)
        {
            if (source == null)
                return null;

            string name = source.name.Replace(" (Instance)", string.Empty).Trim();
            if (!name.StartsWith("ME_"))
                return null;

            string path = MechMaterialFolder + "/MechDemo_" + name + ".mat";
            return AssetDatabase.LoadAssetAtPath<Material>(path);
        }
    }
}
