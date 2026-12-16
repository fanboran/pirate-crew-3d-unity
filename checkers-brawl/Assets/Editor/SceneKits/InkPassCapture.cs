using System;
using System.IO;
using System.Collections.Generic;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Terrain;
using CheckersBrawl.Core;
using CheckersBrawl.Data.Levels;
using CheckersBrawl.Rendering.Pixelart;
using CheckersBrawl.SceneArt;
using Unity.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CheckersBrawl.EditorTools
{
    /// <summary>由独立场景进入原生战斗，拍整卷、入口镜头和两岸，并用当前棋子尺寸实测跳跃。</summary>
    [InitializeOnLoad]
    public static class InkPassCapture
    {
        const string Armed = "InkPassCapture.Play";
        static int _frames, _strip, _previous;
        const int AnimationFrames = 64;
        const int SampleRate = 16;
        static float _oldCaptureDelta;
        static bool _sampling;
        static double _expiry;
        static string Folder => Environment.GetEnvironmentVariable("PC3D_INK_OUT")
            ?? Path.GetFullPath(Path.Combine(Application.dataPath, "../../temp/scene-review/ink-pass"));

        static InkPassCapture()
        {
            if (SessionState.GetBool(Armed, false)) Arm();
        }

        public static void BuildAndCapture()
        {
            InkPassBaker.Build();
            Capture();
        }

        public static void Capture()
        {
            EditorSceneManager.OpenScene(SceneNames.PathOf(SceneNames.PixelartInkPass));
            SessionState.SetBool(Armed, true);
            Arm();
            EditorApplication.isPlaying = true;
        }

        static void Arm()
        {
            _frames = 0;
            _strip = 0;
            _previous = -1;
            _sampling = false;
            _expiry = EditorApplication.timeSinceStartup + 150;
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
        }

        static void Tick()
        {
            try
            {
                if (EditorApplication.timeSinceStartup > _expiry)
                    throw new TimeoutException("未进入可拍摄的实战状态");
                if (!EditorApplication.isPlaying || ++_frames < 18) return;
                var game = Object.FindFirstObjectByType<BattleController>();
                var main = Camera.main;
                if (game == null || main == null) return;
                if (_sampling)
                {
                    if (_previous == Time.frameCount) return;
                    _previous = Time.frameCount;
                    string file = "/frame_" + _strip.ToString("D4");
                    Shot(main, "panorama" + file, 0, 0, 12.1f, 26.8f, 30, 45, 1536, 864);
                    Shot(main, "mill" + file, 26.2f, 6.4f, 5.0f, 8.25f, 35, 39, 1344, 756);
                    string stamp = FormattableString.Invariant($"{_strip} {Time.timeAsDouble:F6}\n");
                    foreach (var strip in new[] { "panorama", "mill" })
                        File.AppendAllText(Path.Combine(Folder, strip, "frames.txt"), stamp);
                    if (++_strip == AnimationFrames) Finish(0);
                    return;
                }
                var level = AssetDatabase.LoadAssetAtPath<LevelDefinition>(InkPassBaker.LevelPath).Data;
                if (game.LevelNumber != level.levelNumber || game.AllCrews.Count != level.units.Count)
                    throw new InvalidOperationException("关卡 " + game.LevelNumber + "，棋子 " + game.AllCrews.Count);
                Debug.Log("[InkPass] 实战关卡 " + game.LevelNumber + " 棋子数 " + game.AllCrews.Count);
                Directory.CreateDirectory(Folder);
                Shot(main, "overview", 0, 0, 12.1f, 26.8f, 30, 45, 3840, 2160);
                Shot(main, "battle", 0, 0, 0, main.orthographicSize, original: true);
                Shot(main, "crossing", -17, 6, 5.1f, 9.1f);
                Shot(main, "cliff", -6, 7, 3.5f, 7.5f, 30, 45);
                Shot(main, "monastery", 18, 13.5f, 12.8f, 12.8f);
                Shot(main, "approach", 2, -9, 2.1f, 9.3f, 32, 29);
                Shot(main, "cascade", -21, 15, 7.9f, 8.5f, 34, 50);
                Shot(main, "jetty", -14, -14, 1.8f, 8.6f, 32, 55);
                Shot(main, "wheel", 26.2f, 6.4f, 5.0f, 8.25f, 35, 39);
                Shot(main, "mill-normal", 25, 5, 6.75f, 13.0f, 30, 45, 2560, 1440);
                Shot(main, "mill-side", 26.7f, 6.3f, 4.9f, 8.45f, 35, 22);
                Shot(main, "reverse", 0, 3, 5.6f, 25.6f, 40, 225, 3200, 1800);
                Shot(main, "routes", 0, 0, 3.8f, 26.7f, 79, 45, 3200, 1800);
                foreach (string shaderName in new[] { "PixelInkWash", "PixelInkEscarpment", "PixelInkPass" })
                {
                    var shader = Shader.Find("CheckersBrawl/" + shaderName);
                    if (shader == null || ShaderUtil.ShaderHasError(shader))
                        throw new InvalidOperationException("着色器导入异常 " + shaderName);
                }
                VerifyWheel(Object.FindFirstObjectByType<InkPassWeather>());
                VerifyCrossings(game);
                if (Environment.GetEnvironmentVariable("PC3D_INK_ANIMATION") == "1")
                {
                    foreach (var strip in new[] { "panorama", "mill" })
                    {
                        Directory.CreateDirectory(Path.Combine(Folder, strip));
                        File.WriteAllText(Path.Combine(Folder, strip, "frames.txt"), string.Empty);
                    }
                    _oldCaptureDelta = Time.captureDeltaTime;
                    Time.captureDeltaTime = 1f / SampleRate;
                    _sampling = true;
                    Debug.Log("[InkPass] 实时采样：每秒 " + SampleRate + " 帧。");
                    return;
                }
                Finish(0);
            }
            catch (Exception e)
            {
                Debug.LogError("[InkPass] " + e);
                Finish(1);
            }
        }

        static Vector3 Point(float u, float v, float height) =>
            new Vector3(40 - (u + v) * .70710678f, height, 40 + (u - v) * .70710678f);

        static void Shot(Camera main, string name, float u, float v, float h, float size,
            float pitch = 30, float yaw = 45, int width = 1920, int height = 1080, bool original = false)
        {
            var go = new GameObject("InkPassCapture");
            go.SetActive(false);
            var target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
            var old = RenderTexture.active;
            var texture = new Texture2D(width, height, TextureFormat.RGB24, false);
            try
            {
                var cam = go.AddComponent<Camera>();
                cam.CopyFrom(main);
                cam.enabled = false;
                cam.targetTexture = target;
                cam.aspect = (float)width / height;
                cam.orthographic = true;
                if (!original)
                {
                    cam.nearClipPlane = .25f;
                    cam.farClipPlane = 260;
                    cam.clearFlags = CameraClearFlags.SolidColor;
                    cam.backgroundColor = PixelartStageKit.Hex("EDE5D4");
                    var offset = PixelartPilotScene.CameraDirection(pitch, yaw);
                    go.transform.SetPositionAndRotation(Point(u, v, h) + offset * 94, Quaternion.LookRotation(-offset));
                }
                else go.transform.SetPositionAndRotation(main.transform.position, main.transform.rotation);
                var rig = go.AddComponent<PixelartCameraRig>();
                rig.sun = RenderSettings.sun;
                rig.deriveOrthographicSize = false;
                rig.pixelScale = 2;
                go.SetActive(true);
                cam.orthographicSize = size;
                rig.PushLightGlobals();
                cam.Render();
                RenderTexture.active = target;
                texture.ReadPixels(new Rect(0, 0, width, height), 0, 0, false);
                texture.Apply(false, false);
                string path = Path.Combine(Folder, name + ".png");
                File.WriteAllBytes(path, texture.EncodeToPNG());
                Debug.Log("[InkPass] " + path);
                cam.targetTexture = null;
            }
            finally
            {
                RenderTexture.active = old;
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(texture);
                RenderTexture.ReleaseTemporary(target);
            }
        }

        // 轮叶扫掠包络取整轮的保守外接盒，避免水轮在正视时被岸肩挡住，转动时直接切进两侧崖壁。
        static void VerifyWheel(InkPassWeather weather)
        {
            if (weather == null) throw new InvalidOperationException("未加载塔背泉路。");
            Physics.SyncTransforms();
            var center = weather.waterwheel.position;
            var axis = Point(0, 1, 0) - Point(0, 0, 0);
            var overlaps = Physics.OverlapBox(center, new Vector3(3.2f, 3.2f, .6f),
                Quaternion.LookRotation(axis), BattleLayers.TerrainMask, QueryTriggerInteraction.Ignore);
            if (overlaps.Length > 0)
                throw new InvalidOperationException("水碓转动会切进 " + overlaps[0].transform.parent.name);
            Debug.Log("[InkPass] 水碓轮叶扫掠范围与地形无交叠。");
            (Vector3 source, Vector3 outlet) Stream(string name)
            {
                var part = weather.transform.Find(name);
                if (part == null) throw new InvalidOperationException("泉路缺少 " + name);
                return RiverEnds(part.GetComponent<MeshFilter>());
            }
            void Touch(Vector3 p, Vector3 q, float radius)
            {
                if ((p - q).sqrMagnitude > radius * radius)
                    throw new InvalidOperationException("泉路断开：" + p + " → " + q);
            }
            var source = Stream("MillSource");
            var headwater = Stream("MillHeadwater");
            var jet = Stream("MillJet");
            Touch(source.outlet, headwater.source, .095f);
            Touch(headwater.outlet, jet.source, .06f);
            Touch(jet.outlet, weather.millImpact.position, .085f);
            var hit = jet.outlet - center;
            var radial = Vector3.ProjectOnPlane(hit, axis);
            var left = Point(-1, 0, 0) - Point(0, 0, 0);
            if (Mathf.Abs(radial.magnitude - 2.95f) > .06f ||
                Mathf.Abs(Vector3.Dot(hit, axis)) > .088f || Vector3.Dot(hit, left) < 1.1f || hit.y < 2f)
                throw new InvalidOperationException("水舌没有落在转轮上游侧的承水斗：" + hit);
            var tail = Stream("MillTailwater");
            foreach (string strand in new[] { "MillDripNear", "MillDripFar" })
            {
                var spill = Stream(strand);
                Touch(jet.outlet, spill.source, .57f);
                Touch(spill.outlet, tail.source, .68f);
                if (spill.outlet.y >= -.34f || tail.outlet.y >= -.34f)
                    throw new InvalidOperationException("回水没有回到主河面。");
            }
            Debug.Log("[InkPass] 含水面网格复核：岩缝 → 木槽 → 左上轮斗 → 主河，来水和泄水均相接。");
        }

        // FBX 中间水线为纹理横坐标 0.5，纵坐标沿河道累计；用真正渲染网格而非预设点查首尾。
        static (Vector3 source, Vector3 outlet) RiverEnds(MeshFilter filter)
        {
            using var data = MeshUtility.AcquireReadOnlyMeshData(filter.sharedMesh);
            var entry = data[0];
            using var vertices = new NativeArray<Vector3>(entry.vertexCount, Allocator.Temp);
            using var uv = new NativeArray<Vector2>(entry.vertexCount, Allocator.Temp);
            entry.GetVertices(vertices);
            entry.GetUVs(0, uv);
            float low = float.PositiveInfinity, high = float.NegativeInfinity;
            int first = -1, last = -1;
            for (int i = 0; i < uv.Length; i++)
            {
                if (Mathf.Abs(uv[i].x - .5f) > .002f) continue;
                if (uv[i].y < low) (first, low) = (i, uv[i].y);
                if (uv[i].y > high) (last, high) = (i, uv[i].y);
            }
            if (first < 0 || last < 0)
                throw new InvalidOperationException("水纹网格缺少中线：" + filter.name);
            return (filter.transform.TransformPoint(vertices[first]), filter.transform.TransformPoint(vertices[last]));
        }

        // 逐条路线指定可操作的中段落点，不把距离或空格连通当实战能跳。
        static void VerifyCrossings(BattleController game)
        {
            Physics.SyncTransforms();
            var world = new BattlePhysicsWorld();
            var live = game.PhysicsWorld;
            world.Configure(new SceneTerrainCollision(BattleLayers.TerrainMask), live.WaterWorldY, live.WorldWidth, live.WorldDepth);
            var half = game.AllCrews[0].WorldHalfExtents;
            var samples = new Vector3[256];
            var points = new Dictionary<string, Vector3>();
            void Spot(string name, float u, float v)
            {
                if (!Physics.Raycast(Point(u, v, 60), Vector3.down, out var hit, 100, BattleLayers.TerrainMask,
                    QueryTriggerInteraction.Ignore) || hit.collider.transform.parent.name != "Bank_" + name)
                    throw new InvalidOperationException("采样点不在 " + name + "，实际 " + hit.collider?.transform.parent.name);
                points.Add(name, hit.point + Vector3.up * (half.y + .005f));
            }
            Spot("Hermitage", -29, 14); Spot("Sluice", -20, 17); Spot("Scroll", -11, 16);
            Spot("Bell", -32, 6); Spot("Abbot", -25, 5); Spot("MoonBridge", -16, 5);
            Spot("CliffGate", -7, 6); Spot("Inkstone", -1, 15); Spot("Scriptorium", 8, 16);
            Spot("Pagoda", 17, 14); Spot("Monastery", 26.5f, 10); Spot("Incense", 16, 6.4f);
            Spot("Brush", 5, 6); Spot("Peninsula", 1, -2); Spot("Stele", 11, -1);
            Spot("Mill", 22, -.5f); Spot("Clapper", 32, .1f); Spot("Pines", -29, -3.5f);
            Spot("Buttress", -22, -7); Spot("Reed", -13, -6); Spot("Ford", -14, .3f);
            Spot("Landing", -21, -15); Spot("Jetty", -10, -15); Spot("Turn", -1, -15);
            Spot("Weir", 8, -11); Spot("Steps", 16, -10); Spot("Watch", 25, -9);
            bool Reaches(Vector3 a, Vector3 b, string key)
            {
                JumpRules.ClampTarget(a, b, out var clamped);
                if (clamped || !JumpRules.PredictLanding(world, a, JumpRules.LaunchVelocity(a, b), half, -1, samples,
                    out _, out var landing, out _, out _)) return false;
                return landing.Kind == BallisticHitKind.Floor && (landing.Point - b).sqrMagnitude < .62f * .62f &&
                    Physics.Raycast(landing.Point, Vector3.down, out var hit, half.y + .12f,
                        BattleLayers.TerrainMask, QueryTriggerInteraction.Ignore)
                    && hit.collider.transform.parent.name == "Bank_" + key;
            }
            // 每段先试中心。中心受崖壁或山门阻隔时，必须先实测能从中心到起跳肩、
            // 从落脚肩回中心，并且这两段和跨岸段全部可逆，才算替代路线。
            var ledges = new Dictionary<string, List<Vector3>>();
            foreach (var a in points)
            {
                var reaches = ledges[a.Key] = new List<Vector3> { a.Value };
                for (int k = 0; k < 16; k++)
                {
                    float angle = k * Mathf.PI * .25f;
                    float radius = k < 8 ? 1.15f : 2.1f;
                    var offset = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * radius;
                    if (!Physics.Raycast(a.Value + offset + Vector3.up, Vector3.down, out var hit, half.y + 1.2f,
                        BattleLayers.TerrainMask, QueryTriggerInteraction.Ignore) ||
                        hit.collider.transform.parent.name != "Bank_" + a.Key ||
                        hit.normal.y < .99f) continue;
                    var step = hit.point + Vector3.up * (half.y + .005f);
                    if (Reaches(a.Value, step, a.Key) && Reaches(step, a.Value, a.Key)) reaches.Add(step);
                }
            }
            bool BothWays(string a, string b)
            {
                foreach (var u in ledges[a])
                    foreach (var v in ledges[b])
                        if (Reaches(u, v, b) && Reaches(v, u, a)) return true;
                return false;
            }
            var graph = new Dictionary<string, List<string>>();
            int direct = 0, detour = 0;
            foreach (var key in points.Keys) graph[key] = new List<string>();
            foreach (var a in points)
                foreach (var b in points)
                {
                    if (string.CompareOrdinal(a.Key, b.Key) >= 0 ||
                        Vector3.ProjectOnPlane(a.Value - b.Value, Vector3.up).magnitude >
                        JumpRules.MaxHorizontalDistance + 4.21f) continue;
                    if (Reaches(a.Value, b.Value, b.Key) && Reaches(b.Value, a.Value, a.Key)) direct++;
                    else if (BothWays(a.Key, b.Key)) detour++;
                    else continue;
                    graph[a.Key].Add(b.Key);
                    graph[b.Key].Add(a.Key);
                }
            foreach (var pair in graph)
                Debug.Log("[InkPass] " + pair.Key + " (" + ledges[pair.Key].Count + ") <-> " + string.Join(", ", pair.Value));
            Debug.Log("[InkPass] 双向中心直达 " + direct + "，含肩部中转的双向连接 " + detour);
            foreach (var site in graph)
                if (site.Value.Count < 2)
                    throw new InvalidOperationException("只有一条往返路的落点：" + site.Key);
            if (!graph["Ford"].Contains("Reed"))
                throw new InvalidOperationException("礁石不能作为两岸之间的折返路。");
            foreach (string off in new[] { "", "MoonBridge", "Ford", "Jetty" })
            {
                var seen = new HashSet<string>();
                var queue = new Queue<string>();
                queue.Enqueue("Abbot");
                while (queue.Count > 0)
                {
                    var k = queue.Dequeue();
                    if (!seen.Add(k)) continue;
                    foreach (var end in graph[k])
                        if (end != off && graph[end].Contains(k)) queue.Enqueue(end);
                }
                foreach (string key in points.Keys)
                    if (key != off && !seen.Contains(key))
                        throw new InvalidOperationException("绕行不通: 跳过 " + off + " 时无法往返 " + key);
            }
            Debug.Log("[InkPass] 实测往返 " + points.Count + " 处，分别绕开月桥、浅滩和低栈仍通。");
        }

        static void Finish(int code)
        {
            if (_sampling)
            {
                Time.captureDeltaTime = _oldCaptureDelta;
                _sampling = false;
            }
            EditorApplication.update -= Tick;
            SessionState.SetBool(Armed, false);
            EditorApplication.Exit(code);
        }
    }
}
