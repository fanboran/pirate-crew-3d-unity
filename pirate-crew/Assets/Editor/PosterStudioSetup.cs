using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using PirateCrew.Battle;
using PirateCrew.Rendering.Pixelart;
using PirateCrew.Rendering.PostLine;
using PirateCrew.SceneArt.CloudSea;

namespace PirateCrew.EditorTools
{
    /// <summary>
    /// 生成 Steam 海报摄影场景。这里不是关卡摆拍，而是把游戏引擎当海报合成器：
    /// 无重力、无站位、无对峙叙事——金锭从宝石台炸开，棋子斜插或立在堆顶，
    /// 船悬在天上。所有素材来自游戏本体，光照/后处理与战斗场景同源。
    ///
    /// 背景是云海场景的那面程序化海：从 CloudWalk 成品套件里实例化后只留
    /// 海面 / 海床 / 水下生态（鱼群），云台、瀑布、云、雨全部删掉——封面背景 =
    /// 游戏内背景，水里的鱼也就是云海里那群鱼（骨架与游动由套件自带组件驱动）。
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
        const string CrystalIslandPath = "Assets/Art/Models/SceneKit/CrystalIsland.prefab";
        const string FlagshipPath = "Assets/Art/Models/SceneKit/Flagship.fbx";
        const string DockPath = "Assets/Art/Models/SceneKit/Dock.fbx";
        const string CloudFieldPath = "Assets/Art/Models/SceneKit/CloudField.prefab";
        const string CloudWalkPath = "Assets/Art/Models/SceneKit/CloudWalk.prefab";
        const string GoldMaterialPath = "Assets/Art/Materials/Crystal/GemIsland_Gold.mat";
        const string IronMaterialPath = "Assets/Art/Materials/Crystal/GemIsland_Iron.mat";
        const string CoinMaterialPath = "Assets/Art/Materials/Crystal/GemIsland_Gold_Coin.mat";
        const string PosterGoldPath = "Assets/Art/Materials/Crystal/GemIsland_Gold_Poster.mat";
        const string PosterIronPath = "Assets/Art/Materials/Crystal/GemIsland_Iron_Poster.mat";

        /// <summary>海面顶高度（米）：云海套件的死亡线口径，鱼群深度与海床都以它为基准。</summary>
        const float SeaLevelY = -0.4f;

        /// <summary>
        /// 宝藏舞台底面高度：宝石台浮在海面上方，读作「浮岛」而不是搁浅在浅滩。
        /// 台面实测 5.4×0.6×3.6m，原点在顶面。
        /// </summary>
        public const float StageY = 0.95f;

        /// <summary>棋子原点在脚底上方 0.245m（Crew 包围盒 center 0.77 - 半高 1.015）。</summary>
        public const float PieceFootOffset = 0.245f;

        /// <summary>标题字格：1 格 = 0.09m、字高 18 格；实际尺寸以 PosterTitleLetters.json 为准。</summary>
        public const float TitleCellMeters = 0.09f;

