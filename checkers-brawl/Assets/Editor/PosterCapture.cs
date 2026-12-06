using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using CheckersBrawl.Battle;
using CheckersBrawl.Core;
using CheckersBrawl.Rendering.Pixelart;
using MaterialProps = CheckersBrawl.Rendering.RenderGlobals.MaterialProps;

namespace CheckersBrawl.EditorTools
{
    /// <summary>
    /// 摄影场景出图：进 Play 后逐档把主相机渲到不同尺寸的 RenderTexture，存 PNG。
    ///
    /// 【为什么多比例不用改渲染管线】<see cref="PixelartCameraRig.ComputeTargetSize"/>
    /// 以相机的 targetTexture 尺寸为像素目标反推艺术画布（RT ÷ pixelScale），正交 size
    /// 随画布高自动推导——所以每档只要换 RT 尺寸，颗粒恒为 1/36 米，构图由相机机位决定。
    ///
    /// 产物：仓库根 temp/poster/shots/*.png（gitignored）。入口：
    ///   Unity -batchmode -projectPath ... -executeMethod CheckersBrawl.EditorTools.PosterCapture.CaptureHeadless
    /// （出图必须带图形设备，不能加 -nographics）
    /// </summary>
    [InitializeOnLoad]
    public static class PosterCapture
    {
        const string ArmedKey = "CheckersBrawl.PosterCapture.Armed";
        const string UnitKey = "CheckersBrawl.PosterCapture.UnitMode";
        /// <summary>出图目录：中英文标题分目录，互不覆盖。</summary>
        static string OutputRelative
            => PosterStudioSetup.EnglishTitle ? "temp/poster/shots-en" : "temp/poster/shots";

        /// <summary>等 rig 把画布/正交 size 推到新 RT 上所需的帧数。</summary>
        const int SettleFrames = 6;

        struct Shot
        {
            public string Name;
            public int Width;
            public int Height;
            /// <summary>
            /// 该档可见的世界高度（米）：主体占画幅 65–70%，对齐参考库的跨图比例尺。
            /// 与画布解耦（rig 不再按画布推正交）——像素块仍是 2 输出像素，只是相机远近不同。
            /// </summary>
            public float FrameHeight;
            /// <summary>
            /// 该档显示倍数 k（一个艺术像素占 k×k 个海报像素）。画布高 = Height/k，
            /// 且必须让 FrameHeight = 画布高 / 36——艺术像素恒为 1/36m，特写是远距离镜头裁切，
            /// 不是把相机推近重渲。
            /// </summary>
            public int PixelScale;
            /// <summary>相机焦点（画面中心对准的世界点）；正交下距离不影响大小。</summary>
            public Vector3 Focus;
            /// <summary>该档是否出红/蓝棋子——small 与 library 做单主体重排。</summary>
            public bool ShowRed;
            public bool ShowBlue;
        }

        /// <summary>
        /// 同一母题（金币堆 + 红蓝棋子）的六档机位：不是缩放裁切，每档独立取景。
        /// 棋子尺寸固定为原始大小（像素游戏不缩放，否则颗粒变粗），
        /// 各档只改焦点与棋子显隐；主体占比由该档可见高自然决定。
        ///
        /// 舞台坐标：宝石台顶 y=0.95，金堆（平躺锭 + 金币落定）顶约 y=1.5，
        /// 红棋站台面右后（y 1.20–3.23），蓝棋站台面左前（y 1.20–3.23）。
        /// </summary>
        static readonly Shot[] Shots =
        {
            // 特写裁切：相机仍是游戏那套（正交、30° 俯角），可见高按档位收近，
            // 一块艺术像素在成图里仍是 pixelScale×pixelScale 个海报像素——像素块大小不变，
            // 只是世界采样更细（高清特写）。
            new Shot { Name = "header",   Width = 920,  Height = 430,  FrameHeight = 5.9722f,  PixelScale = 2,
                       Focus = new Vector3(0f, 1.90f, 0f), ShowRed = true,  ShowBlue = true },
            new Shot { Name = "main",     Width = 1232, Height = 706,  FrameHeight = 4.9028f,  PixelScale = 4,
                       Focus = new Vector3(0f, 1.90f, 0f), ShowRed = true,  ShowBlue = true },
            new Shot { Name = "small",    Width = 462,  Height = 174,  FrameHeight = 2.4167f,  PixelScale = 2,
                       Focus = new Vector3(2.38f, 2.13f, -0.89f), ShowRed = false, ShowBlue = true },
            new Shot { Name = "vertical", Width = 748,  Height = 896,  FrameHeight = 4.9778f,  PixelScale = 5,
                       Focus = new Vector3(0f, 2.00f, 0f), ShowRed = true,  ShowBlue = true },
            new Shot { Name = "library",  Width = 600,  Height = 900,  FrameHeight = 5.0000f,  PixelScale = 5,
                       Focus = new Vector3(0f, 2.00f, 0f), ShowRed = true,  ShowBlue = false },
            // hero 的硬约束是官方 860×380 安全区：岛要整个落进去，取画幅 17.2m；
            // 焦点上移到安全区中心（参考库英雄档多为风景，不追求主体占高）。
            new Shot { Name = "hero",     Width = 3840, Height = 1240, FrameHeight = 17.2222f, PixelScale = 2,
                       Focus = new Vector3(0f, 1.33f, 0f), ShowRed = true,  ShowBlue = true },
        };

