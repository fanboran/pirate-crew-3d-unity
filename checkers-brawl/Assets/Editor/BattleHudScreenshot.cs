using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Media;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using CheckersBrawl.Battle;
using CheckersBrawl.Core;
using CheckersBrawl.Rendering.Pixelart;

namespace CheckersBrawl.EditorTools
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
    /// 【放大 = 管线内缩放，与游戏同一套】世界画面永远按 2× 渲染；变体用
    /// <c>PC3D_CAPTURE_ZOOM=&lt;z&gt;</c>（连续 1–4）或 <c>PC3D_CAPTURE_VISIBLE=&lt;米&gt;</c>
    /// （z = 15 ÷ 米）把 <see cref="CheckersBrawl.Rendering.Pixelart.PixelartZoom"/> 的目标与现实值
    /// 都设为 z，由 PostLineSharpUpscale 的 <c>_PixelartZoom</c> 在管线内采样 2× 画面正中央
    /// 的 1/z 子矩形——和滚轮缩放是同一条路径，不再在出图后另做裁切 Blit。
    /// 放大图只有世界画面，不叠 HUD；相机、画布尺寸与像素网格行都不变。
    ///
    /// 【序列】<c>PC3D_CAPTURE_FRAMES=N</c> 逐帧抓世界层到 960×540 艺术画布；
    /// 配 <c>PC3D_CAPTURE_ZOOM_ANIM=&lt;峰值&gt;</c> 时每帧按 ease-in-out 连续改 z
    /// （前半 1→峰值、后半峰值→1），每帧渲染前写同一套管线内缩放，不叠 HUD。
    /// 帧尺寸 960×540（1920×1080 放大结果最近邻缩 2 倍）；GIF 由 capture.sh 合成
    /// （20 fps，超过 15 MB 自动减帧）。
    ///
    /// 【旋转】<c>PC3D_CAPTURE_ORBIT=1</c>（只在序列模式有效，自动把焦点取到场地中心）：绕场地中心
    /// 转一圈，每帧 yaw = i×360/N（首尾不重复，循环无顿帧），用来做展示 GIF。可见高度按场地
    /// 包围盒半对角线放大——做法是把出图 RT 连同艺术画布一起加宽（每艺术像素仍 1/36 米），
    /// 所以旋转序列的帧尺寸随视野变大，不叠 HUD；GIF 用 make_gif.py 另合成。
    ///
    /// 【平移】<c>PC3D_CAPTURE_PAN=&lt;米/帧&gt;</c>（只在序列模式有效，自动把焦点取到场地中心）：
    /// 每帧只把焦点沿屏幕水平方向挪固定亚像素步、yaw 恒 0，用来验收像素吸附——
    /// 硬吸附下整幅画面按整艺术像素步进；配 <c>PC3D_CAPTURE_PIXEL_SNAP=0</c> 可关掉吸附拍对照组。
    ///
    /// 【其余参数】<c>PC3D_CAPTURE_LEVEL</c> 换关、<c>PC3D_CAPTURE_HIDE</c> 隐藏对象、
    /// <c>PC3D_CAPTURE_CENTER=1 + CENTER_XZ=x,z + FOCUS_Y</c> 只把焦点平移到画面中央
    /// （不改变可见范围）、<c>PC3D_CAPTURE_FPS</c> 序列采样率。
    ///
    /// 【抓法】世界层：主相机渲到 RenderTexture（1920×1080 固定）。UI 层：**所有根画布**切
    /// ScreenSpaceCamera + 专用 UI 相机渲到自己的透明底 RT → C# 按 alpha 合成；放大图跳过 UI。
    /// 【域重载存活】计数器全放 <see cref="SessionState"/>（跨域重载存活、随编辑器会话消亡），
    /// <c>[InitializeOnLoad]</c> 静态构造检测到 "armed" 就重新挂 Tick。
    /// 【运行方式】菜单 CheckersBrawl/Debug/战斗截图（编辑器手按）；无头 -executeMethod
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
        /// <summary>本次抓帧是否已把显示倍数钉回默认档（进 Play 后的第一拍做，只做一次）。</summary>
        static bool _pixelScalePinned;

        static BattleHudScreenshot()
        {
            if (Application.isBatchMode && !Armed)
                return;
            if (Armed)
            {
                if (CaptureLevel > 0)
                    global::CheckersBrawl.ArtReview.ArtReviewCaptureOverride.LevelNumber = CaptureLevel;
                EditorApplication.update += Tick;
            }
        }

        [MenuItem("CheckersBrawl/Debug/战斗截图（进 Play 抓取）")]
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
            _cineParsed = false;
            _videoTimePinned = false;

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

            if (VideoMode)
            {
                if (SeqFrames <= 0)
                {
                    FailStart("视频模式需要 PC3D_CAPTURE_FRAMES>0");
                    return;
                }
                if (string.IsNullOrEmpty(VideoPath))
                {
                    FailStart("视频模式需要 PC3D_CAPTURE_VIDEO_PATH");
                    return;
                }
                Debug.Log("[BattleHudScreenshot] 视频目标 " + VideoPath);
            }

            ShotsLeft = SeqFrames > 0 ? 1 : (CanonicalMode ? 1 : ShotCount);
            ShotIndex = 0;
            Countdown = FirstShotDelayTicks;
            SessionState.SetBool(KeyArmed, true);
            _framedShot = 0;
            _frameAttempts = 0;
            _canonicalFramed = false;
            _pixelScalePinned = false;
            _orbitVisibleMeters = 0f;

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
                "PC3D_CAPTURE_ZOOM_ANIM", "PC3D_CAPTURE_FRAMES", "PC3D_CAPTURE_FPS",
                "PC3D_CAPTURE_HIDE", "PC3D_CAPTURE_PROBE", "PC3D_CAPTURE_MIN_SIM_TIME",
                "PC3D_PIXEL_SCALE", "PC3D_CAPTURE_SCENE", "PC3D_CAPTURE_ORBIT",
                "PC3D_CAPTURE_PAN", "PC3D_CAPTURE_PIXEL_SNAP",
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
            if (EnvSet("PC3D_CAPTURE_VISIBLE")
                && PixelScaleContract.ZoomForVisibleMeters(EnvFloat("PC3D_CAPTURE_VISIBLE", 0f))
                    > PixelScaleContract.MaxZoom)
            {
                Debug.LogError("[BattleHudScreenshot] PC3D_CAPTURE_VISIBLE="
                    + EnvFloat("PC3D_CAPTURE_VISIBLE", 0f)
                    + " 需要 z>4，超过管线内缩放上限（可见至少 3.75 米）。");
                return false;
            }
            if (EnvSet("PC3D_CAPTURE_ORTHO")
                && PixelScaleContract.ZoomForVisibleMeters(EnvFloat("PC3D_CAPTURE_ORTHO", 0f) * 2f)
                    > PixelScaleContract.MaxZoom)
            {
                Debug.LogError("[BattleHudScreenshot] PC3D_CAPTURE_ORTHO="
                    + EnvFloat("PC3D_CAPTURE_ORTHO", 0f)
                    + " 需要 z>4，超过管线内缩放上限（半高至少 1.875）。");
                return false;
            }
            if (EnvSet("PC3D_CAPTURE_ZOOM"))
            {
                float z = EnvFloat("PC3D_CAPTURE_ZOOM", 0f);
                if (z < PixelScaleContract.CropZoomMin || z > PixelScaleContract.MaxZoom)
                {
                    Debug.LogError("[BattleHudScreenshot] PC3D_CAPTURE_ZOOM 须在 1–"
                        + PixelScaleContract.MaxZoom + "，当前 " + z + "。");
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
                if (peak < 1f || peak > PixelScaleContract.MaxZoom)
                {
                    Debug.LogError("[BattleHudScreenshot] PC3D_CAPTURE_ZOOM_ANIM 峰值须在 1–"
                        + PixelScaleContract.MaxZoom + "，当前 " + peak + "。");
                    return false;
                }
            }
            if (OrbitCapture && SeqFrames <= 0)
            {
                Debug.LogError("[BattleHudScreenshot] PC3D_CAPTURE_ORBIT 只在序列模式"
                    + "（PC3D_CAPTURE_FRAMES>0）下有效。");
                return false;
            }
            if (CineCapture)
            {
                if (SeqFrames <= 0)
                {
                    Debug.LogError("[BattleHudScreenshot] PC3D_CAPTURE_CINE 只在序列模式"
                        + "（PC3D_CAPTURE_FRAMES>0）下有效。");
                    return false;
                }
                if (OrbitCapture || PanCapture)
                {
                    Debug.LogError("[BattleHudScreenshot] PC3D_CAPTURE_CINE 与 ORBIT/PAN 互斥："
                        + "前者是缓动镜头设计，后两者是等速检验镜头。");
                    return false;
                }
            }
            if (EnvSet("PC3D_CAPTURE_PAN"))
            {
                if (SeqFrames <= 0)
                {
                    Debug.LogError("[BattleHudScreenshot] PC3D_CAPTURE_PAN 只在序列模式"
                        + "（PC3D_CAPTURE_FRAMES>0）下有效。");
                    return false;
                }
                if (PanStep <= 0f)
                {
                    Debug.LogError("[BattleHudScreenshot] PC3D_CAPTURE_PAN 须为正数（米/帧）。");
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

        // ---- 绕场地中心 360° 旋转（PC3D_CAPTURE_ORBIT=1，配合 FRAMES）----
        // 第 i 帧 yaw = i × 360 / N（不含 360，首尾不重复 = 循环无顿帧）；焦点锁在场地中心，
        // 于是「地图中心点」恒在画面中心。视野按包围盒半对角线放大，转到 45° 也不裁角：
        // 做法是把出图 RT 连同艺术画布一起加宽（每艺术像素仍 1/36 米，像素更多而不是像素变大）。
        static bool OrbitCapture => EnvInt("PC3D_CAPTURE_ORBIT", 0) > 0;

        // ---- 慢速平移序列（PC3D_CAPTURE_PAN=<米/帧>，配合 FRAMES）----
        // 每帧焦点沿屏幕水平方向挪固定亚像素步、yaw 恒 0，定点检验像素吸附的整像素步进。
        // 平移轴 = yaw 0 机位的相机 right（世界 (1,0,-1)/√2），与场地朝向无关。
        static bool PanCapture => EnvSet("PC3D_CAPTURE_PAN");

        static float PanStep => EnvFloat("PC3D_CAPTURE_PAN", 0f);

        static readonly Vector3 PanAxis = new Vector3(1f, 0f, -1f).normalized;

        // ---- 缓动运镜（PC3D_CAPTURE_CINE=1，配合 FRAMES）----
        // 宣传素材口径：起始/结束 yaw 与焦点偏移之间做缓动插值，首尾各留一段定格（CINE_HOLD），
        // 让每条素材都能直接进剪辑；焦点偏移相对场地中心（米），不依赖绝对世界坐标。
        // 与 ORBIT/PAN 互斥：那两个是等速检验镜头，本口径是镜头设计镜头。
        static bool CineCapture => EnvInt("PC3D_CAPTURE_CINE", 0) > 0;

        /// <summary>缓动运镜的宽画幅：借用环拍的加宽 RT，把整张地图收进画面（正式关卡用）。
        /// 像素按 1:1 输出，不再 2× 放大；母题场景保持 15 m 标准画幅。</summary>
        static bool CineWide => CineCapture && EnvInt("PC3D_CAPTURE_CINE_WIDE", 0) > 0;

        /// <summary>出图机位沿视线的距离（米）。正交投影下画面与距离无关；后移只把前景大件
        /// 推离近裁剪面，避免巨宝石被切一半露内壁。</summary>
        static float CaptureDistance =>
            Mathf.Clamp(EnvFloat("PC3D_CAPTURE_DISTANCE", CameraFraming.BaseDistance), 10f, 160f);
        static float CineHold => Mathf.Clamp(EnvFloat("PC3D_CAPTURE_CINE_HOLD", 0.12f), 0f, 0.45f);
        static string CineEaseMode =>
            System.Environment.GetEnvironmentVariable("PC3D_CAPTURE_CINE_EASE") ?? "smooth";
        static float CineYaw0;
        static float CineYaw1;
        static Vector2 CineFocus0;
        static Vector2 CineFocus1;
        static bool _cineParsed;

        /// <summary>慢动作：输出仍按 SeqFps 编码，但每帧只推进 1/(SeqFps×倍率) 的游戏时间。
        /// 纯时间口径，渲染帧数不变——慢速不额外花渲染成本。</summary>
        static float SlowMo => Mathf.Clamp(EnvFloat("PC3D_CAPTURE_SLOWMO", 1f), 0.25f, 4f);

        /// <summary>解析运镜参数（只做一次）：yaw 取绝对角，focus 取相对场地中心的 x/z 偏移。</summary>
        static void ParseCineParams()
        {
            if (_cineParsed)
                return;
            _cineParsed = true;

            if (System.Environment.GetEnvironmentVariable("PC3D_CAPTURE_CINE_YAW") is string yawRaw)
            {
                string[] p = yawRaw.Split(',');
                if (p.Length == 2 && float.TryParse(p[0], out float y0) && float.TryParse(p[1], out float y1))
                {
                    CineYaw0 = y0;
                    CineYaw1 = y1;
                }
            }

            if (System.Environment.GetEnvironmentVariable("PC3D_CAPTURE_CINE_FOCUS") is string focusRaw)
            {
                string[] p = focusRaw.Split(',');
                if (p.Length == 4
                    && float.TryParse(p[0], out float x0) && float.TryParse(p[1], out float z0)
                    && float.TryParse(p[2], out float x1) && float.TryParse(p[3], out float z1))
                {
                    CineFocus0 = new Vector2(x0, z0);
                    CineFocus1 = new Vector2(x1, z1);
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

        /// <summary>旋转口径要的可见高度（米）；由场地跨度算，序列开拍前换算成加宽的出图 RT。</summary>
        static float _orbitVisibleMeters;

        /// <summary>旋转口径的圆心：出图取景时交给 ApplyCaptureFraming 的那个焦点（场地中心或 CENTER_XZ）。</summary>
        static Vector3 _orbitFocus;

        /// <summary>旋转口径可见高度的上限（米）：出图 RT 到 8K 为止；再大的场地封顶，四角可能裁切。</summary>
        const float MaxOrbitVisibleMeters = 4f * PixelScaleContract.ReferenceVisibleMeters;

        /// <summary>包围盒半对角线 → 横向（16:9 宽边）装下所需的 ortho，留 12% 边距。
        /// 纵深方向在 30° 俯角下按 sin 压到一半，横向恒为瓶颈。</summary>
        static float OrthoForOrbit(float spanX, float spanZ)
        {
            const float aspect = 16f / 9f;
            float radius = 0.5f * Mathf.Sqrt(spanX * spanX + spanZ * spanZ);
            return radius * 1.12f / aspect;
        }

        /// <summary>
        /// 旋转口径的出图 RT：可见高度 → 艺术画布高（每 15 米 = 540 画布像素，向上取整到 9 的倍数，
        /// 16:9 的宽才是整数），再 × 显示倍数。基准 RT 是下限（场地比基准视野还小时不加宽）。
        /// rig 按 RT 尺寸反推画布与正交，所以这里只管把 RT 做大。
        /// </summary>
        static RenderTexture CreateOrbitRenderTarget()
        {
            const float canvasPixelsPerMeter =
                PixelScaleContract.ReferenceCanvasHeight / PixelScaleContract.ReferenceVisibleMeters;
            const int canvasHeightStep = 9;
            int canvasHeight = Mathf.Max(ReferenceCanvasHeight,
                Mathf.CeilToInt(_orbitVisibleMeters * canvasPixelsPerMeter / canvasHeightStep) * canvasHeightStep);
            int canvasWidth = canvasHeight / canvasHeightStep * 16;
            int scale = PixelScaleContract.PixelScaleDefault;
            var rt = new RenderTexture(canvasWidth * scale, canvasHeight * scale, 24);
            if (!rt.Create())
            {
                rt.Release();
                throw new System.InvalidOperationException("旋转口径：出图 RT " + rt.width + "×" + rt.height
                    + " 创建失败（显存不足？）。");
            }
            return rt;
        }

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

            CrewBase unit = controller.CurrentTurnCenterUnit;
            if (unit == null)
                return false;

            Vector3 focus = CameraFraming.FocusTargetPoint(unit.transform.position);
            driver.ApplyCaptureFraming(focus, PixelScaleContract.ReferenceVisibleMeters * 0.5f);
            if (JumpCapture)
            {
                _jumpUnit = unit;
                driver.ApplyCaptureYaw(0f, unit.PhysicsCenter + JumpOffset * 0.5f);
            }
            Debug.Log("[BattleHudScreenshot] 基准构图锚：行动单位 " + unit.name
                + " @ (" + focus.x.ToString("F2") + ", " + focus.z.ToString("F2") + ")");
            return true;
        }

        /// <summary>
        /// 焦点平移到本关场地中心（或 CENTER_XZ 指定点），只改画面朝向/平移；
        /// 可见范围仍是 rig 的 15 米，ortho 参数不再影响画面（<see cref="BattleCameraDriver.ApplyCaptureFraming"/>）。
        /// 旋转口径（PC3D_CAPTURE_ORBIT）不需要另给 CENTER：开拍前也会走到这里，并按场地跨度
        /// 定下序列帧的可见高度。
        /// </summary>
        static bool TryApplyArenaCenterFraming()
        {
            var driver = Object.FindFirstObjectByType<global::CheckersBrawl.Battle.BattleCameraDriver>();
            if (driver == null)
                return false;
            var controller = Object.FindFirstObjectByType<global::CheckersBrawl.Battle.BattleController>();
            if (controller == null)
                return false;
            var sourceField = typeof(global::CheckersBrawl.Battle.BattleController).GetField(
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
            // 旋转口径：整张地图绕中心转一圈，序列帧的可见高度按包围盒半对角线放大（超过上限则封顶并告警）。
            if (OrbitCapture || CineWide)
            {
                float wanted = OrthoForOrbit(spanX, spanZ) * 2f;
                _orbitVisibleMeters = Mathf.Min(wanted, MaxOrbitVisibleMeters);
                Debug.Log("[BattleHudScreenshot] 旋转口径：场地 " + spanX.ToString("F0") + "×"
                    + spanZ.ToString("F0") + " m，序列帧可见高 " + _orbitVisibleMeters.ToString("F1")
                    + " m（静帧仍 15 m）");
                if (wanted > MaxOrbitVisibleMeters)
                    Debug.LogWarning("[BattleHudScreenshot] 旋转口径要可见 " + wanted.ToString("F1")
                        + " 米，超过上限 " + MaxOrbitVisibleMeters.ToString("F0")
                        + " 米，已封顶（场地四角可能裁切）。");
            }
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
            _orbitFocus = focus;
            ApplyPixelSnapOverride(driver);
            Debug.Log("[BattleHudScreenshot] 出图取景：焦点 (" + focus.x.ToString("F1") + ", "
                + focus.z.ToString("F1") + ") y=" + focusY.ToString("F1")
                + "（只平移，可见范围仍 15 m）");
            return true;
        }

        /// <summary>
        /// 出图对照用：<c>PC3D_CAPTURE_PIXEL_SNAP=0</c> 关掉相机与所有单位视觉的像素吸附。
        /// 只影响本次抓帧（改的是运行时实例，不落资产）；不设该变量 = 保持游戏默认（开）。
        /// </summary>
        static void ApplyPixelSnapOverride(BattleCameraDriver driver)
        {
            string raw = System.Environment.GetEnvironmentVariable("PC3D_CAPTURE_PIXEL_SNAP");
            if (string.IsNullOrEmpty(raw))
                return;

            bool on = raw != "0";
            if (driver != null)
                driver.PixelSnapEnabled = on;
            foreach (PixelartSnapVisual snap in Object.FindObjectsOfType<PixelartSnapVisual>())
                snap.enabled = on;
            Debug.Log("[BattleHudScreenshot] 像素吸附：" + (on ? "开" : "关（对照组）"));
        }

        static void Tick()
        {
            if (!Armed || !EditorApplication.isPlaying)
                return;

            if (!_pixelScalePinned)
            {
                _pixelScalePinned = true;
                // 出图恒按默认显示倍数：进 Play 后 PixelScaleService 会按设置槽里玩家选的档启动，
                // 选了 3× / 4× 的机器上基准图会被带偏、基准校验报错。出图不读玩家设置。
                CheckersBrawl.UI.PixelScaleService.SetScale(PixelScaleContract.PixelScaleDefault);
            }

            Countdown--;
            if (Countdown > 0)
                return;

            if (MinSimTime > 0f)
            {
                var sim = Object.FindFirstObjectByType<CheckersBrawl.WaterLab.WaterLabSimulation>();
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
                        if (JumpCapture)
                            Time.captureFramerate = Mathf.Max(1, Mathf.RoundToInt(SeqFps));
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
            if ((CanonicalMode || JumpCapture) && !_canonicalFramed)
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

            // 出图取景覆写：PC3D_CAPTURE_CENTER = 每枪抓帧前把焦点指向本关场地中心（或 CENTER_XZ）。
            // 旋转口径的圆心就是它，所以 ORBIT 不另给 CENTER 也会走到这里。
            if ((CaptureCenterFraming || OrbitCapture || PanCapture || CineCapture)
                && _framedShot != ShotIndex + 1)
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
            float z = ZoomAnimPeak > 0f ? ZoomAnimPeak : FixedZoom();
            CropRect crop = PixelScaleContract.CropZoomRect(z, ReferenceWidth, ReferenceHeight);
            Debug.Log("[出图口径] 变体：" + VariantLabel()
                + " / z=" + z.ToString("0.###") + (ZoomAnimPeak > 0f ? "（峰值）" : "")
                + "（管线内）"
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

        /// <summary>固定放大倍数（管线内，1–4）：ZOOM 优先；否则 VISIBLE（z=15÷米）/
        /// ORTHO（z=15÷2·ortho）；默认 1。</summary>
        static float FixedZoom()
        {
            if (EnvSet("PC3D_CAPTURE_ZOOM"))
            {
                if (EnvSet("PC3D_CAPTURE_VISIBLE") && !_zoomConflictLogged)
                {
                    _zoomConflictLogged = true;
                    Debug.LogWarning("[BattleHudScreenshot] ZOOM 与 VISIBLE 同时给出，以 ZOOM 为准。");
                }
                return PixelScaleContract.ClampZoom(EnvFloat("PC3D_CAPTURE_ZOOM", 1f));
            }
            if (EnvSet("PC3D_CAPTURE_VISIBLE"))
                return PixelScaleContract.ClampZoom(
                    PixelScaleContract.ZoomForVisibleMeters(EnvFloat("PC3D_CAPTURE_VISIBLE", 0f)));
            if (EnvSet("PC3D_CAPTURE_ORTHO"))
                return PixelScaleContract.ClampZoom(
                    PixelScaleContract.ZoomForVisibleMeters(EnvFloat("PC3D_CAPTURE_ORTHO", 0f) * 2f));
            return 1f;
        }

        static bool ZoomRequested =>
            EnvSet("PC3D_CAPTURE_ZOOM") || EnvSet("PC3D_CAPTURE_VISIBLE") || EnvSet("PC3D_CAPTURE_ORTHO");

        // ---- 序列帧 ----
        // PC3D_CAPTURE_FRAMES        帧数（> 0 开启；静帧只留第一张，抓完转序列帧）
        // PC3D_CAPTURE_FPS           采样率（默认 12；缩放动画默认 20）
        // PC3D_CAPTURE_ZOOM_ANIM     峰值倍数（只在序列模式有效；前半升、后半降，ease-in-out）
        static readonly Vector3 JumpOffset = Vector3.right * 2f;
        static CrewBase _jumpUnit;
        static BattleInteractionController _jumpInteraction;
        static AimMode _previousJumpMode;
        static bool JumpCapture => SeqFrames > 0 && EnvInt("PC3D_CAPTURE_JUMP", 0) == 1;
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
        static BattleCameraDriver _orbitDriver;
        // 旋转口径专用的出图 RT（按视野加宽；不设 PC3D_CAPTURE_ORBIT 时恒为 null，序列帧读 _rt）。
        static RenderTexture _rtOrbit;
        static Texture2D _seqTex;
        static Texture2D _seqFull;
        static readonly System.Text.StringBuilder _seqLog = new System.Text.StringBuilder();

        // ---- 视频（MP4）----
        // PC3D_CAPTURE_VIDEO=1 时序列帧不写 PNG，改喂 UnityEditor.Media.MediaEncoder（H.264）。
        // PC3D_CAPTURE_VIDEO_PATH = 输出 mp4；PC3D_CAPTURE_VIDEO_HUD=1 时合成 UI 层。
        static bool VideoMode => EnvInt("PC3D_CAPTURE_VIDEO", 0) > 0;
        static bool VideoHud => EnvInt("PC3D_CAPTURE_VIDEO_HUD", 0) > 0;

        /// <summary>视频帧走 PNG 无损序列，交给外部 x264 编码。
        /// Unity 的 MediaEncoder 只有 Low/Medium/High 三档，High 也压不住 2× 像素边缘与有序抖动；
        /// 需要可交付画质时改走本口径（帧目录 = VIDEO_PATH + ".frames"）。</summary>
        static bool VideoPng => EnvInt("PC3D_CAPTURE_VIDEO_PNG", 0) > 0;
        static string VideoFramesDir => VideoPath + ".frames";
        static string VideoPath => System.Environment.GetEnvironmentVariable("PC3D_CAPTURE_VIDEO_PATH");
        static MediaEncoder _videoEncoder;
        static int _videoFrame;
        static int _videoWidth;
        static int _videoHeight;
        static bool _videoTimePinned;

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

        /// <summary>旋转口径开拍：世界相机换到加宽的出图 RT；留几帧让 rig 按新尺寸重算画布与正交
        /// （同 PrepareCanvasForCapture 换 RT 之后的留帧）。</summary>
        static void BindOrbitRenderTarget()
        {
            if (_orbitVisibleMeters <= 0f)
                throw new System.InvalidOperationException("旋转口径：没拿到场地跨度（出图取景没落到场地中心）。");
            Camera cam = _worldCam != null ? _worldCam : Camera.main;
            if (cam == null)
                throw new System.InvalidOperationException("旋转口径：世界相机未就绪（PrepareCanvas 未跑？）。");
            _rtOrbit = CreateOrbitRenderTarget();
            cam.targetTexture = _rtOrbit;
            Countdown = 3;
            float visible = _rtOrbit.height / (float)PixelScaleContract.PixelScaleDefault
                * PixelScaleContract.ArtPixelMeters;
            Debug.Log("[BattleHudScreenshot] 旋转出图 RT：" + _rtOrbit.width + "×" + _rtOrbit.height
                + "，可见高 " + visible.ToString("F2") + " m（每艺术像素仍 1/36 米）");
        }

        static void TickSequence()
        {
            if (_seqLeft <= 0)
            {
                Finish();
                return;
            }

            // 旋转口径：静帧拍完后、序列开拍前，世界相机换到按视野加宽的出图 RT（幂等，只做一次）。
            if ((OrbitCapture || CineWide) && _rtOrbit == null)
                BindOrbitRenderTarget();

            if (VideoMode)
            {
                if (!_videoTimePinned)
                {
                    _videoTimePinned = true;
                    Time.captureFramerate = Mathf.Max(1, Mathf.RoundToInt(SeqFps * SlowMo));
                    Debug.Log("[BattleHudScreenshot] 视频模式：fps=" + SeqFps.ToString("0.##")
                        + "，慢动作=" + SlowMo.ToString("0.##") + "×，帧数=" + SeqFrames
                        + "，输出=" + VideoPath);
                }
            }
            else if (JumpCapture && _seqIndex > 0)
            {
                if (_seqIndex == 1)
                {
                    _previousJumpMode = AimSettings.Mode;
                    _jumpInteraction = Object.FindFirstObjectByType<BattleInteractionController>();
                    AimSettings.SetCached(AimMode.Point);
                    if (!_jumpInteraction.SelectUnit(_jumpUnit) || !_jumpInteraction.SelectThrowSelf())
                        throw new System.InvalidOperationException("跳跃样例无法进入瞄准状态");
                    _jumpInteraction.ReviewPointAimWorldTarget = _jumpUnit.transform.position + JumpOffset;
                }
                else if (_seqIndex == Mathf.Clamp(Mathf.RoundToInt(SeqFps * 0.4f), 2, SeqFrames - 1))
                {
                    var hit = _jumpInteraction.AimImpactHit;
                    Debug.Log($"[BattleHudScreenshot] 跳跃预计落点 {hit.Kind} {hit.Point:F4}");
                    _jumpInteraction.ConfirmOperationFromUi();
                    _jumpInteraction.ReviewPointAimWorldTarget = null;
                }
                else if (_seqIndex == SeqFrames - 1)
                {
                    Debug.Log($"[BattleHudScreenshot] 跳跃最终位置 {_jumpUnit.PhysicsCenter:F4} 接地 {_jumpUnit.IsGrounded}");
                }
            }
            else if (Time.time < _seqNextTime)
            {
                return;
            }

            Camera cam = _worldCam != null ? _worldCam : Camera.main;
            if (cam == null || cam.targetTexture == null)
                throw new System.InvalidOperationException("序列帧：相机/RT 未就绪（PrepareCanvas 未跑？）");

            // 旋转口径：每帧把方位角瞬切到 i×360/N、圆心钉在出图取景给定的焦点，
            // 相机在主相机上当场落位，随后手动 Render 就是这一帧的角度。
            if (OrbitCapture)
            {
                if (_orbitDriver == null)
                    _orbitDriver = Object.FindFirstObjectByType<BattleCameraDriver>();
                if (_orbitDriver == null)
                    throw new System.InvalidOperationException(
                        "旋转口径：场景里没有 BattleCameraDriver（只拍 Battle 场景）。");
                _orbitDriver.ApplyCaptureYaw(360f * _seqIndex / SeqFrames, _orbitFocus, CaptureDistance);
            }
            else if (CineCapture)
            {
                // 缓动运镜：yaw 与焦点偏移各自从起始值缓到结束值，圆心仍是出图取景给的场地中心。
                ParseCineParams();
                if (_orbitDriver == null)
                    _orbitDriver = Object.FindFirstObjectByType<BattleCameraDriver>();
                if (_orbitDriver == null)
                    throw new System.InvalidOperationException(
                        "缓动运镜：场景里没有 BattleCameraDriver（只拍 Battle 场景）。");
                float t = CineEase(_seqIndex / (float)Mathf.Max(1, SeqFrames - 1));
                float yaw = Mathf.LerpUnclamped(CineYaw0, CineYaw1, t);
                var focus = _orbitFocus + new Vector3(
                    Mathf.LerpUnclamped(CineFocus0.x, CineFocus1.x, t), 0f,
                    Mathf.LerpUnclamped(CineFocus0.y, CineFocus1.y, t));
                _orbitDriver.ApplyCaptureYaw(yaw, focus, CaptureDistance);
            }
            else if (PanCapture)
            {
                // 平移口径：yaw 恒 0，焦点每帧只挪 PanStep 米（亚像素）——相机吸附把整幅画面
                // 锁在艺术像素格上时，渲出来就是整像素步进。
                if (_orbitDriver == null)
                    _orbitDriver = Object.FindFirstObjectByType<BattleCameraDriver>();
                if (_orbitDriver == null)
                    throw new System.InvalidOperationException(
                        "平移口径：场景里没有 BattleCameraDriver（只拍 Battle 场景）。");
                _orbitDriver.ApplyCaptureYaw(0f, _orbitFocus + PanAxis * (PanStep * _seqIndex), CaptureDistance);
            }

            Canvas.ForceUpdateCanvases();

            // 每帧的管线内缩放：目标与现实值同落，渲染前把全局写给 shader。
            float z = SequenceZoom(_seqIndex);
            PixelartZoom.SetImmediate(z);
            Shader.SetGlobalFloat(global::CheckersBrawl.Rendering.RenderGlobals.PixelartZoomId, z);

            cam.Render();                       // 只抓世界层（2× 画布，shader 已完成缩放）

            if (VideoMode)
            {
                AppendVideoFrame();
                _seqIndex++;
                _seqLeft--;
                if (_seqLeft == 0)
                    Debug.Log("[BattleHudScreenshot] 视频序列完成：" + _videoFrame + " 帧 → " + VideoPath);
                return;
            }

            // 出图 RT → 艺术画布：按最近邻取每 2×2 的左上像素（块内同色，无损）。
            // 画布 = RT ÷ 2；旋转口径的 RT 连同画布一起加宽，帧尺寸随之变大。
            RenderTexture frameSource = _rtOrbit != null ? _rtOrbit : _rt;
            const int step = PixelScaleContract.PixelScaleDefault;
            int frameWidth = frameSource.width / step;
            int frameHeight = frameSource.height / step;
            RenderTexture.active = frameSource;
            if (_seqFull == null)
                _seqFull = new Texture2D(frameSource.width, frameSource.height, TextureFormat.RGB24, false);
            _seqFull.ReadPixels(new Rect(0, 0, frameSource.width, frameSource.height), 0, 0);
            _seqFull.Apply();
            RenderTexture.active = null;

            if (_seqTex == null)
                _seqTex = new Texture2D(frameWidth, frameHeight, TextureFormat.RGB24, false);
            Color32[] src = _seqFull.GetPixels32();
            var dst = new Color32[frameWidth * frameHeight];
            for (int y = 0; y < frameHeight; y++)
            {
                int srcRow = y * step * frameSource.width;
                int dstRow = y * frameWidth;
                for (int x = 0; x < frameWidth; x++)
                    dst[dstRow + x] = src[srcRow + x * step];
            }
            _seqTex.SetPixels32(dst);
            _seqTex.Apply();
            File.WriteAllBytes(Path.Combine(OutputDir, "frame_" + _seqIndex.ToString("D4") + ".png"),
                _seqTex.EncodeToPNG());

            // 帧间隔：缩放 / 旋转都是「帧序号的纯函数」，按序号 × 采样率排片，抓帧快慢不影响播放速度；
            // 其余序列（模拟动态）记真实时刻。
            if (ZoomRequested || ZoomAnimPeak > 0f || OrbitCapture || PanCapture || CineCapture)
                _seqLog.Append(_seqIndex).Append(' ').Append((_seqIndex / SeqFps).ToString("F4")).Append((char)10);
            else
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
            foreach (CheckersBrawl.Battle.CrewBase p in Object.FindObjectsByType<CheckersBrawl.Battle.CrewBase>(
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
        static Camera _uiCam;
        static GameObject _uiCamGo;
        static readonly List<Canvas> _switchedCanvases = new List<Canvas>();
        static Camera _worldCam;

        static void PrepareCanvasForCapture()
        {
            var activeRig = global::CheckersBrawl.Rendering.RenderGlobals.ActiveRig;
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
            if (_rtOrbit != null)
            {
                _rtOrbit.Release();
                _rtOrbit = null;
            }
            if (_rtUi != null)
            {
                _rtUi.Release();
                _rtUi = null;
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

        /// <summary>视频：读当前世界 RT（orbit 时用加宽 RT），可选合成 UI，再喂 MediaEncoder。</summary>
        static void AppendVideoFrame()
        {
            RenderTexture source = _rtOrbit != null ? _rtOrbit : _rt;
            if (source == null)
                throw new System.InvalidOperationException("视频：世界 RT 未就绪（PrepareCanvas 未跑？）");

            Texture2D frame = ReadVideoFrame(source);
            int width = frame.width;
            int height = frame.height;

            if (VideoHud)
            {
                if (_uiCam == null || _rtUi == null)
                    throw new System.InvalidOperationException("视频 HUD：UI 相机/RT 未就绪");
                if (_rtUi.width != width || _rtUi.height != height)
                    throw new System.InvalidOperationException("视频 HUD：世界 " + width + "×" + height
                        + " 与 UI " + _rtUi.width + "×" + _rtUi.height
                        + " 尺寸不一致（orbit 镜头不支持 HUD）");

                _uiCam.Render();
                RenderTexture.active = _rtUi;
                var ui = new Texture2D(width, height, TextureFormat.RGBA32, false);
                ui.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                ui.Apply();
                RenderTexture.active = null;

                Color32[] dst = frame.GetPixels32();
                Color32[] fg = ui.GetPixels32();
                for (int i = 0; i < fg.Length; i++)
                {
                    byte a = fg[i].a;
                    if (a == 255)
                        dst[i] = fg[i];
                    else if (a != 0)
                        dst[i] = new Color32(
                            (byte)((fg[i].r * a + dst[i].r * (255 - a)) / 255),
                            (byte)((fg[i].g * a + dst[i].g * (255 - a)) / 255),
                            (byte)((fg[i].b * a + dst[i].b * (255 - a)) / 255),
                            255);
                }
                frame.SetPixels32(dst);
                frame.Apply();
                Object.DestroyImmediate(ui);
            }

            if (VideoPng)
            {
                Directory.CreateDirectory(VideoFramesDir);
                File.WriteAllBytes(
                    Path.Combine(VideoFramesDir, "frame_" + _videoFrame.ToString("D4") + ".png"),
                    frame.EncodeToPNG());
                _videoFrame++;
                Object.DestroyImmediate(frame);
                return;
            }

            EnsureVideoEncoder(width, height);
            int fps = Mathf.Max(1, Mathf.RoundToInt(SeqFps));
            _videoEncoder.AddFrame(frame, new MediaTime(_videoFrame, (uint)fps, 1u));
            _videoFrame++;
            Object.DestroyImmediate(frame);
        }

        /// <summary>视频统一 1920×1080：orbit 的加宽 RT 中心裁 16:9 后按 2× 最近邻降采样；
        /// 其余 RT 直接读或最近邻缩放到 1080p。</summary>
        static Texture2D ReadVideoFrame(RenderTexture source)
        {
            var frame = new Texture2D(ReferenceWidth, ReferenceHeight, TextureFormat.RGBA32, false);

            if (source.width == ReferenceWidth && source.height == ReferenceHeight)
            {
                RenderTexture.active = source;
                frame.ReadPixels(new Rect(0, 0, ReferenceWidth, ReferenceHeight), 0, 0);
                frame.Apply();
                RenderTexture.active = null;
                return frame;
            }

            var full = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false);
            RenderTexture.active = source;
            full.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0);
            full.Apply();
            RenderTexture.active = null;

            Color32[] src = full.GetPixels32();
            var dst = new Color32[ReferenceWidth * ReferenceHeight];
            int cropW = Mathf.Min(source.width, ReferenceWidth * 2);
            int cropH = Mathf.Min(source.height, ReferenceHeight * 2);
            int ox = (source.width - cropW) / 2;
            int oy = (source.height - cropH) / 2;

            for (int y = 0; y < ReferenceHeight; y++)
            {
                int sy = oy + y * cropH / ReferenceHeight;
                int row = sy * source.width;
                int dstRow = y * ReferenceWidth;
                for (int x = 0; x < ReferenceWidth; x++)
                {
                    int sx = ox + x * cropW / ReferenceWidth;
                    dst[dstRow + x] = src[row + sx];
                }
            }
            frame.SetPixels32(dst);
            frame.Apply();
            Object.DestroyImmediate(full);
            return frame;
        }

        static void EnsureVideoEncoder(int width, int height)
        {
            int fps = Mathf.Max(1, Mathf.RoundToInt(SeqFps));
            if (_videoEncoder != null)
            {
                if (_videoWidth == width && _videoHeight == height)
                    return;
                _videoEncoder.Dispose();
                _videoEncoder = null;
            }

            string dir = Path.GetDirectoryName(VideoPath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);
            try
            {
                if (File.Exists(VideoPath))
                    File.Delete(VideoPath);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[BattleHudScreenshot] 旧视频删除失败：" + e.Message);
            }

            var attrs = new VideoTrackAttributes
            {
                width = (uint)width,
                height = (uint)height,
                frameRate = new MediaRational(fps, 1),
                includeAlpha = false,
                bitRateMode = VideoBitrateMode.High
            };
            _videoEncoder = new MediaEncoder(VideoPath, attrs);
            _videoWidth = width;
            _videoHeight = height;
            Debug.Log("[BattleHudScreenshot] MediaEncoder 开写：" + width + "×" + height
                + " @ " + fps + "fps → " + VideoPath);
        }

        static void Finish()
        {
            SessionState.SetBool(KeyArmed, false);
            SessionState.SetBool(KeyCanvasPrepared, false);
            EditorApplication.update -= Tick;
            if (_videoEncoder != null)
            {
                _videoEncoder.Dispose();
                _videoEncoder = null;
            }
            if (_jumpInteraction != null)
            {
                _jumpInteraction.ReviewPointAimWorldTarget = null;
                AimSettings.SetCached(_previousJumpMode);
                _jumpInteraction = null;
            }
            if (VideoMode || JumpCapture)
                Time.captureFramerate = 0;
            if (VideoMode)
            {
                Debug.Log("[BattleHudScreenshot] 视频完成：" + _videoFrame + " 帧 → " + VideoPath);
            }
            if (_seqTex != null)
            {
                Object.DestroyImmediate(_seqTex);
                _seqTex = null;
            }
            if (_seqFull != null)
            {
                Object.DestroyImmediate(_seqFull);
                _seqFull = null;
            }
            _seqLeft = 0;
            _seqIndex = 0;
            _seqLog.Clear();
            _orbitVisibleMeters = 0f;
            _orbitDriver = null;
            _videoTimePinned = false;
            RestoreCanvas();
            EditorApplication.isPlaying = false;
            Debug.Log("[BattleHudScreenshot] " + (_failed ? "失败" : "完成") + "，输出目录 " + OutputDir);
            if (Headless)
                EditorApplication.Exit(_failed ? 1 : 0);
        }

        /// <summary>读回世界层 1920×1080（管线内缩放已由 shader 完成，不再事后裁切）。</summary>
        static Texture2D ReadWorld()
        {
            RenderTexture.active = _rt;
            var full = new Texture2D(ReferenceWidth, ReferenceHeight, TextureFormat.RGB24, false);
            full.ReadPixels(new Rect(0, 0, ReferenceWidth, ReferenceHeight), 0, 0);
            full.Apply();
            RenderTexture.active = null;
            return full;
        }

        static void CaptureOne(int index)
        {
            Camera cam = _worldCam != null ? _worldCam : Camera.main;
            if (cam == null)
                cam = Object.FindObjectOfType<Camera>();
            if (cam == null || cam.targetTexture == null)
                throw new System.InvalidOperationException("相机/RT 未就绪（PrepareCanvas 未跑？）");

            Canvas.ForceUpdateCanvases();

            // 管线内缩放：目标与现实值同落，本帧渲染前把全局写给 shader（和游戏滚轮同一套）。
            float z = FixedZoom();
            PixelartZoom.SetImmediate(z);
            Shader.SetGlobalFloat(global::CheckersBrawl.Rendering.RenderGlobals.PixelartZoomId, z);

            cam.Render();                       // 世界层 → _rt（像素化 rig 链，含管线内缩放）

            bool zoomOnly = ZoomRequested;
            Texture2D world = ReadWorld();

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
                + (zoomOnly ? "，管线内缩放 z=" + z.ToString("0.###") : "") + "）");
        }
    }
}
