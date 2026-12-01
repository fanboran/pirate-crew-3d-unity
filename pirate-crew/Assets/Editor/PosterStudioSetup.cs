using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using PirateCrew.Battle;
using PirateCrew.Rendering.Pixelart;

namespace PirateCrew.EditorTools
{
    /// <summary>
    /// 生成 Steam 海报摄影场景。这里不是关卡摆拍，而是把游戏引擎当海报合成器：
    /// 无重力、无站位、无对峙叙事——金锭从宝石台炸开，棋子斜插或倒悬，
    /// 船悬在天上。所有素材来自游戏本体，光照/后处理与战斗场景同源。
    ///
    /// 【派生产物】场景内容由本文件生成，改摆放改这里重跑，不手工改场景文件。
    ///
    /// 【像素口径】相机挂 <see cref="PixelartCameraRig"/>；出图时把 targetTexture 设成
    /// 「目标像素 ÷ 2」，rig 按 RT 反推艺术画布并推导正交 size，颗粒恒为 1/36 米。
    /// 俯角锁 <see cref="CameraFraming.BasePitchDegrees"/>（30°），与游戏内一致。
    /// </summary>
    public static class PosterStudioSetup
    {
        public const string ScenePath = "Assets/Scenes/PosterStudio.unity";

        const string CrewPrefabPath = "Assets/Prefabs/PirateCrew/Crew/Crew.prefab";
        const string GoldIngotPath = "Assets/Art/Models/SceneKit/GoldIngot.fbx";
        const string GemSlabPath = "Assets/Art/Models/SceneKit/GemSlab.prefab";
        const string FlagshipPath = "Assets/Art/Models/SceneKit/Flagship.fbx";
        const string DockPath = "Assets/Art/Models/SceneKit/Dock.fbx";
        const string CloudFieldPath = "Assets/Art/Models/SceneKit/CloudField.prefab";
        const string CrystalIslandPath = "Assets/Art/Models/SceneKit/CrystalIsland.prefab";
        const string GoldMaterialPath = "Assets/Art/Materials/Crystal/GemIsland_Gold.mat";

        /// <summary>金锭散落种子：固定值保证每次重建摆位一致，改这个数就是换一种「混乱」。</summary>
        const int ScatterSeed = 20261201;

        /// <summary>红方阵营色（与 UnitOutlineBinder.teamRedTint 同值）。</summary>
        static readonly Color TeamRed = new Color(1.000f, 0.228f, 0.161f, 1f);

        /// <summary>蓝方阵营色（与 CrewVisualCatalog.TeamBlue 同值 #3366FF）。</summary>
        static readonly Color TeamBlue = new Color(0.200f, 0.400f, 1.000f, 1f);

        public static void BuildFromCommandLine()
        {
            EditorApplication.Exit(Build() ? 0 : 1);
        }

        /// <summary>素材尺寸探测：实例化→打印包围盒→销毁，不保存场景。用于海报配比。</summary>
        public static void ProbeFromCommandLine()
        {
            string[] paths =
            {
                GoldIngotPath, GemSlabPath, FlagshipPath, DockPath,
                CloudFieldPath, CrystalIslandPath, CrewPrefabPath,
            };
            foreach (string path in paths)
            {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab == null)
                {
                    Debug.Log("[Probe] 缺失 " + path);
                    continue;
                }
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                LogBounds(instance);
                Object.DestroyImmediate(instance);
            }
            EditorApplication.Exit(0);
        }

        [MenuItem("PirateCrew/海报/重建摄影场景")]
        public static void BuildMenu()
        {
            Build();
        }

        public static bool Build()
        {
            // 重建会用空场景替换当前场景；当前场景有未保存改动时拒绝，避免丢掉手工工作。
            Scene active = SceneManager.GetActiveScene();
            if (active.isDirty)
            {
                Debug.LogError("[PosterStudioSetup] 当前场景有未保存修改（" + active.path
                    + "），拒绝重建。请先保存或关闭该场景。");
                return false;
            }

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // 渲染基础：环境材质库 / VolumeProfile / URP 设置（与 Battle 同一套资产）。
            BattleSceneLighting.BuildAll();
            bool hasSkybox = BattleSceneLighting.ConfigureSkyAndAmbient();
            // 游戏内同一套三色环境光；缺了它棋子背光面会被压成纯黑。
            BattleSceneLighting.ApplyThreePointAmbient();
            Light sun = BattleSceneLighting.CreateDirectionalLight();
            // 海报需要投影，但游戏内主光强度下满阴影会把金锭压成深棕；取中间值。
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.45f;

            Camera camera = CreateCamera(hasSkybox);
            PixelartCameraRig rig = camera.gameObject.AddComponent<PixelartCameraRig>();
            rig.sun = sun;
            rig.pixelScale = PixelartCameraRig.PixelScaleDefault;
            rig.deriveOrthographicSize = true;
            // 编辑器里打开场景就能看到实机取景，方便人眼调摆放。
            rig.runInEditMode = true;
            BattleSceneLighting.ApplySceneAtmosphere(camera);

            PlaceTreasureBurst();
            PlacePieces();
            PlaceBackdrop();

            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.Refresh();
            Debug.Log("[PosterStudioSetup] 已生成 " + ScenePath
                + "（相机 " + camera.transform.position.ToString("F2") + " / 主光 " + sun.name + "）");
            return true;
        }

