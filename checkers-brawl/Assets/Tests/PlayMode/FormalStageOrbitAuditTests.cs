using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Levels;
using CheckersBrawl.Core;
using CheckersBrawl.SceneArt;
using NUnit.Framework;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
using Debug = UnityEngine.Debug;

namespace CheckersBrawl.Tests
{
    // 测量生产 Battle 镜头的原生意图处理。性能采样期间不抓图、不改画布、不强制逐帧时间。
    public sealed class FormalStageOrbitAuditTests
    {
        const string AuditPath = "PC3D_STAGE_ORBIT_AUDIT_DIR";
        const string ForceDraw = "PC3D_STAGE_ORBIT_FORCE_DRAW";
        const string Matched = "PC3D_STAGE_ORBIT_MATCHED";
        const string SoftwareSamples = "PC3D_STAGE_ORBIT_WARP_SAMPLE";
        static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
        static string _startupSave;

        [GameBootstrap(GameBootstrapPhase.Initialize, order: -90)]
        static void IsolateSave()
        {
            if (!Application.isBatchMode || string.IsNullOrEmpty(Environment.GetEnvironmentVariable(AuditPath))) return;
            _startupSave = Path.Combine(Path.GetTempPath(), "pc3d-stage-orbit-audit-" + Guid.NewGuid().ToString("N"));
            SaveManager.Instance.SaveRootPath = _startupSave;
        }

        [UnityTest] public IEnumerator L06_PolarOrrery_OrbitAudit() => Audit(6);
        [UnityTest] public IEnumerator L05_Sunfall_OrbitAudit() => Audit(5);

