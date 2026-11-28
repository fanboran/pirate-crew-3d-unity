// WaterLabSetup 的场景装配入口与契约分片。
// 本文件是分部类主文件；各职责分片见同目录 WaterLabSetup.*.cs。
// 成员为原文件逐字搬运，逻辑未改。

using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using PirateCrew.Core;
using PirateCrew.WaterLab;

namespace PirateCrew.EditorTools
{
    /// <summary>
    /// 实验水体场景（WaterLab）的装配器：代码建场景（沿 Battle/Pixelart 试点惯例，重跑即重建），
    /// 菜单 <c>Tools/PirateCrew/WaterLab/Build Scene</c>。
    ///
    /// 【组成】太阳平行光 + 透视相机 + 程序化沙滩地形网格（顶点直接放 TerrainHeight 高度）
    /// + 水面平面（顶点位移由 WaterLabOcean.shader 采样模拟高度场）+ WaterLabSimulation 驱动物体。
    ///
    /// 【资产】材质落盘 <c>Assets/Art/Materials/WaterLab/</c>（场景不内嵌材质，必须存资产）；
    /// compute 引用按路径加载注入（场景序列化 PPtr）。实验场景不进 Build Settings（编辑器验证用）。
    /// 场景路径经 <see cref="SceneNames.PathOf"/> 推导（Lab 二级目录的唯一真源）。
    /// </summary>
    public static partial class WaterLabSetup
    {
        const string ShaderPathOcean = "Assets/Art/Shaders/WaterLab/WaterLabOcean.shader";
        const string ShaderPathSand = "Assets/Art/Shaders/WaterLab/WaterLabSand.shader";
        const string ShaderPathWhitewater = "Assets/Art/Shaders/WaterLab/WaterLabWhitewater.shader";
        const string ShaderPathProp = "Assets/Art/Shaders/WaterLab/WaterLabProp.shader";
        const string ComputePath = "Assets/Art/Shaders/WaterLab/WaterLabSim.compute";
        const string MaterialFolder = "Assets/Art/Materials/WaterLab";
        // I5b 挂接的复刻 shader 件（I5a d11ed7c0 提交）与 Strata 层理图（sa0 pid212，
        // I5a 已按数据贴图口径入库：sRGB off/Repeat/Bilinear）。
        const string ShaderPathBorders = "Assets/Art/Shaders/WaterLab/ReplicaBorders.shader";
        const string ShaderPathSkybox = "Assets/Art/Shaders/WaterLab/ReplicaSkybox.shader";
        const string ShaderPathFrame = "Assets/Art/Shaders/WaterLab/ReplicaFrame.shader";
        const string StrataRefPath = "Assets/Art/Textures/WaterLab/Strata_Ref.png";
        // I6b 植物挂接件：ReplicaPlant.shader（I6a）+ 14 张 imposter 图集
        // （Assets/Art/Textures/WaterLab/Plants/，13 材质图集 + PlanterThumbnail）。
        const string ShaderPathPlant = "Assets/Art/Shaders/WaterLab/ReplicaPlant.shader";
        const string PlantsFolder = "Assets/Art/Textures/WaterLab/Plants";

        /// <summary>主菜单快照（I7 ReplicaMode 数据底座）：B 流 frida dump 的
        /// groundHeight/waterAmount，256² float32，Unity 按 TextAsset 导入。
        /// MenuWeights512 = W1 耦合权重场（B2 定案，512² float32 = 4bit 权重/15）。</summary>
        const string ReplicaFolder = "Assets/Art/WaterLabReplica";
        const string ReplicaGroundPath = ReplicaFolder + "/MenuGround256.bytes";
        const string ReplicaWaterPath = ReplicaFolder + "/MenuWater256.bytes";
        const string ReplicaWeightsPath = ReplicaFolder + "/MenuWeights512.bytes";

        /// <summary>
        /// ReplicaMode（协调者 Phase2 裁决）：快照资产可加载即开——地形/水位/装配走
        /// 主菜单快照；任一缺失（或校验失败）回退程序剖面。装配期先把快照灌进静态
        /// 采样器，<see cref="WaterLabRules.TerrainHeight"/> 的委托即刻生效，地形网格、
        /// 水底参照物与模拟初值自动同源。
        /// </summary>
        public static bool ReplicaMode => WaterLabReplicaSnapshot.HasData;

        /// <summary>装配开始时调用：把 .bytes 灌进静态采样器（已加载则跳过）。</summary>
        static void EnsureReplicaSnapshotLoaded()
        {
            if (WaterLabReplicaSnapshot.HasData)
                return;
            var ground = AssetDatabase.LoadAssetAtPath<TextAsset>(ReplicaGroundPath);
            var water = AssetDatabase.LoadAssetAtPath<TextAsset>(ReplicaWaterPath);
            if (ground == null || water == null)
            {
                Debug.LogWarning($"[WaterLabSetup] ReplicaMode=关：快照资产缺失"
                    + $"（{ReplicaGroundPath} / {ReplicaWaterPath}），使用程序剖面回退。");
                return;
            }
            try
            {
                WaterLabReplicaSnapshot.Load(ground.bytes, water.bytes);
                Debug.Log($"[WaterLabSetup] ReplicaMode=开（主菜单快照）{WaterLabReplicaSnapshot.Describe()}");
            }
            catch (System.Exception e)
            {
                WaterLabReplicaSnapshot.Unload();
                Debug.LogError($"[WaterLabSetup] 快照校验失败，回退程序剖面：{e.Message}");
            }
        }

