using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using PirateCrew.Battle;
using PirateCrew.Core;
using PirateCrew.Rendering.Pixelart;

namespace PirateCrew.EditorTools
{
    /// <summary>
    /// 战斗截图器（视觉改动**先出图验收**，不让人进游戏逐项看）。
    ///
    /// 【唯一基准】零参数 = 第 1 关 / 2× / 可见 15 米 / 只出 1 张 →
    /// <c>temp/scene-review/canonical/battle.png</c>。开拍前校验场景、关卡、显示倍数、
    /// 画布 960×540 与每艺术像素 1/36；任何一条不符就报错、退出码 1、不出图。
    /// 【基准构图锚】canonical 出图前把焦点设为当前回合行动单位（复现旧「回合开始 pan」构图），
    /// 让世界区域与历史基准图可比——游戏内已不自动 pan，开局停在场地中心。
    ///
    /// 【变体】带名字或任何 KEY=VALUE 即变体：产物落
    /// <c>temp/scene-review/&lt;名字&gt;~&lt;参数名按字典序用~连接&gt;/</c>，
    /// 文件名 <c>battle-hud-N.png</c>，口径戳写变体参数 / z / 裁切区 / 块 2z。
    ///
    /// 【放大 = 裁切放大，不重新渲染】世界画面永远按 2× 渲染；变体用
    /// <c>PC3D_CAPTURE_ZOOM=&lt;z&gt;</c>（连续 1–8）或 <c>PC3D_CAPTURE_VISIBLE=&lt;米&gt;</c>
    /// （z = 15 ÷ 米）在 2× 画面正中央裁一块再放大到 1920×1080（<see cref="PixelartCropZoom"/>）。
    /// 放大图只有世界画面，不叠 HUD；相机、画布尺寸与像素网格行都不变。
    /// <c>PC3D_CAPTURE_RUNTIME_ZOOM=&lt;z&gt;</c>（1–4）走**管线内**同一条裁切放大
    /// （<see cref="PirateCrew.Rendering.Pixelart.PixelartZoom"/> + PostLineSharpUpscale 的
    /// <c>_PixelartZoom</c>），用于校验「管线内缩放 = 出图事后裁切」，同样不叠 HUD、不再做事后裁切。
    /// 配 <c>PC3D_CAPTURE_RUNTIME_ZOOM_REF=1</c> 另存**同一帧**的 z=1 事后裁切参考图
    /// <c>*-postcrop.png</c>（主图仍不裁切），用于排除两次运行的动画相位差。
    ///
    /// 【序列】<c>PC3D_CAPTURE_FRAMES=N</c> 逐帧抓世界层到 960×540 艺术画布；
    /// 配 <c>PC3D_CAPTURE_ZOOM_ANIM=&lt;峰值&gt;</c> 时每帧按 ease-in-out 连续改 z
    /// （前半 1→峰值、后半峰值→1），仍走同一个裁切 Blit，不叠 HUD。
    /// 帧尺寸 960×540（1920×1080 放大结果最近邻缩 2 倍）；GIF 由 capture.sh 合成
    /// （20 fps，超过 15 MB 自动减帧）。
    ///
    /// 【其余参数】<c>PC3D_CAPTURE_LEVEL</c> 换关、<c>PC3D_CAPTURE_HIDE</c> 隐藏对象、
    /// <c>PC3D_CAPTURE_CENTER=1 + CENTER_XZ=x,z + FOCUS_Y</c> 只把焦点平移到画面中央
    /// （不改变可见范围）、<c>PC3D_CAPTURE_FPS</c> 序列采样率。
    ///
    /// 【抓法】世界层：主相机渲到 RenderTexture（1920×1080 固定）。UI 层：**所有根画布**切
    /// ScreenSpaceCamera + 专用 UI 相机渲到自己的透明底 RT → C# 按 alpha 合成；放大图跳过 UI。
    /// 【域重载存活】计数器全放 <see cref="SessionState"/>（跨域重载存活、随编辑器会话消亡），
    /// <c>[InitializeOnLoad]</c> 静态构造检测到 "armed" 就重新挂 Tick。
    /// 【运行方式】菜单 PirateCrew/Debug/战斗截图（编辑器手按）；无头 -executeMethod
    /// <see cref="CaptureHeadless"/>（**必须带图形跑，禁 -nographics**）。
    /// </summary>
    [InitializeOnLoad]
    public static class BattleHudScreenshot
    {
        const string ScenePath = "Assets/Scenes/Game/Battle.unity";
        const int ShotCount = 3;
        const int FirstShotDelayTicks = 90;   // 进场稳定（装配/首回合/相机落位）
        const int ShotIntervalTicks = 90;
        const int ReferenceWidth = PixelScaleContract.ReferenceScreenWidth;
        const int ReferenceHeight = PixelScaleContract.ReferenceScreenHeight;
        const int ReferenceCanvasWidth = PixelScaleContract.ReferenceCanvasWidth;
        const int ReferenceCanvasHeight = PixelScaleContract.ReferenceCanvasHeight;
        const string KeyCountdown = "BattleHudScreenshot.Countdown";
        const string KeyShotsLeft = "BattleHudScreenshot.ShotsLeft";
        const string KeyIndex = "BattleHudScreenshot.Index";
        const string KeyHeadless = "BattleHudScreenshot.Headless";
        const string KeyCanvasPrepared = "BattleHudScreenshot.CanvasPrepared";
        const string KeyCaptureLevel = "BattleHudScreenshot.CaptureLevel";
        const string KeyArmed = "BattleHudScreenshot.Armed";

        static bool CanonicalMode =>
            System.Environment.GetEnvironmentVariable("PC3D_CAPTURE_CANONICAL") == "1";

        static string OutputDir
        {
            get
            {
                string root = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), ".."));
                if (CanonicalMode)
                    return Path.Combine(root, "temp", "scene-review", "canonical");

