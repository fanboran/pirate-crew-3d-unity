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
    [SceneKitBaker("ink_pass", 8, new[] { 1 }, InkPassBaker.Model, InkPassBaker.Prefab,
        "tools/blender/scene/ink_pass/assemble.py")]
    public static class InkPassBaker
    {
        internal const string Model = "Assets/Art/Models/SceneKit/InkPass.fbx";
        internal const string Prefab = "Assets/Art/Models/SceneKit/InkPass.prefab";
        internal const string LevelPath = "Assets/Data/Levels/ink_pass.asset";
        const string Rig = "Assets/Prefabs/CheckersBrawl/Battle/BattleRig.prefab";
        const string Materials = "Assets/Art/Materials/InkPass";
        const string Shaders = "Assets/Resources/PixelartShaders/";
        static Color Hex(string value) => PixelartMaterialFactory.Hex(value);

        [MenuItem("CheckersBrawl/关卡/千嶂飞练/同步关卡与场景")]
        public static void Build()
        {
            LevelDataMigrator.MigrateAll();
            LevelAssetLibrary.Reset();
            SceneKitBakeRegistry.BuildOne("ink_pass");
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
            if (obj == null) throw new InvalidOperationException("[InkPass] 缺少 " + path);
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
        static Dictionary<string, Material> Palette()
        {
            var bank = new Dictionary<string, Material>(StringComparer.Ordinal);
            void Rock(string n, float bias, float green, bool red = false)
            {
                var m = Paint(n, "PixelInkWash");
                m.SetColor("_PaperColor", Hex("EDE5D4"));
                m.SetColor("_MidInkColor", Hex("52686C"));
                m.SetColor("_DarkInkColor", Hex("222C32"));
                m.SetColor("_QingLvColor", Hex("5C8B74"));
                m.SetColor("_SealAccentColor", Hex("C93A28"));
                m.SetFloat("_ToneBias", bias);
                m.SetFloat("_QingLvBlend", green);
                m.SetFloat("_MistFadeBottom", -.8f);
                m.SetFloat("_MistFadeRange", 3.5f);
                m.SetFloat("_SealFactor", red ? 1f : 0f);
                m.SetFloat("_OutlinePriority", red ? PixelartMaterialFactory.OutlinePrioritySmall :
                    PixelartMaterialFactory.OutlinePriorityGround);
                m.SetFloat("_CreaseMode", PixelartMaterialFactory.CreaseModeOff);
                if (red) m.SetColor("_RimLightColor", new Color(1f, .72f, .58f, .65f));
                bank.Add("Ink_" + n, m);
            }
            void Lacquer(string n, string rgb)
            {
                var m = Paint(n, "PostLineToonLit");
                PixelartMaterialFactory.Configure(m, Hex(rgb), 3);
                if (n == "Tiles" || n == "TimberDark" || n == "Plaster" || n == "Ochre")
                {
                    m.SetFloat("_UseToneColors", 1);
                    m.SetColor("_HighlightColor", Hex("FFF3D4"));
                    m.SetColor("_ShadowColor", Hex("B1BBC0"));
                }
                m.SetFloat("_CreaseMode", PixelartMaterialFactory.CreaseModeOff);
                bank.Add("Ink_" + n, m);
            }
            void Glaze(string n, int mode, string rgb, string paper = "EDE5D4")
            {
                var m = Paint(n, "PixelInkPass");
                m.SetFloat("_Kind", mode);
                m.SetColor("_Wash", Hex(rgb));
                m.SetColor("_Paper", Hex(paper));
                bank.Add("Ink_" + n, m);
            }
            foreach (var n in new[] { "Scarp", "Ridge" })
            {
                var m = Paint(n, "PixelInkEscarpment");
                m.SetColor("_PaperColor", Hex("EDE5D4"));
                m.SetColor("_MidInkColor", Hex("52686C"));
                m.SetColor("_DarkInkColor", Hex("222C32"));
                m.SetColor("_QingLvColor", Hex("5C8B74"));
                m.SetFloat("_Summit", n == "Ridge" ? 1f : 0f);
                bank.Add("Ink_" + n, m);
            }
            Rock("PaperTop", -.18f, 0);
            Rock("QingLv", -.06f, .78f);
            Rock("CliffLight", -.12f, .26f);
            Rock("CliffMid", .06f, .1f);
            Rock("CliffDark", .26f, 0);
            Rock("Vermilion", 0, 0, true);
            Lacquer("StonePath", "B8B2A2");
            Lacquer("TimberDark", "252427");
            Lacquer("PineBark", "342C2A");
            Lacquer("PineNeedles", "2C5145");
            Lacquer("PineTip", "4F7D69");
            Lacquer("Tiles", "48565A");
            Lacquer("Plaster", "E7D7BA");
            Lacquer("Ochre", "C69B6B");
            Lacquer("Clay", "965639");
            Lacquer("Cinnabar", "A04329");
            Lacquer("Grass", "98AD79");
            Lacquer("CloudLight", "F5EFE2");
            Glaze("Field", 0, "589B9B");
            Glaze("Fall", 1, "73A8A5", "FCFBEB");
            Glaze("SpringRun", 5, "599E9B", "F1EEE1");
            Glaze("SpringJet", 6, "64ADAA", "FCFBEB");
            Glaze("SpringTail", 7, "589B9B");
            Glaze("SpringFoam", 8, "7FAEA8", "FBF9EB");
            Glaze("Wash", 2, "A6B9B6");
            Glaze("Distance", 2, "C6CEC5");
            Glaze("Sun", 3, "D5654D");
            Glaze("CloudBank", 4, "B7CACA", "F3F0E4");
            Glaze("Spray", 4, "D9DDD2", "FFFAED");
            return bank;
        }

        public static void Bake()
        {
            var importer = (ModelImporter)AssetImporter.GetAtPath(Model);
            if (importer == null) throw new InvalidOperationException("[InkPass] 先运行 Blender assemble.py");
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
                var weather = root.AddComponent<InkPassWeather>();
                var mist = new List<Transform>();
                var seals = new List<Transform>();
                var details = new List<Renderer>();
                var distance = new List<Transform>();
                var curtain = new List<Renderer>();
                int shores = 0;
                foreach (MeshRenderer r in root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    string key = r.name;
                    var slots = r.sharedMaterials;
                    for (int i = 0; i < slots.Length; i++)
                    {
                        string name = slots[i] == null ? "空材质" : slots[i].name;
                        if (!palette.TryGetValue(name, out slots[i]))
                            throw new InvalidOperationException("[InkPass] 未注册材质槽 " + key + "/" + name);
                    }
                    r.sharedMaterials = slots;
                    bool land = key.StartsWith("Bank_", StringComparison.Ordinal);
                    bool cover = key.StartsWith("Cover_", StringComparison.Ordinal);
                    if (land || cover) r.gameObject.AddComponent<TerrainSurfaceMarker>();
                    if (land) shores++;
                    else details.Add(r);
                    if (key.StartsWith("Mist_", StringComparison.Ordinal)) mist.Add(r.transform);
                    if (key.StartsWith("Seal_", StringComparison.Ordinal))
                    {
                        seals.Add(r.transform);
                        r.gameObject.AddComponent<OutlineSeparate>();
                    }
                    else r.gameObject.AddComponent<OutlineGroup>();
                    if (key == "Waterwheel") weather.waterwheel = r.transform;
                    if (key == "MillImpact") weather.millImpact = r.transform;
                    if (key == "SunDisk" || key.StartsWith("FarRidge", StringComparison.Ordinal))
                        distance.Add(r.transform);
                    if (key == "Foothills" || key == "Fall_0" || key == "Fall_1" || key == "Fall_2" ||
                        key == "OldPine_22" || key == "OldPine_23") curtain.Add(r);
                    if (slots[0].shader.name == "CheckersBrawl/PixelInkPass" || key == "Foothills")
                        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
                if (shores != Read<LevelDefinition>(LevelPath).Data.terrain.islands.Count ||
                    weather.waterwheel == null || weather.millImpact == null || mist.Count < 3 || seals.Count == 0)
                    throw new InvalidOperationException("[InkPass] 岸线、水碓、激水飞白、云层或印石缺件");
                weather.mist = mist.ToArray();
                weather.seals = seals.ToArray();
                weather.details = details.ToArray();
                weather.distanceLayer = distance.ToArray();
                weather.backCurtain = curtain.ToArray();
                PrefabUtility.SaveAsPrefabAsset(root, Prefab, out var ok);
                if (!ok) throw new InvalidOperationException("[InkPass] 写入场景套件失败");
                Debug.Log("[InkPass] 可站岸线 " + shores + "；云带 " + mist.Count);
            }
            finally { Object.DestroyImmediate(root); }
        }

        public static bool BuildScene()
        {
            var definition = Read<LevelDefinition>(LevelPath);
            var data = definition.Data;
            if (!PixelartLevelScene.TryGetPlayable(data.levelNumber, out var view))
                throw new InvalidOperationException("[InkPass] 未登记取景表");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var entry = new GameObject("InkPass").AddComponent<InkPassSceneEntry>();
            entry.level = definition;
            var runtime = entry.runtime = new GameObject("Battle");
            runtime.SetActive(false);
            PrefabUtility.InstantiatePrefab(Read<GameObject>(Rig), runtime.transform);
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
                    throw new InvalidOperationException("[InkPass] 出生点不在崖上 " + u.x + "," + u.z);
            }
            foreach (var c in board.GetComponentsInChildren<MeshCollider>(true))
                Object.DestroyImmediate(c.gameObject);
            var sun = PixelartStageKit.CreateSunAndAmbient(preview.transform, true);
            sun.transform.rotation = Quaternion.Euler(44, 132, 0);
            sun.color = Hex("FFFBF0");
            sun.shadowStrength = .62f;
            sun.intensity = 1.06f;
            var go = new GameObject("OverviewCamera") { tag = "MainCamera" };
            go.transform.SetParent(preview.transform);
            var cam = go.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 26.8f;
            cam.nearClipPlane = .3f;
            cam.farClipPlane = 250;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Hex("EDE5D4");
            var offset = PixelartPilotScene.CameraDirection(30, PixelartLevelScene.AzimuthFor(view));
            go.transform.position = view.Target + offset * 94;
            go.transform.rotation = Quaternion.LookRotation(-offset);
            var rig = go.AddComponent<PixelartCameraRig>();
            rig.deriveOrthographicSize = false;
            rig.sun = sun;
            rig.runInEditMode = true;
            string path = SceneNames.PathOf(view.SceneName);
            if (!EditorSceneManager.SaveScene(scene, path))
                throw new InvalidOperationException("[InkPass] 写入独立场景失败");
            PixelartStageKit.RegisterScene(path, "[InkPass]");
            Debug.Log("[InkPass] 独立场景 " + path + "；出生点 " + data.units.Count);
            return true;
        }
    }
}
