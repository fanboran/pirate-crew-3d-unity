using System;
using System.Collections.Generic;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Levels;
using CheckersBrawl.Battle.Terrain;
using CheckersBrawl.Core;
using CheckersBrawl.Data.Levels;
using CheckersBrawl.EditorTools.SceneKits;
using CheckersBrawl.Rendering.Pixelart;
using CheckersBrawl.Rendering.PostLine;
using CheckersBrawl.SceneArt;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CheckersBrawl.EditorTools
{
    [SceneKitBaker("sand_rift", 11, new[] { 1 }, SandRiftBaker.Model, SandRiftBaker.Prefab,
        "tools/blender/scene/sand_rift/assemble.py")]
    public static class SandRiftBaker
    {
        internal const string Model = "Assets/Art/Models/SceneKit/SandRift.fbx";
        internal const string Prefab = "Assets/Art/Models/SceneKit/SandRift.prefab";
        internal const string LevelPath = "Assets/Data/Levels/sand_rift.asset";
        const string Rig = "Assets/Prefabs/CheckersBrawl/Battle/BattleRig.prefab";
        const string Materials = "Assets/Art/Materials/SandRift";
        const string Shaders = "Assets/Resources/PixelartShaders/";
        static Color Hex(string value) => PixelartMaterialFactory.Hex(value);

        [MenuItem("CheckersBrawl/关卡/鸣沙悬日/同步关卡与场景")]
        public static void Build()
        {
            LevelDataMigrator.MigrateAll();
            LevelAssetLibrary.Reset();
            SceneKitBakeRegistry.BuildOne("sand_rift");
            SceneKitBakeRegistry.Verify();
            SceneAssetManifestBuilder.BuildAll();
            var report = LevelAssetValidator.Validate();
            if (report.Errors.Count != 0)
                throw new InvalidOperationException(string.Join("\n", report.Errors));
            BuildScene();
            AssetDatabase.SaveAssets();
        }

        static T Read<T>(string path) where T : Object
        {
            var obj = AssetDatabase.LoadAssetAtPath<T>(path);
            if (obj == null) throw new InvalidOperationException("[SandRift] 缺少 " + path);
            return obj;
        }

        static Material Paint(string key, string shaderName)
        {
            string path = Materials + "/" + key + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader shader = Read<Shader>(Shaders + shaderName + ".shader");
            if (mat == null)
            {
                mat = new Material(shader) { name = key };
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.shader = shader;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // 近处直接使用《水墨丹青意境》的 PixelInkWash、色阶和朱砂；只把山腰雾线移到水口。
        // 炽沙风蚀台的三种地表仍由同一个 Shader 生成。铭牌和风帆才用第二套色阶。
        static Dictionary<string, Material> Palette()
        {
            var bank = new Dictionary<string, Material>(StringComparer.Ordinal);
            void Sand(string name, int mode, string lit, string mid, string shade,
                      string fresh = "F7D99E", string damp = "B47638")
            {
                var m = Paint(name, "PixelSandSea");
                if (mode != 0)
                {
                    m.SetColor("_BaseColor", Hex(lit));
                    m.SetColor("_MidColor", Hex(mid));
                    m.SetColor("_ShadeColor", Hex(shade));
                    m.SetColor("_FreshColor", Hex(fresh));
                    m.SetColor("_DampColor", Hex(damp));
                }
                if (mode == 0)
                {
                    m.SetColor("_BaseColor", Hex("EAB058"));
                    m.SetColor("_MidColor", Hex("C98D40"));
                    m.SetColor("_ShadeColor", Hex("AC692F"));
                }
                m.SetFloat("_Mode", mode);
                m.SetFloat("_WindEtch", name == "Sand" ? .92f : 0);
                m.SetFloat("_SandSeaY", -.35f);
                m.SetFloat("_NoOutline", name == "Sea" || name == "Apron" ? 1 : 0);
                m.SetFloat("_CreaseMode", mode == 1 ? PixelartMaterialFactory.CreaseModeAuto :
                    PixelartMaterialFactory.CreaseModeOff);
                m.SetFloat("_OutlinePriority", PixelartMaterialFactory.OutlinePriorityGround);
                if (mode == 2)
                {
                    m.SetColor("_GlintColor", Hex(name == "Sand" ? "FFF6D4" : "F9ECC2"));
                    m.SetFloat("_ScratchStrength", name == "Sand" ? 2.05f : 1.25f);
                }
                bank.Add(name, m);
            }

            void Paintwork(string name, string color)
            {
                var m = Paint(name, name == "Gold" ? "PixelMetal" : "PostLineToonLit");
                m.SetColor("_BaseColor", Hex(color));
                if (name == "Gold") m.SetColor("_RimLightColor", new Color(1f, .92f, .62f, .8f));
                else
                {
                    m.SetFloat("_CreaseMode", PixelartMaterialFactory.CreaseModeAuto);
                    bool lowContrast = name == "LinenSand" || name == "Amber";
                    m.SetFloat("_UseToneColors", 1);
                    m.SetColor("_ShadowColor", Hex(name == "Sun" || name == "Linen" ? "FFE5AF" :
                        lowContrast ? "EBCEA9" : name == "Turquoise" ? "639EB0" : "BD8384"));
                    m.SetFloat("_NoOutline", lowContrast ? 1 : 0);
                }
                bank.Add(name, m);
            }
            Sand("Sea", 0, "", "", "");
            Sand("Sand", 2, "F2C674", "D69944", "9F6224", "FFE6A4", "894B1C");
            Sand("Apron", 2, "D99B44", "BD7D2F", "8A501E", "F2CC82", "7E461A");
            Sand("Light", 1, "E2AC66", "BC7C42", "7C4826");
            Sand("Warm", 1, "C47D42", "9A592A", "64361A");
            Sand("Shadow", 1, "8E522C", "6E3C1E", "4A2511");
            Paintwork("Gold", "F2C448");
            Paintwork("Turquoise", "22A5A2");
            Paintwork("Sage", "6E7944");
            Paintwork("Olive", "A9AD49");
            Paintwork("Adobe", "ECA66B");
            Paintwork("Red", "E04B30");
            Paintwork("Wood", "934C35");
            Paintwork("Linen", "FFF5DE");
            Paintwork("Sun", "FFBF36");
            Paintwork("Deck", "C97B4B");
            Paintwork("Brass", "F6BB54");
            Paintwork("Amber", "DA994B");
            Paintwork("LinenSand", "FFD484");
            return bank;
        }


        public static void Bake()
        {
            var importer = (ModelImporter)AssetImporter.GetAtPath(Model);
            if (importer == null) throw new InvalidOperationException("[SandRift] 先运行 Blender assemble.py");
            if (!importer.useFileScale || !importer.bakeAxisConversion || importer.importAnimation ||
                importer.materialImportMode != ModelImporterMaterialImportMode.ImportStandard ||
                importer.materialLocation != ModelImporterMaterialLocation.InPrefab ||
                importer.meshCompression != ModelImporterMeshCompression.Off)
            {
                importer.useFileScale = true;
                importer.bakeAxisConversion = true;
                importer.importAnimation = false;
                importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
                importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
                importer.meshCompression = ModelImporterMeshCompression.Off;
                importer.SaveAndReimport();
            }
            PixelartStageKit.EnsureFolder(Materials);
            var palette = Palette();
            var root = (GameObject)PrefabUtility.InstantiatePrefab(Read<GameObject>(Model));
            try
            {
                var sky = root.AddComponent<SandRiftAtmosphere>();
                var details = new List<Renderer>();
                var curtain = new List<Renderer>();
                var keys = new List<Transform>();
                sky.dust = Paint("Drift", "PostLineTransparent");
                sky.dust.SetFloat("_ZTest", 4);
                sky.dust.renderQueue = 3002;
                sky.stampShader = Read<Shader>(Shaders + "PixelSandDeformStamp.shader");
                int shores = 0;
                foreach (MeshRenderer r in root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    string key = r.name;
                    var slots = r.sharedMaterials;
                    for (int i = 0; i < slots.Length; i++)
                    {
                        string name = slots[i] == null ? "空材质" : slots[i].name;
                        if (!palette.TryGetValue(name, out slots[i]))
                            throw new InvalidOperationException("[SandRift] 未注册材质槽 " + key + "/" + name);
                    }
                    r.sharedMaterials = slots;
                    bool land = key.StartsWith("Bank_", StringComparison.Ordinal);
                    bool cover = key.StartsWith("Cover_", StringComparison.Ordinal);
                    if (land || cover) r.gameObject.AddComponent<TerrainSurfaceMarker>();
                    if (land) shores++;
                    else details.Add(r);
                    if (key == "Bank_Star" || key == "Bank_Moon") keys.Add(r.transform);
                    if (key == "Gnomon") sky.gnomon = r.transform;
                    if (key.StartsWith("Backdrop_", StringComparison.Ordinal) || key == "Gnomon" || key == "Moorings")
                        curtain.Add(r);
                    if (key == "DuneSea")
                        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    r.gameObject.AddComponent<OutlineGroup>();
                }
                if (shores != Read<LevelDefinition>(LevelPath).Data.terrain.islands.Count ||
                    sky.gnomon == null || keys.Count != 2)
                    throw new InvalidOperationException("[SandRift] 站面、日轮或沉台导入失败");
                sky.details = details.ToArray();
                sky.backCurtain = curtain.ToArray();
                sky.sunScales = keys.ToArray();
                PrefabUtility.SaveAsPrefabAsset(root, Prefab, out var ok);
                if (!ok) throw new InvalidOperationException("[SandRift] 写入场景套件失败");
                Debug.Log("[SandRift] 风台 " + shores);
            }
            finally { Object.DestroyImmediate(root); }
        }

        public static bool BuildScene()
        {
            var definition = Read<LevelDefinition>(LevelPath);
            var data = definition.Data;
            if (!PixelartLevelScene.TryGetPlayable(data.levelNumber, out var view))
                throw new InvalidOperationException("[SandRift] 未登记取景表");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var entry = new GameObject("SandRift").AddComponent<SandRiftSceneEntry>();
            entry.level = definition;
            var runtime = entry.runtime = new GameObject("Battle");
            runtime.SetActive(false);
            var battle = (GameObject)PrefabUtility.InstantiatePrefab(Read<GameObject>(Rig), runtime.transform);
            // 只覆写新场景中 Rig 实例的开局焦点，不改公用预制体，也不绕过相机驱动的平滑约束。
            var first = battle.GetComponentInChildren<Camera>(true);
            foreach (var candidate in battle.GetComponentsInChildren<Camera>(true))
                if (candidate.CompareTag("MainCamera")) first = candidate;
            first.transform.position = new Vector3(44.7f, 4.25f, 48.25f) +
                CameraFraming.ComputeFocusOffset(0, CameraFraming.BasePitchDegrees, CameraFraming.BaseDistance);
            PrefabUtility.RecordPrefabInstancePropertyModifications(first.transform);
            var preview = entry.preview = new GameObject("Overview") { tag = "EditorOnly" };
            var board = (GameObject)PrefabUtility.InstantiatePrefab(Read<GameObject>(Prefab), preview.transform);
            var origin = data.bakedPieces[0];
            board.transform.position = new Vector3(origin.x, origin.y, origin.z);
            TerrainSurfaceRules.EnsureColliders(board);
            Physics.SyncTransforms();
            foreach (var u in data.units)
            {
                if (!Physics.Raycast(new Vector3(u.x, 60, u.z), Vector3.down, out var hit, 100,
                        BattleLayers.TerrainMask, QueryTriggerInteraction.Ignore) ||
                    !hit.collider.transform.parent.name.StartsWith("Bank_", StringComparison.Ordinal))
                    throw new InvalidOperationException("[SandRift] 出生点不在沙台 " + u.x + "," + u.z + " " + hit.collider?.transform.parent.name);
            }
            foreach (var c in board.GetComponentsInChildren<MeshCollider>(true))
                Object.DestroyImmediate(c.gameObject);
            var sun = PixelartStageKit.CreateSunAndAmbient(preview.transform, true);
            sun.transform.rotation = Quaternion.Euler(60, 132, 0);
            sun.color = Hex("FFF4D8");
            sun.shadowStrength = .72f;
            sun.intensity = 1.25f;
            var go = new GameObject("OverviewCamera") { tag = "MainCamera" };
            go.transform.SetParent(preview.transform);
            var cam = go.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 26.9f;
            cam.nearClipPlane = .3f;
            cam.farClipPlane = 250;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Hex("E5BB74");
            var offset = PixelartPilotScene.CameraDirection(30, PixelartLevelScene.AzimuthFor(view));
            go.transform.position = view.Target + offset * 94;
            go.transform.rotation = Quaternion.LookRotation(-offset);
            var rig = go.AddComponent<PixelartCameraRig>();
            rig.deriveOrthographicSize = false;
            rig.sun = sun;
            rig.runInEditMode = true;
            string path = SceneNames.PathOf(view.SceneName);
            if (!EditorSceneManager.SaveScene(scene, path))
                throw new InvalidOperationException("[SandRift] 写入独立场景失败");
            PixelartStageKit.RegisterScene(path, "[SandRift]");
            Debug.Log("[SandRift] 独立场景 " + path + "；出生点 " + data.units.Count);
            return true;
        }
    }
}
