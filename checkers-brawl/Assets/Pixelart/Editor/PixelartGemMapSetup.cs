// ============================================================================
// PixelartGemMapSetup.cs —— 巨宝石金币岛（15 m 标准视角）。
//
// · 岛体 = GemMap.prefab：金币岛核心 + 静态金币壳，整件换成 Sloane 金币材质；
//   表层金币点在 Unity 侧实例化为 Rigidbody + BoxCollider（数量以 GemMap.spots.json 为准）。
// · 巨宝石 = GemMap.prefab 里的 6 颗 9–11 m 墙：标准圆明亮 / 祖母绿阶梯 / 梨形 /
//   马眼 / 枕形 / Asscher，每颗不同宝石材质；底座埋进金币岛，没有外轮廓壳。
// · 中央 = GemSlab.prefab 16 × 10 m，浮在金币场上方 1 m，台面 y=9。
// · 描边：巨宝石/地板/金币/锭 `_NoOutline=1`；单位保留细描边。
// ============================================================================

using System.Collections.Generic;
using System.IO;
using CheckersBrawl.EditorTools.BuildSystem;
using CheckersBrawl.Rendering;
using CheckersBrawl.Rendering.Pixelart;
using CheckersBrawl.SceneArt;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering.Universal;
using MaterialProps = CheckersBrawl.Rendering.RenderGlobals.MaterialProps;

namespace CheckersBrawl.EditorTools
{
    public static class PixelartGemMapSetup
    {
        const string LogTag = "[PixelartGemMap]";
        const string SceneName = "PixelartGemMap";
        const string GemMapPrefabPath = "Assets/Art/Models/SceneKit/GemMap.prefab";
        const string SlabPrefabPath = "Assets/Art/Models/SceneKit/GemSlab.prefab";
        const string SideASlabPrefabPath = "Assets/Art/Models/SceneKit/GemSlabSideA.prefab";
        const string SideBSlabPrefabPath = "Assets/Art/Models/SceneKit/GemSlabSideB.prefab";
        const string SpotsPath = "Assets/Art/Models/SceneKit/GemMap.spots.json";
        const string DitherPath = "Assets/Art/Textures/dither_6.png";
        const string ShadowMaterialPath = "Assets/Art/Materials/Crystal/GemSlab_Shadow.mat";
        const string IngotModelPath = "Assets/Art/Models/SceneKit/GoldIngot.fbx";
        const string WaterRigPath = "Assets/Art/Models/SceneKit/CrystalIsland.prefab";
        const string CaptureDir = "export/crystal-island";

        const int CaptureWidth = 1920;
        const int CaptureHeight = 1080;
        const float VisibleMeters = 15f;
        const float CameraDistance = 30f;
        const float PlateauTop = 6.0f;

        /// <summary>宝石板 16 × 10；浮在金币场上方 1 m，台面 y=9。</summary>
        const float SlabScale = 1.0f;
        const float SlabNativeThickness = 2.0f;
        const float SlabFloat = 1.0f;
        const float SlabTop = PlateauTop + SlabNativeThickness * SlabScale + SlabFloat;

        static readonly Vector3 CameraTarget = new Vector3(0f, 9.6f, 0f);
        static readonly Vector3 OverviewTarget = new Vector3(0f, 8.0f, 0f);

        struct GemTemplate
        {
            public Mesh mesh;
            public Material[] materials;
        }

        [System.Serializable]
        sealed class SpotFile
        {
            public SlabSpot slab;
            public CoinSpot[] coinPhysics;
        }

        [System.Serializable]
        sealed class SlabSpot
        {
            public float x, z, plateauTop, halfX, halfZ;
        }

        [System.Serializable]
        sealed class CoinSpot
        {
            public float x, y, z, yaw;
        }

