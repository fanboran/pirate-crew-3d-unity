using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using CheckersBrawl.Core;
using CheckersBrawl.Rendering.PostLine;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace CheckersBrawl.Battle
{
    /// <summary>发行包隔离探针：观察自然 PlayerLoop 的提交，不自行渲染、不改渲染器或画质。</summary>
    [DefaultExecutionOrder(-1000)]
    internal sealed class LocalDuelSnowOrbit : MonoBehaviour
    {
        const float HeavyYaw = 54f;
        const float DegreesPerSecond = 75f;
        const int MinHold = 24, MinMatched = 8;
        static readonly FieldInfo IntentField = typeof(BattleInteractionController)
            .GetField("_intent", BindingFlags.NonPublic | BindingFlags.Instance);
        static readonly object IdleIntent = default(BattleIntentFrame);
        readonly object[] _dragIntents = new object[201];
        BattleInteractionController _input;
        Camera _main;
        bool _drag;
        int _phase;
        RenderFrame _pending;
        readonly List<RenderFrame> _frames = new List<RenderFrame>(1024);

        struct RenderFrame
        {
            public int Id, Phase, Width, Height, MainBegin, MainEnd, PostLine, TopView, UnexpectedCameras;
            public long MainStart, MainFinish, TopViewStart, TopViewTicks, PostLineStart, PostLineQueued;
            public long PreviousDrawCalls, PreviousTriangles;
            public float Yaw, Pitch, Ortho;
            public Vector3 Position;
        }

        internal static bool Requested(BattleController battle) =>
            LocalDuel.IsMenuProbe && battle != null && battle.LevelNumber == 6 &&
            CommandLineOptions.Has(ToolFlags.DuelOrbitProbe);

        internal static IEnumerator Run(BattleController battle, BattleInteractionController input, string folder, Action<bool> completion)
        {
            if (!Requested(battle)) yield break;
            var probe = battle.gameObject.AddComponent<LocalDuelSnowOrbit>();
            probe._input = input;
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || input == null || IntentField == null)
            {
                probe.Write(folder, "no-graphics-device-or-input");
                Destroy(probe);
                completion(false);
                yield break;
            }

            // Both phases use the same field write and preboxed inputs, not per-frame reflection allocations.
            for (int i = 0; i < probe._dragIntents.Length; ++i)
                probe._dragIntents[i] = new BattleIntentFrame
                {
                    OrbitDragHeld = true, LookYawDelta = DegreesPerSecond * i * .0005f
                };
            double warmEnd = Time.realtimeSinceStartupAsDouble + 5d;
            do
            {
                yield return null;
                probe._main = Camera.main;
            }
            while ((probe._main == null || battle.IsAnythingActive()) && Time.realtimeSinceStartupAsDouble < warmEnd);
            if (probe._main == null || battle.IsAnythingActive())
            {
                probe.Write(folder, "battle-not-ready");
                Destroy(probe);
                completion(false);
                yield break;
            }

            // Manual takeover happens before both holds: don't compare the special opening framing to manual orbit.
            probe._drag = true;
            yield return new WaitForSecondsRealtime(.4f);
            probe._drag = false;
            yield return new WaitForSecondsRealtime(.75f);

            using var calls = OpenCounter("Draw Calls Count");
            using var triangles = OpenCounter("Triangles Count");
            void Begin(ScriptableRenderContext _, Camera c) => probe.OnBegin(c, calls, triangles);
            void End(ScriptableRenderContext _, Camera c) => probe.OnEnd(c);
            RenderPipelineManager.beginCameraRendering += Begin;
            RenderPipelineManager.endCameraRendering += End;
            PostLineRendererFeature.ProbePostLineSubmission += probe.OnPostLine;
            bool reached = false;
            try
            {
                probe._phase = 1;
                yield return new WaitForSecondsRealtime(2f);
                probe._phase = 0;
                probe._drag = true;
                double reachEnd = Time.realtimeSinceStartupAsDouble + 9d;
                while (Mathf.Abs(Mathf.DeltaAngle(Yaw(probe._main), HeavyYaw)) > 8f &&
                       Time.realtimeSinceStartupAsDouble < reachEnd)
                    yield return null;
                reached = Mathf.Abs(Mathf.DeltaAngle(Yaw(probe._main), HeavyYaw)) <= 8f;
                probe._drag = false;
                yield return new WaitForSecondsRealtime(.75f);
                if (reached)
                {
                    probe._phase = 2;
                    yield return new WaitForSecondsRealtime(2f);
                    probe._phase = 3;
                    probe._drag = true;
                    yield return new WaitForSecondsRealtime(7f);
                }
            }
            finally
            {
                probe._drag = false;
                probe._phase = 0;
                probe.SealFrame();
                RenderPipelineManager.beginCameraRendering -= Begin;
                RenderPipelineManager.endCameraRendering -= End;
                PostLineRendererFeature.ProbePostLineSubmission -= probe.OnPostLine;
            }

            bool valid = probe.Write(folder, reached ? null : "native-drag-did-not-reach-heavy-yaw");
            Destroy(probe);
            completion(valid);
        }

        void LateUpdate()
        {
            if (_input == null || _dragIntents[0] == null) return;
            int bin = Mathf.Clamp(Mathf.RoundToInt(Time.unscaledDeltaTime * 2000f), 0, _dragIntents.Length - 1);
            IntentField.SetValue(_input, _drag ? _dragIntents[bin] : IdleIntent);
        }

        void OnBegin(Camera c, ProfilerRecorder calls, ProfilerRecorder triangles)
        {
            if (_phase == 0 || c == null) return;
            if (_pending.Id != Time.frameCount || _pending.Phase != _phase)
            {
                SealFrame();
                _pending.Id = Time.frameCount;
                _pending.Phase = _phase;
                _pending.PreviousDrawCalls = Value(calls);
                _pending.PreviousTriangles = Value(triangles);
            }

            if (c == _main)
            {
                _pending.MainBegin++;
                _pending.MainStart = Stopwatch.GetTimestamp();
                _pending.Yaw = Yaw(c);
                _pending.Pitch = c.transform.eulerAngles.x;
                _pending.Ortho = c.orthographicSize;
                _pending.Position = c.transform.position;
                _pending.Width = c.pixelWidth;
                _pending.Height = c.pixelHeight;
            }
            else if (c.name == "MinimapTopViewCamera")
            {
                _pending.TopView++;
                _pending.TopViewStart = Stopwatch.GetTimestamp();
            }
            else _pending.UnexpectedCameras++;
        }

        void OnEnd(Camera c)
        {
            if (_phase == 0 || _pending.Id != Time.frameCount || c == null) return;
            if (c == _main)
            {
                _pending.MainEnd++;
                _pending.MainFinish = Stopwatch.GetTimestamp();
            }
            else if (c.name == "MinimapTopViewCamera" && _pending.TopViewStart > 0)
                _pending.TopViewTicks += Stopwatch.GetTimestamp() - _pending.TopViewStart;
        }

        void OnPostLine(Camera c, bool submitted)
        {
            if (c != _main || _phase == 0 || _pending.Id != Time.frameCount) return;
            if (submitted)
            {
                _pending.PostLine++;
                _pending.PostLineQueued = Stopwatch.GetTimestamp();
            }
            else _pending.PostLineStart = Stopwatch.GetTimestamp();
        }

        void SealFrame()
        {
            if (_pending.Phase != 0) _frames.Add(_pending);
            _pending = default;
        }

        bool Write(string folder, string invalid)
        {
            var csv = new StringBuilder().AppendLine("phase,unity_frame,yaw_deg,pitch_deg,x,y,z,ortho,pixel_w,pixel_h," +
                "main_begin,main_end,main_postline,mini_renders,other_cameras,main_begin_to_end_cpu_wall_ms," +
                "main_postline_queue_cpu_wall_ms,mini_cpu_wall_ms,rendered_main_interval_wall_ms," +
                "previous_engine_draw_calls,previous_engine_triangles,match");
            int[] first = { -1, -1, -1, -1 }, last = { -1, -1, -1, -1 }, complete = new int[4];
            int duplicate = 0, matched = 0, matchedClean = 0, heavyClean = 0;
            var stationaryCpu = new List<double>();
            var movingCpu = new List<double>();
            var stationaryPost = new List<double>();
            var movingPost = new List<double>();
            RenderFrame? heavy = null;
            long previousMain = 0;
            int previousPhase = 0;
            foreach (var f in _frames)
                if (f.Phase == 2 && Complete(f)) { heavy = f; break; }

            foreach (var f in _frames)
            {
                int phase = f.Phase;
                if (first[phase] < 0) first[phase] = f.Id;
                last[phase] = f.Id;
                if (f.MainBegin > 1 || f.MainEnd > 1 || f.PostLine > 1) duplicate++;
                bool validFrame = Complete(f);
                string match = "-";
                double gap = -1d;
                if (validFrame)
                {
                    complete[phase]++;
                    if (previousPhase == phase) gap = Ms(f.MainStart - previousMain);
                    previousMain = f.MainStart;
                    previousPhase = phase;
                    if (phase == 2 && f.TopView == 0 && f.UnexpectedCameras == 0 &&
                        heavy is RenderFrame anchor && SameFraming(f, anchor))
                    {
                        heavyClean++;
                        stationaryCpu.Add(Ms(f.MainFinish - f.MainStart));
                        stationaryPost.Add(Ms(f.PostLineQueued - f.PostLineStart));
                    }
                    if (phase == 3 && heavy is RenderFrame h && SameFraming(f, h))
                    {
                        matched++;
                        bool withoutAux = f.TopView == 0 && f.UnexpectedCameras == 0;
                        if (withoutAux)
                        {
                            matchedClean++;
                            movingCpu.Add(Ms(f.MainFinish - f.MainStart));
                            movingPost.Add(Ms(f.PostLineQueued - f.PostLineStart));
                        }
                        match = withoutAux ? "heavy-clean" : "heavy-aux";
                    }
                }

                csv.Append(FormattableString.Invariant(
                    $"{phase},{f.Id},{f.Yaw:F4},{f.Pitch:F4},{f.Position.x:F4},{f.Position.y:F4},{f.Position.z:F4},{f.Ortho:F4},{f.Width},{f.Height},"));
                csv.Append(FormattableString.Invariant(
                    $"{f.MainBegin},{f.MainEnd},{f.PostLine},{f.TopView},{f.UnexpectedCameras},{(validFrame ? Ms(f.MainFinish - f.MainStart) : -1d):F4},"));
                csv.Append(FormattableString.Invariant(
                    $"{(validFrame ? Ms(f.PostLineQueued - f.PostLineStart) : -1d):F4},{Ms(f.TopViewTicks):F4},{gap:F4},"));
                csv.AppendLine(FormattableString.Invariant($"{f.PreviousDrawCalls},{f.PreviousTriangles},{match}"));
            }

            bool continuous = true;
            for (int i = 1; i <= 3; i++)
                continuous &= first[i] >= 0 && complete[i] >= .8 * (last[i] - first[i] + 1);
            if (invalid == null && (complete[1] < MinHold || complete[2] < MinHold || complete[3] < 48 ||
                matchedClean < MinMatched || heavyClean < MinHold / 2 || duplicate != 0 || !continuous))
                invalid = "insufficient-single-main-submissions-or-matched-coverage";
            bool valid = invalid == null;
            try
            {
                File.WriteAllText(Path.Combine(folder, "snow-orbit.csv"), csv.ToString(), new UTF8Encoding(false));
                File.WriteAllLines(Path.Combine(folder, "snow-orbit-summary.txt"), new[]
                {
                    $"valid={valid}; reason={invalid ?? "ok"}; build={Application.buildGUID}; dev={UnityEngine.Debug.isDebugBuild}",
                    $"graphics={SystemInfo.graphicsDeviceType}; gpu={SystemInfo.graphicsDeviceName}; screen={Screen.width}x{Screen.height}; " +
                    $"vsync={QualitySettings.vSyncCount}; targetFrameRate={Application.targetFrameRate}",
                    $"hold_reference={complete[1]}; hold_heavy={complete[2]}; drag={complete[3]}; matched_heavy={matched}; " +
                    $"matched_clean={matchedClean}; hold_heavy_clean={heavyClean}; duplicates={duplicate}; cadence_usable={continuous}",
                    valid ? Describe("hold_main_cpu_wall_ms", stationaryCpu) : "inconclusive; no derived statistics",
                    valid ? Describe("drag_main_cpu_wall_ms", movingCpu) : "-",
                    valid ? Describe("hold_postline_queue_cpu_wall_ms", stationaryPost) : "-",
                    valid ? Describe("drag_postline_queue_cpu_wall_ms", movingPost) : "-",
                    "单次生产主相机 SRP begin/end 和真实 PostLine 命令入队交叉核对；无手工画相机。不是 GPU 计时或显示器呈现帧率。",
                    "main_begin_to_end 是 CPU 侧渲染调用链墙时（含等候），不是纯 CPU 忙时；PostLine 只记 CPU 侧组装和命令入队，不是后处理 GPU 时间。",
                    "previous_engine_* 是上一完成引擎帧的全局计数，不能按相机归因。-1 为缺测；不提供显示器 FPS、GPU 时长或相机独占的几何统计。",
                    "phase 1=参考静止，2=重扇区静止，3=真实拖动。相近机位应比较重扇区严格配对行，并优先排除小地图/第二镜头样本。",
                }, new UTF8Encoding(false));
            }
            catch (Exception e)
            {
                invalid = "write-error:" + e.GetType().Name;
                valid = false;
            }
            var status = $"[LocalDuelOrbit] valid={valid} reason={invalid ?? "ok"} hold={complete[2]} drag={complete[3]} " +
                $"matchedNoAux={matchedClean} duplicates={duplicate} output={folder}";
            if (valid) UnityEngine.Debug.Log(status);
            else UnityEngine.Debug.LogError(status);
            return valid;
        }

        static bool SameFraming(RenderFrame a, RenderFrame b) =>
            Mathf.Abs(Mathf.DeltaAngle(a.Yaw, b.Yaw)) <= 7f && Mathf.Abs(a.Pitch - b.Pitch) < .1f &&
            Mathf.Abs(a.Ortho - b.Ortho) < .04f && (a.Position - b.Position).sqrMagnitude < 25f &&
            a.Width == b.Width && a.Height == b.Height;

        static bool Complete(RenderFrame f) => f.MainBegin == 1 && f.MainEnd == 1 && f.PostLine == 1 &&
            f.Width > 1 && f.Height > 1 && f.MainFinish >= f.PostLineQueued &&
            f.PostLineQueued >= f.PostLineStart && f.PostLineStart >= f.MainStart;

        static string Describe(string label, List<double> values)
        {
            values.Sort();
            var m = values[((values.Count + 1) / 2) - 1];
            var p = values[(int)Math.Ceiling(values.Count * .95d) - 1];
            return FormattableString.Invariant($"{label}: n={values.Count}; p50={m:F3}; p95={p:F3}");
        }
        static ProfilerRecorder OpenCounter(string name)
        {
            try { return ProfilerRecorder.StartNew(ProfilerCategory.Render, name, 1); }
            catch (ArgumentException) { return default; }
            catch (InvalidOperationException) { return default; }
        }

        static long Value(ProfilerRecorder r) => r.Valid && r.Count > 0 ? r.LastValue : -1;
        static double Ms(long ticks) => 1000d * ticks / Stopwatch.Frequency;
        static float Yaw(Camera c) => Mathf.Atan2(c.transform.forward.x, c.transform.forward.z) * Mathf.Rad2Deg;
    }
}
