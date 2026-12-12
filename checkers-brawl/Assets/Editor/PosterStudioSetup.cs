using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using CheckersBrawl.Battle;
using CheckersBrawl.Core;
using CheckersBrawl.Rendering;
using CheckersBrawl.Rendering.Pixelart;
using CheckersBrawl.Rendering.PostLine;
using CheckersBrawl.SceneArt;
using CheckersBrawl.SceneArt.CloudSea;
using MaterialProps = CheckersBrawl.Rendering.RenderGlobals.MaterialProps;

namespace CheckersBrawl.EditorTools
{
    /// <summary>
    /// 生成 Steam 海报摄影场景。这里不是关卡摆拍，而是把游戏引擎当海报合成器：
    /// 无重力、无站位、无对峙叙事——金锭从宝石台炸开，棋子斜插或立在堆顶，
    /// 船悬在天上。所有素材来自游戏本体，光照/后处理与战斗场景同源。
    ///
    /// 背景是云海场景的那面程序化海：从 CloudWalk 成品套件里实例化后只留
    /// 海面 / 海床 / 水下生态（鱼群），云台、瀑布、云、雨全部删掉——封面背景 =
    /// 游戏内背景，水里的鱼也就是云海里那群鱼（骨架与游动由套件自带组件驱动）。
    ///
    /// 【派生产物】场景内容由本类生成（按职责拆成分部文件：主文件 / Treasure 宝藏堆 / Stage 棋子与云海 /
    /// Title 标题字），改摆放改对应文件重跑，不手工改场景文件。
    ///
    /// 【像素口径】相机挂 <see cref="PixelartCameraRig"/>；出图时把 targetTexture 设成
    /// 「目标像素 ÷ 2」，rig 按 RT 反推艺术画布并推导正交 size，颗粒恒为 1/36 米。
    /// 俯角锁 <see cref="CameraFraming.BasePitchDegrees"/>（30°），与游戏内一致。
    /// </summary>
    public static partial class PosterStudioSetup
    {
        public static readonly string ScenePath = SceneNames.PathOf(SceneNames.PosterStudio);

        const string CrewPrefabPath = "Assets/Prefabs/CheckersBrawl/Crew/Crew.prefab";
        const string GoldIngotPath = "Assets/Art/Models/SceneKit/GoldIngot.fbx";
        const string GemSlabPath = "Assets/Art/Models/SceneKit/GemSlab.prefab";
        const string CrystalIslandPath = "Assets/Art/Models/SceneKit/CrystalIsland.prefab";
        const string FlagshipPath = "Assets/Art/Models/SceneKit/Flagship.fbx";
        const string DockPath = "Assets/Art/Models/SceneKit/Dock.fbx";
        const string CloudFieldPath = "Assets/Art/Models/SceneKit/CloudField.prefab";
        const string CloudWalkPath = "Assets/Art/Models/SceneKit/CloudWalk.prefab";
        const string GoldMaterialPath = "Assets/Art/Materials/Crystal/GemIsland_Gold.mat";
        const string IronMaterialPath = "Assets/Art/Materials/Crystal/GemIsland_Iron.mat";
        const string CoinMaterialPath = "Assets/Art/Materials/Crystal/GemIsland_Gold_Coin.mat";
        const string PosterGoldPath = "Assets/Art/Materials/Crystal/GemIsland_Gold_Poster.mat";
        const string PosterIronPath = "Assets/Art/Materials/Crystal/GemIsland_Iron_Poster.mat";

        /// <summary>海面顶高度（米）：云海套件的死亡线口径，鱼群深度与海床都以它为基准。</summary>
        const float SeaLevelY = -0.4f;

        /// <summary>
        /// 宝藏舞台底面高度：宝石台浮在海面上方，读作「浮岛」而不是搁浅在浅滩。
        /// 台面实测 5.4×0.6×3.6m，原点在顶面。
        /// </summary>
        public const float StageY = 0.95f;

        /// <summary>棋子原点在脚底上方 0.245m（Crew 包围盒 center 0.77 - 半高 1.015）。</summary>
        public const float PieceFootOffset = 0.245f;

        /// <summary>标题字格：1 格 = 0.09m、字高 18 格；实际尺寸以 PosterTitleLetters.json 为准。</summary>
        public const float TitleCellMeters = 0.09f;

        public static float TitleWidthMeters { get; private set; }
        public static float TitleHeightMeters { get; private set; }
        public static float TitleMinX { get; private set; }
        public static float TitleMinY { get; private set; }
        public static float TitleMaxX { get; private set; }
        public static float TitleMaxY { get; private set; }

        /// <summary>金锭散落种子：固定值保证每次重建摆位一致，改这个数就是换一种「混乱」。</summary>
        const int ScatterSeed = 20261201;

        /// <summary>红方阵营色（与 UnitOutlineBinder.teamRedTint 同值）。</summary>
        static readonly Color TeamRed = new Color(1.000f, 0.228f, 0.161f, 1f);

        /// <summary>蓝方阵营色（与 CrewVisualCatalog.TeamBlue 同值 #3366FF）。</summary>
        static readonly Color TeamBlue = new Color(0.200f, 0.400f, 1.000f, 1f);

