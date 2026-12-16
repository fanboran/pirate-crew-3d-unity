using System;
using System.IO;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Levels;
using CheckersBrawl.Battle.Terrain;
using CheckersBrawl.Data.Levels;
using CheckersBrawl.Rendering.Pixelart;
using CheckersBrawl.SceneArt;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
using Props = CheckersBrawl.Rendering.RenderGlobals.MaterialProps;

namespace CheckersBrawl.EditorTools.SceneKits
{
    /// <summary>熔日天炉的高低断层、可落柱顶和关卡布局由同一份 Blender 数据生成。</summary>
    [SceneKitBaker("sunfall", SunfallBaker.Number, new[] { 1 }, SunfallBaker.Model,
        SunfallBaker.Prefab, "tools/blender/scene/sunfall/assemble.py")]
    public static class SunfallBaker
    {
        public const int Number = 5;
        const string Dir = "Assets/Art/Models/SceneKit/Sunfall/";
        public const string Model = Dir + "Sunfall.fbx";
        public const string Prefab = Dir + "Sunfall.prefab";
        public const string Scene = "Assets/Scenes/Pixelart/PixelartSunfall.unity";
        const string Golden = "Assets/Data/Levels/_golden/sunfall.json";
        const string Tag = "[Sunfall] ";
        public static readonly Vector3 Center = new Vector3(32f, 3.35f, 32f);

        public static void Bake()
        {
            var importer = AssetImporter.GetAtPath(Model) as ModelImporter;
            if (importer == null) throw new FileNotFoundException(Model);
            if (!importer.useFileScale || !importer.bakeAxisConversion || importer.importAnimation ||
                importer.materialImportMode != ModelImporterMaterialImportMode.None || importer.addCollider)
            {
                importer.useFileScale = true;
                importer.bakeAxisConversion = true;
                importer.importAnimation = false;
                importer.materialImportMode = ModelImporterMaterialImportMode.None;
                importer.addCollider = false;
                importer.SaveAndReimport();
            }
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(Model);
            GameObject root = Object.Instantiate(model);
            try
            {
                root.name = "Sunfall";
                var dark = Basalt("Basalt_Dark", "2A2530");
                var warm = Basalt("Basalt_Warm", "4A2A2D");
                var ridge = Basalt("Basalt_Ridge", "38313D");
                var edge = Basalt("Basalt_Scarp", "3A2630");
                var far = Basalt("Basalt_Far", "4C2637");
                var cracks = Basalt("Basalt_Seams", "191420");
                var piping = Basalt("Forge_AmberPipe", "FF6E1A", 3, PixelartMaterialFactory.OutlinePriorityDefault);
                var steel = Paint("PixelMetal", "SunfallMetal");
                steel.SetColor(Props.BaseColor, PixelartStageKit.Hex("565E6E"));
                steel.SetFloat(Props.NoOutline, 0);
                // 仅铁砧桥发红热边光。地热格的 PixelMetal 默认边光偏黄，这里改用熔谷的热红。
                steel.SetColor(Props.RimLightColor, PixelartStageKit.Hex("FF2712"));
                EditorUtility.SetDirty(steel);
                var melt = Paint("PixelLavaSurface", "SunfallMelt");
                melt.SetFloat(Props.NoOutline, 1);
                melt.SetFloat(Props.CreaseMode, PixelartMaterialFactory.CreaseModeOff);
                melt.SetFloat(Props.OutlinePriority, PixelartMaterialFactory.OutlinePriorityGround);
                EditorUtility.SetDirty(melt);
                var fall = Paint("PixelLavaSurface", "SunfallFalls");
                fall.SetFloat("_FlowScale", .85f);
                fall.SetFloat("_FlowSpeed", 1.65f);
                fall.SetFloat("_CrackThreshold", .28f);
                fall.SetFloat("_HotThreshold", .62f);
                fall.SetFloat(Props.NoOutline, 0);
                EditorUtility.SetDirty(fall);
                var ash = Paint("SunfallCinder");
                var haze = Paint("PixelHeatHaze");
                haze.SetFloat("_ShiftPixels", 1.6f);
                haze.SetColor("_WarmTint", new Color(1f, .55f, .22f, .06f));
                EditorUtility.SetDirty(haze);
                foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    bool surface = r.name.StartsWith("Walk_", StringComparison.Ordinal);
                    if (surface) r.gameObject.AddComponent<TerrainSurfaceMarker>();
                    Material m;
                    switch (r.name)
                    {
                        case "Walk_Span": m = steel; break;
                        case "Scarp": m = edge; break;
                        case "Crust": case "Fissures": m = piping; break;
                        case "Walk_Vent": case "Walk_Tail": case "Walk_Estuary":
                        case "Walk_Flow": case "Walk_Cascade": case "Oxide": m = warm; break;
                        case "Walk_Crater": case "Walk_Horn": case "Walk_Lee":
                        case "Walk_Fault": case "Walk_Peninsula": case "Scoria": m = ridge; break;
                        case "Far": m = far; break;
                        case "Seams": m = cracks; break;
                        case "Melt": m = melt; break;
                        case "Falls": case "Spume": case "Bombs": m = fall; break;
                        case "Ash": m = ash; break;
                        case "Haze": m = haze; break;
                        case "Basalt": m = dark; break;
                        default:
                            if (!surface) throw new InvalidDataException(Tag + "未定义材质：" + r.name);
                            m = dark;
                            break;
                    }
                    r.sharedMaterials = new[] { m };
                    var mesh = r.GetComponent<MeshFilter>().sharedMesh;
                    if (mesh == null || mesh.subMeshCount != 1)
                        throw new InvalidDataException(Tag + "模型子网格错误：" + r.name);
                    bool shadow = m != melt && m != fall && m != haze && m != ash && m != far;
                    r.shadowCastingMode = shadow ? ShadowCastingMode.On : ShadowCastingMode.Off;
                    r.receiveShadows = shadow;
                    r.lightProbeUsage = LightProbeUsage.Off;
                    r.reflectionProbeUsage = ReflectionProbeUsage.Off;
                }
                root.AddComponent<SunfallDrive>();
                root.AddComponent<SceneSunShadow>();
                if (PrefabUtility.SaveAsPrefabAsset(root, Prefab) == null) throw new IOException(Prefab);
            }
            finally { Object.DestroyImmediate(root); }
        }