                string dir = System.Environment.GetEnvironmentVariable("PC3D_CAPTURE_DIR");
                return Path.GetFullPath(Path.Combine(root,
                    string.IsNullOrEmpty(dir) ? Path.Combine("temp", "hud-shots") : dir));
            }
        }

        static bool Armed => SessionState.GetBool(KeyArmed, false);
        static int Countdown
        {
            get => SessionState.GetInt(KeyCountdown, 0);
            set => SessionState.SetInt(KeyCountdown, value);
        }
        static int ShotsLeft
        {
            get => SessionState.GetInt(KeyShotsLeft, 0);
            set => SessionState.SetInt(KeyShotsLeft, value);
        }
        static int ShotIndex
        {
            get => SessionState.GetInt(KeyIndex, 0);
            set => SessionState.SetInt(KeyIndex, value);
        }
        static bool Headless
        {
            get => SessionState.GetBool(KeyHeadless, false);
            set => SessionState.SetBool(KeyHeadless, value);
        }

        /// <summary>拍图目标关卡号（0 = 不覆写，走正常选关链/兜底关）。存 SessionState 跨域重载。</summary>
        static int CaptureLevel
        {
            get => SessionState.GetInt(KeyCaptureLevel, 0);
            set => SessionState.SetInt(KeyCaptureLevel, value);
        }

        /// <summary>模拟稳态门限（秒）：环境变量 PC3D_CAPTURE_MIN_SIM_TIME，0 = 不等。</summary>
        static float MinSimTime =>
            System.Environment.GetEnvironmentVariable("PC3D_CAPTURE_MIN_SIM_TIME") is string tRaw
            && float.TryParse(tRaw, out float t) && t > 0f ? t : 0f;

        static bool _simWaitLogged;
        static bool _failed;
        static bool _canonicalFramed;
        static bool _tagLogged;
        static bool _zoomConflictLogged;

        static BattleHudScreenshot()
        {
            if (Application.isBatchMode && !Armed)
                return;
            if (Armed)
            {
                if (CaptureLevel > 0)
                    global::PirateCrew.ArtReview.ArtReviewCaptureOverride.LevelNumber = CaptureLevel;
                EditorApplication.update += Tick;
            }
        }

        [MenuItem("PirateCrew/Debug/战斗截图（进 Play 抓取）")]
        public static void CaptureFromMenu() => Start(headless: false);

        /// <summary>无头入口：-executeMethod（带图形 batchmode）。</summary>
        public static void CaptureHeadless()
        {
            if (Armed)
                return;
            Start(headless: true);
        }

        static string ScenePathOrOverride =>
            System.Environment.GetEnvironmentVariable("PC3D_CAPTURE_SCENE") is string s && s.Length > 0
                ? s
                : ScenePath;

        static bool EnvSet(string name)
        {
            return !string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable(name));
        }

        static int EnvInt(string name, int fallback)
        {
            return System.Environment.GetEnvironmentVariable(name) is string raw && int.TryParse(raw, out int v)
                ? v
                : fallback;
        }

        static float EnvFloat(string name, float fallback)
        {
            return System.Environment.GetEnvironmentVariable(name) is string raw && float.TryParse(raw, out float v)
                ? v
                : fallback;
        }

        static void Start(bool headless)
        {
            if (EditorApplication.isPlaying)
            {
                Debug.LogError("[BattleHudScreenshot] 编辑器已在 Play 中，先退出再抓。");
                if (headless)
                    EditorApplication.Exit(1);
                return;
            }

            Headless = headless;
            _failed = false;
            _tagLogged = false;
            _zoomConflictLogged = false;
            ApplyEnvMaterialTuning();

            CaptureLevel = System.Environment.GetEnvironmentVariable("PC3D_CAPTURE_LEVEL") is string lvRaw
                && int.TryParse(lvRaw, out int lv) && lv > 0 ? lv : 0;
            if (CanonicalMode && CaptureLevel == 0)
                CaptureLevel = 1;   // 基准图固定第 1 关

            if (CanonicalMode && !ValidateCanonicalStart())
            {
                FailStart("基准模式开拍前校验不通过");
                return;
            }
            if (!CanonicalMode && !ValidateVariantStart())
            {
                FailStart("变体参数校验不通过");
                return;
            }

            ShotsLeft = SeqFrames > 0 ? 1 : (CanonicalMode ? 1 : ShotCount);
            ShotIndex = 0;
            Countdown = FirstShotDelayTicks;
            SessionState.SetBool(KeyArmed, true);
            _framedShot = 0;
            _frameAttempts = 0;
            _canonicalFramed = false;

            // 【口径对齐】batchmode 的隐藏窗口只有几百像素高，不先撑到 1920×1080，
            // 抓出的图会比实机粗（实测块 9×6）。
            Screen.SetResolution(ReferenceWidth, ReferenceHeight, FullScreenMode.Windowed);

            EditorSceneManager.OpenScene(ScenePathOrOverride, OpenSceneMode.Single);
            EditorApplication.isPlaying = true;   // 触发域重载 → 静态构造重挂 Tick
            EditorApplication.update += Tick;
            Debug.Log("[BattleHudScreenshot] 已武装：" + (CanonicalMode ? "基准图" : "变体图")
                + "，进 Play 后抓 " + (CanonicalMode ? 1 : ShotCount) + " 张 → " + OutputDir);
        }

        static void FailStart(string reason)
        {
            Debug.LogError("[BattleHudScreenshot] " + reason + "，未进 Play、未出图。");
            if (Headless)
                EditorApplication.Exit(1);
        }

        /// <summary>
        /// 基准模式开拍前校验：场景 = Battle、关卡 = 1、没有任何变体参数。
        /// 运行期再校验显示倍数与画布（那时 rig 才就绪）。
        /// </summary>
        static bool ValidateCanonicalStart()
        {
            if (!string.IsNullOrEmpty(ScenePathOrOverride) && ScenePathOrOverride != ScenePath)
            {
                Debug.LogError("[BattleHudScreenshot] 基准模式只拍 " + ScenePath + "，当前 "
                    + ScenePathOrOverride + "。");
                return false;
            }
            if (CaptureLevel != 1)
            {
                Debug.LogError("[BattleHudScreenshot] 基准模式只拍第 1 关，当前 PC3D_CAPTURE_LEVEL="
                    + CaptureLevel + "。");
                return false;
            }

            string[] forbidden =
            {
                "PC3D_CAPTURE_VISIBLE", "PC3D_CAPTURE_ORTHO", "PC3D_CAPTURE_CENTER",
                "PC3D_CAPTURE_CENTER_XZ", "PC3D_CAPTURE_FOCUS_Y", "PC3D_CAPTURE_ZOOM",
                "PC3D_CAPTURE_RUNTIME_ZOOM",
                "PC3D_CAPTURE_ZOOM_ANIM", "PC3D_CAPTURE_FRAMES", "PC3D_CAPTURE_FPS",
                "PC3D_CAPTURE_HIDE", "PC3D_CAPTURE_PROBE", "PC3D_CAPTURE_MIN_SIM_TIME",
                "PC3D_PIXEL_SCALE", "PC3D_CAPTURE_SCENE", "PC3D_EDGE_T", "PC3D_EDGE_L", "PC3D_CUTS",
            };
            foreach (string name in forbidden)
            {
                if (EnvSet(name))
                {
                    Debug.LogError("[BattleHudScreenshot] 基准模式不接受变体参数 " + name + "。");
                    return false;
                }
            }
            return true;
        }

        /// <summary>变体开拍前校验：被废除的参数直接拒绝；可见范围不得超过 15 米。</summary>
        static bool ValidateVariantStart()
        {
            if (EnvSet("PC3D_PIXEL_SCALE"))
            {
                Debug.LogError("[BattleHudScreenshot] PC3D_PIXEL_SCALE 已废除：全项目只有 2× 像素画面，"
                    + "放大请用 PC3D_CAPTURE_ZOOM（连续倍数）。");
                return false;
            }
            if (EnvSet("PC3D_CAPTURE_PROBE"))
            {
                Debug.LogError("[BattleHudScreenshot] PC3D_CAPTURE_PROBE 已废除：相机没有改可见范围的路径，"
                    + "特写请用 PC3D_CAPTURE_ZOOM。");
                return false;
            }
            if (EnvSet("PC3D_CAPTURE_VISIBLE")
                && EnvFloat("PC3D_CAPTURE_VISIBLE", 0f) > PixelScaleContract.ReferenceVisibleMeters)
            {
                Debug.LogError("[BattleHudScreenshot] PC3D_CAPTURE_VISIBLE 超过 15 米：2× 基准下一张 1080p 图"
                    + "最多可见 15 米，要拍更大范围请分段拍。");
                return false;
            }
            if (EnvSet("PC3D_CAPTURE_ORTHO") && EnvFloat("PC3D_CAPTURE_ORTHO", 0f) > 7.5f)
            {
                Debug.LogError("[BattleHudScreenshot] PC3D_CAPTURE_ORTHO 超过 7.5：2× 基准下一张 1080p 图"
                    + "最多可见 15 米，要拍更大范围请分段拍。");
                return false;
            }
            if (EnvSet("PC3D_CAPTURE_RUNTIME_ZOOM"))
            {
                float z = EnvFloat("PC3D_CAPTURE_RUNTIME_ZOOM", 0f);
                if (z < PixelScaleContract.CropZoomMin || z > PixelScaleContract.MaxZoom)
                {
                    Debug.LogError("[BattleHudScreenshot] PC3D_CAPTURE_RUNTIME_ZOOM 须在 1–"
                        + PixelScaleContract.MaxZoom + "，当前 " + z + "。");
                    return false;
                }
                if (ZoomRequested)
                {
                    Debug.LogError("[BattleHudScreenshot] PC3D_CAPTURE_RUNTIME_ZOOM 与 ZOOM/VISIBLE/ORTHO 互斥："
                        + "前者是管线内缩放，后者是出图事后裁切。");
                    return false;
                }
            }
            if (EnvSet("PC3D_CAPTURE_ZOOM_ANIM"))
            {
                if (SeqFrames <= 0)
                {
                    Debug.LogError("[BattleHudScreenshot] PC3D_CAPTURE_ZOOM_ANIM 只在序列模式"
                        + "（PC3D_CAPTURE_FRAMES>0）下有效。");
                    return false;
                }
                float peak = EnvFloat("PC3D_CAPTURE_ZOOM_ANIM", 0f);
                if (peak < 1f || peak > PixelScaleContract.CropZoomMax)
                {
                    Debug.LogError("[BattleHudScreenshot] PC3D_CAPTURE_ZOOM_ANIM 峰值须在 1–8，当前 " + peak + "。");
                    return false;
                }
            }
            return true;
        }

        // ---- 出图取景覆写（PC3D_CAPTURE_CENTER / CENTER_XZ / FOCUS_Y）----
        static int _framedShot;
        static int _frameAttempts;

        static bool CaptureCenterFraming =>
            !string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("PC3D_CAPTURE_CENTER"));

        /// <summary>
        /// 基准图的构图锚：把焦点设为当前回合行动单位（第 1 回合 = 指挥官）——
        /// 复现变更前「回合开始 pan 到行动单位」的取景，保证基准图的世界区域与历史基准可比。
        /// **仅出图专用**：运行时相机不再自动 pan，游戏内开局停在场地中心。
        /// </summary>
        static bool TryApplyCanonicalBaselineFraming()
        {
            var driver = Object.FindFirstObjectByType<BattleCameraDriver>();
            var controller = Object.FindFirstObjectByType<BattleController>();
            if (driver == null || controller == null)
                return false;

            PirateBase unit = controller.CurrentTurnCenterUnit;
            if (unit == null)
                return false;

            Vector3 focus = CameraFraming.FocusTargetPoint(unit.transform.position);
            driver.ApplyCaptureFraming(focus, PixelScaleContract.ReferenceVisibleMeters * 0.5f);
            Debug.Log("[BattleHudScreenshot] 基准构图锚：行动单位 " + unit.name
                + " @ (" + focus.x.ToString("F2") + ", " + focus.z.ToString("F2") + ")");
            return true;
        }

        /// <summary>
        /// 焦点平移到本关场地中心（或 CENTER_XZ 指定点），只改画面朝向/平移；
        /// 可见范围仍是 rig 的 15 米，ortho 参数不再影响画面（<see cref="BattleCameraDriver.ApplyCaptureFraming"/>）。
        /// </summary>
        static bool TryApplyArenaCenterFraming()
        {
            var driver = Object.FindFirstObjectByType<global::PirateCrew.Battle.BattleCameraDriver>();
            if (driver == null)
                return false;
            var controller = Object.FindFirstObjectByType<global::PirateCrew.Battle.BattleController>();
            if (controller == null)
                return false;
            var sourceField = typeof(global::PirateCrew.Battle.BattleController).GetField(
                "_source", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            object source = sourceField != null ? sourceField.GetValue(controller) : null;
            if (source == null)
                return false;
            var type = source.GetType();
            var fx = type.GetField("SpanX");
            var fz = type.GetField("SpanZ");
            if (fx == null || fz == null)
                return false;
            float spanX = (float)fx.GetValue(source);
            float spanZ = (float)fz.GetValue(source);
            float focusY = System.Environment.GetEnvironmentVariable("PC3D_CAPTURE_FOCUS_Y") is string fyRaw
                && float.TryParse(fyRaw, out float fy) ? fy : 0f;
            var focus = new Vector3(spanX * 0.5f, focusY, spanZ * 0.5f);
            if (System.Environment.GetEnvironmentVariable("PC3D_CAPTURE_CENTER_XZ") is string xzRaw)
            {
                string[] parts = xzRaw.Split(',');
                if (parts.Length == 2
                    && float.TryParse(parts[0], out float cx)
                    && float.TryParse(parts[1], out float cz))
                    focus = new Vector3(cx, focusY, cz);
            }
            driver.ApplyCaptureFraming(focus, PixelScaleContract.ReferenceVisibleMeters * 0.5f);
            Debug.Log("[BattleHudScreenshot] 出图取景：焦点 (" + focus.x.ToString("F1") + ", "
                + focus.z.ToString("F1") + ") y=" + focusY.ToString("F1")
                + "（只平移，可见范围仍 15 m）");
            return true;
        }

        static void Tick()
        {
            if (!Armed || !EditorApplication.isPlaying)
                return;

            Countdown--;
            if (Countdown > 0)
                return;

            if (MinSimTime > 0f)
            {
                var sim = Object.FindFirstObjectByType<PirateCrew.WaterLab.WaterLabSimulation>();
                if (sim != null && sim.SimTime < MinSimTime)
                {
                    if (!_simWaitLogged)
                    {
                        _simWaitLogged = true;
                        Debug.Log($"[BattleHudScreenshot] 等待模拟稳态：SimTime {sim.SimTime:F1}s / 目标 {MinSimTime:F0}s");
                    }
                    return;
                }
            }

            if (ShotsLeft <= 0)
            {
                if (SeqFrames > 0)
                {
                    if (_seqIndex == 0 && _seqLeft <= 0)
                    {
                        _seqLeft = SeqFrames;
                        _seqNextTime = Time.time + 0.3f;
                    }
                    try
                    {
                        TickSequence();
                    }
                    catch (System.Exception e)
                    {
                        Debug.LogError("[BattleHudScreenshot] 序列帧抓帧失败：" + e);
                        _failed = true;
                        Finish();
                    }
                }
                else
                {
                    Finish();
                }
                return;
            }

            if (!SessionState.GetBool(KeyCanvasPrepared, false))
            {
                PrepareCanvasForCapture();
                DumpCrewScales();
                SessionState.SetBool(KeyCanvasPrepared, true);
                Countdown = 3;
                return;
            }

            if (CanonicalMode && !_tagLogged)
            {
                if (!ValidateCanonicalRuntime())
                {
                    _failed = true;
                    Finish();
                    return;
                }
                LogCanonicalTag();
                _tagLogged = true;
            }
            else if (!CanonicalMode && !_tagLogged)
            {
                LogVariantTag();
                _tagLogged = true;
            }

            // 基准图的**构图锚**：复现变更前「回合开始 pan 到行动单位」的取景，
            // 让世界区域与历史基准图逐像素可比。只作用于出图，不改游戏相机行为。
            if (CanonicalMode && !_canonicalFramed)
            {
                if (TryApplyCanonicalBaselineFraming())
                {
                    _canonicalFramed = true;
                    _frameAttempts = 0;
                    Countdown = 90;
                    return;
                }
                if (++_frameAttempts < 120)
                {
                    Countdown = 1;
                    return;
                }
                Debug.LogWarning("[BattleHudScreenshot] 基准构图锚解析失败（无 Driver/关卡计划），按当前机位抓帧。");
                _canonicalFramed = true;
                _frameAttempts = 0;
            }

            if (CaptureCenterFraming && _framedShot != ShotIndex + 1)
            {
                if (TryApplyArenaCenterFraming())
                {
                    _framedShot = ShotIndex + 1;
                    Countdown = 60;
                    return;
                }
                if (++_frameAttempts < 120)
                {
                    Countdown = 1;
                    return;
                }
                Debug.LogWarning("[BattleHudScreenshot] 场地中心引导失败（无 Driver/关卡源），按现状抓帧。");
                _framedShot = ShotIndex + 1;
                _frameAttempts = 0;
            }

            ShotIndex++;
            try
            {
                CaptureOne(ShotIndex);
            }
            catch (System.Exception e)
            {
                Debug.LogError("[BattleHudScreenshot] 抓帧失败：" + e);
                _failed = true;
                Finish();
                return;
            }

            ShotsLeft--;
            Countdown = ShotIntervalTicks;
        }

        /// <summary>基准模式运行期校验：2×、960×540、1/36 米、可见 15 米。</summary>
        static bool ValidateCanonicalRuntime()
        {
            var rig = Object.FindFirstObjectByType<PixelartCameraRig>();
            if (rig == null)
            {
                Debug.LogError("[BattleHudScreenshot] 基准校验：场景里没有 PixelartCameraRig。");
                return false;
            }
            bool ok = true;
            if (PixelScaleState.Unit != 2)
            {
                Debug.LogError("[BattleHudScreenshot] 基准校验：PixelScaleState.Unit=" + PixelScaleState.Unit
                    + "（应为 2）。");
                ok = false;
            }
            if (rig.RenderWidth != ReferenceCanvasWidth || rig.RenderHeight != ReferenceCanvasHeight)
            {
                Debug.LogError("[BattleHudScreenshot] 基准校验：画布 " + rig.RenderWidth + "×" + rig.RenderHeight
                    + "（应为 960×540）。");
                ok = false;
            }
            if (!Mathf.Approximately(rig.UnitSize, PixelScaleContract.ArtPixelMeters))
            {
                Debug.LogError("[BattleHudScreenshot] 基准校验：每艺术像素 " + rig.UnitSize.ToString("F6")
                    + " m（应为 1/36 = " + PixelScaleContract.ArtPixelMeters.ToString("F6") + "）。");
                ok = false;
            }
            if (!Mathf.Approximately(rig.VisibleMeters, PixelScaleContract.ReferenceVisibleMeters))
            {
                Debug.LogError("[BattleHudScreenshot] 基准校验：可见 " + rig.VisibleMeters.ToString("F2")
                    + " m（应为 15）。");
                ok = false;
            }
            if (!Mathf.Approximately(PixelartZoom.Current, 1f))
            {
                Debug.LogError("[BattleHudScreenshot] 基准校验：运行时缩放 z="
                    + PixelartZoom.Current.ToString("F3") + "（应为 1）。");
                ok = false;
            }
            return ok;
        }

        static void LogCanonicalTag()
        {
            Debug.Log("[出图口径] 基准：第 1 关 / 2× / 画布 960×540 / 可见 15.0 m / 每艺术像素 0.0278 m");
        }

        static void LogVariantTag()
        {
            float z = RuntimeZoomRequested ? RuntimeZoom() : (ZoomAnimPeak > 0f ? ZoomAnimPeak : FixedZoom());
            CropRect crop = PixelScaleContract.CropZoomRect(z, ReferenceWidth, ReferenceHeight);
            Debug.Log("[出图口径] 变体：" + VariantLabel()
                + " / z=" + z.ToString("0.###") + (ZoomAnimPeak > 0f ? "（峰值）" : "")
                + (RuntimeZoomRequested ? "（管线内）" : "")
                + " / 裁切区 " + Mathf.RoundToInt(crop.Width) + "x" + Mathf.RoundToInt(crop.Height)
                + " / 块 2z=" + (2f * z).ToString("0.###")
                + " / 每艺术像素 0.0278 m");
        }

        static string VariantLabel()
        {
            string label = System.Environment.GetEnvironmentVariable("PC3D_CAPTURE_VARIANT_LABEL");
            if (!string.IsNullOrEmpty(label))
                return label;
            return "（未标注）";
        }

        /// <summary>固定放大倍数：ZOOM 优先；否则 VISIBLE（z=15÷米）/ORTHO（z=15÷2·ortho）；默认 1。</summary>
        static float FixedZoom()
        {
            if (EnvSet("PC3D_CAPTURE_ZOOM"))
            {
                if (EnvSet("PC3D_CAPTURE_VISIBLE") && !_zoomConflictLogged)
                {
                    _zoomConflictLogged = true;
                    Debug.LogWarning("[BattleHudScreenshot] ZOOM 与 VISIBLE 同时给出，以 ZOOM 为准。");
                }
                return PixelScaleContract.ClampCropZoom(EnvFloat("PC3D_CAPTURE_ZOOM", 1f));
            }
            if (EnvSet("PC3D_CAPTURE_VISIBLE"))
                return PixelScaleContract.ZoomForVisibleMeters(EnvFloat("PC3D_CAPTURE_VISIBLE", 0f));
            if (EnvSet("PC3D_CAPTURE_ORTHO"))
                return PixelScaleContract.ZoomForVisibleMeters(EnvFloat("PC3D_CAPTURE_ORTHO", 0f) * 2f);
            return 1f;
        }

        static bool ZoomRequested =>
            EnvSet("PC3D_CAPTURE_ZOOM") || EnvSet("PC3D_CAPTURE_VISIBLE") || EnvSet("PC3D_CAPTURE_ORTHO");

        /// <summary>管线内缩放（1–4）：写 <see cref="PixelartZoom"/>，不再做事后裁切。</summary>
        static bool RuntimeZoomRequested => EnvSet("PC3D_CAPTURE_RUNTIME_ZOOM");

        static float RuntimeZoom()
        {
            return PixelScaleContract.ClampZoom(EnvFloat("PC3D_CAPTURE_RUNTIME_ZOOM", 1f));
        }

        // ---- 序列帧 ----
        // PC3D_CAPTURE_FRAMES        帧数（> 0 开启；静帧只留第一张，抓完转序列帧）
        // PC3D_CAPTURE_FPS           采样率（默认 12；缩放动画默认 20）
        // PC3D_CAPTURE_ZOOM_ANIM     峰值倍数（只在序列模式有效；前半升、后半降，ease-in-out）
        static int SeqFrames => EnvInt("PC3D_CAPTURE_FRAMES", 0);
        static float ZoomAnimPeak => EnvFloat("PC3D_CAPTURE_ZOOM_ANIM", 0f);
        static float SeqFps
        {
            get
            {
                float fallback = ZoomAnimPeak > 0f ? 20f : 12f;
                return Mathf.Max(1f, EnvFloat("PC3D_CAPTURE_FPS", fallback));
            }
        }

        static int _seqLeft;
        static int _seqIndex;
        static float _seqNextTime;
        static Texture2D _seqTex;
        static Texture2D _seqTexZoom;
        static RenderTexture _rtSeq;
        static RenderTexture _rtZoomSeq;
        static readonly System.Text.StringBuilder _seqLog = new System.Text.StringBuilder();

        /// <summary>第 index 帧的放大倍数：无动画 = 固定 z；有动画 = 1→峰值→1 的 ease-in-out。</summary>
        static float SequenceZoom(int index)
        {
            float peak = ZoomAnimPeak;
            if (peak <= 1f || SeqFrames <= 1)
                return FixedZoom();
            float t = index / (float)(SeqFrames - 1);
            // 偶数帧时正中落在两帧之间：把中心半帧内都钉到峰值，保证真的到过 z=peak
            // （也让 2z 在该帧是整数，得到 crisp 的等大像素块）。
            float halfStep = 0.5f / (SeqFrames - 1);
            float phase = t < 0.5f ? t * 2f : (1f - t) * 2f;
            if (Mathf.Abs(t - 0.5f) <= halfStep + 1e-5f)
                phase = 1f;
            float ease = phase * phase * (3f - 2f * phase);   // smoothstep
            return 1f + (peak - 1f) * ease;
        }

        static void TickSequence()
        {
            if (_seqLeft <= 0)
            {
                Finish();
                return;
            }
            if (Time.time < _seqNextTime)
                return;

            Camera cam = _worldCam != null ? _worldCam : Camera.main;
            if (cam == null || cam.targetTexture == null)
                throw new System.InvalidOperationException("序列帧：相机/RT 未就绪（PrepareCanvas 未跑？）");

            Canvas.ForceUpdateCanvases();
            cam.Render();                       // 只抓世界层（2× 画面）

            float z = SequenceZoom(_seqIndex);
            if (z > 1.0001f || ZoomAnimPeak > 0f || ZoomRequested)
            {
                // 放大动画：先得到 1920×1080 的裁切放大图（与静帧同一个 Blit），
                // 再按最近邻取每 2×2 的左上像素缩到 960×540。
                if (_rtZoomSeq == null)
                    _rtZoomSeq = new RenderTexture(ReferenceWidth, ReferenceHeight, 0,
                        RenderTextureFormat.ARGB32);
                PixelartCropZoom.Blit(_rt, _rtZoomSeq, z);

                RenderTexture.active = _rtZoomSeq;
                if (_seqTexZoom == null)
                    _seqTexZoom = new Texture2D(ReferenceWidth, ReferenceHeight, TextureFormat.RGB24, false);
                _seqTexZoom.ReadPixels(new Rect(0, 0, ReferenceWidth, ReferenceHeight), 0, 0);
                _seqTexZoom.Apply();
                RenderTexture.active = null;

                if (_seqTex == null)
                    _seqTex = new Texture2D(ReferenceCanvasWidth, ReferenceCanvasHeight, TextureFormat.RGB24, false);
                Color32[] src = _seqTexZoom.GetPixels32();
                var dst = new Color32[ReferenceCanvasWidth * ReferenceCanvasHeight];
                for (int y = 0; y < ReferenceCanvasHeight; y++)
                {
                    int srcRow = y * 2 * ReferenceWidth;
                    int dstRow = y * ReferenceCanvasWidth;
                    for (int x = 0; x < ReferenceCanvasWidth; x++)
                        dst[dstRow + x] = src[srcRow + x * 2];
                }
                _seqTex.SetPixels32(dst);
                _seqTex.Apply();
                File.WriteAllBytes(Path.Combine(OutputDir, "frame_" + _seqIndex.ToString("D4") + ".png"),
                    _seqTex.EncodeToPNG());
                // 动画按帧号排 20 fps（每帧本身耗时 0.3 s，用真实时间戳会把 GIF 拉成 12 s）。
                _seqLog.Append(_seqIndex).Append(' ')
                    .Append((_seqIndex / SeqFps).ToString("F4")).Append((char)10);
                _seqIndex++;
                _seqLeft--;
                _seqNextTime = Mathf.Max(_seqNextTime + 1f / SeqFps, Time.time);
                if (_seqLeft == 0)
                {
                    File.WriteAllText(Path.Combine(OutputDir, "frames.txt"), _seqLog.ToString());
                    Debug.Log("[BattleHudScreenshot] 序列帧完成：" + _seqIndex + " 帧，最后时刻 "
                        + Time.time.ToString("F2") + " s → " + OutputDir);
                }
                return;
            }
            else
            {
                // 普通序列：先在 GPU 上缩到艺术画布尺寸再读回（块内像素同色，无损）。
                var seqRig = global::PirateCrew.Rendering.RenderGlobals.ActiveRig;
                int k = seqRig != null ? Mathf.Max(1, seqRig.pixelScale) : 2;
                if (_rtSeq == null)
                    _rtSeq = new RenderTexture(Mathf.Max(2, _rt.width / k), Mathf.Max(2, _rt.height / k), 0,
                        RenderTextureFormat.ARGB32);
                Graphics.Blit(_rt, _rtSeq);
            }

            RenderTexture.active = _rtSeq;
            if (_seqTex == null)
                _seqTex = new Texture2D(_rtSeq.width, _rtSeq.height, TextureFormat.RGB24, false);
            _seqTex.ReadPixels(new Rect(0, 0, _rtSeq.width, _rtSeq.height), 0, 0);
            _seqTex.Apply();
            RenderTexture.active = null;
            File.WriteAllBytes(Path.Combine(OutputDir, "frame_" + _seqIndex.ToString("D4") + ".png"),
                _seqTex.EncodeToPNG());

            _seqLog.Append(_seqIndex).Append(' ').Append(Time.time.ToString("F4")).Append('\n');
            _seqIndex++;
            _seqLeft--;
            _seqNextTime = Mathf.Max(_seqNextTime + 1f / SeqFps, Time.time);
            if (_seqLeft == 0)
            {
                File.WriteAllText(Path.Combine(OutputDir, "frames.txt"), _seqLog.ToString());
                Debug.Log("[BattleHudScreenshot] 序列帧完成：" + _seqIndex + " 帧，最后时刻 "
                    + Time.time.ToString("F2") + " s → " + OutputDir);
            }
        }

        static void DumpCrewScales()
        {
            foreach (PirateCrew.Battle.PirateBase p in Object.FindObjectsByType<PirateCrew.Battle.PirateBase>(
                FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                Transform visual = p.transform.Find("Visual");
                Debug.Log("[BattleHudScreenshot] 单位 " + p.name
                    + " root.lossyScale=" + p.transform.lossyScale.ToString("F3")
                    + " visual.localScale=" + (visual != null ? visual.localScale.ToString("F3") : "<无 Visual>")
                    + " visual.lossyScale=" + (visual != null ? visual.lossyScale.ToString("F3") : "-")
                    + " crewType=" + p.CrewType);
            }
        }

        static RenderTexture _rt;
        static RenderTexture _rtUi;
        static RenderTexture _rtZoom;
        static Camera _uiCam;
        static GameObject _uiCamGo;
        static readonly List<Canvas> _switchedCanvases = new List<Canvas>();
        static Camera _worldCam;

        static void PrepareCanvasForCapture()
        {
            var activeRig = global::PirateCrew.Rendering.RenderGlobals.ActiveRig;
            Camera cam = activeRig != null ? activeRig.GetComponent<Camera>() : Camera.main;
            if (cam == null)
                cam = Object.FindObjectOfType<Camera>();
            if (cam == null)
                return;
            _worldCam = cam;

            if (System.Environment.GetEnvironmentVariable("PC3D_CAPTURE_HIDE") is string hide
                && hide.Length > 0)
            {
                foreach (string raw in hide.Split(','))
                {
                    var target = GameObject.Find(raw.Trim());
                    if (target != null)
                    {
                        target.SetActive(false);
                        Debug.Log("[BattleHudScreenshot] 诊断隐藏 " + raw.Trim());
                    }
                }
            }

            if (RuntimeZoomRequested)
            {
                PixelartZoom.SetImmediate(RuntimeZoom());
                Debug.Log("[BattleHudScreenshot] 管线内缩放 z=" + RuntimeZoom().ToString("0.###")
                    + "（PixelartZoom 已直接落值；不做事后裁切）");
            }

            var camData = cam.GetUniversalAdditionalCameraData();
            Debug.Log("[BattleHudScreenshot] 世界相机 = " + cam.name + " enabled=" + cam.enabled
                + " mask=" + cam.cullingMask + " clear=" + cam.clearFlags
                + " pos=" + cam.transform.position.ToString("F2")
                + " rot=" + cam.transform.eulerAngles.ToString("F1")
                + " ortho=" + cam.orthographicSize.ToString("F2")
                + " renderer=" + (camData != null && camData.scriptableRenderer != null
                    ? camData.scriptableRenderer.GetType().Name : "?"));

            if (UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline
                is UniversalRenderPipelineAsset urp)
            {
                var so = new SerializedObject(urp);
                var list = so.FindProperty("m_RendererDataList");
                if (list != null)
                    for (int i = 0; i < list.arraySize; i++)
                    {
                        var r = list.GetArrayElementAtIndex(i).objectReferenceValue;
                        Debug.Log("[BattleHudScreenshot] 活动管线渲染器[" + i + "] = "
                            + (r != null ? r.name : "<null>"));
                    }
            }

            // 【顺序敏感】先把主相机渲到固定 RT——ScreenSpaceCamera 画布按相机当时的像素目标
            // 定尺寸，反过来切会按错误尺寸布局。
            if (_rt == null)
                _rt = new RenderTexture(ReferenceWidth, ReferenceHeight, 24);
            cam.targetTexture = _rt;

            if (_rtUi == null)
                _rtUi = new RenderTexture(ReferenceWidth, ReferenceHeight, 24, RenderTextureFormat.ARGB32);
            _uiCamGo = new GameObject("ShotUICam");
            _uiCam = _uiCamGo.AddComponent<Camera>();
            _uiCam.orthographic = true;
            _uiCam.orthographicSize = 540f;
            _uiCam.nearClipPlane = -10f;
            _uiCam.farClipPlane = 10f;
            _uiCam.cullingMask = 1 << 5;
            _uiCam.clearFlags = CameraClearFlags.SolidColor;
            _uiCam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            _uiCam.targetTexture = _rtUi;

            int uiLayer = LayerMask.NameToLayer("UI");
            if (uiLayer < 0)
                uiLayer = 5;
            _switchedCanvases.Clear();
            foreach (Canvas rc in Object.FindObjectsByType<Canvas>(
                FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (!rc.isRootCanvas)
                    continue;
                foreach (Transform child in rc.gameObject.GetComponentsInChildren<Transform>(true))
                    child.gameObject.layer = uiLayer;
                rc.worldCamera = _uiCam;
                rc.planeDistance = 1f;
                rc.renderMode = RenderMode.ScreenSpaceCamera;
                rc.pixelPerfect = true;
                _switchedCanvases.Add(rc);
            }
            Canvas.ForceUpdateCanvases();
        }

        static void RestoreCanvas()
        {
            Camera cam = Camera.main;
            if (cam != null)
                cam.targetTexture = null;
            if (_worldCam != null && _worldCam != cam)
                _worldCam.targetTexture = null;
            _worldCam = null;
            if (_uiCam != null)
                _uiCam.targetTexture = null;
            if (_uiCamGo != null)
                Object.DestroyImmediate(_uiCamGo);
            _uiCam = null;
            _uiCamGo = null;
            if (_rt != null)
            {
                _rt.Release();
                _rt = null;
            }
            if (_rtUi != null)
            {
                _rtUi.Release();
                _rtUi = null;
            }
            if (_rtZoom != null)
            {
                _rtZoom.Release();
                _rtZoom = null;
            }
            foreach (Canvas canvas in _switchedCanvases)
            {
                if (canvas == null)
                    continue;
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.worldCamera = null;
            }
            _switchedCanvases.Clear();
            Canvas.ForceUpdateCanvases();
        }

        static void Finish()
        {
            foreach (var (mat, prop, value) in _EnvTuningBackup)
                mat.SetFloat(prop, value);
            _EnvTuningBackup.Clear();
            SessionState.SetBool(KeyArmed, false);
            SessionState.SetBool(KeyCanvasPrepared, false);
            EditorApplication.update -= Tick;
            if (_seqTex != null)
            {
                Object.DestroyImmediate(_seqTex);
                _seqTex = null;
            }
            if (_seqTexZoom != null)
            {
                Object.DestroyImmediate(_seqTexZoom);
                _seqTexZoom = null;
            }
            if (_rtSeq != null)
            {
                _rtSeq.Release();
                _rtSeq = null;
            }
            if (_rtZoomSeq != null)
            {
                _rtZoomSeq.Release();
                _rtZoomSeq = null;
            }
            _seqLeft = 0;
            _seqIndex = 0;
            _seqLog.Clear();
            RestoreCanvas();
            EditorApplication.isPlaying = false;
            Debug.Log("[BattleHudScreenshot] " + (_failed ? "失败" : "完成") + "，输出目录 " + OutputDir);
            if (Headless)
                EditorApplication.Exit(_failed ? 1 : 0);
        }

        // 环境变量材质调参（参数扫描出图用，只改内存值不落盘）：
        // PC3D_EDGE_T = 法线边阈值；PC3D_EDGE_L = 法线边档位（负 = 压暗档数）；PC3D_CUTS = 色带档数。
        static readonly List<(Material mat, string prop, float value)> _EnvTuningBackup
            = new List<(Material, string, float)>();

        static void ApplyEnvMaterialTuning()
        {
            string tRaw = System.Environment.GetEnvironmentVariable("PC3D_EDGE_T");
            string lRaw = System.Environment.GetEnvironmentVariable("PC3D_EDGE_L");
            string cRaw = System.Environment.GetEnvironmentVariable("PC3D_CUTS");
            if (tRaw == null && lRaw == null && cRaw == null)
                return;

            foreach (string path in new[]
            {
                "Assets/Art/Materials/Lowpoly/Lowpoly_CloudWarmWhite.mat",
                "Assets/Art/Materials/Lowpoly/Lowpoly_CloudPaleGold.mat",
            })
            {
                Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (m == null)
                    continue;
                if (tRaw != null && float.TryParse(tRaw, out float tv))
                {
                    _EnvTuningBackup.Add((m, "_NormalEdgeThreshold", m.GetFloat("_NormalEdgeThreshold")));
                    m.SetFloat("_NormalEdgeThreshold", tv);
                }
                if (lRaw != null && float.TryParse(lRaw, out float lv))
                {
                    _EnvTuningBackup.Add((m, "_NormalEdgeLevel", m.GetFloat("_NormalEdgeLevel")));
                    m.SetFloat("_NormalEdgeLevel", lv);
                }
                if (cRaw != null && float.TryParse(cRaw, out float cv))
                {
                    _EnvTuningBackup.Add((m, "_MainLightLevel", m.GetFloat("_MainLightLevel")));
                    m.SetFloat("_MainLightLevel", cv);
                }
            }
            Debug.Log("[BattleHudScreenshot] 材质调参 EDGE_T=" + tRaw + " EDGE_L=" + lRaw + " CUTS=" + cRaw);
        }

        static Texture2D ReadWorld(float zoom)
        {
            if (!ZoomRequested && zoom <= 1.0001f && ZoomAnimPeak <= 0f)
            {
                RenderTexture.active = _rt;
                var full = new Texture2D(ReferenceWidth, ReferenceHeight, TextureFormat.RGB24, false);
                full.ReadPixels(new Rect(0, 0, ReferenceWidth, ReferenceHeight), 0, 0);
                full.Apply();
                RenderTexture.active = null;
                return full;
            }

            if (_rtZoom == null)
                _rtZoom = new RenderTexture(ReferenceWidth, ReferenceHeight, 0, RenderTextureFormat.ARGB32);
            PixelartCropZoom.Blit(_rt, _rtZoom, zoom);

            RenderTexture.active = _rtZoom;
            var zoomed = new Texture2D(ReferenceWidth, ReferenceHeight, TextureFormat.RGB24, false);
            zoomed.ReadPixels(new Rect(0, 0, ReferenceWidth, ReferenceHeight), 0, 0);
            zoomed.Apply();
            RenderTexture.active = null;
            return zoomed;
        }

        static void CaptureOne(int index)
        {
            Camera cam = _worldCam != null ? _worldCam : Camera.main;
            if (cam == null)
                cam = Object.FindObjectOfType<Camera>();
            if (cam == null || cam.targetTexture == null)
                throw new System.InvalidOperationException("相机/RT 未就绪（PrepareCanvas 未跑？）");

            Canvas.ForceUpdateCanvases();

            // 【诊断】同帧参考：先用 z = 1 渲染并做事后裁切（时间不前进，动画与下一张一致），
            // 再切回管线内 z 渲染。仅 PC3D_CAPTURE_RUNTIME_ZOOM_REF=1 时产出 *-postcrop.png。
            if (RuntimeZoomRequested
                && System.Environment.GetEnvironmentVariable("PC3D_CAPTURE_RUNTIME_ZOOM_REF") == "1")
            {
                float refZoom = RuntimeZoom();
                PixelartZoom.SetImmediate(1f);
                Shader.SetGlobalFloat(global::PirateCrew.Rendering.RenderGlobals.PixelartZoomId, 1f);
                cam.Render();

                if (_rtZoom == null)
                    _rtZoom = new RenderTexture(ReferenceWidth, ReferenceHeight, 0, RenderTextureFormat.ARGB32);
                PixelartCropZoom.Blit(_rt, _rtZoom, refZoom);

                RenderTexture.active = _rtZoom;
                var refTex = new Texture2D(ReferenceWidth, ReferenceHeight, TextureFormat.RGB24, false);
                refTex.ReadPixels(new Rect(0, 0, ReferenceWidth, ReferenceHeight), 0, 0);
                refTex.Apply();
                RenderTexture.active = null;

                Directory.CreateDirectory(OutputDir);
                File.WriteAllBytes(Path.Combine(OutputDir,
                    "battle-hud-" + index + "-postcrop.png"), refTex.EncodeToPNG());
                Object.DestroyImmediate(refTex);

                PixelartZoom.SetImmediate(refZoom);
                Shader.SetGlobalFloat(global::PirateCrew.Rendering.RenderGlobals.PixelartZoomId, refZoom);
            }

            cam.Render();                       // 世界层 → _rt（像素化 rig 链，含栈内叠加相机）

            // 管线内缩放已经由 shader 完成；这里按 z = 1 读原图（不叠 HUD、不再次裁切）。
            float z = RuntimeZoomRequested ? 1f : FixedZoom();
            bool zoomOnly = ZoomRequested || RuntimeZoomRequested;
            Texture2D world = ReadWorld(z);

            var merged = world.GetPixels32();
            if (!zoomOnly)
            {
                _uiCam.Render();                // UI 层 → _rtUi（透明底）
                RenderTexture.active = _rtUi;
                var ui = new Texture2D(ReferenceWidth, ReferenceHeight, TextureFormat.RGBA32, false);
                ui.ReadPixels(new Rect(0, 0, ReferenceWidth, ReferenceHeight), 0, 0);
                ui.Apply();
                RenderTexture.active = null;

                Color32[] fg = ui.GetPixels32();
                int nonzero = 0;
                int maxA = 0;
                foreach (Color32 px in fg)
                {
                    if (px.a > maxA)
                        maxA = px.a;
                    if (px.a != 0)
                        nonzero++;
                }
                Debug.Log("[BattleHudScreenshot] UI RT 统计：非零 alpha 像素 " + nonzero
                    + "/" + fg.Length + "  maxA=" + maxA);

                for (int i = 0; i < fg.Length; i++)
                {
                    byte a = fg[i].a;
                    if (a == 255)
                        merged[i] = fg[i];
                    else if (a != 0)
                        merged[i] = new Color32(
                            (byte)((fg[i].r * a + merged[i].r * (255 - a)) / 255),
                            (byte)((fg[i].g * a + merged[i].g * (255 - a)) / 255),
                            (byte)((fg[i].b * a + merged[i].b * (255 - a)) / 255),
                            255);
                }
                Object.DestroyImmediate(ui);
            }

            var final = new Texture2D(ReferenceWidth, ReferenceHeight, TextureFormat.RGB24, false);
            final.SetPixels32(merged);
            final.Apply();

            Directory.CreateDirectory(OutputDir);
            string path = Path.Combine(OutputDir,
                CanonicalMode ? "battle.png" : "battle-hud-" + index + ".png");
            File.WriteAllBytes(path, final.EncodeToPNG());
            Object.DestroyImmediate(world);
            Object.DestroyImmediate(final);
            Debug.Log("[BattleHudScreenshot] 已写入 " + path
                + "（ortho " + cam.orthographicSize.ToString("F2")
                + "，可见高 " + (cam.orthographicSize * 2f).ToString("F1") + " m"
                + (zoomOnly ? "，裁切放大 z=" + z.ToString("0.###") : "") + "）");
        }
    }
}
