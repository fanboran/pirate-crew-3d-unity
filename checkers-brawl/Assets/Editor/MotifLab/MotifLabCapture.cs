using System;
using System.IO;
using System.Text;
using CheckersBrawl.MotifLab;
using CheckersBrawl.Rendering.Pixelart;
using CheckersBrawl.UI;
using UnityEditor;
using UnityEditor.Media;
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
        const int SettleTicksPerStage = 5;

        static int MotionFrames => EnvInt("PC3D_MOTIF_MOTION_FRAMES", 48);
        static int OrbitFrames => EnvInt("PC3D_MOTIF_ORBIT_FRAMES", 36);
        static int CineFrames => EnvInt("PC3D_MOTIF_CINE_FRAMES", 360);
        static float CaptureFps => EnvFloat("PC3D_MOTIF_FPS", 12f);
        static float CineSimSeconds =>
            EnvFloat("PC3D_MOTIF_CINE_SIM_SECONDS", CineFrames / Mathf.Max(1f, CaptureFps));
        static float CineHold => Mathf.Clamp(EnvFloat("PC3D_MOTIF_CINE_HOLD", 0.12f), 0f, 0.45f);
        static string CineEaseMode =>
            Environment.GetEnvironmentVariable("PC3D_MOTIF_CINE_EASE") ?? "smooth";
        static bool VideoMode => EnvInt("PC3D_MOTIF_VIDEO", 0) > 0;
        static bool VideoPng => EnvInt("PC3D_MOTIF_VIDEO_PNG", 0) > 0;
        static bool CineMode => EnvInt("PC3D_MOTIF_CINE", 0) > 0;
        static bool ShotMotion => ShotEnabled("motion");
        static bool ShotOrbit => ShotEnabled("orbit");

        enum Phase
        {
            SelectDemo,
            SettleDemo,
            CapturePreviewAndMotion,
            CaptureOrbit,
            CaptureCine,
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
        static MediaEncoder s_MotionEncoder;
        static MediaEncoder s_OrbitEncoder;
        static MediaEncoder s_CineEncoder;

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
            CloseEncoder(ref s_MotionEncoder);
            CloseEncoder(ref s_OrbitEncoder);
            CloseEncoder(ref s_CineEncoder);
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
                    if (!VideoMode)
                    {
                        Directory.CreateDirectory(Path.Combine(demoDir, "motion"));
                        Directory.CreateDirectory(Path.Combine(demoDir, "orbit"));
                    }

                    // 先导出一张 1920×1080 的基准静帧预览（时间推到第 18 帧时刻，让冲击/光影展现充分）。
                    s_Host.StepSimulation(1.10f, 1f / CaptureFps);
                    Physics.SyncTransforms();
                    s_Cam.Render();
                    WriteFullPreviewPng(Path.Combine(demoDir, "preview.png"));

                    // 复位回 0 准备采集完整循环动态序列
                    s_Host.ResetDemo();
                    s_FrameCursor = 0;
                    s_FramesLog.Clear();

                    bool wantMotion = !CineMode && (!VideoMode || ShotMotion);
                    bool wantOrbit = !CineMode && (!VideoMode || ShotOrbit);
                    bool wantCine = CineMode;
                    if (wantCine && !VideoMode)
                        throw new InvalidOperationException(
                            "PC3D_MOTIF_CINE 只在视频模式（PC3D_MOTIF_VIDEO=1）下有效。");
                    if (VideoMode)
                    {
                        if (wantMotion)
                            s_MotionEncoder = CreateVideoEncoder(Path.Combine(demoDir, "motion.mp4"));
                        if (wantOrbit)
                            s_OrbitEncoder = CreateVideoEncoder(Path.Combine(demoDir, "orbit.mp4"));
                        if (wantCine && !VideoPng)
                            s_CineEncoder = CreateVideoEncoder(Path.Combine(demoDir, "cine.mp4"));
                    }

                    if (wantMotion)
                        s_Phase = Phase.CapturePreviewAndMotion;
                    else if (wantOrbit)
                        s_Phase = Phase.CaptureOrbit;
                    else if (wantCine)
                        s_Phase = Phase.CaptureCine;
                    else
                        throw new InvalidOperationException("PC3D_MOTIF_SHOTS 没有可用镜头");
                    break;

                case Phase.CapturePreviewAndMotion:
                    StepMotionFrame();
                    break;

                case Phase.CaptureOrbit:
                    StepOrbitFrame();
                    break;

                case Phase.CaptureCine:
                    StepCineFrame();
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

            // 中段触发一次手动交互脉冲，突出主动互动表现力
            if (s_FrameCursor == Mathf.Max(1, Mathf.RoundToInt(MotionFrames * 0.4f)))
                s_Host.TriggerAction();

            s_Host.StepSimulation(simTime, dt);
            Physics.SyncTransforms();
            s_Cam.Render();

            if (VideoMode)
            {
                AppendVideo(s_MotionEncoder, s_FrameCursor);
            }
            else
            {
                string pngPath = Path.Combine(motionDir, "frame_" + s_FrameCursor.ToString("D4") + ".png");
                WriteArtCanvasFramePng(pngPath);
                s_FramesLog.Append(s_FrameCursor).Append(' ').Append(simTime.ToString("F4")).Append('\n');
            }

            s_FrameCursor++;
            if (s_FrameCursor >= MotionFrames)
            {
                if (VideoMode)
                {
                    CloseEncoder(ref s_MotionEncoder);
                    Debug.Log("[MotifLabCapture] " + demoId + " motion 完成 (" + MotionFrames + " 帧)");
                }
                else
                {
                    File.WriteAllText(Path.Combine(motionDir, "frames.txt"), s_FramesLog.ToString());
                    Debug.Log("[MotifLabCapture] " + demoId + " motion 完成 (" + MotionFrames + " 帧)");
                }

                s_FrameCursor = 0;
                s_FramesLog.Clear();
                if (!VideoMode || ShotOrbit)
                {
                    s_Phase = Phase.CaptureOrbit;
                }
                else
                {
                    s_DemoCursor++;
                    s_SettleLeft = 2;
                    s_Phase = Phase.SelectDemo;
                }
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

            if (VideoMode)
            {
                AppendVideo(s_OrbitEncoder, s_FrameCursor);
            }
            else
            {
                string pngPath = Path.Combine(orbitDir, "frame_" + s_FrameCursor.ToString("D4") + ".png");
                WriteArtCanvasFramePng(pngPath);
                s_FramesLog.Append(s_FrameCursor).Append(' ').Append((s_FrameCursor / CaptureFps).ToString("F4")).Append('\n');
            }

            s_FrameCursor++;
            if (s_FrameCursor >= OrbitFrames)
            {
                if (VideoMode)
                {
                    CloseEncoder(ref s_OrbitEncoder);
                    Debug.Log("[MotifLabCapture] " + demoId + " orbit 完成 (" + OrbitFrames + " 帧)");
                }
                else
                {
                    File.WriteAllText(Path.Combine(orbitDir, "frames.txt"), s_FramesLog.ToString());
                    Debug.Log("[MotifLabCapture] " + demoId + " orbit 完成 (" + OrbitFrames + " 帧)");
                }

                s_DemoCursor++;
                s_SettleLeft = 2;
                s_Phase = Phase.SelectDemo;
            }
        }

        /// <summary>
        /// 宣传镜头：缓动 yaw + 焦点偏移，仿真时间被拉长（CINE_SIM_SECONDS 铺满整条素材），
        /// 首尾各留 CINE_HOLD 定格。输出 cine.mp4，供剪辑直接使用。
        /// </summary>
        static void StepCineFrame()
        {
            string demoId = s_TargetIds[s_DemoCursor];
            IMotifDemo demo = s_Host.CurrentDemo;
            MotifAtmosphere atm = demo.Atmosphere;

            ParseCineFor(demoId, out float yaw0, out float yaw1, out Vector2 focus0, out Vector2 focus1);
            float t = CineEase(s_FrameCursor / (float)Mathf.Max(1, CineFrames - 1));
            float yaw = atm.DefaultYaw + Mathf.LerpUnclamped(yaw0, yaw1, t);
            Vector3 focus = atm.DefaultFocus + new Vector3(
                Mathf.LerpUnclamped(focus0.x, focus1.x, t), 0f,
                Mathf.LerpUnclamped(focus0.y, focus1.y, t));
            s_Host.SetOrbitPose(focus, yaw, 30f, 60f);

            // 仿真时间线性推进、与缓动解耦：镜头可以慢，水/极光/粒子仍按稳定速度呼吸。
            float simTime = 1.0f + CineSimSeconds * (s_FrameCursor / (float)Mathf.Max(1, CineFrames));
            s_Host.StepSimulation(simTime, CineSimSeconds / Mathf.Max(1, CineFrames));
            Physics.SyncTransforms();
            s_Cam.Render();
            if (VideoPng)
            {
                ReadActiveTarget();
                string framesDir = Path.Combine(s_OutputRoot, demoId, "cine.mp4.frames");
                Directory.CreateDirectory(framesDir);
                File.WriteAllBytes(
                    Path.Combine(framesDir, "frame_" + s_FrameCursor.ToString("D4") + ".png"),
                    s_FullTex.EncodeToPNG());
            }
            else
            {
                AppendVideo(s_CineEncoder, s_FrameCursor);
            }

            s_FrameCursor++;
            if (s_FrameCursor >= CineFrames)
            {
                CloseEncoder(ref s_CineEncoder);
                Debug.Log("[MotifLabCapture] " + demoId + " cine 完成 (" + CineFrames + " 帧)");
                s_FrameCursor = 0;
                s_FramesLog.Clear();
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

        static void AppendVideo(MediaEncoder encoder, int frame)
        {
            if (encoder == null)
                throw new InvalidOperationException("视频编码器未创建");
            ReadActiveTarget();
            int fps = Mathf.Max(1, Mathf.RoundToInt(CaptureFps));
            if (!encoder.AddFrame(s_FullTex, new MediaTime(frame, (uint)fps, 1u)))
                throw new InvalidOperationException("AddFrame 失败：frame " + frame);
        }

        static MediaEncoder CreateVideoEncoder(string path)
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);
            if (File.Exists(path))
                File.Delete(path);
            int fps = Mathf.Max(1, Mathf.RoundToInt(CaptureFps));
            var attrs = new VideoTrackAttributes
            {
                width = (uint)RefWidth,
                height = (uint)RefHeight,
                frameRate = new MediaRational(fps, 1),
                includeAlpha = false,
                bitRateMode = VideoBitrateMode.High
            };
            Debug.Log("[MotifLabCapture] MediaEncoder 开写：" + RefWidth + "×" + RefHeight
                + " @ " + fps + "fps → " + path);
            return new MediaEncoder(path, attrs);
        }

        static void CloseEncoder(ref MediaEncoder encoder)
        {
            if (encoder == null)
                return;
            encoder.Dispose();
            encoder = null;
        }

        static int EnvInt(string name, int fallback)
        {
            return Environment.GetEnvironmentVariable(name) is string raw && int.TryParse(raw, out int v)
                ? v
                : fallback;
        }

        static float EnvFloat(string name, float fallback)
        {
            return Environment.GetEnvironmentVariable(name) is string raw && float.TryParse(raw, out float v)
                ? v
                : fallback;
        }

        /// <summary>
        /// 按母题 Id 取运镜参数：格式 "id=值;id=值"，没有 id 的那一项作全局缺省。
        /// 未配置返回 null。
        /// </summary>
        static string CineValue(string envName, string demoId)
        {
            string raw = Environment.GetEnvironmentVariable(envName);
            if (string.IsNullOrWhiteSpace(raw))
                return null;

            string fallback = null;
            foreach (string part in raw.Split(';'))
            {
                string p = part.Trim();
                if (p.Length == 0)
                    continue;

                int eq = p.IndexOf('=');
                if (eq < 0)
                {
                    fallback = p;
                    continue;
                }

                if (string.Equals(p.Substring(0, eq).Trim(), demoId, StringComparison.OrdinalIgnoreCase))
                    return p.Substring(eq + 1).Trim();
            }

            return fallback;
        }

        /// <summary>
        /// 解析一个母题的镜头参数：yaw 为相对 DefaultYaw 的起止角，focus 为相对 DefaultFocus 的
        /// x/z 偏移（dx0,dz0,dx1,dz1）。未配置时视为静止在默认机位。
        /// </summary>
        static void ParseCineFor(string demoId, out float yaw0, out float yaw1,
            out Vector2 focus0, out Vector2 focus1)
        {
            yaw0 = 0f;
            yaw1 = 0f;
            focus0 = Vector2.zero;
            focus1 = Vector2.zero;

            string yawRaw = CineValue("PC3D_MOTIF_CINE_YAW", demoId);
            if (!string.IsNullOrWhiteSpace(yawRaw))
            {
                string[] p = yawRaw.Split(',');
                if (p.Length == 2 && float.TryParse(p[0], out float y0) && float.TryParse(p[1], out float y1))
                {
                    yaw0 = y0;
                    yaw1 = y1;
                }
            }

            string focusRaw = CineValue("PC3D_MOTIF_CINE_FOCUS", demoId);
            if (!string.IsNullOrWhiteSpace(focusRaw))
            {
                string[] p = focusRaw.Split(',');
                if (p.Length == 4
                    && float.TryParse(p[0], out float x0) && float.TryParse(p[1], out float z0)
                    && float.TryParse(p[2], out float x1) && float.TryParse(p[3], out float z1))
                {
                    focus0 = new Vector2(x0, z0);
                    focus1 = new Vector2(x1, z1);
                }
            }
        }

        /// <summary>镜头缓动：先按 HOLD 收窄到有效运动区间，再按曲线整形；首尾天然定格。</summary>
        static float CineEase(float t)
        {
            float hold = CineHold;
            float u = Mathf.InverseLerp(hold, 1f - hold, Mathf.Clamp01(t));
            switch (CineEaseMode.Trim().ToLowerInvariant())
            {
                case "linear":
                    return u;
                case "in":
                    return u * u;
                case "out":
                    return 1f - (1f - u) * (1f - u);
                default:
                    return u * u * (3f - 2f * u);
            }
        }

        static bool ShotEnabled(string name)
        {
            string raw = Environment.GetEnvironmentVariable("PC3D_MOTIF_SHOTS");
            if (string.IsNullOrWhiteSpace(raw)
                || string.Equals(raw.Trim(), "both", StringComparison.OrdinalIgnoreCase))
                return true;
            foreach (string part in raw.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string p = part.Trim();
                if (string.Equals(p, "both", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(p, name, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        static void ReadActiveTarget()
        {
            if (s_FullTex == null || s_FullTex.width != RefWidth || s_FullTex.height != RefHeight)
            {
                if (s_FullTex != null)
                    UnityEngine.Object.DestroyImmediate(s_FullTex);
                s_FullTex = new Texture2D(RefWidth, RefHeight, TextureFormat.RGBA32, false);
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
            CloseEncoder(ref s_MotionEncoder);
            CloseEncoder(ref s_OrbitEncoder);
            CloseEncoder(ref s_CineEncoder);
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
