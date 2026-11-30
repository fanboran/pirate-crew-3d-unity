using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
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
            /// <summary>该档的棋子缩放：可见高 = 画布高/36，小档必须缩棋子否则裁顶。</summary>
            public float PieceScale;
        }

        /// <summary>Steam 资产表（顺序即出图顺序）。PieceScale 按「棋子约占画面 1/3~3/4」配。</summary>
        static readonly Shot[] Shots =
        {
            new Shot { Name = "header",   Width = 920,  Height = 430,  PieceScale = 0.60f },
            new Shot { Name = "main",     Width = 1232, Height = 706,  PieceScale = 0.80f },
            new Shot { Name = "small",    Width = 462,  Height = 174,  PieceScale = 0.45f },
            new Shot { Name = "vertical", Width = 748,  Height = 896,  PieceScale = 1.00f },
            new Shot { Name = "library",  Width = 600,  Height = 900,  PieceScale = 1.00f },
            new Shot { Name = "hero",     Width = 3840, Height = 1240, PieceScale = 1.40f },
        };

        static Camera s_Camera;
        static PixelartCameraRig s_Rig;
        static RenderTexture s_Target;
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
                ApplyPieceScale(shot.PieceScale);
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

        /// <summary>按档位缩放棋子并保持脚底贴云台顶面（prefab 原点到底部 ≈ 0.51×scale）。</summary>
        static void ApplyPieceScale(float scale)
        {
            ScalePiece("Piece_Red", -1.4f, 0.45f, scale);
            ScalePiece("Piece_Blue", 1.4f, -0.45f, scale);
        }

        static void ScalePiece(string name, float x, float z, float scale)
        {
            GameObject piece = GameObject.Find(name);
            if (piece == null)
                return;
            piece.transform.localScale = Vector3.one * scale;
            piece.transform.position = new Vector3(x, 0.51f * scale, z);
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
