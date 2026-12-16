using System;
using System.IO;
using System.Collections.Generic;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Terrain;
using CheckersBrawl.Core;
using CheckersBrawl.Data.Levels;
using CheckersBrawl.Rendering.Pixelart;


using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CheckersBrawl.EditorTools
{
    /// <summary>由独立场景进入原生战斗，拍全图、入口镜头和风道，并用当前棋子尺寸实测跳跃。</summary>
    [InitializeOnLoad]
    public static class SandRiftCapture
    {
        const string Armed = "SandRiftCapture.Play";
        static int _frames, _strip, _previous;
        const int AnimationFrames = 64;
        const int SampleRate = 16;
        static float _oldCaptureDelta;
        static bool _sampling;
        static double _expiry;
        static string Folder => Environment.GetEnvironmentVariable("PC3D_SAND_OUT")
            ?? Path.GetFullPath(Path.Combine(Application.dataPath, "../../temp/scene-review/sand-rift"));

        static SandRiftCapture()
        {
            if (SessionState.GetBool(Armed, false)) Arm();
        }

        public static void BuildAndCapture()
        {
            SandRiftBaker.Build();
            Capture();
        }

        public static void Capture()
        {
            EditorSceneManager.OpenScene(SceneNames.PathOf(SceneNames.PixelartSandRift));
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
                    CrossScales(game, _strip);
                    string file = "/frame_" + _strip.ToString("D4");
                    Shot(main, "panorama" + file, 0, 0, 9f, 26.9f, 30, 45, 1536, 864);
                    Shot(main, "scales" + file, -2, 0, 4.5f, 9.8f, 36, 45, 1344, 756);
                    string stamp = FormattableString.Invariant($"{_strip} {Time.timeAsDouble:F6}\n");
                    foreach (var strip in new[] { "panorama", "scales" })
                        File.AppendAllText(Path.Combine(Folder, strip, "frames.txt"), stamp);
                    if (++_strip == AnimationFrames) Finish(0);
                    return;
                }
                var level = AssetDatabase.LoadAssetAtPath<LevelDefinition>(SandRiftBaker.LevelPath).Data;
                if (game.LevelNumber != level.levelNumber || game.AllCrews.Count != level.units.Count)
                    throw new InvalidOperationException("关卡 " + game.LevelNumber + "，棋子 " + game.AllCrews.Count);
                Debug.Log("[SandRift] 实战关卡 " + game.LevelNumber + " 棋子数 " + game.AllCrews.Count);
                Directory.CreateDirectory(Folder);
                Shot(main, "overview", 0, 0, 9f, 26.9f, 30, 45, 3840, 2160);
                Shot(main, "oblique-left", 0, 0, 10, 43, 45, 0, 3200, 1800);
                Shot(main, "oblique-right", 0, 0, 10, 43, 45, 90, 3200, 1800);
                Shot(main, "match-left", 0, 0, 7, 34, 45, 0, 3200, 1800);
                Shot(main, "match-right", 0, 0, 7, 34, 45, 90, 3200, 1800);
                Shot(main, "battle", 0, 0, 0, main.orthographicSize, original: true);
                Shot(main, "charter", -26, 6, 5.3f, 10);
                Shot(main, "harbour", 26, 14, 6f, 13.5f);
                Shot(main, "sundial", 5, 17, 9.3f, 13.2f);
                Shot(main, "scale", -2, 2, 4, 8, 36, 50);
                Shot(main, "reverse", 0, 3, 5.6f, 26f, 40, 225, 3200, 1800);
                Shot(main, "routes", 0, 0, 3.8f, 30f, 79, 45, 3200, 1800);
                foreach (string shaderName in new[] { "PixelSandSea", "PixelMetal" })
                {
                    var shader = Shader.Find("CheckersBrawl/" + shaderName);
                    if (shader == null || ShaderUtil.ShaderHasError(shader))
                        throw new InvalidOperationException("着色器导入异常 " + shaderName);
                }
                VerifyCrossings(game);
                if (Environment.GetEnvironmentVariable("PC3D_SAND_ANIMATION") == "1")
                {
                    foreach (var strip in new[] { "panorama", "scales" })
                    {
                        Directory.CreateDirectory(Path.Combine(Folder, strip));
                        File.WriteAllText(Path.Combine(Folder, strip, "frames.txt"), string.Empty);
                    }
                    _oldCaptureDelta = Time.captureDeltaTime;
                    Time.captureDeltaTime = 1f / SampleRate;
                    _sampling = true;
                    Debug.Log("[SandRift] 实时采样：每秒 " + SampleRate + " 帧。");
                    return;
                }
                Finish(0);
            }
            catch (Exception e)
            {
                Debug.LogError("[SandRift] " + e);
                Finish(1);
            }
        }

        static Vector3 Point(float u, float v, float height) =>
            new Vector3(44 - (u + v) * .70710678f, height, 44 + (u - v) * .70710678f);

        static void Shot(Camera main, string name, float u, float v, float h, float size,
            float pitch = 30, float yaw = 45, int width = 1920, int height = 1080, bool original = false)
        {
            var go = new GameObject("SandRiftCapture");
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
                    cam.backgroundColor = PixelartStageKit.Hex("E5BB74");
                    var offset = PixelartPilotScene.CameraDirection(pitch, yaw);
                    // 正交投影与相机距离解耦。让棋盘落在正式 60 m 阴影覆盖内，近景沿用战斗距离。
                    float distance = size <= 16f ? CameraFraming.BaseDistance : pitch >= 44f ? 41f : 37f;
                    go.transform.SetPositionAndRotation(Point(u, v, h) + offset * distance, Quaternion.LookRotation(-offset));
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
                Debug.Log("[SandRift] " + path);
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

        // 逐条路线指定可操作的中段落点，不把距离或空格连通当实战能跳。
        // 同一片连续地形上有多个起跳肩。用物理所属地块核验，不按路标复制一块地。
        static string Shelf(string point)
        {
            switch (point)
            {
                case "Court": case "Bazaar": return "Bank_Silo";
                case "Loft": case "Scribes": return "Bank_Cistern";
                case "Fin": case "Scar": return "Bank_Post";
                case "Spur": return "Bank_Sundial";
                case "Scale": return "Bank_Bell";
                case "Beacon": return "Bank_Fork";
                case "Shell": case "Anchor": return "Bank_Prow";
                case "Reef": return "Bank_Pier";
                case "Tail": return "Bank_Slip";
                case "Bones": return "Bank_Well";
                case "Palm": return "Bank_Steps";
                case "Shoal": return "Bank_Mouth";
                default: return "Bank_" + point;
            }
        }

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
                    QueryTriggerInteraction.Ignore) || hit.collider.transform.parent.name != Shelf(name))
                    throw new InvalidOperationException("采样点不在 " + name + "，实际 " + hit.collider?.transform.parent.name);
                points.Add(name, hit.point + Vector3.up * (half.y + .005f));
            }
            Spot("Silo", -34f, 6f);
            Spot("Cistern", -27f, 13f);
            Spot("Loft", -17f, 15f);
            Spot("Post", -9f, 20f);
            Spot("Fin", -1f, 17f);
            Spot("Sundial", 6f, 12f);
            Spot("Spur", 15f, 11f);
            Spot("Shell", 22f, 17f);
            Spot("Prow", 32f, 16f);
            Spot("Anchor", 36f, 7f);
            Spot("Pier", 26f, 6f);
            Spot("Court", -24f, 3f);
            Spot("Scribes", -16f, 6f);
            Spot("Scar", -8f, 9f);
            Spot("Star", 0f, 4f);
            Spot("Fork", 8f, 2f);
            Spot("Beacon", 18f, 2f);
            Spot("Reef", 29f, -3f);
            Spot("Slip", 23f, -11f);
            Spot("Bones", 14f, -6f);
            Spot("Well", 6f, -8f);
            Spot("Moon", -4f, -6f);
            Spot("Bell", -13f, -3f);
            Spot("Scale", -20f, -9f);
            Spot("Bazaar", -30f, -4f);
            Spot("Mouth", -26f, -15f);
            Spot("Shoal", -16f, -18f);
            Spot("Bone", -7f, -16f);
            Spot("Palm", 2f, -18f);
            Spot("Steps", 11f, -16f);
            Spot("Tail", 19f, -21f);
            bool Reaches(Vector3 a, Vector3 b, string key)
            {
                JumpRules.ClampTarget(a, b, out var clamped);
                if (clamped || !JumpRules.PredictLanding(world, a, JumpRules.LaunchVelocity(a, b), half, -1, samples,
                    out _, out var landing, out _, out _)) return false;
                return landing.Kind == BallisticHitKind.Floor && (landing.Point - b).sqrMagnitude < .62f * .62f &&
                    Physics.Raycast(landing.Point, Vector3.down, out var hit, half.y + .12f,
                        BattleLayers.TerrainMask, QueryTriggerInteraction.Ignore)
                    && hit.collider.transform.parent.name == Shelf(key);
            }
            // 每段先试中心。中心受陡崖或石拱阻隔时，必须先实测能从中心到起跳肩、
            // 从落脚肩回中心，并且这两段和跨台段全部可逆，才算替代路线。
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
                        hit.collider.transform.parent.name != Shelf(a.Key) ||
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
                Debug.Log("[SandRift] " + pair.Key + " (" + ledges[pair.Key].Count + ") <-> " + string.Join(", ", pair.Value));
            Debug.Log("[SandRift] 双向中心直达 " + direct + "，含肩部中转的双向连接 " + detour);
            foreach (var site in graph)
                if (site.Value.Count < 2)
                    throw new InvalidOperationException("只有一条往返路的落点：" + site.Key);
            foreach (var off in new[] { new HashSet<string>(), new HashSet<string> { "Moon", "Star" } })
            {
                var seen = new HashSet<string>();
                var queue = new Queue<string>();
                queue.Enqueue("Court");
                while (queue.Count > 0)
                {
                    var k = queue.Dequeue();
                    if (!seen.Add(k)) continue;
                    foreach (var end in graph[k])
                        if (!off.Contains(end) && graph[end].Contains(k)) queue.Enqueue(end);
                }
                foreach (string key in points.Keys)
                    if (!off.Contains(key) && !seen.Contains(key))
                        throw new InvalidOperationException("绕行不通: 跳过 " + string.Join(",", off) + " 时无法往返 " + key);
            }
            Debug.Log("[SandRift] 实测往返 " + points.Count + " 处，星月双台消失后仍可绕行。");
        }

        // 仅抓帧时驱动正式 CrewBase 的两次发力和后续物理步，不写坐标、不替换物理。
        // 不走玩家点选，故不据此声称两次发力能在同一个回合完成。
        static CrewBase _north, _south;
        static void CrossScales(BattleController game, int frame)
        {
            CrewBase At(float u, float v)
            {
                foreach (var crew in game.AllCrews)
                    if (Vector3.ProjectOnPlane(crew.PhysicsCenter - Point(u, v, 0), Vector3.up).magnitude < 1)
                        return crew;
                throw new InvalidOperationException("找不到试跳棋子 " + u + "," + v);
            }

            void Leap(CrewBase crew, float u, float v)
            {
                if (!Physics.Raycast(Point(u, v, 60), Vector3.down, out var hit, 100, BattleLayers.TerrainMask))
                    throw new InvalidOperationException("试跳目标没有碰撞体");
                var end = hit.point + Vector3.up * (crew.WorldHalfExtents.y + .005f);
                JumpRules.ClampTarget(crew.PhysicsCenter, end, out bool clamped);
                if (clamped) throw new InvalidOperationException("试跳超出射程");
                crew.ApplyLaunchVelocity(JumpRules.LaunchVelocity(crew.PhysicsCenter, end));
                crew.MarkThrowSelf();
            }

            void Stand(CrewBase crew, string target)
            {
                if (!crew.Alive || crew.IsJumping ||
                    !Physics.Raycast(crew.PhysicsCenter, Vector3.down, out var hit, crew.WorldHalfExtents.y + .2f, BattleLayers.TerrainMask) ||
                    hit.transform.parent.name != Shelf(target))
                    throw new InvalidOperationException("实跳未支撑在 " + target + "，实际 " + crew.PhysicsCenter);
                Debug.Log("[SandRift] 实跳：" + crew.CrewId + " 抵达 " + target);
            }

            if (frame == 3)
            {
                _north = At(8, 2);
                _south = At(6, -8);
                Leap(_north, 0, 4);
                Leap(_south, -4, -6);
            }
            if (frame == 24)
            {
                Stand(_north, "Star");
                Stand(_south, "Moon");
                Leap(_north, -8, 9);
                Leap(_south, -13, -3);
            }
            if (frame == 57)
            {
                Stand(_north, "Scar");
                Stand(_south, "Bell");
                if (Physics.Raycast(Point(0, 4, 60), Vector3.down, 100, BattleLayers.TerrainMask) ||
                    Physics.Raycast(Point(-4, -6, 60), Vector3.down, 100, BattleLayers.TerrainMask))
                    throw new InvalidOperationException("双秤卸载后仍有残留碰撞");
                Debug.Log("[SandRift] 星、月无人后碰撞均已撤销。");
            }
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