        [MenuItem("Tools/PirateCrew/WaterLab/Build Scene")]
        public static void BuildScene()
        {
            // 确认闸（审计 T2/P1）：本链会 NewScene(Single) 顶掉当前场景、并整目录删除材质库，
            // 两个确认都放在动作之前——拒绝时什么都不动（NewScene 一旦执行，当前场景就回不来了）。
            if (!EditorDestructiveGuard.ConfirmSceneReplacement("重建 WaterLab 实验水体场景"))
                return;

            // 资产删除确认：材质目录重建语义 = 先删后建，目录里若被手放过材质会一并删除。
            if (!EditorDestructiveGuard.ConfirmAssetDeletion(
                    "重建 WaterLab 实验水体场景", EditorDestructiveGuard.CountAssetsInFolder(MaterialFolder)))
            {
                Debug.LogWarning("[WaterLabSetup] 已取消重建：材质目录删除未被确认（未动任何内容）。");
                return;
            }

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // ReplicaMode 先行（I7）：快照可加载与否决定本轮装配走复刻件还是程序回退。
            EnsureReplicaSnapshotLoaded();

            // 材质目录先删后建：shader 默认值改动只影响新建材质，旧 .mat 会锁死旧参数
            //（序列化陷阱）。重建语义 = 全量重装配。
            AssetDatabase.DeleteAsset(MaterialFolder);
            EnsureFolder(MaterialFolder); // 材质目录先建（装配过程中就要写材质资产）

            CreateLighting();
            var camera = CreateCamera();
            CreateTerrain();
            if (ReplicaMode)
                EnsurePlants(); // I6b：13 组植物 imposter 系统（原作 Beach 摆放树复刻，含水底参照物职能）
            else
                CreateBottomProps(); // 回退（程序剖面）：随机撒点参照物，只求透明感可读
            CreateWaterSurface();
            EnsureBorders(); // I5b：Back/FrontGround/FrontWater 三剖面 + Frame 白模件（H 流几何契约）
            EnsureSkybox(); // I5b：RenderSettings.skybox = ReplicaSkybox（t=1/3 菜单时刻真值）
            CreateSimulation(camera); // 相机随注：白水逐粒视锥剔除要用它的 6 平面
            EnsureWhitewaterFeature();
            // GI 链收口（L3-sand 分解定案）：ReplicaGiFeature 自 I3 交付后从未安装——
            // 域常量（g_GiDomainMin/Size）永不发布→消费端域掩码≡0 回退 ambient 常量，
            // 即沙面 ×0.73 缺口的 GI 半边（占 49-58%）。Feature 装上后全链自举
            // （顶视 sceneVoxels→Gi/BlurGi→PushConstants）。
            WaterLabGiInstaller.Install();
            EnsureScatter(); // C 流入口（并行开发中，反射兜底，见方法注释）
            EnsurePostProcess(camera); // I4：DoF+Vignette（F 流参数直译，无 tonemap/bloom）

            Directory.CreateDirectory("Assets/Scenes/Lab");
            var path = SceneNames.PathOf(SceneNames.WaterLab);
            EditorSceneManager.SaveScene(scene, path);
            // B 流管线件：场景已保存为 WaterLab.unity，切管线副本（HDR on/MSAA off）。
            // batchmode 出图（本类 BuildSceneAndCapture）没有人手开场景，靠这里生效；
            // 编辑器下 WaterLabPipelineSwitch 挂了 sceneOpened/playMode 事件，切走自动还原。
            WaterLabPipelineSwitch.Apply();
            EnsureRt0DumpFeature(); // L3 工具件：rt0 dump Feature 幂等注入（L3 工具轮加法）
            Debug.Log($"[WaterLabSetup] 场景已装配并保存：{path}");
        }

        /// <summary>无头出图组合入口：重建场景 → 武装截图器（它进 Play 抓完自己 Exit 收口）。
        /// 必须带图形跑（capture 铁律禁 -nographics）；输出目录 <c>PC3D_CAPTURE_DIR</c>。
        /// 不经 HeadlessChain：截图器是异步武装流程，链式器的同步收口会掐死它。</summary>
        public static void BuildSceneAndCapture()
        {
            BuildScene();
            WaterLabL3CaptureHooks.Arm(); // L3 工具件：分辨率钩子 + rt0 dump 武装时序（WaterLabL3CaptureHooks.cs）
            BattleHudScreenshot.CaptureHeadless();
        }
    }
}
