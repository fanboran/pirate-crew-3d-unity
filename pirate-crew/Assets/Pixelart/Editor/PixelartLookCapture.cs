using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using PirateCrew.Core;
using PirateCrew.Rendering.Pixelart;

namespace PirateCrew.EditorTools
{
    /// <summary>
    /// 像素化场景的**编辑器内实拍**（不出包）：打开场景进 Play，等像素化 rig 跑稳后把主相机的
    /// 最终像素化输出读回成 PNG。用来比对"两个场景的默认观感是不是同一个"
    /// （<c>PixelartPilot</c> ↔ <c>Battle</c>），也可以喂给 <c>tools/pixel-review</c> 的判据脚本。
    ///
    /// 【为什么读 RenderTexture 而不是 ScreenCapture】无窗口焦点的编辑器里
    /// <c>ScreenCapture.CaptureScreenshot</c> 会写出重复帧；把主相机的 <c>targetTexture</c> 指到一张
    /// 固定尺寸的 RT、在 <c>endCameraRendering</c> 里直读，逐帧都是真的。rig 的像素网格按相机的
    /// 实际像素目标反推，所以 RT 尺寸就是"屏幕"尺寸。
    ///
    /// 【为什么进 Play 而不是开 runInEditMode】默认观感有一半是运行期才定的：设置页的像素档
    /// （<c>PixelScaleService</c> → rig 换档）、内容转换器换装、Battle 的相机驱动。只有 Play 才是
    /// "玩的时候看到的那个画面"。
    ///
    /// 用法（要图形设备，**不带 -nographics / -quit**；拍完编辑器自己退出）：
    /// <code>
    /// Unity.exe -projectPath &lt;工程&gt; -executeMethod PirateCrew.EditorTools.PixelartLookCapture.FromCommandLine
    ///           -captureScene PixelartPilot -captureOut &lt;绝对目录&gt; [-captureWidth 1920 -captureHeight 1080]
    /// </code>
    /// </summary>
    public static class PixelartLookCapture
    {
        const string LogTag = "[PixelartLookCapture]";
        const string SessionKey = "PirateCrew.PixelartLookCapture.Pending";

        [Serializable]
        public sealed class Pending
        {
            public string scene;
            public string dir;
            public int width = 1920;
            public int height = 1080;
        }

        public static void FromCommandLine()
        {
            string sceneName = Arg("-captureScene");
            string outDir = Arg("-captureOut");
            if (string.IsNullOrEmpty(sceneName) || string.IsNullOrEmpty(outDir))
            {
                Debug.LogError(LogTag + " 需要 -captureScene <场景名> 与 -captureOut <绝对目录>。");
                EditorApplication.Exit(2);
                return;
            }

            var job = new Pending
            {
                scene = sceneName,
                dir = Path.GetFullPath(outDir),
                width = int.TryParse(Arg("-captureWidth"), out int width) ? width : 1920,
                height = int.TryParse(Arg("-captureHeight"), out int height) ? height : 1080,
            };

            string scenePath = SceneNames.PathOf(sceneName);
            if (string.IsNullOrEmpty(scenePath))
            {
                Debug.LogError(LogTag + " 不认识的场景名：" + sceneName);
                EditorApplication.Exit(2);
                return;
            }

            EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            Camera camera = Camera.main;
            if (camera == null || camera.GetComponent<PixelartCameraRig>() == null)
            {
                Debug.LogError(LogTag + " 场景 " + sceneName + " 里没有挂 PixelartCameraRig 的主相机。");
                EditorApplication.Exit(2);
                return;
            }

            // 进 Play 会重载域：待办落 SessionState（跨域重载存活），由 Install 的轮询在 Play 开始后接手。
            SessionState.SetString(SessionKey, JsonUtility.ToJson(job));
            EditorApplication.EnterPlaymode();
        }

        /// <summary>每次域重载后重新挂轮询（静态回调不跨域重载）。</summary>
        [InitializeOnLoadMethod]
        static void Install()
        {
            EditorApplication.update += Tick;
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying)
                return;

