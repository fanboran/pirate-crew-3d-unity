using System.Collections.Generic;
using System.IO;
using PirateCrew.Core;
using PirateCrew.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using PirateCrew.EditorTools.BuildSystem;

namespace PirateCrew.EditorTools
{
    /// <summary>
    /// 组件展示**实机调试窗口**的场景构建（<see cref="ScenePath"/>）：
    /// 场景内容刻意最小——一台纯色清屏的相机 + 一个 <see cref="UiShowcaseBoot"/>，
    /// 页面全部由运行时建（与采集链路同一份 <see cref="PirateCrew.UI.PartsGalleryPage"/>），场景里没有
    /// 要手维护的 UI 层级。菜单：
    ///   · 构建：生成/刷新场景（不登记 Build Settings——演示场景不随构建发布）；
    ///   · 构建并播放：构建完直接进 Play（= 创始人要的"专门开一个实机调试窗口"）；
    ///   · 采集实机截图：命令行出口（带图形的编辑器进程，非 batchmode——UGUI 截图
    ///     需要真渲染），落 <c>export/ui-pixel-4a/showcase-live.png</c> 后退出进程。
    /// </summary>
    public static class UiShowcaseSceneSetup
    {
        static readonly string ScenePath = BuildScenes.PathOf(SceneNames.UIShowcase);
        const string CaptureDir = "export/ui-pixel-4a";
        const string CaptureFile = "showcase-live.png";

        /// <summary>构建（或刷新）组件展示场景：最小内容 + 自足接线，登记进 Build Settings。</summary>
        [MenuItem("PirateCrew/UI/构建组件展示场景（实机调试窗口）")]
        public static void Build()
        {
            // 确认闸（审计 T2/P1）：BuildCore 里 NewScene(Single) 会把当前打开的场景直接顶掉。
            // 只挡菜单入口——截图状态机（CaptureStep，命令桥/命令行出口）是程序化链路，
            // 无人应答对话框，直接走 BuildCore 零打扰（与 HeadlessChain 放行同口径）。
            if (!EditorDestructiveGuard.ConfirmSceneReplacement("构建组件展示场景"))
                return;

            BuildCore();
        }

        /// <summary>构建并直接进 Play——实机调试窗口一步到位。</summary>
        [MenuItem("PirateCrew/UI/打开组件展示（构建并播放）")]
        public static void BuildAndPlay()
        {
            // 确认闸（审计 T2/P1）：破坏点与 Build 相同（BuildCore 里 NewScene(Single)），问一次。
            if (!EditorDestructiveGuard.ConfirmSceneReplacement("构建组件展示场景"))
                return;

            BuildCore();
            EditorApplication.isPlaying = true;
        }

        /// <summary>
        /// Build 的实际装配体：程序化调用方（截图状态机 case 0 / 命令行出图出口）直接走这里，
        /// 不弹确认——无人值守链路必须零打扰。
        /// </summary>
        static void BuildCore()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            GameObject cameraGo = new GameObject("Main Camera");
            cameraGo.tag = "MainCamera";
            Camera camera = cameraGo.AddComponent<Camera>();
            // 底色与陈列页全屏底同源（Frame tone 暗档）：窗口在它真实所属的深底上展示。
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = PixelSkin.DarkOf(PixelTone.Frame);
            camera.orthographic = true;
            camera.nearClipPlane = -10f;