        static Camera s_Camera;
        static PixelartCameraRig s_Rig;
        static RenderTexture s_Target;
        static GameObject s_Red;
        static GameObject s_Title;
        static bool s_LogoDone;
        static float s_TitleNaturalWidth;
        static float s_TitleNaturalHeight;
        static GameObject s_Blue;
        static int s_Index = -1;
        static int s_Settle;
        static string s_ProjectRoot;
        static bool s_Tinted;
        static bool s_PiecesFrozen;
        static bool s_Settled;
        static Vector3 s_RedHome;
        static Quaternion s_RedHomeRot;
        static Vector3 s_BlueHome;
        static Quaternion s_BlueHomeRot;

        /// <summary>金属锭/金币/宝石落定的 Play 时长（秒）：锭从层高落下 + 硬币从堆顶落定。</summary>
        const float SettleSeconds = 4.5f;

        static bool Armed => SessionState.GetBool(ArmedKey, false);
        static bool UnitMode => SessionState.GetBool(UnitKey, false);

        static PosterCapture()
        {
            if (Armed)
                EditorApplication.update += Tick;
        }

        [MenuItem("CheckersBrawl/海报/停止播放")]
        public static void StopPlayFromMenu()
        {
            EditorApplication.isPlaying = false;
        }

        /// <summary>无头入口（带图形设备）。</summary>
        public static void CaptureHeadless()
        {
            if (Armed)
                return;
            Start(false);
        }

        /// <summary>一次启动完成「重建摄影场景 → 进 Play 出全套图」，命令行调这个。</summary>
        public static void BuildAndCaptureHeadless()
        {
            if (Armed)
                return;
            if (!PosterStudioSetup.Build())
            {
                Debug.LogError("[PosterCapture] 摄影场景重建失败，未出图。");
                EditorApplication.Exit(1);
                return;
            }
            Start(false);
        }

        [MenuItem("CheckersBrawl/海报/出全套图（进 Play）")]
        public static void CaptureFromMenu()
        {
            if (Armed)
                return;
            Start(false);
        }

        [MenuItem("CheckersBrawl/海报/出红色单位头像")]
        public static void CaptureRedUnitFromMenu()
        {
            if (Armed)
                return;
            Start(true);
        }

        /// <summary>无头入口（带图形设备）：只出红色单位头像档。</summary>
        public static void CaptureRedUnitHeadless()
        {
            if (Armed)
                return;
            Start(true);
        }

        static void Start(bool unitMode)
        {
            s_ProjectRoot = Directory.GetParent(Application.dataPath).Parent.FullName;
            s_Index = -1;
            SessionState.SetBool(ArmedKey, true);
            SessionState.SetBool(UnitKey, unitMode);

            EditorSceneManager.OpenScene(PosterStudioSetup.ScenePath, OpenSceneMode.Single);
            EditorApplication.isPlaying = true;
            EditorApplication.update += Tick;
            Debug.Log("[PosterCapture] 已武装："
                + (unitMode ? "只出红色单位头像" : "进 Play 后逐档出图")
                + " → " + Path.Combine(s_ProjectRoot, OutputRelative));
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying)
                return;

            // 域重载会清空静态字段：项目根即便在进 Play 前算过，这里也要能重算，
            // 否则 Path.Combine 收到 null（首个版本就崩在这）。
            if (string.IsNullOrEmpty(s_ProjectRoot))
                s_ProjectRoot = Directory.GetParent(Application.dataPath).Parent.FullName;

            if (s_Camera == null)
            {
                s_Camera = Camera.main;
                if (s_Camera == null)
                    return;
                s_Rig = s_Camera.GetComponent<PixelartCameraRig>();
                if (s_Rig == null)
                {
                    Debug.LogError("[PosterCapture] 摄影场景主相机上没有 PixelartCameraRig。");
                    Abort();
                    return;
                }
                // 可见高度由每档的 FrameHeight 定（跨图比例尺），不走「画布高 × 1/36」的反推。
                s_Rig.deriveOrthographicSize = false;
            }

            // 等 rig 完成第一轮画布下发。
            if (s_Rig.RenderWidth <= 0)
                return;

            // MaterialPropertyBlock 不随场景序列化：编辑态设的阵营色一存一载就丢，
            // 必须在运行时重新上色（这里做，早于第一档出图）。
            if (!s_Tinted)
            {
                ApplyPieceTints();
                s_Tinted = true;
            }

            // 棋子带 Rigidbody，进 Play 就会被重力往下拽；首帧冻结并记下原始摆位，
            // 之后每档按原位复位（摄影场景是静态摆拍，棋子不该动）。
            if (!s_PiecesFrozen)
            {
                FreezePiece(ref s_Red, ref s_RedHome, ref s_RedHomeRot, "Piece_Red");
                FreezePiece(ref s_Blue, ref s_BlueHome, ref s_BlueHomeRot, "Piece_Blue");
                s_PiecesFrozen = true;
            }

