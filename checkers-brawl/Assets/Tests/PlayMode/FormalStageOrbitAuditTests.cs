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
            static readonly FieldInfo Intent = typeof(BattleInteractionController)
                .GetField("_intent", BindingFlags.Instance | BindingFlags.NonPublic);

            void LateUpdate()
            {
                if (Controller != null && Moving)
                    Intent.SetValue(Controller, new BattleIntentFrame
                    { OrbitDragHeld = true, LookYawDelta = 75f * Time.unscaledDeltaTime });
            }
        }
    }
}
