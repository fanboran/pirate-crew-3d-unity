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
    /// <summary>
    /// **晶体岛试点场景**（新关卡原型的可视化验收场）的装配与出图。
    ///
    /// 【这一族场景回答什么】<see cref="PixelartLevelPilotSetup"/> 回答「现役关卡用这套观感长什么样」；
    /// 本场景回答「**晶体岛屿这一新关卡原型的观感对不对**」——内容件是
    /// <c>CrystalIsland.prefab</c>（Blender crystal kit 出库 → <see cref="CrystalIslandAssetBaker"/> 烘焙），
    /// 水面 / 海床走云海 shader 家族，晶体走同族的 <c>PixelCrystal</c>，像素化与描边全部由 PostLine 链负责。
    ///
    /// 【场景内容（一条都不自己编）】
    ///   · 内容件：<c>Assets/Art/Models/SceneKit/CrystalIsland.prefab</c>（预制体实例，几何重烘后场景自动跟新）；
    ///   · 尺度参照：4 个单位（与试点场景同一个 <see cref="PixelartStageKit.PlaceCrew"/> 入口），
    ///     站位读 Blender 随 FBX 导出的岛顶表 <c>CrystalIsland.spots.json</c>（不各写一份坐标）；
    ///   · 光/相机口径：**游戏内相机**（<c>CameraFraming</c>：正交 11.25 = 可见 22.5 m、
    ///     1 m = 24 艺术像素、距离 30、俯角 30° / 方位 45°）——不是美术评审的宽机位。
    ///
    /// 【出图】<see cref="CaptureFromCommandLine"/> 是**离屏相机**出图（不进 Play）：
    ///   PostLine 特性对「相机有 targetTexture」有专门分支（画布 = 目标尺寸 ÷ 档位，
    ///   见 PostLineRendererFeature.PushFrameGlobals），不依赖 Game 视图尺寸与 rig 初始化；
    ///   必须用**有图形设备**的编辑器跑（禁 -batchmode / -nographics）。
    ///
    ///   产物：<c>&lt;仓库根&gt;/export/crystal-island/crystal-&lt;时间戳&gt;.png</c>
    ///
    /// 入口：菜单 <c>PirateCrew/Pixelart/烘焙晶体岛试点场景</c> /
    ///       无头 <c>-executeMethod PirateCrew.EditorTools.PixelartCrystalSetup.BuildAll</c>；
    ///       出图 <c>-executeMethod PirateCrew.EditorTools.PixelartCrystalSetup.CaptureFromCommandLine</c>。
    /// </summary>
    public static class PixelartCrystalSetup
    {
        const string LogTag = "[PixelartCrystal]";
        const string SceneName = "PixelartCrystal";
        const string PrefabPath = "Assets/Art/Models/SceneKit/CrystalIsland.prefab";

        /// <summary>岛顶平顶尺寸表（Blender assemble_crystal.py 随 FBX 同目录写出）。</summary>
        const string SpotsPath = "Assets/Art/Models/SceneKit/CrystalIsland.spots.json";
        const string CaptureDir = "export/crystal-island";

        /// <summary>出图分辨率（16:9；画布档位由 PostLine 的 settings 决定 = pixelScale）。</summary>
        const int CaptureWidth = 1920;
        const int CaptureHeight = 1080;

        /// <summary>
        /// **游戏内相机口径**（CameraFraming）：恒定基准档 ortho 11.25 = 可见 22.5 m，
        /// 1 m = 24 艺术像素；机位距离 30；俯角 30° / 默认方位 45°。
        /// 试点场景的 wide 32 m 是美术评审档，不是玩的时候的取景——晶体岛按游戏取景验收。
        /// </summary>
        const float VisibleMeters = 22.5f;
        const float CameraDistance = 30f;

        /// <summary>构图中心：沙滩岛中心略高于岛面（单位站在岛面上）。</summary>
        static readonly Vector3 CameraTarget = new Vector3(0f, 1.6f, 1.0f);

        [MenuItem("PirateCrew/Pixelart/烘焙晶体岛试点场景")]
        public static void BuildAll()
        {
            // 先烘内容件（失败会抛异常，场景不落半配置）。
            CrystalIslandAssetBaker.BuildAll();

            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var root = new GameObject("PixelartCrystal");

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab == null)
            {
                Debug.LogError(LogTag + " 找不到内容件 " + PrefabPath + "（先跑晶体岛烘焙）。");
                return;
            }

            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            instance.name = "CrystalIsland";
            instance.transform.SetParent(root.transform, false);
            instance.transform.localPosition = Vector3.zero;

            // ---------------- 尺度参照：单位站岛面（站位来自 Blender 导出的 spots JSON）----------------
            SpotCrew[] crewSpots = LoadCrewSpots();
            Material crewRed = PixelartStageKit.CrewRed();
            Material crewBlue = PixelartStageKit.CrewBlue();
            Material crewHead = PixelartStageKit.CrewHead();
            for (int i = 0; i < crewSpots.Length; i++)
            {
                var feet = new Vector3(crewSpots[i].x, crewSpots[i].top, crewSpots[i].z);
                Vector3 toCenter = CameraTarget - feet;
                toCenter.y = 0f;
                float yaw = Mathf.Atan2(toCenter.x, toCenter.z) * Mathf.Rad2Deg;
                PixelartStageKit.PlaceCrew(root.transform, "Crew" + i, feet, yaw,
                    i % 2 == 0 ? crewBlue : crewRed, crewHead, LogTag);
            }

            // ---------------- 光 / 相机（**游戏内相机口径**，见类头常量）----------------
            Light sun = PixelartStageKit.CreateSunAndAmbient(root.transform, castShadows: true);

            var camGo = new GameObject("PixelartCrystalCamera");
            camGo.tag = "MainCamera";
            camGo.transform.SetParent(root.transform, false);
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

            string scenePath = BuildScenes.PathOf(SceneName);
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(), scenePath);
            PixelartStageKit.RegisterScene(scenePath, LogTag);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log(LogTag + " 场景完成：" + scenePath + "（正交俯角 "
                + PixelartPilotScene.PitchDegrees + "° / 方位 " + PixelartPilotScene.AzimuthDegrees
                + "°；可见 " + VisibleMeters + " m；放大 " + PixelartPilotScene.PixelScale + "×）。");
        }

        /// <summary>离屏出图（有图形设备的编辑器；禁 -batchmode / -nographics）。</summary>
        public static void CaptureFromCommandLine()
        {
            string scenePath = BuildScenes.PathOf(SceneName);
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(scenePath) == null)
            {
                Debug.LogError(LogTag + " 场景不存在：" + scenePath + "（先跑 BuildAll）。");
                EditorApplication.Exit(1);
                return;
            }

            EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);

            Camera camera = Camera.main;
            if (camera == null)
            {
                Debug.LogError(LogTag + " 场景里找不到 MainCamera。");
                EditorApplication.Exit(1);
                return;
            }

            // EditMode 里 rig 不初始化（正式场景不跑 runInEditMode），渲染器索引要出图脚本自己指；
            // 否则画质档的默认渲染器未必是 PostLine_Renderer（没有降采/描边/放大链）。
            ApplyPostLineRenderer(camera);

            RenderTexture rt = RenderTexture.GetTemporary(CaptureWidth, CaptureHeight, 24,
                RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Texture2D snapshot = null;
            try
            {
                // 两个 pass 取第二张：首遍后管线资源/阴影图才稳定（出图口径同 TextSampleBuilder）。
                for (int pass = 0; pass < 2; pass++)
                {
                    var request = new UniversalRenderPipeline.SingleCameraRequest { destination = rt };
                    RenderPipeline.SubmitRenderRequest(camera, request);
                    if (pass == 0)
                        continue;

                    snapshot = ReadRenderTexture(rt);
                }
            }
            finally
            {
                RenderTexture.ReleaseTemporary(rt);
            }

            if (snapshot == null || IsBlankFrame(snapshot))
            {
                if (snapshot != null)
                    Object.DestroyImmediate(snapshot);
                Debug.LogError(LogTag + " 离屏渲染结果为空白帧（渲染管线未受理 / 无图形设备），拒绝写假图。"
                    + " 请用有图形界面的编辑器跑，不要带 -batchmode / -nographics。");
                EditorApplication.Exit(1);
                return;
            }

            string folder = Path.Combine(RepositoryRoot(), CaptureDir);
            Directory.CreateDirectory(folder);
            string output = Path.Combine(folder,
                "crystal-" + System.DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".png");
            File.WriteAllBytes(output, snapshot.EncodeToPNG());
            Debug.Log(LogTag + " 出图完成：" + output);
            Object.DestroyImmediate(snapshot);
            EditorApplication.Exit(0);
        }

        // ------------------------------------------------------------------
        // spots JSON（Blender 布局表 → Unity 站位/取景的单一来源）
        // ------------------------------------------------------------------

        [System.Serializable]
        sealed class SpotFile
        {
            public SpotIsland[] islands;
            public SpotCrew[] crew;
        }

        [System.Serializable]
        sealed class SpotIsland
        {
            public string id;
            public float x;
            public float z;
            public float top;
            public float rx;
            public float ry;
        }

        [System.Serializable]
        sealed class SpotCrew
        {
            public float x;
            public float z;
            public float top;
        }

        static SpotIsland[] LoadIslands()
        {
            SpotFile file = LoadSpotFile();
            return file?.islands ?? new SpotIsland[0];
        }

        static SpotCrew[] LoadCrewSpots()
        {
            SpotFile file = LoadSpotFile();
            if (file == null || file.crew == null || file.crew.Length == 0)
            {
                Debug.LogError(LogTag + " spots JSON 里没有 crew 站位（先跑 Blender 出库）。");
                return new SpotCrew[0];
            }
            return file.crew;
        }

        static SpotFile LoadSpotFile()
        {
            var text = AssetDatabase.LoadAssetAtPath<TextAsset>(SpotsPath);
            if (text == null)
            {
                Debug.LogError(LogTag + " 读不到岛顶表 " + SpotsPath
                    + "（先跑 tools/blender/scene/crystal/assemble_crystal.py 出库）。");
                return null;
            }
            return JsonUtility.FromJson<SpotFile>(text.text);
        }

        static Texture2D ReadRenderTexture(RenderTexture rt)
        {
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = rt;
            var texture = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            texture.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            texture.Apply();
            RenderTexture.active = previous;
            return texture;
        }

        /// <summary>
        /// 把相机显式指到按名找到的 PostLine 渲染器（反射读 URP 资产私有渲染器列表；
        /// 与 <c>PixelartCameraRig.FindRendererIndex</c> 同一套反射口径）。
        /// 找不到就告警、保持默认渲染器——画面上会没有降采/描边，日志里能定位。
        /// </summary>
        static void ApplyPostLineRenderer(Camera camera)
        {
            UniversalRenderPipelineAsset asset = QualitySettings.renderPipeline as UniversalRenderPipelineAsset
                ?? GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (asset == null)
            {
                Debug.LogWarning(LogTag + " 当前没有 URP 管线资产，PostLine 渲染器无法指定。");
                return;
            }

            var field = typeof(UniversalRenderPipelineAsset).GetField(
                "m_RendererDataList",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            if (field == null || !(field.GetValue(asset) is ScriptableRendererData[] list))
            {
                Debug.LogWarning(LogTag + " 读不到管线资产的渲染器列表，保持默认渲染器。");
                return;
            }

            for (int i = 0; i < list.Length; i++)
            {
                if (list[i] != null && list[i].name == RenderGlobals.PostLineRendererName)
                {
                    camera.GetUniversalAdditionalCameraData().SetRenderer(i);
                    return;
                }
            }

            Debug.LogWarning(LogTag + " 管线资产里找不到渲染器 \"" + RenderGlobals.PostLineRendererName
                + "\"，出图可能没有像素化与描边。");
        }

        /// <summary>全零/单色帧探针：成功帧里海面与晶体占大面积，绝非全零。</summary>
        static bool IsBlankFrame(Texture2D texture)
        {
            Color32[] pixels = texture.GetPixels32();
            int step = Mathf.Max(1, pixels.Length / 4096);
            for (int i = 0; i < pixels.Length; i += step)
            {
                if (pixels[i].r + pixels[i].g + pixels[i].b > 8)
                    return false;
            }
            return true;
        }

        /// <summary>仓库根（Unity 工程在 &lt;仓库根&gt;/pirate-crew；export/ 在工程外）。</summary>
        static string RepositoryRoot()
        {
            return Path.GetFullPath(Path.Combine(Application.dataPath, "../.."));
        }
    }
}
