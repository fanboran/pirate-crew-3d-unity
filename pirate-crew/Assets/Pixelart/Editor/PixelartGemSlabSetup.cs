// ============================================================================
// PixelartGemSlabSetup.cs —— 晶体岛上的宝石板宝藏场景。
//
// 【场景构成】
//   · 底座 = CrystalIsland.prefab 整件（沙岛 + 云海同族水面/海床 + 14 颗完整标准
//     切工宝石：6 颗 3.6–4.8 m、8 颗 2.5–3.2 m）。宝石不再拆 body 子网格、不再
//     非等比拉伸——完整网格/棱线/外轮廓一起用，切工不变形。
//   · 中央 = GemSlab.prefab（祖母绿式倒角宝石板）：整体等比 0.625 放到 10 × 6.25 m，
//     底面落在岛顶 y=1.0，台面 y=2.25；单位与宝藏站在台面上。
//   · 落在板底下的岛生宝石：沿径向挪到板外圈（完整对象整体平移），不删除、不缩放。
//   · 宝藏：Sloane GoldIngot 网格 + Gold/Silver 材质 + 900 枚金币 + 小宝石。
//
// 【为什么不用 body 子网格】CrystalIsland 的每颗宝石是 body + 棱线 + 外轮廓三层；
//   只抠 body 再非等比缩放会同时丢掉棱线/轮廓、破坏切工比例——这正是上一版“畸形
//   宝石”的来源。本文件只允许**完整对象整体平移**，以及小宝石的**等比**缩小。
// ============================================================================