        static Material Basalt(string name, string hex, int bands = 4,
            float priority = PixelartMaterialFactory.OutlinePriorityGround)
        {
            var m = Paint("PostLineToonLit", name);
            PixelartMaterialFactory.Configure(m, PixelartStageKit.Hex(hex), bands,
                PixelartMaterialFactory.DefaultOutlinePixels);
            m.SetFloat(Props.CreaseMode, PixelartMaterialFactory.CreaseModeBrighten);
            m.SetFloat(Props.OutlinePriority, priority);
            m.SetFloat(Props.Smoothness, 0);
            m.SetFloat(Props.Metallic, 0);
            EditorUtility.SetDirty(m);
            return m;
        }

        static Material Paint(string shaderName, string name = null)
        {
            var shader = Shader.Find("CheckersBrawl/" + shaderName);
            if (shader == null) throw new InvalidDataException(Tag + shaderName);
            string path = Dir + (name ?? shaderName) + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(shader);
                AssetDatabase.CreateAsset(m, path);
            }
            if (m.shader != shader) m.shader = shader;
            return m;
        }

        [MenuItem("CheckersBrawl/关卡/熔日天炉/烘焙正式关与独立场景")]
        public static void Build()
        {
            var payload = LevelAssetJson.ReadLevel(File.ReadAllText(Golden));
            var problems = LevelAssetRules.Problems(payload);
            if (payload.levelNumber != Number || problems.Count != 0)
                throw new InvalidDataException(Tag + string.Join("；", problems));
            string canonical = LevelAssetJson.Write(payload);
            if (File.ReadAllText(Golden) != canonical)
                File.WriteAllText(Golden, canonical, new System.Text.UTF8Encoding(false));
            LevelDataMigrator.MigrateAll();
            LevelAssetLibrary.Reset();
            SceneKitBakeRegistry.BuildOne("sunfall");
            if (!BuildScene()) throw new InvalidDataException(Scene);
            AssetDatabase.SaveAssets();
        }

        public static bool BuildScene()
        {
            if (!LevelAssetLibrary.TryGetLevel(Number, out var payload) || payload.assetName != "sunfall")
                throw new InvalidDataException(Tag + "正式关卡清单没有熔日天炉。");
            var kit = AssetDatabase.LoadAssetAtPath<LevelSceneKitCatalog>(LevelSceneKitCatalog.AssetPath);
            if (kit == null || !kit.TryFindPiece(Number, payload.bakedPieces[0].pieceId, out var prefab))
                throw new InvalidDataException(Tag + "关卡套件未登记。");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var root = new GameObject("Sunfall");
            Light sun = PixelartStageKit.CreateSunAndAmbient(root.transform, true);
            sun.shadowStrength = 1;
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            instance.transform.SetParent(root.transform);
            var place = payload.bakedPieces[0];
            instance.transform.position = new Vector3(place.x, place.y, place.z);
            instance.transform.rotation = Quaternion.Euler(0, place.yawDeg, 0);
            int count = TerrainSurfaceRules.EnsureColliders(instance);
            Physics.SyncTransforms();
            if (count != payload.terrain.islands.Count)
                throw new InvalidDataException(Tag + "站面数与地图轮廓不符：" + count);
            var red = PixelartStageKit.CrewRed();
            var blue = PixelartStageKit.CrewBlue();
            var head = PixelartStageKit.CrewHead();
            for (int i = 0; i < payload.units.Count; i++)
            {
                var unit = payload.units[i];
                if (!Physics.Raycast(new Vector3(unit.x, 50, unit.z), Vector3.down, out var hit,
                    70, BattleLayers.TerrainMask, QueryTriggerInteraction.Ignore))
                    throw new InvalidDataException(Tag + "出生点不受支撑：" + i + " (" + unit.x + "," + unit.z + ")");
                Vector3 f = Center - hit.point;
                var crew = PixelartStageKit.PlaceCrew(root.transform, "Crew" + i + "_" + unit.typeName, hit.point,
                    Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg, unit.teamIndex == 0 ? red : blue, head, Tag);
                if (crew == null) throw new InvalidDataException(Tag + "单位预制体缺失");
                Debug.Log(Tag + "单位 " + i + " 支撑：" + hit.transform.parent.name + " " + hit.point);
            }

            var go = new GameObject("SunfallCamera");
            go.SetActive(false);
            go.tag = "MainCamera";
            go.transform.SetParent(root.transform, false);
            var cam = go.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 7.5f;
            cam.nearClipPlane = .05f;
            cam.farClipPlane = 200f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = PixelartStageKit.Hex("241227");
            cam.transform.position = Center + PixelartPilotScene.CameraDirection(30,45) * 45;
            cam.transform.LookAt(Center);
            go.AddComponent<AudioListener>();
            var rig = go.AddComponent<PixelartCameraRig>();
            rig.sun = sun;
            rig.runInEditMode = true;
            PixelartStageKit.AttachDebugOrbit(go, Center);
            go.SetActive(true);
            Debug.Log(Tag + "可落地块 " + count + "，出生支撑 " + payload.units.Count);
            return EditorSceneManager.SaveScene(scene, Scene);
        }
    }
}