        static Camera CreateCamera(bool useSkybox)
        {
            var go = new GameObject("Poster Camera", typeof(Camera), typeof(AudioListener));
            go.tag = "MainCamera";

            var camera = go.GetComponent<Camera>();
            camera.orthographic = true;
            camera.clearFlags = useSkybox ? CameraClearFlags.Skybox : CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0x35 / 255f, 0x6A / 255f, 0x95 / 255f, 1f).linear;
            camera.nearClipPlane = 0.01f;
            camera.farClipPlane = 400f;

            // 与游戏同源：俯角锁 CameraFraming.BasePitchDegrees（30°）、yaw 0、距离 BaseDistance。
            // 正交投影下距离不影响大小，只决定画面中心对准的世界点。
            Vector3 focus = new Vector3(0f, 1.2f, 0f);
            Vector3 offset = CameraFraming.OffsetDirectionForPitch(CameraFraming.BasePitchDegrees)
                * CameraFraming.BaseDistance;
            go.transform.position = focus + offset;
            go.transform.rotation = Quaternion.LookRotation(-offset.normalized, Vector3.up);
            return camera;
        }

        /// <summary>
        /// 宝藏爆发：宝石台居中，32 枚金锭按固定种子从台面向上炸开——
        /// 半径越远飞得越高，姿态全随机，不是平铺在台面上。
        /// </summary>
        static void PlaceTreasureBurst()
        {
            GameObject gem = SpawnModel(GemSlabPath, Vector3.zero, Vector3.zero, 0.3f);
            if (gem != null)
                gem.name = "GemSlab";

            // GoldIngot.fbx 不带可用材质（渲染成灰石板）；用海报专用亮金材质，
            // 不动游戏内的 GemIsland_Gold（那是宝石岛资产）。
            Material goldMat = GetOrCreatePosterGold();
            var rng = new System.Random(ScatterSeed);
            for (int i = 0; i < 100; i++)
            {
                // 金字塔式堆叠：越靠中心越高，外围零星飞起几枚。
                bool flying = i % 9 == 0;
                float angle = (float)(rng.NextDouble() * Mathf.PI * 2.0);
                float radius = flying
                    ? 2.2f + (float)rng.NextDouble() * 1.2f
                    : Mathf.Sqrt((float)rng.NextDouble()) * 2.4f;
                float height = flying
                    ? 1.2f + (float)rng.NextDouble() * 1.4f
                    : 0.08f + (1f - radius / 2.4f) * 0.95f + (float)rng.NextDouble() * 0.22f;
                var ingot = SpawnModel(GoldIngotPath,
                    new Vector3(Mathf.Cos(angle) * radius, height, Mathf.Sin(angle) * radius),
                    new Vector3(
                        (float)rng.NextDouble() * 360f,
                        (float)rng.NextDouble() * 360f,
                        (float)rng.NextDouble() * 360f),
                    0.5f + (float)rng.NextDouble() * 0.3f);
                if (ingot == null)
                    continue;
                ingot.name = "GoldIngot_" + i;
                if (goldMat != null)
                {
                    foreach (Renderer renderer in ingot.GetComponentsInChildren<Renderer>(true))
                        renderer.sharedMaterial = goldMat;
                }
            }
        }

        static void PlacePieces()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CrewPrefabPath);
            if (prefab == null)
            {
                Debug.LogError("[PosterStudioSetup] 找不到棋子预制体: " + CrewPrefabPath);
                return;
            }

            // 无重力姿势：一颗斜插进金锭堆，一颗倒悬半空——不对峙、不站军姿。
            // 尺寸固定为游戏内原始大小（像素游戏：1 艺术像素 = 1/36 米，缩放单位会改颗粒精度）。
            SpawnPiece(prefab, "Piece_Red", new Vector3(-0.55f, 0.51f, 0.5f),
                new Vector3(18f, 12f, -10f), TeamRed);
            SpawnPiece(prefab, "Piece_Blue", new Vector3(1.25f, 0.51f, -0.4f),
                new Vector3(-22f, -18f, 8f), TeamBlue);
        }

        /// <summary>远景报菜名：船悬空、码头斜插、云田铺底、水晶岛压最远。</summary>
        static void PlaceBackdrop()
        {
            GameObject ship = SpawnModel(FlagshipPath,
                new Vector3(4.5f, 1.8f, 4.5f), new Vector3(8f, -32f, 14f), 0.24f);
            if (ship != null)
                ship.name = "Flagship";

            GameObject dock = SpawnModel(DockPath,
                new Vector3(-4.8f, -0.4f, 3.4f), new Vector3(0f, 38f, -8f), 0.32f);
            if (dock != null)
                dock.name = "Dock";

            GameObject cloudsA = SpawnModel(CloudFieldPath,
                new Vector3(-3.2f, 0.2f, 6.5f), Vector3.zero, 0.2f);
            if (cloudsA != null)
                cloudsA.name = "BackdropCloudsA";

            GameObject cloudsB = SpawnModel(CloudFieldPath,
                new Vector3(3.4f, 0f, 7.5f), Vector3.zero, 0.18f);
            if (cloudsB != null)
                cloudsB.name = "BackdropCloudsB";

            GameObject cloudsC = SpawnModel(CloudFieldPath,
                new Vector3(0f, -0.2f, 9f), Vector3.zero, 0.22f);
            if (cloudsC != null)
                cloudsC.name = "BackdropCloudsC";

            GameObject cloudsD = SpawnModel(CloudFieldPath,
                new Vector3(-6f, 0.4f, 8f), Vector3.zero, 0.16f);
            if (cloudsD != null)
                cloudsD.name = "BackdropCloudsD";

            GameObject cloudsE = SpawnModel(CloudFieldPath,
                new Vector3(6f, 0.2f, 9.5f), Vector3.zero, 0.15f);
            if (cloudsE != null)
                cloudsE.name = "BackdropCloudsE";

            GameObject island = SpawnModel(CrystalIslandPath,
                new Vector3(0f, -3.2f, 9f), Vector3.zero, 0.02f);
            if (island != null)
                island.name = "CrystalIsland";
        }

        /// <summary>海报专用亮金材质（不改游戏内 GemIsland_Gold 资产），首次生成后复用。</summary>
        static Material GetOrCreatePosterGold()
        {
            const string path = "Assets/Art/Materials/Crystal/PosterGold.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null)
                return mat;

            mat = new Material(Shader.Find("PirateCrew/PostLineToonLit"));
            mat.SetColor("_BaseColor", new Color(1f, 0.86f, 0.42f, 1f));
            mat.SetColor("_Color2", new Color(1f, 0.80f, 0.30f, 1f));
            mat.SetColor("_Color3", new Color(1f, 0.95f, 0.72f, 1f));
            AssetDatabase.CreateAsset(mat, path);
            AssetDatabase.SaveAssets();
            return mat;
        }

        static GameObject SpawnModel(string path, Vector3 position, Vector3 euler, float scale)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null)
            {
                Debug.LogWarning("[PosterStudioSetup] 缺失素材: " + path);
                return null;
            }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            go.transform.position = position;
            go.transform.rotation = Quaternion.Euler(euler);
            go.transform.localScale = Vector3.one * scale;
            foreach (Collider collider in go.GetComponentsInChildren<Collider>(true))
                Object.DestroyImmediate(collider);
            return go;
        }

        static void SpawnPiece(GameObject prefab, string name, Vector3 position, Vector3 euler,
            Color tint)
        {
            var piece = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            piece.name = name;
            piece.transform.position = position;
            piece.transform.rotation = Quaternion.Euler(euler);
            // 单位世界尺寸固定 = 游戏内原始大小；构图只靠相机取景，不缩放单位。
            piece.transform.localScale = Vector3.one;

            // 摄影场景是静态摆拍：运行时逻辑（会按队伍重写颜色、播动画）一律关掉。
            foreach (MonoBehaviour behaviour in piece.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (behaviour != null)
                    behaviour.enabled = false;
            }

            // 只染 Body，保留 Head 的木色（对应 UnitOutlineBinder 的 tintRenderers 口径）。
            foreach (Renderer renderer in piece.GetComponentsInChildren<Renderer>(true))
            {
                if (!renderer.name.Contains("Body"))
                    continue;
                var block = new MaterialPropertyBlock();
                renderer.GetPropertyBlock(block);
                block.SetColor("_BaseColor", tint);
                renderer.SetPropertyBlock(block);
            }

            LogBounds(piece);
        }

        /// <summary>打印世界包围盒，用于校准微缩舞台的配比（像素 1/36 米，画布高决定可见范围）。</summary>
        static void LogBounds(GameObject go)
        {
            if (go == null)
                return;
            Renderer[] renderers = go.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0)
                return;
            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
                bounds.Encapsulate(renderers[i].bounds);
            Debug.Log("[PosterStudioSetup] " + go.name + " bounds size=" + bounds.size.ToString("F2")
                + " center=" + bounds.center.ToString("F2"));
        }
    }
}
