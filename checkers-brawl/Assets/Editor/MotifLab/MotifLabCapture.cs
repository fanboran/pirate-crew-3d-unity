using System;
using System.IO;
using System.Text;
using CheckersBrawl.MotifLab;
using CheckersBrawl.Rendering.Pixelart;
using CheckersBrawl.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace CheckersBrawl.EditorTools
{
    /// <summary>
    /// MotifLab 无头自动抓帧器（必须带图形设备运行）：
    /// 逐一激活首批母题示例，各导出：
    ///   · preview.png（1920×1080 标准 2× 静帧）
    ///   · motion/frame_NNNN.png + frames.txt（48 帧 @ 12fps = 4 秒交互动态，960×540 无损艺术画布）
    ///   · orbit/frame_NNNN.png + frames.txt（36 帧 @ 12fps = 360° 环拍，960×540 无损艺术画布）
    /// </summary>
    [InitializeOnLoad]
    public static class MotifLabCapture
    {
        const string ArmedKey = "PC3D_MotifLabCapture_Armed";

        const int RefWidth = PixelScaleContract.ReferenceScreenWidth;
        const int RefHeight = PixelScaleContract.ReferenceScreenHeight;
        const int MotionFrames = 48;
        const int OrbitFrames = 36;
        const float CaptureFps = 12f;
        const int SettleTicksPerStage = 5;

        enum Phase
        {
            SelectDemo,
            SettleDemo,
            CapturePreviewAndMotion,
            CaptureOrbit,
            Done,
        }

        static string[] s_TargetIds;
        static string s_OutputRoot;
        static MotifLabHost s_Host;
        static Camera s_Cam;
        static RenderTexture s_Rt;
        static Texture2D s_FullTex;
        static Texture2D s_CanvasTex;
        static Color32[] s_CanvasBuf;

        static int s_DemoCursor;
        static Phase s_Phase;
        static int s_SettleLeft;
        static int s_FrameCursor;
        static int s_LastFrameCount = -1;
        static readonly StringBuilder s_FramesLog = new StringBuilder();

        static bool Armed => SessionState.GetBool(ArmedKey, false);

        static MotifLabCapture()
        {
            if (Armed)
                EditorApplication.update += Tick;
        }

        /// <summary>无头一次性入口：重建场景 → 进 Play → 全量抓帧并退出。</summary>
        public static void BuildAndCaptureHeadless()
        {
            if (Armed)
                return;

            if (!MotifLabSceneSetup.Build())
            {
                Debug.LogError("[MotifLabCapture] 场景装配失败。");
                EditorApplication.Exit(1);
                return;
            }

            StartCapture();
        }

        [MenuItem("CheckersBrawl/Scenes/导出 MotifLab 全套抓帧")]
        public static void CaptureFromMenu()
        {
            if (Armed)
                return;
            BuildAndCaptureHeadless();
        }

        static void StartCapture()
        {
            SessionState.SetBool(ArmedKey, true);
            ResetStaticState();
            EditorSceneManager.OpenScene(MotifLabSceneSetup.ScenePath, OpenSceneMode.Single);
            EditorApplication.isPlaying = true;
            EditorApplication.update += Tick;
        }

        static void ResetStaticState()
        {
            s_TargetIds = null;
            s_OutputRoot = null;
            s_Host = null;
            s_Cam = null;
            s_DemoCursor = 0;
            s_Phase = Phase.SelectDemo;
            s_SettleLeft = 0;
            s_FrameCursor = 0;
            s_LastFrameCount = -1;
            s_FramesLog.Clear();
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying)
                return;

            try
            {
                TickInner();
            }
            catch (Exception e)
            {
                Debug.LogError("[MotifLabCapture] 抓帧异常：" + e);
                Abort(1);
            }
        }

        static void TickInner()
        {
            if (s_Host == null)
            {
                s_Host = UnityEngine.Object.FindFirstObjectByType<MotifLabHost>();
                if (s_Host == null)
                    return;

                s_Cam = s_Host.MainCamera != null ? s_Host.MainCamera : Camera.main;
                if (s_Cam == null)
                    throw new InvalidOperationException("找不到主相机。");

                PixelScaleService.SetScale(PixelScaleContract.PixelScaleDefault);
                Screen.SetResolution(RefWidth, RefHeight, false);
                Time.captureFramerate = Mathf.RoundToInt(CaptureFps);

                if (s_Rt == null)
                    s_Rt = new RenderTexture(RefWidth, RefHeight, 24);
                s_Cam.targetTexture = s_Rt;

                s_Host.ExternalDriven = true;
                s_Host.ShowHud = false;

                s_TargetIds = ParseTargetIds();
                s_OutputRoot = ResolveOutputRoot();
                s_DemoCursor = 0;
                s_Phase = Phase.SelectDemo;
                s_SettleLeft = 4;
                return;
            }

            if (s_Host.Rig == null || s_Host.Rig.RenderWidth <= 0)
                return;

            int frame = Time.frameCount;
            if (frame == s_LastFrameCount)
                return;
            s_LastFrameCount = frame;

            switch (s_Phase)
            {
                case Phase.SelectDemo:
                    if (s_SettleLeft-- > 0)
                        return;

                    if (s_TargetIds == null || s_DemoCursor >= s_TargetIds.Length)
                    {
                        s_Phase = Phase.Done;
                        return;
                    }

                    string targetId = s_TargetIds[s_DemoCursor];
                    if (!s_Host.SelectDemo(targetId, applyOrbitPose: true))
                        throw new InvalidOperationException("未知母题 Id: " + targetId);

                    s_Host.StepSimulation(0f, 0f);
                    Physics.SyncTransforms();
                    s_SettleLeft = SettleTicksPerStage;
                    s_Phase = Phase.SettleDemo;
                    break;

                case Phase.SettleDemo:
                    if (s_SettleLeft-- > 0)
                    {
                        s_Cam.Render();
                        return;
                    }

                    string demoId = s_TargetIds[s_DemoCursor];
                    string demoDir = Path.Combine(s_OutputRoot, demoId);
                    Directory.CreateDirectory(demoDir);
                    Directory.CreateDirectory(Path.Combine(demoDir, "motion"));
                    Directory.CreateDirectory(Path.Combine(demoDir, "orbit"));

                    // 先导出一张 1920×1080 的基准静帧预览（时间推到第 18 帧时刻，让冲击/光影展现充分）。
                    s_Host.StepSimulation(1.10f, 1f / CaptureFps);
                    Physics.SyncTransforms();
                    s_Cam.Render();
                    WriteFullPreviewPng(Path.Combine(demoDir, "preview.png"));

                    // 复位回 0 准备采集完整循环动态序列
                    s_Host.ResetDemo();
                    s_FrameCursor = 0;
                    s_FramesLog.Clear();
                    s_Phase = Phase.CapturePreviewAndMotion;
                    break;

                case Phase.CapturePreviewAndMotion:
                    StepMotionFrame();
                    break;

                case Phase.CaptureOrbit:
                    StepOrbitFrame();
                    break;

                case Phase.Done:
                    Finish();
                    break;
            }
        }

        static void StepMotionFrame()
        {
            string demoId = s_TargetIds[s_DemoCursor];
            string motionDir = Path.Combine(s_OutputRoot, demoId, "motion");

            float dt = 1f / CaptureFps;
            float simTime = s_FrameCursor * dt;

            // 第 24 帧触发一次手动交互脉冲，突出主动互动表现力
            if (s_FrameCursor == 24)
                s_Host.TriggerAction();

            s_Host.StepSimulation(simTime, dt);
            Physics.SyncTransforms();
            s_Cam.Render();

            string pngPath = Path.Combine(motionDir, "frame_" + s_FrameCursor.ToString("D4") + ".png");
            WriteArtCanvasFramePng(pngPath);
            s_FramesLog.Append(s_FrameCursor).Append(' ').Append(simTime.ToString("F4")).Append('\n');

            s_FrameCursor++;
            if (s_FrameCursor >= MotionFrames)
            {
                File.WriteAllText(Path.Combine(motionDir, "frames.txt"), s_FramesLog.ToString());
                Debug.Log("[MotifLabCapture] " + demoId + " motion 完成 (" + MotionFrames + " 帧)");

                s_FrameCursor = 0;
                s_FramesLog.Clear();
                s_Phase = Phase.CaptureOrbit;
            }
        }

        static void StepOrbitFrame()
        {
            string demoId = s_TargetIds[s_DemoCursor];
            string orbitDir = Path.Combine(s_OutputRoot, demoId, "orbit");
            IMotifDemo demo = s_Host.CurrentDemo;
            MotifAtmosphere atm = demo.Atmosphere;

            float yaw = atm.DefaultYaw + 360f * s_FrameCursor / OrbitFrames;
            s_Host.SetOrbitPose(atm.DefaultFocus, yaw, 30f, 60f);
            // 保持定格在富表现力时刻，同时略微呼吸动画展示实时立体材质
            float simTime = 1.0f + s_FrameCursor * (0.5f / OrbitFrames);
            s_Host.StepSimulation(simTime, 1f / CaptureFps);
            Physics.SyncTransforms();
            s_Cam.Render();

            string pngPath = Path.Combine(orbitDir, "frame_" + s_FrameCursor.ToString("D4") + ".png");
            WriteArtCanvasFramePng(pngPath);
            s_FramesLog.Append(s_FrameCursor).Append(' ').Append((s_FrameCursor / CaptureFps).ToString("F4")).Append('\n');

            s_FrameCursor++;
            if (s_FrameCursor >= OrbitFrames)
            {
                File.WriteAllText(Path.Combine(orbitDir, "frames.txt"), s_FramesLog.ToString());
                Debug.Log("[MotifLabCapture] " + demoId + " orbit 完成 (" + OrbitFrames + " 帧)");

                s_DemoCursor++;
                s_SettleLeft = 2;
                s_Phase = Phase.SelectDemo;
            }
        }

        static void WriteFullPreviewPng(string path)
        {
            ReadActiveTarget();
            File.WriteAllBytes(path, s_FullTex.EncodeToPNG());
        }

        static void WriteArtCanvasFramePng(string path)
        {
            ReadActiveTarget();

            const int step = PixelScaleContract.PixelScaleDefault;
            int w = RefWidth / step;
            int h = RefHeight / step;

            if (s_CanvasTex == null || s_CanvasTex.width != w || s_CanvasTex.height != h)
            {
                if (s_CanvasTex != null)
                    UnityEngine.Object.DestroyImmediate(s_CanvasTex);
                s_CanvasTex = new Texture2D(w, h, TextureFormat.RGB24, false);
                s_CanvasBuf = new Color32[w * h];
            }

            Color32[] src = s_FullTex.GetPixels32();
            for (int y = 0; y < h; y++)
            {
                int srcRow = y * step * RefWidth;
                int dstRow = y * w;
                for (int x = 0; x < w; x++)
                    s_CanvasBuf[dstRow + x] = src[srcRow + x * step];
            }

            s_CanvasTex.SetPixels32(s_CanvasBuf);
            s_CanvasTex.Apply();
            File.WriteAllBytes(path, s_CanvasTex.EncodeToPNG());
        }

        static void ReadActiveTarget()
        {
            if (s_FullTex == null || s_FullTex.width != RefWidth || s_FullTex.height != RefHeight)
            {
                if (s_FullTex != null)
                    UnityEngine.Object.DestroyImmediate(s_FullTex);
                s_FullTex = new Texture2D(RefWidth, RefHeight, TextureFormat.RGB24, false);
            }

            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = s_Rt;
            s_FullTex.ReadPixels(new Rect(0, 0, RefWidth, RefHeight), 0, 0);
            s_FullTex.Apply();
            RenderTexture.active = prev;
        }

        static string[] ParseTargetIds()
        {
            string raw = Environment.GetEnvironmentVariable("PC3D_MOTIF_IDS");
            if (string.IsNullOrWhiteSpace(raw))
            {
                var all = new string[MotifLabCatalog.Entries.Length];
                for (int i = 0; i < all.Length; i++)
                    all[i] = MotifLabCatalog.Entries[i].Id;
                return all;
            }

            string[] parts = raw.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            return parts;
        }

        static string ResolveOutputRoot()
        {
            string envDir = Environment.GetEnvironmentVariable("PC3D_MOTIF_OUT");
            if (!string.IsNullOrWhiteSpace(envDir))
                return Path.GetFullPath(envDir);

            string repoRoot = Directory.GetParent(Application.dataPath).Parent.FullName;
            return Path.Combine(repoRoot, "temp", "motif-lab-out");
        }

        static void CleanupResources()
        {
            Time.captureFramerate = 0;
            SessionState.SetBool(ArmedKey, false);
            EditorApplication.update -= Tick;

            if (s_Cam != null)
                s_Cam.targetTexture = null;
            if (s_Rt != null)
            {
                s_Rt.Release();
                UnityEngine.Object.DestroyImmediate(s_Rt);
                s_Rt = null;
            }
            if (s_FullTex != null)
            {
                UnityEngine.Object.DestroyImmediate(s_FullTex);
                s_FullTex = null;
            }
            if (s_CanvasTex != null)
            {
                UnityEngine.Object.DestroyImmediate(s_CanvasTex);
                s_CanvasTex = null;
            }
        }

        static void Finish()
        {
            Debug.Log("[MotifLabCapture] 全部抓帧完成 → " + s_OutputRoot);
            CleanupResources();
            if (EditorApplication.isPlaying)
                EditorApplication.isPlaying = false;
            if (Application.isBatchMode)
                EditorApplication.Exit(0);
        }

        static void Abort(int exitCode)
        {
            CleanupResources();
            if (EditorApplication.isPlaying)
                EditorApplication.isPlaying = false;
            if (Application.isBatchMode)
                EditorApplication.Exit(exitCode);
        }
    }
}
