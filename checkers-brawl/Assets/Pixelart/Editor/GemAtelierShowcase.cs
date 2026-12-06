// ============================================================================
// GemAtelierShowcase.cs —— 宝石小工匠原版 diamond 的复刻出图。
//
// 数据来源（第一手，不重建）：
//   external/宝石小工匠_files/data/designs.json  → "standard" 73 面切工
//   external/宝石小工匠_files/data/profiles.json → "diamond"（ior 2.417 / dispersion .54）
//   external/宝石小工匠_files/shaders/diamond.glsl → PixelGemAtelier.shader
//
// 入口：
//   菜单 CheckersBrawl/Pixelart/宝石原版复刻出图
//   无头 -executeMethod CheckersBrawl.EditorTools.GemAtelierShowcase.Capture
//
// 出图走 Graphics.Blit，不经过 PostLine：原版 shader 自己完成背景、投影、
// 焦散、宝石与 31 级量化；低分辨率像素颗粒由外部最近邻放大。
// ============================================================================

using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using CheckersBrawl.Debugging;
using CheckersBrawl.Rendering;

namespace CheckersBrawl.EditorTools
{
    public static class GemAtelierShowcase
    {
        const string LogTag = "[GemAtelier]";
        const string ScenePath = "Assets/Scenes/Pixelart/GemAtelierShowcase.unity";
        const string MaterialPath = "Assets/Art/Materials/Crystal/GemAtelier_Diamond.mat";
        const string PlaneTexturePath = "Assets/Art/Materials/Crystal/GemAtelier_DiamondPlanes.asset";

        /// <summary>原作分辨率档：先按 720×1280 出原生图，再降采样到 240×427 放大。</summary>
        const int Width = 720;
        const int Height = 1280;

        /// <summary>designs.standard 的 73 个切面（法线 xyz + 平面距离 w）。</summary>
        static readonly Vector4[] StandardPlanes =
        {
            new Vector4(-0.1312982f, 0.7396311f, 0.6600808f, 0.8947107f),
            new Vector4(-0.3739057f, 0.7396311f, 0.5595895f, 0.8947107f),
            new Vector4(0.1312982f, 0.7396311f, 0.6600808f, 0.8947107f),
            new Vector4(-0.2194982f, 0.819152f, 0.5299155f, 0.8332281f),
            new Vector4(-0.1950903f, 0.0f, 0.9807853f, 0.9820609f),
            new Vector4(0.2194982f, 0.819152f, 0.5299155f, 0.8332281f),
            new Vector4(-0.5555702f, 0.0f, 0.8314696f, 0.9820609f),
            new Vector4(0.1950903f, 0.0f, 0.9807853f, 0.9820609f),
            new Vector4(-0.5595895f, 0.7396311f, 0.3739057f, 0.8947107f),
            new Vector4(0.3739057f, 0.7396311f, 0.5595895f, 0.8947107f),
            new Vector4(-0.0f, 0.9408808f, 0.3387379f, 0.7454469f),
            new Vector4(-0.2395239f, 0.9408808f, 0.2395239f, 0.7454469f),
            new Vector4(-0.5299155f, 0.819152f, 0.2194982f, 0.8332281f),
            new Vector4(-0.8314696f, 0.0f, 0.5555702f, 0.9820609f),
            new Vector4(0.2395239f, 0.9408808f, 0.2395239f, 0.7454469f),
            new Vector4(0.5555702f, 0.0f, 0.8314696f, 0.9820609f),
            new Vector4(-0.6600808f, 0.7396311f, 0.1312982f, 0.8947107f),
            new Vector4(0.5595895f, 0.7396311f, 0.3739057f, 0.8947107f),
            new Vector4(-0.3387379f, 0.9408808f, -0.0f, 0.7454469f),
            new Vector4(0.5299155f, 0.819152f, 0.2194982f, 0.8332281f),
            new Vector4(-0.0f, 1.0f, 0.0f, 0.5887889f),
            new Vector4(0.3387379f, 0.9408808f, 0.0f, 0.7454469f),
            new Vector4(-0.6600808f, 0.7396311f, -0.1312982f, 0.8947107f),
            new Vector4(0.6600808f, 0.7396311f, 0.1312982f, 0.8947107f),
            new Vector4(-0.9807853f, 0.0f, 0.1950903f, 0.9820609f),
            new Vector4(0.8314696f, 0.0f, 0.5555702f, 0.9820609f),
            new Vector4(-0.5299155f, 0.819152f, -0.2194982f, 0.8332281f),
            new Vector4(-0.2395239f, 0.9408808f, -0.2395239f, 0.7454469f),
            new Vector4(-0.1307937f, -0.7419758f, 0.6575446f, 0.4494435f),
            new Vector4(0.2395239f, 0.9408808f, -0.2395239f, 0.7454469f),
            new Vector4(-0.2510629f, -0.7547096f, 0.6061195f, 0.4443646f),
            new Vector4(-0.3724691f, -0.7419758f, 0.5574394f, 0.4494435f),
            new Vector4(0.1307937f, -0.7419758f, 0.6575446f, 0.4494435f),
            new Vector4(0.0f, 0.9408808f, -0.3387379f, 0.7454469f),
            new Vector4(-0.5595895f, 0.7396311f, -0.3739057f, 0.8947107f),
            new Vector4(0.6600808f, 0.7396311f, -0.1312982f, 0.8947107f),
            new Vector4(0.5299155f, 0.819152f, -0.2194982f, 0.8332281f),
            new Vector4(0.2510629f, -0.7547096f, 0.6061195f, 0.4443646f),
            new Vector4(-0.5574394f, -0.7419758f, 0.3724691f, 0.4494435f),
            new Vector4(0.3724691f, -0.7419758f, 0.5574394f, 0.4494435f),
            new Vector4(-0.9807853f, 0.0f, -0.1950903f, 0.9820609f),
            new Vector4(0.9807853f, 0.0f, 0.1950903f, 0.9820609f),
            new Vector4(-0.2194982f, 0.819152f, -0.5299155f, 0.8332281f),
            new Vector4(-0.6061195f, -0.7547096f, 0.2510629f, 0.4443646f),
            new Vector4(-0.3739057f, 0.7396311f, -0.5595895f, 0.8947107f),
            new Vector4(0.5595895f, 0.7396311f, -0.3739057f, 0.8947107f),
            new Vector4(0.2194982f, 0.819152f, -0.5299155f, 0.8332281f),
            new Vector4(-0.6575446f, -0.7419758f, 0.1307937f, 0.4494435f),
            new Vector4(0.5574394f, -0.7419758f, 0.3724691f, 0.4494435f),
            new Vector4(-0.1312982f, 0.7396311f, -0.6600808f, 0.8947107f),
            new Vector4(0.3739057f, 0.7396311f, -0.5595895f, 0.8947107f),
            new Vector4(0.1312982f, 0.7396311f, -0.6600808f, 0.8947107f),
            new Vector4(0.6061195f, -0.7547096f, 0.2510629f, 0.4443646f),
            new Vector4(-0.8314696f, 0.0f, -0.5555702f, 0.9820609f),
            new Vector4(0.9807853f, 0.0f, -0.1950903f, 0.9820609f),
            new Vector4(-0.6575446f, -0.7419758f, -0.1307937f, 0.4494435f),
            new Vector4(0.6575446f, -0.7419758f, 0.1307937f, 0.4494435f),
            new Vector4(-0.6061195f, -0.7547096f, -0.2510629f, 0.4443646f),
            new Vector4(-0.5574394f, -0.7419758f, -0.3724691f, 0.4494435f),
            new Vector4(0.6575446f, -0.7419758f, -0.1307937f, 0.4494435f),
            new Vector4(-0.5555702f, 0.0f, -0.8314696f, 0.9820609f),
            new Vector4(0.8314696f, 0.0f, -0.5555702f, 0.9820609f),
            new Vector4(0.6061195f, -0.7547096f, -0.2510629f, 0.4443646f),
            new Vector4(-0.3724691f, -0.7419758f, -0.5574394f, 0.4494435f),
            new Vector4(0.5574394f, -0.7419758f, -0.3724691f, 0.4494435f),
            new Vector4(-0.1950903f, 0.0f, -0.9807853f, 0.9820609f),
            new Vector4(0.5555702f, 0.0f, -0.8314696f, 0.9820609f),
            new Vector4(-0.2510629f, -0.7547096f, -0.6061195f, 0.4443646f),
            new Vector4(0.1950903f, 0.0f, -0.9807853f, 0.9820609f),
            new Vector4(-0.1307937f, -0.7419758f, -0.6575446f, 0.4494435f),
            new Vector4(0.3724691f, -0.7419758f, -0.5574394f, 0.4494435f),
            new Vector4(0.2510629f, -0.7547096f, -0.6061195f, 0.4443646f),
            new Vector4(0.1307937f, -0.7419758f, -0.6575446f, 0.4494435f),
        };