            // 金币/宝石带刚体，进 Play 后靠真物理落到金堆上：等沉降完再冻结、再按落定面放棋子。
            if (!s_Settled)
            {
                if (Time.timeSinceLevelLoad < SettleSeconds)
                    return;
                SettleProps();
                s_Settled = true;
            }

            if (UnitMode)
            {
                CaptureUnit();
                return;
            }

            if (s_Index < 0)
                s_Index = 0;

            if (s_Index >= Shots.Length)
            {
                if (!s_LogoDone)
                {
                    s_LogoDone = true;
                    CaptureTitleLogo();
                    CaptureTitleDebug();
                }
                Finish();
                return;
            }

            Shot shot = Shots[s_Index];
            if (s_Target == null || s_Target.width != shot.Width || s_Target.height != shot.Height)
            {
                if (s_Target != null)
                {
                    s_Camera.targetTexture = null;
                    s_Target.Release();
                }
                ApplyShot(shot);
                s_Target = new RenderTexture(shot.Width, shot.Height, 24, RenderTextureFormat.ARGB32);
                s_Camera.targetTexture = s_Target;
                s_Settle = SettleFrames;
                return;
            }

            if (s_Settle-- > 0)
                return;

            var texture = new Texture2D(shot.Width, shot.Height, TextureFormat.RGB24, false);
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = s_Target;
            texture.ReadPixels(new Rect(0, 0, shot.Width, shot.Height), 0, 0);
            texture.Apply();
            RenderTexture.active = previous;

