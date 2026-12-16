using System;
using System.IO;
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
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace CheckersBrawl.EditorTools
{
    [SceneKitBaker("flywheel",9,new[]{1},FlywheelBaker.Model,FlywheelBaker.Prefab,
        "tools/blender/scene/flywheel/assemble.py")]
    public static class FlywheelBaker
    {
        public const string Model="Assets/Art/Models/SceneKit/Flywheel.fbx";
        public const string Prefab="Assets/Art/Models/SceneKit/Flywheel.prefab";
        public const string Definition="Assets/Data/Levels/flywheel.asset";
        const string Golden="Assets/Data/Levels/_golden/flywheel.json";
        const string Rig="Assets/Prefabs/CheckersBrawl/Battle/BattleRig.prefab";
        const string Materials="Assets/Pixelart/Materials/MechDemo_";

        static T Asset<T>(string path) where T:Object
        {
            var value=AssetDatabase.LoadAssetAtPath<T>(path);
            if (value==null) throw new FileNotFoundException("[Flywheel] 资源缺失："+path);
            return value;
        }

        [MenuItem("CheckersBrawl/关卡/飞轮总装厂/装配关卡、套件与独立场景")]
        public static void Build()
        {
            string raw=File.ReadAllText(Golden);
            var level=LevelAssetJson.ReadLevel(raw);
            string canonical=LevelAssetJson.Write(level);
            if (raw!=canonical)
                File.WriteAllText(Golden,canonical,new System.Text.UTF8Encoding(false));
            LevelDataMigrator.MigrateAll();
            LevelAssetLibrary.Reset();
            SceneKitBakeRegistry.BuildOne("flywheel");
            SceneKitBakeRegistry.Verify();
            SceneAssetManifestBuilder.BuildAll();
            var report=LevelAssetValidator.Validate();
            if (report.Errors.Count!=0)
                throw new InvalidDataException(string.Join("\n",report.Errors));
            BuildScene();
            AssetDatabase.SaveAssets();
        }

        public static void Bake()
        {
            var importer=AssetImporter.GetAtPath(Model) as ModelImporter;
            if (importer==null) throw new FileNotFoundException("先运行 flywheel/assemble.py。");
            if (!importer.useFileScale || !importer.bakeAxisConversion || importer.importAnimation ||
                importer.materialImportMode!=ModelImporterMaterialImportMode.ImportStandard ||
                importer.meshCompression!=ModelImporterMeshCompression.Off)
            {
                importer.materialImportMode=ModelImporterMaterialImportMode.ImportStandard;
                importer.useFileScale=true;
                importer.globalScale=1;
                importer.bakeAxisConversion=true;
                importer.meshCompression=ModelImporterMeshCompression.Off;
                importer.importAnimation=false;
                importer.importLights=importer.importCameras=false;
                importer.SaveAndReimport();
            }
            var root=(GameObject)PrefabUtility.InstantiatePrefab(Asset<GameObject>(Model));
            try
            {
                // 原封不动引用两张机械试验场的色板、冷银边光、Bayer 及透明水材质。
                int seats=0;
                foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    string key=r.gameObject.name;
                    if (key=="SeaSurface" || key=="SeaDeepFlat")
                    {
                        r.sharedMaterial=Asset<Material>(Materials+key+".mat");
                        r.shadowCastingMode=ShadowCastingMode.Off;
                        r.receiveShadows=key=="SeaSurface";
                        continue;
                    }
                    var slots=r.sharedMaterials;
                    for(int i=0;i<slots.Length;i++)
                    {
                        if (slots[i]==null || !slots[i].name.StartsWith("ME_",StringComparison.Ordinal))
                            throw new InvalidDataException("没有登记机械烤漆："+key+" "+slots[i]);
                        slots[i]=Asset<Material>(Materials+slots[i].name+".mat");
                    }
                    r.sharedMaterials=slots;
                    bool deck=key.StartsWith("Deck_",StringComparison.Ordinal);
                    if (deck) seats++;
                    if (deck || key=="FlyDeck" || key.StartsWith("Stop_",StringComparison.Ordinal) ||
                        (key.StartsWith("Anim_",StringComparison.Ordinal) && key.EndsWith("_Base",StringComparison.Ordinal)))
                        r.gameObject.AddComponent<TerrainSurfaceMarker>();
                }
                if (seats!=Asset<LevelDefinition>(Definition).Data.terrain.islands.Count)
                    throw new InvalidDataException("承重板与图纸数量不一致。");

                Transform Part(string id)
                {
                    var tr=root.transform.Find(id);
                    if (tr==null) throw new InvalidDataException("缺运动件："+id);
                    return tr;
                }
                root.AddComponent<MechDemoMotion>();
                var shadow=root.AddComponent<SceneSunShadow>();
                var settings=new SerializedObject(shadow);
                settings.FindProperty("shadowStrength").floatValue=.65f;
                settings.ApplyModifiedPropertiesWithoutUndo();
                var motion=root.AddComponent<FlywheelMotion>();
                motion.wheel=Part("FlywheelDrive");
                motion.rod=Part("FlywheelLink");
                motion.slide=Part("FlywheelSlide");
                motion.lift=Part("HoistCar");
                motion.saddle=Part("HoistSaddle");
                motion.dial=Part("IndexRing");
                FlywheelMotion.Scout Scout(string id) => new FlywheelMotion.Scout {
                    pod=Part(id), west=Part(id+"W"), east=Part(id+"E")
                };
                motion.redPod=Scout("ScoutRed");
                motion.bluePod=Scout("ScoutBlue");
                var ferry=root.AddComponent<FlywheelFerry>();
                ferry.deck=Part("FlyDeck");
                ferry.cabin=Part("FlyCabin");
                ferry.go=Part("FlyGo");
                ferry.last=Part("FlyLast");
                ferry.fans=new[]{Part("FlyFan0"),Part("FlyFan1"),Part("FlyFan2"),Part("FlyFan3")};
                // 编辑器总览停在首站；离港灯和巡航灯不能同时出现在同一片表面。
                ferry.last.gameObject.SetActive(false);
                FlywheelTransfer.Line Line(string key,Vector3 dir) => new FlywheelTransfer.Line {
                    floor=Part("Deck_"+key).GetComponent<MeshRenderer>(),
                    chain=Part("Chain_"+key),lights=Part("Pilot_"+key),treads=Part("Tread_"+key),
                    step=5.5f,localDirection=dir
                };
                root.AddComponent<FlywheelTransfer>().lines=new[]{
                    Line("RollOut",Vector3.right),Line("RollIn",Vector3.forward)
                };
                PrefabUtility.SaveAsPrefabAsset(root,Prefab,out bool ok);
                if (!ok) throw new InvalidDataException("预制体烘焙失败。");
                Debug.Log("[Flywheel] 承重甲板 "+seats+"，地形与可落掩体 "+
                    root.GetComponentsInChildren<TerrainSurfaceMarker>(true).Length);
            }
            finally { Object.DestroyImmediate(root); }
        }

        public static bool BuildScene()
        {
            var definition=Asset<LevelDefinition>(Definition);
            var level=definition.Data;
            if (!PixelartLevelScene.TryGetPlayable(level.levelNumber,out var view))
                throw new InvalidDataException("取景表缺少飞轮总装厂。");
            var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            var entry=new GameObject("Flywheel").AddComponent<PlayableStageEntry>();
            entry.level=definition;
            entry.battle=new GameObject("Battle");
            entry.battle.SetActive(false);
            PrefabUtility.InstantiatePrefab(Asset<GameObject>(Rig),entry.battle.transform);
            entry.editorOnly=new GameObject("Overview"){tag="EditorOnly"};
            var preview=entry.editorOnly.transform;
            var board=(GameObject)PrefabUtility.InstantiatePrefab(Asset<GameObject>(Prefab),preview);
            var place=level.bakedPieces[0];
            board.transform.SetPositionAndRotation(new Vector3(place.x,place.y,place.z),
                Quaternion.Euler(0,place.yawDeg,0)*board.transform.localRotation);
            TerrainSurfaceRules.EnsureColliders(board);
            Physics.SyncTransforms();
            foreach (var u in level.units)
            {
                if (!Physics.Raycast(new Vector3(u.x,60,u.z),Vector3.down,out var hit,80,
                        BattleLayers.TerrainMask,QueryTriggerInteraction.Ignore) ||
                    !hit.collider.transform.parent.name.StartsWith("Deck_",StringComparison.Ordinal))
                    throw new InvalidDataException("出生点没有落在指定站面："+u.x+","+u.z);
                Debug.Log("[Flywheel] "+u.typeName+" "+hit.collider.transform.parent.name+" "+hit.point);
            }
            foreach(var proxy in board.GetComponentsInChildren<MeshCollider>(true))
                Object.DestroyImmediate(proxy.gameObject);
            var sun=PixelartStageKit.CreateSunAndAmbient(preview,true);
            var go=new GameObject("FactoryCamera"){tag="MainCamera"};
            go.transform.SetParent(preview);
            var cam=go.AddComponent<Camera>();
            cam.orthographic=true;
            cam.orthographicSize=23.1f;
            cam.nearClipPlane=.25f;
            cam.farClipPlane=240;
            cam.backgroundColor=PixelartStageKit.Hex("1E7381");
            cam.clearFlags=CameraClearFlags.SolidColor;
            var offset=PixelartPilotScene.CameraDirection(30,PixelartLevelScene.AzimuthFor(view));
            go.transform.SetPositionAndRotation(view.Target+Vector3.up*5.3f+offset*31f,
                Quaternion.LookRotation(-offset));
            var rig=go.AddComponent<PixelartCameraRig>();
            rig.deriveOrthographicSize=false;
            rig.runInEditMode=true;
            rig.sun=sun;
            string path=SceneNames.PathOf(view.SceneName);
            if(!EditorSceneManager.SaveScene(scene,path)) throw new InvalidDataException(path);
            PixelartStageKit.RegisterScene(path,"[Flywheel]");
            return true;
        }
    }
}