        static readonly Vector4 Axes = new Vector4(1.2144882f, 0.7141483f, 1.2144882f, 0f);

        [MenuItem("CheckersBrawl/Pixelart/宝石原版复刻场景")]
        public static void BuildShowcase()
        {
            Material material = CreateMaterial();
            if (material == null)
                return;

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var root = new GameObject("GemAtelierShowcase");

            var camGo = new GameObject("GemCamera");
            camGo.transform.SetParent(root.transform, false);
            camGo.transform.position = new Vector3(0f, 0f, -1f);
            var camera = camGo.AddComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = 0.5f;
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 10f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.863f, 0.855f, 0.843f, 1f);
            camGo.tag = "MainCamera";

            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "GemFullscreenQuad";
            Object.DestroyImmediate(quad.GetComponent<Collider>());
            quad.transform.SetParent(root.transform, false);
            quad.transform.position = new Vector3(0f, 0f, 0.5f);
            quad.transform.localScale = new Vector3(20f, 20f, 1f);
            var quadRenderer = quad.GetComponent<MeshRenderer>();
            quadRenderer.sharedMaterial = material;

            // 画面是全屏 quad + shader 内建视角：相机只负责拍 quad，不能跟着轨道转
            // （一转就看见 quad 侧面）。自由镜头只采样输入，由驱动器把 yaw / 焦点 / 滚轮
            // 写进材质参数——右键旋转、WASD 平移、滚轮缩放都直接改画面。
            var orbit = camGo.AddComponent<DebugOrbitCamera>();
            orbit.DriveCameraTransform = false;
            orbit.Configure(Vector3.zero, 0f, 29f, 1f);
            var view = camGo.AddComponent<GemAtelierOrbitView>();
            view.Configure(orbit, quadRenderer, 0.95f);

            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log(LogTag + " 场景完成：" + ScenePath + "（" + StandardPlanes.Length + " 面）");
        }