            string pending = SessionState.GetString(SessionKey, string.Empty);
            if (string.IsNullOrEmpty(pending))
                return;
            SessionState.SetString(SessionKey, string.Empty);

            Pending job = JsonUtility.FromJson<Pending>(pending);
            new GameObject("__PixelartLookCapture").AddComponent<PixelartLookCaptureDriver>().Run(job);
        }

        static string Arg(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; i++)
            {
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
                    return args[i + 1];
            }

            return null;
        }
    }

    /// <summary>实拍驱动（只在 Play 期由 <see cref="PixelartLookCapture"/> 临时挂上，不进任何场景）。</summary>
    public sealed class PixelartLookCaptureDriver : MonoBehaviour
    {
        const string LogTag = "[PixelartLookCapture]";
        const int WarmupFrames = 45;

        PixelartLookCapture.Pending _job;
        Camera _camera;
        PixelartCameraRig _rig;
        RenderTexture _rt;
        Texture2D _readback;
        int _frame;
        bool _done;

        public void Run(PixelartLookCapture.Pending job)
        {
            _job = job;
            _camera = Camera.main;
            _rig = _camera != null ? _camera.GetComponent<PixelartCameraRig>() : null;
            if (_camera == null || _rig == null)
            {
                Debug.LogError(LogTag + " Play 起来后找不到挂 PixelartCameraRig 的主相机。");
                Finish(2);
                return;
            }

            if (!PixelartCameraRig.DeviceSupportsPath)
            {
                Debug.LogError(LogTag + " 本设备跑不了像素化路径（需要图形设备；不要带 -nographics）。");
                Finish(3);
                return;
            }

            Time.captureFramerate = 30;

            _rt = new RenderTexture(job.width, job.height, 24, RenderTextureFormat.ARGB32)
            {
                name = "__PixelartLookCaptureRT",
                antiAliasing = 1,
            };
            _rt.Create();
            _readback = new Texture2D(job.width, job.height, TextureFormat.RGBA32, false);
            _camera.targetTexture = _rt;

            RenderPipelineManager.endCameraRendering += OnEndCameraRendering;
        }

        void OnDestroy()
        {
            RenderPipelineManager.endCameraRendering -= OnEndCameraRendering;
            if (_camera != null)
                _camera.targetTexture = null;
            if (_rt != null)
            {
                _rt.Release();
                Destroy(_rt);
            }
            if (_readback != null)
                Destroy(_readback);
        }

        void OnEndCameraRendering(ScriptableRenderContext context, Camera camera)
        {
            if (camera != _camera || _done)
                return;

            _frame++;
            if (_frame < WarmupFrames)
                return;

            _done = true;

            RenderTexture.active = _rt;
            _readback.ReadPixels(new Rect(0f, 0f, _job.width, _job.height), 0, 0);
            _readback.Apply(false);
            RenderTexture.active = null;

            Directory.CreateDirectory(_job.dir);
            string path = Path.Combine(_job.dir, _job.scene + ".png");
            File.WriteAllBytes(path, _readback.EncodeToPNG());

            // 实拍读数一并打进日志：像素档 / 艺术画布 / 米每艺术像素 / 可见高度 / 底色。
            Debug.Log(LogTag + " 已实拍 " + _job.scene + " → " + path
                + "\n  像素档 " + _rig.PixelScale + "×，艺术画布 " + _rig.RenderWidth + "×" + _rig.RenderHeight
                + "\n  米每艺术像素 " + _rig.UnitSize.ToString("0.000000")
                + "，可见高度 " + (_camera.orthographicSize * 2f).ToString("0.00") + "m"
                + "\n  正交 size " + _camera.orthographicSize.ToString("0.00")
                + "，底色 #" + ColorUtility.ToHtmlStringRGB(_camera.backgroundColor));

            Finish(0);
        }

        void Finish(int exitCode)
        {
            EditorApplication.isPlaying = false;
            EditorApplication.Exit(exitCode);
        }
    }
}
