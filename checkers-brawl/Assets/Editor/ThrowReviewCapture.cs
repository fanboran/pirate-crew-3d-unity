using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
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
    /// 投掷物理 / HUD / 远景模式与实机动效 GIF 的无头实拍脚本（带图形设备跑，禁 -nographics）。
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

        sealed class GifRecorderBehaviour : MonoBehaviour
        {
            public bool Recording;
            public string TargetDir;
            public int FrameIndex;
            public float SampleInterval = 0.045f;
            public int MaxFrames = 140;
            float _nextCaptureTime;
            readonly StringBuilder _stamps = new StringBuilder();

            public void Begin(string dir)
            {
                if (Directory.Exists(dir))
                    Directory.Delete(dir, recursive: true);
                Directory.CreateDirectory(dir);
                TargetDir = dir;
                FrameIndex = 0;
                _nextCaptureTime = Time.time;
                _stamps.Clear();
                Recording = true;
            }

            public void End()
            {
                if (!Recording) return;
                Recording = false;
                if (!string.IsNullOrEmpty(TargetDir))
                    File.WriteAllText(Path.Combine(TargetDir, "frames.txt"), _stamps.ToString(), new UTF8Encoding(false));
            }

            void LateUpdate()
            {
                if (!Recording) return;
                if (FrameIndex >= MaxFrames)
                {
                    End();
                    return;
                }
                if (Time.time + 0.0001f < _nextCaptureTime)
                    return;
                _nextCaptureTime = Time.time + SampleInterval;

                string name = string.Format(CultureInfo.InvariantCulture, "frame_{0:D4}.png", FrameIndex);
                CaptureToPng(Path.Combine(TargetDir, name));
                _stamps.AppendFormat(CultureInfo.InvariantCulture, "{0} {1:F4}\n", FrameIndex, Time.time);
                FrameIndex++;
            }
        }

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
        static GifRecorderBehaviour _recorder;
        static readonly List<Canvas> _switchedCanvases = new List<Canvas>();
        static bool _failed;
        static AimMode _savedAimMode = AimMode.Point;
        static bool _hasSavedAimMode;
        static bool _fired;
        static float _fireTime;
        static float _settleStopTime;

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
            _fired = false;
            _fireTime = 0f;
            _settleStopTime = -1f;
            _savedAimMode = AimSettings.Mode;
            _hasSavedAimMode = true;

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
                    AimSettings.SetCached(AimMode.Point);
                    EventBus.Publish(BattleEvents.CameraFocusRequested, actor.transform);
                    interaction.SelectUnit(actor);
                    Step = 1;
                    WaitTicks = 45;
                    break;

                case 1:
                    CaptureToFile("00-weapon-panel.png");
                    // 选点瞄准敌方位置（距离 8 格槽 + 高差 + 状态图标）
                    AimSettings.SetCached(AimMode.Point);
                    interaction.SelectWeapon(WeaponId.Cannonball);
                    interaction.ReviewPointAimWorldTarget = enemy.transform.position;
                    Step = 2;
                    WaitTicks = 45;
                    break;

                case 2:
                    CaptureToFile("01-aim-point-mode.png");
                    // 角度+力度模式预览（力度 8 格槽 + 仰角 + 方向图标）
                    AimSettings.SetCached(AimMode.Drag);
                    Step = 3;
                    WaitTicks = 20;
                    break;

                case 3:
                    CaptureToFile("02-aim-drag-mode.png");
                    // 切回选点模式 + 开启远景模式 + 超距红圈
                    AimSettings.SetCached(AimMode.Point);
                    EventBus.Publish(BattleEvents.CameraOverviewToggleRequested);
                    Vector3 farDir = (enemy.transform.position - actor.transform.position);
                    farDir.y = 0f;
                    if (farDir.sqrMagnitude < 0.01f) farDir = Vector3.forward;
                    interaction.ReviewPointAimWorldTarget = actor.transform.position + farDir.normalized * 45f;
                    Step = 4;
                    WaitTicks = 75;
                    break;

                case 4:
                    CaptureToFile("03-aim-overview-clamped.png");
                    // 关闭远景，切入跳跃瞄准（向敌方方向邻近高台/陆地起跳）
                    EventBus.Publish(BattleEvents.CameraOverviewToggleRequested);
                    interaction.CancelOperation();
                    interaction.SelectThrowSelf();
                    Vector3 jumpSpot = FindJumpSpot(battle, actor, enemy);
                    interaction.ReviewPointAimWorldTarget = jumpSpot;
                    Step = 5;
                    WaitTicks = 60;
                    break;

                case 5:
                    // 开始录制跳跃动画 GIF（保留约 0.45s 瞄准预览，随后起跳至落定 + 0.65s）
                    _recorder.Begin(Path.Combine(OutputDir, "jump-frames"));
                    _fired = false;
                    _fireTime = Time.time + 0.45f;
                    _settleStopTime = -1f;
                    Step = 6;
                    break;

                case 6:
                    if (!_fired && Time.time >= _fireTime)
                    {
                        _fired = true;
                        interaction.ConfirmOperationFromUi();
                    }
                    else if (_fired && interaction.State != InteractionState.Executing)
                    {
                        if (_settleStopTime < 0f)
                            _settleStopTime = Time.time + 0.65f;
                        if (Time.time >= _settleStopTime || !_recorder.Recording)
                        {
                            _recorder.End();
                            Step = 7;
                            WaitTicks = 15;
                        }
                    }
                    else if (!_recorder.Recording)
                    {
                        Step = 7;
                        WaitTicks = 15;
                    }
                    break;

                case 7:
                    // 跳跃落地后角色仍可攻击（SettledCanAct），切炮弹瞄准敌方并录制投掷命中 GIF
                    CrewBase currentActor = interaction.SelectedCharacter != null
                        ? interaction.SelectedCharacter
                        : battle.CurrentTurnCenterUnit;
                    CrewBase currentEnemy = FindFirstEnemy(currentActor);
                    if (currentActor == null || currentEnemy == null
                        || !interaction.SelectWeapon(WeaponId.Cannonball))
                    {
                        Debug.LogWarning("[ThrowReviewCapture] 跳过投掷 GIF：跳跃后未能切换炮弹操作。");
                        interaction.ReviewPointAimWorldTarget = null;
                        Finish();
                        return;
                    }
                    interaction.ReviewPointAimWorldTarget = currentEnemy.transform.position;
                    Step = 8;
                    WaitTicks = 45;
                    break;

                case 8:
                    _recorder.Begin(Path.Combine(OutputDir, "throw-frames"));
                    _fired = false;
                    _fireTime = Time.time + 0.45f;
                    _settleStopTime = -1f;
                    Step = 9;
                    break;

                case 9:
                    if (!_fired && Time.time >= _fireTime)
                    {
                        _fired = true;
                        interaction.ConfirmOperationFromUi();
                    }
                    else if (_fired && interaction.State != InteractionState.Executing)
                    {
                        if (_settleStopTime < 0f)
                            _settleStopTime = Time.time + 0.85f;
                        if (Time.time >= _settleStopTime || !_recorder.Recording)
                        {
                            _recorder.End();
                            interaction.ReviewPointAimWorldTarget = null;
                            Finish();
                        }
                    }
                    else if (!_recorder.Recording)
                    {
                        interaction.ReviewPointAimWorldTarget = null;
                        Finish();
                    }
                    break;
            }
        }

        static Vector3 FindJumpSpot(BattleController battle, CrewBase actor, CrewBase enemy)
        {
            Vector3 toEnemy = (enemy.transform.position - actor.transform.position);
            toEnemy.y = 0f;
            if (toEnemy.sqrMagnitude < 0.01f) toEnemy = Vector3.forward;
            Vector3 baseDir = toEnemy.normalized;

            float[] angles = { 0f, -25f, 25f, -50f, 50f, -75f, 75f, -105f, 105f, 135f, -135f };
            float[] dists = { 10.5f, 9f, 7.5f, 6f };
            CrewBase[] crews = Object.FindObjectsByType<CrewBase>(FindObjectsSortMode.None);
            Vector3[] simBuf = new Vector3[StandardThrowRules.PreviewMaxSteps];

            foreach (float d in dists)
            {
                foreach (float deg in angles)
                {
                    Vector3 dir = Quaternion.Euler(0f, deg, 0f) * baseDir;
                    Vector3 probe = actor.transform.position + dir * d;
                    float sy = LevelGeometry.GroundTopY;
                    bool isVoid = false;
                    if (battle.PhysicsWorld != null)
                        sy = battle.PhysicsWorld.SampleSurfaceY(probe.x, probe.z, out _, out isVoid);
                    if (isVoid || sy <= LevelGeometry.WaterSurfaceY + 0.4f)
                        continue;

                    Vector3 groundTarget = new Vector3(probe.x, sy, probe.z);
                    bool nearCrew = false;
                    foreach (CrewBase c in crews)
                    {
                        if (c == null || !c.Alive) continue;
                        Vector2 diff = new Vector2(c.transform.position.x - probe.x, c.transform.position.z - probe.z);
                        if (diff.magnitude < 2.2f)
                        {
                            nearCrew = true;
                            break;
                        }
                    }
                    if (nearCrew) continue;

                    Vector3 origin = actor.transform.position;
                    Vector3 jumpTarget = groundTarget + Vector3.up * actor.WorldHalfExtents.y;
                    jumpTarget = JumpRules.ClampTarget(origin, jumpTarget, out _);
                    Vector3 vel = JumpRules.LaunchVelocity(origin, jumpTarget);
                    if (battle.PhysicsWorld != null && ThrowTrajectory.Simulate(
                        battle.PhysicsWorld, origin, vel, actor.WorldHalfExtents,
                        StandardThrowRules.LaunchGravityY, true, 0.25f, 0f, 0,
                        actor.CrewId, simBuf, out _, out BallisticHit hit, out _))
                    {
                        if (hit.Kind == BallisticHitKind.Floor
                            && Vector3.Distance(hit.SurfacePoint, groundTarget) < 1.25f)
                        {
                            return groundTarget;
                        }
                    }
                }
            }

            return actor.transform.position + baseDir * 8f;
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
            _recorder = _uiCamGo.AddComponent<GifRecorderBehaviour>();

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

        static void CaptureToFile(string fileName)
        {
            string path = Path.Combine(OutputDir, fileName);
            CaptureToPng(path);
            Debug.Log("[ThrowReviewCapture] 已写入 " + path);
        }

        static void CaptureToPng(string fullPath)
        {
            Canvas.ForceUpdateCanvases();
            float zoom = Mathf.Max(1f, PixelartZoom.Current);
            Shader.SetGlobalFloat(RenderGlobals.PixelartZoomId, zoom);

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

            Directory.CreateDirectory(Path.GetDirectoryName(fullPath));
            File.WriteAllBytes(fullPath, final.EncodeToPNG());

            Object.DestroyImmediate(ui);
            Object.DestroyImmediate(world);
            Object.DestroyImmediate(final);
        }

        static void Finish()
        {
            Armed = false;
            if (_recorder != null) _recorder.End();
            if (_hasSavedAimMode)
            {
                AimSettings.SetCached(_savedAimMode);
                _hasSavedAimMode = false;
            }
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
