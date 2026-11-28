// WaterLabSetup 的出图时序钩子分片（独立类 WaterLabL3CaptureHooks）。
// 入口与契约见 WaterLabSetup.cs。
// 成员为原文件逐字搬运，逻辑未改。

using System.IO;
using UnityEditor;
using UnityEngine;
using PirateCrew.Rendering;
using UnityEngine.Rendering.Universal;

namespace PirateCrew.EditorTools
{
    /// <summary>
    /// L3 出图时序钩子（L3 工具轮加法；由 <see cref="WaterLabSetup.BuildSceneAndCapture"/>
    /// 武装，SessionState 跨域重载存活，模式同 BattleHudScreenshot——本文件域只加不改，
    /// 截图器是共享枢纽）。职责两项：
    ///
    /// ①<b>分辨率钩子</b>（env <c>PC3D_WATERLAB_CAPTURE_W/H</c> 设置时）：截图器的
    /// 世界/UI RT 是写死的 1920×1080（PrepareCanvasForCapture），本钩子在检出
    /// cam.targetTexture 后、第一枪抓帧前把它换成目标分辨率——反射换
    /// BattleHudScreenshot 的私有静态 _rt/_rtUi/_uiCam（外侧换件，不动其逻辑）；
    /// L3 rt0 口径要求相机原生渲 2560×1440（原作 rt0 同分辨率）。
    ///
    /// ②<b>rt0 dump 武装</b>：检出 battle-hud-1.png 落盘后调
    /// <see cref="WaterLabColorDump.RequestArm"/>——下个相机渲染即抓取（一次性）。
    /// 配合冻结配方（PC3D_WATERLAB_FIXED_SIM_TIME=49.208416，模拟到达即停），
    /// 冻结后每帧逐位同内容，rt0 抓取帧与 battle-hud-1 内容恒等（相位对齐由此
    /// 保证，不依赖订阅顺序/帧距）。
    ///
    /// ③<b>收口响哨</b>：退出 Play 时若 dump 未完成/未失败即 LogError（不阻塞退出
    /// ——靠时序与 10s 超时兜底保证先落盘后退出；响哨供协调者在日志里核查）。
    /// </summary>
    [InitializeOnLoad]
    public static class WaterLabL3CaptureHooks
    {
        const string KeyArmed = "WaterLabL3CaptureHooks.Armed";
        const string FirstShotName = "battle-hud-1.png";

        static bool Armed => SessionState.GetBool(KeyArmed, false);
        static bool _shotSeen;      // 已检出第一枪 PNG 落盘
        static bool _armSent;       // 已 RequestArm
        static bool _postLogged;    // 收口状态已汇报
        static bool _screenDone;    // Screen.SetResolution 已施加

        public static void Arm()
        {
            SessionState.SetBool(KeyArmed, true);
            _shotSeen = _armSent = _postLogged = _screenDone = _armWarned = false;
            _armWaitTicks = 0;
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
            EditorApplication.playModeStateChanged -= OnPlayMode;
            EditorApplication.playModeStateChanged += OnPlayMode;
            int w = EnvInt("PC3D_WATERLAB_CAPTURE_W");
            int h = EnvInt("PC3D_WATERLAB_CAPTURE_H");
            Debug.Log($"[WaterLabL3] 钩子已武装：RT0_DUMP={WaterLabColorDump.EnabledByEnv}" +
                $" PAN={System.Environment.GetEnvironmentVariable("PC3D_WATERLAB_PAN") ?? "<默认6>"}" +
                $" CAPTURE={w}x{h}{(w > 0 ? "" : "（未设=沿用 1920×1080）")}" +
                $" 输出={WaterLabColorDump.ResolveOutputDir()}");
        }

        static WaterLabL3CaptureHooks()
        {
            if (Armed)
            {
                // 域重载（进 Play 必触发）后重新挂上——Arm 置位的 SessionState 是凭据
                EditorApplication.update += Tick;
                EditorApplication.playModeStateChanged += OnPlayMode;
            }
        }

        static void OnPlayMode(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingPlayMode)
                ReportPostFlight();
            else if (state == PlayModeStateChange.EnteredEditMode)
                Unhook();
        }

        static void Tick()
        {
            if (!Armed)
            {
                Unhook();
                return;
            }
            if (!EditorApplication.isPlaying)
                return;

            var cam = Camera.main;

            // ① 分辨率钩子：检出 targetTexture（canvas prepared）后换件，早于第一枪
            int w = EnvInt("PC3D_WATERLAB_CAPTURE_W");
            int h = EnvInt("PC3D_WATERLAB_CAPTURE_H");
            if (w > 0 && h > 0 && cam != null && cam.targetTexture != null)
                EnsureCaptureResolution(cam, w, h);

            // ② rt0 武装：第一枪 PNG 落盘 → 下个相机渲染抓取（冻结配方下与第一枪同内容）
            if (!_armSent && !_shotSeen)
            {
                string shot = Path.Combine(WaterLabColorDump.ResolveOutputDir(), FirstShotName);
                if (File.Exists(shot))
                {
                    _shotSeen = true;
                    var sim = Object.FindFirstObjectByType<PirateCrew.WaterLab.WaterLabSimulation>();
                    WaterLabColorDump.CaptureSimTime = sim != null ? sim.SimTime : -1f;
                    WaterLabColorDump.RequestArm();
                    _armSent = true;
                    Debug.Log($"[WaterLabL3] 已武装 rt0 抓取（第一枪落盘：{shot}，simTime=" +
                        $"{WaterLabColorDump.CaptureSimTime:F4}s）");
                }
            }

            // 武装后长时间（1200 tick ≈ 20s@60fps）仍无抓取 = Feature 没收到渲染
            //（env 没生效/没装 renderer），响哨一次。
            if (_armSent && !WaterLabColorDump.Fired && !_armWarned && ++_armWaitTicks > 1200)
            {
                _armWarned = true;
                Debug.LogError("[WaterLabL3] rt0 抓取 1200 tick 未发起（检查 PC3D_WATERLAB_RT0_DUMP=1 " +
                    "与 PC_Balanced_Renderer 上的 WaterLabColorDump 子资产）");
            }
        }