        public static void BuildFromCommandLine()
        {
            EditorApplication.Exit(Build() ? 0 : 1);
        }

        /// <summary>素材尺寸探测：实例化→打印包围盒→销毁，不保存场景。用于海报配比。</summary>
        public static void ProbeFromCommandLine()
        {
            string[] paths =
            {
                GoldIngotPath, GemSlabPath, FlagshipPath, DockPath,
                CloudWalkPath, CrewPrefabPath,
            };
            foreach (string path in paths)
            {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab == null)
                {
                    Debug.Log("[Probe] 缺失 " + path);
                    continue;
                }
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                LogBounds(instance);
                Object.DestroyImmediate(instance);
            }
            EditorApplication.Exit(0);
        }

        [MenuItem("CheckersBrawl/海报/重建摄影场景")]
        public static void BuildMenu()
        {
            Build();
        }

        public static bool Build()
        {
            // 重建会用空场景替换当前场景；当前场景有未保存改动时拒绝，避免丢掉手工工作。
            Scene active = SceneManager.GetActiveScene();
            if (active.isDirty)
            {
                Debug.LogError("[PosterStudioSetup] 当前场景有未保存修改（" + active.path
                    + "），拒绝重建。请先保存或关闭该场景。");
                return false;
            }

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // 渲染基础：环境材质库 / VolumeProfile / URP 设置（与 Battle 同一套资产）。
            BattleSceneLighting.BuildAll();
            bool hasSkybox = BattleSceneLighting.ConfigureSkyAndAmbient();
            // 游戏内同一套三色环境光；缺了它棋子背光面会被压成纯黑。
            BattleSceneLighting.ApplyThreePointAmbient();
            // 宝藏的金属（PixelMetal）走引擎 SH 采样：战斗场景的三点环境光只有
            // 0.23/0.14/0.07，金锭暗面会被压成深棕；换成宝石板试点场景（参考库金锭的实际
            // 出图环境）的平环境光，金属面才读得出反光花纹。toon 一路经 rig 下发同一环境色。
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.38f, 0.42f, 0.52f, 1f);
            RenderSettings.ambientIntensity = 1f;
            Light sun = BattleSceneLighting.CreateDirectionalLight();
            // 场景主光登记（宝藏低角度顶光、其它按 RenderSettings.sun 找主光的组件都要它）。
            SceneSunProfile.RegisterSun(sun);
            // 海报需要投影：宝石台沿口是一圈微凸的边，阴影压出的内棱线是台面"切工感"的
            // 关键；环境光调低一档配合，金属背光面靠宝藏点光补。偏置沿用默认（工厂写的那组）。
            SceneSunProfile.ApplyShadows(sun, LightShadows.Soft, 0.9f);

            Camera camera = CreateCamera(hasSkybox);
            PixelartCameraRig rig = camera.gameObject.AddComponent<PixelartCameraRig>();
            rig.sun = sun;
            rig.pixelScale = PixelartCameraRig.PixelScaleDefault;
            rig.deriveOrthographicSize = true;
            // 编辑器里打开场景就能看到实机取景，方便人眼调摆放。
            rig.runInEditMode = true;
            BattleSceneLighting.ApplySceneAtmosphere(camera);

            PlaceTreasureBurst();
            PlacePieces();
            PlaceOceanBackdrop();
            BuildTitleWall();

            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.Refresh();
            Debug.Log("[PosterStudioSetup] 已生成 " + ScenePath
                + "（相机 " + camera.transform.position.ToString("F2") + " / 主光 " + sun.name + "）");
            return true;
        }

        static Camera CreateCamera(bool useSkybox)
        {
            var go = new GameObject("Poster Camera", typeof(Camera), typeof(AudioListener));
            go.tag = "MainCamera";

            var camera = go.GetComponent<Camera>();
            camera.orthographic = true;
            camera.clearFlags = useSkybox ? CameraClearFlags.Skybox : CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0x35 / 255f, 0x6A / 255f, 0x95 / 255f, 1f).linear;
            camera.nearClipPlane = 0.01f;
            camera.farClipPlane = 400f;

            // 与游戏同源：俯角锁 CameraFraming.BasePitchDegrees（30°）、yaw 0、距离 BaseDistance。
            // 正交投影下距离不影响大小，只决定画面中心对准的世界点。
            Vector3 focus = new Vector3(0f, 1.2f, 0f);
            Vector3 offset = CameraFraming.OffsetDirectionForPitch(CameraFraming.BasePitchDegrees)
                * CameraFraming.BaseDistance;
            go.transform.position = focus + offset;
            go.transform.rotation = Quaternion.LookRotation(-offset.normalized, Vector3.up);
            return camera;
        }

        /// <summary>打印世界包围盒，用于校准微缩舞台的配比（像素 1/36 米，画布高决定可见范围）。</summary>
        static void LogBounds(GameObject go)
        {
            if (go == null)
                return;
            Renderer[] renderers = go.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0)
                return;
            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
                bounds.Encapsulate(renderers[i].bounds);
            Debug.Log("[PosterStudioSetup] " + go.name + " bounds size=" + bounds.size.ToString("F2")
                + " center=" + bounds.center.ToString("F2"));
        }
    }
}
