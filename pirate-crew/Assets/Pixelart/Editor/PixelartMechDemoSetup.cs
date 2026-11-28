using System.Collections.Generic;
using PirateCrew.EditorTools.BuildSystem;
using PirateCrew.Rendering;
using PirateCrew.Rendering.Pixelart;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PirateCrew.EditorTools
{
    /// <summary>
    /// 机械标准件示范场景：`MechDemo.fbx` → 云海同款 PostLineToonLit 材质 + CloudSeaWater 海面
    /// → `Assets/Scenes/Pixelart/PixelartMechDemo.unity`。
    ///
    /// 口径：2:1 等距（30°/45° 正交）、4 色带、Bayer 0.21、冷紫阴影偏移、1px 凸棱亮边；
    /// 平台间距 8～13 m（工程跳跃参数 30 m/s / MaxJumpGap 13 m）。
    /// </summary>
    public static class PixelartMechDemoSetup
    {
        public const string LogTag = "[PixelartMechDemo]";
        public const string SceneName = "PixelartMechDemo";
        public const int LevelNumber = 90;

        const string ModelPath = "Assets/Art/Models/SceneKit/MechDemo.fbx";
        const string WaterShaderPath = "PixelartShaders/CloudSeaClearWater";
        const string WaterShaderName = "PirateCrew/CloudSea/CloudSeaClearWater";

        struct SlotDef
        {
            public string Name;
            public string Hex;
            public float Smoothness;
            public float Metallic;
            public Color Shadow;
            public Color Highlight;

            public SlotDef(string name, string hex, float smoothness, float metallic,
                Color shadow, Color highlight)
            {
                Name = name;
                Hex = hex;
                Smoothness = smoothness;
                Metallic = metallic;
                Shadow = shadow;
                Highlight = highlight;
            }
        }

        // 烤漆主色 + 冷银骨架；阴影乘色统一偏深蓝/紫，高光乘色偏暖白。
        static readonly SlotDef[] Slots =
        {
            new SlotDef("ME_Red", "D9433A", 0.40f, 0.05f,
                new Color(0.52f, 0.42f, 0.62f, 1f), new Color(1.06f, 0.98f, 0.92f, 1f)),
            new SlotDef("ME_Yellow", "F2B32C", 0.40f, 0.05f,
                new Color(0.62f, 0.48f, 0.72f, 1f), new Color(1.08f, 1.02f, 0.94f, 1f)),
            new SlotDef("ME_Blue", "2F6FD0", 0.40f, 0.05f,
                new Color(0.42f, 0.50f, 0.80f, 1f), new Color(1.02f, 1.03f, 1.06f, 1f)),
            new SlotDef("ME_Green", "2FA36B", 0.40f, 0.05f,
                new Color(0.42f, 0.55f, 0.72f, 1f), new Color(1.02f, 1.04f, 0.96f, 1f)),
            new SlotDef("ME_Orange", "E8782E", 0.40f, 0.05f,
                new Color(0.58f, 0.42f, 0.62f, 1f), new Color(1.08f, 1.00f, 0.90f, 1f)),
            new SlotDef("ME_Cream", "F2E6CF", 0.45f, 0.00f,
                new Color(0.55f, 0.60f, 0.78f, 1f), new Color(1.04f, 1.02f, 0.98f, 1f)),
            new SlotDef("ME_Silver", "B9C3CC", 0.55f, 0.45f,
                new Color(0.45f, 0.52f, 0.72f, 1f), new Color(1.10f, 1.10f, 1.08f, 1f)),
            new SlotDef("ME_SilverDark", "6F7C88", 0.48f, 0.35f,
                new Color(0.40f, 0.46f, 0.62f, 1f), new Color(1.04f, 1.05f, 1.05f, 1f)),
            new SlotDef("ME_Gunmetal", "4A5560", 0.38f, 0.25f,
                new Color(0.35f, 0.40f, 0.55f, 1f), new Color(1.00f, 1.00f, 1.00f, 1f)),
            new SlotDef("ME_Black", "2A2E36", 0.35f, 0.10f,
                new Color(0.45f, 0.45f, 0.55f, 1f), new Color(1.00f, 1.00f, 1.00f, 1f)),
            new SlotDef("ME_Glow", "6FE6E0", 0.55f, 0.00f,
                new Color(0.75f, 0.92f, 0.96f, 1f), new Color(1.25f, 1.25f, 1.25f, 1f)),
            new SlotDef("ME_Glass", "1E3A4A", 0.65f, 0.10f,
                new Color(0.45f, 0.65f, 0.90f, 1f), new Color(1.15f, 1.15f, 1.15f, 1f)),
        };

        [MenuItem("PirateCrew/Pixelart/烘焙机械标准件示范场景")]
        public static void BuildAll()
        {
            AssetDatabase.Refresh();
            if (!ApplyImportSettings())
                return;

            if (!PixelartLevelScene.TryGet(LevelNumber, out PixelartLevelScene.View view))
            {
                Debug.LogError(LogTag + " 取景表没有 Level " + LevelNumber + "，先补 PixelartLevelScene。");
                return;
            }

            // 材质资产 + FBX 槽重映射
            var bySlot = new Dictionary<string, Material>();
            var importer = AssetImporter.GetAtPath(ModelPath) as ModelImporter;
            foreach (SlotDef def in Slots)
            {
                Material mat = PixelartStageKit.EnsureMaterial("MechDemo_" + def.Name,
                    PixelartStageKit.Hex(def.Hex), 4f);
                if (mat == null)
                {
                    Debug.LogError(LogTag + " 材质没造出来：" + def.Name);
                    return;
                }
                ConfigureMechanical(mat, def);
                bySlot[def.Name] = mat;
                if (importer != null)
                    importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), def.Name), mat);
            }
            if (importer != null)
                importer.SaveAndReimport();

            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var root = new GameObject("PixelartMechDemo");
            var kitRoot = new GameObject("Kit");
            kitRoot.transform.SetParent(root.transform, false);

            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            if (asset == null)
            {
                Debug.LogError(LogTag + " 模型读不到：" + ModelPath);
                return;
            }
            GameObject content = PrefabUtility.InstantiatePrefab(asset) as GameObject;
            if (content == null)
                content = Object.Instantiate(asset);
            content.name = "MechDemo";
            content.transform.SetParent(kitRoot.transform, false);
            content.transform.localPosition = Vector3.zero;

            int swapped = SwapKitMaterials(kitRoot, bySlot);
            AssertKitShaders(kitRoot);

            // 海面：云海同款透明水 + 深水底板
            Material sea = CreateWaterMaterial();
            if (sea != null)
            {
                GameObject seaGo = PixelartStageKit.NewPrimitive(PrimitiveType.Plane, "Sea", root.transform, sea);
                seaGo.transform.position = new Vector3(12f, -3.0f, 3f);
                seaGo.transform.localScale = new Vector3(13f, 1f, 13f);
                seaGo.GetComponent<MeshRenderer>().receiveShadows = false;
            }
            Material deep = PixelartStageKit.EnsureMaterial("MechDemo_SeaDeep",
                PixelartStageKit.Hex("14525E"), 4f, outlinePixels: 0f);
            if (deep != null)
            {
                ConfigureMechanical(deep, new SlotDef("ME_SeaDeep", "1F6F7A", 0.30f, 0f,
                    new Color(0.50f, 0.62f, 0.80f, 1f), new Color(1.02f, 1.02f, 1.02f, 1f)));
                GameObject deepGo = PixelartStageKit.NewPrimitive(PrimitiveType.Plane, "SeaDeep",
                    root.transform, deep);
                deepGo.transform.position = new Vector3(12f, -3.25f, 3f);
                deepGo.transform.localScale = new Vector3(13.5f, 1f, 13.5f);
                deepGo.GetComponent<MeshRenderer>().receiveShadows = false;
            }

            Light sun = PixelartStageKit.CreateSunAndAmbient(root.transform, castShadows: true);

            var camGo = new GameObject("MechDemoCamera");
            camGo.tag = "MainCamera";
            camGo.transform.SetParent(root.transform, false);
            Vector3 target = view.Target;
            Vector3 dir = PixelartPilotScene.CameraDirection(
                PixelartPilotScene.PitchDegrees, PixelartLevelScene.AzimuthFor(view));
            camGo.transform.position = target + dir * PixelartLevelScene.CameraDistanceFor(view);
            camGo.transform.LookAt(target);
            var camera = camGo.AddComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = view.WideVisibleMeters * 0.5f;
            camera.nearClipPlane = 0.3f;
            camera.farClipPlane = 300f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = PixelartStageKit.Hex("BFE4F0");
            camGo.AddComponent<AudioListener>();
            var rig = camGo.AddComponent<PixelartCameraRig>();
            rig.pixelScale = PixelartPilotScene.PixelScale;
            rig.worldPerPixel = PixelartLevelScene.WorldPerPixel(view.WideVisibleMeters);
            rig.sun = sun;

            string scenePath = BuildScenes.PathOf(SceneName);
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(), scenePath);
            PixelartStageKit.RegisterScene(scenePath, LogTag);
            Debug.Log(LogTag + " 场景完成：" + scenePath + "；材质换 " + swapped
                + " 槽；出图 -pixelartOut <dir> -pixelartLevel " + LevelNumber);
        }

        static bool ApplyImportSettings()
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath) == null)
                AssetDatabase.ImportAsset(ModelPath, ImportAssetOptions.ForceUpdate);
            var importer = AssetImporter.GetAtPath(ModelPath) as ModelImporter;
            if (importer == null)
            {
                Debug.LogError(LogTag + " 找不到模型 " + ModelPath);
                return false;
            }
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            importer.useFileUnits = true;
            importer.useFileScale = true;
            importer.globalScale = 1f;
            importer.bakeAxisConversion = true;
            importer.importAnimation = false;
            importer.importBlendShapes = false;
            importer.importCameras = false;
            importer.importLights = false;
            importer.SaveAndReimport();
            return true;
        }

        static void ConfigureMechanical(Material mat, SlotDef def)
        {
            mat.SetFloat("_UseToneColors", 1f);
            mat.SetColor("_ShadowColor", def.Shadow);
            mat.SetColor("_HighlightColor", def.Highlight);
            mat.SetFloat("_Smoothness", def.Smoothness);
            mat.SetFloat("_Metallic", def.Metallic);
            mat.SetFloat("_CreaseMode", 2f);
            mat.SetFloat("_NoOutline", 0f);
            // 机械件用硬色带、关 Bayer：参考图是干净的大色块，抖动会把 1px 线脚读成虚线。
            mat.SetFloat("_UseDither", 0f);
            mat.SetFloat("_DitherStrength", 0f);
            mat.SetFloat("_ThresholdGradientSize", 0f);
            mat.renderQueue = 2000;
            EditorUtility.SetDirty(mat);
        }

        static int SwapKitMaterials(GameObject kitRoot, Dictionary<string, Material> bySlot)
        {
            int swapped = 0;
            foreach (MeshRenderer renderer in kitRoot.GetComponentsInChildren<MeshRenderer>(true))
            {
                Material[] src = renderer.sharedMaterials;
                Material[] dst = new Material[src.Length];
                for (int i = 0; i < src.Length; i++)
                {
                    string key = src[i] != null ? src[i].name : string.Empty;
                    Material replacement;
                    bySlot.TryGetValue(key, out replacement);
                    if (replacement == null)
                    {
                        foreach (var pair in bySlot)
                        {
                            if (key.EndsWith(pair.Key))
                            {
                                replacement = pair.Value;
                                break;
                            }
                        }
                    }
                    if (replacement == null)
                    {
                        Debug.LogError(LogTag + " 未映射材质：" + renderer.name + " / " + key);
                        dst[i] = src[i];
                    }
                    else
                    {
                        dst[i] = replacement;
                        swapped++;
                    }
                }
                renderer.sharedMaterials = dst;
            }
            return swapped;
        }

        static void AssertKitShaders(GameObject kitRoot)
        {
            int total = 0;
            foreach (MeshRenderer renderer in kitRoot.GetComponentsInChildren<MeshRenderer>(true))
            {
                foreach (Material mat in renderer.sharedMaterials)
                {
                    total++;
                    if (mat == null || mat.shader == null
                        || mat.shader.name != RenderGlobals.ToonLitShaderName)
                    {
                        Debug.LogError(LogTag + " 异物 shader：\"" + renderer.name + "\" → "
                            + (mat != null && mat.shader != null ? mat.shader.name : "<无>"));
                    }
                }
            }
            Debug.Log(LogTag + " 物体材质口径检查：" + total + " 槽。");
        }

        static Material CreateWaterMaterial()
        {
            Shader shader = Resources.Load<Shader>(WaterShaderPath);
            if (shader == null)
                shader = Shader.Find(WaterShaderName);
            if (shader == null)
            {
                Debug.LogError(LogTag + " 海面 shader 摸不到：" + WaterShaderName);
                return null;
            }

            string path = PixelartStageKit.MaterialFolder + "/MechDemo_SeaSurface.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader) { name = "MechDemo_SeaSurface" };
                AssetDatabase.CreateAsset(mat, path);
            }
            else
            {
                mat.shader = shader;
            }

            // 云海开阔海面：清澈透明水；水色/折射/亮带/碎金按云海材质口径。
            mat.SetColor("_SunWaterColor", new Color(0.13f, 0.58f, 0.64f, 1f));
            mat.SetColor("_ShadowWaterColor", new Color(0.13f, 0.58f, 0.64f, 1f));
            mat.SetFloat("_WaterOpacity", 1.0f);
            mat.SetFloat("_ShadowOpacity", 0.0f);
            mat.SetFloat("_ShadowStep", 0.0f);
            mat.SetFloat("_RefractionPixels", 0.0f);
            mat.SetFloat("_WobbleCell", 0.33f);
            mat.SetFloat("_CrestEnable", 0f);
            mat.SetFloat("_SparkleEnable", 0f);
            mat.SetFloat("_WaveAmplitude", 0.02f);
            mat.SetFloat("_WaveLength", 7f);
            mat.SetFloat("_WaveSpeed", 0.6f);
            mat.renderQueue = 3001;
            EditorUtility.SetDirty(mat);
            return mat;
        }
    }
}
