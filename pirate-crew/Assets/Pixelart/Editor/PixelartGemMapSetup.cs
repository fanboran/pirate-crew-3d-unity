// ============================================================================
// PixelartGemMapSetup.cs —— 巨宝石金币岛（15 m 标准视角）。
//
// · 岛体 = GemMap.prefab：金币岛核心 + 静态金币壳，整件换成 Sloane 金币材质；
//   表层 1,232 枚金币在 Unity 侧实例化为 Rigidbody + BoxCollider。
// · 巨宝石 = GemMap.prefab 里的 6 颗 10–15 m 墙：祖母绿阶梯 / 圆明亮 / 椭圆 /
//   枕形 / 梨形 / 公主方，每颗不同宝石材质；底座埋进金币岛，没有外轮廓壳。
// · 中央 = GemSlab.prefab 等比 0.75 → 12 × 8 m，板底落在金币岛顶 y=4，台面 y=5.5。
// · 描边：巨宝石/地板/金币/锭 `_NoOutline=1`；单位保留细描边。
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
    public static class PixelartGemMapSetup
    {
        const string LogTag = "[PixelartGemMap]";
        const string SceneName = "PixelartGemMap";
        const string GemMapPrefabPath = "Assets/Art/Models/SceneKit/GemMap.prefab";
        const string SlabPrefabPath = "Assets/Art/Models/SceneKit/GemSlab.prefab";
        const string SpotsPath = "Assets/Art/Models/SceneKit/GemMap.spots.json";
        const string DitherPath = "Assets/Art/Textures/dither_6.png";
        const string IngotModelPath = "Assets/Art/Models/SceneKit/GoldIngot.fbx";
        const string WaterRigPath = "Assets/Art/Models/SceneKit/CrystalIsland.prefab";
        const string CaptureDir = "export/crystal-island";

        const int CaptureWidth = 1920;
        const int CaptureHeight = 1080;
        const float VisibleMeters = 15f;
        const float CameraDistance = 30f;
        const float PlateauTop = 6.0f;

        /// <summary>宝石板 16 × 10 → 12 × 8；板底在岛顶，台面 y=5.5。</summary>
        const float SlabScale = 1.0f;
        const float SlabNativeThickness = 2.0f;
        const float SlabTop = PlateauTop + SlabNativeThickness * SlabScale;

        static readonly Vector3 CameraTarget = new Vector3(0f, 8.6f, 0f);
        static readonly Vector3 OverviewTarget = new Vector3(0f, 6.0f, 0f);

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

        [MenuItem("PirateCrew/Pixelart/烘焙巨宝石金币岛场景")]
        public static void BuildAll()
        {
            GemMapAssetBaker.BuildAll();
            GemSlabAssetBaker.BuildAll();

            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var root = new GameObject("PixelartGemMap");

            Material gold = EnsureMetal("GemIsland_Gold",
                new Color(1f, 0.84409267f, 0.495283f, 1f), 0.9f);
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
            InstantiateWaterRig(root.transform);
            PlaceCrew(root.transform);
            PlaceProps(root.transform, gold, iron, gemTemplates);
            SpawnPhysicsCoins(root.transform, gold);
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

                if (r.gameObject.name.Contains("Core"))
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

        static void PlaceCrew(Transform parent)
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
                PixelartStageKit.PlaceCrew(parent, "Crew" + i, feet, yaw,
                    i % 2 == 0 ? crewBlue : crewRed, crewHead, LogTag);
            }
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
            camera.nearClipPlane = 0.3f;
            camera.farClipPlane = 400f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = PixelartStageKit.Hex("0A0F1C");
            camGo.AddComponent<AudioListener>();

            var rig = camGo.AddComponent<PixelartCameraRig>();
            rig.pixelScale = PixelartPilotScene.PixelScale;
            rig.worldPerPixel = PixelartLevelScene.WorldPerPixel(VisibleMeters);
            rig.sun = sun;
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
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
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

        static Material EnsureMetal(string name, Color baseColor, float normalEdgeThreshold)
        {
            string path = "Assets/Art/Materials/Crystal/" + name + ".mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader shader = Shader.Find("PirateCrew/PixelMetal");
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
            mat.SetColor("_BaseColor", baseColor);
            mat.SetFloat("_DiffuseDitherStrength", 0.038f);
            mat.SetFloat("_MainLightLevel", 4f);
            mat.SetFloat("_Smoothness", 1f);
            mat.SetFloat("_Metallic", 0.8f);
            mat.SetFloat("_NormalEdgeThreshold", normalEdgeThreshold);
            mat.SetFloat("_EdgeLevel", 1f);
            mat.SetFloat("_NoOutline", 1f);
            mat.SetColor("_RimLightColor", new Color(0.58431375f, 0.57727283f, 0.41176468f, 1f));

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

            // 板面金币堆：1,200 枚，直径 0.4 m。
            Vector3 heap = new Vector3(0.2f, SlabTop, 0.3f);
            for (int i = 0; i < 1800; i++)
            {
                int layer = i / 120;
                int index = i % 120;
                float a = i * 2.399963f;
                float r = (3.0f - layer * 0.10f)
                    * Mathf.Sqrt((index + 0.5f) / 120f);
                Vector3 pos = heap + new Vector3(
                    Mathf.Cos(a) * r, 0.02f + layer * 0.028f, Mathf.Sin(a) * r);
                AddCoin(parent, gold, pos, (i * 37f) % 360f);
            }
            for (int i = 0; i < 300; i++)
            {
                float a = i * 2.399963f + 0.7f;
                float r = 3.0f + 1.5f * Mathf.Sqrt((i + 0.5f) / 300f);
                Vector3 pos = heap + new Vector3(
                    Mathf.Cos(a) * r, 0.02f, Mathf.Sin(a) * r);
                AddCoin(parent, gold, pos, (i * 53f) % 360f);
            }

            // 板面右侧第二堆：避免 16×10 台面右半空成一块黑板。
            Vector3 heap2 = new Vector3(4.6f, SlabTop, 2.8f);
            for (int i = 0; i < 600; i++)
            {
                int layer = i / 100;
                int index = i % 100;
                float a = i * 2.399963f;
                float r = (1.9f - layer * 0.12f)
                    * Mathf.Sqrt((index + 0.5f) / 100f);
                Vector3 pos = heap2 + new Vector3(
                    Mathf.Cos(a) * r, 0.02f + layer * 0.028f, Mathf.Sin(a) * r);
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
                    AddTinyGem(parent, gem, pos, 0.12f + 0.02f * (i % 4), i * 31f);
                }
            }
            Debug.Log(LogTag + " 宝藏：巨锭 6、金币 2,100、小宝石 60");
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
            camera.orthographicSize = 14f;
            RenderAndSave(camera, "gem-map-overview");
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