        [MenuItem("CheckersBrawl/Pixelart/宝石原版复刻出图")]
        public static void Capture()
        {
            Material material = CreateMaterial();
            if (material == null)
            {
                EditorApplication.Exit(1);
                return;
            }

            RenderTexture rt = RenderTexture.GetTemporary(Width, Height, 0,
                RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            Texture2D snapshot = null;
            try
            {
                Graphics.Blit(Texture2D.blackTexture, rt, material);
                RenderTexture.active = rt;
                snapshot = new Texture2D(Width, Height, TextureFormat.RGBA32, false, true);
                snapshot.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
                snapshot.Apply();
                RenderTexture.active = null;
            }
            finally
            {
                RenderTexture.ReleaseTemporary(rt);
            }

            string folder = Path.Combine(RepositoryRoot(), "export/crystal-island");
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder,
                "gem-atelier-" + System.DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".png");
            File.WriteAllBytes(path, snapshot.EncodeToPNG());
            Object.DestroyImmediate(snapshot);
            Debug.Log(LogTag + " 出图完成：" + path);
            EditorApplication.Exit(0);
        }

        [MenuItem("CheckersBrawl/Pixelart/宝石原版复刻变体出图")]
        public static void CaptureVariants()
        {
            Material material = CreateMaterial();
            if (material == null)
            {
                EditorApplication.Exit(1);
                return;
            }

            float[] awakenings = { 0.50f, 0.50f, 0.50f, 0.50f, 0.50f, 0.50f };
            float[] angleX = { 0.35f, 0.35f, 0.35f, 0.00f, 0.00f, -0.20f };
            float[] angleY = { 0.00f, 0.40f, 0.80f, 0.00f, 0.40f, 0.20f };
            float[] kinds = { 6f, 6f, 6f, 6f, 6f, 0f };
            string folder = Path.Combine(RepositoryRoot(), "export/crystal-island");
            Directory.CreateDirectory(folder);

            for (int v = 0; v < awakenings.Length; v++)
            {
                material.SetVector("_Angle", new Vector4(angleX[v], angleY[v], 0f, 0f));
                material.SetFloat("_Awakening", awakenings[v]);
                material.SetFloat("_Kind", kinds[v]);
                RenderTexture rt = RenderTexture.GetTemporary(Width, Height, 0,
                    RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
                Graphics.Blit(Texture2D.blackTexture, rt, material);
                RenderTexture.active = rt;
                var snapshot = new Texture2D(Width, Height, TextureFormat.RGBA32, false, true);
                snapshot.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
                snapshot.Apply();
                RenderTexture.active = null;
                RenderTexture.ReleaseTemporary(rt);
                string path = Path.Combine(folder, "gem-atelier-a" + v + ".png");
                File.WriteAllBytes(path, snapshot.EncodeToPNG());
                Object.DestroyImmediate(snapshot);
                Debug.Log(LogTag + " 唤醒 " + awakenings[v] + " → " + path);
            }
            EditorApplication.Exit(0);
        }

        [MenuItem("CheckersBrawl/Pixelart/宝石原版复刻出图（PostLine）")]
        public static void CapturePixel()
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null)
                BuildShowcase();
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            Camera camera = Camera.main;
            if (camera == null)
            {
                Debug.LogError(LogTag + " 场景里没有 MainCamera。");
                EditorApplication.Exit(1);
                return;
            }
            ApplyPostLineRenderer(camera, 2);

            // 出图口径 = 游戏相机（1920×1080），PostLine 按 2× 降采样。
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (mat != null)
            {
                mat.SetVector("_Resolution", new Vector4(1080f, 1920f, 0f, 0f));
                mat.SetFloat("_Zoom", 2.8f * 1080f / 1920f / 1.90f);
                mat.SetFloat("_LinearOutput", 1f);
            }