            new GameObject("ShowcaseBoot").AddComponent<UiShowcaseBoot>();

            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(), ScenePath);
            // 出包注册已删（清理波裁决：演示场景不随构建发布；本场景仅供编辑器内验收对拍）。
            Debug.Log("[UiShowcaseSceneSetup] 组件展示场景已构建：" + ScenePath);
        }

        /// <summary>
        /// 命令行出口：<c>-executeMethod ...CaptureFromCommandLine -uiShowcaseOut &lt;绝对目录&gt;</c>。
        /// **必须带图形跑**（不给 -batchmode/-nographics）：开场景 → 进 Play → 等布局与
        /// TMP 动态图集收口 → ScreenCapture → 退 Play → 退出编辑器进程。退出码 0 = 出图成功。
        /// </summary>
        [MenuItem("PirateCrew/UI/采集组件展示截图（命令行出口）")]
        public static void CaptureFromCommandLine()
        {
            StartCapture(GetArg("-uiShowcaseOut"), exitOnFinish: true);
        }

        /// <summary>
        /// 命令桥入口（**常开编辑器**）：启动截图流程但**绝不退出编辑器**——
        /// 完成后只回写结果（2026-09-23 约定：编辑器常开，不再有任何 Exit）。
        /// </summary>
        public static void StartCapture()
        {
            StartCapture(Path.GetFullPath(CaptureDir), exitOnFinish: false);
        }

        static void StartCapture(string dir, bool exitOnFinish)
        {
            SessionState.SetString(CaptureDirKey, dir);
            SessionState.SetInt(StateKey, 0);
            SessionState.SetBool(PendingKey, true);
            SessionState.SetBool(ExitOnFinishKey, exitOnFinish);
            EditorApplication.update += CaptureStep;
            Debug.Log("[UiShowcaseSceneSetup] 实机截图流程启动 → " + dir);
        }

        // 进 Play 会触发 domain reload，update 订阅与闭包状态都会被清掉——
        // 状态机全部放 SessionState（本会话内跨 reload 存活），并用 InitializeOnLoad 重新挂钩。
        const string PendingKey = "UiShowcaseCapture.Pending";
        const string StateKey = "UiShowcaseCapture.State";
        const string WaitKey = "UiShowcaseCapture.Wait";
        const string CaptureDirKey = "UiShowcaseCapture.Dir";
        const string ExitOnFinishKey = "UiShowcaseCapture.ExitOnFinish";

        [InitializeOnLoadMethod]
        static void RehookCaptureAfterReload()
        {
            if (SessionState.GetBool(PendingKey, false))
                EditorApplication.update += CaptureStep;
        }

        static void CaptureStep()
        {
            string dir = SessionState.GetString(CaptureDirKey, CaptureDir);
            string path = Path.Combine(dir, CaptureFile);
            switch (SessionState.GetInt(StateKey, 0))
            {
                case 0:
                    BuildCore(); // 程序化出图链路：不弹场景确认（见 BuildCore 注释）
                    Screen.SetResolution(1920, 1080, false);
                    SessionState.SetInt(StateKey, 1);
                    break;
                case 1:
                    EditorApplication.isPlaying = true;
                    SessionState.SetInt(StateKey, 2);
                    break;
                case 2:
                    // 游戏视口必须**正好 1920×1080**：画布 640 艺术像素 × 3，视口差一点
                    // （实测自由拉伸的 1998×1154）就把整页按 ~1.04 非整数倍缩放，
                    // 像素字形的竖笔画 3px/4px 交替，读成"重影"（第一张实机截图的教训）。
                    ForceGameViewSize(1920, 1080);
                    if (EditorApplication.isPlaying && Time.frameCount > 90)
                    {
                        Directory.CreateDirectory(dir);
                        ScreenCapture.CaptureScreenshot(path);
                        SessionState.SetInt(StateKey, 3);
                        SessionState.SetInt(WaitKey, 0);
                    }
                    break;
                case 3:
                    if (SessionState.GetInt(WaitKey, 0) > 20)
                    {
                        Debug.Log("[UiShowcaseSceneSetup] 实机截图完成：" + path);
                        EditorApplication.isPlaying = false;
                        SessionState.SetInt(StateKey, 4);
                        SessionState.SetInt(WaitKey, 0);
                    }
                    else
                    {
                        SessionState.SetInt(WaitKey, SessionState.GetInt(WaitKey, 0) + 1);
                    }
                    break;
                case 4:
                    if (!EditorApplication.isPlaying)
                    {
                        if (SessionState.GetInt(WaitKey, 0) > 5)
                        {
                            SessionState.SetBool(PendingKey, false);
                            EditorApplication.update -= CaptureStep;
                            Debug.Log("[UiShowcaseSceneSetup] 截图流程结束：" + path
                                + "（存在=" + File.Exists(path) + "）");
                            if (SessionState.GetBool(ExitOnFinishKey, false))
                                EditorApplication.Exit(File.Exists(path) ? 0 : 1);
                        }
                        else
                        {
                            SessionState.SetInt(WaitKey, SessionState.GetInt(WaitKey, 0) + 1);
                        }
                    }
                    break;
            }
        }

        /// <summary>登记进 Build Settings（插在 Bootstrapper 之后；重跑幂等）。
        /// 标准装配链（SceneSetup/ManagementSceneSetup 的 RegisterBuildSettings）已把本场景
        /// 列进固定清单——此方法仅服务本装配器单独跑时的兜底。</summary>
        static void RegisterInBuildSettings()
        {
            List<EditorBuildSettingsScene> list = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            if (list.Exists(s => s.path == ScenePath))
                return;
            int insert = list.FindIndex(s => s.path.EndsWith("Bootstrapper.unity"));
            list.Insert(insert < 0 ? list.Count : insert + 1, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = list.ToArray();
        }

        static string GetArg(string name)
        {
            string[] args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == name)
                    return args[i + 1];
            }
            return null;
        }

        /// <summary>公开视口钉尺寸出口（同 <see cref="ForceGameViewSize"/>；四屏实机采集复用）。</summary>
        public static void ForceGameViewSizePublic(int width, int height) => ForceGameViewSize(width, height);

        /// <summary>
        /// 把游戏视口钉到指定尺寸。`Screen.SetResolution` 在编辑器里管不住 Game 视图
        /// （采集到的是视口实际大小），得走编辑器 API：优先 <c>PlayModeWindow.SetViewSize</c>，
        /// 旧版本回落 <c>SetRenderingResolution</c>。都没有就打警告继续（出图尺寸会漂）。
        /// </summary>
        static void ForceGameViewSize(int width, int height)
        {
            System.Type playModeWindow = typeof(UnityEditor.Editor).Assembly
                .GetType("UnityEditor.PlayModeWindow");
            if (playModeWindow == null)
            {
                Debug.LogWarning("[UiShowcaseSceneSetup] 找不到 UnityEditor.PlayModeWindow，游戏视口尺寸未钉住");
                return;
            }
            var setViewSize = playModeWindow.GetMethod("SetViewSize",
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static,
                null, new[] { typeof(int), typeof(int) }, null);
            if (setViewSize != null)
            {
                setViewSize.Invoke(null, new object[] { width, height });
                return;
            }
            var setRendering = playModeWindow.GetMethod("SetRenderingResolution",
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
            if (setRendering != null)
                setRendering.Invoke(null, new object[] { (uint)width, (uint)height });
            else
                Debug.LogWarning("[UiShowcaseSceneSetup] PlayModeWindow 无 SetViewSize/SetRenderingResolution，"
                    + "游戏视口尺寸未钉住（出图可能非 1920×1080）");
        }
    }
}