            string folder = Path.Combine(s_ProjectRoot, OutputRelative);
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, shot.Name + ".png");
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);

            Debug.Log("[PosterCapture] " + shot.Name + " " + shot.Width + "x" + shot.Height
                + "（画布 " + s_Rig.RenderWidth + "x" + s_Rig.RenderHeight + "）→ " + path);
            Debug.Log("[PosterCapture] " + shot.Name + " 诊断 ortho=" + s_Camera.orthographicSize.ToString("F3")
                + " aspect=" + s_Camera.aspect.ToString("F2")
                + " cam=" + s_Camera.transform.position.ToString("F2")
                + " rot=" + s_Camera.transform.rotation.eulerAngles.ToString("F1")
                + " focus投影=" + s_Camera.WorldToScreenPoint(shot.Focus).ToString("F0")
                + " 红世界=" + (s_Red != null ? s_Red.transform.position.ToString("F2") : "-")
                + " 蓝世界=" + (s_Blue != null ? s_Blue.transform.position.ToString("F2") : "-")
                + " 红投影=" + (s_Red != null && s_Red.activeSelf
                    ? s_Camera.WorldToScreenPoint(s_Red.transform.position).ToString("F0") : "-")
                + " 蓝投影=" + (s_Blue != null && s_Blue.activeSelf
                    ? s_Camera.WorldToScreenPoint(s_Blue.transform.position).ToString("F0") : "-"));

            s_Index++;
            s_Settle = SettleFrames;
        }

        /// <summary>
        /// 红色单位头像档：只留红棋，关掉蓝棋/标题/金堆/小宝石/宝石台/云海与近景云团，
        /// 按模型包围盒把相机收到 2.67m 可见高（960² / k=10，画布 96²，
        /// 仍锁 1 艺术像素 = 1/36m）。红棋根旋转重置为直立，避免沿用海报棋子的斜插姿势。
        /// </summary>
        static void CaptureUnit()
        {
            if (s_Red == null)
                s_Red = GameObject.Find("Piece_Red");
            if (s_Red == null)
            {
                Debug.LogError("[PosterCapture] 找不到 Piece_Red，无法出单位头像。");
                Abort();
                return;
            }
            if (s_Blue == null)
                s_Blue = GameObject.Find("Piece_Blue");
            if (s_Title == null)
                s_Title = GameObject.Find("PosterTitle");

            if (s_Blue != null)
                s_Blue.SetActive(false);
            if (s_Title != null)
                s_Title.SetActive(false);
            // 近景金锭/宝石/金币/台面/云海都会抢主体；头像只留单位与天空，后期再加海报底。
            GameObject treasure = GameObject.Find("TreasureProps");
            if (treasure != null)
                treasure.SetActive(false);
            GameObject tinyGems = GameObject.Find("TinyGems");
            if (tinyGems != null)
                tinyGems.SetActive(false);
            GameObject gemSlab = GameObject.Find("GemSlab");
            if (gemSlab != null)
                gemSlab.SetActive(false);
            GameObject cloudSea = GameObject.Find("CloudSea");
            if (cloudSea != null)
                cloudSea.SetActive(false);
            foreach (GameObject root in UnityEngine.SceneManagement.SceneManager.GetActiveScene()
                         .GetRootGameObjects())
            {
                if (root.name == "BackdropClouds")
                    root.SetActive(false);
            }
            if (!s_Red.activeSelf)
                s_Red.SetActive(true);
            RestorePiece(s_Red, s_RedHome, s_RedHomeRot);
            // 摄影场景里的棋子是 (18,12,-10) 的斜插姿势；单位头像要直立，
            // 重置根旋转并同步 home 旋转，避免 ApplyShot 又把它摆回去。
            s_RedHomeRot = Quaternion.identity;
            s_Red.transform.rotation = Quaternion.identity;

            Bounds bounds = MeasureBounds(s_Red);
            var shot = new Shot
            {
                Name = "red-unit",
                Width = 960,
                Height = 960,
                // 960 / 10 = 96 画布；96 / 36 = 2.6667m 可见高。
                FrameHeight = 960f / 10f / 36f,
                PixelScale = 10,
                Focus = bounds.center,
                ShowRed = true,
                ShowBlue = false,
            };

            if (s_Target == null)
            {
                ApplyShot(shot);
                // ApplyShot 里的 PlaceTitle 对未知档名不动作，这里显式关掉标题。
                if (s_Title != null)
                    s_Title.SetActive(false);
                s_Target = new RenderTexture(shot.Width, shot.Height, 24, RenderTextureFormat.ARGB32);
                s_Camera.targetTexture = s_Target;
                s_Settle = SettleFrames;
                return;
            }

            if (s_Settle-- > 0)
                return;

            var texture = new Texture2D(shot.Width, shot.Height, TextureFormat.RGB24, false);
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = s_Target;
            texture.ReadPixels(new Rect(0, 0, shot.Width, shot.Height), 0, 0);
            texture.Apply();
            RenderTexture.active = previous;

            string folder = Path.Combine(s_ProjectRoot, "temp/poster/unit-red");
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, "red-unit-poster.png");
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);

            Debug.Log("[PosterCapture] red-unit " + shot.Width + "x" + shot.Height
                + "（画布 " + s_Rig.RenderWidth + "x" + s_Rig.RenderHeight + "）→ " + path
                + " focus=" + shot.Focus.ToString("F2")
                + " ortho=" + s_Camera.orthographicSize.ToString("F3"));
            FinishUnit();
        }

        static void FinishUnit()
        {
            Debug.Log("[PosterCapture] 红色单位头像完成");
            Cleanup();
            if (Application.isBatchMode)
                EditorApplication.Exit(0);
        }

        /// <summary>按档位设置相机机位与棋子显隐，实现每档独立构图。</summary>
        static void ApplyShot(Shot shot)
        {
            Vector3 offset = CameraFraming.OffsetDirectionForPitch(CameraFraming.BasePitchDegrees)
                * CameraFraming.BaseDistance;
            s_Camera.transform.position = shot.Focus + offset;
            s_Camera.transform.rotation = Quaternion.LookRotation(-offset.normalized, Vector3.up);
            // 可见高度逐档指定（跨图比例尺对齐参考库）；rig 已关掉画布反推，不再覆盖。
            s_Camera.orthographicSize = shot.FrameHeight * 0.5f;
            // 艺术画布密度锁回游戏内 1/36m：画布 = RT ÷ k，画布高 × 36 = 可见米数（各档常量
            // 即按此反解）。放大是镜头裁切——像素块变大，不是把相机推近把世界采样变细。
            PixelScaleState.Unit = shot.PixelScale;
            if (s_Rig != null)
                s_Rig.pixelScale = shot.PixelScale;

            // 缓存引用：SetActive(false) 后 GameObject.Find 找不到，下一档就恢复不了。
            if (s_Red == null)
                s_Red = GameObject.Find("Piece_Red");
            if (s_Blue == null)
                s_Blue = GameObject.Find("Piece_Blue");

            // 摆位单源在 PosterStudioSetup（场景里已经摆好），这里只按档位显隐；
            // 同时把可能被物理拽走的棋子复位到首帧记下的原位。
            SetPieceVisible(s_Red, shot.ShowRed);
            SetPieceVisible(s_Blue, shot.ShowBlue);
            RestorePiece(s_Red, s_RedHome, s_RedHomeRot);
            RestorePiece(s_Blue, s_BlueHome, s_BlueHomeRot);
            PlaceTitle(shot);
        }

        /// <summary>
        /// 金币垒字标题：场景里的 PosterTitle 是真实金币网格，逐档摆到相机前 2m 的
        /// 画面坐标上（正交下距离不改大小），hero 档整件关掉（Steam hero 不出字）。
        /// </summary>
        static void PlaceTitle(Shot shot)
        {
            if (s_Title == null)
                s_Title = GameObject.Find("PosterTitle");
            if (s_Title == null)
                return;

            if (shot.Name == "hero")
            {
                s_Title.SetActive(false);
                return;
            }
            s_Title.SetActive(true);

            float widthFrac, xFrac, yFrac;
            bool centered;
            switch (shot.Name)
            {
                case "header":
                    widthFrac = 0.54f; xFrac = 0.015f; yFrac = 0.028f; centered = false;
                    break;
                case "main":
                    widthFrac = 0.50f; xFrac = 0.012f; yFrac = 0.020f; centered = false;
                    break;
                case "small":
                    widthFrac = 0.52f; xFrac = 0.015f; yFrac = 0.035f; centered = false;
                    break;
                case "vertical":
                    widthFrac = 0.74f; xFrac = 0f; yFrac = 0.027f; centered = true;
                    break;
                case "library":
                    widthFrac = 0.84f; xFrac = 0f; yFrac = 0.027f; centered = true;
                    break;
                default:
                    return;
            }

            float pxPerMeter = shot.Height / shot.FrameHeight;
            // 静态字段在进 Play 的域重载后会归零，标题自然尺寸从场景里的渲染包围盒量。
            if (s_TitleNaturalWidth <= 0f)
                MeasureTitle();

            // 标题按海报像素反推：先定占多少像素（美观），再反解世界尺寸/缩放。
            // 吸附栅格 = 艺术画布像素块（pixelScale 个海报像素）：字的边沿落在渲染像素
            // 边界上，不被降采样量化到半格。
            int grid = Mathf.Max(1, shot.PixelScale);
            int targetPx = Mathf.Max(grid,
                Mathf.RoundToInt(widthFrac * shot.Width / grid) * grid);
            float worldWidth = targetPx / pxPerMeter;
            float scale = worldWidth / Mathf.Max(s_TitleNaturalWidth, 1e-4f);
            float worldHeight = s_TitleNaturalHeight * scale;
            float cx = centered ? 0.5f : xFrac + widthFrac * 0.5f;
            float cy = yFrac + worldHeight * pxPerMeter / shot.Height * 0.5f;
            // 左右边沿与上下落点都吸附到像素块边界。
            float leftPx = Mathf.Round((cx * shot.Width - targetPx * 0.5f) / grid) * grid;
            float centerPxX = leftPx + targetPx * 0.5f;
            float centerPxY = Mathf.Round(cy * shot.Height / grid) * grid;
            float visibleWidth = shot.FrameHeight * shot.Width / shot.Height;

            Transform cam = s_Camera.transform;
            Vector3 position = cam.position + cam.forward * 2f
                + cam.right * ((centerPxX / shot.Width - 0.5f) * visibleWidth)
                + cam.up * ((0.5f - centerPxY / shot.Height) * shot.FrameHeight);
            s_Title.transform.position = position;
            s_Title.transform.rotation = cam.rotation;
            s_Title.transform.localScale = Vector3.one * scale;

            Debug.Log("[PosterCapture] " + shot.Name + " 标题占位 " + targetPx + "×"
                + Mathf.RoundToInt(worldHeight * pxPerMeter) + "px 落点像素 ("
                + centerPxX + "," + centerPxY + ")");
        }

        /// <summary>量标题墙的自然尺寸（世界米）：金币/背板的渲染包围盒。</summary>
        static void MeasureTitle()
        {
            Renderer[] renderers = s_Title.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0)
            {
                s_TitleNaturalWidth = 1f;
                s_TitleNaturalHeight = 1f;
                return;
            }
            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
                bounds.Encapsulate(renderers[i].bounds);
            s_TitleNaturalWidth = bounds.size.x;
            s_TitleNaturalHeight = bounds.size.y;
            Debug.Log("[PosterCapture] 标题墙自然尺寸 " + bounds.size.ToString("F2"));
        }

        static void FreezePiece(ref GameObject piece, ref Vector3 home, ref Quaternion homeRot,
            string name)
        {
            if (piece == null)
                piece = GameObject.Find(name);
            if (piece == null)
            {
                Debug.LogWarning("[PosterCapture] 找不到棋子 " + name);
                return;
            }

            home = piece.transform.position;
            homeRot = piece.transform.rotation;
            foreach (Rigidbody body in piece.GetComponentsInChildren<Rigidbody>(true))
            {
                body.useGravity = false;
                body.isKinematic = true;
                body.velocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
        }

        static void RestorePiece(GameObject piece, Vector3 home, Quaternion homeRot)
        {
            if (piece == null || !piece.activeSelf)
                return;
            piece.transform.SetPositionAndRotation(home, homeRot);
        }

        /// <summary>
        /// 物理落定收口：冻结全部道具、删掉滚下台面的、按落定面重新放棋子并清出脚位。
        /// 金币/宝石是带刚体出生的（参考摆法同款），真物理解算出来的堆面才没有穿模。
        /// </summary>
        static void SettleProps()
        {
            foreach (Rigidbody body in Object.FindObjectsOfType<Rigidbody>())
            {
                if (body == null)
                    continue;
                body.velocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
                body.isKinematic = true;
            }

            // 滚下台面的道具删掉（台面下面就是海，留着会悬空或掉出画面）。
            foreach (Transform t in Object.FindObjectsOfType<Transform>())
            {
                if (t == null || !IsProp(t) || t.position.y >= PosterStudioSetup.StageY - 0.15f)
                    continue;
                Object.DestroyImmediate(t.gameObject);
            }

            int kept = 0;
            foreach (Transform t in Object.FindObjectsOfType<Transform>())
            {
                if (t != null && IsProp(t))
                    kept++;
            }
            Debug.Log("[PosterCapture] 落定完成：台面以上保留道具 " + kept + " 件");

            PlacePieceOnSettledSurface(s_Red, ref s_RedHome);
            PlacePieceOnSettledSurface(s_Blue, ref s_BlueHome);
        }

        static bool IsProp(Transform t)
        {
            string name = t.name;
            return name.StartsWith("Coin_")
                || name.StartsWith("TinyGem_")
                || name.StartsWith("GoldIngot_")
                || name.StartsWith("IronIngot_")
                || name.StartsWith("SpillIngot_")
                || name.StartsWith("FlyingIngot_");
        }

        /// <summary>按棋子脚下的落定面抬脚，并把 0.42m（身体半径 0.3m + 余量）内的道具清走。</summary>
        static void PlacePieceOnSettledSurface(GameObject piece, ref Vector3 home)
        {
            if (piece == null)
                return;
            Vector3 p = piece.transform.position;

            foreach (Transform t in Object.FindObjectsOfType<Transform>())
            {
                if (t == null || !IsProp(t))
                    continue;
                Vector2 delta = new Vector2(t.position.x - p.x, t.position.z - p.z);
                if (delta.sqrMagnitude < 0.42f * 0.42f)
                    Object.DestroyImmediate(t.gameObject);
            }

            float surfaceY = PosterStudioSetup.StageY;
            if (Physics.Raycast(new Vector3(p.x, 10f, p.z), Vector3.down, out RaycastHit hit, 20f)
                && hit.point.y > PosterStudioSetup.StageY - 0.05f && hit.point.y < 3f)
            {
                surfaceY = hit.point.y;
            }

            home = new Vector3(p.x, surfaceY + PosterStudioSetup.PieceFootOffset, p.z);
            piece.transform.position = home;
            Debug.Log("[PosterCapture] " + piece.name + " 落定面 y=" + surfaceY.ToString("F2")
                + " → 根 y=" + home.y.ToString("F2"));
        }

        /// <summary>棋子显隐。不动 localScale——Crew 预制体根缩放 0.5 就是游戏内原始单位。</summary>
        static void SetPieceVisible(GameObject piece, bool show)
        {
            if (piece == null)
            {
                Debug.LogWarning("[PosterCapture] 找不到棋子对象");
                return;
            }
            piece.SetActive(show);
        }

        static void ApplyPieceTints()
        {
            TintBody("Piece_Red", new Color(1.000f, 0.228f, 0.161f, 1f));
            TintBody("Piece_Blue", new Color(0.200f, 0.400f, 1.000f, 1f));
        }

        static void TintBody(string pieceName, Color tint)
        {
            GameObject piece = GameObject.Find(pieceName);
            if (piece == null)
            {
                Debug.LogWarning("[PosterCapture] 场景里找不到 " + pieceName);
                return;
            }

            int tinted = 0;
            foreach (Renderer renderer in piece.GetComponentsInChildren<Renderer>(true))
            {
                if (!renderer.name.Contains("Body"))
                    continue;
                var block = new MaterialPropertyBlock();
                renderer.GetPropertyBlock(block);
                block.SetColor(MaterialProps.BaseColor, tint);
                renderer.SetPropertyBlock(block);
                tinted++;
            }
            Debug.Log("[PosterCapture] " + pieceName + " 上色 " + tinted + " 个 Body renderer → " + tint);
        }

        /// <summary>
        /// 透明标题字（Steam 库封面 logo 用）：只留 PosterTitle，相机贴到字前，分别以
        /// 品红底（键化兜底）和全透明底各渲一张。URP 的后处理可能把 alpha 写回 1，
        /// 所以以品红底那张为准、透明那张作对照；键化在 tools/poster/logo.py。
        /// </summary>
        static void CaptureTitleLogo()
        {
            if (s_Title == null)
                s_Title = GameObject.Find("PosterTitle");
            if (s_Title == null)
            {
                Debug.LogWarning("[PosterCapture] 找不到 PosterTitle，跳过标题字出图");
                return;
            }
            s_Title.SetActive(true);

            var hidden = new List<GameObject>();
            foreach (GameObject root in s_Title.scene.GetRootGameObjects())
            {
                if (root != s_Title && root.activeSelf)
                {
                    root.SetActive(false);
                    hidden.Add(root);
                }
            }

            if (s_Rig != null)
                s_Rig.enabled = false;

            TitleMaskExtents(out Vector3 center, out float worldWidth, out float worldHeight);
            const int width = 1440;
            const int height = 480;
            Transform title = s_Title.transform;
            Transform cam = s_Camera.transform;
            cam.rotation = Quaternion.LookRotation(title.forward, title.up);
            cam.position = center - title.forward * 5f;
            float ortho = Mathf.Max(worldHeight * 0.62f,
                worldWidth * 0.56f / ((float)width / height));
            s_Camera.orthographic = true;
            s_Camera.orthographicSize = ortho;
            s_Camera.aspect = (float)width / height;
            s_Camera.clearFlags = CameraClearFlags.SolidColor;

            string folder = Path.Combine(s_ProjectRoot, OutputRelative);
            Directory.CreateDirectory(folder);
            RenderOnce(width, height, new Color(1f, 0f, 1f, 1f), Path.Combine(folder, "title-logo-src.png"));

            foreach (GameObject root in hidden)
                root.SetActive(true);
        }

        static void RenderOnce(int width, int height, Color clear, string path)
        {
            s_Camera.backgroundColor = clear;
            var target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            s_Camera.targetTexture = target;
            s_Camera.Render();
            var texture = new Texture2D(width, height, TextureFormat.RGB24, false);
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = target;
            texture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            texture.Apply();
            RenderTexture.active = previous;
            s_Camera.targetTexture = null;
            target.Release();
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            Debug.Log("[PosterCapture] 标题字 " + width + "x" + height + " → " + path);
        }

        /// <summary>
        /// 字格的世界尺寸（宽 × 高）。取景按字格而不是渲染件包围盒——
        /// 包围盒会随标题逐档缩放/摆位变化，曾把库封面 logo 两端的币塔切掉。
        /// </summary>
        static void TitleMaskExtents(out Vector3 center, out float worldWidth, out float worldHeight)
        {
            Transform title = s_Title.transform;
            if (!PosterStudioSetup.TryGetTitleExtents(out float minX, out float minY,
                    out float maxX, out float maxY))
            {
                minX = -3.45f;
                minY = -0.81f;
                maxX = 3.45f;
                maxY = 0.81f;
            }
            Vector3 low = title.TransformPoint(new Vector3(minX, minY, 0f));
            Vector3 high = title.TransformPoint(new Vector3(maxX, maxY, 0f));
            center = (low + high) * 0.5f;
            worldWidth = Mathf.Abs(Vector3.Dot(high - low, title.right));
            worldHeight = Mathf.Abs(Vector3.Dot(high - low, title.up));
        }

        /// <summary>标题装置的诊断视角（正视 / 3/4 / 侧视 / 俯视），灰底，只给设计和排错看。</summary>
        static void CaptureTitleDebug()
        {
            if (s_Title == null)
                s_Title = GameObject.Find("PosterTitle");
            if (s_Title == null)
                return;
            s_Title.SetActive(true);
            if (s_Rig != null)
                s_Rig.enabled = false;

            TitleMaskExtents(out Vector3 center, out float worldWidth, out float worldHeight);
            const int width = 1280;
            const int height = 720;
            float aspect = (float)width / height;
            float ortho = Mathf.Max(worldHeight * 0.62f, worldWidth * 0.56f / aspect);
            Transform title = s_Title.transform;
            Vector3 forward = title.forward;
            Vector3 up = title.up;
            Vector3 right = title.right;

            string folder = Path.Combine(s_ProjectRoot, OutputRelative);
            Directory.CreateDirectory(folder);
            Color background = new Color(0.16f, 0.18f, 0.22f, 1f);
            RenderDebug(width, height, "front", center - forward * 20f,
                Quaternion.LookRotation(forward, up), ortho, background);
            Vector3 diag = (Quaternion.AngleAxis(-32f, up) * -forward + up * 0.35f).normalized;
            RenderDebug(width, height, "34", center + diag * 20f,
                Quaternion.LookRotation(-diag, up), ortho, background);
            RenderDebug(width, height, "side", center + right * 20f,
                Quaternion.LookRotation(-right, up), ortho, background);
            Vector3 top = (up * 1.2f - forward * 0.9f).normalized;
            RenderDebug(width, height, "top", center + top * 20f,
                Quaternion.LookRotation(-top, forward), ortho, background);
        }

        static void RenderDebug(int width, int height, string name, Vector3 position,
            Quaternion rotation, float ortho, Color background)
        {
            s_Camera.transform.position = position;
            s_Camera.transform.rotation = rotation;
            s_Camera.orthographic = true;
            s_Camera.orthographicSize = ortho;
            s_Camera.aspect = (float)width / height;
            s_Camera.clearFlags = CameraClearFlags.SolidColor;
            s_Camera.backgroundColor = background;
            string folder = Path.Combine(s_ProjectRoot, OutputRelative);
            RenderOnce(width, height, background, Path.Combine(folder, "title-debug-" + name + ".png"));
        }

        /// <summary>
        /// 剪影重合度：把标题单独渲到黑底，按字模的格网逐格采样覆盖率，
        /// 报「漏格（该有东西却是空的）/ 溢出（字外多出东西）/ 逐字覆盖率」。
        /// 特殊材料（宝石、云、棋子、锭）坏掉时会在这里立刻暴露，不靠肉眼抓。
        /// </summary>
        static void CaptureTitleSilhouette()
        {
            if (s_Title == null)
                s_Title = GameObject.Find("PosterTitle");
            if (s_Title == null)
                return;

            string maskPath = Path.Combine(Application.dataPath, "Editor/PosterTitleMask.txt");
            if (!File.Exists(maskPath))
                return;
            string[] rows = File.ReadAllLines(maskPath);
            int height = rows.Length;
            int width = 0;
            for (int i = 0; i < rows.Length; i++)
                width = Mathf.Max(width, rows[i].Length);
            if (width == 0 || height == 0)
                return;

            var hidden = new List<GameObject>();
            foreach (GameObject root in s_Title.scene.GetRootGameObjects())
            {
                if (root != s_Title && root.activeSelf)
                {
                    root.SetActive(false);
                    hidden.Add(root);
                }
            }
            s_Title.SetActive(true);
            if (s_Rig != null)
                s_Rig.enabled = false;

            const int widthPx = 1280;
            const int heightPx = 720;
            float cell = PosterStudioSetup.TitleCellMeters;
            Transform title = s_Title.transform;
            Vector3 low = title.TransformPoint(new Vector3(-width * 0.5f * cell, -height * 0.5f * cell, 0f));
            Vector3 high = title.TransformPoint(new Vector3(width * 0.5f * cell, height * 0.5f * cell, 0f));
            Vector3 forward = title.forward;
            Vector3 up = title.up;
            Vector3 right = title.right;
            Vector3 center = (low + high) * 0.5f;
            float worldWidth = Mathf.Abs(Vector3.Dot(high - low, right));
            float worldHeight = Mathf.Abs(Vector3.Dot(high - low, up));
            float aspect = (float)widthPx / heightPx;

            s_Camera.transform.position = center - forward * 20f;
            s_Camera.transform.rotation = Quaternion.LookRotation(forward, up);
            s_Camera.orthographic = true;
            s_Camera.aspect = aspect;
            s_Camera.orthographicSize = Mathf.Max(worldHeight * 0.62f, worldWidth * 0.56f / aspect);
            s_Camera.clearFlags = CameraClearFlags.SolidColor;
            s_Camera.backgroundColor = Color.black;

            var target = new RenderTexture(widthPx, heightPx, 24, RenderTextureFormat.ARGB32);
            s_Camera.targetTexture = target;
            s_Camera.Render();
            var texture = new Texture2D(widthPx, heightPx, TextureFormat.RGB24, false);
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = target;
            texture.ReadPixels(new Rect(0, 0, widthPx, heightPx), 0, 0);
            texture.Apply();
            RenderTexture.active = previous;

            // 逐格采样（5×5）看覆盖率：targetTexture 仍挂着，WorldToScreenPoint 才按 1280×720 取像素。：格子中心落在字上与否，不靠整图 bbox 对齐。
            int missed = 0, covered = 0, total = 0, spill = 0;
            var perChar = new int[4];
            var perCharTotal = new int[4];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    bool want = x < rows[y].Length && rows[y][x] == '1';
                    Vector3 world = title.TransformPoint(new Vector3(
                        (x - width * 0.5f + 0.5f) * cell,
                        (height * 0.5f - y - 0.5f) * cell, 0f));
                    Vector3 screen = s_Camera.WorldToScreenPoint(world);
                    float coverage = 0f;
                    int hits = 0;
                    for (int sy = -2; sy <= 2; sy++)
                    {
                        for (int sx = -2; sx <= 2; sx++)
                        {
                            int px = Mathf.RoundToInt(screen.x + sx * 1.5f);
                            int py = Mathf.RoundToInt(screen.y + sy * 1.5f);
                            if (px < 0 || px >= widthPx || py < 0 || py >= heightPx)
                                continue;
                            Color c = texture.GetPixel(px, py);
                            if (c.r + c.g + c.b > 0.12f)
                                hits++;
                        }
                    }
                    coverage = hits / 25f;
                    if (want)
                    {
                        total++;
                        int ci = Mathf.Clamp(x / 20, 0, 3);
                        perCharTotal[ci]++;
                        if (coverage >= 0.5f)
                        {
                            covered++;
                            perChar[ci]++;
                        }
                        else
                        {
                            missed++;
                        }
                    }
                    else if (coverage >= 0.5f)
                    {
                        spill++;
                    }
                }
            }

            string folder = Path.Combine(s_ProjectRoot, OutputRelative);
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder, "title-silhouette.png"),
                texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            s_Camera.targetTexture = null;
            target.Release();

            Debug.Log("[PosterCapture] 标题剪影：覆盖 " + covered + "/" + total
                + " 格（" + (100f * covered / Mathf.Max(1, total)).ToString("F1") + "%），漏 "
                + missed + " 格，溢出 " + spill + " 格；逐字 "
                + perChar[0] + "/" + perCharTotal[0] + "、"
                + perChar[1] + "/" + perCharTotal[1] + "、"
                + perChar[2] + "/" + perCharTotal[2] + "、"
                + perChar[3] + "/" + perCharTotal[3]);

            foreach (GameObject root in hidden)
                root.SetActive(true);
        }

        static Bounds MeasureBounds(GameObject go)
        {
            Renderer[] renderers = go.GetComponentsInChildren<Renderer>(true);
            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
                bounds.Encapsulate(renderers[i].bounds);
            return bounds;
        }

        static void Finish()
        {
            Debug.Log("[PosterCapture] 全部完成：" + Shots.Length + " 档");
            Cleanup();
            if (Application.isBatchMode)
                EditorApplication.Exit(0);
        }

        static void Abort()
        {
            Cleanup();
            if (Application.isBatchMode)
                EditorApplication.Exit(1);
        }

        static void Cleanup()
        {
            if (s_Camera != null)
                s_Camera.targetTexture = null;
            if (s_Target != null)
            {
                s_Target.Release();
                s_Target = null;
            }
            SessionState.SetBool(ArmedKey, false);
            SessionState.SetBool(UnitKey, false);
            EditorApplication.update -= Tick;
            EditorApplication.isPlaying = false;
        }
    }
}