            RenderTexture rt = RenderTexture.GetTemporary(1080, 1920, 24,
                RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Texture2D snapshot = null;
            try
            {
                for (int pass = 0; pass < 2; pass++)
                {
                    var request = new UniversalRenderPipeline.SingleCameraRequest { destination = rt };
                    RenderPipeline.SubmitRenderRequest(camera, request);
                    if (pass == 0)
                        continue;
                    RenderTexture.active = rt;
                    snapshot = new Texture2D(1080, 1920, TextureFormat.RGBA32, false);
                    snapshot.ReadPixels(new Rect(0, 0, 1080, 1920), 0, 0);
                    snapshot.Apply();
                    RenderTexture.active = null;
                }
            }
            finally
            {
                RenderTexture.ReleaseTemporary(rt);
            }

            string folder = Path.Combine(RepositoryRoot(), "export/crystal-island");
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder,
                "gem-postline-" + System.DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".png");
            File.WriteAllBytes(path, snapshot.EncodeToPNG());
            Object.DestroyImmediate(snapshot);
            Debug.Log(LogTag + " PostLine 出图完成：" + path);
            EditorApplication.Exit(0);
        }

        static void ApplyPostLineRenderer(Camera camera, int pixelScale)
        {
            UniversalRenderPipelineAsset asset = QualitySettings.renderPipeline as UniversalRenderPipelineAsset
                ?? GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (asset == null)
                return;
            var field = typeof(UniversalRenderPipelineAsset).GetField(
                "m_RendererDataList",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            if (field == null || !(field.GetValue(asset) is ScriptableRendererData[] list))
                return;

            // 特写镜头不挂 PixelartCameraRig；PostLine 走 feature 兜底档位，这里把它改成 4×。
            var activeRig = typeof(RenderGlobals).GetProperty(
                "ActiveRig", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public
                | System.Reflection.BindingFlags.NonPublic);
            activeRig?.SetValue(null, null);

            for (int i = 0; i < list.Length; i++)
            {
                if (list[i] != null && list[i].name == RenderGlobals.PostLineRendererName)
                {
                    camera.GetUniversalAdditionalCameraData().SetRenderer(i);
                    foreach (ScriptableRendererFeature feature in list[i].rendererFeatures)
                    {
                        var settingsField = feature.GetType().GetField("m_Settings",
                            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                        object settings = settingsField?.GetValue(feature);
                        var scaleField = settings?.GetType().GetField("canvasPixelScale");
                        scaleField?.SetValue(settings, pixelScale);
                    }
                    return;
                }
            }
            Debug.LogWarning(LogTag + " 找不到 PostLine 渲染器。");
        }

        sealed class GemCut
        {
            public string name;
            public Vector4[] planes;
            public Vector4 axes;
            public float sourceScale;
            public Vector3 sourceCenter;
        }

        sealed class GemMaterial
        {
            public string name;
            public Color tint, cut, dark, light, raw, edge, c0, c1, c2;
            public float ior, dispersion, kind, faceMix;
            /// <summary>0 = 钻石亮环境；1 = coloured/ruby 暗环境。</summary>
            public float family;
        }

        sealed class GemEntry
        {
            public string name;
            public GemCut cut;
            public GemMaterial material;
        }

        static readonly GemCut CutStandard = new GemCut
        {
            name = "standard", planes = GemAtelierDesigns.StandardPlanes,
            axes = GemAtelierDesigns.StandardAxes,
            sourceScale = 1.0013006f, sourceCenter = new Vector3(0f, 0f, 0f),
        };
        static readonly GemCut CutBarion = new GemCut
        {
            name = "barion", planes = GemAtelierDesigns.BarionPlanes,
            axes = GemAtelierDesigns.BarionAxes,
            sourceScale = 0.7436589f, sourceCenter = new Vector3(0f, 0.1167128f, 0.005606f),
        };
        static readonly GemCut CutAsher = new GemCut
        {
            name = "asher", planes = GemAtelierDesigns.AsherPlanes,
            axes = GemAtelierDesigns.AsherAxes,
            sourceScale = 0.9083373f, sourceCenter = new Vector3(0f, -0.2228475f, 0f),
        };
        static readonly GemCut CutEmerald53 = new GemCut
        {
            name = "emerald53", planes = GemAtelierDesigns.Emerald53Planes,
            axes = GemAtelierDesigns.Emerald53Axes,
            sourceScale = 0.7362968f, sourceCenter = new Vector3(0f, -0.3759296f, 0f),
        };
        static readonly GemCut CutCushion85 = new GemCut
        {
            name = "cushion85", planes = GemAtelierDesigns.Cushion85Planes,
            axes = GemAtelierDesigns.Cushion85Axes,
            sourceScale = 0.7190037f, sourceCenter = new Vector3(0f, -0.3880495f, 0f),
        };
        static readonly GemCut CutStewart85 = new GemCut
        {
            name = "stewart85", planes = GemAtelierDesigns.Stewart85Planes,
            axes = GemAtelierDesigns.Stewart85Axes,
            sourceScale = 0.7119637f, sourceCenter = new Vector3(0f, -0.2265820f, 0f),
        };
        static readonly GemCut CutSquareBarion61 = new GemCut
        {
            name = "square_barion61", planes = GemAtelierDesigns.SquareBarion61Planes,
            axes = GemAtelierDesigns.SquareBarion61Axes,
            sourceScale = 0.7174282f, sourceCenter = new Vector3(0f, -0.3723763f, 0f),
        };
        static readonly GemCut CutRound1220 = new GemCut
        {
            name = "round1220", planes = GemAtelierDesigns.Round1220Planes,
            axes = GemAtelierDesigns.Round1220Axes,
            sourceScale = 1.0057243f, sourceCenter = new Vector3(0f, 0f, 0f),
        };
        static readonly GemCut CutMoonstone = new GemCut
        {
            name = "moonstone", planes = GemAtelierDesigns.MoonstonePlanes,
            axes = GemAtelierDesigns.MoonstoneAxes,
            sourceScale = 0.6441290f, sourceCenter = new Vector3(0f, -0.338f, 0f),
        };

        /// <summary>全部 20 种切工（名称与数据顺序同原作 designs 表）。</summary>
        static readonly GemCut[] AllCuts = BuildAllCuts();

        /// <summary>
        /// 逐切工取景缩放：按首轮实测包围盒反推，保证每颗宝石占画幅宽约 62%。
        /// 原作在视频里也是逐颗对焦（sourceScale 把窄切工缩回画幅），不是固定 zoom。
        /// </summary>
        static readonly Dictionary<string, float> CutZooms = new Dictionary<string, float>
        {
            { "asher", 1.958f }, { "barion", 2.384f }, { "butterfly", 2.492f },
            { "cullinan_vi91", 2.492f }, { "cushion85", 2.611f }, { "emerald53", 2.284f },
            { "moonstone", 2.611f }, { "paraiba", 1.523f }, { "pear148", 3.323f },
            { "pink_diamond", 2.611f }, { "round1220", 1.713f }, { "snow_blossom91", 2.384f },
            { "snowflake", 2.109f }, { "square_barion61", 2.492f }, { "standard", 1.713f },
            { "step58", 2.284f }, { "stewart85", 2.492f }, { "table", 2.611f },
            { "triad97", 3.133f }, { "triangle", 3.133f },
        };

        static GemCut[] BuildAllCuts()
        {
            var cuts = new GemCut[GemAtelierDesigns.All.Length];
            for (int i = 0; i < cuts.Length; i++)
            {
                GemAtelierDesigns.CutDef d = GemAtelierDesigns.All[i];
                cuts[i] = new GemCut
                {
                    name = d.name,
                    planes = d.planes,
                    axes = d.axes,
                    sourceScale = d.source.x,
                    sourceCenter = new Vector3(d.source.y, d.source.z, d.source.w),
                };
            }
            return cuts;
        }

        // ---- 材质（颜色/折射/色散/焦散），与切工完全解耦 ----
        static readonly GemMaterial MatDiamond = new GemMaterial
        {
            name = "diamond",
            tint = new Color(0.88f, 0.94f, 1f), cut = new Color(0.88f, 0.94f, 1f),
            dark = new Color(0.2024f, 0.2162f, 0.23f), light = new Color(0.958f, 0.979f, 1f),
            raw = new Color(0.47f, 0.51f, 0.55f), edge = new Color(0.8284f, 0.8692f, 0.91f),
            c0 = new Color(0.706f, 0.549f, 1f), c1 = new Color(0.988f, 0.424f, 0.659f),
            c2 = new Color(0.988f, 0.988f, 0.988f), ior = 2.417f, dispersion = 0.54f, kind = 0f,
            faceMix = 0.28f, family = 0f,
        };
        static readonly GemMaterial MatRuby = new GemMaterial
        {
            name = "ruby",
            tint = new Color(1f, 0.035f, 0.15f), cut = new Color(0.88f, 0.028f, 0.115f),
            dark = new Color(0.16f, 0.005f, 0.025f), light = new Color(1f, 0.58f, 0.62f),
            raw = new Color(0.41f, 0.22f, 0.25f), edge = new Color(0.63f, 0.055f, 0.16f),
            c0 = new Color(1f, 0.19f, 0.28f), c1 = new Color(1f, 0.59f, 0.12f),
            c2 = new Color(0.77f, 0.22f, 0.71f), ior = 1.77f, dispersion = 0.12f, kind = 9f,
            faceMix = 0f, family = 1f,
        };
        static readonly GemMaterial MatSapphire = new GemMaterial
        {
            name = "sapphire",
            tint = new Color(0.1333f, 0.3294f, 0.7725f), cut = new Color(0.1333f, 0.3294f, 0.7725f),
            dark = new Color(0.0307f, 0.0758f, 0.1777f), light = new Color(0.7227f, 0.7854f, 0.9272f),
            raw = new Color(0.47f, 0.51f, 0.55f), edge = new Color(0.3366f, 0.4641f, 0.7521f),
            c0 = new Color(0.3f, 0.72f, 0.78f), c1 = new Color(0.55f, 0.42f, 1f),
            c2 = new Color(0.4f, 0.55f, 1f), ior = 1.76f, dispersion = 0.23f, kind = 0f,
            faceMix = 0.18f, family = 1f,
        };
        static readonly GemMaterial MatEmerald = new GemMaterial
        {
            name = "emerald",
            tint = new Color(0.0863f, 0.6431f, 0.4235f), cut = new Color(0.0863f, 0.6431f, 0.4235f),
            dark = new Color(0.0198f, 0.1479f, 0.0974f), light = new Color(0.7076f, 0.8858f, 0.8155f),
            raw = new Color(0.47f, 0.51f, 0.55f), edge = new Color(0.3061f, 0.6680f, 0.5253f),
            c0 = new Color(0.32f, 0.92f, 0.69f), c1 = new Color(0.12f, 0.67f, 0.53f),
            c2 = new Color(0.57f, 1f, 0.81f), ior = 1.58f, dispersion = 0.23f, kind = 0f,
            faceMix = 0.18f, family = 1f,
        };
        static readonly GemMaterial MatFluorite = new GemMaterial
        {
            name = "fluorite",
            tint = new Color(0.5843f, 0.3569f, 0.8235f), cut = new Color(0.5843f, 0.3569f, 0.8235f),
            dark = new Color(0.1344f, 0.0821f, 0.1894f), light = new Color(0.8670f, 0.7942f, 0.9435f),
            raw = new Color(0.47f, 0.51f, 0.55f), edge = new Color(0.6298f, 0.4820f, 0.7853f),
            c0 = new Color(0.65f, 0.35f, 0.97f), c1 = new Color(0.8f, 0.5f, 0.96f),
            c2 = new Color(0.62f, 0.65f, 1f), ior = 1.544f, dispersion = 0.23f, kind = 0f,
            faceMix = 0.18f, family = 1f,
        };
        static readonly GemMaterial MatOpal = new GemMaterial
        {
            name = "opal",
            tint = new Color(0.545f, 0.573f, 0.616f), cut = new Color(0.545f, 0.573f, 0.616f),
            dark = new Color(0.2f, 0.2f, 0.22f), light = new Color(0.9f, 0.9f, 0.92f),
            raw = new Color(0.47f, 0.51f, 0.55f), edge = new Color(0.75f, 0.78f, 0.8f),
            c0 = new Color(0.03f, 0.38f, 1f), c1 = new Color(0.03f, 1f, 0.18f),
            c2 = new Color(1f, 0.035f, 0.005f), ior = 1.45f, dispersion = 0f, kind = 4f,
            faceMix = 0.18f, family = 1f,
        };

        /// <summary>彩色钻石：六种材质 × 标准明亮式（用户要求保留）。</summary>
        static readonly GemEntry[] ColoredDiamonds =
        {
            new GemEntry { name = "diamond", cut = CutStandard, material = MatDiamond },
            new GemEntry { name = "ruby", cut = CutStandard, material = MatRuby },
            new GemEntry { name = "sapphire", cut = CutStandard, material = MatSapphire },
            new GemEntry { name = "emerald", cut = CutStandard, material = MatEmerald },
            new GemEntry { name = "fluorite", cut = CutStandard, material = MatFluorite },
            new GemEntry { name = "opal", cut = CutStandard, material = MatOpal },
        };

        /// <summary>真实宝石：材质 × 各自切工（红宝枕形、祖母绿阶梯、蓝宝椭圆、萤石方形 Barion、欧泊蛋面）。</summary>
        static readonly GemEntry[] TrueGems =
        {
            new GemEntry { name = "diamond", cut = CutStandard, material = MatDiamond },
            new GemEntry { name = "ruby", cut = CutCushion85, material = MatRuby },
            new GemEntry { name = "emerald", cut = CutEmerald53, material = MatEmerald },
            new GemEntry { name = "sapphire", cut = CutStewart85, material = MatSapphire },
            new GemEntry { name = "fluorite", cut = CutSquareBarion61, material = MatFluorite },
            new GemEntry { name = "opal", cut = CutMoonstone, material = MatOpal },
        };

        [MenuItem("CheckersBrawl/Pixelart/彩色钻石出图（PostLine）")]
        public static void CaptureColoredDiamonds()
        {
            CaptureSet(ColoredDiamonds, "colordiamond");
        }

        [MenuItem("CheckersBrawl/Pixelart/真实宝石出图（PostLine）")]
        public static void CaptureTrueGems()
        {
            CaptureSet(TrueGems, "truegem");
        }

        /// <summary>PostLine 画布档位：4 屏幕像素 = 1 艺术像素（720 目标 → 180 画布，参考视频同量级）。</summary>
        const int PixelartScale = 4;
        // 3:4 画幅：横向 62% 宽的大特写，纵向仍留得下完整地面投影（参考帧同款构图）。
        const int TrueGemWidth = 720;
        const int TrueGemHeight = 1080;
        const int CutSheetWidth = 480;
        const int CutSheetHeight = 720;

        [MenuItem("CheckersBrawl/Pixelart/全部切工出图（PostLine）")]
        public static void CaptureAllCuts()
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null)
                BuildShowcase();
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            Camera camera = Camera.main;
            if (camera == null)
            {
                EditorApplication.Exit(1);
                return;
            }
            ApplyPostLineRenderer(camera, PixelartScale);

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (mat == null)
                mat = CreateMaterial();
            string folder = Path.Combine(RepositoryRoot(), "export/crystal-island");
            Directory.CreateDirectory(folder);

            foreach (GemCut cut in AllCuts)
            {
                // 720 单张：看细节。
                ApplySpec(mat, MatDiamond, cut, TrueGemWidth, TrueGemHeight);
                Save(camera, folder, "allcut-" + cut.name + ".png", TrueGemWidth, TrueGemHeight, mat);
                // 480 拼板：20 张 5×4 总览。
                ApplySpec(mat, MatDiamond, cut, CutSheetWidth, CutSheetHeight);
                Save(camera, folder, "allcut-sheet-" + cut.name + ".png", CutSheetWidth, CutSheetHeight, mat);
                Debug.Log(LogTag + " 切工 " + cut.name + "（" + cut.planes.Length + " 面）");
            }
            EditorApplication.Exit(0);
        }

        [MenuItem("CheckersBrawl/Pixelart/钻石环境/角度探针（PostLine）")]
        public static void CaptureDiamondProbe()
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null)
                BuildShowcase();
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            Camera camera = Camera.main;
            if (camera == null)
            {
                EditorApplication.Exit(1);
                return;
            }
            ApplyPostLineRenderer(camera, PixelartScale);
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath) ?? CreateMaterial();
            string folder = Path.Combine(RepositoryRoot(), "export/crystal-island");
            Directory.CreateDirectory(folder);

            float[] angles = { 0.35f, 2.0f, 4.2412f, 5.2f };
            foreach (float family in new[] { 0f, 1f })
            {
                foreach (float angle in angles)
                {
                    ApplySpec(mat, MatDiamond, CutStandard, TrueGemWidth, TrueGemHeight);
                    mat.SetFloat("_Family", family);
                    mat.SetVector("_Angle", new Vector4(angle, 0f, 0f, 0f));
                    string name = "probe-diamond-f" + family + "-a" + angle.ToString("0.00");
                    Save(camera, folder, name + ".png", TrueGemWidth, TrueGemHeight, mat);
                    Debug.Log(LogTag + " " + name);
                }
            }
            // 台面发黑的候选变量：face 混合 / 色散 / 环境底色。
            for (int v = 0; v < 4; v++)
            {
                ApplySpec(mat, MatDiamond, CutStandard, TrueGemWidth, TrueGemHeight);
                if (v == 0) mat.SetFloat("_FaceMix", 0f);
                if (v == 1) { mat.SetFloat("_FaceMix", 0f); mat.SetFloat("_Dispersion", 0f); }
                if (v == 2) { mat.SetFloat("_FaceMix", 0f); mat.SetFloat("_Family", 1f); }
                if (v == 3) mat.SetFloat("_FaceMix", 0.1f);
                Save(camera, folder, "probe-diamond-face" + v + ".png",
                    TrueGemWidth, TrueGemHeight, mat);
                Debug.Log(LogTag + " diamond face probe " + v);
            }
            EditorApplication.Exit(0);
        }

        [MenuItem("CheckersBrawl/Pixelart/红宝材质探针（PostLine）")]
        public static void CaptureRubyProbe()
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null)
                BuildShowcase();
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            Camera camera = Camera.main;
            if (camera == null)
            {
                EditorApplication.Exit(1);
                return;
            }
            ApplyPostLineRenderer(camera, PixelartScale);
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath) ?? CreateMaterial();
            string folder = Path.Combine(RepositoryRoot(), "export/crystal-island");
            Directory.CreateDirectory(folder);

            string[] labels = { "asis", "disp0", "kind0", "noground", "face9", "env0" };
            for (int v = 0; v < labels.Length; v++)
            {
                ApplySpec(mat, MatRuby, CutCushion85, TrueGemWidth, TrueGemHeight);
                if (v == 1) mat.SetFloat("_Dispersion", 0f);
                if (v == 2) mat.SetFloat("_Kind", 0f);
                if (v == 3) mat.SetFloat("_Transparent", 1f);
                if (v == 4) mat.SetFloat("_FaceMix", 0.9f);
                if (v == 5) mat.SetFloat("_Family", 0f);
                Save(camera, folder, "probe-ruby-" + labels[v] + ".png",
                    TrueGemWidth, TrueGemHeight, mat);
                Debug.Log(LogTag + " ruby probe " + labels[v]);
            }
            EditorApplication.Exit(0);
        }

        static void CaptureSet(GemEntry[] entries, string prefix)
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null)
                BuildShowcase();
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            Camera camera = Camera.main;
            if (camera == null)
            {
                EditorApplication.Exit(1);
                return;
            }
            ApplyPostLineRenderer(camera, PixelartScale);

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (mat == null)
                mat = CreateMaterial();
            string folder = Path.Combine(RepositoryRoot(), "export/crystal-island");
            Directory.CreateDirectory(folder);

            foreach (GemEntry entry in entries)
            {
                ApplySpec(mat, entry.material, entry.cut, TrueGemWidth, TrueGemHeight);
                Save(camera, folder, prefix + "-" + entry.name + ".png", TrueGemWidth, TrueGemHeight, mat);
                Debug.Log(LogTag + " " + prefix + " " + entry.name + " (cut " + entry.cut.name + ")");
            }
            EditorApplication.Exit(0);
        }

        static void Save(Camera camera, string folder, string fileName, int width, int height, Material mat)
        {
            RenderTexture rt = RenderTexture.GetTemporary(width, height, 24,
                RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Texture2D snapshot = null;
            try
            {
                for (int pass = 0; pass < 2; pass++)
                {
                    var request = new UniversalRenderPipeline.SingleCameraRequest { destination = rt };
                    RenderPipeline.SubmitRenderRequest(camera, request);
                    if (pass == 0)
                        continue;
                    RenderTexture.active = rt;
                    snapshot = new Texture2D(width, height, TextureFormat.RGBA32, false);
                    snapshot.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                    snapshot.Apply();
                    RenderTexture.active = null;
                }
            }
            finally
            {
                RenderTexture.ReleaseTemporary(rt);
            }
            string path = Path.Combine(folder, fileName);
            File.WriteAllBytes(path, snapshot.EncodeToPNG());
            Object.DestroyImmediate(snapshot);
            Debug.Log(LogTag + " → " + path);
        }

        static void ApplySpec(Material mat, GemMaterial material, GemCut cut, int width, int height)
        {
            var tex = new Texture2D(256, 1, TextureFormat.RGBAFloat, false, true)
            {
                name = "GemCut_" + cut.name,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
            };
            for (int i = 0; i < 256; i++)
            {
                Vector4 p = i < cut.planes.Length ? cut.planes[i] : Vector4.zero;
                tex.SetPixel(i, 0, new Color(p.x, p.y, p.z, p.w));
            }
            tex.Apply(false, false);

            mat.SetTexture("_PlanesTex", tex);
            mat.SetFloat("_PlaneCount", cut.planes.Length);
            mat.SetVector("_Axes", cut.axes);
            mat.SetVector("_StockCenter", Vector4.zero);
            mat.SetFloat("_SourceScale", cut.sourceScale);
            mat.SetVector("_SourceCenter", new Vector4(
                cut.sourceCenter.x, cut.sourceCenter.y, cut.sourceCenter.z, 0f));
            mat.SetVector("_Angle", new Vector4(0.35f, 0f, 0f, 0f));
            // 逐切工取景：默认 62% 画幅宽（实测反推表见 CutZooms，按 3:4 画幅换算并给投影留余量）。
            float zoom = CutZooms.TryGetValue(cut.name, out float squareZoom) ? squareZoom * 0.645f : 1.84f;
            mat.SetFloat("_Zoom", Mathf.Min(zoom, 1.62f));
            // 视点略下沉：宝石偏画幅中心上方，地面投影完整落在下沿内（2:3 画幅）。
            mat.SetVector("_ViewTarget", new Vector4(0f, 0.2f, 0f, 0f));
            // 展示台：屏幕空间接触影（参考帧投影贴着宝石）；关卡走原作地面投影。
            mat.SetFloat("_ContactShadow", 1f);
            mat.SetFloat("_ViewPitch", 29f * Mathf.Deg2Rad);
            mat.SetVector("_Resolution", new Vector4(width, height, 0f, 0f));
            mat.SetFloat("_PixelScale", PixelartScale);
            mat.SetFloat("_LinearOutput", 1f);
            mat.SetColor("_Tint", material.tint);
            mat.SetColor("_CutColor", material.cut);
            mat.SetColor("_ShadeDark", material.dark);
            mat.SetColor("_ShadeLight", material.light);
            mat.SetColor("_RawColor", material.raw);
            mat.SetColor("_EdgeColor", material.edge);
            mat.SetColor("_Caustic0", material.c0);
            mat.SetColor("_Caustic1", material.c1);
            mat.SetColor("_Caustic2", material.c2);
            mat.SetFloat("_Ior", material.ior);
            mat.SetFloat("_Dispersion", material.dispersion);
            mat.SetFloat("_Kind", material.kind);
            mat.SetFloat("_FaceMix", material.faceMix);
            mat.SetFloat("_Family", material.family);
            mat.SetFloat("_RimStrength", 0.72f);
            mat.SetFloat("_Awakening", 0.5f);
            mat.SetFloat("_StarGain", 1f);
            mat.SetFloat("_CompletedOutline", 1f);
            mat.SetFloat("_Transparent", 0f);
            mat.SetFloat("_Caustics", 1f);
        }

        static Material CreateMaterial()
        {
            Shader shader = Shader.Find("CheckersBrawl/PixelGemAtelier");
            if (shader == null)
            {
                Debug.LogError(LogTag + " 找不到 CheckersBrawl/PixelGemAtelier shader。");
                return null;
            }

            EnsureFolder("Assets/Art/Materials/Crystal");
            Texture2D planes = new Texture2D(256, 1, TextureFormat.RGBAFloat, false, true)
            {
                name = "GemAtelier_DiamondPlanes",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
            };
            for (int i = 0; i < 256; i++)
            {
                Vector4 p = i < StandardPlanes.Length ? StandardPlanes[i] : Vector4.zero;
                planes.SetPixel(i, 0, new Color(p.x, p.y, p.z, p.w));
            }
            planes.Apply(false, false);
            AssetDatabase.DeleteAsset(PlaneTexturePath);
            AssetDatabase.CreateAsset(planes, PlaneTexturePath);

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (mat == null)
            {
                mat = new Material(shader) { name = "GemAtelier_Diamond" };
                AssetDatabase.CreateAsset(mat, MaterialPath);
            }
            mat.shader = shader;

            mat.SetTexture("_PlanesTex", planes);
            mat.SetFloat("_PlaneCount", StandardPlanes.Length);
            mat.SetVector("_Axes", Axes);
            mat.SetVector("_StockCenter", Vector4.zero);
            mat.SetVector("_Angle", new Vector4(0.35f, 0f, 0f, 0f));
            mat.SetFloat("_Zoom", 0.95f);
            mat.SetFloat("_ViewPitch", 29f * Mathf.Deg2Rad);
            mat.SetFloat("_ViewYaw", 0f);
            mat.SetVector("_ViewTarget", Vector4.zero);

            mat.SetColor("_Tint", new Color(0.88f, 0.94f, 1f, 1f));
            mat.SetColor("_CutColor", new Color(0.88f, 0.94f, 1f, 1f));
            mat.SetColor("_ShadeDark", new Color(0.2024f, 0.2162f, 0.23f, 1f));
            mat.SetColor("_ShadeLight", new Color(0.958f, 0.979f, 1f, 1f));
            mat.SetColor("_RawColor", new Color(0.47f, 0.51f, 0.55f, 1f));
            mat.SetColor("_EdgeColor", new Color(0.8284f, 0.8692f, 0.91f, 1f));
            mat.SetColor("_Caustic0", new Color(0.706f, 0.549f, 1f, 1f));
            mat.SetColor("_Caustic1", new Color(0.988f, 0.424f, 0.659f, 1f));
            mat.SetColor("_Caustic2", new Color(0.988f, 0.988f, 0.988f, 1f));

            mat.SetFloat("_Ior", 2.417f);
            mat.SetFloat("_Dispersion", 0.54f);
            mat.SetFloat("_Kind", 0f);
            mat.SetFloat("_EdgeThreshold", 0.995f);
            mat.SetFloat("_FaceMix", 0.28f);
            mat.SetFloat("_LineClarity", 0f);
            mat.SetFloat("_Awakening", 0.5f);
            mat.SetFloat("_StarGain", 1f);
            mat.SetFloat("_CompletedOutline", 1f);
            mat.SetFloat("_Transparent", 0f);
            mat.SetFloat("_Caustics", 1f);
            mat.SetVector("_InjectPoint", new Vector4(0f, 0.05f, 0f, 0f));
            mat.SetVector("_InjectNormal", new Vector4(0f, 1f, 0f, 0f));
            mat.SetVector("_Resolution", new Vector4(Width, Height, 0f, 0f));
            EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssets();
            return mat;
        }

        static string RepositoryRoot()
        {
            return Directory.GetParent(Application.dataPath).Parent.FullName;
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
                return;
            string parent = path.Substring(0, path.LastIndexOf('/'));
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, path.Substring(parent.Length + 1));
        }
    }
}
