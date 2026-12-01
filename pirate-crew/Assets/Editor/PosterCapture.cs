using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using PirateCrew.Battle;
using PirateCrew.Rendering.Pixelart;

namespace PirateCrew.EditorTools
{
    /// <summary>
    /// 摄影场景出图：进 Play 后逐档把主相机渲到不同尺寸的 RenderTexture，存 PNG。
    ///
    /// 【为什么多比例不用改渲染管线】<see cref="PixelartCameraRig.ComputeTargetSize"/>
    /// 以相机的 targetTexture 尺寸为像素目标反推艺术画布（RT ÷ pixelScale），正交 size
    /// 随画布高自动推导——所以每档只要换 RT 尺寸，颗粒恒为 1/36 米，构图由相机机位决定。
    ///
    /// 产物：仓库根 temp/poster/shots/*.png（gitignored）。入口：
    ///   Unity -batchmode -projectPath ... -executeMethod PirateCrew.EditorTools.PosterCapture.CaptureHeadless
    /// （出图必须带图形设备，不能加 -nographics）
    /// </summary>
    [InitializeOnLoad]
    public static class PosterCapture
    {
        const string ArmedKey = "PirateCrew.PosterCapture.Armed";
        const string OutputRelative = "temp/poster/shots";

        /// <summary>等 rig 把画布/正交 size 推到新 RT 上所需的帧数。</summary>
        const int SettleFrames = 6;

        struct Shot
        {
            public string Name;
            public int Width;
            public int Height;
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
        /// </summary>
        static readonly Shot[] Shots =
        {
            new Shot { Name = "header",   Width = 920,  Height = 430,
                       Focus = new Vector3(0f, 1.40f, 0f), ShowRed = true,  ShowBlue = true },
            new Shot { Name = "main",     Width = 1232, Height = 706,
                       Focus = new Vector3(0f, 1.70f, 0f), ShowRed = true,  ShowBlue = true },
            new Shot { Name = "small",    Width = 462,  Height = 174,
                       Focus = new Vector3(0f, 1.00f, 0.4f), ShowRed = true,  ShowBlue = false },
            new Shot { Name = "vertical", Width = 748,  Height = 896,
                       Focus = new Vector3(0f, 1.90f, 0f), ShowRed = true,  ShowBlue = true },
            new Shot { Name = "library",  Width = 600,  Height = 900,
                       Focus = new Vector3(0f, 1.60f, 0f), ShowRed = true,  ShowBlue = false },
            new Shot { Name = "hero",     Width = 3840, Height = 1240,
                       Focus = new Vector3(0f, 2.20f, 0f), ShowRed = true,  ShowBlue = true },
        };

        static Camera s_Camera;
        static PixelartCameraRig s_Rig;
        static RenderTexture s_Target;
        static GameObject s_Red;
        static GameObject s_Blue;
        static int s_Index = -1;
        static int s_Settle;
        static string s_ProjectRoot;
        static bool s_Tinted;

        static bool Armed => SessionState.GetBool(ArmedKey, false);

        static PosterCapture()
        {
            if (Armed)
                EditorApplication.update += Tick;
        }

        [MenuItem("PirateCrew/海报/停止播放")]
        public static void StopPlayFromMenu()
        {
            EditorApplication.isPlaying = false;
        }

        /// <summary>无头入口（带图形设备）。</summary>
        public static void CaptureHeadless()
        {
            if (Armed)
                return;
            Start();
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
            Start();
        }

        [MenuItem("PirateCrew/海报/出全套图（进 Play）")]
        public static void CaptureFromMenu()
        {
            if (Armed)
                return;
            Start();
        }

        static void Start()
        {
            s_ProjectRoot = Directory.GetParent(Application.dataPath).Parent.FullName;
            s_Index = -1;
            SessionState.SetBool(ArmedKey, true);

            EditorSceneManager.OpenScene(PosterStudioSetup.ScenePath, OpenSceneMode.Single);
            EditorApplication.isPlaying = true;
            EditorApplication.update += Tick;
            Debug.Log("[PosterCapture] 已武装：进 Play 后逐档出图 → " + Path.Combine(s_ProjectRoot, OutputRelative));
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

            if (s_Index < 0)
                s_Index = 0;

            if (s_Index >= Shots.Length)
            {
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

            s_Index++;
            s_Settle = SettleFrames;
        }

        /// <summary>按档位设置相机机位与棋子显隐，实现每档独立构图。</summary>
        static void ApplyShot(Shot shot)
        {
            Vector3 offset = CameraFraming.OffsetDirectionForPitch(CameraFraming.BasePitchDegrees)
                * CameraFraming.BaseDistance;
            s_Camera.transform.position = shot.Focus + offset;
            s_Camera.transform.rotation = Quaternion.LookRotation(-offset.normalized, Vector3.up);

            // 缓存引用：SetActive(false) 后 GameObject.Find 找不到，下一档就恢复不了。
            if (s_Red == null)
                s_Red = GameObject.Find("Piece_Red");
            if (s_Blue == null)
                s_Blue = GameObject.Find("Piece_Blue");

            ApplyPiece(s_Red, shot.ShowRed, -1.0f, 0.5f);
            ApplyPiece(s_Blue, shot.ShowBlue, 1.25f, -0.4f);
        }

        /// <summary>棋子显隐/定位。尺寸固定为原始大小——像素游戏缩放会改变颗粒精度。</summary>
        static void ApplyPiece(GameObject piece, bool show, float x, float z)
        {
            if (piece == null)
            {
                Debug.LogWarning("[PosterCapture] 找不到棋子对象");
                return;
            }
            piece.SetActive(show);
            if (!show)
                return;
            piece.transform.localScale = Vector3.one;
            piece.transform.position = new Vector3(x, 0.51f, z);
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
                block.SetColor("_BaseColor", tint);
                renderer.SetPropertyBlock(block);
                tinted++;
            }
            Debug.Log("[PosterCapture] " + pieceName + " 上色 " + tinted + " 个 Body renderer → " + tint);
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
            EditorApplication.update -= Tick;
            EditorApplication.isPlaying = false;
        }
    }
}
