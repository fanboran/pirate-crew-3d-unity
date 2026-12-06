using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Levels;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace CheckersBrawl.EditorTools
{
    /// <summary>
    /// 弹体实机预览用的**临时场景**：复制一份 Battle 场景，在本关场地中心上空摆
    /// 标准炸弹与大金币，供 <c>tools/scene-review/capture.sh</c> 走真实 PostLine 管线抓图。
    ///
    /// 为什么不直接改 Battle：弹体特写只是验收道具，不该进正式场景；复制场景后抓完即删，
    /// 不碰入库的 Battle.unity。抓图命令：
    /// <code>
    /// bash tools/scene-review/capture.sh projectiles \
    ///   PC3D_CAPTURE_SCENE=Assets/Scenes/Game/BattleProjectileShowcase.unity \
    ///   PC3D_CAPTURE_CENTER=1 PC3D_CAPTURE_FOCUS_Y=12 PC3D_CAPTURE_ZOOM=4
    /// </code>
    /// </summary>
    public static class ProjectileShowcaseSetup
    {
        public const string SourceScene = "Assets/Scenes/Game/Battle.unity";
        public const string ShowcaseScene = "Assets/Scenes/Game/BattleProjectileShowcase.unity";
        const string BombPrefab = "Assets/Prefabs/CheckersBrawl/Battle/Projectile_StandardBomb.prefab";
        const string CoinPrefab = "Assets/Prefabs/CheckersBrawl/Battle/Projectile_BigCoin.prefab";

        /// <summary>弹体悬浮高度（米）：场地中心正上方 12 m，避开地形/水池遮挡，背景是天空。</summary>
        const float HoverY = 12f;

        [MenuItem("CheckersBrawl/构建/弹体实机预览场景（临时）")]
        public static void Build()
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ShowcaseScene) != null)
                AssetDatabase.DeleteAsset(ShowcaseScene);

            if (!AssetDatabase.CopyAsset(SourceScene, ShowcaseScene))
            {
                Debug.LogError("[ProjectileShowcaseSetup] 复制 Battle 场景失败：" + SourceScene);
                return;
            }

            var scene = EditorSceneManager.OpenScene(ShowcaseScene, OpenSceneMode.Single);

            // 弹体放在本关场地中心上空：抓图时背景与光照就是真实关卡，不另搭展示台。
            LevelSource source = LevelSourceResolver.Resolve();
            Vector3 center = source != null
                ? new Vector3(source.SpanX * 0.5f, HoverY, source.SpanZ * 0.5f)
                : new Vector3(0f, HoverY, 0f);

            Spawn(BombPrefab, "ShowcaseBomb", center + new Vector3(-0.70f, 0f, 0f), -22f);
            Spawn(CoinPrefab, "ShowcaseCoin", center + new Vector3(0.70f, 0.30f, 0.05f), 24f);

            EditorSceneManager.SaveScene(scene, ShowcaseScene);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[ProjectileShowcaseSetup] 临时预览场景已生成：" + ShowcaseScene
                + "（场地中心 " + center.ToString("F2") + "）");
        }

        static void Spawn(string prefabPath, string name, Vector3 position, float yaw)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefab == null)
            {
                Debug.LogError("[ProjectileShowcaseSetup] 找不到弹体预制体：" + prefabPath);
                return;
            }

            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            go.name = name;
            go.transform.position = position;
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

            // 静态验收图不要自转：停掉视觉子件的旋转，保证每次抓图角度一致。
            var spin = go.GetComponentInChildren<SpinningProjectileVisual>();
            if (spin != null)
                spin.enabled = false;
        }
    }
}
