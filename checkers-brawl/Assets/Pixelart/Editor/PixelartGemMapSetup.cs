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
            // 两块浮空侧台：与中央同一切工/材质，只改台面长宽；高度错开，实机自由镜头可绕到背面。
            InstantiateSidePlatform(root.transform, SideASlabPrefabPath, "GemSlabSideA",
                new Vector3(-7f, 12f, -8f), 8f, 6f);
            InstantiateSidePlatform(root.transform, SideBSlabPrefabPath, "GemSlabSideB",
                new Vector3(7f, 13f, -8f), 6f, 4f);
            InstantiateWaterRig(root.transform);
            PlaceCrew(root.transform, EnsureShadow());
            PlaceProps(root.transform, gold, iron, gemTemplates);
            SpawnPhysicsCoins(root.transform, gold);
            SpawnGroundGems(root.transform, gemTemplates);
            CreateAirCoinPlatform(root.transform, gold, new Vector3(-8f, 14.5f, 5f));
            CreateTreasureLights(root.transform);

            Light sun = PixelartStageKit.CreateSunAndAmbient(root.transform, castShadows: true);
            // Sloane 金属 GI 需要环境反射；画面仍是纯色底。
            RenderSettings.skybox = AssetDatabase.GetBuiltinExtraResource<Material>("Default-Skybox.mat");
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.42f, 0.46f, 0.55f, 1f);

            CreateCamera(root.transform, sun);
            SettlePhysics();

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
                var mc = r.gameObject.AddComponent<MeshCollider>();
                mc.sharedMesh = mf.sharedMesh;
            }
            Debug.Log(LogTag + " 巨宝石墙 " + templates.Count + " 颗。");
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
            go.transform.position += new Vector3(0f, groundPos.y - mr.bounds.min.y + 0.005f, 0f);
            var bc = go.AddComponent<BoxCollider>();
            bc.center = mesh.bounds.center;
            bc.size = mesh.bounds.size;
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 8f * scale;
        }

        static void AddCoin(Transform parent, Material gold, Vector3 pos, float yaw)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = "Coin";
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            // 同一层内给一点斜度：平躺的币顶面是连续的金色面，加斜度后才读得出是一枚枚币。
            float tiltX = Mathf.Sin(pos.x * 12.9898f + pos.z * 78.233f) * 0.06f;
            float tiltZ = Mathf.Cos(pos.x * 39.346f + pos.z * 11.135f) * 0.06f;
            go.transform.rotation = Quaternion.Euler(tiltX, yaw, tiltZ);
            go.transform.localScale = new Vector3(0.4f, 0.03f, 0.4f);
            var old = go.GetComponent<Collider>();
            if (old != null)
                Object.DestroyImmediate(old);
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = gold;
            var bc = go.AddComponent<BoxCollider>();
            bc.size = new Vector3(1f, 2f, 1f);
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 0.2f;
        }

        /// <summary>小宝石 = 巨宝石完整网格等比缩到 0.12–0.20 m；父轴心避免绕世界原点甩走。</summary>
        static void AddTinyGem(Transform parent, GemTemplate gem, Vector3 position,
            float height, float yaw)
        {
            if (gem.mesh == null)
                return;
            Bounds local = gem.mesh.bounds;
            float scale = height / Mathf.Max(local.size.y, 1e-4f);
            var pivot = new GameObject("TinyGem");
            pivot.transform.SetParent(parent, false);
            pivot.transform.position = new Vector3(position.x,
                position.y + local.extents.y * scale, position.z);
            pivot.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            var go = new GameObject("Mesh");
            go.transform.SetParent(pivot.transform, false);
            go.transform.localPosition = -local.center * scale;
            go.transform.localScale = Vector3.one * scale;
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = gem.mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = gem.materials;
            var mc = go.AddComponent<MeshCollider>();
            mc.sharedMesh = gem.mesh;
            mc.convex = true;
            var rb = pivot.AddComponent<Rigidbody>();
            rb.mass = 0.15f;
        }

        static Material EnsureShadow()
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(ShadowMaterialPath);
            Shader shader = Shader.Find("CheckersBrawl/PostLineTransparent");
            if (shader == null)
            {
                Debug.LogWarning(LogTag + " 找不到 PostLineTransparent shader，单位落地影未生成。");
                return null;
            }
            if (mat == null)
            {
                mat = new Material(shader) { name = "GemSlab_Shadow" };
                AssetDatabase.CreateAsset(mat, ShadowMaterialPath);
            }
            mat.shader = shader;
            mat.SetColor(MaterialProps.BaseColor, new Color(0f, 0f, 0f, 0.45f));
            mat.SetFloat("_ZTest", 4f);
            mat.renderQueue = 3000;
            EditorUtility.SetDirty(mat);
            return mat;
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
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static void PlaceProps(Transform parent, Material gold, Material iron,
            List<GemTemplate> gems)
        {
            Mesh ingot = LoadIngotMesh();

            // 全部平放/堆叠，不做单角支撑；两块小锭叠在大锭上。
            AddIngot(parent, ingot, gold, new Vector3(-3.2f, SlabTop, 0f), 70f, 2.2f);
            AddIngot(parent, ingot, gold, new Vector3(-3.2f, SlabTop + 0.69f, 0f), 40f, 1.9f);
            AddIngot(parent, ingot, gold, new Vector3(0.7f, SlabTop, 2.6f), 15f, 2.2f);
            AddIngot(parent, ingot, iron, new Vector3(3.3f, SlabTop, 0.3f), 25f, 2.2f);
            AddIngot(parent, ingot, iron, new Vector3(3.3f, SlabTop + 0.69f, 0.3f), 60f, 1.9f);
            AddIngot(parent, ingot, iron, new Vector3(0f, SlabTop, -2.6f), 40f, 2.2f);

            // 板面金币堆：2,100 枚，直径 0.4 m。
            // 用连续锥形堆，不用逐层圆盘：逐层会叠出一圈圈“年轮”，俯视像金币蛋糕。
            Vector3 heap = new Vector3(0.2f, SlabTop, 0.3f);
            for (int i = 0; i < 2100; i++)
            {
                float u = Mathf.Repeat(Mathf.Sin(i * 12.9898f) * 43758.5453f, 1f);
                float r = 3.2f * Mathf.Sqrt(u);
                float a = i * 2.399963f + (u - 0.5f) * 0.35f;
                float h = Mathf.Repeat(Mathf.Sin(i * 78.233f) * 12345.678f, 1f);
                float y = 0.032f + (1f - r / 3.2f) * 0.82f + h * 0.055f;
                Vector3 pos = heap + new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r);
                AddCoin(parent, gold, pos, (i * 37f) % 360f);
            }
            for (int i = 0; i < 300; i++)
            {
                float a = i * 2.399963f + 0.7f;
                float r = 3.2f + 1.5f * Mathf.Sqrt((i + 0.5f) / 300f);
                Vector3 pos = heap + new Vector3(
                    Mathf.Cos(a) * r, 0.032f, Mathf.Sin(a) * r);
                AddCoin(parent, gold, pos, (i * 53f) % 360f);
            }

            // 板面右侧第二堆：避免 16×10 台面右半空成一块黑板；避开右前单位站位。
            Vector3 heap2 = new Vector3(5.4f, SlabTop, -2.6f);
            for (int i = 0; i < 600; i++)
            {
                float u = Mathf.Repeat(Mathf.Sin(i * 21.17f + 3.3f) * 27518.31f, 1f);
                float r = 1.5f * Mathf.Sqrt(u);
                float a = i * 2.399963f + (u - 0.5f) * 0.30f;
                float h = Mathf.Repeat(Mathf.Sin(i * 45.31f + 1.7f) * 9876.54f, 1f);
                float y = 0.032f + (1f - r / 1.5f) * 0.40f + h * 0.04f;
                Vector3 pos = heap2 + new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r);
                AddCoin(parent, gold, pos, (i * 43f) % 360f);
            }
            AddIngot(parent, ingot, gold, new Vector3(5.6f, SlabTop, 3.6f), -30f, 2.0f);
            AddIngot(parent, ingot, iron, new Vector3(5.8f, SlabTop, 1.2f), 20f, 2.0f);
            AddIngot(parent, ingot, iron, new Vector3(4.4f, SlabTop, -3.4f), 60f, 2.0f);

            if (gems.Count > 0)
            {
                for (int i = 0; i < 60; i++)
                {
                    GemTemplate gem = gems[i % gems.Count];
                    float a = i * 2.399963f;
                    float r = 2.0f * Mathf.Sqrt(((i % 60) + 0.5f) / 60f);
                    Vector3 pos = heap + new Vector3(
                        Mathf.Cos(a) * r, 0.12f + 0.015f * (i % 5), Mathf.Sin(a) * r);
                    AddTinyGem(parent, gem, pos, 0.28f + 0.04f * (i % 4), i * 31f);
                }
            }
            Debug.Log(LogTag + " 宝藏：金/铁锭 9、金币 3,000、小宝石 60");
        }

        static void CreateTreasureLights(Transform parent)
        {
            float y = SlabTop + 3.0f;
            AddPointLight(parent, new Vector3(3.4f, y, 2.6f),
                new Color(1f, 0.7836895f, 0f, 1f), 10f, 14f);
            AddPointLight(parent, new Vector3(-3.8f, y - 0.6f, 2.2f),
                new Color(0.9150943f, 0.7028508f, 0.5913581f, 1f), 9f, 14f);
            AddPointLight(parent, new Vector3(0f, y + 1.0f, 0.6f),
                new Color(1f, 0.92323875f, 0f, 1f), 8f, 16f);
            AddPointLight(parent, new Vector3(2.6f, y - 1.0f, -2.6f),
                new Color(1f, 0.55f, 0.2f, 1f), 8f, 12f);
            AddPointLight(parent, new Vector3(-2.6f, y - 1.0f, -2.0f),
                new Color(1f, 0.86f, 0.45f, 1f), 7f, 12f);
            // 金币岛外圈补几盏，币面才有大片闪点，不是一整块暗金。
            AddPointLight(parent, new Vector3(8.5f, SlabTop + 2.0f, 7.5f),
                new Color(1f, 0.80f, 0.25f, 1f), 9f, 20f);
            AddPointLight(parent, new Vector3(-8.5f, SlabTop + 2.0f, -7.0f),
                new Color(0.92f, 0.72f, 0.58f, 1f), 9f, 20f);
            AddPointLight(parent, new Vector3(-7.0f, SlabTop + 1.5f, 9.0f),
                new Color(1f, 0.90f, 0.55f, 1f), 8f, 18f);
            AddPointLight(parent, new Vector3(10.5f, SlabTop + 1.0f, -9.0f),
                new Color(1f, 0.84f, 0.40f, 1f), 12f, 24f);
            AddPointLight(parent, new Vector3(-10.5f, SlabTop + 1.0f, 8.0f),
                new Color(1f, 0.92f, 0.62f, 1f), 12f, 24f);

            // 只给 PixelMetal（金币岛/锭）的暖色方向补光：巨宝石/单位不吃额外光。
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

        static void AddPointLight(Transform parent, Vector3 position, Color color,
            float intensity, float range)
        {
            var go = new GameObject("TreasureLight");
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            var light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = color;
            light.intensity = intensity;
            light.range = range;
            light.shadows = LightShadows.None;
        }

        // ------------------------------------------------------------------
        // 表层物理金币
        // ------------------------------------------------------------------

        static void SpawnPhysicsCoins(Transform parent, Material gold)
        {
            if (!File.Exists(SpotsPath))
            {
                Debug.LogWarning(LogTag + " 缺 " + SpotsPath + "，物理金币未生成。");
                return;
            }

            var json = JsonUtility.FromJson<SpotFile>(File.ReadAllText(SpotsPath));
            if (json == null || json.coinPhysics == null)
                return;

            for (int i = 0; i < json.coinPhysics.Length; i++)
            {
                CoinSpot spot = json.coinPhysics[i];
                // Blender Z-up (x, y, z) → Unity (x, z, y)
                var pos = new Vector3(spot.x, spot.z + 0.04f, spot.y);
                var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                go.name = "LooseCoin";
                go.transform.SetParent(parent, false);
                go.transform.position = pos;
                float tiltX = Mathf.Sin(i * 12.9898f) * 0.22f;
                float tiltZ = Mathf.Cos(i * 78.233f) * 0.22f;
                go.transform.rotation = Quaternion.Euler(tiltX,
                    spot.yaw * Mathf.Rad2Deg, tiltZ);
                go.transform.localScale = new Vector3(0.44f, 0.035f, 0.44f);
                var old = go.GetComponent<Collider>();
                if (old != null)
                    Object.DestroyImmediate(old);
                go.GetComponent<MeshRenderer>().sharedMaterial = gold;
                var bc = go.AddComponent<BoxCollider>();
                bc.size = new Vector3(1f, 2f, 1f);
                var rb = go.AddComponent<Rigidbody>();
                rb.mass = 0.4f;
            }
            Debug.Log(LogTag + " 物理表层金币 " + json.coinPhysics.Length + " 枚。");
        }

        /// <summary>
        /// 岛面碎宝石：从物理金币点里隔点取位，把巨宝石网格等比缩到 0.30–0.45 m，
        /// 混在金币里。每个都带 Rigidbody + 凸 MeshCollider，和金币一样受重力。
        /// </summary>
        static void SpawnGroundGems(Transform parent, List<GemTemplate> gems)
        {
            if (gems.Count == 0 || !File.Exists(SpotsPath))
                return;
            var json = JsonUtility.FromJson<SpotFile>(File.ReadAllText(SpotsPath));
            if (json == null || json.coinPhysics == null)
                return;

            int spawned = 0;
            for (int i = 0; i < json.coinPhysics.Length && spawned < 120; i += 9)
            {
                CoinSpot spot = json.coinPhysics[i];
                var pos = new Vector3(spot.x, spot.z + 0.10f, spot.y);
                float height = 0.30f + 0.05f * (i % 4);
                AddTinyGem(parent, gems[i % gems.Count], pos, height, i * 47f);
                spawned++;
            }
            Debug.Log(LogTag + " 岛面碎宝石 " + spawned + " 颗（Rigidbody + 凸 MeshCollider）。");
        }

        /// <summary>
        /// 空中金币平台：一层金币铺成的圆盘 + 外圈散币。圆盘有碰撞面可站，
        /// 金币本身只做视觉；落上单位时由 CoinPlatformFloat 起波并托着单位上下浮。
        /// </summary>
        static void CreateAirCoinPlatform(Transform parent, Material gold, Vector3 top)
        {
            var platform = new GameObject("AirCoinPlatform");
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
                coin.AddComponent<SpinningCoin>().Configure(10f + (i % 3) * 2f, 0f);
            }

            const int decor = 24;
            for (int i = 0; i < decor; i++)
            {
                float a = i * 2.399963f + 0.4f;
                float r = 2.4f + 1.8f * Mathf.Sqrt((i + 0.5f) / decor);
                float h = Mathf.Repeat(Mathf.Sin(i * 12.9898f) * 43758.5453f, 1f);
                var p = top + new Vector3(Mathf.Cos(a) * r, -0.6f + 1.6f * h, Mathf.Sin(a) * r);
                GameObject coin = CreateCoinVisual(parent, gold, p, i * 53f);
                coin.AddComponent<SpinningCoin>().Configure(14f + (i % 4) * 2f, 0.035f);
            }

            Debug.Log(LogTag + " 空中金币平台：90 枚成盘 + 24 枚散币。");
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