        static IEnumerator Audit(int level)
        {
            string path = Environment.GetEnvironmentVariable(AuditPath);
            if (string.IsNullOrWhiteSpace(path)) Assert.Ignore($"设 {AuditPath} 指定本次证据目录才实测。");
            Assert.IsTrue(Application.isBatchMode && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null,
                "必须用单独有图形设备批处理，不读取用户当前窗口");
            Assert.IsFalse(string.IsNullOrEmpty(_startupSave), "启动期临时存档未接线，不使用用户默认档");
            if (Environment.GetEnvironmentVariable(SoftwareSamples) == "1")
                Assert.IsTrue(level == 6 && Environment.GetEnvironmentVariable(Matched) == "1" &&
                    SystemInfo.graphicsDeviceType == GraphicsDeviceType.Direct3D11 &&
                    SystemInfo.graphicsDeviceName.IndexOf("Microsoft Basic Render", StringComparison.OrdinalIgnoreCase) >= 0,
                    "软件取样只在显式 WARP 的同角对照下运行；其他设备不能回退尝试");
            Directory.CreateDirectory(path);
            Assert.IsTrue(PendingLevel.SetPending(level));
            yield return SceneManager.LoadSceneAsync(SceneNames.Battle, LoadSceneMode.Single);
            yield return null;
            yield return SceneFlowTests.WaitForTransitionEnd();

            var battle = Object.FindObjectOfType<BattleController>();
            var rig = Object.FindObjectOfType<BattleCameraDriver>();
            var input = Object.FindObjectOfType<BattleInteractionController>();
            var cam = Camera.main;
            Assert.NotNull(battle);
            Assert.AreEqual(level, battle.LevelNumber);
            Assert.NotNull(cam);
            Assert.NotNull(rig);
            Assert.NotNull(input);
            var injector = rig.gameObject.AddComponent<OrbitIntent>();
            injector.Controller = input;
            string prefix = $"L{level:D2}";
            var meshes = Object.FindObjectsOfType<MeshRenderer>(true)
                .Where(r => r.name.StartsWith("Shelf_", StringComparison.Ordinal) ||
                    r.name.StartsWith("Bastion_", StringComparison.Ordinal) ||
                    r.name.StartsWith("Horizon_", StringComparison.Ordinal) ||
                    r.name == "Ash" || r.name == "Haze" || r.name == "Falls" || r.name == "Bombs")
                .ToArray();
            Assert.IsNotEmpty(meshes);
            var frames = new StringBuilder().AppendLine(
                "phase,frame,yaw_deg,wall_ms,cpu_ms,gpu_ms,main_ns,render_ns,draw_calls,triangles,camera_render_cpu_ms");
            var cuts = new StringBuilder().AppendLine(
                "phase,yaw_deg,renderer,source_triangles,active,near_m,far_m,min_depth_m,max_depth_m,frustum_aabb");
            try
            {
                yield return new WaitForSecondsRealtime(1.5f);
                Assert.IsTrue(battle.AllCrews.Count == 8 && battle.AllCrews.All(c => c != null && c.Alive && c.IsGrounded),
                    "正式关 4+4 开局无首轮输入应都生还并有真实支撑");
                if (level == 6 && Environment.GetEnvironmentVariable(Matched) == "1")
                {
                    yield return MeasureMatched(cam, injector, path);
                    yield break;
                }
                File.WriteAllLines(Path.Combine(path, prefix + "-settings.txt"), new[]
                {
                    $"editor={Application.isEditor}", $"screen={Screen.width}x{Screen.height}",
                    $"window={cam.pixelWidth}x{cam.pixelHeight}", $"vsync={QualitySettings.vSyncCount}",
                    $"targetFrameRate={Application.targetFrameRate}", $"gpu={SystemInfo.graphicsDeviceName}",
                    $"controlled_draw={Environment.GetEnvironmentVariable(ForceDraw) == "1"}; target=1280x720",
                    "camera_render_cpu_ms 是真相机逐样本绘制调用耗时，不是 GPU 或实际显示帧率。-1 为缺测。"

                });
                yield return Measure("still", 2.1f, 0f, cam, rig, injector, meshes, frames, cuts);
                yield return Measure("orbit", 6.8f, 310f, cam, rig, injector, meshes, frames, cuts);
                if (level == 6)
                {
                    // 诊断对照而不是修图：只关建筑 Renderer，物体、碰撞、场景和相机输入不变。
                    var buildings = Object.FindObjectsOfType<PolarOrreryMotion>().Single()
                        .GetComponentsInChildren<MeshRenderer>(true)
                        .Where(r => r.name.StartsWith("Bastion_", StringComparison.Ordinal) && r.enabled).ToArray();
                    try
                    {
                        foreach (var r in buildings) r.enabled = false;
                        yield return new WaitForSecondsRealtime(1f);
                        yield return Measure("orbit-no-buildings", 6.8f, 310f, cam, rig, injector, meshes, frames, cuts);
                    }
                    finally { foreach (var r in buildings) if (r != null) r.enabled = true; }
                }
                Debug.Log($"[StageOrbitAudit] {prefix} 原生运动与相对帧耗采样完成。");

                if (!string.IsNullOrWhiteSpace(DemoCapture.EvidenceDir))
                {
                    // 原生未改机位截一张，额外取证用同尺寸，不计入性能；同世界尺幅对比近裁切。
                    yield return DemoCapture.Observe(prefix + "-native-live");
                    var focus = rig.GoalPosition;
                    float ortho = cam.orthographicSize;
                    float currentInternalYaw = (float)typeof(BattleCameraDriver).GetField("_yaw",
                        BindingFlags.Instance | BindingFlags.NonPublic).GetValue(rig);
                    rig.ApplyCaptureFraming(focus, ortho);
                    for (int i = 0; i < 4; i++)
                    {
                        float yaw = currentInternalYaw + i * 90f;
                        rig.ApplyCaptureYaw(yaw, focus, CameraFraming.BaseDistance);
                        yield return DemoCapture.Observe($"{prefix}-view{i}-30m");
                        if (level == 6)
                        {
                            rig.ApplyCaptureYaw(yaw, focus, CameraFraming.BaseDistance + 24f);
                            yield return DemoCapture.Observe($"{prefix}-view{i}-54m");
                        }
                    }
                    if (Environment.GetEnvironmentVariable("PC3D_STAGE_ORBIT_DETAIL") == "1")
                    {
                        if (level == 6)
                        {
                            var overview = new Vector3(46f, 6f, 37f);
                            rig.ApplyCaptureFraming(overview, 34f);
                            rig.ApplyCaptureYaw(45f, overview, 82f);
                            yield return DemoCapture.Observe("L06-complete-45");
                            var station = meshes.First(r => r.name == "Bastion_StationArchive").bounds.center - Vector3.up * .8f;
                            rig.ApplyCaptureFraming(station, 8f);
                            rig.ApplyCaptureYaw(-45f, station, 36f);
                            yield return DemoCapture.Observe("L06-station-foundation");
                        }
                        else
                        {
                            Vector3 vent = new Vector3(25.5f, 8.2f, 13.1f);
                            rig.ApplyCaptureFraming(vent, 11.5f);
                            rig.ApplyCaptureYaw(0f, vent, 36f);
                            yield return DemoCapture.Observe("L05-vent-front");
                            rig.ApplyCaptureYaw(90f, vent, 36f);
                            yield return DemoCapture.Observe("L05-vent-side");
                        }
                    }
                }
            }
            finally
            {
                File.WriteAllText(Path.Combine(path, prefix + "-frames.csv"), frames.ToString());
                File.WriteAllText(Path.Combine(path, prefix + "-bounds.csv"), cuts.ToString());
                Object.Destroy(injector);
                PendingLevel.ClearPending();
            }
        }