        static int _armWaitTicks;
        static bool _armWarned;

        /// <summary>把截图器写死的 1920×1080 世界/UI RT 换成目标分辨率（反射换件）。</summary>
        static void EnsureCaptureResolution(Camera cam, int w, int h)
        {
            var current = cam.targetTexture;
            if (current == null || (current.width == w && current.height == h))
                return;
            if (!_screenDone)
            {
                Screen.SetResolution(w, h, FullScreenMode.Windowed); // 后备缓冲同步（截图器 Start 的 1920 写死在此覆写）
                _screenDone = true;
            }

            var type = typeof(BattleHudScreenshot);
            const System.Reflection.BindingFlags Flags =
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;
            var rtField = type.GetField("_rt", Flags);
            var rtUiField = type.GetField("_rtUi", Flags);
            var uiCamField = type.GetField("_uiCam", Flags);
            if (rtField == null || rtUiField == null)
            {
                Debug.LogError("[WaterLabL3] 反射取 BattleHudScreenshot._rt/_rtUi 失败（截图器结构变了？" +
                    "分辨率钩子失效，出图将保持 1920×1080）");
                return;
            }

            var oldWorld = rtField.GetValue(null) as RenderTexture;
            var oldUi = rtField.GetValue(null) as RenderTexture;
            // 世界 RT 必须是线性 HDR：URP 14 对带 targetTexture 的相机，色彩中间缓冲格式
            // 直接继承目标（rt0e 诊断 isHdr=True 但 descFmt=ARGB32 sRGB 的根因）。
            // 代价：ReadPixels→RGB24 出的是线性值（PNG 偏暗）——sim 冻结下三枪同内容，
            // swapchain 口径比较前离线补 sRGB 编码即可；rt0 转储点在后处理前不受影响。
            var newWorld = new RenderTexture(w, h, 24, RenderTextureFormat.ARGBHalf,
                RenderTextureReadWrite.Linear) { name = "WaterLabL3WorldRT" };
            var newUi = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { name = "WaterLabL3UiRT" };
            rtField.SetValue(null, newWorld);
            rtUiField.SetValue(null, newUi);
            cam.targetTexture = newWorld;
            // rt0 差分前提：世界相机必须走 HDR 中间缓冲（isHdrEnabled）——URP 的 HDR
            // 开关在引擎相机 allowHDR（additional data 无此属性）；后处理位在 additional data。
            // _rt 本体保持 ARGB32 sRGB 供 PNG 出口
            cam.allowHDR = true;
            cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            if (uiCamField?.GetValue(null) is Camera uiCam)
                uiCam.targetTexture = newUi;
            if (oldWorld != null) oldWorld.Release();
            if (oldUi != null) oldUi.Release();
            Debug.Log($"[WaterLabL3] capture 分辨率已换件：{oldWorld?.width}x{oldWorld?.height} → {w}x{h}" +
                "（世界 RT/UI RT/相机 target 已同步）");
        }

        static void ReportPostFlight()
        {
            if (_postLogged || !WaterLabColorDump.ArmRequested && !_armSent)
                return;
            _postLogged = true;
            // L3 探针（L3-sand 分解裁决项）：GI 链与太阳方向全局的运行时实况一行打全
            var dMin = Shader.GetGlobalVector(Shader.PropertyToID("g_GiDomainMin"));
            var dSize = Shader.GetGlobalVector(Shader.PropertyToID("g_GiDomainSize"));
            var sunDir = Shader.GetGlobalVector(Shader.PropertyToID("_WaterLabSunDir"));
            Debug.Log($"[WaterLabL3] 探针：GI RenderCalls={PirateCrew.WaterLab.ReplicaGiSystem.RenderCalls} " +
                $"Ready={PirateCrew.WaterLab.ReplicaGiSystem.Ready} " +
                $"g_GiDomainMin={dMin} g_GiDomainSize={dSize} _WaterLabSunDir={sunDir}");
            if (WaterLabColorDump.Completed)
                Debug.Log($"[WaterLabL3] 收口：rt0 dump 已完成（simTime={WaterLabColorDump.CaptureSimTime:F4}s）");
            else if (WaterLabColorDump.Failed)
                Debug.LogError($"[WaterLabL3] 收口：rt0 dump 失败——{WaterLabColorDump.LastError}");
            else
                Debug.LogError("[WaterLabL3] 收口：退出 Play 时 rt0 dump 未完成（武装后从未渲染或落盘中断）" +
                    "——检查 env 三件套与 WaterLabColorDump 子资产；本次出图缺 ours-rt0-prepost.raw");
        }

        static void Unhook()
        {
            EditorApplication.update -= Tick;
            EditorApplication.playModeStateChanged -= OnPlayMode;
            if (Armed)
                SessionState.SetBool(KeyArmed, false);
            _shotSeen = _armSent = _postLogged = _screenDone = _armWarned = false;
            _armWaitTicks = 0;
        }

        static int EnvInt(string name)
        {
            return System.Environment.GetEnvironmentVariable(name) is string raw
                && int.TryParse(raw, out int v) && v > 0 ? v : 0;
        }
    }
}