        public static float TitleWidthMeters { get; private set; }
        public static float TitleHeightMeters { get; private set; }
        public static float TitleMinX { get; private set; }
        public static float TitleMinY { get; private set; }
        public static float TitleMaxX { get; private set; }
        public static float TitleMaxY { get; private set; }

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
                CloudWalkPath, CrewPrefabPath,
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
            // 宝藏的金属（PixelMetal）走引擎 SH 采样：战斗场景的三点环境光只有
            // 0.23/0.14/0.07，金锭暗面会被压成深棕；换成宝石板试点场景（参考库金锭的实际
            // 出图环境）的平环境光，金属面才读得出反光花纹。toon 一路经 rig 下发同一环境色。
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.38f, 0.42f, 0.52f, 1f);
            RenderSettings.ambientIntensity = 1f;
            Light sun = BattleSceneLighting.CreateDirectionalLight();
            // 场景主光登记（宝藏低角度顶光、其它按 RenderSettings.sun 找主光的组件都要它）。
            RenderSettings.sun = sun;
            // 海报需要投影：宝石台沿口是一圈微凸的边，阴影压出的内棱线是台面"切工感"的
            // 关键；环境光调低一档配合，金属背光面靠宝藏点光补。
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.9f;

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
            PlaceOceanBackdrop();
            BuildTitleWall();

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
        /// 宝藏爆发：宝石台居中，金/铁锭按固定种子从台面向上炸开，金币与小宝石混在堆里。
        ///
        /// 【金属必须走游戏本体材质】GoldIngot.fbx 自带材质不可用；用
        /// <c>GemIsland_Gold</c> / <c>GemIsland_Iron</c>（PixelMetal：金属硬高光 + 棱边 +
        /// 抖动沙点）配宝藏点光，才有参考库里那种反光花纹。平涂 toon 材质不会有。
        /// </summary>
        static void PlaceTreasureBurst()
        {
            GameObject gem = SpawnModel(GemSlabPath, new Vector3(0f, StageY, 0f), Vector3.zero, 0.3f);
            if (gem != null)
            {
                gem.name = "GemSlab";
                // 台面碰撞板：金币/宝石落在台上（本地单位，根 scale 0.3 → 5.4×0.6×3.6m）。
                var slabBox = gem.AddComponent<BoxCollider>();
                slabBox.center = new Vector3(0f, -1f, 0f);
                slabBox.size = new Vector3(18f, 2f, 12f);
                Bounds slabBounds = ComputeBounds(gem);
                Debug.Log("[PosterStudioSetup] 宝石台包围盒 尺寸 " + slabBounds.size.ToString("F2")
                    + " 顶面 y=" + slabBounds.max.y.ToString("F2")
                    + " 底面 y=" + slabBounds.min.y.ToString("F2"));
            }

            Material gold = PosterGoldMaterial();
            Material iron = PosterIronMaterial();
            Material coinGold = GetOrCreateCoinGold();
            if (gold == null || iron == null)
                Debug.LogWarning("[PosterStudioSetup] 缺金属材质：" + GoldMaterialPath + " / " + IronMaterialPath);

            var props = new GameObject("TreasureProps").transform;
            var rng = new System.Random(ScatterSeed);

            // 金/铁锭：三档层高、平躺成堆。每根按世界包围盒把底边放到层面上，
            // 不让任何一角插进宝石板；不挂刚体（摆位即成品），金币/宝石再落上去。
            for (int i = 0; i < 12; i++)
            {
                int layer = 0;
                bool isIron = i % 4 == 3;
                float angle = (float)(rng.NextDouble() * Mathf.PI * 2.0);
                float radiusMax = 0.92f;
                float radius = Mathf.Sqrt((float)rng.NextDouble()) * radiusMax;
                // 首根放大成堆心主锭（参考图里有一根明显更大的金锭压住堆顶），其余随机。
                float barScale = i == 0 ? 0.86f : 0.55f + (float)rng.NextDouble() * 0.18f;
                var ingot = SpawnModel(GoldIngotPath,
                    new Vector3(Mathf.Cos(angle) * radius, StageY, Mathf.Sin(angle) * radius),
                    Vector3.zero,
                    barScale);
                if (ingot == null)
                    continue;
                ingot.name = (isIron ? "IronIngot_" : "GoldIngot_") + i;
                ingot.transform.rotation = TreasureBarRotation(rng);
                ingot.transform.SetParent(props, true);
                AssignMetal(ingot, isIron ? iron : gold);
                PlaceBarOnSlab(ingot, StageY + 0.002f);
                AddStaticBoxCollider(ingot);
            }

            // 台面外圈散落的锭：把金堆和两枚棋子连起来，读作"炸开后滑出去的"。
            for (int i = 0; i < 3; i++)
            {
                float angle = (float)(rng.NextDouble() * Mathf.PI * 2.0);
                float radius = 1.02f + (float)rng.NextDouble() * 0.28f;
                var ingot = SpawnModel(GoldIngotPath,
                    new Vector3(Mathf.Cos(angle) * radius, StageY, Mathf.Sin(angle) * radius),
                    Vector3.zero,
                    0.5f + (float)rng.NextDouble() * 0.14f);
                if (ingot == null)
                    continue;
                ingot.name = "SpillIngot_" + i;
                ingot.transform.rotation = TreasureBarRotation(rng);
                ingot.transform.SetParent(props, true);
                AssignMetal(ingot, i % 3 == 2 ? iron : gold);
                PlaceBarOnSlab(ingot, StageY + 0.002f);
                AddStaticBoxCollider(ingot);
            }

            // 空中飞起的少量锭：构图上的"爆发"，不参与落定。
            for (int i = 0; i < 2; i++)
            {
                float angle = (float)(rng.NextDouble() * Mathf.PI * 2.0);
                float radius = 1.5f + (float)rng.NextDouble() * 0.65f;
                float height = StageY + 0.85f + (float)rng.NextDouble() * 0.6f;
                var ingot = SpawnModel(GoldIngotPath,
                    new Vector3(Mathf.Cos(angle) * radius, height, Mathf.Sin(angle) * radius),
                    new Vector3(
                        (float)rng.NextDouble() * 360f,
                        (float)rng.NextDouble() * 360f,
                        (float)rng.NextDouble() * 360f),
                    0.5f + (float)rng.NextDouble() * 0.15f);
                if (ingot == null)
                    continue;
                ingot.name = "FlyingIngot_" + i;
                ingot.transform.SetParent(props, true);
                AssignMetal(ingot, i % 4 == 3 ? iron : gold);
            }

            AddCoins(props, coinGold, 130);
            AddTinyGems(props, CollectGemTemplates(), 22);
            PlaceTreasureLights();
        }

        /// <summary>
        /// 金条的落定姿态：平躺为主（只随机偏航 + 小俯仰），少数斜靠在邻锭上。
        /// </summary>
        static Quaternion TreasureBarRotation(System.Random rng)
        {
            float yaw = (float)rng.NextDouble() * 360f;
            float tilt = 4f + (float)rng.NextDouble() * 8f;
            float sign = rng.NextDouble() < 0.5 ? -1f : 1f;
            // 每五根有一根斜 20–38°，模拟搭在别块锭上的姿态。
            if (rng.NextDouble() < 0.2)
                tilt = 20f + (float)rng.NextDouble() * 18f;
            return Quaternion.Euler(tilt * sign, yaw, tilt * 0.6f * (sign > 0 ? -1f : 1f));
        }

        /// <summary>宝石台台面高度（世界 Y）。</summary>
        static float SlabTopY => StageY;

        /// <summary>按世界包围盒把锭的底边放到层面上，杜绝斜靠时一角插进台面。</summary>
        static void PlaceBarOnSlab(GameObject go, float surfaceY)
        {
            var renderer = go.GetComponentInChildren<Renderer>();
            if (renderer == null)
                return;
            go.transform.position += new Vector3(0f, surfaceY - renderer.bounds.min.y, 0f);
        }

        /// <summary>静态盒碰撞：金币/宝石落在锭上（盒取整体世界包围盒折算回本地空间）。</summary>
        static void AddStaticBoxCollider(GameObject go)
        {
            Bounds bounds = ComputeBounds(go);
            var box = go.AddComponent<BoxCollider>();
            Vector3 scale = go.transform.lossyScale;
            box.center = go.transform.InverseTransformPoint(bounds.center);
            box.size = new Vector3(
                bounds.size.x / Mathf.Max(Mathf.Abs(scale.x), 1e-4f),
                bounds.size.y / Mathf.Max(Mathf.Abs(scale.y), 1e-4f),
                bounds.size.z / Mathf.Max(Mathf.Abs(scale.z), 1e-4f));
        }

        /// <summary>
        /// 金币：与宝石板试点同款——扁圆柱（直径 0.16m）。四分之三铺成六层金币沙堆，
        /// 四分之一散在台面；金币从锭堆上方落下，落定金锭顶面和缝里，堆面才有
        /// "金币 + 金锭"的密度。
        /// </summary>
        static void AddCoins(Transform parent, Material gold, int count)
        {
            var root = new GameObject("Coins").transform;
            root.SetParent(parent, false);
            var rng = new System.Random(ScatterSeed + 7);
            for (int i = 0; i < count; i++)
            {
                bool scattered = i >= count * 3 / 4;
                float angle = (float)(rng.NextDouble() * Mathf.PI * 2.0);
                float radius;
                float y;
                if (scattered)
                {
                    radius = 1.3f + (float)rng.NextDouble() * 0.55f;
                    y = SlabTopY + 0.15f + (float)rng.NextDouble() * 0.25f;
                }
                else
                {
                    // 参考摆法的金币沙堆：六层密集叠在锭层顶上（半径随层收），
                    // 堆顶是一片亮金币面，锭的亮顶面从坡沿冒出来。出生点抬高一点，
                    // 进 Play 靠真物理落到锭上落定（参考摆法也是给金币挂刚体）。
                    int layer = i / 40;
                    float radiusMax = 0.72f - layer * 0.03f;
                    radius = Mathf.Sqrt((float)rng.NextDouble()) * radiusMax;
                    y = SlabTopY + 0.50f + layer * 0.03f + 0.15f + (float)rng.NextDouble() * 0.25f;
                }

                var coin = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                coin.name = "Coin_" + i;
                coin.transform.SetParent(root, false);
                coin.transform.position = new Vector3(Mathf.Cos(angle) * radius, y, Mathf.Sin(angle) * radius);
                coin.transform.rotation = Quaternion.Euler(0f, (i * 37f) % 360f, 0f);
                coin.transform.localScale = new Vector3(0.16f, 0.012f, 0.16f);
                var capsule = coin.GetComponent<Collider>();
                if (capsule != null)
                    Object.DestroyImmediate(capsule);
                AssignMetal(coin, gold);

                // 圆柱默认的胶囊碰撞体换成扁盒；刚体让金币真的落定。
                var box = coin.AddComponent<BoxCollider>();
                box.size = new Vector3(1f, 2f, 1f);
                var body = coin.AddComponent<Rigidbody>();
                body.mass = 0.05f;
                body.drag = 0.05f;
                body.angularDrag = 0.5f;
            }
        }

        /// <summary>小宝石模板 = 整颗宝石子树（body/棱线/外轮廓多层，同一材质族的完整切工）。</summary>
        sealed class GemPrototype
        {
            public GameObject go;
            public Bounds bounds;
            /// <summary>本体材质类型（Ruby/Emerald/Sapphire/Amethyst），海报小宝石按它换亮色。</summary>
            public string gemKind;
        }

        /// <summary>宝石原型表（收集一次，宝堆与标题装置共用）。</summary>
        static List<GemPrototype> s_GemPrototypes;

        /// <summary>
        /// 收集岛生宝石的整棵子树当模板：12 颗宝石（6 色 × 2 种切工/尺寸档）各复制一份。
        /// 只取 renderer 单层会丢棱线/外轮廓——缩出来的是"没有切工"的色块。
        /// </summary>
        static List<GemPrototype> CollectGemTemplates()
        {
            var prototypes = new List<GemPrototype>();
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CrystalIslandPath);
            if (prefab == null)
            {
                Debug.LogWarning("[PosterStudioSetup] 找不到晶体岛预制体，跳过小宝石: " + CrystalIslandPath);
                return prototypes;
            }

            var island = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            var holder = new GameObject("GemPrototypes");
            foreach (Transform node in island.GetComponentsInChildren<Transform>(true))
            {
                if (!node.name.StartsWith("Crystal_Gem_"))
                    continue;
                // 只取最外层（层内的 body/棱线/轮廓挂在它下面）。
                if (node.parent != null && node.parent.name.StartsWith("Crystal_Gem_"))
                    continue;

                var copy = Object.Instantiate(node.gameObject, holder.transform);
                copy.name = node.name;
                Bounds bounds = ComputeBounds(copy);
                if (bounds.size.y < 0.01f)
                {
                    Object.DestroyImmediate(copy);
                    continue;
                }
                // 复制会丢逐颗宝石的本体材质（只剩白色缝材质）：按宝石编号找回烘焙的
                // Crystal_Gem_XX_Crystal_*.mat，装到体积最大的那颗网格上，颜色才回得来。
                string bodyPath = FindGemBodyMaterial(node.name);
                if (!string.IsNullOrEmpty(bodyPath))
                {
                    MeshRenderer body = null;
                    float best = -1f;
                    foreach (MeshRenderer renderer in copy.GetComponentsInChildren<MeshRenderer>(true))
                    {
                        Vector3 size = renderer.bounds.size;
                        float volume = size.x * size.y * size.z;
                        if (volume > best)
                        {
                            best = volume;
                            body = renderer;
                        }
                    }
                    if (body != null)
                        body.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(bodyPath);
                }

                string gemKind = "Sapphire";
                if (!string.IsNullOrEmpty(bodyPath))
                {
                    int mark = bodyPath.LastIndexOf("_Crystal_", System.StringComparison.Ordinal);
                    if (mark >= 0)
                        gemKind = bodyPath.Substring(mark + 9).Replace(".mat", string.Empty);
                }
                prototypes.Add(new GemPrototype { go = copy, bounds = bounds, gemKind = gemKind });
                var names = new List<string>();
                foreach (MeshRenderer renderer in copy.GetComponentsInChildren<MeshRenderer>(true))
                {
                    string materialName = renderer.sharedMaterial != null ? renderer.sharedMaterial.name : "?";
                    if (!names.Contains(materialName))
                        names.Add(materialName);
                }
                Debug.Log("[PosterStudioSetup] 宝石原型 " + copy.name + " 材质="
                    + string.Join("/", names) + " 尺寸 " + bounds.size.ToString("F1"));
            }
            Object.DestroyImmediate(island);

            // 模板副本放在场景里会按岛的原始坐标渲染到画面外/画面里：整组隐藏。
            holder.SetActive(false);
            holder.hideFlags = HideFlags.HideInHierarchy;
            s_GemPrototypes = prototypes;
            Debug.Log("[PosterStudioSetup] 小宝石原型 " + prototypes.Count + " 颗（整棵子树）");
            return prototypes;
        }

        /// <summary>按宝石节点名找烘焙出来的本体材质（Crystal_Gem_00 → Crystal_Gem_00_Crystal_Sapphire）。</summary>
        static string FindGemBodyMaterial(string gemName)
        {
            string[] guids = AssetDatabase.FindAssets("t:Material " + gemName,
                new[] { "Assets/Art/Materials/Crystal" });
            foreach (string guid in guids)
            {
                string assetPath = AssetDatabase.GUIDToAssetPath(guid);
                string file = System.IO.Path.GetFileNameWithoutExtension(assetPath);
                if (file.StartsWith(gemName + "_Crystal_", System.StringComparison.Ordinal))
                    return assetPath;
            }
            return null;
        }

        /// <summary>合并包围盒（世界坐标）。</summary>
        static Bounds ComputeBounds(GameObject go)
        {
            Renderer[] renderers = go.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0)
                return new Bounds(go.transform.position, Vector3.one * 0.1f);
            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
                bounds.Encapsulate(renderers[i].bounds);
            return bounds;
        }

        /// <summary>
        /// 小宝石 = 整颗宝石子树等比缩到 0.22–0.31m，沿台面外圈椭圆等距摆一圈：
        /// 台面 5.4×3.6m，椭圆半轴 2.35×1.55m，离边沿留 0.25m，整颗坐在台面上不悬空。
        /// 网格顶点在岛的原始世界坐标，不能直接缩放 GameObject（会绕原点甩走），
        /// 用父节点做轴心（同宝石板试点的口径）。
        /// </summary>
        static void AddTinyGems(Transform parent, List<GemPrototype> prototypes, int count)
        {
            if (prototypes.Count == 0)
                return;

            var root = new GameObject("TinyGems").transform;
            root.SetParent(parent, false);
            var rng = new System.Random(ScatterSeed + 13);
            // 最后几颗不落台面，悬在台外的空中做"宝藏炸开"的空隙点缀。
            int airCount = Mathf.Min(5, Mathf.Max(0, count / 4));
            int ringCount = Mathf.Max(1, count - airCount);
            for (int i = 0; i < count; i++)
            {
                GemPrototype prototype = prototypes[i % prototypes.Count];
                // 第二关小宝石要读得出来：0.22–0.31m（约 32–45 海报像素）。
                float height = 0.22f + (float)rng.NextDouble() * 0.09f;
                float scale = height / Mathf.Max(prototype.bounds.size.y, 1e-4f);
                var pivot = new GameObject(i < ringCount ? "TinyGem_" + i : "FloatingGem_" + i);
                pivot.transform.SetParent(root, false);
                if (i < ringCount)
                {
                    // 台面外圈随手撒：前四颗钉在镜头能读到的空台面前缘（金币堆与站棋之外），
                    // 其余矩形里拒绝采样，不按等分弧走，看着才随意。
                    Vector2[] spots =
                    {
                        new Vector2(0.80f, 1.45f), new Vector2(1.75f, 0.85f),
                        new Vector2(-1.95f, 1.05f), new Vector2(2.15f, -0.35f),
                    };
                    float x, z;
                    if (i < spots.Length)
                    {
                        x = spots[i].x;
                        z = spots[i].y;
                    }
                    else
                    {
                        do
                        {
                            x = ((float)rng.NextDouble() * 2f - 1f) * 2.45f;
                            z = ((float)rng.NextDouble() * 2f - 1f) * 1.65f;
                        }
                        while (x * x + z * z < 1.5f * 1.5f
                            || (new Vector2(x + 1.0f, z - 0.5f)).sqrMagnitude < 0.25f
                            || (new Vector2(x - 1.25f, z + 0.4f)).sqrMagnitude < 0.25f);
                    }
                    pivot.transform.position = new Vector3(
                        x, StageY + 0.001f + prototype.bounds.extents.y * scale, z);
                    pivot.transform.rotation = Quaternion.Euler(
                        0f, (float)rng.NextDouble() * 360f, 0f);
                }
                else
                {
                    // 空中：钉几颗在台前上空（镜头读得到），其余按方位散开，高度错落。
                    Vector3[] airSpots =
                    {
                        new Vector3(1.35f, StageY + 1.20f, 1.55f),
                        new Vector3(-0.55f, StageY + 1.60f, 1.85f),
                        new Vector3(0.35f, StageY + 0.90f, 2.30f),
                    };
                    int airIndex = i - ringCount;
                    if (airIndex < airSpots.Length)
                    {
                        pivot.transform.position = airSpots[airIndex];
                    }
                    else
                    {
                        float angle = (float)(rng.NextDouble() * Mathf.PI * 2.0);
                        float radius = 1.9f + (float)rng.NextDouble() * 0.9f;
                        pivot.transform.position = new Vector3(
                            Mathf.Cos(angle) * radius,
                            StageY + 0.8f + (float)rng.NextDouble() * 1.0f,
                            Mathf.Sin(angle) * radius);
                    }
                    pivot.transform.rotation = Quaternion.Euler(
                        (float)rng.NextDouble() * 360f,
                        (float)rng.NextDouble() * 360f,
                        (float)rng.NextDouble() * 360f);
                }

                var go = Object.Instantiate(prototype.go, pivot.transform);
                go.SetActive(true);
                // 网格中心相对节点原点的偏移（不是含节点自身位置的包围盒中心），乘完缩放再回补。
                Vector3 centerOffset = prototype.bounds.center - prototype.go.transform.position;
                go.transform.localPosition = -centerOffset * scale;
                go.transform.localRotation = Quaternion.identity;
                // 宝石节点自带缩放（岛的层级缩放进节点里）：在它上面乘系数，不能直接覆盖，
                // 否则 3m 的宝石会被压成 3mm。
                go.transform.localScale = prototype.go.transform.localScale * scale;

                // 烘焙晶体材质在海报光下会发灰，小宝石本体换海报版亮色三档材质（只换最大网格）。
                Material tint = PosterTinyGemMaterial(prototype.gemKind);
                if (tint != null)
                {
                    MeshRenderer bodyRenderer = null;
                    float bestVolume = -1f;
                    foreach (MeshRenderer renderer in go.GetComponentsInChildren<MeshRenderer>(true))
                    {
                        Vector3 size = renderer.bounds.size;
                        float volume = size.x * size.y * size.z;
                        if (volume > bestVolume)
                        {
                            bestVolume = volume;
                            bodyRenderer = renderer;
                        }
                    }
                    if (bodyRenderer != null)
                    {
                        var slots = new Material[Mathf.Max(1, bodyRenderer.sharedMaterials.Length)];
                        for (int slot = 0; slot < slots.Length; slot++)
                            slots[slot] = tint;
                        bodyRenderer.sharedMaterials = slots;
                    }
                }

                // 落台面的几颗直接按实测世界包围盒对齐底边——不依赖节点原点/缩放的口径。
                if (i < ringCount)
                {
                    Bounds placed = ComputeBounds(go);
                    pivot.position += Vector3.up * (StageY + 0.001f - placed.min.y);
                }

                var box = pivot.AddComponent<BoxCollider>();
                box.center = Vector3.zero;
                box.size = prototype.bounds.size * scale;
                var body = pivot.AddComponent<Rigidbody>();
                body.mass = 0.15f;
                body.angularDrag = 0.5f;

                if (i == 0)
                {
                    Bounds world = ComputeBounds(go);
                    Debug.Log("[PosterStudioSetup] 小宝石0 世界包围盒 " + world.size.ToString("F3")
                        + " 中心 " + world.center.ToString("F2")
                        + "（台面 StageY=" + StageY.ToString("F2") + "）");
                }
            }
        }

        /// <summary>宝藏点光：PixelMetal 的金属闪点来自每盏灯的独立硬高光（参考摆法同款）。</summary>
        static void PlaceTreasureLights()
        {
            // 平顶反光补光：方向光放在与相机相反的方位、同样的 30° 仰角，视线与它关于
            // 顶面法线对称——所有平躺锭/币的顶面整片落进高光瓣，才读得出参考库的亮金。
            // 额外灯上限有限，这一盏必须占位，所以点光只留两盏做变化。
            var fill = new GameObject("TreasureFillLight");
            var fillLight = fill.AddComponent<Light>();
            fillLight.type = LightType.Directional;
            fillLight.color = new Color(1f, 0.84f, 0.52f, 1f);
            fillLight.intensity = 1.0f;
            fillLight.shadows = LightShadows.None;
            fill.transform.rotation = Quaternion.LookRotation(
                new Vector3(0.6124f, -0.5f, 0.6124f));

            float y = StageY + 2.6f;
            AddPointLight(new Vector3(2.8f, y, 2.2f), new Color(1f, 0.784f, 0f, 1f), 8f, 12f);
            AddPointLight(new Vector3(-3.2f, y - 0.4f, 1.8f), new Color(0.915f, 0.703f, 0.591f, 1f), 7f, 12f);
        }

        static void AddPointLight(Vector3 position, Color color, float intensity, float range)
        {
            var go = new GameObject("TreasureLight");
            go.transform.position = position;
            var light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = color;
            light.intensity = intensity;
            light.range = range;
            light.shadows = LightShadows.None;
        }

        /// <summary>
        /// 海报专用金属副本：原材质 metallic 0.8 按宝石岛日光的顶面构图配置，海报的主光角度
        /// 不同，平躺锭整面接不满高光会读成深褐；副本按海报光照配置金属度并压深底色，
        /// 描边保持开启。原材质保持游戏口径不动。
        /// </summary>
        static Material PosterGoldMaterial()
        {
            return GetOrCreatePosterToonMetal(PosterGoldPath,
                new Color(1f, 0.80f, 0.34f, 1f),
                new Color(1f, 0.94f, 0.60f, 1f),
                new Color(0.62f, 0.42f, 0.12f, 1f));
        }

        static Material PosterIronMaterial()
        {
            return GetOrCreatePosterToonMetal(PosterIronPath,
                new Color(0.70f, 0.76f, 0.84f, 1f),
                new Color(0.92f, 0.96f, 1f, 1f),
                new Color(0.34f, 0.40f, 0.50f, 1f));
        }

        /// <summary>乱「乚」的宝石段：平色蓝宝石三档色带。晶体烘焙材质按整颗宝石的
        /// 晶面 UV 取样，贴到字的平正面上会碎成噪点；这里用 ToonLit 三档出干净宝石面。</summary>
        static Material PosterGemMaterial()
        {
            return GetOrCreatePosterToonMetal("Assets/Art/Materials/Crystal/PosterTitleGem.mat",
                new Color(0.06f, 0.16f, 0.95f, 1f),
                new Color(0.48f, 0.66f, 1f, 1f),
                new Color(0.02f, 0.03f, 0.32f, 1f));
        }

        /// <summary>第二关小宝石的海报版亮色材质：按宝石类型（Ruby/Emerald/Sapphire/Amethyst）
        /// 生成三档 ToonLit 副本，保证 0.2–0.3m 的颗粒在金币堆旁一眼能读成宝石。</summary>
        static Material PosterTinyGemMaterial(string kind)
        {
            Color baseColor, bright, dark;
            switch (kind)
            {
                case "Ruby":
                    baseColor = new Color(0.86f, 0.10f, 0.18f, 1f);
                    bright = new Color(1f, 0.45f, 0.45f, 1f);
                    dark = new Color(0.30f, 0.02f, 0.05f, 1f);
                    break;
                case "Emerald":
                    baseColor = new Color(0.05f, 0.60f, 0.26f, 1f);
                    bright = new Color(0.45f, 1f, 0.62f, 1f);
                    dark = new Color(0.01f, 0.18f, 0.08f, 1f);
                    break;
                case "Amethyst":
                    baseColor = new Color(0.42f, 0.12f, 0.85f, 1f);
                    bright = new Color(0.82f, 0.55f, 1f, 1f);
                    dark = new Color(0.12f, 0.03f, 0.32f, 1f);
                    break;
                default:
                    kind = "Sapphire";
                    baseColor = new Color(0.06f, 0.16f, 0.95f, 1f);
                    bright = new Color(0.48f, 0.66f, 1f, 1f);
                    dark = new Color(0.02f, 0.03f, 0.32f, 1f);
                    break;
            }
            return GetOrCreatePosterToonMetal(
                "Assets/Art/Materials/Crystal/PosterTinyGem_" + kind + ".mat",
                baseColor, bright, dark);
        }

        /// <summary>
        /// 海报金属副本：用 ToonLit（三档色带 + 抖动）出参考图那种"亮顶面 / 暗侧面"的
        /// 平面金，不走 PixelMetal 的环境反射——海报的主光角度与宝石岛不同，金属反射会把
        /// 锭打成铜红或橄榄色。从既有 ToonLit 材质复制，贴图/关键字齐全。
        /// 原游戏材质保持不动；目标是 <paramref name="targetPath"/> 的离屏素材。
        /// </summary>
        static Material GetOrCreatePosterToonMetal(string targetPath, Color baseColor, Color bright, Color dark)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(targetPath);
            if (mat == null)
            {
                if (AssetDatabase.CopyAsset("Assets/Art/Materials/CloudSea/Cloud_Bone.mat", targetPath) == false)
                {
                    Debug.LogWarning("[PosterStudioSetup] 金属副本创建失败：" + targetPath);
                    return null;
                }
                mat = AssetDatabase.LoadAssetAtPath<Material>(targetPath);
            }
            if (mat != null)
            {
                mat.SetColor("_BaseColor", baseColor);
                mat.SetColor("_Color2", bright);
                mat.SetColor("_Color3", dark);
                mat.SetFloat("_NoOutline", 0f);
                EditorUtility.SetDirty(mat);
                AssetDatabase.SaveAssets();
            }
            return mat;
        }

        /// <summary>
        /// 金币专用金材质：与金锭同源，但金币太小、屏后描边会糊成一圈黑边——复制一份
        /// 把 `_NoOutline` 设回 1；金属度降一档让漫反射拾起底色，金币才不会读成褐色豆子。
        /// 每次构建都重贴参数，防止旧副本带着旧数值。
        /// </summary>
        static Material GetOrCreateCoinGold()
        {
            Material mat = GetOrCreatePosterToonMetal(CoinMaterialPath,
                new Color(1f, 0.84f, 0.40f, 1f),
                new Color(1f, 0.96f, 0.64f, 1f),
                new Color(0.66f, 0.46f, 0.14f, 1f));
            if (mat != null)
            {
                mat.SetFloat("_NoOutline", 1f);   // 金币太小，屏后描边会糊成一圈黑边
                EditorUtility.SetDirty(mat);
                AssetDatabase.SaveAssets();
            }
            return mat;
        }

        /// <summary>给网格所有子材质槽统一换上金属材质（锭/币是多子网格网格）。</summary>
        static void AssignMetal(GameObject go, Material material)
        {
            if (material == null)
                return;
            foreach (Renderer renderer in go.GetComponentsInChildren<Renderer>(true))
            {
                int slots = Mathf.Max(1, renderer.sharedMaterials.Length);
                var materials = new Material[slots];
                for (int i = 0; i < slots; i++)
                    materials[i] = material;
                renderer.sharedMaterials = materials;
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

            // 无重力姿势：红棋站上金堆顶（全场最高点），蓝棋站在台面前缘的空处——
            // 一个称王、一个刚爬上台，不对峙、不站军姿。脚底贴台面/堆顶，不做悬空。
            // 不写 localScale：Crew 预制体根缩放 0.5 即游戏内原始单位（2.03m 高），
            // 改写它会改变单位世界尺寸（像素游戏里等于改颗粒精度）。
            SpawnPiece(prefab, "Piece_Red", new Vector3(-1.0f, StageY + PieceFootOffset, 0.5f),
                new Vector3(18f, 12f, -10f), TeamRed);
            SpawnPiece(prefab, "Piece_Blue", new Vector3(1.25f, StageY + PieceFootOffset, -0.4f),
                new Vector3(-22f, -18f, 8f), TeamBlue);
        }

        /// <summary>
        /// 背景 = 云海场景的那面程序化海。从 CloudWalk 成品套件实例化，只留
        /// 海面 / 海床 / 水下生态（鱼群、水草、珊瑚），云台/瀑布/云/雨全删；
        /// 再把几群鱼挪到宝石台周围的清水里，让它们落进海报背景。
        /// </summary>
        static void PlaceOceanBackdrop()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CloudWalkPath);
            if (prefab == null)
            {
                Debug.LogWarning("[PosterStudioSetup] 缺失云海套件: " + CloudWalkPath);
                return;
            }

            var kit = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            kit.name = "CloudSea";

            // 雨不属于海面：天气组件整件删掉（否则雨丝会落进取景）。
            foreach (CloudSeaWeather weather in kit.GetComponentsInChildren<CloudSeaWeather>(true))
                Object.DestroyImmediate(weather);
            // 岛影组件把主光强制成硬阴影 + 强度 1（海面岛影两档用）；云台已删、没有岛，
            // 留着只会把金属的背光面压成深棕——一起去掉，阴影交回给海报自己的柔光配置。
            foreach (CloudSeaSunShadow shadow in kit.GetComponentsInChildren<CloudSeaSunShadow>(true))
                Object.DestroyImmediate(shadow);

            PruneNonSea(kit.transform);
            // 大件生物在近景会变成突兀的彩色大块；只留鱼群、龟/河豚与贴底小件。
            PruneCreatureSpecies(kit.transform, "Sword", "Manta", "Jelly", "Octopus", "Seahorse",
                "Anemone");

            // 水位对齐：套件海面顶就是它的死亡线（-0.4m），把整棵套件平移到本场景水位。
            if (TryFindSeaSurface(kit.transform, out Renderer surface))
            {
                float lift = SeaLevelY - surface.bounds.max.y;
                kit.transform.position += new Vector3(0f, lift, 0f);
                Debug.Log("[PosterStudioSetup] 云海海面 bounds=" + surface.bounds.size.ToString("F1")
                    + " 水位抬升 " + lift.ToString("F2") + "m");
            }
            else
            {
                Debug.LogWarning("[PosterStudioSetup] 云海套件里没找到海面 "
                    + CloudSeaPath.SeaSurfaceObjectName);
            }

            RelocateFishSchools(kit.transform);

            // 右下角云彩（参考图那版的构图配重）：云场套件缩到画幅一角，白瓣读出六边形云。
            SpawnCloudCluster(new Vector3(-1.2f, 2.3f, 5.4f), 24f, 0.16f);
            SpawnCloudCluster(new Vector3(-3.0f, 2.7f, 7.0f), -36f, 0.18f);
        }

        /// <summary>云场套件（CloudField）当近景云团：整套缩放后摆在右下角。</summary>
        static void SpawnCloudCluster(Vector3 position, float yaw, float scale)
        {
            GameObject clouds = SpawnModel(CloudFieldPath, position, new Vector3(0f, yaw, 0f),
                scale);
            if (clouds != null)
                clouds.name = "BackdropClouds";
        }

        /// <summary>
        /// 大件生物（旗鱼/魔鬼鱼/水母/章鱼/海马）在近景会变成突兀的彩色大块；
        /// 只留鱼群、龟/河豚和贴底小件，背景才安静。物种名在
        /// <see cref="CloudSeaCreatureSpecies"/> 表里，对象名契约同表。
        /// </summary>
        static void PruneCreatureSpecies(Transform root, params string[] species)
        {
            Transform[] all = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                Transform node = all[i];
                if (node == null || !node.name.StartsWith(CloudSeaPath.CreaturePrefix))
                    continue;
                string rest = node.name.Substring(CloudSeaPath.CreaturePrefix.Length);
                int split = rest.IndexOf('_');
                string key = split < 0 ? rest : rest.Substring(0, split);
                if (System.Array.IndexOf(species, key) >= 0)
                    Object.DestroyImmediate(node.gameObject);
            }
        }

        /// <summary>海面族对象名：海面/海床/海底生态/气泡/水下生物/远景云团；其余（云台、瀑布、海鸥）不进海报。</summary>
        static bool IsSeaObjectName(string name)
        {
            return name.StartsWith("Cloud_Sea_")
                || name.StartsWith("Cloud_Seabed")
                || name.StartsWith("Cloud_Bubbles_")
                || name.StartsWith("Cloud_Creature_")
                || name.StartsWith("Cloud_Far_");
        }

        static bool SubtreeHasSea(Transform node)
        {
            if (IsSeaObjectName(node.name))
                return true;
            for (int i = 0; i < node.childCount; i++)
            {
                if (SubtreeHasSea(node.GetChild(i)))
                    return true;
            }
            return false;
        }

        /// <summary>自底向上裁掉不含海面族后代的子树（保留承载它们的空组）。</summary>
        static void PruneNonSea(Transform root)
        {
            for (int i = root.childCount - 1; i >= 0; i--)
            {
                Transform child = root.GetChild(i);
                if (SubtreeHasSea(child))
                    PruneNonSea(child);
                else
                    Object.DestroyImmediate(child.gameObject);
            }
        }

        static bool TryFindSeaSurface(Transform root, out Renderer surface)
        {
            foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer.gameObject.name == CloudSeaPath.SeaSurfaceObjectName)
                {
                    surface = renderer;
                    return true;
                }
            }
            surface = null;
            return false;
        }

        /// <summary>
        /// 云海鱼群的巡游中心 = 对象自身的 localPosition（CloudSeaLife 在 Start 里读），
        /// 海报取景只有几米宽，把几群鱼挪到宝石台周围的清水里，背景里才看得到鱼。
        /// 鱼深保持套件原值（水面下约 0.8m），不重写 Y。
        /// </summary>
        static void RelocateFishSchools(Transform root)
        {
            // 锚点按屏幕系摆：相机在 +X+Z，画面深处是 -X-Z，画面右是 -X+Z。
            // 八群鱼各自一个落点：小丑鱼/蓝吊/黄吊/银鱼都要进画面。
            Vector3[] spots =
            {
                new Vector3(-2.4f, 0f, -3.4f),
                new Vector3(1.8f, 0f, -3.8f),
                new Vector3(-4.6f, 0f, 0.2f),
                new Vector3(3.6f, 0f, 0.4f),
                new Vector3(0.4f, 0f, -5.6f),
                new Vector3(-1.4f, 0f, 3.0f),
                new Vector3(4.6f, 0f, -1.8f),
                new Vector3(-5.6f, 0f, -2.2f),
            };
            int index = 0;
            foreach (Transform node in root.GetComponentsInChildren<Transform>(true))
            {
                bool school = node.name.StartsWith("Cloud_Creature_")
                    && (node.name.Contains("Clownfish") || node.name.Contains("Tang")
                        || node.name.Contains("Bait"));
                if (!school)
                    continue;
                if (index >= spots.Length)
                    break;
                Vector3 spot = spots[index++];
                node.position = new Vector3(spot.x, node.position.y, spot.z);
                Debug.Log("[PosterStudioSetup] 挪鱼群 " + node.name + " → " + spot.ToString("F1"));
            }
        }

        /// <summary>海报专用亮金材质（不改游戏内 GemIsland_Gold 资产），首次生成后复用。</summary>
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
            // 保留预制体实例的原始缩放（Crew 根 0.5 = 游戏内单位尺寸）。

            // 摄影场景是静态摆拍：运行时逻辑（会按队伍重写颜色、播动画）一律关掉。
            foreach (MonoBehaviour behaviour in piece.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (behaviour != null)
                    behaviour.enabled = false;
            }

            // 纯静态摆拍：摘掉刚体与碰撞，否则棋子会在重力下逐档下坠（出图时每档落一截）。
            // 嵌套预制体实例上的组件删除不一定落盘，所以同时把刚体改成运动学（属性覆盖会存档）。
            foreach (Rigidbody body in piece.GetComponentsInChildren<Rigidbody>(true))
            {
                body.useGravity = false;
                body.isKinematic = true;
                Object.DestroyImmediate(body);
            }
            foreach (Collider collider in piece.GetComponentsInChildren<Collider>(true))
                Object.DestroyImmediate(collider);

            // 只染 Body，保留 Head 的木色（对应 UnitOutlineBinder 的 tintRenderers 口径）。
            // 直接换阵营烤漆材质（MPB 在某些 Body 变体上会被材质默认红盖掉）。
            string crewPath = tint == TeamRed
                ? "Assets/Pixelart/Materials/MechDemo_Crew_Red.mat"
                : "Assets/Pixelart/Materials/MechDemo_Crew_Blue.mat";
            Material crewBody = AssetDatabase.LoadAssetAtPath<Material>(crewPath);
            foreach (Renderer renderer in piece.GetComponentsInChildren<Renderer>(true))
            {
                if (!renderer.name.Contains("Body"))
                    continue;
                if (crewBody != null)
                {
                    renderer.sharedMaterial = crewBody;
                    continue;
                }
                var block = new MaterialPropertyBlock();
                renderer.GetPropertyBlock(block);
                block.SetColor("_BaseColor", tint);
                renderer.SetPropertyBlock(block);
            }

            LogBounds(piece);
        }

        [System.Serializable]
        sealed class TitleGlyph
        {
            public string name;
            public float minX;
            public float minY;
            public float maxX;
            public float maxY;
        }

        [System.Serializable]
        sealed class TitleLetters
        {
            public float cell;
            public float glyphHeight;
            public float width;
            public float height;
            public float minX;
            public float minY;
            public float maxX;
            public float maxY;
            public TitleGlyph[] glyphs;
        }

        /// <summary>
        /// 标题装置：四个字是真正的 3D 字体网格（SimHei 轮廓挤压 3 格厚 + 倒角，Blender 无头生成）。
        /// 棋的「其」在网格上直接分机械烤漆材质；乱右侧「乚」分宝石材质、跳的足底分云材质。
        /// 斗整字不建网格：两点=红蓝棋子、竖=金币塔、横=金/铁锭。
        /// 像素化只发生在游戏相机最后一道滤镜里，不在造字阶段。
        /// </summary>
        static void BuildTitleWall()
        {
            const string fbxPath = "Assets/Art/Models/SceneKit/PosterTitleLetters.fbx";
            const string jsonPath = "Assets/Art/Models/SceneKit/PosterTitleLetters.json";
            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            TextAsset json = AssetDatabase.LoadAssetAtPath<TextAsset>(jsonPath);
            if (model == null || json == null)
            {
                Debug.LogWarning("[PosterStudioSetup] 缺标题字网格/字格 JSON：" + fbxPath + " / " + jsonPath);
                return;
            }
            TitleLetters data = JsonUtility.FromJson<TitleLetters>(json.text);
            if (data == null || data.glyphs == null || data.glyphs.Length == 0)
            {
                Debug.LogWarning("[PosterStudioSetup] 字格 JSON 解析失败：" + jsonPath);
                return;
            }

            var root = new GameObject("PosterTitle");
            root.AddComponent<OutlineGroup>();
            var letters = (GameObject)PrefabUtility.InstantiatePrefab(model);
            letters.name = "TitleLetters";
            letters.transform.SetParent(root.transform, false);

            // FBX 导入会把网格在 X 上镜像（Blender 右手→Unity 左手）：逐件复制网格、
            // X 取反并翻转三角序，字面才回到字体原设计；随后再逐字对齐。
            foreach (MeshFilter filter in letters.GetComponentsInChildren<MeshFilter>(true))
            {
                Mesh source = filter.sharedMesh;
                if (source == null)
                    continue;
                Mesh mirrored = Object.Instantiate(source);
                mirrored.name = source.name + "_Unmirrored";
                Vector3[] vertices = mirrored.vertices;
                for (int i = 0; i < vertices.Length; i++)
                    vertices[i].x = -vertices[i].x;
                mirrored.vertices = vertices;
                Vector3[] normals = mirrored.normals;
                for (int i = 0; i < normals.Length; i++)
                    normals[i].x = -normals[i].x;
                mirrored.normals = normals;
                int[] tris = mirrored.triangles;
                for (int i = 0; i < tris.Length; i += 3)
                {
                    int t = tris[i];
                    tris[i] = tris[i + 2];
                    tris[i + 2] = t;
                }
                mirrored.triangles = tris;
                mirrored.RecalculateBounds();
                filter.sharedMesh = mirrored;
            }

            // 逐字对齐：FBX 里每个字节点的原点/缩放和 Blender 字格不是一套坐标，
            // 按 JSON 的字格把每个 Glyph_字 单独缩放并居中，物体摆位才会严格落在字上。
            foreach (TitleGlyph g in data.glyphs)
            {
                Transform node = null;
                foreach (Transform child in letters.GetComponentsInChildren<Transform>(true))
                {
                    if (child.name == "Glyph_" + g.name)
                    {
                        node = child;
                        break;
                    }
                }
                if (node == null)
                {
                    Debug.LogWarning("[PosterStudioSetup] 字网格缺节点 Glyph_" + g.name);
                    continue;
                }
                Bounds gb = ComputeBounds(node.gameObject);
                float gs = (g.maxY - g.minY) / Mathf.Max(gb.size.y, 1e-4f);
                node.localScale *= gs;
                gb = ComputeBounds(node.gameObject);
                Vector3 want = new Vector3((g.minX + g.maxX) * 0.5f,
                    (g.minY + g.maxY) * 0.5f, 0f);
                node.position += want - gb.center;
                Debug.Log("[PosterStudioSetup] 字节点 " + node.name + " → 中心 "
                    + ComputeBounds(node.gameObject).center.ToString("F2")
                    + "，目标 " + want.ToString("F2"));
            }
            Bounds lb = ComputeBounds(letters);
            Debug.Log("[PosterStudioSetup] 字网格对齐：整件 " + lb.size.ToString("F2")
                + "，JSON " + data.width.ToString("F2") + "×" + data.height.ToString("F2")
                + " 中心 " + lb.center.ToString("F2"));

            // 默认槽 = 云材质（整组字骨是云白）；棋其=机械烤漆、乱乚=宝石。
            Material cloud = AssetDatabase.LoadAssetAtPath<Material>(
                "Assets/Art/Materials/Lowpoly/Lowpoly_CloudWarmWhite.mat");
            Material gem = PosterGemMaterial();
            Material mech = AssetDatabase.LoadAssetAtPath<Material>(
                "Assets/Pixelart/Materials/MechDemo_ME_Cream.mat");
            foreach (Renderer renderer in letters.GetComponentsInChildren<Renderer>(true))
            {
                Material[] slots = renderer.sharedMaterials;
                for (int i = 0; i < slots.Length; i++)
                {
                    string slot = slots[i] != null ? slots[i].name : string.Empty;
                    Material target = cloud;
                    if (slot.Contains("Gem"))
                        target = gem;
                    else if (slot.Contains("Mech"))
                        target = mech;
                    if (target != null)
                        slots[i] = target;
                }
                renderer.sharedMaterials = slots;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            TitleWidthMeters = data.width;
            TitleHeightMeters = data.height;
            TitleMinX = data.minX;
            TitleMinY = data.minY;
            TitleMaxX = data.maxX;
            TitleMaxY = data.maxY;

            AddTitleCheckers(root.transform, data);

            root.transform.position = new Vector3(0f, 20f, 0f);
            TitleGlyph douBox = FindGlyph(data, "斗");
            Debug.Log("[PosterStudioSetup] 3D 标题字 → " + TitleWidthMeters.ToString("F2") + "×"
                + TitleHeightMeters.ToString("F2")
                + "m（云材质字骨+倒角；棋其=机械烤漆 / 乱乚=宝石，斗=字形+两点棋子）"
                + (douBox != null ? "；斗格 x=" + douBox.minX.ToString("F2") + ".."
                    + douBox.maxX.ToString("F2") + " y=" + douBox.minY.ToString("F2") + ".."
                    + douBox.maxY.ToString("F2") : string.Empty));
        }

        /// <summary>
        /// 现读字格 JSON 的标题范围。进 Play 会触发域重载、静态字段清零，
        /// 取景不能吃 Build 时写下的静态值，必须在出图时重新读资产。
        /// </summary>
        public static bool TryGetTitleExtents(out float minX, out float minY, out float maxX, out float maxY)
        {
            minX = minY = maxX = maxY = 0f;
            TextAsset json = AssetDatabase.LoadAssetAtPath<TextAsset>(
                "Assets/Art/Models/SceneKit/PosterTitleLetters.json");
            if (json == null)
                return false;
            TitleLetters data = JsonUtility.FromJson<TitleLetters>(json.text);
            if (data == null)
                return false;
            minX = data.minX;
            minY = data.minY;
            maxX = data.maxX;
            maxY = data.maxY;
            return true;
        }

        static TitleGlyph FindGlyph(TitleLetters data, string name)
        {
            foreach (TitleGlyph glyph in data.glyphs)
            {
                if (glyph.name == name)
                    return glyph;
            }
            return null;
        }

        static Vector3 GlyphPoint(TitleGlyph glyph, float nx, float ny)
        {
            return new Vector3(
                Mathf.Lerp(glyph.minX, glyph.maxX, nx),
                Mathf.Lerp(glyph.minY, glyph.maxY, ny), 0f);
        }

        /// <summary>斗的两点：SimHei 斗字两枚斜点的实际重心，上红下蓝。</summary>
        static void AddTitleCheckers(Transform root, TitleLetters data)
        {
            TitleGlyph dou = FindGlyph(data, "斗");
            if (dou == null)
                return;
            SpawnTitleChecker(root, GlyphPoint(dou, 0.365f, 0.795f), TeamRed, data.cell);
            SpawnTitleChecker(root, GlyphPoint(dou, 0.250f, 0.580f), TeamBlue, data.cell);
        }

        static void SpawnTitleChecker(Transform root, Vector3 localPosition, Color tint, float cell)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CrewPrefabPath);
            if (prefab == null)
                return;

            var piece = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            piece.name = "TitleChecker";
            foreach (MonoBehaviour behaviour in piece.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (behaviour != null)
                    behaviour.enabled = false;
            }
            foreach (Rigidbody body in piece.GetComponentsInChildren<Rigidbody>(true))
            {
                body.useGravity = false;
                body.isKinematic = true;
                Object.DestroyImmediate(body);
            }
            foreach (Collider collider in piece.GetComponentsInChildren<Collider>(true))
                Object.DestroyImmediate(collider);

            // 两枚棋子是斗的两点本身：尺寸对齐被删掉的点画长度（约 0.5m），
            // 不再向游戏内单位身高看齐——它们属于标题，不属于台面上的棋子。
            const float targetHeight = 0.50f;
            piece.transform.SetParent(root, true);
            // 斗的两点笔画向右下斜（≈ +36° 逆时针），棋子按同一轴向斜躺，中心压在该点心；
            // 前移 0.11m 让棋子背面越过字面，不和字网格穿插。
            piece.transform.localRotation = Quaternion.Euler(0f, -8f, 36f);
            // 先转再量：按转完后的投影高度（包围盒 Y 跨度）归一到同一高度，
            // 两枚棋子在画面上才会等高。
            Bounds bounds = ComputeBounds(piece);
            piece.transform.localScale *= targetHeight / Mathf.Max(bounds.size.y, 1e-4f);
            Bounds placed = ComputeBounds(piece);
            piece.transform.position += localPosition - placed.center
                + new Vector3(0f, 0f, -0.11f);
            Debug.Log("[PosterStudioSetup] 棋子投影高 " + ComputeBounds(piece).size.y.ToString("F3")
                + "m → 中心 " + localPosition.ToString("F2"));
            Debug.Log("[PosterStudioSetup] 棋子落位 目标=" + localPosition.ToString("F2")
                + " 实际中心=" + ComputeBounds(piece).center.ToString("F2"));

            // 直接换阵营烤漆材质（MPB 在某些 Body 变体上会被材质默认红盖掉）。
            string crewPath = tint == TeamRed
                ? "Assets/Pixelart/Materials/MechDemo_Crew_Red.mat"
                : "Assets/Pixelart/Materials/MechDemo_Crew_Blue.mat";
            Material crewBody = AssetDatabase.LoadAssetAtPath<Material>(crewPath);
            foreach (Renderer renderer in piece.GetComponentsInChildren<Renderer>(true))
            {
                if (!renderer.name.Contains("Body"))
                    continue;
                if (crewBody != null)
                {
                    renderer.sharedMaterial = crewBody;
                    continue;
                }
                var block = new MaterialPropertyBlock();
                renderer.GetPropertyBlock(block);
                block.SetColor("_BaseColor", tint);
                renderer.SetPropertyBlock(block);
            }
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