using System.Collections.Generic;
using System.IO;
using PirateCrew.EditorTools.BuildSystem;
using PirateCrew.Rendering;
using PirateCrew.Rendering.Pixelart;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace PirateCrew.EditorTools
{
    public static class PixelartGemSlabSetup
    {
        const string LogTag = "[PixelartGemSlab]";
        const string SceneName = "PixelartGemSlab";
        const string PrefabPath = "Assets/Art/Models/SceneKit/GemSlab.prefab";
        const string IslandPrefabPath = "Assets/Art/Models/SceneKit/CrystalIsland.prefab";
        const string DitherPath = "Assets/Art/Textures/dither_6.png";
        const string IngotModelPath = "Assets/Art/Models/SceneKit/GoldIngot.fbx";
        const string CaptureDir = "export/crystal-island";

        const int CaptureWidth = 1920;
        const int CaptureHeight = 1080;
        const float VisibleMeters = 22.5f;
        const float CameraDistance = 30f;

        /// <summary>岛顶高度 / 岛心 Z（CrystalIsland.spots.json）。</summary>
        const float IslandTop = 1.0f;
        const float IslandCenterZ = 1.0f;

        /// <summary>宝石板整体等比：16 × 10 m → 10 × 6.25 m，厚度 2.0 → 1.25 m。</summary>
        const float SlabScale = 0.625f;
        const float SlabNativeThickness = 2.0f;
        const float SlabTop = IslandTop + SlabNativeThickness * SlabScale;
        const float SlabHalfX = 8.0f * SlabScale;
        const float SlabHalfZ = 5.0f * SlabScale;

        static readonly Vector3 CameraTarget = new Vector3(0f, 2.6f, IslandCenterZ);

        struct GemTemplate
        {
            public Mesh mesh;
            public Material[] materials;
        }

        [MenuItem("PirateCrew/Pixelart/烘焙宝石板试点场景")]
        public static void BuildAll()
        {
            GemSlabAssetBaker.BuildAll();

            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var root = new GameObject("PixelartGemSlab");

            GameObject island = InstantiateIsland(root.transform);
            if (island == null)
                return;

            List<GemTemplate> gemTemplates = RelocateIslandGems(island.transform);
            GameObject slab = InstantiateSlab(root.transform);
            if (slab == null)
                return;

            PlaceCrew(root.transform);
            PlaceProps(root.transform, gemTemplates);
            CreateTreasureLights(root.transform);

            Light sun = PixelartStageKit.CreateSunAndAmbient(root.transform, castShadows: true);

            // 金属 GI 需要环境反射：画面仍是纯色底，但 unity_SpecCube0 有天空可采。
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
        // 晶体岛：整件实例 + 岛生宝石挪位
        // ------------------------------------------------------------------

        static GameObject InstantiateIsland(Transform parent)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(IslandPrefabPath);
            if (prefab == null)
            {
                Debug.LogError(LogTag + " 找不到晶体岛 " + IslandPrefabPath
                    + "（先跑 PirateCrew/烘焙/晶体岛场景件）。");
                return null;
            }

            var island = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            island.name = "CrystalIsland";
            island.transform.SetParent(parent, false);
            island.transform.localPosition = Vector3.zero;

            // 岛自带的 0.8 m 小锭会与台面上的参考金锭重复，隐藏即可；不删资产。
            foreach (MeshRenderer r in island.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r.gameObject.name.Contains("GoldIngots")
                    || r.gameObject.name.Contains("IronIngots"))
                    r.gameObject.SetActive(false);
            }
            return island;
        }

        /// <summary>
        /// 把压在宝石板底面下的岛生宝石沿径向移到板外圈：
        /// 只平移完整对象，不缩放、不拆网格；切工与棱线/外轮廓保持原样。
        /// 返回完整宝石的网格/材质模板，供台面上的小宝石等比缩小复用。
        /// </summary>
        static List<GemTemplate> RelocateIslandGems(Transform island)
        {
            var templates = new List<GemTemplate>();
            var gems = new List<MeshRenderer>();
            foreach (MeshRenderer r in island.GetComponentsInChildren<MeshRenderer>(true))
            {
                MeshFilter mf = r.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null)
                    continue;
                bool isGem = false;
                for (int i = 0; i < r.sharedMaterials.Length; i++)
                {
                    if (r.sharedMaterials[i] != null
                        && r.sharedMaterials[i].name.StartsWith("Crystal_Gem_"))
                    {
                        isGem = true;
                        break;
                    }
                }
                if (isGem)
                    gems.Add(r);
            }

            var occupied = new List<Vector4>();   // x, z, radius
            int moved = 0;
            int hidden = 0;
            for (int i = 0; i < gems.Count; i++)
            {
                MeshRenderer r = gems[i];
                MeshFilter mf = r.GetComponent<MeshFilter>();
                Bounds b = r.bounds;
                Vector3 c = b.center;
                float radius = Mathf.Max(b.extents.x, b.extents.z);
                templates.Add(new GemTemplate
                {
                    mesh = mf != null ? mf.sharedMesh : null,
                    materials = r.sharedMaterials,
                });

                float slabReachX = SlabHalfX + b.extents.x + 0.55f;
                float slabReachZ = SlabHalfZ + b.extents.z + 0.55f;
                bool overSlab = Mathf.Abs(c.x) < slabReachX
                    && Mathf.Abs(c.z - IslandCenterZ) < slabReachZ;
                if (!overSlab)
                {
                    occupied.Add(new Vector4(c.x, c.z, radius, 0f));
                    continue;
                }

                // 大宝石（Blender 原尺寸 3.6–4.8 m）当外圈主景；中等宝石压在板下
                // 会挤成一圈，直接隐藏，岛外原有的中等宝石保留。
                if (b.size.y < 3.3f)
                {
                    GemRoot(r.transform, island).gameObject.SetActive(false);
                    hidden++;
                    continue;
                }

                // 从板心向外射线，落到「板矩形 + 宝石半径 + 0.55 m」的边界上。
                float angle = Mathf.Atan2(c.z - IslandCenterZ, c.x);
                if (Mathf.Abs(c.x) < 1e-4f && Mathf.Abs(c.z - IslandCenterZ) < 1e-4f)
                    angle = i * 2.399963f;

                float nx = c.x;
                float nz = c.z;
                for (int attempt = 0; attempt < 24; attempt++)
                {
                    float sx = SlabHalfX + b.extents.x + 0.55f;
                    float sz = SlabHalfZ + b.extents.z + 0.55f;
                    float k = 1f / Mathf.Max(Mathf.Abs(Mathf.Cos(angle)) / sx,
                        Mathf.Abs(Mathf.Sin(angle)) / sz);
                    nx = Mathf.Cos(angle) * k;
                    nz = IslandCenterZ + Mathf.Sin(angle) * k;

                    bool clash = false;
                    for (int o = 0; o < occupied.Count; o++)
                    {
                        Vector4 p = occupied[o];
                        float minDist = (radius + p.z) * 0.82f;
                        if ((nx - p.x) * (nx - p.x) + (nz - p.y) * (nz - p.y) < minDist * minDist)
                        {
                            clash = true;
                            break;
                        }
                    }
                    if (!clash)
                        break;
                    angle += 0.31f;
                }

                Transform gemRoot = GemRoot(r.transform, island);
                gemRoot.position += new Vector3(nx - c.x, 0f, nz - c.z);
                occupied.Add(new Vector4(nx, nz, radius, 0f));
                moved++;
            }

            Debug.Log(LogTag + " 岛生宝石 " + gems.Count + " 颗，外移 " + moved + " 颗，板下隐藏 " + hidden + " 颗。");
            return templates;
        }

        static Transform GemRoot(Transform t, Transform island)
        {
            Transform root = t;
            while (root.parent != null && root.parent != island
                && root.parent.name.StartsWith("Crystal_Gem_"))
                root = root.parent;
            return root;
        }

        // ------------------------------------------------------------------
        // 宝石板：等比缩放后底面落在岛顶
        // ------------------------------------------------------------------

        static GameObject InstantiateSlab(Transform parent)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab == null)
            {
                Debug.LogError(LogTag + " 找不到内容件 " + PrefabPath);
                return null;
            }

            var slab = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            slab.name = "GemSlab";
            slab.transform.SetParent(parent, false);
            slab.transform.localScale = Vector3.one * SlabScale;
            slab.transform.localPosition = new Vector3(0f, SlabTop, IslandCenterZ);

            var collider = slab.AddComponent<BoxCollider>();
            collider.center = new Vector3(0f, -1f, 0f);
            collider.size = new Vector3(16f, SlabNativeThickness, 10f);
            return slab;
        }

        // ------------------------------------------------------------------
        // 单位 / 相机
        // ------------------------------------------------------------------

        static void PlaceCrew(Transform parent)
        {
            Vector2[] spots = new[]
            {
                new Vector2(-2.4f, -1.4f), new Vector2(1.8f, -1.8f),
                new Vector2(2.4f, 1.4f), new Vector2(-1.8f, 1.8f),
            };
            Material crewRed = PixelartStageKit.CrewRed();
            Material crewBlue = PixelartStageKit.CrewBlue();
            Material crewHead = PixelartStageKit.CrewHead();
            for (int i = 0; i < spots.Length; i++)
            {
                var feet = new Vector3(spots[i].x, SlabTop, IslandCenterZ + spots[i].y);
                Vector3 toCenter = CameraTarget - feet;
                toCenter.y = 0f;
                float yaw = Mathf.Atan2(toCenter.x, toCenter.z) * Mathf.Rad2Deg;
                PixelartStageKit.PlaceCrew(parent, "Crew" + i, feet, yaw,
                    i % 2 == 0 ? crewBlue : crewRed, crewHead, LogTag);
            }
        }

        static void CreateCamera(Transform parent, Light sun)
        {
            var camGo = new GameObject("PixelartGemSlabCamera");
            camGo.tag = "MainCamera";
            camGo.transform.SetParent(parent, false);
            Vector3 direction = PixelartPilotScene.CameraDirection(
                PixelartPilotScene.PitchDegrees, PixelartPilotScene.AzimuthDegrees);
            camGo.transform.position = CameraTarget + direction * CameraDistance;
            camGo.transform.LookAt(CameraTarget);

            var camera = camGo.AddComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = VisibleMeters * 0.5f;
            camera.nearClipPlane = 0.3f;
            camera.farClipPlane = 400f;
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
        // 宝藏：金 / 铁锭、金币沙堆、小宝石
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
                Debug.LogError(LogTag + " 找不到金锭网格（参考库 GoldIngot.fbx）：" + IngotModelPath);
            return best;
        }

        static void AddIngot(Transform parent, Mesh mesh, Material mat, Vector3 groundPos,
            float yaw, float pitch, float scale)
        {
            if (mesh == null)
                return;
            var go = new GameObject("Ingot");
            go.transform.SetParent(parent, false);
            go.transform.position = groundPos;
            go.transform.rotation = Quaternion.Euler(pitch, yaw, 0f);
            go.transform.localScale = Vector3.one * scale;
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            int subMeshCount = Mathf.Max(1, mesh.subMeshCount);
            var materials = new Material[subMeshCount];
            for (int i = 0; i < subMeshCount; i++)
                materials[i] = mat;
            mr.sharedMaterials = materials;
            // 斜靠后最低点不再是轴心：按世界包围盒把底边落到台面。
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
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            go.transform.localScale = new Vector3(0.16f, 0.012f, 0.16f);
            var old = go.GetComponent<Collider>();
            if (old != null)
                Object.DestroyImmediate(old);
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = gold;
            var bc = go.AddComponent<BoxCollider>();
            bc.size = new Vector3(1f, 2f, 1f);
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 0.05f;
        }

        /// <summary>
        /// 小宝石 = 岛生完整宝石网格**等比**缩到 0.12–0.20 m。网格顶点在岛的原始世界
        /// 坐标，不能直接转/缩 GameObject（会绕原点甩走）；这里用父节点做轴心：
        /// 父在目标中心、子偏移 -scale × mesh.bounds.center，绕父旋转即绕宝石自身转。
        /// </summary>
        static void AddTinyGem(Transform parent, GemTemplate gem, Vector3 position,
            float height, float yaw)
        {
            if (gem.mesh == null)
                return;

            Bounds local = gem.mesh.bounds;
            float scale = height / Mathf.Max(local.size.y, 1e-4f);

            var pivot = new GameObject("TinyGem");
            pivot.transform.SetParent(parent, false);
            pivot.transform.position = new Vector3(
                position.x,
                position.y + local.extents.y * scale,
                position.z);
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

        static Material EnsureMetal(string name, Color baseColor, float normalEdgeThreshold)
        {
            string path = "Assets/Art/Materials/Crystal/" + name + ".mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader shader = Shader.Find("PirateCrew/PixelMetal");
            if (shader == null)
            {
                Debug.LogWarning(LogTag + " 找不到 PixelMetal shader，金属材质未创建");
                return null;
            }
            if (mat == null)
            {
                mat = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.shader = shader;
            // 参考库 Gold.mat / Silver.mat 原值（不做二次调色）。
            mat.SetColor("_BaseColor", baseColor);
            mat.SetFloat("_DiffuseDitherStrength", 0.038f);
            mat.SetFloat("_MainLightLevel", 4f);
            mat.SetFloat("_Smoothness", 1f);
            mat.SetFloat("_Metallic", 0.8f);
            mat.SetFloat("_NormalEdgeThreshold", normalEdgeThreshold);
            mat.SetFloat("_EdgeLevel", 1f);
            mat.SetColor("_RimLightColor", new Color(0.58431375f, 0.57727283f, 0.41176468f, 1f));

            Texture2D dither = AssetDatabase.LoadAssetAtPath<Texture2D>(DitherPath);
            if (dither != null)
            {
                mat.SetTexture("_DiffuseDitherPalette", dither);
                mat.SetTextureScale("_DiffuseDitherPalette", new Vector2(16f, 16f));
            }
            else
            {
                Debug.LogWarning(LogTag + " 找不到 dither 图：" + DitherPath);
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static void PlaceProps(Transform parent, List<GemTemplate> gems)
        {
            Material gold = EnsureMetal("GemIsland_Gold",
                new Color(1f, 0.84409267f, 0.495283f, 1f), 0.9f);
            Material iron = EnsureMetal("GemIsland_Iron",
                new Color(0.8537736f, 1f, 0.9846329f, 1f), 0.8f);
            Mesh ingot = LoadIngotMesh();

            // 四块锭围金币堆，全部落在台面上；两块的顶面仰到主光半角附近吃 Sloane
            // 的整面高光，另两块压低避免挡视线。
            AddIngot(parent, ingot, gold, new Vector3(-3.2f, SlabTop, IslandCenterZ),
                70f, -18f, 1.6f);
            AddIngot(parent, ingot, gold, new Vector3(0.5f, SlabTop, IslandCenterZ + 2.1f),
                18f, -37f, 1.6f);
            AddIngot(parent, ingot, iron, new Vector3(3.2f, SlabTop, IslandCenterZ + 0.4f),
                18f, -30f, 1.6f);
            AddIngot(parent, ingot, iron, new Vector3(0f, SlabTop, IslandCenterZ - 2.1f),
                18f, -37f, 1.6f);

            // 金币沙堆：800 枚八层 + 100 枚散落，全部带 Rigidbody。
            Vector3 heap = new Vector3(0.2f, SlabTop, IslandCenterZ + 0.3f);
            for (int i = 0; i < 800; i++)
            {
                int layer = i / 100;
                int index = i % 100;
                float a = i * 2.399963f;
                float r = (2.0f - layer * 0.1f)
                    * Mathf.Sqrt((index + 0.5f) / 100f);
                Vector3 pos = heap + new Vector3(
                    Mathf.Cos(a) * r, 0.02f + layer * 0.03f, Mathf.Sin(a) * r);
                AddCoin(parent, gold, pos, (i * 37f) % 360f);
            }
            for (int i = 0; i < 100; i++)
            {
                float a = i * 2.399963f + 0.7f;
                float r = 2.2f + 0.8f * Mathf.Sqrt((i + 0.5f) / 100f);
                Vector3 pos = heap + new Vector3(
                    Mathf.Cos(a) * r, 0.02f, Mathf.Sin(a) * r);
                AddCoin(parent, gold, pos, (i * 53f) % 360f);
            }

            if (gems.Count > 0)
            {
                for (int i = 0; i < 60; i++)
                {
                    GemTemplate gem = gems[i % gems.Count];
                    float a = i * 2.399963f;
                    float r = 1.7f * Mathf.Sqrt(((i % 60) + 0.5f) / 60f);
                    Vector3 pos = heap + new Vector3(
                        Mathf.Cos(a) * r, 0.12f + 0.015f * (i % 5), Mathf.Sin(a) * r);
                    AddTinyGem(parent, gem, pos, 0.12f + 0.02f * (i % 4), i * 31f);
                }
            }
            Debug.Log(LogTag + " 道具：巨锭 4、金币 900、小宝石 60");
        }

        /// <summary>
        /// 参考库 006 Gold 的点光色：金属闪点来自每盏灯的独立硬高光；
        /// 只影响吃额外光的 PixelMetal，岛生宝石/水面不走这条光路。
        /// </summary>
        static void CreateTreasureLights(Transform parent)
        {
            float y = SlabTop + 2.6f;
            AddPointLight(parent, new Vector3(2.8f, y, IslandCenterZ + 2.2f),
                new Color(1f, 0.7836895f, 0f, 1f), 8f, 12f);
            AddPointLight(parent, new Vector3(-3.2f, y - 0.4f, IslandCenterZ + 1.8f),
                new Color(0.9150943f, 0.7028508f, 0.5913581f, 1f), 7f, 12f);
            AddPointLight(parent, new Vector3(0f, y + 1.0f, IslandCenterZ + 0.6f),
                new Color(1f, 0.92323875f, 0f, 1f), 6f, 14f);
            AddPointLight(parent, new Vector3(2.2f, y - 0.8f, IslandCenterZ - 2.0f),
                new Color(1f, 0.55f, 0.2f, 1f), 6f, 10f);
            AddPointLight(parent, new Vector3(3.4f, y - 0.2f, IslandCenterZ),
                new Color(1f, 0.86f, 0.45f, 1f), 5f, 10f);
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
        // 出图（有图形设备的编辑器；禁 -nographics）
        // ------------------------------------------------------------------

        public static void CaptureFromCommandLine()
        {
            Camera camera = OpenSceneCamera();
            if (camera == null)
                return;
            ApplyPostLineRenderer(camera);
            RenderAndSave(camera, "gem-slab");
        }

        /// <summary>道具特写：同一台相机拉近到宝石板台面，只用于检查金属出图。</summary>
        public static void CapturePropsFromCommandLine()
        {
            Camera camera = OpenSceneCamera();
            if (camera == null)
                return;
            ApplyPostLineRenderer(camera);

            var target = new Vector3(0f, SlabTop + 0.5f, IslandCenterZ + 0.6f);
            Vector3 direction = PixelartPilotScene.CameraDirection(
                PixelartPilotScene.PitchDegrees, PixelartPilotScene.AzimuthDegrees);
            camera.transform.position = target + direction * CameraDistance;
            camera.transform.LookAt(target);
            camera.orthographicSize = 4.0f;
            RenderAndSave(camera, "gem-props");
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
