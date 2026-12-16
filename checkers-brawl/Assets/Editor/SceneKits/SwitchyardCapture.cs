using System;
using System.Collections.Generic;
using System.IO;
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
    /// <summary>从独立场景实际进战斗，在 PostLine 帧缓冲中取整图、局部和路线的读图依据。</summary>
    [InitializeOnLoad]
    public static class SwitchyardCapture
    {
        const string Armed = "SwitchyardCapture.Live";
        static int _frames;
        static double _timeout;
        static string Folder => Environment.GetEnvironmentVariable("PC3D_SWITCHYARD_OUT")
            ?? Path.GetFullPath(Path.Combine(Application.dataPath, "../../temp/scene-review/switchyard"));

        static SwitchyardCapture()
        {
            if (SessionState.GetBool(Armed, false)) Arm();
        }

        public static void BuildAndCapture()
        {
            SwitchyardBaker.Build();
            Capture();
        }

        public static void Capture()
        {
            EditorSceneManager.OpenScene(SceneNames.PathOf(SceneNames.PixelartSwitchyard));
            SessionState.SetBool(Armed, true);
            Arm();
            EditorApplication.isPlaying = true;
        }

        static void Arm()
        {
            _timeout = EditorApplication.timeSinceStartup + 80;
            _frames = 0;
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
        }

        static void Tick()
        {
            try
            {
                if (EditorApplication.timeSinceStartup > _timeout)
                    throw new TimeoutException("独立场景没有进入可拍摄的战斗状态");
                if (!EditorApplication.isPlaying || ++_frames < 14) return;
                var controller = Object.FindFirstObjectByType<BattleController>();
                if (controller == null || Camera.main == null) return;
                var level = AssetDatabase.LoadAssetAtPath<LevelDefinition>(SwitchyardBaker.LevelPath).Data;
                if (controller.LevelNumber != level.levelNumber || controller.AllCrews.Count != level.units.Count)
                    throw new InvalidOperationException("实际进入关卡 " + controller.LevelNumber +
                        "，出生人数 " + controller.AllCrews.Count);
                Directory.CreateDirectory(Folder);
                var center = new Vector3(level.sizeX/2f,0,level.sizeZ/2f);
                Debug.Log("[Switchyard] 实战 " + controller.LevelNumber + "，角色数 " + controller.AllCrews.Count);
                var main = Camera.main;
                Shot(main, center, "overview", 0, 1, 4.7f, 30, 45, 20.9f, 3840, 2160);
                Shot(main, center, "routes", 0, 0, 1.4f, 73, 45, 23.8f, 3200, 2160);
                Shot(main, center, "relay", 0, 12.2f, 6.9f, 30, 45, 7.5f, 1920,1080);
                Shot(main, center, "exchange", -.9f, 2.1f, 2.55f, 30, 41, 7.5f, 1920,1080);
                Shot(main, center, "west", -18.6f, 3.1f, 2.4f, 30, 64, 7.5f, 1920,1080);
                Shot(main, center, "reset", .1f, -10.3f, 1.55f, 30, 37, 7.5f, 1920,1080);
                Shot(main, center, "reverse", 0, 4.3f, 2.8f, 30, 222, 7.5f, 1920,1080);
                if (ShaderUtil.ShaderHasError(Shader.Find("CheckersBrawl/PixelSwitchyard")))
                    throw new InvalidOperationException("D3D 实拍发现材质编译错误");
                VerifyRoutes(controller);
                Finish(0);
            }
            catch (Exception e)
            {
                Debug.LogError("[Switchyard] " + e);
                Finish(1);
            }
        }

        static void Shot(Camera main, Vector3 center, string name, float u, float v, float h,
            float elevation, float yaw, float size, int width, int height)
        {
            var root = new GameObject("SwitchyardCapture");
            var target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
            var old = RenderTexture.active;
            var texture = new Texture2D(width,height,TextureFormat.RGB24,false);
            try
            {
                var cam = root.AddComponent<Camera>();
                cam.CopyFrom(main);
                cam.enabled = false;
                cam.targetTexture = target;
                cam.aspect = (float)width/height;
                cam.orthographic = true;
                cam.orthographicSize = size;
                cam.nearClipPlane = .25f;
                cam.farClipPlane = 222;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(.012f,.055f,.028f);
                Vector3 offset = PixelartPilotScene.CameraDirection(elevation,yaw);
                Vector3 focus = center + new Vector3(-(u+v)*.70710678f,h,(u-v)*.70710678f);
                root.transform.position = focus + offset*80;
                root.transform.rotation = Quaternion.LookRotation(-offset);
                root.SetActive(false);
                var rig = root.AddComponent<PixelartCameraRig>();
                rig.sun = RenderSettings.sun;
                rig.deriveOrthographicSize = false;
                rig.pixelScale = 2;
                root.SetActive(true);
                cam.orthographicSize = size;
                rig.PushLightGlobals();
                cam.Render();
                RenderTexture.active = target;
                texture.ReadPixels(new Rect(0,0,width,height),0,0,false);
                texture.Apply(false,false);
                string file = Path.Combine(Folder,name+".png");
                File.WriteAllBytes(file,texture.EncodeToPNG());
                Debug.Log("[Switchyard] " + file);
                cam.targetTexture = null;
            }
            finally
            {
                RenderTexture.active = old;
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(texture);
                RenderTexture.ReleaseTemporary(target);
            }
        }

        // 不用“中心距足够”替代物理。用本关 MeshCollider、棋子的真实盒子和实战跳跃预测走双向网络。
        static void VerifyRoutes(BattleController controller)
        {
            Physics.SyncTransforms();
            var world = new BattlePhysicsWorld();
            var live = controller.PhysicsWorld;
            world.Configure(new SceneTerrainCollision(BattleLayers.TerrainMask),live.WaterWorldY,
                live.WorldWidth,live.WorldDepth);
            var half = controller.AllCrews[0].WorldHalfExtents;
            var boards = new List<Vector3>();
            var names = new List<string>();
            foreach (var marker in Object.FindObjectsOfType<TerrainSurfaceMarker>())
            {
                if (!marker.name.StartsWith("Deck_", StringComparison.Ordinal)) continue;
                var b = marker.GetComponentInChildren<MeshCollider>().bounds;
                boards.Add(new Vector3(b.center.x,b.max.y+half.y+.005f,b.center.z));
                names.Add(marker.name);
            }
            var samples = new Vector3[256];
            var pairs = new bool[boards.Count, boards.Count];
            int tries = 0, good = 0;
            for (int i=0;i<boards.Count;i++)
            for (int j=0;j<boards.Count;j++)
            {
                if (i == j) continue;
                var a = boards[i];
                var b = boards[j];
                JumpRules.ClampTarget(a,b,out var clamped);
                if (clamped) continue;
                tries++;
                if (!JumpRules.PredictLanding(world,a,JumpRules.LaunchVelocity(a,b),half,-1,
                        samples,out _,out var landing,out _,out _)) continue;
                if ((landing.Point-b).sqrMagnitude > 1.2f*1.2f) continue;
                pairs[i,j] = true;
                good++;
            }
            if (boards.Count == 0) throw new InvalidOperationException("实战无甲板");
            int min = boards.Count;
            int fails = 0;
            for (int omit=-1;omit<boards.Count;omit++)
            {
                var seen = new HashSet<int>();
                var queue = new Queue<int>();
                queue.Enqueue(omit==0?1:0);
                while (queue.Count>0)
                {
                    int i=queue.Dequeue();
                    if (!seen.Add(i)) continue;
                    int count=0;
                    for(int j=0;j<boards.Count;j++)
                    {
                        if (!pairs[i,j] || !pairs[j,i]) continue;
                        count++;
                        if (j!=omit && !seen.Contains(j)) queue.Enqueue(j);
                    }
                    if (omit<0 && count <= 2) Debug.Log("[Switchyard] 窄接点: " + names[i]+": "+count);
                    min=Math.Min(min,count);
                }
                if (seen.Count == boards.Count-(omit<0?0:1)) continue;
                if (omit<0)
                {
                    var missing = new List<string>();
                    for (int i=0;i<boards.Count;i++) if (!seen.Contains(i)) missing.Add(names[i]);
                    throw new InvalidOperationException("实际往返断路: " + string.Join(",",missing));
                }
                Debug.Log("[Switchyard] 断路枢纽: " + names[omit]);
                fails++;
            }
            Debug.Log("[Switchyard] 空场逐跳: " + good + "/" + tries + "，甲板 " + boards.Count +
                "，最少双向出口 " + min + "，单板失效断路数 " + fails);
        }

        static void Finish(int code)
        {
            EditorApplication.update -= Tick;
            SessionState.SetBool(Armed,false);
            EditorApplication.Exit(code);
        }
    }
}