        [MenuItem("CheckersBrawl/Pixelart/烘焙巨宝石金币岛场景")]
        public static void BuildAll()
        {
            GemMapAssetBaker.BuildAll();
            GemSlabAssetBaker.BuildAll();

            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var root = new GameObject("PixelartGemMap");

            Material gold = EnsureMetal("GemIsland_Gold",
                new Color(1f, 0.84409267f, 0.495283f, 1f), 0.55f);
            Material iron = EnsureMetal("GemIsland_Iron",
                new Color(0.8537736f, 1f, 0.9846329f, 1f), 0.8f);

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(GemMapPrefabPath);
            if (prefab == null)
            {
                Debug.LogError(LogTag + " 找不到 " + GemMapPrefabPath + "（先烘巨宝石金币岛）。");
                return;
            }
            var map = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            map.name = "GemMap";
            map.transform.SetParent(root.transform, false);

            BindCoinIsland(map, gold);
            List<GemTemplate> gemTemplates = BindGemWalls(map);
            InstantiateSlab(root.transform);
            // 四象限空中宝石战斗平台矩阵（围绕 12m 跳跃半径 360° 错落布局，解除单侧偏置）。
            InstantiateSidePlatform(root.transform, SideASlabPrefabPath, "GemSlabSideSW",
                new Vector3(-8.5f, 11.5f, -7.5f), 8f, 6f);
            InstantiateSidePlatform(root.transform, SideBSlabPrefabPath, "GemSlabSideSE",
                new Vector3(8.5f, 12.5f, -7.5f), 6f, 4f);
            InstantiateSidePlatform(root.transform, SideASlabPrefabPath, "GemSlabSideNW",
                new Vector3(-8.5f, 12.0f, 7.5f), 8f, 6f);
            InstantiateSidePlatform(root.transform, SideBSlabPrefabPath, "GemSlabSideNE",
                new Vector3(8.5f, 11.0f, 7.5f), 6f, 4f);
            InstantiateWaterRig(root.transform);
            PlaceCrew(root.transform, shadow: null);
            PlaceProps(root.transform, gold, iron, gemTemplates);
            CreateCoinSeaAndSeabed(root.transform, gold, gemTemplates);
            CreateAirCoinPlatform(root.transform, gold, "AirCoinPlatformNW", new Vector3(-11.5f, 14.0f, 1.5f));
            CreateAirCoinPlatform(root.transform, gold, "AirCoinPlatformSE", new Vector3(11.5f, 13.5f, -1.5f));
            CreateTreasureLights(root.transform);

            Light sun = PixelartStageKit.CreateSunAndAmbient(root.transform, castShadows: true);
            // Sloane 金属 GI 需要环境反射；画面仍是纯色底。
            RenderSettings.skybox = AssetDatabase.GetBuiltinExtraResource<Material>("Default-Skybox.mat");
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.42f, 0.46f, 0.55f, 1f);

            CreateCamera(root.transform, sun);

