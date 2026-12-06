using System.Collections.Generic;
using CheckersBrawl.EditorTools.BuildSystem;
using CheckersBrawl.Rendering;
using CheckersBrawl.Rendering.Pixelart;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using MaterialProps = CheckersBrawl.Rendering.RenderGlobals.MaterialProps;

namespace CheckersBrawl.EditorTools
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
        public const int LevelNumber = 290;
        public const string AnimSceneName = "PixelartMechAnim";
        public const int AnimLevelNumber = 291;

        const string ModelPath = "Assets/Art/Models/SceneKit/MechDemo.fbx";
        const string AnimModelPath = "Assets/Art/Models/SceneKit/MechAnim.fbx";
        const string WaterShaderPath = "PixelartShaders/CloudSeaClearWater";
        const string WaterShaderName = "CheckersBrawl/CloudSea/CloudSeaClearWater";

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
        // 反光优化（SilverDark 候选）：提高 Smoothness 收紧高光斑、提高 Metallic 让高光吃固有色，
        // 减轻“纯白大块”的塑料感；边缘光只登记金属/玻璃槽，见 RimSlots。
        static readonly SlotDef[] Slots =
        {
            new SlotDef("ME_Red", "D9433A", 0.55f, 0.55f,
                new Color(0.52f, 0.42f, 0.62f, 1f), new Color(1.06f, 0.98f, 0.92f, 1f)),
            new SlotDef("ME_Yellow", "F7CB15", 0.55f, 0.55f,
                new Color(0.62f, 0.48f, 0.72f, 1f), new Color(1.08f, 1.02f, 0.94f, 1f)),
            new SlotDef("ME_Blue", "2F6FD0", 0.55f, 0.55f,
                new Color(0.42f, 0.50f, 0.80f, 1f), new Color(1.02f, 1.03f, 1.06f, 1f)),
            new SlotDef("ME_Green", "2FA36B", 0.55f, 0.55f,
                new Color(0.42f, 0.55f, 0.72f, 1f), new Color(1.02f, 1.04f, 0.96f, 1f)),
            new SlotDef("ME_Orange", "E8782E", 0.55f, 0.55f,
                new Color(0.58f, 0.42f, 0.62f, 1f), new Color(1.08f, 1.00f, 0.90f, 1f)),
            new SlotDef("ME_Cream", "F2E6CF", 0.58f, 0.35f,
                new Color(0.55f, 0.60f, 0.78f, 1f), new Color(1.04f, 1.02f, 0.98f, 1f)),
            new SlotDef("ME_Silver", "B9C3CC", 0.68f, 0.85f,
                new Color(0.45f, 0.52f, 0.72f, 1f), new Color(1.10f, 1.10f, 1.08f, 1f)),
            new SlotDef("ME_SilverDark", "6F7C88", 0.62f, 0.75f,
                new Color(0.40f, 0.46f, 0.62f, 1f), new Color(1.04f, 1.05f, 1.05f, 1f)),
            new SlotDef("ME_Gunmetal", "4A5560", 0.55f, 0.65f,
                new Color(0.35f, 0.40f, 0.55f, 1f), new Color(1.00f, 1.00f, 1.00f, 1f)),
            new SlotDef("ME_Black", "2A2E36", 0.45f, 0.45f,
                new Color(0.45f, 0.45f, 0.55f, 1f), new Color(1.00f, 1.00f, 1.00f, 1f)),
            new SlotDef("ME_Groove", "0B0D12", 0.35f, 0.00f,
                new Color(0.30f, 0.34f, 0.44f, 1f), new Color(0.90f, 0.92f, 0.96f, 1f)),
            new SlotDef("ME_Rubber", "33363C", 0.72f, 0.00f,
                new Color(0.42f, 0.44f, 0.55f, 1f), new Color(0.98f, 0.98f, 1.00f, 1f)),
            new SlotDef("ME_Glow", "6FE6E0", 0.55f, 0.00f,
                new Color(0.75f, 0.92f, 0.96f, 1f), new Color(1.25f, 1.25f, 1.25f, 1f)),
            new SlotDef("ME_Glass", "1E3A4A", 0.75f, 0.35f,
                new Color(0.45f, 0.65f, 0.90f, 1f), new Color(1.15f, 1.15f, 1.15f, 1f)),
        };

        /// <summary>边缘光只给结构金属/玻璃；烤漆主色不加，避免每条边都发亮。</summary>
        static readonly HashSet<string> RimSlots = new HashSet<string>
        {
            "ME_Silver", "ME_SilverDark", "ME_Gunmetal", "ME_Glass",
        };

        static readonly Color RimCool = new Color(0.55f, 0.72f, 0.95f, 0.32f);
        static readonly Color RimOff = new Color(1f, 1f, 1f, 0f);

        [MenuItem("CheckersBrawl/Pixelart/烘焙机械标准件示范场景")]
        public static void BuildAll()
        {
            BuildScene(ModelPath, SceneName, LevelNumber, addCrew: true, addMotion: false);
        }

        [MenuItem("CheckersBrawl/Pixelart/烘焙机械机关展示场")]
        public static void BuildAnimShowcase()
        {
            BuildScene(AnimModelPath, AnimSceneName, AnimLevelNumber, addCrew: false, addMotion: true);
        }

        static void BuildScene(string modelPath, string sceneName, int levelNumber,
            bool addCrew, bool addMotion)
        {
            AssetDatabase.Refresh();
            if (!ApplyImportSettings(modelPath))
                return;

            if (!PixelartLevelScene.TryGet(levelNumber, out PixelartLevelScene.View view))
            {
                Debug.LogError(LogTag + " 取景表没有 Level " + levelNumber + "，先补 PixelartLevelScene。");
                return;
            }

            // 材质资产 + FBX 槽重映射（两个场景共用同一套 MechDemo_* 材质）
            var bySlot = new Dictionary<string, Material>();
            var importer = AssetImporter.GetAtPath(modelPath) as ModelImporter;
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
            var root = new GameObject(sceneName);
            if (addMotion)
                root.AddComponent<MechDemoMotion>();
            var kitRoot = new GameObject("Kit");
            kitRoot.transform.SetParent(root.transform, false);

            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            if (asset == null)
            {
                Debug.LogError(LogTag + " 模型读不到：" + modelPath);
                return;
            }
            GameObject content = PrefabUtility.InstantiatePrefab(asset) as GameObject;
            if (content == null)
                content = Object.Instantiate(asset);
            content.name = sceneName;
            content.transform.SetParent(kitRoot.transform, false);
            content.transform.localPosition = Vector3.zero;

            int swapped = SwapKitMaterials(kitRoot, bySlot);
            AssertKitShaders(kitRoot);

            // 海面：云海同款透明水 + 深水底板
            Material sea = CreateWaterMaterial();
            if (sea != null)
            {
                GameObject seaGo = PixelartStageKit.NewPrimitive(PrimitiveType.Plane, "Sea", root.transform, sea);
                seaGo.transform.position = new Vector3(0f, -5.5f, 0f);
                seaGo.transform.localScale = new Vector3(16f, 1f, 16f);
                seaGo.GetComponent<MeshRenderer>().receiveShadows = true;
            }
            // 深水底板用 URP Unlit 纯色：不能用 PostLineToonLit，后者在平台影子下会走
            // 浅蓝 _ShadowColor，把 0.16 透明水的底色抬成灰白。
            Material deep = EnsureSeaDeepMaterial();
            if (deep != null)
            {
                GameObject deepGo = PixelartStageKit.NewPrimitive(PrimitiveType.Plane, "SeaDeep",
                    root.transform, deep);
                deepGo.transform.position = new Vector3(0f, -5.62f, 0f);
                deepGo.transform.localScale = new Vector3(16.2f, 1f, 16.2f);
                deepGo.GetComponent<MeshRenderer>().receiveShadows = false;
            }

            if (addCrew)
            {
                // 2.03 m 单位作比例尺（CrewMeshLibrary 实测 2.0321）：主/中/高平台各一，脚底踩平台顶面。
                var crewRoot = new GameObject("Crew");
                crewRoot.transform.SetParent(root.transform, false);
                // 【阵营色为什么落材质而不是 MPB】MPB 是运行时数据，不随场景序列化；示范场景
                // 进播放器后 Body 会退回 CrewTeamCloth 的默认红。这里为红/蓝各造一份同源材质
                // 副本（同一 PostLineToonLit 与参数，只改 _BaseColor），显式赋给 Body；
                // 游戏战斗关仍走 UnitOutlineBinder 的运行时 MPB，颜色值同出 CrewVisualCatalog。
                Material crewRed = EnsureCrewTeamMaterial("MechDemo_Crew_Red",
                    CheckersBrawl.Visual.CrewVisualCatalog.TeamRed);
                Material crewBlue = EnsureCrewTeamMaterial("MechDemo_Crew_Blue",
                    CheckersBrawl.Visual.CrewVisualCatalog.TeamBlue);
                PixelartStageKit.PlaceCrew(crewRoot.transform, "Crew_Main_Red",
                    new Vector3(-3.2f, 0f, 0.0f), 180f, crewRed, null, LogTag);
                PixelartStageKit.PlaceCrew(crewRoot.transform, "Crew_Main_Blue",
                    new Vector3(-10.0f, 0f, 7.0f), 0f, crewBlue, null, LogTag);
                PixelartStageKit.PlaceCrew(crewRoot.transform, "Crew_Lower",
                    new Vector3(29.5f, -2.0f, 4.8f), 180f, crewRed, null, LogTag);
                PixelartStageKit.PlaceCrew(crewRoot.transform, "Crew_Tank",
                    new Vector3(5.2f, 0f, 2.0f), 180f, crewBlue, null, LogTag);
            }

            // 第一版验收口径：太阳/环境光/硬阴影全走 PixelartStageKit.CreateSunAndAmbient。
            // 不用战斗关的四元数太阳 + Trilight + Bloom/Neutral/天空盒——那套在 135° 会把
            // 深灰甲板打成浅灰、深青水泛成浅青，和第一版不是一套。
            Light sun = PixelartStageKit.CreateSunAndAmbient(root.transform, castShadows: true);

            var camGo = new GameObject("MechDemoCamera");
            camGo.tag = "MainCamera";
            camGo.transform.SetParent(root.transform, false);
            Vector3 target = view.Target;
            Vector3 dir = PixelartPilotScene.CameraDirection(
                PixelartPilotScene.PitchDegrees, PixelartLevelScene.AzimuthFor(view));
            // 机位 = 游戏相机（1/36 m / 艺术像素，可见 15 m / 机位 30 m / 俯角 30°）；
            // 正交 size 运行时由 rig 按 PixelScaleContract 重新推导，这里只给编辑器预览值。
            camGo.transform.position = target + dir * global::CheckersBrawl.Battle.CameraFraming.BaseDistance;
            camGo.transform.LookAt(target);
            var camera = camGo.AddComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = global::CheckersBrawl.Rendering.Pixelart.PixelScaleContract.ReferenceVisibleMeters * 0.5f;
            camera.nearClipPlane = PixelartStageKit.DebugCameraNearClip;
            camera.farClipPlane = PixelartStageKit.DebugCameraFarClip;
            camera.clearFlags = CameraClearFlags.SolidColor;
            // 水面透明 0.16：相机底色必须是深青水色，不能是浅天空色；
            // 否则透明水会跟浅底混成灰白（第一版参考图水底 #1E7381）。
            camera.backgroundColor = PixelartStageKit.Hex("1E7381");
            camGo.AddComponent<AudioListener>();
            var rig = camGo.AddComponent<PixelartCameraRig>();
            rig.pixelScale = PixelartPilotScene.PixelScale;
            rig.sun = sun;
            // Mech 两场原始机位是镜像对角线；统一回实机基准方位（yaw 0 = 方位 45°）。
            rig.runInEditMode = true;
            PixelartStageKit.AttachDebugOrbit(camGo, target, 0f);

            string scenePath = BuildScenes.PathOf(sceneName);
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(), scenePath);
            PixelartStageKit.RegisterScene(scenePath, LogTag);
            Debug.Log(LogTag + " 场景完成：" + scenePath + "；材质换 " + swapped
                + " 槽；出图 -pixelartOut <dir> -pixelartLevel " + levelNumber);
        }

        static bool ApplyImportSettings(string modelPath)
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(modelPath) == null)
                AssetDatabase.ImportAsset(modelPath, ImportAssetOptions.ForceUpdate);
            var importer = AssetImporter.GetAtPath(modelPath) as ModelImporter;
            if (importer == null)
            {
                Debug.LogError(LogTag + " 找不到模型 " + modelPath);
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

        /// <summary>
        /// 以 `Crew.prefab` 的 Body 材质为母本，生成一份带指定阵营色的材质副本。
        ///
        /// 【为什么不直接用 MPB】`Renderer.SetPropertyBlock` 的数据只在运行时存在，
        /// 不随场景/预制体序列化。示范场景是静态烘焙件，出播放器后 MPB 已丢，Body 会退回
        /// `CrewTeamCloth` 的默认红；所以红/蓝两队各留一份材质资产（同 `PostLineToonLit`、
        /// 同参数，只改 `_BaseColor`）。颜色值与游戏 `CrewVisualCatalog` / `UnitOutlineBinder`
        /// 同源，不是美术试点的软化色。
        /// </summary>
        static Material EnsureCrewTeamMaterial(string name, Color color)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PixelartStageKit.CrewPrefabPath);
            Material source = null;
            if (prefab != null)
            {
                foreach (MeshRenderer renderer in prefab.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (renderer.name == "Body")
                    {
                        source = renderer.sharedMaterial;
                        break;
                    }
                }
            }
            if (source == null)
            {
                Debug.LogError(LogTag + " 找不到 Crew.prefab 的 Body 材质，阵营色副本无法生成；"
                    + "单位会以默认红出现。");
                return null;
            }

            string path = PixelartStageKit.MaterialFolder + "/" + name + ".mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(source) { name = name };
                AssetDatabase.CreateAsset(mat, path);
            }
            else
            {
                mat.CopyPropertiesFromMaterial(source);
                mat.name = name;
            }
            mat.SetColor(MaterialProps.BaseColor, color);
            EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssets();
            return mat;
        }

        /// <summary>
        /// 深水底板：URP Unlit 纯色 `#14525E`。透明水（0.16）的底色靠它；
        /// 用 PostLineToonLit 会被平台影子压到浅蓝 `_ShadowColor`，整片海发灰。
        /// </summary>
        static Material EnsureSeaDeepMaterial()
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null)
            {
                Debug.LogError(LogTag + " 找不到 URP Unlit shader，深水底板无法建立。");
                return null;
            }
            string path = PixelartStageKit.MaterialFolder + "/MechDemo_SeaDeepFlat.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader) { name = "MechDemo_SeaDeepFlat" };
                AssetDatabase.CreateAsset(mat, path);
            }
            else
            {
                mat.shader = shader;
            }
            mat.SetColor(MaterialProps.BaseColor, PixelartStageKit.Hex("14525E"));
            mat.renderQueue = 2000;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static void ConfigureMechanical(Material mat, SlotDef def)
        {
            mat.SetFloat(MaterialProps.UseToneColors, 1f);
            mat.SetColor(MaterialProps.ShadowColor, def.Shadow);
            mat.SetColor(MaterialProps.HighlightColor, def.Highlight);
            mat.SetFloat(MaterialProps.Smoothness, def.Smoothness);
            mat.SetFloat(MaterialProps.Metallic, def.Metallic);
            mat.SetFloat(MaterialProps.SpecFacingFalloff, 0.65f);
            mat.SetColor(MaterialProps.RimLightColor, RimSlots.Contains(def.Name) ? RimCool : RimOff);
            mat.SetFloat(MaterialProps.CreaseMode, 2f);
            mat.SetFloat(MaterialProps.NoOutline, 0f);
            // 第一版验收口径：Bayer 0.21 / 梯度带 0.2 / 开抖动。
            // 4fd168f1 的“硬色带 + 关 Bayer”会把深灰甲板和深水底板整片抬亮，
            // 丢掉第一版的金属渐变与水面层次；这里按 c94b5ffe 的材质默认恢复。
            mat.SetFloat(MaterialProps.UseDither, 1f);
            mat.SetFloat(MaterialProps.DitherStrength, 0.21f);
            mat.SetFloat(MaterialProps.ThresholdGradientSize, 0.2f);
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

            // 第一版云海开阔海面（已验收口径）：透明水 + 波带/碎金/折射/岛影。
            // 不再为了“四方向截图水色一致”压成不透明平色——四方向本来就不是需求。
            mat.SetColor("_SunWaterColor", new Color(0.16f, 0.62f, 0.68f, 1f));
            mat.SetColor("_ShadowWaterColor", new Color(0.02f, 0.12f, 0.22f, 1f));
            mat.SetFloat("_WaterOpacity", 0.16f);
            mat.SetFloat("_ShadowOpacity", 0.50f);
            mat.SetFloat("_ShadowStep", 0.5f);
            mat.SetFloat("_RefractionPixels", 1.4f);
            mat.SetFloat("_WobbleCell", 0.33f);
            mat.SetFloat("_WobbleFps", 8f);
            mat.SetFloat("_CrestCoverage", 0.26f);
            mat.SetFloat("_CrestEnable", 1f);
            mat.SetFloat("_CrestOpacity", 0.69f);
            mat.SetFloat("_CrestFps", 6f);
            mat.SetFloat("_CrestScale", 0.22f);
            mat.SetFloat("_CrestSpeed", 0.05f);
            mat.SetFloat("_SparkleEnable", 1f);
            mat.SetFloat("_SparkleFps", 5f);
            mat.SetFloat("_SparkleThreshold", 0.955f);
            mat.SetFloat("_WaveEnable", 1f);
            mat.SetFloat("_WaveAmplitude", 0.03f);
            mat.SetFloat("_WaveLength", 7f);
            mat.SetFloat("_WaveSpeed", 0.6f);
            mat.SetFloat("_ShadowWaveAmplitude", 0.8f);
            mat.SetFloat("_ShadowWaveFps", 12f);
            mat.SetFloat("_ShadowWaveLength", 3.2f);
            mat.SetFloat("_ShadowWaveSpeed", 0.8f);
            mat.SetColor("_CrestColor", new Color(0.36f, 0.78f, 0.79f, 1f));
            mat.SetColor("_SparkleColor", new Color(1f, 0.956f, 0.604f, 1f));
            mat.SetColor("_WaveDirection", new Color(0.8f, 0.6f, 0f, 0f));
            mat.renderQueue = 3001;
            EditorUtility.SetDirty(mat);
            return mat;
        }
    }
}
