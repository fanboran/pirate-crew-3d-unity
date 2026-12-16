using System;
using System.Collections.Generic;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Levels;
using CheckersBrawl.Battle.Terrain;
using CheckersBrawl.Core;
using CheckersBrawl.Data.Levels;
using CheckersBrawl.EditorTools.SceneKits;
using CheckersBrawl.Rendering.Pixelart;
using CheckersBrawl.SceneArt;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CheckersBrawl.EditorTools
{
    [SceneKitBaker("switchyard", 7, new[] { 1 }, SwitchyardBaker.Model, SwitchyardBaker.Prefab,
        "tools/blender/scene/switchyard/assemble.py")]
    public static class SwitchyardBaker
    {
        internal const string Model = "Assets/Art/Models/SceneKit/Switchyard.fbx";
        internal const string Prefab = "Assets/Art/Models/SceneKit/Switchyard.prefab";
        internal const string LevelPath = "Assets/Data/Levels/switchyard.asset";
        const string Rig = "Assets/Prefabs/CheckersBrawl/Battle/BattleRig.prefab";
        const string Materials = "Assets/Art/Materials/Switchyard";

        [MenuItem("CheckersBrawl/关卡/零号交换机/同步数据、套件与独立场景")]
        public static void Build()
        {
            LevelDataMigrator.MigrateAll();
            LevelAssetLibrary.Reset();
            SceneKitBakeRegistry.BuildOne("switchyard");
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
            if (obj == null) throw new InvalidOperationException("[Switchyard] 缺少 " + path);
            return obj;
        }

        static Material Paint(string key, string shaderName)
        {
            string path = Materials + "/" + key + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader shader = Read<Shader>("Assets/Resources/PixelartShaders/" + shaderName + ".shader");
            if (mat == null)
            {
                mat = new Material(shader) { name = key };
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.shader = shader;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>装配链第②步；只有承重板与机柜外壳进战斗碰撞，接线不挡跳。</summary>
        public static void Bake()
        {
            var importer = (ModelImporter)AssetImporter.GetAtPath(Model);
            if (importer == null) throw new InvalidOperationException("[Switchyard] 先运行 Blender assemble.py");
            if (!importer.useFileScale || !importer.bakeAxisConversion || importer.importAnimation ||
                importer.materialImportMode != ModelImporterMaterialImportMode.None ||
                importer.meshCompression != ModelImporterMeshCompression.Off)
            {
                importer.useFileScale = true;
                importer.bakeAxisConversion = true;
                importer.importAnimation = false;
                importer.meshCompression = ModelImporterMeshCompression.Off;
                importer.materialImportMode = ModelImporterMaterialImportMode.None;
                importer.SaveAndReimport();
            }
            PixelartStageKit.EnsureFolder(Materials);
            Material circuit = Paint("Electronics", "PixelSwitchyard");
            Material clock = Paint("Clockwork", "PixelSwitchyard");
            clock.SetFloat("_Housing", 1);
            Material rain = Paint("GreenRain", "PixelCyberVoid");
            rain.SetColor("_BaseColor", PixelartStageKit.Hex("03140F"));
            rain.SetColor("_GridColor", PixelartStageKit.Hex("0A362C"));
            rain.SetColor("_EmblemColor", PixelartStageKit.Hex("108344"));
            rain.SetColor("_AccentColor", PixelartStageKit.Hex("78CD93"));
            rain.SetFloat("_CellSize", 12f);
            rain.SetFloat("_ScrollSpeed", .91f);
            var src = Read<GameObject>(Model);
            var root = (GameObject)PrefabUtility.InstantiatePrefab(src);
            try
            {
                var signal = root.AddComponent<SwitchyardSignal>();
                var details = new List<Renderer>();
                int decks = 0;
                foreach (MeshRenderer r in root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    string id = r.gameObject.name;
                    bool walk = id.StartsWith("Deck_", StringComparison.Ordinal);
                    bool cover = id.StartsWith("Stop_", StringComparison.Ordinal);
                    bool set = id == "Halo" || id == "Eye" || id == "Rotor";
                    if (id == "Eye") signal.iris = r.transform;
                    if (id == "Rotor") signal.hand = r.transform;
                    if (walk) decks++;
                    if (walk || cover) r.gameObject.AddComponent<TerrainSurfaceMarker>();
                    else details.Add(r);
                    r.sharedMaterial = id == "Rain" ? rain : set ? clock : circuit;
                    if (!walk && !cover)
                        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
                signal.offMapDetails = details.ToArray();
                if (signal.hand == null || signal.iris == null ||
                    decks != Read<LevelDefinition>(LevelPath).Data.terrain.islands.Count)
                    throw new InvalidOperationException("[Switchyard] 图纸与模型上的可站面、时钟不一致");
                PrefabUtility.SaveAsPrefabAsset(root, Prefab, out bool saved);
                if (!saved) throw new InvalidOperationException("[Switchyard] 无法保存预制体");
                Debug.Log("[Switchyard] 板卡 " + decks + "，非碰撞组 " + details.Count);
            }
            finally { Object.DestroyImmediate(root); }
        }

        /// <summary>编辑器整图预览和 Play 战斗共用同一套预制体。预览根不随玩家构建打包。</summary>
        public static bool BuildScene()
        {
            var definition = Read<LevelDefinition>(LevelPath);
            var data = definition.Data;
            if (!PixelartLevelScene.TryGetPlayable(data.levelNumber, out var view))
                throw new InvalidOperationException("[Switchyard] 取景表缺失");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var entry = new GameObject("Switchyard").AddComponent<SwitchyardSceneEntry>();
            entry.level = definition;
            var runtime = entry.runtime = new GameObject("Battle");
            runtime.SetActive(false);
            PrefabUtility.InstantiatePrefab(Read<GameObject>(Rig), runtime.transform);
            var preview = entry.preview = new GameObject("Overview") { tag = "EditorOnly" };
            var board = (GameObject)PrefabUtility.InstantiatePrefab(Read<GameObject>(Prefab), preview.transform);
            var placement = data.bakedPieces[0];
            board.transform.position = new Vector3(placement.x,placement.y,placement.z);
            TerrainSurfaceRules.EnsureColliders(board);
            Physics.SyncTransforms();
            foreach (var u in data.units)
            {
                if (!Physics.Raycast(new Vector3(u.x, 60, u.z), Vector3.down, out var hit, 100,
                        BattleLayers.TerrainMask, QueryTriggerInteraction.Ignore) ||
                    !hit.collider.transform.parent.name.StartsWith("Deck_", StringComparison.Ordinal))
                    throw new InvalidOperationException("[Switchyard] 出生点不在甲板 " + u.x + "," + u.z);
            }
            // 碰撞只用于烘焙期对账；进入战斗后由 RuntimeSceneArt 正常建立。
            foreach (var c in board.GetComponentsInChildren<MeshCollider>())
                Object.DestroyImmediate(c.gameObject);
            var light = PixelartStageKit.CreateSunAndAmbient(preview.transform, true);
            var go = new GameObject("OverviewCamera") { tag = "MainCamera" };
            go.transform.SetParent(preview.transform);
            var cam = go.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 20.25f;
            cam.nearClipPlane = .3f;
            cam.farClipPlane = 250;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = PixelartStageKit.Hex("03140F");
            var offset = PixelartPilotScene.CameraDirection(30, PixelartLevelScene.AzimuthFor(view));
            go.transform.position = view.Target + offset * 80;
            go.transform.rotation = Quaternion.LookRotation(-offset);
            var rig = go.AddComponent<PixelartCameraRig>();
            rig.deriveOrthographicSize = false;
            rig.sun = light;
            rig.runInEditMode = true;
            string path = SceneNames.PathOf(view.SceneName);
            if (!EditorSceneManager.SaveScene(scene,path))
                throw new InvalidOperationException("[Switchyard] 场景写入失败");
            PixelartStageKit.RegisterScene(path, "[Switchyard]");
            Debug.Log("[Switchyard] 独立场景 " + path + "，出生点核验 " + data.units.Count);
            return true;
        }
    }
}
