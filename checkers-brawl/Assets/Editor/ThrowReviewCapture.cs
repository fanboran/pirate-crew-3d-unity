using System.Collections.Generic;
using System.IO;
using CheckersBrawl.Battle;
using CheckersBrawl.Core;
using CheckersBrawl.Data;
using CheckersBrawl.Rendering;
using CheckersBrawl.Rendering.Pixelart;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace CheckersBrawl.EditorTools
{
    /// <summary>
    /// 投掷物理 / HUD / 远景模式与 Phase 2 武器指示的无头实拍脚本（带图形设备跑，禁 -nographics）。
    /// 运行：<c>-executeMethod CheckersBrawl.EditorTools.ThrowReviewCapture.CapturePhase1Headless</c>
    /// </summary>
    [InitializeOnLoad]
    public static class ThrowReviewCapture
    {
        const string ScenePath = "Assets/Scenes/Game/Battle.unity";
        const int Width = PixelScaleContract.ReferenceScreenWidth;
        const int Height = PixelScaleContract.ReferenceScreenHeight;

        const string KeyArmed = "ThrowReviewCapture.Armed";
        const string KeyHeadless = "ThrowReviewCapture.Headless";
        const string KeyStep = "ThrowReviewCapture.Step";
        const string KeyWait = "ThrowReviewCapture.Wait";

        static bool Armed
        {
            get => SessionState.GetBool(KeyArmed, false);
            set => SessionState.SetBool(KeyArmed, value);
        }

        static bool Headless
        {
            get => SessionState.GetBool(KeyHeadless, false);
            set => SessionState.SetBool(KeyHeadless, value);
        }

        static int Step
        {
            get => SessionState.GetInt(KeyStep, 0);
            set => SessionState.SetInt(KeyStep, value);
        }

        static int WaitTicks
        {
            get => SessionState.GetInt(KeyWait, 0);
            set => SessionState.SetInt(KeyWait, value);
        }

        static RenderTexture _rtWorld;
        static RenderTexture _rtUi;
        static Camera _worldCam;
        static Camera _uiCam;
        static GameObject _uiCamGo;
        static readonly List<Canvas> _switchedCanvases = new List<Canvas>();
        static bool _failed;

        static string OutputDir
        {
            get
            {
                string root = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), ".."));
                string dir = System.Environment.GetEnvironmentVariable("PC3D_THROW_REVIEW_DIR");
                return Path.GetFullPath(Path.Combine(root,
                    string.IsNullOrEmpty(dir) ? Path.Combine("temp", "scene-review", "throw-phase1") : dir));
            }
        }

        static ThrowReviewCapture()
        {
            if (Application.isBatchMode && !Armed)
                return;
            if (Armed)
                EditorApplication.update += Tick;
        }

        public static void CapturePhase1Headless()
        {
            StartCapture(headless: true);
        }

        [MenuItem("CheckersBrawl/Debug/投掷与远景审核截图")]
        public static void CapturePhase1Menu()
        {
            StartCapture(headless: false);
        }

        static void StartCapture(bool headless)
        {
            if (EditorApplication.isPlaying)
            {
                Debug.LogError("[ThrowReviewCapture] 已在 Play 模式。");
                if (headless) EditorApplication.Exit(1);
                return;
            }

            Headless = headless;
            Armed = true;
            Step = 0;
            WaitTicks = 90;
            _failed = false;

            Screen.SetResolution(Width, Height, FullScreenMode.Windowed);
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            EditorApplication.isPlaying = true;
            EditorApplication.update += Tick;
        }

        static void Tick()
        {
            if (!Armed || !EditorApplication.isPlaying)
                return;

            if (WaitTicks > 0)
            {
                WaitTicks--;
                return;
            }

            try
            {
                RunStep();
            }
            catch (System.Exception e)
            {
                Debug.LogError("[ThrowReviewCapture] 执行失败：" + e);
                _failed = true;
                Finish();
            }
        }

        static void RunStep()
        {
            var battle = Object.FindFirstObjectByType<BattleController>();
            var interaction = Object.FindFirstObjectByType<BattleInteractionController>();
            var driver = Object.FindFirstObjectByType<BattleCameraDriver>();
            if (battle == null || interaction == null || driver == null)
            {
                WaitTicks = 10;
                return;
            }

            CrewBase actor = battle.CurrentTurnCenterUnit;
            CrewBase enemy = FindFirstEnemy(actor);
            if (actor == null || enemy == null)
            {
                WaitTicks = 10;
                return;
            }

            switch (Step)
            {
                case 0:
                    PixelScaleState.Unit = PixelScaleState.Default;
                    PixelartZoom.SetImmediate(1f);
                    PrepareCanvas();
                    // 聚焦到行动单位，先在 SelectedIdle 下抓一张武器面板（底栏 + 顶栏全貌）
                    EventBus.Publish(BattleEvents.CameraFocusRequested, actor.transform);
                    interaction.SelectUnit(actor);
                    Step = 1;
                    WaitTicks = 45;
                    break;

                case 1:
                    CaptureToPng("00-weapon-panel.png");
                    // 切入炸弹落点瞄准敌方位置
                    interaction.SelectWeapon(WeaponId.Cannonball);
                    interaction.ReviewPointAimWorldTarget = enemy.transform.position;
                    Step = 2;
                    WaitTicks = 45;
                    break;

                case 2:
                    CaptureToPng("01-aim-normal.png");
                    // 开启远景模式，并把目标拉到 45m 真正超射程（验证恒定屏幕像素比例尺 + 红圈夹限 + 全场视野）
                    EventBus.Publish(BattleEvents.CameraOverviewToggleRequested);
                    Vector3 farDir = (enemy.transform.position - actor.transform.position);
                    farDir.y = 0f;
                    if (farDir.sqrMagnitude < 0.01f) farDir = Vector3.forward;
                    Vector3 farTarget = actor.transform.position + farDir.normalized * 45f;
                    interaction.ReviewPointAimWorldTarget = farTarget;
                    Step = 3;
                    WaitTicks = 75;
                    break;

                case 3:
                    CaptureToPng("02-aim-overview-clamped.png");
                    // 退出远景，取消炸弹改为跳跃，朝相邻大岛探明首个有效陆地（验证枢轴起跳 + 无 1m 引线 + 无遮挡落足）
                    EventBus.Publish(BattleEvents.CameraOverviewToggleRequested);
                    interaction.CancelOperation();
                    interaction.SelectThrowSelf();
                    Vector3 toEnemy = (enemy.transform.position - actor.transform.position);
                    toEnemy.y = 0f;
                    if (toEnemy.sqrMagnitude < 0.01f) toEnemy = Vector3.forward;
                    Vector3 dir = toEnemy.normalized;
                    Vector3 jumpSpot = actor.transform.position + dir * 6f;
                    if (battle.Terrain != null)
                    {
                        for (float d = 5.5f; d <= 10.5f; d += 0.5f)
                        {
                            Vector3 probe = actor.transform.position + dir * d;
                            float sy = battle.Terrain.SurfaceWorldYAtWorld(probe.x, probe.z);
                            if (sy > LevelGeometry.WaterSurfaceY + 0.1f)
                            {
                                jumpSpot = new Vector3(probe.x, sy, probe.z);
                                break;
                            }
                        }
                        jumpSpot.y = Mathf.Max(LevelGeometry.WaterSurfaceY,
                            battle.Terrain.SurfaceWorldYAtWorld(jumpSpot.x, jumpSpot.z));
                    }
                    interaction.ReviewPointAimWorldTarget = jumpSpot;
                    Step = 4;
                    WaitTicks = 75;
                    break;

                case 4:
                    CaptureToPng("03-jump-preview.png");
                    interaction.ReviewPointAimWorldTarget = null;
                    Finish();
                    break;
            }
        }

        static CrewBase FindFirstEnemy(CrewBase actor)
        {
            if (actor == null) return null;
            foreach (CrewBase c in Object.FindObjectsByType<CrewBase>(FindObjectsSortMode.None))
            {
                if (c != null && c.Alive && c.TeamNumber != actor.TeamNumber)
                    return c;
            }
            return null;
        }

        static void PrepareCanvas()
        {
            if (_rtWorld != null) return;

            var activeRig = RenderGlobals.ActiveRig;
            Camera cam = activeRig != null ? activeRig.GetComponent<Camera>() : Camera.main;
            if (cam == null)
                cam = Object.FindObjectOfType<Camera>();
            _worldCam = cam;

            _rtWorld = new RenderTexture(Width, Height, 24);
            _worldCam.targetTexture = _rtWorld;

            _rtUi = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32);
            _uiCamGo = new GameObject("ThrowReviewUICam");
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
            if (uiLayer < 0) uiLayer = 5;
            _switchedCanvases.Clear();
            foreach (Canvas rc in Object.FindObjectsByType<Canvas>(
                FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (!rc.isRootCanvas) continue;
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

        static void CaptureToPng(string fileName)
        {
            Canvas.ForceUpdateCanvases();
            PixelartZoom.SetImmediate(1f);
            Shader.SetGlobalFloat(RenderGlobals.PixelartZoomId, 1f);

            _worldCam.Render();
            RenderTexture.active = _rtWorld;
            var world = new Texture2D(Width, Height, TextureFormat.RGB24, false);
            world.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            world.Apply();
            RenderTexture.active = null;

            Color32[] merged = world.GetPixels32();

            _uiCam.Render();
            RenderTexture.active = _rtUi;
            var ui = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            ui.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            ui.Apply();
            RenderTexture.active = null;

            Color32[] fg = ui.GetPixels32();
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

            var final = new Texture2D(Width, Height, TextureFormat.RGB24, false);
            final.SetPixels32(merged);
            final.Apply();

            Directory.CreateDirectory(OutputDir);
            string path = Path.Combine(OutputDir, fileName);
            File.WriteAllBytes(path, final.EncodeToPNG());
            Debug.Log("[ThrowReviewCapture] 已写入 " + path);

            Object.DestroyImmediate(ui);
            Object.DestroyImmediate(world);
            Object.DestroyImmediate(final);
        }

        static void Finish()
        {
            Armed = false;
            EditorApplication.update -= Tick;
            if (_worldCam != null) _worldCam.targetTexture = null;
            if (_uiCam != null) _uiCam.targetTexture = null;
            if (_uiCamGo != null) Object.DestroyImmediate(_uiCamGo);
            if (_rtWorld != null) { _rtWorld.Release(); _rtWorld = null; }
            if (_rtUi != null) { _rtUi.Release(); _rtUi = null; }
            foreach (Canvas c in _switchedCanvases)
            {
                if (c == null) continue;
                c.renderMode = RenderMode.ScreenSpaceOverlay;
                c.worldCamera = null;
            }
            _switchedCanvases.Clear();
            EditorApplication.isPlaying = false;
            if (Headless)
                EditorApplication.Exit(_failed ? 1 : 0);
        }
    }
}