            string scenePath = BuildScenes.PathOf(SceneName);
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(), scenePath);
            PixelartStageKit.RegisterScene(scenePath, LogTag);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log(LogTag + " 场景完成：" + scenePath);
        }

        // ------------------------------------------------------------------
        // 金币岛 / 巨宝石墙
        // ------------------------------------------------------------------

        static void BindCoinIsland(GameObject map, Material gold)
        {
            int found = 0;
            foreach (MeshRenderer r in map.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!r.gameObject.name.StartsWith("CoinIsland"))
                    continue;
                found++;
                var slots = r.sharedMaterials;
                for (int i = 0; i < slots.Length; i++)
                    slots[i] = gold;
                r.sharedMaterials = slots;

                if (r.gameObject.name.Contains("Core") || r.gameObject.name.Contains("Coins"))
                {
                    var mf = r.GetComponent<MeshFilter>();
                    if (mf != null)
                    {
                        var mc = r.gameObject.AddComponent<MeshCollider>();
                        mc.sharedMesh = mf.sharedMesh;
                    }
                }
            }
            Debug.Log(LogTag + " 金币岛 renderer " + found + " 个（Sloane 金币材质）。");
        }

        static List<GemTemplate> BindGemWalls(GameObject map)
        {
            var templates = new List<GemTemplate>();
            var walls = new List<Transform>();
            foreach (MeshRenderer r in map.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!r.gameObject.name.StartsWith("GemWall_"))
                    continue;
                var mf = r.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null)
                    continue;
                templates.Add(new GemTemplate
                {
                    mesh = mf.sharedMesh,
                    materials = r.sharedMaterials,
                });
                walls.Add(r.transform);
                var mc = r.gameObject.AddComponent<MeshCollider>();
                mc.sharedMesh = mf.sharedMesh;
            }

            // 外环 6 切工巨宝石外推至 R = 24~32m 形成 360° 全景背身。
            for (int i = 0; i < walls.Count; i++)
            {
                Transform t = walls[i];
                float targetRadius = 24.5f + (i % 3) * 3.5f;
                Vector3 p = t.position;
                Vector2 flat = new Vector2(p.x, p.z);
                if (flat.sqrMagnitude < 1e-3f)
                {
                    float angle = i * Mathf.PI * 2f / Mathf.Max(1, walls.Count);
                    flat = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                }
                else
                {
                    flat.Normalize();
                }
                t.position = new Vector3(flat.x * targetRadius, p.y, flat.y * targetRadius);
            }

            Debug.Log(LogTag + " 巨宝石墙 " + templates.Count + " 颗（已外推至 R=24~32m 360° 环景）。");
            return templates;
        }

        static void InstantiateSlab(Transform parent)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SlabPrefabPath);
            if (prefab == null)
            {
                Debug.LogError(LogTag + " 找不到 " + SlabPrefabPath);
                return;
            }
            var slab = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            slab.name = "GemSlab";
            slab.transform.SetParent(parent, false);
            slab.transform.localScale = Vector3.one * SlabScale;
            slab.transform.localPosition = new Vector3(0f, SlabTop, 0f);
            var collider = slab.AddComponent<BoxCollider>();
            collider.center = new Vector3(0f, -1f, 0f);
            collider.size = new Vector3(16f, SlabNativeThickness, 10f);
        }

        /// <summary>
        /// 浮空侧台：prefab 原点在台面顶，位置直接给台面高度；碰撞只覆盖平顶台面。
        /// 长宽是各自台面的实际尺寸，不是把中央板缩放后的尺寸。
        /// </summary>
        static void InstantiateSidePlatform(Transform parent, string prefabPath, string name,
            Vector3 topPosition, float tableWidth, float tableDepth)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefab == null)
            {
                Debug.LogError(LogTag + " 找不到 " + prefabPath + "（先烘宝石板场景件）。");
                return;
            }
            var platform = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            platform.name = name;
            platform.transform.SetParent(parent, false);
            platform.transform.localPosition = topPosition;
            platform.transform.localScale = Vector3.one;
            var collider = platform.AddComponent<BoxCollider>();
            collider.center = new Vector3(0f, -1f, 0f);
            collider.size = new Vector3(tableWidth, SlabNativeThickness, tableDepth);
        }

        /// <summary>
        /// 只借晶体岛的水面/海床质量档：实例化后隐藏沙岛、岛生宝石、岛生小锭；
        /// 保留 Cloud_Sea_Surface / Cloud_Sea_Bed 与根上的水/岛影组件。
        /// </summary>
        static void InstantiateWaterRig(Transform parent)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(WaterRigPath);
            if (prefab == null)
                return;
            var rig = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            rig.name = "SeaRig";
            rig.transform.SetParent(parent, false);
            rig.transform.localPosition = Vector3.zero;

            foreach (MeshRenderer r in rig.GetComponentsInChildren<MeshRenderer>(true))
            {
                string n = r.gameObject.name;
                bool keep = n.Contains("Cloud_Sea_Surface") || n.Contains("Cloud_Sea_Bed");
                if (!keep)
                    r.gameObject.SetActive(false);
            }
        }

        // ------------------------------------------------------------------
        // 单位 / 相机
        // ------------------------------------------------------------------

        static void PlaceCrew(Transform parent, Material shadow)
        {
            Vector2[] spots = new[]
            {
                new Vector2(-3.0f, -1.8f), new Vector2(2.2f, -2.4f),
                new Vector2(3.0f, 1.8f), new Vector2(-2.2f, 2.4f),
            };
            Material crewRed = PixelartStageKit.CrewRed();
            Material crewBlue = PixelartStageKit.CrewBlue();
            Material crewHead = PixelartStageKit.CrewHead();
            for (int i = 0; i < spots.Length; i++)
            {
                var feet = new Vector3(spots[i].x, SlabTop, spots[i].y);
                Vector3 toCenter = CameraTarget - feet;
                toCenter.y = 0f;
                float yaw = Mathf.Atan2(toCenter.x, toCenter.z) * Mathf.Rad2Deg;
                GameObject crew = PixelartStageKit.PlaceCrew(parent, "Crew" + i, feet, yaw,
                    i % 2 == 0 ? crewBlue : crewRed, crewHead, LogTag);
                if (crew != null && shadow != null)
                    AddCrewShadow(crew.transform, shadow);
            }
        }

        /// <summary>
        /// 单位脚下的落地影：宝石板不吃 URP 动态阴影，先给一枚低透明度暗盘。
        /// 影盘挂在角色根下，角色移动时跟着走，不参与描边/物理。
        /// </summary>
        /// <summary>
        /// 场景里所有带 Rigidbody 的物体（金币/锭/碎宝石）统一跑一遍重力，落定后把
        /// 变换写回场景。中央宝石平台与巨宝石墙是静态件，不参与这一步。
        /// </summary>
        static void SettlePhysics()
        {
            PhysicsScene physics = EditorSceneManager.GetActiveScene().GetPhysicsScene();
            for (int i = 0; i < 120; i++)
                physics.Simulate(1f / 60f);
            Physics.SyncTransforms();
            Debug.Log(LogTag + " 物理落定 120 步（金币/锭/碎宝石）。");
        }

        static void AddCrewShadow(Transform crew, Material shadow)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = "CrewShadow";
            go.transform.SetParent(crew, false);
            // 抬高到散落币面之上：板面本身被金币/金堆盖住时，影子仍能读出来。
            go.transform.localPosition = new Vector3(0f, 0.07f, 0f);
            go.transform.localScale = new Vector3(1.0f, 0.004f, 1.0f);
            var collider = go.GetComponent<Collider>();
            if (collider != null)
                Object.DestroyImmediate(collider);
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = shadow;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        static void CreateCamera(Transform parent, Light sun)
        {
            var camGo = new GameObject("PixelartGemMapCamera");
            camGo.tag = "MainCamera";
            camGo.transform.SetParent(parent, false);
            Vector3 direction = PixelartPilotScene.CameraDirection(
                PixelartPilotScene.PitchDegrees, PixelartPilotScene.AzimuthDegrees);
            camGo.transform.position = CameraTarget + direction * CameraDistance;
            camGo.transform.LookAt(CameraTarget);

            var camera = camGo.AddComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = VisibleMeters * 0.5f;
            camera.nearClipPlane = PixelartStageKit.DebugCameraNearClip;
            camera.farClipPlane = PixelartStageKit.DebugCameraFarClip;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = PixelartStageKit.Hex("0A0F1C");
            camGo.AddComponent<AudioListener>();

            var rig = camGo.AddComponent<PixelartCameraRig>();
            rig.pixelScale = PixelartPilotScene.PixelScale;
            rig.sun = sun;
            rig.runInEditMode = true;
            PixelartStageKit.AttachDebugOrbit(camGo, CameraTarget);
        }

        // ------------------------------------------------------------------
        // 宝藏
        // ------------------------------------------------------------------

        static Mesh LoadIngotMesh()
        {
            Object[] assets = AssetDatabase.LoadAllAssetsAtPath(IngotModelPath);
            Mesh best = null;
            for (int i = 0; i < assets.Length; i++)
            {
                if (assets[i] is Mesh mesh && (best == null || mesh.vertexCount > best.vertexCount))
                    best = mesh;
            }
            if (best == null)
                Debug.LogError(LogTag + " 找不到金锭网格：" + IngotModelPath);
            return best;
        }

        static void AddIngot(Transform parent, Mesh mesh, Material mat, Vector3 groundPos,
            float yaw, float scale)
        {
            if (mesh == null)
                return;
            var go = new GameObject("Ingot");
            go.transform.SetParent(parent, false);
            go.transform.position = groundPos;
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            go.transform.localScale = Vector3.one * scale;
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            var materials = new Material[Mathf.Max(1, mesh.subMeshCount)];
            for (int i = 0; i < materials.Length; i++)
                materials[i] = mat;
            mr.sharedMaterials = materials;
            go.transform.position += new Vector3(0f, groundPos.y - mr.bounds.min.y + 0.002f, 0f);
        }

        static Material EnsureMetal(string name, Color baseColor, float normalEdgeThreshold)
        {
            string path = "Assets/Art/Materials/Crystal/" + name + ".mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader shader = Shader.Find("CheckersBrawl/PixelMetal");
            if (shader == null)
            {
                Debug.LogWarning(LogTag + " 找不到 PixelMetal shader");
                return null;
            }
            if (mat == null)
            {
                mat = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.shader = shader;
            mat.SetColor(MaterialProps.BaseColor, baseColor);
            mat.SetFloat("_DiffuseDitherStrength", 0.038f);
            mat.SetFloat("_MainLightLevel", 4f);
            mat.SetFloat(MaterialProps.Smoothness, 1f);
            mat.SetFloat(MaterialProps.Metallic, 0.8f);
            mat.SetFloat("_NormalEdgeThreshold", normalEdgeThreshold);
            mat.SetFloat("_EdgeLevel", 1f);
            mat.SetFloat(MaterialProps.NoOutline, 1f);
            mat.SetColor(MaterialProps.RimLightColor, new Color(0.58431375f, 0.57727283f, 0.41176468f, 1f));

            Texture2D dither = AssetDatabase.LoadAssetAtPath<Texture2D>(DitherPath);
            if (dither != null)
            {
                mat.SetTexture("_DiffuseDitherPalette", dither);
                mat.SetTextureScale("_DiffuseDitherPalette", new Vector2(16f, 16f));
            }
            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static void PlaceProps(Transform parent, Material gold, Material iron,
            List<GemTemplate> gems)
        {
            Mesh ingot = LoadIngotMesh();

            // 仅保留标志性金/铁锭堆叠（静态低 DrawCall；板面/水域散币已整体迁移至 CoinSeaInstanced GPU Instancing）。
            AddIngot(parent, ingot, gold, new Vector3(-3.2f, SlabTop, 0f), 70f, 2.2f);
            AddIngot(parent, ingot, gold, new Vector3(-3.2f, SlabTop + 0.69f, 0f), 40f, 1.9f);
            AddIngot(parent, ingot, gold, new Vector3(0.7f, SlabTop, 2.6f), 15f, 2.2f);
            AddIngot(parent, ingot, iron, new Vector3(3.3f, SlabTop, 0.3f), 25f, 2.2f);
            AddIngot(parent, ingot, iron, new Vector3(3.3f, SlabTop + 0.69f, 0.3f), 60f, 1.9f);
            AddIngot(parent, ingot, iron, new Vector3(0f, SlabTop, -2.6f), 40f, 2.2f);
            AddIngot(parent, ingot, gold, new Vector3(5.6f, SlabTop, 3.6f), -30f, 2.0f);
            AddIngot(parent, ingot, iron, new Vector3(5.8f, SlabTop, 1.2f), 20f, 2.0f);
            AddIngot(parent, ingot, iron, new Vector3(4.4f, SlabTop, -3.4f), 60f, 2.0f);

            Debug.Log(LogTag + " 宝藏：金/铁锭 9（零常驻散币刚体）。");
        }

        static void CreateTreasureLights(Transform parent)
        {
            // 移除 10 盏冗余无影点光，仅保留 1 盏面向金属与金币的暖色方向补光，配合主太阳真阴影控帧率。
            var fillGo = new GameObject("CoinFillLight");
            fillGo.transform.SetParent(parent, false);
            Vector3 toLight = new Vector3(0.30f, 0.80f, 0.50f).normalized;
            fillGo.transform.rotation = Quaternion.LookRotation(-toLight);
            var fill = fillGo.AddComponent<Light>();
            fill.type = LightType.Directional;
            fill.color = new Color(1f, 0.90f, 0.75f, 1f);
            fill.intensity = 0.85f;
            fill.shadows = LightShadows.None;
        }

        // ------------------------------------------------------------------
        // 中低层流动变密度金币碎宝海 + 底层宝石彩色焦散海底
        // ------------------------------------------------------------------

        static void CreateCoinSeaAndSeabed(Transform parent, Material gold, List<GemTemplate> gems)
        {
            // 1) GPU Instancing 流动变密度金币碎宝海（与 SeaRig 半透明水同高交织，约 2~3 DrawCall）。
            var seaGo = new GameObject("CoinSeaInstanced");
            seaGo.transform.SetParent(parent, false);
            seaGo.transform.localPosition = Vector3.zero;

            Mesh coinMesh = Resources.GetBuiltinResource<Mesh>("Cylinder.fbx");
            Mesh gemMesh = gems.Count > 0 ? gems[0].mesh : null;
            Material gemMat = (gems.Count > 0 && gems[0].materials != null && gems[0].materials.Length > 0)
                ? gems[0].materials[0]
                : null;
            if (gemMat != null)
            {
                gemMat.enableInstancing = true;
                EditorUtility.SetDirty(gemMat);
            }

            var coinSea = seaGo.AddComponent<CoinSeaInstanced>();
            coinSea.Configure(
                coinMesh, gold, gemMesh, gemMat,
                seaBaseY: 0.35f, minRadius: 6.5f, maxRadius: 25.5f,
                coins: 1500, gems: 200);

            // 2) 底层海底（y = -4.5m）+ 外环巨宝石与空中宝石台解析彩色焦散投影。
            Shader causticShader = Shader.Find("CheckersBrawl/PixelGemCausticSeabed");
            if (causticShader != null)
            {
                const string matPath = "Assets/Art/Materials/Crystal/GemCaustic_Seabed.mat";
                Material seabedMat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                if (seabedMat == null)
                {
                    seabedMat = new Material(causticShader);
                    AssetDatabase.CreateAsset(seabedMat, matPath);
                }
                else
                {
                    seabedMat.shader = causticShader;
                }
                seabedMat.SetFloat("_NoOutline", 1f);
                EditorUtility.SetDirty(seabedMat);

                var bedGo = GameObject.CreatePrimitive(PrimitiveType.Quad);
                bedGo.name = "GemCausticSeabed";
                bedGo.transform.SetParent(parent, false);
                bedGo.transform.localPosition = new Vector3(0f, -4.5f, 0f);
                bedGo.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                bedGo.transform.localScale = new Vector3(96f, 96f, 1f);
                var col = bedGo.GetComponent<Collider>();
                if (col != null)
                    Object.DestroyImmediate(col);
                var mr = bedGo.GetComponent<MeshRenderer>();
                mr.sharedMaterial = seabedMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = true;
            }
            else
            {
                Debug.LogWarning(LogTag + " 未找到 CheckersBrawl/PixelGemCausticSeabed 着色器。");
            }

            Debug.Log(LogTag + " 已挂载流动金币海（GPU Instancing 1500 币 + 200 碎宝）与 y=-4.5m 彩色焦散海底。");
        }

        /// <summary>
        /// 空中金币平台：一层金币铺成的圆盘 + 外圈倾角翻滚散币。圆盘有碰撞面可站，
        /// 金币本身只做视觉；落上单位时由 CoinPlatformFloat 起波并托着单位上下浮。
        /// </summary>
        static void CreateAirCoinPlatform(Transform parent, Material gold, string platformName, Vector3 top)
        {
            var platform = new GameObject(platformName);
            platform.transform.SetParent(parent, false);
            platform.transform.position = top;
            var body = platform.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            var collider = platform.AddComponent<BoxCollider>();
            collider.center = new Vector3(0f, -0.17f, 0f);
            collider.size = new Vector3(3.8f, 0.4f, 3.8f);
            platform.AddComponent<CoinPlatformFloat>();

            const int count = 90;
            for (int i = 0; i < count; i++)
            {
                float a = i * 2.399963f;
                float r = 1.75f * Mathf.Sqrt((i + 0.5f) / count);
                var local = new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
                GameObject coin = CreateCoinVisual(platform.transform, gold, local, i * 47f);
                coin.AddComponent<SpinningCoin>().Configure(14f + (i % 3) * 3f, 0f, tilt: 7f);
            }

            const int decor = 24;
            for (int i = 0; i < decor; i++)
            {
                float a = i * 2.399963f + 0.4f;
                float r = 2.4f + 1.8f * Mathf.Sqrt((i + 0.5f) / decor);
                float h = Mathf.Repeat(Mathf.Sin(i * 12.9898f) * 43758.5453f, 1f);
                var p = top + new Vector3(Mathf.Cos(a) * r, -0.6f + 1.6f * h, Mathf.Sin(a) * r);
                GameObject coin = CreateCoinVisual(parent, gold, p, i * 53f);
                coin.AddComponent<SpinningCoin>().Configure(32f + (i % 4) * 6f, 0.04f, tilt: 42f);
            }

            Debug.Log(LogTag + " 空中金币平台 " + platformName + "：90 枚成盘 + 24 枚倾角翻滚散币。");
        }

        static GameObject CreateCoinVisual(Transform parent, Material gold, Vector3 localPosition, float yaw)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = "AirCoin";
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            go.transform.localScale = new Vector3(0.42f, 0.03f, 0.42f);
            var collider = go.GetComponent<Collider>();
            if (collider != null)
                Object.DestroyImmediate(collider);
            go.GetComponent<MeshRenderer>().sharedMaterial = gold;
            return go;
        }

        // ------------------------------------------------------------------
        // 出图
        // ------------------------------------------------------------------

        public static void CaptureFromCommandLine()
        {
            Camera camera = OpenSceneCamera();
            if (camera == null)
                return;
            ApplyPostLineRenderer(camera);
            RenderAndSave(camera, "gem-map-15m");
        }

        /// <summary>大范围总览：看金币岛在水里的完整轮廓和 6 面巨宝石墙。</summary>
        public static void CaptureOverviewFromCommandLine()
        {
            Camera camera = OpenSceneCamera();
            if (camera == null)
                return;
            ApplyPostLineRenderer(camera);

            camera.transform.position = OverviewTarget
                + PixelartPilotScene.CameraDirection(
                    PixelartPilotScene.PitchDegrees, PixelartPilotScene.AzimuthDegrees)
                * CameraDistance;
            camera.transform.LookAt(OverviewTarget);
            camera.orthographicSize = 24f;
            RenderAndSave(camera, "gem-map-overview");
        }

        /// <summary>空中金币平台特写：验证 90 枚成盘 + 24 枚散币的可见性。</summary>
        public static void CaptureAirPlatformFromCommandLine()
        {
            Camera camera = OpenSceneCamera();
            if (camera == null)
                return;
            ApplyPostLineRenderer(camera);

            var target = new Vector3(-8f, 14.5f, 5f);
            camera.transform.position = target
                + PixelartPilotScene.CameraDirection(
                    PixelartPilotScene.PitchDegrees, PixelartPilotScene.AzimuthDegrees)
                * 14f;
            camera.transform.LookAt(target);
            camera.orthographicSize = 5f;
            RenderAndSave(camera, "gem-map-air");
        }

        static Camera OpenSceneCamera()
        {
            string scenePath = BuildScenes.PathOf(SceneName);
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(scenePath) == null)
            {
                Debug.LogError(LogTag + " 场景不存在：" + scenePath + "（先跑 BuildAll）。");
                EditorApplication.Exit(1);
                return null;
            }
            EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            Camera camera = Camera.main;
            if (camera == null)
            {
                Debug.LogError(LogTag + " 场景里找不到 MainCamera。");
                EditorApplication.Exit(1);
                return null;
            }
            return camera;
        }

        static void RenderAndSave(Camera camera, string prefix)
        {
            RenderTexture rt = RenderTexture.GetTemporary(CaptureWidth, CaptureHeight, 24,
                RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Texture2D snapshot = null;
            try
            {
                for (int pass = 0; pass < 2; pass++)
                {
                    var request = new UniversalRenderPipeline.SingleCameraRequest { destination = rt };
                    RenderPipeline.SubmitRenderRequest(camera, request);
                    if (pass == 0)
                        continue;
                    RenderTexture.active = rt;
                    snapshot = new Texture2D(CaptureWidth, CaptureHeight, TextureFormat.RGBA32, false);
                    snapshot.ReadPixels(new Rect(0, 0, CaptureWidth, CaptureHeight), 0, 0);
                    snapshot.Apply();
                    RenderTexture.active = null;
                }
            }
            finally
            {
                RenderTexture.ReleaseTemporary(rt);
            }

            string folder = Path.Combine(RepositoryRoot(), CaptureDir);
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder,
                prefix + "-" + System.DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".png");
            File.WriteAllBytes(path, snapshot.EncodeToPNG());
            Object.DestroyImmediate(snapshot);
            Debug.Log(LogTag + " 出图完成：" + path);
            EditorApplication.Exit(0);
        }

        static void ApplyPostLineRenderer(Camera camera)
        {
            UniversalRenderPipelineAsset asset = QualitySettings.renderPipeline as UniversalRenderPipelineAsset
                ?? GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (asset == null)
                return;
            var field = typeof(UniversalRenderPipelineAsset).GetField(
                "m_RendererDataList",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            if (field == null || !(field.GetValue(asset) is ScriptableRendererData[] list))
                return;
            for (int i = 0; i < list.Length; i++)
            {
                if (list[i] != null && list[i].name == RenderGlobals.PostLineRendererName)
                {
                    camera.GetUniversalAdditionalCameraData().SetRenderer(i);
                    return;
                }
            }
        }

        static string RepositoryRoot()
        {
            return Directory.GetParent(Application.dataPath).Parent.FullName;
        }
    }
}