        // 固定开局方向 / 固定 R33 重扇区 / 真拖动经过同样方向。测试仅在显式有图批处理下
        // 走既有 Battle，关闭主相机自动重复绘制，保留真实小地图。不同方向不可直接当成“运动开销”。
        static IEnumerator MeasureMatched(Camera cam, OrbitIntent input, string path)
        {
            var data = new StringBuilder().AppendLine(
                "phase,unity_frame,yaw_deg,x,y,z,ortho,manual_draw_cpu_ms,mini_renders_since_previous_sample," +
                "previous_draw_calls,previous_triangles,previous_outline_scan_ns,previous_weather_motion_ns," +
                "previous_snow_upload_ns,previous_canvas_config_ns,previous_gc_bytes");
            RenderTexture priorTarget = cam.targetTexture;
            bool wasEnabled = cam.enabled;
            var target = RenderTexture.GetTemporary(1280, 720, 24, RenderTextureFormat.ARGB32);
            int minimapRenders = 0;
            int mainRenders = 0, completed = 0, post = 0, postBegan = 0;
            bool bench = Environment.GetEnvironmentVariable(SoftwareSamples) == "1";
            // PlayMode 程序集不依赖 URP。只在软件采样时订阅与发行探针相同的命令入队事件。
            var postLine = bench ? Type.GetType("CheckersBrawl.Rendering.PostLine.PostLineRendererFeature, CheckersBrawl.Rendering", true)
                .GetEvent("ProbePostLineSubmission", BindingFlags.Public | BindingFlags.Static) : null;
            Action<Camera, bool> queued = (c, submitted) =>
            {
                if (c != cam) return;
                if (submitted) post++; else postBegan++;
            };
            void TrackEnd(ScriptableRenderContext _, Camera c) { if (c == cam) completed++; }
            if (bench) Assert.IsNotNull(postLine);
            void TrackCamera(ScriptableRenderContext _, Camera candidate)
            {
                if (candidate == cam) mainRenders++;
                else if (candidate != null && candidate.name == "MinimapTopViewCamera") minimapRenders++;
            }
            postLine?.AddEventHandler(null, queued);
            if (bench) RenderPipelineManager.endCameraRendering += TrackEnd;
            RenderPipelineManager.beginCameraRendering += TrackCamera;
            cam.targetTexture = target;
            cam.enabled = false;
            float opening = ActualYaw(cam), peak = opening, nearestOpening = 360f, nearestPeak = 360f, rotation = 0f;
            try
            {
                // 保证剖析标记先在真实渲染路径注册，再开始订阅；这帧不记样本。
                cam.Render();
                Assert.AreEqual(1, mainRenders, "受控相机未经过正式 SRP");
                if (bench)
                {
                    Assert.IsTrue(completed == 1 && postBegan == 1 && post == 1, "预热未完整经过主镜和 PostLine");
                    VerifyOutput(target); // 只读真主相机目标，置于所有计时窗外。
                }
                using var registry = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "CheckersBrawl.PostLine.RegistryScan", 1);
                using var motion = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "CheckersBrawl.Polar.Motion", 1);
                using var snow = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "CheckersBrawl.Polar.SnowUpload", 1);
                using var canvas = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "CheckersBrawl.PostLine.CanvasConfig", 1);
                using var calls = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count", 1);
                using var triangles = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count", 1);
                using var gc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 1);

                foreach (string phase in new[] { "hold-opening", "hold-heavy-sector", "drag-same-angles" })
                {
                    if (phase == "hold-heavy-sector")
                    {
                        // 用真实拖动进入重扇区，再松手，让生产镜头平滑收口。
                        // 不调用抓图的镜头强制锁定，也不更改场景物体可见性。
                        double deadline = Time.realtimeSinceStartupAsDouble + (bench ? 35d : 9d);
                        input.Moving = true;
                        while (Mathf.Abs(Mathf.DeltaAngle(ActualYaw(cam), 54f)) > 8f
                            && Time.realtimeSinceStartupAsDouble < deadline)
                            yield return null;
                        Assert.LessOrEqual(Mathf.Abs(Mathf.DeltaAngle(ActualYaw(cam), 54f)), 8f,
                            "真实拖动未经过 R33 重扇区");
                        input.Moving = false;
                        yield return new WaitForSecondsRealtime(.5f);
                        peak = ActualYaw(cam);
                    }
                    else if (phase == "drag-same-angles")
                    {
                        input.Moving = true;
                        if (bench) { input.SoftwareSweep = peak; input.SampleCamera = cam; }
                    }

                    double start = Time.realtimeSinceStartupAsDouble, next = start;
                    bool dragging = phase == "drag-same-angles";
                    float pastYaw = ActualYaw(cam);
                    int draws = 0;
                    int prevMinimap = minimapRenders;
                    int paired = 0;
                    Vector3 anchor = cam.transform.position;
                    float width = cam.orthographicSize;
                    // 低吞吐渲染时按已提交、真正画过的帧数和扫角收口，另设硬截止。
                    // 两个软件静止窗同样各 26 次，移动窗至少一圈并经过同一近邻两次。
                    while (bench ? (dragging ? rotation < 370f || draws < 48 : draws < 26) :
                        Time.realtimeSinceStartupAsDouble - start < (dragging ? 7.5d : 1.8d))
                    {
                        yield return null;
                        double now = Time.realtimeSinceStartupAsDouble;
                        if (bench) Assert.Less(now - start, dragging ? 180d : 60d, phase + " 软件采样超时");
                        float yaw = ActualYaw(cam);
                        if (dragging)
                            rotation += Mathf.Abs(Mathf.DeltaAngle(pastYaw, yaw));
                        pastYaw = yaw;
                        if (!bench && now < next) continue;
                        next = now + 1d / 40d;
                        long previousCalls = Value(calls), previousTriangles = Value(triangles), previousRegistry = Value(registry);
                        long previousMotion = Value(motion), previousSnow = Value(snow), previousCanvas = Value(canvas);
                        long previousGc = Value(gc);
                        int mainBefore = mainRenders;
                        int miniBefore = minimapRenders;
                        long began = Stopwatch.GetTimestamp();
                        cam.Render();
                        double ms = (Stopwatch.GetTimestamp() - began) * 1000d / Stopwatch.Frequency;
                        Assert.AreEqual(1, mainRenders - mainBefore, "测量需恰好一次真实主相机提交");
                        Vector3 at = cam.transform.position;
                        if (bench)
                        {
                            Assert.IsTrue(mainRenders == completed && post == completed && postBegan == completed,
                                "主镜结束或 PostLine 提交缺失/重复");
                            if (dragging && Mathf.Abs(Mathf.DeltaAngle(yaw, peak)) <= 7f &&
                                (at - anchor).sqrMagnitude < 25f && Mathf.Abs(cam.orthographicSize - width) < .04f)
                                paired++;
                        }
                        Append(data, phase, Time.frameCount, yaw, at.x, at.y, at.z, cam.orthographicSize, ms,
                            miniBefore - prevMinimap, previousCalls, previousTriangles, previousRegistry,
                            previousMotion, previousSnow, previousCanvas, previousGc);
                        prevMinimap = miniBefore;
                        if (dragging)
                        {
                            nearestOpening = Mathf.Min(nearestOpening, Mathf.Abs(Mathf.DeltaAngle(yaw, opening)));
                            nearestPeak = Mathf.Min(nearestPeak, Mathf.Abs(Mathf.DeltaAngle(yaw, peak)));
                        }
                        draws++;
                    }
                    Assert.Greater(draws, 20, phase + " 真实绘制样本不足");
                    if (bench && dragging)
                        Assert.GreaterOrEqual(paired, 8, "位姿匹配样本不足");
                    Debug.Log($"[MatchedDraw] {phase} draws={draws} matched={paired} angle={ActualYaw(cam):F2}");
                }
                Assert.GreaterOrEqual(rotation, 330f, "真实拖动扫描不足一周");
                Assert.Less(nearestOpening, 8f, "拖动样本未覆盖开局静态角");
                Assert.Less(nearestPeak, 8f, "拖动样本未覆盖重扇区静态角");
            }
            finally
            {
                input.Moving = false;
                RenderPipelineManager.beginCameraRendering -= TrackCamera;
                if (bench) RenderPipelineManager.endCameraRendering -= TrackEnd;
                postLine?.RemoveEventHandler(null, queued);
                cam.targetTexture = priorTarget;
                cam.enabled = wasEnabled;
                RenderTexture.ReleaseTemporary(target);
                File.WriteAllText(Path.Combine(path, "L06-matched-draw.csv"), data.ToString());
                File.WriteAllLines(Path.Combine(path, "L06-matched-settings.txt"), new[]
                {
                    $"software_sample={bench}; renders={mainRenders}; observed_end={completed}; observed_postline={post}; skip_readback_in_timing=True",
                    $"opening_yaw={opening:F3}; heavy_held_yaw={peak:F3}; swept_yaw={rotation:F3}; minimap_real_renders={minimapRenders}",
                    $"gpu={SystemInfo.graphicsDeviceName}; actual_screen={Screen.width}x{Screen.height}; explicit_target=1280x720",
                    "时间不是游玩 FPS 或 GPU 时间；previous_* 来自上一完成帧，不可强归因给当前 Camera.Render。",
                    "只用实际一样的朝向、位置、正交尺幅配对；分析小地图是否采样另看 mini_renders_since_previous_sample。"
                });
            }
        }

        static void VerifyOutput(RenderTexture target)
        {
            RenderTexture previous = RenderTexture.active;
            var read = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            try
            {
                RenderTexture.active = target;
                read.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0, false);
                Color reference = read.GetPixel(0, 0);
                int divergent = 0;
                for (int y = 20; y < target.height; y += 40)
                for (int x = 20; x < target.width; x += 40)
                {
                    Color c = read.GetPixel(x, y);
                    if (Mathf.Abs(reference.r - c.r) + Mathf.Abs(reference.g - c.g) + Mathf.Abs(reference.b - c.b) > .06f)
                        divergent++;
                }
                Assert.Greater(divergent, 36, "软件光栅回读不含足够的有效场景颜色");
            }
            finally { RenderTexture.active = previous; Object.Destroy(read); }
        }

        static IEnumerator Measure(string phase, float seconds, float expectedTurn, Camera cam, BattleCameraDriver rig,
            OrbitIntent input, MeshRenderer[] geometry, StringBuilder frames, StringBuilder cuts)
        {
            using var main = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread", 1);
            using var render = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Render Thread", 1);
            using var calls = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count", 1);
            using var tris = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count", 1);
            var timing = new FrameTiming[1];
            var views = new List<ViewSample>(20);
            var previousTarget = cam.targetTexture;
            bool controlledDraw = Environment.GetEnvironmentVariable(ForceDraw) == "1";
            RenderTexture target = controlledDraw
                ? RenderTexture.GetTemporary(1280, 720, 24, RenderTextureFormat.ARGB32) : null;
            if (target != null) cam.targetTexture = target;
            input.Moving = expectedTurn > 0f;
            float lastYaw = ActualYaw(cam), angle = 0f, nextCut = 0f;
            double start = Time.realtimeSinceStartupAsDouble, nextRender = start;
            int frame = 0, drawn = 0;
            try
            {
                while (Time.realtimeSinceStartupAsDouble - start < seconds)
                {
                    yield return null;
                    double drawMs = -1d;
                    var now = Time.realtimeSinceStartupAsDouble;
                    if (target != null && now >= nextRender)
                    {
                        // 批处理空转帧常完全不渲染；同大小独立 RT 明确绘制每个实际样本。
                        nextRender = now + 1d/40d;
                        long started = Stopwatch.GetTimestamp();
                        cam.Render();
                        drawMs = (Stopwatch.GetTimestamp() - started) * 1000d / Stopwatch.Frequency;
                        drawn++;
                    }
                    FrameTimingManager.CaptureFrameTimings();
                    bool hasTiming = FrameTimingManager.GetLatestTimings(1, timing) == 1;
                    float yaw = ActualYaw(cam);
                    angle += Mathf.Abs(Mathf.DeltaAngle(lastYaw, yaw));
                    lastYaw = yaw;
                    Append(frames, phase, frame++, yaw, 1000 * Time.unscaledDeltaTime,
                        hasTiming ? timing[0].cpuFrameTime : -1d, hasTiming && timing[0].gpuFrameTime > 0 ? timing[0].gpuFrameTime : -1d,
                        Value(main), Value(render), Value(calls), Value(tris), drawMs);
                    if (now - start >= nextCut)
                    {
                        nextCut += .45f;
                        views.Add(new ViewSample(cam, yaw));
                    }
                }
            }
            finally
            {
                input.Moving = false;
                if (target != null)
                {
                    cam.targetTexture = previousTarget;
                    RenderTexture.ReleaseTemporary(target);
                }
            }
            if (controlledDraw) Assert.Greater(drawn, 20, phase + " 显式绘制样本太少");
            foreach (var view in views) SampleBounds(phase, view, geometry, cuts);
            Assert.Greater(frame, 20, phase + " 证据帧太少");
            Assert.GreaterOrEqual(angle, expectedTurn, $"{phase} 没走到足够相机角度；实测 {angle:F1}°");
        }

        static long Value(ProfilerRecorder recorder) => recorder.Valid && recorder.Count > 0 ? recorder.LastValue : -1;

        static float ActualYaw(Camera cam) =>
            Mathf.Atan2(cam.transform.forward.x, cam.transform.forward.z) * Mathf.Rad2Deg;

        readonly struct ViewSample
        {
            internal readonly Matrix4x4 ViewProjection;
            internal readonly Vector3 Position, Forward;
            internal readonly float Near, Far, Yaw;
            internal ViewSample(Camera c, float yaw)
            {
                ViewProjection = c.projectionMatrix * c.worldToCameraMatrix;
                Position = c.transform.position;
                Forward = c.transform.forward;
                Near = c.nearClipPlane;
                Far = c.farClipPlane;
                Yaw = yaw;
            }
        }

        static void SampleBounds(string phase, in ViewSample view, MeshRenderer[] geometry, StringBuilder cuts)
        {
            var planes = GeometryUtility.CalculateFrustumPlanes(view.ViewProjection);
            var origin = view.Position;
            var forward = view.Forward;
            foreach (var renderer in geometry)
            {
                var bounds = renderer.bounds;
                float mid = Vector3.Dot(bounds.center - origin, forward);
                float extent = Vector3.Dot(bounds.extents,
                    new Vector3(Mathf.Abs(forward.x), Mathf.Abs(forward.y), Mathf.Abs(forward.z)));
                var mesh = renderer.GetComponent<MeshFilter>()?.sharedMesh;
                long count = 0;
                if (mesh != null)
                    for (int i = 0; i < mesh.subMeshCount; i++) count += mesh.GetIndexCount(i) / 3;
                Append(cuts, phase, view.Yaw, renderer.name, count, renderer.gameObject.activeInHierarchy && renderer.enabled,
                    view.Near, view.Far, mid - extent, mid + extent,
                    GeometryUtility.TestPlanesAABB(planes, bounds));
            }
        }

        static void Append(StringBuilder sb, params object[] cols) => sb.AppendLine(string.Join(",", cols.Select(c =>
            c is IFormattable f ? f.ToString(null, Invariant) : c.ToString())));

        [DefaultExecutionOrder(-1000)]
        sealed class OrbitIntent : MonoBehaviour
        {
            internal BattleInteractionController Controller;
            internal bool Moving;
            internal float? SoftwareSweep;
            internal Camera SampleCamera;
            static readonly FieldInfo Intent = typeof(BattleInteractionController)
                .GetField("_intent", BindingFlags.Instance | BindingFlags.NonPublic);

            void LateUpdate()
            {
                if (Controller == null || !Moving) return;
                float delta = 75f * Time.unscaledDeltaTime;
                // 不直写角度；重扇区减小每次真实拖动量，避免软件光栅的大帧间隔略过比较窗。
                if (SoftwareSweep.HasValue)
                {
                    float d = Mathf.Abs(Mathf.DeltaAngle(ActualYaw(SampleCamera), SoftwareSweep.Value));
                    delta = Mathf.Min(delta, d <= 13f ? .75f : 7.5f);
                }
                Intent.SetValue(Controller, new BattleIntentFrame { OrbitDragHeld = true, LookYawDelta = delta });
            }
        }
    }
}
